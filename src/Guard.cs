// Frost bekçisi: Frost beklenmedik şekilde kapanırsa (başka bir program sonlandırırsa, çökerse)
// birkaç saniye içinde yeniden başlatır. Frost düzgün kapanınca (Çık, --quit, dil değişimi) bekçi de kapanır.
// Açılır açılmaz ya da kısa sürede üst üste kapanırsa yeniden başlatmayı bırakır ve görev çubuğunu geri açar: ekran boş kalmaz.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace Frost
{
    public static class Guard
    {
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public int l, t, r, b; public IntPtr lParam; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBox(IntPtr h, string text, string caption, uint type);

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Frost"); } }
        static string CleanFile { get { return Path.Combine(Dir, "clean-exit.txt"); } }
        static string RestartsFile { get { return Path.Combine(Dir, "guard-restarts.txt"); } }

        // Frost düzgün kapanırken çağırır
        public static void MarkCleanExit()
        {
            try { File.WriteAllText(CleanFile, Process.GetCurrentProcess().Id.ToString()); } catch { }
        }

        // Frost açılınca bekçiyi başlatır
        public static void Start()
        {
            try
            {
                try { File.Delete(CleanFile); } catch { }
                var self = Process.GetCurrentProcess();
                Process.Start(new ProcessStartInfo(self.MainModule.FileName, "--guard " + self.Id) { UseShellExecute = false, CreateNoWindow = true });
            }
            catch (Exception ex) { DockWindow.Log("Bekçi başlatılamadı: " + ex.Message); }
        }

        public static int Run(string pidText)
        {
            int pid;
            if (!int.TryParse(pidText, out pid)) return 0;
            Process p;
            try { p = Process.GetProcessById(pid); } catch { return 0; }
            string exe;
            try { exe = p.MainModule.FileName; } catch { exe = Process.GetCurrentProcess().MainModule.FileName; }
            EmergencyHotkey(p);
            DateTime started = DateTime.Now;
            try { started = p.StartTime; } catch { }
            if (Watch(p, started)) return 0;   // sağlık denetimi Frost'u kapattı
            if (emergency) Thread.Sleep(Timeout.Infinite);   // acil çıkış kutusu kapanınca süreç kendisi biter
            Thread.Sleep(1200);

            string flag = null;
            try { if (File.Exists(CleanFile)) flag = File.ReadAllText(CleanFile).Trim(); } catch { }
            if (flag == pid.ToString() || flag == "*") return 0;   // düzgün kapandı
            if (Process.GetProcessesByName("Frost").Any(x => x.Id != Process.GetCurrentProcess().Id)) return 0;   // başka bir Frost zaten açık

            // Açıldıktan kısa süre sonra kapandıysa ya kullanıcı bir sorun yüzünden kapattı ya da açılışta çöküyor:
            // yeniden başlatmak kullanıcıyı Frost'un içine hapseder, görev çubuğunu geri aç
            var now = DateTime.Now;
            if ((now - started).TotalMinutes < 3)
            {
                DockWindow.Log("Bekçi: Frost açıldıktan " + (int)(now - started).TotalSeconds + " sn sonra kapandı; yeniden başlatılmıyor, görev çubuğu geri açılıyor.");
                RestoreTaskbar();
                return 0;
            }
            // son 30 dakikada 2 kez yeniden başlatıldıysa vazgeç
            var times = new List<DateTime>();
            try
            {
                if (File.Exists(RestartsFile))
                    foreach (var l in File.ReadAllLines(RestartsFile)) { DateTime t; if (DateTime.TryParse(l, out t) && (now - t).TotalMinutes < 30) times.Add(t); }
            }
            catch { }
            if (times.Count >= 2)
            {
                DockWindow.Log("Bekçi: Frost kısa sürede üst üste kapandı; yeniden başlatılmıyor, görev çubuğu geri açılıyor.");
                RestoreTaskbar();
                return 0;
            }
            times.Add(now);
            try { File.WriteAllLines(RestartsFile, times.Select(t => t.ToString("o")).ToArray()); } catch { }
            DockWindow.Log("Bekçi: Frost beklenmedik şekilde kapandı (süreç " + pid + "); yeniden başlatılıyor.");
            try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }); }
            catch (Exception ex) { DockWindow.Log("Bekçi: yeniden başlatılamadı: " + ex.Message); RestoreTaskbar(); }
            return 0;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

        // Frost açıkken sağlığını izler. Frost'un arayüzü donarsa (yaklaşık 25 sn yanıt vermezse),
        // 2 dakika boyunca bir çekirdeğin %60'ından fazlasını kullanırsa ya da belleği 2 GB'ı aşarsa
        // Frost'u kapatır, görev çubuğunu geri açar ve kullanıcıya söyler. Kapattıysa true döner.
        static bool Watch(Process p, DateTime started)
        {
            var cpu = new Queue<double>();
            double last = -1;
            int hung = 0;
            while (!p.WaitForExit(5000))
            {
                double up;
                try { p.Refresh(); up = (DateTime.Now - started).TotalSeconds; } catch { continue; }

                // donma: Dock penceresi mesajlara yanıt veriyor mu
                if (up > 40)
                {
                    IntPtr h = FindWindowW(null, "Frost Dock"), r;
                    if (h != IntPtr.Zero && SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0x2, 4000, out r) == IntPtr.Zero) hung++;
                    else hung = 0;
                    if (hung >= 4) return Rescue(p, L.T("Frost yanıt vermiyordu", "Frost stopped responding"), "donma");
                }

                // işlemci: son 2 dakikanın ortalaması
                double now;
                try { now = p.TotalProcessorTime.TotalMilliseconds; } catch { continue; }
                if (last >= 0) { cpu.Enqueue((now - last) / 5000.0); if (cpu.Count > 24) cpu.Dequeue(); }
                last = now;
                if (up > 90 && cpu.Count >= 24 && cpu.Average() > 0.6)
                    return Rescue(p, L.T("Frost çok fazla işlemci kullanıyordu", "Frost was using too much CPU"), string.Format("işlemci %{0:N0}", cpu.Average() * 100));

                long priv = 0;
                try { priv = p.PrivateMemorySize64; } catch { }
                if (priv > 2L * 1024 * 1024 * 1024)
                    return Rescue(p, L.T("Frost çok fazla bellek kullanıyordu", "Frost was using too much memory"), "bellek " + priv / 1048576 + " MB");
            }
            return false;
        }

        static bool Rescue(Process p, string why, string detail)
        {
            try { File.WriteAllText(CleanFile, "*"); } catch { }
            DockWindow.Log("Bekçi: sağlık denetimi Frost'u kapattı (" + detail + ").");
            try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { }
            RestoreTaskbar();
            MessageBox(IntPtr.Zero, why + L.T(", bu yüzden kapatıldı ve Windows görev çubuğu geri getirildi.\n\nBunu bize bildirmek istersen şu dosyayı gönder:\n",
                ", so it was closed and the Windows taskbar is back.\n\nTo report this, send this file:\n") + Path.Combine(Dir, "dock.log"), "Frost", 0x30 | 0x40000);
            return true;
        }

        // Acil çıkış: Ctrl+Alt+Shift+Q. Bekçi ayrı bir süreç olduğu için Frost donmuş olsa da çalışır:
        // Frost'u sonlandırır, yeniden başlatmaz ve görev çubuğunu geri açar.
        static volatile bool emergency;
        static void EmergencyHotkey(Process frost)
        {
            var t = new Thread(() =>
            {
                if (!RegisterHotKey(IntPtr.Zero, 1, 0x1 | 0x2 | 0x4 | 0x4000, 0x51)) return;   // Alt|Ctrl|Shift|NoRepeat + Q
                MSG m;
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.message != 0x312) continue;   // WM_HOTKEY
                    emergency = true;
                    try { File.WriteAllText(CleanFile, "*"); } catch { }
                    DockWindow.Log("Bekçi: acil çıkış kısayolu; Frost sonlandırılıyor.");
                    try { if (!frost.HasExited) { frost.Kill(); frost.WaitForExit(3000); } } catch { }
                    RestoreTaskbar();
                    MessageBox(IntPtr.Zero, L.T("Frost kapatıldı ve Windows görev çubuğu geri getirildi.\n\nFrost'u tamamen kaldırmak için Uninstall Frost.cmd dosyasını çalıştır.",
                        "Frost was closed and the Windows taskbar is back.\n\nTo remove Frost completely, run Uninstall Frost.cmd."), "Frost", 0x40 | 0x40000);
                    Environment.Exit(0);
                }
            }) { IsBackground = true };
            t.Start();
        }

        static void RestoreTaskbar()
        {
            try
            {
                IntPtr tray = N.FindWindow("Shell_TrayWnd", null);
                if (tray == IntPtr.Zero) return;
                int state = -1;
                try
                {
                    var m = Regex.Match(File.ReadAllText(Path.Combine(Dir, "dock.json")), "\"savedTaskbarState\"\\s*:\\s*(-?\\d+)");
                    if (m.Success) state = int.Parse(m.Groups[1].Value);
                }
                catch { }
                if (state >= 0)
                {
                    var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = tray, lParam = (IntPtr)state };
                    SHAppBarMessage(10, ref d);   // ABM_SETSTATE
                }
                N.ShowWindow(tray, 5);
                IntPtr sec = IntPtr.Zero;
                while ((sec = FindWindowExW(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) N.ShowWindow(sec, 5);
            }
            catch { }
        }
    }
}

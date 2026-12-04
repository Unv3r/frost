// Frost bekçisi: Frost beklenmedik şekilde kapanırsa (başka bir program sonlandırırsa, çökerse)
// birkaç saniye içinde yeniden başlatır. Frost düzgün kapanınca (Çık, --quit, dil değişimi) bekçi de kapanır.
// Kısa sürede üst üste kapanırsa yeniden başlatmayı bırakır ve görev çubuğunu geri açar: ekran boş kalmaz.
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
            p.WaitForExit();
            Thread.Sleep(1200);

            string flag = null;
            try { if (File.Exists(CleanFile)) flag = File.ReadAllText(CleanFile).Trim(); } catch { }
            if (flag == pid.ToString() || flag == "*") return 0;   // düzgün kapandı
            if (Process.GetProcessesByName("Frost").Any(x => x.Id != Process.GetCurrentProcess().Id)) return 0;   // başka bir Frost zaten açık

            // son 10 dakikada 3 kez yeniden başlatıldıysa vazgeç
            var now = DateTime.Now;
            var times = new List<DateTime>();
            try
            {
                if (File.Exists(RestartsFile))
                    foreach (var l in File.ReadAllLines(RestartsFile)) { DateTime t; if (DateTime.TryParse(l, out t) && (now - t).TotalMinutes < 10) times.Add(t); }
            }
            catch { }
            if (times.Count >= 3)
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
            }
            catch { }
        }
    }
}

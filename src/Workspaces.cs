// Frost çalışma alanları: açık pencerelerin yer ve boyutlarını adla kaydeder; geri yüklerken açık olanları yerine taşır,
// kapalı olanları (isteğe bağlı) açıp yerine koyar.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Frost
{
    public class WorkspaceWin
    {
        public string exe { get; set; }
        public string aumid { get; set; }
        public string title { get; set; }
        public int left { get; set; }
        public int top { get; set; }
        public int right { get; set; }
        public int bottom { get; set; }
        public int show { get; set; }   // 1 normal, 2 küçültülmüş, 3 büyütülmüş
    }

    public class Workspace
    {
        public string name { get; set; }
        public DateTime saved { get; set; }
        public List<WorkspaceWin> windows { get; set; }
        public Workspace() { windows = new List<WorkspaceWin>(); }
    }

    public static class Workspaces
    {
        [StructLayout(LayoutKind.Sequential)]
        struct WINDOWPLACEMENT { public int length, flags, showCmd; public POINT minPos, maxPos; public RECT normal; }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);

        static string FilePath { get { return Path.Combine(DockWindow.Dir, "workspaces.json"); } }

        public static List<Workspace> Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var l = new JavaScriptSerializer().Deserialize<List<Workspace>>(File.ReadAllText(FilePath));
                    if (l != null) return l;
                }
            }
            catch (Exception ex) { DockWindow.Log("Çalışma alanları okunamadı: " + ex.Message); }
            return new List<Workspace>();
        }

        static void Store(List<Workspace> l)
        {
            try { File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(l)); }
            catch (Exception ex) { DockWindow.Log("Çalışma alanları kaydedilemedi: " + ex.Message); }
        }

        public static List<string> Names() { return Load().Select(w => w.name).ToList(); }

        public static Workspace Capture(DockWindow dock, string name)
        {
            var ws = new Workspace { name = name, saved = DateTime.Now };
            foreach (var w in WinScan.Scan(dock.SelfPid).AsEnumerable().Reverse())   // arkadan öne: geri yüklerken sıra korunur
            {
                var p = new WINDOWPLACEMENT { length = Marshal.SizeOf(typeof(WINDOWPLACEMENT)) };
                if (!GetWindowPlacement(w.h, ref p)) continue;
                ws.windows.Add(new WorkspaceWin
                {
                    exe = w.exe, aumid = w.aumid, title = w.title,
                    left = p.normal.Left, top = p.normal.Top, right = p.normal.Right, bottom = p.normal.Bottom,
                    show = N.IsIconic(w.h) ? 2 : N.IsZoomed(w.h) ? 3 : 1
                });
            }
            return ws;
        }

        public static void Save(DockWindow dock, string name)
        {
            var l = Load();
            l.RemoveAll(w => string.Equals(w.name, name, StringComparison.CurrentCultureIgnoreCase));
            l.Add(Capture(dock, name));
            Store(l);
            DockWindow.Log("Çalışma alanı kaydedildi: " + name);
        }

        public static void Delete(string name)
        {
            var l = Load();
            l.RemoveAll(w => w.name == name);
            Store(l);
        }

        public static void Rename(string from, string to)
        {
            var l = Load();
            foreach (var w in l) if (w.name == from) w.name = to;
            Store(l);
        }

        public static void SaveWithPrompt(DockWindow dock)
        {
            int n = Load().Count + 1;
            PromptPanel.Ask(dock, L.T("Bu pencere düzenini kaydet", "Save this window layout"), L.T("Çalışma alanı adı", "Workspace name"),
                L.T("Çalışma alanı ", "Workspace ") + n, L.T("Kaydet", "Save"), name => Save(dock, name));
        }

        // Kaydedilmiş düzeni uygular. Eşleşme: aynı uygulama, mümkünse aynı başlık; her pencere bir kez kullanılır.
        public static void Restore(DockWindow dock, string name)
        {
            var ws = Load().FirstOrDefault(w => w.name == name);
            if (ws == null) return;
            var open = WinScan.Scan(dock.SelfPid);
            var used = new HashSet<IntPtr>();
            var missing = new List<WorkspaceWin>();
            foreach (var e in ws.windows)
            {
                var cands = open.Where(w => !used.Contains(w.h) && Same(w, e)).ToList();
                var hit = cands.FirstOrDefault(w => w.title == e.title) ?? cands.FirstOrDefault();
                if (hit == null) { missing.Add(e); continue; }
                used.Add(hit.h);
                Place(hit.h, e);
            }
            if (dock.Config.workspaceLaunch && missing.Count > 0) LaunchMissing(dock, missing, used);
        }

        static bool Same(WinInfo w, WorkspaceWin e)
        {
            if (e.aumid != null) return string.Equals(w.aumid, e.aumid, StringComparison.OrdinalIgnoreCase);
            return string.Equals(w.exe, e.exe, StringComparison.OrdinalIgnoreCase);
        }

        static void Place(IntPtr h, WorkspaceWin e)
        {
            var p = new WINDOWPLACEMENT { length = Marshal.SizeOf(typeof(WINDOWPLACEMENT)) };
            GetWindowPlacement(h, ref p);
            p.normal = new RECT { Left = e.left, Top = e.top, Right = e.right, Bottom = e.bottom };
            p.showCmd = e.show == 2 ? 2 : e.show == 3 ? 3 : 1;   // SW_SHOWMINIMIZED / SW_SHOWMAXIMIZED / SW_SHOWNORMAL
            p.flags = 0;
            SetWindowPlacement(h, ref p);
            if (e.show != 2) N.SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // öne al (sıra korunur)
        }

        // Kapalı uygulamaları açar, yeni penceresi görününce kayıtlı yerine taşır (en fazla 20 sn bekler)
        static void LaunchMissing(DockWindow dock, List<WorkspaceWin> missing, HashSet<IntPtr> used)
        {
            var started = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new List<WorkspaceWin>();
            foreach (var e in missing)
            {
                string key = e.aumid ?? e.exe;
                if (key == null) continue;
                pending.Add(e);
                if (!started.Add(key)) continue;   // aynı uygulamanın ikinci penceresi: tekrar başlatma
                try
                {
                    if (e.aumid != null) Process.Start("explorer.exe", "shell:AppsFolder\\" + e.aumid);
                    else if (File.Exists(e.exe)) Process.Start(new ProcessStartInfo(e.exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(e.exe) });
                }
                catch (Exception ex) { DockWindow.Log("Çalışma alanı uygulaması açılamadı (" + key + "): " + ex.Message); }
            }
            if (pending.Count == 0) return;
            var until = DateTime.Now.AddSeconds(20);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            t.Tick += (s, ev) =>
            {
                List<WinInfo> open;
                try { open = WinScan.Scan(dock.SelfPid); } catch { return; }
                foreach (var e in pending.ToList())
                {
                    var hit = open.FirstOrDefault(w => !used.Contains(w.h) && Same(w, e));
                    if (hit == null) continue;
                    used.Add(hit.h); pending.Remove(e);
                    Place(hit.h, e);
                }
                if (pending.Count == 0 || DateTime.Now > until) t.Stop();
            };
            t.Start();
        }
    }

    // Tek satırlık metin soran küçük cam panel
    public class PromptPanel : FrostPanel
    {
        readonly TextBox box;
        Action<string> done;

        PromptPanel(DockWindow d, string title, string label, string value, string ok) : base(d, "Frost")
        {
            Width = 360; SizeToContent = SizeToContent.Height;
            var sp = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            sp.Children.Add(T(title, 15, fg, FontWeights.SemiBold));
            var lb = T(label, 12, fg2, FontWeights.Normal); lb.Margin = new Thickness(0, 10, 0, 4);
            sp.Children.Add(lb);
            box = new TextBox { Text = value, FontSize = 14, FontFamily = UiFont, Padding = new Thickness(8, 5, 8, 5), BorderThickness = new Thickness(1), Background = field, Foreground = fg, CaretBrush = accent, BorderBrush = line };
            sp.Children.Add(box);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            btns.Children.Add(Btn(L.T("Vazgeç", "Cancel"), false, HidePanel));
            btns.Children.Add(Btn(ok, true, Commit));
            sp.Children.Add(btns);
            frame.Child = sp;
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); } };
        }

        UIElement Btn(string text, bool primary, Action a)
        {
            var t = T(text, 13, primary ? System.Windows.Media.Brushes.White : fg, FontWeights.SemiBold);
            var b = new Border { Child = t, Padding = new Thickness(14, 5, 14, 6), CornerRadius = new CornerRadius(7), Margin = new Thickness(8, 0, 0, 0), Background = primary ? accent : field, Cursor = Cursors.Hand };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; a(); };
            return b;
        }

        void Commit()
        {
            string v = box.Text.Trim();
            if (v.Length == 0) return;
            HidePanel();
            var d = done; done = null;
            if (d != null) d(v);
        }

        public override void HidePanel()
        {
            base.HidePanel();
            Dispatcher.BeginInvoke(new Action(() => { try { Close(); } catch { } }));
        }

        protected override void OnShown() { box.Focus(); Keyboard.Focus(box); box.SelectAll(); }

        public static void Ask(DockWindow d, string title, string label, string value, string ok, Action<string> then)
        {
            var p = new PromptPanel(d, title, label, value, ok) { done = then };
            p.ShowAt((SystemParameters.PrimaryScreenWidth - 360) / 2, SystemParameters.PrimaryScreenHeight * 0.28);
        }
    }
}

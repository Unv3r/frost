// Menü çubuğunda sistem tepsisi: arka planda çalışan uygulamaların tepsi simgeleri Frost panelinde.
// Windows 11'de tepsi simgeleri görev çubuğunun içinde ve dışarıdan okunamaz. Bu yüzden (diğer görev çubuğu
// uygulamaları gibi) Frost kendi gizli "Shell_TrayWnd" penceresini açar: uygulamalar simgelerini önce buna
// bildirir, Frost da her bildirimi olduğu gibi Windows'un görev çubuğuna iletir. Böylece Windows'un tepsisi
// de tam kalır; Frost kapanır ya da çökerse uygulamalar doğrudan Windows'a bildirmeye devam eder.
// Tıklamalar uygulamanın kendi tepsi mesajıyla iletilir: sol tık açar, sağ tık uygulamanın menüsünü açar.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frost
{
    public class TrayIcon
    {
        public uint hWnd, uID, callback, version;
        public Guid guid; public bool hasGuid;
        public string tip = "", name, exe;
        public ImageSource icon;
        public bool hidden;
        public uint pid;
        public long order;
        public string Key { get { return hasGuid ? guid.ToString() : hWnd + ":" + uID; } }
    }

    public static class TrayHost
    {
        delegate IntPtr WndProcD(IntPtr h, uint m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX { public int cbSize; public uint style; public WndProcD lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm; }
        [StructLayout(LayoutKind.Sequential)] struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WNDCLASSEX c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClass(string c, IntPtr inst);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern void PostQuitMessage(int c);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr fn);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll")] static extern IntPtr CopyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool inh, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        const uint WM_COPYDATA = 0x4A, WM_TIMER = 0x113, WM_CLOSE = 0x10;
        static readonly object gate = new object();
        static readonly Dictionary<string, TrayIcon> icons = new Dictionary<string, TrayIcon>();
        static Thread thread;
        static uint threadId;
        static IntPtr hwnd;
        static WndProcD proc;
        static uint tbCreated;
        static long counter;
        static volatile bool dirty;

        public static bool Running { get { return hwnd != IntPtr.Zero; } }
        public static event Action Changed;                 // tepsi iş parçacığından çağrılır
        public static Int32Rect Anchor;                     // menü çubuğundaki tepsi düğmesi (ekran pikseli); uygulamalar simgelerinin yerini sorunca bu döner

        public static List<TrayIcon> Snapshot()
        {
            lock (gate) return icons.Values.Where(i => !i.hidden && i.icon != null && !Meaningless(i) && IsWindow((IntPtr)(int)i.hWnd)).OrderBy(i => i.order).ToList();
        }

        public static void Start()
        {
            if (thread != null) return;
            var ready = new ManualResetEvent(false);
            thread = new Thread(() => Loop(ready)) { IsBackground = true, Name = "Frost tray" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.WaitOne(3000);
        }

        public static void Stop()
        {
            if (thread == null) return;
            PostThreadMessage(threadId, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            thread.Join(2000);
            thread = null; hwnd = IntPtr.Zero;
            lock (gate) icons.Clear();
            // uygulamalar simgelerini yeniden Windows'a bildirsin (zaten iletiliyordu; yine de eksik kalmasın)
            AskAppsToReAdd();
        }

        static void Loop(ManualResetEvent ready)
        {
            try
            {
                threadId = GetCurrentThreadId();
                tbCreated = N.RegisterWindowMessage("TaskbarCreated");
                proc = WndProc;
                IntPtr inst = Marshal.GetHINSTANCE(typeof(TrayHost).Module);
                var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf(typeof(WNDCLASSEX)), lpfnWndProc = proc, hInstance = inst, lpszClassName = "Shell_TrayWnd" };
                RegisterClassEx(ref wc);
                hwnd = CreateWindowEx(0x08 | 0x80, "Shell_TrayWnd", "", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);   // TOPMOST | TOOLWINDOW, WS_POPUP, gizli
                if (hwnd == IntPtr.Zero) { DockWindow.Log("Tepsi penceresi açılamadı: " + Marshal.GetLastWin32Error()); ready.Set(); return; }
                KeepOnTop();
                SetTimer(hwnd, (IntPtr)1, 3000, IntPtr.Zero);   // z sırası
                SetTimer(hwnd, (IntPtr)2, 300, IntPtr.Zero);    // değişiklikleri panele bildir
                ready.Set();
                AskAppsToReAdd();
                DockWindow.Log("Tepsi: menü çubuğu tepsisi açıldı");
                MSG m;
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.hwnd == IntPtr.Zero && m.message == WM_CLOSE) break;
                    TranslateMessage(ref m); DispatchMessage(ref m);
                }
                DestroyWindow(hwnd);
                UnregisterClass("Shell_TrayWnd", inst);
            }
            catch (Exception ex) { DockWindow.Log("Tepsi: " + ex.Message); ready.Set(); }
            hwnd = IntPtr.Zero;
        }

        // Uygulamalar ilk bulunan Shell_TrayWnd'ye bildirir: bizimki en üstte (z sırasında önde) durmalı
        static void KeepOnTop()
        {
            if (FindWindow("Shell_TrayWnd", null) != hwnd) SetWindowPos(hwnd, (IntPtr)(-1), 0, 0, 0, 0, 0x01 | 0x02 | 0x10);   // HWND_TOPMOST, NOSIZE|NOMOVE|NOACTIVATE
        }

        // "Görev çubuğu yeniden oluştu" mesajı: uygulamalar simgelerini yeniden ekler (Frost'un ve Windows görev çubuğunun pencereleri hariç)
        static void AskAppsToReAdd()
        {
            uint msg = N.RegisterWindowMessage("TaskbarCreated");
            uint self = (uint)Process.GetCurrentProcess().Id;
            N.EnumWindows((h, l) =>
            {
                uint pid; N.GetWindowThreadProcessId(h, out pid);
                if (pid == self) return true;
                var sb = new StringBuilder(64); GetClassName(h, sb, 64);
                string c = sb.ToString();
                if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return true;
                PostMessage(h, msg, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        }

        static IntPtr Forward(IntPtr w, IntPtr l)
        {
            IntPtr r = IntPtr.Zero;
            IntPtr real = N.FindTaskbar();
            if (real != IntPtr.Zero) SendMessageTimeout(real, WM_COPYDATA, w, l, 0x2, 1500, out r);   // SMTO_ABORTIFHUNG
            return r;
        }

        static IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            try
            {
                if (m == WM_COPYDATA)
                {
                    var cds = (COPYDATASTRUCT)Marshal.PtrToStructure(l, typeof(COPYDATASTRUCT));
                    long kind = cds.dwData.ToInt64();
                    if (kind == 1 && cds.cbData >= 32)
                    {
                        Forward(w, l);   // Windows'un tepsisi de güncel kalsın
                        return Handle(cds) ? (IntPtr)1 : IntPtr.Zero;
                    }
                    if (kind == 3 && cds.cbData >= 40)
                    {
                        IntPtr r = GetRect(cds);
                        if (r != IntPtr.Zero) return r;
                    }
                    return Forward(w, l);   // appbar ve diğer kabuk mesajları olduğu gibi Windows'a
                }
                if (m == WM_TIMER) { if (w == (IntPtr)1) KeepOnTop(); else FlushChanged(); return IntPtr.Zero; }
                if (m == tbCreated && tbCreated != 0) { KeepOnTop(); return IntPtr.Zero; }
            }
            catch (Exception ex) { DockWindow.Log("Tepsi mesajı: " + ex.Message); }
            return DefWindowProc(h, m, w, l);
        }

        // SHELLTRAYDATA: int magic, uint NIM_*, ardından 32 bit tutamaçlı NOTIFYICONDATA
        static bool Handle(COPYDATASTRUCT cds)
        {
            IntPtr p = cds.lpData;
            int n = cds.cbData;
            uint nim = (uint)Marshal.ReadInt32(p, 4);
            const int B = 8;
            uint hWnd = (uint)Marshal.ReadInt32(p, B + 4), uID = (uint)Marshal.ReadInt32(p, B + 8), flags = (uint)Marshal.ReadInt32(p, B + 12);
            Guid guid = Guid.Empty; bool hasGuid = false;
            if ((flags & 0x20) != 0 && n >= B + 952)
            {
                var gb = new byte[16]; Marshal.Copy(IntPtr.Add(p, B + 936), gb, 0, 16);
                guid = new Guid(gb); hasGuid = guid != Guid.Empty;
            }
            string key = hasGuid ? guid.ToString() : hWnd + ":" + uID;
            lock (gate)
            {
                TrayIcon t;
                icons.TryGetValue(key, out t);
                if (nim == 2) { if (t != null) { icons.Remove(key); dirty = true; } return true; }   // NIM_DELETE
                if (nim == 4)                                                                             // NIM_SETVERSION
                {
                    if (t != null && n >= B + 804) t.version = (uint)Marshal.ReadInt32(p, B + 800);
                    return true;
                }
                if (nim != 0 && nim != 1) return true;                                                     // NIM_SETFOCUS vb.
                if (t == null)
                {
                    t = new TrayIcon { hWnd = hWnd, uID = uID, guid = guid, hasGuid = hasGuid, order = ++counter };
                    uint pid; N.GetWindowThreadProcessId((IntPtr)(int)hWnd, out pid);
                    t.pid = pid; t.exe = ExeOf(pid);
                    icons[key] = t;
                }
                t.hWnd = hWnd; t.uID = uID;
                if ((flags & 0x01) != 0) t.callback = (uint)Marshal.ReadInt32(p, B + 16);
                if ((flags & 0x02) != 0)
                {
                    uint hi = (uint)Marshal.ReadInt32(p, B + 20);
                    var img = IconImage(hi);
                    if (img != null) t.icon = img;
                }
                if ((flags & 0x04) != 0 && n >= B + 24 + 256) t.tip = (Marshal.PtrToStringUni(IntPtr.Add(p, B + 24), 128) ?? "").Split('\0')[0].Trim();
                if ((flags & 0x08) != 0 && n >= B + 288)
                {
                    uint state = (uint)Marshal.ReadInt32(p, B + 280), mask = (uint)Marshal.ReadInt32(p, B + 284);
                    if ((mask & 1) != 0) t.hidden = (state & 1) != 0;   // NIS_HIDDEN
                }
                if (t.name == null || (flags & 0x04) != 0) t.name = NameOf(t);
                dirty = true;
            }
            return true;
        }

        // Shell_NotifyIconGetRect: uygulama simgesinin yerini sorar (açılır penceresini yanına koymak için)
        static IntPtr GetRect(COPYDATASTRUCT cds)
        {
            IntPtr p = cds.lpData;
            int msg = Marshal.ReadInt32(p, 4);
            uint hWnd = (uint)Marshal.ReadInt32(p, 16), uID = (uint)Marshal.ReadInt32(p, 20);
            var gb = new byte[16]; Marshal.Copy(IntPtr.Add(p, 24), gb, 0, 16);
            var guid = new Guid(gb);
            bool known;
            lock (gate) known = icons.ContainsKey(guid != Guid.Empty ? guid.ToString() : hWnd + ":" + uID);
            if (!known || Anchor.Width == 0) return IntPtr.Zero;
            var a = Anchor;
            if (msg == 1) return MakeLong(a.X, a.Y);
            if (msg == 2) return MakeLong(a.X + a.Width, a.Y + a.Height);
            return IntPtr.Zero;
        }

        static IntPtr MakeLong(int lo, int hi) { return (IntPtr)((hi << 16) | (lo & 0xFFFF)); }

        static ImageSource IconImage(uint handle)
        {
            if (handle == 0) return null;
            IntPtr c = CopyIcon((IntPtr)(int)handle);
            if (c == IntPtr.Zero) return null;
            try
            {
                var s = Imaging.CreateBitmapSourceFromHIcon(c, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            catch { return null; }
            finally { DestroyIcon(c); }
        }

        static string ExeOf(uint pid)
        {
            IntPtr hp = OpenProcess(0x1000, false, pid);
            if (hp == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return N.QueryFullProcessImageName(hp, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(hp); }
        }

        static string NameOf(TrayIcon t)
        {
            string first = (t.tip ?? "").Split('\n')[0].Trim();
            if (t.exe == null) return first.Length > 0 ? first : L.T("Uygulama", "App");
            string f = System.IO.Path.GetFileName(t.exe).ToLowerInvariant();
            if ((f == "explorer.exe" || f == "rundll32.exe" || f == "svchost.exe") && first.Length > 0) return first;   // Windows'un kendi simgeleri: ipucu daha açıklayıcı
            string desc = DockWindow.FileDesc(t.exe);
            // "EpicGamesLauncher", "PCAsistan", "ollama app", "… notification icon" gibi dosya açıklamaları yerine
            // ipucundaki daha okunaklı ad ("Epic Games Başlatıcısı", "PC Asistan", "Ollama", "Windows Güvenliği")
            string tipName = first.Split(new[] { " - " }, StringSplitOptions.None)[0].Trim();
            if (tipName.Length > 0 && tipName.Length <= 40)
            {
                string d = desc.ToLowerInvariant();
                bool ugly = !desc.Contains(" ") || d.EndsWith(" app") || d.Contains("notification") || d.Contains("tray");
                if (ugly && (d.Contains("notification") || CommonPrefix(Letters(desc), Letters(tipName)) >= 3)) return tipName;
            }
            return desc;
        }

        static string Letters(string s) { return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        static int CommonPrefix(string a, string b) { int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; return i; }

        // ipucu da adı da olmayan Windows simgeleri (ör. boş güç simgesi) listede anlamsız
        static bool Meaningless(TrayIcon i)
        {
            string f = i.exe == null ? "" : System.IO.Path.GetFileName(i.exe).ToLowerInvariant();
            return f == "explorer.exe" && string.IsNullOrWhiteSpace(i.tip);
        }

        static void FlushChanged()
        {
            if (!dirty) return;
            dirty = false;
            var c = Changed; if (c != null) c();
        }

        // Tıklamayı uygulamanın kendi tepsi mesajıyla iletir; uygulama sanki görev çubuğundaki simgesine tıklanmış gibi davranır
        public static void Click(TrayIcon t, bool right, int x, int y)
        {
            if (t == null || t.callback == 0) return;
            N.AllowSetForegroundWindow(t.pid);
            IntPtr h = (IntPtr)(int)t.hWnd;
            Action<uint> send = msg =>
            {
                if (t.version >= 4) SendNotifyMessage(h, t.callback, MakeLong(x, y), MakeLong((int)msg, (int)t.uID));
                else SendNotifyMessage(h, t.callback, (IntPtr)(int)t.uID, (IntPtr)(int)msg);
            };
            if (right) { send(0x204); send(0x205); if (t.version >= 3) send(0x7B); }   // RBUTTONDOWN, RBUTTONUP, CONTEXTMENU
            else { send(0x201); send(0x202); if (t.version >= 3) send(0x400); }         // LBUTTONDOWN, LBUTTONUP, NIN_SELECT
        }
    }

    // Menü çubuğundaki tepsi düğmesinin açtığı panel
    public class TrayPanel : FrostPanel
    {
        readonly StackPanel list;
        readonly TextBlock count;
        const double W = 300;

        public TrayPanel(DockWindow d) : base(d, "Frost Tepsi")
        {
            var root = new StackPanel { Width = W, Margin = new Thickness(0, 10, 0, 8) };
            var head = new Grid { Margin = new Thickness(16, 0, 16, 6) };
            head.Children.Add(T(L.T("Arka planda çalışanlar", "Running in the background"), 13.5, fg, FontWeights.SemiBold));
            count = T("", 12, fg2, FontWeights.Normal); count.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(count);
            root.Children.Add(head);
            list = new StackPanel { Margin = new Thickness(6, 0, 6, 0) };
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = SystemParameters.PrimaryScreenHeight * 0.6 });
            var hint = T(L.T("Tıkla: aç   ·   Sağ tıkla: menü", "Click: open   ·   Right-click: menu"), 11.5, fg2, FontWeights.Normal);
            hint.HorizontalAlignment = HorizontalAlignment.Center; hint.Margin = new Thickness(0, 6, 0, 0); hint.Tag = "hint";
            root.Children.Add(hint);
            frame.Child = root;
            TrayHost.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (IsOpen) Build(); }));
        }

        public void Toggle(double x)
        {
            if (IsOpen) { HidePanel(); return; }
            ShowAt(x, 36);
        }

        protected override void OnBeforeShow() { Build(); }

        void Build()
        {
            list.Children.Clear();
            var items = TrayHost.Snapshot();
            count.Text = items.Count > 0 ? items.Count.ToString() : "";
            count.Foreground = fg2;
            ((TextBlock)((Grid)((StackPanel)frame.Child).Children[0]).Children[0]).Foreground = fg;
            foreach (var c in ((StackPanel)frame.Child).Children) { var tb = c as TextBlock; if (tb != null && "hint".Equals(tb.Tag)) { tb.Foreground = fg2; tb.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed; } }
            if (items.Count == 0)
            {
                var e = T(L.T("Simgesi olan arka plan uygulaması yok", "No background apps with an icon"), 12.5, fg2, FontWeights.Normal);
                e.Margin = new Thickness(10, 8, 10, 8); e.HorizontalAlignment = HorizontalAlignment.Center;
                list.Children.Add(e);
                return;
            }
            foreach (var t in items.OrderBy(i => i.name, StringComparer.CurrentCultureIgnoreCase)) list.Children.Add(Row(t));
        }

        FrameworkElement Row(TrayIcon t)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var img = new Image { Source = t.icon, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            g.Children.Add(img);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(T(t.name, 13, fg, FontWeights.Normal));
            string sub = string.Join(" · ", (t.tip ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0 && !s.Equals(t.name, StringComparison.CurrentCultureIgnoreCase)));
            if (sub.StartsWith(t.name + " - ")) sub = sub.Substring(t.name.Length + 3);
            if (sub.Length > 0) tx.Children.Add(T(sub, 11.5, fg2, FontWeights.Normal));
            Grid.SetColumn(tx, 1); g.Children.Add(tx);
            var b = new Border { Child = g, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            b.MouseEnter += (s, e) => b.Background = hover;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.ToolTip = string.IsNullOrEmpty(t.tip) ? null : t.tip;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; Send(t, false); };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Send(t, true); };
            return b;
        }

        void Send(TrayIcon t, bool right)
        {
            POINT p; N.GetCursorPos(out p);
            N.AllowSetForegroundWindow(t.pid);   // panel kapanmadan önce: uygulama penceresini/menüsünü öne getirebilsin
            HideThen(() => TrayHost.Click(t, right, p.X, p.Y));
        }
    }
}

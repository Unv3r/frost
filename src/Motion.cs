// Hareket: pencere küçülürken Dock'taki simgesine akarak inen animasyon ve odak karartma.
// Küçültme animasyonu açıkken Windows'un kendi küçültme/büyütme animasyonu (yalnızca bu oturum için) kapatılır, Frost kapanınca geri açılır.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    public class MinimizeEffect
    {
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct ANIMATIONINFO { public int cbSize, iMinAnimate; }
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int p, ref ANIMATIONINFO v, int f);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int s);

        class Snap { public BitmapSource img; public RECT rect; public DateTime at; }

        readonly DockWindow dock;
        readonly WinEventProc proc;
        readonly Dictionary<IntPtr, Snap> snaps = new Dictionary<IntPtr, Snap>();
        readonly HashSet<IntPtr> skip = new HashSet<IntPtr>();
        readonly DispatcherTimer timer;
        IntPtr hook, lastFg;
        int origAnim = -1;
        volatile bool capturing;
        GenieOverlay overlay;
        bool on;

        public MinimizeEffect(DockWindow d)
        {
            dock = d;
            proc = OnEvent;
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (s, e) => Tick();
        }

        public bool On { get { return on; } }

        public void Enable()
        {
            if (on) return;
            on = true;
            hook = SetWinEventHook(0x16, 0x16, IntPtr.Zero, proc, 0, 0, 0x2);   // EVENT_SYSTEM_MINIMIZESTART, kendi süreci hariç
            var ai = new ANIMATIONINFO { cbSize = 8 };
            if (SystemParametersInfo(0x48, 8, ref ai, 0)) { origAnim = ai.iMinAnimate; if (ai.iMinAnimate != 0) { ai.iMinAnimate = 0; SystemParametersInfo(0x49, 8, ref ai, 0x2); } }   // yalnızca bu oturum (dosyaya yazılmaz)
            timer.Start();
        }

        public void Disable()
        {
            if (!on) return;
            on = false;
            timer.Stop();
            if (hook != IntPtr.Zero) { UnhookWinEvent(hook); hook = IntPtr.Zero; }
            if (origAnim > 0) { var ai = new ANIMATIONINFO { cbSize = 8, iMinAnimate = origAnim }; SystemParametersInfo(0x49, 8, ref ai, 0x2); }
            origAnim = -1;
            snaps.Clear();
            if (overlay != null) { try { overlay.Close(); } catch { } overlay = null; }
        }

        // Sahne Yöneticisi gibi Frost'un kendi küçültmeleri animasyonsuz olsun
        public void Skip(IntPtr h) { skip.Add(h); }
        public BitmapSource SnapshotOf(IntPtr h) { Snap s; return snaps.TryGetValue(h, out s) ? s.img : null; }

        // Öndeki pencerenin son görüntüsü arka planda tutulur (küçülünce artık yakalanamaz)
        int tick;
        void Tick()
        {
            IntPtr fg = N.GetForegroundWindow();
            bool changed = fg != lastFg; lastFg = fg;
            if (!changed && ++tick % 5 != 0) return;   // değişmediyse 2,5 sn'de bir
            Capture(fg, changed ? 250 : 0);
            foreach (var k in snaps.Keys.Where(k => !N.IsWindow(k)).ToList()) snaps.Remove(k);
        }

        void Capture(IntPtr h, int delay)
        {
            if (capturing || h == IntPtr.Zero || N.IsIconic(h) || !N.IsWindowVisible(h)) return;
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            if (pid == dock.SelfPid) return;
            var c = new System.Text.StringBuilder(64); N.GetClassName(h, c, 64);
            string cls = c.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return;
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0 && !N.GetWindowRect(h, out r)) return;
            if (r.Right - r.Left < 80 || r.Bottom - r.Top < 60) return;
            capturing = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (delay > 0) Thread.Sleep(delay);
                    if (N.IsIconic(h)) return;
                    var img = Screenshots.CaptureWindow(h);
                    if (img == null) return;
                    double k = Math.Min(1, 1600.0 / img.PixelWidth);
                    BitmapSource small = img;
                    if (k < 1) { var wb = new WriteableBitmap(new TransformedBitmap(img, new ScaleTransform(k, k))); wb.Freeze(); small = wb; }
                    dock.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        while (snaps.Count > 16) snaps.Remove(snaps.OrderBy(x => x.Value.at).First().Key);
                        snaps[h] = new Snap { img = small, rect = r, at = DateTime.Now };
                    }));
                }
                catch { }
                finally { capturing = false; }
            });
        }

        void OnEvent(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || !on) return;
            if (skip.Remove(h)) return;
            try
            {
                Snap s;
                dock.PrepareMinimized(h);   // küçültülenler köşesi açıksa kutucuk hemen eklenir
                if (!snaps.TryGetValue(h, out s)) return;   // görüntüsü yoksa animasyon yok (Windows'unki de kapalı: anında küçülür)
                var target = dock.IconRectFor(h);
                Play(s.img, s.rect, target, false, null);
            }
            catch (Exception ex) { DockWindow.Log("Küçültme animasyonu: " + ex.Message); }
        }

        // Dock'tan geri açarken: önce simgeden pencereye büyüme, sonra pencere görünür
        public bool Restore(IntPtr h, Action show)
        {
            Snap s;
            if (!on || !snaps.TryGetValue(h, out s)) return false;
            var target = dock.IconRectFor(h);
            Play(s.img, s.rect, target, true, show);
            return true;
        }

        void Play(BitmapSource img, RECT from, Rect target, bool reverse, Action done)
        {
            if (overlay == null) overlay = new GenieOverlay();
            overlay.Run(img, from, target, reverse, done);
        }

        // Test: verilen pencerenin görüntüsünü alıp animasyonu oynatır (pencereyi küçültmeden)
        public void Test(IntPtr h, bool reverse)
        {
            var img = Screenshots.CaptureWindow(h);
            RECT r; if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) N.GetWindowRect(h, out r);
            if (img != null) Play(img, r, dock.IconRectFor(h), reverse, null);
        }
    }

    // Tüm ekranı kaplayan, saydam ve tıklamaları engellemeyen animasyon katmanı
    public class GenieOverlay : Window
    {
        const int Strips = 110;
        readonly Canvas canvas = new Canvas();
        readonly List<Rectangle> rects = new List<Rectangle>();
        IntPtr hwnd;
        double dpi = 1, ox, oy;
        DateTime start; double dur;
        RECT from; Rect to; bool reverse; Action done; bool running;

        public GenieOverlay()
        {
            Title = "Frost Animasyon";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            Content = canvas;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000 | 0x20);   // araç, odak almaz, tıklamayı geçirir
                var src = HwndSource.FromHwnd(hwnd);
                MB.PrepareGlass(src, true);
                src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x84) { handled = true; return (IntPtr)(-1); }   // HTTRANSPARENT
                    return IntPtr.Zero;
                });
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            };
            for (int i = 0; i < Strips; i++) { var r = new Rectangle(); rects.Add(r); canvas.Children.Add(r); }
        }

        public void Run(BitmapSource img, RECT f, Rect target, bool rev, Action onDone)
        {
            if (running) { running = false; CompositionTarget.Rendering -= Frame; if (done != null) { var d0 = done; done = null; d0(); } }
            from = f; to = target; reverse = rev; done = onDone;
            // katman: sanal ekranın tamamı
            double vx = SystemParameters.VirtualScreenLeft, vy = SystemParameters.VirtualScreenTop;
            Left = vx; Top = vy; Width = SystemParameters.VirtualScreenWidth; Height = SystemParameters.VirtualScreenHeight;
            if (!IsVisible) Show();
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            ox = vx * dpi; oy = vy * dpi;
            for (int i = 0; i < Strips; i++)
            {
                var b = new ImageBrush(img) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = new Rect(0, i / (double)Strips, 1, 1.0 / Strips + 0.002), Stretch = Stretch.Fill };
                b.Freeze();
                rects[i].Fill = b;
            }
            dur = rev ? 380 : 430;
            start = DateTime.Now;
            running = true;
            Frame(null, null);
            CompositionTarget.Rendering += Frame;
        }

        static double Ease(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }

        void Frame(object s, EventArgs e)
        {
            if (!running) return;
            double t = (DateTime.Now - start).TotalMilliseconds / dur;
            bool end = t >= 1;
            t = Math.Min(1, t);
            double p = reverse ? 1 - t : t;   // 0 = pencere, 1 = simge
            double fx = from.Left, fy = from.Top, fw = from.Right - from.Left, fh = from.Bottom - from.Top;
            double tx = to.X, ty = to.Y, tw = to.Width, th = to.Height;
            double tcx = tx + tw / 2;
            double squeeze = Ease(p / 0.45);              // önce yanlar daralır
            double slide = Ease((p - 0.2) / 0.8);         // sonra aşağı akar
            for (int i = 0; i < Strips; i++)
            {
                double v = i / (double)Strips, v2 = (i + 1) / (double)Strips;
                double y = fy + fh * v + ((ty + th * v) - (fy + fh * v)) * slide;
                double y2 = fy + fh * v2 + ((ty + th * v2) - (fy + fh * v2)) * slide;
                // şeridin ekrandaki konumu simgeye ne kadar yakınsa o kadar dar (huni)
                double k = Math.Max(0, Math.Min(1, (y - fy) / Math.Max(1, ty - fy)));
                double funnel = Ease(k) * squeeze;
                double narrow = Math.Max(funnel, slide);
                double left = fx + (tx - fx) * narrow, right = fx + fw + (tx + tw - fx - fw) * narrow;
                var r = rects[i];
                Canvas.SetLeft(r, (left - ox) / dpi); Canvas.SetTop(r, (y - oy) / dpi);
                r.Width = Math.Max(0.5, (right - left) / dpi); r.Height = Math.Max(0.5, (y2 - y) / dpi + 0.6);
                r.Opacity = p > 0.92 ? Math.Max(0, (1 - p) / 0.08) : 1;
            }
            if (!end) return;
            running = false;
            CompositionTarget.Rendering -= Frame;
            var d = done; done = null;
            if (d != null) d();
            // pencere çizilene kadar son kare bir an kalsın
            var hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(reverse ? 90 : 10) };
            hide.Tick += (s2, e2) => { hide.Stop(); if (!running) { foreach (var r in rects) r.Fill = null; Hide(); } };
            hide.Start();
        }
    }

    // Odak karartma: öndeki pencere dışındaki her şey kararır ve bulanıklaşır. Karartılmış yere tıklamak o pencereyi öne getirir.
    public class FocusDim : Window
    {
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);

        readonly DockWindow dock;
        readonly DispatcherTimer timer;
        IntPtr hwnd, target;
        bool on, blur;
        int tick;
        readonly Border shade;

        public bool On { get { return on; } }

        public FocusDim(DockWindow d)
        {
            dock = d;
            Title = "Frost Odak Karartma";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            shade = new Border { Background = new SolidColorBrush(Color.FromArgb(0x00, 0, 0, 0)) };
            Content = shade;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000);   // araç, odak almaz
                var src = HwndSource.FromHwnd(hwnd);
                MB.PrepareGlass(src, true);
                src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x21) { handled = true; return (IntPtr)3; }   // MA_NOACTIVATE
                    return IntPtr.Zero;
                });
            };
            MouseLeftButtonDown += (s, e) => ClickThrough();
            MouseRightButtonDown += (s, e) => ClickThrough();
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += (s, e) => Tick();
        }

        public void Enable(bool withBlur)
        {
            blur = withBlur;
            Left = SystemParameters.VirtualScreenLeft; Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth; Height = SystemParameters.VirtualScreenHeight;
            if (!on)
            {
                on = true; target = IntPtr.Zero;
                timer.Start();
                Tick();
            }
            ApplyLook();
        }

        void ApplyLook()
        {
            shade.Background = new SolidColorBrush(Color.FromArgb(blur ? (byte)0x10 : (byte)0x78, 0, 0, 0));
            if (hwnd == IntPtr.Zero) return;
            if (blur) MB.ApplyAcrylic(hwnd, true, unchecked((int)0x50101010));
            else NoBlur();
        }

        void NoBlur()
        {
            // akriliği kapat: ACCENT_DISABLED
            try { MB.DisableAccent(hwnd); } catch { }
        }

        public void Disable()
        {
            if (!on) return;
            on = false; timer.Stop(); Hide(); target = IntPtr.Zero;
        }

        bool AppWindow(IntPtr h)
        {
            if (h == IntPtr.Zero || h == hwnd || !N.IsWindowVisible(h)) return false;
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            if (pid == dock.SelfPid) return false;
            var c = new System.Text.StringBuilder(64); N.GetClassName(h, c, 64);
            string cls = c.ToString();
            return cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd" && cls != "Shell_SecondaryTrayWnd";
        }

        void Tick()
        {
            if (!on) return;
            IntPtr fg = N.GetForegroundWindow();
            uint pid; N.GetWindowThreadProcessId(fg, out pid);
            if (pid == dock.SelfPid) return;   // Frost panelleri: olduğu gibi kalsın
            var c = new System.Text.StringBuilder(64); N.GetClassName(fg, c, 64);
            string cls = c.ToString();
            if (cls == "Progman" || cls == "WorkerW" || fg == IntPtr.Zero) { if (IsVisible) Hide(); target = IntPtr.Zero; return; }   // masaüstü
            if (!AppWindow(fg)) return;
            IntPtr root = GetAncestor(fg, 3);   // GA_ROOTOWNER: iletişim kutusu sahibinin üstünde kalır
            if (root == IntPtr.Zero) root = fg;
            if (N.IsIconic(root)) return;
            bool show = !IsVisible;
            if (show) { Show(); ApplyLook(); }
            if (root != target || show || ++tick % 7 == 0 || GetWindow(hwnd, 3) != root && !OwnedBy(GetWindow(hwnd, 3), root))
            {
                target = root;
                N.SetWindowPos(hwnd, root, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // hedef pencerenin hemen altına
            }
        }

        bool OwnedBy(IntPtr h, IntPtr root) { return h != IntPtr.Zero && GetAncestor(h, 3) == root; }

        // Karartılmış alana tıklanınca altındaki pencere öne gelir
        void ClickThrough()
        {
            POINT p; N.GetCursorPos(out p);
            IntPtr hit = IntPtr.Zero;
            IntPtr h = GetWindow(hwnd, 2);   // GW_HWNDNEXT: katmanın altındaki pencereler sırayla
            while (h != IntPtr.Zero)
            {
                RECT r;
                if (N.IsWindowVisible(h) && !N.IsIconic(h) && N.GetWindowRect(h, out r) && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom)
                {
                    int cloaked; N.DwmGetWindowAttribute(h, 14, out cloaked, 4);
                    var c = new System.Text.StringBuilder(64); N.GetClassName(h, c, 64);
                    if (cloaked == 0 && (N.GetWindowLong(h, -20) & 0x20) == 0) { hit = h; if (c.ToString() == "Progman" || c.ToString() == "WorkerW") hit = IntPtr.Zero; break; }
                }
                h = GetWindow(h, 2);
            }
            if (hit != IntPtr.Zero) DockWindow.ForceForeground(GetAncestor(hit, 2) != IntPtr.Zero ? GetAncestor(hit, 2) : hit);
            else { Hide(); target = IntPtr.Zero; }   // masaüstüne tıklandı
        }
    }
}

// Kenara sürükleyerek yerleştirme: bir pencere fareyle ekranın sol/sağ kenarına, köşelerine ya da üst
// kenarına sürüklenince Frost, pencerenin alacağı yeri yumuşakça büyüyen cam bir çerçeveyle önceden
// gösterir; bırakınca pencere oraya kayar (sol/sağ yarı, dört çeyrek, üst kenar = ekranı doldur).
// Yerleştirilmiş pencere tekrar sürüklenince önceki boyutuna döner.
// Açıkken Windows'un kendi "kenara sürükleyince yerleştir" davranışı yalnızca bu oturum için kapatılır
// (Win+ok tuşları, büyütülmüş pencereyi sürükleyip küçültme gibi diğer yerleştirme özellikleri yerinde kalır);
// kapatınca ya da Frost kapanınca eski hâline döner.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Frost
{
    public class DragSnap
    {
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int p, out int v, int f);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfo")] static extern bool SystemParametersSet(int a, int p, IntPtr v, int f);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);

        public enum Zone { None, Left, Right, Max, TopLeft, TopRight, BottomLeft, BottomRight }

        class Placed { public RECT snapped; public int w, h; }

        readonly DockWindow dock;
        readonly WinEventProc proc;
        readonly DispatcherTimer timer;
        readonly Dictionary<IntPtr, Placed> placed = new Dictionary<IntPtr, Placed>();
        IntPtr hook, target;
        Zone zone = Zone.None;
        RECT zoneRect;             // pencerenin görünür kenarlarıyla hedef (fiziksel piksel)
        IntPtr zoneMon;
        bool restoreAtEnd; double grabFrac;
        int origDockMoving = -1;
        bool on;
        SnapOverlay overlay;

        public DragSnap(DockWindow d)
        {
            dock = d;
            proc = OnEvent;
            timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
            timer.Tick += (s, e) => Track();
        }

        public bool On { get { return on; } }

        public void Enable()
        {
            if (on) return;
            on = true;
            // EVENT_SYSTEM_MOVESIZESTART..END, kendi süreci hariç
            hook = SetWinEventHook(0x000A, 0x000B, IntPtr.Zero, proc, 0, 0, 0x2);
            int v;
            if (SystemParametersInfo(0x0090, 0, out v, 0))   // SPI_GETDOCKMOVING
            {
                origDockMoving = v != 0 ? 1 : 0;
                if (v != 0) SetDockMoving(false);
            }
        }

        public void Disable()
        {
            if (!on) return;
            on = false;
            timer.Stop();
            if (hook != IntPtr.Zero) { UnhookWinEvent(hook); hook = IntPtr.Zero; }
            if (origDockMoving == 1) SetDockMoving(true);
            origDockMoving = -1;
            target = IntPtr.Zero; zone = Zone.None;
            placed.Clear();
            if (overlay != null) { try { overlay.Close(); } catch { } overlay = null; }
        }

        // SPI_SETDOCKMOVING; yalnızca bu oturum (dosyaya yazılmaz), SPIF_SENDCHANGE
        static void SetDockMoving(bool v) { SystemParametersSet(0x0091, v ? 1 : 0, (IntPtr)(v ? 1 : 0), 0x2); }

        public static bool WindowsDockMoving { get { int v; return SystemParametersInfo(0x0090, 0, out v, 0) && v != 0; } }

        void OnEvent(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || h == IntPtr.Zero) return;
            if (ev == 0x000A) Begin(h);
            else if (ev == 0x000B && h == target) End();
        }

        // ---------------------------------------------------------- sürükleme başı
        void Begin(IntPtr h)
        {
            if (target != IntPtr.Zero) End();
            SnapAssist.Close2();
            if (GetAncestor(h, 2) != h || !N.IsWindowVisible(h) || N.IsIconic(h)) return;   // GA_ROOT
            int style = N.GetWindowLong(h, -16);
            if ((style & 0x00C00000) != 0x00C00000 || (style & 0x00040000) == 0) return;    // başlıklı ve boyutlanabilir pencereler
            if ((N.GetWindowLong(h, -20) & 0x80) != 0) return;                               // araç penceresi
            int cloaked; if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return;
            POINT p; if (!N.GetCursorPos(out p)) return;
            RECT vr = Visible(h);
            // fare görünür çerçevenin içindeyse taşınıyor; kenarında ya da dışında (görünmez kenarlık) boyutlanıyor
            bool moving = N.IsZoomed(h) || (p.X >= vr.Left + 6 && p.X < vr.Right - 6 && p.Y >= vr.Top + 4 && p.Y < vr.Bottom - 6);
            if (!moving) return;
            target = h; zone = Zone.None; restoreAtEnd = false;

            Placed pl;
            if (placed.TryGetValue(h, out pl))
            {
                RECT wr; N.GetWindowRect(h, out wr);
                if (N.IsZoomed(h) || !Same(wr, pl.snapped)) placed.Remove(h);
                else
                {
                    // yerleştirilmiş pencere sürükleniyor: önceki boyutuna dön. Fare yeni genişliğin içinde kalıyorsa
                    // hemen (sol kenar yerinde), kalmıyorsa bırakınca tutulan noktaya göre.
                    int grab = p.X - wr.Left;
                    grabFrac = (double)grab / Math.Max(1, wr.Right - wr.Left);
                    if (grab < pl.w - 60) N.SetWindowPos(h, IntPtr.Zero, 0, 0, pl.w, pl.h, 0x0002 | 0x0004 | 0x0010);   // NOMOVE NOZORDER NOACTIVATE
                    else restoreAtEnd = true;
                    if (!restoreAtEnd) placed.Remove(h);
                }
            }
            timer.Start();
        }

        // ---------------------------------------------------------- sürükleme sırasında
        void Track()
        {
            if (target == IntPtr.Zero || !N.IsWindow(target)) { timer.Stop(); target = IntPtr.Zero; ShowZone(Zone.None, new RECT(), IntPtr.Zero); return; }
            POINT p; if (!N.GetCursorPos(out p)) return;
            IntPtr mon; RECT r;
            Zone z = ZoneAt(p, out mon, out r);
            if (z != zone || mon != zoneMon) ShowZone(z, r, mon);
        }

        public static Zone ZoneAt(POINT p, out IntPtr mon, out RECT rect)
        {
            rect = new RECT();
            mon = MonitorFromPoint(p, 2);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!N.GetMonitorInfo(mon, ref mi)) return Zone.None;
            RECT m = mi.rcMonitor, wa = mi.rcWork;
            // yalnızca dış kenarlar: yanında başka ekran olan kenar bölge sayılmaz
            bool left = p.X <= m.Left + 1 && !Neighbour(m.Left - 2, p.Y);
            bool right = p.X >= m.Right - 2 && !Neighbour(m.Right + 1, p.Y);
            bool top = p.Y <= m.Top + 1 && !Neighbour(p.X, m.Top - 2);
            int band = (int)((m.Bottom - m.Top) * 0.14), side = (int)((m.Right - m.Left) * 0.08);
            Zone z = Zone.None;
            if (left) z = p.Y < m.Top + band ? Zone.TopLeft : p.Y > m.Bottom - band ? Zone.BottomLeft : Zone.Left;
            else if (right) z = p.Y < m.Top + band ? Zone.TopRight : p.Y > m.Bottom - band ? Zone.BottomRight : Zone.Right;
            else if (top) z = p.X < m.Left + side ? Zone.TopLeft : p.X > m.Right - side ? Zone.TopRight : Zone.Max;
            if (z != Zone.None) rect = Layout(z, wa);
            return z;
        }

        static bool Neighbour(int x, int y) { return MonitorFromPoint(new POINT { X = x, Y = y }, 0) != IntPtr.Zero; }   // MONITOR_DEFAULTTONULL

        public static RECT Layout(Zone z, RECT wa)
        {
            int mx = wa.Left + (wa.Right - wa.Left) / 2, my = wa.Top + (wa.Bottom - wa.Top) / 2;
            switch (z)
            {
                case Zone.Left: return new RECT { Left = wa.Left, Top = wa.Top, Right = mx, Bottom = wa.Bottom };
                case Zone.Right: return new RECT { Left = mx, Top = wa.Top, Right = wa.Right, Bottom = wa.Bottom };
                case Zone.TopLeft: return new RECT { Left = wa.Left, Top = wa.Top, Right = mx, Bottom = my };
                case Zone.TopRight: return new RECT { Left = mx, Top = wa.Top, Right = wa.Right, Bottom = my };
                case Zone.BottomLeft: return new RECT { Left = wa.Left, Top = my, Right = mx, Bottom = wa.Bottom };
                case Zone.BottomRight: return new RECT { Left = mx, Top = my, Right = wa.Right, Bottom = wa.Bottom };
                default: return wa;
            }
        }

        void ShowZone(Zone z, RECT r, IntPtr mon)
        {
            zone = z; zoneRect = r; zoneMon = mon;
            if (z == Zone.None) { if (overlay != null) overlay.Vanish(); return; }
            if (overlay == null) overlay = new SnapOverlay();
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!N.GetMonitorInfo(mon, ref mi)) return;
            RECT from = target != IntPtr.Zero ? Visible(target) : r;
            overlay.Present(mi.rcWork, from, r, target, dock.IsDark);
        }

        // ---------------------------------------------------------- bırakınca
        void End()
        {
            IntPtr h = target; target = IntPtr.Zero;
            timer.Stop();
            Zone z = zone; RECT r = zoneRect;
            ShowZone(Zone.None, new RECT(), IntPtr.Zero);
            if (h == IntPtr.Zero || !N.IsWindow(h)) return;
            if (z != Zone.None) { Apply(h, z, r, true); return; }
            Placed pl;
            if (restoreAtEnd && placed.TryGetValue(h, out pl))
            {
                placed.Remove(h);
                RECT wr; N.GetWindowRect(h, out wr);
                POINT p; N.GetCursorPos(out p);
                if (wr.Right - wr.Left == pl.snapped.Right - pl.snapped.Left && wr.Bottom - wr.Top == pl.snapped.Bottom - pl.snapped.Top)
                {
                    int x = p.X - (int)Math.Round(grabFrac * pl.w);
                    N.SetWindowPos(h, IntPtr.Zero, x, wr.Top, pl.w, pl.h, 0x0004 | 0x0010);
                }
            }
        }

        public void Apply(IntPtr h, Zone z, RECT r, bool offer)
        {
            if (offer) SnapAssist.Close2();
            if (z == Zone.Max) { placed.Remove(h); N.ShowWindow(h, 3); return; }   // SW_MAXIMIZE: Windows'un kendi büyütmesi
            if (N.IsZoomed(h)) N.ShowWindow(h, 9);
            RECT wr; N.GetWindowRect(h, out wr);
            RECT vr = Visible(h);
            int l = vr.Left - wr.Left, t = vr.Top - wr.Top, rr = wr.Right - vr.Right, b = wr.Bottom - vr.Bottom;
            var to = new RECT { Left = r.Left - l, Top = r.Top - t, Right = r.Right + rr, Bottom = r.Bottom + b };
            Placed old;
            int ow = wr.Right - wr.Left, oh = wr.Bottom - wr.Top;
            if (placed.TryGetValue(h, out old)) { ow = old.w; oh = old.h; }   // çeyrekten yarıya geçince ilk boyut kalsın
            placed[h] = new Placed { snapped = to, w = ow, h = oh };
            MenuBarWindow.AnimateWindow(h, wr, to);
            if (placed.Count > 64) placed.Clear();
            if (offer && dock.Config.snapAssist && (z == Zone.Left || z == Zone.Right)) OfferOther(h, z, r);
        }

        // Diğer yarı önerisi: yerleşme animasyonu bitince boş yarıda açık pencereler
        void OfferOther(IntPtr h, Zone z, RECT r)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            IntPtr mon = MonitorFromPoint(new POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, 2);
            if (!N.GetMonitorInfo(mon, ref mi)) return;
            Zone other = z == Zone.Left ? Zone.Right : Zone.Left;
            RECT or = Layout(other, mi.rcWork);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(MenuBarWindow.AnimateWindows ? 250 : 40) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                if (target != IntPtr.Zero || !N.IsWindow(h)) return;   // bu arada yeni bir sürükleme başladıysa sorma
                try { SnapAssist.Offer(dock, this, h, other, or); } catch (Exception ex) { DockWindow.Log("Diğer yarı önerisi: " + ex.Message); }
            };
            t.Start();
        }

        public void TestShow(Zone z)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            IntPtr mon = MonitorFromPoint(new POINT { X = 0, Y = 0 }, 1);
            if (!N.GetMonitorInfo(mon, ref mi)) return;
            target = IntPtr.Zero;
            ShowZone(z, z == Zone.None ? new RECT() : Layout(z, mi.rcWork), mon);
            if (overlay != null) DockWindow.Log("Önizleme: " + overlay.Describe());
        }

        static RECT Visible(IntPtr h)
        {
            RECT wr, vr;
            N.GetWindowRect(h, out wr);
            if (N.DwmGetWindowRect(h, 9, out vr, Marshal.SizeOf(typeof(RECT))) != 0) vr = wr;
            return vr;
        }

        static bool Same(RECT a, RECT b)
        {
            return Math.Abs(a.Left - b.Left) <= 2 && Math.Abs(a.Top - b.Top) <= 2 && Math.Abs(a.Right - b.Right) <= 2 && Math.Abs(a.Bottom - b.Bottom) <= 2;
        }
    }

    // Hedefi gösteren cam çerçeve: çalışma alanını kaplayan, tıklamaları geçiren şeffaf bir pencere;
    // çerçeve sürüklenen pencerenin hemen altında durur.
    class SnapOverlay : Window
    {
        readonly Canvas canvas = new Canvas();
        readonly Border box;
        IntPtr hwnd;
        RECT area;
        Rect cur = Rect.Empty;
        Rect animFrom, animTo;
        Stopwatch clock;
        bool hooked, vanishing;

        public SnapOverlay()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = false; ResizeMode = ResizeMode.NoResize;
            Title = "Frost Yerleştirme";
            Left = -20000; Top = -20000; Width = 10; Height = 10;
            box = new Border
            {
                CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 0, Opacity = 0.35, Color = Colors.Black }
            };
            canvas.Children.Add(box);
            Content = canvas;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT (tıklamaları geçirir)
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000 | 0x20);
            };
        }

        void Tint(bool dark)
        {
            Color a = Accent.Get(dark);
            box.Background = new LinearGradientBrush(
                Color.FromArgb((byte)(dark ? 70 : 60), a.R, a.G, a.B),
                Color.FromArgb((byte)(dark ? 38 : 30), a.R, a.G, a.B), 90);
            box.BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(170, 255, 255, 255));
        }

        // area: çerçevenin çizileceği çalışma alanı; from: başlangıç (sürüklenen pencere); to: hedef; hepsi fiziksel piksel
        public void Present(RECT workArea, RECT from, RECT to, IntPtr below, bool dark)
        {
            Tint(dark);
            bool fresh = !IsVisible || vanishing;
            if (!IsVisible) Show();
            if (!Same(area, workArea) || fresh)
            {
                area = workArea;
                double s0 = Scale();
                Left = area.Left * s0; Top = area.Top * s0; Width = (area.Right - area.Left) * s0; Height = (area.Bottom - area.Top) * s0;
            }
            N.SetWindowPos(hwnd, below, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);   // sürüklenen pencerenin hemen altı (yoksa en üst)
            double k = Scale();
            Inset(ref to, 6);
            Rect target = ToLocal(to, k);
            Rect start = fresh || cur.IsEmpty ? Shrink(ToLocal(from, k), target) : cur;
            vanishing = false;
            box.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(fresh ? 120 : 60)));
            animFrom = start; animTo = target; clock = Stopwatch.StartNew();
            Set(start);
            if (!hooked) { CompositionTarget.Rendering += Frame; hooked = true; }
        }

        public string Describe() { return string.Format("pencere {0},{1} {2}x{3}, çerçeve {4}", Left, Top, ActualWidth, ActualHeight, cur); }

        public void Vanish()
        {
            if (!IsVisible || vanishing) return;
            vanishing = true;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130));
            a.Completed += (s, e) => { if (vanishing) { vanishing = false; cur = Rect.Empty; Hide(); } };
            box.BeginAnimation(OpacityProperty, a);
        }

        void Frame(object s, EventArgs e)
        {
            if (clock == null) return;
            double p = Math.Min(1, clock.Elapsed.TotalMilliseconds / 190);
            double q = 1 - Math.Pow(1 - p, 3);
            Set(new Rect(animFrom.X + (animTo.X - animFrom.X) * q, animFrom.Y + (animTo.Y - animFrom.Y) * q,
                         animFrom.Width + (animTo.Width - animFrom.Width) * q, animFrom.Height + (animTo.Height - animFrom.Height) * q));
            if (p >= 1) { clock = null; CompositionTarget.Rendering -= Frame; hooked = false; }
        }

        void Set(Rect r)
        {
            cur = r;
            Canvas.SetLeft(box, r.X); Canvas.SetTop(box, r.Y);
            box.Width = Math.Max(0, r.Width); box.Height = Math.Max(0, r.Height);
        }

        double Scale()
        {
            var src = PresentationSource.FromVisual(this);
            return src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice.M11 : 1;
        }

        Rect ToLocal(RECT r, double k)
        {
            return new Rect((r.Left - area.Left) * k, (r.Top - area.Top) * k, Math.Max(0, r.Right - r.Left) * k, Math.Max(0, r.Bottom - r.Top) * k);
        }

        // ilk görünüşte pencerenin boyutunun biraz küçüğünden başlayıp hedefe büyür
        static Rect Shrink(Rect from, Rect to)
        {
            double w = Math.Min(from.Width, to.Width) * 0.6, h = Math.Min(from.Height, to.Height) * 0.6;
            double cx = to.X + to.Width / 2, cy = to.Y + to.Height / 2;
            return new Rect(cx - w / 2, cy - h / 2, w, h);
        }

        static void Inset(ref RECT r, int d) { r.Left += d; r.Top += d; r.Right -= d; r.Bottom -= d; }

        static bool Same(RECT a, RECT b) { return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom; }
    }
}

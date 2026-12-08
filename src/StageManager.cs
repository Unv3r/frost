// Sahne Yöneticisi: öndeki pencere sahnede kalır, diğerleri küçültülüp solda son görüntüleriyle kart olarak durur.
// Pencerelerin yeri ve boyutu hiç değiştirilmez; yalnızca küçültülür ve geri açılır. Kapatınca hepsi geri gelir.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Frost
{
    public class StageManager : Window
    {
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);

        class Item { public IntPtr h; public WinInfo w; public BitmapSource shot; }

        const double StripW = 200, CardW = 168;
        const int MaxCards = 6;
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");

        readonly DockWindow dock;
        readonly StackPanel list;
        readonly DispatcherTimer timer;
        readonly List<Item> side = new List<Item>();
        readonly HashSet<IntPtr> parked = new HashSet<IntPtr>();   // Frost'un küçülttükleri
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        IntPtr hwnd, stage, lastFg;
        uint onlyPid;
        bool on;
        string shownSig = "";
        double dpi = 1;

        public bool On { get { return on; } }
        public bool Holds(IntPtr h) { return on && parked.Contains(h); }

        public StageManager(DockWindow d)
        {
            dock = d;
            Title = "Frost Sahne Yöneticisi";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            Width = StripW; SizeToContent = SizeToContent.Height; Left = 6; Top = 100;
            list = new StackPanel { Margin = new Thickness(14, 10, 14, 10) };
            Content = list;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);   // odak almaz, Alt+Tab'da yok
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            };
            SizeChanged += (s, e) => Center();
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (s, e) => Tick();
        }

        uint Pid(IntPtr h) { uint p; N.GetWindowThreadProcessId(h, out p); return p; }

        List<WinInfo> Windows()
        {
            List<WinInfo> l;
            try { l = WinScan.Scan(dock.SelfPid); } catch { return new List<WinInfo>(); }
            if (onlyPid != 0) l = l.Where(w => Pid(w.h) == onlyPid).ToList();   // test: yalnızca test pencereleri
            return l;
        }

        // onlyProcess: 0 = tüm pencereler; test için tek bir süreçle sınırlanabilir
        public void Enable(uint onlyProcess)
        {
            if (on) return;
            on = true; onlyPid = onlyProcess;
            var wins = Windows();
            IntPtr fg = N.GetForegroundWindow();
            var st = wins.FirstOrDefault(w => w.h == fg) ?? wins.FirstOrDefault(w => !N.IsIconic(w.h));
            stage = st != null ? st.h : IntPtr.Zero;
            var keep = StageSet(stage);
            foreach (var w in wins)
                if (!keep.Contains(w.h) && !N.IsIconic(w.h)) Park(w, false);
            lastFg = fg;
            shownSig = "";
            timer.Start();
            Tick();
            DockWindow.Log("Sahne Yöneticisi açıldı: " + side.Count + " pencere kenarda");
        }

        public void Disable()
        {
            if (!on) return;
            on = false; timer.Stop();
            // en eskiden yeniye geri aç, en son sahnedeki öne gelsin
            for (int i = side.Count - 1; i >= 0; i--)
            {
                var h = side[i].h;
                if (parked.Contains(h) && N.IsWindow(h) && N.IsIconic(h)) N.ShowWindow(h, 4);   // SW_SHOWNOACTIVATE
            }
            side.Clear(); parked.Clear();
            Hide();
            if (stage != IntPtr.Zero && N.IsWindow(stage) && onlyPid == 0) DockWindow.ForceForeground(stage);
            stage = IntPtr.Zero;
            DockWindow.Log("Sahne Yöneticisi kapandı");
        }

        HashSet<IntPtr> StageSet(IntPtr h)
        {
            var s = new HashSet<IntPtr>();
            if (h == IntPtr.Zero) return s;
            s.Add(h);
            var g = dock.GroupOf(h);   // Frost pencere grubu sahnede birlikte durur
            if (g != null) foreach (var x in g) s.Add(x);
            return s;
        }

        void Park(WinInfo w, bool front)
        {
            BitmapSource shot = null;
            try { shot = Small(Screenshots.CaptureWindow(w.h)); } catch { }
            side.RemoveAll(i => i.h == w.h);
            var it = new Item { h = w.h, w = w, shot = shot };
            if (front) side.Insert(0, it); else side.Add(it);
            parked.Add(w.h);
            dock.SkipMinimizeAnim(w.h);
            N.ShowWindow(w.h, 7);   // SW_SHOWMINNOACTIVE
        }

        static BitmapSource Small(BitmapSource src)
        {
            if (src == null || src.PixelWidth < 2) return null;
            double k = Math.Min(1, 360.0 / src.PixelWidth);
            var wb = new WriteableBitmap(new TransformedBitmap(src, new ScaleTransform(k, k)));
            wb.Freeze();
            return wb;
        }

        void Tick()
        {
            if (!on) return;
            side.RemoveAll(i => !N.IsWindow(i.h) || !N.IsWindowVisible(i.h) || (!N.IsIconic(i.h) && i.h != stage));   // kapandı ya da kullanıcı geri açtı
            IntPtr fg = N.GetForegroundWindow();
            if (fg != lastFg) { lastFg = fg; OnForeground(fg); }
            if (stage != IntPtr.Zero && !N.IsWindow(stage)) stage = IntPtr.Zero;

            var vis = side.Where(i => !Cloaked(i.h)).Take(MaxCards).ToList();
            string sig = string.Join(",", vis.Select(i => i.h.ToInt64().ToString()));
            if (sig != shownSig) { shownSig = sig; Rebuild(vis); }

            POINT p; N.GetCursorPos(out p);
            double stripRight = (StripW + 6) * dpi;
            bool edge = N.OnPrimary(p) && p.X <= 2 && N.Free(-1, p.Y);
            bool over = IsVisible && N.OnPrimary(p) && p.X < stripRight && p.Y >= Top * dpi && p.Y <= (Top + ActualHeight) * dpi;
            bool show = vis.Count > 0 && !FullScreen(fg) && (!StageOverlaps(stripRight) || edge || over);
            if (show && !IsVisible) { Show(); Center(); BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))); }
            else if (!show && IsVisible) Hide();
        }

        void OnForeground(IntPtr fg)
        {
            if (fg == IntPtr.Zero || fg == hwnd || fg == stage) return;
            var wins = Windows();
            var w = wins.FirstOrDefault(x => x.h == fg);
            if (w == null) return;   // iletişim kutusu, masaüstü, Frost penceresi…
            var newSet = StageSet(fg);
            var oldSet = StageSet(stage);
            stage = fg;
            side.RemoveAll(i => newSet.Contains(i.h));
            foreach (var h in oldSet)
            {
                if (newSet.Contains(h) || !N.IsWindow(h) || N.IsIconic(h)) continue;
                var ow = wins.FirstOrDefault(x => x.h == h);
                if (ow != null) Park(ow, true);
            }
        }

        bool Cloaked(IntPtr h) { int c; N.DwmGetWindowAttribute(h, 14, out c, 4); return c != 0; }

        bool StageOverlaps(double stripRight)
        {
            foreach (var h in StageSet(stage))
            {
                if (!N.IsWindow(h) || N.IsIconic(h)) continue;
                RECT r; if (N.GetWindowRect(h, out r) && r.Left + 8 < stripRight && r.Right > 0) return true;
            }
            return false;
        }

        static bool FullScreen(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            RECT r; if (!N.GetWindowRect(h, out r)) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi)) return false;
            return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom && !N.IsZoomed(h);
        }

        void Center()
        {
            double h = ActualHeight > 0 ? ActualHeight : 300;
            double sh = SystemParameters.PrimaryScreenHeight;
            Top = Math.Max(40, (sh - h) / 2 - 20);
            Left = 6;
        }

        ImageSource IconOf(WinInfo w)
        {
            ImageSource img;
            if (icons.TryGetValue(w.key, out img)) return img;
            try
            {
                if (w.aumid != null) img = Shell.Icon("shell:AppsFolder\\" + w.aumid, true, 64);
                if (img == null && w.exe != null) img = Shell.FileIcon(w.exe, 0, true, 64) ?? Shell.Icon(w.exe, true, 64);
            }
            catch { }
            icons[w.key] = img;
            return img;
        }

        void Rebuild(List<Item> vis)
        {
            list.Children.Clear();
            bool dark = dock.IsDark;
            foreach (var it in vis)
            {
                var item = it;
                var card = new Grid { Width = CardW, Margin = new Thickness(0, 0, 0, 16), Cursor = Cursors.Hand, Background = Brushes.Transparent, RenderTransformOrigin = new Point(0.5, 0.5) };
                var st = new ScaleTransform(1, 1); card.RenderTransform = st;
                var pic = new Grid();
                if (it.shot != null)
                {
                    double ar = it.shot.PixelHeight / (double)it.shot.PixelWidth;
                    double w = CardW - 8, h = Math.Min(112, w * ar); w = h / ar;
                    var img = new Image { Source = it.shot, Width = w, Height = h, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    img.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 8, 8);
                    var holder = new Border { Child = img, HorizontalAlignment = HorizontalAlignment.Left, Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45, Color = Colors.Black } };
                    pic.Children.Add(holder);
                }
                else
                {
                    var ph = new Border
                    {
                        Width = CardW - 8, Height = 92, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left,
                        Background = new SolidColorBrush(dark ? Color.FromArgb(0xB0, 0x2A, 0x2A, 0x2E) : Color.FromArgb(0xC8, 0xF2, 0xF2, 0xF4)),
                        Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35, Color = Colors.Black }
                    };
                    pic.Children.Add(ph);
                }
                var icon = new Image { Source = IconOf(it.w), Width = 30, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-6, 0, 0, -8) };
                if (it.shot == null) { icon.Width = icon.Height = 44; icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center; icon.Margin = new Thickness(-8, 0, 0, 0); }
                pic.Children.Add(icon);
                var title = new TextBlock
                {
                    Text = it.w.title, FontFamily = UiFont, FontSize = 11.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(26, 10, 4, 0), Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.9, Color = Colors.Black }
                };
                var sp = new StackPanel(); sp.Children.Add(pic); sp.Children.Add(title);
                card.Children.Add(sp);
                card.MouseEnter += (s, e) => { st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.05, TimeSpan.FromMilliseconds(120))); st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.05, TimeSpan.FromMilliseconds(120))); };
                card.MouseLeave += (s, e) => { st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120))); st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120))); };
                card.MouseLeftButtonUp += (s, e) => { e.Handled = true; Bring(item); };
                list.Children.Add(card);
            }
        }

        void Bring(Item it)
        {
            if (!N.IsWindow(it.h)) return;
            N.ShowWindow(it.h, 9);   // SW_RESTORE
            dock.ActivateGroup(it.h);
        }

        // Test: kenardaki kart sayısı ve sahnedeki pencere
        public string Debug() { return "sahne=" + stage + " kenar=" + string.Join(",", side.Select(i => i.w.title)) + " görünür=" + IsVisible; }
        public void TestBring(int index) { if (index < side.Count) Bring(side[index]); }
    }
}

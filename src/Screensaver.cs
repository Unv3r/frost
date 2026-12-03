// Ekran koruyucu: bilgisayar bir süre kullanılmayınca büyük saat ve yavaşça yakınlaşan duvar kâğıdı.
// Tam ekran bir uygulama ya da ses/video çalarken açılmaz. Fare ya da klavye ile kapanır.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Frost
{
    public class Screensaver
    {
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public int cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);

        readonly DockWindow dock;
        readonly DispatcherTimer timer;
        ScreensaverWindow win;

        public Screensaver(DockWindow d)
        {
            dock = d;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        public void Stop() { timer.Stop(); Close(); }
        public bool Showing { get { return win != null; } }

        public static double IdleSeconds()
        {
            var li = new LASTINPUTINFO { cbSize = Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref li)) return 0;
            return unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
        }

        void Tick()
        {
            int min = dock.Config.screensaverMinutes;
            if (min <= 0 || win != null) return;
            if (IdleSeconds() < min * 60) return;
            if (Busy()) return;
            ShowNow();
        }

        // Tam ekran uygulama ya da ses çalan bir uygulama varsa ekran koruyucu açılmaz
        static bool Busy()
        {
            try
            {
                IntPtr fg = N.GetForegroundWindow();
                RECT r; var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (fg != IntPtr.Zero && N.GetWindowRect(fg, out r) && N.GetMonitorInfo(N.MonitorFromWindow(fg, 2), ref mi))
                {
                    var c = new System.Text.StringBuilder(64); N.GetClassName(fg, c, 64);
                    string cls = c.ToString();
                    if (cls != "Progman" && cls != "WorkerW" && r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom) return true;
                }
                if (AppVolumes.List().Any(a => a.active && !a.system)) return true;
            }
            catch { }
            return false;
        }

        public void ShowNow()
        {
            if (win != null) return;
            win = new ScreensaverWindow(dock);
            win.Closed += (s, e) =>
            {
                bool lockIt = dock.Config.screensaverLock && !win.TestMode;
                win = null;
                if (lockIt) { try { MB.LockWorkStation(); } catch { } }
            };
            win.Show();
            win.Activate();
            DockWindow.ForceForeground(win.Handle);
        }

        // Test: kullanıcı girdisini beklemeden göster/kapat (fare kıpırdasa da kapanmaz)
        public void TestShow() { ShowNow(); if (win != null) win.TestMode = true; }
        public void Close() { if (win != null) { var w = win; w.TestMode = true; w.Close(); } }
    }

    public class ScreensaverWindow : Window
    {
        static readonly FontFamily ClockFont = new FontFamily("Segoe UI Variable Display Light, Segoe UI Light, Segoe UI");
        readonly TextBlock clock, date, extra;
        readonly DispatcherTimer tick;
        Point? firstMouse;
        DateTime shownAt = DateTime.Now;
        public bool TestMode;
        public IntPtr Handle { get { return new System.Windows.Interop.WindowInteropHelper(this).Handle; } }

        public ScreensaverWindow(DockWindow dock)
        {
            Title = "Frost Ekran Koruyucu";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            Background = Brushes.Black; Cursor = Cursors.None;
            Left = 0; Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight;

            var root = new Grid { ClipToBounds = true };
            string wp = VirtualDesktops.WallpaperPath();
            if (wp != null)
            {
                try
                {
                    var bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = (int)Math.Min(2560, Width * 1.2); bi.UriSource = new Uri(wp); bi.EndInit(); bi.Freeze();
                    var img = new Image { Source = bi, Stretch = Stretch.UniformToFill, RenderTransformOrigin = new Point(0.5, 0.5), Effect = new BlurEffect { Radius = 6 } };
                    var sc = new ScaleTransform(1.04, 1.04); var tr = new TranslateTransform();
                    var g = new TransformGroup(); g.Children.Add(sc); g.Children.Add(tr); img.RenderTransform = g;
                    var dur = TimeSpan.FromSeconds(70);
                    var zoom = new DoubleAnimation(1.04, 1.16, dur) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, zoom); sc.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
                    tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-30, 30, TimeSpan.FromSeconds(95)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
                    root.Children.Add(img);
                }
                catch { }
            }
            root.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(0x70, 0, 0, 0), Color.FromArgb(0x20, 0, 0, 0), 90) });

            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Height * 0.14, 0, 0) };
            var shadow = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.45, Color = Colors.Black };
            date = new TextBlock { FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromArgb(0xE6, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, Effect = shadow };
            clock = new TextBlock { FontFamily = ClockFont, FontSize = Math.Min(220, Height * 0.2), FontWeight = FontWeights.Light, Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -14, 0, 0), Effect = shadow };
            extra = new TextBlock { FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 18, Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0), Effect = shadow };
            sp.Children.Add(date); sp.Children.Add(clock); sp.Children.Add(extra);
            root.Children.Add(sp);
            Content = root;

            Update();
            tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            tick.Tick += (s, e) => Update();
            tick.Start();
            Opacity = 0;
            Loaded += (s, e) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900)));
            Closed += (s, e) => tick.Stop();

            PreviewKeyDown += (s, e) => { e.Handled = true; Dismiss(); };
            PreviewMouseDown += (s, e) => { e.Handled = true; Dismiss(); };
            MouseMove += (s, e) =>
            {
                var p = e.GetPosition(this);
                if (firstMouse == null) { firstMouse = p; return; }
                if ((p - firstMouse.Value).Length > 12) Dismiss();
            };
        }

        void Update()
        {
            var ci = L.En ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("tr-TR");
            clock.Text = DateTime.Now.ToString("HH:mm");
            date.Text = DateTime.Now.ToString(L.En ? "dddd, MMMM d" : "d MMMM dddd", ci);
            var next = Reminders.All.FirstOrDefault();
            extra.Text = next != null && next.when.Date == DateTime.Today ? "⏰  " + next.when.ToString("HH:mm") + "  " + next.text : "";
        }

        void Dismiss()
        {
            if (TestMode || (DateTime.Now - shownAt).TotalMilliseconds < 800) return;
            var a = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(220));
            a.Completed += (s, e) => Close();
            BeginAnimation(OpacityProperty, a);
        }
    }
}

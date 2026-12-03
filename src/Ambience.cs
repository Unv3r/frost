// Ekran havası: yuvarlak ekran köşeleri, hareketli duvar kâğıdı ve açılış karşılaması
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    // ---------------------------------------------------------- yuvarlak ekran köşeleri
    // Ana ekranın dört köşesine küçük, tıklamaları geçiren siyah çeyrek daireler konur
    public class ScreenCorners
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        readonly List<Window> wins = new List<Window>();
        int radius;
        bool hidden;

        public bool On { get { return wins.Count > 0; } }

        public void Enable(int r)
        {
            Disable();
            radius = Math.Max(4, Math.Min(32, r));
            for (int i = 0; i < 4; i++) wins.Add(Make(i));
            Reposition();
            foreach (var w in wins) w.Show();
            hidden = false;
        }

        public void Disable()
        {
            foreach (var w in wins) { try { w.Close(); } catch { } }
            wins.Clear();
        }

        Window Make(int corner)
        {
            double r = radius;
            var w = new Window
            {
                Title = "Frost Köşe", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize, ShowActivated = false, Focusable = false,
                Width = r, Height = r, IsHitTestVisible = false
            };
            // köşe karesinden içe bakan daire çıkarılır; kalan siyah parça ekranın yuvarlak köşesi olur
            Point c = corner == 0 ? new Point(r, r) : corner == 1 ? new Point(0, r) : corner == 2 ? new Point(r, 0) : new Point(0, 0);
            var geo = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, r, r)), new EllipseGeometry(c, r, r));
            geo.Freeze();
            w.Content = new System.Windows.Shapes.Path { Data = geo, Fill = Brushes.Black, SnapsToDevicePixels = false };
            w.Tag = corner;
            w.SourceInitialized += (s, e) =>
            {
                IntPtr h = new WindowInteropHelper(w).Handle;
                N.SetWindowLong(h, -20, N.GetWindowLong(h, -20) | 0x80 | 0x20 | 0x08000000);   // araç penceresi, tıklama geçirir, odak almaz
                SetWindowDisplayAffinity(h, 0x11);   // WDA_EXCLUDEFROMCAPTURE: ekran görüntülerinde görünmez
                int on = 1; MB.DwmSetWindowAttribute(h, 12, ref on, 4);   // masaüstü önizlemesinde de köşeler kalsın
            };
            return w;
        }

        public void Reposition()
        {
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight, r = radius;
            foreach (var w in wins)
            {
                int c = (int)w.Tag;
                w.Left = (c == 1 || c == 3) ? sw - r : 0;
                w.Top = c >= 2 ? sh - r : 0;
            }
        }

        // Diğer en-üstte pencerelerin üstünde kalsın; tam ekran oyun ve videolarda gizlenir
        public void Tick(bool fullscreen)
        {
            if (wins.Count == 0) return;
            if (fullscreen != hidden)
            {
                hidden = fullscreen;
                foreach (var w in wins) w.Visibility = fullscreen ? Visibility.Hidden : Visibility.Visible;
            }
            if (hidden) return;
            foreach (var w in wins)
            {
                IntPtr h = new WindowInteropHelper(w).Handle;
                if (h != IntPtr.Zero) N.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
        }

        // Test: ekran görüntüsünde görünsün diye yakalama engelini kaldırır
        public void AllowCapture()
        {
            foreach (var w in wins) { IntPtr h = new WindowInteropHelper(w).Handle; if (h != IntPtr.Zero) SetWindowDisplayAffinity(h, 0); }
        }
    }

    // ---------------------------------------------------------- hareketli duvar kâğıdı
    // Masaüstü simgelerinin arkasına (Progman içinde, simge katmanının altına) yerleşen pencere.
    // aurora: saate göre renk değiştiren, yavaşça akan renk bulutları. drift: mevcut duvar kâğıdı çok yavaş yakınlaşıp kayar.
    public class LiveWallpaper : Window
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr c, IntPtr p);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int a, int p, string v, int f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);

        readonly DockWindow dock;
        readonly string style;
        readonly Canvas canvas;
        readonly DispatcherTimer frame, watch;
        readonly List<Ellipse> blobs = new List<Ellipse>();
        readonly List<RadialGradientBrush> blobBrushes = new List<RadialGradientBrush>();
        LinearGradientBrush sky;
        Image photo; ScaleTransform photoScale; TranslateTransform photoMove;
        IntPtr hwnd, progman;
        double t0, W, H;
        bool paused;
        int paletteTick = -1;
        public bool Embedded { get; private set; }

        public LiveWallpaper(DockWindow d, string kind)
        {
            dock = d;
            style = kind == "drift" ? "drift" : "aurora";
            Title = "Frost Canlı Duvar Kâğıdı";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Focusable = false; Background = Brushes.Black;
            W = SystemParameters.PrimaryScreenWidth; H = SystemParameters.PrimaryScreenHeight;
            Left = -32000; Top = -32000; Width = W; Height = H;
            canvas = new Canvas { Width = W, Height = H, ClipToBounds = true, IsHitTestVisible = false };
            Content = canvas;
            if (style == "aurora") BuildAurora(); else BuildDrift();
            t0 = Environment.TickCount / 1000.0;
            frame = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
            frame.Tick += (s, e) => Step();
            watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            watch.Tick += (s, e) => Watch();
            SourceInitialized += (s, e) => Embed();
        }

        DockConfig Cfg { get { return dock.Config; } }

        void Embed()
        {
            hwnd = new WindowInteropHelper(this).Handle;
            progman = N.FindWindow("Progman", null);
            if (progman == IntPtr.Zero) { DockWindow.Log("Canlı duvar kâğıdı: masaüstü bulunamadı"); return; }
            IntPtr r;
            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0x2, 1000, out r);   // masaüstünün arka katmanını (WorkerW) oluşturur
            IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            IntPtr worker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            int st = N.GetWindowLong(hwnd, -16);
            N.SetWindowLong(hwnd, -16, (st & ~unchecked((int)0x80C00000)) | 0x40000000);              // WS_POPUP/başlık yerine WS_CHILD
            if (worker != IntPtr.Zero && defView != IntPtr.Zero)
            {
                // Windows 11 24H2 ve sonrası: simge katmanı ile duvar kâğıdı katmanı Progman'ın içinde; aradaki yere girilir.
                // Progman'ın kendi yüzeyi olmadığı için pencere katmanlı olmalı (simge katmanı da öyle).
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80000 | 0x80 | 0x08000000);
                SetLayeredWindowAttributes(hwnd, 0, 255, 2);
                SetParent(hwnd, progman);
                Place(defView);
                N.SetWindowPos(worker, hwnd, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
            else
            {
                // Eski düzen: simgeleri taşıyan WorkerW'nin hemen arkasındaki WorkerW duvar kâğıdını çizer
                IntPtr behind = IntPtr.Zero;
                N.EnumWindows((h, l) =>
                {
                    if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) behind = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                    return true;
                }, IntPtr.Zero);
                if (behind == IntPtr.Zero) { DockWindow.Log("Canlı duvar kâğıdı: arka katman bulunamadı"); return; }
                SetParent(hwnd, behind);
                Place(IntPtr.Zero);
            }
            Embedded = true;
            DockWindow.Log("Canlı duvar kâğıdı yerleşti: " + style);
        }

        // Ana ekranın, üst pencerenin sol üst köşesine göre konumu (fiziksel piksel)
        void Place(IntPtr after)
        {
            IntPtr parent = GetParent(hwnd);
            RECT pr; GetWindowRect(parent, out pr);
            var src = HwndSource.FromHwnd(hwnd);
            double dpi = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
            int w = (int)Math.Round(W * dpi), h = (int)Math.Round(H * dpi);
            N.SetWindowPos(hwnd, after, -pr.Left, -pr.Top, w, h, (after == IntPtr.Zero ? 0x0004u : 0u) | 0x0010 | 0x0040);   // SHOWWINDOW
        }

        public void Start()
        {
            Show();
            if (!Embedded) return;
            Step();
            frame.Start(); watch.Start();
            Watch();
        }

        public void Stop()
        {
            frame.Stop(); watch.Stop();
            Accent.SetLive(false, Colors.Black, false);
            try { Close(); } catch { }
        }

        // Ekran boyutu değişti mi (yeniden kurmak gerekir)
        public bool NeedsRebuild { get { return Math.Abs(W - SystemParameters.PrimaryScreenWidth) > 1 || Math.Abs(H - SystemParameters.PrimaryScreenHeight) > 1; } }

        // Kimse görmüyorsa durur: öndeki pencere ekranı kaplıyorsa, pilde (isteğe bağlı) ya da ekran kilitliyse
        void Watch()
        {
            bool stop = false;
            IntPtr fg = N.GetForegroundWindow();
            if (fg != IntPtr.Zero && N.IsZoomed(fg)) stop = true;
            else if (fg != IntPtr.Zero && fg != progman)
            {
                RECT r;
                if (N.GetWindowRect(fg, out r))
                {
                    var src = HwndSource.FromHwnd(hwnd);
                    double dpi = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
                    if (r.Left <= 0 && r.Top <= 0 && r.Right >= W * dpi && r.Bottom >= H * dpi) stop = true;
                }
            }
            if (Cfg.liveWallpaperBattery)
            {
                SYSTEM_POWER_STATUS ps;
                if (MB.GetSystemPowerStatus(out ps) && ps.ACLineStatus == 0) stop = true;
            }
            if (stop != paused)
            {
                paused = stop;
                if (paused) frame.Stop(); else frame.Start();
                DockWindow.Log("Canlı duvar kâğıdı " + (paused ? "durdu" : "sürüyor"));
            }
            if (style == "aurora")
            {
                int slot = (int)(DateTime.Now.TimeOfDay.TotalMinutes / 10);
                if (slot != paletteTick) { paletteTick = slot; ApplyPalette(); }
            }
        }

        // ---------- aurora
        // Gün içinde dört anahtar renk takımı: gece, şafak, gündüz, akşam; aradakiler karıştırılır
        static readonly double[] Hours = { 0, 6, 9, 16.5, 19.5, 24 };
        static readonly string[][] Palettes =
        {
            new[] { "#0B1026", "#1B1446", "#3B2A7A", "#145E7A", "#5B2C83" },   // gece
            new[] { "#2A1E4A", "#F28C7B", "#F6C28B", "#8E6CC4", "#E86A92" },   // şafak
            new[] { "#2F7BC4", "#7FD3F0", "#4FB3A9", "#A3C8F5", "#6C8EF0" },   // gündüz
            new[] { "#2B1B4F", "#F0855C", "#C9457A", "#6A3FA0", "#F2B05E" },   // akşam
            new[] { "#0B1026", "#1B1446", "#3B2A7A", "#145E7A", "#5B2C83" },   // gece
        };

        static Color Hex(string h) { return (Color)ColorConverter.ConvertFromString(h); }
        static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }

        static Color[] PaletteAt(double hour)
        {
            // anahtar saatler: 0 gece, 6 şafak, 9 gündüz, 16.5 gündüz, 19.5 akşam, 24 gece
            int[] map = { 0, 1, 2, 2, 3, 4 };
            int i = 0; while (i < Hours.Length - 2 && hour >= Hours[i + 1]) i++;
            double t = (hour - Hours[i]) / (Hours[i + 1] - Hours[i]);
            t = t * t * (3 - 2 * t);
            var a = Palettes[map[i]]; var b = Palettes[map[i + 1]];
            var res = new Color[a.Length];
            for (int k = 0; k < a.Length; k++) res[k] = Mix(Hex(a[k]), Hex(b[k]), t);
            return res;
        }

        void BuildAurora()
        {
            sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.3, 1) };
            sky.GradientStops.Add(new GradientStop(Colors.Black, 0));
            sky.GradientStops.Add(new GradientStop(Colors.Black, 1));
            canvas.Background = sky;
            double big = Math.Max(W, H);
            for (int i = 0; i < 4; i++)
            {
                var br = new RadialGradientBrush();
                br.GradientStops.Add(new GradientStop(Colors.White, 0));
                br.GradientStops.Add(new GradientStop(Colors.White, 0.45));
                br.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                var e = new Ellipse { Width = big * (0.75 + 0.12 * i), Height = big * (0.55 + 0.1 * i), Fill = br, RenderTransform = new TranslateTransform() };
                blobBrushes.Add(br);
                blobs.Add(e);
                canvas.Children.Add(e);
            }
            ApplyPalette();
        }

        void ApplyPalette()
        {
            var now = DateTime.Now.TimeOfDay.TotalHours;
            var p = PaletteAt(now);
            sky.GradientStops[0].Color = Mix(p[0], Colors.Black, 0.1);
            sky.GradientStops[1].Color = Mix(p[0], p[1], 0.35);
            for (int i = 0; i < blobBrushes.Count; i++)
            {
                var c = p[1 + i % 4];
                blobBrushes[i].GradientStops[0].Color = Color.FromArgb(200, c.R, c.G, c.B);
                blobBrushes[i].GradientStops[1].Color = Color.FromArgb(110, c.R, c.G, c.B);
                blobBrushes[i].GradientStops[2].Color = Color.FromArgb(0, c.R, c.G, c.B);
            }
            // menü çubuğu ve vurgu rengi de bu renklere uysun: üst kısım gökyüzü rengi, vurgu en canlı bulut
            var top = Mix(sky.GradientStops[0].Color, p[1], 0.3);
            double lum = (0.2126 * top.R + 0.7152 * top.G + 0.0722 * top.B) / 255;
            Color vivid = p[1]; double best = -1;
            for (int i = 1; i < p.Length; i++) { double h, s, v; Accent.ToHsv(p[i], out h, out s, out v); if (s * v > best) { best = s * v; vivid = p[i]; } }
            if (Accent.SetLive(true, vivid, lum < 0.55)) dock.Dispatcher.BeginInvoke(new Action(dock.OnLiveAccent));
        }

        // ---------- drift
        void BuildDrift()
        {
            canvas.Background = Brushes.Black;
            string p = DynamicWallpaper.Current();
            try
            {
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                {
                    var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(p); bi.DecodePixelWidth = (int)Math.Min(3840, W * 1.25); bi.EndInit(); bi.Freeze();
                    photoScale = new ScaleTransform(1.06, 1.06, W / 2, H / 2);
                    photoMove = new TranslateTransform();
                    var tg = new TransformGroup(); tg.Children.Add(photoScale); tg.Children.Add(photoMove);
                    photo = new Image { Source = bi, Width = W, Height = H, Stretch = Stretch.UniformToFill, RenderTransform = tg };
                    RenderOptions.SetBitmapScalingMode(photo, BitmapScalingMode.Linear);
                    canvas.Children.Add(photo);
                }
            }
            catch (Exception ex) { DockWindow.Log("Canlı duvar kâğıdı resmi: " + ex.Message); }
        }

        void Step()
        {
            double t = Environment.TickCount / 1000.0 - t0;
            if (style == "aurora")
            {
                for (int i = 0; i < blobs.Count; i++)
                {
                    var e = blobs[i]; var tt = (TranslateTransform)e.RenderTransform;
                    double sp = 0.011 + 0.004 * i, ph = i * 1.7;
                    double cx = W * (0.5 + 0.42 * Math.Sin(t * sp + ph)), cy = H * (0.5 + 0.38 * Math.Sin(t * sp * 1.3 + ph * 2.1));
                    tt.X = cx - e.Width / 2; tt.Y = cy - e.Height / 2;
                }
            }
            else if (photo != null)
            {
                // ~90 saniyelik yavaş nefes: hafif yakınlaşma ve kayma
                double s = 1.06 + 0.04 * Math.Sin(t * 0.07);
                photoScale.ScaleX = photoScale.ScaleY = s;
                photoMove.X = W * 0.02 * Math.Sin(t * 0.045);
                photoMove.Y = H * 0.015 * Math.Cos(t * 0.06);
            }
        }
    }

    // ---------------------------------------------------------- açılış karşılaması
    // Oturum açılınca kısa bir "merhaba": bulanık duvar kâğıdı üzerinde el yazısıyla selam, sonra masaüstü açılır
    public class GreetingWindow : Window
    {
        readonly Grid stage;
        bool closing;

        public static bool ShouldShowAtStartup()
        {
            try { return GetTickCount64() < 4 * 60 * 1000UL; }   // Windows açılalı 4 dakikadan az: oturum yeni açıldı
            catch { return false; }
        }
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        // bounds: önizleme için ekranın bir parçası; null ise ana ekranın tamamı
        public GreetingWindow(Rect? bounds)
        {
            Title = "Frost Merhaba";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Black; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; Topmost = true;
            var b = bounds ?? new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            Left = b.X; Top = b.Y; Width = b.Width; Height = b.Height;
            stage = new Grid { ClipToBounds = true };
            var bg = BlurredWallpaper();
            if (bg != null) { var bgi = new Image { Source = bg, Stretch = Stretch.UniformToFill }; RenderOptions.SetBitmapScalingMode(bgi, BitmapScalingMode.HighQuality); stage.Children.Add(bgi); }
            stage.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)) });
            Content = stage;
            double k = b.Width / SystemParameters.PrimaryScreenWidth;   // önizlemede yazılar da küçülür
            var words = L.En ? new[] { "hello", "merhaba" } : new[] { "merhaba", "hello" };
            var panel = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stage.Children.Add(panel);
            var sub = new TextBlock
            {
                Text = Salutation() + "  ·  " + DateTime.Now.ToString(L.En ? "dddd, MMMM d" : "d MMMM dddd", L.Culture),
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = Math.Max(11, 22 * k), Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 90 * k), Opacity = 0
            };
            stage.Children.Add(sub);
            Loaded += (s, e) => Play(panel, words, sub, k);
            MouseLeftButtonDown += (s, e) => Finish();
            KeyDown += (s, e) => Finish();
        }

        static string Salutation()
        {
            int h = DateTime.Now.Hour;
            if (h >= 5 && h < 12) return L.T("Günaydın", "Good morning");
            if (h >= 12 && h < 18) return L.T("İyi günler", "Good afternoon");
            if (h >= 18 && h < 23) return L.T("İyi akşamlar", "Good evening");
            return L.T("İyi geceler", "Good night");
        }

        // Duvar kâğıdı çok küçültülüp büyütülerek ucuz ve yumuşak bir bulanıklık elde edilir
        static ImageSource BlurredWallpaper()
        {
            try
            {
                string p = DynamicWallpaper.Current();
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) return null;
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(p); bi.DecodePixelWidth = 120; bi.EndInit(); bi.Freeze();
                // küçük resim bir kez bulanıklaştırılıp bitmap'e çizilir; ekranda büyütülünce yumuşak görünür
                int w = 240, h = Math.Max(1, (int)(240.0 * bi.PixelHeight / bi.PixelWidth));
                var img = new Image { Source = bi, Width = w + 40, Height = h + 40, Stretch = Stretch.Fill, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 14, KernelType = System.Windows.Media.Effects.KernelType.Gaussian } };
                var host = new Canvas { Width = w, Height = h, ClipToBounds = true };
                Canvas.SetLeft(img, -20); Canvas.SetTop(img, -20);
                host.Children.Add(img);
                host.Measure(new Size(w, h)); host.Arrange(new Rect(0, 0, w, h));
                var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(host); rtb.Freeze();
                return rtb;
            }
            catch { return null; }
        }

        void Play(Grid panel, string[] words, TextBlock sub, double k)
        {
            var script = new FontFamily("Segoe Script, Segoe Print, Segoe UI");
            double at = 0.25;
            for (int i = 0; i < words.Length; i++)
            {
                bool last = i == words.Length - 1;
                var tb = new TextBlock { Text = words[i], FontFamily = script, FontSize = 150 * k, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0 };
                tb.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.35 };
                // soldan sağa yazılıyormuş gibi açılan maske
                var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
                var s1 = new GradientStop(Colors.Black, 0); var s2 = new GradientStop(Colors.Transparent, 0.02);
                mask.GradientStops.Add(s1); mask.GradientStops.Add(s2);
                tb.OpacityMask = mask;
                var sc = new ScaleTransform(0.96, 0.96); tb.RenderTransformOrigin = new Point(0.5, 0.5); tb.RenderTransform = sc;
                panel.Children.Add(tb);
                var begin = TimeSpan.FromSeconds(at);
                var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
                tb.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2)) { BeginTime = begin });
                s1.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.0)) { BeginTime = begin, EasingFunction = ease });
                s2.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(0.02, 1.15, TimeSpan.FromSeconds(1.0)) { BeginTime = begin, EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromSeconds(1.4)) { BeginTime = begin, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromSeconds(1.4)) { BeginTime = begin, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                if (!last) tb.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames
                {
                    KeyFrames = { new LinearDoubleKeyFrame(0, TimeSpan.Zero), new LinearDoubleKeyFrame(1, TimeSpan.FromSeconds(0.2)), new LinearDoubleKeyFrame(1, TimeSpan.FromSeconds(1.35)), new LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(1.65)) },
                    BeginTime = begin
                });
                at += last ? 0 : 1.6;
            }
            sub.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.6)) { BeginTime = TimeSpan.FromSeconds(at + 0.4) });
            var done = new DispatcherTimer { Interval = TimeSpan.FromSeconds(at + 2.1) };
            done.Tick += (s, e) => { done.Stop(); Finish(); };
            done.Start();
        }

        // Hafifçe büyüyerek kaybolur, masaüstü ortaya çıkar
        void Finish()
        {
            if (closing) return;
            closing = true;
            var sc = new ScaleTransform(1, 1); stage.RenderTransformOrigin = new Point(0.5, 0.5); stage.RenderTransform = sc;
            var d = TimeSpan.FromSeconds(0.7);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 1.08, d) { EasingFunction = ease });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 1.08, d) { EasingFunction = ease });
            var fade = new DoubleAnimation(1, 0, d) { EasingFunction = ease };
            fade.Completed += (s, e) => { try { Close(); } catch { } };
            BeginAnimation(OpacityProperty, fade);
        }
    }
}

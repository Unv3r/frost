// Frost ekran görüntüsü: tam ekran, seçilen bölge ya da tek pencere. Görüntü PNG olarak kaydedilir ve/veya panoya kopyalanır;
// ardından sağ altta küçük bir önizleme belirir (tıkla: aç, sürükle: başka yere bırak, sağ tık: seçenekler).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    public static class Screenshots
    {
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

        public static Int32Rect VirtualScreen { get { return new Int32Rect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79)); } }

        public static string Folder(DockConfig cfg)
        {
            if (!string.IsNullOrEmpty(cfg.screenshotFolder)) return cfg.screenshotFolder;
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        }

        static BitmapSource FromHBitmap(System.Drawing.Bitmap bmp)
        {
            IntPtr hb = bmp.GetHbitmap();
            try { var s = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s; }
            finally { DeleteObject(hb); }
        }

        public static BitmapSource CaptureScreen()
        {
            var vs = VirtualScreen;
            using (var bmp = new System.Drawing.Bitmap(vs.Width, vs.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(vs.X, vs.Y, 0, 0, new System.Drawing.Size(vs.Width, vs.Height));
                return FromHBitmap(bmp);
            }
        }

        // Pencereyi üstü kapalı olsa bile kendi içeriğiyle yakalar (PW_RENDERFULLCONTENT); görünmez kenarlıklar kırpılır
        public static BitmapSource CaptureWindow(IntPtr h)
        {
            RECT wr, fr;
            if (!N.GetWindowRect(h, out wr)) return null;
            if (DwmGetWindowAttribute(h, 9, out fr, Marshal.SizeOf(typeof(RECT))) != 0) fr = wr;
            int w = wr.Right - wr.Left, hh = wr.Bottom - wr.Top;
            if (w <= 0 || hh <= 0) return null;
            using (var bmp = new System.Drawing.Bitmap(w, hh, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    IntPtr dc = g.GetHdc();
                    try { PrintWindow(h, dc, 2); } finally { g.ReleaseHdc(dc); }
                }
                var src = FromHBitmap(bmp);
                var crop = new Int32Rect(Math.Max(0, fr.Left - wr.Left), Math.Max(0, fr.Top - wr.Top), 0, 0);
                crop.Width = Math.Min(src.PixelWidth - crop.X, fr.Right - fr.Left);
                crop.Height = Math.Min(src.PixelHeight - crop.Y, fr.Bottom - fr.Top);
                if (crop.Width <= 0 || crop.Height <= 0) return src;
                var c = new CroppedBitmap(src, crop); c.Freeze();
                return c;
            }
        }

        // Kaydeder, panoya koyar, önizlemeyi gösterir
        public static void Deliver(DockWindow dock, BitmapSource img, string dest)
        {
            if (img == null) return;
            string file = null;
            if (dest != "clipboard")
            {
                try
                {
                    string dir = dest == "desktop" ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) : Folder(dock.Config);
                    Directory.CreateDirectory(dir);
                    string name = L.T("Ekran Görüntüsü", "Screenshot") + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".png";
                    file = System.IO.Path.Combine(dir, name);
                    for (int i = 2; File.Exists(file); i++) file = System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(name) + " (" + i + ").png");
                    using (var fs = File.Create(file)) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(img)); enc.Save(fs); }
                }
                catch (Exception ex) { DockWindow.Log("Ekran görüntüsü kaydedilemedi: " + ex.Message); file = null; }
            }
            if (dest == "clipboard" || dock.Config.screenshotClipboard)
            {
                try { if (dock.ClipHistory != null) dock.ClipHistory.IgnoreNext = false; Clipboard.SetImage(img); } catch (Exception ex) { DockWindow.Log("Ekran görüntüsü panoya kopyalanamadı: " + ex.Message); }
            }
            ShotThumb.Show(dock, img, file);
        }

        public static void Start(DockWindow dock, string mode)
        {
            if (ShotOverlay.Current != null) return;
            // menü/panel kapanırken bir an beklenir ki görüntüye girmesin
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(mode == "menu" ? 180 : 40) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                try
                {
                    var shot = CaptureScreen();
                    if (mode == "full") { Deliver(dock, shot, dock.Config.screenshotDest ?? "folder"); return; }
                    new ShotOverlay(dock, shot, mode == "window" ? "window" : "region").Show();
                }
                catch (Exception ex) { DockWindow.Log("Ekran görüntüsü alınamadı: " + ex); }
            };
            t.Start();
        }
    }

    // Donmuş ekran görüntüsünün üzerinde bölge/pencere seçimi
    public class ShotOverlay : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        public static ShotOverlay Current;
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        readonly DockWindow dock;
        readonly BitmapSource shot;
        readonly Int32Rect vs;
        double dpi = 1;
        string mode;
        readonly Canvas canvas;
        readonly System.Windows.Shapes.Path shade;
        readonly Rectangle selRect;
        readonly Border sizeLabel, toolbar;
        Point? start; Rect sel = Rect.Empty;
        List<Tuple<IntPtr, Rect>> windows;   // fiziksel piksel, sanal ekran başına göre
        IntPtr hoverWin;
        readonly Dictionary<string, Border> modeBtns = new Dictionary<string, Border>();
        readonly Dictionary<string, Border> destBtns = new Dictionary<string, Border>();

        public ShotOverlay(DockWindow d, BitmapSource img, string startMode)
        {
            dock = d; shot = img; mode = startMode;
            Current = this;
            vs = Screenshots.VirtualScreen;
            Title = "Frost Ekran Görüntüsü";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            AllowsTransparency = false; Background = Brushes.Black;
            WindowStartupLocation = WindowStartupLocation.Manual;
            canvas = new Canvas { ClipToBounds = true };
            var image = new Image { Source = img, Stretch = Stretch.Fill };
            canvas.Children.Add(image);
            shade = new System.Windows.Shapes.Path { Fill = new SolidColorBrush(Color.FromArgb(100, 0, 0, 0)), IsHitTestVisible = false };
            canvas.Children.Add(shade);
            selRect = new Rectangle { Stroke = Brushes.White, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false, Visibility = Visibility.Hidden };
            canvas.Children.Add(selRect);
            sizeLabel = new Border { Background = new SolidColorBrush(Color.FromArgb(200, 20, 20, 22)), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 3, 7, 3), IsHitTestVisible = false, Visibility = Visibility.Hidden,
                Child = new TextBlock { Foreground = Brushes.White, FontFamily = UiFont, FontSize = 12 } };
            canvas.Children.Add(sizeLabel);
            toolbar = BuildToolbar();
            canvas.Children.Add(toolbar);
            Content = canvas;
            Cursor = Cursors.Cross;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(h, -20, N.GetWindowLong(h, -20) | 0x80);
                var src = HwndSource.FromHwnd(h);
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                N.SetWindowPos(h, new IntPtr(-1), vs.X, vs.Y, vs.Width, vs.Height, 0x0040);   // fiziksel piksel ile tam kapla
            };
            Loaded += (s, e) =>
            {
                image.Width = ActualWidth; image.Height = ActualHeight;
                UpdateShade();
                Canvas.SetLeft(toolbar, (ActualWidth - toolbar.ActualWidth) / 2);
                Canvas.SetTop(toolbar, ActualHeight - toolbar.ActualHeight - 90);
                DockWindow.ForceForeground(new WindowInteropHelper(this).Handle);
                Activate(); Focus();
            };
            SizeChanged += (s, e) => { image.Width = ActualWidth; image.Height = ActualHeight; UpdateShade(); };
            windows = ScanWindows();
            MouseLeftButtonDown += OnDown;
            MouseMove += OnMove;
            MouseLeftButtonUp += OnUp;
            MouseRightButtonUp += (s, e) => Cancel();
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Cancel();
                else if (e.Key == Key.Space) { SetMode(mode == "window" ? "region" : "window"); e.Handled = true; }
                else if (e.Key == Key.Enter) { if (!sel.IsEmpty && sel.Width > 2) Finish(); else if (mode == "window" && hoverWin != IntPtr.Zero) FinishWindow(); }
            };
            Closed += (s, e) => { if (Current == this) Current = null; };
            SetMode(mode);
        }

        List<Tuple<IntPtr, Rect>> ScanWindows()
        {
            var l = new List<Tuple<IntPtr, Rect>>();
            try
            {
                foreach (var w in WinScan.Scan(dock.SelfPid))
                {
                    if (N.IsIconic(w.h)) continue;
                    RECT r;
                    if (DwmGetWindowAttribute(w.h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) N.GetWindowRect(w.h, out r);
                    l.Add(Tuple.Create(w.h, new Rect(r.Left - vs.X, r.Top - vs.Y, r.Right - r.Left, r.Bottom - r.Top)));
                }
            }
            catch { }
            return l;
        }

        // ---------------------------------------------------------- araç çubuğu
        Border BuildToolbar()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            Func<string, string, string, Action, Border> btn = (glyph, text, tip, act) =>
            {
                var p = new StackPanel { Orientation = Orientation.Horizontal };
                if (glyph != null) p.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
                if (text != null) p.Children.Add(new TextBlock { Text = text, FontFamily = UiFont, FontSize = 12.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(glyph != null ? 7 : 0, 0, 0, 0) });
                var b = new Border { Child = p, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, Cursor = Cursors.Arrow, ToolTip = tip, Margin = new Thickness(2, 0, 2, 0) };
                b.MouseLeftButtonDown += (s, e) => e.Handled = true;
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; act(); };
                return b;
            };
            Func<UIElement> sepF = () => new Border { Width = 1, Height = 22, Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), Margin = new Thickness(6, 0, 6, 0) };
            modeBtns["full"] = btn("", null, L.T("Tüm ekranı yakala", "Capture entire screen"), () => { Close(); Screenshots.Deliver(dock, shot, Dest); });
            modeBtns["window"] = btn("", null, L.T("Pencere seç (Boşluk)", "Capture a window (Space)"), () => SetMode("window"));
            modeBtns["region"] = btn("", null, L.T("Bölge seç", "Capture a region"), () => SetMode("region"));
            sp.Children.Add(modeBtns["full"]); sp.Children.Add(modeBtns["window"]); sp.Children.Add(modeBtns["region"]);
            sp.Children.Add(sepF());
            destBtns["folder"] = btn(null, L.T("Resimler", "Pictures"), Screenshots.Folder(dock.Config), () => SetDest("folder"));
            destBtns["desktop"] = btn(null, L.T("Masaüstü", "Desktop"), null, () => SetDest("desktop"));
            destBtns["clipboard"] = btn(null, L.T("Pano", "Clipboard"), L.T("Dosya kaydetmeden panoya kopyala", "Copy to clipboard without saving a file"), () => SetDest("clipboard"));
            sp.Children.Add(destBtns["folder"]); sp.Children.Add(destBtns["desktop"]); sp.Children.Add(destBtns["clipboard"]);
            sp.Children.Add(sepF());
            sp.Children.Add(btn("", null, L.T("Vazgeç (Esc)", "Cancel (Esc)"), Cancel));
            var tb = new Border { Child = sp, Padding = new Thickness(6), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(225, 32, 32, 34)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), BorderThickness = new Thickness(1) };
            tb.MouseLeftButtonDown += (s, e) => e.Handled = true;
            tb.MouseEnter += (s, e) => tb.Cursor = Cursors.Arrow;
            SetDest(Dest);
            return tb;
        }

        string Dest { get { return dock.Config.screenshotDest ?? "folder"; } }

        void SetDest(string d)
        {
            dock.Config.screenshotDest = d; dock.SaveSettings();
            foreach (var kv in destBtns) kv.Value.Background = kv.Key == d ? new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) : Brushes.Transparent;
        }

        void SetMode(string m)
        {
            mode = m;
            foreach (var kv in modeBtns) kv.Value.Background = kv.Key == m ? new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) : Brushes.Transparent;
            sel = Rect.Empty; start = null; hoverWin = IntPtr.Zero;
            Cursor = m == "window" ? Cursors.Hand : Cursors.Cross;
            if (m == "window") { POINT p; N.GetCursorPos(out p); HoverAt(new Point(p.X - vs.X, p.Y - vs.Y)); }
            UpdateShade();
        }

        // ---------------------------------------------------------- seçim
        void OnDown(object s, MouseButtonEventArgs e)
        {
            if (mode == "window") return;
            start = e.GetPosition(canvas);
            sel = new Rect(start.Value, start.Value);
            CaptureMouse();
        }

        void OnMove(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(canvas);
            if (mode == "window") { HoverAt(new Point(p.X * dpi, p.Y * dpi)); return; }
            if (start == null) return;
            sel = new Rect(start.Value, p);
            UpdateShade();
        }

        void OnUp(object s, MouseButtonEventArgs e)
        {
            if (mode == "window") { if (hoverWin != IntPtr.Zero) FinishWindow(); return; }
            if (start == null) return;
            ReleaseMouseCapture();
            start = null;
            if (sel.Width < 4 || sel.Height < 4) { sel = Rect.Empty; UpdateShade(); return; }
            Finish();
        }

        void HoverAt(Point phys)
        {
            var hit = windows.FirstOrDefault(w => w.Item2.Contains(phys));
            hoverWin = hit != null ? hit.Item1 : IntPtr.Zero;
            sel = hit != null ? new Rect(hit.Item2.X / dpi, hit.Item2.Y / dpi, hit.Item2.Width / dpi, hit.Item2.Height / dpi) : Rect.Empty;
            UpdateShade();
        }

        void UpdateShade()
        {
            var all = new RectangleGeometry(new Rect(0, 0, Math.Max(1, ActualWidth), Math.Max(1, ActualHeight)));
            if (sel.IsEmpty || sel.Width < 1) { shade.Data = all; selRect.Visibility = Visibility.Hidden; sizeLabel.Visibility = Visibility.Hidden; return; }
            shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(sel));
            selRect.Visibility = mode == "window" ? Visibility.Hidden : Visibility.Visible;
            selRect.Width = sel.Width; selRect.Height = sel.Height;
            Canvas.SetLeft(selRect, sel.X); Canvas.SetTop(selRect, sel.Y);
            ((TextBlock)sizeLabel.Child).Text = (int)Math.Round(sel.Width * dpi) + " × " + (int)Math.Round(sel.Height * dpi);
            sizeLabel.Visibility = Visibility.Visible;
            sizeLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(sizeLabel, Math.Min(ActualWidth - sizeLabel.DesiredSize.Width - 4, sel.Right + 8));
            Canvas.SetTop(sizeLabel, Math.Min(ActualHeight - sizeLabel.DesiredSize.Height - 4, sel.Bottom + 8));
        }

        void Finish()
        {
            var r = new Int32Rect((int)Math.Round(sel.X * dpi), (int)Math.Round(sel.Y * dpi), (int)Math.Round(sel.Width * dpi), (int)Math.Round(sel.Height * dpi));
            r.Width = Math.Min(r.Width, shot.PixelWidth - r.X); r.Height = Math.Min(r.Height, shot.PixelHeight - r.Y);
            Close();
            if (r.Width <= 0 || r.Height <= 0) return;
            var c = new CroppedBitmap(shot, r); c.Freeze();
            Screenshots.Deliver(dock, c, Dest);
        }

        void FinishWindow()
        {
            var h = hoverWin;
            Close();
            BitmapSource img = null;
            try { img = Screenshots.CaptureWindow(h); } catch (Exception ex) { DockWindow.Log("Pencere yakalanamadı: " + ex.Message); }
            if (img == null) return;
            Screenshots.Deliver(dock, img, Dest);
        }

        void Cancel() { Close(); }
    }

    // Sağ altta beliren küçük önizleme
    public class ShotThumb : Window
    {
        static ShotThumb current;
        readonly string file;
        readonly BitmapSource img;
        readonly DispatcherTimer life;
        readonly DockWindow dock;
        Point down; bool pressed;

        ShotThumb(DockWindow d, BitmapSource image, string path)
        {
            dock = d; img = image; file = path;
            Title = "Frost Ekran Görüntüsü Önizleme";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            double w = 200, h = Math.Max(60, Math.Min(200, w * image.PixelHeight / Math.Max(1.0, image.PixelWidth)));
            Width = w + 20; Height = h + 20;
            Left = SystemParameters.WorkArea.Right - Width - 16; Top = SystemParameters.WorkArea.Bottom - Height - 16;
            var b = new Border
            {
                Margin = new Thickness(10), CornerRadius = new CornerRadius(8), BorderBrush = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), BorderThickness = new Thickness(2),
                Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill }, Cursor = Cursors.Hand,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.45 },
                ToolTip = file != null ? L.T("Tıkla: aç · Sürükle: başka yere bırak · Sağ tık: seçenekler", "Click: open · Drag: drop elsewhere · Right-click: options") : L.T("Panoya kopyalandı", "Copied to clipboard")
            };
            Content = b;
            b.MouseLeftButtonDown += (s, e) => { down = e.GetPosition(this); pressed = true; };
            b.MouseMove += (s, e) =>
            {
                if (!pressed || file == null || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(this);
                if (Math.Abs(p.X - down.X) + Math.Abs(p.Y - down.Y) < 8) return;
                pressed = false; life.Stop();
                try { DragDrop.DoDragDrop(b, new DataObject(DataFormats.FileDrop, new[] { file }), DragDropEffects.Copy | DragDropEffects.Move); } catch { }
                Vanish();
            };
            b.MouseLeftButtonUp += (s, e) =>
            {
                if (!pressed) return; pressed = false;
                Vanish();
                if (file != null) try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch { }
            };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Menu(); };
            MouseEnter += (s, e) => life.Stop();
            MouseLeave += (s, e) => { if (IsVisible) { life.Stop(); life.Start(); } };
            life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            life.Tick += (s, e) => { life.Stop(); Vanish(); };
            SourceInitialized += (s, e) => { var hh = new WindowInteropHelper(this).Handle; N.SetWindowLong(hh, -20, N.GetWindowLong(hh, -20) | 0x80 | 0x08000000); };
        }

        void Menu()
        {
            life.Stop();
            var res = dock.MenuRes;
            var cm = new ContextMenu { Style = (Style)res["DockMenu"], Placement = PlacementMode.MousePoint, PlacementTarget = this };
            Action<string, Action> add = (t, a) => { var mi = new MenuItem { Header = t, Style = (Style)res["DockMenuItem"] }; mi.Click += (s, e) => a(); cm.Items.Add(mi); };
            if (file != null)
            {
                add(L.T("Aç"), () => { try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch { } });
                add(L.T("Klasörde Göster", "Show in Folder"), () => { try { Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch { } });
            }
            add(L.T("Panoya Kopyala", "Copy to Clipboard"), () => { try { Clipboard.SetImage(img); } catch { } });
            if (file != null) add(L.T("Sil", "Delete"), () => { try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { } });
            cm.Closed += (s, e) => Vanish();
            cm.IsOpen = true;
        }

        void Vanish()
        {
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
            a.Completed += (s, e) => { try { Close(); } catch { } };
            BeginAnimation(OpacityProperty, a);
            if (current == this) current = null;
        }

        public static void Show(DockWindow d, BitmapSource img, string file)
        {
            if (current != null) { try { current.Close(); } catch { } }
            current = new ShotThumb(d, img, file);
            current.Opacity = 0;
            current.Show();
            var tt = new TranslateTransform(40, 0);
            ((FrameworkElement)current.Content).RenderTransform = tt;
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            current.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            current.life.Start();
        }
    }
}

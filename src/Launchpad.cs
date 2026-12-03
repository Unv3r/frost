// Frost Launchpad - bulanık arka planlı, sayfalı, aramalı, klasörlü uygulama ekranı
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    public class LpApp
    {
        public string name, path, target;   // path: shell:AppsFolder altındaki kimlik; target: kısayolun hedefi
        public bool isFolder, tool;
        public List<LpApp> children = new List<LpApp>();
        public ImageSource icon;
        public Border cell;
        public Image img, mini;
        public TextBlock label;
        public ScaleTransform hover;
        public UniformGrid miniGrid;
    }

    public class LaunchpadWindow : Window
    {
        const int Cols = 8, Rows = 5, IconPx = 96, FolderCols = 6;
        const string FolderKey = "::mactema-folder-diger";
        static readonly Regex Junk = new Regex(
            @"uninstall|kaldır|documentation|readme|release notes|\bhelp\b|yardımı|web ?site|manual|\bfaq|support center|samples for|tools for|application verifier|install additional|module docs|konsol rar|\(x86\)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly CompareInfo Tr = new CultureInfo("tr-TR").CompareInfo;
        static readonly StringComparer TrCmp = StringComparer.Create(new CultureInfo("tr-TR"), true);
        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        static readonly Brush SelBrush = Frz(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)));
        static ImageSource placeholder;

        readonly DockWindow dock;
        IntPtr hwnd;
        List<LpApp> all = new List<LpApp>();
        List<LpApp> top = new List<LpApp>();
        List<LpApp> shown = new List<LpApp>();
        LpApp folder, folderOpen;
        DateTime loadedAt = DateTime.MinValue;
        int loading, iconsLoading;
        bool iconsAgain;

        Grid root, content, folderLayer;
        Image bgSharp, bgBlur; Border dim; ScaleTransform zoom;
        Border searchBox; TextBox search; TextBlock searchHint, emptyText;
        Canvas pageHost; StackPanel pageStrip, dots; TranslateTransform stripShift;
        Border folderPanel; TextBlock folderTitle; UniformGrid folderGrid; ScrollViewer folderScroll; ScaleTransform folderZoom;
        Border selCell;
        int page, pageCount, sel = -1;
        DateTime lastFlip = DateTime.MinValue, openedAt = DateTime.MinValue;
        bool closing;
        double sw, sh, pageH, gridW;

        public IntPtr Handle { get { return hwnd; } }

        static Brush Frz(SolidColorBrush b) { b.Freeze(); return b; }
        static Brush Argb(byte a, byte r, byte g, byte b) { return Frz(new SolidColorBrush(Color.FromArgb(a, r, g, b))); }
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");

        public LaunchpadWindow(DockWindow d)
        {
            dock = d;
            Title = "Frost Launchpad";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            Background = Brushes.Black;
            sw = SystemParameters.PrimaryScreenWidth; sh = SystemParameters.PrimaryScreenHeight;
            Left = 0; Top = 0; Width = sw; Height = sh;
            pageH = sh - 140 - 170;
            gridW = Math.Min(sw * 0.84, Cols * 190.0);

            root = new Grid();

            // arka plan: keskin ekran görüntüsü + açılışta bir kez hazırlanan bulanık kopya
            bgSharp = new Image { Stretch = Stretch.Fill };
            bgBlur = new Image { Stretch = Stretch.Fill, Opacity = 0, Effect = new BlurEffect { Radius = 14, RenderingBias = RenderingBias.Performance }, CacheMode = new BitmapCache() };
            RenderOptions.SetBitmapScalingMode(bgBlur, BitmapScalingMode.Linear);
            dim = new Border { Background = Argb(255, 16, 16, 22), Opacity = 0, IsHitTestVisible = false };

            content = new Grid { Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
            zoom = new ScaleTransform(1.06, 1.06);
            content.RenderTransform = zoom;
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(140) });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(pageH) });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // arama kutusu
            searchBox = new Border
            {
                Width = 300, Height = 36, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 30, 0, 0),
                Background = Argb(56, 255, 255, 255), BorderBrush = Argb(70, 255, 255, 255), BorderThickness = new Thickness(1)
            };
            var sg = new Grid();
            sg.Children.Add(new TextBlock
            {
                Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14,
                Foreground = Argb(200, 255, 255, 255), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0)
            });
            searchHint = new TextBlock
            {
                Text = L.T("Ara"), FontSize = 15, FontFamily = UiFont, Foreground = Argb(170, 255, 255, 255),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 1), IsHitTestVisible = false
            };
            search = new TextBox
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White,
                FontSize = 15, FontFamily = UiFont, VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(32, 0, 10, 0), SelectionBrush = Argb(255, 10, 132, 255)
            };
            search.TextChanged += (s, e) =>
            {
                searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (folderOpen != null) CloseFolder(false);
                RefreshView(false);
            };
            sg.Children.Add(searchHint);
            sg.Children.Add(search);
            searchBox.Child = sg;
            Grid.SetRow(searchBox, 0);
            content.Children.Add(searchBox);

            // sayfalar
            pageHost = new Canvas { ClipToBounds = true };
            pageStrip = new StackPanel { Orientation = Orientation.Horizontal };
            stripShift = new TranslateTransform();
            pageStrip.RenderTransform = stripShift;
            pageHost.Children.Add(pageStrip);
            Grid.SetRow(pageHost, 1);
            content.Children.Add(pageHost);

            emptyText = new TextBlock { FontSize = 20, FontFamily = UiFont, Foreground = Argb(200, 255, 255, 255), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            Grid.SetRow(emptyText, 1);
            content.Children.Add(emptyText);

            dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 14, 0, 0) };
            Grid.SetRow(dots, 2);
            content.Children.Add(dots);

            // klasör paneli
            folderLayer = new Grid { Background = Argb(1, 0, 0, 0), Visibility = Visibility.Collapsed, Opacity = 0 };
            var fstack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            folderTitle = new TextBlock { FontSize = 30, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 18) };
            folderGrid = new UniformGrid { Columns = FolderCols };
            folderScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = folderGrid, MaxHeight = sh * 0.6 };
            folderPanel = new Border
            {
                CornerRadius = new CornerRadius(34), Background = Argb(56, 255, 255, 255), BorderBrush = Argb(64, 255, 255, 255),
                BorderThickness = new Thickness(1), Padding = new Thickness(26, 22, 26, 22), Child = folderScroll, RenderTransformOrigin = new Point(0.5, 0.5)
            };
            folderZoom = new ScaleTransform(1, 1);
            folderPanel.RenderTransform = folderZoom;
            fstack.Children.Add(folderTitle);
            fstack.Children.Add(folderPanel);
            folderLayer.Children.Add(fstack);
            folderLayer.MouseLeftButtonUp += (s, e) => { if (!IsInside(e.OriginalSource, folderPanel)) CloseFolder(true); e.Handled = true; };

            root.Children.Add(bgSharp);
            root.Children.Add(bgBlur);
            root.Children.Add(dim);
            root.Children.Add(content);
            root.Children.Add(folderLayer);
            Content = root;

            SourceInitialized += (s, e) => { hwnd = new WindowInteropHelper(this).Handle; };
            PreviewKeyDown += OnKey;
            PreviewMouseWheel += OnWheel;
            Deactivated += (s, e) => { if ((DateTime.Now - openedAt).TotalMilliseconds > 400) CloseLp(); };
            root.MouseLeftButtonUp += OnBackgroundClick;
            root.MouseRightButtonUp += (s, e) => { if (FindApp(e.OriginalSource as DependencyObject) == null && folderOpen == null) CloseLp(); };
        }

        // ---------------------------------------------------------- uygulama listesi (arka planda)
        public void Preload() { StartLoad(); }
        public void Reload() { StartLoad(); }

        void StartLoad()
        {
            if (Interlocked.Exchange(ref loading, 1) == 1) return;
            var hidden = new HashSet<string>(dock.Config.launchpadHidden ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var t = new Thread(() =>
            {
                List<LpApp> list = null;
                try { list = LoadApps(hidden); }
                catch (Exception ex) { DockWindow.Log("Uygulama listesi alınamadı: " + ex.Message); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (list != null) ApplyAppList(list);
                    loading = 0;
                }));
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        static List<LpApp> LoadApps(HashSet<string> hidden)
        {
            var list = new List<LpApp>();
            var seen = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic folder = sh.NameSpace("shell:AppsFolder");
            foreach (dynamic it in folder.Items())
            {
                string name = it.Name, path = it.Path;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;
                if (hidden.Contains(path)) continue;
                string lp = path.ToLowerInvariant();
                if (lp.StartsWith("http") || lp.EndsWith(".url") || lp.EndsWith(".chm") || lp.EndsWith(".txt") || lp.EndsWith(".pdf") || lp.EndsWith(".htm") || lp.EndsWith(".html")) continue;
                if (Junk.IsMatch(name)) continue;
                if (!seen.Add(name.Trim())) continue;
                string target = null;
                if (path.StartsWith("Microsoft.AutoGenerated.", StringComparison.OrdinalIgnoreCase))
                {
                    try { target = it.ExtendedProperty("System.Link.TargetParsingPath") as string; } catch { }
                }
                else if (path.Contains("\\")) target = Shell.ResolveKnownFolder(path);
                list.Add(new LpApp { name = name.Trim(), path = path, target = target, tool = IsWindowsTool(path, target) });
            }
            return list.OrderBy(a => a.name, TrCmp).ToList();
        }

        // Windows'un kendi araçları "Diğer" klasörüne gider
        static bool IsWindowsTool(string path, string target)
        {
            if (!string.IsNullOrEmpty(target) && target.Length > 3 && target[1] == ':' && target.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase)) return true;
            // "Microsoft.Windows.ControlPanel" gibi kabuk bileşenleri (paketli uygulamalar "!" içerir, onlar dışarıda kalır: Fotoğraflar vb.)
            if (path.StartsWith("Microsoft.Windows.", StringComparison.OrdinalIgnoreCase) && !path.Contains("!") && !path.Equals("Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith("MicrosoftWindows.Client.", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith("Microsoft.GetHelp_", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Microsoft.Getstarted_", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Microsoft.WindowsFeedbackHub_", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void ApplyAppList(List<LpApp> list)
        {
            var map = new Dictionary<string, LpApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in all) if (!map.ContainsKey(a.path)) map[a.path] = a;
            var merged = new List<LpApp>();
            foreach (var n in list)
            {
                LpApp o;
                if (map.TryGetValue(n.path, out o))
                {
                    o.name = n.name; o.target = n.target; o.tool = n.tool;
                    if (o.label != null) o.label.Text = n.name;
                    merged.Add(o);
                }
                else merged.Add(n);
            }
            all = merged;
            loadedAt = DateTime.Now;
            RebuildTop();
            if (IsVisible && folderOpen == null) RefreshView(true);
            QueueIcons();
        }

        void RebuildTop()
        {
            var tools = all.Where(a => a.tool).OrderBy(a => a.name, TrCmp).ToList();
            var list = all.Where(a => !a.tool).ToList();
            if (tools.Count > 0)
            {
                if (folder == null) folder = new LpApp { name = L.T("Diğer"), path = FolderKey, isFolder = true };
                folder.children = tools;
                list.Add(folder);
                UpdateFolderTile();
            }
            top = list.OrderBy(a => a.name, TrCmp).ToList();
        }

        void UpdateFolderTile()
        {
            if (folder == null || folder.miniGrid == null) return;
            folder.miniGrid.Children.Clear();
            foreach (var c in folder.children.Take(9))
            {
                c.mini = new Image { Width = 20, Height = 20, Margin = new Thickness(2), Source = c.icon };
                RenderOptions.SetBitmapScalingMode(c.mini, BitmapScalingMode.HighQuality);
                folder.miniGrid.Children.Add(c.mini);
            }
        }

        void QueueIcons()
        {
            if (Interlocked.Exchange(ref iconsLoading, 1) == 1) { iconsAgain = true; return; }
            iconsAgain = false;
            var order = top.Where(a => !a.isFolder).Concat(folder != null ? folder.children : new List<LpApp>()).Where(a => a.icon == null).ToList();
            if (order.Count == 0) { iconsLoading = 0; return; }
            var jobs = order.Select(a => new KeyValuePair<LpApp, string[]>(a, new[] { a.path, a.target })).ToList();
            var t = new Thread(() =>
            {
                foreach (var j in jobs)
                {
                    ImageSource ic = null;
                    try { ic = LoadIcon(j.Value[0], j.Value[1]); } catch { }
                    var app = j.Key;
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => SetIcon(app, ic)));
                }
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    iconsLoading = 0;
                    if (iconsAgain) QueueIcons();
                }));
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        static ImageSource LoadIcon(string path, string target)
        {
            // gerçek .exe dosyası varsa simgeyi doğrudan dosyadan al (küçük simgelerde çerçeve olmasın)
            if (!path.StartsWith("Microsoft.AutoGenerated.", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(target)
                && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(target))
            {
                var fi = Shell.FileIcon(target, 0, false, 128);
                if (fi != null) return fi;
            }
            return Shell.Icon("shell:AppsFolder\\" + path, false, 128);
        }

        void SetIcon(LpApp a, ImageSource ic)
        {
            a.icon = ic ?? Placeholder();
            if (a.img != null) a.img.Source = a.icon;
            if (a.mini != null) a.mini.Source = a.icon;
        }

        static ImageSource Placeholder()
        {
            if (placeholder != null) return placeholder;
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), null, new RectangleGeometry(new Rect(10, 10, 80, 80), 20, 20)));
            var di = new DrawingImage(g); di.Freeze();
            return placeholder = di;
        }

        // ---------------------------------------------------------- aç / kapat
        public void Toggle()
        {
            if (IsVisible) CloseLp(); else Open();
        }

        public void Open()
        {
            try { CaptureScreen(); } catch (Exception ex) { DockWindow.Log("Ekran yakalanamadı: " + ex.Message); }
            if ((DateTime.Now - loadedAt).TotalMinutes > 2) StartLoad();
            if (folderOpen != null) CloseFolder(false);
            // önceki açılış efektinden büyümüş kalan simgeleri sıfırla
            foreach (var a in all.Concat(folder != null ? new[] { folder } : new LpApp[0]))
                if (a.hover != null)
                {
                    a.hover.BeginAnimation(ScaleTransform.ScaleXProperty, null); a.hover.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    a.hover.ScaleX = a.hover.ScaleY = 1;
                }
            search.Text = "";
            RefreshView(false);
            closing = false;
            openedAt = DateTime.Now;
            bgBlur.Opacity = 0; dim.Opacity = 0; content.Opacity = 0; zoom.ScaleX = zoom.ScaleY = 1.06;
            content.CacheMode = new BitmapCache();
            Show();
            Activate();
            if (hwnd != IntPtr.Zero) DockWindow.ForceForeground(hwnd);   // kısayolla açılınca da klavye odağı Launchpad'e gelsin
            search.Focus(); Keyboard.Focus(search);
            dock.BringToFront();

            var dur = TimeSpan.FromMilliseconds(240);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            bgBlur.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur));
            dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.3, dur));
            var fade = new DoubleAnimation(0, 1, dur);
            fade.Completed += (s, e) => { content.CacheMode = null; };
            content.BeginAnimation(OpacityProperty, fade);
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, 1, dur) { EasingFunction = ease });
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, 1, dur) { EasingFunction = ease });
        }

        public void CloseLp()
        {
            if (closing || !IsVisible) return;
            closing = true;
            content.CacheMode = new BitmapCache();
            var dur = TimeSpan.FromMilliseconds(160);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var fade = new DoubleAnimation(0, dur);
            fade.Completed += (s, e) =>
            {
                Hide();
                closing = false;
                content.CacheMode = null;
                if (folderOpen != null) CloseFolder(false);
                bgSharp.Source = null; bgBlur.Source = null;   // ekran görüntülerini bellekte tutma
            };
            content.BeginAnimation(OpacityProperty, fade);
            folderLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, dur));
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, dur) { EasingFunction = ease });
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, dur) { EasingFunction = ease });
            dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, dur));
            bgBlur.BeginAnimation(OpacityProperty, new DoubleAnimation(0, dur));
        }

        void CaptureScreen()
        {
            double dpi = dock.Dpi;
            int w = (int)Math.Round(sw * dpi), h = (int)Math.Round(sh * dpi);
            using (var full = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(full))
                    g.CopyFromScreen(0, 0, 0, 0, new System.Drawing.Size(w, h));
                bgSharp.Source = ToSource(full);
                // ucuz bulanıklık: iki adımda küçült, WPF yumuşak şekilde büyütsün
                using (var s1 = Shrink(full, Math.Max(1, w / 4), Math.Max(1, h / 4)))
                using (var s2 = Shrink(s1, Math.Max(1, w / 18), Math.Max(1, h / 18)))
                    bgBlur.Source = ToSource(s2);
            }
        }

        static System.Drawing.Bitmap Shrink(System.Drawing.Bitmap src, int w, int h)
        {
            var b = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var g = System.Drawing.Graphics.FromImage(b))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, w, h);
            }
            return b;
        }

        static BitmapSource ToSource(System.Drawing.Bitmap b)
        {
            var rect = new System.Drawing.Rectangle(0, 0, b.Width, b.Height);
            var data = b.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                var bs = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * b.Height, data.Stride);
                bs.Freeze();
                return bs;
            }
            finally { b.UnlockBits(data); }
        }

        // ---------------------------------------------------------- ızgara
        List<LpApp> Current { get { return folderOpen != null ? folderOpen.children : shown; } }

        void RefreshView(bool keepPage)
        {
            string q = search.Text.Trim();
            if (q.Length == 0) shown = top;
            else
            {
                const CompareOptions co = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
                shown = all.Where(a => Tr.IndexOf(a.name, q, co) >= 0)
                           .OrderBy(a => Tr.IsPrefix(a.name, q, co) ? 0 : 1).ThenBy(a => a.name, TrCmp).ToList();
            }
            int keep = keepPage ? page : 0;
            BuildPages();
            GoPage(keep, false);
            selCell = null; sel = -1;
            if (q.Length > 0 && shown.Count > 0) SetSel(0);
            emptyText.Text = all.Count == 0 ? L.T("Uygulamalar yükleniyor…") : L.T("Sonuç yok");
            emptyText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void BuildPages()
        {
            foreach (UIElement p in pageStrip.Children)
            {
                var holder = p as Grid;
                if (holder != null && holder.Children.Count > 0) ((Panel)holder.Children[0]).Children.Clear();
            }
            pageStrip.Children.Clear();
            int per = Cols * Rows;
            pageCount = Math.Max(1, (shown.Count + per - 1) / per);
            for (int p = 0; p < pageCount; p++)
            {
                var ug = new UniformGrid
                {
                    Columns = Cols, Rows = Rows, Width = gridW, Height = pageH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                    Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 1.5, Direction = 270, Opacity = 0.45, RenderingBias = RenderingBias.Performance }
                };
                var holder = new Grid { Width = sw, Height = pageH };
                holder.Children.Add(ug);
                foreach (var a in shown.Skip(p * per).Take(per)) ug.Children.Add(Cell(a));
                pageStrip.Children.Add(holder);
            }
        }

        Border Cell(LpApp a)
        {
            if (a.cell != null)
            {
                var par = a.cell.Parent as Panel;
                if (par != null) par.Children.Remove(a.cell);
                a.cell.Background = Brushes.Transparent;
                return a.cell;
            }
            var b = new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(14, 12, 14, 10), Background = Brushes.Transparent, Tag = a, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel();
            FrameworkElement icon;
            if (a.isFolder) icon = FolderTile(a);
            else
            {
                a.img = new Image { Width = IconPx, Height = IconPx, Source = a.icon };
                RenderOptions.SetBitmapScalingMode(a.img, BitmapScalingMode.HighQuality);
                icon = a.img;
            }
            a.hover = new ScaleTransform(1, 1);
            icon.RenderTransform = a.hover;
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            a.label = new TextBlock
            {
                Text = a.name, Foreground = Brushes.White, FontSize = 13.5, FontFamily = UiFont, TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 150, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0)
            };
            sp.Children.Add(icon);
            sp.Children.Add(a.label);
            b.Child = sp;
            b.MouseEnter += (s, e) => Hover(a, 1.08);
            b.MouseLeave += (s, e) => { Hover(a, 1.0); icon.Opacity = 1; };
            b.MouseLeftButtonDown += (s, e) => { icon.Opacity = 0.6; e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { icon.Opacity = 1; e.Handled = true; OpenApp(a); };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; AppMenu(a); };
            a.cell = b;
            return b;
        }

        FrameworkElement FolderTile(LpApp f)
        {
            var tile = new Border
            {
                Width = IconPx, Height = IconPx, CornerRadius = new CornerRadius(24),
                Background = Argb(77, 255, 255, 255), BorderBrush = Argb(89, 255, 255, 255), BorderThickness = new Thickness(1)
            };
            f.miniGrid = new UniformGrid { Columns = 3, Rows = 3, Margin = new Thickness(12) };
            tile.Child = f.miniGrid;
            UpdateFolderTile();
            return tile;
        }

        static void Hover(LpApp a, double s)
        {
            if (a.hover == null) return;
            var dur = TimeSpan.FromMilliseconds(130);
            a.hover.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(s, dur));
            a.hover.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(s, dur));
        }

        void GoPage(int n, bool animate)
        {
            n = Math.Max(0, Math.Min(pageCount - 1, n));
            page = n;
            double x = -n * sw;
            if (animate) stripShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { stripShift.BeginAnimation(TranslateTransform.XProperty, null); stripShift.X = x; }
            UpdateDots();
        }

        void UpdateDots()
        {
            dots.Children.Clear();
            if (pageCount <= 1) return;
            for (int i = 0; i < pageCount; i++)
            {
                int idx = i;
                var el = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(5, 0, 5, 0), Fill = Brushes.White, Opacity = i == page ? 0.95 : 0.35, Cursor = Cursors.Hand };
                el.MouseLeftButtonUp += (s, e) => { e.Handled = true; GoPage(idx, true); };
                dots.Children.Add(el);
            }
        }

        void SetSel(int i)
        {
            var cur = Current;
            if (selCell != null) selCell.Background = Brushes.Transparent;
            selCell = null;
            sel = (i >= 0 && i < cur.Count) ? i : -1;
            if (sel < 0) return;
            selCell = cur[sel].cell;
            if (selCell != null)
            {
                selCell.Background = SelBrush;
                if (folderOpen != null) selCell.BringIntoView();
            }
            if (folderOpen == null)
            {
                int p = sel / (Cols * Rows);
                if (p != page) GoPage(p, true);
            }
        }

        void MoveSel(int d)
        {
            var cur = Current;
            if (cur.Count == 0) return;
            if (sel < 0) { SetSel(folderOpen == null ? Math.Min(page * Cols * Rows, cur.Count - 1) : 0); return; }
            SetSel(Math.Max(0, Math.Min(cur.Count - 1, sel + d)));
        }

        // ---------------------------------------------------------- klasör
        void OpenApp(LpApp a)
        {
            if (a.isFolder) OpenFolder(a); else LaunchApp(a);
        }

        void OpenFolder(LpApp f)
        {
            folderOpen = f;
            folderTitle.Text = f.name;
            folderGrid.Children.Clear();
            folderGrid.Columns = Math.Max(1, Math.Min(FolderCols, f.children.Count));
            foreach (var c in f.children) folderGrid.Children.Add(Cell(c));
            folderScroll.ScrollToTop();
            selCell = null; sel = -1;
            folderLayer.Visibility = Visibility.Visible;
            var dur = TimeSpan.FromMilliseconds(200);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            folderLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur));
            folderZoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.9, 1, dur) { EasingFunction = ease });
            folderZoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.9, 1, dur) { EasingFunction = ease });
            foreach (UIElement el in new UIElement[] { pageHost, dots }) el.BeginAnimation(OpacityProperty, new DoubleAnimation(0.12, dur));
        }

        void CloseFolder(bool animate)
        {
            if (folderOpen == null) return;
            folderOpen = null;
            selCell = null; sel = -1;
            var dur = TimeSpan.FromMilliseconds(animate ? 160 : 1);
            var fade = new DoubleAnimation(0, dur);
            fade.Completed += (s, e) =>
            {
                if (folderOpen != null) return;
                folderLayer.Visibility = Visibility.Collapsed;
                folderGrid.Children.Clear();
                if (search.Text.Trim().Length == 0) RefreshView(true);   // klasör kutucuğu ve hücreler yerine dönsün
            };
            folderLayer.BeginAnimation(OpacityProperty, fade);
            foreach (UIElement el in new UIElement[] { pageHost, dots }) el.BeginAnimation(OpacityProperty, new DoubleAnimation(1, dur));
        }

        static bool IsInside(object src, Visual container)
        {
            var v = src as Visual;
            return v != null && (v == container || container.IsAncestorOf(v));
        }

        // ---------------------------------------------------------- giriş
        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (folderOpen != null) return;   // klasör açıksa tekerlek klasörü kaydırsın
            e.Handled = true;
            if ((DateTime.Now - lastFlip).TotalMilliseconds < 380) return;
            lastFlip = DateTime.Now;
            GoPage(page + (e.Delta < 0 ? 1 : -1), true);
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            int cols = folderOpen != null ? folderGrid.Columns : Cols;
            bool browsing = sel < 0 && folderOpen == null && search.Text.Length == 0;
            switch (e.Key)
            {
                case Key.Escape:
                    if (folderOpen != null) CloseFolder(true);
                    else if (search.Text.Length > 0) search.Text = "";
                    else CloseLp();
                    e.Handled = true; break;
                case Key.Enter:
                    {
                        var cur = Current;
                        if (cur.Count > 0) OpenApp(cur[sel >= 0 ? sel : (folderOpen == null ? Math.Min(page * Cols * Rows, cur.Count - 1) : 0)]);
                        e.Handled = true; break;
                    }
                case Key.Right:
                    if (browsing) GoPage(page + 1, true); else MoveSel(1);
                    e.Handled = true; break;
                case Key.Left:
                    if (browsing) GoPage(page - 1, true); else MoveSel(-1);
                    e.Handled = true; break;
                case Key.Down: MoveSel(cols); e.Handled = true; break;
                case Key.Up: MoveSel(-cols); e.Handled = true; break;
                case Key.PageDown: GoPage(page + 1, true); e.Handled = true; break;
                case Key.PageUp: GoPage(page - 1, true); e.Handled = true; break;
            }
        }

        LpApp FindApp(DependencyObject d)
        {
            while (d != null)
            {
                var fe = d as FrameworkElement;
                if (fe != null && fe.Tag is LpApp) return (LpApp)fe.Tag;
                d = (d is Visual) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        void OnBackgroundClick(object sender, MouseButtonEventArgs e)
        {
            if (folderOpen != null) return;
            var src = e.OriginalSource as DependencyObject;
            if (FindApp(src) != null) return;
            if (IsInside(src, searchBox) || IsInside(src, dots)) return;
            CloseLp();
        }

        static string RealFile(LpApp a)
        {
            string r = a.target ?? (a.path.Contains("\\") ? Shell.ResolveKnownFolder(a.path) : null);
            return (r != null && r.Length > 2 && r[1] == ':' && System.IO.File.Exists(r)) ? r : null;
        }

        public List<LpApp> Apps { get { return all; } }

        public static void StartApp(LpApp a)
        {
            try
            {
                string real = RealFile(a);
                if (a.path.Contains("://")) Process.Start(new ProcessStartInfo(a.path) { UseShellExecute = true });
                else if (real != null && !a.path.StartsWith("Microsoft.AutoGenerated.", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(real) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(real) });
                else Process.Start("explorer.exe", "shell:AppsFolder\\" + a.path);
            }
            catch (Exception ex) { DockWindow.Log("Launchpad başlatamadı (" + a.name + "): " + ex.Message); }
        }

        void LaunchApp(LpApp a)
        {
            StartApp(a);
            // açılış efekti: simge yakınlaşırken Launchpad kaybolur
            if (a.hover != null)
            {
                var dur = TimeSpan.FromMilliseconds(170);
                a.hover.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.35, dur));
                a.hover.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.35, dur));
            }
            CloseLp();
        }

        void HideApp(LpApp a)
        {
            dock.Config.launchpadHidden.Add(a.path);
            dock.SaveSettings();
            all.Remove(a);
            if (folderOpen != null) CloseFolder(false);
            RebuildTop();
            RefreshView(true);
        }

        void AppMenu(LpApp a)
        {
            var res = dock.MenuRes;
            var cm = new ContextMenu { Style = (Style)res["DockMenu"], Placement = PlacementMode.MousePoint, PlacementTarget = this };
            Action<string, Action> add = (text, act) =>
            {
                var mi = new MenuItem { Header = text, Style = (Style)res["DockMenuItem"] };
                mi.Click += (s, e) => act();
                cm.Items.Add(mi);
            };
            add(a.isFolder ? L.T("Klasörü Aç") : L.T("Aç"), () => OpenApp(a));
            if (!a.isFolder)
            {
                add(L.T("Dock'a Ekle"), () => dock.PinApp(a.name, a.path));
                string real = RealFile(a);
                if (real != null) add(L.T("Dosya Konumunu Göster"), () =>
                {
                    try { Process.Start("explorer.exe", "/select,\"" + real + "\""); } catch { }
                });
                cm.Items.Add(new Separator { Style = (Style)res["DockSep"] });
                add(L.T("Launchpad'den Gizle"), () => HideApp(a));
            }
            cm.IsOpen = true;
        }
    }
}

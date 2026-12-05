// Dock'un sağ köşesi: tutamak olan ayraçlar, İndirilenler yığını, küçültülen pencereler ve canlı çöp kutusu
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Frost
{
    public partial class DockWindow
    {
        const double SepW = 8;    // bölümler arasındaki ek boşluk

        // ---------------------------------------------------------- bölüm arası boşluk
        void AddSeparator()
        {
            double w = SepW + Gap;
            layout.Add(new Slot { entry = null, center = baseTotal + w / 2 });
            baseTotal += w;
            panel.Children.Add(new Grid { Width = w, Height = cfg.iconSize + DotH, Background = HitBrush, VerticalAlignment = VerticalAlignment.Bottom, Tag = "sep" });
        }

        // ---------------------------------------------------------- taşıma tutamacı
        // Dock'un solunda, fare Dock'un üzerindeyken beliren noktalı tutamaç: alt kenar boyunca sola / sağa sürüklenir.
        // Konum boş alana oranla saklanır (-1 sol, 0 orta, 1 sağ): simge eklenip boyut değişince de yerinde kalır.
        Border grip;
        bool moving, gripForce;
        int mvStartX; double mvStartOffset;
        const double GripW = 14, GripGap = 9, EdgeRoom = 34;

        double FreeHalf { get { return Math.Max(0, (ActualWidth - (baseTotal + Pad * 2)) / 2 - EdgeRoom); } }
        double OffsetPx { get { return Math.Max(-1, Math.Min(1, cfg.dockOffset)) * FreeHalf; } }

        void BuildGrip()
        {
            double h = Math.Min(30, BgHeight - 12);
            var dots = new Canvas { Width = 7, Height = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 6; i++)
            {
                var d = new System.Windows.Shapes.Ellipse { Width = 2.6, Height = 2.6, Fill = labelFg, Opacity = 0.75 };
                Canvas.SetLeft(d, (i % 2) * 4.4); Canvas.SetTop(d, (i / 2) * 5.2);
                dots.Children.Add(d);
            }
            grip = new Border
            {
                Width = GripW, Height = h, CornerRadius = new CornerRadius(GripW / 2), Child = dots,
                Background = dockBg, BorderBrush = dockBorder, BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(-(GripW + GripGap), 0, 0, (BgHeight - h) / 2),
                Opacity = 0, IsHitTestVisible = false, Cursor = Cursors.SizeWE, Tag = "grip"
            };
            dockGrid.Children.Add(grip);
        }

        bool OnGrip(DependencyObject d)
        {
            while (d != null) { if (d == grip) return true; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return false;
        }

        // AnimTick: Dock hedef konuma yumuşakça kayar (sürüklenirken fareyi doğrudan izler)
        void MoveFrame()
        {
            if (dockShift == null || moving) return;
            double t = OffsetPx, x = dockShift.X;
            dockShift.X = Math.Abs(t - x) < 0.5 ? t : x + (t - x) * 0.3;
        }

        // AnimTick: tutamaç Dock'un ya da kendisinin üzerindeyken görünür
        void GripFrame(Point wp, Point tl)
        {
            if (grip == null) return;
            double gx = tl.X - GripGap - GripW;
            bool near = wp.X >= gx - 10 && wp.X <= tl.X + 4 && wp.Y >= tl.Y - 6 && wp.Y <= tl.Y + bg.ActualHeight + 6;
            if (near && shownState) lastOver = DateTime.Now;   // tutamaca giderken otomatik gizlenme başlamasın
            bool show = gripForce || moving || ((hovering || near) && shownState && !menuOpen && resizeMode == 0 && !dragging);
            double o = grip.Opacity, to = show ? 1 : 0;
            grip.Opacity = Math.Abs(to - o) < 0.04 ? to : o + (to - o) * 0.25;
            grip.IsHitTestVisible = grip.Opacity > 0.3;
        }

        bool GripDown(MouseButtonEventArgs e)
        {
            if (grip == null || !grip.IsHitTestVisible || !OnGrip(e.OriginalSource as DependencyObject)) return false;
            e.Handled = true;
            if (e.ClickCount == 2) { SetDockOffset(0); return true; }
            HidePreview();
            POINT p; N.GetCursorPos(out p);
            moving = true; mvStartX = p.X; mvStartOffset = dockShift.X;
            panel.IsHitTestVisible = false;   // sürüklerken simgeler donar
            CaptureMouse();
            return true;
        }

        bool GripMove()
        {
            if (!moving) return false;
            if (!IsMouseCaptured) { GripUp(); return true; }
            POINT p; N.GetCursorPos(out p);
            double half = FreeHalf;
            double x = Math.Max(-half, Math.Min(half, mvStartOffset + (p.X - mvStartX) / dpi));
            if (Math.Abs(x) < 16) x = 0;   // ortaya yapışır
            dockShift.X = x;
            return true;
        }

        bool GripUp()
        {
            if (!moving) return false;
            moving = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            panel.IsHitTestVisible = true;
            double half = FreeHalf;
            cfg.dockOffset = half > 0 ? Math.Round(dockShift.X / half, 4) : 0;
            SaveConfig();
            return true;
        }

        public void SetDockOffset(double f)
        {
            cfg.dockOffset = Math.Max(-1, Math.Min(1, f));
            SaveConfig();
        }

        // ---------------------------------------------------------- kenardan boyutlandırma
        // Üst kenar: simge boyutu. Sağ / sol kenar: simgeler arası boşluk. Sürerken büyütme kapalı,
        // görünüm anında yenilenir; ayar ve ekran alanı bırakınca kaydedilir.
        int resizeMode;          // 0 yok, 1 boyut, 2 aralık
        int rsStartX, rsStartY, rsStartSize, rsStartGap, rsSide;
        DateTime rsApplied;
        bool rsChanged;
        const double EdgeBand = 6;

        int EdgeAt(Point wp)
        {
            if (bg == null || bg.ActualWidth <= 0 || !shownState || menuOpen) return 0;
            Point tl = bg.TranslatePoint(new Point(0, 0), rootGrid);
            double r = tl.X + bg.ActualWidth, b = tl.Y + bg.ActualHeight;
            bool inX = wp.X >= tl.X - EdgeBand && wp.X <= r + EdgeBand;
            bool inY = wp.Y >= tl.Y - EdgeBand && wp.Y <= b + EdgeBand;
            if (inY && wp.Y > tl.Y + EdgeBand && (Math.Abs(wp.X - tl.X) <= EdgeBand || Math.Abs(wp.X - r) <= EdgeBand)) return 2;
            if (inX && Math.Abs(wp.Y - tl.Y) <= EdgeBand) return 1;
            return 0;
        }

        Cursor edgeCursor;
        void UpdateEdgeCursor(Point wp)
        {
            int m = resizeMode != 0 ? resizeMode : (dragging || pressEntry != null ? 0 : EdgeAt(wp));
            var c = m == 1 ? Cursors.SizeNS : m == 2 ? Cursors.SizeWE : null;
            if (c != edgeCursor) { edgeCursor = c; Cursor = c; }
        }

        bool EdgeDown(MouseButtonEventArgs e)
        {
            int m = EdgeAt(e.GetPosition(rootGrid));
            if (m == 0) return false;
            HidePreview();
            POINT p; N.GetCursorPos(out p);
            Point tl = bg.TranslatePoint(new Point(0, 0), rootGrid);
            rsSide = e.GetPosition(rootGrid).X < tl.X + bg.ActualWidth / 2 ? -1 : 1;
            StartResize(m, p);
            CaptureMouse();
            e.Handled = true;
            return true;
        }

        DateTime rsFreezeUntil;      // bırakıldıktan hemen sonra yanlışlıkla simge tıklanmasın
        DispatcherTimer rsSettle;

        void StartResize(int m, POINT p)
        {
            if (rsSettle != null && rsSettle.IsEnabled) { rsSettle.Stop(); }
            resizeMode = m; dragging = true; rsChanged = false;
            rsStartX = p.X; rsStartY = p.Y; rsStartSize = cfg.iconSize; rsStartGap = (int)Gap;
            HidePreview();
            panel.IsHitTestVisible = false;   // ayarlarken simgeler donar
            // pencere en büyük boyuta yer açsın: sürerken pencere boyutu hiç değişmesin
            double maxH = Math.Max(cfg.magnifiedSize - cfg.iconSize + 80, 80 * 1.6) + DotH + Pad * 2 + cfg.bottomGap + 46;
            if (Height < maxH) { Height = maxH; Top = SystemParameters.PrimaryScreenHeight - maxH; }
        }

        bool EdgeMove()
        {
            if (resizeMode == 0) return false;
            if (!IsMouseCaptured) { EdgeUp(); return true; }
            POINT p; N.GetCursorPos(out p);
            ResizeTo(p);
            return true;
        }

        // Yalnızca hedef değer değişir; simgeler AnimTick'te her karede yumuşakça hedefe kayar (yeniden kurulum yok)
        void ResizeTo(POINT p)
        {
            if (resizeMode == 1)
            {
                int size = (int)Math.Max(32, Math.Min(80, rsStartSize + Math.Round((rsStartY - p.Y) / dpi)));
                if (size == cfg.iconSize) return;
                int extra = Math.Max(0, cfg.magnifiedSize - cfg.iconSize);
                cfg.iconSize = size; cfg.magnifiedSize = Math.Min(196, size + extra);
            }
            else
            {
                int n = Math.Max(1, layout.Count);
                double dx = (p.X - rsStartX) / dpi * rsSide;          // Dock ortalı: kenar dx kayarsa genişlik 2·dx değişir
                int gap = (int)Math.Max(2, Math.Min(40, rsStartGap + Math.Round(2 * dx / n)));
                if (gap == (int)Gap) return;
                cfg.iconGap = gap;
            }
            rsChanged = true;
        }

        // AnimTick her karede çağırır: zemin, boşluklar ve ayraçlar o anki simge boyutuna uyar
        void ResizeFrame()
        {
            if (resizeMode == 0 && (rsSettle == null || !rsSettle.IsEnabled)) return;
            double cur = cfg.iconSize;
            foreach (var sl in layout) if (sl.entry != null) { cur = sl.entry.size; break; }
            bg.Height = cur + DotH + Pad * 2;
            bg.CornerRadius = new CornerRadius(Math.Round(bg.Height * 0.3));
            double g = Gap;
            foreach (UIElement c in panel.Children)
            {
                var fe = c as FrameworkElement;
                if (fe == null) continue;
                if ("sep".Equals(fe.Tag)) { fe.Width = SepW + g; fe.Height = cur + DotH; }
                else
                {
                    var m = fe.Margin; double cg = m.Left + (g / 2 - m.Left) * 0.35;
                    if (Math.Abs(cg - g / 2) < 0.2) cg = g / 2;
                    fe.Margin = new Thickness(cg, 0, cg, 0);
                }
            }
        }

        bool EdgeUp()
        {
            if (resizeMode == 0) return false;
            resizeMode = 0;
            if (IsMouseCaptured) ReleaseMouseCapture();
            rsFreezeUntil = DateTime.Now.AddMilliseconds(400);
            // simgeler son boyuta otursun, sonra bir kez yeniden kurulup kaydedilsin
            if (rsSettle == null)
            {
                rsSettle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
                rsSettle.Tick += (s, e) =>
                {
                    rsSettle.Stop();
                    dragging = false;
                    RecreateAll(false);
                    if (rsChanged) CommitIconSizes();
                };
            }
            rsSettle.Stop(); rsSettle.Start();
            return true;
        }

        public bool ResizeFrozen { get { return resizeMode != 0 || (rsSettle != null && rsSettle.IsEnabled) || DateTime.Now < rsFreezeUntil; } }

        // test: "size:20" ya da "gap:-30" — fare o kadar piksel sürüklenmiş gibi
        void TestEdge(string q)
        {
            var parts = q.Split(':');
            int m = parts[0] == "gap" ? 2 : 1, d = int.Parse(parts[1]);
            POINT p; N.GetCursorPos(out p);
            rsSide = 1;
            StartResize(m, p);
            if (m == 1) p.Y -= d; else p.X += d;
            ResizeTo(p);
            EdgeUp();
            Log("Kenar testi " + q + ": boyut " + cfg.iconSize + ", aralık " + Gap + ", büyütme " + cfg.magnifiedSize);
        }

        // Sürerken yalnızca görünüm yenilenir; kayıt ve ekran alanı en sonda bir kez
        public void PreviewIconSizes(int icon, int magnified)
        {
            int extra = Math.Max(0, cfg.magnifiedSize - cfg.iconSize);
            icon = Math.Max(32, Math.Min(80, icon));
            int mag = magnified < 0 ? icon + extra : magnified;
            mag = Math.Max(icon, Math.Min(196, mag));
            if (icon == cfg.iconSize && mag == cfg.magnifiedSize) return;
            cfg.iconSize = icon; cfg.magnifiedSize = mag;
            RecreateAll(false);
        }

        public void SetIconGap(int gap)
        {
            cfg.iconGap = Math.Max(2, Math.Min(40, gap));
            RecreateAll(false); CommitIconSizes();
        }

        public void CommitIconSizes()
        {
            SaveConfig(); SetAppBarPos(); RefreshRunning();
        }

        // ---------------------------------------------------------- İndirilenler yığını
        DockEntry downloads;
        FileSystemWatcher dlWatch;
        DispatcherTimer dlDebounce;
        static readonly string[] PartialExt = { ".crdownload", ".part", ".tmp", ".partial", ".download", ".opdownload" };

        public static string DownloadsDir
        {
            get
            {
                string p = Shell.ResolveKnownFolder("{374DE290-123F-4565-9164-39C4925E467B}");
                if (string.IsNullOrEmpty(p) || p.StartsWith("{")) p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                return p;
            }
        }

        void CreateDownloads()
        {
            downloads = null;
            if (!cfg.dockDownloads || !Directory.Exists(DownloadsDir)) return;
            downloads = CreateEntry(new DockItemConfig { name = L.T("İndirilenler", "Downloads"), kind = "downloads", launch = DownloadsDir }, false);
            WatchDownloads();
        }

        void WatchDownloads()
        {
            if (dlWatch != null) return;
            try
            {
                dlDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                dlDebounce.Tick += (s, e) => { dlDebounce.Stop(); RefreshDownloads(); };
                dlWatch = new FileSystemWatcher(DownloadsDir) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
                FileSystemEventHandler h = (s, e) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    dlDebounce.Stop(); dlDebounce.Start();
                    if (e != null && e.ChangeType == WatcherChangeTypes.Created && badges != null) badges.Poke();   // yeni indirme: çubuk hemen çıksın
                }));
                dlWatch.Created += h; dlWatch.Deleted += h; dlWatch.Changed += h;
                dlWatch.Renamed += (s, e) => h(s, null);
                dlWatch.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log("İndirilenler izlenemiyor: " + ex.Message); }
        }

        void StopDownloadsWatch()
        {
            try { if (dlWatch != null) { dlWatch.EnableRaisingEvents = false; dlWatch.Dispose(); } } catch { }
            dlWatch = null;
        }

        public DockEntry DownloadsEntry { get { return downloads; } }
        public DockBadges Badges { get { return badges; } }

        // tek zıplama (indirme bitti)
        public void BounceOnce(DockEntry e)
        {
            if (e == null || e.bounce == null) return;
            var a = new DoubleAnimation(0, -cfg.iconSize * 0.35, TimeSpan.FromMilliseconds(260)) { AutoReverse = true, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            e.bounce.BeginAnimation(TranslateTransform.YProperty, a);
        }

        void RefreshDownloads()
        {
            if (downloads == null) return;
            downloads.img.Source = DownloadsIcon();
        }

        static List<string> NewestDownloads(int n) { return NewestIn(DownloadsDir, n); }

        static List<string> NewestIn(string dir, int n)
        {
            try
            {
                var di = new DirectoryInfo(dir);
                return di.EnumerateFileSystemInfos()
                    .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !PartialExt.Contains(f.Extension.ToLowerInvariant()) && !f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.CreationTime > f.LastWriteTime ? f.CreationTime : f.LastWriteTime)
                    .Take(n).Select(f => f.FullName).ToList();
            }
            catch { return new List<string>(); }
        }

        // En yeni üç öğe hafifçe döndürülmüş bir deste gibi üst üste çizilir; en yenisi en üstte
        ImageSource DownloadsIcon() { return StackIcon(DownloadsDir); }

        public ImageSource StackIcon(string dir)
        {
            var items = NewestIn(dir, 3);
            if (items.Count == 0) return Shell.Icon(DownloadsDir, true) ?? Shell.FileIcon(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "imageres.dll"), -184, true);
            const double S = 256;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double[] angles = { -9, 7, 0 };
                double[] dx = { -14, 14, 0 };
                int start = 3 - items.Count;
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    int slot = start + (items.Count - 1 - i);
                    var src = Shell.Thumb(items[i], true, 256) ?? Shell.Icon(items[i], true);
                    if (src == null) continue;
                    src = TrimTransparent(src);
                    // her öğe aynı boyda kare bir karta kırpılır; ince açık kenar fotoğraf gibi gösterir
                    dc.PushTransform(new RotateTransform(angles[slot], S / 2, S / 2 + 20));
                    var r = new Rect(S / 2 - 92 + dx[slot], S / 2 - 92 + 8, 184, 184);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Rect(r.X + 2, r.Y + 7, r.Width, r.Height), 18, 18);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF7)), null, r, 18, 18);
                    var inner = new Rect(r.X + 6, r.Y + 6, r.Width - 12, r.Height - 12);
                    dc.DrawRoundedRectangle(new ImageBrush(src) { Stretch = Stretch.UniformToFill }, null, inner, 13, 13);
                    dc.Pop();
                }
            }
            var rtb = new RenderTargetBitmap((int)S, (int)S, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv); rtb.Freeze();
            return rtb;
        }

        // Windows'un küçük resimleri kareye saydam kenarlarla oturtulur; kırpmadan önce bu kenarlar atılır
        static ImageSource TrimTransparent(ImageSource img)
        {
            var bs = img as BitmapSource;
            if (bs == null) return img;
            try
            {
                var src = new FormatConvertedBitmap(bs, PixelFormats.Bgra32, null, 0);
                int w = src.PixelWidth, h = src.PixelHeight;
                var px = new byte[w * h * 4];
                src.CopyPixels(px, w * 4, 0);
                int x0 = w, y0 = h, x1 = -1, y1 = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (px[(y * w + x) * 4 + 3] > 16) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                if (x1 < 0 || (x0 == 0 && y0 == 0 && x1 == w - 1 && y1 == h - 1)) return img;
                var c = new CroppedBitmap(src, new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1)); c.Freeze();
                return c;
            }
            catch { return img; }
        }

        // ---------------------------------------------------------- küçültülen pencereler
        readonly List<DockEntry> minis = new List<DockEntry>();
        const int MaxMinis = 8;

        // Küçültme başlarken çağrılır: kutucuk hemen eklenir ki animasyon oraya insin
        public void PrepareMinimized(IntPtr h)
        {
            if (!cfg.minimizeToCorner || minis.Any(m => m.minH == h)) return;
            var w = (lastWins ?? new List<WinInfo>()).FirstOrDefault(x => x.h == h);
            if (w == null) return;
            AddMini(w);
            RebuildPanel();
            UpdateLayout();
        }

        DockEntry AddMini(WinInfo w)
        {
            var e = CreateEntry(new DockItemConfig { kind = "minwin", name = w.title, exe = w.exe, aumid = w.aumid }, false);
            e.minH = w.h;
            e.img.Source = MiniIcon(w);
            e.dot.Visibility = Visibility.Collapsed;
            minis.Add(e);
            while (minis.Count > MaxMinis) minis.RemoveAt(0);
            return e;
        }

        ImageSource MiniIcon(WinInfo w)
        {
            ImageSource app = null;
            try
            {
                if (!string.IsNullOrEmpty(w.aumid)) app = Shell.Icon("shell:AppsFolder\\" + w.aumid, true);
                if (app == null && !string.IsNullOrEmpty(w.exe) && File.Exists(w.exe)) app = Shell.FileIcon(w.exe, 0, true);
            }
            catch { }
            var snap = minimizeFx != null ? minimizeFx.SnapshotOf(w.h) : null;
            const double S = 256;
            if (snap == null)
            {
                // görüntüsü yok (Frost açılmadan önce küçültülmüş): uygulama simgeli sade bir pencere kartı
                var cv = new DrawingVisual();
                using (var dc = cv.RenderOpen())
                {
                    var card = new Rect(14, 40, 228, 176);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Rect(card.X, card.Y + 5, card.Width, card.Height), 14, 14);
                    dc.DrawRoundedRectangle(new SolidColorBrush(dark ? Color.FromRgb(0x3A, 0x3A, 0x3E) : Color.FromRgb(0xF4, 0xF4, 0xF6)), new Pen(new SolidColorBrush(dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0)), 2), card, 14, 14);
                    dc.PushClip(new RectangleGeometry(card, 14, 14));
                    dc.DrawRectangle(new SolidColorBrush(dark ? Color.FromRgb(0x2A, 0x2A, 0x2E) : Color.FromRgb(0xE2, 0xE2, 0xE6)), null, new Rect(card.X, card.Y, card.Width, 30));
                    dc.Pop();
                    string[] dots = { "#FFFF5F57", "#FFFEBC2E", "#FF28C840" };
                    for (int i = 0; i < 3; i++) dc.DrawEllipse((Brush)new BrushConverter().ConvertFromString(dots[i]), null, new Point(card.X + 20 + i * 18, card.Y + 15), 5.5, 5.5);
                    if (app != null) dc.DrawImage(app, new Rect(S / 2 - 52, card.Y + 50, 104, 104));
                }
                var cb = new RenderTargetBitmap((int)S, (int)S, 96, 96, PixelFormats.Pbgra32);
                cb.Render(cv); cb.Freeze();
                return cb;
            }
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double box = 230, k = box / Math.Max(snap.PixelWidth, snap.PixelHeight);
                double iw = snap.PixelWidth * k, ih = snap.PixelHeight * k;
                var r = new Rect(S / 2 - iw / 2, S / 2 - ih / 2, iw, ih);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Rect(r.X, r.Y + 5, r.Width, r.Height), 10, 10);
                dc.PushClip(new RectangleGeometry(r, 10, 10));
                dc.DrawImage(snap, r);
                dc.Pop();
                if (app != null) dc.DrawImage(app, new Rect(S - 104, S - 104, 100, 100));   // sağ altta uygulama simgesi
            }
            var rtb = new RenderTargetBitmap((int)S, (int)S, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv); rtb.Freeze();
            return rtb;
        }

        // Tarama sonrası: küçük olmayan ya da kapanan pencerelerin kutucukları kalkar, yenileri eklenir
        bool SyncMinis(List<WinInfo> wins)
        {
            if (!cfg.minimizeToCorner) { bool had = minis.Count > 0; minis.Clear(); return had; }
            bool changed = false;
            foreach (var m in minis.ToList())
                if (!N.IsWindow(m.minH) || !N.IsIconic(m.minH) || !wins.Any(w => w.h == m.minH)) { minis.Remove(m); changed = true; }
            foreach (var w in wins)
                if (N.IsIconic(w.h) && !minis.Any(m => m.minH == w.h) && !(stage != null && stage.Holds(w.h))) { AddMini(w); changed = true; }
            foreach (var m in minis)
            {
                var w = wins.FirstOrDefault(x => x.h == m.minH);
                if (w != null && w.title != m.cfg.name) m.cfg.name = w.title;
            }
            return changed;
        }

        void ClickMini(DockEntry e)
        {
            IntPtr h = e.minH;
            Action done = () => { Activate(h); minis.Remove(e); RebuildPanel(); };
            if (minimizeFx != null && minimizeFx.Restore(h, done)) return;
            done();
        }

        void MiniMenu(DockEntry e)
        {
            var cm = new ContextMenu();
            cm.Items.Add(Mi(L.T("Aç", "Open"), () => ClickMini(e)));
            cm.Items.Add(Mi(L.T("Pencereyi Kapat", "Close Window"), () => { N.PostMessage(e.minH, 0x10, IntPtr.Zero, IntPtr.Zero); minis.Remove(e); RebuildPanel(); }));
            cm.Items.Add(Sep());
            cm.Items.Add(Check(L.T("Küçültülenler sağ köşede", "Minimized windows in the corner"), cfg.minimizeToCorner, () => SetMinimizeToCorner(!cfg.minimizeToCorner)));
            ShowMenu(cm);
        }

        public void SetMinimizeToCorner(bool on)
        {
            cfg.minimizeToCorner = on; SaveConfig();
            if (!on) minis.Clear();
            else if (lastWins != null) SyncMinis(lastWins);
            RebuildPanel();
        }

        public void SetDockDownloads(bool on)
        {
            cfg.dockDownloads = on; SaveConfig();
            if (on) CreateDownloads(); else { downloads = null; StopDownloadsWatch(); }
            RebuildPanel();
        }

        void DownloadsMenu(DockEntry e)
        {
            var cm = new ContextMenu();
            cm.Items.Add(Mi(L.T("İndirilenler'i Aç", "Open Downloads"), () => { if (!ActivateExplorerWindow(SafeDirName(DownloadsDir))) System.Diagnostics.Process.Start("explorer.exe", "\"" + DownloadsDir + "\""); }));
            var newest = NewestDownloads(1);
            if (newest.Count > 0)
            {
                string f = newest[0];
                cm.Items.Add(Mi(L.T("En yeniyi göster: ", "Show newest: ") + Path.GetFileName(f), () => { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f + "\""); } catch { } }));
            }
            cm.Items.Add(Sep());
            cm.Items.Add(Mi(L.T("Dock'tan Kaldır", "Remove from Dock"), () => SetDockDownloads(false)));
            ShowMenu(cm);
        }

        // ---------------------------------------------------------- canlı çöp kutusu
        bool trashLifted;

        // Dosya çöpün üzerine gelince kutu hafifçe kalkar ve büyür
        void LiftTrash(bool up)
        {
            if (trash == null || up == trashLifted) return;
            trashLifted = up;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            trash.bounce.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(up ? -cfg.iconSize * 0.16 : 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            trash.pulse.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(up ? 1.12 : 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            trash.pulse.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(up ? 1.12 : 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }

        // Çöpe atınca ya da boşaltınca: kısa bir sıkışıp açılma (buruşma) ve sallanma
        void Crumple(DockEntry e)
        {
            if (e == null) return;
            var d = TimeSpan.FromMilliseconds(420);
            var sx = new DoubleAnimationUsingKeyFrames { Duration = d };
            sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromPercent(0.25)));
            sx.KeyFrames.Add(new EasingDoubleKeyFrame(0.9, KeyTime.FromPercent(0.5)));
            sx.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), new ElasticEase { Oscillations = 1, Springiness = 4 }));
            var sy = new DoubleAnimationUsingKeyFrames { Duration = d };
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(0.86, KeyTime.FromPercent(0.25)));
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.06, KeyTime.FromPercent(0.5)));
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), new ElasticEase { Oscillations = 1, Springiness = 4 }));
            var rot = new DoubleAnimationUsingKeyFrames { Duration = d };
            rot.KeyFrames.Add(new EasingDoubleKeyFrame(-6, KeyTime.FromPercent(0.2)));
            rot.KeyFrames.Add(new EasingDoubleKeyFrame(5, KeyTime.FromPercent(0.45)));
            rot.KeyFrames.Add(new EasingDoubleKeyFrame(-2, KeyTime.FromPercent(0.7)));
            rot.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            e.pulse.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
            e.pulse.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
            e.tilt.BeginAnimation(RotateTransform.AngleProperty, rot);
        }

        void EmptyTrash()
        {
            N.SHEmptyRecycleBin(hwnd, null, 0);
            var before = trash != null ? trash.img.Source : null;
            RefreshTrash();
            if (trash != null && trash.img.Source != before) Crumple(trash);
        }
    }
}

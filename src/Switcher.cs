// Frost Alt+Tab: macOS Cmd+Tab tarzı uygulama geçişi + seçili uygulamanın pencereleri için canlı önizleme şeridi
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    public class SwApp
    {
        public string key, name;
        public ImageSource icon;
        public List<IntPtr> group;   // pencere grubu kartı ise grup sırası
        public WinInfo front;        // en son kullanılan pencere
        public List<WinInfo> wins = new List<WinInfo>();
        public TextBlock nameText;
        public Image img;
    }

    // ------------------------------------------------------------------ uygulama paneli (büyük simgeler)
    public class SwitcherWindow : Window
    {
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI");
        static readonly CompareInfo Tr = new CultureInfo("tr-TR").CompareInfo;
        const double ShadowMargin = 44, PadX = 14, PadTop = 14, PadBottom = 14, NameH = 26;

        readonly DockWindow dock;
        readonly SwStrip strip;
        List<SwApp> allApps = new List<SwApp>();
        List<SwApp> apps = new List<SwApp>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        int sel, winSel = -1;
        string query = "";
        double cell = 124, iconPx = 92;
        // karo yüksekliği: üst boşluk + simge + ad satırı + alt boşluk
        double RowH { get { return (cell - iconPx) / 2 + iconPx + NameH + 6; } }
        bool dark;

        readonly DispatcherTimer showTimer, stripTimer;
        Border panel, highlight, queryPill;
        TextBlock queryText;
        StackPanel row;
        TranslateTransform hlShift;
        ScaleTransform panelScale;

        public bool Active { get; private set; }
        public string Query { get { return query; } }

        public SwitcherWindow(DockWindow d)
        {
            dock = d;
            Title = "Frost Pencere Geçişi";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            Left = -10000; Top = -10000; Width = 10; Height = 10;

            highlight = new Border { CornerRadius = new CornerRadius(20) };
            hlShift = new TranslateTransform();
            highlight.RenderTransform = hlShift;
            row = new StackPanel { Orientation = Orientation.Horizontal };
            var stage = new Grid();
            var hlCanvas = new Canvas();
            hlCanvas.Children.Add(highlight);
            stage.Children.Add(hlCanvas);
            stage.Children.Add(row);

            queryText = new TextBlock { FontSize = 13.5, FontFamily = UiFont, VerticalAlignment = VerticalAlignment.Center };
            queryPill = new Border { Child = queryText, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 4, 12, 5), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };

            var content = new StackPanel { Margin = new Thickness(PadX, PadTop, PadX, PadBottom) };
            content.Children.Add(queryPill);
            content.Children.Add(stage);

            panelScale = new ScaleTransform(1, 1);
            panel = new Border
            {
                Child = content, CornerRadius = new CornerRadius(28), BorderThickness = new Thickness(1),
                Margin = new Thickness(ShadowMargin), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = panelScale,
                Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Direction = 270, Opacity = 0.35, RenderingBias = RenderingBias.Performance }
            };
            var root = new Grid();
            root.Children.Add(panel);
            Content = root;
            UseLayoutRounding = true;

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(h, -20, N.GetWindowLong(h, -20) | 0x80 | 0x08000000);   // araç penceresi, odak almaz
                HwndSource.FromHwnd(h).AddHook((IntPtr hw, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x21) { handled = true; return (IntPtr)3; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                    return IntPtr.Zero;
                });
            };
            new WindowInteropHelper(this).EnsureHandle();

            strip = new SwStrip(d, this);
            showTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
            showTimer.Tick += (s, e) => { showTimer.Stop(); if (Active) ShowUi(); };
            stripTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(170) };
            stripTimer.Tick += (s, e) => { stripTimer.Stop(); ShowStrip(); };
        }

        static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        void ApplyTheme()
        {
            dark = dock.IsDark;
            panel.Background = B(dark ? "#E6242426" : "#EBF6F6F8");
            panel.BorderBrush = B(dark ? "#2EFFFFFF" : "#B3FFFFFF");
            highlight.Background = B(dark ? "#30FFFFFF" : "#1C000000");
            queryPill.Background = B(dark ? "#26FFFFFF" : "#14000000");
            queryText.Foreground = B(dark ? "#FFF2F2F7" : "#FF1D1D1F");
        }

        // ---------------------------------------------------------- veriler
        string NameOf(WinInfo w)
        {
            string n;
            if (!names.TryGetValue(w.key, out n)) { n = DockWindow.AppDisplayName(w); names[w.key] = n; }
            return n ?? "";
        }

        public ImageSource IconOf(WinInfo w)
        {
            ImageSource img;
            if (icons.TryGetValue(w.key, out img)) return img;
            try
            {
                if (w.aumid != null) img = Shell.Icon("shell:AppsFolder\\" + w.aumid, true, 256);
                if (img == null && w.exe != null) img = Shell.FileIcon(w.exe, 0, true, 256) ?? Shell.Icon(w.exe, true, 256);
            }
            catch { }
            icons[w.key] = img;
            return img;
        }

        void Begin()
        {
            Active = true;
            query = "";
            winSel = -1;
            marks.Clear();
            var order = new List<SwApp>();
            var map = new Dictionary<string, SwApp>();
            List<WinInfo> wins;
            try { wins = WinScan.Scan(dock.SelfPid).Take(80).ToList(); } catch { wins = new List<WinInfo>(); }
            foreach (var w in wins)   // pencereler en son kullanılandan geriye sıralı gelir; uygulama sırası da öyle olur
            {
                SwApp a;
                var grp = dock.GroupOf(w.h);
                string key = grp != null ? "grp:" + grp[0].ToInt64() : w.key;   // gruptaki pencereler tek kartta toplanır
                if (!map.TryGetValue(key, out a))
                {
                    a = new SwApp { key = key, name = NameOf(w), icon = IconOf(w), group = grp, front = w };
                    map[key] = a; order.Add(a);
                }
                a.wins.Add(w);
            }
            foreach (var a in order.Where(x => x.group != null))
            {
                var g = a.group;
                a.wins = a.wins.OrderBy(x => g.IndexOf(x.h)).ToList();
                var names = a.wins.Select(x => NameOf(x)).Distinct().ToList();
                a.name = string.Join(" + ", names);
                a.icon = GroupIcon(a.wins.Select(x => IconOf(x)).ToList());
            }
            allApps = order;
            apps = order;
        }

        // Test: Alt+Tab kartlarını ekran açmadan listele
        public string DebugCards() { Begin(); Active = false; return string.Join(" | ", allApps.Select(x => (x.group != null ? "[GRUP] " : "") + x.name + " (" + x.wins.Count + ")")); }

        // Grup kartı simgesi: üyelerin simgeleri yuvarlak buzlu bir karonun içinde
        ImageSource GroupIcon(List<ImageSource> list)
        {
            const int S = 128;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(dock.IsDark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(46, 0, 0, 0)), null, new Rect(4, 4, S - 8, S - 8), 28, 28);
                int n = Math.Min(4, list.Count);
                if (n == 2)
                {
                    double sz = 70;
                    dc.DrawImage(list[0], new Rect(12, 12, sz, sz));
                    dc.DrawImage(list[1], new Rect(S - 12 - sz, S - 12 - sz, sz, sz));
                }
                else
                {
                    double sz = 50, pad = 12, gap = S - pad * 2 - sz * 2;
                    for (int i = 0; i < n; i++)
                    {
                        double x = pad + (i % 2) * (sz + gap), y = pad + (i / 2) * (sz + gap);
                        if (n == 3 && i == 2) x = (S - sz) / 2;
                        if (list[i] != null) dc.DrawImage(list[i], new Rect(x, y, sz, sz));
                    }
                }
            }
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(S, S, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        // ---------------------------------------------------------- klavye kancasından gelen komutlar
        public void Next(bool backwards)
        {
            if (!Active)
            {
                Begin();
                if (apps.Count == 0) { Active = false; return; }
                sel = apps.Count > 1 ? (backwards ? apps.Count - 1 : 1) : 0;
                showTimer.Start();   // hızlı Alt+Tab: ekran görünmeden önceki uygulamaya geçilir
                return;
            }
            if (apps.Count == 0) return;
            winSel = -1;
            sel = (sel + (backwards ? -1 : 1) + apps.Count) % apps.Count;
            if (IsVisible) UpdateSel(true); else ShowUi();
        }

        public void Move(int dx, int dy)
        {
            if (!Active || apps.Count == 0) return;
            if (!IsVisible) ShowUi();
            var app = apps[sel];
            if (dy > 0 && winSel < 0 && app.wins.Count > 0) { winSel = 0; stripTimer.Stop(); ShowStrip(); return; }
            if (dy < 0 && winSel >= 0) { winSel = -1; strip.SetSel(-1); return; }
            if (dx == 0) return;
            if (winSel >= 0) { winSel = (winSel + dx + Math.Min(app.wins.Count, SwStrip.MaxCards)) % Math.Min(app.wins.Count, SwStrip.MaxCards); strip.SetSel(winSel); }
            else { sel = (sel + dx + apps.Count) % apps.Count; UpdateSel(true); }
        }

        // ---------------------------------------------------------- pencere grupları: Boşluk ile seçim sırasına göre işaretle
        readonly List<IntPtr> marks = new List<IntPtr>();
        public int MarkIndex(IntPtr h) { return marks.IndexOf(h) + 1; }
        public static string MarkGlyph(int n) { return n >= 1 && n <= 9 ? ((char)(0x2460 + n - 1)).ToString() : n.ToString(); }   // ① ② ③

        public void ToggleMark()
        {
            if (!Active || sel >= apps.Count) return;
            showTimer.Stop();
            var app = apps[sel];
            WinInfo w = (winSel >= 0 && winSel < app.wins.Count) ? app.wins[winSel] : (app.wins.FirstOrDefault(x => !N.IsIconic(x.h)) ?? app.wins.FirstOrDefault());
            if (w == null) return;
            if (marks.Contains(w.h)) marks.Remove(w.h);
            else if (marks.Count < 6) marks.Add(w.h);
            ShowUi();
            stripTimer.Stop();
            ShowStrip();
        }

        public void Commit()
        {
            if (!Active) return;
            showTimer.Stop(); stripTimer.Stop();
            var marked = marks.Where(h => N.IsWindow(h)).ToList();
            if (marked.Count >= 2)   // iki ya da daha fazla pencere işaretlendiyse yan yana diz
            {
                marks.Clear();
                HideAll();
                Active = false;
                dock.CreateGroup(marked);
                return;
            }
            WinInfo target = null;
            bool isGroup = false;
            if (sel >= 0 && sel < apps.Count)
            {
                var app = apps[sel];
                isGroup = app.group != null;
                if (winSel >= 0 && winSel < app.wins.Count) target = app.wins[winSel];
                else if (isGroup) target = app.front;   // grup: en son kullanılan üyesine dön, grup birlikte gelir
                else target = app.wins.FirstOrDefault(w => !N.IsIconic(w.h)) ?? app.wins.FirstOrDefault();
            }
            HideAll();
            Active = false;
            if (target != null) { if (isGroup) dock.ActivateGroup(target.h); else DockWindow.ForceForeground(target.h); }
        }

        public void CommitWindow(int index) { winSel = index; Commit(); }
        public void HoverWindow(int index) { winSel = index; strip.SetSel(index); }

        public void Cancel() { showTimer.Stop(); stripTimer.Stop(); HideAll(); Active = false; }

        public void Type(char c) { if (!Active) return; query += c; Filter(); }
        public void Backspace() { if (!Active || query.Length == 0) return; query = query.Substring(0, query.Length - 1); Filter(); }

        public void CloseSelected()   // W: seçili pencereyi (ya da uygulamanın öndeki penceresini) kapat
        {
            if (!Active || sel >= apps.Count) return;
            var app = apps[sel];
            var w = (winSel >= 0 && winSel < app.wins.Count) ? app.wins[winSel] : app.wins.FirstOrDefault();
            if (w == null) return;
            N.PostMessage(w.h, 0x10, IntPtr.Zero, IntPtr.Zero);
            app.wins.Remove(w);
            winSel = app.wins.Count == 0 ? -1 : Math.Min(winSel, app.wins.Count - 1);
            if (app.wins.Count == 0) RemoveApp(app); else { ShowUi(); }
        }

        public void QuitSelectedApp()   // Q: uygulamanın tüm pencerelerini kapat
        {
            if (!Active || sel >= apps.Count) return;
            var app = apps[sel];
            foreach (var w in app.wins) N.PostMessage(w.h, 0x10, IntPtr.Zero, IntPtr.Zero);
            RemoveApp(app);
        }

        public void HideSelectedApp()   // H: uygulamayı gizle (tüm pencerelerini küçült)
        {
            if (!Active || sel >= apps.Count) return;
            foreach (var w in apps[sel].wins) N.ShowWindow(w.h, 7);   // SW_SHOWMINNOACTIVE
            ShowStrip();
        }

        void RemoveApp(SwApp app)
        {
            allApps.Remove(app);
            apps = apps.Where(a => a != app).ToList();
            if (apps.Count == 0) { Cancel(); return; }
            sel = Math.Min(sel, apps.Count - 1);
            winSel = -1;
            ShowUi();
        }

        void Filter()
        {
            const CompareOptions co = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            apps = query.Length == 0 ? allApps : allApps.Where(a => Tr.IndexOf(a.name ?? "", query, co) >= 0 || a.wins.Any(w => Tr.IndexOf(w.title ?? "", query, co) >= 0)).ToList();
            sel = 0; winSel = -1;
            showTimer.Stop();
            ShowUi();
        }

        // ---------------------------------------------------------- görünüm
        void ShowUi()
        {
            ApplyTheme();
            bool wasVisible = IsVisible;
            row.Children.Clear();
            double maxW = SystemParameters.PrimaryScreenWidth * 0.9 - ShadowMargin * 2 - PadX * 2;
            cell = Math.Min(124, Math.Max(72, maxW / Math.Max(1, apps.Count)));
            iconPx = Math.Round(cell * 0.74);
            Brush fg = B(dark ? "#FFF2F2F7" : "#FF1D1D1F");
            for (int i = 0; i < apps.Count; i++)
            {
                var a = apps[i];
                int idx = i;
                a.img = new Image { Source = a.icon, Width = iconPx, Height = iconPx, HorizontalAlignment = HorizontalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(a.img, BitmapScalingMode.HighQuality);
                bool allMin = a.wins.All(w => N.IsIconic(w.h));
                if (allMin) a.img.Opacity = 0.6;   // tüm pencereleri küçültülmüş uygulama soluk görünür
                var iconGrid = new Grid { Width = iconPx, Height = iconPx, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, (cell - iconPx) / 2, 0, 0) };
                iconGrid.Children.Add(a.img);
                if (a.wins.Count > 1 && a.group == null)   // birden fazla pencere: köşede sayı rozeti
                {
                    iconGrid.Children.Add(new Border
                    {
                        Background = B("#FFFF3B30"), CornerRadius = new CornerRadius(9), MinWidth = 18, Height = 18, Padding = new Thickness(5, 0, 5, 0),
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, -4, 0),
                        Child = new TextBlock { Text = a.wins.Count.ToString(), Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    });
                }
                var marked = a.wins.Select(w => MarkIndex(w.h)).Where(n => n > 0).OrderBy(n => n).ToList();
                if (marked.Count > 0)   // grup için seçilmiş: sol altta sıra rozeti
                {
                    iconGrid.Children.Add(new Border
                    {
                        Background = B(dark ? "#FF0A84FF" : "#FF007AFF"), CornerRadius = new CornerRadius(11), MinWidth = 22, Height = 22, Padding = new Thickness(6, 0, 6, 0),
                        BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5),
                        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-4, 0, 0, -4),
                        Child = new TextBlock { Text = string.Join("·", marked), Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.Bold, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    });
                }
                a.nameText = new TextBlock
                {
                    Text = a.name, Foreground = fg, FontSize = 12.5, FontFamily = UiFont, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = cell - 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0), Opacity = 0
                };
                var sp = new StackPanel { Width = cell, Height = RowH, Background = Brushes.Transparent, ClipToBounds = false };
                sp.Children.Add(iconGrid);
                sp.Children.Add(new Canvas { Height = NameH, Width = cell, ClipToBounds = false, Children = { a.nameText } });
                a.nameText.Loaded += (s, e) => { var t = (TextBlock)s; Canvas.SetLeft(t, (cell - t.ActualWidth) / 2); };
                sp.MouseEnter += (s, e) => { if (sel != idx) { sel = idx; winSel = -1; UpdateSel(true); } };
                sp.MouseLeftButtonUp += (s, e) => { e.Handled = true; sel = idx; winSel = -1; Commit(); };
                row.Children.Add(sp);
            }
            highlight.Width = cell; highlight.Height = RowH;   // simge + ad aynı yuvarlak karonun içinde
            queryPill.Visibility = query.Length > 0 || marks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            string markInfo = marks.Count == 0 ? "" : marks.Count == 1 ? L.T("1 pencere seçildi · Boşluk ile bir tane daha seç") : marks.Count + L.T(" pencere seçildi · Alt'ı bırakınca yan yana dizilir");
            queryText.Text = query.Length > 0 ? "⌕  " + query + (markInfo.Length > 0 ? "   ·   " + markInfo : "") : markInfo;
            if (apps.Count == 0)
                row.Children.Add(new TextBlock { Text = L.T("Eşleşen uygulama yok"), Foreground = fg, Opacity = 0.7, FontSize = 14, FontFamily = UiFont, Margin = new Thickness(30, 30, 30, 30) });

            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var sz = panel.DesiredSize;
            Width = Math.Ceiling(sz.Width); Height = Math.Ceiling(sz.Height);
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = SystemParameters.PrimaryScreenHeight * 0.40 - Height / 2;
            if (!wasVisible)
            {
                Show();
                var dur = TimeSpan.FromMilliseconds(150);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur));
                panelScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1, dur) { EasingFunction = ease });
                panelScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1, dur) { EasingFunction = ease });
            }
            UpdateLayout();
            UpdateSel(false);
        }

        void UpdateSel(bool animate)
        {
            if (apps.Count == 0) { highlight.Visibility = Visibility.Collapsed; strip.HideStrip(); return; }
            highlight.Visibility = Visibility.Visible;
            double x = sel * cell;
            if (animate) hlShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { hlShift.BeginAnimation(TranslateTransform.XProperty, null); hlShift.X = x; }
            for (int i = 0; i < apps.Count; i++)
                if (apps[i].nameText != null)
                    apps[i].nameText.BeginAnimation(OpacityProperty, new DoubleAnimation(i == sel ? 1 : 0, TimeSpan.FromMilliseconds(i == sel ? 140 : 80)));
            // pencere şeridi seçim bir an durunca güncellenir (Tab'a hızlı basarken titremesin)
            if (strip.IsVisible) { stripTimer.Stop(); stripTimer.Start(); }
            else { stripTimer.Stop(); stripTimer.Start(); }
        }

        void ShowStrip()
        {
            if (!Active || !IsVisible || sel >= apps.Count) return;
            var app = apps[sel];
            if (app.wins.Count == 0) { strip.HideStrip(); return; }
            double centerX = Left + Width / 2;
            double top = Top + Height - ShadowMargin + 10;
            strip.ShowFor(app, winSel, centerX, top);
        }

        void HideAll()
        {
            strip.HideStrip();
            if (IsVisible) Hide();
        }
    }

    // ------------------------------------------------------------------ pencere şeridi (canlı önizlemeler)
    class SwThumb { public WinInfo w; public IntPtr thumb; public Border card, holder; public double tw, th, aspect = 1.6; public bool minimized; }

    public class SwStrip : Window
    {
        public const int MaxCards = 8;
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        readonly DockWindow dock;
        readonly SwitcherWindow owner;
        IntPtr hwnd;
        double dpi = 1;
        readonly StackPanel row;
        readonly Border frame;
        readonly List<SwThumb> cards = new List<SwThumb>();
        SwApp current;
        Brush fg, selBg, accent, minBg;

        public SwStrip(DockWindow d, SwitcherWindow o)
        {
            dock = d; owner = o;
            Title = "Frost Pencere Şeridi";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            Left = -10000; Top = -10000; Width = 10; Height = 10;
            row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
            frame = new Border { Child = row, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
            var root = new Grid { Background = Brushes.Transparent };
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
            root.Children.Add(frame);
            Content = root;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000);
                var src = HwndSource.FromHwnd(hwnd);
                src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x21) { handled = true; return (IntPtr)3; }
                    return IntPtr.Zero;
                });
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                MB.PrepareGlass(src, false);
                int round = 2; MB.DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            };
            new WindowInteropHelper(this).EnsureHandle();
        }

        static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        public void ShowFor(SwApp app, int selIndex, double centerX, double top)
        {
            bool dark = dock.IsDark;
            fg = B(dark ? "#FFF2F2F2" : "#FF1D1D1F");
            selBg = B(dark ? "#26FFFFFF" : "#17000000");
            accent = B(dark ? "#FF0A84FF" : "#FF007AFF");
            minBg = B(dark ? "#1AFFFFFF" : "#10000000");
            frame.BorderBrush = B(dark ? "#33FFFFFF" : "#99FFFFFF");
            MB.ApplyAcrylic(hwnd, dark, dark ? unchecked((int)0xB0232020) : unchecked((int)0x8CF7F5F5));

            Clear();
            current = app;
            const double th = 118;
            for (int i = 0; i < Math.Min(app.wins.Count, MaxCards); i++)
            {
                var w = app.wins[i];
                var c = new SwThumb { w = w, minimized = N.IsIconic(w.h), th = th };
                if (!c.minimized && Dwm.DwmRegisterThumbnail(hwnd, w.h, out c.thumb) == 0)
                {
                    SIZE s;
                    if (Dwm.DwmQueryThumbnailSourceSize(c.thumb, out s) == 0 && s.cx > 0 && s.cy > 0) c.aspect = (double)s.cx / s.cy;
                }
                c.tw = (c.minimized || c.thumb == IntPtr.Zero) ? th * 1.2 : Math.Max(th * 0.8, Math.Min(th * 2.0, th * c.aspect));
                Build(c, i, app);
                cards.Add(c);
                row.Children.Add(c.card);
            }
            frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var sz = frame.DesiredSize;
            Width = Math.Ceiling(sz.Width); Height = Math.Ceiling(sz.Height);
            Left = Math.Max(8, Math.Min(SystemParameters.PrimaryScreenWidth - Width - 8, centerX - Width / 2));
            Top = top;
            if (!IsVisible) Show();
            UpdateLayout();
            SetSel(selIndex);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PlaceThumbs));
        }

        void Build(SwThumb c, int index, SwApp app)
        {
            c.holder = new Border { Width = c.tw, Height = c.th, CornerRadius = new CornerRadius(6), Background = (c.minimized || c.thumb == IntPtr.Zero) ? minBg : Brushes.Transparent };
            if (c.minimized || c.thumb == IntPtr.Zero)
                c.holder.Child = new Image { Source = app.icon, Width = 44, Height = 44, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var title = new TextBlock
            {
                Text = (owner.MarkIndex(c.w.h) > 0 ? SwitcherWindow.MarkGlyph(owner.MarkIndex(c.w.h)) + "  " : "") + (string.IsNullOrEmpty(c.w.title) ? app.name : c.w.title), Foreground = fg, FontSize = 12, FontFamily = UiFont,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = c.tw, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0),
                Opacity = c.minimized ? 0.65 : 1
            };
            var sp = new StackPanel();
            sp.Children.Add(c.holder);
            sp.Children.Add(title);
            c.card = new Border { Child = sp, Padding = new Thickness(8), Margin = new Thickness(3), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent };
            int idx = index;
            c.card.MouseEnter += (s, e) => owner.HoverWindow(idx);
            c.card.MouseLeftButtonUp += (s, e) => { e.Handled = true; owner.CommitWindow(idx); };
        }

        public void SetSel(int index)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                bool on = i == index;
                cards[i].card.Background = on ? selBg : Brushes.Transparent;
                cards[i].card.BorderBrush = on ? accent : Brushes.Transparent;
            }
        }

        void PlaceThumbs()
        {
            if (!IsVisible) return;
            foreach (var c in cards)
            {
                if (c.thumb == IntPtr.Zero) continue;
                Point p;
                try { p = c.holder.TransformToAncestor(this).Transform(new Point(0, 0)); } catch { continue; }
                double w = c.tw, h = c.th;
                if (w / h > c.aspect) w = h * c.aspect; else h = w / c.aspect;
                double x = p.X + (c.tw - w) / 2, y = p.Y + (c.th - h) / 2;
                var pr = new DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = 0x1 | 0x4 | 0x8 | 0x10,
                    rcDestination = new RECT { Left = (int)Math.Round(x * dpi), Top = (int)Math.Round(y * dpi), Right = (int)Math.Round((x + w) * dpi), Bottom = (int)Math.Round((y + h) * dpi) },
                    opacity = 255, fVisible = 1, fSourceClientAreaOnly = 0
                };
                Dwm.DwmUpdateThumbnailProperties(c.thumb, ref pr);
            }
        }

        void Clear()
        {
            foreach (var c in cards) if (c.thumb != IntPtr.Zero) { Dwm.DwmUnregisterThumbnail(c.thumb); c.thumb = IntPtr.Zero; }
            cards.Clear();
            row.Children.Clear();
            current = null;
        }

        public void HideStrip()
        {
            Clear();
            if (IsVisible) Hide();
        }
    }
}

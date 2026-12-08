// Frost uygulama kütüphanesi (Launchpad): ekranın ortasında buzlu cam bir kart. Üstte arama, altında
// son açılanlar ve kategorilere ayrılmış (İnternet, Ofis, Medya, Oyunlar, Geliştirme, Araçlar…) uygulamalar.
// Simgeler Dock'taki gibi tek tip yuvarlak kare zemine oturur; arkadaki ekran yalnızca hafifçe kararır.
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
using System.Windows.Threading;

namespace Frost
{
    public class LpApp
    {
        public string name, path, target;   // path: shell:AppsFolder altındaki kimlik; target: kısayolun hedefi
        public bool isFolder, tool;
        public int cat;                     // kategori sırası (LaunchpadWindow.Cats)
        public List<LpApp> children = new List<LpApp>();
        public ImageSource icon, raw;       // icon: biçimlenmiş (yuvarlak kare), raw: uygulamanın kendi simgesi
    }

    public class LaunchpadWindow : Window
    {
        const double CellW = 108, IconPx = 60;
        static readonly Regex Junk = new Regex(
            @"uninstall|kaldır|documentation|readme|release notes|\bhelp\b|yardımı|web ?site|manual|\bfaq|support center|samples for|tools for|application verifier|install additional|module docs|konsol rar|\(x86\)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly CompareInfo Tr = new CultureInfo("tr-TR").CompareInfo;
        static readonly StringComparer TrCmp = StringComparer.Create(new CultureInfo("tr-TR"), true);
        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static ImageSource placeholder;

        // ---------------------------------------------------------- kategoriler (ekrandaki sırayla)
        class Cat { public string tr, en; public Regex re; }
        static Regex K(string words) { return new Regex(@"(?<![\p{L}\d])(" + words + @")(?![\p{L}\d])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
        static readonly Cat[] Cats =
        {
            new Cat { tr = "İnternet ve iletişim", en = "Internet & chat", re = K(@"chrome|firefox|edge|opera( gx)?|brave|vivaldi|tor browser|gizli gezinti|private browsing|discord|whatsapp|telegram|signal|teams|zoom|skype|slack|outlook|mail|posta|thunderbird|anydesk|teamviewer|rustdesk|parsec|uzak masaüstü|remote desktop|uzak|remote|chatgpt|claude|copilot|gemini|perplexity|messenger|instagram|facebook|x|twitter") },
            new Cat { tr = "Ofis ve üretkenlik", en = "Productivity", re = K(@"word|excel|powerpoint|onenote|office|access|publisher|visio|project|not defteri|notepad|notlar|notes|pdf|acrobat|foxit|sumatrapdf|hesap makinesi|calculator|takvim|calendar|notion|obsidian|evernote|to do|yapılacaklar|sticky notes|yapışkan notlar|libreoffice|wps|saat|clock|alarm|haritalar|maps|kişiler|people|trello|todoist") },
            new Cat { tr = "Medya ve yaratıcılık", en = "Media & creativity", re = K(@"spotify|vlc|medya|media|film|video|movies|fotoğraflar|photos|kamera|camera|müzik|music|groove|paint|paint 3d|obs|obs studio|audacity|gimp|photoshop|lightroom|illustrator|premiere|after effects|davinci resolve|clipchamp|kdenlive|handbrake|potplayer|mpc-hc|itunes|apple music|netflix|prime video|disney\+|youtube|ses kaydedici|sound recorder|blender|figma|canva|krita|inkscape|affinity|capcut") },
            new Cat { tr = "Oyunlar", en = "Games", re = K(@"steam|epic games|epic games launcher|game|games|oyun|xbox|game bar|ea|ea app|origin|ubisoft connect|uplay|riot client|valorant|league of legends|battle\.net|gog galaxy|efootball|fifa|fc 2\d|simulator|minecraft|roblox|playnite|solitaire|rockstar games launcher|forza|counter-strike|fortnite|euro truck simulator 2") },
            new Cat { tr = "Geliştirme", en = "Developer tools", re = K(@"visual studio|vs code|code|studio|git|git bash|git cmd|git gui|github desktop|python|idle|node\.js|node|docker|docker desktop|terminal|powershell|komut istemi|command prompt|sql|database|android studio|unity|unity hub|jetbrains|intellij|pycharm|rider|webstorm|clion|postman|insomnia|wsl|ubuntu|debian|kali|notepad\+\+|sublime text|cursor|windsurf|blend|heidisql|dbeaver|putty|winscp|filezilla|xampp|java|jdk|cmake|mingw|msys2|anaconda|jupyter|rstudio|matlab|arduino|ollama|lm studio") },
            new Cat { tr = "Araçlar", en = "Utilities", re = K(@"amd|amd software|radeon|nvidia|intel|lenovo|dell|hp|asus|armoury crate|msi|logitech|logi|razer|corsair|driver|sürücü|7-zip|winrar|rar|everything|powertoys|ccleaner|cpu-z|gpu-z|hwinfo|hwmonitor|crystaldiskinfo|crystaldiskmark|rufus|ventoy|microsoft store|store|mağaza|dosya gezgini|file explorer|explorer|ekran alıntısı aracı|snipping tool|frost|ayarlar|settings|güvenlik|security|defender|backup|yedek|update|vpn|wireguard|openvpn|keepass|bitwarden|1password|pc asistan|guiformat|format|ekran|monitor|bluetooth|phone link|telefon bağlantısı|quick assist|hızlı yardım") },
            new Cat { tr = "Diğer", en = "Other", re = null },
            new Cat { tr = "Windows araçları", en = "Windows tools", re = null },
        };
        const int CatOther = 6, CatWindows = 7;

        static int Categorize(string name, string path, string target, bool tool)
        {
            if (tool) return CatWindows;
            string hay = name;
            for (int i = 0; i < Cats.Length; i++)
                if (Cats[i].re != null && Cats[i].re.IsMatch(hay)) return i;
            // ada bakarak bulunamazsa kurulum klasörüne bak (ör. "...\Steam\steamapps\..." → Oyunlar)
            string t = (target ?? "").ToLowerInvariant();
            if (t.Contains("\\steamapps\\") || t.Contains("\\epic games\\") || t.Contains("\\riot games\\") || t.Contains("\\ubisoft\\") || t.Contains("\\gog galaxy\\")) return 3;
            if (t.Contains("\\jetbrains\\") || t.Contains("\\microsoft visual studio\\") || t.Contains("\\git\\") || t.Contains("\\python") || t.Contains("\\nodejs\\")) return 4;
            return CatOther;
        }

        readonly DockWindow dock;
        IntPtr hwnd;
        List<LpApp> all = new List<LpApp>();
        DateTime loadedAt = DateTime.MinValue, openedAt = DateTime.MinValue;
        int loading, iconsLoading;
        bool iconsAgain, closing, dark, iconsDark;
        string iconsStyle;

        readonly Border frame;
        readonly Grid body;
        readonly ScaleTransform zoom;
        readonly TextBox search;
        readonly TextBlock searchHint, countText;
        readonly Border searchBox;
        readonly ScrollViewer scroll;
        readonly StackPanel list;
        Window shade;
        Brush fg, fg2, hoverBg, selBg, fieldBg, lineBr;

        // ekranda görünen hücreler (klavyeyle gezinme sırası) ve simge güncellemesi için resimler
        readonly List<KeyValuePair<Action<bool>, Border>> cells = new List<KeyValuePair<Action<bool>, Border>>();
        readonly Dictionary<LpApp, List<Image>> imgs = new Dictionary<LpApp, List<Image>>();
        int sel = -1;

        public IntPtr Handle { get { return hwnd; } }
        public List<LpApp> Apps { get { return all; } }

        static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        public LaunchpadWindow(DockWindow d)
        {
            dock = d;
            Title = "Frost Launchpad";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            Left = -20000; Top = -20000; Width = 900; Height = 700;

            body = new Grid { Margin = new Thickness(26, 22, 18, 0) };
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // üst satır: arama ve uygulama sayısı
            var headRow = new Grid { Margin = new Thickness(0, 0, 8, 10) };
            headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchBox = new Border { Height = 40, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1) };
            var sg = new Grid();
            sg.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 15, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Name = "glyph" });
            searchHint = new TextBlock { Text = L.T("Uygulama ara", "Search apps"), FontSize = 15, FontFamily = UiFont, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(42, 0, 0, 1), IsHitTestVisible = false };
            search = new TextBox
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 15, FontFamily = UiFont,
                VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(38, 0, 12, 0)
            };
            search.TextChanged += (s, e) => { searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Render(); };
            sg.Children.Add(searchHint); sg.Children.Add(search);
            searchBox.Child = sg;
            headRow.Children.Add(searchBox);
            countText = new TextBlock { FontSize = 12.5, FontFamily = UiFont, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 4, 0) };
            Grid.SetColumn(countText, 1);
            headRow.Children.Add(countText);
            body.Children.Add(headRow);

            list = new StackPanel { Margin = new Thickness(0, 0, 8, 22) };
            scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            Grid.SetRow(scroll, 1);
            body.Children.Add(scroll);

            footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), CornerRadius = new CornerRadius(0, 0, 17, 17), Padding = new Thickness(14, 9, 14, 9) };
            var outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.Children.Add(body);
            Grid.SetRow(footer, 1);
            outer.Children.Add(footer);
            frame = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Child = outer, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            zoom = new ScaleTransform(1, 1);
            frame.RenderTransform = zoom;
            var root = new Grid { Background = Brushes.Transparent, ClipToBounds = true };
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            root.Children.Add(frame);
            Content = root;

            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80);   // araç penceresi: Alt+Tab'da görünmez
                var src = HwndSource.FromHwnd(hwnd);
                MB.PrepareGlass(src, false);
                int round = 2; MB.DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            };
            PreviewKeyDown += OnKey;
            Deactivated += (s, e) => { if ((DateTime.Now - openedAt).TotalMilliseconds > 400) CloseLp(); };
            new WindowInteropHelper(this).EnsureHandle();
        }

        // arkadaki ekranı hafifçe karartan, tıklanınca kütüphaneyi kapatan katman
        Window Shade()
        {
            if (shade != null) return shade;
            shade = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0)),
                ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize, ShowActivated = false, Opacity = 0,
                Title = "Frost Launchpad Gölge", Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight
            };
            shade.SourceInitialized += (s, e) => { var h = new WindowInteropHelper(shade).Handle; N.SetWindowLong(h, -20, N.GetWindowLong(h, -20) | 0x80 | 0x08000000); };
            shade.MouseLeftButtonDown += (s, e) => CloseLp();
            shade.MouseRightButtonDown += (s, e) => CloseLp();
            return shade;
        }

        void Theme()
        {
            dark = dock.IsDark;
            fg = B(dark ? "#FFF5F5F7" : "#FF1D1D1F");
            fg2 = B(dark ? "#A6F5F5F7" : "#8C1D1D1F");
            hoverBg = B(dark ? "#1FFFFFFF" : "#12000000");
            selBg = B(Accent.Hex(dark, 0x55));
            fieldBg = B(dark ? "#1AFFFFFF" : "#0F000000");
            lineBr = B(dark ? "#26FFFFFF" : "#1F000000");
            frame.BorderBrush = B(dark ? "#33FFFFFF" : "#80FFFFFF");
            searchBox.Background = fieldBg; searchBox.BorderBrush = lineBr;
            search.Foreground = fg; search.CaretBrush = fg; search.SelectionBrush = B(Accent.Hex(dark));
            searchHint.Foreground = fg2; countText.Foreground = fg2;
            foreach (var t in ((Grid)searchBox.Child).Children.OfType<TextBlock>()) if (t.Name == "glyph") t.Foreground = fg;
            if (hwnd != IntPtr.Zero) MB.ApplyAcrylic(hwnd, dark, dark ? unchecked((int)0xC01E1E20) : unchecked((int)0xA0F4F4F6));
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
                List<LpApp> l = null;
                try { l = LoadApps(hidden); }
                catch (Exception ex) { DockWindow.Log("Uygulama listesi alınamadı: " + ex.Message); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (l != null) ApplyAppList(l);
                    loading = 0;
                }));
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        static List<LpApp> LoadApps(HashSet<string> hidden)
        {
            var l = new List<LpApp>();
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
                bool tool = IsWindowsTool(path, target);
                l.Add(new LpApp { name = name.Trim(), path = path, target = target, tool = tool, cat = Categorize(name.Trim(), path, target, tool) });
            }
            return l.OrderBy(a => a.name, TrCmp).ToList();
        }

        // Windows'un kendi araçları ayrı bir bölüme gider
        static bool IsWindowsTool(string path, string target)
        {
            if (!string.IsNullOrEmpty(target) && target.Length > 3 && target[1] == ':' && target.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith("Microsoft.Windows.", StringComparison.OrdinalIgnoreCase) && !path.Contains("!") && !path.Equals("Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith("MicrosoftWindows.Client.", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith("Microsoft.GetHelp_", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Microsoft.Getstarted_", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Microsoft.WindowsFeedbackHub_", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void ApplyAppList(List<LpApp> l)
        {
            var map = new Dictionary<string, LpApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in all) if (!map.ContainsKey(a.path)) map[a.path] = a;
            var merged = new List<LpApp>();
            foreach (var n in l)
            {
                LpApp o;
                if (map.TryGetValue(n.path, out o)) { o.name = n.name; o.target = n.target; o.tool = n.tool; o.cat = n.cat; merged.Add(o); }
                else merged.Add(n);
            }
            all = merged;
            loadedAt = DateTime.Now;
            if (IsVisible) Render();
            QueueIcons();
        }

        void QueueIcons()
        {
            if (Interlocked.Exchange(ref iconsLoading, 1) == 1) { iconsAgain = true; return; }
            iconsAgain = false;
            var order = all.Where(a => a.raw == null).ToList();
            if (order.Count == 0) { iconsLoading = 0; return; }
            var jobs = order.Select(a => new KeyValuePair<LpApp, string[]>(a, new[] { a.path, a.target })).ToList();
            var t = new Thread(() =>
            {
                foreach (var j in jobs)
                {
                    ImageSource ic = null;
                    try { ic = LoadIcon(j.Value[0], j.Value[1]); } catch { }
                    if (ic != null && ic.CanFreeze && !ic.IsFrozen) ic.Freeze();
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

        // Dock'taki simge biçimi; "orijinal" seçiliyse burada da kare zemin kullanılır (kütüphane tek tip görünsün)
        string Style { get { return dock.Config.dockIconStyle == "color" ? "color" : "uniform"; } }

        void SetIcon(LpApp a, ImageSource ic)
        {
            a.raw = ic ?? Placeholder();
            a.icon = ic != null ? IconStyle.Tile(ic, Style, dock.IsDark, "lp:" + a.path) : a.raw;
            List<Image> l;
            if (imgs.TryGetValue(a, out l)) foreach (var im in l) im.Source = a.icon;
        }

        // tema ya da simge biçimi değiştiyse simgeleri yeniden biçimle
        void Restyle()
        {
            if (iconsDark == dock.IsDark && iconsStyle == Style) return;
            iconsDark = dock.IsDark; iconsStyle = Style;
            foreach (var a in all) if (a.raw != null && a.raw != placeholder) a.icon = IconStyle.Tile(a.raw, Style, dock.IsDark, "lp:" + a.path);
        }

        static ImageSource Placeholder()
        {
            if (placeholder != null) return placeholder;
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(90, 128, 128, 128)), null, new RectangleGeometry(new Rect(8, 8, 84, 84), 19, 19)));
            var di = new DrawingImage(g); di.Freeze();
            return placeholder = di;
        }

        // ---------------------------------------------------------- aç / kapat
        public void Toggle() { if (IsVisible && !closing) CloseLp(); else Open(); }

        public void Open()
        {
            if ((DateTime.Now - loadedAt).TotalMinutes > 2) StartLoad();
            closing = false;
            Theme();
            Restyle();
            var ds = dock.DockScreen;
            double sw = ds.Width, sh = ds.Height;
            // Dock'a yapışık: Launchpad simgesinin üstünde, Dock'un hemen üzerinde açılır
            dock.SetLibraryOpen(true);
            double cx, dockTop;
            dock.LaunchpadAnchor(out cx, out dockTop);
            // genişlik hücre sayısına göre: kenarlarda yarım hücre boşluk kalmasın
            int cols = (int)Math.Max(5, Math.Min(10, Math.Floor((Math.Min(1200, sw * 0.8) - 26 - 26 - 18) / CellW)));
            Width = cols * CellW + 26 + 26 + 18;
            Height = Math.Max(360, Math.Min(760, dockTop - Gap - 44));
            Left = Math.Max(ds.Left + 12, Math.Min(ds.Right - Width - 12, cx - Width / 2));
            Top = dockTop - Gap - Height;
            anchorX = Math.Max(0.08, Math.Min(0.92, (cx - Left) / Width));
            full = new Rect(Left, Top, Width, Height);
            frame.Width = Width; frame.Height = Height;   // içerik tam boyda kalır, pencere büyürken ölçeklenir
            search.Text = "";
            BuildFooter();
            LoadRecentFiles();
            Render();
            scroll.ScrollToTop();

            var sh2 = Shade();
            sh2.Left = ds.Left; sh2.Top = ds.Top; sh2.Width = ds.Width; sh2.Height = ds.Height;   // karartma Dock'un ekranında
            sh2.Show();
            sh2.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, TimeSpan.FromMilliseconds(200)));

            openedAt = DateTime.Now;
            frame.Opacity = 0;
            Grow(0);
            Show();
            Grow(0);
            dock.BringToFront();   // Dock karartmanın üstünde, kütüphanenin dibinde kalsın
            Activate();
            if (hwnd != IntPtr.Zero) DockWindow.ForceForeground(hwnd);   // kısayolla açılınca da klavye odağı gelsin
            search.Focus(); Keyboard.Focus(search);
            Animate(true, null);
        }

        public void CloseLp()
        {
            if (closing || !IsVisible) return;
            closing = true;
            dock.SetLibraryOpen(false);
            Animate(false, () =>
            {
                if (!closing) return;
                Hide();
                closing = false;
                ClearCells();
            });
            if (shade != null)
            {
                var sf = new DoubleAnimation(0, TimeSpan.FromMilliseconds(170));
                sf.Completed += (s, e) => { if (!IsVisible || closing) shade.Hide(); };
                shade.BeginAnimation(OpacityProperty, sf);
            }
        }

        // ---------------------------------------------------------- Dock'tan yükselme
        // Pencerenin kendisi (buzlu cam zemini ve yuvarlak köşeleriyle) Dock'taki simgenin üstünden yukarı doğru
        // büyür; içerik tam boyda çizilip pencereye sığacak kadar ölçeklenir. Kapanırken aynı yere geri çekilir.
        const double Gap = 12;
        double anchorX = 0.5;
        Rect full;
        Stopwatch animClock; bool animOpen; Action animDone; bool animHooked;

        void Animate(bool open, Action done)
        {
            animOpen = open; animDone = done; animClock = Stopwatch.StartNew();
            if (!SystemParameters.ClientAreaAnimation) { Grow(open ? 1 : 0); Finish(); return; }
            if (!animHooked) { CompositionTarget.Rendering += AnimFrame; animHooked = true; }
        }

        void AnimFrame(object s, EventArgs e)
        {
            double ms = animOpen ? 260 : 170;
            double p = Math.Min(1, animClock.Elapsed.TotalMilliseconds / ms);
            // açılışta yumuşak yavaşlama, kapanışta hızlanarak çekilme
            double k = animOpen ? 1 - Math.Pow(1 - p, 3) : 1 - p * p;
            Grow(k);
            if (p >= 1) { CompositionTarget.Rendering -= AnimFrame; animHooked = false; Finish(); }
        }

        void Finish()
        {
            if (animOpen) Grow(1);
            var d = animDone; animDone = null;
            if (d != null) d();
        }

        // k: 0 = Dock'taki simgenin üstünde küçük, 1 = tam boy
        void Grow(double k)
        {
            if (full.Width <= 0) return;
            double sx = 0.3 + 0.7 * k, sy = 0.18 + 0.82 * k;
            frame.RenderTransformOrigin = new Point(0, 0);
            zoom.ScaleX = sx; zoom.ScaleY = sy;
            frame.Opacity = Math.Min(1, 0.15 + k * 1.5);
            double w = full.Width * sx, h = full.Height * sy;
            double x = full.Left + (full.Width - w) * anchorX, y = full.Bottom - h;
            if (hwnd == IntPtr.Zero) { Left = x; Top = y; Width = w; Height = h; return; }
            var src = PresentationSource.FromVisual(this);
            double dpi = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
            // SWP_NOZORDER | SWP_NOACTIVATE; WPF düzeni yeniden hesaplamasın diye içerik sabit boyda
            N.SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(x * dpi), (int)Math.Round(y * dpi), (int)Math.Round(w * dpi), (int)Math.Round(h * dpi), 0x0004 | 0x0010);
        }

        // ---------------------------------------------------------- içerik
        void ClearCells()
        {
            cells.Clear(); imgs.Clear(); sel = -1;
            list.Children.Clear();
        }

        List<string> Pinned { get { return dock.Config.launchpadPinned ?? (dock.Config.launchpadPinned = new List<string>()); } }
        bool IsPinned(LpApp a) { return Pinned.Any(p => string.Equals(p, a.path, StringComparison.OrdinalIgnoreCase)); }

        void Render()
        {
            ClearCells();
            string q = search.Text.Trim();
            int count = all.Count;
            countText.Text = count == 0 ? "" : L.T(count + " uygulama", count + " apps");
            if (all.Count == 0) { list.Children.Add(Note(L.T("Uygulamalar yükleniyor…", "Loading apps…"))); return; }
            if (q.Length > 0)
            {
                const CompareOptions co = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
                var hits = all.Where(a => Tr.IndexOf(a.name, q, co) >= 0)
                              .OrderBy(a => Tr.IsPrefix(a.name, q, co) ? 0 : 1).ThenBy(a => a.name, TrCmp).ToList();
                var fileHits = recentFiles.Where(f => Tr.IndexOf(f.name, q, co) >= 0).Take(ColsNow()).ToList();
                if (hits.Count == 0 && fileHits.Count == 0) { list.Children.Add(Note(L.T("Sonuç yok", "No results"))); return; }
                if (hits.Count > 0) Section(L.T("Sonuçlar", "Results"), hits);
                if (fileHits.Count > 0) FileSection(L.T("Son dosyalar", "Recent files"), fileHits);
                Select(0);
                return;
            }
            var byPath = all.GroupBy(a => a.path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            Func<IEnumerable<string>, List<LpApp>> resolve = ps => ps.Select(p => { LpApp a; return byPath.TryGetValue(p, out a) ? a : null; }).Where(a => a != null).ToList();
            var pinned = resolve(Pinned);
            if (pinned.Count > 0) Section(L.T("Sabitlenenler", "Pinned"), pinned);
            else list.Children.Add(Hint(L.T("Sık kullandığın uygulamaları sağ tıklayıp \"Sabitle\" ile en üste alabilirsin.", "Right-click an app and choose \"Pin\" to keep it at the top.")));
            var recent = resolve(dock.Config.launchpadRecent ?? new List<string>()).Where(a => !IsPinned(a)).Take(ColsNow()).ToList();
            if (recent.Count > 0) Section(L.T("Son açılanlar", "Recently opened"), recent);
            if (recentFiles.Count > 0) FileSection(L.T("Son dosyalar", "Recent files"), recentFiles.Take(ColsNow()).ToList());
            for (int c = 0; c < Cats.Length; c++)
            {
                var apps = all.Where(a => a.cat == c).ToList();
                if (apps.Count > 0) Section(L.T(Cats[c].tr, Cats[c].en), apps);
            }
        }

        int ColsNow() { double w = double.IsNaN(frame.Width) ? Width : frame.Width; return Math.Max(1, (int)Math.Floor((w - 26 - 18 - 8 - 1) / CellW)); }

        TextBlock Note(string text)
        {
            return new TextBlock { Text = text, Foreground = fg2, FontSize = 15, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 120, 0, 0) };
        }

        TextBlock Hint(string text)
        {
            return new TextBlock { Text = text, Foreground = fg2, FontSize = 12, FontFamily = UiFont, Margin = new Thickness(4, 4, 4, 2), TextWrapping = TextWrapping.Wrap };
        }

        void Head(string title, int count)
        {
            var head = new Grid { Margin = new Thickness(4, list.Children.Count == 0 ? 6 : 16, 4, 6) };
            head.Children.Add(new TextBlock { Text = title, Foreground = fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold, FontFamily = UiFont });
            head.Children.Add(new TextBlock { Text = count.ToString(), Foreground = fg2, FontSize = 12, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
            list.Children.Add(head);
        }

        void Section(string title, List<LpApp> apps)
        {
            Head(title, apps.Count);
            var wrap = new WrapPanel();
            foreach (var a in apps) wrap.Children.Add(Cell(a));
            list.Children.Add(wrap);
        }

        void FileSection(string title, List<RecentFile> files)
        {
            Head(title, files.Count);
            var wrap = new WrapPanel();
            foreach (var f in files)
            {
                var file = f;
                wrap.Children.Add(MakeCell(f.name, f.icon ?? Placeholder(), null, admin => OpenFile(file), () => FileMenu(file), f.path));
            }
            list.Children.Add(wrap);
        }

        Border Cell(LpApp a)
        {
            return MakeCell(a.name, a.icon ?? Placeholder(), a, admin => Launch(a, null, admin), () => AppMenu(a), a.name.Length > 14 ? a.name : null);
        }

        // Ortak hücre: simge, ad; tıklayınca open (Ctrl+Shift basılıysa yönetici olarak), sağ tıkta menü
        Border MakeCell(string name, ImageSource icon, LpApp app, Action<bool> open, Action menu, string tip)
        {
            var img = new Image { Width = IconPx, Height = IconPx, Source = icon };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (app != null) { List<Image> l; if (!imgs.TryGetValue(app, out l)) imgs[app] = l = new List<Image>(); l.Add(img); }
            var scale = new ScaleTransform(1, 1);
            img.RenderTransform = scale; img.RenderTransformOrigin = new Point(0.5, 0.5);
            var label = new TextBlock
            {
                Text = name, Foreground = fg, FontSize = 12, FontFamily = UiFont, TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = CellW - 16, Margin = new Thickness(0, 7, 0, 0)
            };
            var sp = new StackPanel();
            sp.Children.Add(img); sp.Children.Add(label);
            var b = new Border { Width = CellW - 4, Margin = new Thickness(2), Padding = new Thickness(6, 10, 6, 9), CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Child = sp, Tag = app, ToolTip = tip };
            ToolTipService.SetInitialShowDelay(b, 700);
            int idx = cells.Count;
            Action<bool> go = admin => { Pop(scale, 1.25); open(admin); };
            cells.Add(new KeyValuePair<Action<bool>, Border>(go, b));
            b.MouseEnter += (s, e) => { if (idx != sel) b.Background = hoverBg; Pop(scale, 1.06); };
            b.MouseLeave += (s, e) => { if (idx != sel) b.Background = Brushes.Transparent; Pop(scale, 1); img.Opacity = 1; };
            b.MouseLeftButtonDown += (s, e) => { img.Opacity = 0.65; e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { img.Opacity = 1; e.Handled = true; go(AdminKeys()); };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; menu(); };
            return b;
        }

        static void Pop(ScaleTransform t, double s)
        {
            var dur = TimeSpan.FromMilliseconds(120);
            t.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(s, dur));
            t.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(s, dur));
        }

        void Select(int i)
        {
            if (sel >= 0 && sel < cells.Count) cells[sel].Value.Background = Brushes.Transparent;
            sel = cells.Count == 0 ? -1 : Math.Max(0, Math.Min(cells.Count - 1, i));
            if (sel < 0) return;
            var b = cells[sel].Value;
            b.Background = selBg;
            b.BringIntoView();
        }

        // ---------------------------------------------------------- son dosyalar
        // Windows'un "Son kullanılanlar" klasöründeki kısayollardan, en yeniden geriye; yalnızca hâlâ var olan dosyalar
        public class RecentFile { public string name, path; public ImageSource icon; }
        List<RecentFile> recentFiles = new List<RecentFile>();
        int recentLoading;

        void LoadRecentFiles()
        {
            if (Interlocked.Exchange(ref recentLoading, 1) == 1) return;
            var t = new Thread(() =>
            {
                var l = new List<RecentFile>();
                try
                {
                    string dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
                    dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var f in new System.IO.DirectoryInfo(dir).GetFiles("*.lnk").OrderByDescending(x => x.LastWriteTimeUtc).Take(60))
                    {
                        string target = null;
                        try { target = sh.CreateShortcut(f.FullName).TargetPath; } catch { }
                        if (string.IsNullOrEmpty(target) || !System.IO.File.Exists(target) || !seen.Add(target)) continue;
                        ImageSource ic = null;
                        try { ic = Shell.Icon(target, false, 96); if (ic != null && ic.CanFreeze && !ic.IsFrozen) ic.Freeze(); } catch { }
                        l.Add(new RecentFile { name = System.IO.Path.GetFileName(target), path = target, icon = ic });
                        if (l.Count >= 12) break;
                    }
                }
                catch (Exception ex) { DockWindow.Log("Son dosyalar okunamadı: " + ex.Message); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    recentLoading = 0;
                    bool changed = l.Count != recentFiles.Count || l.Where((f, i) => f.path != recentFiles[i].path).Any();
                    recentFiles = l;
                    // açıkken ve kullanıcı henüz gezinmemişken listeyi tazele
                    if (changed && IsVisible && !closing && search.Text.Length == 0 && sel < 0 && scroll.VerticalOffset < 1) Render();
                }));
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        void OpenFile(RecentFile f)
        {
            try { Process.Start(new ProcessStartInfo(f.path) { UseShellExecute = true }); }
            catch (Exception ex) { DockWindow.Log("Dosya açılamadı: " + ex.Message); }
            CloseLp();
        }

        void FileMenu(RecentFile f)
        {
            var res = dock.MenuRes;
            var cm = new ContextMenu { Style = (Style)res["DockMenu"], Placement = PlacementMode.MousePoint, PlacementTarget = this };
            Action<string, Action> add = (text, act) => { var mi = new MenuItem { Header = text, Style = (Style)res["DockMenuItem"] }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            add(L.T("Aç", "Open"), () => OpenFile(f));
            add(L.T("Dosya Konumunu Göster"), () => { try { Process.Start("explorer.exe", "/select,\"" + f.path + "\""); } catch { } CloseLp(); });
            cm.IsOpen = true;
        }

        // ---------------------------------------------------------- alt çubuk: profil, hızlı klasörler, güç
        [System.Runtime.InteropServices.DllImport("secur32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool GetUserNameEx(int format, System.Text.StringBuilder name, ref int size);
        static string userName; static ImageSource userPic;

        static string UserName()
        {
            if (userName != null) return userName;
            try { var sb = new System.Text.StringBuilder(256); int n = 256; if (GetUserNameEx(3, sb, ref n) && sb.Length > 0) userName = sb.ToString(); } catch { }   // NameDisplay
            return userName ?? (userName = Environment.UserName);
        }

        static ImageSource UserPicture()
        {
            if (userPic != null) return userPic;
            try
            {
                string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + sid))
                {
                    string p = k == null ? null : (k.GetValue("Image192") ?? k.GetValue("Image96") ?? k.GetValue("Image448")) as string;
                    if (p != null && System.IO.File.Exists(p))
                    {
                        var bi = new System.Windows.Media.Imaging.BitmapImage();
                        bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.UriSource = new Uri(p); bi.DecodePixelWidth = 96; bi.EndInit(); bi.Freeze();
                        userPic = bi;
                    }
                }
            }
            catch { }
            return userPic;
        }

        Border footer;
        Grid powerRow;
        DispatcherTimer confirmTimer;

        void BuildFooter()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // profil kartı: hesap resmi ve ad; tıklayınca hesap ayarları
            var prof = new StackPanel { Orientation = Orientation.Horizontal };
            var pic = UserPicture();
            var avatar = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), ClipToBounds = true };
            if (pic != null) avatar.Background = new ImageBrush(pic) { Stretch = Stretch.UniformToFill };
            else
            {
                avatar.Background = B(Accent.Hex(dark));
                avatar.Child = new TextBlock { Text = UserName().Substring(0, 1).ToUpper(CultureInfo.CurrentCulture), Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            prof.Children.Add(avatar);
            var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
            who.Children.Add(new TextBlock { Text = UserName(), Foreground = fg, FontSize = 13, FontWeight = FontWeights.SemiBold, FontFamily = UiFont });
            who.Children.Add(new TextBlock { Text = Environment.MachineName, Foreground = fg2, FontSize = 11, FontFamily = UiFont });
            prof.Children.Add(who);
            var profBtn = Btn(prof, L.T("Hesap ayarları", "Account settings"), () => Run("ms-settings:yourinfo"));
            profBtn.Padding = new Thickness(6, 5, 10, 5);
            g.Children.Add(profBtn);

            // hızlı erişim: klasörler ve sık kullanılan sistem araçları
            var quick = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            Action<string, string, string, string> q = (glyph, tr, en, target) => quick.Children.Add(IconBtn(glyph, L.T(tr, en), () => Run(target)));
            q("\uE8A5", "Belgeler", "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            q("\uE896", "İndirilenler", "Downloads", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            q("\uEB9F", "Resimler", "Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            q("\uE7F4", "Bu bilgisayar", "This PC", "shell:MyComputerFolder");
            quick.Children.Add(new Border { Width = 1, Height = 20, Background = lineBr, Margin = new Thickness(8, 0, 8, 0) });
            q("\uE713", "Ayarlar", "Settings", "ms-settings:");
            q("\uE9D9", "Görev Yöneticisi", "Task Manager", "taskmgr.exe");
            quick.Children.Add(IconBtn("\uE90F", L.T("Frost ayarları", "Frost settings"), () => { CloseLp(); dock.OpenSettings(); }));
            Grid.SetColumn(quick, 1);
            g.Children.Add(quick);

            // güç: kilitle ve uyku hemen; oturumu kapat, yeniden başlat, kapat önce aynı yerde onay ister
            powerRow = new Grid();
            ShowPowerButtons();
            Grid.SetColumn(powerRow, 2);
            g.Children.Add(powerRow);

            footer.Child = g;
            footer.Background = B(dark ? "#14FFFFFF" : "#0A000000");
            footer.BorderBrush = lineBr;
        }

        void ShowPowerButtons()
        {
            if (confirmTimer != null) confirmTimer.Stop();
            powerRow.Children.Clear();
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(IconBtn("\uE72E", L.T("Kilitle", "Lock"), () => { CloseLp(); MB.LockWorkStation(); }));
            p.Children.Add(IconBtn("\uE708", L.T("Uyku", "Sleep"), () => { CloseLp(); MB.SetSuspendState(false, false, false); }));
            p.Children.Add(IconBtn("\uF3B1", L.T("Oturumu kapat", "Sign out"), () => AskPower(L.T("Oturum kapatılsın mı?", "Sign out?"), L.T("Oturumu kapat", "Sign out"), "/l")));
            p.Children.Add(IconBtn("\uE777", L.T("Yeniden başlat", "Restart"), () => AskPower(L.T("Yeniden başlatılsın mı?", "Restart now?"), L.T("Yeniden başlat", "Restart"), "/r /t 0")));
            p.Children.Add(IconBtn("\uE7E8", L.T("Kapat", "Shut down"), () => AskPower(L.T("Bilgisayar kapatılsın mı?", "Shut down now?"), L.T("Kapat", "Shut down"), "/s /hybrid /t 0")));
            powerRow.Children.Add(p);
        }

        // Onay, düğmelerin yerinde: soru + Vazgeç + eylem; 6 saniye içinde seçilmezse düğmeler geri gelir
        void AskPower(string question, string ok, string args)
        {
            powerRow.Children.Clear();
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(new TextBlock { Text = question, Foreground = fg, FontSize = 13, FontFamily = UiFont, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            p.Children.Add(TextBtn(L.T("Vazgeç", "Cancel"), false, ShowPowerButtons));
            p.Children.Add(TextBtn(ok, true, () =>
            {
                CloseLp();
                try { Process.Start(new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false }); }
                catch (Exception ex) { DockWindow.Log("Güç komutu çalışmadı: " + ex.Message); }
            }));
            powerRow.Children.Add(p);
            if (confirmTimer == null) { confirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) }; confirmTimer.Tick += (s, e) => ShowPowerButtons(); }
            confirmTimer.Stop(); confirmTimer.Start();
        }

        Border Btn(UIElement child, string tip, Action click)
        {
            var b = new Border { Child = child, CornerRadius = new CornerRadius(9), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(1, 0, 1, 0) };
            ToolTipService.SetInitialShowDelay(b, 350);
            b.MouseEnter += (s, e) => b.Background = hoverBg;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return b;
        }

        Border IconBtn(string glyph, string tip, Action click)
        {
            return Btn(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 16, Foreground = fg, VerticalAlignment = VerticalAlignment.Center }, tip, click);
        }

        Border TextBtn(string text, bool primary, Action click)
        {
            var b = Btn(new TextBlock { Text = text, FontSize = 12.5, FontFamily = UiFont, Foreground = primary ? Brushes.White : fg, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal }, null, click);
            b.Padding = new Thickness(12, 6, 12, 6); b.Margin = new Thickness(4, 0, 0, 0);
            if (primary)
            {
                var bg = B("#FFD7383B");
                b.Background = bg;
                b.MouseEnter += (s, e) => b.Background = B("#FFE5484B");
                b.MouseLeave += (s, e) => b.Background = bg;
            }
            else b.Background = fieldBg;
            if (!primary) b.MouseLeave += (s, e) => b.Background = fieldBg;
            return b;
        }

        void Run(string target)
        {
            CloseLp();
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { DockWindow.Log("Açılamadı (" + target + "): " + ex.Message); }
        }

        // ---------------------------------------------------------- giriş
        void OnKey(object sender, KeyEventArgs e)
        {
            int cols = ColsNow();
            switch (e.Key)
            {
                case Key.Escape:
                    if (search.Text.Length > 0) search.Text = ""; else CloseLp();
                    e.Handled = true; break;
                case Key.Enter:
                    if (cells.Count > 0) cells[sel >= 0 ? sel : 0].Key(AdminKeys());
                    e.Handled = true; break;
                case Key.Right: if (sel >= 0 || search.Text.Length == 0) { Select(sel + 1); e.Handled = true; } break;
                case Key.Left: if (sel >= 0) { Select(sel - 1); e.Handled = true; } break;
                case Key.Down: Select(sel < 0 ? 0 : sel + cols); e.Handled = true; break;
                case Key.Up: if (sel >= 0) Select(sel - cols); e.Handled = true; break;
            }
        }

        // Başlat menüsündeki gibi: Ctrl+Shift ile tıklamak ya da Enter yönetici olarak açar
        static bool AdminKeys() { return (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift); }

        static string RealFile(LpApp a)
        {
            string r = a.target ?? (a.path.Contains("\\") ? Shell.ResolveKnownFolder(a.path) : null);
            return (r != null && r.Length > 2 && r[1] == ':' && System.IO.File.Exists(r)) ? r : null;
        }

        public static void StartApp(LpApp a) { StartApp(a, false); }

        // Yönetici olarak çalıştırılabilir mi: gerçek bir .exe dosyası ya da Windows Terminal
        public static bool CanElevate(LpApp a)
        {
            if (a == null || a.isFolder) return false;
            string real = RealFile(a);
            if (real != null && real.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return true;
            return a.path.StartsWith("Microsoft.WindowsTerminal", StringComparison.OrdinalIgnoreCase);
        }

        static string FindShortcut(string name)
        {
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), Environment.GetFolderPath(Environment.SpecialFolder.StartMenu) })
            {
                try
                {
                    foreach (var f in System.IO.Directory.EnumerateFiles(System.IO.Path.Combine(root, "Programs"), "*.lnk", System.IO.SearchOption.AllDirectories))
                        if (string.Equals(System.IO.Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase)) return f;
                }
                catch { }
            }
            return null;
        }

        public static void StartApp(LpApp a, bool admin)
        {
            try
            {
                string real = RealFile(a);
                if (admin && CanElevate(a))
                {
                    // Windows'un yönetici onayı (UAC) penceresi çıkar; iptal edilirse sessizce vazgeçilir
                    // Başlat menüsü kısayolu varsa onu aç: kısayoldaki argümanlar ve çalışma klasörü korunur
                    string lnk = FindShortcut(a.name);
                    var psi = lnk != null ? new ProcessStartInfo(lnk)
                        : real != null && real.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                        ? new ProcessStartInfo(real) { WorkingDirectory = System.IO.Path.GetDirectoryName(real) }
                        : new ProcessStartInfo("shell:AppsFolder\\" + a.path);
                    psi.UseShellExecute = true; psi.Verb = "runas";
                    try { Process.Start(psi); }
                    catch (System.ComponentModel.Win32Exception wx) { if (wx.NativeErrorCode != 1223) throw; }   // 1223: kullanıcı iptal etti
                    return;
                }
                if (a.path.Contains("://")) Process.Start(new ProcessStartInfo(a.path) { UseShellExecute = true });
                else if (real != null && !a.path.StartsWith("Microsoft.AutoGenerated.", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(real) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(real) });
                else Process.Start("explorer.exe", "shell:AppsFolder\\" + a.path);
            }
            catch (Exception ex) { DockWindow.Log("Launchpad başlatamadı (" + a.name + "): " + ex.Message); }
        }

        void Launch(LpApp a, ScaleTransform scale) { Launch(a, scale, false); }

        void Launch(LpApp a, ScaleTransform scale, bool admin)
        {
            StartApp(a, admin);
            var r = dock.Config.launchpadRecent ?? (dock.Config.launchpadRecent = new List<string>());
            r.RemoveAll(p => string.Equals(p, a.path, StringComparison.OrdinalIgnoreCase));
            r.Insert(0, a.path);
            if (r.Count > 20) r.RemoveRange(20, r.Count - 20);
            dock.SaveSettings();
            if (scale != null) Pop(scale, 1.25);
            CloseLp();
        }

        void HideApp(LpApp a)
        {
            dock.Config.launchpadHidden.Add(a.path);
            dock.Config.launchpadRecent.RemoveAll(p => string.Equals(p, a.path, StringComparison.OrdinalIgnoreCase));
            dock.SaveSettings();
            all.Remove(a);
            Render();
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
            add(L.T("Aç"), () => Launch(a, null));
            if (CanElevate(a)) add(L.T("Yönetici olarak çalıştır", "Run as administrator"), () => Launch(a, null, true));
            if (IsPinned(a)) add(L.T("Sabitlemeyi kaldır", "Unpin"), () => { Pinned.RemoveAll(p => string.Equals(p, a.path, StringComparison.OrdinalIgnoreCase)); dock.SaveSettings(); Render(); });
            else add(L.T("Sabitle", "Pin"), () => { Pinned.Add(a.path); dock.SaveSettings(); Render(); });
            add(L.T("Dock'a Ekle"), () => dock.PinApp(a.name, a.path));
            string real = RealFile(a);
            if (real != null) add(L.T("Dosya Konumunu Göster"), () =>
            {
                try { Process.Start("explorer.exe", "/select,\"" + real + "\""); } catch { }
            });
            if (dock.Config.launchpadRecent.Any(p => string.Equals(p, a.path, StringComparison.OrdinalIgnoreCase)))
                add(L.T("Son açılanlardan kaldır", "Remove from Recently opened"), () =>
                {
                    dock.Config.launchpadRecent.RemoveAll(p => string.Equals(p, a.path, StringComparison.OrdinalIgnoreCase));
                    dock.SaveSettings(); Render();
                });
            cm.Items.Add(new Separator { Style = (Style)res["DockSep"] });
            add(L.T("Launchpad'den Gizle"), () => HideApp(a));
            cm.IsOpen = true;
        }
    }
}

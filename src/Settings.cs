// Frost Ayarları: macOS Sistem Ayarları tarzında, kenar çubuklu ve anında uygulanan ayarlar penceresi
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Frost
{
    public class SettingsWindow : Window
    {
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        readonly DockWindow dock;
        IntPtr hwnd;
        bool dark;
        Brush fg, fg2, sideSel, sideHover, groupBg, groupBorder, sepBrush, accent, offBrush, segBg, segSel, contentBg, btnBg, btnHover;
        StackPanel sideList, content;
        TextBlock pageTitle;
        ScrollViewer scroll;
        string page = "dock";
        readonly DispatcherTimer debounce;
        Action pending;

        static readonly string[][] Pages =
        {
            new[] { "dock", "Dock", "", "#FF0A84FF" },
            new[] { "menubar", L.T("Menü Çubuğu"), "", "#FF8E8E93" },
            new[] { "launchpad", "Launchpad", "", "#FFFF9F0A" },
            new[] { "windows", L.T("Pencereler"), "", "#FF30D158" },
            new[] { "tools", L.T("Araçlar", "Tools"), "\uE90F", "#FFFF375F" },
            new[] { "appearance", L.T("Görünüm"), "", "#FFBF5AF2" },
            new[] { "general", L.T("Genel"), "", "#FF636366" },
        };

        DockConfig Cfg { get { return dock.Config; } }

        public SettingsWindow(DockWindow d)
        {
            dock = d;
            Title = L.T("Frost Ayarları");
            Width = 900; Height = 640; MinWidth = 760; MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResize;
            Background = Brushes.Transparent;
            // Standart pencere çerçevesi korunur (Windows 11 yuvarlak köşe + gölge), içerik her yere çizilir
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(6),
                UseAeroCaptionButtons = false, CornerRadius = new CornerRadius(0)
            });
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                var src = HwndSource.FromHwnd(hwnd);
                if (src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                ApplyBackdrop();
            };
            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            debounce.Tick += (s, e) => { debounce.Stop(); var p = pending; pending = null; if (p != null) p(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Build();
        }

        public void GoTo(string k) { ShowPage(k); }

        void Later(Action a) { pending = a; debounce.Stop(); debounce.Start(); }

        static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        void ApplyBackdrop()
        {
            if (hwnd == IntPtr.Zero) return;
            int dm = dark ? 1 : 0;
            MB.DwmSetWindowAttribute(hwnd, 20, ref dm, 4);    // koyu başlık/çerçeve
            int backdrop = 2;                                 // DWMSBT_MAINWINDOW: Mica (duvar kâğıdı tonlu buzlu zemin)
            MB.DwmSetWindowAttribute(hwnd, 38, ref backdrop, 4);
            int round = 2;
            MB.DwmSetWindowAttribute(hwnd, 33, ref round, 4);
        }

        // ---------------------------------------------------------- iskelet
        void Build()
        {
            dark = dock.IsDark;
            fg = B(dark ? "#FFF2F2F7" : "#FF1D1D1F");
            fg2 = B(dark ? "#FF98989F" : "#FF6E6E73");
            sideSel = B(dark ? "#33FFFFFF" : "#1F000000");
            sideHover = B(dark ? "#14FFFFFF" : "#0D000000");
            contentBg = B(dark ? "#FF1C1C1E" : "#FFF5F5F7");   // tam opak: Windows'un soluk başlık düğmeleri içerikten görünmesin
            groupBg = B(dark ? "#FF2C2C2E" : "#FFFFFFFF");
            groupBorder = B(dark ? "#1FFFFFFF" : "#14000000");
            sepBrush = B(dark ? "#1FFFFFFF" : "#14000000");
            accent = B(Accent.Hex(dark));
            offBrush = B(dark ? "#FF48484A" : "#FFE5E5EA");
            segBg = B(dark ? "#FF3A3A3C" : "#FFE8E8ED");
            segSel = B(dark ? "#FF636366" : "#FFFFFFFF");
            btnBg = B(dark ? "#FF3A3A3C" : "#FFFFFFFF");
            btnHover = B(dark ? "#FF48484A" : "#FFF2F2F7");

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // kenar çubuğu (Mica zemin görünür)
            var side = new Grid { Background = Brushes.Transparent };
            side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            side.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed && FindPage(e.OriginalSource as DependencyObject) == null) { try { DragMove(); } catch { } } };
            side.Children.Add(TrafficLights());
            sideList = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
            Grid.SetRow(sideList, 1);
            side.Children.Add(sideList);
            root.Children.Add(side);

            // içerik
            var right = new Border { Background = contentBg };
            Grid.SetColumn(right, 1);
            var rg = new Grid();
            rg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
            rg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var header = new Border { Background = Brushes.Transparent };
            header.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } } };
            pageTitle = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30, 8, 0, 0) };
            header.Child = pageTitle;
            rg.Children.Add(header);
            content = new StackPanel { Margin = new Thickness(30, 6, 30, 30), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
            scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            scroll.Resources.Add(typeof(ScrollBar), ThinScrollBar(dark ? "#FF8E8E93" : "#FF9A9AA0"));
            Grid.SetRow(scroll, 1);
            rg.Children.Add(scroll);
            right.Child = rg;
            root.Children.Add(right);

            Content = root;
            ApplyBackdrop();
            ShowPage(page);
        }

        StackPanel lights;

        // Test: kapatma düğmesine uygulama içinden basılıp bırakılır (gerçek fare kullanılmaz)
        public void TestCloseClick()
        {
            var dot = (Border)lights.Children[0];
            dot.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
            dot.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
        }

        FrameworkElement TrafficLights()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 20, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            lights = sp;
            string[] cols = { "#FFFF5F57", "#FFFEBC2E", "#FF28C840" };
            string[] glyphs = { "", "", "" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var dot = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(6.5), Background = B(cols[i]), Margin = new Thickness(0, 0, 8, 0), BorderBrush = B("#26000000"), BorderThickness = new Thickness(0.5) };
                var g = new TextBlock { Text = glyphs[i], FontFamily = IconFont, FontSize = 7, Foreground = B("#99000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden };
                dot.Child = g;
                sp.Children.Add(dot);
                dot.Cursor = Cursors.Hand;
                // basış kenar çubuğuna ulaşırsa pencere sürüklenmeye başlar ve bırakma düğmeye hiç gelmez
                dot.MouseLeftButtonDown += (s, e) => e.Handled = true;
                dot.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    if (idx == 0) Close();
                    else if (idx == 1) WindowState = WindowState.Minimized;
                    else WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                };
            }
            sp.MouseEnter += (s, e) => { foreach (Border b in sp.Children) b.Child.Visibility = Visibility.Visible; };
            sp.MouseLeave += (s, e) => { foreach (Border b in sp.Children) b.Child.Visibility = Visibility.Hidden; };
            return sp;
        }

        string FindPage(DependencyObject d)
        {
            while (d != null)
            {
                var fe = d as FrameworkElement;
                if (fe != null && fe.Tag is string && ((string)fe.Tag).StartsWith("page:")) return (string)fe.Tag;
                d = (d is Visual) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        void ShowPage(string key)
        {
            page = key;
            sideList.Children.Clear();
            foreach (var p in Pages)
            {
                string k = p[0];
                var icon = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Background = B(p[3]), Margin = new Thickness(0, 0, 10, 0),
                    Child = new TextBlock { Text = p[2], FontFamily = IconFont, FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(icon);
                row.Children.Add(new TextBlock { Text = p[1], FontSize = 13.5, FontFamily = UiFont, Foreground = fg, VerticalAlignment = VerticalAlignment.Center });
                bool selected = k == key;
                var item = new Border { Child = row, Padding = new Thickness(8, 6, 8, 6), CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 1, 0, 1), Tag = "page:" + k, Background = selected ? sideSel : Brushes.Transparent };
                if (!selected)
                {
                    item.MouseEnter += (s, e) => item.Background = sideHover;
                    item.MouseLeave += (s, e) => item.Background = Brushes.Transparent;
                }
                item.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (k != page) ShowPage(k); };
                sideList.Children.Add(item);
            }
            content.Children.Clear();
            switch (key)
            {
                case "dock": pageTitle.Text = "Dock"; DockPage(); break;
                case "menubar": pageTitle.Text = L.T("Menü Çubuğu"); MenuBarPage(); break;
                case "launchpad": pageTitle.Text = "Launchpad"; LaunchpadPage(); break;
                case "appearance": pageTitle.Text = L.T("Görünüm"); AppearancePage(); break;
                case "windows": pageTitle.Text = L.T("Pencereler"); WindowsPage(); break;
                case "tools": pageTitle.Text = L.T("Araçlar", "Tools"); ToolsPage(); break;
                default: pageTitle.Text = L.T("Genel"); GeneralPage(); break;
            }
            scroll.ScrollToTop();
            // sayfa geçişi: içerik hafifçe aşağıdan süzülerek belirir
            var tt = new TranslateTransform(0, 8);
            content.RenderTransform = tt;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            content.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        }

        // macOS tarzı ince, yuvarlak, üzerine gelince kalınlaşan kaydırma çubuğu
        static Style ThinScrollBar(string thumb)
        {
            const string x = @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
 <Setter Property='Width' Value='12'/>
 <Setter Property='MinWidth' Value='12'/>
 <Setter Property='Template'><Setter.Value>
  <ControlTemplate TargetType='ScrollBar'>
   <Grid Background='Transparent' Width='12'>
    <Track x:Name='PART_Track' IsDirectionReversed='True'>
     <Track.Thumb>
      <Thumb>
       <Thumb.Template>
        <ControlTemplate TargetType='Thumb'>
         <Border x:Name='t' CornerRadius='3' Width='6' Background='{THUMB}' Opacity='0.55' HorizontalAlignment='Center' Margin='0,2'/>
         <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Opacity' Value='0.9'/><Setter TargetName='t' Property='Width' Value='8'/><Setter TargetName='t' Property='CornerRadius' Value='4'/></Trigger>
          <Trigger Property='IsDragging' Value='True'><Setter TargetName='t' Property='Opacity' Value='1'/><Setter TargetName='t' Property='Width' Value='8'/></Trigger>
         </ControlTemplate.Triggers>
        </ControlTemplate>
       </Thumb.Template>
      </Thumb>
     </Track.Thumb>
    </Track>
   </Grid>
  </ControlTemplate>
 </Setter.Value></Setter>
</Style>";
            return (Style)XamlReader.Parse(x.Replace("{THUMB}", thumb));
        }

        // ---------------------------------------------------------- sayfalar
        void DockPage()
        {
            Section(L.T("Boyut"));
            Group(
                SliderRow(L.T("Simge boyutu"), L.T("Dock'un üst kenarını sürükleyerek de değişir", "Also changes by dragging the Dock's top edge"), 32, 80, Cfg.iconSize, v => Later(() => dock.SetIconSizes((int)v, Math.Max((int)v, Cfg.magnifiedSize)))),
                SliderRow(L.T("Simge aralığı", "Icon spacing"), L.T("Dock'un sağ ya da sol kenarını sürükleyerek de değişir", "Also changes by dragging the Dock's left or right edge"), 2, 40, Math.Max(2, Cfg.iconGap), v => Later(() => dock.SetIconGap((int)v))),
                Row(L.T("Konum", "Position"), L.T("Dock'un solundaki noktalı tutamaçtan tutup alt kenar boyunca sola ya da sağa sürükle. Tutamaca çift tıklayınca ortaya döner.", "Drag the dotted handle on the Dock's left along the bottom edge. Double-click the handle to center it again."),
                    Button(L.T("Ortala", "Center"), () => dock.SetDockOffset(0))),
                Row(L.T("Büyütme"), L.T("Fare üzerine gelince simgeler büyür"), Switch(Cfg.magnification, on => { Cfg.magnification = on; dock.SaveSettings(); })),
                SliderRow(L.T("Büyütme boyutu"), null, 40, 160, Cfg.magnifiedSize, v => Later(() => dock.SetIconSizes(Cfg.iconSize, Math.Max(Cfg.iconSize, (int)v)))));
            Section(L.T("Davranış"));
            Group(
                Row(L.T("Otomatik gizle"), null, Segmented(new[] { L.T("Pencere değince"), L.T("Her zaman"), L.T("Sadece tam ekranda") }, new[] { "smart", "always", "never" }, Cfg.autoHide, k => dock.SetAutoHide(k))),
                Row(L.T("Stil", "Style"), L.T("Alta yapışık: ekranın alt kenarına boşluksuz oturur, alt köşeleri düzdür. Yüzen: alt kenardan biraz yukarıda, dört köşesi yuvarlak.", "Attached: sits flush on the bottom edge with square bottom corners. Floating: a little above the edge, all corners rounded."),
                    Segmented(new[] { L.T("Alta yapışık", "Attached"), L.T("Yüzen", "Floating") }, new[] { "attached", "floating" }, Cfg.dockStyle ?? "attached", k => dock.SetDockStyle(k))),
                Row(L.T("Fareyi izleyen Dock", "Dock follows the pointer"), L.T("Birden fazla ekran bağlıyken fareyi bir ekranın alt kenarına götürüp kısa süre beklet: Dock o ekrana geçer. Kapalıyken Dock ana ekranda kalır.", "With more than one display, rest the pointer on a display's bottom edge for a moment and the Dock moves there. When off, the Dock stays on the main display."),
                    Switch(Cfg.dockFollowsPointer, on => dock.SetDockFollowsPointer(on))),
                Row(L.T("Pencereler Dock'un altına girmesin"), L.T("Büyütülmüş pencereler Dock'un üstünde durur"), Switch(Cfg.reserveSpace, on => dock.SetReserveSpace(on))),
                Row(L.T("Windows görev çubuğunu gizle"), L.T("Gizliyken sistem tepsisine menü çubuğundaki ••• ile ulaşılır"), Switch(Cfg.hideTaskbar, on => dock.SetHideTaskbar(on))));
            Section(L.T("Sağ köşe", "Right corner"));
            Group(
                Row(L.T("Ayraçlar tutamak gibi", "Dividers work as a handle"), L.T("Dock'taki dikey çizgilere sağ tıklayınca Dock ayarları açılır, yukarı-aşağı sürükleyince simgeler büyüyüp küçülür. Boş yer aramana gerek kalmaz.", "Right-click a vertical divider in the Dock for Dock settings, or drag it up and down to resize the icons. No need to hunt for empty space."), new Border()),
                Row(L.T("İndirilenler yığını", "Downloads stack"), L.T("Çöp kutusunun yanında; simgesi en yeni üç dosyadan oluşan bir destedir. Tıklayınca dosyalar ızgarada açılır.", "Next to the Trash; its icon is a pile of the three newest files. Click to open them in a grid."),
                    Switch(Cfg.dockDownloads, on => dock.SetDockDownloads(on))),
                Row(L.T("Küçültülen pencereler sağ köşede", "Minimized windows in the right corner"), L.T("Küçültülen her pencere çöpün yanında, uygulama simgeli küçük bir resim olarak durur; tıklayınca açılır. Kapalıyken pencere uygulamanın simgesine iner.", "Each minimized window waits next to the Trash as a small picture with its app icon; click to open it. When off, windows go into their app icon."),
                    Switch(Cfg.minimizeToCorner, on => dock.SetMinimizeToCorner(on))));
            Section(L.T("Görünüm"));
            Group(
                Row(L.T("Uygulama adlarını göster"), L.T("Simgenin üzerine gelince adı görünür"), Switch(Cfg.showLabels, on => { Cfg.showLabels = on; dock.SaveSettings(); })),
                Row(L.T("Pencere önizlemeleri"), L.T("Açık uygulamanın simgesinde bekleyince pencereleri gösterir"), Switch(Cfg.previews, on => { Cfg.previews = on; dock.SaveSettings(); })),
                Row(L.T("Buzlu cam zemin"), L.T("Dock'un arkası bulanık görünür"), Switch(Cfg.glass, on => dock.SetGlass(on))),
                Row(L.T("Klasörleri yığın olarak aç", "Open folders as stacks"), L.T("Dock'taki klasöre tıklayınca en yeni öğeleri bir ızgarada gösterir. Klasör eklemek için Dock'a sürükleyip bırak.", "Clicking a folder in the Dock shows its newest items in a grid. To add a folder, drag it onto the Dock."),
                    Switch(Cfg.dockFolderStack, on => { Cfg.dockFolderStack = on; dock.SaveSettings(); })),
                Row(L.T("Simge görünümü", "Icon look"), L.T("Kare zemin: her simge aynı yuvarlak kare zemine oturur, Dock tek elden çıkmış gibi görünür. Renkli zemin: zemin simgenin rengini alır.", "Tile: every icon sits on the same rounded square, so the Dock looks consistent. Colored: the tile takes the icon's color."),
                    Segmented(new[] { L.T("Orijinal", "Original"), L.T("Kare zemin", "Tile"), L.T("Renkli zemin", "Colored") }, new[] { "original", "uniform", "color" }, Cfg.dockIconStyle ?? "original", k => dock.SetIconStyle(k))),
                Row(L.T("Canlı simgeler", "Live icons"), L.T("Okunmamış bildirim rozetleri (ör. WhatsApp), tarayıcıda süren indirmeler için çubuk ve takvim simgesinde bugünün tarihi. Rozetler Windows'un bildirim kaydından bu bilgisayarda okunur.", "Unread notification badges (e.g. WhatsApp), a bar for downloads in progress and today's date on the calendar icon. Badges are read from Windows' notification store on this computer."),
                    Switch(Cfg.dockBadges, on => { Cfg.dockBadges = on; dock.SaveSettings(); })));
        }

        void MenuBarPage()
        {
            Section(L.T("Menü çubuğu"));
            Group(
                Row(L.T("Menü çubuğunu göster"), null, Switch(Cfg.menuBar, on => dock.SetMenuBar(on))),
                Row(L.T("Stil", "Style"), L.T("Ada: ekranın ortasında, üstten biraz aşağıda duran siyah hap. Tam çubuk: ekranın üst kenarı boyunca uzanır.", "Island: a black pill floating at the top center. Full bar: spans the whole top edge."),
                    Segmented(new[] { L.T("Ada", "Island"), L.T("Tam çubuk", "Full bar") }, new[] { "island", "bar" }, Cfg.menuBarStyle ?? "island", k => dock.SetMenuBarStyle(k))),
                Row(L.T("Otomatik gizle"), L.T("Fare ekranın üst kenarına gelince görünür"), Switch(Cfg.menuBarAutoHide, on => dock.SetMenuBarAutoHide(on))),
                Row(L.T("Tüm ekranlarda göster", "Show on all displays"), L.T("Birden fazla ekran bağlıyken her ekranın üstünde bir menü çubuğu olur; sistem tepsisi ana ekrandakinde durur.", "With more than one display, each display gets its own menu bar; the system tray stays on the main display's bar."),
                    Switch(Cfg.menuBarAllScreens, on => dock.SetMenuBarAllScreens(on))));
            Section(L.T("Saat ve durum"));
            Group(
                Row(L.T("Saate tıklayınca takvim", "Calendar when clicking the clock"), L.T("Ay görünümü, hafta numaraları, resmi tatiller ve bayramlar. Kapalıyken Windows bildirim merkezi açılır.", "Month view, week numbers and public holidays. When off, the Windows notification center opens."),
                    Switch(Cfg.calendarPanel, on => { Cfg.calendarPanel = on; dock.SaveSettings(); })),
                Row(L.T("Saatte saniyeleri göster"), null, Switch(Cfg.clockSeconds, on => { Cfg.clockSeconds = on; dock.SaveSettings(); })),
                Row(L.T("Pil yüzdesini göster"), L.T("Pili olan bilgisayarlarda"), Switch(Cfg.batteryPercent, on => { Cfg.batteryPercent = on; dock.SaveSettings(); })),
                Row(L.T("Menü çubuğunda sistem tepsisi", "System tray in the menu bar"), L.T("Arka planda çalışan uygulamalar (Steam, Discord, OneDrive…) menü çubuğundaki düğmeden açılan bir panelde listelenir: tıklayınca açılır, sağ tıklayınca uygulamanın kendi menüsü çıkar. Kapalıyken düğme Windows görev çubuğunu gösterir.", "Apps running in the background (Steam, Discord, OneDrive…) are listed in a panel from the menu bar button: click to open, right-click for the app's own menu. When off, the button shows the Windows taskbar."),
                    Switch(Cfg.menuTray, on => dock.SetMenuTray(on))),
                Row(L.T("Sıradaki takvim etkinliği", "Next calendar event"), L.T("Saatin yanında 12 saat içindeki ilk etkinlik: \"14:00  Toplantı\", bir saatten az kalınca \"25 dk sonra\". Windows'a eklenen hesapların takvimi ve Frost hatırlatıcıları kendiliğinden görünür.", "The first event in the next 12 hours next to the clock: \"14:00  Meeting\", then \"in 25 min\". Calendars of accounts added to Windows and Frost reminders appear on their own."),
                    Switch(Cfg.menuEvent, on => { Cfg.menuEvent = on; dock.SaveSettings(); })),
                Row(L.T("Takvim bağlantısı (iCal)", "Calendar link (iCal)"),
                    string.IsNullOrWhiteSpace(Cfg.calendarIcs)
                        ? L.T("Google Takvim, Outlook.com ya da iCloud takviminin gizli iCal adresini ekle (Google: Ayarlar → takvim → \"iCal biçiminde gizli adres\"). Bağlantı yalnızca bu bilgisayarda saklanır.", "Add the secret iCal address of a Google, Outlook.com or iCloud calendar (Google: Settings → calendar → \"Secret address in iCal format\"). The link is kept on this computer only.")
                        : (CalendarEvents.LastIcsError != null ? L.T("Okunamadı: ", "Could not read: ") + CalendarEvents.LastIcsError : L.T("Bağlantı ekli; 15 dakikada bir yenilenir.", "Link added; refreshed every 15 minutes.")),
                    Button(string.IsNullOrWhiteSpace(Cfg.calendarIcs) ? L.T("Ekle…", "Add…") : L.T("Değiştir…", "Change…"), () => PromptPanel.Ask(dock, L.T("Takvim bağlantısı", "Calendar link"), L.T("iCal adresi (birden fazlaysa boşlukla ayır; boş bırakırsan kaldırılır)", "iCal address (separate several with spaces; leave empty to remove)"), Cfg.calendarIcs ?? "", L.T("Kaydet", "Save"), v =>
                    {
                        Cfg.calendarIcs = (v ?? "").Trim(); dock.SaveSettings(); CalendarEvents.Refresh(true); ShowPage("menubar");
                    }))),
                Row(L.T("Wi-Fi simgesini göster", "Show Wi-Fi icon"), L.T("Ağ bağlantısı Kontrol Merkezi'nde de var. Tıklayınca kullanılabilir ağlar açılır.", "Network is also in Control Center. Click to see available networks."),
                    Switch(Cfg.menuWifi, on => { Cfg.menuWifi = on; dock.SaveSettings(); dock.ApplyMenuStatusIcons(); })),
                Row(L.T("Ses simgesini göster", "Show sound icon"), L.T("Ses Kontrol Merkezi'nde de var. Simgenin üzerinde tekerlekle ses değişir.", "Sound is also in Control Center. Scroll over the icon to change the volume."),
                    Switch(Cfg.menuSound, on => { Cfg.menuSound = on; dock.SaveSettings(); dock.ApplyMenuStatusIcons(); })));
            Section(L.T("Sistem göstergeleri", "System indicators"));
            Group(
                Row(L.T("İşlemci kullanımı", "CPU usage"), L.T("Göstergeye tıklayınca Görev Yöneticisi açılır", "Click the indicator to open Task Manager"), Switch(Cfg.menuCpu, on => { Cfg.menuCpu = on; dock.SaveSettings(); })),
                Row(L.T("Bellek kullanımı", "Memory usage"), null, Switch(Cfg.menuRam, on => { Cfg.menuRam = on; dock.SaveSettings(); })),
                Row(L.T("Ağ hızı", "Network speed"), L.T("İndirme ve yükleme hızı", "Download and upload speed"), Switch(Cfg.menuNet, on => { Cfg.menuNet = on; dock.SaveSettings(); })));
        }

        void LaunchpadPage()
        {
            string hk = (Cfg.launchpadHotkey ?? "win").ToLowerInvariant();
            Section(L.T("Kısayol"));
            Group(
                Row(L.T("Launchpad'i açan tuş"), L.T("Windows tuşu seçiliyse Başlat menüsüne Ctrl+Esc ile ulaşılır"),
                    Segmented(new[] { "Windows", "F4", "Ctrl+Space", "Alt+Space", L.T("Yok") }, new[] { "win", "f4", "ctrl+space", "alt+space", "none" }, hk, k => dock.SetHotkey(k))));
            Section(L.T("Uygulamalar"));
            int n = Cfg.launchpadHidden.Count;
            Group(
                Row(L.T("Gizlenen uygulamalar"), n == 0 ? L.T("Gizlenmiş uygulama yok") : n + L.T(" uygulama Launchpad'de gizli"),
                    Button(L.T("Tümünü geri getir"), n == 0 ? null : (Action)(() => { dock.ResetLaunchpadHidden(); ShowPage("launchpad"); }))),
                Row(L.T("Launchpad'i aç"), null, Button(L.T("Aç"), () => dock.ToggleLaunchpad())));
        }

        void WindowsPage()
        {
            Section(L.T("Pencere geçişi (Alt+Tab)"));
            Group(Row(L.T("Frost geçiş ekranını kullan"), L.T("Alt+Tab'da canlı önizlemeler, yazarak arama, W ile pencere kapatma, Q ile uygulamadan çıkma. Kapalıyken Windows'un kendi ekranı açılır."),
                Switch(Cfg.altTab, on => dock.SetAltTab(on))));
            Section(L.T("Görev Kontrolü", "Mission Control"));
            Group(
                Row(L.T("Görev Kontrolü kısayolu  (Ctrl+Alt+Shift+↑)", "Mission Control shortcut  (Ctrl+Alt+Shift+↑)"), L.T("Açık pencereleri yan yana gösterir; üstte sanal masaüstleri ve çalışma alanları. Ok tuşları ve Enter ile seç, Esc ile kapat.", "Shows all open windows side by side, with virtual desktops and workspaces at the top. Pick with the arrow keys and Enter; Esc closes."),
                    Switch(Cfg.missionHotkey, on => dock.SetMissionHotkey(on))),
                Row(L.T("Şimdi aç", "Open now"), null, Button(L.T("Aç"), () => dock.ToggleMissionControl())));
            Section(L.T("Sahne Yöneticisi", "Stage Manager"));
            Group(
                Row(L.T("Sahne Yöneticisi", "Stage Manager"), L.T("Öndeki pencere ortada kalır; diğerleri küçülür ve solda son görüntüleriyle kart olarak durur. Karta tıklayınca yer değiştirirler. Pencereler taşınmaz; kapatınca hepsi geri açılır.", "The front window stays in the middle; the others are minimized and wait on the left as cards with their last picture. Click a card to swap. Windows are never moved; turning it off brings them all back."),
                    Switch(dock.StageOn, on => dock.SetStageManager(on))),
                Row(L.T("Kısayol  (Ctrl+Alt+Shift+S)", "Shortcut  (Ctrl+Alt+Shift+S)"), null, Switch(Cfg.stageHotkey, on => dock.SetStageHotkey(on))));
            Section(L.T("Her zaman üstte", "Always on top"));
            Group(Row(L.T("Kısayol  (Ctrl+Alt+Shift+T)", "Shortcut  (Ctrl+Alt+Shift+T)"), L.T("Öndeki pencereyi diğerlerinin üstünde tutar; tekrar basınca bırakır. Menü çubuğundaki Pencere menüsünde de var.", "Keeps the front window above the others; press again to release. Also in the Window menu of the menu bar."),
                Switch(Cfg.topmostHotkey, on => dock.SetTopmostHotkey(on))));
            DesktopRulesSection();
            Section(L.T("Çalışma alanları", "Workspaces"));
            var wsNames = Workspaces.Names();
            var wsRows = new List<FrameworkElement>();
            wsRows.Add(Row(L.T("Kapalı uygulamaları da aç", "Also open apps that are closed"), L.T("Çalışma alanı açılırken kayıtlı uygulama çalışmıyorsa başlatılır ve penceresi yerine taşınır", "When a workspace opens, saved apps that aren't running are started and moved into place"),
                Switch(Cfg.workspaceLaunch, on => { Cfg.workspaceLaunch = on; dock.SaveSettings(); })));
            foreach (var n in wsNames)
            {
                string name = n;
                var bp = new StackPanel { Orientation = Orientation.Horizontal };
                bp.Children.Add(Button(L.T("Aç"), () => Workspaces.Restore(dock, name)));
                var upd = Button(L.T("Güncelle", "Update"), () => { Workspaces.Save(dock, name); ShowPage("windows"); }); upd.Margin = new Thickness(6, 0, 0, 0); bp.Children.Add(upd);
                var del = Button(L.T("Sil", "Delete"), () => { Workspaces.Delete(name); ShowPage("windows"); }); del.Margin = new Thickness(6, 0, 0, 0); bp.Children.Add(del);
                wsRows.Add(Row(name, null, bp));
            }
            wsRows.Add(Row(wsNames.Count == 0 ? L.T("Henüz kayıtlı çalışma alanı yok", "No saved workspaces yet") : L.T("Yeni çalışma alanı", "New workspace"),
                L.T("Şu an açık pencerelerin yerini ve boyutunu kaydeder", "Saves the position and size of the windows open now"),
                Button(L.T("Bu düzeni kaydet…", "Save this layout…"), () => { Workspaces.SaveWithPrompt(dock); })));
            Group(wsRows.ToArray());
            Section(L.T("Etkin köşeler", "Hot corners"));
            string[] cl = { L.T("Hiçbiri", "None"), L.T("Görev Kontrolü", "Mission Control"), "Launchpad", "Spotlight", L.T("Kontrol Merkezi", "Control Center"), L.T("Masaüstünü göster", "Show desktop"), L.T("Bildirimler", "Notifications") };
            string[] ck = { "none", "mission", "launchpad", "spotlight", "control", "desktop", "notifications" };
            string[] bll = cl.Concat(new[] { L.T("Ekranı kilitle (basılı tut)", "Lock screen (hold)") }).ToArray();
            string[] blk = ck.Concat(new[] { "lock" }).ToArray();
            Group(
                Row(L.T("Sol üst köşe", "Top-left corner"), null, Choice(cl, ck, Cfg.cornerTL ?? "none", k => { Cfg.cornerTL = k; dock.SaveSettings(); })),
                Row(L.T("Sağ üst köşe", "Top-right corner"), null, Choice(cl, ck, Cfg.cornerTR ?? "none", k => { Cfg.cornerTR = k; dock.SaveSettings(); })),
                Row(L.T("Sol alt köşe"), L.T("Kilit seçiliyse fare köşede durunca halka dolar ve ekran kilitlenir; fareyi çekersen iptal olur", "With Lock, a ring fills while the pointer rests in the corner and then the screen locks; move away to cancel"),
                    Choice(bll, blk, Cfg.cornerBL ?? (Cfg.cornerLock ? "lock" : "none"), k => { Cfg.cornerBL = k; Cfg.cornerLock = k == "lock"; dock.SaveSettings(); })),
                SliderRow(L.T("Kilitlemeden önce bekleme"), L.T("Halkanın dolma süresi"), 1, 5, Cfg.cornerLockDelayMs / 1000.0, 0.5,
                    v => v.ToString("0.0", L.Culture) + L.T(" sn"),
                    v => Later(() => { Cfg.cornerLockDelayMs = (int)Math.Round(v * 1000); dock.SaveSettings(); })),
                Row(L.T("Sağ alt köşe: masaüstünü göster", "Bottom-right corner: show desktop"), L.T("Köşeye tıklayınca pencereler ekran kenarlarına kayar; tekrar tıklayınca ya da bir pencereye geçince geri gelir"),
                    Switch(Cfg.cornerShowDesktop, on => { Cfg.cornerShowDesktop = on; dock.SaveSettings(); })),
                Row(L.T("Sağ alt köşe: bekleyince önizleme", "Bottom-right corner: peek on hover"), L.T("Fare köşede yarım saniye durunca pencereler şeffaflaşır, çekince geri gelir"),
                    Switch(Cfg.cornerPeek, on => { Cfg.cornerPeek = on; dock.SaveSettings(); })));
            Section(L.T("Klavyeyle pencere yerleştirme"));
            Group(
                Row(L.T("Kısayolları kullan"), L.T("Öndeki pencereyi tek tuşla ekranın bir bölümüne yerleştirir. Aynı yöne tekrar basınca ½ → ⅔ → ⅓ arasında döner."),
                    Switch(Cfg.windowHotkeys, on => dock.SetWindowHotkeys(on))),
                Row(L.T("Animasyonlu geçiş"), L.T("Pencere yeni yerine sıçramak yerine yumuşakça kayar ve boyutlanır"),
                    Switch(Cfg.windowAnimations, on => dock.SetWindowAnimations(on))));
            Section(L.T("Kenara sürükleyerek yerleştirme", "Drag to edge"));
            Group(Row(L.T("Frost önizlemesiyle yerleştir", "Place with Frost preview"), L.T("Pencereyi sol ya da sağ kenara sürükleyince yarıya, köşelere çeyreğe, üst kenara ekranı doldurmaya yerleşir; bırakmadan önce yeri cam bir çerçeveyle görünür. Yerleşen pencereyi tekrar sürükleyince eski boyutuna döner. Açıkken Windows'un kendi kenara sürükleme yerleştirmesi kapanır, kapatınca geri gelir.", "Drag a window to the left or right edge for a half, to a corner for a quarter, or to the top edge to fill the screen; a glass frame shows the spot before you let go. Dragging a placed window again brings back its old size. While on, Windows' own drag-to-edge snapping is off; it comes back when you turn this off."),
                Switch(Cfg.dragSnap, on => dock.SetDragSnap(on))),
                Row(L.T("Diğer yarı için pencere öner", "Suggest a window for the other half"), L.T("Bir pencere yarıya yerleşince boş kalan yarıda açık pencerelerin önizlemeleri çıkar; birine tıklayınca oraya yerleşir. Esc ya da dışarı tıklamak kapatır.", "When a window takes a half, previews of your open windows fill the other half; click one to put it there. Esc or a click outside closes it."),
                    Switch(Cfg.snapAssist, on => { Cfg.snapAssist = on; dock.SaveSettings(); })));
            Section(L.T("Küçültme animasyonu", "Minimize animation"));
            Group(Row(L.T("Dock'a akarak küçül", "Flow into the Dock"), L.T("Küçültülen pencere kıvrılarak Dock'taki simgesine iner; Dock'tan açınca oradan büyüyerek çıkar. Açıkken Windows'un kendi küçültme ve büyütme animasyonu kapanır, kapatınca geri gelir.", "A minimized window curves down into its Dock icon and grows back out when opened from the Dock. While on, Windows' own minimize and maximize animation is turned off; it comes back when you turn this off."),
                Switch(Cfg.minimizeAnim, on => dock.SetMinimizeAnim(on))));
            Section(L.T("Kısayollar"));
            Group(
                Row(L.T("Sol yarı  (tekrar: ⅔, ⅓)"), null, Keys("Ctrl", "Alt", "←")),
                Row(L.T("Sağ yarı  (tekrar: ⅔, ⅓)"), null, Keys("Ctrl", "Alt", "→")),
                Row(L.T("Ekranı doldur"), null, Keys("Ctrl", "Alt", "↑")),
                Row(L.T("Ortala"), null, Keys("Ctrl", "Alt", "↓")),
                Row(L.T("Büyüt / önceki boyut"), null, Keys("Ctrl", "Alt", "Enter")),
                Row(L.T("Sol · orta · sağ üçte bir"), null, Keys("Ctrl", "Alt", "D / F / G")),
                Row(L.T("Sol · sağ üçte iki"), null, Keys("Ctrl", "Alt", "Shift", "← / →")),
                Row(L.T("Masaüstü yığınlarını öne getir"), null, Keys("Ctrl", "Alt", "Y")));
            content.Children.Add(new TextBlock
            {
                Text = L.T("Aynı seçenekler menü çubuğundaki Pencere menüsünde de var.", "The same options are in the Window menu of the menu bar."),
                Foreground = fg2, FontSize = 12, FontFamily = UiFont, Margin = new Thickness(4, 6, 0, 0), TextWrapping = TextWrapping.Wrap
            });
            Section(L.T("Pencere grupları"));
            int gs = Cfg.groupStep <= 0 ? 10 : Cfg.groupStep;
            Group(
                Row(L.T("Nasıl kurulur"), L.T("Alt+Tab açıkken pencereleri Boşluk ile sırayla seç (①②③); Alt'ı bırakınca seçim sırasına göre yan yana dizilir. 2–3 pencere eşit sütun, 4 ve üzeri ızgara olur."), new Border()),
                Row(L.T("Boyut adımı"), L.T("Ctrl+Alt+ok ile sınır her basışta bu kadar kayar"),
                    Segmented(new[] { "%5", "%10", "%15", "%20" }, new[] { "5", "10", "15", "20" }, gs.ToString(), k => dock.SetGroupStep(int.Parse(k)))));
            Section(L.T("Grup kısayolları (öndeki pencere gruptayken)"));
            Group(
                Row(L.T("Gruptaki pencereler arasında geç"), null, Keys("Win", "← ↑ → ↓")),
                Row(L.T("Sırayla dolaş (Shift: geri)"), null, Keys("Ctrl", "Alt", "Tab")),
                Row(L.T("Sınırı it / boyutlandır"), null, Keys("Ctrl", "Alt", "← ↑ → ↓")),
                Row(L.T("Komşusuyla yer değiştir"), null, Keys("Ctrl", "Alt", "Shift", "← / →")),
                Row(L.T("Düzen: sütun → satır → ana + yığın"), null, Keys("Ctrl", "Alt", L.T("Boşluk"))),
                Row(L.T("Eşit dağıt"), null, Keys("Ctrl", "Alt", "Shift", L.T("Boşluk"))),
                Row(L.T("Ana pencere yap"), null, Keys("Ctrl", "Alt", "Enter")),
                Row(L.T("Grubu çöz"), null, Keys("Ctrl", "Alt", "Backspace")));
            content.Children.Add(new TextBlock
            {
                Text = L.T("Grup penceresini fareyle kenarından boyutlandırınca komşuları canlı olarak uyum sağlar. Başlığından sürükleyip uzaklaştırınca ya da büyütünce gruptan çıkar; küçültülen pencerenin yerini diğerleri doldurur."),
                Foreground = fg2, FontSize = 12, FontFamily = UiFont, Margin = new Thickness(4, 6, 0, 0), TextWrapping = TextWrapping.Wrap
            });
        }

        FrameworkElement Keys(params string[] keys)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var k in keys)
                sp.Children.Add(new Border
                {
                    Background = btnBg, BorderBrush = groupBorder, BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(4, 0, 0, 0), MinWidth = 26,
                    Child = new TextBlock { Text = k, FontSize = 12, FontFamily = UiFont, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center }
                });
            return sp;
        }

        void AppearancePage()
        {
            Section(L.T("Tema"));
            Group(
                Row(L.T("Görünüm"), L.T("Dock, menü çubuğu, Launchpad ve menüler için"),
                    Segmented(new[] { L.T("Sistemle aynı"), L.T("Açık"), L.T("Koyu") }, new[] { "auto", "light", "dark" }, Cfg.theme ?? "auto", k =>
                    {
                        dock.SetTheme(k);
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Build));   // pencere de yeni temaya geçsin
                    })));
            Section(L.T("Cam efekti", "Glass effect"));
            Group(
                Row(L.T("Bulanıklık", "Blur"), MB.IsWindows11
                        ? L.T("Otomatik: bu bilgisayarda akrilik (Windows 11).", "Automatic: acrylic on this PC (Windows 11).")
                        : L.T("Otomatik: bu bilgisayarda sade bulanıklık. Windows 10'da akrilik, yüksek hızlı farelerle sistemi yavaşlatabilir.", "Automatic: plain blur on this PC. On Windows 10, acrylic can slow the system down with high polling rate mice."),
                    Segmented(new[] { L.T("Otomatik", "Automatic"), L.T("Akrilik", "Acrylic"), L.T("Bulanık", "Blur"), L.T("Düz", "Solid") }, new[] { "auto", "acrylic", "blur", "solid" }, dock.GlassMode, k =>
                    {
                        dock.SetGlassMode(k);
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Build));
                    })));
            ThemePackSection();
            Section(L.T("Renkler", "Colors"));
            Group(
                Row(L.T("Vurgu rengi duvar kâğıdından", "Accent color from the wallpaper"), L.T("Duvar kâğıdının baskın rengi bulunur; seçimler, düğmeler, menüler ve Dock'un cam tonu bu renge uyar. Duvar kâğıdı değişince renk de değişir.", "The wallpaper's main color is found; selections, buttons, menus and the Dock's glass tint follow it, and change when the wallpaper changes."),
                    Switch(Cfg.accentWallpaper, on => { dock.SetAccentWallpaper(on); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Build)); })),
                Row(L.T("Windows'un vurgu rengi de uysun", "Match Windows' accent color too"), L.T("Başlat menüsü, Windows ayarları ve seçim renkleri de aynı renge geçer. Kapatınca ya da Frost kapanınca eski renk geri gelir.", "The Start menu, Windows Settings and selections switch to the same color. Turning this off or quitting Frost brings the old color back."),
                    Switch(Cfg.windowsAccent, on => dock.SetWindowsAccent(on))),
                Row(L.T("Menü çubuğu duvar kâğıdına uysun", "Menu bar matches the wallpaper"), L.T("Duvar kâğıdının üst kısmı açıksa menü çubuğu açık ve yazılar koyu, koyuysa menü çubuğu koyu ve yazılar açık olur. Kapalıyken temayı izler.", "If the top of the wallpaper is bright the menu bar is light with dark text, if it's dark the bar is dark with light text. When off it follows the theme."),
                    Switch(Cfg.menuBarWallpaper, on => dock.SetMenuBarWallpaper(on))));
            Section(L.T("Ekran", "Screen"));
            string rad = Cfg.screenCornerRadius <= 8 ? "8" : Cfg.screenCornerRadius <= 12 ? "12" : Cfg.screenCornerRadius <= 16 ? "16" : "20";
            Group(
                Row(L.T("Yuvarlak ekran köşeleri", "Rounded screen corners"), L.T("Ekranın dört köşesi yumuşakça yuvarlanır. Tıklamaları engellemez, ekran görüntülerine girmez, tam ekran oyun ve videolarda gizlenir.", "The four corners of the screen are softly rounded. They never block clicks, stay out of screenshots and hide in full-screen games and videos."),
                    Switch(Cfg.screenCorners, on => dock.SetScreenCorners(on))),
                Row(L.T("Köşe yarıçapı", "Corner radius"), null,
                    Segmented(new[] { L.T("Küçük", "Small"), L.T("Orta", "Medium"), L.T("Büyük", "Large"), L.T("Çok büyük", "Extra large") }, new[] { "8", "12", "16", "20" }, rad, k => dock.SetScreenCornerRadius(int.Parse(k)))),
                Row(L.T("Panellerde yumuşak geçişler", "Smooth panel transitions"), L.T("Spotlight, Kontrol Merkezi, takvim ve diğer paneller hafifçe yaylanarak büyür, kapanırken küçülerek kaybolur. Windows'ta animasyonlar kapalıysa çalışmaz.", "Spotlight, Control Center, the calendar and other panels grow with a light spring and shrink away when closed. Off if animations are turned off in Windows."),
                    Switch(Cfg.panelMotion, on => dock.SetPanelMotion(on))),
                Row(L.T("Açılış karşılaması", "Startup greeting"), L.T("Oturum açınca bulanık duvar kâğıdının üzerinde el yazısıyla \"merhaba\" yazar, sonra masaüstü açılır. Tıklayınca ya da bir tuşa basınca hemen geçer.", "When you sign in, \"hello\" is written by hand over the blurred wallpaper, then the desktop opens. Click or press a key to skip."),
                    SwitchAndButton(Cfg.startupGreeting, on => { Cfg.startupGreeting = on; dock.SaveSettings(); }, L.T("Önizle", "Preview"), () => dock.ShowGreeting(null))));
            Section(L.T("Hareketli duvar kâğıdı", "Animated wallpaper"));
            Group(
                Row(L.T("Hareket", "Motion"), L.T("Kutup ışıkları: gün boyunca renk değiştiren (şafakta pembe, gündüz mavi, akşam turuncu, gece mor), yavaşça akan renk bulutları. Süzülen: şu anki duvar kâğıdın çok yavaşça yakınlaşıp kayar. Masaüstü simgelerinin arkasında durur.", "Aurora: slowly flowing clouds of color that change through the day (pink at dawn, blue by day, orange at dusk, purple at night). Drift: your current wallpaper slowly zooms and pans. Sits behind the desktop icons."),
                    Segmented(new[] { L.T("Kapalı", "Off"), L.T("Kutup ışıkları", "Aurora"), L.T("Süzülen", "Drift") }, new[] { "off", "aurora", "drift" }, Cfg.liveWallpaper ?? "off", k => { dock.SetLiveWallpaper(k); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Build)); })),
                Row(L.T("Pilde durdur", "Pause on battery"), L.T("Prize takılı değilken hareket durur. Bir pencere ekranı kapladığında ya da tam ekrandayken her zaman durur.", "Motion stops when not plugged in. It always stops while a window covers the screen or something is full screen."),
                    Switch(Cfg.liveWallpaperBattery, on => { Cfg.liveWallpaperBattery = on; dock.SaveSettings(); })));
            Section(L.T("Masaüstü"));
            Group(
                Row(L.T("Masaüstü Yığınları"), L.T("Masaüstündeki dosyalar türlerine göre düzenli yığınlarda durur; tıklayınca içleri açılır. Dosyalar taşınmaz, kapatınca eski masaüstü simgeleri geri gelir."),
                    Switch(Cfg.desktopStacks, on => dock.SetDesktopStacks(on))),
                Row(L.T("Yığınların yeri"), L.T("Panel, yığının ekranın içine bakan tarafında açılır"),
                    Segmented(new[] { L.T("Sol"), L.T("Sağ") }, new[] { "left", "right" }, Cfg.stacksSide ?? "left", k => dock.SetStacksSide(k))),
                Row(L.T("Gruplama"), L.T("Türe göre (Klasörler, Resimler…) ya da son değişiklik tarihine göre (Bugün, Dün, Son 7 gün…)"),
                    Segmented(new[] { L.T("Tür"), L.T("Tarih") }, new[] { "kind", "date" }, Cfg.stacksGroup ?? "kind", k => dock.SetStacksGroup(k))),
                Row(L.T("Ekran kenarına gelince göster"), L.T("Fare yığınların olduğu kenarda kısa süre durunca yığınlar pencerelerin önüne kayar, uzaklaşınca geri çekilir"),
                    Switch(Cfg.stacksEdgeReveal, on => { Cfg.stacksEdgeReveal = on; dock.SaveSettings(); })),
                Row(L.T("Kısayolla öne getir  (Ctrl+Alt+Y)"), L.T("Yığınlar pencerelerin önüne kayarak gelir; başka bir yere tıklayınca ya da dosya açınca geri çekilir"),
                    Switch(Cfg.stacksHotkey, on => dock.SetStacksHotkey(on))),
                Row(L.T("Panel boyutu"), L.T("Paneli sağ alt köşesinden sürükleyerek boyutlandırabilirsin; boyut hatırlanır"),
                    Button(L.T("Otomatiğe döndür"), () => { Cfg.stackPopupW = 0; Cfg.stackPopupH = 0; dock.SaveSettings(); })));
            Section(L.T("Widget'lar"));
            Group(
                Row(L.T("Masaüstü widget'ları"), L.T("Yığınların karşı tarafında, pencerelerin arkasında durur. Sağ alt köşe önizlemesinde pencereler şeffaflaşınca net görünür."),
                    Switch(Cfg.widgets, on => dock.SetWidgets(on))),
                Row(L.T("Kısayolla öne getir  (Ctrl+Alt+W)"), L.T("Widget'lar pencerelerin önüne kayar; not yazabilirsin. Başka yere tıklayınca ya da Esc ile geri çekilir."),
                    Switch(Cfg.widgetsHotkey, on => dock.SetWidgetsHotkey(on))));
            Group(
                Row(L.T("Saat ve takvim"), null, Switch(Cfg.widgetClock, on => { Cfg.widgetClock = on; dock.RefreshWidgets(); })),
                Row(L.T("Hava durumu"), L.T("Open-Meteo'dan alınır (ücretsiz, hesap gerekmez); sadece seçtiğin şehrin konumu gönderilir. Şehri değiştirmek için widget'taki şehir adına tıkla.") + (string.IsNullOrEmpty(Cfg.weatherCity) ? "" : L.T("  Şu an: ") + Cfg.weatherCity),
                    Switch(Cfg.widgetWeather, on => { Cfg.widgetWeather = on; dock.RefreshWidgets(); })),
                Row(L.T("Sistem durumu"), L.T("İşlemci, bellek, disk, ağ hızı ve açık kalma süresi"),
                    Switch(Cfg.widgetSystem, on => { Cfg.widgetSystem = on; dock.RefreshWidgets(); })),
                Row(L.T("Medya kontrolü"), L.T("Çalan şarkı ya da video (Spotify, YouTube, Stremio…); bir şey çalmıyorsa gizlenir"),
                    Switch(Cfg.widgetMedia, on => { Cfg.widgetMedia = on; dock.RefreshWidgets(); })),
                Row(L.T("Hatırlatıcılar", "Reminders"), L.T("Yaklaşan hatırlatıcılar; alttaki kutuya \"15:30 toplantı\" ya da \"10 dk çay\" yazıp Enter'a basarak yenisini ekle. Daireye tıklayınca tamamlanır.", "Upcoming reminders; type \"3:30pm meeting\" or \"in 10 min tea\" in the box and press Enter to add one. Click the circle to complete it."),
                    Switch(Cfg.widgetReminders, on => { Cfg.widgetReminders = on; dock.RefreshWidgets(); })),
                Row(L.T("Pil ve cihazlar", "Battery and devices"), L.T("Bilgisayarın pili ve bağlı Bluetooth cihazları (kulaklık, fare, klavye); destekleyenlerde pil yüzdesiyle. Windows'un aygıt bilgisinden okunur.", "This computer's battery and connected Bluetooth devices (headphones, mouse, keyboard), with battery level where supported. Read from Windows' device information."),
                    Switch(Cfg.widgetDevices, on => { Cfg.widgetDevices = on; dock.RefreshWidgets(); })),
                Row(L.T("Notlar"), L.T("Yazdıkların bu bilgisayarda saklanır"),
                    Switch(Cfg.widgetNotes, on => { Cfg.widgetNotes = on; dock.RefreshWidgets(); })));
            WallpaperSection();
            Section(L.T("Pencereler"));
            Group(Row(L.T("macOS tarzı başlık çubukları ve kenarlıklar"), L.T("Tüm pencerelerde başlık çubuğu nötr gri/grafit olur, renkli kenarlık yerine ince gri çizgi gelir. Başlığını kendi çizen uygulamalarda (Chrome, VS Code gibi) sadece kenarlık değişir. Kapatınca her şey Windows varsayılanına döner."),
                Switch(Cfg.windowStyle, on => dock.SetWindowStyle(on))));
        }

        void DesktopRulesSection()
        {
            Section(L.T("Uygulamaları masaüstlerine dağıt", "Assign apps to desktops"));
            var rows = new List<FrameworkElement>();
            bool ok = DesktopMover.Available;
            rows.Add(Row(L.T("Pencereyle birlikte o masaüstüne geç", "Go to that desktop with the window"),
                ok ? L.T("Kurala uyan bir uygulamanın yeni penceresi açılınca seçilen sanal masaüstüne taşınır. Masaüstü yoksa eklenir.", "When an app with a rule opens a new window, it moves to the chosen virtual desktop. Missing desktops are added.")
                   : L.T("Bu Windows sürümü pencereleri masaüstleri arasında taşımaya izin vermiyor; kurallar çalışmaz.", "This version of Windows doesn't allow moving windows between desktops; rules won't work."),
                Switch(Cfg.desktopRulesFollow, on => { Cfg.desktopRulesFollow = on; dock.SaveSettings(); })));
            if (Cfg.desktopRules == null) Cfg.desktopRules = new List<DesktopRule>();
            foreach (var r in Cfg.desktopRules.ToList())
            {
                var rule = r;
                var bp = new StackPanel { Orientation = Orientation.Horizontal };
                bp.Children.Add(Segmented(new[] { "1", "2", "3", "4" }, new[] { "1", "2", "3", "4" }, rule.desktop.ToString(), k => { rule.desktop = int.Parse(k); dock.SaveSettings(); }));
                var del = Button(L.T("Sil", "Delete"), () => { Cfg.desktopRules.Remove(rule); dock.SaveSettings(); ShowPage("windows"); }); del.Margin = new Thickness(8, 0, 0, 0); bp.Children.Add(del);
                rows.Add(Row(rule.name ?? rule.key, L.T("Masaüstü", "Desktop"), bp));
            }
            FrameworkElement add = null;
            add = Button(L.T("Uygulama ekle…", "Add app…"), () =>
            {
                var res = dock.MenuRes;
                var cm = new ContextMenu { Style = (Style)res["DockMenu"], Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, PlacementTarget = add };
                var seen = new HashSet<string>(Cfg.desktopRules.Select(x => x.key));
                foreach (var w in WinScan.Scan(dock.SelfPid))
                {
                    if (!seen.Add(w.key)) continue;
                    var win = w;
                    string nm = null;
                    try { if (win.exe != null) nm = System.Diagnostics.FileVersionInfo.GetVersionInfo(win.exe).FileDescription; } catch { }
                    if (string.IsNullOrWhiteSpace(nm)) nm = win.exe != null ? System.IO.Path.GetFileNameWithoutExtension(win.exe) : win.title;
                    string name = nm.Trim();
                    var mi = new MenuItem { Header = name, Style = (Style)res["DockMenuItem"] };
                    mi.Click += (s2, e2) => { Cfg.desktopRules.Add(new DesktopRule { key = win.key, exe = win.exe, name = name, desktop = 2 }); dock.SaveSettings(); ShowPage("windows"); };
                    cm.Items.Add(mi);
                }
                if (cm.Items.Count == 0) cm.Items.Add(new MenuItem { Header = L.T("Açık uygulama yok", "No open apps"), Style = (Style)res["DockMenuItem"], IsEnabled = false });
                cm.IsOpen = true;
            });
            rows.Add(Row(L.T("Kural ekle", "Add a rule"), L.T("Şu an açık uygulamalardan seç", "Pick from the apps open now"), add));
            Group(rows.ToArray());
        }

        void BackupSection()
        {
            Section(L.T("Yedekleme ve taşıma", "Backup and transfer"));
            Group(
                Row(L.T("Ayarları dışa aktar", "Export settings"), L.T("Frost ayarları, Dock, çalışma alanları, notlar ve hatırlatıcılar tek bir .frost dosyasına yazılır", "Frost settings, the Dock, workspaces, notes and reminders go into a single .frost file"),
                    Button(L.T("Dışa aktar…", "Export…"), () =>
                    {
                        var d = new Microsoft.Win32.SaveFileDialog { Filter = L.T("Frost yedeği", "Frost backup") + " (*.frost)|*.frost", FileName = "Frost-" + DateTime.Now.ToString("yyyy-MM-dd") + ".frost", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
                        if (d.ShowDialog(this) != true) return;
                        try { dock.SaveSettings(); dock.SaveNotes(); Backup.Export(d.FileName); MessageBox.Show(this, L.T("Yedek kaydedildi:\n", "Backup saved:\n") + d.FileName, "Frost", MessageBoxButton.OK, MessageBoxImage.Information); }
                        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Frost", MessageBoxButton.OK, MessageBoxImage.Warning); }
                    })),
                Row(L.T("Yedekten geri yükle", "Restore from backup"), L.T("Şu anki ayarlar backup klasörüne kopyalanır, sonra Frost yeniden başlar", "Current settings are copied to the backup folder, then Frost restarts"),
                    Button(L.T("Geri yükle…", "Restore…"), () =>
                    {
                        var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Frost yedeği", "Frost backup") + " (*.frost)|*.frost" };
                        if (d.ShowDialog(this) != true) return;
                        List<string> names;
                        try { names = Backup.Stage(d.FileName); }
                        catch (Exception ex) { MessageBox.Show(this, L.T("Dosya okunamadı: ", "Couldn't read the file: ") + ex.Message, "Frost", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                        if (MessageBox.Show(this, L.T("Şu dosyalar geri yüklenecek ve Frost yeniden başlayacak:\n", "These files will be restored and Frost will restart:\n") + string.Join(", ", names), "Frost", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                        { try { System.IO.Directory.Delete(System.IO.Path.Combine(DockWindow.Dir, "import"), true); } catch { } return; }
                        Close(); Backup.Restart(dock);
                    })));
        }

        void GeneralPage()
        {
            Section(L.T("Dil", "Language"));
            Group(Row(L.T("Arayüz dili", "Interface language"), L.T("Değiştirince Frost yeniden başlar", "Frost restarts when you change it"),
                Segmented(new[] { L.T("Windows ile aynı", "Match Windows"), "Türkçe", "English" }, new[] { "auto", "tr", "en" }, Cfg.language ?? "auto", k => dock.SetLanguage(k))));
            Section(L.T("Başlangıç"));
            Group(Row(L.T("Windows açılışında başlat"), L.T("Bilgisayar açılınca Dock, menü çubuğu ve Launchpad hazır olur"), Switch(DockWindow.IsAutostart(), on => DockWindow.SetAutostart(on))));
            Section(L.T("Dosyalar"));
            Group(
                Row(L.T("Ayar dosyası"), "dock.json", Button(L.T("Aç"), () => OpenFile(DockWindow.ConfigPath))),
                Row(L.T("Kayıt dosyası"), "dock.log", Button(L.T("Aç"), () => OpenFile(System.IO.Path.Combine(DockWindow.Dir, "dock.log")))));
            BackupSection();
            Section("Frost");
            Group(Row(L.T("Frost'u kapat"), L.T("Windows görev çubuğu geri gelir; tekrar açmak için install.ps1"),
                Button(L.T("Kapat"), () =>
                {
                    if (MessageBox.Show(this, L.T("Dock, menü çubuğu ve Launchpad kapatılsın mı?"), "Frost", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    { Close(); dock.Close(); }
                })));
            content.Children.Add(new TextBlock
            {
                Text = L.T("Frost · Windows için macOS tarzı arayüz\nHiçbir şey indirmeden, Windows'un kendi .NET bileşenleriyle derlendi.", "Frost · a macOS-style interface for Windows\nBuilt with Windows' own .NET components; nothing to download."),
                Foreground = fg2, FontSize = 12, FontFamily = UiFont, Margin = new Thickness(4, 6, 0, 0), TextWrapping = TextWrapping.Wrap
            });
        }

        FrameworkElement SwitchAndButton(bool on, Action<bool> changed, string text, Action click)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var b = Button(text, click); b.Margin = new Thickness(0, 0, 10, 0); b.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(b);
            sp.Children.Add(Switch(on, changed));
            return sp;
        }

        void ThemePackSection()
        {
            Section(L.T("Tema paketleri", "Theme packs"));
            var wrap = new WrapPanel { Margin = new Thickness(10, 12, 4, 6) };
            foreach (var pk in ThemePacks.All(Cfg))
            {
                var pack = pk;
                bool sel = ThemePacks.Matches(Cfg, pack);
                var card = new StackPanel { Width = 104, Margin = new Thickness(0, 0, 12, 10), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                var prev = new Border { Height = 64, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(sel ? 2.5 : 1), BorderBrush = sel ? accent : groupBorder, ClipToBounds = true, Background = PackPreview(pack) };
                var inner = new Grid();
                // küçük menü çubuğu ve Dock çizimi
                bool pd = pack.theme == "dark" || (pack.theme == "auto" && dock.IsDark);
                inner.Children.Add(new Border { Height = 7, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(pd ? Color.FromArgb(150, 30, 30, 32) : Color.FromArgb(170, 246, 246, 248)) });
                var dk = new Border { Width = 62, Height = 12, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 5), Background = new SolidColorBrush(pd ? Color.FromArgb(170, 40, 40, 44) : Color.FromArgb(190, 248, 248, 250)) };
                var icons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                foreach (var c in new[] { "#FF0A84FF", "#FF30D158", "#FFFF9F0A", "#FFFF375F", "#FFBF5AF2" })
                    icons.Children.Add(new Border { Width = 8, Height = 8, Margin = new Thickness(1.5, 0, 1.5, 0), CornerRadius = new CornerRadius(pack.iconStyle == "original" ? 4 : 2.2), Background = (Brush)new BrushConverter().ConvertFromString(c) });
                dk.Child = icons;
                inner.Children.Add(dk);
                prev.Child = inner;
                card.Children.Add(prev);
                var name = new TextBlock { Text = pack.Title, FontSize = 12.5, FontFamily = UiFont, Foreground = sel ? accent : fg, FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                card.Children.Add(name);
                card.MouseLeftButtonUp += (s, e) => { ThemePacks.Apply(dock, pack); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Build)); };
                if (pack.id != null && pack.id.StartsWith("custom-"))
                {
                    var cm = new ContextMenu { Style = (Style)dock.MenuRes["DockMenu"] };
                    var del = new MenuItem { Header = L.T("Paketi sil", "Delete pack"), Style = (Style)dock.MenuRes["DockMenuItem"] };
                    del.Click += (s, e) => { Cfg.themePacks.RemoveAll(x => x.id == pack.id); dock.SaveSettings(); ShowPage("appearance"); };
                    cm.Items.Add(del);
                    card.ContextMenu = cm;
                }
                wrap.Children.Add(card);
            }
            var rows = new List<FrameworkElement>();
            rows.Add(wrap);
            rows.Add(Row(L.T("Şu anki görünümü paket olarak kaydet", "Save the current look as a pack"), L.T("Duvar kâğıdı, tema, hareketli duvar kâğıdı, Dock simgeleri, cam ve köşeler kaydedilir. Kendi paketini silmek için üzerine sağ tıkla.", "Saves the wallpaper, theme, animated wallpaper, Dock icons, glass and corners. Right-click your own pack to delete it."),
                Button(L.T("Kaydet…", "Save…"), () => PromptPanel.Ask(dock, L.T("Tema paketi", "Theme pack"), L.T("Paketin adı", "Pack name"), L.T("Benim temam", "My theme"), L.T("Kaydet", "Save"), name =>
                {
                    if (string.IsNullOrWhiteSpace(name)) return;
                    if (Cfg.themePacks == null) Cfg.themePacks = new List<ThemePack>();
                    var pk = ThemePacks.Capture(Cfg, name.Trim()); pk.wallpaperMode = null;
                    Cfg.themePacks.Add(pk); dock.SaveSettings(); ShowPage("appearance");
                }))));
            if (Cfg.themeBefore != null)
                rows.Add(Row(L.T("Önceki görünüme dön", "Go back to the previous look"), L.T("İlk tema paketini seçmeden önceki duvar kâğıdı ve ayarlar geri gelir", "Brings back the wallpaper and settings from before you first picked a theme pack"),
                    Button(L.T("Geri dön", "Go back"), () => { ThemePacks.Revert(dock); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Build)); })));
            Group(rows.ToArray());
        }

        // Paket önizlemesi: duvar kâğıdının küçük hali ya da hareketli duvar kâğıdının renkleri
        Brush PackPreview(ThemePack p)
        {
            if (p.live == "aurora")
            {
                var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF1B1446"), 0));
                g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF5B2C83"), 0.45));
                g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF145E7A"), 0.75));
                g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FFE86A92"), 1));
                return g;
            }
            string path = string.IsNullOrEmpty(p.wallpaper) ? DynamicWallpaper.Current() : p.wallpaper;
            try
            {
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                {
                    var bi = new System.Windows.Media.Imaging.BitmapImage(); bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 200; bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
                    return new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
                }
            }
            catch { }
            return groupBg;
        }

        void WallpaperSection()
        {
            Section(L.T("Dinamik duvar kâğıdı", "Dynamic wallpaper"));
            string mode = Cfg.wallpaperMode ?? "off";
            var rows = new List<FrameworkElement>();
            rows.Add(Row(L.T("Duvar kâğıdı", "Wallpaper"), L.T("Gündüz/gece: güneşin doğuş ve batışına göre değişir (konum hava durumu şehrinden alınır, yoksa 07:00–19:00). Klasör: içindeki resimler sırayla döner. Kapatınca eski duvar kâğıdın geri gelir.", "Day/night switches at sunrise and sunset (location comes from the weather city, otherwise 07:00–19:00). Folder cycles through the images in a folder. Turning it off brings back your previous wallpaper."),
                Segmented(new[] { L.T("Kapalı", "Off"), L.T("Gündüz/gece", "Day/night"), L.T("Klasör", "Folder") }, new[] { "off", "daynight", "folder" }, mode, k =>
                {
                    if (k == "folder" && !System.IO.Directory.Exists(Cfg.wallpaperFolder)) { string f = PickImage(true); if (f == null) { ShowPage("appearance"); return; } Cfg.wallpaperFolder = f; }
                    Cfg.wallpaperMode = k; dock.SaveSettings(); dock.SetWallpaper(); ShowPage("appearance");
                })));
            if (mode == "daynight")
            {
                DateTime r = DateTime.Today.AddHours(7), st = DateTime.Today.AddHours(19);
                if (dock.Wallpaper != null) dock.Wallpaper.SunTimes(out r, out st);
                rows.Add(Row(L.T("Gündüz resmi", "Day image"), System.IO.Path.GetFileName(Cfg.wallpaperDay ?? DynamicWallpaper.DefaultDay() ?? "") + "  ·  " + L.T("doğuş ", "sunrise ") + r.ToString("HH:mm"),
                    Button(L.T("Seç…", "Choose…"), () => { var f = PickImage(false); if (f != null) { Cfg.wallpaperDay = f; dock.SaveSettings(); dock.SetWallpaper(); ShowPage("appearance"); } })));
                rows.Add(Row(L.T("Gece resmi", "Night image"), System.IO.Path.GetFileName(Cfg.wallpaperNight ?? DynamicWallpaper.DefaultNight() ?? "") + "  ·  " + L.T("batış ", "sunset ") + st.ToString("HH:mm"),
                    Button(L.T("Seç…", "Choose…"), () => { var f = PickImage(false); if (f != null) { Cfg.wallpaperNight = f; dock.SaveSettings(); dock.SetWallpaper(); ShowPage("appearance"); } })));
            }
            if (mode == "folder")
            {
                rows.Add(Row(L.T("Klasör", "Folder"), Cfg.wallpaperFolder, Button(L.T("Değiştir…", "Change…"), () => { var f = PickImage(true); if (f != null) { Cfg.wallpaperFolder = f; dock.SaveSettings(); dock.SetWallpaper(); ShowPage("appearance"); } })));
                rows.Add(Row(L.T("Değiştirme sıklığı", "Change every"), null,
                    Segmented(new[] { L.T("15 dk", "15 min"), L.T("30 dk", "30 min"), L.T("1 saat", "1 hour"), L.T("1 gün", "1 day") }, new[] { "15", "30", "60", "1440" }, Cfg.wallpaperMinutes.ToString(), k => { Cfg.wallpaperMinutes = int.Parse(k); dock.SaveSettings(); dock.SetWallpaper(); })));
            }
            if (mode != "off")
                rows.Add(Row(L.T("Temayı da değiştir", "Switch the theme too"), L.T("Gündüz açık, gece koyu Windows teması", "Light Windows theme by day, dark at night"),
                    Switch(Cfg.wallpaperTheme, on => { Cfg.wallpaperTheme = on; dock.SaveSettings(); dock.SetWallpaper(); })));
            Group(rows.ToArray());
        }

        // folder: true → seçilen resmin klasörünü döndürür
        string PickImage(bool folder)
        {
            var d = new Microsoft.Win32.OpenFileDialog
            {
                Title = folder ? L.T("Klasördeki herhangi bir resmi seç", "Pick any image in the folder") : L.T("Resim seç", "Choose an image"),
                Filter = L.T("Resimler", "Images") + "|*.jpg;*.jpeg;*.png;*.bmp",
                InitialDirectory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper")
            };
            if (d.ShowDialog(this) != true) return null;
            return folder ? System.IO.Path.GetDirectoryName(d.FileName) : d.FileName;
        }

        void ToolsPage()
        {
            string sk = (Cfg.spotlightHotkey ?? "alt+space").ToLowerInvariant();
            Section("Spotlight");
            Group(
                Row(L.T("Spotlight araması", "Spotlight search"), L.T("Uygulama, dosya, Windows ayarı; hesap makinesi (12*7, sqrt(2)), birim (5 km to mi) ve döviz (100 usd to try) çevirme; web araması. Menü çubuğundaki büyüteç de Spotlight'ı açar.", "Apps, files and Windows settings; calculator (12*7, sqrt(2)), unit (5 km to mi) and currency (100 usd to eur) conversion; web search. The magnifier in the menu bar opens it too."),
                    Switch(Cfg.spotlight, on => dock.SetSpotlight(on, null))),
                Row(L.T("Kısayol", "Shortcut"), L.T("Launchpad ile aynı tuş seçilirse Launchpad öncelikli olur", "If Launchpad uses the same keys, Launchpad wins"),
                    Segmented(new[] { "Alt+Space", "Ctrl+Space", "Ctrl+Shift+Space" }, new[] { "alt+space", "ctrl+space", "ctrl+shift+space" }, sk, k => dock.SetSpotlight(Cfg.spotlight, k))),
                Row(L.T("Tarayıcı yer imlerinde ara", "Search browser bookmarks"), L.T("Chrome, Edge ve Brave yer imleri bu bilgisayardaki dosyalarından okunur; hiçbir yere gönderilmez. Ayrıca: son kullanılan dosyalar, sistem komutları (kilitle, uyku, kapat…) ve emoji (:kalp).", "Chrome, Edge and Brave bookmarks are read from their files on this computer and never sent anywhere. Also: recent files, system commands (lock, sleep, shut down…) and emoji (:heart)."),
                    Switch(Cfg.spotlightBookmarks, on => { Cfg.spotlightBookmarks = on; dock.SaveSettings(); })));
            Section(L.T("Hızlı Bakış", "Quick Look"));
            Group(Row(L.T("Gezginde Boşluk ile önizle", "Preview with Space in File Explorer"), L.T("Dosya Gezgini'nde bir dosya seçiliyken Boşluk'a bas: resim, video, ses, PDF ve metin dosyaları açılmadan görünür. Ok tuşlarıyla sonraki dosyaya geçilir; Boşluk ya da Esc kapatır.", "Select a file in File Explorer and press Space: images, video, audio, PDFs and text appear without opening them. Arrow keys move to the next file; Space or Esc closes."),
                Switch(Cfg.quickLook, on => { Cfg.quickLook = on; dock.SaveSettings(); })));
            Section(L.T("Kontrol Merkezi", "Control Center"));
            Group(Row(L.T("Menü çubuğunda Kontrol Merkezi", "Control Center in the menu bar"), L.T("Wi-Fi, Bluetooth, koyu mod, odak, parlaklık, ses ve çalan medya. Kapalıyken düğme Windows Hızlı Ayarlar'ı açar.", "Wi-Fi, Bluetooth, dark mode, focus, brightness, sound and media. When off, the button opens Windows Quick Settings."),
                Switch(Cfg.controlCenter, on => { Cfg.controlCenter = on; dock.SaveSettings(); })),
                Row(L.T("Ses ve parlaklık göstergesi", "Volume and brightness HUD"), L.T("Ses tuşlarına basınca ya da ses veya parlaklık değişince sağ üstte küçük bir gösterge çıkar; Windows'unki çıkmaz. Ses tuşları %5 adımla, Shift ile %1 adımla değişir.", "When you press the volume keys or the volume or brightness changes, a small indicator appears at the top right instead of Windows' one. Volume keys step by 5%, or 1% with Shift."),
                    Switch(Cfg.systemHud, on => { Cfg.systemHud = on; dock.SaveSettings(); })),
                Row(L.T("Uygulama başına ses", "Per-app volume"), L.T("Ses kaydırıcısının altında ses çıkaran her uygulamanın kendi kaydırıcısı olur", "Each app that plays sound gets its own slider under the volume slider"),
                    Switch(Cfg.appVolumes, on => { Cfg.appVolumes = on; dock.SaveSettings(); })));
            Section(L.T("Hatırlatıcılar", "Reminders"));
            var rem = new List<FrameworkElement>();
            rem.Add(Row(L.T("Spotlight'tan kur", "Set from Spotlight"), L.T("Spotlight'a \"hatırlat 15:30 toplantı\", \"hatırlat 10 dk çay\" ya da \"hatırlat yarın 9:00 spor\" yaz. Zamanı gelince sesli bir bildirim çıkar.", "Type \"remind 3:30pm meeting\", \"remind 10 min tea\" or \"remind tomorrow 9:00 gym\" in Spotlight. A notice with a sound appears on time."), new Border()));
            foreach (var r in Reminders.All)
            {
                string id = r.id;
                rem.Add(Row(r.text, Reminders.Describe(r.when), Button(L.T("Sil", "Delete"), () => { Reminders.Remove(id); ShowPage("tools"); })));
            }
            Group(rem.ToArray());
            Section(L.T("Ekran koruyucu", "Screen saver"));
            Group(
                Row(L.T("Bilgisayar kullanılmayınca", "When the computer is idle"), L.T("Büyük saat ve yavaşça yakınlaşan duvar kâğıdı. Tam ekran bir uygulama ya da ses/video çalarken açılmaz; fare ya da klavye kapatır.", "A big clock over a slowly zooming wallpaper. It doesn't start while a full-screen app or audio/video is playing; the mouse or keyboard closes it."),
                    Segmented(new[] { L.T("Kapalı", "Off"), L.T("2 dk", "2 min"), L.T("5 dk", "5 min"), L.T("10 dk", "10 min"), L.T("30 dk", "30 min") }, new[] { "0", "2", "5", "10", "30" }, Cfg.screensaverMinutes.ToString(), k => { Cfg.screensaverMinutes = int.Parse(k); dock.SaveSettings(); })),
                Row(L.T("Kapanınca ekranı kilitle", "Lock the screen when it closes"), null, Switch(Cfg.screensaverLock, on => { Cfg.screensaverLock = on; dock.SaveSettings(); })),
                Row(L.T("Şimdi göster", "Show now"), null, Button(L.T("Başlat", "Start"), () => { WindowState = WindowState.Minimized; dock.ShowScreensaver(); })));
            Section(L.T("Pil", "Battery"));
            Group(Row(L.T("Pil uyarıları", "Battery alerts"), L.T("Pil %20 ve %10'a düşünce, şarj olurken de dolunca küçük bir bildirim gelir. Pili olmayan bilgisayarlarda bir şey yapmaz.", "A small notice when the battery drops to 20% and 10%, and when it is full while charging. Does nothing on computers without a battery."),
                Switch(Cfg.batteryAlerts, on => { Cfg.batteryAlerts = on; dock.SaveSettings(); })));
            Section(L.T("Pano geçmişi", "Clipboard history"));
            Group(Row(L.T("Pano geçmişi  (Ctrl+Alt+V)", "Clipboard history  (Ctrl+Alt+V)"), L.T("Son 60 kopyalanan metin, görsel ve dosya. Enter yapıştırır, Ctrl+1…9 hızlı seçer, Delete siler. Geçmiş yalnızca bellekte tutulur; parola yöneticilerinin kopyaladıkları kaydedilmez.", "Your last 60 copied texts, images and files. Enter pastes, Ctrl+1…9 picks quickly, Delete removes. History lives only in memory; password manager copies are skipped."),
                Switch(Cfg.clipboardHistory, on => dock.SetClipboardHistory(on))));
            Section(L.T("Odak zamanlayıcısı", "Focus timer"));
            Group(
                Row(L.T("Menü çubuğunda göster", "Show in the menu bar"), L.T("Süre menü çubuğunda geri sayar; bitince ses ve bildirim gelir", "The time counts down in the menu bar; a sound and a notice appear when it ends"),
                    Switch(Cfg.menuFocus, on => { Cfg.menuFocus = on; dock.SaveSettings(); })),
                Row(L.T("Odak süresi", "Focus length"), null,
                    Segmented(new[] { L.T("15 dk", "15 min"), L.T("25 dk", "25 min"), L.T("45 dk", "45 min"), L.T("60 dk", "60 min") }, new[] { "15", "25", "45", "60" }, Cfg.focusMinutes.ToString(), k => { Cfg.focusMinutes = int.Parse(k); dock.SaveSettings(); })));
            Section(L.T("Odak karartma", "Focus dimming"));
            Group(
                Row(L.T("Odak karartma  (Ctrl+Alt+Shift+F)", "Focus dimming  (Ctrl+Alt+Shift+F)"), L.T("Öndeki pencere dışındaki her şey kararır. Karartılmış bir pencereye tıklayınca o öne gelir.", "Everything except the front window is dimmed. Click a dimmed window to bring it forward."),
                    Switch(Cfg.focusDim, on => dock.SetFocusDim(on))),
                Row(L.T("Arkayı bulanıklaştır", "Blur the background"), null, Switch(Cfg.focusDimBlur, on => dock.SetFocusDimBlur(on))),
                Row(L.T("Odak zamanlayıcısıyla birlikte", "With the focus timer"), L.T("Odak oturumu sürerken kendiliğinden açılır, molada kapanır", "Turns on by itself during a focus session and off during breaks"),
                    Switch(Cfg.focusDimWithTimer, on => { Cfg.focusDimWithTimer = on; dock.SaveSettings(); })),
                Row(L.T("Kısayolu kullan", "Use the shortcut"), null, Switch(Cfg.focusDimHotkey, on => dock.SetDimHotkey(on))));
            Section(L.T("Ekran görüntüsü", "Screenshots"));
            Group(
                Row(L.T("Kısayolları kullan", "Use shortcuts"), L.T("Ctrl+Alt+Shift+3 tüm ekran, +4 bölge (Boşluk: pencere), +5 araç çubuğu", "Ctrl+Alt+Shift+3 entire screen, +4 region (Space: window), +5 toolbar"),
                    Switch(Cfg.screenshotHotkeys, on => dock.SetScreenshotHotkeys(on))),
                Row(L.T("Kayıt yeri", "Save to"), (Cfg.screenshotDest ?? "folder") == "folder" ? Screenshots.Folder(Cfg) : null,
                    Segmented(new[] { L.T("Resimler", "Pictures"), L.T("Masaüstü", "Desktop"), L.T("Sadece pano", "Clipboard only") }, new[] { "folder", "desktop", "clipboard" }, Cfg.screenshotDest ?? "folder", k => { Cfg.screenshotDest = k; dock.SaveSettings(); ShowPage("tools"); })),
                Row(L.T("Panoya da kopyala", "Also copy to clipboard"), null, Switch(Cfg.screenshotClipboard, on => { Cfg.screenshotClipboard = on; dock.SaveSettings(); })),
                Row(L.T("Ekran görüntüsü al", "Take a screenshot"), null, Button(L.T("Araç çubuğu", "Toolbar"), () => { WindowState = WindowState.Minimized; dock.StartScreenshot("menu"); })));
            Section(L.T("Kısayollar"));
            Group(
                Row("Spotlight", null, Keys(sk.Split('+').Select(x => x == "alt" ? "Alt" : x == "ctrl" ? "Ctrl" : x == "shift" ? "Shift" : "Space").ToArray())),
                Row(L.T("Görev Kontrolü", "Mission Control"), null, Keys("Ctrl", "Alt", "Shift", "↑")),
                Row(L.T("Pano geçmişi", "Clipboard history"), null, Keys("Ctrl", "Alt", "V")),
                Row(L.T("Sahne Yöneticisi", "Stage Manager"), null, Keys("Ctrl", "Alt", "Shift", "S")),
                Row(L.T("Her zaman üstte", "Always on top"), null, Keys("Ctrl", "Alt", "Shift", "T")),
                Row(L.T("Ekran görüntüsü: tüm ekran · bölge · araç çubuğu", "Screenshot: screen · region · toolbar"), null, Keys("Ctrl", "Alt", "Shift", "3 / 4 / 5")));
        }

        // Açılır seçim: düğmeye tıklayınca Frost menüsü açılır
        FrameworkElement Choice(string[] labels, string[] keys, string current, Action<string> picked)
        {
            int i = Array.IndexOf(keys, current); if (i < 0) i = 0;
            var t = new TextBlock { Text = labels[i], FontSize = 13, FontFamily = UiFont, Foreground = fg, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(t);
            sp.Children.Add(new TextBlock { Text = "\uE70D", FontFamily = IconFont, FontSize = 10, Foreground = fg2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 1, 0, 0) });
            var b = new Border { Child = sp, Background = btnBg, BorderBrush = groupBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 4, 10, 5), Cursor = Cursors.Hand };
            b.MouseEnter += (s, e) => b.Background = btnHover;
            b.MouseLeave += (s, e) => b.Background = btnBg;
            b.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                var res = dock.MenuRes;
                var cm = new ContextMenu { Style = (Style)res["DockMenu"], Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, PlacementTarget = b };
                for (int k = 0; k < labels.Length; k++)
                {
                    int idx = k;
                    var mi = new MenuItem { Header = (keys[k] == current ? "✓  " : "     ") + labels[k], Style = (Style)res["DockMenuItem"] };
                    mi.Click += (s2, e2) => { current = keys[idx]; t.Text = labels[idx]; picked(keys[idx]); };
                    cm.Items.Add(mi);
                }
                cm.IsOpen = true;
            };
            return b;
        }

        static void OpenFile(string path)
        {
            try { Process.Start("notepad.exe", "\"" + path + "\""); } catch { }
        }

        // ---------------------------------------------------------- yapı taşları
        void Section(string title)
        {
            content.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, Foreground = fg, Margin = new Thickness(4, 14, 0, 8) });
        }

        void Group(params FrameworkElement[] rows)
        {
            var sp = new StackPanel();
            for (int i = 0; i < rows.Length; i++)
            {
                if (i > 0) sp.Children.Add(new Border { Height = 1, Background = sepBrush, Margin = new Thickness(14, 0, 0, 0) });
                sp.Children.Add(rows[i]);
            }
            content.Children.Add(new Border { Child = sp, Background = groupBg, BorderBrush = groupBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 6) });
        }

        FrameworkElement Row(string title, string subtitle, FrameworkElement control)
        {
            var g = new Grid { Margin = new Thickness(14, 10, 14, 10), MinHeight = 30 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            texts.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontFamily = UiFont, Foreground = fg, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(subtitle))
                texts.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, FontFamily = UiFont, Foreground = fg2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            g.Children.Add(texts);
            control.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            return g;
        }

        FrameworkElement Switch(bool on, Action<bool> changed)
        {
            var knob = new Ellipse { Width = 20, Height = 20, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0), Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.25 } };
            var tt = new TranslateTransform(on ? 16 : 0, 0);
            knob.RenderTransform = tt;
            var grid = new Grid();
            grid.Children.Add(knob);
            var track = new Border { Width = 40, Height = 24, CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Child = grid };
            bool state = on;
            track.Background = state ? accent : offBrush;
            track.MouseLeftButtonUp += (s, e) =>
            {
                state = !state;
                track.Background = state ? accent : offBrush;
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(state ? 16 : 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                try { changed(state); } catch (Exception ex) { DockWindow.Log("Ayar uygulanamadı: " + ex.Message); }
            };
            return track;
        }

        FrameworkElement Segmented(string[] labels, string[] keys, string current, Action<string> picked)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var items = new List<Border>();
            for (int i = 0; i < labels.Length; i++)
            {
                string key = keys[i];
                var b = new Border
                {
                    CornerRadius = new CornerRadius(6), Padding = new Thickness(11, 4, 11, 5), Cursor = Cursors.Hand, Tag = key,
                    Child = new TextBlock { Text = labels[i], FontSize = 12.5, FontFamily = UiFont, Foreground = fg }
                };
                items.Add(b);
                sp.Children.Add(b);
                b.MouseLeftButtonUp += (s, e) =>
                {
                    foreach (var x in items) Paint(x, x == b);
                    try { picked(key); } catch (Exception ex) { DockWindow.Log("Ayar uygulanamadı: " + ex.Message); }
                };
            }
            foreach (var x in items) Paint(x, (string)x.Tag == current);
            return new Border { Background = segBg, CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = sp };
        }

        void Paint(Border b, bool selected)
        {
            b.Background = selected ? segSel : Brushes.Transparent;
            b.Effect = selected ? new DropShadowEffect { BlurRadius = 3, ShadowDepth = 0.5, Direction = 270, Opacity = 0.18 } : null;
        }

        FrameworkElement Button(string text, Action click)
        {
            var b = new Border
            {
                Background = btnBg, BorderBrush = groupBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14, 5, 14, 6), Cursor = click != null ? Cursors.Hand : Cursors.Arrow, Opacity = click != null ? 1 : 0.45,
                Child = new TextBlock { Text = text, FontSize = 13, FontFamily = UiFont, Foreground = fg }
            };
            if (click != null)
            {
                b.MouseEnter += (s, e) => b.Background = btnHover;
                b.MouseLeave += (s, e) => b.Background = btnBg;
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; try { click(); } catch (Exception ex) { DockWindow.Log("Ayar düğmesi hatası: " + ex.Message); } };
            }
            return b;
        }

        const string SliderXaml = @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
 <Grid Height='24' Background='Transparent'>
  <Track x:Name='PART_Track'>
   <Track.DecreaseRepeatButton>
    <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
     <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'><Border Height='4' CornerRadius='2' Background='{ACC}' VerticalAlignment='Center'/></Grid></ControlTemplate></RepeatButton.Template>
    </RepeatButton>
   </Track.DecreaseRepeatButton>
   <Track.IncreaseRepeatButton>
    <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
     <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'><Border Height='4' CornerRadius='2' Background='{TRK}' VerticalAlignment='Center'/></Grid></ControlTemplate></RepeatButton.Template>
    </RepeatButton>
   </Track.IncreaseRepeatButton>
   <Track.Thumb>
    <Thumb Width='20' Height='20' Focusable='False'>
     <Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='White' Stroke='#22000000' StrokeThickness='0.5'><Ellipse.Effect><DropShadowEffect BlurRadius='4' ShadowDepth='1' Direction='270' Opacity='0.3'/></Ellipse.Effect></Ellipse></ControlTemplate></Thumb.Template>
    </Thumb>
   </Track.Thumb>
  </Track>
 </Grid>
</ControlTemplate>";

        FrameworkElement SliderRow(string title, string subtitle, double min, double max, double value, Action<double> changed)
        {
            return SliderRow(title, subtitle, min, max, value, 1, v => (int)v + " px", changed);
        }

        FrameworkElement SliderRow(string title, string subtitle, double min, double max, double value, double step, Func<double, string> format, Action<double> changed)
        {
            var valueText = new TextBlock { Text = format(value), FontSize = 12.5, FontFamily = UiFont, Foreground = fg2, Width = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider
            {
                Minimum = min, Maximum = max, Value = value, Width = 240, IsMoveToPointEnabled = true, SmallChange = step, LargeChange = step * 4,
                IsSnapToTickEnabled = true, TickFrequency = step, VerticalAlignment = VerticalAlignment.Center,
                Template = (ControlTemplate)XamlReader.Parse(SliderXaml.Replace("{ACC}", ((SolidColorBrush)accent).Color.ToString()).Replace("{TRK}", ((SolidColorBrush)offBrush).Color.ToString()))
            };
            slider.ValueChanged += (s, e) => { valueText.Text = format(e.NewValue); changed(e.NewValue); };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(slider);
            sp.Children.Add(valueText);
            return Row(title, subtitle, sp);
        }
    }
}

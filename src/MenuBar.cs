// Frost üst menü çubuğu: logo menüsü, etkin uygulama, Pencere menüsü, saat ve durum simgeleri
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

    static class MB
    {
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] public static extern int GetKeyboardLayoutList(int n, IntPtr[] list);
        [DllImport("user32.dll")] public static extern int SetWindowCompositionAttribute(IntPtr h, ref WindowCompositionAttributeData d);
        [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
        [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);

        // Windows derleme numarası (manifest olmadan OSVersion 6.2 döner, bu yüzden kayıt defterinden)
        static int build = -1;
        public static int WindowsBuild
        {
            get
            {
                if (build < 0)
                {
                    build = 0;
                    try { var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"); if (k != null) int.TryParse(Convert.ToString(k.GetValue("CurrentBuild")), out build); } catch { }
                }
                return build;
            }
        }
        public static bool IsWindows11 { get { return WindowsBuild >= 22000; } }

        // Cam efekti: auto | acrylic | blur | solid. Windows 10'da akrilik, yüksek yenileme hızlı (oyuncu)
        // farelerle fare ve pencere hareketlerini çok yavaşlatır; "auto" orada sade bulanıklık kullanır.
        public static string GlassMode = "auto";
        public static int EffectiveAccent
        {
            get
            {
                switch (GlassMode)
                {
                    case "acrylic": return 4;
                    case "blur": return 3;
                    case "solid": return 2;
                    default: return IsWindows11 ? 4 : 3;
                }
            }
        }

        // Windows'un akrilik (buzlu cam) bulanıklığını pencereye uygular. tint: AABBGGRR
        public static void ApplyAcrylic(IntPtr hwnd, bool dark, int tint)
        {
            if (hwnd == IntPtr.Zero) return;
            int state = EffectiveAccent;
            if (state == 2)   // bulanıklık yok: yarı saydam ton yerine neredeyse opak renk
            {
                uint a = (uint)tint >> 24; if (a < 0xEE) a = 0xEE;
                tint = (int)((a << 24) | ((uint)tint & 0xFFFFFF));
            }
            // ACCENT_ENABLE_ACRYLICBLURBEHIND (4) / ACCENT_ENABLE_BLURBEHIND (3) / ACCENT_ENABLE_TRANSPARENTGRADIENT (2)
            var acc = new AccentPolicy { AccentState = state, AccentFlags = 2, GradientColor = tint };
            int size = Marshal.SizeOf(typeof(AccentPolicy));
            IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(acc, p, false);
                var data = new WindowCompositionAttributeData { Attribute = 19, Data = p, SizeOfData = size };   // WCA_ACCENT_POLICY
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally { Marshal.FreeHGlobal(p); }
            int darkMode = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref darkMode, 4);   // DWMWA_USE_IMMERSIVE_DARK_MODE
        }

        // Sağ alt köşe masaüstü önizlemesinde (Aero Peek) pencere saydamlaşmasın
        public static void ExcludeFromPeek(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            int on = 1; DwmSetWindowAttribute(hwnd, 12, ref on, 4);   // DWMWA_EXCLUDED_FROM_PEEK
        }

        public static void DisableAccent(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            var acc = new AccentPolicy { AccentState = 0 };
            int size = Marshal.SizeOf(typeof(AccentPolicy));
            IntPtr p = Marshal.AllocHGlobal(size);
            try { Marshal.StructureToPtr(acc, p, false); var data = new WindowCompositionAttributeData { Attribute = 19, Data = p, SizeOfData = size }; SetWindowCompositionAttribute(hwnd, ref data); }
            finally { Marshal.FreeHGlobal(p); }
        }

        // Normal (katmansız) WPF penceresini cam efektine hazırlar: saydam arka plan, kenarlıksız, köşesiz
        public static void PrepareGlass(HwndSource src) { PrepareGlass(src, true); }

        public static void PrepareGlass(HwndSource src, bool extendFrame)
        {
            IntPtr h = src.Handle;
            if (src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
            if (extendFrame)
            {
                var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(h, ref m);
            }
            int corner = 1; DwmSetWindowAttribute(h, 33, ref corner, 4);                         // köşeleri Windows yuvarlatmasın
            int border = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(h, 34, ref border, 4);   // kenarlık çizme
        }
    }

    // Dock zemininin arkasında duran, yuvarlak köşeli buzlu cam penceresi
    public class GlassWindow : Window
    {
        IntPtr hwnd;
        int lx = int.MinValue, ly, lw, lh, lr;
        double dpi = 1;
        Border shape;
        public IntPtr Handle { get { return hwnd; } }

        public GlassWindow()
        {
            Title = "Frost Cam";
            // Katmanlı (saydam) pencere: bulanıklık yalnızca çizilen yuvarlak şeklin altında oluşur, köşeler yumuşak kalır
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            Left = -100; Top = -100; Width = 1; Height = 1;
            shape = new Border { Background = Brushes.Transparent };
            Content = shape;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000 | 0x20);   // araç penceresi, odak almaz, fare tıklamaları içinden geçer
                var src = HwndSource.FromHwnd(hwnd);
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                MB.PrepareGlass(src, false);
                int round = 2; MB.DwmSetWindowAttribute(hwnd, 33, ref round, 4);   // DWMWCP_ROUND: Windows 11 yumuşak köşe yuvarlatması
                MB.ExcludeFromPeek(hwnd);
                src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x21) { handled = true; return (IntPtr)3; }      // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                    if (msg == 0x84) { handled = true; return (IntPtr)(-1); }   // WM_NCHITTEST -> HTTRANSPARENT
                    return IntPtr.Zero;
                });
            };
        }

        public void SetTheme(bool dark)
        {
            MB.ApplyAcrylic(hwnd, dark, Accent.MixTint(dark ? unchecked((int)0x60232020) : unchecked((int)0x2EF7F5F5), dark, 0.10));
        }

        // Fiziksel piksel cinsinden konum/boyut; köşe yarıçapı için pencere bölgesi (region) kullanılır
        public void SetBounds(int x, int y, int w, int h, int radius)
        {
            if (hwnd == IntPtr.Zero || w <= 2 || h <= 2) return;
            if (x == lx && y == ly && w == lw && h == lh && radius == lr) return;
            if (radius != lr) shape.CornerRadius = new CornerRadius(radius / dpi);
            lx = x; ly = y; lw = w; lh = h; lr = radius;
            N.SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, 0x0004 | 0x0010);   // SWP_NOZORDER | SWP_NOACTIVATE
        }
    }

    [StructLayout(LayoutKind.Sequential)] public struct AccentPolicy { public int AccentState, AccentFlags, GradientColor, AnimationId; }
    [StructLayout(LayoutKind.Sequential)] public struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }
    [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int Left, Right, Top, Bottom; }

    // ---- Windows ses (Core Audio) arayüzleri: ses seviyesini okumak için
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr p);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr p);
        [PreserveSig] int GetChannelCount(out uint c);
        [PreserveSig] int SetMasterVolumeLevel(float l, ref Guid g);
        [PreserveSig] int SetMasterVolumeLevelScalar(float l, ref Guid g);
        [PreserveSig] int GetMasterVolumeLevel(out float l);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float l);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float l, ref Guid g);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float l, ref Guid g);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float l);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float l);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    public class MenuBarWindow : Window
    {
        const double H = 30;
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static CultureInfo Tr { get { return L.Culture; } }

        readonly DockWindow dock;
        IntPtr hwnd; double dpi = 1;
        RECT mon;            // bulunduğu ekran (fiziksel piksel)
        readonly bool primary;
        double MonTop { get { return mon.Top / dpi; } }
        // Ada görünümü: ekranın ortasında, üstten biraz aşağıda duran siyah hap (Dynamic Island benzeri)
        const double Gap = 6;
        bool Island { get { return dock.Config.menuBarStyle != "bar"; } }
        double ShownTop { get { return Island ? MonTop + Gap : MonTop; } }
        double Reserve { get { return Island ? H + Gap + 4 : H; } }   // üstte ayrılan alan (WPF birimi)
        public bool IsPrimary { get { return primary; } }
        Grid rootGrid; Border bar;
        bool AutoHideAlways { get { return dock.Config.menuBarAutoHide; } }
        bool WantHidden { get { return fsActive || AutoHideAlways; } }
        StackPanel left, right;
        TextBlock focusGlyph, focusText; Border focusItem;
        TextBlock appText, clockText, langText, volGlyph, netGlyph, batGlyph, batText;
        FrameworkElement netItem, volItem, trayItem, eventItem;
        TextBlock eventText, eventGlyph;
        Border langItem, batItem, statsItem;
        TextBlock statsText;
        readonly SysStats stats = new SysStats();
        Brush fgBrush, hoverBg, activeBg;
        DispatcherTimer clockTimer, edgeTimer;
        WinInfo activeApp; IntPtr activeHwnd;
        bool shownState = true, fsActive, peek, menuOpen, abRegistered;
        DateTime lastOver = DateTime.MinValue, volAt = DateTime.MinValue, edgeSince = DateTime.MinValue;
        int edgeX;
        uint abMsg, tbCreatedMsg;
        IAudioEndpointVolume vol;
        int tick, watchCount;

        public MenuBarWindow(DockWindow d, RECT monitor, bool isPrimary)
        {
            dock = d; mon = monitor; primary = isPrimary;
            dpi = d.Dpi > 0 ? d.Dpi : 1;
            Title = "Frost Menü Çubuğu";
            // Katmanlı (AllowsTransparency) pencere yerine normal pencere: Windows'un akrilik bulanıklığı ancak böyle çalışır
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            Top = AutoHideAlways ? MonTop - H - 2 : ShownTop; Height = H;
            if (Island) { AllowsTransparency = true; SizeToContent = SizeToContent.Width; Left = (mon.Left + (mon.Right - mon.Left) / 2) / dpi - 300; SizeChanged += (s, e) => FitIsland(); Loaded += (s, e) => FitIsland(); ContentRendered += (s, e) => FitIsland(); }
            else { Left = mon.Left / dpi; Width = (mon.Right - mon.Left) / dpi; }
            shownState = !AutoHideAlways;

            rootGrid = new Grid { Background = Brushes.Transparent };
            TextOptions.SetTextFormattingMode(rootGrid, TextFormattingMode.Display);
            rootGrid.MouseRightButtonUp += (s, e) => { e.Handled = true; BarMenu(); };
            bar = new Border { Height = H, VerticalAlignment = VerticalAlignment.Top, BorderThickness = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent };
            var dp = new DockPanel { LastChildFill = false, Margin = Island ? new Thickness(12, 0, 12, 0) : new Thickness(10, 0, 10, 0) };
            left = new StackPanel { Orientation = Orientation.Horizontal };
            right = new StackPanel { Orientation = Orientation.Horizontal };
            if (Island)   // ada: kendi çizdiğimiz yuvarlak siyah zemin (saydam pencere; akrilik gerekmez, ada zaten opak)
            {
                bar.BorderThickness = new Thickness(0); bar.CornerRadius = new CornerRadius(H / 2);
                bar.Background = B("#FA050505");
                left.Margin = new Thickness(0, 0, 36, 0);
                islandDp = dp;
            }
            DockPanel.SetDock(left, Dock.Left);
            DockPanel.SetDock(right, Dock.Right);
            dp.Children.Add(left);
            dp.Children.Add(right);
            bar.Child = dp;
            rootGrid.Children.Add(bar);
            Content = rootGrid;

            ApplyTheme();
            SourceInitialized += OnSourceInit;
            clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            clockTimer.Tick += (s, e) => Refresh();
            clockTimer.Start();
            if (!netHooked)   // durağan: menü çubuğu yeniden kurulsa da bir kez bağlanır
            {
                netHooked = true;
                NetworkChange.NetworkAddressChanged += (s, e) => netDirty = true;
                NetworkChange.NetworkAvailabilityChanged += (s, e) => netDirty = true;
            }
            edgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            edgeTimer.Tick += (s, e) => EdgeTick();
        }

        // ---------------------------------------------------------- görünüm
        static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        // Menü çubuğu, arkasındaki duvar kâğıdına göre açık ya da koyu olur (macOS gibi); kapalıysa sistem temasına uyar
        bool BarDark { get { if (Island) return true; var t = Accent.TopDark; return dock.Config.menuBarWallpaper && t.HasValue ? t.Value : dock.IsDark; } }
        bool appliedDark;
        public bool NeedsTheme { get { return appliedDark != BarDark; } }

        public void ApplyTheme()
        {
            bool dark = BarDark; appliedDark = dark;
            bar.BorderBrush = B(dark ? "#26FFFFFF" : "#14000000");
            ApplyBlur();
            fgBrush = B(dark ? "#FFF2F2F2" : "#FF1D1D1F");
            hoverBg = B(dark ? "#24FFFFFF" : "#17000000");
            activeBg = B(dark ? "#40FFFFFF" : "#29000000");
            BuildItems();
            Refresh();
        }

        // Windows'un akrilik (buzlu cam) bulanıklığı + temaya göre renk tonu
        void ApplyBlur()
        {
            if (hwnd == IntPtr.Zero) return;
            bool dark = BarDark;
            // renk biçimi AABBGGRR
            if (Island) return;   // ada kendi zeminini çizer
            MB.ApplyAcrylic(hwnd, dark, Accent.MixTint(dark ? unchecked((int)0x8C1E1C1C) : unchecked((int)0x66F6F3F3), dark, 0.08));
        }

        // Adayı ekranın ortasına al. Genişlik içerikle büyür; küçük oynamalarda (saniyelik CPU/ağ değerleri)
        // daralmaz ki ada her saniye titremesin, ancak belirgin daralmada (ör. uygulama adı kısaldı) küçülür.
        DockPanel islandDp;
        void FitIsland()
        {
            if (!Island || islandDp == null || ActualWidth <= 0) return;
            double natural = Math.Ceiling(islandDp.DesiredSize.Width);
            if (natural > rootGrid.MinWidth || natural < rootGrid.MinWidth - 48) rootGrid.MinWidth = natural;
            double l = Math.Round((mon.Left + (mon.Right - mon.Left) / 2.0) / dpi - ActualWidth / 2);
            if (Math.Abs(Left - l) > 0.5) Left = l;
        }

        TextBlock Text(string s, bool bold)
        {
            return new TextBlock { Text = s, FontFamily = UiFont, FontSize = 13.5, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = fgBrush, VerticalAlignment = VerticalAlignment.Center };
        }

        TextBlock Glyph(string g, double size)
        {
            return new TextBlock { Text = g, FontFamily = IconFont, FontSize = size, Foreground = fgBrush, VerticalAlignment = VerticalAlignment.Center };
        }

        Border Item(UIElement child, Action<Border> click, Action<int> wheel)
        {
            var b = new Border { Child = child, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(1, 3, 1, 3), CornerRadius = new CornerRadius(5), Background = Brushes.Transparent };
            b.MouseEnter += (s, e) => { if (!"open".Equals(b.Tag)) b.Background = hoverBg; };
            b.MouseLeave += (s, e) => { if (!"open".Equals(b.Tag)) b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (click != null) click(b); };
            if (wheel != null) b.MouseWheel += (s, e) => { e.Handled = true; wheel(e.Delta); };
            return b;
        }

        UIElement Logo()
        {
            // nötr bir logo: yuvarlatılmış 2x2 kare
            var c = new Canvas { Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 4; i++)
            {
                var r = new Rectangle { Width = 5.5, Height = 5.5, RadiusX = 1.6, RadiusY = 1.6, Fill = fgBrush };
                Canvas.SetLeft(r, (i % 2) * 7.5); Canvas.SetTop(r, (i / 2) * 7.5);
                c.Children.Add(r);
            }
            return c;
        }

        void BuildItems()
        {
            left.Children.Clear();
            right.Children.Clear();

            left.Children.Add(Item(Logo(), LogoMenu, null));
            appText = Text(appText != null ? appText.Text : L.T("Dosya Gezgini"), true);
            left.Children.Add(Item(appText, AppMenu, null));
            left.Children.Add(Item(Text(L.T("Pencere"), false), WindowMenu, null));

            statsText = Text("", false); statsText.FontSize = 12;
            statsItem = Item(statsText, b => { try { System.Diagnostics.Process.Start("taskmgr.exe"); } catch { } }, null);       // sistem göstergeleri: tık Görev Yöneticisi
            statsItem.Visibility = Visibility.Collapsed;
            right.Children.Add(statsItem);

            trayItem = Item(Glyph("", 15), b => dock.ToggleTray(b.PointToScreen(new Point(0, 0)).X / dpi - 8), null);   // sistem tepsisi: Frost paneli (kapalıysa Windows görev çubuğu)
            if (!primary) trayItem.Visibility = Visibility.Collapsed;   // sistem tepsisi tek: ana ekrandaki çubukta
            right.Children.Add(trayItem);
            langText = Text("TR", false); langText.FontSize = 12.5; langText.FontWeight = FontWeights.SemiBold;
            langItem = Item(langText, b => DockWindow.SendCombo(0x5B, 0x20), null);                               // Win+Space
            right.Children.Add(langItem);
            batGlyph = Glyph("", 16); batText = Text("", false); batText.Margin = new Thickness(5, 0, 0, 0); batText.FontSize = 12.5;
            var bp = new StackPanel { Orientation = Orientation.Horizontal };
            bp.Children.Add(batText); bp.Children.Add(new Border { Width = 5 }); bp.Children.Add(batGlyph);
            batItem = Item(bp, b => Run("ms-settings:batterysaver"), null);
            right.Children.Add(batItem);
            netGlyph = Glyph("", 15);
            netItem = Item(netGlyph, b => Run("ms-availablenetworks:"), null);
            right.Children.Add(netItem);
            volGlyph = Glyph("", 15);
            volItem = Item(volGlyph, b => DockWindow.SendCombo(0x5B, 0x41), delta =>                     // tık: Hızlı Ayarlar, tekerlek: ses
            {
                DockWindow.SendCombo((byte)(delta > 0 ? 0xAF : 0xAE));
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(UpdateVolume));
            });
            right.Children.Add(volItem);
            ApplyStatusIcons();
            right.Children.Add(Item(Glyph("", 14.5), b => { if (dock.Config.spotlight) dock.ToggleSpotlight(); else dock.ToggleLaunchpad(); }, null));                    // arama
            focusGlyph = Glyph("", 14.5); focusText = Text("", false); focusText.FontSize = 12.5; focusText.Margin = new Thickness(5, 0, 0, 0);
            var fp = new StackPanel { Orientation = Orientation.Horizontal }; fp.Children.Add(focusGlyph); fp.Children.Add(focusText);
            focusItem = Item(fp, FocusMenu, null);
            focusItem.Visibility = dock.Config.menuFocus ? Visibility.Visible : Visibility.Collapsed;
            right.Children.Add(focusItem);
            right.Children.Add(Item(Glyph("", 15), b => { if (dock.Config.controlCenter) dock.ToggleControlCenter(); else DockWindow.SendCombo(0x5B, 0x41); }, null));           // Hızlı Ayarlar (Win+A)
            eventGlyph = Glyph("\uE787", 13);
            eventText = Text("", false); eventText.FontSize = 12.5; eventText.MaxWidth = 280; eventText.Margin = new Thickness(6, 0, 0, 0);
            var evp = new StackPanel { Orientation = Orientation.Horizontal }; evp.Children.Add(eventGlyph); evp.Children.Add(eventText);
            eventItem = Item(evp, b => { if (dock.Config.calendarPanel) dock.ToggleCalendar(); else DockWindow.SendCombo(0x5B, 0x4E); }, null);   // sıradaki etkinlik: tık takvim
            eventItem.Visibility = Visibility.Collapsed;
            right.Children.Add(eventItem);
            clockText = Text("", false);
            right.Children.Add(Item(clockText, b => { if (dock.Config.calendarPanel) dock.ToggleCalendar(); else DockWindow.SendCombo(0x5B, 0x4E); }, null));                     // Bildirimler ve takvim (Win+N)
        }

        // ---------------------------------------------------------- durum bilgileri
        // Wi-Fi ve ses simgeleri isteğe bağlı: ikisi de Kontrol Merkezi'nde var (macOS'taki gibi)
        public void ApplyStatusIcons()
        {
            if (netItem != null) netItem.Visibility = dock.Config.menuWifi ? Visibility.Visible : Visibility.Collapsed;
            if (volItem != null) volItem.Visibility = dock.Config.menuSound ? Visibility.Visible : Visibility.Collapsed;
        }

        // Sıradaki takvim etkinliği: "14:00  Toplantı", bir saatten az kalınca "Toplantı · 25 dk sonra", sürerken "· şimdi"
        static readonly Brush SoonBrush = B("#FFFF453A");
        void UpdateEvent()
        {
            if (eventItem == null) return;
            string t = dock.Config.menuEvent ? CalendarEvents.MenuText(CalendarEvents.Next()) : null;
            if (t == null) { eventItem.Visibility = Visibility.Collapsed; return; }
            eventItem.Visibility = Visibility.Visible;
            if (eventText.Text != t) eventText.Text = t;
            var nx = CalendarEvents.Next();
            bool soon = nx != null && (nx.start - DateTime.Now).TotalMinutes <= 15;
            Brush want = soon ? SoonBrush : fgBrush;
            if (eventGlyph.Foreground != want) eventGlyph.Foreground = want;   // her saniye yeni fırça vermek menü çubuğunu yeniden çizdirir
        }

        void Refresh()
        {
            if (clockText == null) return;
            FitIsland();
            try
            {
                if (primary && trayItem != null && trayItem.IsVisible)
                {
                    var tl = trayItem.PointToScreen(new Point(0, 0));
                    TrayHost.Anchor = new Int32Rect((int)tl.X, (int)tl.Y, (int)(trayItem.ActualWidth * dpi), (int)(trayItem.ActualHeight * dpi));
                }
            }
            catch { }
            clockText.Text = DateTime.Now.ToString(dock.Config.clockSeconds ? "ddd d MMM   HH:mm:ss" : "ddd d MMM   HH:mm", Tr);
            if (batText != null) batText.Visibility = dock.Config.batteryPercent ? Visibility.Visible : Visibility.Collapsed;
            if (tick % 2 == 0) UpdateVolume();
            if (tick % 5 == 0) UpdateBattery();
            if (tick % 60 == 0 || netDirty) { netDirty = false; UpdateNetwork(); }   // ağ değişince hemen, yoksa dakikada bir
            if (tick % 2 == 0) UpdateStats();
            UpdateLang();
            UpdateFocus();
            UpdateEvent();
            tick++;
        }

        void UpdateFocus()
        {
            if (focusItem == null) return;
            var f = dock.FocusClock;
            bool run = f != null && f.Running;
            focusItem.Visibility = dock.Config.menuFocus || run ? Visibility.Visible : Visibility.Collapsed;
            focusText.Text = run ? f.Remaining : "";
            focusText.Visibility = run ? Visibility.Visible : Visibility.Collapsed;
            focusGlyph.Text = run && f.IsBreak ? "" : "";
        }

        void FocusMenu(Border b)
        {
            var f = dock.FocusClock; if (f == null) return;
            var cm = new ContextMenu { Style = (Style)dock.MenuRes["DockMenu"], Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, PlacementTarget = b };
            Action<string, Action> add = (t, a) => { var mi = new MenuItem { Header = t, Style = (Style)dock.MenuRes["DockMenuItem"], IsEnabled = a != null }; if (a != null) mi.Click += (s, e) => { a(); UpdateFocus(); }; cm.Items.Add(mi); };
            if (f.Running)
            {
                add((f.IsBreak ? L.T("Mola", "Break") : L.T("Odak", "Focus")) + " · " + f.Remaining, null);
                add(L.T("Zamanlayıcıyı Durdur", "Stop Timer"), f.Stop);
                cm.Items.Add(new Separator { Style = (Style)dock.MenuRes["DockSep"] });
            }
            foreach (int m in new[] { 15, 25, 45, 60 })
            {
                int mm = m;
                add(string.Format(L.T("{0} dakika odaklan", "Focus for {0} minutes"), m), () => { dock.Config.focusMinutes = mm; dock.SaveSettings(); f.Start(mm); });
            }
            add(L.T("5 dakika mola", "5 minute break"), () => f.Start(5, true));
            cm.Items.Add(new Separator { Style = (Style)dock.MenuRes["DockSep"] });
            add((dock.FocusDimOn ? "✓  " : "") + L.T("Odak Karartma", "Focus Dimming") + "   Ctrl+Alt+Shift+F", () => dock.ToggleFocusDim());
            cm.IsOpen = true;
        }

        void UpdateVolume()
        {
            try
            {
                if (vol == null || (DateTime.Now - volAt).TotalSeconds > 30)
                {
                    vol = null;
                    var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
                    IMMDevice dev;
                    if (en.GetDefaultAudioEndpoint(0, 1, out dev) == 0 && dev != null)
                    {
                        Guid iid = typeof(IAudioEndpointVolume).GUID;
                        object o;
                        if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) == 0) vol = (IAudioEndpointVolume)o;
                    }
                    volAt = DateTime.Now;
                }
                if (vol == null) { volGlyph.Text = ""; return; }
                float l; bool m;
                vol.GetMasterVolumeLevelScalar(out l);
                vol.GetMute(out m);
                volGlyph.Text = (m || l < 0.01f) ? "" : l < 0.34f ? "" : l < 0.67f ? "" : "";
            }
            catch { vol = null; }
        }

        static volatile bool netDirty;
        static bool netHooked;
        void UpdateNetwork()
        {
            try
            {
                var ups = NetworkInterface.GetAllNetworkInterfaces().Where(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                    n.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                    n.GetIPProperties().GatewayAddresses.Any(g => g.Address != null && !g.Address.ToString().StartsWith("0.0.0.0"))).ToList();
                bool wifi = ups.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
                bool other = ups.Any(n => n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211);
                netGlyph.Text = wifi ? "" : other ? "" : "";
                netGlyph.Opacity = (wifi || other) ? 1 : 0.35;
            }
            catch { }
        }

        void UpdateStats()
        {
            if (statsItem == null) return;
            var c = dock.Config;
            if (!c.menuCpu && !c.menuRam && !c.menuNet) { statsItem.Visibility = Visibility.Collapsed; return; }
            stats.Sample(c.menuNet);
            var parts = new List<string>();
            if (c.menuCpu && stats.Cpu >= 0) parts.Add("CPU " + SysStats.Pct(stats.Cpu));
            if (c.menuRam && stats.Ram >= 0) parts.Add(L.T("Bellek", "RAM") + " " + SysStats.Pct(stats.Ram));
            if (c.menuNet && stats.Down >= 0) parts.Add("↓ " + SysStats.Speed(stats.Down) + "  ↑ " + SysStats.Speed(stats.Up));
            statsText.Text = string.Join("    ", parts);
            statsItem.Visibility = parts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void UpdateBattery()
        {
            SYSTEM_POWER_STATUS s;
            if (!MB.GetSystemPowerStatus(out s) || (s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255 || s.BatteryLifePercent > 100)
            {
                batItem.Visibility = Visibility.Collapsed;
                return;
            }
            batItem.Visibility = Visibility.Visible;
            int p = s.BatteryLifePercent;
            bool charging = s.ACLineStatus == 1;
            batGlyph.Text = ((char)((charging ? 0xEBAB : 0xEBA0) + Math.Min(10, p / 10))).ToString();
            batText.Text = "%" + p;
        }

        void UpdateLang()
        {
            try
            {
                var list = new IntPtr[16];
                if (MB.GetKeyboardLayoutList(16, list) <= 1) { langItem.Visibility = Visibility.Collapsed; return; }
                uint pid;
                uint tid = N.GetWindowThreadProcessId(activeHwnd != IntPtr.Zero ? activeHwnd : N.GetForegroundWindow(), out pid);
                int lang = (int)((long)MB.GetKeyboardLayout(tid) & 0xFFFF);
                langText.Text = new CultureInfo(lang).TwoLetterISOLanguageName.ToUpperInvariant();
                langItem.Visibility = Visibility.Visible;
            }
            catch { langItem.Visibility = Visibility.Collapsed; }
        }

        // ---------------------------------------------------------- Dock'tan gelen durum (400 ms'de bir)
        public void Watch(IntPtr fg, bool fullscreen)
        {
            fsActive = fullscreen && hwnd != IntPtr.Zero && N.MonitorFromWindow(fg, 2) == N.MonitorFromWindow(hwnd, 2);   // yalnız kendi ekranındaki tam ekran
            if (fg != IntPtr.Zero && fg != activeHwnd && !IsOwn(fg))
            {
                var cb = new StringBuilder(64); N.GetClassName(fg, cb, 64);
                string cls = cb.ToString();
                if (cls != "Shell_TrayWnd" && cls != "Shell_SecondaryTrayWnd" && cls != "NotifyIconOverflowWindow")
                {
                    var w = WinScan.Describe(fg);
                    if (w != null)
                    {
                        bool desktop = cls == "Progman" || cls == "WorkerW";
                        activeHwnd = desktop ? IntPtr.Zero : fg;
                        if (activeApp == null || activeApp.key != w.key) appText.Text = DockWindow.AppDisplayName(w);
                        activeApp = w;
                    }
                }
            }
            if (WantHidden && !edgeTimer.IsEnabled) edgeTimer.Start();
            UpdateShown();
            if (++watchCount % 5 == 0) CheckAppBar();
        }

        bool IsOwn(IntPtr h)
        {
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            return pid == dock.SelfPid;
        }

        // ---------------------------------------------------------- tam ekranda gizlenme
        void EdgeTick()
        {
            if (!WantHidden) { peek = false; edgeTimer.Stop(); UpdateShown(); return; }
            POINT p; N.GetCursorPos(out p);
            double hpx = (Island ? H + Gap : H) * dpi;
            bool button = (N.GetAsyncKeyState(0x01) & 0x8000) != 0 || (N.GetAsyncKeyState(0x02) & 0x8000) != 0;
            if (!peek)
            {
                // Akıllı açılma: fare üst kenarda ~0,65 sn hareketsiz durmalı. Kenar boyunca gezinmek
                // (Chrome sekmeleri, pencerenin X düğmesi) ya da fare düğmesine basmak sayacı sıfırlar.
                if (p.Y <= mon.Top + 1 && p.X >= mon.Left && p.X < mon.Right && !button)
                {
                    if (edgeSince == DateTime.MinValue || Math.Abs(p.X - edgeX) > 40) { edgeSince = DateTime.Now; edgeX = p.X; }
                    else if ((DateTime.Now - edgeSince).TotalMilliseconds >= 650) { peek = true; lastOver = DateTime.Now; edgeSince = DateTime.MinValue; }
                }
                else edgeSince = DateTime.MinValue;
            }
            else
            {
                bool overBar = p.Y <= mon.Top + hpx + 4 && p.X >= mon.Left && p.X < mon.Right;
                if (overBar || menuOpen || FrostPanel.OpenNearTop) lastOver = DateTime.Now;   // menü çubuğundan açılan panel açıkken çekilme
                else if (button || (DateTime.Now - lastOver).TotalMilliseconds > 350) peek = false;   // başka yere tıklayınca hemen çekil
            }
            UpdateShown();
        }

        void UpdateShown()
        {
            bool show = !WantHidden || peek || peekReveal;
            if (show == shownState) return;
            shownState = show;
            if (show && !IsVisible) Show();
            // pencerenin kendisi yukarı kayar (bulanık zemin de onunla birlikte gider)
            var a = new DoubleAnimation(show ? ShownTop : MonTop - H - 2, TimeSpan.FromMilliseconds(show ? 180 : 220))
            {
                EasingFunction = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn }
            };
            if (!show) a.Completed += (s, e) => { if (!shownState && fsActive) Hide(); };   // gerçek tam ekranda tamamen çekil
            BeginAnimation(TopProperty, a);
        }

        bool peekReveal;
        public void SetPeekReveal(bool on) { peekReveal = on; UpdateShown(); }

        public void SetAutoHide(bool on)
        {
            dock.Config.menuBarAutoHide = on;
            dock.SaveSettings();
            peek = false;
            if (on) UnregisterAppBar(); else RegisterAppBar();
            if (WantHidden && !edgeTimer.IsEnabled) edgeTimer.Start();
            UpdateShown();
        }

        void BarMenu()
        {
            var cm = NewMenu();
            cm.Items.Add(Mi(L.T("     Frost Ayarları…"), () => dock.OpenSettings()));
            cm.Items.Add(Sep());
            cm.Items.Add(Mi((AutoHideAlways ? "✓  " : "     ") + L.T("Menü çubuğunu otomatik gizle"), () => SetAutoHide(!AutoHideAlways)));
            cm.Items.Add(Mi(L.T("     Menü çubuğunu kapat"), () => dock.SetMenuBar(false)));
            cm.PlacementTarget = this;
            cm.Placement = PlacementMode.MousePoint;
            menuOpen = true;
            cm.Closed += (s, e) => { menuOpen = false; };
            cm.IsOpen = true;
        }

        // ---------------------------------------------------------- üst kenarda alan ayırma (AppBar)
        void OnSourceInit(object sender, EventArgs e)
        {
            MB.ExcludeFromPeek(new WindowInteropHelper(this).Handle);   // önizlemede menü çubuğu kalsın
            hwnd = new WindowInteropHelper(this).Handle;
            int ex = N.GetWindowLong(hwnd, -20);
            N.SetWindowLong(hwnd, -20, ex | 0x80 | 0x08000000);   // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            var src = HwndSource.FromHwnd(hwnd);
            src.AddHook(WndProc);
            if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            if (!Island) MB.PrepareGlass(src);   // WPF arka planı saydam, kenarlıksız: bulanıklık görünsün
            ApplyBlur();
            abMsg = N.RegisterWindowMessage("FrostMenuBarAppBar");
            tbCreatedMsg = N.RegisterWindowMessage("TaskbarCreated");
            if (!AutoHideAlways) RegisterAppBar();
            if (WantHidden) edgeTimer.Start();
            Refresh();
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x21) { handled = true; return (IntPtr)3; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            if (msg == abMsg && w.ToInt64() == 1) SetAppBarPos();
            if (msg == tbCreatedMsg) { abRegistered = false; Dispatcher.BeginInvoke(new Action(() => { if (!AutoHideAlways) RegisterAppBar(); })); }
            return IntPtr.Zero;
        }

        APPBARDATA Abd() { return new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = hwnd }; }

        void RegisterAppBar()
        {
            if (abRegistered || hwnd == IntPtr.Zero) return;
            var d = Abd(); d.uCallbackMessage = abMsg;
            N.SHAppBarMessage(0, ref d);
            abRegistered = true;
            SetAppBarPos();
        }

        void SetAppBarPos()
        {
            if (!abRegistered) return;
            int h = (int)Math.Round(Reserve * dpi);
            var d = Abd(); d.uEdge = 1;   // ABE_TOP
            d.rc = new RECT { Left = mon.Left, Top = mon.Top, Right = mon.Right, Bottom = mon.Top + h };
            N.SHAppBarMessage(2, ref d);
            d.rc.Bottom = d.rc.Top + h;
            N.SHAppBarMessage(3, ref d);
        }

        void UnregisterAppBar()
        {
            if (!abRegistered) return;
            var d = Abd();
            N.SHAppBarMessage(1, ref d);
            abRegistered = false;
        }

        void CheckAppBar()
        {
            if (!IsVisible || fsActive || AutoHideAlways || hwnd == IntPtr.Zero) return;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!N.GetMonitorInfo(N.MonitorFromWindow(hwnd, 2), ref mi)) return;
            if (mi.rcWork.Top < mon.Top + (int)Math.Round(Reserve * dpi) - 1)
            {
                if (abRegistered) UnregisterAppBar();
                RegisterAppBar();
            }
        }

        public void Shutdown()
        {
            clockTimer.Stop(); edgeTimer.Stop();
            UnregisterAppBar();
            Close();
        }

        // ---------------------------------------------------------- menüler
        ContextMenu NewMenu() { return new ContextMenu { Style = (Style)dock.MenuRes["DockMenu"] }; }

        MenuItem Mi(string text, Action a)
        {
            var m = new MenuItem { Header = text, Style = (Style)dock.MenuRes["DockMenuItem"] };
            if (a != null) m.Click += (s, e) => { try { a(); } catch (Exception ex) { DockWindow.Log("Menü eylemi hatası: " + ex.Message); } };
            else m.IsEnabled = false;
            return m;
        }

        Separator Sep() { return new Separator { Style = (Style)dock.MenuRes["DockSep"] }; }

        // Sağında soluk renkte kısayol yazan menü öğesi (macOS menüleri gibi)
        MenuItem KeyMi(string text, string keys, Action a)
        {
            var g = new Grid { MinWidth = 230 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = text });
            var k = new TextBlock { Text = keys, Opacity = 0.5, Margin = new Thickness(24, 0, 0, 0) };
            Grid.SetColumn(k, 1);
            g.Children.Add(k);
            var m = new MenuItem { Header = g, Style = (Style)dock.MenuRes["DockMenuItem"] };
            m.Click += (s, e) => { try { a(); } catch (Exception ex) { DockWindow.Log("Menü eylemi hatası: " + ex.Message); } };
            return m;
        }

        void ShowDrop(Border anchor, ContextMenu cm)
        {
            cm.PlacementTarget = anchor;
            cm.Placement = PlacementMode.Bottom;
            cm.HorizontalOffset = -12;
            cm.VerticalOffset = -9;
            anchor.Tag = "open"; anchor.Background = activeBg; menuOpen = true;
            cm.Closed += (s, e) => { anchor.Tag = null; anchor.Background = Brushes.Transparent; menuOpen = false; };
            cm.IsOpen = true;
        }

        static void Run(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { DockWindow.Log("Açılamadı (" + target + "): " + ex.Message); }
        }

        static void Power(string args)
        {
            try { Process.Start(new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false }); }
            catch (Exception ex) { DockWindow.Log("Güç komutu çalışmadı: " + ex.Message); }
        }

        static bool Confirm(string text)
        {
            return MessageBox.Show(text, "Frost", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, MessageBoxOptions.DefaultDesktopOnly) == MessageBoxResult.Yes;
        }

        void LogoMenu(Border b)
        {
            var cm = NewMenu();
            cm.Items.Add(Mi(L.T("Bu Bilgisayar Hakkında"), () => Run("ms-settings:about")));
            cm.Items.Add(Sep());
            cm.Items.Add(Mi(L.T("Sistem Ayarları…"), () => Run("ms-settings:")));
            cm.Items.Add(Mi(L.T("Frost Ayarları…"), () => dock.OpenSettings()));
            cm.Items.Add(Mi("Microsoft Store…", () => Run("ms-windows-store:")));
            cm.Items.Add(Mi(L.T("Görev Yöneticisi"), () => Run("taskmgr.exe")));
            cm.Items.Add(Sep());
            cm.Items.Add(Mi(L.T("Uyku"), () => MB.SetSuspendState(false, false, false)));
            cm.Items.Add(Mi(L.T("Yeniden Başlat…"), () => { if (Confirm(L.T("Bilgisayar yeniden başlatılsın mı?"))) Power("/r /t 0"); }));
            cm.Items.Add(Mi(L.T("Kapat…"), () => { if (Confirm(L.T("Bilgisayar kapatılsın mı?"))) Power("/s /t 0"); }));
            cm.Items.Add(Sep());
            cm.Items.Add(Mi(L.T("Ekranı Kilitle"), () => MB.LockWorkStation()));
            cm.Items.Add(Mi(L.T("Oturumu Kapat…"), () => { if (Confirm(L.T("Oturum kapatılsın mı? Kaydedilmemiş işler kaybolabilir."))) Power("/l"); }));
            ShowDrop(b, cm);
        }

        List<WinInfo> AppWindows(WinInfo app)
        {
            if (app == null) return new List<WinInfo>();
            return WinScan.Scan(dock.SelfPid).Where(w => w.key == app.key).ToList();
        }

        void AppMenu(Border b)
        {
            var app = activeApp;
            var cm = NewMenu();
            if (app == null) { cm.Items.Add(Mi(L.T("Etkin uygulama yok"), null)); ShowDrop(b, cm); return; }
            cm.Items.Add(Mi(L.T("Yeni Pencere"), () => LaunchNew(app)));
            cm.Items.Add(Sep());
            cm.Items.Add(Mi(L.T("Gizle"), () => { foreach (var w in AppWindows(app)) N.ShowWindow(w.h, 6); }));
            cm.Items.Add(Mi(L.T("Diğerlerini Gizle"), () =>
            {
                foreach (var w in WinScan.Scan(dock.SelfPid)) if (w.key != app.key && !N.IsIconic(w.h)) N.ShowWindow(w.h, 7);
            }));
            cm.Items.Add(Mi(L.T("Tümünü Göster"), () =>
            {
                foreach (var w in WinScan.Scan(dock.SelfPid)) if (N.IsIconic(w.h)) N.ShowWindow(w.h, 4);
            }));
            cm.Items.Add(Sep());
            cm.Items.Add(Mi(L.T("Çık"), () => { foreach (var w in AppWindows(app)) N.PostMessage(w.h, 0x10, IntPtr.Zero, IntPtr.Zero); }));
            ShowDrop(b, cm);
        }

        static void LaunchNew(WinInfo app)
        {
            try
            {
                if (app.aumid != null) Process.Start("explorer.exe", "shell:AppsFolder\\" + app.aumid);
                else Process.Start(new ProcessStartInfo(app.exe) { UseShellExecute = true });
            }
            catch (Exception ex) { DockWindow.Log("Yeni pencere açılamadı: " + ex.Message); }
        }

        void WindowMenu(Border b)
        {
            IntPtr h = activeHwnd;
            var cm = NewMenu();
            if (h == IntPtr.Zero || !N.IsWindowVisible(h)) { cm.Items.Add(Mi(L.T("Etkin pencere yok"), null)); ShowDrop(b, cm); return; }
            bool zoomed = N.IsZoomed(h);
            cm.Items.Add(Mi(L.T("Küçült"), () => N.ShowWindow(h, 6)));
            cm.Items.Add(KeyMi(zoomed ? L.T("Önceki Boyut") : L.T("Büyüt"), "Ctrl+Alt+Enter", () => N.ShowWindow(h, zoomed ? 9 : 3)));
            cm.Items.Add(Sep());
            cm.Items.Add(KeyMi(L.T("Ekranı Doldur"), "Ctrl+Alt+↑", () => Place(h, wa => wa)));
            cm.Items.Add(KeyMi(L.T("Ortala"), "Ctrl+Alt+↓", () => Place(h, Centered)));
            cm.Items.Add(Sep());
            cm.Items.Add(KeyMi(L.T("Sol Yarı"), "Ctrl+Alt+←", () => Place(h, wa => Part(wa, 0, 2))));
            cm.Items.Add(KeyMi(L.T("Sağ Yarı"), "Ctrl+Alt+→", () => Place(h, wa => Part(wa, 1, 2))));
            cm.Items.Add(KeyMi(L.T("Sol Üçte İki"), "Ctrl+Alt+Shift+←", () => Place(h, wa => Span(wa, 0, 2.0 / 3))));
            cm.Items.Add(KeyMi(L.T("Sağ Üçte İki"), "Ctrl+Alt+Shift+→", () => Place(h, wa => Span(wa, 1.0 / 3, 2.0 / 3))));
            cm.Items.Add(KeyMi(L.T("Sol Üçte Bir"), "Ctrl+Alt+D", () => Place(h, wa => Part(wa, 0, 3))));
            cm.Items.Add(KeyMi(L.T("Orta Üçte Bir"), "Ctrl+Alt+F", () => Place(h, wa => Part(wa, 1, 3))));
            cm.Items.Add(KeyMi(L.T("Sağ Üçte Bir"), "Ctrl+Alt+G", () => Place(h, wa => Part(wa, 2, 3))));
            cm.Items.Add(Sep());
            cm.Items.Add(KeyMi((AlwaysOnTop.IsOn(h) ? "✓  " : "") + L.T("Her Zaman Üstte", "Always on Top"), "Ctrl+Alt+Shift+T", () => dock.ToggleTopmost(h)));
            cm.Items.Add(KeyMi((dock.StageOn ? "✓  " : "") + L.T("Sahne Yöneticisi", "Stage Manager"), "Ctrl+Alt+Shift+S", () => dock.ToggleStageManager()));
            var wins = AppWindows(activeApp);
            if (wins.Count > 0)
            {
                cm.Items.Add(Sep());
                foreach (var w in wins.Take(12))
                {
                    string t = w.title.Length > 60 ? w.title.Substring(0, 57) + "…" : w.title;
                    var wh = w.h;
                    cm.Items.Add(Mi((wh == h ? "✓  " : "     ") + t, () => DockWindow.ForceForeground(wh)));
                }
            }
            ShowDrop(b, cm);
        }

        public static RECT Part(RECT wa, int index, int count)
        {
            int w = (wa.Right - wa.Left) / count;
            int x = wa.Left + w * index;
            return new RECT { Left = x, Top = wa.Top, Right = index == count - 1 ? wa.Right : x + w, Bottom = wa.Bottom };
        }

        // Çalışma alanının yatayda [start, start+width] kesirlik dilimi (ör. 0, 2/3 = sol üçte iki)
        public static RECT Span(RECT wa, double start, double width)
        {
            int total = wa.Right - wa.Left;
            int x = wa.Left + (int)Math.Round(total * start);
            int r = start + width >= 0.999 ? wa.Right : wa.Left + (int)Math.Round(total * (start + width));
            return new RECT { Left = x, Top = wa.Top, Right = r, Bottom = wa.Bottom };
        }

        public static RECT Centered(RECT wa)
        {
            int w = (int)((wa.Right - wa.Left) * 0.62), hh = (int)((wa.Bottom - wa.Top) * 0.8);
            int x = wa.Left + (wa.Right - wa.Left - w) / 2, y = wa.Top + (wa.Bottom - wa.Top - hh) / 2;
            return new RECT { Left = x, Top = y, Right = x + w, Bottom = y + hh };
        }

        // Pencereyi çalışma alanında verilen dikdörtgene yerleştirir (Windows'un görünmez kenarlıklarını hesaba katar)
        public static void Place(IntPtr h, Func<RECT, RECT> layout)
        {
            StopAnimation(h);
            if (N.IsZoomed(h) || N.IsIconic(h)) N.ShowWindow(h, 9);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi)) return;
            RECT t = layout(mi.rcWork);
            RECT wr, vr;
            N.GetWindowRect(h, out wr);
            if (N.DwmGetWindowRect(h, 9, out vr, Marshal.SizeOf(typeof(RECT))) != 0) vr = wr;
            int l = vr.Left - wr.Left, tp = vr.Top - wr.Top, r = wr.Right - vr.Right, bt = wr.Bottom - vr.Bottom;
            var to = new RECT { Left = t.Left - l, Top = t.Top - tp, Right = t.Right + r, Bottom = t.Bottom + bt };
            if (!AnimateWindows) { Move(h, to); return; }
            AnimateTo(h, wr, to);
        }

        // ---- pencere geçiş animasyonu: ekranın yenilenme hızında, yumuşak yavaşlayarak
        public static bool AnimateWindows = true;
        const double AnimMs = 230;
        class WinAnim { public IntPtr h; public RECT from, to; public Stopwatch clock; }
        static readonly Dictionary<IntPtr, WinAnim> anims = new Dictionary<IntPtr, WinAnim>();
        static bool renderHooked;

        static void Move(IntPtr h, RECT r)
        {
            // SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS: yavaş bir uygulama bizi bekletmesin
            N.SetWindowPos(h, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0004 | 0x0010 | 0x4000);
        }

        static void StopAnimation(IntPtr h)
        {
            WinAnim a;
            if (anims.TryGetValue(h, out a)) { anims.Remove(h); Move(h, a.to); }
        }

        public static void MoveWindowNow(IntPtr h, RECT r) { anims.Remove(h); Move(h, r); }

        // Başka sınıfların (ör. Masaüstünü Göster) kullandığı genel animasyon girişi
        public static void AnimateWindow(IntPtr h, RECT from, RECT to)
        {
            StopAnimation(h);
            if (!AnimateWindows) { Move(h, to); return; }
            AnimateTo(h, from, to);
        }

        static void AnimateTo(IntPtr h, RECT from, RECT to)
        {
            anims[h] = new WinAnim { h = h, from = from, to = to, clock = Stopwatch.StartNew() };
            if (!renderHooked) { CompositionTarget.Rendering += OnRender; renderHooked = true; }
        }

        static void OnRender(object sender, EventArgs e)
        {
            foreach (var a in anims.Values.ToList())
            {
                double p = Math.Min(1, a.clock.Elapsed.TotalMilliseconds / AnimMs);
                double k = 1 - Math.Pow(1 - p, 3);   // ease-out
                Func<int, int, int> lerp = (x0, x1) => (int)Math.Round(x0 + (x1 - x0) * k);
                Move(a.h, new RECT { Left = lerp(a.from.Left, a.to.Left), Top = lerp(a.from.Top, a.to.Top), Right = lerp(a.from.Right, a.to.Right), Bottom = lerp(a.from.Bottom, a.to.Bottom) });
                if (p >= 1) anims.Remove(a.h);
            }
            if (anims.Count == 0) { CompositionTarget.Rendering -= OnRender; renderHooked = false; }
        }
    }
}

// Frost - Windows için macOS tarzı Dock (Frost projesi)
// Sadece Windows'un kendi .NET Framework / WPF bileşenleriyle derlenir, dışarıdan hiçbir şey kullanmaz.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Frost
{
    // ------------------------------------------------------------------ Ayarlar
    public class DockItemConfig
    {
        public string name { get; set; }
        public string kind { get; set; }     // app | folder | launchpad
        public string launch { get; set; }   // exe / lnk / klasör yolu ya da shell:AppsFolder\AUMID
        public string args { get; set; }
        public string aumid { get; set; }    // paketli / kimlikli uygulamalar için eşleştirme anahtarı
        public string exe { get; set; }      // çalışan pencereyle eşleştirme için exe yolu
    }

    public class DockConfig
    {
        public int iconSize { get; set; }
        public int iconGap { get; set; }      // simgeler arası boşluk (px); Dock'un yan kenarından sürüklenerek ayarlanır
        public int magnifiedSize { get; set; }
        public bool magnification { get; set; }
        public double magnifyRange { get; set; }
        public bool showLabels { get; set; }
        public bool hideTaskbar { get; set; }
        public bool reserveSpace { get; set; }
        public string theme { get; set; }    // auto | light | dark
        public string glassMode { get; set; }   // auto | acrylic | blur | solid
        public string dockStyle { get; set; }   // attached (alta yapışık, varsayılan) | floating (yüzen)
        public string menuBarStyle { get; set; }   // island (ada, varsayılan) | bar (tam çubuk)
        public string language { get; set; } // auto | tr | en
        public string autoHide { get; set; } // smart (pencere değince) | always | never
        public int bottomGap { get; set; }
        public double dockOffset { get; set; }        // alt kenarda konum: -1 en sol, 0 orta, 1 en sağ (boş alana oranla)
        public int savedTaskbarState { get; set; }
        public List<DockItemConfig> items { get; set; }
        public List<string> launchpadHidden { get; set; }
        public List<string> launchpadRecent { get; set; }   // uygulama kütüphanesinden son açılanlar
        public List<string> launchpadPinned { get; set; }   // kütüphanede en üstte sabitlenenler
        public string launchpadHotkey { get; set; }   // win | f4 | ctrl+space | alt+space | none
        public bool menuBar { get; set; }
        public bool menuBarAutoHide { get; set; }
        public bool menuTray { get; set; }
        public bool menuEvent { get; set; }           // menü çubuğunda sıradaki takvim etkinliği
        public string calendarIcs { get; set; }       // iCal (.ics) bağlantıları, satır satır            // menü çubuğunda sistem tepsisi paneli (Frost'un tepsi penceresiyle)
        public bool menuWifi { get; set; }            // menü çubuğunda ayrı Wi-Fi simgesi (varsayılan kapalı: Kontrol Merkezi'nde var)
        public bool menuSound { get; set; }           // menü çubuğunda ayrı ses simgesi
        public bool glass { get; set; }
        public bool previews { get; set; }
        public bool clockSeconds { get; set; }
        public bool batteryPercent { get; set; }
        public bool windowHotkeys { get; set; }
        public bool windowAnimations { get; set; }
        public bool altTab { get; set; }
        public bool windowStyle { get; set; }
        public bool cornerPeek { get; set; }
        public bool cornerShowDesktop { get; set; }
        public bool cornerLock { get; set; }
        public int cornerLockDelayMs { get; set; }
        public int groupStep { get; set; }
        public bool widgets { get; set; }           // masaüstü widget'ları
        public bool widgetClock { get; set; }
        public bool widgetWeather { get; set; }
        public bool widgetSystem { get; set; }
        public bool widgetMedia { get; set; }
        public bool widgetNotes { get; set; }
        public bool widgetsHotkey { get; set; }     // Ctrl+Alt+W
        public string weatherCity { get; set; }
        public double weatherLat { get; set; }
        public double weatherLon { get; set; }          // pencere gruplarında sınır itme adımı (yüzde)
        public bool desktopStacks { get; set; }
        public bool stacksHidIcons { get; set; }
        public string stacksSide { get; set; }      // left | right
        public int stackPopupW { get; set; }        // 0: otomatik
        public int stackPopupH { get; set; }
        public int stackIconSize { get; set; }
        public string stackSort { get; set; }       // date | name | size | kind
        public bool stacksHotkey { get; set; }
        public string stacksGroup { get; set; }     // kind | date
        public bool stacksEdgeReveal { get; set; }
        public bool spotlight { get; set; }
        public bool quickLook { get; set; }           // Gezginde Boşluk: Hızlı Bakış
        public bool batteryAlerts { get; set; }       // pil %20 / %10 ve doldu bildirimi
        public int screensaverMinutes { get; set; }   // 0: kapalı
        public bool screensaverLock { get; set; }     // ekran koruyucudan çıkınca kilitle
        public bool stageManager { get; set; }
        public bool stageHotkey { get; set; }         // Ctrl+Alt+Shift+S
        public bool topmostHotkey { get; set; }       // Ctrl+Alt+Shift+T: her zaman üstte
        public List<DesktopRule> desktopRules { get; set; }
        public bool desktopRulesFollow { get; set; }  // pencereyle birlikte o masaüstüne geç
        public bool dockBadges { get; set; }          // bildirim rozetleri, indirme çubuğu, takvim tarihi
        public bool menuCpu { get; set; }
        public bool menuRam { get; set; }
        public bool menuNet { get; set; }
        public bool minimizeAnim { get; set; }        // küçültürken Dock'a akarak inen animasyon
        public bool dragSnap { get; set; }            // kenara sürükleyince Frost önizlemesiyle yerleştir
        public bool snapAssist { get; set; }          // yarıya yerleşince diğer yarı için pencere öner
        public bool accentWallpaper { get; set; }     // vurgu rengi duvar kâğıdından
        public bool windowsAccent { get; set; }       // Windows'un vurgu rengi de eşitlensin
        public string dockIconStyle { get; set; }     // original | uniform | color
        public bool focusDim { get; set; }
        public bool focusDimBlur { get; set; }
        public bool focusDimWithTimer { get; set; }   // odak zamanlayıcısı çalışırken karart
        public bool focusDimHotkey { get; set; }      // Ctrl+Alt+Shift+F
        public bool screenCorners { get; set; }       // ekranın köşeleri yuvarlak
        public int screenCornerRadius { get; set; }
        public bool menuBarWallpaper { get; set; }    // menü çubuğu duvar kâğıdına göre açık/koyu
        public bool panelMotion { get; set; }         // panellerde yaylanarak açılış
        public bool startupGreeting { get; set; }     // oturum açılınca "merhaba"
        public string liveWallpaper { get; set; }     // off | aurora | drift
        public bool liveWallpaperBattery { get; set; }   // pilde hareketli duvar kâğıdını durdur
        public bool widgetReminders { get; set; }
        public bool widgetDevices { get; set; }       // pil ve bağlı Bluetooth cihazları
        public List<ThemePack> themePacks { get; set; }   // kullanıcının kaydettiği paketler
        public ThemePack themeBefore { get; set; }    // ilk paket uygulanmadan önceki görünüm
        public bool calendarPanel { get; set; }       // saate tıklayınca takvim paneli
        public bool appVolumes { get; set; }          // Kontrol Merkezi'nde uygulama başına ses
        public bool spotlightBookmarks { get; set; }
        public string spotlightHotkey { get; set; }   // alt+space | ctrl+space | ctrl+shift+space
        public bool systemHud { get; set; }           // ses/parlaklık göstergesi (ses tuşlarını Frost karşılar)
        public bool controlCenter { get; set; }       // menü çubuğundaki düğme Frost Kontrol Merkezi'ni açar
        public bool missionHotkey { get; set; }       // Ctrl+Alt+Shift+↑
        public bool workspaceLaunch { get; set; }     // çalışma alanı açılırken kapalı uygulamaları başlat
        public bool clipboardHistory { get; set; }    // Ctrl+Alt+V
        public bool menuFocus { get; set; }           // menü çubuğunda odak zamanlayıcısı
        public int focusMinutes { get; set; }
        public bool screenshotHotkeys { get; set; }   // Ctrl+Alt+Shift+3/4/5
        public string screenshotFolder { get; set; }
        public string screenshotDest { get; set; }    // folder | desktop | clipboard
        public bool screenshotClipboard { get; set; }
        public bool dockFolderStack { get; set; }
        public string cornerTL { get; set; }          // none | mission | launchpad | spotlight | control | desktop | lock | notifications
        public string cornerTR { get; set; }
        public string cornerBL { get; set; }
        public string wallpaperMode { get; set; }     // off | daynight | folder
        public string wallpaperDay { get; set; }
        public string wallpaperNight { get; set; }
        public string wallpaperFolder { get; set; }
        public int wallpaperMinutes { get; set; }
        public bool wallpaperTheme { get; set; }      // gece koyu, gündüz açık tema
        public string wallpaperOriginal { get; set; }
        public bool minimizeToCorner { get; set; }    // küçültülen pencereler Dock'un sağında kutucuk olarak
        public bool dockDownloads { get; set; }       // Dock'ta İndirilenler yığını
        public bool menuBarAllScreens { get; set; }   // her ekranda bir menü çubuğu
        public bool dockFollowsPointer { get; set; }  // fare bir ekranın alt kenarında bekleyince Dock o ekrana geçer

        public DockConfig()
        {
            menuBar = true;
            glass = true;
            previews = true;
            batteryPercent = true;
            windowHotkeys = true;
            windowAnimations = true;
            altTab = true;
            windowStyle = true;
            cornerPeek = true;
            cornerShowDesktop = true;
            cornerLock = true;
            cornerLockDelayMs = 2000;
            groupStep = 10;
            widgets = widgetClock = widgetWeather = widgetSystem = widgetMedia = widgetNotes = widgetsHotkey = true;
            desktopStacks = true;
            stacksSide = "left";
            stackIconSize = 64;
            stackSort = "date";
            stacksHotkey = true;
            stacksGroup = "kind";
            stacksEdgeReveal = true;
            quickLook = calendarPanel = appVolumes = spotlightBookmarks = true;
            batteryAlerts = stageHotkey = topmostHotkey = desktopRulesFollow = dockBadges = true;
            desktopRules = new List<DesktopRule>();
            minimizeAnim = dragSnap = snapAssist = accentWallpaper = focusDimBlur = focusDimWithTimer = focusDimHotkey = true;
            dockIconStyle = "uniform";
            screenCorners = menuBarWallpaper = panelMotion = startupGreeting = liveWallpaperBattery = widgetReminders = widgetDevices = true;
            minimizeToCorner = dockDownloads = menuBarAllScreens = dockFollowsPointer = true;
            screenCornerRadius = 12; liveWallpaper = "off"; themePacks = new List<ThemePack>();
            spotlight = true; spotlightHotkey = "alt+space"; controlCenter = true; systemHud = true; menuTray = true; menuEvent = true; missionHotkey = true; workspaceLaunch = true;
            clipboardHistory = true; menuFocus = true; focusMinutes = 25; screenshotHotkeys = true; screenshotDest = "folder"; screenshotClipboard = true;
            dockFolderStack = true; cornerTL = "mission"; cornerTR = "none"; wallpaperMode = "off"; wallpaperMinutes = 30;
            launchpadHidden = new List<string>();
            launchpadRecent = new List<string>();
            launchpadPinned = new List<string>();
            launchpadHotkey = "win";
            iconSize = 54; iconGap = 6; magnifiedSize = 88; magnification = true; magnifyRange = 3.2;
            showLabels = true; hideTaskbar = true; reserveSpace = true; theme = "auto"; autoHide = "smart";
            bottomGap = 6; savedTaskbarState = -1; items = new List<DockItemConfig>();
        }
    }

    // ------------------------------------------------------------------ Win32
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFO { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; public int c0, c1, c2, c3; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PROPERTYKEY { public Guid fmtid; public int pid; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] public class PROPVARIANT { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint c);
        [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
        [PreserveSig] int GetValue(ref PROPERTYKEY k, [Out] PROPVARIANT v);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdn, out IntPtr name);
        void GetAttributes(uint mask, out uint attr);
        void Compare(IShellItem psi, uint hint, out int order);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm);
    }

    public static class N
    {
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(uint pid);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, LowLevelKeyboardProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int nCode, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, IntPtr hkl);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string t);
        // Windows'un görev çubuğu (Frost'un kendi tepsi penceresi de "Shell_TrayWnd" adını taşır; o atlanır)
        public static IntPtr FindTaskbar()
        {
            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pid != self) return h;
            }
            return IntPtr.Zero;
        }
        delegate bool MonitorEnumProc(IntPtr m, IntPtr hdc, ref RECT r, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc fn, IntPtr data);

        // Bağlı ekranlar (fiziksel piksel, ana ekran ilk sırada)
        static List<MONITORINFO> monCache; static DateTime monAt;
        public static void ResetMonitors() { monCache = null; }
        public static List<MONITORINFO> Monitors()
        {
            if (monCache != null && (DateTime.Now - monAt).TotalSeconds < 5) return monCache;   // her karede sorgulanmasın
            var list = new List<MONITORINFO>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr hdc, ref RECT r, IntPtr data) =>
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (GetMonitorInfo(m, ref mi)) list.Add(mi);
                return true;
            }, IntPtr.Zero);
            monCache = list.OrderByDescending(x => (x.dwFlags & 1) != 0).ToList();   // MONITORINFOF_PRIMARY
            monAt = DateTime.Now;
            return monCache;
        }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        // Bu noktada hiçbir ekran yok mu? (kenarın ötesi boşsa fare orada durur; başka ekran varsa geçip gider)
        public static bool Free(int x, int y) { return MonitorFromPoint(new POINT { X = x, Y = y }, 0) == IntPtr.Zero; }   // MONITOR_DEFAULTTONULL
        // Nokta ana ekranda mı? (ana ekranın sol üst köşesi her zaman 0,0; diğer ekranlar eksi ya da ötede olabilir)
        public static bool OnPrimary(POINT p) { return p.X >= 0 && p.Y >= 0 && p.X < GetSystemMetricsRaw(0) && p.Y < GetSystemMetricsRaw(1); }

        // Diğer ekranlardaki Windows görev çubukları
        public static List<IntPtr> SecondaryTaskbars()
        {
            var list = new List<IntPtr>();
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) list.Add(h);
            return list;
        }
        [DllImport("user32.dll", EntryPoint = "GetCursorPos")] static extern bool GetCursorPosRaw(out POINT p);
        [DllImport("user32.dll", EntryPoint = "GetSystemMetrics")] static extern int GetSystemMetricsRaw(int i);
        static POINT lastCursor; static bool haveCursor;
        // Yönetici izni (UAC) ya da kilit ekranı gibi güvenli masaüstündeyken Windows fare konumunu vermez ve
        // nokta (0,0) kalır: bu, "fare sol üst köşede" sanılıp etkin köşeyi tetikliyordu. Bu durumda son gerçek
        // konum döner; hiç alınmadıysa ekranın ortası (hiçbir kenara/köşeye değmez).
        public static bool GetCursorPos(out POINT p)
        {
            if (GetCursorPosRaw(out p)) { lastCursor = p; haveCursor = true; return true; }
            if (!haveCursor) { lastCursor.X = GetSystemMetricsRaw(0) / 2; lastCursor.Y = GetSystemMetricsRaw(1) / 2; haveCursor = true; }
            p = lastCursor;
            return false;
        }
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte sc, uint f, UIntPtr e);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
        [DllImport("shell32.dll")] public static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid g, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);
        [DllImport("shell32.dll")] public static extern uint SHAppBarMessage(uint msg, ref APPBARDATA d);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr h, string root, uint flags);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] public static extern int GetObject(IntPtr h, int c, ref BITMAP b);
        [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFO bi, uint usage);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("ole32.dll")] public static extern void CoTaskMemFree(IntPtr p);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] public static extern int DwmGetWindowRect(IntPtr h, int a, out RECT r, int s);
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint p, out RECT r, uint f);
        [DllImport("shell32.dll")] public static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint PrivateExtractIcons(string file, int idx, int cx, int cy, IntPtr[] icons, uint[] ids, uint n, uint flags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
    }

    [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    // ------------------------------------------------------------------ Kabuk (simge / isim)
    public static class Shell
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static IShellItem Item(string parsing)
        {
            if (string.IsNullOrEmpty(parsing)) return null;
            Guid g = typeof(IShellItem).GUID;
            IShellItem it;
            try { return N.SHCreateItemFromParsingName(parsing, IntPtr.Zero, ref g, out it) == 0 ? it : null; }
            catch { return null; }
        }

        public static string Name(string parsing)
        {
            IShellItem it = Item(parsing);
            if (it == null) return null;
            try
            {
                IntPtr p; it.GetDisplayName(0, out p);
                string s = Marshal.PtrToStringUni(p); N.CoTaskMemFree(p); return s;
            }
            catch { return null; }
            finally { Marshal.ReleaseComObject(it); }
        }

        public static ImageSource Icon(string parsing, bool useCache) { return Icon(parsing, useCache, 256); }

        public static ImageSource Icon(string parsing, bool useCache, int size) { return ImageOf(parsing, useCache, size, 0x1 | 0x4); }

        // Resimlerde gerçek önizleme (küçük resim), diğer dosyalarda simge
        public static ImageSource Thumb(string parsing, bool useCache, int size) { return ImageOf(parsing, useCache, size, 0x1); }

        static ImageSource ImageOf(string parsing, bool useCache, int size, int flags)
        {
            if (string.IsNullOrEmpty(parsing)) return null;
            string key = parsing + "@" + size + (flags == 0x1 ? "#t" : "");
            ImageSource img;
            lock (cache) { if (useCache && cache.TryGetValue(key, out img)) return img; }
            img = null;
            IShellItem it = Item(parsing);
            if (it != null)
            {
                try
                {
                    var f = (IShellItemImageFactory)it;
                    IntPtr hbm;
                    if (f.GetImage(new SIZE { cx = size, cy = size }, flags, out hbm) == 0 && hbm != IntPtr.Zero)
                        img = FromHBitmap(hbm);
                }
                catch { }
                finally { Marshal.ReleaseComObject(it); }
            }
            if (img != null) lock (cache) cache[key] = img;
            return img;
        }

        // "{KnownFolderGUID}\yol\uygulama.exe" biçimindeki yolları gerçek yola çevirir
        public static string ResolveKnownFolder(string p)
        {
            if (string.IsNullOrEmpty(p) || !p.StartsWith("{")) return p;
            int i = p.IndexOf('}');
            Guid g;
            if (i <= 0 || !Guid.TryParse(p.Substring(0, i + 1), out g)) return p;
            IntPtr ptr;
            if (N.SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out ptr) != 0) return p;
            string b = Marshal.PtrToStringUni(ptr); N.CoTaskMemFree(ptr);
            return b + p.Substring(i + 1);
        }

        // Dosyanın içindeki simgeyi 256 piksel olarak çıkarır (küçük simgeleri de büyüterek, çerçevesiz)
        public static ImageSource FileIcon(string file, int index, bool useCache) { return FileIcon(file, index, useCache, 256); }

        public static ImageSource FileIcon(string file, int index, bool useCache, int size)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string key = file + "#" + index + "@" + size;
            ImageSource img;
            lock (cache) { if (useCache && cache.TryGetValue(key, out img)) return img; }
            img = null;
            var icons = new IntPtr[1]; var ids = new uint[1];
            try
            {
                if (N.PrivateExtractIcons(file, index, size, size, icons, ids, 1, 0) == 1 && icons[0] != IntPtr.Zero)
                {
                    var bs = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    bs.Freeze();
                    img = bs;
                }
            }
            catch { }
            finally { if (icons[0] != IntPtr.Zero) N.DestroyIcon(icons[0]); }
            if (img != null) lock (cache) cache[key] = img;
            return img;
        }

        public static ImageSource TrashIcon()
        {
            bool full = false;
            try
            {
                var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                if (N.SHQueryRecycleBin(null, ref info) == 0) full = info.i64NumItems > 0;
            }
            catch { }
            string imageres = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "imageres.dll");
            return FileIcon(imageres, full ? -54 : -55, true);
        }

        static BitmapSource FromHBitmap(IntPtr hbm)
        {
            try
            {
                var bm = new BITMAP();
                N.GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), ref bm);
                int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
                if (w <= 0 || h <= 0) return null;
                var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32, biCompression = 0 };
                var px = new byte[w * h * 4];
                IntPtr dc = N.GetDC(IntPtr.Zero);
                N.GetDIBits(dc, hbm, 0, (uint)h, px, ref bi, 0);
                N.ReleaseDC(IntPtr.Zero, dc);
                bool anyAlpha = false;
                for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
                if (!anyAlpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                var bs = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
                bs.Freeze();
                return bs;
            }
            finally { N.DeleteObject(hbm); }
        }
    }

    // ------------------------------------------------------------------ Açık pencereler
    public class WinInfo { public IntPtr h; public string exe; public string aumid; public string title; public string key; }

    public static class WinScan
    {
        static readonly HashSet<string> SkipClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow" };

        public static List<WinInfo> Scan(uint selfPid)
        {
            var list = new List<WinInfo>();
            var pcache = new Dictionary<uint, string[]>();
            N.EnumWindows((h, l) =>
            {
                try
                {
                    if (!N.IsWindowVisible(h)) return true;
                    if (N.GetWindow(h, 4) != IntPtr.Zero) return true;                 // sahipli pencere
                    if ((N.GetWindowLong(h, -20) & 0x80) != 0) return true;           // araç penceresi
                    int cloaked; N.DwmGetWindowAttribute(h, 14, out cloaked, 4);
                    if (cloaked != 0) return true;
                    var sb = new StringBuilder(512); N.GetWindowText(h, sb, 512);
                    if (sb.Length == 0) return true;
                    var cb = new StringBuilder(256); N.GetClassName(h, cb, 256);
                    string cls = cb.ToString();
                    if (SkipClasses.Contains(cls)) return true;
                    uint pid; N.GetWindowThreadProcessId(h, out pid);
                    if (pid == selfPid) return true;
                    string[] pi = ProcInfo(pid, pcache);
                    if (pi[0] != null && pi[0].EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        uint child = 0;
                        N.EnumChildWindows(h, (c, l2) =>
                        {
                            uint cp; N.GetWindowThreadProcessId(c, out cp);
                            if (cp != pid) { child = cp; return false; }
                            return true;
                        }, IntPtr.Zero);
                        if (child == 0) return true;
                        pi = ProcInfo(child, pcache);
                    }
                    if (pi[0] == null) return true;
                    if (pi[0].EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase) && cls != "CabinetWClass") return true;
                    var w = new WinInfo { h = h, exe = pi[0], aumid = pi[1], title = sb.ToString() };
                    if (w.aumid == null)
                    {
                        string wa = WindowAumid(h);
                        if (wa != null && wa.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) >= 0) w.aumid = wa;
                    }
                    w.key = w.aumid != null ? "aumid:" + w.aumid.ToLowerInvariant() : "exe:" + w.exe.ToLowerInvariant();
                    list.Add(w);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        // Tek bir pencerenin hangi uygulamaya ait olduğunu bulur (UWP çerçeve pencereleri dahil)
        public static WinInfo Describe(IntPtr h)
        {
            if (h == IntPtr.Zero) return null;
            var cache = new Dictionary<uint, string[]>();
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            string[] pi = ProcInfo(pid, cache);
            if (pi[0] != null && pi[0].EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                uint child = 0;
                N.EnumChildWindows(h, (c, l2) =>
                {
                    uint cp; N.GetWindowThreadProcessId(c, out cp);
                    if (cp != pid) { child = cp; return false; }
                    return true;
                }, IntPtr.Zero);
                if (child != 0) pi = ProcInfo(child, cache);
            }
            if (pi[0] == null) return null;
            var sb = new StringBuilder(512); N.GetWindowText(h, sb, 512);
            var w = new WinInfo { h = h, exe = pi[0], aumid = pi[1], title = sb.ToString() };
            if (w.aumid == null)
            {
                string wa = WindowAumid(h);
                if (wa != null && wa.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) >= 0) w.aumid = wa;
            }
            w.key = w.aumid != null ? "aumid:" + w.aumid.ToLowerInvariant() : "exe:" + w.exe.ToLowerInvariant();
            return w;
        }

        static string[] ProcInfo(uint pid, Dictionary<uint, string[]> cache)
        {
            string[] r;
            if (cache.TryGetValue(pid, out r)) return r;
            r = new string[2];
            IntPtr hp = N.OpenProcess(0x1000, false, pid);
            if (hp != IntPtr.Zero)
            {
                var sb = new StringBuilder(1024); int n = 1024;
                if (N.QueryFullProcessImageName(hp, 0, sb, ref n)) r[0] = sb.ToString();
                var a = new StringBuilder(512); int m = 512;
                if (N.GetApplicationUserModelId(hp, ref m, a) == 0) r[1] = a.ToString();
                N.CloseHandle(hp);
            }
            cache[pid] = r;
            return r;
        }

        static string WindowAumid(IntPtr h)
        {
            IPropertyStore s = null;
            try
            {
                Guid g = typeof(IPropertyStore).GUID;
                if (N.SHGetPropertyStoreForWindow(h, ref g, out s) != 0 || s == null) return null;
                var k = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                var v = new PROPVARIANT();
                if (s.GetValue(ref k, v) != 0) return null;
                if (v.vt == 31 && v.p != IntPtr.Zero) { string r = Marshal.PtrToStringUni(v.p); N.CoTaskMemFree(v.p); return r; }
                return null;
            }
            catch { return null; }
            finally { if (s != null) Marshal.ReleaseComObject(s); }
        }
    }

    // ------------------------------------------------------------------ Dock öğesi
    public class DockEntry
    {
        public DockItemConfig cfg;
        public bool pinned;
        public string runKey;
        public Grid root;
        public Image img;
        public Ellipse dot;
        public TranslateTransform bounce;
        public double size;
        public List<WinInfo> wins = new List<WinInfo>();
        public IntPtr minH;                 // küçültülmüş pencere kutucuğu
        public ScaleTransform pulse;
        public RotateTransform tilt;
        public string Kind { get { return cfg.kind ?? "app"; } }
    }

    class Slot { public DockEntry entry; public double center; }

    // ------------------------------------------------------------------ Dock penceresi
    public partial class DockWindow : Window
    {
        const double Pad = 6, DotH = 7, SepMargin = 7;
        double Gap { get { return Math.Max(2, Math.Min(40, cfg.iconGap)); } }
        const string TrashParse = "::{645FF040-5081-101B-9F08-00AA002B30CE}";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static readonly string Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Frost");
        static string CfgPath { get { return System.IO.Path.Combine(Dir, "dock.json"); } }
        static readonly Brush HitBrush = Frozen(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));

        DockConfig cfg;
        IntPtr hwnd; uint selfPid; double dpi = 1.0;
        Grid rootGrid, dockGrid; Border bg; StackPanel panel; Canvas overlay; Border label; TextBlock labelText;
        List<DockEntry> pinned = new List<DockEntry>();
        List<DockEntry> extras = new List<DockEntry>();
        DockEntry trash;
        List<Slot> layout = new List<Slot>();
        double baseTotal;
        DispatcherTimer animTimer, scanTimer, watchTimer;
        bool hovering, fsHidden, abRegistered, menuOpen, dark;
        IntPtr lastFg;
        uint abMsg, tbCreatedMsg;
        DockEntry pressEntry; Point pressPt; bool dragging;
        int scanCount;
        Brush dockBg, dockBorder, dotBrush, labelBg, labelFg, labelBorder, sepBrush;
        ResourceDictionary menuRes;
        TranslateTransform dockShift;
        bool shownState = true, fsActive, overlapActive;
        int abCheck;
        List<WinInfo> lastWins = new List<WinInfo>();
        LaunchpadWindow launchpad;

        public double Dpi { get { return dpi; } }
        public ResourceDictionary MenuRes { get { return menuRes; } }
        public IntPtr Handle { get { return hwnd; } }
        public DockConfig Config { get { return cfg; } }

        // ---- Dock'un bulunduğu ekran (fiziksel piksel). Varsayılan ana ekran; "Dock fareyi izlesin" açıksa
        // fare bir ekranın alt kenarında kısa süre bekleyince Dock o ekrana geçer (macOS gibi).
        RECT dockMon; bool dockMonSet;
        DateTime monSwitchSince = DateTime.MinValue; RECT monSwitchTo;
        public RECT DockMonitor
        {
            get
            {
                if (dockMonSet && N.Monitors().Any(m => SameRect(m.rcMonitor, dockMon))) return dockMon;
                var mons = N.Monitors();
                dockMon = mons.Count > 0 ? mons[0].rcMonitor : new RECT { Right = (int)(SystemParameters.PrimaryScreenWidth * dpi), Bottom = (int)(SystemParameters.PrimaryScreenHeight * dpi) };
                dockMonSet = true;
                return dockMon;
            }
        }
        // Dock'un ekranı WPF biriminde (paneller ve önizlemeler buna göre yerleşir)
        public Rect DockScreen { get { var m = DockMonitor; return new Rect(m.Left / dpi, m.Top / dpi, (m.Right - m.Left) / dpi, (m.Bottom - m.Top) / dpi); } }
        // Farenin bulunduğu ekran (WPF birimi): Spotlight, Kontrol Merkezi, takvim gibi paneller orada açılır
        public Rect PointerScreen { get { POINT p; N.GetCursorPos(out p); return ScreenAt(p.X / dpi, p.Y / dpi); } }
        public Rect ScreenAt(double x, double y)
        {
            foreach (var mi in N.Monitors())
            {
                var m = mi.rcMonitor;
                var r = new Rect(m.Left / dpi, m.Top / dpi, (m.Right - m.Left) / dpi, (m.Bottom - m.Top) / dpi);
                if (r.Contains(x, y)) return r;
            }
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        }
        static bool SameRect(RECT a, RECT b) { return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom; }

        void FollowPointer(POINT p)
        {
            if (!cfg.dockFollowsPointer || dragging) { monSwitchSince = DateTime.MinValue; return; }
            var mons = N.Monitors();
            if (mons.Count < 2) return;
            var cur = DockMonitor;
            foreach (var mi in mons)
            {
                var m = mi.rcMonitor;
                if (p.X < m.Left || p.X >= m.Right || p.Y < m.Top || p.Y >= m.Bottom) continue;
                if (SameRect(m, cur) || p.Y < m.Bottom - 2) { monSwitchSince = DateTime.MinValue; return; }
                if (monSwitchSince == DateTime.MinValue || !SameRect(monSwitchTo, m)) { monSwitchSince = DateTime.Now; monSwitchTo = m; return; }
                if ((DateTime.Now - monSwitchSince).TotalMilliseconds >= 350) { monSwitchSince = DateTime.MinValue; MoveToMonitor(m); }
                return;
            }
        }

        void MoveToMonitor(RECT m)
        {
            Log("Dock ekran değiştirdi: " + m.Left + "," + m.Top + " " + (m.Right - m.Left) + "x" + (m.Bottom - m.Top));
            UnregisterAppBar();
            dockMon = m; dockMonSet = true;
            HidePreview();
            Reposition();
            RegisterAppBar();
            peek = true; lastOver = DateTime.Now;   // gizliyse yeni ekranda hemen çıksın
            if (corner != null) corner.Reposition();
        }
        public bool FullscreenActive { get { return fsActive; } }
        public static string StartupAction;   // "--settings" / "--launchpad": Dock hazır olunca açılacak pencere
        public void SaveSettings() { SaveConfig(); }

        // Uygulama kütüphanesi Dock'a yapışık açılır: Launchpad simgesinin ortası ve Dock'un (görünürken) üst kenarı, WPF biriminde
        public bool LaunchpadAnchor(out double cx, out double top)
        {
            var ds = DockScreen; cx = ds.Left + ds.Width / 2; top = ds.Bottom - 90;
            try
            {
                if (bg == null || !bg.IsLoaded) return false;
                double shift = dockShift != null ? dockShift.Y : 0;   // otomatik gizliyken aşağı kaymış olabilir
                top = bg.PointToScreen(new Point(0, 0)).Y / dpi - shift;
                var e = pinned.FirstOrDefault(x => x.Kind == "launchpad");
                if (e != null && e.root != null && e.root.IsLoaded) cx = e.root.PointToScreen(new Point(e.root.ActualWidth / 2, 0)).X / dpi;
                else cx = bg.PointToScreen(new Point(bg.ActualWidth / 2, 0)).X / dpi;
                return true;
            }
            catch { return false; }
        }

        // Kütüphane açıkken otomatik gizlenen Dock da görünür kalsın
        bool libraryOpen;
        public void SetLibraryOpen(bool on)
        {
            libraryOpen = on;
            if (on) { peek = true; lastOver = DateTime.Now; }
            POINT p; N.GetCursorPos(out p);
            UpdateVisibility(p);
        }

        // Launchpad açıkken Dock onun üstünde görünsün (macOS'taki gibi)
        public void BringToFront()
        {
            // HWND_TOPMOST, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE: odağı Launchpad'den almadan en üste çık
            if (glass != null) N.SetWindowPos(glass.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            N.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            peek = false;
        }

        public DockWindow()
        {
            Directory.CreateDirectory(Dir);
            LoadConfig();
            selfPid = (uint)Process.GetCurrentProcess().Id;
            Title = "Frost Dock";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            AllowDrop = true;
            UseLayoutRounding = true;

            RecreateAll(false);

            // buzlu cam: Dock'un sahibi olan cam penceresi her zaman Dock'un hemen altında durur
            try
            {
                glass = new GlassWindow();
                glass.Show();
                glass.SetTheme(dark);
                Owner = glass;
            }
            catch (Exception ex) { Log("Cam penceresi açılamadı: " + ex.Message); glass = null; }

            SourceInitialized += OnSourceInit;
            Closed += OnClosed;
            PreviewMouseLeftButtonDown += OnLeftDown;
            PreviewMouseMove += OnMove;
            PreviewMouseLeftButtonUp += OnLeftUp;
            MouseRightButtonUp += OnRightUp;
            MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { var en = FindEntry(e.OriginalSource as DependencyObject); if (en != null && en.Kind == "app") { Launch(en.cfg); Bounce(en); } } };
            DragOver += OnDragOver;
            Drop += OnDrop;
            DragLeave += (s, e) => LiftTrash(false);

            animTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(80) };
            animTimer.Tick += (s, e) => AnimTick();
            scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            scanTimer.Tick += (s, e) =>
            {
                RefreshRunning();
                if (++scanCount % 6 == 0) RefreshTrash();
                if (scanCount % 11 == 0 && styler != null) styler.StyleAll();   // kaçan pencere kalmasın
            };
            watchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            watchTimer.Tick += (s, e) => WatchTick();

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.UserPreferenceChanged += OnPrefChanged;
        }

        // ---------------------------------------------------------- ayar dosyası
        void LoadConfig()
        {
            cfg = null;
            try
            {
                if (File.Exists(CfgPath))
                    cfg = new JavaScriptSerializer().Deserialize<DockConfig>(File.ReadAllText(CfgPath, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                Log("Ayar dosyası okunamadı, varsayılanlar kullanılıyor: " + ex.Message);
                try { File.Copy(CfgPath, CfgPath + ".bozuk", true); } catch { }
            }
            if (cfg == null) cfg = new DockConfig();
            if (cfg.items == null || cfg.items.Count == 0) { cfg.items = DefaultItems(); SaveConfig(); }
            if (cfg.launchpadHidden == null) cfg.launchpadHidden = new List<string>();
            if (cfg.launchpadRecent == null) cfg.launchpadRecent = new List<string>();
            if (cfg.launchpadPinned == null) cfg.launchpadPinned = new List<string>();
            MenuBarWindow.AnimateWindows = cfg.windowAnimations;
            MB.GlassMode = cfg.glassMode ?? "auto";
            cfg.iconSize = Math.Max(28, Math.Min(128, cfg.iconSize));
            cfg.magnifiedSize = Math.Max(cfg.iconSize, Math.Min(196, cfg.magnifiedSize));
            if (cfg.magnifyRange < 1) cfg.magnifyRange = 3.2;
        }

        void SaveConfig()
        {
            try { File.WriteAllText(CfgPath, Pretty(new JavaScriptSerializer().Serialize(cfg)), new UTF8Encoding(false)); }
            catch (Exception ex) { Log("Ayar kaydedilemedi: " + ex.Message); }
        }

        static List<DockItemConfig> DefaultItems()
        {
            var l = new List<DockItemConfig>();
            l.Add(new DockItemConfig { name = "Launchpad", kind = "launchpad" });
            l.Add(new DockItemConfig { name = L.T("Dosya Gezgini"), kind = "app", launch = "explorer.exe", exe = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") });
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string[][] exes = {
                new[] { "Firefox", System.IO.Path.Combine(pf, @"Mozilla Firefox\firefox.exe") },
                new[] { "Google Chrome", System.IO.Path.Combine(pf, @"Google\Chrome\Application\chrome.exe") },
                new[] { "Microsoft Edge", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe") },
            };
            int browsers = 0;
            foreach (var e in exes)
            {
                if (browsers >= 2) break;
                if (File.Exists(e[1])) { l.Add(new DockItemConfig { name = e[0], kind = "app", launch = e[1], exe = e[1] }); browsers++; }
            }
            string[][] apps = {
                new[] { "Spotify", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", null },
                new[] { "WhatsApp", "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App", null },
                new[] { "Claude", "com.squirrel.AnthropicClaude.claude", "claude.exe" },
                new[] { "Discord", "com.squirrel.Discord.Discord", "Discord.exe" },
            };
            foreach (var a in apps)
            {
                string p = "shell:AppsFolder\\" + a[1];
                IShellItem it = Shell.Item(p);
                if (it == null) continue;
                Marshal.ReleaseComObject(it);
                l.Add(new DockItemConfig { name = a[0], kind = "app", launch = p, aumid = a[1], exe = a[2] });
            }
            return l;
        }

        // ---------------------------------------------------------- tema
        static Brush Frozen(SolidColorBrush b) { b.Freeze(); return b; }
        static Brush B(string hex) { return Frozen((SolidColorBrush)new BrushConverter().ConvertFromString(hex)); }

        static bool SystemLight()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                return v == null || Convert.ToInt32(v) != 0;
            }
            catch { return true; }
        }

        void ApplyTheme()
        {
            dark = cfg.theme == "dark" || (cfg.theme != "light" && !SystemLight());
            if (cfg.glass)
            {
                // arkadaki cam penceresi bulanıklığı ve tonu verir; burada sadece ince bir parlaklık katmanı
                dockBg = B(dark ? "#0D000000" : "#14FFFFFF");
                dockBorder = B(dark ? "#E62B2B2D" : "#E6E2E2E4");   // camla aynı tonda kenar şeridi
            }
            else
            {
                dockBg = B(dark ? "#C82A2A2D" : "#CCF6F6F8");
                dockBorder = B(dark ? "#40FFFFFF" : "#B3FFFFFF");
            }
            if (glass != null) glass.SetTheme(dark);
            if (styler != null) styler.SetDark(dark);
            if (widgets != null) widgets.ApplyTheme();
            dotBrush = B(dark ? "#E6FFFFFF" : "#CC3A3A3C");
            labelBg = B(dark ? "#F22C2C2E" : "#F5F2F2F4");
            labelFg = B(dark ? "#FFF5F5F7" : "#FF1D1D1F");
            labelBorder = B(dark ? "#33FFFFFF" : "#1F000000");
            sepBrush = B(dark ? "#40FFFFFF" : "#30000000");
            string xaml = MenuXaml
                .Replace("{BG}", dark ? "#F52C2C2E" : "#FAF7F7F9")
                .Replace("{FG}", dark ? "#FFF2F2F2" : "#FF1D1D1F")
                .Replace("{BORDER}", dark ? "#33FFFFFF" : "#1A000000")
                .Replace("{SEP}", dark ? "#26FFFFFF" : "#1F000000")
                .Replace("#FF0A84FF", Accent.Hex(dark));
            menuRes = (ResourceDictionary)XamlReader.Parse(xaml);
        }

        const string MenuXaml = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Style x:Key='DockMenu' TargetType='ContextMenu'>
  <Setter Property='OverridesDefaultStyle' Value='True'/>
  <Setter Property='Template'><Setter.Value>
   <ControlTemplate TargetType='ContextMenu'>
    <Border Background='{BG}' BorderBrush='{BORDER}' BorderThickness='1' CornerRadius='9' Padding='5' Margin='12' RenderTransformOrigin='0.5,0'>
     <Border.RenderTransform><ScaleTransform ScaleX='1' ScaleY='1'/></Border.RenderTransform>
     <Border.Triggers>
      <EventTrigger RoutedEvent='FrameworkElement.Loaded'>
       <BeginStoryboard><Storyboard>
        <DoubleAnimation Storyboard.TargetProperty='Opacity' From='0' To='1' Duration='0:0:0.12'/>
        <DoubleAnimation Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleY)' From='0.94' To='1' Duration='0:0:0.16'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation>
        <DoubleAnimation Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleX)' From='0.97' To='1' Duration='0:0:0.16'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation>
       </Storyboard></BeginStoryboard>
      </EventTrigger>
     </Border.Triggers>
     <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='4' Direction='270' Opacity='0.28'/></Border.Effect>
     <StackPanel IsItemsHost='True'/>
    </Border>
   </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='DockMenuItem' TargetType='MenuItem'>
  <Setter Property='OverridesDefaultStyle' Value='True'/>
  <Setter Property='Foreground' Value='{FG}'/>
  <Setter Property='FontSize' Value='13'/>
  <Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/>
  <Setter Property='Template'><Setter.Value>
   <ControlTemplate TargetType='MenuItem'>
    <Border x:Name='b' Background='Transparent' CornerRadius='5' Padding='10,5,24,5' MinWidth='200'>
     <ContentPresenter ContentSource='Header' RecognizesAccessKey='False'/>
    </Border>
    <ControlTemplate.Triggers>
     <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='#FF0A84FF'/><Setter Property='Foreground' Value='White'/></Trigger>
     <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='DockSep' TargetType='Separator'>
  <Setter Property='OverridesDefaultStyle' Value='True'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1' Margin='10,4' Background='{SEP}'/></ControlTemplate></Setter.Value></Setter>
 </Style>
</ResourceDictionary>";

        // ---------------------------------------------------------- arayüz
        double BgHeight { get { return cfg.iconSize + DotH + Pad * 2; } }
        // Alta yapışık Dock: ekranın alt kenarına boşluksuz oturur, alt köşeleri düzdür
        bool Attached { get { return cfg.dockStyle != "floating"; } }
        double DockGap { get { return Attached ? 0 : cfg.bottomGap; } }
        CornerRadius BgRadius(double h) { double r = Math.Round(h * 0.3); return Attached ? new CornerRadius(r, r, 0, 0) : new CornerRadius(r); }
        double WinHeight { get { return Math.Max(cfg.magnifiedSize, cfg.iconSize * 1.6) + DotH + Pad * 2 + DockGap + 46; } }

        void BuildUi()
        {
            rootGrid = new Grid();
            dockGrid = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, DockGap) };
            dockShift = new TranslateTransform(0, shownState ? 0 : HiddenOffset);
            dockGrid.RenderTransform = dockShift;
            bg = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom, Height = BgHeight,
                CornerRadius = BgRadius(BgHeight),
                Background = dockBg, BorderBrush = dockBorder,
                BorderThickness = Attached ? new Thickness(cfg.glass ? GlassInset : 1, cfg.glass ? GlassInset : 1, cfg.glass ? GlassInset : 1, 0) : new Thickness(cfg.glass ? GlassInset : 1),
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 3, Direction = 270, Opacity = dark ? 0.55 : 0.25, Color = Colors.Black }
            };
            panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Pad, 0, Pad, Pad) };
            dockGrid.Children.Add(bg);
            dockGrid.Children.Add(panel);
            BuildGrip();

            overlay = new Canvas { IsHitTestVisible = false };
            labelText = new TextBlock { FontSize = 13, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), Foreground = labelFg };
            label = new Border
            {
                Child = labelText, Background = labelBg, BorderBrush = labelBorder, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 3, 10, 4), Opacity = 0,
                Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 270, Opacity = 0.2 }
            };
            overlay.Children.Add(label);
            labelShown = false;
            rootGrid.Children.Add(dockGrid);
            rootGrid.Children.Add(overlay);
            Content = rootGrid;
        }

        void RecreateAll(bool live)
        {
            ApplyTheme();
            BuildUi();
            pinned.Clear(); extras.Clear();
            foreach (var c in cfg.items) pinned.Add(CreateEntry(c, true));
            trash = CreateEntry(new DockItemConfig { name = L.T("Çöp Kutusu"), kind = "trash" }, false);
            CreateDownloads();
            minis.Clear();
            if (lastWins != null) SyncMinis(lastWins);
            RebuildPanel();
            Reposition();
            if (live) { SetAppBarPos(); RefreshRunning(); foreach (var b in Bars) b.ApplyTheme(); }
        }

        DockEntry CreateEntry(DockItemConfig c, bool isPinned)
        {
            var e = new DockEntry { cfg = c, pinned = isPinned, size = cfg.iconSize };
            e.bounce = new TranslateTransform();
            e.pulse = new ScaleTransform(1, 1);
            e.tilt = new RotateTransform(0);
            var tg = new TransformGroup(); tg.Children.Add(e.pulse); tg.Children.Add(e.tilt); tg.Children.Add(e.bounce);
            e.img = new Image { Source = IconFor(c), Width = e.size, Height = e.size, Stretch = Stretch.Uniform, RenderTransform = tg, RenderTransformOrigin = new Point(0.5, 1), VerticalAlignment = VerticalAlignment.Bottom };
            RenderOptions.SetBitmapScalingMode(e.img, BitmapScalingMode.HighQuality);
            e.dot = new Ellipse { Width = 4, Height = 4, Fill = dotBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
            e.root = new Grid { Width = e.size, Margin = new Thickness(Gap / 2, 0, Gap / 2, 0), Background = HitBrush, Tag = e, VerticalAlignment = VerticalAlignment.Bottom };
            e.root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            e.root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(DotH) });
            Grid.SetRow(e.img, 0); Grid.SetRow(e.dot, 1);
            e.root.Children.Add(e.img); e.root.Children.Add(e.dot);
            return e;
        }

        ImageSource IconFor(DockItemConfig c)
        {
            string k = c.kind ?? "app";
            if (k == "launchpad") return LaunchpadIcon();
            if (k == "trash") return Shell.TrashIcon() ?? PlaceholderIcon();
            if (k == "downloads") return DownloadsIcon() ?? PlaceholderIcon();
            if (k == "minwin") return PlaceholderIcon();
            ImageSource img = null;
            if (!string.IsNullOrEmpty(c.aumid)) img = Shell.Icon("shell:AppsFolder\\" + c.aumid, true);
            if (img == null && !string.IsNullOrEmpty(c.exe) && File.Exists(c.exe)) img = Shell.FileIcon(c.exe, 0, true);
            if (img == null && !string.IsNullOrEmpty(c.exe) && File.Exists(c.exe)) img = Shell.Icon(c.exe, true);
            if (img == null) img = Shell.Icon(c.launch, true);
            if (img == null && !string.IsNullOrEmpty(c.launch) && !c.launch.Contains("\\")) img = Shell.Icon(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), c.launch), true);
            if (img != null && k == "app") img = IconStyle.Tile(img, cfg.dockIconStyle, dark, (c.aumid ?? c.exe ?? c.launch ?? c.name));
            return img ?? PlaceholderIcon();
        }

        static ImageSource launchpadIcon, placeholderIcon;
        static ImageSource LaunchpadIcon()
        {
            if (launchpadIcon != null) return launchpadIcon;
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            var bgb = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#FF6E6E78"), (Color)ColorConverter.ConvertFromString("#FF2E2E34"), 90);
            g.Children.Add(new GeometryDrawing(bgb, new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 1), new RectangleGeometry(new Rect(8, 8, 84, 84), 20, 20)));
            string[] cols = { "#FF5F57", "#FEBC2E", "#28C840", "#0A84FF", "#BF5AF2", "#FF9F0A", "#64D2FF", "#FF375F", "#30D158" };
            for (int i = 0; i < 9; i++)
            {
                double x = 22 + (i % 3) * 20, y = 22 + (i / 3) * 20;
                g.Children.Add(new GeometryDrawing((Brush)new BrushConverter().ConvertFromString(cols[i]), null, new RectangleGeometry(new Rect(x, y, 15, 15), 4, 4)));
            }
            var di = new DrawingImage(g); di.Freeze();
            return launchpadIcon = di;
        }

        static ImageSource PlaceholderIcon()
        {
            if (placeholderIcon != null) return placeholderIcon;
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(142, 142, 147)), null, new RectangleGeometry(new Rect(10, 10, 80, 80), 18, 18)));
            var di = new DrawingImage(g); di.Freeze();
            return placeholderIcon = di;
        }

        void RebuildPanel()
        {
            panel.Children.Clear();
            layout.Clear();
            baseTotal = 0;
            foreach (var e in pinned) AddSlot(e);
            if (extras.Count > 0) { AddSeparator(); foreach (var e in extras) AddSlot(e); }
            AddSeparator();
            foreach (var e in minis) AddSlot(e);
            if (downloads != null) AddSlot(downloads);
            AddSlot(trash);
            foreach (var e in pinned.Concat(extras)) e.dot.Opacity = e.wins.Count > 0 ? 1 : 0;
        }

        void AddSlot(DockEntry e)
        {
            double w = cfg.iconSize + Gap;
            layout.Add(new Slot { entry = e, center = baseTotal + w / 2 });
            baseTotal += w;
            panel.Children.Add(e.root);
        }


        void Reposition()
        {
            var ds = DockScreen;
            Left = ds.Left; Width = ds.Width; Height = WinHeight; Top = ds.Bottom - WinHeight;
        }

        // ---------------------------------------------------------- pencere kancası / görev çubuğu / appbar
        void OnSourceInit(object sender, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            int ex = N.GetWindowLong(hwnd, -20);
            N.SetWindowLong(hwnd, -20, ex | 0x80 | 0x08000000);   // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            MB.ExcludeFromPeek(hwnd);   // sağ alt köşe önizlemesinde Dock görünür kalsın
            var src = HwndSource.FromHwnd(hwnd);
            src.AddHook(WndProc);
            if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            abMsg = N.RegisterWindowMessage("FrostDockAppBar");
            tbCreatedMsg = N.RegisterWindowMessage("TaskbarCreated");
            if (cfg.hideTaskbar) HideTaskbar();
            RegisterAppBar();
            RefreshRunning();
            animTimer.Start(); scanTimer.Start(); watchTimer.Start();
            try
            {
                launchpad = new LaunchpadWindow(this);
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => launchpad.Preload()));
                InstallHotkey();
            }
            catch (Exception lpEx) { Log("Launchpad oluşturulamadı: " + lpEx); }
            InstallLayoutHotkeys();
            try { styler = new WindowStyler(selfPid); if (cfg.windowStyle) styler.Enable(dark); }
            catch (Exception stEx) { Log("Pencere stili başlatılamadı: " + stEx.Message); }
            try { groups = new GroupManager(this); }
            catch (Exception grEx) { Log("Pencere grupları başlatılamadı: " + grEx.Message); }
            if (cfg.menuBar) StartMenuBar();
            try { preview = new PreviewWindow(this); }
            catch (Exception pvEx) { Log("Önizleme penceresi oluşturulamadı: " + pvEx.Message); }
            try { corner = new CornerWindow(this); corner.Show(); }
            catch (Exception cnEx) { Log("Köşe algılayıcısı başlatılamadı: " + cnEx.Message); corner = null; }
            SetDesktopStacks(cfg.desktopStacks, false);
            SetWidgets(cfg.widgets, false);
            try { focus = new FocusTimer(this); } catch (Exception fEx) { Log("Odak zamanlayıcısı: " + fEx.Message); }
            if (cfg.clipboardHistory) { try { clip = new ClipboardHistory(this); } catch (Exception cEx) { Log("Pano geçmişi: " + cEx.Message); } }
            try { wallpaper = new DynamicWallpaper(this); wallpaper.Apply(false); } catch (Exception wEx) { Log("Dinamik duvar kâğıdı: " + wEx.Message); }
            Accent.Enabled = cfg.accentWallpaper;
            Accent.Refresh(this, OnAccentChanged);
            FrostPanel.MotionEnabled = cfg.panelMotion;
            if (cfg.screenCorners) SetScreenCorners(true);
            if ((cfg.liveWallpaper ?? "off") != "off") Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => SetLiveWallpaper(cfg.liveWallpaper)));
            if (cfg.startupGreeting && StartupAction == null && GreetingWindow.ShouldShowAtStartup()) ShowGreeting(null);
            try { minimizeFx = new MinimizeEffect(this); if (cfg.minimizeAnim) minimizeFx.Enable(); } catch (Exception mEx) { Log("Küçültme animasyonu: " + mEx.Message); }
            try { dragSnap = new DragSnap(this); if (cfg.dragSnap) dragSnap.Enable(); } catch (Exception dsEx) { Log("Kenara yerleştirme: " + dsEx.Message); }
            if (cfg.focusDim) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => SetFocusDim(true)));
            try { Reminders.Start(this); } catch (Exception rEx) { Log("Hatırlatıcılar: " + rEx.Message); }
            try { SystemHud.Start(this); } catch (Exception hEx) { Log("Ses göstergesi: " + hEx.Message); }
            try { CalendarEvents.Start(this); } catch (Exception ceEx) { Log("Takvim etkinlikleri: " + ceEx.Message); }
            try { battery = new BatteryWatch(this); } catch (Exception bEx) { Log("Pil uyarıları: " + bEx.Message); }
            try { screensaver = new Screensaver(this); } catch (Exception sEx) { Log("Ekran koruyucu: " + sEx.Message); }
            try { assigner = new DesktopAssigner(this); } catch (Exception aEx) { Log("Masaüstü kuralları: " + aEx.Message); }
            try { badges = new DockBadges(this); } catch (Exception dEx) { Log("Dock rozetleri: " + dEx.Message); }
            if (cfg.stageManager) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => SetStageManager(true)));
            InstallLayoutHotkeys();
            if (StartupAction == "--settings") Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(OpenSettings));
            else if (StartupAction == "--launchpad") Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ToggleLaunchpad));
            else if (StartupAction != null && PanelArgs.ContainsKey(StartupAction)) { int pa = PanelArgs[StartupAction]; Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => PanelTest(pa))); }
            StartupAction = null;
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x21) { handled = true; return (IntPtr)3; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            if (msg == 0x8001 && launchpad != null) { launchpad.Toggle(); handled = true; return IntPtr.Zero; }   // Frost.exe --launchpad
            if (msg == 0x8002) { OpenSettings(); handled = true; return IntPtr.Zero; }                            // Frost.exe --settings
            if (msg == 0x8003 && stacks != null) { stacks.OpenStack(w.ToInt32()); handled = true; return IntPtr.Zero; }   // test: yığın panelini aç
            if (msg == 0x8004 && groups != null) { GroupTest(w.ToInt32(), l); handled = true; return IntPtr.Zero; }        // test: pencere grubu komutları
            if (msg == 0x312 && w.ToInt64() == 1 && launchpad != null) { launchpad.Toggle(); handled = true; return IntPtr.Zero; }   // WM_HOTKEY
            if (msg == 0x312 && w.ToInt64() >= 10 && w.ToInt64() < 10 + LayoutKeys.Length) { OnLayoutHotkey((int)w.ToInt64()); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == WidgetsHotkeyId) { if (widgets != null) widgets.ToggleFront(); handled = true; return IntPtr.Zero; }
            if (msg == 0x8005) { PanelTest(w.ToInt32()); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == SpotlightHotkeyId) { ToggleSpotlight(); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == MissionHotkeyId) { ToggleMissionControl(); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == ClipHotkeyId) { ShowClipboard(); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == TopmostHotkeyId) { ToggleTopmost(IntPtr.Zero); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == StageHotkeyId) { ToggleStageManager(); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == DimHotkeyId) { ToggleFocusDim(); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() >= ShotHotkeyId && w.ToInt64() <= ShotHotkeyId + 2) { StartScreenshot(new[] { "full", "region", "menu" }[w.ToInt32() - ShotHotkeyId]); handled = true; return IntPtr.Zero; }
            if (msg == 0x312 && w.ToInt64() == StacksHotkeyId) { if (stacks != null) stacks.ToggleFront(); handled = true; return IntPtr.Zero; }
            if (msg == abMsg && w.ToInt64() == 1) SetAppBarPos();   // ABN_POSCHANGED
            if (msg == tbCreatedMsg)
            {
                abRegistered = false;
                Dispatcher.BeginInvoke(new Action(() => { if (cfg.hideTaskbar) HideTaskbar(); RegisterAppBar(); }));
            }
            return IntPtr.Zero;
        }

        APPBARDATA Abd() { return new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = hwnd }; }

        void RegisterAppBar()
        {
            if (!cfg.reserveSpace || cfg.autoHide == "always") { UnregisterAppBar(); return; }
            if (abRegistered || hwnd == IntPtr.Zero) return;
            var d = Abd(); d.uCallbackMessage = abMsg;
            N.SHAppBarMessage(0, ref d);   // ABM_NEW
            abRegistered = true;
            SetAppBarPos();
        }

        void SetAppBarPos()
        {
            if (!abRegistered) return;
            var m = DockMonitor;
            int reserve = (int)Math.Round((BgHeight + DockGap + (Attached ? 0 : 4)) * dpi);
            var d = Abd(); d.uEdge = 3;
            d.rc = new RECT { Left = m.Left, Right = m.Right, Bottom = m.Bottom, Top = m.Bottom - reserve };
            N.SHAppBarMessage(2, ref d);   // ABM_QUERYPOS
            d.rc.Top = d.rc.Bottom - reserve;
            N.SHAppBarMessage(3, ref d);   // ABM_SETPOS
        }

        void UnregisterAppBar()
        {
            if (!abRegistered) return;
            var d = Abd();
            N.SHAppBarMessage(1, ref d);   // ABM_REMOVE
            abRegistered = false;
        }

        void HideTaskbar()
        {
            IntPtr tray = N.FindTaskbar();
            if (tray == IntPtr.Zero) return;
            var d = Abd(); d.hWnd = tray;
            int st = (int)N.SHAppBarMessage(4, ref d);   // ABM_GETSTATE
            if (cfg.savedTaskbarState < 0) { cfg.savedTaskbarState = st; SaveConfig(); }
            d.lParam = (IntPtr)(st | 1);                 // ABS_AUTOHIDE
            N.SHAppBarMessage(10, ref d);                // ABM_SETSTATE
            N.ShowWindow(tray, 0);
            foreach (var t in N.SecondaryTaskbars()) N.ShowWindow(t, 0);   // diğer ekranlarınkiler (otomatik gizleme ayarı hepsinde ortak)
        }

        void ShowTaskbar()
        {
            IntPtr tray = N.FindTaskbar();
            if (tray != IntPtr.Zero)
            {
                if (cfg.savedTaskbarState >= 0)
                {
                    var d = Abd(); d.hWnd = tray; d.lParam = (IntPtr)cfg.savedTaskbarState;
                    N.SHAppBarMessage(10, ref d);
                }
                N.ShowWindow(tray, 5);
            }
            foreach (var t in N.SecondaryTaskbars()) N.ShowWindow(t, 5);
            cfg.savedTaskbarState = -1;
            SaveConfig();
        }

        public void EmergencyRestore()
        {
            try { UnregisterAppBar(); } catch { }
            try { ShowTaskbar(); } catch { }
        }

        void OnClosed(object sender, EventArgs e)
        {
            Log("Dock kapandı. Kapatan yer:" + Environment.NewLine + Environment.StackTrace);
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.UserPreferenceChanged -= OnPrefChanged;
            try { RemoveHotkey(); RemoveLayoutHotkeys(); } catch { }
            StopMenuBar();
            EmergencyRestore();
            try { if (glass != null) glass.Close(); } catch { }
            try { if (preview != null) { preview.HidePreview(); preview.Close(); } } catch { }
            try { if (switcher != null) { switcher.Cancel(); switcher.Close(); } } catch { }
            try { if (groups != null) groups.Shutdown(); } catch { }  // grup kenarlıkları sıfırlanır
            try { if (styler != null) styler.Disable(); } catch { }   // tüm pencereler Windows varsayılanına döner
            try { if (corner != null) corner.Shutdown(); } catch { }  // kenara kaymış pencereler yerine döner
            try { if (clip != null) clip.Dispose(); } catch { }
            try { if (wallpaper != null) wallpaper.Shutdown(); } catch { }
            try { if (widgets != null) widgets.Shutdown(); } catch { }  // notlar kaydedilir
            try { if (stacks != null) stacks.Shutdown(); } catch { }  // masaüstü simgeleri geri açılır
            try { if (stage != null) { stage.Disable(); stage.Close(); } } catch { }   // kenardaki pencereler geri açılır
            try { if (screensaver != null) screensaver.Stop(); } catch { }
            try { if (battery != null) battery.Stop(); } catch { }
            try { if (assigner != null) assigner.Stop(); } catch { }
            try { if (badges != null) badges.Stop(); } catch { }
            try { if (minimizeFx != null) minimizeFx.Disable(); } catch { }   // Windows'un kendi animasyonu geri gelir
            try { if (dragSnap != null) dragSnap.Disable(); } catch { }       // Windows'un kenara yerleştirmesi geri gelir
            try { if (dim != null) { dim.Disable(); dim.Close(); } } catch { }
            try { if (cfg.windowsAccent) WindowsAccent.Restore(); } catch { }
            try { corners.Disable(); } catch { }
            StopDownloadsWatch();
            try { if (live != null) { live.Stop(); live = null; } } catch { }
        }

        void OnDisplayChanged(object s, EventArgs e)
        {
            N.ResetMonitors();
            Dispatcher.BeginInvoke(new Action(() => { N.ResetMonitors(); if (cfg.menuBar && Bars.Any()) { StopMenuBar(); StartMenuBar(); } foreach (var t in N.SecondaryTaskbars()) if (cfg.hideTaskbar) N.ShowWindow(t, 0); Reposition(); SetAppBarPos(); if (corner != null) corner.Reposition(); if (stacks != null) stacks.Reposition(); if (widgets != null) widgets.Reposition(); corners.Reposition(); if (live != null && live.NeedsRebuild) SetLiveWallpaper(cfg.liveWallpaper); }));
        }

        void OnPrefChanged(object s, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.General)
                Dispatcher.BeginInvoke(new Action(() => Accent.Refresh(this, OnAccentChanged)));
            if (cfg.theme != "auto") return;
            Dispatcher.BeginInvoke(new Action(() => { if (dark == SystemLight()) RecreateAll(true); }));
        }

        // ---------------------------------------------------------- zamanlayıcılar
        void WatchTick()
        {
            IntPtr fg = N.GetForegroundWindow();
            if (!IsShellOrSelf(fg)) lastFg = fg;
            if (WindowState != WindowState.Normal) { WindowState = WindowState.Normal; Reposition(); }   // "Masaüstünü göster" vb. küçültmelere karşı
            IntPtr tray = N.FindTaskbar();
            taskbarRevealed = tray != IntPtr.Zero && (DateTime.Now < revealUntil || (fg == tray && revealUntil > DateTime.MinValue));
            if (!taskbarRevealed) revealUntil = DateTime.MinValue;
            if (cfg.hideTaskbar && !taskbarRevealed && tray != IntPtr.Zero && N.IsWindowVisible(tray)) N.ShowWindow(tray, 0);
            if (cfg.hideTaskbar && !taskbarRevealed) foreach (var t in N.SecondaryTaskbars()) if (N.IsWindowVisible(t)) N.ShowWindow(t, 0);
            bool fsAny = IsFullscreen(fg);
            fsActive = fsAny && hwnd != IntPtr.Zero && N.MonitorFromWindow(fg, 2) == N.MonitorFromWindow(hwnd, 2);
            overlapActive = cfg.autoHide == "smart" && !fsActive && Overlaps(fg);
            if (++abCheck % 5 == 0) CheckAppBar();
            foreach (var b in Bars) b.Watch(fg, fsAny);
            if (cfg.focusDimWithTimer && !cfg.focusDim && focus != null)   // odak oturumu sürerken otomatik karartma
            {
                bool want = focus.Running && !focus.IsBreak;
                if (want && !FocusDimOn) { dimByTimer = true; ApplyDim(true); }
                else if (!want && dimByTimer) { dimByTimer = false; ApplyDim(false); }
            }
            if (stacks != null) stacks.Watch(fg);
            if (groups != null) groups.Watch(fg);
            if (corners.On && ++cornersTop % 5 == 0) corners.Tick(fsActive);
            if (corner != null)
            {
                corner.Watch(fg);
                if (++cornerTop % 10 == 0) corner.BringToTop();   // Dock/menü çubuğu en üste çıkınca köşe altında kalmasın
            }
        }

        CornerWindow corner;
        int cornerTop, cornersTop;
        readonly ScreenCorners corners = new ScreenCorners();
        LiveWallpaper live;
        DesktopStacks stacks;
        SpotlightWindow spotlight;
        FolderStackWindow folderStack;
        QuickLookWindow quickLook;
        BatteryWatch battery;
        Screensaver screensaver;
        DesktopAssigner assigner;
        DockBadges badges;
        StageManager stage;

        public IEnumerable<DockEntry> AllEntries
        {
            get { foreach (var e in pinned) yield return e; foreach (var e in extras) yield return e; if (trash != null) yield return trash; }
        }

        public bool StageOn { get { return stage != null && stage.On; } }

        MinimizeEffect minimizeFx;
        DragSnap dragSnap;

        public void SetDragSnap(bool on)
        {
            cfg.dragSnap = on; SaveConfig();
            if (dragSnap == null) return;
            if (on) dragSnap.Enable(); else dragSnap.Disable();
        }
        FocusDim dim;
        bool dimByTimer;

        public void SkipMinimizeAnim(IntPtr h) { if (minimizeFx != null && minimizeFx.On) minimizeFx.Skip(h); }

        public void SetMinimizeAnim(bool on)
        {
            cfg.minimizeAnim = on; SaveConfig();
            if (minimizeFx == null) return;
            if (on) minimizeFx.Enable(); else minimizeFx.Disable();
        }

        public void OnLiveAccent() { OnAccentChanged(); }

        // ---------------------------------------------------------- ekran havası
        public void SetScreenCorners(bool on)
        {
            if (cfg.screenCorners != on) { cfg.screenCorners = on; SaveConfig(); }
            try { if (on) corners.Enable(cfg.screenCornerRadius); else corners.Disable(); } catch (Exception ex) { Log("Ekran köşeleri: " + ex.Message); }
        }

        public void SetScreenCornerRadius(int r) { cfg.screenCornerRadius = r; SaveConfig(); if (cfg.screenCorners) corners.Enable(r); }

        public void SetMenuBarWallpaper(bool on) { cfg.menuBarWallpaper = on; SaveConfig(); foreach (var b in Bars) b.ApplyTheme(); }

        public void SetPanelMotion(bool on) { cfg.panelMotion = on; SaveConfig(); FrostPanel.MotionEnabled = on; }

        public bool LiveWallpaperEmbedded { get { return live != null && live.Embedded; } }

        public void SetLiveWallpaper(string kind)
        {
            kind = kind ?? "off";
            if (cfg.liveWallpaper != kind) { cfg.liveWallpaper = kind; SaveConfig(); }
            if (live != null) { live.Stop(); live = null; }
            if (kind == "off") { OnAccentChanged(); return; }
            try { live = new LiveWallpaper(this, kind); live.Start(); if (!live.Embedded) Log("Canlı duvar kâğıdı masaüstüne yerleşemedi"); }
            catch (Exception ex) { Log("Canlı duvar kâğıdı: " + ex); live = null; }
            if (kind == "drift") OnAccentChanged();
        }

        public void ShowGreeting(Rect? bounds)
        {
            try { new GreetingWindow(bounds).Show(); } catch (Exception ex) { Log("Karşılama: " + ex.Message); }
        }

        void OnAccentChanged()
        {
            IconStyle.Clear();
            RecreateAll(true);
            if (cfg.windowsAccent && cfg.accentWallpaper) WindowsAccent.Apply(Accent.Get(dark));
        }

        public void SetAccentWallpaper(bool on)
        {
            cfg.accentWallpaper = on; SaveConfig();
            Accent.Enabled = on;
            OnAccentChanged();
            if (!on && cfg.windowsAccent) WindowsAccent.Restore();
        }

        public void SetWindowsAccent(bool on)
        {
            cfg.windowsAccent = on; SaveConfig();
            if (on) WindowsAccent.Apply(Accent.Get(dark)); else WindowsAccent.Restore();
        }

        public void SetIconStyle(string style) { cfg.dockIconStyle = style; SaveConfig(); IconStyle.Clear(); RecreateAll(true); }

        public bool FocusDimOn { get { return dim != null && dim.On; } }

        public void SetFocusDim(bool on)
        {
            cfg.focusDim = on; SaveConfig();
            dimByTimer = false;
            ApplyDim(on);
        }

        void ApplyDim(bool on)
        {
            try
            {
                if (on) { if (dim == null) dim = new FocusDim(this); dim.Enable(cfg.focusDimBlur); }
                else if (dim != null) dim.Disable();
            }
            catch (Exception ex) { Log("Odak karartma: " + ex.Message); }
        }

        public void ToggleFocusDim() { SetFocusDim(!FocusDimOn); }

        public void SetFocusDimBlur(bool on) { cfg.focusDimBlur = on; SaveConfig(); if (FocusDimOn) dim.Enable(on); }

        // Ekran piksellerinde, pencerenin Dock'taki simgesinin yeri (Dock gizliyse ekranın alt kenarı)
        public Rect IconRectFor(IntPtr h)
        {
            var dm = DockMonitor;
            double sw = dm.Right, sh = dm.Bottom;
            double size = cfg.iconSize * dpi;
            try
            {
                foreach (var e in minis.Concat(AllEntries))
                {
                    if (!(e.minH == h || e.wins.Any(w => w.h == h)) || e.img == null || !e.img.IsVisible) continue;
                    var p = e.img.PointToScreen(new Point(0, 0));
                    double s2 = e.img.ActualWidth * dpi;
                    double y = Math.Min(p.Y, sh - s2 - 4 * dpi);
                    return new Rect(p.X, y, s2, s2);
                }
            }
            catch { }
            return new Rect(sw / 2 - size / 2, sh - size - 4 * dpi, size, size);
        }

        public void SetStageManager(bool on) { SetStageManager(on, 0); }

        void SetStageManager(bool on, uint onlyPid)
        {
            if (onlyPid == 0) { cfg.stageManager = on; SaveConfig(); }
            try
            {
                if (on) { if (stage == null) stage = new StageManager(this); stage.Enable(onlyPid); }
                else if (stage != null) stage.Disable();
            }
            catch (Exception ex) { Log("Sahne Yöneticisi: " + ex); }
        }

        public void ToggleStageManager()
        {
            bool on = !StageOn;
            SetStageManager(on);
            FrostToast.Show(this, "\uE737", L.T("Sahne Yöneticisi", "Stage Manager"), on ? L.T("Açık: öndeki pencere sahnede, diğerleri solda.", "On: the front window takes the stage, the rest wait on the left.") : L.T("Kapalı: tüm pencereler geri açıldı.", "Off: all windows are back."), null, 3, false);
        }

        public void ToggleTopmost(IntPtr h)
        {
            if (h == IntPtr.Zero) h = N.GetForegroundWindow();
            if (IsShellOrSelf(h)) { var top = WinScan.Scan(selfPid).FirstOrDefault(x => !N.IsIconic(x.h)); if (top != null) h = top.h; }   // Spotlight'tan çağrıldıysa en üstteki pencere
            if (IsShellOrSelf(h) || !N.IsWindowVisible(h)) return;
            bool on = AlwaysOnTop.Toggle(h);
            var sb = new StringBuilder(256); N.GetWindowText(h, sb, 256);
            FrostToast.Show(this, on ? "\uE718" : "\uE77A", on ? L.T("Her zaman üstte", "Always on top") : L.T("Artık üstte değil", "No longer on top"), sb.ToString(), null, 2, false);
        }

        public void SaveNotes() { try { if (widgets != null) widgets.SaveNotes(); } catch { } }
        public void ShowScreensaver() { if (screensaver != null) screensaver.ShowNow(); }
        CalendarPanel calendar;
        DateTime qlRefreshAt;

        public void ToggleCalendar()
        {
            try { if (calendar == null) calendar = new CalendarPanel(this); calendar.Toggle(); }
            catch (Exception ex) { Log("Takvim paneli: " + ex); }
        }

        IntPtr QuickLookHook(KBDLLHOOKSTRUCT k, bool down)
        {
            if (!down) return IntPtr.Zero;
            bool mods = ((N.GetAsyncKeyState(0x11) | N.GetAsyncKeyState(0x12) | N.GetAsyncKeyState(0x10) | N.GetAsyncKeyState(0x5B) | N.GetAsyncKeyState(0x5C)) & 0x8000) != 0;
            if (quickLook != null && quickLook.IsVisible)
            {
                if ((k.vkCode == 0x20 || k.vkCode == 0x1B) && !mods) { Dispatcher.BeginInvoke(new Action(quickLook.HideLook)); return (IntPtr)1; }
                if (k.vkCode >= 0x21 && k.vkCode <= 0x28)   // ok tuşları / Page / Home / End: seçim değişince önizleme de değişsin
                {
                    qlRefreshAt = DateTime.Now;
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
                    t.Tick += (s, e) => { t.Stop(); if (quickLook != null) quickLook.Refresh(); };
                    t.Start();
                }
                return IntPtr.Zero;
            }
            if (k.vkCode == 0x20 && !mods)
            {
                IntPtr fg;
                if (QuickLookWindow.ExplorerListFocused(out fg))
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (quickLook == null) quickLook = new QuickLookWindow(this);
                            if (!quickLook.Open(fg)) SendCombo(0x20);   // seçim yoksa Boşluk Gezgin'e normal ulaşsın
                        }
                        catch (Exception ex) { Log("Hızlı Bakış: " + ex.Message); }
                    }));
                    return (IntPtr)1;
                }
            }
            return IntPtr.Zero;
        }
        ControlCenterWindow controlCenter;
        MissionControlWindow mission;
        ClipboardHistory clip;
        ClipboardWindow clipWin;
        FocusTimer focus;
        DynamicWallpaper wallpaper;
        public FocusTimer FocusClock { get { return focus; } }
        public ClipboardHistory ClipHistory { get { return clip; } }

        public List<LpApp> LaunchpadApps
        {
            get
            {
                if (launchpad == null) return null;
                var l = new List<LpApp>();
                foreach (var a in launchpad.Apps) { if (a.isFolder) l.AddRange(a.children.Where(c => !c.isFolder)); else l.Add(a); }
                return l;
            }
        }

        public void ToggleSpotlight()
        {
            try { if (spotlight == null) spotlight = new SpotlightWindow(this); spotlight.Toggle(); }
            catch (Exception ex) { Log("Spotlight: " + ex); }
        }

        public void ToggleControlCenter()
        {
            try { if (controlCenter == null) controlCenter = new ControlCenterWindow(this); controlCenter.Toggle(); }
            catch (Exception ex) { Log("Kontrol Merkezi: " + ex); }
        }

        public void ToggleMissionControl()
        {
            try { if (mission == null) mission = new MissionControlWindow(this); mission.Toggle(); }
            catch (Exception ex) { Log("Görev Kontrolü: " + ex); }
        }

        public void ShowClipboard()
        {
            try
            {
                if (clip == null) { Process.Start(new ProcessStartInfo("ms-settings:clipboard") { UseShellExecute = true }); return; }
                if (clipWin == null) clipWin = new ClipboardWindow(this, clip);
                clipWin.Open();
            }
            catch (Exception ex) { Log("Pano: " + ex); }
        }

        public void SetClipboardHistory(bool on)
        {
            cfg.clipboardHistory = on; SaveConfig();
            if (on && clip == null) { try { clip = new ClipboardHistory(this); } catch (Exception ex) { Log("Pano geçmişi: " + ex.Message); } }
            else if (!on && clip != null) { clip.Dispose(); clip = null; if (clipWin != null) { clipWin.Close(); clipWin = null; } }
            InstallLayoutHotkeys();
        }

        public void StartScreenshot(string mode) { Screenshots.Start(this, mode); }

        public void SetWallpaper() { if (wallpaper != null) wallpaper.Apply(true); }
        public DynamicWallpaper Wallpaper { get { return wallpaper; } }

        public void RunCornerAction(string a)
        {
            switch (a)
            {
                case "mission": ToggleMissionControl(); break;
                case "launchpad": ToggleLaunchpad(); break;
                case "spotlight": ToggleSpotlight(); break;
                case "control": ToggleControlCenter(); break;
                case "desktop": if (corner != null) corner.ToggleDesktop(); break;
                case "lock": try { MB.LockWorkStation(); } catch { } break;
                case "notifications": SendCombo(0x5B, 0x4E); break;
            }
        }

        // Ekran test komutları: 0x8005 wParam ile panel açar (1 Spotlight, 2 Kontrol Merkezi, 3 Görev Kontrolü, 4 Pano, 5 ekran görüntüsü araç çubuğu, 6 çalışma alanı kaydet)
        void PanelTest(int which)
        {
            if (Environment.GetEnvironmentVariable("FROST_DEBUG") != null || File.Exists(System.IO.Path.Combine(Dir, "test-query.txt"))) Log("Panel testi: " + which);
            switch (which)
            {
                case 1: ToggleSpotlight(); break;
                case 2: ToggleControlCenter(); break;
                case 3: ToggleMissionControl(); break;
                case 4: ShowClipboard(); break;
                case 5: StartScreenshot("menu"); break;
                case 6: Workspaces.SaveWithPrompt(this); break;
                case 7: ToggleCalendar(); break;
                case 15:   // test: Hızlı Bakış'ı test-query.txt içindeki dosyayla aç
                    try { if (quickLook == null) quickLook = new QuickLookWindow(this); string qp = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")); if (quickLook.IsVisible && qp == "") quickLook.HideLook(); else quickLook.ShowPath(qp); } catch (Exception ex) { Log("Hızlı Bakış testi: " + ex); }
                    break;
                case 16:   // test: Sahne Yöneticisi yalnızca test-query.txt'deki süreç kimliğinin pencereleriyle; boşsa kapat
                    try { string tp = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim(); if (tp == "") SetStageManager(false, 0); else SetStageManager(true, uint.Parse(tp)); } catch (Exception ex) { Log("Sahne testi: " + ex); }
                    if (stage != null) Log("Sahne: " + stage.Debug());
                    break;
                case 22: if (stage != null) { Log("Sahne: " + stage.Debug()); stage.TestBring(0); } break;
                case 23: case 24:   // test: test-query.txt'deki pencereyle küçültme animasyonu (pencere küçülmez)
                    try { var gh = new IntPtr(long.Parse(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim())); if (minimizeFx != null) minimizeFx.Test(gh, which == 24); Log("Simge yeri: " + IconRectFor(gh)); } catch (Exception ex) { Log("Animasyon testi: " + ex); }
                    break;
                case 25: ApplyDim(true); break;
                case 26: ApplyDim(false); break;
                case 28:   // test: Dock simgelerini bir şeride çizip kaydet
                    try
                    {
                        var dv = new DrawingVisual(); int n = 0;
                        using (var dc = dv.RenderOpen()) { dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x30)), null, new Rect(0, 0, 80 * pinned.Count + 20, 100)); foreach (var e in pinned) dc.DrawImage(e.img.Source, new Rect(10 + 80 * n++, 14, 72, 72)); }
                        var rtb = new RenderTargetBitmap(80 * pinned.Count + 20, 100, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
                        using (var fs = File.Create(System.IO.Path.Combine(Dir, "icons-test.png"))) enc.Save(fs);
                    }
                    catch (Exception ex) { Log("Simge testi: " + ex.Message); }
                    break;
                case 27: Log("Vurgu rengi: " + Accent.Hex(true) + " / " + Accent.Hex(false) + ", menü çubuğu koyu: " + Accent.TopDark); break;
                case 34: OpenSettings("appearance"); break;
                case 40: if (corner != null) corner.TestPeek(true); break;
                case 41: if (corner != null) corner.TestPeek(false); break;
                case 42: SetPeekReveal(true); Log("reveal: want=" + WantHidden + " shown=" + shownState + " visible=" + IsVisible); break;
                case 43: SetPeekReveal(false); break;
                case 45: SystemHud.ShowVolume(Audio.Level, Audio.Muted); break;
                case 55: { DragSnap.Zone z; Enum.TryParse(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim(), out z); if (dragSnap != null) dragSnap.TestShow(z); break; }   // test: önizleme çerçevesi
                case 56:   // test: "hwnd,bölge" ile kendi test penceremizi yerleştir
                    {
                        var a = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim().Split(',');
                        IntPtr th = (IntPtr)long.Parse(a[0]); DragSnap.Zone z; Enum.TryParse(a[1], out z);
                        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                        N.GetMonitorInfo(N.MonitorFromWindow(th, 2), ref mi);
                        if (dragSnap != null) dragSnap.Apply(th, z, DragSnap.Layout(z, mi.rcWork), true);
                        break;
                    }
                case 58: SnapAssist.Close2(); break;   // test: diğer yarı önerisini kapat
                case 59: if (launchpad != null) Log("Yönetici: " + string.Join(" | ", launchpad.Apps.Where(a => System.Text.RegularExpressions.Regex.IsMatch(a.name, "PowerShell|Komut|Command|Terminal|Notepad|Spotify|Ayarlar", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).Select(a => a.name + "=" + LaunchpadWindow.CanElevate(a)))); break;   // test: yönetici olarak açılabilenler
                case 60: UiProfiler.Run(15000); break;   // test: arayüz iş parçacığını 15 sn örnekle
                case 66: MB.GlassMode = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim(); Log("Test: cam efekti " + MB.GlassMode + " (accent " + MB.EffectiveAccent + ", build " + MB.WindowsBuild + ")"); RecreateAll(true); break;   // test: cam efektini kaydetmeden dene
                case 65: foreach (var q in File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Split(';')) { var xy = q.Split(','); var pt = new POINT { X = int.Parse(xy[0]), Y = int.Parse(xy[1]) }; Log("Nokta " + q + ": ana ekranda=" + N.OnPrimary(pt) + " solu boş=" + N.Free(pt.X - 1, pt.Y) + " altı boş=" + N.Free(pt.X, pt.Y + 1)); } break;   // test: kenar/köşe kararları
                case 64: { var ms = N.Monitors(); int i = ms.FindIndex(x => SameRect(x.rcMonitor, DockMonitor)); if (ms.Count > 1) MoveToMonitor(ms[(i + 1) % ms.Count].rcMonitor); break; }   // test: Dock sıradaki ekrana
                case 62: case 63: if (widgets != null) { if (which == 63) widgets.ToggleFront(); Log("Widget örtülü: " + widgets.Covered + ", saat: " + widgets.ClockShown); } break;   // test: widget görünürlük denetimi (63: öne getir/geri gönder)
                case 61: Log("Test: arayüz 60 sn donduruluyor"); Thread.Sleep(60000); break;   // test: bekçinin donmayı yakalaması
                case 57: Log("Kenara yerleştirme: " + (dragSnap != null && dragSnap.On ? "açık" : "kapalı") + ", Windows sürükle-yerleştir: " + (DragSnap.WindowsDockMoving ? "açık" : "kapalı")); break;
                case 54: cfg.calendarIcs = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim(); CalendarEvents.Refresh(true); break;   // test: geçici iCal bağlantısı (boş = kaldır)
                case 52: { var all = CalendarEvents.All(); var nx = CalendarEvents.Next(); Log("Takvim: " + all.Count + " etkinlik, sıradaki: " + (nx == null ? "yok" : nx.start.ToString("dd.MM HH:mm") + " → " + CalendarEvents.MenuText(nx))); break; }
                case 53: { var evs = Ics.Parse(File.ReadAllText(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim()), DateTime.Now.AddDays(-1), DateTime.Now.AddDays(45)); Log("iCal testi: " + string.Join(" | ", evs.OrderBy(x => x.start).Select(x => x.start.ToString("ddd dd.MM HH:mm") + "-" + x.end.ToString("HH:mm") + (x.allDay ? " (tüm gün)" : "") + " " + x.title))); break; }
                case 50: { double f; if (double.TryParse(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) SetDockOffset(f); Log("Dock konumu: " + cfg.dockOffset); break; }
                case 51: gripForce = !gripForce; break;
                case 48: Log("Tepsi: " + (TrayHost.Running ? "açık" : "kapalı") + ", ilk görev çubuğu bizim mi: " + (N.FindWindow("Shell_TrayWnd", null) != N.FindTaskbar()) + ", simgeler: " + string.Join(" | ", TrayHost.Snapshot().Select(i => i.name + " [" + i.tip.Replace((char)10, '/') + "] v" + i.version))); break;
                case 49: ToggleTray(SystemParameters.PrimaryScreenWidth - 320); break;
                case 47: { double f; DownloadProgress.TestFraction = double.TryParse(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) ? f : -2; if (badges != null) badges.Poke(); break; }
                case 46: SystemHud.ShowBrightness(70); break;
                case 44: TestEdge(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim()); break;
                case 39:   // test: test-query.txt'deki küçültülmüş pencerenin Dock kutucuğuna tıkla
                    try { var mh = new IntPtr(long.Parse(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim())); var me = minis.FirstOrDefault(m => m.minH == mh); Log("Kutucuk var: " + (me != null)); if (me != null) Click(me); } catch (Exception ex) { Log("Kutucuk testi: " + ex.Message); }
                    break;
                case 38:   // test: test-query.txt'deki klasörün deste simgesini kaydet
                    try
                    {
                        var src = StackIcon(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim()) as BitmapSource;
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(src));
                        using (var fs = File.Create(System.IO.Path.Combine(Dir, "stack-test.png"))) enc.Save(fs);
                    }
                    catch (Exception ex) { Log("Deste testi: " + ex.Message); }
                    break;
                case 37:   // test: Dock'u (gizli olsa da) koyu bir zemin üzerine çizip kaydet
                    try
                    {
                        int w = (int)Math.Ceiling(dockGrid.ActualWidth) + 40, h = (int)Math.Ceiling(dockGrid.ActualHeight) + 40;
                        var dv = new DrawingVisual();
                        using (var dc = dv.RenderOpen())
                        {
                            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x2A, 0x5C)), null, new Rect(0, 0, w, h));
                            dc.DrawRectangle(new VisualBrush(dockGrid), null, new Rect(20, 20, dockGrid.ActualWidth, dockGrid.ActualHeight));
                        }
                        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
                        using (var fs = File.Create(System.IO.Path.Combine(Dir, "dock-test.png"))) enc.Save(fs);
                        Log("Dock: küçültülenler=" + minis.Count + " indirilenler=" + (downloads != null));
                    }
                    catch (Exception ex) { Log("Dock testi: " + ex.Message); }
                    break;
                case 36: if (settings != null) { settings.TestCloseClick(); Log("Ayarlar kapandı: " + (settings == null)); } break;
                case 35: if (widgets != null) widgets.RenderTest(System.IO.Path.Combine(Dir, "widgets-test.png")); break;
                case 29:   // test: karşılamayı test-query.txt'deki dikdörtgende (x,y,w,h) önizle
                    try { var q = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Split(','); ShowGreeting(new Rect(double.Parse(q[0]), double.Parse(q[1]), double.Parse(q[2]), double.Parse(q[3]))); } catch (Exception ex) { Log("Karşılama testi: " + ex.Message); }
                    break;
                case 30: corners.AllowCapture(); Log("Köşeler: " + corners.On); break;
                case 31:   // test: hareketli duvar kâğıdı (test-query.txt: off | aurora | drift)
                    try { SetLiveWallpaper(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim()); Log("Canlı duvar kâğıdı: " + (cfg.liveWallpaper) + " yerleşti=" + LiveWallpaperEmbedded + " vurgu=" + Accent.Hex(true) + " üst koyu=" + Accent.TopDark); } catch (Exception ex) { Log("Canlı testi: " + ex.Message); }
                    break;
                case 32:
                    System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { foreach (var d in BtDevices.Connected()) Log("BT: " + d.name + " pil=" + d.battery); Log("BT taraması bitti"); } catch (Exception ex) { Log("BT: " + ex); } });
                    break;
                case 33:   // test: tema paketi uygula (test-query.txt: kimlik ya da "revert")
                    try { string id = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim(); if (id == "revert") ThemePacks.Revert(this); else ThemePacks.Apply(this, ThemePacks.All(cfg).First(x => x.id == id)); } catch (Exception ex) { Log("Tema testi: " + ex.Message); }
                    break;
                case 17: if (screensaver != null) screensaver.TestShow(); break;
                case 18: if (screensaver != null) screensaver.Close(); break;
                case 19: if (battery != null) { battery.Check(19, false); } break;
                case 20:   // test: hatırlatıcı sorgusunu çözüp kur
                    try { string rq = File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")); string rest; DateTime when; string text; if (Reminders.IsReminderQuery(rq, out rest) && Reminders.Parse(rest, out when, out text)) { Log("Hatırlatıcı: " + when.ToString("s") + " " + text); Reminders.Add(when, text); } else Log("Hatırlatıcı çözülemedi: " + rq); } catch (Exception ex) { Log("Hatırlatıcı testi: " + ex); }
                    break;
                case 21:   // test: test-query.txt'deki pencereyi 2. masaüstüne taşı, kimliğini yaz, sonra masaüstünü kaldır
                    try
                    {
                        var th = new IntPtr(long.Parse(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt")).Trim()));
                        int before = DesktopMover.Count; Guid g0 = DesktopMover.WindowDesktop(th);
                        bool ok = DesktopMover.Move(th, 1, false);
                        Guid g1 = DesktopMover.WindowDesktop(th);
                        Log("Masaüstü testi: önce " + before + " masaüstü, taşındı=" + ok + ", " + g0 + " -> " + g1 + ", şimdi " + DesktopMover.Count + ", şu anki " + DesktopMover.CurrentIndex());
                        if (before == 1) DesktopMover.RemoveAt(1);
                        Log("Masaüstü testi bitti: " + DesktopMover.Count + " masaüstü");
                    }
                    catch (Exception ex) { Log("Masaüstü testi: " + ex); }
                    break;
                case 12: if (ShotOverlay.Current != null) ShotOverlay.Current.Close(); break;   // test: ekran görüntüsü katmanını kapat
                case 13: OpenSettings("tools"); break;
                case 14: OpenSettings("windows"); break;
                case 11:   // test: Spotlight'ı test-query.txt içindeki sorguyla aç
                    try { if (spotlight == null) spotlight = new SpotlightWindow(this); if (!spotlight.IsVisible) spotlight.Toggle(); spotlight.SetQuery(File.ReadAllText(System.IO.Path.Combine(Dir, "test-query.txt"))); Log("Spotlight: " + spotlight.IsVisible + " " + spotlight.Left + "," + spotlight.Top + " " + spotlight.ActualWidth + "x" + spotlight.ActualHeight); } catch (Exception ex) { Log("Spotlight testi: " + ex.Message); }
                    break;
            }
        }
        DesktopWidgets widgets;

        public void SetWidgets(bool on) { SetWidgets(on, true); }
        void SetWidgets(bool on, bool save)
        {
            cfg.widgets = on;
            if (save) SaveConfig();
            try
            {
                if (on && widgets == null) { widgets = new DesktopWidgets(this); widgets.Start(); }
                else if (!on && widgets != null) { widgets.Shutdown(); widgets = null; }
            }
            catch (Exception ex) { Log("Widget'lar: " + ex.Message); }
        }
        public void RefreshWidgets() { SaveConfig(); if (widgets != null) widgets.Rebuild(); }
        public void SetWidgetsHotkey(bool on) { cfg.widgetsHotkey = on; SaveConfig(); InstallLayoutHotkeys(); }

        public void SetDesktopStacks(bool on) { SetDesktopStacks(on, true); }

        public void SetStacksGroup(string g) { cfg.stacksGroup = g; SaveConfig(); if (stacks != null) stacks.Regroup(); }

        public void SetStacksSide(string side)
        {
            cfg.stacksSide = side; SaveConfig();
            if (stacks != null) stacks.Reposition();
            if (widgets != null) widgets.Reposition();   // widget'lar yığınların karşı tarafına geçer
        }

        void SetDesktopStacks(bool on, bool save)
        {
            cfg.desktopStacks = on;
            if (save) SaveConfig();
            try
            {
                if (on && stacks == null) { stacks = new DesktopStacks(this); stacks.Start(); }
                if (widgets != null) widgets.Reposition();
                else if (!on && stacks != null) { stacks.Shutdown(); stacks = null; }
                else if (!on && cfg.stacksHidIcons) DesktopStacks.SetIconsHidden(this, false);   // önceki oturumdan gizli kaldıysa geri aç
            }
            catch (Exception ex) { Log("Masaüstü yığınları: " + ex.Message); }
        }

        // ---------------------------------------------------------- menü çubuğu için yardımcılar
        MenuBarWindow menubar;                                   // ana ekrandaki
        readonly List<MenuBarWindow> extraBars = new List<MenuBarWindow>();   // diğer ekranlardakiler
        IEnumerable<MenuBarWindow> Bars { get { if (menubar != null) yield return menubar; foreach (var b in extraBars) yield return b; } }
        bool taskbarRevealed;
        DateTime revealUntil = DateTime.MinValue;
        public bool IsDark { get { return dark; } }
        public uint SelfPid { get { return selfPid; } }

        // Windows görev çubuğunu (sistem tepsisi simgeleri için) kısa süreliğine gösterir
        public void RevealTaskbar()
        {
            IntPtr tray = N.FindTaskbar();
            if (tray == IntPtr.Zero) return;
            revealUntil = DateTime.Now.AddSeconds(6);
            taskbarRevealed = true;
            N.ShowWindow(tray, 5);
            N.SetForegroundWindow(tray);
        }

        // Kendi kancamızın yok saydığı etiketle tuş kombinasyonu gönderir (ör. Win+A)
        public static void SendCombo(params byte[] vks)
        {
            foreach (var vk in vks) N.keybd_event(vk, 0, (uint)(IsExtended(vk) ? 1 : 0), OwnInputTagU);
            foreach (var vk in vks.Reverse()) N.keybd_event(vk, 0, (uint)(2 | (IsExtended(vk) ? 1 : 0)), OwnInputTagU);
        }
        static bool IsExtended(byte vk) { return vk == 0x5B || vk == 0x5C || vk == 0xAD || vk == 0xAE || vk == 0xAF; }

        public static string AppDisplayName(WinInfo w)
        {
            if (w == null) return "";
            if (w.exe != null && w.exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) return L.T("Dosya Gezgini");
            if (w.aumid != null) { string n = Shell.Name("shell:AppsFolder\\" + w.aumid); if (!string.IsNullOrEmpty(n)) return n; }
            return w.exe != null ? FileDesc(w.exe) : (w.title ?? "");
        }

        TrayPanel trayPanel;
        public void ToggleTray(double x)
        {
            if (!TrayHost.Running) { RevealTaskbar(); return; }
            try { if (trayPanel == null) trayPanel = new TrayPanel(this); trayPanel.Toggle(x); }
            catch (Exception ex) { Log("Tepsi paneli: " + ex); }
        }

        public void SetMenuTray(bool on)
        {
            cfg.menuTray = on; SaveConfig();
            if (on && menubar != null) TrayHost.Start();
            if (!on) { if (trayPanel != null) trayPanel.HidePanel(); TrayHost.Stop(); }
        }

        void StartMenuBar()
        {
            if (cfg.menuTray) { try { TrayHost.Start(); } catch (Exception tEx) { Log("Tepsi: " + tEx.Message); } }
            if (menubar != null) return;
            var mons = N.Monitors();
            RECT primary = mons.Count > 0 ? mons[0].rcMonitor : new RECT { Right = (int)(SystemParameters.PrimaryScreenWidth * dpi), Bottom = (int)(SystemParameters.PrimaryScreenHeight * dpi) };
            try { menubar = new MenuBarWindow(this, primary, true); menubar.Show(); }
            catch (Exception ex) { Log("Menü çubuğu açılamadı: " + ex); menubar = null; return; }
            if (!cfg.menuBarAllScreens) return;
            foreach (var m in mons.Skip(1))
            {
                try { var b = new MenuBarWindow(this, m.rcMonitor, false); b.Show(); extraBars.Add(b); }
                catch (Exception ex) { Log("Menü çubuğu (diğer ekran) açılamadı: " + ex.Message); }
            }
        }

        public void SetMenuBar(bool on)
        {
            cfg.menuBar = on; SaveConfig();
            if (on) StartMenuBar(); else StopMenuBar();
        }

        void StopMenuBar()
        {
            try { if (trayPanel != null) trayPanel.HidePanel(); TrayHost.Stop(); } catch { }
            foreach (var b in extraBars) { try { b.Shutdown(); } catch { } }
            extraBars.Clear();
            if (menubar == null) return;
            try { menubar.Shutdown(); } catch { }
            menubar = null;
        }

        bool peek;
        DateTime lastOver = DateTime.MinValue;
        double HiddenOffset { get { return BgHeight + DockGap + 24; } }
        bool WantHidden { get { return cfg.autoHide == "always" || fsActive || overlapActive || taskbarRevealed; } }

        // Gizlenmesi gerekiyorsa kayarak iner; fare ekranın en altına değince geri çıkar (macOS gibi)
        void UpdateVisibility(POINT p)
        {
            FollowPointer(p);
            bool want = WantHidden;
            if (want)
            {
                var dm = DockMonitor;
                if (!peek && p.Y >= dm.Bottom - 2 && p.X >= dm.Left && p.X < dm.Right) { peek = true; lastOver = DateTime.Now; }
                else if (peek && (hovering || menuOpen || dragging || libraryOpen || FrostPanel.OpenNearBottom)) lastOver = DateTime.Now;   // Dock'tan açılan panel açıkken çekilme
                else if (peek && (DateTime.Now - lastOver).TotalMilliseconds > 700) peek = false;
            }
            else peek = false;
            SetShown(!want || peek || peekReveal);
        }

        // Sağ alt köşe önizlemesi sürerken Dock ve menü çubuğu otomatik gizlenmiş olsa da görünsün
        bool peekReveal;
        public void SetPeekReveal(bool on)
        {
            peekReveal = on;
            POINT p; N.GetCursorPos(out p);
            UpdateVisibility(p);
            foreach (var b in Bars) b.SetPeekReveal(on);
        }

        void SetShown(bool show)
        {
            if (show == shownState || dockShift == null) return;
            shownState = show;
            slideUntil = DateTime.Now.AddMilliseconds(350);
            if (show && !IsVisible) Show();
            var a = new DoubleAnimation(show ? 0 : HiddenOffset, TimeSpan.FromMilliseconds(show ? 220 : 260))
            {
                EasingFunction = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn }
            };
            if (!show) a.Completed += (s, e) => { if (!shownState && fsActive) Hide(); };   // gerçek tam ekranda (oyun, video) tamamen çekil
            dockShift.BeginAnimation(TranslateTransform.YProperty, a);
        }

        static string ClassOf(IntPtr h)
        {
            var cb = new StringBuilder(64); N.GetClassName(h, cb, 64);
            return cb.ToString();
        }

        static bool VisualRect(IntPtr h, out RECT r)
        {
            if (N.DwmGetWindowRect(h, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0) return true;   // DWMWA_EXTENDED_FRAME_BOUNDS
            return N.GetWindowRect(h, out r);
        }

        bool IsShellOrSelf(IntPtr h)
        {
            if (h == IntPtr.Zero || h == hwnd) return true;
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            if (pid == selfPid) return true;   // Launchpad, menü çubuğu, açılır menüler
            string c = ClassOf(h);
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd";
        }

        // Öndeki pencere Dock'un durduğu alana giriyor mu?
        bool Overlaps(IntPtr h)
        {
            if (IsShellOrSelf(h) || N.IsIconic(h) || !N.IsWindowVisible(h)) return false;
            RECT r; if (!VisualRect(h, out r)) return false;
            var dm = DockMonitor;
            double sh = dm.Bottom;
            double dockW = (baseTotal + Pad * 2) * dpi;
            double left = dm.Left + (dm.Right - dm.Left - dockW) / 2, right = left + dockW;
            double top = sh - (BgHeight + DockGap) * dpi;
            return r.Right > left && r.Left < right && r.Bottom > top + 2 && r.Top < sh;
        }

        // Dock'un alttan ayırdığı alan kaybolduysa (Windows bazen siler) yeniden ayır
        void CheckAppBar()
        {
            if (!cfg.reserveSpace || cfg.autoHide == "always" || !IsVisible || fsActive || hwnd == IntPtr.Zero) return;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!N.GetMonitorInfo(N.MonitorFromWindow(hwnd, 2), ref mi)) return;
            if (mi.rcWork.Bottom >= mi.rcMonitor.Bottom)
            {
                if (abRegistered) UnregisterAppBar();
                RegisterAppBar();
            }
        }

        bool IsFullscreen(IntPtr h)
        {
            if (IsShellOrSelf(h) || N.IsZoomed(h)) return false;   // büyütülmüş pencere tam ekran sayılmaz
            RECT r; if (!N.GetWindowRect(h, out r)) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi)) return false;
            return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
        }

        void AnimTick()
        {
            if (rootGrid == null || bg == null) return;
            POINT p; N.GetCursorPos(out p);
            UpdateVisibility(p);
            if (!IsVisible) { ParkGlass(); HidePreview(); return; }
            Point wp;
            try { wp = PointFromScreen(new Point(p.X, p.Y)); } catch { return; }

            MoveFrame();
            Point tl = bg.TranslatePoint(new Point(0, 0), rootGrid);
            double extra = hovering ? (cfg.magnifiedSize - cfg.iconSize) + 10 : 0;
            bool over = bg.ActualWidth > 0 && wp.X >= tl.X - 2 && wp.X <= tl.X + bg.ActualWidth + 2 && wp.Y >= tl.Y - extra && wp.Y <= ActualHeight + 4;
            if (dragging) over = true;
            if (menuOpen || !shownState) over = false;
            hovering = over;
            if (over) lastOver = DateTime.Now;
            GripFrame(wp, tl);

            double dockBaseLeft = (ActualWidth - (baseTotal + Pad * 2)) / 2 + Pad + dockShift.X;
            double range = cfg.iconSize * cfg.magnifyRange;
            bool moving = false;
            foreach (var s in layout)
            {
                var e = s.entry;
                if (e == null) continue;
                double target = cfg.iconSize;
                if (hovering && cfg.magnification && !dragging)
                {
                    double d = Math.Abs(wp.X - (dockBaseLeft + s.center));
                    if (d < range) target = cfg.iconSize + (cfg.magnifiedSize - cfg.iconSize) * (Math.Cos(Math.PI * d / range) + 1) / 2;
                }
                double ns = e.size + (target - e.size) * 0.3;
                if (Math.Abs(target - ns) < 0.2) ns = target;
                if (Math.Abs(ns - e.size) > 0.01)
                {
                    e.size = ns; e.root.Width = ns; e.img.Width = ns; e.img.Height = ns;
                    moving = true;
                }
            }

            ResizeFrame();
            UpdateEdgeCursor(wp);

            DockEntry hot = null;
            if (hovering && !dragging)
            {
                foreach (var s in layout)
                {
                    if (s.entry == null) continue;
                    Point et = s.entry.root.TranslatePoint(new Point(0, 0), rootGrid);
                    if (wp.X >= et.X - Gap / 2 && wp.X <= et.X + s.entry.root.ActualWidth + Gap / 2) { hot = s.entry; break; }
                }
            }
            bool previewOpen = UpdatePreview(hot);
            if (hot != null && cfg.showLabels && !previewOpen)
            {
                labelText.Text = L.T(hot.cfg.name ?? "");
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Point c = hot.root.TranslatePoint(new Point(hot.root.ActualWidth / 2, 0), rootGrid);
                double lx = Math.Max(4, Math.Min(ActualWidth - label.DesiredSize.Width - 4, c.X - label.DesiredSize.Width / 2));
                Canvas.SetLeft(label, lx);
                Canvas.SetTop(label, Math.Max(0, c.Y - label.DesiredSize.Height - 10));
                FadeLabel(true);
            }
            else if (resizeMode != 0)
            {
                labelText.Text = resizeMode == 1 ? string.Format(L.T("Boyut: {0} px", "Size: {0} px"), cfg.iconSize) : string.Format(L.T("Aralık: {0} px", "Spacing: {0} px"), (int)Gap);
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Point bt = bg.TranslatePoint(new Point(0, 0), rootGrid);
                Canvas.SetLeft(label, Math.Max(4, Math.Min(ActualWidth - label.DesiredSize.Width - 4, bt.X + bg.ActualWidth / 2 - label.DesiredSize.Width / 2)));
                Canvas.SetTop(label, Math.Max(0, bt.Y - label.DesiredSize.Height - 10));
                FadeLabel(true);
            }
            else FadeLabel(false);

            SyncGlass();
            // fare Dock'un yakınında değilken (ve hiçbir şey kıpırdamıyorken) daha seyrek bak: boşta işlemciyi ve pili korur
            var dmn = DockMonitor;
            bool near = (p.Y >= dmn.Bottom - (cfg.magnifiedSize + 140) * dpi && p.X >= dmn.Left && p.X < dmn.Right) || dragging || menuOpen || resizeMode != 0;
            var want = TimeSpan.FromMilliseconds(hovering || moving || DateTime.Now < slideUntil ? 15 : near ? 80 : 200);
            if (animTimer.Interval != want) animTimer.Interval = want;
        }

        // Uygulama adı etiketi yumuşakça belirip kaybolur
        bool labelShown;
        void FadeLabel(bool show)
        {
            if (show == labelShown) return;
            labelShown = show;
            label.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 110 : 90)));
        }

        // ---------------------------------------------------------- pencere önizlemeleri
        PreviewWindow preview;
        DockEntry hoverEntry;
        DateTime hoverSince = DateTime.MinValue, leaveSince = DateTime.MinValue;

        // Önizleme açık mı döndürür. Açık uygulamanın simgesinde ~0,45 sn beklenince açılır,
        // fare simgeden ve önizlemeden ayrılınca kısa bir gecikmeyle kapanır.
        bool UpdatePreview(DockEntry hot)
        {
            if (preview == null) return false;
            if (!cfg.previews || menuOpen || dragging || pressEntry != null || !shownState)
            {
                if (preview.IsVisible) preview.HidePreview();
                hoverEntry = hot; hoverSince = DateTime.Now;
                return false;
            }
            if (hot != hoverEntry) { hoverEntry = hot; hoverSince = DateTime.Now; }

            if (preview.IsVisible && preview.CursorInside())
            {
                leaveSince = DateTime.MinValue;
                lastOver = DateTime.Now;   // Dock otomatik gizleniyorsa açık kalsın
                return true;
            }
            if (hot != null && hot.Kind == "app" && hot.wins.Count > 0)
            {
                leaveSince = DateTime.MinValue;
                bool ready = preview.IsVisible || (DateTime.Now - hoverSince).TotalMilliseconds > 450;
                if (ready && preview.Current != hot)
                {
                    try
                    {
                        Point c = hot.root.PointToScreen(new Point(hot.root.ActualWidth / 2, 0));
                        double top = Math.Min(c.Y, bg.PointToScreen(new Point(0, 0)).Y);
                        preview.ShowFor(hot, c.X, top - 10 * dpi);
                    }
                    catch (Exception ex) { Log("Önizleme açılamadı: " + ex.Message); }
                }
                return preview.IsVisible;
            }
            if (preview.IsVisible)
            {
                if (leaveSince == DateTime.MinValue) leaveSince = DateTime.Now;
                else if ((DateTime.Now - leaveSince).TotalMilliseconds > 300) { preview.HidePreview(); leaveSince = DateTime.MinValue; }
            }
            return preview.IsVisible;
        }

        void HidePreview() { if (preview != null) preview.HidePreview(); }

        // ---------------------------------------------------------- buzlu cam zemini
        // Dock'un köşe yarıçapı R, camınki ~8 px. Camın köşesi dış kavisin içinde kalsın diye gereken içe çekme payı:
        double GlassInset { get { double r = Math.Round(BgHeight * 0.3); return Math.Max(2, Math.Ceiling((r - 8) * 0.293) + 1); } }
        GlassWindow glass;
        DateTime slideUntil = DateTime.MinValue;

        void SyncGlass()
        {
            if (glass == null) return;
            if (!cfg.glass || bg == null || bg.ActualWidth <= 0 || !IsVisible) { ParkGlass(); return; }
            Point s;
            try { s = bg.PointToScreen(new Point(0, 0)); } catch { return; }
            int x = (int)Math.Round(s.X), y = (int)Math.Round(s.Y);
            int w = (int)Math.Round(bg.ActualWidth * dpi), h = (int)Math.Round(bg.ActualHeight * dpi);
            if (y >= DockMonitor.Bottom - 1) { ParkGlass(); return; }
            // cam, yuvarlak kenar şeridinin içinde kalsın (Windows'un camı en fazla ~8 px yuvarlatabiliyor)
            int inset = (int)Math.Round(GlassInset * dpi);
            if (Attached)   // alt kenar düz: cam ekranın altına taşar, Windows'un yuvarlattığı alt köşeler görünmez
                glass.SetBounds(x + inset, y + inset, w - inset * 2, Math.Max(h - inset, DockMonitor.Bottom - y - inset) + 12, 8);
            else
                glass.SetBounds(x + inset, y + inset, w - inset * 2, h - inset * 2, 8);
        }

        // Sahip pencere gizlenirse Dock da gizlenir; bu yüzden camı gizlemek yerine ekran dışına alırız
        void ParkGlass()
        {
            if (glass != null) glass.SetBounds(-20000, -20000, 10, 10, 2);
        }

        // ---------------------------------------------------------- çalışan uygulamalar
        void RefreshRunning()
        {
            List<WinInfo> wins;
            try { wins = WinScan.Scan(selfPid); } catch (Exception ex) { Log("Tarama hatası: " + ex.Message); return; }
            lastWins = wins;
            foreach (var e in pinned) e.wins.Clear();
            foreach (var e in extras) e.wins.Clear();
            var found = new Dictionary<string, DockEntry>();
            var order = new List<string>();
            foreach (var w in wins)
            {
                DockEntry m = MatchPinned(w);
                if (m != null) { m.wins.Add(w); continue; }
                DockEntry x;
                if (!found.TryGetValue(w.key, out x))
                {
                    x = extras.FirstOrDefault(q => q.runKey == w.key) ?? CreateRunningEntry(w);
                    found[w.key] = x; order.Add(w.key);
                }
                x.wins.Add(w);
            }
            var newExtras = extras.Where(q => found.ContainsKey(q.runKey)).ToList();
            foreach (var k in order) if (!newExtras.Contains(found[k])) newExtras.Add(found[k]);
            bool changed = newExtras.Count != extras.Count || newExtras.Where((q, i) => extras[i] != q).Any();
            extras = newExtras;
            bool minisChanged = SyncMinis(wins);
            if (changed || minisChanged) RebuildPanel();
            else foreach (var e in pinned.Concat(extras)) e.dot.Opacity = e.wins.Count > 0 ? 1 : 0;
        }

        DockEntry MatchPinned(WinInfo w)
        {
            foreach (var e in pinned)
                if (e.Kind == "app" && !string.IsNullOrEmpty(e.cfg.aumid) && w.aumid != null && string.Equals(e.cfg.aumid, w.aumid, StringComparison.OrdinalIgnoreCase)) return e;
            if (!w.key.StartsWith("exe:")) return null;
            string fn = System.IO.Path.GetFileName(w.exe);
            foreach (var e in pinned)
                if (e.Kind == "app" && !string.IsNullOrEmpty(e.cfg.exe) && string.Equals(System.IO.Path.GetFileName(e.cfg.exe), fn, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        DockEntry CreateRunningEntry(WinInfo w)
        {
            var c = new DockItemConfig { kind = "app" };
            if (w.aumid != null)
            {
                c.aumid = w.aumid;
                c.launch = "shell:AppsFolder\\" + w.aumid;
                c.name = Shell.Name(c.launch) ?? w.title;
            }
            else
            {
                c.exe = w.exe; c.launch = w.exe;
                c.name = FileDesc(w.exe);
            }
            var e = CreateEntry(c, false);
            e.runKey = w.key;
            return e;
        }

        public static string FileDesc(string exe)
        {
            try
            {
                var v = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrWhiteSpace(v.FileDescription)) return v.FileDescription.Trim();
                if (!string.IsNullOrWhiteSpace(v.ProductName)) return v.ProductName.Trim();
            }
            catch { }
            return System.IO.Path.GetFileNameWithoutExtension(exe);
        }

        void RefreshTrash()
        {
            var img = Shell.TrashIcon();
            if (img != null && trash != null) trash.img.Source = img;
        }

        // ---------------------------------------------------------- fare
        DockEntry FindEntry(DependencyObject d)
        {
            while (d != null)
            {
                var fe = d as FrameworkElement;
                if (fe != null && fe.Tag is DockEntry) return (DockEntry)fe.Tag;
                d = (d is Visual) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        void OnLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (ResizeFrozen) { e.Handled = true; return; }   // boyut ayarlanırken simgeler tıklanmaz
            if (GripDown(e)) return;
            if (EdgeDown(e)) return;
            var en = FindEntry(e.OriginalSource as DependencyObject);
            if (en == null) return;
            HidePreview();
            pressEntry = en; pressPt = e.GetPosition(this); dragging = false;
            CaptureMouse();
            e.Handled = true;
        }

        void OnMove(object sender, MouseEventArgs e)
        {
            if (GripMove()) return;
            if (EdgeMove()) return;
            if (pressEntry == null || !IsMouseCaptured) return;
            Point p = e.GetPosition(this);
            if (!dragging && pressEntry.pinned && (Math.Abs(p.X - pressPt.X) > 8 || Math.Abs(p.Y - pressPt.Y) > 8)) dragging = true;
            if (!dragging) return;
            int idx = pinned.IndexOf(pressEntry);
            int to = idx;
            for (int j = 0; j < pinned.Count; j++)
            {
                if (j == idx) continue;
                Point c = pinned[j].root.TranslatePoint(new Point(pinned[j].root.ActualWidth / 2, 0), this);
                if (j < idx && p.X < c.X) { to = j; break; }
                if (j > idx && p.X > c.X) to = j;
            }
            if (to != idx)
            {
                pinned.RemoveAt(idx); pinned.Insert(to, pressEntry);
                cfg.items.Remove(pressEntry.cfg); cfg.items.Insert(to, pressEntry.cfg);
                RebuildPanel();
            }
            pressEntry.root.Opacity = (p.Y < pressPt.Y - 70 && pressEntry.Kind != "launchpad") ? 0.35 : 1;
        }

        void OnLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (GripUp()) { e.Handled = true; return; }
            if (EdgeUp()) { e.Handled = true; return; }
            if (IsMouseCaptured) ReleaseMouseCapture();
            var en = pressEntry;
            pressEntry = null;
            if (en == null) return;
            e.Handled = true;
            if (dragging)
            {
                dragging = false;
                en.root.Opacity = 1;
                if (e.GetPosition(this).Y < pressPt.Y - 70 && en.Kind != "launchpad") Unpin(en);
                else SaveConfig();
                return;
            }
            Click(en);
        }

        void OnRightUp(object sender, MouseButtonEventArgs e)
        {
            if (ResizeFrozen) { e.Handled = true; return; }
            var en = FindEntry(e.OriginalSource as DependencyObject);
            HidePreview();
            if (en != null) EntryMenu(en); else DockMenu();
            e.Handled = true;
        }

        // ---------------------------------------------------------- eylemler
        void Click(DockEntry e)
        {
            try
            {
                switch (e.Kind)
                {
                    case "launchpad":
                        if (launchpad != null) launchpad.Toggle(); else OpenStart();
                        return;
                    case "trash":
                        if (!ActivateExplorerWindow(Shell.Name(TrashParse))) Process.Start("explorer.exe", "shell:RecycleBinFolder");
                        return;
                    case "minwin":
                        ClickMini(e);
                        return;
                    case "downloads":
                    case "folder":
                        if (cfg.dockFolderStack && Directory.Exists(e.cfg.launch))
                        {
                            try
                            {
                                if (folderStack == null) folderStack = new FolderStackWindow(this);
                                Point c = e.root.PointToScreen(new Point(e.root.ActualWidth / 2, 0));
                                double top = Math.Min(c.Y, bg.PointToScreen(new Point(0, 0)).Y);
                                if (preview != null && preview.IsVisible) preview.Hide();
                                folderStack.ShowFor(e.cfg.launch, c.X / dpi, top / dpi);
                                return;
                            }
                            catch (Exception fsEx) { Log("Klasör yığını: " + fsEx.Message); }
                        }
                        if (!ActivateExplorerWindow(SafeDirName(e.cfg.launch))) Process.Start("explorer.exe", "\"" + e.cfg.launch + "\"");
                        return;
                }
                if (e.wins.Count == 0) { Launch(e.cfg); Bounce(e); return; }
                IntPtr fg = N.GetForegroundWindow();
                if (fg == hwnd || fg == IntPtr.Zero) fg = lastFg;
                if (e.wins.Any(w => w.h == fg) && !N.IsIconic(fg))
                {
                    foreach (var w in e.wins) N.ShowWindow(w.h, 6);   // SW_MINIMIZE: uygulamayı gizle
                }
                else
                {
                    var wh = e.wins[0].h;
                    if (N.IsIconic(wh) && minimizeFx != null && minimizeFx.Restore(wh, () => Activate(wh))) return;   // simgeden büyüyerek açılır
                    Activate(wh);
                }
            }
            catch (Exception ex) { Log("Tıklama hatası: " + ex.Message); }
        }

        // Başlığı verilen adla başlayan bir Dosya Gezgini penceresi açıksa onu öne getirir
        bool ActivateExplorerWindow(string title)
        {
            if (string.IsNullOrEmpty(title)) return false;
            foreach (var w in WinScan.Scan(selfPid))
            {
                if (!w.exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (w.title.Equals(title, StringComparison.CurrentCultureIgnoreCase) || w.title.StartsWith(title + " - ", StringComparison.CurrentCultureIgnoreCase))
                {
                    IntPtr fg = N.GetForegroundWindow();
                    if (fg == w.h && !N.IsIconic(fg)) N.ShowWindow(w.h, 6);
                    else Activate(w.h);
                    return true;
                }
            }
            return false;
        }

        static string SafeDirName(string path)
        {
            try { return new DirectoryInfo(path).Name; } catch { return null; }
        }

        public void PinApp(string name, string appPath)
        {
            var c = new DockItemConfig { kind = "app", name = name, launch = "shell:AppsFolder\\" + appPath };
            string real = Shell.ResolveKnownFolder(appPath);
            if (real != null && real.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(real)) { c.exe = real; c.launch = real; }
            else if (!appPath.Contains("\\")) c.aumid = appPath;
            if (cfg.items.Any(x => string.Equals(x.launch, c.launch, StringComparison.OrdinalIgnoreCase))) return;
            cfg.items.Add(c);
            pinned.Add(CreateEntry(c, true));
            SaveConfig();
            RebuildPanel();
            RefreshRunning();
        }

        // ---------------------------------------------------------- Launchpad kısayolu
        IntPtr kbHook;
        N.LowLevelKeyboardProc kbProc;   // çöp toplayıcı silmesin diye alanda tutulur
        bool winDown, winOther;
        static readonly IntPtr OwnInputTag = new IntPtr(0x4D414354);
        static readonly UIntPtr OwnInputTagU = new UIntPtr(0x4D414354);

        bool winMode;          // Win tuşu Launchpad'i açıyor mu
        bool switcherOpen;     // Alt+Tab ekranı açık (Alt basılı tutuluyor)
        bool maskAltUp;        // Esc/Enter ile kapatıldı, bırakılacak Alt maskelenecek
        SwitcherWindow switcher;

        public void SetAltTab(bool on) { cfg.altTab = on; SaveConfig(); InstallHotkey(); }

        WindowStyler styler;
        GroupManager groups;
        public void RestyleWindow(IntPtr h) { if (styler != null) styler.Refresh(h); }
        public void CreateGroup(List<IntPtr> wins)
        {
            if (groups == null) return;
            try { groups.Create(wins); } catch (Exception ex) { Log("Pencere grubu kurulamadı: " + ex.Message); }
        }
        // Test: 0 = lParam'daki iki pencereyle grup kur değil; wParam: 1 grup kur (başlığı "MTGrupTest" ile başlayanlar, başlık sırasına göre),
        // 2 ilkini sağa büyüt, 3 düzen değiştir, 4 eşitle, 5 çöz, 6 ilkiyle yer değiştir
        void GroupTest(int cmd, IntPtr l)
        {
            var test = new List<KeyValuePair<string, IntPtr>>();
            N.EnumWindows((h, p) =>
            {
                var sb = new StringBuilder(256); N.GetWindowText(h, sb, 256);
                if (N.IsWindowVisible(h) && sb.ToString().StartsWith("MTGrupTest")) test.Add(new KeyValuePair<string, IntPtr>(sb.ToString(), h));
                return true;
            }, IntPtr.Zero);
            var wins = test.OrderBy(t => t.Key).Select(t => t.Value).ToList();
            if (wins.Count == 0) return;
            switch (cmd)
            {
                case 1: CreateGroup(wins); break;
                case 2: groups.Nudge(wins[0], 1, 0); break;
                case 3: groups.CycleLayout(wins[0]); break;
                case 4: groups.Equalize(wins[0]); break;
                case 5: groups.Ungroup(wins[0]); break;
                case 6: groups.Swap(wins[0], 1); break;
                case 7: if (switcher != null) Log("Alt+Tab kartları: " + switcher.DebugCards()); break;
            }
        }
        public void SetGroupStep(int pct) { cfg.groupStep = pct; SaveConfig(); }
        public List<IntPtr> GroupOf(IntPtr h) { return groups != null ? groups.GroupOf(h) : null; }
        public void ActivateGroup(IntPtr h) { if (groups != null) groups.Activate(h); else ForceForeground(h); }
        public void SetWindowStyle(bool on)
        {
            cfg.windowStyle = on; SaveConfig();
            if (styler == null) return;
            if (on) styler.Enable(dark); else styler.Disable();
        }
        public void SetWindowAnimations(bool on) { cfg.windowAnimations = on; MenuBarWindow.AnimateWindows = on; SaveConfig(); }

        void InstallHotkey()
        {
            RemoveHotkey();
            string k = (cfg.launchpadHotkey ?? "win").ToLowerInvariant();
            winMode = k == "win";
            if (cfg.altTab && switcher == null)
            {
                try { switcher = new SwitcherWindow(this); }
                catch (Exception ex) { Log("Alt+Tab ekranı oluşturulamadı: " + ex.Message); }
            }
            {   // pencere grupları için kanca her zaman kurulur (Win+ok, Ctrl+Alt+Tab ...)
                kbProc = KeyboardHook;
                kbHook = N.SetWindowsHookEx(13, kbProc, N.GetModuleHandle(null), 0);   // WH_KEYBOARD_LL
                if (kbHook == IntPtr.Zero) Log("Klavye kancası kurulamadı: " + Marshal.GetLastWin32Error());
            }
            if (winMode) return;
            uint mods = 0x4000, vk = 0;   // MOD_NOREPEAT
            if (k == "f4") vk = 0x73;
            else if (k == "ctrl+space") { mods |= 2; vk = 0x20; }
            else if (k == "alt+space") { mods |= 1; vk = 0x20; }
            if (vk != 0 && !N.RegisterHotKey(hwnd, 1, mods, vk))
                Log("Kısayol kaydedilemedi (başka bir program kullanıyor olabilir): " + k);
        }

        void RemoveHotkey()
        {
            if (kbHook != IntPtr.Zero) { N.UnhookWindowsHookEx(kbHook); kbHook = IntPtr.Zero; }
            if (hwnd != IntPtr.Zero) N.UnregisterHotKey(hwnd, 1);
        }

        // Win tuşuna tek başına basılıp bırakılırsa Başlat yerine Launchpad açılır; Win+E gibi kombinasyonlara dokunulmaz
        IntPtr KeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                bool injected = k.extra == OwnInputTag;   // sadece Dock'un kendi gönderdiği tuşları yok say
                int msg = wParam.ToInt32();
                bool down = msg == 0x100 || msg == 0x104, up = msg == 0x101 || msg == 0x105;
                bool isWin = k.vkCode == 0x5B || k.vkCode == 0x5C;
                if (cfg.systemHud && k.vkCode >= 0xAD && k.vkCode <= 0xAF)
                {
                    // ses tuşları: Windows göstergesi yerine Frost'unki (menü çubuğundaki tekerlek de buradan geçer)
                    if (down) { int vk = (int)k.vkCode; bool fine = (N.GetAsyncKeyState(0x10) & 0x8000) != 0; Dispatcher.BeginInvoke(new Action(() => SystemHud.VolumeKey(vk, fine))); }
                    return (IntPtr)1;
                }
                if (!injected && cfg.quickLook && !switcherOpen)
                {
                    IntPtr ql = QuickLookHook(k, down);
                    if (ql != IntPtr.Zero) return ql;
                }
                if (!injected && groups != null && !switcherOpen)
                {
                    IntPtr gr = GroupHook(k, down, up);
                    if (gr != IntPtr.Zero) return gr;
                }
                if (!injected && cfg.altTab && switcher != null)
                {
                    IntPtr r = AltTabHook(k, down, up);
                    if (r != IntPtr.Zero) return r;
                }
                if (!injected && winMode)
                {
                    if (isWin && down) { if (!winDown) { winDown = true; winOther = false; } }
                    else if (isWin && up)
                    {
                        bool solo = winDown && !winOther;
                        winDown = false;
                        if (solo)
                        {
                            N.keybd_event(0xE8, 0, 0, OwnInputTagU);              // anlamsız "maske" tuşu: Windows Başlat'ı açmaz
                            N.keybd_event(0xE8, 0, 2, OwnInputTagU);
                            N.keybd_event((byte)k.vkCode, 0, 2 | 1, OwnInputTagU);  // Win tuşunu bırak
                            Dispatcher.BeginInvoke(new Action(() => { if (launchpad != null) launchpad.Toggle(); }));
                            return (IntPtr)1;
                        }
                    }
                    else if (down && winDown) winOther = true;
                }
            }
            return N.CallNextHookEx(kbHook, nCode, wParam, lParam);
        }

        // Alt+Tab'ı yakalar; ekran açıkken tüm tuşları ekrana yönlendirir. 1 döndürürse tuş yutulur.
        IntPtr AltTabHook(KBDLLHOOKSTRUCT k, bool down, bool up)
        {
            uint vk = k.vkCode;
            bool altHeld = (k.flags & 0x20) != 0;   // LLKHF_ALTDOWN
            bool isAlt = vk == 0x12 || vk == 0xA4 || vk == 0xA5;
            bool isShift = vk == 0x10 || vk == 0xA0 || vk == 0xA1;

            if (maskAltUp && isAlt && up)   // Esc/Enter sonrası bırakılan Alt da menü açmasın
            {
                maskAltUp = false;
                N.keybd_event(0xE8, 0, 0, OwnInputTagU);
                N.keybd_event(0xE8, 0, 2, OwnInputTagU);
                N.keybd_event((byte)vk, 0, (uint)(2 | (vk == 0xA5 ? 1 : 0)), OwnInputTagU);
                return (IntPtr)1;
            }
            if (vk == 0x09 && down && (altHeld || switcherOpen))
            {
                bool back = (N.GetAsyncKeyState(0x10) & 0x8000) != 0;
                switcherOpen = true;
                Dispatcher.BeginInvoke(new Action(() => switcher.Next(back)));
                return (IntPtr)1;
            }
            if (!switcherOpen) return IntPtr.Zero;

            if (isAlt && up)
            {
                switcherOpen = false;
                N.keybd_event(0xE8, 0, 0, OwnInputTagU);   // maske tuşu: tek başına bırakılan Alt pencerenin menüsünü açmasın
                N.keybd_event(0xE8, 0, 2, OwnInputTagU);
                N.keybd_event((byte)vk, 0, (uint)(2 | (vk == 0xA5 ? 1 : 0)), OwnInputTagU);
                Dispatcher.BeginInvoke(new Action(() => switcher.Commit()));
                return (IntPtr)1;
            }
            if (isAlt || isShift) return IntPtr.Zero;
            if (up) return (IntPtr)1;
            if (!down) return IntPtr.Zero;

            switch (vk)
            {
                case 0x1B: switcherOpen = false; maskAltUp = true; Dispatcher.BeginInvoke(new Action(() => switcher.Cancel())); break;   // Esc
                case 0x0D: switcherOpen = false; maskAltUp = true; Dispatcher.BeginInvoke(new Action(() => switcher.Commit())); break;   // Enter
                case 0x25: Dispatcher.BeginInvoke(new Action(() => switcher.Move(-1, 0))); break;
                case 0x27: Dispatcher.BeginInvoke(new Action(() => switcher.Move(1, 0))); break;
                case 0x26: Dispatcher.BeginInvoke(new Action(() => switcher.Move(0, -1))); break;
                case 0x28: Dispatcher.BeginInvoke(new Action(() => switcher.Move(0, 1))); break;
                case 0x08: Dispatcher.BeginInvoke(new Action(() => switcher.Backspace())); break;
                case 0x20: Dispatcher.BeginInvoke(new Action(() => switcher.ToggleMark())); break;   // Boşluk: pencere grubuna ekle
                default:
                    if (switcher.Query.Length == 0 && vk == 0x57) { Dispatcher.BeginInvoke(new Action(() => switcher.CloseSelected())); break; }    // W
                    if (switcher.Query.Length == 0 && vk == 0x51) { Dispatcher.BeginInvoke(new Action(() => switcher.QuitSelectedApp())); break; } // Q
                    if (switcher.Query.Length == 0 && vk == 0x48) { Dispatcher.BeginInvoke(new Action(() => switcher.HideSelectedApp())); break; } // H
                    char c = KeyChar(k);
                    if (c != '\0') Dispatcher.BeginInvoke(new Action(() => switcher.Type(c)));
                    break;
            }
            return (IntPtr)1;
        }

        // Öndeki pencere bir gruptaysa grup kısayolları. 1 döndürürse tuş yutulur.
        //   Win+ok: o yöndeki grup penceresine geç      Ctrl+Alt+Tab (Shift: geri): sırayla dolaş
        //   Ctrl+Alt+ok: sınırı it (adım ayarlardan)      Ctrl+Alt+Shift+ok: yer değiştir
        //   Ctrl+Alt+Boşluk: düzen değiştir (Shift: eşitle)   Ctrl+Alt+Enter: ana pencere yap   Ctrl+Alt+Backspace: grubu çöz
        readonly HashSet<uint> groupSwallowUp = new HashSet<uint>();
        IntPtr GroupHook(KBDLLHOOKSTRUCT k, bool down, bool up)
        {
            uint vk = k.vkCode;
            if (up && groupSwallowUp.Remove(vk)) return (IntPtr)1;
            if (!down) return IntPtr.Zero;
            bool isArrow = vk >= 0x25 && vk <= 0x28;
            if (!isArrow && vk != 0x09 && vk != 0x20 && vk != 0x0D && vk != 0x08) return IntPtr.Zero;
            IntPtr fg = N.GetForegroundWindow();
            if (!groups.IsGrouped(fg)) return IntPtr.Zero;
            bool win = (N.GetAsyncKeyState(0x5B) & 0x8000) != 0 || (N.GetAsyncKeyState(0x5C) & 0x8000) != 0;
            bool ctrl = (N.GetAsyncKeyState(0x11) & 0x8000) != 0, alt = (N.GetAsyncKeyState(0x12) & 0x8000) != 0 || (k.flags & 0x20) != 0;
            bool shift = (N.GetAsyncKeyState(0x10) & 0x8000) != 0;
            int dx = vk == 0x25 ? -1 : vk == 0x27 ? 1 : 0, dy = vk == 0x26 ? -1 : vk == 0x28 ? 1 : 0;
            Action act = null;
            if (win && !ctrl && !alt && isArrow)
            {
                winOther = true;
                N.keybd_event(0xE8, 0, 0, OwnInputTagU);   // maske: Win bırakılınca Başlat açılmasın
                N.keybd_event(0xE8, 0, 2, OwnInputTagU);
                act = () => groups.FocusDirection(fg, dx, dy);
            }
            else if (ctrl && alt && !win)
            {
                if (vk == 0x09) act = () => groups.Cycle(fg, shift);
                else if (isArrow && shift) act = () => groups.Swap(fg, dx + dy);
                else if (isArrow) act = () => groups.Nudge(fg, dx, dy);
                else if (vk == 0x20) act = shift ? (Action)(() => groups.Equalize(fg)) : () => groups.CycleLayout(fg);
                else if (vk == 0x0D) act = () => groups.MakeMain(fg);
                else if (vk == 0x08) act = () => groups.Ungroup(fg);
            }
            if (act == null) return IntPtr.Zero;
            groupSwallowUp.Add(vk);
            Dispatcher.BeginInvoke(new Action(() => { try { act(); } catch (Exception ex) { Log("Grup komutu: " + ex.Message); } }));
            return (IntPtr)1;
        }

        // Tuşu, öndeki pencerenin klavye düzenine göre karaktere çevirir (Türkçe harfler dahil)
        static char KeyChar(KBDLLHOOKSTRUCT k)
        {
            try
            {
                var ks = new byte[256];
                if ((N.GetAsyncKeyState(0x10) & 0x8000) != 0) ks[0x10] = 0x80;
                uint pid;
                IntPtr hkl = N.GetKeyboardLayout(N.GetWindowThreadProcessId(N.GetForegroundWindow(), out pid));
                var sb = new StringBuilder(8);
                int n = N.ToUnicodeEx(k.vkCode, k.scanCode, ks, sb, sb.Capacity, 0x4, hkl);   // 0x4: klavye durumunu değiştirme
                if (n == 1 && !char.IsControl(sb[0])) return sb[0];
            }
            catch { }
            return '\0';
        }

        // ---------------------------------------------------------- pencere yerleştirme kısayolları (Ctrl+Alt+...)
        // ← → ↑ ↓ Enter D F G, Shift+← Shift+→ (üçte iki). E ve T kullanılmaz: Türkçe klavyede AltGr+E = €, AltGr+T = ₺
        static readonly uint[] LayoutKeys = { 0x25, 0x27, 0x26, 0x28, 0x0D, 0x44, 0x46, 0x47, 0x25, 0x27 };
        static readonly uint[] LayoutShift = { 0, 0, 0, 0, 0, 0, 0, 0, 0x4, 0x4 };   // MOD_SHIFT
        const int WidgetsHotkeyId = 31;                                                   // Ctrl+Alt+W: widget'ları öne getir
        const int SpotlightHotkeyId = 32, MissionHotkeyId = 33, ClipHotkeyId = 34, ShotHotkeyId = 35;   // 35, 36, 37: ekran görüntüsü 3/4/5
        public static readonly Dictionary<string, int> PanelArgs = new Dictionary<string, int>
        { { "--calendar", 7 }, { "--spotlight", 1 }, { "--control-center", 2 }, { "--mission-control", 3 }, { "--clipboard", 4 }, { "--screenshot", 5 } };
        const int StacksHotkeyId = 30, TopmostHotkeyId = 38, StageHotkeyId = 39, DimHotkeyId = 40;                                                    // Ctrl+Alt+Y: masaüstü yığınlarını öne getir
        string lastLayoutKey; DateTime lastLayoutAt; int layoutCycle;

        void InstallLayoutHotkeys()
        {
            RemoveLayoutHotkeys();
            if (hwnd == IntPtr.Zero) return;
            if (cfg.widgetsHotkey && !N.RegisterHotKey(hwnd, WidgetsHotkeyId, 0x4000 | 0x2 | 0x1, 0x57))   // Ctrl+Alt+W
                Log("Ctrl+Alt+W başka bir program tarafından kullanılıyor");
            if (cfg.stacksHotkey && !N.RegisterHotKey(hwnd, StacksHotkeyId, 0x4000 | 0x2 | 0x1, 0x59))   // Ctrl+Alt+Y
                Log("Ctrl+Alt+Y başka bir program tarafından kullanılıyor");
            if (cfg.spotlight)
            {
                string sk = (cfg.spotlightHotkey ?? "alt+space").ToLowerInvariant();
                uint smods = 0x4000 | (sk.StartsWith("ctrl") ? 0x2u : 0x1u) | (sk.Contains("shift") ? 0x4u : 0u);
                if (sk != (cfg.launchpadHotkey ?? "").ToLowerInvariant() && !N.RegisterHotKey(hwnd, SpotlightHotkeyId, smods, 0x20)) Log("Spotlight kısayolu kullanılıyor: " + sk);
            }
            if (cfg.missionHotkey && !N.RegisterHotKey(hwnd, MissionHotkeyId, 0x4000 | 0x2 | 0x1 | 0x4, 0x26)) Log("Ctrl+Alt+Shift+Up başka bir program tarafından kullanılıyor");
            if (cfg.clipboardHistory && !N.RegisterHotKey(hwnd, ClipHotkeyId, 0x4000 | 0x2 | 0x1, 0x56)) Log("Ctrl+Alt+V başka bir program tarafından kullanılıyor");
            if (cfg.topmostHotkey && !N.RegisterHotKey(hwnd, TopmostHotkeyId, 0x4000 | 0x2 | 0x1 | 0x4, 0x54)) Log("Ctrl+Alt+Shift+T başka bir program tarafından kullanılıyor");
            if (cfg.stageHotkey && !N.RegisterHotKey(hwnd, StageHotkeyId, 0x4000 | 0x2 | 0x1 | 0x4, 0x53)) Log("Ctrl+Alt+Shift+S başka bir program tarafından kullanılıyor");
            if (cfg.focusDimHotkey && !N.RegisterHotKey(hwnd, DimHotkeyId, 0x4000 | 0x2 | 0x1 | 0x4, 0x46)) Log("Ctrl+Alt+Shift+F başka bir program tarafından kullanılıyor");
            if (cfg.screenshotHotkeys)
                for (int i = 0; i < 3; i++)
                    if (!N.RegisterHotKey(hwnd, ShotHotkeyId + i, 0x4000 | 0x2 | 0x1 | 0x4, (uint)(0x33 + i))) Log("Ctrl+Alt+Shift+" + (3 + i) + " kullanılıyor");
            if (!cfg.windowHotkeys) return;
            var failed = new List<string>();
            for (int i = 0; i < LayoutKeys.Length; i++)
                if (!N.RegisterHotKey(hwnd, 10 + i, 0x4000 | 0x2 | 0x1 | LayoutShift[i], LayoutKeys[i])) failed.Add("0x" + LayoutKeys[i].ToString("X"));   // MOD_NOREPEAT|CONTROL|ALT
            if (failed.Count > 0) Log("Bazı pencere kısayolları başka bir program tarafından kullanılıyor: " + string.Join(", ", failed));
        }

        void RemoveLayoutHotkeys()
        {
            if (hwnd == IntPtr.Zero) return;
            for (int i = 0; i < LayoutKeys.Length; i++) N.UnregisterHotKey(hwnd, 10 + i);
            N.UnregisterHotKey(hwnd, StacksHotkeyId);
            N.UnregisterHotKey(hwnd, WidgetsHotkeyId);
            foreach (int id in new[] { SpotlightHotkeyId, MissionHotkeyId, ClipHotkeyId, ShotHotkeyId, ShotHotkeyId + 1, ShotHotkeyId + 2, TopmostHotkeyId, StageHotkeyId, DimHotkeyId }) N.UnregisterHotKey(hwnd, id);
        }

        public void SetSpotlight(bool on, string key) { cfg.spotlight = on; if (key != null) cfg.spotlightHotkey = key; SaveConfig(); InstallLayoutHotkeys(); }
        public void SetMissionHotkey(bool on) { cfg.missionHotkey = on; SaveConfig(); InstallLayoutHotkeys(); }
        public void SetScreenshotHotkeys(bool on) { cfg.screenshotHotkeys = on; SaveConfig(); InstallLayoutHotkeys(); }
        public void SetTopmostHotkey(bool on) { cfg.topmostHotkey = on; SaveConfig(); InstallLayoutHotkeys(); }
        public void SetDimHotkey(bool on) { cfg.focusDimHotkey = on; SaveConfig(); InstallLayoutHotkeys(); }
        public void SetStageHotkey(bool on) { cfg.stageHotkey = on; SaveConfig(); InstallLayoutHotkeys(); }
        public void SetStacksHotkey(bool on) { cfg.stacksHotkey = on; SaveConfig(); InstallLayoutHotkeys(); }

        public void SetWindowHotkeys(bool on) { cfg.windowHotkeys = on; SaveConfig(); InstallLayoutHotkeys(); }

        void OnLayoutHotkey(int id)
        {
            IntPtr h = N.GetForegroundWindow();
            if (IsShellOrSelf(h) || !N.IsWindowVisible(h)) return;
            if (groups != null && groups.IsGrouped(h)) return;   // grup pencereleri kendi kısayollarını kullanır
            // aynı kısayola 2 sn içinde tekrar basılırsa ½ → ⅔ → ⅓ arasında dön
            string key = id + ":" + h.ToInt64();
            if (key == lastLayoutKey && (DateTime.Now - lastLayoutAt).TotalSeconds < 2) layoutCycle = (layoutCycle + 1) % 3; else layoutCycle = 0;
            lastLayoutKey = key; lastLayoutAt = DateTime.Now;
            double[] widths = { 0.5, 2.0 / 3, 1.0 / 3 };
            double f = widths[layoutCycle];
            try
            {
                switch (id - 10)
                {
                    case 0: MenuBarWindow.Place(h, wa => MenuBarWindow.Span(wa, 0, f)); break;
                    case 1: MenuBarWindow.Place(h, wa => MenuBarWindow.Span(wa, 1 - f, f)); break;
                    case 2: MenuBarWindow.Place(h, wa => wa); break;
                    case 3: MenuBarWindow.Place(h, MenuBarWindow.Centered); break;
                    case 4: N.ShowWindow(h, N.IsZoomed(h) ? 9 : 3); break;
                    case 5: MenuBarWindow.Place(h, wa => MenuBarWindow.Part(wa, 0, 3)); break;
                    case 6: MenuBarWindow.Place(h, wa => MenuBarWindow.Part(wa, 1, 3)); break;
                    case 7: MenuBarWindow.Place(h, wa => MenuBarWindow.Part(wa, 2, 3)); break;
                    case 8: MenuBarWindow.Place(h, wa => MenuBarWindow.Span(wa, 0, 2.0 / 3)); break;
                    case 9: MenuBarWindow.Place(h, wa => MenuBarWindow.Span(wa, 1.0 / 3, 2.0 / 3)); break;
                }
            }
            catch (Exception ex) { Log("Pencere yerleştirilemedi: " + ex.Message); }
        }

        public void SetHotkey(string k)
        {
            cfg.launchpadHotkey = k;
            SaveConfig();
            InstallHotkey();
        }

        public static void ForceForeground(IntPtr h) { Activate(h); }
        public void ToggleLaunchpad() { if (launchpad != null) launchpad.Toggle(); }

        static void OpenStart()
        {
            N.keybd_event(0x5B, 0, 1, OwnInputTagU);
            N.keybd_event(0x5B, 0, 2 | 1, OwnInputTagU);
        }

        static void Launch(DockItemConfig c)
        {
            try
            {
                if (string.IsNullOrEmpty(c.launch)) return;
                if (c.launch.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || c.launch.StartsWith("::"))
                {
                    Process.Start("explorer.exe", c.launch);
                    return;
                }
                var psi = new ProcessStartInfo(c.launch) { UseShellExecute = true, Arguments = c.args ?? "" };
                try { string wd = System.IO.Path.GetDirectoryName(c.launch); if (!string.IsNullOrEmpty(wd)) psi.WorkingDirectory = wd; } catch { }
                Process.Start(psi);
            }
            catch (Exception ex) { Log("Başlatılamadı (" + c.launch + "): " + ex.Message); }
        }

        static void Activate(IntPtr h)
        {
            if (N.IsIconic(h)) N.ShowWindow(h, 9);   // SW_RESTORE
            N.SetForegroundWindow(h);
            if (N.GetForegroundWindow() == h) return;
            uint pid;
            uint ft = N.GetWindowThreadProcessId(N.GetForegroundWindow(), out pid);
            uint me = N.GetCurrentThreadId();
            N.AttachThreadInput(me, ft, true);
            N.BringWindowToTop(h);
            N.SetForegroundWindow(h);
            N.AttachThreadInput(me, ft, false);
        }

        void Bounce(DockEntry e)
        {
            var a = new DoubleAnimation(0, -cfg.iconSize * 0.45, TimeSpan.FromMilliseconds(280))
            {
                AutoReverse = true, RepeatBehavior = new RepeatBehavior(3),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            e.bounce.BeginAnimation(TranslateTransform.YProperty, a);
        }

        void Unpin(DockEntry e)
        {
            if (e.Kind == "launchpad") return;
            pinned.Remove(e);
            cfg.items.Remove(e.cfg);
            SaveConfig();
            RebuildPanel();
            RefreshRunning();
        }

        void Pin(DockEntry e)
        {
            extras.Remove(e);
            e.pinned = true; e.runKey = null;
            pinned.Add(e);
            cfg.items.Add(e.cfg);
            SaveConfig();
            RebuildPanel();
            RefreshRunning();
        }

        static void CloseApp(DockEntry e)
        {
            foreach (var w in e.wins) N.PostMessage(w.h, 0x10, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
        }

        // ---------------------------------------------------------- sürükle-bırak
        void OnDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.None; }
            else
            {
                var en = FindEntry(e.OriginalSource as DependencyObject);
                e.Effects = (en != null && en.Kind == "trash") ? DragDropEffects.Move : DragDropEffects.Link;
                LiftTrash(en != null && en.Kind == "trash");
            }
            e.Handled = true;
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            LiftTrash(false);
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            var en = FindEntry(e.OriginalSource as DependencyObject);
            if (en != null && en.Kind == "trash")
            {
                foreach (var f in files)
                {
                    try
                    {
                        if (Directory.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        else if (File.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    }
                    catch (Exception ex) { Log("Çöpe atılamadı: " + ex.Message); }
                }
                RefreshTrash();
                Crumple(trash);
                return;
            }
            foreach (var f in files) AddPinnedPath(f);
            SaveConfig();
            RebuildPanel();
            RefreshRunning();
        }

        void AddPinnedPath(string path)
        {
            var c = new DockItemConfig { kind = "app", launch = path, name = System.IO.Path.GetFileNameWithoutExtension(path) };
            string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (Directory.Exists(path)) { c.kind = "folder"; c.name = new DirectoryInfo(path).Name; }
            else if (ext == ".exe") { c.exe = path; c.name = FileDesc(path); }
            else if (ext == ".lnk")
            {
                string t = ResolveLnk(path);
                if (t != null && t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) c.exe = t;
            }
            cfg.items.Add(c);
            pinned.Add(CreateEntry(c, true));
        }

        static string ResolveLnk(string path)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic sh = Activator.CreateInstance(t);
                dynamic lnk = sh.CreateShortcut(path);
                string target = lnk.TargetPath;
                return string.IsNullOrEmpty(target) ? null : target;
            }
            catch { return null; }
        }

        // ---------------------------------------------------------- menüler
        MenuItem Mi(string text, Action a)
        {
            var m = new MenuItem { Header = text, Style = (Style)menuRes["DockMenuItem"] };
            if (a != null) m.Click += (s, e) => a(); else m.IsEnabled = false;
            return m;
        }

        MenuItem Check(string text, bool on, Action a) { return Mi((on ? "✓  " : "     ") + text, a); }

        Separator Sep() { return new Separator { Style = (Style)menuRes["DockSep"] }; }

        void ShowMenu(ContextMenu cm)
        {
            cm.Style = (Style)menuRes["DockMenu"];
            cm.PlacementTarget = this;
            cm.Placement = PlacementMode.MousePoint;
            cm.Closed += (s, e) => { menuOpen = false; };
            menuOpen = true;
            FadeLabel(false);
            cm.IsOpen = true;
        }

        void EntryMenu(DockEntry e)
        {
            if (e.Kind == "minwin") { MiniMenu(e); return; }
            if (e.Kind == "downloads") { DownloadsMenu(e); return; }
            var cm = new ContextMenu();
            if (e.Kind == "launchpad")
            {
                string hk = (cfg.launchpadHotkey ?? "win").ToLowerInvariant();
                cm.Items.Add(Mi(L.T("Launchpad'i Aç"), () => Click(e)));
                cm.Items.Add(Mi(L.T("Windows Başlat Menüsünü Aç"), OpenStart));
                cm.Items.Add(Sep());
                cm.Items.Add(Mi(L.T("Launchpad kısayolu:"), null));
                cm.Items.Add(Check(L.T("Windows tuşu"), hk == "win", () => SetHotkey("win")));
                cm.Items.Add(Check("F4", hk == "f4", () => SetHotkey("f4")));
                cm.Items.Add(Check("Ctrl + Space", hk == "ctrl+space", () => SetHotkey("ctrl+space")));
                cm.Items.Add(Check("Alt + Space", hk == "alt+space", () => SetHotkey("alt+space")));
                cm.Items.Add(Check(L.T("Kısayol yok"), hk == "none", () => SetHotkey("none")));
                ShowMenu(cm);
                return;
            }
            if (e.Kind == "trash")
            {
                cm.Items.Add(Mi(L.T("Çöp Kutusunu Aç"), () => Click(e)));
                cm.Items.Add(Mi(L.T("Çöp Kutusunu Boşalt…"), EmptyTrash));
                ShowMenu(cm); return;
            }
            if (e.wins.Count > 0)
            {
                foreach (var w in e.wins.Take(10))
                {
                    var wh = w.h;
                    string t = w.title.Length > 60 ? w.title.Substring(0, 57) + "…" : w.title;
                    cm.Items.Add(Mi(t, () => Activate(wh)));
                }
                cm.Items.Add(Sep());
            }
            if (e.Kind == "folder") cm.Items.Add(Mi(L.T("Klasörü Aç"), () => Click(e)));
            else cm.Items.Add(Mi(e.wins.Count > 0 ? L.T("Yeni Pencere") : L.T("Aç"), () => { Launch(e.cfg); if (e.wins.Count == 0) Bounce(e); }));
            cm.Items.Add(e.pinned ? Mi(L.T("Dock'tan Kaldır"), () => Unpin(e)) : Mi(L.T("Dock'ta Tut"), () => Pin(e)));
            if (e.wins.Count > 0) { cm.Items.Add(Sep()); cm.Items.Add(Mi(L.T("Çık"), () => CloseApp(e))); }
            ShowMenu(cm);
        }

        void DockMenu()
        {
            var cm = new ContextMenu();
            cm.Items.Add(Mi(L.T("     Ayarlar…"), OpenSettings));
            cm.Items.Add(Sep());
            cm.Items.Add(Check(L.T("Büyütme"), cfg.magnification, () => { cfg.magnification = !cfg.magnification; SaveConfig(); }));
            cm.Items.Add(Check(L.T("Otomatik gizle"), cfg.autoHide == "always", () => SetAutoHide(cfg.autoHide == "always" ? "smart" : "always")));
            cm.Items.Add(Check(L.T("Pencere önizlemeleri"), cfg.previews, () => { cfg.previews = !cfg.previews; SaveConfig(); }));
            cm.Items.Add(Sep());
            cm.Items.Add(Mi(L.T("     Dock'u kapat"), () => Close()));
            ShowMenu(cm);
        }

        // ---------------------------------------------------------- ayarlar penceresinin kullandığı yöntemler
        SettingsWindow settings;

        public void OpenSettings(string page)
        {
            OpenSettings();
            if (settings != null && page != null) settings.GoTo(page);
        }

        public void OpenSettings()
        {
            try
            {
                if (settings == null)
                {
                    settings = new SettingsWindow(this);
                    settings.Closed += (s, e) => settings = null;
                    settings.Show();
                }
                if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
                settings.Activate();
                ForceForeground(new WindowInteropHelper(settings).Handle);
            }
            catch (Exception ex) { Log("Ayarlar penceresi açılamadı: " + ex); }
        }

        public void SetIconSizes(int icon, int magnified)
        {
            cfg.iconSize = Math.Max(28, Math.Min(128, icon));
            cfg.magnifiedSize = Math.Max(cfg.iconSize, Math.Min(196, magnified));
            SaveConfig(); RecreateAll(true);
        }

        public void SetTheme(string t) { cfg.theme = t; SaveConfig(); RecreateAll(true); }
        public void SetDockStyle(string st) { cfg.dockStyle = st; SaveConfig(); RecreateAll(true); }
        public void SetMenuBarStyle(string st) { cfg.menuBarStyle = st; SaveConfig(); if (cfg.menuBar) { StopMenuBar(); StartMenuBar(); } }
        public void SetGlassMode(string m) { cfg.glassMode = m; MB.GlassMode = m; SaveConfig(); RecreateAll(true); }
        public string GlassMode { get { return cfg.glassMode ?? "auto"; } }

        // Dil değişince tüm metinler yeniden oluşsun diye Frost kendini yeniden başlatır
        public void SetLanguage(string lang)
        {
            if ((cfg.language ?? "auto") == lang) return;
            cfg.language = lang; SaveConfig();
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & start \"\" \"" + exe + "\"") { CreateNoWindow = true, UseShellExecute = false });
            }
            catch (Exception ex) { Log("Restart failed: " + ex.Message); return; }
            Close();
        }

        public void SetAutoHide(string mode)
        {
            cfg.autoHide = mode;
            SaveConfig();
            RegisterAppBar();
        }

        public void SetReserveSpace(bool on) { cfg.reserveSpace = on; SaveConfig(); RegisterAppBar(); }

        public void SetHideTaskbar(bool on)
        {
            cfg.hideTaskbar = on;
            if (on) HideTaskbar(); else ShowTaskbar();
            SaveConfig();
        }

        public void SetGlass(bool on) { cfg.glass = on; SaveConfig(); RecreateAll(true); }

        public void SetMenuBarAutoHide(bool on)
        {
            if (Bars.Any()) foreach (var b in Bars) b.SetAutoHide(on);
            else { cfg.menuBarAutoHide = on; SaveConfig(); }
        }

        public void RefreshMenuBar() { foreach (var b in Bars) b.ApplyTheme(); }
        public void ApplyMenuStatusIcons() { foreach (var b in Bars) b.ApplyStatusIcons(); }
        public void SetDockFollowsPointer(bool on)
        {
            cfg.dockFollowsPointer = on; SaveConfig();
            if (!on) { var mons = N.Monitors(); if (mons.Count > 0 && !SameRect(mons[0].rcMonitor, DockMonitor)) MoveToMonitor(mons[0].rcMonitor); }
        }
        public void SetMenuBarAllScreens(bool on) { cfg.menuBarAllScreens = on; SaveConfig(); if (cfg.menuBar) { StopMenuBar(); StartMenuBar(); } }

        public void ResetLaunchpadHidden()
        {
            cfg.launchpadHidden.Clear(); SaveConfig();
            if (launchpad != null) launchpad.Reload();
        }

        public static string ConfigPath { get { return CfgPath; } }

        public static bool IsAutostart()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("FrostDock") != null; }
            catch { return false; }
        }

        public static void SetAutostart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("FrostDock", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
                    else k.DeleteValue("FrostDock", false);
                }
            }
            catch (Exception ex) { Log("Başlangıç ayarı değiştirilemedi: " + ex.Message); }
        }

        // ---------------------------------------------------------- yardımcılar
        static readonly object logLock = new object();
        static readonly Dictionary<string, KeyValuePair<DateTime, int>> logRepeats = new Dictionary<string, KeyValuePair<DateTime, int>>();

        // Günlüğe yazar. Aynı ileti bir dakika içinde 3 kereden fazla gelirse (sürekli tekrarlayan bir hata) yazılmaz,
        // dakika dolunca kaç kez atlandığı yazılır. Dosya 2 MB'ı aşınca dock.old.log olur.
        public static void Log(string s)
        {
            try
            {
                lock (logLock)
                {
                    var now = DateTime.Now;
                    string key = s == null ? "" : s.Substring(0, Math.Min(160, s.Length));
                    string skipped = null;
                    KeyValuePair<DateTime, int> rep;
                    if (logRepeats.TryGetValue(key, out rep) && (now - rep.Key).TotalSeconds < 60)
                    {
                        logRepeats[key] = new KeyValuePair<DateTime, int>(rep.Key, rep.Value + 1);
                        if (rep.Value + 1 > 3) return;
                    }
                    else
                    {
                        if (rep.Value > 3) skipped = "(önceki ileti son bir dakikada " + (rep.Value - 3) + " kez daha tekrarlandı)";
                        logRepeats[key] = new KeyValuePair<DateTime, int>(now, 1);
                        if (logRepeats.Count > 500) logRepeats.Clear();
                    }
                    Directory.CreateDirectory(Dir);
                    string file = System.IO.Path.Combine(Dir, "dock.log");
                    var fi = new FileInfo(file);
                    if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                    {
                        string old = System.IO.Path.Combine(Dir, "dock.old.log");
                        try { File.Delete(old); File.Move(file, old); } catch { }
                    }
                    string stamp = now.ToString("yyyy-MM-dd HH:mm:ss") + "  ";
                    File.AppendAllText(file, (skipped != null ? stamp + skipped + Environment.NewLine : "") + stamp + s + Environment.NewLine);
                }
            }
            catch { }
        }

        // Sorun bildirimlerinde işe yarasın diye açılışta sistemin kısa özeti
        public static string SystemSummary()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("Windows ").Append(Environment.OSVersion.Version);
                try { var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"); if (k != null) sb.Append(" (build ").Append(k.GetValue("CurrentBuild")).Append('.').Append(k.GetValue("UBR")).Append(')'); } catch { }
                sb.Append(", ").Append(Environment.ProcessorCount).Append(" çekirdek");
                try
                {
                    var ms = new MEMORYSTATUSEX(); ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                    if (GlobalMemoryStatusEx(ref ms)) sb.AppendFormat(", RAM {0:N1} GB", ms.ullTotalPhys / 1073741824.0);
                } catch { }
                sb.Append(", WPF çizim düzeyi ").Append(RenderCapability.Tier >> 16).Append(" (0 = yazılımla çizim)");
                sb.AppendFormat(", ana ekran {0}x{1}", SysMetric(0), SysMetric(1));
                sb.Append(", ekran sayısı ").Append(SysMetric(80));
                try { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) sb.AppendFormat(", ölçek %{0:N0}", g.DpiX / 96 * 100); } catch { }
                bool battery = false; try { var ps = new SYSTEM_POWER_STATUS(); if (GetSystemPowerStatus(out ps)) battery = ps.BatteryFlag != 128 && ps.BatteryFlag != 255; } catch { }
                sb.Append(battery ? ", pil var" : ", pil yok");
                return sb.ToString();
            }
            catch (Exception ex) { return "sistem özeti alınamadı: " + ex.Message; }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("user32.dll", EntryPoint = "GetSystemMetrics")] static extern int SysMetric(int i);

        static string Pretty(string json)
        {
            var sb = new StringBuilder(); int ind = 0; bool q = false;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (q)
                {
                    sb.Append(ch);
                    if (ch == '\\' && i + 1 < json.Length) sb.Append(json[++i]);
                    else if (ch == '"') q = false;
                    continue;
                }
                switch (ch)
                {
                    case '"': q = true; sb.Append(ch); break;
                    case '{': case '[': sb.Append(ch); ind++; sb.Append('\n').Append(' ', ind * 2); break;
                    case '}': case ']': ind--; sb.Append('\n').Append(' ', ind * 2).Append(ch); break;
                    case ',': sb.Append(ch).Append('\n').Append(' ', ind * 2); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------ giriş noktası
    public static class Program
    {
        // Eski adla (MacTema) kurulmuş sürümün ayarlarını, notlarını ve yedeklerini bir kez yeni klasöre taşır;
        // eski otomatik başlatma kaydını yenisiyle değiştirir.
        static void MigrateFromMacTema()
        {
            try
            {
                string old = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacTema");
                string dir = DockWindow.Dir;
                if (Directory.Exists(old) && !File.Exists(System.IO.Path.Combine(dir, "dock.json")))
                {
                    Directory.CreateDirectory(dir);
                    foreach (var name in new[] { "dock.json", "notlar.txt" })
                    {
                        string src = System.IO.Path.Combine(old, name);
                        if (File.Exists(src)) File.Copy(src, System.IO.Path.Combine(dir, name == "notlar.txt" ? "notes.txt" : name), false);
                    }
                    string bak = System.IO.Path.Combine(old, "yedek"), bakNew = System.IO.Path.Combine(dir, "backup");
                    if (Directory.Exists(bak) && !Directory.Exists(bakNew))
                    {
                        Directory.CreateDirectory(bakNew);
                        foreach (var f in Directory.GetFiles(bak)) File.Copy(f, System.IO.Path.Combine(bakNew, System.IO.Path.GetFileName(f)), false);
                    }
                    DockWindow.Log("Settings migrated from MacTema.");
                }
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (k != null && k.GetValue("MacTemaDock") != null)
                    {
                        k.DeleteValue("MacTemaDock", false);
                        k.SetValue("FrostDock", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
                    }
                }
            }
            catch (Exception ex) { DockWindow.Log("Migration failed: " + ex.Message); }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            UiProfiler.Ui = Thread.CurrentThread;
            if (args.Length > 1 && args[0] == "--guard") return Guard.Run(args[1]);
            if (args.Length > 0 && args[0] == "--quit")
            {
                IntPtr h = N.FindWindow(null, "Frost Dock");
                if (h != IntPtr.Zero) N.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }
            string action = null;
            if (args.Length > 0 && (args[0] == "--launchpad" || args[0] == "--settings" || DockWindow.PanelArgs.ContainsKey(args[0]))) action = args[0];
            bool created;
            using (var m = new Mutex(true, "Frost.Dock.Instance", out created))
            {
                if (!created)
                {
                    // Dock zaten çalışıyor: penceresi hazır olana kadar bekle, mesajı ilet, ulaştığını doğrula
                    if (action != null) SendToRunningDock(action);
                    return 0;
                }
                // Dock çalışmıyordu: bu süreç Dock olarak başlar, hazır olunca istenen pencereyi açar
                MigrateFromMacTema();
                Backup.ApplyPending();
                DockWindow.StartupAction = action;
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                DockWindow w = null;
                app.DispatcherUnhandledException += (s, e) => { DockWindow.Log("Hata: " + e.Exception); e.Handled = true; };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => { DockWindow.Log("Ölümcül hata: " + e.ExceptionObject); if (w != null) w.EmergencyRestore(); };
                DockWindow.Log("Dock başlatıldı. " + DockWindow.SystemSummary());
                app.SessionEnding += (s, e) => DockWindow.Log("Windows oturumu kapanıyor: " + e.ReasonSessionEnding);
                w = new DockWindow();
                Guard.Start();   // beklenmedik kapanmada Frost'u yeniden başlatır
                app.Run(w);
                Guard.MarkCleanExit();
                DockWindow.Log("Uygulama döngüsü bitti.");
            }
            return 0;
        }

        static void SendToRunningDock(string action)
        {
            uint msg = action == "--launchpad" ? 0x8001u : action == "--settings" ? 0x8002u : 0x8005u;
            IntPtr wp = DockWindow.PanelArgs.ContainsKey(action) ? (IntPtr)DockWindow.PanelArgs[action] : IntPtr.Zero;
            string expect = action == "--settings" ? L.T("Frost Ayarları") : null;
            IntPtr h = IntPtr.Zero;
            for (int i = 0; i < 75 && h == IntPtr.Zero; i++)   // en fazla 15 sn: soğuk açılışta simgeler yüklenirken pencere geç oluşur
            {
                h = N.FindWindow(null, "Frost Dock");
                if (h == IntPtr.Zero) Thread.Sleep(200);
            }
            if (h == IntPtr.Zero) { DockWindow.Log(action + ": Dock penceresi bulunamadı."); return; }
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                N.AllowSetForegroundWindow(pid);
                N.PostMessage(h, msg, wp, IntPtr.Zero);
                if (expect == null) return;
                for (int i = 0; i < 10; i++)
                {
                    Thread.Sleep(150);
                    if (N.FindWindow(null, expect) != IntPtr.Zero) return;
                }
            }
            DockWindow.Log(action + ": Dock mesajı aldı ama pencere açılmadı.");
        }
    }
}

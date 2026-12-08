// Frost Masaüstü Yığınları: masaüstü dosyalarını türlerine göre düzenli yığınlar halinde gösterir.
// Hiçbir dosya taşınmaz; Windows'un masaüstü simgeleri gizlenir, kapatınca geri açılır.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Frost
{
    public class StackItem
    {
        public string path, name;
        public bool isDir;
        public DateTime modified;
        public long size;

        public static StackItem From(FileSystemInfo fi)
        {
            bool isDir = (fi.Attributes & FileAttributes.Directory) != 0;
            string ext = fi.Extension ?? "";
            bool link = ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase);
            long size = 0;
            var f = fi as FileInfo;
            if (f != null) { try { size = f.Length; } catch { } }
            return new StackItem { path = fi.FullName, name = isDir || !link ? fi.Name : Path.GetFileNameWithoutExtension(fi.Name), isDir = isDir, modified = fi.LastWriteTime, size = size };
        }
    }

    public class StackCategory
    {
        public string key, title;
        public List<StackItem> items = new List<StackItem>();
    }

    public class DesktopStacks : Window
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        const double ColW = 130, CellH = 128;

        // tür sırası: ekranda yukarıdan aşağıya
        static readonly string[][] Kinds =
        {
            new[] { "folders", L.T("Klasörler") }, new[] { "apps", L.T("Programlar") }, new[] { "games", L.T("Oyunlar") }, new[] { "web", L.T("Web uygulamaları") },
            new[] { "dev", L.T("Geliştirme") }, new[] { "tools", L.T("Araçlar") },
            new[] { "images", L.T("Resimler") }, new[] { "docs", L.T("Belgeler") },
            new[] { "media", L.T("Medya") }, new[] { "archives", L.T("Arşivler") }, new[] { "code", L.T("Kod ve Web") },
            new[] { "other", L.T("Diğer") }, new[] { "shortcuts", L.T("Kısayollar") },
        };

        readonly DockWindow dock;
        IntPtr hwnd;
        readonly StackPanel column;
        List<StackCategory> cats = new List<StackCategory>();
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        readonly DispatcherTimer debounce;
        StackPopup popup;

        public DesktopStacks(DockWindow d)
        {
            dock = d;
            Title = "Frost Masaüstü Yığınları";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = false; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            AllowDrop = true;
            column = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            // öne getirilince yığınların arkasında okunaklı bir zemin olsun (masaüstündeyken görünmez)
            backdrop = new Border { Child = column, CornerRadius = new CornerRadius(20), Padding = new Thickness(0, 8, 0, 2), VerticalAlignment = VerticalAlignment.Top };
            Content = backdrop;
            TextOptions.SetTextFormattingMode(column, TextFormattingMode.Display);
            Reposition();

            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000);   // araç penceresi, odak almaz
                int on = 1;
                MB.DwmSetWindowAttribute(hwnd, 12, ref on, 4);   // DWMWA_EXCLUDED_FROM_PEEK: köşe önizlemesinde yığınlar da görünsün
                HwndSource.FromHwnd(hwnd).AddHook(WndProc);
            };
            Loaded += (s, e) => SendToBottom();

            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            debounce.Tick += (s, e) => { debounce.Stop(); Rebuild(); };
            foreach (var dir in Folders())
            {
                try
                {
                    var w = new FileSystemWatcher(dir) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
                    FileSystemEventHandler h = (s, e) => Dispatcher.BeginInvoke(new Action(() => { debounce.Stop(); debounce.Start(); }));
                    w.Created += h; w.Deleted += h; w.Changed += h;
                    w.Renamed += (s, e) => Dispatcher.BeginInvoke(new Action(() => { debounce.Stop(); debounce.Start(); }));
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch (Exception ex) { DockWindow.Log("Masaüstü izlenemiyor (" + dir + "): " + ex.Message); }
            }
        }

        // Pencere hep masaüstü katmanında, tüm uygulamaların arkasında kalsın
        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x21) { handled = true; return (IntPtr)3; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            if (msg == 0x46 && !front && !PeekOverlay.Raising)                                // WM_WINDOWPOSCHANGING: z-sırasını en alta sabitle (öne getirilmediyse)
            {
                var wp = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
                wp.hwndInsertAfter = new IntPtr(1);                    // HWND_BOTTOM
                wp.flags &= ~0x0004u;                                  // SWP_NOZORDER'ı kaldır
                Marshal.StructureToPtr(wp, l, false);
            }
            return IntPtr.Zero;
        }

        void SendToBottom()
        {
            if (hwnd != IntPtr.Zero && !front) N.SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        bool OnLeft { get { return !"right".Equals(dock.Config.stacksSide); } }

        public void Reposition()
        {
            Width = ColW;
            Left = OnLeft ? 16 : SystemParameters.PrimaryScreenWidth - ColW - 16;
            if (popup != null) popup.CloseSoft();
            Top = 30 + 18;   // menü çubuğunun altı
            Height = Math.Max(200, SystemParameters.PrimaryScreenHeight - Top - 120);   // Dock'un üstünde bitsin
        }

        static IEnumerable<string> Folders()
        {
            var list = new List<string>();
            foreach (var f in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) })
                if (!string.IsNullOrEmpty(f) && Directory.Exists(f) && !list.Contains(f, StringComparer.OrdinalIgnoreCase)) list.Add(f);
            return list;
        }

        // ---------------------------------------------------------- açma / kapama
        public void Start()
        {
            SetIconsHidden(dock, true);
            Rebuild();
            Show();
            SendToBottom();
            edgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            edgeTimer.Tick += (s, e) => EdgeTick();
            edgeTimer.Start();
        }

        public void Shutdown()
        {
            foreach (var w in watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch { } }
            watchers.Clear();
            debounce.Stop();
            if (edgeTimer != null) edgeTimer.Stop();
            if (popup != null) { popup.Close(); popup = null; }
            if (dock.Config.stacksHidIcons) SetIconsHidden(dock, false);
            Close();
        }

        // ---------------------------------------------------------- Windows masaüstü simgeleri
        static IntPtr FindDefView()
        {
            IntPtr progman = N.FindWindow("Progman", null);
            IntPtr dv = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv != IntPtr.Zero) return dv;
            IntPtr found = IntPtr.Zero;
            N.EnumWindows((h, l) =>
            {
                var cb = new System.Text.StringBuilder(32); N.GetClassName(h, cb, 32);
                if (cb.ToString() == "WorkerW")
                {
                    IntPtr x = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (x != IntPtr.Zero) { found = x; return false; }
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static bool IconsHidden()
        {
            try { return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideIcons", 0)) == 1; }
            catch { return false; }
        }

        // Masaüstünün kendi "Görünüm > Masaüstü simgelerini göster" komutu: sağ tık menüsü bozulmaz
        public static void SetIconsHidden(DockWindow dock, bool hide)
        {
            if (IconsHidden() == hide) return;
            IntPtr dv = FindDefView();
            if (dv == IntPtr.Zero) { DockWindow.Log("Masaüstü görünümü bulunamadı"); return; }
            SendMessage(dv, 0x0111, new IntPtr(0x7402), IntPtr.Zero);   // WM_COMMAND: simgeleri göster/gizle
            // simgeleri bizim gizlediğimizi kalıcı olarak not et: Frost beklenmedik kapansa bile sonra geri açılır
            dock.Config.stacksHidIcons = hide;
            dock.SaveSettings();
        }

        // ---------------------------------------------------------- tarama ve çizim
        static string KindOf(string path, bool isDir)
        {
            if (isDir) return "folders";
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".lnk": case ".url": return ShortcutKind(path);
                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".bmp": case ".webp": case ".heic": case ".tif": case ".tiff": case ".svg": return "images";
                case ".pdf": case ".doc": case ".docx": case ".xls": case ".xlsx": case ".ppt": case ".pptx": case ".txt": case ".md": case ".rtf": case ".odt": case ".csv": return "docs";
                case ".mp4": case ".mov": case ".avi": case ".mkv": case ".webm": case ".mp3": case ".ogg": case ".wav": case ".m4a": case ".flac": return "media";
                case ".zip": case ".rar": case ".7z": case ".tar": case ".gz": return "archives";
                case ".html": case ".htm": case ".css": case ".js": case ".ts": case ".json": case ".py": case ".cs": case ".xml": case ".ps1": case ".bat": return "code";
                default: return "other";
            }
        }

        // ---------------------------------------------------------- kısayolları hedefine göre ayır (Programlar, Oyunlar, Web ...)
        static readonly Dictionary<string, KeyValuePair<DateTime, string>> linkCache = new Dictionary<string, KeyValuePair<DateTime, string>>(StringComparer.OrdinalIgnoreCase);
        static object wsh;

        static readonly string[] GameUrl = { "steam://", "com.epicgames.launcher://", "uplay://", "origin://", "origin2://", "battlenet://", "goggalaxy://", "riotclient://", "rockstar://", "itch://" };
        static readonly string[] GameExe = { "steam.exe", "epicgameslauncher.exe", "launcherpatcher.exe", "rockstarlauncher.exe", "riotclientservices.exe", "battle.net.exe", "battle.net launcher.exe", "galaxyclient.exe", "eadesktop.exe", "origin.exe", "upc.exe", "ubisoftconnect.exe", "bootstrapper-v2.exe", "playnite.desktopapp.exe", "itch.exe", "minecraftlauncher.exe", "xboxpcapp.exe" };
        static readonly string[] GamePath = { @"\steamapps\", @"\games\", @"\epic games\", @"\riot games\", @"\rockstar games\", @"\gog galaxy\", @"\ubisoft\", @"\ea games\", @"\electronic arts\", @"\battle.net\", @"\paradox interactive\", @"\xboxgames\" };
        static readonly string[] GameFiles = { "steam_api64.dll", "steam_api.dll", "UnityPlayer.dll", "EOSSDK-Win64-Shipping.dll", "bink2w64.dll", "binkw64.dll", "binkw32.dll", "GameAssembly.dll", "PhysX3_x64.dll", "fmod.dll", "galaxy64.dll" };
        static readonly string[] DevWords = { "visual studio", "devenv", "code.exe", "cursor", "antigravity", "jetbrains", "intellij", "pycharm", "webstorm", "rider", "android studio", "docker", "unity", "unreal", "godot", "git-bash", "git bash", "github desktop", "postman", "notepad++", "sublime", "nmap", "zenmap", "wireshark", "putty", "winscp", "filezilla", "dbeaver", "heidisql", "mysql", "node.js", "python", "powershell", "windows terminal", "wt.exe", "blender" };
        static readonly string[] ToolWords = { "anydesk", "rustdesk", "teamviewer", "parsec", "nvidia", "geforce", "amd software", "radeon", "intel", "msi afterburner", "rivatuner", "cpu-z", "gpu-z", "hwmonitor", "hwinfo", "crystaldisk", "ccleaner", "7-zip", "winrar", "rufus", "guiformat", "format", "revo", "everything", "sharex", "obs", "logitech", "razer", "corsair", "steelseries", "ventoy", "malwarebytes", "speccy", "partition", "driver" };

        static bool Any(string s, string[] words) { foreach (var w in words) if (s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) return true; return false; }

        static string ShortcutKind(string path)
        {
            DateTime mt;
            try { mt = File.GetLastWriteTimeUtc(path); } catch { mt = DateTime.MinValue; }
            KeyValuePair<DateTime, string> c;
            if (linkCache.TryGetValue(path, out c) && c.Key == mt) return c.Value;
            string kind;
            try { kind = ClassifyLink(path); } catch { kind = "apps"; }
            linkCache[path] = new KeyValuePair<DateTime, string>(mt, kind);
            return kind;
        }

        static string ClassifyLink(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                string url = "";
                foreach (var line in File.ReadAllLines(path)) if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) { url = line.Substring(4); break; }
                if (Any(url, GameUrl)) return "games";
                if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return "web";
                return "apps";
            }
            if (wsh == null) wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic sh = wsh;
            dynamic lnk = sh.CreateShortcut(path);
            string target = (string)lnk.TargetPath ?? "", args = (string)lnk.Arguments ?? "";
            if (target.Length == 0) return Any(name, DevWords) ? "dev" : Any(name, ToolWords) ? "tools" : "apps";   // Store/MSI kısayolları: hedef görünmez
            if (Directory.Exists(target)) return "folders";
            string exe = Path.GetFileName(target), ext = Path.GetExtension(target).ToLowerInvariant();
            if (ext != ".exe" && ext != ".bat" && ext != ".cmd" && File.Exists(target)) return KindOf(target, false);   // belgeye, resme ... kısayol
            if (Any(args, GameUrl) || Any(exe, GameExe)) return "games";
            if (args.IndexOf("--app-id=", StringComparison.OrdinalIgnoreCase) >= 0 || args.IndexOf("--app=", StringComparison.OrdinalIgnoreCase) >= 0) return "web";   // Chrome/Edge web uygulamaları
            if (Any(target, DevWords) || Any(name, DevWords)) return "dev";
            if (Any(target, GamePath)) return "games";
            try
            {
                string dir = Path.GetDirectoryName(target);
                if (dir != null && Directory.Exists(dir) && (GameFiles.Any(f => File.Exists(Path.Combine(dir, f))) || Directory.Exists(Path.Combine(dir, @"Engine\Binaries"))))
                    return "games";   // oyun motoru dosyaları: Steam, Unity, Unreal, Epic ...
            }
            catch { }
            if (Any(target, ToolWords) || Any(name, ToolWords)) return "tools";
            if (target.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return "tools";
            return "apps";
        }

        static readonly string[][] DateGroups =
        {
            new[] { "today", L.T("Bugün") }, new[] { "yesterday", L.T("Dün") }, new[] { "week", L.T("Son 7 gün") },
            new[] { "month", L.T("Son 30 gün") }, new[] { "year", L.T("Bu yıl") }, new[] { "older", L.T("Daha eski") },
        };

        static string DateOf(DateTime t)
        {
            var today = DateTime.Today;
            if (t >= today) return "today";
            if (t >= today.AddDays(-1)) return "yesterday";
            if (t >= today.AddDays(-7)) return "week";
            if (t >= today.AddDays(-30)) return "month";
            if (t.Year == today.Year) return "year";
            return "older";
        }

        bool ByDate { get { return "date".Equals(dock.Config.stacksGroup); } }

        public void Regroup() { if (popup != null) popup.CloseSoft(); Rebuild(); }

        void Rebuild()
        {
            var groups = ByDate ? DateGroups : Kinds;
            var map = groups.ToDictionary(k => k[0], k => new StackCategory { key = k[0], title = k[1] });
            foreach (var dir in Folders())
            {
                IEnumerable<FileSystemInfo> entries;
                try { entries = new DirectoryInfo(dir).EnumerateFileSystemInfos(); } catch { continue; }
                foreach (var fi in entries)
                {
                    if (fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((fi.Attributes & FileAttributes.Hidden) != 0) continue;
                    var item = StackItem.From(fi);
                    map[ByDate ? DateOf(item.modified) : KindOf(fi.FullName, item.isDir)].items.Add(item);
                }
            }
            cats = groups.Select(k => map[k[0]]).Where(c => c.items.Count > 0).ToList();
            foreach (var c in cats) c.items = c.items.OrderByDescending(i => i.modified).ToList();
            if (Environment.GetEnvironmentVariable("FROST_STACKS_DEBUG") == "1")
                foreach (var c in cats) DockWindow.Log("Yığın " + c.title + ": " + string.Join(", ", c.items.Select(i => i.name)));

            column.Children.Clear();
            foreach (var c in cats) column.Children.Add(StackCell(c));
            if (popup != null && popup.IsVisible && popup.Category != null)
            {
                var same = cats.FirstOrDefault(c => c.key == popup.Category.key);
                if (same != null) popup.Refresh(same); else popup.CloseSoft();
            }
        }

        FrameworkElement StackCell(StackCategory c)
        {
            // en yeni 3 öğenin üst üste, hafif açılı duran görüntüsü
            var pile = new Grid { Width = 84, Height = 84, HorizontalAlignment = HorizontalAlignment.Center };
            var top3 = c.items.Take(3).ToList();
            double[] angles = { 0, -7, 6 };
            double[] dx = { 0, -5, 5 };
            for (int i = top3.Count - 1; i >= 0; i--)
            {
                var it = top3[i];
                bool photo = KindOf(it.path, it.isDir) == "images";   // tarihe göre gruplamada yığınlar karışık türde olabilir
                var img = new Image { Source = photo ? Shell.Thumb(it.path, true, 128) : Shell.Icon(it.path, true, 128), Stretch = photo ? Stretch.UniformToFill : Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                FrameworkElement el;
                if (photo)
                    el = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(2.5), BorderBrush = Brushes.White, ClipToBounds = true, Child = img, Background = Brushes.White };
                else
                { img.Width = 64; img.Height = 64; el = img; }
                el.HorizontalAlignment = HorizontalAlignment.Center; el.VerticalAlignment = VerticalAlignment.Center;
                el.RenderTransformOrigin = new Point(0.5, 0.5);
                el.RenderTransform = new TransformGroup { Children = { new RotateTransform(angles[i]), new TranslateTransform(dx[i], -i * 2) } };
                el.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Direction = 270, Opacity = 0.35 };
                pile.Children.Add(el);
            }
            var title = new TextBlock
            {
                Text = c.title, Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Direction = 270, Opacity = 0.9 }
            };
            var count = new TextBlock
            {
                Text = c.items.Count + L.T(" öğe"), Foreground = new SolidColorBrush(Color.FromArgb(225, 255, 255, 255)), FontSize = 11.5, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Direction = 270, Opacity = 0.9 }
            };
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 6) };
            sp.Children.Add(pile);
            sp.Children.Add(title);
            sp.Children.Add(count);
            var cell = new Border { Child = sp, Width = ColW - 10, Height = CellH, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand };
            var hover = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
            cell.MouseEnter += (s, e) => cell.Background = hover;
            cell.MouseLeave += (s, e) => cell.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            cell.MouseLeftButtonUp += (s, e) => { e.Handled = true; TogglePopup(c, cell); };

            // ---- dosya bırakma: yığının üstüne bırakılan öğe masaüstüne taşınır/kopyalanır
            string countText = count.Text;
            var dropBrush = new SolidColorBrush(Color.FromArgb(150, 10, 132, 255));
            cell.AllowDrop = true;
            DragEventHandler over = (s, e) =>
            {
                e.Effects = FileDrops.EffectFor(e, FileDrops.Desktop);
                e.Handled = true;
                if (e.Effects == DragDropEffects.None) { cell.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); count.Text = countText; return; }
                cell.Background = dropBrush;
                count.Text = e.Effects == DragDropEffects.Move ? L.T("Masaüstüne taşı") : L.T("Masaüstüne kopyala");
                dragOverStacks = DateTime.Now;
            };
            cell.DragEnter += over;
            cell.DragOver += over;
            cell.DragLeave += (s, e) => { cell.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); count.Text = countText; };
            cell.Drop += (s, e) =>
            {
                e.Handled = true;
                cell.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); count.Text = countText;
                var files = FileDrops.Files(e.Data);
                var eff = FileDrops.EffectFor(e, FileDrops.Desktop);
                if (files == null || eff == DragDropEffects.None) return;
                e.Effects = eff;
                FileDrops.Transfer(files, FileDrops.Desktop, eff == DragDropEffects.Move, null);   // masaüstü izleyicisi yığınları kendisi yeniler
            };
            return cell;
        }

        // ---------------------------------------------------------- öne getirme (Ctrl+Alt+Y)
        bool front;
        IntPtr fgAtFront;
        Border backdrop;
        DateTime dragOverStacks = DateTime.MinValue;   // son sürükle-bırak hareketi (sürüklerken geri çekilmesin)
        public bool InFront { get { return front; } }

        public void ToggleFront() { if (front) ExitFront(); else EnterFront(false); }

        // ---- ekran kenarına gelince açılma (Dock'un alt kenarda açılması gibi)
        DispatcherTimer edgeTimer;
        DateTime edgeSince = DateTime.MinValue, awaySince = DateTime.MinValue;
        int edgeY;
        bool edgeMode;   // kenardan açıldıysa fare uzaklaşınca kendiliğinden geri çekilir

        void EdgeTick()
        {
            if (hwnd == IntPtr.Zero || !dock.Config.stacksEdgeReveal) return;
            double dpi = 1;
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            POINT p; N.GetCursorPos(out p);
            int sw = (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpi), sh = (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpi);
            bool button = (N.GetAsyncKeyState(0x01) & 0x8000) != 0;
            if (!front)
            {
                bool atEdge = N.OnPrimary(p) && (OnLeft ? p.X <= 1 && N.Free(-1, p.Y) : p.X >= sw - 2 && N.Free(sw, p.Y));   // ötesinde ekran varsa kenar değil
                bool midBand = p.Y > 90 * dpi && p.Y < sh - 140 * dpi;   // köşelerden uzak dur (sol alt: ekran kilidi)
                if (atEdge && midBand && !dock.FullscreenActive)
                {
                    // ~0,6 sn kenarda durmalı (dosya sürüklerken 0,9 sn); kenar boyunca dikey gezinmek sayacı sıfırlar
                    int need = button ? 900 : 600;
                    if (edgeSince == DateTime.MinValue || Math.Abs(p.Y - edgeY) > 40 * dpi) { edgeSince = DateTime.Now; edgeY = p.Y; }
                    else if ((DateTime.Now - edgeSince).TotalMilliseconds >= need) { edgeSince = DateTime.MinValue; EnterFront(true); }
                }
                else edgeSince = DateTime.MinValue;
            }
            else if (edgeMode)
            {
                RECT r; N.GetWindowRect(hwnd, out r);
                bool inside = p.X >= r.Left - 30 * dpi && p.X <= r.Right + 30 * dpi && p.Y >= r.Top && p.Y <= r.Bottom;
                bool popupOpen = popup != null && popup.IsVisible;
                bool dragging = (DateTime.Now - dragOverStacks).TotalMilliseconds < 700;
                if (inside || popupOpen || dragging) awaySince = DateTime.MinValue;
                else if (awaySince == DateTime.MinValue) awaySince = DateTime.Now;
                else if ((DateTime.Now - awaySince).TotalMilliseconds > 500) ExitFront();
            }
        }

        void EnterFront(bool viaEdge)
        {
            if (hwnd == IntPtr.Zero) return;
            edgeMode = viaEdge;
            awaySince = DateTime.MinValue;
            front = true;
            fgAtFront = N.GetForegroundWindow();
            Topmost = true;
            N.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // HWND_TOPMOST
            // koyu/açık temaya uygun yarı saydam zemin + gölge
            backdrop.Background = new SolidColorBrush(dock.IsDark ? Color.FromArgb(225, 30, 30, 32) : Color.FromArgb(200, 40, 40, 44));
            backdrop.BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
            backdrop.BorderThickness = new Thickness(1);
            backdrop.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = 0.4 };
            // ekranın kenarından kayarak gelsin
            var tt = new TranslateTransform(OnLeft ? -ColW : ColW, 0);
            backdrop.RenderTransform = tt;
            var dur = TimeSpan.FromMilliseconds(220);
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            backdrop.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur));
        }

        public void ExitFront()
        {
            if (!front) return;
            front = false;
            edgeMode = false;
            if (popup != null) popup.CloseSoft();
            Topmost = false;
            N.SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // HWND_NOTOPMOST
            SendToBottom();
            backdrop.RenderTransform = null;
            backdrop.BeginAnimation(OpacityProperty, null);
            backdrop.Opacity = 1;
            backdrop.Background = null; backdrop.BorderBrush = null; backdrop.BorderThickness = new Thickness(0); backdrop.Effect = null;
        }

        // Dock her 400 ms'de bir çağırır: kullanıcı başka bir pencereye/masaüstüne geçtiyse yığınlar geri çekilsin
        public void Watch(IntPtr fg)
        {
            if (!front || fg == IntPtr.Zero || fg == fgAtFront) return;
            uint pid; N.GetWindowThreadProcessId(fg, out pid);
            if (pid == dock.SelfPid) return;   // yığın paneli ya da kendi pencerelerimiz
            ExitFront();
        }

        // Test ve kısayol için: verilen sıradaki yığının panelini aç
        public void OpenStack(int index)
        {
            if (index < 0 || index >= cats.Count || index >= column.Children.Count) return;
            TogglePopup(cats[index], (FrameworkElement)column.Children[index]);
        }

        void TogglePopup(StackCategory c, FrameworkElement anchor)
        {
            try { if (popup == null) popup = new StackPopup(dock); }
            catch (Exception ex) { DockWindow.Log("Yığın paneli oluşturulamadı: " + ex); return; }
            if (popup.IsVisible && popup.Category != null && popup.Category.key == c.key) { popup.CloseSoft(); return; }
            Point p = anchor.PointToScreen(new Point(0, 0));
            double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            // sol taraftaysa panel yığının sağında, sağ taraftaysa solunda açılır
            popup.Open(c, p.X / dpi, p.Y / dpi, anchor.ActualWidth, OnLeft);
        }
    }

}

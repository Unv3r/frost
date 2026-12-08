// Dock'ta canlı simgeler: Windows bildirim rozetleri (okunmamış sayısı), tarayıcıda süren indirmeler ve takvim simgesinde bugünün tarihi.
// Rozetler Windows'un kendi bildirim veritabanından, Windows'la gelen winsqlite3.dll ile salt okunur açılarak okunur.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    public static class NotificationBadges
    {
        [DllImport("winsqlite3.dll")] static extern int sqlite3_open_v2(byte[] f, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_step(IntPtr st);
        [DllImport("winsqlite3.dll")] static extern IntPtr sqlite3_column_text16(IntPtr st, int i);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_finalize(IntPtr st);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_close(IntPtr db);

        static byte[] U(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
        static bool failedOnce;

        // AUMID (küçük harf) → rozet değeri ("3", "99+" ya da "•")
        static Dictionary<string, string> last;
        static DateTime lastStamp;

        // Veritabanı (ve günlük dosyası) değişmediyse önceki sonuç döner: her birkaç saniyede sorgu çalıştırmaz
        public static Dictionary<string, string> Read()
        {
            string f = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");
            DateTime stamp = DateTime.MinValue;
            try
            {
                stamp = File.GetLastWriteTimeUtc(f);
                if (File.Exists(f + "-wal")) { var w = File.GetLastWriteTimeUtc(f + "-wal"); if (w > stamp) stamp = w; }
            }
            catch { }
            if (last != null && stamp == lastStamp && stamp != DateTime.MinValue) return new Dictionary<string, string>(last);
            var r = ReadDb(f);
            last = r; lastStamp = stamp;
            return new Dictionary<string, string>(r);
        }

        static Dictionary<string, string> ReadDb(string f)
        {
            var r = new Dictionary<string, string>();
            if (!File.Exists(f)) return r;
            IntPtr db = IntPtr.Zero, st = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(U("file:" + f.Replace('\\', '/') + "?mode=ro"), out db, 0x01 | 0x40, IntPtr.Zero) != 0) return r;   // READONLY | URI
                if (sqlite3_prepare_v2(db, U("select h.PrimaryId, cast(n.Payload as text) from Notification n join NotificationHandler h on h.RecordId = n.HandlerId where n.Type = 'badge'"), -1, out st, IntPtr.Zero) != 0) return r;
                while (sqlite3_step(st) == 100)
                {
                    string id = Marshal.PtrToStringUni(sqlite3_column_text16(st, 0));
                    string payload = Marshal.PtrToStringUni(sqlite3_column_text16(st, 1));
                    if (id == null || payload == null) continue;
                    var m = Regex.Match(payload, "value\\s*=\\s*\"([^\"]*)\"");
                    if (!m.Success) continue;
                    string v = m.Groups[1].Value;
                    int n;
                    if (int.TryParse(v, out n)) { if (n <= 0) continue; v = n > 99 ? "99+" : n.ToString(); }
                    else if (v == "none" || v.Length == 0) continue;
                    else v = "•";   // simge rozetleri (yeni mesaj, dikkat…) nokta olarak gösterilir
                    r[id.ToLowerInvariant()] = v;
                }
            }
            catch (Exception ex) { if (!failedOnce) { failedOnce = true; DockWindow.Log("Bildirim rozetleri okunamadı: " + ex.Message); } }
            finally { if (st != IntPtr.Zero) sqlite3_finalize(st); if (db != IntPtr.Zero) sqlite3_close(db); }
            return r;
        }
    }

    public static class ActiveDownloads
    {
        public static string Folder
        {
            get
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                    {
                        var v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                        if (!string.IsNullOrEmpty(v)) return Environment.ExpandEnvironmentVariables(v);
                    }
                }
                catch { }
                return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
        }

        // İndirilenler klasörü bir izleyiciyle takip edilir: süren indirme yokken ve klasörde yeni bir
        // .crdownload / .part belirmediyse klasör hiç taranmaz (binlerce dosyalı klasörde her birkaç saniyede tarama pahalı)
        static FileSystemWatcher watcher;
        static string watched;
        static volatile bool dirty = true;
        static List<FileInfo> parts = new List<FileInfo>();
        static DateTime scannedAt;
        static readonly object gate = new object();

        public static List<FileInfo> Parts()
        {
            lock (gate)
            {
                var now = DateTime.Now;
                string folder = Folder;
                if (watched != folder)
                {
                    if (watcher != null) { try { watcher.Dispose(); } catch { } watcher = null; }
                    watched = folder; dirty = true;
                    try
                    {
                        watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName };
                        watcher.Created += (s, e) => { if (Partial(e.Name)) dirty = true; };
                        watcher.Renamed += (s, e) => { if (Partial(e.Name) || Partial(e.OldName)) dirty = true; };
                        watcher.Error += (s, e) => dirty = true;
                        watcher.EnableRaisingEvents = true;
                    }
                    catch { watcher = null; }
                }
                if ((now - scannedAt).TotalMilliseconds < 800) return parts;   // aynı turda ikinci istek
                if (watcher != null && !dirty && parts.Count == 0 && (now - scannedAt).TotalMinutes < 10) return parts;
                dirty = false; scannedAt = now;
                var list = new List<FileInfo>();
                var cut = now.AddMinutes(-3);
                try
                {
                    var di = new DirectoryInfo(folder);
                    foreach (var pat in new[] { "*.crdownload", "*.part" })
                        foreach (var f in di.EnumerateFiles(pat))
                            if (f.LastWriteTime >= cut) list.Add(f);   // eskileri duraklatılmış ya da yarım kalmış
                }
                catch { }
                parts = list;
                return parts;
            }
        }

        static bool Partial(string name)
        {
            if (name == null) return false;
            return name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase);
        }

        // Chromium tabanlı tarayıcılar (.crdownload) ve Firefox (.part) için süren indirme sayısı
        public static void Count(out int chromium, out int firefox)
        {
            chromium = firefox = 0;
            foreach (var f in Parts())
                if (f.Extension.Equals(".crdownload", StringComparison.OrdinalIgnoreCase)) chromium++; else firefox++;
        }
    }

    // İndirilenler yığınındaki ilerleme çubuğu için: süren indirmelerin toplam ilerlemesi.
    // Alınan bayt .crdownload dosyasının o anki boyutundan; toplam boyut Chromium tarayıcılarının (Chrome, Edge,
    // Brave, Vivaldi, Opera) History veritabanından, salt okunur ve kilitlemeden okunur. Firefox (.part) toplam
    // boyutu bildirmez: o zaman çubuk belirsiz (kayan) olur.
    public static class DownloadProgress
    {
        [DllImport("winsqlite3.dll")] static extern int sqlite3_open_v2(byte[] f, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_step(IntPtr st);
        [DllImport("winsqlite3.dll")] static extern IntPtr sqlite3_column_text16(IntPtr st, int i);
        [DllImport("winsqlite3.dll")] static extern long sqlite3_column_int64(IntPtr st, int i);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_finalize(IntPtr st);
        [DllImport("winsqlite3.dll")] static extern int sqlite3_close(IntPtr db);
        static byte[] U(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }

        static readonly Dictionary<string, long> totals = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        static DateTime lastQuery = DateTime.MinValue;
        public static double TestFraction = -2;   // test: -2 kapalı, -1 belirsiz, 0..1 sabit ilerleme

        // count: süren indirme sayısı; dönen değer 0..1 ya da -1 (toplam boyut bilinmiyor)
        public static double Read(out int count)
        {
            count = 0;
            if (TestFraction > -2) { count = 1; return TestFraction; }
            var parts = ActiveDownloads.Parts();
            count = parts.Count;
            if (count == 0) { totals.Clear(); return -1; }
            if (parts.Any(f => f.Extension.Equals(".crdownload", StringComparison.OrdinalIgnoreCase) && !totals.ContainsKey(f.FullName)) && (DateTime.Now - lastQuery).TotalSeconds >= 2)
            {
                lastQuery = DateTime.Now;
                QueryTotals();
            }
            long got = 0, all = 0;
            foreach (var f in parts)
            {
                long t;
                if (!totals.TryGetValue(f.FullName, out t) || t <= 0) continue;
                got += Math.Min(f.Length, t); all += t;
            }
            return all > 0 ? (double)got / all : -1;
        }

        static IEnumerable<string> HistoryFiles()
        {
            string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ra = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var roots = new[] { System.IO.Path.Combine(la, @"Google\Chrome\User Data"), System.IO.Path.Combine(la, @"Microsoft\Edge\User Data"), System.IO.Path.Combine(la, @"BraveSoftware\Brave-Browser\User Data"), System.IO.Path.Combine(la, @"Vivaldi\User Data") };
            foreach (var r in roots)
            {
                string[] dirs;
                try { if (!Directory.Exists(r)) continue; dirs = Directory.GetDirectories(r); } catch { continue; }
                foreach (var d in dirs)
                {
                    string n = System.IO.Path.GetFileName(d);
                    if (n != "Default" && !n.StartsWith("Profile ")) continue;
                    string h = System.IO.Path.Combine(d, "History");
                    if (File.Exists(h)) yield return h;
                }
            }
            string opera = System.IO.Path.Combine(ra, @"Opera Software\Opera Stable\History");
            if (File.Exists(opera)) yield return opera;
        }

        static void QueryTotals()
        {
            foreach (var h in HistoryFiles())
            {
                IntPtr db = IntPtr.Zero, st = IntPtr.Zero;
                try
                {
                    // immutable=1: tarayıcının kilidine dokunmadan, salt okunur
                    if (sqlite3_open_v2(U("file:" + h.Replace('\\', '/') + "?mode=ro&immutable=1"), out db, 0x01 | 0x40, IntPtr.Zero) != 0) continue;
                    if (sqlite3_prepare_v2(db, U("select current_path, total_bytes from downloads where state = 0 and total_bytes > 0"), -1, out st, IntPtr.Zero) != 0) continue;
                    while (sqlite3_step(st) == 100)
                    {
                        string p = Marshal.PtrToStringUni(sqlite3_column_text16(st, 0));
                        if (!string.IsNullOrEmpty(p)) totals[p] = sqlite3_column_int64(st, 1);
                    }
                }
                catch { }
                finally { if (st != IntPtr.Zero) sqlite3_finalize(st); if (db != IntPtr.Zero) sqlite3_close(db); }
            }
        }
    }

    public static class CalendarIcon
    {
        static ImageSource cache; static DateTime cacheDay;

        public static ImageSource Today()
        {
            if (cache != null && cacheDay == DateTime.Today) return cache;
            var ci = L.En ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("tr-TR");
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            g.Children.Add(new GeometryDrawing(Brushes.White, new Pen(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), 1), new RectangleGeometry(new Rect(8, 8, 84, 84), 20, 20)));
            var tf = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var tl = new Typeface(new FontFamily("Segoe UI Variable Display Light, Segoe UI Light, Segoe UI"), FontStyles.Normal, FontWeights.Light, FontStretches.Normal);
            var red = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30));
            var day = new FormattedText(DateTime.Now.ToString("ddd", ci).ToUpper(ci), ci, FlowDirection.LeftToRight, tf, 15, red);
            g.Children.Add(new GeometryDrawing(red, null, day.BuildGeometry(new Point(50 - day.Width / 2, 15))));
            var num = new FormattedText(DateTime.Now.Day.ToString(), ci, FlowDirection.LeftToRight, tl, 50, Brushes.Black);
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F)), null, num.BuildGeometry(new Point(50 - num.Width / 2, 30))));
            var di = new DrawingImage(g); di.Freeze();
            cacheDay = DateTime.Today;
            return cache = di;
        }

        static readonly string[] Names = { "takvim", "calendar", "outlook (new)", "yeni outlook" };

        public static bool IsCalendar(DockItemConfig c)
        {
            if (c == null) return false;
            string a = (c.aumid ?? "").ToLowerInvariant(), n = (c.name ?? "").ToLowerInvariant(), l = (c.launch ?? "").ToLowerInvariant();
            return a.Contains("windowslive.calendar") || a.Contains("outlookcal") || l.StartsWith("outlookcal:") || n == "takvim" || n == "calendar";
        }
    }

    // Dock simgelerinin üstündeki rozet ve indirme çubuğu
    public class DockBadges
    {
        readonly DockWindow dock;
        readonly DispatcherTimer timer;
        volatile bool busy;

        public DockBadges(DockWindow d)
        {
            dock = d;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (s, e) => Refresh();
            timer.Start();
            Refresh();
        }

        public void Stop() { timer.Stop(); foreach (var e in dock.AllEntries) Apply(e, null, false); }

        void Refresh()
        {
            if (busy) return;
            busy = true;
            bool badges = dock.Config.dockBadges;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Dictionary<string, string> map = null; int cr = 0, ff = 0, dlCount = 0; double frac = -1;
                try { if (badges) { map = NotificationBadges.Read(); ActiveDownloads.Count(out cr, out ff); } }
                catch { }
                try { frac = DownloadProgress.Read(out dlCount); } catch { }
                dock.Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    try { Show(map, cr, ff); } catch (Exception ex) { DockWindow.Log("Dock rozetleri: " + ex.Message); }
                    try { ShowProgress(dlCount, frac); } catch (Exception ex) { DockWindow.Log("İndirme ilerlemesi: " + ex.Message); }
                }));
            });
        }

        int lastDlCount;
        public void Poke() { Refresh(); }

        // İndirilenler yığınının altında ilerleme çubuğu; indirmeler bitince yığın bir kez zıplar
        void ShowProgress(int count, double frac)
        {
            timer.Interval = TimeSpan.FromSeconds(count > 0 ? 1 : 4);
            var e = dock.DownloadsEntry;
            if (e == null) { lastDlCount = count; return; }
            Border bar = null;
            foreach (var c in e.root.Children) { var x = c as Border; if (x != null && (x.Tag as string) == "dlp") bar = x; }
            if (count == 0)
            {
                if (bar != null)
                {
                    var b2 = bar;
                    var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
                    fade.Completed += (s, a) => e.root.Children.Remove(b2);
                    b2.BeginAnimation(UIElement.OpacityProperty, fade);
                    b2.Tag = "dlp-gone";
                }
                if (lastDlCount > 0) dock.BounceOnce(e);
                lastDlCount = 0;
                return;
            }
            lastDlCount = count;
            double trackW = Math.Max(16, e.size * 0.68);
            Rectangle fill;
            if (bar == null)
            {
                fill = new Rectangle { RadiusX = 2.5, RadiusY = 2.5, Fill = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                bar = new Border
                {
                    Tag = "dlp", Height = 6, Width = trackW, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x2A, 0x2A, 0x2E)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(0.5),
                    ClipToBounds = true, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 3), IsHitTestVisible = false, Child = fill, Opacity = 0
                };
                Grid.SetRow(bar, 0);
                e.root.Children.Add(bar);
                bar.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
            }
            else fill = (Rectangle)bar.Child;
            bar.Width = trackW;
            double inner = trackW - 1;
            if (frac < 0)
            {
                // toplam boyut bilinmiyor: kısa bir parça ileri geri kayar
                if (!(fill.RenderTransform is TranslateTransform))
                {
                    fill.BeginAnimation(FrameworkElement.WidthProperty, null);
                    fill.Width = Math.Max(8, inner * 0.3);
                    var tt = new TranslateTransform(); fill.RenderTransform = tt;
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, inner - fill.Width, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
                }
            }
            else
            {
                if (fill.RenderTransform is TranslateTransform) { fill.RenderTransform = null; fill.Width = 0; }
                double w = Math.Max(3, inner * Math.Min(1, frac));
                fill.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(w, TimeSpan.FromMilliseconds(600)));
            }
        }

        static readonly string[] Chromium = { "chrome.exe", "msedge.exe", "brave.exe", "opera.exe", "vivaldi.exe", "launcher.exe" };

        void Show(Dictionary<string, string> map, int chromium, int firefox)
        {
            bool chromiumShown = false;
            foreach (var e in dock.AllEntries)
            {
                string badge = null; bool dl = false;
                if (map != null)
                {
                    string aumid = e.cfg.aumid;
                    if (aumid == null && e.runKey != null && e.runKey.StartsWith("aumid:")) aumid = e.runKey.Substring(6);
                    if (aumid != null) map.TryGetValue(aumid.ToLowerInvariant(), out badge);
                    string exe = System.IO.Path.GetFileName(e.cfg.exe ?? (e.runKey != null && e.runKey.StartsWith("exe:") ? e.runKey.Substring(4) : "") ?? "").ToLowerInvariant();
                    if (firefox > 0 && exe == "firefox.exe") { dl = true; if (badge == null && firefox > 1) badge = firefox.ToString(); }
                    // .crdownload hangi Chromium tarayıcısına ait bilinmez: çalışan ilk Chromium tarayıcısında gösterilir
                    if (chromium > 0 && !chromiumShown && Chromium.Contains(exe) && e.wins.Count > 0) { dl = true; chromiumShown = true; if (badge == null && chromium > 1) badge = chromium.ToString(); }
                }
                Apply(e, badge, dl);
                if (CalendarIcon.IsCalendar(e.cfg) && dock.Config.dockBadges) e.img.Source = CalendarIcon.Today();
            }
        }

        static void Apply(DockEntry e, string badge, bool downloading)
        {
            Border b = null; Border bar = null;
            foreach (var c in e.root.Children) { var x = c as Border; if (x != null && (x.Tag as string) == "badge") b = x; if (x != null && (x.Tag as string) == "dl") bar = x; }
            if (badge != null)
            {
                if (b == null)
                {
                    b = new Border
                    {
                        Tag = "badge", Background = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)), CornerRadius = new CornerRadius(10), MinWidth = 20, Height = 20,
                        Padding = new Thickness(5, 0, 5, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -3, -5, 0),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), BorderThickness = new Thickness(0.5), IsHitTestVisible = false,
                        Child = new TextBlock { Foreground = Brushes.White, FontSize = 11.5, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    };
                    Grid.SetRow(b, 0);
                    e.root.Children.Add(b);
                    b.RenderTransformOrigin = new Point(0.5, 0.5);
                    var st = new ScaleTransform(0.3, 0.3); b.RenderTransform = st;
                    var a = new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, a); st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                }
                ((TextBlock)b.Child).Text = badge;
                b.RenderTransform = b.RenderTransform ?? new ScaleTransform();
            }
            else if (b != null) e.root.Children.Remove(b);

            if (downloading)
            {
                if (bar == null)
                {
                    var fill = new Rectangle { Width = 14, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)), HorizontalAlignment = HorizontalAlignment.Left };
                    var tt = new TranslateTransform(); fill.RenderTransform = tt;
                    bar = new Border
                    {
                        Tag = "dl", Height = 5, CornerRadius = new CornerRadius(2.5), Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x30, 0x30, 0x34)), ClipToBounds = true,
                        VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(e.size * 0.16, 0, e.size * 0.16, 3), IsHitTestVisible = false, Child = fill
                    };
                    Grid.SetRow(bar, 0);
                    e.root.Children.Add(bar);
                    double span = Math.Max(10, e.size * 0.68 - 14);
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, span, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
                }
            }
            else if (bar != null) e.root.Children.Remove(bar);
        }
    }
}

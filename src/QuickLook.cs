// Frost Hızlı Bakış: Dosya Gezgini'nde bir dosya seçiliyken Boşluk'a basınca önizleme açılır.
// Gezgin odakta kalır: ok tuşlarıyla seçim değişince önizleme de değişir; Boşluk ya da Esc kapatır.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Frost
{
    public class QuickLookWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREADINFO { public int cbSize, flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);

        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly HashSet<string> ImageExt = new HashSet<string> { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".webp", ".heic", ".jfif" };
        static readonly HashSet<string> MediaExt = new HashSet<string> { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mp3", ".wav", ".m4a", ".wma", ".aac", ".flac", ".ogg" };
        static readonly HashSet<string> AudioExt = new HashSet<string> { ".mp3", ".wav", ".m4a", ".wma", ".aac", ".flac", ".ogg" };
        static readonly HashSet<string> TextExt = new HashSet<string> { ".txt", ".md", ".json", ".xml", ".csv", ".log", ".ini", ".cfg", ".conf", ".yml", ".yaml", ".toml", ".cs", ".js", ".ts", ".tsx", ".jsx", ".py", ".java", ".c", ".cpp", ".h", ".hpp", ".go", ".rs", ".php", ".rb", ".lua", ".sql", ".sh", ".html", ".htm", ".css", ".scss", ".ps1", ".psm1", ".bat", ".cmd", ".reg", ".gitignore", ".srt", ".vtt" };

        readonly DockWindow dock;
        IntPtr hwnd, explorer;
        readonly Border frame;
        readonly TextBlock title, info;
        readonly Border content;
        string path;
        MediaElement media;
        DispatcherTimer mediaTimer;
        bool dark;
        DispatcherTimer watch;

        public QuickLookWindow(DockWindow d)
        {
            dock = d;
            Title = "Frost Hızlı Bakış";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            var root = new DockPanel();
            var head = new Grid { Margin = new Thickness(16, 10, 10, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            title = new TextBlock { FontFamily = UiFont, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            info = new TextBlock { FontFamily = UiFont, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            tp.Children.Add(title); tp.Children.Add(info);
            head.Children.Add(tp);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            btns.Children.Add(HeadButton(L.T("Aç"), null, OpenFile));
            btns.Children.Add(HeadButton(null, "", HideLook));
            Grid.SetColumn(btns, 1); head.Children.Add(btns);
            DockPanel.SetDock(head, System.Windows.Controls.Dock.Top);
            root.Children.Add(head);
            content = new Border { Margin = new Thickness(14, 0, 14, 14), CornerRadius = new CornerRadius(8), ClipToBounds = true };
            root.Children.Add(content);
            frame = new Border { Child = root, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12) };
            Content = frame;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000);   // araç penceresi, odak almaz
                var src = HwndSource.FromHwnd(hwnd);
                src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) => { if (msg == 0x21) { handled = true; return (IntPtr)3; } return IntPtr.Zero; });
                MB.PrepareGlass(src, false);
                int round = 2; MB.DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            };
            new WindowInteropHelper(this).EnsureHandle();
        }

        Border HeadButton(string text, string glyph, Action a)
        {
            var t = new TextBlock { Text = text ?? glyph, FontFamily = text != null ? UiFont : IconFont, FontSize = text != null ? 12.5 : 11, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Child = t, Padding = new Thickness(text != null ? 12 : 9, 5, text != null ? 12 : 9, 6), CornerRadius = new CornerRadius(6), Margin = new Thickness(4, 0, 0, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(25, 0, 0, 0));
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; a(); };
            b.Tag = t;
            return b;
        }

        // ---------------------------------------------------------- klavye kancasından çağrılır
        // Boşluk Gezgin'in dosya listesinde mi basıldı? (yeniden adlandırma, adres ve arama kutularında değil)
        public static bool ExplorerListFocused(out IntPtr fg)
        {
            fg = N.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var sb = new StringBuilder(64); GetClassName(fg, sb, 64);
            if (sb.ToString() != "CabinetWClass") return false;
            uint pid; uint tid = GetWindowThreadProcessId(fg, out pid);
            var gi = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
            if (!GetGUIThreadInfo(tid, ref gi) || gi.hwndFocus == IntPtr.Zero) return false;
            sb.Clear(); GetClassName(gi.hwndFocus, sb, 64);
            return sb.ToString() == "DirectUIHWND";
        }

        // Gezgin penceresinde seçili öğeler (Windows 11 sekmelerinde etkin sekme)
        public static List<string> Selection(IntPtr explorerHwnd)
        {
            var result = new List<string>();
            try
            {
                var tb = new StringBuilder(260); GetWindowText(explorerHwnd, tb, 260);
                string wt = tb.ToString();
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic wins = shell.Windows();
                List<string> fallback = null;
                int n = wins.Count;
                for (int i = 0; i < n; i++)
                {
                    dynamic w = wins.Item(i);
                    if (w == null) continue;
                    long h; try { h = (long)w.HWND; } catch { continue; }
                    if (h != explorerHwnd.ToInt64()) continue;
                    var sel = new List<string>();
                    try { foreach (dynamic it in w.Document.SelectedItems()) sel.Add((string)it.Path); } catch { continue; }
                    string name = ""; try { name = (string)w.LocationName; } catch { }
                    if (name.Length > 0 && wt.StartsWith(name, StringComparison.CurrentCultureIgnoreCase)) return sel;
                    if (fallback == null && sel.Count > 0) fallback = sel;
                }
                if (fallback != null) return fallback;
            }
            catch (Exception ex) { DockWindow.Log("Hızlı Bakış seçimi okunamadı: " + ex.Message); }
            return result;
        }

        public bool Open(IntPtr explorerHwnd)
        {
            explorer = explorerHwnd;
            var sel = Selection(explorerHwnd);
            if (sel.Count == 0) return false;
            ShowPath(sel[0]);
            return true;
        }

        public void Refresh()
        {
            if (!IsVisible || explorer == IntPtr.Zero) return;
            var sel = Selection(explorer);
            if (sel.Count > 0 && sel[0] != path) ShowPath(sel[0]);
        }

        // ---------------------------------------------------------- içerik
        public void ShowPath(string p)
        {
            StopMedia();
            path = p;
            dark = dock.IsDark;
            Brush fg = new SolidColorBrush(dark ? Color.FromRgb(245, 245, 247) : Color.FromRgb(29, 29, 31));
            Brush fg2 = new SolidColorBrush(dark ? Color.FromArgb(166, 245, 245, 247) : Color.FromArgb(140, 29, 29, 31));
            frame.BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(51, 255, 255, 255) : Color.FromArgb(128, 255, 255, 255));
            title.Foreground = fg; info.Foreground = fg2;
            foreach (var b in ((StackPanel)((Grid)((DockPanel)frame.Child).Children[0]).Children[1]).Children.OfType<Border>()) ((TextBlock)b.Tag).Foreground = fg;
            bool isDir = Directory.Exists(p);
            string nm = Path.GetFileName(p.TrimEnd('\\'));
            title.Text = nm.Length > 0 ? nm : p;
            info.Text = Describe(p, isDir);
            string ext = Path.GetExtension(p).ToLowerInvariant();
            var qs = dock.PointerScreen;
            double sw = qs.Width, sh = qs.Height;
            double maxW = Math.Min(1400, sw * 0.62), maxH = sh * 0.72;
            double w = 520, h = 420;
            UIElement view;
            try
            {
                if (isDir) { view = BigIcon(p, fg2, CountItems(p)); }
                else if (ImageExt.Contains(ext))
                {
                    var bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(p); bi.EndInit(); bi.Freeze();
                    double iw = bi.PixelWidth, ih = bi.PixelHeight;
                    double sc = Math.Min(1, Math.Min((maxW - 28) / iw, (maxH - 80) / ih));
                    w = Math.Max(360, iw * sc + 28); h = Math.Max(240, ih * sc + 80);
                    var img = new Image { Source = bi, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    view = img;
                }
                else if (MediaExt.Contains(ext)) { view = MediaView(p, AudioExt.Contains(ext), fg, fg2); if (!AudioExt.Contains(ext)) { w = maxW; h = maxH; } else { w = 520; h = 380; } }
                else if (ext == ".pdf") { view = PdfView(p, fg2); w = Math.Min(maxW, 900); h = maxH; }
                else if (TextExt.Contains(ext) || LooksText(p))
                {
                    string text = ReadText(p);
                    view = new ScrollViewer
                    {
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Content = new TextBlock { Text = text, Foreground = fg, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5, Margin = new Thickness(10) },
                        Background = new SolidColorBrush(dark ? Color.FromArgb(60, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255))
                    };
                    w = Math.Min(maxW, 900); h = maxH;
                }
                else view = BigIcon(p, fg2, null);
            }
            catch (Exception ex) { DockWindow.Log("Hızlı Bakış: " + ex.Message); view = BigIcon(p, fg2, null); }
            content.Child = view;
            Width = w; Height = h;
            Left = qs.Left + (sw - w) / 2; Top = qs.Top + (sh - h) / 2;
            if (hwnd != IntPtr.Zero) MB.ApplyAcrylic(hwnd, dark, dark ? unchecked((int)0xD0202022) : unchecked((int)0xC0F4F4F6));
            if (watch == null)
            {
                watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                watch.Tick += (s, e) => { var f = N.GetForegroundWindow(); if (f != explorer && f != hwnd) HideLook(); };
            }
            if (explorer != IntPtr.Zero) watch.Start(); else watch.Stop();   // test: gezgin yoksa izleme
            if (!IsVisible)
            {
                Show();
                MB.ApplyAcrylic(hwnd, dark, dark ? unchecked((int)0xD0202022) : unchecked((int)0xC0F4F4F6));
                var st = new ScaleTransform(0.94, 0.94, w / 2, h / 2);
                frame.RenderTransform = st;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                frame.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
            }
        }

        UIElement BigIcon(string p, Brush fg2, string extra)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            ImageSource img = null; try { img = Shell.Thumb(p, true, 256); } catch { }
            sp.Children.Add(new Image { Source = img, Width = 200, Height = 200 });
            if (extra != null) sp.Children.Add(new TextBlock { Text = extra, Foreground = fg2, FontFamily = UiFont, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) });
            return sp;
        }

        static string CountItems(string dir)
        {
            try { int n = Directory.EnumerateFileSystemEntries(dir).Take(10000).Count(); return string.Format(L.T("{0} öğe", "{0} items"), n); } catch { return null; }
        }

        static string Size(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double v = b; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return (i == 0 ? v.ToString("0") : v.ToString("0.#", L.Culture)) + " " + u[i];
        }

        static string Describe(string p, bool isDir)
        {
            try
            {
                if (isDir) return L.T("Klasör", "Folder") + "  ·  " + Directory.GetLastWriteTime(p).ToString("d MMM yyyy HH:mm", L.Culture);
                var fi = new FileInfo(p);
                string ext = fi.Extension.TrimStart('.').ToUpperInvariant();
                return (ext.Length > 0 ? ext + "  ·  " : "") + Size(fi.Length) + "  ·  " + fi.LastWriteTime.ToString("d MMM yyyy HH:mm", L.Culture);
            }
            catch { return ""; }
        }

        static bool LooksText(string p)
        {
            try
            {
                var fi = new FileInfo(p);
                if (fi.Length == 0 || fi.Length > 2 * 1024 * 1024) return false;
                var buf = new byte[Math.Min(4096, (int)fi.Length)];
                using (var fs = File.OpenRead(p)) fs.Read(buf, 0, buf.Length);
                int bad = buf.Count(b => b == 0 || (b < 9) || (b > 13 && b < 32 && b != 27));
                return bad == 0;
            }
            catch { return false; }
        }

        static string ReadText(string p)
        {
            using (var fs = File.OpenRead(p))
            using (var sr = new StreamReader(fs, Encoding.UTF8, true))
            {
                var buf = new char[300000];
                int n = sr.ReadBlock(buf, 0, buf.Length);
                string t = new string(buf, 0, n);
                if (!sr.EndOfStream) t += "\n\n… " + L.T("(devamı var)", "(continues)");
                return t;
            }
        }

        // ---------------------------------------------------------- video / ses
        UIElement MediaView(string p, bool audio, Brush fg, Brush fg2)
        {
            var g = new Grid { Background = audio ? Brushes.Transparent : Brushes.Black };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            media = new MediaElement { Source = new Uri(p), LoadedBehavior = System.Windows.Controls.MediaState.Manual, UnloadedBehavior = System.Windows.Controls.MediaState.Close, Stretch = Stretch.Uniform };
            if (audio)
            {
                var ic = BigIcon(p, fg2, null);
                g.Children.Add(ic);
                media.Visibility = Visibility.Collapsed;
            }
            g.Children.Add(media);
            var bar = new Grid { Margin = new Thickness(10, 8, 10, 8) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Brush barFg = audio ? fg : Brushes.White;
            var play = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 16, Foreground = barFg, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) };
            bar.Children.Add(play);
            var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(90, 128, 128, 128)), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromRgb(10, 132, 255)), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            track.Child = fill;
            Grid.SetColumn(track, 1); bar.Children.Add(track);
            var time = new TextBlock { FontFamily = UiFont, FontSize = 11.5, Foreground = barFg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 4, 0) };
            Grid.SetColumn(time, 2); bar.Children.Add(time);
            Grid.SetRow(bar, 1); g.Children.Add(bar);
            bool playing = true;
            play.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (media == null) return; if (playing) media.Pause(); else media.Play(); playing = !playing; play.Text = playing ? "" : ""; };
            track.MouseLeftButtonUp += (s, e) =>
            {
                if (media == null || !media.NaturalDuration.HasTimeSpan) return;
                double f = e.GetPosition(track).X / Math.Max(1, track.ActualWidth);
                media.Position = TimeSpan.FromSeconds(media.NaturalDuration.TimeSpan.TotalSeconds * f);
            };
            media.MediaEnded += (s, e) => { if (media != null) { media.Position = TimeSpan.Zero; media.Play(); } };
            media.MediaFailed += (s, e) => { DockWindow.Log("Hızlı Bakış medya açılamadı: " + e.ErrorException.Message); };
            mediaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            mediaTimer.Tick += (s, e) =>
            {
                if (media == null || !media.NaturalDuration.HasTimeSpan) return;
                double tot = media.NaturalDuration.TimeSpan.TotalSeconds, pos = media.Position.TotalSeconds;
                fill.Width = track.ActualWidth * Math.Max(0, Math.Min(1, pos / Math.Max(0.1, tot)));
                Func<double, string> f = x => TimeSpan.FromSeconds(x).ToString(x >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
                time.Text = f(pos) + " / " + f(tot);
            };
            mediaTimer.Start();
            media.Play();
            return g;
        }

        void StopMedia()
        {
            if (mediaTimer != null) { mediaTimer.Stop(); mediaTimer = null; }
            if (media != null) { try { media.Stop(); media.Close(); } catch { } media = null; }
        }

        // ---------------------------------------------------------- PDF (Windows'un yerleşik PDF oluşturucusu)
        UIElement PdfView(string p, Brush fg2)
        {
#if NOMEDIA
            return BigIcon(p, fg2, null);
#else
            var pages = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var sv = new ScrollViewer { Content = pages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            LoadPdf(p, pages, fg2);
            return sv;
#endif
        }

#if !NOMEDIA
        async void LoadPdf(string p, StackPanel pages, Brush fg2)
        {
            try
            {
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(p).AsTask();
                var doc = await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file).AsTask();
                int count = (int)Math.Min(doc.PageCount, 12u);
                for (int i = 0; i < count; i++)
                {
                    if (path != p) return;   // bu arada başka dosyaya geçildi
                    using (var page = doc.GetPage((uint)i))
                    using (var ras = new Windows.Storage.Streams.InMemoryRandomAccessStream())
                    {
                        var opt = new Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth = 1000 };
                        await page.RenderToStreamAsync(ras, opt).AsTask();
                        var ms = new MemoryStream();
                        using (var st = ras.AsStreamForRead()) await st.CopyToAsync(ms);
                        ms.Position = 0;
                        var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                        pages.Children.Add(new Border { Child = new Image { Source = bi, MaxWidth = 860 }, Margin = new Thickness(0, 0, 0, 10), Background = Brushes.White });
                    }
                }
                if (doc.PageCount > count) pages.Children.Add(new TextBlock { Text = string.Format(L.T("… toplam {0} sayfa", "… {0} pages in total"), doc.PageCount), Foreground = fg2, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 10) });
            }
            catch (Exception ex) { DockWindow.Log("PDF önizlemesi: " + ex.Message); if (path == p) content.Child = BigIcon(p, fg2, null); }
        }
#endif

        void OpenFile()
        {
            string p = path;
            HideLook();
            if (p != null) try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch { }
        }

        public void HideLook()
        {
            StopMedia();
            if (watch != null) watch.Stop();
            content.Child = null;
            path = null;
            if (IsVisible) Hide();
        }
    }
}

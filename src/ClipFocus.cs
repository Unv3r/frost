// Frost pano geçmişi (Ctrl+Alt+V) ve odak zamanlayıcısı (menü çubuğu).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Frost
{
    public class ClipItem
    {
        public string text;
        public BitmapSource image, thumb;
        public string[] files;
        public DateTime at;
        public string source;
        public string Kind { get { return image != null ? "image" : files != null ? "files" : "text"; } }
    }

    // Panoyu dinler; parola yöneticilerinin "geçmişe alma" işaretlerine uyar. Geçmiş yalnızca bellekte tutulur, diske yazılmaz.
    public class ClipboardHistory
    {
        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint f);

        const int Max = 60, MaxImages = 8;
        readonly DockWindow dock;
        HwndSource src;
        readonly uint fmtExclude, fmtHistory, fmtIgnore;
        public readonly List<ClipItem> Items = new List<ClipItem>();
        public bool IgnoreNext;
        public event Action Changed;

        public ClipboardHistory(DockWindow d)
        {
            dock = d;
            fmtExclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
            fmtHistory = RegisterClipboardFormat("CanIncludeInClipboardHistory");
            fmtIgnore = RegisterClipboardFormat("Clipboard Viewer Ignore");
            var p = new HwndSourceParameters("Frost Pano") { ParentWindow = new IntPtr(-3), WindowStyle = 0 };   // HWND_MESSAGE
            src = new HwndSource(p);
            src.AddHook(Hook);
            if (!AddClipboardFormatListener(src.Handle)) DockWindow.Log("Pano dinlenemiyor: " + Marshal.GetLastWin32Error());
        }

        public void Dispose()
        {
            if (src == null) return;
            RemoveClipboardFormatListener(src.Handle);
            src.Dispose(); src = null;
            Items.Clear();
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x31D)   // WM_CLIPBOARDUPDATE
            {
                if (IgnoreNext) { IgnoreNext = false; return IntPtr.Zero; }
                string source = null;
                try { var wi = WinScan.Describe(N.GetForegroundWindow()); if (wi != null) source = DockWindow.AppDisplayName(wi); } catch { }
                src.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => Capture(source, 0)));
            }
            return IntPtr.Zero;
        }

        bool Excluded()
        {
            if (IsClipboardFormatAvailable(fmtExclude) || IsClipboardFormatAvailable(fmtIgnore)) return true;
            if (IsClipboardFormatAvailable(fmtHistory))
            {
                try
                {
                    var o = Clipboard.GetData("CanIncludeInClipboardHistory") as MemoryStream;
                    if (o != null && o.Length >= 4) { var b = o.ToArray(); if (BitConverter.ToInt32(b, 0) == 0) return true; }
                }
                catch { return true; }
            }
            return false;
        }

        void Capture(string source, int attempt)
        {
            try
            {
                if (Excluded()) return;
                var it = new ClipItem { at = DateTime.Now, source = source };
                if (Clipboard.ContainsFileDropList())
                {
                    var f = Clipboard.GetFileDropList();
                    it.files = f.Cast<string>().ToArray();
                    if (it.files.Length == 0) return;
                }
                else if (Clipboard.ContainsText())
                {
                    it.text = Clipboard.GetText();
                    if (string.IsNullOrWhiteSpace(it.text) || it.text.Length > 200000) return;
                }
                else if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    if (img == null) return;
                    var fc = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0); fc.Freeze();
                    it.image = fc;
                    double sc = Math.Min(1, 96.0 / Math.Max(1, Math.Max(fc.PixelWidth, fc.PixelHeight)));
                    var th = new TransformedBitmap(fc, new ScaleTransform(sc, sc)); th.Freeze();
                    it.thumb = th;
                }
                else return;
                // aynısı varsa en üste taşı
                var dup = Items.FirstOrDefault(x => x.Kind == it.Kind && (it.text != null ? x.text == it.text : it.files != null ? string.Join("|", x.files) == string.Join("|", it.files) : false));
                if (dup != null) Items.Remove(dup);
                Items.Insert(0, it);
                while (Items.Count > Max) Items.RemoveAt(Items.Count - 1);
                int imgs = 0;
                foreach (var x in Items.ToList()) if (x.image != null && ++imgs > MaxImages) Items.Remove(x);
                if (Changed != null) Changed();
            }
            catch (COMException)
            {
                // pano başka program tarafından kilitli: kısa süre sonra tekrar dene
                if (attempt < 4)
                {
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                    t.Tick += (s, e) => { t.Stop(); Capture(source, attempt + 1); };
                    t.Start();
                }
            }
            catch (Exception ex) { DockWindow.Log("Pano okunamadı: " + ex.Message); }
        }

        public void Put(ClipItem it)
        {
            IgnoreNext = true;
            try
            {
                if (it.image != null) Clipboard.SetImage(it.image);
                else if (it.files != null) { var sc = new System.Collections.Specialized.StringCollection(); sc.AddRange(it.files); Clipboard.SetFileDropList(sc); }
                else Clipboard.SetText(it.text);
                Items.Remove(it); Items.Insert(0, it);
            }
            catch (Exception ex) { IgnoreNext = false; DockWindow.Log("Panoya yazılamadı: " + ex.Message); }
        }
    }

    public class ClipboardWindow : FrostPanel
    {
        const double W = 440;
        readonly ClipboardHistory hist;
        readonly TextBox box;
        readonly TextBlock hint, empty;
        readonly StackPanel list;
        readonly ScrollViewer scroll;
        List<ClipItem> shown = new List<ClipItem>();
        readonly List<Border> rows = new List<Border>();
        int sel;
        IntPtr prevFg;

        public ClipboardWindow(DockWindow d, ClipboardHistory h) : base(d, "Frost Pano")
        {
            hist = h;
            Width = W; SizeToContent = SizeToContent.Height;
            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(14, 12, 14, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var g = Glyph("", 16, fg2); g.Margin = new Thickness(0, 0, 10, 0);
            head.Children.Add(g);
            box = new TextBox { FontSize = 15, FontFamily = UiFont, Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center };
            hint = new TextBlock { Text = L.T("Pano geçmişinde ara", "Search clipboard history"), FontSize = 15, FontFamily = UiFont, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            var bg = new Grid(); bg.Children.Add(box); bg.Children.Add(hint);
            Grid.SetColumn(bg, 1); head.Children.Add(bg);
            var clear = Clickable(new Border { Padding = new Thickness(8, 3, 8, 3), Child = T(L.T("Temizle", "Clear"), 12, fg2, FontWeights.Normal) }, () => { hist.Items.Clear(); Fill(); }, 6);
            Grid.SetColumn(clear, 2); head.Children.Add(clear);
            sp.Children.Add(head);
            list = new StackPanel { Margin = new Thickness(6, 0, 6, 8) };
            scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, MaxHeight = 460 };
            sp.Children.Add(scroll);
            empty = T(L.T("Kopyaladığın metin, görsel ve dosyalar burada görünür", "Text, images and files you copy appear here"), 12.5, fg2, FontWeights.Normal);
            empty.Margin = new Thickness(18, 4, 18, 16); empty.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(empty);
            frame.Child = sp;
            box.TextChanged += (s, e) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Fill(); };
            box.PreviewKeyDown += OnKey;
        }

        public void Open()
        {
            if (IsVisible) { HidePanel(); return; }
            prevFg = N.GetForegroundWindow();
            ShowAt((SystemParameters.PrimaryScreenWidth - W) / 2, SystemParameters.PrimaryScreenHeight * 0.18);
        }

        protected override void OnBeforeShow()
        {
            box.Foreground = fg; box.CaretBrush = accent; hint.Foreground = fg2; empty.Foreground = fg2;
            box.Text = ""; sel = 0;
            Fill();
        }

        protected override void OnShown() { box.Focus(); Keyboard.Focus(box); }

        void OnKey(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (e.Key == Key.Down) { e.Handled = true; Select(sel + 1); }
            else if (e.Key == Key.Up) { e.Handled = true; Select(sel - 1); }
            else if (e.Key == Key.Enter) { e.Handled = true; Use(sel, !ctrl); }
            else if (e.Key == Key.Delete && box.Text.Length == 0 && sel >= 0 && sel < shown.Count) { e.Handled = true; hist.Items.Remove(shown[sel]); Fill(); }
            else if (ctrl && e.Key >= Key.D1 && e.Key <= Key.D9) { e.Handled = true; Use(e.Key - Key.D1, true); }
        }

        // paste: true → seçileni panoya koyup önceki pencereye yapıştırır; false → sadece panoya koyar
        void Use(int i, bool paste)
        {
            if (i < 0 || i >= shown.Count) return;
            hist.Put(shown[i]);
            HidePanel();
            if (!paste || prevFg == IntPtr.Zero || !N.IsWindow(prevFg)) return;
            var target = prevFg;
            DockWindow.ForceForeground(target);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            t.Tick += (s, e) => { t.Stop(); if (N.GetForegroundWindow() == target) DockWindow.SendCombo(0x11, 0x56); };   // Ctrl+V
            t.Start();
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalSeconds < 60) return L.T("şimdi", "now");
            if (d.TotalMinutes < 60) return L.En ? (int)d.TotalMinutes + " min ago" : (int)d.TotalMinutes + " dk önce";
            if (d.TotalHours < 24) return L.En ? (int)d.TotalHours + " h ago" : (int)d.TotalHours + " sa önce";
            return t.ToString("d MMM HH:mm", L.Culture);
        }

        void Fill()
        {
            string q = box.Text.Trim();
            shown = hist.Items.Where(it => q.Length == 0 || (it.text != null && it.text.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                                                        || (it.files != null && it.files.Any(f => f.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0))).ToList();
            list.Children.Clear(); rows.Clear();
            for (int i = 0; i < shown.Count; i++)
            {
                var it = shown[i];
                var g = new Grid { Margin = new Thickness(8, 6, 8, 6) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                FrameworkElement ic;
                string title, sub = (it.source != null ? it.source + " · " : "") + Ago(it.at);
                if (it.thumb != null)
                {
                    ic = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(5), ClipToBounds = true, Child = new Image { Source = it.thumb, Stretch = Stretch.UniformToFill } };
                    title = L.T("Görsel", "Image") + "  " + it.image.PixelWidth + "×" + it.image.PixelHeight;
                }
                else if (it.files != null)
                {
                    ImageSource fi = null; try { fi = Shell.Icon(it.files[0], true, 64); } catch { }
                    ic = fi != null ? (FrameworkElement)new Image { Source = fi, Width = 30, Height = 30 } : Glyph("", 20, fg2);
                    title = it.files.Length == 1 ? Path.GetFileName(it.files[0]) : string.Format(L.T("{0} dosya", "{0} files"), it.files.Length);
                    sub = (it.files.Length == 1 ? Path.GetDirectoryName(it.files[0]) + " · " : "") + sub;
                }
                else
                {
                    bool link = it.text.StartsWith("http://") || it.text.StartsWith("https://");
                    ic = Glyph(link ? "" : "", 18, fg2);
                    title = System.Text.RegularExpressions.Regex.Replace(it.text.Trim(), @"\s+", " ");
                    if (title.Length > 160) title = title.Substring(0, 160) + "…";
                }
                ic.HorizontalAlignment = HorizontalAlignment.Left; ic.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(ic);
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                tx.Children.Add(T(title, 13.5, fg, FontWeights.Normal));
                tx.Children.Add(T(sub, 11.5, fg2, FontWeights.Normal));
                Grid.SetColumn(tx, 1); g.Children.Add(tx);
                if (i < 9) { var k = T("Ctrl+" + (i + 1), 11, fg2, FontWeights.Normal); k.Margin = new Thickness(8, 0, 0, 0); Grid.SetColumn(k, 2); g.Children.Add(k); }
                int idx = i;
                var row = new Border { Child = g, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                row.MouseEnter += (s, e) => Select(idx);
                row.MouseLeftButtonUp += (s, e) => Use(idx, true);
                rows.Add(row);
                list.Children.Add(row);
            }
            empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            empty.Text = hist.Items.Count == 0 ? L.T("Kopyaladığın metin, görsel ve dosyalar burada görünür", "Text, images and files you copy appear here") : L.T("Eşleşen kayıt yok", "No matches");
            sel = Math.Max(0, Math.Min(sel, shown.Count - 1));
            Highlight();
        }

        void Select(int i) { if (shown.Count == 0) return; sel = Math.Max(0, Math.Min(shown.Count - 1, i)); Highlight(); if (sel < rows.Count) rows[sel].BringIntoView(); }
        void Highlight() { for (int i = 0; i < rows.Count; i++) rows[i].Background = i == sel ? hover : Brushes.Transparent; }
    }

    // ------------------------------------------------------------------ odak zamanlayıcısı
    public class FocusTimer
    {
        readonly DockWindow dock;
        readonly DispatcherTimer timer;
        DateTime end;
        public bool Running { get; private set; }
        public bool IsBreak { get; private set; }
        public int Minutes { get; private set; }
        public event Action Tick;

        public FocusTimer(DockWindow d)
        {
            dock = d;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) =>
            {
                if (Running && DateTime.Now >= end) Finish();
                if (Tick != null) Tick();
            };
        }

        public string Remaining
        {
            get
            {
                if (!Running) return "";
                var r = end - DateTime.Now; if (r < TimeSpan.Zero) r = TimeSpan.Zero;
                return r.TotalHours >= 1 ? r.ToString(@"h\:mm\:ss") : r.ToString(@"mm\:ss");
            }
        }

        public void Start(int minutes) { Start(minutes, false); }

        public void Start(int minutes, bool isBreak)
        {
            Minutes = minutes; IsBreak = isBreak;
            end = DateTime.Now.AddMinutes(minutes);
            Running = true; timer.Start();
            if (Tick != null) Tick();
        }

        public void Stop()
        {
            Running = false; timer.Stop();
            if (Tick != null) Tick();
        }

        void Finish()
        {
            bool wasBreak = IsBreak;
            Stop();
            try
            {
                string wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Alarm01.wav");
                if (File.Exists(wav)) new SoundPlayer(wav).Play(); else SystemSounds.Asterisk.Play();
            }
            catch { }
            FocusDonePanel.Show(dock, this, wasBreak);
        }
    }

    public class FocusDonePanel : FrostPanel
    {
        FocusDonePanel(DockWindow d, FocusTimer ft, bool wasBreak) : base(d, "Frost Odak")
        {
            Width = 320; SizeToContent = SizeToContent.Height;
            CloseOnDeactivate = false;
            var sp = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(Glyph(wasBreak ? "" : "", 18, accent));
            var t = T(wasBreak ? L.T("Mola bitti", "Break is over") : L.T("Odak süresi bitti", "Focus session complete"), 15, fg, FontWeights.SemiBold);
            t.Margin = new Thickness(10, 0, 0, 0); head.Children.Add(t);
            sp.Children.Add(head);
            var sub = T(wasBreak ? L.T("Yeni bir odak oturumuna hazır mısın?", "Ready for another focus session?") : string.Format(L.T("{0} dakika odaklandın. Kısa bir mola iyi gelir.", "You focused for {0} minutes. A short break helps."), ft.Minutes), 12.5, fg2, FontWeights.Normal);
            sub.TextWrapping = TextWrapping.Wrap; sub.Margin = new Thickness(0, 6, 0, 12);
            sp.Children.Add(sub);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            int focusMin = d.Config.focusMinutes > 0 ? d.Config.focusMinutes : 25;
            btns.Children.Add(Btn(L.T("Kapat", "Dismiss"), false, () => { }));
            if (!wasBreak) btns.Children.Add(Btn(L.T("5 dk mola", "5 min break"), true, () => ft.Start(5, true)));
            else btns.Children.Add(Btn(string.Format(L.T("{0} dk odak", "{0} min focus"), focusMin), true, () => ft.Start(focusMin)));
            sp.Children.Add(btns);
            frame.Child = sp;
        }

        UIElement Btn(string text, bool primary, Action a)
        {
            var b = new Border { Child = T(text, 12.5, primary ? Brushes.White : fg, FontWeights.SemiBold), Padding = new Thickness(12, 5, 12, 6), CornerRadius = new CornerRadius(7), Margin = new Thickness(8, 0, 0, 0), Background = primary ? accent : field, Cursor = Cursors.Hand };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; a(); HidePanel(); };
            return b;
        }

        public override void HidePanel() { base.HidePanel(); Dispatcher.BeginInvoke(new Action(() => { try { Close(); } catch { } })); }

        public static void Show(DockWindow d, FocusTimer ft, bool wasBreak)
        {
            var p = new FocusDonePanel(d, ft, wasBreak);
            p.ShowAt(SystemParameters.PrimaryScreenWidth - 330, 40);
        }
    }
}

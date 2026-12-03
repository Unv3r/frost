// Frost Görev Kontrolü (Mission Control): açık pencereler canlı küçük resimlerle ekrana yayılır,
// üstte sanal masaüstleri şeridi (geçiş, yeni masaüstü) ve çalışma alanları menüsü.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Frost
{
    // Sanal masaüstleri: Windows'un kayıt defterindeki listesi okunur, geçiş Win+Ctrl+ok ile yapılır
    public static class VirtualDesktops
    {
        const string Root = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

        public static List<Guid> List()
        {
            var l = new List<Guid>();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\VirtualDesktops"))
                {
                    var b = k == null ? null : k.GetValue("VirtualDesktopIDs") as byte[];
                    if (b != null) for (int i = 0; i + 16 <= b.Length; i += 16) { var g = new byte[16]; Array.Copy(b, i, g, 0, 16); l.Add(new Guid(g)); }
                }
            }
            catch { }
            return l;
        }

        public static Guid Current()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\VirtualDesktops"))
                {
                    var b = k == null ? null : k.GetValue("CurrentVirtualDesktop") as byte[];
                    if (b != null && b.Length == 16) return new Guid(b);
                }
                int sid = System.Diagnostics.Process.GetCurrentProcess().SessionId;
                using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\SessionInfo\" + sid + @"\VirtualDesktops"))
                {
                    var b = k == null ? null : k.GetValue("CurrentVirtualDesktop") as byte[];
                    if (b != null && b.Length == 16) return new Guid(b);
                }
            }
            catch { }
            return Guid.Empty;
        }

        public static string Name(Guid g, int index)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Root + @"\VirtualDesktops\Desktops\{" + g.ToString().ToUpperInvariant() + "}"))
                {
                    var n = k == null ? null : k.GetValue("Name") as string;
                    if (!string.IsNullOrEmpty(n)) return n;
                }
            }
            catch { }
            return L.T("Masaüstü", "Desktop") + " " + (index + 1);
        }

        public static void Go(int delta)
        {
            for (int i = 0; i < Math.Abs(delta); i++)
            {
                DockWindow.SendCombo(0x5B, 0x11, (byte)(delta < 0 ? 0x25 : 0x27));   // Win+Ctrl+← / →
                System.Threading.Thread.Sleep(60);
            }
        }

        public static void New() { DockWindow.SendCombo(0x5B, 0x11, 0x44); }        // Win+Ctrl+D
        public static void CloseCurrent() { DockWindow.SendCombo(0x5B, 0x11, 0x73); } // Win+Ctrl+F4

        public static string WallpaperPath()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    var p = k == null ? null : k.GetValue("WallPaper") as string;
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                }
                string t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (File.Exists(t)) return t;
            }
            catch { }
            return null;
        }
    }

    public class MissionControlWindow : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        const double StripH = 150, AnimMs = 220;

        class Card
        {
            public WinInfo w; public IntPtr thumb; public bool minimized;
            public RECT from;             // pencerenin ekrandaki yeri (fiziksel piksel)
            public Rect to;               // ızgaradaki yeri (WPF birimi)
            public Border frame; public Border close; public TextBlock label;
            public double aspect = 1.6;
        }

        readonly DockWindow dock;
        IntPtr hwnd; double dpi = 1;
        readonly Canvas canvas;
        readonly StackPanel strip;
        readonly Grid root;
        List<Card> cards = new List<Card>();
        int sel = -1;
        double anim; bool closing; Action afterClose;
        readonly DispatcherTimer animTimer;
        DateTime animStart;

        public MissionControlWindow(DockWindow d)
        {
            dock = d;
            Title = "Frost Görev Kontrolü";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
            Left = 0; Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight;
            root = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
            canvas = new Canvas();
            strip = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 18, 0, 0) };
            root.Children.Add(canvas);
            root.Children.Add(strip);
            Content = root;
            root.MouseLeftButtonUp += (s, e) => { if (e.OriginalSource == root || e.OriginalSource == canvas) Dismiss(null); };
            PreviewKeyDown += OnKey;
            Deactivated += (s, e) => { if (IsVisible && !closing && !menuOpen) Dismiss(null); };
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80);
                var src = HwndSource.FromHwnd(hwnd);
                MB.PrepareGlass(src, false);
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                MB.ApplyAcrylic(hwnd, true, unchecked((int)0x70101010));
            };
            animTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(8) };
            animTimer.Tick += (s, e) => AnimTick();
        }

        bool menuOpen;

        public void Toggle() { if (IsVisible) Dismiss(null); else Open(); }

        public void Open()
        {
            if (IsVisible) return;
            closing = false;
            Left = 0; Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight;
            List<WinInfo> wins;
            try { wins = WinScan.Scan(dock.SelfPid).Take(40).ToList(); } catch { wins = new List<WinInfo>(); }
            Opacity = 0;
            Show();
            UpdateLayout();
            BuildStrip();
            BuildCards(wins);
            DockWindow.ForceForeground(hwnd);
            Activate();
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(AnimMs * 0.8)));
            anim = 0; animStart = DateTime.Now; animTimer.Start();
        }

        // ---------------------------------------------------------- masaüstü şeridi
        void BuildStrip()
        {
            strip.Children.Clear();
            var ids = VirtualDesktops.List();
            var cur = VirtualDesktops.Current();
            if (ids.Count == 0) ids.Add(cur);
            int curIdx = Math.Max(0, ids.IndexOf(cur));
            ImageSource wall = null;
            try
            {
                string wp = VirtualDesktops.WallpaperPath();
                if (wp != null)
                {
                    var bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 320; bi.UriSource = new Uri(wp); bi.EndInit(); bi.Freeze();
                    wall = bi;
                }
            }
            catch { }
            double cw = 150, ch = cw * Height / Width;
            for (int i = 0; i < ids.Count; i++)
            {
                int idx = i;
                bool isCur = i == curIdx;
                var thumb = new Border
                {
                    Width = cw, Height = ch, CornerRadius = new CornerRadius(8), ClipToBounds = true,
                    BorderThickness = new Thickness(isCur ? 3 : 1), BorderBrush = isCur ? new SolidColorBrush(Color.FromRgb(10, 132, 255)) : new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                    Background = wall != null ? (Brush)new ImageBrush(wall) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Color.FromRgb(40, 60, 90)),
                    Cursor = Cursors.Hand
                };
                var lbl = new TextBlock { Text = VirtualDesktops.Name(ids[i], i), Foreground = Brushes.White, FontFamily = UiFont, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
                var sp = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
                sp.Children.Add(thumb); sp.Children.Add(lbl);
                thumb.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    int delta = idx - curIdx;
                    Dismiss(delta == 0 ? null : (Action)(() => VirtualDesktops.Go(delta)));
                };
                if (isCur && ids.Count > 1)
                    thumb.MouseRightButtonUp += (s, e) =>
                    {
                        e.Handled = true;
                        ShowMenu(new[] { Tuple.Create(L.T("Bu Masaüstünü Kapat", "Close This Desktop"), (Action)(() => Dismiss(VirtualDesktops.CloseCurrent))) });
                    };
                thumb.MouseEnter += (s, e) => thumb.Opacity = 0.85;
                thumb.MouseLeave += (s, e) => thumb.Opacity = 1;
                strip.Children.Add(sp);
            }
            // yeni masaüstü
            var plus = new Border
            {
                Width = 56, Height = ch, CornerRadius = new CornerRadius(8), Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), Cursor = Cursors.Hand, ToolTip = L.T("Yeni masaüstü", "New desktop"),
                Child = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 20, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            plus.MouseLeftButtonUp += (s, e) => { e.Handled = true; Dismiss(VirtualDesktops.New); };
            strip.Children.Add(plus);
            // çalışma alanları
            var ws = new Border
            {
                Height = 32, CornerRadius = new CornerRadius(16), Margin = new Thickness(24, (ch - 32) / 2, 0, 0), VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(14, 0, 14, 0),
                Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), Cursor = Cursors.Hand
            };
            var wsp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            wsp.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            wsp.Children.Add(new TextBlock { Text = L.T("Çalışma Alanları", "Workspaces"), FontFamily = UiFont, FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            ws.Child = wsp;
            ws.MouseLeftButtonUp += (s, e) => { e.Handled = true; WorkspaceMenu(); };
            strip.Children.Add(ws);
        }

        void ShowMenu(IEnumerable<Tuple<string, Action>> items)
        {
            var res = dock.MenuRes;
            var cm = new ContextMenu { Style = (Style)res["DockMenu"], Placement = PlacementMode.MousePoint, PlacementTarget = this };
            foreach (var it in items)
            {
                if (it == null) { cm.Items.Add(new Separator { Style = (Style)res["DockSep"] }); continue; }
                var mi = new MenuItem { Header = it.Item1, Style = (Style)res["DockMenuItem"], IsEnabled = it.Item2 != null };
                var a = it.Item2;
                if (a != null) mi.Click += (s, e) => a();
                cm.Items.Add(mi);
            }
            menuOpen = true;
            cm.Closed += (s, e) => { menuOpen = false; };
            cm.IsOpen = true;
        }

        void WorkspaceMenu()
        {
            var items = new List<Tuple<string, Action>>();
            foreach (var n in Workspaces.Names())
            {
                string name = n;
                items.Add(Tuple.Create(name, (Action)(() => Dismiss(() => Workspaces.Restore(dock, name)))));
            }
            if (items.Count == 0) items.Add(Tuple.Create(L.T("Kayıtlı çalışma alanı yok", "No saved workspaces"), (Action)null));
            items.Add(null);
            items.Add(Tuple.Create(L.T("Bu Düzeni Kaydet…", "Save This Layout…"), (Action)(() => Dismiss(() => Workspaces.SaveWithPrompt(dock)))));
            items.Add(Tuple.Create(L.T("Çalışma Alanlarını Yönet…", "Manage Workspaces…"), (Action)(() => Dismiss(() => dock.OpenSettings("windows")))));
            ShowMenu(items);
        }

        // ---------------------------------------------------------- pencere kartları
        void BuildCards(List<WinInfo> wins)
        {
            foreach (var c in cards) if (c.thumb != IntPtr.Zero) Dwm.DwmUnregisterThumbnail(c.thumb);
            cards.Clear(); canvas.Children.Clear();
            foreach (var w in wins)
            {
                var c = new Card { w = w, minimized = N.IsIconic(w.h) };
                RECT r;
                if (DwmGetWindowAttribute(w.h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) N.GetWindowRect(w.h, out r);
                c.from = r;
                if (!c.minimized && Dwm.DwmRegisterThumbnail(hwnd, w.h, out c.thumb) == 0)
                {
                    SIZE sz;
                    if (Dwm.DwmQueryThumbnailSourceSize(c.thumb, out sz) == 0 && sz.cx > 0 && sz.cy > 0) c.aspect = (double)sz.cx / sz.cy;
                }
                else c.thumb = IntPtr.Zero;
                cards.Add(c);
            }
            Arrange();
            for (int i = 0; i < cards.Count; i++) MakeVisual(cards[i], i);
            sel = -1;
        }

        void Arrange()
        {
            int n = cards.Count; if (n == 0) return;
            double top = StripH + 30, pad = 60, aw = Width - pad * 2, ah = Height - top - 110;   // altta Dock için yer
            double best = 0; int bestCols = 1;
            for (int cols = 1; cols <= n; cols++)
            {
                int rows = (int)Math.Ceiling(n / (double)cols);
                double cw = aw / cols, ch = ah / rows;
                double scale = cards.Min(c => Math.Min((cw - 40) / (c.aspect * 100), (ch - 50) / 100));
                if (scale > best) { best = scale; bestCols = cols; }
            }
            int R = (int)Math.Ceiling(n / (double)bestCols);
            double cellW = aw / bestCols, cellH = ah / R;
            double maxH = Math.Min(cellH - 50, Height * 0.42);
            for (int i = 0; i < n; i++)
            {
                var c = cards[i];
                int row = i / bestCols, col = i % bestCols;
                int inRow = Math.Min(bestCols, n - row * bestCols);
                double rowOffset = (aw - inRow * cellW) / 2;
                double h = Math.Min(maxH, (cellW - 40) / c.aspect), w = h * c.aspect;
                double x = pad + rowOffset + col * cellW + (cellW - w) / 2, y = top + row * cellH + (cellH - 30 - h) / 2;
                c.to = new Rect(x, y, w, h);
            }
        }

        void MakeVisual(Card c, int idx)
        {
            c.frame = new Border
            {
                Width = c.to.Width + 8, Height = c.to.Height + 8, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(3),
                BorderBrush = Brushes.Transparent, Background = c.thumb == IntPtr.Zero ? new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)) : Brushes.Transparent, Cursor = Cursors.Hand
            };
            if (c.thumb == IntPtr.Zero)
            {
                var ic = new Image { Width = 64, Height = 64, Source = AppIcon(c.w), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                c.frame.Child = ic;
            }
            Canvas.SetLeft(c.frame, c.to.X - 4); Canvas.SetTop(c.frame, c.to.Y - 4);
            canvas.Children.Add(c.frame);
            // başlık: simge + ad
            var lp = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = AppIcon(c.w);
            if (icon != null) lp.Children.Add(new Image { Source = icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 6, 0) });
            c.label = new TextBlock { Text = c.w.title, Foreground = Brushes.White, FontFamily = UiFont, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = Math.Max(80, c.to.Width - 30), VerticalAlignment = VerticalAlignment.Center };
            lp.Children.Add(c.label);
            var pill = new Border { Child = lp, Background = new SolidColorBrush(Color.FromArgb(150, 30, 30, 32)), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), IsHitTestVisible = false, Opacity = 0 };
            pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(pill, c.to.X + (c.to.Width - pill.DesiredSize.Width) / 2); Canvas.SetTop(pill, c.to.Bottom + 10);
            canvas.Children.Add(pill);
            c.frame.Tag = pill;
            // kapat düğmesi
            c.close = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(230, 60, 60, 64)), Visibility = Visibility.Hidden, Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 10, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Canvas.SetLeft(c.close, c.to.X - 10); Canvas.SetTop(c.close, c.to.Y - 10);
            canvas.Children.Add(c.close);
            c.frame.MouseEnter += (s, e) => Select(idx);
            c.close.MouseEnter += (s, e) => Select(idx);
            c.frame.MouseLeftButtonUp += (s, e) => { e.Handled = true; Pick(idx); };
            c.close.MouseLeftButtonUp += (s, e) => { e.Handled = true; CloseWindow(idx); };
        }

        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        ImageSource AppIcon(WinInfo w)
        {
            ImageSource img;
            if (icons.TryGetValue(w.key, out img)) return img;
            try
            {
                if (w.aumid != null) img = Shell.Icon("shell:AppsFolder\\" + w.aumid, true, 64);
                if (img == null && w.exe != null) img = Shell.FileIcon(w.exe, 0, true, 64) ?? Shell.Icon(w.exe, true, 64);
            }
            catch { }
            icons[w.key] = img;
            return img;
        }

        void Select(int i)
        {
            sel = i;
            for (int k = 0; k < cards.Count; k++)
            {
                bool on = k == i;
                cards[k].frame.BorderBrush = on ? new SolidColorBrush(Color.FromRgb(10, 132, 255)) : Brushes.Transparent;
                ((UIElement)cards[k].frame.Tag).Opacity = on ? 1 : 0;
                cards[k].close.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            }
        }

        void Pick(int i)
        {
            if (i < 0 || i >= cards.Count) return;
            var h = cards[i].w.h;
            Dismiss(() => { if (N.IsIconic(h)) N.ShowWindow(h, 9); dock.ActivateGroup(h); });
        }

        void CloseWindow(int i)
        {
            var c = cards[i];
            N.PostMessage(c.w.h, 0x10, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                if (!IsVisible || closing) return;
                List<WinInfo> wins;
                try { wins = WinScan.Scan(dock.SelfPid).Take(40).ToList(); } catch { return; }
                BuildCards(wins);
                anim = 1; Place(1);
            };
            t.Start();
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; Dismiss(null); return; }
            if (cards.Count == 0) return;
            if (e.Key == Key.Enter) { e.Handled = true; Pick(sel < 0 ? 0 : sel); return; }
            int d = e.Key == Key.Right || e.Key == Key.Tab ? 1 : e.Key == Key.Left ? -1 : 0;
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                // aynı sütundaki bir alt/üst karta geç: en yakın merkez
                if (sel < 0) { Select(0); e.Handled = true; return; }
                var cur = cards[sel].to; double cy = cur.Y + cur.Height / 2, cx = cur.X + cur.Width / 2;
                int best = -1; double bd = double.MaxValue;
                for (int k = 0; k < cards.Count; k++)
                {
                    var r = cards[k].to; double ky = r.Y + r.Height / 2;
                    if (e.Key == Key.Down ? ky <= cy + 5 : ky >= cy - 5) continue;
                    double dist = Math.Abs(r.X + r.Width / 2 - cx) + Math.Abs(ky - cy) * 0.5;
                    if (dist < bd) { bd = dist; best = k; }
                }
                if (best >= 0) Select(best);
                e.Handled = true; return;
            }
            if (d != 0) { e.Handled = true; Select(sel < 0 ? 0 : (sel + d + cards.Count) % cards.Count); }
        }

        // ---------------------------------------------------------- animasyon: pencereler yerinden ızgaraya akar
        void AnimTick()
        {
            double t = Math.Min(1, (DateTime.Now - animStart).TotalMilliseconds / AnimMs);
            double e = 1 - Math.Pow(1 - t, 3);
            Place(closing ? 1 - e : e);
            if (t >= 1)
            {
                animTimer.Stop();
                if (closing) FinishClose();
            }
        }

        void Place(double p)
        {
            foreach (var c in cards)
            {
                if (c.thumb == IntPtr.Zero) continue;
                double fx = c.from.Left / dpi, fy = c.from.Top / dpi, fw = (c.from.Right - c.from.Left) / dpi, fh = (c.from.Bottom - c.from.Top) / dpi;
                double x = fx + (c.to.X - fx) * p, y = fy + (c.to.Y - fy) * p, w = fw + (c.to.Width - fw) * p, h = fh + (c.to.Height - fh) * p;
                var pr = new DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = 0x1 | 0x4 | 0x8 | 0x10,
                    rcDestination = new RECT { Left = (int)(x * dpi), Top = (int)(y * dpi), Right = (int)((x + w) * dpi), Bottom = (int)((y + h) * dpi) },
                    opacity = 255, fVisible = 1, fSourceClientAreaOnly = 0
                };
                Dwm.DwmUpdateThumbnailProperties(c.thumb, ref pr);
            }
            foreach (var c in cards) { c.frame.Opacity = p; ((UIElement)c.frame.Tag).Visibility = p < 1 ? Visibility.Hidden : Visibility.Visible; }
        }

        public void Dismiss(Action then)
        {
            if (!IsVisible || closing) return;
            closing = true; afterClose = then;
            Select(-1);
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(AnimMs)));
            animStart = DateTime.Now; animTimer.Start();
        }

        void FinishClose()
        {
            foreach (var c in cards) if (c.thumb != IntPtr.Zero) Dwm.DwmUnregisterThumbnail(c.thumb);
            cards.Clear(); canvas.Children.Clear();
            Hide();
            closing = false;
            var a = afterClose; afterClose = null;
            if (a != null)
            {
                try { a(); } catch (Exception ex) { DockWindow.Log("Görev Kontrolü: " + ex.Message); }
            }
        }
    }
}

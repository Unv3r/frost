// Diğer yarı önerisi: kenara sürükleyerek yarıya yerleştirilen bir pencereden sonra boş kalan yarıda
// açık pencerelerin canlı önizlemeleri çıkar; birine tıklayınca o pencere boş yarıya yerleşir.
// Esc, panelin dışına tıklamak ya da başka bir pencereye geçmek paneli kapatır.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Frost
{
    public class SnapAssist : Window
    {
        const int MaxCards = 12;
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static SnapAssist inst;

        class Card { public WinInfo w; public IntPtr thumb; public Border card, holder; public double tw, th, aspect = 1.6; public bool minimized; }

        readonly DockWindow dock;
        readonly DragSnap snap;
        readonly List<Card> cards = new List<Card>();
        readonly Border frame;
        readonly TextBlock head;
        readonly WrapPanel wrap;
        IntPtr hwnd, placedWin;
        double dpi = 1;
        DragSnap.Zone zone;
        RECT zoneRect;
        bool closing, wasActive;
        DateTime shownAt;
        readonly DispatcherTimer watch;
        Brush fg, fg2, hoverBg, accent, minBg;

        SnapAssist(DockWindow d, DragSnap s)
        {
            dock = d; snap = s;
            Title = "Frost Diğer Yarı";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = true;
            Left = -20000; Top = -20000; Width = 10; Height = 10;
            head = new TextBlock { FontSize = 15, FontFamily = UiFont, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
            wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18) };
            sp.Children.Add(head); sp.Children.Add(wrap);
            frame = new Border { Child = sp, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
            var root = new Grid { Background = Brushes.Transparent };
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
            root.Children.Add(frame);
            Content = root;
            SourceInitialized += (o, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80);   // araç penceresi: Alt+Tab'da görünmez
                var src = HwndSource.FromHwnd(hwnd);
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                MB.PrepareGlass(src, false);
                int round = 2; MB.DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            };
            KeyDown += (o, e) => { if (e.Key == Key.Escape) Dismiss(); };
            Deactivated += (o, e) => Dismiss();
            MouseLeftButtonUp += (o, e) => { if (!e.Handled) Dismiss(); };   // boş alana tıklayınca kapanır
            // Frost öne geçemezse de kapanabilsin: panelin dışına tıklanınca ya da başka pencereye geçilince
            watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            watch.Tick += (o, e) =>
            {
                if (!IsVisible) { watch.Stop(); return; }
                IntPtr f = N.GetForegroundWindow();
                if (f == hwnd) { wasActive = true; return; }
                if (wasActive || (DateTime.Now - shownAt).TotalMilliseconds > 1500 && f != placedWin) { Dismiss(); return; }
                if ((N.GetAsyncKeyState(0x01) & 0x8000) != 0 && !IsMouseOver) Dismiss();
            };
            new WindowInteropHelper(this).EnsureHandle();
        }

        static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        public static bool IsOpen { get { return inst != null && inst.IsVisible; } }

        // placed: az önce yerleşen pencere; z ve r: boş kalan yarı (görünür kenarlarla, fiziksel piksel)
        public static bool Offer(DockWindow d, DragSnap s, IntPtr placed, DragSnap.Zone z, RECT r)
        {
            List<WinInfo> wins;
            try { wins = WinScan.Scan(d.SelfPid).Where(w => w.h != placed && Resizable(w.h)).Take(MaxCards).ToList(); } catch { return false; }
            if (wins.Count == 0) return false;
            if (inst == null) inst = new SnapAssist(d, s);
            inst.Present(placed, z, r, wins);
            return true;
        }

        static bool Resizable(IntPtr h) { return (N.GetWindowLong(h, -16) & 0x00040000) != 0; }   // WS_THICKFRAME

        void Present(IntPtr placed, DragSnap.Zone z, RECT r, List<WinInfo> wins)
        {
            Clear();
            placedWin = placed; zone = z; zoneRect = r; closing = false;
            bool dark = dock.IsDark;
            fg = B(dark ? "#FFF2F2F2" : "#FF1D1D1F");
            fg2 = B(dark ? "#B3FFFFFF" : "#99000000");
            hoverBg = B(dark ? "#26FFFFFF" : "#17000000");
            accent = B(Accent.Hex(dark));
            minBg = B(dark ? "#1AFFFFFF" : "#10000000");
            frame.BorderBrush = B(dark ? "#33FFFFFF" : "#99FFFFFF");
            head.Foreground = fg;
            head.Text = L.T("Bu yarıya hangi pencere gelsin?", "Which window goes in this half?");
            MB.ApplyAcrylic(hwnd, dark, dark ? unchecked((int)0x9A232020) : unchecked((int)0x7AF7F5F5));

            // pencere boyutu ve kart ölçüsü (DIP)
            double k = 1 / dpi;
            const int inset = 6;
            Left = (r.Left + inset) * k; Top = (r.Top + inset) * k;
            Width = Math.Max(200, (r.Right - r.Left - inset * 2) * k); Height = Math.Max(200, (r.Bottom - r.Top - inset * 2) * k);
            int n = wins.Count;
            int cols = n <= 1 ? 1 : n <= 4 ? 2 : n <= 9 ? 3 : 4;
            int rows = (n + cols - 1) / cols;
            double availW = Width - 36, availH = Height - 36 - 40;
            double cw = Math.Min(300, availW / cols - 28);
            double th = Math.Min(cw / 1.6, availH / rows - 16 - 6 - 30);
            th = Math.Max(60, th); cw = Math.Max(110, Math.Min(cw, th * 1.9));

            foreach (var w in wins)
            {
                var c = new Card { w = w, minimized = N.IsIconic(w.h), th = th, tw = cw };
                if (!c.minimized && Dwm.DwmRegisterThumbnail(hwnd, w.h, out c.thumb) == 0)
                {
                    SIZE s;
                    if (Dwm.DwmQueryThumbnailSourceSize(c.thumb, out s) == 0 && s.cx > 0 && s.cy > 0) c.aspect = (double)s.cx / s.cy;
                }
                else c.thumb = IntPtr.Zero;
                Build(c);
                cards.Add(c);
                wrap.Children.Add(c.card);
            }
            wrap.MaxWidth = cols * (cw + 16 + 6 + 4) + 2;   // iç boşluk + dış boşluk + kenarlık

            frame.Opacity = 0;
            if (!IsVisible) Show();
            N.SetWindowPos(hwnd, IntPtr.Zero, r.Left + inset, r.Top + inset, r.Right - r.Left - inset * 2, r.Bottom - r.Top - inset * 2, 0x0040);
            DockWindow.ForceForeground(hwnd);
            UpdateLayout();
            shownAt = DateTime.Now; wasActive = false; watch.Start();
            frame.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PlaceThumbs));
        }

        void Build(Card c)
        {
            c.holder = new Border { Width = c.tw, Height = c.th, CornerRadius = new CornerRadius(6), Background = (c.minimized || c.thumb == IntPtr.Zero) ? minBg : Brushes.Transparent };
            var icon = IconOf(c.w);
            if ((c.minimized || c.thumb == IntPtr.Zero) && icon != null)
                c.holder.Child = new Image { Source = icon, Width = 48, Height = 48, Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var title = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), MaxWidth = c.tw };
            if (icon != null) title.Children.Add(new Image { Source = icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(c.w.title) ? DockWindow.AppDisplayName(c.w) : c.w.title, Foreground = c.minimized ? fg2 : fg, FontSize = 12, FontFamily = UiFont,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = c.tw - 22, VerticalAlignment = VerticalAlignment.Center
            });
            var sp = new StackPanel();
            sp.Children.Add(c.holder); sp.Children.Add(title);
            c.card = new Border { Child = sp, Padding = new Thickness(8), Margin = new Thickness(3), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            c.card.MouseEnter += (o, e) => { c.card.Background = hoverBg; c.card.BorderBrush = accent; };
            c.card.MouseLeave += (o, e) => { c.card.Background = Brushes.Transparent; c.card.BorderBrush = Brushes.Transparent; };
            c.card.MouseLeftButtonUp += (o, e) => { e.Handled = true; Choose(c.w.h); };
        }

        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        static ImageSource IconOf(WinInfo w)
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

        void Choose(IntPtr h)
        {
            var z = zone; var r = zoneRect;
            Dismiss();
            if (!N.IsWindow(h)) return;
            if (N.IsIconic(h)) N.ShowWindow(h, 9);
            snap.Apply(h, z, r, false);
            DockWindow.ForceForeground(h);
        }

        public static void Close2() { if (inst != null) inst.Dismiss(); }

        void Dismiss()
        {
            if (closing || !IsVisible) return;
            closing = true;
            watch.Stop();
            Clear();
            Hide();
        }

        void Clear()
        {
            foreach (var c in cards) if (c.thumb != IntPtr.Zero) { Dwm.DwmUnregisterThumbnail(c.thumb); c.thumb = IntPtr.Zero; }
            cards.Clear();
            wrap.Children.Clear();
        }
    }
}

// Frost ortak paneli: buzlu cam zeminli, yuvarlak köşeli, odak alabilen açılır pencere.
// Spotlight, Kontrol Merkezi, pano geçmişi gibi pencereler bundan türer.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Frost
{
    public class FrostPanel : Window
    {
        protected static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI");
        protected static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        protected readonly DockWindow dock;
        protected IntPtr hwnd;
        protected readonly Border frame;
        protected bool dark;
        protected Brush fg, fg2, hover, accent, line, field;
        public bool CloseOnDeactivate = true;
        DateTime shownAt;

        // Menü çubuğundan ya da Dock'tan açılmış (ShowAt ile) ve şu an açık paneller. Otomatik gizlenen çubuklar
        // bunlardan biri açıkken çekilmez: panelin içine tıklamak çubuğu gizlemez, aynı düğmeyle kapatılabilir.
        static readonly System.Collections.Generic.HashSet<FrostPanel> anchored = new System.Collections.Generic.HashSet<FrostPanel>();
        static bool AnyOpen(Func<FrostPanel, bool> where)
        {
            foreach (var p in anchored) if (p.IsVisible && !p.hiding && where(p)) return true;
            return false;
        }
        public static bool OpenNearTop { get { return AnyOpen(p => p.Top - p.dock.ScreenAt(p.Left + 1, p.Top + 1).Top < 80); } }
        public static bool OpenNearBottom { get { return AnyOpen(p => p.Top + p.ActualHeight > p.dock.DockScreen.Bottom - 220); } }

        public FrostPanel(DockWindow d, string title)
        {
            dock = d;
            Title = title;
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Left = -10000; Top = -10000;
            frame = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12) };
            var root = new Grid { Background = Brushes.Transparent };
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            root.Children.Add(frame);
            Content = root;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80);   // araç penceresi: Alt+Tab'da görünmez
                var src = HwndSource.FromHwnd(hwnd);
                MB.PrepareGlass(src, false);
                int round = 2; MB.DwmSetWindowAttribute(hwnd, 33, ref round, 4);   // DWMWCP_ROUND
                ApplyGlass();
            };
            Deactivated += (s, e) => { if (CloseOnDeactivate && IsVisible && (DateTime.Now - shownAt).TotalMilliseconds > 250) HidePanel(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; HidePanel(); } };
            IsVisibleChanged += (s, e) => { if (!IsVisible) anchored.Remove(this); };
            new WindowInteropHelper(this).EnsureHandle();
            Theme();
        }

        protected static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        protected void Theme()
        {
            dark = dock.IsDark;
            fg = B(dark ? "#FFF5F5F7" : "#FF1D1D1F");
            fg2 = B(dark ? "#A6F5F5F7" : "#8C1D1D1F");
            hover = B(dark ? "#1FFFFFFF" : "#14000000");
            accent = B(Accent.Hex(dark));
            line = B(dark ? "#26FFFFFF" : "#1F000000");
            field = B(dark ? "#1AFFFFFF" : "#0F000000");
            frame.BorderBrush = B(dark ? "#33FFFFFF" : "#80FFFFFF");
            ApplyGlass();
        }

        void ApplyGlass()
        {
            if (hwnd != IntPtr.Zero) MB.ApplyAcrylic(hwnd, dark, dark ? unchecked((int)0xC8202022) : unchecked((int)0xA8F4F4F6));
        }

        protected TextBlock T(string text, double size, Brush brush, FontWeight weight)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, FontFamily = UiFont, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        }

        protected TextBlock Glyph(string g, double size, Brush brush)
        {
            return new TextBlock { Text = g, FontFamily = IconFont, FontSize = size, Foreground = brush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        // Ekranda verilen noktaya (WPF birimi) yerleştirip öne getirir; ekran dışına taşmaz
        public void ShowAt(double x, double y)
        {
            Theme();
            OnBeforeShow();
            if (!IsVisible) { Left = -10000; Top = -10000; Show(); }
            UpdateLayout();
            var scr = dock.ScreenAt(x + 1, y + 1);   // verilen noktanın ekranında kal
            Left = Math.Max(scr.Left + 8, Math.Min(scr.Right - ActualWidth - 8, x));
            Top = Math.Max(scr.Top + 8, Math.Min(scr.Bottom - ActualHeight - 8, y));
            shownAt = DateTime.Now;
            anchored.Add(this);
            DockWindow.ForceForeground(hwnd);
            Activate();
            hiding = false;
            if (Motion)
            {
                // menü çubuğundan açılanlar üst kenardan, ortadakiler biraz yukarıdan büyür
                origin = new Point(0.5, Top - scr.Top < 80 ? 0 : 0.3);
                Animate(true, null);
            }
            else frame.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
            OnShown();
        }

        public virtual void HidePanel() { HideThen(null); }

        // Kapanış animasyonundan sonra gizler; ardından then çalışır
        protected void HideThen(Action then)
        {
            if (!IsVisible || !Motion) { if (IsVisible) Hide(); OnHidden(); if (then != null) then(); return; }
            if (hiding) return;
            hiding = true;
            Animate(false, () => { if (!hiding) return; hiding = false; Hide(); OnHidden(); if (then != null) then(); });
        }

        // ---------------------------------------------------------- yumuşak açılış / kapanış
        // Pencere bölgesi (region) içerikle birlikte büyür, böylece buzlu cam zemin de büyüyormuş gibi görünür.
        // Açılışta hafif yaylanma (sönümlü salınım), kapanışta kısa bir küçülerek solma.
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
        public static bool MotionEnabled = true;
        bool Motion { get { return MotionEnabled && SystemParameters.ClientAreaAnimation && hwnd != IntPtr.Zero; } }
        bool hiding;
        Point origin = new Point(0.5, 0);
        EventHandler motionTick;
        readonly ScaleTransform motionScale = new ScaleTransform(1, 1);

        void Animate(bool show, Action done)
        {
            if (motionTick != null) { CompositionTarget.Rendering -= motionTick; motionTick = null; }
            frame.BeginAnimation(OpacityProperty, null);
            frame.RenderTransform = motionScale;
            frame.RenderTransformOrigin = origin;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double dur = show ? 380 : 130, s0 = show ? 0.9 : 1, s1 = show ? 1 : 0.95;
            var ps = PresentationSource.FromVisual(this);
            double dpi = ps != null && ps.CompositionTarget != null ? ps.CompositionTarget.TransformToDevice.M11 : 1;
            Action<double> apply = p =>
            {
                double s, o;
                if (show) { s = s0 + (s1 - s0) * (1 - Math.Exp(-7 * p) * Math.Cos(9 * p)); o = Math.Min(1, p * 4); }
                else { double e = p * p; s = s0 + (s1 - s0) * e; o = 1 - e; }
                motionScale.ScaleX = motionScale.ScaleY = s;
                frame.Opacity = o;
                double w = ActualWidth * dpi, h = ActualHeight * dpi;
                if (s >= 1 || w <= 0) { SetWindowRgn(hwnd, IntPtr.Zero, true); return; }
                double ox = w * origin.X, oy = h * origin.Y;
                int r = (int)(24 * dpi * s);
                SetWindowRgn(hwnd, CreateRoundRectRgn((int)(ox - ox * s), (int)(oy - oy * s), (int)(ox + (w - ox) * s) + 1, (int)(oy + (h - oy) * s) + 1, r, r), true);
            };
            apply(0);
            motionTick = (s, e) =>
            {
                double p = Math.Min(1, sw.Elapsed.TotalMilliseconds / dur);
                apply(p);
                if (p >= 1)
                {
                    CompositionTarget.Rendering -= motionTick; motionTick = null;
                    motionScale.ScaleX = motionScale.ScaleY = 1;
                    if (show) { frame.Opacity = 1; SetWindowRgn(hwnd, IntPtr.Zero, true); }
                    if (done != null) done();
                    if (!show) { frame.Opacity = 1; SetWindowRgn(hwnd, IntPtr.Zero, false); }
                }
            };
            CompositionTarget.Rendering += motionTick;
        }
        public bool IsOpen { get { return IsVisible && !hiding; } }
        public void Toggle(double x, double y) { if (IsOpen) HidePanel(); else ShowAt(x, y); }

        protected virtual void OnBeforeShow() { }
        protected virtual void OnShown() { }
        protected virtual void OnHidden() { }

        // Ortak: üzerine gelince koyulaşan, tıklanabilir satır
        protected Border Clickable(UIElement child, Action click, double radius)
        {
            var b = new Border { Child = child, CornerRadius = new CornerRadius(radius), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            b.MouseEnter += (s, e) => b.Background = hover;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (click != null) click(); };
            return b;
        }
    }
}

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
            accent = B(dark ? "#FF0A84FF" : "#FF007AFF");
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
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            Left = Math.Max(8, Math.Min(sw - ActualWidth - 8, x));
            Top = Math.Max(8, Math.Min(sh - ActualHeight - 8, y));
            shownAt = DateTime.Now;
            DockWindow.ForceForeground(hwnd);
            Activate();
            frame.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
            OnShown();
        }

        public virtual void HidePanel() { if (IsVisible) Hide(); OnHidden(); }
        public void Toggle(double x, double y) { if (IsVisible) HidePanel(); else ShowAt(x, y); }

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

// Frost pencere önizlemeleri: Dock simgesinin üzerinde bekleyince uygulamanın pencerelerini canlı küçük resimlerle gösterir
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Frost
{
    [StructLayout(LayoutKind.Sequential)]
    public struct DWM_THUMBNAIL_PROPERTIES
    {
        public int dwFlags;
        public RECT rcDestination;
        public RECT rcSource;
        public byte opacity;
        public int fVisible;
        public int fSourceClientAreaOnly;
    }

    static class Dwm
    {
        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES p);
        [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
    }

    class PreviewCell
    {
        public WinInfo win;
        public IntPtr thumb;
        public Border cell, holder;
        public double w, h, aspect = 1.6;
        public bool minimized;
    }

    public class PreviewWindow : Window
    {
        const double ThumbH = 140;
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        readonly DockWindow dock;
        IntPtr hwnd;
        double dpi = 1;
        StackPanel row;
        Border frame;
        readonly List<PreviewCell> cells = new List<PreviewCell>();
        Brush fgBrush, hoverBg, closeBg, minBg;
        double anchorX;

        public DockEntry Current { get; private set; }

        public PreviewWindow(DockWindow d)
        {
            dock = d;
            Title = "Frost Önizleme";
            WindowStyle = WindowStyle.None; AllowsTransparency = false; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            Left = -10000; Top = -10000; Width = 10; Height = 10;
            row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
            frame = new Border { Child = row, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14) };
            var root = new Grid { Background = Brushes.Transparent };
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
            root.Children.Add(frame);
            Content = root;
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000);   // araç penceresi, odak almaz
                var src = HwndSource.FromHwnd(hwnd);
                src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x21) { handled = true; return (IntPtr)3; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                    return IntPtr.Zero;
                });
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                MB.PrepareGlass(src);
            };
            new WindowInteropHelper(this).EnsureHandle();
        }

        static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        void ApplyTheme()
        {
            bool dark = dock.IsDark;
            fgBrush = B(dark ? "#FFF2F2F2" : "#FF1D1D1F");
            hoverBg = B(dark ? "#26FFFFFF" : "#17000000");
            closeBg = B(dark ? "#40FFFFFF" : "#26000000");
            minBg = B(dark ? "#1AFFFFFF" : "#12000000");
            frame.BorderBrush = B(dark ? "#33FFFFFF" : "#99FFFFFF");
            MB.ApplyAcrylic(hwnd, dark, dark ? unchecked((int)0xA0232020) : unchecked((int)0x80F7F5F5));
        }

        // anchorXpx: simgenin ekran ortası, bottomYpx: önizlemenin alt kenarı (fiziksel piksel)
        public void ShowFor(DockEntry e, double anchorXpx, double bottomYpx)
        {
            ClearThumbs();
            row.Children.Clear();
            cells.Clear();
            Current = e;
            ApplyTheme();

            foreach (var w in e.wins.Take(8))
            {
                var c = new PreviewCell { win = w, minimized = N.IsIconic(w.h) };
                if (!c.minimized && Dwm.DwmRegisterThumbnail(hwnd, w.h, out c.thumb) == 0)
                {
                    SIZE s;
                    if (Dwm.DwmQueryThumbnailSourceSize(c.thumb, out s) == 0 && s.cx > 0 && s.cy > 0) c.aspect = (double)s.cx / s.cy;
                }
                c.h = ThumbH;
                c.w = Math.Max(110, Math.Min(280, ThumbH * c.aspect));
                BuildCell(c, e);
                cells.Add(c);
                row.Children.Add(c.cell);
            }
            if (cells.Count == 0) { HidePreview(); return; }

            // çok pencere varsa ekrana sığacak şekilde küçült
            frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double maxW = dock.DockScreen.Width * 0.92;
            if (frame.DesiredSize.Width > maxW)
            {
                double k = maxW / frame.DesiredSize.Width;
                foreach (var c in cells) { c.w *= k; c.h *= k; c.holder.Width = c.w; c.holder.Height = c.h; ((FrameworkElement)c.cell.Child).Width = c.w; }
                frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }
            anchorX = anchorXpx / dpi;
            Resize(bottomYpx / dpi);
            if (!IsVisible) Show();
            UpdateLayout();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PlaceThumbs));
        }

        // bottom: önizlemenin alt kenarı (DIP); pencere yukarı doğru büyür
        void Resize(double bottom)
        {
            frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var sz = frame.DesiredSize;
            Width = sz.Width; Height = sz.Height;
            Top = bottom - sz.Height;
            var ds = dock.DockScreen;
            Left = Math.Max(ds.Left + 6, Math.Min(ds.Right - sz.Width - 6, anchorX - sz.Width / 2));
            int r = (int)Math.Round(14 * dpi);
            IntPtr rgn = MB.CreateRoundRectRgn(0, 0, (int)Math.Round(sz.Width * dpi) + 1, (int)Math.Round(sz.Height * dpi) + 1, r * 2, r * 2);
            MB.SetWindowRgn(hwnd, rgn, true);
        }

        void BuildCell(PreviewCell c, DockEntry e)
        {
            var icon = new Image { Source = e.img.Source, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            var close = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = closeBg, Visibility = Visibility.Hidden, Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 9, Foreground = fgBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var title = new TextBlock
            {
                Text = c.win.title, Foreground = fgBrush, FontSize = 12.5, FontFamily = UiFont, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 4, 0)
            };
            var header = new DockPanel { Height = 24, LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(icon);
            header.Children.Add(close);
            header.Children.Add(title);

            c.holder = new Border { Width = c.w, Height = c.h, CornerRadius = new CornerRadius(6), Background = c.minimized ? minBg : Brushes.Transparent };
            if (c.minimized || c.thumb == IntPtr.Zero)
            {
                var sp0 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                sp0.Children.Add(new Image { Source = e.img.Source, Width = 48, Height = 48, Opacity = 0.85 });
                sp0.Children.Add(new TextBlock { Text = L.T("Küçültülmüş"), Foreground = fgBrush, Opacity = 0.7, FontSize = 12, FontFamily = UiFont, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
                c.holder.Child = sp0;
            }

            var sp = new StackPanel { Width = c.w };
            sp.Children.Add(header);
            sp.Children.Add(c.holder);
            c.cell = new Border { Child = sp, Padding = new Thickness(8), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Margin = new Thickness(2) };
            c.cell.MouseEnter += (s, ev) => { c.cell.Background = hoverBg; close.Visibility = Visibility.Visible; };
            c.cell.MouseLeave += (s, ev) => { c.cell.Background = Brushes.Transparent; close.Visibility = Visibility.Hidden; };
            c.cell.MouseLeftButtonUp += (s, ev) =>
            {
                ev.Handled = true;
                IntPtr h = c.win.h;
                HidePreview();
                DockWindow.ForceForeground(h);
            };
            close.MouseLeftButtonUp += (s, ev) =>
            {
                ev.Handled = true;
                N.PostMessage(c.win.h, 0x10, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
                RemoveCell(c);
            };
        }

        void RemoveCell(PreviewCell c)
        {
            if (c.thumb != IntPtr.Zero) { Dwm.DwmUnregisterThumbnail(c.thumb); c.thumb = IntPtr.Zero; }
            cells.Remove(c);
            row.Children.Remove(c.cell);
            if (cells.Count == 0) { HidePreview(); return; }
            Resize(Top + Height);
            UpdateLayout();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PlaceThumbs));
        }

        // canlı küçük resimleri, yer tutucu kutuların tam üstüne, en-boy oranını koruyarak yerleştir
        void PlaceThumbs()
        {
            if (!IsVisible) return;
            foreach (var c in cells)
            {
                if (c.thumb == IntPtr.Zero) continue;
                Point p;
                try { p = c.holder.TransformToAncestor(this).Transform(new Point(0, 0)); } catch { continue; }
                double w = c.w, h = c.h;
                if (w / h > c.aspect) w = h * c.aspect; else h = w / c.aspect;
                double x = p.X + (c.w - w) / 2, y = p.Y + (c.h - h) / 2;
                var pr = new DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = 0x1 | 0x4 | 0x8 | 0x10,   // hedef dikdörtgen, opaklık, görünürlük, sadece istemci alanı ayarı
                    rcDestination = new RECT { Left = (int)Math.Round(x * dpi), Top = (int)Math.Round(y * dpi), Right = (int)Math.Round((x + w) * dpi), Bottom = (int)Math.Round((y + h) * dpi) },
                    opacity = 255, fVisible = 1, fSourceClientAreaOnly = 0
                };
                Dwm.DwmUpdateThumbnailProperties(c.thumb, ref pr);
            }
        }

        void ClearThumbs()
        {
            foreach (var c in cells)
                if (c.thumb != IntPtr.Zero) { Dwm.DwmUnregisterThumbnail(c.thumb); c.thumb = IntPtr.Zero; }
        }

        public void HidePreview()
        {
            ClearThumbs();
            cells.Clear();
            row.Children.Clear();
            Current = null;
            if (IsVisible) Hide();
        }

        public bool CursorInside()
        {
            if (!IsVisible || hwnd == IntPtr.Zero) return false;
            POINT p; N.GetCursorPos(out p);
            RECT r; N.GetWindowRect(hwnd, out r);
            return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        }
    }
}

// Frost sağ alt köşe: bekleyince masaüstü önizlemesi (Windows'un kendi "göz at" efekti),
// tıklayınca macOS tarzı "Masaüstünü Göster" (pencereler ekran kenarlarına kayar, tekrar tıklayınca geri gelir)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Frost
{
    public class CornerWindow : Window
    {
        [DllImport("dwmapi.dll", EntryPoint = "#113")]
        static extern int DwmpActivateLivePreview(int peekOn, IntPtr hPeekWindow, IntPtr hTopmostWindow, int peekType, IntPtr reserved);

        const double Size = 6;        // köşedeki görünmez yakalama alanı (Windows'taki "masaüstünü göster" şeridi gibi)
        const int PeekDelayMs = 500;
        const int Strip = 34;          // kenara kayan pencerelerden görünür kalan şerit (px)

        readonly DockWindow dock;
        IntPtr hwnd;
        double dpi = 1;
        readonly DispatcherTimer timer;
        DateTime inSince = DateTime.MinValue;
        bool peeking;
        PeekOverlay overlay;

        // Masaüstünü Göster durumu: kaydırılan pencereler ve asıl konumları
        readonly Dictionary<IntPtr, RECT> spread = new Dictionary<IntPtr, RECT>();
        readonly Dictionary<IntPtr, RECT> targets = new Dictionary<IntPtr, RECT>();
        readonly List<IntPtr> minimized = new List<IntPtr>();   // kaydırılamayan (büyütülmüş/tam ekran) pencereler küçültülür
        public bool DesktopShown { get { return spread.Count > 0 || minimized.Count > 0; } }

        public CornerWindow(DockWindow d)
        {
            dock = d;
            Title = "Frost Köşe";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; ShowInTaskbar = false; Topmost = true;
            ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));   // görünmez ama tıklanabilir
            Width = Size; Height = Size;
            Reposition();
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000);
                var src = HwndSource.FromHwnd(hwnd);
                src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x21) { handled = true; return (IntPtr)3; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                    return IntPtr.Zero;
                });
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            };
            MouseLeftButtonUp += (s, e) => { e.Handled = true; OnClick(); };
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        public void Reposition()
        {
            Left = SystemParameters.PrimaryScreenWidth - Size;
            Top = SystemParameters.PrimaryScreenHeight - Size;
        }

        // Diğer en-üst pencerelerin (Dock, menü çubuğu) altında kalmasın
        public void BringToTop()
        {
            if (hwnd != IntPtr.Zero) N.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        // ---------------------------------------------------------- sol alt köşe: ekranı kilitle
        int LockDelayMs { get { return Math.Max(1000, Math.Min(5000, dock.Config.cornerLockDelayMs)); } }
        LockHint lockHint;
        DateTime lockSince = DateTime.MinValue;
        bool lockArmed = true;   // kilitledikten sonra fare köşeden bir kez çıkmalı

        void TickLock(POINT p, int sh, bool button)
        {
            bool inCorner = N.OnPrimary(p) && p.X <= 2 && p.Y >= sh - 3 && N.Free(-1, p.Y) && N.Free(p.X, sh);   // yalnız gerçek dış köşe
            if (!inCorner) lockArmed = true;
            if (!dock.Config.cornerLock || dock.FullscreenActive || !lockArmed || button || !inCorner) { ResetLock(); return; }
            if (lockHint == null) lockHint = new LockHint();
            if (lockSince == DateTime.MinValue) { lockSince = DateTime.Now; lockHint.Appear(dock.IsDark); }
            double prog = (DateTime.Now - lockSince).TotalMilliseconds / LockDelayMs;
            lockHint.SetProgress(prog);
            if (prog >= 1)
            {
                ResetLock();
                lockArmed = false;
                try { MB.LockWorkStation(); } catch (Exception ex) { DockWindow.Log("Ekran kilitlenemedi: " + ex.Message); }
            }
        }

        // ---------------------------------------------------------- etkin köşeler: fare köşede kısa süre durunca işlev çalışır
        int cornerIn = -1; DateTime cornerSince; bool cornerFired;

        void TickCorners(POINT p, int sw, int sh, bool button, string bl)
        {
            int which = -1;
            // köşe yalnızca ana ekranın dış köşesiyse sayılır: ötesinde başka ekran varsa fare oradan geçip gider
            if (!N.OnPrimary(p)) which = -1;
            else if (p.X <= 1 && p.Y <= 1 && N.Free(-1, p.Y) && N.Free(p.X, -1)) which = 0;
            else if (p.X >= sw - 2 && p.Y <= 1 && N.Free(sw, p.Y) && N.Free(p.X, -1)) which = 1;
            else if (p.X <= 1 && p.Y >= sh - 2 && N.Free(-1, p.Y) && N.Free(p.X, sh)) which = 2;
            if (which != cornerIn) { cornerIn = which; cornerSince = DateTime.Now; cornerFired = false; return; }
            if (which >= 0 && button) cornerFired = true;   // pencere sürüklenip köşede bırakılınca köşe eylemi çalışmasın
            if (which < 0 || cornerFired || dock.FullscreenActive) return;
            string act = which == 0 ? (dock.Config.cornerTL ?? "none") : which == 1 ? (dock.Config.cornerTR ?? "none") : bl;
            if (act == "none" || act == "lock") return;
            if ((DateTime.Now - cornerSince).TotalMilliseconds < 250) return;
            cornerFired = true;
            dock.RunCornerAction(act);
        }

        void ResetLock()
        {
            lockSince = DateTime.MinValue;
            if (lockHint != null) lockHint.Vanish();
        }

        // ---------------------------------------------------------- önizleme
        void Tick()
        {
            POINT p;
            if (!N.GetCursorPos(out p)) return;   // güvenli masaüstü (UAC, kilit): fare konumu yok, köşeler bekler
            int sw = (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpi), sh = (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpi);
            bool button = (N.GetAsyncKeyState(0x01) & 0x8000) != 0;
            string bl = dock.Config.cornerBL ?? (dock.Config.cornerLock ? "lock" : "none");
            if (bl == "lock") TickLock(p, sh, button); else ResetLock();
            TickCorners(p, sw, sh, button, bl);
            if (!dock.Config.cornerPeek || DesktopShown) { if (peeking) Peek(false); inSince = DateTime.MinValue; return; }
            bool inCorner = N.OnPrimary(p) && p.X >= sw - 3 && p.Y >= sh - 3 && N.Free(sw, p.Y) && N.Free(p.X, sh);
            if (testHold) return;
            if (inCorner && !button)
            {
                if (inSince == DateTime.MinValue) inSince = DateTime.Now;
                else if (!peeking && (DateTime.Now - inSince).TotalMilliseconds >= PeekDelayMs) Peek(true);
            }
            else
            {
                inSince = DateTime.MinValue;
                if (peeking) Peek(false);
            }
        }

        bool testHold;   // test: fare köşede olmasa da önizleme açık kalsın
        public void TestPeek(bool on) { testHold = on; Peek(on); }

        void Peek(bool on)
        {
            peeking = on;
            try
            {
                // Windows'un önizlemesi (DwmpActivateLivePreview) Frost pencerelerini de gizliyor; kendi katmanımız onları üstte tutar
                if (overlay == null) overlay = new PeekOverlay(dock);
                if (on) { dock.SetPeekReveal(true); overlay.Begin(); }
                else { overlay.End(); dock.SetPeekReveal(false); }
            }
            catch (Exception ex) { DockWindow.Log("Masaüstü önizlemesi çalışmadı: " + ex.Message); }
        }

        // ---------------------------------------------------------- Masaüstünü Göster
        void OnClick()
        {
            if (!dock.Config.cornerShowDesktop) return;
            if (peeking) Peek(false);
            inSince = DateTime.MinValue;
            ToggleDesktop();
        }

        public void ToggleDesktop()
        {
            if (DesktopShown) RestoreDesktop(); else ShowDesktop();
        }

        void ShowDesktop()
        {
            // o an öndeki pencere: geri dönünce yine önde olsun; odak başka yere geçene kadar "geri getir" kuralını tetiklemesin
            fgAtSpread = N.GetForegroundWindow();
            List<WinInfo> wins;
            try { wins = WinScan.Scan(dock.SelfPid); } catch { return; }
            foreach (var w in wins)
            {
                IntPtr h = w.h;
                if (N.IsIconic(h) || !N.IsWindowVisible(h)) continue;
                RECT r;
                if (!N.GetWindowRect(h, out r)) continue;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi)) continue;
                RECT m = mi.rcMonitor;
                // büyütülmüş ya da ekranı kaplayan pencereler kaydırılamaz: küçült, sonra aynı haliyle geri aç
                bool coversScreen = r.Left <= m.Left + 2 && r.Top <= m.Top + 2 && r.Right >= m.Right - 2 && r.Bottom >= m.Bottom - 2;
                if (N.IsZoomed(h) || coversScreen) { minimized.Add(h); continue; }
                int width = r.Right - r.Left, height = r.Bottom - r.Top;
                double cx = (r.Left + r.Right) / 2.0, cy = (r.Top + r.Bottom) / 2.0;
                double mx = (m.Left + m.Right) / 2.0, my = (m.Top + m.Bottom) / 2.0;
                double nx = (cx - mx) / ((m.Right - m.Left) / 2.0), ny = (cy - my) / ((m.Bottom - m.Top) / 2.0);
                var to = r;
                if (Math.Abs(nx) >= Math.Abs(ny))
                {
                    // sağa ya da sola kay; kenarda ince bir şerit kalsın
                    int left = nx >= 0 ? m.Right - Strip : m.Left + Strip - width;
                    to = new RECT { Left = left, Top = r.Top, Right = left + width, Bottom = r.Bottom };
                }
                else
                {
                    int top = ny >= 0 ? m.Bottom - Strip : m.Top + Strip - height;
                    to = new RECT { Left = r.Left, Top = top, Right = r.Right, Bottom = top + height };
                }
                spread[h] = r;
                targets[h] = to;
                MenuBarWindow.AnimateWindow(h, r, to);
            }
            // arkadan öne doğru küçült: geri açarken sıra korunur
            for (int i = minimized.Count - 1; i >= 0; i--) N.ShowWindow(minimized[i], 7);   // SW_SHOWMINNOACTIVE
            if (!DesktopShown) return;
            // kaymayı reddeden pencereler (konumunu zorla koruyan uygulamalar) de küçültülsün
            var check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            check.Tick += (s, e) =>
            {
                check.Stop();
                foreach (var kv in targets.ToList())
                {
                    RECT now;
                    if (!spread.ContainsKey(kv.Key) || !N.GetWindowRect(kv.Key, out now)) continue;
                    if (Math.Abs(now.Left - kv.Value.Left) > 20 || Math.Abs(now.Top - kv.Value.Top) > 20)
                    {
                        spread.Remove(kv.Key);
                        minimized.Insert(0, kv.Key);
                        N.ShowWindow(kv.Key, 7);
                    }
                }
                targets.Clear();
            };
            check.Start();
            armed = false;
            // odağı masaüstüne vermeyi dene: kenardaki bir pencereye tıklanınca (öne gelince) hepsi geri döner
            IntPtr desk = N.FindWindow("Progman", null);
            if (desk != IntPtr.Zero) DockWindow.ForceForeground(desk);
        }

        IntPtr fgAtSpread;
        bool armed;

        public void RestoreDesktop()
        {
            foreach (var kv in spread.ToList())
            {
                RECT cur;
                if (!N.IsWindow(kv.Key) || !N.GetWindowRect(kv.Key, out cur)) continue;
                MenuBarWindow.AnimateWindow(kv.Key, cur, kv.Value);
            }
            // küçültülenleri arkadan öne doğru eski hallerine (büyütülmüş olarak) aç
            for (int i = minimized.Count - 1; i >= 0; i--)
                if (N.IsWindow(minimized[i]) && N.IsIconic(minimized[i])) N.ShowWindow(minimized[i], 4);   // SW_SHOWNOACTIVATE
            spread.Clear();
            targets.Clear();
            minimized.Clear();
            if (fgAtSpread != IntPtr.Zero && N.IsWindow(fgAtSpread)) DockWindow.ForceForeground(fgAtSpread);
        }

        // Dock her 400 ms'de bir çağırır: kenara kaymış bir pencere öne geldiyse hepsini geri getir
        public void Watch(IntPtr fg)
        {
            if (!DesktopShown || fg == IntPtr.Zero) return;
            if (!armed) { if (fg != fgAtSpread) armed = true; else return; }   // odak bir kez başka yere geçmeli
            if (spread.ContainsKey(fg) || (minimized.Contains(fg) && !N.IsIconic(fg))) { fgAtSpread = fg; RestoreDesktop(); }
        }

        public void Shutdown()
        {
            timer.Stop();
            if (lockHint != null) lockHint.Close();
            if (peeking) Peek(false);
            RestoreDesktop();
            Close();
        }
    }

    // Sol alt köşede beliren kilit simgesi; etrafındaki halka dolunca ekran kilitlenir
    public class LockHint : Window
    {
        const double D = 52, Stroke = 3.5;
        readonly System.Windows.Shapes.Ellipse disc, ring;
        readonly System.Windows.Controls.TextBlock glyph;
        readonly double dashLen;
        bool shown;

        public LockHint()
        {
            Title = "Frost Kilit";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            Width = D + 20; Height = D + 20;
            Left = 14; Top = SystemParameters.PrimaryScreenHeight - Height - 14;
            disc = new System.Windows.Shapes.Ellipse { Width = D, Height = D };
            ring = new System.Windows.Shapes.Ellipse
            {
                Width = D, Height = D, StrokeThickness = Stroke, Stroke = new SolidColorBrush(Color.FromRgb(10, 132, 255)),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-90),   // halka tepeden başlasın
                StrokeDashCap = PenLineCap.Round
            };
            dashLen = Math.PI * (D - Stroke) / Stroke;   // kesik çizgi uzunluğu kalınlık cinsinden
            glyph = new System.Windows.Controls.TextBlock
            {
                Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 20,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var g = new System.Windows.Controls.Grid
            {
                Width = D, Height = D, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Direction = 270, Opacity = 0.35 }
            };
            g.Children.Add(disc); g.Children.Add(ring); g.Children.Add(glyph);
            Content = g;
            Opacity = 0;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(h, -20, N.GetWindowLong(h, -20) | 0x80 | 0x08000000 | 0x20);   // odak almaz, tıklamalar içinden geçer
            };
        }

        public void Appear(bool dark)
        {
            disc.Fill = new SolidColorBrush(dark ? Color.FromArgb(235, 36, 36, 38) : Color.FromArgb(240, 246, 246, 248));
            glyph.Foreground = new SolidColorBrush(dark ? Color.FromRgb(242, 242, 247) : Color.FromRgb(29, 29, 31));
            SetProgress(0);
            Top = SystemParameters.PrimaryScreenHeight - Height - 14;
            if (!IsVisible) Show();
            shown = true;
            BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        }

        public void SetProgress(double p)
        {
            p = Math.Max(0, Math.Min(1, p));
            ring.StrokeDashArray = new DoubleCollection { p * dashLen, dashLen + 2 };
        }

        public void Vanish()
        {
            if (!shown) return;
            shown = false;
            var a = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
            a.Completed += (s, e) => { if (!shown) Hide(); };
            BeginAnimation(OpacityProperty, a);
        }
    }
}

namespace Frost
{
    // Frost'un kendi masaüstü önizlemesi: Windows'un önizlemesi Frost pencerelerini de gizlediği için
    // uygulamaların üstüne masaüstünün canlı görüntüsünü (DWM küçük resmi) koyar, Dock / menü çubuğu /
    // yığınlar / araç takımları bu katmanın üstüne çıkar. Hiçbir uygulama penceresine dokunulmaz.
    public class PeekOverlay : Window
    {
        [StructLayout(LayoutKind.Sequential)] struct RECTI { public int l, t, r, b; public RECTI(int a, int b2, int c, int d) { l = a; t = b2; r = c; b = d; } }
        [StructLayout(LayoutKind.Sequential)] struct THUMBPROPS { public int dwFlags; public RECTI rcDestination, rcSource; public byte opacity; public int fVisible, fSourceClientAreaOnly; }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref THUMBPROPS p);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

        public static bool Raising;   // yığınlar / araç takımları en alta kendini sabitlemesin
        readonly DockWindow dock;
        IntPtr hwnd, thumb;
        readonly List<IntPtr> lowered = new List<IntPtr>();   // önizleme bitince yeniden masaüstü katmanına inecekler
        DispatcherTimer fade;
        int alpha;
        bool active;

        public PeekOverlay(DockWindow d)
        {
            dock = d;
            Title = "Frost Önizleme";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
            Background = Brushes.Black;
            try
            {
                // DWM küçük resmi alınamazsa en azından duvar kâğıdı görünsün
                string wp = DynamicWallpaper.Current();
                if (!string.IsNullOrEmpty(wp) && System.IO.File.Exists(wp))
                {
                    var bi = new System.Windows.Media.Imaging.BitmapImage();
                    bi.BeginInit(); bi.UriSource = new Uri(wp); bi.DecodePixelWidth = 1920; bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.EndInit();
                    Background = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
                }
            }
            catch { }
            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                // araç penceresi, odak almaz, tıklamalar geçer, katmanlı (saydamlıkla belirsin)
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000 | 0x20 | 0x80000);
                SetLayeredWindowAttributes(hwnd, 0, 0, 2);
                int on = 1; MB.DwmSetWindowAttribute(hwnd, 12, ref on, 4);
                HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x21) { handled = true; return (IntPtr)3; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                    return IntPtr.Zero;
                });
            };
            fade = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            fade.Tick += (s, e) => Step();
        }

        public bool Active { get { return active; } }

        public void Begin()
        {
            if (active) return;
            active = true;
            var src = PresentationSource.FromVisual(dock);
            double dpi = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
            Left = 0; Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight;
            alpha = 0;
            if (hwnd == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle();
            SetLayeredWindowAttributes(hwnd, 0, 0, 2);
            Show();
            int w = (int)Math.Round(Width * dpi), h = (int)Math.Round(Height * dpi);
            IntPtr desk = N.FindWindow("Progman", null);
            if (thumb == IntPtr.Zero && desk != IntPtr.Zero && DwmRegisterThumbnail(hwnd, desk, out thumb) == 0)
            {
                var p = new THUMBPROPS { dwFlags = 0x1 | 0x4 | 0x8 | 0x10, rcDestination = new RECTI(0, 0, w, h), opacity = 255, fVisible = 1, fSourceClientAreaOnly = 0 };
                DwmUpdateThumbnailProperties(thumb, ref p);
            }
            RaiseOwn();
            fade.Start();
        }

        public void End()
        {
            if (!active) return;
            active = false;
            fade.Start();
        }

        void Step()
        {
            alpha = active ? Math.Min(255, alpha + 40) : Math.Max(0, alpha - 50);
            SetLayeredWindowAttributes(hwnd, 0, (byte)alpha, 2);
            if (active && alpha >= 255) fade.Stop();
            if (!active && alpha <= 0)
            {
                fade.Stop();
                if (thumb != IntPtr.Zero) { DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; }
                Hide();
                foreach (var h in lowered)
                {
                    N.SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // HWND_NOTOPMOST
                    N.SetWindowPos(h, new IntPtr(1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);    // HWND_BOTTOM
                }
                lowered.Clear();
                Raising = false;
            }
        }

        // Frost'un görünür pencerelerini (z-sırası korunarak) önizleme katmanının üstüne çıkarır
        void RaiseOwn()
        {
            var own = new List<IntPtr>();
            N.EnumWindows((h, l) =>
            {
                if (h == hwnd || !IsWindowVisible(h)) return true;
                uint pid; N.GetWindowThreadProcessId(h, out pid);
                if (pid == dock.SelfPid) own.Add(h);
                return true;
            }, IntPtr.Zero);
            Raising = true;
            lowered.Clear();
            own.Reverse();   // alttan üste doğru: her biri bir öncekinin üstüne gelir
            foreach (var h in own)
            {
                if ((N.GetWindowLong(h, -20) & 0x8) == 0) lowered.Add(h);   // WS_EX_TOPMOST değildi
                N.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
        }
    }
}

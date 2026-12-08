// Frost ses/parlaklık göstergesi: ses tuşlarına basınca ya da ses/parlaklık başka yerden değişince
// sağ üstte kısa süre görünen küçük cam kart. Açıkken ses tuşlarını Frost karşılar (Windows'un kendi
// göstergesi çıkmaz): %5 adım, Shift ile %1. Fare üzerine gelince hemen kaybolur.
using System;
using System.Management;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Frost
{
    public class SystemHud : FrostPanel
    {
        const double TrackW = 214;
        static SystemHud inst;
        static DockWindow owner;
        static DispatcherTimer poll;
        static double lastLevel = -2; static bool lastMuted;
        static ManagementEventWatcher brWatch;

        readonly TextBlock title, pct, icon;
        readonly Border fill;
        readonly DispatcherTimer life;
        bool fading;

        SystemHud(DockWindow d) : base(d, "Frost Gösterge")
        {
            Width = 268; SizeToContent = SizeToContent.Height;
            CloseOnDeactivate = false; ShowActivated = false;
            SourceInitialized += (s, e) => N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x08000000);   // WS_EX_NOACTIVATE
            var sp = new StackPanel { Margin = new Thickness(14, 10, 14, 13) };
            var head = new Grid();
            title = T("", 13, fg, FontWeights.SemiBold);
            pct = T("", 12, fg2, FontWeights.Normal); pct.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(title); head.Children.Add(pct);
            sp.Children.Add(head);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            icon = Glyph("", 15, fg); icon.Width = 20; icon.HorizontalAlignment = HorizontalAlignment.Left;
            row.Children.Add(icon);
            var track = new Grid { Width = TrackW, Height = 6, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = field });
            fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            track.Children.Add(fill);
            row.Children.Add(track);
            sp.Children.Add(row);
            frame.Child = sp;
            life = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
            life.Tick += (s, e) => FadeOut(200);
            MouseEnter += (s, e) => FadeOut(90);   // pencerenin kapat düğmesi gibi alttakileri kapatmasın
        }

        void Present(string head, string glyph, double level, string pctText)
        {
            Theme();
            title.Foreground = fg; icon.Foreground = fg; pct.Foreground = fg2; fill.Background = fg;
            title.Text = head; icon.Text = glyph; pct.Text = pctText;
            double w = Math.Round(TrackW * Math.Max(0, Math.Min(1, level)));
            bool wasShown = IsVisible && !fading;
            fading = false;
            if (!IsVisible)
            {
                Left = -10000; Top = -10000; Show(); UpdateLayout();
            }
            var ps = owner != null ? owner.PointerScreen : new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            Left = ps.Right - ActualWidth - 10;
            Top = ps.Top + 40;
            if (wasShown) fill.BeginAnimation(WidthProperty, new DoubleAnimation(w, TimeSpan.FromMilliseconds(110)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else
            {
                fill.BeginAnimation(WidthProperty, null); fill.Width = w;
                var tr = new TranslateTransform(0, -8);
                frame.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                frame.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
            }
            life.Stop(); life.Start();
        }

        void FadeOut(int ms)
        {
            life.Stop();
            if (!IsVisible || fading) return;
            fading = true;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(ms));
            a.Completed += (s, e) => { if (fading) { fading = false; Hide(); } };
            frame.BeginAnimation(OpacityProperty, a);
        }

        public override void HidePanel() { FadeOut(90); }

        static SystemHud Get()
        {
            if (inst == null && owner != null) inst = new SystemHud(owner);
            return inst;
        }

        static bool Enabled { get { return owner != null && owner.Config.systemHud; } }

        public static void ShowVolume(double level, bool muted)
        {
            var h = Get(); if (h == null || level < 0) return;
            int p = (int)Math.Round(level * 100);
            string g = muted || p == 0 ? "" : p < 34 ? "" : p < 67 ? "" : "";
            h.Present(L.T("Ses", "Sound"), g, muted ? 0 : level, muted ? L.T("Sessiz", "Muted") : p + "%");
            lastLevel = level; lastMuted = muted;
        }

        public static void ShowBrightness(int p)
        {
            var h = Get(); if (h == null || p < 0) return;
            h.Present(L.T("Parlaklık", "Brightness"), "", p / 100.0, p + "%");
        }

        // Ses tuşu (0xAD sessiz, 0xAE kıs, 0xAF aç); klavye kancasından çağrılır
        public static void VolumeKey(int vk, bool fine)
        {
            double l = Audio.Level; if (l < 0) return;
            if (vk == 0xAD) Audio.ToggleMute();
            else
            {
                double step = fine ? 0.01 : 0.05;
                l = Math.Round(l / step) * step + (vk == 0xAF ? step : -step);
                l = Math.Max(0, Math.Min(1, l));
                Audio.SetLevel(l);
            }
            ShowVolume(Audio.Level, Audio.Muted);
        }

        public static void Start(DockWindow d)
        {
            owner = d;
            if (poll == null)
            {
                // ses başka yerden değişirse (kulaklık düğmeleri, başka bir uygulama) de göster
                poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                poll.Tick += (s, e) =>
                {
                    if (!Enabled) { lastLevel = -2; return; }
                    double l = Audio.Level; bool m = Audio.Muted;
                    if (l < 0) return;
                    bool changed = lastLevel > -2 && (Math.Abs(l - lastLevel) > 0.004 || m != lastMuted);
                    lastLevel = l; lastMuted = m;
                    if (changed && (DateTime.Now - Audio.LastOwnSet).TotalMilliseconds > 700) ShowVolume(l, m);
                };
                poll.Start();
            }
            if (brWatch == null)
            {
                try
                {
                    brWatch = new ManagementEventWatcher(new ManagementScope("root\\WMI"), new EventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
                    brWatch.EventArrived += (s, e) =>
                    {
                        int b;
                        try { b = Convert.ToInt32(e.NewEvent["Brightness"]); } catch { return; }
                        d.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (Enabled && (DateTime.Now - Brightness.LastOwnSet).TotalMilliseconds > 1000) ShowBrightness(b);
                        }));
                    };
                    brWatch.Start();
                }
                catch (Exception ex) { brWatch = null; DockWindow.Log("Parlaklık izlenemiyor (harici ekran olabilir): " + ex.Message); }
            }
        }
    }
}

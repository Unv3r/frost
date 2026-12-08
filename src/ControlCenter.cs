// Frost Kontrol Merkezi: Wi-Fi, Bluetooth, koyu mod, odak zamanlayıcısı, parlaklık, ses ve çalan medya tek panelde.
using System;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Frost
{
    // Varsayılan ses aygıtının seviyesi (Core Audio)
    public static class Audio
    {
        static IAudioEndpointVolume vol;
        static DateTime at = DateTime.MinValue;

        static IAudioEndpointVolume Get()
        {
            if (vol != null && (DateTime.Now - at).TotalSeconds < 20) return vol;
            vol = null;
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
            IMMDevice dev;
            if (en.GetDefaultAudioEndpoint(0, 1, out dev) == 0 && dev != null)
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID; object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) == 0) vol = (IAudioEndpointVolume)o;
            }
            at = DateTime.Now;
            return vol;
        }

        public static double Level { get { try { float l; var v = Get(); if (v == null) return -1; v.GetMasterVolumeLevelScalar(out l); return l; } catch { vol = null; return -1; } } }
        public static bool Muted { get { try { bool m; var v = Get(); if (v == null) return false; v.GetMute(out m); return m; } catch { return false; } } }
        public static DateTime LastOwnSet;   // Frost'un kendi değiştirdiği (gösterge çıkmasın)
        public static void SetLevel(double l)
        {
            LastOwnSet = DateTime.Now;
            try { var v = Get(); if (v == null) return; Guid g = Guid.Empty; v.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, l)), ref g); if (l > 0.005) v.SetMute(false, ref g); }
            catch { vol = null; }
        }
        public static void ToggleMute() { LastOwnSet = DateTime.Now; try { var v = Get(); if (v == null) return; Guid g = Guid.Empty; v.SetMute(!Muted, ref g); } catch { vol = null; } }
    }

    // Dahili ekran parlaklığı (WMI). Harici monitörlerde desteklenmez; o zaman kaydırıcı gizlenir.
    public static class Brightness
    {
        public static int Read()
        {
            try
            {
                using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                    foreach (ManagementObject o in s.Get()) return System.Convert.ToInt32(o["CurrentBrightness"]);
            }
            catch { }
            return -1;
        }

        public static DateTime LastOwnSet;
        public static void Set(int v)
        {
            LastOwnSet = DateTime.Now;
            try
            {
                using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    foreach (ManagementObject o in s.Get()) o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)Math.Max(0, Math.Min(100, v)) });
            }
            catch (Exception ex) { DockWindow.Log("Parlaklık ayarlanamadı: " + ex.Message); }
        }
    }

    // Wi-Fi / Bluetooth radyoları (WinRT Windows.Devices.Radios)
    public static class Radios
    {
#if NOMEDIA
        public static Task<bool?> State(bool bt) { return Task.FromResult<bool?>(null); }
        public static Task<bool> Set(bool bt, bool on) { return Task.FromResult(false); }
        public static string Ssid() { return null; }
#else
        static async Task<Windows.Devices.Radios.Radio> Find(bool bt)
        {
            var list = await Windows.Devices.Radios.Radio.GetRadiosAsync().AsTask();
            var kind = bt ? Windows.Devices.Radios.RadioKind.Bluetooth : Windows.Devices.Radios.RadioKind.WiFi;
            return list.FirstOrDefault(r => r.Kind == kind);
        }

        public static async Task<bool?> State(bool bt)
        {
            try { var r = await Find(bt); if (r == null) return null; return r.State == Windows.Devices.Radios.RadioState.On; }
            catch { return null; }
        }

        public static async Task<bool> Set(bool bt, bool on)
        {
            try
            {
                await Windows.Devices.Radios.Radio.RequestAccessAsync().AsTask();
                var r = await Find(bt); if (r == null) return false;
                var res = await r.SetStateAsync(on ? Windows.Devices.Radios.RadioState.On : Windows.Devices.Radios.RadioState.Off).AsTask();
                return res == Windows.Devices.Radios.RadioAccessStatus.Allowed;
            }
            catch (Exception ex) { DockWindow.Log("Radyo değiştirilemedi: " + ex.Message); return false; }
        }

        public static string Ssid()
        {
            try
            {
                var p = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
                if (p == null) return null;
                if (p.IsWlanConnectionProfile && p.WlanConnectionProfileDetails != null) return p.WlanConnectionProfileDetails.GetConnectedSsid();
                return p.ProfileName;
            }
            catch { return null; }
        }
#endif
    }

    public static class SystemTheme
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, string l, int flags, int timeout, out IntPtr res);

        public static bool IsLight
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k == null || System.Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) != 0; } catch { return true; } }
        }

        public static void SetLight(bool light)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    k.SetValue("AppsUseLightTheme", light ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("SystemUsesLightTheme", light ? 1 : 0, RegistryValueKind.DWord);
                }
                IntPtr r;
                ThreadPool.QueueUserWorkItem(_ => SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 1000, out r));
            }
            catch (Exception ex) { DockWindow.Log("Tema değiştirilemedi: " + ex.Message); }
        }
    }

    public class ControlCenterWindow : FrostPanel
    {
        const double W = 340;
        readonly StackPanel body;
        readonly DispatcherTimer timer;
        string mediaKey;
        int brightness = -2;   // -2: henüz okunmadı, -1: desteklenmiyor

        // güncellenen parçalar
        Border wifiDot, btDot, darkDot, focusDot;
        TextBlock wifiSub, btSub, focusSub, mediaTitle, mediaArtist, playGlyph;
        Image mediaArt; Border mediaBox, mediaArtBox;
        FrostSlider volSlider, brSlider;
        FrameworkElement brRow;
        StackPanel mixer;
        bool mixerAll;
        int ticks;

        public ControlCenterWindow(DockWindow d) : base(d, "Frost Kontrol Merkezi")
        {
            Width = W; SizeToContent = SizeToContent.Height;
            body = new StackPanel { Margin = new Thickness(12) };
            frame.Child = body;
            frame.CornerRadius = new CornerRadius(16);
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => Update(false);
        }

        public void Toggle()
        {
            if (IsOpen) { HidePanel(); return; }
            var ps = dock.PointerScreen; ShowAt(ps.Right - W - 10, ps.Top + 36);
        }

        protected override void OnBeforeShow() { Build(); Update(true); }
        protected override void OnShown() { timer.Start(); }
        protected override void OnHidden() { timer.Stop(); }

        // ---------------------------------------------------------- yapı
        Border Card(UIElement child, Thickness margin)
        {
            return new Border { Child = child, CornerRadius = new CornerRadius(12), Background = field, BorderBrush = line, BorderThickness = new Thickness(0.5), Padding = new Thickness(10), Margin = margin };
        }

        Border Dot(string glyph)
        {
            return new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Child = Glyph(glyph, 14, fg) };
        }

        void SetDot(Border b, bool? on)
        {
            b.Background = on == true ? accent : (dark ? B("#33FFFFFF") : B("#1A000000"));
            ((TextBlock)b.Child).Foreground = on == true ? Brushes.White : fg;
            b.Opacity = on == null ? 0.5 : 1;
        }

        UIElement ToggleRow(Border dot, string title, out TextBlock sub, Action click, Action rightClick)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(dot);
            var tx = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(T(title, 13, fg, FontWeights.SemiBold));
            sub = T("", 11.5, fg2, FontWeights.Normal);
            tx.Children.Add(sub);
            Grid.SetColumn(tx, 1); g.Children.Add(tx);
            var b = Clickable(g, click, 8);
            if (rightClick != null) b.MouseRightButtonUp += (s, e) => { e.Handled = true; rightClick(); };
            return b;
        }

        void Build()
        {
            body.Children.Clear();
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // sol: ağ kartı
            var net = new StackPanel();
            wifiDot = Dot(""); btDot = Dot("");
            net.Children.Add(ToggleRow(wifiDot, "Wi-Fi", out wifiSub, () => ToggleRadio(false), () => Run("ms-availablenetworks:")));
            net.Children.Add(ToggleRow(btDot, "Bluetooth", out btSub, () => ToggleRadio(true), () => Run("ms-settings:bluetooth")));
            var netRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            net.Children.Add(Clickable(T(L.T("Ağ ayarları…", "Network settings…"), 11.5, fg2, FontWeights.Normal), () => Run("ms-settings:network"), 6));
            var netCard = Card(net, new Thickness(0, 0, 5, 0));
            top.Children.Add(netCard);

            // sağ: koyu mod ve odak
            var right = new StackPanel();
            TextBlock darkSub;
            darkDot = Dot(""); focusDot = Dot("");
            right.Children.Add(Card(ToggleRow(darkDot, L.T("Koyu Mod", "Dark Mode"), out darkSub, ToggleDark, () => Run("ms-settings:colors")), new Thickness(5, 0, 0, 5)));
            darkSub.Text = SystemTheme.IsLight ? L.T("Kapalı", "Off") : L.T("Açık", "On");
            right.Children.Add(Card(ToggleRow(focusDot, L.T("Odak", "Focus"), out focusSub, FocusClick, null), new Thickness(5, 5, 0, 0)));
            Grid.SetColumn(right, 1); top.Children.Add(right);
            body.Children.Add(top);

            // parlaklık ve ses
            var sliders = new StackPanel();
            var brPanel = new StackPanel();
            brPanel.Children.Add(T(L.T("Ekran", "Display"), 13, fg, FontWeights.SemiBold));
            brSlider = new FrostSlider("", fg, dark);
            brSlider.Changed += v => { int b = (int)Math.Round(v * 100); ThreadPool.QueueUserWorkItem(_ => Brightness.Set(b)); };
            brPanel.Children.Add(brSlider);
            brRow = brPanel;
            brRow.Visibility = brightness == -1 ? Visibility.Collapsed : Visibility.Visible;
            sliders.Children.Add(brPanel);
            var vp = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            vp.Children.Add(T(L.T("Ses", "Sound"), 13, fg, FontWeights.SemiBold));
            volSlider = new FrostSlider("", fg, dark);
            volSlider.Changed += v => Audio.SetLevel(v);
            volSlider.IconClick += () => { Audio.ToggleMute(); Update(false); };
            vp.Children.Add(volSlider);
            mixer = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            vp.Children.Add(mixer);
            sliders.Children.Add(vp);
            body.Children.Add(Card(sliders, new Thickness(0, 10, 0, 0)));

            // medya
            var mg = new Grid();
            mg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mediaArt = new Image { Stretch = Stretch.UniformToFill };
            mediaArtBox = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(7), Background = dark ? B("#33FFFFFF") : B("#1A000000"), Child = Glyph("", 18, fg2), ClipToBounds = true };
            mg.Children.Add(mediaArtBox);
            var mt = new StackPanel { Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            mediaTitle = T(L.T("Çalan bir şey yok", "Not playing"), 13, fg, FontWeights.SemiBold);
            mediaArtist = T("", 11.5, fg2, FontWeights.Normal);
            mt.Children.Add(mediaTitle); mt.Children.Add(mediaArtist);
            Grid.SetColumn(mt, 1); mg.Children.Add(mt);
            var ctl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            playGlyph = Glyph("", 16, fg);
            ctl.Children.Add(Clickable(Pad(Glyph("", 14, fg)), () => Media(-1), 6));
            ctl.Children.Add(Clickable(Pad(playGlyph), () => Media(0), 6));
            ctl.Children.Add(Clickable(Pad(Glyph("", 14, fg)), () => Media(1), 6));
            Grid.SetColumn(ctl, 2); mg.Children.Add(ctl);
            mediaBox = Card(mg, new Thickness(0, 10, 0, 0));
            body.Children.Add(mediaBox);

            // kısayol düğmeleri
            var bottom = new UniformGrid4();
            bottom.Add(Shortcut("", L.T("Ekran Görüntüsü", "Screenshot"), () => { HidePanel(); dock.StartScreenshot("menu"); }));
            bottom.Add(Shortcut("", L.T("Pano", "Clipboard"), () => { HidePanel(); dock.ShowClipboard(); }));
            bottom.Add(Shortcut("", L.T("Görev Kontrolü", "Mission Control"), () => { HidePanel(); dock.ToggleMissionControl(); }));
            bottom.Add(Shortcut("", L.T("Ayarlar", "Settings"), () => { HidePanel(); dock.OpenSettings(); }));
            body.Children.Add(bottom.Panel);
        }

        static UIElement Pad(UIElement e) { return new Border { Child = e, Padding = new Thickness(7, 6, 7, 6), Background = Brushes.Transparent }; }

        UIElement Shortcut(string glyph, string tip, Action a)
        {
            var b = new Border { Height = 48, CornerRadius = new CornerRadius(12), Background = field, BorderBrush = line, BorderThickness = new Thickness(0.5), Child = Glyph(glyph, 17, fg), ToolTip = tip, Cursor = Cursors.Hand, Margin = new Thickness(3, 10, 3, 0) };
            b.MouseEnter += (s, e) => b.Background = hover;
            b.MouseLeave += (s, e) => b.Background = field;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; a(); };
            return b;
        }

        // ---------------------------------------------------------- durum
        async void Update(bool full)
        {
            try
            {
                double lv = Audio.Level; bool muted = Audio.Muted;
                if (!volSlider.Dragging && lv >= 0) volSlider.Value = muted ? 0 : lv;
                volSlider.Icon = muted || lv < 0.01 ? "" : lv < 0.34 ? "" : lv < 0.67 ? "" : "";
                SetDot(darkDot, !SystemTheme.IsLight);
                var ft = dock.FocusClock;
                SetDot(focusDot, ft != null && ft.Running);
                focusSub.Text = ft != null && ft.Running ? ft.Remaining : L.T("Zamanlayıcı", "Timer");
                if (full || ++ticks % 3 == 0) FillMixer();
                if (full)
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        int b = Brightness.Read();
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            brightness = b;
                            brRow.Visibility = b < 0 ? Visibility.Collapsed : Visibility.Visible;
                            if (b >= 0) brSlider.Value = b / 100.0;
                        }));
                    });
                    var w = await Radios.State(false);
                    var bt = await Radios.State(true);
                    SetDot(wifiDot, w); SetDot(btDot, bt);
                    string ssid = Radios.Ssid();
                    wifiSub.Text = w == false ? L.T("Kapalı", "Off") : !string.IsNullOrEmpty(ssid) ? ssid : w == true ? L.T("Bağlı değil", "Not connected") : L.T("Ayarlar", "Settings");
                    btSub.Text = bt == null ? L.T("Ayarlar", "Settings") : bt == true ? L.T("Açık", "On") : L.T("Kapalı", "Off");
                }
                var m = await MediaInfo.Read(mediaKey);
                if (m == null)
                {
                    mediaTitle.Text = L.T("Çalan bir şey yok", "Not playing"); mediaArtist.Text = "";
                    playGlyph.Text = ""; mediaKey = null; mediaArtBox.Child = Glyph("", 18, fg2);
                }
                else
                {
                    mediaTitle.Text = m.title; mediaArtist.Text = string.IsNullOrEmpty(m.artist) ? m.source : m.artist + " · " + m.source;
                    playGlyph.Text = m.playing ? "" : "";
                    if (m.key != mediaKey) { mediaKey = m.key; if (m.art != null) { mediaArt.Source = m.art; mediaArtBox.Child = mediaArt; } else mediaArtBox.Child = Glyph("", 18, fg2); }
                }
            }
            catch (Exception ex) { DockWindow.Log("Kontrol Merkezi: " + ex.Message); }
        }

        // Uygulama başına ses: çalanlar her zaman, diğerleri "Tüm uygulamalar" ile
        void FillMixer()
        {
            if (mixer == null) return;
            if (!dock.Config.appVolumes) { mixer.Visibility = Visibility.Collapsed; return; }
            if (Mouse.LeftButton == MouseButtonState.Pressed && mixer.IsMouseOver) return;   // sürüklerken yeniden kurma
            var list = AppVolumes.List();
            mixer.Children.Clear();
            var shown = list.Where(a => mixerAll || a.active).ToList();
            foreach (var a in shown)
            {
                var app = a;
                var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                FrameworkElement ic = app.icon != null ? (FrameworkElement)new Image { Source = app.icon, Width = 18, Height = 18 } : Glyph(app.system ? "" : "", 13, fg2);
                ic.HorizontalAlignment = HorizontalAlignment.Left; ic.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(ic);
                var nm = T(app.name, 12, fg, FontWeights.Normal); nm.Margin = new Thickness(0, 0, 6, 0); nm.ToolTip = app.name;
                Grid.SetColumn(nm, 1); g.Children.Add(nm);
                var sl = new FrostSlider(app.muted ? "" : "", fg, dark) { Height = 20, Margin = new Thickness(0) };
                sl.Value = app.muted ? 0 : app.level;
                sl.Changed += v => { app.SetLevel(v); sl.Icon = v < 0.01 ? "" : ""; };
                sl.IconClick += () => { app.ToggleMute(); sl.Value = app.muted ? 0 : app.level; sl.Icon = app.muted ? "" : ""; };
                Grid.SetColumn(sl, 2); g.Children.Add(sl);
                mixer.Children.Add(g);
            }
            int others = list.Count - list.Count(a => a.active);
            if (others > 0 || mixerAll)
            {
                var more = Clickable(new Border { Padding = new Thickness(4, 3, 4, 3), Child = T(mixerAll ? L.T("Sadece çalanlar", "Only playing") : string.Format(L.T("Tüm uygulamalar ({0})", "All apps ({0})"), list.Count), 11.5, fg2, FontWeights.Normal) },
                    () => { mixerAll = !mixerAll; FillMixer(); }, 6);
                more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 4, 0, 0);
                mixer.Children.Add(more);
            }
            mixer.Visibility = mixer.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        async void ToggleRadio(bool bt)
        {
            var st = await Radios.State(bt);
            if (st == null) { Run(bt ? "ms-settings:bluetooth" : "ms-availablenetworks:"); return; }
            if (!await Radios.Set(bt, st != true)) { Run(bt ? "ms-settings:bluetooth" : "ms-availablenetworks:"); return; }
            await Task.Delay(400);
            Update(true);
        }

        void ToggleDark()
        {
            SystemTheme.SetLight(!SystemTheme.IsLight);
            Update(false);
        }

        void FocusClick()
        {
            var ft = dock.FocusClock; if (ft == null) return;
            if (ft.Running) ft.Stop(); else ft.Start(dock.Config.focusMinutes > 0 ? dock.Config.focusMinutes : 25);
            Update(false);
        }

        async void Media(int which) { await MediaInfo.Command(which); await Task.Delay(250); Update(false); }

        void Run(string uri)
        {
            HidePanel();
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
        }
    }

    // 4 eşit sütunlu satır
    public class UniformGrid4
    {
        public readonly Grid Panel = new Grid();
        int n;
        public UniformGrid4() { for (int i = 0; i < 4; i++) Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
        public void Add(UIElement e) { Grid.SetColumn(e, n++); Panel.Children.Add(e); }
    }

    // macOS tarzı kalın kaydırıcı: solda simge, beyaz dolgu
    public class FrostSlider : Grid
    {
        readonly Border track, fill;
        readonly TextBlock icon;
        double value;
        public bool Dragging;
        public event Action<double> Changed;
        public event Action IconClick;

        public FrostSlider(string glyph, Brush fg, bool dark)
        {
            Height = 26; Margin = new Thickness(0, 6, 0, 0); Cursor = Cursors.Hand;
            track = new Border { CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0)), ClipToBounds = true };
            fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(dark ? Color.FromArgb(235, 245, 245, 247) : Color.FromRgb(255, 255, 255)), CornerRadius = new CornerRadius(13) };
            track.Child = fill;
            Children.Add(track);
            icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(110, 110, 115)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            Children.Add(icon);
            SizeChanged += (s, e) => Layout();
            MouseLeftButtonDown += (s, e) =>
            {
                if (e.GetPosition(this).X < 28 && IconClick != null) { IconClick(); e.Handled = true; return; }
                Dragging = true; CaptureMouse(); Drag(e.GetPosition(this).X); e.Handled = true;
            };
            MouseMove += (s, e) => { if (Dragging) Drag(e.GetPosition(this).X); };
            MouseLeftButtonUp += (s, e) => { if (Dragging) { Dragging = false; ReleaseMouseCapture(); } e.Handled = true; };
            MouseWheel += (s, e) => { Value = (Math.Round(value * 20) + (e.Delta > 0 ? 1 : -1)) / 20.0; if (Changed != null) Changed(value); e.Handled = true; };
        }

        void Drag(double x)
        {
            double before = value;
            Value = Math.Round((x - 6) / Math.Max(1, ActualWidth - 12) * 20) / 20.0;   // %5'lik adımlar
            if (value != before && Changed != null) Changed(value);
        }

        public double Value { get { return value; } set { this.value = Math.Max(0, Math.Min(1, value)); Layout(); } }
        public string Icon { set { icon.Text = value; } }

        void Layout()
        {
            double w = ActualWidth;
            if (w <= 0) return;
            fill.Width = Math.Max(26, 26 + (w - 26) * value);
        }
    }
}

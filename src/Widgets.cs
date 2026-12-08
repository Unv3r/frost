// Frost masaüstü widget'ları: saat ve takvim, hava durumu, sistem durumu, medya kontrolü, notlar.
// Masaüstü katmanında durur; sağ alt köşe önizlemesinde net görünür; Ctrl+Alt+W ile pencerelerin önüne gelir.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Frost
{
    public class DesktopWidgets : Window
    {
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] struct FILETIME { public uint lo, hi; public ulong V { get { return ((ulong)hi << 32) | lo; } } }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
        [StructLayout(LayoutKind.Sequential)] class MEMSTAT { public uint len = 64, load; public ulong total, avail, pageTotal, pageAvail, virtTotal, virtAvail, extAvail; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MEMSTAT m);

        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static CultureInfo Tr { get { return L.Culture; } }
        const double W = 330;

        readonly DockWindow dock;
        IntPtr hwnd;
        bool front;
        readonly StackPanel column;
        readonly ScrollViewer scroller;
        readonly DispatcherTimer secTimer, sysTimer, mediaTimer, weatherTimer, noteSave;
        Brush fg, fg2, cardBg, cardLine, accent, track;
        bool dark;

        public DesktopWidgets(DockWindow d)
        {
            dock = d;
            Title = "Frost Widget'lar";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = false; ResizeMode = ResizeMode.NoResize; ShowActivated = false;
            column = new StackPanel { Width = W - 8 };
            scroller = new ScrollViewer { Content = column, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Padding = new Thickness(4, 4, 4, 12) };
            Content = scroller;
            TextOptions.SetTextFormattingMode(column, TextFormattingMode.Ideal);
            Reposition();

            SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(this).Handle;
                N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x80);   // araç penceresi: Alt+Tab'da görünmez
                int on = 1;
                MB.DwmSetWindowAttribute(hwnd, 12, ref on, 4);                    // DWMWA_EXCLUDED_FROM_PEEK: köşe önizlemesinde net kalsın
                HwndSource.FromHwnd(hwnd).AddHook(WndProc);
            };
            Loaded += (s, e) => SendToBottom();
            Deactivated += (s, e) => { if (front) ExitFront(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && front) { ExitFront(); e.Handled = true; } };

            secTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            secTimer.Tick += (s, e) =>
            {
                // pencereler widget'ların üstünü tamamen örtüyorsa hiçbir şeyi güncelleme; görününce hemen tazele
                bool was = covered;
                covered = !front && Occlusion.Covered(hwnd, ColumnRect());
                if (covered) return;
                if (was) { TickSystem(); TickPower(false); TickMedia(); }
                TickClock();
            };
            sysTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            sysTimer.Tick += (s, e) => { if (covered) return; TickSystem(); TickPower(false); };
            Reminders.Changed += OnRemindersChanged;
            mediaTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            mediaTimer.Tick += (s, e) => { if (!covered) TickMedia(); };
            weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            weatherTimer.Tick += (s, e) => LoadWeather();
            noteSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            noteSave.Tick += (s, e) => { noteSave.Stop(); SaveNotes(); };
        }

        DockConfig Cfg { get { return dock.Config; } }
        bool covered;
        public bool Covered { get { return covered; } }
        public string ClockShown { get { return clockText == null ? "-" : clockText.Text; } }

        // widget sütununun ekrandaki yeri (fiziksel piksel)
        RECT ColumnRect()
        {
            var r = new RECT();
            try
            {
                if (column == null || !column.IsVisible || column.ActualHeight < 1) return r;
                var tl = column.PointToScreen(new Point(0, 0));
                var br = column.PointToScreen(new Point(column.ActualWidth, column.ActualHeight));
                r.Left = (int)tl.X; r.Top = (int)tl.Y; r.Right = (int)br.X; r.Bottom = (int)br.Y;
            }
            catch { }
            return r;
        }

        // ---------------------------------------------------------- pencere katmanı
        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x46 && !front && !PeekOverlay.Raising)   // WM_WINDOWPOSCHANGING: tıklansa da (not yazarken) masaüstü katmanında kal
            {
                var wp = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
                wp.hwndInsertAfter = new IntPtr(1);
                wp.flags &= ~0x0004u;
                Marshal.StructureToPtr(wp, l, false);
            }
            return IntPtr.Zero;
        }

        void SendToBottom() { if (hwnd != IntPtr.Zero && !front) N.SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }

        // Yığınların karşı tarafında dur
        bool OnLeft { get { return Cfg.desktopStacks && "right".Equals(Cfg.stacksSide); } }

        public void Reposition()
        {
            Width = W;
            Left = OnLeft ? 16 : SystemParameters.PrimaryScreenWidth - W - 16;
            Top = 30 + 14;
            Height = Math.Max(240, SystemParameters.PrimaryScreenHeight - Top - 110);
        }

        public void ToggleFront() { if (front) ExitFront(); else EnterFront(); }

        void EnterFront()
        {
            if (!IsVisible) return;
            front = true;
            N.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002);   // HWND_TOPMOST
            DockWindow.ForceForeground(hwnd);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var tt = new TranslateTransform(OnLeft ? -24 : 24, 0);
            column.RenderTransform = tt;
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            column.BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(200)));
        }

        void ExitFront()
        {
            front = false;
            N.SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // HWND_NOTOPMOST
            SendToBottom();
        }

        // ---------------------------------------------------------- açma / kapama
        public void Start()
        {
            Rebuild();
            Show();
            SendToBottom();
            secTimer.Start(); sysTimer.Start(); mediaTimer.Start(); weatherTimer.Start();
        }

        public void Shutdown()
        {
            secTimer.Stop(); sysTimer.Stop(); mediaTimer.Stop(); weatherTimer.Stop();
            if (noteSave.IsEnabled) { noteSave.Stop(); SaveNotes(); }
            Reminders.Changed -= OnRemindersChanged;
            Close();
        }

        public void ApplyTheme() { Rebuild(); }

        // Test: widget sütununu koyu bir zemin üzerine çizip PNG olarak kaydeder
        public void RenderTest(string path)
        {
            try
            {
                int w = (int)Math.Ceiling(column.ActualWidth) + 20, h = (int)Math.Ceiling(column.ActualHeight) + 20;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x2A, 0x5C)), null, new Rect(0, 0, w, h));
                    dc.DrawRectangle(new VisualBrush(column), null, new Rect(10, 10, column.ActualWidth, column.ActualHeight));
                }
                var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = File.Create(path)) enc.Save(fs);
            }
            catch (Exception ex) { DockWindow.Log("Widget testi: " + ex.Message); }
        }

        public void Rebuild()
        {
            dark = dock.IsDark;
            fg = B(dark ? "#FFF5F5F7" : "#FF1D1D1F");
            fg2 = B(dark ? "#A6F5F5F7" : "#991D1D1F");
            cardBg = B(dark ? "#B81E1E20" : "#E0F6F6F8");
            cardLine = B(dark ? "#22FFFFFF" : "#80FFFFFF");
            accent = B(Accent.Hex(dark));
            track = B(dark ? "#26FFFFFF" : "#1A000000");
            column.Children.Clear();
            clockText = null; weatherBox = null; sysBox = null; mediaCard = null; notesBox = null; remBox = null; powerCard = null;
            if (Cfg.widgetClock) column.Children.Add(Card(BuildClock()));
            if (Cfg.widgetWeather) column.Children.Add(Card(BuildWeather()));
            if (Cfg.widgetSystem) column.Children.Add(Card(BuildSystem()));
            if (Cfg.widgetMedia) { mediaCard = Card(BuildMedia()); mediaCard.Visibility = Visibility.Collapsed; column.Children.Add(mediaCard); lastMediaKey = null; }
            if (Cfg.widgetReminders) column.Children.Add(Card(BuildReminders()));
            if (Cfg.widgetDevices) { powerCard = Card(BuildPower()); column.Children.Add(powerCard); }
            if (Cfg.widgetNotes) column.Children.Add(Card(BuildNotes()));
            TickClock(); TickSystem(); TickMedia(); TickPower(true);
            if (Cfg.widgetWeather) { if (weather != null) ShowWeather(weather); else LoadWeather(); }
        }

        static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        Border Card(UIElement child)
        {
            return new Border
            {
                Child = child, Background = cardBg, BorderBrush = cardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20),
                Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 0, 12),
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = dark ? 0.45 : 0.18 }
            };
        }

        TextBlock T(string text, double size, Brush brush, FontWeight weight)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, FontFamily = UiFont, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        TextBlock Caption(string text) { var t = T(text.ToUpper(Tr), 11, fg2, FontWeights.SemiBold); t.Margin = new Thickness(0, 0, 0, 8); return t; }

        // ---------------------------------------------------------- saat ve takvim
        TextBlock clockText, dateText;
        UniformGrid calGrid;
        DateTime calDay;

        UIElement BuildClock()
        {
            var sp = new StackPanel();
            clockText = T("", 46, fg, FontWeights.SemiBold); clockText.Margin = new Thickness(0, -6, 0, 0);
            dateText = T("", 14, fg2, FontWeights.Medium); dateText.Margin = new Thickness(1, -2, 0, 10);
            sp.Children.Add(clockText);
            sp.Children.Add(dateText);
            calGrid = new UniformGrid { Columns = 7 };
            sp.Children.Add(calGrid);
            calDay = DateTime.MinValue;
            return sp;
        }

        void TickClock()
        {
            if (clockText == null) return;
            var now = DateTime.Now;
            clockText.Text = now.ToString("HH:mm", Tr);
            dateText.Text = now.ToString(L.T("d MMMM yyyy, dddd"), Tr);
            if (now.Date != calDay) { calDay = now.Date; FillCalendar(now.Date); }
        }

        void FillCalendar(DateTime today)
        {
            calGrid.Children.Clear();
            foreach (var d in new[] { L.T("Pt"), L.T("Sa"), L.T("Ça"), L.T("Pe"), L.T("Cu"), L.T("Ct"), L.T("Pz") })
            {
                var h = T(d, 11, fg2, FontWeights.SemiBold); h.HorizontalAlignment = HorizontalAlignment.Center; h.Margin = new Thickness(0, 0, 0, 4);
                calGrid.Children.Add(h);
            }
            var first = new DateTime(today.Year, today.Month, 1);
            int offset = ((int)first.DayOfWeek + 6) % 7;   // Pazartesi ilk gün
            for (int i = 0; i < offset; i++) calGrid.Children.Add(new Border());
            int days = DateTime.DaysInMonth(today.Year, today.Month);
            for (int d = 1; d <= days; d++)
            {
                bool isToday = d == today.Day;
                bool weekend = (offset + d - 1) % 7 >= 5;
                var t = T(d.ToString(), 12.5, isToday ? Brushes.White : (weekend ? fg2 : fg), isToday ? FontWeights.Bold : FontWeights.Normal);
                t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
                calGrid.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = isToday ? accent : Brushes.Transparent, Child = t, Margin = new Thickness(0, 1, 0, 1) });
            }
        }

        // ---------------------------------------------------------- hava durumu (Open-Meteo: ücretsiz, anahtarsız)
        StackPanel weatherBox;
        Dictionary<string, object> weather;
        bool weatherLoading;

        UIElement BuildWeather()
        {
            weatherBox = new StackPanel();
            return weatherBox;
        }

        void WeatherMessage(string msg, bool askCity)
        {
            if (weatherBox == null) return;
            weatherBox.Children.Clear();
            weatherBox.Children.Add(Caption(L.T("Hava durumu")));
            if (!string.IsNullOrEmpty(msg)) { var t = T(msg, 13, fg2, FontWeights.Normal); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 8); weatherBox.Children.Add(t); }
            if (askCity) weatherBox.Children.Add(CityBox());
        }

        FrameworkElement CityBox()
        {
            var tb = new TextBox
            {
                FontSize = 14, FontFamily = UiFont, Foreground = fg, Background = track, BorderThickness = new Thickness(0), Padding = new Thickness(10, 6, 10, 6),
                CaretBrush = fg, Text = Cfg.weatherCity ?? ""
            };
            var hint = T(L.T("Şehir yaz, Enter'a bas"), 14, fg2, FontWeights.Normal);
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(11, 6, 0, 0);
            hint.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            tb.TextChanged += (s, e) => hint.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            tb.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || tb.Text.Trim().Length == 0) return;
                e.Handled = true;
                SetCity(tb.Text.Trim());
            };
            var g = new Grid();
            g.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = track, Child = tb, ClipToBounds = true });
            g.Children.Add(hint);
            tb.Loaded += (s, e) => { if (front) tb.Focus(); };
            return g;
        }

        void SetCity(string city)
        {
            WeatherMessage(L.T("Aranıyor: ") + city + " …", false);
            Fetch("https://geocoding-api.open-meteo.com/v1/search?count=1&language=tr&format=json&name=" + Uri.EscapeDataString(city), json =>
            {
                var res = json != null && json.ContainsKey("results") ? json["results"] as System.Collections.ArrayList : null;
                if (res == null || res.Count == 0) { WeatherMessage(L.T("\"" + city + "\" bulunamadı. Başka bir yazımla dene.", "Couldn't find \"" + city + "\". Try another spelling."), true); return; }
                var r = (Dictionary<string, object>)res[0];
                Cfg.weatherCity = Convert.ToString(r["name"]);
                Cfg.weatherLat = Convert.ToDouble(r["latitude"], CultureInfo.InvariantCulture);
                Cfg.weatherLon = Convert.ToDouble(r["longitude"], CultureInfo.InvariantCulture);
                dock.SaveSettings();
                weather = null;
                LoadWeather();
            });
        }

        public void LoadWeather()
        {
            if (weatherBox == null || weatherLoading) return;
            if (string.IsNullOrEmpty(Cfg.weatherCity)) { WeatherMessage(L.T("Bulunduğun şehrin hava durumunu göstermek için şehrini yaz."), true); return; }
            if (weather == null) WeatherMessage(Cfg.weatherCity + L.T(" için hava durumu alınıyor …"), false);
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:0.####}&longitude={1:0.####}&current=temperature_2m,apparent_temperature,weather_code,is_day,wind_speed_10m,relative_humidity_2m" +
                "&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=5", Cfg.weatherLat, Cfg.weatherLon);
            weatherLoading = true;
            Fetch(url, json =>
            {
                weatherLoading = false;
                if (json == null || !json.ContainsKey("current"))
                {
                    if (weather == null) WeatherMessage(L.T("Hava durumu alınamadı (internet bağlantısını kontrol et). Birkaç dakika sonra yeniden denenecek."), false);
                    weatherTimer.Interval = TimeSpan.FromMinutes(5);
                    return;
                }
                weatherTimer.Interval = TimeSpan.FromMinutes(30);
                weather = json;
                ShowWeather(json);
            });
        }

        void Fetch(string url, Action<Dictionary<string, object>> done)
        {
            var disp = Dispatcher;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Dictionary<string, object> json = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var wc = new WebClient())
                    {
                        wc.Encoding = System.Text.Encoding.UTF8;
                        wc.Headers[HttpRequestHeader.UserAgent] = "Frost";
                        json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(wc.DownloadString(url));
                    }
                }
                catch (Exception ex) { DockWindow.Log("Hava durumu: " + ex.Message); }
                disp.BeginInvoke(new Action(() => done(json)));
            });
        }

        static double D(object o) { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }
        static System.Collections.ArrayList Arr(Dictionary<string, object> d, string k) { return (System.Collections.ArrayList)d[k]; }

        void ShowWeather(Dictionary<string, object> json)
        {
            if (weatherBox == null) return;
            try
            {
                var cur = (Dictionary<string, object>)json["current"];
                int code = (int)D(cur["weather_code"]);
                bool day = D(cur["is_day"]) > 0;
                weatherBox.Children.Clear();

                var head = new Grid();
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var left = new StackPanel();
                var city = T(Cfg.weatherCity, 15, fg, FontWeights.SemiBold);
                city.Cursor = Cursors.Hand; city.ToolTip = L.T("Şehri değiştir");
                city.MouseLeftButtonUp += (s, e) => WeatherMessage(null, true);
                left.Children.Add(city);
                var temp = T(Math.Round(D(cur["temperature_2m"])) + "°", 44, fg, FontWeights.Light); temp.Margin = new Thickness(0, -4, 0, -4);
                left.Children.Add(temp);
                left.Children.Add(T(WeatherName(code), 13.5, fg, FontWeights.Medium));
                left.Children.Add(T(string.Format(L.T("Hissedilen {0}° · Nem %{1} · Rüzgâr {2} km/s"), Math.Round(D(cur["apparent_temperature"])), Math.Round(D(cur["relative_humidity_2m"])), Math.Round(D(cur["wind_speed_10m"]))), 11.5, fg2, FontWeights.Normal));
                head.Children.Add(left);
                var big = WeatherIcon(code, day, 64); big.VerticalAlignment = VerticalAlignment.Top; big.Margin = new Thickness(0, 6, 0, 0);
                Grid.SetColumn(big, 1); head.Children.Add(big);
                weatherBox.Children.Add(head);

                // önümüzdeki saatler
                var hourly = (Dictionary<string, object>)json["hourly"];
                var times = Arr(hourly, "time"); var temps = Arr(hourly, "temperature_2m"); var codes = Arr(hourly, "weather_code"); var days = Arr(hourly, "is_day");
                var now = DateTime.Now; int start = 0;
                for (int i = 0; i < times.Count; i++)
                {
                    DateTime t;
                    if (DateTime.TryParse((string)times[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t > now.AddHours(-1)) { start = i; break; }
                }
                var hrow = new UniformGrid { Columns = 6, Margin = new Thickness(0, 12, 0, 0) };
                for (int i = start; i < Math.Min(times.Count, start + 6); i++)
                {
                    DateTime t; DateTime.TryParse((string)times[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
                    var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    var lbl = T(i == start ? L.T("Şimdi") : t.ToString("HH", Tr), 11, fg2, FontWeights.Medium); lbl.HorizontalAlignment = HorizontalAlignment.Center;
                    sp.Children.Add(lbl);
                    var ic = WeatherIcon((int)D(codes[i]), D(days[i]) > 0, 24); ic.Margin = new Thickness(0, 4, 0, 4); ic.HorizontalAlignment = HorizontalAlignment.Center;
                    sp.Children.Add(ic);
                    var tv = T(Math.Round(D(temps[i])) + "°", 12.5, fg, FontWeights.SemiBold); tv.HorizontalAlignment = HorizontalAlignment.Center;
                    sp.Children.Add(tv);
                    hrow.Children.Add(sp);
                }
                weatherBox.Children.Add(hrow);

                // günler
                var daily = (Dictionary<string, object>)json["daily"];
                var dtimes = Arr(daily, "time"); var dcodes = Arr(daily, "weather_code"); var dmax = Arr(daily, "temperature_2m_max"); var dmin = Arr(daily, "temperature_2m_min");
                double lo = double.MaxValue, hi = double.MinValue;
                for (int i = 0; i < dtimes.Count; i++) { lo = Math.Min(lo, D(dmin[i])); hi = Math.Max(hi, D(dmax[i])); }
                var dlist = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                for (int i = 0; i < dtimes.Count; i++)
                {
                    DateTime t; DateTime.TryParse((string)dtimes[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
                    var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                    var name = T(i == 0 ? L.T("Bugün") : t.ToString("ddd", Tr), 12.5, fg, FontWeights.Medium); name.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(name);
                    var ic = WeatherIcon((int)D(dcodes[i]), true, 20); ic.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(ic, 1); row.Children.Add(ic);
                    var mn = T(Math.Round(D(dmin[i])) + "°", 12.5, fg2, FontWeights.Normal); mn.HorizontalAlignment = HorizontalAlignment.Right; mn.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(mn, 2); row.Children.Add(mn);
                    // sıcaklık aralığı çubuğu
                    var bar = new Grid { Height = 5, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                    bar.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = track });
                    double span = Math.Max(1, hi - lo), a = (D(dmin[i]) - lo) / span, b = (D(dmax[i]) - lo) / span;
                    var fill = new Border { CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Background = new LinearGradientBrush(Color.FromRgb(90, 200, 250), Color.FromRgb(255, 159, 10), 0) };
                    bar.SizeChanged += (s, e) => { fill.Margin = new Thickness(a * bar.ActualWidth, 0, 0, 0); fill.Width = Math.Max(5, (b - a) * bar.ActualWidth); };
                    bar.Children.Add(fill);
                    Grid.SetColumn(bar, 3); row.Children.Add(bar);
                    var mx = T(Math.Round(D(dmax[i])) + "°", 12.5, fg, FontWeights.SemiBold); mx.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(mx, 4); row.Children.Add(mx);
                    dlist.Children.Add(row);
                }
                weatherBox.Children.Add(dlist);
            }
            catch (Exception ex) { DockWindow.Log("Hava durumu gösterilemedi: " + ex.Message); WeatherMessage("Hava durumu okunamadı.", false); }
        }

        static string WeatherName(int c)
        {
            if (c == 0) return L.T("Açık", "Clear");
            if (c == 1) return L.T("Çoğunlukla açık");
            if (c == 2) return L.T("Parçalı bulutlu");
            if (c == 3) return L.T("Kapalı");
            if (c == 45 || c == 48) return L.T("Sisli");
            if (c >= 51 && c <= 57) return L.T("Çiseliyor");
            if (c == 61) return L.T("Hafif yağmurlu");
            if (c == 63) return L.T("Yağmurlu");
            if (c == 65) return L.T("Şiddetli yağmur");
            if (c == 66 || c == 67) return L.T("Dondurucu yağmur");
            if (c >= 71 && c <= 77) return c == 75 ? L.T("Yoğun kar") : L.T("Karlı");
            if (c >= 80 && c <= 82) return L.T("Sağanak yağış");
            if (c == 85 || c == 86) return L.T("Kar sağanağı");
            if (c >= 95) return L.T("Gök gürültülü fırtına");
            return "—";
        }

        // Basit vektör hava simgeleri (renkli, temaya uyumlu)
        FrameworkElement WeatherIcon(int code, bool day, double size)
        {
            var cv = new Canvas { Width = 32, Height = 32 };
            var sun = new SolidColorBrush(Color.FromRgb(255, 196, 0));
            var moon = new SolidColorBrush(Color.FromRgb(200, 205, 230));
            var cloud = new SolidColorBrush(dark ? Color.FromRgb(225, 228, 235) : Color.FromRgb(170, 178, 192));
            var drop = new SolidColorBrush(Color.FromRgb(64, 156, 255));
            Action<double, double, double> sunAt = (x, y, r) =>
            {
                if (!day) { var m = new System.Windows.Shapes.Path { Fill = moon, Data = Geometry.Parse(string.Format(CultureInfo.InvariantCulture, "M{0},{1} A{2},{2} 0 1 0 {3},{4} A{5},{5} 0 1 1 {0},{1} Z", x, y - r, r, x + r * 0.9, y + r * 0.45, r * 0.85)) }; cv.Children.Add(m); return; }
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4;
                    cv.Children.Add(new Line { X1 = x + Math.Cos(ang) * r * 1.35, Y1 = y + Math.Sin(ang) * r * 1.35, X2 = x + Math.Cos(ang) * r * 1.75, Y2 = y + Math.Sin(ang) * r * 1.75, Stroke = sun, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                }
                var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = sun }; Canvas.SetLeft(e, x - r); Canvas.SetTop(e, y - r); cv.Children.Add(e);
            };
            Action<double> cloudAt = (dy) =>
            {
                var g = new GeometryGroup { FillRule = FillRule.Nonzero };
                g.Children.Add(new EllipseGeometry(new Point(12, 17 + dy), 6.5, 6.5));
                g.Children.Add(new EllipseGeometry(new Point(19, 14 + dy), 8, 8));
                g.Children.Add(new RectangleGeometry(new Rect(6, 17 + dy, 21, 6.5), 3.2, 3.2));
                g.Children.Add(new EllipseGeometry(new Point(24.5, 19 + dy), 4.5, 4.5));
                cv.Children.Add(new System.Windows.Shapes.Path { Data = g, Fill = cloud });
            };
            Action<Brush, bool> drops = (br, snow) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    double x = 11 + i * 5.5;
                    if (snow) { var e = new Ellipse { Width = 3.4, Height = 3.4, Fill = br }; Canvas.SetLeft(e, x - 1.7); Canvas.SetTop(e, 25.5 + (i % 2) * 2.5); cv.Children.Add(e); }
                    else cv.Children.Add(new Line { X1 = x, Y1 = 25, X2 = x - 1.8, Y2 = 30, Stroke = br, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                }
            };
            if (code <= 1) sunAt(16, 16, code == 0 ? 7 : 6.5);
            else if (code == 2) { sunAt(11, 11, 5.5); cloudAt(2); }
            else if (code == 3) cloudAt(0);
            else if (code == 45 || code == 48)
            {
                cloudAt(-4);
                for (int i = 0; i < 2; i++) cv.Children.Add(new Line { X1 = 6, Y1 = 25 + i * 4, X2 = 26, Y2 = 25 + i * 4, Stroke = cloud, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            }
            else if ((code >= 71 && code <= 77) || code == 85 || code == 86) { cloudAt(-4); drops(cloud, true); }
            else if (code >= 95)
            {
                cloudAt(-4);
                cv.Children.Add(new System.Windows.Shapes.Path { Fill = sun, Data = Geometry.Parse("M17,20 L12,27 L16,27 L14,32 L21,24 L17,24 L19,20 Z") });
            }
            else { cloudAt(-4); drops(drop, false); }
            return new Viewbox { Width = size, Height = size, Child = cv };
        }

        // ---------------------------------------------------------- sistem durumu
        StackPanel sysBox;
        class Meter { public TextBlock value; public Border fill; public Grid bar; public Polyline spark; public List<double> hist = new List<double>(); }
        Meter cpuM, ramM, diskM;
        TextBlock netText, gpuText;
        ulong lastIdle, lastKernel, lastUser;
        long lastRx = -1, lastTx = -1; DateTime lastNetAt;

        UIElement BuildSystem()
        {
            sysBox = new StackPanel();
            sysBox.Children.Add(Caption(L.T("Sistem")));
            cpuM = AddMeter(L.T("İşlemci"), true);
            ramM = AddMeter(L.T("Bellek"), true);
            diskM = AddMeter("Disk (C:)", false);
            var foot = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            netText = T("", 12, fg2, FontWeights.Normal);
            gpuText = T("", 12, fg2, FontWeights.Normal); gpuText.HorizontalAlignment = HorizontalAlignment.Right;
            foot.Children.Add(netText); foot.Children.Add(gpuText);
            sysBox.Children.Add(foot);
            return sysBox;
        }

        Meter AddMeter(string name, bool spark)
        {
            var m = new Meter();
            var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel();
            var top = new Grid();
            top.Children.Add(T(name, 12.5, fg, FontWeights.Medium));
            m.value = T("", 12.5, fg2, FontWeights.Normal); m.value.HorizontalAlignment = HorizontalAlignment.Right;
            top.Children.Add(m.value);
            sp.Children.Add(top);
            m.bar = new Grid { Height = 6, Margin = new Thickness(0, 5, 0, 0) };
            m.bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = track });
            m.fill = new Border { CornerRadius = new CornerRadius(3), Background = accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            m.bar.Children.Add(m.fill);
            sp.Children.Add(m.bar);
            row.Children.Add(sp);
            if (spark)
            {
                m.spark = new Polyline { Stroke = accent, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
                var box = new Border { Width = 70, Height = 28, Margin = new Thickness(12, 0, 0, 0), Child = new Canvas { Children = { m.spark } }, ClipToBounds = true };
                Grid.SetColumn(box, 1); row.Children.Add(box);
            }
            sysBox.Children.Add(row);
            return m;
        }

        void SetMeter(Meter m, double frac, string text)
        {
            frac = Math.Max(0, Math.Min(1, frac));
            m.value.Text = text;
            double w = m.bar.ActualWidth > 0 ? m.bar.ActualWidth : W - 8 - 32 - 82;
            m.fill.BeginAnimation(WidthProperty, new DoubleAnimation(Math.Max(6, frac * w), TimeSpan.FromMilliseconds(400)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            m.fill.Background = frac > 0.9 ? B("#FFFF453A") : frac > 0.75 ? B("#FFFF9F0A") : accent;
            if (m.spark != null)
            {
                m.hist.Add(frac); if (m.hist.Count > 30) m.hist.RemoveAt(0);
                var pts = new PointCollection();
                for (int i = 0; i < m.hist.Count; i++) pts.Add(new Point(70 - (m.hist.Count - 1 - i) * (70.0 / 29), 27 - m.hist[i] * 25));
                m.spark.Points = pts;
                m.spark.Stroke = m.fill.Background;
            }
        }

        static string Size(double bytes)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (bytes >= 1024 && i < u.Length - 1) { bytes /= 1024; i++; }
            return bytes.ToString(i >= 3 ? "0.0" : "0", Tr) + " " + u[i];
        }

        void TickSystem()
        {
            if (sysBox == null) return;
            try
            {
                FILETIME fi, fk, fu;
                if (GetSystemTimes(out fi, out fk, out fu))
                {
                    ulong idle = fi.V, kernel = fk.V, user = fu.V;
                    if (lastKernel != 0)
                    {
                        double total = (kernel - lastKernel) + (user - lastUser), busy = total - (idle - lastIdle);
                        double f = total > 0 ? busy / total : 0;
                        SetMeter(cpuM, f, L.En ? Math.Round(f * 100) + "%" : "%" + Math.Round(f * 100));
                    }
                    lastIdle = idle; lastKernel = kernel; lastUser = user;
                }
                var ms = new MEMSTAT();
                if (GlobalMemoryStatusEx(ms))
                    SetMeter(ramM, (ms.total - ms.avail) / (double)ms.total, Size(ms.total - ms.avail) + " / " + Size(ms.total));
                var c = new DriveInfo("C");
                if (c.IsReady) SetMeter(diskM, (c.TotalSize - c.AvailableFreeSpace) / (double)c.TotalSize, Size(c.AvailableFreeSpace) + L.T(" boş"));

                long rx, tx;
                NetCounter.Read(out rx, out tx);
                var now = DateTime.Now;
                if (lastRx >= 0)
                {
                    double sec = Math.Max(0.5, (now - lastNetAt).TotalSeconds);
                    netText.Text = "↓ " + Size(Math.Max(0, rx - lastRx) / sec) + "/s   ↑ " + Size(Math.Max(0, tx - lastTx) / sec) + "/s";
                }
                lastRx = rx; lastTx = tx; lastNetAt = now;
                double up = Environment.TickCount / 1000.0;
                if (up < 0) up += uint.MaxValue / 1000.0;
                var ts = TimeSpan.FromSeconds(up);
                gpuText.Text = L.T("Açık: ") + (ts.Days > 0 ? ts.Days + L.T(" g ") : "") + ts.Hours + L.T(" sa ") + ts.Minutes + L.T(" dk");
            }
            catch (Exception ex) { DockWindow.Log("Sistem widget'ı: " + ex.Message); }
        }

        // ---------------------------------------------------------- medya kontrolü
        Border mediaCard;
        Image mediaArt;
        TextBlock mediaTitle, mediaArtist, mediaSource, playGlyph;
        Border mediaProgress; Grid mediaBar;
        string lastMediaKey;
        bool mediaBusy;

        UIElement BuildMedia()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mediaArt = new Image { Width = 64, Height = 64, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(mediaArt, BitmapScalingMode.HighQuality);
            var art = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(10), Background = track, Child = mediaArt, ClipToBounds = true, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            art.Clip = new RectangleGeometry(new Rect(0, 0, 64, 64), 10, 10);
            g.Children.Add(art);
            var sp = new StackPanel();
            mediaSource = T("", 11, fg2, FontWeights.SemiBold);
            mediaTitle = T("", 14, fg, FontWeights.SemiBold);
            mediaArtist = T("", 12.5, fg2, FontWeights.Normal);
            sp.Children.Add(mediaSource); sp.Children.Add(mediaTitle); sp.Children.Add(mediaArtist);
            mediaBar = new Grid { Height = 4, Margin = new Thickness(0, 8, 0, 6) };
            mediaBar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = track });
            mediaProgress = new Border { CornerRadius = new CornerRadius(2), Background = fg, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            mediaBar.Children.Add(mediaProgress);
            sp.Children.Add(mediaBar);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            buttons.Children.Add(MediaButton("", 16, () => MediaCommand(-1)));
            var play = MediaButton("", 22, () => MediaCommand(0));
            playGlyph = (TextBlock)((Border)play).Child;
            buttons.Children.Add(play);
            buttons.Children.Add(MediaButton("", 16, () => MediaCommand(1)));
            sp.Children.Add(buttons);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        FrameworkElement MediaButton(string glyph, double size, Action click)
        {
            var t = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = size, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = 40, Height = 34, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Child = t, Cursor = Cursors.Hand, Margin = new Thickness(4, 0, 4, 0) };
            b.MouseEnter += (s, e) => b.Background = track;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return b;
        }

        async void TickMedia()
        {
            if (mediaCard == null || mediaBusy) return;
            mediaBusy = true;
            try
            {
                var info = await MediaInfo.Read(lastMediaKey);
                if (mediaCard == null) return;
                if (info == null) { mediaCard.Visibility = Visibility.Collapsed; lastMediaKey = null; return; }
                mediaCard.Visibility = Visibility.Visible;
                mediaSource.Text = info.source.ToUpper(Tr);
                mediaTitle.Text = info.title;
                mediaArtist.Text = info.artist;
                mediaArtist.Visibility = string.IsNullOrEmpty(info.artist) ? Visibility.Collapsed : Visibility.Visible;
                playGlyph.Text = info.playing ? "" : "";
                if (info.art != null) mediaArt.Source = info.art;
                else if (info.key != lastMediaKey) mediaArt.Source = null;
                lastMediaKey = info.key;
                double w = mediaBar.ActualWidth;
                mediaBar.Visibility = info.duration > 1 ? Visibility.Visible : Visibility.Collapsed;
                if (info.duration > 1 && w > 0) mediaProgress.Width = Math.Max(4, Math.Min(1, info.position / info.duration) * w);
            }
            catch (Exception ex) { DockWindow.Log("Medya widget'ı: " + ex.Message); }
            finally { mediaBusy = false; }
        }

        async void MediaCommand(int which)
        {
            try { await MediaInfo.Command(which); } catch (Exception ex) { DockWindow.Log("Medya komutu: " + ex.Message); }
            TickMedia();
        }

        // ---------------------------------------------------------- notlar
        TextBox notesBox;
        static string NotesPath { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Frost", "notes.txt"); } }

        // ---------------------------------------------------------- hatırlatıcılar
        StackPanel remBox, remList;
        TextBlock remHint;

        void OnRemindersChanged() { Dispatcher.BeginInvoke(new Action(FillReminders)); }

        UIElement BuildReminders()
        {
            remBox = new StackPanel();
            remBox.Children.Add(Caption(L.T("Hatırlatıcılar", "Reminders")));
            remList = new StackPanel();
            remBox.Children.Add(remList);
            var input = new TextBox
            {
                FontSize = 13, FontFamily = UiFont, Foreground = fg, CaretBrush = fg, Background = track, BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 6, 0, 0), SelectionBrush = accent
            };
            var ph = T(L.T("Ekle: 15:30 toplantı, 10 dk çay…", "Add: 3:30pm meeting, 10 min tea…"), 13, fg2, FontWeights.Normal);
            ph.Margin = new Thickness(12, 6, 0, 0); ph.IsHitTestVisible = false; ph.VerticalAlignment = VerticalAlignment.Center;
            var g = new Grid();
            g.Children.Add(new Border { CornerRadius = new CornerRadius(9), Background = track, Margin = new Thickness(0, 6, 0, 0) });
            input.Background = Brushes.Transparent;
            g.Children.Add(input); g.Children.Add(ph);
            input.TextChanged += (s, e) => { ph.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; remHint.Visibility = Visibility.Collapsed; };
            input.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                DateTime when; string text;
                if (Reminders.Parse(input.Text, out when, out text) && when > DateTime.Now) { Reminders.Add(when, string.IsNullOrWhiteSpace(text) ? L.T("Hatırlatıcı", "Reminder") : text); input.Text = ""; }
                else remHint.Visibility = Visibility.Visible;
            };
            remBox.Children.Add(g);
            remHint = T(L.T("Zaman anlaşılamadı. Örnek: \"yarın 9:00 spor\", \"45 dk fırın\"", "Couldn't read the time. Try \"tomorrow 9am gym\", \"in 45 min oven\""), 11.5, fg2, FontWeights.Normal);
            remHint.TextWrapping = TextWrapping.Wrap; remHint.Margin = new Thickness(2, 6, 0, 0); remHint.Visibility = Visibility.Collapsed;
            remBox.Children.Add(remHint);
            FillReminders();
            return remBox;
        }

        void FillReminders()
        {
            if (remList == null || remBox == null) return;
            remList.Children.Clear();
            var all = Reminders.All;
            if (all.Count == 0) { var e = T(L.T("Yaklaşan hatırlatıcı yok", "No upcoming reminders"), 13, fg2, FontWeights.Normal); e.Margin = new Thickness(0, 0, 0, 2); remList.Children.Add(e); return; }
            foreach (var r in all.Take(4))
            {
                var rem = r;
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6), Background = Brushes.Transparent };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var dot = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderBrush = accent, BorderThickness = new Thickness(1.6), Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = L.T("Tamamlandı", "Done") };
                dot.MouseEnter += (s, e) => dot.Background = accent;
                dot.MouseLeave += (s, e) => dot.Background = Brushes.Transparent;
                dot.MouseLeftButtonUp += (s, e) => { e.Handled = true; Reminders.Remove(rem.id); };
                var sp = new StackPanel();
                sp.Children.Add(T(rem.text, 13.5, fg, FontWeights.Medium));
                var when = T(Reminders.Describe(rem.when), 12, rem.when - DateTime.Now < TimeSpan.FromMinutes(30) ? accent : fg2, FontWeights.Normal);
                sp.Children.Add(when);
                Grid.SetColumn(sp, 1);
                row.Children.Add(dot); row.Children.Add(sp);
                remList.Children.Add(row);
            }
            if (all.Count > 4) remList.Children.Add(T(string.Format(L.T("+{0} daha", "+{0} more"), all.Count - 4), 12, fg2, FontWeights.Normal));
        }

        // ---------------------------------------------------------- pil ve bağlı cihazlar
        Border powerCard;
        StackPanel powerBox, devList;
        TextBlock batPct, batInfo, batGlyph;
        Border batFill; Grid batBar;
        DateTime devScanAt = DateTime.MinValue;
        bool devScanning;

        UIElement BuildPower()
        {
            powerBox = new StackPanel();
            powerBox.Children.Add(Caption(L.T("Pil ve cihazlar", "Battery and devices")));
            var top = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            batGlyph = new TextBlock { FontFamily = IconFont, FontSize = 22, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), Text = "\uE7F8" };
            top.Children.Add(batGlyph);
            var sp = new StackPanel(); Grid.SetColumn(sp, 1);
            var line = new Grid();
            line.Children.Add(T(L.T("Bu bilgisayar", "This computer"), 13.5, fg, FontWeights.Medium));
            batPct = T("", 13.5, fg, FontWeights.SemiBold); batPct.HorizontalAlignment = HorizontalAlignment.Right;
            line.Children.Add(batPct);
            sp.Children.Add(line);
            batBar = new Grid { Height = 6, Margin = new Thickness(0, 5, 0, 4) };
            batBar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = track });
            batFill = new Border { CornerRadius = new CornerRadius(3), Background = accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            batBar.Children.Add(batFill);
            sp.Children.Add(batBar);
            batInfo = T("", 12, fg2, FontWeights.Normal);
            sp.Children.Add(batInfo);
            top.Children.Add(sp);
            powerBox.Children.Add(top);
            devList = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            powerBox.Children.Add(devList);
            if (lastDevices != null) ShowDevices(lastDevices);
            return powerBox;
        }

        List<BtDevice> lastDevices;

        void TickPower(bool force)
        {
            if (powerBox == null) return;
            SYSTEM_POWER_STATUS ps;
            bool hasBat = MB.GetSystemPowerStatus(out ps) && ps.BatteryFlag != 128 && ps.BatteryFlag != 255 && ps.BatteryLifePercent <= 100;
            var rowVis = hasBat ? Visibility.Visible : Visibility.Collapsed;
            ((FrameworkElement)batGlyph.Parent).Visibility = rowVis;
            if (hasBat)
            {
                int p = ps.BatteryLifePercent;
                bool ac = ps.ACLineStatus == 1;
                batPct.Text = "%" + p;
                if (L.En) batPct.Text = p + "%";
                batGlyph.Text = ac ? "\uE83E" : "\uE7F8";
                double w = batBar.ActualWidth > 0 ? batBar.ActualWidth : W - 8 - 32 - 34;
                batFill.Width = Math.Max(4, w * p / 100.0);
                batFill.Background = !ac && p <= 20 ? B("#FFFF453A") : accent;
                string info;
                if (ac) info = p >= 100 ? L.T("Dolu, prize takılı", "Full, plugged in") : L.T("Şarj oluyor", "Charging");
                else if (ps.BatteryLifeTime > 0) { var t = TimeSpan.FromSeconds(ps.BatteryLifeTime); info = t.TotalHours >= 1 ? string.Format(L.T("{0} sa {1} dk kaldı", "{0} h {1} min left"), (int)t.TotalHours, t.Minutes) : string.Format(L.T("{0} dk kaldı", "{0} min left"), t.Minutes); }
                else info = L.T("Pilde", "On battery");
                batInfo.Text = info;
            }
            if ((force && lastDevices == null) || (DateTime.Now - devScanAt).TotalSeconds > 45) ScanDevices();
            UpdatePowerVisibility(hasBat);
        }

        void UpdatePowerVisibility(bool hasBat)
        {
            if (powerCard == null) return;
            bool any = hasBat || (lastDevices != null && lastDevices.Count > 0);
            powerCard.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }

        void ScanDevices()
        {
            if (devScanning) return;
            devScanning = true; devScanAt = DateTime.Now;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                List<BtDevice> list = null;
                try { list = BtDevices.Connected(); } catch (Exception ex) { DockWindow.Log("Bluetooth cihazları okunamadı: " + ex.Message); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    devScanning = false;
                    if (list == null) return;
                    lastDevices = list;
                    ShowDevices(list);
                    SYSTEM_POWER_STATUS ps;
                    UpdatePowerVisibility(MB.GetSystemPowerStatus(out ps) && ps.BatteryFlag != 128 && ps.BatteryFlag != 255);
                }));
            });
        }

        void ShowDevices(List<BtDevice> list)
        {
            if (devList == null) return;
            devList.Children.Clear();
            foreach (var d in list.Take(5))
            {
                var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var g = new TextBlock { FontFamily = IconFont, FontSize = 18, Foreground = fg, Text = BtDevices.Glyph(d.name), Width = 22, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                var n = T(d.name, 13, fg, FontWeights.Normal); n.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(n, 1);
                var v = T(d.battery >= 0 ? (L.En ? d.battery + "%" : "%" + d.battery) : L.T("Bağlı", "Connected"), 12.5, d.battery >= 0 && d.battery <= 20 ? B("#FFFF453A") : fg2, FontWeights.Normal);
                v.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(v, 2);
                row.Children.Add(g); row.Children.Add(n); row.Children.Add(v);
                devList.Children.Add(row);
            }
            devList.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        UIElement BuildNotes()
        {
            var sp = new StackPanel();
            sp.Children.Add(Caption(L.T("Notlar")));
            string text = "";
            try { if (File.Exists(NotesPath)) text = File.ReadAllText(NotesPath); } catch { }
            notesBox = new TextBox
            {
                Text = text, AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, FontFamily = UiFont,
                Foreground = fg, CaretBrush = fg, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
                MinHeight = 70, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, SelectionBrush = accent
            };
            var hint = T(L.T("Bir şey yaz… (kendiliğinden kaydedilir)"), 13.5, fg2, FontWeights.Normal);
            hint.IsHitTestVisible = false;
            hint.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            notesBox.TextChanged += (s, e) => { hint.Visibility = notesBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; noteSave.Stop(); noteSave.Start(); };
            notesBox.LostKeyboardFocus += (s, e) => { if (noteSave.IsEnabled) { noteSave.Stop(); SaveNotes(); } };
            var g = new Grid();
            g.Children.Add(notesBox); g.Children.Add(hint);
            sp.Children.Add(g);
            return sp;
        }

        public void SaveNotes()
        {
            if (notesBox == null) return;
            try { File.WriteAllText(NotesPath, notesBox.Text); } catch (Exception ex) { DockWindow.Log("Notlar kaydedilemedi: " + ex.Message); }
        }
    }

    // ------------------------------------------------------------------ Windows'un medya oturumu (çalan şarkı / video)
    public class MediaState { public string key, source, title, artist; public bool playing; public double position, duration; public ImageSource art; }

    public static class MediaInfo
    {
#if NOMEDIA
        public static Task<MediaState> Read(string lastKey) { return Task.FromResult<MediaState>(null); }
        public static Task Command(int which) { return Task.FromResult(0); }
#else
        static Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager mgr;

        static async Task<Windows.Media.Control.GlobalSystemMediaTransportControlsSession> Session()
        {
            if (mgr == null) mgr = await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
            return mgr.GetCurrentSession();
        }

        static string AppName(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return L.T("Medya");
            string a = aumid;
            int bang = a.IndexOf('!'); if (bang > 0) a = a.Substring(bang + 1);
            if (a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) a = a.Substring(0, a.Length - 4);
            int us = a.IndexOf('_'); if (us > 0 && a.Contains(".")) a = a.Substring(0, us);
            int dot = a.LastIndexOf('.'); if (dot >= 0 && dot < a.Length - 1) a = a.Substring(dot + 1);
            if (a.Equals("App", StringComparison.OrdinalIgnoreCase)) { dot = aumid.IndexOf('.'); a = dot > 0 ? aumid.Substring(dot + 1).Split('_')[0] : aumid; }
            if (a.Equals("SpotifyMusic", StringComparison.OrdinalIgnoreCase)) a = "Spotify";
            if (a.Equals("ZuneMusic", StringComparison.OrdinalIgnoreCase)) a = L.T("Medya Oynatıcı");
            return a.Length > 0 ? char.ToUpperInvariant(a[0]) + a.Substring(1) : L.T("Medya");
        }

        public static async Task<MediaState> Read(string lastKey)
        {
            var s = await Session();
            if (s == null) return null;
            var p = await s.TryGetMediaPropertiesAsync().AsTask();
            if (p == null || string.IsNullOrEmpty(p.Title)) return null;
            var pb = s.GetPlaybackInfo();
            var tl = s.GetTimelineProperties();
            var st = new MediaState
            {
                source = AppName(s.SourceAppUserModelId), title = p.Title, artist = p.Artist ?? "",
                playing = pb != null && pb.PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            };
            st.key = s.SourceAppUserModelId + "|" + p.Title + "|" + p.Artist;
            if (tl != null)
            {
                st.duration = (tl.EndTime - tl.StartTime).TotalSeconds;
                st.position = (tl.Position - tl.StartTime).TotalSeconds;
                if (st.playing) st.position += (DateTimeOffset.Now - tl.LastUpdatedTime).TotalSeconds;   // son güncellemeden beri geçen süre
            }
            if (st.key != lastKey && p.Thumbnail != null)
            {
                try
                {
                    using (var ras = await p.Thumbnail.OpenReadAsync().AsTask())
                    using (var stream = ras.AsStreamForRead())
                    {
                        var ms = new MemoryStream(); await stream.CopyToAsync(ms); ms.Position = 0;
                        var bi = new BitmapImage();
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 128; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                        st.art = bi;
                    }
                }
                catch { }
            }
            return st;
        }

        public static async Task Command(int which)
        {
            var s = await Session();
            if (s == null) return;
            if (which < 0) await s.TrySkipPreviousAsync().AsTask();
            else if (which > 0) await s.TrySkipNextAsync().AsTask();
            else await s.TryTogglePlayPauseAsync().AsTask();
        }
#endif
    }

    // Bir pencerenin belli bir bölgesi, z-sırasında üstündeki tek bir pencere tarafından tamamen örtülüyor mu
    public static class Occlusion
    {
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);

        public static bool Covered(IntPtr self, RECT area)
        {
            if (self == IntPtr.Zero || area.Right <= area.Left || area.Bottom <= area.Top) return false;
            try
            {
                int guard = 0;
                for (IntPtr h = GetWindow(self, 3); h != IntPtr.Zero && guard < 400; h = GetWindow(h, 3), guard++)   // GW_HWNDPREV: üsttekiler
                {
                    if (!N.IsWindowVisible(h) || N.IsIconic(h)) continue;
                    int ex = N.GetWindowLong(h, -20);
                    if ((ex & 0x20) != 0) continue;                    // tıklama geçiren saydam katman: örtmez
                    int cloaked; N.DwmGetWindowAttribute(h, 14, out cloaked, 4);
                    if (cloaked != 0) continue;
                    RECT r; if (!N.GetWindowRect(h, out r)) continue;
                    if (r.Left <= area.Left && r.Top <= area.Top && r.Right >= area.Right && r.Bottom >= area.Bottom) return true;
                }
            }
            catch { }
            return false;
        }
    }
}

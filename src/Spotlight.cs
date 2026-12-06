// Frost Spotlight: tek kutudan uygulama, dosya, Windows ayarı, hesap makinesi, birim/para dönüştürme ve web araması.
using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Frost
{
    public class SpotResult
    {
        public string group, title, subtitle, path, copyText;
        public ImageSource icon;
        public string glyph;           // simge yoksa Fluent simgesi
        public string emoji;
        public Action open, reveal;    // Enter / Ctrl+Enter
        public int score;
    }

    public class SpotlightWindow : FrostPanel
    {
        static readonly CompareInfo Cmp = new CultureInfo("tr-TR").CompareInfo;
        const CompareOptions IC = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        const double W = 680;

        readonly TextBox box;
        readonly TextBlock hint;
        readonly StackPanel list;
        readonly ScrollViewer scroll;
        readonly DispatcherTimer debounce;
        List<SpotResult> results = new List<SpotResult>();
        List<SpotResult> fileResults = new List<SpotResult>();
        List<SpotResult> recentResults = new List<SpotResult>();
        SpotResult currencyResult;
        int sel, seq;
        readonly List<Border> rows = new List<Border>();

        public SpotlightWindow(DockWindow d) : base(d, "Frost Spotlight")
        {
            SizeToContent = SizeToContent.Height;
            Width = W;
            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(18, 12, 18, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var mag = Glyph("", 22, fg2); mag.Margin = new Thickness(0, 0, 14, 0);
            head.Children.Add(mag);
            box = new TextBox { FontSize = 24, FontFamily = UiFont, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center };
            hint = new TextBlock { Text = L.T("Spotlight Araması", "Spotlight Search"), FontSize = 24, FontFamily = UiFont, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            var g = new Grid(); g.Children.Add(box); g.Children.Add(hint);
            Grid.SetColumn(g, 1); head.Children.Add(g);
            sp.Children.Add(head);
            list = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
            scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, MaxHeight = 470 };
            sp.Children.Add(scroll);
            frame.Child = sp;
            frame.CornerRadius = new CornerRadius(14);

            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
            debounce.Tick += (s, e) => { debounce.Stop(); Search(); };
            box.TextChanged += (s, e) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; QuickSearch(); debounce.Stop(); debounce.Start(); };
            box.PreviewKeyDown += OnKey;
        }

        protected override void OnBeforeShow()
        {
            box.Foreground = fg; box.CaretBrush = accent; box.SelectionBrush = accent; hint.Foreground = fg2;
            box.Text = "";
            results = new List<SpotResult>(); recentResults = new List<SpotResult>();
            Render();
            Search();
        }

        protected override void OnShown() { box.Focus(); Keyboard.Focus(box); }

        public void SetQuery(string q) { box.Text = q; box.CaretIndex = q.Length; }

        public void Toggle()
        {
            if (IsOpen) { HidePanel(); return; }
            ShowAt((SystemParameters.PrimaryScreenWidth - W) / 2, SystemParameters.PrimaryScreenHeight * 0.2);
        }

        void OnKey(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (e.Key == Key.Down) { e.Handled = true; Select(sel + 1); }
            else if (e.Key == Key.Up) { e.Handled = true; Select(sel - 1); }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (sel < 0 || sel >= results.Count) return;
                var r = results[sel];
                HidePanel();
                try
                {
                    if (ctrl && r.reveal != null) r.reveal();
                    else if (r.open != null) r.open();
                    else if (r.copyText != null) Clipboard.SetText(r.copyText);
                }
                catch (Exception ex) { DockWindow.Log("Spotlight: " + ex.Message); }
            }
        }

        // ---------------------------------------------------------- arama
        void QuickSearch()   // anında olanlar: uygulamalar, ayarlar, hesap; dosyalar bir an sonra gelir
        {
            string q = box.Text.Trim();
            fileResults = new List<SpotResult>(); recentResults = new List<SpotResult>(); currencyResult = null;
            Compose(q);
        }

        void Search()
        {
            string q = box.Text.Trim();
            int my = ++seq;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<SpotResult> rec;
                try { rec = SpotExtras.RecentFiles(q, q.Length == 0 ? 8 : 4).ToList(); } catch { rec = new List<SpotResult>(); }
                var files = q.Length < 2 ? new List<SpotResult>() : FindFiles(q);
                var known = new HashSet<string>(rec.Select(r => r.path), StringComparer.OrdinalIgnoreCase);
                files = files.Where(f => !known.Contains(f.path)).ToList();
                Dispatcher.BeginInvoke(new Action(() => { if (my == seq) { fileResults = files; recentResults = rec; Compose(q); } }));
            });
            if (q.Length < 2) return;
            var cur = CurrencyQuery(q);
            if (cur != null)
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var r = Currency(cur.Item1, cur.Item2, cur.Item3);
                    Dispatcher.BeginInvoke(new Action(() => { if (my == seq && r != null) { currencyResult = r; Compose(q); } }));
                });
        }

        void Compose(string q)
        {
            var all = new List<SpotResult>();
            if (q.Length > 0)
            {
                var calc = Calculate(q); if (calc != null) all.Add(calc);
                var unit = Convert(q); if (unit != null) all.Add(unit);
                if (currencyResult != null) all.Add(currencyResult);
                bool emojiOnly = q.StartsWith(":");
                if (emojiOnly) all.AddRange(SpotExtras.Emojis(q, 12));
                if (!emojiOnly)
                {
                all.AddRange(Reminders.Results(q).Take(8));
                all.AddRange(SpotExtras.Commands(dock, q).Take(3));
                all.AddRange(Apps(q).Take(6));
                all.AddRange(Settings(q).Take(4));
                all.AddRange(recentResults);
                if (dock.Config.spotlightBookmarks) all.AddRange(SpotExtras.BookmarkResults(q, 4));
                }
                all.AddRange(fileResults.Where(f => f.group == L.T("Klasörler", "Folders")).Take(4));
                all.AddRange(fileResults.Where(f => f.group != L.T("Klasörler", "Folders")).Take(8));
                if (!emojiOnly) all.AddRange(SpotExtras.Emojis(q, 4));
                all.Add(new SpotResult
                {
                    group = "Web", title = string.Format(L.T("\"{0}\" için web'de ara", "Search the web for \"{0}\""), q), glyph = "",
                    subtitle = "Google", score = -1, open = () => Process.Start(new ProcessStartInfo("https://www.google.com/search?q=" + Uri.EscapeDataString(q)) { UseShellExecute = true })
                });
            }
            else all.AddRange(recentResults);   // boş kutu: son kullanılan dosyalar
            // en iyi eşleşme: en yüksek puanlı uygulama/ayar ya da hesap sonucu en üste
            var best = all.Where(r => r.score >= 80).OrderByDescending(r => r.score).FirstOrDefault();
            if (best != null) { all.Remove(best); best.group = L.T("En İyi Eşleşme", "Top Hit"); all.Insert(0, best); }
            results = all;
            sel = results.Count > 0 ? 0 : -1;
            Render();
        }

        static int Score(string name, string q)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            if (Cmp.Compare(name, q, IC) == 0) return 100;
            if (Cmp.IsPrefix(name, q, IC)) return 90;
            foreach (var w in name.Split(new[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries))
                if (Cmp.IsPrefix(w, q, IC)) return 80;
            string initials = new string(name.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w[0]).ToArray());
            if (q.Length >= 2 && Cmp.IsPrefix(initials, q, IC)) return 70;
            if (Cmp.IndexOf(name, q, IC) >= 0) return 60;
            return 0;
        }

        IEnumerable<SpotResult> Apps(string q)
        {
            var apps = dock.LaunchpadApps;
            if (apps == null) yield break;
            foreach (var a in apps.Select(a => new { a, s = Score(a.name, q) }).Where(x => x.s > 0).OrderByDescending(x => x.s).ThenBy(x => x.a.name.Length).Take(8))
            {
                var app = a.a;
                if (app.icon == null) { try { app.icon = Shell.Icon("shell:AppsFolder\\" + app.path, true, 64); } catch { } }
                yield return new SpotResult
                {
                    group = L.T("Uygulamalar"), title = app.name, subtitle = app.tool ? L.T("Windows aracı", "Windows tool") : L.T("Uygulama", "App"),
                    icon = app.icon, score = a.s + 1, open = () => LaunchpadWindow.StartApp(app),
                    reveal = app.target != null && File.Exists(app.target) ? (Action)(() => Reveal(app.target)) : null
                };
            }
        }

        static void Reveal(string path) { Process.Start("explorer.exe", "/select,\"" + path + "\""); }

        // ---------------------------------------------------------- Windows ayarları
        static readonly string[][] SettingsList =
        {
            new[] { "display", "Ekran", "Display", "ekran çözünürlük parlaklık monitör ölçek display resolution brightness scale monitor" },
            new[] { "sound", "Ses", "Sound", "ses hoparlör mikrofon kulaklık sound audio speaker microphone volume" },
            new[] { "bluetooth", "Bluetooth ve cihazlar", "Bluetooth & devices", "bluetooth cihaz kulaklık mouse devices" },
            new[] { "network-wifi", "Wi-Fi", "Wi-Fi", "wifi kablosuz ağ internet wireless network" },
            new[] { "network", "Ağ ve internet", "Network & internet", "ağ internet ethernet network" },
            new[] { "network-vpn", "VPN", "VPN", "vpn" },
            new[] { "personalization-background", "Arka plan", "Background", "arka plan duvar kağıdı wallpaper background" },
            new[] { "colors", "Renkler ve tema", "Colors and theme", "renk tema koyu açık mod colors theme dark light mode accent" },
            new[] { "lockscreen", "Kilit ekranı", "Lock screen", "kilit ekranı lock screen" },
            new[] { "taskbar", "Görev çubuğu", "Taskbar", "görev çubuğu taskbar" },
            new[] { "appsfeatures", "Yüklü uygulamalar", "Installed apps", "uygulama kaldır program yüklü apps uninstall installed programs" },
            new[] { "defaultapps", "Varsayılan uygulamalar", "Default apps", "varsayılan tarayıcı default apps browser" },
            new[] { "startupapps", "Başlangıç uygulamaları", "Startup apps", "başlangıç açılış startup apps" },
            new[] { "notifications", "Bildirimler", "Notifications", "bildirim notifications rahatsız etme do not disturb" },
            new[] { "powersleep", "Güç ve uyku", "Power & sleep", "güç uyku enerji power sleep battery" },
            new[] { "batterysaver", "Pil", "Battery", "pil şarj battery saver" },
            new[] { "storagesense", "Depolama", "Storage", "depolama disk alan temizleme storage disk space cleanup" },
            new[] { "about", "Hakkında", "About", "hakkında sistem bilgisi bilgisayar adı about system info pc name specs" },
            new[] { "windowsupdate", "Windows Update", "Windows Update", "güncelleme update windows update" },
            new[] { "privacy", "Gizlilik ve güvenlik", "Privacy & security", "gizlilik güvenlik izin privacy security permissions" },
            new[] { "windowsdefender", "Windows Güvenliği", "Windows Security", "virüs güvenlik defender antivirus security firewall" },
            new[] { "mousetouchpad", "Fare", "Mouse", "fare imleç mouse pointer cursor touchpad dokunmatik" },
            new[] { "keyboard", "Klavye", "Keyboard", "klavye keyboard" },
            new[] { "regionlanguage", "Dil ve bölge", "Language & region", "dil bölge klavye düzeni language region" },
            new[] { "dateandtime", "Tarih ve saat", "Date & time", "tarih saat zaman dilimi date time timezone" },
            new[] { "printers", "Yazıcılar ve tarayıcılar", "Printers & scanners", "yazıcı tarayıcı printer scanner" },
            new[] { "signinoptions", "Oturum açma seçenekleri", "Sign-in options", "parola şifre pin oturum windows hello password sign-in" },
            new[] { "yourinfo", "Hesap bilgileri", "Your info", "hesap kullanıcı account user" },
            new[] { "gaming-gamebar", "Oyun", "Gaming", "oyun game bar gaming" },
            new[] { "nightlight", "Gece ışığı", "Night light", "gece ışığı mavi ışık night light blue light" },
            new[] { "multitasking", "Çoklu görev", "Multitasking", "çoklu görev pencere yaslama snap multitasking kenara sürükle yerleştirme önizleme" },
            new[] { "clipboard", "Pano", "Clipboard", "pano kopyala clipboard copy" },
            new[] { "network-proxy", "Proxy", "Proxy", "proxy vekil sunucu" },
            new[] { "easeofaccess", "Erişilebilirlik", "Accessibility", "erişilebilirlik büyüteç accessibility magnifier" },
            new[] { "optionalfeatures", "İsteğe bağlı özellikler", "Optional features", "özellik optional features" },
            new[] { "recovery", "Kurtarma", "Recovery", "kurtarma sıfırla recovery reset" },
            new[] { "backup", "Yedekleme", "Backup", "yedek backup" },
        };

        IEnumerable<SpotResult> Settings(string q)
        {
            var found = new List<SpotResult>();
            foreach (var s in SettingsList)
            {
                string title = L.En ? s[2] : s[1];
                int sc = Math.Max(Score(title, q), Math.Max(Score(L.En ? s[1] : s[2], q), s[3].Split(' ').Any(w => Cmp.IsPrefix(w, q, IC)) ? 75 : 0));
                if (sc == 0 && q.Contains(" ") && q.Split(' ').All(w => s[3].Split(' ').Any(k => Cmp.IsPrefix(k, w, IC)))) sc = 72;
                if (sc == 0) continue;
                string uri = "ms-settings:" + s[0];
                if (s[0] == "windowsdefender") uri = "windowsdefender:";
                found.Add(new SpotResult { group = L.T("Ayarlar", "Settings"), title = title, subtitle = L.T("Windows Ayarları", "Windows Settings"), glyph = "", score = sc - 5, open = () => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }) });
            }
            return found.OrderByDescending(r => r.score);
        }

        // ---------------------------------------------------------- dosyalar (Windows arama dizini)
        static List<SpotResult> FindFiles(string q)
        {
            var list = new List<SpotResult>();
            try
            {
                var words = q.Replace("'", "").Replace("\"", "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) return list;
                string cond = string.Join(" AND ", words.Select(w => "\"" + w + "*\""));
                string sql = "SELECT TOP 40 System.ItemPathDisplay, System.ItemNameDisplay, System.DateModified FROM SYSTEMINDEX " +
                             "WHERE SCOPE='file:' AND CONTAINS(System.ItemNameDisplay, '" + cond + "') ORDER BY System.Search.Rank DESC, System.DateModified DESC";
                using (var con = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"))
                {
                    con.Open();
                    using (var cmd = new OleDbCommand(sql, con))
                    using (var rd = cmd.ExecuteReader())
                    {
                        while (rd.Read() && list.Count < 14)
                        {
                            string path = rd[0] as string, name = rd[1] as string;
                            if (string.IsNullOrEmpty(path)) continue;
                            if (path.IndexOf("\\AppData\\", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("\\node_modules\\", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("\\.git\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            bool dir = Directory.Exists(path);
                            string p = path;
                            ImageSource ic = null;
                            try { ic = Shell.Icon(p, true, 64); } catch { }
                            if (ic != null && ic.CanFreeze) ic.Freeze();
                            list.Add(new SpotResult
                            {
                                group = dir ? L.T("Klasörler", "Folders") : L.T("Dosyalar", "Files"), title = name ?? Path.GetFileName(path),
                                subtitle = Path.GetDirectoryName(path), icon = ic, path = p,
                                open = () => Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }),
                                reveal = () => Reveal(p)
                            });
                        }
                    }
                }
            }
            catch (Exception ex) { DockWindow.Log("Spotlight dosya araması: " + ex.Message); }
            return list;
        }

        // ---------------------------------------------------------- hesap makinesi
        SpotResult Calculate(string q)
        {
            string e = q.Trim().TrimEnd('=').Trim();
            if (!Regex.IsMatch(e, @"^[\d\s+\-*/^().,%×÷xa-zA-Zπ]+$")) return null;
            if (!Regex.IsMatch(e, @"[\d)πe]\s*[+\-*/^%×÷x]|sqrt|kök|sin|cos|tan|log|ln|abs|π|\bpi\b")) return null;
            try
            {
                double v = new Expr(e).Parse();
                if (double.IsNaN(v) || double.IsInfinity(v)) return null;
                string txt = Math.Abs(v) >= 1e15 || (Math.Abs(v) < 1e-6 && v != 0) ? v.ToString("G10", L.Culture) : Math.Round(v, 10).ToString("#,0.##########", L.Culture);
                string copy = Math.Round(v, 10).ToString(CultureInfo.InvariantCulture);
                return new SpotResult { group = L.T("Hesap Makinesi", "Calculator"), title = "= " + txt, subtitle = e + "   ·   " + L.T("Enter: kopyala", "Enter: copy"), glyph = "", score = 120, copyText = copy };
            }
            catch { return null; }
        }

        // Küçük ifade çözücü: + - * / ^ % ( ) sqrt sin cos tan log ln abs pi e; "," ondalık ayıracı olarak da kabul edilir
        class Expr
        {
            readonly string s; int i;
            public Expr(string text) { s = text.Replace('×', '*').Replace('÷', '/').Replace(" ", "").ToLowerInvariant(); s = Regex.Replace(s, @"(?<=\d)x(?=[\d(])", "*"); }
            public double Parse() { double v = Add(); if (i < s.Length) throw new FormatException(); return v; }
            bool Eat(char c) { if (i < s.Length && s[i] == c) { i++; return true; } return false; }
            double Add() { double v = Mul(); while (true) { if (Eat('+')) v += Mul(); else if (Eat('-')) v -= Mul(); else return v; } }
            double Mul()
            {
                double v = Pow();
                while (true)
                {
                    if (Eat('*')) v *= Pow();
                    else if (Eat('/')) v /= Pow();
                    else if (i < s.Length && s[i] == '%' && (i + 1 >= s.Length || !char.IsDigit(s[i + 1]) && s[i + 1] != '(')) { i++; v /= 100; }
                    else if (Eat('%')) v %= Pow();
                    else return v;
                }
            }
            double Pow() { double b = Unary(); if (Eat('^')) return Math.Pow(b, Pow()); return b; }
            double Unary() { if (Eat('-')) return -Unary(); if (Eat('+')) return Unary(); return Atom(); }
            double Atom()
            {
                if (Eat('(')) { double v = Add(); Eat(')'); return v; }
                int st = i;
                if (i < s.Length && (char.IsLetter(s[i]) || s[i] == 'π'))
                {
                    while (i < s.Length && (char.IsLetter(s[i]) || s[i] == 'π')) i++;
                    string f = s.Substring(st, i - st);
                    if (f == "pi" || f == "π") return Math.PI;
                    if (f == "e") return Math.E;
                    double a = Atom();
                    switch (f)
                    {
                        case "sqrt": case "kök": return Math.Sqrt(a);
                        case "sin": return Math.Sin(a * Math.PI / 180);
                        case "cos": return Math.Cos(a * Math.PI / 180);
                        case "tan": return Math.Tan(a * Math.PI / 180);
                        case "log": return Math.Log10(a);
                        case "ln": return Math.Log(a);
                        case "abs": return Math.Abs(a);
                    }
                    throw new FormatException();
                }
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == ',')) i++;
                if (st == i) throw new FormatException();
                return ParseNum(s.Substring(st, i - st));
            }
        }

        // "1.234,5" / "1,5" / "1.5" hepsini sayıya çevirir
        static double ParseNum(string t)
        {
            if (t.Contains(",") && t.Contains(".")) t = t.LastIndexOf(',') > t.LastIndexOf('.') ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
            else t = t.Replace(',', '.');
            return double.Parse(t, CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------- birim dönüştürme
        class Unit { public string kind; public double f; public Unit(string k, double v) { kind = k; f = v; } }
        static readonly Dictionary<string, Unit> Units = BuildUnits();
        static Dictionary<string, Unit> BuildUnits()
        {
            var u = new Dictionary<string, Unit>(StringComparer.OrdinalIgnoreCase);
            Action<string, double, string[]> add = (k, f, names) => { foreach (var n in names) u[n] = new Unit(k, f); };
            add("len", 0.001, new[] { "mm", "milimetre", "millimeter" });
            add("len", 0.01, new[] { "cm", "santim", "santimetre", "centimeter" });
            add("len", 1, new[] { "m", "metre", "meter" });
            add("len", 1000, new[] { "km", "kilometre", "kilometer" });
            add("len", 0.0254, new[] { "in", "inç", "inch", "inches", "\"" });
            add("len", 0.3048, new[] { "ft", "fit", "feet", "foot" });
            add("len", 0.9144, new[] { "yd", "yard", "yarda" });
            add("len", 1609.344, new[] { "mi", "mil", "mile", "miles" });
            add("mass", 0.001, new[] { "mg" });
            add("mass", 1, new[] { "g", "gr", "gram" });
            add("mass", 1000, new[] { "kg", "kilo", "kilogram" });
            add("mass", 1e6, new[] { "t", "ton", "tonne" });
            add("mass", 28.349523125, new[] { "oz", "ons", "ounce" });
            add("mass", 453.59237, new[] { "lb", "lbs", "pound", "libre" });
            add("vol", 0.001, new[] { "ml", "mililitre", "milliliter" });
            add("vol", 1, new[] { "l", "lt", "litre", "liter" });
            add("vol", 3.785411784, new[] { "gal", "galon", "gallon" });
            add("vol", 0.0295735, new[] { "floz" });
            add("vol", 0.24, new[] { "cup", "bardak" });
            add("data", 1, new[] { "b", "bayt", "byte", "bytes" });
            add("data", 1024, new[] { "kb" });
            add("data", 1048576, new[] { "mb" });
            add("data", 1073741824, new[] { "gb" });
            add("data", 1099511627776, new[] { "tb" });
            add("time", 1, new[] { "sn", "s", "sec", "saniye", "second", "seconds" });
            add("time", 60, new[] { "dk", "min", "dakika", "minute", "minutes" });
            add("time", 3600, new[] { "sa", "h", "saat", "hour", "hours" });
            add("time", 86400, new[] { "gün", "gun", "day", "days" });
            add("time", 604800, new[] { "hafta", "week", "weeks" });
            add("speed", 1 / 3.6, new[] { "km/h", "kmh", "km/s" });
            add("speed", 0.44704, new[] { "mph" });
            add("speed", 1, new[] { "m/s" });
            add("area", 1, new[] { "m2", "m²", "metrekare" });
            add("area", 1e6, new[] { "km2", "km²" });
            add("area", 10000, new[] { "hektar", "ha" });
            add("area", 1000, new[] { "dönüm", "donum" });
            add("area", 0.09290304, new[] { "ft2", "sqft" });
            add("temp", 0, new[] { "c", "°c", "celsius", "santigrat" });
            add("temp", 0, new[] { "f", "°f", "fahrenheit" });
            add("temp", 0, new[] { "k", "kelvin" });
            return u;
        }

        static readonly Regex ConvRx = new Regex(@"^\s*(-?[\d.,]+)\s*([^\d\s]+?)\s+(?:to|in|into|=|->|→|kaç|ise|olarak)?\s*([^\d\s]+?)\s*(?:eder|yapar|kaç|\?)?\s*\??$", RegexOptions.IgnoreCase);

        SpotResult Convert(string q)
        {
            var m = ConvRx.Match(q);
            if (!m.Success) return null;
            Unit a, b;
            string ua = m.Groups[2].Value.ToLowerInvariant(), ub = m.Groups[3].Value.ToLowerInvariant();
            if (!Units.TryGetValue(ua, out a) || !Units.TryGetValue(ub, out b) || a.kind != b.kind) return null;
            double v;
            try { v = ParseNum(m.Groups[1].Value); } catch { return null; }
            double r;
            if (a.kind == "temp")
            {
                char fa = ua.TrimStart('°')[0], fb = ub.TrimStart('°')[0];
                double c = fa == 'f' ? (v - 32) * 5 / 9 : fa == 'k' ? v - 273.15 : v;
                r = fb == 'f' ? c * 9 / 5 + 32 : fb == 'k' ? c + 273.15 : c;
            }
            else r = v * a.f / b.f;
            string txt = Math.Round(r, 6).ToString("#,0.######", L.Culture);
            return new SpotResult { group = L.T("Dönüştürme", "Conversion"), title = txt + " " + m.Groups[3].Value, subtitle = m.Groups[1].Value + " " + m.Groups[2].Value + "   ·   " + L.T("Enter: kopyala", "Enter: copy"), glyph = "", score = 120, copyText = Math.Round(r, 6).ToString(CultureInfo.InvariantCulture) };
        }

        // ---------------------------------------------------------- para birimi (Avrupa Merkez Bankası kurları, frankfurter)
        static readonly Dictionary<string, string> CurAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "tl", "TRY" }, { "₺", "TRY" }, { "lira", "TRY" }, { "dolar", "USD" }, { "$", "USD" }, { "dollar", "USD" }, { "euro", "EUR" }, { "avro", "EUR" }, { "€", "EUR" },
            { "sterlin", "GBP" }, { "£", "GBP" }, { "pound", "GBP" }, { "yen", "JPY" }, { "frank", "CHF" },
        };
        static readonly HashSet<string> Codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "USD", "EUR", "TRY", "GBP", "JPY", "CHF", "CAD", "AUD", "CNY", "SEK", "NOK", "DKK", "PLN", "CZK", "HUF", "RON", "BGN", "RUB", "INR", "BRL", "MXN", "KRW", "SGD", "HKD", "NZD", "ZAR", "ILS", "THB", "IDR", "MYR", "PHP", "ISK" };
        static readonly Dictionary<string, KeyValuePair<DateTime, Dictionary<string, object>>> rateCache = new Dictionary<string, KeyValuePair<DateTime, Dictionary<string, object>>>();

        static string Code(string t) { string c; if (CurAlias.TryGetValue(t, out c)) return c; return Codes.Contains(t) ? t.ToUpperInvariant() : null; }

        static Tuple<double, string, string> CurrencyQuery(string q)
        {
            var m = ConvRx.Match(q);
            if (!m.Success) return null;
            string a = Code(m.Groups[2].Value), b = Code(m.Groups[3].Value);
            if (a == null || b == null || a == b) return null;
            try { return Tuple.Create(ParseNum(m.Groups[1].Value), a, b); } catch { return null; }
        }

        static SpotResult Currency(double amount, string from, string to)
        {
            try
            {
                Dictionary<string, object> json = null;
                lock (rateCache)
                {
                    KeyValuePair<DateTime, Dictionary<string, object>> c;
                    if (rateCache.TryGetValue(from, out c) && (DateTime.Now - c.Key).TotalHours < 1) json = c.Value;
                }
                if (json == null)
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "Frost";
                        json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(wc.DownloadString("https://api.frankfurter.app/latest?from=" + from));
                    }
                    lock (rateCache) rateCache[from] = new KeyValuePair<DateTime, Dictionary<string, object>>(DateTime.Now, json);
                }
                var rates = (Dictionary<string, object>)json["rates"];
                if (!rates.ContainsKey(to)) return null;
                double r = amount * System.Convert.ToDouble(rates[to], CultureInfo.InvariantCulture);
                string date = json.ContainsKey("date") ? System.Convert.ToString(json["date"]) : "";
                return new SpotResult
                {
                    group = L.T("Döviz", "Currency"), title = r.ToString("#,0.00", L.Culture) + " " + to,
                    subtitle = amount.ToString("#,0.##", L.Culture) + " " + from + "   ·   " + L.T("ECB kuru, ", "ECB rate, ") + date + "   ·   " + L.T("Enter: kopyala", "Enter: copy"),
                    glyph = "", score = 120, copyText = Math.Round(r, 2).ToString(CultureInfo.InvariantCulture)
                };
            }
            catch (Exception ex) { DockWindow.Log("Döviz kuru alınamadı: " + ex.Message); return null; }
        }

        // ---------------------------------------------------------- liste
        void Render()
        {
            list.Children.Clear(); rows.Clear();
            string lastGroup = null;
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                if (r.group != lastGroup)
                {
                    lastGroup = r.group;
                    var h = T(r.group.ToUpper(L.Culture), 11, fg2, FontWeights.SemiBold);
                    h.Margin = new Thickness(12, list.Children.Count == 0 ? 2 : 10, 0, 4);
                    list.Children.Add(h);
                }
                var g = new Grid { Margin = new Thickness(10, 6, 12, 6) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                FrameworkElement ic;
                if (r.icon != null) ic = new Image { Source = r.icon, Width = 28, Height = 28 };
                else if (r.emoji != null) ic = new TextBlock { Text = r.emoji, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 22 };
                else ic = Glyph(r.glyph ?? "", 20, accent);
                ic.HorizontalAlignment = HorizontalAlignment.Left; ic.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(ic);
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                bool big = r.score >= 120 && (r.copyText != null);
                texts.Children.Add(T(r.title, big ? 22 : 15, fg, big ? FontWeights.SemiBold : FontWeights.Normal));
                if (!string.IsNullOrEmpty(r.subtitle)) texts.Children.Add(T(r.subtitle, 12, fg2, FontWeights.Normal));
                Grid.SetColumn(texts, 1); g.Children.Add(texts);
                var k = T("↵", 14, fg2, FontWeights.Normal); k.Visibility = Visibility.Hidden; k.Margin = new Thickness(10, 0, 0, 0);
                Grid.SetColumn(k, 2); g.Children.Add(k);
                int idx = i;
                var row = new Border { Child = g, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Tag = k };
                row.MouseEnter += (s, e) => Select(idx);
                row.MouseLeftButtonUp += (s, e) => { Select(idx); var r2 = results[idx]; HidePanel(); try { if (r2.open != null) r2.open(); else if (r2.copyText != null) Clipboard.SetText(r2.copyText); } catch { } };
                rows.Add(row);
                list.Children.Add(row);
            }
            list.Visibility = results.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (sel >= results.Count) sel = results.Count - 1;
            Highlight();
        }

        void Select(int i)
        {
            if (results.Count == 0) return;
            sel = Math.Max(0, Math.Min(results.Count - 1, i));
            Highlight();
            if (sel < rows.Count) rows[sel].BringIntoView();
        }

        void Highlight()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                bool on = i == sel;
                rows[i].Background = on ? accent : Brushes.Transparent;
                var g = (Grid)rows[i].Child;
                foreach (var t in ((StackPanel)g.Children[1]).Children.OfType<TextBlock>()) t.Foreground = on ? Brushes.White : (t.FontSize >= 15 ? fg : fg2);
                ((TextBlock)rows[i].Tag).Visibility = on ? Visibility.Visible : Visibility.Hidden;
                ((TextBlock)rows[i].Tag).Foreground = Brushes.White;
                var gl = g.Children[0] as TextBlock; if (gl != null) gl.Foreground = on ? Brushes.White : accent;
            }
        }
    }
}

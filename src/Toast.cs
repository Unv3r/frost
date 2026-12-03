// Frost bildirim kartı (sağ üstte, odağı çalmaz), hatırlatıcılar ve pil uyarıları
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Frost
{
    public class FrostToast : FrostPanel
    {
        static readonly List<FrostToast> open = new List<FrostToast>();
        DispatcherTimer life;

        FrostToast(DockWindow d, string glyph, string title, string body, Tuple<string, Action, bool>[] buttons, int seconds) : base(d, "Frost Bildirim")
        {
            Width = 340; SizeToContent = SizeToContent.Height;
            CloseOnDeactivate = false; ShowActivated = false;
            SourceInitialized += (s, e) => N.SetWindowLong(hwnd, -20, N.GetWindowLong(hwnd, -20) | 0x08000000);   // WS_EX_NOACTIVATE
            var sp = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = accent, VerticalAlignment = VerticalAlignment.Top, Child = Glyph(glyph, 17, Brushes.White) };
            head.Children.Add(ic);
            var tx = new StackPanel { Margin = new Thickness(11, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(T(title, 13.5, fg, FontWeights.SemiBold));
            if (!string.IsNullOrEmpty(body)) { var b = T(body, 12.5, fg2, FontWeights.Normal); b.TextWrapping = TextWrapping.Wrap; b.Margin = new Thickness(0, 2, 0, 0); tx.Children.Add(b); }
            Grid.SetColumn(tx, 1); head.Children.Add(tx);
            var x = Clickable(Glyph("", 10, fg2), Close2, 6); x.Width = 22; x.Height = 22; x.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(x, 2); head.Children.Add(x);
            sp.Children.Add(head);
            if (buttons != null && buttons.Length > 0)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
                foreach (var bt in buttons)
                {
                    var a = bt.Item2;
                    var btn = new Border { Child = T(bt.Item1, 12.5, bt.Item3 ? Brushes.White : fg, FontWeights.SemiBold), Padding = new Thickness(12, 5, 12, 6), CornerRadius = new CornerRadius(7), Margin = new Thickness(8, 0, 0, 0), Background = bt.Item3 ? accent : field, Cursor = Cursors.Hand };
                    btn.MouseLeftButtonUp += (s, e) => { e.Handled = true; Close2(); if (a != null) a(); };
                    row.Children.Add(btn);
                }
                sp.Children.Add(row);
            }
            frame.Child = sp;
            if (seconds > 0)
            {
                life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
                life.Tick += (s, e) => { if (IsMouseOver) return; Close2(); };
                life.Start();
            }
        }

        void Close2()
        {
            if (life != null) life.Stop();
            open.Remove(this);
            try { Close(); } catch { }
            Restack();
        }

        public override void HidePanel() { Close2(); }

        static void Restack()
        {
            double y = 40;
            foreach (var t in open) { t.Top = y; y += t.ActualHeight + 10; }
        }

        // glyph: Fluent simgesi; buttons: (etiket, işlem, birincil mi); seconds: 0 = kullanıcı kapatana kadar
        public static void Show(DockWindow d, string glyph, string title, string body, Tuple<string, Action, bool>[] buttons, int seconds, bool sound)
        {
            try
            {
                var t = new FrostToast(d, glyph, title, body, buttons, seconds);
                t.Left = -10000; t.Top = -10000;
                t.Show();
                t.UpdateLayout();
                t.Left = SystemParameters.PrimaryScreenWidth - t.ActualWidth - 10;
                open.Add(t);
                Restack();
                var tr = new TranslateTransform(30, 0);
                t.frame.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(30, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                t.frame.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                if (sound) Chime();
            }
            catch (Exception ex) { DockWindow.Log("Bildirim gösterilemedi: " + ex.Message); }
        }

        public static void Chime()
        {
            try
            {
                string wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Windows Notify Calendar.wav");
                if (File.Exists(wav)) new SoundPlayer(wav).Play(); else SystemSounds.Asterisk.Play();
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ hatırlatıcılar
    public class Reminder { public string id { get; set; } public DateTime when { get; set; } public string text { get; set; } }

    public static class Reminders
    {
        static string FilePath { get { return Path.Combine(DockWindow.Dir, "reminders.json"); } }
        static List<Reminder> list;
        static DispatcherTimer timer;
        static DockWindow dock;
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        public static List<Reminder> All { get { Load(); return list.OrderBy(r => r.when).ToList(); } }

        static void Load()
        {
            if (list != null) return;
            list = new List<Reminder>();
            try { if (File.Exists(FilePath)) list = new JavaScriptSerializer().Deserialize<List<Reminder>>(File.ReadAllText(FilePath)) ?? new List<Reminder>(); }
            catch (Exception ex) { DockWindow.Log("Hatırlatıcılar okunamadı: " + ex.Message); }
            foreach (var r in list) r.when = r.when.ToLocalTime();
        }

        public static event Action Changed;   // liste değişti (widget yenilensin)

        static void Save()
        {
            try { Directory.CreateDirectory(DockWindow.Dir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(list)); }
            catch (Exception ex) { DockWindow.Log("Hatırlatıcılar kaydedilemedi: " + ex.Message); }
            var c = Changed; if (c != null) c();
        }

        public static void Start(DockWindow d)
        {
            dock = d; Load();
            if (timer != null) return;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            timer.Tick += (s, e) => Check();
            timer.Start();
            Check();
        }

        public static void Add(DateTime when, string text)
        {
            Load();
            list.Add(new Reminder { id = Guid.NewGuid().ToString("N"), when = when, text = text });
            Save();
            if (dock != null)
                FrostToast.Show(dock, "", L.T("Hatırlatıcı kuruldu", "Reminder set"), Describe(when) + " · " + text, null, 4, false);
        }

        public static void Remove(string id) { Load(); list.RemoveAll(r => r.id == id); Save(); }

        static void Check()
        {
            var due = list.Where(r => r.when <= DateTime.Now).ToList();
            if (due.Count == 0) return;
            foreach (var r in due)
            {
                list.Remove(r);
                string text = r.text;
                FrostToast.Show(dock, "", L.T("Hatırlatıcı", "Reminder"), text,
                    new[]
                    {
                        Tuple.Create(L.T("10 dk ertele", "Snooze 10 min"), (Action)(() => Add(DateTime.Now.AddMinutes(10), text)), false),
                        Tuple.Create(L.T("Tamam", "OK"), (Action)null, true)
                    }, 0, true);
            }
            Save();
        }

        public static string Describe(DateTime when)
        {
            var today = DateTime.Today;
            string day = when.Date == today ? L.T("Bugün", "Today") : when.Date == today.AddDays(1) ? L.T("Yarın", "Tomorrow") : when.ToString(L.En ? "d MMM" : "d MMM", L.En ? CultureInfo.InvariantCulture : Tr);
            return day + " " + when.ToString("HH:mm");
        }

        static readonly string[] Prefixes = { "hatırlat", "hatirlat", "hatırlatıcı", "remind me", "remind" };

        // "hatırlat" ile mi başlıyor? (sorgunun kalanını döndürür)
        public static bool IsReminderQuery(string q, out string rest)
        {
            rest = null;
            string s = q.Trim();
            foreach (var p in Prefixes.OrderByDescending(p => p.Length))
                if (s.StartsWith(p, StringComparison.CurrentCultureIgnoreCase) && (s.Length == p.Length || s[p.Length] == ' '))
                { rest = s.Substring(p.Length).Trim(); return true; }
            return false;
        }

        // "15:30 toplantı", "yarın 9:00 spor", "10 dk çay", "in 2 hours call mom", "at 7pm" → zaman + metin
        public static bool Parse(string rest, out DateTime when, out string text)
        {
            when = DateTime.MinValue; text = null;
            string s = " " + rest.Trim() + " ";
            bool tomorrow = false;
            var mt = Regex.Match(s, @"\s(yarın|yarin|tomorrow)\s", RegexOptions.IgnoreCase);
            if (mt.Success) { tomorrow = true; s = s.Remove(mt.Index, mt.Length - 1); }
            s = Regex.Replace(s, @"\s(in|at|saat|sonra|içinde|icinde)(?=\s)", " ", RegexOptions.IgnoreCase);

            var rel = Regex.Match(s, @"\s(\d+(?:[.,]\d+)?)\s*(dk|dakika|min|mins|minute|minutes|m|sa|saat|h|hr|hrs|hour|hours|sn|saniye|s|sec|secs|seconds)(?=\s)", RegexOptions.IgnoreCase);
            var abs = Regex.Match(s, @"\s(\d{1,2})(?:[:.](\d{2}))?\s*(am|pm)?(?=\s)", RegexOptions.IgnoreCase);
            if (rel.Success)
            {
                double n = double.Parse(rel.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                string u = rel.Groups[2].Value.ToLowerInvariant();
                TimeSpan d = u.StartsWith("s") && u != "sa" && u != "saat" ? TimeSpan.FromSeconds(n)
                           : (u == "sa" || u == "saat" || u.StartsWith("h")) ? TimeSpan.FromHours(n) : TimeSpan.FromMinutes(n);
                if (d.TotalSeconds < 1 || d.TotalDays > 60) return false;
                when = DateTime.Now.Add(d);
                if (tomorrow) when = when.AddDays(1);
                s = s.Remove(rel.Index, rel.Length);
            }
            else if (abs.Success && (abs.Groups[2].Success || abs.Groups[3].Success))
            {
                int h = int.Parse(abs.Groups[1].Value), m = abs.Groups[2].Success ? int.Parse(abs.Groups[2].Value) : 0;
                string ap = abs.Groups[3].Value.ToLowerInvariant();
                if (ap == "pm" && h < 12) h += 12; if (ap == "am" && h == 12) h = 0;
                if (h > 23 || m > 59) return false;
                when = DateTime.Today.AddHours(h).AddMinutes(m);
                if (tomorrow) when = when.AddDays(1);
                else if (when <= DateTime.Now) when = when.AddDays(1);
                s = s.Remove(abs.Index, abs.Length);
            }
            else return false;
            text = Regex.Replace(s, @"\s+", " ").Trim();
            if (text.Length == 0) text = L.T("Hatırlatıcı", "Reminder");
            return true;
        }

        // Spotlight sonuçları
        public static IEnumerable<SpotResult> Results(string q)
        {
            string rest;
            if (!IsReminderQuery(q, out rest)) yield break;
            DateTime when; string text;
            if (rest.Length > 0 && Parse(rest, out when, out text))
            {
                var w = when; var t = text;
                yield return new SpotResult
                {
                    group = L.T("Hatırlatıcı", "Reminder"), title = t, subtitle = Describe(w) + "  ·  " + L.T("Enter: hatırlatıcı kur", "Enter: set reminder"),
                    glyph = "", score = 95, open = () => Add(w, t)
                };
            }
            else if (rest.Length > 0)
                yield return new SpotResult { group = L.T("Hatırlatıcı", "Reminder"), title = L.T("Zamanı yaz: 15:30, 10 dk, yarın 9:00", "Add a time: 15:30, 10 min, tomorrow 9:00"), subtitle = L.T("Örnek: hatırlat 15:30 toplantı", "Example: remind 3:30pm meeting"), glyph = "", score = 95 };
            foreach (var r in All)
            {
                string id = r.id;
                yield return new SpotResult { group = L.T("Kurulu hatırlatıcılar", "Upcoming reminders"), title = r.text, subtitle = Describe(r.when) + "  ·  " + L.T("Enter: sil", "Enter: delete"), glyph = "", score = 1, open = () => Remove(id) };
            }
        }
    }

    // ------------------------------------------------------------------ pil uyarıları
    public class BatteryWatch
    {
        readonly DockWindow dock;
        readonly DispatcherTimer timer;
        int lastWarned = 101, lastP = -1; bool fullShown;

        public BatteryWatch(DockWindow d)
        {
            dock = d;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        public void Stop() { timer.Stop(); }

        void Tick()
        {
            if (!dock.Config.batteryAlerts) return;
            SYSTEM_POWER_STATUS s;
            if (!MB.GetSystemPowerStatus(out s) || (s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255 || s.BatteryLifePercent > 100) return;   // pil yok
            Check(s.BatteryLifePercent, s.ACLineStatus == 1);
        }

        public void Check(int p, bool charging)
        {
            if (charging)
            {
                lastWarned = 101;
                if (p >= 100 && !fullShown && lastP >= 0 && lastP < 100)
                {
                    fullShown = true;
                    FrostToast.Show(dock, "", L.T("Pil doldu", "Battery full"), L.T("Şarj aletini çıkarabilirsin.", "You can unplug the charger."), null, 8, true);
                }
            }
            else
            {
                fullShown = false;
                int level = p <= 10 ? 10 : p <= 20 ? 20 : 101;
                if (level < lastWarned)
                {
                    lastWarned = level;
                    FrostToast.Show(dock, level == 10 ? "" : "", L.T("Pil azaldı", "Battery low"),
                        string.Format(L.T("%{0} kaldı. Şarj aletini tak ya da pil tasarrufunu aç.", "{0}% left. Plug in or turn on battery saver."), p),
                        new[] { Tuple.Create(L.T("Pil tasarrufu", "Battery saver"), (Action)(() => { try { System.Diagnostics.Process.Start("ms-settings:batterysaver"); } catch { } }), false), Tuple.Create(L.T("Tamam", "OK"), (Action)null, true) },
                        level == 10 ? 0 : 15, true);
                }
            }
            lastP = p;
        }
    }
}

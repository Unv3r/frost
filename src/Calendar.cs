// Frost takvim paneli: menü çubuğundaki saate tıklayınca açılır. Ay görünümü, hafta numaraları, resmi tatiller ve bayramlar,
// yaklaşan tatiller ve Windows bildirim merkezine geçiş.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Frost
{
    public static class Holidays
    {
        static readonly HashSet<DateTime> later = new HashSet<DateTime>();   // bayramların 2., 3., 4. günleri (yaklaşanlar listesinde tekrar etmesin)
        static readonly Dictionary<int, Dictionary<DateTime, string>> cache = new Dictionary<int, Dictionary<DateTime, string>>();

        public static bool Turkey
        {
            get
            {
                try { return RegionInfo.CurrentRegion.TwoLetterISORegionName == "TR" || !L.En; } catch { return !L.En; }
            }
        }

        // Türkiye resmi tatilleri; bayramlar Ümmü'l-Kurra takviminden hesaplanır (Diyanet ile genellikle aynı gün)
        public static Dictionary<DateTime, string> Year(int y)
        {
            Dictionary<DateTime, string> d;
            if (cache.TryGetValue(y, out d)) return d;
            d = new Dictionary<DateTime, string>();
            if (Turkey)
            {
                Action<int, int, string, string> f = (m, day, tr, en) => d[new DateTime(y, m, day)] = L.T(tr, en);
                f(1, 1, "Yılbaşı", "New Year's Day");
                f(4, 23, "Ulusal Egemenlik ve Çocuk Bayramı", "National Sovereignty and Children's Day");
                f(5, 1, "Emek ve Dayanışma Günü", "Labour and Solidarity Day");
                f(5, 19, "Atatürk'ü Anma, Gençlik ve Spor Bayramı", "Commemoration of Atatürk, Youth and Sports Day");
                f(7, 15, "Demokrasi ve Millî Birlik Günü", "Democracy and National Unity Day");
                f(8, 30, "Zafer Bayramı", "Victory Day");
                f(10, 29, "Cumhuriyet Bayramı", "Republic Day");
                try
                {
                    var h = new UmAlQuraCalendar();
                    for (int hy = h.GetYear(new DateTime(y, 1, 1)); hy <= h.GetYear(new DateTime(y, 12, 31)); hy++)
                    {
                        Religious(d, y, h.ToDateTime(hy, 10, 1, 0, 0, 0, 0), 3, "Ramazan Bayramı", "Eid al-Fitr");
                        Religious(d, y, h.ToDateTime(hy, 12, 10, 0, 0, 0, 0), 4, "Kurban Bayramı", "Eid al-Adha");
                    }
                }
                catch { }
            }
            cache[y] = d;
            return d;
        }

        static void Religious(Dictionary<DateTime, string> d, int y, DateTime first, int days, string tr, string en)
        {
            var eve = first.AddDays(-1);
            if (eve.Year == y && !d.ContainsKey(eve)) d[eve] = L.T(tr, en) + " " + L.T("arifesi", "eve");
            for (int i = 0; i < days; i++)
            {
                var dt = first.AddDays(i);
                if (dt.Year != y) continue;
                d[dt] = L.En ? en + ", day " + (i + 1) : tr + " " + (i + 1) + ". gün";
                if (i > 0) later.Add(dt);
            }
        }

        public static string Of(DateTime day) { string n; return Year(day.Year).TryGetValue(day.Date, out n) ? n : null; }

        public static IEnumerable<KeyValuePair<DateTime, string>> Upcoming(DateTime from, int count)
        {
            return Year(from.Year).Concat(Year(from.Year + 1)).Where(kv => kv.Key >= from.Date)
                .OrderBy(kv => kv.Key).Where(kv => !later.Contains(kv.Key)).Take(count);
        }
    }

    public class CalendarPanel : FrostPanel
    {
        const double W = 330;
        readonly StackPanel body;
        DateTime month, selected;

        public CalendarPanel(DockWindow d) : base(d, "Frost Takvim")
        {
            Width = W; SizeToContent = SizeToContent.Height;
            body = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
            frame.Child = body;
            frame.CornerRadius = new CornerRadius(14);
        }

        public void Toggle()
        {
            if (IsOpen) { HidePanel(); return; }
            var ps = dock.PointerScreen; ShowAt(ps.Right - W - 10, ps.Top + 36);
        }

        protected override void OnBeforeShow()
        {
            month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            selected = DateTime.Today;
            Build();
        }

        void Build()
        {
            body.Children.Clear();
            var c = L.Culture;
            var today = DateTime.Today;
            // başlık: bugünün tarihi
            body.Children.Add(T(today.ToString("dddd", c), 13, accent, FontWeights.SemiBold));
            body.Children.Add(T(today.ToString(L.En ? "MMMM d, yyyy" : "d MMMM yyyy", c), 20, fg, FontWeights.SemiBold));
            var wk = T(string.Format(L.T("{0}. hafta · yılın {1}. günü", "Week {0} · day {1} of the year"), Iso(today), today.DayOfYear), 11.5, fg2, FontWeights.Normal);
            wk.Margin = new Thickness(0, 2, 0, 10);
            body.Children.Add(wk);

            // ay gezinme
            var nav = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nav.Children.Add(T(c.TextInfo.ToTitleCase(month.ToString("MMMM yyyy", c)), 14, fg, FontWeights.SemiBold));
            var np = new StackPanel { Orientation = Orientation.Horizontal };
            np.Children.Add(Clickable(Pad(Glyph("", 11, fg)), () => { month = month.AddMonths(-1); Build(); }, 6));
            np.Children.Add(Clickable(new Border { Padding = new Thickness(8, 3, 8, 3), Child = T(L.T("Bugün", "Today"), 12, fg, FontWeights.Normal) }, () => { month = new DateTime(today.Year, today.Month, 1); selected = today; Build(); }, 6));
            np.Children.Add(Clickable(Pad(Glyph("", 11, fg)), () => { month = month.AddMonths(1); Build(); }, 6));
            Grid.SetColumn(np, 1); nav.Children.Add(np);
            body.Children.Add(nav);

            // ızgara: hafta numarası + 7 gün
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            for (int i = 0; i < 7; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int r = 0; r < 7; r++) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(r == 0 ? 22 : 34) });
            var first = DayOfWeek.Monday;
            for (int i = 0; i < 7; i++)
            {
                var dn = T(c.DateTimeFormat.GetShortestDayName((DayOfWeek)(((int)first + i) % 7)), 11, fg2, FontWeights.SemiBold);
                dn.HorizontalAlignment = HorizontalAlignment.Center;
                Grid.SetColumn(dn, i + 1); g.Children.Add(dn);
            }
            int offset = ((int)month.DayOfWeek - (int)first + 7) % 7;
            var start = month.AddDays(-offset);
            for (int r = 0; r < 6; r++)
            {
                var wn = T(Iso(start.AddDays(r * 7)).ToString(), 10.5, fg2, FontWeights.Normal);
                wn.HorizontalAlignment = HorizontalAlignment.Center; wn.Opacity = 0.7;
                Grid.SetRow(wn, r + 1); g.Children.Add(wn);
                for (int i = 0; i < 7; i++)
                {
                    var day = start.AddDays(r * 7 + i);
                    bool inMonth = day.Month == month.Month, isToday = day == today, isSel = day == selected && !isToday;
                    string hol = Holidays.Of(day);
                    bool weekend = day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday;
                    var txt = T(day.Day.ToString(), 13, isToday ? Brushes.White : hol != null ? B(dark ? "#FFFF6961" : "#FFD70015") : fg, isToday || hol != null ? FontWeights.SemiBold : FontWeights.Normal);
                    txt.HorizontalAlignment = HorizontalAlignment.Center;
                    txt.Opacity = inMonth ? (weekend && hol == null ? 0.75 : 1) : 0.3;
                    var cell = new Border
                    {
                        Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Child = txt, Cursor = Cursors.Hand,
                        Background = isToday ? accent : isSel ? hover : Brushes.Transparent,
                        BorderBrush = isSel ? accent : null, BorderThickness = new Thickness(isSel ? 1 : 0),
                        ToolTip = hol
                    };
                    var dd = day;
                    cell.MouseLeftButtonUp += (s, e) => { e.Handled = true; selected = dd; if (dd.Month != month.Month) month = new DateTime(dd.Year, dd.Month, 1); Build(); };
                    Grid.SetRow(cell, r + 1); Grid.SetColumn(cell, i + 1); g.Children.Add(cell);
                }
            }
            body.Children.Add(g);

            // seçili gün
            var info = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            int diff = (int)(selected - today).TotalDays;
            string rel = diff == 0 ? L.T("Bugün", "Today") : diff == 1 ? L.T("Yarın", "Tomorrow") : diff == -1 ? L.T("Dün", "Yesterday")
                : diff > 0 ? string.Format(L.T("{0} gün sonra", "in {0} days"), diff) : string.Format(L.T("{0} gün önce", "{0} days ago"), -diff);
            info.Children.Add(T(selected.ToString(L.En ? "dddd, MMMM d" : "d MMMM dddd", c) + "  ·  " + rel, 12.5, fg, FontWeights.Normal));
            string sh = Holidays.Of(selected);
            if (sh != null) info.Children.Add(T(sh, 12, B(dark ? "#FFFF6961" : "#FFD70015"), FontWeights.SemiBold));
            foreach (var ev in CalendarEvents.OnDay(selected).Take(6))
            {
                var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = ev.reminder ? fg2 : accent, HorizontalAlignment = HorizontalAlignment.Left });
                var tt = T(ev.title, 12.5, fg, FontWeights.Normal); Grid.SetColumn(tt, 1); row.Children.Add(tt);
                string when = ev.allDay ? L.T("Tüm gün", "All day") : ev.reminder || ev.end <= ev.start ? ev.start.ToString("HH:mm") : ev.start.ToString("HH:mm") + "–" + ev.end.ToString("HH:mm");
                var wt = T(when, 12, fg2, FontWeights.Normal); wt.Margin = new Thickness(8, 0, 0, 0); Grid.SetColumn(wt, 2); row.Children.Add(wt);
                info.Children.Add(row);
            }
            body.Children.Add(new Border { Child = info, Background = field, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 6, 0, 0) });

            // yaklaşan tatiller
            var up = Holidays.Upcoming(today.AddDays(1), 3).ToList();
            if (up.Count > 0)
            {
                var h = T(L.T("YAKLAŞAN TATİLLER", "UPCOMING HOLIDAYS"), 10.5, fg2, FontWeights.SemiBold);
                h.Margin = new Thickness(2, 12, 0, 4);
                body.Children.Add(h);
                foreach (var kv in up)
                {
                    var row = new Grid { Margin = new Thickness(2, 2, 2, 2) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.Children.Add(T(kv.Value, 12.5, fg, FontWeights.Normal));
                    int days = (int)(kv.Key - today).TotalDays;
                    var r2 = T(kv.Key.ToString(L.En ? "MMM d" : "d MMM", c) + "  ·  " + string.Format(L.T("{0} gün", "{0} d"), days), 12, fg2, FontWeights.Normal);
                    r2.Margin = new Thickness(10, 0, 0, 0);
                    Grid.SetColumn(r2, 1); row.Children.Add(r2);
                    var kd = kv.Key;
                    body.Children.Add(Clickable(row, () => { selected = kd; month = new DateTime(kd.Year, kd.Month, 1); Build(); }, 6));
                }
            }

            // alt düğmeler
            var bottom = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var b1 = Wide("", L.T("Bildirimler", "Notifications"), () => { HidePanel(); DockWindow.SendCombo(0x5B, 0x4E); });
            b1.Margin = new Thickness(0, 0, 4, 0);
            var b2 = Wide("", L.T("Tarih ve saat", "Date & time"), () => { HidePanel(); try { Process.Start(new ProcessStartInfo("ms-settings:dateandtime") { UseShellExecute = true }); } catch { } });
            b2.Margin = new Thickness(4, 0, 0, 0);
            Grid.SetColumn(b2, 1);
            bottom.Children.Add(b1); bottom.Children.Add(b2);
            body.Children.Add(bottom);
        }

        static UIElement Pad(UIElement e) { return new Border { Child = e, Padding = new Thickness(8, 5, 8, 5), Background = Brushes.Transparent }; }

        Border Wide(string glyph, string text, Action a)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(Glyph(glyph, 13, fg));
            var t = T(text, 12.5, fg, FontWeights.Normal); t.Margin = new Thickness(7, 0, 0, 0);
            sp.Children.Add(t);
            var b = new Border { Child = sp, Height = 34, CornerRadius = new CornerRadius(9), Background = field, BorderBrush = line, BorderThickness = new Thickness(0.5), Cursor = Cursors.Hand };
            b.MouseEnter += (s, e) => b.Background = hover;
            b.MouseLeave += (s, e) => b.Background = field;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; a(); };
            return b;
        }

        static int Iso(DateTime d)
        {
            var day = CultureInfo.InvariantCulture.Calendar.GetDayOfWeek(d);
            if (day >= DayOfWeek.Monday && day <= DayOfWeek.Wednesday) d = d.AddDays(3);
            return CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(d, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
        }
    }
}

// Takvim etkinlikleri: menü çubuğunda sıradaki etkinlik ve takvim panelinde günün etkinlikleri.
// Kaynaklar: Windows takvimi (Windows'a eklenen hesaplar; WinRT AppointmentManager, salt okunur),
// Frost hatırlatıcıları ve isteğe bağlı iCal (.ics) bağlantıları (Google, Outlook.com, iCloud "gizli adres").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace Frost
{
    public class CalEvent
    {
        public DateTime start, end;   // yerel saat
        public bool allDay;
        public string title;
        public bool reminder;
    }

    public static class CalendarEvents
    {
        static DockWindow dock;
        static DispatcherTimer timer;
        static List<CalEvent> windowsEvents = new List<CalEvent>(), icsEvents = new List<CalEvent>();
        static DateTime icsFetched = DateTime.MinValue;
        static string icsFetchedFor;
        static volatile bool busy;
        public static event Action Changed;
        public static string LastIcsError;

        public static void Start(DockWindow d)
        {
            dock = d;
            if (timer != null) return;
            timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
            timer.Tick += (s, e) => Refresh(false);
            timer.Start();
            Refresh(false);
        }

        // force: iCal bağlantısı değişti, hemen yeniden indir
        public static void Refresh(bool force)
        {
            if (busy || dock == null) return;
            busy = true;
            string urls = dock.Config.calendarIcs ?? "";
            bool fetchIcs = force || urls != icsFetchedFor || (DateTime.Now - icsFetched).TotalMinutes >= 15;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<CalEvent> win = ReadWindows(), ics = null; string err = null;
                if (fetchIcs)
                {
                    ics = new List<CalEvent>();
                    foreach (var u in urls.Split(new[] { '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        try { ics.AddRange(Ics.Parse(Download(u), DateTime.Now.AddDays(-1), DateTime.Now.AddDays(45))); }
                        catch (Exception ex) { err = ex.Message; DockWindow.Log("Takvim bağlantısı okunamadı: " + ex.Message); }
                    }
                }
                dock.Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    if (win != null) windowsEvents = win;
                    if (ics != null) { icsEvents = ics; icsFetched = DateTime.Now; icsFetchedFor = urls; LastIcsError = err; }
                    var c = Changed; if (c != null) c();
                }));
            });
        }

        static string Download(string url)
        {
            url = url.Trim();
            if (url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) url = "https://" + url.Substring(9);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient())
            {
                wc.Encoding = Encoding.UTF8;
                wc.Headers[HttpRequestHeader.UserAgent] = "Frost";
                return wc.DownloadString(url);
            }
        }

        static List<CalEvent> ReadWindows()
        {
#if NOMEDIA
            return null;
#else
            try
            {
                var store = Windows.ApplicationModel.Appointments.AppointmentManager.RequestStoreAsync(Windows.ApplicationModel.Appointments.AppointmentStoreAccessType.AllCalendarsReadOnly).AsTask().Result;
                if (store == null) return new List<CalEvent>();
                var list = store.FindAppointmentsAsync(DateTimeOffset.Now.AddDays(-1), TimeSpan.FromDays(46)).AsTask().Result;
                var r = new List<CalEvent>();
                foreach (var a in list)
                {
                    if (a.IsCanceledMeeting) continue;
                    var s = a.StartTime.LocalDateTime;
                    r.Add(new CalEvent { start = s, end = s + a.Duration, allDay = a.AllDay, title = string.IsNullOrWhiteSpace(a.Subject) ? L.T("Etkinlik", "Event") : a.Subject.Trim() });
                }
                return r;
            }
            catch (Exception ex) { DockWindow.Log("Windows takvimi okunamadı: " + ex.GetBaseException().Message); return null; }
#endif
        }

        // Tüm kaynaklar birlikte, başlangıca göre sıralı
        public static List<CalEvent> All()
        {
            var r = new List<CalEvent>(windowsEvents);
            r.AddRange(icsEvents);
            try { foreach (var m in Reminders.All) r.Add(new CalEvent { start = m.when, end = m.when, title = m.text, reminder = true }); } catch { }
            return r.OrderBy(e => e.start).ToList();
        }

        public static List<CalEvent> OnDay(DateTime day)
        {
            var d0 = day.Date; var d1 = d0.AddDays(1);
            return All().Where(e => e.start < d1 && (e.end > d0 || e.start >= d0)).OrderBy(e => e.allDay ? 0 : 1).ThenBy(e => e.start).ToList();
        }

        // Menü çubuğu için: süren ya da 12 saat içinde başlayacak ilk (tüm gün olmayan) etkinlik
        public static CalEvent Next()
        {
            var now = DateTime.Now;
            return All().FirstOrDefault(e => !e.allDay && (e.end > now || (e.end == e.start && e.start > now.AddMinutes(-1))) && e.start < now.AddHours(12));
        }

        public static string MenuText(CalEvent e)
        {
            if (e == null) return null;
            var now = DateTime.Now;
            string t = e.title;
            if (e.start <= now && e.end > now) return t + " · " + L.T("şimdi", "now");
            double min = Math.Ceiling((e.start - now).TotalMinutes);
            if (min <= 60) return t + " · " + string.Format(L.T("{0} dk sonra", "in {0} min"), Math.Max(1, (int)min));
            return (e.start.Date == now.Date ? "" : L.T("Yarın ", "Tomorrow ")) + e.start.ToString("HH:mm") + "  " + t;
        }
    }

    // ------------------------------------------------------------------ iCalendar (.ics) okuyucu
    // Yeterince geniş: tek ve tüm gün etkinlikleri, saat dilimleri, tekrarlar (günlük / haftalık / aylık / yıllık,
    // INTERVAL, COUNT, UNTIL, BYDAY, BYMONTHDAY), istisna günler (EXDATE) ve değiştirilmiş tekil örnekler.
    public static class Ics
    {
        class Raw { public Dictionary<string, KeyValuePair<Dictionary<string, string>, string>> p = new Dictionary<string, KeyValuePair<Dictionary<string, string>, string>>(); public List<KeyValuePair<Dictionary<string, string>, string>> exdates = new List<KeyValuePair<Dictionary<string, string>, string>>(); }

        static readonly Dictionary<string, string> Iana = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Europe/Istanbul", "Turkey Standard Time" }, { "Asia/Istanbul", "Turkey Standard Time" }, { "UTC", "UTC" }, { "Etc/UTC", "UTC" }, { "GMT", "UTC" },
            { "Europe/London", "GMT Standard Time" }, { "Europe/Berlin", "W. Europe Standard Time" }, { "Europe/Amsterdam", "W. Europe Standard Time" },
            { "Europe/Paris", "Romance Standard Time" }, { "Europe/Madrid", "Romance Standard Time" }, { "Europe/Rome", "W. Europe Standard Time" },
            { "Europe/Moscow", "Russian Standard Time" }, { "Europe/Athens", "GTB Standard Time" }, { "Europe/Kiev", "FLE Standard Time" }, { "Europe/Kyiv", "FLE Standard Time" },
            { "America/New_York", "Eastern Standard Time" }, { "America/Chicago", "Central Standard Time" }, { "America/Denver", "Mountain Standard Time" },
            { "America/Los_Angeles", "Pacific Standard Time" }, { "Asia/Dubai", "Arabian Standard Time" }, { "Asia/Tokyo", "Tokyo Standard Time" }, { "Asia/Shanghai", "China Standard Time" }
        };

        public static List<CalEvent> Parse(string text, DateTime from, DateTime to)
        {
            var lines = new List<string>();
            foreach (var l in text.Replace("\r\n", "\n").Split('\n'))
            {
                if ((l.StartsWith(" ") || l.StartsWith("\t")) && lines.Count > 0) lines[lines.Count - 1] += l.Substring(1);
                else lines.Add(l);
            }
            var events = new List<Raw>();
            Raw cur = null; int depth = 0;
            foreach (var l in lines)
            {
                if (l == "BEGIN:VEVENT") { cur = new Raw(); depth = 0; continue; }
                if (cur == null) continue;
                if (l.StartsWith("BEGIN:")) { depth++; continue; }   // VALARM vb.
                if (l.StartsWith("END:")) { if (depth > 0) { depth--; continue; } if (l == "END:VEVENT") { events.Add(cur); cur = null; } continue; }
                if (depth > 0) continue;
                int colon = IndexOfColon(l);
                if (colon < 0) continue;
                var head = l.Substring(0, colon).Split(';');
                var prm = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < head.Length; i++) { int eq = head[i].IndexOf('='); if (eq > 0) prm[head[i].Substring(0, eq)] = head[i].Substring(eq + 1).Trim('"'); }
                var kv = new KeyValuePair<Dictionary<string, string>, string>(prm, l.Substring(colon + 1));
                string name = head[0].ToUpperInvariant();
                if (name == "EXDATE") cur.exdates.Add(kv); else cur.p[name] = kv;
            }

            // değiştirilmiş örnekler (RECURRENCE-ID) ana seriden düşülür
            var overridden = new HashSet<string>();
            foreach (var r in events.Where(r => r.p.ContainsKey("RECURRENCE-ID") && r.p.ContainsKey("UID")))
            {
                bool ad; var t = Time(r.p["RECURRENCE-ID"], out ad);
                if (t.HasValue) overridden.Add(r.p["UID"].Value + "|" + t.Value.ToString("yyyyMMddHHmm"));
            }

            var res = new List<CalEvent>();
            foreach (var r in events)
            {
                try
                {
                    if (!r.p.ContainsKey("DTSTART")) continue;
                    if (r.p.ContainsKey("STATUS") && r.p["STATUS"].Value.Trim().ToUpperInvariant() == "CANCELLED") continue;
                    bool allDay; var st = Time(r.p["DTSTART"], out allDay);
                    if (!st.HasValue) continue;
                    TimeSpan dur;
                    bool ad2;
                    if (r.p.ContainsKey("DTEND")) { var en = Time(r.p["DTEND"], out ad2); dur = en.HasValue ? en.Value - st.Value : TimeSpan.Zero; }
                    else if (r.p.ContainsKey("DURATION")) dur = Duration(r.p["DURATION"].Value);
                    else dur = allDay ? TimeSpan.FromDays(1) : TimeSpan.Zero;
                    if (dur < TimeSpan.Zero) dur = TimeSpan.Zero;
                    string title = r.p.ContainsKey("SUMMARY") ? Unescape(r.p["SUMMARY"].Value) : L.T("Etkinlik", "Event");
                    string uid = r.p.ContainsKey("UID") ? r.p["UID"].Value : null;

                    var starts = new List<DateTime>();
                    if (r.p.ContainsKey("RRULE") && !r.p.ContainsKey("RECURRENCE-ID"))
                    {
                        var ex = new HashSet<string>();
                        foreach (var e in r.exdates)
                            foreach (var v in e.Value.Split(','))
                            {
                                bool a3; var t = Time(new KeyValuePair<Dictionary<string, string>, string>(e.Key, v), out a3);
                                if (t.HasValue) ex.Add(t.Value.ToString("yyyyMMddHHmm"));
                            }
                        foreach (var s in Expand(r.p["RRULE"].Value, st.Value, r.p["DTSTART"].Key, allDay, to))
                        {
                            string k = s.ToString("yyyyMMddHHmm");
                            if (ex.Contains(k) || (uid != null && overridden.Contains(uid + "|" + k))) continue;
                            starts.Add(s);
                        }
                    }
                    else starts.Add(st.Value);

                    foreach (var s in starts)
                        if (s + dur >= from && s <= to) res.Add(new CalEvent { start = s, end = s + dur, allDay = allDay, title = title });
                }
                catch { }
            }
            return res;
        }

        static int IndexOfColon(string l)
        {
            bool q = false;
            for (int i = 0; i < l.Length; i++) { if (l[i] == '"') q = !q; else if (l[i] == ':' && !q) return i; }
            return -1;
        }

        static string Unescape(string s) { return s.Replace("\\n", " ").Replace("\\N", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\").Trim(); }

        static TimeSpan Duration(string v)
        {
            try { return System.Xml.XmlConvert.ToTimeSpan(v.Trim()); } catch { return TimeSpan.Zero; }
        }

        static TimeZoneInfo Zone(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string w;
            if (Iana.TryGetValue(id, out w)) id = w;
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return null; }
        }

        // DTSTART/DTEND/EXDATE/RECURRENCE-ID değeri → yerel saat
        static DateTime? Time(KeyValuePair<Dictionary<string, string>, string> kv, out bool allDay)
        {
            string v = kv.Value.Trim();
            allDay = false;
            DateTime d;
            if (v.Length == 8 && DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) { allDay = true; return d; }
            bool utc = v.EndsWith("Z");
            if (!DateTime.TryParseExact(v.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return null;
            if (utc) return DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime();
            string tzid; kv.Key.TryGetValue("TZID", out tzid);
            var tz = Zone(tzid);
            if (tz == null) return d;   // yüzen saat ya da bilinmeyen dilim: yerel kabul edilir
            try { return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), tz, TimeZoneInfo.Local); } catch { return d; }
        }

        static readonly string[] Days = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };

        // RRULE: tekrarlar başlangıçtaki "duvar saati"yle üretilir, sonra yerel saate çevrilir (yaz saati geçişleri doğru kalır)
        static IEnumerable<DateTime> Expand(string rule, DateTime localStart, Dictionary<string, string> startParams, bool allDay, DateTime to)
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in rule.Split(';')) { int eq = part.IndexOf('='); if (eq > 0) r[part.Substring(0, eq)] = part.Substring(eq + 1); }
            string freq; r.TryGetValue("FREQ", out freq); freq = (freq ?? "").ToUpperInvariant();
            int interval = 1, count = int.MaxValue; string s;
            if (r.TryGetValue("INTERVAL", out s)) int.TryParse(s, out interval);
            if (interval < 1) interval = 1;
            if (r.TryGetValue("COUNT", out s)) int.TryParse(s, out count);
            DateTime until = DateTime.MaxValue;
            if (r.TryGetValue("UNTIL", out s)) { bool a; var u = Time(new KeyValuePair<Dictionary<string, string>, string>(new Dictionary<string, string>(startParams), s), out a); if (u.HasValue) until = a ? u.Value.AddDays(1).AddTicks(-1) : u.Value; }

            // duvar saati: TZID varsa o dilimde, yoksa yerel
            string tzid; startParams.TryGetValue("TZID", out tzid);
            var tz = allDay ? null : Zone(tzid);
            DateTime wall = tz != null ? TimeZoneInfo.ConvertTime(localStart, TimeZoneInfo.Local, tz) : localStart;
            Func<DateTime, DateTime> toLocal = w => tz != null ? TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(w, DateTimeKind.Unspecified), tz, TimeZoneInfo.Local) : w;

            var byDay = new List<KeyValuePair<int, DayOfWeek>>();
            if (r.TryGetValue("BYDAY", out s))
                foreach (var t in s.Split(','))
                {
                    string code = t.Length >= 2 ? t.Substring(t.Length - 2).ToUpperInvariant() : "";
                    int idx = Array.IndexOf(Days, code);
                    if (idx < 0) continue;
                    int n = 0; if (t.Length > 2) int.TryParse(t.Substring(0, t.Length - 2), out n);
                    byDay.Add(new KeyValuePair<int, DayOfWeek>(n, (DayOfWeek)idx));
                }
            var byMonthDay = new List<int>();
            if (r.TryGetValue("BYMONTHDAY", out s)) foreach (var t in s.Split(',')) { int n; if (int.TryParse(t, out n)) byMonthDay.Add(n); }

            int made = 0, guard = 0;
            var tod = wall.TimeOfDay;
            if (freq == "DAILY" || (freq == "WEEKLY" && byDay.Count == 0) || (freq == "YEARLY" && byDay.Count == 0 && byMonthDay.Count == 0))
            {
                for (int i = 0; guard++ < 20000; i++)
                {
                    DateTime w = freq == "DAILY" ? wall.AddDays(i * interval) : freq == "WEEKLY" ? wall.AddDays(7 * i * interval) : wall.AddYears(i * interval);
                    var l = toLocal(w);
                    if (l > until || made >= count || l > to) yield break;
                    if (freq == "DAILY" && byDay.Count > 0 && !byDay.Any(b => b.Value == w.DayOfWeek)) continue;
                    made++; yield return l;
                }
            }
            else if (freq == "WEEKLY")
            {
                var weekStart = wall.Date.AddDays(-(((int)wall.DayOfWeek + 6) % 7));   // pazartesi
                var days = byDay.Select(b => ((int)b.Value + 6) % 7).Distinct().OrderBy(x => x).ToList();
                for (int wk = 0; guard++ < 20000; wk++)
                {
                    var ws = weekStart.AddDays(7 * wk * interval);
                    foreach (var dd in days)
                    {
                        var w = ws.AddDays(dd) + tod;
                        if (w < wall) continue;
                        var l = toLocal(w);
                        if (l > until || made >= count || l > to) yield break;
                        made++; yield return l;
                    }
                }
            }
            else if (freq == "MONTHLY" || freq == "YEARLY")
            {
                var month0 = new DateTime(wall.Year, wall.Month, 1);
                for (int i = 0; guard++ < 5000; i++)
                {
                    var m = freq == "MONTHLY" ? month0.AddMonths(i * interval) : month0.AddYears(i * interval);
                    if (freq == "YEARLY") m = new DateTime(m.Year, wall.Month, 1);
                    int dim = DateTime.DaysInMonth(m.Year, m.Month);
                    var cands = new List<DateTime>();
                    if (byDay.Count > 0)
                    {
                        foreach (var b in byDay)
                        {
                            var all = Enumerable.Range(1, dim).Select(d => m.AddDays(d - 1)).Where(d => d.DayOfWeek == b.Value).ToList();
                            if (b.Key > 0 && b.Key <= all.Count) cands.Add(all[b.Key - 1]);
                            else if (b.Key < 0 && -b.Key <= all.Count) cands.Add(all[all.Count + b.Key]);
                            else if (b.Key == 0) cands.AddRange(all);
                        }
                    }
                    else if (byMonthDay.Count > 0) { foreach (var d in byMonthDay) { int day = d > 0 ? d : dim + d + 1; if (day >= 1 && day <= dim) cands.Add(m.AddDays(day - 1)); } }
                    else if (wall.Day <= dim) cands.Add(m.AddDays(wall.Day - 1));
                    foreach (var c in cands.Distinct().OrderBy(x => x))
                    {
                        var w = c + tod;
                        if (w < wall) continue;
                        var l = toLocal(w);
                        if (l > until || made >= count || l > to) yield break;
                        made++; yield return l;
                    }
                }
            }
            else yield return localStart;
        }
    }
}

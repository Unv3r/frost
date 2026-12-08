// Spotlight eklemeleri: son kullanılan dosyalar, tarayıcı yer imleri (Chrome, Edge, Brave), sistem komutları ve emoji.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;

namespace Frost
{
    public static class SpotExtras
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string root, int flags);
        static readonly CompareInfo Cmp = new CultureInfo("tr-TR").CompareInfo;
        const CompareOptions IC = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

        static bool Match(string text, string q)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var w in q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (Cmp.IndexOf(text, w, IC) < 0) return false;
            return true;
        }

        static int WordScore(string text, string q)
        {
            if (Cmp.IsPrefix(text, q, IC)) return 78;
            foreach (var w in text.Split(new[] { ' ', '-', '_', '.', ',' }, StringSplitOptions.RemoveEmptyEntries)) if (Cmp.IsPrefix(w, q, IC)) return 70;
            return 55;
        }

        // ---------------------------------------------------------- son kullanılan dosyalar (Windows'un "Son" klasörü)
        static List<Tuple<string, DateTime>> recent; static DateTime recentAt;

        static List<Tuple<string, DateTime>> Recent()
        {
            if (recent != null && (DateTime.Now - recentAt).TotalSeconds < 30) return recent;
            var l = new List<Tuple<string, DateTime>>();
            try
            {
                string dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTime).Take(150))
                    l.Add(Tuple.Create(f.FullName, f.LastWriteTime));
            }
            catch { }
            recent = l; recentAt = DateTime.Now;
            return l;
        }

        public static IEnumerable<SpotResult> RecentFiles(string q, int max)
        {
            int n = 0;
            foreach (var r in Recent())
            {
                string name = Path.GetFileNameWithoutExtension(r.Item1);
                if (q.Length > 0 && !Match(name, q)) continue;
                string target = Shortcut(r.Item1);
                if (target == null || (!File.Exists(target) && !Directory.Exists(target))) continue;
                if (target.IndexOf("\\AppData\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string t = target;
                ImageSourceHolder ic = new ImageSourceHolder(t);
                yield return new SpotResult
                {
                    group = L.T("Son Kullanılanlar", "Recent"), title = Path.GetFileName(t.TrimEnd('\\')), subtitle = Path.GetDirectoryName(t) + "  ·  " + Ago(r.Item2),
                    icon = ic.Get(), path = t, score = q.Length == 0 ? 0 : WordScore(name, q) - 4,
                    open = () => Process.Start(new ProcessStartInfo(t) { UseShellExecute = true }),
                    reveal = () => Process.Start("explorer.exe", "/select,\"" + t + "\"")
                };
                if (++n >= max) yield break;
            }
        }

        class ImageSourceHolder
        {
            readonly string p; public ImageSourceHolder(string path) { p = path; }
            public System.Windows.Media.ImageSource Get() { try { var i = Shell.Icon(p, true, 64); if (i != null && i.CanFreeze) i.Freeze(); return i; } catch { return null; } }
        }

        static readonly Dictionary<string, string> lnkCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static dynamic wsh;
        static string Shortcut(string lnk)
        {
            string t;
            if (lnkCache.TryGetValue(lnk, out t)) return t;
            try
            {
                if (wsh == null) wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                t = (string)wsh.CreateShortcut(lnk).TargetPath;
                if (string.IsNullOrEmpty(t)) t = null;
            }
            catch { t = null; }
            lnkCache[lnk] = t;
            return t;
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 60) return L.En ? Math.Max(1, (int)d.TotalMinutes) + " min ago" : Math.Max(1, (int)d.TotalMinutes) + " dk önce";
            if (d.TotalHours < 24) return L.En ? (int)d.TotalHours + " h ago" : (int)d.TotalHours + " sa önce";
            if (d.TotalDays < 7) return L.En ? (int)d.TotalDays + " d ago" : (int)d.TotalDays + " gün önce";
            return t.ToString("d MMM", L.Culture);
        }

        // ---------------------------------------------------------- tarayıcı yer imleri (yalnızca bu bilgisayardaki dosyalardan okunur)
        class Bookmark { public string name, url, browser; }
        static List<Bookmark> marks; static DateTime marksAt;

        static List<Bookmark> Bookmarks()
        {
            if (marks != null && (DateTime.Now - marksAt).TotalMinutes < 5) return marks;
            var l = new List<Bookmark>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var roots = new[]
            {
                Tuple.Create("Chrome", Path.Combine(local, @"Google\Chrome\User Data")),
                Tuple.Create("Edge", Path.Combine(local, @"Microsoft\Edge\User Data")),
                Tuple.Create("Brave", Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data")),
            };
            foreach (var r in roots)
            {
                try
                {
                    if (!Directory.Exists(r.Item2)) continue;
                    foreach (var prof in Directory.GetDirectories(r.Item2).Where(d => { var n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile "); }))
                    {
                        string f = Path.Combine(prof, "Bookmarks");
                        if (!File.Exists(f)) continue;
                        var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                        var root = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                        object rootsObj;
                        if (!root.TryGetValue("roots", out rootsObj)) continue;
                        foreach (var kv in (Dictionary<string, object>)rootsObj) Walk(kv.Value, r.Item1, l);
                    }
                }
                catch (Exception ex) { DockWindow.Log("Yer imleri okunamadı (" + r.Item1 + "): " + ex.Message); }
            }
            marks = l.GroupBy(b => b.url).Select(g => g.First()).ToList(); marksAt = DateTime.Now;
            return marks;
        }

        static void Walk(object node, string browser, List<Bookmark> l)
        {
            var d = node as Dictionary<string, object>;
            if (d == null) return;
            object type, children;
            if (d.TryGetValue("type", out type) && (type as string) == "url")
            {
                object n, u; d.TryGetValue("name", out n); d.TryGetValue("url", out u);
                string url = u as string;
                if (url != null && (url.StartsWith("http://") || url.StartsWith("https://"))) l.Add(new Bookmark { name = (n as string) ?? url, url = url, browser = browser });
            }
            if (d.TryGetValue("children", out children))
            {
                var arr = children as System.Collections.IEnumerable;
                if (arr != null) foreach (var c in arr) Walk(c, browser, l);
            }
        }

        public static IEnumerable<SpotResult> BookmarkResults(string q, int max)
        {
            if (q.Length < 2) return Enumerable.Empty<SpotResult>();
            return Bookmarks().Where(b => Match(b.name, q) || Match(b.url, q))
                .Select(b => new { b, s = Match(b.name, q) ? WordScore(b.name, q) : 50 }).OrderByDescending(x => x.s).Take(max)
                .Select(x =>
                {
                    string url = x.b.url;
                    string host = url; try { host = new Uri(url).Host; } catch { }
                    return new SpotResult
                    {
                        group = L.T("Yer İmleri", "Bookmarks"), title = x.b.name, subtitle = host + "  ·  " + x.b.browser, glyph = "", score = x.s - 6,
                        copyText = url, open = () => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })
                    };
                });
        }

        // ---------------------------------------------------------- sistem komutları
        public static IEnumerable<SpotResult> Commands(DockWindow dock, string q)
        {
            if (q.Length < 2) yield break;
            var list = new List<Tuple<string, string, string, string, Action>>
            {
                // glyph, başlık (tr), başlık (en), anahtar kelimeler, işlem
                Tuple.Create("", "Ekranı kilitle", "Lock screen", "kilitle kilit lock", (Action)(() => MB.LockWorkStation())),
                Tuple.Create("", "Uyku", "Sleep", "uyku uyut sleep", (Action)(() => MB.SetSuspendState(false, false, false))),
                Tuple.Create("", "Bilgisayarı kapat…", "Shut down…", "kapat bilgisayarı kapat shutdown shut down power off", (Action)(() => Confirm(dock, L.T("Bilgisayar kapatılsın mı?", "Shut down the computer?"), L.T("Kapat", "Shut Down"), "/s /t 0"))),
                Tuple.Create("", "Yeniden başlat…", "Restart…", "yeniden başlat restart reboot", (Action)(() => Confirm(dock, L.T("Bilgisayar yeniden başlatılsın mı?", "Restart the computer?"), L.T("Yeniden Başlat", "Restart"), "/r /t 0"))),
                Tuple.Create("", "Oturumu kapat…", "Sign out…", "oturumu kapat çıkış yap sign out log out logoff", (Action)(() => Confirm(dock, L.T("Oturum kapatılsın mı?", "Sign out?"), L.T("Oturumu Kapat", "Sign Out"), "/l"))),
                Tuple.Create("", "Çöp kutusunu boşalt", "Empty Recycle Bin", "çöp kutusu boşalt geri dönüşüm empty trash recycle bin", (Action)(() => SHEmptyRecycleBin(IntPtr.Zero, null, 0))),
                Tuple.Create("", "Çöp kutusunu aç", "Open Recycle Bin", "çöp kutusu geri dönüşüm trash recycle bin", (Action)(() => Process.Start("explorer.exe", "shell:RecycleBinFolder"))),
                Tuple.Create("", "Görev Kontrolü", "Mission Control", "görev kontrolü mission control pencereler masaüstleri", (Action)(() => dock.ToggleMissionControl())),
                Tuple.Create("", "Ekran görüntüsü al", "Take a screenshot", "ekran görüntüsü screenshot yakala", (Action)(() => dock.StartScreenshot("menu"))),
                Tuple.Create("", "Pano geçmişi", "Clipboard history", "pano geçmişi clipboard kopyala", (Action)(() => dock.ShowClipboard())),
                Tuple.Create("", "Odaklanmaya başla", "Start focus session", "odak odaklan zamanlayıcı pomodoro focus timer", (Action)(() => { if (dock.FocusClock != null) dock.FocusClock.Start(dock.Config.focusMinutes > 0 ? dock.Config.focusMinutes : 25); })),
                Tuple.Create("", "Görev Yöneticisi", "Task Manager", "görev yöneticisi task manager işlemler", (Action)(() => Process.Start("taskmgr.exe"))),
                Tuple.Create("", "Frost Ayarları", "Frost Settings", "frost ayarlar settings tercihler", (Action)(() => dock.OpenSettings())),
                Tuple.Create("", "Odak karartma", "Focus dimming", "odak karartma karart dim focus", (Action)(() => dock.ToggleFocusDim())),
                Tuple.Create("", "Sahne Yöneticisi", "Stage Manager", "sahne yöneticisi stage manager pencereler", (Action)(() => dock.ToggleStageManager())),
                Tuple.Create("", "Pencereyi her zaman üstte tut", "Keep window on top", "her zaman üstte sabitle iğnele always on top pin", (Action)(() => dock.ToggleTopmost(N.GetForegroundWindow()))),
                Tuple.Create("", "Ekran koruyucuyu başlat", "Start screen saver", "ekran koruyucu saat screensaver screen saver", (Action)(() => dock.ShowScreensaver())),
                Tuple.Create("", "Koyu / açık modu değiştir", "Toggle dark mode", "koyu mod açık mod tema dark mode light theme", (Action)(() => SystemTheme.SetLight(!SystemTheme.IsLight))),
            };
            foreach (var c in list)
            {
                string title = L.En ? c.Item3 : c.Item2;
                int sc = 0;
                if (Cmp.IsPrefix(title, q, IC)) sc = 88;
                else if (Match(c.Item4 + " " + c.Item2 + " " + c.Item3, q)) sc = 74;
                if (sc == 0) continue;
                var act = c.Item5;
                yield return new SpotResult { group = L.T("Komutlar", "Commands"), title = title, subtitle = L.T("Sistem komutu", "System command"), glyph = c.Item1, score = sc, open = act };
            }
        }

        static void Confirm(DockWindow dock, string question, string ok, string args)
        {
            ConfirmPanel.Ask(dock, question, ok, () =>
            {
                try { Process.Start(new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false }); }
                catch (Exception ex) { DockWindow.Log("Sistem komutu çalışmadı: " + ex.Message); }
            });
        }

        // ---------------------------------------------------------- emoji
        static readonly string[][] Emoji =
        {
            new[] { "😀", "gülen yüz mutlu", "grinning smile happy" }, new[] { "😂", "gülmekten ağlayan kahkaha", "joy laughing tears" },
            new[] { "🤣", "yerlere yatarak gülmek", "rofl rolling laughing" }, new[] { "😊", "gülümseyen utangaç", "blush smiling" },
            new[] { "😍", "kalp gözlü aşık", "heart eyes love" }, new[] { "😘", "öpücük", "kiss blowing" },
            new[] { "😉", "göz kırpan", "wink" }, new[] { "😎", "güneş gözlüklü havalı", "cool sunglasses" },
            new[] { "🤔", "düşünen", "thinking" }, new[] { "🙄", "göz deviren", "eye roll" },
            new[] { "😅", "terleyen gülümseme", "sweat smile" }, new[] { "😭", "hüngür hüngür ağlayan", "sob crying loudly" },
            new[] { "😢", "üzgün ağlayan", "cry sad" }, new[] { "😡", "kızgın öfkeli", "angry rage" },
            new[] { "😱", "çığlık korku", "scream fear" }, new[] { "😴", "uyuyan", "sleeping" },
            new[] { "🤯", "beyni patlayan şok", "mind blown" }, new[] { "🥳", "parti kutlama", "party celebrate" },
            new[] { "🤗", "sarılan", "hug" }, new[] { "🙃", "ters yüz", "upside down" },
            new[] { "😇", "melek masum", "innocent angel halo" }, new[] { "🤩", "yıldız gözlü", "star struck" },
            new[] { "😬", "dişlerini gösteren gergin", "grimace awkward" }, new[] { "🥺", "yalvaran", "pleading puppy eyes" },
            new[] { "😐", "ifadesiz", "neutral face" }, new[] { "🤐", "fermuarlı ağız sus", "zipper mouth" },
            new[] { "🤢", "midesi bulanan", "nauseated sick" }, new[] { "🤒", "hasta ateşli", "sick thermometer" },
            new[] { "💀", "kafatası", "skull dead" }, new[] { "👻", "hayalet", "ghost" },
            new[] { "💩", "kaka", "poop" }, new[] { "🤖", "robot", "robot" },
            new[] { "👍", "beğen başparmak tamam", "thumbs up like ok" }, new[] { "👎", "beğenme", "thumbs down dislike" },
            new[] { "👏", "alkış", "clap applause" }, new[] { "🙏", "lütfen dua teşekkür", "pray please thanks" },
            new[] { "👋", "el sallama selam", "wave hello bye" }, new[] { "👌", "tamam süper", "ok hand" },
            new[] { "✌️", "zafer barış", "victory peace" }, new[] { "🤞", "şans parmak", "crossed fingers luck" },
            new[] { "💪", "güç kas", "muscle strong flex" }, new[] { "🫡", "selam asker", "salute" },
            new[] { "🤝", "tokalaşma anlaşma", "handshake deal" }, new[] { "👀", "gözler bakmak", "eyes look" },
            new[] { "❤️", "kalp kırmızı aşk", "red heart love" }, new[] { "💔", "kırık kalp", "broken heart" },
            new[] { "💙", "mavi kalp", "blue heart" }, new[] { "💚", "yeşil kalp", "green heart" },
            new[] { "💛", "sarı kalp", "yellow heart" }, new[] { "🖤", "siyah kalp", "black heart" },
            new[] { "🔥", "ateş yangın harika", "fire lit" }, new[] { "✨", "parıltı", "sparkles" },
            new[] { "⭐", "yıldız", "star" }, new[] { "🌟", "parlayan yıldız", "glowing star" },
            new[] { "⚡", "şimşek yıldırım elektrik", "lightning zap" }, new[] { "💯", "yüz puan tam", "hundred perfect" },
            new[] { "✅", "onay tamam tik", "check done" }, new[] { "❌", "çarpı hayır yanlış", "cross no wrong" },
            new[] { "⚠️", "uyarı dikkat", "warning" }, new[] { "❓", "soru", "question" },
            new[] { "❗", "ünlem", "exclamation" }, new[] { "🎉", "konfeti kutlama tebrik", "tada celebration congrats" },
            new[] { "🎂", "doğum günü pastası", "birthday cake" }, new[] { "🎁", "hediye", "gift present" },
            new[] { "🏆", "kupa ödül", "trophy" }, new[] { "⚽", "futbol top", "soccer football" },
            new[] { "🏀", "basketbol", "basketball" }, new[] { "🎮", "oyun kolu oyun", "video game controller" },
            new[] { "🎵", "müzik nota", "music note" }, new[] { "🎬", "film klaket", "movie clapper" },
            new[] { "📷", "kamera fotoğraf", "camera photo" }, new[] { "💻", "laptop bilgisayar", "laptop computer" },
            new[] { "📱", "telefon", "phone mobile" }, new[] { "⌨️", "klavye", "keyboard" },
            new[] { "🖱️", "fare", "mouse" }, new[] { "💡", "ampul fikir", "bulb idea" },
            new[] { "📌", "raptiye iğne", "pin pushpin" }, new[] { "📎", "ataş", "paperclip" },
            new[] { "📝", "not yazmak", "memo note" }, new[] { "📅", "takvim", "calendar" },
            new[] { "⏰", "çalar saat alarm", "alarm clock" }, new[] { "⏳", "kum saati bekle", "hourglass wait" },
            new[] { "🔒", "kilit", "lock" }, new[] { "🔑", "anahtar", "key" },
            new[] { "📦", "paket kutu", "package box" }, new[] { "✉️", "zarf mektup e-posta", "envelope mail" },
            new[] { "💰", "para çantası", "money bag" }, new[] { "💸", "uçan para", "money wings" },
            new[] { "📈", "grafik yükseliş", "chart up" }, new[] { "📉", "grafik düşüş", "chart down" },
            new[] { "🚀", "roket", "rocket launch" }, new[] { "✈️", "uçak", "airplane" },
            new[] { "🚗", "araba", "car" }, new[] { "🏠", "ev", "house home" },
            new[] { "☕", "kahve çay", "coffee tea" }, new[] { "🍕", "pizza", "pizza" },
            new[] { "🍔", "hamburger", "burger" }, new[] { "🍺", "bira", "beer" },
            new[] { "🍰", "pasta tatlı", "cake dessert" }, new[] { "🍎", "elma", "apple" },
            new[] { "☀️", "güneş", "sun" }, new[] { "🌙", "ay gece", "moon night" },
            new[] { "🌧️", "yağmur", "rain" }, new[] { "❄️", "kar", "snow" },
            new[] { "🌈", "gökkuşağı", "rainbow" }, new[] { "🌸", "çiçek kiraz", "cherry blossom flower" },
            new[] { "🌹", "gül", "rose" }, new[] { "🌍", "dünya", "earth globe world" },
            new[] { "🐶", "köpek", "dog" }, new[] { "🐱", "kedi", "cat" },
            new[] { "🦊", "tilki", "fox" }, new[] { "🐻", "ayı", "bear" },
            new[] { "🦁", "aslan", "lion" }, new[] { "🐢", "kaplumbağa", "turtle" },
            new[] { "🇹🇷", "türkiye bayrak", "turkey flag" }, new[] { "🏁", "damalı bayrak bitiş", "checkered flag finish" },
            new[] { "➡️", "sağ ok", "right arrow" }, new[] { "⬅️", "sol ok", "left arrow" },
            new[] { "⬆️", "yukarı ok", "up arrow" }, new[] { "⬇️", "aşağı ok", "down arrow" },
            new[] { "♻️", "geri dönüşüm", "recycle" }, new[] { "🧠", "beyin", "brain" },
        };

        public static IEnumerable<SpotResult> Emojis(string q, int max)
        {
            bool forced = q.StartsWith(":");
            string k = q.TrimStart(':').Trim();
            if (k.Length < (forced ? 1 : 3)) return Enumerable.Empty<SpotResult>();
            return Emoji.Where(e => e[1].Split(' ').Concat(e[2].Split(' ')).Any(w => Cmp.IsPrefix(w, k, IC))).Take(max).Select(e => new SpotResult
            {
                group = "Emoji", title = L.En ? e[2] : e[1], subtitle = L.T("Enter: kopyala", "Enter: copy"), emoji = e[0],
                score = forced ? 95 : 30, copyText = e[0]
            });
        }
    }

    // Evet/Hayır soran küçük cam panel
    public class ConfirmPanel : FrostPanel
    {
        ConfirmPanel(DockWindow d, string question, string ok, Action yes) : base(d, "Frost")
        {
            Width = 340; SizeToContent = SizeToContent.Height;
            var sp = new System.Windows.Controls.StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            var t = T(question, 15, fg, FontWeights.SemiBold); t.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(t);
            var btns = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            btns.Children.Add(Btn(L.T("Vazgeç", "Cancel"), false, () => { }));
            btns.Children.Add(Btn(ok, true, yes));
            sp.Children.Add(btns);
            frame.Child = sp;
        }

        UIElement Btn(string text, bool primary, Action a)
        {
            var b = new System.Windows.Controls.Border { Child = T(text, 13, primary ? System.Windows.Media.Brushes.White : fg, FontWeights.SemiBold), Padding = new Thickness(14, 5, 14, 6), CornerRadius = new CornerRadius(7), Margin = new Thickness(8, 0, 0, 0), Background = primary ? accent : field, Cursor = System.Windows.Input.Cursors.Hand };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; HidePanel(); a(); };
            return b;
        }

        public override void HidePanel() { HideThen(() => Dispatcher.BeginInvoke(new Action(() => { try { Close(); } catch { } }))); }

        public static void Ask(DockWindow d, string question, string ok, Action yes)
        {
            new ConfirmPanel(d, question, ok, yes).ShowAt(d.PointerScreen.Left + (d.PointerScreen.Width - 340) / 2, d.PointerScreen.Top + d.PointerScreen.Height * 0.3);
        }
    }
}

// Görünüm: duvar kâğıdından vurgu rengi (Frost ve isteğe bağlı Windows) ve tutarlı Dock simgeleri
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Frost
{
    public static class Accent
    {
        static readonly Color DefaultDark = Color.FromRgb(0x0A, 0x84, 0xFF), DefaultLight = Color.FromRgb(0x00, 0x7A, 0xFF);
        static Color? wall;          // duvar kâğıdından bulunan renk (ham)
        static bool? wallTop;        // duvar kâğıdının üst şeridi koyu mu (menü çubuğu için)
        static string wallFor;       // hangi dosya + tarih için hesaplandı
        static bool liveOn; static Color liveColor; static bool liveTop;   // hareketli duvar kâğıdı açıkken onun renkleri geçerli
        public static bool Enabled = true;

        static Color? Raw { get { return liveOn ? liveColor : wall; } }

        // Menü çubuğunun arkasındaki duvar kâğıdı koyu mu; bilinmiyorsa null
        public static bool? TopDark { get { return liveOn ? liveTop : wallTop; } }

        public static Color Get(bool dark)
        {
            if (!Enabled || Raw == null) return dark ? DefaultDark : DefaultLight;
            return Tune(Raw.Value, dark);
        }

        // Hareketli duvar kâğıdı kendi renklerini bildirir; görünür bir fark varsa true
        public static bool SetLive(bool on, Color c, bool topDark)
        {
            string before = Hex(true) + Hex(false) + TopDark;
            liveOn = on; liveColor = c; liveTop = topDark;
            return before != Hex(true) + Hex(false) + TopDark;
        }

        public static string Hex(bool dark) { return Hex(dark, 0xFF); }
        public static string Hex(bool dark, byte alpha) { var c = Get(dark); return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", alpha, c.R, c.G, c.B); }

        // Akrilik tonuna (AABBGGRR) vurgu renginden biraz katar
        public static int MixTint(int abgr, bool dark, double amount)
        {
            if (!Enabled || Raw == null) return abgr;
            var c = Get(dark);
            uint u = unchecked((uint)abgr);
            byte a = (byte)(u >> 24), b = (byte)(u >> 16), g = (byte)(u >> 8), r = (byte)u;
            r = (byte)(r + (c.R - r) * amount); g = (byte)(g + (c.G - g) * amount); b = (byte)(b + (c.B - b) * amount);
            return unchecked((int)(((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r));
        }

        // Koyu temada parlak, açık temada biraz daha koyu ve okunaklı
        static Color Tune(Color c, bool dark)
        {
            double h, s, v; ToHsv(c, out h, out s, out v);
            s = Math.Max(0.55, Math.Min(0.9, s));
            v = dark ? Math.Max(0.82, Math.Min(0.98, v)) : Math.Max(0.62, Math.Min(0.82, v));
            if (!dark && h > 40 && h < 75) v = Math.Min(v, 0.7);   // sarılar açık zeminde okunmaz
            var r = FromHsv(h, s, v);
            double lum = (0.2126 * r.R + 0.7152 * r.G + 0.0722 * r.B) / 255;
            if (dark && lum < 0.36)   // koyu mavi/mor koyu zeminde okunmaz: biraz açılır
            {
                double t = Math.Min(0.4, (0.36 - lum) * 1.4);
                r = Color.FromRgb((byte)(r.R + (255 - r.R) * t), (byte)(r.G + (255 - r.G) * t), (byte)(r.B + (255 - r.B) * t));
            }
            return r;
        }

        // Duvar kâğıdı değiştiyse rengi yeniden bulur; değiştiyse changed çağrılır (arayüz iş parçacığında)
        public static void Refresh(DockWindow dock, Action changed)
        {
            string p = VirtualDesktops.WallpaperPath();
            string key = p == null ? "" : p + "|" + SafeTime(p);
            if (key == wallFor) return;
            wallFor = key;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Color? c = null; bool? top = null;
                try { if (p != null) c = Dominant(p); } catch (Exception ex) { DockWindow.Log("Duvar kâğıdı rengi bulunamadı: " + ex.Message); }
                try { if (p != null) top = TopIsDark(p); } catch { }
                dock.Dispatcher.BeginInvoke(new Action(() =>
                {
                    bool diff = c.HasValue != wall.HasValue || (c.HasValue && wall.HasValue && c.Value != wall.Value) || top != wallTop;
                    wall = c; wallTop = top;
                    if (c.HasValue) DockWindow.Log("Duvar kâğıdı rengi: " + Hex(true));
                    if (diff && changed != null) changed();
                }));
            });
        }

        static string SafeTime(string p) { try { return File.GetLastWriteTimeUtc(p).Ticks.ToString(); } catch { return ""; } }

        // Doymuş renklere ağırlık veren renk tonu histogramı; gri tonlu duvar kâğıdında null
        public static Color? Dominant(string path)
        {
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 96; bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
            var src = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, hgt = src.PixelHeight;
            var px = new byte[w * hgt * 4];
            src.CopyPixels(px, w * 4, 0);
            var weight = new double[36]; var sr = new double[36]; var sg = new double[36]; var sb = new double[36];
            double total = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                var c = Color.FromRgb(px[i + 2], px[i + 1], px[i]);
                double h, s, v; ToHsv(c, out h, out s, out v);
                if (v < 0.18 || s < 0.22) continue;
                double wt = s * s * v;
                int bin = (int)(h / 10) % 36;
                weight[bin] += wt; sr[bin] += c.R * wt; sg[bin] += c.G * wt; sb[bin] += c.B * wt;
                total += wt;
            }
            if (total < w * hgt * 0.01) return null;   // neredeyse renksiz
            // komşu kutularla birlikte en ağır renk tonu
            int best = 0; double bw = -1;
            for (int i = 0; i < 36; i++) { double x = weight[i] + 0.5 * (weight[(i + 35) % 36] + weight[(i + 1) % 36]); if (x > bw) { bw = x; best = i; } }
            double W = weight[best];
            if (W <= 0) return null;
            return Color.FromRgb((byte)(sr[best] / W), (byte)(sg[best] / W), (byte)(sb[best] / W));
        }

        // Ekranı dolduracak şekilde kırpılmış duvar kâğıdının en üst şeridi (menü çubuğunun arkası) koyu mu
        public static bool? TopIsDark(string path)
        {
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 240; bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
            var src = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight;
            if (w < 2 || h < 2) return null;
            var px = new byte[w * h * 4];
            src.CopyPixels(px, w * 4, 0);
            double sa = SystemParameters.PrimaryScreenWidth / SystemParameters.PrimaryScreenHeight, ia = (double)w / h;
            int x0 = 0, x1 = w, y0 = 0; double visH = h;
            if (ia > sa) { int vw = (int)(h * sa); x0 = (w - vw) / 2; x1 = x0 + vw; }   // geniş resim: yanlardan kırpılır
            else { visH = w / sa; y0 = (int)((h - visH) / 2); }                         // uzun resim: üstten ve alttan kırpılır
            int y1 = Math.Min(h, y0 + Math.Max(1, (int)(visH * 0.035)));
            double sum = 0; int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * w + x) * 4;
                    sum += (0.2126 * px[i + 2] + 0.7152 * px[i + 1] + 0.0722 * px[i]) / 255; n++;
                }
            if (n == 0) return null;
            return sum / n < 0.55;
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max; s = max <= 0 ? 0 : d / max;
            if (d <= 0) h = 0;
            else if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }

        public static Color FromHsv(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }
    }

    // Windows'un vurgu rengini (Başlat, ayarlar, seçimler) Frost'un rengine eşitler; eski değerler saklanır ve geri yüklenir
    public static class WindowsAccent
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr res);
        const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", DwmKey = @"Software\Microsoft\Windows\DWM";
        static string BackupPath { get { return Path.Combine(DockWindow.Dir, "accent-backup.txt"); } }

        static int Abgr(Color c) { return unchecked((int)(0xFF000000u | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R)); }
        static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }

        public static void Apply(Color c)
        {
            try
            {
                SaveBackup();
                var shades = new[] { Mix(c, Colors.White, 0.6), Mix(c, Colors.White, 0.4), Mix(c, Colors.White, 0.2), c, Mix(c, Colors.Black, 0.2), Mix(c, Colors.Black, 0.4), Mix(c, Colors.Black, 0.6), Mix(c, Colors.Black, 0.75) };
                var pal = new byte[32];
                for (int i = 0; i < 8; i++) { pal[i * 4] = shades[i].R; pal[i * 4 + 1] = shades[i].G; pal[i * 4 + 2] = shades[i].B; pal[i * 4 + 3] = 0; }
                using (var k = Registry.CurrentUser.CreateSubKey(AccentKey))
                {
                    k.SetValue("AccentPalette", pal, RegistryValueKind.Binary);
                    k.SetValue("AccentColorMenu", Abgr(shades[4]), RegistryValueKind.DWord);
                    k.SetValue("StartColorMenu", Abgr(shades[5]), RegistryValueKind.DWord);
                }
                using (var k = Registry.CurrentUser.CreateSubKey(DwmKey))
                {
                    k.SetValue("AccentColor", Abgr(shades[4]), RegistryValueKind.DWord);
                    k.SetValue("ColorizationColor", unchecked((int)(0xC4000000u | ((uint)shades[4].R << 16) | ((uint)shades[4].G << 8) | shades[4].B)), RegistryValueKind.DWord);
                    k.SetValue("ColorizationAfterglow", unchecked((int)(0xC4000000u | ((uint)shades[4].R << 16) | ((uint)shades[4].G << 8) | shades[4].B)), RegistryValueKind.DWord);
                }
                Broadcast();
            }
            catch (Exception ex) { DockWindow.Log("Windows vurgu rengi ayarlanamadı: " + ex.Message); }
        }

        static void SaveBackup()
        {
            if (File.Exists(BackupPath)) return;   // ilk (özgün) değerler bir kez saklanır
            var lines = new List<string>();
            using (var k = Registry.CurrentUser.OpenSubKey(AccentKey))
            {
                var pal = k == null ? null : k.GetValue("AccentPalette") as byte[];
                lines.Add(pal == null ? "" : Convert.ToBase64String(pal));
                lines.Add(k == null ? "" : Convert.ToString(k.GetValue("AccentColorMenu") ?? ""));
                lines.Add(k == null ? "" : Convert.ToString(k.GetValue("StartColorMenu") ?? ""));
            }
            using (var k = Registry.CurrentUser.OpenSubKey(DwmKey))
            {
                lines.Add(k == null ? "" : Convert.ToString(k.GetValue("AccentColor") ?? ""));
                lines.Add(k == null ? "" : Convert.ToString(k.GetValue("ColorizationColor") ?? ""));
                lines.Add(k == null ? "" : Convert.ToString(k.GetValue("ColorizationAfterglow") ?? ""));
            }
            Directory.CreateDirectory(DockWindow.Dir);
            File.WriteAllLines(BackupPath, lines);
        }

        public static void Restore()
        {
            try
            {
                if (!File.Exists(BackupPath)) return;
                var l = File.ReadAllLines(BackupPath);
                if (l.Length < 6) return;
                using (var k = Registry.CurrentUser.CreateSubKey(AccentKey))
                {
                    if (l[0] != "") k.SetValue("AccentPalette", Convert.FromBase64String(l[0]), RegistryValueKind.Binary); else k.DeleteValue("AccentPalette", false);
                    Put(k, "AccentColorMenu", l[1]); Put(k, "StartColorMenu", l[2]);
                }
                using (var k = Registry.CurrentUser.CreateSubKey(DwmKey)) { Put(k, "AccentColor", l[3]); Put(k, "ColorizationColor", l[4]); Put(k, "ColorizationAfterglow", l[5]); }
                File.Delete(BackupPath);
                Broadcast();
                DockWindow.Log("Windows vurgu rengi eski haline döndü");
            }
            catch (Exception ex) { DockWindow.Log("Windows vurgu rengi geri yüklenemedi: " + ex.Message); }
        }

        static void Put(RegistryKey k, string name, string v)
        {
            if (v == "") { k.DeleteValue(name, false); return; }
            long n; if (long.TryParse(v, out n)) k.SetValue(name, unchecked((int)n), RegistryValueKind.DWord);
        }

        static void Broadcast()
        {
            IntPtr r;
            SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "ImmersiveColorSet", 0x2, 1000, out r);   // WM_SETTINGCHANGE, SMTO_ABORTIFHUNG
            SendMessageTimeout(new IntPtr(0xFFFF), 0x320, IntPtr.Zero, null, 0x2, 1000, out r);                // WM_DWMCOLORIZATIONCOLORCHANGED
        }
    }

    // Tutarlı Dock simgeleri: her simge aynı yuvarlak kare zemine oturur; zaten kare olan simgelerin yalnızca köşeleri eşitlenir
    public static class IconStyle
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();

        public static ImageSource Tile(ImageSource src, string style, bool dark, string key)
        {
            var bs = src as BitmapSource;
            if (bs == null || style == null || style == "original") return src;
            string ck = key + "|" + style + "|" + dark;
            ImageSource done;
            if (key != null && cache.TryGetValue(ck, out done)) return done;
            try { done = Make(bs, style == "color", dark); }
            catch (Exception ex) { DockWindow.Log("Simge biçimlenemedi: " + ex.Message); done = src; }
            if (key != null) cache[ck] = done;
            return done;
        }

        public static void Clear() { cache.Clear(); }

        static ImageSource Make(BitmapSource bs, bool colored, bool dark)
        {
            var src = new FormatConvertedBitmap(bs, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight;
            var px = new byte[w * h * 4];
            src.CopyPixels(px, w * 4, 0);
            int x0 = w, y0 = h, x1 = -1, y1 = -1; long opaque = 0;
            double sr = 0, sg = 0, sb = 0, sw = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4; byte a = px[i + 3];
                    if (a < 40) continue;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                    if (a > 200) opaque++;
                    var c = Color.FromRgb(px[i + 2], px[i + 1], px[i]);
                    double hh, s, v; Accent.ToHsv(c, out hh, out s, out v);
                    double wt = (0.15 + s) * a / 255.0;
                    sr += c.R * wt; sg += c.G * wt; sb += c.B * wt; sw += wt;
                }
            if (x1 < 0) return bs;
            double bw = x1 - x0 + 1, bh = y1 - y0 + 1;
            bool square = bw / w > 0.86 && bh / h > 0.86 && opaque / (bw * bh) > 0.9 && Math.Abs(bw - bh) / Math.Max(bw, bh) < 0.08;
            Color avg = sw > 0 ? Color.FromRgb((byte)(sr / sw), (byte)(sg / sw), (byte)(sb / sw)) : Colors.Gray;

            const double S = 256, inset = S * 0.08, side = S - inset * 2, radius = side * 0.225;
            var plate = new Rect(inset, inset, side, side);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                // hafif gölge
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(dark ? (byte)70 : (byte)38, 0, 0, 0)), null, new Rect(inset, inset + S * 0.012, side, side), radius, radius);
                var geo = new RectangleGeometry(plate, radius, radius);
                var crop = new CroppedBitmap(src, new Int32Rect(x0, y0, (int)bw, (int)bh));
                if (square)
                {
                    dc.PushClip(geo);
                    dc.DrawImage(crop, plate);
                    dc.Pop();
                }
                else
                {
                    Color top, bottom;
                    if (colored)
                    {
                        double hh, s, v; Accent.ToHsv(avg, out hh, out s, out v);
                        var vivid = Accent.FromHsv(hh, Math.Min(0.75, Math.Max(0.25, s)), dark ? 0.42 : 0.96);
                        top = dark ? Mix(vivid, Color.FromRgb(0x4A, 0x4A, 0x4E), 0.35) : Mix(vivid, Colors.White, 0.78);
                        bottom = dark ? Mix(vivid, Color.FromRgb(0x1C, 0x1C, 0x1E), 0.45) : Mix(vivid, Colors.White, 0.6);
                    }
                    else
                    {
                        top = dark ? Color.FromRgb(0x48, 0x48, 0x4C) : Colors.White;
                        bottom = dark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xE9, 0xE9, 0xEE);
                    }
                    var fill = new LinearGradientBrush(top, bottom, 90);
                    dc.DrawRoundedRectangle(fill, new Pen(new SolidColorBrush(dark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0)), S * 0.006), plate, radius, radius);
                    double box = side * 0.66, k = Math.Min(box / bw, box / bh);
                    double dw = bw * k, dh = bh * k;
                    dc.DrawImage(crop, new Rect(S / 2 - dw / 2, S / 2 - dh / 2, dw, dh));
                }
            }
            var rtb = new RenderTargetBitmap((int)S, (int)S, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
    }
}

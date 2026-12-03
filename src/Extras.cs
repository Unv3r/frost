// Frost: Dock klasör yığını ve dinamik duvar kâğıdı.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Frost
{
    // Dock'taki klasöre tıklayınca açılan, en yeni öğeleri gösteren ızgara (İndirilenler gibi)
    public class FolderStackWindow : FrostPanel
    {
        const int Cols = 4, MaxItems = 20;
        string folder;
        readonly StackPanel body;
        double anchorX, anchorBottom;

        public FolderStackWindow(DockWindow d) : base(d, "Frost Klasör Yığını")
        {
            body = new StackPanel { Margin = new Thickness(12) };
            frame.Child = body;
            frame.CornerRadius = new CornerRadius(14);
        }

        public bool IsShowing(string path) { return IsVisible && string.Equals(folder, path, StringComparison.OrdinalIgnoreCase); }

        // cx: simgenin ortası, bottom: simgenin üstü (WPF birimi)
        public void ShowFor(string path, double cx, double bottom)
        {
            if (IsShowing(path)) { HidePanel(); return; }
            folder = path; anchorX = cx; anchorBottom = bottom;
            ShowAt(cx - 200, bottom - 300);
            UpdateLayout();
            double sw = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(8, Math.Min(sw - ActualWidth - 8, anchorX - ActualWidth / 2));
            Top = Math.Max(8, anchorBottom - ActualHeight - 8);
        }

        protected override void OnBeforeShow()
        {
            body.Children.Clear();
            var head = new Grid { Margin = new Thickness(4, 0, 4, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(T(new DirectoryInfo(folder).Name, 14, fg, FontWeights.SemiBold));
            var open = Clickable(new Border { Padding = new Thickness(8, 3, 8, 3), Child = T(L.T("Klasörde Aç", "Open in Folder") + "  ›", 12, accent, FontWeights.Normal) }, () => { HidePanel(); Open(folder); }, 6);
            Grid.SetColumn(open, 1); head.Children.Add(open);
            body.Children.Add(head);
            List<FileSystemInfo> items;
            try
            {
                var di = new DirectoryInfo(folder);
                items = di.EnumerateFileSystemInfos()
                    .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.CreationTime > f.LastWriteTime ? f.CreationTime : f.LastWriteTime).Take(MaxItems).ToList();
            }
            catch (Exception ex) { items = new List<FileSystemInfo>(); DockWindow.Log("Klasör okunamadı: " + ex.Message); }
            if (items.Count == 0)
            {
                var e = T(L.T("Klasör boş", "Folder is empty"), 12.5, fg2, FontWeights.Normal);
                e.Margin = new Thickness(4, 10, 4, 16); body.Children.Add(e);
                Width = 260; return;
            }
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Math.Min(Cols, items.Count) };
            foreach (var f in items)
            {
                string p = f.FullName;
                ImageSource ic = null; try { ic = Shell.Icon(p, true, 64); } catch { }
                var sp = new StackPanel { Width = 88, Margin = new Thickness(2, 4, 2, 4) };
                sp.Children.Add(new Image { Source = ic, Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Center });
                var t = new TextBlock { Text = f.Name, FontSize = 11.5, FontFamily = UiFont, Foreground = fg, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 32, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 4, 2, 0) };
                sp.Children.Add(t);
                var cell = Clickable(sp, () => { HidePanel(); Open(p); }, 8);
                cell.ToolTip = p;
                Point down = new Point(); bool pressed = false;
                cell.PreviewMouseLeftButtonDown += (s, e) => { down = e.GetPosition(cell); pressed = true; };
                cell.PreviewMouseMove += (s, e) =>
                {
                    if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
                    var q = e.GetPosition(cell);
                    if (Math.Abs(q.X - down.X) + Math.Abs(q.Y - down.Y) < 8) return;
                    pressed = false; CloseOnDeactivate = false;
                    try { DragDrop.DoDragDrop(cell, new DataObject(DataFormats.FileDrop, new[] { p }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch { }
                    CloseOnDeactivate = true; HidePanel();
                };
                cell.MouseRightButtonUp += (s, e) => { e.Handled = true; HidePanel(); try { Process.Start("explorer.exe", "/select,\"" + p + "\""); } catch { } };
                grid.Children.Add(cell);
            }
            body.Children.Add(grid);
            Width = double.NaN; SizeToContent = SizeToContent.WidthAndHeight;
        }

        static void Open(string p) { try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch (Exception ex) { DockWindow.Log("Açılamadı: " + ex.Message); } }
    }

    // Gündüz/gece duvar kâğıdı ya da klasörden döngü; isteğe bağlı olarak tema da gündüz açık, gece koyu olur
    public class DynamicWallpaper
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int a, int p, string v, int f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int a, int p, StringBuilder v, int f);
        static readonly string[] Exts = { ".jpg", ".jpeg", ".png", ".bmp" };

        readonly DockWindow dock;
        readonly DispatcherTimer timer;
        bool? lastDay;

        public DynamicWallpaper(DockWindow d)
        {
            dock = d;
            timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            timer.Tick += (s, e) => Apply(false);
            timer.Start();
        }

        DockConfig Cfg { get { return dock.Config; } }

        public static string Current()
        {
            var sb = new StringBuilder(520);
            SystemParametersInfo(0x73, 520, sb, 0);   // SPI_GETDESKWALLPAPER
            return sb.ToString();
        }

        static void Set(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            if (string.Equals(Current(), path, StringComparison.OrdinalIgnoreCase)) return;
            if (!SystemParametersInfo(0x14, 0, path, 3)) DockWindow.Log("Duvar kâğıdı ayarlanamadı: " + path);   // SPI_SETDESKWALLPAPER, kaydet + bildir
        }

        // Windows'un kendi açık ve koyu duvar kâğıtları
        public static string DefaultDay()
        {
            string w = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper\Windows");
            foreach (var n in new[] { "img0.jpg", "img0_1920x1200.jpg" }) { var p = Path.Combine(w, n); if (File.Exists(p)) return p; }
            return null;
        }

        public static string DefaultNight()
        {
            string w = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper\Windows");
            foreach (var n in new[] { "img19.jpg", "img19_1920x1200.jpg" }) { var p = Path.Combine(w, n); if (File.Exists(p)) return p; }
            return DefaultDay();
        }

        // Gün doğumu / batımı (NOAA yaklaşımı, yerel saat). Konum yoksa 07:00 / 19:00.
        public void SunTimes(out DateTime rise, out DateTime set)
        {
            var today = DateTime.Today;
            rise = today.AddHours(7); set = today.AddHours(19);
            double lat = Cfg.weatherLat, lon = Cfg.weatherLon;
            if (lat == 0 && lon == 0) return;
            int n = today.DayOfYear;
            double g = 2 * Math.PI / 365 * (n - 1);
            double eqt = 229.18 * (0.000075 + 0.001868 * Math.Cos(g) - 0.032077 * Math.Sin(g) - 0.014615 * Math.Cos(2 * g) - 0.040849 * Math.Sin(2 * g));
            double decl = 0.006918 - 0.399912 * Math.Cos(g) + 0.070257 * Math.Sin(g) - 0.006758 * Math.Cos(2 * g) + 0.000907 * Math.Sin(2 * g) - 0.002697 * Math.Cos(3 * g) + 0.00148 * Math.Sin(3 * g);
            double la = lat * Math.PI / 180;
            double cosH = (Math.Cos(90.833 * Math.PI / 180) - Math.Sin(la) * Math.Sin(decl)) / (Math.Cos(la) * Math.Cos(decl));
            if (cosH > 1) { rise = today.AddHours(12); set = today.AddHours(12); return; }   // kutup gecesi
            if (cosH < -1) { rise = today; set = today.AddDays(1).AddSeconds(-1); return; }    // kutup gündüzü
            double ha = Math.Acos(cosH) * 180 / Math.PI;
            double offset = TimeZoneInfo.Local.GetUtcOffset(today).TotalMinutes;
            double riseMin = 720 - 4 * (lon + ha) - eqt + offset, setMin = 720 - 4 * (lon - ha) - eqt + offset;
            rise = today.AddMinutes(riseMin); set = today.AddMinutes(setMin);
        }

        public bool IsDay { get { DateTime r, s; SunTimes(out r, out s); var now = DateTime.Now; return now >= r && now < s; } }

        public void Apply(bool force)
        {
            try
            {
                string mode = Cfg.wallpaperMode ?? "off";
                if (mode == "off")
                {
                    if (force && !string.IsNullOrEmpty(Cfg.wallpaperOriginal)) { Set(Cfg.wallpaperOriginal); Cfg.wallpaperOriginal = null; dock.SaveSettings(); }
                    lastDay = null;
                    return;
                }
                if (string.IsNullOrEmpty(Cfg.wallpaperOriginal)) { Cfg.wallpaperOriginal = Current(); dock.SaveSettings(); }
                bool day = IsDay;
                if (mode == "daynight")
                {
                    string target = day ? (Cfg.wallpaperDay ?? DefaultDay()) : (Cfg.wallpaperNight ?? DefaultNight());
                    if (force || lastDay != day) Set(target);
                }
                else if (mode == "folder" && Directory.Exists(Cfg.wallpaperFolder))
                {
                    var files = Directory.EnumerateFiles(Cfg.wallpaperFolder).Where(f => Exts.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                    if (files.Count > 0)
                    {
                        int every = Math.Max(1, Cfg.wallpaperMinutes);
                        long slot = (long)(DateTime.Now - new DateTime(2020, 1, 1)).TotalMinutes / every;
                        Set(files[(int)(slot % files.Count)]);
                    }
                }
                if (Cfg.wallpaperTheme && (force || lastDay != day) && SystemTheme.IsLight != day) SystemTheme.SetLight(day);
                lastDay = day;
            }
            catch (Exception ex) { DockWindow.Log("Dinamik duvar kâğıdı: " + ex.Message); }
        }

        public void Shutdown() { timer.Stop(); }
    }
}

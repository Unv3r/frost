// Tema paketleri: duvar kâğıdı, tema, hareketli duvar kâğıdı, Dock simgeleri ve cam görünümünü tek tıkla değiştirir.
// İlk paket uygulanmadan önceki görünüm saklanır; "Önceki görünüme dön" her şeyi o hale getirir.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Frost
{
    public class ThemePack
    {
        public string id { get; set; }
        public string name { get; set; }
        public string nameEn { get; set; }
        public string theme { get; set; }          // auto | light | dark
        public string wallpaper { get; set; }      // tam yol; boşsa duvar kâğıdına dokunulmaz
        public string live { get; set; }           // off | aurora | drift
        public string iconStyle { get; set; }      // original | uniform | color
        public bool glass { get; set; }
        public bool accentWallpaper { get; set; }
        public bool menuBarWallpaper { get; set; }
        public bool screenCorners { get; set; }
        public string wallpaperMode { get; set; }  // yalnızca geri dönüş için: dinamik duvar kâğıdı modu

        public string Title { get { return L.En && !string.IsNullOrEmpty(nameEn) ? nameEn : name; } }
    }

    public static class ThemePacks
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int a, int p, string v, int f);

        static string Win(string rel)
        {
            string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper", rel);
            return File.Exists(p) ? p : null;
        }

        // Windows'la gelen duvar kâğıtlarıyla hazır paketler
        public static List<ThemePack> BuiltIn()
        {
            return new List<ThemePack>
            {
                new ThemePack { id = "daylight", name = "Gün ışığı", nameEn = "Daylight", theme = "light", wallpaper = Win(@"Windows\img0.jpg"), live = "off", iconStyle = "uniform", glass = true, accentWallpaper = true, menuBarWallpaper = true, screenCorners = true },
                new ThemePack { id = "midnight", name = "Gece yarısı", nameEn = "Midnight", theme = "dark", wallpaper = Win(@"Windows\img19.jpg"), live = "off", iconStyle = "uniform", glass = true, accentWallpaper = true, menuBarWallpaper = true, screenCorners = true },
                new ThemePack { id = "aurora", name = "Kutup ışıkları", nameEn = "Aurora", theme = "dark", wallpaper = null, live = "aurora", iconStyle = "color", glass = true, accentWallpaper = true, menuBarWallpaper = true, screenCorners = true },
                new ThemePack { id = "drift", name = "Süzülen", nameEn = "Drift", theme = "auto", wallpaper = null, live = "drift", iconStyle = "uniform", glass = true, accentWallpaper = true, menuBarWallpaper = true, screenCorners = true },
                new ThemePack { id = "plain", name = "Sade", nameEn = "Plain", theme = "auto", wallpaper = null, live = "off", iconStyle = "original", glass = false, accentWallpaper = false, menuBarWallpaper = false, screenCorners = false },
            };
        }

        public static List<ThemePack> All(DockConfig c)
        {
            var l = BuiltIn();
            if (c.themePacks != null) l.AddRange(c.themePacks);
            return l;
        }

        // Şu anki görünüm (kaydetmek ya da geri dönmek için)
        public static ThemePack Capture(DockConfig c, string name)
        {
            return new ThemePack
            {
                id = "custom-" + DateTime.Now.Ticks, name = name, nameEn = name, theme = c.theme ?? "auto",
                wallpaper = DynamicWallpaper.Current(), live = c.liveWallpaper ?? "off", iconStyle = c.dockIconStyle ?? "uniform",
                glass = c.glass, accentWallpaper = c.accentWallpaper, menuBarWallpaper = c.menuBarWallpaper, screenCorners = c.screenCorners,
                wallpaperMode = c.wallpaperMode ?? "off"
            };
        }

        // Şu anki ayarlar bu pakete uyuyor mu (seçili göstermek için)
        public static bool Matches(DockConfig c, ThemePack p)
        {
            if ((c.theme ?? "auto") != p.theme || (c.liveWallpaper ?? "off") != (p.live ?? "off") || (c.dockIconStyle ?? "uniform") != p.iconStyle) return false;
            if (c.glass != p.glass || c.accentWallpaper != p.accentWallpaper || c.menuBarWallpaper != p.menuBarWallpaper || c.screenCorners != p.screenCorners) return false;
            return string.IsNullOrEmpty(p.wallpaper) || string.Equals(DynamicWallpaper.Current(), p.wallpaper, StringComparison.OrdinalIgnoreCase);
        }

        public static void Apply(DockWindow dock, ThemePack p)
        {
            var c = dock.Config;
            if (c.themeBefore == null) { c.themeBefore = Capture(c, "before"); dock.SaveSettings(); }
            Set(dock, p);
            DockWindow.Log("Tema paketi uygulandı: " + p.name);
        }

        public static void Revert(DockWindow dock)
        {
            var c = dock.Config;
            var b = c.themeBefore;
            if (b == null) return;
            Set(dock, b);
            if (!string.IsNullOrEmpty(b.wallpaperMode) && b.wallpaperMode != "off") { c.wallpaperMode = b.wallpaperMode; dock.SaveSettings(); dock.SetWallpaper(); }
            c.themeBefore = null;
            dock.SaveSettings();
            DockWindow.Log("Tema paketinden önceki görünüme dönüldü");
        }

        static void Set(DockWindow dock, ThemePack p)
        {
            var c = dock.Config;
            if (!string.IsNullOrEmpty(p.wallpaper) && File.Exists(p.wallpaper))
            {
                // paket kendi duvar kâğıdını getiriyorsa dinamik duvar kâğıdı kapanır (eskisine dönmeden)
                if ((c.wallpaperMode ?? "off") != "off") { c.wallpaperMode = "off"; c.wallpaperOriginal = null; dock.SaveSettings(); }
                if (!string.Equals(DynamicWallpaper.Current(), p.wallpaper, StringComparison.OrdinalIgnoreCase))
                    SystemParametersInfo(0x14, 0, p.wallpaper, 3);   // SPI_SETDESKWALLPAPER, kaydet + bildir
            }
            if ((c.theme ?? "auto") != p.theme) dock.SetTheme(p.theme);
            if (c.glass != p.glass) dock.SetGlass(p.glass);
            if ((c.dockIconStyle ?? "uniform") != p.iconStyle) dock.SetIconStyle(p.iconStyle);
            if (c.accentWallpaper != p.accentWallpaper) dock.SetAccentWallpaper(p.accentWallpaper);
            if (c.menuBarWallpaper != p.menuBarWallpaper) dock.SetMenuBarWallpaper(p.menuBarWallpaper);
            if (c.screenCorners != p.screenCorners) dock.SetScreenCorners(p.screenCorners);
            if ((c.liveWallpaper ?? "off") != (p.live ?? "off")) dock.SetLiveWallpaper(p.live ?? "off");
            else if (!string.IsNullOrEmpty(p.wallpaper) && p.live == "drift") dock.SetLiveWallpaper("drift");   // yeni resimle yeniden başlasın
        }
    }
}

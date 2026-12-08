# Frost

A macOS-inspired desktop layer for Windows 11: a frosted-glass Dock, a menu bar, Launchpad, Spotlight, Control Center, Mission Control, a Cmd+Tab-style switcher, window tiling and groups, desktop stacks and widgets.

Frost is built only from parts that ship with Windows. It compiles with the C# compiler included in the .NET Framework, so there is nothing to download. Turning it off restores the regular Windows taskbar.

[Türkçe açıklama aşağıda](#türkçe)

---

## Features

| Area | What you get |
| --- | --- |
| **Dock** | Frosted glass, rounded, magnifies on hover, live window previews, auto-hide (when a window touches it, always, or only in full screen), pin/unpin apps, trash |
| **Menu bar** | Blurred bar at the top with an app menu, a Window menu, clock, battery and tray access. It reveals itself only when the pointer rests at the top edge, so it doesn't drop down while you work. |
| **Multiple displays** | A menu bar on every display (the tray stays on the main one), other displays' Windows taskbars hidden too. Rest the pointer on a display's bottom edge and the Dock moves there; Spotlight, Control Center, the calendar and Quick Look open on the display the pointer is on. |
| **Launchpad** | Opens with the Windows key. A frosted-glass app library that rises out of the Dock, right above its Launchpad icon: search, pinned apps, recently opened apps and files, and apps sorted into categories (Internet, Productivity, Media, Games, Developer tools, Utilities, Windows tools) with uniform tile icons. Arrow keys and Enter work; right-click (or Ctrl+Shift+click) runs an app as administrator; any app can be hidden. The bottom bar has your profile card, quick folders (Documents, Downloads, Pictures, This PC), Settings, Task Manager, and lock, sleep, sign out, restart and shut down (the last three ask first, in place). |
| **Switcher (Alt+Tab)** | App icons with live window thumbnails. Type to search, `W` closes a window, `Q` quits an app, `H` hides an app. |
| **Window placement** | `Ctrl+Alt+←/→` for halves (press again for ⅔ and ⅓), `↑` to fill, `↓` to center, `D/F/G` for thirds, `Enter` to maximize. Movement is animated. |
| **Window groups** | In Alt+Tab, pick windows with `Space` (①②③) and release Alt to tile them gap-free in that order. Resize dividers with `Ctrl+Alt+arrows` or the mouse, cycle layouts with `Ctrl+Alt+Space`, and move between windows with `Win+arrows`. A group appears as a single card in Alt+Tab. |
| **Desktop stacks** | Desktop files are grouped by type (folders, programs, games, web apps, development, utilities, images, documents…) or by date. Each stack opens a resizable panel with search, Quick Look, rename and drag-and-drop. Shortcuts are sorted by what they point to. |
| **Widgets** | Clock and calendar, weather (Open-Meteo), system status, media controls and notes. They stay visible during the corner peek; bring them to the front with `Ctrl+Alt+W`. |
| **Window style** | Neutral title bars and thin gray borders on all windows. Turning it off restores the Windows defaults. |
| **Spotlight** | `Alt+Space` (configurable). Apps, files (Windows Search index), Windows settings, a calculator (`12*7`, `sqrt(2)`), unit conversion (`5 km to mi`), currency conversion (`100 usd to eur`, ECB rates via Frankfurter), recent files, browser bookmarks (Chrome, Edge, Brave), system commands (`lock`, `sleep`, `restart`, `empty recycle bin`…), emoji (`:heart` copies it) and web search. `Ctrl+Enter` shows the file location. |
| **Control Center** | From the menu bar: Wi-Fi, Bluetooth, dark mode, focus timer, brightness (built-in displays), volume with a slider for each app that plays sound, and now playing. |
| **Quick Look** | Select a file in File Explorer and press `Space`: images, video, audio, PDFs, text and folders are previewed without opening them. Arrow keys move to the next file; `Space` or `Esc` closes. |
| **Calendar** | Click the menu bar clock: month view with week numbers, public holidays (including Ramadan and Sacrifice Feasts in Turkey) and the next holidays. Buttons open Windows notifications and date settings. |
| **Mission Control** | `Ctrl+Alt+Shift+↑` or the top-left hot corner. Live thumbnails of every window, a virtual desktop strip (switch, add, close) and workspaces. |
| **Workspaces** | Save the current window layout by name and bring it back later; closed apps can be started and moved into place. |
| **Clipboard history** | `Ctrl+Alt+V`. The last 60 texts, images and files you copied. Kept in memory only; password manager copies are skipped. |
| **Focus timer** | In the menu bar: 15/25/45/60 minute sessions with a sound and a break prompt at the end. |
| **Screenshots** | `Ctrl+Alt+Shift+3` entire screen, `+4` region (Space toggles window mode), `+5` toolbar. Saves PNGs to Pictures\Screenshots, Desktop or clipboard only, with a floating preview you can drag out. |
| **Dock folders** | Clicking a folder in the Dock opens its newest items in a grid. |
| **Hot corners** | Each corner can open Mission Control, Launchpad, Spotlight, Control Center, the desktop or notifications; bottom-left can also lock the screen. |
| **Dynamic wallpaper** | Day and night wallpapers switched at sunrise and sunset, or a folder that cycles; optionally switches the Windows theme too. |
| **Stage Manager** | `Ctrl+Alt+Shift+S` or the Window menu. The front window takes the stage; the others are minimized and wait on the left as cards with their last picture. Windows are never moved or resized, and turning it off brings them all back. |
| **Always on top** | `Ctrl+Alt+Shift+T` or the Window menu keeps the front window above the others. |
| **Apps on desktops** | Assign an app to a virtual desktop (1–4); its new windows open there and missing desktops are added. Uses Windows' own virtual desktop interface (Windows 11 24H2 or later). |
| **Reminders** | Type `remind 3:30pm meeting`, `remind 10 min tea` or `hatırlat yarın 9:00 spor` in Spotlight. A notice with a sound appears on time, with a 10-minute snooze. |
| **Menu bar indicators** | Optional CPU, memory and network speed in the menu bar; click to open Task Manager. |
| **Live Dock icons** | Unread notification badges (read locally from Windows' notification store), a bar on the browser while a download is running, and today's date on a calendar app. |
| **Screen saver** | After 2–30 idle minutes: a big clock over a slowly zooming wallpaper. Not while a full-screen app or audio/video is playing; can lock the screen when it closes. |
| **Battery alerts** | A small notice at 20% and 10%, and when the battery is full while charging. |
| **Backup** | *Settings → General*: export settings, Dock, workspaces, notes and reminders to one `.frost` file and restore them on another computer. |
| **Minimize animation** | A minimized window curves down into its Dock icon and grows back out when opened from the Dock. While on, Windows' own minimize/maximize animation is off for the session. |
| **Focus dimming** | `Ctrl+Alt+Shift+F`: everything except the front window is dimmed and blurred; turns on by itself during a focus session. Click a dimmed window to bring it forward. |
| **Wallpaper colors** | Frost's accent color and the Dock/menu bar glass tint follow the wallpaper's main color. Optionally Windows' accent color too (restored when turned off or when Frost quits). |
| **Uniform Dock icons** | Every icon sits on the same rounded square (neutral or colored); square icons only get matching corners. |
| **Rounded screen corners** | The four corners of the screen are softly rounded. Click-through, kept out of screenshots, hidden in full-screen games and videos. |
| **Menu bar follows the wallpaper** | Light bar with dark text over a bright wallpaper, dark bar with light text over a dark one. |
| **Smooth panels** | Spotlight, Control Center, the calendar and other panels grow with a light spring and shrink away when closed. |
| **Volume and brightness HUD** | The volume keys show a small card at the top right instead of Windows' flyout (5% steps, 1% with Shift); changes from headphones, other apps or laptop brightness keys show it too. |
| **Drag to edge** | Drag a window to the left/right edge for a half, a corner for a quarter, or the top edge to fill the screen; a glass frame previews the spot. Dragging it again restores its old size. After a half, previews of your open windows fill the other half; click one to put it there. Replaces Windows' drag snapping for the session only (Settings > Multitasking). |
| **System tray in the menu bar** | Apps running in the background (Steam, Discord, OneDrive…) are listed with their own icons in a menu bar panel: click opens, right-click shows the app's own menu. Frost keeps a hidden tray window that passes everything on to Windows, so the Windows tray stays complete if Frost quits. |
| **Download progress** | While a browser download is running, the Downloads stack in the Dock shows a progress bar (sizes from Chrome, Edge, Brave, Vivaldi or Opera, read-only); it bounces once when the downloads finish. |
| **Next calendar event** | Next to the clock: the first event in the next 12 hours ("14:00  Meeting", then "in 25 min", "now"); the calendar panel lists the selected day's events. Sources: calendars of accounts added to Windows, Frost reminders and optional iCal links (Google, Outlook.com, iCloud secret address) with recurring events. |
| **Startup greeting** | When you sign in, "hello" is written by hand over the blurred wallpaper, then the desktop opens. |
| **Animated wallpaper** | *Aurora*: slowly flowing clouds of color that change through the day; *Drift*: the current wallpaper slowly zooms and pans. Sits behind the desktop icons, pauses when nobody can see it and (optionally) on battery. The accent color and menu bar follow its colors. |
| **More widgets** | Reminders (add one by typing "3:30pm meeting" and pressing Enter) and battery with connected Bluetooth devices and their battery level. |
| **Theme packs** | *Settings → Appearance*: Daylight, Midnight, Aurora, Drift and Plain change the wallpaper, theme, animated wallpaper, Dock icons, glass and corners at once. Save your own look as a pack; *Go back* restores the look from before the first pack. |
| **Dock corner** | The Dock's dividers are a handle: right-click for Dock settings, drag up or down to resize the icons. Minimized windows wait next to the Trash as small pictures with their app icon; a Downloads stack shows the newest three files as a pile; the Trash lifts when a file is dragged over it and crumples when it's emptied. |
| **Languages** | English and Turkish. By default Frost follows the Windows display language; change it under *Settings → General*. |

## Requirements

- Windows 11 (Windows 10 mostly works; some glass effects are Windows 11 only)
- .NET Framework 4.8, which is built into Windows
- Optional: the Windows SDK, which enables the media widget. Without it, Frost builds without that widget.

## Download

1. Download `Frost-<version>.zip` from [Releases](https://github.com/Unv3r/frost/releases/latest) and extract it.
2. Double-click **Install Frost.cmd**. It copies Frost to `%LOCALAPPDATA%\Frost`, backs up your taskbar and theme settings once, adds Frost to startup and starts it.
3. To go back to Windows, double-click **Uninstall Frost.cmd**.

If something goes wrong, press **Ctrl+Alt+Shift+Q**: Frost closes at once and the Windows taskbar comes back, even if Frost has frozen. Frost also closes itself the same way if it stops responding or keeps using too much CPU or memory. Its log is in `%LOCALAPPDATA%\Frost\dock.log`; please attach it when you report a problem.

Frost.exe is not code-signed, so Windows SmartScreen may warn the first time; choose *More info → Run anyway*. You can also build it yourself from source (below); the result is the same.

## Install from source

```powershell
git clone https://github.com/Unv3r/frost.git
cd frost
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

`install.ps1` builds Frost into `%LOCALAPPDATA%\Frost`, backs up your taskbar and theme settings once (to `%LOCALAPPDATA%\Frost\backup`), adds Frost to startup and starts it.

## Uninstall / back to Windows

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

This quits Frost, removes it from startup and brings the Windows taskbar back. Your settings and notes stay in `%LOCALAPPDATA%\Frost`; delete that folder to remove everything.

## Usage

| Command | Effect |
| --- | --- |
| `Frost.exe` | Start (only one copy runs) |
| `Frost.exe --settings` | Open Settings |
| `Frost.exe --launchpad` | Toggle Launchpad |
| `Frost.exe --spotlight` | Toggle Spotlight |
| `Frost.exe --control-center` | Toggle Control Center |
| `Frost.exe --mission-control` | Toggle Mission Control |
| `Frost.exe --clipboard` | Open clipboard history |
| `Frost.exe --screenshot` | Screenshot toolbar |
| `Frost.exe --calendar` | Toggle the calendar |
| `Frost.exe --quit` | Quit and restore the taskbar |

Settings are stored in `%LOCALAPPDATA%\Frost\dock.json` and the log in `%LOCALAPPDATA%\Frost\dock.log`.

## Build from source

```powershell
.\build.ps1
```

This compiles every file in `src\` with `csc.exe` from `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319` into `%LOCALAPPDATA%\Frost\Frost.exe`. If Frost is running, the script quits it first; start it again afterwards. The code targets C# 5, the language version of that compiler.

| File | Contents |
| --- | --- |
| `src/Dock.cs` | Dock, configuration, keyboard hook, hotkeys, entry point |
| `src/MenuBar.cs` | Menu bar, glass helpers, window placement and animation |
| `src/Launchpad.cs` | Launchpad |
| `src/Switcher.cs` | Alt+Tab switcher |
| `src/Groups.cs` | Window groups (tiling) |
| `src/Corner.cs` | Hot corners (peek, show desktop, lock) |
| `src/Stacks.cs`, `src/StackPopup.cs`, `src/FileDrops.cs` | Desktop stacks |
| `src/Widgets.cs` | Desktop widgets |
| `src/Panels.cs` | Shared frosted-glass panel |
| `src/Spotlight.cs`, `src/SpotExtras.cs` | Spotlight search; recent files, bookmarks, commands, emoji |
| `src/StageManager.cs` | Stage Manager |
| `src/Desktops.cs` | Apps on desktops, always on top |
| `src/Toast.cs` | Notices, reminders, battery alerts |
| `src/LiveIcons.cs` | Dock badges, download bar, calendar icon |
| `src/Screensaver.cs`, `src/SysStats.cs`, `src/Backup.cs` | Screen saver, menu bar indicators, backup |
| `src/Motion.cs` | Minimize animation, focus dimming |
| `src/Visuals.cs` | Wallpaper colors, Windows accent, icon tiles |
| `src/QuickLook.cs` | Quick Look in File Explorer |
| `src/Calendar.cs` | Calendar panel and holidays |
| `src/AppVolume.cs` | Per-app volume (Windows audio sessions) |
| `src/ControlCenter.cs` | Control Center, volume/brightness/radio helpers |
| `src/MissionControl.cs` | Mission Control and virtual desktops |
| `src/Workspaces.cs` | Saved window layouts |
| `src/ClipFocus.cs` | Clipboard history and focus timer |
| `src/Screenshot.cs` | Screenshot tool |
| `src/Extras.cs` | Dock folder stacks and dynamic wallpaper |
| `src/Preview.cs` | Dock window previews |
| `src/Styler.cs` | Title bar and border styling |
| `src/Settings.cs` | Settings window |
| `src/Loc.cs` | Translations (Turkish text is the key, English the value) |

## Privacy

Frost sends no telemetry. Network requests: the weather widget sends the city name you type and its coordinates to [Open-Meteo](https://open-meteo.com/); Spotlight's currency conversion fetches exchange rates from [Frankfurter](https://www.frankfurter.app/) only when you type a currency query. Nothing else leaves your computer. Spotlight reads browser bookmarks from their files on this computer; they are never sent anywhere. Dock badges are read from Windows' notification store on this computer. Clipboard history is never written to disk.

## License

[MIT](LICENSE)

## Notes

Frost is an independent project and is not affiliated with Apple or Microsoft. "macOS" is used only to describe the style.

---

## Türkçe

Frost, Windows 11 için macOS'tan esinlenen bir masaüstü katmanıdır: buzlu cam Dock, menü çubuğu, Launchpad, Spotlight, Kontrol Merkezi, Görev Kontrolü, pano geçmişi, ekran görüntüsü aracı, Hızlı Bakış (Gezginde Boşluk), takvim, uygulama başına ses, Sahne Yöneticisi, hatırlatıcılar, ekran koruyucu, pil uyarıları, Dock rozetleri, sistem göstergeleri, ayar yedekleme, Dock'a akarak küçülme, odak karartma, duvar kâğıdına uyan renkler ve menü çubuğu, tutarlı Dock simgeleri, yuvarlak ekran köşeleri, yumuşak panel geçişleri, açılış karşılaması, hareketli duvar kâğıdı (kutup ışıkları ve süzülen), Dock köşesi (tutamak ayraçlar, küçültülen pencereler, İndirilenler yığını, canlı çöp kutusu), tema paketleri, hatırlatıcı ve pil/Bluetooth cihaz widget'ları, birden fazla ekran desteği (her ekranda menü çubuğu, fareyi izleyen Dock), dinamik duvar kâğıdı, Cmd+Tab tarzı pencere geçişi, pencere yerleştirme ve grupları, masaüstü yığınları ve widget'lar.

Sadece Windows'la gelen bileşenlerle derlenir, hiçbir şey indirmez. Kapatınca normal Windows görev çubuğu geri gelir.

**İndirme:** [Sürümler](https://github.com/Unv3r/frost/releases/latest) sayfasından `Frost-<sürüm>.zip` dosyasını indirip aç, **Install Frost.cmd**'ye çift tıkla. Frost imzalı olmadığı için Windows SmartScreen ilk seferde uyarabilir: *Ek bilgi → Yine de çalıştır*. Windows'a dönmek için **Uninstall Frost.cmd**. Bir sorun olursa **Ctrl+Alt+Shift+Q**'ya bas: Frost donmuş olsa bile hemen kapanır ve Windows görev çubuğu geri gelir. Frost yanıt vermez ya da sürekli çok fazla işlemci veya bellek kullanırsa kendini de böyle kapatır. Sorun bildirirken `%LOCALAPPDATA%\Frost\dock.log` dosyasını ekle.

**Kaynaktan kurulum:** `install.ps1` dosyasını çalıştır. Frost'u derler, görev çubuğu ve tema ayarlarını bir kez yedekler, Windows açılışına ekler ve başlatır.

**Windows'a dönmek için:** `uninstall.ps1` dosyasını çalıştır. Frost kapanır, başlangıçtan çıkar ve görev çubuğu geri gelir. Ayarların ve notların `%LOCALAPPDATA%\Frost` içinde kalır.

**Ayarlar:** Dock'a sağ tıklayıp *Ayarlar…*'ı ya da menü çubuğundaki *Frost Ayarları…*'nı seç, veya `Frost.exe --settings` komutunu çalıştır. Dil, *Genel → Dil* bölümünden değiştirilir; varsayılan olarak Windows'un dili kullanılır.

**Kısayollar:**

| Kısayol | İşlev |
| --- | --- |
| Win | Launchpad |
| Alt+Tab, Boşluk ile seç, Alt'ı bırak | Pencere grubu kur |
| Ctrl+Alt+← / → / ↑ / ↓ | Pencereyi yarıya yerleştir, ekranı doldur, ortala (gruptayken sınırı iter) |
| Ctrl+Alt+D / F / G | Üçte bir |
| Ctrl+Alt+Boşluk | Grup düzenini değiştir |
| Win+ok | Gruptaki pencereler arasında geç |
| Ctrl+Alt+Y | Masaüstü yığınlarını öne getir |
| Ctrl+Alt+W | Widget'ları öne getir |
| Alt+Boşluk | Spotlight (son dosyalar, yer imleri, komutlar, `:kalp` ile emoji) |
| Boşluk (Dosya Gezgini'nde) | Hızlı Bakış |
| Ctrl+Alt+Shift+S | Sahne Yöneticisi |
| Ctrl+Alt+Shift+T | Pencereyi her zaman üstte tut |
| Ctrl+Alt+Shift+F | Odak karartma |
| Ctrl+Alt+Shift+↑ | Görev Kontrolü (sol üst köşe de açar) |
| Ctrl+Alt+V | Pano geçmişi |
| Ctrl+Alt+Shift+3 / 4 / 5 | Ekran görüntüsü: tüm ekran / bölge / araç çubuğu |

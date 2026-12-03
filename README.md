# Frost

A macOS-inspired desktop layer for Windows 11: a frosted-glass Dock, a menu bar, Launchpad, a Cmd+Tab-style switcher, window tiling and groups, desktop stacks and widgets.

Frost is built only from parts that ship with Windows. It compiles with the C# compiler included in the .NET Framework, so there is nothing to download. Turning it off restores the regular Windows taskbar.

[Türkçe açıklama aşağıda](#türkçe)

---

## Features

| Area | What you get |
| --- | --- |
| **Dock** | Frosted glass, rounded, magnifies on hover, live window previews, auto-hide (when a window touches it, always, or only in full screen), pin/unpin apps, trash |
| **Menu bar** | Blurred bar at the top with an app menu, a Window menu, clock, battery and tray access. It reveals itself only when the pointer rests at the top edge, so it doesn't drop down while you work. |
| **Launchpad** | Opens with the Windows key. Full-screen app grid with search and paging; Windows tools are grouped in an *Other* folder, and any app can be hidden. |
| **Switcher (Alt+Tab)** | App icons with live window thumbnails. Type to search, `W` closes a window, `Q` quits an app, `H` hides an app. |
| **Window placement** | `Ctrl+Alt+←/→` for halves (press again for ⅔ and ⅓), `↑` to fill, `↓` to center, `D/F/G` for thirds, `Enter` to maximize. Movement is animated. |
| **Window groups** | In Alt+Tab, pick windows with `Space` (①②③) and release Alt to tile them gap-free in that order. Resize dividers with `Ctrl+Alt+arrows` or the mouse, cycle layouts with `Ctrl+Alt+Space`, and move between windows with `Win+arrows`. A group appears as a single card in Alt+Tab. |
| **Hot corners** | Bottom-right: desktop peek on hover, and a click slides windows to the edges. Bottom-left: hold to lock the screen, with an adjustable delay. |
| **Desktop stacks** | Desktop files are grouped by type (folders, programs, games, web apps, development, utilities, images, documents…) or by date. Each stack opens a resizable panel with search, Quick Look, rename and drag-and-drop. Shortcuts are sorted by what they point to. |
| **Widgets** | Clock and calendar, weather (Open-Meteo), system status, media controls and notes. They stay visible during the corner peek; bring them to the front with `Ctrl+Alt+W`. |
| **Window style** | Neutral title bars and thin gray borders on all windows. Turning it off restores the Windows defaults. |
| **Languages** | English and Turkish. By default Frost follows the Windows display language; change it under *Settings → General*. |

## Requirements

- Windows 11 (Windows 10 mostly works; some glass effects are Windows 11 only)
- .NET Framework 4.8, which is built into Windows
- Optional: the Windows SDK, which enables the media widget. Without it, Frost builds without that widget.

## Install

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
| `src/Preview.cs` | Dock window previews |
| `src/Styler.cs` | Title bar and border styling |
| `src/Settings.cs` | Settings window |
| `src/Loc.cs` | Translations (Turkish text is the key, English the value) |

## Privacy

Frost sends no telemetry. The only network request is the weather widget: it sends the city name you type (for geocoding) and its coordinates to [Open-Meteo](https://open-meteo.com/). Turn the weather widget off and Frost makes no network requests.

## Notes

Frost is an independent project and is not affiliated with Apple or Microsoft. "macOS" is used only to describe the style.

---

## Türkçe

Frost, Windows 11 için macOS'tan esinlenen bir masaüstü katmanıdır: buzlu cam Dock, menü çubuğu, Launchpad, Cmd+Tab tarzı pencere geçişi, pencere yerleştirme ve grupları, masaüstü yığınları ve widget'lar.

Sadece Windows'la gelen bileşenlerle derlenir, hiçbir şey indirmez. Kapatınca normal Windows görev çubuğu geri gelir.

**Kurulum:** `install.ps1` dosyasını çalıştır. Frost'u derler, görev çubuğu ve tema ayarlarını bir kez yedekler, Windows açılışına ekler ve başlatır.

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

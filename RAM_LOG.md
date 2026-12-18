# RAM log

Idle memory after each feature. Measured as Task Manager's "Memory" column
(private working set), Release build, window open and idle for 25 seconds.

| Date       | Step / feature                                             | Idle RAM | CPU idle |
|------------|------------------------------------------------------------|----------|----------|
| 2026-12-17 | v0.1 step 1: Core + theme engine + Blur + test window      | ~37 MB   | 0%       |
| 2026-12-17 | v0.1 step 2: Dock (real icons, 4 shapes, magnification)    | ~29-36 MB | 0%      |
| 2026-12-17 | v0.1 step 2b: light/dark themes, effects levels, settings sidebar, glass sliders | ~27 MB (16-33) | 0% |
| 2026-12-17 | v0.1 step 3: Motion (minimize/restore animations, 5 styles) | ~16-27 MB | 0% |
| 2026-12-17 | v0.2: Home, Modules, Themes pages, 5 themes, Widgets (clock, calendar, stats), Game Mode | ~20-31 MB (widgets on or off) | 0% (stats widget: one check every 3 s) |
| 2026-12-18 | v0.3: Pill (music, timer, charging), Pill page, welcome setup, Safe Mode | ~8-16 MB (dock, motion, pill), ~33-36 MB (everything on) | 0% (1 s tick only while a timer runs or the music card is open) |
| 2026-12-18 | v0.5 step 1: Spot launcher (apps, files, quick math, clipboard history) | ~12 MB idle (Spot on, not opened); 3-7 MB after closing it | 0% (wakes only on the hotkey) |
| 2026-12-18 | Motion timing fix, Modules page removed, settings export and import, taskbar hide, dock auto-hide, Start button, open apps in dock | ~10-14 MB idle (blur, dock, motion, spot) | 0% (motion frame thread exists only during an animation) |
| 2026-12-18 | v0.5 step 2: top Bar (app name, search, Wi-Fi, battery, clock), Bar page, logo, cursor glow | ~19 MB idle (blur, dock, motion, spot, bar) | 0% (clock wakes once a minute; everything else is Windows events) |
| 2026-12-18 | v1.0 step 1: Hub (make your own theme), delete own themes | no change at idle (the Hub page is built only when opened) | 0% |

Notes for v0.5 step 1:
- While the Spot box is open Lumen uses about 45-50 MB (app list, icons, Windows Search). When it
  closes, icons are dropped and memory is handed back to Windows: 3-7 MB right after.
- Lumen.Spot.dll loads only when Spot is on; System.Data.OleDb.dll only after the first file search.

Notes for v0.3:
- Release, 3 readings each: dock+motion 16.1 MB; dock+motion+pill 7.5 MB (Windows had just
  trimmed it); dock+motion+widgets+pill 32.7-36.0 MB.
- Lumen.Pill.dll and the Windows media libraries (Microsoft.Windows.SDK.NET.dll, WinRT.Runtime.dll)
  load only when the Pill is on.
- The Pill window is hidden when nothing is happening, so it draws nothing.

Notes for step 2:
- Median of 3 runs each: dock ON 29.1 MB, dock OFF 36.0 MB. Single runs swing by
  about 5-10 MB (Windows pages memory back in at different times), so the dock
  adds nothing measurable. Lumen.Dock.dll is not loaded at all when the dock is off.
- The dock does no work while the mouse is away and no app is going fullscreen.

Notes for step 1:
- About 5 MB of that is the three decorative color glows behind the test card.
  Without them the window idles at about 32 MB.
- Lumen.Dock.dll is not loaded at all while the Dock is off (lazy loading works).

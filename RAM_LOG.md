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

# Lumen

Light on RAM. Heavy on style.

A lightweight, modular customization suite that gives Windows 10/11 a polished,
glass-smooth desktop. Built with C# (.NET 8) and WPF. Only the modules you turn on
are loaded into memory. Every feature's idle RAM is published in [RAM_LOG.md](RAM_LOG.md).

## Status

Early development (v0.1). Right now: module system, JSON theme engine, a
theme preview window, and the first version of the Dock:

- your taskbar's pinned apps with their own icons
- icon shape: Original, Rounded, Circle or Square
- icon size, magnification and launch bounce options
- real acrylic blur behind a rounded glass plate
- steps aside automatically when a game or video goes fullscreen

The Windows taskbar is left untouched. Settings are saved in `%APPDATA%\Lumen`.

## Project layout

```
Lumen.sln
Themes/                 theme JSON files (lumen-midnight.json)
assets/                 Lumen logo PNGs (1024, 512, 256) and make_logo.py, which also makes the app icon
src/Lumen.App/          the Lumen.exe that starts everything
src/Lumen.Core/         modules, theme engine, glass controls, memory meter
src/Lumen.Blur/         Mica / Acrylic backdrops and window corners
src/Lumen.Dock/         the dock: your apps, real icons, shapes, magnification
src/Lumen.Motion/       minimize and restore animations (Dock, Swoop, Zoom, Fade, Slide)
src/Lumen.Widgets/      desktop widgets: clock, calendar, system stats
src/Lumen.Pill/         the Pill at the top: music, focus timer, charging
src/Lumen.Spot/         Alt+Space launcher: apps, files, quick math, clipboard history
```

## Run it

Needs the .NET 8 SDK on Windows 10 (1809 or newer) or 11.

Hold Shift while Lumen opens (or run it with `--safe`) to start in Safe Mode: nothing is turned on.

```
dotnet run --project src/Lumen.App
```

## Make a theme

Copy `Themes/lumen-midnight.json`, change the values, and save. Colors are hex
(`#RRGGBB`, or `#AARRGGBB` when you want transparency).

## Privacy

Lumen collects no data. Everything stays on your PC.

# Lumen

Light on RAM. Heavy on style.

A lightweight, modular customization suite that gives Windows 10/11 a polished,
glass-smooth desktop. Built with C# (.NET 8) and WPF. Only the modules you turn on
are loaded into memory. Every feature's idle RAM is published in [RAM_LOG.md](RAM_LOG.md).

## Status

Early development (v0.1). Right now: module system, JSON theme engine and a
theme preview window.

## Project layout

```
Lumen.sln
Themes/                 theme JSON files (lumen-midnight.json)
src/Lumen.App/          the Lumen.exe that starts everything
src/Lumen.Core/         modules, theme engine, glass controls, memory meter
src/Lumen.Blur/         Mica / Acrylic backdrops and window corners
src/Lumen.Dock/         the dock (coming soon)
```

## Run it

Needs the .NET 8 SDK on Windows 10 or 11.

```
dotnet run --project src/Lumen.App
```

## Make a theme

Copy `Themes/lumen-midnight.json`, change the values, and save. Colors are hex
(`#RRGGBB`, or `#AARRGGBB` when you want transparency).

## Privacy

Lumen collects no data. Everything stays on your PC.

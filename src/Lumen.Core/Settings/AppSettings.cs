using Lumen.Core.Diagnostics;
using Lumen.Core.Theming;

namespace Lumen.Core.Settings;

/// <summary>App-wide settings, stored in %APPDATA%\Lumen\app.json.</summary>
public sealed class AppSettings
{
    /// <summary>Ids of the modules that are switched on, for example "blur", "dock".</summary>
    public List<string> EnabledModules { get; set; } = new() { "blur", "dock" };

    /// <summary>Dark, Light, or follow Windows (System).</summary>
    public ThemeMode ThemeMode { get; set; } = ThemeMode.System;

    /// <summary>Full, Lite, or decide by this PC's power (Auto).</summary>
    public EffectsMode Effects { get; set; } = EffectsMode.Auto;

    /// <summary>Theme file used in dark mode (see the Themes page).</summary>
    public string DarkTheme { get; set; } = "lumen-midnight.json";

    /// <summary>Theme file used in light mode.</summary>
    public string LightTheme { get; set; } = "lumen-frost.json";

    /// <summary>Step aside (hide dock and widgets, stop animations) while a game or video is fullscreen.</summary>
    public bool GameModeEnabled { get; set; } = true;

    /// <summary>Glass (blur) behind Lumen's own window on or off.</summary>
    public bool GlassEnabled { get; set; } = true;

    /// <summary>"Acrylic", "Mica" or "MicaAlt".</summary>
    public string GlassMaterial { get; set; } = "Acrylic";

    /// <summary>"Round", "SmallRound" or "Square".</summary>
    public string WindowCorners { get; set; } = "Round";

    /// <summary>How much tint sits over the blur: 0 = clearest glass, 1 = almost solid.</summary>
    public double GlassTint { get; set; } = 0.6;

    /// <summary>
    /// True once the user has allowed Lumen to draw on the desktop (first-run screen).
    /// Until then, nothing is drawn outside Lumen's own window.
    /// </summary>
    public bool DesktopPermissionGiven { get; set; }

    /// <summary>True once the first-run setup (welcome, theme, modules) was finished or skipped.</summary>
    public bool OnboardingDone { get; set; }

    public static AppSettings Load()
    {
        var s = SettingsStore.Load("app", () => new AppSettings());
        // A hand-edited file must not break the window: keep values in their safe range.
        s.GlassTint = double.IsFinite(s.GlassTint) ? Math.Clamp(s.GlassTint, 0.2, 0.95) : 0.6;
        s.GlassMaterial ??= "Acrylic";
        s.WindowCorners ??= "Round";
        s.DarkTheme ??= "lumen-midnight.json";
        s.LightTheme ??= "lumen-frost.json";
        s.EnabledModules ??= new();
        return s;
    }

    public void Save() => SettingsStore.Save("app", this);

    public void SetModuleEnabled(string id, bool enabled)
    {
        EnabledModules.Remove(id);
        if (enabled) EnabledModules.Add(id);
        Save();
    }
}

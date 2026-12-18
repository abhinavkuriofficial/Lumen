using System.IO;
using System.Windows;
using Lumen.Core.Diagnostics;
using Microsoft.Win32;

namespace Lumen.Core.Theming;

/// <summary>Which look the user wants.</summary>
public enum ThemeMode
{
    System, // follow Windows' own light/dark setting, live
    Dark,   // Lumen Midnight
    Light,  // Lumen Frost
}

/// <summary>
/// Picks the right theme file for Dark / Light / System and switches with a
/// smooth crossfade. In System mode it follows Windows live: change Windows to
/// light and Lumen follows. Event-driven, no polling.
/// </summary>
public static class ThemeManager
{
    public const string DarkFile = "lumen-midnight.json";
    public const string LightFile = "lumen-frost.json";

    private static string _folder = "";
    private static string _darkFile = DarkFile;   // theme used in dark mode (Midnight, Graphite, Aurora, Sakura...)
    private static string _lightFile = LightFile; // theme used in light mode (Frost...)

    /// <summary>Themes the user imported live here, so updates of Lumen never delete them.</summary>
    public static string UserFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumen", "Themes");

    /// <summary>The theme file used in dark mode / light mode.</summary>
    public static string DarkTheme => _darkFile;
    public static string LightTheme => _lightFile;

    /// <summary>The file of the theme on screen right now.</summary>
    public static string? ActiveFile => _activeFile;
    private static ThemeMode _mode = ThemeMode.System;
    private static string? _activeFile;

    /// <summary>Called if a theme file is broken (the app logs it).</summary>
    public static Action<Exception>? OnError { get; set; }

    public static ThemeMode Mode => _mode;

    /// <summary>Load the starting theme (no animation) and start following Windows.</summary>
    public static void Initialize(string themesFolder, ThemeMode mode, string? darkTheme = null, string? lightTheme = null)
    {
        _folder = themesFolder;
        _mode = mode;
        if (IsSafeName(darkTheme) && Exists(darkTheme!)) _darkFile = darkTheme!;
        if (IsSafeName(lightTheme) && Exists(lightTheme!)) _lightFile = lightTheme!;
        SystemEvents.UserPreferenceChanged += OnWindowsSettingsChanged;
        ApplyResolved(animate: false);
    }

    public static void Shutdown() => SystemEvents.UserPreferenceChanged -= OnWindowsSettingsChanged;

    /// <summary>Switch Dark / Light / System. Crossfades when animations are on.</summary>
    public static void SetMode(ThemeMode mode)
    {
        _mode = mode;
        ApplyResolved(animate: true);
    }

    /// <summary>
    /// Use this theme. A dark theme becomes the dark-mode theme, a light one the light-mode theme,
    /// and the mode switches so you see it right away (System mode stays System when it already matches).
    /// </summary>
    public static ThemeMode UseTheme(string file)
    {
        if (!IsSafeName(file) || !Exists(file)) return _mode;
        var theme = ThemeEngine.LoadFromFile(PathOf(file));
        bool light = string.Equals(theme.Mode, "light", StringComparison.OrdinalIgnoreCase);
        if (light) _lightFile = file; else _darkFile = file;

        bool windowsLight = WindowsUsesLightTheme();
        if (_mode == ThemeMode.System && windowsLight == light) { /* already showing this side */ }
        else _mode = light ? ThemeMode.Light : ThemeMode.Dark;

        _activeFile = null; // force re-apply even if the same side
        ApplyResolved(animate: true);
        return _mode;
    }

    /// <summary>Every theme Lumen can find: the built-in ones, then the user's imported ones.</summary>
    public static IReadOnlyList<(string File, ThemeDefinition Theme, bool IsUser)> AvailableThemes()
    {
        var list = new List<(string, ThemeDefinition, bool)>();
        foreach (var (folder, isUser) in new[] { (_folder, false), (UserFolder, true) })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var path in Directory.GetFiles(folder, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(path);
                if (list.Any(t => string.Equals(t.Item1, name, StringComparison.OrdinalIgnoreCase))) continue;
                try { list.Add((name, ThemeEngine.LoadFromFile(path), isUser)); }
                catch (Exception ex) { OnError?.Invoke(ex); } // broken file: skip it, never crash
            }
        }
        return list;
    }

    /// <summary>
    /// Copy a theme file into Lumen's theme folder after checking it is a real, small theme.
    /// Returns the new file name. Throws with a friendly message if the file is not a theme.
    /// </summary>
    public static string Import(string sourcePath)
    {
        var info = new FileInfo(sourcePath);
        if (!info.Exists || info.Length > 256 * 1024)
            throw new InvalidDataException("That file is too big to be a Lumen theme.");
        var theme = ThemeEngine.LoadFromFile(sourcePath); // throws if it is not valid theme JSON
        if (string.IsNullOrWhiteSpace(theme.Name))
            throw new InvalidDataException("That file has no theme name.");
        try { ThemeEngine.BuildResources(theme); } // every color must be a real color
        catch (Exception) { throw new InvalidDataException("That theme has a color Lumen cannot read."); }

        Directory.CreateDirectory(UserFolder);
        var baseName = new string(theme.Name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        baseName = System.Text.RegularExpressions.Regex.Replace(baseName, "-{2,}", "-");
        if (baseName.Length == 0) baseName = "theme";
        var name = baseName + ".json";
        for (int i = 2; File.Exists(Path.Combine(UserFolder, name)) || File.Exists(Path.Combine(_folder, name)); i++)
            name = $"{baseName}-{i}.json";
        File.Copy(sourcePath, Path.Combine(UserFolder, name));
        return name;
    }

    /// <summary>Save a theme made in Lumen as a new user theme (checked like an import). Returns its file name.</summary>
    public static string SaveUserTheme(ThemeDefinition theme)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"lumen-theme-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(temp, ThemeEngine.ToJson(theme));
            return Import(temp);
        }
        finally
        {
            try { File.Delete(temp); } catch { }
        }
    }

    /// <summary>Delete a theme the user imported or made. Built-in themes can never be deleted.</summary>
    public static bool DeleteUserTheme(string file)
    {
        if (!IsSafeName(file)) return false;
        var path = Path.Combine(UserFolder, file);
        if (!File.Exists(path) || File.Exists(Path.Combine(_folder, file))) return false;
        File.Delete(path);
        // It was in use: fall back to the built-in theme for that side.
        bool changed = false;
        if (string.Equals(_darkFile, file, StringComparison.OrdinalIgnoreCase)) { _darkFile = DarkFile; changed = true; }
        if (string.Equals(_lightFile, file, StringComparison.OrdinalIgnoreCase)) { _lightFile = LightFile; changed = true; }
        if (changed) { _activeFile = null; ApplyResolved(animate: true); }
        return true;
    }

    /// <summary>Full path of a theme file, built-in folder first.</summary>
    public static string PathOf(string file)
    {
        var builtIn = Path.Combine(_folder, file);
        return File.Exists(builtIn) ? builtIn : Path.Combine(UserFolder, file);
    }

    private static bool Exists(string file) => File.Exists(PathOf(file));

    // Only plain file names like "aurora.json": never a path that could point somewhere else.
    private static bool IsSafeName(string? file) =>
        !string.IsNullOrWhiteSpace(file) && file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
        && file.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && Path.GetFileName(file) == file;

    /// <summary>Re-read the current theme file from disk (for theme makers).</summary>
    public static void Reload()
    {
        _activeFile = null;
        ApplyResolved(animate: false);
    }

    /// <summary>True when Windows itself is set to light mode for apps.</summary>
    public static bool WindowsUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyResolved(bool animate)
    {
        bool light = _mode == ThemeMode.Light || (_mode == ThemeMode.System && WindowsUsesLightTheme());
        var file = light ? _lightFile : _darkFile;
        if (file == _activeFile) return;
        _activeFile = file;

        ThemeDefinition theme;
        try
        {
            theme = ThemeEngine.LoadFromFile(PathOf(file));
            ThemeEngine.BuildResources(theme); // a bad color is caught here, not halfway through applying
        }
        catch (Exception ex)
        {
            // Broken or missing file: never stop the app, fall back to built-in Midnight.
            OnError?.Invoke(ex);
            theme = new ThemeDefinition { Name = "Lumen Midnight (built-in)" };
        }

        if (animate && Effects.AnimationsOn)
            ThemeTransition.Crossfade(() => ThemeEngine.Apply(theme));
        else
            ThemeEngine.Apply(theme);
    }

    private static void OnWindowsSettingsChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_mode != ThemeMode.System || e.Category != UserPreferenceCategory.General) return;
        // Windows may raise this on another thread: hop back to the UI thread.
        Application.Current?.Dispatcher.BeginInvoke(() => ApplyResolved(animate: true));
    }
}

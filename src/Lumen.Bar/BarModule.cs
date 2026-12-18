using System.Windows;
using Lumen.Core.Desktop;
using Lumen.Core.Modules;

namespace Lumen.Bar;

/// <summary>
/// Lumen.Bar: a thin menu bar at the top of the screen. Shows the app in front, a search button
/// (opens Spot) and network, battery and clock. Steps aside while a game or video is fullscreen.
/// While the module is off, none of this exists in memory.
/// </summary>
public sealed class BarModule : ILumenModule
{
    private BarSettings? _settings;
    private BarWindow? _window;
    private FullscreenWatcher? _fullscreen;

    public string Id => "bar";
    public string DisplayName => "Bar";
    public string Description => "A top menu bar with the app name, search and status.";
    public bool IsLoaded { get; private set; }

    public static Action<Exception>? OnError { get; set; }

    /// <summary>Set by the app: open Lumen's settings window.</summary>
    public static Action? OpenSettings { get; set; }

    /// <summary>Set by the app: open Spot.</summary>
    public static Action? OpenSearch { get; set; }

    /// <summary>Set by the app: is Spot on (so the search button can work)?</summary>
    public static Func<bool>? SearchAvailable { get; set; }

    /// <summary>Set by the app: the Spot shortcut, shown next to the search button.</summary>
    public static Func<string>? SearchKey { get; set; }

    public BarSettings Settings => _settings ??= BarSettings.Load();

    public void Load()
    {
        if (IsLoaded) return;
        IsLoaded = true;
        _window = new BarWindow(Settings) { SearchKeyText = SearchKey };
        _window.Show();
        _window.ApplyLook();
        GameMode.Changed += OnGameMode;
        _fullscreen = new FullscreenWatcher();
        _fullscreen.FullscreenChanged += OnFullscreen;
    }

    public void Unload()
    {
        GameMode.Changed -= OnGameMode;
        _fullscreen?.Dispose();
        _fullscreen = null;
        _window?.Close(); // gives the reserved screen space back
        _window = null;
        IsLoaded = false;
    }

    /// <summary>Save and redraw with new settings.</summary>
    public void ApplySettings()
    {
        Settings.Save();
        try { _window?.ApplyLook(); }
        catch (Exception ex) { OnError?.Invoke(ex); }
    }

    /// <summary>Spot was turned on or off, or its shortcut changed: update the search button.</summary>
    public void Refresh()
    {
        try { _window?.ApplyLook(); }
        catch (Exception ex) { OnError?.Invoke(ex); }
    }

    private void OnFullscreen(bool on) => _window?.Dispatcher.BeginInvoke(() => _window?.SetFullscreen(on));

    private void OnGameMode(bool active) => _window?.Dispatcher.BeginInvoke(() =>
    {
        if (_window is null) return;
        _window.Visibility = active ? Visibility.Hidden : Visibility.Visible;
    });
}

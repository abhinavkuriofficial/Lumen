namespace Lumen.Core.Desktop;

/// <summary>
/// Game Mode: when a game or video goes fullscreen, every part of Lumen steps aside
/// (dock hides, widgets hide, animations stop) so the game gets the whole PC.
///
/// One shared watcher for the whole app. Event-driven: Windows tells us when the
/// window in front changes. No polling.
/// </summary>
public static class GameMode
{
    private static FullscreenWatcher? _watcher;
    private static bool _enabled = true;

    /// <summary>Raised when Game Mode turns on (true) or off (false).</summary>
    public static event Action<bool>? Changed;

    /// <summary>The user's switch. Off = Lumen never steps aside.</summary>
    public static bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            bool before = IsActive;
            _enabled = value;
            if (IsActive != before) Changed?.Invoke(IsActive);
        }
    }

    /// <summary>True while a fullscreen game or video is in front (and Game Mode is enabled).</summary>
    public static bool IsActive => _enabled && (_watcher?.IsFullscreen ?? false);

    /// <summary>Start watching. Safe to call more than once.</summary>
    public static void Start()
    {
        if (_watcher is not null) return;
        _watcher = new FullscreenWatcher();
        _watcher.FullscreenChanged += _ =>
        {
            if (_enabled) Changed?.Invoke(IsActive);
        };
    }

    public static void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
    }
}

using Lumen.Core.Modules;

namespace Lumen.Dock;

/// <summary>
/// Lumen.Dock. Your pinned apps with their own icons, on a liquid glass shelf.
/// While the module is off, none of this exists in memory.
/// </summary>
public sealed class DockModule : ILumenModule
{
    private DockWindow? _window;
    private DockSettings? _settings;

    public string Id => "dock";
    public string DisplayName => "Dock";
    public string Description => "Your apps, one glassy shelf away.";
    public bool IsLoaded { get; private set; }

    /// <summary>Use Windows' real blur behind the dock (set from whether the Blur module is on).</summary>
    public bool UseBlur { get; set; } = true;

    /// <summary>The dock's settings (loaded from dock.json on first use).</summary>
    public DockSettings Settings => _settings ??= DockSettings.Load();

    public void Load()
    {
        if (IsLoaded) return;
        // Lite mode (low-end PCs) or Windows' "Transparency effects" off: no blur window at all.
        _window = new DockWindow(Settings, UseBlur && Lumen.Core.Diagnostics.Effects.BlurOn);
        ApplyTaskbar();
        _window.ShowDock();
        IsLoaded = true;
    }

    public void Unload()
    {
        _window?.CloseDock();
        _window = null;
        Lumen.Core.Desktop.Taskbar.Restore(); // the taskbar comes back exactly as it was
        IsLoaded = false;
    }

    /// <summary>Save the settings and redraw the dock with them.</summary>
    public void ApplySettings()
    {
        Settings.Save();
        ApplyTaskbar();
        _window?.Rebuild();
    }

    private void ApplyTaskbar()
    {
        if (Settings.HideTaskbar) Lumen.Core.Desktop.Taskbar.Hide();
        else Lumen.Core.Desktop.Taskbar.Restore();
    }
}

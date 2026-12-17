using System.Windows;
using Lumen.Core.Desktop;
using Lumen.Core.Modules;

namespace Lumen.Widgets;

/// <summary>
/// Lumen.Widgets: clock, calendar and system stats on the desktop.
/// Each widget is guarded on its own: if one fails, only that one closes and the rest keep going.
/// While the module is off, none of this exists in memory.
/// </summary>
public sealed class WidgetsModule : ILumenModule
{
    private readonly Dictionary<WidgetKind, WidgetWindow> _windows = new();
    private WidgetSettings? _settings;

    public string Id => "widgets";
    public string DisplayName => "Widgets";
    public string Description => "Clock, calendar and system stats on your desktop.";
    public bool IsLoaded { get; private set; }

    /// <summary>Called when a widget fails (the app logs it).</summary>
    public static Action<Exception>? OnError { get; set; }

    public WidgetSettings Settings => _settings ??= WidgetSettings.Load();

    public void Load()
    {
        if (IsLoaded) return;
        IsLoaded = true;
        GameMode.Changed += OnGameMode;
        foreach (var kind in Enum.GetValues<WidgetKind>())
            if (Settings.Get(kind).Enabled) Open(kind);
    }

    public void Unload()
    {
        GameMode.Changed -= OnGameMode;
        foreach (var w in _windows.Values.ToList()) w.Close();
        _windows.Clear();
        IsLoaded = false;
    }

    /// <summary>Turn one widget on or off.</summary>
    public void SetEnabled(WidgetKind kind, bool on)
    {
        Settings.Get(kind).Enabled = on;
        Settings.Save();
        if (!IsLoaded) return;
        if (on) Open(kind);
        else Close(kind);
    }

    /// <summary>Save and redraw every widget with the new options.</summary>
    public void ApplySettings()
    {
        Settings.Save();
        foreach (var w in _windows.Values)
        {
            Guard(w, () =>
            {
                w.ApplyLook();
                w.Body.Refresh();
            });
        }
    }

    private void Open(WidgetKind kind)
    {
        if (_windows.ContainsKey(kind)) return;
        try
        {
            WidgetBody body = kind switch
            {
                WidgetKind.Calendar => new CalendarWidget(Settings),
                WidgetKind.Stats => new StatsWidget(Settings),
                _ => new ClockWidget(Settings),
            };
            var window = new WidgetWindow(body, Settings.Get(kind), Settings, DefaultSpot(kind));
            body.Failed += ex =>
            {
                OnError?.Invoke(ex);
                if (_windows.TryGetValue(kind, out var w) && w == window) Close(kind);
            };
            _windows[kind] = window;
            window.Closed += (_, _) => { if (_windows.TryGetValue(kind, out var w) && w == window) _windows.Remove(kind); };
            if (!(Settings.HideInGameMode && GameMode.IsActive)) window.Show();
            else body.Pause();
        }
        catch (Exception ex)
        {
            OnError?.Invoke(ex);
            Close(kind);
        }
    }

    private void Close(WidgetKind kind)
    {
        if (_windows.Remove(kind, out var w)) w.Close();
    }

    /// <summary>Run widget code; if it throws, log it and close only that widget.</summary>
    private void Guard(WidgetWindow w, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            OnError?.Invoke(ex);
            var kind = _windows.FirstOrDefault(p => p.Value == w).Key;
            Close(kind);
        }
    }

    private void OnGameMode(bool active)
    {
        if (!Settings.HideInGameMode) return;
        foreach (var w in _windows.Values.ToList())
        {
            Guard(w, () =>
            {
                if (active) { w.Body.Pause(); w.Hide(); }
                else { w.Show(); w.Body.Resume(); }
            });
        }
    }

    /// <summary>First time: stack the widgets in the top-right corner of the main screen.</summary>
    private static Point DefaultSpot(WidgetKind kind)
    {
        var area = SystemParameters.WorkArea;
        double x = area.Right - 300;
        return kind switch
        {
            WidgetKind.Calendar => new Point(x, area.Top + 215),
            WidgetKind.Stats => new Point(x, area.Top + 470),
            _ => new Point(x, area.Top + 40),
        };
    }
}

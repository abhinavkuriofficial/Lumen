using Lumen.Core.Settings;

namespace Lumen.Widgets;

public enum WidgetKind { Clock, Calendar, Stats }

public enum ClockStyle { Digital, Analog, Minimal }

public enum WidgetSize { S, M, L }

/// <summary>One widget: on or off, and where it sits (empty = not placed yet, use the default spot).</summary>
public sealed class WidgetPlacement
{
    public bool Enabled { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
}

/// <summary>Everything the user can change about widgets. Saved in %APPDATA%\Lumen\widgets.json.</summary>
public sealed class WidgetSettings
{
    public WidgetPlacement Clock { get; set; } = new() { Enabled = true };
    public WidgetPlacement Calendar { get; set; } = new();
    public WidgetPlacement Stats { get; set; } = new();

    // ---- Clock options ----
    public ClockStyle ClockStyle { get; set; } = ClockStyle.Digital;
    public bool Use24Hour { get; set; }
    public bool ShowDate { get; set; } = true;
    public WidgetSize Size { get; set; } = WidgetSize.M;

    // ---- All widgets ----
    /// <summary>Widgets cannot be dragged around by accident.</summary>
    public bool LockPositions { get; set; }

    /// <summary>Hide every widget while a game or video is fullscreen.</summary>
    public bool HideInGameMode { get; set; } = true;

    /// <summary>How solid the widget glass is, 0.15 to 1.</summary>
    public double GlassOpacity { get; set; } = 0.55;

    /// <summary>Corner radius in px, 0 to 32.</summary>
    public double CornerRadius { get; set; } = 22;

    public WidgetPlacement Get(WidgetKind kind) => kind switch
    {
        WidgetKind.Calendar => Calendar,
        WidgetKind.Stats => Stats,
        _ => Clock,
    };

    public static WidgetSettings Load()
    {
        var s = SettingsStore.Load("widgets", () => new WidgetSettings());
        s.Clamp();
        return s;
    }

    public void Save()
    {
        Clamp();
        SettingsStore.Save("widgets", this);
    }

    /// <summary>Keep every value safe, even if someone edits the JSON by hand.</summary>
    private void Clamp()
    {
        Clock ??= new() { Enabled = true };
        Calendar ??= new();
        Stats ??= new();
        if (!Enum.IsDefined(ClockStyle)) ClockStyle = ClockStyle.Digital;
        if (!Enum.IsDefined(Size)) Size = WidgetSize.M;
        GlassOpacity = double.IsFinite(GlassOpacity) ? Math.Clamp(GlassOpacity, 0.15, 1) : 0.55;
        CornerRadius = double.IsFinite(CornerRadius) ? Math.Clamp(CornerRadius, 0, 32) : 22;
    }
}

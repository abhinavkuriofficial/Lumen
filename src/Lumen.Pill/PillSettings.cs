using Lumen.Core.Settings;

namespace Lumen.Pill;

public enum PillPosition { Left, Center, Right }

public enum PillSize { Compact, Comfortable }

public enum PillExpand { Hover, Click }

public enum PillStyle { Solid, Glass }

/// <summary>Everything the user can change about the Pill. Saved in %APPDATA%\Lumen\pill.json.</summary>
public sealed class PillSettings
{
    // ---- What shows up ----
    public bool ShowMusic { get; set; } = true;
    public bool ShowTimer { get; set; } = true;
    public bool ShowCharging { get; set; } = true;

    // ---- Look and feel ----
    public PillPosition Position { get; set; } = PillPosition.Center;
    public PillSize Size { get; set; } = PillSize.Compact;
    public PillExpand ExpandOn { get; set; } = PillExpand.Hover;
    public PillStyle Style { get; set; } = PillStyle.Solid;

    /// <summary>How long a short peek (charging, timer done, paused music) stays, in seconds. 2 to 10.</summary>
    public double AutoCollapseSeconds { get; set; } = 4;

    /// <summary>Accent color as #RRGGBB, or empty to use the theme's own accent.</summary>
    public string Accent { get; set; } = "";

    /// <summary>Last timer length picked, in minutes.</summary>
    public int TimerMinutes { get; set; } = 25;

    public static PillSettings Load()
    {
        var s = SettingsStore.Load("pill", () => new PillSettings());
        s.Clamp();
        return s;
    }

    public void Save()
    {
        Clamp();
        SettingsStore.Save("pill", this);
    }

    /// <summary>Keep every value safe, even if someone edits the JSON by hand.</summary>
    private void Clamp()
    {
        if (!Enum.IsDefined(Position)) Position = PillPosition.Center;
        if (!Enum.IsDefined(Size)) Size = PillSize.Compact;
        if (!Enum.IsDefined(ExpandOn)) ExpandOn = PillExpand.Hover;
        if (!Enum.IsDefined(Style)) Style = PillStyle.Solid;
        AutoCollapseSeconds = double.IsFinite(AutoCollapseSeconds) ? Math.Clamp(AutoCollapseSeconds, 2, 10) : 4;
        TimerMinutes = Math.Clamp(TimerMinutes, 1, 180);
        Accent ??= "";
        // Only a plain #RRGGBB color is accepted.
        if (Accent.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(Accent, "^#[0-9A-Fa-f]{6}$")) Accent = "";
    }

    /// <summary>Back to how the Pill looks on a fresh install.</summary>
    public void Reset()
    {
        var d = new PillSettings();
        ShowMusic = d.ShowMusic; ShowTimer = d.ShowTimer; ShowCharging = d.ShowCharging;
        Position = d.Position; Size = d.Size; ExpandOn = d.ExpandOn; Style = d.Style;
        AutoCollapseSeconds = d.AutoCollapseSeconds; Accent = d.Accent;
    }
}

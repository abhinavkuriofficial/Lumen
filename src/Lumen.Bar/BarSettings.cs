using Lumen.Core.Settings;

namespace Lumen.Bar;

public enum BarHeight { Thin, Normal, Tall }

public enum BarStyle { Solid, Glass }

/// <summary>Everything the user can change about the Bar. Saved in %APPDATA%\Lumen\bar.json.</summary>
public sealed class BarSettings
{
    public BarHeight Height { get; set; } = BarHeight.Normal;
    public BarStyle Style { get; set; } = BarStyle.Glass;

    /// <summary>Keep maximized windows below the bar (like the taskbar does). Off = the bar floats over them.</summary>
    public bool ReserveSpace { get; set; } = true;

    public bool ShowAppName { get; set; } = true;
    public bool ShowSearch { get; set; } = true;
    public bool ShowBattery { get; set; } = true;
    public bool ShowNetwork { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool Use24Hour { get; set; }

    public double PixelHeight => Height switch { BarHeight.Thin => 26, BarHeight.Tall => 36, _ => 30 };

    public static BarSettings Load()
    {
        var s = SettingsStore.Load("bar", () => new BarSettings());
        s.Clamp();
        return s;
    }

    public void Save()
    {
        Clamp();
        SettingsStore.Save("bar", this);
    }

    private void Clamp()
    {
        if (!Enum.IsDefined(Height)) Height = BarHeight.Normal;
        if (!Enum.IsDefined(Style)) Style = BarStyle.Glass;
    }

    public void Reset()
    {
        var d = new BarSettings();
        Height = d.Height; Style = d.Style; ReserveSpace = d.ReserveSpace; ShowAppName = d.ShowAppName;
        ShowSearch = d.ShowSearch; ShowBattery = d.ShowBattery; ShowNetwork = d.ShowNetwork;
        ShowDate = d.ShowDate; Use24Hour = d.Use24Hour;
    }
}

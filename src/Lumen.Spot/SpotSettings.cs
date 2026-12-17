using Lumen.Core.Settings;

namespace Lumen.Spot;

public enum SpotHotkey { AltSpace, CtrlSpace, AltShiftSpace }

/// <summary>Everything the user can change about Spot. Saved in %APPDATA%\Lumen\spot.json.</summary>
public sealed class SpotSettings
{
    public SpotHotkey Hotkey { get; set; } = SpotHotkey.AltSpace;

    public bool SearchApps { get; set; } = true;
    public bool SearchFiles { get; set; } = true;
    public bool Calculator { get; set; } = true;

    /// <summary>Off by default: copied text can be private. Kept in memory only, never written to disk.</summary>
    public bool ClipboardHistory { get; set; }

    /// <summary>How many results show at most. 4 to 12.</summary>
    public int MaxResults { get; set; } = 8;

    /// <summary>How many times each app was opened from Spot, so favourites rise to the top.</summary>
    public Dictionary<string, int> Launches { get; set; } = new();

    public static SpotSettings Load()
    {
        var s = SettingsStore.Load("spot", () => new SpotSettings());
        s.Clamp();
        return s;
    }

    public void Save()
    {
        Clamp();
        SettingsStore.Save("spot", this);
    }

    private void Clamp()
    {
        if (!Enum.IsDefined(Hotkey)) Hotkey = SpotHotkey.AltSpace;
        MaxResults = Math.Clamp(MaxResults, 4, 12);
        Launches ??= new();
        // Keep the launch list small even after years of use.
        if (Launches.Count > 300)
            Launches = Launches.OrderByDescending(p => p.Value).Take(200).ToDictionary(p => p.Key, p => p.Value);
    }

    public void Reset()
    {
        var d = new SpotSettings();
        Hotkey = d.Hotkey; SearchApps = d.SearchApps; SearchFiles = d.SearchFiles;
        Calculator = d.Calculator; ClipboardHistory = d.ClipboardHistory; MaxResults = d.MaxResults;
    }

    public static string HotkeyText(SpotHotkey k) => k switch
    {
        SpotHotkey.CtrlSpace => "Ctrl + Space",
        SpotHotkey.AltShiftSpace => "Alt + Shift + Space",
        _ => "Alt + Space",
    };
}

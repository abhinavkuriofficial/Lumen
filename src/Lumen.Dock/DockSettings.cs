using System.IO;
using Lumen.Core.Settings;

namespace Lumen.Dock;

/// <summary>How app icons are framed. The icon itself always stays the app's own icon.</summary>
public enum DockIconShape
{
    Original,  // exactly as the app made it
    Rounded,   // on a tile with soft corners
    Circle,    // on a round badge
    Square,    // on a tile with sharp corners
}

/// <summary>Everything the user can change about the dock. Saved in %APPDATA%\Lumen\dock.json.</summary>
public sealed class DockSettings
{
    /// <summary>Full paths of pinned apps or shortcuts, left to right.</summary>
    public List<string> PinnedApps { get; set; } = new();

    public DockIconShape IconShape { get; set; } = DockIconShape.Rounded;

    /// <summary>Icon size in px (at 100% scaling). 32 to 80.</summary>
    public double IconSize { get; set; } = 48;

    /// <summary>How big the icon under the mouse grows. 1.0 = off, up to 2.0.</summary>
    public double Magnification { get; set; } = 1.6;

    /// <summary>Corner radius of the dock plate in px. 0 to 32.</summary>
    public double DockCorners { get; set; } = 20;

    /// <summary>How solid the dock plate is over the blur, 0.0 to 1.0.</summary>
    public double BackgroundOpacity { get; set; } = 0.45;

    public bool BounceOnLaunch { get; set; } = true;

    /// <summary>Put the Windows taskbar on auto-hide while the dock is on (put back when it is off).</summary>
    public bool HideTaskbar { get; set; } = true;

    /// <summary>The dock slides down out of the way and comes back when the mouse touches the bottom edge.</summary>
    public bool AutoHide { get; set; }

    /// <summary>A Start button at the left end of the dock (opens the Windows Start menu).</summary>
    public bool ShowStart { get; set; } = true;

    /// <summary>Apps that are open but not pinned also show in the dock, like on the taskbar.</summary>
    public bool ShowOpenApps { get; set; } = true;

    /// <summary>Set once Microsoft Store has been added to the pins (so removing it later sticks).</summary>
    public bool StoreAdded { get; set; }

    public const string StorePin = @"shell:AppsFolder\Microsoft.WindowsStore_8wekyb3d8bbwe!App";

    public static DockSettings Load()
    {
        var settings = SettingsStore.Load("dock", CreateDefaults);
        settings.Clamp();
        if (!settings.StoreAdded)
        {
            // One time: Microsoft Store joins the dock (if this PC has it).
            settings.StoreAdded = true;
            if (!settings.PinnedApps.Contains(StorePin, StringComparer.OrdinalIgnoreCase)
                && Lumen.Core.Desktop.AppIcons.DisplayName(StorePin) is not null)
                settings.PinnedApps.Add(StorePin);
            settings.Save();
        }
        return settings;
    }

    public void Save()
    {
        Clamp();
        SettingsStore.Save("dock", this);
    }

    /// <summary>Keep every value in a safe range, even if someone edits the JSON by hand.</summary>
    private void Clamp()
    {
        IconSize = Math.Clamp(IconSize, 32, 80);
        Magnification = Math.Clamp(Magnification, 1.0, 2.0);
        DockCorners = Math.Clamp(DockCorners, 0, 32);
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0, 1);
        PinnedApps ??= new();
    }

    /// <summary>First run: start with the same apps the user already pinned to the Windows taskbar.</summary>
    private static DockSettings CreateDefaults()
    {
        var settings = new DockSettings();
        var taskbarPins = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

        if (Directory.Exists(taskbarPins))
        {
            settings.PinnedApps.AddRange(Directory.GetFiles(taskbarPins, "*.lnk").OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
        }

        if (settings.PinnedApps.Count == 0)
        {
            settings.PinnedApps.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        }
        return settings;
    }
}

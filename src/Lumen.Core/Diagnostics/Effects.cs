using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Lumen.Core.Diagnostics;

/// <summary>How much eye candy Lumen uses.</summary>
public enum EffectsMode
{
    Auto,  // Full on capable PCs, Lite on low-end ones (default)
    Full,  // blur, smooth animations, transitions
    Lite,  // no blur, instant changes: smooth even on old or slow PCs
}

/// <summary>
/// One switch every Lumen feature checks before doing anything fancy.
/// "Lite" turns off blur, smoothing, bounces and fades, so Lumen runs well
/// on low-end PCs (old graphics, little RAM, 2 cores, or no GPU acceleration).
/// </summary>
public static class Effects
{
    private static EffectsMode _mode = EffectsMode.Auto;

    /// <summary>Raised when the effective level changes, so open windows can update.</summary>
    public static event Action? Changed;

    public static EffectsMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            Changed?.Invoke();
        }
    }

    /// <summary>True when Lumen should keep things simple right now.</summary>
    public static bool IsLite => Mode switch
    {
        EffectsMode.Full => false,
        EffectsMode.Lite => true,
        _ => IsLowEndDevice,
    };

    /// <summary>Animations allowed: not Lite, and Windows' own "Animation effects" setting is on.</summary>
    public static bool AnimationsOn => !IsLite && SystemParameters.ClientAreaAnimation;

    /// <summary>Blur allowed: not Lite, and Windows' own "Transparency effects" setting is on.</summary>
    public static bool BlurOn => !IsLite && WindowsTransparencyEnabled();

    /// <summary>Measured once at startup; cheap.</summary>
    public static bool IsLowEndDevice { get; } = DetectLowEnd();

    /// <summary>Why we think this PC is low-end (shown in the UI, so users know).</summary>
    public static string DeviceSummary { get; private set; } = "";

    private static bool DetectLowEnd()
    {
        int renderTier = RenderCapability.Tier >> 16;               // 2 = full GPU acceleration
        double ramGb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024d / 1024 / 1024;
        int cores = Environment.ProcessorCount;

        var reasons = new List<string>();
        if (renderTier < 2) reasons.Add("limited graphics acceleration");
        if (ramGb < 4) reasons.Add($"{ramGb:0.#} GB RAM");
        if (cores <= 2) reasons.Add($"{cores} CPU cores");

        DeviceSummary = reasons.Count == 0
            ? $"Capable PC ({ramGb:0} GB RAM, {cores} cores, GPU acceleration on)"
            : "Low-end PC: " + string.Join(", ", reasons);
        return reasons.Count > 0;
    }

    private static bool WindowsTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is not int value || value != 0;
        }
        catch
        {
            return true;
        }
    }
}

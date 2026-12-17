using Lumen.Core.Settings;

namespace Lumen.Motion;

/// <summary>How a minimizing window moves.</summary>
public enum MotionStyle
{
    /// <summary>Shrinks and flies straight into its dock icon (or the bottom of the screen).</summary>
    Dock,
    /// <summary>Like Dock, but along a soft curve up and over.</summary>
    Swoop,
    /// <summary>Shrinks toward its own center and fades.</summary>
    Zoom,
    /// <summary>Shrinks a little and fades out where it is.</summary>
    Fade,
    /// <summary>Drops down off the bottom of the screen.</summary>
    Slide,
}

public enum MotionSpeed { Fast, Normal, Slow }

/// <summary>The character of the movement.</summary>
public enum MotionFeel
{
    /// <summary>Calm, gentle start and end.</summary>
    Smooth,
    /// <summary>Quick and crisp.</summary>
    Snappy,
    /// <summary>A small wind-up going away and a little bounce coming back.</summary>
    Bouncy,
}

/// <summary>Motion options, saved in %APPDATA%\Lumen\motion.json.</summary>
public sealed class MotionSettings
{
    public MotionStyle Style { get; set; } = MotionStyle.Dock;

    public MotionSpeed Speed { get; set; } = MotionSpeed.Normal;

    public MotionFeel Feel { get; set; } = MotionFeel.Smooth;

    /// <summary>Also animate when a window comes back from the dock.</summary>
    public bool AnimateRestore { get; set; } = true;

    /// <summary>The window turns see-through as it moves (off = stays solid until the end).</summary>
    public bool FadeWhileMoving { get; set; } = true;

    /// <summary>No animations while a game or video is fullscreen (Game Mode).</summary>
    public bool PauseInFullscreen { get; set; } = true;

    /// <summary>Animation length in milliseconds for the chosen speed and feel (worked out, not saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int DurationMs
    {
        get
        {
            int ms = Speed switch
            {
                MotionSpeed.Fast => 180,
                MotionSpeed.Slow => 400,
                _ => 260,
            };
            return Feel == MotionFeel.Snappy ? (int)(ms * 0.75) : Feel == MotionFeel.Bouncy ? (int)(ms * 1.15) : ms;
        }
    }

    public static MotionSettings Load()
    {
        var s = SettingsStore.Load("motion", () => new MotionSettings());
        // A hand-edited file must not break anything: unknown values go back to the defaults.
        if (!Enum.IsDefined(s.Style)) s.Style = MotionStyle.Dock;
        if (!Enum.IsDefined(s.Speed)) s.Speed = MotionSpeed.Normal;
        if (!Enum.IsDefined(s.Feel)) s.Feel = MotionFeel.Smooth;
        return s;
    }

    public void Save() => SettingsStore.Save("motion", this);
}

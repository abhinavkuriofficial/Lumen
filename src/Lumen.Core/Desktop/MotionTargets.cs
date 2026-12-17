namespace Lumen.Core.Desktop;

/// <summary>
/// A small meeting point between modules that do not know each other.
/// The Dock says "this app's icon is here on screen"; Motion asks it when a window
/// minimizes, so the window can fly into its own icon.
/// If the Dock is off, nobody answers and Motion uses the bottom of the screen instead.
/// </summary>
public static class MotionTargets
{
    /// <summary>
    /// Given an app's .exe path, return its dock icon on screen in physical pixels
    /// (left, top, width, height), or null if the dock has no icon for it.
    /// </summary>
    public static Func<string, (int X, int Y, int Width, int Height)?>? FindDockIcon { get; set; }
}

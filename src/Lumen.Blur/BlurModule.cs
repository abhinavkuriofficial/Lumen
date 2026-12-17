using System.Windows;
using System.Windows.Interop;
using Lumen.Core.Modules;

namespace Lumen.Blur;

/// <summary>What Windows draws behind a window.</summary>
public enum BackdropKind
{
    None,     // plain theme background
    Mica,     // soft wallpaper-tinted material (Win11)
    Acrylic,  // frosted blur of what is behind the window (Win11, Win10 fallback)
    MicaAlt,  // stronger Mica, used for tabbed/main windows (Win11)
}

/// <summary>Window corner shape (Windows 11 only; Windows 10 windows are always square).</summary>
public enum CornerKind
{
    Round,       // normal Windows 11 rounding
    SmallRound,  // tighter rounding
    Square,      // no rounding
}

/// <summary>
/// Lumen.Blur. The blur itself is done by Windows (DWM) on the GPU, so it
/// costs Lumen about 0 MB. The real work is in <see cref="WindowMaterial"/>.
/// When this module is off, other modules (like the Dock) skip the blur and
/// use a solid tint instead.
/// </summary>
public sealed class BlurModule : ILumenModule
{
    public string Id => "blur";
    public string DisplayName => "Blur";
    public string Description => "Frosted glass behind Lumen windows. Windows does the heavy lifting.";
    public bool IsLoaded { get; private set; }

    public void Load() => IsLoaded = true;
    public void Unload() => IsLoaded = false;

    /// <summary>True on Windows 11 22H2 and newer, where system backdrops exist.</summary>
    public static bool SupportsSystemBackdrop => WindowMaterial.SupportsSystemBackdrop;

    /// <summary>Give a WPF window a backdrop (call from SourceInitialized or later).</summary>
    public void ApplyBackdrop(Window window, BackdropKind kind, bool darkMode)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) WindowMaterial.ApplyBackdrop(hwnd, kind, darkMode);
    }

    /// <summary>Choose the window corner shape (Windows 11).</summary>
    public void ApplyCorners(Window window, CornerKind kind)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) WindowMaterial.ApplyCorners(hwnd, kind);
    }
}

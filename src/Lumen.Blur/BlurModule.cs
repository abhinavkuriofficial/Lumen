using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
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
/// costs Lumen about 0 MB. We only ask for it through DwmSetWindowAttribute.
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
    public static bool SupportsSystemBackdrop => Environment.OSVersion.Version.Build >= 22621;

    /// <summary>
    /// Give a window a backdrop. Call it from the window's SourceInitialized event
    /// (or any time later to switch). The window's own Background must be Transparent.
    /// </summary>
    public void ApplyBackdrop(Window window, BackdropKind kind, bool darkMode)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        // Let DWM draw through WPF's client area.
        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is not null)
            source.CompositionTarget.BackgroundColor = kind == BackdropKind.None ? Colors.Black : Colors.Transparent;

        // Dark or light frame + material.
        int dark = darkMode ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        if (SupportsSystemBackdrop)
        {
            var margins = kind == BackdropKind.None ? new Margins(0) : new Margins(-1);
            DwmExtendFrameIntoClientArea(hwnd, ref margins);

            int type = kind switch
            {
                BackdropKind.Mica => DWMSBT_MAINWINDOW,
                BackdropKind.Acrylic => DWMSBT_TRANSIENTWINDOW,
                BackdropKind.MicaAlt => DWMSBT_TABBEDWINDOW,
                _ => DWMSBT_NONE,
            };
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int));
        }
        else
        {
            // Windows 10 fallback: the older "acrylic blur behind" accent.
            ApplyWin10Accent(hwnd, kind == BackdropKind.None ? ACCENT_DISABLED : ACCENT_ENABLE_ACRYLICBLURBEHIND);
        }
    }

    /// <summary>Choose the window corner shape (Windows 11).</summary>
    public void ApplyCorners(Window window, CornerKind kind)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int pref = kind switch
        {
            CornerKind.Square => DWMWCP_DONOTROUND,
            CornerKind.SmallRound => DWMWCP_ROUNDSMALL,
            _ => DWMWCP_ROUND,
        };
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
    }

    // ================= Win32 / DWM =================

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2;     // Mica
    private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic
    private const int DWMSBT_TABBEDWINDOW = 4;    // Mica Alt

    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUNDSMALL = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
        public Margins(int all) { Left = Right = Top = Bottom = all; }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    // ---- Windows 10 accent (undocumented but widely used, safe API) ----

    private const int ACCENT_DISABLED = 0;
    private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;
    private const int WCA_ACCENT_POLICY = 19;

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor; // AABBGGRR tint
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    private static void ApplyWin10Accent(IntPtr hwnd, int state)
    {
        var accent = new AccentPolicy { AccentState = state, GradientColor = 0x991A0F0B }; // Deep Space, 60%
        int size = Marshal.SizeOf<AccentPolicy>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = WCA_ACCENT_POLICY, Data = ptr, SizeOfData = size };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }
}

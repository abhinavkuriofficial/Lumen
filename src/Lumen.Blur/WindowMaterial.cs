using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lumen.Blur;

/// <summary>
/// Talks to Windows' compositor (DWM) to put Mica / Acrylic behind a window.
/// Only safe, public window APIs on our OWN windows: nothing is injected into other apps.
/// </summary>
public static class WindowMaterial
{
    /// <summary>True on Windows 11 22H2 and newer, where system backdrops exist.</summary>
    public static bool SupportsSystemBackdrop => Environment.OSVersion.Version.Build >= 22621;

    /// <summary>True on Windows 11 (any version), where windows have rounded corners and borders.</summary>
    public static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    /// <summary>Put a backdrop behind a window. Its WPF Background must be Transparent.</summary>
    public static void ApplyBackdrop(IntPtr hwnd, BackdropKind kind, bool darkMode)
    {
        // Let DWM draw through WPF's client area.
        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is not null)
            source.CompositionTarget.BackgroundColor = kind == BackdropKind.None ? Colors.Black : Colors.Transparent;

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

    /// <summary>
    /// Acrylic blur that follows the window's own shape (region), on Windows 10 and 11.
    /// Windows 11's newer system backdrop always fills the full rectangle, so for
    /// rounded panels like the dock we use this one. tintArgb = #AARRGGBB.
    /// </summary>
    public static void ApplyShapedAcrylic(IntPtr hwnd, uint tintArgb)
    {
        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is not null)
            source.CompositionTarget.BackgroundColor = Colors.Transparent;

        // Windows wants the tint as AABBGGRR.
        uint a = tintArgb >> 24, r = (tintArgb >> 16) & 0xFF, g = (tintArgb >> 8) & 0xFF, b = tintArgb & 0xFF;
        ApplyWin10Accent(hwnd, ACCENT_ENABLE_ACRYLICBLURBEHIND, (a << 24) | (b << 16) | (g << 8) | r);
    }

    /// <summary>Choose the window corner shape (Windows 11).</summary>
    public static void ApplyCorners(IntPtr hwnd, CornerKind kind)
    {
        int pref = kind switch
        {
            CornerKind.Square => DWMWCP_DONOTROUND,
            CornerKind.SmallRound => DWMWCP_ROUNDSMALL,
            _ => DWMWCP_ROUND,
        };
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
    }

    /// <summary>Remove the thin Windows 11 border DWM draws around windows.</summary>
    public static void HideSystemBorder(IntPtr hwnd)
    {
        int none = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref none, sizeof(int));
    }

    /// <summary>
    /// Clip a window to a rounded rectangle (sizes in physical pixels).
    /// Used for blur panels whose corners are bigger than Windows' own rounding.
    /// </summary>
    public static void SetRoundedRegion(IntPtr hwnd, int width, int height, int radius)
    {
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius * 2, radius * 2);
        if (SetWindowRgn(hwnd, region, true) == 0)
            DeleteObject(region); // on success Windows owns the region; on failure we free it
    }

    // ================= Win32 / DWM =================

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2;      // Mica
    private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic
    private const int DWMSBT_TABBEDWINDOW = 4;    // Mica Alt

    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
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

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

    // ---- Windows 10 accent (undocumented but widely used, only touches our window) ----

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

    private static void ApplyWin10Accent(IntPtr hwnd, int state, uint tintAbgr = 0x991A0F0B) // default: Deep Space, 60%
    {
        var accent = new AccentPolicy { AccentState = state, GradientColor = tintAbgr };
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

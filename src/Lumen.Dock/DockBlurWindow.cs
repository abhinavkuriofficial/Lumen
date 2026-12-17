using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Lumen.Blur;

namespace Lumen.Dock;

/// <summary>
/// An empty window that sits exactly behind the dock plate and only shows
/// Windows' real acrylic blur. The dock itself (icons, glass edges) is drawn
/// in the see-through DockWindow on top. Two windows are needed because Windows
/// blurs a whole window, and the dock window is bigger than the plate (room for
/// magnified icons and labels).
/// </summary>
internal sealed class DockBlurWindow : Window
{
    private IntPtr _hwnd;
    private int _lastW, _lastH, _lastRadius;

    public DockBlurWindow()
    {
        Title = "Lumen Dock Blur";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Background = Brushes.Transparent;
        Width = 1;
        Height = 1;
        // No WindowChrome here on purpose: WindowChrome resets the window region on every
        // resize, which would undo our rounded corners. WindowMaterial extends the glass itself.

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeDock.MakeToolWindow(_hwnd, clickThrough: true);
            // Very light tint: the dock plate on top adds the theme's own tint.
            WindowMaterial.ApplyShapedAcrylic(_hwnd, 0x220B0F1A);
            if (WindowMaterial.IsWindows11)
            {
                // Newer Windows 11 builds ignore the window region for this blur and draw it square,
                // which showed as dark square corners. Windows 11's own rounded window corners do
                // clip it, so use those (and SetBounds tucks the blur inside the dock's curve).
                WindowMaterial.ApplyCorners(_hwnd, CornerKind.Round);
                WindowMaterial.HideSystemBorder(_hwnd);
            }
        };
    }

    /// <summary>Match the blur's own light tint to a light or dark theme.</summary>
    public void SetTint(bool light)
    {
        if (_hwnd == IntPtr.Zero) return;
        WindowMaterial.ApplyShapedAcrylic(_hwnd, light ? 0x33F3F5FAu : 0x220B0F1Au);
    }

    /// <summary>Move/resize to match the plate (all values in physical pixels).</summary>
    public void SetBounds(int x, int y, int width, int height, int radius)
    {
        if (_hwnd == IntPtr.Zero || width <= 0 || height <= 0) return;

        if (WindowMaterial.IsWindows11)
        {
            // Windows 11 rounds this window with its own radius (8 px at 100% scaling), which is
            // smaller than the dock's. Move the blur in a little on every side so its corners
            // stay inside the dock's rounded edge instead of poking out.
            double systemRadius = 8 * VisualTreeHelper.GetDpi(this).DpiScaleX;
            int inset = (int)Math.Ceiling(Math.Max(0, radius - systemRadius) * (1 - 1 / Math.Sqrt(2))) + 1;
            inset = Math.Min(inset, Math.Min(width, height) / 4);
            x += inset; y += inset; width -= inset * 2; height -= inset * 2;
            radius = (int)systemRadius;
        }

        NativeDock.SetWindowPos(_hwnd, IntPtr.Zero, x, y, width, height,
            NativeDock.SWP_NOACTIVATE | NativeDock.SWP_NOZORDER);

        // Inset by 1px so the plate's smooth (anti-aliased) edge covers the region's hard edge.
        if (width != _lastW || height != _lastH || radius != _lastRadius)
        {
            WindowMaterial.SetRoundedRegion(_hwnd, width, height, radius);
            _lastW = width; _lastH = height; _lastRadius = radius;
        }
    }
}

/// <summary>Win32 bits shared by the dock windows.</summary>
internal static class NativeDock
{
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x00000020;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Hide from Alt+Tab and the taskbar, and never steal focus from the user's app.</summary>
    public static void MakeToolWindow(IntPtr hwnd, bool clickThrough)
    {
        long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        style |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        if (clickThrough) style |= WS_EX_TRANSPARENT;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style));
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}

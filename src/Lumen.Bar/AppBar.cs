using System.Runtime.InteropServices;

namespace Lumen.Bar;

/// <summary>
/// Registers the bar with Windows as an "app bar" (the same system the taskbar uses), so maximized
/// windows stop below it instead of covering it. Removing it gives the space back.
/// </summary>
internal sealed class AppBar
{
    private const int ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3;
    private const int ABE_TOP = 1;

    private readonly IntPtr _hwnd;
    private bool _registered;

    /// <summary>The message Windows sends when another app bar or a fullscreen app changes things.</summary>
    public int CallbackMessage { get; }

    public AppBar(IntPtr hwnd)
    {
        _hwnd = hwnd;
        CallbackMessage = RegisterWindowMessage("LumenBarAppBarMessage");
    }

    /// <summary>Reserve a strip of the given height (physical pixels) at the top of the primary screen.
    /// Returns the rectangle Windows actually gave us.</summary>
    public RECT Reserve(int screenWidth, int height)
    {
        var data = NewData();
        if (!_registered)
        {
            data.uCallbackMessage = CallbackMessage;
            SHAppBarMessage(ABM_NEW, ref data);
            _registered = true;
        }

        data.uEdge = ABE_TOP;
        data.rc = new RECT { Left = 0, Top = 0, Right = screenWidth, Bottom = height };
        SHAppBarMessage(ABM_QUERYPOS, ref data);   // Windows may move us below another top bar
        data.rc.Bottom = data.rc.Top + height;
        SHAppBarMessage(ABM_SETPOS, ref data);
        return data.rc;
    }

    public void Release()
    {
        if (!_registered) return;
        var data = NewData();
        SHAppBarMessage(ABM_REMOVE, ref data);
        _registered = false;
    }

    private APPBARDATA NewData() => new() { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = _hwnd };

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uCallbackMessage;
        public int uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(int msg, ref APPBARDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
}

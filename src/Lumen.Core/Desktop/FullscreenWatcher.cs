using System.Runtime.InteropServices;
using System.Text;

namespace Lumen.Core.Desktop;

/// <summary>
/// Tells the dock when a fullscreen app (game, video, presentation) is in front
/// on the main screen, so the dock can get out of the way.
///
/// Event-driven: Windows calls us only when the foreground window changes.
/// No polling, no timers.
/// </summary>
public sealed class FullscreenWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private readonly WinEventProc _callback; // kept in a field so the GC never frees it while Windows still uses it
    private IntPtr _hook;

    /// <summary>true = a fullscreen app is in front, false = normal desktop.</summary>
    public event Action<bool>? FullscreenChanged;

    public bool IsFullscreen { get; private set; }

    public FullscreenWatcher()
    {
        _callback = OnForegroundChanged;
        // Lumen's own windows are included on purpose: when a game closes and focus comes
        // back to a Lumen window, that is exactly when the dock must reappear.
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _callback, 0, 0,
            WINEVENT_OUTOFCONTEXT);
    }

    private void OnForegroundChanged(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        bool fullscreen = IsFullscreenOnPrimary(hwnd);
        if (fullscreen == IsFullscreen) return;
        IsFullscreen = fullscreen;
        FullscreenChanged?.Invoke(fullscreen);
    }

    private static bool IsFullscreenOnPrimary(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;

        // The desktop and taskbar cover the whole screen too, but they are not "fullscreen apps".
        var cls = new StringBuilder(64);
        GetClassName(hwnd, cls, cls.Capacity);
        var name = cls.ToString();
        if (name is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;

        // A maximized window is not a fullscreen app, even when the taskbar is hidden and it
        // covers the whole screen (games and videos in fullscreen are never "maximized").
        if (IsZoomed(hwnd)) return false;

        if (!GetWindowRect(hwnd, out var r)) return false;
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        if ((info.Flags & MONITORINFOF_PRIMARY) == 0) return false; // the dock lives on the main screen

        var m = info.Monitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }

    // ---------------- Win32 ----------------

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int MONITORINFOF_PRIMARY = 1;

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint tid, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
}

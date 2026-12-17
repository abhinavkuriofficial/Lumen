using System.IO;
using System.Runtime.InteropServices;
using Lumen.Core.Settings;

namespace Lumen.Core.Desktop;

/// <summary>
/// Takes the Windows taskbar off the screen while the Dock is on, so the two never show together,
/// and puts it back exactly as it was afterwards.
///
/// Two steps: Windows' own auto-hide (so apps get the whole screen), and the taskbar window is
/// hidden, so it no longer slides up when the mouse touches the bottom edge (that edge belongs to
/// the Dock now). The Windows key still opens Start. If Windows shows the taskbar again (for
/// example after Explorer restarts), Lumen hides it again: Windows tells us, nothing is polled.
///
/// If Lumen ever closes without cleaning up (power cut, killed), a small note in %APPDATA%\Lumen
/// remembers the old state, and the next Lumen start puts it back.
/// </summary>
public static class Taskbar
{
    private const int ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    private const int ABS_AUTOHIDE = 1;

    private static string NotePath => Path.Combine(SettingsStore.Folder, "taskbar-restore.txt");

    /// <summary>True while Lumen has the taskbar hidden.</summary>
    public static bool HiddenByLumen => File.Exists(NotePath);

    private static bool _windowsHidden;
    private static IntPtr _showHook;
    private static WinEventProc? _showProc;

    /// <summary>Hide the taskbar (auto-hide on, and its window off the screen).</summary>
    public static void Hide()
    {
        SetAutoHide();
        HideWindows();
    }

    /// <summary>Call when Explorer restarts (the "TaskbarCreated" message): the new taskbar is hidden again.</summary>
    public static void HideAgainIfNeeded()
    {
        if (!_windowsHidden) return;
        _windowsHidden = false;
        StopWatching();
        Hide();
    }

    private static void HideWindows()
    {
        if (!_windowsHidden)
        {
            _windowsHidden = true;
            AppDomain.CurrentDomain.ProcessExit += OnExit;
            // If Windows shows the taskbar again, hide it again (Windows calls us; only Explorer's windows).
            GetWindowThreadProcessId(FindWindow("Shell_TrayWnd", null), out uint explorer);
            if (explorer != 0)
            {
                _showProc = OnShown;
                _showHook = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, _showProc, explorer, 0, 0);
            }
        }
        HideTrays();
        // Explorer finishes switching to auto-hide a moment later and can show the taskbar once more
        // while doing it: hide again shortly after (two one-off checks, not a loop).
        foreach (var ms in new[] { 400, 1500 })
            _ = Task.Delay(ms).ContinueWith(_ => { if (_windowsHidden) HideTrays(); });
    }

    private static void HideTrays()
    {
        foreach (var tray in TrayWindows())
            if (IsWindowVisible(tray)) ShowWindow(tray, SW_HIDE);
    }

    private static void OnShown(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!_windowsHidden || idObject != 0 || hwnd == IntPtr.Zero) return;
        if (IsTray(hwnd)) ShowWindow(hwnd, SW_HIDE);
    }

    private static void ShowWindows()
    {
        StopWatching();
        foreach (var tray in TrayWindows()) ShowWindow(tray, SW_SHOWNA);
        if (_windowsHidden) AppDomain.CurrentDomain.ProcessExit -= OnExit;
        _windowsHidden = false;
    }

    private static void StopWatching()
    {
        if (_showHook != IntPtr.Zero) UnhookWinEvent(_showHook);
        _showHook = IntPtr.Zero;
    }

    private static void OnExit(object? sender, EventArgs e) => Restore();

    private static bool IsTray(IntPtr hwnd)
    {
        var cls = new System.Text.StringBuilder(64);
        GetClassName(hwnd, cls, cls.Capacity);
        return cls.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    /// <summary>The main taskbar and the ones on other screens.</summary>
    private static List<IntPtr> TrayWindows()
    {
        var list = new List<IntPtr>();
        var main = FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) list.Add(main);
        IntPtr next = IntPtr.Zero;
        while ((next = FindWindowEx(IntPtr.Zero, next, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) list.Add(next);
        return list;
    }

    private static void SetAutoHide()
    {
        if (HiddenByLumen) { Set(Get() | ABS_AUTOHIDE); return; }
        int state = Get();
        if ((state & ABS_AUTOHIDE) != 0) return; // the user's own choice: leave it, and never undo it
        try
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            File.WriteAllText(NotePath, state.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // without the note it could not be undone after a crash: better not to change it
        }
        Set(state | ABS_AUTOHIDE);
    }

    /// <summary>Put the taskbar back the way it was before Lumen hid it (only if Lumen hid it).</summary>
    public static void Restore()
    {
        ShowWindows(); // harmless if the taskbar is already showing (e.g. after a crash and restart)
        if (!HiddenByLumen) return;
        int state = Get() & ~ABS_AUTOHIDE;
        try
        {
            if (int.TryParse(File.ReadAllText(NotePath), out var saved)) state = saved & ~ABS_AUTOHIDE;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Set(state);
        try { File.Delete(NotePath); } catch { }
    }

    private static int Get()
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = FindWindow("Shell_TrayWnd", null) };
        return (int)SHAppBarMessage(ABM_GETSTATE, ref data);
    }

    private static void Set(int state)
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = FindWindow("Shell_TrayWnd", null), lParam = (IntPtr)state };
        SHAppBarMessage(ABM_SETSTATE, ref data);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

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

    private const int SW_HIDE = 0, SW_SHOWNA = 8;
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(int msg, ref APPBARDATA data);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
}

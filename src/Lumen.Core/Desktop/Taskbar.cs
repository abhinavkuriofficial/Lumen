using System.IO;
using System.Runtime.InteropServices;
using Lumen.Core.Settings;

namespace Lumen.Core.Desktop;

/// <summary>
/// Puts the Windows taskbar on "automatically hide" while the Dock is on, so the two are not on
/// screen together, and puts it back exactly as it was afterwards.
///
/// It uses Windows' own auto-hide (the same switch as in taskbar settings), never removes the
/// taskbar: Start, the clock and tray icons still slide up when the mouse touches the bottom edge,
/// and the Windows key still opens Start.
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

    /// <summary>Hide (auto-hide) the taskbar. Does nothing if the user already has it on auto-hide.</summary>
    public static void Hide()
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

    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(int msg, ref APPBARDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
}

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace Lumen.Dock;

/// <summary>One open app: its windows (front-most first) and how the dock knows it.</summary>
internal sealed record RunningApp(string Key, string Name, IReadOnlyList<IntPtr> Windows);

/// <summary>
/// Which apps have windows open, the same list the Windows taskbar shows.
///
/// Event-driven: Windows tells us when a window appears, disappears or comes to the front
/// (SetWinEventHook, outside the other apps). A burst of events is gathered into one quick
/// look at the open windows 150 ms later. Nothing runs while no windows change.
/// Apps are only looked at (name, icon); nothing is injected or changed.
/// </summary>
internal sealed class RunningApps : IDisposable
{
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly List<IntPtr> _hooks = new();
    private readonly WinEventProc _proc;
    private readonly Dictionary<uint, string?> _pathByPid = new();
    private string _signature = "";

    public IReadOnlyList<RunningApp> Apps { get; private set; } = Array.Empty<RunningApp>();
    public IntPtr Foreground { get; private set; }

    /// <summary>Raised when the list of open apps (or the app in front) changes.</summary>
    public event Action? Changed;

    public RunningApps()
    {
        _proc = OnEvent;
        _settle.Tick += (_, _) => { _settle.Stop(); Scan(); };
        foreach (var (from, to) in new[]
        {
            (EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND),
            (EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND),
            (EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE),          // destroy, show, hide
            (EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED),
        })
        {
            var h = SetWinEventHook(from, to, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            if (h != IntPtr.Zero) _hooks.Add(h);
        }
        Scan();
    }

    private void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;   // only whole windows
        // only top-level windows (a destroyed one can no longer be asked, so let those through)
        if (evt != EVENT_SYSTEM_FOREGROUND && evt != EVENT_OBJECT_DESTROY && GetAncestor(hwnd, GA_ROOT) != hwnd) return;
        if (!_settle.IsEnabled) _settle.Start();
    }

    /// <summary>Look at every top-level window once, in front-to-back order.</summary>
    public void Scan()
    {
        var groups = new Dictionary<string, (string Name, List<IntPtr> Windows)>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        uint me = (uint)Environment.ProcessId;

        EnumWindows((hwnd, _) =>
        {
            if (!IsTaskbarWindow(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == me) return true;
            var (key, name) = Identify(hwnd, pid);
            if (key is null) return true;
            if (!groups.TryGetValue(key, out var g))
            {
                groups[key] = g = (name, new List<IntPtr>());
                order.Add(key);
            }
            g.Windows.Add(hwnd);
            return true;
        }, IntPtr.Zero);

        // Keep apps in the order they were first opened, so icons do not jump around.
        var previous = Apps.Select(a => a.Key).ToList();
        var sorted = order.OrderBy(k => { int i = previous.FindIndex(p => string.Equals(p, k, StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; }).ToList();
        Apps = sorted.Select(k => new RunningApp(k, groups[k].Name, groups[k].Windows)).ToList();
        Foreground = GetForegroundWindow();

        var signature = string.Join("|", Apps.Select(a => a.Key + ":" + a.Windows.Count)) + "#" + Foreground;
        if (signature == _signature) return;
        _signature = signature;
        if (_pathByPid.Count > 200) _pathByPid.Clear();
        Changed?.Invoke();
    }

    /// <summary>The window the taskbar would show a button for.</summary>
    private static bool IsTaskbarWindow(IntPtr hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        bool appWindow = (ex & WS_EX_APPWINDOW) != 0;
        if (!appWindow && ((ex & WS_EX_TOOLWINDOW) != 0 || (ex & WS_EX_NOACTIVATE) != 0)) return false;
        if (!appWindow && GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) return false;
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        if (GetWindowTextLength(hwnd) == 0) return false;
        var cls = new StringBuilder(64);
        GetClassName(hwnd, cls, cls.Capacity);
        return cls.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    /// <summary>
    /// What app a window belongs to: its .exe, or for Store apps (hosted by ApplicationFrameHost)
    /// their app id, written the way the dock pins them: shell:AppsFolder\id.
    /// </summary>
    private (string? Key, string Name) Identify(IntPtr hwnd, uint pid)
    {
        if (!_pathByPid.TryGetValue(pid, out var path))
            _pathByPid[pid] = path = ImagePath(pid);
        if (path is null) return (null, "");

        if (path.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            var id = AppUserModelId(hwnd);
            var title = WindowTitle(hwnd);
            return id is null ? (null, "") : (AppsFolderPrefix + id, title);
        }
        return (path, FriendlyName(path));
    }

    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    private static string FriendlyName(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var name = !string.IsNullOrWhiteSpace(info.FileDescription) ? info.FileDescription.Trim() : Path.GetFileNameWithoutExtension(path);
            return name.Length > 40 ? name[..40] : name;
        }
        catch { return Path.GetFileNameWithoutExtension(path); }
    }

    private static string WindowTitle(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string? ImagePath(uint pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null; // e.g. an app running as administrator
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    /// <summary>The Store app id Windows keeps on a window (the same one the taskbar groups by).</summary>
    private static string? AppUserModelId(IntPtr hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store is null) return null;
        try
        {
            var key = new PropertyKey { Fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = 5 };
            var value = new PropVariant();
            if (store.GetValue(ref key, out value) != 0) return null;
            try
            {
                if (value.Type != VT_LPWSTR || value.Pointer == IntPtr.Zero) return null;
                var id = Marshal.PtrToStringUni(value.Pointer);
                return string.IsNullOrWhiteSpace(id) || id.Length > 300 ? null : id;
            }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    // ================= actions =================

    /// <summary>
    /// What a click on an open app does, like the taskbar: bring it to the front, or if it is
    /// already in front, minimize it. Several windows: the next one comes to the front.
    /// </summary>
    public void Activate(RunningApp app)
    {
        if (app.Windows.Count == 0) return;
        var front = app.Windows.FirstOrDefault(w => w == Foreground);
        IntPtr target;
        if (front != IntPtr.Zero && !IsIconic(front))
        {
            if (app.Windows.Count == 1) { ShowWindow(front, SW_MINIMIZE); return; }
            target = app.Windows[^1]; // cycle: the one furthest back comes forward
        }
        else
        {
            target = app.Windows[0];
        }
        if (IsIconic(target)) ShowWindow(target, SW_RESTORE);
        SetForegroundWindow(target);
    }

    public void Dispose()
    {
        _settle.Stop();
        foreach (var h in _hooks) UnhookWinEvent(h);
        _hooks.Clear();
    }

    // ================= Win32 =================

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_SYSTEM_MINIMIZESTART = 0x0016, EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_HIDE = 0x8003, EVENT_OBJECT_CLOAKED = 0x8017, EVENT_OBJECT_UNCLOAKED = 0x8018;
    private const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
    private const uint GW_OWNER = 4, GA_ROOT = 2;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int SW_MINIMIZE = 6, SW_RESTORE = 9;
    private const ushort VT_LPWSTR = 31;

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Fmtid; public uint Pid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        public ushort Reserved1, Reserved2, Reserved3;
        public IntPtr Pointer;
        public IntPtr Extra;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
}

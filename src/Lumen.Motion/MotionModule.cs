using System.Diagnostics;
using System.Runtime.InteropServices;
using Lumen.Core.Desktop;
using Lumen.Core.Diagnostics;
using Lumen.Core.Modules;

namespace Lumen.Motion;

/// <summary>
/// Lumen.Motion. Windows fly into the dock when you minimize them, and come back out.
///
/// Event-driven: Windows tells us when a window starts or ends minimizing
/// (SetWinEventHook). Nothing runs between those moments. No DLL injection:
/// other apps are only watched and drawn as thumbnails.
/// While the module is off, none of this exists in memory.
/// </summary>
public sealed class MotionModule : ILumenModule
{
    private ThumbnailAnimator? _animator;
    private WinEventProc? _callback; // kept in a field so the GC never frees it while Windows still uses it
    private IntPtr _hook;
    private bool _weTurnedOffWindowsAnimation;
    private MotionSettings? _settings;

    // A window we moved out of sight for a moment while it grows back in. Always put back.
    private (IntPtr Hwnd, int X, int Y)? _parked;

    public string Id => "motion";
    public string DisplayName => "Motion";
    public string Description => "Windows glide into the dock and back.";
    public bool IsLoaded { get; private set; }

    public MotionSettings Settings => _settings ??= MotionSettings.Load();

    public void Load()
    {
        if (IsLoaded) return;
        _animator = new ThumbnailAnimator();
        _animator.WarmUp();
        _callback = OnWinEvent;
        _hook = SetWinEventHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _callback, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        Effects.Changed += ApplyWindowsAnimation;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        IsLoaded = true;
        ApplyWindowsAnimation();
    }

    public void Unload()
    {
        if (!IsLoaded) return;
        Effects.Changed -= ApplyWindowsAnimation;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
        _animator?.Dispose(); // also puts back a window that is mid-animation
        _animator = null;
        UnparkWindow();
        RestoreWindowsAnimation();
        IsLoaded = false;
    }

    /// <summary>Save the options. They are read fresh on every animation.</summary>
    public void ApplySettings() => Settings.Save();

    private static bool Animating => Effects.AnimationsOn;

    /// <summary>Lumen animates (Windows' own off), unless Lite effects / Windows "reduce motion" is on.</summary>
    private void ApplyWindowsAnimation()
    {
#if DEBUG
        // Developer testing only: leave Windows' own animation setting untouched.
        if (Environment.GetEnvironmentVariable("LUMEN_KEEP_WINDOWS_ANIMATION") == "1") return;
#endif
        if (Animating)
        {
            if (!_weTurnedOffWindowsAnimation && SystemAnimation.IsOn)
            {
                SystemAnimation.Set(false);
                _weTurnedOffWindowsAnimation = true;
            }
        }
        else
        {
            RestoreWindowsAnimation();
        }
    }

    private void RestoreWindowsAnimation()
    {
        if (!_weTurnedOffWindowsAnimation) return;
        SystemAnimation.Set(true);
        _weTurnedOffWindowsAnimation = false;
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        UnparkWindow();
        RestoreWindowsAnimation();
    }

    // ================= events =================

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || _animator is null || !Animating || !IsAppWindow(hwnd)) return;
        try
        {
            if (evt == EVENT_SYSTEM_MINIMIZESTART) AnimateMinimize(hwnd);
            else if (evt == EVENT_SYSTEM_MINIMIZEEND && Settings.AnimateRestore) AnimateRestore(hwnd);
        }
        catch (Exception)
        {
            // An animation must never break the desktop: on any problem just skip it.
            _animator?.Finish();
            UnparkWindow();
        }
    }

    private void AnimateMinimize(IntPtr hwnd)
    {
        var from = NormalRect(hwnd, out bool maximized);
        if (from.IsEmpty || (!maximized && SkipForFullscreen(from)) || (maximized && SkipForGame())) return;
        var plan = Plan(hwnd, from, goingAway: true);
        _animator!.Play(hwnd, from, plan.Spot, 1, plan.EndOpacity, plan.DurationMs, plan.Ease, plan.Arc);
    }

    private void AnimateRestore(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var r)) return;
        var to = new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        if (to.IsEmpty || (IsZoomed(hwnd) ? SkipForGame() : SkipForFullscreen(to))) return;

        // First thing: move the real window out of sight while its picture grows back into place,
        // so it never flashes at full size before the animation. Put back the moment it ends.
        UnparkWindow();
        int hideX = GetSystemMetrics(SM_XVIRTUALSCREEN) + GetSystemMetrics(SM_CXVIRTUALSCREEN) + 200;
        _parked = (hwnd, r.Left, r.Top);
        SetWindowPos(hwnd, IntPtr.Zero, hideX, r.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_NOREDRAW);

        var plan = Plan(hwnd, to, goingAway: false);

        _animator!.Play(hwnd, plan.Spot, to, plan.EndOpacity, 1, plan.DurationMs, plan.Ease, plan.Arc, done: UnparkWindow);
    }

    /// <summary>
    /// Try the current options on one of Lumen's own windows: it goes away and comes back,
    /// without really minimizing. The real window is hidden (cloaked) meanwhile.
    /// </summary>
    public void Preview(IntPtr ownWindow)
    {
        if (_animator is null || !GetWindowRect(ownWindow, out var r)) return;
        var rect = new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        var away = Plan(ownWindow, rect, goingAway: true);
        var back = Plan(ownWindow, rect, goingAway: false);

        SetCloak(ownWindow, true);
        _animator.Play(ownWindow, rect, away.Spot, 1, away.EndOpacity, away.DurationMs, away.Ease, away.Arc, done: () =>
        {
            // short pause "in the dock", then come back
            var pause = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            pause.Tick += (_, _) =>
            {
                pause.Stop();
                if (_animator is null) { SetCloak(ownWindow, false); return; }
                _animator.Play(ownWindow, back.Spot, rect, back.EndOpacity, 1, back.DurationMs, back.Ease, back.Arc,
                    done: () => SetCloak(ownWindow, false));
            };
            pause.Start();
        });
    }

    /// <summary>What one animation looks like for the chosen style and feel.</summary>
    private (ScreenRect Spot, double EndOpacity, int DurationMs, Ease Ease, double Arc) Plan(IntPtr hwnd, ScreenRect window, bool goingAway)
    {
        var s = Settings;
        int ms = s.DurationMs;
        double fade = s.FadeWhileMoving ? 0 : 1;

        // Feel: how speed changes. Every feel starts moving on the very first frame (no slow
        // start, which looked like a delay before the animation) and lands softly.
        Ease ease = s.Feel switch
        {
            MotionFeel.Bouncy => goingAway ? Ease.Out : Ease.BackOut,
            _ => Ease.Out,
        };

        switch (s.Style)
        {
            case MotionStyle.Fade:
                return (Scaled(window, 0.9), 0, (int)(ms * 0.8), ease, 0);
            case MotionStyle.Zoom:
                return (Scaled(window, 0.3), 0, ms, ease, 0);
            case MotionStyle.Slide:
            {
                var m = MonitorFor(window);
                double drop = m.Bottom - window.Y + 40; // fully below the screen
                return (window with { Y = window.Y + drop }, fade, ms, ease, 0);
            }
            case MotionStyle.Swoop:
            {
                var icon = DockTarget(hwnd, window);
                return (icon, fade, (int)(ms * 1.1), ease, window.Height * 0.18);
            }
            default:
                return (DockTarget(hwnd, window), fade, ms, ease, 0);
        }
    }

    private bool SkipForFullscreen(ScreenRect r) =>
        Settings.PauseInFullscreen && (Lumen.Core.Desktop.GameMode.IsActive || IsFullscreen(r));

    /// <summary>Maximized windows always animate (they can fill the screen when the taskbar is hidden).</summary>
    private bool SkipForGame() => Settings.PauseInFullscreen && Lumen.Core.Desktop.GameMode.IsActive;

    private static void SetCloak(IntPtr hwnd, bool cloak)
    {
        int value = cloak ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int));
    }
    private void UnparkWindow()
    {
        if (_parked is not { } p) return;
        _parked = null;
        SetWindowPos(p.Hwnd, IntPtr.Zero, p.X, p.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    // ================= where to =================

    /// <summary>The app's own dock icon, or a small spot at the bottom middle of its screen.</summary>
    private static ScreenRect DockTarget(IntPtr hwnd, ScreenRect window)
    {
        var exe = ExePath(hwnd);
        if (exe is not null && MotionTargets.FindDockIcon?.Invoke(exe) is { } icon)
            return new ScreenRect(icon.X, icon.Y, icon.Width, icon.Height);

        var m = MonitorFor(window);
        double size = 48 * GetDpiForWindow(hwnd) / 96.0;
        return new ScreenRect(m.Left + (m.Right - m.Left - size) / 2, m.Bottom - size * 1.5, size, size);
    }

    private static ScreenRect Scaled(ScreenRect r, double scale)
    {
        double w = r.Width * scale, h = r.Height * scale;
        return new ScreenRect(r.CenterX - w / 2, r.CenterY - h / 2, w, h);
    }

    /// <summary>Where the window was before minimizing (its "restored" or maximized size), in screen pixels.</summary>
    private static ScreenRect NormalRect(IntPtr hwnd, out bool maximized)
    {
        maximized = false;
        var wp = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        if (!GetWindowPlacement(hwnd, ref wp)) return default;
        var r = wp.NormalPosition;

        // Placement is measured from the work area (screen minus taskbar); convert to screen pixels.
        var info = MonitorInfoFor(MonitorFromRect(ref r, MONITOR_DEFAULTTONEAREST));
        int dx = info.Work.Left - info.Monitor.Left, dy = info.Work.Top - info.Monitor.Top;
        if ((GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) dx = dy = 0;

        if ((wp.Flags & WPF_RESTORETOMAXIMIZED) != 0)
        {
            maximized = true;
            var w = info.Work;
            return new ScreenRect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top);
        }
        return new ScreenRect(r.Left + dx, r.Top + dy, r.Right - r.Left, r.Bottom - r.Top);
    }

    private static NativeRect MonitorFor(ScreenRect r)
    {
        var nr = new NativeRect { Left = (int)r.X, Top = (int)r.Y, Right = (int)(r.X + r.Width), Bottom = (int)(r.Y + r.Height) };
        return MonitorInfoFor(MonitorFromRect(ref nr, MONITOR_DEFAULTTONEAREST)).Monitor;
    }

    /// <summary>A game or video covering the whole screen: no animation (Game Mode).</summary>
    private static bool IsFullscreen(ScreenRect r)
    {
        var m = MonitorFor(r);
        return r.X <= m.Left && r.Y <= m.Top && r.X + r.Width >= m.Right && r.Y + r.Height >= m.Bottom;
    }

    /// <summary>Only normal app windows (with a title bar or in the taskbar), not menus or tooltips.</summary>
    private static bool IsAppWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || GetAncestor(hwnd, GA_ROOT) != hwnd) return false;
        long ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        if ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0) return false;
        long style = GetWindowLong(hwnd, GWL_STYLE);
        return (style & WS_CAPTION) == WS_CAPTION || (ex & WS_EX_APPWINDOW) != 0;
    }

    private static string? ExePath(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return null;
        // "Limited" access only asks for the app's file name, nothing else.
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == IntPtr.Zero) return null; // e.g. an app running as administrator: use the fallback spot
        try
        {
            var path = new System.Text.StringBuilder(1024);
            int size = path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static MonitorInfo MonitorInfoFor(IntPtr monitor)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        return info;
    }

    // ---------------- Win32 ----------------

    private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    private const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const long WS_CAPTION = 0x00C00000;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_EX_APPWINDOW = 0x00040000;
    private const uint GA_ROOT = 2;
    private const int WPF_RESTORETOMAXIMIZED = 0x0002;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const uint SWP_NOREDRAW = 0x0008;

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public int Length;
        public int Flags;
        public int ShowCmd;
        public NativePoint MinPosition;
        public NativePoint MaxPosition;
        public NativeRect NormalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern bool GetWindowPlacement(IntPtr hwnd, ref WindowPlacement placement);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern long GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int DWMWA_CLOAK = 13;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, System.Text.StringBuilder path, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

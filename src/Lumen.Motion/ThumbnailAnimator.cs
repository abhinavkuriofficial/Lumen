using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lumen.Motion;

/// <summary>A rectangle on screen in physical pixels.</summary>
internal readonly record struct ScreenRect(double X, double Y, double Width, double Height)
{
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;
    public bool IsEmpty => Width < 1 || Height < 1;
}

/// <summary>How the speed changes during an animation.</summary>
internal enum Ease
{
    /// <summary>Gentle start and end.</summary>
    InOut,
    /// <summary>Quick start, soft landing.</summary>
    Out,
    /// <summary>Soft start, quick finish (good for things going away).</summary>
    In,
    /// <summary>Pulls back a little first, then goes (playful "wind up").</summary>
    BackIn,
    /// <summary>Goes a little past the end and settles back (playful bounce).</summary>
    BackOut,
}

/// <summary>
/// Plays one window animation.
///
/// How: Windows (DWM) can draw a live "thumbnail" of any window inside one of our windows,
/// on the graphics card. We show a see-through, click-through window on top, ask DWM to
/// draw the app's thumbnail in it, and move/scale that thumbnail for a few hundred ms.
/// No screenshots are taken and the other app is never touched.
///
/// Timing: frames are driven by DwmFlush on a small background thread, so each frame lands exactly
/// on the screen's refresh (60, 120 or 144 Hz) and the first frame shows at once, with no wait for
/// WPF's render loop to wake up. Cost: that thread only exists while an animation plays.
/// </summary>
internal sealed class ThumbnailAnimator : IDisposable
{
    private HwndSource? _host;
    private IntPtr _thumb;

    private ScreenRect _from, _to, _bounds;
    private double _fromOpacity, _toOpacity;
    private Ease _ease;
    private double _arc; // how high (pixels) the path curves up in the middle; 0 = straight line
    private long _startTicks;
    private int _durationMs;
    private Action? _done;
    private bool _running;
    private int _generation;            // bumps on every Play/Finish, so an old frame thread stops
    private readonly object _gate = new();
    private System.Windows.Threading.Dispatcher? _ui;

    public bool IsRunning => _running;

    /// <summary>Make the overlay window ahead of time, so the first animation starts instantly.</summary>
    public void WarmUp() => EnsureHost();

    /// <summary>
    /// Animate a picture of <paramref name="source"/> from one rectangle to another.
    /// <paramref name="done"/> runs when it ends (also if it could not start).
    /// </summary>
    public void Play(IntPtr source, ScreenRect from, ScreenRect to, double fromOpacity, double toOpacity,
        int durationMs, Ease ease, double arc = 0, Action? done = null)
    {
        Finish(); // only one at a time: a new animation ends the old one right away

        _from = from;
        _to = to;
        _fromOpacity = fromOpacity;
        _toOpacity = toOpacity;
        _ease = ease;
        _arc = Math.Max(0, arc);
        _durationMs = Math.Max(1, durationMs);
        _done = done;

        // The overlay only covers the area the animation passes through.
        // (a bouncy ease can go about 10% past the end, and the arc lifts the path, so leave room for both)
        double slack = Math.Max(from.Width, to.Width) * 0.12;
        double left = Math.Min(from.X, to.X) - slack, top = Math.Min(from.Y, to.Y) - _arc - slack;
        double right = Math.Max(from.X + from.Width, to.X + to.Width) + slack;
        double bottom = Math.Max(from.Y + from.Height, to.Y + to.Height) + slack;
        _bounds = new ScreenRect(Math.Floor(left), Math.Floor(top), Math.Ceiling(right - left), Math.Ceiling(bottom - top));

        var host = EnsureHost();
        if (DwmRegisterThumbnail(host.Handle, source, out _thumb) != 0)
        {
            _thumb = IntPtr.Zero;
            _done = null;
            done?.Invoke();
            return;
        }

        Draw(0);
        SetWindowPos(host.Handle, HWND_TOPMOST, (int)_bounds.X, (int)_bounds.Y, (int)_bounds.Width, (int)_bounds.Height,
            SWP_NOACTIVATE | SWP_SHOWWINDOW);

        _ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        _startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        _running = true;
        int generation = ++_generation;
        var thread = new Thread(() => FrameLoop(generation)) { IsBackground = true, Name = "Lumen Motion frames", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    /// <summary>One frame per screen refresh until the animation ends, then hand back to the UI thread.</summary>
    private void FrameLoop(int generation)
    {
        try
        {
            while (true)
            {
                double t;
                lock (_gate)
                {
                    if (generation != _generation || !_running) return;
                    double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - _startTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    t = Math.Clamp(elapsedMs / _durationMs, 0, 1);
                    Draw(t);
                }
                if (t >= 1) break;
                if (DwmFlush() != 0) Thread.Sleep(8); // composition off: fall back to a short sleep
            }
        }
        catch
        {
            // fall through and finish on the UI thread
        }
        _ui?.BeginInvoke(() => { if (generation == _generation) Finish(); });
    }

    /// <summary>Draw the thumbnail at progress t (0 to 1).</summary>
    private void Draw(double t)
    {
        if (_thumb == IntPtr.Zero) return;

        double move = Curve(_ease, t);

        // Keep the window's shape: both sides scale by the same amount. The bigger of the two
        // rectangles is the real window; the small one (dock icon) only sets how wide it gets.
        var window = _from.Width >= _to.Width ? _from : _to;
        double startScale = _from.Width / Math.Max(1, window.Width);
        double endScale = _to.Width / Math.Max(1, window.Width);
        double scale = Math.Max(0.01, startScale + (endScale - startScale) * move);
        double width = window.Width * scale, height = window.Height * scale;
        double cx = _from.CenterX + (_to.CenterX - _from.CenterX) * move;
        double cy = _from.CenterY + (_to.CenterY - _from.CenterY) * move - _arc * Math.Sin(Math.PI * Math.Clamp(move, 0, 1));

        // Fading: going away fades during the last part, coming back fades in during the first part.
        double fade = _toOpacity < _fromOpacity ? Math.Clamp((t - 0.55) / 0.45, 0, 1) : Math.Clamp(t / 0.3, 0, 1);
        double opacity = _fromOpacity + (_toOpacity - _fromOpacity) * fade;

        var props = new DwmThumbnailProperties
        {
            Flags = DWM_TNP_RECTDESTINATION | DWM_TNP_OPACITY | DWM_TNP_VISIBLE,
            Destination = new NativeRect
            {
                Left = (int)Math.Round(cx - width / 2 - _bounds.X),
                Top = (int)Math.Round(cy - height / 2 - _bounds.Y),
                Right = (int)Math.Round(cx + width / 2 - _bounds.X),
                Bottom = (int)Math.Round(cy + height / 2 - _bounds.Y),
            },
            Opacity = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255),
            Visible = 1,
        };
        DwmUpdateThumbnailProperties(_thumb, ref props);
    }

    /// <summary>Progress 0..1 shaped by the ease (Back eases briefly go below 0 or above 1).</summary>
    private static double Curve(Ease ease, double t)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        return ease switch
        {
            Ease.Out => 1 - Math.Pow(1 - t, 4),
            Ease.In => t * t * t,
            Ease.BackIn => c3 * t * t * t - c1 * t * t,
            Ease.BackOut => 1 + c3 * Math.Pow(t - 1, 3) + c1 * Math.Pow(t - 1, 2),
            _ => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2,
        };
    }

    /// <summary>End the current animation now (if any) and hide the overlay.</summary>
    public void Finish()
    {
        Action? done;
        lock (_gate)
        {
            _generation++;
            _running = false;
            done = _done;
            _done = null;
        }

        // Put the real window back first (restore), let the screen show it, then remove the picture.
        // Doing it in this order leaves no empty frame between the two.
        if (done is not null)
        {
            done();
            DwmFlush();
        }

        lock (_gate)
        {
            if (_thumb != IntPtr.Zero)
            {
                DwmUnregisterThumbnail(_thumb);
                _thumb = IntPtr.Zero;
            }
        }
        if (_host is not null) ShowWindow(_host.Handle, SW_HIDE);
    }

    /// <summary>The see-through overlay window, made once and reused.</summary>
    private HwndSource EnsureHost()
    {
        if (_host is not null) return _host;
        var p = new HwndSourceParameters("Lumen Motion")
        {
            WindowStyle = WS_POPUP,
            // tool window: not in Alt+Tab or taskbar. transparent + layered: clicks go through.
            ExtendedWindowStyle = WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED,
            UsesPerPixelTransparency = true,
            Width = 1,
            Height = 1,
        };
        _host = new HwndSource(p);
        return _host;
    }

    public void Dispose()
    {
        Finish();
        _host?.Dispose();
        _host = null;
    }

    // ---------------- Win32 / DWM ----------------

    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_HIDE = 0;

    private const uint DWM_TNP_RECTDESTINATION = 0x1;
    private const uint DWM_TNP_OPACITY = 0x4;
    private const uint DWM_TNP_VISIBLE = 0x8;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DwmThumbnailProperties
    {
        public uint Flags;
        public NativeRect Destination;
        public NativeRect Source;
        public byte Opacity;
        public int Visible;
        public int SourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);

    [DllImport("dwmapi.dll")]
    private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);

    [DllImport("dwmapi.dll")]
    private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref DwmThumbnailProperties props);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
}

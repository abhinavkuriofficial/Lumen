using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lumen.Widgets;

/// <summary>
/// A small glass card that lives on the desktop, under every other window.
/// No taskbar button, never steals focus, drag it anywhere (unless positions are locked).
/// </summary>
internal sealed class WidgetWindow : Window
{
    private readonly WidgetPlacement _place;
    private readonly WidgetSettings _settings;
    private readonly Border _card;
    private readonly Border _sheen;

    public WidgetBody Body { get; }

    public WidgetWindow(WidgetBody body, WidgetPlacement place, WidgetSettings settings, Point defaultSpot)
    {
        Body = body;
        _place = place;
        _settings = settings;

        Title = "Lumen widget";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "Lumen.Font.Ui");
        SetResourceReference(ForegroundProperty, "Lumen.Brush.TextPrimary");

        // Glass card: tinted background + the theme's liquid-glass sheen and edge.
        _sheen = new Border { Child = body, Padding = new Thickness(18, 14, 18, 14) };
        _sheen.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.GlassFill");
        _card = new Border { Child = _sheen, BorderThickness = new Thickness(1), Margin = new Thickness(8) };
        _card.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.GlassEdge");
        Content = _card;

        var (x, y) = place.X is double px && place.Y is double py && OnScreen(px, py) ? (px, py) : (defaultSpot.X, defaultSpot.Y);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = x;
        Top = y;

        ApplyLook();
        Lumen.Core.Theming.ThemeEngine.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => Lumen.Core.Theming.ThemeEngine.ThemeChanged -= OnThemeChanged;
        MouseLeftButtonDown += OnDrag;
        SourceInitialized += (_, _) => MakeDesktopWindow();
    }

    /// <summary>Glass strength and corners from the settings.</summary>
    public void ApplyLook()
    {
        var radius = new CornerRadius(_settings.CornerRadius);
        _card.CornerRadius = radius;
        _sheen.CornerRadius = radius;
        var c = TryFindResource("Lumen.Color.Background") is Color bg ? bg : Color.FromRgb(11, 15, 26);
        c.A = (byte)Math.Round(_settings.GlassOpacity * 255);
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        _card.Background = brush;
        Cursor = _settings.LockPositions ? null : Cursors.SizeAll;
    }

    private void OnThemeChanged(Lumen.Core.Theming.ThemeDefinition _) => ApplyLook();

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (_settings.LockPositions || e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); } catch (InvalidOperationException) { return; }
        _place.X = Math.Round(Left);
        _place.Y = Math.Round(Top);
        _settings.Save();
    }

    /// <summary>A saved spot is only used if the widget would still be visible there (screens change).</summary>
    private static bool OnScreen(double x, double y) =>
        double.IsFinite(x) && double.IsFinite(y)
        && x >= SystemParameters.VirtualScreenLeft - 40
        && y >= SystemParameters.VirtualScreenTop - 20
        && x <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60
        && y <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;

    // ---------- keep it on the desktop, under other windows ----------

    private void MakeDesktopWindow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    // Whenever Windows wants to bring the widget forward, keep it at the bottom instead.
    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_WINDOWPOSCHANGING)
        {
            var pos = Marshal.PtrToStructure<WindowPos>(lParam);
            if ((pos.Flags & SWP_NOZORDER) == 0)
            {
                pos.InsertAfter = HWND_BOTTOM;
                Marshal.StructureToPtr(pos, lParam, false);
            }
        }
        return IntPtr.Zero;
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_BOTTOM = new(1);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr Hwnd;
        public IntPtr InsertAfter;
        public int X, Y, Cx, Cy;
        public uint Flags;
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

/// <summary>What a widget shows. Each one guards itself: an error hides that widget only.</summary>
internal abstract class WidgetBody : ContentControl
{
    /// <summary>Redraw now (after a settings change, wake from sleep, clock change).</summary>
    public abstract void Refresh();

    /// <summary>Stop timers while hidden (Game Mode) so a hidden widget costs nothing.</summary>
    public virtual void Pause() { }

    public virtual void Resume() => Refresh();

    /// <summary>Raised when this widget hits an error, so only this widget is closed.</summary>
    public event Action<Exception>? Failed;

    /// <summary>Timers and Windows events go through here: an error never reaches the rest of Lumen.</summary>
    protected void Safe(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            try { Pause(); } catch { }
            Failed?.Invoke(ex);
        }
    }

    protected static TextBlock Text(string resourceStyle, double size = 0, double opacity = 1)
    {
        var t = new TextBlock { Opacity = opacity };
        t.SetResourceReference(StyleProperty, resourceStyle);
        if (size > 0) t.FontSize = size;
        return t;
    }
}

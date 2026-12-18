using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lumen.Core.Diagnostics;

namespace Lumen.Pill;

/// <summary>
/// The window the Pill lives in: a see-through strip at the top of the screen.
/// Only the Pill shape itself catches the mouse; the empty space around it lets clicks through.
/// The Pill smoothly grows and shrinks to fit whatever it shows.
/// </summary>
internal sealed class PillWindow : Window
{
    private const double StripWidth = 560, StripHeight = 230;

    private readonly PillSettings _s;
    private readonly Border _shell;
    private readonly ScaleTransform _scale = new(1, 1);
    private bool _shown;

    public event Action? PillEnter;
    public event Action? PillLeave;
    public event Action? PillClick;

    public bool IsMouseOnPill => _shell.IsMouseOver;

    public PillWindow(PillSettings settings)
    {
        _s = settings;
        Title = "Lumen Pill";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = StripWidth;
        Height = StripHeight;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "Lumen.Font.Ui");
        SetResourceReference(ForegroundProperty, "Lumen.Brush.TextPrimary");

        _shell = new Border
        {
            VerticalAlignment = VerticalAlignment.Top,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 6, 0, 0),
            RenderTransform = _scale,
            RenderTransformOrigin = new Point(0.5, 0),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            Opacity = 0,
        };
        _shell.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.GlassEdge");
        _shell.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35, Color = Colors.Black };
        _shell.MouseEnter += (_, _) => PillEnter?.Invoke();
        _shell.MouseLeave += (_, _) => PillLeave?.Invoke();
        _shell.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is not FrameworkElement { Tag: "button" }) PillClick?.Invoke(); };
        Content = new Grid { Children = { _shell } };

        Lumen.Core.Theming.ThemeEngine.ThemeChanged += OnThemeChanged;
        Closed += (_, _) =>
        {
            Lumen.Core.Theming.ThemeEngine.ThemeChanged -= OnThemeChanged;
            SystemParameters.StaticPropertyChanged -= OnScreenAreaChanged;
        };
        // The free screen area changed (e.g. the Bar took the top strip): move with it.
        SystemParameters.StaticPropertyChanged += OnScreenAreaChanged;
        SourceInitialized += (_, _) => MakeOverlay();
        ApplyLook();
    }

    private void OnThemeChanged(Lumen.Core.Theming.ThemeDefinition _) => ApplyLook();

    private void OnScreenAreaChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea)) Dispatcher.BeginInvoke(ApplyLook);
    }

    /// <summary>Position, size and solid/glass look from the settings.</summary>
    public void ApplyLook()
    {
        var area = SystemParameters.WorkArea;
        _shell.HorizontalAlignment = _s.Position switch
        {
            PillPosition.Left => HorizontalAlignment.Left,
            PillPosition.Right => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center,
        };
        Left = _s.Position switch
        {
            PillPosition.Left => area.Left + 16,
            PillPosition.Right => area.Right - StripWidth - 16,
            _ => area.Left + (area.Width - StripWidth) / 2,
        };
        Top = area.Top;
        _scale.CenterX = 0;
        _shell.RenderTransformOrigin = new Point(_s.Position switch { PillPosition.Left => 0, PillPosition.Right => 1, _ => 0.5 }, 0);

        var c = TryFindResource("Lumen.Color.Background") is Color bg ? bg : Color.FromRgb(11, 15, 26);
        c.A = _s.Style == PillStyle.Glass ? (byte)165 : (byte)240;
        var fill = new SolidColorBrush(c);
        fill.Freeze();
        _shell.Background = fill;
    }

    /// <summary>Show this content in the Pill. Grows or shrinks smoothly from the old size.</summary>
    public void Present(FrameworkElement view, bool expanded)
    {
        double fromW = _shell.ActualWidth, fromH = _shell.ActualHeight;
        bool wasVisible = _shown && _shell.Opacity > 0.5;

        _shell.BeginAnimation(WidthProperty, null);
        _shell.BeginAnimation(HeightProperty, null);
        _shell.Width = double.NaN;
        _shell.Height = double.NaN;
        _shell.Padding = expanded ? new Thickness(18, 16, 18, 14) : new Thickness(8, 6, 16, 6);
        _shell.Child = view;
        _shell.Measure(new Size(StripWidth, StripHeight));
        var to = _shell.DesiredSize;
        _shell.CornerRadius = new CornerRadius(expanded ? 26 : to.Height / 2);

        if (!_shown)
        {
            _shown = true;
            Show();
        }

        bool animate = Effects.AnimationsOn;
        var d = new Duration(TimeSpan.FromMilliseconds(animate ? 260 : 0));
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 };

        if (wasVisible && animate && fromW > 0)
        {
            // Morph from the old shape to the new one.
            _shell.BeginAnimation(WidthProperty, new DoubleAnimation(fromW, to.Width, d) { EasingFunction = ease });
            _shell.BeginAnimation(HeightProperty, new DoubleAnimation(fromH, to.Height, d) { EasingFunction = ease });
            view.Opacity = 0;
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(180))) { BeginTime = TimeSpan.FromMilliseconds(80) });
        }
        else if (!wasVisible)
        {
            // Appear: drop in from a smaller pill.
            _shell.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, d));
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(animate ? 0.6 : 1, 1, d) { EasingFunction = ease });
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(animate ? 0.6 : 1, 1, d) { EasingFunction = ease });
        }
    }

    /// <summary>Shrink away, then hide the window so an idle Pill costs nothing.</summary>
    public void Vanish()
    {
        if (!_shown) return;
        _shown = false;
        if (!Effects.AnimationsOn)
        {
            _shell.Opacity = 0;
            Hide();
            return;
        }
        var d = new Duration(TimeSpan.FromMilliseconds(200));
        var fade = new DoubleAnimation(_shell.Opacity, 0, d);
        fade.Completed += (_, _) => { if (!_shown) Hide(); };
        _shell.BeginAnimation(OpacityProperty, fade);
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.7, d));
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0.7, d));
    }

    // ---------- an overlay that never steals focus or shows in Alt+Tab ----------

    private void MakeOverlay()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    private const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}

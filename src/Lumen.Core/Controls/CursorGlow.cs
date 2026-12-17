using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lumen.Core.Controls;

/// <summary>
/// A soft light that sits under the mouse and glides after it while you hover a button or card.
///
/// Turn it on with c:CursorGlow.Enabled="True". The control's template needs an element
/// named PART_Glow (a Border on top of the background, below the content).
/// Runs only on mouse events over that control: nothing happens while the mouse is elsewhere.
/// </summary>
public static class CursorGlow
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(CursorGlow), new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);

    /// <summary>Light color; empty = the theme's accent. Primary (gradient) buttons use white.</summary>
    public static readonly DependencyProperty ColorProperty = DependencyProperty.RegisterAttached(
        "Color", typeof(Color?), typeof(CursorGlow), new PropertyMetadata(null));

    public static Color? GetColor(DependencyObject d) => (Color?)d.GetValue(ColorProperty);
    public static void SetColor(DependencyObject d, Color? value) => d.SetValue(ColorProperty, value);

    private static readonly Duration Follow = new(TimeSpan.FromMilliseconds(110));
    private static readonly Duration Fade = new(TimeSpan.FromMilliseconds(180));

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Control c) return;
        if ((bool)e.NewValue)
        {
            c.MouseEnter += OnEnter;
            c.MouseMove += OnMove;
            c.MouseLeave += OnLeave;
        }
        else
        {
            c.MouseEnter -= OnEnter;
            c.MouseMove -= OnMove;
            c.MouseLeave -= OnLeave;
        }
    }

    private static Border? Glow(Control c) => c.Template?.FindName("PART_Glow", c) as Border;

    private static void OnEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var c = (Control)sender;
        if (Glow(c) is not { } glow || !c.IsEnabled) return;

        // A fresh light each time, so it always has the current theme's color.
        var color = GetColor(c) ?? (c.TryFindResource("Lumen.Color.AccentPrimary") as Color? ?? Colors.White);
        var p = e.GetPosition(glow);
        double radius = Math.Clamp(Math.Max(glow.ActualWidth, glow.ActualHeight) * 0.45, 40, 120);
        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = p,
            GradientOrigin = p,
            RadiusX = radius,
            RadiusY = radius,
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, color.R, color.G, color.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, color.R, color.G, color.B), 0.55));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        glow.Background = brush;
        FadeTo(glow, 1);
    }

    private static void OnMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var c = (Control)sender;
        if (Glow(c) is not { Background: RadialGradientBrush brush } glow) return;
        var p = e.GetPosition(glow);
        if (!Lumen.Core.Diagnostics.Effects.AnimationsOn)
        {
            brush.Center = brush.GradientOrigin = p;
            return;
        }
        // Glide a little behind the mouse, which reads as a soft moving light.
        var move = new PointAnimation(p, Follow) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        brush.BeginAnimation(RadialGradientBrush.CenterProperty, move);
        brush.BeginAnimation(RadialGradientBrush.GradientOriginProperty, move);
    }

    private static void OnLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (Glow((Control)sender) is { } glow) FadeTo(glow, 0);
    }

    private static void FadeTo(UIElement glow, double to)
    {
        if (!Lumen.Core.Diagnostics.Effects.AnimationsOn)
        {
            glow.BeginAnimation(UIElement.OpacityProperty, null);
            glow.Opacity = to;
            return;
        }
        glow.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, Fade));
    }
}

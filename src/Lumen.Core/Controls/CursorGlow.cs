using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Lumen.Core.Controls;

/// <summary>
/// A soft light that sits under the mouse and glides after it while you hover a button or card.
///
/// Turn it on with c:CursorGlow.Enabled="True". The control's template needs an element
/// named PART_Glow (a Border on top of the background, below the content).
///
/// Smooth and steady: the light moves a fixed share of the way to the mouse on every screen frame
/// (the same feel at 60 Hz or 144 Hz), so it never jumps or restarts. Frames are only used while
/// the mouse is on a glowing control or a light is still fading out; then it stops completely.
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

    // How quickly the light catches up (higher = tighter). Per second, frame-rate independent.
    private const double FollowSpeed = 16, FadeInSpeed = 12, FadeOutSpeed = 8;

    /// <summary>One glowing control's light.</summary>
    private sealed class Light
    {
        public required Control Owner;
        public Border? Glow;
        public RadialGradientBrush? Brush;
        public Point Pos, Target;
        public double Opacity, TargetOpacity;
    }

    private static readonly DependencyProperty LightProperty = DependencyProperty.RegisterAttached(
        "Light", typeof(Light), typeof(CursorGlow));

    private static readonly HashSet<Light> Active = new();
    private static TimeSpan _lastFrame;
    private static bool _ticking;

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

    private static Light LightOf(Control c)
    {
        if (c.GetValue(LightProperty) is not Light light)
        {
            light = new Light { Owner = c };
            c.SetValue(LightProperty, light);
        }
        return light;
    }

    private static void OnEnter(object sender, MouseEventArgs e)
    {
        var c = (Control)sender;
        if (!c.IsEnabled || c.Template?.FindName("PART_Glow", c) is not Border glow) return;
        var light = LightOf(c);

        // Same brush every time (no flicker); its color follows the current theme.
        var color = GetColor(c) ?? (c.TryFindResource("Lumen.Color.AccentPrimary") as Color? ?? Colors.White);
        if (light.Glow != glow || light.Brush is null)
        {
            light.Glow = glow;
            light.Brush = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute };
            for (int i = 0; i < 3; i++) light.Brush.GradientStops.Add(new GradientStop());
            glow.Background = light.Brush;
        }
        var stops = light.Brush.GradientStops;
        stops[0].Color = Color.FromArgb(0x55, color.R, color.G, color.B); stops[0].Offset = 0;
        stops[1].Color = Color.FromArgb(0x1C, color.R, color.G, color.B); stops[1].Offset = 0.5;
        stops[2].Color = Color.FromArgb(0x00, color.R, color.G, color.B); stops[2].Offset = 1;
        light.Brush.RadiusX = light.Brush.RadiusY =
            Math.Clamp(Math.Max(glow.ActualWidth, glow.ActualHeight) * 0.45, 40, 120);

        var p = e.GetPosition(glow);
        light.Target = p;
        // Coming from outside: start right at the mouse. Still fading out: glide from where it is.
        if (light.Opacity < 0.05) light.Pos = p;
        light.TargetOpacity = 1;
        Start(light);
    }

    private static void OnMove(object sender, MouseEventArgs e)
    {
        var light = LightOf((Control)sender);
        if (light.Glow is null) return;
        light.Target = e.GetPosition(light.Glow);
        if (light.TargetOpacity == 0 && light.Owner.IsMouseOver) light.TargetOpacity = 1;
        Start(light);
    }

    private static void OnLeave(object sender, MouseEventArgs e)
    {
        var light = LightOf((Control)sender);
        if (light.Glow is null) return;
        light.TargetOpacity = 0;
        Start(light);
    }

    private static void Start(Light light)
    {
        if (!Lumen.Core.Diagnostics.Effects.AnimationsOn)
        {
            // Reduce motion: no gliding or fading, the light simply sits under the mouse.
            light.Pos = light.Target;
            light.Opacity = light.TargetOpacity;
            Apply(light);
            return;
        }
        Active.Add(light);
        if (_ticking) return;
        _ticking = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private static void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return; // WPF can call twice for one frame
        double dt = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : Math.Min((now - _lastFrame).TotalSeconds, 0.05);
        _lastFrame = now;

        double follow = 1 - Math.Exp(-FollowSpeed * dt);
        List<Light>? done = null;
        foreach (var light in Active)
        {
            light.Pos = new Point(
                light.Pos.X + (light.Target.X - light.Pos.X) * follow,
                light.Pos.Y + (light.Target.Y - light.Pos.Y) * follow);
            double fade = 1 - Math.Exp(-(light.TargetOpacity > light.Opacity ? FadeInSpeed : FadeOutSpeed) * dt);
            light.Opacity += (light.TargetOpacity - light.Opacity) * fade;

            bool settled = Math.Abs(light.Target.X - light.Pos.X) < 0.3 && Math.Abs(light.Target.Y - light.Pos.Y) < 0.3
                           && Math.Abs(light.TargetOpacity - light.Opacity) < 0.01;
            if (settled)
            {
                light.Pos = light.Target;
                light.Opacity = light.TargetOpacity;
                (done ??= new()).Add(light);
            }
            Apply(light);
        }

        if (done is not null) foreach (var l in done) Active.Remove(l);
        if (Active.Count == 0)
        {
            CompositionTarget.Rendering -= OnFrame;
            _ticking = false;
        }
    }

    private static void Apply(Light light)
    {
        if (light.Brush is null || light.Glow is null) return;
        light.Brush.Center = light.Pos;
        light.Brush.GradientOrigin = light.Pos;
        light.Glow.Opacity = light.Opacity;
    }
}

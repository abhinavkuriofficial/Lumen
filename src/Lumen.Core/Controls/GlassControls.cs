using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lumen.Core.Controls;

// The look of these controls lives in Styles/Controls.xaml.
// This file only holds the bits that need C#.

/// <summary>
/// A frosted glass panel: tint + sheen, a 1px edge light and a soft inner glow.
/// Everything is static (drawn once), so it costs almost nothing.
/// </summary>
public class GlassCard : ContentControl
{
}

public enum GlassButtonVariant
{
    Primary,    // gradient, for the main action
    Secondary,  // glass, for normal actions
    Ghost,      // text only, for quiet actions
}

/// <summary>Lumen's button. Pick a look with Variant="Primary|Secondary|Ghost".</summary>
public class GlassButton : Button
{
    public static readonly DependencyProperty VariantProperty = DependencyProperty.Register(
        nameof(Variant), typeof(GlassButtonVariant), typeof(GlassButton),
        new FrameworkPropertyMetadata(GlassButtonVariant.Secondary));

    public GlassButtonVariant Variant
    {
        get => (GlassButtonVariant)GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }
}

/// <summary>
/// On/off switch. The track fills with the signature gradient when on,
/// and the knob slides using the theme's "Base" duration.
/// Respects Windows "Animation effects" setting (reduce motion).
/// </summary>
public class LumenToggle : ToggleButton
{
    private TranslateTransform? _knobMove;
    private UIElement? _onFill;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _knobMove = GetTemplateChild("PART_KnobMove") as TranslateTransform;
        _onFill = GetTemplateChild("PART_OnFill") as UIElement;
        UpdateVisual(animate: false);
    }

    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        UpdateVisual(animate: true);
    }

    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        UpdateVisual(animate: true);
    }

    private void UpdateVisual(bool animate)
    {
        if (_knobMove is null || _onFill is null) return;

        var on = IsChecked == true;
        var travel = 16.0;                       // track 38 - knob 16 - padding 2*3
        var targetX = on ? travel : 0;
        var targetOpacity = on ? 1.0 : 0.0;

        // Reduce motion: Windows Settings > Accessibility > Visual effects > Animation effects.
        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            _knobMove.BeginAnimation(TranslateTransform.XProperty, null);
            _onFill.BeginAnimation(OpacityProperty, null);
            _knobMove.X = targetX;
            _onFill.Opacity = targetOpacity;
            return;
        }

        var duration = TryFindResource("Lumen.Duration.Base") is Duration d ? d : new Duration(TimeSpan.FromMilliseconds(220));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        // Only RenderTransform and Opacity are animated: both run on the GPU.
        _knobMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetX, duration) { EasingFunction = ease });
        _onFill.BeginAnimation(OpacityProperty, new DoubleAnimation(targetOpacity, duration) { EasingFunction = ease });
    }
}

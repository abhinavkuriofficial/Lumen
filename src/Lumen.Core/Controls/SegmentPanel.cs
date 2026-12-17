using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lumen.Core.Diagnostics;

namespace Lumen.Core.Controls;

/// <summary>
/// A row of choices (RadioButtons with the Lumen.Segment style) with ONE highlight
/// pill that slides to whatever you pick, instead of jumping.
///
/// The pill is drawn by the panel itself (no extra elements), and only its
/// position and width are animated, for about 0.2 s, then nothing runs.
/// </summary>
public class SegmentPanel : StackPanel
{
    public static readonly DependencyProperty IndicatorXProperty = DependencyProperty.Register(
        nameof(IndicatorX), typeof(double), typeof(SegmentPanel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IndicatorWidthProperty = DependencyProperty.Register(
        nameof(IndicatorWidth), typeof(double), typeof(SegmentPanel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IndicatorFillProperty = DependencyProperty.Register(
        nameof(IndicatorFill), typeof(Brush), typeof(SegmentPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IndicatorStrokeProperty = DependencyProperty.Register(
        nameof(IndicatorStroke), typeof(Brush), typeof(SegmentPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double IndicatorX { get => (double)GetValue(IndicatorXProperty); set => SetValue(IndicatorXProperty, value); }
    public double IndicatorWidth { get => (double)GetValue(IndicatorWidthProperty); set => SetValue(IndicatorWidthProperty, value); }
    public Brush? IndicatorFill { get => (Brush?)GetValue(IndicatorFillProperty); set => SetValue(IndicatorFillProperty, value); }
    public Brush? IndicatorStroke { get => (Brush?)GetValue(IndicatorStrokeProperty); set => SetValue(IndicatorStrokeProperty, value); }

    private bool _placed;

    public SegmentPanel()
    {
        Orientation = Orientation.Horizontal; // set Orientation="Vertical" in XAML for side navigation
        // Theme tokens, so the pill follows Dark/Light themes.
        SetResourceReference(IndicatorFillProperty, "Lumen.Brush.SurfaceRaised");
        SetResourceReference(IndicatorStrokeProperty, "Lumen.Brush.GlassEdge");

        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => MoveIndicator(animate: _placed)));
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => { MoveIndicator(animate: false); _placed = true; },
            System.Windows.Threading.DispatcherPriority.Loaded);
        SizeChanged += (_, _) => MoveIndicator(animate: false);
    }

    private void MoveIndicator(bool animate)
    {
        var selected = Children.OfType<ToggleButton>().FirstOrDefault(b => b.IsChecked == true);
        if (selected is null || !selected.IsLoaded || selected.ActualWidth <= 0) return;

        // Works across (segments) and down (side navigation): only the main direction moves.
        bool down = Orientation == Orientation.Vertical;
        var at = selected.TranslatePoint(new Point(0, 0), this);
        double x = down ? at.Y : at.X;
        double width = down ? selected.ActualHeight : selected.ActualWidth;

        if (!animate || !Effects.AnimationsOn)
        {
            BeginAnimation(IndicatorXProperty, null);
            BeginAnimation(IndicatorWidthProperty, null);
            IndicatorX = x;
            IndicatorWidth = width;
            return;
        }

        var duration = TryFindResource("Lumen.Duration.Base") is Duration d ? d : new Duration(TimeSpan.FromMilliseconds(220));
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut }; // "moving" easing from the design system
        BeginAnimation(IndicatorXProperty, new DoubleAnimation(x, duration) { EasingFunction = ease });
        BeginAnimation(IndicatorWidthProperty, new DoubleAnimation(width, duration) { EasingFunction = ease });
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        // Nothing to draw until the panel and the pill have a real size (layout can run
        // with zero height first, and the width animation can pass through tiny values).
        bool down = Orientation == Orientation.Vertical;
        double width = IndicatorWidth - 1, height = (down ? ActualWidth : ActualHeight) - 1;
        if (width <= 0 || height <= 0 || double.IsNaN(IndicatorX)) return;

        double radius = TryFindResource("Lumen.RadiusValue.Small") is double r ? r : 8;
        var pen = IndicatorStroke is null ? null : new Pen(IndicatorStroke, 1);
        if (!IsEnabled) dc.PushOpacity(0.45);
        var rect = down ? new Rect(0.5, IndicatorX + 0.5, height, width) : new Rect(IndicatorX + 0.5, 0.5, width, height);
        dc.DrawRoundedRectangle(IndicatorFill, pen, rect, radius, radius);
        if (!IsEnabled) dc.Pop();
    }
}

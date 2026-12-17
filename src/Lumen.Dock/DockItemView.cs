using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Lumen.Dock;

/// <summary>
/// One app in the dock: the app's own icon, optionally sitting on a tile
/// (rounded, circle or square). Size changes come from magnification.
/// </summary>
internal sealed class DockItemView : Grid
{
    private readonly Border _tile = new();
    private readonly Image _icon = new() { Stretch = Stretch.Uniform };
    private readonly TranslateTransform _bounce = new();
    private DockIconShape _shape;

    public string AppPath { get; }
    public string DisplayName { get; }

    public DockItemView(string appPath)
    {
        AppPath = appPath;
        DisplayName = Path.GetFileNameWithoutExtension(appPath);

        VerticalAlignment = VerticalAlignment.Bottom;
        Cursor = System.Windows.Input.Cursors.Hand;
        RenderTransform = _bounce;

        _tile.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.Tile");
        RenderOptions.SetBitmapScalingMode(_icon, BitmapScalingMode.HighQuality);

        Children.Add(_tile);
        Children.Add(_icon);

        // Readable by screen readers.
        System.Windows.Automation.AutomationProperties.SetName(this, DisplayName);
    }

    public void SetIcon(BitmapSource? icon) => _icon.Source = icon;

    public void SetShape(DockIconShape shape)
    {
        _shape = shape;
        _tile.Visibility = shape == DockIconShape.Original ? Visibility.Collapsed : Visibility.Visible;
        ApplySize(Width);
    }

    /// <summary>Resize the item (called on every mouse move while magnifying; cheap).</summary>
    public void ApplySize(double size)
    {
        if (double.IsNaN(size) || size <= 0) return;
        Width = size;
        Height = size;

        switch (_shape)
        {
            case DockIconShape.Original:
                _icon.Margin = new Thickness(0);
                break;
            case DockIconShape.Rounded:
                _tile.CornerRadius = new CornerRadius(size * 0.24);
                _icon.Margin = new Thickness(size * 0.15);
                break;
            case DockIconShape.Circle:
                _tile.CornerRadius = new CornerRadius(size / 2);
                _icon.Margin = new Thickness(size * 0.2);
                break;
            case DockIconShape.Square:
                _tile.CornerRadius = new CornerRadius(size * 0.04);
                _icon.Margin = new Thickness(size * 0.15);
                break;
        }
    }

    /// <summary>A short hop when an app is launched. GPU only (RenderTransform).</summary>
    public void Bounce(double height, Duration duration)
    {
        var hop = new DoubleAnimationUsingKeyFrames { Duration = duration + duration };
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(-height, KeyTime.FromPercent(0.35), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1.0), new BounceEase { Bounces = 1, Bounciness = 3, EasingMode = EasingMode.EaseOut }));
        _bounce.BeginAnimation(TranslateTransform.YProperty, hop);
    }
}

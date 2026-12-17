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
    private readonly System.Windows.Shapes.Ellipse _dot = new() { Width = 4, Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed };
    private DockIconShape _shape;

    public string AppPath { get; }
    public string DisplayName { get; }

    /// <summary>The open app this item stands for (null = not running).</summary>
    public RunningApp? Running { get; private set; }

    /// <summary>True for an open app that is not pinned (shown after the pinned ones).</summary>
    public bool IsOpenOnly { get; init; }

    /// <summary>The Start button (opens the Windows Start menu).</summary>
    public bool IsStart { get; init; }

    public DockItemView(string appPath, string? displayName = null)
    {
        AppPath = appPath;
        DisplayName = displayName ?? NameFor(appPath);

        VerticalAlignment = VerticalAlignment.Bottom;
        Cursor = System.Windows.Input.Cursors.Hand;
        RenderTransform = _bounce;

        _tile.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.Tile");
        RenderOptions.SetBitmapScalingMode(_icon, BitmapScalingMode.HighQuality);

        Children.Add(_tile);
        Children.Add(_icon);

        // A small dot under apps that are open, like the taskbar's line.
        _dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Lumen.Brush.TextPrimary");
        _dot.Margin = new Thickness(0, 0, 0, -7);
        Children.Add(_dot);

        // Readable by screen readers.
        System.Windows.Automation.AutomationProperties.SetName(this, DisplayName);
    }

    public void SetIcon(ImageSource? icon) => _icon.Source = icon;

    public void SetRunning(RunningApp? app)
    {
        Running = app;
        _dot.Visibility = app is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string NameFor(string path)
    {
        if (path.StartsWith(RunningApps.AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
            return Lumen.Core.Desktop.AppIcons.DisplayName(path) ?? "App";
        return Path.GetFileNameWithoutExtension(path);
    }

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

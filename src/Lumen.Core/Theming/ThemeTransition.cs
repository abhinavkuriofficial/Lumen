using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Lumen.Core.Theming;

/// <summary>
/// Smooth theme switch: take a picture of every open Lumen window, switch the
/// theme underneath, then fade the picture away. The old look melts into the new one.
/// The pictures only live for the length of the fade (about 0.4 s) and are then freed.
/// </summary>
public static class ThemeTransition
{
    public static void Crossfade(Action applyTheme)
    {
        var app = Application.Current;
        if (app is null) { applyTheme(); return; }

        var duration = app.TryFindResource("Lumen.Duration.Slow") is Duration d
            ? d : new Duration(TimeSpan.FromMilliseconds(380));

        // 1. Snapshot every visible window.
        var overlays = new List<(AdornerLayer Layer, SnapshotAdorner Adorner)>();
        foreach (Window window in app.Windows)
        {
            if (!window.IsVisible || window.Content is not UIElement root) continue;
            var size = root.RenderSize;
            if (size.Width < 1 || size.Height < 1) continue;
            var layer = AdornerLayer.GetAdornerLayer(root);
            if (layer is null) continue;

            var dpi = VisualTreeHelper.GetDpi(root);
            var picture = new RenderTargetBitmap(
                (int)Math.Ceiling(size.Width * dpi.DpiScaleX), (int)Math.Ceiling(size.Height * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            picture.Render(root);
            picture.Freeze();

            var adorner = new SnapshotAdorner(root, picture);
            layer.Add(adorner);
            overlays.Add((layer, adorner));
        }

        // 2. Switch the theme underneath the pictures.
        applyTheme();

        // 3. Fade the pictures out (Opacity only: GPU friendly), then drop them.
        foreach (var (layer, adorner) in overlays)
        {
            var fade = new DoubleAnimation(1, 0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
            fade.Completed += (_, _) => layer.Remove(adorner);
            adorner.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }

    /// <summary>Draws a frozen picture on top of a window while it fades.</summary>
    private sealed class SnapshotAdorner : Adorner
    {
        private readonly BitmapSource _picture;

        public SnapshotAdorner(UIElement element, BitmapSource picture) : base(element)
        {
            _picture = picture;
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc) =>
            dc.DrawImage(_picture, new Rect(AdornedElement.RenderSize));
    }
}

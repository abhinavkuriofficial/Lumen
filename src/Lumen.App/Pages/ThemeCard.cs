using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lumen.Core.Theming;

namespace Lumen.App.Pages;

/// <summary>
/// A tiny picture of a theme: its background, a glass window, a toggle and a dock,
/// all in the theme's own colors. Drawn once from the theme file, no live effects.
/// </summary>
internal static class ThemeCard
{
    public static FrameworkElement Preview(ThemeDefinition t, double width, double height)
    {
        var bg = Brush(t.Colors.Background, "#0B0F1A");
        var surface = Brush(t.Colors.SurfaceRaised, "#24FFFFFF");
        var border = Brush(t.Colors.Border, "#1FFFFFFF");
        var text = Brush(t.Colors.TextSecondary, "#9AA4B8");
        var from = ColorOf(t.Gradient.From, "#5EE7FF");
        var to = ColorOf(t.Gradient.To, "#8B7BFF");
        var gradient = new LinearGradientBrush(from, to, 0);
        gradient.Freeze();

        var root = new Grid { Width = width, Height = height, ClipToBounds = true };
        var backdrop = new Border { CornerRadius = new CornerRadius(10), Background = bg, BorderBrush = border, BorderThickness = new Thickness(1) };
        root.Children.Add(backdrop);

        // Soft color glows, like the real Lumen background.
        root.Children.Add(Glow(from, width * 0.15, height * 0.1, height * 1.1));
        root.Children.Add(Glow(to, width * 0.7, -height * 0.2, height * 1.1));

        // A glass "window" with two lines of text and a toggle.
        var win = new Border
        {
            Width = width * 0.58, Height = height * 0.5, CornerRadius = new CornerRadius(7),
            Background = surface, BorderBrush = border, BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(width * 0.09, height * 0.12, 0, 0), Padding = new Thickness(7),
        };
        var lines = new StackPanel();
        lines.Children.Add(new Border { Height = 4, Width = width * 0.3, CornerRadius = new CornerRadius(2), Background = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 5) });
        lines.Children.Add(new Border { Height = 4, Width = width * 0.2, CornerRadius = new CornerRadius(2), Background = text, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Left });
        win.Child = lines;
        root.Children.Add(win);

        var toggle = new Border
        {
            Width = 22, Height = 12, CornerRadius = new CornerRadius(6), Background = gradient,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, height * 0.18, width * 0.1, 0),
            Child = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(2) },
        };
        root.Children.Add(toggle);

        // Mini dock with app tiles in the accent colors.
        var dock = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in new[] { from, to, ColorOf(t.Colors.Highlight, "#FF8AD8"), ColorOf(t.Colors.Success, "#5CF2B0") })
            dock.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(3), Background = Solid(c), Margin = new Thickness(2.5, 0, 2.5, 0) });
        root.Children.Add(new Border
        {
            Child = dock, Padding = new Thickness(4), CornerRadius = new CornerRadius(6),
            Background = surface, BorderBrush = border, BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, height * 0.07),
        });
        return root;
    }

    /// <summary>The five accent colors of a theme, for the little swatch row.</summary>
    public static Color[] Swatches(ThemeDefinition t) => new[]
    {
        ColorOf(t.Colors.Background, "#0B0F1A"),
        ColorOf(t.Colors.AccentPrimary, "#5EE7FF"),
        ColorOf(t.Colors.AccentSecondary, "#8B7BFF"),
        ColorOf(t.Colors.Highlight, "#FF8AD8"),
        ColorOf(t.Colors.TextPrimary, "#E8ECF5"),
    };

    private static FrameworkElement Glow(Color c, double x, double y, double size)
    {
        var brush = new RadialGradientBrush(Color.FromArgb(110, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
        brush.Freeze();
        return new System.Windows.Shapes.Ellipse
        {
            Width = size, Height = size, Fill = brush, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(x, y, 0, 0),
        };
    }

    // Theme files come from anyone: a bad color falls back instead of crashing.
    public static Color ColorOf(string? hex, string fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex ?? fallback); }
        catch { return (Color)ColorConverter.ConvertFromString(fallback); }
    }

    private static SolidColorBrush Brush(string? hex, string fallback) => Solid(ColorOf(hex, fallback));

    private static SolidColorBrush Solid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}

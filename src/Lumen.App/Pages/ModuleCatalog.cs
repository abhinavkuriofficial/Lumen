using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Lumen.Core.Controls;

namespace Lumen.App.Pages;

/// <summary>Every part of Lumen, the ones that exist and the ones still coming.</summary>
internal static class ModuleCatalog
{
    public sealed record Info(string Id, string Name, string Description, string Icon, bool Ready, string Tag = "");

    public static readonly Info[] All =
    {
        new("dock", "Dock", "Your apps on a glass shelf, with magnification and launch bounce.",
            "M1,10 L15,10 L15,14 L1,14 Z M3,7 L5,7 L5,10 L3,10 Z M7,6 L9,6 L9,10 L7,10 Z M11,7 L13,7 L13,10 L11,10 Z", true),
        new("blur", "Glass", "Mica and Acrylic blur for Lumen's own windows.",
            "M3,1 L13,1 A2,2 0 0 1 15,3 L15,13 A2,2 0 0 1 13,15 L3,15 A2,2 0 0 1 1,13 L1,3 A2,2 0 0 1 3,1 Z M4,9 L9,4 M6,12 L12,6", true, "Always on"),
        new("motion", "Motion", "Smooth minimize and restore animations for every app.",
            "M2,2 L14,2 L14,10 L2,10 Z M5,13 L11,13 M8,10 L8,13 M10,5 L6,8", true),
        new("widgets", "Widgets", "Clock, calendar and system stats on your desktop.",
            "M2,2 L7,2 L7,9 L2,9 Z M9,2 L14,2 L14,6 L9,6 Z M9,8 L14,8 L14,14 L9,14 Z M2,11 L7,11 L7,14 L2,14 Z", true),
        new("pill", "Pill", "Music, timers and charging in one small shape at the top.",
            "M5,5 L11,5 A3,3 0 0 1 11,11 L5,11 A3,3 0 0 1 5,5 Z", true),
        new("spot", "Spot", "Alt+Space launcher for apps, files and quick math.",
            "M7,2 A5,5 0 1 0 7,12 A5,5 0 1 0 7,2 Z M10.5,10.5 L14,14", true),
        new("bar", "Bar", "A thin bar at the top: the app in front, search, Wi-Fi, battery and the time.",
            "M1,2 L15,2 L15,5 L1,5 Z M3,8 L13,8 M3,11 L10,11", true),
        new("hub", "Hub", "Browse and share community themes.",
            "M8,1 L14,4.5 L14,11.5 L8,15 L2,11.5 L2,4.5 Z M8,8 L14,4.5 M8,8 L2,4.5 M8,8 L8,15", false, "Coming in v1.0"),
    };

    public static Info Get(string id) => All.First(m => m.Id == id);

    /// <summary>Line icon drawn in the theme's text color.</summary>
    public static FrameworkElement IconTile(string data, bool on)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data), Width = 16, Height = 16, Stretch = Stretch.Uniform, StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        path.SetResourceReference(Shape.StrokeProperty, on ? "Lumen.Brush.TextPrimary" : "Lumen.Brush.TextDisabled");
        var tile = new Border { Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(10), Child = path, BorderThickness = new Thickness(1) };
        tile.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
        tile.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.Border");
        return tile;
    }

    public static TextBlock Text(string text, string style, double opacity = 1)
    {
        var t = new TextBlock { Text = text, Opacity = opacity, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(FrameworkElement.StyleProperty, style);
        return t;
    }

    /// <summary>Toggle for a module, wired to the one shared on/off switch.</summary>
    public static LumenToggle Toggle(Info m)
    {
        var toggle = new LumenToggle { VerticalAlignment = VerticalAlignment.Center, IsChecked = App.Modules.IsEnabled(m.Id) };
        System.Windows.Automation.AutomationProperties.SetName(toggle, m.Name);
        RoutedEventHandler changed = (_, _) =>
        {
            bool want = toggle.IsChecked == true;
            if (want == App.Modules.IsEnabled(m.Id)) return;
            bool now = App.SetModule(m.Id, want);
            if (now != want) toggle.IsChecked = now; // permission declined or module failed
        };
        toggle.Checked += changed;
        toggle.Unchecked += changed;
        return toggle;
    }
}

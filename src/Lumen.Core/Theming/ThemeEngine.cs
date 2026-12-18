using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace Lumen.Core.Theming;

/// <summary>
/// Reads a theme JSON file and turns it into WPF resources ("tokens").
///
/// Every control uses {DynamicResource Lumen.xxx}, so when Apply() swaps the
/// dictionary, the whole app changes instantly. Only one theme dictionary is
/// ever kept in memory, so switching themes does not grow RAM.
///
/// Token names (use these in XAML):
///   Lumen.Color.*   / Lumen.Brush.*   colors and brushes
///   Lumen.Brush.AccentGradient        signature cyan to violet gradient
///   Lumen.Brush.Glass*                liquid glass layers
///   Lumen.Radius.*  (CornerRadius)    Small, Medium, Large, Pill
///   Lumen.Space.*   (double), Lumen.Pad.* (Thickness)   Xs, S, M, L, Xl, Xxl
///   Lumen.Font.Ui / Lumen.Font.Mono, Lumen.FontSize.*
///   Lumen.Duration.* (Duration)       Fast, Base, Slow
/// </summary>
public static class ThemeEngine
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static ResourceDictionary? _activeDictionary;

    /// <summary>A theme as a tidy JSON file (the same format Lumen reads).</summary>
    public static string ToJson(ThemeDefinition theme) => JsonSerializer.Serialize(theme, new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    });

    /// <summary>A separate copy of a theme, to change without touching the original.</summary>
    public static ThemeDefinition Copy(ThemeDefinition theme) =>
        JsonSerializer.Deserialize<ThemeDefinition>(ToJson(theme), JsonOptions) ?? new ThemeDefinition();

    /// <summary>The theme currently on screen.</summary>
    public static ThemeDefinition? Current { get; private set; }

    /// <summary>Raised after a new theme is applied (for example so Blur can switch backdrop).</summary>
    public static event Action<ThemeDefinition>? ThemeChanged;

    /// <summary>Read a theme from a .json file.</summary>
    public static ThemeDefinition LoadFromFile(string path)
    {
        // Themes will come from the community later: refuse anything suspiciously big.
        if (new FileInfo(path).Length > 256 * 1024)
            throw new InvalidDataException("Theme file is larger than 256 KB.");

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<ThemeDefinition>(json, JsonOptions)
               ?? throw new InvalidDataException($"Theme file '{path}' is empty.");
    }

    /// <summary>Put a theme on screen, replacing the previous one.</summary>
    public static void Apply(ThemeDefinition theme)
    {
        var app = Application.Current ?? throw new InvalidOperationException("WPF app is not running.");
        var fresh = BuildResources(theme);

        var merged = app.Resources.MergedDictionaries;
        if (_activeDictionary is not null)
            merged.Remove(_activeDictionary);
        merged.Insert(0, fresh);              // first, so control styles can override if needed

        _activeDictionary = fresh;
        Current = theme;
        ThemeChanged?.Invoke(theme);
    }

    /// <summary>Turn the JSON values into a ResourceDictionary of frozen (cheap, shareable) objects.</summary>
    public static ResourceDictionary BuildResources(ThemeDefinition t)
    {
        var d = new ResourceDictionary();

        // ---- Colors and solid brushes ----
        AddColor(d, "Background", t.Colors.Background);
        AddColor(d, "WindowTint", t.Colors.WindowTint);
        AddColor(d, "SurfaceGlass", t.Colors.SurfaceGlass);
        AddColor(d, "SurfaceRaised", t.Colors.SurfaceRaised);
        AddColor(d, "Border", t.Colors.Border);
        AddColor(d, "TextPrimary", t.Colors.TextPrimary);
        AddColor(d, "TextSecondary", t.Colors.TextSecondary);
        AddColor(d, "TextDisabled", t.Colors.TextDisabled);
        AddColor(d, "TextOnAccent", t.Colors.TextOnAccent);
        AddColor(d, "AccentPrimary", t.Colors.AccentPrimary);
        AddColor(d, "AccentSecondary", t.Colors.AccentSecondary);
        AddColor(d, "Highlight", t.Colors.Highlight);
        AddColor(d, "Success", t.Colors.Success);
        AddColor(d, "Warning", t.Colors.Warning);
        AddColor(d, "Danger", t.Colors.Danger);
        AddColor(d, "Tile", t.Colors.Tile);

        // ---- Signature gradient ----
        d["Lumen.Brush.AccentGradient"] = Linear(Parse(t.Gradient.From), Parse(t.Gradient.To), t.Gradient.Angle);

        // ---- Liquid glass layers (tint/sheen, edge light, inner glow) ----
        d["Lumen.Brush.GlassFill"] = Linear(Parse(t.Glass.SheenTop), Parse(t.Glass.SheenBottom), 135);
        d["Lumen.Brush.GlassEdge"] = Linear(Parse(t.Glass.EdgeLight), Parse(t.Glass.EdgeShadow), 135);
        var glow = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.25, 0),
            Center = new Point(0.25, 0),
            RadiusX = 0.9,
            RadiusY = 0.9,
        };
        glow.GradientStops.Add(new GradientStop(Parse(t.Glass.InnerGlow), 0));
        glow.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        glow.Freeze();
        d["Lumen.Brush.GlassGlow"] = glow;

        // ---- Soft color glows (for backgrounds). They fade to the SAME color at 0% opacity,
        //      so the edges stay colored instead of turning gray. No OpacityMask needed. ----
        d["Lumen.Brush.Glow.AccentPrimary"] = Glow(Parse(t.Colors.AccentPrimary));
        d["Lumen.Brush.Glow.AccentSecondary"] = Glow(Parse(t.Colors.AccentSecondary));
        d["Lumen.Brush.Glow.Highlight"] = Glow(Parse(t.Colors.Highlight));

        // ---- Corner radius ----
        AddRadius(d, "Small", t.Radius.Small);
        AddRadius(d, "Medium", t.Radius.Medium);
        AddRadius(d, "Large", t.Radius.Large);
        AddRadius(d, "Pill", t.Radius.Pill);

        // ---- Spacing ----
        AddSpace(d, "Xs", t.Spacing.Xs);
        AddSpace(d, "S", t.Spacing.S);
        AddSpace(d, "M", t.Spacing.M);
        AddSpace(d, "L", t.Spacing.L);
        AddSpace(d, "Xl", t.Spacing.Xl);
        AddSpace(d, "Xxl", t.Spacing.Xxl);

        // ---- Typography ----
        d["Lumen.Font.Ui"] = new FontFamily(t.Fonts.Ui);
        d["Lumen.Font.Mono"] = new FontFamily(t.Fonts.Mono);
        d["Lumen.FontSize.Caption"] = t.FontSizes.Caption;
        d["Lumen.FontSize.Body"] = t.FontSizes.Body;
        d["Lumen.FontSize.Subtitle"] = t.FontSizes.Subtitle;
        d["Lumen.FontSize.Title"] = t.FontSizes.Title;
        d["Lumen.FontSize.Display"] = t.FontSizes.Display;

        // ---- Motion ----
        d["Lumen.Duration.Fast"] = new Duration(TimeSpan.FromMilliseconds(t.Motion.Fast));
        d["Lumen.Duration.Base"] = new Duration(TimeSpan.FromMilliseconds(t.Motion.Base));
        d["Lumen.Duration.Slow"] = new Duration(TimeSpan.FromMilliseconds(t.Motion.Slow));

        return d;
    }

    // ---------- small helpers ----------

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static void AddColor(ResourceDictionary d, string name, string hex)
    {
        var color = Parse(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        d[$"Lumen.Color.{name}"] = color;
        d[$"Lumen.Brush.{name}"] = brush;
    }

    private static void AddRadius(ResourceDictionary d, string name, double value)
    {
        d[$"Lumen.Radius.{name}"] = new CornerRadius(value);
        d[$"Lumen.RadiusValue.{name}"] = value;
    }

    private static void AddSpace(ResourceDictionary d, string name, double value)
    {
        d[$"Lumen.Space.{name}"] = value;
        d[$"Lumen.Pad.{name}"] = new Thickness(value);
    }

    /// <summary>Round glow: full color in the middle, same color fully transparent at the edge.</summary>
    private static RadialGradientBrush Glow(Color color)
    {
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(color, 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>A 2-color gradient using CSS-style angles (135 = top-left to bottom-right).</summary>
    private static LinearGradientBrush Linear(Color from, Color to, double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180;
        var dx = Math.Sin(radians) / 2;
        var dy = -Math.Cos(radians) / 2;
        var brush = new LinearGradientBrush(from, to, new Point(0.5 - dx, 0.5 - dy), new Point(0.5 + dx, 0.5 + dy));
        brush.Freeze();
        return brush;
    }
}

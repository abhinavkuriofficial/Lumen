namespace Lumen.Core.Theming;

// These classes mirror the theme JSON file one to one.
// Anyone can write a theme by copying Themes/lumen-midnight.json and changing values.
// Colors are hex: #RRGGBB, or #AARRGGBB when you want transparency (AA = opacity).

public sealed class ThemeDefinition
{
    public string Name { get; set; } = "Untitled";
    public string Author { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Mode { get; set; } = "dark";            // "dark" or "light"

    public ThemeColors Colors { get; set; } = new();
    public ThemeGradient Gradient { get; set; } = new();
    public ThemeGlass Glass { get; set; } = new();
    public ThemeRadius Radius { get; set; } = new();
    public ThemeSpacing Spacing { get; set; } = new();
    public ThemeFonts Fonts { get; set; } = new();
    public ThemeFontSizes FontSizes { get; set; } = new();
    public ThemeMotion Motion { get; set; } = new();
    public ThemeBlur Blur { get; set; } = new();
}

public sealed class ThemeColors
{
    public string Background { get; set; } = "#0B0F1A";
    public string WindowTint { get; set; } = "#990B0F1A";
    public string SurfaceGlass { get; set; } = "#17FFFFFF";
    public string SurfaceRaised { get; set; } = "#24FFFFFF";
    public string Border { get; set; } = "#1FFFFFFF";
    public string TextPrimary { get; set; } = "#E8ECF5";
    public string TextSecondary { get; set; } = "#9AA4B8";
    public string TextDisabled { get; set; } = "#5B6478";
    public string TextOnAccent { get; set; } = "#0B0F1A";
    public string AccentPrimary { get; set; } = "#5EE7FF";
    public string AccentSecondary { get; set; } = "#8B7BFF";
    public string Highlight { get; set; } = "#FF8AD8";
    public string Success { get; set; } = "#5CF2B0";
    public string Warning { get; set; } = "#FFC857";
    public string Danger { get; set; } = "#FF6B7A";
    public string Tile { get; set; } = "#EEF1F7";          // plate behind app icons (Rounded/Circle/Square)
}

public sealed class ThemeGradient
{
    public string From { get; set; } = "#5EE7FF";
    public string To { get; set; } = "#8B7BFF";
    public double Angle { get; set; } = 135;               // CSS-style degrees
}

/// <summary>The "liquid glass" layers drawn on top of the blur (see mockup 10).</summary>
public sealed class ThemeGlass
{
    public string SheenTop { get; set; } = "#24FFFFFF";    // tint and sheen, top-left
    public string SheenBottom { get; set; } = "#0AFFFFFF"; // tint and sheen, bottom-right
    public string EdgeLight { get; set; } = "#59FFFFFF";   // rim catching light (top-left)
    public string EdgeShadow { get; set; } = "#0FFFFFFF";  // rim in shade (bottom-right)
    public string InnerGlow { get; set; } = "#1AFFFFFF";   // soft static glow inside the edge
}

public sealed class ThemeRadius
{
    public double Small { get; set; } = 8;
    public double Medium { get; set; } = 12;
    public double Large { get; set; } = 20;
    public double Pill { get; set; } = 999;
}

public sealed class ThemeSpacing
{
    public double Xs { get; set; } = 4;
    public double S { get; set; } = 8;
    public double M { get; set; } = 12;
    public double L { get; set; } = 16;
    public double Xl { get; set; } = 24;
    public double Xxl { get; set; } = 32;
}

public sealed class ThemeFonts
{
    public string Ui { get; set; } = "Segoe UI Variable Text, Segoe UI";
    public string Mono { get; set; } = "Cascadia Mono, Consolas";
}

public sealed class ThemeFontSizes
{
    public double Caption { get; set; } = 12;
    public double Body { get; set; } = 14;
    public double Subtitle { get; set; } = 16;
    public double Title { get; set; } = 20;
    public double Display { get; set; } = 28;
}

/// <summary>Animation lengths in milliseconds.</summary>
public sealed class ThemeMotion
{
    public double Fast { get; set; } = 120;
    public double Base { get; set; } = 220;
    public double Slow { get; set; } = 380;
}

public sealed class ThemeBlur
{
    /// <summary>"mica", "acrylic", "micaAlt" or "none".</summary>
    public string Backdrop { get; set; } = "acrylic";
}

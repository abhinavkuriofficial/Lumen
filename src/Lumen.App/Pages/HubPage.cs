using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lumen.Core.Controls;
using Lumen.Core.Diagnostics;
using Lumen.Core.Theming;

namespace Lumen.App.Pages;

/// <summary>
/// Hub: make your own theme in a few clicks. Every choice shows live on the whole app;
/// leaving without saving puts the old theme back. Saved themes appear on the Themes page,
/// where they can be exported and shared. Nothing here touches the internet.
/// </summary>
public sealed class HubPage : UserControl
{
    // Color pairs (main accent, second accent) and a highlight. Hand-picked to read well on dark and light.
    private static readonly (string Name, string A, string B, string H)[] Palettes =
    {
        ("Ocean", "#5EE7FF", "#8B7BFF", "#FF8AD8"),
        ("Sunset", "#FF9A5A", "#FF5C8A", "#FFD166"),
        ("Forest", "#5CF2B0", "#2BB3A3", "#C6F26B"),
        ("Rose", "#FF7EB6", "#B77CFF", "#FFC2DD"),
        ("Gold", "#FFC857", "#FF8A3D", "#FFE29A"),
        ("Ice", "#9FD8FF", "#C9B8FF", "#E6F4FF"),
        ("Lime", "#B8F25C", "#4CD9A0", "#F2F25C"),
        ("Ember", "#FF6B6B", "#FF9F43", "#FFD0A1"),
    };

    private readonly TextBox _name = new() { Text = "My theme", MaxLength = 40, Width = 220, Height = 30, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0) };
    private readonly TextBlock _status;
    private readonly WrapPanel _swatches = new();
    private bool _light;
    private int _palette;
    private string _corners = "Soft";
    private string _glass = "Frosted";
    private bool _previewing;

    public HubPage()
    {
        var page = new StackPanel();
        var title = ModuleCatalog.Text("Hub", "Lumen.Text.Subtitle");
        title.SetResourceReference(TextBlock.FontSizeProperty, "Lumen.FontSize.Title");
        title.FontWeight = FontWeights.SemiBold;
        page.Children.Add(title);
        var sub = ModuleCatalog.Text("Make your own theme. Every choice shows right away on the whole app.", "Lumen.Text.Caption");
        sub.Margin = new Thickness(0, 2, 0, 16);
        page.Children.Add(sub);

        var rows = new StackPanel();
        _name.SetResourceReference(Control.BackgroundProperty, "Lumen.Brush.SurfaceGlass");
        _name.SetResourceReference(Control.ForegroundProperty, "Lumen.Brush.TextPrimary");
        _name.SetResourceReference(Control.BorderBrushProperty, "Lumen.Brush.Border");
        _name.SetResourceReference(TextBox.CaretBrushProperty, "Lumen.Brush.TextPrimary");
        System.Windows.Automation.AutomationProperties.SetName(_name, "Theme name");
        rows.Children.Add(Row("Name", _name));
        rows.Children.Add(Divider());
        rows.Children.Add(Row("Base", Segment("HubBase", new[] { "Dark", "Light" }, "Dark", v => { _light = v == "Light"; Preview(); })));
        rows.Children.Add(Divider());
        BuildSwatches();
        var colors = new StackPanel();
        colors.Children.Add(ModuleCatalog.Text("Colors", "Lumen.Text.Body"));
        _swatches.Margin = new Thickness(0, 10, 0, 0);
        colors.Children.Add(_swatches);
        rows.Children.Add(colors);
        rows.Children.Add(Divider());
        rows.Children.Add(Row("Corners", Segment("HubCorners", new[] { "Sharp", "Soft", "Round" }, "Soft", v => { _corners = v; Preview(); })));
        rows.Children.Add(Divider());
        rows.Children.Add(Row("Glass", Segment("HubGlass", new[] { "Clear", "Frosted" }, "Frosted", v => { _glass = v; Preview(); })));
        page.Children.Add(new GlassCard { Content = rows });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        var save = new GlassButton { Variant = GlassButtonVariant.Primary, Content = "Save and use", Margin = new Thickness(0, 0, 8, 0) };
        save.Click += (_, _) => Save();
        var undo = new GlassButton { Variant = GlassButtonVariant.Secondary, Content = "Undo preview" };
        undo.Click += (_, _) => { StopPreview(); Say("Back to your current theme."); };
        actions.Children.Add(save);
        actions.Children.Add(undo);
        page.Children.Add(actions);

        _status = ModuleCatalog.Text("", "Lumen.Text.Caption");
        _status.Margin = new Thickness(0, 10, 0, 0);
        page.Children.Add(_status);

        var later = ModuleCatalog.Text("Saved themes are on the Themes page. Export one there to share it, anyone can import it.", "Lumen.Text.Caption");
        later.Margin = new Thickness(0, 18, 0, 0);
        page.Children.Add(later);

        Content = page;
        // Leaving the page without saving: the theme you had comes back.
        Unloaded += (_, _) => StopPreview();
    }

    private void BuildSwatches()
    {
        _swatches.Children.Clear();
        for (int i = 0; i < Palettes.Length; i++)
        {
            int index = i;
            var p = Palettes[i];
            var dot = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Margin = new Thickness(0, 0, 10, 8),
                Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(p.A), (Color)ColorConverter.ConvertFromString(p.B), 45),
                BorderThickness = new Thickness(index == _palette ? 3 : 1), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = p.Name,
            };
            dot.SetResourceReference(Border.BorderBrushProperty, index == _palette ? "Lumen.Brush.TextPrimary" : "Lumen.Brush.Border");
            System.Windows.Automation.AutomationProperties.SetName(dot, p.Name + " colors");
            dot.MouseLeftButtonUp += (_, _) => { _palette = index; BuildSwatches(); Preview(); };
            _swatches.Children.Add(dot);
        }
    }

    /// <summary>The theme the current choices make.</summary>
    private ThemeDefinition Build()
    {
        var baseFile = _light ? ThemeManager.LightFile : ThemeManager.DarkFile;
        var t = ThemeEngine.Copy(ThemeEngine.LoadFromFile(ThemeManager.PathOf(baseFile)));
        var p = Palettes[_palette];
        t.Name = string.IsNullOrWhiteSpace(_name.Text) ? "My theme" : _name.Text.Trim();
        t.Author = "You";
        t.Version = "1.0.0";
        t.Mode = _light ? "light" : "dark";
        t.Colors.AccentPrimary = _light ? Darker(p.A) : p.A;
        t.Colors.AccentSecondary = _light ? Darker(p.B) : p.B;
        t.Colors.Highlight = _light ? Darker(p.H) : p.H;
        t.Gradient.From = p.A;
        t.Gradient.To = p.B;
        (t.Radius.Small, t.Radius.Medium, t.Radius.Large) = _corners switch
        {
            "Sharp" => (4, 6, 10),
            "Round" => (12, 18, 28),
            _ => (8, 12, 20),
        };
        if (_glass == "Clear")
        {
            t.Glass.SheenTop = _light ? "#80FFFFFF" : "#12FFFFFF";
            t.Glass.SheenBottom = _light ? "#33FFFFFF" : "#05FFFFFF";
            t.Glass.InnerGlow = _light ? "#40FFFFFF" : "#0DFFFFFF";
        }
        return t;
    }

    /// <summary>Accents are bright for dark backgrounds; on light ones they are darkened to stay readable.</summary>
    private static string Darker(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        return $"#{(byte)(c.R * 0.62):X2}{(byte)(c.G * 0.62):X2}{(byte)(c.B * 0.62):X2}";
    }

    private void Preview()
    {
        if (!IsLoaded) return;
        try
        {
            ThemeEngine.Apply(Build());
            _previewing = true;
            Say("Preview. Click Save and use to keep it.");
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            Say("That combination did not work. Try another one.");
        }
    }

    private void StopPreview()
    {
        if (!_previewing) return;
        _previewing = false;
        ThemeManager.Reload(); // the saved theme comes back
    }

    private void Save()
    {
        try
        {
            var file = ThemeManager.SaveUserTheme(Build());
            _previewing = false;
            var mode = ThemeManager.UseTheme(file);
            App.Settings.ThemeMode = mode;
            App.Settings.DarkTheme = ThemeManager.DarkTheme;
            App.Settings.LightTheme = ThemeManager.LightTheme;
            App.Settings.Save();
            (Window.GetWindow(this) as ThemePreviewWindow)?.RefreshLook();
            Say($"Saved as \"{System.IO.Path.GetFileNameWithoutExtension(file)}\" and in use.");
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            Say(ex is System.IO.InvalidDataException ? ex.Message : "Could not save the theme.");
        }
    }

    private void Say(string text) => _status.Text = text;

    // ---------- small builders ----------

    private static FrameworkElement Row(string label, FrameworkElement control)
    {
        var g = new Grid();
        var t = ModuleCatalog.Text(label, "Lumen.Text.Body");
        t.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(t);
        control.HorizontalAlignment = HorizontalAlignment.Right;
        g.Children.Add(control);
        return g;
    }

    private static FrameworkElement Divider()
    {
        var b = new Border();
        b.SetResourceReference(StyleProperty, "Lumen.Divider");
        return b;
    }

    private static FrameworkElement Segment(string group, string[] options, string selected, Action<string> changed)
    {
        var panel = new SegmentPanel();
        foreach (var o in options)
        {
            var rb = new RadioButton { GroupName = group, Content = o, IsChecked = o == selected };
            rb.SetResourceReference(StyleProperty, "Lumen.Segment");
            rb.Checked += (_, _) => changed(o);
            panel.Children.Add(rb);
        }
        var track = new Border { Child = panel };
        track.SetResourceReference(StyleProperty, "Lumen.SegmentTrack");
        return track;
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Lumen.Core.Controls;
using Lumen.Core.Diagnostics;
using Lumen.Core.Theming;
using Microsoft.Win32;

namespace Lumen.App.Pages;

/// <summary>
/// Themes: every theme as a small live-colored preview. One click applies it with a crossfade.
/// Import a theme file (checked first, never run), or export the current one to share it.
/// </summary>
public sealed class ThemesPage : UserControl
{
    private readonly UniformGrid _grid = new() { Columns = 3, Margin = new Thickness(0, 14, 0, 0) };
    private readonly TextBlock _status;

    public ThemesPage()
    {
        var page = new StackPanel();

        var head = new Grid();
        var words = new StackPanel();
        var title = ModuleCatalog.Text("Themes", "Lumen.Text.Subtitle");
        title.SetResourceReference(TextBlock.FontSizeProperty, "Lumen.FontSize.Title");
        title.FontWeight = FontWeights.SemiBold;
        words.Children.Add(title);
        var sub = ModuleCatalog.Text("Dark themes are used in Dark mode, light ones in Light mode.", "Lumen.Text.Caption");
        sub.Margin = new Thickness(0, 2, 220, 0);
        words.Children.Add(sub);
        head.Children.Add(words);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        var import = new GlassButton { Variant = GlassButtonVariant.Secondary, Content = "Import", Height = 32, Margin = new Thickness(0, 0, 8, 0) };
        import.Click += (_, _) => Import();
        var export = new GlassButton { Variant = GlassButtonVariant.Secondary, Content = "Export current", Height = 32 };
        export.Click += (_, _) => Export();
        actions.Children.Add(import);
        actions.Children.Add(export);
        head.Children.Add(actions);
        page.Children.Add(head);

        _status = ModuleCatalog.Text("", "Lumen.Text.Caption");
        _status.Margin = new Thickness(0, 8, 0, 0);
        _status.Visibility = Visibility.Collapsed;
        page.Children.Add(_status);

        page.Children.Add(_grid);
        Content = page;

        Loaded += (_, _) =>
        {
            ThemeEngine.ThemeChanged -= OnThemeChanged;
            ThemeEngine.ThemeChanged += OnThemeChanged;
            Build();
        };
        Unloaded += (_, _) => ThemeEngine.ThemeChanged -= OnThemeChanged;
        Build();
    }

    private void OnThemeChanged(ThemeDefinition _) => Build();

    private void Build()
    {
        _grid.Children.Clear();
        foreach (var (file, theme, isUser) in ThemeManager.AvailableThemes())
            _grid.Children.Add(Card(file, theme, isUser));
    }

    private FrameworkElement Card(string file, ThemeDefinition theme, bool isUser)
    {
        bool light = string.Equals(theme.Mode, "light", StringComparison.OrdinalIgnoreCase);
        bool inUse = string.Equals(ThemeManager.ActiveFile, file, StringComparison.OrdinalIgnoreCase);

        var stack = new StackPanel();
        var preview = new Viewbox { Child = ThemeCard.Preview(theme, 200, 112), Stretch = Stretch.Uniform };
        stack.Children.Add(preview);

        var meta = new Grid { Margin = new Thickness(2, 10, 0, 0) };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = ModuleCatalog.Text(theme.Name, "Lumen.Text.Body");
        name.FontWeight = FontWeights.Medium;
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(name);
        var by = string.IsNullOrWhiteSpace(theme.Author) ? "" : $"{theme.Author} · ";
        words.Children.Add(ModuleCatalog.Text($"{by}{(light ? "Light" : "Dark")}{(isUser ? " · yours" : "")}", "Lumen.Text.Caption"));
        meta.Children.Add(words);

        if (inUse)
        {
            var used = ModuleCatalog.Text("In use", "Lumen.Text.Caption");
            used.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.AccentPrimary");
            used.FontWeight = FontWeights.Medium;
            used.HorizontalAlignment = HorizontalAlignment.Right;
            used.VerticalAlignment = VerticalAlignment.Center;
            meta.Children.Add(used);
            words.Margin = new Thickness(0, 0, 50, 0);
        }
        else
        {
            var apply = new GlassButton { Variant = GlassButtonVariant.Secondary, Content = "Apply", Height = 28, Padding = new Thickness(12, 0, 12, 0), HorizontalAlignment = HorizontalAlignment.Right };
            System.Windows.Automation.AutomationProperties.SetName(apply, $"Apply {theme.Name}");
            apply.Click += (_, _) => Apply(file);
            meta.Children.Add(apply);
            words.Margin = new Thickness(0, 0, 70, 0);
            if (isUser)
            {
                // Your own or imported themes can be removed (built-in ones cannot).
                var remove = new GlassButton { Variant = GlassButtonVariant.Ghost, Content = "Delete", Height = 28, Padding = new Thickness(8, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 70, 0) };
                System.Windows.Automation.AutomationProperties.SetName(remove, $"Delete {theme.Name}");
                remove.Click += (_, _) => Delete(file, theme.Name);
                meta.Children.Add(remove);
                words.Margin = new Thickness(0, 0, 140, 0);
            }
        }
        stack.Children.Add(meta);

        var card = new GlassCard { Content = stack, Padding = new Thickness(10), Margin = new Thickness(0, 0, 12, 12) };
        if (!inUse) return card;

        // Gradient ring around the theme on screen now.
        card.Margin = new Thickness(0);
        return new Border
        {
            Child = card, BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 12, 12),
            CornerRadius = new CornerRadius(21.5), BorderBrush = (Brush)FindResource("Lumen.Brush.AccentGradient"),
        };
    }

    private void Delete(string file, string name)
    {
        if (MessageBox.Show(Window.GetWindow(this), $"Delete the theme \"{name}\"? This cannot be undone.", "Lumen",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            if (ThemeManager.DeleteUserTheme(file))
            {
                App.Settings.DarkTheme = ThemeManager.DarkTheme;
                App.Settings.LightTheme = ThemeManager.LightTheme;
                App.Settings.Save();
                Say($"Deleted \"{name}\".");
            }
            Build();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            Say("Could not delete that theme.");
        }
    }

    private void Apply(string file)
    {
        try
        {
            var mode = ThemeManager.UseTheme(file);
            App.Settings.ThemeMode = mode;
            App.Settings.DarkTheme = ThemeManager.DarkTheme;
            App.Settings.LightTheme = ThemeManager.LightTheme;
            App.Settings.Save();
            (Window.GetWindow(this) as ThemePreviewWindow)?.RefreshLook();
            Say("");
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            Say("That theme could not be loaded. Lumen kept the current one.");
        }
    }

    private void Import()
    {
        var pick = new OpenFileDialog { Title = "Import a Lumen theme", Filter = "Lumen theme (*.json)|*.json", CheckFileExists = true };
        if (pick.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var file = ThemeManager.Import(pick.FileName);
            Build();
            Say($"Imported. Click Apply on \"{Path.GetFileNameWithoutExtension(file)}\" to use it.");
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            Say(ex is InvalidDataException ? ex.Message : "That file is not a Lumen theme.");
        }
    }

    private void Export()
    {
        if (ThemeManager.ActiveFile is not { } file) return;
        var save = new SaveFileDialog { Title = "Export theme", Filter = "Lumen theme (*.json)|*.json", FileName = file };
        if (save.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            File.Copy(ThemeManager.PathOf(file), save.FileName, overwrite: true);
            Say("Exported. Share the file, anyone can import it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Say("Could not save there. Try another folder.");
        }
    }

    private void Say(string text)
    {
        _status.Text = text;
        _status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}

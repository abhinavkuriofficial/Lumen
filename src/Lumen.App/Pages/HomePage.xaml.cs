using System.Windows;
using System.Windows.Controls;
using Lumen.Core.Controls;
using Lumen.Core.Desktop;
using Lumen.Core.Diagnostics;
using Lumen.Core.Theming;

namespace Lumen.App.Pages;

/// <summary>Home: memory (measured only when you click), Game Mode, quick toggles and the current theme.</summary>
public partial class HomePage : UserControl
{
    private bool _syncing;

    public HomePage()
    {
        InitializeComponent();
        // Listen only while the page is on screen (no leaks when it is hidden).
        Unloaded += (_, _) =>
        {
            App.ModulesChanged -= Refresh;
            GameMode.Changed -= OnGameModeChanged;
            ThemeEngine.ThemeChanged -= OnThemeChanged;
        };
        Loaded += (_, _) =>
        {
            App.ModulesChanged += Refresh;
            GameMode.Changed += OnGameModeChanged;
            ThemeEngine.ThemeChanged += OnThemeChanged;
            Refresh();
        };
        Refresh();
    }

    /// <summary>Show the current state of everything on this page.</summary>
    public void Refresh()
    {
        _syncing = true;
        GameToggle.IsChecked = GameMode.Enabled;
        UpdateGameStatus();

        Quick.Children.Clear();
        foreach (var id in new[] { "dock", "motion", "widgets" })
            Quick.Children.Add(QuickTile(ModuleCatalog.Get(id)));

        ShowTheme();
        _syncing = false;
    }

    private FrameworkElement QuickTile(ModuleCatalog.Info m)
    {
        bool on = App.Modules.IsEnabled(m.Id);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(ModuleCatalog.IconTile(m.Icon, on));
        var words = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(ModuleCatalog.Text(m.Name, "Lumen.Text.Body"));
        words.Children.Add(ModuleCatalog.Text(on ? "On" : "Off", "Lumen.Text.Caption"));
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        var toggle = ModuleCatalog.Toggle(m);
        Grid.SetColumn(toggle, 2);
        grid.Children.Add(toggle);
        return new GlassCard { Content = grid, Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 10, 10) };
    }

    private void ShowTheme()
    {
        if (ThemeEngine.Current is not { } theme) return;
        ThemePreview.Content = ThemeCard.Preview(theme, 150, 84);
        ThemeName.Text = theme.Name;
        ThemeMode.Text = ThemeManager.Mode switch
        {
            Lumen.Core.Theming.ThemeMode.System => "Follows Windows (light or dark)",
            Lumen.Core.Theming.ThemeMode.Light => "Light mode",
            _ => "Dark mode",
        };
    }

    private void OnThemeChanged(ThemeDefinition _) => ShowTheme();

    private void OnGameModeChanged(bool _) => Dispatcher.BeginInvoke(UpdateGameStatus);

    private void UpdateGameStatus()
    {
        GameStatus.Text = !GameMode.Enabled
            ? "Off. Lumen stays on screen during games."
            : GameMode.IsActive
                ? "A game is running. The dock, widgets and animations are resting."
                : "Waiting. When a game or video goes fullscreen, Lumen steps aside.";
    }

    private void GameToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        App.SetGameMode(GameToggle.IsChecked == true);
        UpdateGameStatus();
    }

    private void Measure_Click(object sender, RoutedEventArgs e)
    {
        RamValue.Text = $"{MemoryMeter.GetPrivateWorkingSetMb():0}";
        RamNote.Text = $"Measured at {DateTime.Now:t}. Click again to check later.";
    }

    private void ChangeTheme_Click(object sender, RoutedEventArgs e) =>
        (Window.GetWindow(this) as ThemePreviewWindow)?.Go("themes");
}

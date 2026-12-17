using System.Windows;

namespace Lumen.App;

/// <summary>
/// The "Can Lumen draw on your desktop?" screen. Shown the first time Lumen opens,
/// and again whenever the user turns on a feature that draws outside Lumen's own window
/// without having said yes yet. The answer is saved in app.json.
/// </summary>
public partial class PermissionWindow : Window
{
    public PermissionWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Ask the user (only if they have not already said yes).
    /// Returns true when Lumen may draw on the desktop.
    /// </summary>
    public static bool EnsureGranted(Window? owner)
    {
        if (App.Settings.DesktopPermissionGiven) return true;

        var dialog = new PermissionWindow();
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        bool allowed = dialog.ShowDialog() == true;
        if (allowed)
        {
            App.Settings.DesktopPermissionGiven = true;
            App.Settings.Save();
            StartupRegistration.Set(dialog.StartupCheck.IsChecked == true);
        }
        return allowed;
    }

    private void Allow_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void NotNow_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}

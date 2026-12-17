using System.Windows;
using System.Windows.Controls;
using Lumen.Core.Controls;

namespace Lumen.App.Pages;

/// <summary>
/// Widget options. Lumen.Widgets types are only touched while the module is on
/// (same rule as Dock and Motion), so its DLL stays unloaded while widgets are off.
/// </summary>
public partial class WidgetsPage : UserControl
{
    private bool _syncing;

    public WidgetsPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            App.ModulesChanged -= Sync;
            App.ModulesChanged += Sync;
            Sync();
        };
        Unloaded += (_, _) => App.ModulesChanged -= Sync;
    }

    private void Sync()
    {
        _syncing = true;
        bool on = App.Modules.IsEnabled("widgets");
        WidgetsToggle.IsChecked = on;
        Options.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        MoreOptions.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) ReadSettings();
        _syncing = false;
    }

    private static Lumen.Widgets.WidgetsModule Module => App.Modules.Get<Lumen.Widgets.WidgetsModule>("widgets")!;

    private void ReadSettings()
    {
        var s = Module.Settings;
        ClockOn.IsChecked = s.Clock.Enabled;
        CalendarOn.IsChecked = s.Calendar.Enabled;
        StatsOn.IsChecked = s.Stats.Enabled;
        (s.ClockStyle switch
        {
            Lumen.Widgets.ClockStyle.Analog => StyleAnalog,
            Lumen.Widgets.ClockStyle.Minimal => StyleMinimal,
            _ => StyleDigital,
        }).IsChecked = true;
        (s.Use24Hour ? Hour24 : Hour12).IsChecked = true;
        (s.Size switch { Lumen.Widgets.WidgetSize.S => SizeS, Lumen.Widgets.WidgetSize.L => SizeL, _ => SizeM }).IsChecked = true;
        ShowDate.IsChecked = s.ShowDate;
        LockToggle.IsChecked = s.LockPositions;
        GameHideToggle.IsChecked = s.HideInGameMode;
        GlassSlider.Value = s.GlassOpacity;
        CornerSlider.Value = s.CornerRadius;
    }

    private void WidgetsToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded) return;
        App.SetModule("widgets", WidgetsToggle.IsChecked == true); // raises ModulesChanged -> Sync
    }

    private void Widget_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded || !App.Modules.IsEnabled("widgets")) return;
        if (sender is LumenToggle { Tag: string tag } toggle && Enum.TryParse(tag, out Lumen.Widgets.WidgetKind kind))
            Module.SetEnabled(kind, toggle.IsChecked == true);
    }

    /// <summary>Change only the option that was clicked (its own Tag), then redraw the widgets.</summary>
    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded || !App.Modules.IsEnabled("widgets")) return;
        var s = Module.Settings;
        if (sender == ShowDate) s.ShowDate = ShowDate.IsChecked == true;
        else if (sender == LockToggle) s.LockPositions = LockToggle.IsChecked == true;
        else if (sender == GameHideToggle) s.HideInGameMode = GameHideToggle.IsChecked == true;
        else if (sender is RadioButton { Tag: string tag } radio)
        {
            switch (radio.GroupName)
            {
                case "ClockStyle" when Enum.TryParse(tag, out Lumen.Widgets.ClockStyle style): s.ClockStyle = style; break;
                case "HourFormat": s.Use24Hour = tag == "24"; break;
                case "WidgetSize" when Enum.TryParse(tag, out Lumen.Widgets.WidgetSize size): s.Size = size; break;
                default: return;
            }
        }
        Module.ApplySettings();
    }

    // Sliders apply once, when you let go (widgets redraw once, not on every pixel).
    private void Slider_Commit(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded || !App.Modules.IsEnabled("widgets")) return;
        var s = Module.Settings;
        s.GlassOpacity = GlassSlider.Value;
        s.CornerRadius = Math.Round(CornerSlider.Value);
        Module.ApplySettings();
    }
}

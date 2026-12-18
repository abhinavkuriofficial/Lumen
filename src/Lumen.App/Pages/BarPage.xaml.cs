using System.Windows;
using System.Windows.Controls;

namespace Lumen.App.Pages;

/// <summary>
/// Bar options. Lumen.Bar types are only touched while the module is on,
/// so its DLL stays unloaded while the Bar is off.
/// </summary>
public partial class BarPage : UserControl
{
    private bool _syncing;

    public BarPage()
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

    private static Lumen.Bar.BarModule Module => App.Modules.Get<Lumen.Bar.BarModule>("bar")!;

    private void Sync()
    {
        _syncing = true;
        bool on = App.Modules.IsEnabled("bar");
        BarToggle.IsChecked = on;
        Options.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ResetButton.Visibility = Options.Visibility;
        if (on) ReadSettings();
        _syncing = false;
    }

    private void ReadSettings()
    {
        var s = Module.Settings;
        (s.Height switch { Lumen.Bar.BarHeight.Thin => HThin, Lumen.Bar.BarHeight.Tall => HTall, _ => HNormal }).IsChecked = true;
        (s.Style == Lumen.Bar.BarStyle.Solid ? SSolid : SGlass).IsChecked = true;
        ReserveOn.IsChecked = s.ReserveSpace;
        AppOn.IsChecked = s.ShowAppName;
        SearchOn.IsChecked = s.ShowSearch;
        NetOn.IsChecked = s.ShowNetwork;
        BatteryOn.IsChecked = s.ShowBattery;
        DateOn.IsChecked = s.ShowDate;
        H24On.IsChecked = s.Use24Hour;
        SearchHint.Text = App.Modules.IsEnabled("spot")
            ? "Opens Spot, the quick search."
            : "Opens Spot. Turn Spot on to see this button.";
    }

    private void BarToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded) return;
        App.SetModule("bar", BarToggle.IsChecked == true); // raises ModulesChanged -> Sync
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded || !App.Modules.IsEnabled("bar")) return;
        var s = Module.Settings;
        if (sender is RadioButton { GroupName: "BarHeight", Tag: string h } && Enum.TryParse(h, out Lumen.Bar.BarHeight height)) s.Height = height;
        else if (sender is RadioButton { GroupName: "BarStyle", Tag: string st } && Enum.TryParse(st, out Lumen.Bar.BarStyle style)) s.Style = style;
        else if (sender == ReserveOn) s.ReserveSpace = ReserveOn.IsChecked == true;
        else if (sender == AppOn) s.ShowAppName = AppOn.IsChecked == true;
        else if (sender == SearchOn) s.ShowSearch = SearchOn.IsChecked == true;
        else if (sender == NetOn) s.ShowNetwork = NetOn.IsChecked == true;
        else if (sender == BatteryOn) s.ShowBattery = BatteryOn.IsChecked == true;
        else if (sender == DateOn) s.ShowDate = DateOn.IsChecked == true;
        else if (sender == H24On) s.Use24Hour = H24On.IsChecked == true;
        else return;
        Module.ApplySettings();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Modules.IsEnabled("bar")) return;
        Module.Settings.Reset();
        Module.ApplySettings();
        Sync();
    }
}

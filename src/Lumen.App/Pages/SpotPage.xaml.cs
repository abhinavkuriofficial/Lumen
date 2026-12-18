using System.Windows;
using System.Windows.Controls;

namespace Lumen.App.Pages;

/// <summary>
/// Spot options. Lumen.Spot types are only touched while the module is on,
/// so its DLL stays unloaded while Spot is off.
/// </summary>
public partial class SpotPage : UserControl
{
    private bool _syncing;

    public SpotPage()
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

    private static Lumen.Spot.SpotModule Module => App.Modules.Get<Lumen.Spot.SpotModule>("spot")!;

    private void Sync()
    {
        _syncing = true;
        bool on = App.Modules.IsEnabled("spot");
        SpotToggle.IsChecked = on;
        Options.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        TryRow.Visibility = Options.Visibility;
        ResetButton.Visibility = Options.Visibility;
        if (on) ReadSettings();
        else KeyHint.Text = "Turn it on, then press Alt + Space anywhere.";
        _syncing = false;
    }

    private void ReadSettings()
    {
        var s = Module.Settings;
        (s.Hotkey switch
        {
            Lumen.Spot.SpotHotkey.CtrlSpace => KeyCtrl,
            Lumen.Spot.SpotHotkey.AltShiftSpace => KeyAltShift,
            _ => KeyAlt,
        }).IsChecked = true;
        AppsOn.IsChecked = s.SearchApps;
        FilesOn.IsChecked = s.SearchFiles;
        MathOn.IsChecked = s.Calculator;
        ClipOn.IsChecked = s.ClipboardHistory;
        (s.MaxResults <= 5 ? Max5 : s.MaxResults >= 12 ? Max12 : Max8).IsChecked = true;
        ShowKeyState();
    }

    private void ShowKeyState()
    {
        var key = Lumen.Spot.SpotSettings.HotkeyText(Module.Settings.Hotkey);
        KeyHint.Text = $"Press {key} anywhere to open it.";
        KeyStatus.Text = Module.HotkeyWorks
            ? $"{key} is ready."
            : $"Another app already uses {key}. Pick a different shortcut below.";
        KeyStatus.SetResourceReference(TextBlock.ForegroundProperty, Module.HotkeyWorks ? "Lumen.Brush.TextSecondary" : "Lumen.Brush.Warning");
    }

    private void SpotToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded) return;
        App.SetModule("spot", SpotToggle.IsChecked == true); // raises ModulesChanged -> Sync
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded || !App.Modules.IsEnabled("spot")) return;
        var s = Module.Settings;
        if (sender == AppsOn) s.SearchApps = AppsOn.IsChecked == true;
        else if (sender == FilesOn) s.SearchFiles = FilesOn.IsChecked == true;
        else if (sender == MathOn) s.Calculator = MathOn.IsChecked == true;
        else if (sender == ClipOn) s.ClipboardHistory = ClipOn.IsChecked == true;
        else if (sender is RadioButton { GroupName: "SpotKey", Tag: string key } && Enum.TryParse(key, out Lumen.Spot.SpotHotkey hk)) s.Hotkey = hk;
        else if (sender is RadioButton { GroupName: "SpotMax", Tag: string max } && int.TryParse(max, out int n)) s.MaxResults = n;
        else return;
        Module.ApplySettings();
        ShowKeyState();
        App.RefreshBar();
    }

    private void Try_Click(object sender, RoutedEventArgs e)
    {
        if (App.Modules.IsEnabled("spot")) Module.Open();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (App.Modules.IsEnabled("spot")) Module.ClearClipboardHistory();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Modules.IsEnabled("spot")) return;
        Module.Settings.Reset();
        Module.ApplySettings();
        Sync();
    }
}

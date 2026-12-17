using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lumen.Core.Controls;

namespace Lumen.App.Pages;

/// <summary>
/// Pill options. Lumen.Pill types are only touched while the module is on
/// (same rule as Widgets), so its DLL stays unloaded while the Pill is off.
/// </summary>
public partial class PillPage : UserControl
{
    private static readonly string[] Accents = { "", "#5EE7FF", "#8B7BFF", "#FF8AD8", "#5CF2B0", "#FFC857" };
    private bool _syncing;
    private Action? _timerHandler;

    public PillPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            App.ModulesChanged -= Sync;
            App.ModulesChanged += Sync;
            Sync();
        };
        Unloaded += (_, _) =>
        {
            App.ModulesChanged -= Sync;
            Unhook();
        };
    }

    private void Sync()
    {
        _syncing = true;
        bool on = App.Modules.IsEnabled("pill");
        PillToggle.IsChecked = on;
        Options.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ResetButton.Visibility = Options.Visibility;
        Unhook();
        if (on)
        {
            ReadSettings();
            HookTimer();
        }
        _syncing = false;
    }

    private static Lumen.Pill.PillModule Module => App.Modules.Get<Lumen.Pill.PillModule>("pill")!;

    private void ReadSettings()
    {
        var s = Module.Settings;
        MusicOn.IsChecked = s.ShowMusic;
        TimerOn.IsChecked = s.ShowTimer;
        ChargingOn.IsChecked = s.ShowCharging;
        (s.Position switch { Lumen.Pill.PillPosition.Left => PosLeft, Lumen.Pill.PillPosition.Right => PosRight, _ => PosCenter }).IsChecked = true;
        (s.Size == Lumen.Pill.PillSize.Comfortable ? SizeComfortable : SizeCompact).IsChecked = true;
        (s.ExpandOn == Lumen.Pill.PillExpand.Click ? ExpandClick : ExpandHover).IsChecked = true;
        (s.Style == Lumen.Pill.PillStyle.Glass ? StyleGlass : StyleSolid).IsChecked = true;
        CollapseSlider.Value = s.AutoCollapseSeconds;
        CollapseValue.Text = $"{s.AutoCollapseSeconds:0} s";
        BuildAccents(s.Accent);
    }

    // ---------- accent dots ----------

    private void BuildAccents(string selected)
    {
        AccentRow.Children.Clear();
        foreach (var hex in Accents)
        {
            var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Cursor = Cursors.Hand };
            if (hex.Length == 0) dot.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.AccentGradient");
            else dot.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

            var ring = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(3, 0, 0, 0),
                BorderThickness = new Thickness(2), Child = dot, Background = Brushes.Transparent, Tag = hex,
            };
            if (hex == selected) ring.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.TextPrimary");
            else ring.BorderBrush = Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(ring, hex.Length == 0 ? "Theme accent" : $"Accent {hex}");
            ring.MouseLeftButtonUp += (_, _) =>
            {
                if (!App.Modules.IsEnabled("pill")) return;
                Module.Settings.Accent = hex;
                Module.ApplySettings();
                BuildAccents(hex);
            };
            AccentRow.Children.Add(ring);
        }
    }

    // ---------- timer ----------

    private void HookTimer()
    {
        var module = Module;
        _timerHandler = () => Dispatcher.BeginInvoke(ShowTimerState);
        module.TimerChanged += _timerHandler;
        ShowTimerState();
    }

    private void Unhook()
    {
        if (_timerHandler is not null && App.Modules.IsEnabled("pill")) Module.TimerChanged -= _timerHandler;
        _timerHandler = null;
    }

    private void ShowTimerState()
    {
        if (!App.Modules.IsEnabled("pill")) return;
        bool running = Module.TimerRunning;
        TimerStart.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        TimerRunning.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        TimerTitle.Text = running ? "Timer running" : "Start a timer";
        TimerHint.Text = running ? "Watch it in the Pill. Hover the Pill for pause, +5 min and stop." : "It counts down in the Pill and plays a soft sound at the end.";
        PauseButton.Content = Module.TimerPaused ? "Resume" : "Pause";
    }

    private void Timer_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Modules.IsEnabled("pill") || sender is not FrameworkElement { Tag: string tag } || !int.TryParse(tag, out int minutes)) return;
        if (TimerOn.IsChecked != true)
        {
            TimerOn.IsChecked = true; // starting a timer means the user wants to see it
        }
        Module.StartTimer(minutes);
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (App.Modules.IsEnabled("pill")) Module.PauseResumeTimer();
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (App.Modules.IsEnabled("pill")) Module.StopTimer();
    }

    // ---------- options ----------

    private void PillToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded) return;
        App.SetModule("pill", PillToggle.IsChecked == true); // raises ModulesChanged -> Sync
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded || !App.Modules.IsEnabled("pill")) return;
        var s = Module.Settings;
        if (sender == MusicOn) s.ShowMusic = MusicOn.IsChecked == true;
        else if (sender == TimerOn) s.ShowTimer = TimerOn.IsChecked == true;
        else if (sender == ChargingOn) s.ShowCharging = ChargingOn.IsChecked == true;
        else if (sender is RadioButton { Tag: string tag } radio)
        {
            switch (radio.GroupName)
            {
                case "PillPos" when Enum.TryParse(tag, out Lumen.Pill.PillPosition p): s.Position = p; break;
                case "PillSize" when Enum.TryParse(tag, out Lumen.Pill.PillSize z): s.Size = z; break;
                case "PillExpand" when Enum.TryParse(tag, out Lumen.Pill.PillExpand x): s.ExpandOn = x; break;
                case "PillStyle" when Enum.TryParse(tag, out Lumen.Pill.PillStyle st): s.Style = st; break;
                default: return;
            }
            Module.ApplySettings();
            Module.PreviewIfHidden(); // a look change: show it right away
            return;
        }
        Module.ApplySettings();
    }

    private void CollapseSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CollapseValue is not null) CollapseValue.Text = $"{Math.Round(e.NewValue):0} s";
    }

    private void Slider_Commit(object sender, RoutedEventArgs e)
    {
        if (_syncing || !IsLoaded || !App.Modules.IsEnabled("pill")) return;
        Module.Settings.AutoCollapseSeconds = Math.Round(CollapseSlider.Value);
        Module.ApplySettings();
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (App.Modules.IsEnabled("pill")) Module.Preview();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Modules.IsEnabled("pill")) return;
        Module.Settings.Reset();
        Module.ApplySettings();
        Sync();
    }
}

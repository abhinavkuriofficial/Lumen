using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lumen.Blur;
using Lumen.Core.Diagnostics;
using Lumen.Core.Theming;

namespace Lumen.App;

/// <summary>
/// Lumen's settings window. Tools are listed on the left; the chosen tool's options show on the right.
/// </summary>
public partial class ThemePreviewWindow : Window
{
    private BackdropKind _material = BackdropKind.Acrylic;
    private CornerKind _corners = CornerKind.Round;

    public ThemePreviewWindow()
    {
        InitializeComponent();

#if !DEBUG
        // Developer tool (theme reload) does not exist in the Release build.
        DevTools.Visibility = Visibility.Collapsed;
#endif

        // The window handle exists from here on, so Windows can add the backdrop.
        SourceInitialized += (_, _) => ApplyGlass();

        // Theme or effects level changed: refresh the backdrop (dark/light, blur on/off).
        ThemeEngine.ThemeChanged += OnThemeChanged;
        Effects.Changed += ApplyGlass;
        Closed += (_, _) =>
        {
            ThemeEngine.ThemeChanged -= OnThemeChanged;
            Effects.Changed -= ApplyGlass;
        };
        ReadLookIntoUi();
        ReadGlassIntoUi();
        NavHome.IsChecked = true;

        // A module switched on or off anywhere (Home, a module page, permission screen): show it everywhere.
        App.ModulesChanged += OnModulesChanged;
        Closed += (_, _) => App.ModulesChanged -= OnModulesChanged;

        Loaded += (_, _) =>
        {
            // Dock options reflect the saved dock settings (the dock starts right after this window).
            Dispatcher.BeginInvoke(SyncDockUi, DispatcherPriority.Loaded);
            Dispatcher.BeginInvoke(SyncMotionUi, DispatcherPriority.Loaded);
        };
    }

    private static BlurModule? Blur => App.Modules.Get<BlurModule>("blur");

    private bool IsDarkTheme => ThemeEngine.Current?.Mode != "light";

    /// <summary>Ask the Blur module for the current material and corner choice.</summary>
    private void ApplyGlass()
    {
        // Lite mode or Windows' own "Transparency effects" off: solid look, no blur.
        var glassOn = GlassToggle.IsChecked == true && Effects.BlurOn;
        Blur?.ApplyBackdrop(this, glassOn ? _material : BackdropKind.None, IsDarkTheme);
        Blur?.ApplyCorners(this, _corners);

        // Without glass, use the solid theme background instead of the see-through tint.
        if (glassOn) ApplyGlassTint();
        else RootTint.SetResourceReference(Panel.BackgroundProperty, "Lumen.Brush.Background");
        GlassOptions.IsEnabled = glassOn;
        MaterialTrack.IsEnabled = glassOn && BlurModule.SupportsSystemBackdrop;
        GlassToggle.IsEnabled = Effects.BlurOn;
        GlassHint.Text = Effects.BlurOn ? "Off = solid and calm." : "Turned off by Lite effects or Windows transparency settings.";
    }

    /// <summary>The theme's tint color, with the strength the user picked on the slider.</summary>
    private void ApplyGlassTint()
    {
        if (TryFindResource("Lumen.Color.WindowTint") is not Color c) return;
        c.A = (byte)Math.Round(Math.Clamp(App.Settings.GlassTint, 0, 1) * 255);
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        RootTint.Background = brush;
    }

    private bool GlassActive => GlassToggle.IsChecked == true && Effects.BlurOn;

    private void OnThemeChanged(ThemeDefinition theme) => ApplyGlass();

    // ---------- Theme and effects ----------

    private bool _syncingLook;

    private void ReadLookIntoUi()
    {
        _syncingLook = true;
        (ThemeManager.Mode switch
        {
            ThemeMode.Dark => ThemeDark,
            ThemeMode.Light => ThemeLight,
            _ => ThemeSystem,
        }).IsChecked = true;
        (Effects.Mode switch
        {
            EffectsMode.Full => EffectsFull,
            EffectsMode.Lite => EffectsLite,
            _ => EffectsAuto,
        }).IsChecked = true;
        UpdateDeviceText();
        StartupToggle.IsChecked = StartupRegistration.IsEnabled;
        _syncingLook = false;
    }

    /// <summary>Re-read settings that another window may have changed (permission screen).</summary>
    internal void RefreshLook() => ReadLookIntoUi();

    private void StartupToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingLook || !IsLoaded) return;
        StartupRegistration.Set(StartupToggle.IsChecked == true);
        ReadLookIntoUi(); // show what Windows actually has now
    }

    private void UpdateDeviceText()
    {
        DeviceText.Text = Effects.Mode switch
        {
            EffectsMode.Auto => Effects.IsLite ? "Auto: this PC gets Lite." : "Auto: this PC gets Full.",
            EffectsMode.Lite => "No blur or animations. Best for older PCs.",
            _ => "Blur and smooth animations.",
        };
        DeviceText.ToolTip = Effects.DeviceSummary;
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingLook || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out ThemeMode mode)) return;
        App.Settings.ThemeMode = mode;
        App.Settings.Save();
        ThemeManager.SetMode(mode);
    }

    private void Effects_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingLook || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out EffectsMode mode)) return;
        App.SetEffects(mode);
        UpdateDeviceText();
        SyncDockUi();
        SyncMotionUi();
    }

    // ---------- glass options (saved, so they come back next time) ----------

    private bool _syncingGlass;

    private void ReadGlassIntoUi()
    {
        var s = App.Settings;
        _syncingGlass = true;
        _material = Enum.TryParse(s.GlassMaterial, out BackdropKind m) && m != BackdropKind.None ? m : BackdropKind.Acrylic;
        _corners = Enum.TryParse(s.WindowCorners, out CornerKind k) ? k : CornerKind.Round;
        GlassToggle.IsChecked = s.GlassEnabled;
        (_material switch { BackdropKind.Mica => MatMica, BackdropKind.MicaAlt => MatMicaAlt, _ => MatAcrylic }).IsChecked = true;
        (_corners switch { CornerKind.SmallRound => CornSmall, CornerKind.Square => CornSquare, _ => CornRound }).IsChecked = true;
        GlassTintSlider.Value = Math.Clamp(s.GlassTint, GlassTintSlider.Minimum, GlassTintSlider.Maximum);
        _syncingGlass = false;
    }

    private void GlassToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingGlass) return;
        App.Settings.GlassEnabled = GlassToggle.IsChecked == true;
        App.Settings.Save();
        if (IsLoaded) ApplyGlass();
    }

    private void Material_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && Enum.TryParse(tag, out BackdropKind kind))
        {
            _material = kind;
            if (_syncingGlass) return;
            App.Settings.GlassMaterial = tag;
            App.Settings.Save();
            if (IsLoaded) ApplyGlass();
        }
    }

    private void Corners_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && Enum.TryParse(tag, out CornerKind kind))
        {
            _corners = kind;
            if (_syncingGlass) return;
            App.Settings.WindowCorners = tag;
            App.Settings.Save();
            if (IsLoaded) ApplyGlass();
        }
    }

    // Slider: the tint follows the knob live (cheap), and is saved once when you let go.
    private void GlassTint_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // Skip the change WPF raises while building the window (value snapping to Minimum).
        if (_syncingGlass || !IsLoaded) return;
        App.Settings.GlassTint = e.NewValue;
        if (IsLoaded && GlassActive) ApplyGlassTint();
    }

    private void GlassTint_Commit(object sender, RoutedEventArgs e)
    {
        if (!_syncingGlass) App.Settings.Save();
    }

    // ---------- side navigation ----------

    private void OnModulesChanged()
    {
        SyncDockUi();
        SyncMotionUi();
        ReadLookIntoUi(); // the permission screen may have switched "Start with Windows"
    }

    // Pages built on first visit, then kept.
    private readonly Dictionary<RadioButton, FrameworkElement> _lazyPages = new();

    /// <summary>Open a page by name (used by the "Change" link on Home).</summary>
    internal void Go(string page)
    {
        (page switch
        {
            "themes" => NavThemes,
            "hub" => NavHub,
            "widgets" => NavWidgets,
            "pill" => NavPill,
            "spot" => NavSpot,
            "bar" => NavBar,
            "dock" => NavDock,
            "motion" => NavMotion,
            "glass" => NavGlass,
            "general" => NavGeneral,
            _ => NavHome,
        }).IsChecked = true;
    }

    private FrameworkElement? LazyPage(RadioButton nav)
    {
        if (nav != NavHome && nav != NavThemes && nav != NavWidgets && nav != NavPill && nav != NavSpot && nav != NavBar && nav != NavHub) return null;
        if (!_lazyPages.TryGetValue(nav, out var page))
        {
            page = nav == NavHome ? new global::Lumen.App.Pages.HomePage()
                : nav == NavThemes ? new global::Lumen.App.Pages.ThemesPage()
                : nav == NavPill ? new global::Lumen.App.Pages.PillPage()
                : nav == NavSpot ? new global::Lumen.App.Pages.SpotPage()
                : nav == NavBar ? new global::Lumen.App.Pages.BarPage()
                : nav == NavHub ? new global::Lumen.App.Pages.HubPage()
                : new global::Lumen.App.Pages.WidgetsPage();
            _lazyPages[nav] = page;
        }
        return page;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton nav) return;
        FrameworkElement page;
        if (LazyPage(nav) is { } lazy)
        {
            PageHost.Content = lazy;
            page = PageHost;
        }
        else
        {
            PageHost.Content = null; // the hidden lazy page stops listening for events
            page = nav == NavGlass ? PageGlass : nav == NavDock ? PageDock : nav == NavMotion ? PageMotion : PageGeneral;
        }
        foreach (var p in new FrameworkElement[] { PageHost, PageGeneral, PageGlass, PageDock, PageMotion })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
        (Pages.Parent as ScrollViewer)?.ScrollToTop();

        // New page slides up a little and fades in. Lite effects: it just appears.
        if (!IsLoaded || !Effects.AnimationsOn) return;
        var duration = TryFindResource("Lumen.Duration.Base") is Duration d ? d : new Duration(TimeSpan.FromMilliseconds(220));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        PageSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, duration) { EasingFunction = ease });
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
    }

    // ---------- export and import ----------

    private Lumen.Core.Settings.SettingsTransfer.Bundle? _pendingImport;

    private void ExportSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export Lumen settings",
            FileName = $"Lumen settings {DateTime.Now:yyyy-MM-dd}",
            DefaultExt = Lumen.Core.Settings.SettingsTransfer.Extension,
            Filter = "Lumen settings (*.lumen)|*.lumen",
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            // Save anything still open on screen first, so the file has the latest values.
            App.Settings.Save();
            int parts = Lumen.Core.Settings.SettingsTransfer.Export(dialog.FileName);
            ShowTransferStatus($"Saved {parts} parts of your setup to {System.IO.Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            ShowTransferStatus("Could not save there. Try another folder.");
        }
    }

    private void ImportSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import Lumen settings",
            Filter = "Lumen settings (*.lumen)|*.lumen",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true) return;

        _pendingImport = Lumen.Core.Settings.SettingsTransfer.Read(dialog.FileName, out var error);
        if (_pendingImport is null)
        {
            ImportConfirm.Visibility = Visibility.Collapsed;
            ShowTransferStatus(error);
            return;
        }
        var when = _pendingImport.Exported is { } d ? $" (saved {d:d MMM yyyy})" : "";
        ImportSummary.Text = $"{System.IO.Path.GetFileName(dialog.FileName)}{when} has: {string.Join(", ", _pendingImport.Labels)}.";
        TransferStatus.Visibility = Visibility.Collapsed;
        ImportConfirm.Visibility = Visibility.Visible;
    }

    private void ImportApply_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingImport is null) return;
        try
        {
            Lumen.Core.Settings.SettingsTransfer.Stage(_pendingImport);
            App.RestartToApplyImport();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Lumen.Core.Settings.SettingsTransfer.DiscardPending();
            ShowTransferStatus("Could not apply the file. Nothing was changed.");
        }
    }

    private void ImportCancel_Click(object sender, RoutedEventArgs e)
    {
        _pendingImport = null;
        ImportConfirm.Visibility = Visibility.Collapsed;
    }

    private void ShowTransferStatus(string text)
    {
        TransferStatus.Text = text;
        TransferStatus.Visibility = Visibility.Visible;
    }

    // ---------- RAM (only when the user clicks) ----------

    private void UpdateRam()
    {
        var mb = MemoryMeter.GetPrivateWorkingSetMb();
        RamText.Text = $"Lumen is using {mb:0} MB";
    }

    private void Measure_Click(object sender, RoutedEventArgs e) => UpdateRam();

    /// <summary>Edit a theme JSON next to Lumen.exe, click this, and see it change live.</summary>
    private void ReloadTheme_Click(object sender, RoutedEventArgs e)
    {
#if DEBUG
        ThemeManager.Reload(); // a broken file falls back to built-in values and is logged
#endif
    }

    // ---------- Dock options ----------
    // Note: code that touches Lumen.Dock types lives only in methods that run when the
    // dock is ON, so Lumen.Dock.dll is never loaded while the dock is off.

    private bool _syncingDockUi;

    /// <summary>Show the dock's saved settings in the option controls.</summary>
    internal void SyncDockUi()
    {
        _syncingDockUi = true;
        bool on = App.Modules.IsEnabled("dock");
        DockToggle.IsChecked = on;
        DockOptions.IsEnabled = on;
        DockOptions.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) ReadDockSettingsIntoUi();
        _syncingDockUi = false;
    }

    private void ReadDockSettingsIntoUi()
    {
        var s = App.Modules.Get<Lumen.Dock.DockModule>("dock")!.Settings;
        (s.IconShape switch
        {
            Lumen.Dock.DockIconShape.Original => ShapeOriginal,
            Lumen.Dock.DockIconShape.Circle => ShapeCircle,
            Lumen.Dock.DockIconShape.Square => ShapeSquare,
            _ => ShapeRounded,
        }).IsChecked = true;
        (s.IconSize <= 44 ? Size40 : s.IconSize >= 56 ? Size60 : Size48).IsChecked = true;
        (s.Magnification <= 1.05 ? Mag10 : s.Magnification < 1.6 ? Mag14 : Mag18).IsChecked = true;
        BounceToggle.IsChecked = s.BounceOnLaunch;
        AutoHideToggle.IsChecked = s.AutoHide;
        StartToggle.IsChecked = s.ShowStart;
        OpenAppsToggle.IsChecked = s.ShowOpenApps;
        TaskbarToggle.IsChecked = s.HideTaskbar;
        DockGlassSlider.Value = Math.Clamp(s.BackgroundOpacity, DockGlassSlider.Minimum, DockGlassSlider.Maximum);
    }

    // Dock glass: applied when you let go of the slider (the dock redraws once, not on every pixel).
    private void DockGlass_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) { }

    private void DockGlass_Commit(object sender, RoutedEventArgs e)
    {
        if (_syncingDockUi || !IsLoaded || !App.Modules.IsEnabled("dock")) return;
        var dock = App.Modules.Get<Lumen.Dock.DockModule>("dock")!;
        if (Math.Abs(dock.Settings.BackgroundOpacity - DockGlassSlider.Value) < 0.001) return;
        dock.Settings.BackgroundOpacity = DockGlassSlider.Value;
        dock.ApplySettings();
    }

    private void DockToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingDockUi || !IsLoaded) return;
        // Asks for permission first if needed; ModulesChanged then refreshes this page.
        App.SetModule("dock", DockToggle.IsChecked == true);
    }

    private void DockOption_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingDockUi || !IsLoaded || !App.Modules.IsEnabled("dock")) return;
        ApplyDockOption(sender);
    }

    /// <summary>
    /// Change only the option that was clicked, using the clicked control's own Tag.
    /// (Reading every radio button here is unreliable: WPF raises "Checked" on the new
    /// choice before it unchecks the old one.)
    /// </summary>
    private void ApplyDockOption(object sender)
    {
        var dock = App.Modules.Get<Lumen.Dock.DockModule>("dock")!;
        var s = dock.Settings;
        var inv = System.Globalization.CultureInfo.InvariantCulture;

        if (sender == BounceToggle)
        {
            s.BounceOnLaunch = BounceToggle.IsChecked == true;
        }
        else if (sender == StartToggle)
        {
            s.ShowStart = StartToggle.IsChecked == true;
        }
        else if (sender == OpenAppsToggle)
        {
            s.ShowOpenApps = OpenAppsToggle.IsChecked == true;
        }
        else if (sender == AutoHideToggle)
        {
            s.AutoHide = AutoHideToggle.IsChecked == true;
        }
        else if (sender == TaskbarToggle)
        {
            s.HideTaskbar = TaskbarToggle.IsChecked == true;
        }
        else if (sender is RadioButton { Tag: string tag } radio)
        {
            switch (radio.GroupName)
            {
                case "Shape" when Enum.TryParse(tag, out Lumen.Dock.DockIconShape shape):
                    s.IconShape = shape;
                    break;
                case "Size":
                    s.IconSize = double.Parse(tag, inv);
                    break;
                case "Mag":
                    s.Magnification = double.Parse(tag, inv);
                    break;
                default:
                    return;
            }
        }
        dock.ApplySettings();
    }

    // ---------- Motion options ----------
    // Same rule as the dock: Lumen.Motion types are only touched while Motion is on.

    private bool _syncingMotionUi;

    internal void SyncMotionUi()
    {
        _syncingMotionUi = true;
        bool on = App.Modules.IsEnabled("motion");
        MotionToggle.IsChecked = on;
        MotionToggle.IsEnabled = Effects.AnimationsOn || on;
        MotionOptions.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) ReadMotionSettingsIntoUi();
        if (!Effects.AnimationsOn)
            MotionHint.Text = "Paused: Lite effects or Windows' \"Animation effects\" setting is off.";
        _syncingMotionUi = false;
    }

    private void ReadMotionSettingsIntoUi()
    {
        var s = App.Modules.Get<Lumen.Motion.MotionModule>("motion")!.Settings;
        (s.Style switch
        {
            Lumen.Motion.MotionStyle.Swoop => MotionSwoop,
            Lumen.Motion.MotionStyle.Zoom => MotionZoom,
            Lumen.Motion.MotionStyle.Fade => MotionFade,
            Lumen.Motion.MotionStyle.Slide => MotionSlide,
            _ => MotionDock,
        }).IsChecked = true;
        (s.Feel switch
        {
            Lumen.Motion.MotionFeel.Snappy => FeelSnappy,
            Lumen.Motion.MotionFeel.Bouncy => FeelBouncy,
            _ => FeelSmooth,
        }).IsChecked = true;
        FadeToggle.IsChecked = s.FadeWhileMoving;
        GamePauseToggle.IsChecked = s.PauseInFullscreen;
        (s.Speed switch
        {
            Lumen.Motion.MotionSpeed.Fast => SpeedFast,
            Lumen.Motion.MotionSpeed.Slow => SpeedSlow,
            _ => SpeedNormal,
        }).IsChecked = true;
        RestoreToggle.IsChecked = s.AnimateRestore;
    }

    private void MotionToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingMotionUi || !IsLoaded) return;
        App.SetModule("motion", MotionToggle.IsChecked == true);
    }

    private void MotionOption_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingMotionUi || !IsLoaded || !App.Modules.IsEnabled("motion")) return;
        var motion = App.Modules.Get<Lumen.Motion.MotionModule>("motion")!;
        var s = motion.Settings;
        if (sender == RestoreToggle)
            s.AnimateRestore = RestoreToggle.IsChecked == true;
        else if (sender == FadeToggle)
            s.FadeWhileMoving = FadeToggle.IsChecked == true;
        else if (sender == GamePauseToggle)
            s.PauseInFullscreen = GamePauseToggle.IsChecked == true;
        else if (sender is RadioButton { Tag: string tag } radio)
        {
            if (radio.GroupName == "MotionStyle" && Enum.TryParse(tag, out Lumen.Motion.MotionStyle style)) s.Style = style;
            else if (radio.GroupName == "MotionSpeed" && Enum.TryParse(tag, out Lumen.Motion.MotionSpeed speed)) s.Speed = speed;
            else if (radio.GroupName == "MotionFeel" && Enum.TryParse(tag, out Lumen.Motion.MotionFeel feel)) s.Feel = feel;
            else return;
        }
        motion.ApplySettings();
    }

    private void MotionPreview_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Modules.IsEnabled("motion")) return;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        App.Modules.Get<Lumen.Motion.MotionModule>("motion")!.Preview(hwnd);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

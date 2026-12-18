using System.IO;
using System.Windows;
using System.Windows.Threading;
using Lumen.Core.Diagnostics;
using Lumen.Core.Modules;
using Lumen.Core.Settings;
using Lumen.Core.Theming;

namespace Lumen.App;

/// <summary>
/// Startup order:
/// 1. effects level + theme (Dark / Light / System), 2. register modules (nothing loaded yet),
/// 3. show the window, 4. first run: ask permission to draw on the desktop,
/// 5. enable the modules that are on, 6. trim memory once idle.
/// </summary>
public partial class App : Application
{
    /// <summary>Modules that draw outside Lumen's own window and so need the user's permission.</summary>
    private static readonly HashSet<string> DesktopModules = new() { "dock", "motion", "widgets", "pill", "bar" };

    /// <summary>True when Lumen was opened with Shift held (or --safe): everything stays off.</summary>
    public static bool SafeMode { get; private set; }

    /// <summary>One shared module manager for the whole app.</summary>
    public static ModuleManager Modules { get; } = new();

    /// <summary>Which modules are on, theme, effects and permission, remembered between runs.</summary>
    /// <summary>Read the first time it is used, so an import can be written before that.</summary>
    public static AppSettings Settings => _settings ??= AppSettings.Load();
    private static AppSettings? _settings;

    /// <summary>
    /// After a settings file was checked and parked: start a new Lumen that writes it, and close
    /// this one. The new one waits until this one is fully gone, so nothing overwrites the import.
    /// </summary>
    public static void RestartToApplyImport()
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return;
        var start = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
        start.ArgumentList.Add("--apply-import");
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        System.Diagnostics.Process.Start(start);
        Current?.Shutdown();
    }

    /// <summary>
    /// Turn a module on. If it fails, log it and keep going without it:
    /// one broken module must never take the whole app down.
    /// Modules that draw on the desktop are only started after the user has said yes.
    /// </summary>
    public static bool EnableSafely(string id)
    {
        if (DesktopModules.Contains(id) && !PermissionWindow.EnsureGranted(Current?.MainWindow))
            return false;

        try
        {
            Modules.Enable(id);
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            Modules.Disable(id);
            return false;
        }
    }

    /// <summary>Raised after any module is switched on or off, so every page shows the same state.</summary>
    public static event Action? ModulesChanged;

    /// <summary>
    /// The one place a module is switched on or off from the UI: asks permission if needed,
    /// remembers the choice, gives freed memory back, and tells every page.
    /// </summary>
    public static bool SetModule(string id, bool on)
    {
        if (on) EnableSafely(id);
        else Modules.Disable(id);
        Settings.SetModuleEnabled(id, Modules.IsEnabled(id));
        if (id == "spot") RefreshBar(); // the Bar's search button follows Spot
        if (!on) Current?.Dispatcher.BeginInvoke(MemoryMeter.TrimWorkingSet, DispatcherPriority.ApplicationIdle);
        ModulesChanged?.Invoke();
        return Modules.IsEnabled(id);
    }

    /// <summary>Spot was switched or its shortcut changed: the Bar updates its search button.</summary>
    public static void RefreshBar()
    {
        if (Modules.IsEnabled("bar")) Modules.Get<Lumen.Bar.BarModule>("bar")?.Refresh();
    }

    /// <summary>Bring the settings window to the front (from the Bar's Lumen button).</summary>
    public static void ShowSettings()
    {
        if (Current?.MainWindow is not { } w) return;
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Show();
        w.Activate();
    }

    /// <summary>Turn Game Mode on or off and remember it.</summary>
    public static void SetGameMode(bool on)
    {
        Settings.GameModeEnabled = on;
        Settings.Save();
        Lumen.Core.Desktop.GameMode.Enabled = on;
    }

    /// <summary>Switch Full / Lite / Auto and restart the dock so it picks the new level up.</summary>
    public static void SetEffects(EffectsMode mode)
    {
        Settings.Effects = mode;
        Settings.Save();
        Effects.Mode = mode;

        if (Modules.IsEnabled("dock"))
        {
            Modules.Disable("dock");
            EnableSafely("dock");
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 0. If anything ever crashes, write what happened to a log file.
        DispatcherUnhandledException += (_, args) => CrashLog.Write(args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            CrashLog.Write(args.ExceptionObject as Exception);
            // Lumen is going down: hand back everything it changed (e.g. Windows' own minimize animation).
            try { Modules.DisableAll(); } catch { }
        };

        // 0b. Opened by "Import settings": wait for the old Lumen to close, then write the
        //     imported settings before anything reads them. Any other start drops a stale import.
        int flag = Array.IndexOf(e.Args, "--apply-import");
        if (flag >= 0)
        {
            if (flag + 1 < e.Args.Length && int.TryParse(e.Args[flag + 1], out var oldPid) && oldPid != Environment.ProcessId)
            {
                try
                {
                    using var old = System.Diagnostics.Process.GetProcessById(oldPid);
                    if (string.Equals(old.ProcessName, System.Diagnostics.Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase))
                        old.WaitForExit(10_000);
                }
                catch (ArgumentException) { } // already gone
            }
            try { SettingsTransfer.ApplyPending(); }
            catch (Exception ex) { CrashLog.Write(ex); }
        }
        else
        {
            SettingsTransfer.DiscardPending();
        }

        // 1. Effects level and theme. A broken theme file never stops Lumen (built-in fallback).
        Effects.Mode = Settings.Effects;
        ThemeManager.OnError = CrashLog.Write;
        SettingsStore.OnError = CrashLog.Write;
        ThemeManager.Initialize(Path.Combine(AppContext.BaseDirectory, "Themes"), Settings.ThemeMode, Settings.DarkTheme, Settings.LightTheme);
        Lumen.Core.Desktop.GameMode.Enabled = Settings.GameModeEnabled;
        Lumen.Core.Desktop.GameMode.Start();

        // 2. Register modules. The lambdas are not run yet, so their DLLs are not loaded.
        Modules.Register("blur", () => new Lumen.Blur.BlurModule());
        Modules.Register("dock", () => new Lumen.Dock.DockModule { UseBlur = Modules.IsEnabled("blur") });
        Modules.Register("motion", () => new Lumen.Motion.MotionModule());
        Modules.Register("widgets", () =>
        {
            Lumen.Widgets.WidgetsModule.OnError = CrashLog.Write;
            return new Lumen.Widgets.WidgetsModule();
        });
        Modules.Register("pill", () =>
        {
            Lumen.Pill.PillModule.OnError = CrashLog.Write;
            return new Lumen.Pill.PillModule();
        });
        Modules.Register("spot", () =>
        {
            Lumen.Spot.SpotModule.OnError = CrashLog.Write;
            return new Lumen.Spot.SpotModule();
        });
        Modules.Register("bar", () =>
        {
            Lumen.Bar.BarModule.OnError = CrashLog.Write;
            Lumen.Bar.BarModule.OpenSettings = ShowSettings;
            Lumen.Bar.BarModule.SearchAvailable = () => Modules.IsEnabled("spot");
            Lumen.Bar.BarModule.OpenSearch = () => Modules.Get<Lumen.Spot.SpotModule>("spot")?.Open();
            Lumen.Bar.BarModule.SearchKey = () => Modules.IsEnabled("spot")
                ? Lumen.Spot.SpotSettings.HotkeyText(Modules.Get<Lumen.Spot.SpotModule>("spot")!.Settings.Hotkey)
                : "";
            return new Lumen.Bar.BarModule();
        });

        // Blur only touches Lumen's own windows, so it needs no permission. It goes first
        // because the Dock asks whether it is on.
        // Safe Mode: Shift held while Lumen opens (or --safe). Nothing is turned on, so a bad setting
        // can always be fixed from the settings window. Saved choices are kept for next time.
        SafeMode = e.Args.Contains("--safe") || System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift);

        if (!SafeMode && Settings.EnabledModules.Contains("blur")) EnableSafely("blur");

        // The taskbar was hidden for the dock and Lumen did not get to put it back (closed by force):
        // put it back now, unless the dock is about to start again (it hides it once more).
        if (SafeMode || !Settings.EnabledModules.Contains("dock")) Lumen.Core.Desktop.Taskbar.Restore();

        // 3. Window (set as MainWindow before any dock window exists, so closing it closes Lumen)
        //    Started by Windows at sign-in (--startup): open quietly, minimized, so only the dock appears.
        MainWindow = new ThemePreviewWindow();
        bool atSignIn = e.Args.Contains("--startup") || StartupRegistration.LaunchedAtSignIn();
        if (atSignIn) MainWindow.WindowState = WindowState.Minimized;
        MainWindow.Show();

        // 4 + 5. Once the window is on screen: first-run setup (it also asks the permission),
        //        then start the modules that are on.
        bool quietStart = atSignIn;
        Dispatcher.BeginInvoke(() =>
        {
            if (SafeMode) return;
            if (!quietStart) WelcomeWindow.ShowIfNeeded(MainWindow);
            foreach (var id in Settings.EnabledModules.Where(id => id != "blur" && !Modules.IsEnabled(id)).ToList())
                EnableSafely(id);
            if (MainWindow is ThemePreviewWindow settingsWindow)
            {
                settingsWindow.SyncDockUi();
                settingsWindow.SyncMotionUi();
                settingsWindow.RefreshLook();
            }
            ModulesChanged?.Invoke(); // pages opened before the modules started (Home) show them as on

            // 6. When the app has nothing left to do, give unused startup memory back to Windows.
            Dispatcher.BeginInvoke(MemoryMeter.TrimWorkingSet, DispatcherPriority.ApplicationIdle);
        }, DispatcherPriority.Loaded);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ThemeManager.Shutdown();
        Modules.DisableAll();
        base.OnExit(e);
    }
}

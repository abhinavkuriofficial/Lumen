using Microsoft.Win32;

namespace Lumen.App;

/// <summary>
/// "Start Lumen with Windows". Uses the current user's Run list
/// (HKCU\Software\Microsoft\Windows\CurrentVersion\Run): no admin rights,
/// only for this user, and it shows up in Task Manager's Startup tab where
/// the user can switch it off too. Removing the value undoes it completely.
/// </summary>
internal static class StartupRegistration
{
    // ---- Store (MSIX) edition: Windows' own "startup task", declared in the package manifest ----
    // A packaged app cannot use the Run list, so it asks Windows instead. The user can still switch it
    // off in Task Manager or Settings > Apps > Startup, and Lumen respects that.

    private const string TaskId = "LumenStartup";

    /// <summary>True when Lumen runs as the Store (MSIX) package.</summary>
    public static bool IsPackaged { get; } = DetectPackage();

    private static bool DetectPackage()
    {
        try { return Windows.ApplicationModel.Package.Current is not null; }
        catch { return false; } // not packaged: the call throws
    }

    /// <summary>Windows started the Store edition at sign-in (it passes no command line then).</summary>
    public static bool LaunchedAtSignIn()
    {
        if (!IsPackaged) return false;
        try { return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
        catch { return false; }
    }

    private static Windows.ApplicationModel.StartupTask? Task()
    {
        try { return System.Threading.Tasks.Task.Run(async () => await Windows.ApplicationModel.StartupTask.GetAsync(TaskId)).Result; }
        catch (Exception ex) { CrashLog.Write(ex); return null; }
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Lumen";

    /// <summary>Command line Windows runs at sign-in. --startup = open quietly (minimized).</summary>
    private static string Command => $"\"{Environment.ProcessPath}\" --startup";

    public static bool IsEnabled
    {
        get
        {
            if (IsPackaged) return Task()?.State is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is string value
                    && value.Equals(Command, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Turn starting with Windows on or off. Returns false if Windows refused.</summary>
    public static bool Set(bool enabled)
    {
        if (IsPackaged)
        {
            var task = Task();
            if (task is null) return false;
            if (!enabled) { task.Disable(); return true; }
            var state = System.Threading.Tasks.Task.Run(async () => await task.RequestEnableAsync()).Result;
            return state is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
        }
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled) key.SetValue(ValueName, Command, RegistryValueKind.String);
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            return false;
        }
    }
}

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
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Lumen";

    /// <summary>Command line Windows runs at sign-in. --startup = open quietly (minimized).</summary>
    private static string Command => $"\"{Environment.ProcessPath}\" --startup";

    public static bool IsEnabled
    {
        get
        {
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

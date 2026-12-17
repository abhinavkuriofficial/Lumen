using System.Runtime.InteropServices;

namespace Lumen.Spot;

/// <summary>One app from the Start menu (desktop apps and Store apps alike).</summary>
internal sealed record AppEntry(string Name, string ParsingName);

/// <summary>
/// The list of installed apps, read from Windows' own "Apps" folder (shell:AppsFolder), which is
/// exactly what the Start menu shows. Read when Spot opens, on a background thread, never polled.
/// </summary>
internal static class AppIndex
{
    private static List<AppEntry> _apps = new();
    private static DateTime _readAt = DateTime.MinValue;
    private static int _reading;

    public static IReadOnlyList<AppEntry> Apps => _apps;

    /// <summary>Read the app list again if it is older than a minute. Returns at once; Changed fires when done.</summary>
    public static void RefreshIfOld(Action changed)
    {
        if (DateTime.UtcNow - _readAt < TimeSpan.FromMinutes(1)) return;
        if (Interlocked.Exchange(ref _reading, 1) == 1) return;

        // The Shell's COM objects want a single-threaded apartment thread.
        var t = new Thread(() =>
        {
            try
            {
                var list = Read();
                if (list.Count > 0)
                {
                    _apps = list;
                    _readAt = DateTime.UtcNow;
                }
                changed();
            }
            catch (Exception ex)
            {
                SpotModule.OnError?.Invoke(ex);
            }
            finally
            {
                Interlocked.Exchange(ref _reading, 0);
            }
        }) { IsBackground = true, Name = "Lumen Spot app list" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    private static List<AppEntry> Read()
    {
        var result = new List<AppEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is null) return result;

        object? shell = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            dynamic folder = ((dynamic)shell!).NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string name = item.Name ?? "";
                string path = item.Path ?? "";
                if (name.Length == 0 || path.Length == 0) continue;
                if (IsNoise(name, path)) continue;
                if (!seen.Add(name + "|" + path)) continue;
                result.Add(new AppEntry(name, path));
            }
        }
        finally
        {
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
        }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    /// <summary>Skip uninstallers, help files and web links that clutter the Start menu.</summary>
    private static bool IsNoise(string name, string path)
    {
        var n = name.ToLowerInvariant();
        if (n.StartsWith("uninstall") || n.Contains(" uninstall") || n.EndsWith(" help") || n.Contains("readme")) return true;
        var p = path.ToLowerInvariant();
        return p.StartsWith("http:") || p.StartsWith("https:") || p.EndsWith(".url") || p.EndsWith(".chm") || p.EndsWith(".txt") || p.EndsWith(".html");
    }
}

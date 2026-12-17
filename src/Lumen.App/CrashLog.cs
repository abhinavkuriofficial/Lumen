using System.IO;

namespace Lumen.App;

/// <summary>
/// Writes crash details to %LOCALAPPDATA%\Lumen\crash.log so problems can be fixed.
/// Stays on your PC; nothing is ever sent anywhere.
/// </summary>
internal static class CrashLog
{
    public static string FilePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumen", "crash.log");

    public static void Write(Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch
        {
            // Never crash while reporting a crash.
        }
    }
}

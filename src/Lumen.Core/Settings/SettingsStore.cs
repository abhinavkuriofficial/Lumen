using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen.Core.Settings;

/// <summary>
/// Saves and loads small JSON settings files in %APPDATA%\Lumen.
/// If a file is missing or broken, the defaults are used instead, so a bad
/// settings file can never stop Lumen from starting.
/// </summary>
public static class SettingsStore
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumen");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Load "name.json", or create the defaults if it does not exist or cannot be read.</summary>
    public static T Load<T>(string name, Func<T> createDefaults) where T : class
    {
        var path = PathFor(name);
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length < 1024 * 1024)
            {
                var loaded = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
                if (loaded is not null) return loaded;
            }
        }
        catch (Exception)
        {
            // Broken file: fall through to defaults. The bad file is kept as .bak for inspection.
            try { File.Copy(path, path + ".bak", overwrite: true); } catch { }
        }
        return createDefaults();
    }

    /// <summary>Called when a settings file cannot be written (the app logs it).</summary>
    public static Action<Exception>? OnError { get; set; }

    /// <summary>
    /// Write "name.json". Written to a temp file first, so a crash mid-save cannot corrupt it.
    /// A failed save (disk full, file locked) is logged, never allowed to close Lumen.
    /// </summary>
    public static void Save<T>(string name, T value)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = PathFor(name);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or ArgumentException)
        {
            OnError?.Invoke(ex);
        }
    }

    private static string PathFor(string name) => Path.Combine(Folder, name + ".json");
}

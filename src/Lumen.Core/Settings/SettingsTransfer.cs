using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lumen.Core.Settings;

/// <summary>
/// Save all of Lumen's settings in one ".lumen" file, and load such a file back.
///
/// Import is done in two steps so nothing half-applied can happen: the chosen file is checked
/// and parked as "import-pending.json", Lumen restarts, and the new Lumen writes the settings
/// before anything reads them. The settings that were there before are kept in Backups first.
///
/// Safety: only known settings files are written, only plain JSON is read (nothing is run),
/// files over 1 MB are refused, and every module still checks its own values when it loads.
/// Things that belong to this PC stay as they are: the desktop permission and Spot's
/// "most opened" list. Pinned dock apps that do not exist on this PC are dropped.
/// </summary>
public static class SettingsTransfer
{
    public const string Extension = ".lumen";
    private const string Format = "lumen-settings";
    private const int Version = 1;
    private const long MaxBytes = 1024 * 1024;

    /// <summary>The settings files that travel, in the order they are shown.</summary>
    private static readonly (string Name, string Label)[] Sections =
    {
        ("app", "Theme and general"),
        ("dock", "Dock"),
        ("motion", "Motion"),
        ("widgets", "Widgets"),
        ("pill", "Pill"),
        ("spot", "Spot"),
        ("bar", "Bar"),
    };

    private static string PendingPath => Path.Combine(SettingsStore.Folder, "import-pending.json");
    public static string BackupFolder => Path.Combine(SettingsStore.Folder, "Backups");

    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        MaxDepth = 32,
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>What a checked file holds.</summary>
    public sealed record Bundle(JsonObject Root, IReadOnlyList<string> Labels, DateTime? Exported);

    // ================= export =================

    /// <summary>Write every settings file Lumen has into one file. Returns how many parts went in.</summary>
    public static int Export(string path)
    {
        var root = Collect();
        var parts = ((JsonObject)root["settings"]!).Count;
        WriteSafely(path, root.ToJsonString(Pretty));
        return parts;
    }

    private static JsonObject Collect()
    {
        var settings = new JsonObject();
        foreach (var (name, _) in Sections)
        {
            var file = Path.Combine(SettingsStore.Folder, name + ".json");
            if (ReadObject(file) is not { } obj) continue;
            Strip(name, obj);
            settings[name] = obj;
        }
        return new JsonObject
        {
            ["format"] = Format,
            ["version"] = Version,
            ["exported"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
            ["settings"] = settings,
        };
    }

    /// <summary>Leave out what belongs to this PC only.</summary>
    private static void Strip(string name, JsonObject obj)
    {
        if (name == "app")
        {
            Remove(obj, "desktopPermissionGiven");
            Remove(obj, "onboardingDone");
        }
        if (name == "spot") Remove(obj, "launches");
    }

    // ================= import =================

    /// <summary>Check a file. Returns the bundle, or null with a short reason the user can read.</summary>
    public static Bundle? Read(string path, out string error)
    {
        error = "";
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) { error = "That file could not be found."; return null; }
            if (info.Length > MaxBytes) { error = "That file is too big to be a Lumen settings file."; return null; }

            if (JsonNode.Parse(File.ReadAllText(path), NodeOptions, ReadOptions) is not JsonObject root
                || Get(root, "format")?.GetValueKind() != JsonValueKind.String
                || Get(root, "format")!.GetValue<string>() != Format)
            {
                error = "This is not a Lumen settings file.";
                return null;
            }
            if (Get(root, "version") is not JsonValue v || !v.TryGetValue<int>(out var version) || version < 1 || version > Version)
            {
                error = "This file was made by a newer Lumen. Update Lumen first.";
                return null;
            }
            if (Get(root, "settings") is not JsonObject settings)
            {
                error = "This file has no settings in it.";
                return null;
            }

            // Keep only the known parts, each a plain object.
            var clean = new JsonObject();
            var labels = new List<string>();
            foreach (var (name, label) in Sections)
            {
                if (Get(settings, name) is not JsonObject part) continue;
                var copy = (JsonObject)part.DeepClone();
                Strip(name, copy);
                clean[name] = copy;
                labels.Add(label);
            }
            if (labels.Count == 0)
            {
                error = "This file has no settings Lumen knows.";
                return null;
            }

            DateTime? exported = Get(root, "exported") is JsonValue e && e.TryGetValue<string>(out var s)
                && DateTime.TryParse(s, out var when) ? when : null;
            var bundle = new JsonObject { ["format"] = Format, ["version"] = Version, ["settings"] = clean };
            return new Bundle(bundle, labels, exported);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or ArgumentException)
        {
            error = "This file could not be read. It may be broken.";
            return null;
        }
    }

    /// <summary>Park a checked bundle; it is written by the next Lumen start (see <see cref="ApplyPending"/>).</summary>
    public static void Stage(Bundle bundle) => WriteSafely(PendingPath, bundle.Root.ToJsonString(Pretty));

    /// <summary>Forget a parked import (Lumen opened normally, not after an import).</summary>
    public static void DiscardPending()
    {
        try { File.Delete(PendingPath); } catch { }
    }

    /// <summary>
    /// Write a parked import, after keeping the current settings in Backups.
    /// Call before anything reads settings. Returns true when something was applied.
    /// </summary>
    public static bool ApplyPending()
    {
        if (!File.Exists(PendingPath)) return false;
        var bundle = Read(PendingPath, out _);
        DiscardPending();
        if (bundle is null) return false;

        // Undo is always possible: the old setup is saved as a normal .lumen file.
        Directory.CreateDirectory(BackupFolder);
        WriteSafely(Path.Combine(BackupFolder, $"before-import-{DateTime.Now:yyyyMMdd-HHmmss}{Extension}"), Collect().ToJsonString(Pretty));
        PruneBackups();

        // Work everything out first, then write: a problem half-way never leaves a mix of old and new.
        var writes = new List<(string Path, string Text)>();
        var settings = (JsonObject)bundle.Root["settings"]!;
        foreach (var (name, _) in Sections)
        {
            if (settings[name] is not JsonObject part) continue;
            var target = Path.Combine(SettingsStore.Folder, name + ".json");
            var current = ReadObject(target);

            if (name == "app")
            {
                // This PC's answers stay: the permission is asked again if it was never given here.
                part["desktopPermissionGiven"] = Get(current, "desktopPermissionGiven") is JsonValue p && p.TryGetValue<bool>(out var given) && given;
                part["onboardingDone"] = true;
            }
            if (name == "spot" && Get(current, "launches") is JsonObject launches)
                part["launches"] = launches.DeepClone();
            if (name == "dock" && Get(part, "pinnedApps") is JsonArray pins)
            {
                var kept = new JsonArray();
                foreach (var pin in pins)
                    if (pin is JsonValue pv && pv.TryGetValue<string>(out var pinPath) && (IsStoreApp(pinPath) || (IsLocalPath(pinPath) && (File.Exists(pinPath) || Directory.Exists(pinPath)))))
                        kept.Add(JsonValue.Create(pinPath));
                Remove(part, "pinnedApps");
                part["pinnedApps"] = kept;
            }

            writes.Add((target, part.ToJsonString(Pretty)));
        }
        foreach (var (path, text) in writes) WriteSafely(path, text);
        return writes.Count > 0;
    }

    // ================= helpers =================

    /// <summary>Only plain local paths (C:\...), never network shares or links.</summary>
    private static bool IsLocalPath(string path) =>
        path.Length is > 3 and < 400 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\' && path.IndexOfAny(Path.GetInvalidPathChars()) < 0;

    /// <summary>A Store app pin, e.g. shell:AppsFolder\Microsoft.WindowsStore_8wekyb3d8bbwe!App (letters, digits, . _ - ! only).</summary>
    private static bool IsStoreApp(string path) =>
        System.Text.RegularExpressions.Regex.IsMatch(path, @"^shell:AppsFolder\\[A-Za-z0-9._!-]{3,200}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static void PruneBackups()
    {
        try
        {
            foreach (var old in new DirectoryInfo(BackupFolder).GetFiles("before-import-*" + Extension)
                         .OrderByDescending(f => f.Name).Skip(5))
                old.Delete();
        }
        catch { }
    }

    private static JsonObject? ReadObject(string file)
    {
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > MaxBytes) return null;
            return JsonNode.Parse(File.ReadAllText(file), NodeOptions, ReadOptions) as JsonObject;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Find a key whatever its capitals (files are camelCase, a hand-edited one may not be).</summary>
    private static JsonNode? Get(JsonObject? obj, string key)
    {
        if (obj is null) return null;
        foreach (var kv in obj)
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return null;
    }

    private static void Remove(JsonObject obj, string key)
    {
        foreach (var k in obj.Select(kv => kv.Key).Where(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)).ToList())
            obj.Remove(k);
    }

    private static void WriteSafely(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}

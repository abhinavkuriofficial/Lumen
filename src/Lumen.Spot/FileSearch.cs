using System.Data.OleDb;
using System.IO;

namespace Lumen.Spot;

/// <summary>A file or folder found by Windows Search.</summary>
internal sealed record FileHit(string Name, string Path, bool IsFolder);

/// <summary>
/// Finds files by name using the Windows Search index (the same index File Explorer searches),
/// so Lumen never crawls the disk itself. Only looks inside the user's own folder.
/// </summary>
internal static class FileSearch
{
    private const string Provider = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";

    public static List<FileHit> Find(string term, int max, CancellationToken cancel)
    {
        var results = new List<FileHit>();
        var clean = Clean(term);
        if (clean.Length < 2) return results;

        // The user's profile folder, written the way the index expects (file:C:/Users/name).
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\', '/');
        if (home.Contains('\'')) home = home.Replace("'", "''");

        // Windows Search SQL has no parameters, so the term is cleaned above: only letters,
        // digits, spaces and . - _ are kept, and quotes are doubled. Nothing else reaches the query.
        var sql =
            $"SELECT TOP {Math.Clamp(max, 1, 20)} System.ItemPathDisplay, System.ItemNameDisplay, System.ItemType " +
            $"FROM SYSTEMINDEX WHERE SCOPE='file:{home}' AND System.ItemNameDisplay LIKE '%{clean}%' " +
            "ORDER BY System.DateModified DESC";

        try
        {
            using var connection = new OleDbConnection(Provider);
            connection.Open();
            using var command = new OleDbCommand(sql, connection) { CommandTimeout = 3 };
            using var reader = command.ExecuteReader();
            while (reader is not null && reader.Read() && results.Count < max)
            {
                if (cancel.IsCancellationRequested) break;
                var path = reader.GetValue(0) as string;
                var name = reader.GetValue(1) as string;
                var type = reader.GetValue(2) as string;
                if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(name)) continue;
                if (IsHidden(path)) continue;
                results.Add(new FileHit(name, path, string.Equals(type, "Directory", StringComparison.OrdinalIgnoreCase)));
            }
        }
        catch (Exception ex)
        {
            // Windows Search is off on this PC, or busy: Spot still shows apps and math.
            SpotModule.OnError?.Invoke(ex);
        }
        return results;
    }

    private static string Clean(string term)
    {
        var chars = term.Trim().Where(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_').Take(60).ToArray();
        return new string(chars).Trim();
    }

    /// <summary>Skip app data and dot-folders: people look for their own files.</summary>
    private static bool IsHidden(string path) =>
        path.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\.", StringComparison.Ordinal) ||
        path.Contains(@"\node_modules\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase);

    public static bool Exists(FileHit hit) => hit.IsFolder ? Directory.Exists(hit.Path) : File.Exists(hit.Path);
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace FitzLauncher.Core.Scanning;

/// <summary>Works out which folders Steam, Epic and GOG install games into, from their own records.</summary>
public static partial class StoreFolders
{
    [GeneratedRegex("\"path\"\\s+\"((?:\\\\.|[^\"\\\\])*)\"")]
    private static partial Regex SteamPath();

    /// <summary>From Steam's <c>steamapps\libraryfolders.vdf</c>.</summary>
    public static List<string> SteamLibraries(string vdf) =>
        SteamPath().Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\").TrimEnd('\\') + @"\steamapps\common").ToList();

    /// <summary>The install folder named in one Epic <c>.item</c> manifest.</summary>
    public static string? EpicInstall(string manifest)
    {
        try
        {
            using var doc = JsonDocument.Parse(manifest);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("InstallLocation", out var p) &&
                   p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The folder to scan for a game installed at <paramref name="install"/>: its parent, or itself when that would be a whole drive.</summary>
    public static string ScanRoot(string install)
    {
        var path = install.TrimEnd('\\', '/');
        var cut = path.LastIndexOfAny(['\\', '/']);
        return cut > 2 ? path[..cut] : path;
    }
}

using System.Security;
using FitzLauncher.Core.Scanning;
using Microsoft.Win32;

namespace FitzLauncher.App.Services;

/// <summary>Reads where Steam, Epic and GOG install games. Read-only.</summary>
public static class InstalledStores
{
    public static List<string> Folders()
    {
        var found = new List<string>();
        Try(() =>
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is not string steam) return;
            var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf)) found.AddRange(StoreFolders.SteamLibraries(File.ReadAllText(vdf)));
        });
        Try(() =>
        {
            var manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(manifests)) return;
            foreach (var item in Directory.EnumerateFiles(manifests, "*.item"))
                if (StoreFolders.EpicInstall(File.ReadAllText(item)) is { Length: > 0 } install) found.Add(StoreFolders.ScanRoot(install));
        });
        Try(() =>
        {
            using var games = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            foreach (var id in games?.GetSubKeyNames() ?? [])
            {
                using var game = games!.OpenSubKey(id);
                if (game?.GetValue("path") is string { Length: > 0 } install) found.Add(StoreFolders.ScanRoot(install));
            }
        });
        return found.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
    }

    /// <summary>One store's missing or locked records must not hide the others.</summary>
    private static void Try(Action read)
    {
        try { read(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException) { }
    }
}

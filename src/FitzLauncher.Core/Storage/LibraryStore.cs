using System.Text.Json;
using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Storage;

public sealed class LibraryData
{
    public int Version { get; set; } = 1;
    public List<Game> Games { get; set; } = [];
    /// <summary>Machine-wide tweaks applied from the Hardware page (revertible).</summary>
    public List<AppliedChange> SystemChanges { get; set; } = [];
}

/// <summary>Game library, settings and session history on disk.</summary>
public sealed class LibraryStore(AppPaths paths)
{
    private readonly Lock _sessionLock = new();
    // Home, the library header and game pages all read the history, so parse the file again only when it has changed.
    private (DateTime Written, long Length, List<SessionSummary> Sessions) _history = (default, -1, []);

    public AppPaths Paths => paths;

    public LibraryData LoadLibrary() => Json.Load<LibraryData>(paths.Library) ?? new LibraryData();
    public void SaveLibrary(LibraryData data) => Json.Save(paths.Library, data, keepBackup: true);

    /// <summary>Loads settings, upgrading an older file in place (the old file is kept as <c>settings.json.pre-vN.bak</c>).</summary>
    public LauncherSettings LoadSettings()
    {
        var loaded = Json.Load<LauncherSettings>(paths.Settings);
        if (loaded is null) return new LauncherSettings { Version = SettingsMigrator.CurrentVersion };
        if (!SettingsMigrator.Migrate(loaded, out var from)) return loaded;
        try
        {
            File.Copy(paths.Settings, $"{paths.Settings}.pre-v{from}.bak", overwrite: true);
            SaveSettings(loaded);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return loaded;
    }

    public void SaveSettings(LauncherSettings s) => Json.Save(paths.Settings, s, keepBackup: true);

    public HardwareProfile? LoadHardware() => Json.Load<HardwareProfile>(paths.Hardware);
    public void SaveHardware(HardwareProfile hw) => Json.Save(paths.Hardware, hw);

    /// <summary>Sessions are appended one JSON object per line: O(1) writes however long the history gets.</summary>
    public void AppendSession(SessionSummary s)
    {
        lock (_sessionLock)
        {
            Directory.CreateDirectory(paths.Root);
            File.AppendAllText(paths.Sessions, JsonSerializer.Serialize(s, Json.Compact) + Environment.NewLine);
        }
    }

    public void AppendBenchmark(BenchmarkResult b)
    {
        lock (_sessionLock)
        {
            Directory.CreateDirectory(paths.Root);
            File.AppendAllText(paths.Benchmarks, JsonSerializer.Serialize(b, Json.Compact) + Environment.NewLine);
        }
    }

    public List<BenchmarkResult> LoadBenchmarks(Guid gameId)
    {
        var list = new List<BenchmarkResult>();
        if (!File.Exists(paths.Benchmarks)) return list;
        lock (_sessionLock)
        {
            foreach (var line in File.ReadLines(paths.Benchmarks))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var b = JsonSerializer.Deserialize<BenchmarkResult>(line, Json.Compact);
                    if (b?.GameId == gameId) list.Add(b);
                }
                catch (JsonException) { }
            }
        }
        return list;
    }

    public List<SessionSummary> LoadSessions(Guid? gameId = null)
    {
        lock (_sessionLock)
        {
            var file = new FileInfo(paths.Sessions);
            if (!file.Exists) return [];
            if (file.LastWriteTimeUtc != _history.Written || file.Length != _history.Length)
            {
                var list = new List<SessionSummary>();
                foreach (var line in File.ReadLines(paths.Sessions))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try
                    {
                        if (JsonSerializer.Deserialize<SessionSummary>(line, Json.Compact) is { } s) list.Add(s);
                    }
                    catch (JsonException) { /* skip a torn line */ }
                }
                _history = (file.LastWriteTimeUtc, file.Length, list);
            }
            return _history.Sessions.Where(s => gameId is null || s.GameId == gameId).ToList();
        }
    }
}

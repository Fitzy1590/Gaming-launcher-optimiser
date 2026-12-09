namespace FitzLauncher.Core.Optimization;

/// <summary>
/// <c>--dry-run</c>: hardware writes (RyzenAdj, registry, process suspend) are written to a log instead of being made,
/// so a new build can be tried on a real device without changing anything.
/// </summary>
public static class DryRun
{
    private static readonly object Gate = new();
    private static string? _logPath;

    public static bool IsActive => _logPath is not null;

    public static bool HasFlag(IEnumerable<string> args) => args.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));

    public static void Enable(string logPath)
    {
        _logPath = logPath;
        Log("dry-run started: no hardware writes will be made");
    }

    public static void Disable() => _logPath = null;

    /// <summary>True when dry-run is on (the write was logged and must be skipped).</summary>
    public static bool Skip(string what)
    {
        if (_logPath is null) return false;
        Log(what);
        return true;
    }

    private static void Log(string line)
    {
        if (_logPath is not { } path) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.AppendAllText(path, $"{DateTimeOffset.Now:O} {line}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* logging must never break the launcher */ }
    }
}

/// <summary>How often the game session loop (sensors, Auto TDP) polls: 1 s while playing, 2 s once the idle cap is active.</summary>
public static class SessionPolling
{
    public const int InGameMs = 1000;
    public const int IdleMs = 2000;
    public static int IntervalMs(bool idle) => idle ? IdleMs : InGameMs;
}

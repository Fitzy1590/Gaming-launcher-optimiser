namespace FitzLauncher.Core.Optimization;

/// <summary>
/// Decides which background services and apps Game Mode may stop or close. The user's whitelist always wins,
/// and a built-in protected set can never be stopped even if listed. Pure, so the rules are tested.
/// </summary>
public static class BackgroundWhitelist
{
    /// <summary>Service names (or prefixes ending in *) that are never stopped: power/thermal control, controllers, audio, display, device apps.</summary>
    private static readonly string[] ProtectedServices =
    [
        "amdpmfservice", "AMD External Events Utility", "AudioEFXService", "RtkAudioUniversalService", "Audiosrv", "AudioEndpointBuilder",
        "DisplayEnhancementService", "HidHideWatchdog*", "Flowy*", "OneX*", "ArmouryCrate*", "AsusCertService", "Legion*", "ROG*",
        "BFE", "mpssvc", "WinDefend", "MDCoreSvc", "SecurityHealthService", "wscsvc", "RpcSs", "DcomLaunch", "PlugPlay", "Power", "Schedule",
    ];

    /// <summary>Optional extras Game Mode may stop on top of the default list. Off unless the user adds them.</summary>
    public static readonly IReadOnlyList<string> OptionalServices = ["AMD Crash Defender Service"];

    public static bool IsProtectedService(string name) => ProtectedServices.Any(p => Matches(p, name));

    /// <summary>Services to stop: not whitelisted, not protected, no duplicates.</summary>
    public static List<string> ServicesToStop(IEnumerable<string> candidates, IEnumerable<string> neverStop)
    {
        var never = neverStop.ToList();
        return candidates
            .Where(c => !string.IsNullOrWhiteSpace(c) && !IsProtectedService(c) && !never.Any(n => Matches(n, c)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Processes to close: not whitelisted (with or without .exe), and not a system, companion or launcher process.</summary>
    public static List<string> ProcessesToClose(IEnumerable<string> candidates, IEnumerable<string> neverClose)
    {
        var never = neverClose.ToList();
        return candidates
            .Where(c => !string.IsNullOrWhiteSpace(c)
                && AppClassifier.Classify(c) == AppClass.Background
                && !IsListed(never, c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The candidates that are not on the never-touch list. For the pause and lower-priority steps, which keep their own safety checks.</summary>
    public static List<string> ExceptListed(IEnumerable<string> candidates, IEnumerable<string> neverTouch)
    {
        var never = neverTouch.ToList();
        return [.. candidates.Where(c => !string.IsNullOrWhiteSpace(c) && !IsListed(never, c))];
    }

    /// <summary>True when the app is on the list (with or without .exe; a trailing * matches a prefix).</summary>
    public static bool IsListed(IEnumerable<string> list, string name) =>
        list.Any(n => Matches(AppClassifier.Clean(n), AppClassifier.Clean(name)));

    /// <summary>One entry per line or comma, trimmed, no blanks.</summary>
    public static List<string> ParseList(string? text) =>
        (text ?? "").Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static bool Matches(string pattern, string name) =>
        pattern.EndsWith('*')
            ? name.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase)
            : string.Equals(pattern, name, StringComparison.OrdinalIgnoreCase);
}

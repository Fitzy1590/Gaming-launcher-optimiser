namespace FitzLauncher.Core.Optimization;

/// <summary>Guards for pausing background apps (SPEC §19). Pure, so the rules are tested.</summary>
public static class FreezeSafety
{
    /// <summary>System, launcher, anti-cheat and game-store processes are never paused, even if listed.</summary>
    public static bool MayFreeze(string? processName) => !string.IsNullOrWhiteSpace(processName) && AppClassifier.MayTouch(processName);

    /// <summary>A recorded PID is only resumed if it still belongs to the program that was paused (PIDs get reused).</summary>
    public static bool SameProcess(string? recorded, string? current) =>
        !string.IsNullOrEmpty(recorded) && !string.IsNullOrEmpty(current)
        && string.Equals(AppClassifier.Clean(recorded), AppClassifier.Clean(current), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Windows 11 may ignore a hidden process's timer request; the game can be told to honour its own (SPEC §19, rules §3).</summary>
public static class TimerOptOut
{
    public const int Windows11Build = 22000;
    public static bool ShouldApply(int osBuild, bool enabled) => enabled && osBuild >= Windows11Build;
}

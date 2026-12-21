using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Storage;

/// <summary>
/// Upgrades an older settings file to the current format. Each step runs once, in order, and only sets what the older
/// format could get wrong; a file from a newer launcher is left exactly as it is.
/// </summary>
public static class SettingsMigrator
{
    public const int CurrentVersion = 2;

    /// <summary>True when the settings were changed (the caller saves them). <paramref name="from"/> is the version found.</summary>
    public static bool Migrate(LauncherSettings s, out int from)
    {
        from = s.Version;
        if (s.Version >= CurrentVersion) return false;

        if (s.Version < 1) MigrateToV1(s);

        // v1 → v2: the heat cap (chip eases off before the hard throttle) is on by default now, at 88 C. It was saved as off before it had ever been
        // turned on or off by hand, so turn it on once; it can still be switched off in Settings, and the chip's own limit is saved and put back.
        s.TctlCapEnabled = true;
        s.TctlCapC = FitzLauncher.Core.Optimization.TctlCap.Default;

        s.Version = CurrentVersion;
        return true;
    }

    private static void MigrateToV1(LauncherSettings s)
    {
        // v0 → v1: a hand-edited or damaged file can hold "null" for a list; put the defaults back so nothing throws later.
        var defaults = new GameModeOptions();
        var g = s.GameMode ??= new GameModeOptions();
        g.Services ??= defaults.Services;
        g.SuspendProcesses ??= defaults.SuspendProcesses;
        g.CloseProcesses ??= defaults.CloseProcesses;
        g.LowPriorityProcesses ??= defaults.LowPriorityProcesses;
        g.NeverStopServices ??= defaults.NeverStopServices;
        g.NeverCloseProcesses ??= defaults.NeverCloseProcesses;
    }
}

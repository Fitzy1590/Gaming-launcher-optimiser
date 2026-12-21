namespace FitzLauncher.Core.Diagnostics;

/// <summary>
/// Evidence for freezes and screen glitches that the launcher's own numbers can't show. Pure, so it is tested; the Windows project reads the event log.
/// </summary>
public static class StallEvidence
{
    /// <summary>A gap this long between two checks of the game means the whole system stalled, or Windows suspended the launcher. Normal ticks are 1-2 s.</summary>
    public const double StallGapSeconds = 8;

    public static bool IsStall(double secondsSinceLastCheck) => secondsSinceLastCheck >= StallGapSeconds;

    /// <summary>Why the readings from a stall must not drive power changes: sensors repeat their last value and the temperature is minutes old.</summary>
    public static string GapNote(double seconds, bool windowsReportedSleep) =>
        $"The game monitor was stalled for {seconds:0} s ({(windowsReportedSleep ? "Windows reported sleep or resume" : "no sleep reported: the whole PC or the launcher froze")}); readings from that check were ignored";

    /// <summary>
    /// Event-log filter for the System log, newest first. Display 4101 = the graphics driver stopped responding and was reset (a timeout recovery);
    /// WHEA-Logger = hardware errors; Kernel-Power 41 = restarted without a clean shutdown, 506/507 = entered/left connected standby;
    /// Power-Troubleshooter 1 = woke from sleep; EventLog 6008 = unexpected shutdown. IDs from Microsoft's documentation; not yet confirmed on this device.
    /// </summary>
    public static string EventQuery(int hours) =>
        "*[System[(" +
        "(Provider[@Name='Display'] and EventID=4101) or " +
        "(Provider[@Name='amdkmdag'] and (Level=1 or Level=2 or Level=3)) or " +
        "(Provider[@Name='Microsoft-Windows-WHEA-Logger']) or " +
        "(Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41 or EventID=506 or EventID=507)) or " +
        "(Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1) or " +
        "(Provider[@Name='EventLog'] and EventID=6008)" +
        $") and TimeCreated[timediff(@SystemTime) <= {Math.Clamp(hours, 1, 24 * 14) * 3_600_000L}]]]";

    public static string Describe(DateTimeOffset at, string provider, int id, string message)
    {
        var first = (message ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return $"{at:yyyy-MM-dd HH:mm:ss} {provider} {id}: {(first.Length > 160 ? first[..160] : first)}";
    }
}

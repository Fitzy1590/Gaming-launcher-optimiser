using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace FitzLauncher.Core.Optimization;

/// <summary>How often the controller remap thread wakes. Fast while the sticks and buttons move, slower while they sit still, so the chip can idle.</summary>
public static class ControllerPolling
{
    public const int ActiveMs = 1;
    public const int CalmMs = 4;
    public static readonly TimeSpan CalmAfter = TimeSpan.FromMilliseconds(250);

    public static int SleepMs(bool calmPolling, TimeSpan sinceLastChange) =>
        calmPolling && sinceLastChange > CalmAfter ? CalmMs : ActiveMs;
}

/// <summary>When the resource guard may look at every process less often: nothing is wrong, nothing is being held back.</summary>
public static class GuardSampling
{
    public const int BusySeconds = 4;
    public const int CalmSeconds = 8;
    public const double CalmTempC = 80;
    public const double CalmFreeMemoryPercent = 15;
    public const double WarmUpSeconds = 60;

    public static bool IsCalm(double elapsedS, int newStutters, double? tempC, double freeMemoryPercent, int restrainedApps) =>
        elapsedS >= WarmUpSeconds && newStutters == 0 && restrainedApps == 0
        && (tempC is null || tempC < CalmTempC) && freeMemoryPercent >= CalmFreeMemoryPercent;

    public static int IntervalSeconds(bool calm) => calm ? CalmSeconds : BusySeconds;
}

/// <summary>Game priority: AboveNormal by default; High only when the user asks for it (High can starve audio and the overlay on a shared power budget).</summary>
public static class GamePriorityPolicy
{
    public static ProcessPriorityClass Target(bool useHigh) => useHigh ? ProcessPriorityClass.High : ProcessPriorityClass.AboveNormal;

    /// <summary>Crash reporters live in the game's folder and run beside it, but must not compete with it.</summary>
    public static bool IsCrashHelper(string processName) =>
        new[] { "ErrorReporter", "CrashReport", "CrashHandler", "crashpad" }.Any(x => processName.Contains(x, StringComparison.OrdinalIgnoreCase));
}

/// <summary>RyzenAdj --tctl-temp: the temperature the chip's firmware starts backing off at, so it eases down instead of hitting the hard throttle near 95 C. Default 88: a 21 Dec log showed 20-40 s stalls (FPS about 3) starting at 92-94 C even at 40-50 W.</summary>
public static partial class TctlCap
{
    public const int Min = 80;
    public const int Max = 95;
    public const int Default = 88;

    public static int Clamp(int c) => Math.Clamp(c, Min, Max);
    public static string Arg(int c) => $"--tctl-temp={Clamp(c)}";

    [GeneratedRegex(@"\|\s*THM LIMIT CORE\s*\|\s*([\d.]+)\s*\|", RegexOptions.IgnoreCase)]
    private static partial Regex LimitLine();

    /// <summary>The chip's current limit from <c>ryzenadj -i</c> output, or null when the line is missing or out of range.</summary>
    public static int? ParseLimit(string info)
    {
        var m = LimitLine().Match(info);
        if (!m.Success) return null;
        var v = (int)Math.Round(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return v is >= 40 and <= 125 ? v : null;
    }
}

/// <summary>Energy performance preference (EPP, 0 = favour speed, 100 = favour saving power). Balanced is Windows' middle value.</summary>
public static class EppPolicy
{
    public const int Balanced = 50;

    /// <summary>The value to set, or null when the plan is already at Balanced or more frugal. Never lowers a value.</summary>
    public static int? Target(int current) => current is >= 0 and < Balanced ? Balanced : null;
}

using System.Globalization;

namespace FitzLauncher.Core.Optimization;

public enum ScanStatus { Protected, NeverTouch, CanHoldBack }

/// <summary>One heavy app found by "Scan now": what it uses and what the launcher may do about it.</summary>
public sealed record ScanRow(string Name, string Usage, ScanStatus Status, string StatusText)
{
    public bool CanProtect => Status == ScanStatus.CanHoldBack;
}

/// <summary>
/// Read-only report of the apps using the most CPU, GPU or memory right now. Changes nothing: it only says which
/// of them the launcher would leave alone and which it could hold back while you play. Pure, so the rules are tested.
/// </summary>
public static class BackgroundScan
{
    public const double MinCpuPercent = 2, MinGpuPercent = 2;
    public const long MinRamMb = 300, MinVramMb = 200;

    public static bool IsHeavy(AppUsage a) =>
        a.CpuPercent >= MinCpuPercent || a.GpuPercent >= MinGpuPercent || a.RamMb >= MinRamMb || a.VramMb >= MinVramMb;

    public static List<ScanRow> Report(IEnumerable<AppUsage> apps, ResourceMemory memory, int max = 12) =>
        [.. apps.Where(IsHeavy).OrderByDescending(a => a.Impact).Take(max).Select(a => Row(a, memory))];

    private static ScanRow Row(AppUsage a, ResourceMemory memory)
    {
        var ci = CultureInfo.InvariantCulture;
        var usage = $"CPU {a.CpuPercent.ToString("0", ci)}%, GPU {a.GpuPercent.ToString("0", ci)}%, memory {a.RamMb} MB" +
                    (a.VramMb > 0 ? $", video memory {a.VramMb} MB" : "");
        var cls = AppClassifier.Classify(a.Name);
        if (cls is AppClass.System or AppClass.Companion)
            return new ScanRow(a.Name, usage, ScanStatus.Protected, "Always left alone (Windows, security, launchers, anti-cheat or handheld tools)");
        if (memory.IsNever(a.Name))
            return new ScanRow(a.Name, usage, ScanStatus.NeverTouch, "On your never-touch list");
        return new ScanRow(a.Name, usage, ScanStatus.CanHoldBack, "Can be held back while you play (lower priority; nothing is closed without asking)");
    }
}

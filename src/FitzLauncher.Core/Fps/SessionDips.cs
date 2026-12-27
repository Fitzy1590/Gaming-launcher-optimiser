using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Fps;

/// <summary>One FPS dip as shown on the game page. <paramref name="App"/> is null when nothing else was seen using the CPU.</summary>
public sealed record DipPoint(double Minute, double LowFps, string? App, double AppCpu);

/// <summary>The FPS line of the last session with its dips marked, saved per game.</summary>
public sealed class SessionDips
{
    public const int Buckets = 120;
    public Guid GameId { get; set; }
    public DateTimeOffset SessionStart { get; set; }
    public double Minutes { get; set; }
    /// <summary>Average FPS in equal slices of the session; null = nothing measured there (paused, asleep).</summary>
    public List<double?> Fps { get; set; } = [];
    public List<DipPoint> Dips { get; set; } = [];

    public static SessionDips Build(Guid gameId, DateTimeOffset start, DateTimeOffset end, IReadOnlyList<ContextSample> samples, IReadOnlyList<FpsDip> dips)
    {
        var minutes = Math.Max((end - start).TotalMinutes, 0.1);
        var sums = new (double Sum, int Count)[Buckets];
        foreach (var s in samples)
        {
            if (s.Fps is not > 0) continue;
            var i = Math.Clamp((int)((s.At - start).TotalMinutes / minutes * Buckets), 0, Buckets - 1);
            sums[i] = (sums[i].Sum + s.Fps.Value, sums[i].Count + 1);
        }
        return new SessionDips
        {
            GameId = gameId,
            SessionStart = start,
            Minutes = Math.Round(minutes, 2),
            Fps = [.. sums.Select(b => b.Count > 0 ? Math.Round(b.Sum / b.Count, 1) : (double?)null)],
            // Loading and shader compiling at the start are left out, as in the performance analysis.
            Dips = [.. dips.Where(d => (d.At - start).TotalSeconds >= SessionAnalyst.WarmUpSeconds)
                .Select(d => new DipPoint(Math.Round((d.At - start).TotalMinutes, 2), Math.Round(d.LowFps), d.App, Math.Round(d.AppCpu)))],
        };
    }

    public string Summary()
    {
        var length = Minutes < 1.5 ? "1 minute" : $"{Minutes:0} minutes";
        if (Dips.Count == 0) return $"No dips in {length}.";
        var worst = Dips.MinBy(d => d.LowFps)!;
        return $"{Dips.Count} dip{(Dips.Count == 1 ? "" : "s")} in {length}. Lowest: {worst.LowFps:0} FPS at {worst.Minute:0} min. "
            + (worst.App is { } app ? $"{app} was using {worst.AppCpu:0}% of the CPU." : "The cause is unknown: no other app was seen using the CPU.");
    }
}

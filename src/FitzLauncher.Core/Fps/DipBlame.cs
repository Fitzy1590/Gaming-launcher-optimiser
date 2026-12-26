namespace FitzLauncher.Core.Fps;

/// <summary>Total CPU time a process has used so far.</summary>
public sealed record CpuTime(int Pid, string Name, double Ms);

/// <summary>One dip: how low, and what else was using the CPU. <paramref name="Line"/> is the log text.</summary>
public sealed record FpsDip(DateTimeOffset At, double LowFps, string? App, double AppCpu, string Line);

/// <summary>
/// Notices FPS dips. With a CPU reading of every process (diagnostic logging) it says which ones used the CPU just then;
/// without one it falls back to the busiest background app the session already knows about, at no extra cost.
/// </summary>
public sealed class DipBlame
{
    private const double DipFraction = 0.5;
    private const int QuietSeconds = 10, MaxPerSession = 200;
    private Dictionary<int, CpuTime> _last = [];
    private DateTimeOffset _lastAt, _loggedAt;
    private int _logged;

    /// <summary>Feed one reading every couple of seconds. Returns the dip when the 1% low fell to under half the recent average.</summary>
    public FpsDip? Update(DateTimeOffset now, double lowFps, double averageFps, double? cpuLoad,
        IReadOnlyList<CpuTime>? times, IReadOnlyCollection<int> gamePids, int cores, string? topApp = null, double topAppCpu = 0)
    {
        var last = _last;
        var wallMs = (now - _lastAt).TotalMilliseconds * cores;
        _last = times?.ToDictionary(t => t.Pid) ?? [];
        _lastAt = now;
        if ((times is not null && (last.Count == 0 || wallMs <= 0)) || averageFps <= 0 || lowFps >= averageFps * DipFraction) return null;
        if (_logged >= MaxPerSession || (now - _loggedAt).TotalSeconds < QuietSeconds) return null;
        _logged++;
        _loggedAt = now;
        if (times is null)
        {
            var known = topApp is not null && topAppCpu >= 1;
            return new FpsDip(now, lowFps, known ? topApp : null, known ? topAppCpu : 0,
                $"FPS dip: 1% low {lowFps:0} (average {averageFps:0})." + (known ? $" CPU: {topApp} {topAppCpu:0}%" : ""));
        }

        var used = times.Where(t => last.TryGetValue(t.Pid, out var b) && b.Name == t.Name)
            .Select(t => (t.Pid, t.Name, Cpu: Math.Max(0, (t.Ms - last[t.Pid].Ms) / wallMs * 100)))
            .ToList();
        var game = used.Where(u => gamePids.Contains(u.Pid)).Sum(u => u.Cpu);
        var others = used.Where(u => !gamePids.Contains(u.Pid)).GroupBy(u => u.Name)
            .Select(g => (Name: g.Key, Cpu: g.Sum(u => u.Cpu)))
            .Where(g => g.Cpu >= 1).OrderByDescending(g => g.Cpu).Take(3).ToList();
        var line = $"FPS dip: 1% low {lowFps:0} (average {averageFps:0}). CPU: game {game:0}%";
        foreach (var o in others) line += $", {o.Name} {o.Cpu:0}%";
        // Load no readable process accounts for: drivers, interrupts or protected processes.
        if (cpuLoad is { } total) line += $", unaccounted {Math.Max(0, total - used.Sum(u => u.Cpu)):0}% of {total:0}% total";
        return new FpsDip(now, lowFps, others.Count > 0 ? others[0].Name : null, others.Count > 0 ? others[0].Cpu : 0, line);
    }
}

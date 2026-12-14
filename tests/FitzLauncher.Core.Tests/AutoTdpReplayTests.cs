using System.Globalization;
using FitzLauncher.Core.Optimization;
using Xunit;
using Xunit.Abstractions;

namespace FitzLauncher.Core.Tests;

/// <summary>
/// Feeds excerpts of real Auto TDP session logs (Witcher 3, 100 FPS cap, 12-13 Dec 2026) through the governor, row by row, so a later change
/// cannot quietly bring back the raises that ran the chip into its 95 °C firmware throttle. The replay is open loop: the logged FPS and
/// temperature do not react to what the governor decides, so these tests judge decisions, not outcomes.
/// </summary>
public class AutoTdpReplayTests(ITestOutputHelper output)
{
    private static readonly DateTime T0 = new(2026, 12, 12);

    private sealed record Row(int Seconds, int Limit, int Frames, double Fps, double Low, double Drawn, double Temp, double GpuLoad);

    private static List<Row> Load(string name) =>
        [.. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", name))
            .Where(l => l.Length > 0 && l[0] != '#' && !l.StartsWith("seconds", StringComparison.Ordinal))
            .Select(l => l.Split(','))
            .Select(c => new Row(int.Parse(c[0], CultureInfo.InvariantCulture), int.Parse(c[1], CultureInfo.InvariantCulture), int.Parse(c[2], CultureInfo.InvariantCulture),
                D(c[3]), D(c[4]), D(c[5]), D(c[6]), D(c[7])))];

    private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>Runs the governor over the rows; returns each change as (second, from, to, logged temperature).</summary>
    private List<(int t, int from, int to, double temp)> Replay(string file, double trigger, int startWatts)
    {
        var g = new AutoTdpGovernor(100, 25, 75, startWatts, thermalTriggerC: trigger);
        var changes = new List<(int, int, int, double)>();
        foreach (var r in Load(file))
        {
            var before = g.Current;
            var d = g.Update(new AutoTdpSample(r.Frames, r.Fps, r.Low, r.Drawn, r.Temp, GpuLoad: r.GpuLoad), T0.AddSeconds(r.Seconds));
            if (d?.Watts is { } w) { changes.Add((r.Seconds, before, w, r.Temp)); output.WriteLine($"t={r.Seconds} {before} -> {w} W at {r.Temp:0} °C: {d.Reason}"); }
        }
        return changes;
    }

    [Fact]
    public void NoRaisesForAHitchWithTheAverageOnTargetWhileTheChipIsAt88ToAbove()
    {
        // 14:55 session, 1538 s and 1543 s: avg 100 with a 1% low of 59, chip at 88 then 91 °C. It raised 50 → 55 → 60 W; 12 s later the chip was at
        // 95 °C and the firmware held the game near 30 FPS for 44 s.
        var changes = Replay("w3-heat-ramp-1455-a.csv", trigger: 95, startWatts: 50);
        Assert.DoesNotContain(changes, c => c.to > c.from && c.temp >= 86);
    }

    [Fact]
    public void NoClimbOf42To71WattsInTwentySecondsWhileTheChipHeadsFor95()
    {
        // 14:55 session, 12529-12551 s: six +5 W raises 4-6 s apart (42 → 71 W) for an average of 96 with a 1% low of 85, while the chip went from
        // 77 to 96 °C at about 0.8 °C a second; the 16 s average read 3-6 °C under the chip the whole way up.
        var changes = Replay("w3-heat-ramp-1455-b.csv", trigger: 95, startWatts: 42);
        Assert.DoesNotContain(changes, c => c.to > c.from && c.temp >= 88);
        Assert.True(changes.Max(c => c.to) <= 61, "climbed past 61 W while the chip heated");
    }

    [Fact]
    public void AHeatSoakedStartWithTheChipAt94CutsBeforeTheThrottleInsteadOfThreeWattsEveryTwentySeconds()
    {
        // 21:32 session: the chip started at 91 °C and sat at 93-94 °C at 59 → 56 → 53 W (3 W every 21 s), reached 95 °C at 54 s and the
        // firmware throttled the game to 27 FPS for 45 s. By then the limit should already be well under 53 W.
        var changes = Replay("w3-heatsoak-2132.csv", trigger: 91, startWatts: 59);
        Assert.DoesNotContain(changes, c => c.to > c.from && c.temp >= 90);
        Assert.True(changes.Last(c => c.t <= 53).to <= 47, "still above 47 W when the chip reached 95 °C");
    }
}

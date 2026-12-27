using FitzLauncher.Core.Diagnostics;
using FitzLauncher.Core.Fps;
using FitzLauncher.Core.Sessions;

namespace FitzLauncher.Core.Tests;

public class SessionEndTests
{
    [Fact]
    public async Task Undo_runs_newest_first_once_and_a_failure_does_not_stop_the_rest()
    {
        var done = new List<string>();
        var log = new List<string>();
        var undo = new SessionUndo(log.Add);
        undo.Add("game mode", () => done.Add("game mode"));
        undo.Add("cpu boost", () => throw new IOException("disk full"));
        undo.Add("power", () => done.Add("power"));

        await undo.RunAsync();
        await undo.RunAsync();

        Assert.Equal(["power", "game mode"], done);
        Assert.Equal(["Couldn't put back cpu boost: disk full"], log);
        Assert.Throws<InvalidOperationException>(() => undo.Add("late", () => { }));
    }

    [Fact]
    public async Task A_second_caller_waits_for_the_undo_already_running()
    {
        var gate = new TaskCompletionSource();
        var undo = new SessionUndo();
        undo.Add("slow", () => gate.Task);
        var first = undo.RunAsync();
        var second = undo.RunAsync();
        Assert.False(second.IsCompleted);
        gate.SetResult();
        await Task.WhenAll(first, second);
    }

    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch.AddDays(1);

    [Fact]
    public void Dips_are_placed_on_the_session_and_loading_is_left_out()
    {
        var samples = Enumerable.Range(0, 600).Where(i => i is < 200 or > 300)
            .Select(i => new ContextSample(T0.AddSeconds(i * 2), null, null, null, null, null, null, 0, false, Fps: 90)).ToList();
        var s = SessionDips.Build(Guid.NewGuid(), T0, T0.AddMinutes(20), samples,
            [new(T0.AddSeconds(10), 5, null, 0, ""), new(T0.AddMinutes(5), 40, "chrome", 18.4, ""), new(T0.AddMinutes(15), 60, null, 0, "")]);

        Assert.Equal(SessionDips.Buckets, s.Fps.Count);
        Assert.Null(s.Fps[50]);
        Assert.Equal(90, s.Fps[0]);
        Assert.Equal([5.0, 15.0], s.Dips.Select(d => d.Minute));
        Assert.Equal("2 dips in 20 minutes. Lowest: 40 FPS at 5 min. chrome was using 18% of the CPU.", s.Summary());
    }

    [Fact]
    public void An_unknown_cause_is_said_plainly()
    {
        var s = new SessionDips { Minutes = 48, Dips = [new(26, 49, null, 0)] };
        Assert.EndsWith("The cause is unknown: no other app was seen using the CPU.", s.Summary());
        Assert.Equal("No dips in 48 minutes.", new SessionDips { Minutes = 48 }.Summary());
    }

    [Fact]
    public void The_export_keeps_the_whole_last_session()
    {
        var lines = Enumerable.Range(0, 300).Select(i => $"old {i}").Append(LogExtract.SessionMarker + "Game")
            .Concat(Enumerable.Range(0, 900).Select(i => $"new {i}")).ToList();
        var part = LogExtract.LastSession(lines);
        Assert.Equal(LogExtract.LeadIn + 901, part.Count);
        Assert.Equal("new 899", part[^1]);
    }

    [Fact]
    public void A_huge_session_is_cut_but_never_loses_a_dip()
    {
        var lines = new[] { LogExtract.SessionMarker + "Game" }
            .Concat(Enumerable.Range(0, 1000).Select(i => i % 100 == 0 ? $"FPS dip: {i}" : $"x {i}")).ToList();
        var part = LogExtract.LastSession(lines, 50);
        Assert.Equal(10, part.Count(l => l.StartsWith("FPS dip:")));
        Assert.Equal(51, part.Count);
        Assert.Equal("x 999", part[^1]);
    }
}

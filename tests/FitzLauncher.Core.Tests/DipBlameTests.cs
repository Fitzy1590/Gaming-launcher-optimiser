using FitzLauncher.Core.Fps;

namespace FitzLauncher.Core.Tests;

public class DipBlameTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch.AddDays(1);

    private static string? Step(DipBlame d, int seconds, double low, params CpuTime[] times) =>
        d.Update(T0.AddSeconds(seconds), low, 90, 50, times, [1], 4);

    [Fact]
    public void A_dip_names_the_game_the_busiest_others_and_the_rest()
    {
        var d = new DipBlame();
        Assert.Null(Step(d, 0, 80, new(1, "game", 0), new(2, "MsMpEng", 0)));
        var line = Step(d, 2, 14, new(1, "game", 2400), new(2, "MsMpEng", 800));
        Assert.Equal("FPS dip: 1% low 14 (average 90). CPU: game 30%, MsMpEng 10%, unaccounted 10% of 50% total", line);
    }

    [Fact]
    public void Smooth_play_and_repeat_dips_stay_quiet()
    {
        var d = new DipBlame();
        Step(d, 0, 80, new CpuTime(1, "game", 0));
        Assert.Null(Step(d, 2, 60, new CpuTime(1, "game", 100)));
        Assert.NotNull(Step(d, 4, 10, new CpuTime(1, "game", 200)));
        Assert.Null(Step(d, 6, 10, new CpuTime(1, "game", 300)));
        Assert.NotNull(Step(d, 16, 10, new CpuTime(1, "game", 400)));
    }
}

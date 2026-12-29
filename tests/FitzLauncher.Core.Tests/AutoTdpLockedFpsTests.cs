using FitzLauncher.Core.Optimization;

namespace FitzLauncher.Core.Tests;

public class AutoTdpLockedFpsTests
{
    private static readonly DateTime T0 = new(2026, 12, 27);

    private static int Run(AutoTdpGovernor g, int from, int seconds, double fps, double low, double gpu)
    {
        for (var t = from; t < from + seconds; t++)
            g.Update(new AutoTdpSample(100, fps, low, g.Current, 86, GpuLoad: gpu), T0.AddSeconds(t));
        return g.Current;
    }

    [Fact]
    public void A_flat_low_frame_rate_with_an_idle_graphics_chip_eases_power_down()
    {
        var g = new AutoTdpGovernor(90, 25, 75, 59);
        var after = Run(g, 0, 120, 37.5, 35.5, 26);
        Assert.InRange(after, 45, 56);
    }

    [Fact]
    public void Trimming_that_costs_fps_is_undone()
    {
        var g = new AutoTdpGovernor(90, 25, 75, 59);
        var trimmed = Run(g, 0, 40, 37.5, 35.5, 26);
        var after = Run(g, 40, 1, 30, 28, 26);
        Assert.True(after > trimmed);
    }

    [Fact]
    public void A_busy_graphics_chip_still_gets_more_power()
    {
        var g = new AutoTdpGovernor(90, 25, 75, 45);
        Assert.True(Run(g, 0, 40, 37.5, 35.5, 97) > 45);
    }
}

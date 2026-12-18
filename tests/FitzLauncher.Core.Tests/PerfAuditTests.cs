using System.Diagnostics;
using FitzLauncher.Core.Optimization;
using Xunit;

namespace FitzLauncher.Core.Tests;

public class PerfAuditTests
{
    [Theory]
    [InlineData(true, 0, 1)]
    [InlineData(true, 250, 1)]
    [InlineData(true, 251, 4)]
    [InlineData(false, 5000, 1)]
    public void Controller_polls_fast_only_while_input_moves(bool calm, int ms, int expected) =>
        Assert.Equal(expected, ControllerPolling.SleepMs(calm, TimeSpan.FromMilliseconds(ms)));

    [Fact]
    public void Guard_is_calm_only_when_everything_is_fine()
    {
        Assert.True(GuardSampling.IsCalm(120, 0, 70, 40, 0));
        Assert.True(GuardSampling.IsCalm(120, 0, null, 40, 0));
        Assert.False(GuardSampling.IsCalm(30, 0, 70, 40, 0));   // warm-up
        Assert.False(GuardSampling.IsCalm(120, 1, 70, 40, 0));  // stutter or action
        Assert.False(GuardSampling.IsCalm(120, 0, 85, 40, 0));  // warm
        Assert.False(GuardSampling.IsCalm(120, 0, 70, 10, 0));  // low memory
        Assert.False(GuardSampling.IsCalm(120, 0, 70, 40, 1));  // an app is held back
        Assert.Equal(8, GuardSampling.IntervalSeconds(true));
        Assert.Equal(4, GuardSampling.IntervalSeconds(false));
    }

    [Fact]
    public void Priority_is_above_normal_unless_high_is_asked_for()
    {
        Assert.Equal(ProcessPriorityClass.AboveNormal, GamePriorityPolicy.Target(false));
        Assert.Equal(ProcessPriorityClass.High, GamePriorityPolicy.Target(true));
    }

    [Theory]
    [InlineData(50, 80)]
    [InlineData(92, 92)]
    [InlineData(120, 95)]
    public void Tctl_cap_is_clamped(int input, int expected)
    {
        Assert.Equal(expected, TctlCap.Clamp(input));
        Assert.Equal($"--tctl-temp={expected}", TctlCap.Arg(input));
    }

    [Fact]
    public void Tctl_limit_is_read_from_ryzenadj_info()
    {
        const string info = "| PPT LIMIT FAST | 45.000 | stapm |\n| THM LIMIT CORE |  95.000 | tctl-temp |\n";
        Assert.Equal(95, TctlCap.ParseLimit(info));
        Assert.Null(TctlCap.ParseLimit("| STAPM LIMIT | 25.000 |"));
        Assert.Null(TctlCap.ParseLimit("| THM LIMIT CORE | 0.000 | x |"));
    }

    [Fact]
    public void Background_trim_is_off_unless_asked_for()
    {
        Assert.False(SystemAdvisor.Tune(null).TrimBackgroundWorkingSets);
        Assert.True(SystemAdvisor.Tune(null, trimBackgroundMemory: true).TrimBackgroundWorkingSets);
    }
}

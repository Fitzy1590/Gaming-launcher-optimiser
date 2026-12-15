using FitzLauncher.Core.Models;
using FitzLauncher.Core.Optimization;
using Xunit;

namespace FitzLauncher.Core.Tests;

// SPEC §21.3: written before the code.
public class UndervoltProfileTests
{
    [Theory]
    [InlineData(-45, -30)]
    [InlineData(-30, -30)]
    [InlineData(-18, -18)]
    [InlineData(0, 0)]
    [InlineData(7, 0)]
    public void Clamp_keeps_values_within_minus30_and_0(int input, int expected) =>
        Assert.Equal(expected, UndervoltProfile.Clamp(input));

    [Theory]
    [InlineData(9, -20)]
    [InlineData(15, -20)]
    [InlineData(16, -15)]
    [InlineData(25, -15)]
    [InlineData(26, -10)]
    [InlineData(60, -10)]
    public void Tier_follows_the_power_limit(int watts, int expected) =>
        Assert.Equal(expected, UndervoltProfile.TierFor(watts));

    [Fact]
    public void Recommended_prefers_the_saved_baseline()
    {
        var g = new Game { UndervoltRecommended = -25, UndervoltBaselineSet = true };
        Assert.Equal(-25, UndervoltProfile.Recommended(g, new LauncherSettings(), 15));
    }

    [Fact]
    public void Recommended_uses_the_tier_when_the_global_ladder_has_not_settled()
    {
        var s = new LauncherSettings { UndervoltEnabled = true, UndervoltCurrent = -5, UndervoltSettled = false };
        Assert.Equal(-20, UndervoltProfile.Recommended(new Game(), s, 15));
    }

    [Fact]
    public void Recommended_is_never_deeper_than_a_settled_global_value()
    {
        var s = new LauncherSettings { UndervoltEnabled = true, UndervoltCurrent = -10, UndervoltSettled = true };
        Assert.Equal(-10, UndervoltProfile.Recommended(new Game(), s, 15));
    }

    [Fact]
    public void Apply_recommended_snaps_current_to_it()
    {
        var g = new Game { UndervoltCurrent = 0 };
        var v = UndervoltProfile.ApplyRecommended(g, new LauncherSettings(), 15);
        Assert.Equal(-20, v);
        Assert.Equal(-20, g.UndervoltCurrent);
    }

    [Fact]
    public void Save_baseline_stores_current_as_recommended()
    {
        var g = new Game { UndervoltCurrent = -12 };
        UndervoltProfile.SaveBaseline(g);
        Assert.Equal(-12, g.UndervoltRecommended);
        Assert.True(g.UndervoltBaselineSet);
    }

    [Fact]
    public void Save_baseline_clamps_and_ignores_a_game_with_no_own_value()
    {
        var g = new Game { UndervoltCurrent = -99 };
        UndervoltProfile.SaveBaseline(g);
        Assert.Equal(-30, g.UndervoltRecommended);
        var none = new Game();
        UndervoltProfile.SaveBaseline(none);
        Assert.False(none.UndervoltBaselineSet);
    }

    [Fact]
    public void Effective_offset_uses_the_game_value_over_the_global_one()
    {
        var s = new LauncherSettings { UndervoltEnabled = true, UndervoltCurrent = -5 };
        Assert.Equal(-18, UndervoltProfile.Effective(new Game { UndervoltCurrent = -18 }, s));
        Assert.Equal(-5, UndervoltProfile.Effective(new Game(), s));
        Assert.Equal(0, UndervoltProfile.Effective(new Game(), new LauncherSettings { UndervoltCurrent = -5 })); // global off
        Assert.Equal(-30, UndervoltProfile.Effective(new Game { UndervoltCurrent = -40 }, s));
    }

    [Fact]
    public void Crash_backs_off_only_that_game_and_drops_its_baseline()
    {
        var s = new LauncherSettings { UndervoltEnabled = true, UndervoltCurrent = -10 };
        var g = new Game { UndervoltCurrent = -20, UndervoltRecommended = -20, UndervoltBaselineSet = true };
        var note = UndervoltProfile.AfterCrash(g);
        Assert.NotNull(note);
        Assert.Equal(-15, g.UndervoltCurrent);
        Assert.False(g.UndervoltBaselineSet);
        Assert.Equal(-10, s.UndervoltCurrent);
    }

    [Fact]
    public void Crash_does_nothing_for_a_game_without_its_own_value()
    {
        Assert.Null(UndervoltProfile.AfterCrash(new Game()));
        Assert.Null(UndervoltProfile.AfterCrash(new Game { UndervoltCurrent = 0 }));
    }

    [Theory]
    [InlineData(-30, 90)]
    [InlineData(-15, 45)]
    [InlineData(0, 0)]
    public void Millivolt_estimate_is_about_3_per_count(int offset, int mv) =>
        Assert.Equal(mv, UndervoltProfile.EstimateMv(offset));

    [Fact]
    public void Marker_round_trips_with_and_without_a_game()
    {
        var id = Guid.NewGuid();
        Assert.Equal((-15, id), UndervoltProfile.ParseMarker(UndervoltProfile.FormatMarker(-15, id)));
        Assert.Equal((-15, (Guid?)null), UndervoltProfile.ParseMarker("-15"));   // old marker format
        Assert.Equal((0, (Guid?)null), UndervoltProfile.ParseMarker("junk"));
    }

    [Fact]
    public void Ryzenadj_access_violation_exit_is_a_tool_crash()
    {
        Assert.True(UndervoltProfile.IsToolCrash(-1073741819));
        Assert.False(UndervoltProfile.IsToolCrash(0));
        Assert.False(UndervoltProfile.IsToolCrash(-2));
    }
}

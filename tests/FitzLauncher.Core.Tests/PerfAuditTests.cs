using System.Diagnostics;
using FitzLauncher.Core.Telemetry;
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
    [InlineData(88, 88)]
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

public class HandheldNeverStopTests
{
    [Theory]
    [InlineData("OneXConsole")]
    [InlineData("HandheldCompanion")]
    [InlineData("ViGEmBus")]
    [InlineData("RtkAudUService64")]
    [InlineData("RtkAudioUniversalService")]
    public void Handheld_services_are_never_frozen_or_held_back(string name)
    {
        Assert.False(FreezeSafety.MayFreeze(name));
        Assert.False(AppClassifier.MayTouch(name));
    }
}

public class SpecTwentyThreeTunerTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0);
    private static readonly TunerContext Plain = new(false, false, false, true, 60);

    private static TunerSample S(TunerExtras x, double cpu = 8, double gpu = 8, double temp = 60, TunerContext? ctx = null) =>
        new(new FrameBucket(0, 60, 0, 60, 55, 55, cpu, gpu), temp, temp, ctx ?? Plain, x);

    private static List<TunerAction> Run(ClosedLoopTuner t, int from, int n, Func<TunerSample> s)
    {
        var list = new List<TunerAction>();
        for (var i = from; i < from + n; i++) list.AddRange(t.Update(s(), T0.AddSeconds(i)));
        return list;
    }

    [Fact]
    public void Full_video_memory_gives_advice_after_three_seconds_and_changes_nothing()
    {
        var t = new ClosedLoopTuner();
        Assert.Empty(Run(t, 0, 2, () => S(new(VramPercent: 97))));
        var a = Assert.Single(Run(t, 2, 1, () => S(new(VramPercent: 97))));
        Assert.Equal(TunerRule.VramBound, a.Rule);
        Assert.Equal(TunerActionType.Advise, a.Type);
        Assert.False(a.ChangesSystem);
    }

    [Fact]
    public void Missing_readings_make_the_new_rules_do_nothing()
    {
        var t = new ClosedLoopTuner();
        Assert.Empty(Run(t, 0, 30, () => S(default)));
    }

    [Fact]
    public void Power_at_cap_while_gpu_bound_balances_power_unless_auto_tdp_owns_it()
    {
        var x = new TunerExtras(PowerW: 28, PowerCapW: 28);
        var t = new ClosedLoopTuner();
        var a = Assert.Single(Run(t, 0, 3, () => S(x, cpu: 8, gpu: 12)), r => r.Rule == TunerRule.PowerLimited);
        Assert.Equal(TunerActionType.Apply, a.Type);
        Assert.True(a.Effects.HasFlag(TunerEffect.BalancePower));

        var auto = new ClosedLoopTuner();
        var b = Assert.Single(Run(auto, 0, 3, () => S(x, cpu: 8, gpu: 12, ctx: Plain with { AutoTdpOn = true })), r => r.Rule == TunerRule.PowerLimited);
        Assert.Equal(TunerActionType.Advise, b.Type);
        Assert.False(b.ChangesSystem);
    }

    [Fact]
    public void Power_below_the_cap_does_not_fire()
    {
        var t = new ClosedLoopTuner();
        Assert.DoesNotContain(Run(t, 0, 20, () => S(new(PowerW: 20, PowerCapW: 28), cpu: 8, gpu: 12)), r => r.Rule == TunerRule.PowerLimited);
    }

    [Fact]
    public void Drive_stall_needs_both_a_long_queue_and_slow_reads()
    {
        var t = new ClosedLoopTuner();
        Assert.Empty(Run(t, 0, 10, () => S(new(DiskQueue: 6, DiskReadMs: 10))));
        var a = Assert.Single(Run(t, 10, 3, () => S(new(DiskQueue: 6, DiskReadMs: 80))));
        Assert.Equal(TunerRule.DiskStall, a.Rule);
        Assert.False(a.ChangesSystem);
    }

    [Fact]
    public void Heat_beats_the_new_rules()
    {
        var t = new ClosedLoopTuner();
        var acts = Run(t, 0, 3, () => S(new(VramPercent: 99), temp: 90));
        Assert.DoesNotContain(acts, a => a.Rule == TunerRule.VramBound);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(49, 50)]
    public void Epp_is_raised_to_balanced(int current, int expected) => Assert.Equal(expected, EppPolicy.Target(current));

    [Theory]
    [InlineData(50)]
    [InlineData(70)]
    public void Epp_is_never_lowered(int current) => Assert.Null(EppPolicy.Target(current));
}

public class MemoryIntegrityTweakTests
{
    [Fact]
    public void Memory_integrity_off_is_a_reversible_registry_change_and_never_one_click()
    {
        var tweak = SystemAdvisor.Analyse(new FitzLauncher.Core.Models.HardwareProfile { MemoryIntegrityEnabled = true }).Single(t => t.Id == "memory-integrity");
        var reg = Assert.IsType<FitzLauncher.Core.Models.RegistrySetAction>(Assert.Single(tweak.Actions));
        Assert.Equal("Enabled", reg.ValueName);
        Assert.Equal("0", reg.Value);
        Assert.EndsWith("HypervisorEnforcedCodeIntegrity", reg.KeyPath);
        Assert.True(tweak.NeedsRestart);
        Assert.False(tweak.PartOfOneClick);
    }
}

public class PlaybookTests
{
    private static readonly DateTimeOffset T = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_applied_change_is_auto_resolved_and_advice_needs_you()
    {
        var log = new[]
        {
            new ClosedLoopLogEntry(T, TunerRule.PowerLimited, TunerActionType.Apply, "balanced", true),
            new ClosedLoopLogEntry(T.AddSeconds(1), TunerRule.VramBound, TunerActionType.Advise, "lower textures", false),
        };
        var items = Playbook.Build(log, false, false);
        Assert.Equal(PlaybookStatus.AutoResolved, items.Single(i => i.Key == "PowerLimited").Status);
        Assert.Equal(PlaybookStatus.NeedsYou, items.Single(i => i.Key == "VramBound").Status);
    }

    [Fact]
    public void A_released_rule_leaves_the_card()
    {
        var log = new[]
        {
            new ClosedLoopLogEntry(T, TunerRule.DiskStall, TunerActionType.Advise, "x", false),
            new ClosedLoopLogEntry(T.AddSeconds(30), TunerRule.DiskStall, TunerActionType.Release, "back to normal", false),
        };
        Assert.Empty(Playbook.Build(log, false, false));
    }

    [Fact]
    public void Memory_integrity_gets_a_one_tap_button_that_flips_with_its_state()
    {
        var on = Assert.Single(Playbook.Build([], true, false));
        Assert.Equal(PlaybookAction.ToggleMemoryIntegrity, on.Action);
        Assert.Contains("off", on.ButtonLabel);
        var off = Assert.Single(Playbook.Build([], false, true));
        Assert.Contains("back on", off.ButtonLabel);
        Assert.Empty(Playbook.Build([], false, false));
    }
}

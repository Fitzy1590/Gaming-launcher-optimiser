using FitzLauncher.Core.Models;
using FitzLauncher.Core.Optimization;
using Xunit;

namespace FitzLauncher.Core.Tests;

public class BaselineAndPowerTests
{
    private static SessionSummary S(double avg, double low, int scale, int? watts, string key = "1920x1200@120", int target = 117, double? gpu = 95, int daysAgo = 1) => new()
    {
        HasFpsData = true, AverageFps = avg, OnePercentLowFps = low, RenderScale = scale, PowerWatts = watts, DisplayKey = key,
        DisplayWidth = 1920, DisplayHeight = 1200, TargetFps = target, AvgGpuLoad = gpu,
        Start = DateTimeOffset.Now.AddDays(-daysAgo).AddHours(-1), End = DateTimeOffset.Now.AddDays(-daysAgo),
    };

    [Fact]
    public void BaselinePrefersSharpestThenLowestPowerOnThisScreen()
    {
        var history = new[]
        {
            S(116, 100, 83, 30), S(115, 98, 100, 45), S(116, 101, 100, 38), // two at 100 %: 38 W wins
            S(90, 70, 100, 25),                                               // missed: ignored
            S(117, 110, 100, 20, key: "3440x1440@144"),                       // other screen
        };
        var b = BaselinePicker.Pick(history, 117, "1920x1200@120")!;
        Assert.Equal(100, b.RenderScale);
        Assert.Equal(38, b.Watts);
        Assert.Contains("1920×1200", b.Describe());
    }

    [Fact]
    public void NoBaselineWhenNothingHeldTheTarget()
    {
        Assert.Null(BaselinePicker.Pick([S(80, 60, 100, 30)], 117, "1920x1200@120"));
    }

    [Fact]
    public void GpuBoundAdviceSuggestsALowerResolution()
    {
        var a = GraphicsAdvisor.Advise(S(80, 65, 100, 30, gpu: 99), 117, 1920, 1200)!;
        Assert.StartsWith("GPU-limited", a.Headline);
        Assert.NotNull(a.Width);
        Assert.True(a.Width < 1920 && a.Height < 1200);
        Assert.Equal(0, a.Width % 8);
    }

    [Fact]
    public void CpuBoundAdviceSaysResolutionWontHelp()
    {
        var a = GraphicsAdvisor.Advise(S(80, 60, 100, 30, gpu: 55), 117, 1920, 1200)!;
        Assert.StartsWith("CPU-limited", a.Headline);
        Assert.Null(a.Width);
    }

    [Fact]
    public void OnTargetAdviceMentionsSpareRoom()
    {
        var a = GraphicsAdvisor.Advise(S(116.5, 104, 100, 30, gpu: 60), 117, 1920, 1200)!;
        Assert.Contains("holding", a.Headline);
        Assert.Single(a.Steps);
    }

    [Fact]
    public void GovernorRaisesOnMissesAndFindsTheLowestHoldingPower()
    {
        var g = new PowerGovernor(30, 15, 60, 117);
        var t = new DateTime(2026, 1, 1);
        int? change = null;
        for (var i = 0; i < 20 && change is null; i++) change = g.Update(100, t = t.AddSeconds(2));
        Assert.Equal(33, change);

        // Holds at 33: steps down after 40 s, but never back to 30 (which missed).
        change = null;
        for (var i = 0; i < 40 && change is null; i++) change = g.Update(117, t = t.AddSeconds(2));
        Assert.Equal(31, change);
        Assert.Equal(31, g.Current);
        for (var i = 0; i < 60; i++) Assert.Null(g.Update(117, t = t.AddSeconds(2)));
        Assert.Equal(31, g.Learned);
    }

    [Fact]
    public void EstimateScalesFromANeighbouringTarget()
    {
        var learned = new Dictionary<int, int> { [90] = 20 };
        Assert.Equal(20, PowerGovernor.Estimate(learned, 90, 65));
        Assert.InRange(PowerGovernor.Estimate(learned, 117, 65), 27, 29);
        Assert.Equal(65, PowerGovernor.Estimate(new Dictionary<int, int>(), 117, 65));
    }
}

public class DisplayModeTests
{
    private static HardwareProfile Hw(bool win11) => new() { OsBuild = win11 ? 26100 : 19045 };

    [Theory]
    [InlineData(true, false, false, false, true, true)]   // DX12 → borderless
    [InlineData(false, true, false, false, false, true)]  // Vulkan on Win10 → borderless
    [InlineData(false, false, true, false, true, false)]  // DX9 → fullscreen
    [InlineData(false, false, false, true, true, false)]  // OpenGL → fullscreen
    [InlineData(false, false, false, false, true, true)]  // DX11 on Win11 → borderless
    [InlineData(false, false, false, false, false, false)]// DX11 on Win10 → fullscreen
    public void RecommendsByApi(bool dx12, bool vulkan, bool dx9, bool gl, bool win11, bool borderless)
    {
        var scan = new GameScanResult { UsesDx12 = dx12, UsesVulkan = vulkan, UsesDx9 = dx9, UsesOpenGl = gl };
        Assert.Equal(borderless, OptimizationPlanner.RecommendDisplayMode(scan, Hw(win11)).Borderless);
    }
}

public class SetupSnapshotTests
{
    [Fact]
    public void CaptureThenApply_RestoresSettings()
    {
        var good = new FitzLauncher.Core.Models.Game { Cooling = CoolingMode.Cool, AutoTdp = AutoTdpMode.On, ThermalGuard = false };
        var snap = SetupSnapshot.Capture(good);
        var now = new FitzLauncher.Core.Models.Game();
        var changed = snap.ApplyTo(now);
        Assert.Equal(CoolingMode.Cool, now.Cooling);
        Assert.Equal(AutoTdpMode.On, now.AutoTdp);
        Assert.False(now.ThermalGuard);
        Assert.Equal(3, changed.Count);
    }

    [Fact]
    public void Apply_SameSettings_ChangesNothing() =>
        Assert.Empty(SetupSnapshot.Capture(new FitzLauncher.Core.Models.Game()).ApplyTo(new FitzLauncher.Core.Models.Game()));

    [Fact]
    public void Baseline_CarriesSetupOfBestSession()
    {
        var snap = new SetupSnapshot { Cooling = CoolingMode.Coolest };
        var s = new SessionSummary
        {
            HasFpsData = true, Start = DateTimeOffset.Now.AddMinutes(-10), End = DateTimeOffset.Now, TargetFps = 60,
            AverageFps = 60, OnePercentLowFps = 55, Setup = snap,
        };
        Assert.Same(snap, BaselinePicker.Pick([s], 60, null)!.Setup);
    }
}

public class SetupSnapshotGuardUpscalerTests
{
    private static FitzLauncher.Core.Models.AppliedChange OptiLedger() => new()
    {
        TweakId = "optiscaler",
        Action = new FitzLauncher.Core.Models.IniSetAction { Key = "QualityRatioPerformance" },
    };

    [Fact]
    public void Guard_TurnedOn_NeverOff()
    {
        var snap = new SetupSnapshot { GuardEnabled = true, GuardLive = true };
        var off = new ResourceGuardOptions { Enabled = false, LiveGuard = false };
        var lines = snap.ApplyTo(new FitzLauncher.Core.Models.Game(), off);
        Assert.True(off.Enabled && off.LiveGuard);
        Assert.Contains("resource guard: on", lines);

        var on = new ResourceGuardOptions { Enabled = true, LiveGuard = true };
        new SetupSnapshot { GuardEnabled = false, GuardLive = false }.ApplyTo(new FitzLauncher.Core.Models.Game(), on);
        Assert.True(on.Enabled && on.LiveGuard);
    }

    [Fact]
    public void Upscaler_Difference_IsAdviceOnly()
    {
        var game = new FitzLauncher.Core.Models.Game();
        var lines = new SetupSnapshot { Upscaler = "OptiScaler", UpscalerMode = "Performance (2x)" }.ApplyTo(game, null);
        Assert.Contains(lines, l => l.Contains("install it on the game page"));
        Assert.Empty(game.AppliedChanges);
    }

    [Fact]
    public void Upscaler_Capture_ReadsLedger()
    {
        var game = new FitzLauncher.Core.Models.Game();
        game.AppliedChanges.Add(OptiLedger());
        Assert.Equal("OptiScaler", SetupSnapshot.Capture(game).Upscaler);
        Assert.Equal("None", SetupSnapshot.Capture(new FitzLauncher.Core.Models.Game()).Upscaler);
    }

    [Fact]
    public void OldSnapshot_WithoutGuardOrUpscaler_ChangesNothing() =>
        Assert.Empty(new SetupSnapshot().ApplyTo(new FitzLauncher.Core.Models.Game(), new ResourceGuardOptions()));
}

public class SetupSnapshotGuardStepsTests
{
    [Fact]
    public void GuardSteps_ShownInPlainEnglish()
    {
        var snap = new SetupSnapshot { GuardSteps = ["chrome|Restrain", "onedrive|Pause"] };
        var lines = snap.ApplyTo(new FitzLauncher.Core.Models.Game(), null);
        Assert.Contains(lines, l => l.Contains("holding back chrome") && l.Contains("pausing onedrive"));
    }

    [Fact]
    public void NoSteps_NoLine() =>
        Assert.DoesNotContain(new SetupSnapshot().ApplyTo(new FitzLauncher.Core.Models.Game(), null), l => l.Contains("guard steps"));
}

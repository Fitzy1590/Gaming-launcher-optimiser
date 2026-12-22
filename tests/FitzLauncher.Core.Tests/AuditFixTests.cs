using FitzLauncher.Core.Models;
using FitzLauncher.Core.Optimization;
using FitzLauncher.Core.Telemetry;

namespace FitzLauncher.Core.Tests;

public class AuditFixTests
{
    [Fact]
    public void Full_gpu_reads_as_gpu_bound()
    {
        var (cpu, gpu) = BusyEstimator.Estimate(60, 98, 0, 144)!.Value;
        Assert.True(gpu / cpu > ClosedLoopTuner.BoundRatio);
    }

    [Fact]
    public void Graphics_advice_never_asks_for_negative_fps()
    {
        var s = new SessionSummary { HasFpsData = true, AverageFps = 140, OnePercentLowFps = 40, DisplayWidth = 1920, DisplayHeight = 1200, RenderScale = 67 };
        var a = GraphicsAdvisor.Advise(s, 100, 1920, 1200)!;
        Assert.Contains("stutter", a.Headline);
        Assert.Null(a.Width);
    }
}

public class CrashHelperPriorityTests
{
    [Theory]
    [InlineData("REDEngineErrorReporter", true)]
    [InlineData("UnityCrashHandler64", true)]
    [InlineData("Cyberpunk2077", false)]
    [InlineData("witcher3", false)]
    public void Crash_reporters_are_recognised(string name, bool helper) =>
        Assert.Equal(helper, FitzLauncher.Core.Optimization.GamePriorityPolicy.IsCrashHelper(name));
}

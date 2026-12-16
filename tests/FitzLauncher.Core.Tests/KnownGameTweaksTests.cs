using FitzLauncher.Core.Models;
using FitzLauncher.Core.Optimization;

namespace FitzLauncher.Core.Tests;

public class KnownGameTweaksTests
{
    private static HardwareProfile Hw(GpuVendor v, int cores, string cpu = "AMD Ryzen 7") => new()
    {
        CpuName = cpu, CpuCores = cores, Gpus = [new GpuInfo { Vendor = v, IsDiscrete = true, VramBytes = 16L << 30 }],
    };

    private static OptimizationPlan Plan(string exe, HardwareProfile hw) =>
        new OptimizationPlanner().Build(new Game { Name = "G", ExePath = "/g/" + exe }, new GameScanResult(), hw, 117);

    [Fact]
    public void Rdr2_rebalance_is_opt_in_and_only_for_small_nvidia_cpus()
    {
        var small = Plan("RDR2.exe", Hw(GpuVendor.Nvidia, 6)).Tweaks.Single(t => t.Id == "rdr2-cpu-rebalance");
        Assert.False(small.PartOfOneClick);
        Assert.Equal("-cpuLoadRebalancing", small.Actions.OfType<LaunchArgumentAction>().Single().Arguments);
        Assert.DoesNotContain(Plan("RDR2.exe", Hw(GpuVendor.Nvidia, 8)).Tweaks, t => t.Id == "rdr2-cpu-rebalance");
        Assert.DoesNotContain(Plan("RDR2.exe", Hw(GpuVendor.Amd, 6)).Tweaks, t => t.Id == "rdr2-cpu-rebalance");
    }

    [Fact]
    public void Cyberpunk_smt_only_on_amd_cpus()
    {
        Assert.Contains(Plan("Cyberpunk2077.exe", Hw(GpuVendor.Nvidia, 8)).Tweaks, t => t.Id == "cp-smt");
        Assert.DoesNotContain(Plan("Cyberpunk2077.exe", Hw(GpuVendor.Nvidia, 8, "Intel Core i7")).Tweaks, t => t.Id == "cp-smt");
    }

    [Fact]
    public void Witcher3_sysmem_step_is_nvidia_only_and_other_games_get_nothing()
    {
        Assert.Contains(Plan("witcher3.exe", Hw(GpuVendor.Nvidia, 8)).Tweaks, t => t.Id == "w3-sysmem-fallback");
        Assert.DoesNotContain(Plan("witcher3.exe", Hw(GpuVendor.Amd, 8)).Tweaks, t => t.Id == "w3-sysmem-fallback");
        Assert.DoesNotContain(Plan("other.exe", Hw(GpuVendor.Nvidia, 6)).Tweaks, t => t.Id.StartsWith("rdr2") || t.Id.StartsWith("cp-") || t.Id.StartsWith("w3-"));
    }
}

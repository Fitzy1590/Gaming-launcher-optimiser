using FitzLauncher.Core.Optimization;

namespace FitzLauncher.Core.Tests;

public class BackgroundScanTests
{
    private static AppUsage App(string name, double cpu = 0, long ram = 100, double gpu = 0, long vram = 0) =>
        new(name, [1], cpu, ram, gpu, vram, false);

    [Fact]
    public void LightApps_AreSkipped() =>
        Assert.Empty(BackgroundScan.Report([App("tiny", cpu: 0.5, ram: 80)], new ResourceMemory()));

    [Fact]
    public void Heaviest_FirstAndCapped()
    {
        var apps = Enumerable.Range(1, 20).Select(i => App("app" + i, cpu: 2 + i)).ToList();
        var rows = BackgroundScan.Report(apps, new ResourceMemory(), max: 5);
        Assert.Equal(5, rows.Count);
        Assert.Equal("app20", rows[0].Name);
    }

    [Fact]
    public void Statuses_ProtectedNeverAndHoldBack()
    {
        var m = new ResourceMemory { SharedNever = ["Flowy"] };
        var rows = BackgroundScan.Report([App("lsass", cpu: 9), App("Flowy", cpu: 8), App("chrome", cpu: 7)], m);
        Assert.Equal(ScanStatus.Protected, rows.Single(r => r.Name == "lsass").Status);
        Assert.Equal(ScanStatus.NeverTouch, rows.Single(r => r.Name == "Flowy").Status);
        var chrome = rows.Single(r => r.Name == "chrome");
        Assert.Equal(ScanStatus.CanHoldBack, chrome.Status);
        Assert.True(chrome.CanProtect);
    }

    [Fact]
    public void Usage_IsPlainText() =>
        Assert.Contains("video memory 300 MB", BackgroundScan.Report([App("x", gpu: 5, vram: 300)], new ResourceMemory())[0].Usage);
}

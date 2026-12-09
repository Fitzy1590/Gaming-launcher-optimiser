using FitzLauncher.Core.Optimization;

namespace FitzLauncher.Core.Tests;

public class DryRunTests
{
    [Fact]
    public void Skip_IsFalseAndWritesNothingWhenOff()
    {
        DryRun.Disable();
        Assert.False(DryRun.Skip("x"));
    }

    [Fact]
    public void Skip_LogsAndReturnsTrueWhenOn()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "logs", "dry-run.log");
        try
        {
            DryRun.Enable(path);
            Assert.True(DryRun.Skip("RyzenAdj --stapm-limit=15000"));
            Assert.Contains("RyzenAdj --stapm-limit=15000", File.ReadAllText(path));
        }
        finally { DryRun.Disable(); try { Directory.Delete(Path.GetDirectoryName(Path.GetDirectoryName(path)!)!, true); } catch (IOException) { } }
    }

    [Fact]
    public void HasFlag_IsCaseInsensitive() => Assert.True(DryRun.HasFlag(["a", "--DRY-RUN"]));

    [Fact]
    public void Polling_1sInGame_2sIdle()
    {
        Assert.Equal(1000, SessionPolling.IntervalMs(false));
        Assert.Equal(2000, SessionPolling.IntervalMs(true));
    }
}

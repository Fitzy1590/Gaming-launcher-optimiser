using FitzLauncher.Core.Optimization;

namespace FitzLauncher.Core.Tests;

public class BackgroundWhitelistTests
{
    [Fact]
    public void UserWhitelist_BlocksService() =>
        Assert.Equal(["BITS"], BackgroundWhitelist.ServicesToStop(["BITS", "MyVpn"], ["myvpn"]));

    [Theory]
    [InlineData("Flowy")]
    [InlineData("amdpmfservice")]
    [InlineData("HidHideWatchdog.exe")]
    [InlineData("OneXConsoleService")]
    public void ProtectedServices_NeverStopped(string name) =>
        Assert.Empty(BackgroundWhitelist.ServicesToStop([name], []));

    [Fact]
    public void WildcardWhitelist_Matches() =>
        Assert.Equal(["BITS"], BackgroundWhitelist.ServicesToStop(["BITS", "GoogleUpdaterService"], ["Google*"]));

    [Fact]
    public void Processes_WhitelistIgnoresExtension() =>
        Assert.Equal(["jusched.exe"], BackgroundWhitelist.ProcessesToClose(["jusched.exe", "GoogleUpdate.exe"], ["googleupdate"]));

    [Fact]
    public void Processes_SystemAndCompanionNeverClosed() =>
        Assert.Empty(BackgroundWhitelist.ProcessesToClose(["lsass.exe", "OneXConsole.exe", "RTSS.exe"], []));

    [Fact]
    public void ParseList_SplitsAndTrims() =>
        Assert.Equal(["a", "b", "c"], BackgroundWhitelist.ParseList(" a\r\nb, c ,,A"));
}

public class SharedNeverListTests
{
    [Fact]
    public void Remember_Never_GoesOnSharedList_NotRules()
    {
        var shared = new List<string>();
        var m = new ResourceMemory { SharedNever = shared };
        m.Remember("Chrome", ResourceChoice.Never, null, DateTimeOffset.Now);
        Assert.Contains("Chrome", shared);
        Assert.Empty(m.Rules);
        Assert.True(m.IsNever("chrome.exe"));
    }

    [Fact]
    public void GameModeWhitelist_ProtectsFromGuard() =>
        Assert.True(new ResourceMemory { SharedNever = ["OneXConsole"] }.IsNever("OneXConsole.exe"));

    [Fact]
    public void OldNeverRules_MigrateToSharedList()
    {
        var shared = new List<string>();
        var m = new ResourceMemory { SharedNever = shared };
        m.Rules.Add(new ResourceRule { Name = "Foo", Choice = ResourceChoice.Never });
        m.Rules.Add(new ResourceRule { Name = "Bar", Choice = ResourceChoice.Always, Action = FreeAction.Pause });
        Assert.True(m.MigrateNeverRules());
        Assert.Equal(["Foo"], shared);
        Assert.Single(m.Rules);
    }

    [Fact]
    public void WithoutSharedList_FallsBackToRule()
    {
        var m = new ResourceMemory();
        m.Remember("Foo", ResourceChoice.Never, null, DateTimeOffset.Now);
        Assert.True(m.IsNever("foo"));
    }
}

public class ExceptListedTests
{
    [Fact]
    public void Listed_AreDropped_OthersKeepOrder() =>
        Assert.Equal(["chrome.exe", "Spotify.exe"], BackgroundWhitelist.ExceptListed(["chrome.exe", "OneDrive.exe", "Spotify.exe"], ["onedrive"]));

    [Fact]
    public void NoClassificationFilter_SoSearchHostStays() =>
        Assert.Equal(["SearchHost.exe"], BackgroundWhitelist.ExceptListed(["SearchHost.exe"], []));
}

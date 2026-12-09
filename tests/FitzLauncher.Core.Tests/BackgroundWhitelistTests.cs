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

using FitzLauncher.Core.Diagnostics;

namespace FitzLauncher.Core.Tests;

public class WaterCoolingTests
{
    private static readonly CoolingFacts Apex = new("ONE-NETBOOK", "ONEXPLAYER APEX", "onec1", true, true, "0.10.4", true, false);
    private static readonly CoolingAnswers AllGood = new(false, true, false, true, true, true, true, true, false);

    [Fact]
    public void AllGoodSaysItWorks()
    {
        var found = WaterCoolingDoctor.Diagnose(Apex, AllGood);
        Assert.All(found, f => Assert.Equal(CoolingStatus.Ok, f.Status));
        Assert.Contains(found, f => f.Title == "Water cooling looks to be working");
    }

    [Fact]
    public void UnansweredIsUnknownNeverWorking()
    {
        var found = WaterCoolingDoctor.Diagnose(Apex, new CoolingAnswers());
        Assert.Contains(found, f => f.Status == CoolingStatus.Unknown);
        Assert.DoesNotContain(found, f => f.Status == CoolingStatus.Problem || f.Title.Contains("working"));
    }

    [Fact]
    public void LeakComesFirst()
        => Assert.Equal("Water is leaking", WaterCoolingDoctor.Diagnose(new CoolingFacts(), AllGood with { Leak = true })[0].Title);

    [Fact]
    public void ExternalBatteryIsAProblem()
        => Assert.Contains(WaterCoolingDoctor.Diagnose(Apex, AllGood with { ExternalBatteryAttached = true }), f => f.Status == CoolingStatus.Problem);

    [Fact]
    public void StandardBoardWarns()
        => Assert.Contains(WaterCoolingDoctor.Diagnose(Apex with { BoardVersion = "v1" }, AllGood), f => f.Status == CoolingStatus.Warning && f.Title.Contains("Board"));

    [Fact]
    public void ClosedConsoleIsAProblem()
        => Assert.Contains(WaterCoolingDoctor.Diagnose(Apex with { ConsoleRunning = false }, AllGood), f => f.Title == "OneXConsole is not running");

    [Fact]
    public void ReportCarriesDeviceAndFindings()
    {
        var text = WaterCoolingDoctor.Report(Apex, WaterCoolingDoctor.Diagnose(Apex, AllGood));
        Assert.Contains("board onec1", text);
        Assert.Contains("[Ok]", text);
    }
}

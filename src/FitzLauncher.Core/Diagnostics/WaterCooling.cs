namespace FitzLauncher.Core.Diagnostics;

/// <summary>What the PC can be asked about the liquid-cooled OneXFly Apex and its Frost Bay cooler. Null means it could not be read.</summary>
public sealed record CoolingFacts(
    string Manufacturer = "", string Model = "", string BoardVersion = "",
    bool ConsoleInstalled = false, bool ConsoleRunning = false, string? ConsoleVersion = null,
    bool? BluetoothAdapterOk = null, bool? CoolerKnownToWindows = null,
    bool HandheldCompanionRunning = false);

/// <summary>What only the person can see. Null means not answered.</summary>
public sealed record CoolingAnswers(
    bool? Leak = null, bool? PoweredThroughFrostBay = null, bool? ExternalBatteryAttached = null,
    bool? TubesClickedAndFilled = null, bool? BluetoothOn = null, bool? ConsoleShowsCooler = null,
    bool? PumpRunning = null, bool? WaterMoving = null, bool? StopsAfterAWhile = null);

public enum CoolingStatus { Problem, Warning, Unknown, Ok }

public sealed record CoolingFinding(CoolingStatus Status, string Title, string Detail);

/// <summary>
/// Decides what is wrong with the water cooling from what was read and answered. It changes nothing and never talks to
/// the cooler: OneXConsole owns that Bluetooth link. Sources: OneXPlayer's Drivers and FAQs page (charger, external
/// battery, Bluetooth; written for the X2 Mini Pro and Super X), OneXConsole 0.10.4 on an Apex (board version, flow
/// safety stop), and the community onexFrostBay project (pump stopping while another app only reads it; Super X).
/// </summary>
public static class WaterCoolingDoctor
{
    public static IReadOnlyList<CoolingFinding> Diagnose(CoolingFacts f, CoolingAnswers a)
    {
        var list = new List<CoolingFinding>();
        void Add(CoolingStatus s, string title, string detail) => list.Add(new(s, title, detail));

        if (a.Leak == true)
            Add(CoolingStatus.Problem, "Water is leaking",
                "Shut down, unplug the charger and both DC cables, then disconnect the tubes and dry everything. Do not power it again until the leak is found. Contact OneXPlayer support.");

        CheckDevice(f, Add);

        if (!f.ConsoleInstalled)
            Add(CoolingStatus.Problem, "OneXConsole was not found", "The cooler is controlled from OneXConsole. Install it from OneXPlayer's Drivers and FAQs page, or set its location in Settings, Controllers.");
        else if (!f.ConsoleRunning)
            Add(CoolingStatus.Problem, "OneXConsole is not running", "Open it, go to Cooling Settings and press Connect.");
        else
            Add(CoolingStatus.Ok, "OneXConsole is running", f.ConsoleVersion is { Length: > 0 } v ? $"Version {v}." : "Version not read.");

        if (f.BluetoothAdapterOk == false)
            Add(CoolingStatus.Problem, "The Bluetooth adapter is missing or has an error", "Check Device Manager under Bluetooth, and reinstall the Apex Bluetooth driver from OneXPlayer.");
        else if (f.BluetoothAdapterOk == null)
            Add(CoolingStatus.Unknown, "Bluetooth adapter not read", "Check Device Manager under Bluetooth.");

        switch (a.BluetoothOn)
        {
            case false: Add(CoolingStatus.Problem, "Bluetooth is off", "Turn Bluetooth on. The cooler is controlled over Bluetooth."); break;
            case null: Add(CoolingStatus.Unknown, "Is Bluetooth switched on?", "The launcher cannot read the switch."); break;
        }

        switch (a.PoweredThroughFrostBay)
        {
            case false: Add(CoolingStatus.Problem, "Power is wired the wrong way", "Plug the Apex's own GaN charger into the Frost Bay first, then run the DC-to-DC cable from the Frost Bay to the Apex."); break;
            case null: Add(CoolingStatus.Unknown, "Is the charger plugged into the Frost Bay?", "Charger into the Frost Bay, then the DC-to-DC cable to the Apex."); break;
        }

        switch (a.ExternalBatteryAttached)
        {
            case true: Add(CoolingStatus.Problem, "The external battery is attached", "It blocks the liquid cooling port. Take it off and run from the charger."); break;
            case null: Add(CoolingStatus.Unknown, "Is the external battery attached?", "It cannot be used together with the Frost Bay."); break;
        }

        switch (a.TubesClickedAndFilled)
        {
            case false: Add(CoolingStatus.Problem, "Tubes or water are not ready", "Fill with distilled water or coolant, then push both tubes in until they click."); break;
            case null: Add(CoolingStatus.Unknown, "Is it filled and are both tubes clicked in?", "Look at the reservoir and pull gently on each tube."); break;
        }

        if (a.ConsoleShowsCooler == false)
            Add(CoolingStatus.Problem, "OneXConsole does not show the cooler",
                "With the Frost Bay powered, open Cooling Settings and press Connect. Close any other cooler app, restart OneXConsole, then restart the Apex. Note the exact message it shows.");
        if (a.PumpRunning == false)
            Add(CoolingStatus.Problem, "The pump is not running", "Check Frost Bay power first. In Cooling Settings pick Smart Fan, or set the pump to 100%. If it stays silent, contact OneXPlayer support.");
        if (a.WaterMoving == false)
            Add(CoolingStatus.Problem, "Water is not moving", "Look for a kinked tube, a low reservoir or trapped air. OneXConsole treats a flow drop of more than half as a pulled tube and stops.");
        if (a.StopsAfterAWhile == true)
            Add(CoolingStatus.Warning, "The cooler stops after a short time",
                "Keep OneXConsole open and close any other cooler app. A community report on the Super X says the pump stops when an app stays connected and only reads it.");

        if (f.HandheldCompanionRunning)
            Add(CoolingStatus.Warning, "Handheld Companion is running", "It can change power and fans at the same time as OneXConsole. Close it while you test.");
        if (f.CoolerKnownToWindows == true)
            Add(CoolingStatus.Ok, "Windows knows the cooler", "A Bluetooth device with the cooler's name is listed. That does not mean it is connected now.");

        if (a.ConsoleShowsCooler == true && a.PumpRunning == true && a.WaterMoving == true && list.All(x => x.Status != CoolingStatus.Problem))
            Add(CoolingStatus.Ok, "Water cooling looks to be working", "Play a game for 15 minutes and check that the water temperature settles.");
        else if (a.ConsoleShowsCooler == null)
            Add(CoolingStatus.Unknown, "Does OneXConsole show the cooler?", "Open Cooling Settings and press Connect, then answer here.");

        return [.. list.OrderBy(x => x.Status)];
    }

    private static void CheckDevice(CoolingFacts f, Action<CoolingStatus, string, string> add)
    {
        var apex = f.Model.Contains("APEX", StringComparison.OrdinalIgnoreCase);
        if (!apex)
            add(CoolingStatus.Unknown, "This is not a OneXFly Apex", "These checks were written for the liquid-cooled Apex and may not fit this PC.");
        else if (f.BoardVersion.Contains("onec1", StringComparison.OrdinalIgnoreCase))
            add(CoolingStatus.Ok, "Liquid-cooled Apex", $"Board version {f.BoardVersion}. OneXConsole shows its cooling section for this board.");
        else
            add(CoolingStatus.Warning, "Board version is not the liquid-cooled one",
                $"Board version \"{f.BoardVersion}\". OneXConsole 0.10.4 only shows cooling for \"onec1\", and the standard Apex cannot use the Frost Bay. Ask OneXPlayer support which model you have.");
    }

    /// <summary>First-time setup, in order.</summary>
    public static readonly IReadOnlyList<string> SetupSteps =
    [
        "Shut the Apex down and take off the external battery.",
        "Fill the Frost Bay with distilled water or coolant.",
        "Open the water cooling cover on the back of the Apex and click both tubes in.",
        "Plug the Apex's GaN charger into the Frost Bay.",
        "Run the DC-to-DC cable from the Frost Bay to the Apex.",
        "Start the Apex, turn Bluetooth on and open OneXConsole.",
        "Go to Cooling Settings and press Connect. You should not need to pair it in Windows.",
        "Pick Smart Fan and check that water flow, inlet and outlet temperature show.",
    ];

    /// <summary>General water cooling care; OneXPlayer publishes no schedule for the Frost Bay.</summary>
    public static readonly IReadOnlyList<string> Maintenance =
    [
        "Before each session: look for drips and kinks, and check the water level.",
        "Every month: blow dust off the radiator and the Apex air inlets.",
        "Every few months, or if the water turns cloudy: drain it and refill with fresh distilled water or coolant.",
        "Before moving or storing it: disconnect the tubes, and drain it for long storage.",
    ];

    /// <summary>Plain text to copy to OneXPlayer support. Holds no user names or paths.</summary>
    public static string Report(CoolingFacts f, IEnumerable<CoolingFinding> findings) => string.Join(Environment.NewLine,
    [
        $"Device: {f.Manufacturer} {f.Model}, board {f.BoardVersion}",
        $"OneXConsole: {(f.ConsoleInstalled ? f.ConsoleVersion ?? "version unknown" : "not found")}{(f.ConsoleRunning ? ", running" : "")}",
        .. findings.Select(x => $"[{x.Status}] {x.Title}: {x.Detail}"),
    ]);
}

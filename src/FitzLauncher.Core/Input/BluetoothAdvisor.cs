namespace FitzLauncher.Core.Input;

/// <summary>
/// Plain-English advice about a Sony controller's connection. Reads only what the launcher measured (cable or
/// Bluetooth, reports per second); it changes nothing on the PC. The rate limits are rules of thumb, not specs.
/// </summary>
public static class BluetoothAdvisor
{
    /// <summary>Under this many reports a second a Bluetooth pad is probably being starved by radio noise or distance.</summary>
    public const int LowRate = 100;

    public static IReadOnlyList<string> Tips(string name, bool bluetooth, int reportsPerSecond)
    {
        var tips = new List<string>();
        if (!bluetooth) return tips;
        if (reportsPerSecond is > 0 and < LowRate)
            tips.Add($"{name} is only sending about {reportsPerSecond} updates a second, which adds lag. Move the pad closer to the PC's Bluetooth, keep it away from USB 3 ports and 2.4 GHz Wi-Fi, or use a USB cable.");
        tips.Add("A USB cable gives the lowest, steadiest latency. Bluetooth is fine for most games.");
        return tips;
    }
}

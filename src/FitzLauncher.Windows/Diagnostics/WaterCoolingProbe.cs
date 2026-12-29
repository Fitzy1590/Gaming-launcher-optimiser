using System.Diagnostics;
using System.Management;
using FitzLauncher.Core.Diagnostics;

namespace FitzLauncher.Windows.Diagnostics;

/// <summary>Reads what <see cref="WaterCoolingDoctor"/> needs. Read-only: it opens no Bluetooth connection.</summary>
public static class WaterCoolingProbe
{
    public static CoolingFacts Read(string? consolePathOverride)
    {
        var system = First("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
        var board = First("SELECT Version FROM Win32_BaseBoard");
        var bluetooth = Query("SELECT Name, ConfigManagerErrorCode, DeviceID FROM Win32_PnPEntity WHERE PNPClass = 'Bluetooth'");
        var exe = ConsoleBridge.Locate(consolePathOverride);
        string? version = null;
        if (exe?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true)
        {
            try { version = FileVersionInfo.GetVersionInfo(exe).ProductVersion; }
            catch (IOException) { }
        }
        bool console = false, companion = false;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                console |= p.ProcessName.Replace(" ", "").StartsWith("OneXConsole", StringComparison.OrdinalIgnoreCase);
                companion |= p.ProcessName.StartsWith("HandheldCompanion", StringComparison.OrdinalIgnoreCase);
            }
        }
        // The radio itself sits on USB or PCI; paired devices are BTHENUM/BTHLE children.
        var radios = bluetooth?.Where(d => d.Id.StartsWith("USB", StringComparison.OrdinalIgnoreCase) || d.Id.StartsWith("PCI", StringComparison.OrdinalIgnoreCase)).ToList();
        return new CoolingFacts(
            system?["Manufacturer"] ?? "", system?["Model"] ?? "", board?["Version"] ?? "",
            exe is not null || console, console, version,
            radios is null ? null : radios.Any(r => r.Error == 0),
            bluetooth?.Any(d => d.Name.Contains("ONEC1", StringComparison.OrdinalIgnoreCase) || d.Name.Contains("CoolingSystem", StringComparison.OrdinalIgnoreCase)),
            companion);
    }

    private static Dictionary<string, string>? First(string query)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            foreach (var o in searcher.Get())
                using (o)
                    return o.Properties.Cast<PropertyData>().ToDictionary(x => x.Name, x => x.Value?.ToString()?.Trim() ?? "");
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
        return null;
    }

    private static List<(string Name, int Error, string Id)>? Query(string query)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            var list = new List<(string, int, string)>();
            foreach (var o in searcher.Get())
                using (o)
                    list.Add((o["Name"]?.ToString() ?? "", Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0), o["DeviceID"]?.ToString() ?? ""));
            return list;
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return null; }
    }
}

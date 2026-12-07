using System.ComponentModel;
using System.Diagnostics;

namespace FitzLauncher.Windows;

/// <summary>
/// What Windows' own thermal manager is doing: the "Thermal Zone Information" counters. Passive limit is the share of
/// performance Windows allows (100 = not throttled); throttle reason is 0 none, 1 thermal, 2 electrical current.
/// Source: learn.microsoft.com/windows-hardware/design/device-experiences/examples--requirements-and-diagnostics (Diagnostics).
/// A device with no thermal zones, or no access, gives nothing and is not asked again.
/// </summary>
public static class ThermalZoneReader
{
    private static bool _unavailable;

    /// <returns>The lowest passive limit and the highest throttle reason across all zones; null when not exposed.</returns>
    public static (double? LimitPct, double? Reason) Read()
    {
        if (_unavailable) return (null, null);
        try
        {
            double? limit = null, reason = null;
            foreach (InstanceDataCollection counter in new PerformanceCounterCategory("Thermal Zone Information").ReadCategory().Values)
            {
                var isLimit = counter.CounterName.Contains("Passive Limit", StringComparison.OrdinalIgnoreCase);
                var isReason = counter.CounterName.Contains("Throttle Reason", StringComparison.OrdinalIgnoreCase);
                if (!isLimit && !isReason) continue;
                foreach (InstanceData zone in counter.Values)
                {
                    double v = zone.RawValue;
                    if (isLimit) limit = Math.Min(limit ?? v, v);
                    else reason = Math.Max(reason ?? v, v);
                }
            }
            return (limit, reason);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or Win32Exception)
        {
            _unavailable = true;
            return (null, null);
        }
    }
}

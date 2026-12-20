using System.Diagnostics;

namespace FitzLauncher.Windows;

/// <summary>How busy the drives are right now (Windows' "PhysicalDisk % Idle Time" counter, all drives together).</summary>
public sealed class DiskActivity
{
    private PerformanceCounter? _idle;
    private PerformanceCounter? _queue, _readSec;
    private bool _failed;

    /// <summary>Drive queue length and read latency in ms (all drives together), or null when Windows doesn't offer the counters.</summary>
    public (double Queue, double ReadMs)? QueueAndLatency()
    {
        if (_failed) return null;
        try
        {
            _queue ??= new PerformanceCounter("PhysicalDisk", "Current Disk Queue Length", "_Total", readOnly: true);
            _readSec ??= new PerformanceCounter("PhysicalDisk", "Avg. Disk sec/Read", "_Total", readOnly: true);
            return (_queue.NextValue(), _readSec.NextValue() * 1000.0);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
            _failed = true;
            return null;
        }
    }

    /// <returns>0-100, or null when Windows doesn't offer the counter.</returns>
    public double? BusyPercent()
    {
        if (_failed) return null;
        try
        {
            _idle ??= new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total", readOnly: true);
            return Math.Clamp(100 - _idle.NextValue(), 0, 100);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
            _failed = true; // counters disabled or damaged: stop trying
            return null;
        }
    }
}

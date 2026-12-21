using LibreHardwareMonitor.Hardware;

namespace FitzLauncher.Windows;

public readonly record struct SensorReading(
    double? CpuTempC, double? GpuTempC, double? GpuHotspotC, double? CpuLoad, double? GpuLoad, double? GpuPowerW, string? CpuName, string? GpuName, double? CpuPowerW = null, double? CpuClockMhz = null, double? GpuClockMhz = null, double? FanRpm = null, double? ThermalLimitPct = null, double? ThrottleReason = null)
{
    /// <summary>Best "how much power is the chip drawing" figure: CPU package (the whole APU on handhelds), else GPU.</summary>
    public double? Watts => CpuPowerW ?? GpuPowerW;
}

/// <summary>
/// CPU/GPU sensors with no double polling:
/// 1. If MSI Afterburner is running, its published readings are used (no sensor access by us).
/// 2. Anything Afterburner doesn't provide comes from LibreHardwareMonitor, opened only for the
///    hardware that's still missing (e.g. CPU only). CPU temperatures need the PawnIO driver.
/// Readings are taken on demand (every 2 s while playing), so the cost is a few milliseconds.
/// </summary>
public sealed class TemperatureMonitor : IDisposable
{
    private readonly Lock _lock = new();
    private Computer? _cpu, _gpu;
    private bool _cpuFailed, _gpuFailed;
    private readonly FitzLauncher.Core.Optimization.FrozenReadingDetector _frozen = new();

    public Func<bool> PreferAfterburner { get; set; } = () => true;
    public bool CpuTemperatureAvailable { get; private set; } = true;
    /// <summary>Where the last reading came from, for the UI.</summary>
    public string Source { get; private set; } = "";

    public SensorReading Read()
    {
        if (LowPowerSleep.Asleep) return default; // let the chip idle while the device sleeps
        lock (_lock)
        {
            var ab = PreferAfterburner() ? AfterburnerReader.TryRead() : null;
            double? cpuT = ab?.CpuTempC, gpuT = ab?.GpuTempC, hot = ab?.GpuHotspotC, cpuL = ab?.CpuLoad, gpuL = ab?.GpuLoad, power = ab?.GpuPowerW;
            string? cpuName = null, gpuName = null;
            double? cpuPower = null, cpuClock = null, gpuClock = null, fan = null;

            if (gpuT is null)
            {
                var g = ReadLhm(ref _gpu, ref _gpuFailed, gpu: true);
                gpuT = g.GpuTempC; hot = g.GpuHotspotC; gpuL ??= g.GpuLoad; power ??= g.GpuPowerW; gpuName = g.GpuName; gpuClock = g.GpuClockMhz;
            }
            if (cpuT is null)
            {
                var c = ReadLhm(ref _cpu, ref _cpuFailed, gpu: false);
                cpuT = c.CpuTempC; cpuL ??= c.CpuLoad; cpuName = c.CpuName; cpuPower = c.CpuPowerW; cpuClock = c.CpuClockMhz; fan = c.FanRpm;
            }

            // Sensors that stop updating (seen for 270 s before a hard freeze) must not drive power or heat decisions.
            // CPU load is left out: on 21 Dec it kept changing (it comes from Windows' own counters) while temperature, power and GPU readings were stuck for an hour.
            if (_frozen.Update(cpuT, cpuPower, gpuT, gpuL))
            {
                cpuT = gpuT = hot = cpuL = gpuL = power = cpuPower = null;
                fan = null;
                Source = "sensors stopped updating";
                return new SensorReading(null, null, null, null, null, null, cpuName, gpuName);
            }

            CpuTemperatureAvailable = cpuT is > 0;
            Source = ab is null ? "LibreHardwareMonitor"
                   : ab.Value.CpuTempC is null ? "MSI Afterburner (GPU) + LibreHardwareMonitor (CPU)"
                   : "MSI Afterburner";
            var (zoneLimit, zoneReason) = ThermalZoneReader.Read();
            return new SensorReading(cpuT is > 0 ? cpuT : null, gpuT, hot, cpuL, gpuL, power, cpuName, gpuName, cpuPower, cpuClock, gpuClock, fan, zoneLimit, zoneReason);
        }
    }

    private Task<SensorReading>? _pending;
    /// <summary>How long the last <see cref="ReadWithin"/> took, and how many reads were abandoned because the sensor driver didn't answer in time.</summary>
    public int LastReadMs { get; private set; }
    public int AbandonedReads { get; private set; }

    /// <summary>
    /// <see cref="Read"/> with a time limit. A sensor driver that stops answering must not hold the game monitor: on 21 Dec the monitor ran once a minute for an
    /// hour with stale readings. A late read is dropped (no readings that tick) and no new one starts until it has finished.
    /// </summary>
    public SensorReading ReadWithin(TimeSpan limit)
    {
        if (_pending is { IsCompleted: false }) return default;
        _pending = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var task = Task.Run(Read);
        try
        {
            if (task.Wait(limit)) { LastReadMs = (int)sw.ElapsedMilliseconds; return task.Result; }
        }
        catch (AggregateException e) when (e.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
        }
        LastReadMs = (int)sw.ElapsedMilliseconds;
        AbandonedReads++;
        _pending = task;
        _ = task.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); // a late failure is not an unobserved crash
        return default;
    }

    private static SensorReading ReadLhm(ref Computer? computer, ref bool failed, bool gpu)
    {
        if (failed) return default;
        if (computer is null)
        {
            var c = new Computer { IsCpuEnabled = !gpu, IsGpuEnabled = gpu }; // no motherboard/Super I/O probing: raw LPC port access on a handheld never returned a fan and is a known cause of hangs
            try { c.Open(); }
            catch (Exception) { failed = true; return default; } // driver blocked / not admin
            computer = c;
        }

        double? cpuTemp = null, gpuTemp = null, hotspot = null, cpuLoad = null, gpuLoad = null, gpuPower = null, cpuPower = null, cpuClock = null, gpuClock = null, fanRpm = null;
        string? cpuName = null, gpuName = null;
        foreach (var hw in computer.Hardware)
        {
            try { hw.Update(); } catch (Exception) { continue; }
            if (hw.HardwareType == HardwareType.Cpu)
            {
                cpuName ??= hw.Name;
                // Intel: "CPU Package"; AMD: "Core (Tctl/Tdie)"; otherwise the hottest core.
                cpuTemp ??= Sensor(hw, SensorType.Temperature, "CPU Package") ??
                            Sensor(hw, SensorType.Temperature, "Core (Tctl/Tdie)") ??
                            Sensor(hw, SensorType.Temperature, "Tctl") ??
                            Max(hw, SensorType.Temperature);
                cpuLoad ??= Sensor(hw, SensorType.Load, "CPU Total");
                cpuPower ??= Sensor(hw, SensorType.Power, "Package") ?? Sensor(hw, SensorType.Power, "CPU Package");
                // Average core clock, for the Auto TDP log: tells a throttled chip from a stalled game.
                var clocks = hw.Sensors.Where(x => x.SensorType == SensorType.Clock && x.Name.StartsWith("Core #", StringComparison.OrdinalIgnoreCase) && x.Value is > 0).Select(x => (double)x.Value!.Value).ToList();
                cpuClock ??= clocks.Count > 0 ? clocks.Average() : null;
            }
            else if (hw.HardwareType == HardwareType.Motherboard)
            {
                // Fan speeds sit on the Super I/O chip under the motherboard. For the Auto TDP log: tells a stopped or struggling fan from a hot chip.
                foreach (var sub in hw.SubHardware)
                {
                    try { sub.Update(); } catch (Exception) { continue; }
                    fanRpm = Max(sub, SensorType.Fan) is { } f && f > (fanRpm ?? 0) ? f : fanRpm;
                }
            }
            else if (hw.HardwareType.ToString().StartsWith("Gpu", StringComparison.Ordinal))
            {
                // Prefer the discrete GPU (the one reporting the higher load) when there are two.
                var load = Sensor(hw, SensorType.Load, "GPU Core") ?? Sensor(hw, SensorType.Load, "D3D 3D");
                if (gpuName is not null && (load ?? 0) <= (gpuLoad ?? 0)) continue;
                gpuName = hw.Name;
                gpuLoad = load;
                gpuTemp = Sensor(hw, SensorType.Temperature, "GPU Core") ?? Max(hw, SensorType.Temperature);
                hotspot = Sensor(hw, SensorType.Temperature, "GPU Hot Spot");
                gpuPower = Sensor(hw, SensorType.Power, "GPU Package") ?? Sensor(hw, SensorType.Power, "GPU Power");
                gpuClock = Sensor(hw, SensorType.Clock, "GPU Core");
            }
        }
        return new SensorReading(cpuTemp, gpuTemp, hotspot, cpuLoad, gpuLoad, gpuPower, cpuName, gpuName, cpuPower, cpuClock, gpuClock, fanRpm);
    }

    private static double? Sensor(IHardware hw, SensorType type, string name)
    {
        var s = hw.Sensors.FirstOrDefault(x => x.SensorType == type && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return s?.Value is { } v && v > 0 ? v : null;
    }

    private static double? Max(IHardware hw, SensorType type)
    {
        var values = hw.Sensors.Where(s => s.SensorType == type && s.Value is > 0).Select(s => (double)s.Value!.Value).ToList();
        return values.Count == 0 ? null : values.Max();
    }

    public void Dispose()
    {
        if (!_lock.TryEnter(TimeSpan.FromSeconds(1))) return; // a read is stuck in the driver: leave it, the process is closing anyway
        try
        {
            _cpu?.Close();
            _gpu?.Close();
            _cpu = _gpu = null;
        }
        finally { _lock.Exit(); }
    }
}

using System.Diagnostics;
using System.ServiceProcess;
using FitzLauncher.Core.Models;
using FitzLauncher.Core.Optimization;
using FitzLauncher.Core.Storage;

namespace FitzLauncher.Windows;

/// <summary>Everything Game Mode changed, persisted so it can be undone even after a crash.</summary>
public sealed class GameModeRestoreState
{
    public DateTimeOffset Started { get; set; } = DateTimeOffset.Now;
    public Guid? PreviousPowerScheme { get; set; }
    public Guid? PreviousOverlay { get; set; }
    public List<string> StoppedServices { get; set; } = [];
    public List<string> SuspendedProcessNames { get; set; } = [];
    public List<int> SuspendedPids { get; set; } = [];
    /// <summary>Image name of each paused PID, so a reused PID is never resumed by mistake (SPEC §19).</summary>
    public Dictionary<int, string> SuspendedPidNames { get; set; } = [];
    public Dictionary<int, ProcessPriorityClass> LoweredPriorities { get; set; } = [];
    public bool TimerResolutionSet { get; set; }
    /// <summary>Core parking minimum (AC index, percent) before we set it to 100; null if untouched.</summary>
    public int? PreviousCoreParkingMin { get; set; }
    /// <summary>Same, on battery (DC index).</summary>
    public int? PreviousCoreParkingMinDc { get; set; }
    /// <summary>Defender scan settings Fitz changed (name, value before, value set). Empty = untouched.</summary>
    public List<HoldChange> DefenderChanges { get; set; } = [];
    /// <summary>Fitz disabled the scheduled drive-optimise task for the session.</summary>
    public bool DefragTaskDisabled { get; set; }
    /// <summary>Failed attempts to put the Defender/maintenance holds back; gives up after a few.</summary>
    public int HoldRestoreAttempts { get; set; }
}

/// <summary>
/// The automatic Game Mode: power plan, RAM clear, background services/apps, priorities and the
/// timer. Every step is optional, tailored by <see cref="SystemAdvisor.Tune"/>, recorded in a
/// restore file before it's made, and undone when the game exits.
/// </summary>
public sealed class GameModeController(AppPaths paths, Action<string>? log = null)
{
    private GameModeRestoreState? _state;
    private CancellationTokenSource? _guardCts;
    private readonly Audio.EqualizerApoApplier _audio = new(paths, log);

    public bool IsActive => _state is not null;

    private Task _serviceRestart = Task.CompletedTask;

    /// <summary>The services <see cref="Restore"/> is restarting in the background. Wait on it before closing or stopping them again.</summary>
    public Task ServiceRestart => _serviceRestart;

    /// <summary>Runs before the game starts: quick steps that help the game's first load.</summary>
    public List<string> ActivatePreLaunch(GameModeOptions o, GameModeTuning tuning, bool coreParkingOff = false, Core.Audio.AudioProfile? audioOverride = null)
    {
        var report = new List<string>();
        _state = new GameModeRestoreState();
        Persist();

        // Keep every core awake while playing (not on X3D: its scheduling relies on parking).
        if (coreParkingOff && !tuning.IsX3D)
        {
            var (ac, dc) = PowerPlans.GetCoreParkingMin();
            if (ac is { } c && (c < 100 || dc is < 100))
            {
                _state.PreviousCoreParkingMin = c;
                _state.PreviousCoreParkingMinDc = dc;
                Persist(); // record first, so a crash mid-change still restores
                PowerPlans.SetCoreParkingMin(100, dc is null ? null : 100);
                Persist();
                report.Add("Core parking off (all cores awake)");
            }
        }

        if (o.SwitchPowerPlan && tuning.SwitchToHighPerformancePlan)
        {
            var (current, name) = PowerPlans.GetActive();
            var target = PowerPlans.EnsureHighPerformance();
            if (target is { } t && current != t && PowerPlans.SetActive(t))
            {
                _state.PreviousPowerScheme = current;
                report.Add($"Power plan: {name} → High performance");
            }
            else if (target is null && PowerPlans.GetOverlay() is { } overlay && overlay != PowerPlans.OverlayBestPerformance &&
                     PowerPlans.SetOverlay(PowerPlans.OverlayBestPerformance))
            {
                _state.PreviousOverlay = overlay;
                report.Add("Power mode → Best performance");
            }
            Persist();
        }
        else if (o.SwitchPowerPlan)
        {
            report.Add("Power plan left on Balanced (best for this CPU)");
        }

        if (o.CloseBackgroundApps)
        {
            var closed = 0;
            foreach (var name in BackgroundWhitelist.ProcessesToClose(o.CloseProcesses, o.NeverCloseProcesses))
                foreach (var p in ByName(name))
                {
                    using (p)
                    {
                        try { p.Kill(); closed++; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                    }
                }
            if (closed > 0) report.Add($"Closed {closed} background updater(s)");

            var suspended = 0;
            foreach (var name in BackgroundWhitelist.ExceptListed(o.SuspendProcesses, o.NeverCloseProcesses))
                foreach (var p in ByName(name))
                {
                    using (p)
                    {
                        if (!FreezeSafety.MayFreeze(p.ProcessName)) continue; // never system, launcher or anti-cheat, even if listed
                        var h = Native.OpenProcess(Native.PROCESS_SUSPEND_RESUME, false, p.Id);
                        if (h == 0) continue;
                        _state.SuspendedPids.Add(p.Id);
                        _state.SuspendedPidNames[p.Id] = p.ProcessName;
                        Persist(); // record first, so a crash mid-change still resumes it
                        if ((DryRun.Skip($"NtSuspendProcess {p.ProcessName} (pid {p.Id})") ? 0 : Native.NtSuspendProcess(h)) == 0)
                        {
                            if (!_state.SuspendedProcessNames.Contains(name)) _state.SuspendedProcessNames.Add(name);
                            suspended++;
                        }
                        else
                        {
                            _state.SuspendedPids.Remove(p.Id);
                            _state.SuspendedPidNames.Remove(p.Id);
                        }
                        Native.CloseHandle(h);
                    }
                }
            if (suspended > 0) report.Add($"Paused {string.Join(", ", _state.SuspendedProcessNames.Select(Path.GetFileNameWithoutExtension))} (sync)");
            Persist();
        }

        if (o.ClearRam)
        {
            var before = MemoryCleaner.Snapshot();
            if (tuning.TrimBackgroundWorkingSets) MemoryCleaner.TrimBackgroundWorkingSets(new HashSet<int> { Environment.ProcessId });
            var freed = MemoryCleaner.PurgeStandbyList();
            var after = MemoryCleaner.Snapshot();
            report.Add($"RAM cleared: {Math.Max(freed, after.FreeMb - before.FreeMb) / 1024.0:0.0} GB freed ({after.FreeMb / 1024.0:0.0} GB free)");
        }

        if (o.HighResolutionTimer && (tuning.UseTimerResolution || o.TimerOnWindows11))
        {
            // 0.5 ms system timer: steadier frame pacing for games that use Sleep() for their limiter (Windows 10).
            if (Native.NtSetTimerResolution(5000, true, out _) == 0)
            {
                _state.TimerResolutionSet = true;
                report.Add("Timer resolution: 0.5 ms");
            }
        }

        var audioProfile = Core.Audio.AudioProfiles.Resolve(audioOverride, o.AudioProfile);
        if (audioProfile != Core.Audio.AudioProfile.Off && _audio.Apply(audioProfile) is { } audio) report.Add(audio);

        Persist();
        return report;
    }

    /// <summary>Runs once the game is up: slower steps (services) and per-process priorities.</summary>
    public async Task<List<string>> ActivatePostLaunchAsync(GameModeOptions o, GameModeTuning tuning, IReadOnlyCollection<int> gamePids, CancellationToken ct)
    {
        var report = new List<string>();
        if (_state is null) return report;

        if (o.StopServices)
        {
            var stops = BackgroundWhitelist.ServicesToStop(o.Services, o.NeverStopServices).Select(name => Task.Run(() => StopService(name), ct)).ToList();
            var stopped = (await Task.WhenAll(stops)).Where(n => n is not null).Cast<string>().ToList();
            if (stopped.Count > 0) report.Add($"Paused {stopped.Count} background service(s): updates, downloads, indexing, telemetry");
        }

        if (o.DeferDefenderScans || o.HoldMaintenance)
        {
            var state = _state;
            report.AddRange(await Task.Run(() => new SessionHolds(log).Apply(o, state, Persist), ct).ConfigureAwait(false));
        }

        if (o.RaiseGamePriority) report.AddRange(RaiseGamePriority(gamePids, o.HighGamePriority));
        if (o.RaiseIoPriority) report.AddRange(Optimization.ProcessIoPriority.RaiseToHigh(gamePids));

        if (o.LowerBackgroundPriority)
        {
            var lowered = 0;
            foreach (var name in BackgroundWhitelist.ExceptListed(o.LowPriorityProcesses, o.NeverCloseProcesses))
                foreach (var p in ByName(name))
                {
                    using (p)
                    {
                        try
                        {
                            if (p.PriorityClass is ProcessPriorityClass.Normal or ProcessPriorityClass.AboveNormal)
                            {
                                _state.LoweredPriorities[p.Id] = p.PriorityClass;
                                p.PriorityClass = ProcessPriorityClass.BelowNormal;
                                lowered++;
                            }
                        }
                        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                    }
                }
            Persist();
            if (lowered > 0) report.Add($"Lowered priority of {lowered} background app process(es)");
        }

        if (o.StandbyListGuard && tuning.FreeMemoryThresholdMb > 0) StartStandbyGuard(tuning);
        return report;
    }

    public static List<string> RaiseGamePriority(IEnumerable<int> pids, bool high = false)
    {
        var report = new List<string>();
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (FitzLauncher.Core.Optimization.GamePriorityPolicy.IsCrashHelper(p.ProcessName)) continue;
                if (p.PriorityClass is ProcessPriorityClass.Normal or ProcessPriorityClass.BelowNormal)
                {
                    var target = FitzLauncher.Core.Optimization.GamePriorityPolicy.Target(high);
                    p.PriorityClass = target;
                    report.Add($"{p.ProcessName}: priority {target}");
                }
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return report;
    }

    /// <summary>ISLC-style: purge the standby list whenever free memory runs low during play.</summary>
    private void StartStandbyGuard(GameModeTuning tuning)
    {
        _guardCts = new CancellationTokenSource();
        var ct = _guardCts.Token;
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                var m = MemoryCleaner.Snapshot();
                if (m.FreeMb < tuning.FreeMemoryThresholdMb && m.StandbyMb > tuning.StandbyListMinimumMb)
                {
                    var freed = MemoryCleaner.PurgeStandbyList();
                    log?.Invoke($"Memory guard: purged standby list ({freed} MB)");
                }
            }
        }, ct).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    private string? StopService(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            if (sc.Status != ServiceControllerStatus.Running || !sc.CanStop) return null;
            // Record first, so a crash while services are stopping still restarts them.
            if (_state is { } state) lock (state) { state.StoppedServices.Add(name); Persist(); }
            sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8));
            return name;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or System.ServiceProcess.TimeoutException)
        {
            log?.Invoke($"Service {name}: {e.Message}");
            return null;
        }
    }

    // ------------------------------------------------------------------ restore

    public List<string> Restore()
    {
        _guardCts?.Cancel();
        _guardCts = null;
        _audio.Revert();
        var state = _state ?? Json.Load<GameModeRestoreState>(paths.GameModeState);
        _state = null;
        if (state is null) return [];
        var report = RestoreState(state, out var pendingHolds);
        try
        {
            if (pendingHolds is null) File.Delete(paths.GameModeState);
            else Json.Save(paths.GameModeState, pendingHolds); // keep only the holds, retried at the next start
        }
        catch (IOException) { }
        return report;
    }

    /// <summary>Call at launcher start: undoes a Game Mode left active by a crash or power loss.</summary>
    public List<string> RecoverIfNeeded() => File.Exists(paths.GameModeState) || _audio.HasRecord ? Restore() : [];

    private static bool StillSamePaused(GameModeRestoreState s, int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            // Older state files have no per-PID name: fall back to the names list.
            return s.SuspendedPidNames.TryGetValue(pid, out var rec)
                ? FreezeSafety.SameProcess(rec, p.ProcessName)
                : s.SuspendedProcessNames.Any(n => FreezeSafety.SameProcess(n, p.ProcessName));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; } // already gone
    }

    // SetProcessInformation(ProcessPowerThrottling): processthreadsapi.h. On Windows 11 the system may ignore the timer request of a
    // hidden or minimised process; ControlMask bit set + StateMask bit clear tells it to honour the game's own request (Microsoft Learn,
    // SetProcessInformation remarks). The flag value 0x4 (PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION, winnt.h) is not in the
    // pages checked: VERIFY on device. Only the game's own state changes, and it ends with the process, so no restore record.
    private const int ProcessPowerThrottling = 4;
    private const uint IgnoreTimerResolution = 0x4;
    private const uint ProcessSetInformation = 0x0200;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PowerThrottlingState { public uint Version; public uint ControlMask; public uint StateMask; }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(nint process, int infoClass, ref PowerThrottlingState info, uint size);

    /// <returns>How many game processes were told to honour their timer request.</returns>
    public static int HonourTimerRequests(IEnumerable<int> pids)
    {
        var done = 0;
        foreach (var pid in pids)
        {
            var h = Native.OpenProcess(ProcessSetInformation | Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == 0) continue;
            try
            {
                var st = new PowerThrottlingState { Version = 1, ControlMask = IgnoreTimerResolution, StateMask = 0 };
                if (SetProcessInformation(h, ProcessPowerThrottling, ref st, (uint)System.Runtime.InteropServices.Marshal.SizeOf<PowerThrottlingState>())) done++;
            }
            finally { Native.CloseHandle(h); }
        }
        return done;
    }

    private List<string> RestoreState(GameModeRestoreState s, out GameModeRestoreState? pendingHolds)
    {
        var report = new List<string>();
        pendingHolds = null;
        if (s.PreviousPowerScheme is { } plan && PowerPlans.SetActive(plan)) report.Add("Power plan restored");
        if (s.PreviousOverlay is { } overlay && PowerPlans.SetOverlay(overlay)) report.Add("Power mode restored");

        var notResumed = 0;
        foreach (var pid in s.SuspendedPids)
        {
            if (!StillSamePaused(s, pid)) continue; // PID reused by another program: leave it alone
            var h = Native.OpenProcess(Native.PROCESS_SUSPEND_RESUME, false, pid);
            if (h == 0) { notResumed++; continue; }
            if (Native.NtResumeProcess(h) != 0) notResumed++; // NTSTATUS: 0 = success
            Native.CloseHandle(h);
        }
        if (s.SuspendedPids.Count > notResumed) report.Add("Resumed paused apps");
        if (notResumed > 0) report.Add($"{notResumed} paused app(s) could not be resumed. Close and reopen them, or restart the device, if they look frozen");

        var priorityRefused = 0;
        foreach (var (pid, priority) in s.LoweredPriorities)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.PriorityClass == ProcessPriorityClass.BelowNormal) p.PriorityClass = priority;
            }
            catch (System.ComponentModel.Win32Exception) { priorityRefused++; } // Windows refused; a gone process (the other two) needs nothing
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        }
        if (priorityRefused > 0) report.Add($"{priorityRefused} background app(s) could not be put back to normal priority (Windows refused)");

        if (s.TimerResolutionSet) Native.NtSetTimerResolution(5000, false, out _);
        if (s.PreviousCoreParkingMin is { } park && PowerPlans.SetCoreParkingMin(park, s.PreviousCoreParkingMinDc)) report.Add("Core parking restored");

        if (!new SessionHolds(log).Restore(s, report))
        {
            s.HoldRestoreAttempts++;
            if (s.HoldRestoreAttempts < 3)
            {
                pendingHolds = new GameModeRestoreState { Started = s.Started, DefenderChanges = s.DefenderChanges, DefragTaskDisabled = s.DefragTaskDisabled, HoldRestoreAttempts = s.HoldRestoreAttempts };
                report.Add("Defender/maintenance settings could not be confirmed back; will retry at next start");
            }
            else log?.Invoke("Gave up restoring Defender/maintenance holds after 3 tries; check Windows Security and Task Scheduler");
        }

        // Restart services in the background; nothing is waiting on them.
        var services = s.StoppedServices.ToList();
        if (services.Count > 0)
        {
            _serviceRestart = Task.Run(() =>
            {
                foreach (var name in services)
                {
                    try
                    {
                        using var sc = new ServiceController(name);
                        if (sc.Status == ServiceControllerStatus.Stopped) sc.Start();
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { log?.Invoke($"Restart {name}: {e.Message}"); }
                }
            });
            report.Add($"Restarted {services.Count} service(s)");
        }
        return report;
    }

    private void Persist()
    {
        if (_state is null) return;
        try { Json.Save(paths.GameModeState, _state); }
        catch (IOException e) { log?.Invoke("Could not save Game Mode restore state: " + e.Message); }
    }

    private static Process[] ByName(string exeName) =>
        Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exeName));
}

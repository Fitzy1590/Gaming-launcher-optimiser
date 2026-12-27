using System.Diagnostics;
using FitzLauncher.Core.Diagnostics;
using FitzLauncher.Core.Emulators;
using FitzLauncher.Core.Fps;
using FitzLauncher.Core.Models;
using FitzLauncher.Core.Mods;
using FitzLauncher.Core.Optimization;
using FitzLauncher.Core.Overlays;
using FitzLauncher.Core.Scanning;
using FitzLauncher.Core.Shaders;
using FitzLauncher.Windows.Emulators;
using FitzLauncher.Windows.Overlays;
using FitzLauncher.Core.Storage;
using FitzLauncher.Core.Telemetry;

namespace FitzLauncher.Windows;

public readonly record struct LiveStats(double Fps, double OnePercentLow, double? CpuTempC, double? GpuTempC, double? GpuLoad, TimeSpan Elapsed, int? Cap, bool ThermalThrottling, int? BenchmarkSecondsLeft, string? Note = null);
public readonly record struct TempAlert(string Component, double TempC, double ThresholdC, string Explanation = "");

/// <summary>
/// One play session from launch to exit: Game Mode on → start game → pin cores → track processes,
/// FPS and temperatures (thermal guard, RTSS overlay line, hotkey benchmarks) → Game Mode off →
/// write a compact session summary.
/// </summary>
public sealed class GameSession(
    Game game,
    LauncherSettings settings,
    HardwareProfile? hardware,
    GameModeController gameMode,
    TemperatureMonitor temps,
    LibraryStore store,
    IReadOnlyList<LogicalProcessor> cpuTopology,
    AppPaths paths)
{
    public event Action<string>? Status;
    public event Action<LiveStats>? Live;
    public event Action<TempAlert>? Alert;
    public event Action<BenchmarkResult>? BenchmarkCompleted;
    /// <summary>Raised once the game process has started (used to start a trainer alongside it).</summary>
    public event Action? Launched;

    /// <summary>Record a benchmark automatically: after <c>Warmup</c> seconds, for <c>Seconds</c> (A/B tests).</summary>
    public (int Warmup, int Seconds)? AutoBenchmark { get; init; }
    private bool _autoBenchStarted;

    /// <summary>Why the session stuttered (set when it ends).</summary>
    public FitzLauncher.Core.Fps.StutterReport? StutterReport { get; private set; }
    /// <summary>Why frames dropped and temperatures spiked, with per-game suggestions (set when the session ends).</summary>
    public FitzLauncher.Core.Fps.SessionAnalysis? Analysis { get; private set; }
    private readonly HashSet<(FitzLauncher.Core.Fps.AnalysisKind, FitzLauncher.Core.Fps.AnalysisCause)> _liveAnalysisShown = [];
    private readonly List<FitzLauncher.Core.Fps.ContextSample> _samples = [];
    private readonly DiskActivity _disk = new();
    private int _tickErrors;
    private DateTimeOffset _lastPowerChange = DateTimeOffset.MinValue;

    /// <summary>Changes the power limit and remembers when, so a stutter at that moment can be explained.</summary>
    private DateTime _deferTrimsUntil = DateTime.MinValue;

    private bool SetPower(int watts)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var ok = RyzenAdj!.Apply(watts, PowerMaxWatts);
        if (ok) _lastPowerChange = DateTimeOffset.UtcNow;
        if (sw.ElapsedMilliseconds > 400) Trace?.Invoke($"RyzenAdj took {sw.ElapsedMilliseconds} ms to set {watts} W (slow runs can hitch the game)");
        if (sw.ElapsedMilliseconds > 1000) _deferTrimsUntil = DateTime.UtcNow.AddMinutes(3); // 21 Dec: runs grew from 0.4 s to 1.5-2.9 s late in the session
        if (!ok) Trace?.Invoke($"RyzenAdj didn't set {watts} W: {RyzenAdj.LastError}");
        return ok;
    }

    // ---- resource guard: background apps held back, paused or closed for this session (all put back at the end)
    /// <summary>Your choices and the history of what helped; null = the guard is off for this session.</summary>
    public ResourceMemory? ResourceMemory { get; init; }
    /// <summary>Steps to take before the game starts (automatic ones plus what you picked).</summary>
    public IReadOnlyList<PlannedAction> ResourceLaunchActions { get; init; } = [];
    /// <summary>Extra processes the guard must leave alone (a trainer started with the game).</summary>
    public Func<IEnumerable<int>>? ResourceProtectedPids { get; set; }
    /// <summary>What the guard did, for the log and the end-of-session note.</summary>
    public List<string> ResourceReport { get; } = [];
    /// <summary>The "this helped / this made it worse" lines from live checks, for the end-of-session note.</summary>
    public List<string> ResourceVerdicts { get; } = [];
    /// <summary>The steps that were actually applied before launch ("name|action"), for judging them afterwards.</summary>
    public List<PlannedAction> ResourceLaunchApplied { get; } = [];

    /// <summary>One-launch options from the display plan (e.g. Unity's -screen-width).</summary>
    public string ExtraArguments { get; init; } = "";
    /// <summary>Cap for the active screen; null = the game's own target.</summary>
    public int? EffectiveCap { get; init; }
    public DisplayInfo? Display { get; init; }
    public int RenderScale { get; init; } = 100;

    /// <summary>APU power limit for this session (watts), applied through RyzenAdj.</summary>
    public int? PowerWatts { get; init; }
    /// <summary>The power level that usually held the target last time (Auto TDP won't drop far below it, so a menu can't pull the limit down before the game needs it).</summary>
    public int? AutoTdpLearnedTypical { get; init; }
    public int PowerMaxWatts { get; init; } = 120;
    public int PowerMinWatts { get; init; } = 10;

    // ---- auto TDP (handhelds): off, observe (log only) or on
    public AutoTdpMode AutoTdp { get; init; }
    /// <summary>Closed-loop telemetry tuner for this session (already resolved from the game's and the global choice). Off by default.</summary>
    public ClosedLoopMode ClosedLoop { get; init; }
    /// <summary>Raised once a second while the tuner runs (from a background thread). Used by the Telemetry page.</summary>
    public event Action<ClosedLoopSnapshot>? ClosedLoopUpdated;
    private ClosedLoopSession? _telemetry;
    private (double? Cpu, double? Gpu) _lastTemps;
    private double? _lastWatts;
    private readonly Lock _tempLock = new();

    /// <summary>The Telemetry page's Revert button.</summary>
    public Task RevertTelemetryAsync(TunerRule rule) => _telemetry is { } t ? t.RevertAsync(rule, CancellationToken.None) : Task.CompletedTask;
    public int AutoTdpMinWatts { get; init; } = 25;
    public int AutoTdpMaxWatts { get; init; } = 60;
    /// <summary>What auto TDP learned this session (the range that held the target), for next time; null if too short.</summary>
    public AutoTdpProfile? AutoTdpLearned { get; private set; }
    /// <summary>The FPS target the learned range applies to.</summary>
    public int? AutoTdpTarget { get; private set; }
    /// <summary>A plain-English line for the end of an auto TDP session.</summary>
    public string? AutoTdpReport { get; private set; }
    /// <summary>What the read-only overlay hook check found a little after launch (SPEC §20); null until it has run.</summary>
    public OverlayReport? OverlayCheck { get; private set; }
    /// <summary>Decisions and explanations, for the log (not shown on screen).</summary>
    public event Action<string>? Trace;
    /// <summary>The FPS Auto TDP holds when the game has no target of its own (your default target).</summary>
    public int AutoTdpFallbackTarget { get; init; } = 117;
    /// <summary>Set when Auto TDP was asked for but can't run (shown on screen and logged).</summary>
    public string? AutoTdpWhyNot { get; init; }
    /// <summary>What Auto TDP did at the start of this session, for Settings.</summary>
    public string? AutoTdpStartNote { get; private set; }
    private AutoTdpGovernor? _auto;
    private bool _autoSimulated;
    private StreamWriter? _autoCsv;
    private int _autoOverrides;
    private bool _autoWarned;
    private bool _osdReported;
    /// <summary>Find the lowest power limit that holds the target while playing.</summary>
    public bool LivePowerTuning { get; init; }
    /// <summary>Lowest power that held the target this session (live tuning), for next time.</summary>
    public int? LearnedWatts { get; private set; }
    /// <summary>The FPS target <see cref="LearnedWatts"/> applies to.</summary>
    public int? LearnedTarget { get; private set; }
    private PowerGovernor? _powerGov;
    public RyzenAdjClient? RyzenAdj { get; init; }
    /// <summary>RTSS limiter mode written for this session (0 async, 1 front-edge sync), for learning.</summary>
    public int? LimiterMode { get; init; }

    /// <summary>AMD Software features for this session (restored afterwards).</summary>
    public AmdProfile? Amd { get; init; }

    /// <summary>Cooling mode for this session (CPU boost, earlier thermal guard, guard trims power).</summary>
    public CoolingPlan? Cooling { get; init; }

    private ThermalGuardOptions GuardOptions => settings.ThermalGuard;
    /// <summary>The guard's start temperature: the setting, lowered by cooler modes.</summary>
    private double GuardTriggerC => settings.ThermalGuard.TriggerC - (Cooling?.GuardExtraMarginC ?? 0);

    /// <summary>Controller tuning for this session (virtual controller via ViGEmBus + HidHide), or null.</summary>
    public ControllerProfile? Controller { get; init; }

    /// <summary>Curve Optimizer all-core offset for this session (negative = undervolt), via RyzenAdj.</summary>
    public int? UndervoltOffset { get; init; }
    /// <summary>When the controller was last touched (for the adaptive idle cap).</summary>
    public Func<DateTime>? LastControllerInput { get; private set; }

    public GameSession WithControllerInput(Func<DateTime>? lastInput)
    {
        LastControllerInput = lastInput;
        return this;
    }
    /// <summary>True if the undervolt was active this session (for crash handling).</summary>
    public bool UndervoltApplied { get; private set; }

    /// <summary>Target chosen in-game with the quick switch, if any (kept as the game's new target).</summary>
    public int? FinalTarget => _quickCap;

    private int? Cap => _quickCap ?? EffectiveCap ?? game.FpsTarget;

    // Live state shared with the quick switch (called from the controller/hotkey threads).
    private readonly Lock _capLock = new();
    private RtssClient? _rtss;
    private string _renderExe = "";
    private ThermalGovernor? _guard;
    private int? _quickCap;
    private string? _note;
    private DateTime _noteUntil;

    /// <summary>In-game target switch: +1 = next target up, -1 = down. Applied instantly through RTSS.</summary>
    public void ChangeTarget(int direction)
    {
        lock (_capLock)
        {
            if (_rtss is null) { Note("FPS target switch needs RTSS"); return; }
            var maxHz = Display?.MaxRefreshHz ?? 0;
            int[] ladder = [.. new[] { 60 }.Concat(LauncherSettings.FpsTargets).Where(t => maxHz <= 0 || t <= maxHz - 3)];
            var current = Cap ?? ladder[^1];
            var idx = Array.FindIndex(ladder, t => t >= current);
            if (idx < 0) idx = ladder.Length - 1;
            var next = ladder[Math.Clamp(idx + direction, 0, ladder.Length - 1)];
            if (next == current) { Note($"Target {current}"); return; }
            if (!_rtss.SetFramerateLimit(_renderExe, next)) { Note("Couldn't change the cap"); return; }
            _quickCap = next;
            if (_guard is not null) _guard = new ThermalGovernor(next, GuardOptions, GuardTriggerC);
            Note($"Target {next}");
            Status?.Invoke($"FPS target changed to {next} in-game");
        }
    }

    // ---------------------------------------------------------------- sleep / wake
    private readonly SleepPauseTracker _sleep = new();
    private GameFreezer? _freezer;
    private volatile IReadOnlyCollection<int> _gamePids = [];
    /// <summary>The game's processes right now (empty until it has started).</summary>
    public IReadOnlyCollection<int> GamePids => _gamePids;
    private nint _gameWindow;

    private void OnPowerEvent(PowerEvent e)
    {
        var pause = settings.PauseOnSleep && game.PauseOnSleep && _freezer is not null;
        switch (e)
        {
            case PowerEvent.DisplayOff or PowerEvent.Suspend when pause:
                if (!_sleep.TryPause(DateTimeOffset.Now)) return;
                var pids = _gamePids;
                _gameWindow = DesktopState.ForegroundOf(pids);
                var frozen = _freezer!.Freeze(pids); // synchronous: the system may sleep within a second or two
                Status?.Invoke(frozen > 0 ? "Device sleeping: game paused" : "Device sleeping: couldn't pause the game (protected process)");
                break;
            case PowerEvent.DisplayOn or PowerEvent.Resume when pause:
                if (_sleep.TryBeginResume()) _ = Task.Run(ResumeAfterWakeAsync);
                break;
            case PowerEvent.Resume:
                _ = Task.Run(async () => { await Task.Delay(1500); OnResume(); });
                break;
        }
    }

    /// <summary>Waits for sign-in (if the lock screen is up), lets the GPU and audio settle, then unpauses.</summary>
    private async Task ResumeAfterWakeAsync()
    {
        while (_sleep.IsResuming && !DesktopState.IsUnlocked()) await Task.Delay(500);
        await Task.Delay(1500);
        if (!_sleep.IsResuming) return; // went back to sleep while waiting
        _freezer!.Unfreeze();
        var slept = _sleep.CompleteResume(DateTimeOffset.Now);
        OnResume();
        DesktopState.BringBack(_gameWindow);
        Status?.Invoke(slept is { } d ? $"Woke up after {FormatSpan(d)}: game resumed" : "Game resumed");
    }

    private static string FormatSpan(TimeSpan d) => d.TotalHours >= 1 ? $"{(int)d.TotalHours} h {d.Minutes} min" : d.TotalMinutes >= 1 ? $"{(int)d.TotalMinutes} min" : $"{d.Seconds} s";

    private int? _livePower;
    private bool _hud;
    private volatile bool _tctlSet;

    /// <summary>This session set the APU power limit (and puts it back after sleep itself).</summary>
    public bool OwnsPowerLimit { get { lock (_capLock) return _livePower is not null; } }

    /// <summary>Quick HUD (View + LB held): shows the target and power line until released.</summary>
    public void SetHud(bool open) => _hud = open;

    private string OsdMarker => Path.Combine(paths.Root, "rtss-osd-off.txt");

    private void MarkOsdOff(string exe)
    {
        try { File.WriteAllText(OsdMarker, exe); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private void ClearOsdMarker()
    {
        try { File.Delete(OsdMarker); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>If a previous run was closed while the counters were hidden, RTSS's display for that game is still switched off: switch it back on.</summary>
    private void RestoreOsdLeftOff(RtssClient? rtss)
    {
        try
        {
            if (rtss is null || !File.Exists(OsdMarker)) return;
            var exe = File.ReadAllText(OsdMarker).Trim();
            if (exe.Length > 0 && rtss.SetOsdEnabled(exe, true)) Status?.Invoke("Switched RTSS's on-screen display back on (it was left off by an earlier session)");
            File.Delete(OsdMarker);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private volatile bool _overlayHidden;
    private bool _osdTurnedOff;

    /// <summary>Starts with the overlay hidden (remembered from PS + Right).</summary>
    public bool StartOverlayHidden { get; init; }

    /// <summary>
    /// PS + Right: hide every FPS counter (ours, and RTSS/Afterburner's for this game) or bring them back.
    /// FPS is still recorded. Returns the new state (true = hidden).
    /// </summary>
    public bool ToggleOverlayHidden()
    {
        _overlayHidden = !_overlayHidden;
        RtssClient? rtss;
        string? exe;
        lock (_capLock) { rtss = _rtss; exe = _renderExe; }
        if (_overlayHidden)
        {
            RtssClient.ClearOsd();
            if (rtss is not null && exe is not null)
            {
                MarkOsdOff(exe); // written first: if the launcher dies while hidden, the next start switches RTSS's display back on
                _osdTurnedOff = rtss.SetOsdEnabled(exe, false);
                if (!_osdTurnedOff) ClearOsdMarker();
            }
        }
        else
        {
            if (_osdTurnedOff && rtss is not null && exe is not null) rtss.SetOsdEnabled(exe, true);
            _osdTurnedOff = false;
            ClearOsdMarker();
            Note("Overlay on", 3);
        }
        Status?.Invoke(_overlayHidden ? "FPS counters hidden (still recording)" : "FPS counters shown");
        return _overlayHidden;
    }

    /// <summary>In-game power change, ±5 W per press (needs RyzenAdj).</summary>
    public void ChangePower(int direction)
    {
        lock (_capLock)
        {
            if (RyzenAdj is null || _livePower is not { } now) { Note("Power control needs RyzenAdj"); return; }
            var next = Math.Clamp(now + direction * 5, 10, PowerMaxWatts);
            if (next == now) { Note($"Power {now} W"); return; }
            if (!SetPower(next)) { Note("Couldn't change power"); return; }
            _livePower = next;
            _powerGov = null; // you're in charge now
            if (_auto is not null && !_autoSimulated) { _auto = null; Trace?.Invoke("Auto TDP paused: you changed the power limit by hand."); }
            LearnedWatts = null;
            Note($"Power {next} W");
            Status?.Invoke($"Power limit changed to {next} W in-game");
        }
    }

    /// <summary>
    /// After sleep/resume the firmware resets power limits and the Curve Optimizer, and RTSS can drop
    /// its cap; put ours back.
    /// </summary>
    public void OnResume()
    {
        lock (_capLock)
        {
            if (RyzenAdj is not null && _livePower is { } w) RyzenAdj.Apply(w, PowerMaxWatts);
            if (RyzenAdj is not null && UndervoltApplied && UndervoltOffset is { } uv) RyzenAdj.ApplyUndervolt(uv, game.Id);
            if (RyzenAdj is not null && _tctlSet) RyzenAdj.ApplyTctlCap(settings.TctlCapC);
            if (_rtss is not null && (_guard?.CurrentCap ?? Cap) is { } cap) { _rtss.ReloadProfile(_renderExe); _rtss.SetFramerateLimit(_renderExe, cap); }
            Note("Settings restored after sleep");
        }
        Status?.Invoke("Resumed from sleep: power, undervolt and FPS cap re-applied");
    }

    // ---- auto TDP log: one CSV per session so decisions can be checked against how the game felt

    private void OpenAutoCsv()
    {
        try
        {
            var dir = Path.Combine(paths.Root, "auto-tdp");
            Directory.CreateDirectory(dir);
            foreach (var old in Directory.EnumerateFiles(dir, "*.csv").Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-14))) File.Delete(old);
            var safe = string.Concat(game.Name.Where(c => char.IsLetterOrDigit(c) || c == ' ')).Trim().Replace(' ', '-');
            _autoCsv = new StreamWriter(Path.Combine(dir, $"{safe}-{DateTime.Now:yyyyMMdd-HHmm}.csv")) { AutoFlush = true };
            _autoCsvLastRow = null;
            _autoCsv.WriteLine($"# {game.Name}, target {AutoTdpTarget} FPS, {(_autoSimulated ? "observe" : "on")}, range {AutoTdpMinWatts}-{AutoTdpMaxWatts} W, build {System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "unknown"}");
            _autoCsv.WriteLine("seconds,limit_w,frames,fps,low1_fps,drawn_w,temp_c,thermal_hold,new_limit_w,note,target_fps,cap_fps,cpu_c,gpu_c,cpu_w,cpu_load,gpu_load,gpu_hotspot_c,gpu_w,cpu_mhz,gpu_mhz,fan_rpm,gap_s,thermal_limit_pct,throttle_reason");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _autoCsv = null; }
    }

    /// <summary>When the last CSV row was written: a long gap between rows means the whole system stalled (a freeze), which the sensor columns can't show.</summary>
    private DateTimeOffset? _autoCsvLastRow;
    private DateTime _autoLastTick = DateTime.MinValue;

    private void WriteAutoCsv(DateTimeOffset start, int limit, AutoTdpSample s, AutoTdpDecision? d, int target, int? cap, double? cpuC = null, double? gpuC = null, double? watts = null, SensorReading? extra = null)
    {
        try
        {
            var gap = _autoCsvLastRow is { } prevRow ? (DateTimeOffset.Now - prevRow).TotalSeconds : 0;
            _autoCsvLastRow = DateTimeOffset.Now;
            _autoCsv?.WriteLine(string.Join(',', ((DateTimeOffset.Now - start).TotalSeconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), limit, s.Frames,
                s.Fps.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), s.LowFps.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                s.DrawnWatts?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "", s.TempC?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                s.ThermalHold ? 1 : 0, d?.Watts?.ToString() ?? "", d is null ? "" : "\"" + d.Reason.Replace("\"", "'") + "\"", target, cap?.ToString() ?? "",
                cpuC?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "", gpuC?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                watts?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                // Appended at the end so older logs still parse. Blank when the sensor source doesn't give it.
                extra?.CpuLoad?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "", extra?.GpuLoad?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                extra?.GpuHotspotC?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "", extra?.GpuPowerW?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                extra?.CpuClockMhz?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "", extra?.GpuClockMhz?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                extra?.FanRpm?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "", gap.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                // Windows' own thermal throttle (100 = none) and why (1 heat, 2 current). Blank when the device exposes no thermal zone.
                extra?.ThermalLimitPct?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "", extra?.ThrottleReason?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? ""));
        }
        catch (IOException) { _autoCsv = null; }
    }

    private void FinishAutoTdp()
    {
        _autoCsv?.Dispose();
        _autoCsv = null;
        if (_auto is not { } g) return;
        AutoTdpLearned = _autoSimulated ? null : g.Summary();
        if (_autoSimulated)
        {
            AutoTdpReport = g.AverageDrawn is { } drawn
                ? $"Auto TDP (observed, nothing changed): it would have averaged {g.AverageLimit:0} W (up to {g.MaxUsed} W); the game drew {drawn:0} W on average, {g.PeakDrawn:0} W at most."
                : $"Auto TDP (observed): it would have averaged {g.AverageLimit:0} W, but the chip's power can't be read, so it couldn't tell how much the game really needs.";
        }
        else if (g.Summary() is { } p)
            AutoTdpReport = $"Auto TDP: {AutoTdpTarget} FPS held at {p.Min}–{p.Max} W (usually {p.Typical} W), {g.AverageLimit:0} W on average.";
        if (AutoTdpReport is not null) Trace?.Invoke(AutoTdpReport);
    }

    private void Note(string text, int seconds = 4)
    {
        _note = text;
        _noteUntil = DateTime.Now.AddSeconds(seconds);
    }

    /// <summary>A short line in the RTSS overlay (e.g. the trainer's hotkeys).</summary>
    public void ShowNote(string text, int seconds) => Note(text, seconds);

    private EtwFpsTracker? _fps;
    private FrameTimeRecorder? _bench;
    private DateTimeOffset _benchStart, _benchEnd;
    private double? _benchMaxGpu;
    private readonly Lock _benchLock = new();

    /// <summary>Starts a fixed-length capture alongside the session (benchmark hotkey).</summary>
    public bool StartBenchmark(int seconds)
    {
        lock (_benchLock)
        {
            if (_fps is null || _bench is not null) return false;
            _bench = new FrameTimeRecorder();
            _benchStart = DateTimeOffset.Now;
            _benchEnd = _benchStart.AddSeconds(Math.Clamp(seconds, 10, 600));
            _benchMaxGpu = null;
            _fps.SetSink(_bench);
        }
        Status?.Invoke($"Benchmark started ({seconds}s)");
        Native.MessageBeep(0x40);
        return true;
    }

    /// <summary>Clears every shader cache found, skipping files in use. Returns bytes freed and files skipped.</summary>
    private static (long Freed, int Skipped) ClearShaderCaches()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var low = Path.Combine(Path.GetDirectoryName(local)!, "LocalLow");
        long freed = 0; var skipped = 0;
        foreach (var c in ShaderCacheTool.Locations(local, low)) { var (f, sk) = ShaderCacheTool.Clear(c); freed += f; skipped += sk; }
        return (freed, skipped);
    }

    /// <summary>Runs the session. Everything it changed is put back however it ends: normally, on a failed launch, an error or a cancel.</summary>
    public async Task<SessionSummary> RunAsync(bool launchAsAdmin, CancellationToken ct)
    {
        var undo = new FitzLauncher.Core.Sessions.SessionUndo(line => Trace?.Invoke(line));
        try { return await RunSessionAsync(undo, launchAsAdmin, ct).ConfigureAwait(false); }
        finally
        {
            _tctlSet = false; // a late resume must not set it again after it is put back
            await undo.RunAsync().ConfigureAwait(false);
        }
    }

    private async Task<SessionSummary> RunSessionAsync(FitzLauncher.Core.Sessions.SessionUndo undo, bool launchAsAdmin, CancellationToken ct)
    {
        Trace?.Invoke(FitzLauncher.Core.Diagnostics.LogExtract.SessionMarker + game.Name);
        var useGameMode = settings.GameMode.Enabled && game.UseGameMode;
        var tuning = SystemAdvisor.Tune(hardware, settings.GameMode.TrimBackgroundMemory);
        var installDir = GameScanner.ResolveInstallRoot(game);
        var renderExe = Path.GetFileName(game.LastScan?.RenderExePath ?? game.ExePath);

        if (useGameMode)
        {
            Status?.Invoke("Game Mode: preparing…");
            undo.Add("Game Mode", () => { foreach (var line in gameMode.Restore()) Status?.Invoke(line); });
            foreach (var line in await Task.Run(() => gameMode.ActivatePreLaunch(settings.GameMode, tuning, settings.CoreParkingOff, game.AudioProfile), ct)) Status?.Invoke(line);
        }

        // Resource guard: free GPU, CPU and memory before the game loads. Everything is recorded first and undone at the end.
        var applier = ResourceMemory is not null && useGameMode ? new ResourceApplier(paths, line => Trace?.Invoke(line)) : null;
        if (applier is not null) undo.Add("background apps", () => { foreach (var line in applier.RestoreAll()) { ResourceReport.Add(line); Status?.Invoke(line); } });
        if (applier is not null && ResourceLaunchActions.Count > 0)
        {
            await Task.Run(() =>
            {
                foreach (var a in ResourceLaunchActions)
                {
                    if (applier.Apply(a.App, a.Action) == 0) continue;
                    ResourceLaunchApplied.Add(a);
                    Trace?.Invoke("Resource guard: " + a.Reason);
                }
            }, ct).ConfigureAwait(false);
            if (ResourceLaunchApplied.Count > 0)
            {
                string Names(FreeAction action) => string.Join(", ", ResourceLaunchApplied.Where(a => a.Action == action).Select(a => a.App.Name).Distinct(StringComparer.OrdinalIgnoreCase));
                var parts = new List<string>();
                if (Names(FreeAction.Restrain) is { Length: > 0 } held) parts.Add($"held back {held}");
                if (Names(FreeAction.Pause) is { Length: > 0 } paused) parts.Add($"paused {paused}");
                if (Names(FreeAction.Close) is { Length: > 0 } closed) parts.Add($"closed {closed}");
                if (Names(FreeAction.TrimMemory) is { Length: > 0 } trimmed) parts.Add($"freed idle memory from {trimmed}");
                var line = "Resource guard: " + string.Join("; ", parts);
                ResourceReport.Add(line);
                Status?.Invoke(line);
            }
        }

        // Cooling: CPU boost mode for the session (restored afterwards, or at the next start after a crash).
        var cooling = Cooling is { BoostMode: { } boost } ? new CoolingController(paths) : null;
        if (cooling is not null) undo.Add("CPU boost", cooling.Restore);
        if (cooling is not null && cooling.ApplyBoost(Cooling!.BoostMode!.Value))
            Status?.Invoke(Cooling.BoostMode == 0 ? "Cooling: CPU boost off" : "Cooling: CPU boost set to efficient");

        // AMD features (Anti-Lag, Chill, RSR, AFMF…): global driver settings, applied now and restored afterwards.
        if (Amd is { Any: true } amdProfile)
        {
            undo.Add("AMD settings", () => AmdFeatures.RestoreAfterSession(paths));
            var line = await Task.Run(() => AmdFeatures.ApplyForSession(paths, amdProfile), ct);
            if (line is not null) Status?.Invoke(line);
        }

        // Controller tuning starts before the game, so the game only ever sees the tuned virtual pad.
        using var remapper = Controller is { Enabled: true } cp ? new ControllerRemapper(cp, paths, line => Status?.Invoke(line), line => Trace?.Invoke(line)) { CalmPolling = settings.CalmControllerPolling } : null;
        remapper?.Start();

        // BlueStacks games: optional shader cache clear, and Lossless Scaling set to 2x (both put back after the session).
        var lsfgPlan = game.IsAndroid && game.Lsfg2x ? Lsfg.Plan(game.FpsTarget ?? 60) : null;
        var lsfg = lsfgPlan is not null ? new LsfgApplier(paths) : null;
        if (lsfg is not null) undo.Add("Lossless Scaling", lsfg.Restore);
        if (game.IsAndroid && game.ClearShadersOnLaunch)
        {
            var (freed, _) = await Task.Run(() => ClearShaderCaches(), ct).ConfigureAwait(false);
            if (freed > 0) Status?.Invoke($"Shader caches cleared ({freed / 1024 / 1024} MB)");
        }
        if (lsfg is not null && lsfgPlan is not null && await Task.Run(() => lsfg.Apply(lsfgPlan), ct).ConfigureAwait(false) is { } lsfgLine) Status?.Invoke(lsfgLine);

        var start = DateTimeOffset.Now;
        var args = game.IsAndroid
            ? BlueStacks.LaunchArguments(game.BlueStacksInstance ?? "Pie64", game.AndroidPackage!)
            : $"{game.Arguments} {game.OptimizerArguments} {ExtraArguments}".Trim();
        var pid = GameLauncher.Start(game.ExePath, args, launchAsAdmin);
        Status?.Invoke($"Started {game.Name}");
        Launched?.Invoke();

        var tracker = new GameProcessTracker(pid, installDir);
        tracker.Refresh();
        _gamePids = [.. tracker.Pids];

        // ---------------------------------------------------------------- sleep / wake
        _freezer = new GameFreezer(paths);
        using var power = new PowerEvents();
        power.Changed += OnPowerEvent;
        undo.Add("sleep handling", () =>
        {
            power.Changed -= OnPowerEvent;
            if (_sleep.IsPaused) { _freezer.Unfreeze(); _sleep.CompleteResume(DateTimeOffset.Now); }
            if (settings.IdleSleepInGame) PowerRequestOverride.Clear(paths);
        });
        var overridden = settings.IdleSleepInGame
            && PowerRequestOverride.Set(paths, new[] { Path.GetFileName(game.ExePath), renderExe });
        if (settings.IdleSleepInGame && !overridden) Status?.Invoke("Couldn't stop the game holding the screen on (needs the launcher to run as admin).");
        if (settings.PauseOnSleep && !power.Working) Status?.Invoke("Sleep notifications unavailable; pause-on-sleep is off for this session.");
        using var fps = new EtwFpsTracker();
        _fps = fps;
        if (settings.TrackFps && !fps.Start(tracker.Contains) && fps.Error is { } err) Status?.Invoke(err);

        // ---------------------------------------------------------------- RTSS: thermal guard + overlay
        var rtss = hardware is { RtssInstalled: true, RtssPath: { } rp } ? new RtssClient(rp) : null;
        // The game's own RTSS cap before this session changes it, so it can be put back (yours, not just one Fitz set).
        var capBefore = hardware?.RtssPath is { } rtssDir ? RtssClient.ReadFramerateLimit(rtssDir, renderExe) : null;
        // Make RTSS pick up profile edits made before launch (frame limit, limiter mode).
        rtss?.ReloadProfile(renderExe);
        // On a screen slower than the target (e.g. a 60 Hz TV), cap just under its refresh for this session.
        var capChanged = false;
        var idleCapUsed = false;
        undo.Add("FPS cap", () =>
        {
            ThermalGovernor? endGuard;
            lock (_capLock) { endGuard = _guard; _rtss = null; }
            if (endGuard is not { IsThrottling: true } && !capChanged && _quickCap is null && !idleCapUsed) return;
            // Put back what should stay: an in-game choice, the optimised cap, or no cap if none was set.
            var hadCap = game.AppliedChanges.Any(c => c.Action is RtssFrameLimitAction);
            rtss?.SetFramerateLimit(renderExe, _quickCap ?? (hadCap && game.FpsTarget is { } original ? original : capBefore ?? 0));
        });
        capChanged = rtss is not null && EffectiveCap is { } ec && ec != game.FpsTarget && rtss.SetFramerateLimit(renderExe, ec);
        if (capChanged) Status?.Invoke(EffectiveCap == 0 ? "No FPS cap on this screen" : $"Cap {EffectiveCap} FPS on this screen ({Display?.MaxRefreshHz} Hz)");
        // Frame generation doubles what the screen shows, so RTSS holds the real frames at the base rate.
        if (lsfgPlan is not null && rtss is not null && rtss.SetFramerateLimit(renderExe, lsfgPlan.BaseFps))
        {
            capChanged = true;
            Status?.Invoke($"Cap {lsfgPlan.BaseFps} FPS (shown as {lsfgPlan.OutputFps} with frame generation)");
        }
        var lsfgGuard = lsfgPlan is not null ? new Lsfg.GpuGuard(lsfgPlan) : null;
        var guard = settings.ThermalGuard.Enabled && game.ThermalGuard && Cap is { } cap and > 0 && rtss is not null
            ? new ThermalGovernor(cap, GuardOptions, GuardTriggerC)
            : null;
        lock (_capLock)
        {
            _rtss = rtss;
            _renderExe = renderExe;
            _guard = guard;
        }

        // ---------------------------------------------------------------- APU power limit
        var powerSet = false;
        if (RyzenAdj is not null && PowerWatts is { } watts)
        {
            var original = RyzenAdj.SaveOriginal();
            undo.Add("the power limit", RyzenAdj.Restore);
            powerSet = RyzenAdj.Apply(watts, PowerMaxWatts);
            if (!powerSet) Trace?.Invoke($"RyzenAdj could not set {watts} W: {RyzenAdj.LastError}");
            Status?.Invoke(powerSet ? $"Power limit {watts} W" + (original is not null ? $" (was {original.StapmW:0} W)" : "") : "Couldn't set the power limit (RyzenAdj failed)");
        }
        if (RyzenAdj is not null && settings.TctlCapEnabled)
        {
            undo.Add("the heat cap", () => { _tctlSet = false; RyzenAdj.RestoreTctl(); });
            var tctlSet = _tctlSet = RyzenAdj.ApplyTctlCap(settings.TctlCapC);
            var heatCap = TctlCap.Clamp(settings.TctlCapC);
            Status?.Invoke(!tctlSet ? "Couldn't set the heat cap: " + RyzenAdj.LastError
                : RyzenAdj.TctlReadback is { } seen
                    ? (seen == heatCap ? $"Heat cap {heatCap} C (chip confirms it eases off there before it hard-throttles)" : $"Heat cap {heatCap} C sent, but the chip reports {seen} C, so it may not have taken")
                    : $"Heat cap {heatCap} C sent (the chip's limit couldn't be read back to confirm it)");
        }
        if (powerSet) lock (_capLock) _livePower = PowerWatts;
        if (AutoTdpWhyNot is { } blocked)
        {
            AutoTdpStartNote = $"Auto TDP isn't running: {blocked}.";
            Status?.Invoke(AutoTdpStartNote);
            Note(AutoTdpStartNote, 12);
        }
        else if (AutoTdp == AutoTdpMode.On && !powerSet)
        {
            AutoTdpStartNote = "Auto TDP isn't running: RyzenAdj couldn't set the power limit on this device (Settings → Power limit → Test). If OneXConsole locks the limit, turn off its TDP control." + (RyzenAdj?.LastError is { Length: > 0 } adjError ? $" RyzenAdj said: {adjError}" : "");
            Status?.Invoke(AutoTdpStartNote);
            Note("Auto TDP isn't running: couldn't set the power limit", 12);
        }
        if (AutoTdpWhyNot is null && AutoTdp != AutoTdpMode.Off && (powerSet || AutoTdp == AutoTdpMode.Observe) && (Cap is > 0 ? Cap : AutoTdpFallbackTarget) is { } autoTarget and > 0)
        {
            if (Cap is not > 0) Status?.Invoke($"Auto TDP: this game has no FPS target, so it holds your default ({autoTarget} FPS) or better");
            _autoSimulated = AutoTdp == AutoTdpMode.Observe;
            var startWatts = _autoSimulated ? (int)Math.Round(RyzenAdj?.Read()?.StapmW ?? 45) : PowerWatts!.Value;
            _auto = new AutoTdpGovernor(autoTarget, AutoTdpMinWatts, AutoTdpMaxWatts, startWatts, simulated: _autoSimulated, thermalTriggerC: Cooling?.AutoTdpTriggerC(settings.ThermalGuard.TriggerC) ?? settings.ThermalGuard.TriggerC, learnedTypical: AutoTdpLearnedTypical);
            AutoTdpTarget = autoTarget;
            AutoTdpStartNote = _autoSimulated
                ? $"Auto TDP is watching (not changing anything): it logs the power it would use to hold {autoTarget} FPS"
                : $"Auto TDP on: holding {autoTarget} FPS with the least power ({AutoTdpMinWatts}–{AutoTdpMaxWatts} W), starting at {_auto.Current} W";
            Status?.Invoke(AutoTdpStartNote);
            OpenAutoCsv();
        }
        else if (powerSet && LivePowerTuning && Cap is > 0 and { } powerTarget)
        {
            _powerGov = new PowerGovernor(PowerWatts!.Value, PowerMinWatts, PowerMaxWatts, powerTarget);
            LearnedTarget = powerTarget;
            Status?.Invoke($"Power: finding the lowest limit that holds {powerTarget} FPS (starting at {PowerWatts} W)");
        }

        // ---------------------------------------------------------------- Curve Optimizer undervolt
        if (RyzenAdj is not null && UndervoltOffset is { } uvOffset and < 0)
        {
            UndervoltApplied = RyzenAdj.ApplyUndervolt(uvOffset, game.Id);
            Status?.Invoke(UndervoltApplied ? $"Undervolt {uvOffset} (Curve Optimizer)" : "Couldn't apply the undervolt; this APU or BIOS may not allow it" + (RyzenAdj.LastError is { Length: > 0 } uvError ? $". RyzenAdj said: {uvError}" : ""));
            if (!UndervoltApplied) RyzenAdj.ClearCrashMarker();
            else undo.Add("the undervolt", RyzenAdj.ClearUndervolt); // the crash marker stays only if this never runs (freeze, power loss)
        }
        if (settings.ThermalGuard.Enabled && game.ThermalGuard && rtss is null && game.FpsTarget is not null)
            Status?.Invoke("Thermal guard needs RTSS to change the cap live; only alerts are active.");
        var overlayLayout = game.Overlay ?? settings.EffectiveOverlay;
        var overlay = overlayLayout.Enabled && rtss is not null;
        RestoreOsdLeftOff(rtss);
        undo.Add("the on-screen display", () =>
        {
            if (overlay) RtssClient.ClearOsd();
            if (_osdTurnedOff && rtss is not null) { rtss.SetOsdEnabled(renderExe, true); _osdTurnedOff = false; } // never leave RTSS's OSD off
            ClearOsdMarker();
        });
        if (StartOverlayHidden && rtss is not null) ToggleOverlayHidden();

        // ---------------------------------------------------------------- closed-loop telemetry (SPEC §12)
        if (ClosedLoop != ClosedLoopMode.Off && settings.TrackFps)
        {
            var (antiCheat, hasPowerProfile) = await Task.Run(() => (GameModLayout.Detect(installDir, game.ExePath).HasAntiCheat, PowerPlans.GetActive().guid is not null), ct).ConfigureAwait(false);
            var sampler2 = new ProcessResourceSampler();
            var vramCounters = new GpuProcessCounters();
            var diskCounters = new DiskActivity();
            sampler2.Sample(); // the first reading has no CPU figures; take it now so the next one does
            var telemetryResources = applier ?? new ResourceApplier(paths, line => Trace?.Invoke(line));
            var hooks = new ClosedLoopHooks
            {
                GamePids = () => _gamePids,
                Context = () => new TunerContext(_auto is not null && !_autoSimulated, _guard?.IsThrottling == true, antiCheat, hasPowerProfile, Display?.MaxRefreshHz ?? 0, hardware?.IsApu == true),
                Temperatures = () => { lock (_tempLock) return _lastTemps; },
                GetCap = () => _guard?.CurrentCap ?? Cap,
                // While the thermal guard is cooling things down it owns the cap: the tuner doesn't touch it then.
                SetCap = n => { lock (_capLock) return _rtss is not null && _guard?.IsThrottling != true && _rtss.SetFramerateLimit(_renderExe, n); },
                BackgroundApps = () =>
                {
                    var keep = new HashSet<int>(_gamePids) { Environment.ProcessId };
                    foreach (var extra in ResourceProtectedPids?.Invoke() ?? []) keep.Add(extra);
                    return ResourcePlanner.Group(sampler2.Sample(), keep);
                },
                Extras = () =>
                {
                    var vramTotalMb = hardware?.PrimaryGpu?.VramBytes / (1024.0 * 1024);
                    var used = vramTotalMb > 0 ? vramCounters.DedicatedVramMb(_gamePids) : null;
                    var disk = diskCounters.QueueAndLatency();
                    double? watts; int? cap;
                    lock (_tempLock) watts = _lastWatts;
                    lock (_capLock) cap = _livePower;
                    return new TunerExtras(used / vramTotalMb * 100, watts, cap, disk?.Queue, disk?.ReadMs);
                },
                RtssPath = hardware?.RtssPath ?? "",
                RenderExe = renderExe,
                Toast = a => Alert?.Invoke(a),
                Log = line => Trace?.Invoke(line),
            };
            var telemetry = new ClosedLoopSession(ClosedLoop, hooks, new ClosedLoopApplier(paths, hooks, telemetryResources, cpuTopology, settings.GameMode.NeverCloseProcesses), () => fps.Error);
            telemetry.Updated += snap => ClosedLoopUpdated?.Invoke(snap);
            fps.SetFrameListener(telemetry.OnFrame);
            _telemetry = telemetry;
            undo.Add("the telemetry tuner", async () =>
            {
                _telemetry = null;
                await telemetry.EndAsync().ConfigureAwait(false);
                if (applier is null) foreach (var line in telemetryResources.RestoreAll()) Status?.Invoke(line);
            });
            telemetry.Start(ct);
            Status?.Invoke(ClosedLoop == ClosedLoopMode.WatchOnly ? "Telemetry tuner: watching only, nothing will be changed." : "Telemetry tuner: on.");
        }

        // ---------------------------------------------------------------- CPU pinning
        var affinity = CpuAffinityPlanner.Plan(cpuTopology, game.CorePinning);
        var pinned = new HashSet<int>();
        void Pin(IEnumerable<int> pids)
        {
            if (affinity is null) return;
            foreach (var p in pids.Where(pinned.Add))
            {
                try
                {
                    using var proc = Process.GetProcessById(p);
                    proc.ProcessorAffinity = (nint)(long)affinity.Mask;
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Protected by anti-cheat or already gone; leave it alone.
                }
            }
        }
        Pin(tracker.Pids);
        if (affinity is not null) Status?.Invoke($"CPU: {affinity.Description}");

        // The slower Game Mode steps run while the game is loading.
        if (useGameMode)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
            tracker.Refresh();
            Pin(tracker.Pids);
            foreach (var line in await gameMode.ActivatePostLaunchAsync(settings.GameMode, tuning, tracker.Pids, ct)) Status?.Invoke(line);
        }
        // ---------------------------------------------------------------- overlay hook check (SPEC §20): read-only, once, never for anti-cheat games
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(20), ct).ConfigureAwait(false);
                var protectedGame = GameModLayout.Detect(installDir, game.ExePath).HasAntiCheat;
                var (canRead, modules) = OverlayHookReader.ReadModules(_gamePids, protectedGame);
                var report = OverlayAdvisor.Check(modules, canRead, PlayStationPads.Shared.Connected.Count > 0);
                OverlayCheck = report;
                Trace?.Invoke("Overlay check: " + report.Summary);
                if (report.Hits.Count > 0) ResourceReport.Add("Overlay hooks in this game: " + string.Join(", ", report.Hits.Select(h => h.App)) + ".");
            }
            catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException) { }
        }, ct);
        MemoryCleaner.TrimSelf();

        // ---------------------------------------------------------------- monitor loop
        double? maxCpu = null, maxGpu = null, sumCpu = 0, sumGpu = 0;
        double gpuLoadSum = 0;
        var gpuLoadSamples = 0;
        var cpuHistory = new Queue<ThermalSample>();
        var gpuHistory = new Queue<ThermalSample>();
        int cpuSamples = 0, gpuSamples = 0, alerts = 0, emptyPolls = 0, tick = 0;
        // Polls run every 1 s in play, 2 s when idle; the old 2 s-tick jobs (process list 4 s, minute jobs) keep their real-time cadence.
        double elapsedS = 0, prevElapsedS = 0; var pollMs = SessionPolling.InGameMs; var fpsNoted = false;
        bool Every(int seconds) => (int)(elapsedS / seconds) != (int)(prevElapsedS / seconds);
        DateTime? cpuHotSince = null, gpuHotSince = null, lastCpuAlert = null, lastGpuAlert = null;
        var priorityRaised = new HashSet<int>(tracker.Pids);
        var timerHonoured = new HashSet<int>();
        using var crashWatch = new CrashDetector.Watch();
        crashWatch.Track(tracker.Pids);
        // The live resource resGuard watches GPU, CPU and memory together and takes over from the CPU-only limiter.
        var resGuard = applier is not null && settings.ResourceGuard.LiveGuard ? new ResourceGuardLive(ResourceMemory!, game.Name) : null;
        var sampler = resGuard is not null ? new ProcessResourceSampler() : null;
        foreach (var a in ResourceLaunchApplied.Where(a => a.Action == FreeAction.Restrain)) resGuard?.MarkRestrained(a.App.Name);
        (string? Name, double Cpu) guardTop = (null, 0);
        var dipBlame = new FitzLauncher.Core.Fps.DipBlame();
        var dips = new List<FitzLauncher.Core.Fps.FpsDip>();
        var cpuTimes = settings.DiagnosticLogging ? new CpuTimeReader() : null; // reads every process, so only when asked for
        var guardStutters = 0;
        double? guardTemp = null;
        var guardCalm = false;
        var lastGuardAt = double.NegativeInfinity;
        var limiter = settings.BackgroundLimiter && resGuard is null ? new BackgroundLimiter { NeverTouch = settings.GameMode.NeverCloseProcesses } : null;
        if (limiter is not null) undo.Add("background app priorities", limiter.RestoreAll);
        if (limiter is not null) limiter.Throttled += msg => Status?.Invoke(msg);
        var idleGov = settings.AdaptiveCap && rtss is not null ? new IdleCapGovernor(settings.AdaptiveIdleSeconds, settings.AdaptiveIdleCap) : null;
        DateTime? lastLoopAt = null;
        var lastAsleep = _sleep.Asleep;
        var sensorsFrozenNoted = false;

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(pollMs));
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (LowPowerSleep.Asleep) continue; // nothing to watch while the device sleeps; keeps the chip idle
                tick++;
                prevElapsedS = elapsedS; elapsedS += pollMs / 1000.0;
                // A long gap between checks = the PC (or the launcher) stalled or slept; the sensors then repeat old values, so this check must not move power.
                var loopNow = DateTime.UtcNow;
                var loopGapS = lastLoopAt is { } ll ? (loopNow - ll).TotalSeconds : 0;
                lastLoopAt = loopNow;
                var asleepNow = _sleep.Asleep;
                var stalled = StallEvidence.IsStall(loopGapS);
                if (stalled) Trace?.Invoke(StallEvidence.GapNote(loopGapS, asleepNow > lastAsleep));
                lastAsleep = asleepNow;
                var nextMs = SessionPolling.IntervalMs(idleGov is { Idle: true });
                if (nextMs != pollMs) { pollMs = nextMs; timer.Period = TimeSpan.FromMilliseconds(pollMs); }
                try
                {
                    if (!fpsNoted && elapsedS >= 60) { fpsNoted = true; Trace?.Invoke($"FPS capture after a minute: {fps.PrimaryRecorder?.FrameCount ?? 0} frames counted, {fps.TestPresentsIgnored} DXGI test presents left out"); }
                    // Process list every 4 s; sensors every 2 s.
                    if (Every(4))
                    {
                        // One process scan feeds both the game tracker and the resource guard. While nothing is wrong the guard looks every 8 s, not 4 s.
                        var guardDue = resGuard is not null && sampler is not null && applier is not null
                            && !(settings.CalmGuardSampling && guardCalm && elapsedS - lastGuardAt < GuardSampling.CalmSeconds - 0.5);
                        var scan = guardDue ? Process.GetProcesses() : null;
                        var alive = tracker.Refresh(scan);
                        var graceOver = DateTimeOffset.Now - start > TimeSpan.FromSeconds(30);
                        emptyPolls = alive == 0 ? emptyPolls + 1 : 0;
                        if (emptyPolls >= 2 && graceOver) { if (scan is not null) foreach (var sp in scan) sp.Dispose(); break; }
                        Pin(tracker.Pids);
                        crashWatch.Track(tracker.Pids);
                        _gamePids = [.. tracker.Pids];
                        limiter?.Tick(tracker.Pids);
                        if (guardDue && resGuard is not null && sampler is not null && applier is not null)
                        {
                            lastGuardAt = elapsedS;
                            var keep = new HashSet<int>(tracker.Pids) { Environment.ProcessId };
                            foreach (var extra in ResourceProtectedPids?.Invoke() ?? []) keep.Add(extra);
                            var apps = ResourcePlanner.Group(sampler.Sample(snapshot: scan), keep);
                            if (scan is not null) foreach (var sp in scan) sp.Dispose();
                            var busiest = apps.Where(a => AppClassifier.MayTouch(a.Name)).MaxBy(a => a.CpuPercent);
                            guardTop = (busiest?.Name, busiest?.CpuPercent ?? 0);
                            // Judge only real play: not the first half minute, a benchmark, or the idle cap.
                            if (graceOver && idleGov is not { Idle: true } && BenchmarkSecondsLeft() is null)
                            {
                                var recNow = fps.PrimaryRecorder;
                                var (frames, avgFps, lowFps) = recNow?.RecentStats(4) ?? (0, 0, 0);
                                var stutters = recNow?.StutterEventCount ?? 0;
                                var mem = MemoryCleaner.Snapshot();
                                ThermalGovernor? capGuard;
                                lock (_capLock) capGuard = _guard;
                                var result = resGuard.Tick(DateTimeOffset.UtcNow, apps, new MachineState(mem.TotalMb, mem.FreeMb),
                                    new PerfSample(frames > 0 ? avgFps : 0, lowFps, guardTemp, Math.Max(0, stutters - guardStutters), capGuard?.CurrentCap ?? Cap));
                                var newStutters = Math.Max(0, stutters - guardStutters);
                                guardStutters = stutters;
                                guardCalm = GuardSampling.IsCalm(elapsedS, newStutters + result.Apply.Count + result.Undo.Count, guardTemp,
                                    mem.TotalMb > 0 ? mem.FreeMb * 100.0 / mem.TotalMb : 100, resGuard.Restrained.Count);
                                foreach (var a in result.Apply)
                                {
                                    if (applier.Apply(a.App, a.Action) == 0) continue;
                                    ResourceReport.Add(a.Reason);
                                    Trace?.Invoke("Resource guard: " + a.Reason);
                                }
                                foreach (var u in result.Undo) applier.Undo(u.Name);
                                foreach (var n in result.Notes) { ResourceReport.Add(n); ResourceVerdicts.Add(n); Trace?.Invoke("Resource guard: " + n); }
                            }
                            // Apps that are held back stay held back when they start new processes (browser tabs).
                            foreach (var a in apps.Where(a => resGuard.Restrained.Contains(a.Name))) applier.Apply(a, FreeAction.Restrain);
                        }
                        if (useGameMode && TimerOptOut.ShouldApply(hardware?.OsBuild ?? 0, settings.GameMode.HighResolutionTimer && settings.GameMode.TimerOnWindows11))
                        {
                            var freshTimer = tracker.Pids.Where(timerHonoured.Add).ToList();
                            if (freshTimer.Count > 0 && GameModeController.HonourTimerRequests(freshTimer) > 0) Trace?.Invoke("Timer: game set to honour its own timer request");
                        }
                        if (useGameMode && settings.GameMode.RaiseGamePriority)
                        {
                            var fresh = tracker.Pids.Where(priorityRaised.Add).ToList();
                            if (fresh.Count > 0) GameModeController.RaiseGamePriority(fresh, settings.GameMode.HighGamePriority);
                            if (fresh.Count > 0 && settings.GameMode.RaiseIoPriority) Optimization.ProcessIoPriority.RaiseToHigh(fresh);
                        }
                    }

                    var r = temps.ReadWithin(TimeSpan.FromSeconds(3));
                    if (temps.LastReadMs > 1000 && temps.AbandonedReads <= 5) Trace?.Invoke($"Sensor read took {temps.LastReadMs} ms{(r.CpuTempC is null && r.GpuTempC is null ? " and was abandoned, so this check had no temperatures" : "")}");
                    if (temps.Source == "sensors stopped updating" != sensorsFrozenNoted)
                    {
                        sensorsFrozenNoted = !sensorsFrozenNoted;
                        Trace?.Invoke(sensorsFrozenNoted ? "Sensors repeated the same temperature, power and GPU load for 8 checks in a row, so they were ignored" : "Sensors are updating again");
                    }
                    lock (_tempLock) { _lastTemps = (r.CpuTempC, r.GpuTempC); _lastWatts = r.CpuPowerW; }
                    guardTemp = r.CpuTempC is null && r.GpuTempC is null ? null : Math.Max(r.CpuTempC ?? 0, r.GpuTempC ?? 0);
                    if (r.CpuTempC is { } c) { maxCpu = Math.Max(maxCpu ?? 0, c); sumCpu += c; cpuSamples++; }
                    if (r.GpuTempC is { } g) { maxGpu = Math.Max(maxGpu ?? 0, g); sumGpu += g; gpuSamples++; }
                    if (r.GpuLoad is { } gl) { gpuLoadSum += gl; gpuLoadSamples++; }
                    Push(cpuHistory, new ThermalSample(r.CpuTempC, r.CpuLoad, null));
                    Push(gpuHistory, new ThermalSample(r.GpuTempC, r.GpuLoad, r.GpuPowerW));
                    if (settings.TrackFps)
                    {
                        var (_, avg, low) = fps.PrimaryRecorder?.RecentStats(2) ?? (0, 0, 0);
                        var busiest = limiter?.LastTop ?? guardTop;
                        if (dipBlame.Update(DateTimeOffset.UtcNow, low, avg, r.CpuLoad, cpuTimes?.Read(), tracker.Pids, Environment.ProcessorCount, busiest.Name, busiest.Cpu) is { } dip)
                        {
                            dips.Add(dip);
                            Trace?.Invoke(dip.Line);
                        }
                    }
                    // 95% GPU ceiling: frame generation needs headroom, so the real frame cap steps down when the GPU is maxed out.
                    if (lsfgGuard is not null && rtss is not null && _guard?.IsThrottling != true && lsfgGuard.Update(r.GpuLoad) is { } lsfgCap && rtss.SetFramerateLimit(renderExe, lsfgCap))
                        Note($"GPU near its limit: real frames {lsfgCap} FPS");
                    if (_samples.Count < 20_000)
                    {
                        var top = limiter?.LastTop ?? guardTop;
                        _samples.Add(new FitzLauncher.Core.Fps.ContextSample(DateTimeOffset.UtcNow, r.CpuTempC, r.GpuTempC, r.CpuLoad, r.GpuLoad,
                            MemoryCleaner.FreePercent(), top.Name, top.Cpu, _guard?.IsThrottling == true,
                            _disk.BusyPercent(), (DateTimeOffset.UtcNow - _lastPowerChange).TotalSeconds < 4, fps.CurrentFps, r.Watts));
                    }

                    // Live analysis: once a minute, look at the session so far and say (once per cause) what is dragging it down.
                    if (Every(60) && BenchmarkSecondsLeft() is null)
                    {
                        var analysisNow = FitzLauncher.Core.Fps.SessionAnalyst.Analyze(game, start.ToUniversalTime(), _samples, settings.CpuTempAlertC, settings.GpuTempAlertC);
                        if (FitzLauncher.Core.Fps.SessionAnalyst.NextLiveNote(analysisNow, _liveAnalysisShown) is { } found)
                        {
                            Note(found.Short, 10);
                            Trace?.Invoke($"Analysis: {found.Title}: {found.Evidence}");
                        }
                    }

                    if (CheckSustained(r.CpuTempC, settings.CpuTempAlertC, ref cpuHotSince, ref lastCpuAlert))
                    { alerts++; Alert?.Invoke(new TempAlert("CPU", r.CpuTempC!.Value, settings.CpuTempAlertC, ThermalDiagnosis.Explain("CPU", [.. cpuHistory], settings.CpuTempAlertC))); }
                    if (CheckSustained(r.GpuTempC, settings.GpuTempAlertC, ref gpuHotSince, ref lastGpuAlert))
                    { alerts++; Alert?.Invoke(new TempAlert("GPU", r.GpuTempC!.Value, settings.GpuTempAlertC, ThermalDiagnosis.Explain("GPU", [.. gpuHistory], settings.GpuTempAlertC))); }

                    ThermalGovernor? currentGuard;
                    lock (_capLock) currentGuard = _guard;
                    // While Auto TDP can still cool the chip by lowering power, the FPS-cap guard waits (unless it's very hot).
                    var guardMayStepDown = _auto is not { CanCoolByPower: true };
                    if (currentGuard?.Update(r.CpuTempC, r.GpuTempC, DateTime.Now, guardMayStepDown) is { } newCap && rtss!.SetFramerateLimit(renderExe, newCap))
                    {
                        Status?.Invoke(currentGuard.IsThrottling ? $"Thermal guard: running hot, cap lowered to {newCap} FPS" : $"Thermal guard: cooled down, cap back to {newCap} FPS");
                        // Cooler modes also trim the APU's power while hot, and give it back once cool.
                        if (Cooling is { GuardLowersPower: true } && powerSet)
                            lock (_capLock)
                                if (_livePower is { } lpw)
                                {
                                    var nextW = currentGuard.IsThrottling ? Math.Max(10, lpw - 5) : Math.Min(PowerWatts!.Value, lpw + 5);
                                    if (nextW != lpw && SetPower(nextW))
                                    {
                                        _livePower = nextW;
                                        if (!_autoSimulated) _auto?.Resync(nextW); // Auto TDP must work from the limit that is really set
                                    }
                                }
                    }

                    // Adaptive cap: no input for a while (menus, maps, cutscenes) → lower cap; any input → back.
                    // The thermal guard wins while it's cooling things down.
                    if (idleGov is not null && currentGuard is not { IsThrottling: true } && (currentGuard?.CurrentCap ?? Cap) is { } normalCap)
                    {
                        var keys = InputIdle.SinceLastKeyboardOrMouse();
                        var pad = LastControllerInput is { } lci ? DateTime.UtcNow - lci() : TimeSpan.MaxValue;
                        var since = keys < pad ? keys : pad;
                        if (idleGov.Update(since, normalCap) is { } idleCap && rtss!.SetFramerateLimit(renderExe, idleCap))
                        {
                            idleCapUsed = true;
                            if (idleGov.Idle) Note($"Idle: cap {idleCap}");
                        }
                    }

                    // Auto TDP: raise fast when frames dip at the limit, creep down while the target is held with room to spare.
                    // A slow tick (RyzenAdj takes 0.4-0.6 s, the process scan) makes PeriodicTimer fire the next one at once: a second reading 0.1 s later
                    // counted the same frames and temperature twice (logged as repeated seconds with gaps of 2.0 and 0.1), so that one is skipped.
                    if (_auto is { } ag && idleGov is not { Idle: true } && BenchmarkSecondsLeft() is null && !stalled && (DateTime.UtcNow - _autoLastTick).TotalSeconds >= 0.5)
                    {
                        ag.DeferTrims = DateTime.UtcNow < _deferTrimsUntil;
                        _autoLastTick = DateTime.UtcNow;
                        var (frames, avg, low) = fps.PrimaryRecorder?.RecentStats(6) ?? (0, 0, 0);
                        // Frames counted above the cap (110 held, 121 counted in the logs) are not real headroom: count the game as at its cap.
                        if ((currentGuard?.CurrentCap ?? Cap) is { } capNow and > 0 && avg > capNow) avg = capNow;
                        var hot = Math.Max(r.CpuTempC ?? 0, r.GpuTempC ?? 0);
                        var sample = new AutoTdpSample(frames, avg, low, r.Watts, hot > 0 ? hot : null, currentGuard?.IsThrottling == true, r.GpuLoad);
                        var before = ag.Current;
                        if ((currentGuard?.CurrentCap ?? Cap) is { } heldTo and > 0) ag.SetTarget(heldTo); // the target it's holding right now
                        var decision = ag.Update(sample, DateTime.UtcNow);
                        WriteAutoCsv(start, before, sample, decision, ag.Target, currentGuard?.CurrentCap ?? Cap, r.CpuTempC, r.GpuTempC, r.Watts, r);
                        if (decision is { } dec)
                        {
                            Trace?.Invoke("Auto TDP" + (_autoSimulated ? " (observing, not applied)" : "") + ": " + dec.Reason);
                            if (!_autoSimulated && dec.Watts is { } nw)
                            {
                                if (SetPower(nw))
                                {
                                    lock (_capLock) _livePower = nw;
                                    Note($"TDP {nw} W");
                                }
                                else
                                {
                                    int? applied;
                                    lock (_capLock) applied = _livePower;
                                    ag.Resync(applied ?? before);   // the overlay must show what is really set
                                }
                            }
                        }
                    }

                    // Live power tuning: the governor follows the target unless the thermal guard or idle cap is in charge.
                    if (_powerGov is { } gov && currentGuard is not { IsThrottling: true } && idleGov is not { Idle: true } && BenchmarkSecondsLeft() is null)
                    {
                        int? targetNow;
                        lock (_capLock) targetNow = _livePower;
                        if (gov.Update(fps.CurrentFps, DateTime.UtcNow) is { } w && w != targetNow && SetPower(w))
                        {
                            lock (_capLock) _livePower = w;
                            Note($"Power {w} W");
                        }
                        LearnedWatts = gov.Learned;
                    }

                    // Vendor apps sometimes re-apply their own power limit; re-assert ours every minute.
                    int? livePower;
                    lock (_capLock) livePower = _livePower;
                    if (_auto is not null && !_autoSimulated && powerSet && Every(60) && livePower is { } al)
                    {
                        // Auto TDP changes the limit often, so check about once a minute (reading the chip is itself a hit) that nothing else (OneXConsole's own per-game
                        // TDP) has changed it back; put ours back, and say so once if it keeps happening.
                        if (RyzenAdj!.Read() is { } actual && Math.Abs(actual.StapmW - al) > 1.5)
                        {
                            SetPower(al);
                            if (++_autoOverrides >= 2 && !_autoWarned)
                            {
                                _autoWarned = true;
                                Status?.Invoke("Something else keeps changing the power limit (probably OneXConsole's per-game TDP). Turn that off for this game so Auto TDP stays in charge.");
                            }
                        }
                    }
                    else if (powerSet && Every(60) && livePower is { } lp) RyzenAdj!.Apply(lp, PowerMaxWatts);

                    if (AutoBenchmark is { } ab && !_autoBenchStarted && DateTimeOffset.Now - start >= TimeSpan.FromSeconds(ab.Warmup) - _sleep.Asleep)
                    {
                        _autoBenchStarted = StartBenchmark(ab.Seconds);
                        if (_autoBenchStarted) Note($"A/B test: recording {ab.Seconds}s", 6);
                    }
                    CheckBenchmark(r.GpuTempC);

                    var recorder = fps.PrimaryRecorder;
                    var p99 = recorder?.FrameTimePercentile(99) ?? 0;
                    var live = new LiveStats(fps.CurrentFps, p99 > 0 ? 1000 / p99 : 0, r.CpuTempC, r.GpuTempC, r.GpuLoad,
                        DateTimeOffset.Now - start, currentGuard?.CurrentCap ?? Cap, currentGuard?.IsThrottling ?? false, BenchmarkSecondsLeft(),
                        DateTime.Now < _noteUntil ? _note : null);
                    if (overlay && (!_overlayHidden || _hud))
                    {
                        var other = overlayLayout.AvoidDuplicates ? OsdTextAnalyzer.Analyze(RtssClient.ReadOtherOsdText()) : (OtherOsd?)null;
                        RtssClient.SetOsdText(_hud ? HudLine(live, livePower) : OverlayFormatter.Format(overlayLayout,
                            new OverlayValues(live.Fps, live.OnePercentLow, r.Watts, r.CpuTempC, r.GpuTempC, r.GpuLoad, live.Cap, live.ThermalThrottling,
                                live.BenchmarkSecondsLeft, live.Note, DateTime.Now, other, _auto?.Current, _autoSimulated)));
                        if (other is { } seen && !_osdReported && (seen.ShowsFps || seen.ShowsPower || seen.Temperatures > 0))
                        {
                            _osdReported = true;
                            Trace?.Invoke($"Overlay: another on-screen display is showing {(seen.ShowsFps ? "FPS, " : "")}{(seen.ShowsPower ? "power, " : "")}{seen.Temperatures} temperature(s); Fitz leaves those out");
                        }
                    }
                    Live?.Invoke(live);
                }
                catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or KeyNotFoundException or FormatException or System.ComponentModel.Win32Exception)
                {
                    // One bad reading must never stop the overlay and the governor for the rest of the session.
                    if (++_tickErrors <= 5) Trace?.Invoke($"Session check skipped after an error: {e.GetType().Name}: {e.Message}");
                }
            }
        }
        catch (OperationCanceledException) { /* launcher closing */ }

        // ---------------------------------------------------------------- wrap up
        _tctlSet = false; // a late resume must not set it again after it is put back
        var end = DateTimeOffset.Now;
        CheckBenchmark(null, force: true);
        fps.Stop();
        _fps = null;
        FinishAutoTdp();
        // The game has ended: put everything back before the reports are written.
        await undo.RunAsync().ConfigureAwait(false);

        var finalRecorder = fps.PrimaryRecorder ?? new FrameTimeRecorder();
        var summary = finalRecorder.Summarise(game, start, end, Cap);
        summary.DisplayKey = Display?.Key;
        summary.DisplayWidth = Display?.Width ?? 0;
        summary.DisplayHeight = Display?.Height ?? 0;
        summary.RenderScale = RenderScale;
        summary.MaxCpuTempC = maxCpu;
        summary.MaxGpuTempC = maxGpu;
        summary.AvgCpuTempC = cpuSamples > 0 ? sumCpu / cpuSamples : null;
        summary.AvgGpuTempC = gpuSamples > 0 ? sumGpu / gpuSamples : null;
        summary.TempAlerts = alerts;
        summary.AvgGpuLoad = gpuLoadSamples > 0 ? gpuLoadSum / gpuLoadSamples : null;
        summary.PowerWatts = _auto is { } done && !_autoSimulated ? (int)Math.Round(done.AverageLimit) : powerSet ? LearnedWatts ?? PowerWatts : null; // the lowest that held, when tuned live
        summary.LimiterMode = LimiterMode;
        summary.Setup = SetupSnapshot.Capture(game, settings.ResourceGuard);
        summary.Setup.GuardSteps = [.. ResourceLaunchApplied.Select(a => ResourceMemory.ActionKey(a.App.Name, a.Action)).Distinct().Order()];
        summary.AsleepSeconds = Math.Round(_sleep.Asleep.TotalSeconds);

        // Stutter detective: match each spike with what the PC was doing at that moment.
        if (summary.HasFpsData && fps.PrimaryRecorder is { } rec)
        {
            StutterReport = FitzLauncher.Core.Fps.StutterDetective.Analyze(game, start.ToUniversalTime(), end.ToUniversalTime(), rec.Stutters, _samples, settings.CpuTempAlertC, settings.GpuTempAlertC);
            try { Json.Save(Path.Combine(paths.Root, "stutters", $"{game.Id:N}.json"), StutterReport); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        // Frame-drop and temperature-spike analysis, kept for the last few sessions so repeat causes show.
        if (summary.HasFpsData)
        {
            Analysis = FitzLauncher.Core.Fps.SessionAnalyst.Analyze(game, start.ToUniversalTime(), _samples, settings.CpuTempAlertC, settings.GpuTempAlertC);
            try
            {
                var file = Path.Combine(paths.Root, "analysis", $"{game.Id:N}.json");
                var history = Json.Load<FitzLauncher.Core.Fps.GameAnalysisHistory>(file) ?? new() { GameId = game.Id };
                history.Add(Analysis);
                Json.Save(file, history);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        }

        if (summary.HasFpsData)
        {
            try { Json.Save(Path.Combine(paths.Root, "dips", $"{game.Id:N}.json"), FitzLauncher.Core.Fps.SessionDips.Build(game.Id, start.ToUniversalTime(), end.ToUniversalTime(), _samples, dips)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        // Crash check: abnormal exit code, or Windows logged an "Application Error" for the game exe.
        var crashCode = crashWatch.CrashExitCode();
        var module = await Task.Run(() => CrashDetector.FaultingModule(renderExe, start)).ConfigureAwait(false);
        if (crashCode is not null || module is not null)
        {
            summary.Crashed = true;
            summary.FaultingModule = module ?? $"exit code 0x{crashCode:X8}";
            Status?.Invoke($"{game.Name} crashed ({summary.FaultingModule})");
        }

        store.AppendSession(summary);
        return summary;

        bool CheckSustained(double? value, double threshold, ref DateTime? hotSince, ref DateTime? lastAlert)
        {
            if (value is not { } v || v < threshold) { hotSince = null; return false; }
            hotSince ??= DateTime.Now;
            if ((DateTime.Now - hotSince.Value).TotalSeconds < settings.TempAlertSustainSeconds) return false;
            if (lastAlert is { } la && (DateTime.Now - la).TotalMinutes < 2) return false;
            lastAlert = DateTime.Now;
            return true;
        }
    }

    private static void Push(Queue<ThermalSample> q, ThermalSample s)
    {
        q.Enqueue(s);
        while (q.Count > 90) q.Dequeue(); // last ~3 minutes
    }

    private int? BenchmarkSecondsLeft()
    {
        lock (_benchLock) return _bench is null ? null : Math.Max(0, (int)(_benchEnd - DateTimeOffset.Now).TotalSeconds);
    }

    private void CheckBenchmark(double? gpuTemp, bool force = false)
    {
        FrameTimeRecorder? done;
        DateTimeOffset started;
        lock (_benchLock)
        {
            if (_bench is null) return;
            if (gpuTemp is { } g) _benchMaxGpu = Math.Max(_benchMaxGpu ?? 0, g);
            if (!force && DateTimeOffset.Now < _benchEnd) return;
            done = _bench;
            started = _benchStart;
            _bench = null;
            _fps?.SetSink(null);
        }
        var s = done.Summarise(game, started, DateTimeOffset.Now, Cap);
        if (!s.HasFpsData) { Status?.Invoke("Benchmark cancelled: not enough frames captured."); return; }
        s.MaxGpuTempC = _benchMaxGpu;
        var label = $"{Cap?.ToString() ?? "uncapped"} target · {(Display is { } d ? d.Label + " · " : "")}{RenderScale}% render · {game.AppliedChanges.Select(c => c.TweakId).Distinct().Count()} tweaks";
        var result = BenchmarkResult.From(s, label, game.AppliedChanges.Select(c => c.TweakId));
        store.AppendBenchmark(result);
        Native.MessageBeep(0x40);
        Status?.Invoke($"Benchmark done: avg {result.AverageFps:0}, 1% low {result.OnePercentLowFps:0}");
        BenchmarkCompleted?.Invoke(result);
    }

    /// <summary>Quick HUD line while View + LB is held.</summary>
    internal static string HudLine(LiveStats l, int? powerW)
    {
        var parts = new List<string> { $"{l.Fps:0} FPS", $"target {l.Cap?.ToString() ?? "none"}" };
        if (powerW is { } w) parts.Add($"power {w} W");
        if (l.GpuTempC is { } g) parts.Add($"GPU {g:0}°C");
        if (l.CpuTempC is { } c) parts.Add($"CPU {c:0}°C");
        parts.Add(powerW is null ? "D-pad up/down: target" : "D-pad up/down: target, left/right: power");
        if (l.Note is { } note) parts.Add(note);
        return string.Join("  ·  ", parts);
    }

}

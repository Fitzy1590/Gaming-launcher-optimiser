using FitzLauncher.Core.Models;
using FitzLauncher.Core.Upscalers;

namespace FitzLauncher.Core.Optimization;

/// <summary>
/// The per-game settings a session ran with. Stored on the session so the baseline can bring back the whole
/// setup that held the target, not just render scale and watts. Null means "use my global default".
/// Smooth mode is left out on purpose: it carries its own undo record.
/// </summary>
public sealed class SetupSnapshot
{
    public CoolingMode? Cooling { get; set; }
    public AutoTdpMode? AutoTdp { get; set; }
    public FitzLauncher.Core.Telemetry.ClosedLoopMode? ClosedLoop { get; set; }
    public CorePinning CorePinning { get; set; } = CorePinning.Auto;
    public bool ThermalGuard { get; set; } = true;
    public bool UseGameMode { get; set; } = true;
    public bool PowerAuto { get; set; } = true;
    public FitzLauncher.Core.Audio.AudioProfile? AudioProfile { get; set; }

    /// <summary>Resource guard switches the session ran with. Global settings, so they are only ever turned on, never off, when restored. Null = not recorded.</summary>
    public bool? GuardEnabled { get; set; }
    public bool? GuardLive { get; set; }
    /// <summary>What the guard did to other apps at this session's launch ("app|Action"). Shown as a note; the guard itself re-learns what helps.</summary>
    public List<string> GuardSteps { get; set; } = [];

    /// <summary>"None", "OptiScaler" or "AMD NR" as installed in the game; null = not recorded. Restoring it needs a download, so it is advice only.</summary>
    public string? Upscaler { get; set; }
    public string? UpscalerMode { get; set; }

    private static string Describe(string step)
    {
        var parts = step.Split('|');
        return parts.Length == 2 && Enum.TryParse<FreeAction>(parts[1], out var a)
            ? $"{ResourcePlanner.Verb(a).ToLowerInvariant()} {parts[0]}" : step;
    }

    public static string UpscalerKind(IEnumerable<AppliedChange> ledger) =>
        OptiScalerStatus.IsAmdNr(ledger) ? "AMD NR" : OptiScalerStatus.IsInstalled(ledger) ? "OptiScaler" : "None";

    public static SetupSnapshot Capture(Game g, ResourceGuardOptions? guard = null) => new()
    {
        Cooling = g.Cooling, AutoTdp = g.AutoTdp, ClosedLoop = g.ClosedLoop, CorePinning = g.CorePinning,
        ThermalGuard = g.ThermalGuard, UseGameMode = g.UseGameMode, PowerAuto = g.PowerAuto, AudioProfile = g.AudioProfile,
        GuardEnabled = guard?.Enabled, GuardLive = guard?.LiveGuard,
        Upscaler = UpscalerKind(g.AppliedChanges), UpscalerMode = OptiScalerStatus.ConfiguredMode(g.AppliedChanges),
    };

    /// <summary>
    /// Writes the snapshot onto the game and returns plain-English lines for what changed. With <paramref name="guard"/>,
    /// the resource guard is switched on if that session had it on (never off). The upscaler is never installed here:
    /// a difference is reported as a line to act on from the game page.
    /// </summary>
    public List<string> ApplyTo(Game g, ResourceGuardOptions? guard)
    {
        var changed = ApplyTo(g);
        if (guard is not null)
        {
            if (GuardEnabled == true && !guard.Enabled) { guard.Enabled = true; changed.Add("resource guard: on"); }
            if (GuardEnabled == true && GuardLive == true && !guard.LiveGuard) { guard.LiveGuard = true; changed.Add("live resource guard: on"); }
        }
        if (GuardSteps.Count > 0) changed.Add("that session's resource guard steps: " + string.Join(", ", GuardSteps.Select(Describe)));
        var now = UpscalerKind(g.AppliedChanges);
        if (Upscaler is { } u && u != now)
            changed.Add(u == "None" ? $"that session ran without {now}: remove it on the game page to match"
                : $"that session used {u}{(UpscalerMode is { } m ? $" ({m})" : "")}: install it on the game page to match");
        else if (Upscaler is "OptiScaler" or "AMD NR" && UpscalerMode is { } mode && mode != OptiScalerStatus.ConfiguredMode(g.AppliedChanges))
            changed.Add($"that session used {Upscaler} at {mode}: change it on the game page to match");
        return changed;
    }

    public List<string> ApplyTo(Game g)
    {
        var changed = new List<string>();
        void Set<T>(string label, T current, T value, Action<T> write)
        {
            if (EqualityComparer<T>.Default.Equals(current, value)) return;
            write(value);
            changed.Add($"{label}: {value?.ToString() ?? "default"}");
        }
        Set("cooling", g.Cooling, Cooling, v => g.Cooling = v);
        Set("Auto TDP", g.AutoTdp, AutoTdp, v => g.AutoTdp = v);
        Set("telemetry tuner", g.ClosedLoop, ClosedLoop, v => g.ClosedLoop = v);
        Set("core pinning", g.CorePinning, CorePinning, v => g.CorePinning = v);
        Set("thermal guard", g.ThermalGuard, ThermalGuard, v => g.ThermalGuard = v);
        Set("Game Mode", g.UseGameMode, UseGameMode, v => g.UseGameMode = v);
        Set("power control", g.PowerAuto, PowerAuto, v => g.PowerAuto = v);
        Set("sound profile", g.AudioProfile, AudioProfile, v => g.AudioProfile = v);
        return changed;
    }
}

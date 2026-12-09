using FitzLauncher.Core.Models;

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

    public static SetupSnapshot Capture(Game g) => new()
    {
        Cooling = g.Cooling, AutoTdp = g.AutoTdp, ClosedLoop = g.ClosedLoop, CorePinning = g.CorePinning,
        ThermalGuard = g.ThermalGuard, UseGameMode = g.UseGameMode, PowerAuto = g.PowerAuto, AudioProfile = g.AudioProfile,
    };

    /// <summary>Writes the snapshot onto the game and returns plain-English lines for what actually changed.</summary>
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

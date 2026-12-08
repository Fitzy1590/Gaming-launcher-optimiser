namespace FitzLauncher.Core.Overlays;

public sealed record OverlayHit(string App, string Note);

public sealed record OverlayReport(string Summary, IReadOnlyList<OverlayHit> Hits);

/// <summary>Plain-English advice about overlay hooks (SPEC §20). Read-only: it only describes, never changes anything.</summary>
public static class OverlayAdvisor
{
    private const string SteamPad = "Steam Input needs this overlay for non-Xbox controllers in some games, so leave it on if your pad misbehaves without it.";

    /// <param name="canReadModules">False when the game's module list is hidden (anti-cheat or access denied).</param>
    public static OverlayReport Check(IEnumerable<string> loadedModules, bool canReadModules, bool nonXboxController)
    {
        if (!canReadModules) return new("Can't see inside this game (protected).", []);

        var hits = new List<OverlayHit>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in loadedModules)
        {
            var o = OverlayCatalog.Find(m);
            if (o is null || !seen.Add(o.App)) continue;
            var note = o.NeededByFitz ? $"{o.Cost} Needed by Fitz: don't block it."
                : o.App == "Steam" && nonXboxController ? $"{o.Cost} {SteamPad}"
                : o.Cost;
            hits.Add(new(o.App, note));
        }
        return hits.Count == 0 ? new("No overlay hooks found in this game.", hits)
            : new($"{hits.Count} overlay hook{(hits.Count == 1 ? "" : "s")} found in this game.", hits);
    }

    /// <summary>Warnings for files that carry a Deny rule (set by another tool such as ZeroHook) which Fitz or a controller needs.</summary>
    public static IReadOnlyList<string> BlockWarnings(IEnumerable<string> blockedFiles, bool nonXboxController)
    {
        var warnings = new List<string>();
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in blockedFiles)
        {
            var o = OverlayCatalog.Find(f);
            if (o is null || !done.Add(o.App)) continue;
            if (o.NeededByFitz)
                warnings.Add($"{o.App} is blocked by another tool. Fitz's frame counter and frame caps need it. In ZeroHook, open the Exclusions List and tick RTSS.");
            else if (o.App == "Steam" && nonXboxController)
                warnings.Add("The Steam overlay is blocked and a non-Xbox controller is connected. Some games need that overlay for the controller. In ZeroHook, open the Exclusions List and tick Steam overlay.");
        }
        return warnings;
    }
}

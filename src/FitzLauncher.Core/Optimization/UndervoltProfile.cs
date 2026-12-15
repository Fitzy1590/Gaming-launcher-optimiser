using System.Globalization;
using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Optimization;

/// <summary>
/// Per-game Curve Optimizer value (SPEC §21). A game with its own value uses it instead of the global ladder.
/// Always within -30..0. The tier table is a starting guess, not a measurement.
/// </summary>
public static class UndervoltProfile
{
    public const int Min = -30;

    public static int Clamp(int offset) => Math.Clamp(offset, Min, 0);

    /// <summary>Lower power leaves less headroom per core, so it tolerates a deeper offset.</summary>
    public static int TierFor(int watts) => watts <= 15 ? -20 : watts <= 25 ? -15 : -10;

    /// <summary>Saved baseline, else the power tier, never deeper than a settled global value.</summary>
    public static int Recommended(Game game, LauncherSettings s, int watts)
    {
        if (game.UndervoltBaselineSet && game.UndervoltRecommended is { } saved) return Clamp(saved);
        var tier = TierFor(watts);
        return s.UndervoltEnabled && s.UndervoltSettled && s.UndervoltCurrent < 0 ? Math.Max(tier, Clamp(s.UndervoltCurrent)) : tier;
    }

    public static int ApplyRecommended(Game game, LauncherSettings s, int watts)
    {
        var v = Recommended(game, s, watts);
        game.UndervoltCurrent = v;
        return v;
    }

    /// <summary>Makes the game's current value its permanent baseline. Does nothing without an own value.</summary>
    public static void SaveBaseline(Game game)
    {
        if (game.UndervoltCurrent is not { } cur) return;
        game.UndervoltRecommended = Clamp(cur);
        game.UndervoltBaselineSet = true;
    }

    /// <summary>The offset a session should use: the game's own value, else the global ladder (when switched on).</summary>
    public static int Effective(Game game, LauncherSettings s) =>
        game.UndervoltCurrent is { } own ? Clamp(own) : s.UndervoltEnabled ? Clamp(s.UndervoltCurrent) : 0;

    /// <summary>Backs this game's own value off one step and drops its baseline. Null when it has none to back off.</summary>
    public static string? AfterCrash(Game game)
    {
        if (game.UndervoltCurrent is not { } cur || cur >= 0) return null;
        game.UndervoltCurrent = Math.Min(0, Clamp(cur) + UndervoltLadder.Step);
        game.UndervoltBaselineSet = false;
        return $"A crash happened with this game's undervolt active, so it was backed off to {game.UndervoltCurrent} and its saved baseline was cleared.";
    }

    /// <summary>AMD does not publish this; about 3 mV per count is a community figure. Display only.</summary>
    /// <summary>True when RyzenAdj itself crashed (0xC0000005 access violation, as exit -1073741819): this chip does not support Curve Optimizer through it, so asking again only crashes it again.</summary>
    public static bool IsToolCrash(int exitCode) => unchecked((uint)exitCode) == 0xC0000005u;

    public static int EstimateMv(int offset) => Math.Abs(Clamp(offset)) * 3;

    public static string FormatMarker(int offset, Guid? gameId) =>
        gameId is { } id ? $"{offset.ToString(CultureInfo.InvariantCulture)}|{id}" : offset.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads the crash marker; the old format (offset only) has no game.</summary>
    public static (int Offset, Guid? GameId) ParseMarker(string text)
    {
        var parts = text.Trim().Split('|');
        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var offset)) return (0, null);
        return (offset, parts.Length > 1 && Guid.TryParse(parts[1], out var id) ? id : null);
    }
}

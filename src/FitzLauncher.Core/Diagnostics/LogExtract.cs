namespace FitzLauncher.Core.Diagnostics;

/// <summary>Picks the part of launcher.log worth sending: everything since the last game started, within a size limit.</summary>
public static class LogExtract
{
    public const string SessionMarker = "=== Session start: ";
    public const int MaxLines = 6000;
    public const int LeadIn = 100;

    public static List<string> LastSession(IReadOnlyList<string> lines, int maxLines = MaxLines)
    {
        var start = lines.Count - 1;
        while (start >= 0 && !lines[start].Contains(SessionMarker, StringComparison.Ordinal)) start--;
        // No session in the log: the newest lines are the best there is.
        var from = start < 0 ? Math.Max(0, lines.Count - 400) : Math.Max(0, start - LeadIn);
        var part = lines.Skip(from).ToList();
        if (part.Count <= maxLines) return part;

        // Too long: every dip line stays, and the newest other lines fill the rest.
        var room = Math.Max(0, maxLines - part.Count(IsDip));
        var keep = new bool[part.Count];
        for (var i = part.Count - 1; i >= 0; i--)
            if (IsDip(part[i])) keep[i] = true;
            else if (room > 0) { keep[i] = true; room--; }
        var kept = part.Where((_, i) => keep[i]).ToList();
        kept.Insert(0, $"({part.Count - kept.Count} older lines of this session left out)");
        return kept;
    }

    private static bool IsDip(string line) => line.Contains("FPS dip:", StringComparison.Ordinal);
}

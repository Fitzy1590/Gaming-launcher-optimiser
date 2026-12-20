namespace FitzLauncher.Core.Telemetry;

public enum PlaybookStatus { AutoResolved, NeedsYou }
public enum PlaybookAction { None, ToggleMemoryIntegrity }

/// <summary>One line of the playbook card: what was found, what was done or what you can do, and an optional one-tap button.</summary>
public sealed record PlaybookItem(string Key, string Title, string Detail, PlaybookStatus Status, PlaybookAction Action = PlaybookAction.None, string? ButtonLabel = null);

/// <summary>Builds the playbook card (SPEC §23) from what the tuner decided and what the machine looks like. Pure; the page only shows it.</summary>
public static class Playbook
{
    public static IReadOnlyList<PlaybookItem> Build(IEnumerable<ClosedLoopLogEntry> log, bool memoryIntegrityOn, bool memoryIntegrityTurnedOffByFitz)
    {
        var items = new List<PlaybookItem>();
        // Newest decision per rule: an Apply or Advise that is still in force (no Release or Undo after it).
        foreach (var g in log.Where(e => e.Rule is not null && e.Type != TunerActionType.Note).GroupBy(e => e.Rule!.Value))
        {
            var last = g.OrderBy(e => e.At).Last();
            if (last.Type is TunerActionType.Release or TunerActionType.Undo) continue;
            var done = last.Type == TunerActionType.Apply && last.Applied;
            items.Add(new PlaybookItem(g.Key.ToString(), Title(g.Key), last.Text, done ? PlaybookStatus.AutoResolved : PlaybookStatus.NeedsYou));
        }

        if (memoryIntegrityTurnedOffByFitz)
            items.Add(new PlaybookItem("MemoryIntegrity", "Memory integrity is off (set by Fitz)",
                "Restart Windows for it to take effect. Anti-cheat games that need it on will not start while it is off. One tap puts it back.",
                PlaybookStatus.NeedsYou, PlaybookAction.ToggleMemoryIntegrity, "Turn memory integrity back on"));
        else if (memoryIntegrityOn)
            items.Add(new PlaybookItem("MemoryIntegrity", "Windows memory integrity is on",
                "It can cost a few percent of frame rate in some games. Turning it off lowers security, needs a restart, and some anti-cheat games need it on. Undo is one tap.",
                PlaybookStatus.NeedsYou, PlaybookAction.ToggleMemoryIntegrity, "Turn off memory integrity"));
        return items;
    }

    private static string Title(TunerRule r) => r switch
    {
        TunerRule.CpuBound => "Processor-bound",
        TunerRule.GpuBound => "Graphics-bound",
        TunerRule.MicroStutter => "Stutter",
        TunerRule.Thermal => "Too hot",
        TunerRule.VramBound => "Video memory full",
        TunerRule.PowerLimited => "At the power limit",
        TunerRule.DiskStall => "Drive struggling",
        _ => r.ToString(),
    };
}

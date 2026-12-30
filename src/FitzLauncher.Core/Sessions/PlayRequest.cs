using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Sessions;

/// <summary><c>--play "Game name"</c>, so a shortcut, Steam or a Stream Deck button can start a game.</summary>
public static class PlayRequest
{
    public static string? FromArgs(string[] args)
    {
        var i = Array.FindIndex(args, a => a.Equals("--play", StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length && args[i + 1].Length > 0 ? args[i + 1] : null;
    }

    /// <summary>Exact name only: a near miss must not start the wrong game.</summary>
    public static Game? Find(IEnumerable<Game> games, string name) =>
        games.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

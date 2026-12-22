using FitzLauncher.Core.Models;
using FitzLauncher.Core.Mods;
using FitzLauncher.Core.Storage;

namespace FitzLauncher.Core.Tests;

public class AuditFileSafetyTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("fitz-audit").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    private string Write(string rel, string text)
    {
        var p = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    [Fact]
    public void Game_update_under_a_mod_becomes_the_file_restored()
    {
        var mod = new InstalledMod { Files = ["a.pak"], Enabled = true };
        var d = new ModDeployer(Path.Combine(_root, "game"), Path.Combine(_root, "staged"), Path.Combine(_root, "orig"));
        var dest = Write("game/a.pak", "v1");
        Write(Path.Combine("staged", mod.Id.ToString("N"), "a.pak"), "mod");
        d.Deploy(mod, [mod]);
        File.WriteAllText(dest, "v2"); // game update
        d.Deploy(mod, [mod]);
        d.Undeploy(mod, [mod]);
        Assert.Equal("v2", File.ReadAllText(dest));
    }

    [Fact]
    public void Move_into_the_games_own_folder_is_refused()
    {
        Write("game/g.exe", "x");
        var game = new Game { InstallDir = Path.Combine(_root, "game") };
        var r = GameMover.Move(game, Path.Combine(_root, "game", "sub"), long.MaxValue, deleteSource: true);
        Assert.False(r.Ok);
        Assert.True(File.Exists(Path.Combine(_root, "game", "g.exe")));
    }
}

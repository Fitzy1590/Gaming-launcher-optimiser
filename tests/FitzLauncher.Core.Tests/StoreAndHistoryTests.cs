using FitzLauncher.Core.Models;
using FitzLauncher.Core.Scanning;
using FitzLauncher.Core.Sessions;
using FitzLauncher.Core.Stats;
using FitzLauncher.Core.Storage;

namespace FitzLauncher.Core.Tests;

public class StoreAndHistoryTests
{
    [Fact]
    public void Steam_library_file_gives_each_common_folder()
    {
        const string vdf = """
            "libraryfolders" { "0" { "path"  "C:\\Program Files (x86)\\Steam" } "1" { "path" "D:\\SteamLibrary" } }
            """;
        Assert.Equal([@"C:\Program Files (x86)\Steam\steamapps\common", @"D:\SteamLibrary\steamapps\common"], StoreFolders.SteamLibraries(vdf));
    }

    [Theory]
    [InlineData(@"D:\Epic Games\Hades", @"D:\Epic Games")]
    [InlineData(@"D:\Hades\", @"D:\Hades")]
    public void An_installed_game_gives_its_games_folder_but_never_a_drive_root(string install, string expected) =>
        Assert.Equal(expected, StoreFolders.ScanRoot(install));

    [Fact]
    public void Epic_manifest_gives_the_install_folder_and_bad_files_give_nothing()
    {
        Assert.Equal(@"D:\Epic\Hades", StoreFolders.EpicInstall("""{"InstallLocation":"D:\\Epic\\Hades"}"""));
        Assert.Null(StoreFolders.EpicInstall("not json"));
        Assert.Null(StoreFolders.EpicInstall("[1]"));
    }

    [Fact]
    public void Play_history_csv_quotes_text_and_defuses_formulas()
    {
        var start = new DateTimeOffset(2026, 12, 30, 20, 0, 0, TimeSpan.Zero);
        var csv = SessionCsv.Build([new SessionSummary { GameName = "=Hades, \"II\"", Start = start, End = start.AddMinutes(90), HasFpsData = true, AverageFps = 61.25, OnePercentLowFps = 48 }]);
        var lines = csv.Split("\r\n");
        Assert.Equal("Game,Started,Minutes,Average FPS,1% low FPS", lines[0]);
        Assert.Equal("\"'=Hades, \"\"II\"\"\",2026-12-30 20:00,90,61.3,48", lines[1]);
    }

    [Fact]
    public void Play_argument_finds_a_game_by_name()
    {
        Assert.Equal("Hades II", PlayRequest.FromArgs(["--play", "Hades II"]));
        Assert.Null(PlayRequest.FromArgs(["--play"]));
        var games = new[] { new Game { Name = "Hades" }, new Game { Name = "Hades II" } };
        Assert.Same(games[1], PlayRequest.Find(games, "hades ii"));
        Assert.Null(PlayRequest.Find(games, "Had"));
    }

    [Fact]
    public void Session_history_is_reread_when_the_file_changes()
    {
        var dir = Directory.CreateTempSubdirectory("hist").FullName;
        try
        {
            var store = new LibraryStore(new AppPaths(dir));
            store.AppendSession(new SessionSummary { GameName = "a" });
            Assert.Single(store.LoadSessions());
            store.AppendSession(new SessionSummary { GameName = "b" });
            Assert.Equal(2, store.LoadSessions().Count);
        }
        finally { Directory.Delete(dir, true); }
    }
}

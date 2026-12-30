using FitzLauncher.Core.Models;
using FitzLauncher.Core.Stats;

namespace FitzLauncher.Core.Tests;

public class LibraryPickTests
{
    [Theory]
    [InlineData("", true)]
    [InlineData("witch", true)]
    [InlineData("rpg", true)]
    [InlineData("#RPG", true)]
    [InlineData("#witch", false)]
    [InlineData("racing", false)]
    public void Search_matches_name_or_tag(string search, bool expected) =>
        Assert.Equal(expected, LibraryStats.Matches(new Game { Name = "The Witcher 3", Tags = ["RPG"] }, search));

    [Fact]
    public void Surprise_never_repeats_the_current_game_when_there_is_another()
    {
        var random = new Random(1);
        for (var i = 0; i < 50; i++) Assert.NotEqual("a", LibraryStats.Surprise(["a", "b", "c"], "a", random));
    }

    [Fact]
    public void Surprise_with_one_game_picks_it_and_with_none_picks_nothing()
    {
        Assert.Equal("a", LibraryStats.Surprise(["a"], "a", new Random(1)));
        Assert.Null(LibraryStats.Surprise(Array.Empty<string>(), null, new Random(1)));
    }
}

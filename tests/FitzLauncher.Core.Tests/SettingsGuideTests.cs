using FitzLauncher.Core.Models;
using FitzLauncher.Core.Optimization;
using Xunit;

namespace FitzLauncher.Core.Tests;

public class SettingsGuideTests
{
    private const string Page = "<table><thead><tr><th>Setting</th><th>Baseline</th><th>Optimized</th></tr></thead><tbody>"
        + "<tr><td>Fog</td><td>Ultra</td><td>Medium</td></tr><tr><td>Textures &amp; Detail</td><td>High</td><td>High</td></tr>"
        + "<tr><td>Upscaler</td><td>—</td><td>Quality</td></tr></tbody></table>";

    [Theory]
    [InlineData("Cyberpunk 2077: Ultimate Edition", "Cyberpunk2077.exe", "cyberpunk-2077")]
    [InlineData("Marvel's Spider-Man™ Remastered", "Spider-Man.exe", "marvels-spider-man-remastered")]
    [InlineData("Pokémon", "p.exe", "pokemon")]
    public void Slug_matches_the_site(string name, string exe, string slug) => Assert.Equal(slug, SettingsGuide.Slug(name, exe));

    [Fact]
    public void Suggestion_lists_only_changed_settings()
    {
        var guide = new GuideCopy(DateTimeOffset.Now, SettingsGuide.Url("x"), SettingsGuide.Parse(Page));
        var tweak = SettingsGuide.Suggestion(guide, belowTarget: true)!;
        var step = Assert.IsType<ManualStepAction>(Assert.Single(tweak.Actions)).Instructions;
        Assert.Contains("Fog: Ultra to Medium; Upscaler: Quality. Source: https://savemyframes.com/guides/x", step);
        Assert.DoesNotContain("Textures", step);
        Assert.True(tweak.Recommended);
        Assert.False(tweak.PartOfOneClick);
        Assert.False(SettingsGuide.Suggestion(guide, belowTarget: false)!.Recommended);
    }

    [Fact]
    public void Unknown_layout_gives_nothing()
    {
        var parsed = SettingsGuide.Parse(Page.Replace("Optimized", "Low-end"));
        Assert.Empty(parsed);
        Assert.Null(SettingsGuide.Suggestion(new GuideCopy(DateTimeOffset.Now, "u", parsed), true));
    }
}

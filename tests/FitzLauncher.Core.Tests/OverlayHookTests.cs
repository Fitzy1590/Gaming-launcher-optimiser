using FitzLauncher.Core.Emulation;
using FitzLauncher.Core.Overlays;
using Xunit;

namespace FitzLauncher.Core.Tests;

// SPEC §20: written before the code.
public class OverlayCatalogTests
{
    [Theory]
    [InlineData("GameOverlayRenderer64.dll", "Steam")]
    [InlineData("gameoverlayrenderer64.dll", "Steam")]      // case-insensitive
    [InlineData("DiscordHook64.dll", "Discord")]
    [InlineData(@"C:\Program Files\RivaTuner Statistics Server\RTSSHooks64.dll", "RivaTuner (RTSS)")]   // a full path works too
    public void Known_overlay_dlls_are_found(string module, string app) => Assert.Equal(app, OverlayCatalog.Find(module)?.App);

    [Theory]
    [InlineData("kernel32.dll")]
    [InlineData("d3d11.dll")]
    [InlineData("")]
    public void Ordinary_dlls_are_not_overlays(string module) => Assert.Null(OverlayCatalog.Find(module));

    [Fact]
    public void Only_rtss_is_marked_needed_by_Fitz() =>
        Assert.All(OverlayCatalog.All, o => Assert.Equal(o.App.StartsWith("RivaTuner"), o.NeededByFitz));
}

public class OverlayAdvisorTests
{
    [Fact]
    public void Protected_game_lists_nothing_and_says_why()
    {
        var r = OverlayAdvisor.Check(["GameOverlayRenderer64.dll"], canReadModules: false, nonXboxController: false);
        Assert.Empty(r.Hits);
        Assert.Contains("protected", r.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Clean_game_says_no_overlays()
    {
        var r = OverlayAdvisor.Check(["kernel32.dll", "d3d12.dll"], true, false);
        Assert.Empty(r.Hits);
        Assert.Contains("No overlay", r.Summary);
    }

    [Fact]
    public void Each_overlay_is_listed_once_even_with_32_and_64_bit_copies()
    {
        var r = OverlayAdvisor.Check(["DiscordHook64.dll", "discordhook.dll", "GameOverlayRenderer64.dll"], true, false);
        Assert.Equal(2, r.Hits.Count);
    }

    [Fact]
    public void Rtss_is_marked_needed_by_Fitz_in_the_text()
    {
        var r = OverlayAdvisor.Check(["RTSSHooks64.dll"], true, false);
        Assert.Contains("Needed by Fitz", r.Hits[0].Note);
    }

    [Fact]
    public void Steam_overlay_gets_a_controller_note_only_with_a_non_xbox_pad()
    {
        var with = OverlayAdvisor.Check(["GameOverlayRenderer64.dll"], true, true);
        var without = OverlayAdvisor.Check(["GameOverlayRenderer64.dll"], true, false);
        Assert.Contains("controller", with.Hits[0].Note, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("controller", without.Hits[0].Note, StringComparison.OrdinalIgnoreCase);
    }
}

public class ZeroHookWarningTests
{
    [Fact]
    public void Blocked_rtss_dll_warns_and_names_the_fix()
    {
        var w = OverlayAdvisor.BlockWarnings([@"C:\RTSS\RTSSHooks64.dll"], nonXboxController: false);
        var line = Assert.Single(w);
        Assert.Contains("RivaTuner", line);
        Assert.Contains("Exclusions List", line);
    }

    [Fact]
    public void Blocked_steam_overlay_only_warns_with_a_non_xbox_pad()
    {
        Assert.Empty(OverlayAdvisor.BlockWarnings(["GameOverlayRenderer64.dll"], nonXboxController: false));
        Assert.Single(OverlayAdvisor.BlockWarnings(["GameOverlayRenderer64.dll"], nonXboxController: true));
    }

    [Fact]
    public void Other_blocked_overlays_are_not_a_problem() =>
        Assert.Empty(OverlayAdvisor.BlockWarnings(["DiscordHook64.dll"], true));

    [Fact]
    public void Same_app_is_warned_once() =>
        Assert.Single(OverlayAdvisor.BlockWarnings(["RTSSHooks64.dll", "RTSSHooks.dll"], false));
}

public class ZeroHookReleaseTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static EmuRelease Rel(string tag, int day, params EmuAsset[] a) => new(tag, tag, new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero), false, a.ToList());
    private static EmuAsset Exe(string? sha = Hash, string host = "https://github.com/GS-ZeroHook/ZeroHook/releases/download/v1/ZeroHook.exe") => new("ZeroHook.exe", host, 1000, sha);

    [Fact]
    public void Newest_release_with_exe_and_checksum_is_picked()
    {
        var pick = ZeroHookRelease.Pick([Rel("v1", 1, Exe()), Rel("v2", 5, Exe())]);
        Assert.Equal("v2", pick?.Release.Tag);
    }

    [Fact]
    public void Release_without_checksum_is_skipped() =>
        Assert.Equal("v1", ZeroHookRelease.Pick([Rel("v1", 1, Exe()), Rel("v2", 5, Exe(sha: null))])?.Release.Tag);

    [Fact]
    public void Asset_from_another_repository_is_refused() =>
        Assert.Null(ZeroHookRelease.Pick([Rel("v1", 1, Exe(host: "https://github.com/someone-else/ZeroHook/releases/download/v1/ZeroHook.exe"))]));

    [Fact]
    public void Only_the_exe_is_taken_not_the_script_or_other_files() =>
        Assert.Null(ZeroHookRelease.Pick([Rel("v1", 1, new EmuAsset("ZeroHook.ps1", "https://github.com/GS-ZeroHook/ZeroHook/releases/download/v1/ZeroHook.ps1", 10, Hash))]));
}

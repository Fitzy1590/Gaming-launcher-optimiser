using FitzLauncher.Core.Audio;
using FitzLauncher.Core.Models;
using FitzLauncher.Core.Optimization;
using Xunit;

namespace FitzLauncher.Core.Tests;

// SPEC §19.2: written before the code.
public class FreezeSafetyTests
{
    [Theory]
    [InlineData("OneDrive.exe", true)]
    [InlineData("Discord.exe", true)]    // user-active: allowed only because the user listed it
    [InlineData("explorer.exe", false)]
    [InlineData("audiodg", false)]
    [InlineData("MsMpEng.exe", false)]
    [InlineData("EasyAntiCheat_EOS.exe", false)]
    [InlineData("FitzLauncher.exe", false)]
    [InlineData("", false)]
    public void Only_ordinary_apps_may_be_frozen(string name, bool expected) => Assert.Equal(expected, FreezeSafety.MayFreeze(name));

    [Theory]
    [InlineData("OneDrive", "onedrive.exe", true)]
    [InlineData("OneDrive.exe", "OneDrive", true)]
    [InlineData("OneDrive", "chrome", false)]   // the PID now belongs to a different program
    [InlineData("OneDrive", null, false)]
    [InlineData(null, "OneDrive", false)]
    public void Resume_only_the_process_that_was_frozen(string? recorded, string? current, bool expected) =>
        Assert.Equal(expected, FreezeSafety.SameProcess(recorded, current));
}

public class TimerOptOutTests
{
    [Theory]
    [InlineData(19045, true, false)]   // Windows 10
    [InlineData(22000, true, true)]    // first Windows 11 build
    [InlineData(26100, true, true)]
    [InlineData(26100, false, false)]  // setting off
    [InlineData(0, true, false)]       // unknown build
    public void Applies_only_on_windows_11_with_the_setting_on(int build, bool setting, bool expected) =>
        Assert.Equal(expected, TimerOptOut.ShouldApply(build, setting));
}

public class PerGameAudioTests
{
    [Fact]
    public void Game_profile_wins_and_null_falls_back_to_the_global_one()
    {
        Assert.Equal(AudioProfile.Footsteps, AudioProfiles.Resolve(AudioProfile.Footsteps, AudioProfile.Off));
        Assert.Equal(AudioProfile.Off, AudioProfiles.Resolve(AudioProfile.Off, AudioProfile.Clarity)); // explicit Off beats the global
        Assert.Equal(AudioProfile.Clarity, AudioProfiles.Resolve(null, AudioProfile.Clarity));
    }

    [Fact]
    public void Game_has_no_audio_override_by_default() => Assert.Null(new Game().AudioProfile);
}

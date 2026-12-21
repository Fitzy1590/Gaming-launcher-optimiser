using FitzLauncher.Core.Models;
using FitzLauncher.Core.Storage;

namespace FitzLauncher.Core.Tests;

public sealed class SettingsPersistenceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fitz-settings-" + Guid.NewGuid().ToString("N"));
    private string File1 => Path.Combine(_dir, "settings.json");

    public SettingsPersistenceTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public void RoundTrip_AndNoTempFileLeft()
    {
        Json.Save(File1, new LauncherSettings { DefaultFpsTarget = 90 }, keepBackup: true);
        Assert.Equal(90, Json.Load<LauncherSettings>(File1)!.DefaultFpsTarget);
        Assert.False(File.Exists(File1 + ".tmp"));
    }

    [Fact]
    public void SecondSave_KeepsPreviousAsBak()
    {
        Json.Save(File1, new LauncherSettings { DefaultFpsTarget = 90 }, keepBackup: true);
        Json.Save(File1, new LauncherSettings { DefaultFpsTarget = 100 }, keepBackup: true);
        Assert.Equal(90, Json.Load<LauncherSettings>(File1 + ".bak")!.DefaultFpsTarget);
    }

    [Fact]
    public void CorruptFile_FallsBackToBak_AndKeepsCorruptCopy()
    {
        Json.Save(File1, new LauncherSettings { DefaultFpsTarget = 90 }, keepBackup: true);
        Json.Save(File1, new LauncherSettings { DefaultFpsTarget = 100 }, keepBackup: true);
        File.WriteAllText(File1, "{ not json");
        Assert.Equal(90, Json.Load<LauncherSettings>(File1)!.DefaultFpsTarget);
        Assert.Single(Directory.GetFiles(_dir, "settings.json.corrupt-*"));
    }

    [Fact]
    public void CorruptFile_NoBackup_ReturnsNull()
    {
        File.WriteAllText(File1, "{ not json");
        Assert.Null(Json.Load<LauncherSettings>(File1));
    }

    [Fact]
    public void OldFile_IsMigrated_AndKeptAsPreVersionBackup()
    {
        File.WriteAllText(File1, """{ "DefaultFpsTarget": 100, "GameMode": { "NeverCloseProcesses": null, "Services": null } }""");
        var store = new LibraryStore(new AppPaths(_dir));
        var s = store.LoadSettings();
        Assert.Equal(SettingsMigrator.CurrentVersion, s.Version);
        Assert.Equal(100, s.DefaultFpsTarget);
        Assert.Contains("OneXConsole", s.GameMode.NeverCloseProcesses);
        Assert.NotEmpty(s.GameMode.Services);
        Assert.True(File.Exists(File1 + ".pre-v0.bak"));
        Assert.Equal(SettingsMigrator.CurrentVersion, Json.Load<LauncherSettings>(File1)!.Version);
    }

    [Fact]
    public void V1File_GetsTheHeatCapOnce_ThenKeepsTheUsersChoice()
    {
        var s = new LauncherSettings { Version = 1, TctlCapEnabled = false, TctlCapC = 92 };
        Assert.True(SettingsMigrator.Migrate(s, out _));
        Assert.True(s.TctlCapEnabled);
        Assert.Equal(88, s.TctlCapC);
        s.TctlCapEnabled = false; // switched off by hand afterwards
        Assert.False(SettingsMigrator.Migrate(s, out _));
        Assert.False(s.TctlCapEnabled);
    }

    [Fact]
    public void NoFile_StartsAtCurrentVersion_WithoutWriting()
    {
        var s = new LibraryStore(new AppPaths(_dir)).LoadSettings();
        Assert.Equal(SettingsMigrator.CurrentVersion, s.Version);
        Assert.False(File.Exists(File1));
    }

    [Fact]
    public void NewerFile_IsLeftAlone()
    {
        var s = new LauncherSettings { Version = SettingsMigrator.CurrentVersion + 5 };
        Assert.False(SettingsMigrator.Migrate(s, out var from));
        Assert.Equal(SettingsMigrator.CurrentVersion + 5, from);
        Assert.Equal(SettingsMigrator.CurrentVersion + 5, s.Version);
    }
}

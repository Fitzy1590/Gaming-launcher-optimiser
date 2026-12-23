using System.IO.Compression;
using FitzLauncher.Core.Models;
using FitzLauncher.Core.Saves;
using FitzLauncher.Core.Telemetry;

namespace FitzLauncher.Core.Tests;

public sealed class ReviewFixTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("fitz-review").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void RestoreIgnoresEntriesThatLeaveTheSaveFolder()
    {
        var saves = Directory.CreateDirectory(Path.Combine(_root, "Saves")).FullName;
        var zip = Path.Combine(_root, "backup.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var name in new[] { "0/slot.sav", "0/../Saves-evil/x.sav", "-1/y.sav" })
                using (var writer = new StreamWriter(archive.CreateEntry(name).Open())) writer.Write("data");

        var game = new Game { Name = "Test", SaveDirs = [saves] };
        var result = new SaveBackupService(Path.Combine(_root, "backups")).Restore(game, zip, [saves], keep: 3);

        Assert.True(result.Created);
        Assert.True(File.Exists(Path.Combine(saves, "slot.sav")));
        Assert.False(File.Exists(Path.Combine(_root, "Saves-evil", "x.sav")));
    }

    [Fact]
    public void SnapshotGivesTheSameNumbersWhenCalledAgain()
    {
        var stats = new RollingFrameStats();
        for (var at = 0.0; at < 9_000; at += 10) stats.Add(at, 10, cpuBusyMs: 4, gpuBusyMs: 8);

        var first = stats.Snapshot(9_000);
        var second = stats.Snapshot(9_000);

        Assert.Equal(first.Window, second.Window);
        Assert.Equal(first.Buckets, second.Buckets);
        Assert.Equal(100, second.Window.AvgFps, 3);
        Assert.Equal(4, second.Window.MedianCpuBusyMs);
        Assert.Equal(8, second.Window.MedianGpuBusyMs);
    }
}

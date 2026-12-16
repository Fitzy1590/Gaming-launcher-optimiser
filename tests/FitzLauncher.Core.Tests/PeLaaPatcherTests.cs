using FitzLauncher.Core.Patcher;
using Xunit;

namespace FitzLauncher.Core.Tests;

public class PeLaaPatcherTests
{
    // Synthetic header only; never a real binary.
    private static byte[] Pe(ushort magic = 0x10B, ushort flags = 0x0102, uint checksum = 0)
    {
        var b = new byte[0x200];
        b[0] = (byte)'M'; b[1] = (byte)'Z'; b[0x3C] = 0x80;
        b[0x80] = (byte)'P'; b[0x81] = (byte)'E';
        b[0x80 + 22] = (byte)flags; b[0x80 + 23] = (byte)(flags >> 8);
        b[0x80 + 24] = (byte)magic; b[0x80 + 25] = (byte)(magic >> 8);
        for (var i = 0; i < 4; i++) b[0x80 + 88 + i] = (byte)(checksum >> (8 * i));
        b[0x150] = 0x7F;
        return b;
    }

    [Fact] public void Inspect_Classifies() 
    {
        Assert.Equal(LaaState.CanPatch, PeLaaPatcher.Inspect(Pe()));
        Assert.Equal(LaaState.AlreadyAware, PeLaaPatcher.Inspect(Pe(flags: 0x0122)));
        Assert.Equal(LaaState.Not32Bit, PeLaaPatcher.Inspect(Pe(magic: 0x20B)));
        Assert.Equal(LaaState.NotPe, PeLaaPatcher.Inspect(new byte[10]));
    }

    [Fact] public void Patch_SetsOnlyTheFlag_WhenChecksumUnused()
    {
        var src = Pe();
        var p = PeLaaPatcher.Patch(src)!;
        Assert.Equal(LaaState.AlreadyAware, PeLaaPatcher.Inspect(p));
        var diff = Enumerable.Range(0, src.Length).Where(i => src[i] != p[i]).ToList();
        Assert.Equal([0x80 + 22], diff);
        Assert.Equal(0x0122, p[0x80 + 22] | (p[0x80 + 23] << 8));
    }

    [Fact] public void Patch_RecalculatesChecksum_WhenPresent()
    {
        var p = PeLaaPatcher.Patch(Pe(checksum: 0x1234))!;
        var stored = (uint)(p[0x80 + 88] | (p[0x80 + 89] << 8) | (p[0x80 + 90] << 16) | (p[0x80 + 91] << 24));
        Assert.Equal(PeLaaPatcher.Checksum(p, 0x80 + 88), stored);
        Assert.NotEqual(0x1234u, stored);
    }

    [Fact] public void Patch_ReturnsNull_ForNonPatchable()
    {
        Assert.Null(PeLaaPatcher.Patch(Pe(magic: 0x20B)));
        Assert.Null(PeLaaPatcher.Patch(Pe(flags: 0x0122)));
    }

    [Fact] public void PatchFile_BacksUp_AndRestoreRoundTrips()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".exe");
        var orig = Pe();
        File.WriteAllBytes(path, orig);
        try
        {
            Assert.True(PeLaaPatcher.PatchFile(path));
            Assert.True(File.Exists(PeLaaPatcher.BackupPath(path)));
            Assert.False(PeLaaPatcher.PatchFile(path));
            Assert.True(PeLaaPatcher.RestoreFile(path));
            Assert.Equal(orig, File.ReadAllBytes(path));
            Assert.False(File.Exists(PeLaaPatcher.BackupPath(path)));
        }
        finally { File.Delete(path); File.Delete(PeLaaPatcher.BackupPath(path)); }
    }
}

public class LaaPlannerTests
{
    private static (string Dir, string Exe) Install(bool antiCheat)
    {
        var dir = Path.Combine(Path.GetTempPath(), "laa-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var exe = Path.Combine(dir, "g.exe");
        var b = new byte[0x200];
        b[0] = (byte)'M'; b[1] = (byte)'Z'; b[0x3C] = 0x80; b[0x80] = (byte)'P'; b[0x81] = (byte)'E';
        b[0x80 + 22] = 0x02; b[0x80 + 24] = 0x0B; b[0x80 + 25] = 0x01;
        File.WriteAllBytes(exe, b);
        if (antiCheat) Directory.CreateDirectory(Path.Combine(dir, "EasyAntiCheat"));
        return (dir, exe);
    }

    [Fact] public void Offers_Laa_WhenPatchable_AndNoAntiCheat()
    {
        var (dir, exe) = Install(false);
        var plan = new FitzLauncher.Core.Optimization.OptimizationPlanner().Build(
            new FitzLauncher.Core.Models.Game { Name = "G", ExePath = exe, InstallDir = dir }, new FitzLauncher.Core.Models.GameScanResult(), null, 117);
        var t = Assert.Single(plan.Tweaks, x => x.Id == "laa-4gb");
        Assert.False(t.PartOfOneClick);
        var a = Assert.IsType<FitzLauncher.Core.Models.FileReplaceAction>(Assert.Single(t.Actions));
        Assert.Equal(LaaState.AlreadyAware, PeLaaPatcher.Inspect(File.ReadAllBytes(a.SourcePath)));
        Assert.Equal(LaaState.CanPatch, PeLaaPatcher.Inspect(File.ReadAllBytes(exe)));
    }

    [Fact] public void Skips_Laa_ForAntiCheat()
    {
        var (dir, exe) = Install(true);
        var plan = new FitzLauncher.Core.Optimization.OptimizationPlanner().Build(
            new FitzLauncher.Core.Models.Game { Name = "G", ExePath = exe, InstallDir = dir }, new FitzLauncher.Core.Models.GameScanResult(), null, 117);
        Assert.DoesNotContain(plan.Tweaks, x => x.Id == "laa-4gb");
    }
}

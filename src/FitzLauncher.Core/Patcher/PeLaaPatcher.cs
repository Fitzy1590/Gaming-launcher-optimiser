namespace FitzLauncher.Core.Patcher;

/// <summary>What a PE file's headers say about the 4 GB (Large Address Aware) flag.</summary>
public enum LaaState { NotPe, Not32Bit, AlreadyAware, CanPatch }

/// <summary>
/// Pure PE-header logic for the 32-bit 4 GB unlock. Layout per the Microsoft PE format spec
/// (learn.microsoft.com/windows/win32/debug/pe-format): e_lfanew at 0x3C, "PE\0\0", COFF Characteristics at
/// PE+22 (IMAGE_FILE_LARGE_ADDRESS_AWARE = 0x0020), optional-header magic at PE+24 (0x10B = PE32), CheckSum at PE+88.
/// </summary>
public static class PeLaaPatcher
{
    public const ushort LargeAddressAware = 0x0020;
    private const int MinSize = 0x40;

    public static LaaState Inspect(ReadOnlySpan<byte> pe) => Locate(pe, out var peOff) switch
    {
        false => LaaState.NotPe,
        _ when U16(pe, peOff + 24) != 0x10B => LaaState.Not32Bit,
        _ when (U16(pe, peOff + 22) & LargeAddressAware) != 0 => LaaState.AlreadyAware,
        _ => LaaState.CanPatch,
    };

    /// <summary>Returns a patched copy (flag set, checksum recalculated), or null when <see cref="Inspect"/> is not CanPatch.</summary>
    public static byte[]? Patch(ReadOnlySpan<byte> pe)
    {
        if (Inspect(pe) != LaaState.CanPatch) return null;
        Locate(pe, out var peOff);
        var copy = pe.ToArray();
        var flags = (ushort)(U16(copy, peOff + 22) | LargeAddressAware);
        copy[peOff + 22] = (byte)flags;
        copy[peOff + 23] = (byte)(flags >> 8);
        // Only rewrite the checksum when the file had one; 0 means "not used" for ordinary executables.
        if (U32(copy, peOff + 88) != 0) WriteU32(copy, peOff + 88, Checksum(copy, peOff + 88));
        return copy;
    }

    /// <summary>Standard PE checksum: 16-bit word sum with the checksum field skipped, folded, plus file length.</summary>
    public static uint Checksum(ReadOnlySpan<byte> pe, int checksumOffset)
    {
        ulong sum = 0;
        for (var i = 0; i < pe.Length; i += 4)
        {
            if (i == checksumOffset) continue;
            uint w = 0;
            for (var b = 0; b < 4 && i + b < pe.Length; b++) w |= (uint)pe[i + b] << (8 * b);
            sum += w;
            sum = (sum & 0xFFFFFFFF) + (sum >> 32);
        }
        sum = (sum & 0xFFFF) + (sum >> 16);
        sum += sum >> 16;
        return (uint)((sum & 0xFFFF) + (ulong)pe.Length);
    }

    /// <summary>Patches a file in place after copying the original to <c>path + ".fitz-laa.bak"</c>. False when nothing was changed.</summary>
    public static bool PatchFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var patched = Patch(bytes);
        if (patched is null) return false;
        var bak = BackupPath(path);
        if (!File.Exists(bak)) File.Copy(path, bak);
        var tmp = path + ".fitz-tmp";
        File.WriteAllBytes(tmp, patched);
        File.Move(tmp, path, overwrite: true);
        return true;
    }

    /// <summary>Puts the original back and removes the backup. False when there is no backup.</summary>
    public static bool RestoreFile(string path)
    {
        var bak = BackupPath(path);
        if (!File.Exists(bak)) return false;
        File.Move(bak, path, overwrite: true);
        return true;
    }

    public static string BackupPath(string path) => path + ".fitz-laa.bak";

    private static bool Locate(ReadOnlySpan<byte> pe, out int peOff)
    {
        peOff = 0;
        if (pe.Length < MinSize || pe[0] != (byte)'M' || pe[1] != (byte)'Z') return false;
        var off = (long)U32(pe, 0x3C);
        if (off < 0 || off + 92 > pe.Length) return false;
        peOff = (int)off;
        return pe[peOff] == (byte)'P' && pe[peOff + 1] == (byte)'E' && pe[peOff + 2] == 0 && pe[peOff + 3] == 0;
    }

    private static ushort U16(ReadOnlySpan<byte> b, int o) => (ushort)(b[o] | (b[o + 1] << 8));
    private static uint U32(ReadOnlySpan<byte> b, int o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
    private static void WriteU32(byte[] b, int o, uint v) { for (var i = 0; i < 4; i++) b[o + i] = (byte)(v >> (8 * i)); }
}

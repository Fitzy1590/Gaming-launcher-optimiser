namespace FitzLauncher.Core.Storage;

public static class FileCompare
{
    /// <summary>Byte-for-byte equality of two existing files.</summary>
    public static bool Same(string a, string b)
    {
        using var x = File.OpenRead(a);
        using var y = File.OpenRead(b);
        if (x.Length != y.Length) return false;
        Span<byte> p = new byte[1 << 16], q = new byte[1 << 16];
        int n;
        while ((n = x.ReadAtLeast(p, p.Length, throwOnEndOfStream: false)) > 0)
        {
            var m = y.ReadAtLeast(q[..n], n, throwOnEndOfStream: false);
            if (m != n || !p[..n].SequenceEqual(q[..n])) return false;
        }
        return true;
    }
}

using System.Diagnostics;
using System.Net.Http;
using FitzLauncher.Core.Emulation;
using FitzLauncher.App.Services.Mods;
using FitzLauncher.Core.Overlays;

namespace FitzLauncher.App.Services;

/// <summary>
/// Optional ZeroHook companion (SPEC §20). ZeroHook is GPL-3.0 and changes Windows system-wide, so Fitz only downloads
/// the official ZeroHook.exe and lets the user start it. Fitz never runs its Auto-Run, never edits its settings or
/// permissions, and never bundles it.
/// </summary>
public sealed class ZeroHookService(AppServices s)
{
    public const string ReleasesUrl = "https://github.com/" + ZeroHookRelease.Repo + "/releases";

    private string Dir => Path.Combine(s.Paths.Root, "zerohook");

    /// <summary>The newest downloaded ZeroHook.exe, or null when none has been downloaded.</summary>
    public string? Locate()
    {
        try
        {
            return Directory.Exists(Dir)
                ? Directory.EnumerateDirectories(Dir).Select(d => Path.Combine(d, "ZeroHook.exe")).Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Downloads the newest official ZeroHook.exe, checking size and the SHA-256 GitHub publishes. Returns its path.</summary>
    public async Task<string> EnsureAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        string body;
        try { body = await s.StoreHttp.GetStringAsync(ZeroHookRelease.ReleasesApi, ct).ConfigureAwait(false); }
        catch (HttpRequestException e) { throw new StoreException($"Couldn't reach GitHub to look for ZeroHook ({e.Message})."); }
        var pick = ZeroHookRelease.Pick(GitHubReleaseParser.ParseList(body, includePrerelease: false))
            ?? throw new StoreException("No ZeroHook release with a checksum was found, so nothing was downloaded.");
        var (release, asset) = pick;
        var folder = Path.Combine(Dir, EmuReleaseCompare.FolderName(release.Tag));
        var exe = Path.Combine(folder, "ZeroHook.exe");
        if (File.Exists(exe)) return exe;

        var temp = Path.Combine(Path.GetTempPath(), "fitz-zerohook-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            using (var resp = await s.StoreHttp.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode) throw new StoreException($"The ZeroHook download failed ({(int)resp.StatusCode}).");
                await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var dst = File.Create(temp);
                var buf = new byte[1 << 16]; long done = 0; int n;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    done += n;
                    progress?.Report($"Downloading ZeroHook {release.Tag}… {done / 1024} of {asset.Size / 1024} KB");
                }
            }
            if (new FileInfo(temp).Length != asset.Size) throw new StoreException("The ZeroHook download is the wrong size. Nothing was installed.");
            await using (var fs = File.OpenRead(temp))
            {
                var got = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(fs, ct).ConfigureAwait(false)).ToLowerInvariant();
                if (got != asset.Sha256) throw new StoreException("The ZeroHook download's checksum doesn't match what GitHub published. Nothing was installed.");
            }
            Directory.CreateDirectory(folder);
            File.Move(temp, exe, overwrite: true);
            return exe;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException)
        {
            throw new StoreException($"ZeroHook couldn't be prepared: {e.Message}");
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { }
        }
    }

    /// <summary>Starts ZeroHook for the user. It asks Windows for administrator rights itself; the shell must start it for that prompt to show.</summary>
    public static bool Launch(string exe)
    {
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); return true; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return false; }
    }
}

using FitzLauncher.Core.Emulation;

namespace FitzLauncher.Core.Overlays;

/// <summary>Picks the ZeroHook download from the official Releases of GS-ZeroHook/ZeroHook (SPEC §20.4).
/// ZeroHook is GPL-3.0: it is downloaded for the user to run, never bundled or modified by Fitz.</summary>
public static class ZeroHookRelease
{
    public const string Repo = "GS-ZeroHook/ZeroHook";
    public const string ReleasesApi = "https://api.github.com/repos/" + Repo + "/releases?per_page=10";
    private const string DownloadPrefix = "https://github.com/" + Repo + "/releases/download/";

    /// <summary>Newest non-draft release whose ZeroHook.exe has a size and a SHA-256 published by GitHub, hosted under the
    /// official repository. A release without a digest is skipped: we never run what we cannot check.</summary>
    public static (EmuRelease Release, EmuAsset Asset)? Pick(IEnumerable<EmuRelease> releases)
    {
        foreach (var r in releases.OrderByDescending(r => r.PublishedAt))
        {
            var a = r.Assets.FirstOrDefault(a => a.Name.Equals("ZeroHook.exe", StringComparison.OrdinalIgnoreCase) && a.Size > 0
                && a.Sha256 is { Length: 64 } && a.Url.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase) && EmuReleaseCompare.IsAllowedHost(a.Url));
            if (a is not null) return (r, a);
        }
        return null;
    }
}

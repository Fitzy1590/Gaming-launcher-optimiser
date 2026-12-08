using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using FitzLauncher.Core.Overlays;

namespace FitzLauncher.Windows.Overlays;

/// <summary>
/// Read-only overlay checks (SPEC §20). Nothing here writes a file, permission, service or registry value, and nothing
/// is injected into a game: the loaded-module list is read from outside, which is what Task Manager does.
/// </summary>
public static class OverlayHookReader
{
    /// <summary>
    /// Names of the modules loaded in the game's processes. <c>CanRead</c> is false when none could be read (anti-cheat,
    /// access denied, the game already closed); a game with anti-cheat is not even opened.
    /// </summary>
    public static (bool CanRead, List<string> Modules) ReadModules(IEnumerable<int> pids, bool hasAntiCheat)
    {
        var modules = new List<string>();
        if (hasAntiCheat) return (false, modules);
        var any = false;
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                foreach (ProcessModule m in p.Modules) modules.Add(m.ModuleName);
                any = true;
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException)
            {
                // Protected, 32/64-bit mismatch or already gone: this process stays unread.
            }
        }
        return (any, modules);
    }

    /// <summary>
    /// Of the files given, those that carry a Deny rule for Everyone or for interactive users (what ZeroHook sets).
    /// Files that are missing or can't be read are left out. Only reads the permissions.
    /// </summary>
    public static List<string> DeniedFiles(IEnumerable<string> files)
    {
        var denied = new List<string>();
        var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        var interactive = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);
        foreach (var f in files)
        {
            try
            {
                if (!File.Exists(f)) continue;
                var rules = new FileInfo(f).GetAccessControl(AccessControlSections.Access).GetAccessRules(true, true, typeof(SecurityIdentifier));
                foreach (FileSystemAccessRule r in rules)
                {
                    if (r.AccessControlType != AccessControlType.Deny) continue;
                    if (r.IdentityReference != everyone && r.IdentityReference != interactive) continue;
                    if ((r.FileSystemRights & (FileSystemRights.ExecuteFile | FileSystemRights.ReadData)) == 0) continue;
                    denied.Add(f);
                    break;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException) { }
        }
        return denied;
    }

    /// <summary>The overlay files Fitz or a controller may need: RTSS's hook files and the Steam overlay renderer.</summary>
    public static List<string> FilesToCheck(string? rtssDirectory, string? steamDirectory)
    {
        var files = new List<string>();
        if (!string.IsNullOrWhiteSpace(rtssDirectory))
            foreach (var n in new[] { "RTSSHooks64.dll", "RTSSHooks.dll", "RTSSVkLayer64.dll" }) files.Add(Path.Combine(rtssDirectory, n));
        if (!string.IsNullOrWhiteSpace(steamDirectory))
            foreach (var n in new[] { "GameOverlayRenderer64.dll", "GameOverlayRenderer.dll" }) files.Add(Path.Combine(steamDirectory, n));
        return files;
    }

    /// <summary>Steam's install folder from the registry (HKCU\Software\Valve\Steam, SteamPath). Null when not installed.</summary>
    public static string? SteamDirectory()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return key?.GetValue("SteamPath") as string is { Length: > 0 } p ? p.Replace('/', '\\') : null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Plain-English warnings about overlay files another tool has blocked that Fitz or a controller needs.</summary>
    public static IReadOnlyList<string> BlockWarnings(string? rtssDirectory)
    {
        var files = FilesToCheck(rtssDirectory, SteamDirectory());
        return OverlayAdvisor.BlockWarnings(DeniedFiles(files), PlayStationPads.Shared.Connected.Count > 0);
    }
}

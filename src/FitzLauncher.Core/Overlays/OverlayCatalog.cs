namespace FitzLauncher.Core.Overlays;

/// <summary>One overlay or capture DLL that hooks a game's rendering. File names come from each vendor's own
/// install and from ZeroHook's public list; each is unverified until seen on a device (SPEC §20.4).</summary>
public sealed record OverlayDll(string FileName, string App, string Cost, bool NeededByFitz = false);

public static class OverlayCatalog
{
    public static readonly IReadOnlyList<OverlayDll> All =
    [
        new("GameOverlayRenderer64.dll", "Steam", "Hooks the game's graphics calls even when the overlay is switched off in Steam."),
        new("GameOverlayRenderer.dll", "Steam", "Hooks the game's graphics calls even when the overlay is switched off in Steam."),
        new("DiscordHook64.dll", "Discord", "Hooks the game's graphics calls even when the Discord overlay is off."),
        new("DiscordHook.dll", "Discord", "Hooks the game's graphics calls even when the Discord overlay is off."),
        new("RTSSHooks64.dll", "RivaTuner (RTSS)", "Draws the frame counter and applies frame caps.", NeededByFitz: true),
        new("RTSSHooks.dll", "RivaTuner (RTSS)", "Draws the frame counter and applies frame caps.", NeededByFitz: true),
        new("RTSSVkLayer64.dll", "RivaTuner (RTSS)", "Vulkan layer for the frame counter and caps.", NeededByFitz: true),
        new("nvspcap64.dll", "NVIDIA overlay", "NVIDIA's capture and in-game overlay hook."),
        new("EOSOVH-Win64-Shipping.dll", "Epic overlay", "Epic Online Services overlay hook."),
    ];

    /// <summary>Finds a loaded module by file name (a full path is fine). Null for anything that is not a known overlay.</summary>
    public static OverlayDll? Find(string? moduleNameOrPath)
    {
        if (string.IsNullOrWhiteSpace(moduleNameOrPath)) return null;
        var name = moduleNameOrPath.Replace('/', '\\');
        name = name[(name.LastIndexOf('\\') + 1)..];
        return All.FirstOrDefault(o => o.FileName.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}

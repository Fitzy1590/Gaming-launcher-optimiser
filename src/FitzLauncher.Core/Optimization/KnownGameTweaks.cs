using FitzLauncher.Core.Models;

namespace FitzLauncher.Core.Optimization;

/// <summary>
/// Per-game tweaks for Cyberpunk 2077, The Witcher 3 and Red Dead Redemption 2. Each one comes from PCGamingWiki
/// (Cyberpunk 2077, The Witcher 3: Wild Hunt and Red Dead Redemption 2 pages) or Rockstar's own stutter support
/// article, and is a launch option or a manual step that the user can see and undo.
/// </summary>
internal static class KnownGameTweaks
{
    public static void Add(OptimizationPlan plan, Game game, GameScanResult scan, HardwareProfile? hw)
    {
        var exe = OptimizationPlanner.RenderExeName(game, scan);
        var nvidia = hw?.PrimaryGpu?.Vendor == GpuVendor.Nvidia;
        if (exe.Equals("Cyberpunk2077.exe", StringComparison.OrdinalIgnoreCase)) Cyberpunk(plan, hw);
        else if (exe.Equals("witcher3.exe", StringComparison.OrdinalIgnoreCase)) Witcher3(plan, nvidia);
        else if (exe.Equals("RDR2.exe", StringComparison.OrdinalIgnoreCase)) Rdr2(plan, hw, nvidia);
    }

    private static void Cyberpunk(OptimizationPlan plan, HardwareProfile? hw)
    {
        var amd = hw is not null && (hw.CpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase) || hw.CpuName.Contains("Ryzen", StringComparison.OrdinalIgnoreCase));
        if (amd)
            plan.Tweaks.Add(Manual("cp-smt", "Let Cyberpunk use all your CPU threads",
                "Since update 2.0 the game has an AMD SMT setting that defaults to Auto. Setting it to On makes sure it uses every logical core, which helps CPU-bound city driving.",
                "In-game: Settings → Gameplay → Performance → AMD Simultaneous Multithreading (SMT) → On.", "More even frame times when CPU-bound", TweakCategory.Stutter));
        plan.Tweaks.Add(Manual("cp-ssr-upscaler", "Avoid the hidden Psycho reflections cost with upscaling",
            "With any upscaler on, Screen Space Reflections set to Ultra silently runs at Psycho quality, which costs frame rate (PCGamingWiki, unresolved issue). High looks almost the same and removes that cost.",
            "In-game: Settings → Graphics → Screen Space Reflections Quality → High (or turn on ray-traced reflections).", "A few FPS back; steadier frame times", TweakCategory.Graphics, VisualImpact.Low));
    }

    private static void Witcher3(OptimizationPlan plan, bool nvidia)
    {
        if (nvidia)
            plan.Tweaks.Add(Manual("w3-sysmem-fallback", "Stop VRAM overflow stutter with ray tracing",
                "With ray tracing or path tracing the game can fill video memory and spill into slow system RAM, which tanks FPS. The driver setting below stops the spill, so the game frees memory instead of stalling (PCGamingWiki). It only matters when ray tracing is on and VRAM use sits above ~95%.",
                "NVIDIA Control Panel → Manage 3D settings → Program Settings → witcher3.exe → CUDA - Sysmem Fallback Policy → Prefer No Sysmem Fallback.", "Fewer big FPS drops with ray tracing", TweakCategory.Stutter));
        plan.Notes.Add("Witcher 3 patch 5.0 removed the DirectX 11 version, so older advice to launch with -dx11 no longer applies (PCGamingWiki).");
    }

    private static void Rdr2(OptimizationPlan plan, HardwareProfile? hw, bool nvidia)
    {
        if (nvidia && hw is { CpuCores: > 0 and <= 6 })
            plan.Tweaks.Add(new Tweak
            {
                Id = "rdr2-cpu-rebalance",
                Title = "Stop multi-second stalls on 6-core or smaller CPUs",
                Description = "Rockstar's own workaround for freezes of several seconds that some NVIDIA drivers cause on 4- and 6-core processors: it spreads the game's work across your cores. It only helps that case, so leave it off if the game is not stalling. Undo removes the launch option.",
                Category = TweakCategory.Stutter,
                VisualImpact = VisualImpact.None,
                Risk = TweakRisk.Moderate,
                OneClickEligible = false,
                ExpectedGain = "Removes multi-second freezes",
                Actions = [new LaunchArgumentAction { Arguments = "-cpuLoadRebalancing" }],
            });
        if (nvidia)
            plan.Tweaks.Add(Manual("rdr2-vulkan-pacing", "Fix uneven frame pacing on Vulkan (NVIDIA)",
                "If you run RDR2 on Vulkan with triple buffering, the driver's DXGI swapchain can cause bad stutter and uneven frame pacing. Either of these fixes it (PCGamingWiki, verified with RTSS in 2026).",
                "NVIDIA Control Panel → Manage 3D settings → Vulkan/OpenGL present method → Prefer native. Or in-game set V-Sync to double buffering.", "Even frame pacing on Vulkan", TweakCategory.Stutter));
        plan.Notes.Add("RDR2 on Vulkan with Resizable BAR on can slowly fill video memory until the game becomes unplayable. If FPS decays over a session, turn off Resizable BAR in the BIOS or switch to DirectX 12 (PCGamingWiki). The launcher can't change that for you.");
    }

    private static Tweak Manual(string id, string title, string description, string step, string gain, TweakCategory category, VisualImpact impact = VisualImpact.None) => new()
    {
        Id = id, Title = title, Description = description, Category = category,
        VisualImpact = impact, Risk = TweakRisk.Safe, ExpectedGain = gain,
        Actions = [new ManualStepAction { Instructions = step }],
    };
}

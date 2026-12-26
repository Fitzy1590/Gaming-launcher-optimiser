---
paths: ["**/Graphics/**/*.cs", "**/Optimization/**/*.cs", "**/Upscalers/**/*.cs"]
---

# Upscaler engine rules (SPEC §13)

Plan logic is pure in `Core/Upscalers` with a test; Windows code only copies files. Reuse `FileReplaceAction`, `AppliedChange`, `UpscalerAdvisor`; no second apply path.

- Skip anti-cheat games (`GameModLayout.HasAntiCheat`). No hooks, no injection, no reading game memory: we only place files.
- Write `upscaler-restore.json` before any copy. Back up every file we replace as `<name>.bak` (keep the original attributes), then copy temp-then-replace. `RecoverIfNeeded` at start-up.
- Disable restores from `.bak`, verifies SHA-256, and leaves a file the user changed since alone and says so.
- Only copy to the game's own install folder. Never overwrite without a `.bak`. Check the target is inside the install dir (no `..`).
- `OptiScaler.ini`: key-level generation from the template; unknown keys are kept. Ratios and upscaler choice come from the plan, not magic numbers.
- Download OptiScaler only from its official GitHub Releases (host allow-list, SHA-256 from the asset `digest`, zip-slip guard). Never bundle it (GPL-3.0).
- Catch `IOException`, `UnauthorizedAccessException`, `Win32Exception` with `when` filters; never throw out of a background thread; no UI-thread blocking.
- FSR 4 only on RDNA3/4; say "FSR 4.x". Proxy DLL names and uninstall steps are unverified until U2 marks them verified.

## Vote and placement (moved from `CLAUDE.md`)
- **Voted:** OptiScaler proxy DLL with native swap fallback (1A), one-click toggle with `.bak` + restore record (2A), reuse `EtwFpsTracker`/`RollingFrameStats`/`AbTest` (3A). No PresentMon.
- **Where it goes:** plan and ini builder in `Core/Upscalers`, file apply in `Windows/Optimization`, toggle in `GameDetailsViewModel.Upscaling.cs`. No `Services/Graphics`.
- **Safe:** files only, anti-cheat games skipped, OptiScaler downloaded from its official Releases and never bundled (GPL-3.0). Proxy DLL names unverified until stage U2.
- **AMD NR** (voted 2026-11-15, `FEATURE_PROGRESS.md` §7b): the one extra download source allowed is the Releases of `3zwr1/AMD-NR---OptiScaler`, same rules as OptiScaler. It replaces stock OptiScaler per game, never layers on it. Never download its `Anywhere/` binaries.

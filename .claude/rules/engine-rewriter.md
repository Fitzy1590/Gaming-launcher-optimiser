---
paths: ["**/FitzLauncher.Core/Patcher/**/*.cs", "**/FitzLauncher.Core/Optimization/OptimizationPlanner.cs", "**/FitzLauncher.Core/Config/**/*.cs", "**/FitzLauncher.Core/Upscalers/DxvkPlanner.cs"]
---

# Config rewriter and binary patcher rules (SPEC §22). Extends `win32-api.md`.

1. **Reuse the owner.** Engine.ini / boot.config edits are `IniSetAction` / `KeyValueFileSetAction` built in `OptimizationPlanner` (backup + `AppliedChange` in `TweakEngine`). No second `ConfigRewriter`. DXVK is `DxvkPlanner` / `DxvkService`. Shader caches are `ShaderCacheTool`.
2. **Opt-in, backup first, restorable.** Every game-binary or OS change is a user-chosen tweak, writes a restore record first, and has an undo. `PeLaaPatcher` keeps `<file>.fitz-laa.bak` and writes temp-then-replace.
3. **Anti-cheat.** Never patch or drop DLLs into a game that `GameScanner` flags as anti-cheat. Say in the UI that patching binaries can trigger bans in online games.
4. **No bundled third-party binaries.** DXVK comes from its official GitHub Releases with a hash check, or a path the user picks.
5. **Unverified values stay unverified.** `DisableHWOverlay` and `OverlayMinFPS` are not confirmed by any source read here; only `OverlayTestMode=5` is shipped. Tests use synthetic byte arrays, never real executables.

---
paths: ["**/RyzenAdjClient.cs", "**/GameSession.cs", "**/Optimization/AdvancedTuners.cs", "**/Optimization/Undervolt*.cs", "**/Models/Game.cs", "**/GameDetailsViewModel*.cs", "**/GameDetailsView.xaml", "**/*Undervolt*Tests.cs"]
---

# AMD undervolt rules (SPEC §21). Extends `win32-kernel.md` and `win32-api.md`; do not repeat them.

Status key: **[V]** seen in this repository's code · **[U]** unverified, needs a device test or the vendor header before code depends on it.

1. **One path to the chip.** RyzenAdj runs as the CLI through `RyzenAdjClient.Run` (`ProcessStartInfo`, no window, `WaitForExit` timeout) **[V]**. No `ryzenadj.dll` P/Invoke and no `Services/RyzenAdjService.cs`: that is a second path to the same setting. A DLL binding needs its own vote and the function names checked in `lib/ryzenadj.h` of the release being shipped **[U]** (there is no `set_curve_optimizer`; the CLI flag is `--set-coall`).
2. **Encoding.** Negative counts go through `UndervoltLadder.Encode` (`0x100000 + offset`) **[V in code, U on chip]**. Never pass a raw negative number to RyzenAdj.
3. **Bounds.** Every Curve Optimizer value is clamped to `-30..0` in Core before it reaches Windows code. Positive values are never sent. The clamp has a test.
4. **Crash marker first.** `ApplyUndervolt` writes `undervolt-active` before the call **[V]**; `ClearUndervolt` sets `--set-coall=0` and deletes it at session end. Start-up recovery (`App.xaml.cs`) backs off a step and shows a toast **[V]**. A per-game value follows the same marker; a crash backs off **that game's** value, not every game's.
5. **Recommended value.** Pure function in Core. Order: the game's saved baseline, else the TDP tier, never deeper than the global ladder's value once it has settled (proven stable on this chip). The tier table is a starting guess, not a measurement: say so in the UI.
6. **Millivolt readout is an estimate.** About 3 mV per count is a community figure; AMD does not publish it **[U]**. Label it "about" and never use it for a decision.
7. **Power limits.** Reuse `PowerTuner`/`AutoTdp` and `Settings.PowerMinWatts/PowerMaxWatts` **[V]**. No second clamp in Windows code.
8. **Not here.** No PresentMon (ETW only, SPEC §13), no stress-test binary bundled or downloaded, no writes to BIOS or SMU tables beyond RyzenAdj's documented flags, nothing inside the game process.
9. **Tests first** in `tests/FitzLauncher.Core.Tests` (`UndervoltProfileTests`): clamp, recommended order, apply-recommended, save-as-baseline, per-game crash back-off.

## Vote and placement (moved from `CLAUDE.md`)
- **Voted 2026-12-09: A** (per-game values; built). Curve Optimizer goes through `RyzenAdjClient` (CLI) and `UndervoltLadder`; clamp -30..0 in Core; crash marker first. No `ryzenadj.dll`, no PresentMon.

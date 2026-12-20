---
paths: ["**/Core/Apu/**/*.cs", "**/Windows/Optimization/**/*.cs", "**/Windows/AmdFeatures.cs", "**/Windows/RyzenAdjClient.cs", "**/Windows/GameModeController.cs"]
---

# AMD handheld suite (SPEC §23). Extends `amd-undervolt.md` and `kernel` rules; do not repeat them.

Status key: **[V]** checked against a primary source · **[U]** unverified, read-only or preview until a device test or vendor doc names the exact key.

1. **Reuse the owner.** TDP and Curve Optimizer: `RyzenAdjClient` (CLI) + `AutoTdp` + `UndervoltLadder`. Heat cap: `ApplyTctlCap`. AFMF, Anti-Lag, RIS, Boost: `AmdFeatures` (ADLX; not legacy ADL). Priority, affinity, freezer, timer: `GameModeController`, `CpuAffinityPlanner`. No `ryzenadj.dll`; no new ADL binding.
2. **EPP.** The Windows setting is the processor power setting `PERFEPP` (via `powercfg`, `ProcessStartInfo` with a timeout). Write the old value to a restore record first; restore at session end and at start-up. **[U]** Which value helps a given APU at 15 to 30 W: A/B bench per device (§22 A/B bench), not a fixed default.
3. **UMA VRAM.** **[U]** The frame-buffer size is firmware (BIOS/vendor) or AMD Software "Variable Graphics Memory". No registry or WMI key that sets it generically has been verified. Until one is named in a vendor doc: read the current size and advise, no write.
4. **SMT.** **[U]** Windows cannot switch SMT off at run time; it is a BIOS setting. What Fitz can do is pin the game to one thread per physical core with `CpuAffinityPlanner` (restore record, anti-cheat skipped). Present it as "Physical cores only", not "disable SMT".
5. **VBS / HVCI.** Read-only status exists (`HardwareScanner`). Turning it off lowers Windows security, needs a reboot and can break anti-cheat that requires it. Opt-in, off by default, plain warning, registry value backed up first, one-click undo. Do not touch BitLocker (turning it off decrypts the drive).
6. **Never stop or suspend:** `OneXConsole`, `HandheldCompanion`, `ViGEmBus`, `RtkAudioUniversalService`, audio engine, shell, drivers, security software. Enforced by the existing `FreezeSafety` allow check; add these names to its tests.
7. **Thermal.** Keep PR 29/34 behaviour: trigger cap 92 °C, near-throttle cut 94 °C, optional `--tctl-temp`. Curve Optimizer steps only through `UndervoltLadder` (clamp -30..0 in Core, crash marker first).

---
paths: ["**/Core/Diagnostics/**/*.cs", "**/Core/Telemetry/**/*.cs", "**/App/Views/Telemetry/**", "**/App/Components/BottleneckPlaybookCard.*"]
---

# Hardware bottleneck diagnostics (SPEC §23). Extends `telemetry.md`; do not repeat it.

1. **One loop.** `ClosedLoopTuner` already classifies CPU-bound, GPU-bound, micro-stutter and thermal. New classes (VRAM-bound, power-limited, disk stall) are new `TunerRule` values or a classifier that feeds the same loop. No second engine, no second applier path.
2. **Inputs.** Frame times from `EtwFpsTracker` / `RollingFrameStats` (no PresentMon, voted §13). CPU/GPU busy, VRAM and RAM from the existing samplers (`ResourceGuard` counters, `DiskActivity`, `ThermalZoneReader`, `HardwareScanner`). A missing input means that class does nothing and says so; never guess.
3. **Cadence.** Judge on 1 s buckets, three in a row. A 100 ms sampler is allowed only for display, never for decisions: it costs wake-ups and heat on a handheld.
4. **Classes and thresholds** live as constants in one place (next to the tuner constants). Candidate values from the request: CPU > 90 % with GPU < 75 %; GPU 99 %; VRAM > 95 % plus page faults; junction > 90 °C with falling clocks; package power at cap with GPU clock down; disk queue > 4 with reads > 50 ms. Treat them as starting points, then tune them on a device log.
5. **Auto-fix vs advice.** Auto only what is already reversible and has a restore record (priority, affinity, power profile, memory trim, Curve Optimizer step through `UndervoltLadder`). Everything else is advice on the playbook card with a button the user presses.
6. **Playbook card** states: Auto-resolved, Needs you, Not available (input missing). Each button names what it changes and how it is undone. A button that needs a reboot says so.
7. **Tests first** in `tests/FitzLauncher.Core.Tests`: state transitions, hold and cooldown, missing-input behaviour, anti-cheat skip.

## Vote and placement (moved from `CLAUDE.md`)
- **Voted 2026-12-20: A · VBS opt-in · existing theme (built).** Extend `ClosedLoopTuner`, `AutoTdp`, `AmdFeatures`; no second engine. UMA VRAM write, SMT off and shader pre-warm are unverified: read-only until a source names the key.

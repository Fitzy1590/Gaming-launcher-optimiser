# Architecture contracts (SPEC §19)

One owner per setting. A new feature extends its owner; it does not add a second path. Rules: `.claude/rules/win32-kernel.md`.

| Job | Owner (project) | Contract |
|---|---|---|
| Pause background apps | `GameModeController` (Windows) + `Core/Optimization/FreezeSafety` | List is `GameModeOptions.SuspendProcesses`. `MayFreeze` gates every name. PID + image name are persisted before `NtSuspendProcess`. Resume at session end, crash and start-up only if `SameProcess`. |
| Timer | `GameModeController` (Windows) + `Core/Optimization/TimerOptOut` | Fitz requests 0.5 ms for itself only. The game is set to honour its own request via `ProcessPowerThrottling`; never injected. No restore record (ends with the process). |
| GPU (HAGS, AMD) | `HardwareScanner`, `SystemAdvisor`, `AmdFeatures` (ADLX) | HAGS via advisor `RegistrySetAction`. ReBAR/NVAPI: read-only, unverified; no writes until a vendor header confirms keys. |
| Audio EQ | `Core/Audio/EqualizerApo`, `Windows/Audio/EqualizerApoApplier` | Only `fitz-profile.txt` and one `Include:` line. Profile = `AudioProfiles.Resolve(Game.AudioProfile, GameModeOptions.AudioProfile)`. Reverted at exit and start-up. |
| Frame data | `EtwFpsTracker`, `RollingFrameStats` | ETW only; no PresentMon, no injection. |

Decision logic lives in `Core` with a test written first; Windows code gathers inputs and applies results.

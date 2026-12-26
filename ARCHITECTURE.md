# Fitz Launcher architecture

Map of where things live. Rules are in `CLAUDE.md` and `.claude/rules/`; features and votes in `SPEC.md`; progress in `FEATURE_PROGRESS.md`.

## Projects

| Project | Target | Role |
|---|---|---|
| `src/FitzLauncher.Core` | `net10.0` | Models, settings, planners, parsers. Pure, no Windows APIs, tested. |
| `src/FitzLauncher.Windows` | `net10.0-windows` | OS and hardware: P/Invoke, RyzenAdj, RTSS, ETW, controllers, power, sleep. Gathers inputs, applies results. |
| `src/FitzLauncher.App` | WPF | Views, ViewModels (CommunityToolkit.Mvvm), app services, `Theme.xaml`. |
| `tests/FitzLauncher.Core.Tests` | `net10.0` | xUnit tests for Core. |

Dependency direction: App → Windows → Core. Core depends on nothing else in the solution.

## Game session (one launch path)

```
MainViewModel (builds options from Game + Settings)
  └─ GameSession.RunAsync
       ├─ restore records written first (power-restore.json, undervolt-active, game-mode state, eqapo-restore.json)
       ├─ GameModeController   priority, freezer (NtSuspendProcess), 0.5 ms timer, Windows 11 timer opt-out
       ├─ RyzenAdjClient       STAPM/fast/slow limits, Curve Optimizer (--set-coall)
       ├─ RtssClient           FPS cap, overlay
       ├─ EqualizerApoApplier  per-game sound profile
       ├─ EtwFpsTracker        frame times → RollingFrameStats, Telemetry page, Auto TDP
       └─ on exit / crash      every step above put back; start-up RecoverIfNeeded for each record
```

Each step registers its undo in `Core/Sessions/SessionUndo`, which runs newest first, once, however the session ends. Rules: `.claude/rules/session-restore.md`.

## Owners (reuse, never a second path)

| Concern | Decision logic (Core) | Applier (Windows) | UI (App) |
|---|---|---|---|
| Power limit | `PowerTuner`, `AutoTdp`, `SessionTuners` | `RyzenAdjClient.Apply/Restore` | game page, Settings |
| Undervolt | `UndervoltLadder` (global), `UndervoltProfile` (per game, §21) | `RyzenAdjClient.ApplyUndervolt/ClearUndervolt` | Settings "Undervolt", game-page card |
| Crash recovery | `UndervoltLadder.AfterCrash`, `CrashAdvisor` | marker files, `CrashDetector` | `App.xaml.cs` toast, `CrashReporter` |
| Freezer | `FreezeSafety`, `BackgroundWhitelist` | `GameModeController`, `ResourceGuard`, `SleepSupport` | Settings |
| Timer | `TimerOptOut` | `GameModeController` | Settings |
| Audio | `EqualizerApo`, `AudioProfiles` | `EqualizerApoApplier` | game page "Sound" |
| Frame stats | `RollingFrameStats`, `ClosedLoopTuner` | `EtwFpsTracker` | Telemetry page |
| Upscalers | `Core/Upscalers` | `Windows/Optimization` | `GameDetailsViewModel.Upscaling` |
| Overlays | `Core/Overlays` | `Windows/Overlays` | Settings |
| Emulation | `Core/Emulation` | `Windows/Emulation` | `ViewModels/Emulation*` |
| Mods | `Core/Mods` | `Core/Mods` (file work), `App/Services/Mods` (downloads) | Mods window |
| Saves | `Core/Saves` | `Core/Saves` | game page |
| Downloads | `ReleaseInfo` (version, SHA-256) | `UpdateService`, `DxvkService` | SHA-256 checked before unpack |

## Storage

Settings and per-game data are JSON in the data root (`Core/Storage/JsonStore.cs`: `Json`, `AppPaths`). Restore records sit next to them as `*-restore.json` or marker files. API keys are DPAPI-encrypted.

## Not used

PresentMon, injection or hooks into games or emulators, WinUI, animated `Frame` navigation, `Services/` folders in `FitzLauncher.Windows`.

## Hardware diagnoser (SPEC §23)
Extends the closed loop; adds no project and no second applier path.
```
EtwFpsTracker + samplers (CPU/GPU/VRAM/disk/thermal) → RollingFrameStats
  └─ ClosedLoopTuner (+ VramBound, PowerLimited, DiskStall rules)
       ├─ auto: GameModeController, CpuAffinityPlanner, ResourceGuard, AutoTdp/UndervoltLadder, AmdFeatures
       └─ advice: BottleneckPlaybookCard (Telemetry page) → 1-click buttons → existing appliers + restore records
```

# Emulation Hub: technical specification

Status: §0-§9 cover the Emulation Hub (mostly built, see `FEATURE_PROGRESS.md` §4); later sections cover one feature or audit each, newest last. Values marked **VERIFY** were written from memory and must be checked against the live project before code relies on them. Each has a test or a "Test sources" button in the stage that uses it (`FEATURE_PROGRESS.md` §4).

## 0. Scope and rules

- Platforms (first release): Switch, 3DS, PS2, PS3, PSP, GameCube/Wii, N64, Xbox 360.
- Emulators: PCSX2, RPCS3, PPSSPP, Dolphin, Lime3DS and Azahar (3DS), a Switch emulator (Ryujinx forks; **VERIFY** the current maintained project), Xenia Canary, an N64 emulator (RMG or Project64, user's choice).
- Never download or read ROMs, BIOS, firmware, keys or game packages. Never inject into emulator processes. Third-party catalogues of game versions are out unless the user approves (see §7 open decisions).
- Folder mapping: requested `Services/Emulators|Scrapers|Overlay` become `Core/Emulation`, `Windows/Emulation`, `App/*/Emulation` (existing project layout).

## 1. Emulator discovery and updater

### 1.1 Source table (`emulator-sources.json`, shipped with the app, editable)
```json
{ "id": "pcsx2", "platforms": ["ps2"], "exe": "pcsx2-qt.exe",
  "source": { "type": "github", "repo": "PCSX2/pcsx2", "channel": "stable|nightly",
              "assetPattern": "windows.*x64.*\\.(7z|zip)$", "versionFrom": "tag_name" },
  "portableMarker": "portable.ini", "dataDirs": ["inis","memcards","sstates","cache"] }
```
All `repo`, `assetPattern`, `exe`, `portableMarker`, `dataDirs` values are **VERIFY**. Expected: PCSX2 `PCSX2/pcsx2` (`pcsx2-qt.exe`, `portable.ini`); RPCS3 `RPCS3/rpcs3-binaries-win` (`rpcs3.exe`, config beside exe); Dolphin has no GitHub release assets, so source type `website` (**VERIFY**, `portable.txt`); Lime3DS `Lime3DS/lime3ds-archive` and Azahar `azahar-emu/azahar` (`user` folder); Xenia Canary `xenia-canary/xenia-canary-releases` (`portable.txt`); PPSSPP `hrydgard/ppsspp` (**VERIFY** whether Windows builds are release assets; `memstick`); Switch and N64 sources chosen at build time.

### 1.2 GitHub Releases API
- `GET https://api.github.com/repos/{owner}/{repo}/releases/latest` (stable) and `.../releases?per_page=10` (nightly: first non-draft, optionally prerelease).
- Fields used: `tag_name`, `name`, `prerelease`, `draft`, `published_at`, `assets[].name`, `assets[].size`, `assets[].browser_download_url`, `assets[].digest` (`sha256:...`, only when present).
- Unauthenticated limit is 60 requests an hour: send `If-None-Match` with the cached ETag (a 304 does not count as a full call), check at most once every 6 hours per emulator, optional token stored DPAPI-encrypted.
- Version extraction: first match of `v?(\d+(?:\.\d+){1,3})` in `tag_name`, else in `name`; nightly builds use the trailing build number `-(\d+)` or the `published_at` timestamp. Comparison is a pure function in Core with tests (semantic, then build number, then date).

### 1.3 Install layout (updates never touch user data)
```
<EmuRoot>\<id>\versions\<version>\   program files
<EmuRoot>\<id>\data\                 settings, saves, memory cards, caches (shared)
<EmuRoot>\<id>\current.json          {"version":"..."}  (pointer, not a symlink)
```
Each version folder gets a directory junction (no admin needed) for each entry in `dataDirs` into `data\`, and the portable marker file, so every version sees the same data. Rollback = rewrite `current.json`. Keep the last 2 versions.

### 1.4 Download and extract
- Hosts allowed: `github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com` (**VERIFY**). Anything else is refused.
- Stream to `%TEMP%` with resume, verify size, then SHA-256 against `digest` when present. No digest = show "not verified" in the UI.
- `.zip` via `System.IO.Compression`; `.7z` via a small library (SharpCompress, check licence at build time). Extraction guards against zip-slip (reject entries that resolve outside the target) and caps total size.
- Process: write the restore record, extract to `versions\<v>.partial`, rename, update `current.json`. A crash leaves the old version active (`RecoverIfNeeded` clears partials).

### 1.5 Discovery
Scan, in order: `<EmuRoot>`, the user's chosen folders, `%ProgramFiles%`, `%LocalAppData%\Programs`, `%AppData%`, and each drive's `Emulators`/`Games` folders (depth 3). Match by exe name from the source table, read the file version for the installed version, mark portable if the marker exists. Never scans system folders recursively.

## 2. Metadata and artwork

### 2.1 Matching (pure, in Core)
Order: serial / title ID, then cleaned file name (reuse `GameNameCleaner`), then manual re-match. Header parsers take a `ReadOnlySpan<byte>` so tests use synthetic bytes:
- PS2: `SYSTEM.CNF` `BOOT2 = cdrom0:\SLUS_123.45`. PS3 and PSP: `PARAM.SFO` `TITLE_ID` / `DISC_ID`.
- GameCube/Wii: 6-char game ID at offset 0. N64: header game code. 3DS: product code in the NCCH header.
- Xbox 360: title ID from the XEX2 execution-info header or an STFS package header.
- Switch: title ID from the file name tag `[0100...]` only. Reading NSP/XCI contents needs keys, which we never read.

### 2.2 Providers (one interface `IMetadataProvider`, results merged by priority)
- **SteamGridDB** (artwork): base `https://www.steamgriddb.com/api/v2`, header `Authorization: Bearer <key>`. `GET /search/autocomplete/{term}`, then `/grids/game/{id}`, `/heroes/game/{id}`, `/logos/game/{id}`, `/icons/game/{id}` (filters `dimensions`, `types`, `nsfw=false`, `humor=false`).
- **IGDB** (text): Twitch OAuth `POST https://id.twitch.tv/oauth2/token` (`client_credentials`), then `POST https://api.igdb.com/v4/games` with headers `Client-ID` and `Authorization: Bearer`, body e.g. `search "name"; fields name,summary,first_release_date,genres.name,total_rating,involved_companies.company.name,cover.image_id; where platforms = (8);` Platform IDs (**VERIFY**): PS2 8, PS3 9, PSP 38, Switch 130, 3DS 37, GameCube 21, Wii 5, N64 4, Xbox 360 12. Limit 4 requests a second.
- **ScreenScraper** (retro and regional art, fallback): `jeuInfos.php` by `crc`/`romnom` + `systemeid`; needs the developer ID/password the site issues plus the user's account (**VERIFY** current rules); thread count limited per account, so use 1 request at a time.
- Keys live in `LauncherSettings` DPAPI-encrypted. A missing key disables that provider and shows "Add key in Settings → Emulation". No provider ever throws into the UI.

### 2.3 Cache
`%AppData%\FitzLauncher\emu-art\{provider}\{gameKey}\{kind}-{hash}.{ext}`; originals kept up to 4K, a 400 px thumbnail generated for the grid; TTL 30 days (7 days for "not found"); a per-provider `SemaphoreSlim` plus token bucket; conditional requests where supported; all calls `async` with `CancellationToken`.

### 2.4 Collections
Stored in `Library.json`: platform (automatic), genre (automatic), recently played, favourites, user collections.

## 3. Mods, patches and graphics packs

### 3.1 Sources
- **GitHub repos** (curated list in `emulator-sources.json`, `mods` array): releases or a tree download, no key.
- **GameBanana**: `https://gamebanana.com/apiv11/...` (**VERIFY** endpoints: game lookup, mod index by game, mod profile with `_aFiles[]` download URLs). No key; descriptive User-Agent; cache responses 1 hour.
- **Nexus** (only games it hosts): the existing `NexusClient` and key.
- Archives are downloaded from the listed file URLs only, extracted with the zip-slip guard, size cap 4 GB, no executables run.

### 3.2 Destination map (**VERIFY** each against the installed version)
| Emulator | Mods / patches | Textures |
|---|---|---|
| Switch (Yuzu-style) | `load\<titleid>\<mod>\{romfs,exefs}` | same |
| Switch (Ryujinx-style) | `mods\contents\<titleid>\<mod>\` | same |
| 3DS (Lime3DS / Azahar) | `load\mods\<titleid>\` | `load\textures\<titleid>\` |
| PS2 (PCSX2) | `patches\<CRC>.pnach` (cheats in `cheats\`) | `textures\<serial>\replacements\` |
| PS3 (RPCS3) | `patches\` YAML patch files | n/a |
| GC/Wii (Dolphin) | `Load\GraphicMods\<name>\`, `Load\Riivolution\` | `Load\Textures\<gameid>\` |
| Xbox 360 (Xenia) | `patches\<titleid>.patch.toml` | n/a |
| PSP (PPSSPP) | cheats `PSP\Cheats\` | `PSP\TEXTURES\<DISC_ID>\` |

### 3.3 Toggles and restore
Downloaded mods are stored once in `<EmuRoot>\mods-library\<id>\<modId>\`. Enabling copies (or hard-links when on the same drive) into the destination and writes a record of every file and its hash; disabling removes exactly those files; a changed file is reported, not deleted. Conflicts (two mods writing the same path) are listed before enabling.

## 4. Update and DLC detection

- Local pass: for each game, read title ID and version from the dump (§2.1) and, for Switch, relate base / update / DLC files already in the user's library by title ID (update ID = base ID + `0x800`, DLC IDs sit in the range above `base + 0x1000`; **VERIFY**).
- Online latest version: from the emulator's own update data only where it exists (RPCS3 reads the PS3 update list itself). Nothing is downloaded: the banner says "Newer version available" and links out.
- Records in `emu-versions.json`: `{ gameKey, titleId, localVersion, latestKnown, checkedAt, source }`. Check at most once a day.
- **Open decision**: a Switch/PS2 online version source needs a third-party catalogue or an official endpoint. Default until you decide: local detection only, plus emulator-native sources.

## 5. Auto-tuner

### 5.1 Hardware profile
Reuse the device check: GPU vendor, name, VRAM, CPU cores, APU handheld flag, current screen resolution and refresh rate. Output record `HardwareProfile`.

### 5.2 Config edits
`ConfigEdit { File, Format(ini|toml|yaml|json), Section, Key, Value, MinVersion?, MaxVersion? }`.
- Applied as key-level patches: INI/TOML/YAML change the matching line only (comments and order kept), JSON uses a DOM write. A key not in the per-emulator allow-list is never added.
- Flow: backup the file to `emu-restore\<id>\<timestamp>\`, write `*-restore.json` (`AppliedChange`), write temp, atomic replace. `RecoverIfNeeded` at start-up. "Revert tuning" restores the backup unless the user changed the file since (then it asks).
- Emulator closed check before writing (emulators rewrite config on exit).

### 5.3 Presets (pure planner `TuningPlanner.Plan(hw, emulator, preset, game?)`)
| Preset | Backend | Resolution | Shaders | CPU accuracy |
|---|---|---|---|---|
| Power Saver | most stable API | 1x, FPS cap | cache on, async | fastest accurate-enough |
| Balanced | Vulkan (D3D12 on NVIDIA/Xbox 360) | 1x to 2x by VRAM | async compile | default |
| Ultra | Vulkan | 3x to 4K by VRAM, only on a dedicated GPU | pre-compile, async | accurate, more threads |

Starting key map (**VERIFY each against the current version before it ships**):
- PCSX2 `PCSX2.ini`: `[EmuCore/GS] Renderer`, `upscale_multiplier`.
- RPCS3 `config.yml`: `Video: Renderer`, `Resolution Scale`, `Shader Mode`; `Core: SPU Decoder`.
- Dolphin `GFX.ini`: `[Settings] GFXBackend`, `InternalResolution`, `ShaderCompilationMode`; `Dolphin.ini [Core] CPUCore`.
- Lime3DS / Azahar `qt-config.ini`: `[Renderer] graphics_api`, `resolution_factor`, `async_shader_compilation`.
- Switch emulator: `Config.json` or `qt-config.ini`: backend, resolution scale, shader cache, texture recompression.
- Xenia `*.config.toml`: `[GPU] gpu`, resolution scale keys.
- PPSSPP `ppsspp.ini [Graphics]`: `GraphicsBackend`, `InternalResolution`.
Unknown emulator version: show the planned edits as a preview, apply only on confirmation.

### 5.4 Extras
- Learned per-game overrides: after a session, if the target FPS held, remember the preset; if not, step down one level (same ladder idea as Auto TDP).
- Handhelds: emulator sessions run under the existing Auto TDP governor and thermal guard.

## 6. Overlay and advisor

- Overlay: existing RTSS shared-memory OSD and ETW frame data, attached to the emulator's process tree (the emulator is tracked as the game process). No hook, no injection.
- Metrics: FPS, 1% low, frame time, GPU and CPU load, temperatures, watts (existing sensors).
- Advisor rule (data, evaluated by a pure Core function):
```json
{ "id": "ps2-async-shaders", "emulator": "pcsx2",
  "when": { "avgFpsBelowTargetPct": 90, "forSeconds": 20, "bound": "gpu|cpu|any" },
  "suggest": "Frame drops detected. Lower the internal resolution one step.",
  "edit": { "file": "PCSX2.ini", "section": "EmuCore/GS", "key": "upscale_multiplier", "step": -1 } }
```
- Bound inference: GPU load above 95% with CPU under 70% = GPU-bound; the reverse = CPU-bound; otherwise "any".
- Delivery: one toast at a time through the non-activating alert window, at most one per rule every 10 minutes, with "Apply" (runs the `edit` through §5.2, takes effect next launch), "Not now" and "Don't suggest this again".
- Learning: record accepted / ignored / helped per game and rule; stop repeating suggestions that did not help. The stutter detective and its fix buttons run on emulator sessions too.

## 7. UI

- **Window:** `EmulationView` in the main tab list. Left platform drawer (240 px, counts, collapses under 1100 px), centre poster grid (2:3 tiles, columns = floor(width / 200), minimum 2, virtualised, lazy images), right detail drawer (420 px).
- **Detail drawer:** hero banner, logo, title, platform, summary, rating, release date; buttons Play, Tune, Mods, Update; version and "update available" chip; last session stats.
- **Settings → Emulation:** emulator list with installed version, Update / Rollback / Channel, folders to scan, provider keys, "Test sources".
- **Toasts:** advisor and update notices (§6), non-activating.
- **Input:** keyboard and pad as in `.claude/rules/windows-ui.md`; LB/RB switch platform, A opens drawer, B closes.
- **Theme:** tokens only; light theme arrives with the existing backlog item.

## 8. Settings, storage, security

- New `LauncherSettings.Emulation`: `EmuRoot`, `ScanFolders`, `CheckIntervalHours`, `SteamGridDbKey`, `IgdbClientId`, `IgdbClientSecret`, `ScreenScraper*`, `GitHubToken` (all secrets DPAPI-encrypted).
- New library fields per game: `Platform`, `EmulatorId`, `RomPath`, `TitleId`, `Collections`, `TuningPreset`.
- Files under `%AppData%\FitzLauncher`: `emu-art\`, `emu-restore\`, `emu-versions.json`, `emulator-sources.json`.
- Process launch: `UseShellExecute = false`, `CreateNoWindow` where the emulator has a console, timeouts on helper tools. Background threads never throw out.

## 9. Decisions (answered)

1. Online version info: local detection plus emulator-native sources only (§4). No third-party catalogues.
2. Switch: Ryujinx fork (Ryubing) and Yuzu-style forks. Repos and asset patterns are chosen and verified at the Switch stage; until then their `source.type` is `manual` (user points at the exe).
3. N64: RMG and Project64 both.
4. Archives: `.zip` and `.7z` (SharpCompress; check licence before adding).

## 10. Session holds and APU memory diagnostic (approved: option A, minimal wrapper)

Added 2026-11-12. Approach: pure planners in `Core/Optimization`, OS appliers in `Windows/Optimization`, restore state added to the existing `GameModeRestoreState` (`gamemode-restore.json`) so `GameModeController.Restore()` / `RecoverIfNeeded()` cover crashes. No new NuGet, no new UAC (manifest is already `requireAdministrator`). The folder `Services/Optimization/` does not exist; the layout above replaces it.

Values marked **VERIFY** come from research without a live Windows test and need a device check.

### 10.1 Defender scan deferral
- Never touch real-time protection (`DisableRealtimeMonitoring` is read, never written) and never use the policy registry route (permanent, overrides user/GPO).
- Snapshot via `Get-MpPreference` (powershell.exe, `UseShellExecute=false`, timeout): `ScanOnlyIfIdleEnabled`, `ScanAvgCPULoadFactor`, `EnableLowCpuPriority`, `DisableCatchupFullScan`, `DisableCatchupQuickScan`. Write the restore record first, then `Set-MpPreference` to: idle-only on, CPU load 20, low CPU priority on, catch-up scans off.
- Re-read after writing. If a value did not stick (Tamper Protection, GPO/MDM), leave scans alone, record nothing, and show "Windows Defender is managed by your organisation or protected by Tamper Protection, so scans were left alone." **VERIFY** which settings Tamper Protection blocks.
- Restore: put back only values we changed and only if the current value still equals what we applied. Running scans are not cancelled (an opt-in `MpCmdRun -Cancel` is out of scope for now).
- Pure Core: `SessionHoldPlanner` builds the change list from a snapshot and the restore list from snapshot + current.

### 10.2 Scheduled maintenance hold
- Targets: scheduled task `\Microsoft\Windows\Defrag\ScheduledDefrag` (drive TRIM/defrag) and the automatic maintenance run. Built with the PowerShell ScheduledTasks cmdlets (`Get/Disable/Enable/Stop-ScheduledTask`), not `schtasks.exe`: the task State is a locale-independent enum name. One shared `PowerShellRunner` (no window, encoded command, hard timeout) serves both holds and the Defender read/write.
- `MSchedExe.exe Stop` ends a running maintenance session (best effort). `MaintenanceDisabled` registry value is not used (unreliable, persistent). **VERIFY** `/End` stops a running ScheduledDefrag, and that Windows does not re-enable the task mid-session.
- Store/Update: do not stop or reconfigure services (Windows restarts them; risks security patches). Existing Game Mode service list is unchanged.
- Restore record first (task was enabled? was running?). Re-enable only if we disabled it and it is still disabled. Shares the same `GameModeController.Restore()` hook as 10.1.

### 10.3 APU memory pre-launch diagnostic (advice only, never changes BIOS)
- Inputs (Windows): `GlobalMemoryStatusEx` (`ullTotalPhys` already excludes the UMA carve-out, never subtract VRAM again), DXGI `IDXGIAdapter1.GetDesc1` (DedicatedVideoMemory = carve-out, SharedSystemMemory = ceiling), `IDXGIAdapter3.QueryVideoMemoryInfo` non-local usage = GPU spill into RAM. Interop via raw vtable calls (`CreateDXGIFactory1`, `EnumAdapters1` slot 12, `GetDesc1` slot 10), no NuGet. `IDXGIAdapter3::QueryVideoMemoryInfo` is deliberately not called: a wrong vtable index would be an uncatchable crash and it can't be tested off-device; **VERIFY** vtable order against dxgi1_4.h. Any failure returns "unknown", never throws. Software adapters (`Flags & 2`) skipped.
- Pure Core `ApuMemoryDiagnostic.Evaluate(snapshot, gameRecommendedRamGb?)` returns `Ok | Tight | Low | Unknown`, the numbers, and plain-English UK advice. Unknown game need = 8 GB. Headroom = available RAM − need; ≥ 2 GB Ok, 0-2 GB Tight, < 0 Low. Red flag: 16 GB device with ≥ 8 GB carve-out. Advice names the BIOS or vendor tool path in general terms (Armoury Crate on ROG Ally; BIOS "UMA Frame Buffer Size" on Legion Go/GPD). Thresholds are heuristics.
- Reuses and does not duplicate the `apu-vram` tweak in `SystemAdvisor`. UI: badge in the game details Notes list and a line in the `PlayAsync` pre-launch checks.

### 10.4 Settings
`GameModeOptions`: `DeferDefenderScans`, `HoldMaintenance` (both default on only where Game Mode is on), `ShowApuMemoryWarning` (default on). Plain-English labels in Settings → Game Mode.

## 11. Library layout (vote recorded 2026-11-12)

Options shown with mock screenshots; the user chose:
- [ ] **A** High-density Fluent grid dashboard (not chosen now)
- [x] **B** Split-view studio inspector (chosen)
- [ ] **C** Dual mode, desktop plus controller Fullscreen (not chosen now)

**B definition**
- Left: compact virtualised game list (cover thumb, title, one-line status such as "60 FPS profile" / "Not optimised"), search, filter chips.
- Right: inspector for the selected game: hero, status chips (profile applied, grade, store), buttons PLAY NOW (accent), Optimise, Studio tab, Revert; stats row (avg FPS, power limit, battery estimate). Reuses `GameDetailsView` and the existing `Details` view model; no new logic in code-behind.
- Instant navigation, zero animation (see `.claude/rules/windows-ui.md`). Removes the current tile scale animation (`MainWindow.xaml` ~242-254) and the non-virtualised `WrapPanel` grid.
- Keyboard and pad: list up/down, right enters the inspector, B/left returns. Selected row keeps the accent ring.
- Out of scope: grid/list toggle (A) and Fullscreen restyle (C). Revisit later by ticking them here.

## 12. Closed-loop telemetry and per-game auto-tuning (vote recorded 2026-11-12)

Options shown as mock screenshots; the user chose:
- Vote 1, engine: [x] **A** closed-loop auto-tuner · [ ] B advisory dashboard · [ ] C suggest-then-apply (not chosen now)
- Vote 2, frame source: [x] **1** extend `EtwFpsTracker` (TraceEvent, in-process) · [ ] 2 bundle PresentMon console · [ ] 3 PresentMon 2.x service
- Vote 3, placement: [x] **Y** separate Telemetry page in the left nav · [ ] X panel in game details (was the recommendation; user chose Y)

**Decisions that follow from the vote**
- Off by default; modes Off / Watch only (decides and logs, changes nothing) / On, global with a per-game override, like Auto TDP. Watch only is the first thing to try on device.
- No new top-level project. Pure logic in `Core/Telemetry`; ETW and appliers in `Windows/Telemetry` and `Windows/Optimization`; page in `App/Views/Telemetry`. (The brief named `Services/Optimization/ClosedLoopTuner.cs`; this repo has no `Services` folder, so it is `Core/Telemetry/ClosedLoopTuner.cs`.)
- Reuse, do not duplicate: `CpuAffinityPlanner`, `ResourceApplier`, `GameModeController.RaiseGamePriority`, `MemoryCleaner`, `PacingTuner`/`RtssClient`, `ThermalGovernor`, `AutoTdpGovernor`, `TemperatureMonitor`, `SystemAdvisor` (HAGS).

### 12.1 Frame source (extends `Windows/EtwFpsTracker`)
- Per-frame record `(timestampMs, frameMs, cpuBusyMs?, gpuBusyMs?)`. Stage 1 has frame time only; busy metrics come once the DxgKrnl queue-packet matching is verified. VERIFY: provider GUIDs and event IDs were recalled from memory, not read from source. Check against PresentMon's source and a live trace before use.
- `Core/Telemetry/RollingFrameStats` (pure): time-based window of 60 s, not a frame count. One-second buckets: average FPS, 1% low = 1000 / p99 frame time, min FPS, median CPU busy and GPU busy. Frames over 1 s are stalls (counted, left out of averages). First 5 s after launch ignored. FPS above the cap is clamped to the cap, as the Auto TDP governor already does.
- If busy metrics are unavailable (not elevated, or events missing), Rules 1 and 2 report "can't tell" and do nothing. Rules 3 and 4 still run.

### 12.2 Decision matrix (`Core/Telemetry/ClosedLoopTuner`, pure, `Update(sample, now) -> actions`)
Evaluated every 1 s. While the temperature is over 85 °C the other rules also hold, even if Rule 4 is in cooldown or out of tries (decided 2026-11-13). A rule fires only after its condition holds for 3 consecutive one-second buckets. Priority 4 > 3 > 1 / 2; while Rule 4 is active the others hold.

| Rule | Condition | Action (reusing existing code) | Cooldown | Releases when |
|---|---|---|---|---|
| 1 CPU-bound | CPU busy / GPU busy > 1.15 | High priority (`RaiseGamePriority`), P-core affinity (`CpuAffinityPlanner`), hold back background apps (`ResourceApplier`) | 60 s | ratio < 1.05 for 15 s, or game exit |
| 2 GPU-bound | GPU busy / CPU busy > 1.15 | Raise the power profile where the machine has one; HAGS is checked and advised only (`SystemAdvisor`), never changed | 60 s | ratio < 1.05 for 15 s |
| 3 Micro-stutter | 1% low < 70 % of average | Frame cap at monitor Hz − 3 (`PacingTuner`), trim working sets (`MemoryCleaner`) | 30 s | 1% low ≥ 80 % of average for 30 s |
| 4 Thermal | CPU or GPU > 85 °C (`TemperatureMonitor`, existing 16 s averaging) | Back to stock power profile, non-activating toast (`TempAlertWindow`) | 20 s | < 80 °C for 30 s |

- Deviation from the brief: "suspend non-essential background services" is replaced by lowering background app priority via `ResourceApplier`. Suspending services is not revertible enough for this app.
- When Auto TDP is On it owns the watts: Rule 2 becomes advice only, and Rule 4 defers to `ThermalGovernor` (no second thermal path).
- Anti-cheat games: no priority, affinity or memory actions (same skip list as DLL swaps). Telemetry (passive ETW) still runs.
- Max 3 applications per rule per session, so a rule that does not help stops trying. A change that made 1% low or temperature worse over the next 16 s is undone and not retried this session. Exception (decided 2026-11-13): Rule 4 is never undone while the temperature is still over 85 °C, because removing cooling on a hot machine is worse than a change that hasn't helped yet.
- Thread safety: one sampler thread calls `Update` under a lock; the tuner holds no references to UI. Returned actions run on `Task.Run` with a `CancellationToken`; results come back through the VM with `Dispatcher.BeginInvoke`. Appliers never throw out of the background thread.
- Revertible: a restore record (`closed-loop-restore.json`) is written before each action, undone at session end, and `RecoverIfNeeded` runs at start-up.

### 12.3 Telemetry page (vote Y)
- New left-nav item "Telemetry" (`NavButton`), page switched by `Visibility`/`ContentControl` swap. No `Frame`, no Storyboard, no transitions (WPF equivalent of `SuppressNavigationTransitionInfo`).
- Shows: live tiles (FPS, 1% low, CPU busy, GPU busy, CPU/GPU °C), frame-time graph (last 60 s), the four rules with state and cooldown, an action log with Revert, mode switch (Off / Watch only / On), and a "why it isn't running" line.
- Bindings come from one VM that updates once a second; tokens only (see `.claude/rules/windows-ui.md`).

### 12.4 Not in scope
PresentMon bundling or service (votes 2 and 3), suggest-then-apply (vote C), HAGS changes, service suspension, any hook or injection into games.

## 13. Per-game upscaler engine (votes 2026-11-13: 1A, 2A, 3A)
Builds on `Core/Upscalers` (`UpscalerLibrary`, `UpscalerAdvisor` OptiScaler plan, `DxvkPlanner`) and `UpscalerUpdateService`. WPF, not WinUI 3; navigation stays instant (`Visibility`/`ContentControl`).

### 13.1 Votes
- [x] **1A** OptiScaler proxy DLL (downloaded from its official GitHub Releases, never bundled: GPL-3.0) with native DLL swap as fallback. Anti-cheat games skipped (`GameModLayout.HasAntiCheat`).
- [x] **2A** One-click per-game toggle: restore record first, `.bak` of every file touched, `RecoverIfNeeded` at start-up, hash re-check at launch (Steam patches).
- [x] **3A** Telemetry reuses `EtwFpsTracker` + `RollingFrameStats` (average, 1% low) and `AbTest` for before/after. No PresentMon binary.
- [ ] 1B native swap only, 2B manual files, 3B bundled PresentMon (not chosen).
- [x] **AMD NR exception** (user approved 2026-11-15; `FEATURE_PROGRESS.md` §7b): the only download source beyond OptiScaler's own Releases is the Releases of `3zwr1/AMD-NR---OptiScaler`, a GPL-3.0 OptiScaler fork. Same checks (host allow-list, SHA-256 from the asset digest, zip-slip guard), never bundled, replaces stock OptiScaler per game, anti-cheat games skipped.

### 13.2 Upscaler central store
`<data>/upscalers/optiscaler/<version>/` holds the downloaded release (SHA-256 checked against the asset `digest` when present, zip-slip guarded extract, host allow-list = OptiScaler GitHub Releases) and a `OptiScaler.ini` template. Per game, the ini is generated from the template (key-level, `Dx12Upscaler`, `[FSR] UpscalerIndex`, `[QualityOverrides]` ratios). Not under `Assets/`: that folder ships inside the app and can't hold a downloaded GPL binary. VERIFY before build: proxy DLL names and uninstall steps (OptiScaler wiki).

### 13.3 Toggle pipeline
Update 2026-11-13: install and Revert already run through `OptiScalerTweak` + `TweakEngine` (`.bak`, `AppliedChange` ledger). Reuse them; add only the gaps (settings, anti-cheat refusal, hash re-check, recovery). The separate `upscaler-restore.json` below is not built unless the ledger proves insufficient.
1. Refuse when anti-cheat is found, the install dir is unwritable, or the exe is running; say why in plain English.
2. Write `upscaler-restore.json` (per game: files added, files replaced, `.bak` paths, SHA-256 of each) before any copy.
3. Copy `.bak` first, then the proxy DLL, then the generated `OptiScaler.ini`. Temp-then-replace.
4. Disable: delete added files, move `.bak` back, verify hashes, delete the record. A file changed since we wrote it is left alone and reported.
5. Start-up `RecoverIfNeeded` finishes any half-done toggle.
- Reuse `FileReplaceAction` / `AppliedChange`; no second apply path.

### 13.4 Monitoring
`RollingFrameStats` feeds the game panel: FPS, 1% low, and the mode (Quality / Balanced / Performance) from the configured ini ratio, labelled "configured" because the game's own setting can override it. `AbTest` stores before/after (without/with upscaler) per game. FSR 4 shown only on RDNA3/4 (`Fsr4GpuSupport`); label "FSR 4.x" (4.1 unconfirmed).

### 13.5 Not in scope
Bundling OptiScaler, PresentMon, hooks into game processes, online games with anti-cheat, any ROM/BIOS content.

## 14. Performance suite delta (vote recorded 2026-11-16: option A)
Five features were requested; the audit (`FEATURE_PROGRESS.md` §8) found them mostly built. This section covers only the gaps.

- **14.1 Timer:** existing 0.5 ms request kept. New `GameModeOptions.TimerOnWindows11`, default off, so Windows 11 users can opt in. On Windows 11 the request is process-wide only for Fitz, so it may not help the game. VERIFY on device.
- **14.2 Shader caches:** `D3DSCache`, NVIDIA and AMD locations already listed. Clearing is refused while a game session runs (`HardwareViewModel.IsGameRunning`).
- **14.3 OptiScaler:** unchanged mechanism (`OptiScalerTweak`, `.bak`, ledger, Revert). Added `OptiScalerStatus.ReplacedFiles`: at page load, a placed file whose size differs from the saved copy is reported. Not built: SHA-256 per file and crash recovery mid-install (needs a ledger field).
- **14.4 Defender and maintenance:** unchanged (§10). Device test only.
- **14.5 CPU-bound pinning:** `BusyEstimator` supplies the missing busy readings from the game's GPU load (Windows "GPU Engine" counters, `GpuProcessCounters`). CPU time is taken as the whole frame, GPU time as frame x GPU load; `null` at the frame cap or refresh rate. Thresholds are the existing `BoundRatio` 1.15 / release 1.05. Pinning itself is the existing `CpuAffinityPlanner` path. ETW busy metrics stay open.
- **Hooks:** the Stop build hook skips silently when `dotnet` is missing (mobile or SDK-less sessions) and still blocks on a real build failure.

## 15. BlueStacks direct launcher and LSFG 2x (voted A, 2026-11-16)

- **15.1 Scanner:** `BlueStacksLocator` finds BlueStacks 5/10 (registry, then Program Files), reads instances from `bluestacks.conf`, and lists third-party apps with `HD-Adb.exe shell pm list packages -3` (needs Android Debug Bridge on). BlueStacks' own apps are left out. Button: Add Android games.
- **15.2 Card and launch:** each app becomes a `Game` (`ExePath` HD-Player, `InstallDir` BlueStacks folder, `AndroidPackage`, `BlueStacksInstance`). The session starts it with `--instance <id> --cmd launchApp --package <pkg>`. Names are validated first.
- **15.3 LSFG 2x:** `Lsfg.Plan` is 60 real frames shown as 120, 2x only. RTSS holds the base rate; `Lsfg.GpuGuard` steps the cap down 5 FPS (floor 40) after 3 samples over 95% GPU and back up after 10 samples under 83%. `LsfgApplier` patches Lossless Scaling's Settings.xml (existing keys only), with a backup and `lsfg-restore.json`.
- **15.4 Reused:** priority, P-core/V-Cache pinning (`CorePinning.Auto`), the 0.5 ms timer (on by default on Win 11, can be unticked in Settings), Defender shield and shader clear (optional per game) all come from the existing session.
- **15.5 Known limits:** if BlueStacks was already open, the session lasts until BlueStacks closes. Registry names, config keys, `launchApp` and Lossless Scaling key names are unverified until the device test.

## 16. Handheld performance suite (voted A, 2026-11-19)
Audit in `FEATURE_PROGRESS.md` §10. Three of four modules were already built, so only the gap is new.

- **16.1 Standby RAM:** existing `MemoryCleaner.PurgeStandbyList` (`NtSetSystemInformation`, class 80 `SystemMemoryListInformation`, command 4 `MemoryPurgeStandbyList`, needs admin and `SeProfileSingleProcessPrivilege`). `Native.EmptyWorkingSet(nint)` (psapi) is declared but not used on other processes: trimming a running app's working set makes it page-fault back in, which causes stutter, so it is not called on background apps.
- **16.2 Disk I/O priority (new):** `Windows/Optimization/ProcessIoPriority`. `NtSetInformationProcess(handle, ProcessIoPriority = 33, ref uint hint, 4)` with hint `IoPriorityHigh = 3` (hints: 0 VeryLow, 1 Low, 2 Normal, 3 High, 4 Critical, kernel only). Handle needs `PROCESS_SET_INFORMATION` (0x0200); High needs `SeIncreaseBasePriorityPrivilege` (admin). The class number is from ntdll community headers, not Microsoft docs: VERIFY on device by reading it back (`NtQueryInformationProcess`). Applied next to `RaiseGamePriority` for the game's own processes only, gated by `GameModeOptions.RaiseIoPriority`. Per-process, so it disappears when the game exits; nothing to restore. Failure is silent (no admin, protected process).
- **16.3 GPU power and HAGS:** existing per-game `GpuPreference=2` (`OptimizationPlanner`) and HAGS read/advice (`SystemAdvisor`). HAGS is never changed (§14). No new code.
- **16.4 APU RAM safety:** existing `ApuMemoryDiagnostic` + `DxgiMemoryProbe` (`GlobalMemoryStatusEx` + DXGI `DedicatedVideoMemory`/`SharedSystemMemory`). Badge shows when game headroom is under 2 GB (Tight) or negative (Low). No new code.

## 17. Seven-pillar Game Booster update: audit and vote (requested 2026-11-26; **vote recorded: A, L2**)
Audit in `FEATURE_PROGRESS.md` §12. Voting card: `VOTING_CARD.html` (root) and `.claude/VOTING_CARD.md`. No application code until the vote is recorded.

**Audit result (read-only, from source):** six of the seven pillars are already built. Duplicating them would add a second path to the same setting, which CLAUDE.md forbids.

| # | Pillar | Status | Where |
|---|---|---|---|
| 1 | NtSuspend + services + restore | Built | `GameModeController` (`SuspendProcesses`, `ServiceController` stop/start, restore state), `ResourceGuard`, `SleepSupport` |
| 2 | P-core / V-Cache affinity, High priority | Built | `CpuAffinityPlanner`, `CpuTopologyReader`, `GameSession`, `ClosedLoopApplier`, `RaiseGamePriority` |
| 3 | 0.5 ms timer | Built | `Native.NtSetTimerResolution(5000)` in `GameModeController`; Windows 11 on by default (§14) |
| 4 | Standby list purge | Built | `MemoryCleaner.PurgeStandbyList` (§16.1) |
| 5a | Ultimate Performance, core parking | Built | `PowerPlans.UltimatePerformance`, `PreviousCoreParkingMin` in `GameModeController` |
| 5b | Equalizer APO profile | **Missing** | no code |
| 6a | Frame pacing via ETW | Built (no PresentMon binary; same ETW events) | `EtwFpsTracker`, `RollingFrameStats` |
| 6b | DLL swapper | Built | `UpscalerLibrary`, `UpscalerUpdateService` |
| 7 | Diagnostic logger + export | **Missing** (only `launcher.log`, a path-only `Redact`) | `AppServices.Log`, `ModDoctor.Redact` |

**Requested items that do not match the repo or Windows (need your call):**
- "Global" 0.5 ms timer: on Windows 11 the request only benefits the requesting process (§14.1, VERIFY on device). A second requester, `timeBeginPeriod` in `Controllers.cs`, exists; its purpose was not audited.
- `ffx_fsr3.dll`: not found in the repo (current names are `amd_fidelityfx_dx12.dll` / `_vk.dll`). Unverified: do not add until checked against FidelityFX docs.
- Service list `SysMain`, `PrintNotify`, `SearchIndexer`: current default list not compared yet.
- Job Object restore: existing restore uses `Process` exit + restore record + start-up recovery. A Job Object would not survive a Fitz crash either, so it is not added.
- New nav tabs (CPU Topology, Audio & Display) and a wholesale "Tactical HUD" restyle conflict with CLAUDE.md ("don't restyle wholesale", instant navigation). Layout is therefore a vote (17.2).

### 17.1 Scope vote
- [x] **A. Delta of the 7-pillar engine:** Equalizer APO profile writer (key-level, backup + restore record), Diagnostic logger (off by default, secret redaction, one-tap export), frame-time variance and 1% low card on the existing ETW data, DLL version floor checks (DLSS 3.7+, XeSS 1.3+, FSR 3.1+), timer-requester de-dup. Everything else reused.
- [ ] **B. Minimal:** Diagnostic logger + export only. No Equalizer APO, no new cards.

### 17.2 Layout vote
- [ ] **L1.** One new "Booster" page (Visibility swap, no Frame) with cards: Freezer, Topology, Timer, Memory, Power and Audio, Frame pacing, Diagnostics.
- [x] **L2.** No new page: extend Settings → Game Mode and the Telemetry page; Diagnostics under Settings.

### 17.3 Planned rules (if A)
- Equalizer APO: edit only a Fitz-owned `Include:` line / `fitz.txt` in its config folder; never rewrite `config.txt`. Not installed → feature off with a hint.
- Diagnostic logger: default off, ring buffer, zero work when off; regex redaction of tokens, API keys, `SWID`, `ESPN_S2`, cookies, user paths before any write. Pure logic in `Core/Diagnostics` with tests.
- Frame pacing: reuse `EtwFpsTracker`; no PresentMon dependency, no injection.

### 17.4 Built (2026-11-26, vote A + L2)
- `Core/Diagnostics/LogRedactor` + `DiagnosticPackage` (pure, tested). `Log.Write` now redacts; `Log.Trace` is a no-op unless `LauncherSettings.DiagnosticLogging`. Export: `Windows/Diagnostics/DiagnosticSnapshot` writes `diagnostics/fitz-diagnostic-*.log` (system, timer resolution, affinity, restore files, last 400 log lines). Settings → Game Mode → Diagnostics.
- `Core/Audio/EqualizerApo` (pure, tested) + `Windows/Audio/EqualizerApoApplier` (backup, `eqapo-restore.json`, revert at exit and start-up). `GameModeOptions.AudioProfile`, default Off.
- `Core/Telemetry/FramePacing` + "Frame pacing" card on the Telemetry page (1% low vs average, from the existing ETW feed). A true frame-time variance figure is not built.
- `UpscalerLibrary.BelowFloor` (DLSS 3.7, XeSS 1.3); the update tweak title notes an older-than-minimum DLL.
- **Timer de-dup: not needed.** `timeBeginPeriod(1)` in `Controllers.cs` serves the controller poll loop; the finest request wins, so it does not conflict with the 0.5 ms request.
- Not built: spatial/HRTF audio, FSR floor (version scheme unverified), `ffx_fsr3.dll`, Job Object restore, new nav tabs.

## 18. Cyber Glass restyle, Windows only (requested 2026-11-27; **vote recorded: A · bundle · inspector · reuse · ring · flat · archive**)

The first brief named Android / Compose TV; the user corrected it on 2026-11-27: **Windows (WPF) only**. Card: `VOTING_CARD.html` (the booster card is archived as `VOTING_CARD.booster.html`).

**Standing rule (user, 2026-11-27): no option may affect game performance.** Anything that could is gated so it stops while a game runs, and can be switched off entirely with **Low-impact mode** (Settings → Look).

### 18.1 Votes
- Look: [x] **A** Cyber Glass + Bento · [ ] B Windows 11 Fluent dark · [ ] C Monochrome
- Fonts: [x] **Bundle** Outfit / Inter / JetBrains Mono (SIL OFL 1.1) · [ ] Keep Segoe UI Variable / Cascadia Mono
- Telemetry row: [x] **Inspector** (replaces the §11 stats row, which was never built) · [ ] Top bar · [ ] Both
- Profile switch: [x] **Reuse** existing settings · [ ] Display only
- Focus: [x] **3 px ring, no scale** · [ ] Ring + 1.05× scale
- Glass: [x] **Flat translucent fill** · [ ] Live 16 px blur
- Old card: [x] **Archive** · [ ] Overwrite

### 18.2 Built
- `Theme.xaml` token values: Bg `#0B0E14`, Deep `#070A0F`, Accent `#00F2FE`, Good `#10B981`, Warn `#F59E0B`, Bad `#EF4444`; `ArtPalette.Default` matches. Per-game retint unchanged. Fonts load from `Assets/Fonts` with Windows fonts as fallback.
- Focus ring 3 px on library rows (padding trimmed so rows don't change size). Buttons and text boxes keep their 2 px focus ring: 3 px would resize them on focus (reviewer finding). Chips and checkboxes now show the accent ring on keyboard/pad focus (they showed none).
- Bento row under the Play actions: CPU, GPU (clock, load, temperature), Memory, and the profile switch. Tiles use `BentoTile` (flat `GlassFill`, 8 px corners).
- `Core/Telemetry/LiveReadout` (pure, tested): sensors are read every 2 s only when the launcher is the foreground window **and** the Library is showing **and** no game runs **and** not in safe mode **and** Low-impact mode is off. Otherwise the timer stops.
- `Core/Optimization/PerformanceProfiles` (pure, tested): Turbo = Cooling Off + Auto TDP Off; Balanced = Cooling Balanced + Auto TDP default; Battery saver = Coolest + Auto TDP On (APUs only for Auto TDP). Writes `Game.Cooling` / `Game.AutoTdp` only; the existing session appliers and restore records apply them at the next Play.
- `LauncherSettings.LowImpactMode` (default off): stops the live readings. The per-game colour swap is now always instant (the old 280 ms fade broke the zero-animation rule).

### 18.3 Performance impact (honest list)
- Colours, fonts, ring, flat tiles: drawn only when the launcher repaints; no cost while a game is in front. [PLAUSIBLE: WPF does not render a hidden or covered window's content; not measured.]
- Live readings: same sensor path as the Hardware page (`TemperatureMonitor.Read`, a few ms per read). Gated off during play. A game started outside Fitz in a window *beside* the launcher, while the launcher has focus, would see the 2 s reads; Low-impact mode removes this.
- Battery saver / Turbo change real power settings for the next session, by design; they reuse the existing, revertible appliers.
- Not done: live blur (rejected), scale-on-focus (rejected).

## 19. Gold Standard kernel/GPU/audio upgrade: audit and vote (requested 2026-11-28; **vote recorded: A**)
Card: `VOTING_CARD.html` (root) and `.claude/VOTING_CARD.md`; the Cyber Glass card is archived as `VOTING_CARD.cyberglass.*`. Rules: `.claude/rules/win32-kernel.md`. No application code until the vote is recorded.

**Audit (read-only, from source and Microsoft Learn):**

| Request | Status | Where / finding |
|---|---|---|
| `NtSuspendProcess` freezer + resume | **Built** | `GameModeController.SuspendProcesses`, `ResourceGuard`, `SleepSupport`; restore record persists `SuspendedPids`. Default list is only `OneDrive.exe`. |
| 0.5 ms timer | **Built** (Windows 11 on by default, §14) | `NtSetTimerResolution(5000)` in `GameModeController`. |
| Timer "inside the game process" | **Rejected** | Injection (CLAUDE.md). `timeBeginPeriod` is per process since Win10 2004 [V], so Fitz's request cannot help the game. |
| Timer, real gap | Missing | Opt the game out of Windows 11 timer-ignoring via `ProcessPowerThrottling` (see rules §3) [V]. |
| HAGS | **Built** (read + advisor toggle) | `HardwareScanner`, `SystemAdvisor`. |
| ADLX | **Built** for Anti-Lag/Chill/Boost/Sharpening/RSR/FMF | `AmdFeatures`. Smart Access Memory interface: UNKNOWN. |
| NVAPI / Resizable BAR per game | Missing, **[U]** | Driver-profile keys unverified; ReBAR is a firmware setting. Read-only status first. |
| Equalizer APO profile + restore | **Built** | `Core/Audio/EqualizerApo`, `EqualizerApoApplier`, `GameModeOptions.AudioProfile` (default Off, global, not per game). |
| Peace / spatial audio | Missing, **[U]** | No file or API verified. |
| Real-time PresentMon graphs | **Conflicts** | Voted "No PresentMon" (§13); ETW (`EtwFpsTracker`) already feeds the Telemetry page. |
| HUD palette, 0 ms transitions | **Built** | §18 (`#0B0E14`, `#00F2FE`, `#10B981`, `#F59E0B`). |
| `Services/*.cs` file names | **No fit** | `Windows/Services` does not exist; CLAUDE.md says reuse the owner. |

### 19.1 Scope vote
- [x] **A. Gold Standard delta:** per-game freeze list (default empty beyond OneDrive; user picks browsers/Discord/RGB), session-exit and crash resume check, Windows 11 timer opt-out for the game, read-only ReBAR/HAGS status card (writes only once keys are verified), per-game audio profile, Stop hook that runs `dotnet test`, subagent model env.
- [ ] **B. Standard priority shift only:** no new code beyond the existing High-priority path.

### 19.2 Acceptance criteria (Given-When-Then, if A)
- **Freezer.** Given a user-listed process is running and a game session starts, when the session starts, then the process is suspended, its PID and image name are in the restore record first, and it shows as paused in the report. Given the game exits or crashes, then every recorded process is resumed; a PID whose image name changed is skipped. Given Fitz crashes mid-game, when it next starts, then recovery resumes them.
- **Timer.** Given Windows 11 and `TimerOnWindows11` on, when the game starts, then Fitz sets the game's `IGNORE_TIMER_RESOLUTION` state to "honour" and records the previous state; on exit the previous state is restored. Given Windows 10 or the setting off, then nothing is written. The 0.5 ms request is never made inside the game.
- **GPU.** Given a supported GPU, when the card loads, then HAGS and (where readable) Resizable BAR show as On/Off/Unknown with the reason. Given the keys are unverified, then nothing is written.
- **Audio.** Given Equalizer APO is installed and a game has a profile, when it starts, then only `fitz-profile.txt` and the `Include:` line change; when it exits or Fitz restarts after a crash, then they are removed. Not installed means off with a hint.

### 19.3 Built (2026-11-28, vote A)
- `Core/Optimization/FreezeSafety` (`MayFreeze`, `SameProcess`), `TimerOptOut.ShouldApply`, `Core/Audio/AudioProfiles.Resolve`, `Game.AudioProfile` (null = Settings default). Tests first in `GoldStandardTests` (676 pass).
- Freezer: `GameModeController` skips system/launcher/anti-cheat names even if listed, records PID and image name **before** suspending, and resumes a PID only if its image name still matches (also from older state files via the names list).
- Timer: `GameModeController.HonourTimerRequests` sets the game's `IGNORE_TIMER_RESOLUTION` bit to "honour" from `GameSession` (Windows 11, `HighResolutionTimer` and `TimerOnWindows11` on). No restore record: the state ends with the game process. The flag value `0x4` is not in the Microsoft pages checked: **VERIFY on device**.
- Audio: per-game "Sound" selector in the game page; `ActivatePreLaunch` takes the game's profile over the global one.
- Config: Stop hook now also runs `dotnet test tests/FitzLauncher.Core.Tests` (exit 2 on failure, skipped without dotnet); `CLAUDE_CODE_SUBAGENT_MODEL=haiku` in `.claude/settings.json`.
- Not built: ReBAR status card (no verified read path; HAGS is already shown), NVAPI writes, Peace/spatial audio, `ARCHITECTURE.md`, `audio-eq.md`, `ui-hud.md`, PresentMon, any code inside the game process.


## 20. Overlay hook check and ZeroHook companion (requested 2026-12-08; **vote recorded: A · D1 · L1**)
Card: `VOTING_CARD.html` (root) and `.claude/VOTING_CARD.md`; the Gold Standard card is archived as `VOTING_CARD.goldstandard.*`. Vote recorded 2026-12-08.

**Research (read-only, ZeroHook commit `9bceb86`, 2026-12-07):** ZeroHook is a GPL-3.0 PowerShell 5.1 script (`ZeroHook.ps1`, about 36,400 lines) with a WPF window and a small C# `.exe` wrapper. It blocks overlay DLLs by adding a *Deny Read & Execute* permission for Everyone (NVIDIA's telemetry library: INTERACTIVE only), and also changes Vulkan layers, Game DVR, vendor services, startup entries, scheduled tasks, about 100 registry policies and Defender exclusions. It re-applies them at every sign-in through the `ZeroHook_AutoBlock` and `ZeroHook_LauncherReapply` scheduled tasks. Its undo record is `%ProgramData%\ZeroHook\undo-record.txt`; its Exclusions List is `%LOCALAPPDATA%\ZeroHook\exclusions.json` (a JSON array of path-based IDs). Its performance figures are single runs by the author and users, not independently replicated.

**Why Fitz does not copy or merge it:**

| Concern | Finding |
|---|---|
| Licence | GPL-3.0. Copying or porting its code would make Fitz a GPL derivative. Downloading and launching it is fine. Facts (which DLL belongs to which overlay) are not code. |
| RTSS | ZeroHook blocks RTSS DLLs by default. Fitz loads `RTSSHooks64.dll` itself (`RtssClient.cs:113`) for caps and the overlay, so a deny on it breaks Fitz. |
| Steam Input | Blocking the Steam overlay stops Steam Input for non-Xbox controllers (ZeroHook's own README says so). Handheld risk. |
| Two paths to one setting | Defender, Game DVR, timer and background apps are already owned by Fitz (§10, §14, `ResourceGuard`). CLAUDE.md forbids a second path. |
| Revert model | ZeroHook's changes are system-wide and last until restored. Fitz reverts when the session ends, with a restore record first. |
| Anti-cheat | File-permission changes on launcher or overlay DLLs can trip integrity checks (ZeroHook's README warns of this). |

**Existing code that already overlaps (reuse, never duplicate):** `ResourceGuard` (never-touch names include `RTSS`, `RTSSHooksLoader64`, `MSIAfterburner`, `HidHideCLI`), `RtssClient`, `SessionHoldPlanner` / `DefenderScanDeferral`. No module-list reader exists yet.

### 20.1 Scope vote
- [x] **A. Hybrid (recommended):** (1) read-only live hook check, (2) overlay report with built-in "never block" rules, (3) optional ZeroHook companion: official-Releases download, launch button and a warning when its Deny rules hit something Fitz needs. No blocking code in Fitz.
- [ ] **B. Hook check and report only:** (1) and (2). No ZeroHook download or button.
- [ ] **C. Integrate ZeroHook with pre-seeded exclusions:** Fitz writes RTSS, Steam overlay and controller entries into ZeroHook's `exclusions.json`. Not recommended: the ID strings are unverified, the file format can change between ZeroHook versions, and it edits another app's config.

### 20.2 Per-session overlay deny vote
- [x] **D1. Later (recommended):** decide again after the hook check has been tested on a device.
- [ ] **D2. Build now:** deny-ACL on overlay DLLs at game launch, removed at exit, restore record first. Highest risk: anti-cheat, Steam Input, racing launcher updates.
- [ ] **D3. Never.**

### 20.3 Where it shows
- [x] **L1 (recommended):** no new page. A card under Settings → Game Mode, plus a line in the end-of-session report when an overlay was loaded.
- [ ] **L2:** also a per-game "Overlays" row on the game page. Still no new nav tab.

### 20.4 Planned rules (if A or B)
- **Hook check is read-only and from outside.** Read the loaded-module list of the running game process (public API, `Process.Modules`-style read), never inject, never open the game with write access. Games whose module list cannot be read (anti-cheat) show "Can't see inside this game (protected)", not an error. Anti-cheat games are skipped, per CLAUDE.md.
- **Never-block list (advice text only):** RTSS and `RTSSHooks*.dll` (Fitz needs it), MSI Afterburner, Steam overlay while a non-Xbox controller is connected (Steam Input), HidHide, ViGEm, Sony HID tools.
- **DLL catalogue:** pure data in `Core/Overlays` (name, owner app, cost note, "needed by Fitz" flag) with tests. Names come from the vendors' own files and ZeroHook's public list; every entry is **[U]** until seen on a device.
- **Code placement:** decision logic (catalogue, report text, never-block rules) in `Core/Overlays`; module reader and Deny-rule reader in `Windows/Overlays`; card in `App`. No new top-level project, no `Services/` folder.
- **ZeroHook companion (A only):**
  - Download only from the Releases of `GS-ZeroHook/ZeroHook`, through the existing GitHub Releases download path (host allow-list, SHA-256 from the asset `digest` when present). Locate that path before coding; do not add a second downloader.
  - Never bundled (GPL-3.0). Stored in its own folder; the user starts it; Windows shows its own admin prompt.
  - Fitz never runs `ZeroHook.ps1 -AutoBlock`, never edits `exclusions.json`, never changes its permissions or scheduled tasks, and never removes a Deny rule.
  - Fitz only reads the Deny rules on files it knows (RTSS folder, Steam overlay) and warns in plain English: "ZeroHook is blocking RivaTuner. Fitz's overlay and frame caps need it. In ZeroHook, open Exclusions List and tick RTSS." The same warning shows when a Sony or other non-Xbox controller is connected and the Steam overlay is blocked.
  - Missing network or missing download means the button explains and nothing else breaks (as providers do in the Emulation Hub).
- **User-facing text:** plain English, UK spelling.

### 20.5 Acceptance criteria (Given-When-Then, if A)
- **Hook check.** Given a game is running and its module list is readable, when the user opens the card, then each loaded overlay DLL is listed with its app and a one-line cost note, and RTSS is marked "Needed by Fitz". Given the game is protected, then the card says so and lists nothing.
- **Report.** Given a session ends and an overlay DLL was loaded, then the end-of-session report names it once.
- **Warning.** Given ZeroHook has a Deny rule on an `RTSSHooks*.dll`, when Fitz opens Settings → Game Mode, then the warning shows and nothing is changed.
- **Companion.** Given the download succeeds and the hash matches, then the button launches ZeroHook. Given the hash is missing or wrong, then nothing is installed and the reason is shown.
- **No side effects.** Given any of the above, then no file permission, service, task or registry value is written by this feature.

### 20.6 Not planned
- Porting any ZeroHook code, bundling it, silent runs, editing its files.
- Blocking services, Defender exclusions or Windows tweaks (already owned elsewhere in Fitz).
- Hooks or injection of any kind.

### 20.7 Built (2026-12-08, vote A · D1 · L1)
- `Core/Overlays`: `OverlayCatalog` (9 file names, all **[U]**), `OverlayAdvisor` (`Check`, `BlockWarnings`), `ZeroHookRelease.Pick` (official repo, `ZeroHook.exe` only, size and SHA-256 required). Tests first in `OverlayHookTests` (21; 711 Core tests pass).
- `Windows/Overlays/OverlayHookReader`: loaded-module read from outside (skipped for anti-cheat), Deny-rule read on RTSS and Steam overlay files (permissions only, nothing written).
- `GameSession`: one check 20 s after launch; result in `OverlayCheck`, one line in `ResourceReport` when overlays were found.
- App: `ZeroHookService` (download with size and checksum check into `<data>\zerohook\<tag>\`, launch through the shell for its own admin prompt), Settings card "Overlay hooks" and "ZeroHook (optional)". No new nav page (L1).
- Not built: per-session deny (D1: later), reading or writing ZeroHook's files, the game-page row (L2). Reused existing GitHub host allow-list; the download loop is a copy of the AMD NR one, not a shared helper.
- Unconfirmed on device: catalogue names, `Process.Modules` on 32-bit games, `GetAccessControl` on RTSS files, ZeroHook's own admin prompt and its asset digest being published.

## 21. Per-game AMD undervolt (Curve Optimizer) profiles: audit and vote (requested 2026-12-09; **vote recorded: A**)
Preview: `PREVIEW.html` (root). Rules: `.claude/rules/amd-undervolt.md`. Map: `ARCHITECTURE.md`. No application code until the vote is recorded.

**Audit (read-only, from source):**

| Request | Status | Where / finding |
|---|---|---|
| Curve Optimizer all-core offset | **Built** | `RyzenAdjClient.ApplyUndervolt` (`--set-coall`, `UndervoltLadder.Encode`), session apply/clear and re-apply after sleep in `GameSession`. |
| Default -15 | **Built** | `Settings.UndervoltTarget = -15`; the ladder steps 0, -5, -10, -15 over clean sessions. |
| 0 to -30 range | **Built** (choice of -10…-30) | `SettingsView.xaml` "Go as far as". No slider; no clamp function in Core. |
| Crash token + reset on start-up + warning toast | **Built** | `undervolt-active` marker; `App.xaml.cs` backs off a step (`UndervoltLadder.AfterCrash`), clears the offset, shows a toast. |
| `ryzenadj.dll` P/Invoke, `RyzenAdjService.cs` | **Conflicts** | RyzenAdj runs as the CLI. A DLL binding is a second path to the same setting. `set_curve_optimizer` is not a RyzenAdj function; the DLL name is not verified **[U]**. |
| STAPM 7-35 W clamp | **Conflicts** | Global limits are `PowerMinWatts` 25 / `PowerMaxWatts` 85 (user-set); Auto TDP 25-60. A fixed 35 W cap would cut desktop APUs. |
| Per-game TDP on launch, restore on exit | **Built** | `Game.PowerWatts`, `AutoTdpProfiles`, `power-restore.json` + `RecoverIfNeeded`. |
| Per-game `CurrentCO` / `RecommendedCO` / custom baseline | **Missing** | Only one global value (`Settings.UndervoltCurrent`). |
| "Apply Recommended", "Save as game baseline", mV readout | **Missing** | |
| `NtSuspendProcess` freezer | **Built** | §19.3 (`GameModeController.SuspendProcesses`, `FreezeSafety`). |
| 0.5 ms timer | **Built** | `NtSetTimerResolution(5000)` + Windows 11 opt-out (§19.3). `timeBeginPeriod(1)` is 1 ms and already used by `Controllers.cs`. |
| Equalizer APO per game | **Built** | §19.3. Peace / spatial: not built, no file or API verified. |
| PresentMon 1% low graph | **Conflicts** | Voted "No PresentMon" (§13). ETW `EtwFpsTracker` already feeds the Telemetry page. |
| "Stress Test Stability" button | **Missing, [U]** | No stress tool is bundled; downloading one is outside the allowed sources. The existing A/B auto-benchmark can run the game itself. |
| `Services/*.cs` file names | **No fit** | `Windows/Services` does not exist; CLAUDE.md: reuse the owner. |
| Stop hook `dotnet test \| head -50 \|\| exit 2` | **Kept the existing one** | `head` exits 0, so `\|\| exit 2` never fires. The current hook keeps the test exit code. Deny rules for `node_modules`, `dist`, `build`, `*.lock` are already set. |

### 21.1 Scope vote
- [x] **A. Per-game delta (recommended):** `Game.UndervoltCurrent`, `Game.UndervoltRecommended`, `Game.UndervoltBaselineSaved`; pure `UndervoltProfile` in `Core/Optimization` (clamp -30..0, recommended, apply, save, per-game crash back-off); session uses the game's value over the global one; "Undervolt" card on the game page with slider, mV estimate, Apply Recommended, Save as game baseline. Reuse the crash marker, RyzenAdj CLI, ETW 1% low and A/B benchmark.
- [ ] **B. A plus a `ryzenadj.dll` binding:** only after the header names are verified on the shipped release. Not recommended: same result, more native risk.
- [ ] **C. No change:** keep the global ladder.

### 21.2 Recommended value (if A)
1. The game's saved baseline, if set.
2. Otherwise the TDP tier: up to 15 W: -20; 16-25 W: -15; above 25 W: -10. Starting guess, not measured; every chip differs.
3. Never deeper than the global ladder's value once it has settled, unless the user saved a baseline for that game.

### 21.3 Acceptance criteria (Given-When-Then, if A)
- **Clamp.** Given any value, when it is stored or sent, then it is within -30..0; positive values become 0.
- **Apply Recommended.** Given a game with a recommended value, when the button is pressed, then the game's current value equals it and the button text shows it ("Apply recommended (-18)").
- **Save as baseline.** Given a current value, when saved, then recommended equals current and the baseline flag is set.
- **Launch.** Given a game with its own value, when it starts, then that value is sent (marker first); on exit the offset returns to 0 and the marker is removed.
- **Crash.** Given the marker is left from a game with its own value, when Fitz starts, then that game's value backs off a step, its baseline flag is cleared, the offset is reset to 0 and a toast says so.
- **Readout.** The mV figure says "about" and is never used to decide anything.

### 21.4 Not planned
`ryzenadj.dll` (unless B), PresentMon, a bundled stress tester, a fixed 7-35 W clamp, Peace/spatial audio, new `Services` folders, new nav page.

### 21.5 Built (2026-12-09, vote A)
- `Core/Optimization/UndervoltProfile` (`Clamp` -30..0, `TierFor`, `Recommended`, `ApplyRecommended`, `SaveBaseline`, `Effective`, `AfterCrash`, `EstimateMv`, marker format). Tests first in `UndervoltProfileTests` (776 Core tests pass).
- `Game.UndervoltCurrent` / `UndervoltRecommended` / `UndervoltBaselineSet`. A game's own value works even when the global undervolt is off; it still needs an APU and RyzenAdj.
- Crash marker now `offset|gameId` (old `offset` still parsed). Start-up recovery backs off that game's value and clears its baseline; with no game it uses the global ladder. A game's own value does not step the global ladder after a clean session.
- Game page card (APUs only): slider, readout with mV estimate, "Apply recommended (N)", "Save as game baseline", "Use my global setting". Slider binding delayed 400 ms (debounced save). No new nav page.
- Not built: `ryzenadj.dll`, PresentMon graph, stress-test button, 7-35 W clamp (see §21 audit).
- Unconfirmed on device: `--set-coall` acceptance per APU, the 3 mV per count figure, the tier table, slider layout at 150-200 % scale.

## 22. Game Optimizer and Auto-Patcher engine: audit (requested 2026-12-16; built as gap-fill, not voted)
Rules: `.claude/rules/engine-rewriter.md`. The request named a new `FitzLauncher.Optimizer` project; CLAUDE.md forbids new top-level projects and second paths, so only gaps were built. Target is .NET 10 (not 8).

| Request | Status | Where / finding |
|---|---|---|
| CPU topology, P/E, V-Cache CCD | **Built** | `Windows/CpuTopologyReader` (`GetLogicalProcessorInformationEx`), `CpuAffinityPlanner`. |
| Timer resolution query / 0.5 ms | **Built** | `NtQueryTimerResolution` in `DiagnosticSnapshot`; `NtSetTimerResolution(5000)` in `GameModeController`. |
| Affinity, standby purge | **Built** | `CpuAffinityPlanner`, `MemoryCleaner.PurgeStandbyList`, standby guard in `GameModeController`. |
| Engine.ini / boot.config tuning | **Built** | `OptimizationPlanner` (`r.CreateShadersOnLoad`, boot.config keys), `.bak` via `TweakEngine`. No `ConfigRewriter.cs`. |
| DXVK drop + dxvk.conf | **Built** | `DxvkPlanner`, `DxvkService`. |
| Shader cache clean | **Built** | `ShaderCacheTool`. |
| LAA 4 GB patch | **Built now** | `Core/Patcher/PeLaaPatcher` (inspect, patch, checksum, `.fitz-laa.bak`, restore) + 5 tests. Offered as the `laa-4gb` tweak by `OptimizationPlanner` (Experimental, never one-click, skipped when `GameModLayout` finds anti-cheat). Apply and Undo reuse `FileReplaceAction` (backup + ledger). |
| MPO / DWM fix | **Built now (partial)** | `mpo-off` tweak (`OverlayTestMode=5`, Experimental, never one-click). `DisableHWOverlay` / `OverlayMinFPS`: unverified, not shipped. |
| `PresentMonTracker` | **Conflicts** | Voted "No PresentMon" (§13). `EtwFpsTracker` + `ClosedLoopTuner` (§12) already do frame pacing, 1% / 0.1% lows and the closed loop. |
| Model routing / Stop hook | **Already set** | `.claude/settings.json` has `CLAUDE_CODE_SUBAGENT_MODEL=haiku`, deny list, and a bash Stop hook (`head -50`, exit code kept, skipped without `dotnet`). `opusplan` is a local `--model` flag, not a settings key. |

## 23. AI hardware diagnoser and AMD handheld suite: audit (requested 2026-12-20; **vote recorded 2026-12-20: scope A · VBS A · look A**)
Rules: `.claude/rules/hardware-diagnostics.md`, `handheld-apu.md`, `ai-performance.md` (kernel rules already in `win32-kernel.md`). Phase 1 changes no code. Most of the request already exists; the table is what is left.

| Request | Status | Finding |
|---|---|---|
| Bottleneck classes CPU, GPU, stutter, thermal | **Built** | `ClosedLoopTuner` (§12). |
| VRAM-bound, power-limited, disk-stall classes | **Gap** | Inputs exist (`ResourceGuard` VRAM counters, `DiskActivity`, AutoTdp power). Add as tuner rules, same loop. |
| "ETW PresentMon" ingestion | **Conflicts** | Voted No PresentMon (§13). `EtwFpsTracker` already gives frame pacing and lows. 100 ms decision cadence rejected (heat); display only. |
| Auto-fix: priority, affinity, freeze hogs | **Built** | `GameModeController`, `CpuAffinityPlanner`, `ResourceGuard`. |
| Auto-fix: Curve Optimizer and TDP on heat | **Built** | `AutoTdp`, `UndervoltLadder`, heat cap (PR 34). Trim steps stay inside existing clamps. |
| AFMF 2, Anti-Lag, RIS | **Built** | `AmdFeatures` (ADLX 2.0). Legacy ADL not used. Auto-toggle on a bottleneck class is the gap. |
| EPP rebalancer | **Gap** | `PERFEPP` via powercfg with restore record. Value per device must come from an A/B bench. |
| UMA VRAM 1-tap | **Blocked** | Firmware setting; no verified registry/WMI write. Read and advise only until a vendor doc names the key. |
| "Disable SMT" | **Reworded** | Not possible from Windows at run time. Offer "Physical cores only" affinity. |
| VBS/HVCI off | **Opt-in gap** | Read-only exists. Write path needs warning, backup, undo, reboot note. BitLocker excluded. |
| Playbook card with 1-click buttons | **Gap** | New WPF card in the Telemetry page; no new nav page. |
| ONNX stutter predictor | **Deferred** | Rule-based shadow-mode predictor first (`ai-performance.md`). |
| Shader pre-warmer | **Blocked** | No verified way to fill a driver cache from outside. Cleaning exists (`ShaderCacheTool`). |
| MPO, LAA, DXVK, 0.5 ms timer | **Built** | §22, §19. DXVK-GPLAsync: source must be a publisher release; async option unverified for current DXVK. |
| Never-stop list (OneXConsole, HandheldCompanion, ViGEmBus, RtkAudioUniversalService) | **Gap** | Add to `FreezeSafety` tests. |
| New project / ryzenadj.dll / ntdll hooks | **Rejected** | CLAUDE.md: no new top-level project, CLI only, no hooks or injection. |

**Voted (2026-12-20): scope A, VBS opt-in with undo, existing theme.** Built in Phase 2: `VramBound`, `PowerLimited`, `DiskStall` tuner rules (advice, except `PowerLimited` which sets EPP to Balanced with a restore entry), `Rtk*` audio services added to the never-touch prefixes, `memory-integrity` tweak is now a one-click-excluded registry change with undo (Microsoft Learn: HypervisorEnforcedCodeIntegrity\\Enabled). Not built, as voted: UMA write, SMT off, pre-warm, ONNX. Playbook card added on the Telemetry page (follow-up, Luke said yes): one real button (memory integrity on/off), advice lines for the rest. Unverified on a device: `CpuPowerW` is package power, `PERFEPP` values, the heat of EPP Balanced. Votes that were needed: (1) Scope: A = build the gaps only (new tuner rules, EPP, never-list, playbook card, VBS opt-in) [recommended]; B = A plus ONNX; C = everything literally. (2) VBS/HVCI write path: opt-in with undo [recommended], or advice only. (3) Visual: keep the Fitz theme tokens [recommended] or the new palette in the request.

## 24. Code review pass (requested 2026-12-23; no vote needed)

Contracts to keep (rules: `.claude/rules/downloads-and-files.md`):
- DXVK is installed only when its release asset's SHA-256 matches GitHub's `digest`.
- Save restore writes only inside the folders in the backup's manifest, and skips entries with a bad index.
- `RollingFrameStats.Snapshot` reuses its buffers under its lock; callers receive copies of the results, never the buffers.
- The Big Picture carousel stays virtualised (pixel scrolling).
- OptiScaler is unpacked only when its release asset's SHA-256 matches GitHub's `digest` (added 2026-12-25).

## 25. Whole-app audit and next steps (requested 2026-12-26; **vote recorded 2026-12-26: 1A · 2A · 3A · 4A · 5A; built**)
Card: `VOTING_CARD.html` (the overlay card is archived as `VOTING_CARD.overlay.*`). Rules: `.claude/rules/session-restore.md`. Phase 1 changes no application code. Evidence is from reading the source at `e15985f`; nothing here was run on Windows.

| # | Finding | Evidence | Status |
|---|---|---|---|
| 1 | A failed launch leaves CPU boost and AMD driver settings changed until Fitz next starts | `GameSession.cs:540-546` undoes the resource guard, Lossless Scaling and Game Mode only; both were applied at `:503-515` | Bug, confirmed by reading |
| 2 | An error or cancel after launch but before the monitor loop skips every undo step | The only `try` blocks in `RunAsync` are at `:533` (launch) and `:788` (loop); the wrap-up after `:1056` is not in a `finally` | Bug, confirmed by reading |
| 3 | Closing Fitz while a game runs may leave the power limit, heat cap, undervolt and AMD settings on, and the undervolt then looks like a crash | `App.OnExit` does not undo them; `RunAsync` is not awaited; `App.xaml.cs:90` treats the left-over marker as a crash | Likely, needs a Windows run |
| 4 | The diagnostic export holds the last 400 log lines and lists 2 of the restore records | `DiagnosticSnapshot.Export` (`TailLog(…, 400)`); `DipBlame` alone may write 200 lines a session. Session, stutter, analysis and Auto TDP files are not included | Gap |
| 5 | FPS dip causes are only written to the log | `DipBlame` output goes to `Trace`; the game page's "Performance analysis" card does not show it | Gap |
| 6 | 20 open checklist items wait for a device test, and no screen has been seen by Claude | `FEATURE_PROGRESS.md`; CI runs Core tests and a publish, never the app | Gap |
| 7 | 10 icon-only buttons have a tooltip but no accessible name | Mods (2), main window (4), game page (2), Storage (2) | Gap |
| 8 | No known-vulnerable packages; build 0 warnings, 864 Core tests pass | `dotnet list package --vulnerable`, build and test on Linux, 2026-12-26 | Fine |

### 25.1 Votes
1. **Undo safety:** A = every session change is put back on failed launch, early error and close, with the ordering decided in Core and tested [recommended]; B = failed launch only (finding 1); C = leave.
2. **FPS dips:** A = fuller export plus a dip summary on the game page [recommended]; B = fuller export only; C = leave.
3. **How dips look (if 2A):** A = timeline with marked dips [recommended]; B = ranked list of causes; C = one-line summary.
4. **Windows check:** A = CI opens the app on GitHub's Windows machine and saves a picture of each page [recommended; edits `.github/workflows`, which the project settings protect, so this vote is the permission]; B = a "Check this PC" page in the app for the open device tests; C = both; D = neither.
5. **Small fixes:** A = names for the icon buttons, and old finished sections of `FEATURE_PROGRESS.md` moved to an archive file [recommended]; B = button names only; C = leave.

### 25.2 Acceptance criteria (Given-When-Then, for the recommended options)
- Given CPU boost is off for a game, when its launch fails, then CPU boost and AMD settings are back to their earlier values before the error message shows.
- Given a session has applied a power limit, when an error happens before the monitor loop starts, then every applied change is undone once, in reverse order.
- Given an undervolt is active, when Fitz is closed on purpose, then the next start does not report a crash and does not lower the undervolt.
- Given a session with more than 400 log lines, when the package is exported, then all dip lines of the last session are in it, redacted, with a size limit.
- Given a session with dips, when the game page opens, then the card shows when they happened and which process used the CPU, or says the cause is unknown.
- Given a pull request, when CI runs, then a start-up failure fails the job, and page pictures are attached to the run. The pictures show a machine without a handheld, RyzenAdj or a game, so they check layout and start-up only.

### 25.3 Built (2026-12-26)
Findings 1, 2, 4, 5 and 7 are fixed in code. Finding 3 is fixed by waiting for the session in `App.OnExit` (20 s limit; the start-up recovery stays as the fallback). Finding 6 is reduced: GitHub now opens the app, the device tests remain. The undo order comes from `SessionUndo` (newest first), which has tests; `GameSession` itself has none, because it needs Windows. Dips are found in every session, but every process is read only while extra-detail logging is on, to keep the handheld cool.

### 25.4 Not planned
A new project or second engine, a restyle, PresentMon, a hard heat cap (RyzenAdj crashes on the user's chip), or any claim about FPS or temperature gains before a device test.

## 26. Water cooling help for the OneXFly Apex (requested 2026-12-29)

A window opened from the Hardware page: PC checks, yes/no questions, findings, setup steps, care and a support report.
Decision logic: `Core/Diagnostics/WaterCooling.cs`. Reads: `Windows/Diagnostics/WaterCoolingProbe.cs`.

- Read-only. It opens no Bluetooth connection: OneXConsole owns the cooler. Fixes are buttons that open OneXConsole or Windows Bluetooth settings.
- Sources: OneXPlayer's Drivers and FAQs page (charger into Frost Bay then DC-to-DC cable, no external battery, Bluetooth on without manual pairing; written for X2 Mini Pro and Super X). The Apex manual has no water cooling section.
- From OneXConsole 0.10.4 on an Apex: cooling shows only when the board version contains `onec1`; a flow drop over 50% counts as a pulled tube.
- From community projects (not OneXPlayer): the cooler is BLE `CoolingSystem_ONEC1`, service `FFE0`; the pump can stop when an app stays connected and only reads (`Kuznecoff/onexFrostBay`, Super X).
- Not built: controlling the pump or reading flow and water temperature from the launcher. Needs Luke's decision and an on-device test.
- Maintenance lines are general water cooling care; no maker schedule was found.

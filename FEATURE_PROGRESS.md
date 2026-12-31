# Feature progress

Checkpoint across sessions. Base checks `B` apply to every item:
- **B1** `dotnet build FitzLauncher.slnx` → 0 errors
- **B2** `dotnet test tests/FitzLauncher.Core.Tests` → 0 failed
- **B3** CI `build.yml` green on `main`, release `v0.3.N` published

UI is WPF only (no WinUI). The app manifest is `requireAdministrator`.

Finished work, old decisions and the Auto TDP history are in `FEATURE_PROGRESS.archive.md` (sections 0 to 24). Search it; do not read it whole.

## Waiting for a device test
- [ ] **E3 Hub UI** (7A, 7B) PARTLY DONE: Emulation tab with console list, game tiles, Emulators tab, game panel, add game folder + rescan, ROM names cleaned, artwork through the existing SteamGridDB path. Missing: virtualised grid, responsive columns, pad-specific focus rules, collapsing drawer. Original scope:: platform drawer, virtualised poster grid, pad/keyboard navigation, add ROM folders per platform. Verify: B1; on device, grid scrolls smoothly with 500 placeholder tiles and the pad reaches every control (§4)
- [ ] **E5 Artwork + collections** (2A, 2E): SteamGridDB, disk cache with TTL, thumbnails, collections. Verify: `--filter ArtCacheTests`; on device, posters appear without blocking scroll (§4)
- [ ] **T4** (built 2026-11-13, reviewer findings fixed; awaiting device test) `Windows/Telemetry` applier over existing classes + `closed-loop-restore.json` + `RecoverIfNeeded`. Verify: B1; on Windows, kill Fitz mid-session, restart, priorities and caps are back (§6)
- [ ] **T5** (built 2026-11-13: Telemetry page, nav item, mode switch, per-game override, log, Revert; reviewer findings fixed; awaiting device test) App: Telemetry page and nav item, mode switch (Off / Watch only / On), log. Verify: B1; reviewer subagent reports no findings; page switch is instant (§6)
- [ ] **T6** Device test: Watch only first, read the log, then On. Verify: log shows each rule firing and releasing once, no toggle loops (§6)
- [ ] **U6** Device test on a non-anti-cheat game. Verify: FPS and 1% low change shown; kill Fitz mid-toggle, restart, files restored (§7)
- [ ] **N6** Device test on an RX 9000/7000 and a handheld: FPS and 1% low via the Manual A/B test, Revert leaves the folder as before. Verify: on Windows (§7)
- [ ] P6 Device test of the whole suite (Windows, admin): timer, shader refusal, OptiScaler toggle on/off, Defender restore, Telemetry Watch only then On (§8)
- [ ] B7 Device test (Windows, admin): scanner finds apps, direct launch, Lossless Scaling keys, 2x, restore. Release is built but not yet run on a real PC (§9)
- [ ] Device test (Windows): live notes appear, card fills after a session, thresholds feel right on a handheld. (§11)
- [ ] Device test (Windows, admin): export file content and redaction, trace toggle, Equalizer APO folder/registry key and Include behaviour, restore after crash, pacing card (§12)
- [ ] Device test (Windows): fonts actually load (Inter/Outfit Medium and SemiBold faces carry typographic family names; check WPF picks them), Bento readings pause on Play and on Alt+Tab, profile chips match the Cooling / Auto TDP chips below, 980×600 layout of the four tiles, Low-impact mode stops reads (check CPU in Task Manager). (§13)
- [ ] Device test (Windows, admin): pause/resume of a listed app and a reused PID, `IGNORE_TIMER_RESOLUTION` value 0x4 and its effect (`pwrtest /timer`), per-game Sound selector and Equalizer APO restore (§14)
- [ ] Device test (Windows): a Steam game lists its overlay, an anti-cheat game says protected, RTSS block warning after blocking RTSSHooks64.dll in ZeroHook, ZeroHook download digest and admin prompt (§16)
- [ ] Device test (Windows, Ryzen APU): `--set-coall` accepted, value read back, crash back-off of a per-game value (§17)
- [ ] Device test of LAA and `OverlayTestMode=5` on a real 32-bit game. (§19)
- [ ] Device test: `THM LIMIT CORE` row name, whether 88 C stops the stalls, event IDs. Cause of the graphical glitches is unproven. (§21)
- [ ] Device test: Big Picture carousel scrolling and centring, DXVK download. (§22)
- [ ] Device test: in-app update under a user name with accented letters. (§23)
- [ ] Device test: sleep action, DualShock/DualSense detection, OptiScaler download. (§23)
- [ ] Game Mode by hand (Home and Settings button, PR 51). Not yet confirmed on device: turn on, play a Fitz game, close Fitz; services, power plan and priorities come back.

## Other open items
- [ ] Nexus SSO login (needs an application slug from Nexus support; personal API key used meanwhile) (§2)
- [ ] Fluent layout contracts per `.claude/rules/windows-ui.md` (4 px spacing grid, 32 px minimum touch targets, `AutomationProperties.Name` on icon buttons). Verify: B1; `grep -rn 'Background="#' src/FitzLauncher.App/Views` → only preview mock-ups; Accessibility Insights FastPass shows 0 failures (§3)
- [ ] Process elevation controls: run the app as `asInvoker` with an elevated helper for RyzenAdj/powercfg/HidHide, and launch games un-elevated by default. Verify: B1; `app.manifest` level = `asInvoker`; power, cooling and controller features still work (session log has no "needs admin" lines) (§3)
- [ ] Dark/light theme tokens: `Theme.Light.xaml` with the same keys, a switch in Settings, follows the Windows app theme. Verify: B1; a script diffs the `x:Key` sets of both dictionaries → identical; toggling the theme needs no restart (§3)
- [ ] Debounce all slider-bound saves (Settings page binds POCO `S.*` directly). Verify: B1; dragging a slider writes `settings.json` ≤ 1× per 400 ms (watch with ProcMon) (§3)
- [ ] **E10 Polish** (7D, 7C): game detail drawer, Settings → Emulation page, light theme tokens. Verify: B1; every action reachable by pad; XAML key sets of both themes match (§4)
- [ ] **T3** (plumbing done 2026-11-13: `EtwFpsTracker.SetFrameListener(timestampMs, frameMs)`, frame time only, builds; not yet wired to `RollingFrameStats` or checked against RTSS; busy metrics still open) `Windows/EtwFpsTracker` feeds per-frame records; VERIFY ETW event IDs, then CPU/GPU busy. Verify: B1; on Windows, the frame-time log matches the RTSS counter within 3 % (§6)
- [ ] Later: tests for Windows/App logic (move decisions out of `GameSession` and `MainViewModel` into Core), share one `HttpClient`. Skipped: `ConfigureAwait(false)` in Core. (§15)

## 25. Whole-app audit (2026-12-26; spec `SPEC.md` §25; **vote recorded: 1A · 2A · 3A · 4A · 5A**)
- [x] Audit; `CLAUDE.md` cut from 9,989 to 1,544 bytes with its feature sections moved word for word into `.claude/rules/`; token-saving skills reviewed (`.claude/skills/SOURCES.md`).
- [x] 1A undo: `Core/Sessions/SessionUndo`; `GameSession.RunAsync` runs it in a `finally`; `App.OnExit` waits up to 20 s for it. Verify: `--filter SessionEndTests`
- [x] 2A export: the whole last session, every restore record, and the newest session, stutter, analysis, dip and Auto TDP files (`LogExtract`, `DiagnosticSnapshot`).
- [x] 3A timeline: `SessionDips`, `DipTimeline` on the game page. Without "extra detail" logging it names only the background app the limiter or resource guard already watches.
- [x] 4A page pictures: `--page-pictures <folder>` and a step in `build.yml`; a failed start stops the release.
- [x] 5A names for 10 icon buttons; sections 0 to 24 moved to `FEATURE_PROGRESS.archive.md`.
- [ ] Device test: a game that fails to launch puts CPU boost and AMD settings back; closing Fitz mid-game with an undervolt does not report a crash next time; the dip timeline fills after a session.

## 26. Library shortcuts and 44 px targets (2026-12-30)
- [x] "Surprise me" picks a random game from those shown; search also matches tags (`#tag` for tags only); Ctrl+5/6/7 open Home, Mods, Storage. Core logic tested.
- [x] Buttons, filter chips, text boxes and sliders are at least 44 high.
- [ ] Not seen on Windows: check the new sizes on the handheld.

## 27. Store folders, play history export, launch shortcuts (2026-12-30)
- [x] "Find Steam, Epic and GOG" adds their game folders in the scan window (read-only).
- [x] Play history exports to CSV; `--play "Name"` starts a game, with a button that copies the command.
- [x] Session history is parsed again only when the file changes. Unused `using` lines removed.
- [x] Margins and padding moved to the 4/8 grid; remaining 32 px buttons and drop-downs raised to 44.
- [ ] Not seen on Windows: layout, store detection, shortcut launch.

## 28. Online settings guides (2026-12-31; spec `SPEC.md` §26)

- Done: SaveMyFrames guide shown as a suggestion on the game page. Core tests only; not tried on Windows.
- Open: apply settings to game files with backup and undo.

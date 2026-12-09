---
paths: ["**/FitzLauncher.Windows/GameModeController.cs", "**/FitzLauncher.Windows/ResourceGuard.cs", "**/FitzLauncher.Windows/SleepSupport.cs", "**/FitzLauncher.Windows/Native.cs", "**/FitzLauncher.Windows/Optimization/**/*.cs", "**/FitzLauncher.Windows/Audio/**/*.cs"]
---

# Kernel-level rules (SPEC §19). Extends `win32-api.md`; do not repeat it.

Status key: **[V]** checked against Microsoft Learn on 2026-11-28 · **[U]** unverified, needs a device test or a vendor header before code.

1. **Reuse the owner.** Freezing is `GameModeController.SuspendProcesses` plus `ResourceGuard`/`SleepSupport`; timer is `NtSetTimerResolution(5000)` in `GameModeController`; Equalizer APO is `EqualizerApoApplier`. A new file for the same job is a second path, which CLAUDE.md forbids.
2. **`NtSuspendProcess` / `NtResumeProcess`** (`ntdll`, undocumented, already in `Native.cs`) **[U]**. Rules:
   - Open with `PROCESS_SUSPEND_RESUME` only; record every PID and image name in the restore record **before** suspending.
   - Resume at session end, on game crash, and at start-up recovery. A PID that now has a different image name is not resumed.
   - Never suspend: the game and its children, anti-cheat, audio engine, shell, drivers, security software, anything with a window the user has in front.
   - Browsers and Discord are suspended only if the user lists them; a suspended Discord drops voice chat and a suspended browser stops downloads.
3. **Timer resolution.**
   - **[V]** Since Windows 10 2004, `timeBeginPeriod` is per process; only processes that call it get the finer timer. Windows 11 may ignore the request of a minimised or occluded window-owning process.
   - **[V]** The supported lever for another process is `SetProcessInformation(ProcessPowerThrottling)` with `PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION` in `ControlMask` and `0` in `StateMask`: the system then honours the timer request that process already made. Needs `PROCESS_SET_INFORMATION`. Restore by putting the previous state back.
   - Never call `timeBeginPeriod` "inside the game process": that is injection. Fitz's own request helps Fitz only.
4. **GPU settings.** HAGS is read from `HKLM\...\GraphicsDrivers\HwSchMode` and set through the existing advisor `RegistrySetAction` (reboot needed). AMD goes through `AmdFeatures` (ADLX). **[U]** NVIDIA Resizable BAR driver-profile keys and any ADLX Smart Access Memory interface: confirm in the vendor's published header first; until then read-only status, no write. Resizable BAR itself is a firmware setting; Fitz cannot turn it on.
5. **Audio.** Equalizer APO only through Fitz's own include file (`booster-engine.md` §1). Windows spatial sound or Peace GUI configs: not touched until a stage names the exact file or API.
6. **Every call:** specific `when` exception filters, no throw out of a background thread, `WaitForExit` timeout on any child process, tests in `Core` for the decision logic first (proof-first: failing xUnit test, then the fix).
7. **Port I/O drivers (SPEC §22).** WinRing0 and InpOut32 are not bundled or downloaded: WinRing0 has a published privilege-escalation CVE (CVE-2020-14979) and is flagged by security tools; HVCI likely blocks it **[U]**. A driver is used only as the vote in SPEC §22.1 allows, opened lazily, never at start-up, and closed on dispose. Every `[DllImport]` for it sits in `EcFanController.cs` with the source of its signature in a comment.

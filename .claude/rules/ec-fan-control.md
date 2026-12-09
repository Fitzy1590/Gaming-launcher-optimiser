---
paths: ["**/FanCurve*.cs", "**/FanDevices.cs", "**/EcFanController.cs", "**/FanSession.cs", "**/FanWatchdog.cs", "**/FanCurveEditor*", "**/Models/Game.cs", "**/GameSession.cs", "**/*Fan*Tests.cs"]
---

# EC fan control rules (SPEC §22). Extends `win32-kernel.md` and `win32-api.md`; do not repeat them.

Status key: **[V]** seen in this repository's code · **[U]** unverified, needs a device test or a vendor document before code depends on it.

1. **Gate every write.** No port write unless the DMI vendor/product matches a `FanDevices` entry with `Verified = true` and a supported driver is open. Otherwise read-only, with a plain reason on the card.
2. **Register values are data.** Ports, mode/duty registers and the duty range live in `FanDevices`, one entry per model, each with its source in a comment. `0x4E`/`0x4F`, `0x44A`, `0x44B` and 0-255 are **[U]**. Never hard-code them in Windows code.
3. **Restore record first.** Write `fan-restore.json` (device, previous mode) before the first EC write; delete it only after the mode is back to BIOS. `RecoverIfNeeded` at start-up **[pattern V: `CoolingController`]**.
4. **Hand back to BIOS** on: game exit (before the power limit is restored), Fitz exit, any EC read-back mismatch, any driver error, temperature missing or frozen for 3 s. Log the reason.
5. **Trip is full speed, not BIOS.** Smoothed `Tctl` ≥ 85 °C or raw ≥ 90 °C → 100 % duty until below 80 °C.
6. **Curve maths in Core** (`FanCurve`): clamp nodes, monotonic duty, interpolation, EMA, hysteresis 3-5 °C, floor, trip, percent-to-register. Tests first in `FanCurveTests`.
7. **One sensor path.** Temperature from `TemperatureMonitor` **[V]**. Do not turn on LHM motherboard/Super I/O probing: it is a known cause of hangs on the handheld **[V comment in `TemperatureMonitor.cs`]**.
8. **Serialise EC access.** One owner object, one lock; never touch the EC from two threads, and release the driver on dispose.
9. **No vendor app fights.** Detect OneXConsole running; in Override mode say Fitz has the fan; otherwise leave the fan alone.
10. **Not here.** No bundled or downloaded drivers (unless the vote says D3), no Ally/Legion Go/GPD writes in stage A, no `Services` folders.

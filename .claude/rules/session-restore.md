---
paths: ["**/GameSession.cs", "**/CoolingController.cs", "**/AmdFeatures.cs", "**/RyzenAdjClient.cs", "**/App.xaml.cs"]
---

# Putting everything back (SPEC §25)

Status key: **[V]** seen in this repository's code on 2026-12-26 · **[U]** needs a run on Windows.

1. `GameSession.RunAsync` changes settings in order and undoes them in one wrap-up block after the monitor loop. That block is not in a `finally` **[V]**, so an exception or cancel before the loop skips it.
2. The `catch` around `GameLauncher.Start` undoes the resource guard, Lossless Scaling and Game Mode, but not CPU boost (`CoolingController`) or AMD driver settings (`AmdFeatures`) **[V]**.
3. `App.OnExit` undoes the freezer, screen-on requests, CPU boost and Game Mode, but not the power limit, heat cap, undervolt or AMD settings **[V]**. The session's own wrap-up runs in the background at that moment and may not finish before the process ends **[U]**.
4. A left-over `undervolt-active` file is read as a crash at the next start and lowers the saved undervolt **[V]**. Deliberate close must clear it.
5. Anything new that a session changes needs all four: a restore record first, undo at session end, undo when launch fails, undo at start-up.
6. Restore in the reverse order of applying: CPU boost before the power plan goes back.

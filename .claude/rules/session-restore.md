---
paths: ["**/GameSession.cs", "**/SessionUndo.cs", "**/CoolingController.cs", "**/AmdFeatures.cs", "**/RyzenAdjClient.cs", "**/App.xaml.cs"]
---

# Putting everything back (SPEC §25)

1. Anything a session changes writes a restore record first and calls `undo.Add(name, step)` in `GameSession.RunSessionAsync`, before the change where the record makes the step harmless, otherwise straight after it succeeds. Do not add restore code to the wrap-up or to a `catch`.
2. `SessionUndo` runs steps newest first, exactly once. A step that throws is logged and the rest still run. So order of applying decides order of undoing: CPU boost must be added after Game Mode, and the telemetry tuner after the FPS cap.
3. `RunAsync` runs the undo in a `finally`; the normal path runs it before the reports are written. `App.OnExit` waits for the session through `MainViewModel.EndSessionForExit`. Steps must not call the UI thread synchronously, or closing would hang for 20 s.
4. A left-over `undervolt-active` file is read as a crash at the next start and lowers the saved undervolt. Only a freeze or power loss may leave it.
5. Every record also needs a start-up recovery in `App.OnStartup`.

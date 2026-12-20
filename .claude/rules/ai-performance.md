---
paths: ["**/Core/Ai/**/*.cs", "**/Windows/Ai/**/*.cs"]
---

# AI performance engines (SPEC §23)

1. **Rules before models.** Start with a transparent rule/statistical predictor in Core over the frame-time history (rolling p99, spike precursors) and log its predictions next to what happened ("shadow mode"). ONNX Runtime is added only after a device log shows the simple predictor leaves measurable error on the table. Reason: a native ONNX package adds tens of MB and a new update path, and there is no training data in the repo.
2. **Claim only what is measured.** "Predict a spike 500 ms ahead" is a hypothesis. Report precision and recall from shadow mode before any action is wired to it. Actions allowed from a prediction: the same reversible ones the closed loop already has.
3. **Dynamic TDP and undervolt tuning** stays in `AutoTdp` and `UndervoltLadder`. A learning layer may only choose among their existing steps, never write a value outside their clamps.
4. **Shader pre-warm.** **[U]** GPU driver caches are built by the driver when the game runs; there is no verified way to fill another game's cache from outside. Allowed: `ShaderCacheTool` housekeeping, and an advice note to use the store's own pre-caching (Steam shader pre-caching). Nothing that launches or hooks the game.
5. **Anomaly detector.** Background processes are held back only through `ResourceGuard` and `GameModeController.SuspendProcesses` (restore record, never-list, resume on exit). No new suspend path.
6. **Privacy and size.** Models and logs stay on disk locally. No telemetry upload. Any model file is downloaded from the project's own GitHub Releases with a SHA-256 check, never bundled in git.
7. **Tests first:** input tensor shape/order, feature windowing, missing-sample handling, determinism for a fixed log.

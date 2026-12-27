---
paths: ["**/*.cs", "**/*.xaml", "**/*.csproj"]
---

# Code conventions

- **Naming:** PascalCase for types and members, `_camelCase` for private fields, `Async` suffix on awaitable methods. File-scoped namespaces. Nullable is on, so no `!` without a reason.
- **Where logic goes:** decision logic (caps, ladders, parsers, formatters, advisors) lives in Core with a test. Windows/App code only gathers inputs and applies results.
- **MVVM:**
  - Use `[ObservableProperty]`/`[RelayCommand]`; no logic in code-behind beyond view plumbing.
  - Settings bind through VM properties that save. Debounce saves fed by sliders.
- **async/await:**
  - Never block the UI thread: wrap process/registry/disk/network work in `Task.Run`.
  - Pass `CancellationToken` through and use `ConfigureAwait(false)` in Windows/Core.
  - Only event handlers may be `async void`. Marshal back with `Dispatcher.BeginInvoke`.
- **Process isolation:**
  - Run external tools (powercfg, RyzenAdj, HidHideCLI) via `ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true }` with a `WaitForExit` timeout.
  - Never inject into game processes.
  - Skip anti-cheat games for DLL swaps.
- **Revertible by default:**
  - Every change to a game, the OS or the hardware writes a restore record first (`*-restore.json`, `AppliedChange`) and has a `RecoverIfNeeded` at start-up.
  - Power limits, overlays and caps are put back when the session ends.
- **Exceptions:** catch specific types (`IOException`, `Win32Exception`, …) with `when` filters. Background threads never throw out.
- **User-facing text:** plain English, UK spelling, no jargon without an explanation.

## Native interop and generated files
- **Native interop** (`Native.cs` and `[DllImport]` declarations in `FitzLauncher.Windows`):
  - Don't change signatures, struct layouts or constants unless the task requires it.
  - Check against the Win32 docs and note the source in a comment.
  - Add new P/Invoke next to the feature that uses it.
- Never edit generated files: `obj/`, `bin/`, `*.g.cs`, `*.g.i.cs`, CommunityToolkit source-generator output.

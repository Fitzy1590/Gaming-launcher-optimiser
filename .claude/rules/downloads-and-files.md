---
paths: ["**/Services/*Service.cs", "**/Services/Mods/**/*.cs", "**/Core/Saves/**/*.cs", "**/Core/Mods/**/*.cs", "**/Core/Updates/**/*.cs"]
---

# Downloads and file writes (SPEC §24)

1. **Check before unpacking.** A GitHub release asset (DXVK, OptiScaler, AMD NR, ZeroHook, updates) is verified against its `digest` (`ReleaseInfo.ParseSha256`) before anything is extracted or run. No digest or a mismatch means nothing is installed.
2. **Archive paths.** Resolve with `Path.GetFullPath`, then require the root **plus a directory separator** as prefix. A bare `StartsWith(root)` lets `Saves-old` pass for `Saves`.
3. **Indexes from a file** (manifest, archive entry) are range-checked at both ends.
4. **Background work** started from a ViewModel is an `async Task` with its own `catch`; no `ContinueWith` that reads `.Result` on the UI thread.
5. **Native `BOOLEAN`** (power, HID) is one byte: mark parameters and results `UnmanagedType.U1`. `BOOL` is the default.

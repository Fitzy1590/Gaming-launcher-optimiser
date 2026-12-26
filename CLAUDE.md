# Fitz Launcher

WPF game launcher and optimiser for Windows handhelds and PCs (.NET 10). WPF does not run on Linux; it does compile there.

```bash
dotnet build FitzLauncher.slnx -v q -nologo 2>&1 | tail -30
dotnet test tests/FitzLauncher.Core.Tests -v q -nologo 2>&1 | tail -30   # add --filter <ClassName>
```

- **Map:** `ARCHITECTURE.md` (projects, session flow, which class owns each setting). Votes and contracts: `SPEC.md`. Progress: `FEATURE_PROGRESS.md`. Both are long: grep for the `## <n>.` heading and read that section only.
- **Rules** in `.claude/rules/` load by file path. When planning without opening code, read the matching one first.

## Always

1. Read the target file and the class that owns the setting before editing. State what you could not verify.
2. Minimal diffs. No unasked abstractions, no new top-level project, no second path to the same setting.
3. Decision logic goes in Core with a test; Windows/App code gathers inputs and applies results.
4. Every change to a game, Windows or the hardware writes a restore record first and is undone at session end and at start-up.
5. Never inject into or hook games. Skip anti-cheat games for file swaps.
6. Never read or commit secrets, `.env`, keys, ROMs or BIOS files. Download only from the publisher or its GitHub Releases, never repack sites.
7. User-facing text is plain UK English.
8. Commit as `Fitzy1590 <199849801+Fitzy1590@users.noreply.github.com>`. Work on a branch with a draft PR. Merging to `main` publishes a release, so do it only when Luke says yes.

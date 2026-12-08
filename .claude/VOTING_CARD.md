# Fitz Launcher overlay hook check and ZeroHook companion: vote (SPEC.md §20)

Research: ZeroHook (GPL-3.0) blocks overlay DLLs with Deny permissions and keeps them blocked through scheduled tasks. It conflicts with RTSS (Fitz loads `RTSSHooks64.dll` itself), Steam Input and Fitz-owned settings. Copying it would make Fitz GPL.

## Vote 1: scope
- [x] **A (recommended):** read-only hook check, overlay report with never-block rules, optional ZeroHook companion (official Releases, launch button, warning). No blocking in Fitz.
- [ ] **B:** hook check and report only. No ZeroHook download.
- [ ] **C:** integrate ZeroHook and write RTSS/Steam/controller entries into its `exclusions.json` (not recommended: unverified IDs, fragile)

## Vote 2: per-session overlay deny in Fitz
- [x] **D1 (recommended):** later, after the hook check is tested on a device
- [ ] **D2:** build now (highest risk: anti-cheat, Steam Input, launcher updates)
- [ ] **D3:** never

## Vote 3: where it shows
- [x] **L1 (recommended):** Settings → Game Mode card plus a line in the session report
- [ ] **L2:** also an "Overlays" row on each game page

Reply with e.g. "A, D1, L1".

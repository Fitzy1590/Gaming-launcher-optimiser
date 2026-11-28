# Fitz Launcher Gold Standard upgrade: vote (SPEC.md §19)

Audit first: freezer, 0.5 ms timer, HAGS, ADLX and Equalizer APO are already built. Rejected: timer "inside the game" (injection), PresentMon (voted out, ETW used), new `Services/*.cs` files (reuse the owners). Unverified, so read-only or off: NVIDIA ReBAR keys, ADLX Smart Access Memory, Peace/spatial audio.

1. Scope:
   - [x] **A (recommended)** per-game freeze list + resume check, Windows 11 timer opt-out for the game, read-only HAGS/ReBAR status, per-game Equalizer APO profile, `dotnet test` Stop hook, Haiku subagents
   - [ ] **B** standard priority shift only (no new code)

Vote recorded 2026-11-28: A. Not built or run on Windows (no .NET SDK in the Phase 1 session).

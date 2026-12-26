# Third-party skills

Copied unchanged on 2026-12-25 unless the table says otherwise, all MIT (licence file in each folder). Read in full before adding.

| Skill | Source | Commit |
|---|---|---|
| dotnet-pinvoke, analyzing-dotnet-performance | github.com/dotnet/skills | 33c0c74 |
| mvvm-toolkit, csharp-async, csharp-xunit, security-review | github.com/github/awesome-copilot | 72b50b3 |
| wpf-performance (topic files; SKILL.md written here) | github.com/christian289/dotnet-with-claudecode | 0ac6c06 |
| diagnosing-bugs, tdd, codebase-design (added 2026-12-26) | github.com/mattpocock/skills | 688f28b |

This repository's `CLAUDE.md` and `.claude/rules/` win over these. In particular: keep existing P/Invoke signatures unless a fix needs the change, and read WinUI examples as their WPF equivalents.

`diagnosing-bugs` includes one shell template, `scripts/hitl-loop.template.sh`, which only prints prompts and reads answers. Project instructions win where `tdd` says to confirm test seams first.

Reviewed and left out (2026-12-26): vercel-labs/agent-skills (React, React Native and Vercel deployment), vercel-labs/skills (installs other third-party skills), vercel-labs/agent-browser (web and Electron automation, not WPF), anthropics/skills (documents, art and web front ends).

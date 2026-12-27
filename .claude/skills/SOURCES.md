# Third-party skills

Copied unchanged on 2026-12-25 unless the table says otherwise, all MIT except token-hygiene, which is Apache-2.0 (licence file in each folder). Read in full before adding.

| Skill | Source | Commit |
|---|---|---|
| dotnet-pinvoke, analyzing-dotnet-performance | github.com/dotnet/skills | 33c0c74 |
| mvvm-toolkit, csharp-async, csharp-xunit, security-review | github.com/github/awesome-copilot | 72b50b3 |
| wpf-performance (topic files; SKILL.md written here) | github.com/christian289/dotnet-with-claudecode | 0ac6c06 |
| diagnosing-bugs, tdd, codebase-design (added 2026-12-26) | github.com/mattpocock/skills | 688f28b |
| token-hygiene (added 2026-12-26) | github.com/leogallego/claude-skills-tokens | f1cb4d0 |

This repository's `CLAUDE.md` and `.claude/rules/` win over these. In particular: keep existing P/Invoke signatures unless a fix needs the change, and read WinUI examples as their WPF equivalents.

`diagnosing-bugs` includes one shell template, `scripts/hitl-loop.template.sh`, which only prints prompts and reads answers. Project instructions win where `tdd` says to confirm test seams first.

Reviewed and left out (2026-12-26): vercel-labs/agent-skills (React, React Native and Vercel deployment), vercel-labs/skills (installs other third-party skills), vercel-labs/agent-browser (web and Electron automation, not WPF), anthropics/skills (documents, art and web front ends).

Token-saving skills reviewed 2026-12-26. Kept: `token-hygiene` (a read-only check, run on request). Its token counts are estimates. Left out:

| Source | Why |
|---|---|
| BKproduct/claude-code-skills (e417c13) | Marked "Proprietary", so not copied. Its advice (short `CLAUDE.md`, narrow command output, compact early) is already followed here. |
| valorisa/Claude-Skills `rescue-tokens` (698e8ed) | Tells Claude to act without confirmation, switch models and refuse requests. No measurement backs a 90% saving in the skill file. |
| KINGSTAR-OMEGA/claude-token-optimizer (b197b0e) | Replies in JSON only, runs Flutter checks, and stops for approval on every larger task. Conflicts with the plain-English and keep-going rules. |
| HermeticOrmus/token-optimization-skills (afe3156) | Two settings, not a skill. `CLAUDE_AUTOCOMPACT_PCT_OVERRIDE` is set to 70 in `settings.json`; Claude Code's docs say it applies only in sessions that compact before the model's limit. `MAX_THINKING_TOKENS` is not set: the docs say it applies only to models without adaptive reasoning. |
| systematic-debugging, verification-before-completion, receiving-code-review (Superpowers, added 2026-12-27) | github.com/obra/superpowers | 522986d |
| context7-mcp (added 2026-12-27) | github.com/upstash/context7 | 3925157 |

Superpowers: only these three were copied. Left out: its session-start hook, the skills that run subagents, worktrees or a local web server, and `find-polluter.sh` and the TypeScript example (both npm-specific, so links to them do not resolve).

Context7 is also registered as an MCP server in `.mcp.json` (no API key). Claude Code asks before first use. Lookup queries go to Upstash, so never put secrets or private code in them.

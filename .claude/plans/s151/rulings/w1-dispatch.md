# S151 W1 — the Orchestrator's rulings at dispatch (2026-12-21)

On the questions in `.claude/plans/s151/W1-briefs-report.md`. Each brief carries this block under its title; where a
brief offers alternatives, the ruling below selects one and the other is void.

- **Q-1 — Klaus' guarantee names `demo_styx1_0304`: ruled (B), the lean.** The cast file is the single source of who the
  panel's people are, and the panel relies on Klaus by id. At seed 42 the person is the same as today's "lowest-numbered
  non-manager report of `demo_styx1_0025`" pick (PRE-1), so no seed-42 output changes. The existing tests that run the
  generator at full scale all use seed 42, and PIN-1's worlds are smoke scale (`PinnedWorlds.cs:17`), where the
  curation is off (`ScaleConfig.cs:122` sets it for full scale only), so no pin moves. At a seed where Klaus is not an
  active non-manager report of Marianne, his guarantee now skips with a named line instead of picking another person
  (PC-17); at seed 43 all three skip (PRE-1). **The (A) box in TASK-15113 and TASK-15113-T is void.**
- **Q-2 — `tools/StatsTid.DemoSeed/Generation/ScaleConfig.cs:64-74`: a comment-only edit is authorized for
  TASK-15113,** so the comment says what is true after the change (PAT-032). No code line in that file changes.
- **Q-3 — reports:** write to the main checkout's `C:/Users/b200895/source/repos/StatsTid/.claude/plans/s151/reports/`
  as the brief says; if that write is refused, write to
  `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/reports/` and say so in the final message.
- **Q-4 — the build lock** is the directory `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/build.lock`
  with the waiting form the brief gives: confirmed.
- **The junction (every `ux` worktree):** if your worktree has no `frontend/node_modules`, create it yourself as a
  junction to the main checkout's, from your worktree root:
  `cmd //c mklink /J frontend\\node_modules C:\\Users\\b200895\\source\\repos\\StatsTid\\frontend\\node_modules`
  (Git Bash). Never `npm install` or `npm ci` in a worktree; never edit `node_modules`. Say in your report that you
  made it.
- **The drafter's three proposals are accepted:** TASK-15113-T proves its red in two commits; the leader page checks year
  and month each on its own, as the month grid does; "Log ud" also locks the row-preference actions.

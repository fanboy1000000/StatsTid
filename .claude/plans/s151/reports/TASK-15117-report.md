# TASK-15117 report (ux, Sonnet 5.5) — commit 8e06a89e on branch worktree-agent-a13a8cfbefa528364
Block A: worktree started at 172e1881 (older than local master e1358876); fast-forwarded to e1358876. node_modules junction made.
Done: items 1-4. Files: SkemaPage.tsx (approve branch of formatActionError; `hung.length === 0 &&` guard before the approval's report), Header.tsx comment, Header.logoutHung.test.tsx (+3 cases, alias removed), pageSaves.test.ts (+1 case).
Gates: tsc --noEmit clean; lint clean; typecheck:e2e clean; build ok; vitest 131 files / 1726 tests passed (baseline unknown; +4 new).
Mutation REDs (VITEST_FS_MODULE_CACHE=false, in-place edit then restore):
 M1 `if (hung.length > 0) reportUnanswered(hung[0])` -> `reportUnanswered(hung[0] ?? null)`: item-1 case RED (1 failed).
 M2 remove the `uncertain` line in the approve branch: item-2 case RED.
 M3 remove `hung.length === 0 &&`: item-3 case RED.
 M4 pageSaves.ts fallback `kinds: []` always: item-4 case RED. (pageSaves.ts restored, untouched in the commit.)
Brief contradictions: none on line numbers. Item 3 scenario: the brief's "a save hung and an approval hung" cannot be built with a second grid save (an approval holds the grid out of reach, and an approval pressed behind a hung save ends as 'failed' at the same deadline, not unanswered). The case uses the order: save hung -> first "Log ud" times out -> "Bliv på siden" -> "Godkend måned" (sent, never answered) -> "Log ud" again; both are then unanswered at 15 s. A first draft passed under M3 (not red) and was discarded.
Observation: the "Kunne ikke gemme" text also appears in the dropped-saves notice (reportActionError moves a days-carrying save warning there), so item 3's pin asserts the absence of the approval's "uvist" alert and the presence of the save text.
Not built: no change to api.ts/useSkema.ts/pageSaves.ts; no e2e; no Codex (per brief).
Shortcuts taken: none. Found, not fixed: none.

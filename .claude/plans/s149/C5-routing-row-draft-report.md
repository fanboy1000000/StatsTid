# S149 C-5 — report on the routing-row draft

*By `planner` (Opus 5.5), 2026-11-30. The brief asked for this at `.claude/reviews/S149-C5-routing-row-draft-report.md`.
That path is outside the planner's declared write scope (`.claude/refinements/**`, `.claude/plans/**`), so it is here.
Move it if the archive needs it under `.claude/reviews/`.*

## What I did

- Read the register's counting rules (`docs/operations/model-routing-register.md:23-115`), the S148 row (`:129`) and
  its draft (`.claude/plans/s148/C5-routing-row-draft.md`) for shape.
- Streamed the session transcript `a53199d4` and all 62 subagent transcripts written after the window opened, with node
  scripts in the scratchpad (`…\scratchpad\c5-row\`: `agents.js`, `session.js`, `match.js`, `queued.js`, `hooks.js`,
  `results.js`, `sendmsg.js`, `versions.js`). No transcript was loaded whole.
- Confirmed the three older sessions (`af6dbb52`, `0175149f`, `389c418e`) were last written before the window, and no
  subagent file under them is newer.
- Reconciled log lines 1286–1347 against the transcripts and the seat's own Agent calls.
- Counted the S149 review artifacts in `.claude/reviews/` (171 files), took M1, M2, M4, M5 and M6 from the sprint log's
  per-task entries, and checked them against the artifacts.
- Took every CI fact from `docs/sprints/SPRINT-149.md`; no GitHub call. No build, test or Docker command.

## Files written

1. `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s149\C5-routing-row-draft.md`: the draft (header, the owner
   paragraph, Part A the row, Part B every number and its command, Part C housekeeping, Part D not reconstructable,
   notes, revision history).
2. `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s149\C5-routing-row-draft-report.md`: this report.

Nothing else was modified.

## The headline numbers

- **"log ALLOW 61 / transcripts 61"**, one to one, checked three ways (log line, the seat's Agent call, the
  transcript's `toolUseId`). 0 `BLOCK`. 0 launches refused because the hook failed. 0 reviewer refusals.
- **Resolved ids:** Fable 5.2 ×23 (`reviewer`), Opus 5.5 ×6, Sonnet 5.5 ×30, Haiku 5.5 ×2; client 2.1.332 throughout;
  every seat message `claude-opus-5-5`.
- **The close:** one `close` line (1347, PASS, `claude-fable-5-2`). The close commit's own call
  (`toolu_01Prc2z9iJzJh8c85fWperz8`) carries no `hook_cancelled` and no `hook_non_blocking_error`. No waiver.
- **Close guard:** about 2,287 shell commands, 0 timeouts, 0 start failures, 8 slow starts on record (max 24.2 s).
- **M1:** internal 14 chains / 23 cycles (1.64); Codex 7 / 12 (1.71); Step 7a one cycle per lens.
  **M2:** internal 3/14/64, Codex 2/6/10. **M4:** 34 (28 by S148's method); followed up 25, left open 9, hidden 0.
  **M5:** 0 overruled; traced-to-block not reconstructable. **M6:** 23 comments / 16 tags, unchanged; 0 false positives.
- **CI:** 8 runs listed by id (7 checkpoint, 1 mutation); the close push's run is the ‹close run› placeholder.
- **Post-close defects:** 0 so far.

## Brief contradictions

1. **The `anchor-sprint` marker.** The brief says it moves to 149. It reads **147**, not 148: S148's C-5 (`d092595f`)
   added the S148 row without moving it (set at `446ec114`, S147's C-5).
2. **"Per-task M4 entries."** TASK-14915's sprint-log entry has no M4 line (`SPRINT-149.md:997-1023`). Two `(unproven)`
   NOTEs are missing from the log's M4 entries: TASK-14913 c3's history-paragraph NOTE and TASK-14915 c1's "exact figure
   of 77". The draft counts both from the artifacts (Part C, item 2).
3. **The report's path** (above).

Everything else the brief stated matched the records.

## Needs a ruling

1. **The seat's judgment.** No `adjudicator` ran. The seat ruled every finding (18 rulings files), including TASK-14903
   R-1 (a second known behaviour change, "final + 2") and TASK-14905 AL-2 (an allow-list entry, "final + 3"). The plan
   sends "a requirement, invariant or ruling question" to the `adjudicator` (`PLAN-s149.md:507-509`). Options: (a)
   within the plan, the row as drafted; (b) a disclosed deviation, as in S141–S143. **Lean:** (b) for R-1, (a) for AL-2.
   The row states the facts without choosing.
2. **M5's reading of "traces to the never-extras column."** Options: (a) count as traced to the block (at least 4);
   (b) count 0; (c) not reconstructable. **Lean:** (c), as drafted, plus a rule for S150 that each M5 line names its
   cause (block, brief or implementer).
3. **M4's method from here on.** **Lean:** 34 (every `(unproven)` mark, as the log's M4 entries count) as the primary
   figure, with S148's heading-only figure (28) kept beside it for comparison with S148's 120.

## What I could not count

- The routing guard's own run time: only the interval from the Agent call to its log line (an upper bound).
- The close guard's run time for runs that printed nothing (about 2,279 of about 2,287).
- M5 traced to the block (above).
- The close push's CI result (run `46421335263`, still running at drafting).

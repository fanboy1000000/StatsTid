# S150 C-5 — report on the routing-row draft

**Drafted by:** `planner` (Opus 5.5), 2026-12-20, after the close. **Wrote:** this report and
`.claude/plans/s150/C5-routing-row-draft.md`. Nothing else was modified: no `docs/**` edit, no commit.

## What I did

- **Counted from the five session transcripts and their 358 subagent transcripts**, each streamed line by line with node
  scripts adapted from S149's C-5 (`C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\c5-row\`).
  The two older session files have no entry in the window.
- **Reconciled three records:** the 359 Agent calls the seat made, the 359 spawn lines in the log (lines 1349–1707),
  and the 358 transcripts. They agree one to one: "log ALLOW 358 / transcripts 358", plus 1 BLOCK. No gap.
- **Explained the BLOCK** (line 1602) from the transcript. It was a `general-purpose` census of CI-M2's mutation set,
  launched with no model. The guard refused it by its generic-agent rule. It was re-issued 19 s later on `sonnet` and
  ran. No launch was refused because the hook failed.
- **Labelled the Opus stand-ins** of R-5a-138: 7 launches (3 `test-qa`, 3 `constraint-validator`, 1 `ux`), 14 resumes,
  every message `claude-opus-5-5`, all finished before Sonnet's reset.
- **Checked the guards:** routing guard 359 runs, 0 timeouts, 0 start failures; close guard about 18,200 runs, 0
  timeouts, 0 start failures, 43 slow starts on record, 1 `hook_cancelled` that was the owner interrupting.
- **Checked the close commit's own Bash call:** no hook record of any kind; the close line 1708 five seconds earlier.
- **Recounted Step 5a from the review files** (both internal naming styles) and confirmed the C-1 census exactly:
  internal 48 / 122, Codex 41 / 104. No chain was missing, so there are no additions.
- **Computed the pooled S148–S150 reading** per M1 cell and the per-part outcome by `ROADMAP.md:880-889`, with M3 the
  one open input.

## Files written

- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\C5-routing-row-draft.md` — the header, the owner paragraph,
  Part A (the row, 7 cells, one line), Part B (every number and its script), Part C (6 housekeeping items), Part D (what
  could not be established), brief contradictions, revision history.
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\C5-routing-row-draft-report.md` — this report.

Scripts and outputs (scratch, not repository files):
`C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\c5-row\` — `agents.js`, `session.js`,
`match.js`, `hooks.js`, `sendmsg.js`, `versions.js`, `owner.js`, `asks.js`, `around.js`, `list.js`, `reviews.js`,
`chains.js`, `finalverdict.js`, and their outputs.

## Brief contradictions

1. **The census did not miss the late chains.** It counts TASK-15074, 15081, 15082, 15093, 15098 and 15100 under stack
   names (T74STACK, T81, T82, T93STACK, T98STACK, T100), and it was launched (2026-12-19T18:29:40Z) after TASK-15082's
   last review (18:25:06Z) and after `55359ec6` (18:26:48Z). A recount from disk agrees. So no additions are shown.
2. **Sonnet's weekly limit was hit on 2026-12-03 (12:41:33Z), not 12-07.** 12-07 is when work resumed and R-5a-138 was
   ruled. The sprint log carries the same date slip (`SPRINT-150.md:5827`; Part C item 1).
3. **The sprint log has no per-task M1/M2/M4/M5/M6 entries.** Only the C-1 summary (`:9700-9705`).
4. **The owner's 2026-12-01 answers included Q2, "Defer"**, as well as Q1 = A and Q3 = A (`SPRINT-150.md:8`, `:268`).

## Open questions for the Orchestrator

- **None needs a ruling.** Part C item 5 (S149's M5 cell) is drafted as a proposal: leave the cell as written and let the
  S150 row carry the correction, as the register does elsewhere (`model-routing-register.md:99-102`).
- **Placeholders for C-5:** ‹close run› (run `50631446374`), ‹M3 at C-5›, ‹owner decision›. The row's trial reading
  already states what each M3 outcome gives: KEEP for the review rule and the build block if the S148–S150 post-close
  total stays at 0 or 1, MIXED if it reaches 2.
- **A choice the row makes that you may want to check:** M4's headline is 245 (the census's method, every mark on a
  non-table line, plus Step 7a's one), with 204 heading-only beside it. O-11 counted "249 lines" outside TASK-15082 by a
  different method; the row cites the census, as S149's C-5 ruled.

## What I could not count

- **M4's followed-up / left-open split per mark:** the per-NOTE lines at each merge were not kept (checklist item 10).
  Hidden = 0 is established.
- **Whether every requirement question went to the `adjudicator`:** I counted its 22 spawns and 20 S150 artifacts, but
  did not read the seat's 149 rulings files to rule out a requirement question settled there.
- **Whether the weekly limit also stopped the Opus seat on 12-03:** its transcript shows the same message one second
  later and then nothing until the owner's "Resume" on 12-07.
- **The guards' own run times:** an upper bound for the routing guard; for the close guard, only the 43 runs that
  printed something.

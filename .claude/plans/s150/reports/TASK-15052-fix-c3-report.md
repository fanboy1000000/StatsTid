*Saved verbatim by the Orchestrator on 2026-12-08, from the `ux` agent's final message (run on Opus, R-5a-138).*

TASK-15052-FIX-C3-REPORT

## In plain words
The page test that checks the day panel's wiring now does what its comment claims. It used to catch the page handing the panel the wrong served row for the day, but not the wrong absence and project cells: neither of its two days depended on them. It now opens two more days whose figure depends on those cells:
- **4 March:** a 3,7 h vacation and no work, so the panel must show −3,7.
- **4 March again, after typing a new vacation value:** the panel must show the typed, unsaved value (−5,4), not the saved one.

Each of the three ways the page could hand over the wrong cells now fails the test: empty cells, the saved cells, or another day's cells. The test name for the panel's "ikke flex" hint now says the hint sits beside the figure. Only test files changed. The gate passed: vitest 1595 / 1595, and tsc, lint, the e2e typecheck and the build all exited 0.

**Commit:** `7259aafb` on `w2d-15052`, on top of `d131aa35`. Not merged or pushed. I did not touch `tests/**`.

## The change (line ranges at `7259aafb`)
- **`frontend/src/pages/__tests__/SkemaPage.test.tsx:561-602`**, the page fact.
  - **Remark rewritten (561-570).** It names the input each opening pins and the mutation that turns it red.
  - **Renamed:**
    - Old: "the day panel shows the grid's difference for its day: 0,0 on a whole-day custom with 3 h worked, +1,6 on a capped day"
    - New: "the day panel shows the grid's difference for its day, from the served row and the cells on screen"
  - **Two openings added (592-602):**
    - **4 March:** the fixture's 3,7 h vacation, no work, norm 7,4. Expected `-3,7 t` (0 + 3,7 − 7,4).
    - **Then the "stale" case:** close the panel, type `2` into "Ferie dag 4" (unsaved, before the 1 s debounced save), reopen 4 March. Expected `-5,4 t` (0 + 2 − 7,4).
- **`frontend/src/components/__tests__/SkemaDayPanel.test.tsx:138`**, the hint test renamed.
  - Old: 'a day off the flex scheme shows its figure uncoloured with "ikke flex" under it'
  - New: 'a day off the flex scheme shows its figure uncoloured, with the "ikke flex" hint beside it in the meta row; a day on the scheme has no hint'

## The facts
- **The page fact (kind N)** now pins four readings of the panel's "Diff. fra normtid":

  | Day | What it pins | Expected |
  |---|---|---|
  | 5 March, whole-day custom, 3 h worked | the served row | 0,0 |
  | 2 March, 9,5 h under a 9 h cap | the served row | +1,6 |
  | 4 March, 3,7 h vacation | the day's cells | −3,7 |
  | 4 March, vacation typed down to 2 | the cells on screen, not the saved ones | −5,4 |

- **No new fact.** The count stays at 1595.

## The mutations
All target `SkemaPage.tsx:1659-1660` and ran with `VITEST_FS_MODULE_CACHE=false`. Each was reverted, and `git status` was clean after each.

| Id | Mutation | Red |
|---|---|---|
| 15052/W-1 | `servedDay={undefined}` | `expected '—' to be '0,0 t'` |
| 15052/W-2 | `dayCells={{ absence: 0, wholeDay: false, allocated: 0 }}` (empty cells) | `expected '—' to be '-3,7 t'` |
| 15052/W-3 | `dayCellsOf(cellsFromData, …)`: the saved cells instead of `localCells` | `expected '-3,7 t' to be '-5,4 t'` |
| 15052/W-4 | `dayCellsOf(localCells, …, \`${openDayDate.slice(0, 8)}01\`)`: another day's cells (the month's 1st) | `expected '—' to be '-3,7 t'` |

Each red is the extended page fact, and the other 87 SkemaPage facts stay green.

## The gate (at `7259aafb`; each exit status read from the unpiped command)
- `npx tsc --noEmit` exit 0
- `npm run lint` exit 0
- `npm run typecheck:e2e` exit 0
- `npm run build` exit 0 (built in 17.13 s)
- `npx vitest run`: **1595 / 1595** across 123 files
- `git diff --stat d131aa35 HEAD -- src tests docs docker tools` prints nothing.

I did not find the cycle 3 review at `.claude/reviews/S150-TASK-15050-5a-fable-c3.raw.md`, so I worked from your summary of its warning.

Working report: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15052-fix-c3-report.md`

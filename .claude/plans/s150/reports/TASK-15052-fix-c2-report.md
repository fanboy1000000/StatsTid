*Saved verbatim by the Orchestrator on 2026-12-08, from the `ux` agent's final message (run on Opus, R-5a-138).*

TASK-15052-FIX-C2-REPORT

## In plain words
All four orders are done. The gate passed at `e3743091`, with vitest at 1595 / 1595.
1. **A code comment that overstated the send check now says what is true.** Payroll settles an empty customary day that fills the day. The send check, though, still treats only a custom registered as a whole day as covered, so a custom entered as hours that fill the day is still refused there. TASK-15051 fixes the send check. Only the comment changed; screen behaviour is the same.
2. **Nothing pinned that the page gives the day panel its day, so I added a test.** Under the mutation, every page test stayed green. The new page test opens the panel on two days and reads the panel's figure; under the same mutation it now fails.
3. **Feeding the planned hours in place of the norm is already caught by existing tests,** so I changed no code. The mutation turned 9 tests red.
4. **The day panel now shows "ikke flex" under a day off the flex scheme**, as the grid does.

**Commits on `w2d-15052`, from `f980acd8` (not merged or pushed):**
- `14afb835`: the comment (order 1);
- `a0a60c41`: the panel hint and its test (order 4);
- `e3743091`: the page test (order 2).

## Order 1: the remark (R-5a-146, the WARNING's item 1)
- **Change:** `frontend/src/hooks/useSkema.ts:1264-1267`, the remark on `customFillsDay`. Comment only. It now reads: payroll settles such a day with nothing typed, so the screen shows it (R-5a-144 item 2). Today the send check counts only a whole-day custom as covered, so a custom entered as hours that fill the day is still refused there. TASK-15051 aligns the send check (R-5a-146, `.claude/plans/s150/rulings/w2d-carry-to-15051.md`).
- **Tests and mutations:** none, because no behaviour changed.

## Order 2: the page hands the panel its day (NOTE 2)
- **Mutation W-1, first run:** `SkemaPage.tsx:1659` changed to `servedDay={undefined}`, with `VITEST_FS_MODULE_CACHE=false`. Across all 12 page test files, **164 / 164 stayed green**, so nothing pinned the wiring.
- **New fact**, in `frontend/src/pages/__tests__/SkemaPage.test.tsx:561-588`: "the day panel shows the grid's difference for its day: 0,0 on a whole-day custom with 3 h worked, +1,6 on a capped day". Kind N.
  - It opens the panel on 5 March, a whole-day custom with 08:00–11:00 worked, and reads the value beside "Diff. fra normtid": `0,0 t`.
  - It then closes the panel and opens 2 March, 9,5 h worked under a 9 h cap: `+1,6 t`.
- **Mutation W-1, re-run against the new fact:** 1 red, `the day panel shows the grid's difference for its day …` → `AssertionError: expected '—' to be '0,0 t'`. Reverted; the tree is clean.

## Order 3: planned fed as the norm (NOTE 3)
- **Mutation N-1:** in `computeDayDiff`, `… + credited - norm` changed to `… + credited - planned`.
- **Result:** 9 red, then reverted. No code changed, as ordered.
- **Parity rows (5 red):**
  - `the R-5a-144 inputs are read …`: `office-hours-whole-day-custom-empty reads its own norm: expected +0 to be 0.6`
  - `office-hours-whole-day-custom-empty`: `expected +0 to be 0.6`
  - `office-hours-whole-day-custom-empty-half-time`: `expected +0 to be 0.05`
  - `office-hours-capped-work-with-custom`: red
  - `office-hours-capped-work-with-vacation`: `expected -0.4 to be 0.2`
- **Hook facts (4 red):**
  - "the room comes from the planned hours, the difference from the norm … +0,05": `expected +0 to be 0.05`
  - "an empty office-hours day … shows +0,60 against the 7,40 norm": `expected { diff: +0, flex: true } to deeply equal { diff: 0.6, flex: true }`
  - "a custom on a capped day …": `expected -0.4 to be 0.2`
  - "an absence on a capped day …": `expected -0.4 to be 0.2`

## Order 4: the panel on a day off the flex scheme (NOTE 5)
- **Change:** `frontend/src/components/SkemaDayPanel.tsx:296-298`. When the day's difference is shown and the day is off the flex scheme, a `metaHint` span reads "ikke flex" after the uncoloured figure, as the grid marks it.
- **New fact**, in `frontend/src/components/__tests__/SkemaDayPanel.test.tsx:136-146`: "a day off the flex scheme shows its figure uncoloured with "ikke flex" under it". Kind N.
  - 8 h worked off the scheme shows `+0,6 t`, not green, with "ikke flex".
  - Re-rendered on the scheme, the hint is gone.
- **Mutation 15052/L-23 (the hint removed):** 1 red, `TestingLibraryElementError: Unable to find an element with the text: ikke flex`. Reverted; the tree is clean.

## Copy (verbatim)
- The panel hint: `ikke flex`. This is the grid's existing mark; there is no other new text.

## Gate at `e3743091` (exit statuses read from the unpiped commands)
- `npx tsc --noEmit` exit 0.
- `npm run lint` exit 0.
- `npm run typecheck:e2e` exit 0.
- `npm run build` exit 0 (built in 2.55 s).
- `npx vitest run`: **1595 / 1595** across 123 files, which is 1593 + 2 (the panel hint fact and the page wiring fact).
- `git diff --stat f980acd8 HEAD -- src tests docs docker tools` prints nothing.

Working report: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15052-fix-c2-report.md`

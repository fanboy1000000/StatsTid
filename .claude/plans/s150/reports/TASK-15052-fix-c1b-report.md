*Saved verbatim by the Orchestrator on 2026-12-08, from the `ux` agent's final message (run on Opus, R-5a-138).*

TASK-15052-FIX-C1B-REPORT

## In plain words
Some institutions cap how many hours of a working day count toward flex. Payroll stops counting at that cap; the Skema screen did not. Now it does:
- **On a flex-scheme day:** 15 h worked under a 13 h cap counts 13, so the day shows +5,6, not +7,6. A note under the grid names the day and says that 2 t do not count.
- **The same day off the scheme** is not capped (+7,6, marked "ikke flex", left out of the total). Payroll does not settle it either.
- **No cap configured** means no cap.
- **Customary day and absence on a capped day:** these are credited from the hours actually worked, as payroll does. The cap only limits what work adds to flex.

The cap reaches all four places that show the figure: the grid's day cells, its total, "Denne måned", and the day panel. They all use the same one-day calculation.

The shared test table's vitest reader now reads the table's two new fields (`norm` and the cap), and all 25 rows are green.

**Gate at `9965d073`:** vitest **1591 / 1591**, which is 1578 + 13. tsc, lint, typecheck:e2e and build all exit 0. `git diff --stat a2aa3e31 HEAD -- src tests docs docker tools` prints nothing. All three cap mutations turned their tests red; each was reverted and the tree is clean.

**Commits on `w2d-15052`, on top of `a2aa3e31`, not merged:**
- `eddc2932`: `npm run gen:api` alone. It adds 2 lines: `flexDailyCreditCapHours: number | null` on `SkemaDayRow`.
- `f41b009c`: `useSkema.ts`, the hook tests and the parity lane.
- `9965d073`: the grid note, the cap facts for grid, panel and page, and the test fixtures.

## The change (line ranges at `9965d073`)
- **`useSkema.ts:1277-1288`, new `flexCountedWorked(day, worked)`:**
  - On a flex-scheme day whose served cap is a number, it returns `min(worked, cap)`.
  - Otherwise it returns `worked`.
  - This is payroll's rule from `FlexBalanceRule.cs:123-127`.
- **`useSkema.ts:1290-1311`, `computeDayDiff`:**
  - The worked term in the difference is now `flexCountedWorked(day, worked)` (line 1311).
  - `dayRoom` keeps reading uncapped worked, so the custom's credit and the absence room are unchanged.
  - The remark now names the rules the figure follows: "payroll's day (FlexBalanceRule over DayAllocation)". It says the cap touches only the worked term.
- **`useSkema.ts:8-10` and `:1191`:** the `SkemaDayRow` and `days` docs mention the cap.
- **`SkemaGrid.tsx`:**
  - `:17-20`: the R2 header restated.
  - `:49`: the import.
  - `:780-788`: `cappedDays` lists each shown day where the counted hours are below the worked hours. It goes through `flexCountedWorked`, so off-scheme days and null caps are never listed.
  - `:948-954`: the notes, using the existing `hiddenNote` pattern.
- **The four surfaces:**
  - The grid's cells and total, and "Denne måned", go through `computeDayDiffs` → `computeDayDiff`.
  - The day panel calls `computeDayDiff` directly with `servedDay`, which now carries the cap.
  - Each is pinned by a fact below.
- **`dayAllocationParity.test.ts`:**
  - `Case` gains the optional `norm` and `flexDailyCreditCapHours`.
  - The served day carries the cap. `dailyNorm` reads `norm`, defaulting to `planned`.
  - The credited-total identity is now `difference + norm − counted worked`.
  - The id list has the four new rows, and the counts are 25.
  - A new non-vacuity fact checks that the new fields are read.
- **Fixtures:** every test `SkemaDayRow` literal gains `flexDailyCreditCapHours: null`. That covers 11 test files and `buildDays`.

## Facts and their kinds (13 new)
**Hook tests**, describe "the daily flex credit cap":
- "15 h worked under a 13 h cap on the flex scheme counts 13: the day shows +5,6 and the total +5,6". Kind N.
- "the same day off the flex scheme is not capped: +7,6, marked not flex and left out of the total". Kind N.
- "a null cap is no cap: 15 h worked shows +7,6". Kind R.
- "a custom on a capped day is credited from the uncapped worked hours: +0,2, not +0,6". Kind N.
  - The day has office hours planned 8,00, norm 7,40, cap 7,40, 7,80 worked and a 3,70 custom.
  - Credit: min(3,7, 8,0 − 7,8) = 0,2. Difference: 7,4 + 0,2 − 7,4 = +0,2.
- "an absence on a capped day counts for the uncapped room: +0,2, not +0,5". Kind N. It is the same day with a 0,50 vacation.

**Parity lane:**
- Four new row facts:
  - `office-hours-whole-day-custom-empty` (+0.60);
  - `…-half-time` (+0.05);
  - `over-the-daily-cap-on-flex-scheme` (+5.6);
  - `over-the-daily-cap-off-scheme` (+7.6, total 0).
- One new fact: "the R-5a-144 inputs are read: rows carry a norm apart from the planned hours and a daily flex cap, and each reaches the screen". Kind N.
- Renamed: "the table was read: schema 1 and twenty-one cases" → "…twenty-five cases (non-vacuity)".

**SkemaGrid:** "a day over the daily flex cap shows the capped figure and a note; the same day off the scheme is not capped". Kind N. It checks:
- the cells +5,6 and +7,6 "ikke flex";
- the total +5,6;
- the note's exact text, and no note for the off-scheme day.

**SkemaDayPanel:** "a day over the daily flex cap shows the capped figure, +5,6, as the grid does". Kind N.

**SkemaPage:** "a day over the daily flex cap counts the cap in the grid, its total and "Denne måned", with a note". Kind N.
- 2 March has 9,5 h worked under a 9 h cap, so it shows +1,6.
- The grid's total and "Denne måned" both show −2,1.

## Mutations
Each ran with `VITEST_FS_MODULE_CACHE=false` and was reverted; the tree was clean after each.

| Id | What it breaks | Red |
|---|---|---|
| 15052/L-20 | The cap ignored (`flexCountedWorked` returns worked) | 8 red: the unit +5,6 fact (`expected { diff: 7.6, flex: true } to deeply equal { diff: 5.6, flex: true }`); parity `over-the-daily-cap-on-flex-scheme` (`expected 7.6 to be 5.6`) and the new non-vacuity fact; the grid (`expected '+7,6' to be '+5,6'`); the panel (`Unable to find … +5,6 t`); the page (`expected '+2,1' to be '+1,6'`); both credit-room facts (`expected 0.6 to be 0.2`) |
| 15052/L-21 | The cap also applied off the scheme | 4 red: the unit off-scheme fact (`expected { diff: 5.6, flex: false } to deeply equal { diff: 7.6, flex: false }`); parity `over-the-daily-cap-off-scheme` and the non-vacuity fact (`expected 5.6 to be 7.6`); the grid (`expected '+5,6ikke flex' to be '+7,6ikke flex'`) |
| 15052/L-22 | The cap applied to the credit's room (`dayRoom(planned, flexCountedWorked(…))`) | 2 red: the custom fact (`expected 0.6 to be 0.2`) and the absence fact (`expected 0.5 to be 0.2`) |

## Copy (new, verbatim)
- **The note under the grid:** `{d}. {måned}: {worked} t arbejde, men højst {cap} t om dagen tæller med i flexsaldoen, så {excess} t tæller ikke med.`
  - For example: `2. marts: 15 t arbejde, men højst 13 t om dagen tæller med i flexsaldoen, så 2 t tæller ikke med.`

## Declared deviations
- **`dayAllocationParity.test.ts` was granted to `test-qa` under item 6;** this cycle's orders gave its vitest lane to me. I edited only that file and did not touch the JSON table.
- **The note lists only days whose difference is shown.** A capped day whose planned hours are unknown shows no figure, so it gets no note either.

## Found, not fixed
- **No table row covers the credit-room case.** Under L-22 the parity lane stayed green: no row has a cap together with a custom or absence where uncapped and capped worked would give a different room. Only the two hook facts catch that mutation. A table row like the office-hours 7,80-worked day would let the C# lanes pin it too. That is `test-qa`'s call.
- **The cap's validator floor:** the review says the validator only allows caps of 7,4 and up. So the credit-room case needs planned hours above 7,4 (office hours). With a full-time 7,4 norm basis, capped and uncapped worked always give the same room.
- **Waiting on the shared build lock:** two of my type-check runs gave up waiting (exit 99) while TASK-15050-T held the lock. I re-ran both once it was free, and every result above comes from completed runs.

Working report: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15052-fix-c1b-report.md`

TASK-15005-REPORT

*Saved by the Orchestrator, 2026-12-01: a faithful condensation of the agent's report. The full text is in the agent transcript.*

**Branch `s150-15005`, tip `965281a0`:** two commits (`35f1f945`, `965281a0`) on the REGEN commit `4903c6b8`, 7 files changed, +234 / −5. Not pushed. `git diff --stat 4903c6b8 HEAD -- src tests docs` is empty.

## In plain words
- **The screen now counts absences the way payroll does.** A day's absences count for at most the day's room, planned minus worked; a care or senior day takes the whole room. Example: a day planned at 7.0 h with 7.4 h of vacation shows 0,0, not +0,4.
- **One shared table.** The screen is tested against the same table of worked days as the engine and the vacation counter.
- **HR's follow-up list** gains the "Skema gemt" reason and a settled year's stored and would-be vacation use.

## First action
- **Branched from `4903c6b8`.** `git log --oneline -3` showed `4903c6b8`, `4d48fd0f` and `f5c1e68a`.
- **`node_modules`:** the junction was created.
- **`npm run gen:api`** added `storedUse` and `wouldBeUse` (`number | null`) to `BackdateWorklistTriggerDto`. They are per trigger, not on the row.

## What changed
- **`frontend/src/hooks/useSkema.ts`:** `computeDayDiffs` bounds the absence total (about `:1167-1200`). The two-type constant `WHOLE_DAY_ABSENCE_TYPES` sits above `MonthDiffInputs`, typed as `readonly string[]` because lint bans `as const` in this file. Its doc comment is updated.
- **`WorklistList.tsx`:** adds the `SKEMA_SAVE` label "Skema gemt", a `useDays` formatter, and a line per trigger: "— gemt forbrug 5 dage, forbrug efter ændringen ville være 5,4714 dage". The line shows only when both figures are present (da-DK decimal comma, at most 4 decimals).
- **`api-types.ts`:** regenerated.
- **Tests:**
  - new: `dayAllocationParity.test.ts`;
  - `skemaWorkTime.test.ts`: +6 cases;
  - `WorklistList.test.tsx`: +2 cases;
  - `SkemaGrid.test.tsx`: one test edited.

## The bounded total
- **The rule:**
  - room = max(0, round2(norm − worked)), where worked is already at 2 decimals through `periodsTotalHours`;
  - a day is whole-day when a `CARE_DAY` or `SENIOR_DAY` cell is above 0, never by the served flag;
  - credited = the whole room on a whole-day day, else min(Σ absence, room);
  - difference = round2(worked + credited − norm).
- **Unchanged:** the no-registration skip still reads the raw absence sum.
- **Custom credit:** 0 in W0.

## The parity test
- **How it reads the table:** `import.meta.glob` (eager), as `restParity.test.ts` does.
- **What it checks:**
  - a non-vacuity test: the table was read, it is schema 1, and it has at least 15 cases;
  - every row's day difference (15 today);
  - the credited total for every row except unpaid leave, which the table's credited total excludes;
  - a W2d guard: `customHours` is 0 and `closure` is false on every row;
  - a completeness test: exactly 15 cases.
- **Rows with only `workedEntries`** are fed as one interval from 00:00. No midpoint row exists, so there was no STOP.

## Mutations (patch method, `VITEST_FS_MODULE_CACHE=false`, restored afterwards)
- **M-14 (`credited = absence`): 17 red.**
  - 13 parity rows, 3 `skemaWorkTime` cases, and the edited SkemaGrid test.
  - Quoted: "expected 0.4 to be +0" (the register day).
  - The unsaved-edit pin stays green: 7.4 on a 7.4 h day is not bounded.
- **M-15: 2 red** (the `flagged-other-type-after-raise` parity row and the matching `skemaWorkTime` case).
  - `computeDayDiffs` has no flag input, so the mutation was emulated by adding `'VACATION'` to the whole-day constant.
  - Quoted: "expected +0 to be -0.6".

## Measured
| | Files | Tests |
|---|---|---|
| Before (S149's figure; not re-run on the base) | 122 | 1409 |
| After | 123 | 1435 |

The +26 tests: parity 18, `skemaWorkTime` 6, `WorklistList` 2.

## Gate
- `tsc --noEmit`: 0.
- `lint`: 0.
- `typecheck:e2e`: 0.
- `build`: 0.
- `vitest`: 1435/1435.

## Brief contradictions
1. **The figures' location.** The brief puts `storedUse` and `wouldBeUse` on the SETTLED_YEAR row; they are on the per-trigger DTO, so they are shown per trigger.
2. **An old SkemaGrid pin.** It pinned the unbounded total: 6 h worked + 2 h vacation on a 7.4 h day gave +0,6. The spec gives 0,0. The test was edited to pin 0,0, and a separate day from work alone keeps the +0,6 case.

## Not built / not checked
- **W2d items:** the planned-hours figure, the custom credit, and the served-row display.
- **e2e:** CI only.
- **R-5a-42:** no on-screen mirror of rule B exists, so nothing to mirror.
- **R-5a-33:**
  - Worked is already at 2 decimals in `periodsTotalHours`, so the requested case (work 3.7061 h, vacation 3.694 h, 7.4 h day) passes before and after.
  - It cannot discriminate, because the difference is rounded too; it is labelled R.

## Found, not fixed / shortcuts
None.

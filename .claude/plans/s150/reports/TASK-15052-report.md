*Saved verbatim by the Orchestrator on 2026-12-08, from the `ux` agent's final message (run on Opus, R-5a-138).*

TASK-15052-REPORT

**In plain words.** The Skema screen works out each day's difference in the browser, so the figure updates while the employee types. It now counts a day the way payroll does:
- **A paid customary day** ("kutymefridag", for example 24 December) is credited first, from the work on screen. With 3 h typed on a 7,4 h custom day, the custom is credited 4,4 h and the day shows 0,0. If the work is cleared, the credit rises to 7,4. Customs get their own read-only row in the grid.
- **An empty closure day** ("lukkedag") is no longer blank. It shows −7,4, which is the debit payroll records, and its cell in the custom row says "lukket".
- **A public holiday** comes from the Backend with a norm of 0 and planned hours of 0, and the screen uses those figures as they are. Work on a holiday shows as plus hours; absence on a holiday is credited nothing.
- **A day off the flex scheme** keeps its difference in the grid, uncoloured and marked "ikke flex". The grid's total and the Flex card's "Denne måned" leave it out. A month that is wholly off the scheme says "Ikke på flexordning …" and totals 0,0. What is given up (r3.1, told): in such a month the grid's total no longer equals the sum of the visible cells.
- **A saved vacation that the day's room clips** (stored 7,4 on a day now planned 7,0) shows its credited hours "(7)" under the stored 7,4, with a sentence under the grid explaining it. This shows only while the day on screen is exactly as saved; typing on that day hides it.
- **The red outline on an absence cell** now warns about what the save will refuse: absence beyond planned − worked − the custom's credit. The refusal alert names the custom's credit when it is above 0.
- **The e2e registration test** now skips public holidays, because the save refuses absence on them.

Gate at `a3fdcc52`: vitest 1567 / 1567, and tsc, lint, typecheck:e2e and build all exit 0. Every mutation and every F fact was shown red. One owner-visible choice: the grid's "I alt" row now includes the custom's credit (see Declared deviations).

## First action
- Worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2d-15052`, branch `w2d-15052`. HEAD at start: `d1c709ff` (the REGEN). `git log --oneline -3`: `d1c709ff` REGEN, `c60a41d2` 15050-T re-pins, `5158274d` 15050-T Docker.
- Block A: local master is `d434f5e2`, which has only records since `800dbf99`. Not rebased (R-D66).
- `npm run gen:api` exited 0. `api-types.ts` gained 14 lines, all TASK-15050's members:
  - `SkemaAbsenceRow.creditedHours: number | null`;
  - the new `SkemaDayRow { date, plannedHours | null, closureDay, customaryDay, customaryDayHours | null, onFlexScheme }`;
  - `SkemaMonthResponse.days`.
  - Committed alone as `49c32dd8`.
  - The 422 body's `customaryDayCredit` is not in the spec (error bodies are not declared there), so it is parsed the same way as the other 422 members.
- Commits, in order: `49c32dd8` (gen:api) → `b2955983` (useSkema, useBalanceSummary, the hook tests, parity) → `6a94f196` (the screens, their tests, the page fixtures) → `a3fdcc52` (the e2e date choice). Not merged, not pushed.

## What changed (line ranges at `a3fdcc52`)
- **`useSkema.ts`**
  - 3-10: the `SkemaDayRow` alias of the generated type.
  - 112-114 and 502: `AbsenceCapError.customaryDayCredit`, parsed from the 422 body.
  - 1158-1185: `MonthDiffInputs.days` and the `DayDiff { diff, flex }` type.
  - 1187-1216: `dayRoom`, the one room formula.
  - 1218-1257: `computeDayDiffs`.
  - 1259-1329: `computeCustomCredits`, `isMonthOffFlexScheme`, `clippedAbsenceCredits`.
  - 1331-1340: `computeMonthDiffTotal`, which now sums only the days on the flex scheme.
- **`useBalanceSummary.ts`** 88-96: doc comment only. The delegation line is unchanged.
- **`SkemaGrid.tsx`**
  - 9-24: the header comment.
  - 93-98: new props `servedDays` and `clippedCredits`.
  - 365-394: the advisory flag, now reading the save's room.
  - 399-458: the inputs, the flex flags and the custom credits; "I alt" adds the credit.
  - 645-692: the cells: the "(n)" mark, the new title text, and `aria-describedby`.
  - 701-734: the custom row.
  - 794-806: the "ikke flex" marking.
  - 889-890: the custom row placed first in the absence band.
  - 913-939: the notes under the grid.
- **`SkemaPage.tsx`**
  - 116-132: the alert names the custom's credit.
  - 441-443: `servedDays`.
  - 1384-1398: the Flex card's call passes `days`; `clippedCredits` compares served with on-screen.
  - 1624-1625: the grid props.
- **`ManagerSkemaGrid.tsx`**: 82-97 (`servedDays`, and `clippedCredits` where served and on-screen are the same), 123-124 (the grid props).
- **`e2e/skema-registration.spec.ts`**, R-D66's grant, date choice only: 65-106 (`isDanishPublicHoliday`, `registrationDay`) and 145-146 (the call).
- **Tests**
  - `skemaWorkTime.test.ts`: 14 new facts.
  - `dayAllocationParity.test.ts`: rewritten for 21 rows.
  - `SkemaGrid.test.tsx`: 9 new facts, 1 retired; a `daysFor` helper.
  - `BalanceSummary.test.tsx`: only its `computeMonthFlexDelta` block (it now passes `days`).
  - `SkemaPage.test.tsx`: 6 new facts.
  - Seven sibling SkemaPage fixtures: added `days` and `creditedHours`.
  - `ManagerSkemaGrid.test.tsx`: 1 new fact.

## `computeDayDiffs` as built
- **Inputs:** the cells, the project and absence keys, the work intervals, the served norm (`dailyNorm`), and the served `days` rows (planned hours, closure, custom, custom hours, flex).
- **Per day, in order:**
  1. **The day is blank** when its norm is null or missing, its day row is missing, or `plannedHours` is null (R-D66: the room is unknown, so no figure is guessed).
  2. **Worked hours** come from the clock periods, rounded once to 2 decimals.
  3. **The custom first:** room before the custom = max(0, round2(planned − worked)), and credit = min(the custom's own hours, that room). An unknown custom and a closure day claim 0.
  4. **Then absence:** room = room before the custom − credit, and credited = min(the sum of the absence cells, room).
  5. **Then the whole-day types:** a `CARE_DAY` or `SENIOR_DAY` takes all the room left. This goes by type code, never by the served `fullDayOnly` flag.
  6. **The closure rule:** the blank rule (no work, no absence, no allocation) applies to every day except a closure day, which is never skipped. A custom day with nothing typed stays blank; its credit shows in the custom row.
  7. **The result:** diff = round2(worked + credit + credited − norm), with `flex` set from `onFlexScheme`.
- **The one total:** `computeMonthDiffTotal` sums the days with `flex` true. Both the grid's trailing total and "Denne måned" use it.

## The five table rows (plus the sixth) and "Denne måned"
All 21 rows are green.

| Row | Expected (spec) | Screen |
|---|---|---|
| `whole-day-custom-3h-typed` | credit 4.4, difference 0 | difference 0, credited total 4.4 |
| `custom-3.7-with-5h-typed` | credit 2.4, difference 0 | difference 0, credited total 2.4 |
| `whole-day-custom-work-cleared` | credit 7.4, difference 0 | the day is blank and adds 0; custom credit 7.4 |
| `closure-day-empty` | difference −7.4 | −7.4, counted in the total |
| `off-scheme-day-8h-on-7.4` | difference +0.6, not flagged | +0.6, `flex` false, adds 0 to the total |
| `vacation-under-whole-day-custom` | credited 7.4, difference 0 | difference 0, credited total 7.4 |

**"Denne måned" (contract 3):** a `VACATION` of 7,40 h, served with `fullDayOnly: true`, on a day planned at 8,00 shows "Denne måned -0,6 t". Kind R, red under L-1.

## The screens
- **Holidays:** the served 0 norm and 0 planned hours are used as they are; nothing else special-cases a holiday.
- **The custom's row:** labelled "Kutymefridag / lukkedag", read-only, and first in "Ferie og fravær". It is counted in that band's count and appears only in a month that has a custom or a closure day. Each custom day shows its live credit, or "—" when the custom's hours are unknown.
- **Closure days:** the custom row shows "lukket", and the difference row shows −7,4 when the day is empty.
- **"Not flex":** a day off the scheme shows its difference uncoloured, with "ikke flex" under it, and a note under the grid explains the mark.
- **"Ikke på flexordning":** a wholly off month gets a note under the grid, and both the trailing total and "Denne måned" show 0,0.
- **A saved clipped row:**
  - "(n)" appears in the cell under the stored hours, and a sentence explains it under the grid; the input's `aria-describedby` points to that sentence.
  - It shows only while the day's cells and work intervals equal the served ones. Times are compared in seconds, so "08:00" equals "08:00:00".
  - On the leader's grid the month is always as served, so every clipped row shows.
- **The advisory flag:** room = planned − round2(max(interval hours, project hours)) − the custom's credit, which is how the save judges it. Absence on a zero-planned day is also flagged.

## Danish copy (every new string, verbatim)
- **The custom row:**
  - row label: `Kutymefridag / lukkedag`
  - cell texts: `lukket` and `—`
  - cell tooltips: `Lukkedag`, `Kutymefridag: timerne kan ikke beregnes`, `Kutymefridag: {credit} t godskrevet`
- **The off-scheme mark:** `ikke flex`
- **Note, wholly off month:** `Ikke på flexordning i denne måned: dagenes forskelle vises, men tæller ikke med i flexsaldoen.`
- **Note, partly off month:** `Dage markeret "ikke flex" er ikke på flexordning og tæller ikke med i flexsaldoen.`
- **A clipped row:**
  - note: `{label} {d}. {måned}: gemt {stored} t, godskrevet {credited} t, fordi dagen ikke har plads til mere.` (for example `Ferie 3. marts: gemt 7,4 t, godskrevet 7 t, fordi dagen ikke har plads til mere.`)
  - cell mark: `({credited})`
- **Note, unknown custom:** `Kutymefridagen {d}. {måned} godskrives ikke, fordi dens timer ikke kan beregnes: der er ikke angivet kontortid for dagen.`
- **The flag's title**, replacing `… overstiger dagsnormen`: `Samlet fravær {abs} t er mere end dagen har plads til (højst {room} t)`
- **The alert** inserts `, kutymefridag {credit} t` after the worked hours when the credit is above 0:
  - `Dagen er allerede fyldt: planlagt 7,4 t, registreret arbejde 3 t, kutymefridag 4,4 t, så der er ikke plads til betalt fravær (7,4 t). Registreringen blev derfor sat tilbage.`
  - `Dagens betalte fravær (4 t) er mere end dagen kan rumme: planlagt 7,4 t, registreret arbejde 0 t, kutymefridag 3,7 t, så der er plads til højst 3,7 t. Registreringen blev derfor sat tilbage.`

## Mutations
Each mutation was applied in my own worktree by the patch method, run with `VITEST_FS_MODULE_CACHE=false`, then reverted; `git status` was clean after each.

| Id | Change | Red |
|---|---|---|
| M-31, first form | the credit taken from the served figure, room not clamped | 6 red. The two parity custom rows stayed green: a negative room cancelled the extra credit. |
| **M-31**, faithful form | the same, with the room clamped at 0 | 8 red. Unit facts: `expected 7.4 to be 4.4`, `expected 3.7 to be 2.4`; the grid, page and leader custom facts: `expected '7,4' to be '4,4'`; parity `whole-day-custom-3h-typed`: `expected 3 to be +0`; parity `custom-3.7-with-5h-typed`: `expected 1.3 to be +0`. |
| **M-32** | the total sums every day | 6 red. Wholly off: `expected '+0,6' to be '0,0'`; intra-month: `expected 13.2 to be 8.4`; parity off-scheme row: `expected 0.6 to be +0`; page: `expected '-1,6' to be '0,0'`. |
| **M-33** | an empty closure day skipped | 6 red. Unit: `expected undefined to deeply equal { diff: -7.4, flex: true }`; grid, page and leader: `expected '' to be '-7,4'`; both parity closure facts. |
| L-1 | every absence type takes the whole room | 8 red, including the card fact (`… to contain 'Denne måned -0,6 t'`) |
| L-2 | null planned hours fall back to the norm | 1 red (`expected true to be false`) |
| L-3 | an unknown custom credits the whole room | 2 red (`expected +0 to be -4.4`, `'0,0'` vs `'-4,4'`) |
| L-4 | the clipped guard ignores the work intervals | 1 red |
| L-5 | the room taken from the norm | 1 red (`expected +0 to be 0.05`) |
| L-6 | the page passes its local state as the served state | 1 red (the note does not hide) |
| L-7 | the leader grid passes no day rows | 1 red (`expected '' to be '-7,4'`) |
| L-8 | the grid ignores the clipped credits | 3 red (`expected '' to be '(7)'`) |
| L-9 | the absence room ignores the custom's claim | 3 red, including parity `vacation-under-whole-day-custom` (`expected 7.4 to be +0`) |
| L-10 | the clip check removed | 3 red |
| L-11 | the guard ignores the day's cells | 1 red |
| L-12 | the custom row on every month | 5 red |

**F facts:** run against `49c32dd8`'s production files with the new tests kept, then restored. All 3 red:
- the two advisory-flag facts: `expected null to be 'true'`;
- the alert fact: `Unable to find … kutymefridag 4,4 t …`.

The first L-9 to L-12 batch timed out waiting for the shared build lock (exit 99; nothing ran, each was reverted). I re-ran them once the lock was free.

## New and retired facts (1532 + 35)
- **`skemaWorkTime.test.ts`, +14:**
  - office hours +0,05 (N, L-5);
  - null planned hours (N, L-2);
  - holiday (R);
  - custom 4,4 / custom 2,4 / clearing raises the credit (N, M-31);
  - vacation under a custom (N, L-9);
  - unknown custom (N, L-3);
  - closure (N, M-33);
  - wholly off and intra-month 8,4 (N, M-32);
  - three `clippedAbsenceCredits` facts (N, L-10, L-11, L-4).
- **Parity, +6:** the six W2d rows.
  - `whole-day-custom-work-cleared` is a blank day whose 7,4 equals the unclipped figure, so no mutation reddens it at the screen lane. The unit fact "clearing … raises its credit" holds that claim.
  - "No row exercises a W2d input" is replaced by "the W2d inputs are read …" (N, M-33).
- **`SkemaGrid.test.tsx`, +9 −1:**
  - two F flag facts;
  - seven W2d facts.
  - Retired: "is ABSENCE-ONLY: …", because it pinned the behaviour that contract 2 changes.
- **`ManagerSkemaGrid.test.tsx`, +1:** N, L-7.
- **`SkemaPage.test.tsx`, +6:**
  - the card case (R, L-1);
  - closure, wholly off and the custom (N);
  - the clipped guard (N, L-6);
  - the alert (F).
- **Renamed:**
  - "R1/R15 pin: a null-norm day (academic ANNUAL_ACTIVITY) …" → "(no dated profile covers it) …";
  - the parity non-vacuity fact "fifteen" → "twenty-one";
  - the 15 parity row facts "…day difference and credited total…" → "…day difference, credited total and flex total…".

## Measured
- vitest **1567 / 1567** across 123 files (840.75 s on the shared machine).

## Censuses
- **Census 1** (the `git grep -n` over the five names):
  - 176 hits at the base (53 outside tests); 222 at the tip (54 outside tests).
  - (a) authorized and edited: useSkema 7, useBalanceSummary 4, SkemaGrid 21, SkemaPage 12, ManagerSkemaGrid 3.
  - (b) unchanged: `SkemaDayPanel.tsx` 4 (its own scalar prop; not my file); `types.ts` 1 (a comment).
  - (c) generated: `api-types.ts` 2.
- **Census 2** (the `git grep -l`): **31 files**, at the base and at the tip.
  - (a) edited: 18.
  - (b) unchanged: 12. These are SkemaDayPanel and its 2 tests; 4 hook wire tests with an empty `dailyNorm`; `postMidnightMount` and `ParamInit`; and the untyped month fixtures in `FollowUpLists`, `TeamOversigt` and `TeamRowDetail`. None asserts a difference, and all are green.
  - (c) generated: 1.

## Brief contradictions
- **The census 2 count:** the brief says "about 24 files at master"; the command lists 31.
- **M-31's literal form was masked in the parity rows** by the unclamped negative room. The faithful form (the room clamped at 0) reddens both rows. I report both forms.
- Every other cited line matched the base. None of the required values contradicts the spec (no (b)-kind contradiction).

## Declared deviations
- **Files beyond the brief's list:**
  - `BalanceSummary.test.tsx`, its `computeMonthFlexDelta` block only;
  - the 7 sibling SkemaPage fixtures;
  - the e2e spec, under R-D66's grant.
- **"Ikke på flexordning"** is a sentence under the grid. The 168 px label column would cut it off.
- **"Beside its stored hours"** is "(n)" in the cell, plus a sentence under the grid that the input references.
- **A custom day with nothing typed stays blank**, as the brief's blank rule says.
- **The "I alt" row includes the custom's credit**, so the column adds up the rows it shows. This is a choice. Say if "I alt" should count registrations only.
- **The advisory flag also flags zero-planned days.** It reads worked hours as the larger of interval and project hours, as the save does, while the difference reads intervals only, as payroll does.
- **No CSS change:** `SkemaGrid.module.css` is not in my files, so the new marks reuse `addHint`, `hiddenNote`, `absenceRow` and `cellDisplay`.

## Not built / not checked
- **The e2e test runs only in CI.** I checked the new date choice with a throwaway script, now deleted:
  - It extracted the spec's own functions by text and compared them with an independent Easter oracle over 1900–2399: 182,621 days, 0 mismatches.
  - 13 known holidays and 6 known non-holidays matched.
  - All 58,656 picks were working weekdays inside the mid-month band.
  - The old choice landed on a holiday 1,059 times (about 1 run in 55).
- **No visual browser check.** Rows grow taller where "ikke flex" or "(n)" sits under a value.
- **Not built:** a holiday mark in the grid, a dedicated style for the new marks, and live regions for the notes (they are fixed explanations).
- **Absence types outside payroll's classification:** the save gives them no room, but the screen counts every absence row. No such type is in the catalogue today.

## Found, not fixed
- **`SkemaDayPanel.tsx:181`, `:289`, a cross-domain need:** the day panel shows worked − norm, with no absence and no custom. It now disagrees with the grid on a custom day (the grid shows 0,0 while the panel shows −4,4) and on a closure day.
- **`types.ts:114`:** the `DailyNormDay` doc still says "null for academic".
- **`e2e/skema-registration.spec.ts:44-48`:** the comment still describes the focus-prefill that was removed.
- **`TeamRowDetail.test.tsx:115`** and the other untyped month fixtures have no `days` or `creditedHours`, so they no longer match the contract.
- **A `SkemaGrid.test.tsx` test name** ("R5 academic case …") keeps stale history in its wording.
- **TASK-15050's case of a care day on a part-day custom** is now flagged on screen before the save.

## Shortcuts taken
- None.

## Gate results (at `a3fdcc52`; each exit status read from the unpiped command)
1. `npm run gen:api` exit 0.
2. `npx tsc --noEmit` exit 0. `npm run lint` exit 0. `npm run typecheck:e2e` exit 0. `npm run build` exit 0.
3. `npx vitest run`: 1567 / 1567; parity green on all 21 rows.
4. Every mutation was reverted and the tree is clean.
5. `git diff --stat d1c709ff HEAD -- src tests docs docker tools` prints nothing.

Working report: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15052-report.md`

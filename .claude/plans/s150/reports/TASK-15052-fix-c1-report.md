*Saved verbatim by the Orchestrator on 2026-12-08, from the `ux` agent's final message (run on Opus, R-5a-138).*

TASK-15052-FIX-C1-REPORT

**In plain words.** Items 1, 2, 4, 5 and 7 are fixed, so the screen no longer shows a figure payroll won't settle or gives a reason that contradicts itself. Item 3's frontend part (the cap) waits for your second message.
1. **The refusal message is true again.** It now says "fravær" instead of "betalt fravær", because unpaid leave is refused too. When the save refuses unpaid leave because a whole care or senior day takes the rest of the day, a new fourth sentence says so and says to remove the whole day first. Before, the alert said "the day is full" while showing 7,4 free hours. The red outline now warns about the same mix before the save.
2. **An empty customary day that covers the whole day is now shown.** Payroll settles it even with nothing typed: 0,0 under the norm basis, +0,60 under office hours (8,00 planned against a 7,40 norm). A customary day covering only part of the day, with nothing typed, stays blank like any day still to be registered. *Given up (as ruled):* a whole-day customary day under the norm basis now shows 0,0 where it was blank.
3. **The day panel shows the grid's figure.** It uses the same one-day calculation, so a customary day with 3 h typed shows 0,0 and an empty closure day shows −7,4 in both places. Where the grid is blank, the panel shows "—".
4. **The saved-row mark says "medregnet"** instead of "godskrevet", because unpaid leave is not credited. It also marks a whole day counted above its stored hours, with its own sentence.
5. **Stale texts are fixed.**

**Gate at `82fb5e40`:** tsc, lint, typecheck:e2e and build all exit 0. vitest is **1578 / 1578** (1567 + 11). `git diff --stat 2cdc1fb7 HEAD -- src tests docs docker tools` prints nothing. Every mutation was red, reverted, and left the tree clean.

**Commits on `w2d-15052` (from `2cdc1fb7`), not merged:**
- `ec04d25b`: useSkema, the hook tests and parity;
- `1832af1b`: the screens and their tests;
- `82fb5e40`: the stale texts.

## Item 1: the refusal alert and the flag
**Changed**
- `SkemaPage.tsx:118-142`, `formatAbsenceCapError`:
  - The three bound sentences say "fravær".
  - The new fourth sentence fires when `maxHours` is 0 while planned − worked − the custom's credit (`roomLeft`) is above 0.
  - The 422 body names no absence type (checked at `SkemaEndpoints.cs`, `BoundBreach`), so the sentence says "dette fravær". In that check, unpaid leave is allocated 0 whenever a whole-day row is present, so every such refusal has `maxHours` 0.
- `useSkema.ts:1157-1174`: new `unpaidLeaveCrowdedOut`. It is true when a `CARE_DAY` or `SENIOR_DAY` cell and a `LEAVE_WITHOUT_PAY` cell are both above 0 on the day.
- `SkemaGrid.tsx:57-58` (the message) and `:391-410` (`absenceFlag`): the flag checks the room first, then the mix, and its title names the reason. `:673-685`: the cells use it.

**Facts**
- SkemaPage: "the bound's allocation refusal (maxHours 0 with room left) says a whole care or senior day takes the rest of the day". It feeds R-5a-142's body (3.70 / 0 / 7.40 / 0 / 0). Kind N, red under L-17.
- SkemaGrid: "mirrors the allocation: unpaid leave beside a whole care day is flagged although 3,7 + 3,7 fits the 7,4 room". Both cells are flagged, while a vacation beside a care day is not. Kind N, red under L-15.
- Re-pinned with the new wording: the three S0-7 sentence facts and the three customary-credit cases. Red under L-19 (sentence 1 shown as the representative).

**Mutations**
- L-17 (the fourth sentence removed): `Unable to find … En hel omsorgsdag eller seniordag tager allerede resten af dagen …`
- L-15 (the mix ignored): `expected null to be 'true'`.
- L-19 (the old wording in sentence 1): `Unable to find … så der kan ikke registreres fravær (7,4 t) …`

**Copy**
- Sentence 1: `Der er ingen planlagte timer denne dag, så der kan ikke registreres fravær ({total} t). Registreringen blev derfor sat tilbage.`
- Sentence 2: `Dagen er allerede fyldt: planlagt {p} t, registreret arbejde {w} t[, kutymefridag {c} t], så der er ikke plads til fravær ({total} t). Registreringen blev derfor sat tilbage.`
- Sentence 3: `Dagens fravær ({total} t) er mere end dagen kan rumme: planlagt {p} t, registreret arbejde {w} t[, kutymefridag {c} t], så der er plads til højst {max} t. Registreringen blev derfor sat tilbage.`
- New sentence 4: `En hel omsorgsdag eller seniordag tager allerede resten af dagen (planlagt {p} t, registreret arbejde {w} t[, kutymefridag {c} t]), så der er ikke plads til dette fravær ({total} t). Fjern først den hele dag, hvis fraværet skal registreres. Registreringen blev derfor sat tilbage.`
- New flag title: `En hel omsorgsdag eller seniordag tager resten af dagen, så der er ikke plads til tjenestefrihed uden løn`

**Declared deviations**
- The mix flag marks every absence cell on the day, including the whole day itself, because that is the cell to clear.
- TASK-14810's ruled copy for the existing S0-7 facts is re-pinned under R-5a-144.

## Item 2: an empty paid custom that fills the day
**Changed**
- `useSkema.ts:1261-1273`: new `customFillsDay` (`customaryDayHours ≥ plannedHours > 0`).
- `useSkema.ts:1287-1300`: `computeDayDiff`'s blank rule exempts a closure day and such a day. Empty, the day shows credit − norm.
- `dayAllocationParity.test.ts`:
  - The blank branch now admits only a day with no registration, no closure and no custom that fills the day.
  - `whole-day-custom-work-cleared` is now shown, at 0.
  - The header is updated.
- The grid's comments are restated (`SkemaGrid.tsx:9-24`, `:408-411`).

**Facts (hook tests)**
- "an empty office-hours day whose whole-day custom fills its 8,00 planned hours shows +0,60 against the 7,40 norm": kind N.
- "an empty day whose whole-day custom fills the 7,40 planned hours shows 0,0 (shown, not blank)": kind N.
- "an empty day with a part-day custom (3,7 of 7,4) stays blank": kind R.
- The SkemaGrid custom-row fact now expects 0,0 after the work is cleared. Renamed "…raises the credit to 7,4" → "…raises the credit to 7,4 and the day still shows 0,0".

**Mutation**
- L-14 (the exemption removed) turns 4 facts red:
  - the office-hours fact: `expected undefined to deeply equal { diff: 0.6, flex: true }`;
  - the norm-basis fact;
  - the grid fact: `expected '' to be '0,0'`;
  - parity `whole-day-custom-work-cleared`: `… is blank on screen but registered or settled: expected 1 to be +0`.

## Item 4: the day panel
**Changed**
- `useSkema.ts:1236-1259`: `DayCells` and `dayCellsOf`.
- `useSkema.ts:1275-1300`: `computeDayDiff`, the one-day arithmetic, with worked in one term so the cap can enter in one place.
- `useSkema.ts:1302-1320`: `computeDayDiffs` now calls `computeDayDiff`.
- `SkemaDayPanel.tsx`:
  - 78-85: new required props `servedDay` and `dayCells`;
  - 187-189: `dayDiff = computeDayDiff(...)` over the panel's live periods;
  - 287-294: shows "—" where the grid's day is blank; uncoloured when the day is off the flex scheme;
  - the old `worked − norm` formula and `round2` are removed.
- `SkemaPage.tsx:1659-1660`: passes `servedDay` and `dayCellsOf(localCells, …)` for the open day.

**Facts (panel tests)**
- "a whole-day paid custom with 3 h typed shows 0,0, as the grid does": kind N.
- "an empty closure day shows -7,4, as the grid does": kind N.
- "3 h worked and 4,4 h of vacation show 0,0, as the grid does": kind N.
- "a day the grid leaves blank shows —": kind R.
- The defaults in `renderPanel` and in `noManualHours` gain the two props.

**Mutation**
- L-18 (the panel computes worked − norm): 3 red, `Unable to find … 0,0 t` / `-7,4 t`.

## Item 5: the saved-row mark
**Changed**
- `useSkema.ts:1365-1393`: `clippedAbsenceCredits` is renamed `creditedRowMarks` and lists a row whose credited figure differs from its stored hours in either direction, under the same unchanged-day guard.
- `SkemaGrid.tsx`:
  - the prop `clippedCredits` → `creditedMarks` (`:100-103`);
  - `creditedNoteId` (`:182-185`; note ids are now `skema-credited-…`);
  - the notes (`:937-948`) carry two sentences.
- `SkemaPage.tsx:1395-1405` and `ManagerSkemaGrid.tsx:86-96` use the new names.

**Facts**
- Hook test "lists a kept whole-day row credited above its stored hours (a care day stored 3,7, counted 7,4)": kind N.
- SkemaGrid "a kept whole-day row counted above its stored hours is marked with its own sentence" (cell `3,7(7,4)`): kind N.
- Re-pinned to "medregnet": the grid, page and leader clipped-row facts.

**Mutations**
- L-13 (only rows below their stored hours): `expected [] to deeply equal [ [ 'CARE_DAY:2026-03-05', 7.4 ] ]`.
- L-16 (one sentence for every mark): `Unable to find … fordi en hel dag dækker al dagens plads.`

**Copy**
- `{label} {d}. {måned}: gemt {stored} t, medregnet {credited} t, fordi dagen ikke har plads til mere.`
- `{label} {d}. {måned}: gemt {stored} t, medregnet {credited} t, fordi en hel dag dækker al dagens plads.`

**Declared deviation**
- The renames (function, prop, note id, describe name) were made because the marks now go both ways.

## Item 7: the stale texts
- `types.ts:114-115`: `/** Per-day norm row: 0 on a weekend day and on a weekday public holiday; null where no dated profile covers a working day (render blank). … */`
- `e2e/skema-registration.spec.ts:44-46` now reads: an empty absence cell stays empty on focus, so typing is a real change.
  - **Declared deviation:** the same stale prefill claim also sat at `:178-179`; I removed it there too.
- Test rename: "R5 academic case: a null DISPLAY norm but a served basis (the ANNUAL_ACTIVITY 7.4×fraction fallback) STILL snaps" → "R5: a null DISPLAY norm but a served basis STILL snaps". Its comments were updated to match.

## Facts count
11 new facts:
- hook tests: 4 (3 for item 2, 1 for item 5);
- SkemaGrid: 2 (items 1 and 5);
- SkemaPage: 1 (item 1);
- SkemaDayPanel: 4 (item 4).

## Not built / not checked
- **Item 3 (the cap):** waiting for the REGEN. `computeDayDiff` keeps the worked term in one expression, and its doc says the cap is not applied yet (R-5a-144 item 3).
- **Item 6:** belongs to `test-qa`. `tests/**` is untouched.
- **The panel:** an off-scheme day's figure is uncoloured, as in the grid, but has no "ikke flex" text.
- **No browser check** was done.

## Found, not fixed
- **The 422 body names no absence type,** so the fourth sentence says "dette fravær". Naming the refused type would need a Backend field.
- **The parity blank branch is no longer reached by any of the 21 rows.** It is kept as a guard: a future blank row must expect difference 0.

Working report: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15052-fix-c1-report.md`

I'm stopping here until the second message with the cap.

TASK-15053-REPORT

The flex screens now say why a balance moved, and HR gets a plain warning before taking someone off the flex scheme. Everything is committed on `s150-15053`; nothing is merged or pushed. A progress file is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15053-report.md`; this message is the full report.

## First action
- Worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2d-15053`, branch `s150-15053`.
- `git log --oneline -5` started at `5be8cc99` (then `1d880ff9`, `93741633`, `8b80c56b`, `1f91306d`). `git status --short` was clean.
- `npm run gen:api` changed `frontend/src/lib/api-types.ts` by +20 lines, committed alone as `39c5fbf0`. It adds `FlexOutcomeInfo` and a required `flexOutcome` on the balance summary and on the team-overview row.

## What changed
- **`frontend/src/components/BalanceSummary.tsx`**: new exported `FlexOutcomeData` type and `flexOutcomeLines()` (lines 43-100). The outcome block sits in the Flex card, and the norm label is relabelled (see C-1).
- **`frontend/src/pages/approval/TeamOversigt.tsx`**: imports `flexOutcomeLines` (line 13) and renders the lines in the expanded Overblik flex cell (lines 232-240).
- **`frontend/src/pages/admin/editPerson/HrFactsSection.tsx`**:
  - new copy constants after `SEEDED_ANCHOR`;
  - new `OffSchemeWarning` component before `describedBy`;
  - the warning mounted after the flex fieldset;
  - `HR_FACTS_NOTE` rewritten;
  - the header comment corrected, since "no amount changes yet" is now false.
- **`frontend/src/pages/admin/opfoelgning/FollowUpLists.tsx`**: one note in `LeaverFinalMonthList`.
- **Tests:**
  - `BalanceSummary.test.tsx`: one new `describe`, plus the "Dagsnorm ultimo" label assertion and the mock line.
  - `TeamOversigt.test.tsx`: one new `describe`, plus the mock line.
  - `PersonDrawer.hrFacts.test.tsx`: a balance-summary route in the fetch router, the note constant, and a new `describe`.
  - `FollowUpLists.leaverActions.test.tsx`: one new `describe`.
  - Mock-only lines in `TeamRowDetail.test.tsx` and `SkemaPage.test.tsx`.
- **Commits:** `39c5fbf0` (api-types), `58e3bcde` (mocks), `d9bdb081` (balance and team), `fbd90ee1` (HR facts), `d0ea08d1` (leaver list), `f7997a61` (SkemaPage label assertion).
- **Typed-mock grant, one line each:**
  - `BalanceSummary.test.tsx:29`
  - `SkemaPage.test.tsx:185`
  - `TeamOversigt.test.tsx:78`
  - `TeamRowDetail.test.tsx:69`
  - Each is `flexOutcome: null`. `tsc` named only these four, so I changed no other mock.

## Each screen as built
- **Where the lines show:**
  - On the balance card, the outcome lines show only beside a shown balance.
  - On the team overview they show only in the expanded row, and only where the flex cell itself shows a recorded balance (state `recorded` and a valid month).
  - A withheld row, a `none` row, or a malformed `recorded` row shows nothing, whatever `flexOutcome` holds.
- **`FORFEITED`:** "Fjernet ved flexgrænsen: 12 t". The number formatter drops trailing zeros.
- **`PAID_1_1`:** the same line plus " (flexgrænsen udbetaler timerne 1:1)".
- **Removed hours** show whenever `capRemovedHours > 0`, whatever `capState` says (C-4).
- **`NO_CAP_CONFIGURED`:** "Ingen flexgrænse", only when nothing was removed.
- **`OFF_SCHEME`:** "Ikke på flexordning i den afregnede måned". I reused the "Ikke på flexordning" phrase from TASK-15052's grid, but not its full sentence, which describes days and does not fit here.
- **`WITHIN_CAP` with nothing else:** nothing renders.
- **Exits:**
  - `LEAVER` says "Fratrådt: flexsaldoen er gjort op i måneden". It never shows a day.
  - `LEFT_SCHEME` shows its date when served ("Udtrådt af flexordningen den 9. februar 2026: flexsaldoen er gjort op"), otherwise "… i måneden: …".
  - The forfeited and deficit sums show only when above 0.
- **Breach:** null renders nothing (not measured). 0 also renders nothing; that is my choice. A number above 0 renders "Under minusgrænsen med 2,5 t".
- **Daily excess:** shown when above 0.
- **Nothing recorded** (`flexOutcome` null): no outcome block, and the card keeps "ingen afregnet måned".

## C-1, `fullDayNormAtMonthEnd`
I kept the scalar and labelled it as what it is. The Flex card's "Norm" is now "Dagsnorm ultimo", with a tooltip: "Normen for en hel dag ved månedens udgang; bruges til at omregne dage til timer". The day cards still convert days to hours with the same scalar. I did not read per-day figures from `days[]`, because this component takes only the summary and month-derived props.

## The HR warning
- **When it shows:** today's facts say on the scheme (`current.onFlexScheme === true`) and the form says "Nej".
- **The balance source:** `OffSchemeWarning` mounts only while the warning shows, so no balance is fetched otherwise. It calls `useBalanceSummary(employeeId, year, month)` for the current Copenhagen month, derived from the `today` prop (W2d-11). The hook is used read-only and unchanged.
- **Failure and none:** a failed read says "Flexsaldoen kunne ikke hentes." The warning still shows and Save stays enabled.
- **Verbatim text, four paragraphs:**
  1. "Når en medarbejder tages ud af flexordningen, gøres flexsaldoen op på den sidste dag i ordningen: en positiv saldo bortfalder, og en negativ saldo noteres til HR og trækkes ikke."
  2. The balance line, one of:
     - "Seneste afregnede flexsaldo: +4,2 t pr. oktober 2026. Det er månedens afregnede slutsaldo, ikke saldoen på den dag, ændringen træder i kraft."
     - "Henter seneste flexsaldo …" while loading
     - "Der er endnu ingen afregnet måned." when nothing is settled
     - "Flexsaldoen kunne ikke hentes."
  3. "Dateres ændringen ind i en måned, der allerede er sendt til løn, kommer måneden på HR’s opfølgningsliste, og medarbejderens senere måneder kan først betales, når den tidligst oplistede måned er genberegnet (det gør en GlobalAdmin)."
  4. "Du kan stadig gemme ændringen."

## The HR-facts note
- **Old:** "Gemmes nu. Ordningen for over- og merarbejde bruges endnu ikke i nogen beregning. Om medarbejderen er omfattet af flexordningen, gemmes i hver måneds lønopgørelse, og et skift midt i en måned deler måneden i to perioder. Ingen beløb ændres endnu."
- **New:** the same up to "…deler måneden i to perioder." then "Når en medarbejder tages ud af flexordningen, gøres flexsaldoen op på den sidste dag i ordningen." This is R-D63's suggested text, taken as written.
- **Census:** `git grep -E "HR_FACTS_NOTE|bruges endnu ikke|Ingen beløb ændres endnu" -- frontend/src` gave 5 hits at the start:
  - the constant and its use;
  - the header comment (rewritten, since it said "no amount changes yet");
  - the note's own line;
  - the test constant (updated).

## The leaver list
- **Where:** `LeaverFinalMonthList`, as a second caveat paragraph with test id `list-leaver-final-month-flex-note`.
- **Text:** "Flexsaldoen gøres op i fratrædelsesmåneden: en positiv saldo bortfalder, og en negativ saldo noteres til HR og trækkes ikke. Resultatet gemmes i månedens lønopgørelse, når måneden er sendt til løn. Her vises intet tal, for der er endnu ikke gemt noget for disse måneder."
- It shows no figure, and I struck "where HR finds the figure once the month is sent" (W2d-13).

## Danish copy, every other new string
- "Fjernet ved flexgrænsen: X t"
- "(flexgrænsen udbetaler timerne 1:1)"
- "Ingen flexgrænse"
- "Ikke på flexordning i den afregnede måned"
- "Fratrådt: flexsaldoen er gjort op i måneden"
- "Udtrådt af flexordningen den <dato>: flexsaldoen er gjort op"
- "Udtrådt af flexordningen i måneden: flexsaldoen er gjort op"
- "Bortfaldet ved afregningen: X t"
- "Minus ved afregningen: X t (noteret, ikke trukket)"
- "Under minusgrænsen med X t"
- "Timer over den daglige grænse, ikke talt med: X t"
- "Dagsnorm ultimo" and its tooltip, as above

## Mutations
Each was applied by the patch method with `VITEST_FS_MODULE_CACHE=false`, then restored. `git status` is clean afterwards.

| Mutation | Patch | Red |
|---|---|---|
| **15053/L-12** | `TeamOversigt.tsx` guard `flex.month && row.flexOutcome &&` becomes `row.flexOutcome &&` | `L-12` fails: "AssertionError: expected <div class="saldiCellLabel" …(1)></div> to be null" (1 failed, 50 passed) |
| **15053/L-2, L-2b, L-3** | `BalanceSummary.tsx` removed hours keyed on the state: `if (o.capState === 'FORFEITED' && o.capRemovedHours > 0)` | L-2: "expected '' to contain 'Fjernet ved flexgrænsen: 10 t'"; L-2b: "expected 'Ingen flexgrænse' to contain …"; L-3: "expected '' to contain 'Fjernet ved flexgrænsen: 4 t (flexgræ…'" (3 failed, 31 passed) |
| **15053/L-13, L-14, L-15, L-16** | `HrFactsSection.tsx` condition `flex === 'false'` becomes `'true'` | L-13: "expected <div class="helperText" …(2)>…(4)</div> to be null"; L-14 and L-15: "Unable to find an element by: [data-testid="pd-hrf-offwarning-balance"]" and `[data-testid="pd-hrf-offwarning"]`; L-16 also fails (6 failed in total; only four were shown in my truncated output) |

L-12 is weaker than it looks, because a withheld DRAFT row has no expanded panel. The mutation therefore goes red on the `none` row (emp002), not on the withheld one.

## Measured
- **Vitest:** 123 of 123 files, **1618 of 1618 tests passed**. Baseline 1595, plus 23 new:
  - 14 in `BalanceSummary.test.tsx`: L-1, L-2, L-2b, L-3, L-4, L-5, L-5b, L-6, L-7, L-8, L-8a, L-8b, L-9, L-10;
  - 2 in `TeamOversigt.test.tsx`: L-11, L-12;
  - 6 in `PersonDrawer.hrFacts.test.tsx`: L-13 to L-18;
  - 1 in `FollowUpLists.leaverActions.test.tsx`: L-19.
- **Gate:**
  - `npx tsc --noEmit`: exit 0
  - `npm run lint`: exit 0
  - `npm run typecheck:e2e`: exit 0
  - `npm run build`: exit 0
  - `npx vitest run`: exit 0
  - Every status was read from the unpiped command, through the shared lock.
- **Step 5:** `git diff --stat 5be8cc99 HEAD -- src tests docs docker tools` (run from the worktree root, so these are root-level `src`, `tests`, `docs`, `docker` and `tools`) prints nothing.
- **Census:** the second census `git grep -E "flexBalance|flexBalanceMonth|flexBalanceState|flexDelta" -- frontend/src` was run at the start. Non-test, non-generated readers are `BalanceSummary.tsx`, `TeamOversigt.tsx`, `ArsoversigtPage.tsx` and `useBalanceSummary.ts`. `ArsoversigtPage` reads the year-overview tile, which the Backend left unchanged, so I left it alone. Test mocks are the rest; `tsc` named the four that needed the member.

## Brief contradictions
- None that change meaning.
- Line citations had moved: the flex card is at about line 190 now, not `:143`, and TeamOversigt's cell is at `:94` and `:232`. The brief's `:36-37` for the HR note is now at about `:50`.

## Declared deviations
1. **The shared helper lives in `BalanceSummary.tsx`.** `flexOutcomeLines` is exported from the component file because a new `lib` file was not an authorized path. `TeamOversigt.tsx` imports it from there.
2. **One assertion changed in a file TASK-15052 owns.** `SkemaPage.test.tsx:636` pinned "Norm 7,4 t". The C-1 relabel to "Dagsnorm ultimo" broke it, so I changed that one string. This goes beyond the mock-only grant, and I made it because the label change is mine.
3. **The balance read is mounted only while the warning shows.** If you want the balance on screen for every HR-facts visit, that is a change.

## Not built / not checked
- e2e is CI-only and was not run.
- The exact wire form of `exitDate` was not observed; the screen formats whatever string arrives.
- No HR surface for a departed person and no scope-rule change (OQ-W2d-1, QUAL-291).
- No per-day "full day" from `days[]` (C-1, see above).
- The warning compares today's facts with the form, not the person's membership on the form's date. A date edit on a person already scheduled to leave the scheme is judged against today's state.
- The year overview tile is untouched.
- No visual review in a browser.

## Found, not fixed
- The `BalanceSummary.tsx` header comment still speaks of "the Flex card's 'Norm'". It was left as it is, since the whole header is S72 history.

## Shortcuts taken
- None.
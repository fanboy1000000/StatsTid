SWEEP-W1-REPORT

## What this pass did, in plain words

Wave 1 changed what payroll reads. Payroll now reads whether each person is on the flex scheme and which customary days off an institution has (for example 24 December). The customary-days editor also gained a hand-off to HR's worklist, the list of already-paid months and settled holiday years that a change may affect. Several code comments still described the system as it was before: "nothing reads this for pay yet", "the writer clips at the current month". The next implementer, the HR-facts writer (TASK-15012), will read exactly these files, so a stale comment there would mislead it.

This pass rewrites those comments so they say what is true now.
- One of them now states an honest limit. An HR-facts edit takes no pay-inputs lock, the database lock that makes a writer and payroll's recording of a month take turns. So an edit made while a month is being recorded is not serialised with that recording.
- The one code change removes a `today` input from the customs worklist writer. The writer stopped reading it when its month bounds moved from the calendar to the employee's actual export records (R-5a-80).
- Nothing a user sees changes. Every suite is green at master's counts.

## Base and commit

- `git checkout -B s150-w1-sweep master`. `git log --oneline -3` at the start:
  - `81b979eb` S150 merge: TASK-15011 + TASK-15011-T ...
  - `86d8d7e6` S150 TASK-15011-T (5a c3) ...
  - `e1247c58` S150 records ...
- Commit: `a8c5b5e7` "S150 W1 merge sweep: ..." on `s150-w1-sweep`. Not merged, not pushed.
- 14 files changed, 61 insertions and 56 deletions. Every file is on the brief's list. B6 was not touched.

## Items

Line numbers are where I found each remark on master (`81b979eb`).

**A1. `src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs:35-38`**
- Old: "<b>No pay machinery.</b> No calculation reads either fact yet, so these writes take no pay-inputs lock and no other advisory lock, land no row on HR's worklist, are not frozen into a month's proof and are not a payroll boundary (the facts live in their own table so that an edit is not an employee-profile change). The first reader brings all of that with it (R-21)."
- New: "<b>What pay reads.</b> Payroll reads each person's flex-scheme membership, read-only: a change of the resolved membership cuts the payroll month, is frozen into the month's proof and is compared by the pay-inputs recheck. The overtime regime is not read by pay yet. The facts live in their own table so that a regime edit is not a month boundary; only a change of the resolved membership is. The current limit: these writes take no pay-inputs lock and no other advisory lock and land no row on HR's worklist, so an edit committed while a month is being recorded is not serialised with the recording."
- Checked against the code:
  - payroll's `IEmployeeHrFactsReader` and `IsOnFlexScheme` (PeriodCalculationService.cs:2020);
  - `MembershipChangeDates`, merged at :2665-2673;
  - the recheck derives with the HR-facts rows (:2123-2150);
  - the PUT handler takes no advisory lock.

**A2. `src/Infrastructure/StatsTid.Infrastructure/EmployeeHrFactsResolver.cs:9-10`**
- Old: "No calculation reads either fact yet; the first reader brings their freezing into the month's proof, their place among payroll's boundary sources and the pay-inputs lock (R-21)."
- New: "Payroll reads the flex answer through its own read-only reader (<c>IEmployeeHrFactsReader</c>, in the payroll service): it picks the covering row by the same rule (the latest start wins), reads a null answer, or a day no row covers, as on, freezes the answer into the month's proof and cuts the month where the resolved answer changes. The overtime regime is not read by pay yet."
- This uses `<c>`, not `<see cref>`: Infrastructure does not reference the Payroll project.

**A3. `docker/postgres/init.sql:983`**
- Old: "Nothing reads this for pay yet."
- New: "Payroll reads this read-only and freezes into a month's proof, for each day, the one custom that counts (by precedence) with its paid mode; no pay arithmetic uses it yet."
- Checked against `ICustomaryDayReader.cs:5-15`.

**A4. `docker/postgres/init.sql:1032-1033`** (the brief said about 1029-1031)
- Old: "A separate table on purpose: as columns of employee_profiles every edit would be an employee-profile change, which payroll treats as a month boundary."
- New: "A separate table on purpose: payroll cuts a month where the resolved flex membership changes (it merges those dates with the profile dates), but a regime-only edit, or a NULL to explicit-on edit, is no boundary; as columns of employee_profiles every edit would be an employee-profile change, which payroll treats as a month boundary."

**A5.**
- `src/SharedKernel/StatsTid.SharedKernel/Segmentation/BoundaryDetector.cs:180-181`
  - Old: "The list also holds user_organisations start dates (transfers, ADR-040 D4): the payroll caller merges them in by ruling (no boundary kind of its own; TASK-14822's contract)."
  - New: "The list also holds user_organisations start dates (transfers, ADR-040 D4) and the dates where the resolved flex-scheme membership changes (ADR-043 D2): the payroll caller merges both in the same way, by ruling, with no boundary kind of their own, so such a cut is recorded as EmployeeProfileChange."
- `src/SharedKernel/StatsTid.SharedKernel/Segmentation/PeriodPlanner.cs:635-637`
  - Old: "It also holds the <c>user_organisations</c> start dates (transfers, ADR-040 D4), which the payroll caller merges in by ruling (no boundary kind of its own; TASK-14822's contract)."
  - New: "It also holds the <c>user_organisations</c> start dates (transfers, ADR-040 D4) and the dates where the resolved flex-scheme membership changes (ADR-043 D2), which the payroll caller merges in the same way, by ruling, with no boundary kind of their own, so such a cut is recorded as <see cref="BoundaryCause.EmployeeProfileChange"/>."

**A6. `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs`.** All three remarks are at the same lines as at `31f83eac`.
- :3054-3055 (`IntervalActivationKeyAsync` summary)
  - Old: "organisation date (joined to the profile dates) and employment start)"
  - New: "organisation date (joined to the profile dates, as are the membership change dates) and employment start)"
- :3115-3117 (`ReadConfigVersionDatesAsync` summary, "The runs")
  - Old: "and at its interior transfer dates (the <c>user_organisations</c> start dates, merged into the same list by <see cref="BuildPlanWithHistoriesAsync"/>; a transfer changes no override key, so its cut only re-reads an unchanged one)."
  - New: "and at its interior transfer dates and membership change dates (the <c>user_organisations</c> start dates and the days the resolved flex-scheme membership changes, merged into the same list by <see cref="BuildPlanWithHistoriesAsync"/>; neither changes an override key, so such a cut only re-reads an unchanged one)."
- :3178-3180 (the `overrideCuts` remark)
  - Old: "The list also holds the transfer dates (user_organisations), merged in by BuildPlanWithHistoriesAsync; a transfer changes no override key, so its cut only re-reads an unchanged one."
  - New: "The list also holds the transfer dates (user_organisations) and the days the resolved flex-scheme membership changes, both merged in by BuildPlanWithHistoriesAsync; neither changes an override key, so such a cut only re-reads an unchanged one."
- Left alone, as instructed: the pay-inputs recheck remark's parenthetical (about :2131-2136).
- Also left alone, because it is still true: the local-profile activation "intervals" paragraph (:2926-2934). Those intervals are cut at the organisation dates directly (:2985-3001), not at the merged list, so membership dates do not cut them.

**A7. Test docstrings (comments only)**
- `tests/StatsTid.Tests.Unit/Payroll/MembershipRecheckTests.cs:144`
  - Old: "(observed, with <c>stayer</c> day-after fact the only other red)"
  - New: "(observed, with <c>stayer</c> day-after fact the only other red among the three membership unit classes run)"
- `tests/StatsTid.Tests.Unit/Payroll/MembershipBoundaryFreezeTests.cs:236-238`
  - Old: "L-17 also reddens two timeline-builder facts that have a change on the window's first day. The piece assertion is held by any freeze that gave the context piece the new value."
  - New: "among the three membership unit classes run, L-17 also reddens two timeline-builder facts that have a change on the window's first day. A freeze that gave the context piece the new value fails the piece assertion (a reasoned red, not a run one)."
  - The restored wording is the one at `72204ecd`: "a freeze that gave the context piece the new value fails the piece assertion".

**B1. `src/SharedKernel/StatsTid.SharedKernel/Events/CustomaryDayChanged.cs:4-5`**
- Old: "(create, withdraw, reinstate)"
- New: "(create, withdraw, reinstate, void)"
- The `Action` doc at :22 already names VOIDED.

**B2. `src/SharedKernel/StatsTid.SharedKernel/Events/BackdateWorklistRowCreated.cs`**
- Trigger-event list, at :59-60:
  - Old: "... or <c>LocalAgreementProfileChanged</c>."
  - New: "... or <c>LocalAgreementProfileChanged</c>, and for <c>CUSTOMARY_DAY_CHANGE</c> the write's own <c>CustomaryDayChanged</c>."
- Effective-from list: a new item after :81.
  - New: "<c>CUSTOMARY_DAY_CHANGE</c>: the write's first reached day, one value for every row the write lands."
- Checked against `WriteForCustomaryDayChangeAsync`: `new WorklistTrigger(CustomaryDayChange, eventId, firstDay[0], actorId)`, one trigger for all rows.
- `HR_FACTS_CHANGE` was not added.

**B3. R-5a-90: the one signature change.** See the next section.

**B4. `src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeProfileEndpoints.cs:1792-1796`**
- Old: "Every exported month the closed range reaches, from today, open-ended (the writer clips at the current Copenhagen month): in practice the current month when payroll has already recorded it. Trigger PROFILE_CHANGE, naming the soft-delete event. The retired scheduled rows lie after today and reach no exported month. No settled-year call (not in B-4)."
- New: "Every exported month the closed range reaches, from today, open-ended: every exported month from today's month on, including one exported ahead of the calendar (R-5a-80). Trigger PROFILE_CHANGE, naming the soft-delete event. The retired scheduled rows lie after today, so every exported month they reach is in the same listing. No settled-year call (not in B-4)."
- Checked against `SelectExportedMonthsAsync` (HrBackdateWorklistRepository.cs:1359-1388): open-ended means `hi = DateOnly.MaxValue`, bounded only by the export records.

**B5. `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2360-2370`, `ActiveSettlement`**
- The two `<summary>` blocks are now one. It opens: "The ACTIVE settlement of one (type, year) tuple, as the worklist sees it. <c>SettlementBoundaryDate</c> is the valuation boundary ... (⇒ the date predicate flags conservatively)."
- That sentence is followed by the second block's text, unchanged.

**B6.** Not touched (`shortcut(QUAL-BF-013)` and its register row).

**B7. `tests/StatsTid.Tests.Regression/Worklist/CustomaryDayWorklistTests.cs:269-270`**
- Old: "...not up to the end of the current month; and it lists nothing for a month that was never exported."
- New: "...not up to the end of the current month. A month that was never exported is never listed, by construction: rows come only from the employee's export records, so no fact here pins it."

## B3 in detail

**The writer** (`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs`):
- `DateOnly today,` was removed from the signature of `WriteForCustomaryDayChangeAsync` (master :2099).
- There was no `<param name="today">` tag. The doc referred to the parameter in a sentence of the "One connection" paragraph (master :2085-2086): "<paramref name="today"/> is not read: the days examined are bounded by the employee's exported months, not by the calendar (R-5a-80)." I removed that sentence. Its content is already in the "Which days" paragraph: "No clock bounds them: a month can be exported before it begins (R-5a-80)."

**Callers.** There are four, all in `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs`. No test calls the writer directly. The `today` argument was removed from each:

| Route | Call site (master) | `today` read (master) | What happened to the read |
|---|---|---|---|
| create | :162-163 | :110-111 | Removed. `today` had no other use in the handler. |
| withdraw | :252-253 | :200-201 | Removed. `today` had no other use. |
| reinstate | :369-370 | :297-298 | Removed. `today` had no other use. |
| void | :447-448 | :406-408 | **Kept**: it feeds `if (current.ValidFrom <= today)` at :435. |

- The three "the worklist's export clip" remarks went with their reads.
- The void's remark (:406-407) now reads: "The business date, read once for the whole write (PAT-028): the "not yet started" check compares against it."
- The `TimeProvider timeProvider` parameter of the create, withdraw and reinstate handlers (master :101, :188, :282) only fed the removed reads, so I removed it too. The void's parameter (:397) stays. This is a declared deviation, below.
- `using StatsTid.SharedKernel.Calendar;` is still used by the void.

## Gate

Every build and test ran inside the shared lock through `c3-locked.sh`, one at a time, in the foreground. Each lock was taken after 0 s. There was no MSB4166. `dotnet build-server shutdown` ran after the last run.

| Check | Result |
|---|---|
| `dotnet build StatsTid.sln -m:2` | 0 errors / 146 warnings. None is in a changed file. |
| Unit | 2051 / 2051 |
| DemoSeed | 180 / 180 |
| Regression `Category!=Docker` | 186 / 186 |
| GOLDEN-CHECK (`git diff --stat master -- <the goldens paths, 99-demo-seed.sql, DrawFingerprintTests.cs>`) | empty |
| `git diff --stat` | the 14 listed files only |
| `git grep -n "worklist's export clip" -- src` | prints nothing |
| `tools/generate_db_schema.py --check` (extra: init.sql comments changed) | in sync, 74 tables |
| `tools/check_docs.py` (extra) | all hard checks passed; 33 shortcuts, all registered |

No test expectation was changed. Only the three docstrings in A7 and B7 changed in test files.

## Brief contradictions

1. **B3, "its `<param>` doc".** There was no `<param name="today">` tag; there was a `<paramref name="today"/>` sentence (HrBackdateWorklistRepository.cs:2085-2086 on master). I removed that sentence, as described above.
2. **A2, "the same 'latest covering row wins, null reads as on' rule".** Only part of that rule is shared.
   - The covering-row choice is the same on both sides.
   - The Backend resolver returns a null flex answer as null ("not recorded", EmployeeHrFactsResolver.cs:34). Reading null as on is payroll's rule only (`IsOnFlexScheme`, PeriodCalculationService.cs:2035).
   - So I wrote "picks the covering row by the same rule ... reads a null answer ... as on". The remark does not claim that the resolver itself reads null as on.
   - The two sides also differ on VOIDED rows: see Found, not fixed (1).
3. **A6, the first remark (:3054-3055)** was incomplete, not false. It lists what `CandidateSegmentStarts` holds. As asked, I added the membership dates to its parenthetical, which is true because the merged list feeds `CandidateSegmentStarts` (:2845).
4. **Line drift only:**
   - A4 is at 1032-1033, not 1029-1031.
   - PeriodPlanner is at 635-637, not 634-637.
   - B4 is at 1792-1796, not 1791-1796.
   - B5 is at 2360-2370, not 2362-2372.

## Declared deviations

1. **The `TimeProvider timeProvider` handler parameter was removed from create, withdraw and reinstate** (CustomaryDayEndpoints.cs master :101, :188, :282).
   - Once the `today` reads went, the parameter fed nothing in those handlers.
   - It is resolved from dependency injection, so removing it changes no request binding, no OpenAPI shape and no behaviour.
   - The brief does not list it. Reverting means adding back one line per handler.
2. **"TASK-14822's contract" was dropped** from the two A5 sentences I rewrote. This follows the brief's rule against naming task ids in code comments.
3. **"(R-21)" was dropped** from A1 and A2. It supported the sentence "the first reader brings all of that with it", which is no longer true: the reader arrived, and the lock and the worklist row did not come with it.
4. **Two short lines** were left rather than reflowing untouched text:
   - PeriodCalculationService.cs ":3056 start), so the read is one the";
   - MembershipBoundaryFreezeTests.cs, the "L-15 ..." line.
   - This is cosmetic only.

## Found, not fixed (other false or stale text; reported, not edited)

1. **VOIDED HR-facts rows are not skipped by the Backend reads.**
   - `docker/postgres/init.sql:1047-1049` (HEAD) says a VOIDED `employee_hr_facts` row "every reader skips".
   - Payroll's `PostgresEmployeeHrFactsReader` does filter `status = 'ACTIVE'`.
   - The Backend `EmployeeHrFactsRepository` does not:
     - `GetCoveringAsync` (:34, SQL :40);
     - `GetLiveAsync` (:54, SQL :59);
     - `LockReturningLiveAsync` (:74).
   - It is latent today, because nothing writes VOIDED to this table.
   - It becomes live when the HR-facts writer gains a void (TASK-15012):
     - the GET would show a voided row's answer;
     - a voided open row and an active open row could both have `effective_to IS NULL`, because `idx_employee_hr_facts_live` covers ACTIVE rows only.
   - Suggested for TASK-15012's brief. Severity estimate: Medium once a void exists.
2. **SKEMA_SAVE is missing from both remark lists** in `BackdateWorklistRowCreated.cs`: the trigger-event list (:53-61 HEAD) and the effective-from list (:62-85 HEAD).
   - `WorklistTrigger`'s own doc (HrBackdateWorklistRepository.cs:46-48 and :84-85) already gives both: the save's `EntitlementBalanceRevalued`, and the first day of the settled year.
   - B2 was scoped to CUSTOMARY_DAY_CHANGE, so I did not add them.
3. **`tests/StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:21`.** The class doc says "the open-ended case clips at the CURRENT month". That has been false since R-5a-80: the open-ended case now runs through the employee's latest exported month. This is a comment only, and the file is not on the list.
4. **`HrBackdateWorklistRepository.cs:2109`, the `shortcut(QUAL-BF-013)` upgrade trigger.** It reads "when the stage-1 customs reader (TASK-15013) can say which custom wins a day and a re-deriving customs writer (TASK-15051) ...".
   - With TASK-15013 merged, payroll's `CustomaryDayPrecedence.Select` already says which custom wins a day (ICustomaryDayReader.cs:8-9), so the first half of the trigger is met.
   - The TASK-15051 half is not met.
   - B6 says not to touch the marker. The register row may want a note.
5. **The PeriodCalculationService.cs recheck remark (about :2131-2136).** Its parenthetical says the customary-day and HR-facts writers join the lock "in TASK-15011 and TASK-15012". The TASK-15011 half is now true. I left it untouched, as instructed.

## Not built / not checked

- **Docker-gated tests were not run locally** (Regression `Category=Docker`, including `CustomaryDayWorklistTests`). The only change in code they reach is the removed `today` argument, which the writer did not read. They are CI-verified, not green.
- **No new test for B3.** The parameter was never read, so removing it changes no observable behaviour. A RED-first test cannot exist for it, and the compiler checks all four call sites.
- **I did not read the Fable or Codex review texts** behind the items (NOTE 1, the cycle-3 NOTEs). I worked from the brief and checked each claim against the code.

## Shortcuts taken

None.

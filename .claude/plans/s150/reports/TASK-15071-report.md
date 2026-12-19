TASK-15071-REPORT

**In plain terms.** HR's follow-up list ("Opfølgning") shows which months already sent to payroll may now be out of date after a backdated change. Under the old weekly settlement (F1), a month also paid the first days of the next week, so the list had three week rules:
- a change near a month's end also flagged the next month;
- reopening a month flagged the next, already-exported month (`PRIOR_MONTH_REOPENED`);
- an agreement change on any day but a Monday was marked "blocked" (`QUAL-209`).

Since TASK-15070, payroll pays each month on its own days only, so all three rules were wrong. After this commit:
- a change flags exactly the exported months its own dates fall in;
- a reopen flags nothing;
- no row is blocked.

The central agreement settings `HasOvertime`, `HasMerarbejde` and `NormModel` may now change on any day. The weekly norm (`WeeklyNormHours`) keeps its Monday rule until an expert rules on ADR-043 provisional item 18.

One thing given up, on purpose: the "blocked" machinery stays in place with nothing that can trigger it. Removing it changes the API and the screen, so it moves to TASK-15092, per the owner's answer to OQ-W3-1.

Commit `952174d9` on branch `worktree-agent-aedc89624cee97f77`. Not merged.

## First action
- The worktree was at `5b557e1e` (the S149 close), behind local master `f31d9397`. I fast-forwarded it.
- No anchor moved: `git diff --stat 11b47f84 f31d9397` over all eight files I touch is empty. Every cited line matched; differences are noted under "Brief contradictions".

## What changed (8 files, +91 / −409)
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aedc89624cee97f77\src\Infrastructure\StatsTid.Infrastructure\HrBackdateWorklistRepository.cs`
  - **Deleted:** the `PriorMonthReopened` constant (master `:161-169`) and its place in `IsKnown` (`:266`); `RecalcBlockedAgreementMidWeek` and `IsStrictlyInsideMonth` (`:505-528`); the retired kind's arm (`:546-548`); `IsAgreementChangeInsideSettledWeek` (`:564-585`); `SettlingMondayAfter` and `NextMonthReachOfReopen` (`:704-750`); `WriteForPriorMonthReopenedAsync` (`:1517-1563`).
  - **Changed code:** `RecalcBlockedByForTrigger` now has an `AgreementCodeChange => null` arm (now `:480-501`); the selection's upper bound is `toExclusive ?? DateOnly.MaxValue` (`:1366`); the customs hand-off starts examining at the earliest exported month's first day (`:2085`) and its one-day selection ends at `day + 1` (`:2221`).
  - **Remarks:** see "The remarks" below.
- `...\src\Backend\StatsTid.Backend.Api\Endpoints\ApprovalEndpoints.cs`: the hook's call and remark (`:2175-2195`) are gone, and so is its injected `HrBackdateWorklistRepository worklistRepo` parameter with its remark (`:1889-1890`).
- `...\src\Backend\StatsTid.Backend.Api\Endpoints\EmploymentDateEndpoints.cs`: the Monday line is gone (`:1001`); the remark at `:968-972` is rewritten.
- `...\src\Infrastructure\StatsTid.Infrastructure\AgreementConfigRepository.cs`: `ChangedMondayOnlyFields` keeps `WeeklyNormHours` only (`:736-742`); its summary is rewritten whole (`:727-735`); the publish remarks at `:437-438` and `:455`, the `RequireMondayForChangedFields` remark (`:1029-1031`) and the shortcut (`:1037`) are updated.
- `...\src\SharedKernel\StatsTid.SharedKernel\Events\BackdateWorklistRowCreated.cs`: remarks only (`:8-9`, `:26-27`, `:50`, `:53-54`, `:69-71`, `:75`). Members and registration are unchanged, and the G1 golden does not move.
- `...\src\Backend\StatsTid.Backend.Api\Contracts\BackdateWorklistResponses.cs:15-16` and `...\Endpoints\BackdateWorklistEndpoints.cs:23-26`, `:271-272`: comment lines only (W3-4).
- `...\tests\StatsTid.Tests.Unit\Worklist\BackdateWorklistDerivationTests.cs`: four facts deleted under W3-2 (listed below).

## The reach as built
Every reach now selects exactly the exported months that hold one of the change's own days. Open-ended changes still run through the latest exported month (R-5a-80), and each trigger still carries the real change date.

| Hand-off | Example | Before | After |
|---|---|---|---|
| Dated write (`WriteForExportedMonthsAsync`; also the end-date interval and the config hand-off, which share `SelectExportedMonthsAsync`) | Tue 29 Sep 2026, bounded at 1 Oct | bound widened to Mon 5 Oct: **September and October** | **September only** |
| Config publish | OK24 dated Mon 5 Jan 2026 (reaches `[5 Jan, 1 Apr)`) | January to April | January to March |
| Customs (`ExportedMonthsSelectedBy`, `:2213-2223`) | custom on Tue 31 Mar 2026 | `[1 Mar, Mon 6 Apr)`: **March and April**; with only April exported, examination began Mon 30 Mar | **March only**; with only April exported, examination starts 1 April and nothing is listed |
| Start date set from none | set to Tue 30 Jun 2026, July the earliest exported month | from Mon 29 Jun (EffectiveFrom 29 Jun), widened: **July listed** | from 1 Jul to 30 Jun is empty: **nothing listed**, since no July day changes |

For the start date, when June is exported, June is listed with EffectiveFrom 1 June (the same as before, because June 2026 opens on a Monday).

Why no next month is reached any more: a change inside month M can still alter M's closing flex balance, which the exported M+1 opened on. That link is handled when HR recalculates M: a correction that changes M's closing names M+1 (Q7 (b)'s closing test, kept by W3-7). The worklist does not need to list M+1 for it.

## The reopen
The reopen now runs, in order:
1. the leader arm's tree advisory, drift guard, `unit-org-` lock and in-lock re-check (`:2046-2068`);
2. the approval row `FOR UPDATE` (`:2084-2089`);
3. the payroll-export lock read, answering 409 `payroll-locked` for an exported month (`:2095-2116`);
4. the conditional status transition (`:2129`);
5. the approval audit (`:2135`);
6. the `PeriodReopened` outbox event (`:2155`);
7. the ADR-026 audit row (`:2161-2171`);
8. the commit (`:2173`).

No worklist row is written, and no lock was added or reordered. A reopen cannot make an exported later month stale: the flex chain needs M's export record (`FlexLedgerOpening.cs:23-24`, case 4a), and a month with a record cannot be reopened (step 3).

**R-5a-94's class.** The hook's insert into `hr_backdate_worklist`, whose `employee_id` references `users`, took `FOR KEY SHARE` on the person's `users` row. That is the side that met the users PUT's `FOR UPDATE` drift guard. The reopen now writes only `approval_periods` (status only), `approval_audit` (no FK to `users`, `init.sql:1084`), `outbox_events` (`:59`) and `audit_projection` (FK to `organizations` only, `:2853`). It reads `users` without a lock (`ReportingLineRepository.cs:822`). So the reopen/users-PUT pair leaves the class. The class keeps the on-behalf Skema save (R-5a-85), the users PUT and the HR-facts writer. No cure was built; that stays with the owner's open question.

**A stored trigger of the retired kind.** It would read normally: the kind is a free string in the JSON and on the event. It derives no block (default arm, `:500`). The API returns it as stored (`BackdateWorklistEndpoints.cs:366-367`). The screen shows its label until TASK-15075 removes it, then the raw kind (`WorklistList.tsx:112`). Resolving it and appending to its row both work. Only a new write of that kind is refused (`ValidateTrigger` → `IsKnown` false). Nothing built.

## The block
- `RecalcBlockedByForTrigger` returns null for every kind, so `RecalcBlockedBy` returns `[]` for every row.
- `ResolveAsync`'s refusal of RECALCULATED (`:2403-2405`) can no longer fire. Every resolution stamps `{}`, and rows stamped earlier keep their ids.
- `IsStrictlyInsideMonth` is deleted with the arm it served (W3-9), and its unit fact with it.

## The Monday rule
- **Left:** `WeeklyNormHours` only, in all three layers: the central publish here, `PositionOverrideRepository.cs:716-720` (unchanged) and the local profile (ADR-017 D9a, unchanged).
- **Premise verified in the code at `f31d9397`** (I did not have TASK-15073's report): the engine reads `NormModel` per day from that day's own piece (`MonthlyTimelineCore.cs:335-345`). Nothing under `src/RuleEngine` reads `HasOvertime` or `HasMerarbejde`. `NORM_CHECK_WEEKLY` stays an aligned window until item 18 is ruled (`RuleRegistry.cs:33-38`).
- QUAL-BF-007's comment as rewritten, verbatim (`AgreementConfigRepository.cs:1037`):
  `// shortcut(QUAL-BF-007): the Monday rule for the weekly norm (A-16, ADR-017 D9a); upgrade when ADR-043 provisional item 18 is ruled`
- The editor shows the server's refusal and keeps no field list of its own, so no frontend change is needed for this.

## The remarks
The carry's lines, re-anchored (master line, with TASK-15030's line in brackets):
- `HrBackdateWorklistRepository.cs:64` (`:64`) and `:163` (`:162`): deleted with the retired kind.
- `:710` (`:693`) and `:734` (`:717`): deleted with their methods.
- `:1500` (`:1454`): rewritten, now `:1358-1359`.
- `ApprovalEndpoints.cs:2176` (`:2158`; R-D96's `:2177-2190`): deleted with the hook.
- `AgreementConfigRepository.cs:734`: covered by the whole rewrite at `:727-735`.
- `EmploymentDateEndpoints.cs:970`: rewritten, now `:968-972`.

Other remarks in `HrBackdateWorklistRepository.cs` (master line → now):
- **Deleted:** `:32-33`; `:36-38` (now `:35`); `:148-149` (now `:139`).
- **Rewritten:**
  - the trigger's `EffectiveFrom` items, `:55-61` → `:52-57` and `:73-74` → `:64-65`;
  - `:98` → `:89`;
  - `:318-319` → `:297-298`;
  - `:431` → `:410`;
  - the derivation summary, `:474-490` → `:453-460`;
  - the class remark on the widening and the reopen hook, `:1121-1131` → `:990-991`;
  - `:1455-1461` → `:1315-1321`;
  - `:1480-1481` → `:1339-1341`;
  - `:1564` → `:1373`;
  - `:1666-1667` → `:1475-1476`;
  - `:1979-1981` → `:1788-1790`;
  - `:2191-2196` → `:2000-2004`;
  - `:2273-2275` → `:2082-2084`;
  - `:2406-2407` → `:2215-2216`.
- **Outside the census patterns:** the end-date interval's reason (`:755-757` → `:624-626`). It said the end date "decides which month pays a leaver's last partial week", which was F1's reason. It now says the end date is the day the leaver's flex balance closes (the LEAVER exit, ADR-043 D6). The +1 day is still needed.

## The censuses (before → after, all under the brief's commands)
1. **Retired identifiers in `src`:** 42 → 1. The one left is `WeeklyContext.cs:24`, TASK-15076's.
2. **F1 remarks:** 61 → 2. Both name `QUAL-209` as history and are true: `HrBackdateWorklistRepository.cs:459` (ids stamped on rows resolved earlier) and the granted `BackdateWorklistEndpoints.cs:24`.
3. **The Monday rule's readers and writers:** 126 → 121.
   - Changed by me: `AgreementConfigRepository.cs:530`, `:732-733`, `:986`, `:1032`, `:1035`.
   - Expected and unchanged (data carriers, the engine's per-day `NormModel` read, the vocabulary): the remaining 116 — the config's DTOs, endpoints, repository reader/writer, events, entities and compiled configs; `MonthlyTimelineCore` ×4, `NormCheckRule` ×2, `RuleRegistry`; `DailyNormCalculator.cs:309`; `PeriodCalculationService.cs:351`; `ProfileAlignmentValidator.cs:217`; `PositionOverrideRepository.cs:718`.
   - Nothing generated. No other writer applied the rule to the three fields.
4. **Frontend:** 37, unchanged, all TASK-15075's: `WorklistList.tsx:47-48`, `:104`, `:117-121`, `:351`, `:428` and its two test files. `api-types.ts:5914`, `:5944` are generated; the contract is unchanged, so no REGEN.
5. **Tests:** the same 29 files, classified under "The failing tests" below. One file the pattern misses is listed there too.
6. **`PayInputsLock.Acquire`:** 31 lines → 31 lines (23 exclusive + 3 shared code sites + 5 remarks), unchanged.

**RETIRE-CHECK, my share:** `SettlingMondayAfter`, `PRIOR_MONTH_REOPENED`/`PriorMonthReopened` and `WeeklyContext` have no hit in `src/Infrastructure` or `src/Backend`. My four terms remain only in:
- TASK-15075's: `WorklistList.tsx` and its test;
- TASK-15076's: `WeeklyContext.cs` and `WeeklyContextTests.cs`;
- TASK-15071-T's: `ReopenFlagsNextMonthTests.cs`, `SkemaCellClearPayrollTests.cs`, `BackdateWorklistResidualDerivationTests.cs` (7 `WeeklyContext` hits).

## The failing tests (for TASK-15071-T)

**Unit, run locally: 15 red, all expected.**
- `BackdateWorklistDerivationTests`, 4 reds: `RecalcBlockedByForTrigger_April2026_KindByDateMatrix` (day 1 and day 15 rows), `RecalcBlockedBy_Row_IsASet_SortedDistinct`, `RecalcBlockedBy_FactoredOverload_EqualsRowOverload_OnTheSameData`. They expect `QUAL-209` and now get null or `[]`.
- `BackdateWorklistResidualDerivationTests`, 10 reds: the three `AgreementChange_*` facts, `KnownDrift_QUAL210_*` and six `ResidualMatrix_*` rows. Same cause.
- `WorklistTriggerKindsTests.ConfigPublished_KnownAndDerivesNoBlock`, 1 red at `:39`: it expects `QUAL-209` for the agreement-kind control.

**Docker, predicted red (CI-pending, not run).**
- **Reopen:** `ReopenFlagsNextMonthTests.Reopen_ApprovedNotExportedSeptember_OctoberExported_WritesOctoberRow_PriorMonthReopened_Unblocked` and `…_OctoberAndNovemberExported_WritesOctoberOnly` (no row written); `SkemaCellClearPayrollTests.ClearAfterPriorMonthReopen_NextMonthFlagged_ExportUntouched` (the count at `:253-258`).
- **Widening gone:**
  - `HrBackdateWorklistRepositoryTests.WriteForExportedMonths_SelectsMonthsIntersectingInterval_OneRowPerMonth_BaselineHashPerRow` (two rows, no April);
  - `…WriteForExportedMonths_BackdateTue29Sep_BoundedAt1Oct_FlagsSeptemberAndOctober`;
  - `CustomaryDayWorklistTests.BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`;
  - `EmploymentWindowHandOffTests.StartSetFromNoneToTue30Jun2026_JulyExported_ListsJuly_EffectiveFromMon29June`;
  - `WorklistResidualBlockTests.Get_ContextDayAgreementChange_OnNextMonthsRow_RecalcBlockedByResidual`;
  - **`ConfigPublishHandOffTests.Ok24PublishMonday5January2026_ListsJanuaryToApril_NotMay` (not in the brief's census).**
- **Block gone:**
  - `HrBackdateWorklistRepositoryTests.WriteForExportedMonths_AppendOnOpenRow_…` (`:273`), `Resolve_Recalculated_OnBlockedRow_ThrowsRecalcBlocked_WritesNothing`, `Resolve_HandledManually_OnBlockedRow_StampsBlockSetOnRowAndEvent`;
  - `BackdateWorklistEndpointTests` (its setup row no longer blocks): `Get_WithEmployeeId_GlobalAdmin_ReturnsTypedRow_…`, `Resolve_MissingIfMatch_428_…`, `Resolve_ExportedMonth_AsRecalculated_…_GlobalAdmin409Blocked_…`, `Resolve_ExportedMonth_AsHandledManually_…_StampsBlockSet`, `Resolve_ExportedMonth_AsRecalculated_MixedRoleHrWithGlobalAdminScope_…`;
  - `WorklistResidualBlockTests.Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin409_BlockedByResidual`.
- **Monday rule:** `ConfigDateValidationTests.MidWeekDateForWeekReadField_RefusedWithNearestMondays`, arm 2 (`:427`): a mid-week `HasOvertime` change now publishes.

**Test lines deleted under W3-2** (`BackdateWorklistDerivationTests.cs`, master lines; 15 test cases, so Unit 2566 → 2551). `[A]` means the removed member was what the fact asserted.
- `:37-48` · `IsStrictlyInsideMonth_January2026_Fenceposts` (6 rows) · the month fencepost on 1, 2, 15 and 31 Jan, 1 Feb and 31 Dec · `[A]`
- `:482-484` · the section header "the two pure date helpers (R5(a), R5(c))" · no fact left under it
- `:485-511` · `SettlingMondayAfter_MondayAfterTheWeekHoldingTheLastDay` (4 rows) · 28 Sep→28 Sep, 1 Oct→5 Oct, 1 Apr→6 Apr, 1 Jan 2027→4 Jan 2027 · `[A]`
- `:512-545` · `NextMonthReachOfReopen_OpeningMondayWhenNextMonthStartsMidWeek_ElseNull` (4 rows) · Sep 2026→(Oct, 28 Sep), Dec→(Jan 2027, 28 Dec), May→null, Jan 2027→null · `[A]`
- `:546-561` · `NextMonthReachOfReopen_MidMonthPeriodStart_NormalisesToTheMonth` · 15 Sep→(Oct, 28 Sep) · `[A]`

## Measured
- Build: full compile 59 s, 0 errors, 145 warnings (unique: CA2100 114, CS0108 1, CS0618 1), equal to the baseline. A second, incremental build was 0 errors.
- Unit: 2536 passed / 2551 total (15 red, listed above).
- DemoSeed: 203 / 203.
- Regression `Category!=Docker`: 220 / 220.

## Brief contradictions
1. **The test census (brief item 5) misses `ConfigPublishHandOffTests.cs`.** Its header (`:38-39`) and `Ok24PublishMonday5January2026_ListsJanuaryToApril_NotMay` rely on the widening without any of the census words.
2. **W3-22 gives TASK-15071-T "the reopen-row assertions left in the two shared files"** (`PriorMonthExportRaceTests`, `ReplayFrozenInputsTests`). At `f31d9397` neither file asserts any worklist row. The reopen-row assertions are in `ReopenFlagsNextMonthTests.cs` and `SkemaCellClearPayrollTests.cs:253-271`.
3. **The hook is not only `ApprovalEndpoints.cs:2175-2195`.** Its injected parameter and remark sit at `:1889-1890`. See "Declared deviations".

## Declared deviations
1. **`ApprovalEndpoints.cs:1889-1890` removed** (the `worklistRepo` parameter and its "reopen hook" remark). This is outside the authorized range, but the parameter existed only for the hook. Leaving it would leave an unused injection with a false remark.
2. **An explicit `AgreementCodeChange => null` arm, with its reason, instead of deleting the arm** (contract 3). The answer is identical. The switch states every kind (the precedent at master `:546-547`).
3. **W3-2 deletions take whole facts with their docstrings, attributes and section header**, beyond the cited ranges `:44-46`, `:499-509`, `:525-557`. W3-2 allows a whole fact when the removed member is its only subject.
4. **Ruled points as built:**
   - Needs a ruling 2 → W3-2, deletion only, as listed.
   - Needs a ruling 4 → W3-4, comment lines only: `BackdateWorklistResponses.cs:15-16`, `BackdateWorklistEndpoints.cs:23-26`, `:271-272`. No code token changed.
   - Needs a ruling 5 → W3-5, narrowed.
   - Contract 1's and contract 3's proposals built as proposed. `IsStrictlyInsideMonth` goes (W3-9).

## Not built / not checked
- No tests written; that is TASK-15071-T's pass.
- Every Docker fact above, and the executable lock census (`PayInputsLockCensusTests` is Category Docker, `:66`), are CI-pending. Locally the census is the grep.
- Retiring the block mechanism and the contract's `recalcBlockedBy`: TASK-15092 (OQ-W3-1 = (b)).
- The screen (`WorklistList.tsx`) and the Danish Monday refusal text: TASK-15075 and "Told 5".
- TASK-15073's and TASK-15070's reports were not in my inputs; I verified the premise from the code instead.
- Register and doc rows (O-8): Orchestrator-only.
- The unreachable `if (hi <= lo)` guard at `HrBackdateWorklistRepository.cs:1367` (unreachable before too) is left as it was.

## Found, not fixed
1. **The block mechanism's census for TASK-15092 (R-D96):** 55 hits, plus related members the pattern does not match.
   - **`docker/postgres/init.sql` (8):** the column (`:5250`); the paired CHECK on the fresh table (`:5277-5278`) and in the legacy block (`:5347-5348`); the legacy `ADD COLUMN` (`:5334`); a remark (`:5312`); the migration-ledger text (`:5354`).
   - **`BackdateWorklistResponses.cs` (9):** the trigger DTO member (`:33`), the row DTO members (`:63`, `:72`) and the resolve response member (`:96`); remarks at `:14`, `:41`, `:46`, `:49`, `:88`.
   - **`BackdateWorklistEndpoints.cs` (8):** the 409 `worklist-recalc-blocked` catch (`:269`); the stamp in the response (`:295`); the per-trigger and row derivations (`:366-367`, `:383`); the row stamp (`:392`); remarks at `:23`, `:50`.
   - **`HrBackdateWorklistRepository.cs` (28):** the derivation (`:480`, `:504-505`, `:514`, `:524`); the exception (`:414`, `:420`); the row record's stamp (`:376`); the SQL read and write of the stamp (`:1247`, `:1303`); the resolve's derive-and-throw (`:2403`, `:2405`); the row reader (`:2745-2746`, `:2771`); 14 remarks (`:158`, `:169`, `:185`, `:196`, `:210`, `:226`, `:238`, `:297`, `:352`, `:355`, `:453`, `:2363`, `:2365`, plus the derivation summary).
   - **`PeriodCalculationService.cs:187`, `:450` (2):** a different mechanism (payroll's plan refusal, `PayrollHostRecalcBlockedTests`), not the worklist's.
   - **Related, not matched by the pattern:** the stored event member `BackdateWorklistRowResolved.BlockedBy` (`Events/BackdateWorklistRowResolved.cs:48`; its G1 golden lines 17-18 carry `blockedBy`); its audit mapper (`BackdateWorklistRowResolvedAuditMapper.cs:37`); `WorklistResolveResult.BlockedBy` (repository `:393`, `:2425`); the 409 body's `blockedBy` (`BackdateWorklistEndpoints.cs:283`).
2. **`BackdateWorklistResponses.cs:48-49`** says a row resolved before S145 Stage B keeps QUAL-149/150. It is now incomplete, since rows resolved before W3 may carry QUAL-209. Low severity, and outside the W3-4 grant.
3. **Facts that now pass without proving anything** (for TASK-15071-T):
   - `BackdateWorklistEndpointTests.Resolve_ExportedMonth_Blocked_AsRecalculated_StaleIfMatch_Is412_Not409`;
   - `HrBackdateWorklistRepositoryTests.Resolve_Recalculated_OnBlockedRow_StaleVersion_ThrowsConcurrencyBeforeBlock`;
   - `…WriteForExportedMonths_BackdateBoundedAtMonday28Sep_DoesNotFlagOctober`;
   - `ReopenFlagsNextMonthTests …_OctoberNotExported_WritesNothing` and `…_May2026_JuneExported_WritesNothing`;
   - `ConfigPublishHandOffTests.PositionMatchEndsSunday29March_AprilNotListed` and `OrganisationMatchEndsSunday29March_AprilNotListed`.
4. **Test remarks now false:**
   - `ConfigPublishHandOffTests.cs:38-39`, `:215`, `:242`, `:408`;
   - `EmploymentWindowHandOffTests.cs:262`, `:285`;
   - `CustomaryDayWorklistTests.cs:161-168`, `:277`, `:322`;
   - `HrBackdateWorklistRepositoryTests.cs:111-150`, `:726`, `:1115-1200`.
5. **`SkemaCellClearPayrollTests` seeds an exported October over an unexported September by SQL.** Under the ledger's order rule (case 4b) the product can no longer reach that state.

## Shortcuts taken
None new. QUAL-BF-007 keeps its id with the narrowed text above. Its register row needs rewording at the merge; the file it names is unchanged.

## Gate results
1. Build: 0 errors; 145 warnings, equal to the baseline; no new rule id.
2. Unit 2536/2551 (15 expected reds, listed); DemoSeed 203/203; Regression non-Docker 220/220; lock census 23 exclusive / 3 shared, unchanged.
3. GOLDEN-CHECK: empty.
4. Scope check: `frontend docs docker tools src/Integrations src/RuleEngine src/Orchestrator` empty; under `src/SharedKernel` only `BackdateWorklistRowCreated.cs`; under `tests` only the W3-2 deletions.
5. `git grep -n "WeeklyContext\b" -- src/Infrastructure src/Backend`: empty.
6. Censuses: classified above.

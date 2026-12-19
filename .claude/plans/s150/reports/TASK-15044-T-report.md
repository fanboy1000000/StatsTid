*Saved verbatim by the Orchestrator on 2026-12-07, from the `test-qa` agent's report file (run on Opus, R-5a-138).*

TASK-15044-T-REPORT

## In plain words (for the PM)
TASK-15044 made payroll re-check, before it pays a month, that every earlier paid month was paid on the flex-scheme membership the person still has today. If HR has since changed that history, payroll stops and names the earliest month to fix ("the stale-month refusal").

This pass proves that with real months, end to end through payroll's own routes:
- **It names the right month** in every shape the refinement lists: the undo, simple, deep, late undo, interior-old, and a change inside the very first ledger month.
- **It never fires on a false alarm.** Correcting an employment date, changing only the overtime regime, or turning "not recorded" into an explicit "on" refuses nothing. A false alarm would stop pay for nothing.
- **It never leads to a dead end.** A month left with no working day is skipped, and the month after it is named instead, because correcting the empty month could change nothing. After each named month is corrected, pay goes through.
- **Two loose ends from the last review are closed.** An off-scheme July after a +5 June now gets a clear refusal; before, it crashed on a database rule. Re-sending an already-paid month no longer slips through as "nothing changed" while an earlier month is stale.

**What broke, and the repair.** Fifteen existing tests broke when TASK-15044 landed, all for one reason: their fake ledger rows carried no membership text, so the new check saw them as stale. Each now carries the text of its month's true history, and all fifteen are green again.

**How sure we can be.** Docker does not run on this machine, so every database test is "CI-pending". I ran them anyway on a throwaway local PostgreSQL 16 database: the 14 new ones, the 12 repaired ones and 246 neighbours, 272 in all, every one green. Each new test was also shown to fail when the code is deliberately broken in the one way it guards (a "mutation").

## First action
- Worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af3b11d54b7a60fe6`, branch `worktree-agent-af3b11d54b7a60fe6`.
- HEAD was **`588cc5a0`**, and `git status --porcelain` printed nothing (clean). `git log --oneline -3`: `588cc5a0` (TASK-15044), `567cadb1`, `5f3c14e7`. Local master is `567cadb1`, TASK-15044's own base, so no fast-forward was needed.

## Commits (on top of `588cc5a0`; not merged, not pushed; each signed `Co-Authored-By: Claude Opus 5.5`)
1. `efde53b6` the repair: the in-memory ledger seeds carry their month's stretches.
2. `6bc4ad77` `StaleMonthComparisonTests`: 12 Unit facts.
3. `80c4265a` `StaleMonthWalkTests`: 14 Docker facts; `FlexRecordingWorld.SaveMembershipAsync` takes the regime and a null answer; `FlexLedgerStaleChainHostTests.AssertStaleRefusal` made `internal` to share it.
4. `3c9c5cc4` `FlexLedgerRaceTests`: a docstring note that names the Docker reach of deviation 3's arm.
5. `d40909df` the 20 February hire fact relabelled F (its naming step fails on master).

## R-D62: the 15 reds, one cause, the repair
**Cause (before).** `InMemoryFlexLedgerReader.LedgerRecord` / `ClosedAt` (the Unit copy and the Regression copy in `FlexLedgerSeed.cs`) built ledger records with no `FlexMembershipStretches`. The walk now compares S, so the seeded month was named stale: `…was paid on the flex-scheme membership '(none)', but the person's membership history now gives '2026-03-01..2026-04-01 ON'`.

**Repair (after).** Both helpers set the stretches. The text is the month's true history: `DefaultStretches(month)` when the fixture has no HR-facts row (a Unit twin of `FlexLedgerSeed.DefaultStretches` added), or a text the fact passes. Each remark now names the stretches. Labelled `// S150 R-D62:`.

| Fact | Before | After |
|---|---|---|
| Unit `MembershipTimelineTests.FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne` | January named stale | Cases 3 and 4 seed January with the cut of their own rows (off from 12 January): `2026-01-01..2026-01-11 ON; 2026-01-12..2026-02-01 OFF`. Green. |
| Unit `MembershipRecheckTests.MembershipEditedBeforeTheMonth_…_NoLedgerRead` | January named stale at admission | January seeded with `2026-01-01..2026-01-11 ON; 2026-01-12..2026-01-19 OFF; 2026-01-20..2026-02-01 ON`. **Intent kept:** the edit comes after the calculation, so admission's walk passes and the pay-inputs recheck is still the refusal the fact names (`membership timeline row 2 differs`, no ledger read). No re-pin of its assertions was needed. |
| Unit `EmploymentWindowSegmentSkipTests.FlexCarry_PassesThroughNotEmployedMiddleSegment_Unchanged` | February named stale | Default (no HR rows). Green. |
| Docker `EmploymentWindowPayrollTests.TwoSpells_FlexDeltaCarriesThroughNotEmployedMiddleSegment` | March named stale | Default. Green on the cluster. |
| Docker `FrozenInputsSlotTests.Replay_ProjectionRowAbsent_LoadsFrozenInputsFromEvent_Succeeds` | named stale | Default. Green on the cluster. |
| Docker `ReplayFrozenInputsTests`: `Replay_AfterBackdateAtFrozenStart1Sep_ByteIdentical`, `Replay_After31AugContextFractionChange_ByteIdentical`, `Replay_RecordedEntryIdAbsent_RefusesReplayEntriesMissing`, `Replay_SupersededBoundRow_IsNotAbsent_ReplaysByteIdentical`, `Replay_TamperedEntryRow_RefusesEntriesDigestMismatch`, `Replay_TamperedAbsenceRow_RefusesAbsencesDigestMismatch`, `Replay_EvaluationModelChanged_RefusesReplayEvaluationModelChanged`, `Replay_V3ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged`, `Replay_V4ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged`, `Replay_ManifestWithoutPlanInputs_RefusesManifestWithoutFrozenInputs` | August named stale | Default. All 10 green on the cluster. |

- **On the local cluster:** all 12 Docker facts are red at `588cc5a0`, every one with the `'(none)'` diagnostic, and green at my tip. The class's other 5 facts are green both times.
- All 12 used "no HR-facts rows" (`TestFixtures.NoHrFactsRows`), so the default is their true history.

## Each fact

### Docker: `tests/StatsTid.Tests.Regression/Payroll/StaleMonthWalkTests.cs` (14; CI-pending)
Common fixture: HK, fraction 1.0, real Payroll host with the real Rule Engine and the real Backend (`FlexRecordingWorld`).
- Membership goes through the HR-facts writer; exports and corrections go through `/calculate-and-export` and `/recalculate`.
- Hours, approvals and employment dates are set by SQL, because no writer in these hosts sets them; an employment-date correction is that UPDATE.
- 7.40 h on every working weekday, none on a public holiday (1 January; 2, 3 and 6 April; 14 and 25 May 2026).
- Every weekday named was checked.
- Kind F means the fact fails on master `567cadb1`, where nothing compares stretches. Kind R means it holds on master and its red is the named plan mutation.

| # | Fact | Kind | Names / refuses nothing; derivation | Order of events | Red |
|---|---|---|---|---|---|
| 1 | `Undo_JuneNamesMay` (AC-2.10, REF:301; name contract) | F | **Names 2026-05.** May recorded `…2026-05-31 ON; 2026-06-01..2026-06-01 OFF` (exit 31 May `LEFT_SCHEME`, 3.00 forfeited, closing 0); after the undo May's window is `2026-05-01..2026-06-01 ON`. May's correction: closing 0 → 3.00, no exit; June then `CHAINED` 3.00 → 3.00. | off from 1 Jun → May exported (+3.00 on Tue 5 May) → "on" at 1 Jun (in place) → worklist lists May (`EXPORTED_MONTH`, `HR_FACTS_CHANGE`) → June 409 (no June record) → May's correction → June 200 | master: `expected 409, got 200` (June `CHAINED` 0). M-28 too. |
| 2 | `Simple_FebruaryExported_OffFromFirstMarch_MarchNamesFebruary` (REF:303) | F | **Names 2026-02.** February `2026-02-01..2026-03-01 ON`; today `2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF`. February's correction rewrites it; March then 200. | Feb exported → off from 1 Mar → March 409 → Feb's correction → March 200 | master 200; M-28 |
| 3 | `Deep_MarchAndAprilExported_OffFromFirstMarch_MayNamesFebruaryThenMarchThenApril` (REF:304; M-26's fact) | F | **May names 2026-02, then 2026-03, then 2026-04; then May exports `OFF_SCHEME` `CHAINED` 0 → 0, `2026-05-01..2026-06-01 OFF`.** S = January (R16: the change lands on months other than S). | Jan–Apr exported (all 0) → off from 1 Mar → May 409 Feb → Feb corrected → May 409 Mar → Mar corrected → May 409 Apr → Apr corrected → May 200 | master 200; **M-26: names 2026-04 (expected 2026-02)** |
| 4 | `LateUndo_MayWithTheExit_JuneAndJulyExported_OnSavedAtFirstJune_AugustNamesMay` (REF:305; deviation 2 end to end) | F | **August names 2026-05 (S included); a correction of July (recorded) also names 2026-05.** | off from 1 Jun → May (exit), June, July (`OFF_SCHEME`) exported → "on" at 1 Jun → August 409 → July's correction 409 | master 200 / 200; M-26 (names 2026-07); M-28 |
| 5 | `InteriorOld_FebruaryMarchAprilAtPlus30_OffTenthToNineteenthFebruary_MayNamesFebruary_ThenInOrder` (REF:306; **M-26's unique red**) | F | **May names 2026-02.** February's correction settles the 9th: exit (9 Feb, `LEFT_SCHEME`), forfeited 30.00, closing 30.00 → 0, text `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON`. Then **2026-03**, then **2026-04** by their links (recorded `CHAINED` 30, now 0); then May 200 `CHAINED` 0. S = January. | Jan (0), Feb (+5.00 on 2, 3, 4, 5, 6 and 9 Feb = +30), Mar, Apr exported (+30) → off 10 Feb, on 20 Feb → May 409 Feb → … → May 200 | master 200; **M-26: 200** |
| 6 | `EmploymentDateCorrection_UnchangedMembership_RefusesNothing` (REF:307; name contract; **M-27's unique red**) | R | **Refuses nothing.** Hire Thu 5 Feb; off 10–15 Feb; February text (membership only, pre-hire days included) `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-15 OFF; 2026-02-16..2026-03-01 ON`, closing +2.00 (2.00 h extra Mon 16 Feb). Hire moved to Fri 20 Feb; March 200 `CHAINED` 2.00. | off 10 Feb, on 16 Feb → Feb exported → hire corrected (SQL) → March 200 | holds on master; **M-27: `expected 200, got 409`** |
| 7 | `ChangeInsideLedgerStartMonth_NamesS` (name contract; **M-28's unique red**, M = S + 1) | F | **July names 2026-06.** June (S) recorded all on at +3.00; off 10–14 June. June's correction: 3.00 → 0 (exit 9 Jun); July then `CHAINED` 0. | June exported → off 10 Jun, on 15 Jun → July 409 → June corrected → July 200 | master 200; **M-28: 200** |
| 8 | `HireOnTwentiethFebruary_OffTenthToFourteenth_MarchRefusesNothing_ALaterChangeNamesFebruary_ItsCorrectionClears` (R4, Codex B2) | F | **March refuses nothing**, then after a later change **March names 2026-02**, and **February's correction clears it** (text `…2026-02-15..2026-02-22 ON; 2026-02-23..2026-02-28 OFF; 2026-03-01..2026-03-01 ON`); March's correction then 200. February's first text holds the off interval before the hire. | hire 20 Feb; off 10 Feb, on 15 Feb → Feb exported → March 200 → off 23 Feb, on 1 Mar → March's correction 409 → Feb corrected → March's correction 200 | master: correction 200; M-27 (first March 409); M-28 |
| 9 | `MidMonthLeaver_ALaterChangeToItsRecordedMonth_IsNamed_ItsCorrectionClears` (R4) | F | **The leaving month (July) names 2026-06.** June's correction 2.00 → 0 (exit 14 Jun); July then exports `CHAINED` 0, `LEAVER` 15 Jul, forfeited 1.50, closing 0, text `2026-07-01..2026-08-01 ON` (covers the days after the last day). | June exported (+2.00) → while employed: off 15 Jun, on 22 Jun → last day set to Wed 15 Jul (SQL) → July 409 → June corrected → July 200 | master 200; M-28. See Brief contradictions 1. |
| 10 | `RegimeOnlyEdit_RefusesNothing` (R5; name contract; **no mutation claim**, M-38 is 15013-T's) | R | **Refuses nothing.** on/`OVERTIME` from 1 Jun; June exported `2026-06-01..2026-07-01 ON`; on/`EXEMPT` from 10 Jun; July 200 `CHAINED` 0. | as stated | holds on master |
| 11 | `NullToExplicitOn_RefusesNothing` (R5; name contract; no mutation claim) | R | **Refuses nothing.** null/`OVERTIME` from 1 Jun; June `…ON`; explicit on from 10 Jun; July 200. | as stated | holds on master |
| 12 | `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c` (R5 trace; name contract; **M-42's unique red**) | R | **April names 2026-03, never 2026-02.** March's correction runs per case 4c: `REHIRE`, opening 0; April then 200 `CHAINED` 0. | hire 1 Feb → **Feb and March exported first** → off 10 Feb, on 16 Feb → **start corrected to 1 Mar** → April 409 → March corrected → April 200 | holds on master (March named by its link there too); **M-42: names 2026-02** |
| 13 | `OffSchemeMonthChainedFromANonZeroClosing_JulyNamesJune_NothingWritten` (R-5a-139 carry 1) | F | **July names 2026-06**, at admission. Nothing is written: no July record, the manifest count and export-event count are unchanged. June's correction: 5.00 → 0 (exit 30 Jun); July then `OFF_SCHEME` `CHAINED` 0 → 0, `2026-07-01..2026-08-01 OFF`. | June exported (+5.00 on Tue 2 Jun) → off from 1 Jul → July 409 → June corrected → July 200 | **master: `Npgsql.PostgresException : 23514: new row for relation "payroll_export_records" violates check constraint "payroll_export_records_balances_paired"`** (the in-process host surfaces the raw 500 as the exception); M-28 |
| 14 | `ReExportOfARecordedMonth_WithAStaleEarlierMonth_RefusedStale_NeverTheSameHashNoOp` (R-5a-139 carry 2) | F | **July's re-export names 2026-06; never 200.** July keeps its export id; 2 export events. June and July have no hours, so July's re-export reaches the same-hash compare on master. | June, July exported (no hours) → off 15 Jun, on 22 Jun → July re-export 409 | **master: `expected 409, got 200`** (the same-hash no-op); M-28 |

### Unit: `tests/StatsTid.Tests.Unit/Payroll/StaleMonthComparisonTests.cs` (12, all N)

| Fact | What | Red (local, quoted) |
|---|---|---|
| `PredicateI_FirstDayOfMOff_PriorClosingNotZero_PNamedByItsStretches` | (i): May recorded `…06-01 ON` closing 3; timeline off from 1 June → May named; both texts in the diagnostic | L-2: `Assert.Null() Failure: Value is not null` |
| `PredicateII_FirstDayOfMOn_PriorLeftSchemeExitOnItsLastDay_PNamedByItsStretches` | (ii): May recorded `…05-31 ON; 06-01..06-01 OFF` with `LEFT_SCHEME` 31 May; timeline on → May named | L-2 |
| `SIncluded_ADifferenceOnlyInTheLedgerStartMonth_NamesS_MBeingSPlusOne` | Only April (S) differs; M = May → April named | M-28 |
| `RawRecord_IsSkipped_NeverComparedByItsStretches` | Raw March and May skipped; June named by its refusing link (inner kind in the diagnostic) | L-5: `Expected (stale, 01-06-2026), Actual (stale, 01-05-2026)` |
| `NoEmployedDayMonth_IsSkipped_ItsSuccessorIsCompared` | Start moved to 1 June; May (changed text, no employed day) skipped; June named, `CHAINED 4` against `REHIRE 0` | M-42: `Expected (…, 01-06-2026), Actual (…, 01-05-2026)` |
| `EarliestDifferenceWins_TwoMonthsDiffer_TheEarlierIsNamed` | May and June differ → May named | M-26: `Expected (…, 01-05-2026), Actual (…, 01-06-2026)` |
| `Body_IsTheFixedValueFreeSentence_TheTextsAndInnerKindOnlyInTheDiagnostic` | Deviation 8: body is `PriorMonthStaleSentence`, with no digit, names "flex-scheme", and holds neither text nor the inner kind; the diagnostic holds them | L-3: `Strings differ … Actual: "…written or exported. 2026-05-01..2026-05-"` |
| `MonthFailingBothComparisons_IsNamed_TheDiagnosticReportsTheStretches` | Deviation 6: May fails both; the diagnostic says `(C3-R1, the stretches)`, not `(S147 R-2)` | L-4: `Assert.Contains() Failure: Not found: "(C3-R1, the stretches)"` |
| `Admission_BuildsTheTimelineFromTheRowsItHolds_OneMembershipRead_TheTimelineTheMonthFreezes` | Fact 14 / deviation 1: one HR read per calculation; the opening's timeline is (1 Feb on), (10 Feb off), (16 Feb on), ends 1 April, equal row for row to the frozen `PlanInputs.MembershipTimeline`; a stale February is refused at admission after one read | L-1: `Expected: 1, Actual: 2` |
| `CorrectionRecheck_ComparesTheStretches_AStaleEarlierMonthIsALedgerChange` | Deviation 2: the correction route's recheck compares stretches → `payroll-ledger-changed`, the correction sentence, inner stale; the control passes | L-6: `No exception was thrown` |
| `Recheck_ALedgerStartBeforeTheTimeline_IsALedgerChange_NeverACutOutsideIt` | Deviation 3: S appeared before the timeline → `payroll-ledger-changed`, the export sentence | L-7: `Expected FlexLedgerRefusalException, Actual System.ArgumentException` |
| `Recheck_AnOpeningWithoutItsTimeline_IsADefect_NeverPassed` | Deviation 4: `InvalidOperationException` | L-8: `No exception was thrown` |

- **Fact 14's precedent:** the reader-counting pattern of `FlexLedgerOpeningTests` (`hours.Reads`, `ledger.ReadCount`, `:469`, `:506-507`). It uses the existing `HrFactsRows.Reads` (`MembershipTimelineTests.cs:327`).
- **The recheck facts' seam:** `RecheckFlexOpeningUnderLockAsync` only null-checks `conn` and `tx`. The in-memory reader ignores both and no window resolver is wired, so an unopened `NpgsqlConnection` and an uninitialised `NpgsqlTransaction` (`RuntimeHelpers.GetUninitializedObject`) stand in.

### TASK-15044's deviations, each pinned (R-D62)
1. **The timeline from the rows admission holds:** `Admission_…OneMembershipRead…` (L-1).
2. **The timeline rides `FlexOpening`; the correction route's recheck compares stretches:** `CorrectionRecheck_…` (L-6). End to end, a correction of a recorded month with a stale earlier month is refused: fact 4 (July's correction) and fact 8 (March's correction).
3. **The new `payroll-ledger-changed` arm (`PeriodCalculationService.cs:1206-1212`):** it is reachable by a fixture. The existing `FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains` reaches it (two first exports, the earlier committing first).
   - Under L-7 on the cluster it is red: `System.ArgumentException : The stretches window 2026-06-01..2026-07-01 lies outside the membership timeline 2026-07-01..2026-08-01`.
   - Its docstring now says so (no value changes). It is pinned deterministically by `Recheck_ALedgerStartBeforeTheTimeline_…` too.
5. **The public three-argument `Derive` has no caller in `src`.** Census `git grep -n -E "\bDerive\(" -- src`: the overload declarations and internal delegations in `FlexLedgerOpening.cs:252-293`, plus exactly two production calls, `PeriodCalculationService.cs:1121` (admission) and `:1215-1216` (the recheck), both five-argument.
6. **The stretches compared before the link:** `MonthFailingBothComparisons_…` (L-4).
8. **The widened body sentence is fixed and value-free:** `Body_…` (L-3). Every Docker refusal also asserts the body has no digit and no employee id (`AssertStaleRefusal`).
- Deviation 4 (defect throw) is pinned as well (L-8). Deviation 7 (remarks only) has no behaviour.

### The order of the two checks (R-5a-139 item 2)
The walk runs at admission, before the calculation and before `ExportAsync`'s same-hash compare. Fact 14 pins it: a re-export of July whose June is stale answers 409 `payroll-prior-month-stale`, never the 200 no-op it gets on master.

## R-D48
**The 14 facts** (TASK-15030-T's list), each unchanged, all green on the cluster at my tip:
- `WeeklyPayrollTests`: `TwoMonths_ClosingWeek_PaysNoOvertime_SeptemberFlexPlus480_OctoberZero`, `TwoMonths_TailCrossing_PaysNoOvertime_SeptemberPlus180_OctoberPlus120`, `AugustToOctober_NoDuplicateNoGap_EachSurplusHourLandsInOneMonthsFlex`, `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480` (**moved:** was `…_SeptemberFlexPlus480`, renamed under R-D50), `OkBoundary_April2026_NoOvertime_Plus2400_OK26Key_ContextCarries30And31March`, `OpeningWeekFractionChange_Tue1Sep_OneSegmentMonth_NoOvertime_FlexPlus800`, `OpeningWeekFractionChange_Tue1Sep_AC_NoMerarbejde_FlexPlus800`.
- `SplitMonthPayrollTests`: `SplitWeek_FractionChangeWed16Sep_HK_PaysNoOvertime_FlexPlus720`, `SplitWeek_FractionChangeWed16Sep_AC_NoMerarbejde_FlexPlus720`, `AgreementChangeMon16Mar_NoOvertime_FlexPlus600_EachPartMapsUnderItsOwnAgreementKey`, `PositionChangeMon16Mar_MapsEachSegmentUnderItsOwnPositionWageTypes`.
- `SplitMonthHostTests.CalculateAndExport_September_FractionChangeWed16Sep_PaysNoOvertime_RealEngine`; `PayrollHostRealEngineTests.CalculateAndExport_October_HoursFromProjections_NoOvertime_WindowContractHolds_RealEngine`; `TransferPayrollNormTests.PureTransferSplit_JuneLineTotalsEqualWithAndWithoutTheTransfer`.
- **Reason unchanged:** none has an HR-facts row (`NoHrFactsRows` or no writer call). Their prior months are seeded by `FlexLedgerSeed` with `DefaultStretches`, the true all-on history, or written by the export writer from the same all-on timeline. So no stored text can differ from its history.

**Census-edited facts whose fixture changes membership.**
- TASK-15040-T's census edited `FlexLedgerSeed.cs` (callers inherit), `PayrollExportBalancesSchemaTests` and `PayrollExportRecordsTestSchema`. None of its listed caller files writes HR facts.
- The facts that seed through `FlexLedgerSeed` **and** change membership are three of TASK-15043-T's, through `FlexRecordingWorld.SeedLedgerMonthAsync`: `SchemeExitTests.IntraMonthOffOn_ClosesPlus5`, `SchemeExitTests.TwoExits_DatedTheNinthAndTheTwentyFourth_OnTheResultAndBothEvents` and `FlexCapOutcomeTests.PayOneToOne_AtAnExitAndAtMonthEnd_TwoPayoutLines_EachOnItsOwnDay`.
  - All three are **unchanged.** Each seeds May, whose window ends 1 June, and each fixture's first membership change is 10 June, so `DefaultStretches(May)` is May's true history.
  - All three are green on the cluster.

## The mutations
All mutations ran in a detached probe worktree (`git worktree add --detach`, at my tip, test files synced), against the local cluster. That worktree is removed and pruned.

| Id | Spot | Expected and observed red (any suite) | Unique red |
|---|---|---|---|
| **M-26** | `FlexLedgerOpening.cs:331` guarded `&& x == p` | Docker `Deep_…` (2026-04 vs 2026-02), `LateUndo_…` (2026-07 vs 2026-05), `InteriorOld_…` (200); Unit `EarliestDifferenceWins_…`. Regression non-Docker 220/220. | **`InteriorOld_…`**: S's window unchanged (M-28 green), all months employed (M-42), none wholly off (M-29), no hire (M-27). `Deep_…` is not unique: M-29 would redden it at a later step. |
| **M-27** | `PeriodCalculationService.cs:1119`: admission's timeline gains an off row from the window's start to each hire (employment dates in the stretches) | Docker `EmploymentDateCorrection_…` (`expected 200, got 409`), `HireOnTwentieth…` (first March 409). Unit and Regression non-Docker: none (no window resolver there). 97 facts of the 12 payroll classes that set a hire date were run; only these 2 red. | **`EmploymentDateCorrection_UnchangedMembership_RefusesNothing`** |
| **M-28** | `:312` loop from `s.AddMonths(1)` | Docker `Undo_…`, `Simple_…`, `ChangeInsideLedgerStartMonth_NamesS`, `LateUndo_…`, `HireOnTwentieth…`, `MidMonthLeaver_…`, `OffSchemeMonth…` (carry 1), `ReExportOf…` (carry 2); Unit `SIncluded_…`, `CorrectionRecheck_…`, `Admission_…` (second half). | **`ChangeInsideLedgerStartMonth_NamesS`** (M = S + 1, so M-26 compares P = S and stays green) |
| **M-42** | the `EmployedIn` skip (`:317`) moved below the stretch compare | Docker `NoEmployedDayMonthWithMembershipChange_…` (`Expected "2026-03", Actual "2026-02"`); Unit `NoEmployedDayMonth_IsSkipped_…`. | **`NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`** |

- Each plan mutation was run on Unit (2259) and on Regression non-Docker (220, no red under any of them).
- **Docker sets:**
  - M-26, M-28 and M-42: the walk's classes, 47 facts: `StaleMonthWalkTests`, `FlexLedgerStaleChain*`, `FlexLedgerRaceTests`, `SchemeExit*`, `LeaverFlexTests`, `EmploymentWindowPayrollTests`, `FlexReExportCompareTests`.
  - M-27: the 12 hire classes (97 facts).
- **Not checked by me:** the other CI-M2 mutations (M-16, M-19, M-25, M-29, M-30, M-34, M-39). The uniqueness against them is argued from what each touches.

**Task-local** (run in the probe at `3c9c5cc4` with `d40909df`'s test files synced, so its content equals `d40909df`; each turned exactly the facts listed red):

| Id | Change | Facts red | One failure |
|---|---|---|---|
| 15044-T/L-1 | admission's timeline reads `GetMembershipRowsAsync` again | `Admission_…` | `Expected: 1, Actual: 2` |
| 15044-T/L-2 | the stretch compare guarded `&& x < s` (never true) | both predicates, `SIncluded_…`, `EarliestDifferenceWins_…`, `MonthFailingBoth…`, `Body_…`, `CorrectionRecheck_…`, `Admission_…` (8) | `Assert.Throws() Failure: No exception was thrown` |
| 15044-T/L-3 | the stretch refusal's body gets `+ " " + today` | the 6 facts asserting a stretch refusal's body | `Strings differ … "written or exported. 2026-05-01..2026-05-"` |
| 15044-T/L-4 | the stretch refusal yields when the link differs (link reported first) | `MonthFailingBothComparisons_…` | `Not found: "(C3-R1, the stretches)"` |
| 15044-T/L-5 | raw records compared (the raw skip moved below the compare) | `RawRecord_…`, `Body_…` | `Expected (stale, 01-06-2026), Actual (stale, 01-05-2026)` |
| 15044-T/L-6 | the recheck re-runs the three-argument `Derive` | `CorrectionRecheck_…` | `No exception was thrown` |
| 15044-T/L-7 | the recheck's ledger-start arm never true | Unit `Recheck_ALedgerStart…`; Docker `FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_…` | `Actual: typeof(System.ArgumentException)` |
| 15044-T/L-8 | a missing timeline falls back to the links-only walk | `Recheck_AnOpeningWithoutItsTimeline_…` | `No exception was thrown` |

- My first L-4 had an operator-precedence slip: it threw on every walk that visited S and turned 36 facts red. I rewrote it and reran it: 1 red.

## Measured
**Local cluster** (PostgreSQL 16, port 55448). It is now stopped and deleted, and the probe worktree is removed.

| Run | Result |
|---|---|
| The 12 reds at `588cc5a0` | 12 red (17 run) |
| The 12 reds plus the 14 new facts at my tip | 31/31 |
| My 14 on master `567cadb1` | 10 F red, 4 R green |
| Wide run at my tip, 41 classes | 272/272: 214, plus 58 from 8 classes that build their own container, rerun after redirecting it |

**Times.**
- The wide run took 33 min; the eight own-container classes took 21 min.
- Each plan-mutation Docker set took 6 to 20 min.
- Unit takes about 10 s; Regression non-Docker about 20 s.

## Brief contradictions
1. **Fact 9 ("the leaver's recorded month is named"), a claim about required behaviour.**
   - Under single-spell storage the leaving month itself can never be named: no later month holds an EMPLOYED day, and the walk runs only for an employed M and visits months before it.
   - The plan's ledger row says only "a mid-month leaver with a later membership change"; the brief's sentence is the planner's elaboration.
   - I pinned the reachable reading: the leaver's earlier recorded month (June) is named by the leaving month's (July's) calculation and cleared by its correction, and the leaving month's own text covers the days after the last day.
   - I did not bend the expectation. If the Orchestrator meant the leaving month itself, that case is unreachable today (TASK-15044's "Not built" says the same of a rehire in the leaving month).
2. **TASK-15044's report: the recheck's arms "need a PeriodCalculationService under a real transaction".**
   - The code only null-checks `conn` and `tx` (`PeriodCalculationService.cs:1167-1168`), and the in-memory reader ignores both. So the arms are pinned in Unit with a stand-in transaction, and deviation 3's arm is also reached in Docker by an existing race fact.
3. **Deep and interior-old, as REF:304 and REF:306 tell them:** February is the first export, so S would be February.
   - R16 (M-26 "each changing a month other than S") needs S before the changed month. I export January first in both, which keeps every named month of REF unchanged.
4. **The brief's census of the reds:** it was exact. Three Unit reds and twelve Docker reds, all with the stated cause. The ten `ReplayFrozenInputsTests` facts were exactly the ten named; the class's other five were green before and after.
5. Gate item 1's "146" is superseded by R-D62's 145.

## Declared deviations
- **Names:**
  - Every contract name is kept: `StaleMonthWalkTests`, `Undo_JuneNamesMay`, `EmploymentDateCorrection_UnchangedMembership_RefusesNothing`, `ChangeInsideLedgerStartMonth_NamesS`, `RegimeOnlyEdit_RefusesNothing`, `NullToExplicitOn_RefusesNothing`, `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`.
  - The other names are mine; the brief gave none.
  - The unit facts live in a new class, `StaleMonthComparisonTests`.
- **Shared test helpers edited (all `tests/**`, labelled `// S150 R-D62:`):**
  - `FlexRecordingWorld.SaveMembershipAsync`: `bool onFlexScheme` → `bool?`, plus an optional `overtimeRegime`. Every existing caller compiles unchanged and sends what it sent before (a null regime).
  - `FlexLedgerStaleChainHostTests.AssertStaleRefusal`: `private` → `internal`, reused rather than copied.
  - `FlexLedgerRaceTests`: a docstring note on one fact.
- **Two facts beyond the brief's list:** the two R-5a-139 carries (facts 13 and 14), as R-D61/R-D62 ask.
- **Fixture months:** the R5 facts, S-change, carries and leaver use June/July, which open on a Monday and have no holiday. The brief named no months for them.

## Not built / not checked
- **Every Docker fact is CI-pending**; local-cluster evidence only.
  - **For CI-W2, new (14):** the names in the table above.
  - **For CI-W2, repaired (12):** the R-D62 list above.
  - **For CI-W2, re-noted (1):** `FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_LaterGetsLedgerChanged_RetryChains`.
- **Not built:**
  - a Docker race for the correction route's under-lock stretch compare. A membership write takes the pay-inputs lock exclusively, so it cannot commit between a correction's lock and its recheck, and a concurrent correction of an earlier month rewrites that month's text to today's. It is pinned at Unit level instead;
  - predicates (i) and (ii) as Docker facts (the ledger asks for unit facts).
- **Not run locally:** the Docker suite beyond the 41 classes listed, PayPin, Smoke and E2E. Nor did I run the CI-M2 mutations I do not own.
- **Not checked:** whether the HR worklist lists the right months in facts other than the undo (M-16's area).

## Found, not fixed
- None new in product code.
- The facts that use `FlexRecordingWorld` run the Backend on the real clock (`TimeProvider.System`). The writer's leaver-grace and scheduled-row rules therefore depend on the run date, which must be after these 2026 months.
  - This is existing behaviour of the shared world, not new here. My leaver fact saves membership before setting the last day, as `LeaverFlexTests` does.
  - TASK-15043-T already recorded that the HR-facts writer refuses a person past the grace.

## Shortcuts taken
None. There is no `shortcut(pending)` comment.

## Gate results
Run at `d40909df`, in my worktree, through the shared lock, one at a time, `-m:2`.
1. **Build:** `dotnet build StatsTid.sln --no-incremental -m:2` gives **0 errors, 145 warnings**, equal to the R-D62 baseline. None of the warnings is in a file I changed.
2. **Tests:**
   - **Unit: 2259/2259** = 2247 + 12 added (the `StaleMonthComparisonTests` facts above); none removed. The 3 reds are green again.
   - **DemoSeed: 203/203.**
   - **Regression `Category!=Docker`: 220/220** = 220 + 0. My Regression additions are all Docker.
   - **Lock census:** `PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition` passes, so the table's 21 exclusive and 3 shared hold. I added no lock call site.
   - **Docker: CI-pending,** every fact; the names are listed above.
3. **GOLDEN-CHECK:** `git diff --stat 567cadb1 HEAD -- tests/StatsTid.Tests.Unit/Serialization/Goldens tests/StatsTid.Tests.Regression/PayPin/Golden tests/StatsTid.Tests.DemoSeed/Golden docker/postgres/99-demo-seed.sql tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs` prints nothing.
4. **Scope:** `git diff --stat 588cc5a0 HEAD -- src docker tools frontend` prints nothing. The 9 changed files are all under `tests/**`.

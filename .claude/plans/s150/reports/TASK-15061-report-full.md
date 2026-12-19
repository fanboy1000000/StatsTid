TASK-15061-REPORT

## In plain words

A manager can already record that, for one person and one month, the flex cap should remove nothing at the month's end (TASK-15060), and the rule engine can already honour that (TASK-15091). Until now pay never connected the two. Pay now:

- **reads the decision.** Before it works out a month, it asks whether the person holds an ACTIVE exception for that month;
- **freezes it into the month's proof.** Every piece of the month records "exception: yes". A month with no exception records nothing new, so its stored bytes are exactly what they were before;
- **sends it to the engine** with each piece. The engine's month-end cap test then keeps the hours above the cap and records `EXCEPTION`. A replay sends the frozen value and never asks again;
- **catches a late change.** If someone grants or revokes an exception between the calculation and the recording, the recording's re-check sees a different piece and stops with `payroll-inputs-changed` (409). It does not pay on the old state.

The price: every test that builds the payroll service by hand without the new reader now stops with a named error. That is the house rule: a missing reader is never silent. TASK-15061-T repairs those fixtures. The 103 reds this produced locally are all listed below with their cause.

## First action

- **Worktree:** `.claude/worktrees/w2e-15061`, branch `s150-15061`.
- **Log:** `git log --oneline -3` showed `d4bd9613` on top (then `b7e071d4`, `50b7eb4d`). `git status --short` was empty, so no fast-forward was needed.
- **Disk:** C: had 4.8 GB free at the start and 4.7 GB at the end.

## Commits (branch `s150-15061`; not merged, not pushed)

- `4d7b5292`: the reader and its registration.
- `2d73c345`: the frozen member; the service's reader, refusal and derivation; the wire; the recheck remarks.
- `90b71447`: the three cap-state remarks.
- `69c646b8`: remark precision ("every EMPLOYED segment's piece"), comment lines only.

## What changed (line numbers at `69c646b8`)

- **`src/Integrations/StatsTid.Integrations.Payroll/Services/IFlexCapExceptionReader.cs`** (new, 1-40): the interface and its remark.
- **`src/Integrations/StatsTid.Integrations.Payroll/Services/PostgresFlexCapExceptionReader.cs`** (new, 1-47): the Postgres implementation.
- **`src/Integrations/StatsTid.Integrations.Payroll/Program.cs`** 158-162: the registration and its remark.
- **`src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs`:**
  - 265-271: the field and its remark;
  - 397-398: the constructor argument `IFlexCapExceptionReader? flexCapExceptionReader = null`, the last one;
  - 500-504: the constructor remark and the assignment;
  - 607-631: `RequireFlexCapExceptionReader`;
  - 1374-1375: the `EvaluationInputs` remark;
  - 1427-1450: the derivation's remark, plus the read as its first statement;
  - 1498-1507: the segment piece gets the member;
  - 2162-2163: `FreezePlanInputs`'s remark;
  - 2346-2360 and 2421-2423: the recheck's remarks;
  - 2452-2459: `EnsurePayInputsUnchanged`'s remark;
  - 3598-3601: the replay remark (a replay never consults the reader);
  - 5647-5663: the new `TimelinePieceBody` record;
  - 5712-5745: the timeline call's comment and its body.
- **`src/SharedKernel/StatsTid.SharedKernel/Segmentation/PlanInputs.cs`** 217-230: `FrozenPiece.FlexCapException`.
- **Remarks only:** `src/SharedKernel/StatsTid.SharedKernel/Models/PeriodCalculationResult.cs` 49-51, `src/SharedKernel/StatsTid.SharedKernel/Events/PayrollExportGenerated.cs` 86, `src/SharedKernel/StatsTid.SharedKernel/Events/RetroactiveCorrectionRequested.cs` 107.

Diff: 8 files, +224 / -39.

## The reader

**The query** (`PostgresFlexCapExceptionReader.cs`). It has the same shape as the sibling at `PayrollExportService.cs:814-823`: its own connection, no transaction, no lock, and `ExecuteScalarAsync(ct) is true`.

```sql
SELECT EXISTS (
    SELECT 1
    FROM flex_cap_exceptions
    WHERE employee_id = @employeeId
      AND year = @year
      AND month = @month
      AND status = 'ACTIVE')
```

- **Signature:** `Task<bool> HasActiveAsync(string employeeId, int year, int month, CancellationToken ct = default)`.
- **A month whose only row is REVOKED** returns false (no exception), and so does a month with no row.
- **A departed person** is answered the same way: the table is read whatever the employment, and the engine decides what the exception changes.
- **Read-only.** It takes no lock of its own. Inside the recheck it runs while the recording holds the pay-inputs lock shared. The writer takes that lock exclusive (`FlexCapExceptionEndpoints.cs:156` grant, `:242` revoke), so nothing it reads can change under the recheck.

**The registration** (`Program.cs:158-162`), beside the customary-day reader:
`builder.Services.AddSingleton<IFlexCapExceptionReader, PostgresFlexCapExceptionReader>();`

**The never-silent refusal.** `RequireFlexCapExceptionReader`, `PeriodCalculationService.cs:620-631`, throws `InvalidOperationException` with this sentence, verbatim:

> "PeriodCalculationService was asked to calculate a month, which needs to know whether a manager granted the person a flex-cap exception for it (the flex_cap_exceptions rows), on a service constructed WITHOUT an IFlexCapExceptionReader. Skipping the read would freeze the month as having no exception, and its month-end cap test would remove hours a manager decided should stand (ADR-043 D6); it is refused before any rule-engine call and nothing is written. Fix the wiring: the Payroll host must register IFlexCapExceptionReader -> PostgresFlexCapExceptionReader in src/Integrations/StatsTid.Integrations.Payroll/Program.cs (beside the customary-day reader). Test fixtures that calculate must pass an IFlexCapExceptionReader as the flexCapExceptionReader constructor argument (a fake answering \"no exception\", declared with a comment, when the fixture is not about the exception)."

- **Where it fires:** it is the first statement of `DeriveEvaluationInputsAsync` (:1446). That runs on every forward calculation (`EvaluateAdmittedAsync`) and every pay-inputs recheck (:2417), with no mode, including a month with no EMPLOYED day. This is the customs reader's rule.
- **A replay never reaches it:** replay builds its inputs from the manifest (`FrozenEvaluationInputs`).
  - Measured: none of the 97 red stack traces that throw from `RequireFlexCapExceptionReader` passes through `PeriodCalculationService.ReplayAsync`.
  - The red facts named "Replay…" fail in their forward calculation, before the replay runs. For example, `W0Manifest_…_Replays_OnAServiceWithNeitherReader` throws at its forward call, test line 498.

## The frozen member

- **Name:** `FrozenPiece.FlexCapException`, a `bool?` with `[JsonIgnore(Condition = WhenWritingNull)]`. It is optional, non-positional and not `[JsonRequired]` (`PlanInputs.cs:217-230`).
- **Where it is set:** read once at `PeriodCalculationService.cs:1446` and set on each EMPLOYED segment's piece at :1506. The value is `true` when an ACTIVE exception exists, otherwise `null`, never `false` (W2e-13).
- **The month** is the calendar month of the period start, `FlexLedgerOpening.MonthStart(plan.PeriodStart)`: the month the export record is keyed by.
- **Context pieces carry none.** `BuildContextPiecesAsync` (:4628-4631) is unchanged and never sets it.
- **The carry C-1: the set I mark is exactly the set the engine compares.** The code path:
  - The engine compares the pieces with `From <= PeriodEnd && To >= PeriodStart` (`RuleRegistry.cs:534-545`, per TASK-15091's report).
  - Payroll's pieces are the context pieces, then one per EMPLOYED segment.
  - The context pieces run from the context start to the edge `plan.PeriodStart` (`edges.Add(plan.PeriodStart)` closes the last one at `PeriodStart - 1`), so the engine never compares them.
  - The segment pieces are `segment.StartDate..segment.EndDate`. Planner segments lie inside `[PeriodStart, PeriodEnd]`, so the engine compares every one of them. A NOT_EMPLOYED segment has no piece at all.
  - So every compared piece gets the same value, unfiltered: no cutoff test and no membership test.
  - The `with { OnFlexSchemeDayAfter = … }` on the last piece (:1514) keeps the member.
- **A month without an exception: the JSON is unchanged.** The member is null, so the key is left out by both writers: `JsonOptions` (segments, `FrozenForm`) and `EventSerializer` (WhenWritingNull policy). A piece serializes exactly as before, for example `{"from":"2026-06-01","to":"2026-06-30","partTimeFraction":1.0,"agreementCode":"HK","orgId":"…","onFlexScheme":true,"onFlexSchemeDayAfter":true}`, with no `flexCapException`.
  - GOLDEN-CHECK prints nothing, and DemoSeed (203) is green.
  - G1 and G4 move only because their instance factory sets every optional member (below).

## The recheck

I verified the path in the code; TASK-15061-T pins it with a test.

1. **The writer takes the lock.** Grant and revoke each take `PayInputsLock.AcquireExclusiveAsync` first (`FlexCapExceptionEndpoints.cs:156`, `:242`).
2. **Both recordings hold the lock shared while they re-check:**
   - export: `PayrollExportService.cs:330` runs `PayInputsRecheckFor` (`PeriodCalculationService.cs:1335-1345`), bound at `Program.cs:531`;
   - correction: `RetroactiveCorrectionService.cs:416`.
3. **`RecheckPayInputsUnderLockAsync`** (:2390) re-runs `BuildPlanWithHistoriesAsync`, then `DeriveEvaluationInputsAsync` (:2417), which reads the exception afresh as its first statement (:1446) and sets it on every EMPLOYED segment's piece. Then `FreezePlanInputs` runs.
4. **`EnsurePayInputsUnchanged`** (:2445, :2461-) compares each piece's frozen form, through `FirstFrozenDifference("piece", …)` and `JsonOptions`, ordinally:
   - **a grant since the calculation:** the used piece has no key, the fresh piece has `"flexCapException":true`;
   - **a revoke:** the reverse.
   - Either way the result is "piece 0 differs", then `PayInputsChangedException`, which is 409 `payroll-inputs-changed` with the route's sentence. No new comparison was needed.
5. **A month with no EMPLOYED day** has no piece for an exception to change, so the recheck passes. That is correct: nothing would be excepted.
6. **A grant that commits after the recording** is the writer's to hand to HR's worklist (TASK-15060).

**Remarks updated:**
- `RecheckPayInputsUnderLockAsync`'s list of changes and its "What runs" (:2346-2360);
- the in-method comment (:2421-2423);
- `EnsurePayInputsUnchanged`'s list (:2452-2459).

The `shortcut(SEC-066)` comment stays true: the reader's connection is opened and closed before the next read, so peak connections do not rise.

## The engine half: not mine (R-D72 W2e-1; R-D73 item 3, OQ-W2e-1 = (b))

TASK-15091 built it and it is merged (`d046e348`). I edited no file under `src/RuleEngine/**`. What payroll sends and what the engine then does, per TASK-15091's report:

- **The contract member:** `TimelinePieceRequest.FlexCapException` (`bool?`), wire key `flexCapException`. Payroll sends `true` on every in-period piece of an exception month and leaves the key out otherwise.
- **The cap test:** only the month-end test honours the exception, and it removes nothing. It records `EXCEPTION` only where it would have removed hours; within the cap it stays `WITHIN_CAP`, and with no cap `NO_CAP_CONFIGURED`. A test before an exit runs as without the exception.
- **An exit** still settles the balance to 0.
- **The marker** stays `monthly-norm-v1`. A body without the key is byte-identical to today's (measured below), so the engine gives today's result.

## The wire

The timeline piece body was an anonymous object. Under `EngineRequestOptions` (no ignore condition) an anonymous member would put `"flexCapException":null` on every piece of every month.

- **The change:** the body is now a private record, `TimelinePieceBody` (:5654-5663). The new member has `WhenWritingNull`, and every other member keeps its order and its null.
- **Measured** with a probe outside the repository (`C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\probe15061\probe.cs`, output `probe.out` beside it):
  - in three cases (`onFlexScheme` true, null or false; position null or set), the record with a null exception serializes byte-identically to the old anonymous object;
  - with `true`, it appends `"flexCapException":true` at the end.
- **Consequence:** every month without an exception, and every manifest frozen before the member existed, sends exactly the body it sent before. This is also the JSON-absent form that carry C-2's Docker fact posts.

## The remarks changed

**In my files:**
- `FrozenPiece.FlexCapException`'s remark (new).
- `PeriodCalculationService.cs`:
  - the field;
  - the constructor remark;
  - `RequireFlexCapExceptionReader`;
  - `EvaluationInputs`;
  - `DeriveEvaluationInputsAsync`;
  - `FreezePlanInputs`;
  - the recheck (three places);
  - `EnsurePayInputsUnchanged`;
  - the replay remark (now lists `IFlexCapExceptionReader` among the readers a replay never consults);
  - the timeline call's comment (:5712-5729).
- `Program.cs`: the registration's remark.

**Outside my files (R-D72 W2e-9 grant, comment lines only; checked by diff, no non-comment line changed):** each now lists all six states, `EXCEPTION` among them, noting that an earlier, pre-exit test can still have removed hours.
- `PeriodCalculationResult.cs` 49-51.
- `PayrollExportGenerated.cs` 86.
- `RetroactiveCorrectionRequested.cs` 107.

## The censuses

**1. `git grep -n -E "OnFlexScheme\b" -- src/SharedKernel src/Integrations src/RuleEngine`.** 29 lines at base, 30 at tip.
- **(a) Edited or new, in my files:** `PeriodCalculationService.cs`
  - :1505, the segment piece, now multi-line with the new member;
  - :2160, the `FreezePlanInputs` remark;
  - :5661, new: `TimelinePieceBody`'s parameter, the +1;
  - :5714, the call's comment;
  - :5745, the body construction.
- **(b) Unchanged:**
  - `FlexMembershipStretches.cs:80` and `IEmployeeHrFactsReader.cs:47`: membership only.
  - PCS :1367, :2235, :2250, :2256, :2278, :2281, :2282, :4574: unchanged.
  - PCS :4631: the context piece, deliberately carries no exception.
  - The 7 RuleEngine lines: TASK-15091's, untouched.
  - `EmployeeHrFactsChanged.cs:28`: the HR-facts event.
  - `PlanInputs.cs` :150, :154, :157, :205, :213: the membership members.
- **(c) Generated:** none.
- The exception travels the same road as the membership: set in the derivation, frozen on the piece, sent in the body.

**2. `git grep -n -E "PAID_1_1.{0,20}OFF_SCHEME|NoCapConfigured|WithinCap|PaidOneToOne|\"FORFEITED\"" -- src`.** 12 lines at base, 9 at tip.
- **(a) Edited, 3:** the three payroll-side remarks. They no longer match, because `EXCEPTION` now sits between `PAID_1_1` and `OFF_SCHEME`.
- **(b) Unchanged, 9:**
  - `BalanceResponses.cs:123` (TASK-15060's `AllowedValues`, which already lists `EXCEPTION`);
  - `FlexBalanceRule.cs` :79-82, :203, :266, :268, :272 (TASK-15091's).
- **Contract 6 verified, no change needed:**
  - the state is copied as the engine gives it, at `PayrollExportRecordRepository.cs:280` (`RecordedFlexOutcome.From`, :382-399, checks no vocabulary), `PayrollExportService.cs:420` and `RetroactiveCorrectionService.cs:525`;
  - the record CHECK admits `EXCEPTION` in both places (`init.sql:4944`, `:5513`);
  - no payroll code tests the state's value.

**3. `git grep -n -E "RequireCustomaryDayReader|ICustomaryDayReader" -- src`.** 15 lines at base, 17 at tip.
- **(a) New, 2:** remarks citing the precedent, `IFlexCapExceptionReader.cs:25` and PCS :610.
- **(a) Edited, 2:** PCS :499 (the constructor remark) and :3598 (the replay remark).
- **(b) Unchanged, 13:** the customs reader itself, its registration and its uses.

**4. `git grep -l "new PeriodCalculationService(" -- tests`.** 23 files at base and at tip.
- A further 7 files build the service with a target-typed `new(`, so 30 files build it in all.
- Every file is classified under "The failing tests".

## The failing tests (all for TASK-15061-T; I edited none)

**Local totals:**
- Unit: 101 red out of 2571 (2470 passed).
- Regression `Category!=Docker`: 2 red out of 220 (218 passed).
- DemoSeed: 0 red out of 203.

**Cause A: the service is built without the new reader (101).**
- **85 of them** throw the refusal sentence above.
- **14 more** fail because that refusal pre-empts the refusal the fact expects. My check runs first in the derivation, before the record-gap, configuration and customs refusals, so the fact sees `InvalidOperationException` instead of:
  - `EmployeeProfileNotFoundException`: `EmploymentRecordGapDiagnosticsTests` (2), `PieceCoverageTests` (3);
  - `RecordingConfigUnavailableException`, `PayInputsChangedException` or `ConfigLookupUnavailableException`: `MembershipRecheckTests` (1), `PayInputsRecheckTests` (3), `ConfigLookupFailClosedPayrollTests` (1);
  - the "evaluation invariant" sentence: `PayrollFlexInputsRequestTests` (1);
  - a message naming `ICustomaryDayReader`: `MembershipBoundaryFreezeTests.CustomaryDayReaderUnwired_…` (1);
  - a message naming `OVERTIME_CALC`: `SplitMonthPcsTests.PerPlanLineDatedOutsideEveryEmployedSegment…` (2).
- **The 2 Regression reds** (`PayrollSegmentRequestWithoutConfigTests`, both facts) are the plain refusal.
- **The fix in every case** is a fake answering "no exception", passed as `flexCapExceptionReader:` in the builders:
  - `EmploymentWindowPcsFixture.BuildPcs` (Unit, used through `using static`);
  - each file's own `BuildPcs`, `BuildPcsOver` or `RecheckPcs`;
  - `TestFixtures` and `ReplayTestKit` (Regression).
- **The 13 facts that pre-empt an expected refusal stay red until that fake exists.** A builder must pass the reader for them to see their own refusal again.
- **`MembershipBoundaryFreezeTests.CustomaryDayReaderUnwired_…` (`:426`)** asserts `DoesNotContain("ICustomaryDayReader")` on its sibling; the new message does not contain that name.

**Cause B: goldens (2).** These are expected: the piece's new member, R-D72 W2e-17 and the golden table.
- `G4PlanInputsGoldenTests.The_fully_populated_plan_inputs_serialize_to_their_literal`: both entries, `1.serialize` and `2.reserialize`.
- `G1EventSerializerGoldenTests.…equals_their_literals`: the `SegmentManifestCreated` line only; no other event type moved.
- **Note for the re-pin:** `GoldenInstanceFactory` gives each member the next value from one running counter, visiting members in ordinal name order. `FlexCapException` sorts before `OnFlexScheme`, `OrgId`, `PartTimeFraction`, `Position` and `To`, so it takes one counter step and shifts their values too. The diff in each moved line is therefore wider than the one new key: for example `orgId`, `onFlexScheme` and the dates change. The factory sets the new member to `false`, which production never writes; that pins serialization only.

**Every red, by class (Unit unless marked; cause A unless marked):**
- `Payroll.ConfigLookupFailClosedPayrollTests` (1): DatabaseReadFailure_Unavailable_NothingWritten.
- `Payroll.EmploymentRecordGapDiagnosticsTests` (3): NoAgreementCodeRowCoversSegment_LandsOnSameNamedCondition_WithoutLeakingHireDate; NoProfileRowCoversSegment_RefusesWithNamedCondition_AndEvaluatesNothing; ProfileCoversSegment_NoGapLogged_AndCalculationProceeds.
- `Payroll.EmploymentWindowAlignedWindowMergeTests` (2): Leaver_AlignedWindowRule_OneEmployedSegment_MergedResultSucceeds; TwoEmployedSegments_AlignedWindowRule_PassedThroughByPlanner_MergerRejectsThatRuleOnly.
- `Payroll.EmploymentWindowSegmentSkipTests` (13): AllNotEmployedPlan_SucceedsWithNothingToCalculate_ManifestStillEmitted; ContextPiece_PromotedToDepartmentHead1Sep2026_31AugPieceCarriesNoPosition_CallerPositionNotInherited; FlexCarry_PassesThroughNotEmployedMiddleSegment_Unchanged; ForwardCalc_RequestAgreementDiffersFromDatedRecord_ResultReportsDatedAgreement; InMonthPieces_DatedRowHasNoPosition_CallerPositionNotInherited; LeaverPlan_EmployedEvaluationsSucceed_DoesNotShortCircuit; LeaverPlan_EveryEmployedEvaluationFails_ShortCircuits; OnePerSegmentCallFails_TimelineSucceeds_CalculationRefused_NothingWritten; Segment0NotEmployed_EveryEmployedEvaluationFails_ShortCircuits; Shim_PreHireSegment_NeverResolvesProfile_EmployedSegmentDoes; TimelineCallFails_PerSegmentCallsSucceed_CalculationRefused_NothingWritten; TimelineReply_FailedFlexBlock_CalculationRefused_NothingWritten; TimelineReply_FailedResultRow_CalculationRefused_NothingWritten.
- `Payroll.FlexMembershipStretchesTests` (3): Stretches_FromTimelineNotPieces_MidMonthHire; Stretches_OneDayRun_IsWrittenDayDotDotDay; Stretches_TwoAdjacentFactsWithTheSameState_GiveOneRun.
- `Payroll.FrozenInputsRefusalTests` (6): ConfigNamingAnotherAgreementThanItsKey_…; ConfigNamingAnotherOkVersionThanItsKey_…; EmptyConfigRuns_…; OrganisationRule_PieceAndEntryWithoutOrgId_RefusedByName; PieceNotCoveringTheFirstEmployedDay_…; ReplayWithNoConfigLookup_Succeeds_ByteIdenticalToForward. Each builds its manifest by a forward calculation first.
- `Payroll.ManifestPersistenceRefusalTests` (6): Complete_DoesNotRefuse_AndPersistsManifestAndLegacyEventTogether; CompleteCalculation_StampsItsManifestId; NoManifestWithSuccess_Refuses; NotPersisted_RefusesBeforeAnyPayrollWrite; RefusedCalculation_NoManifestWithoutSuccess_DoesNotRefuse; RefusedCalculation_StampsNoManifestId.
- `Payroll.MembershipBoundaryFreezeTests` (10): CustomaryDayReaderUnwired_RefusesByName_EngineReceivesNoCall; CustomOnAContextDay_IsFrozenInTheContextRun; Customs_AreReadFromTheExactOrganisation_NeverAParent; CustomsPerConfigurationRun_PrecedenceValidityAndPaidMode; DayAfter_ForALeaver_…; DayAfter_ForAStayerWhoseMembershipTurnsOffOnThe1stOfNextMonth_…; EachPieceFreezesItsResolvedMembership_ContextPiecesAreCutToo; MembershipChangeOnTheFirstDayOfM_…; NotRecorded_IsFrozenAsTheResolvedValueOn_NeverNull; W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader. The last fails in its forward step (line 498), not in the replay.
- `Payroll.MembershipRecheckTests` (12): CustomAddedAfterTheCalculation_Refused; CustomPaidModeEditedAfterTheCalculation_Refused; MembershipEditDatedTheDayAfterTheMonth_Refused_NamesTheLastPiece; MembershipEditedBeforeTheMonth_InsideTheWindow_…; MembershipEditedInsideTheMonthAfterTheCalculation_Refused (Correction, Export); NothingChanged_Passes (Correction, Export); UsedWithAnEmptyTimeline_Refused_ByName_NeverAnIndexException; UsedWithNoTimeline_AndAFailedConfigurationRead_Answers503_NotTheTimelineRefusal; UsedWithNoTimeline_Refused_NeverPassed_NothingWritten (Correction, Export).
- `Payroll.MembershipTimelineTests` (1): FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne.
- `Payroll.MonthEndCrossingTests` (6): HoursReadStart_IsTheDayBeforeTheOpeningMonday (4 cases); MonthEndNightShift_Sun31Jan2027_2300To0200_…; MonthEndNightShift_Wed30Sep2300To0200_….
- `Payroll.PayInputsRecheckTests` (3): ConfigurationReadThatFails_RefusedAsRecordingConfigUnavailable_NeverAsInputsChanged; DayTheFreshDerivationCannotCover_RefusedAsInputsChanged_NeverAsRecordGap; NoConfigurationInForce_RefusedAsInputsChanged.
- `Payroll.PayrollAbsenceRequestTests` (6): AbsenceCall_CarriesTheSegmentsConfigAndEntries; AbsenceCall_MonthWithNoWork_StillSendsConfigAndAnEmptyEntriesList; ClipListOnTheTimelineAnswer_ReachesTheResult; NoClips_TheResultCarriesNoList_AbsentFromItsJson (2 cases); SplitMonth_EachAbsenceCallCarriesItsOwnSegmentsConfigAndEntries.
- `Payroll.PayrollFlexInputsRequestTests` (14): DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall (9 cases); ForwardCalculation_WithAnUnknownCustomKind_IsRefusedBeforeAnyEngineCall; Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership; Replay_SendsTheFrozenValues_NotTheLiveOnes; Requests_CarryTheFrozenCustoms_EachPiecesMembership_AndTheDayAfter; ValidCustomsList_PassesTheCheck_AndIsSent.
- `Payroll.PcsNeverSilentTests` (2): NoApprovalReader_June2026_Succeeds; NoApprovalReader_Replay_Succeeds. Facts 1 and 3 stay green, because they refuse before the derivation.
- `Payroll.PieceCoverageTests` (5): ContextPieceWhoseRecordEndsBeforeItsLastDay_RefusedAsRecordGap; CoveredThroughout_PiecesUnchanged; RecheckFindsRecordEndedInsideAPiece_RefusedAsInputsChanged; SegmentWhoseAgreementCodeOrOrganisationEndsBeforeItsLastDay_RefusedAsRecordGap; SegmentWhoseProfileEndsBeforeItsLastDay_RefusedAsRecordGap.
- `Payroll.SplitMonthPcsTests` (5): LiveRegistrySet_LeaverMonth_…; PerPlanLineDatedOutsideEveryEmployedSegment_Throws_NothingPersisted (2 cases); TwoEmployedSegments_TimelineAwareRules_MergedRowIsTheTimelineRow; TwoEmployedSegments_TimelinePiecesCoverBothSegments.
- `Payroll.StaleMonthComparisonTests` (1): Admission_BuildsTheTimelineFromTheRowsItHolds_OneMembershipRead_TheTimelineTheMonthFreezes.
- **Regression** `Payroll.PayrollSegmentRequestWithoutConfigTests` (2): Control_ConfigSent_TheMonthIsCalculated; RefusedByTheFixedSentence_NothingWritten.
- **Cause B:** `Serialization.Goldens.G1EventSerializerGoldenTests` (1); `Serialization.Goldens.G4PlanInputsGoldenTests` (1).

**Expected red in CI only (Docker, CI-pending, cause A; not run here).** These Regression files build the service with a target-typed or direct `new` and carry `Category=Docker`:
- `AgreementCodeMarqueeTests`, `EmployeeProfileMarqueeTests`, `EmploymentEdgesTimelineTests`, `EmploymentWindowLiveRulesetTests`, `EmploymentWindowPayrollTests`, `LocalProfileActivationKeyTests`, `RecalcBlockedLiveRulesetTests`, `RetroactiveCorrectionManifestTests`, `RetroactiveCorrectionTrailTests`, `RetroactiveCorrectionWindowTests`, `SplitMonthPayrollTests`, `WeeklyPayrollTests` (all under `Payroll/`);
- `DatedConfigBoundaryTests`, `FlexLedgerReplayTests`, `ProfileBoundaryHydrationTests` (under `Segmentation/`);
- the Docker `ConfigLookupFailClosedPayrollTests` (a `DatedPayrollFixture`).

Each calculating fact in them should fail with the refusal sentence until the shared builders (`TestFixtures`, `ReplayTestKit`, `DatedPayrollFixture`) pass a reader. Host-level facts through the real `Program.cs` get `PostgresFlexCapExceptionReader` and should not be affected.

**Constructing files with no local red:** `EmploymentWindowPcsFixture.cs` (the shared builder itself), `FlexLedgerOpeningTests.cs`, `OrganisationHistoryWiringTests.cs` and `RuleEngineFailureLoggingTests.cs`. Their facts do not reach the derivation without a reader.

## Measured

| Step | Result | Time |
|---|---|---|
| Build (after commits 1-3) | 0 errors, 145 warnings | 4 min 02 s |
| Build (tip `69c646b8`) | 0 errors, 145 warnings | 2 min 40 s |
| Unit | 2470 passed, 101 failed, 2571 total | 12 s |
| DemoSeed | 203 passed | 7 s |
| Regression `Category!=Docker` | 218 passed, 2 failed, 220 total | 21 s |
| Wire probe | 3 cases, byte-identical for null; `"flexCapException":true` appended for true | — |

## Brief contradictions

1. **"Refuses by name before anything is read, in the shape of `RequireCustomaryDayReader`."**
   - **The code:** the customs check runs after admission's reads (approval, ledger records, histories, hours) and only "before any rule-engine call and nothing is written" (`PeriodCalculationService.cs:586-595` at base). The literal "before anything is read" holds for the derivation only.
   - **Built:** the customs shape. The check is the first statement of `DeriveEvaluationInputsAsync`, so it comes before everything the derivation reads, before any engine call and before any write. Admission's reads precede it.
   - Declared below.
2. **"At master 23 test files construct it, and 30 wire the customs reader."**
   - **The code:** 23 files match `new PeriodCalculationService(`, and 28 files pass `customaryDayReader:` (29 mention it).
   - The census command misses target-typed `new(`. 7 more files build the service that way, so 30 files build it in all.
3. **Gate 2's expectation "G4's facts and G1's `SegmentManifestCreated` line (the piece's new member)":**
   - This is true: only those lines move. But each moved line changes in more keys than the new one, because the golden factory's running counter shifts every member visited after `FlexCapException` (see Cause B).
   - Block G says "every changed key must be one the table names for your task". TASK-15061-T will see `orgId`, `onFlexScheme` and date values move inside the `SegmentManifestCreated` and G4 lines. That is the factory's mechanics, not a second behaviour change.
4. **The brief's "Plain language: why" (bullets 3-4, "every cap test")** is superseded by R-D73 item 3 (the month-end test only), as R-D80 notes. Payroll's part is unchanged by it.
5. **Disk:** the brief says 3.6 GB free; I measured 4.8 GB.

Every other `file:line` the brief and R-D80 cite that I used matched master `d4bd9613`, give or take a line or two:
- the constructor list `:369-390`;
- `RequireCustomaryDayReader` `:586-595`;
- `DeriveEvaluationInputsAsync` `:1394-1481`;
- the membership set `:1449-1452`;
- the recheck `:2332-2388`;
- `EnsurePayInputsUnchanged` `:2403-2423`;
- the timeline call `:5633-5674`;
- `Program.cs:150-157`;
- `PlanInputs.cs:177-217`;
- the three remark lines;
- the three state copies (contract 6).

## Declared deviations

1. **The wire body is a record, not the anonymous object** (contract 4: "the timeline call's piece carries the member").
   - `TimelinePieceBody` leaves `flexCapException` out when null.
   - **Why:** carry C-2 expects a month without an exception to post "no `flexCapException` key", and leaving it out keeps every existing request byte-identical (probe).
   - **Given up:** one small private type in place of the anonymous object.
2. **Where the refusal runs:** first in `DeriveEvaluationInputsAsync`, not at the public entry points (contradiction 1).
   - **Consequence:** on a service without the reader it pre-empts the derivation's own refusals (record gap, configuration, customs). That is 14 of the reds.
   - Like the customs reader, it is required even for a month with no EMPLOYED day ("no mode").
3. **The reader answers presence, not the row:** `HasActiveAsync(employeeId, year, month) → bool`.
   - The brief says "the person's ACTIVE exception for a month". Pay needs only whether one exists. The decider and the authority stay in the table and the event.
4. **The month is the calendar month of `PeriodStart`** (`FlexLedgerOpening.MonthStart`, the record's key).
   - Both routes calculate whole calendar months (R-47).
   - A non-month period, which no route produces, would give all its pieces the start month's value. Since every in-period piece gets the same value, the engine's agreement check is still met.
5. **"Follow the dispatch ruling" points, as built under R-D72 W2e-9, W2e-1 and R-D80:**
   - **Payroll `Program.cs`:** one registration and its remark, built.
   - **The engine half:** TASK-15091's; no RuleEngine file edited.
   - **The three remark files:** comment lines only, built.
   - **`FlexEvaluationResponse.cs` and `BalanceResponses.cs`:** not touched (already done).

## Not built / not checked

**Not built:**
- any test file (TASK-15061-T's);
- an exception on a context piece;
- any cache of the read;
- a range or group exception (W2e-16).

**Not checked:**
- **Docker:** no Docker suite ran. The Docker Regression files listed above are expected red for cause A (CI-pending). Carry C-2's route fact and W2e-14's correction facts are TASK-15061-T's.
- **The reader's SQL** was not run against a database. The column names and types come from `init.sql:1031-1057`. Its parameters (TEXT id, INT year and month) match the sibling query at `PayrollExportService.cs:814-823`, which reads the same column types. The throwaway local PostgreSQL route was not used, because `init.sql` was not changed.
- **A damaged manifest carrying `false`** is sent as `false`, which the engine reads as no exception; replay does not refuse it. No writer produces `false`.

## Found, not fixed

1. **Inside the recheck, a database failure of the customs, HR-facts or (now) exception read propagates as an unnamed failure.** A configuration-read failure is mapped to the named 503 `RecordingConfigUnavailableException` (`PeriodCalculationService.cs:2425-2428`).
   - My reader follows the existing customs and HR-facts shape. Nothing is written in either case (the transaction rolls back).
   - Low; a consistency point for a later pass.

## Shortcuts taken

None.

## Gate results

| Gate step | Result |
|---|---|
| 1. `dotnet build StatsTid.sln -m:2`, under the lock | Exit 0. 0 errors, 145 warnings, the baseline. The only warning in a touched file is the existing CS0618 at `Payroll/Program.cs:391` (`:386` before my 5 lines). Nothing new. |
| 2. Unit / DemoSeed / Regression `Category!=Docker` | 2470/101 · 203/0 · 218/2. Every red is listed above with its cause (A: missing reader, 101; B: G1 and G4, 2). The static pay-inputs lock census is untouched: no lock changed. |
| 3. GOLDEN-CHECK `git diff --stat d4bd9613 HEAD -- <goldens, PayPin, DemoSeed golden, 99-demo-seed.sql, DrawFingerprintTests.cs>` | Prints nothing. |
| 4. `git diff --stat d4bd9613 HEAD -- src/RuleEngine tests frontend docs docker tools` | Prints nothing. |
| 5. Censuses | All four run, every hit classified (above). |

Each exit status was read from the unpiped command, through the lock script's `EXIT` line. One lock wait timed out (exit 99, behind `ORCH-GATE fe-vitest`) and was re-run as instructed. The lock was never touched.

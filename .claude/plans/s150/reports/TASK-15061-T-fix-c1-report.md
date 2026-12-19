TASK-15061-T-FIX-C1-REPORT

All six R-5a-170 items are closed in commit `0064a0cf` on top of `17232f99`, in the same worktree. The tree is clean, and the cluster, shim and exclude line are removed. The gate is green: build 0 errors and 145 warnings, Unit 2577, DemoSeed 203, Regression non-Docker 220. The one wire-body limit to know: the new unit fact pins each piece's first and last bytes, not the configuration object between them (see item 6). All Docker facts below ran on the local cluster and stay CI-pending.

## Per item

1. **End-to-end red observed.**
   - **Mutation:** new `15061-T/L-6`, "pay ignores the exception". The derivation freezes `(bool?)null` instead of `true`. Applied in place on `PeriodCalculationService.cs`, restored with `git checkout -- src`.
   - **Result:** all three `FlexCapExceptionPayTests` facts went red.
   - **Fact 4:** `Exception_CoversItsMonthOnly_JuneKeepsTheHours_JulyForfeitsAsOrdinary`.
     - Expected `CapState = EXCEPTION, Closing = 40.00, Removed = 0`.
     - Actual `CapState = FORFEITED, Removed = 3.0000, Closing = 37.0000`.
   - **Fact 4b:** `ExceptionWithinTheCap_RecordsWithinCap_AndTheStoredPiecesCarryTheMember`.
     - The record is still right (`WITHIN_CAP`, 40.00).
     - `Assert.All` fails on the stored pieces: Expected `"true"`, Actual `null`.
   - **Fact 4c:** `Correction_AfterAGrant_RecordsException_AndTheCorrectionEventCarriesTheState`.
     - Expected `EXCEPTION` and (37.00, 40.00).
     - Actual `FORFEITED` and (37.0000, 37.0000).
   - **Sentences rewritten:** `FlexCapExceptionPayTests.cs` class remark and the three facts' red conditions (the old `:41`, `:78`, `:123`, `:153`). The 404 claim is gone; at `d4bd9613` the route and table exist and pay ignores the exception, and each sentence quotes the red above.
2. **C-2 docstring.** `Concurrency/FlexCapExceptionRecheckTests.cs`, `MonthWithoutAnException_PostsNoFlexCapExceptionKey_AndIsRecorded`: it now says it runs on a stub, so it proves payroll's half only. The engine's half is fact 4's July leg.
3. **Production reader in the ten full-schema classes.** `PostgresFlexCapExceptionReader` over their own database, no expected value changed:
   - `AgreementCodeMarqueeTests`, `EmployeeProfileMarqueeTests`, `EmploymentEdgesTimelineTests`, `EmploymentWindowLiveRulesetTests`, `EmploymentWindowPayrollTests`, `LocalProfileActivationKeyTests`, `RecalcBlockedLiveRulesetTests`, `RetroactiveCorrectionWindowTests` use `_harness.Factory`.
   - `RetroactiveCorrectionTrailTests` uses its local `factory`.
   - `DatedConfigBoundaryTests` uses `_harness.Factory`.
   - **Run:** all ten plus `FlexCapExceptionPayTests` and `FlexCapExceptionRecheckTests`, 36 of 36 green (5 m 40 s).
   - The harness-DDL fixtures (`TestFixtures.BuildPcs` and the rest) keep the fake.
4. **Record.**
   - **Freeze class pointer:** the docstring in `FlexCapExceptionFreezeTests.cs` (line 98) now names `FlexCapExceptionRecheckTests`.
   - **G4 re-count:** 157 value changes per literal (`1.serialize` and `2.reserialize`), 314 in all, plus 2 added keys per literal. You and Fable are right; my earlier 320 was a line count of the diff file.
   - **G1 re-count:** 164 changed and 2 added on the `SegmentManifestCreated` line.
5. **Never-silent fact renamed** to `NoExceptionReader_Calculation_Throws_NamesRegistration_ReadsNoCustoms_CallsNoEngine_StoresNothing` (`FlexCapExceptionFreezeTests.cs`). Its docstring now states that it does not prove admission's earlier reads (HR facts, approval, hours) stayed unread.
6. **New unit fact** `TimelineRequestBody_PieceBytes_WithoutAndWithTheException` (`FlexCapExceptionFreezeTests.cs`, `[Fact]` at line 250).
   - **Fixed month:** June 2026, one piece.
   - **Body members, in order:** `employeeId, periodStart, periodEnd, settlementCutoff, pieces, entries, absences, previousFlexBalance, customaryDays, onFlexSchemeDayAfter`.
   - **Piece with no exception:**
     - starts `{"from":"2026-06-01","to":"2026-06-30","partTimeFraction":1.0,"agreementCode":"HK","position":null,"config":{`
     - ends `,"onFlexScheme":true}`
   - **Piece with an exception:** ends `,"onFlexScheme":true,"flexCapException":true}`, and equals the plain piece with only that key appended.
   - **Expected bytes** come from the pre-change anonymous-object serialization measured in TASK-15061's probe, not from a run of the new code.
   - **Limit:** the configuration object between the two literals is not pinned, because this task does not touch it.
   - **Red conditions:** the L-3 mutation or a null-writing record would change the ending. I did not re-run L-3 against this new fact.

## Gate
- **Build:** 0 errors, 145 warnings.
- **Unit:** 2577 of 2577 (2576 plus the one new fact).
- **DemoSeed:** 203 of 203.
- **Regression non-Docker:** 220 of 220.
- **Docker, local cluster:** the 36 above, CI-pending. They are the ten full-schema classes, `FlexCapExceptionPayTests` (3 facts) and `FlexCapExceptionRecheckTests` (4 facts).
- **GOLDEN-CHECK vs `d4bd9613`:** only `G1-events.golden` (1 line) and `G4-planinputs.golden` (2 lines).
- **`git diff --stat 17232f99 HEAD -- src frontend docs docker tools`:** prints nothing.
- **Cleanup:** the PG16 cluster on 55657 is stopped and deleted, the shim file and its `.git/info/exclude` line are removed, and `git status --short` is clean.

The mutation logs are in `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\` (`t61-fmut6.log`, `t61-fdocker.log`).
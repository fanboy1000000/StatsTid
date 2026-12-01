# TASK-15000 report (rule-engine, verbatim; branch `worktree-agent-afd9f2c9dede001e5`, tip `2b787308`)

**Summary for the product owner.** Until now the engine credited each paid absence with the hours stored on it, with no cap per day. That is wrong once a norm is lowered back in time: a vacation day saved at 7.4 h on a day now worth 7.0 h still credited 7.4 h, which is 8.8 h of flex nobody earned over June 2026 (QUAL-284).

There is now one function, `DayAllocation`, that hands out each day's budget: the planned hours minus the hours worked. It goes to the day's absences in a fixed order, and anything that doesn't fit is clipped and named, never silently. The flex credit and the `ABSENCE_CALC` pay line both use it, so payroll pays what flex credits.

The legal basis is Statens arbejdstidsaftale § 7 nr. 2 (a paid absence day counts as the hours the person should have worked) and ADR-043 D2, which names exactly this engine-side bound as the alternative to the save-time check. Where every absence fits its day, the output is byte-for-byte unchanged, which is why PIN-1 (the demo payslip pin) should not move.

**Branch:** `worktree-agent-afd9f2c9dede001e5`, tip **`2b78730859939d5581c97dca226d9b26848e4cbf`**, one commit on base `61b6acbd`. Nothing is merged.

### First action
- HEAD was `5b557e1e` (S149 C-5). Local master was `61b6acbd`. I fast-forwarded to `61b6acbd` before any work.

### What changed (new-file line ranges)
- `src/SharedKernel/StatsTid.SharedKernel/Calendar/DayAllocation.cs` (new, 1-161): the two records, the allocation function and the order table.
- `src/SharedKernel/StatsTid.SharedKernel/Models/ClippedAbsence.cs` (new, 1-29).
- `src/SharedKernel/StatsTid.SharedKernel/Models/AbsenceClassification.cs`:
  - 58-64: remark made true-now ("how much" is now `DayAllocation`).
  - 146-177: `QuotaTypes` and `FullDayOnlyTypes`.
- `src/SharedKernel/StatsTid.SharedKernel/Models/FlexEvaluationResponse.cs`:
  - 1-2: `using`.
  - 26-34: `ClippedAbsences`.
- `src/SharedKernel/StatsTid.SharedKernel/Models/TimelineEvaluationResponse.cs` 12-14: remark now says v4 and mentions the clipped rows.
- `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/AbsenceRule.cs`:
  - 29-44: remark made true-now.
  - 65-91: the four-argument `Evaluate` (stored hours), documented.
  - 93-121: new configured `Evaluate` overload.
  - 123-160: `DayInputs`, `AllocatedAbsence`, `AllocateByDay` (internal).
  - 162-183: the `Line` and `Result` helpers.
  - 178-200: remarks on `GetNormCreditHours` and `GetNormReductionHours` made true-now.
- `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/WeeklyTimelineCore.cs`:
  - 56-64: `TimelineCoreResult.ClippedAbsences`.
  - 112-115: the flex bullet.
  - 158-169: the v4 paragraph and the marker.
  - 179-181, 310, 327: plumbing.
  - 346-397: the credit and reduction come from `AllocateByDay`; the clip list is built and sorted by value.
- `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs`:
  - 369-395: `EvaluateAbsenceRule` takes `config` and `entries`.
  - 415-450: `EvaluateFlexBalanceWithPayout` also returns the clip list.
  - 549-562: the `ProfileConfig` and section remarks.
  - 665-667: the exception remark.
- `src/RuleEngine/StatsTid.RuleEngine.Api/Contracts/EvaluateAbsenceRequest.cs` 11-27: optional `Config` and `Entries`.
- `src/RuleEngine/StatsTid.RuleEngine.Api/Program.cs`:
  - 32: "six routes".
  - 56-72: the absence route passes both members and catches the refusal with a 400.
  - 83-105: flex passes the clip list through.
  - 147: timeline passes the clip list through.
  - 213-235: `ToFlexResponse` sets `ClippedAbsences`, null when empty.

### The contract 15000-T, 15002, 15003 and 15005 build on
- **Allocation function:**
  - `public static DayAllocationResult DayAllocation.Allocate(decimal planned, decimal worked, decimal customCredit, IReadOnlyList<DayAllocationRow> rows)` in namespace `StatsTid.SharedKernel.Calendar`.
  - Input row: `public sealed record DayAllocationRow(string AbsenceType, decimal Stored)`.
  - Result: `public sealed record DayAllocationResult(IReadOnlyList<decimal> Allocated, decimal CustomCredited)`. `Allocated` is index-aligned with `rows`.
  - `worked` is passed unrounded; the function rounds it with `Math.Round(worked, 2, ToEven)`. `planned` is passed already at `DayNorm`'s 2 dp.
  - A null row, or a row without a code, throws `ArgumentException`.
- **The two constants:** `AbsenceClassification.QuotaTypes` and `AbsenceClassification.FullDayOnlyTypes`, both `IReadOnlySet<string>`, ordinal.
- **The absence route:**
  - New members: `EvaluateAbsenceRequest.Config` (`AgreementRuleConfig?`) and `.Entries` (`List<TimeEntry>?`).
  - Neither sent: today's answer, stored hours, one line per row.
  - Both sent: the config is checked by `ProfileConfig`, then each line carries the allocated hours, and a row allocated 0 gets no line.
  - Entries without a config: 400 with "An agreement configuration is required."
  - A config without entries: 400 with "The time entries are required with an agreement configuration."
  - A config that is not the profile's own: the existing 400 sentence.
- **Clip record:** `public sealed record ClippedAbsence { required DateOnly Date; required string AbsenceType; required decimal Stored; required decimal Credited; }` (all init-only). On `FlexEvaluationResponse.ClippedAbsences` it is a `List<ClippedAbsence>?` with `[JsonIgnore(WhenWritingNull)]`, so null and absent from the JSON when empty. It is sorted by date, then code (ordinal), then stored descending, then credited descending. It names every row allocated below its stored hours, unpaid leave included; for an unpaid-leave row, `Credited` is the hours taken off the norm. It reaches both `evaluate-flex` and `evaluate-timeline` through `.Flex`.
- **What "stored" is:** `AbsenceRule.EffectiveHours`, meaning the row's own hours when positive, otherwise the 0-hour default at the day's fraction.
- **Planned and worked in the engine:** planned is `DayNorm.ForDay(day, WeeklyNormHours, fraction)`, so 0 on weekends and 7.4 h on holidays at full time. Worked is the sum of the day's entries.
- **Scale rule:** a row whose share equals its stored hours keeps the stored figure itself, scale included. Without this, `Math.Min(7.4, 7.40)` returns `7.40`, and a clip-free day's JSON would change from `7.4` to `7.40`.

### The order as built
1. **Paid codes without a quota:** `SICK_DAY`, `CHILD_SICK_DAY`, `CHILD_SICK_DAY_2`, `CHILD_SICK_DAY_3`, `CHILD_SICK_CALL_HOME`, `PARENTAL_LEAVE`, `LEAVE_WITH_PAY`. Each gets min(stored, room).
2. **Quota codes:** `VACATION`, `SPECIAL_HOLIDAY_ALLOWANCE`. Each gets min(stored, room).
3. **Full-day-only codes:** `CARE_DAY`, then `SENIOR_DAY`. Each takes all the room left. If both fall on one day, `CARE_DAY` takes it all and `SENIOR_DAY` gets 0.
4. **Reducing code:** `LEAVE_WITHOUT_PAY`, which gets min(stored, room left).
- The customary-day credit comes before all of these; it is 0 in the engine in W0.
- A code outside the classification takes no room and keeps its stored hours.

### Censuses (at `61b6acbd`, then at HEAD)
- **`weekly-timeline-v3`:** 16 lines in 12 files.
  - (a) The two `src` hits, `WeeklyTimelineCore.cs:154` and `TimelineEvaluationResponse.cs:12`, now say v4 at `:169` and `:13`. No `src` holder of v3 remains.
  - (b) 15000-T's, 14 lines in 10 files:
    - `FlexLedgerHostHarness.cs:166`
    - `ReplayEchoRuleEngine.cs:47` and `:66`
    - `ReplayFrozenInputsTests.cs:347`
    - `Regression/Segmentation/TestFixtures.cs:383` and `:446`
    - `EmploymentWindowPcsFixture.cs:449` and `:479`
    - `PayInputsRecheckTests.cs:82`
    - `SplitMonthPcsTests.cs:94`
    - `EvaluationModelMarkerTests.cs:29`
    - `RestPeriodNotCheckedTests.cs:293` and `:302`
    - `FrozenConfigRoundTripTests.cs:307`
- **`evaluate-absence|EvaluateAbsenceRequest|EvaluateAbsenceRule`:** 30 hits.
  - (a) Mine: `EvaluateAbsenceRequest.cs:5`, `Program.cs:54` and `:56`, `RuleRegistry.cs:15` and `:371`.
  - (b) TASK-15002's, unchanged: `PeriodCalculationService.cs:4744` and `:5021`. It still sends no members, so it still gets stored hours until 15002.
  - (b) Outside scope, the R-D1 legacy path: `WeeklyCalculationPipeline.cs:92` and `:229`.
  - (b) Unchanged, because they send neither member or only fake the path: 21 test hits in 13 files. These are `EngineConfigRequiredTests` (`:22`, `:219`, `:227`; it passes), the test fakes matching on the path (`EmployeeProfileMarqueeTests:473`, `EmploymentEdgesTimelineTests:335`, `EmploymentWindowLiveRulesetTests:537`, `EmploymentWindowPayrollTests:633`, `TestFixtures:317`, `EmploymentWindowPcsFixture:492`, `EmploymentWindowSegmentSkipTests:157` and `:166`, `MonthEndCrossingTests:335`, `PcsNeverSilentTests:314`, `SplitMonthPcsTests:111`), and comment mentions (`PlannerBypassGuardTests:29`, `:57`, `:59`; `WeeklyCalculationPipelineFetchFailureTests:72`; `WeeklyPipelineOnCoreTests:35`, `:195`).
- **`EffectiveHours|GrantsNormCredit|ReducesNorm` in `src`:** 12 hits, all (a).
  - `AbsenceRule.cs` (9 hits) and `WeeklyTimelineCore.cs:338-341` (4) now read through `AllocateByDay`.
  - `AbsenceClassification.cs:59` was a remark and has been rewritten.
  - `GetNormCreditHours` and `GetNormReductionHours` stay unbounded stored-hour sums with no production caller (tests only); their remarks now say so.

### Measured
- Build: 0 errors, **146 warnings**, the baseline exactly, with no new rule ids.
- Unit: 1862 passed and 2 failed, out of **1864**.
- DemoSeed: **180/180**.
- Regression (`Category!=Docker`): **179/179**, including `EvaluateAbsence_RequestWithoutConfig_Still200`.

### Brief contradictions
- None of substance. Every pointer I checked matched the code: `WeeklyTimelineCore.cs:154` and `:331-342`, `AbsenceRule.cs:20-33`, `:60-82`, `:146-152`, `RuleRegistry.cs:371`, `Program.cs:54-63`, `AllocationBalance.cs:86`, `FullDayOnlyGuard.cs:17`, `EntitlementMapping.cs:56-76`, pipeline `:133` and `:229`, `EngineConfigRequiredTests.cs:218-248`, and the 12-file BC-5 count.
- One small note on the census-2 command: it matches pipeline `:92` and `:229`, not `:133`. Line 133 is the call to the helper, and `:229` holds the URL.

### Declared deviations
- **Half-sent absence requests are refused with a fixed 400.** R-D1 does not cover a request carrying one of the two new members, so this is my reading. A config without entries would bound a worked day as if it were empty, and entries without a config cannot be bounded at all. Both refusals are value-free sentences (SEC-039).
- **Clipped unpaid-leave rows are named in `ClippedAbsences`.** The ledger says the list holds rows "credited below stored". I include unpaid leave because an unpaid row allocated 0 also loses its pay line, and the zero-line rule only holds if the row is named.

### Not built / not checked
- Not built here: the payroll caller (TASK-15002), every test file (TASK-15000-T), the Backend's use derivation (TASK-15003), the screen (TASK-15005), the planned-hours function (W2a), customs (W2b, so the engine passes `customCredit = 0`), and a per-day freeze of the full-day-only flag (declined).
- `DayAllocation` does not refuse negative inputs. No engine path produces one, since `EffectiveHours` is always > 0 and `DayNorm` is never negative.
- On the absence route, a null element in `entries` gives a 500, as a null absence already does today.
- **Interim state until 15002 merges:** payroll sends no config to the absence route, so its `ABSENCE_CALC` lines stay at stored hours while flex is already bounded under the v4 marker. This only matters in a clipped month, which no demo data has.
- Docker facts are CI-pending: PIN-1 2/2 at CI-W0, the register example, and the zero-use day end to end. I verified the arithmetic outside the repo with a throwaway probe at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\a53199d4-d7a2-4817-b112-717c0da76e21\scratchpad\probe15000\Program.cs`. Results:
  - 3.7 + 3.7 on a 3.7 h day gives 3.7 and 0.
  - Sick 3.7 + vacation 3.7 on a 7.0 h day gives vacation 3.30, in either input order.
  - Unpaid 7.4 on a day worked 4 h, beside sick 2 h, is bounded to 1.40 after the sick credit.
  - A care day on an 8.0 h day gets 8.00; a vacation day there gets 7.4.
  - Worked 3.33 and 3.3333 both give 4.07.
  - The register month (35 h, 22 vacation days) closes at delta 0.00, with 22 lines of 7.00 and 22 clipped rows.
  - At 37 h nothing is clipped, and credits are 162.8, the same as today's.
  - The zero-use day has no `VACATION` line and is named.
  - The JSON omits the field when it is empty.

### Found, not fixed
- `AbsenceRule.GetNormCreditHours` and `GetNormReductionHours` (`AbsenceRule.cs:178-200`) have had no production caller since S145. They are dead code pinned by `AbsenceRuleTests` and `RegressionTests:369`. I corrected their remarks, which wrongly claimed "Used by FlexBalanceRule"; retiring the methods is a candidate for later.

### Shortcuts taken
- None.

### Gate results
1. Build: 0 errors, 146 warnings, matching the baseline.
2. Suites as above. The **expected reds, both the v3-marker pins TASK-15000-T moves:**
   - `StatsTid.Tests.Unit.Rules.EvaluationModelMarkerTests.Timeline_EvaluationModel_IsWeeklyTimelineV3`
   - `StatsTid.Tests.Unit.Rules.RestPeriodNotCheckedTests.ReplayMarker_IsWeeklyTimelineV3_RestCheckMovedNone`

   There are no other reds. The other v3 holders are stubs and comments, which stay green.
3. GOLDEN-CHECK: `git diff --stat 61b6acbd HEAD -- <the four golden paths>` printed nothing.
4. Censuses: classified above.

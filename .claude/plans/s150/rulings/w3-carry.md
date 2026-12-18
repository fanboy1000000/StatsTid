Carries to the W3 briefs (TASK-15070 … 15076 and their passes), collected from S150 W2b and W2c. Each line names its source in the sprint log.

- **TASK-15070 / 15071 / 15076, F1's retirement** (TASK-15030's report, R-D47):
  - The 15 remarks made false outside the engine: `PeriodCalculationService.cs:40-43`, `:701`, `:879-882`, `:1648-1653`, `:5102`, `:5419`; `HrBackdateWorklistRepository.cs:64`, `:162`, `:693`, `:717`, `:1454`; `IPriorPeriodApprovalReader.cs:11`; `RetroactiveCorrectionService.cs:645`, `:677`; `ApprovalEndpoints.cs:2158`; `WeeklyContext.cs:4-20`; `PlanInputs.cs:45`; `SplitBehavior.cs:32`.
  - The marker example values at `PeriodCalculationService.cs:729` and `PlanInputs.cs:82` (R-5a-127).
  - EE2's name (`EmploymentEdgesTimelineTests.cs:136`, `…_SeptemberSettlesWeek_…`) and `:122-124` carry the weekly premise. If it is renamed, move the citation at `WeeklyPayrollTests.cs:368-369` (R-D50).
- **TASK-15071 / 15072:** `AgreementConfigRepository.cs:734`'s reason for `HasOvertime` / `HasMerarbejde` is false (TASK-15030's report).
- **TASK-15072-T, `normPeriodWeeks` retires** (R-5a-136; Fable c2 NOTE on the retirement stack). These facts use the norm period as "the value that changed":
  - `TxContractTests.cs:652`;
  - `PayInputsLockCensusTests.cs:1082-1091`;
  - `ConfigDateValidationTests.cs:448` and the arm near `:548`;
  - `PositionOverrideAtomicHttpTests.cs:240`;
  - `PositionOverridePreconditionHttpTests.cs:162`;
  - `S118PositionOverrideSpecRuntimeTests.cs:114`, `:155`.

  Deletion-only edits would hollow each one, as TASK-15041's did. **Re-pin each on `WeeklyNormHours`,** with distinct values on Mondays, each proven red by a mutation.
- **The W3 RETIRE-CHECK census:**
  - `WeeklyPayrollTests.cs:611` cites `PositionOverrideConfigs.cs:27-36`, which moved (Fable c2 NOTE);
  - whether to rename the free-text key in `Sprint6SecurityTests` and `Sprint7ApprovalTests` rather than allow-list it (allow-list entry 7).
- **QUAL-290** (the legacy migrator is single-run) is registered; no W3 action unless the migrator is reused.
- **TASK-15073, the norm-check row's month norm** (R-5a-139 item 7; both lenses' NOTE on the TASK-15043 stack).
  - **The defect:** `WeeklyTimelineCore.cs:271-279` sums `DayNorm.ForDay`, so `NORM_CHECK_37H.NormHoursTotal` for April 2026 is 162.80 h. Flex settles on `MonthNorm`: 19 × 7.40 = 140.60 h, with holidays out.
  - **The order:** when TASK-15073 makes the row report the month norm, the figure must be the flex `MonthNorm` (holidays out), never a sum of day norms.
  - **Proof:** hand it TASK-15043-T's red pin (its report's "Found, not fixed" 1).
- **From CI-M2's read-off (2026-12-18), for whichever W3 test pass touches payroll first:** `PayrollSegmentRequestWithoutConfigTests`' `RecordingHandler` records into a plain `List<Exchange>` (`:193`, `.Add` at `:211`), but the per-segment lane sends its three engine calls at once through that one handler (`PeriodCalculationService.cs:5352`, `Task.WhenAll`). Concurrent adds can drop entries. Run H attempt 1 showed `RefusedByTheFixedSentence_NothingWritten` red with no `evaluate` exchange recorded; attempt 2 on the same tip was green. Make the recorder thread-safe (`ConcurrentQueue<Exchange>`, or a lock around the add). Census the other recording handlers that a parallel lane can reach for the same pattern. Test code only; the product's parallel calls are correct. Source: SPRINT-150.md, "CI-M2 — the read-off".
- **Added 2026-12-18 (a gap found by the W3 group-A planner):** the sprint log (around `SPRINT-150.md:5976`) says R-D60's "week by week" remarks were carried here, but no line was written. R-D60 (`d60.md:34`) carries to W3 the "week by week" remarks at `PeriodCalculationService.cs:40`, `:883`, `:1721`, `:1730-1731`, `:5209` and `PlanInputs.cs:43-47` (lines at TASK-15043's time). The planner re-anchored them at `11b47f84` to `PeriodCalculationService.cs:40`, `:922`, `:1830`, `:1839-1841`, `:5324`, and drafted them into group A's briefs.
- **To TASK-15076, from TASK-15073's report (2026-12-18, "Found, not fixed" 1):** `DayNorm.ForDay` (`src/SharedKernel/StatsTid.SharedKernel/Calendar/DayNorm.cs:52-53`) has no production caller after TASK-15073, and it ignores søgnehelligdage, so a future caller would bring back the defect TASK-15073 just removed from the norm row. TASK-15076 (`rule-engine`, the calendar's deletions) deletes it, with a deletion grant for its `DayNormTests` facts, unless a census at its dispatch finds a caller. Its dispatch ruling settles the grant.
- **To TASK-15076, from the TASK-15073 stack's Step 5a (R-5a-174):** `DayNorm.cs:42` ("use `ForDay` when the date is known") points at the holiday-blind `ForDay`; it goes or is made true with `ForDay`.
- **To TASK-15072, from the same review:** `init.sql:170-191`, the norm row's display name "Weekly Norm Check 37 Hours", now names a month norm; a candidate for TASK-15072's `init.sql` edit (reseed).
- **To TASK-15076, from TASK-15073-T's fix cycle 1 (MU-41, observed):** the guard `if (day > _periodEnd) return -1;` in `PieceIndexOn` (`MonthlyTimelineCore.cs:540-541` at `f5c23ac6`) is dead: removing it changes no Unit result, because the day loops and `IsInPeriodAndEvaluated` already stop at `PeriodEnd`. `Core_PiecesBeyondPeriodEnd_DoNotGovern`'s red condition is now leg 2 (L-6). TASK-15076 (`rule-engine`) may delete the guard with `ForDay`, or leave it with a true remark; its dispatch ruling decides.
- **To TASK-15071, from TASK-15070's report (2026-12-18):** `ApprovalEndpoints.cs:2177-2186` (the reopen hook's remark) still says the next month's export is serialised against a reopen through Do 7; since TASK-15070 that is false: a reopen and the next month's export can both commit with no row. This is R-D88's recorded window 15070 → 15071; TASK-15071 removes the hook's row write and makes the remark true.
- **From the TASK-15070 stack's Step 5a, cycle 1 (R-5a-177, 2026-12-18):**
  - **To TASK-15071:** `ApprovalEndpoints.cs:2190` ("Pinned by PriorMonthExportRaceHostTests") is false too: that test now pins that the next month's export does not wait on the previous month's approval row. The reopen-hook range is `:2177-2190`.
  - **To TASK-15071-T:** `tests/StatsTid.Tests.Unit/Worklist/BackdateWorklistResidualDerivationTests.cs:127` names the deleted `EnsureNoMidWeekAgreementChange`.
  - **Recorded limit (Fable NOTE 1, unproven):** a correction names the next month only when it changed the closing that month opened at. The next month also reads the corrected month's last day, for a shift that crosses midnight. No route stores a time entry with clock times today (`reports/W3-midnight-crossing-trace-report.md`), so nothing can cross. If a clock-time writer returns, re-read Q7 (b)'s closing test for the crossing tail.
- **From the TASK-15070 merge's RETIRE-CHECK (`afff4e98`, 2026-12-18):**
  - **To TASK-15072-T:** `tests/StatsTid.Tests.Unit/Payroll/SplitMonthPcsTests.cs:75`: a stub engine row still sends `normPeriodWeeks = 5`. That is a rule-result member no engine sends since TASK-15073, not the configuration field. The census gives the term's test hits to 15072-T, so remove it there. Nothing reads it; the deserialiser skips it.
- **From the TASK-15071 stack's Step 5a, cycle 1 (R-5a-179, 2026-12-18):**
  - **To TASK-15092-T:** `tests/StatsTid.Tests.Unit/Worklist/BackdateWorklistDerivationTests.cs:380` (at `a6b55408`) keeps a dead `if (blocked)` branch naming `QUAL-149`, and older docstrings name the retired mutation ids `MB-6p` and `M-4`. Remove both when the file is edited.
  - **To TASK-15092 / -T:** if TASK-15092 touches the derivation's default arm, add a unit fact that a stored trigger of an unknown kind (for example `PRIOR_MONTH_REOPENED`) still reads and derives no block (Fable NOTE 6).

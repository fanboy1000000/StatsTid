# TASK-15002 report (payroll-integration; branch `worktree-agent-a4ec95883855fb285`, tip `d9e39ceb`, one commit on `784d8a39`) — Orchestrator's faithful condensation of the agent's report; the full text is in the agent transcript

**Summary for the product owner.** TASK-15000 taught the engine to give each absence no more than its day allows. Payroll still called the engine without the day's configuration and work, so its vacation and sick-pay lines stayed at the stored hours while flex was already bounded. Payroll now always sends both on that call, so the pay line pays exactly what flex credits.

The engine's clip list now reaches:
- the calculation result;
- the `/calculate-and-export` response;
- the two export events, `PayrollExportGenerated` and `RetroactiveCorrectionRequested`.

When nothing is clipped, nothing changes shape: the field is left out. Every demo absence fits its day, so the demo payslips should not move.

## First action
HEAD was `5b557e1e`; fast-forwarded to local master `784d8a39` before any work.

## What changed
- **`PeriodCalculationService.cs`**
  - 4774: the absence task passes `segmentConfig` and `segmentEntries`.
  - 5011-5044: `CallAbsenceRuleAsync` takes `config` and `entries`, sends `{ profile, absences, periodStart, periodEnd, config, entries }`, and is written with `EngineRequestOptions`.
  - 1141: `ClippedAbsences` on the flex write.
  - 1748-1751: the success result carries `timeline?.Flex.ClippedAbsences`, with empty normalized to null. The refused result at `:1606` is deliberately unchanged, because no figure leaves a refused calculation.
  - Remarks at 314-322, 334-335, 1104-1108, 4753-4757 and 5011-5020 rewritten true-now.
- **`PayrollExportService.cs`**
  - 405-407: `ClippedAbsences = flex?.ClippedAbsences` on `PayrollExportGenerated`.
  - 1033-1038: new `FlexLedgerWrite.ClippedAbsences`.
  - Summaries at 941-942 and 1006-1007.
- **`RetroactiveCorrectionService.cs`** 505-507: `ClippedAbsences = newResult.ClippedAbsences` on `RetroactiveCorrectionRequested`.
- **`PeriodCalculationResult.cs`** 29-39: `IReadOnlyList<ClippedAbsence>? ClippedAbsences` with `[JsonIgnore(WhenWritingNull)]`.
- **`WeeklyCalculationPipeline.cs`** 92-94: comment only, now true. The pipeline sends neither member and gets stored hours (R-D1).

## The wire and the clip list
- **Both parameters are non-nullable,** so payroll cannot send a half request (R-D1). A segment with no work sends `entries: []`.
- **`ClippedAbsences` path.** It is read once, from `TimelineEvaluationResponse.Flex.ClippedAbsences`, and travels result → `FlexLedgerWrite` → `PayrollExportGenerated`. `RetroactiveCorrectionService` reads `newResult.ClippedAbsences` into `RetroactiveCorrectionRequested`. Nothing goes onto `SegmentManifestCreated` or the export record (NR-1).
- **The Rule Engine remarks the Orchestrator asked to re-check** (`RuleRegistry.cs:373`, `AbsenceRule.cs:41`, `:69`, `WeeklyTimelineCore.cs:163`, `EvaluateAbsenceRequest.Config`) are each true with this change.

## Measured
- **Build:** 0 errors, 146 warnings (full `--no-incremental` build; log `scratchpad\build15002.log`).
- **Suites:** Unit 1902/1902, DemoSeed 180/180, Regression `Category!=Docker` 185/185, all on the final tree.
- **GOLDEN-CHECK:** empty. G1 did not move, so G1-R is not engaged.

**In-process wire probe** (`scratchpad\probe15002\Program.cs`):
- **(0)** Profile, absences and dates are byte-identical under `EngineRequestOptions` and the old `JsonOptions`.
- **(0b)** The config written with the old `JsonOptions` throws `JsonException` at the engine host's binder (`NormModel` as a string). **Keeping `JsonOptions` would have refused every payroll month.**
- **(1)** Register example (HK, June 2026, 35 h, 22 × 7.4 h vacation): 22 lines of 7.0 h, 154.0 h in total.
- **(1b)** At 37 h: 22 lines of 7.4; the JSON is `7.4`, scale kept (the PIN-1 argument).
- **(2)** Zero use (sick 3.7 + vacation 3.7 at 18.5 h): one line, `SICK_DAY 3.7`, no `VACATION` line; the clip list names `2026-06-02 VACATION 3.7->0.00`.
- **(3)** Vacation 7.4 on a day worked 4 h at 37 h: `VACATION 3.4`.
- **(4)** A config from another OK version: `AgreementConfigRefusedException`.

**Parity, checked in code.** Pay line and flex credit split each day from the same inputs: planned hours (config `WeeklyNormHours` × fraction, per segment from the segment's own profile), worked hours (the sum of the day's normalized entries) and absences (one list, same order).

## Censuses
- **`evaluate-absence`:** 36 hits (10 src, 26 tests).
  - Edited: 5 (a).
  - Unchanged and true: 5 src (b), including the pipeline's call at `WeeklyCalculationPipeline.cs:231`, which sends neither member (R-D1).
  - Test fakes that keep answering the new payload: 26 (b).
  - None of class (c).
- **`ClippedAbsences|new PeriodCalculationResult|new PayrollExportGenerated|new RetroactiveCorrectionRequested`:** 66 hits.
  - Edited: 14 (a).
  - The refused result at `:1606`, unchanged by rule: 1 (b).
  - TASK-15000/15001's src: 10 (b).
  - Tests: 41 (b), all compiling unchanged. Many are prefix matches on `...AuditMapper()`.
  - None of class (c).

## Brief contradictions
- **BC-10.** The pipeline does call `/evaluate-absence`, at `WeeklyCalculationPipeline.cs:231`, with neither member. TASK-15000 made the members optional, so **no STOP**. Confirmed against the code.
- **`:1604`** (now `:1606`) is the refused result. The clip list is set only on the success result.
- **Not named in the brief:** the absence call had to move from `JsonOptions` to `EngineRequestOptions` (probe 0b).
- **Verified as stated:** `:4750`, `:4764-4765`, `:5012-5021`, `:5143`, `PayrollExportService.cs:385`, `RetroactiveCorrectionService.cs:476`, `:3379-3388`, `ReplayRefusedException.cs:40`, pipeline `:92` and `:93`.

## Declared deviations
- **`FlexLedgerWrite.ClippedAbsences`, a member not named in the ledger.** The only `ExportAsync` caller is the payroll host's `Program.cs`, which is outside the authorized files. Carrying the list on the flex write needs no `Program.cs` edit.
- **The clip list is carried under `UNTRACKED`,** where the flex balances are not. The month's `ABSENCE_CALC` lines are bounded regardless, so the list still explains a pay line below stored hours.
- **The serializer switch** on the absence call (`EngineRequestOptions`).
- **Empty normalized to null** at the result.
- **Remarks 3-5 rewritten** beyond the two the brief names, because the change made them false (PAT-032).

## Not built / not checked
- **No test file.** TASK-15002-T owns: R-D1's pin that payroll's request carries both members; the result and both events carrying the list; the v3-refused replay fact; AC-0.1's payroll half.
- **The `/recalculate` response (`RetroactiveCorrectionResult`, `RetroactiveCorrectionService.cs:793`) does not carry the clip list;** only its event does. The S146 precedent mirrors the event's flex members onto that response.
- **The audit rows do not carry the clip list.**
  - `PayrollExportGeneratedAuditMapper` and `RetroactiveCorrectionRequestedAuditMapper` (Infrastructure, outside scope) pick their keys explicitly, and no task is assigned them. R21 covers only `EntitlementBalanceRevalued`'s mapper.
  - **Catalog row for the Orchestrator:** both events carry an optional event payload key `clippedAbsences`, a list of `{date, absenceType, stored, credited}`, present only when a row was clipped. It is not projected into `audit_log.details`.
- **The record-less `UNTRACKED` zero-line month** (R-17) writes no event, so a clip there is visible only in the response.
- **CI-pending (Docker):** PIN-1 2/2 at CI-W0; AC-0.1 end to end; AC-0.3; the real-engine payroll facts.

## Found, not fixed
**`tests/StatsTid.Tests.Regression/Payroll/EmploymentWindowPayrollTests.cs`**, for TASK-15002-T:
- The stub at `:633-647` and the class remarks at `:52-53` model the four-argument stored-hours rule and ignore `config` and `entries`.
- The fact `MidMonthFractionChange_EmployeeProfileChangeBoundary_NormScalesPerSpan_VacationDayCountFlat` puts vacations on days that also carry 7.4 h entries. The real engine, given those entries, would allocate the vacations 0 and emit no line.
- The fact stays green because the stub decides the answer, but its comment at `:234-235` ("exactly as the real rule would") is now untrue for payroll's request.

## Shortcuts taken
None.

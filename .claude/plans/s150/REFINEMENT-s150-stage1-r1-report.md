# Report — S150 refinement r1 (planner, 2026-11-30, at `5b557e1e`)

Refinement written: `.claude/plans/s150/REFINEMENT-s150-stage1-r1.md` (256 lines). Nothing else was edited; nothing was committed; no build or test was run.

## What I verified (opened at `5b557e1e`)
- **The engine credit and the pay line:** `WeeklyTimelineCore.cs` in full; `AbsenceRule.cs` in full; `FlexBalanceRule.cs` in full; `DayNorm.cs` in full; `RuleRegistry.cs:55-128`, `:255-300`, `:340-400`, `:440-500`; `EvaluateTimelineRequest.cs`, `TimelineEvaluationResponse.cs`, `AgreementRuleConfig.cs`, `PlanInputs.cs` in full.
- **Payroll:** `PeriodCalculationService.cs` at `:282`, `:901-927`, `:1319-1327`, `:1480-1530`, `:1630-1700`, `:1800-1830`, `:1915-1950`, `:2336-2345`, `:2480-2510`, `:3370-3395`, `:3745-3760`, `:3940-3965`, `:4000-4012`, `:4345-4370`, `:4470-4550`, `:4730-4800`, `:5200-5212`; `FlexLedgerOpening.cs:1-130`; `RetroactiveCorrectionService.cs:660-690`; `PayrollExportService.cs` (the `FOR SHARE` lines); `ProjectionHoursReader.cs:40-55`, `:105-120`.
- **Backend:** `SkemaEndpoints.cs:2055-2215`; `ConsumptionCalculator.cs` in full; `EmployeeProfileEndpoints.cs:1095-1135`, `:2020-2066`, `:2166-2168`; `ApprovalEndpoints.cs:2050-2100`, `:2498-2530`, `:2555-2625`; `EmploymentDateEndpoints.cs:990-1006`; `EmployeeHrFactsEndpoints.cs:25-45`; `CustomaryDayEndpoints.cs:36`, `:370-390`; `AgreementConfigEndpoints.cs:515-519`; `ConfigEndpoints.cs:303-307`; `EntitlementMapping.cs:50-80`; `DailyNormCalculator.cs` method map.
- **Infrastructure, SharedKernel, Orchestrator:** `ConfigResolutionService.cs:100-290`; `HrBackdateWorklistRepository.cs` trigger constants and `:585-600`; `CentralAgreementConfigs.cs` caps and the AC variants; `PositionOverrideConfigs.cs` (grep); `DanishPublicHolidays.cs:30-62`; `WeeklyContext.cs` members; `WeeklyCalculationPipeline.cs:1-60` and its rule ids; `TaskDispatcher.cs:85`.
- **Schema and demo:** `init.sql:160-172`, `:360-410`, `:900-1050`, `:1507`, `:1770-1790`, `:2680-2700`; `DemoGenerator.cs:530-668`; `AllocatedMonthBuilder.cs:1-140`; `DanishHolidays.cs:1-80`; `ConfigStageSeed.cs` (grep); the PIN-1 harness, `PinnedWorlds.cs`, `DemoPinSeedSelectionTests.cs`, both goldens (non-`NORMAL_HOURS` lines and per-employee sums); `G4-planinputs.golden` (head).
- **Frontend (grep):** `ProfileEditor.tsx`, `AgreementConfigEditor.tsx`, `WorklistList.tsx`, `HrFactsSection.tsx`, `BalanceSummary.tsx`, `TeamOversigt.tsx`.

## Census corrections (claim → what the code shows)
1. **A §1 / register: "the only revaluation is on a profile change".** True, but incomplete: that revaluation divides the stored hours by the new day with **no clip** (`EmployeeProfileEndpoints.cs:2166-2168`), so a backdated full-time → half-time change records a stored 7.4 h vacation as 2.0 days used, and the engine still credits 7.4 h on a 3.7 h day. QUAL-284 therefore also arises from the employee-profile route, not only from a dated config. Neither census says so.
2. **A §2 and B §2: the caps.** Both name the central and the legacy local cap only (B: "two plus-cap fields coexist"). A third, central-level cap reaches pay: the position override gives AC `DEPARTMENT_HEAD` 200 h (`init.sql:1773-1777`; `PositionOverrideConfigs.cs:28`, `:33`; applied `:78`). S1-7 must retire it too. (`role_config_overrides.max_flex_balance`, `init.sql:2690`, is not read by pay.)
3. **A §7: "W2's three cases".** The census does not mention that the absence picker never skips public holidays (`DemoGenerator.cs:656-668`). Under stage 1 this matters: `demo_styx1_0016`'s 137.9 worked hours in December 2025 fit 19 worked days, so one of its three vacation days is probably 25 or 26 December (an inference from the golden; I did not run the generator).
4. **A §7: "a surplus above the 37 h cap is unreachable (inference; I did not read `DayShapes`)".** Confirmed: shapes 8.0/7.4/7.4/6.5 h (`AllocatedMonthBuilder.cs:42-48`) average below 7.4 h a day.
5. **A §2: "The Orchestrator pipeline calls `NORM_CHECK_37H`, `SUPPLEMENT_CALC` and `OVERTIME_CALC` (`:99,111,123`)".** It also calls `ABSENCE_CALC` and `FLEX_BALANCE` (`WeeklyCalculationPipeline.cs:5-12`), with the compiled config (`:94`; QUAL-262).
6. **A §3: payroll uses `WeeklyContext` at "`:3753`, `:3890`, `:3948`, `:4004`".** The uses are `:3754`, `:3890`, `:3948` and `:4448-4450`; `:4004` is not a `WeeklyContext` call (`:4009` calls `EmployedContextDays`).
7. **A §2: the central cap "built at `206-219`, written at `:246`".** The legacy local branch is `ConfigResolutionService.cs:217-223` (census B is right); `:206` is the variable.
8. **A size signal: "`WeeklyTimelineCore` (505 lines)".** 504.
9. **B §6: the AC variants.** Correct formula, but `AC_TEACHING`'s annual norm is **1,680 h**, not 1,924 (`CentralAgreementConfigs.cs:250`, `:274`), which sharpens RQ-d.
10. Confirmed as stated: sick days credited at stored hours (`AbsenceRule.cs:146-152`, `:139-140`, `:29-31`); the Skema bound lines (`SkemaEndpoints.cs:2067`, `:2110`, `:2118`, `:2121-2122`, `:2204`); the marker (`WeeklyTimelineCore.cs:154`); the lock and no-lock writers; the worklist triggers; the HRP-024 trigger path (`PeriodCalculationService.cs:4476-4489`, `:4513-4544`); the holiday table's only reader (`ApprovalEndpoints.cs:2507`).

## Contradictions in the ADR, the build input and the register (existing-code claims)
- `ConfigResolutionService.cs:237-239` / `:237-243` (ADR-043 config stage; build input S1-7) → the legacy branch is `:217-223`, the rebuild `:239-282`.
- `ConfigResolutionService.ValidateLocalOverride` (`:324-327`, ADR-043 D6) → no longer exists in `src` or `tests`.
- `CentralAgreementConfigs.cs:23`, `:46`, `:77`, `:108`, `:131`, `:162` and `:193`, `:218`, `:243`, `:268` (ADR D6; build input S1-7) → `:26`, `:48`, `:78`, `:108`, `:130`, `:160`; `:190`, `:214`, `:238`, `:262`.
- `AgreementRuleConfig.cs:43-44` for the thresholds (ADR "What it retires"; build input) → `:42-43`.
- `ApprovalEndpoints.cs:2119` / `:2116-2127` for the send check (ADR D9) → the holiday read is `:2507`, the coverage test `:2585`.
- `ApprovalEndpoints.cs:1810` for the `PRIOR_MONTH_REOPENED` writer (build input S1-4) → `:2168`.
- `DailyNormCalculator.cs:154-166` for the screens' norm (build input S1-2) → the month norm is `:366-420`.
- `init.sql:367`, `:380`, `:397` for Grundlovsdag (ADR, build input) → `:373`, `:386`, `:403`.
- **The QUAL-284 row:** "Sick days are credited at planned hours since S147 and are immune" → false (`AbsenceRule.cs:146-152`); also `SkemaEndpoints.cs:2065` → `:2067`, `WeeklyTimelineCore.cs:312-342` → the credit loop `:331-342`.
- HRP-024 and HRP-001b say "retires … in S148 stage 1" → stale sprint label (stage 1 is S150).
- `SYSTEM_TARGET.md:234` says `MaxFlexBalance` "retires … S148 stage 1" (stale label) and still lists `NormPeriodWeeks`.

## The Orchestrator's calls against the code
- **QUAL-284 wave 0, PIN-1 byte-identical:** holds. Demo absences are 7.4 h on days with no generated work, the pinned months resolve the seeded profile, the 37 h central norm applies, and on the weekly core a holiday carries 7.4 h; so planned − worked = stored on every demo absence. The golden holds no marker. To be proven at CI-W0.
- **The sick-day record correction:** confirmed; the refinement treats every credit-class type as in scope.
- **HRP-024:** confirmed: the check can only fire through context days (`:4479`); the ledger's `payroll-prior-month-not-recorded` / `-stale` refusals are independent and stay. HRP-001b retires with it.
- **"Honouring customs adds draws?":** honouring them in the *worked hours* adds none (`AllocatedMonthBuilder` is RNG-free, `:29-34`). The separate risk is the *absence picker* landing on a holiday (item 3 above); a draw-free shift keeps every seed.
- **"A flex payout becomes forfeiture above the cap":** consistent; note that the 1:1 cash action is not in the `flex_above_cap_action` vocabulary (`init.sql:928`, `'FORFEIT'` only), so `FLEX_PAYOUT` is unreachable in stage 1 unless the vocabulary widens (the refinement proposes widening it).
- **"The HR facts … join the pay-inputs lock and the worklist with their first reader":** only flex membership has a stage-1 reader; the regime's first reader is stage 2 (R-21). The refinement freezes membership only and lets a regime-only edit move nothing.
- **"The central caps become nullable":** drafted as ruled (ADR D6), but see "Needs a ruling".
- **The ADR's June 2025 worked example** (`ADR-043:69-77`) closes at 0.00 h only under stage 2 (it removes the ordered 6 h from flex); under stage 1 the same month closes at **+6.00 h**. The refinement pins the stage-1 figure, so no test is written against the stage-2 number.

## Needs a ruling
1. **A nullable, unread central cap.** D6 says the central fields "become nullable and are seeded null" and "caps live only in the local profile". Read together, the central `max_flex_balance` (and now the position override's) would be a column nobody reads; if an editor still offers it, it is a silent no-op field, the QUAL-233 class of defect. r1 drafts "nullable, seeded null, unread, no longer offered by the editors". Dropping the columns instead is simpler and matches `SYSTEM_TARGET.md:234` ("retires"), but departs from D6's wording, so it is the Orchestrator's call (with an ADR note).
2. **The position override's 200 h cap** (correction 2) is not named in the ADR's retirement table. r1 retires it with the central caps on D6's reasoning; the Orchestrator confirms it is in S1-7.
3. **The manager's cap exception (HRP-029) and the 1:1 cash action** are in stage 1 by ADR D6's table and the build input's hand-offs, but neither is an S1-n row. r1 includes both (W2e) and puts the exception first in the cut order.

## Points I could not settle
- Whether world 47 really holds a vacation on 25 or 26 December (inferred, not run).
- Whether `EnsurePayInputsUnchanged` compares a new member on `FrozenConfigRun` without a change (it compares "its key, and its configuration by value"); the plan must check before P-8 relies on it.
- Whether S149's G1 golden carries plan inputs (through `SegmentManifestCreated`) and G2 the flex record; r1 assumes G4 moves in W1, and G1/G2 may move.
- The exact meaning of the "daily credit cap" (assumption 4 in the refinement); the column has no comment saying.
- Which agent owns `src/Orchestrator/**`, `src/SharedKernel/**/Segmentation/**` and `tools/StatsTid.DemoSeed/**`: none of the documented scopes covers them, so the plan must declare each task's files (`docs/AGENTS.md:44-70`).

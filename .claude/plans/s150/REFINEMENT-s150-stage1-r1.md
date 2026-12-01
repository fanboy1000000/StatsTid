# Refinement — S150: ADR-043 stage 1, QUAL-284 first — r1

| | |
|---|---|
| **Status** | r1, a draft for Step 4 (Codex and the Fable `reviewer`). Requirement questions go to the `adjudicator`; one owner question. |
| **Drafter** | `planner` (Opus 5.5), 2026-11-30. Drafts only; rules nothing. |
| **Code read at** | `5b557e1e` (master). Every file:line below was opened at that commit; where a census, the ADR or the build input cites another line, the line here is the one the code shows (the report lists each correction). |
| **Step 7a base** | `853012af` (S149 close), per `docs/sprints/SPRINT-150.md`. |
| **Inputs** | `.claude/plans/s150/census-A-pay-engine.md`, `census-B-stored-inputs.md`; `.claude/plans/s147/S148-BUILD-INPUT.md:124-166`, `:243-296`; ADR-043 (D1, D2, D6, D9, D12, the stage map, provisional items, "What it retires"); `ROADMAP.md:46-86`, `:117-141`, `:341-345`, `:875-899`; the QUAL-284 / QUAL-225 / QUAL-226 rows; HRP-001b, -024, -027, -028, -029; the S148 refinement's interim limits and "passed on" table; `SPRINT-148.md:4919-4941`. |

---

## What You Asked For
Build ADR-043's stage 1 in S150, with QUAL-284 first: the owner's scope (ROADMAP Impact Assessment, `ROADMAP.md:130-131`) is "QUAL-284 first … then the monthly norm and flex by default, the PIN-1 re-pin and widening, and every item passed on to the stage-1 refinement".

## What You Actually Need

**In plain words.** Today StatsTid judges overtime week by week and pays it automatically, ignores public holidays when it works out how many hours a person owes, and pays out flex above a cap nobody agreed. Stage 1 replaces that with what the state agreements actually say:
- **The norm is a calendar month.** 7.4 hours for each working day of the month, part-timers pro rata, minus public holidays that fall on a weekday. June 2026 is 162.80 h (Grundlovsdag is *not* a public holiday), not 155.40 h.
- **Every hour above the norm is flex, hour for hour, for everyone.** The weekly overtime rule and its 50 %/100 % tiers stop. Ordered hours earn nothing extra until stage 2 — a deliberate, named interim limit.
- **A day of paid absence (sick, vacation, care day …) is credited with what the day was worth,** never more.
- **Each institution's own flex rules reach pay.** Flex above the institution's cap is *forfeited and shown*, never silently; with no cap set, nothing is forfeited and the calculation says "no flex cap configured". A leaver's balance is settled in the leaving month. Paid customary days off (for example 24 December) are credited.
- **Every HK and PROSA demo payslip changes.** That is the point, so the pay pin (PIN-1) is re-recorded and widened.

**Why QUAL-284 comes first, on today's weekly model.** If an administrator changes a norm *backwards in time*, absence already saved can be worth more than the day now is, and payroll credits flex nobody earned. The register's example: 7.4 h of absence on each of June 2026's 22 weekdays at a 37 h norm; a 35 h norm is then published from 1 June; payroll derives 154.0 h of norm but credits 162.8 h, so June closes with **8.8 h of free flex**. Fixing it first, while every other pay figure is still today's, gives one clean, attributable check (the demo payslips must not move at all) before stage 1 moves all of them. One baseline, one question per step.

**What you would wish you had asked for.** The fix has a second half the register only hints at: a vacation or care day also *uses up a quota*, and that count lives in a different service (the Backend), so "clip the credit" must be matched by "clip the quota use", or the month refused (ADR-043 D2, `ADR-043:171-173`). And QUAL-284 is wider than its title: the employee-profile route already lets a backdated part-time change leave stored absence above the day (see Facts).

---

## Facts (verified at `5b557e1e`)

**QUAL-284 and the paid-absence credit**
- The engine credits the **stored** hours of every credit-class absence: `AbsenceRule.EffectiveHours` returns `absence.Hours` when positive, else one day at the fraction (`src/RuleEngine/StatsTid.RuleEngine.Api/Rules/AbsenceRule.cs:146-152`, `:139-140`); the class says so itself ("The amount is unchanged: the stored hours … which the Skema save caps", `:29-31`). **So sick days are not immune**: the QUAL-284 row's "Sick days are credited at planned hours since S147 and are immune" is wrong (record correction; census A agrees). Every credit-class type is in scope.
- The credit loop sums stored hours per absence with no per-day bound (`WeeklyTimelineCore.cs:331-342`) and settles at `:344-352`; the norm is `DayNorm.ForDay(day, WeeklyNormHours, fraction)` (`:317-322`). Worked hours per day are available (`HoursOn`, `:445-446`).
- The **pay line** `ABSENCE_CALC` also carries stored hours (`AbsenceRule.cs:66-80`), evaluated per segment through `/evaluate-absence`, which "reads no configuration and gets none" (`PeriodCalculationService.cs:4744-4748`, call `:4764`). The demo goldens show it: `…|ABSENCE_CALC|VACATION|7.4|7.4`.
- The only bound is at the Skema save: `FindPaidAbsenceDayBoundBreachAsync` (`src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:2067`), paid absence ≤ max(0, planned − worked) (`:2121-2122`); worked = max(project hours, interval hours) (`:2180-2204`); a day with no dated profile is skipped (`:2118`); planned is the § 7 nr. 2 per-day norm, a registered shortcut until stage 1 (`:2112`, QUAL-BF-001).
- Payroll reads entries and absences only (`ProjectionHoursReader.cs:48-49`), never intervals. But a month can only be sent when every day's interval hours equal its project hours (`ApprovalEndpoints.cs:2603-2618`), and payroll calculates approved months only, so for every month payroll sees, entries = intervals per day within rounding.
- **Quota use** is Backend-only: `ConsumptionCalculator` turns hours into day-equivalents (`ConsumptionCalculator.cs:169`, `:218-223`), stored per row as `feriedage`; payroll never reads it. The quota types are `VACATION`, `CARE_DAY`, `SENIOR_DAY`, `SPECIAL_HOLIDAY` (`src/Backend/StatsTid.Backend.Api/Services/EntitlementMapping.cs:59-75`, a Backend file the engine cannot reference).
- **Revaluation exists only on the employee-profile route** (`EmployeeProfileEndpoints.cs:1102-1129`), and it **divides stored hours by the new day with no clip** (`:2166-2168`): a backdated drop from full time to half time turns a stored 7.4 h vacation into 2.0 days used, while the engine still credits 7.4 h on a 3.7 h day. The agreement-config publish and the local-profile write take the pay-inputs lock (`AgreementConfigEndpoints.cs:517`, `ConfigEndpoints.cs:305`) but revalue nothing.
- **An exported month cannot be reopened** (409 `payroll-locked`, "brug en korrektion", `ApprovalEndpoints.cs:2080-2091`); its Skema rows can no longer be edited, only recalculated.

**The weekly core and F1 (what stage 1 replaces)**
- Marker `weekly-timeline-v3` (`WeeklyTimelineCore.cs:154`); refusal on replay by name (`PeriodCalculationService.cs:3379-3390`). Weekly overtime: `:176-204`, governed by the week's latest evaluated day (`:191`); tiers in `OvertimeRule.cs:33-95`. Flex uses the weekday per-day norm for every norm model (`WeeklyTimelineCore.cs:315-322`); holidays do not reduce any norm (`DayNorm.cs:28-29`).
- Flex above `MaxFlexBalance` is clamped and paid out as `FLEX_PAYOUT` (`FlexBalanceRule.cs:44-48`, `:68-82`); no forfeiture exists anywhere.
- F1's machinery: `WeeklyContext` (`SettlementDay` `:42`, `SettledWeeks` `:57`, `MidWeekAgreementChange` `:91`); in payroll `HoursReadStart` (`:3753-3754`), `EmployedContextDays` (`:3945`), the mid-week refusal (`:4428`, called `:901`), the prior-month approval (`:4476-4489`, `:4513-4544`, called `:903`); the export's `FOR SHARE` recheck (`PayrollExportService.cs:337-339`); Q7 (b) (`RetroactiveCorrectionService.cs:674`); the worklist (`HrBackdateWorklistRepository.cs:431-432`, `:593`, block id `QUAL-209` `:365`); `EmploymentDateEndpoints.cs:1001`; the reopen hook `ApprovalEndpoints.cs:2168`.
- **HRP-024's check fires only through context days** (`PeriodCalculationService.cs:4479`): with no week spanning two months it can never fire. The ledger's own months-in-order refusals (`payroll-prior-month-not-recorded` / `-stale`) are separate and stay (`FlexLedgerOpening.cs`, cases 4b and the walk).
- The Orchestrator's `WeeklyCalculationPipeline` calls `NORM_CHECK_37H`, `SUPPLEMENT_CALC`, `OVERTIME_CALC`, `ABSENCE_CALC` and `FLEX_BALANCE` (`WeeklyCalculationPipeline.cs:5-12`) with the **compiled** config (`:94`; QUAL-262); a Smoke fact drives it (`SmokeTests.cs:384-416`).
- Payroll's merge expects exactly three timeline rows (`TimelineReplyDefect`, `PeriodCalculationService.cs:5206-5209`).

**Caps and inputs**
- Central cap: `agreement_configs.max_flex_balance DECIMAL NOT NULL` (`init.sql:1507`), `required decimal` (`AgreementRuleConfig.cs:20`); compiled values `CentralAgreementConfigs.cs:26`, `:48`, `:78`, `:108`, `:130`, `:160` (variants `:190`, `:214`, `:238`, `:262`).
- **A second central-level cap neither census found:** the position override gives AC `DEPARTMENT_HEAD` 200 h (`init.sql:1773-1777`; `PositionOverrideConfigs.cs:28`, `:33`), applied at `PositionOverrideConfigs.cs:78`. (`role_config_overrides.max_flex_balance`, `init.sql:2690`, is not read by pay.)
- Local legacy cap `max_flex_balance` (`init.sql:915`) overlaid at `ConfigResolutionService.cs:217-223`; the new settings `init.sql:923-942` (`flex_above_cap_action` allows only `'FORFEIT'`, `:928`). `AgreementRuleConfig` has no member for any of the eighteen (`AgreementRuleConfig.cs:15-79`). Configs are frozen per piece by value (`PlanInputs.cs:195-202`; `PeriodCalculationService.cs:1811-1815`) and rechecked under the lock (`:1935`).
- Customs (`init.sql:984-1010`) and HR facts (`:1032-1046`) have no frozen home; both writers say they take no pay-inputs lock and land no worklist row (`CustomaryDayEndpoints.cs:36`; `EmployeeHrFactsEndpoints.cs:35-38`). HR facts are dated today or earlier (QUAL-BF-009, `EmployeeHrFactsEndpoints.cs:137`).
- AC's annual variants: `AC_RESEARCH` 1,924 h and `AC_TEACHING` **1,680 h** a year, `ANNUAL_ACTIVITY` (`CentralAgreementConfigs.cs:201-202`, `:249-250`), but `WeeklyNormHours` 37 for flex.

**Calendar**
- Three holiday lists, all with Grundlovsdag: `DanishPublicHolidays.cs:41-51` (OK-version key for Store Bededag `:54-58`), read only by `SupplementRule.cs:56`; the table rows 2024–2026 only (`init.sql:362-405`), read only by the send-month check (`ApprovalEndpoints.cs:2507`); the demo's list (`tools/StatsTid.DemoSeed/Generation/DanishHolidays.cs:55-69`).

**PIN-1 and the demo**
- Two worlds, seeds 47 (December 2025) and 45 (June 2026), six employee-months (`PinnedWorlds.cs:23`, `:26`); the seed rule needs no database (`DemoPinSeedSelectionTests.cs`). Every record opens at 0 (`LEDGER_START`) and closes negative (−0.9 to −17.2); no `FLEX_PAYOUT`, no sick day, one month per person.
- Demo absences are 7.4 h on weekdays (`DemoGenerator.cs:590-595`); generated work skips absence days (`AllocatedMonthBuilder.cs:89-91`) and is RNG-free (`:29-34`); day shapes 8.0/7.4/7.4/6.5 h (`:42-48`), so a demo month cannot reach the 37 h cap. **The absence picker does not skip public holidays** (`DemoGenerator.cs:656-668`); `0016`'s 137.9 worked hours in December 2025 fit 19 worked days, which suggests one of its vacation days is 25 or 26 December (an inference; not run).
- Demo customs: 24 December and 5 June paid, whole day, given to all; the Friday after Ascension a closure day (`ConfigStageSeed.cs:46-75`); plus cap 37 h (`:25`).
- S149's literal goldens pin the persisted shapes, including every `AgreementRuleConfig` member inside `PlanInputs` (`tests/StatsTid.Tests.Unit/Serialization/Goldens/G4-planinputs.golden`).

---

## Proposed Approach

### Size, and the safety valve
This is the heaviest sprint since S145: roughly 60 production files across the Rule Engine, SharedKernel, Payroll, Backend, Infrastructure, `init.sql`, the demo tool, the Orchestrator service and ~10 frontend files, and 70+ test files (both censuses; 13 test files hard-code the marker, 30 name a retiring line type). The **deferred-branch pattern** (ADR-043 "If S148 cannot carry every stage") is the valve: if the sprint cannot carry everything, the log records what landed; each remainder keeps its scope, marker and named interim limits for the next sprint. **Cut order** (first cut first): (1) the manager's cap exception (HRP-029); (2) QUAL-225, if the owner schedules it; (3) the `ON_REQUEST` custom mode (interim: booked as `LEAVE_WITH_PAY`); (4) the office-hours credit basis (interim: § 7 nr. 2 for every class, named in the log, as D2 allows); (5) F1's peripheral retirements (W3's Do 7, Q7 (b), `PRIOR_MONTH_REOPENED`, the worklist block). Never cut: W0, the calendar split, the monthly core, flex by default, forfeiture / "no flex cap configured", the leaver, whole-day `GIVEN_TO_ALL` customs and closure days shown, `SUPPLEMENT_CALC` empty, the marker, the re-pin and widening.

### Waves
Agent labels follow `docs/AGENTS.md`; each task's file list is declared in the plan (the roster note, `docs/AGENTS.md:44-70`). Docker is unavailable locally: every Docker fact, PIN-1 included, is judged in CI.

| Wave | What lands, in plain words | Roles | Marker | Checkpoint · PIN-1 |
|---|---|---|---|---|
| **W0** | QUAL-284 on the weekly core: no day's paid absence is credited above the day's worth minus hours worked, and the quota use matches | rule-engine (engine + `SharedKernel/Calendar`), backend-infrastructure (quota side), test-qa | `weekly-timeline-v4` | GATE, **CI-W0** · **byte-identical (a gate)** |
| **W1** | Inputs plumbing, no arithmetic: the eighteen settings, customs and flex membership frozen; their writers join the lock and the worklist; HR facts dated forward; a custom can be voided | data-model, backend-infrastructure, payroll-integration, ux, test-qa | none | GATE, **CI-W1** · **byte-identical (a gate)** |
| **W2a** | The calendar split, first; the shared month-norm and planned-hours functions | rule-engine, backend-infrastructure (send check), data-model (table), test-qa | — | GATE |
| **W2b** | The monthly core | rule-engine, test-qa | `monthly-norm-v1` | — |
| **W2c** | Payroll: caps live, forfeiture and the leaver recorded, the legacy cap retired | payroll-integration, data-model, backend-infrastructure (resolver), test-qa | — | — |
| **W2d** | Backend and screens: one month norm (QUAL-226), Skema's planned hours, customs in Skema and the send check | backend-infrastructure, ux, test-qa | — | **CI-W2** · moves; diff recorded, not gated |
| **W2e** (cuttable) | The cap exception (HRP-029); `ON_REQUEST` customs | backend-infrastructure, ux, test-qa (security-reviewed) | — | in CI-W2 or CI-W3 |
| **W3** | F1 retired; the Orchestrator's weekly pipeline retired; week-based settings retired | payroll-integration, backend-infrastructure, an explicitly scoped task for `src/Orchestrator`, ux, test-qa | — | **CI-W3** |
| **W4** | PIN-1 re-pinned at 47 and 45 and widened; the generator's draw-free adjustments | test-qa, a task scoped to `tools/StatsTid.DemoSeed` | — | **CI-W4** → K |
| **W5** | Records and docs | Orchestrator | — | C-2, Step 7a |

### W0 — QUAL-284 (marker `weekly-timeline-v4`)
- **P-1. One shared clip, built to be reused.** A pure SharedKernel function in `Calendar` (rule-engine's scope): `PlannedHours.ForDay(day, config, fraction)` (in W0 exactly `DayNorm.ForDay(day, WeeklyNormHours, fraction)`, the figure the core already uses) and `PaidAbsenceCredit.ForDay(storedCreditHours, planned, worked) = min(stored, max(0, planned − worked))`. Stage 1 extends `PlannedHours` (holidays, office hours) without changing callers (S1-5's "one planned-hours figure").
- **P-2. The engine credits per day.** The credit loop groups credit-class absences by day and credits the clipped total; several types on one day are filled in `AbsenceClassification`'s declaration order, then event order (deterministic). The 0-hour default stays.
- **P-3. The pay line agrees with the credit** (RQ-a's recommendation): the absence route receives the segment's config and entries, as the supplement route already does (`PeriodCalculationService.cs:4760-4764`), and calls the same function, so `ABSENCE_CALC` carries the clipped hours. A unit fact pins that both lanes give the same per-day figure.
- **P-4. The quota side** follows RQ-b's ruling (recommended: revalue with the clip at every dated writer, in the writer's own transaction under the lock it already holds; the profile route's revaluation gains the clip).
- **P-5. Marker** `weekly-timeline-v4`: the arithmetic changes for any period holding a day over the bound, so a manifest under v3 is refused on replay by name.
- **PIN-1 stays byte-identical across W0 — verified, not assumed.** Demo absences are 7.4 h on days with no generated work (`AllocatedMonthBuilder.cs:89-91`), the pinned months resolve the seeded profile, since the loader's part-time edits take effect after both activity months (the harness's note, `DemoWorldPayRun.cs:34-39`), the demo profiles leave the weekly norm unset so 37 h applies, and on the weekly core a holiday also carries 7.4 h (`DayNorm.cs:28-29`). Planned 7.4 − worked 0 = 7.4 = stored, on every demo absence. The golden carries no marker. CI-W0 proves it.

### W1 — inputs plumbing (no arithmetic; PIN-1 a gate)
- **P-6. The eighteen settings become nullable `AgreementRuleConfig` members** (data-model): `FlexSettlementPeriod`, `FlexCapTestPeriod`, `FlexAboveCapAction`, `FlexLeavingAction`, `PaidAbsenceCreditBasis` (`string?`); `FlexPlusCapHours`, `FlexMinusCapHours`, `FlexDailyCreditCapHours` (`decimal?`); `OfficeHours` as one member, a weekday→(start, end) list (`null` = not set), rather than ten loose times. Null serializes as an omitted key and decodes as "not set" (`PlanInputs.cs:181-182`), so an older manifest decodes and is refused by its marker, not by a JSON error. The resolver overlays them from the local profile only (`ConfigResolutionService.cs:202-282`). They ride the existing freeze and recheck.
- **P-7. Flex membership freezes on the piece** — ADR-043 already amends ADR-016 D10 so "the frozen pieces gain the overtime regime and flex membership" (`ADR-043:7`). `FrozenPiece` and `TimelinePieceRequest` gain `OnFlexScheme` (`bool?`, non-positional like `OrgId`); a membership change date becomes a planner boundary. Null ("not recorded") reads as on the scheme (R-17's default, QUAL-BF-010), recorded as stored. **The regime is not frozen yet:** its first reader is stage 2 (R-21), so a regime-only edit trips nothing.
- **P-8. Customs freeze per run as a per-day list** on `FrozenConfigRun` and the piece request: each covered date's resolved custom (kind, part, from-time or hours, mode, custom id and version). No piece cut is needed; the recheck compares it (the plan confirms `EnsurePayInputsUnchanged` covers the new member). **A custom edit trips the recheck** by construction (a pay input, D12).
- **P-9. Both writers join the lock and the worklist** (ROADMAP:342): `PayInputsLock.AcquireExclusiveAsync` first, then new triggers `CUSTOMARY_DAY_CHANGE` and `HR_FACTS_CHANGE` (the latter only when `on_flex_scheme` changes), EXPORTED_MONTH rows for every exported month the change reaches, and the `init.sql` CHECK widened. `PayInputsLockCensusTests` grows by both rows.
- **P-10. HR facts can be dated forward** (QUAL-BF-009's first half); "never before the current record" stays, now a named interim (QUAL-BF-009 narrowed).
- **P-11. A custom can be voided** (ROADMAP:341): a `VOIDED` audit action for a row whose start lies in the future, so a wrong far-future date is undoable; the overlap guard ignores voided rows.
- **P-12. Customs precedence** (the reader's): the most specific row wins, agreement-scoped before "all agreements", then a single date before a recurring date. The adjudicator may take this as a question; it is proposed because the overlap guard already rules out ties.
- **P-13. Payroll's read-only contract grows** by `customary_days` and `employee_hr_facts` (ADR-016 D10 / ADR-043 D12 note; reads through the shared lookup, never writes).

### W2 — the model move (marker `monthly-norm-v1`)
- **S1-1, first (W2a).** `DanishCalendar` in `SharedKernel/Calendar`, keyed by date: norm-lowering holidays (the closed list of ten; Store Bededag for dates before 1 January 2024), timed supplement windows (Grundlovsdag from 12:00, 24 December from 14:00), and nothing else. Grundlovsdag, 24 and 31 December and 1 May are working days. `SupplementRule`, the send-month check (replacing the table read at `ApprovalEndpoints.cs:2507`) and the demo list all read it; the table is dropped at reseed (it holds only 2024–2026). A unit fact pins June 2026 = **162.80 h** for an HK full-timer, beside the ADR's June 2025 example (`ADR-043:69-77`): norm 148.00 h, and flex **+6.00 h in stage 1**, because the ordered 6 h stay in flex until stage 2 (the ADR's 0.00 is the stage-2 figure).
- **S1-2. One month-norm function** (SharedKernel): Σ over the month's weekdays that are not norm-lowering holidays of `DayNorm.ForWeekday(W_d, f_d)`, each day under its own piece (QUAL-226: the screens stop using the month-end fraction). Payroll's core and both screens (`DailyNormCalculator.cs:366-420`; Teamoversigt, the balance page) call it; `ScreenParityTests` widens from a week to a month with a holiday and a mid-month fraction change. `NormPeriodWeeks` stops being read.
- **S1-3. Flex by default.** The core computes the month norm, worked hours and credits, settles flex once; `OVERTIME_CALC` stays as a row id with **no lines** (keeps the three-row contract, `PeriodCalculationService.cs:5206-5209`, and is stage 2's slot); `MERARBEJDE`, `OVERTIME_50` and `OVERTIME_100` lines stop. A month spanning 1 April 2026 (OK24→OK26) is pinned.
- **S1-5. The planned-hours figure** extends P-1: 0 on a norm-lowering holiday; under `PaidAbsenceCreditBasis = OFFICE_HOURS`, the weekday's office-hours window; else § 7 nr. 2 (the day's norm share). The credit, the Skema bound (`SkemaEndpoints.cs:2112`, QUAL-BF-001 retires) and the vacation divisor read it. The month norm keeps reading the norm share (D2).
- **S1-6.** Off the scheme on a day: that day's hours and norm do not enter flex; a month wholly off the scheme records no balance, settlement or forfeiture (RQ-i covers a switch inside a month).
- **S1-7, all together (R-6).** The plus cap is `FlexPlusCapHours` from the local profile only. `AgreementRuleConfig.MaxFlexBalance` retires (`SYSTEM_TARGET.md:234` already marks it so); the central `max_flex_balance` and the position override's become nullable, seeded null and **unread by pay**, and the editors stop offering them (see "Needs a ruling" in the report); the local legacy column, its resolver branch (`ConfigResolutionService.cs:217-223`), validator and editor field (`ProfileEditor.tsx:71`) retire. In order: settle → cap test → leaving action. Above the plus cap: forfeit, recorded; no cap: "no flex cap configured", nothing forfeited; minus cap: a breach recorded and shown to the leader, never deducted (provisional item 11); daily credit cap: a day's worked hours count toward flex at most up to it, the excess recorded. The automatic `FLEX_PAYOUT` retires; a 1:1 cash action is added to the `flex_above_cap_action` vocabulary (`init.sql:928`) and emits `FLEX_PAYOUT` only when configured. **The record:** `payroll_export_records` gains `flex_forfeited` and `flex_cap_state` (`NO_CAP_CONFIGURED` / `WITHIN_CAP` / `FORFEITED` / `PAID_1_1` / `EXCEPTION`), all-null-or-all-set with the balance columns; the engine's flex result carries both.
- **S1-8. The leaver.** The frozen `SettlementCutoff` (the last employed day in the month) marks the leaving month; the leaving action runs last: a positive balance forfeited and recorded, a negative one recorded and shown to HR, not deducted (provisional item 8). Never carried (a rehire opens at 0). HRP-027's flex half is built.
- **S1-9. Customs.** A whole-day `GIVEN_TO_ALL` custom is credited by the engine from the frozen list (not a stored row) and shown in Skema as the day's absence row; a part day is the office-hours window after the clock time, or the stated hours × fraction; one credit per day (the custom first, stored absence clipped to the rest, which is how "a vacation on the credited part consumes nothing" falls out). A closure day earns nothing and is shown in Skema; the send check keeps it a working day (RQ-h). `ON_REQUEST` (W2e): a new credit-class type the Skema offers only on such a date.
- **S1-10.** `SupplementRule.Evaluate` returns no lines; it stays in the evaluated set and the per-segment lane.
- **The cap exception (W2e, HRP-029).** A dated record for one person and month, decided by someone with approval authority over that person, never on the decider's own balance (403, ADR-043 D3 condition (b)); frozen into the month; the record's `flex_cap_state = EXCEPTION`.

### W3 — F1 and the weekly leftovers retire
`WeeklyContext` is deleted. Payroll: context days and their pieces, `HoursReadStart` (the read starts the day before the period, keeping the N5 night-shift reason), the mid-week refusal and `agreement-change-mid-week`, the prior-month approval and `PriorMonthNotApprovedException` (**HRP-024 retires; the ledger's months-in-order refusals stay**), the export's `FOR SHARE` recheck (Do 7). Q7 (b): a correction names M+1 only when M+1's opening is stale (`RetroactiveCorrectionService.cs:674`'s F1 arm goes). Worklist: `PRIOR_MONTH_REOPENED` (**HRP-001b retires**), the `QUAL-209` block, the opening-Monday reach (`HrBackdateWorklistRepository.cs:593`; `EmploymentDateEndpoints.cs:1001`). **The Orchestrator's `WeeklyCalculationPipeline` retires** rather than being re-pointed: it is no pay path, computes with the compiled config (QUAL-262) and would need a new contract; its Smoke fact is replaced by one that the task type is refused. The `NORM_CHECK_*` legacy aliases and `OVERTIME_CALC` on `/evaluate` answer the monthly core. Retired with the weekly basis: `NormPeriodWeeks`, AC's 4-week position overrides (`PositionOverrideConfigs.cs:26-46`), the thresholds (`AgreementRuleConfig.cs:42-43`) and their columns and editor fields, and the Monday rule for the central config's `HasOvertime`, `HasMerarbejde` and `NormModel` (QUAL-BF-007; the `WeeklyNormHours` Monday rule waits for expert item 18).

### W4 — PIN-1: re-pin and widen
- **Re-pin at seeds 47 and 45.** The seeds hold if no random draw moves: `DemoPinSeedSelectionTests` proves it. The new goldens are captured by the harness's absent-golden path and committed only after one HK or PROSA employee-month per world is derived by hand (norm, worked, credits, closing) and matches (FAIL-006's independent oracle).
- **Generated hours honour customs, with no new draw.** `AllocatedMonthBuilder` is RNG-free (`:29-34`), so skipping whole paid customs costs nothing; the demo list delegates to `DanishCalendar` (5 June becomes a working day credited by the custom). If RQ-f rules that a day already fully credited refuses paid absence, an absence the picker lands on such a day is moved, without a draw, to the next free working day (`DemoGenerator.cs:656-668`); otherwise nothing moves. The committed demo seed and DemoSeed goldens are re-captured.
- **Widening by a hand-built fixture, not a generator change** (W2's cases need months the generator cannot produce without reshuffling every seed): a small explicit world run through the same real hosts — one HK full-timer over two consecutive months, the first above the 37 h cap (**forfeiture**, replacing W2's "flex payout", which stage 1 retires), the second opening `CHAINED` at the cap and holding a **sick day**; a PROSA leaver forfeiting a positive balance; an employee of an institution with no cap ("no flex cap configured"); a backdated-norm month (QUAL-284's example, end to end). Expected values are written by hand in the test as well as in its golden.

### Frontend (ux; census, neither census covered it)
`ProfileEditor.tsx` (the legacy "Maks. flexsaldo" `:71`, `:254`, `:802`, `:850`; caps shown unset; the "not yet used" note gone); `AgreementConfigEditor.tsx` (`maxFlexBalance` `:53`/`:92`, thresholds `:56`/`:95`, `normPeriodWeeks` `:51`/`:90`); `PositionOverrideManagement.tsx` (cap, norm period); `SkemaPage.tsx`/`SkemaGrid.tsx` (holidays with 0 norm, customs as the day's row, closure days marked; the grid's month difference equals the engine's); `BalanceSummary.tsx` (forfeited hours; "Ingen flexgrænse"); `TeamOversigt.tsx` (month norm from the shared function; minus-cap breach shown to the leader); `HrFactsSection.tsx` (future dates); `CustomaryDaysEditor.tsx` (void; the `FROM_TIME` rule from RQ-g); `WorklistList.tsx` (two new trigger labels; `PRIOR_MONTH_REOPENED` `:104` retires); HR's leaver list (HRP-027's flex line); `api-types.ts` regenerated.

### Docs owed (Orchestrator only)
ADR-043 stage-1 notes (D1, D2, D6, D9, D12; "Stage 1, as built"; the RQ outcomes; provisional items 4, 8, 11, 15, 16); ADR-016 D10's marker footnote (`weekly-timeline-v4`, `monthly-norm-v1`) and its two amendments (membership on the piece, customs on the run; the read-only contract's two tables); ADR-032 D7 (the holiday limitation ends); ADR-017 D1 (legacy cap retired, settings read); ADR-024 (AC 4-week overrides retired); QUAL rows closed or narrowed (below), QUAL-284's sick-day sentence corrected; QUAL-BF-001, -007, -009 and new shortcuts; HRP-001b and -024 retired, -026 now read by pay, -027 built, -029 built or carried, -028 per OQ-1; QUALITY re-grade; ARCHITECTURE (the core, the retired pipeline, the read contract); FRONTEND; `danish-agreements.md` (norm, holidays, caps); `docs/generated/db-schema.md` regenerated; ROADMAP § 1 and § 2 (the S1-9 and HR-facts backlog lines resolved, :341-345); `SYSTEM_TARGET.md:234` (its "retires … S148 stage 1" label, and `NormPeriodWeeks` still listed) flagged for the Orchestrator, since SYSTEM_TARGET changes need approval.

---

## Explicitly out of scope
- Everything of stage 2 and 3: decided hours, +50 %, the +25 % supplement and § 14, the overtime account, AC claims; the regime's pay effect; D11's typed time.
- Settlement periods other than `MONTH`; suspension of flex in peak periods; per-group caps.
- The `WeeklyNormHours` Monday rule and the profile's weekly-norm override (expert item 18).
- Repository-level dependency hygiene (OR-F7).

## Requirement questions (adjudicator)

Each has a recommended answer; the adjudicator rules, and escalates to the owner only what is genuinely the owner's.

**RQ-a. Does the clip apply to the `ABSENCE_CALC` pay line, or only to the flex credit?** (adjudicator)
*Facts:* the line carries stored hours (`AbsenceRule.cs:66-80`); it is what payroll exports as absence hours. *(a)* Both, one per-day figure (P-3). *(b)* Credit only: smaller change, but the export then reports 7.4 h of vacation on a 7.0 h day while flex counts 7.0. **Recommended (a):** pay and flex must tell one story at the payroll boundary.

**RQ-b. The quota side: revalue when a dated change lands, or refuse the month?** (adjudicator)
*Facts:* D2 allows either (`ADR-043:171-173`); an exported month cannot be reopened (`ApprovalEndpoints.cs:2080-2091`), so a refusal on its correction has no repair in the product; the profile route already revalues, without a clip (`EmployeeProfileEndpoints.cs:2166-2168`). *(a)* Revalue with the clip at every writer that can change a day's planned hours (profile, agreement publish, the four override writes, the local profile, and from W1 the customs), in the writer's transaction: day use = min(stored, max(0, planned − worked)) ÷ planned; settled holiday years skipped and listed (the S138 precedent). Cost: a publish revalues everyone it reaches. *(b)* Payroll refuses, by name, a month with a quota-type day over the bound; the employee repairs it in Skema. Dead-ends exported months. *(c)* (a) for exported months, (b) otherwise: two mechanisms. **Recommended (a).**

**RQ-c. Which "worked hours" does the engine clip use, and must payroll first read intervals?** (adjudicator)
*Facts:* payroll reads entries only; the save uses max(entries, intervals); a sent month has them equal per day (`ApprovalEndpoints.cs:2603-2618`). **Recommended:** the engine's entry hours, no widening (stage 2's D10 brings intervals anyway); a test pins that a calculated month's days satisfy the equality.

**RQ-d. How do `AC_RESEARCH` and `AC_TEACHING` settle flex?** (adjudicator)
*(a)* On D1's month-norm function, as AC (provisional item 4 extended), the annual norm kept for the norm report only — today's flex arithmetic plus holidays, and the Skema's 7.4 h day matches. *(b)* Against the annual norm pro-rated per month (1,680 h for teaching staff is ~32.3 h a week): honours their model, but counts calendar days and breaks screen parity. *(c)* No flex for them in stage 1, labelled. **Recommended (a)**, labelled provisional, with an expert question beside item 4.

**RQ-e. Full-day-only types after a *raised* norm (the mirror case).** (adjudicator)
*Facts:* `CARE_DAY` and `SENIOR_DAY` must be saved as exactly one day (S73 R2). After a 37→40 h change a stored 7.4 h care day is 0.6 h short and, revalued, uses 0.925 of a day, so a 2-day quota yields 2.16 days. *(a)* Credit those two types at planned − worked (a full day by rule; use stays 1.0 either way). *(b)* Stored hours like every other type; pin the shortfall. Vacation stays at stored hours under both (partial days are allowed; credit and use agree). **Recommended (a).**

**RQ-f. Paid absence on a day already fully credited** (a public holiday, or a whole paid custom). (adjudicator)
*(a)* Refused at the save, like a weekend: planned is 0, so the bound refuses it; nothing is consumed. *(b)* Accepted, credited 0 and consuming 0. **Recommended (a):** one rule with weekends, and "consumes nothing" (D9) holds. Consequence: the demo picker's holiday absences move (W4).

**RQ-g. A `FROM_TIME` custom with no office-hours window for the person's day.** (adjudicator)
*(a)* The editor refuses `FROM_TIME` where the scope's profile has no window, and the calculation refuses such a month by name as a backstop. *(b)* Fall back to the HOURS form at 7.4 h × fraction from the stated time to a 7.4 h day's end: invents a window. *(c)* Credit nothing, shown. **Recommended (a).**

**RQ-h. Can a closure day stay empty (covered by flex)?** (adjudicator)
*Facts:* D-12.P6 lets the employee cover a closure day "with leave, time off in lieu or flex", and the send check "keeps it a working day"; the coverage gate refuses a working day with no entry or absence (`ApprovalEndpoints.cs:2585-2600`), and there is no flex-day registration. *(a)* The gate accepts an empty closure day (norm counts, worked 0: flex covers it). *(b)* Empty is refused; flex is not a cover. **Recommended (a).**

**RQ-i. A flex-membership change inside a month.** (adjudicator)
**Recommended:** judged per day; leaving the scheme settles the balance as a leaver's (provisional item 8 by analogy, labelled), joining opens at 0. Expert item 16 stays open.

## Open Questions (owner)

**OQ-1. Build the HR-entered opening flex balance (QUAL-225, HRP-028) in S150?** (owner)
*Why it matters:* today the first month the system pays opens at 0 (`LEDGER_START`), so a balance brought from another state employer, or from a month before the ledger start, has no way in. *Facts:* it is not needed for stage 1's arithmetic to be right (the chain is correct from 0); ADR-043 lists it under "Later, or not yet placed"; HRP-028 is NOT READY (no deadline source). *Options:* **(a) Defer, with its interim named** ("the ledger opens at 0; an earlier balance has no way in"), and place it with the HR back-office lane (E3): keeps the heaviest sprint since S145 from growing, and the entry screen belongs with HR's other screens. *(b) Build it in S150:* an HR action with a reason, an event, an audit row, frozen as the ledger start's opening; about one task pair; the first cut if time runs short. **Recommended (a).**

---

## Assumptions
1. Reseed, don't migrate: dropped columns and tables leave at reseed; no manifest or balance is migrated.
2. Payroll calculates approved months only, so every calculated month passed the send gate.
3. Holiday-calendar dates before 2024 apply Store Bededag; nothing in the demo or tests predates 2024 except fixtures that say so.
4. The daily credit cap means "worked hours count toward flex at most up to it per day" (the AU template's 13 h).
5. `HasOvertime`, `HasMerarbejde` and the `ANNUAL_ACTIVITY` model stay; stage 2 decides their future.
6. Forfeiture is a record, not a pay line; no new wage type in stage 1.
7. The per-day rounding of S145 Q2 = A stands (provisional item 6).
8. A regime-only HR-facts edit moves nothing until stage 2.

## Acceptance Criteria
**W0 — QUAL-284**
- [ ] *Docker:* the register's example (HK, June 2026, 22 × 7.4 h absence, 35 h published from 1 June) closes at **0.00 h**, not +8.8 h; vacation and sick variants both.
- [ ] *Docker:* the quota side per RQ-b: after the publish the vacation days use 1.0 each; a half-day row is unchanged; the profile route's backdated half-time change records 1.0, not 2.0.
- [ ] *Unit:* the clip per day across types; per RQ-a, `ABSENCE_CALC` hours equal the credit; mirror case per RQ-e.
- [ ] *Unit:* marker `weekly-timeline-v4`; a v3 manifest refused by name.
- [ ] **PIN-1 2/2 byte-identical at CI-W0**; G1–G5 unchanged.

**W1 — inputs**
- [ ] *Unit:* each new member round-trips; an old manifest decodes as "not set"; G4 (and G1 where it carries plan inputs) re-captured with only the expected new keys, the diff in the log.
- [ ] *Docker:* a custom edit and a membership edit each trip the recheck (`payroll-inputs-changed`) and list exported months with their trigger; both writers in `PayInputsLockCensusTests`.
- [ ] *Docker:* HR facts accept a future date; a void undoes a future custom.
- [ ] **PIN-1 2/2 byte-identical at CI-W1.**

**W2 — the model**
- [ ] *Unit:* June 2026 = 162.80 h; June 2025 = 148.00 h, the ADR's example closing +6.00 h (the ordered hours in flex, stage 1's interim); a March–April 2026 month across OK24→OK26.
- [ ] *Unit:* `ScreenParityTests` over a month with a holiday and a mid-month fraction change: screens = payroll (QUAL-226).
- [ ] *Unit:* no `OVERTIME_*`/`MERARBEJDE` line from any input; `SUPPLEMENT_CALC` empty; three timeline rows.
- [ ] *Unit + Docker:* forfeiture recorded above a cap; "no flex cap configured" with none; minus cap recorded, not deducted; daily cap; 1:1 cash only when configured; leaver forfeits positive, records negative; off-scheme month writes no balance.
- [ ] *Unit + Docker:* customs: whole, part (window, hours), one credit per day, closure day earns nothing; RQ-f, -g, -h as ruled.
- [ ] *Docker:* the Skema bound and the vacation divisor read the planned-hours figure; QUAL-BF-001's comment gone.
- [ ] Marker `monthly-norm-v1`; a v4 manifest refused by name.

**W3 — retirements**
- [ ] `git grep` finds no `WeeklyContext`, `PriorMonthNotApproved`, `agreement-change-mid-week`, `PRIOR_MONTH_REOPENED`, `MaxFlexBalance`, `OvertimeThreshold`, `NormPeriodWeeks` in `src/` or `frontend/src` (generated `api-types.ts` regenerated).
- [ ] *Docker:* a month opening mid-week with M−1 not approved calculates; a not-recorded M−1 is still refused `payroll-prior-month-not-recorded`.
- [ ] The weekly pipeline's task type is refused (Smoke).

**W4 — PIN-1**
- [ ] `DemoPinSeedSelectionTests` green at 47 and 45; PIN-1 2/2 on new goldens, with one hand-derived employee-month per world recorded.
- [ ] The widened fixture green: forfeiture, a sick day, a chained second month, a leaver, "no flex cap configured", the QUAL-284 month — each against hand-written values.
- [ ] `CommittedDemoSeedTests` and the DemoSeed goldens re-captured; no new draw.

**Suites and build**
- [ ] Unit, DemoSeed, Regression (Docker facts judged from CI trx by name), Smoke, vitest, e2e green; each count difference from S149 (Unit 1864 · DemoSeed 180 · Regression 3009 · Smoke 10 · vitest 1409 · e2e 7) explained; 0 errors; CA2100 ≤ 114.

**Records**
- [ ] The register rows: QUAL-284 closed (sick-day sentence corrected); QUAL-216, -219, -222, -226 closed; QUAL-189, -217, -218, -220 closed for stage 1's half with stage 2's named; QUAL-227's calendar half; QUAL-209/210/212/213 closed as obsolete; QUAL-262 narrowed; QUAL-BF-001, -007 retired, -009 narrowed; HRP rows as under "Docs owed"; every named interim limit of stage 1 in the log.
- [ ] **The Ponytail trial's keep-or-revert decision is made at S150's close** (`docs/WORKFLOW.md:286-295`; `ROADMAP.md:875-899`), with the S148–S150 numbers.
- [ ] **Every `(unproven)` NOTE still open at the close that names an invariant becomes a QUAL or SEC row.**
- [ ] The docs listed above; the model-routing register's S150 row.

## Risks & Conflicts
**Invariant risks**
- *Domain correctness — no unchanged control after W1.* Every HK/PROSA figure moves at W2. *Guard:* two byte-identical checkpoints first (W0, W1); hand-derived values in the unit facts, the re-pin and the widened fixture; the OK-transition month.
- *Domain correctness — two "planned" figures drifting* (engine vs Backend). *Guard:* one SharedKernel function; parity facts in both lanes and the screens.
- *Auditability — persisted shapes change on purpose.* G1/G4 (and G2 if the manifest gains the flex record) move; the marker moves twice. *Guard:* re-captured only in the task that changes the shape, diff reviewed and logged; S149's "assertions unedited" rule applied to everything else.
- *Integration isolation.* Payroll newly reads two Backend tables. *Guard:* read-only through the shared lookup; ADR note.
- *Security.* The cap exception decides one person's money: four-eyes and scope (403), security-reviewed; the customs and HR-facts writers newly take the global lock. SEC-060 (a LocalAdmin sets their own institution's caps) persists.

**Technical risks**
- The demo loader goes through Skema, so a stricter bound (RQ-f) can refuse generated absences at load: W4's draw-free move.
- Retiring F1 touches the worklist's derivation and corrections; QUAL-209-class splits now calculate, so their tests invert.
- Revaluation on a publish (RQ-b (a)) touches many rows inside one locked transaction; acceptable without real data, worth a note for production.
- A nullable, unread central cap column is dormant configuration (the report's "Needs a ruling").

**Process risks**
- Size: Regression runs ~2 h per CI checkpoint; five checkpoints. Agent worktrees are pruned after each wave (disk). Docker facts never run locally.

## Readiness: NEEDS CLARIFICATION
Blocking: **RQ-b** (the quota side decides W0's Backend task) and **RQ-a** (the pay line decides W0's engine and payroll shape); then RQ-f (it decides the demo work and the bound) and OQ-1 (scope). RQ-c, -d, -e, -g, -h, -i have recommendations the plan can build on unless ruled otherwise.

> **To go deeper, consider:** when an institution sets a flex cap *after* months have been paid, should the first month under the cap forfeit a balance that was legal when it was earned, or should a newly set cap apply only to flex earned from its start date? The ledger carries a single closing number, so today's design cannot tell old hours from new.

---
*Revision history.*
- r1 (2026-11-30, at `5b557e1e`): `planner` (Opus 5.5). Drafted from both S150 censuses, the S148 build input's stage 1, ADR-043 and the Orchestrator's brief. Every citation opened at `5b557e1e`. Census corrections and brief contradictions are in `REFINEMENT-s150-stage1-r1-report.md`.

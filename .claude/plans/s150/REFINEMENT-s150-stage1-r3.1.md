# Refinement — S150: ADR-043 stage 1, QUAL-284 first — r3.1

| | |
|---|---|
| **Status** | r3.1: r3 with the cycle-3 adjudication applied (`.claude/reviews/S150-refinement-adjudication-c3.md`, RULED, no owner question, no cycle 4) and the N-B trace (`.claude/plans/s150/trace-NB-pinned-world-moves.md`). Cycle 2's rulings (R1–R8, N-1), owner Q1 = A and Q2 = defer, and O-1 and O-2 all stand; cycle 3's R1 and R2 are still Q1 = A's mechanism. Cycle-3 rulings are cited as **C3-R1 … C3-R6**; unprefixed R1–R8 are cycle 2's. |
| **Drafter** | `planner` (Opus 5.5), 2026-12-01. Drafts only; rules nothing. |
| **Code read at** | `5b557e1e` (master), unchanged since r1. Every file:line below was opened at that commit. Where the code disagrees with a ruling's premise, r3.1 drafts per the ruling and the report says so (`REFINEMENT-s150-stage1-r3-report.md`, its r3.1 section). |
| **Step 7a base** | `853012af` (S149 close). |
| **Inputs** | r3 and its report; Codex c3 and Fable c3 (both APPROVED-WITH-WARNINGS); the cycle-3 adjudication (binding); the traces for N5, N-2, N-4 and N-B; everything r3 read. |

---

## What You Asked For
Build ADR-043's stage 1 in S150, with QUAL-284 first: "QUAL-284 first … then the monthly norm and flex by default, the PIN-1 re-pin and widening, and every item passed on to the stage-1 refinement" (`ROADMAP.md:130-131`).

## What You Actually Need

**In plain words.** Today StatsTid judges overtime week by week and pays it automatically, ignores public holidays when it works out how many hours a person owes, and pays out flex above a cap nobody agreed. Stage 1 replaces that with what the state agreements say:
- **The norm is a calendar month:** 7.4 h for each working day, part-timers pro rata, minus public holidays on a weekday. June 2026 is 162.80 h (Grundlovsdag is *not* a public holiday), not 155.40 h.
- **Every hour above the norm is flex, hour for hour, for everyone.** The weekly overtime rule and its 50 %/100 % tiers stop. Ordered hours earn nothing extra until stage 2: a named interim limit.
- **A day of paid absence is credited with what the day was worth, never more.**
- **Each institution's own flex rules reach pay.** Flex above the institution's cap is *forfeited and shown*; with no cap set nothing is forfeited and the month says "no flex cap configured". A leaver's balance is settled in the leaving month, and so is the balance of someone taken off the flex scheme (owner Q1 = A). Paid customary days off (24 December, say) are credited.
- **Every HK and PROSA demo payslip changes.** That is the point, so the pay pin (PIN-1, the demo payslips frozen as a regression check) is re-recorded and widened.

**Why QUAL-284 comes first, on today's weekly model.** If an administrator changes a norm *backwards in time*, absence already saved can be worth more than the day now is, and payroll credits flex nobody earned. The register's example: 7.4 h of absence on each of June 2026's 22 weekdays at 37 h; a 35 h norm is then published from 1 June; payroll derives 154.0 h of norm but credits 162.8 h, so June closes with **8.8 h of free flex**. Fixing it while every other pay figure is still today's gives one clean check (the demo payslips must not move at all) before stage 1 moves them all.

**What cycle 1 settled, in short.** A day is one budget: one shared function hands a day's hours to its absences in a fixed order, and the engine, the pay line, the quota count and the screen all use it. Quota use follows the day whenever the day changes. An off-scheme month is an ordinary flex record, so the person stays payable. Unpaid leave is bounded like paid absence.

**What cycle 2 changed, in plain words.**
- **Off and back on inside one month.** HR may record "off from the 10th, on again from the 20th". The month is now settled in stretches: the balance is settled when the person leaves the scheme, and what they earn after returning is kept. r2 would have wiped it, or refused to record the month.
- **A wrong membership history cannot hide.** Each recorded month keeps the flex-membership history it was paid on. If HR later changes that history for any recorded month (an undo, a change nobody worked from the worklist, a change deep inside an old month), the next calculation refuses and names the earliest month to correct, instead of quietly keeping a balance the owner's rule forbids.
- **The live screen figure stays live and right.** The browser works out each day's credited absence from what the employee is typing, bounded the way payroll bounds it, and one shared table of cases ties the two formulas together. A closure day now shows its flex debit.
- **Every week-based field goes, file by file** (23 source files), so the "old fields are gone" check can pass honestly.

**What cycle 3 changed, in plain words.**
- **The history check reaches any recorded month,** not just the previous one: the stored stretches are compared with today's history across the ledger.
- **Overbooking stays refused in a settled holiday year.** The quota check reads the frozen figure plus everything skipped since, so a second booking beyond the remaining days is refused as usual; the frozen figure itself is never touched.
- **The screen follows typed work on a customary day** (the custom's credit shrinks as work is typed), and **leaves off-scheme days out of the flex total**.
- **The old local cap is retired in its migration helper too,** with the same file-by-file table as the norm period (26 files).

---

## Facts (verified at `5b557e1e`)

**QUAL-284: the credit, the pay line and the quota**
- The engine credits the **stored** hours of every credit-class absence (`src/RuleEngine/StatsTid.RuleEngine.Api/Rules/AbsenceRule.cs:146-152`, `:139-140`, `:29-31`). Sick days are not immune: the QUAL-284 row's sentence is wrong.
- The credit loop sums stored hours per row with no per-day bound, and **unpaid leave the same** (`WeeklyTimelineCore.cs:331-342`, reduction `:340-341`); flex = worked + credits − (norm − reduction) (`FlexBalanceRule.cs:39-41`).
- `ABSENCE_CALC` is one line per row at stored hours (`AbsenceRule.cs:66-80`), through `/evaluate-absence`, which "reads no configuration" (`PeriodCalculationService.cs:4744-4748`, call `:4764`).
- The Skema bound sums credit-class rows only (`SkemaEndpoints.cs:2095-2107`): paid absence ≤ max(0, planned − worked) (`:2121-2122`), planned the § 7 nr. 2 day at 2 dp (`:2111-2120`; `RoundBasis` `:141-146`). A date touched only by clears is not judged (`ADR-043:184`).
- Worked hours: the engine sums entries; the save uses max(entries, intervals) (`SkemaEndpoints.cs:2180-2204`). The send gate compares them **after rounding both to 2 dp** (`AllocationBalance.cs:74`, `:80`, `:86`, `:106-108`; gate `ApprovalEndpoints.cs:2603-2665`).
- Quota use is Backend-only: hours ÷ the day's hours at 4 dp (`ConsumptionCalculator.cs:218-223`). Quota types: `VACATION`, `CARE_DAY`, `SENIOR_DAY`, `SPECIAL_HOLIDAY_ALLOWANCE` (`EntitlementMapping.cs:59-75`). `AbsenceTypes` and `AbsenceClassification` (order `AbsenceClassification.cs:84-138`) are SharedKernel. Full-day-only is a dated config flag (`SkemaEndpoints.cs:1313-1326`), forced for `CARE_DAY` and `SENIOR_DAY` by the owner's product ruling D-A (`FullDayOnlyGuard.cs:5-17`, `:35`; CHECK `init.sql:1840-1841`).
- The profile route revalues with no clip (`EmployeeProfileEndpoints.cs:2166-2168`); no covering profile → left as recorded (`:2136-2156`); zero divisor → left (`:2169-2170`); a settled holiday year is skipped and reported (`:1150-1167` → `HrBackdateWorklistRepository.cs:1492`). `SettlementReversalService` revalues nothing. Revaluation is "NOT gated", negative remaining "unclamped and visible" (`ADR-032:39`).
- **A Skema save's only date gate is the month lock** (N-2, proved): `IsPeriodLockedForSave` covers `EMPLOYEE_APPROVED` and `APPROVED` only (`ApprovalPeriodSaveLock.cs:30-31`; `SkemaEndpoints.cs:872-873`, in-lock `:2630-2635`); the save reads no settlement. Year E (September E to August E+1) settles in January E+2, so an unsent month of a settled year still accepts a save.
- The pay-inputs lock has 13 exclusive takers (as r2 lists); a bare settlement reversal takes none, and the census pins that (`PayInputsLockCensusTests.cs:295-309`, `BareSettlementReversal_DoesNotWait`). Skema saves take the per-employee lock only (`EmployeeConsumptionLock.cs:38-44`).
- **The screens add stored cells themselves:** `computeDayDiffs` sums every absence cell with no bound, diff = worked (intervals) + absence − norm (`frontend/src/hooks/useSkema.ts:1167-1190`), and **skips a day with no work, absence or allocation** (`:1186`); the grid and "Denne måned" both call it (`SkemaGrid.tsx:379-394`; `useBalanceSummary.ts:96-98`). Its cells and work intervals are the page's live state (`SkemaPage.tsx:1372`, `:1598`; `useSkema.ts:1174-1175`). Its inputs carry no membership and no custom (`:1143-1155`). The browser does receive a per-type `fullDayOnly` flag (`:1068-1135`).
- **The quota pre-check** reads the balance's stored `used` minus the replaced cells' stored days (`SkemaEndpoints.cs:1935-1936`, `:1968`). Settlement paths and the balance seed sum the rows' own days instead (`VacationSettlementService.cs:1019`, `:1926`; `EntitlementBalanceRepository.cs:613`).

**HR facts and the flex ledger**
- A save dated the open row's date updates it in place (`EmployeeHrFactsEndpoints.cs:225-228`); a later date supersedes it (`:230-237`). So "off from the 10th, on from the 20th" is valid history, and an off-change can be undone at its own date.
- The ledger link: case 1 `LEDGER_START`, 2 empty ledger, 3 untracked, **4a** chain P's closing, **4b** refuse `payroll-prior-month-not-recorded`, 4c `REHIRE` 0 (`FlexLedgerOpening.cs:33-48`; code `:352-373`). **The walk compares links only** (opening, provenance; `:64-73`), not the inputs behind them; it visits every employed ledger month after S up to P (`:253-292`) and names the earliest stale one, "then each later month in order" (`:279-290`). Two employment spells cannot be stored (`:82-83`).
- The record's CHECK, in both places (`init.sql:4889-4893`, `:5410-5417`): balances all null or all set, provenance `LEDGER_START` / `CHAINED` / `REHIRE`. OK26 starts 1 April 2026 (`OkVersionResolver.cs:19`).

**Caps, week-based settings and inputs**
- Central caps `init.sql:1507`, `:1709`, `:1748` (+ seeds); local legacy `:915`; `role_config_overrides.max_flex_balance` `:2690` and `norm_period_weeks` `:2691`, with three events; nothing calls `RoleConfigOverrideRepository`. `flex_carryover_max` already retired in S148 (TASK-14816, `7b694f69`), the precedent for retiring a member from stored events.
- **`NormPeriodWeeks`: 88 occurrences in 23 files under `src`** (git grep), plus 16 frontend files spelled `normPeriodWeeks`; `CalculationResult.NormPeriodWeeks` (`CalculationResult.cs:12`) is carried by `CalculationResultMerger.cs:142` and `PeriodCalculationService.cs:4693`, `:4894`; `NormCheckRule` has the ids `NORM_CHECK_37H`, `_WEEKLY`, `_MULTIWEEK`, `_ANNUAL` and `EffectiveNormPeriodWeeks` (`NormCheckRule.cs:57-93`). G1 (three role-override events, `SegmentManifestCreated`) and G4 carry it; no literal golden carries a `CalculationResult` with norm figures.
- **`max_flex_balance` (all spellings): 113 occurrences in 26 files under `src`.** Among them the legacy migrator (`LocalAgreementProfileMigrator.cs:397`, `:567`, `:573`, `:583`; its "no all-NULL profile rows" assertion `:391-399`), called only by `ProfileMigrationTests` (`:76-95`, `:482`; schema `ProfileTestSchema.cs:82`), and the legacy-key map (`LocalAgreementProfile.cs:90`).
- **Goldens:** G4 and G1 are built with every optional member set (`G4PlanInputsGoldenTests.cs:28`; `G1EventSerializerGoldenTests.cs:53-54`), and G1's `SegmentManifestCreated` carries `PlanInputs`, so any new or retired plan-input member moves both.
- The demo writes the legacy local `max_flex_balance` in four places: `SqlEmitter.cs:181`, `docker/postgres/99-demo-seed.sql:7254`, `tests/StatsTid.Tests.DemoSeed/Golden/golden-legacy-smoke.sql`, and `tests/StatsTid.Tests.DemoSeed/ConfigStageSeedingTests.cs:28`.
- The recheck compares cutoff, pieces and config runs in frozen JSON (`PeriodCalculationService.cs:1935-1945`). Customs: per organisation, overlap key without `kind` (`CustomaryDayRepository.cs:111-121`). Eighteen local settings (`init.sql:923-942`).

**Calendar and demo**
- March 2026 = 22 × 7.4 = 162.80 h; April 2026 = 19 × 7.4 = **140.60 h** (2, 3, 6 April). Demo customs: 5 June and 24 December paid whole days given to all, a closure day after Ascension (`ConfigStageSeed.cs:51-75`); local profiles per OK version with a 37 h cap (`:25`, `:32-41`).
- **Absences on a fully credited day in the pinned worlds** (traces N-4 and N-B, both worlds run in-process; 12 persons each, all in org STYX1, so every person has the 5 June and 24 December customs): six. In **APPROVED** months: `demo_styx1_0016` (world 47, AC) VACATION Fri 26 Dec 2025, a holiday; `demo_styx1_0023` (world 45, AC) VACATION Fri 5 Jun 2026, a whole paid custom. In other months: `0002` (26 Dec, VACATION, REJECTED), `0004` (25 Dec, SICK_DAY, EMPLOYEE_APPROVED), `0030` (25 Dec, CARE_DAY, REJECTED), `0021` (5 Jun, SICK_DAY, no period row). Nobody has an absence on 24 December, and no pinned month holds the Ascension closure Friday. The picker skips weekends and the month's first and last day only, and redraws a used day (`DemoGenerator.cs:587-589`, `:656-668`, draw `:661`, redraw `:662`).

---

## Proposed Approach

### Size, and the safety valve
The heaviest sprint since S145: ~60 production files plus 70+ test files. The **deferred-branch pattern** (ADR-043) is the valve. **Two rules for every cut (Fable W12):** a cut setting is **refused by its validator**; any remainder that could change a recordable month ships under **`monthly-norm-v2`**.

| Cut order (first cut first) | If cut: what is refused, the interim | Marker |
|---|---|---|
| 1. The manager's cap exception (HRP-029) | no writer exists, so no month holds one | none |
| 2. The 1:1 cash action | `flex_above_cap_action` stays `FORFEIT`-only (`init.sql:928`) | none |
| 3. `ON_REQUEST` customs | the customs writer refuses `ON_REQUEST` (`:995`); book `LEAVE_WITH_PAY` | none |
| 4. The office-hours credit basis | the profile validator refuses `OFFICE_HOURS` (`:942`); § 7 nr. 2 for every class | none; a later build is `monthly-norm-v2` |
| 5. F1's peripheral retirements (Do 7, Q7 (b), `PRIOR_MONTH_REOPENED`, the `QUAL-209` block) | the dormant checks stay, named; **the W3 grep narrows: their names join its allow-list as named dormant checks** | none |
| 6. The Orchestrator's `WeeklyCalculationPipeline` retirement | the pipeline stays (no pay path; QUAL-262 open, named) | none |

**Never cut:** W0 (the screen included); the calendar split; the monthly core; flex by default; forfeiture and "no flex cap configured"; the leaver and the scheme exit; the off-scheme record and the stale-month refusal; whole-day `GIVEN_TO_ALL` customs and closure days shown; `SUPPLEMENT_CALC` empty; the markers; the re-pin and widening; **F1's pay-path core** (`WeeklyContext`, context days, the mid-week refusal, the prior-month approval) **and the week-based settings** (a setting nothing reads is the defect RQ-j removed).

### Waves
Agent labels follow `docs/AGENTS.md`; each task's files are declared in the plan. Docker facts, PIN-1 included, are judged in CI.

| Wave | What lands, in plain words | Roles | Marker | Checkpoint · PIN-1 |
|---|---|---|---|---|
| **W0** | QUAL-284 on the weekly core: one day-level allocation for engine, pay line, quota and screen; use re-derived from the day's state; the settled-year repair (O-1) | rule-engine (engine + `SharedKernel`), payroll-integration, backend-infrastructure, ux, test-qa | `weekly-timeline-v4` | GATE, **CI-W0** · **byte-identical (gate)** |
| **W1** | Inputs plumbing, no arithmetic: settings, customs and membership (with its timeline from the ledger start) frozen; writers join the lock and the worklist (R2's reach); HR facts dated forward, voidable; customs voidable | data-model, backend-infrastructure, payroll-integration, ux, test-qa | none | GATE, **CI-W1** · **byte-identical (gate)** |
| **W2a** | The calendar split; month-norm and planned-hours functions; **the demo generator's draw-free moves** (0016 and 0023 named) | rule-engine, backend-infrastructure, data-model, the DemoSeed task, test-qa | — | GATE (fingerprint) |
| **W2b** | The monthly core; stretch-by-stretch settlement | rule-engine, test-qa | `monthly-norm-v1` | — |
| **W2c** | Payroll: caps, forfeiture, the leaver, the scheme exit, off-scheme records, the stored membership stretches and the stale-month refusal, the record and CHECK; central caps and the role override's members dropped; the legacy migrator; **the DemoSeed task** for the legacy column | payroll-integration, data-model, backend-infrastructure, **the DemoSeed task**, test-qa | — | — |
| **W2d** | One month norm (QUAL-226); Skema's planned hours, bound, closure flag, custom hours and per-day membership; the send check | backend-infrastructure, ux, test-qa | — | **CI-W2** · moves; diff recorded |
| **W2e** (cuttable) | The cap exception, inside the recheck; `ON_REQUEST` | backend-infrastructure, payroll-integration, ux, test-qa (security-reviewed) | — | CI-W2 or CI-W3 |
| **W3** | F1 retired; week-based fields retired file by file; the weekly pipeline (cut 6) | payroll-integration, backend-infrastructure, rule-engine, a task scoped to `src/Orchestrator`, ux, test-qa | — | **CI-W3** |
| **W4** | PIN-1 re-pinned at 47 and 45, six months hand-derived first; widened by a hand-built fixture | test-qa, the DemoSeed task | — | **CI-W4** → K |
| **W5** | Records and docs | Orchestrator | — | C-2, Step 7a |

**The draw fingerprint** (the manifest minus absence dates, work time and allocations) **excludes the config stage** (local profiles, customs, HR facts), so W2c's emitter change cannot move it.

**Golden moves per wave (N-E).** Every literal golden moves only in the task that changes its shape, with the diff logged; anything else is a regression. G1 and G4 are built with every optional member set and G1's `SegmentManifestCreated` carries `PlanInputs`, so **W1's eighteen nullable members do move G1** (and G4): G1 moves **four times**.

| Golden | W0 | W1 | W2a | W2c | W3 | W4 |
|---|---|---|---|---|---|---|
| G1 events | `EntitlementBalanceRevalued.TriggerKind` | `SegmentManifestCreated`: the eighteen settings, membership on the piece and its timeline, customs on the run | — | role-override events (`maxFlexBalance`, `normPeriodWeeks`); `SegmentManifestCreated` (`MaxFlexBalance` gone) | `SegmentManifestCreated` (`NormPeriodWeeks`, thresholds gone) | — |
| G4 plan inputs | — | as G1's `SegmentManifestCreated` | — | `MaxFlexBalance` gone | `NormPeriodWeeks`, thresholds gone | — |
| G2, G3, G5 | — | — | — | — | — | — |
| PIN-1 pay goldens | byte-identical (gate) | byte-identical (gate) | 0016 and 0023 moved (not gated) | model moves (not gated) | — | re-captured from six hand derivations |
| DemoSeed goldens, committed seed | — | — | moved absences, customs skipped by the work builder | the legacy column gone | — | re-captured |

W2e's exception, if built, adds a member to every piece and moves G1 and G4 once more in its task.

### W0 — QUAL-284 (marker `weekly-timeline-v4`)

**P-1. One day-level allocation.** *In plain words:* each day has a budget (its planned hours minus the hours worked), and the function hands it to the day's absences in a fixed order; whatever does not fit is clipped, never silently. A pure SharedKernel function, `DayAllocation.Allocate(planned, worked, customCredit, rows)` → each row's allocated hours and the custom's credited hours:
1. **Budget:** room = max(0, planned − round(worked, 2)); worked rounded to the send gate's 2 dp, so both lanes agree for every month payroll sees (RQ-c).
2. **The custom first** (from W2, 0 before): credited = min(its hours, room); it nets off worked hours (`ADR-043:486`).
3. **Non-quota credit types**, then **quota types** (quota last, so a shrunken day spends the least quota; provisional), each class in `AbsenceClassification`'s order; a row gets min(stored, room).
4. **Full-day-only types** get all remaining room, use 1.0 when > 0. **The set is the CHECK's two, `CARE_DAY` and `SENIOR_DAY`: the owner's product ruling D-A (`FullDayOnlyGuard.cs:5-17`, `:35`), confirmed (N-1 (c)).** A flag an admin sets on another type keeps stored-hours behaviour in both lanes, so pay and quota still agree; it joins RQ-e's QUAL row. Freezing the flag per day is declined (weight without a correctness gain in stage 1).
5. **Norm-reducing rows** (unpaid leave) last: at most max(0, planned − worked − credited).
6. **Tie-break:** within a type, stored hours descending, then the Backend's event id; a type's total does not depend on order inside it, so the engine needs no id.
7. **Rounding:** planned is `DayNorm`'s 2 dp; the Skema bound and the divisor read the same figure.

The quota-type set moves to SharedKernel; Backend tests assert it equals `EntitlementMapping`'s keys and that the full-day-only constant equals `FullDayOnlyGuard`'s set. **One case table is asserted from both lanes** and, for day totals, by vitest (P-3).

**P-2. The engine and the pay line call it (RQ-a).** The credit loop credits the allocation; the reduction is bounded the same way. The absence route receives the segment's config and entries (`PeriodCalculationService.cs:4760-4764`), so `ABSENCE_CALC` carries each row's allocated hours. **A row allocated 0 emits no pay line (N-1 (b))** — a 0-hour line is noise at the payroll boundary — on condition that `ClippedAbsences` names every such row (stored X, credited 0), **rows displaced by a custom included**. *Told, not asked.*

**P-3. A clip is never silent, and the screen agrees with payroll (N5; R3, R4).** The engine's `FlexEvaluationResponse` gains `ClippedAbsences` (date, type, stored, credited), omitted when empty; payroll's response and manifest carry it.
- **The live day total (W0).** `computeDayDiffs` (`useSkema.ts:1167-1190`) computes each day's absence total from the **live cells**: min(Σ absence cells, room), room = max(0, planned − round(worked, 2) − custom credit); when a full-day-only cell is above 0, the total is the whole room. **"Full-day-only" here means `CARE_DAY` and `SENIOR_DAY` only (N-D),** never the served per-type `fullDayOnly` flag (`useSkema.ts:1068-1135`), so a flagged other type keeps stored-hours behaviour on screen as in payroll. This equals the allocation's day total exactly, so typing stays live and the figure still matches payroll. Planned is the served per-day figure (in W0 the day norm the screen already gets; from W2d the planned-hours figure of S1-5, served beside it). The grid's difference and "Denne måned" (`useBalanceSummary.ts:96-98`) follow.
- **The custom's credit from live work (C3-R3, W2d).** The month read serves the custom's hours **unclipped**; `computeDayDiffs` computes credit = min(custom hours, max(0, planned − round(worked, 2))) from the live work intervals and takes the absence room after it. (This corrects cycle 2's wording, which served the credited figure and so went stale while work was typed.)
- **Flex membership on screen (C3-R4, W2d).** The month read serves each day's flex membership. `computeDayDiffs` returns each day's difference plus a counts-toward-flex flag; **one total function sums flagged days only**, and both the grid's trailing total and "Denne måned" use it. An off-scheme day keeps its difference in the grid, marked as not flex; a wholly off-scheme month shows "Ikke på flexordning" and 0. *Given up:* the grid's total no longer equals the sum of every visible cell.
- **The served per-row allocation** is used only to show a saved clipped row's credited hours beside its stored hours, and only **while the day's cells and work intervals equal the served ones** (C3-R3).
- **Closure days (W2d).** The month read serves a closure flag per day. `computeDayDiffs` never skips a closure day (empty, it shows −norm, the debit payroll records) and adds the custom credit it computed to its day.
- **Drift guard:** one shared case table of day totals, read by vitest and by the C# both-lane table (the plan places the file). It holds, besides the absence cases: **a whole-day custom with 3 h typed → credit 4.4, difference 0**; **a 3.7 h custom with 5 h typed → credit 2.4, difference 0**; **saved work cleared on a custom day → the credit rises**; **a flagged other type (say `VACATION` with `fullDayOnly`) after a raised norm → stored hours, not the whole room** (N-D). *Given up:* "the browser adds nothing itself": a second, order-free formula exists, tied to the first by that table.
- On every demo day the bounded total equals the stored cells, so no screen value moves in W0.

**P-4. Quota use is derived from the day's state (RQ-b).** *In plain words:* a row's use is its allocated hours ÷ the day's planned hours, recomputed whenever anything that feeds the day changes; HR is told whenever a settled holiday year blocks it.
- **Use** = 0 when the allocation is 0 and a profile covers the day; 1.0 for a full-day-only row allocated > 0; else round(allocated ÷ planned, 4). No covering profile: left as recorded (`EmployeeProfileEndpoints.cs:2136-2156`); the zero-divisor skip (`:2169-2170`) goes.
- **Skema saves** re-derive use for every date they touch, work-only saves and clears included; rows the save does not re-post get their new use through `EntitlementBalanceRevalued` (trigger `SKEMA_SAVE`).
- **The quota gate (N-1 (a)).** The gate judges what the employee books: it applies to a row whose hours the save creates or raises. A re-derived rise on a row the save does not change (after a work-only save, a clear, or another row's edit on the day) is **ungated, on a Skema save exactly as on a dated writer**: the rise is the dated change's delayed effect, not a booking, and refusing the clear would force a false work record to stay. Negative remaining is unclamped and visible (`ADR-032:39`); ADR-032 D4 is extended to say so. *Told, not asked.*
- **The dated-writer census** is r2's table, unchanged: the user edit (`AdminEndpoints.cs:1858`), the agreement code (`:2975`), the publish (`AgreementConfigEndpoints.cs:517`), the local profile (`ConfigEndpoints.cs:305`), the profile PUT (`EmployeeProfileEndpoints.cs:464`) and the four override writes (`PositionOverrideEndpoints.cs:156`, `:349`, `:492`, `:640`) re-derive; the profile close (`:1534`: no profile after it), the date PUTs (`EmploymentDateEndpoints.cs:214`, `:581`: the strand guard), the HR facts writer (membership is not allocation) and the cap exception writer are excluded with those reasons; the customs writer re-derives from W2; the settlement reversal carries O-1's step. A static census test lists every `AcquireExclusiveAsync` call site with its disposition.
- **Settled holiday years (O-1).** A use change landing in a settled year is skipped and reported as in S138 (`WriteForSkippedSettledYearsAsync`), the SETTLED_YEAR row carrying the stored and would-be use. **The repair is HR's existing settlement reversal, which gains one step: before the year can be settled again, it re-derives that year's quota use with the shared function** (W0's backend task). **Its lock order (N-3):** the reversal's re-derivation takes the pay-inputs lock **shared**, then the employee lock; the settled check and the config read both sit after them (an end-date correction keeps its exclusive take). `BareSettlementReversal_DoesNotWait` (`PayInputsLockCensusTests.cs:295-309`) is re-pinned to "waits first, shared, holds nothing else", like `CalculateAndExport_WaitsFirst_Shared_HoldsNothingElse` (`:568`).
- **Settled years reached by a Skema save (N-2, proved).** A save can reach a date whose entitlement year is settled, because its only date gate is the month lock. Rule: **every use change the save would write into a settled year is skipped and reported on that year's SETTLED_YEAR row (trigger kind `SKEMA_SAVE`); the save is never refused for the settlement itself.**
- **The pending figure and the gate in a settled year (C3-R2).** *In plain words:* the settled year's counted total stays frozen, but the system keeps a running note of everything skipped since, and the overbooking check reads frozen + noted, so a second booking beyond what is left is refused as in any year.
  - **Where it lives:** durable Backend state per employee, type and year, written under the employee lock. Default: a **pending-delta figure beside the frozen `used`**, which is never touched (a column of `entitlement_balances`, the data-model task). It is never read from the worklist row, because HR can close that row and it is a hand-off, not a ledger. The plan may choose an equivalent with a stated reason.
  - **The gate:** in a settled year a created or raised booking is judged against the **would-be use = frozen `used` + pending** (every skipped change not yet applied: bookings, re-derivations, give-backs), and refused exactly as in an open year, with the ordinary quota error; the in-lock check stays authoritative. A re-derived rise on an unchanged row stays ungated (N-1 (a)).
  - **The row** stores its own derived days (allocated ÷ planned), as in an open year: the row tells the truth about itself; only the year's counted total is frozen.
  - **A clear** gives the row's stored days back into pending, skipped and reported, never refused. The SETTLED_YEAR row shows stored and would-be (stored + pending).
  - **The reversal** (O-1) re-derives the year, writes the would-be figure into `used` and **zeroes pending**. Dated writers' skipped changes (S138's path) feed the same pending figure.
- **Lock order, event, fan-out** as r2: pay-inputs lock, then each affected employee's lock in ordinal id order; `EntitlementBalanceRevalued` gains a non-positional `TriggerKind` (stored events read `PROFILE_CHANGE`); a publish's per-employee locks get a performance-register row.

**P-5. Marker** `weekly-timeline-v4`; a v3 manifest is refused on replay by name.

**PIN-1 stays byte-identical across W0.** Every demo absence is 7.4 h on a day with no generated work, at full time and 37 h, and on the weekly core a holiday is worth 7.4 h: room = stored everywhere, the clip list is empty, the screen total equals the cells. Literal goldens move only as the golden table below says.

### W1 — inputs plumbing (no arithmetic; PIN-1 a gate)
- **P-6.** The eighteen settings become nullable `AgreementRuleConfig` members (`OfficeHours` one weekday → window list); overlaid from the local profile only.
- **P-7.** Flex membership freezes on the piece (`OnFlexScheme`, `bool?`; a change date is a planner boundary; null = on). The settlement piece also freezes the day after the period (O-2). **Extended (C3-R1): M's piece freezes the membership timeline from the ledger start to M's first day** (a handful of dated rows, resolved values, membership facts only); the recheck covers it, and the stale-month walk reads it.
- **P-8.** Customs freeze per config run as a per-day list; the recheck covers it (`PeriodCalculationService.cs:1945`).
- **P-9. Both writers join the lock and the worklist:** pay-inputs lock first; triggers `CUSTOMARY_DAY_CHANGE`, `HR_FACTS_CHANGE`; both in `PayInputsLockCensusTests`. **The reach rule (R2):** every membership write (create, in-place update, supersede, void, replace) lists the exported months from **one day before the earliest day whose membership differs between the old and the new timeline**. An undone off-change therefore lists the month that holds its exit.
- **P-10.** HR facts can be dated forward; "never before the open row" stays, named.
- **P-11.** A custom can be voided (`VOIDED`, not yet started).
- **P-12.** Customs precedence: agreement-scoped before "all", then a single date before a recurring one; the overlap key leaves no tie (`CustomaryDayRepository.cs:111-121`).
- **P-13.** Payroll's read-only contract grows by `customary_days` and `employee_hr_facts`.
- **P-14. HR facts get a void or replace for a row not yet started**, under the lock and with worklist rows **listed by P-9's reach rule**. ROADMAP:342 item (3): a save dated before a scheduled row is refused, naming the row to void or replace first; a per-period regime history is stage 2's.

### W2 — the model move (marker `monthly-norm-v1`)
- **S1-1, first (W2a).** `DanishCalendar` keyed by date (ten holidays; Store Bededag before 2024; the two supplement windows); `SupplementRule`, the send check and the demo list read it. Pins: June 2026 = 162.80 h; June 2025 = 148.00 h closing +6.00 h.
- **The generator's draw-free moves (W2a, the DemoSeed task).** The demo list delegates to `DanishCalendar`; the work builder skips whole paid `GIVEN_TO_ALL` customs; an absence the picker lands on a holiday or a whole paid custom moves without a draw. **The move is a pass over the finished pick list (N-C):** the original picks stay in `usedDays` while drawing (the picker redraws a used day, `DemoGenerator.cs:587-589`, `:662`), and a moved-to day must be neither an original pick nor an earlier move; that makes it draw-free by construction. **The wrap rule (N-4):** it moves to the **next free non-boundary working day** of the month (not used, not a weekend, holiday or whole paid custom, not the 1st or last day), **wrapping to the month's earliest**; if none is free, the generator fails by name.
  - **The complete list for the pinned worlds** (trace N-B, both worlds run in-process): **two moves in APPROVED months, which change the pinned pay goldens on purpose:** `demo_styx1_0016` (world 47, AC) VACATION Fri 26 Dec 2025 (a holiday) → Mon 29 Dec; `demo_styx1_0023` (world 45, AC) VACATION Fri 5 Jun 2026 (a whole paid custom) → Mon 8 Jun. **Four in other months**, which change the manifest and the demo SQL but no pay golden: `0002` (REJECTED) 26 Dec → 29 Dec; `0004` (EMPLOYEE_APPROVED) 25 Dec → 29 Dec; `0030` (REJECTED) 25 Dec → 29 Dec; `0021` (no period row) 5 Jun → 8 Jun. None collides with another absence, wraps or fails. No RNG draw is added, and the draw fingerprint stays byte-identical. The task logs every moved absence in both worlds, before and after; the log must equal this list.
- **S1-2.** One month-norm function (QUAL-226); `ScreenParityTests` widens to a month with a holiday and a mid-month fraction change. RQ-d: `AC_RESEARCH` / `AC_TEACHING` settle flex on it (provisional item 4 extended; an expert question).
- **S1-3.** Flex by default; `OVERTIME_CALC` a row id with no lines; OK24 → OK26 pinned as March and April 2026, two chained months.
- **S1-5.** The planned-hours figure: 0 on a holiday; under `OFFICE_HOURS` the window; else § 7 nr. 2. The engine, the Skema bound (unpaid leave included) and the divisor read it; RQ-f: paid absence on a fully credited day is refused, like a weekend. Served to the screen from W2d (P-3).
- **S1-6. Flex membership, per day; the month settled in stretches (R1; owner Q1 = A).** An off-scheme day's hours, credits and norm do not enter flex; its pay line and quota use are unchanged. **A month is settled as a sequence of on-scheme stretches, in date order.** At the end of a stretch that is an exit, the order is settle, cap test, exit, and the balance is 0; the next stretch accrues from 0; the month-end cap test acts on the last stretch only. A month can hold several exits. *Given up:* a single exit figure per record. *Told, not asked.* **The screen follows the same rule from W2d:** only flagged on-scheme days count toward its flex total (P-3, C3-R4).
- **S1-7. Caps (RQ-j).** The plus cap is `FlexPlusCapHours`, local only. Dropped: the central and position-override caps with their members and compiled values; the local legacy column, overlay and editor field, **and the legacy migrator's copy of it** (C3-R5; W3's table). **`role_config_overrides.max_flex_balance` and `norm_period_weeks` retire together with their three events' members** (TASK-14816's precedent: types and registrations kept, stored payloads still deserialise, `RoleConfigOverrideRetiredMemberTests` extended, **one G1 re-capture**). Above the plus cap: forfeit; no cap: "no flex cap configured"; minus cap: a breach recorded and shown to the leader; daily credit cap: worked hours count at most up to it per day (AU's "13 h credited per working day"; the per-day reading provisional). `FLEX_PAYOUT` only as the configured 1:1 cash action. A new or lowered cap applies to the whole balance from its date (provisional; *told, not asked* in cycle 1).
- **The record (R1).** `payroll_export_records` gains: `flex_cap_state` (`NO_CAP_CONFIGURED` / `WITHIN_CAP` / `FORFEITED` / `PAID_1_1` / `EXCEPTION` / `OFF_SCHEME`: the outcome of the month's last cap test; `OFF_SCHEME` when the month holds no on-scheme day) with `flex_cap_removed_hours` (summed over every cap test in the month); `flex_exit_kind` (`LEAVER` / `LEFT_SCHEME`) and **`flex_exit_date`**, both the last exit's; **`flex_exit_forfeited_hours` and `flex_exit_deficit_hours`**, two non-negative sums over the month's exits (they replace r2's signed `flex_exit_balance`, because a signed sum of two exits can hide both); `flex_minus_cap_breach_hours`; `flex_daily_cap_excess_hours`; **`flex_membership_stretches` (C3-R1)**: the month's flex-membership stretches as **readable text, not a hash**, so an auditor can read why a month refused (for example `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON`). They cover the month's calendar days plus the day after, from resolved membership facts only; employment dates are left out, so a date correction cannot cause a false refusal. **The dated exit list (date, kind, signed balance) sits on the flex result and the manifest.** **Identity (a unit fact):** closing = opening + delta − cap-removed − exit-forfeited + exit-deficit.
- **The CHECK** `payroll_export_records_balances_paired`, in both places (`init.sql:4889-4893`, `:5410-5417`): all null on a raw record; on a ledger record the state is set; `FORFEITED` / `PAID_1_1` imply removed hours > 0; the exit kind, date and two sums are all null or all set; **closing is 0 for `LEAVER`, and for `LEFT_SCHEME` dated the period's last day**; **`OFF_SCHEME` implies opening = closing = 0**; **a ledger record has its stretches set, a raw record has none** (C3-R1). Provenance unchanged.
- **S1-8. The leaver.** The frozen `SettlementCutoff` marks the leaving month; the exit closes the last stretch on the leaving day (positive forfeited, negative recorded and shown to HR, never deducted), closing 0, so a next-month rehire opens at 0. **A leaver rehired in the leaving month is unreachable:** single-spell storage cannot hold it (`FlexLedgerOpening.cs:82-83`).
- **S1-9. Customs.** A whole-day `GIVEN_TO_ALL` custom is credited from the frozen list, shown as the day's row, and counts as covered at the send check; working on it earns no more than an ordinary day (expert item 15, named interim). RQ-g both directions; RQ-h: an empty closure day is accepted, the norm counting, and the screen shows the debit (P-3). The customs writer re-derives quota use for its scope.
- **S1-10.** `SupplementRule.Evaluate` returns no lines. **RQ-e's interim** (registered): other types stay at stored hours after a backdated raise; repair by re-saving in Skema.

### The off-scheme ledger (owner Q1 = A; O-2; R1, R2; C3-R1)
*In plain words:* leaving the flex scheme is treated like leaving the job, as far as flex goes: on the last day on the scheme the balance is settled (hours above zero forfeited and shown, a deficit recorded and shown to HR, never deducted). While the person stays off, each month is an ordinary flex record holding 0, and returning starts from 0. Each recorded month keeps the membership history it was paid on; if HR later changes that history so that any recorded month no longer matches it, the next calculation refuses and names the earliest month to correct.
- **The exit** closes an on-scheme stretch (S1-6): `LEFT_SCHEME`, dated the last day on the scheme, balance then 0. Provisional beside expert item 16. The HR-facts editor shows the balance and a warning before an off-change is saved.
- **Where it sits (O-2):** in the month holding the last day on the scheme. A change from the 1st of M exits in M−1's record, and M is `OFF_SCHEME` 0 / 0. Forward-dated: M−1's normal calculation writes the exit. Backdated into an exported M−1: `HR_FACTS_CHANGE` lists M−1 (P-9), and M−1's correction writes it.
- **Within a month (R1):** off from the 10th and on from the 20th gives two stretches: the first ends in an exit (balance 0), the second accrues from 0, and the month closes at what the second stretch earned.
- **Off months:** a month wholly off writes a ledger record by the usual link (case 4a `CHAINED`, or 1/2/4c), opening = closing = 0, no cap test, `OFF_SCHEME`. Rejoining chains that 0. Someone off from their first month: case 2, `OFF_SCHEME` 0 → 0.
- **The stale-month refusal (C3-R1, widening cycle 2's R2).** Each ledger record stores its membership stretches (see "The record"), and M's piece freezes the membership timeline from the ledger start to M's first day (P-7). **The walk, which already visits every recorded month up to P (`FlexLedgerOpening.cs:253-292`), now also refuses `payroll-prior-month-stale`, naming the earliest month X whose stored stretches differ from the frozen timeline**, so `FlexLedgerRecord` gains the stretches (and the exit kind and date). The comparison covers every ledger record from the ledger start S to P, S included (its link is never re-derived, but its stretches are compared); a raw record has none and is skipped. It runs on every calculation, corrections included.
  - **Repair order:** the earliest stale month is named first, then each later month in order, the walk's existing behaviour (`:279-290`); this replaces cycle 2's "backwards one month at a time".
  - **Cycle 2's two predicates** ((i) M's first day off and P's closing not 0; (ii) M's first day on and P holding a `LEFT_SCHEME` exit dated its last day) are now consequences of the comparison and stay as test facts.
  - **No false refusal:** stretches come from membership facts only, so an employment-date correction with unchanged membership refuses nothing. **No dead end:** a named month's correction rewrites its stretches from today's timeline, which clears the condition that named it.
  - *Given up:* one more frozen input and one more column; a month can be held by a change far back, the same hand-off as today: M is not paid until HR corrects the named month, as with the ledger's other months-in-order refusals, which is better than recording a balance that contradicts Q1 = A. *Told, not asked.* An HRP row covers the hand-off: "HR corrects the named month, then each later one the next calculation names".

### W2e — the cap exception (cuttable)
Frozen on every piece of the month (the recheck's piece comparison covers it, `PeriodCalculationService.cs:1944`); its writer takes the pay-inputs lock, lands `FLEX_CAP_EXCEPTION_CHANGE` rows and joins the census; four-eyes, 403 on one's own balance; state `EXCEPTION`, applied to every cap test in its month.

### W3 — F1 and the week-based fields retire
F1 as r2: `WeeklyContext`, context days and `HoursReadStart`, the mid-week refusal, the prior-month approval (HRP-024 retires; the ledger's refusals stay), Do 7, Q7 (b), `PRIOR_MONTH_REOPENED` (HRP-001b), the `QUAL-209` block, `NextMonthReachOfReopen`, and `SettlingMondayAfter` (the reach returns to the interval's own end, `HrBackdateWorklistRepository.cs:1190-1192`). The weekly pipeline retires (cut 6). AC's 4-week position overrides and the thresholds retire; the Monday rule for the central `HasOvertime`, `HasMerarbejde`, `NormModel` (QUAL-BF-007).

**`NORM_CHECK_37H` reports the month norm, actual hours and deviation** (its `WEEKLY` alias the same); the multi-week mode, its id `NORM_CHECK_MULTIWEEK` and `EffectiveNormPeriodWeeks` go; the annual mode keeps the annual norm for the norm report (RQ-d).

**`NormPeriodWeeks`, file by file (R6; the 23 files under `src`).** No `src` file is allow-listed; a file may be, only by name, with a reason and a QUAL row.

| Files | Occ. | Disposition |
|---|---|---|
| `SharedKernel/Events/RoleConfigOverrideCreated.cs`, `-Updated.cs`, `-Superseded.cs`; `Models/RoleConfigOverride.cs`; `Infrastructure/RoleConfigOverrideRepository.cs` | 1+1+1+2+2 | retire with `max_flex_balance` (W2c, S1-7), one G1 re-capture |
| `SharedKernel/Models/CalculationResult.cs`; `Segmentation/CalculationResultMerger.cs`; `Payroll/Services/PeriodCalculationService.cs` (`:4598` doc, `:4693`, `:4894`) | 1+2+3 | the member retires by TASK-14816's precedent, with a retired-member deserialisation test |
| `RuleEngine/Rules/NormCheckRule.cs`; `RuleEngine/Rules/WeeklyTimelineCore.cs` | 7+10 | the multi-week mode and `EffectiveNormPeriodWeeks` go; the weekly core is replaced by the monthly core (W2b) |
| `SharedKernel/Models/AgreementRuleConfig.cs` (with `ValidNormPeriodWeeks`); `Config/CentralAgreementConfigs.cs`; `Config/PositionOverrideConfigs.cs` | 3+10+7 | member, valid-set and compiled values removed; G4 and G1's `SegmentManifestCreated` re-captured |
| `SharedKernel/Models/AgreementConfigEntity.cs`, `PositionOverrideConfigEntity.cs`; `Infrastructure/AgreementConfigRepository.cs`, `PositionOverrideRepository.cs`, `ConfigResolutionService.cs` | 2+2+2+5+1 | entity members, SQL columns (`init.sql:1504`, `:1710`, `:1749`) and the overlay removed |
| `Backend/Contracts/AgreementConfigResponses.cs`, `PositionOverrideResponses.cs`; `Endpoints/AgreementConfigEndpoints.cs`, `PositionOverrideEndpoints.cs`; `Validation/PositionOverrideValidator.cs` | 2+1+10+10+3 | response, request, validation and endpoint members removed |

The 16 frontend files (`AgreementConfigEditor.tsx`, `PositionOverrideManagement.tsx`, `ProfileEditor.tsx:88`, their tests, `api-types.ts`) lose the field in the ux task; the test files that name it are edited in the task that removes the member.

**`max_flex_balance`, file by file (C3-R5; 26 files, 113 occurrences under `src`, all spellings).** Retired in W2c (S1-7). Allow-listing the migrator is rejected: the column is dropped, so its insert could not run against the real schema.

| Files | Occ. | Disposition |
|---|---|---|
| `SharedKernel/Models/AgreementRuleConfig.cs`, `AgreementConfigEntity.cs`; `Config/CentralAgreementConfigs.cs`; `Infrastructure/AgreementConfigRepository.cs`; `Backend/Contracts/AgreementConfigResponses.cs`; `Endpoints/AgreementConfigEndpoints.cs` | 1+2+10+5+2+9 | the central cap: member, compiled values, column (`init.sql:1507` and seeds), response and endpoint removed; G4 and G1's `SegmentManifestCreated` re-captured |
| `SharedKernel/Models/PositionOverrideConfigEntity.cs`; `Config/PositionOverrideConfigs.cs`; `Infrastructure/PositionOverrideRepository.cs`; `Backend/Contracts/PositionOverrideResponses.cs`; `Endpoints/PositionOverrideEndpoints.cs`; `Validation/PositionOverrideValidator.cs` | 2+5+11+1+11+3 | the position override's cap: removed with its columns (`:1709`, `:1748`, seeds `:1773-1783`) |
| `SharedKernel/Models/LocalAgreementProfile.cs`; `Infrastructure/LocalAgreementProfileRepository.cs`, `ConfigResolutionService.cs`; `Backend/Contracts/ConfigResponses.cs`; `Endpoints/ConfigEndpoints.cs`; `Validators/ProfileAlignmentValidator.cs` | 4+8+6+3+7+1 | the local legacy cap: member, column (`:915`), overlay (`ConfigResolutionService.cs:217-223`), response, endpoint and validator removed |
| `Infrastructure/LocalAgreementProfileMigrator.cs` | 4 | **stops copying the cap** (`:567`, `:573`, `:583`), and its "no all-NULL profile rows" clause loses the column (`:397`). A legacy `MaxFlexBalance` key is **recognised, dropped by name and counted**, not an error (the legacy-key map, `LocalAgreementProfile.cs:90`); a legacy group whose only key was `MaxFlexBalance` creates no profile row, so the migrator's own all-NULL assertion (`:391-399`) still holds. `ProfileMigrationTests` (`:76-95`, `:482`) and `ProfileTestSchema.cs:82` are edited in the same task |
| `SharedKernel/Events/RoleConfigOverrideCreated.cs`, `-Updated.cs`, `-Superseded.cs`; `Models/RoleConfigOverride.cs`; `Infrastructure/RoleConfigOverrideRepository.cs` | 1+1+1+2+6 | retire with `norm_period_weeks` (S1-7), TASK-14816's precedent, one G1 re-capture |
| `RuleEngine/Rules/FlexBalanceRule.cs`, `WeeklyTimelineCore.cs` | 6+1 | the clamp and automatic payout give way to the cap test (W2b, W2c) |

The plan carries a per-file census of the same kind for each remaining grep term (`overtime_?threshold`, `WeeklyContext`, `PriorMonthNotApproved`, `agreement-change-mid-week`, `PRIOR_MONTH_REOPENED`, `SettlingMondayAfter`, `NORM_CHECK_MULTIWEEK`, `EffectiveNormPeriodWeeks`).

### W4 — PIN-1: re-pin and widen
- **Re-pin at 47 and 45.** All six employee-months, the AC ones included, derived by hand from the manifest and logged before capture, by an agent other than the core's implementer. **Two golden changes are deliberate (trace N-B):** `demo_styx1_0016`'s vacation moved Fri 26 Dec → Mon 29 Dec 2025 and `demo_styx1_0023`'s moved Fri 5 Jun → Mon 8 Jun 2026; **the hand derivations for 0016 and 0023 use the moved dates** (the moved-to day is no longer a generated work day). No other pinned month holds a moved absence.
- **Widening by a hand-built fixture:** two chained HK months (forfeiture, then a sick day); a leaver above a cap; a leaver with no cap; an institution with no cap; the QUAL-284 month.

### Frontend (ux)
`computeDayDiffs` per P-3 (W0: the bounded live total, full-day-only meaning `CARE_DAY` and `SENIOR_DAY` only; W2d: the closure flag, the custom's credit from live work, and per-day membership with one flagged-days total for the grid and "Denne måned", off-scheme days marked "not flex", a wholly-off month showing "Ikke på flexordning" and 0); `SkemaGrid.tsx`, `ManagerSkemaGrid.tsx`, `SkemaPage.tsx` (holidays with 0 norm, customs as the day's row, closure days marked, a saved clipped row's credited hours); `BalanceSummary.tsx` (forfeited at the cap, the month's exits, the minus-cap breach, the daily excess, "Ingen flexgrænse"); `HrFactsSection.tsx` (future dates, void or replace, the balance and warning before an off-change); `ProfileEditor.tsx`, `AgreementConfigEditor.tsx`, `PositionOverrideManagement.tsx` (caps and norm period gone); `TeamOversigt.tsx`; `CustomaryDaysEditor.tsx`; `WorklistList.tsx` (three new triggers; the SETTLED_YEAR row's figures and `SKEMA_SAVE`); HR's leaver list; `api-types.ts` regenerated.

### Docs owed (Orchestrator only)
ADR-043 stage-1 notes (D1, D2, D6 "as built", D9, D12; stretch settlement and the stale refusal under D2's flex membership); provisional items 4, 6, 7, 8, 11, 15, 16 and the new defaults (allocation order, new cap on the whole balance, daily-cap reading); **ADR-032 D4 extended** (use derived at every writer; a re-derived rise ungated on every route, negative remaining visible); ADR-033 (the reversal's step and its lock); ADR-016 D10 (markers; membership and the next day on the piece; customs on the run; the exception); ADR-017, ADR-024; QUAL rows (QUAL-284 widened; the RQ-e row with the full-day-only flag; closures as listed); QUAL-BF-001, -007, -009; HRP-001b, -024 retired, -026, -027, -029, -028 deferred, **a new HRP row for the stale-month refusal's hand-off** ("payroll refuses a month whose recorded membership stretches, or a later month's, no longer match the history; HR corrects the named earliest month, then each later one the next calculation names"), one for the exit's deficit shown to HR, and the SETTLED_YEAR row's would-be figure (stored + pending, C3-R2); the performance register; QUALITY, ARCHITECTURE, FRONTEND, `danish-agreements.md`, `db-schema.md`; ROADMAP:341-345; `SYSTEM_TARGET.md:234` flagged; **the "told, not asked" section below, recorded in the sprint log.**

---

## Told, not asked (for the sprint log)
Ruled in cycles 2 and 3 as Q1 = A's mechanism or as engineering choices; the owner is told, not asked:
1. **Stretch-by-stretch settlement:** a month can hold several exits (S1-6, R1).
2. **The stale-month refusal:** payroll refuses while **any recorded month whose membership stretches no longer match the history** stands uncorrected, naming the earliest; later months are not paid until HR corrects it (R2, widened by C3-R1).
3. **A re-derived rise is ungated** on every route, a Skema save included; negative remaining stays visible (ADR-032 D4 extended; N-1 (a)).
4. **No pay line for a 0-hour row;** `ClippedAbsences` names it (N-1 (b)).
5. **In a settled holiday year the quota gate reads the would-be use** (frozen + pending), so a booking beyond what is left is refused as in any year, while the frozen figure is never touched (C3-R2).

Carried from cycle 1: RQ-j (the central caps dropped), RQ-d (AC research and teaching staff on the month-norm function), and a new cap applying to the whole balance.

## Explicitly out of scope
- Stage 2 and 3: decided hours, +50 %, the +25 % supplement and § 14, the overtime account, AC claims; the regime's pay effect; D11; a per-period regime history.
- **QUAL-225, the HR-entered opening balance (HRP-028), deferred by the owner (Q2):** "the ledger opens at 0; an earlier balance has no way in yet"; lane E3.
- Settlement periods other than `MONTH`; suspension in peak periods; per-group caps; the `WeeklyNormHours` Monday rule (expert item 18); OR-F7.

## Rulings in force
RQ-a … RQ-j as ruled in cycle 1 (r2's table); owner Q1 = A and Q2 = defer; O-1 and O-2; cycle 2's R1–R8 and N-1 (a)–(c); cycle 3's C3-R1 … C3-R6 (N-A … N-E). No owner question is open.

## Assumptions
1. Reseed, don't migrate. 2. Payroll calculates approved months only. 3. Holiday dates before 2024 apply Store Bededag. 4. The daily credit cap's per-day reading is provisional. 5. `HasOvertime`, `HasMerarbejde` and `ANNUAL_ACTIVITY` stay. 6. Forfeiture and a custom's credit are records and flex credits, not export lines. 7. S145 Q2 = A's rounding stands. 8. A regime-only HR-facts edit moves nothing until stage 2.

## Acceptance Criteria
**W0 — QUAL-284**
- [ ] *Docker:* the register's example (HK, June 2026, 22 × 7.4 h, 35 h from 1 June) closes **+0.00 h** for vacation, sick and unpaid leave (`ABSENCE_CALC` 7.0 h a day).
- [ ] *Unit, both lanes, one table:* vacation 3.7 + special holiday 3.7 on a 3.7 h day → 3.7 / 1.0 and 0 / 0, no line; sick 3.7 + vacation 3.7 on a 7.0 h day → vacation 3.3 h / 0.4714; unpaid leave bounded after credits; a care day after a raise (40 h) credited 8.0 h, use 1.0.
- [ ] *Docker:* **zero use, named (R7):** sick 3.7 h + vacation 3.7 h, the norm cut to 18.5 h, so planned is 3.7 h: sick credited 3.7 h, vacation **0 h, use 0, no pay line**, named in `ClippedAbsences`.
- [ ] *Docker:* the half day (3.7 h keeps its hours; use 0.5000 → 0.5286, or 0.4714 with 3.7 h worked) and the cleared work (back to 3.7 h and 0.5286, `TriggerKind = SKEMA_SAVE`).
- [ ] *Docker:* **the ungated rise (N-1 (a)):** with 0.02 vacation days left, clearing the mistaken work raises use to 0.5286; the clear succeeds and the remaining shows negative.
- [ ] *Docker:* **the settled year, end to end (O-1, N-3):** a backdated publish into a settled year is skipped and reported with stored and would-be use; HR's reversal takes the pay-inputs lock shared, then the employee lock, and re-derives the year's use before re-settling. `BareSettlementReversal_DoesNotWait` re-pinned as a shared waiter.
- [ ] *Docker:* **a Skema save into a settled year (N-2, C3-R2):** March 2026 unsent, entitlement year 2025 settled with N vacation days left; a VACATION save on 10 March 2026 within N succeeds; the row stores its own days; the change is skipped into pending and reported on the SETTLED_YEAR row with `SKEMA_SAVE`, stored and would-be (stored + pending). Then: **a second save beyond the remaining days is refused with the ordinary quota error**; **a clear gives its days back into pending, and a later booking then fits**; **frozen `used` is unchanged throughout**; **after HR's reversal, `used` equals the would-be figure and pending is 0**.
- [ ] *Docker:* each re-deriving writer re-derives under the lock order; the static census lists all 13 exclusive takers with a disposition.
- [ ] *Unit:* entries 3.33 h and intervals 3.3333 h give the same allocation in both lanes; the quota and full-day-only sets equal their Backend sources.
- [ ] *Unit + vitest:* **the screen (P-3):** `ScreenParityTests` gains an over-bound day (screen = payroll); vitest gains an over-bound case beside the "full-absence day → 0,0" pins (`SkemaGrid.tsx:376-378`) and **an unsaved edit** (7.4 h typed on an empty day shows 0,0 at once); both suites read the shared day-total table.
- [ ] Marker `weekly-timeline-v4`; **PIN-1 2/2 byte-identical at CI-W0**; the goldens move only as the golden table's W0 column says (G1: `TriggerKind`).

**W1 — inputs**
- [ ] *Unit:* each new member round-trips, the membership timeline from the ledger start included; G1 and G4 re-captured with only the golden table's W1 changes.
- [ ] *Docker:* a custom edit and a membership edit trip the recheck; **every membership write kind (create, in-place update, supersede, void, replace) lists exported months from one day before the earliest changed day**; both writers in the lock census.
- [ ] *Docker:* future-dated HR facts; voiding a not-yet-started HR-facts row and custom; a save before a scheduled row refused, naming it.
- [ ] **PIN-1 2/2 byte-identical at CI-W1.**

**W2 — the model**
- [ ] *Unit:* June 2026 = 162.80 h; June 2025 = 148.00 h closing +6.00 h; `ScreenParityTests` over a month with a holiday and a mid-month fraction change.
- [ ] *Docker:* March and April 2026 chained (OK24 capped, OK26 not): March `FORFEITED`, April "no flex cap configured", April's norm 140.60 h by hand.
- [ ] *Unit:* no `OVERTIME_*` / `MERARBEJDE` line; `SUPPLEMENT_CALC` empty; three timeline rows.
- [ ] *Unit:* **the identity** closing = opening + delta − cap-removed − exit-forfeited + exit-deficit holds on every fixture; the CHECK refuses a `LEAVER` or last-day `LEFT_SCHEME` record with a non-zero closing, and an `OFF_SCHEME` record with a non-zero balance.
- [ ] *Docker:* forfeiture; "no flex cap configured"; minus-cap breach recorded, not deducted; daily-cap excess; 1:1 cash only when configured.
- [ ] *Docker:* **intra-month on → off → on (R1):** opening +10 h; off from the 10th, on from the 20th, the later stretch earning +5 h: one exit dated the 9th forfeits 10 h, **closing +5 h**.
- [ ] *Docker:* **two exits in one month:** off from the 10th, on from the 15th, off from the 25th: exits dated the 9th and the 24th, both listed on the result and manifest, the two sums recorded, the last exit's kind and date on the record.
- [ ] *Docker:* **on → off → on across months** (off from the 1st of the middle month), then a correction of the off month: the exit forfeits a positive balance in the month before, the off month is `OFF_SCHEME` 0 → 0, the rejoin opens `CHAINED` at 0, the correction leaves all three consistent; a negative balance at the exit is recorded, not deducted; someone off from their first month records `LEDGER_START` 0 → 0.
- [ ] *Docker (O-2):* a **forward-dated** off-change from the 1st of M: M−1's normal calculation writes the exit; a **backdated** one into an exported M−1: `HR_FACTS_CHANGE` lists M−1, and its correction writes the exit.
- [ ] *Docker:* **the undo:** an off-change from 1 June makes the exported May forfeit and close 0; HR saves "on" at the same date: May is listed, **June refuses `payroll-prior-month-stale` naming May** (May's stored stretches end `06-01 OFF`), and May's correction restores the balance; June then chains it.
- [ ] *Docker (C3-R1), the stale-month walk:*
  - **Simple:** February exported; "off from 1 March" recorded; **March refuses naming February**.
  - **Deep:** March and April exported first, then "off from 1 March" recorded: **May names February**; after February's correction it names March, then April.
  - **Late undo:** May (with the exit), June and July exported; then "on" saved at 1 June: **August names May**.
  - **Interior, old:** February, March and April exported at +30 h; in May HR saves "off from 10 February" and "on from 20 February": **May names February, whose correction settles the 9th** (the exit), and the later months are then named in order.
  - **No false refusal:** an employment-date correction with unchanged membership refuses nothing.
  - Cycle 2's predicates (i) and (ii) stay as unit facts of the comparison.
- [ ] *Docker:* a leaver closes at 0 with its exit recorded; a next-month rehire opens at 0.
- [ ] *Docker:* **the custom over a vacation (R7):** a whole-day `GIVEN_TO_ALL` custom created over a stored vacation re-derives its use to 0 through `EntitlementBalanceRevalued`, and its pay line goes, named in `ClippedAbsences`; a local-profile office-hours change re-derives the same way (unless cut 4 is taken).
- [ ] *Docker:* replay after live edits to customs, membership and office hours reproduces the month (same marker).
- [ ] *Unit + Docker:* customs whole and part, the custom first, worked hours on a custom; RQ-f, -g, -h.
- [ ] *Unit + vitest (W2d):* **an empty closure day** shows −norm in the grid and "Denne måned", and `ScreenParityTests` pins the closure day (screen = payroll).
- [ ] *Unit + vitest (W2d), the custom from live work (C3-R3):* a whole-day custom with 3 h typed → credit 4.4, difference 0; a 3.7 h custom with 5 h typed → credit 2.4, difference 0; saved work cleared on a custom day → the credit rises; a saved clipped row's credited hours hide once the day's work intervals change. Both suites read the shared table, which also holds the flagged-other-type row (N-D).
- [ ] *vitest + `ScreenParityTests` (W2d), membership on screen (C3-R4):* a **wholly off-scheme month** shows "Ikke på flexordning" and a flex total of 0, its days' differences marked not flex; the **intra-month case** (off from the 10th, on from the 20th) gives a screen total equal to payroll's flex delta.
- [ ] *Unit (W2a):* the draw fingerprint byte-identical for 47 and 45; the move runs as a pass over the finished pick list; the wrap rule fails by name when no day is free; **the moved-absence log equals trace N-B's six moves** (0016 → 29 Dec and 0023 → 8 Jun in APPROVED months; 0002, 0004, 0030 → 29 Dec; 0021 → 8 Jun).
- [ ] Marker `monthly-norm-v1`; a v4 manifest refused by name. *W2e, if built:* revoking an exception trips the recheck; own balance → 403.

**W3 — retirements**
- [ ] A case-insensitive `git grep -i -E` over `src/`, `frontend/src`, `docker/`, `tools/`, `tests/` for `max_?flex_?balance`, `overtime_?threshold`, `norm_?period_?weeks`, `WeeklyContext`, `PriorMonthNotApproved`, `agreement-change-mid-week`, `PRIOR_MONTH_REOPENED|PriorMonthReopened`, `SettlingMondayAfter`, `NORM_CHECK_MULTIWEEK`, `EffectiveNormPeriodWeeks` finds nothing outside **a named allow-list**: retired-member deserialisation tests (`RoleConfigOverrideRetiredMemberTests.cs` and the new `CalculationResult` one), the legacy-schema migration tests, `init.sql`'s drop statements and migration notes, and, **only if cut 5 is taken, its names as named dormant checks** (`PRIOR_MONTH_REOPENED`, the `QUAL-209` block); every entry with its reason.
- [ ] `NORM_CHECK_37H` reports the month norm, actual hours and deviation; the 23-file `NormPeriodWeeks` table and the 26-file `max_flex_balance` table hold; the allow-list is unchanged by C3-R5 (see the report on the recognised legacy key's name).
- [ ] *Docker:* the migrator no longer copies the cap; a legacy `MaxFlexBalance` key is dropped by name and counted, not an error; a group whose only key was it creates no profile row; `ProfileMigrationTests` green on the edited schema.
- [ ] *Docker:* a month opening mid-week with M−1 not approved calculates; a not-recorded M−1 is still refused. The weekly pipeline's task type is refused (unless cut 6).

**W4 — PIN-1**
- [ ] Six hand derivations logged before capture, **0016's and 0023's on the moved dates (29 Dec 2025, 8 Jun 2026)**; PIN-1 2/2 on new goldens equal to them; the golden diff shows those two moves as deliberate; the widened fixture green against hand-written values; `DemoPinSeedSelectionTests` green; the committed seed and DemoSeed goldens re-captured.

**Suites, build and records**
- [ ] Unit, DemoSeed, Regression, Smoke, vitest, e2e green; each count difference from S149 (Unit 1864 · DemoSeed 180 · Regression 3009 · Smoke 10 · vitest 1409 · e2e 7) explained; 0 errors; CA2100 ≤ 114.
- [ ] The register rows as r2 lists; the "told, not asked" records; the Ponytail trial's decision at the close; every open `(unproven)` NOTE naming an invariant becomes a QUAL or SEC row; the model-routing register's S150 row.

## Risks & Conflicts
**Invariant risks**
- *Domain correctness — no unchanged control after W1.* *Guard:* two byte-identical checkpoints; six hand derivations; the fixture; the OK-transition chain.
- *Domain correctness — engine, Backend and screen drifting.* *Guard:* one allocation function; one case table read by both C# lanes and vitest; set-equality tests; the rounding pin.
- *Domain correctness — a balance that contradicts membership.* *Guard:* the reach rule, the stored stretches and the walk's comparison, the tightened CHECK and the identity.
- *Domain correctness — overbooking in a settled year.* *Guard:* the pending figure and the gate reading frozen + pending (C3-R2).
- *Auditability — persisted shapes change on purpose* (G1 four times, G4 three times; two markers). *Guard:* the golden table; re-captured only in the task that changes the shape; diffs logged.
- *Integration isolation:* payroll newly reads two Backend tables, read-only. *Security:* the cap exception (four-eyes, 403); more writers take the global lock.

**Technical risks**
- A publish takes one lock per affected employee (performance register).
- The reversal's re-derivation must reach the dated planned hours from `SettlementReversalService` (Infrastructure); today's day-norm calculator is a Backend service.
- The stale-month refusal can hold several months behind one uncorrected record, now from any depth; the HRP row and the naming refusal are the hand-off.
- Settlement paths and the balance seed sum the rows' own days (`VacationSettlementService.cs:1019`, `:1926`; `EntitlementBalanceRepository.cs:613`), so a skipped row's stored days become visible to them; Step 0b checks this against S138's settled-row guarantees.
- Retiring F1 touches the worklist and corrections; QUAL-209-class tests invert.

**Process risks**
- Regression ~2 h per CI checkpoint, five checkpoints; worktrees pruned after each wave.

## Readiness: READY
Cycle 2's instructions 1–3 and every cycle-3 instruction are drafted; the N-2, N-4 and N-B traces are in. Nothing waits on the owner. **Step 0b, both lenses, verifies on the plan built from r3.1:** C3-R1's no-false-refusal and no-dead-end properties; C3-R2's pending figure against S138's settled-row guarantees (including the settlement paths that sum row days); and C3-R3 to C3-R5.

> **To go deeper, consider:** the stale-month refusal makes the flex ledger check every recorded month's *inputs* (its membership stretches) against today's history, where until now it checked only that records chain to records. It is the first time the ledger asks "does this history still agree with the facts behind it?" Should stage 2's decided hours, which also change what a past month should have recorded, use the same pattern, or should every pay-input write instead list exactly the months it invalidates and leave the ledger checking records only?

---

## r3 → r3.1 changes (cycle 3)
- Instr. 1 (C3-R1: stretches on the record, the frozen timeline, the walk names the earliest stale month; r3:31, :279; delete "the walk's links … keep comparing records only") → "What cycle 2 changed" (the "cannot hide" bullet), P-7, "The record" (`flex_membership_stretches`), the CHECK, "The stale-month refusal", Risks.
- Instr. 2 (W2 Docker facts: simple, deep, late undo, interior, no false refusal; replacing r3:254) → W2 "the stale-month walk" criterion.
- Instr. 3 (C3-R2: the pending figure, the gate, the row, the clear, the reversal; extending r3:231) → P-4 "The pending figure and the gate"; the W0 settled-year save criterion.
- Instr. 4 (C3-R3: the custom's hours served unclipped, credit from live work, the served-row guard with intervals; table and vitest rows) → P-3, S1-9 (via P-3), Frontend; the W2d custom criterion.
- Instr. 5 (C3-R4: per-day membership, the flagged-days total, "Ikke på flexordning") → P-3, S1-6, Frontend; the W2d membership criterion.
- Instr. 6 (C3-R5: the migrator, the 26-file table, the allow-list unchanged) → S1-7, W3's `max_flex_balance` table, the W3 criteria; Facts.
- Instr. 7 (N-B, N-C in S1-1; N-D in P-3; N-E's golden table) → S1-1's generator paragraph (the trace's complete list), Facts; P-3's live total and table; "Golden moves per wave"; W4 (both APPROVED moves, hand derivations on the moved dates).
- Instr. 8 ("told, not asked" item 2 widened, item 5 new; the HRP row's wording) → "Told, not asked"; Docs owed.
- Instr. 9 (Step 0b's checks) → Readiness.
- Codex W10 = Fable W-3 → C3-R3. Codex W11 → C3-R4. Fable W-1 + N-A → C3-R1 and instruction 2. Fable W-2 → C3-R2. Fable W-4 → C3-R5. Fable N-B (run as a trace, complete list) → S1-1, W4. N-C → S1-1. N-D → P-3. N-E → the golden table.

## r2 → r3 changes
- Instr. 1 (R1: stretches, exit list, `flex_exit_date`, two sums, identity, CHECK) → S1-6, "The record", the CHECK, S1-8, "The off-scheme ledger"; W2 identity criterion.
- Instr. 2 (R2: reach, refusal predicates, `OFF_SCHEME` CHECK) → P-9, P-14, "The stale-month refusal", the CHECK.
- Instr. 3 (W2 Docker facts) → W2: intra-month, two exits, the undo, the unworked row.
- Instr. 4 (R3, R4: live bounded total, served-row rule, closure flag and custom credit, case table, vitest and parity cases) → P-3; W0 and W2d screen criteria; Frontend.
- Instr. 5 (R5: DemoSeed in W2c; the fingerprint's exclusion) → Waves (W2c), the fingerprint sentence; Facts (four files).
- Instr. 6 (R6: 23-file table, role-override retirement, `CalculationResult`, `NORM_CHECK_37H`, allow-list) → W3, S1-7, the W3 grep criterion.
- Instr. 7 (R7) → W0 "zero use, named"; W2 "the custom over a vacation".
- Instr. 8 (N-1 (a), N-2, N-1 (b), N-1 (c)) → P-4 "quota gate" and "settled years reached by a Skema save"; P-2; P-1 step 4.
- Instr. 9 (N-3) → P-4 "Settled holiday years"; W0 settled-year criterion.
- Instr. 10 (N-4) → S1-1's generator paragraph; W2a criterion.
- Instr. 11 (N-5) → the cut table (cut 5's grep, cut 6) and "Never cut".
- Instr. 12 (docs) → Docs owed; "Told, not asked".
- Instr. 13 → Readiness.
- Codex B7 = Fable W-B → R1 above. Codex W8 ≈ Fable W-A → R2 above. Codex W9 → R3 (P-3, S1-9, W2d criterion).
- Fable W-C → R4 (P-3). W-D → R5. W-E → R6. W-F → R7.
- Fable N-1 → P-1, P-2, P-4. N-2 (proved by trace) → P-4, W0 criterion. N-3 → P-4. N-4 (confirmed by trace) → S1-1. N-5 → cut table. N-6 → the Orchestrator's (the sprint log's handoff block).
- Traces: N-2 and N-4 are in, so no sentence is marked "(trace pending)".
- Trimmed for length: the r1 → r2 map (it stays in r2), the cycle-1 RQ table (now one line), r2's writer-census table (now one paragraph, unchanged in substance).

---
*Revision history.*
- r1 (2026-11-30, at `5b557e1e`): `planner` (Opus 5.5). Drafted from both S150 censuses, the S148 build input, ADR-043 and the brief.
- r2 (2026-11-30, at `5b557e1e`): absorbs cycle 1: the day-level allocation, use derived from the day's state, the off-scheme ledger record, the record's separate homes, the central caps dropped, the cut rules, the generator change to W2a.
- r2 final (2026-12-01): owner Q1 = A, Q2 = defer; N5 proved; Orchestrator rulings O-1, O-2.
- r3 (2026-12-01, at `5b557e1e`): `planner` (Opus 5.5). Absorbs cycle 2 (Codex BLOCKED B7, W8, W9; Fable APPROVED-WITH-WARNINGS) per the adjudication's R1–R8 and N-1 (a)–(c), and the N-2 and N-4 traces: stretch-by-stretch settlement, the stale-month refusal and reach rule, the bounded live screen total, the 23-file `NormPeriodWeeks` retirement, the wrap rule. Premise contradictions in `REFINEMENT-s150-stage1-r3-report.md`.
- r3.1 (2026-12-01, at `5b557e1e`): `planner` (Opus 5.5). r3 with the cycle-3 adjudication applied (both lenses APPROVED-WITH-WARNINGS; C3-R1 … C3-R6) and the N-B trace: membership stretches stored and compared across the ledger, the settled-year pending figure and gate, the custom's credit and flex membership on screen, the migrator and the 26-file `max_flex_balance` table, the golden table, the complete list of demo moves.

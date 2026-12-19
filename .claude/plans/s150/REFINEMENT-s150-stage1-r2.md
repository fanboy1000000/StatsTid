# Refinement — S150: ADR-043 stage 1, QUAL-284 first — r2

| | |
|---|---|
| **Status** | r2 final. Absorbs the Step 4 cycle-1 adjudication (`.claude/reviews/S150-refinement-adjudication-c1.md`, RULED-WITH-QUESTIONS), the owner's answers (2026-12-01: **Q1 = A**, settle like a leaver; **Q2 = defer**), the Orchestrator's rulings **O-1** (the settled-year repair) and **O-2** (where a scheme exit sits), and the N5 trace (`.claude/plans/s150/trace-N5-skema-month-diff.md`, PROVED). |
| **Drafter** | `planner` (Opus 5.5), 2026-11-30, finalized 2026-12-01. Drafts only; rules nothing. |
| **Code read at** | `5b557e1e` (master), unchanged since r1. Every file:line below was opened at that commit. Where the code disagrees with a ruling's premise, r2 drafts per the ruling and the report says so (`REFINEMENT-s150-stage1-r2-report.md`). |
| **Step 7a base** | `853012af` (S149 close). |
| **Inputs** | r1 and its report; Codex c1 and Fable c1 (both BLOCKED); the adjudication (binding); r1's inputs (both censuses, the S148 build input, ADR-043, ROADMAP, the registers). |

---

## What You Asked For
Build ADR-043's stage 1 in S150, with QUAL-284 first: "QUAL-284 first … then the monthly norm and flex by default, the PIN-1 re-pin and widening, and every item passed on to the stage-1 refinement" (`ROADMAP.md:130-131`).

## What You Actually Need

**In plain words.** Today StatsTid judges overtime week by week and pays it automatically, ignores public holidays when it works out how many hours a person owes, and pays out flex above a cap nobody agreed. Stage 1 replaces that with what the state agreements say:
- **The norm is a calendar month:** 7.4 h for each working day, part-timers pro rata, minus public holidays on a weekday. June 2026 is 162.80 h (Grundlovsdag is *not* a public holiday), not 155.40 h.
- **Every hour above the norm is flex, hour for hour, for everyone.** The weekly overtime rule and its 50 %/100 % tiers stop. Ordered hours earn nothing extra until stage 2: a named interim limit.
- **A day of paid absence is credited with what the day was worth, never more.**
- **Each institution's own flex rules reach pay.** Flex above the institution's cap is *forfeited and shown*; with no cap set nothing is forfeited and the month says "no flex cap configured". A leaver's balance is settled in the leaving month. Paid customary days off (24 December, say) are credited.
- **Every HK and PROSA demo payslip changes.** That is the point, so the pay pin (PIN-1, the demo payslips frozen as a regression check) is re-recorded and widened.

**Why QUAL-284 comes first, on today's weekly model.** If an administrator changes a norm *backwards in time*, absence already saved can be worth more than the day now is, and payroll credits flex nobody earned. The register's example: 7.4 h of absence on each of June 2026's 22 weekdays at 37 h; a 35 h norm is then published from 1 June; payroll derives 154.0 h of norm but credits 162.8 h, so June closes with **8.8 h of free flex**. Fixing it while every other pay figure is still today's gives one clean check (the demo payslips must not move at all) before stage 1 moves them all.

**What cycle 1 changed, in plain words.**
- **A day is one budget, not a pile of separate rows.** When a day holds two absences (half a day sick, half a day vacation) and the day becomes worth less, something must decide which absence gets the remaining hours. r1 clipped each row on its own, so pay could credit 3.3 h of vacation while the vacation quota was charged for 3.7 h. r2 has **one shared function that hands out a day's hours to its rows in a fixed order**; the engine, the pay line and the quota count all call it, so they cannot disagree.
- **Quota use follows the day, whenever the day changes.** How much of a vacation day a row uses is now a function of the day itself (its rows, planned hours and worked hours). Every change to any of those re-derives it: HR's dated changes and the employee's own Skema saves, clears included.
- **Someone taken off the flex scheme stays payable.** r1 would have left an off-scheme month without a flex record, and the ledger refuses every month after such a gap. r2 writes an ordinary ledger record for that month, marked `OFF_SCHEME`. **The owner chose (Q1 = A) to settle the balance like a leaver's** on the last day on the scheme: hours above zero are forfeited and shown, a deficit is recorded and shown to HR but never deducted, the off months record 0, and rejoining starts at 0.
- **Unpaid leave had the same hole** (a stored 7.4 h unpaid day on a 7.0 h day also gave 0.4 h of free flex), so W0 bounds it too.
- **The screen must agree with payroll from W0 on.** The employee's Skema month difference and the balance page's "Denne måned" are added up in the browser from the stored absence hours (the N5 trace). Without a change, the register's example would show +8.8 h on screen while payroll closes at 0. In W0 the Backend serves each day's credited hours and the screen uses them.

---

## Facts (verified at `5b557e1e`)

**QUAL-284: the credit, the pay line and the quota**
- The engine credits the **stored** hours of every credit-class absence (`src/RuleEngine/StatsTid.RuleEngine.Api/Rules/AbsenceRule.cs:146-152`, `:139-140`; the class says so, `:29-31`). Sick days are not immune: the QUAL-284 row's sentence is wrong (record correction).
- The credit loop sums stored hours per row with no per-day bound, and **unpaid leave the same**: `reduction += EffectiveHours(...)` (`WeeklyTimelineCore.cs:331-342`, reduction `:340-341`); flex = worked + credits − (norm − reduction) (`FlexBalanceRule.cs:39-41`).
- The pay line `ABSENCE_CALC` is one line per row at stored hours (`AbsenceRule.cs:66-80`), evaluated through `/evaluate-absence`, which "reads no configuration" (`PeriodCalculationService.cs:4744-4748`, call `:4764`).
- The Skema bound sums **credit-class** rows only (`src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:2095-2107`): paid absence ≤ max(0, planned − worked) (`:2121-2122`), planned the § 7 nr. 2 day rounded to 2 dp (`:2112-2120`; `RoundBasis` `:141-146`). A date touched only by clears is not judged (`ADR-043:184`).
- Worked hours: the engine sums entries; the save uses max(entries, intervals) (`SkemaEndpoints.cs:2180-2204`). The send gate compares the two per day **after rounding both to 2 dp, tolerance 0.005** (`AllocationBalance.cs:74`, `:80`, `:86`, `:106-108`; gate `ApprovalEndpoints.cs:2603-2665`): equal at 2 dp, not equal outright (3 h 20 min of intervals is 3.3333 h; entries of 3.33 pass).
- Quota use is Backend-only: hours ÷ the day's hours, 4 dp; no divisor gives null (`ConsumptionCalculator.cs:218-223`). Quota types: `VACATION`, `CARE_DAY`, `SENIOR_DAY`, `SPECIAL_HOLIDAY_ALLOWANCE` (`EntitlementMapping.cs:59-75`, Backend). `AbsenceTypes` and `AbsenceClassification` (declaration order `AbsenceClassification.cs:84-138`) are SharedKernel.
- **Full-day-only is a dated config flag, not a type list:** the save reads `entitlement_configs.full_day_only` per row (`SkemaEndpoints.cs:1313-1326`); a CHECK forces it for `CARE_DAY` and `SENIOR_DAY` (`init.sql:1840-1841`), the seeds set it for those only, and an admin may set it on another type (`FullDayOnlyGuard.cs:17`, `:27`).
- One current Skema row per employee, date and type (`init.sql:3440-3442`); rows posted outside Skema are not covered.
- The profile route revalues with **no clip** (`EmployeeProfileEndpoints.cs:2166-2168`); a date with no covering profile is left as recorded (`:2136-2156`), and so is one with a zero divisor (`:2169-2170`); a settled holiday year is skipped and reported (`:1150-1167` → `HrBackdateWorklistRepository.cs:1492`). The code names HR's repair as ADR-033's reverse-then-re-settle (`HrBackdateWorklistRepository.cs:22-23`, `:341-342`). **`SettlementReversalService` revalues nothing** (no revaluation call in the file).
- `EntitlementBalanceRevalued` carries `TriggeringProfileEventId` only (`SharedKernel/Events/EntitlementBalanceRevalued.cs`); replay applies it in event order (`ProjectionBackfillService.cs:227-232`). G1 holds it.
- **The pay-inputs lock has 13 exclusive takers:** `AdminEndpoints.cs:1858` (user edit, org/agreement), `:2975` (agreement code); `AgreementConfigEndpoints.cs:517` (publish); `ConfigEndpoints.cs:305` (local profile); `EmployeeProfileEndpoints.cs:464` (PUT), `:1534` (close from today); `EmploymentDateEndpoints.cs:214`, `:581` (start, end); `PositionOverrideEndpoints.cs:156`, `:349`, `:492`, `:640`; `SettlementReversalService.cs:176` (end-date correction only). Skema saves take the per-employee lock (`employee-<id>`), not this one; where both are taken the employee lock comes first after it (`EmployeeConsumptionLock.cs:38-44`).
- An exported month cannot be reopened (`ApprovalEndpoints.cs:2080-2091`).
- **The screens compute the month difference themselves (Fable N5, proved by trace):** `computeDayDiffs` adds every absence cell's stored hours with no per-day bound, diff = worked (from intervals) + absence − norm (`frontend/src/hooks/useSkema.ts:1167-1190`), summed by `computeMonthDiffTotal` (`:1194-1198`); the grid calls it (`SkemaGrid.tsx:379-394`) and so does the balance page's "Denne måned" (`useBalanceSummary.ts:96-98`). The only Backend input is the served day norm. Teamoversigt reads the recorded closing and is unaffected. The "full-absence day → 0,0" pins (`SkemaGrid.tsx:376-378`) hold only for days within their budget.

**The flex ledger**
- One opening function: case 1 `LEDGER_START`, 2 empty ledger, 3 before the start (untracked), **4a** previous month employed and a ledger record → chain its closing, **4b** employed but no ledger record → refuse `payroll-prior-month-not-recorded`, 4c not employed → `REHIRE` 0 (`FlexLedgerOpening.cs:33-48`; code `:352-373`). A month with no employed day writes nothing (`:33`); the walk re-checks every employed ledger month back to the start (`:52-71`); only whole calendar months are written (`:444-448`).
- The record's CHECK: the three balance columns all null (a raw record) or all set, provenance in `LEDGER_START`, `CHAINED`, `REHIRE` (`init.sql:4889-4893`), **repeated in the re-run segment** (`:5410-5417`).
- OK26 starts 1 April 2026 (`OkVersionResolver.cs:19`): no month spans the transition.

**The weekly core and F1 (what stage 1 replaces)** — as r1: marker `weekly-timeline-v3` (`WeeklyTimelineCore.cs:154`), refused on replay by name (`PeriodCalculationService.cs:3379-3390`); weekly overtime `:176-204`, tiers `OvertimeRule.cs:33-95`; flex uses the weekday norm for every norm model (`WeeklyTimelineCore.cs:315-322`); holidays lower no norm (`DayNorm.cs`); flex above `MaxFlexBalance` paid as `FLEX_PAYOUT` (`FlexBalanceRule.cs:44-48`, `:68-82`). F1's machinery as r1 listed, plus the worklist's `SettlingMondayAfter` (`HrBackdateWorklistRepository.cs:571-572`, used `:1190-1192`) and `NextMonthReachOfReopen` (`:590-596`). HRP-024's check fires only through context days (`PeriodCalculationService.cs:4476-4489`). Payroll's merge expects exactly three timeline rows (`:5206-5209`).

**Caps and inputs**
- Central caps: `agreement_configs.max_flex_balance` (`init.sql:1507`, ten seeds `:1626-1680`); the position override's (`:1709`, `:1748`; 200 h for AC `DEPARTMENT_HEAD`, `:1773-1783`; applied `PositionOverrideConfigs.cs:78`); the local legacy cap (`init.sql:915`, overlaid `ConfigResolutionService.cs:217-223`); `role_config_overrides.max_flex_balance` (`init.sql:2690`) and its three events. **Nothing calls `RoleConfigOverrideRepository`** outside its own model (grep): the table is dormant.
- **`flex_carryover_max` already retired in S148** (TASK-14816, `7b694f69`: SharedKernel, events, schema); stored role-override payloads carrying it still deserialise (`RoleConfigOverrideRetiredMemberTests.cs`). It is the precedent for retiring a member from stored events.
- The eighteen local settings (`init.sql:923-942`; above-cap action `FORFEIT` only, `:928`; daily credit cap `:927`; credit basis `:942`); `AgreementRuleConfig` has none of them.
- The recheck compares the settlement cutoff, the pieces and the config runs in frozen JSON (`PeriodCalculationService.cs:1935-1945`): a member on `FrozenPiece` (`PlanInputs.cs:144`) or `FrozenConfigRun` (`:195`) is covered by construction; one directly on `PlanInputs` is not.
- Customs (`init.sql:984-1010`, `ON_REQUEST` allowed `:995`): per organisation, optionally one agreement. The overlap key is organisation + agreement scope + the same single date or month/day, **without `kind`** (`CustomaryDayRepository.cs:111-121`). Customs and HR facts writers take no lock and land no worklist row (`CustomaryDayEndpoints.cs:36`; `EmployeeHrFactsEndpoints.cs:35-38`). HR facts are dated today or earlier (`:136`) and never before the open row (`:209-214`).

**Calendar** — three holiday lists, all with Grundlovsdag (`DanishPublicHolidays.cs:41-51`; the table `init.sql:362-405`, read only at `ApprovalEndpoints.cs:2507`; the demo's `DanishHolidays.cs:55-69`, no 24 December). March 2026: 22 weekdays, no holiday → 162.80 h. April 2026: 22 weekdays, minus 2, 3 and 6 April → **19 × 7.4 = 140.60 h**.

**PIN-1 and the demo**
- Two worlds, seeds 47 (December 2025) and 45 (June 2026), six employee-months, one of them AC (`demo_styx1_0023`, today a `MERARBEJDE` line).
- Local profiles: one per organisation × agreement × OK version, each with a 37 h cap (`tools/StatsTid.DemoSeed/Generation/ConfigStageSeed.cs:25`, `:32-41`). Customs: 5 June and 24 December paid whole days given to all, the Friday after Ascension a closure day (`:51-75`). Everyone on the flex scheme (`:77-79`).
- The absence picker draws a day and skips weekends only (`DemoGenerator.cs:656-668`, the draw `:661`). The work builder skips the demo's holidays and absence days, RNG-free (`AllocatedMonthBuilder.cs:86`, `:89-91`). **World 47's `0016` holds a vacation on 25 or 26 December 2025** (Fable W8, re-derived): 137.9 h fits 19 day shapes only (80a + 74b + 65c = 1379 has no solution for 17, 18, 20 or 21 days), and December 2025 has 21 expected workdays against three vacation days.
- The loader saves a month in one transaction (`tools/StatsTid.DemoSeed/Loading/DemoLoader.cs:612-632`), so one refused absence fails the month, and the harness fails its rule (e) (`DemoWorldPayRun.cs:98-101`). The seed test counts APPROVED months only (`DemoPinSeedSelectionTests.cs:29-45`).

---

## Proposed Approach

### Size, and the safety valve
The heaviest sprint since S145: ~60 production files over the Rule Engine, SharedKernel, Payroll, Backend, Infrastructure, `init.sql`, the demo tool, the Orchestrator service and ~12 frontend files, plus 70+ test files. The **deferred-branch pattern** (ADR-043) is the valve: what does not land keeps its scope and named interim limits for the next sprint.

**Two rules for every cut (Fable W12).** (1) A cut setting is **refused by its validator**, so no recorded month can hold a value nothing reads. (2) Any remainder that could change the arithmetic of a month S150 can record ships under a new marker, **named now: `monthly-norm-v2`**.

| Cut order (first cut first) | If cut: what is refused, the interim | Marker |
|---|---|---|
| 1. The manager's cap exception (HRP-029) | no writer exists, so no month holds one; HRP-029 stays "designed" | none |
| 2. The 1:1 cash action | `flex_above_cap_action` stays `FORFEIT`-only (`init.sql:928`) | none |
| 3. `ON_REQUEST` customs | the customs writer refuses `paid_mode = 'ON_REQUEST'` (today the CHECK accepts it, `:995`); book `LEAVE_WITH_PAY` | none |
| 4. The office-hours credit basis | the profile validator refuses `OFFICE_HOURS` (`:942`); § 7 nr. 2 for every class, as D2 allows | none; a later build that changes a recordable month is `monthly-norm-v2` |
| 5. F1's peripheral retirements (Do 7, Q7 (b), `PRIOR_MONTH_REOPENED`, the `QUAL-209` block) | the dormant checks stay, named (they cannot fire without context days) | none (no arithmetic) |

**Never cut:** W0 (the screen fix included); the calendar split; the monthly core; flex by default; forfeiture and "no flex cap configured"; the leaver; the off-scheme ledger record and the scheme exit; whole-day `GIVEN_TO_ALL` customs and closure days shown; `SUPPLEMENT_CALC` empty; the markers; the re-pin and widening.

### Waves
Agent labels follow `docs/AGENTS.md`; each task's files are declared in the plan (`docs/AGENTS.md:44-70`). Docker is unavailable locally: every Docker fact, PIN-1 included, is judged in CI.

| Wave | What lands, in plain words | Roles | Marker | Checkpoint · PIN-1 |
|---|---|---|---|---|
| **W0** | QUAL-284 on the weekly core: one day-level allocation shared by engine, pay line, quota and screen; quota use re-derived from the day's state; the settled-year repair (O-1) | rule-engine (engine + `SharedKernel`), payroll-integration (absence route), backend-infrastructure (quota side, the served credit, the reversal step), ux (`computeDayDiffs`), test-qa | `weekly-timeline-v4` | GATE, **CI-W0** · **byte-identical (gate)** |
| **W1** | Inputs plumbing, no arithmetic: eighteen settings, customs and membership frozen; their writers join the lock and the worklist; HR facts dated forward, voidable; customs voidable | data-model, backend-infrastructure, payroll-integration, ux, test-qa | none | GATE, **CI-W1** · **byte-identical (gate)** |
| **W2a** | The calendar split first; month-norm and planned-hours functions; **the demo generator's draw-free changes**, gated by the draw fingerprint | rule-engine, backend-infrastructure (send check), data-model, a task scoped to `tools/StatsTid.DemoSeed`, test-qa | — | GATE (fingerprint) |
| **W2b** | The monthly core; per-day flex membership | rule-engine, test-qa | `monthly-norm-v1` | — |
| **W2c** | Payroll: caps live, forfeiture, the leaver and the scheme exit, off-scheme ledger records, the record's new columns and CHECK; central caps dropped | payroll-integration, data-model, backend-infrastructure (resolver, editors), test-qa | — | — |
| **W2d** | Backend and screens: one month norm (QUAL-226), Skema's planned hours and bound, customs in Skema and the send check | backend-infrastructure, ux, test-qa | — | **CI-W2** · moves; diff recorded |
| **W2e** (cuttable) | The cap exception (HRP-029), inside the recheck; `ON_REQUEST` | backend-infrastructure, payroll-integration, ux, test-qa (security-reviewed) | — | CI-W2 or CI-W3 |
| **W3** | F1 retired; the Orchestrator's weekly pipeline retired; week-based settings retired | payroll-integration, backend-infrastructure, a task scoped to `src/Orchestrator`, ux, test-qa | — | **CI-W3** |
| **W4** | PIN-1 re-pinned at 47 and 45, six months hand-derived first; widened by a hand-built fixture | test-qa, the DemoSeed task | — | **CI-W4** → K |
| **W5** | Records and docs | Orchestrator | — | C-2, Step 7a |

### W0 — QUAL-284 (marker `weekly-timeline-v4`)

**P-1. One day-level allocation (Codex B1 = Fable W2; Fable W1; RQ-a, -c, -e, -f).** *In plain words:* each day has a budget (its planned hours minus the hours worked), and the function hands it out to the day's absences in a fixed order; whatever does not fit is clipped, never silently. A pure SharedKernel function (rule-engine's scope), `DayAllocation.Allocate(planned, worked, customCredit, rows)` → each row's allocated hours (and the custom's credited hours):
1. **Budget:** room = max(0, planned − round(worked, 2)). Worked is rounded to the send gate's 2 dp (`AllocationBalance.cs:86`), so the engine's entry hours and the save's max(entries, intervals) give the same allocation for every month payroll sees (RQ-c).
2. **The custom first** (RQ-f; from W2, 0 before): credited = min(the custom's hours, room). It nets off worked hours (D-12.P5, `ADR-043:486`).
3. **Non-quota credit types** (sick, child's sick days, parental leave, leave with pay), then **quota types** (vacation, care day, senior day, special holiday): quota last, so a shrunken day spends the least quota (provisional default). Within each class, `AbsenceClassification`'s declaration order (`AbsenceClassification.cs:84-138`). A stored-hours row gets min(stored, room).
4. **Full-day-only types** (RQ-e (a)) get all remaining room, use 1.0 when > 0. The set is a SharedKernel constant, `CARE_DAY` and `SENIOR_DAY`, the CHECK's two (`init.sql:1840-1841`); the engine cannot read the dated `full_day_only` flag, so a flag an admin sets on another type keeps stored-hours behaviour in both lanes (registered under RQ-e's QUAL row; report).
5. **Norm-reducing rows** (unpaid leave, Fable W1) come last: min(stored, room) after every credit, i.e. at most max(0, planned − worked − credited).
6. **Tie-break:** within one type, stored hours descending, then the Backend's event id. The engine needs no id: a type's total allocation does not depend on order inside the type, so both lanes agree per type, and the Backend's per-row figures are stable.
7. **Rounding:** planned is `DayNorm`'s 2 dp (provisional item 6); the Skema bound and the divisor read the same figure.

The **quota-type set** moves to SharedKernel beside `AbsenceTypes`; a Backend unit test asserts it equals `EntitlementMapping`'s non-null keys, and one that the full-day-only constant equals `FullDayOnlyGuard`'s set. **One table of cases is asserted from both lanes** (engine credit and pay line; Backend use).

**P-2. The engine and the pay line call it (RQ-a (a)).** The credit loop groups each day's rows and credits the allocation; the reduction is bounded the same way. The absence route receives the segment's config and entries, as the supplement route does (`PeriodCalculationService.cs:4760-4764`), so `ABSENCE_CALC` carries each row's allocated hours (a row allocated 0 emits no line). A segment is one config run, so the route's config is the day's.

**P-3. A clip is never silent, and the screen agrees with payroll (Fable N5, proved).** The engine's `FlexEvaluationResponse` gains `ClippedAbsences` (date, type, stored, credited), omitted when empty; payroll's calculation response and manifest carry it (G2 unchanged when empty). **The screen fix lands in W0, where the credit changes:** the Skema month read serves each day's allocated absence hours from the shared function (backend-infrastructure), and `computeDayDiffs` (`useSkema.ts:1167-1190`) uses the served figure instead of adding stored cells (ux), so the grid's difference and the balance page's "Denne måned" (`useBalanceSummary.ts:96-98`) follow payroll by construction. A clipped row shows its credited hours beside its stored hours. `ScreenParityTests` gains an over-bound absence day (screen = payroll); the frontend tests gain an over-bound case beside the "full-absence day → 0,0" pins (`SkemaGrid.tsx:376-378`). On every demo day the served figure equals the stored one, so no screen value moves.

**P-4. Quota use is derived from the day's state (RQ-b (a), widened).** *In plain words:* a row's use is "its allocated hours ÷ the day's planned hours", recomputed whenever anything that feeds the day changes; HR is told whenever a settled holiday year blocks it.
- **Use** = 0 when the allocation is 0 and a profile covers the day (a stored vacation on a day that becomes a holiday or a whole paid custom uses nothing, Codex W3); 1.0 for a full-day-only row allocated > 0; else round(allocated ÷ planned, 4). **No covering profile:** the row is left as recorded, as today (`EmployeeProfileEndpoints.cs:2136-2156`); the zero-divisor skip at `:2169-2170` goes.
- **Skema saves** re-derive use for **every date they touch**, work-only saves and clears included (the adjudicator's case: vacation 3.7 h with 3.7 h worked, 35 h published → 0.4714; the work is cleared → credit 3.7 h, use 0.5286). Rows the save does not re-post get their new use through `EntitlementBalanceRevalued`. A re-derived increase on a touched day enters the save's quota check (the save is the booking path); dated-writer revaluations stay ungated (ADR-032 D4).
- **The dated-writer census** (from the lock census):

| Writer | Changes a day's allocation? | S150 |
|---|---|---|
| User edit, org or agreement (`AdminEndpoints.cs:1858`) | yes: the organisation picks the local profile (norm override), the agreement the central config | re-derive the written interval (W0) |
| Agreement code (`AdminEndpoints.cs:2975`) | yes: the central config | re-derive (W0) |
| Agreement-config publish (`AgreementConfigEndpoints.cs:517`) | yes: the weekly norm | re-derive everyone it reaches from its date (W0) |
| Local profile (`ConfigEndpoints.cs:305`) | yes: norm override; from W2 office hours and the credit basis | re-derive (W0; widened W2) |
| Profile PUT (`EmployeeProfileEndpoints.cs:464`) | yes: fraction, position | existing revaluation through the allocation (W0) |
| Position overrides ×4 (`PositionOverrideEndpoints.cs:156`, `:349`, `:492`, `:640`) | yes: weekly norm by position | re-derive (W0) |
| Profile close (`EmployeeProfileEndpoints.cs:1534`) | no: the days after a close have no profile, which leaves rows as recorded | excluded |
| Start / end date (`EmploymentDateEndpoints.cs:214`, `:581`) | no: the strand guard refuses a change that would orphan registered data (ADR-040 D3); in-window days keep their profile | excluded |
| Settlement reversal (`SettlementReversalService.cs:176`) | no (an end date, as above) | excluded as a writer; it carries the settled-year repair's re-derivation step (O-1, below) |
| Customs writer (joins the lock in W1) | yes from W2: the custom is the first claimant | re-derive the scope's employees on the custom's dates (S1-9) |
| HR facts writer (joins the lock in W1) | no: membership decides whether a day enters flex, not its allocation | excluded |
| Cap exception writer (W2e) | no | excluded |

- **Settled holiday years (Codex W4; Orchestrator ruling O-1).** A use change that lands in a settled holiday year is skipped and reported as in S138 (`WriteForSkippedSettledYearsAsync`): a settled year's use is never silently rewritten, and the SETTLED_YEAR worklist row now carries, per type and year, the **stored and the would-be use**. **The repair is HR's existing settlement reversal** (`SettlementReversalService`, ADR-033 D4/D5), which **gains one step: before the year can be settled again, it re-derives that year's quota use with the shared day-level function.** Built in W0's backend task. An exported month needs no repair: its pay was right; only the quota was stale.
- **Lock order:** the pay-inputs lock, then each affected employee's lock in ordinal id order, then the writer's existing order. Skema saves never take the pay-inputs lock, so no cycle forms, and a publish waits for, or is waited on by, any open save of the same person (closes Fable W3's race).
- **Event and audit:** `EntitlementBalanceRevalued` gains a non-positional `TriggerKind` (a stored event without one reads `PROFILE_CHANGE`, DEP-003); the id field carries the triggering event's id (a Skema save's correlation id). One audit row per group, as today. G1 is re-captured in that task.
- **Census test:** a static test lists every `PayInputsLock.AcquireExclusiveAsync` call site and fails unless each is in this table with "re-derive" or a reason.
- **Fan-out:** a publish takes one advisory lock per affected employee; PostgreSQL's lock table (`max_locks_per_transaction`) bounds that. Fine for the demo; a performance-register row for production.

**P-5. Marker** `weekly-timeline-v4`: the arithmetic changes for a day over its budget, so a v3 manifest is refused on replay by name.

**PIN-1 stays byte-identical across W0, verified, not assumed.** Every demo absence is 7.4 h on a day with no generated work (`AllocatedMonthBuilder.cs:89-91`), at full time and the 37 h central norm, and on the weekly core a holiday is worth 7.4 h: room = stored on every demo absence, the clip list is empty, the served credit equals the stored hours, and the golden holds export lines only. G2–G5 unchanged; G1 moves only by `TriggerKind`.

### W1 — inputs plumbing (no arithmetic; PIN-1 a gate)
- **P-6. The eighteen settings become nullable `AgreementRuleConfig` members** (`OfficeHours` as one weekday → window list); null is an omitted key, so an older manifest reads "not set" and is refused by its marker. Overlaid from the local profile only (`ConfigResolutionService.cs:202-282`); they ride the freeze and the recheck.
- **P-7. Flex membership freezes on the piece** (ADR-043 amends ADR-016 D10, `ADR-043:7`): `OnFlexScheme` (`bool?`); a change date is a planner boundary; null reads as on the scheme. The settlement piece also freezes the membership of the day after the period, so a month knows when its last day is the last day on the scheme (O-2; see "The off-scheme ledger"). The regime is not frozen (first reader stage 2).
- **P-8. Customs freeze per config run as a per-day list** (kind, part, time or hours, mode, id, version); the recheck covers it by construction (`PeriodCalculationService.cs:1945`).
- **P-9. Both writers join the lock and the worklist** (ROADMAP:342): pay-inputs lock first; triggers `CUSTOMARY_DAY_CHANGE` and `HR_FACTS_CHANGE` (membership changes only); EXPORTED_MONTH rows for each exported month reached, an off-change's reach starting the day before its date (so an exported M−1 that must hold the exit is listed, O-2); the trigger CHECK widened; both rows added to `PayInputsLockCensusTests`.
- **P-10. HR facts can be dated forward** (QUAL-BF-009's first half). "Never before the open row" stays, a named interim.
- **P-11. A custom can be voided** (ROADMAP:341): `VOIDED` for a row not yet started; the overlap guard ignores voided rows.
- **P-12. Customs precedence:** agreement-scoped before "all agreements", then a single date before a recurring date. No tie remains: the overlap key admits one in-force row per organisation, scope and form for a day, whatever its kind (`CustomaryDayRepository.cs:111-121`).
- **P-13. Payroll's read-only contract** grows by `customary_days` and `employee_hr_facts` (reads only).
- **P-14. HR facts get a void or replace for a row not yet started (Fable W6)**, under the pay-inputs lock and with worklist rows: a mistyped future date is undone, not locked in. **ROADMAP:342 item (3)**: a save never silently supersedes a later row; with a scheduled row present, a save dated before it is refused, naming the row to void or replace first. A per-period regime history is stage 2's (the regime's first reader), named.

### W2 — the model move (marker `monthly-norm-v1`)
- **S1-1, first (W2a).** `DanishCalendar` in SharedKernel, keyed by date: the closed list of ten norm-lowering holidays (Store Bededag before 2024), the timed supplement windows (Grundlovsdag from 12:00, 24 December from 14:00), nothing else. `SupplementRule`, the send check (`ApprovalEndpoints.cs:2507`) and the demo list read it; the table is dropped at reseed. Pins: June 2026 = **162.80 h**; June 2025 = 148.00 h, closing **+6.00 h** in stage 1 (the ADR's 0.00 is stage 2's).
- **The generator's draw-free changes (W2a; Fable W8, W9).** Before the bound changes in W2d: the demo list delegates to `DanishCalendar`; the work builder (RNG-free) skips whole paid `GIVEN_TO_ALL` customs; an absence the picker lands on a holiday or a whole paid custom moves, **without a draw**, to the next free working day of the month. Skipping inside the picker's loop is forbidden (it draws, `DemoGenerator.cs:661`). **Draw fingerprint:** the manifest minus absence dates, work time and allocations, captured at W1's head and byte-identical from W2a on, for seeds 47 and 45.
- **S1-2. One month-norm function** (SharedKernel): Σ over the month's non-holiday weekdays of `DayNorm.ForWeekday(W_d, f_d)`, each day under its own piece (QUAL-226). Payroll and both screens call it; `ScreenParityTests` widens to a month with a holiday and a mid-month fraction change. **RQ-d (a):** `AC_RESEARCH` and `AC_TEACHING` settle flex on this function as AC does (provisional item 4 extended, an expert question added beside it); the annual norm stays for the norm report. Already true of today's flex (`WeeklyTimelineCore.cs:315-322`). *Told, not asked.*
- **S1-3. Flex by default.** One settlement per month; `OVERTIME_CALC` stays a row id with no lines (the three-row contract, stage 2's slot); `MERARBEJDE`, `OVERTIME_50`, `OVERTIME_100` stop. **OK24 → OK26** is pinned as March and April 2026, two consecutive chained months (Codex W5 = Fable W4).
- **S1-5. The planned-hours figure** extends P-1: 0 on a holiday; under `OFFICE_HOURS`, the weekday's window; else § 7 nr. 2. The engine, the Skema bound (QUAL-BF-001 retires) and the divisor read it; the month norm keeps the norm share (D2). **The bound covers unpaid leave too** (Fable W1): all absence hours on a day ≤ max(0, planned − worked − custom credit). RQ-f (a) follows: paid absence on a holiday or a whole paid custom is refused, like a weekend.
- **S1-6. Flex membership, per day (RQ-i; owner Q1 = A).** An off-scheme day's hours, credits and norm do not enter flex; its pay line and quota use are unchanged. The balance is settled like a leaver's on the last day on the scheme, and a month wholly off the scheme writes a 0 → 0 ledger record (see "The off-scheme ledger").
- **S1-7. Caps (R-6, RQ-j).** The plus cap is `FlexPlusCapHours` from the local profile only. **Dropped, not nulled:** `agreement_configs.max_flex_balance` and the position override's cap (`init.sql:1507`, `:1709`, `:1748` and seeds), `AgreementRuleConfig.MaxFlexBalance`, their entity, response, validator, repository and editor members, and the compiled values; the local legacy column, its overlay and editor field. **`role_config_overrides.max_flex_balance` retires** with its three events' member, by TASK-14816's precedent (types and registrations kept; stored payloads still deserialise; `RoleConfigOverrideRetiredMemberTests` extended; G1 re-captured). `flex_carryover_max`: already retired (S148). ADR-043 D6 gets an "as built" note; *told, not asked*. Order: settle → cap test → exit action. Above the plus cap: forfeit; no cap: "no flex cap configured"; minus cap: a breach recorded and shown to the leader (provisional item 11); daily credit cap: worked hours count at most up to it per day, the excess recorded (AU's "13 h credited per working day", `docs/references/agreement-cells-reverification-research.md:214`; the per-day reading stays provisional). The automatic `FLEX_PAYOUT` retires; the 1:1 cash action joins the vocabulary and emits `FLEX_PAYOUT` only when configured. **A cap set or lowered after balances exist applies to the whole balance from its effective date** (dated settings make forward-dating the notice): a provisional default with an expert question; *told, not asked*.
- **The record (Fable W5).** `payroll_export_records` gains separate homes: `flex_cap_state` (`NO_CAP_CONFIGURED` / `WITHIN_CAP` / `FORFEITED` / `PAID_1_1` / `EXCEPTION` / `OFF_SCHEME`) with `flex_cap_removed_hours`; `flex_exit_kind` (`LEAVER` / `LEFT_SCHEME`) with `flex_exit_balance`, the signed balance the exit removed (positive forfeited; negative recorded, never deducted); `flex_minus_cap_breach_hours`; `flex_daily_cap_excess_hours` (per-day detail on the flex result). The CHECK `payroll_export_records_balances_paired` widens in **both** places (`init.sql:4889-4893`, `:5410-5417`): all null on a raw record; on a ledger record the state is set, removed hours > 0 exactly for `FORFEITED` / `PAID_1_1`, **an exit implies closing 0**, and `OFF_SCHEME` without an exit implies closing = opening. Provenance values are unchanged.
- **S1-8. The leaver.** The frozen `SettlementCutoff` marks the leaving month; the exit runs last: positive forfeited, negative recorded and shown to HR, never deducted (provisional item 8); `flex_exit_kind = LEAVER`, **closing 0**, so a next-month rehire that chains (case 4a) opens at 0 and no deficit follows it (Fable N6). HRP-027's flex half is built.
- **S1-9. Customs.** A whole-day `GIVEN_TO_ALL` custom is credited from the frozen list, shown in Skema as the day's row, and counts as covered at the send check; a part day is the window after the clock time, or the stated hours × fraction. **Working on a paid customary day (expert item 15 open):** the named interim is that the custom covers only the unworked part of the day, so working on it earns no more than an ordinary day; ordered work on it is stage 2's. **RQ-g (a), both directions:** the custom editor refuses `FROM_TIME` where a scope profile has no window for the day (every weekday for a recurring custom); the local-profile writer refuses removing a window an in-force `FROM_TIME` custom needs. The calculation still refuses such a month by name as a backstop; repair: set the window or void the custom (both land worklist rows), then recalculate. **RQ-h (a):** a closure day earns nothing, is shown, and the coverage gate (`ApprovalEndpoints.cs:2584-2600`) accepts it empty, the norm counting (flex covers it). `ON_REQUEST` (W2e): a credit-class type offered only on such a date. The customs writer re-derives quota use for its scope (P-4).
- **S1-10.** `SupplementRule.Evaluate` returns no lines; it stays in the evaluated set.
- **RQ-e's interim (registered).** Other types, sick days included, stay at stored hours: after a backdated *raise* a stored 7.4 h day on an 8.0 h day is credited 7.4 h. Repair: re-save in Skema; an exported month has none. A new QUAL row, with the full-day-only flag on other types.

### The off-scheme ledger (RQ-i's mechanism; owner Q1 = A; Orchestrator ruling O-2)
*In plain words:* leaving the flex scheme is treated like leaving the job, as far as flex goes. On the last day on the scheme the balance is settled: hours above zero are forfeited and shown, a deficit is recorded and shown to HR but never deducted. Every month after that, while the person stays off, is still a month in the flex chain: it gets a normal flex record that says "off the scheme" and holds 0. Rejoining starts from that 0.
- **The exit (owner Q1 = A, 2026-12-01).** On the last day on the scheme the exit runs after settlement and the cap test: `flex_exit_kind = LEFT_SCHEME`, the signed balance in `flex_exit_balance` (positive forfeited, recorded, visible; negative recorded and shown to HR, never deducted), **closing 0**. Labelled provisional beside expert item 16. The HR-facts editor shows the balance and a warning before an off-change is saved; HR can date the change forward so the hours can be used first (P-10).
- **Where the exit sits (O-2):** in the month that holds the last day on the scheme, as a leaver's sits in the leaving month. When the change starts on the 1st of month M, the exit is in **M−1's record**, and M is `OFF_SCHEME` 0 → 0. M−1 knows its last day is the last on the scheme from the frozen membership of the day after the period (P-7).
  - **Forward-dated change:** M−1's normal calculation writes the exit.
  - **Backdated change reaching an already exported M−1:** the `HR_FACTS_CHANGE` trigger lists M−1 on the worklist (P-9), and M−1's correction writes the exit; M is then named stale by the walk if it was recorded, and its recalculation opens at 0.
- **The off months.** A month with an employed day, wholly off the scheme, writes a ledger record: opening by the usual link (case 4a `CHAINED` from the exit's 0, or 1/2/4c), closing = opening = 0, delta 0, no cap test, `flex_cap_state = OFF_SCHEME`. Case 4a chains over it with **no new link case**, and the walk treats it as any ledger record, so a correction of an earlier month names it and its recalculation repairs the chain.
- **Rejoining** opens at 0: case 4a chains the off month's 0. A month that changes inside it settles the on-scheme days only, runs the cap test, then, when it holds the last day on the scheme, the exit.
- Someone off the scheme from their first month: case 2 (`LEDGER_START`, 0), recorded `OFF_SCHEME` 0 → 0.

### W2e — the cap exception (cuttable; Fable W7)
A dated record for one person and month, decided by someone with approval authority over that person, never on the decider's own balance (403; ADR-043 D3 (b)). **Frozen on every piece of the month**, so the recheck's piece comparison (`PeriodCalculationService.cs:1944`) covers it with no new comparison code; its writer takes the pay-inputs lock first, lands worklist rows (`FLEX_CAP_EXCEPTION_CHANGE`) and joins `PayInputsLockCensusTests`. The record's state is `EXCEPTION`.

### W3 — F1 and the weekly leftovers retire
As r1: `WeeklyContext` deleted; context days, `HoursReadStart` (the read starts the day before the period, keeping the night-shift reason), the mid-week refusal, the prior-month approval (**HRP-024 retires; the ledger's months-in-order refusals stay**), the export's `FOR SHARE` recheck (Do 7); Q7 (b) (`RetroactiveCorrectionService.cs:674`); `PRIOR_MONTH_REOPENED` (**HRP-001b retires**), the `QUAL-209` block, `NextMonthReachOfReopen` (`HrBackdateWorklistRepository.cs:590-596`), and **`SettlingMondayAfter` (`:571-572`): the exported-month reach returns to the interval's own end** (`:1190-1192`, `hi = bound`), since no later month settles a corrected day once weeks stop crossing months (Fable N4). The Orchestrator's `WeeklyCalculationPipeline` retires (no pay path; compiled config, QUAL-262); its Smoke fact becomes "the task type is refused". `NormPeriodWeeks`, AC's 4-week position overrides, the thresholds and their columns and editor fields retire; the Monday rule for the central `HasOvertime`, `HasMerarbejde`, `NormModel` (QUAL-BF-007).

### W4 — PIN-1: re-pin and widen
- **Re-pin at 47 and 45.** `DemoPinSeedSelectionTests` and the draw fingerprint hold. **All six employee-months, the AC one included, are derived by hand from the manifest** (norm, worked, credits, closing) **and logged in the sprint log before capture**, by an agent other than the core's implementer (Fable W10; FAIL-006). The committed demo seed and DemoSeed goldens are re-captured.
- **Widening by a hand-built fixture** through the real hosts: an HK full-timer over two months, the first above the 37 h cap (forfeiture), the second `CHAINED` with a sick day; **a leaver above a cap** (forfeit at the cap, then the exit, closing 0); **a leaver with no cap** (`NO_CAP_CONFIGURED`, exit `LEAVER` with its balance); an institution with no cap; the QUAL-284 month. Expected values written by hand in the test and its golden.

### Frontend (ux)
`ProfileEditor.tsx` (legacy "Maks. flexsaldo" gone; caps shown unset; refusing a window removal a `FROM_TIME` custom needs); `AgreementConfigEditor.tsx` and `PositionOverrideManagement.tsx` (cap, thresholds, norm period gone); `SkemaPage.tsx`, `SkemaGrid.tsx`, `ManagerSkemaGrid.tsx` (holidays with 0 norm, customs as the day's row, closure days marked, a clipped row's credited hours). **In W0, `computeDayDiffs` (`useSkema.ts:1167-1190`) uses the served per-day credited hours instead of adding stored cells, so the grid's difference and "Denne måned" follow payroll (P-3; the N5 trace).** `BalanceSummary.tsx` (forfeited at the cap, the exit, the minus-cap breach, the daily excess; "Ingen flexgrænse"); `TeamOversigt.tsx` (month norm from the shared function; minus-cap breach; it already reads the recorded closing); `HrFactsSection.tsx` (future dates, void or replace; the balance and a warning before an off-scheme change is saved); `CustomaryDaysEditor.tsx` (void; `FROM_TIME` needs a window); `WorklistList.tsx` (three new triggers; `PRIOR_MONTH_REOPENED` retires; the SETTLED_YEAR row's stored and would-be use); HR's leaver list; `api-types.ts` regenerated.

### Docs owed (Orchestrator only)
ADR-043: stage-1 notes (D1, D2, D6 "as built" incl. the dropped central caps and `flex_carryover_max` retired in S148, D9, D12); provisional items 4 (extended), 6, 7, 8, 11, 15 (the custom interim), 16, and new defaults: the allocation order, a new cap on the whole balance, the daily-cap reading; expert questions for RQ-d and the new cap. ADR-032 (use derived from the day's state at every writer; D4 extended); ADR-033 (the reversal's re-derivation step, O-1); ADR-016 D10 (both markers; membership on the piece, customs on the run, the exception on the piece; the read contract); ADR-017 D1; ADR-024; QUAL rows (QUAL-284 widened to unpaid leave and the profile route, its sick-day sentence corrected; the RQ-e row; closures as below); QUAL-BF-001, -007, -009; HRP-001b and -024 retired, -026 read by pay, -027 built, -029 built or carried, -028 deferred (Q2), a new HRP row for the scheme exit's negative balance shown to HR (Q1 = A); provisional item 16's note (Q1 = A); the performance register (publish fan-out); QUALITY; ARCHITECTURE; FRONTEND; `danish-agreements.md`; `db-schema.md` regenerated; ROADMAP:341-345 resolved; `SYSTEM_TARGET.md:234` flagged. **The sprint log records as "told, not asked": RQ-j, RQ-d and the new-cap default**, and the owner's answers Q1 = A and Q2 = defer (2026-12-01).

---

## Explicitly out of scope
- Stage 2 and 3: decided hours, +50 %, the +25 % supplement and § 14, the overtime account, AC claims; the regime's pay effect; D11's typed time; a per-period regime history.
- **QUAL-225, the HR-entered opening flex balance (HRP-028): deferred by the owner (Q2, 2026-12-01).** Named interim: "the ledger opens at 0; an earlier balance has no way in yet". Its place is the HR back-office lane (E3).
- Settlement periods other than `MONTH`; suspension of flex in peak periods; per-group caps.
- The `WeeklyNormHours` Monday rule and the profile's weekly-norm override (expert item 18).
- Repository-level dependency hygiene (OR-F7).

## Requirement questions — as ruled (cycle 1)
| | Ruling | Where r2 answers it |
|---|---|---|
| RQ-a | both lanes, day level | P-1, P-2, P-3 |
| RQ-b | (a) widened: use derived from the day's state | P-4 |
| RQ-c | engine entry hours; no interval read | P-1 step 1; AC W0 |
| RQ-d | (a), provisional, told | S1-2 |
| RQ-e | (a) for full-day-only; (b) registered for the rest | P-1 step 4; S1-9's RQ-e interim |
| RQ-f | (a), refused at the save; custom first claimant | P-1 step 2; S1-5; S1-9 |
| RQ-g | (a), both directions | S1-9 |
| RQ-h | (a) | S1-9 |
| RQ-i | mechanism ruled; owner Q1 = A; placement O-2 | S1-6; "The off-scheme ledger" |
| RQ-j | drop the columns, told | S1-7 |

## Owner answers (2026-12-01) and Orchestrator rulings

**Q1 = A, "Settle like a leaver".** When HR takes someone off the flex scheme, the balance is settled on the last day on the scheme: a positive balance is forfeited (recorded, visible), a negative one is recorded and shown to HR, never deducted; off-scheme months record 0; rejoining opens at 0; the HR-facts editor shows the balance and a warning before an off-change is saved. *What was given up:* hours can be lost through an administrative change (HR can date the change forward so they can be used first); a parked, restorable balance (B) and an HR settling step (C) were offered and not chosen. Provisional beside expert item 16. Built in S1-6 and "The off-scheme ledger".

**Q2 = defer.** QUAL-225 is out of S150 (see "Explicitly out of scope").

**O-1 (the settled-year repair):** skipped and reported as in S138, with stored and would-be figures; HR's settlement reversal gains a re-derivation step before re-settling; built in W0 (P-4).

**O-2 (where a scheme exit sits):** in the month that holds the last day on the scheme; a change from the 1st of M exits in M−1; forward-dated in M−1's normal calculation, backdated through the `HR_FACTS_CHANGE` worklist and M−1's correction ("The off-scheme ledger").

---

## Assumptions
1. Reseed, don't migrate: dropped columns and tables leave at reseed; no manifest or balance is migrated.
2. Payroll calculates approved months only, so every calculated month passed the send gate.
3. Holiday dates before 2024 apply Store Bededag; nothing predates 2024 except fixtures that say so.
4. The daily credit cap: worked hours count toward flex at most up to it per day (the AU template's "13 h credited per working day"); the per-day reading is provisional and labelled.
5. `HasOvertime`, `HasMerarbejde` and the `ANNUAL_ACTIVITY` model stay; stage 2 decides them.
6. Forfeiture and a custom's credit are records and flex credits, not export lines; no new wage type in stage 1.
7. S145 Q2 = A's per-day rounding stands (provisional item 6).
8. A regime-only HR-facts edit moves nothing until stage 2.

## Acceptance Criteria
**W0 — QUAL-284**
- [ ] *Docker:* the register's example (HK, June 2026, 22 × 7.4 h, 35 h published from 1 June) closes **+0.00 h**, not +8.8 h, for vacation, sick and **unpaid leave** (`ABSENCE_CALC` 7.0 h a day in each).
- [ ] *Unit, both lanes, one table:* 3.7 h vacation + 3.7 h special holiday on a 3.7 h day → vacation 3.7 h / 1.0, special holiday 0 h / 0 and no line (Codex B1); sick 3.7 + vacation 3.7 on a 7.0 h day → sick 3.7, vacation 3.3 h / 0.4714 (Fable W2); unpaid leave bounded after credits; a full-day-only row after a raise (37 → 40 h: credited 8.0 h, use 1.0).
- [ ] *Docker:* **the half day:** a stored 3.7 h vacation keeps 3.7 h; after the 35 h publish its use goes 0.5000 → **0.5286**, or **0.4714** with 3.7 h worked; full days stay 1.0.
- [ ] *Docker:* **the cleared work:** from 0.4714, clearing the work raises the credit to 3.7 h and the use to **0.5286**, through `EntitlementBalanceRevalued` naming the save.
- [ ] *Docker:* **zero use:** a stored vacation on a day that becomes fully credited is allocated 0 and uses 0; a row on a day with no profile is untouched.
- [ ] *Docker:* **the settled year, end to end (O-1):** a backdated publish reaching a settled holiday year leaves its use unchanged and raises a SETTLED_YEAR row with the stored and would-be use; HR's settlement reversal then re-derives that year's use to the would-be figure before the year can be settled again.
- [ ] *Unit + vitest:* **the screen agrees with payroll (Fable N5):** `ScreenParityTests` gains an over-bound absence day (the served credit = the engine's credit); the frontend tests gain an over-bound case beside the "full-absence day → 0,0" pins (`SkemaGrid.tsx:376-378`): on the register's example each day shows 0,0 and the month and "Denne måned" show 0,00, not +8,80.
- [ ] *Docker:* each re-deriving writer in P-4 re-derives under the lock order; the static census test lists all 13 lock takers with a disposition; the event and audit row name the trigger.
- [ ] *Unit:* entries 3.33 h and intervals 3.3333 h on one day give the same allocation in both lanes and the same 4-dp use (RQ-c).
- [ ] *Unit:* the quota-type set equals `EntitlementMapping`'s; the full-day-only set equals `FullDayOnlyGuard`'s.
- [ ] *Unit:* marker `weekly-timeline-v4`; a v3 manifest refused by name.
- [ ] **PIN-1 2/2 byte-identical at CI-W0**; G2–G5 unchanged; G1 only `TriggerKind`, the diff logged.

**W1 — inputs**
- [ ] *Unit:* each new member round-trips; an old manifest reads "not set"; G4 re-captured with only the expected keys, diff logged.
- [ ] *Docker:* a custom edit and a membership edit each trip the recheck and list exported months with their trigger; both writers in `PayInputsLockCensusTests`.
- [ ] *Docker:* HR facts accept a future date; a not-yet-started HR-facts row and custom can each be voided; a save dated before a scheduled row is refused, naming it.
- [ ] **PIN-1 2/2 byte-identical at CI-W1.**

**W2 — the model**
- [ ] *Unit:* June 2026 = 162.80 h; June 2025 = 148.00 h closing +6.00 h.
- [ ] *Docker:* **March and April 2026** as consecutive chained months, the institution's OK24 profile capped and its OK26 profile not: March forfeits and records `FORFEITED`; April opens `CHAINED` at March's closing and records "no flex cap configured"; April's norm **140.60 h**, derived by hand (Easter in the month).
- [ ] *Unit:* `ScreenParityTests` over a month with a holiday and a mid-month fraction change.
- [ ] *Unit:* no `OVERTIME_*` / `MERARBEJDE` line from any input; `SUPPLEMENT_CALC` empty; three timeline rows.
- [ ] *Unit + Docker:* forfeiture above a cap; "no flex cap configured"; minus-cap breach recorded, not deducted; daily-cap excess recorded; 1:1 cash only when configured; the CHECK refuses an exit with a non-zero closing.
- [ ] *Docker:* **on → off → on** over three months (off from the 1st of the middle month), then a correction of the off month: every month calculates; the exit of a positive balance is forfeited and recorded (`LEFT_SCHEME`, its balance, closing 0) in the month before; the off month records `OFF_SCHEME` 0 → 0; the rejoin opens `CHAINED` at 0; the correction leaves all three consistent. A negative balance at the exit is recorded and shown to HR, not deducted. **Someone off from their first month** records `LEDGER_START` 0 → 0.
- [ ] *Docker (O-2):* **forward-dated** off-change from the 1st of M: M−1's normal calculation writes the exit. **Backdated** off-change reaching an exported M−1: the `HR_FACTS_CHANGE` trigger lists M−1, and M−1's correction writes the exit.
- [ ] *Docker:* **a leaver** records exit `LEAVER`, its signed balance and **closing 0**; a next-month rehire opens at 0.
- [ ] *Docker:* **replay after live edits:** record a month, change the live customs, membership and office hours, and a same-marker replay reproduces it (Codex N6).
- [ ] *Unit + Docker:* customs whole and part, the custom first, worked hours on a custom (the interim), closure day empty and accepted; RQ-f's refusals; RQ-g refused in both directions, and the backstop names the month.
- [ ] *Docker:* the Skema bound and the divisor read the planned-hours figure; unpaid leave bounded; QUAL-BF-001's comment gone.
- [ ] *Unit:* the draw fingerprint byte-identical for 47 and 45 from W2a on.
- [ ] Marker `monthly-norm-v1`; a v4 manifest refused by name.
- [ ] *Docker (W2e, if built):* revoking an exception between calculation and recording trips the recheck; the writer is in the lock census; a decider's own balance → 403.

**W3 — retirements**
- [ ] A case-insensitive `git grep -i -E` over `src/`, `frontend/src`, `docker/`, `tools/`, `tests/` for `max_?flex_?balance`, `overtime_?threshold`, `norm_?period_?weeks`, `WeeklyContext`, `PriorMonthNotApproved`, `agreement-change-mid-week`, `PRIOR_MONTH_REOPENED|PriorMonthReopened`, `SettlingMondayAfter` finds nothing outside a **named allow-list**: retired-member deserialisation tests (`RoleConfigOverrideRetiredMemberTests.cs` and the new ones), the legacy-schema migration tests, and `init.sql`'s drop statements and migration notes, each with its reason.
- [ ] *Docker:* a month opening mid-week with M−1 not approved calculates; a not-recorded M−1 is still refused.
- [ ] The weekly pipeline's task type is refused (Smoke).

**W4 — PIN-1**
- [ ] The six hand derivations in the log before capture; PIN-1 2/2 on new goldens equal to them.
- [ ] The widened fixture green against hand-written values, including the leaver above a cap and the leaver with no cap.
- [ ] `DemoPinSeedSelectionTests` green; `CommittedDemoSeedTests` and the DemoSeed goldens re-captured.

**Suites, build and records**
- [ ] Unit, DemoSeed, Regression (Docker facts from CI trx by name), Smoke, vitest, e2e green; each count difference from S149 (Unit 1864 · DemoSeed 180 · Regression 3009 · Smoke 10 · vitest 1409 · e2e 7) explained; 0 errors; CA2100 ≤ 114.
- [ ] Register rows: QUAL-284 closed (widened, sentence corrected); QUAL-216, -219, -222, -226 closed; QUAL-189, -217, -218, -220 closed for stage 1's half; QUAL-227's calendar half; QUAL-209/210/212/213 obsolete; QUAL-262 narrowed; the RQ-e row; QUAL-BF-001, -007 retired, -009 narrowed; every named interim in the log.
- [ ] The Ponytail trial's keep-or-revert decision at S150's close (`docs/WORKFLOW.md:286-295`; `ROADMAP.md:875-899`).
- [ ] Every open `(unproven)` NOTE that names an invariant becomes a QUAL or SEC row; the "told, not asked" records; the model-routing register's S150 row.

## Risks & Conflicts
**Invariant risks**
- *Domain correctness — no unchanged control after W1.* *Guard:* two byte-identical checkpoints; six hand derivations; the fixture; the OK-transition chain.
- *Domain correctness — engine and Backend drifting.* *Guard:* one allocation function, one table of cases from both lanes, set-equality tests, the rounding pin.
- *Domain correctness — a stale quota.* *Guard:* the writer census and its static test; Skema saves re-derive every touched date; settled years reported with a repair route.
- *Auditability — persisted shapes change on purpose* (G1, G2, G4; the marker twice). *Guard:* re-captured only in the task that changes the shape; diffs logged.
- *Integration isolation.* Payroll newly reads two Backend tables, read-only; ADR note.
- *Security.* The cap exception decides one person's money (four-eyes, 403, security-reviewed); four more writers take the global lock. SEC-060 persists.

**Technical risks**
- A publish takes one lock per affected employee (lock-table bound; the performance-register row).
- Retiring F1 touches the worklist and corrections; QUAL-209-class tests invert.
- The scheme exit's one-day look-ahead (O-2) is new frozen surface and widens an off-change's worklist reach by a day.
- The reversal's re-derivation step (O-1) must reach the dated planned hours from `SettlementReversalService` (Infrastructure), while today's day-norm calculator is a Backend service; the plan places the reads accordingly.

**Process risks**
- Size: Regression ~2 h per CI checkpoint, five checkpoints; worktrees pruned after each wave.

## Readiness: READY
The owner answered Q1 (A) and Q2 (defer) on 2026-12-01; the Orchestrator ruled O-1 and O-2; N5 is proved and its fix placed in W0. Nothing blocks.

> **To go deeper, consider:** quota use is now a stored figure kept true by re-deriving it at every writer, a census that every future writer must join. ADR-032 D2 chose a stored figure so that replay is deterministic, but the shared function is just as deterministic. Should a later sprint let the balance page derive use at read time from the day's state, retiring the stored figure and the census with it, and what would the audit trail then show when a backdated change silently alters a past vacation day's cost?

---

## r1 → r2 changes
- Instr. 1 (day-level allocation; unpaid; custom first; order, tie-break, where shown) → P-1, P-2, P-3.
- Instr. 2 (use from the day's state; census, Skema saves, zero rule, settled years, lock order, event, census test) → P-4.
- Instr. 3 (S1-6, the record, S1-8; closing 0; CHECK; the carried value) → S1-6, S1-7 "The record", S1-8, "The off-scheme ledger" (now A only).
- Instr. 4 (RQ-c, -d, -e, -g, -h, -j; RQ-e QUAL row, RQ-d expert question, new-cap default) → P-1, S1-2, S1-5, S1-7, S1-9, Docs owed.
- Instr. 5 (acceptance criteria) → Acceptance Criteria, W0–W4.
- Instr. 6 (generator to W2a; HR-facts void in W1; exception in the recheck) → Waves, S1-1, P-14, W2e.
- Instr. 7 (cut order, two rules, 1:1 cash) → "Size, and the safety valve".
- Instr. 8 (`role_config_overrides`, `flex_carryover_max`, `SettlingMondayAfter`) → S1-7, Facts, W3.
- Instr. 9 (citations not opened) → Facts; report § "Citations confirmed".
- Instr. 10 ("told, not asked") → Docs owed; Records criterion.
- Instr. 11 (readiness) → Readiness.
- Codex B1 = Fable W2 → P-1, P-2; W0 criterion 2.
- Codex B2 = Fable B1 → "The off-scheme ledger"; S1-7 CHECK; W2 on-off-on criterion.
- Codex W3 → P-4 "Use"; W0 zero-use criterion.
- Codex W4 → P-4 "Settled holiday years"; W0 settled-year criterion.
- Codex W5 = Fable W4, Fable W3's criterion → S1-3; W0 half-day and W2 March–April criteria.
- Codex N6 → W2 replay criterion.
- Fable W1 → P-1 step 5, P-2, S1-5; W0 criterion 1; QUAL-284 widened.
- Fable W3 → P-4 census table, lock order, event, census test, fan-out.
- Fable W5, N6 → S1-7 "The record", S1-8; W2 leaver criterion; W4 fixture.
- Fable W6 → P-14.
- Fable W7 → W2e.
- Fable W8 → Waves (W2a), S1-1's generator paragraph.
- Fable W9 → the draw fingerprint (S1-1; W2 criterion).
- Fable W10 → W4 re-pin.
- Fable W11 → W3 grep criterion; RQ-j.
- Fable W12 → the cut table's two rules; `monthly-norm-v2`.
- Fable N1 → Q1 (owner: A). Fable N2 (d) → declined by the adjudicator; not built.
- Fable N3 → S1-9's RQ-e interim (sick days at stored hours, registered).
- Fable N4 → W3 (`SettlingMondayAfter`, reach to the interval's end).
- Fable N5 (proved by trace) → Facts, P-3, Frontend, the W0 screen criterion; the fix lands in W0.
- Drafter's points 2, 3 → S1-7 (position-override cap dropped), W2e, cut item 2 (1:1 cash).
- Further rulings: P-12 (overlap-key citation) → W1 P-12; new cap on the whole balance → S1-7; assumption 4 → Assumptions 4 (source cited, reading provisional); `flex_carryover_max` → retired in S148, Facts and S1-7.
- **Final (2026-12-01).** Owner Q1 = A → S1-6, "The off-scheme ledger", HR-facts editor, W2 on → off → on criterion; options B (park and restore) and C (park, HR settles) were offered and not chosen, so their variants are removed. Owner Q2 = defer → "Explicitly out of scope" (lane E3), removed from the cut order and W2e. O-1 → P-4 "Settled holiday years", the W0 end-to-end criterion. O-2 → "Where the exit sits", P-7, P-9, the W2 forward-dated and backdated criteria. N5 → as above. Readiness → READY.

---
*Revision history.*
- r1 (2026-11-30, at `5b557e1e`): `planner` (Opus 5.5). Drafted from both S150 censuses, the S148 build input, ADR-043 and the brief.
- r2 (2026-11-30, at `5b557e1e`): `planner` (Opus 5.5). Absorbs cycle 1 (Codex BLOCKED 2 blockers; Fable BLOCKED 1/12/6) per the adjudication: the day-level allocation, use derived from the day's state, the off-scheme ledger record, the record's separate homes, the central caps dropped, the cut rules, the generator change to W2a; Q1 and Q2 open. Premise contradictions and verifications in `REFINEMENT-s150-stage1-r2-report.md`.
- r2 final (2026-12-01): owner Q1 = A, Q2 = defer; N5 proved; Orchestrator rulings O-1, O-2.

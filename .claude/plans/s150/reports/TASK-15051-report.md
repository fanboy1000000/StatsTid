TASK-15051-REPORT

**In plain words.** A customary day ("24 December off for everyone") now does three things it did not do before:
- When an administrator records, withdraws, reinstates or voids one, every employee it covers gets their vacation count recomputed on the days whose custom actually changes. A vacation day booked on 24 December stops costing a vacation day once 24 December is a paid day off for everyone, and HR's worklist names the months and settled years that change.
- A custom "off from 12:00" can no longer be saved where an office-hours window it needs is missing, and the window cannot be removed afterwards. Payroll would otherwise refuse that month.
- The monthly send no longer refuses two kinds of day that need no registration: an empty whole-day closure day, and a day that a paid day off given to everyone fills completely.

The commit is `cc602a52` on top of the earlier agent's `9a984ca9`. The build has 0 errors, and Unit 2533, DemoSeed 203 and Regression (non-Docker) 220 all pass at their baselines. Three Docker-only tests will turn red, each by design; they are listed for TASK-15051-T.

One thing needs your attention first. The plain gate command `dotnet build StatsTid.sln -m:2` now fails at package restore, on master too. A new advisory (NU1903, GHSA-jhxf-6qff-p2jg) flags Microsoft.Bcl.Cryptography 10.0.2, and warnings are treated as errors. My change touches no project or package file. I ran the gate with `-p:WarningsNotAsErrors=NU1903`.

## First action
- **This is a resumed run.** It replaces agent `a6401b388da1fc048`, which stopped on an API timeout. That agent's partial edits are commit `9a984ca9` on `worktree-agent-a6401b388da1fc048`, on master `3f166866`.
- **HEAD before:** `5b557e1e`. `git merge --ff-only master` moved it to `3f166866` (master at that moment, before the Orchestrator's `ad8e12e0`). `git merge --ff-only worktree-agent-a6401b388da1fc048` moved it to `9a984ca9`.
- **HEAD after the first action:** `9a984ca9`. I checked that `ad8e12e0` is not an ancestor, as the Orchestrator's correction asked. The diff base is `3f166866`. My commit `cc602a52` sits on `9a984ca9`, which is neither rewritten nor squashed.
- **The WIP edits I kept:**
  - the day filter on `RederiveIntervalAsync`;
  - `LocalAgreementProfileRepository.GetInForceFromAsync`;
  - the customs hand-off rewrite: the `covered` and `changesDay` parameters, three set-based reads, and the month selection done in memory;
  - the removal of `ReadExportedMonthSpanAsync` and its SQL. At `3f166866`, `git grep` across `src` and `tests` finds one caller, the customs hand-off (`HrBackdateWorklistRepository.cs:2196`). It is dead code after the rewrite; declared below.
  - four remark-only hunks outside the hand-off's methods. Each remark became false with this change, and no constant or code changed:
    - `WorklistTriggerKinds.CustomaryDayChange` (`:221-232`);
    - `WorklistRowOrder` "Why" (`:275-281`);
    - the `SelectExportedMonthsAsync` summary (`:1465-1466`);
    - the `GetCoveredEmployeesAsync(CustomaryDayReach)` summary (`:2306-2308`).
- **Reworked or reverted:** nothing. The WIP had not touched the customs routes, RQ-g, the send check or the gate; all of that is new in `cc602a52`.

## What changed (line numbers at `cc602a52`)
- **`src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs`**
  - The class remark (28-62) gives the lock order, the re-derivation and RQ-g.
  - The `OFFICE_HOURS_WINDOW_MISSING` constant (79-82).
  - The routes: create (115-117, 163-195), withdraw (215-216, 241-255, 289-294), reinstate (318-320, 348-362, 405-428), void (450-451, 478-492, 514-519).
  - The `ValidateCreate` remark (818-822).
  - New helpers (546-750): `Reach(NewCustomaryDay)`, `ToPrecedenceInput`, `LockCoveredEmployeesAsync` (with the F13 marker), `RequireUnchangedSinceRead`, `RederiveAndListAsync` (with the remaining-cost marker at 706) and `LacksOfficeHoursWindowAsync`.
  - The new `internal static class ClockTimeCustomWindows` (1001-1156), one shared reading of RQ-g for both directions.
- **`src/Backend/StatsTid.Backend.Api/Endpoints/ConfigEndpoints.cs`**
  - The `CustomaryDayRepository` parameter (136-137).
  - The lock-order remark (274-277).
  - Step (0a), the refusal for direction 2 (312-337).
- **`src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs`**
  - The two send adapters inject `CustomOfTheDay` and `DailyNormCalculator` in place of `CustomaryDayRepository` (305-310, 331; 1806-1809, 1858).
  - `WithoutCustomCoveredDaysAsync` replaces `WithoutGivenToAllDaysOffAsync` and the copied `ToPrecedenceInput` (2217-2300).
  - `SendCommandServices` (2333-2337).
  - The (5d) remark (2600-2604) and step 4b (2692-2699).
- **`src/Backend/StatsTid.Backend.Api/Services/QuotaUseDeriver.cs`** (WIP): the summary (333-335) and the optional `dayFilter`, documented at 369-371, declared at 387-388 and applied at 397-399.
- **`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs`** (WIP, reviewed): the remarks listed above; three private SQL constants (1201-1235); the hand-off (2148-2303); `CustomaryDayThreatensSettledYearAsync` with the day decision (2362-2384); `ExportedMonthsSelectedBy` and `MonthStart` (2386-2398); the set-based reads (2626-2688).
- **`src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileRepository.cs`** (WIP): `GetInForceFromAsync` (128-159).

## The re-derivation as built
**Lock order, the same in all four writes:**
1. The pay-inputs lock, EXCLUSIVE, as the first statement (the four sites are unchanged, so the census still counts four).
2. `CustomaryDayRepository.GetByOrgAsync(conn, tx)` reads the organisation's customs once, with no lock.
3. `GetCoveredEmployeesAsync(conn, tx, reach)`.
4. `EmployeeConsumptionLock.AcquireManyAsync` takes every covered employee's lock in one statement.
5. The organisation row, `FOR NO KEY UPDATE`.
6. For withdraw, reinstate and void: the custom's row, `FOR UPDATE`.
7. The checks, including RQ-g for create and reinstate.
8. The row write, then `RecordAsync`: the customs audit row, the `CustomaryDayChanged` outbox event and the ADR-026 audit-projection row.
9. Per covered employee: the users row, `RederiveIntervalAsync`, then `WriteForSkippedSettledYearsAsync`.
10. `WriteForCustomaryDayChangeAsync`, then commit.

This order has no inversion against Block C. Every other writer that takes the pay-inputs lock takes it first, and the Skema save takes only its own employee lock.

**How each write knows its set before the row lock.**
- A create builds its reach from the request.
- A withdraw, reinstate or void picks the custom's row by id out of step 2's read; that is TASK-15050's `(conn, tx)` overload. The reach is withdraw `[validTo, open)`, reinstate `[validFrom, open)` and void `[ValidFrom, ValidTo)`, as before.
- The row lock's read must equal that read. Otherwise `RequireUnchangedSinceRead` throws, the write answers 500 and rolls back. This cannot happen while every customs writer takes the pay-inputs lock first.
- If the row is missing, the write locks no employee and answers 404 under its row lock, exactly as before.

**Which days (W2d-6, W2d-15).** One `RederiveIntervalAsync` runs per covered employee, over the hull of that employee's matching stretches. The new `dayFilter` is asked only about days that hold a quota row, so an open recurring reach is never enumerated. A day passes when all three of these hold:
- it is a day of the reach inside the employee's stretch;
- the employee is employed on it (the `users` start and end dates, end inclusive);
- `CustomaryDayPrecedence.Select` picks the written custom for the agreement the employee has that day. It chooses among the organisation's customs in the state in which the written custom is in force: after the write for create and reinstate, before it for withdraw and void.

The agreement is the custom's own when it names one. For a custom that names none, it matters only against an agreement-scoped custom of the organisation. For each agreement that such a custom names, one `GetCoveredEmployeesAsync(reach with { AgreementCode = B })` call reads who has that agreement on the reach. The same function decides the worklist listing, so the bookings rewritten and the periods listed are one set.

I confirmed that the coverage set contains every employee whose dated profile names the custom's organisation. Both come from the same `user_organisations` rows (`EmploymentProfileResolver` documents this; the predicate is `effective_from <= d < effective_to`), narrowed by `user_agreement_codes` for a scoped custom, with no `is_active` filter. No STOP was needed.

**How the derivation reads the custom just written.** `ConsumptionCalculator.DeriveUseAsync` → `CustomReader(conn, tx)` → `CustomaryDayRepository.GetByOrgAsync(conn, tx, …)` runs after the write, on the same transaction. I checked this locally on the larger case below: after the create, 3,208 bookings on 29 Dec 2025 were stored with `feriedage` 0. After the withdraw (from 1 January 2026), the 29 Dec 2026 bookings were back at 1.0.

## QUAL-289
One write can add up to two triggers to a settled year's row:
- the skip-path report, with stored and would-be figures, when the re-derivation withheld that year's counted use;
- the date-path prediction, with no figures, when a changed day threatens the settlement.

They are appended in that order and never merged. In the larger case, VACATION 2025 carried 2 triggers from the one create for each of the 3,208 employees concerned.

## R-5a-85 and R-5a-94
- **R-5a-85 is closed by the lock order.** The customs write takes every covered employee's lock (step 4) before any row lock and before any worklist insert. The on-behalf Skema save takes the same lock first (`SkemaEndpoints.cs:2736`) and only then the drift guard's `users FOR UPDATE` (`:2773` onward). The customs write therefore waits holding only the pay-inputs lock, which the save never takes, so the two take turns.
- **R-5a-94 is not reached.** The period reopen (`ApprovalEndpoints.cs:2182`, `WriteForPriorMonthReopenedAsync`) still inserts worklist rows under no lock. Three writers hold `users FOR UPDATE`: the users PUT (`AdminEndpoints.cs:1877-1878`, which takes the pay-inputs and `employee-` locks first), the on-behalf Skema save and the HR-facts writer. The customs writer is not a member of that class: the users PUT and the HR-facts writer serialise with it on the pay-inputs lock, and the on-behalf save on the `employee-` lock. TASK-15071 removes the reopen hook. The drift-guard cure (SEC-062) stays with the owner. No cure built.

## F14
**Reads before** (at the base, the hand-off alone, per covered employee): one export-span read, one settlements read, and when settlements exist one subject read and one reset-month read per type, plus one exported-month selection read per reached day in the examined span. Upserts come on top.

**Reads after:**
- The hand-off: 2 statements for the whole write (all exports, all active settlements), one subject read covering every employee with a settlement, one reset-month read per (agreement, OK version, type), and per listed period its upsert, event and audit row, plus the shared tail's one subject read per employee with exported months. R-5a-80's bounds are unchanged: `[WeekStart(earliest export), FirstDayOfNextMonth(latest export))`, applied per employee to the records in memory.
- The whole transaction adds the coverage read, the lock statement, 2 reads per covered employee (the users row and the absence rows), and about 30 statements per re-derived booking day. That last part is F12's per-day class: the profile, three configuration layers, the customs, the agreement and entitlement reads, and the apply writes.

**How I measured.**
- A throwaway PostgreSQL 16 cluster on port 55651: `init.sql`, then `99-demo-seed.sql`, then the Backend's boot seeders.
- The Backend was booted in process by a throwaway `WebApplicationFactory` harness outside the repository.
- Time is the wall clock per HTTP write. The pre-transaction scope check is about 30 ms; a refused write took 32-78 ms end to end.
- Statement counts: the server log with `log_min_duration_statement=0` (demo world), and `pg_stat_statements` reset before each write (larger case; this also counts the background outbox publisher, which runs outside the lock).
- The outbox backlog was marked published before each timed run. The cluster was then stopped and deleted.

**Results:**

| World | Write | Wall time | Statements |
|---|---|---|---|
| Demo world: STYX1, 1,925 covered employees, no bookings, exports or settlements on the days | recurring 30 Dec from 2016, create | 1,464 ms | 3,861 per write in the lock span: users row ×1,925, absence rows ×1,925, 11 others |
| Demo world | withdraw / reinstate / void | 1,299 / 1,197 / 1,007 ms | as above |
| Demo world | single-date closure | 983 ms | as above |
| Demo world | `FROM_TIME` refusal | 32 ms | — |
| Larger case "STYX1 × 3,251" (see note) | create | 59,801 ms | 196,866 (6,459 booking-days re-derived) |
| Larger case | withdraw | 26,016 ms | 128,570 |
| Larger case | reinstate / void / closure | about 2.4 s each | about 11,300 each |
| Larger case | `FROM_TIME` refusal | 58 ms | — |

The demo world's hand-off made 1 exports read, 1 settlements read and no subject read.

*Note on the larger case:* every profiled demo user was moved into STYX1, each with 12 exported months (December 2025 to November 2026), a settled VACATION 2025 with boundary 31 August 2026, and a 7.4 h vacation on Monday 29 December 2025 and Tuesday 29 December 2026. The custom measured is a recurring 29 December from 2016.

**Disposition:** `shortcut(F14)` stays retired at the hand-off (the WIP removed it). The remaining cost of the whole transaction is now a `shortcut(pending)` at `CustomaryDayEndpoints.cs:706`.

## QUAL-BF-013 (ruling W2d-6)
Upgraded. Both halves are built: the precedence half in the in-force state, with the employee's agreement that day, and the employment half from the `users` dates. When a day cannot be decided it is listed:
- an employee with no agreement row covering the day is judged among the customs for every agreement, so the day is listed if the written custom wins there;
- the users row always exists, because a missing one makes the write fail loudly.

The lock set stays the full coverage set. The marker is retired, as the WIP had already removed it. Locally, the 43 bookings left untouched in the larger case all lie outside their employee's employment window, and none of those employees was listed.

## RQ-g (ruling W2d-7)
**Scope as built.**
- The profiles are the organisation's, for the custom's agreement, or for every agreement that has a profile in force on or after the custom's start (`GetInForceFromAsync`).
- Days checked: a single date only when it is a working day, on its own weekday. For a recurring custom, every occurrence from the start, all five weekdays.
- For each day and each agreement in scope, the profile in force at that day's OK version must exist (no profile counts as no window) and must have the window on the weekday(s) checked.
- A window is one `CustomaryDayHours` can price from: both times set, on whole minutes, the end after the start. Both kinds of custom are checked.
- The recurring enumeration stops after the first occurrence that is past every profile boundary and in the last OK version, because every later occurrence is judged the same way.

**Direction 1 (create, reinstate).** The check runs under the pay-inputs lock, after the organisation lock (and, for reinstate, after the existing row-state refusals), before the overlap guard. The answer is a 400, as observed in the harness:
`{"error":"Customary day validation failed","fields":[{"field":"PartFromTime","code":"OFFICE_HOURS_WINDOW_MISSING","nearestValid":null}]}`

**Direction 2 (profile PUT).** The check is step (0a), after the pay-inputs lock and before the `employee-` locks and the profile row. An ACTIVE `FROM_TIME` custom of the organisation (this agreement or all) that has a day on or after the profile's start, at the profile's OK version, needs that day's weekday for a single date, or all five weekdays for a recurring custom. The 400 is:
`{"error":"Profile validation failed","fields":[{"field":"OfficeHoursFriStart","code":"REQUIRED_BY_CUSTOMARY_DAY","nearestValid":null}, …]}`
with one entry per missing weekday, naming its start field. Neither body carries a date.

## RQ-h, W2d-8, W2d-16 and C-1: the send check
The custom of the day comes from `CustomOfTheDay.OnPool().SelectAsync` (payroll's keys, voided rows skipped), with one customs read per organisation. A day is covered when the custom that counts is one of these:
- `CLOSURE_DAY` with `WHOLE_DAY`;
- `PAID_DAY_OFF`, `GIVEN_TO_ALL`, `WHOLE_DAY`, as before, with no configuration read;
- `PAID_DAY_OFF`, `GIVEN_TO_ALL` with `HOURS` or `FROM_TIME`, when `PlannedHoursOn(day, config, fraction) > 0` and `CustomOfTheDay.ValueOn(...).Hours >= planned`.

A part-day closure, a part day that leaves room, `ON_REQUEST`, and unknown hours all stay uncovered. Unknown hours come from `ValueOn`'s own catch, so there is never a 500.

The planned hours are reached by one pooled configuration resolution per part-day paid custom day, using the profile the step already holds (`DailyNormCalculator.ResolveConfigForProfileAsync`); no other day reads a configuration. The copy of the custom's keys in this file is gone.

`shortcut(QUAL-BF-017)` is restated to the remaining limit, a sent month whose custom changes afterwards (2282-2285). The race it named is closed now that the customs write takes the employee's lock.

## R-D53 trip-wire
Both RQ-g directions are built: **yes**.

## Censuses (true counts)
1. **The two lock calls, `PayInputsLock.Acquire` and `EmployeeConsumptionLock.Acquire`:** 42 hits at base, 44 at HEAD.
   - Exclusive sites stay at **21** and shared at **3**; the four customs sites are unchanged, in the same file.
   - `employee-` call sites go from 13 to **14**: one helper call (`CustomaryDayEndpoints.cs:594`) serves the four routes.
   - Added: that call and one doc reference (`:35`), both mine.
   - Unchanged documentation mentions: `EmployeeConsumptionLock.cs:43`, `PayrollExportRecordRepository.cs:32` and `:172`, `PeriodCalculationService.cs:1134` and `:2328`.
2. **The four hand-off and re-derivation methods:** 52 hits at base, 59 at HEAD.
   - Mine: `CustomaryDayEndpoints.cs` grows from 5 to 11 (6 doc references, 5 calls: the lock set, the agreement carriers, the re-derive, the skip path, the hand-off). `HrBackdateWorklistRepository.cs` grows from 18 to 19 (remarks; the hand-off no longer calls the coverage method itself). `QuotaUseDeriver.cs` stays at 3.
   - Unchanged callers: Admin 7, AgreementConfig 4, Config 4, EmployeeProfile 5, PositionOverride 4, Skema 1, SettlementReversalQuotaUse 1.
3. **`FROM_TIME` and the office-hours fields** (`src/Backend` and `src/Infrastructure`): 110 at base, 129 at HEAD.
   - Mine: CustomaryDayEndpoints 4 → 20 (`ClockTimeCustomWindows`), ConfigEndpoints 50 → 51 (the (0a) remark), ApprovalEndpoints 0 → 2 (the doc).
   - Unchanged readers: ConfigResponses 10 (DTO), CustomaryDayResponses 3, CustomOfTheDay 3, ProfileAlignmentValidator 5, ConfigResolutionService 5 (the window mapping), LocalAgreementProfileRepository 30 (mapping and SQL).
4. **`CLOSURE_DAY` and `PAID_DAY_OFF`:** 20 at base, 21 at HEAD.
   - Mine: ApprovalEndpoints 2 → 3 (the three case patterns).
   - Unchanged: CustomaryDayResponses 3, CustomaryDayEndpoints 3, CustomOfTheDay 3, PeriodCalculationService 2, EvaluateTimelineRequest 2, AbsenceRule 3, PlanInputs 2.
5. **Tests that can move:** 64 files match, not "about 28", because the `profile/` alternative matches widely. The three reds are below. All others stay green:
   - the customs worklist and void facts: no bookings and no employment windows, so the date path is unchanged, the written custom wins and there is no skip trigger;
   - validation facts: refused before the transaction, as before;
   - SQL-seeded customs: not through the writer;
   - send facts: part days that leave room, `ON_REQUEST` and voided customs;
   - the static lock census: its row text is unchanged, so it still passes.

## The failing tests, for TASK-15051-T (all Docker, so CI-pending; argued from the code, not run)
1. **`Config/CustomaryDaysTests.CreateWithdrawReinstate_EachAudited`.** It creates a recurring `FROM_TIME` custom in STY01. The Regression world has no local profile for STY01 (`init.sql` seeds none), so the create now answers 400 `OFFICE_HOURS_WINDOW_MISSING` (no profile counts as no window, W2d-7 precision 1). Cause: RQ-g direction 1, as ruled.
2. **`Payroll/ClockTimeCustomRefusalTests.FromTimeCustom_OnAFridayWithNoOfficeHours_RefusesTheMonth_422_NothingWritten`.** Its setup posts a Friday `FROM_TIME` custom through the writer while the profile has no Friday window, and `FlexRecordingWorld.AddCustomAsync` asserts 201. Cause: RQ-g direction 1. The payroll backstop is still to be pinned, but the custom must now be seeded by SQL. The Saturday fact stays green: a non-working day is not checked.
3. **`Approval/SendCheckCalendarTests.December24_ClosureDay_NotCovered`.** A whole-day closure now covers the day, so the send answers 200. Cause: RQ-h and W2d-8, as ruled.

The census row in `PayInputsLockCensusTests.cs:1230-1231` stays green on its old text and is TASK-15051-T's to change.

## Measured
- F14, as above.
- Warnings at a full rebuild: 166, which is the 145 baseline plus 21 NU1903. Nothing new comes from the code: CA2100 114, xUnit 29, CS0618 1, CS0108 1.

## Brief contradictions
- **W2d-5 lists `ReadExportedMonthSpanAsync` as a helper another writer calls.** At `3f166866` its only caller was the customs hand-off (`HrBackdateWorklistRepository.cs:2196`), so it is removed as dead.
- **"The `employee-` takers grow by your four routes".** The four routes share one call site (`CustomaryDayEndpoints.cs:594`), so the census grows by 1 line, not 4.
- **Contract 1's order puts the event after the re-derivation.** The event and its audit rows are enqueued before it, because the re-derivation's `EntitlementBalanceRevalued` names that event as its trigger. That is the local-profile writer's order (`ConfigEndpoints.cs:381-445`). Everything is in one transaction, so the order does not change what commits.
- **Census 5: "about 28 files".** The true count is 64.
- **Line citations moved with the TASK-15050 merge** (R-D67). Only these changed meaning:
  - `ApprovalEndpoints.cs:2213-2283` is now 2217-2300, a different function;
  - `HrBackdateWorklistRepository.cs:2119-2131`, `:2155-2161` and `:2229-2230` are rewritten.

## Declared deviations
1. **`ReadExportedMonthSpanAsync` and its SQL removed** (W2d-5 calls it shared; it was dead).
2. **Remark-only edits outside the hand-off's methods** in `HrBackdateWorklistRepository.cs`: lines 221-232, 275-281, 1465-1466 and 2306-2308. Each became false with this change. No constant, SQL or code outside the grant changed.
3. **The event is enqueued before the re-derivation**, as in contradiction 3.
4. **`ApprovalEndpoints.cs` outside the coverage step:** the two adapters' injected services and `SendCommandServices`. They are needed to reach `CustomOfTheDay` and the day's configuration; no route, response or authorisation changed.
5. **Where the RQ-g refusals sit.** The create and reinstate refusal comes after the organisation lock and the `employee-` locks, so a refused write holds the covered employees' locks until its rollback; this keeps "checks decided under the locks" and the 403-before-400 order. The profile PUT refusal comes before every other lock, and also refuses a save that would be a no-op (the 400 names the missing window).
6. **The reading of W2d-7:**
   - a recurring custom needs a profile in force on every occurrence, weekend occurrences included, and all five windows;
   - "every agreement" means the agreements with a profile of the organisation in force on or after the start;
   - a window must also be on whole minutes with the end after the start (`CustomaryDayHours`' own rule);
   - direction 2 refuses any candidate that lacks a needed window, not only one that removes a predecessor's.
7. **The reading of W2d-6:** "employed" is the `users` start and end dates; "the agreement carried" for a custom naming none comes from the coverage method per competing agreement. No new file was needed.
8. **The send check keeps the whole-day paid day off covered without `ValueOn`** (C-1: "a whole-day custom stays covered"). Only part days go through `ValueOn` and `PlannedHoursOn`.
9. **The gate ran with `-p:WarningsNotAsErrors=NU1903`** (the environment advisory).

Points the dispatch ruling settled, as built: W2d-5 (the three grants, `CustomaryDayRepository` untouched), W2d-6 (upgraded), W2d-7, W2d-8 (whole-day closure only), W2d-15, W2d-16, C-1 and R-5a-94 (judged).

## Not built / not checked
- **No test file** (TASK-15051-T). Every Docker fact is CI-pending; nothing Docker-gated was run.
- **Direction 2 was not exercised at runtime.** The harness covered the four writes and direction 1.
- **The F14 "before" figures are analytical**; master was not built for timing.
- **OpenAPI not regenerated and the docs tools not run.** No contract change is expected: only services were injected, and the 400 bodies have the existing shape.
- **Not built, by choice:**
  - a set-based pre-read of the covered employees that hold a quota row (the remaining F14 cost; W2d-15 rules one call per employee);
  - a shared row-to-`CustomaryDay` mapping: `CustomOfTheDay`'s is private, so `CustomaryDayEndpoints` carries a copy and `ApprovalEndpoints`' copy is gone;
  - any cure for R-5a-94.
- **W2d-7's residual:** an employee whose agreement has no local profile in the organisation, under a custom that names no agreement, stays with payroll's refusal.

## Found, not fixed (outside my files: report, never edit)
- **NU1903** (GHSA-jhxf-6qff-p2jg) on `Microsoft.Bcl.Cryptography` 10.0.2: the plain build fails at restore on master too (`Directory.Build.props:22`, warnings as errors). It needs a package bump.
- **`src/SharedKernel/StatsTid.SharedKernel/Calendar/CustomaryDayHours.cs:33-37`:** "The customs editor … does not check a clock-time custom against the office-hours windows" is now false; both writers check, and this refusal stays as the backstop.
- **`frontend/src/hooks/useSkema.ts:1263-1267`:** the `customFillsDay` remark ("Today the send check counts only a whole-day custom … TASK-15051 aligns") is now false; the send agrees.
- **`docs/knowledge-base/decisions/ADR-043-overtime-flex-monthly-norm.md:495`** ("counts a whole paid given-to-all custom as covered since TASK-15023, never a closure day") and `:472`: now a whole-day closure and a filling paid custom count too.
- **The HRP register:** no row names the send check's coverage (grep found none).
- **`HrBackdateWorklistRepository.cs:1140-1142`** (class remark): "Only re-deriving callers (the profile correction …, and the Skema save) use the second path; an agreement-code correction re-derives nothing today". It has been stale since TASK-15004 and is outside my grant.

## Shortcuts taken
- **`CustomaryDayEndpoints.cs:706`, `shortcut(pending)`.** The re-derivation reads each covered employee's users row and absence rows one employee at a time, and makes about 30 statements per re-derived booking day, all under the exclusive pay-inputs lock. Measured 1.0-1.5 s for 1,925 employees, and 60 s for 3,251 employees with 6,502 booking days. Trigger: F12's upgrade plus a set-based read of the employees holding a quota row on the custom's days, or a lock span measured as a problem. Severity: Medium.
- **`CustomaryDayEndpoints.cs:592`, `shortcut(F13)`.** Added as W2d-15 instructs, worded as at `ConfigEndpoints.cs:315`.
- **`ApprovalEndpoints.cs:2282-2285`, `shortcut(QUAL-BF-017)`.** Restated to a sent month not re-checked when its custom changes.
- **Retired:** `shortcut(QUAL-BF-013)` (both halves built) and `shortcut(F14)` at the hand-off (now set-based; the remaining whole-write cost is the pending marker above).

## Gate results
| Step | Result |
|---|---|
| 1. Build | The plain `dotnet build StatsTid.sln -m:2` fails at restore with NU1903 (environment). With `--no-incremental -p:WarningsNotAsErrors=NU1903`: 0 errors, 166 warnings = 145 baseline + 21 NU1903, nothing new from the code. |
| 2. Unit / DemoSeed / Regression `Category!=Docker` | 2533/2533, 203/203, 220/220. The static lock census stays at 21 exclusive and 3 shared. |
| 3. GOLDEN-CHECK against `3f166866` | Prints nothing. |
| 4. `git diff --stat 3f166866 HEAD -- tests frontend docs docker tools` | Prints nothing. |
| 5. Censuses | Classified above. |

Commit `cc602a52` ("S150 TASK-15051: …", Co-Authored-By: Claude Opus 5.5). Not merged, not pushed.

## Progress log (written as the work went)
- [1] HEAD settled at 9a984ca9 (see First action).
- [2] Brief, R-D63/R-D67/C-1, the three TASK-15050 reports and the code read.
- [3] WIP review: kept as listed in First action.
- [4] Design decided (lock order, changesDay, RQ-g scope, send rule) as built above.
- [5] Code written in the three endpoint files.
- [6] First build: the plain command fails on NU1903 (environment); with the property, 0 errors, 167 warnings = 145 + 22 NU1903.
- [7] Local suites at baseline.
- [8] F14 measured (demo world and the larger case), outcome checked in SQL.
- [9] Remaining-limit marker written; cluster stopped and deleted.
- [10] Final full rebuild and suites; censuses; commit cc602a52; GOLDEN-CHECK and the step-4 diff print nothing.

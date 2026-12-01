# TASK-15003 report (backend-infrastructure; branch `worktree-agent-a4f876d9bd7f59e67`, tip `5954cdae`, two commits `fdf43df4`, `5954cdae` on `784d8a39`) — Orchestrator's faithful condensation; the full text is in the agent transcript

**In plain terms.** A vacation, særlige feriedage, care or senior day now counts against the year's quota by the hours its day actually allowed it, divided by the day's planned hours. That is the same `DayAllocation` the engine's flex credit and pay line use. The count is recomputed whenever something that feeds the day changes:
- a backdated norm;
- work typed or cleared;
- a second absence.

Before, it was frozen when the booking was saved. Every recomputation reads configuration on the writing transaction's own connection, never a figure kept from before the lock or read on another connection.

In a settled year (owner Q3 = A), each booking gets its true days while the counted `used` and the settlement stay frozen. The difference is set as the pending figure and reported on HR's worklist with the stored and would-be figures.

## What changed (files)
- **New `Services/QuotaUseDeriver.cs`:**
  - `QuotaUseRow` and `QuotaUseGroup`;
  - the pure `DeriveDay`, and `RecordedOrLegacy`;
  - `WorkTimeDayHours` and `TryParseTimeToSeconds`, moved here as the one implementation;
  - `RederiveIntervalAsync`, the profile helper's body generalised for dated writers;
  - `GroupAsync`, `IsSettledAsync`, `ApplyOpenYearAsync`, `ApplySettledYearAsync`, and `EmitRevaluedAsync` (event plus the ADR-026 audit row).
- **`ConsumptionCalculator.cs`:** transactional `FullDayHoursForProfileAsync`, `FullDayHoursAsync` and `ComputeAsync(conn, tx, …)`, plus `DeriveUseAsync(conn, tx, …)`.
- **`DailyNormCalculator.cs`:**
  - an optional `transactionalLookup` (falls back to `configLookup as IAgreementConfigTransactionalLookup`; with neither it throws, never reads the pool);
  - the transactional entry `ComputeNormForProfileAsync(conn, tx, profile, day, fallbackOrgId, ct)`;
  - a private `StretchResolver` delegate.
- **`EmployeeConsumptionLock.cs`:** `AcquireManyAsync`, one statement, de-duplicated and ordered by key.
- **`EntitlementBalanceRevaluedAuditMapper.cs`:** `triggerKind`, `withheldUsedDelta` and `pendingUsedDeltaAfter`; summary rewritten (R21).
- **The three configuration repositories:** one `(conn, tx)` `GetInForceAsync` overload each, the SQL shared through `InForceSql` and `ReadInForceAsync`.
- **`ConfigResolutionService.cs`:** the new `IAgreementConfigTransactionalLookup`, one layering body (`ResolveLayersAsync`), and the remark at `:80-82` rewritten (obligation 3).
- **`EntitlementBalanceRepository.cs`:**
  - `ReadBalance` maps `PendingUsedDelta`;
  - `ApplyFeriedageReplacementsAsync` is extracted;
  - `SetPendingUsedDeltaAsync` (absolute; a created row starts at `used` = 0 with the seed quota).
- **`HrBackdateWorklistRepository.cs`:**
  - `WorklistTriggerKinds.SkemaSave`;
  - `StoredWorklistTrigger` gains `StoredUse` and `WouldBeUse`;
  - `SelectBalanceFiguresSql`;
  - `CoveredEmployee` and `GetCoveredEmployeesAsync` (R22), which `WriteForConfigurationChangeAsync` now calls.
- **`BackdateWorklistResponses.cs`** gains `StoredUse` and `WouldBeUse`; **`BackdateWorklistEndpoints.cs`** maps them.
- **`Program.cs`:** two registrations, `IAgreementConfigTransactionalLookup` forwarded to the singleton, and `QuotaUseDeriver`.
- **`EmployeeProfileEndpoints.cs`:** handler parameters, call site and remarks changed; the helper is deleted, its body now `QuotaUseDeriver.RederiveIntervalAsync`.
- **`SkemaEndpoints.cs`:**
  - `GatedChange` and `WouldBeUsed`;
  - the pre-check gate and the would-be `used`;
  - the in-lock reads moved: the day bound `:2164-2171`, the child's-sick-day read `:2376-2382` and the authoritative read `:2745`;
  - step 2c, the touched days' derivation `:2928-3015`, with `NoteEvent` and `FirstEventOn`;
  - the posted rows' derived use;
  - the gate and the settled branch `:3340-3396`;
  - the remark at the old `:3241-3243` made true-now;
  - re-derived groups and worklist reports `:3466-3507`.

## Contracts (for TASK-15003-T and TASK-15004)
- **`QuotaUseDeriver.DeriveDay(decimal? fullDayHours, decimal worked, IReadOnlyList<QuotaUseRow> rows)` → `IReadOnlyList<decimal?>`.**
  - Planned = `RoundBasisTwoDp(fullDayHours)`. A null `fullDayHours` returns `RecordedUse`. A non-quota row gets null.
  - Allocation 0 gives 0; a full-day-only row allocated above 0 gives 1.0; otherwise `ToFeriedage(allocated, planned)`.
  - Rows are passed to `DayAllocation` in `EventId` order.
- **`ConsumptionCalculator.DeriveUseAsync(conn, tx, profile, date, fallbackOrgId, worked, rows, ct)`.**
- **`DailyNormCalculator.ComputeNormForProfileAsync(conn, tx, profile, day, fallbackOrgId, ct)`.**
- **`IAgreementConfigTransactionalLookup.ResolveAsync(conn, tx, orgId, agreementCode, okVersion, position, asOf, ct)`.**
- **`QuotaUseDeriver.RederiveIntervalAsync(conn, tx, employeeId, from, toExclusive, Func<EmploymentProfile, DateOnly, EmploymentProfile>? inHand, fallbackOrgId, liveAgreementCode, triggerKind, triggeringEventId, actor, auditCtx, ct)`.** It returns the settled groups, which the caller passes to `WriteForSkippedSettledYearsAsync`.
- **`HrBackdateWorklistRepository.GetCoveredEmployeesAsync(conn, tx, ConfigurationChange change, ct)`** → `IReadOnlyList<CoveredEmployee(EmployeeId, Intervals)>`, in ordinal id order.
- **`EmployeeConsumptionLock.AcquireManyAsync(conn, tx, IReadOnlyCollection<string> employeeIds, ct)`.**
- **`EntitlementBalanceRepository.SetPendingUsedDeltaAsync(conn, tx, employeeId, type, year, seedQuota, seedResetMonth, seedAbsenceTypes, ct)`** → `(Used, PendingBefore, PendingAfter)`. Also `ApplyFeriedageReplacementsAsync`.

## Obligations
- **3, the brief items.**
  - The remark at `ConfigResolutionService.cs:104-108` is rewritten (two ways to read; one layering body).
  - Program.cs has 2 registrations.
  - A non-Docker fact drives the entry: nothing null-guards `conn` or `tx`; build `DailyNormCalculator` with a fake implementing both lookups, then call `DeriveUseAsync(null!, null!, …)`.
  - For the cache fact, build the calculator with an `HttpContextAccessor` holding a `DefaultHttpContext`.
  - For M-46, swap `new RequestStretchSet()` for `RequestStretches()` in the transactional entry.
- **5, horizon or overloads: horizon = day.** No version-date overloads are needed and the entry makes no pool read by construction (R24). The cost is three layer reads per weekday, recorded as a shortcut.
- **6, the dated profile.** It is always read through `IEmploymentProfileResolver.GetByEmployeeIdAtAsync` after the lock, on its own connection, so it sees the committed state. It is then handed to the transactional entry (`FullDayHoursAsync(conn, tx)`, step 2c, `RederiveIntervalAsync`).
- **8, the in-lock reads moved.**
  - The authoritative derivation moved from `:2692` to `:2744-2747`.
  - The day bound moved from `:2116-2117` to `:2167-2171`.
  - The child's-sick-day read moved from `:2331-2332` to `:2376-2382`.
  - The touched-date re-derivation is new, at `:2928-3001`.
  - The in-lock gate makes no configuration read of its own, and the pre-lock advisory read is unchanged.
- **9, "touched".** A date is touched only when the transaction emits an event for it, which includes clears that retire a current row; a no-op clear touches nothing. `NoteEvent` records the first event per date in append order. `TriggeringProfileEventId` is `FirstEventOn(the group's changed-row dates)`.
- **The seam: fits, no STOP.** The user edit's in-hand delegate takes the day (commit `5954cdae`), because the organisation and agreement-code rows can end on different days. The new organisation is passed as `fallbackOrgId`. The agreement-code writer is `(p, _) => p with { AgreementCode = new }`.

## The settled-year event
- `UsedDelta` 0; `WithheldUsedDelta` = PendingAfter − PendingBefore; `PendingUsedDeltaAfter` = the column after the set.
- `Replacements`: the year's re-derived existing rows whose days changed; may be empty.
- `TriggerKind`: `SKEMA_SAVE` for the save, `PROFILE_CHANGE` for the profile route.
- No `EntitlementBalanceAdjusted` for that year.
- The worklist trigger is `SKEMA_SAVE`. It points at that year's Revalued event, dated from the group's first changed day, with `StoredUse` = `used` and `WouldBeUse` = `used` + pending.

**Catalog-row text for `EntitlementBalanceRevalued`** (the Orchestrator writes it):
- Scope `TENANT_TARGETED`; org = the employee's primary org; subject = `employeeId`; mapper dispatched endpoint-direct in the writer's transaction (the profile PUT and the Skema save).
- Payload keys: `employeeId`, `entitlementType`, `entitlementYear`, `usedDelta`, `affectedAbsenceCount`, `replacements`, `triggeringProfileEventId`.
- `triggerKind` is always present; events stored before S150 read `PROFILE_CHANGE`.
- `withheldUsedDelta` and `pendingUsedDeltaAfter` are present only for a settled-year rewrite.

## Lock orders: no inversion
- **Skema save:** `employee-` as the first statement, then in-lock reads, the clears and inserts, `entitlement_balances`, a settlement read and the worklist upsert. It never takes pay-inputs.
- **Profile PUT:** unchanged.
- **Before TASK-15004,** a publish can block a save but cannot deadlock with it.

## Censuses
All are classified; none falls in class (c).
- The feriedage and full-day calls go 37 → 57 hits.
- `GetInForceAsync` has 47 hits, all pool overloads in tests.
- `IAgreementConfigLookup`: the 9 test fakes are untouched.
- Emitters: `EntitlementBalanceAdjusted` is constructed only at `SkemaEndpoints.cs:3449`, for an open year. `EntitlementBalanceRevalued` is constructed only at `QuotaUseDeriver.cs:500`.
- `employee-` sites: 37, unchanged except `AcquireManyAsync`.

## Measured
- **Build:** 0 errors, 146 warnings (`--no-incremental`).
- **Suites:** Unit 1902/1902, DemoSeed 180/180, Regression `Category!=Docker` 185/185.
- **GOLDEN-CHECK:** empty.
- **The new SQL on a throwaway PostgreSQL 16:**
  - `AcquireManyAsync` takes 2 keys for 3 ids with a duplicate, and none for an empty set;
  - a created row starts at `used` 0 with the seed quota;
  - pending is set absolutely while `used` is untouched;
  - superseded and non-quota rows are excluded from the sum.

## Brief contradictions
- **The created-row rule.** YEAR_END counts the balance row (`VacationSettlementService.cs:1892`). SPECIAL_HOLIDAY (`:1019`) and TERMINATION with a cutoff (`:1924-1926`) count the sum of rows. The rule holds only because every booking path creates a balance row. Implemented as ruled (R17).
- **The in-lock gate** makes no configuration read of its own.
- **Cosmetic line references:** the helper spans `:2066-2301`; the lock precedent is `PayrollExportRecordRepository.cs:154-198`; the pre-check is `:1623-2018`.

## Declared deviations
1. **`EmployeeProfileEndpoints` edits outside `:2120-2252`.** The helper's body moved to `QuotaUseDeriver.RederiveIntervalAsync` so TASK-15004 can call it.
2. **`SkemaEndpoints` edits beyond the named ranges:**
   - two shared predicates;
   - handler parameters;
   - the parser moved;
   - posted absence event ids set before the write;
   - `NoteEvent` calls.
3. **The divisor is planned at 2 decimals (`RoundBasisTwoDp`) for every quota row** (REF:132 item 7). This changes academics' partial-day use in the 4th decimal; full days and weekly-hours norms are unchanged.
4. **Gate interpretation** (N-1 (a) with ADR-032's S148 note).
   - Guarded only when the request's net change is above 0 and a created or raised row's change is above 0.
   - The whole net change is judged; a give-back in the same save counts.
   - Re-derived rows of cells the save did not touch are applied ungated.
5. **Open-year replacements on the profile route** keep every row of a changed group. Settled-year and Skema sets carry only the changed rows.
6. **Work time inside a re-deriving transaction** is read on its own connection, with the shared current-days read. The `(conn, tx)` read would throw on test-seeded rows whose `outbox_id` has no outbox row.
7. **The `SKEMA_SAVE` worklist trigger.** Its `EventId` is the year's Revalued event and its `EffectiveFrom` is the group's first changed day. The tie-break uses `Guid.CompareTo` on event ids.
8. **The `DailyNormCalculator` fallback** to `configLookup as IAgreementConfigTransactionalLookup`.

## Not built / not checked
- **Owned by other tasks or the Orchestrator:**
  - the `SKEMA_SAVE` Danish label (TASK-15005);
  - OpenAPI REGEN (the Orchestrator);
  - the catalog row (the Orchestrator);
  - the dated writers' wiring (TASK-15004): `AcquireManyAsync` and `GetCoveredEmployeesAsync` have no caller yet.
- **Out of scope:** `BackdateWorklistRowCreated` does not carry the two figures; that is a SharedKernel change.
- **CI-pending, predicted reds that TASK-15003-T should re-pin** with `// S150 REF:148:`. Each relies on a full day becoming 2.0, or a skip being raised, after a fraction drop. Under the new rule a 7.4 h booking on a 3.7 h day counts 1.0, so use stays unchanged and no skip row is raised.
  - `Adr032RevaluationTests` `:115` and `:~196`.
  - `ProfileBackdatingEndpointTests`: `PUT_Backdate_RevaluesOnlyInsideTheWrittenInterval`, `…SkipsSettledSpecialHolidayYear_AndRaisesSettledYearWorklistRow` and `…WhoseRevaluationSkipsASettledGroup_RaisesASettledYearRow`.
  - `ScheduledProfileChangeEndpointTests`: `PUT_FutureDated_RevaluesFromItsEffectiveDate_…` and `…ReachingATerminationSettledYear_DoesRaiseASettledYearRow_ViaTheSkipPath`.
  - `RevaluationBalanceSeedTests.MissingRow_RevaluationSeedsFromCurrentRows`.

## Found, not fixed
- **`AbsenceCleared.cs:7`** says "…given back in the same save, with its `EntitlementBalanceAdjusted`", which is false in a settled year now (data-model's file).
- **`AdminEndpoints.cs:3268-3272`** ("the settled groups its revaluation actually refused to re-record") is stale after Q3 = A (TASK-15004's file).
- **Three more private copies of the work-time interval parser:** `ApprovalEndpoints.cs:171-190` (no 2-decimal rounding), `BalanceEndpoints.cs:1487-1502` and `ComplianceEndpoints.cs:539`. A QUAL candidate.
- **`ConsumptionCalculator.ComputeAsync(conn, tx)`** still returns a per-row `Feriedage` (hours ÷ basis) that the in-lock save no longer records. Harmless, but it could mislead a later reader.

## Shortcuts taken
- **Where:** `DailyNormCalculator.cs`, inside `ComputeNormForProfileAsync(conn, tx, …)`.
- **What:** horizon = day means three layer reads per weekday per call, with no stretch reuse across days.
- **Severity:** Low in W0 (at most about 23 weekdays per save); Medium once TASK-15004's publish fans out.
- **Upgrade trigger:** a re-deriving writer's transaction time shows in the performance register. The upgrade is `(conn, tx)` overloads of the three version-date reads.
- **The code carries `shortcut(pending)`,** to be registered and tagged by the Orchestrator at the merge (PAT-032).

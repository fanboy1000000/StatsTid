# Audit Projection Catalog

> **Sprint**: S43 / TASK-4305 (ADR-026 Sub-Sprint 1 plumbing)
> **Source**: ADR-026 D3 inventory (`docs/knowledge-base/decisions/ADR-026-audit-visibility-surface.md`)
> **Status**: Initial draft — `mapper_kind` + `sprint_landed` blank / TBD pending Sub-Sprint 2 mapper authorship

## Purpose

Tabulates every audit-relevant event in the system with its expected projection shape — the canonical "what gets a row in `audit_projection`" reference. Sub-Sprint 2 (S44) ships ~53 `IAuditProjectionMapper<T>` implementations following this table; Sub-Sprint 3 (S45) Phase E **Test #1** parses this markdown table at test time and asserts the catalog ↔ DI registrations ↔ EventSerializer typeofs are all in lockstep (per ADR-026 D7 invariant: any drift between the three breaks Test #1).

## Locked column structure

The 7-column markdown table below is **structurally pinned** — Sub-Sprint 3 Test #1's parser depends on column order + exact header text. Schema changes require a coordinated update across this file + the parser. **Do not reorder columns.**

| Column | Semantic | Allowed values |
|--------|----------|----------------|
| `event_type` | Canonical EventSerializer typeof().Name | exact match to `src/Infrastructure/StatsTid.Infrastructure/EventSerializer.cs` registrations |
| `visibility_scope` | Per-ADR-026 D1+D4 visibility classification | one of `TENANT_TARGETED` / `GLOBAL_TENANT_VISIBLE` / `GLOBAL_ADMIN_ONLY` |
| `target_org_resolution` | How the endpoint resolves `target_org_id` before invoking the mapper | `NULL` (for GLOBAL_*) OR a lookup recipe (`employee → users.primary_org_id`, etc.) |
| `target_resource_id` | Natural key string identifying the affected resource | `user_id`, `config_id`, `override_id`, etc., or `NULL` |
| `details_shape` | JSONB shape sketch for the `details` column | shape signature; full schemas live in ADR-026 D3 |
| `mapper_kind` | `interface` (payload-only mapper) OR `endpoint-direct` (mapper needs cross-table lookup so endpoint constructs row data) OR `TBD-*` (Sub-Sprint 2 decides) | populated at Sub-Sprint 2 mapper authorship time |
| `sprint_landed` | Commit hash where the mapper landed | populated at Sub-Sprint 2 close (or later) |

## TBD marker taxonomy (S44 TASK-4404)

Catalog rows whose `mapper_kind` is `TBD` (plain) are simply pending mapper authorship in S44b/c. Rows with a `TBD-<suffix>` marker carry an architectural-question semantic that must be resolved BEFORE mapper authorship — Phase E Test #1 (S45+) treats each suffix as deferred-with-named-follow-up rather than "ready to assert". Each suffix has a named follow-up sprint or sprint family.

### Active TBD suffix markers

1. **`TBD-cross-process-deferred`** (1 row) — Event emitted from a cross-process boundary (`src/Integrations/**`) via `IEventStore.AppendAsync` with self-managed connection. ADR-026 D2 sync-in-tx contract requires `(conn, tx)` + `IOutboxEnqueue.EnqueueAndReturnIdAsync` shape; the emitting service lacks the DI surface to participate.
   - Single row: `RetroactiveCorrectionRequested` at `src/Integrations/StatsTid.Integrations.Payroll/Services/RetroactiveCorrectionService.cs:222`.
   - Named follow-up: **S44-cross-process sprint** (sized as ~1 event scope; solves Payroll DbConnectionFactory introduction + atomic-tx-spanning-process-boundary architectural question holistically).
   - Originated at S43 Step 4 cycle 1 dual-lens (caller-census discipline catch); resolved direction at S44 Step 4 cycle 1 (option iii: defer).

2. **`TBD-adr025-implementation-pending`** (4 rows) — Event class referenced in ADR-026 D3 inventory but NOT registered in EventSerializer; the underlying feature (ADR-025 multi-tenant operational concerns) was DESIGN-ONLY at S38 with no endpoints, RBAC, or frontend yet implemented.
   - Rows: `InstitutionProvisioned`, `InstitutionDataExported`, `UserPiiErased`, `CrossTenantReportAccessed`.
   - Named follow-up: dedicated post-launch ADR-025-feature-implementation sprints — each event corresponds to a feature with endpoint + RBAC + frontend surface.
   - 4× rot risk (Reviewer NOTE absorption): each future ADR-025 sprint MUST include "remove TBD marker from catalog row" as an explicit acceptance criterion. Phase E Test #1 will fail loudly if rows remain TBD-marked when the underlying event-class registration lands.

3. **`TBD-defined-but-unemitted`** (0 rows — RESOLVED in S90) — This marker previously held `PayrollExportGenerated`, the vestigial S22-era class registered in EventSerializer with zero production emit sites. **S90 (ADR-034 / TASK-9001) resolved it via option (a):** the event class was RESHAPED into the per-(employee, year, month) payroll-export lock fact, given an Infrastructure `IAuditProjectionMapper<PayrollExportGenerated>` + a Payroll-`Program.cs` DI registration, and promoted to an `interface (cross-process)` catalog row. Emission lands in TASK-9002. No rows carry this marker anymore.

### Phase E Test #1 parser contract (S45+)

The future Test #1 (catalog ↔ DI registrations ↔ EventSerializer parity) parses this markdown table and treats `mapper_kind` cells per these rules:
- `interface` or `endpoint-direct` → **assert**: matching `IAuditProjectionMapper<T>` DI registration must exist; matching `RegisteredAuditEventType` marker must exist; EventSerializer must register the event class.
- `TBD` (plain) → **defer**: not yet asserted; future sub-sprint will populate.
- `TBD-<suffix>` → **defer with named follow-up**: not yet asserted; the suffix names the resolution sprint. Test passes; resolution-sprint acceptance criterion is responsible for marker removal.

## Pre-existing naming drifts (informational)

- **`ix_*` vs `idx_*`** — ADR-026 D5 SQL block uses `ix_audit_projection_*` index names; init.sql:2057-2077 ships them as `idx_audit_projection_*` (matches codebase convention of 75/75 existing indexes). Refinement + caller-census + this catalog all cite the `idx_*` names per init.sql. Reviewer N4 (S44 Step 0b cycle 1) flagged this as pre-existing; doc-only fix when ADR-026 next opens.

## Catalog

### New events from S38 ADRs (11)

| event_type | visibility_scope | target_org_resolution | target_resource_id | details_shape | mapper_kind | sprint_landed |
|------------|------------------|-----------------------|--------------------|---------------|-------------|---------------|
| `RoleConfigOverrideCreated` | GLOBAL_TENANT_VISIBLE | NULL | `(employment_category:agreement_code:ok_version)` | `{overrideId, employmentCategory, agreementCode, okVersion, effectiveFrom}` | interface (mapper-only, no emit site) | S44c |
| `RoleConfigOverrideUpdated` | GLOBAL_TENANT_VISIBLE | NULL | `override_id` | `{overrideId, versionBefore, versionAfter}` | interface (mapper-only) | S44c |
| `RoleConfigOverrideSuperseded` | GLOBAL_TENANT_VISIBLE | NULL | `predecessor_override_id` | `{predecessorOverrideId, successorOverrideId, effectiveFrom, ...}` | interface (mapper-only) | S44c |
| `RoleConfigOverrideSoftDeleted` | GLOBAL_TENANT_VISIBLE | NULL | `override_id` | `{overrideId, effectiveTo, employmentCategory, ...}` | interface (mapper-only) | S44c |
| `MerarbejdeDiscretionary` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, date, merarbejdeHours, employmentCategory}` | interface (mapper-only) | S44c |
| `OvertimeNecessityAcknowledged` | TENANT_TARGETED | `employee → users.primary_org_id` | `preapproval_id` | `{preApprovalId, necessityReason, acknowledgedEntryCount}` | interface (mapper-only) | S44c |
| `ConfigBugCorrected` | GLOBAL_TENANT_VISIBLE | NULL | `config_key` | `{configSurface, configKey, fromValue, toValue, source, classifier, action}` | interface (mapper-only) | S44c |
| `InstitutionProvisioned` | TENANT_TARGETED | new institution's `org_id` | `institution_id` | `{org_id, legal_name, subscription_tier, onboarded_by}` | **TBD-adr025-implementation-pending** | |
| `InstitutionDataExported` | TENANT_TARGETED | exported institution's `org_id` | export request id | `{org_id, requesting_actor_id, export_size_bytes}` | **TBD-adr025-implementation-pending** | |
| `UserPiiErased` | TENANT_TARGETED | user's `primary_org_id` (recorded BEFORE NULL-out) | `user_id` | `{user_id, erased_columns, erasure_token_hash}` | **TBD-adr025-implementation-pending** | |
| `CrossTenantReportAccessed` | GLOBAL_ADMIN_ONLY | NULL | `report_id` | `{report_type, parameter_hash}` | **TBD-adr025-implementation-pending** | |

### Retrofit candidates (67)

| event_type | visibility_scope | target_org_resolution | target_resource_id | details_shape | mapper_kind | sprint_landed |
|------------|------------------|-----------------------|--------------------|---------------|-------------|---------------|
| `OrganizationCreated` | TENANT_TARGETED | the org itself | NULL | `{org_id, org_name, parent_org_id?}` | interface | S44 `bba76aa` |
| `OrganizationUpdated` | TENANT_TARGETED | the org itself | NULL | `{org_id, before, after}` | interface | S44 `bba76aa` |
| `OrganizationDeleted` | TENANT_TARGETED | the org itself | `org_id` | `{orgId, orgName, orgType}` (S98 ADR-035 — GlobalAdmin org soft-delete, blocked-if-employees; `is_active=FALSE` flip on `org-{orgId}`) | interface | S98 |
| `OrganizationMoved` | TENANT_TARGETED | the org itself | `org_id` | `{orgId, oldParentOrgId, newParentOrgId, oldMaterializedPath, newMaterializedPath}` (S98 ADR-035 — GlobalAdmin ORGANISATION re-parent + the moved row's materialized_path rewrite; old+new parent+path carried for replay; on `org-{orgId}`) | interface | S98 |
| `UserCreated` | TENANT_TARGETED | `user → users.primary_org_id` | `user_id` | `{user_id, primary_org_id, roles}` | interface | S44 `bba76aa` |
| `UserUpdated` | TENANT_TARGETED | `user → users.primary_org_id` | `user_id` | `{user_id, before, after}` | interface | S44 `bba76aa` |
| `RoleAssignmentGranted` | TENANT_TARGETED | `user → users.primary_org_id` | `user_id` | `{user_id, role, scope}` | interface | S44 `bba76aa` |
| `RoleAssignmentRevoked` | TENANT_TARGETED | `user → users.primary_org_id` | `user_id` | `{user_id, role, scope}` | interface | S44 `bba76aa` |
| `UnitCreated` | TENANT_TARGETED | event `OrganisationId` | `unit_id` | `{unitId, organisationId, parentUnitId?, type, name}` | interface (no emit site yet — writers land S104; ADR-038 D10 Enhedsspor) | S103 |
| `UnitRenamed` | TENANT_TARGETED | `context.ResolvedTargetOrgId` (no org in payload) | `unit_id` | `{unitId, newName}` | interface (no emit site yet — S104) | S103 |
| `UnitMoved` | TENANT_TARGETED | event `OrganisationId` | `unit_id` | `{unitId, organisationId, oldParentUnitId?, newParentUnitId?}` | interface (no emit site yet — S104) | S103 |
| `UnitDeleted` | TENANT_TARGETED | event `OrganisationId` | `unit_id` | `{unitId, organisationId}` | interface (no emit site yet — S104) | S103 |
| `UnitLeaderDesignated` | TENANT_TARGETED | event `OrganisationId` | `user_id` | `{unitId, userId, organisationId}` | interface (no emit site yet — S104) | S103 |
| `UnitLeaderRemoved` | TENANT_TARGETED | event `OrganisationId` | `user_id` | `{unitId, userId, organisationId}` | interface (no emit site yet — S104) | S103 |
| `UserUnitChanged` | TENANT_TARGETED | event `OrganisationId` | `user_id` | `{userId, oldUnitId?, newUnitId?, organisationId}` | interface (no emit site yet — S104) | S103 |
| `AgreementConfigCreated` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{config_id, agreement_code, ok_version}` | interface | S44b |
| `AgreementConfigUpdated` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{config_id, agreement_code, ok_version}` | interface | S44b |
| `AgreementConfigPublished` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{config_id, agreement_code, ok_version, archived_config_id?}` | interface | S44b |
| `AgreementConfigArchived` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{config_id, agreement_code, ok_version}` | interface | S44b |
| `AgreementConfigCloned` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{config_id, source_config_id, agreement_code, ok_version}` | interface | S44b |
| `LocalConfigurationChanged` | TENANT_TARGETED | the local config's `org_id` | `config_id` | `{configId, orgId, configArea, configKey, configValue, previousValue}` | interface (mapper-only, no emit site — legacy pre-S21) | S44c |
| `PositionOverrideCreated` | GLOBAL_TENANT_VISIBLE | NULL | `override_id` | `{overrideId, agreementCode, okVersion, positionCode}` | interface | S44c |
| `PositionOverrideUpdated` | GLOBAL_TENANT_VISIBLE | NULL | `override_id` | `{overrideId, agreementCode, okVersion, positionCode}` | interface | S44c |
| `PositionOverrideActivated` | GLOBAL_TENANT_VISIBLE | NULL | `override_id` | `{overrideId, agreementCode, okVersion, positionCode}` | interface | S44c |
| `PositionOverrideDeactivated` | GLOBAL_TENANT_VISIBLE | NULL | `override_id` | `{overrideId, agreementCode, okVersion, positionCode}` | interface | S44c |
| `WageTypeMappingCreated` | GLOBAL_TENANT_VISIBLE | NULL | `(timeType:agreementCode:okVersion:position)` | `{timeType, wageType, okVersion, agreementCode, position, effectiveFrom, effectiveTo}` | interface | S44c |
| `WageTypeMappingUpdated` | GLOBAL_TENANT_VISIBLE | NULL | `(timeType:agreementCode:okVersion:position)` | `{timeType, wageType, okVersion, agreementCode, position, effectiveFrom, effectiveTo}` | interface | S44c |
| `WageTypeMappingDeleted` | GLOBAL_TENANT_VISIBLE | NULL | `(timeType:agreementCode:okVersion:position)` | `{timeType, okVersion, agreementCode, position}` | interface | S44c |
| `WageTypeMappingSuperseded` | GLOBAL_TENANT_VISIBLE | NULL | `(timeType:agreementCode:okVersion:position)` | `{timeType, wageType, okVersion, agreementCode, position}` | interface | S44c |
| `EntitlementConfigSeeded` | GLOBAL_TENANT_VISIBLE | NULL | `(agreementCode:okVersion)` | `{agreementCode, okVersion, configCount}` | interface (mapper-only, no emit site) | S44c |
| `EntitlementConfigCreated` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{configId, entitlementType, agreementCode, okVersion, effectiveFrom, annualQuota, accrualModel, resetMonth, fullDayOnly}` | interface | S44c (·`fullDayOnly` S73) |
| `EntitlementConfigSuperseded` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{configId, entitlementType, supersededByConfigId, effectiveFrom, fullDayOnly}` | interface | S44c (·`fullDayOnly` S73) |
| `EntitlementConfigSoftDeleted` | GLOBAL_TENANT_VISIBLE | NULL | `config_id` | `{configId, entitlementType, agreementCode, okVersion}` | interface | S44c |
| `LocalAgreementProfileChanged` | TENANT_TARGETED | the profile's `org_id` | `profile_id` | `{profileId, orgId, agreementCode, okVersion, effectiveFrom}` | interface | S44c |
| `PeriodSubmitted` | TENANT_TARGETED | `employee → users.primary_org_id` | `period_id` | `{period_id, employee_id, period_start, period_end, period_type}` | interface | S44b |
| `PeriodApproved` | TENANT_TARGETED | `employee → users.primary_org_id` | `period_id` | `{period_id, employee_id, period_start, period_end, approved_by}` | interface | S44b |
| `PeriodRejected` | TENANT_TARGETED | `employee → users.primary_org_id` | `period_id` | `{period_id, employee_id, period_start, period_end, rejected_by, rejection_reason}` | interface | S44b |
| `PeriodEmployeeApproved` | TENANT_TARGETED | `employee → users.primary_org_id` | `period_id` | `{period_id, employee_id, period_start, period_end, blankWeekdays}` (the last from S154: the blank weekdays the sender accepted; left out on older events) | interface | S44b |
| `PeriodReopened` | TENANT_TARGETED | `employee → users.primary_org_id` | `period_id` | `{period_id, employee_id, period_start, period_end, reason}` | interface | S44b |
| `OvertimePreApprovalCreated` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employee_id, period_start, period_end, max_hours, status}` | interface | S44b |
| `OvertimePreApprovalApproved` | TENANT_TARGETED | `employee → users.primary_org_id` | `preapproval_id` | `{preapproval_id, employee_id, approved_by, reason}` | interface | S44b |
| `OvertimePreApprovalRejected` | TENANT_TARGETED | `employee → users.primary_org_id` | `preapproval_id` | `{preapproval_id, employee_id, rejected_by, reason}` | interface | S44b |
| `RetroactiveCorrectionRequested` | TENANT_TARGETED | `employee → users.primary_org_id` (via EmploymentProfile.OrgId) | `employee_id` | `{employeeId, originalPeriodStart, originalPeriodEnd, agreementCode, okVersion, reason, correctedByActorId, correctionLineCount, totalDifferenceHours, manifestId, nextPeriodToRecalculateStart?, nextPeriodToRecalculateEnd?, openingFlexBalanceUsed?, closingFlexBalanceBefore?, closingFlexBalanceAfter?, flexProvenance?, clippedAbsences?, capState?, capRemovedHours?, exits?, lastExitKind?, lastExitDate?, exitForfeitedHours?, exitDeficitHours?, minusCapBreachHours?, dailyCapExcessHours?, flexMembershipStretches?}` *(S150 W2c, TASK-15040: the ten flex record members, optional; mapped since TASK-15043: each key left out when null; `exits` is a list of `{date, kind, balance}`, never an empty array; after-values only, R-D53 Ruling 2)* | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S45; **S145 TASK-14512 (Q7 (b), R37):** the two next-period keys are added, and left out when null (named only when M does not end on a Sunday and M+1 is exported). **S146 TASK-14605 (merged `8f366802`; R-10, R-48, R-49):** the four flex keys are added, each left out when null; the next-period keys are also set when M's closing changed or M lost every employed day while holding a ledger record. *Reading rules:* (i) `flexProvenance = UNTRACKED` with no balance keys: flex was not tracked, because the month precedes the employee's ledger start S, which is the month of the employee's `payroll_export_records` row with `balance_provenance = 'LEDGER_START'` (S never moves). (ii) No `flexProvenance` on a post-S146 event: the month held no EMPLOYED day, so no flex was settled and the record's balances are unchanged (`closingFlexBalanceBefore == closingFlexBalanceAfter`, both absent on a raw record). **S150 TASK-15043 (R-5a-139):** the same holds for the ten flex record members: absent on such an event means the record's flex outcome is unchanged, not cleared. The event's provenance values are `LEDGER_START \| CHAINED \| REHIRE \| UNTRACKED`; the stored values are the first three **S150 TASK-15004 (R-5a-1, merged `fcdcdebb`):** `clippedAbsences`, appended last: the absences the recalculation counted below their stored hours, each `{date, absenceType, stored, credited}`; left out when null or empty. **S150 W3, TASK-15070 (2026-12-18; W3-7):** the two next-period keys keep their shape and narrow their meaning: they are set only by the closing test (M's closing changed, or M lost every employed day while holding a ledger record) with M+1 exported, never because M does not end on a Sunday. |
| `PayrollExportGenerated` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{action (PAYROLL_EXPORTED), employeeId, year, month, exportId, contentHash, exportedAt, periodId, openingFlexBalance?, closingFlexBalance?, flexProvenance?, manifestId?, clippedAbsences?, capState?, capRemovedHours?, exits?, lastExitKind?, lastExitDate?, exitForfeitedHours?, exitDeficitHours?, minusCapBreachHours?, dailyCapExcessHours?, flexMembershipStretches?}` (RESHAPED in S90 from the vestigial S22 trace event into the per-(employee, year, month) payroll-export lock fact — ADR-034; the `payroll_export_records` row commits == sent to payroll; emitted per employee-month on `employee-{id}` from TASK-9002) *(S150 W2c, TASK-15040: the ten flex record members, optional; mapped since TASK-15043: each key left out when null; `exits` is a list of `{date, kind, balance}`, never an empty array)* | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S90; **S146 TASK-14605 (merged `8f366802`):** the three flex keys (the month's opening, closing and provenance on the calculating routes), each left out when null, as on a raw export. *(S147: the raw routes are retired (TASK-14716, SEC-054). Since TASK-14715 the keys are also left out for a month before the employee's ledger start exported with lines through `/calculate-and-export`, whose flex is not tracked; and `periodId`, set on every event written since TASK-14716, is absent only on events the raw routes wrote before.)* **S146 Step 7a (R-54; TASK-14610, merged `e395c4ec`):** `manifestId`, left out when null: the manifest of the calculation whose figures the export stored, set on `/calculate-and-export` only. It is the durable link for an employed zero-line month, whose empty line set carries none. A correction's manifest is on its own `RetroactiveCorrectionRequested` **S150 TASK-15004 (R-5a-1, merged `fcdcdebb`):** `clippedAbsences`, appended last, as on the correction; left out when null or empty. |
| `UserAgreementCodeChanged` | TENANT_TARGETED | `user → users.primary_org_id` | `user_id` | `{user_id, old_agreement_code, new_agreement_code, effective_from}` | interface | S44b |
| `UserAgreementCodeSeeded` | TENANT_TARGETED | `user → users.primary_org_id` | `user_id` | `{user_id, agreement_code, effective_from, row_version}` | interface | S44b |
| `UserAgreementCodeSuperseded` | TENANT_TARGETED | `user → users.primary_org_id` | `user_id` | `{predecessor_assignment_id, new_assignment_id, user_id, ...effective_dates, old/new_agreement_code, version_before/after}` | interface | S44b |
| `EmployeeProfileCreated` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{profileId, employeeId, partTimeFraction, position, effectiveFrom}` | interface | S44c |
| `EmployeeProfileUpdated` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{profileId, employeeId, partTimeFraction, position, versionBefore, versionAfter}` | interface | S44c |
| `EmployeeProfileSuperseded` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{predecessorProfileId, newProfileId, employeeId, predecessorEffectiveFrom, newEffectiveFrom, ...}` | interface | S44c |
| `EmployeeProfileSoftDeleted` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{profileId, employeeId, effectiveTo}` | interface | S44c |
| `EmployeeProfileScheduledChangeRetired` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{profileId, employeeId, scheduledFrom, retiredBy, …}` — emitted once per scheduled row destroyed by a profile DELETE (owner ruling OQ-5 (a): deleting a profile also retires any scheduled change, **and the retirement must itself be audited** — a row audited into existence must not vanish unrecorded). Distinguished from the delete's own row by a `source` discriminator in the JSONB, because both carry `action = DELETED` and the column is CHECK-constrained to four values (S141 is schema-free) | interface | S141 |
| `EmployeeEntitlementEligibilitySet` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, entitlementType, eligible, effectiveFrom}` | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S59 |
| `EntitlementBalanceRevalued` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, entitlementType, entitlementYear, usedDelta, affectedAbsenceCount, replacements, triggeringProfileEventId, triggerKind, withheldUsedDelta?, pendingUsedDeltaAfter?}` | interface | S66; **S150 TASK-15003 (R21):** `triggerKind` (the writer: `PROFILE_CHANGE`, `SKEMA_SAVE`, …; `PROFILE_CHANGE` on events stored before S150) and, for a settled holiday year's rewrite (owner Q3 = A), `withheldUsedDelta` and `pendingUsedDeltaAfter`, each left out when null (open year; events before S150). The event is now emitted by the profile PUT and the Skema save. **S150 TASK-15004 (merged `fcdcdebb`):** the event is also emitted by the user edit (`AGREEMENT_CODE_CHANGE`, `ORGANISATION_TRANSFER`), the agreement-code route, the publish, the local profile and the four override writes (`CONFIG_PUBLISHED`), and the settlement reversal (`SETTLEMENT_REVERSAL`, written from Infrastructure through the Backend implementation, in the same transaction; withheld = −pending, pending-after = 0). |
| `VacationCarryoverExecuted` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, entitlementType, entitlementYear, sequence, transferDays, kind, paragraph}` | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S68 |
| `VacationAutoPaidOut` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, entitlementType, entitlementYear, sequence, payoutDays, kind, paragraph}` | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S68 |
| `VacationForfeitedToFeriefond` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, entitlementType, entitlementYear, sequence, forfeitDays, kind, paragraph}` (S70 OVERLOAD: also emitted by FORFEIT on a leaver deferred-disposition row — SPRINT-70 R4 — where forfeitDays is an UNPARTITIONED full disposable, NOT a computed §34 remittance; discriminate via the snapshot's `DeferredDisposition` marker) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S68 |
| `SettlementManualReviewFlagged` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, entitlementType, entitlementYear, sequence, flaggedDays, disposition}` | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S68 |
| `SaerligeFeriedagePaidOut` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{kind, paragraph (§15/§17), employeeId, entitlementType, entitlementYear, sequence, payoutDays, okVersion}` (the særlige-feriedage §15 stk.2/§17 godtgørelse — the unused remainder of a closed SPECIAL_HOLIDAY accrual year, settled SETTLED at the 30-Apr-Y+2 boundary as a day-count payout; NEVER §34-forfeited; the SLS_TBD_* line is 8003, this event is the settlement-fact emit — SPRINT-80 R4/R8; graduated from define-only to emitted in S80) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S80 |
| `FeriehindringTransferred` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{kind, paragraph (§22), disposition (FERIEHINDRING), employeeId, entitlementType, entitlementYear, sequence, transferDays, feriehindringReason, okVersion}` (the §22 impediment RESCUE from the §34 forfeiture bucket into next year's carryover_in — emitted by the FERIEHINDRING resolve disposition; BALANCE-ONLY, NO payroll line; the residual §34 reuses the `VacationForfeitedToFeriefond` mapper, SPRINT-79 R1/R3) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S79 |
| `EmployeeEmploymentEndDateSet` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, oldEndDate, newEndDate, oldIsActive, newIsActive, versionBefore, versionAfter}` | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S70 |
| `EmployeeEndDateDeactivationApplied` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, endDate, oldIsActive, newIsActive, versionBefore, versionAfter}` (system actor — the Step-A poller flip, SPRINT-70 R2) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S70 |
| `TerminationSettled` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, entitlementType, entitlementYear, sequence, payoutDays, modregningDays, unearnedAdvanceDays, carryoverIn, okVersion, paragraph}` (§26+§7; **emitted, settlement-fact only** — the §26 LINE is driven by `TerminationPayoutRequested` per the SPRINT-71 event-model amendment) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S70 |
| `TerminationPayoutRequested` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{kind, paragraph (§26), employeeId, entitlementType, entitlementYear, settlementSequence, requestDate, evidenceNote, crystallizedDays, settlementBoundaryDate}` (the §26 anmodning fact — DRIVES the staged `SLS_TBD_S26` line; SPRINT-71 R6) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S71 |
| `TerminationClaimWaived` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{kind, paragraph (§7), disposition (WAIVED), employeeId, entitlementType, entitlementYear, settlementSequence, waivedDays}` (the waiver resolution — NO line stages; the §7 MODREGNING sibling is PARKED pending the SLS dialogue, SPRINT-71 gate (i)) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S71 |
| `VacationDebtDecided` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{kind, employeeId, entitlementYear, cause, outcome, daysOwed}` (HR's decision on vacation days owed from a finished year; HR's reason is left out, it is only in `vacation_debt_decisions` and its audit table) | interface (mapper in Infrastructure) | S159 |
| `SettlementReversed` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{kind, employeeId, entitlementType, entitlementYear, settlementSequence, reversalKind (BARE/SUPERSEDED), successorSequence, trigger, transferDays, payoutDays, forfeitDays, crystallizedDays, claimDispositionDays, okVersion}` (graduated define-only → emitted in S71; compensation targets derive consumer-side per SPRINT-71 R9 — the payload carries NO staged-line references) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S71 |
| `ManagerVikarCreated` | TENANT_TARGETED | event `tree_root_org_id` (the styrelse tree root, carried in the payload) | `vikar_id` | `{vikarId, absentApproverId, vikarUserId, untilDate, reason, treeRootOrgId, rowVersion}` (the approver-owned vikar create — replaces the per-report SELF_DELEGATION fan-out; ADR-027 Phase 5 / SPRINT-74 R4) | interface (cross-process — mapper in Infrastructure, not Backend.Api; the DelegationExpiryService also emits) | S74 |
| `ManagerVikarEnded` | TENANT_TARGETED | event `tree_root_org_id` (the styrelse tree root, carried in the payload) | `vikar_id` | `{vikarId, absentApproverId, vikarUserId, untilDate, reason, treeRootOrgId, effectiveTo, endReason (REVOKED/EXPIRED/APPROVER_REMOVED), rowVersion}` (vikar close — REVOKED via DELETE, EXPIRED via DelegationExpiryService, or APPROVER_REMOVED via the R10 delete-with-reassignment; SPRINT-74 R4/R4a/R10) | interface (cross-process — mapper in Infrastructure, not Backend.Api) | S74 |
| `BackdateWorklistRowCreated` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{worklistId, employeeId, kind (EXPORTED_MONTH/SETTLED_YEAR), year?, month?, exportId?, entitlementType?, entitlementYear?, trigger {kind, eventId, effectiveFrom, actorId, baseline…}, appended}` | interface (S138 TASK-13803 — `BackdateWorklistRowCreatedAuditMapper`; one row per worklist row created OR appended, in the correcting write's tx) | S138 (close commit) |
| `BackdateWorklistRowResolved` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{action ("WORKLIST_ROW_RESOLVED"), worklistId, employeeId, rowKind (EXPORTED_MONTH/SETTLED_YEAR), year?, month?, exportId?, entitlementType?, entitlementYear?, resolution (RECALCULATED/DISMISSED/HANDLED_MANUALLY), reason, triggerCount, versionBefore, versionAfter}` (a `?` key is omitted when null) | interface (S138 TASK-13803 — `BackdateWorklistRowResolvedAuditMapper`; the Resolved event + this row ARE the audit record — no `*_audit` table). *(S150 W3, TASK-15092: rewritten from the mapper as built; the row had missed `action`, `rowKind`, `triggerCount`, the optional keys and `HANDLED_MANUALLY`. The block set is gone with the block mechanism, R-D91.)* | S138 (close commit) |
| `TimeEntryCleared` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, date, taskId, clearedEventId, clearedHours}` | interface (S148 TASK-14840 — `TimeEntryClearedAuditMapper`; one row per Skema cell clear, written in the save's transaction; the cleared row is kept and marked, never deleted) | S148 (TASK-14840) |
| `AbsenceCleared` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, date, absenceType, clearedEventId, clearedHours, clearedFeriedage?}` (`clearedFeriedage` omitted for a type that draws on no balance) | interface (S148 TASK-14840 — `AbsenceClearedAuditMapper`; the cleared feriedage is given back to the balance in the same transaction) | S148 (TASK-14840) |
| `WorkTimeCleared` | TENANT_TARGETED | `employee → users.primary_org_id` | `employee_id` | `{employeeId, date, clearedEventId, clearedHours}` | interface (S148 TASK-14840 — `WorkTimeClearedAuditMapper`; the work-time day is marked `cleared_by_outbox_id`, its `outbox_id` advanced) | S148 (TASK-14840) |
| `UserOrganisationSeeded` | TENANT_TARGETED | context resolved target org (the create passes the request's organisation; the startup backfill resolves the payload `orgId`) | `user_id` | `{userId, assignmentId, orgId, effectiveFrom, rowVersion}` | interface (S148 TASK-14815 — `UserOrganisationSeededAuditMapper`). Emitted from S148 TASK-14820 by the user create (inline row, the request's organisation) and the startup backfill seeder (no inline row; the startup audit backfill resolves it by `orgId`) | S148 (TASK-14815) |
| `UserOrganisationTransferred` | TENANT_TARGETED | context resolved target org (TASK-14820 passes the NEW organisation) | `user_id` | `{userId, assignmentId, predecessorAssignmentId?, oldOrgId, newOrgId, effectiveFrom, inPlace, versionBefore, versionAfter}` | interface (S148 TASK-14815 — `UserOrganisationTransferredAuditMapper`). Emitted from S148 TASK-14820 by the user edit's transfer branch only (inline row, the new organisation, in the transfer's transaction) | S148 (TASK-14815) |
| `EmployeeEmploymentStartDateSet` | TENANT_TARGETED | `employee → users.primary_org_id` (context) | `employee_id` | `{employeeId, oldStartDate?, newStartDate?, versionBefore, versionAfter}` | interface (S148 TASK-14815 — `EmployeeEmploymentStartDateSetAuditMapper`; emitted by the employment start-date PUT, inline row, target organisation the locked users row's (TASK-14821)) | S148 (TASK-14815) |
| `CustomaryDayChanged` | TENANT_TARGETED | payload `orgId` (the organisation the customary day belongs to) | `custom_id` | `{customId, orgId, action, agreementCode?, recurringMonth?, recurringDay?, singleDate?, kind, part, partFromTime?, partHours?, paidMode?, validFrom, validTo?, precedingCustomId?, versionBefore?, versionAfter}` | interface (S148 TASK-14815 — `CustomaryDayChangedAuditMapper`; emitted since TASK-14834, the customary-days routes) | S148 (TASK-14815) |
| `EmployeeHrFactsChanged` | TENANT_TARGETED | `employee → users.primary_org_id` (context) | `employee_id` | `{employeeId, factsId, action, overtimeRegime?, onFlexScheme?, effectiveFrom, effectiveTo?, precedingFactsId?, versionBefore?, versionAfter}` | interface (S148 TASK-14815 — `EmployeeHrFactsChangedAuditMapper`; emitted since TASK-14836, the HR-facts PUT) | S148 (TASK-14815) |
| `FlexCapExceptionChanged` | TENANT_TARGETED | `employee → users.primary_org_id` as the in-transaction tree lock returned it, terminated-inclusive (context) | `employee_id` | `{employeeId, exceptionId, action, year, month, status, decidedBy, decidedVia, decidedAt, revokedBy?, revokedVia?, revokedAt?, versionBefore?, versionAfter}` | interface (`FlexCapExceptionChangedAuditMapper`; emitted by the flex-cap exception grant and revoke routes, inline row; S150 TASK-15060) |
| `ReportingLineAssigned` | TENANT_TARGETED | event `OrganisationId` | `reporting_line_id` | `{reportingLineId, employeeId, managerId, organisationId, relationship, effectiveFrom, source}` | interface | S154 |
| `ReportingLineSuperseded` | TENANT_TARGETED | event `OrganisationId` | `reporting_line_id` | `{reportingLineId, employeeId, previousManagerId, newManagerId?, organisationId, effectiveFrom, effectiveTo}` | interface | S154 |
| `ReportingLineBulkImported` | TENANT_TARGETED | event `OrganisationId` | `batch_id` | `{batchId, organisationId, lineCount, source}` (one per import, beside a row for each person moved) | interface | S154 |
| `ProjectCreated` | TENANT_TARGETED | event `OrgId` | `project_id` | `{projectId, projectCode, nameBefore, nameAfter}` (`nameBefore` is left out: there is none) | interface | S154 |
| `AbsenceTypeVisibilityChanged` | TENANT_TARGETED | event `OrgId` | `absence_type` | `{orgId, absenceType, isHidden}` | interface | S156 |
| `ProjectRenamed` | TENANT_TARGETED | event `OrgId` | `project_id` | `{projectId, projectCode, nameBefore, nameAfter}` | interface | S154 |
| `ProjectDeactivated` | TENANT_TARGETED | event `OrgId` | `project_id` | `{projectId, projectCode, nameBefore, nameAfter}` (the two names are the same) | interface | S154 |

**Total**: 78 rows, and 7 more since S154 (three for reporting lines, three for projects, one for vacation debts) (counts refreshed 2026-08-13; +7 S103 Unit-family mappers per ADR-038 are in the table but not itemised in this legacy tally: 54 through S66 + 4 S68 vacation-settlement mappers per ADR-033 slice 1a + 3 S70 termination-foundation mappers per ADR-033 slice 3a + 3 S71 slice-3b mappers — `SettlementReversed` graduated from define-only to emitted in S71 — + 2 S74 manager-vikar mappers per ADR-027 Phase 5 + 1 S79 slice-4 mapper (`FeriehindringTransferred` — graduated from define-only to emitted by the §22 FERIEHINDRING resolve disposition) + 1 S80 slice-2 mapper (`SaerligeFeriedagePaidOut` — graduated from define-only to emitted by the SPECIAL_HOLIDAY §15 stk.2/§17 godtgørelse close) + 1 S90 mapper (`PayrollExportGenerated` — reshaped from the vestigial S22 `TBD-defined-but-unemitted` trace event into the ADR-034 per-(employee, year, month) payroll-export lock fact; emission lands in TASK-9002) + 2 S98 mappers (`OrganizationDeleted` / `OrganizationMoved` — the ADR-035 GlobalAdmin org-structure ops, both emitted from the AdminEndpoints delete/move tx); the 1 remaining DEFINE-ONLY settlement event — `FeriehindringPaidOut` (§25) — is EventSerializer-registered for replay but has NO mapper/catalog row until its automation slice; the PARKED §7 `TerminationModregningApplied` is NOT defined at all — its payload shape awaits the SLS dialogue, SPRINT-71 gate (i)).

## Catalog closure status (S44c)

**74 of 78 rows have `mapper_kind = interface`** (count refreshed 2026-08-13; the "S44c" header is the frozen origin scope) — all mappers shipped across S44/S44b/S44c/S45; `PayrollExportGenerated` joined in S90; the S103 Unit family and later slices since. 4 rows remain TBD/define-only.

**4 rows remain deferred with TBD-* markers:**
- 0× `TBD-defined-but-unemitted` (PayrollExportGenerated — RESOLVED in S90: reshaped into the ADR-034 payroll-export lock fact + given an Infrastructure cross-process mapper + a Payroll DI registration; promoted to an interface row. Emission lands in TASK-9002.)
- 4× `TBD-adr025-implementation-pending` (InstitutionProvisioned, InstitutionDataExported, UserPiiErased, CrossTenantReportAccessed)

**9 mapper-only rows** (mapper + DI exist, no endpoint emit site): LocalConfigurationChanged (legacy pre-S21), EntitlementConfigSeeded (never emitted), RoleConfigOverride×4 (ADR-024 suspended), MerarbejdeDiscretionary, OvertimeNecessityAcknowledged, ConfigBugCorrected. Endpoint cutovers ship with feature sprints.

**Resolved gaps:**
- `UserAgreementCodeSoftDeleted` — RESOLVED at S44b (does not exist).
- `OrganizationDeleted` — RESOLVED at S98 (ADR-035 — the GlobalAdmin org soft-delete event class + mapper now exist; emitted from `DELETE /api/admin/organizations/{orgId}`). `OrganizationMoved` (re-parent) added alongside.
- `UserDeleted` — no event class exists (users are soft-deactivated via `employment_end_date`, not deleted).

## Explicitly NOT audit-relevant (per ADR-026 D3 L184-194)

For reference (these do NOT get rows in audit_projection):

- `TimeEntryRegistered`, `AbsenceRegistered`, `WorkTimeRegistered` (high-volume; visible via S27 projections)
- `ReportingLineManagerDeactivated` (it follows from a deactivation of the user, which has its own row; the lines themselves stay open), `FallbackTraversalWarning` (a warning about how an approver was found; it changes nothing)
- `TimerCheckedIn`, `TimerCheckedOut` (operational)
- `NormCheckCompleted`, `FlexBalanceUpdated` (never emitted; deleted in S146 TASK-14607), `SupplementCalculated`, `OvertimeCalculated`, `PeriodCalculationCompleted` (rule-engine internals); `OvertimeCompensationApplied` (emitted by the Backend's compensate route, `OvertimeEndpoints.cs:713`, with no audit row by design, ADR-018 D3 Pattern C, `:704-705`; the "rule-engine internals" label was wrong, corrected 2026-11-25 from the TASK-14805 report's F-3)
- `RestPeriodViolationDetected`, `CompensatoryRestGranted` (compliance flags; future revisit)
- `IntegrationDeliveryTracked` (outbox telemetry)
- `SegmentManifestCreated` (PCS internals)
- `OvertimeBalanceAdjusted`, `EntitlementBalanceAdjusted` (balance projections; future revisit)

## Validation invariants (Phase E Test #1 in Sub-Sprint 3)

Test #1 will assert these invariants programmatically:

1. **Catalog ↔ EventSerializer**: every catalog `event_type` resolves to a registered EventSerializer typeof; no catalog row references a non-existent type.
2. **Catalog ↔ DI**: every catalog row with `mapper_kind` ∈ {`interface`, `endpoint-direct`} has a corresponding `IAuditProjectionMapper<TEvent>` DI registration. `TBD-*` rows are exempt (deferred adjudication).
3. **Catalog ↔ visibility CHECK**: every `visibility_scope` cell is one of the 3 allowed enum values.
4. **Catalog ↔ target_org rule**: every `TENANT_TARGETED` row has a non-`NULL` `target_org_resolution`; every `GLOBAL_*` row has `target_org_resolution = NULL`.

Sub-Sprint 3 ships the parser + the four assertions. Sub-Sprint 1 ships the locked structure.

## S150 W1 note (2026-12-02)

No new event type and no projection-shape change; two events gain senders or meanings.
- **`EmployeeHrFactsChanged`** is now emitted by three routes: the PUT, the void (`POST …/hr-facts/{factsId}/void`) and the replace (`POST …/hr-facts/{factsId}/replace`). Its `action` is CREATED, UPDATED, SUPERSEDED, VOIDED or REPLACED.
  - **What `factsId` and `precedingFactsId` name, per action** (R-5a-65, amended by R-5a-95):
    - SUPERSEDED: the new row, and the row it ended;
    - REPLACED: the substitute, and the voided row; the predecessor now ends on the substitute's start;
    - VOIDED: the voided row, and the predecessor the void reopened, or null when none was reopened.
  - **The VOIDED audit row** (`employee_hr_facts_audit`, not the projection) also carries `reopenedFactsId` in `new_data` when a predecessor was reopened.
  - The mapper copies `precedingFactsId` verbatim and needs no change.
- **`BackdateWorklistRowCreated`** gains two trigger kinds, emitted on `employee-{id}`:
  - `CUSTOMARY_DAY_CHANGE` (TASK-15011): event = the write's own `CustomaryDayChanged`; effective-from = the write's first reached day;
  - `HR_FACTS_CHANGE` (TASK-15012): event = the write's own `EmployeeHrFactsChanged`; effective-from = the day before the earliest day whose resolved flex-scheme membership changed.
  - Both are non-blocking. The projection's scope, organisation resolution, subject and payload keys are unchanged.

## S152 note (2026-12-23)

When a wage-type mapping change reopens an empty (zero-length) row, the event is `WageTypeMappingUpdated` and the audit row shows that row's own version before and the key's next version after, so the number can jump (1 to 3, for example) without a missing entry. `WageTypeMappingCreated` and `WageTypeMappingUpdated` now carry both dates, because a gap fill can date a mapping back.

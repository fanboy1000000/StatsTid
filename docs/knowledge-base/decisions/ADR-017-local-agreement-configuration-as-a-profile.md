# ADR-017: Local Agreement Configuration as a Profile

| Field | Value |
|-------|-------|
| **Status** | Accepted |
| **Date** | 2026-05-02 |
| **Sprint** | S21 |
| **Domains** | Infrastructure, Backend API, SharedKernel, Frontend, Data Model |
| **Tags** | local-config, profile, configuration, effective-dating, schema, migration |
| **Amends** | ADR-010 (merge-at-service-layer) |
| **Augments** | ADR-002 (rule-engine purity invariant preserved), ADR-014 (partial-unique-index pattern reused, with predicate divergence noted in D1), ADR-016 (BoundarySources extended with `LocalProfileActivation`) |
| **Amended by** | [ADR-018](ADR-018-transactional-outbox-and-row-version-optimistic-concurrency.md) (S22) — D2's close-then-insert window math replaced by end-exclusive `effective_to` (+ UPDATE-in-place for same-day saves); D2.1's ETag token changed from `<profile_id>` to a `BIGINT version` column |
| **Decisions** | D1–D12 below |
| **Plan-Review Cycle 1** | Convergent BLOCKER + WARNING findings applied 2026-05-02 (D1 simplification, D2 ETag/If-Match concurrency contract, D5 authorization specification, D6+D8 transactional contract, D9a static-data design + DateOnly-scope ack, D9b tie-break rationale, D9c precedent + org_id contract, D10 forward-only rollback, D11 floor 13 → 17, NOTE applications, Q12-(b) rationale softened). See SPRINT-21.md "ADR Review (Cycle 1)" for the full finding list. |

## Context

Sprint 6/7's ADR-010 established that local agreement overrides merge into the central `AgreementRuleConfig` at the service layer (`ConfigResolutionService`), keeping the rule engine pure. The data shape it adopted — a flat `local_configurations` table with one row per `(org_id, agreement_code, ok_version, config_key)` — was the path of least resistance. Each override was independent, validation per-key, audit per-row.

Three product-level failure modes have surfaced since:

1. **Duplicate-row drift.** The schema's 6-tuple uniqueness constraint at `init.sql:467` includes `effective_from`, so admins editing a key over time create new rows rather than updating in place. `effective_to` is rarely set; `is_active` is independently mutable; resolution picks one row by iteration order. Three "active" rows for the same key are physically possible.

2. **Silent no-op overrides.** Typing a typo (`MaxOvetimeHoursPerPeriod`) succeeds at the API; the row persists but resolution skips it with a `LogDebug` warning. Admins have no compile-time, save-time, or runtime feedback that their override applied nothing.

3. **No "this is *the* local OK26" identity.** The product framing — "our local version of an agreement" — is not surfaced anywhere. The closest analog is "the union of all active rows in `local_configurations` for this org/agreement/OK", applied left-to-right.

S21's task is to reshape the underlying entity from a patch bag into a **profile**: one row per `(org_id, agreement_code, ok_version)`, columns are the whitelist of overridable fields, NULL means inherit central. ADR-010's "merge at service layer" invariant stays; the data shape changes.

## Decision

S21 introduces `local_agreement_profiles` as the canonical entity. Existing `local_configurations` rows migrate big-bang (Q4 → option i). The profile entity has wide-nullable columns (Q5), partial-unique-index uniqueness (Q1 → option c), and `is_active` boolean lifecycle (Q3). Profile activations become first-class boundary sources in S20's planner (Q12 → option d), with save-time alignment validation enforcing aligned-window rules' constraints. The patch-bag merits identified at plan time (per-row event granularity, per-field effective-dating independence) are deliberately rejected in favor of profile-level atomicity for events, audit, and admin UX.

The merits the rewrite preserves:
- ADR-010's merge-at-service-layer invariant (rule engine purity).
- ADR-014's DRAFT/ACTIVE/ARCHIVED-style partial-unique-index pattern, narrowed to active-vs-deactivated.
- ADR-016's `BoundarySources` planner seam, extended additively.

The merits the rewrite rejects:
- Per-row event granularity: profile-wide saves emit one `LocalAgreementProfileChanged` event with a delta payload (Q8a). Per-field decomposition is artificial post-hoc — the writer's atomic action becomes one event.
- Per-field effective-dating independence: the profile is a single effective-dated unit. Time-shifted overrides for unrelated fields are not supported; admins schedule them as separate profile saves (Q2 → no scheduled-future).

## Detailed Decisions

### D1 — Profile entity, schema, and uniqueness scope (Q1, Q3, Q5)

New table `local_agreement_profiles`:

```sql
CREATE TABLE local_agreement_profiles (
    profile_id                          UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    org_id                              TEXT         NOT NULL REFERENCES organizations(org_id),
    agreement_code                      TEXT         NOT NULL,
    ok_version                          TEXT         NOT NULL,
    effective_from                      DATE         NOT NULL,
    effective_to                        DATE,

    -- Overridable fields (5). NULL = inherit central.
    weekly_norm_hours                   NUMERIC(5,2),
    max_flex_balance                    NUMERIC(6,2),
    flex_carryover_max                  NUMERIC(6,2),
    max_overtime_hours_per_period       NUMERIC(6,2),
    overtime_requires_pre_approval      BOOLEAN,

    created_by                          TEXT         NOT NULL,
    created_at                          TIMESTAMPTZ  NOT NULL DEFAULT NOW(),

    -- Q1 option (c): partial-unique-index. At most one open-ended profile per (org, agreement, OkVersion).
    -- Closed predecessors (effective_to NOT NULL) are unconstrained — they're history.
);

-- The partial-unique-index is created separately from the table (PostgreSQL doesn't
-- support partial UNIQUE inside a table-level CONSTRAINT clause):
CREATE UNIQUE INDEX uq_local_agreement_profile_active
    ON local_agreement_profiles (org_id, agreement_code, ok_version)
    WHERE effective_to IS NULL;
```

The 5 overridable fields are exactly those classified as overlays in `ConfigResolutionService.cs` (`MaxFlexBalance`, `FlexCarryoverMax`, `WeeklyNormHours`, `MaxOvertimeHoursPerPeriod`, `OvertimeRequiresPreApproval`). The 21 protected keys are absent from the schema by construction — they cannot be locally overridden because there is no column to store them. The 2 informational keys (`PlanningStartDay`, `ApprovalCutoffDay`) are absent per D4 (deleted entirely; see Q6 sub-question 6a).

**Lifecycle (Q3): `effective_to` only.** The partial-unique-index's `WHERE effective_to IS NULL` predicate is the **single authoritative "currently-active" signal**. There is no separate `is_active` boolean — the cycle-1 review identified that having both columns expressed the same lifecycle dimension twice and could drift independently (a row with `is_active=FALSE` AND `effective_to=NULL` would be open by the index predicate but inactive by the boolean — silent inconsistency). Resolutions:

- **Deactivation with supersession** (the dominant case — admin replaces one profile with another): close-then-insert in one transaction, exactly as D2 describes. Predecessor's `effective_to` is set to today; new row is inserted with `effective_to = NULL`.
- **Deactivation without supersession** (the rare case — admin wants to revert to central-only): `UPDATE local_agreement_profiles SET effective_to = today WHERE org_id = @org AND agreement_code = @ac AND ok_version = @ok AND effective_to IS NULL`. No follow-on insert. After the UPDATE, no row has `effective_to IS NULL` for this triple, so resolution falls back to central. Re-creating a profile later is just an INSERT.

ADR-014 uses a separate `status` enum (DRAFT/ACTIVE/ARCHIVED) and a partial-unique predicate `WHERE status = 'ACTIVE'`; that pattern fits its preview-and-promote workflow. ADR-017 has no preview state, so a single `effective_to` timestamp captures the full lifecycle. **Same pattern shape (partial-unique + history-via-closed-predecessors); divergent predicate (date null vs status enum); divergent justification (no DRAFT workflow vs explicit DRAFT workflow).** Forward readers comparing the two ADRs side-by-side: the divergence is intentional, not accidental.

**Schema choice (Q5):** wide-nullable columns. JSONB is over-engineering for 5 fields; normalized child tables are over-engineering for non-list values; wide-nullable is admin-readable and queryable.

**D1 note 2026-11-25 (S148 C-4, C-7, C-8, C-9; TASK-14815, merged `26cab7d8`; the 14832 stack, merged `1bba25a0`): the table as built.** In plain words: the profile now holds each institution's own flex, office-hours and paid-absence settings beside the overrides it always had. The SQL above is the S21 design. At S148's close the table is (`docker/postgres/init.sql:906-951`, with the `version` column the S22 migration adds at `:2371-2372`):
- **Four overrides, NULL = inherit central:** `weekly_norm_hours`, `max_flex_balance`, `max_overtime_hours_per_period`, `overtime_requires_pre_approval`. The fifth, `flex_carryover_max`, which no rule read, retired in S148 (C-7, TASK-14816, `7b694f69`; ADR-043 D6). Of the four, the weekly norm and the flex cap reach pay since S148, through the dated lookup and for the organisation the employee belonged to on the day (ADR-043 D12; C-13); the other two are read only by the overtime-governance warning, which still uses the compiled config (QUAL-262), and the editor says so beside them. D9a's Monday rule still governs `weekly_norm_hours`; S148 applies the same rule to the central config and the position override (QUAL-BF-007; ADR-043 provisional item 18).
  - *S150 note (2026-12-03, TASK-15041):* `max_flex_balance` is retired too (ADR-043 D6, RQ-j), so the overrides are **three**: `weekly_norm_hours`, `max_overtime_hours_per_period`, `overtime_requires_pre_approval`. The legacy migrator drops a `MaxFlexBalance` row as `DROPPED_INFORMATIONAL` (S150 R-D53 Ruling 4).
- **Eighteen settings, NULL = not set (ADR-043 D6):** `flex_settlement_period` and `flex_cap_test_period` (each only `MONTH` so far), `flex_plus_cap_hours`, `flex_minus_cap_hours`, `flex_daily_credit_cap_hours` (each zero or more, with no upper ceiling, SEC-033), `flex_above_cap_action` (`FORFEIT` or `PAY_1_1`; `PAY_1_1` since S150 W2c, TASK-15040, R-D46 ruling 3), `flex_leaving_action` (only `FORFEIT_POSITIVE_RECORD_NEGATIVE`, provisional item 8), office hours as a start and an end for each weekday Monday to Friday (ten `TIME` columns; both or neither, start before end, five CHECKs), and `paid_absence_credit_basis` (`PARAGRAPH_7_NR_2` or `OFFICE_HOURS`). Values whose machinery comes later are not in a CHECK yet.
- **Saved, validated and audited, read by no calculation.** The save validates every value with a 400 and a per-field code (TASK-14832; that the `OFFICE_HOURS` basis needs at least one weekday window is the write's rule, not a CHECK, `init.sql:918-922`), the repository reads and writes all eighteen, and the editor shows and saves them (TASK-14833). No calculation reads them in S148, and they are not frozen into a month's proof: they are frozen with their first reader in S149 (the S148 wave-6 batch-A brief adjudication, ruling 9; `src/SharedKernel/StatsTid.SharedKernel/Models/LocalAgreementProfile.cs:30-50`).
- **Beside the table:** an institution's customary days, a dated list of days rather than a value (`customary_days`, `init.sql:984`; ADR-043 D9; TASK-14834).
- The counts "5 overridable fields" and "JSONB is over-engineering for 5 fields" above are S21 history.

### D2 — Effective-dating model: supersession via close-then-insert (Q2) + ETag/If-Match concurrency (cycle 1 review resolution)

> **Amended by [ADR-018](ADR-018-transactional-outbox-and-row-version-optimistic-concurrency.md) (S22):** the window math below (predecessor closed at `effective_from - 1`, end-inclusive) produced invalid history windows on same-day re-saves. ADR-018 D7–D11 replaced it with **end-exclusive `effective_to`** semantics and UPDATE-in-place for same-day saves. The close-then-insert *shape* survives; the arithmetic here is historical.

Activation is atomic, transactional, and has no scheduled-future support:

```sql
BEGIN;
UPDATE local_agreement_profiles SET effective_to = '2026-05-01' WHERE profile_id = @currentProfileId;
INSERT INTO local_agreement_profiles (profile_id=..., effective_from='2026-05-02', effective_to=NULL, ...);
COMMIT;
```

The partial-unique-index never fires during the transaction because the old row's `effective_to` is non-NULL by the time the new row is inserted. Closed predecessors are retained for history.

**No scheduled-future profiles.** An admin who wants a change effective 2026-07-01 sets a calendar reminder and edits on the day. The schema *technically* supports it (close-then-insert with effective_from in the future), but the second-admin race scenario (two admins overlapping with future-pending changes) cannot be schema-enforced — partial-unique only fires when both candidates have NULL `effective_to`, and a future-pending row has NULL `effective_to` while the current row has a closed `effective_to`.

If scheduled-future ever becomes a product requirement, the escape hatch is to migrate to a `daterange` exclusion constraint (PostgreSQL `btree_gist` extension); the per-profile data is unchanged. Documented for posterity; not implemented in S21.

#### D2.1 — Concurrent same-profile saves: optimistic concurrency via ETag / If-Match

> **Amended by [ADR-018](ADR-018-transactional-outbox-and-row-version-optimistic-concurrency.md) (S22):** the concurrency *mechanism* (ETag / `If-Match`, 412 on stale) stands, but the token changed from `<profile_id>` to a dedicated `BIGINT version` column (`If-Match: <version>`), because profile_id-as-token cannot distinguish same-day in-place edits.

Cycle-1 review identified an interleaved-supersession race: A1 closes current + inserts `new1`; A2 reads `new1` as current and supersedes it with `new2`. Both transactions succeed; the partial-unique-index is satisfied at every commit; the chain audit (`PrecedingProfileId` linkage) records both supersessions. But A1's intent is silently overwritten — the audit chain captures the sequence but A1 doesn't see that their change was immediately replaced.

**Resolution: HTTP-standard optimistic concurrency via `ETag` / `If-Match` headers.**

- **GET endpoints** (D5) return `ETag: "<profile_id>"` for the currently-open row.
- **PUT endpoints** (D5):
  - For supersession (current profile exists): caller MUST send `If-Match: "<currentProfileId>"`. Server validates inside the transaction (SELECT current open row; compare to header). A mismatch returns `412 Precondition Failed` with the current state in the response body so the admin can review what changed and retry.
  - For first creation (no current profile exists): caller MUST send `If-None-Match: *`. Server validates no current open row exists for `(org, agreement, OkVersion)`; if exists, returns `412 Precondition Failed`.
- **Frontend on 412:** fetch the latest profile state and present it to the admin: "Your edit was based on a stale state — here's what's current. Retry, or abandon and start over."

Implementation note: the `If-Match` validation runs INSIDE the same transaction as the close-then-insert, so there is no race window between the SELECT-for-validation and the UPDATE-then-INSERT. Use `SELECT ... FOR UPDATE` on the current row to lock it for the transaction's duration.

#### D2.2 — Phase-4 followup: propagate the pattern

The same race exists today on **5+ admin-write surfaces** with no concurrency control: `agreement_configs` (DRAFT edits), `position_overrides`, `wage_type_mappings`, `entitlement_configs`, and (pre-S21) `local_configurations`. None implement ETag/If-Match or any equivalent. ADR-017 establishes the pattern for `local_agreement_profiles`; a **Phase-4 hardening sub-sprint** should propagate it to the remaining admin-write surfaces uniformly. Recorded as an S21 carry-forward in SPRINT-21.md and as a Phase-4 candidate in ROADMAP.md.

### D3 — Resolution chain: closed pre-commit (Q9)

The resolution chain stays `central → position override → local profile`, matching `ConfigResolutionService.cs:69-129` and ADR-014's documented order. Profile overrides position overrides; position overrides override central. This is **not** an open question in S21.

`ConfigResolutionService` reads the profile by date: select the row where `effective_from <= @asOfDate AND (effective_to IS NULL OR effective_to >= @asOfDate)`. For each overridable field, NULL means "inherit central"; non-NULL replaces central. Position overrides are applied between central and profile lookup as today.

### D4 — Migration strategy: big-bang cutover (Q4)

The data audit (SPRINT-21.md "Data Audit (Deliverable #1)") confirmed:
- 3 seed rows, no failure modes exercised.
- No DB-backed test fixtures.
- No production data (system pre-production).

Big-bang cutover is therefore safe. Migration runs in a single transaction:

1. For each `(org_id, agreement_code, ok_version)` tuple in `local_configurations`, materialize a profile row populated from the most-recently-effective per-key row.
2. Drop `local_configurations` rows for `PlanningStartDay` and `ApprovalCutoffDay` with audit-log emission `{action: "DROPPED_INFORMATIONAL", reason: "Q6 deletion per ADR-017"}`.
3. Drop unknown-key rows with audit-log emission `{action: "DROPPED_UNKNOWN_KEY", reason: "key not in overridable schema"}`. **Whitelist source-of-truth (cycle 1 review resolution):** the migration's "known overridable keys" list is generated from the same compile-time source as the `local_agreement_profiles` schema columns (D1) — either by introspecting the table's column list at migration time or by a single shared const list. If a future schema migration adds a column, the migration's known-keys set automatically picks it up; if pre-S21 data contains a key that became overridable post-S21, that row is correctly classified as known. Deliverable #3 (migration plan) commits to the implementation mechanism.
4. After migration, `local_configurations` table becomes read-only (no writes; reads continue to deserialize for historical event-store replay until a separate cleanup sprint removes the table).

The migration test fixtures (Q11 / D11 below) synthesize the failure modes that seed data lacks: row collision, typo'd key, informational key, expired-but-active row, multi-row-per-key.

### D5 — API shape: replace existing per-row endpoints (Q7, Q10)

System is pre-production; no external consumers exist. The React frontend is the only consumer of `POST /api/config/{orgId}` and is being rebuilt anyway (D9 + frontend task). Clean break:

- **Removed:** `POST /api/config/{orgId}` (per-row write), `GET /api/config/{orgId}/local` (per-row list), `DELETE /api/config/{orgId}/{configId}` (per-row delete).
- **Added:**
  - `PUT /api/config/{orgId}/profile/{agreementCode}/{okVersion}` — profile-shaped write (full or partial delta). `RequireAuthorization("LocalAdminOrAbove")`. Requires `If-Match: "<currentProfileId>"` for supersession or `If-None-Match: *` for first creation (per D2.1). Returns 412 Precondition Failed on stale state; 400 with structured per-field errors on validation failure (D9a); 200 with the new profile on success.
  - `GET /api/config/{orgId}/profile/{agreementCode}/{okVersion}` — current-active profile read. `RequireAuthorization("EmployeeOrAbove")`. Returns `ETag: "<profileId>"` header for use as the next `If-Match` value.
  - `GET /api/config/{orgId}/profile/{agreementCode}/{okVersion}/history` — closed predecessors, ordered most-recent-first. `RequireAuthorization("EmployeeOrAbove")`. No ETag (history rows are immutable).

All endpoints invoke `OrgScopeValidator.ValidateOrgAccessAsync` before touching the repository (S6/S7 patterns, P7 enforced).

The PUT endpoint accepts a request body shaped as the profile's overridable subset; fields omitted from the request preserve their current value, fields explicitly set to `null` revert to inherit-central. Save-time validation runs (D9a alignment policy), the `If-Match` / `If-None-Match` precondition is checked inside the transaction, and either a new profile is created via close-then-insert or 400 / 412 is returned.

**D5 implementation note 2026-11-25 (the S148 wave-6 batch-A brief adjudication, ruling 8; plan O-22):** the sentence "fields omitted from the request preserve their current value" was never built. The PUT replaces the whole profile, which has been its contract since S21: an omitted member is stored as NULL, meaning "inherit central" for the four overrides and "not set" for the eighteen flex, office-hours and credit-basis settings (`src/Backend/StatsTid.Backend.Api/Endpoints/ConfigEndpoints.cs:125`, the route; the request's remark `:773-781`). The editor always sends its full state (`frontend/src/components/config/ProfileEditor.tsx:20-22`). A save that clears a value that was set is a real change, with its own audit row and event, never a silent no-op (`tests/StatsTid.Tests.Regression/Config/LocalProfileNewColumnsTests.cs`, `SameDaySave_ClearingASetNewSetting_IsNotANoOp`, ruling 15's clearing fact). *Why the whole-replace contract stays:* it is what every client already does, and a partial update would need a way to say "leave this alone" for each of 22 nullable members.

### D6 — Domain event shape: one event per save with delta payload (Q8a)

New event `LocalAgreementProfileChanged extends DomainEventBase`:

```csharp
public sealed class LocalAgreementProfileChanged : DomainEventBase
{
    public override string EventType => "LocalAgreementProfileChanged";

    public required Guid ProfileId { get; init; }
    public required string OrgId { get; init; }
    public required string AgreementCode { get; init; }
    public required string OkVersion { get; init; }
    public required DateOnly EffectiveFrom { get; init; }
    public required IReadOnlyDictionary<string, FieldChange> ChangedFields { get; init; }
    public required string ActorId { get; init; }
    public required string ActorRole { get; init; }
    public Guid? PrecedingProfileId { get; init; }  // null on first profile creation
}

public sealed record FieldChange(JsonElement Old, JsonElement New);
```

One event per save. `ChangedFields` carries per-field old/new pairs. `PrecedingProfileId` enables walking the supersession chain. `EventSerializer` registers the new type (event count 44 → 45).

Per-field decomposition into multiple events is rejected: profile-wide saves are atomic at the API; the audit unit should match the action unit.

**Transactional contract (cycle 1 review resolution; cycle 2 reverted, see footnote):** the goal is that the `LocalAgreementProfileChanged` event-store append, the audit-projection insert (D8), and the close-then-insert UPDATE+INSERT on `local_agreement_profiles` all participate in one atomic write so that a partial failure can never leave the audit committed without the event (or vice versa).

If a future architectural change moves the event store or audit projection to a different connection / different database, an `AuditState`-style outcome model (ADR-016 D10) becomes necessary. Document explicitly so the simplification doesn't quietly drift.

**Cycle-2 review footnote (S21 known limitation):** Cycle 1 implemented this contract by passing the caller's `NpgsqlConnection` + `NpgsqlTransaction` into a new `IEventStore.AppendAsync(conn, tx, …)` overload, calling it before `tx.CommitAsync`. Cycle 2 found that under `RepeatableRead` (the isolation level the profile UPDATE+INSERT requires for `SELECT FOR UPDATE` ETag concurrency), the event-store's `SELECT MAX(stream_version) FROM events WHERE stream_id = …` reads from the caller's snapshot — taken BEFORE any concurrent commit on the same stream becomes visible. Two admins racing the same profile would therefore both compute the same `stream_version` and the second commit would fail with a `(stream_id, stream_version)` UNIQUE violation, rolling back the entire save. The original "self-contained `AppendAsync` after `tx.CommitAsync`" shape avoids this because each call gets a fresh transaction and snapshot.

**Decision (S21 cycle 2)**: revert to the post-commit "best-effort" shape for S21. The residual partial-failure risk (process crash between `tx.CommitAsync` and `eventStore.AppendAsync`) is rare for a pre-production single-instance API. Track full atomicity restoration in **Phase 4 — Transactional outbox for event-store + state-change atomicity**: an `outbox_events` table written inside the profile transaction; a separate publisher drains the outbox into the canonical event store; same atomic guarantee without MVCC snapshot conflicts. Sibling task to D2.2's ETag-pattern propagation — both are part of the same hardening pass.

### D7 — Legacy event compatibility (Q8b)

`LocalConfigurationChanged` (existing per-row event):
- **Stops being emitted** after S21. The per-row API that emitted it is removed.
- **Stays registered** in `EventSerializer` indefinitely. Pre-S21 events in the event store remain readable by all consumers (replay, audit query, projection rebuild).
- **Stays present** in `src/SharedKernel/Events/`. Not deleted. Marked with an XML doc comment "post-S21: emission retired; deserialization preserved for pre-S21 event-store history."

ADR-002's append-only event-store invariant forbids rewriting existing events. Old events are historical artifacts; they describe the world as it was when the per-row API was the active write path.

### D8 — Audit projection shape: profile-shaped (Q14)

New table `local_agreement_profile_audit`:

```sql
CREATE TABLE local_agreement_profile_audit (
    audit_id      BIGSERIAL    PRIMARY KEY,
    profile_id    UUID         NOT NULL,
    action        TEXT         NOT NULL CHECK (action IN ('CREATED', 'SUPERSEDED', 'DEACTIVATED', 'MIGRATED_FROM_LEGACY')),
    delta_jsonb   JSONB        NOT NULL,  -- mirrors LocalAgreementProfileChanged.ChangedFields
    actor_id      TEXT         NOT NULL,
    actor_role    TEXT         NOT NULL,
    timestamp     TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX idx_local_profile_audit_profile ON local_agreement_profile_audit(profile_id);
```

**Action enum (Phase-1 review amendment, 2026-05-02)**: `MIGRATED_FROM_LEGACY` was added to the action enum so the migration runner (TASK-2106) can record the per-profile "synthesized from legacy rows" trace alongside the per-row drops it writes into `local_configuration_audit`. The original D8 spec listed three actions; the migration's audit needs a fourth distinct from `CREATED` so audit consumers can distinguish admin-initiated saves from migration synthesis.

**No `APPROVED` action** (forward-readable note for cross-table comparison): the legacy `local_configuration_audit` carries an `APPROVED` action because its domain has a separate approval role (per ADR-014's pattern). The new profile model has no approval state — D2's close-then-insert makes profile saves immediately effective; D5's `LocalAdminOrAbove` authorization is the gate, not a separate approval step. The asymmetry between the two audit tables' action enums is intentional and reflects the lifecycle simplification.

One audit row per save. `delta_jsonb` mirrors the event's `ChangedFields` shape — same data, two persistence sites (event store + projection), identical semantics. The audit row write is in the **same DB transaction** as the profile UPDATE+INSERT (the event-store append happens after `tx.CommitAsync` per D6's cycle-2 footnote; full atomicity tracked for Phase-4 hardening).

The legacy `local_configuration_audit` table (`init.sql:473-483`) stays for pre-S21 historical audit queries; after S21 it stops receiving new rows. No migration of old audit rows — they remain queryable in their original `(config_id, previous_value, new_value)` shape.

### D9 — Profile activation as first-class boundary source + save-time alignment validation (Q12)

The full Q12 option (d) decision: combine save-time validation with planner integration so every successful save produces a calculation-segment boundary that the planner can handle.

#### D9a — Save-time alignment validation

A new validator runs on the PUT endpoint before the profile is written. For each changed field, the validator looks up the field's alignment policy in a static map and validates the requested `effective_from` against it:

| Field | Consumer rule (documentation only) | Alignment policy enforced at save |
|-------|-----------------------------------|-----------------------------------|
| `WeeklyNormHours` | `NormCheckRule.WEEKLY` (window, aligned-window) | `effective_from` must be a Monday |
| `MaxFlexBalance` | `FlexBalanceRule` (cross-period, mergeable) | none |
| `FlexCarryoverMax` | `FlexBalanceRule` (cross-period, applied at ferieår — currently no rule directly consumes this field as input; it's read into `AgreementRuleConfig` by the rule pipeline but not classified by `IRuleClassificationProvider` today) | none |
| `MaxOvertimeHoursPerPeriod` | `OvertimeGovernanceRule.MaxOvertime` (period, mergeable) | none |
| `OvertimeRequiresPreApproval` | `OvertimeGovernanceRule.PreApproval` (period, mergeable) | none |

**Implementation: static const map, no runtime provider dependency** (cycle 1 review resolution). The alignment policy is a static `IReadOnlyDictionary<string, Func<DateOnly, ValidationResult>>` declared in `StatsTid.SharedKernel.Models.LocalAgreementProfile.AlignmentPolicies` (or similar single-file location). The validator looks up the field name and invokes the function. **No `IRuleClassificationProvider` dependency in the Backend.Api PUT handler** — Backend.Api doesn't have the provider in DI today (the provider lives in Payroll Integration), and adding it would expand the dependency graph for no functional gain. The static-data approach is sufficient because (a) only `WeeklyNormHours` has an alignment requirement today, (b) the alignment-rule-by-field is design-time-known data (it's a property of which rule consumes the field, not a runtime computation), and (c) the dictionary is open for extension: future overridable fields with alignment requirements add a single entry.

**Note on the consumer-rule column:** the table documents which rule classification each field maps to, for forward-readers tracing the design rationale. It is **NOT** runtime data — the validator never reads the classification at save time. Two of the rows (`FlexCarryoverMax`, the field's behavior described in `OvertimeGovernanceRule.PreApproval`) are forward-looking: no rule currently registered with `RuleRegistry` (S20 TASK-2006) directly consumes them as input today. The "no alignment" entry is correct because no aligned-window rule reads them; if a future rule does, the static map gains an entry and `RuleClassification` adds the rule.

**Scope: DateOnly-only.** Today's signature `Func<DateOnly, ValidationResult>` accepts only a date. If a future overridable field requires timestamp-level alignment (e.g., effective at midnight Copenhagen time), this signature must widen to accept a richer context (perhaps the raw write payload). For S21 scope this is forward-looking; **the static map's extensibility is bounded to date-aligned constraints**. Document explicitly so the ADR doesn't claim architectural extensibility it doesn't have.

**Error payload convention:** misaligned saves return 400 with a structured per-field error of the form `{ field: "WeeklyNormHours", code: "NOT_MONDAY_ALIGNED", nearestValid: ["2026-05-04", "2026-05-11"] }`. Codes are English; the frontend translates to Danish via existing i18n infrastructure (ADR-011). Dates are ISO-8601 `yyyy-MM-dd`.

#### D9b — Planner integration

`StatsTid.SharedKernel.Segmentation` gains:
- `BoundaryCause.LocalProfileActivation` enum value.
- `BoundarySources.LocalProfileActivations` field (a list of `(DateOnly EffectiveFrom, Guid ProfileId)` records).

`PeriodPlanner.Plan` detects boundaries from `LocalProfileActivations` exactly as it does for `OkTransitions`. The new `BoundaryCause` slots into `BoundaryDetector.OrderedCauses` between `AgreementConfigPromotion` and `PositionOverrideEffective`. **Rationale**: `LocalProfileActivation` ranks **above** `PositionOverrideEffective` because a profile change is org-wide whereas a position override scopes per-employee-position; org-wide scope is more impactful and should attribute the segment in tie-breaks. It ranks **below** `OkTransition` and `AgreementConfigPromotion` because both have agreement-wide product-level meaning that subsumes a single org's local profile change occurring on the same day.

Final `OrderedCauses`: `OkTransition > AgreementConfigPromotion > LocalProfileActivation > PositionOverrideEffective > EuWtdRulesetVersion`.

Because D9a guarantees that any profile changing `WeeklyNormHours` has `effective_from` on a Monday, the planner-produced segments around such a boundary always align with `NormCheckRule.WEEKLY`'s window. The aligned-window rule's `RejectIfMultipleSegments` merge strategy is never violated by a profile activation. Mergeable fields' rules merge their per-segment results via the strategies they already declare.

#### D9c — Hydration shim extension

`PeriodCalculationService.BuildPlanForLegacyCallers` (the private method used by the S20 `[Obsolete]` `CalculateAsync(profile, entries, …)` shim — it hydrates `BoundarySources` from production data) is extended:
- Pre-existing: hydrates `OkTransitions` from `OkVersionResolver`.
- New: hydrates `LocalProfileActivations` from `local_agreement_profiles` via a SELECT keyed on `(org_id, agreement_code, ok_version)` constrained to `effective_from > @periodStart AND effective_from <= @periodEnd` (boundaries strictly inside the period; the profile active on `periodStart` is the segment-1 starting state, not a boundary). With D1's lifecycle simplification (no `is_active` column), there is no boolean filter — `effective_to` is the single signal, and the SELECT additionally filters `effective_to IS NULL OR effective_to >= @periodStart` so closed predecessors don't introduce phantom boundaries inside the current calculation period.

**S145 notes (2026-10-15; rulings R-20, R-30, R-31; TASK-14519, merged `8367862`).** *End-exclusive (R-31).* Since ADR-018 D8 a row's `effective_to` is exclusive, so the predecessor filter is `effective_to IS NULL OR effective_to > @periodStart`: a row closed on the period start ended before it. The `>=` written above predates that convention (`LocalAgreementProfileRepository.cs:101-104, :120`). *The key (R-20, R-30).* The lookup's `org_id` and `agreement_code` now come from the employee's dated record, and its `ok_version` from the date (ADR-003), per (agreement, OK version) interval of the month, not from the request body. The record is read on the interval's first day, or on the first employment start inside it when the employee is not employed that day; consecutive intervals with an unchanged key are asked once, as one run whose first day is excluded as the period start is (`PeriodCalculationService.cs:1956-2025`, `:2037-2074`) *(precision added S145 Step 7a, N-5)*. The organisation is the live `users.primary_org_id` joined onto the dated row, so the key is dated in agreement and OK version and live in organisation (QUAL-206). The request's `OrgId` is no longer read, and the "no org → no profile boundaries" contract below keeps its meaning with the record's org.

This is a partial extension of the deferred S20 carry-forward (non-OK boundary hydration). Agreement-config promotions, position-override effective dates, and EU-WTD ruleset transitions remain on the carry-forward list — they don't enter S21 scope.

**Layering precedent (cycle 1 review resolution):** PCS (Payroll Integration) reads `local_agreement_profiles` directly via `LocalAgreementProfileRepository`, extending the precedent set by `WageTypeMappingRepository` (S20 wave 1 — PCS already crosses the Payroll → Infrastructure storage boundary for wage-type lookup). Moving `BuildPlanForLegacyCallers` into Infrastructure would force PCS into a layer above its current home, which is a larger architectural change without product-level driver. The smaller cross is preferred. Future readers comparing the WTM and profile-activation reads should note both are deliberate, parallel choices — not accidental layer violations.

**`OrgId` contract (cycle 1 review resolution):** the shim hydrates `LocalProfileActivations` only for callers whose `EmploymentProfile.OrgId` is non-null. Profile-less callers (test fixtures or pre-existing internal use that doesn't bind employees to orgs) see an empty `LocalProfileActivations` list — no boundaries from this source. This is the intended behavior: no org means no profile-keyed lookup is possible. D11's hydration-shim test asserts this contract (a profile-less calling shape produces zero `LocalProfileActivation` boundaries even when the DB has profiles for other orgs).

### D10 — Replay back-compat for pre-S21 manifests (Q13)

Pre-S21 `SegmentManifest`s do not carry `LocalProfileActivation` boundaries (the boundary cause didn't exist) and do not carry local-config snapshots (per ADR-016 D5b — local-config wasn't in the snapshot-at-calculation set; it was effective-dated at the per-row level).

ReplayAsync(manifestId) on a pre-S21 manifest:
1. Reconstructs the original segmentation from the manifest's stored segments.
2. Re-evaluates rules against the reconstructed plan.
3. Inside, `ConfigResolutionService` reads the post-migration `local_agreement_profiles` table by date.

For seed data (no row-collision), post-migration profile resolution returns the same effective values as pre-migration per-row resolution at the same date. **Replay determinism holds.**

For pre-S21 data with row-collision (the case where multiple `is_active=true` rows had the same key with different `effective_from`), migration picks the most-recently-effective row. Replay's new resolution sees only the picked row; if the original calculation resolved an earlier collision row, the replay diverges.

S21 ships with the documented contract: **pre-S21 manifests are best-effort replayable.** Forward calculations after S21 are fully deterministic. The system is pre-production; no audit-of-record manifests exist. If a future sprint requires stronger guarantees, the path is to snapshot local-config at calculation time during the migration window — option (b) extended in the original Q13 framing — not pursued in S21.

**S145 amendment (2026-10-15, TASK-14513; ADR-016 D10, S145 amendment) — the best-effort contract above is superseded.** In plain terms: a replay no longer re-resolves any of the employee's inputs (the Rule Engine still resolves its configs, guarded by the fingerprint check, and payroll re-reads the dated wage-type mapping; corrected S145 Step 7a), so the question this decision answered (how faithfully a pre-S21 manifest can be re-resolved) no longer arises. Since S145 every calculation freezes its inputs (the employment pieces, the settlement cutoff, the opening flex balance, and the event ids and digests of the hours rows) and records the Rule Engine's fingerprint of the agreement configs it resolved, plus the arithmetic marker. `ReplayAsync(manifestId)` re-runs on those and refuses by name when anything no longer matches. So steps 1–3 above no longer describe replay. Step 3 never happens: payroll's arithmetic never reads a local agreement profile at all, because the Rule Engine resolves configs from (agreement, OK version, position) (QUAL-204). Replay's one configuration read is the dated wage-type mapping (`wage_type_mappings`): each line is looked up with its segment's frozen key at the segment's start, exactly as the forward run did (`PeriodCalculationService.cs:3924-3926` → `PayrollMappingService.cs:60-61`). Mapping edits must be dated today (`WageTypeMappingEndpoints.cs:105-121`, `:424-442`), so the rows a past period was mapped with never change, with one narrow exception recorded in ADR-016 D10 (a segment that starts on or after the day of a mapping edit) *(corrected S145 Step 7a, W-2; this sentence said replay reads no configuration table)*. And a manifest written before S145, every pre-S21 manifest among them, carries no frozen inputs and is refused (`replay-manifest-without-frozen-inputs`), not replayed best-effort. None exists (reseed, don't migrate). A local profile still reaches a replay in one way only: its activation dates can be boundaries in the frozen segments, which `PeriodPlanner.FromManifest` reconstructs as stored.

### D11 — Test strategy: committed minimum matrix (Q11)

All categories pre-committed as IN. Counted floor: **17 new tests** after cycle 1 review additions (D9c hydration, D2 no-scheduled-future, D7 no-emit-legacy, D2.1 ETag/If-Match conflict).

| Category | Scenarios (counted floor) | Test file |
|----------|---------------------------|-----------|
| Migration (regression, Docker-gated) | 5: multi-row-per-key collision; informational-key drop (`PlanningStartDay`); typo'd-key drop; expired-but-active row; one-row-per-overridable-key happy path | `tests/StatsTid.Tests.Regression/Config/ProfileMigrationTests.cs` |
| Uniqueness enforcement (regression, Docker-gated) | 2: concurrent-insert race surfaces a uniqueness violation; deactivation-without-supersession (`UPDATE SET effective_to = today` with no successor) leaves the partial-unique-index satisfied and a future re-creation is allowed | `tests/StatsTid.Tests.Regression/Config/ProfileUniquenessTests.cs` |
| NULL-as-inherit resolution (unit) | 3: NULL on every overridable column inherits central; non-NULL on one overridable column overrides central for that field only; NULL after a previous non-NULL save reverts to central | `tests/StatsTid.Tests.Unit/Config/ProfileResolutionTests.cs` |
| Audit emission (regression, Docker-gated) | 2: every profile mutation emits a `LocalAgreementProfileChanged` event with field-level delta; the audit projection table records the same delta in `local_agreement_profile_audit` | `tests/StatsTid.Tests.Regression/Config/ProfileAuditTests.cs` |
| Save-time alignment validation (unit) | 1: mid-week `WeeklyNormHours` save returns 400 with structured per-field error naming nearest valid Monday dates | `tests/StatsTid.Tests.Unit/Config/ProfileAlignmentValidatorTests.cs` |
| **Hydration shim** (regression, Docker-gated) — added cycle 1 | 1: with one profile whose `effective_from` falls inside the calculation period, `BuildPlanForLegacyCallers` produces a `BoundarySources` containing one `LocalProfileActivation` boundary; profile-less calling shape (no `OrgId` on `EmploymentProfile`) produces zero such boundaries even when the DB has profiles for other orgs | `tests/StatsTid.Tests.Regression/Segmentation/ProfileBoundaryHydrationTests.cs` |
| **No-scheduled-future negative** (regression, Docker-gated) — added cycle 1 | 1: PUT with `effective_from > today` returns 400 with structured error code `EFFECTIVE_FROM_NOT_TODAY_OR_PAST` | `tests/StatsTid.Tests.Regression/Config/ProfileScheduledFutureRejectionTests.cs` |
| **No-emit-legacy event negative** (regression, Docker-gated) — added cycle 1 | 1: a successful PUT against the new profile API emits exactly one `LocalAgreementProfileChanged` event and zero `LocalConfigurationChanged` events | `tests/StatsTid.Tests.Regression/Config/ProfileLegacyEventNonEmissionTests.cs` |
| **ETag / If-Match concurrency** (regression, Docker-gated) — added cycle 1 (D2.1) | 2: PUT without `If-Match` (when current open profile exists) returns 412; PUT with stale `If-Match` (current is `new1` after racing admin's commit, caller sent the predecessor) returns 412 with current state in body | `tests/StatsTid.Tests.Regression/Config/ProfileConcurrencyTokenTests.cs` |

Floor = 5 + 2 + 3 + 2 + 1 + 1 + 1 + 1 + 2 = **18 new tests**. ADR-017 commits to a **floor of 17** for headroom against last-minute removals; cycle 1 design adds 18 named scenarios. Tests above floor are documentation, not over-commitment.

(Original Q11 floor of 10 was set during plan review; cycle 1 ADR review added 7 more tests covering decisions that gained scenarios after the plan-review pass: alignment validation, hydration shim, no-scheduled-future, no-emit-legacy, and ETag concurrency. Each addition is traceable to a specific cycle-1 BLOCKER or WARNING.)

### D12 — Effect on adjacent ADRs

- **ADR-010 (merge-at-service-layer):** amended by ADR-017. The architectural invariant ("rule engine never loads local configs") stays. The data shape changes from per-key rows to a profile entity. ADR-010's "Consequences" section is implicitly superseded by ADR-017's D5 (API shape) and D6 (event shape).
- **ADR-014 (DB-backed agreement configs):** the partial-unique-index pattern (`UNIQUE WHERE effective_to IS NULL`) used here is the same pattern ADR-014 introduced for `agreement_configs` ACTIVE rows. Cross-reference for future readers.
- **ADR-016 (Temporal Period Handling):** augmented additively. `BoundaryCause.LocalProfileActivation` is a new value; `BoundarySources.LocalProfileActivations` is a new field. The classification inventory (D2) is unchanged — profile fields' consumer rules retain their existing `(span, splitBehavior, family)` triples; the planner just sees additional boundaries from a new source. ADR-016 D5b's snapshot-at-calculation set stays at three sources (wage-type-mapping, entitlement-policy, employee-profile); local-config is not added because it is now effective-dated at the profile level.

## Rationale

Priority alignment:

1. **P1 (Architectural integrity).** ADR-010's merge-at-service-layer invariant is preserved. The rule engine still receives a single `AgreementRuleConfig`; it has zero knowledge of profile vs. patch. The new entity lives in `Infrastructure` (`LocalAgreementProfileRepository`) and `SharedKernel.Models`.
2. **P3 (Auditability).** Profile-shaped events (D6) and audit projection (D8) match the unit of admin action. The event store is append-only; legacy events stay readable.
3. **P4 (OK version correctness).** Profile is scoped to a single OK version by schema; cross-version overrides are physically impossible. Q12's option (d) ensures profile activations interact with the planner's OK-transition handling correctly.
4. **P7 (Security).** Org-scope enforcement on the new endpoints (PUT/GET/`/history`) reuses `OrgScopeValidator` patterns (S6/S7); no change to authorization architecture.
5. **P9 (Usability).** The single-profile-editor admin UX (D5 + frontend task) replaces the patch-bag form. Save-time alignment validation (D9a) gives admins informative errors instead of silent runtime crashes.

The patch-bag merits considered and rejected:
- Per-row event granularity → rejected; profile-wide saves are atomic; one event matches one action.
- Per-field effective-dating independence → rejected; admin UX prefers "the profile changed on date X" over "MaxFlexBalance changed on X but WeeklyNormHours changed on Y"; no product driver exists for the latter.

## Implications

### For SharedKernel.Segmentation
- New `BoundaryCause.LocalProfileActivation` enum value.
- New `BoundarySources.LocalProfileActivations` field (`IReadOnlyList<(DateOnly EffectiveFrom, Guid ProfileId)>`).
- `BoundaryDetector` extended to detect this cause; tie-break order: `OkTransition > AgreementConfigPromotion > LocalProfileActivation > PositionOverrideEffective > EuWtdRulesetVersion`.

### For Backend.Api
- New endpoints under `/api/config/{orgId}/profile/{agreementCode}/{okVersion}`.
- Old per-row endpoints removed.
- New `ProfileAlignmentValidator` consumed by the PUT handler.

### For SharedKernel.Models
- New `LocalAgreementProfile` model (init-only, follows PAT-001).
- New `LocalAgreementProfileChanged` event (registered in `EventSerializer`).

### For Infrastructure
- New `LocalAgreementProfileRepository`.
- `ConfigResolutionService` rewritten to read profiles instead of per-key rows.
- `LocalConfigurationRepository` deprecated (kept for reads against pre-S21 historical data; no new writes).
- `BuildPlanForLegacyCallers` (in `PeriodCalculationService`) extended per D9c.

### For Frontend
- `ConfigManagement.tsx` rewritten as a profile editor view per `(org, agreement, OkVersion)`.
- Date-picker for `WeeklyNormHours` enforces Monday alignment.
- Read-only renderings for the 21 protected keys + central agreement fields.
- `useConfig.ts` hook reshaped to fetch profile + history.
- Visual / interaction polish remains a Phase-5 deferral.

### For Phase 4 ROADMAP
- "Versioned History for Non-Dated Boundary Sources" sub-sprints stay at three (wage-type-mapping, entitlement-policy, employee-profile). Local-config does NOT join the list — S21 retires it from ADR-016 D5b's snapshot-at-calculation carve-out and migrates it to per-profile effective-dating.
- The S20 carry-forward "non-OK boundary hydration in `BuildPlanForLegacyCallers`" is partially closed by D9c (profile activations now hydrate); agreement-config promotions, position-override effective dates, and EU-WTD ruleset transitions remain.
- **D2 close-then-insert window math (Step-7a carry-forward, 2026-05-03):** Step-7a Codex review fixed predecessor-close-at-`newProfile.EffectiveFrom - 1` (was UTC `today`). The residual edge case — `newProfile.EffectiveFrom <= predecessor.EffectiveFrom` produces a predecessor row whose `effective_to` precedes its `effective_from` — needs a **row-version column for ETag** (sibling to D2.2's ETag/If-Match propagation work; UPDATE in place rather than close-then-insert when dates match) AND **end-exclusive `effective_to` semantics** (sibling to D6's transactional-outbox sub-sprint; eliminates the `-1` arithmetic at the boundary). Cycles 3-9 of Step-7a explored a temporal-monotonicity guard + UPDATE-in-place path; both reverted because each layered fix produced cascading regressions (lost-update on profile_id-as-ETag, audit-shape drift, self-cycle on `PrecedingProfileId`, response/GET divergence on `CreatedBy/CreatedAt`). Sized correctly for Phase-4, not for cycle-fix discipline. Cycle 10 verified the cycle-1-only diff clean.

### For migration
- Migration runs in a single transaction over `local_configurations`.
- **Rollback policy: forward-only migration** (cycle 1 review resolution). Pre-cutover database backup is the rollback source for catastrophic post-migration issues; post-cutover writes are NOT reversibly transformable into the pre-S21 schema (`LocalAgreementProfileChanged` events describe profile-shaped writes that cannot losslessly decompose into per-row `LocalConfigurationChanged` writes). For a pre-production system with three seed rows, this is acceptable and honest. The earlier framing ("restore from event-store replay of `LocalConfigurationChanged` events into the pre-S21 schema") was misleading — the per-S21 events are profile-shaped, not per-row, and replaying them into the old schema would be a custom decomposition that doesn't exist as production code. Rejected.
- Pre-S21 `SegmentManifest`s become best-effort replayable per D10. *(Superseded S145: a manifest without frozen inputs, which is every manifest written before S145, is refused at replay; see D10's S145 amendment.)*

## Alternatives Rejected

For each open question that produced a closed decision, the rejected options:

- **Q1 (uniqueness):** strict `(org_id, agreement_code, ok_version)` rejected — loses history. `(org_id, agreement_code, ok_version, effective_from)` rejected — loses at-most-one-active invariant unless extra resolution logic disambiguates at read time. Partial-unique-index chosen for the same reasons ADR-014 chose it.
- **Q2 (effective-dating):** overlapping ranges with date-window selection rejected — incompatible with Q1's partial-unique-index choice. Scheduled-future profiles rejected for S21 — admin UX complexity without product driver; escape hatch documented (`daterange` exclusion constraint via `btree_gist`).
- **Q3 (lifecycle):** DRAFT/ACTIVE/ARCHIVED rejected — local profiles change rarely, no preview workflow.
- **Q4 (migration):** shadow-compare rejected — no production data to compare against. Dual-path resolution rejected — over-engineering for pre-production system with 3 seed rows.
- **Q5 (schema):** JSONB rejected — over-engineering for 5 fields. Normalized child table rejected — over-engineering for non-list values.
- **Q6 (informational keys):** options (a) "fold into profile" and (b) "separate `org_operational_settings` table" rejected — data audit confirmed zero non-rule-engine consumers. Option (c) deletion is no-regression.
- **Q7 (API):** add-alongside rejected — no production runway need. Versioned-payload evolution rejected — same reason.
- **Q8a (event):** per-field events rejected — artificial post-hoc decomposition.
- **Q8b (legacy event):** rewrite old events rejected — violates ADR-002 append-only invariant. Drop event type rejected — breaks deserialization of pre-S21 events.
- **Q9 (resolution chain):** closed pre-commit — no rejected alternative; existing chain stays.
- **Q10 (backwards compat):** redirect-with-shim rejected — no external consumers.
- **Q12 (planner integration):** option (a) "first-class boundary source without save-time validation" rejected — would 4xx mid-week `WeeklyNormHours` saves at calculation time. Option (b) "profile-stability assumption" was a coherent alternative — operationally simpler (no planner hydration extension; rule-classification compatibility automatic). Combined with D9a's save-time validation, it could refuse mid-period saves to preserve the `WeeklyNormHours` window invariant without 4xx-on-replay. The choice between (b) + save-time and (d) + save-time + planner integration is a UX-quality call: option (d) makes admin saves take effect immediately on the declared `effective_from` date for the **current** calculation period; option (b) defers them to the **next** period. The user's escalation to (d) was a deliberate immediacy preference. Option (c) "future work" rejected — same as (b) without commitment in writing. The cycle-1 review correctly noted this rejection rationale is UX-driven (not architecture-driven) — both (b) and (d) are architecturally sound; (d) wins on admin-experience grounds.
- **Q13 (replay back-compat):** option (a) "migrate historical manifests" rejected — manifests don't carry local-config snapshots, so there's nothing to rewrite. Option (b) "two-shape replay" rejected — requires preserving old per-row table indefinitely; bloats schema.
- **Q14 (audit projection):** option (a) "per-field audit rows" rejected — atomic-write-with-N-audit-rows mismatch. Option (c) "both transitionally" rejected — over-engineering for pre-production system.

## References

- [ADR-002](ADR-002-pure-function-rule-engine.md) — rule engine purity invariant (preserved by D1 schema and D9a static-data design — Backend.Api never imports `StatsTid.RuleEngine`).
- [ADR-010](ADR-010-local-config-merge-at-service-layer.md) — merge-at-service-layer invariant (preserved); data shape (amended).
- [ADR-014](ADR-014-agreement-configs-database-backed.md) — partial-unique-index pattern shape reused; predicate divergence (`status='ACTIVE'` vs `effective_to IS NULL`) noted in D1 with rationale.
- [ADR-016](ADR-016-temporal-period-handling.md) — `BoundarySources` extended additively; D2 classification inventory unchanged; D5b snapshot-at-calculation set unchanged.
- [SPRINT-21.md](../../sprints/SPRINT-21.md) — analysis-phase deliverables (data audit, this ADR, migration plan, task decomposition); ADR review (cycle 1) findings + resolutions.
- [docker/postgres/init.sql](../../../docker/postgres/init.sql) — `local_configurations` table (`:449-470`), `local_configuration_audit` table (`:473-483`), seed rows (`:629-633`).
- [src/Infrastructure/StatsTid.Infrastructure/ConfigResolutionService.cs](../../../src/Infrastructure/StatsTid.Infrastructure/ConfigResolutionService.cs) — current resolution chain (lines 69-129); `ProtectedKeys` set (lines 24-47); informational-keys log-and-skip (lines 255-258).
- [src/SharedKernel/StatsTid.SharedKernel/Segmentation/BoundaryDetector.cs](../../../src/SharedKernel/StatsTid.SharedKernel/Segmentation/BoundaryDetector.cs) — `OrderedCauses` (extended by D9b).
- [src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs](../../../src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs) — `BuildPlanForLegacyCallers` (extended by D9c).

## S147 note (2026-10-29) — ADR-043 amends this ADR

**In plain words.** The local profile becomes the home of each institution's own flex rules, and it will change pay. ADR-043 (ACCEPTED 2026-10-29) decides, for S148 to build:
- **Typed, dated, audited flex columns on the profile** (ADR-043 D6): the settlement period, the cap-test period, the plus, minus and daily credit caps, the action above the cap, the leaving action, office hours (a clock window per weekday) and the paid-absence credit basis, resolved for each day and frozen into the calculation's manifest *(corrected 2026-11-25: frozen with their first reader, in S149. S148 stores, validates and audits them and freezes none, because nothing reads them yet; the S148 wave-6 batch-A brief adjudication, ruling 9; see D1's note of this date)*. Not `local_configurations`, which this ADR retired, and not a third table. The dormant `flex_carryover_max` retires or becomes the cap-test period's form. (The S148 build input proposes that the legacy `max_flex_balance` column and its resolver branch retire when the new plus-cap column is mapped; S148's refinement decides.)
- **A customary-days table beside the profile** (ADR-043 D9): an institution's paid days off and closure days, dated and audited, because they are a list of days, not a value.
- **`overtime_requires_pre_approval` retires** (ADR-043 D3): every overtime hour now needs a decision, so an optional switch has no meaning. `max_overtime_hours_per_period` survives only as an optional warning over decided hours.
- **The `weekly_norm_hours` override and D9a's Monday alignment rule lose their premise** under ADR-043 D1's monthly norm, since no sampled agreement changes the norm's hours. Retiring them is an expert question (ADR-043 provisional item 18), not decided here.
- **A local profile changes pay** (QUAL-204, answered by ADR-043 D12): payroll reads the profile in force on each day, not the current one.

Built in S148's config stage (the columns, the table, the editor) and stage 1 (their pay effect).

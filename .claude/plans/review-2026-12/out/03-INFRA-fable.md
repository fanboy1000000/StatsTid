reviewed-by-model: claude-fable-5-2

### INFRA-1: Write the audit row when a reporting-line change is saved, not at the next Backend restart
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH (audit trail; a family of events, not one site)
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** "Who changed whose manager, and when" is absent from the audit screen until the Backend is next restarted. The event is stored, so nothing is lost, but the audit view (the `audit_projection` read table) is silently incomplete in between. Nothing in the code stops a new event type from landing in the same state.
- **Concrete case:** HR assigns Anna a new manager through the reporting-line POST. `ReportingLineAssigned` and `ReportingLineSuperseded` are enqueued with `EnqueueAsync`, which discards the outbox id, so no `audit_projection` row can be written in that transaction. Both types have registered audit mappers, so the only writer of their rows is `AuditProjectionBackfillService`, which runs once per start. The audit GET shows nothing for the change until a restart. Second case: on a fresh database the start-up seeder enqueues `UserOrganisationSeeded`, then the audit backfill reads `events`, which is still empty because the outbox publisher only starts at `app.Run()`. Those rows appear on the second boot, although the comment above the seeder says the backfill "projects the seed events".
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/ReportingLineEndpoints.cs:244,263,467,766,785,930,1271,1624-1693`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:1508,2784`
  - `src/Backend/StatsTid.Backend.Api/Program.cs:355-361` (mappers registered), `:600-603` (the wrong comment), `:641`
  - `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionBackfillService.cs:105-116`
  - `src/Infrastructure/StatsTid.Infrastructure/UserOrganisationBackfillSeeder.cs:93`
- **The change:**
  - Preferred: let `OutboxPublisher` write the audit row (mapper registry, `ON CONFLICT (event_id) DO NOTHING`) in the transaction that copies an event to `events`. Every mapped event then gets its row within a poll, and inline rows stay as they are.
  - Alternative: one `EnqueueWithAuditAsync` helper, plus an architecture test that fails when a type with a `RegisteredAuditEventType` is enqueued through plain `EnqueueAsync`.
  - Either way: correct the `Program.cs:600-603` comment and add the three reporting-line events to `docs/operations/audit-projection-catalog.md`, which has no row for them.
- **Size:** M
- **Register status:** NEW (the catalog documents backfill-only for `UserOrganisationSeeded` alone, row at `:149`).

### INFRA-2: Stop the start-up rebuild from overwriting a vacation day's recorded value with an older revaluation
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH (vacation-day count; the rebuild degrades a correct value)
- **Invariant or trade-off touched:** Domain correctness; Auditability (rebuild equals live state)
- **Why it matters, in plain words:** Each absence row stores how many vacation days it consumes (`feriedage`), and a profile change can revalue it. At every start the rebuild re-applies every published revaluation to rows that already exist, with no "only if newer" check. If the newest revaluation has not yet been copied to the permanent log, the row is set back to the older value while the balance keeps the newer one.
- **Concrete case:**
  1. Anna has a future vacation day A. HR sets her fraction to 0.8: revaluation R1 (A = 0.8) is published.
  2. HR corrects it back to 1.0: R2 commits (A = 1.0, `used` + 0.2) into the outbox.
  3. The Backend stops before the publisher copies R2 (poll is 250–1000 ms; indefinitely if the employee's stream is quarantined).
  4. On start, the backfill runs before the publisher, reads `events` (R1 only) and runs `UPDATE absences_projection SET feriedage = 0.8 WHERE event_id = A`.
  5. Row says 0.8 and the balance says 1.0. Everything that sums the rows now reads 0.8: the created-row seed, the settled-year pending figure (`Σ rows − used`) and a settlement valuing the year. It heals only at a later restart after R2 is published.
- **Where:**
  - `src/Infrastructure/StatsTid.Infrastructure/ProjectionBackfillService.cs:237-241,581-607` (unguarded update)
  - `src/Infrastructure/StatsTid.Infrastructure/EntitlementBalanceRepository.cs:273-294` (the live write)
  - `src/Backend/StatsTid.Backend.Api/Program.cs:622` (runs before the hosted publisher)
  - Contrast: the work-time upsert in the same file is guarded by `outbox_id <=` (`:264`).
- **The change:** Give the replay the same guard the work-time projection has. Either store the outbox id of the revaluation that last set `feriedage` and update only when the replayed one is not older, or apply replacements only to rows this run inserted. Add a regression fact beside `Adr032BackfillFeriedageTests`: populated table, newer live value, older published revaluation, value survives. Today's only fact for the replacement path is the from-empty case (`:114`).
- **Size:** S–M (a column plus a guard, or the insert-set variant with no schema change)
- **Register status:** KNOWN-BUT-CHANGED QUAL-274. That row covers the from-empty rebuild and states "Populated tables are safe: the start-up rebuild only adds missing rows". That sentence is wrong for revaluations.

### INFRA-3: Record an audit-log row when a request ends in an unhandled exception
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** The request log (`audit_log`) is meant to hold every non-health request, failures included. A request that crashes leaves no row, so the failures you most want to trace are the ones missing.
- **Concrete case:** A Skema save hits one of the deliberate "broken invariant" throws (`TimeEntryProjectionRepository.RetireSkemaCellAsync`, `:155-157`) and the request answers 500. In `AuditLoggingMiddleware.InvokeAsync`, `await _next(context)` (`:38`) is outside the `try`, so the exception skips the row-writing block. No exception-handling middleware sits above it in either host.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/Security/AuditLoggingMiddleware.cs:38-65`; pipeline order at `src/Backend/StatsTid.Backend.Api/Program.cs:658-661` and `src/Integrations/StatsTid.Integrations.Payroll/Program.cs:229-238`.
- **The change:** Wrap `_next` in try/catch, write the row with status 500 and result "failure", then rethrow. Add a fact with a throwing endpoint that asserts one row. Decide deliberately whether a client-cancelled request gets a row.
- **Size:** S
- **Register status:** NEW. The existing row citing `AuditLoggingMiddleware.cs:61-65` is about the log line of a dropped entry having no fields, a different defect.

### INFRA-4: Make the two start-up rebuilds cost what is missing, not the whole history
- **Priority:** P2
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Shipping cadence and usability (start-up time); integrity of the start gate
- **Why it matters, in plain words:** Before the Backend serves anything, both rebuilds load every matching event since day one into memory and send at least one statement per event, in one transaction. Start-up time grows with the system's age and is invisible in a demo database.
- **Concrete case:** With 500,000 stored events, the audit backfill selects nearly all of them (about 70 event types have mappers, so the type filter narrows almost nothing) and issues 500,000 inserts that all conflict. The projection backfill then issues one or two statements per registration, clear and revaluation. Every restart pays this before the first request.
- **Where:**
  - `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionBackfillService.cs:94-116,154-171,186-259` (the comment at `:94-101` calls the type filter the fix for the full scan, which no longer holds)
  - `src/Infrastructure/StatsTid.Infrastructure/ProjectionBackfillService.cs:176-189,370-385,409-607`
- **The change:** Audit: select only events with no projection row (anti-join on `event_id`) and insert set-wise. Projections: skip events whose row exists; INFRA-2's guard makes this safe for revaluations. Log elapsed time and counts at start. Correct the `:94-101` comment.
- **Size:** M
- **Register status:** NEW. The F-series sweep excluded "backfill and rebuild code" by method (`docs/operations/performance-finding-register.md:58`), so this was never examined.

### INFRA-5: Replace the manifest rebuild's false SERIALIZABLE guarantee with a real pre-check
- **Priority:** P3
- **Kind:** doc drift (a wrong comment asserting a guard) with a small risk behind it
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability (segment manifests are the frozen proof of a pay calculation)
- **Why it matters, in plain words:** The rebuild tool empties `segment_manifests` and refills it from the event log. Its comment promises that a concurrent write makes it fail loudly rather than lose a row. PostgreSQL only detects such conflicts between SERIALIZABLE transactions, and the publisher runs READ COMMITTED, so the promise does not hold. An operator trusting it can drop a manifest row, and a replay of that month then refuses.
- **Concrete case:** Payroll commits a manifest (projection row plus outbox row). Before the publisher copies the event, an operator runs the rebuild. TRUNCATE removes the row, the replay cannot restore it from `events`, the transaction commits with no 40001, and nothing rebuilds it later.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/SegmentManifestProjectionRebuilder.cs:24-39,204-210`; publisher isolation at `src/Infrastructure/StatsTid.Infrastructure/Outbox/OutboxPublisher.cs:265`.
- **The change:** Inside the rebuild transaction, refuse to run while any unpublished `SegmentManifestCreated` row sits in `outbox_events`. Rewrite the concurrency paragraph to say what actually protects the table, and mirror it in `docker/postgres/scripts/rebuild_segment_manifests.sql`.
- **Size:** S
- **Register status:** NEW (QUAL-002 and the F-register row for this file cover other things).

### INFRA-6: Take the direct event-store append out of the production interface
- **Priority:** P3
- **Kind:** simplification / risk
- **Severity:** LOW–MEDIUM (misleads a future change)
- **Invariant or trade-off touched:** Integration isolation & delivery (the outbox is the only write path); Architectural integrity
- **Why it matters, in plain words:** `IEventStore.AppendAsync` writes straight to the permanent log, bypassing the outbox, and picks the next version by reading the maximum without a lock. Production never calls it, but it sits on the main interface where the next contributor will find it. Tests seed through it, which creates events with no outbox row, a state production cannot produce.
- **Concrete case:** (unproven in production; no caller under `src`.) Two concurrent `AppendAsync` calls on one stream both read `MAX(stream_version) = n` and one fails on `UNIQUE (stream_id, stream_version)`. A run with two parallel appends would prove it. The test-seeding point is confirmed: `tests/StatsTid.Tests.Regression/Settlement/SettlementEmitterFixture.cs:187,402,447,474`.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/PostgresEventStore.cs:44-86,200-224`; `src/SharedKernel/StatsTid.SharedKernel/Interfaces/IEventStore.cs:7,9`; `docs/knowledge-base/decisions/ADR-018-transactional-outbox-and-row-version-optimistic-concurrency.md:169` (cites it as the pattern).
- **The change:** Move `AppendAsync` to a test-support helper, or mark it test-only with an architecture test that no `src` code calls it. Have fixtures seed through outbox plus publisher where the outbox row matters. Remove or rename `ReadAllAsync`: its `fromPosition` is an OFFSET, not a `global_position`.
- **Size:** S–M
- **Register status:** NEW for `AppendAsync`. `ReadAllAsync` is KNOWN in the F register (accepted as bounded); that row is correct, only the parameter name misleads.

### INFRA-7: Give backfilled audit rows the organisation the person belonged to at the time
- **Priority:** P3
- **Kind:** risk (unproven)
- **Severity:** MEDIUM if proven
- **Invariant or trade-off touched:** Security & access control (who sees an audit row); Auditability
- **Why it matters, in plain words:** A backfilled audit row's organisation decides which local admins can see it. The backfill takes it from the person's organisation today, not on the day of the event, although organisations have been dated since S148. After a transfer, an old event could show under the new organisation and vanish from the old one.
- **Concrete case:** (unproven.) Event for employee E in organisation A; E moves to B; the row is first written by backfill (the INFRA-1 family, or a mapper added later); `ResolveTargetOrgId` returns B. It also looks only for properties named `OrgId` or `PrimaryOrgId`, while reporting-line events carry `OrganisationId`. Proof needed: which backfill-only mappers take their target from `ctx.ResolvedTargetOrgId` rather than the event's own field.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionBackfillService.cs:277-317`.
- **The change:** Resolve from `user_organisations` as of the event's date and recognise `OrganisationId`. If INFRA-1 moves projection to publish time, this path only serves true history and can be decided then.
- **Size:** S
- **Register status:** NEW

### INFRA-8: Remove retired leftovers whose "kept because" comments have expired
- **Priority:** P3
- **Kind:** simplification (with wrong comments)
- **Severity:** LOW
- **Invariant or trade-off touched:** Architectural integrity (readability of the dated-write core)
- **Why it matters, in plain words:** A few members are kept alive by comments that were true for one wave in S141 and are not true now. They make the dated-write router look as if it still refuses future dates.
- **Concrete case:**
  - `TemporalWriteCase.RejectedFutureDated`, `TemporalWriteRejection.FutureDated` and `IsFutureDated` are documented as kept because "deleting it this wave would break a test file owned by a sibling task in a different worktree". That wave is long merged.
  - The test file still carries "GREEN once TASK-14102 removes that guard" comments on tests that now pass.
  - `ConfigResolutionService` takes a `LocalConfigurationRepository` it stores and never reads.
  - `ReadLatestOfTypeAsync` and `ReadLatestOfTypePerStreamAsync` have no production caller.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/Temporal/TemporalWriteRouter.cs:100-110,248-249,370-385,431-434,446-452`; `tests/StatsTid.Tests.Unit/Infrastructure/TemporalWriteRouterTests.cs:52-61,80,94-96,123,607`; `src/Infrastructure/StatsTid.Infrastructure/ConfigResolutionService.cs:110-116,127`; `src/Infrastructure/StatsTid.Infrastructure/PostgresEventStore.cs:113-198`.
- **The change:** Delete the three retired router members and their tests' stale comments. Drop the unused constructor parameter and fix the one Unit fact that passes it. Decide keep-or-delete for the latest-of-type reads.
- **Size:** S
- **Register status:** NEW (below the Medium floor; batch with the next tidy).

**Coverage, declared.**
- Read in full: the event store and serializer, both start-up backfills, the audit projection and audit-log repositories and middleware, the three hours projections' write paths, the entitlement balance repository, the dated-write router, the pay-inputs lock, the config resolution service and the manifest rebuilder.
- Read in part: `AgreementConfigRepository`, `PositionOverrideRepository`, `SettlementCloseService`, `DelegationExpiryService`, `ApprovalPeriodRepository` (lock and isolation sites only), `OvertimeBalanceRepository`.
- Not read: the large settlement, reporting-line, employee-profile, worklist and HR-follow-up repositories beyond a lock/isolation census, and `OrgScopeValidator` (left to the security slice).
- Nothing was executed; every case above is from code reading.
- Checked and found sound: Copenhagen business dates (no wall-clock date reads in the slice), the serializer coverage test, and the Skema supersession and work-time replay guards.
- Deliberately not re-reported: QUAL-271 and QUAL-272.

slice-summary: 8 suggestions (P1 0, P2 4, P3 4); the one thing to do first: Write the audit row when a reporting-line change is saved, not at the next Backend restart

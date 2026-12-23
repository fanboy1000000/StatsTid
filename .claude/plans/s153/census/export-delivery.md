**S153 census: monthly export and delivery (QUAL-306, QUAL-258), read at HEAD `83779d31`**

In plain words: the export first records the month as sent, which locks it, and only then writes the message and sends it, once. Nothing ever sends it again. A repeat of a month that has pay lines is refused as "different content".

`P/` = `src/Integrations/StatsTid.Integrations.Payroll/`, `T/` = `tests/StatsTid.Tests.Regression/`. Nothing was run and no database was touched. "(inferred)" marks what I reasoned but did not read in code.

## 1. The export today: `POST /api/payroll/calculate-and-export` (`P/Program.cs:249`, LocalAdminOrAbove)

**Checks that write no payroll data** (the audit middleware still logs the request):
- Org scope, 403 (`Program.cs:286-296`).
- Hours or an opening balance in the body, or a period that is not a whole month, 400.
- No employed day in the month, 422.
- No approval or not APPROVED, 403 (`:329-341`).
- Approver is the sender or the employee, 409.
- Typed time entries, 422.

**Transaction A, the calculation's proof** (`:380`):
- Writes the `segment_manifests` row and two outbox events, committed at `P/Services/PostgresSegmentManifestStore.cs:151`.
- It commits before the export starts, and it commits again on every repeat.

**Transaction B, the lock** (`P/Services/PayrollExportService.cs:189`, READ COMMITTED, `:285-464`):
1. Shared pay-inputs lock (`:300`).
2. Per-employee lock `payroll-ledger-{id}` (`:307`).
3. Flex recheck and pay-inputs recheck (`:315-329`).
4. Approval row `FOR UPDATE` (`:335`).
5. `INSERT payroll_export_records … ON CONFLICT DO NOTHING` (`:373`). The row is the lock.
6. If new: `PayrollExportGenerated` to `outbox_events` (`:416`) and the audit projection row (`:425`).
7. If it already exists: compare hash, then flex (`:433-459`).
8. Commit (`:463`).

A repeat no-op, a zero-line month and an untracked record-less month send nothing (`:468-482`).

**After the commit, with no transaction around it** (`:485-507`):
- Autocommit `INSERT outbox_messages ('payroll', 'pending')` (`:486`, `:874-895`).
- `POST {MockPayroll}/api/payroll/receive` (`:491`).
- A separate autocommit status update (`:494` or `:504`).

**Where the month ends up locked with nothing sent, or with the wrong delivery state:**

| # | Point | Result |
|---|---|---|
| a | The commit at `:463` succeeds on the server but the answer is lost (inferred) | Locked, no message |
| b | The process stops between `:463` and `:486` | Locked, no message |
| c | The caller disconnects there (the request's `ct` is passed to the insert), or the insert fails | Locked, no message, no answer or 500 |
| d | The process stops after `:486`, before the status update | `pending` forever |
| e | The receiver answers non-2xx (`:492-494`) | `failed`, **`error_message` NULL**, 422 |
| f | The POST throws, including the HttpClient default 100 s timeout (default inferred) | `failed`, 422 |
| g | The caller disconnects during the POST. The catch's update uses the same cancelled `ct` (`:504`) | Stays `pending`, 500 |
| h | The POST succeeded but the `delivered` update at `:494` throws. It is inside the `try` | Marked `failed` although the receiver has it |

The input's description still holds after S152. Its line numbers `:463`, `:486`, `:494-507` and `:476-482` are unchanged. S152 changed payroll elsewhere (`Program.cs`, mapping, calculation, a new 422 for missing pay codes), not `PayrollExportService`'s delivery.

## 2. Callers and answers

**Product callers: none found.**
- No frontend screen, backend service, orchestrator or tool calls the export.
- The frontend only pings `/health` (`frontend/src/pages/HealthDashboard.tsx:15`).
- `WorklistList.tsx:393` names `/recalculate` as text.
- `/export-corrections` (`Program.cs:839`) has **no caller and no test** anywhere in `src`, `tests`, `tools` or `frontend/src`.

**Answers the route can give:**

| Status | Cause | Locked? |
|---|---|---|
| 200 | Exported, no-op, zero-line or untracked (`:596`; flex note `:594`) | Yes, except record-less |
| 400 | Body hours, opening balance, period | No |
| 401/403 | Auth, scope, not approved | No |
| 409 | `payroll-four-eyes`, `payroll-export-conflict` (`:552-569`), ledger and prior-month kinds (`:1123-1133`), `payroll-inputs-changed` | No new lock. A conflict means one already exists |
| 422 | Planner, record gap, config not in force, missing pay codes, typed entries, no employed day, `result.Success=false` (`:474`) | No |
| 422 | **Delivery failed**, "Calculation succeeded but payroll export failed" (`:571-585`) | **Yes** |
| 503 | Rules, config, recording config, manifest | No |
| 500 | Unhandled, including rows b, c, g above | Possibly |

**Test and smoke callers:**
- `tests/StatsTid.Tests.Smoke/PayrollCalcAuditSmokeTests.cs:116-129` expects 200. It already exports through the real route, but does not read the delivery. A second run on a used stack gets 409 today.
- `SmokeTests.cs:194-203` posts straight to the mock.
- `T/PayPin/DemoWorldPayRun.cs:139-154` (PIN-1) accepts only 200 with `Success`; anything else is a recorded problem.
- About 40 regression classes go through `PayrollHostFactory` or call `ExportAsync` directly. They assert 200 or a specific refusal.
- No demo tooling exports.

## 3. `outbox_messages`, senders and background services

**Schema** (`docker/postgres/init.sql:90-105`):
- Columns: `message_id` (random UUID, primary key), `destination`, `payload` JSONB, `status` (default `pending`, no CHECK), `attempt_count`, `created_at DEFAULT NOW()`, `last_attempt_at`, `delivered_at`, `error_message`, `idempotency_token UNIQUE`.
- No employee, export id, next-attempt time or sequence.

**Writers:**

| Writer | Destination and status |
|---|---|
| `PayrollExportService.cs:890, 907-908` | `payroll`: pending, delivered, failed |
| `P/Services/RetroactiveCorrectionService.cs:599` | `retroactive-correction`: `delivered`, payload `{}` (token marker only) |
| `External/Services/DeliveryTracker.cs:24, 41, 59` | updates only: delivered, failed, dead_letter |

**Readers:**
- `Infrastructure/Resilience/IdempotencyGuard.cs:23` (token and `delivered`).
- `External/Services/EventConsumerService.cs:96-101` (`pending`/`failed` and `destination='external'`).
- **I found no production writer of `'external'`.**
- Nothing reads `'payroll'` rows.

**Background services:**

| Service | Host | Retry | Protection against two copies |
|---|---|---|---|
| `OutboxPublisher` (for `outbox_events`) | Backend, Payroll, External | 250 ms or 1 s poll, no backoff, stops at 10 attempts, per-stream FIFO with quarantine (`OutboxPublisher.cs`, `ReadBatchAsync`) | `event_streams … FOR UPDATE` per stream |
| `EventConsumerService` | External | 5 s poll, dead-letter at 10, in-memory circuit breaker | **None in effect**: `FOR UPDATE SKIP LOCKED` runs in autocommit, so the lock is gone before the send |
| `SettlementExportEmitter` (`:75`) | Payroll | 30 s poll, `DEAD_LETTER` at 10 | Employee advisory lock plus inbox checkpoint |
| `SettlementCloseService`, `DelegationExpiryService` | Backend | periodic sweeps; the latter takes an injected `TimeProvider` | not traced |

- **Closest model (judgement):** none is complete. `OutboxPublisher` has the order rule (break on failure and hold later rows of the same key) but gives up. `EventConsumerService` is the only outward sender but has no order and no safe claim. No service has growing pauses or a next-attempt time.
- **Switching off in tests:** there is no config flag. Factories remove hosted services by type (`T/Payroll/PayrollHostFactory.cs:144-150`, `PayrollHostValidateOnBuildTests.cs:87-92`), and only the two existing types. A new sender would run in every payroll test until added to both lists.
- **Two copies:**
  - A sender modelled on `EventConsumerService` would send twice.
  - Compose runs one copy (fixed `container_name` in `docker/docker-compose.yml`).
  - `OutboxPublisher`'s duplicate recovery queries inside the transaction that just hit 23505 and uses no savepoint. It probably cannot succeed (inferred). This is outside this scope.

## 4. The comparison and the hash

- **Serialization:** `P/Services/PayrollExportManifest.cs:27-65`. Lines are sorted by `WageType|PeriodStart|PeriodEnd|OkVersion|Hours|Amount|SourceRuleId|SourceTimeType`, serialized as Web JSON and SHA-256'd.
- **Fields hashed (all ten):** `EmployeeId, WageType, Hours, Amount, PeriodStart, PeriodEnd, OkVersion, SourceRuleId, SourceTimeType, ManifestId` (`SharedKernel/Models/PayrollExportLine.cs:5-20`).
- **The repeat test:** hash string equality (`PayrollExportService.cs:434`), then opening, provenance, closing and the nine `flex_*` columns (`:450`, `:771`).
- **Stored in:** `payroll_export_records.content_hash` (`init.sql:4916` table) and on the `PayrollExportGenerated` event.
- **Rewritten by:** corrections (`PayrollExportRecordRepository.cs:235`, `:310`), which also replace `current_effective_lines`.

**Readers of the hash:**
- The export compare.
- The audit mapper (`Infrastructure/AuditMappers/PayrollExportGeneratedAuditMapper.cs:28`).
- HR's follow-up list (`Infrastructure/HrBackdateWorklistRepository.cs`):
  - baseline captured at `:955`, `:976`, `:1287`, `:1305`;
  - current value at `:1140`, `:2637`;
  - derivation at `:425-452` (any difference means "pay changed").
- The `BackdateWorklistRowCreated` event and its mapper.
- The backend response (`Endpoints/BackdateWorklistEndpoints.cs:335-354`).
- The screen (`frontend/src/pages/admin/opfoelgning/WorklistList.tsx:368`, uses `recalculatedSince` only).
- The hash literals in `tests/StatsTid.Tests.Unit/Serialization/Goldens/G2PayrollManifestGoldenTests.cs:81-85`.

## 5. Order per employee

- **Nothing on the row records order.** `message_id` is random. No column or sequence exists.
- **`created_at` is not safe.** PostgreSQL `NOW()` is the transaction's start time (inferred from PostgreSQL semantics). A transaction that starts first and waits for the ledger lock would get the earlier time but commit second. `exportedAt` (`:280`) is also taken before the lock.
- **Today, two messages can be inserted in the opposite order to their records.** The insert happens after the lock is released, for example June and July exports of one employee.
- **The lock that could give order:** export and correction both hold `payroll-ledger-{employee}` until commit (`PayrollExportService.cs:307`; `RetroactiveCorrectionService.cs:393-398`; `PayrollExportRecordRepository.cs:196-210`). A sequence value taken by an insert under that lock would follow commit order per employee (inferred).
- **Settlement consumption uses a different key**, `employee-{id}` (`SettlementInboxLineRepository.cs:135-141`). It writes no `outbox_messages` today. If its lines ever join the same queue, the ledger lock does not order them.

## 6. Receiver and formats

- **Stand-in** (`docker/mock-payroll/Program.cs:8-16`):
  - accepts any JSON body, appends it to an in-memory, unsynchronised list;
  - always answers 200 with a **new random** `exportId`;
  - `GET /api/payroll/received` returns the list, which is lost on restart;
  - no duplicate check.
- **What is sent:** `{exportId, lines[], exportedAt}` (`PayrollExportService.cs:485`). `exportId` is the record id, unique per employee and month and stable, so it can identify a repeat of the original export. `message_id` is **not** sent. Each line carries `ManifestId`.
- **Corrections** have no receiver path. `SlsExportFormatter.FormatCorrections` (text `HC/C/TC`) is returned in an HTTP answer only. `CorrectionExportLine` carries no id, and the `exportId` there is caller-supplied or random (`Program.cs:844`). A correction cannot reuse the month's export id, or the receiver would discard it as a repeat.
- `SlsExportFormatter.Format` (the SLS file for a first export) has no caller in `src`.

## 7. Tests under the input's approach

**Must change:**
- `T/Payroll/FlexLedgerCase3aHostTests.cs:139-160` (`Case3a_MonthWithLines_ReRun_Returns409UseACorrection`). The same hours are exported twice and the 409 comes **only** from the new manifest id (docstring `:130`). With the id ignored, lines match and the untracked record is all-null, so it becomes 200.
- `PayrollHostFactory.cs:144` and `PayrollHostValidateOnBuildTests.cs:87`: remove the new sender.
- `T/Payroll/PayrollExportRecordsTestSchema.cs:117-129`: a hand copy of `outbox_messages`, needs the new columns. The drift guard (`Migrations/HarnessDdlMatchesInitSqlTests.cs`) covers its `approval_periods` and `payroll_export_records`, **not** this table.
- If `PayrollExportService`'s constructor changes: the classes that build it by hand (`PayrollExportRecordTests`, `PayrollExportPeriodIdentityTests`, `PayrollSenderSeparationHostTests`, `PriorMonthExportRaceTests`, and the unit `PayrollExport*`, `SettlementLineDeliveryGuard` and `Slice3bSentinel` tests).

**Stay valid, but check:**
- `TransferPayrollBoundaryTests.cs:226` stays 409, because the split changes the line periods (docstring `:171-174`).
- `FlexLedgerHostTests.cs:505, 898, 932, 950` and `FlexReExportCompareTests` stay, as their 409 or 200 rests on flex values or raw records.
- `FlexLedgerRaceTests.cs:369` and `StaleMonthWalkTests.cs:554` use zero-line months.
- `PayrollExportRecordTests.cs:167-224` uses `ManifestId = Empty`, so it passes. It does not prove the route's repeat.
- The "nothing written" checks (for example `PayInputsLockRaceTests.cs:552-565`) still pass.
- The delivering stubs (`FlexLedgerHostHarness.cs:108`, `PayInputsLockTestKit.cs:214`, the `DeliveringClientFactory` copies) become unused by the request path.

**PIN-1 / PIN-2** export each month once and stay if the answer stays 200 with `Success`. I did not inspect PIN-2 separately. The G2 hash goldens stay if the stored hash is unchanged. HR list tests stay.

**No test found that makes delivery fail** and asserts the result. The plain `PayrollHostFactory` stub would answer 404 to the delivery (`TestFixtures.cs:303-327`), which is why the delivering factories exist.

## 8. Where the input is wrong, outdated or silent

**Line drift, minor:** `Program.cs:569-584` is now `:571-585`; `DemoWorldPayRun.cs:142-146` is `:144-148`; `EventConsumerService.cs:99-101` is `:96-101`; `PayrollExportManifest.cs:62-67` is `:60-65`. The rest I checked holds.

**Outdated or wrong:**
- "When a screen shows a refused month": **no screen calls the export**, and `payroll-wage-type-unmapped` appears nowhere in `frontend/src` or `src/Backend`.
- "Update the API description": `docs/api/openapi.json` contains no `/api/payroll` route.
- P-8 is half done: the smoke test already exports through the real route.
- ADR-034 D3's N-6 note and the transfer test both record that a repeat with lines always answers 409. One test pins it (above), which the input does not list.

**Silent, and the design must decide:**
1. **The order column:** a sequence taken under the ledger lock, plus an employee column. Today the employee appears only inside `payload.lines`.
2. **The compare target:** ignoring the calculation id cannot use `content_hash`. It must compare against the stored `current_effective_lines`, which after a correction are the corrected lines.
3. **Wire format:** `WriteToOutboxAsync` serializes with default options (`:893`), so stored lines are PascalCase, while `PostAsJsonAsync` sends camelCase (.NET defaults, inferred). Replaying the stored payload would change what payroll receives.
4. **A repeat is not side-effect free:** each one writes a new manifest and two events before reaching the compare. P-4's "no second record, event or message" needs that scoped.
5. **Delivery is at-least-once:** `failed` or `pending` may already have been received (rows g, h), so the receiver's duplicate check is required, and the stand-in's must be defined across restarts.
6. **Correction message identity and format:** its own stable id, JSON or SLS text, and which endpoint.
7. **A month's delivery state:** zero-line months have no message ("nothing to send"), and a corrected month has several.
8. **The settlement guard** (`GuardSettlementLineDelivery`, `:805-872`) runs only inside `ExportAsync`. A sender or corrections path must not bypass it.
9. **Undelivered list:** who may read it (scope and role) is unstated. Non-2xx failures currently store no error text.
10. **Fake clock (P-2):** `PayrollExportService` uses `DateTimeOffset.UtcNow` and `NOW()`, so retry timing needs the registered `TimeProvider`.
11. **ADR reference:** `outbox_messages` is not ADR-018's `outbox_events` outbox. ADR-034 D2 states there is no dispatcher. I read only the relevant parts of ADR-018.
12. **HR register:** failed payroll delivery is listed only as an ops dead end with no surface (`hr-follow-up-process-register.md`, O-rows, about line 212). It has no HRP row.

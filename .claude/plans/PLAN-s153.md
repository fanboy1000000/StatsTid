# PLAN: Sprint 153, nothing is lost on the way to payroll

*Draft 1, 2026-12-23, by the `planner` (Opus 5.6), for Step 0b. It carries out `.claude/plans/s153/refinement/REFINEMENT-s153-r3.md` ("REF") and re-decides nothing in it. P-numbers are REF's criteria. The Orchestrator writes the task briefs from this plan.*

| | |
|---|---|
| **Status** | Draft for Step 0b |
| **Base commit** | `533f2b31`, S152's close. Also the Step 7a base. Work starts from branch `s153-payroll-delivery` |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafts: `planner` (Opus). Review and rulings: `reviewer` and `adjudicator` on Fable 5.2, the floor. Implementation by role name: `payroll-integration`, `backend-infrastructure` on Opus; `ux`, `test-qa`, `constraint-validator`, `trace` on Sonnet. External lens: Codex |
| **Owner rulings** | The tile (OQ-1 = B); nobody corrects their own month (OQ-2 = b). Standing: reseed, never migrate; fix now or later is told, not asked; at most five review cycles |
| **Baseline** | S152's CI-5 on `45640eaf`, measured again at CI-1 |
| **Size** | 10 implementation tasks and 8 test tasks. Two new tables, two new columns, one new route, one removed route. No new event type |
| **CI** | 4 runs: CI-1, CI-2, CI-3 on K, the close push. One in reserve. One run by the owner on the other machine |

## Plain-language summary

Today a month is locked first and sent to payroll afterwards, once. If that fails, nobody tries again. After S153, locking the month and queueing its message happen together, and a background sender keeps trying until payroll says yes. Corrections go the same way.

**How it is built.** This plan first fixes the names and shapes that tests and code share, so both can be written side by side. Then come tests that show today's errors. Then the work goes in the order of the message's journey: write it, send it, send corrections too, show what is stuck.

**One thing to know.** Between two steps, the sprint branch queues messages that nothing sends yet. That state is never pushed.

## Rules for the build

1. At most four agents at a time, each in its own worktree, which first checks its base commit. Builds share one lock.
2. **No two tasks at once in the same file.** The waves below keep that.
3. **Tests first.** A `-T` task is written from REF and "Contracts" alone, by an agent that has not seen the code change. The implementer continues on that branch, and the pair merges as one.
4. **An implementer never changes an expected value.** Tests that must change (REF, table) are changed in the `-T` task. The implementer changes only constructors and test-host wiring.
5. A contract changes only by ruling.
6. No behaviour change is merged before CI-1 has been read.
7. The Orchestrator alone regenerates `docs/api/openapi.json`, `frontend/src/lib/api-types.ts` and `docs/generated/db-schema.md`, at the merge that needs it.
8. **The ADR-034 amendment is committed before 15310 starts.**

## Contracts

JSON is camelCase. "The clock" is the injected `TimeProvider`; none of the new code uses SQL `NOW()` for a time it later compares. New payroll classes live in `src/Integrations/StatsTid.Integrations.Payroll/Services/`.

### C1. Tables (`docker/postgres/init.sql`)

```sql
CREATE TABLE IF NOT EXISTS payroll_deliveries (
    delivery_seq     BIGSERIAL    PRIMARY KEY,
    message_id       UUID         NOT NULL UNIQUE,
    kind             TEXT         NOT NULL CHECK (kind IN ('EXPORT', 'CORRECTION')),
    employee_id      TEXT         NOT NULL,
    year             INT          NOT NULL,
    month            INT          NOT NULL CHECK (month BETWEEN 1 AND 12),
    body             TEXT         NOT NULL,
    created_at       TIMESTAMPTZ  NOT NULL,
    next_attempt_at  TIMESTAMPTZ  NOT NULL,
    attempt_count    INT          NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
    last_attempt_at  TIMESTAMPTZ  NULL,
    last_status_code INT          NULL,
    last_error       TEXT         NULL,
    delivered_at     TIMESTAMPTZ  NULL
);
CREATE INDEX IF NOT EXISTS idx_payroll_deliveries_pending
    ON payroll_deliveries (employee_id, delivery_seq) WHERE delivered_at IS NULL;
CREATE INDEX IF NOT EXISTS idx_payroll_deliveries_month
    ON payroll_deliveries (employee_id, year, month);

CREATE TABLE IF NOT EXISTS payroll_corrections (
    correction_id     UUID         PRIMARY KEY,
    idempotency_token UUID         NOT NULL UNIQUE,
    employee_id       TEXT         NOT NULL,
    year              INT          NOT NULL,
    month             INT          NOT NULL CHECK (month BETWEEN 1 AND 12),
    answer            TEXT         NOT NULL,
    created_at        TIMESTAMPTZ  NOT NULL
);
```

- No foreign key to `users`, as on `payroll_export_records`. No default on the times, so a forgotten clock fails.
- `settlement_payroll_inbox` gets `next_attempt_at TIMESTAMPTZ NULL` and `missing_pay_code TEXT NULL`. **Added by 15314, not 15310,** so a cut leaves nothing behind.
- `missing_pay_code` is the text `"{pay type}, {agreement}, {OK version}"`, plus `", {position}"` when there is one. Example: `VACATION_SETTLEMENT_PAYOUT, AC, OK24`.

### C2. Writing a message: one way in

```csharp
public sealed class PayrollDeliveryRepository(
    DbConnectionFactory connectionFactory, IConfiguration configuration, TimeProvider clock)
{
    void RefuseSettlementLines(IEnumerable<(string? WageType, string? SourceTimeType)> lines);
    Task EnqueueAsync(NpgsqlConnection conn, NpgsqlTransaction tx, PayrollMessage message, CancellationToken ct);
    Task<string> ReadMonthDeliveryAsync(string employeeId, int year, int month, CancellationToken ct);
}

public sealed record PayrollMessage
{
    static PayrollMessage ForExport(Guid exportId, string employeeId, int year, int month,
        IReadOnlyList<PayrollExportLine> lines, DateTimeOffset exportedAt);
    static PayrollMessage ForCorrection(Guid correctionId, Guid exportId, Guid manifestId, string employeeId,
        int year, int month, IReadOnlyList<CorrectionExportLine> lines, DateTimeOffset correctedAt);
}
```

- `RefuseSettlementLines` holds the rule and the messages of today's `GuardSettlementLineDelivery` (`PayrollExportService.cs:838-877`) unchanged: `InvalidOperationException`, "Settlement export line delivery is disabled…".
- **`EnqueueAsync` calls it as its first statement,** before the connection is touched. The caller holds the employee's ledger lock.
- It writes `created_at` = `next_attempt_at` = the clock's now. An empty line list is a programming error (`ArgumentException`); callers skip the call.
- `ReadMonthDeliveryAsync` answers `PENDING`, `DELIVERED` or `NOTHING_TO_SEND` over all the month's messages, on its own connection after commit.

**The text sent:**

| Kind | Members | `messageId` |
|---|---|---|
| Export | `messageId`, `kind: "EXPORT"`, `exportId`, `lines`, `exportedAt` | the export id |
| Correction | `messageId`, `kind: "CORRECTION"`, `exportId`, `manifestId`, `lines`, `correctedAt` | the correction id |

`lines` are the members of `PayrollExportLine` and `CorrectionExportLine`, camelCase. Times are UTC. `exportId` names the month's export record, also in a correction.

### C3. "Same lines"

`PayrollExportManifest.SameLines(IReadOnlyList<PayrollExportLine> a, IReadOnlyList<PayrollExportLine> b)` returns `bool`: the same lines, each as many times, on every field except `ManifestId`; `decimal` by value; null differs from empty. The export compares with `current_effective_lines`, then flex as today.

### C4. Correction lines

`CorrectionLineBuilder`, public static, replaces the private method at `RetroactiveCorrectionService.cs:730-807`:

```csharp
static IReadOnlyList<CorrectionExportLine> Build(
    string employeeId, IReadOnlyList<PayrollExportLine> current, IReadOnlyList<PayrollExportLine> corrected);
static decimal NetChangedHours(
    IReadOnlyList<PayrollExportLine> current, IReadOnlyList<PayrollExportLine> corrected);
```

- `Build`: one line per key (`WageType`, `PeriodStart`, `PeriodEnd`, `OkVersion`, `SourceTimeType`) whose summed hours or amount changed. Ordered by pay code, part start, part end, OK version, pay type (ordinal).
- `FlexDelta` = `CorrectedHours` when the rule is `FLEX_BALANCE`, else null.
- `NetChangedHours`: per pay code, the size of the change in hours over the month, added up. This is `TotalDifferenceHours`.
- The caller sets paid-out flex aside in months before flex tracking, as today (`:449-454`).

### C5. The sender

```csharp
public sealed record PayrollSenderLimits(TimeSpan Send, TimeSpan IdleTransaction)
{ static PayrollSenderLimits Default => new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)); }

public sealed class PayrollDeliverySender(
    DbConnectionFactory connectionFactory, IHttpClientFactory httpClientFactory, IConfiguration configuration,
    TimeProvider clock, PayrollSenderLimits limits, ILogger<PayrollDeliverySender> logger) : BackgroundService
{
    Task<DeliveryTurn> RunOneTurnAsync(CancellationToken ct);
    Task SendAllDueAsync(CancellationToken ct);   // turns until NothingDue or ConnectionLost
}
public enum DeliveryTurn { NothingDue, Delivered, Failed, ConnectionLost }
```

- One turn: one READ COMMITTED transaction; `SET LOCAL idle_in_transaction_session_timeout`; the lowest due `delivery_seq` with no earlier undelivered message for that employee, `FOR UPDATE SKIP LOCKED`; POST the stored `body`, unchanged, to `{ServiceUrls:MockPayroll}/api/payroll/receive` as `application/json`; save; commit.
- **After the n-th failed try the pause is 10 s × 2^(n−1), at most 1 hour.** `last_status_code` is null when no answer came. `last_error` is at most 500 characters. On success `attempt_count` rises too.
- `ConnectionLost`: the database connection ended during the turn. Nothing is saved, a warning is logged, and the row is sent again.
- `ExecuteAsync`: `SendAllDueAsync`, then wait 2 s. An exception is logged and never ends the loop.

### C6. The stand-in (`docker/mock-payroll/Program.cs`)

A body with a known `messageId` is not stored again. Check and store happen under one lock. The answer gains `alreadyReceived: true|false`. `GET /api/payroll/received` keeps its shape: the stored bodies. A body without `messageId` is always stored.

### C7. The routes in payroll

**`POST /api/payroll/calculate-and-export`:** the 200 body gains `exportId` (**null** when no record was written) and `delivery`. The 422 "Calculation succeeded but payroll export failed" is gone. Everything else is unchanged. `ExportResult.Success` stays and is always true; `MessageId` is the queued message's id, else empty.

**`POST /api/payroll/recalculate`,** in this order; the first that applies answers:

| # | Check | Answer |
|---|---|---|
| 1 | Hours in the body; an opening balance; not a whole month | 400, as today |
| 2 | **No id in the sign-in** (null, empty or blank) | 403 `{ error: "Access denied", reason: "The caller could not be identified" }` |
| 3 | **The caller is the employee** | 403 `{ error: "Access denied", reason: "An employee cannot correct their own month" }` |
| 4 | Token known, same employee and month | 200, the stored answer and the current `delivery` |
| 5 | Token known, another employee or month | 409 `{ success: false, error, kind: "payroll-correction-token-used" }`; `error` names nobody |
| 6 | Everything else | as today |

- 2 and 3 read nothing. Both are logged as a warning with the clause `own-month-correction`.
- **Before any refusal or failure after row 5 is answered, the token is looked up once more.** If it is now known, rows 4 and 5 answer instead.
- The 200 body is today's `RetroactiveCorrectionResult` plus `correctionId`, `idempotencyToken` and `delivery`.
- **`answer` is that result as JSON without `delivery`.** A repeat therefore differs from the first answer at most in `delivery`.

```csharp
public sealed class PayrollCorrectionRepository(DbConnectionFactory connectionFactory)
{
    Task<StoredCorrection?> FindAsync(Guid token, CancellationToken ct);
    Task<StoredCorrection?> FindAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid token, CancellationToken ct);
    Task<bool> TryInsertAsync(NpgsqlConnection conn, NpgsqlTransaction tx, StoredCorrection row, CancellationToken ct); // ON CONFLICT DO NOTHING
}
public sealed record StoredCorrection(
    Guid CorrectionId, Guid IdempotencyToken, string EmployeeId, int Year, int Month, string Answer, DateTimeOffset CreatedAt);
```

`RetroactiveCorrectionService.RecalculateAsync` keeps its parameters; without a token it makes one. It looks the token up right after the ledger lock, before any re-check. For a known token it returns the stored result, or throws `CorrectionTokenUsedException` for row 5. If `TryInsertAsync` answers false, it rolls back, reads the token again and does the same. Its constructor gains `PayrollCorrectionRepository`, `PayrollDeliveryRepository` and `TimeProvider`, in that order, before the logger. `PayrollExportService`'s constructor loses `IHttpClientFactory` and `IConfiguration` and gains `PayrollDeliveryRepository`, before the logger.

**`POST /api/payroll/export-corrections`** answers 404.

### C8. Payouts (`SettlementExportEmitter`, `SettlementInboxLineRepository`)

- The emitter's constructor gains `TimeProvider`, before the logger.
- `GetUnconsumedSettlementEventsAsync(int batchSize, DateTimeOffset now, CancellationToken ct)` also leaves out events whose row has `next_attempt_at > now`.
- **Missing pay code:** `WriteWaitingAsync(Guid eventId, SettlementIdentity identity, string missingPayCode, string error, DateTimeOffset now, CancellationToken ct)`. Row at `_EVENT`, `RETRY_PENDING`, `attempts` unchanged (0 on a new row), `created_at` = now on a new row, `next_attempt_at` = now + the row's age, held between 30 s and 1 hour. It writes nothing if the event is already finished, as `WriteDiagnosticsAsync` does.
- **Other failures:** `WriteDiagnosticsAsync` clears both new columns and answers `Skipped`, `Retrying` or `GivenUp` instead of a bool. `GivenUp` is logged as an Error, once.
- **Særlige feriedage:** the emitter skips a payout settled by hand (`SKIPPED_RECONCILED`). The manual route answers 409 when a line or a `PROCESSED` row exists at `AUTO_PAYOUT_24` **or** `GODTGOERELSE_S15S17`, with today's body.

### C9. The list

`GET /api/hr/follow-up/payroll-undelivered?summary=`, `HROrAbove`, scope as its neighbours (`HrFollowUpApprovalEndpoints.cs:164-188`). No HR organisation: today's 403.

`HrPayrollUndeliveredResponse(DateOnly Today, int Count, DateOnly? OldestAnchor, IReadOnlyList<HrPayrollUndeliveredItem>? Items)`; `Items` is null with `summary=true`. Oldest first.

| Item field | Type | Meaning |
|---|---|---|
| `kind` | `EXPORT`, `CORRECTION`, `PAYOUT` | |
| `employeeId`, `displayName`, `orgId` | string or null | null only for an event that could not be read |
| `year`, `month` | int or null | a message's month |
| `entitlementType`, `entitlementYear` | string, int, or null | a payout |
| `waitingSince` | timestamp | `created_at` |
| `daysWaiting` | int | Copenhagen calendar days |
| `attempts` | int | |
| `reason` | `REFUSED`, `PAYROLL_FAULT`, `UNREACHABLE`, `WAITING_PAY_CODE`, `GIVEN_UP` or null | null = not tried yet |
| `missingPayCode` | string or null | only with `WAITING_PAY_CODE` |
| `errorDetail` | string or null | **always null unless the caller has global scope** |

- Message reasons: 400-499 `REFUSED`; any other status `PAYROLL_FAULT`; tried without a status `UNREACHABLE`.
- Payouts: rows at `_EVENT` with `RETRY_PENDING` and a missing code, or `DEAD_LETTER`. The settlement row with the same employee, type, year and sequence is read: `REVERSED` or reconciled means not listed.
- **A given-up payout is shown below global scope only if** its settlement row is `SETTLED`, has `payout_days > 0`, is not `TERMINATION`, is not reconciled, and has no prepared line.
- New files: `Contracts/HrPayrollUndeliveredResponses.cs`, `Endpoints/HrFollowUpPayrollEndpoints.cs`, `HrFollowUpPayrollReadRepository.cs`.

**Tile** `payroll-undelivered`: title "Ikke modtaget af løn". Reasons in Danish: "Afvist af løn", "Fejl hos løn", "Løn kunne ikke nås", "Venter på lønkode: …", "Opgivet efter 10 forsøg"; no reason: "Venter på at blive sendt". Empty list: "Alt er modtaget af løn." The HR text is REF section 7, word for word.

## Task ledger

**P/** = `src/Integrations/StatsTid.Integrations.Payroll/`; **R/** = `tests/StatsTid.Tests.Regression/`; **U/** = `tests/StatsTid.Tests.Unit/`; **B/** = `src/Backend/StatsTid.Backend.Api/`; **F/** = `frontend/src/pages/admin/opfoelgning/`. Lens **C** = Codex at Step 5a; every task also has the internal Reviewer.

### Implementation

| Task | Role | What, and the files it may touch | Criteria | After | C |
|---|---|---|---|---|---|
| **15300** | `ux` | QUAL-346, under way. Skema and PersonDrawer tests; no file below | | | |
| **15310** | `payroll-integration` | Tables, the way in, export and repeat. `init.sql`; `P/Services/PayrollDeliveryRepository.cs` (new), `PayrollExportService.cs`, `PayrollExportManifest.cs`; `P/Program.cs` | P-1 (export), P-4, P-4b, P-12 | ADR-034, 15310-T | **C** |
| **15311** | `payroll-integration` | Sender and stand-in. `P/Services/PayrollDeliverySender.cs` (new), `P/Program.cs` (registration); `docker/mock-payroll/Program.cs`; `R/Payroll/PayrollHostFactory.cs`, `PayrollHostValidateOnBuildTests.cs` | P-2, P-2b, P-3, P-3b, P-8, P-9b | 15310 | **C** |
| **15312** | `payroll-integration` | Corrections part by part. `P/Services/CorrectionLineBuilder.cs` (new), `RetroactiveCorrectionService.cs`; the comment in `src/SharedKernel/StatsTid.SharedKernel/Events/RetroactiveCorrectionRequested.cs` | P-13 (U), P-13b, P-13c | 15312-T | **C** |
| **15313** | `payroll-integration` | Token, message, own month, removed route. `P/Services/PayrollCorrectionRepository.cs` (new), `RetroactiveCorrectionService.cs`, `P/Program.cs`; deletes `src/Infrastructure/StatsTid.Infrastructure/Resilience/IdempotencyGuard.cs`; the comment in `src/SharedKernel/StatsTid.SharedKernel/Security/DepartedSubject.cs` | P-1 (correction), P-6, P-6b, P-6c, P-6d, P-7, P-13 (turn), P-14, P-14b | 15311, 15312 | **C** |
| **15314** | `payroll-integration` | Payouts wait for a code. `init.sql` (two columns); `P/Services/SettlementExportEmitter.cs`, `SettlementInboxLineRepository.cs` | P-10, P-10b, P-10c (waiting) | 15310, 15315 | **C** |
| **15315** | `payroll-integration` | Særlige feriedage, both checks. `P/Services/SettlementExportEmitter.cs`; `B/Endpoints/VacationSettlementEndpoints.cs` (that check only; allowed across domains here) | P-10c (without waiting) | 15315-T | **C** |
| **15316** | `backend-infrastructure` | The list. C9's three files, `B/Program.cs` (registration) | P-9 (B) | 15314 | **C** |
| **15317** | `ux` | The tile. `F/OpfoelgningPage.tsx`, `FollowUpLists.tsx`, `frontend/src/hooks/useHrFollowUp.ts` | P-9 (F) | 15316 | |
| **15318** | `ux` | The HR text. `F/WorklistList.tsx` | P-5 | 15317-T | |
| **15319** | `test-qa` | The mutation run on the merged branch (below); PIN-1 and PIN-2 unchanged | P-11, all GUARD and GATE rows | 15313, 15317 | |
| **15320 to 15324** | | Reserved for fallout | | | |

### Tests first (`test-qa`)

| Task | New classes | Existing tests it changes (REF, table) |
|---|---|---|
| **15310-T** | `R/Payroll/PayrollDeliveryQueueTests`, `PayrollExportRepeatTests`; `U/PayrollSameLinesTests`, `PayrollDeliverySettlementRefusalTests` | `FlexLedgerCase3aHostTests:139-160`; `EmployeeHrFactsTests:614-617`; `MissingPayCodeRefusalTests:133`; counts of sent messages: `PayInputsLockRaceTests:559`, `PayrollRecordCoverageTests:120`, `FlexCapExceptionRecheckTests:260`, `MembershipCustomsRecheckTests:212`, `ManifestPersistenceHostTests:145`, `MissingPayCodeWorld:144` |
| **15311-T** | `R/Payroll/PayrollDeliverySenderTests`, `PayrollSenderStallTests`, `PayrollSenderNotInTestHostsTests`, helper `FakePayrollReceiver`; Smoke: `PayrollDeliverySmokeTests` | |
| **15312-T** | `U/Payroll/CorrectionLineBuilderTests`; `R/Payroll/CorrectionByPartHostTests` | `RetroactiveCorrectionWindowTests:185-196`; `TransferPayrollNormTests:127-143` |
| **15313-T** | `R/Payroll/CorrectionTokenTests`, `CorrectionTokenRaceTests`, `CorrectionDeliveryTests`, `CorrectionOwnMonthTests` | `RetroactiveCorrectionManifestTests:385-475, :554-561`; `FlexLedgerHostTests:400-416, :1047-1074`; `RecalculateDepartedSelfTests:111, :132, :155, :187, :359, :412`; token counts: `ManifestPersistenceHostTests:212`, `PayrollActivityTypeRefusalTests:125, :264`, `PayrollRecordCoverageTests:155`, `PayInputsLockRaceTests:328, :479, :714`, `FlexCapExceptionRecheckTests:194`, `PayrollHostWeeklyTests:780` |
| **15314-T** | `R/Settlement/SettlementPayoutWaitingTests` | `SettlementExportEmitterTests:155-180, :189-220`; `Settlement15S17GodtgoerelseEmitterTests:223` |
| **15315-T** | `R/Settlement/SpecialHolidayOneWayOnlyTests` | |
| **15316-T** | `R/HrFollowUp/HrFollowUpPayrollEndpointTests` | |
| **15317-T** | In two commits, HR text first, which 15318 takes. Cases in `F/__tests__/FollowUpLists.test.tsx` (tile) and `WorklistList.test.tsx` (HR text) | `OpfoelgningPage.test.tsx:198`: eleven tiles |

**Left to the implementer (wiring only).** 15310: `PayrollExportRecordsTestSchema.cs`, `HarnessDdlMatchesInitSqlTests.cs:95-101`, and the four Regression and six Unit classes that build the export service. 15313: the two Regression classes and one Unit class that build the correction service, and `FlexLedgerHostHarness.cs:618`. 15314: `SettlementEmitterFixture.cs:223`, `TerminationPayoutConsumerTests.cs:309`.

**A changed count proves something only with a positive case beside it:** the same test, or its class, must also show the new table with one row when the action succeeds.

### Waves

| Wave | Side by side | Ends with |
|---|---|---|
| **W0** | 15310-T, 15311-T, 15312-T, 15313-T; then 15315-T, 15314-T, 15316-T, 15317-T as places come free. The ADR amendment meanwhile | CI-1 pushed when 15310-T to 15315-T have their RED tests |
| **W1** | 15310, 15312, 15315, 15318 | Merged after CI-1 is read |
| **W2** | 15311, 15314 | |
| **W3** | 15313, 15316 | CI-2 |
| **W4** | 15317, 15319 | K, CI-3 |

**Files with more than one task, never at once:**

| File | Order |
|---|---|
| `P/Program.cs` | 15310, 15311, 15313 |
| `RetroactiveCorrectionService.cs` | 15312, 15313 |
| `SettlementExportEmitter.cs` | 15315, 15314 |
| `init.sql` | 15310, 15314 |
| `PayInputsLockRaceTests`, `PayrollRecordCoverageTests`, `FlexCapExceptionRecheckTests`, `ManifestPersistenceHostTests` | 15310-T and 15313-T change different lines of the same test files at the same time. **15313-T leaves these four to its last commit, made after 15310 has merged** |

## Tests

### Where they run

| Kind | Where |
|---|---|
| Unit, vitest, type checks, lint, build | Locally, at every gate |
| `init.sql` | Applied to a throwaway PostgreSQL 16 on its own port (S150 and S152 method; never 5432) after 15310 and 15314 |
| Regression with a database | First locally on that PostgreSQL. **It can prove** the triggers, the races, the sender's lock, the idle limit and every mutation. Report as "local PG16 green, CI-pending" |
| Only CI | Smoke (the real sender, the composed stand-in, two equal posts at once); browser tests; the classes tied to port 5432; the whole suite together |

- **RED** compiles today, uses HTTP and SQL only, and fails for the reason below. **GUARD** passes today. **GATE** needs something the sprint creates. GUARD and GATE prove nothing until their mutation, one deliberate error in the finished code, has been seen to fail them.
- RED Unit tests stay out of CI-1: CI runs Unit first, and one failure skips Regression (`.github/workflows/ci.yml:168-191`).
- **A test, or a changed count, that names a new table or type goes in the `-T` branch's last commit** and stays out of CI-1: it would fail for the wrong reason.
- In a payroll test host an unhandled error reaches the test as an exception, not as a 500. Tests that expect "never 500" must catch both.
- `FakePayrollReceiver` (15311-T) is also used by 15313-T: it remembers ids, checks and stores in one step, and keeps totals per key as REF section 3 says.
- Trait on each new test: `[Trait("S153", "RED"|"GUARD"|"GATE")]`.

### Per criterion

Levels as in REF: U, D, H, B, S, F.

| Criterion | Test class | Level, class | Fails today because, or the mutation that must fail it |
|---|---|---|---|
| P-1 export | `PayrollDeliveryQueueTests` | H GATE | Write the message after the commit: the month is locked without one |
| P-1 correction | `CorrectionDeliveryTests` | H GATE | The same in the correction: baseline and token have moved |
| P-2 | `PayrollDeliverySenderTests` | D GATE | Ignore `next_attempt_at`: sent before its pause. Commit the "delivered" mark before sending: the cut connection loses the message |
| P-2b | `PayrollSenderStallTests` | D GATE | Drop the send limit; drop the idle limit: the turn never ends, the row is never freed |
| P-3 | `PayrollDeliverySenderTests` | D GATE | Drop "no earlier undelivered": the correction arrives first. Stop after one turn: the queue is not empty |
| P-3b | `PayrollSenderStallTests` | D GATE | Drop the idle limit: copy B never gets message 1 |
| P-4 200, same id; also after a correction | `PayrollExportRepeatTests` | H RED | 409: the calculation id is part of the hash |
| P-4 changed lines or flex | same | H GUARD | Skip the line comparison; skip the flex comparison: the 409 |
| P-4 `delivery`; one message | `PayrollDeliveryQueueTests` | H GATE | Answer `DELIVERED` always; queue on a repeat |
| P-4b | `PayrollSameLinesTests` | U GATE | Compare as sets: "twice against once". Drop one field at a time: that field's case. Treat null as empty |
| P-5 backend | existing flag tests | D GUARD | Files unchanged |
| P-5 text | `WorklistList.test.tsx` | F RED | The old text. Mutation: show the caveat for a settled year |
| P-6 | `CorrectionTokenTests` | H RED | The repeat has no lines; another month answers 200 |
| P-6b | `CorrectionTokenRaceTests` | H RED | 500 from the unique index. Mutations: drop `ON CONFLICT` (different employees); drop both the lookup under the lock and the re-read after a refused insert (same month). One of the two alone is not caught, because the other covers it |
| P-6c | same | H RED | The failure is answered. Mutation: drop the last lookup |
| P-6d | `CorrectionTokenTests` | H GUARD | Move the lookup after the calculation: the engine's count |
| P-7 lines, once; none, no message; first export empty; `PENDING` | `CorrectionDeliveryTests` | H, turn GATE | Queue nothing; queue an empty message; answer `NOTHING_TO_SEND` for every correction without lines |
| P-7 removed route | `CorrectionTokenTests` | H RED | It answers 200 |
| P-8 | `PayrollDeliverySmokeTests` | S RED | No `messageId`; a repeat is stored twice. Two at once: GATE, CI only |
| P-9 content, reasons, scope, 403 | `HrFollowUpPayrollEndpointTests` | B GATE | Swap 4xx and 5xx; drop the organisation filter; return `errorDetail` to HR; show a termination to HR; filter on active people |
| P-9 leaves at once | same | B GATE | Read the inbox instead of the settlement row |
| P-9 tile | `FollowUpLists.test.tsx` | F RED | The tile does not exist. Mutation: swap two reasons |
| P-9b | `PayrollSenderNotInTestHostsTests` | H GATE | Leave the sender in one host; remove its registration |
| P-10 not given up | `SettlementPayoutWaitingTests` | D RED | `DEAD_LETTER` after ten tries |
| P-10 prepared later; one Error | same | D GATE | Count waiting as a try; log each failure as Error |
| P-10b | same | D GATE | Drop the "not due" filter: the ready payout is not reached |
| P-10c waiting | same | D GATE | Remove the reversal check; remove the hand-settled check: a line is prepared |
| P-10c without waiting | `SpecialHolidayOneWayOnlyTests` | D, B RED | A line is prepared; the manual route answers 200 |
| P-11 | PIN-1, PIN-2 | H GUARD | Files unchanged |
| P-12 | `PayrollDeliverySettlementRefusalTests` | U GATE | Remove the first line of `EnqueueAsync` |
| P-13 lines | `CorrectionLineBuilderTests` | U GATE | Remove each key field in turn; send the difference as "corrected"; compare hours only |
| P-13 through the route | `CorrectionByPartHostTests` | H RED | No lines for a move, nor for sick day to parental leave |
| P-13 the receiver's totals | `CorrectionDeliveryTests` | H, turn GATE | Leave out the "corrected 0" lines |
| P-13b | `CorrectionLineBuilderTests` | U GATE | Put the month's sum on every flex line; put the old hours on a vanished key |
| P-13c pure move | `CorrectionByPartHostTests` | H RED | No lines today. Mutation: sum the lines instead: not 0 |
| P-13c real change | same | H GUARD | Always write 0 |
| P-14 employed; new sentence | `CorrectionOwnMonthTests`, `RecalculateDepartedSelfTests` | H RED | 200; the old sentence. Mutation: put the check after the token lookup: a used token answers 200 |
| P-14 another administrator | same | H GUARD | Refuse every administrator |
| P-14b | `CorrectionOwnMonthTests` | H RED | The request is treated as somebody else's. Mutation: put the check after the record is read: 422 for a month never exported |

## CI and close

| Run | Content | Expected |
|---|---|---|
| **CI-1** | Branch `ci/s153-w0`: today's code, 15300, the RED and GUARD Regression tests and the RED smoke tests. No Unit, vitest or GATE test. Thrown away afterwards | **Red:** exactly the RED rows at levels H, D, B and S, and the changed existing tests that need no new table (`FlexLedgerCase3a`, `EmployeeHrFacts`' regime case, `RetroactiveCorrectionWindow`, `TransferPayrollNorm`, `RecalculateDepartedSelf`' four cases). P-14 may differ in number, never in cause |
| **CI-2** | Sprint branch after W3 | Green, browser tests included. `EmployeeHrFactsTests:566` is read by hand: REF expects 200 there from reading alone. It is tried locally in 15310 first |
| **CI-3** | K, after W4 | All green. Smoke is the first proof of the whole journey |
| **Close push** | Documents only | Green |
| Reserve | A run for mutations that cannot run locally, or a fixed K | |

- Mutations run locally on PostgreSQL 16, as S152 did (`.claude/plans/s152/reports/mutations-db.md`).
- An S152 run took 1.5 to 3 hours.
- **Close:** K, CI-3, the owner's run on K, both lenses at Step 7a against `533f2b31`, one close commit with documents only, then push.

**The owner's run on the other machine.** One run covers S152 and S153, since S153 contains S152. The branch is `s153-owner-run`, at K. The Orchestrator writes `.claude/plans/s153/OWNER-RUN.md`:

1. Everything in `.claude/plans/s152/OWNER-RUN.md`, both parts, with the new branch name. The demo database is made again.
2. Claude Code there stops the stand-in payroll and exports one approved month through the API, since no screen does it. The owner opens Opfølgning as HR and sees "Ikke modtaget af løn" with "Løn kunne ikke nås".
3. The stand-in starts again. Within the pause shown by the number of tries, the row is gone.
4. The owner reads the new text on a paid month in the work list: can it be understood?

## Cut order

1. **15314** (P-10, P-10b, P-10c while waiting). **Decide before it merges.** 15315 stays, with P-10c's two cases. 15316 and 15317 stay: undelivered messages and given-up payouts, without `WAITING_PAY_CODE` and `missingPayCode`. QUAL-066 stays open.
2. **15316 and 15317.** The owner chose the tile, so the owner is told. 15318 stays.
3. **Never apart:** 15310 with 15311; 15312 with 15313. If 15313 must go, 15312 is taken out too, and corrections stay unsent as today.

## Records owed (Orchestrator)

| When | Record |
|---|---|
| **Before 15310** | ADR-034 amendment: D2 (a sender; the lock still means "recorded"), D3 (a repeat can answer 200), D4 (the Backend's three read tables, never `body` or `answer`), the correction's key and message contract |
| 15310, 15314 | `db-schema.md` |
| 15313 | SEC-054's "single-signer" note; `docs/SECURITY.md`; DEP-004 (removed route) |
| 15316 | `openapi.json`, `api-types.ts`; DEP-004; HRP rows for an undelivered message and a given-up payout, naming those that cannot be cleared in the product; `docs/FRONTEND.md` |
| Close | Rows QUAL-066, 258, 305, 306, 346, 347, 349; a new row for one bad message holding back an employee; ARCHITECTURE; INDEX, QUALITY, the model-routing row; `OWNER-RUN.md`; every task id's outcome |

## Risks

- **Tests that stay green and prove nothing.** Fifteen counts look at a table payroll no longer writes. Rule: a positive case beside each.
- **A missed test host.** If one keeps the sender, it sends other tests' messages. P-9b is structural for that reason.
- **Critical path:** 15310, 15311, 15313, 15319. A delay in 15310 delays everything but 15312, 15315 and 15318.
- **The sender's stall tests use real time.** The limits are shortened to one or two seconds; a slow CI machine could make them unsteady.
- **The first message in the smoke run** may take a poll or two: the test waits up to 30 seconds for the id, never a fixed time.
- **A payout waiting or given up is also on the existing "payout pending" tile** until it is settled by hand. That is two views of the same work; the HRP row should say so.

## Revision history

- **Draft 1**, 2026-12-23: for Step 0b.

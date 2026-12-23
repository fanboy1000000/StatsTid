Census at `s153-payroll-delivery`, HEAD `83779d31`. Everything here comes from reading code; nothing was run. Statements marked **(inferred)** were not read directly.

This is a census, so there is no single cause or proposed edit. All three findings (QUAL-305, QUAL-066, HRP-031) still hold in the code, and they are product gaps, not test defects.

**Paths** (all under `C:/Users/b200895/source/repos/StatsTid/`):

| Short name | File |
|---|---|
| `PAY/` | `src/Integrations/StatsTid.Integrations.Payroll/` |
| `P` | `PAY/Program.cs` |
| `RCS` | `PAY/Services/RetroactiveCorrectionService.cs` |
| `PES` | `PAY/Services/PayrollExportService.cs` |
| `SEE` | `PAY/Services/SettlementExportEmitter.cs` |
| `SIR` | `PAY/Services/SettlementInboxLineRepository.cs` |
| `T/` | `tests/StatsTid.Tests.Regression/` |

## 1. A retroactive correction today

**Route:** `POST /api/payroll/recalculate`, `GlobalAdminOnly` (`P:607`, `:834`). It has no org-scope check and needs no approval.

**Order in the handler:**
1. Refuses hours, an opening balance, or a period that is not a whole month (`P:629-640`).
2. Departed-self guard: a departed admin correcting their own month gets 403 (`P:650-664`).
3. Token: the caller's, or a new random one (`P:672`).
4. Token check (`P:675-683`). A hit answers 200 `{success:true, message:"Correction already processed", idempotencyToken}`.
5. Typed-entry refusal (`P:688`).
6. `RecalculateAsync` (`P:704`).

**Token binding:** none. The check is `COUNT(*) FROM outbox_messages WHERE idempotency_token=@token AND status='delivered'` (`src/Infrastructure/StatsTid.Infrastructure/Resilience/IdempotencyGuard.cs:22-27`). The same employee and month, another employee, or another month all get the identical 200, with no lines and nothing corrected.

**Transactions, in order:**
- Separate connections for the departed-self read, token read and typed-entry read.
- A non-locking "was this month exported" probe (`RCS:221`). If there is no record, it answers 422 `payroll-not-exported` (`P:720-731`).
- The calculation (`RCS:288`). It commits its own manifest before the correction transaction.
- One READ COMMITTED correction transaction (`RCS:380-623`):
  1. Shared pay-inputs lock (`:393`).
  2. Per-employee ledger lock (`:398`).
  3. Flex and pay-input rechecks (`:406`, `:417`).
  4. Record read `FOR UPDATE` (`:426`).
  5. Diff (`:459`).
  6. Event (`:539`) and audit row (`:547`).
  7. Record update (`:559` onward).
  8. Token marker (`:600`).
  9. Commit (`:623`).
- The request's `audit_log` row is written afterwards by middleware.

**What is stored:**
- Marker: `outbox_messages('retroactive-correction','{}','delivered',NOW(),token)` (`RCS:599-600`).
- Event: `RetroactiveCorrectionRequested` on stream `retro-correction-{emp}-{periodStart}` (`RCS:538`). It holds counts, `TotalDifferenceHours`, token, manifest id and flex fields, but **no lines** (`RCS:~508-536`).
- Record: `current_effective_lines` is replaced and `content_hash` recomputed. `original_lines` is untouched (`PAY/Services/PayrollExportRecordRepository.cs`, `UpdateCorrectedRecordAsync` and `UpdateCurrentEffectiveLinesAsync`).
- There is **no correction record and no correction id**. The lines exist only in the response (`RetroactiveCorrectionResult`).

**Lines:** diffed per wage type only (`RCS:744-749`). Each line carries the whole month as its period and one OK version, even for a split month (`RCS:~760-800`).

**A retry without the token** gets a new random token. It returns 200 with an empty `correctionLines` and still writes an event with 0 lines. **(inferred: there is no zero-count guard before the event at `RCS:~508-539`.)**

**Two calls with the same token at once (inferred from code, not run):** both pass the token check and both calculate.
- Same employee: they serialize on the ledger lock. The second diffs against the first's result, then hits `UNIQUE(idempotency_token)` (`docker/postgres/init.sql:100`). Its transaction rolls back and the exception is rethrown (`RCS:~604-620`). The route does not catch it and I saw no exception handler in the pipeline, so it answers **500**.
- Different employees: there is no shared ledger lock. The second blocks on the unique index, then also gets 500.

A service-level test pins the sequential version of this: a second call with the same token throws (`T/Payroll/RetroactiveCorrectionManifestTests.cs:434-462`).

## 2. `/export-corrections`

- `P:839-858`, `GlobalAdminOnly`.
- Takes `{correctionLines: CorrectionExportLine[], exportId?}` (`P:1247-1251`).
- The only check in the handler is a non-empty list (400). Model binding enforces the lines' `required` members (`src/SharedKernel/StatsTid.SharedKernel/Models/CorrectionExportLine.cs`).
- It formats `HC|`, `C|…`, `TC|` text (`PAY/Services/SlsExportFormatter.cs:70-97`) and returns `{success, exportId, timestamp, recordCount, slsContent}`.
- **It sends nothing.** There is no database access, no outbox, no HTTP call, and no check of employee, export record or an actual calculation.
- **Never-calculated lines can be formatted through it**, for any employee, wage type or amount. They reach payroll only if a person carries the text over.
- The output has no manifest or correction id.

## 3. Callers

**`/recalculate`:**
- Screens: none. `frontend/src/pages/admin/opfoelgning/WorklistList.tsx:27-36, 385-410` shows a Global Admin a text card only; the browser cannot reach the payroll host.
- Backend and Orchestrator: no calls.
- Smoke, `tools/`, demo tooling and e2e: none found.
- Tests over HTTP: `T/Payroll/FlexLedgerHostHarness.cs:364-381`, `FlexRecordingWorld.cs:337`, `ManifestPersistenceHostTests.cs:343-357`, `RecalculateDepartedSelfTests.cs:204`, `PayrollHostRecalcBlockedTests.cs`, `PayrollHostWeeklyTests.cs`, `DatedConfigPayrollTests.cs:112`, `SickCodeVocabularyPayrollTests.cs:523`, `T/Concurrency/PayInputsLockTestKit.cs:316`, `T/Leaver/LeaverHrOnlySupport.cs:512`.
- Tests at service level: `RetroactiveCorrection{Manifest,Trail,Window}Tests`, `RecalcBlockedLiveRulesetTests`, `tests/StatsTid.Tests.Unit/Payroll/FlexLedgerOpeningTests.cs:501`.
- What they do with the answer: assert status, `kind`, lines, flex members and database state.

**`/export-corrections`:** no caller anywhere (product, screens, tools or tests). Only the formatter is unit-tested (`tests/StatsTid.Tests.Unit/Sprint11Tests.cs:503-650`).

## 4. Ordering and baselines

- **A correction can exist for a month that was never delivered.** It needs only a `payroll_export_records` row (`RCS:221`). That row commits (`PES:463`) before the message is written (`:486`) and sent (`:491`). So it can have a `failed`, `pending` or missing message.
- **It can also exist for a month that was never sent at all.** A zero-line month keeps a record and gets no message (`PES:479`). **(inferred)** A later correction would then give payroll a change to a month it never received.
- **A month with no record** is refused (422).
- **Order between export and corrections:** nothing enforces it. Corrections are never sent or queued.
- **Between two corrections:** only the ledger lock and row lock serialize them.
- **The second correction compares against the first's result** (`current_effective_lines`), not the original export (`RCS:426-465`).
- **The baseline moves whether or not anyone received the lines.** A lost answer therefore loses that delta for good.
- **No usable order key exists.** `outbox_messages` has no employee column and no sequence, only `created_at DEFAULT NOW()` (`init.sql:90-101`). **(inferred)** That is transaction start time, not commit order.

## 5. Settlement events

**The life of one:**
1. The Backend writes the event. `OutboxPublisher` moves it to `events`.
2. The emitter polls every **30 s**, 100 events at a time (`SEE:107`, `:116`, `:174`).
   - Types: `VacationAutoPaidOut`, `TerminationPayoutRequested`, `SettlementReversed`, `SaerligeFeriedagePaidOut`.
   - It skips events with a terminal inbox row: `PROCESSED`, `SKIPPED_RECONCILED`, `SKIPPED_VOIDED` or `DEAD_LETTER` (`SIR:62`, `:90-101`).
3. Under the `employee-` lock it re-checks state, looks up the pay code by the snapshot's OK version, agreement and position (with `''` fallback) on the settlement boundary date, and inserts into `settlement_export_lines` with `amount=0` (`SEE:~262-385` for §24).

**It ends there.** The line is **never sent**:
- The emitter says "delivery disabled" (`SEE:154-160`).
- The only other reader found is the Backend's manual-reconcile exclusivity check (`src/Backend/StatsTid.Backend.Api/Endpoints/VacationSettlementEndpoints.cs:1349-1360`).
- The seeded codes are `SLS_TBD_*` placeholders (`init.sql:3890-3892`), which the export guard refuses outright (`PES:~838-875`).

**What leads to `DEAD_LETTER`:**

| Cause | Tries | Where |
|---|---|---|
| Deterministic: missing snapshot or key data, missing pay code, wrong settlement state, no request row | 10 | `SEE:315, 330, 453, 479, 509, 538, 556, 722, 741`; SQL at `SIR:610-626` |
| Transient or unexpected exception | 10 | `SEE:215-221` |
| Line collision | 1 | `SEE:369, 593, 780, 915` |
| Payload cannot be deserialized (identity columns stay NULL) | 1 | `SEE:248, 421, 655, 833`; `SIR:670-694` |

- **Time to give up (inferred):** ten attempts 30 s apart is about 5 minutes. A restart does not reset the count.
- **Who can see it:** only the `settlement_payroll_inbox` row (`last_error`) and the logs. I found no endpoint or screen that lists it.
- **Logging (QUAL-066 confirmed):** reaching the budget logs the same Warning as a retry (`SEE:~958-964`, `:~1003`). Only poison and collision log at Error. The register's line range `:930-1017` is now about `:955-1045`.
- **Restart:** none in code. The upsert updates only `RETRY_PENDING` rows (`SIR:626`). Manual §24 reconcile stays possible, because no line or `PROCESSED` row exists.

**What S152 changed about filling a missing code** (merges `be2566e1`, `0fbc4e7f`):
- New `POST /api/admin/wage-type-mappings/gap-fills`, `GlobalAdminOnly` (`src/Backend/StatsTid.Backend.Api/Endpoints/WageTypeMappingEndpoints.cs:694`).
  - It covers past days that have no code (`effectiveFrom < today`, `effectiveTo ≤ today` or null).
  - It answers 201, or 422 `gap_fill_dates_invalid`, 409 `gap_fill_day_covered`, 422 `wage_type_missing`.
  - It reopens an empty row if one holds that start date. It writes an audit row and `WageTypeMappingCreated` or `Updated`.
  - It deliberately takes no pay-inputs lock (`src/Infrastructure/StatsTid.Infrastructure/PayInputsLock.cs:30-34`).
- New form "Udfyld manglende lønart" (`frontend/src/pages/admin/WageTypeMappingManagement.tsx:131-270, 461-500`).
- It does **not** touch the settlement inbox, so a dead-lettered event stays dead. A still-`RETRY_PENDING` one picks up the new code.

## 6. `payroll-wage-type-unmapped` (HRP-031)

- **Answer:** 422 `{success:false, error, kind, unmappedLines:[{timeType, agreementCode, okVersion, position, uncoveredFrom, uncoveredTo}]}` (`P:944-951`; `PAY/Services/WageTypeCodesMissingException.cs:41-47`; built at `PAY/Services/PeriodCalculationService.cs:4983-4996`).
- **Routes:** `/calculate-and-export` and `/recalculate` only.
- **Screens:** none. The frontend has no reference to the kind and nothing in the product calls either route. Nothing stores the refusal.

**What the gap-fill screen needs:**

| Form field | From the answer |
|---|---|
| Tidstype, Aftale, OK Version, Stilling | direct |
| Første dag (required) | `uncoveredFrom`, which is **null when no code ever existed before the gap** |
| Sidste dag (inclusive) | `uncoveredTo` minus one day (the API's end is exclusive; the screen converts, `:164-170`); null means open-ended |
| Lønart | the administrator's choice, not in the answer |
| Beskrivelse | optional |

- All six fields the input lists are present.
- Not in the answer: employee, period, or a start day when none exists.
- A gap starting today cannot be gap-filled; the screen sends the user to ordinary create (`WageTypeMappingManagement.tsx:~143-150`).
- The screen cannot be opened pre-filled: the form opens only by button and I saw no URL-parameter handling. The route is `global/loenartstilknytning`, GlobalAdmin only (`frontend/src/App.tsx:150-161`). A Local Admin, who sees the refusal per HRP-031, cannot open it.

## 7. Tests that pin today's behaviour

**Would have to change:**

| Test | Why |
|---|---|
| `RetroactiveCorrectionManifestTests.cs:420-475` | Expects a same-token second call to throw and one `outbox_messages` marker (`:554-561`). A stored same answer breaks both. |
| `T/Payroll/FlexLedgerHostTests.cs:370-416`, about `:1047-1074`, seeded at `FlexLedgerHostHarness.cs:617-627` | Pre-inserts a bare marker and expects "Correction already processed". With no stored correction or binding there is nothing to return. |
| `T/Payroll/RecalculateDepartedSelfTests.cs:135-160, 359` | Same hand-inserted marker. The 403 assertion stays; the setup and the message string go stale. |
| `T/Payroll/PayrollExportRecordsTestSchema.cs:117` | Hand-written DDL, so a new table or column must be added here. |

**Would pass without proving anything** if the token moves to a new table, because they assert zero markers in `outbox_messages`:
- `ManifestPersistenceHostTests.cs:212`
- `PayrollActivityTypeRefusalTests.cs:125, 264`
- `PayrollRecordCoverageTests.cs:155`
- `T/Concurrency/PayInputsLockRaceTests.cs:328, 479, 714`
- `FlexCapExceptionRecheckTests.cs:194`

**Sensitive to corrections queueing messages:** counts of `destination='payroll'` rows (`PayInputsLockRaceTests.cs:559`, `FlexCapExceptionRecheckTests.cs:260`, `MembershipCustomsRecheckTests.cs:212`, `PayrollRecordCoverageTests.cs:120`, `ManifestPersistenceHostTests.cs:145`), and the whole-table count in `MissingPayCodeWorld.cs:144`.

**Should stay true:**
- `MissingPayCodeRefusalTests.cs:122-133`: the same token works after a refusal.
- `ManifestPersistenceHostTests.cs:213-219`: the same, for the 503.

**Settlement, changing only if the retry budget or terminal status changes:**
- `T/Settlement/SettlementExportEmitterTests.cs:189-262` (10 tries then `DEAD_LETTER`; a terminal row is never overwritten), plus `:308-376`.
- `SettlementReversalConsumerTests.cs:176-388`.

**Other:**
- Serialization goldens (`tests/StatsTid.Tests.Unit/Serialization/Goldens/G1-events.golden:143-144`), if the event gains a correction id.
- `WorklistList.test.tsx:147`, if the card text changes.
- `T/Payroll/PayrollHostFactory.cs:143-150` removes only `OutboxPublisher` and `SettlementExportEmitter`. A new sender would start in these hosts unless added or switched off.

## 8. Where the input is wrong, outdated or silent

**Brief contradictions** (claim, what the code shows, where):

1. **"Do not change the stored hash: HR's follow-up list uses it to tell whether pay changed."** The hash covers whole lines including `ManifestId`, which is new per calculation (`PAY/Services/PayrollExportManifest.cs`; `src/SharedKernel/StatsTid.SharedKernel/Models/PayrollExportLine.cs:20`). So any correction changes it, even with identical pay. It tells whether the month was recalculated with lines, not whether pay changed. The screen nonetheless says "Lønoplysningerne er ændret" (`WorklistList.tsx:368`). Because this concerns required behaviour in P-5, I report it and do not reinterpret the requirement.
2. **P-10, "a settlement event … reaches payroll", and point 5, "does not send it".** Settlement lines are never sent, gave up or not (section 5). What can be achieved today is that the event gets **staged**.
3. **"`/export-corrections` formats and sends".** It only formats. The input's "formats … not lines sent by the caller" is consistent with the code, but P-7's "lines reach the receiver once" needs a new delivery path.
4. **"When a screen shows a refused month."** No screen can today, and HRP-031's surfacing has no existing host.

**Silent on things the design must decide:**

- **Tokens:** what an omitted `IdempotencyToken` means; what a concurrent loser gets (500 today); what old markers without stored lines answer (a reseed removes real ones, but test-seeded ones remain).
- **Binding:** whether the reason, profile or `OkTransitionDate` are part of it, not just employee and month.
- **Empty corrections:** whether a zero-difference correction is stored, queued or sent, and whether it keeps writing an event.
- **Never-sent months:** corrections for zero-line or untracked months, where payroll got no export.
- **Order:**
  - The planned schema (export id and next-attempt time on `outbox_messages`) has no employee key and no commit-ordered sequence, both of which per-employee order needs.
  - Existing `'retroactive-correction'` rows share the table.
  - Settlement lines are outside any ordering.
- **Payload:** correction lines differ in shape from export lines. The stand-in takes any object and ignores ids (`docker/mock-payroll/Program.cs:8-14`). The smoke test `MockPayroll_ReceivesExport` posts a payload with no export id (`tests/StatsTid.Tests.Smoke/SmokeTests.cs:193-201`), so a deduplicating stand-in must accept that or the test changes.
- **Correction id:** none exists, yet the input formats "by correction id". The response, event and audit row would need it.
- **Lines versus content:** corrections collapse by wage type and whole month, so stored "correction lines" are not the export's line grain.
- **Restarting a dead-lettered event:**
  - Resetting the row to `RETRY_PENDING` keeps `attempts=10`, so one more failure kills it again (`SIR:620-623`).
  - Poison rows have no identity.
  - A reversal processed meanwhile is a no-op, because no lines existed (`SEE:~862-875`). A restarted §24 event then skips as `SKIPPED_VOIDED` (`SEE:~283-290`). §26 checks settlement state before request voiding (`SEE:~461-500`), so **(inferred)** a reversed one would fail again instead of skipping.
  - A §24 bucket reconciled by hand meanwhile skips safely (`SEE:~300-307`).
- **Missing code on a past date:** only the gap fill can supply a code for a past settlement boundary date, so P-10 depends on the S152 route. It also requires the boundary date to be before today.
- **HR follow-up register:** the input names undelivered exports. In a partial search I saw no row for a dead-lettered settlement event either.

# Refinement: S153, nothing is lost on the way to payroll (r1)

Date: 2026-12-23. Drafted by the Planning Drafter for the Orchestrator. Branch `s153-payroll-delivery`, read at `7b96f5de`. Bound by `.claude/plans/s153/rulings/r0.md`. Nothing was built or run: "confirmed" below means confirmed by reading.

Short names: **PES** = `Services/PayrollExportService.cs`, **RCS** = `Services/RetroactiveCorrectionService.cs`, **PP** = `Program.cs`, **SEE** = `Services/SettlementExportEmitter.cs`, **SIR** = `Services/SettlementInboxLineRepository.cs`, all in `src/Integrations/StatsTid.Integrations.Payroll/`. Tests are in `tests/StatsTid.Tests.Regression/`.

## Summary

**What goes wrong today.** When a month is exported, StatsTid first locks it and then tries once to send the lines to the payroll system. If that one attempt fails, the month is locked and says "exported", nobody tries again, and trying by hand is refused. Corrections of a paid month are calculated and recorded, but never sent. And if the answer to a correction is lost on its way back, asking again does not return its lines.

**What is true afterwards.**
- Locking a month and queueing its message happen together: both or neither.
- A small background sender delivers each message, in order for each employee, and keeps trying until payroll has said yes.
- Corrections go the same way as exports.
- Repeating an unchanged export gives the same export id. Repeating a correction with the same request number (token) gives the same answer.
- People can see what has not been delivered, how long it has waited, and the last error.
- A holiday payout that lacks a pay code waits for the code instead of being given up after about five minutes.

**What is given up.** The export answer no longer says "payroll has it", only "recorded and queued". A message payroll keeps refusing holds back that employee's later messages, on purpose. The route that turns correction lines typed by the caller into payroll text is removed.

## What You Asked For

Payroll delivery that loses nothing, covering four findings:

| Finding | In plain words | Where |
|---|---|---|
| QUAL-306 | The month is locked first and sent afterwards, once. A failure leaves it locked and unsent. | lock commit PES:463, message PES:486, send PES:491 |
| QUAL-258 | An unchanged repeat of a month with lines is always refused as "different content", because every calculation gets a new id and that id is part of the comparison. | compare PES:434; id in the sort key, `Services/PayrollExportManifest.cs:33` |
| QUAL-305 | A repeated correction loses the lines; correction lines are never sent; two equal requests at once can end in a server error. | early answer PP:672-683; insert RCS:593-618 |
| QUAL-066 | A payout that cannot be prepared is given up without an error in the log. | limit of 10 at SEE:116; writes at SEE:1016-1021 |

## What You Actually Need

One rule fixes most of this: **what we must tell payroll is saved in the same database transaction as the fact itself, and something else is responsible for sending it.** (A transaction is a group of writes that all happen or none do.) QUAL-306 and QUAL-258 must ship together: without a safe repeat, a person whose answer was lost still meets a refusal.

Three things that are easy to miss:

1. **"At least once", not "exactly once".** If payroll receives a message and the connection drops before its "yes" reaches us, we cannot know. We send the same message again with the same id, and the receiver must ignore an id it knows. A real payroll system must be able to do this; it is a requirement on that future integration.
2. **Order matters per employee.** A correction arriving before the export it corrects is meaningless. Between employees, order does not matter.
3. **Settlement payouts are still only prepared, not sent.** Their pay codes are placeholders (`SLS_TBD_…`) and the guard at PES:838-877 refuses them.

## Proposed Approach

### 1. What is stored

**New table `payroll_deliveries`**, owned by the payroll service. One row per message.

| Column | Meaning |
|---|---|
| `delivery_seq` BIGSERIAL, primary key | the order. Taken while the employee's payroll lock is held |
| `message_id` UUID, unique | the export id, or the correction's own id. Never changes on a resend |
| `kind` | `EXPORT` or `CORRECTION` |
| `employee_id`, `year`, `month` | whose month |
| `body` TEXT | the exact text sent. TEXT, because the JSONB type reformats what it stores |
| `created_at`, `next_attempt_at` | age, and when to try next |
| `attempt_count`, `last_attempt_at`, `last_error` | what has happened so far |
| `delivered_at` | empty = not delivered. There is no separate status column to disagree with it |

One index on `(employee_id, delivery_seq)` for undelivered rows. *Why not `outbox_messages` (init.sql:90-105)?* It has no employee, order or next-attempt time, and the External service shares it. This follows the lean in ruling 3. Earned by P-1, P-2, P-3 and P-9.

**New table `payroll_corrections`**: `correction_id` UUID (made by the server), `idempotency_token` UUID unique, `employee_id`, `year`, `month`, `answer` (the stored answer with its lines), `created_at`. Earned by P-6. It cannot be folded into `payroll_deliveries`, because a correction with no difference has an answer but no message.

**New column** `settlement_payroll_inbox.next_attempt_at`, may be empty. Earned by P-10.

No migration of old data: the database is reseeded. Payroll stops using `outbox_messages`, and `IdempotencyGuard`, used only by payroll (PP:168, :610), is deleted.

### 2. What each transaction writes

**Export** (the transaction starting at PES:289; locks and re-checks unchanged):
1. As today: take the locks, re-check inputs, insert the record, the event and the audit row.
2. New: if the record is new and has lines, insert the `payroll_deliveries` row.
3. Commit. The request itself never contacts payroll.

**Correction** (the transaction at RCS:380-624):
1. Take the pay-inputs and ledger locks as today (RCS:393, :398).
2. New, before any re-check: look the token up again. If another request has just used it, return that stored answer.
3. As today: re-check, compare, write the event and audit row, move the baseline (RCS:558-568).
4. New, instead of the marker at RCS:593-618: insert the `payroll_corrections` row and, if there are lines, the `payroll_deliveries` row.
5. Commit.

**Why the order is right.** The ledger lock belongs to one employee and is held until commit (`PayrollExportRecordRepository.cs:196-210`). So the number taken under it follows the order in which that employee's months and corrections were committed. `created_at` would not do: PostgreSQL's `NOW()` is the time the transaction *started*.

**One way in.** Both paths write messages through one method, and the settlement guard sits inside it (ruling 6). The export keeps its early check (PES:197), so a refusal still comes before any work.

### 3. The sender

A background service in payroll. It checks about every 2 seconds. Each turn handles one message in one database transaction:

1. Find one undelivered message that is due and has **no earlier undelivered message for the same employee**. Lock the row, skipping rows another copy has locked.
2. Send the stored text, waiting at most 30 seconds.
3. Success answer (2xx): set `delivered_at`. Anything else: add one to `attempt_count`, save a short `last_error` and set `next_attempt_at`. Commit.

| Situation | What happens |
|---|---|
| Pauses | 10 s, 20 s, 40 s and so on, up to 1 hour. It never gives up |
| Restart or crash | The row lock disappears with the connection, the row is still undelivered, and the same text and id are sent again |
| Two copies running | A locked row is skipped, and the employee's next message is not eligible while an earlier one is undelivered. So two different messages for one employee are never under way together |
| Hung connection | A 60-second limit on idle transactions, set for this transaction only, frees the row |
| `last_error` | Status code, or the error type and a shortened message. Never the receiver's response body, which could contain personal data |
| Tests | Test hosts remove the sender by type, exactly as they already do for the other pollers (`Payroll/PayrollHostFactory.cs:143-151`, `PayrollHostValidateOnBuildTests.cs:86-93`). No new setting. "One turn" is a public method that tests call directly, with a controlled clock |

*Holding a transaction open during a network call is normally avoided.* It is accepted here because one message is sent at a time on one connection, and the alternative (a "taken by" mark with an expiry) needs more columns and can let two copies send at once. The cost is throughput: if payroll hangs, each due employee costs up to 30 seconds per round.

*The honest corner.* A send we gave up on may still reach payroll late, even after the next message. That late one is always a repeat of an id payroll has already accepted, because the next message is only sent after a stored "yes". The receiver ignores it.

**Message text.** Export: `{messageId, kind, exportId, lines, exportedAt}`. Correction: `{messageId, kind, exportId, lines, correctedAt}`, where `exportId` is the month being corrected. Names use the same camelCase style as what is sent today.

**The stand-in** (`docker/mock-payroll/Program.cs:4-16`) learns to remember message ids and to answer 200 "already received" without storing twice. It still accepts a body without an id, which the smoke test sends (`SmokeTests.cs:193-203`). Its list also becomes safe for simultaneous calls. It forgets everything when restarted.

### 4. What the routes answer

**`POST /api/payroll/calculate-and-export`**

| Case | Answer |
|---|---|
| Recorded now | 200, `success: true` meaning **recorded**, plus `exportId` and `delivery` |
| Repeat, same lines and flex | 200, the original `exportId`, the current `delivery`. No second record, export event or message. The repeat does save its own calculation proof, as today |
| Repeat, something changed | 409 `payroll-export-conflict`, as today |
| A month skipped without a record (PES:348, :470) | 200 as today, `exportId` empty, `NOTHING_TO_SEND` |
| All other refusals | unchanged |
| "Calculation succeeded but payroll export failed", 422 (PP:571-585) | gone: that state no longer exists |

`delivery` is `PENDING`, `DELIVERED` or `NOTHING_TO_SEND`, and covers all the month's messages: one undelivered correction makes the month `PENDING`. Answering 200 follows the input's lean, and the pay-pin test accepts only 200.

**"Same lines" (QUAL-258).** Compare the new lines with the record's **current** lines, the ones in force after any correction. Ignore the calculation id and the order; compare amounts as numbers. Then compare flex as today (PES:450). `content_hash` and all stored reference files are untouched.

**`POST /api/payroll/recalculate`.** The checks before the token lookup are unchanged (PP:627-663), including "a departed person may not recalculate themselves". Then:

| Case (ruling 8) | Answer |
|---|---|
| Token known, same employee and month | 200 with the stored answer and the current `delivery`. Nothing is calculated, and a different reason or profile in the repeat is ignored |
| Token known, another employee or month | 409 `payroll-correction-token-used`. It does not say whose it was |
| Same token twice at once, same month | Both 200 with the same answer. The second waits for the lock and finds it in step 2 |
| Same token at once, different employees | One 200, one 409. The insert is `ON CONFLICT DO NOTHING`; zero rows means roll back and re-read |
| The first attempt failed | The token is still free, because nothing was saved |
| No token | The server makes one and returns it. Each such call is its own correction. A repeat after a lost answer finds no difference, and the first call's lines are already queued |
| No difference | Recorded (balances can still move), no message, `NOTHING_TO_SEND` |
| The month never had anything to send | The correction is sent as an ordinary one. Its lines say "original 0", so it stands alone |
| No export record | 422, as today |

The answer gains `correctionId`, `idempotencyToken` and `delivery`. The event is unchanged; its token links it to the new row.

**`POST /api/payroll/export-corrections` is removed** (PP:839-856). It formats whatever lines the caller types, the weakness for which the raw export routes were retired (SEC-054). I found no caller in the code or tests. Formatting *stored* lines instead would be a new read route that no criterion asks for. The formatter itself stays.

### 5. Payouts waiting for a pay code (ruling 7, QUAL-066)

- **Missing pay code** (SEE:327, :553, :738): the row stays `RETRY_PENDING` and does **not** use up one of the ten attempts. The pause equals the row's age, at least 30 seconds and at most 1 hour. When the code is added through the existing gap-fill route, the next try prepares the payout.
- **All other causes** keep the limit of ten.
- **Not-yet-due rows are left out of the poll.** This also matters because the poll takes the oldest 100 (SEE:110): otherwise 100 waiting payouts would block every newer one.
- **The log** gets an Error when a payout is given up, and a separate "waiting for a pay code" message.

### 6. What people see

**Undelivered list (ruling 12).** Drafted as option B in the open question: one read-only Backend route and one new tile on the Opfølgning page, for HR in their own organisations. It shows employee, month, kind, age, attempts and last error, plus payouts waiting for a code or given up. Rows whose employee is unknown are shown only to a GlobalAdmin. It copies an existing pattern (`HrFollowUpApprovalEndpoints.cs:164-188`; `FollowUpLists.tsx:459-478`). It has no "send" button. The Backend may read this payroll table but not write it, as ADR-034 D4 already allows for the export records.

**"Lønoplysningerne er ændret" (ruling 11).** The flag turns on whenever the month was recalculated, even when the pay is the same (`HrBackdateWorklistRepository.cs:425-452`). The smallest true fix is the text (`WorklistList.tsx:368`): **"Månedens lønlinjer er genberegnet siden denne rettelse"**. The caveat below it (:373-376) is adjusted to match. The flag's logic is unchanged.

## What happens at each point of failure

| # | Failure | Afterwards |
|---|---|---|
| a | Export saved, answer lost | Month locked, message queued. A repeat gives the same export id |
| b | Crash after the lock, before the message is written | Cannot happen: same transaction |
| c | Writing the message fails | Nothing is saved, the month is not locked, a retry works |
| d | Payroll down or answering an error | Retried with growing pauses; visible in the list |
| e | Payroll said yes, we could not save it | Sent again with the same id; payroll ignores it |
| f | Payroll never answers | Given up after 30 s, then as d |
| g | Payroll service restarts | The sender continues from the table |
| h | Repeat of an exported month | Unchanged: 200. Changed: 409 |
| i | Correction rolled back | Token free, no lines, baseline unmoved |
| j | Correction saved, answer lost | Same token gives the same lines, already queued |
| k | Correction made while the export is still undelivered | It waits behind the export |
| l | Sender crashes before or after sending | Same message again |
| m | Two sender copies | Never two different messages for one employee at once |
| n | One message permanently refused | That employee is held back and visible; everyone else continues |
| o | Payout lacks a pay code | Waits, visible, and is prepared once the code exists |

## Open Questions

**1. Who may see the undelivered list, and where?** No screen reaches the payroll service today, so this decides who gets to see that an employee's pay data is stuck.

| Option | Consequence |
|---|---|
| A. A route for GlobalAdmin only, no screen | Smallest. HR is not told that one of its employees is held back; someone must think to ask |
| **B. A tile on Opfølgning for HR, own organisations only (lean)** | HR sees it where it already looks for follow-up. HR cannot fix a technical fault, only report it. Adds one route and one tile |
| C. Both B and a technical view for GlobalAdmin | Most complete, more to build. A GlobalAdmin already sees everything in B |

Lean B: the failure this sprint removes is one nobody could see. P-9 needs either A or B.

## Assumptions

1. The future payroll system can ignore a message id it already knows. If not, it needs an adapter that does.
2. Any 2xx answer means "received and kept". Today's code reads the answer the same way (PES:491-504).
3. No real data exists, so reseeding is fine.
4. The JSON message is our own format, not the final SLS format.

## The "(inferred)" claims, checked

| Claim | Result |
|---|---|
| a. Commit succeeds, answer lost | General database behaviour; not checkable in our code. Harmless afterwards |
| f. 100-second wait on a hung payroll | .NET's documented default; payroll sets no limit (PP:37). Replaced by 30 s |
| `created_at` is not commit order | Follows from documented PostgreSQL behaviour |
| A number taken under the ledger lock follows commit order | Confirmed |
| Stored text and sent text differ in style | Confirmed for the stored side (PES:882-899); the sent side is .NET's default. Afterwards one text is both stored and sent |
| Retry without a token writes a zero-line event | Confirmed (RCS:491-539 has no guard). Kept, as harmless |
| Same token at once gives a 500 | Confirmed by reading (rethrown at RCS:605-617, and nothing catches it); not run |
| A correction of a month without lines is never sent | Confirmed (RCS:221-228, PES:479) |
| Payouts are given up after about 5 minutes | Confirmed: 10 attempts, 30 s apart (SEE:107, :116) |
| A reversed termination payout would fail instead of being skipped | **Wrong.** It is checked first and skipped (SEE:460-473) |
| `OutboxPublisher`'s duplicate recovery cannot work | Confirmed by reading (`OutboxPublisher.cs:286-317` queries inside an already failed transaction). Out of scope; to be registered |

## Acceptance Criteria

Levels: **D** = database test in CI, **H** = payroll test host with a database, **S** = smoke test on the full stack, **F** = frontend test. "Turn" = the test calls the sender's one-turn method with a fake receiver and clock.

- [ ] **P-1** (H) If the message cannot be written, the month is not locked: no record, event, audit row or message. *How:* a database trigger that refuses inserts into `payroll_deliveries`. With the trigger removed, the same export succeeds.
- [ ] **P-1b** (H) The same for a correction: baseline, event and token row are all unchanged.
- [ ] **P-2** (D) Payroll fails twice, then recovers: delivered without a human, not tried before its pause has passed, held once by the receiver. *How:* turns, with a **new sender object** on the same database between attempts to act as a restart.
- [ ] **P-2b** (D) Crash after sending, before saving: the same text and id are sent again and held once. *How:* the test cuts the sender's database connection while the receiver holds the request.
- [ ] **P-3** (D) An export and two corrections arrive in that order. While the first is refused, the later ones are not sent, and another employee's message is.
- [ ] **P-3b** (D) Two copies never have two different messages for one employee under way. *How:* two senders; the receiver holds the first request while the second takes a turn.
- [ ] **P-4** (H) An unchanged repeat gives 200, the same `exportId`, the true `delivery`, and no second record, export event or message. Also after a correction, compared with the corrected lines. A changed line or changed flex still gives 409.
- [ ] **P-5** (D) The HR flag turns on exactly as before; the worklist's backend tests pass unchanged. (F) The new text is shown.
- [ ] **P-6** (H) Same token, same month: the same lines and `correctionId`, one event, one message. For another employee or another month: 409. A no-difference correction repeats too.
- [ ] **P-6b** (H) Two calls at once with one token: same month, both 200 and identical; different employees, one 200 and one 409. Never 500. *How:* same month: the test holds the ledger lock until both wait, then releases it. Different employees: the test itself holds an uncommitted insert of the token until both wait on it, then rolls back.
- [ ] **P-6c** (H) A departed person repeating a used token for their own month still gets 403.
- [ ] **P-7** (H + turn) Correction lines reach the receiver once, equal to the lines in the answer. A no-difference correction sends nothing. A month first exported without lines sends its correction. `/export-corrections` answers 404.
- [ ] **P-8** (S) A month exported through the real route appears in the stand-in's received list with its `exportId` as message id. The smoke test already exports such a month (`PayrollCalcAuditSmokeTests.cs:116-129`). A test of the stand-in posts one id twice (held once) and a body without an id (accepted).
- [ ] **P-9** (H, F) The undelivered list shows age, attempts and last error; HR sees only its own organisations; an Employee and a Leader get 403; a delivered message leaves the list. No sender runs in the test hosts.
- [ ] **P-10** (D) A payout without a pay code is still waiting after more than ten tries. After the code is added, it is prepared without a restart. *How:* the test sets `next_attempt_at` back by SQL. Another cause still ends after ten, with one Error in the log.
- [ ] **P-11** The pay-pin tests PIN-1 and PIN-2 pass with their files unchanged.
- [ ] **P-12** (unit) A settlement line is refused by the shared way in, for a correction as well as for an export.

## Existing tests that must change

**Anything that breaks and is not listed here is a regression, not an update.**

| Test | Why |
|---|---|
| `Payroll/FlexLedgerCase3aHostTests.cs:139-160` | Expects 409 for an unchanged repeat; becomes 200 with the same id (ruling 2) |
| `Config/EmployeeHrFactsTests.cs:614-617` | A shared helper expects 409 on the repeat. In its regime-only case (:566) the segments are identical, so by reading the repeat is now unchanged and gives 200. The membership case should still give 409. **To be confirmed in CI** |
| `Payroll/RetroactiveCorrectionManifestTests.cs` about :385-475, :554-561 | Pins the marker and the thrown duplicate; becomes the stored answer |
| `Payroll/FlexLedgerHostTests.cs:400-416`, about :1047-1074; `FlexLedgerHostHarness.cs` (the pre-mark helper) | Pre-marks a token in `outbox_messages` and expects "Correction already processed" |
| `Payroll/RecalculateDepartedSelfTests.cs:135-160, :359, :412` | Same marker; the 403 it proves is kept as P-6c |
| `Payroll/MissingPayCodeRefusalTests.cs:133` | Checks for the absence of the old sentence |
| Counts of `outbox_messages`: `ManifestPersistenceHostTests:145, :212`, `PayrollActivityTypeRefusalTests:125, :264`, `PayrollRecordCoverageTests:120, :155`, `PayInputsLockRaceTests:328, :479, :559, :714`, `FlexCapExceptionRecheckTests:194, :260`, `MembershipCustomsRecheckTests:212`, `PayrollHostWeeklyTests:780`, `MissingPayCodeWorld:144` | **They would stay green and prove nothing**, since payroll no longer writes there. They must count the new tables |
| `Settlement/SettlementExportEmitterTests.cs:155-180, :189-220`; `Settlement15S17GodtgoerelseEmitterTests.cs:223` | Use a missing pay code as the cause of failed attempts or of giving up; the first and third become "waiting", the second needs another cause |
| `PayrollHostFactory`, `PayrollHostValidateOnBuildTests`, `PayrollExportRecordsTestSchema.cs:117-129` | Remove the sender; add the new tables |
| Classes that build `PayrollExportService` or `RetroactiveCorrectionService` by hand (six regression, seven unit) | Constructor change only; no assertion changes |
| `OpfoelgningPage.test.tsx` ("all ten tiles") | Eleven tiles, if option B |

`TransferPayrollBoundaryTests.cs:226` keeps its 409, because the transfer splits the lines; only its comment about the calculation id is outdated.

## Not in this sprint

| Left out | Why |
|---|---|
| Sending settlement payouts | Real SLS codes are missing (ruling 7) |
| The pre-filled correction form (HRP-031) | Ruling 10 |
| A "send now" or "set aside" button | Setting a message aside would break the order. We do not yet know how a real payroll system refuses |
| The SLS text format as the sent format | Waits for the SLS dialogue |
| A full circuit breaker (SYSTEM_TARGET:511) | Growing pauses per message are enough for one receiver |
| An export screen (HRP-022) | Separate wish |
| `OutboxPublisher` recovery, the External service's sender, SEC-048, the event-stream ownership point in ADR-018 D6 | Found or known; not needed for these findings |

## Risks & Conflicts

- **ADR-034 D2 says there is no background sender, and the lock is the handoff.** This sprint reverses that sentence. It needs an amendment, written by the Orchestrator before the build. The lock itself keeps its meaning: recorded, not received.
- **One bad message holds back one employee, without limit.** This is chosen: the alternative is wrong order. The list is the only signal.
- **Personal data.** `body` and `answer` hold pay lines as copies. `payroll_export_records` already stores the same kind of data, but the copies must be covered by any later deletion rule.
- **Tests that pass without proving anything** (the count tests above) are the most likely mistake in the build. Each changed count needs a positive case.
- **`EmployeeHrFactsTests`** was not in the census; similar repeat tests may surface in CI. Each needs a reason before it is changed.
- Docker does not run locally, so most criteria are first proven in CI.
- **Records owed by the Orchestrator:** the ADR-034 amendment, ARCHITECTURE, the generated schema document and API description, DEP-004, and the quality and HR registers.

## Size

It fits one sprint, at about six tasks: (1) schema, shared way in and export with the repeat compare; (2) sender and stand-in; (3) corrections; (4) payouts waiting for a code; (5) the list and its tile, with the HR text; (6) the test sweep and smoke test. Task 1 comes first. Tasks 2, 3 and 4 can then run side by side, except that 3 and 4 both touch payroll's shared test files.

**If it must be cut:** first the tile (fall back to option A, so P-9 still holds), then section 5 (P-10, QUAL-066). QUAL-305 comes after 306 and 258. **QUAL-258 and QUAL-306 are never separated.**

## Readiness

**PARTIALLY READY.** The design is complete and binding rulings are followed. Question 1 is open; only task 5 depends on it.

To go deeper, consider: *what should HR actually do when an employee has been held back for a week, and who do they call?* The list shows the problem; the answer to that decides whether a later sprint needs an action beside it.

## Revision history

- **r1**, 2026-12-23: first draft, from the input, the two censuses and rulings r0. One census claim corrected (the reversed termination payout).

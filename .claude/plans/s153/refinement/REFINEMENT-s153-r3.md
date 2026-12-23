# Refinement: S153, nothing is lost on the way to payroll (r3)

Date: 2026-12-23. Drafted by the Planning Drafter for the Orchestrator. Branch `s153-payroll-delivery`; product code as at `7b96f5de`. Bound by `rulings/r0.md`, `step4-c1.md`, `step4-c2.md` and `owner.md` in `.claude/plans/s153/rulings/`. Replaces r2 and stands alone. Both review lenses approved r2 with small warnings; this version works those in, and the plan review (Step 0b) checks them. Nothing was built or run: "confirmed" means confirmed by reading.

Short names: **PES** = `Services/PayrollExportService.cs`, **RCS** = `Services/RetroactiveCorrectionService.cs`, **PCS** = `Services/PeriodCalculationService.cs`, **PP** = `Program.cs`, **SEE** = `Services/SettlementExportEmitter.cs`, **SIR** = `Services/SettlementInboxLineRepository.cs`, all in `src/Integrations/StatsTid.Integrations.Payroll/`. Tests are in `tests/StatsTid.Tests.Regression/`.

## Summary

**What goes wrong today.** An exported month is locked first and sent to payroll afterwards, once. If that attempt fails, the month says "exported", nobody tries again, and trying by hand is refused. Corrections of a paid month are recorded but never sent. They also compare only the month's total per pay code, so hours moved from one part of a month to another are missed.

**What is true afterwards.**
- Locking a month and queueing its message happen together: both or neither.
- A background sender delivers the messages in order for each employee, and keeps trying until payroll has said yes.
- Corrections go the same way, and describe the month part by part.
- Repeating an unchanged export gives the same export id. Repeating a correction with the same request number (token) gives the same answer.
- HR sees, for its own organisations, what has not reached payroll, for how long, and why.
- Nobody can correct their own month.
- A holiday payout that lacks a pay code waits for it instead of being given up after about five minutes.
- A payout of særlige feriedage (the extra paid days off) is handled one way only: prepared for payroll, or settled by hand.

**What is given up.** The export answer says "recorded and queued", not "payroll has it". A message payroll keeps refusing holds back that employee's later messages, on purpose. The route that formats correction lines typed by the caller is removed. A correction that only splits the month differently now sends lines although the pay is the same (section 3); the owner was told on 2026-12-23.

## What You Asked For

| Finding | In plain words | Where |
|---|---|---|
| QUAL-306 | The month is locked first and sent afterwards, once. | lock commit PES:463, message PES:486, send PES:491 |
| QUAL-258 | An unchanged repeat is refused as "different content", because each calculation's new id is part of the comparison. | compare PES:434; `Services/PayrollExportManifest.cs:60-65` hashes the whole line, id included |
| QUAL-305 | A repeated correction loses its lines; correction lines are never sent; two equal requests at once can end in a server error. | early answer PP:672-683; insert RCS:593-618 |
| QUAL-066 | A payout is given up without an error in the log. | limit SEE:116; SEE:1016-1021 |
| QUAL-347 (found in review) | A correction sees only the month's total per pay code, so moved hours are missed. | RCS:743-802 |
| QUAL-349 (found in review) | Særlige feriedage can be both prepared for payroll and settled by hand. | SEE:687-690; `VacationSettlementEndpoints.cs:1348-1360` |

## What You Actually Need

**What we must tell payroll is saved in the same database transaction as the fact itself, and something else is responsible for sending it.** (A transaction is a group of writes that all happen or none do.) QUAL-306 and QUAL-258 ship together: without a safe repeat, a person whose answer was lost still meets a refusal. Corrections may only be sent once they are complete, so QUAL-347 ships with QUAL-305.

- **"At least once", not "exactly once".** If the connection drops before payroll's "yes" reaches us, we send the same message again with the same id. The receiver must ignore an id it knows.
- **Order matters per employee**, not between employees.
- **Settlement payouts are still only prepared, not sent.** Their pay codes are placeholders, and the guard at PES:838-877 refuses them.

## Proposed Approach

### 1. What is stored

**New table `payroll_deliveries`**, owned by payroll, one row per message:

| Column | Meaning |
|---|---|
| `delivery_seq` BIGSERIAL, primary key | the order, taken while the employee's payroll lock is held |
| `message_id` UUID, unique | the export id, or the correction's own id |
| `kind`, `employee_id`, `year`, `month` | `EXPORT` or `CORRECTION`, and whose month |
| `body` TEXT | the exact text sent (JSONB would reformat it) |
| `created_at`, `next_attempt_at` | age, and when to try next |
| `attempt_count`, `last_attempt_at`, `last_status_code`, `last_error` | what has happened. A failed attempt without a status code means payroll was not reached |
| `delivered_at` | empty = not delivered |

It has two indexes: `(employee_id, delivery_seq)` for undelivered rows, which the sender uses, and `(employee_id, year, month)`, which every export and correction answer uses to find `delivery`. `outbox_messages` (init.sql:90-105) is not used: it has no employee, order or next-attempt time, and the External service shares it. Earned by P-1, P-2, P-3, P-9.

**New table `payroll_corrections`**: `correction_id` UUID (made by the server), `idempotency_token` UUID unique, `employee_id`, `year`, `month`, `answer`, `created_at`. Needed because a correction without lines has an answer but no message. Earned by P-6.

**Two new columns on `settlement_payroll_inbox`**, both may be empty: `next_attempt_at`, and `missing_pay_code` (the pay type, agreement, OK version and position that lack a code; empty = not waiting). Earned by P-10 and P-9.

Rows are kept after delivery. `body` and `answer` are written once and never changed. The database is reseeded, not migrated. Payroll stops using `outbox_messages`, and `IdempotencyGuard`, used only at PP:168 and :610, is deleted.

### 2. What each transaction writes

**Export** (starts PES:289; locks and re-checks unchanged): record, event and audit row as today. New: if the record is new and has lines, also the `payroll_deliveries` row. Commit. The request itself never contacts payroll.

**Correction** (RCS:380-624):
1. Take the pay-inputs and ledger locks as today (RCS:393, :398).
2. New, before any re-check: look the token up again. If it has just been used, return that stored answer.
3. As today: re-check, compare (section 3), write the event and audit row, move the baseline (RCS:558-568).
4. New, instead of RCS:593-618: insert the `payroll_corrections` row and, if there are lines, the `payroll_deliveries` row. Commit.

**Why the order is right.** The ledger lock is per employee and held until commit (`PayrollExportRecordRepository.cs:196-210`), so numbers taken under it follow the order of commits. `created_at` would not: PostgreSQL's `NOW()` is when the transaction *started*.

**One way in.** Both paths write messages through one method with the settlement guard inside it. The export keeps its early check (PES:197).

### 3. A correction compares the month part by part

**What identifies a line.** A month is cut into parts when something changes inside it, for example a transfer. Each export line carries its part's dates and OK version (PCS:5097-5102). The evidence for the key:

| Question | What the code shows |
|---|---|
| Can two lines share pay code, dates and OK version? | **Yes, with different pay types.** Sickness and parental leave both have code `SLS_0540` (init.sql:239, :1329). One month can hold both |
| Can two lines be equal in every field? | **Yes.** The rules make one line per registration, and the date is dropped (`NormCheckRule.cs:53-59`, `PayrollMappingService.cs:87-109`). Two ordinary 7.4-hour days are two equal lines |
| Can one pay type come from two rules? | No. Normal hours, on-call, absences and paid-out flex each come from one rule; overtime and supplements give no lines yet. The rule adds nothing to the key |

**The key is pay code + part start + part end + OK version + pay type** (`WageType`, `PeriodStart`, `PeriodEnd`, `OkVersion`, `SourceTimeType`). Without the pay type, changing a sick day to parental leave would give no correction line. All lines with the same key are added together before comparing, since equal lines cannot be told apart. The rule name is carried but not matched on.

**The result.** One correction line per key whose hours or amount changed, with its own part's dates and OK version. A part that disappears gives "corrected 0"; a new part gives "original 0". The answer's fields are the same as today.

**What payroll must do with a message.** Each line names what it replaces through its five key fields. "Corrected" is the **new total for that key**, not something to add; 0 hours and 0 amount means it is gone. An export's lines are added together per key. This is the message contract, and the test receiver follows it.

**Worked example.** Mette, 7.40 hours each weekday in June 2026. A transfer on 15 June cuts the month. Pay code `SLS_0110`, OK26, normal hours.

| Message | What happened | Lines sent | Payroll then holds |
|---|---|---|---|
| Export | | 1-14 June: 10 days; 15-30 June: 12 days | 1-14: **74.00**; 15-30: **88.80** |
| Correction 1 | 2 hours belong on 15 June, not 12 June | 1-14: 74.00 → 72.00; 15-30: 88.80 → 90.80 | 1-14: **72.00**; 15-30: **90.80** |
| Correction 2 | the transfer was really on 17 June | 1-14: 72.00 → 0; 15-30: 90.80 → 0; 1-16: 0 → 88.80; 17-30: 0 → 74.00 | 1-16: **88.80**; 17-30: **74.00** |

The month is 162.80 hours throughout. **Today both corrections send nothing**, while the stored baseline moves on.

**A consequence to know.** Recording a transfer in a paid month and then correcting it now sends lines although the pay is the same: the old part to 0, the new parts in. That follows from ruling 1. It reverses what an S148 test pins on purpose (`TransferPayrollNormTests.cs:127-143`).

**`FlexDelta`** is, on a flex line, **the corrected paid-out flex hours of that line's own key**, and 0 for a key that goes away. On every other line it is empty.

That differs from today in two cases. Today every flex line carries the whole month's new paid-out hours (RCS:717-728, :801), so a month in several parts, or one whose flex pay code changed, would count the same hours more than once. For a month in one part with the same pay code before and after, the value is the same as today.

**The event** keeps its fields. `CorrectionLineCount` counts the new lines. `TotalDifferenceHours` (RCS:501) keeps today's meaning, the change per pay code over the month; otherwise a pure transfer would be logged as hundreds of changed hours. For a pure transfer it is therefore 0 although there are lines. **The event's comment says that the count and the total use different grains.**

**Months before flex tracking** keep today's rule (RCS:449-454): a paid-out flex line is left out of the comparison and stays in the baseline.

### 4. The sender

A background service in payroll. It repeats turns until nothing is due, then waits about 2 seconds. All times come from the injected clock, passed in as parameters, never SQL `NOW()`. One turn is one database transaction:

1. Find one due, undelivered message with **no earlier undelivered message for the same employee**. Lock the row, skipping rows another copy has locked.
2. Send the stored text, waiting at most 30 seconds.
3. Add one to `attempt_count`. Success (2xx): set `delivered_at`. Otherwise: save the status code or a shortened error, and set `next_attempt_at`. Commit. Log each attempt with message id, employee, month, attempt number and status.

| Situation | What happens |
|---|---|
| Pauses | 10 s, 20 s, 40 s and so on, up to 1 hour. It never gives up |
| Restart or crash | The lock disappears with the connection. The same text and id are sent again |
| The sender stalls | A 60-second limit on idle transactions, for this transaction only, frees the row |
| Tests | Test hosts remove the sender by type, as they do for the other pollers (`Payroll/PayrollHostFactory.cs:143-151`, `PayrollHostValidateOnBuildTests.cs:86-93`). The two limits are constructor values, so a test can shorten them; no new setting |

**What is promised about order.** Payroll **accepts** an employee's messages in order. The next message is sent only after a stored "yes" to the one before. A stalled copy may still send an *accepted* message late, even while the next one is under way. That is always a repeat of a known id, and is ignored. **The receiver must check the id and store the message in one step.**

Holding a transaction open during a network call is normally avoided. It is accepted here because one message is sent at a time, and a "taken by" mark with an expiry would need more columns. The cost: if payroll hangs, each due employee takes up to 30 seconds per round.

**Message text.** Export: `{messageId, kind, exportId, lines, exportedAt}`. Correction: `{messageId, kind, exportId, manifestId, lines, correctedAt}`; `manifestId` is the calculation's id, so a message can be traced to its proof.

**The stand-in** (`docker/mock-payroll/Program.cs`) remembers ids, checks and stores in one step, and answers 200 "already received" for a known id. It still accepts a body without an id (`SmokeTests.cs:193-203`). It forgets everything on restart.

### 5. What the routes answer

**`POST /api/payroll/calculate-and-export`**

| Case | Answer |
|---|---|
| Recorded now | 200, `success: true` meaning **recorded**, plus `exportId` and `delivery` |
| Repeat, same lines and flex | 200, the original `exportId`, the current `delivery`. No second record, export event or message. The repeat saves its own calculation proof, as today |
| Repeat, something changed | 409 `payroll-export-conflict`, as today |
| A month skipped without a record (PES:470) | 200 as today, `exportId` empty |
| "Calculation succeeded but payroll export failed", 422 (PP:571-585) | gone: that state no longer exists |
| All other refusals | unchanged |

**`delivery` always covers all of the month's messages**: `PENDING` if any is undelivered, `DELIVERED` if all are, `NOTHING_TO_SEND` only if the month has none. That a correction changed nothing is seen from its empty lines.

**"Same lines"** means the same lines, each as many times. Every field except the calculation id must match, amounts by value (2.0 = 2.00), and an empty text differs from a missing one. The comparison is with the record's **current** lines, after any correction. Then flex as today (PES:450). `content_hash` is untouched.

**`POST /api/payroll/recalculate`**

*Nobody corrects their own month (owner, OQ-2).* If the caller is the employee, the answer is 403: "An employee cannot correct their own month". This comes before the token lookup and any database read, so it reveals nothing about the month or the person's employment. It **replaces** the departed-person guard (PP:651-663), which refused only those who had left: one rule, one sentence, one log name. A caller whose sign-in carries no id is refused too, since we cannot tell whose month it is (my addition). One GlobalAdmin can still correct other people's months alone.

| Case | Answer |
|---|---|
| Token known, same employee and month | 200 with the stored answer and the current `delivery`. Nothing is calculated; a different reason or profile is ignored |
| Token known, another employee or month | 409 `payroll-correction-token-used`. It does not say whose it was |
| Same token twice at once, same month | Once one has committed, the other answers with the stored result. If its own calculation or a check fails, it **looks the token up once more** before answering with that failure |
| Same token at once, different employees | One 200, one 409 (`ON CONFLICT DO NOTHING`; zero rows: roll back and re-read) |
| The first attempt failed | The token is still free, because nothing was saved |
| No token | The server makes one and returns it. Each such call is its own correction. A repeat after a lost answer finds no difference, and the first call's lines are already queued |
| No difference | Recorded, since balances can still move. No message |
| The month never had anything to send | Sent as an ordinary correction. Its lines say "original 0" |
| No export record | 422, as today |

The answer gains `correctionId`, `idempotencyToken` and `delivery`.

**`POST /api/payroll/export-corrections` is removed** (PP:839-856). It formats whatever the caller types, the weakness the raw export routes were retired for (SEC-054). No caller exists in `src`, `tests`, `frontend/src` or `tools`. The formatter stays.

### 6. Payouts waiting for a pay code

- **Missing pay code** (SEE:327, :553, :738): the row stays `RETRY_PENDING`, `missing_pay_code` is filled, and **none of the ten attempts is used**. The pause equals the row's age, between 30 seconds and 1 hour. When the code is added through the gap-fill route, the next try prepares the payout.
- **Other causes** keep the limit of ten. Giving up writes an Error to the log.
- **The poll leaves out rows that are not due.** Today it takes the oldest 100 (SIR:86-109), so 100 waiting payouts would block every newer one.
- **A payout reversed while it waits** is skipped, as today, because that check comes before the code lookup (SEE:283, :460, :702).
- **A payout settled by hand while it waits** is skipped for ordinary holiday (SEE:296). For særlige feriedage it is not; see next.

**Særlige feriedage: one way only, checked from both sides (QUAL-349).** For ordinary holiday the machine and the manual route each check whether the other has already handled the payout. For særlige feriedage neither does:

| Order | Today | Afterwards |
|---|---|---|
| Settled by hand first, then the machine | Prepared as well. The check is left out because "there is NO §15/§17 operator-reconciliation surface" (SEE:687-690), but the manual route accepts any payout that is not a termination (`VacationSettlementEndpoints.cs:1307-1330`) | Skipped, like ordinary holiday (SEE:296) |
| Prepared first, then settled by hand | Accepted. The manual route looks only for the ordinary bucket, `AUTO_PAYOUT_24` (`VacationSettlementEndpoints.cs:1348-1360`) | Refused with 409. The route also looks for `GODTGOERELSE_S15S17` (SEE:97) |

Both sides hold the same employee lock, so they cannot pass each other. This is built on its own and **stays if the waiting part is cut**.

### 7. What people see

**The tile (owner, OQ-1 = B).** A read-only Backend route and one new tile on Opfølgning, for HR in its own organisations. A GlobalAdmin sees everyone. It shows employee, month or holiday year, kind, waiting time, number of attempts and reason. No "send now" button. A departed employee is shown too. It copies `HrFollowUpApprovalEndpoints.cs:164-188` and `FollowUpLists.tsx:459-478`.

**HR sees one of five fixed reasons**; the route never returns the raw error text to HR, only to a GlobalAdmin:

| Reason | When |
|---|---|
| Refused by payroll | the last answer was 4xx: something is wrong with the message |
| A fault at payroll | the last answer was 5xx, or anything else that is not a yes |
| Payroll could not be reached | the last attempt got no answer |
| Waiting for a pay code, and which one | `missing_pay_code` is filled |
| Given up | payroll's preparation has stopped trying: after ten tries, or after one when the event cannot be read or the payout collides with an existing line. The number of tries is shown beside it |

A message waiting behind an earlier one, or not yet tried, shows only its waiting time.

**When a row leaves the list.** A message leaves when delivered. A payout leaves when prepared, reversed or settled by hand. **For "reversed" and "settled by hand" the list reads the settlement row itself**, not payroll's inbox: the inbox only learns of it at the machine's next try, up to an hour later, and never for a payout already given up.

**Given-up payouts: HR sees only those it can clear itself**, meaning those the "settled by hand" route accepts: settled, with payout days, not a termination, not yet reconciled, and not already prepared. All other given-up payouts, including terminations and events that could not be read, are shown **to a GlobalAdmin only**, because HR has no way to clear them. The GlobalAdmin cannot clear them in the product either, and the HRP row says so in those words. A read of `vacation_settlements`, the Backend's own table, and of payroll's prepared lines decides it.

**What the Backend may read.** ADR-034 D4 covers only `payroll_export_records`, so the amendment names these reads:

| Table (owner: payroll) | Fields | Reader |
|---|---|---|
| `payroll_deliveries` | message id, kind, employee, year, month, times, attempts, status code, error | the tile's route |
| `settlement_payroll_inbox` | event id, settlement key, status, attempts, times, `missing_pay_code`, error | the tile's route |
| `settlement_export_lines` | settlement key and bucket: "is it already prepared?" | the tile's route; the manual route reads it already |

It never writes them and **never selects `body` or `answer`**.

**"Lønoplysningerne er ændret".** The flag compares the hash of the month's lines (`HrBackdateWorklistRepository.cs:425-428`). It says "Ja" after every recalculation with lines, even when the pay is the same, and "Nej" after one without lines. The logic stays; the text (`WorklistList.tsx:368`, caveat :373-376) becomes:

> **Månedens gemte lønlinjer er skiftet ud siden denne rettelse: Ja/Nej**
> *"Ja" betyder, at måneden er genberegnet, også hvis lønnen er den samme. "Nej" kan også være en genberegning af en måned uden lønlinjer. Viser ikke, hvor længe sagen har ventet.*

The caveat's first two sentences are for month rows only.

## What happens at each point of failure

| # | Failure | Afterwards |
|---|---|---|
| a | Export saved, answer lost | Locked and queued. A repeat gives the same export id |
| b | Crash after the lock, before the message | Cannot happen: same transaction |
| c | Writing the message fails | Nothing is saved; a retry works |
| d | Payroll down, or answers an error | Retried with growing pauses; visible on the tile |
| e | Payroll said yes, we could not save it | Sent again with the same id; ignored |
| f | Payroll never answers | Stopped after 30 s, then as d |
| g | Payroll service restarts | The sender continues from the table |
| h | Repeat of an exported month | Unchanged: 200. Changed: 409 |
| i | Correction rolled back | Token free, baseline unmoved |
| j | Correction saved, answer lost | The same token gives the same lines, already queued |
| k | Correction made while the export is undelivered | It waits behind the export |
| l | Two copies, one stalls | The late send is a known id and is ignored |
| m | One message refused for good | That employee is held back and visible; others continue |
| n | Payout lacks a pay code | Waits, visible, prepared once the code exists |

## Open Questions

None. The owner has ruled OQ-1 (the tile) and OQ-2 (nobody corrects their own month).

## Assumptions

1. The payroll system can ignore a known id, checking and storing in one step, and replaces totals per key as section 3 says. Otherwise it needs an adapter.
2. A correction can name an `exportId` payroll never received (a month first exported without lines).
3. Any 2xx answer means "received and kept", as today's code reads it (PES:491-504).
4. The JSON message is our own format. The SLS text line has no pay type (`SlsExportFormatter.cs:12, :67`), so there sickness and parental leave could not be told apart. That is for the SLS dialogue.
5. No real data exists, so reseeding is fine.

## The "(inferred)" claims, checked

| Claim | Result |
|---|---|
| Commit succeeds, answer lost; 100-second wait on a hung payroll; `created_at` is not commit order | Documented .NET and PostgreSQL behaviour, not visible in our code |
| A number taken under the ledger lock follows commit order | Confirmed; both review lenses agree |
| Stored and sent text differ in style | Confirmed for the stored side (PES:882-899). Afterwards one text is both |
| Retry without a token writes a zero-line event | Confirmed (RCS:491-539). Kept, as harmless |
| Same token at once gives a 500 | Confirmed by reading (RCS:605-617, nothing catches it); not run |
| A correction of a month without lines is never sent | Confirmed (RCS:221-228) |
| Payouts are given up after about 5 minutes | Confirmed: 10 tries, 30 s apart (SEE:107, :116) |
| A reversed termination payout would fail instead of being skipped | **Wrong**: it is skipped (SEE:460-473) |
| `OutboxPublisher`'s duplicate recovery cannot work | Confirmed by reading (`OutboxPublisher.cs:286-317`). Out of scope; to be registered |

## Acceptance Criteria

Levels: **U** = unit, **D** = database test in CI, **H** = payroll test host, **B** = Backend test host, **S** = smoke test, **F** = frontend. "Turn" = the test calls the sender's one-turn method with a fake receiver and clock.

- [ ] **P-1** (H) If the message cannot be written, the month is not locked: no record, event, audit row or message. *How:* a database trigger refuses the insert; without it the same export succeeds. The same for a correction: baseline, event and token unchanged.
- [ ] **P-2** (D) Payroll fails twice, then recovers: delivered without a human, not before its pause has passed, held once. A **new sender object** between attempts acts as the restart. The database connection cut after sending gives the same text and id again, held once.
- [ ] **P-2b** (D) With shortened limits: a receiver that never answers is a failed attempt, and a stalled sender's row is freed for another copy.
- [ ] **P-3** (D) An export and two corrections: while the first is refused the later ones are not sent, and another employee's message is. One call empties the queue of everything due.
- [ ] **P-3b** (D) Copy A takes message 1 and stalls **before** sending, past the idle limit. Copy B delivers 1 and starts 2. A wakes and sends 1. The receiver has accepted 1, then 2, each once.
- [ ] **P-4** (H) An unchanged repeat gives 200, the same `exportId`, the true `delivery`, and no second record, export event or message; also after a correction. Changed lines or flex give 409.
- [ ] **P-4b** (U) "Same lines": reordered = same; 2.0 and 2.00 = same; only the calculation id differs = same; one line twice against once = different; empty against missing text = different; each other field changed = different.
- [ ] **P-5** (D) The flag's backend tests pass unchanged. (F) The new text is shown, for a month row only.
- [ ] **P-6** (H) Same token, same month: the same lines and `correctionId`, one event, one message; also for a correction without lines. Another employee or month: 409.
- [ ] **P-6d** (H) A repeated token never calculates, also when the reason or the profile differs. *How:* the fake rule engine counts its calls; the repeat adds none, and the month's stored calculations are unchanged.
- [ ] **P-6b** (H) Two calls at once with one token. Same month: both 200 and equal (*how:* the test holds the ledger lock until both wait). Different employees: one 200, one 409 (*how:* the test holds an uncommitted insert of the token until both wait, then rolls back). Never 500.
- [ ] **P-6c** (H) The second call's calculation fails after the first has committed: it answers 200 with the stored result. *How:* the fake rule engine holds the second call, then fails it.
- [ ] **P-7** (H + turn) Correction lines reach the receiver once, equal to the answer's. No lines, no message. A month exported without lines sends its correction. A correction without lines, while the export is pending, says `PENDING`. `/export-corrections` answers 404.
- [ ] **P-8** (S) A month exported through the real route appears in the stand-in's list with its `exportId` as message id (`PayrollCalcAuditSmokeTests.cs:116-129` already exports one). One id posted twice is held once, also when posted at the same time. A body without an id is accepted.
- [ ] **P-9** (B) The list shows undelivered messages, waiting payouts with their missing code, and given-up payouts, each with waiting time, attempts and reason: a 4xx, a 5xx and no answer give three different reasons. HR sees only its own organisations, a departed employee included. **HR's answer never contains the raw error text**; a GlobalAdmin's does. An unclearable, already prepared or unreadable given-up payout is seen only by a GlobalAdmin. Employee and Leader get 403. A row leaves when delivered, prepared, reversed or settled by hand; for the last two **at once**, before the machine has tried again. (F) The tile shows it.
- [ ] **P-9b** (H) A structural check: no test host has the sender among its services, and the real host does.
- [ ] **P-10** (D) A payout without a pay code still waits after more than ten tries, and is prepared without a restart once the code is added. Another cause ends after ten, with one Error in the log.
- [ ] **P-10b** (D) 100 payouts not yet due, then one that is ready: the ready one is prepared and the others are untouched.
- [ ] **P-10c** (D) A payout reversed, or settled by hand, while it waits is skipped after the code is added. Ordinary holiday and særlige feriedage; termination for reversal only. (D, B) **Særlige feriedage, without any waiting:** settled by hand first, then the machine: no line is prepared. Prepared first, then settled by hand: 409, and the settlement row is unchanged.
- [ ] **P-11** PIN-1 and PIN-2 pass, files unchanged.
- [ ] **P-12** (U) A settlement line is refused by the shared way in, for a correction as for an export.
- [ ] **P-13** (U, then H + turn) **Applying a month's messages in order gives the record's current totals for every key.** Cases: the worked example; hours moved between parts, and between OK versions, with an equal total; a part removed; a part added; sick day changed to parental leave; hours unchanged but amount changed; a month before flex tracking. Each line's "original" equals what the receiver held.
- [ ] **P-13b** (U) Two parts with paid-out flex: each line carries its own part's hours. A changed flex pay code: the old line says 0, the new one the hours. A flex key that disappears: 0. A line that is not flex: empty.
- [ ] **P-13c** (H) A pure move of hours gives lines, and the event's `TotalDifferenceHours` is 0. A real change of 2 hours gives 2.
- [ ] **P-14** (H) A GlobalAdmin gets 403 for their own month, employed or departed, with a new or a used token, and nothing is written. The answer is the same whether or not the month was exported. Another GlobalAdmin gets 200.
- [ ] **P-14b** (H) A caller whose sign-in carries no id gets 403 for anyone's month, before any read: the same for a month that was never exported and for a known token. Nothing is written.

## Existing tests that must change

**Anything that breaks and is not listed here is a regression, not an update.** Each task carries its own rows.

| Test | Why |
|---|---|
| `Payroll/FlexLedgerCase3aHostTests.cs:139-160` | Unchanged repeat: 409 becomes 200 |
| `Config/EmployeeHrFactsTests.cs:614-617` | A shared helper expects 409. In its regime-only case (:566) the repeat is, by reading, now unchanged and gives 200. **CI must confirm** |
| `Payroll/RetroactiveCorrectionManifestTests.cs`, about :385-475, :554-561 | The marker and thrown duplicate become the stored answer |
| `Payroll/FlexLedgerHostTests.cs:400-416`, :1047-1074; `FlexLedgerHostHarness.cs:618` | Pre-marks a token in `outbox_messages` |
| `tests/StatsTid.Tests.Unit/Slice3bSentinelCoverageTests.cs:157-169` | Requires the refusal of placeholder pay codes to be in PES. The refusal moves to the shared way in, so the test must point there |
| `Payroll/MissingPayCodeRefusalTests.cs:133` | Checks that the old sentence is absent |
| **New grain:** `Payroll/RetroactiveCorrectionWindowTests.cs:185-196` | A leaver on 15 April: today one line for the month; now 1-30 April to 0, and 1-15 April new |
| **New grain:** `Payroll/TransferPayrollNormTests.cs:127-143` | Pins "a pure transfer sends nothing" and names this key as its red condition; becomes three lines per key, sum 0 |
| **Own month:** `Payroll/RecalculateDepartedSelfTests.cs:111, :132, :155` | Still 403, with the new sentence; its marker helpers (:359, :412) move to the new table |
| **Own month:** same file, :187 | An employed GlobalAdmin's own month: 200 becomes 403. The "other employee" case (:165) stays 200 |
| Counts of `outbox_messages`: `ManifestPersistenceHostTests:145, :212`, `PayrollActivityTypeRefusalTests:125, :264`, `PayrollRecordCoverageTests:120, :155`, `PayInputsLockRaceTests:328, :479, :559, :714`, `FlexCapExceptionRecheckTests:194, :260`, `MembershipCustomsRecheckTests:212`, `PayrollHostWeeklyTests:780`, `MissingPayCodeWorld:144` | **They would stay green and prove nothing.** They must count the new tables |
| `Settlement/SettlementExportEmitterTests.cs:155-180, :189-220`; `Settlement15S17GodtgoerelseEmitterTests.cs:223` | Use a missing pay code as the failure; the first and third become "waiting", the second needs another cause |
| `Payroll/PayrollHostFactory.cs`, `PayrollHostValidateOnBuildTests.cs`; `PayrollExportRecordsTestSchema.cs:117-129` | Remove the sender; add the new tables |
| `Migrations/HarnessDdlMatchesInitSqlTests.cs:95-101` | The drift guard gains the two new tables |
| Classes that build the export or correction service by hand (six regression, seven unit) | Constructor only |
| `OpfoelgningPage.test.tsx` ("all ten tiles") | Eleven |

**Who signs in as the corrected employee?** The own-month rule can break any test that does, so all 44 test files that name the route or its method were searched. Only `RecalculateDepartedSelfTests.cs` does: the four cases in the table. Every other caller signs in as a fixed administrator (for example `FlexLedgerHostHarness.cs:310`, `PayInputsLockTestKit.cs:298`, `DatedConfigPayrollTests.cs:59`, `LeaverRecalculateGuardTests.cs:52`). `SickCodeVocabularyPayrollTests.cs:557` makes an employee sign-in, but its corrections go through the shared administrator (:523). The search was by reading.

Checked and unchanged by the new grain: `StoredWageCodeMappingChangeTests` and `StoredWageCodeRouteRefillTests` (only one part moves), `FlexCapCrossingTests` and `MissingPayCodeRefusalTests` (one part). `TransferPayrollBoundaryTests.cs:226` keeps its 409. The only hand-written copy of `settlement_payroll_inbox` (`SettlementInboxMigrationTests.cs:94`) is an old shape on purpose, so the drift guard does not cover it.

## Not in this sprint

| Left out | Why |
|---|---|
| Sending settlement payouts | Real SLS codes are missing |
| The pre-filled correction form (HRP-031), an export screen (HRP-022) | Ruled out; separate wish |
| A "send now" or "set aside" button | Ruled out by the owner; setting aside would break the order |
| A second person's approval of every correction | Not chosen; may return after Statens Brugeradministration |
| The SLS text format as the sent format | Waits for the SLS dialogue |
| A full circuit breaker (SYSTEM_TARGET:511) | Growing pauses are enough for one receiver |
| `OutboxPublisher` recovery, the External service's sender, SEC-048, ADR-018 D6 | Not needed here |

## Risks & Conflicts

- **ADR-034 needs an amendment before the build**: D2 (there is now a sender; the lock still means "recorded"), D3 (a repeat with lines is no longer always 409), D4 (the reads in section 7), and the correction's key and message contract.
- **One bad message holds back one employee, without limit.** Chosen, because the alternative is wrong order. The tile is the only signal. Gets a register row.
- **A correction after a changed split is longer** and looks like a large change although the pay is the same. The receiver must read "corrected" as a new total.
- **With one GlobalAdmin, that person's month cannot be corrected** until there is a second.
- **Personal data.** `body` and `answer` are copies of pay lines and must be covered by any later deletion rule.
- **Tests that pass without proving anything** (the counts above) are the likeliest mistake. Each changed count needs a positive case.
- Docker does not run locally, so most criteria are first proven in CI.
- **Records owed by the Orchestrator:** the amendment, ARCHITECTURE, the generated schema and API description, DEP-004, the SEC-054 row (its "single-signer" note), QUAL-347, a register row for the held-back employee, QUAL-349, and HRP rows for the undelivered message and the given-up payout with how each is cleared, naming those that cannot be cleared in the product. The list of read sites in `DepartedSubject.cs` loses `/recalculate`.

## Size

**Larger than r1: seven tasks instead of six. It is at the upper end of one sprint.** Part-by-part corrections add the most, then the tile's reasons and leave rules. The own-month rule is small.

| # | Task | After |
|---|---|---|
| 1 | Tables, drift guard, shared way in, export and repeat | |
| 2 | Sender and stand-in | 1 |
| 3 | Corrections part by part (P-13) | |
| 4 | Correction token, message, own-month rule, removed route | 1, 3 |
| 5 | Payouts waiting for a code; særlige feriedage checked from both sides | 1 |
| 6 | The Backend list, the tile, the HR text | 1, 5 |
| 7 | Smoke test and a check that the new tests can fail | all |

**Cut order:** first the waiting part of task 5 (QUAL-066): nothing is paid from those rows yet. Then task 6; since the owner has chosen the tile, moving it must be told to the owner. **Never separated:** QUAL-258 with QUAL-306, and tasks 3 and 4 with each other. If corrections had to move, both move together, and corrections stay unsent as today.

**What stays if the waiting part goes:**

| Stays | Goes |
|---|---|
| Both checks for særlige feriedage, with P-10c's two cases without waiting | Waiting without a limit, the Error in the log, `next_attempt_at` and `missing_pay_code`: P-10, P-10b, the rest of P-10c |
| The list and the tile with undelivered messages, and with given-up payouts, which are then given up after ten tries as today: P-9 without its waiting payouts | The reason "waiting for a pay code" |
| The HR text: P-5 | |

## Readiness

**READY for the plan review.** Both lenses approved r2. No question is open. The ADR amendment comes before the build.

To go deeper, consider: *what should HR do when an employee has been held back for a week, and who do they call?* The tile shows the problem; the answer belongs in the HRP row.

## Where each ruling is answered

| Ruling (`step4-c1.md`) | Section |
|---|---|
| 1 part by part, `FlexDelta`, QUAL-347 | 3; P-13, P-13b |
| 2 the promise about order | 4; P-2b, P-3b, P-8 |
| 3 a failed repeat looks again | 5; P-6c |
| 4 `delivery` covers the month | 5; P-7 |
| 5 payout criteria | 6; P-9, P-10b, P-10c |
| 6 the Backend's reads | 7; Risks |
| 7 "same lines" | 5; P-4b |
| 8 fixed reasons for HR | 7; P-9 |
| 9 a given-up payout leaves the list | 7: HR sees those it can clear, a GlobalAdmin the rest |
| 10 HR's text | 7; P-5 |
| 11 drift guard | Tests table; task 1 |
| 12 notes | N1, N2, N5: 1 and 4. N4: 4. N6, N10: P-2b, P-9, P-9b, P-10b. N7: Risks. N8: Tests table. N9: Assumption 2 |
| 13 and owner OQ-2, own month | 5; P-14 |
| Owner OQ-1, the tile | 7; P-9 |
| 14 size and cut order | Size |

| Ruling (`step4-c2.md`) | Section |
|---|---|
| 1 `FlexDelta` per key | 3; P-13b |
| 2 three criteria | P-13c, P-14b, P-6d |
| 3 særlige feriedage, both ways | 6; P-10c |
| 4 payroll's answers | 7; P-9 |
| 5 the settlement row; what a GlobalAdmin cannot clear | 7; P-9; Risks |
| 6 a pure transfer | Summary, "What is given up" |
| 7 the search | "Who signs in as the corrected employee?" |
| 8 the cut; the event's comment | Size; 3 |

## Revision history

- **r3, edited** 2026-12-23 after the plan review, cycle 1 (`step0b-c1.md`, rulings 4, 8 and 16): the attempt count also rises on success, one more existing test must change, and "given up" is not always after ten tries.
- **r3**, 2026-12-23: the eight rulings of review cycle 2. New: `FlexDelta` per key, both checks for særlige feriedage, five reasons instead of four, criteria P-6d, P-13c and P-14b, and what stays if the waiting part is cut. Added by the drafter: a payout already prepared is not one HR can clear, since the manual route refuses it.
- **r2**, 2026-12-23: after review cycle 1 and both owner rulings. New: part-by-part corrections, the own-month rule, fixed reasons for HR, the manual-settlement check for særlige feriedage, seven more criteria. Changed: the order promise, `delivery`, the HR text, size and cut order.
- **r1**, 2026-12-23: first draft.

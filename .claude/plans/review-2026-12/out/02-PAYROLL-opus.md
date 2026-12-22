lens-model: claude-opus-5-6

I read the code only. I ran no build, test or database, so the cases below are traced through the code and not reproduced. Paths starting `Payroll/` are under `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.Payroll\`. Other paths are relative to `C:\Users\b200895\source\repos\StatsTid\`.

### PAYROLL-1: Refuse a month when a pay line has no wage-type code, and add the codes missing from the seed data
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness (the payroll boundary); auditability
- **Why it matters, in plain words:** Payroll turns each kind of hours into a wage-type code. If no code exists, StatsTid drops those hours, writes one warning in a technical log, and still reports the month as exported. The month is then locked, and nobody is told that something is missing. A failed rule call already refuses the month for this reason (S145 ruling R-6), and the vacation-settlement export also refuses a missing code. This is the one path that lets it through.
- **Concrete case:** An `AC_RESEARCH` employee registers parental leave in Skema.
  - Skema offers that code to every agreement, with no check that payroll can map it.
  - The seed has `PARENTAL_LEAVE` rows for AC, HK and PROSA only, and none for `AC_RESEARCH` or `AC_TEACHING` under OK24 or OK26.
  - The month exports with `Success = true` and without the leave hours.
  - `SPECIAL_HOLIDAY_ALLOWANCE` and `FLEX_PAYOUT` lack the same rows. The first is offered only where the agreement has that entitlement configured; the second arises only under the `PAY_1_1` setting.
  - A new agreement published without mappings, or a mapping deleted by a Global Admin, has the same effect.
- **Where:** `Payroll/Services/PeriodCalculationService.cs:5004-5011` (the skip); `docker/postgres/init.sql:238-240, 253-262, 313-315, 328-336` (three agreements only) against `:1415-1483` (the academic agreements); `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:40-67`; `src/Backend/StatsTid.Backend.Api/Endpoints/WageTypeMappingEndpoints.cs:584` (delete)
- **The change:**
  1. Collect every unmapped line and refuse the month with a 422 that names the time type, agreement, OK version and date. Write no export record.
  2. If some types are meant to be unpaid, list them explicitly in one place. Never infer it from a missing row.
  3. Add the missing rows for the two academic agreements.
  4. Correct `docs/references/danish-agreements.md`, which says "All AC variant mappings now equal AC base".
  5. Add a test that crosses every absence code Skema can offer with every agreement and OK version, and requires a mapping.
- **If we skip it:** Paid leave goes missing from a month marked as success, and only a manual comparison would find it.
- **Size:** M
- **Register status:** NEW. QUAL-249 and QUAL-297 mention the skip in passing, but no row says it is wrong. QUAL-249 also cites the old lines (`:3956-3963`; now `:5004-5011`).

### PAYROLL-2: Store each correction's lines and queue them for payroll in the same transaction
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Integration isolation and delivery; auditability; domain correctness
- **Why it matters, in plain words:** When a paid month is corrected, StatsTid works out the difference and updates its own record of what payroll has been told. The difference itself is only returned in the web response. It is not stored and not sent to payroll. If that response is lost, StatsTid believes payroll has the correction and payroll does not.
- **Concrete case:**
  1. A Global Admin runs `/recalculate` for June, and the result is minus 5 hours. The transaction commits, but the connection drops before the answer arrives.
  2. Retrying with the same token returns `"Correction already processed"` with no lines.
  3. Retrying with a new token compares against the already updated record, finds no difference and returns an empty list.
  4. The audit event holds only the line count and the total hours, so the lines have to be rebuilt by hand.
- **Where:** `Payroll/Services/RetroactiveCorrectionService.cs:459, 491-536, 593-624, 631-652`; `Payroll/Program.cs:669-681` (token shortcut); `Payroll/Program.cs:830-847` (`/export-corrections` formats whatever lines the caller sends)
- **The change:**
  - In the existing transaction, store the correction (id, employee, month, manifest id, lines) and put the lines on the event.
  - Write a pending payroll envelope in the same transaction.
  - Make a repeated token return the stored result.
  - Make `/export-corrections` take a correction id and format the stored lines, not caller-written ones.
- **If we skip it:** StatsTid's record of what was paid can drift from payroll's with no trace.
- **Size:** M
- **Register status:** NEW. QUAL-213, QUAL-205 and HRP-003 concern other parts of `/recalculate`.

### PAYROLL-3: Write the payroll envelope with the export, and add a sender that retries it
- **Priority:** P2
- **Kind:** risk
- **Severity:** HIGH
- **Invariant or trade-off touched:** Integration isolation and delivery
- **Why it matters, in plain words:** Exporting a month first locks it, then separately notes that a message must be sent, then sends it. If the process stops between the first two steps, the month is locked and no message exists. If the send fails, nothing tries again.
- **Concrete case:**
  - **No trace:** the caller disconnects just after the commit. The envelope insert uses the same cancelled request, so it throws. The month is locked and there is no envelope row.
  - **No retry:** the receiver returns 500. The row becomes `failed` and stays that way. A repeat export answers 409.
  - **A trap for the next fix:** once QUAL-258 is fixed, a repeat export will reach the no-op branch and answer `Success = true`. The comment there says the month "was delivered already", which is false in both cases above.
- **Where:** `Payroll/Services/PayrollExportService.cs:463` (commit), `:476-479` (no-op), `:486-507` (envelope, send, status)
- **The change:**
  - Insert the `pending` envelope inside the export transaction, linked to the export id.
  - Move the send to a background worker with a claimed row, growing delays and a final failed state. Send the export id as the idempotency key.
  - Make the no-op answer report the envelope's real status.
  - Do this before or together with QUAL-258.
- **If we skip it:** Locked months that payroll never received look the same as finished ones.
- **Size:** M
- **Register status:** KNOWN-BUT-CHANGED. ADR-034 D2 accepts having no dispatcher, and `docs/operations/hr-follow-up-process-register.md:211` lists failed deliveries. Neither covers the window where no envelope exists, or the QUAL-258 trap. QUAL-258 says nothing about delivery and should.

### PAYROLL-4: Tie the correction token to one employee and one month
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness; auditability
- **Why it matters, in plain words:** A correction can carry a token so that a retry is not applied twice. StatsTid checks only whether the token has been used, not what it was used for. A token reused for another person therefore gets a success answer although nothing was corrected.
- **Concrete case:** A script corrects employees A and B with the same token. A is corrected. B gets 200 `success: true, "Correction already processed"`, with no calculation, no event and no change.
- **Where:** `Payroll/Program.cs:669-681`; `Payroll/Services/RetroactiveCorrectionService.cs:593-602` (the marker stores `'{}'` as its payload)
- **The change:** Store the employee, period and correction id with the token. A match returns the stored result; a mismatch answers 409 naming the original use. Build it with PAYROLL-2, whose stored correction supplies the data.
- **If we skip it:** A caller's mistake is reported as a completed correction.
- **Size:** S
- **Register status:** NEW

### PAYROLL-5: Let an administrator requeue an abandoned settlement line, and log when it is abandoned
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Integration isolation and delivery
- **Why it matters, in plain words:** The vacation-settlement export correctly refuses to guess a missing wage-type code. But it tries only ten times, 30 seconds apart, and then gives up for good. No one can add a missing code that quickly, and adding it later does not restart the line.
- **Concrete case:** A settlement event arrives for an agreement with no settlement mapping. After about five minutes it is `DEAD_LETTER`. An administrator adds the mapping the next day, and the line is still never staged.
- **Where:** `Payroll/Services/SettlementExportEmitter.cs:113` (retry budget), `:930-1017`; `Payroll/Services/SettlementInboxLineRepository.cs:617-623`
- **The change:**
  - Add an audited Global Admin action that returns a dead-lettered event to retry.
  - Use growing delays for causes that need configuration.
  - Log one distinct error when a line is abandoned.
- **If we skip it:** Recovery needs a manual database edit, which bypasses the audit trail.
- **Size:** M
- **Register status:** KNOWN QUAL-066, still true but under-scoped: it covers only the missing log. The missing requeue is NEW. The HR register (`:214`) lists the state but no recovery.

### PAYROLL-6: Make the external sender safe before anything uses it
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Integration isolation and delivery
- **Why it matters, in plain words:** The external integration service is documented as resilient and safe to retry, and its code does not deliver that. Nothing sends through it today, so there is no harm yet. The first real integration would inherit the gaps.
- **Concrete case:**
  - **Double send:** two instances poll together. The row lock has no transaction around it, so it ends with the read, and both instances can send the same message.
  - **No duplicate check possible:** no message id is sent, so the receiver cannot spot the repeat.
  - **Early give-up:** the poll is a fixed 5 seconds with 10 retries. The circuit breaker is checked once per poll, not between messages, so a short outage uses up the retries.
- **Where:** `src/Integrations/StatsTid.Integrations.External/Services/EventConsumerService.cs:10, 38-86, 90-112`; `docs/ARCHITECTURE.md:16, 137`
- **The change:** Claim rows with an `UPDATE … RETURNING` lease. Send the message id as an idempotency key. Add a `next_attempt_at` with growing delays. Check the breaker before each send. Build one sender and share it with PAYROLL-3. Until then, correct ARCHITECTURE.md.
- **If we skip it:** The next integration is built on guarantees that do not exist.
- **Size:** M
- **Register status:** NEW. The HR register (`:216`) records only that dead letters are not shown to anyone.

### PAYROLL-7: Make a correction line describe the change it claims to describe
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; domain correctness
- **Why it matters, in plain words:** Two details on a correction line are wrong. The flex figure is documented as "old versus new" but holds only the new month's payout. Hours moved between two parts of a split month produce no line at all.
- **Concrete case:**
  - **Flex figure:** a flex payout is corrected from 5 to 3 hours. The line shows a difference of minus 2 and `FlexDelta` = 3.
  - **Moved hours:** a month splits on the 16th because of a profile change, and 4 normal hours move from the 10th to the 20th. The total per code is unchanged, so there is no correction line, although the two dated lines sent to payroll are now wrong.
- **Where:** `Payroll/Services/RetroactiveCorrectionService.cs:717-728, 730-807`; the untrue comment at `:456-458`; `src/SharedKernel/StatsTid.SharedKernel/Models/CorrectionExportLine.cs:24-29`
- **The change:** Compare by wage type, line dates and OK version, and carry the line's own dates. Remove `FlexDelta` or compute it from the closing balances before and after, which the service already holds. Correct the comment.
- **If we skip it:** Anyone checking a correction reads a flex figure that contradicts the line beside it.
- **Size:** S
- **Register status:** NEW

### PAYROLL-8: Make the SLS file's totals match its printed lines
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Domain correctness (the payroll boundary)
- **Why it matters, in plain words:** The payroll file prints each line rounded to two decimals, but its control total is added up from the unrounded figures. A receiver that adds the lines gets a different total and may reject the file.
- **Concrete case:** Two lines of 7.375 hours print as 7.38 and 7.38, which sum to 14.76. The trailer prints 14.75. The database allows four decimals, so 7.375 is a valid value.
- **Where:** `Payroll/Services/SlsExportFormatter.cs:47-56, 84-94`
- **The change:** Round each line once, then compute the printed line, total and checksum from the rounded value. Also decide what the main `Format` method is for: only tests call it, and the live export posts JSON. Wire it to the sender in PAYROLL-3, or delete it and say so in the docs.
- **If we skip it:** The mismatch surfaces at the first real file test.
- **Size:** S
- **Register status:** NEW

### PAYROLL-9: Fix the event publisher's duplicate recovery, which cannot work as written
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Integration isolation and delivery
- **Why it matters, in plain words:** The publisher has code for the case where an event is already stored: look it up and mark it done. PostgreSQL refuses every further query in a transaction after an error, so that lookup always fails. No event is lost or doubled, because the unique key holds. The harm is false failures and a safety net that does not exist.
- **Concrete case:** Two instances overlap during a restart and read the same row, since rows are not claimed. The second insert hits the unique key (23505), and the lookup then fails with 25P02. The publisher logs a failure and raises the attempt count for an event that was published.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/Outbox/OutboxPublisher.cs:185-248` (no claim), `:286-317` (recovery); the same pattern in ADR-018 D4
- **The change:** Set a savepoint before the insert and roll back to it before the lookup. After taking the stream lock, re-check that the row is still unpublished. Add a test with two publishers on one row, and correct the ADR's sample code. While there, check the single-writer assumption: Payroll writes to `employee-{id}` streams (`Payroll/Services/PayrollExportService.cs:415`). Whether that ever causes a real ordering fault is `(unproven)`; a test with Backend and Payroll writing the same stream at once would settle it.
- **If we skip it:** Running two instances produces misleading failure logs.
- **Size:** S
- **Register status:** NEW

### PAYROLL-10: Tell the caller when a month failed because the rule engine was down
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** LOW
- **Invariant or trade-off touched:** Usability; integration isolation and delivery
- **Why it matters, in plain words:** A month is rightly refused if the rule engine cannot be reached. But the answer is the same 422 used for a month whose data is wrong. The caller cannot tell "try again shortly" from "someone must fix this month".
- **Concrete case:** The rule engine restarts halfway through a calculation. One call fails, and `/calculate-and-export` answers 422. If the engine was already down when the rule list was fetched, the same outage answers 503.
- **Where:** `Payroll/Services/PeriodCalculationService.cs:1894-1941` (refusal), `:5099-5147, 5162-5207, 5257-5360` (every exception, cancellation included, becomes null); `Payroll/Program.cs:472-473`
- **The change:** Keep the failure's cause. Answer 503 for connection errors, timeouts and 5xx, and 422 for a refusal by the engine. Let cancellation pass through. Add one short retry, which is safe because the calls are pure.
- **If we skip it:** A batch run reports good months as faulty after a brief restart.
- **Size:** S
- **Register status:** NEW. ROADMAP's reason-code item (`ROADMAP.md:345`) partly covers it.

slice-summary: 10 suggestions (P1 2, P2 2, P3 6); the one thing to do first: Refuse a month when a pay line has no wage-type code, and add the codes missing from the seed data

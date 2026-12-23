# S153 input: nothing is lost on the way to payroll (QUAL-305, 306, 258)

Moved from the S152 refinement r1 on 2026-12-22 (owner, OQ-3 = (b)), with the Step 4 cycle 1 rulings (`.claude/plans/s152/rulings/step4-c1.md`). This is input to S153's own refinement, not a plan. Line numbers were read at `71b3615c`; read them again after S152. Payroll files are in `src/Integrations/StatsTid.Integrations.Payroll/`.

## The problem

- **QUAL-306: a month can be locked with nothing sent.** The export commits the lock first (`Services/PayrollExportService.cs:463`) and writes the delivery message afterwards (`:486`). A stop in between leaves no message. A failed send is marked `failed` (`:494-507`), and nothing sends it again: the only sender reads `destination = 'external'` (`EventConsumerService.cs:99-101`).
- **QUAL-258: repeating an unchanged export is refused as "different content".** The comparison (`Services/PayrollExportManifest.cs:62-67`) includes the calculation id, which is new every time (`PayrollExportLine.cs:20`).
- **QUAL-305: a correction's lines exist only in the HTTP answer.** The stored marker is `{}` (`Services/RetroactiveCorrectionService.cs:597-603`). A repeated token answers "already processed" without lines, whichever employee it is sent for (`Program.cs:674-681`).

## Proposed approach

**1. Delivery that keeps trying (306, together with 258)**
- The message is written in the same transaction as the lock.
- A background sender in the payroll service delivers it. It retries with growing pauses, up to one hour, survives restarts and never gives up.
- **Order (ruling, Fable B1): messages go out strictly in record order per employee.** An undelivered message holds back the later ones for that employee. Otherwise payroll could receive "change June by +2 hours" before it has June.
- **Kind of worker (N4):** it sends outwards and never gives up. `SettlementExportEmitter.cs:75` consumes inwards and gives up after 10 attempts, so copy only its hosting. It must be possible to switch off in test hosts, or it starts in every payroll test.
- Every attempt carries the same export id, and the receiver ignores an id it already has. The stand-in must learn this (`docker/mock-payroll/Program.cs:8-14`).
- A read endpoint lists undelivered messages with **age and last error (N4)**, because one permanently refused message now blocks that employee.

**2. The export's answer (N3, to be fixed in the plan)**
- Today a failed send answers 422 although the month is locked (`Program.cs:569-584`).
- Lean: 200, where `Success` means "recorded", plus a separate delivery state (pending or delivered). A 202 would turn PIN-1 red with no figure moved, because its harness accepts only 200 (`tests/StatsTid.Tests.Regression/PayPin/DemoWorldPayRun.cs:142-146`).

**3. Repeating an unchanged export (258)**
- Compare the lines without the calculation id. **Do not change the stored hash:** HR's follow-up list uses it to tell whether pay changed (`HrBackdateWorklistRepository.cs:425-452`).
- Return the existing export id and its true delivery state. Today's code says "delivered already" without knowing (`PayrollExportService.cs:476-482`).

**4. Corrections kept (305), after 306 because they use the same sender**
- A new payroll-owned table stores each correction's lines and answer, bound to its token, employee and month, in the correction's own transaction.
- The same token for the same month returns the same answer. For another employee or month: 409.
- `/export-corrections` formats stored lines by correction id, not lines sent by the caller (`Program.cs:830-847`).

**5. Settlement lines that gave up for a missing code (N5)**
- Confirmed in the code: after 10 attempts a settlement event becomes `DEAD_LETTER`, which is final, and the poll skips it (`Services/SettlementInboxLineRepository.cs:62, 94-98`). Adding the missing code later does not send it.
- To decide in S153: how such an event is started again after the code is added.

Never split 258 from 306: a repeat must not answer before it can tell the true delivery state.

## Acceptance criteria

- [ ] P-1 If writing the message fails, the month is not locked. *Regression* (r1 AC-17)
- [ ] P-2 With the receiver failing twice and then recovering, the month is delivered with no human action, also across a restart, and the receiver holds it once. *Regression, fake receiver and clock* (r1 AC-18)
- [ ] P-3 **Order:** the export fails once, a correction is recorded, the receiver recovers: the export arrives first. The same holds for two corrections. Another employee's messages are not held back. *Regression* (new, B1)
- [ ] P-4 Repeating an unchanged export returns the same export id and its true state, with no second record, event or message. Changed lines still answer 409. *Regression* (r1 AC-19)
- [ ] P-5 HR's flag "Lønoplysningerne er ændret" behaves as before. *Regression, worklist tests unchanged* (r1 AC-20)
- [ ] P-6 Repeating a correction with the same token returns the same lines, also when two calls run at once. The token for another employee or month answers 409. *Regression* (r1 AC-21)
- [ ] P-7 Correction lines reach the receiver once, and `/export-corrections` formats the stored lines. *Regression* (r1 AC-22)
- [ ] P-8 The smoke test exports through the real route and reads the delivery from the stand-in. *Smoke* (r1 AC-23)
- [ ] P-9 The undelivered list shows age and last error, and the sender does not run in a test host that switches it off. *Regression* (new, N4)
- [ ] P-10 A settlement event that gave up for a missing code reaches payroll after the code is added, by the route S153 chooses. *Regression* (new, N5)
- [ ] P-11 PIN-1 and PIN-2 pass with their files unchanged. *Regression* (r1 AC-24, S153's part)

## Left from S152

- **First:** QUAL-346, two clock-time test gaps and two loose sentences.
- **The owner's test run of S152 was not done** (owner, 2026-12-23). S153's run on the other machine includes `.claude/plans/s152/OWNER-RUN.md`, both parts.
- When a screen shows a refused month (`payroll-wage-type-unmapped`), let it open the gap-fill screen filled in from the answer: time type, agreement, OK version, position and the two days.

## Risks and records

- ADR-034 says the export has no dispatcher and that the lock means "handed over", not "delivered". Amend it with the sender, the order rule and the comparison. Also update `docs/ARCHITECTURE.md`, the API description, the finding registers and the HR follow-up register (undelivered exports).
- The real pay system's specification has not arrived. It must also ignore a repeated export id.
- The correction's flex difference and per-segment comparison are not part of QUAL-305.
- Known, not planned: payroll writes its export event on a stream the backend owns (ADR-018 D6), and the correction export's organisation comes from the request (SEC-048). Both are cited by the review, not re-opened.
- Schema: one new table, plus an export id and next-attempt time on `outbox_messages` (`init.sql:90-105`). Reseed.

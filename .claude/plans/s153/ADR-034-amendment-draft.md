## Amendment 2026-12-23 — S153: a sender, and corrections that reach payroll (QUAL-305, QUAL-306, QUAL-258, QUAL-347, QUAL-349; owner rulings OQ-1 = B and OQ-2 = b)

*In plain words.* Until S153 a month was locked first and sent afterwards, once. If that attempt failed, the month stayed locked and unsent. Now the lock and the message are saved together, and a background sender
keeps trying until payroll has said yes. Corrections go the same way. The lock keeps its meaning: *recorded*, not *received*. Details: `.claude/plans/s153/refinement/REFINEMENT-s153-r3.md` and the contracts in `.claude/plans/PLAN-s153.md`.

**D2 is replaced where it says there is no dispatcher.**
- The export's transaction also writes the message, in the payroll-owned table `payroll_deliveries`. So does the correction's. Neither request contacts payroll. Payroll no longer uses `outbox_messages`.
- Both write through one method, and the refusal of settlement lines sits inside it.
- **Order.** The message's number is taken while the employee's `payroll-ledger-` lock is held, so it follows the order in which that employee's months and corrections were committed. A message is sent only when no earlier
  one for the same employee is undelivered. A message payroll keeps refusing therefore holds that employee back. That is chosen: the alternative is wrong order.
- **At least once.** The stored text is sent unchanged, with one id. Payroll *accepts* an employee's messages in order; a late repeat of an accepted id may arrive and must be ignored. **The receiver must check the id and store
  the message in one step.** That is a requirement on the real payroll system.
- **The sender** holds one database transaction during one send, with a limit on the send and a longer one on the idle transaction. The alternative, a "taken by" mark with an expiry, needs more columns and more states.
- *Rejected:* columns on `outbox_messages` (another service uses it, and it has no employee or order) and ADR-018's `outbox_events` (it carries domain events between our own services, and gives up after ten tries).

**D3: a repeat is compared by what is paid.** The new lines are compared with the record's current lines, each as many times, on every field but the calculation's id; then flex as before. An unchanged repeat answers 200 with the same
export id. This replaces note N-6. `content_hash` is unchanged and still covers the calculation's id, since HR's worklist reads it.

**D4: the Backend may read three more payroll tables,** for HR's list of what payroll has not received. It writes none of them, and never selects `payroll_deliveries.body` or `payroll_corrections.answer`.

| Table | Fields read | Why |
|---|---|---|
| `payroll_deliveries` | kind, employee, month, times, tries, status code, error, delivered | the message and why it waits |
| `settlement_payroll_inbox` | identity, status, tries, times, error, missing pay code | payouts that wait or were given up |
| `settlement_export_lines` | whether a line exists | a payout already prepared cannot be settled by hand |

HR sees its own organisations and fixed reasons. The error text is for global scope only.

**The S147 amendment, item 3,** said that a re-run answers 409 because the calculation id is part of the hash. That no longer holds either.

**D5: a correction describes the month part by part.**
- **Key:** pay code, part start, part end, OK version, pay type. Lines of one key are added together. "Corrected" is the new total for the key; 0 means it is gone. A month's messages, applied in order, give the record's current lines.
- A pure transfer in a paid month therefore sends lines although the pay is the same.
- **The answer is stored** in `payroll_corrections`, bound to its token, employee and month. The same token gives the same answer.
- **Nobody corrects their own month.** Another GlobalAdmin must. One person can still correct other people's months alone (SEC-054's residual, now with this limit).
- `POST /api/payroll/export-corrections` is retired: it turned lines written by the caller into payroll text.

**Payouts are still only prepared, never sent** (ADR-033): their pay codes are placeholders. One that lacks a pay code now waits for it instead of being given up. For særlige feriedage the machine and the hand route check each other, as for ordinary holiday.

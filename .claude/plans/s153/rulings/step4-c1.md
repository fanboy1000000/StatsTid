# S153 Step 4, cycle 1 at `fbebebcd`: Codex BLOCKED (1 B / 5 W / 2 N), Fable APPROVED-WITH-WARNINGS (6 W / 10 N)

Owner: OQ-1 = B (`owner.md`). Both lenses found the core sound: message and lock in one transaction, order under the ledger lock, two copies.

1. **A correction compares the month part by part** (Codex 1, Fable W2). The code groups by pay code only (`RetroactiveCorrectionService.cs:743-802`), so hours moved between two parts or two OK versions with the
   same total give no line, while the baseline moves on. New: old and new lines are matched by pay code, period and OK version, plus whatever else payroll needs to tell two export lines apart. Each correction line carries
   its own part's dates and version. A part that disappears gives "corrected 0", a new part gives "original 0". Applying a month's messages in order must rebuild the current lines per part: that is a criterion, also
   for a changed split and two corrections. The message says what a line replaces, since the receiver matches on the same key. The answer's fields stay. Say what `FlexDelta` does when a pay code has several parts.
   New finding, registered by the Orchestrator as QUAL-347.
2. **What is promised about order** (Codex 2): messages are *accepted* by the receiver in order per employee. A late repeat of an id already accepted may overlap a later message and is ignored. This replaces ruling r0.5's last
   sentence. The receiver must check and store the id in one step. P-3b gets Codex's order (a sender that stalls before sending, past the idle limit).
3. **A repeat that fails in its calculation looks the token up once more before it answers with that failure** (Codex 3). The promise is narrowed: once one call has committed, the other answers with the stored result.
4. **`delivery` always covers the whole month's messages** (Codex 4). `NOTHING_TO_SEND` only when the month has none. "This correction had no lines" is seen from its lines.
5. **Payout criteria** (Codex 5, Fable N6): 100 payouts not yet due, then one ready, which is prepared while the others are untouched. Waiting and given-up payouts appear on the list. A payout reversed or settled by hand while it
   waits is skipped after the code is added.
6. **The Backend's reads** (Codex 6, Fable N8): the ADR-034 amendment names each table, its fields, owner and reader. The Backend never selects `body` or `answer`. It also covers D3's "always 409".
7. **"Same lines"** (Codex 7, Fable N3): the same lines, each as many times; every field but the calculation id; amounts by value; null differs from empty. Unit cases for each.
8. **HR sees a fixed set of reasons** (Fable W4): refused by payroll, payroll not reachable, waiting for a pay code (with which code is missing), given up. Raw error text is for a GlobalAdmin only. P-9 asserts that HR never gets it.
9. **A given-up payout leaves the list** when its settlement is reversed or settled by hand (Fable W5). If that cannot be read simply, given-up payouts are shown to a GlobalAdmin only; the draft says which. An HRP row is owed.
10. **HR's text** (Fable W3): "Ja" and "Nej" must both be true, also for a month without pay lines. Propose the wording; the flag's logic stays.
11. **The drift guard covers the new tables** and `settlement_payroll_inbox` where a copy exists (Fable W6), in the first task.
12. **Notes taken:** the sender repeats turns until nothing is due (N1); times come from the injected clock as parameters (N2); the correction's message carries the calculation id (N4); rows are kept, `body` and `answer` are never changed,
    each attempt is logged with id and number (N5); criteria for the 30 and 60 second limits, a departed employee on the list, a structural check that test hosts have no sender (N6, N10); the message refused for good gets a register row
    (N7); each task carries its own test changes (N8); a correction can name an export id payroll never got (N9). C's option goes, A's criterion too, since the owner has ruled.
13. **One person's correction now reaches payroll** (Fable W1). A question to the owner, OQ-2: (a) as today; (b) nobody corrects their own month, the lean; (c) a second person approves each correction. Draft (b) as a small,
    separate part that can be dropped, with its criterion.
14. **Size** is estimated again after 1, 8 and 13, and says what is cut first.

# Step 7a, cycle 1: rulings (2026-12-23)

Read at `bb4a9006`, base `533f2b31`. Codex in two parts: payroll APPROVED-WITH-WARNINGS (1), screens APPROVED-WITH-WARNINGS (1). Fable APPROVED-WITH-WARNINGS (2 + 7 notes). No BLOCKER.

1. **Leaked connection (Codex, WARNING; older than S153): fix.** `SettlementInboxLineRepository.BeginLockedAsync` hands the connection and transaction to the caller only when it returns. When the lock times out, or anything else fails before that, it closes both itself. TASK-15322.
2. **Correction saved, then a server error (Fable, WARNING): fix, for every caller of `AnswerAsync`.** When the delivery cannot be read for a recorded correction, the answer is 503 with `idempotencyToken` and `correctionId`, and says the correction IS saved and that the same token gives its answer. It is not the "outcome unknown" sentence: here the outcome is known. Own `kind`: `payroll-correction-saved-answer-incomplete`. A cancelled call still throws. TASK-15322.
3. **Two clocks (Fable, NOTE): fix now.** `exportedAt` in `PayrollExportService` comes from the injected clock, one reading for the record and the message. TASK-15322.
4. **The tile keeps an old number (Codex, WARNING): fix the reported case.** Opening the payroll list reads it again, tile and list together, and an older answer never replaces a newer one. No timer and no re-read on focus: the page's other tiles are read when the page opens, and HR's tile is a work list, not a monitor. TASK-15323.
5. **"Alt er modtaget af løn." claims too much (Fable, WARNING): new sentence.** "Alle eksporterede måneder og rettelser er modtaget af løn." It says nothing about payouts, because a prepared payout is not sent yet (QUAL-350). Plan C9 amended. TASK-15323.
6. **The same payout on two tiles (Fable, NOTE):** said in HRP-033 now; the page's own sentence follows QUAL-350.
7. **The run sheet's "a few seconds" (Fable, unproven):** now "about half a minute".
8. **A voided request can stand on the list for up to an hour (Fable, unproven):** said in HRP-033. No change.
9. **Guard count, sprint log, index, mutation proof (Fable, NOTES):** the count is corrected; the log and index are written at the close; the mutation run is finished before K, the own-month errors against the code after TASK-15321.

# Cycle 2 at `2141782d`

Fable APPROVED (4 notes). Codex APPROVED-WITH-WARNINGS (1 + 1 note), after a wait for its usage limit.

10. **"The run sheet assumes the open list updates itself" (Codex, WARNING): refuted.** The sheet says the owner reloads the page after each step (`OWNER-RUN.md`, Part 3, first paragraph).
11. **The connection is closed only if closing the transaction succeeds (both, unproven): fixed anyway**, three lines, since the final commit changes for a test too.
12. **15322's report says its tests were not run (Fable, NOTE):** run by the Orchestrator. At `75b4f8c9` exactly five failed, for the stated reasons; at `f9b4f988` 19 of 19. All payroll and settlement classes there: 903 passed; 55 need Docker and are CI's.
13. **No test of its own for "token found after a failure, then the delivery read fails" (Fable, NOTE):** accepted; the three paths share one function.

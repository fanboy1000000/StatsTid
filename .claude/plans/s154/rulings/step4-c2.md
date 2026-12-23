# S154, Step 4 cycle 2: the Orchestrator's rulings

2026-12-23, on r2 at `6085b4cc`. Codex APPROVED-WITH-WARNINGS (3 warnings, 2 notes); Fable APPROVED (4 notes). No blocker. The refinement is accepted; there is no r3. The plan carries these changes to r2, which win over r2's text.

1. **A-18 is widened:** the sent month's grid and Flex card are also tested for a part-paid customary day (norm 7.40, credit 3.70, shown −3.70), a change of fraction in the month, and a month partly off the scheme. (Codex W1)
2. **New criterion, the losing send:** a manager approves a legacy `SUBMITTED` month between the send's first check and its update. On both routes: a conflict, the winning state and stored list are kept, and there is no send event and no audit row. (Codex W2)
3. **A-21 is widened:** HR can cancel, can send after accepting, sees a new list if the days have changed, and the row gets its new status and version. (Codex W3)
4. **Reporting-line audit rows:** the actor's organisation is where the actor belongs; who can see the row follows the mapped event's target. One test with an actor from A and a line in B, seen by B. (Codex note)
5. **No agreement configuration in force on a blank day** is a third day that cannot be accepted, with the contact-HR text. A read that fails still answers 503. (Fable N-1)
6. **C-13 names its routes:** `POST /api/orchestrator/execute` and `POST /api/external/send`. What is logged for a refused routine read does not change. (Fable N-2)
7. **C-10 says "with status 500"** when no answer had started. (Fable N-3)
8. **The two new hosts use the Backend's order:** the refusal writer before authorization, the access log after it. (Fable N-4)
9. The guard test exempts `PostgresEventStore`'s own implementation of the plain call, by name.

**Question 1 is with the owner.** After the owner asked for the case against option (b), the options are now: (a) as in r2; or (b) with two safeguards, the dialog names the days ahead separately, and payroll refuses to run a month that is not over. The plan keeps the second safeguard as a task that exists only under (b).

# S154, Step 4 cycle 1: the Orchestrator's rulings

2026-12-23. Reviews: Codex BLOCKED (2 blockers, 5 warnings, 4 notes); Fable APPROVED-WITH-WARNINGS (5 warnings, 9 notes). Files: `.claude/reviews/S154-refinement-c1-codex.md`, `-reviewer.md` (not in git).

## Accepted, for r2

1. **What a blank day costs is payroll's own figure for that day:** norm minus any credit or reduction, and nothing on a day off the flex scheme. Never simply "minus the norm". Tests: a part-paid customary day (norm 7.40, credit 3.70, cost 3.70), a change of fraction in the month, a month partly off the scheme, and March. (Codex B1)
2. **No cut order for audit or security work.** The section "If time runs short" goes. If the sprint gets too big, whole findings move out and stay open. (Codex B2)
3. **The server's list is what is recorded:** the blank days worked out under the employee's lock at the send that succeeds, never the dates the browser sent. An acknowledged day that is no longer blank appears in no record. (Fable W-1, Codex W3)
4. **The page keeps its guards across the dialog:** month, login and unsaved cells are checked again when "Send alligevel" is pressed. Tests: another month chosen, a save in flight. On the server: an overlapping write to a day during the send, on both routes, and a rollback that leaves no event, audit row or stored list. (Codex W3)
5. **The refusal says per date whether it can be accepted.** With a day that cannot, there is no "Send alligevel", and the text says what to do. Needed under option (a) of question 1 and by ruling 7. (Fable W-2)
6. **The sent month's page reads the stored blank days from the server and never works them out itself.** It then uses the page's ordinary difference for exactly those days. So the column `blank_weekdays` is needed under every answer to question 2. Test: a leaver whose last day is Friday 13 March shows no debt for 16 to 31 March. (Fable W-3)
7. **A weekday without an employment record stays a hard refusal,** with its own text telling the person to contact HR. No click can make that month payable. (Fable W-4)
8. **One "start of the Danish day".** It is added to `CopenhagenBusinessDate`, the two existing copies (`CalendarEndpoints.cs:166`, `HrFollowUpApprovalReadRepository.cs:829`) move to it in the same task, and the class text becomes: never re-derive a stored instant; a bound for a query is allowed. Tests at both ends of the range, on both days the clock changes, and with only one of the two dates. (Fable W-5, Codex W5)
9. **Blank means zero hours,** not "no rows": worked 0, allocated 0, no absence. (Fable N-3)
10. **The dialog says the days count as so many hours under the norm,** not what they take from the flex balance, because a cap can change that. (Fable N-4)
11. **A returned month shows no mark:** the read ignores the stored days outside the sent states. (Fable N-2)
12. **The guard test also fails on an audit id that is asked for and thrown away.** The promise is worded "every event with an audit mapper". (Fable N-5)
13. **A request the client gave up is logged as cancelled,** not as a server failure. (Fable N-6)
14. **Projects:** both request types lose `SortOrder`, the update writes only the name, and the six assertions in the owner's document are listed. The repository methods take the caller's transaction, the locked read is bound to the organisation, and a foreign id still answers the same 404. (Fable N-7, Codex N1)
15. **The accepted days are kept in the event, the audit row and the column.** The `approval_audit` comment stays as it is. (Fable N-8)
16. **Crash logging is proven in the real hosts,** including a crash after the answer has started and a failed audit write. (Codex N2)
17. **Payroll's audit organisation** is the employee's current organisation, read in the transaction that writes the audit row. The builder says which lock a transfer takes against it, and tests both routes with an actor from a third organisation. (Codex N3)
18. **New audit rows get a denial test each family:** another organisation, and a person who is HR in A and leader in B. (Codex W2)
19. Small drift: S153 is merged; TASK-15400 is in the task table. (Fable N-9)

## Refuted

20. **"Mine perioder" is not a send screen** (Codex W1). `MyPeriods.tsx` calls neither route; `SkemaPage.tsx:2002` is the only caller of `/employee-approve`. The code comment above that route (`ApprovalEndpoints.cs`, "Its caller is the re-send button on *Mine perioder*") is out of date and misled the review; A1 corrects it.
21. **The CI split has no reviewable contract** (Codex N4): it was not in that bundle. It was reviewed as TASK-15400 by both lenses.

## For the owner's questions

22. Question 1, option (a): the wait can last weeks, when someone with a fixed day off starts a leave in mid-month. The owner has been told. The middle option, days ahead behind a second tick, is in r2's table but not recommended: it is a click past the same protection.
23. Question 2, option (b): an ordinary leader cannot open the audit page, so (b) means the leader does not see it at all. It no longer removes the column.

## On r2's two questions

24. **Ruling 23, corrected:** under every answer to question 2 the leader's opened month shows the blank days' difference, because it is the same grid and must show payroll's total. Option (b) means "no mark and no dates called out".
25. **Ruling 7 also covers** a paid day off with no office hours set up: payroll refuses that month as well.

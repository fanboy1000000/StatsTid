# Step 0b, cycle 1: Codex BLOCKED (1 B / 5 W / 1 N), Fable APPROVED-WITH-WARNINGS (5 W / 9 N)

Reviews: `.claude/reviews/S153-plan-c1-codex.md` (C), `S153-plan-c1-reviewer.md` (F). All findings accepted as follows; where nothing is said, the reviewer's own fix applies.

**The sender (C5)**
1. C1: the whole condition is written out: undelivered, due, and no earlier undelivered message for the employee. Test: a delivered first row, then a due second one.
2. C2: when the connection is lost, the outcome may be unknown. The turn returns `ConnectionLost`, and the next turn goes by what the database says.
3. F W1: both limits run in real time; the clock decides only stored times and "due". Each stall test shortens one limit only.
4. F N1: two cases go to 15311-T: a high try count still gives one hour, and an exception does not end the loop. C5 also gets: each attempt is logged with message id, employee, month, try number and status. `attempt_count` rises on
   success too; C5 wins over r3 here, and r3 gets the correction.

**The correction route and lines (C4, C7)**
5. C6: the refusals of P-14 and P-14b are proven to read nothing. Preferred: the refusal also comes when the host's database cannot be reached. The planner checks that this host can start; otherwise a counting connection factory.
6. F N2 (a) to (c) and F N3: the sentences and the five cases go in.
7. F N4: the lookup under the lock stays, as r3 says. C7 calls it an optimisation; no mutation is asked of it alone.

**Tests**
8. F W2: `Slice3bSentinelCoverageTests` goes to 15310-T, and into r3's table.
9. F W4: the mutation for two equal posts at once is "no lock, and a 50 ms wait between check and store", run locally with the stand-in as a plain process. The wait makes it certain instead of lucky. The test itself must be able to
   point at that process.
10. F W5: the source scan goes to 15316-T as described.
11. C7 and F N5: each `-T` report lists the tests in its CI-1 commit, the expected colour, and the local failure text. CI-1's expectation is built from those reports. A RED test asserts the behaviour first, before it reads a new field.
12. F N9: one line in 15314.

**Waves and the cut**
13. C3 and F W3c: W4 is 15317, then 15319.
14. F W3a: `CorrectionDeliveryTests` goes in 15313-T's last commit, after 15310 and 15311 have merged. F W3b: `FlexLedgerHostHarness.cs:618` goes to 15313-T.
15. C4: the cut of 15314 is written as an executable variant: what 15316 then depends on, C9 without the waiting column and reason, and which test cases go.

**The tile**
16. C5: `GIVEN_UP` reads "Opgivet"; the number of tries stands beside it. r3's wording follows. Cases for an unreadable event (one try) and a collision.

**Records and the owner's run**
17. F N6: into the records table. F N7: "cross-domain authorized" on the rows named, and full paths.
18. F N8: the owner's run gains the repeat with the same id, a correction that waits behind the export and arrives after it, and one refused own-month attempt. Claude Code there makes the calls; the owner sees the tile and gets the
    answers in plain Danish or English. Times as Fable says.

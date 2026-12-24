# S157: the Orchestrator's rulings

1. **Theme:** what is stored stays right. Scope to refine: QUAL-274 (rebuilding Skema's read tables from empty loses what is not yet in the event log), QUAL-325 (two dated rows may cover the same day), QUAL-338 (a save that arrives out of order), QUAL-369 (a debt in a leaver's earlier year shows as 0), QUAL-367 (an organisation's agreement code is unchecked).
2. **Waits for the owner, does not hold the sprint:** TASK-15610 of S156, what a person sees in a month that is not over. If the answer comes before the plan, it joins.
3. **Not in scope:** QUAL-326 to QUAL-329 (checks and documents, the sprint after), role administration, hourly-paid staff, re-hire periods (QUAL-364).
4. **Standing:** reseed, never migrate. Fix-now-or-later is told, not asked. At most five review cycles per lens.
5. (Draft 1) **Save numbers are optional on the server** and always sent by the page: a save without them behaves as today.
6. **The change of `init.sql` is approved** for 15701 as one schema commit: the overlap and date rules, `btree_gist`, and the small tables of Part C.
7. **The register rows 274, 325, 369 and 367 are corrected** when the sprint's requirements are accepted; two new rows: a year-end debt of people still employed (cut to 0 and settled at once), and two services writing to one stream.
8. **Half 2 of Part C is judged in the review:** if either lens finds that its numbering can refuse a right value, it leaves the sprint and half 1 stays.
9. **The owner's question on days owed from an earlier year** is put after the question already open, one at a time. 15706 waits; nothing else does.

## Step 4, cycle 1 (Codex BLOCKED 2/11/2 on draft 1; Fable BLOCKED 1/10)

10. **Part C, half 2 leaves the sprint** (ruling 8; both lenses show a tab that can never win). QUAL-338 stays open with the smaller text.
11. **Part C, half 1 is made simpler and stricter.** No counting of holes. When the person presses send, the page waits for its saves to be answered, reads the whole month, and compares it with what is on the screen. If they differ, it shows the stored month, says that something changed, and sends nothing. If they are equal, it sends with the token of that very read. The server compares the token for **exact equality** under the person's lock, before it writes; otherwise 409 `month_changed_since_read`. The token is made in the same snapshot as the content.
12. **No new table for the token if it can be avoided.** Look first at what S152 built so that a leader approves only the version they saw (QUAL-309), then at Fable's idea: the largest outbox id on the month's rows. Whatever is chosen must change with every change of the month's content, removal and accepted blank days included, and survive a rebuild or fail closed. If none does, say why and propose the table.
13. **Part A.** (a) The order is claimed only for the seven Backend types under the person's lock; the audit rebuild needs completeness, not order. (b) Both rebuilds read both sources in one stable snapshot. (c) An unreadable row: the Backend starts, as today, and logs an Error naming the event, the person and the date where they can be read; the tool ends with a failure code. A stuck but readable row is replayed. The tests check the hours and the count, not only the start. The unreadable content is valid JSON of the wrong shape. (d) The other readers of the event log alone (Fable's note) go into the register row; `SegmentManifestProjectionRebuilder` is named, not changed.
14. **The publisher's duplicate branch** (Codex 5): check it in the code. If a duplicate insert aborts the transaction before the lookup, it is fixed in 15702 with a savepoint or `ON CONFLICT`, with a test of two publishers on one row. ADR-018's explanation is corrected by the Orchestrator.
15. **Part B.** (a) Two schema commits (ruling 6 amended): first `btree_gist`, and a token table if one is needed; second the rules together with the test repairs, after the census and after 15703. (b) `customary_days` keeps its strict rule (end after start) and gets one exclusion rule per form, dates and month-and-day, on ACTIVE rows, with a stand-in for an empty agreement; the criterion covers both forms, and one row with and one without an agreement, both accepted as today. (c) Empty rows still meet today's unique indexes; the tests respect that. (d) A table of every writer against same-day change, backdating, a scheduled row, voiding and reinstatement, with file:line; the four write paths Fable did not open are opened. (e) Which error comes first is tested directly: one row that breaks both the old index and the new rule gives 23505, per table; one race on a first create. Each route keeps its own answer, 409 or 412. (f) The census also loads the demo seed and runs the DemoSeed tests.
16. **Approver lines.** The end of a future line is set in `ReportingLineRepository.RemoveAsync`, so that every closer gets it: removal, moving a person, deactivation, removing a manager. Lines that cover no days do not count when "the last closed line" is found, per person and kind of line. New criteria: cancel a future line and assign another from today; move, and deactivate, a person with a future line.
17. **Part E.** The check is on the pair that will be stored, code and OK version, whenever either is sent and differs. Fields that are left out are kept from the row as it is when it is written, under a lock, not from the earlier read. Blank is refused also when blank is stored.
18. **Part D waits for the owner and is not planned in detail yet.** First trace whether days owed can really stand in an earlier year, or whether used days are drawn from the oldest year first so that the example cannot happen. Then: one rule that tells a debt from days left, rounded before the sign is judged, used by the store, the choices, the list **and the two balance views** (`BalanceEndpoints.cs:422`, `:1385`), and still true after a waiver. The leaving year's debt shown as days left in the balance view today is told as a finding, and fixed by itself if Part D does not come.
19. **The owner's question is rewritten:** it says that the debt of everybody still employed ends with the year today; it says why setting the debt off against days left in the leaving year is or is not offered; and it does not call A "no new rule". It is put after the question already open.

## Draft 2

20. **The token is a fingerprint of the content shown, together with S152's version of the month** (ruling 12 met; no table). It is worked out by one function from the rows of the read and from the rows under the send's lock.
21. **15709 starts now:** a debt in the leaving year is shown as a debt in all three balance views. It does not wait for the owner.
22. **HR's reuse of `TerminationClaimWaived`** for an earlier year is accepted if the owner chooses A, with a line in ADR-033.

## Step 4, cycle 2 (Codex BLOCKED 1/3/4; Fable APPROVED-WITH-WARNINGS 0/2/9)

23. **The page compares everything the token covers,** against what it last read or was told by a save's answer: hours, clock times, absences **with their vacation days**, and the month's status and version. A difference that is not in a cell's hours is named in words ("Feriedage for 14-10-2025 er ændret fra 1 til 2", "Måneden er afvist"). A test per kind.
24. **Empty is one thing:** a cell with 0, a cleared cell and an absent cell are equal; numbers are compared as the server stores them (two decimals). Tests: clear by 0 and by deletion, then send at the first press without a reload.
25. **The token's input is one model with two adapters,** written down in the plan field by field. The proof is a real read followed by each real send route, with several entries, absences and clock periods, and equal numbers and times written in different forms.
26. **15709 owns the one rule for a debt and lets the leaving year's settlement use it** (`CrystallizeTermination`; figures unchanged). The rule lives where Infrastructure and Backend both reach it, rounds in C#, and is never repeated in SQL. 15706 adds only the earlier year. `VacationSettlementService.cs` belongs to 15709 first and to 15706 after its merge.
27. **What the answer's old fields hold for a debt:** `forfeitDays` 0 and `forfeitPending` false in the balance answers, with the new field for days owed beside them.
28. **Criterion 27 is split by kind of row,** with today's true result for each: a leaving year with days left over is settled and shows 0; a deferred year-end shows its days; an unsettled year shows its balance. With carried-over and planned days not zero. Rounding cases −0.004, −0.005 and −0.006. Criterion 26 uses two dates.
29. **Races are forced, never hoped for** (criteria 6, 7 and 32): a pause between the rebuild's two reads, in both rebuilds; the event already in the log while its outbox row is unpublished, then one publisher; a held transaction for the rename.
30. **A cancelled future approver who had replaced someone:** the old line keeps its end. The 409 names the date and says that the new approver can be chosen from it and counts in the approval at once. Told, not asked. In criterion 14.
31. **Smaller points taken:** the 400 for an organisation names code and version; `role_config_overrides` is tested at the repository; 15703's tests are new files; the owner's question says that offsetting across years "is not researched or designed, and that comes first", and that HR is not told at the correction itself.
32. The lock-to-commit traces for the seven event types and the writer census are acceptance criteria of 15702 and 15701, not assumptions.

## Draft 3

33. **Ruling 24 corrected:** numbers are compared as the server stores them, which is four decimals, not two.
34. **A save's answer returns the touched days as stored,** so that the page's "last known month" follows its own saves. The re-read of the vacation cards does not update it. An entry's activity type and start and end time are not in the token, because the month never shows them.
35. **One extra stop is accepted:** when the answer to a working-time save was lost on a day with vacation, the page may name that day's vacation days once. Told, not asked.

## Step 4, cycle 3 (Codex BLOCKED 1/0/1; Fable not asked again, APPROVED-WITH-WARNINGS on draft 2)

36. **A save's answer never moves the "last known month" in silence.** For each touched day the page compares the answer with what it knew. An absence whose hours this save did not change, but whose vacation days are different, is named at once ("Feriedage for 14-10-2025 er ændret fra 1 til 2"), whoever or whatever changed it; only then does the last known month take the new value. The line stays until the person sends, changes month or closes it. A row in the answer that differs from the screen in hours or clock times does not move the last known month at all: the read before the send names it. New criterion 17d: an administrator changes 1 to 2, the person saves working time on that day, then sends: the change was named before anything was sent. This replaces ruling 35's special case.
37. **Criterion 28 also runs −0.005** through HR's list and the balance answers, if 15706 is built; until then criterion 27 claims only the function.
38. The verification of ruling 36 is part of the plan's review (Step 0b), on the contract as written there.

## The plan, draft 1

39. A line about changed vacation days that appears **during the press** stops that press; the next one sends.
40. **Loading the same month again** names changes in the same way as a save's answer does.
41. **Hours and clock times are compared with the screen only;** vacation days, status and version with the last known month.
42. **15701 is built by `backend-infrastructure`,** the Orchestrator having approved the `init.sql` change (ruling 6).
43. **A save's answer returns the absences of the touched days only** (date, type, hours, vacation days). The page uses nothing else.
44. **The census starts before Step 0b has ended.** It is a trial on a branch of its own that is never merged; the plan's review may change the rules afterwards.

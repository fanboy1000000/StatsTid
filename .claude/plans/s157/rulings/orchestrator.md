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

## Step 0b, cycle 1 (Codex BLOCKED 2/4/2; Fable APPROVED-WITH-WARNINGS 0/5/10)

45. **K3 knows its own edits; it does not infer them.** A save's answer is taken in with the list of cells that very save posted. An absence is "changed here" only if its cell is in that list.
46. **K3, a later load of the same month** replaces the whole screen, so for every absence whose vacation days differ from the last known, the change is named, also when its hours differ too; then screen and last known month take the stored rows whole. New row in 17d: 7.4 hours and 1 day become 8 and 2 elsewhere; a load; working time saved; send: named before anything was sent.
47. **K3, after a stop,** everything the stop named is the last known month, and the screen shows it; status and version too. When the screen takes a stored row's hours, the last known month takes that row whole. In 17 a vacation cell with "the second press sends, and no line about vacation days"; in 17b "the next press sends", where the status allows sending.
48. **Two stored rows in one cell (Codex 2) cannot occur:** the database allows one current row per cell (`ux_time_entries_proj_current_skema_cell`, `ux_absences_proj_current_skema_cell`), and the route that wrote additive rows was removed in S148; databases are reseeded. K1 says so in one line, and what the page does if it happens all the same: the read shows two rows for one cell, so it sends nothing and names the cell. One test with a made-up answer. *(Fails closed.)*
49. **K9:** the balance summary is not reachable for a deactivated person. It leaves criterion 26 and the RED table; the change at `:422` stays as a guard, tested on a state made by hand and named so. Criterion 27 says which view each row is read in. Whether HR should open a leaver's summary is registered, not built.
50. **Tests:** each `-T` makes two commits, RED and GUARD first (what `ci/s157-tests` takes), GATE second in files of its own. The page's typed-wire rows (15705-T) come after the types commit, in a commit of their own.
51. **Who changes expected values in 15701:** the census report says test or product, with the writer traced; `test-qa` rewrites the values; 15701 touches only wiring. The 5a review reads every changed value against the census list.
52. **Deliberate errors:** M4 is split: without the snapshot the row is missing; without the event-log exclusion an event in both sources is counted in `FromOutbox` twice. M28 is caught by the settlement's state at −0.004 (SETTLED, not PENDING_REVIEW).
53. **More tests:** a competing audit insert after the snapshot, one row and no error 40001; M9 forced by a held lock; criterion 10 also for the unique indexes on open rows, `reporting_lines` included; criterion 8's row for `customary_days` is a GUARD.
54. **K7:** 15708 also searches for catch-alls around writes to the eleven tables, and lists them.
55. **Scopes written out** for 15701, 15702 and 15709 (`init.sql`, `tools/ProjectionBackfill/`, `SK/Calendar/`), each authorized here. The knowledge-base entries per task are added. A quiet census is not proof of which error comes first: criterion 10 in CI-2 is.
56. If the plan's review changes K6 after the census, the touched cases are run again.

## The plan, draft 2

57. **The planner's four readings are confirmed:** (1) a cell this save posted with unchanged hours but changed vacation days is named; (2) "no line about vacation days" in ruling 47 is about the second press; (3) an answer sent before the latest load, or older than one already taken in for that day, is not used; (4) when the load after a refusal for blank days names a change, the dialog does not open. The one needless extra press is accepted.

## Step 0b, cycle 2 (Codex APPROVED-WITH-WARNINGS 0/2/1)

58. **Criterion 10 follows the indexes that exist.** 23505 is expected only where a unique index covers the collision. Closed rows with the same start in `local_agreement_profiles` and `reporting_lines` were accepted before and give 23P01 now: RED, not GUARD. 15701-T lists the unique indexes per table.
59. **The two copies of the wage-type table** (`Segmentation/TestFixtures.cs`, `Outbox/ForcedRollbackHarness.cs`) get the new rules in 15701; the comparison with `init.sql` is kept as it is.
60. **No overlapping test data is removed before its writer is traced** (15701-T2 waits for the census decisions). Seeds with `ON CONFLICT DO NOTHING` without columns are checked for rows that vanish in silence, `EntitlementConfigSeeder` included. The cloud run proves whether `btree_gist` exists in the CI image.
61. The balance summary's hand-made state (ruling 49) may be RED in CI-1; it is named as hand-made.

## Step 0b, cycle 2 (Fable APPROVED-WITH-WARNINGS 0/1/7). The plan is approved by both lenses.

62. **Rows skipped in silence.** `ON CONFLICT DO NOTHING` without columns now also skips an overlapping row. (a) The census table gets the outcome "a row is missing and no error". (b) 15701 lists every such insert into the eleven tables, in `tests/` and in the product, and compares row counts per test class with and without the rules. (c) The new tests never use that form in their own inserts. (d) Criterion 12 also states the seeded row counts of the eleven tables.
63. **An existing database must be reseeded;** K6 says so, and the owner is told at the close.
64. **15701's rules, the two copies of the wage-type table and 15701-T2 merge as one.** `Outbox/ForcedRollbackHarness.cs` belongs to 15701; 15702-T does not touch it.
65. **`DatedRowRulesTests` runs on the real `init.sql`,** never on `ProfileTestSchema`.
66. **22a has no case with two stored rows in one cell.** K1's sentence is made exact: the indexes cover SKEMA rows; nothing writes other rows any more. The page's made-up case (ruling 48) stays.
67. **Known and chosen:** when the person enters the same absence again after somebody else's change, the vacation days that follow from the person's own entry are taken in without a line. It becomes a row in K3's walk.

## While the tests are written

68. **Removing a manager whose employee has an approver line that starts later** (`ReportingLineEndpoints.cs`, step 1 of `/remove`): the replacement's line starts on the later of today and the replaced line's own start. Today the whole removal is refused with 400, because the replacement would start before the line it replaces. The 400 in `AssignAsync` itself is unchanged. The rows, the events and the audit carry that same date. Built in 15703; one more RED in `ApproverLineClosersTests`. *(A fix found on the way: told, not asked.)*
69. **REF is corrected:** setting a person inactive (`AdminEndpoints.cs`, `isActive:false`) does not close their own approver lines; only a move to another organisation and `/remove` do. Criterion 15's "deactivated" means `/remove`. The other route's behaviour is not changed in this sprint and is registered as a question.
70. 15707-T has no GATE commit, since nothing in it needs a new type. 15709-T's two extra tests stand.
71. **The rebuild tool says it succeeded when it did nothing** (`tools/ProjectionBackfill`, `--target audit_projection` and the audit half of `all`: no mappers are registered, so nothing is read and the answer is 0). Fixed in 15702. If the mappers can be registered through what the services already share, the tool does that and rebuilds. If not, the audit target answers with a text that names the service which does rebuild them, and a code of its own that is not 0; `all` first does the hours, then answers the same. The implementer chooses by what the code allows and says why. *(Told, not asked.)*
72. 15702-T's declared deviations are accepted: criterion 4 on tables that are not emptied; no warning either in criterion 7; the extra guard for K5's third row.
73. **15707 after its review (Fable APPROVED-WITH-WARNINGS 0/1/4).** Two tests are added: an organisation deleted while the change waits gives 404 and writes no event and no audit row; a creation with a name only is refused when the default pair is not in force. `FOR UPDATE` stays, as K10 names it. The other notes need nothing.
74. **What a person sees when a new approver would start too early (15710, `ux`, S).** Both places (`editPerson/ApproverSection.tsx`, `enhedsspor/StrukturPanel.tsx`) show every 409 as "Der findes allerede en godkender. Genindlæs og prøv igen." and always send today. For `reporting_line_starts_too_early` they show the server's own message and a button "Vælg fra {dd-MM-yyyy}", which sends the same choice from `earliestDate`. Every other 409 is unchanged. *(K8's message told the person to choose a date nobody could choose. Told, not asked.)* The two comments in `AdminEndpoints.cs` that say a closed line always ends today are corrected by the Orchestrator at the merge.
75. **`ReportingLineAuditRaceTests`:** the census's unexpected failure. The test's own setup stored two lines for the same days; the product did not. The setup closes the old line where the next one starts; no expected value changes. To be confirmed by the census's second half.
76. **`WaiverResolutionTests.cs:371`** (`Summary_PendingReviewTerminationRow_PositiveRemainder_NullClaimFields`) states that a waiting debt is shown as days left, the opposite of K9, and is green only because its hand-made row contradicts itself (2.92 days flagged as debt; a snapshot of 12.5 earned and 0 used). `test-qa` gives it a snapshot that really is −2.92 and K9's expected values. Reason for the change: criterion 26.
77. **15709 after Codex (APPROVED-WITH-WARNINGS 0/2/1).** The Error line for an unreadable snapshot is written where the snapshot is needed, that is for a row still waiting. A settled row's debt is decided and does not depend on it; K9 is read so, and the code stays. The types come with the types commit. Rows are records (equal by value) and the reads leave REVERSED out, so the note is closed.
78. **15704's own finding** (a `SUBMITTED` month rejected between the comparison and the status change): no route writes `SUBMITTED` any more and databases are reseeded, so nothing is built. It is registered.
79. **15702's deviations are accepted:** `all` with both faults ends with 4 (missing data wins) and prints both messages; the tool prints the hours result only; `ProjectionBackfillToolTests` stands. The comments that are out of date in files outside the task, and the two new counts in the start-up line (`Program.cs:635`), are corrected by the Orchestrator at the merge. The event id taken from the content and not from the row is registered.
80. **15703 after its review (Fable APPROVED-WITH-WARNINGS 0/1/5).** One test is added: a person is moved, and a new approver in the new organisation cannot start before the day of the move (409 that names it; accepted from that day). The import's misleading 400 for a row before the current line's start is older than the sprint and is registered.

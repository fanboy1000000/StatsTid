# Refinement: Sprint 157, what is stored stays right

*Draft 1, 2026-12-24, by the Planning Drafter for the Orchestrator. Rulings: `.claude/plans/s157/rulings/orchestrator.md`, cited as "ruling 1" to "ruling 4". "S156 ruling 81 c" is from the last sprint. The code is the same as at S156's close, `324a81c5`. Nothing was built, tested or run: every "today" below comes from reading the code. "(unproven)" marks what only a run, or a source not read, can settle.*

| Short name | File |
|---|---|
| PBS, APBS | `ProjectionBackfillService.cs`, `AuditProjectionBackfillService.cs` in `src/Infrastructure/StatsTid.Infrastructure/` |
| OP | `src/Infrastructure/StatsTid.Infrastructure/Outbox/OutboxPublisher.cs` |
| VSS | `src/Infrastructure/StatsTid.Infrastructure/VacationSettlementService.cs` |
| RLR | `src/Infrastructure/StatsTid.Infrastructure/ReportingLineRepository.cs` |
| SE, AE, AD, VSE, RLE | `SkemaEndpoints.cs`, `ApprovalEndpoints.cs`, `AdminEndpoints.cs`, `VacationSettlementEndpoints.cs`, `ReportingLineEndpoints.cs` in `src/Backend/StatsTid.Backend.Api/Endpoints/` |
| ACF | `src/Backend/StatsTid.Backend.Api/Endpoints/Helpers/AgreementCodeInForceCheck.cs` |
| init.sql | `docker/postgres/init.sql` |

Words used throughout:

- **Event log:** the permanent list of everything that happened (table `events`).
- **Outbox:** the waiting room. A save writes its event here first, in the same transaction as the save. A background job, the **publisher**, copies it to the event log a moment later.
- **Read table:** a table made from events so that screens are fast, for example the hours of a month. It can be rebuilt.
- **Stuck row:** an outbox row that has failed ten times. The publisher stops trying it, and everything behind it for the same person waits too (OP:64, :192-202).
- **Dated row:** a row that is true from one day until another, for example "Anna is on HK from 1 March". The end day is the first day it no longer holds.

## What You Asked For

Five known places where something stored can be lost, contradict itself, or be shown wrongly: QUAL-274, 325, 338, 369 and 367.

## What You Actually Need

| Finding | Verdict | What it means today |
|---|---|---|
| QUAL-274 | Confirmed, and **wider than the row** | A rebuild forgets saves the publisher has not yet copied. A normal restart can also put an older vacation-day value back. The audit read table has the same hole |
| QUAL-325 | Confirmed, but "no live case known" is **wrong** | The database accepts two rows for the same day. Approver lines can get there today through the ordinary route |
| QUAL-338 | Confirmed | A slow, broken save can land after the page has read the month, and hours other than those shown are sent |
| QUAL-369 | Confirmed, wrong place named | HR reads 0 for a person who owes days. The only closing choice records "tabt", lost vacation |
| QUAL-367 | Confirmed, risk **smaller** than feared | A made-up code can be stored on an organisation. No seeded or test organisation found would be refused |

**Corrections a builder needs**

| The register says | The code shows |
|---|---|
| 274: "Populated tables are safe" (its own later note says not) | The note is right. The rebuild writes vacation-day values with no newest-wins check (PBS:237-239), at every Backend start (`Program.cs:633`) |
| 274 names only the hours tables | APBS:112-115 also reads only the event log |
| 274: missing "until the next start after it is published" | True, and that is all the healing there is: the publisher does not fill the read table |
| 325: "No live case known" | RLR:288 compares a new approver line only with the *open* line. The start date comes from the caller unchecked (RLE:193). See Part B |
| 325: "mostly two with the same start" | `local_agreement_profiles` and `reporting_lines` lack that protection. They only refuse two open rows |
| 369 names `SettleLeaverDeferredDispositionAsync`, `Math.Max(0, …)` | The cut to 0 is in `Partition` (VSS:2074-2075), which ordinary year-ends share. The method only calls it (VSS:835). **Do not change `Partition`** |
| 367: "once it is known which seeded and test organisations it would refuse" | None found. See Part E |

## Proposed Approach

### Part A: a rebuild forgets nothing (QUAL-274)

**What happens today.** Bo registers 8 hours. The hours, the read-table row and the outbox row are stored together. The publisher has not yet copied the event. If the read tables are now emptied and rebuilt, Bo's 8 hours are gone from the screen and from pay. They are still in the outbox, but the rebuild does not look there (PBS:176-188).

**When it can happen.** A rebuild from empty happens only when someone empties the tables by hand and restarts, or runs `tools/ProjectionBackfill`. The code itself prescribes that recovery (PBS:77). But the vacation-day overwrite needs no emptying: a normal restart is enough when an older revaluation is published and a newer one is not.

**Proposal:** read both places.

1. Read the event log in its own order, then the same person's outbox rows that are not yet published and not in the event log, in outbox order. One snapshot for both, as today (PBS:291).
2. This order is right. ADR-018 promises that one stream (one person's events) is published in outbox order. So an unpublished row is always later than every published one.
3. **A stuck row is included.** It is a committed fact; only the copying failed. The publisher does not read the content, so the content is normally fine. If it cannot be read, the rebuild warns and counts it, as for an unreadable event today (PBS:439). Today only one kind of error is caught there; broken JSON must be caught too, or the Backend would not start.
4. The same change in the audit rebuild, for all event types and all services.
5. The vacation-day overwrite is then fixed as well: the newest value comes last and wins.

**Rejected: wait until the outbox is empty.** The publisher starts only after the rebuild (`Program.cs:68` registers it; it runs when the host starts, after `:633`), so the start would wait for itself. One stuck row would keep the system down for ever.

**Rejected: refuse to rebuild.** Same problem: a stuck row would block the very recovery it calls for.

Size M. The Orchestrator adds a note to ADR-018 D13, which describes the rebuild as reading `events` joined to the outbox.

### Part B: one day, one answer (QUAL-325)

**What happens today.** Payroll asks "which agreement was Anna on, on 12 March?". The database would accept two rows that both say yes. The programs are careful, so for pay tables no route is known to create it. A mistake in new code, or a hand edit, would not be stopped.

**Proposal:** two database rules per table.

- **No overlap:** an *exclusion constraint*, a rule that refuses a row whose days overlap another row for the same key.
- **No end before start:** `effective_to >= effective_from`. It must allow *equal* dates. A row that ends the day it starts covers no days, and the system uses it on purpose to retire a row.

PostgreSQL 16 can do this with the extension `btree_gist`, which ships with the image in use (unproven until applied).

| Table (init.sql line) | Key | Protected today against | Rule |
|---|---|---|---|
| `employee_profiles` :494 | person | two open, same start | yes |
| `user_agreement_codes` :617 | person | two open, same start | yes |
| `user_organisations` :673 | person | two open, same start | yes |
| `local_agreement_profiles` :852 | organisation, agreement, version | two open only | yes |
| `wage_type_mappings` :141 | time type, version, agreement, position | two open, same start | yes |
| `entitlement_configs` :1800 | type, agreement, version | two open, same start | yes |
| `role_config_overrides` :2675 | category, agreement, version | two open, same start | yes |
| `employee_entitlement_eligibility` :3124 | person, type | two open, same start | yes |
| `employee_hr_facts` :985 | person | two open, same start | yes, ACTIVE rows only |
| `customary_days` :931 | organisation, agreement, and date or month and day | a check in code, and end after start | yes, ACTIVE rows only. The agreement can be empty, and empty never equals empty in such a rule, so it needs a stand-in value |
| `reporting_lines` :2925 | person, kind of line | two open only | yes, **with the fix below** |

**Left out, with reasons:** `rule_versions` (one row per key), `position_override_config_versions` (no end date; the newest wins), `local_configurations` (replaced by profiles), `manager_vikar` (no from-date), `approval_periods` and `overtime_pre_approvals` (requests, not dated settings).

**Do today's writers survive the rule?** Yes, by reading. Every writer that changes two rows closes the old one first and inserts after. So the rule can be checked at once, statement by statement, and need not wait for the end of the transaction. Rows taken out of use are kept out by the ACTIVE condition or cover no days.

**A trap: which error comes first.** When two people save at once, the losing save hits today's unique index, and the routes turn that error (code 23505) into a polite 409. The new rule gives another error (23P01), which nobody catches, so the person would get a 500. Therefore:

- Keep every unique index, and add the new rules after them, so the old error should come first (unproven; criterion 9 tests it).
- One new shared mapping turns 23P01 into a 409 for anything left.

**The live hole: approver lines.** HR removes Bo's approver on 20 March, so the line ends that day. HR then adds a new approver "from 1 March". There is no *open* line to compare with, so it is stored, and both lines cover 1 to 20 March. The file import does the same (RLE:1130). Also, removing a line that starts in the future ends it today, before it began. Screens and approval use open lines only, so nobody is paid wrongly; the history is wrong.

Fix, told and not asked (ruling 4):

- A new line may not start before the last closed line ended. The answer is a 409 that names the date. The import reports it on its row.
- Removing a future line ends it on its own start day, so it covers no days.

**Tests.**

- `DatedRecordTimelineParityTests.cs:120-180` inserts overlaps on purpose: profiles, organisations and agreement codes. It proves that the latest start wins. That situation can no longer be stored. The overlap days go; the gap days stay.
- About 130 test files insert directly into these tables. Reading found no other overlap, but reading is not proof **(unproven)**. So the first step is a **census**: apply the rules on a branch, run the whole suite, list what falls.
- Old-schema migration tests (`EndExclusiveMigrationTests`, `ProfileMigrationTests`, `ProfileUniquenessTests` and others) need a look: init.sql is applied again on top of old tables there.

Size L, because of the census, not the SQL.

### Part C: a late save cannot win unseen (QUAL-338)

**What happens today.** The cell holds 8. Bo types 7, and the connection breaks while the server is still working. Bo types 6, which is stored. The page reads the month and shows 6. Now the server finishes the first save. 7 is stored, the page shows 6, and Bo sends the month with 7.

**One route only.** All month cells are written by `POST /api/skema/{employeeId}/save` (SE:831). It already takes one lock per person (SE:2793), so one check inside that lock covers everything. Once a month is sent, a late save is already refused.

**No smaller rule was found that is also right.** Three were weighed:

| Idea | Why not |
|---|---|
| A version of the month, refuse if it moved | The page saves several cells at the same time. It would refuse its own saves |
| The version of the cell the person typed over | If the lost 7 lands *first*, Bo's correct 6 is refused |
| One rising number per person and month, held by the page | After a reload the page does not know which numbers are still out |

**Proposal, in two halves. They close different doors.**

**Half 1: the send refuses what the page has not seen.**

- The server keeps one number per person and month. Every save that changes something raises it by one. Reading the month and saving both return it.
- The page sends the number along when the person sends the month. If the stored one is higher, the server answers 409 `month_changed_since_read`. The page reads the month again and says that something changed.
- If the numbers in the page's own answers have a hole, the page reads the month before it sends.
- This applies to both send routes: AE:309 and AE:1904.

**Half 2: the server refuses an older save.**

- Each read of the month hands out a new, always rising *read number*. Each save carries that number and its place in the page's own order: "read 41, save 3".
- The server remembers, per cell, the order of the last save, also when the save emptied the cell. A save with an older order for any of its cells is refused as a whole: 409 `skema_save_out_of_date`, with the cells listed.
- **What the page shows:** for the listed cells, the stored value and a short line that a later change is kept. The other cells of the same save were *not* stored either, so they stay unsaved and are sent again. The existing handling of unsure saves from S152 to S155 stays as it is (`useSkema.ts`, `cellRecords.ts`); this is one new named answer in it.

**Why both?** Half 2 stops the example above. It cannot stop this one: the cell holds 8, Bo types 7, the save is lost, the page reads 8, Bo is content and types nothing. If 7 then lands, there is no newer save to compare with. Only half 1 catches that. Half 1 alone catches both *before sending*, but leaves Bo to notice that 6 became 7.

**So half 1 is the smallest rule that removes the harm in the register row: hours sent are hours shown.** Half 2 is the comfort of never losing the later value.

**Two open tabs.** A save from the tab that read the month first, on a cell the other tab has since changed, is refused. The person sees the stored value and types again. Today the older tab wins silently.

**Details for the builder**

- The numbers live in small tables of their own, outside the events. They are not rebuilt. If they are emptied, the check simply starts over.
- The read number comes from a database sequence, taken before the month is read. It cannot be taken inside a read-only transaction.
- A save without the numbers behaves as today. About 51 test files post to the route without them. The page always sends them. See the points for the Orchestrator.

Size: half 1 is S to M, half 2 is M. Server and page are separate tasks.

### Part D: a leaver's debt is shown as a debt (QUAL-369)

**What happens today.** Anna got 25 days in the vacation year 2024/25 and took 27. She leaves in November 2025, before that year is settled at the end of December. HR's list "Afregninger til gennemgang" shows the year with **0** marked days. The truth is that she owes 2.

| HR's choices today | The year she left in | An earlier year |
|---|---|---|
| What the number means | Days owed (VSS:1426-1432) | Days left; a debt is cut to 0 |
| Waive the debt ("eftergiv") | Yes (VSE:746) | Refused (VSE:531-541) |
| Deduct from pay | Refused, waits for the payroll supplier (VSE:437) | Same |
| Record as lost ("tabt") | Refused (VSE:503-527) | **Allowed**, and it emits "days lost to the vacation fund" |
| Postpone | Refused | Allowed |

All choices are made through the API. The list has no buttons, and that does not change here.

**What the earlier year needs, if the owner chooses A in question 1:**

1. In the leaver method only, work out the number *before* the cut to 0, as the leaving year does. Below zero: store the size of the debt.
2. The kind, "days owed" or "days left", follows from the figures stored with the row. No new column.
3. For a row with days owed: waiving is allowed; "tabt", postponing and "feriehindring" (vacation prevented by, for example, illness) are refused with a clear text. For days left: as today.
4. The list says "Skylder 2 dage" or "2 dage tilbage". The leaving year gets the same label, because today its debt is also shown as a bare number.

The database already allows a waived year-end row: no rule in `vacation_settlements` (init.sql:3475) ties waiving to the kind of row. Size M.

**Found beside it, not in the register:** a person who has *not* left and ends a year below zero is also cut to 0 and settled at once (VSS:375-380). Nobody is told. Same question, larger group. Proposal: a register row of its own, and not in this sprint; the owner's answer to question 1 will point the way.

### Part E: an organisation's agreement must exist (QUAL-367)

**What happens today.** An administrator can store "HKK" on an organisation, when it is created (AD:130) or changed (AD:321). The person's agreement is not affected. But the organisation's settings page looks up "HKK" (`ConfigEndpoints.cs:99-100`), finds nothing and fails.

**Proposal:** the check that people's codes got in S156 (ACF), asked for today's date.

- **Create:** a code that is sent is checked. Left out or blank still means "AC", as now.
- **Change:** a code that is sent *and differs from the stored one* is checked. Left out means unchanged. Blank counts as sent and is refused; today a blank is stored.
- Same answer as for people: 400 `agreement_code_not_in_force`, with the Danish text.

**Would anything break?** By reading, no.

- "An organisation without a code" cannot exist: the column may not be empty and defaults to "AC" (init.sql:395 on).
- Seeded organisations use AC and HK (init.sql:1124-1131). Demo organisations use codes from AC, HK and PROSA. All three are published for both OK24 and OK26.
- Test organisations inserted directly use AC or HK, and do not pass through the route anyway.
- The page never sends a code when it creates an organisation. Changing only the name is not checked.

Size S.

## Do all five parts fit one sprint?

Probably, if the census in Part B is kind. The total is about the size of a full sprint: one L, four M, three S.

**Order of value:** A and D correct something wrong today. B guards pay. C is rare but sends wrong hours. E is small.

**If something must go, cut in this order:**

1. Half 2 of Part C, server and page. Half 1 stays, and with it "hours sent are hours shown". QUAL-338 then stays open with a smaller text.
2. `customary_days` from Part B; it has a check in code already.
3. The approver lines from Part B, both rule and fix.

Part D waits for the owner. If the answer comes late, it moves out alone; nothing depends on it.

## Tasks and order

| Task | What | Role | Size | After |
|---|---|---|---|---|
| 15701 | Part B: constraints, checks, and the small tables for Part C in the same schema change. Census of the whole suite, then test repairs | data-model, test-qa | L | – |
| 15702 | Part A: both rebuilds, the tool, their tests | backend-infrastructure | M | – |
| 15703 | Approver lines: start not before the last end, removal of a future line, import | backend-infrastructure | S | – ; must be merged before the rule on `reporting_lines` is switched on |
| 15704 | Part C server: numbers in read and save, the refusal, the send check | backend-infrastructure | M | the schema commit of 15701 |
| 15705 | Part C page | ux | M | 15704 |
| 15706 | Part D, server and list label | backend-infrastructure, then ux | M | the owner's answer |
| 15707 | Part E | backend-infrastructure | S | – |
| 15708 | One new, shared mapping of 23P01 to 409. None exists for database errors today; `ConfigLookupRefusalMiddleware` (`Program.cs:672`) is the pattern | backend-infrastructure | S | – |

15701 commits its schema first and the test repairs after, so that 15704 is not held up by the census.

**File ownership: no file has two owners**

| Files | Who |
|---|---|
| init.sql, `DatedRecordTimelineParityTests.cs`, and every test the census fells except those named below | 15701 |
| PBS, APBS, `tools/ProjectionBackfill/`, `ProjectionBackfill*Tests.cs`, `WorkTimeBackfillTests.cs`, `Adr032BackfillFeriedageTests.cs`, `ProjectionSchemaTestFixture.cs`, `AuditProjectionBackfillIdempotencyTests.cs`, `AuditProjectionTestSchema.cs` | 15702 |
| RLE, RLR, reporting-line tests | 15703 |
| SE, AE, `Contracts/SkemaResponses.cs`, a new repository for the numbers, new server tests | 15704 |
| `useSkema.ts`, `cellRecords.ts`, `pageSaves.ts`, `SkemaPage.tsx`, `skemaPageServer.tsx` and their tests | 15705 |
| VSS, VSE, `HrFollowUpSettlementReadRepository.cs`, `HrFollowUpSettlementEndpoints.cs`, `HrFollowUpSettlementResponses.cs`, `FollowUpLists.tsx`, settlement tests | 15706 |
| AD, ACF, organisation tests | 15707 |
| A new middleware file and its test | 15708 |
| `Program.cs` (one registration line each for 15704 and 15708), `openapi.json`, `api-types.ts`, `docs/generated/db-schema.md`, ADR notes, registers | The Orchestrator, at merge |

15704 and 15706 both change what the API returns. Each builds its own generated files to compile; the Orchestrator generates them again after each merge.

**Not in this sprint** (ruling 3 unless said): QUAL-326 to 329; role administration; hourly-paid staff; re-hire periods (QUAL-364); buttons for HR's settlement choices; deduction from pay; the year-end debt of people still employed. What a person sees in a month that is not over (TASK-15610) joins only if the owner answers before the plan (ruling 2).

## Open Questions

*One question for the owner. Everything else has a best answer inside the architecture and is proposed above.*

### Question 1: what can HR do with vacation days owed from an earlier year?

**Example.** Anna got 25 days in the vacation year 2024/25 and took 27. She leaves in November 2025. HR sees two rows. The year she left in is right. The earlier year says 0, and the only way to close it is "tabt", which says that Anna *lost* vacation. In truth she owes 2 days.

| Option | What HR gets | For and against |
|---|---|---|
| **A. The same choice as for the year she left in (recommended)** | "Skylder 2 dage". HR can waive the debt. Deduction from pay comes for both years at once, when the payroll supplier can receive it | One rule for all debts. Until deduction exists, HR can only waive or let the row wait |
| B. Show it, no choice yet | "Skylder 2 dage", and the row stays open | Nobody waives by mistake. The list grows with rows that cannot be closed |
| C. The debt ends with the year | The row says that 2 days too many were taken, and closes | Least work for HR. The state gives up money without anybody deciding it |

**Recommendation: A.** It shows the truth, invents no new rule, and leaves the decision with a person.

**What is not known.** The law research in ADR-033 covers deduction when a person leaves before the days are evened out (Ferieloven § 7), limited to pay still owed. Whether it also reaches a debt from an *earlier, closed* year was not researched **(unproven)**. A does not depend on it, because it deducts nothing. It must be researched before deduction is built.

## Assumptions

1. No real data exists. Databases are seeded again; nothing is migrated (ruling 4).
2. ADR-018's order per stream holds for the seven event types the hours rebuild reads. They are written by the Backend only.
3. All environments run PostgreSQL 16 with `btree_gist` available, also on the owner's other machine and in CI (unproven).
4. No program outside the page saves month cells.
5. An outbox row is kept after publishing. If a clean-up of the outbox is ever built, Part A must be read again.

## Acceptance Criteria

*Each names the wrong outcome it would catch. All are new tests unless said.*

**Part A**

1. A registration in the outbox and not in the event log is in the hours read table after emptying and rebuilding. *Catches: Bo's 8 hours gone.*
2. The same for a removal: published registration, unpublished removal, rebuild, and the cell is empty. *Catches: deleted hours coming back.*
3. The same with the outbox row stuck at ten attempts, and with a later row behind it. Both are there. *Catches: a stuck person losing everything since.*
4. On tables that are *not* emptied: an older published vacation-day value and a newer unpublished one. After a start the newer stands. *Catches: a restart changing vacation used.*
5. After the publisher has caught up, a second rebuild changes nothing. *Catches: hours counted twice.*
6. An outbox row with unreadable content: the rebuild finishes, warns and counts one. *Catches: a Backend that cannot start.*
7. Criteria 1, 3 and 5 for the audit read table, with one row from the payroll service. *Catches: an audit trail with holes.*

**Part B**

8. For each table in the list: an overlapping row is refused by the database; a row starting the day the other ends is accepted; a row covering no days is accepted; an end before the start is refused. *Catches: a missing rule, and one that refuses ordinary changes.*
9. Two simultaneous changes to the same person's agreement, and to the same payroll code: one succeeds, the other gets the same 409 or 412 as today, never a 500. *Catches: the new error taking the old one's place.*
10. A withdrawn row (`employee_hr_facts`, `customary_days`) does not block a new row for the same days. *Catches: HR unable to correct a mistake.*
11. Two customary days for the same date and organisation, both without an agreement, are refused. *Catches: the empty value slipping past.*
12. init.sql applied twice to the same database gives no error and the same rules. *Catches: a second start that fails.*
13. An approver line removed on 20 March, then a new one from 1 March: 409 that names 20 March, nothing stored. From 20 March: accepted. The import reports the first on its row. *Catches: two approvers for one day.*
14. Removing an approver line that starts next month succeeds, and it covers no days. *Catches: a 500 from the new check.*
15. The census is in the task report: which tests fell, and for each whether the test or the product was wrong. *Catches: a real product error "repaired" in a test.*

**Part C**

16. Half 1: 8 stored, the page reads, a save of 7 lands afterwards, the page sends. The answer is 409 and the month is not sent. After a new read the page shows 7, and sending works. Both send routes. *Catches: hours sent that nobody saw.*
17. Half 1: the page saves three cells at the same time and then sends. It succeeds at the first try. *Catches: the page refused because of its own saves.*
18. Half 2: "read 41, save 3" arrives after "read 41, save 4" for the same cell. It is refused, and save 4's value stands. *Catches: the older value winning.*
19. Half 2: the same when save 4 *emptied* the cell. *Catches: a removed value coming back.*
20. Half 2: a refused save held cell X (overtaken) and cell Y (not). The page shows the stored value in X, keeps Y as unsaved and sends it again; Y ends up stored. *Catches: Y lost silently.*
21. Half 2: the lost save lands *first*, and the person's later one second. The later is accepted. *Catches: refusing the right value.*
22. Half 2: after a reload, an old save of the same cell from before the reload is refused once a newer one is stored. *Catches: numbers starting over with the page.*
23. A save without numbers works as today, and the existing tests of the page's unsure saves stay green unchanged. *Catches: S152 to S155 broken.*

**Part D** *(if A is chosen)*

24. 25 earned, 0 carried over, 27 used, person left: the row says 2 days owed, and the list "Skylder 2 dage". *Catches: 0.*
25. 25 earned, 20 used: 5 days left, choices as today. *Catches: the sign turned round.*
26. 25 earned, 25 used: 0 days and not called a debt. *Catches: "Skylder 0 dage".*
27. On a row with days owed: waiving closes it, records 2 waived days and 0 lost ones. "Tabt", postponing and "feriehindring" get 422 and change nothing. *Catches: a debt recorded as lost vacation.*
28. An ordinary year-end for a person still employed gives exactly the same figures as before. The existing tests stay green unchanged. *Catches: a change in the shared `Partition`.*

**Part E**

29. Creating an organisation with "HKK": 400, nothing stored, no event. With "HK": created. Without a code: created with "AC". *Catches: the check missing, or stopping the ordinary dialog.*
30. Changing to "HKK" or to blank: 400, the name also unchanged. *Catches: half a change stored.*
31. Changing only the name of an organisation whose stored code is no longer in force: succeeds. *Catches: an old organisation that cannot be renamed.*
32. A code with only an unpublished draft: 400. *Catches: "exists" mistaken for "in force".*

## Risks & Conflicts

| Risk | What we do |
|---|---|
| The census fells many tests. A local run is slow, and Docker does not work on this machine | Census first, on a branch, before anybody depends on it. Cut order above |
| The new database error comes before the old one, and people get a 500 | Criterion 9, plus the shared mapping (15708) |
| Half 2 refuses a save it should accept, and a person loses typed hours | Criteria 17, 20 and 21. Half 2 is also first to be cut |
| The read number makes a GET write to the database (a sequence only) | Harmless in itself, but it must stand outside read-only transactions |
| init.sql is needed by both B and C | One owner, 15701, one schema commit |
| Payroll also writes to `employee-…` streams, which ADR-018 D6 gives to one service | Does not affect the seven types. The Orchestrator registers it, or notes it in the ADR |
| "Waive" on an earlier year is used by mistake, because it is the only choice | The text says that deduction comes later, and that the row may wait |

## Points for the Orchestrator

1. **Save numbers optional or required?** Proposed: optional on the server, always sent by the page. Required is stricter, but touches about 51 test files.
2. **Register:** correct rows 274, 325, 369 and 367 as in the table above. New rows: the year-end debt of people still employed; two services on one stream.
3. **ADR notes:** ADR-018 D13 (the rebuild's source), ADR-033 (days owed on a year-end row), and one on overlap rules in the database.
4. **init.sql** is changed only with your approval (15701).

## Readiness

Parts A, B, C and E can be planned now. Part D is ready except for question 1. The census decides whether Part B is L or more; that is known only after a run.

## Revision history

- **Draft 1, 2026-12-24.** First draft. From reading only.

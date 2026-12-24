# Refinement: Sprint 157, what is stored stays right

*Draft 3, 2026-12-24, by the Planning Drafter for the Orchestrator. Rulings: `.claude/plans/s157/rulings/orchestrator.md`, cited as "ruling 1" to "ruling 56". The code is the same as at S156's close, `324a81c5`. Nothing was built, tested or run: every "today" below comes from reading the code. "(unproven)" marks what only a run, or a source not read, can settle.*

## What changed since draft 2

Everything not named here is copied unchanged. Criteria keep their numbers; new ones have a letter.

| Section | Change | Criteria |
|---|---|---|
| Part A | Races are forced with a pause; the lock-to-commit traces are now a criterion | 6 and 7 rewritten; 4a new |
| Part B | The answer to HR when a cancelled future approver had replaced someone; the census is a criterion | 11, 14 and 16 changed |
| Part C | The page compares **everything** the token covers, vacation days and the month's status included. A save's answer tells the page what is now stored. Empty is one thing. The token's fields are written down one by one | 17a, 17b, 17c, 17d, 20a and 22a new; 20, 21 and 22 changed |
| Part D | 15709 owns the one rule and gives it to the leaving year's settlement. What the old answer fields hold. Results per kind of row | 26 and 27 rewritten |
| Part E | The 400 names code and version | 31 and 32 changed |
| Tasks | 15704 grows from S to M. `VacationSettlementService.cs` goes to 15709 first, then 15706. 15703's tests are new files | |
| Question 1 | Two sentences changed | |
| Assumption 4, Points for the Orchestrator | Assumption 4 is now criterion 4a. Points settled by rulings 20 and 21 are gone; two new points | |

| Short name | File |
|---|---|
| PBS, APBS | `ProjectionBackfillService.cs`, `AuditProjectionBackfillService.cs` in `src/Infrastructure/StatsTid.Infrastructure/` |
| OP | `src/Infrastructure/StatsTid.Infrastructure/Outbox/OutboxPublisher.cs` |
| VSS | `src/Infrastructure/StatsTid.Infrastructure/VacationSettlementService.cs` |
| RLR, TWR | `ReportingLineRepository.cs`, `Temporal/TemporalWriteRouter.cs` in the same folder |
| SE, AE, AD, BE, VSE, RLE | `SkemaEndpoints.cs`, `ApprovalEndpoints.cs`, `AdminEndpoints.cs`, `BalanceEndpoints.cs`, `VacationSettlementEndpoints.cs`, `ReportingLineEndpoints.cs` in `src/Backend/StatsTid.Backend.Api/Endpoints/` |
| ACF | `Helpers/AgreementCodeInForceCheck.cs` in the same folder |
| US, SP | `frontend/src/hooks/useSkema.ts`, `frontend/src/pages/SkemaPage.tsx` |
| init.sql | `docker/postgres/init.sql` |

Words used throughout:

- **Event log:** the permanent list of everything that happened (table `events`).
- **Outbox:** the waiting room. A save writes its event here in the same transaction as the save. The **publisher**, a background job, copies it to the event log a moment later.
- **Read table:** a table made from events so that screens are fast. It can be rebuilt.
- **Stuck row:** an outbox row that has failed ten times. The publisher stops trying it, and what lies behind it for the same person waits too (OP:64, :192-224).
- **Dated row:** a row that is true from one day until another. The end day is the first day it no longer holds.
- **Token:** a short text the server hands out with a month. If it is the same later, the month is the same.

## What You Asked For

Five known places where something stored can be lost, contradict itself, or be shown wrongly: QUAL-274, 325, 338, 369 and 367.

## What You Actually Need

| Finding | Verdict | What it means today |
|---|---|---|
| QUAL-274 | Confirmed, wider than the row | A rebuild forgets saves the publisher has not copied. A normal restart can put an older vacation-day value back. The audit table has the same hole |
| Publisher (found in review) | Confirmed | Two publishers on one row: the second fails instead of noticing that the work is done |
| QUAL-325 | Confirmed, but "no live case known" is wrong | The database accepts two rows for one day. Approver lines can get there today |
| QUAL-338 | Confirmed | A slow, broken save can land after the page has read the month. Other hours than those shown are sent |
| QUAL-369 | Confirmed, but **rare**. It needs a later correction | HR reads 0 for a person who owes days |
| Balance views (found in review) | Confirmed, in **three** places | A leaver's *debt* in the leaving year is shown as days *left* |
| QUAL-367 | Confirmed | A made-up agreement can be stored on an organisation |

**Corrections a builder needs**

| The register says | The code shows |
|---|---|
| 274: "Populated tables are safe" | No. Vacation-day values are written with no newest-wins check (PBS:237-241), at every Backend start (`Program.cs:633`) |
| 325: "No live case known" | RLR:288 compares a new approver line only with the *open* line. The start comes from the caller unchecked (RLE:193) |
| 325: "mostly two with the same start" | `local_agreement_profiles`, `reporting_lines` and `customary_days` lack that protection |
| 369 names the leaver method | The cut to 0 is in `Partition` (VSS:2074-2075), shared with ordinary year-ends. The method only calls it (VSS:835). **Do not change `Partition`** |

## Proposed Approach

### Part A: a rebuild forgets nothing (QUAL-274)

**What happens today.** Bo registers 8 hours. The hours, the read-table row and the outbox row are stored together. The publisher has not yet copied the event. If the read tables are now emptied and rebuilt, Bo's 8 hours are gone. They still lie in the outbox, but the rebuild does not look there (PBS:176-188).

A rebuild from empty happens only by hand: the code itself prescribes it as a recovery (PBS:77). The vacation-day overwrite needs only a restart.

**The hours rebuild**

1. Read the event log in its own order, then the person's outbox rows that are not published. One snapshot for both, as today (PBS:291).
2. **Why the order is right.** It is claimed for the seven event types this rebuild reads, and nothing else. Only the Backend writes them, and it holds the person's lock from before the outbox row is written until the save is stored (SE:2793). So one person's rows come in the order they happened, and an unpublished row is later than every published one. The routes that revalue vacation days take the same lock earlier in the same file (AD:1917, :3124; `EmployeeProfileEndpoints.cs:468`; `CustomaryDayEndpoints.cs:594`; `AgreementConfigEndpoints.cs:556`; `ConfigEndpoints.cs:361`; `PositionOverrideEndpoints.cs:849`; `SettlementReversalService.cs:195`). Not followed line by line from lock to commit (unproven). That trace is criterion 4a, for all seven types.
3. A **stuck but readable** row is replayed. Only the copying failed.
4. The newest vacation-day value now comes last and wins.

**The audit rebuild** needs every row, not an order: each row stands alone and is only added. It covers all services. It must read both sources in **one stable snapshot**. Today it uses the default one (APBS:150), so a row the publisher moves between two reads could be seen in neither place. Both rebuilds get a small opening for a test to pause them between the two reads, so that the race can be forced (ruling 29).

**An unreadable row** (valid JSON of the wrong shape). The Backend starts, as today. It logs an Error naming the event, and the person and the date where they can be read. `tools/ProjectionBackfill` ends with a failure code; today it always ends with 0 (`tools/ProjectionBackfill/Program.cs:110`). Today only one kind of error is caught (PBS:439).

**The publisher's duplicate branch.** *Trace 2.* Two publishers read the same batch: nothing reserves the rows (OP:209-228). The first copies the event and commits. The second waits for the lock and then inserts the same event. The database refuses with 23505, and **that refusal cancels the whole transaction**. The code then tries to look the event up in the cancelled transaction (OP:304), which fails too. It ends in the general catch (OP:334), which adds a failed attempt to a row that is in fact published. Nothing is lost or doubled, but the log reports errors that are none.

The comment explains the branch with a crash between insert and mark (OP:292-299). That cannot happen: both are in one transaction (OP:266-323).

Fix, in the same task: insert with `ON CONFLICT (event_id) DO NOTHING`. If nothing was inserted, look the version up in the still healthy transaction and go on. A clash on the *version* still fails loudly, as today.

**Rejected:** waiting for the outbox to be empty. The publisher starts only after the rebuild, and one stuck row would keep the system down for ever.

**Named, not changed:** `SegmentManifestProjectionRebuilder.cs:33-38` also replays the event log only, with a written instruction to empty the outbox first. HR's follow-up lists read two hand-offs from the event log only (`HrFollowUpApprovalReadRepository.cs:483`, `HrFollowUpSettlementReadRepository.cs:193`). They go into the register row.

### Part B: one day, one answer (QUAL-325)

**What happens today.** Payroll asks "which agreement was Anna on, on 12 March?". The database would accept two rows that both say yes. The programs are careful, but a mistake in new code or a hand edit would not be stopped.

**Two rules per table**

- **No overlap:** an *exclusion constraint*, which refuses a row whose days overlap another row for the same key. It needs the extension `btree_gist`, which ships with PostgreSQL 16 (unproven until applied).
- **No end before start:** `effective_to >= effective_from`. Equal dates are allowed: such a row covers no days, and the system uses it to retire a row. **`customary_days` keeps its strict rule**, end *after* start (init.sql:959); it cancels with the status VOIDED instead.

**Every writer against the rule.** *Trace 3.* "Closes first" means that the old row is ended before the new one is stored, so the rule can be checked at once, statement by statement.

| Table (init.sql line), key | Same-day change | Backdating | Scheduled row | Cancelled and put back |
|---|---|---|---|---|
| `employee_profiles` :494, person | In place, `EmployeeProfileRepository.cs:1590` | Closes first, `:1484-1487`; into a gap, up to the next row (TWR:212, :220) | Closes first | Delete ends today's row at today (`:1321`) and scheduled ones on their own start (`:1341`). Put back: up to the next row (TWR:191-195) |
| `user_agreement_codes` :617, person | In place, `UserAgreementCodeRepository.cs:762` | Closes first, `:680-682`; gap, `:695` | Closes first | No removal. An empty row is reopened as above |
| `user_organisations` :673, person | In place, `UserOrganisationRepository.cs:163` | Refused before the open row's start (`:152`, AD:2081) | Not possible: a future date is refused (AD:2064) | None. The move closes first, `:193` then `:207` |
| `local_agreement_profiles` :852, organisation, agreement, version | In place, `LocalAgreementProfileRepository.cs:683` | A past date is accepted, but not before the current profile's start (refused, `:386`) | Not possible: the route refuses a future date (`ConfigEndpoints.cs:252`) | None. Closes first, `:429` |
| `wage_type_mappings` :141, time type, version, agreement, position | In place, `WageTypeMappingRepository.cs:712` | Only into uncovered days in the past, under a lock (`WageTypeMappingEndpoints.cs:717-745`) | Not possible (`:119`) | Delete ends the row today, `:526`. Put back the same day: the empty row is reopened (`:780-785`) |
| `entitlement_configs` :1800, type, agreement, version | In place, `EntitlementConfigRepository.cs:503` | Refused, `:299` | Not possible (`EntitlementConfigEndpoints.cs:185`) | Delete ends the row today, `:341`. A new one the same day after a same-day delete is refused today and stays refused |
| `role_config_overrides` :2675, category, agreement, version | In place, `RoleConfigOverrideRepository.cs:588` | Refused | Closes first | None. **No program creates this repository**; the rows come from init.sql |
| `employee_entitlement_eligibility` :3124, person, type | In place, `EmployeeEntitlementEligibilityRepository.cs:393` | Refused | Not possible: the date is always today | None. Closes first, `:420` then `:362` |
| `employee_hr_facts` :985, person, ACTIVE rows | In place, `EmployeeHrFactsRepository.cs:170` | Refused before the open row (`EmployeeHrFactsEndpoints.cs:215`) | Closes first, `:234` | Voids first, then reopens the row before (`:313-315`); replacing: voids, closes, inserts (`:414-417`) |
| `customary_days` :931, see below, ACTIVE rows | No such change | Checked in code under the organisation's lock (`CustomaryDayRepository.cs:131`) | Same check | A new row after the same check (`CustomaryDayEndpoints.cs:414-421`). Voided rows do not count |
| `reporting_lines` :2925, person, kind of line | Ends the old on its own start day, then inserts (RLR:299, :325) | **Not checked after a removal** | **Ended before its start** (RLR:434) | As a new line |

Result: ten tables pass by reading. `reporting_lines` does not, and is mended first. The four start-up seeders add a first row only when the person or key has none. `LocalAgreementProfileMigrator.cs` and the demo seed were not traced statement by statement (unproven); the census covers them.

**`customary_days` needs two rules**, because a row is either a date or a yearly month and day, and the other fields are empty. Empty never equals empty in such a rule.

- Rows with a date: organisation, agreement, date.
- Yearly rows: organisation, agreement, month, day.
- An empty agreement gets a stand-in text in both. A row for all and a row for HK on the same day are both accepted, as today.

**Which error comes first.** Each route turns today's unique-index error (23505) into its own polite answer: 409 in most, 412 for approver lines (RLR:327-340). The new rule gives another error, 23P01. The unique indexes stay, and the new rules are added after them, so the old error should come first (unproven; criterion 10). **Each route keeps its own answer.** What still slips through, and would otherwise be a 500, gets one shared 409.

**The live hole: approver lines.** HR removes Bo's approver on 20 March. HR then adds one "from 1 March". There is no open line to compare with, so both lines cover 1 to 20 March. And removing a line that starts in the future ends it before it began. Nobody is paid wrongly: screens and approval use open lines. The history is wrong.

The fix is told, not asked:

- **Ending a future line** sets the end to its own start day. This is done in `RLR.RemoveAsync`, which every closer uses: removal (RLE:393, :867), removing a manager (RLE:1677, :1704), and moving or deactivating a person (AD:2819).
- **A new line** may not start before the last closed line of the same person and kind ended. Lines that cover no days do not count. The answer is a 409 that names the date. The import (RLE:1216) reports it on its row.
- **A cancelled future approver who had replaced someone** (ruling 30). Bo's approver A is replaced by B from 1 April, so A's line ends on 1 April. HR cancels B on 20 March. A's line **keeps its end**. A new approver C from 20 March is refused, because A holds until 1 April. The 409 says that C can be chosen from 1 April and counts in the approval at once. That is true: approval looks for the open line and never at its start day (RLR:94-200).
- After a move the old line ends on the day of the action, not on the date of the move. The 409 text says so in one line.

**Tests**

- `DatedRecordTimelineParityTests.cs:120-180` stores overlaps on purpose. That can no longer happen: the overlap days go, the gap days stay.
- `role_config_overrides` has no route, so it is tested at its repository (ruling 31).
- About 130 test files insert directly into these tables. Reading found no other overlap; that is not proof (unproven). So a **census** comes first: apply the rules on a branch, run the whole suite, list what falls. It also loads `docker/postgres/99-demo-seed.sql` and runs the DemoSeed tests.

### Part C: hours sent are hours shown (QUAL-338)

**What happens today.** The cell holds 8. Bo types 7, and the connection breaks while the server is still working. Bo types 6, which is stored. The page reads the month and shows 6. Now the server finishes the first save. 7 is stored, the page shows 6, and Bo sends the month with 7.

Refusing the late save itself leaves the sprint (ruling 10). QUAL-338 stays open with this text: *a late save can still replace a newer value; since S157 the person sees it before the month can be sent.*

**What the page's send button does now.** *Trace 5.* `handleApprove` in SP:2206-2298, in this order:

1. Refuse if a clock period is half typed or a cell cannot be read.
2. Remember what is on the screen.
3. Store what waits, and wait for the answers, at most 15 seconds (`pageSaves.ts:66`).
4. Refuse if another month was chosen, if a cell is unsettled, if a save failed, or if a value changed since the press.
5. Send, by one of two routes (US:942, :984).
6. If refused, read the month again (US:883-911).

**There is no read of the whole month between 4 and 5.** That is the hole. "Send alligevel" for blank days runs the same function (SP:2300), so one change covers both.

**The change on the page**, between step 4 and step 5:

- Read the whole month with the read that exists (`readMonth`, US:1003).
- Compare it with what the page knows, as described below.
- **Different:** show the stored month, name each difference, send nothing. The person looks and presses again.
- **Not readable in time:** send nothing and say so.
- **Equal:** send, with the token of that very read.
- The new 409 gets its own sentence. Today every 409 on a send says that the month's *status* changed (US:425), which would be untrue here.

**What is compared, and with what** (ruling 23). *Trace (b).* The page holds hours and clock times on the screen, but not vacation days: its cells are built from hours alone (SP:503-523). An administrator can turn 1 vacation day into 2 under the same 7.4 hours, and the screen looks the same. The page also knows less than one would think after a save:

| The page has | Where from today | Good enough as the "before" side? |
|---|---|---|
| Hours and clock times on the screen | The last load, then the person's own typing (SP:725, :1545) | Yes |
| Vacation days per absence | The last load. After a save also a new read for the vacation cards (SP:664-684, :2120-2123) | No. The save answers only `{ saved: 3 }` (SE:3825), and the new read is not waited for |
| Status and version | The last load (`data.approval`) | Yes. A save changes neither: it only reads the period (SE:2940) |

A save can also change vacation days the person did not touch: working time stored on a day with a vacation row can revalue that row (SE:3185-3255). Only days the save touches are affected.

So the page keeps **the last known month**: each absence's hours and vacation days, and the month's status and version. It **never takes a new value in silence** (ruling 36):

1. **The first load** of a month sets all of it.
2. **A save's answer** carries the absences of the days it touched, as stored, *with vacation days* (ruling 43). The server reads them in the save's own transaction, after its last write (`AbsenceProjectionRepository.cs:187`). The page knows which cells that very save posted (ruling 45). Hours the person changed there are taken in silence. Other vacation days are **named at once**, whoever changed them, and then taken. If the hours differ from the screen, nothing is taken; the read before the send names it.
3. **A read-back** of an unsure save (SP:995) follows the same rule.
4. **A later load** of the same month replaces the whole screen. Every absence whose vacation days changed is named, also when its hours changed too (ruling 46).
5. **After a stop,** everything it named is on the screen and is the last known month, so the next press sends (ruling 47).

The line stays until the person sends, changes month or closes it. If it appears *after* the person pressed the button, that press sends nothing (ruling 39). The read for the vacation cards does **not** set the last known month.

Before the send, the new read must equal **the screen** in hours and clock times, and **the last known month** in vacation days, status and version (ruling 41). The exact tables, and a walk through the cases, are in `.claude/plans/PLAN-s157.md`, K3.

A difference that is not in a cell's hours is said in words:

- "Feriedage for 14-10-2025 er ændret fra 1 til 2."
- "Måneden er afvist." With a reason, the page shows it as after any load.
- Clock times: "Arbejdstiden for 14-10-2025 er ændret."

**Empty is one thing** (ruling 24). A cell with 0, a cleared cell and a missing cell are equal. Today the page drops a 0 both when it loads and when the person types it (SP:507, :516, :1545), so nothing is refused for ever by reading; the comparison states the rule itself and does not depend on it. Numbers are compared as the server stores them. **That is four decimals, not two**: the column is NUMERIC(8,4), and the save rounds a half away from zero (init.sql:2084; SE:4022). The hours field does not limit decimals (`frontend/src/lib/locale.ts`, the number branch), so a typed 7,12345 stays so on the screen and is stored as 7.1235. Rounding to four on both sides makes them equal at the first press. The page must round the number as written, not its binary value, or a half can go the wrong way.

No counting, and no new state in `cellRecords.ts`; the last known month lives in the page. The handling of unsure saves from S152 to S155 is not touched.

**The token.** *Trace 1.*

| Candidate | Finding |
|---|---|
| S152's version of the month (QUAL-309) | **Cannot do it alone.** It rises only when the status changes, not at a save. Its own register text says that an open month can be read in the middle of a save |
| The largest outbox id on the month's rows | Rises at every save and every removal, because a removal marks its row with its own id (`TimeEntryProjectionRepository.cs:51-58`, `WorkTimeProjectionRepository.cs:80-86`). Two weak points: the month read takes its lists on separate connections, so the id could belong to newer rows than those shown; and a rebuild that skips an unreadable row in the middle keeps the same largest id under other hours |
| **A fingerprint of the content itself (proposed)** | Calculated from the very rows that are shown. Same content, same token. Other content, other token |

**Decided: the fingerprint, together with S152's version** (ruling 20). One small function takes one model of the month and returns a hash. **No table is needed.**

**The model, field by field** (ruling 25). *Trace (a).* The month read takes three lists (SE:459, :470, :477) and then turns them into its answer. On the way it drops what the page does not show and adds figures that are worked out. The token is therefore made from the **rows before that step**, not from the answer. The send reads the same three lists through the same three methods (AE:2677, :2679, :2692).

| In the model | From the month read | From the send | Written as |
|---|---|---|---|
| Hours: date | `Date` | the same row type | yyyy-MM-dd |
| Hours: project | `TaskId`, called `projectCode` in the answer (SE:462-465) | `TaskId` | The text; none is its own mark, not "" |
| Hours: number | `Hours` | `Hours` | Four decimals, always with a point |
| Absence: date, type | `Date`, `AbsenceType` | the same | As above |
| Absence: hours | `Hours` | `Hours` | Four decimals |
| Absence: vacation days | `Feriedage`, served untouched | `Feriedage` | Four decimals; none is its own mark, not 0 |
| Clock times: date | `Date` | the same | yyyy-MM-dd |
| Clock times: periods | `Intervals`, start and end | the same | HH:mm:ss when readable (`WorkClock.TryReadInterval`), else the stored text with a mark; in stored order |
| The month | `stamp.Month` (SE:674): id, status, version | `existing` (AE:2420): id, status, version | No period: version 0 and no id |

- The lists are sorted by date, then project or type, then number. **Two rows for one cell are both kept**: an older kind of registration adds rows instead of replacing them (`HoursSource.TimePost`), and the page's cell shows only the last of them (SP:503-513).
- An hour or an absence of 0 is left out. A day without periods is left out.
- **Not in it, because the month read does not show it:** an entry's activity type and its start and end time. Draft 2 had them. The page could never name a difference in them, so they would break ruling 23. The send still judges the activity type itself, under the lock (AE:2716).
- **Not in it, because it is worked out:** credited hours, planned hours, deadlines and accepted blank days.

Two small adapters fill the model, one in the read and one in the send. Both take the same row types.

It costs no extra reading. The month read already has the three lists, through the same methods the send uses under its lock (AE:2677-2692). Because the token is made *from* the rows shown, it cannot belong to other rows. If the three lists were read around a save, the token matches no stored month, and the send is refused. That is the safe side.

| Case | Does the token change? |
|---|---|
| A new or changed value | Yes |
| A removal, of hours, absence or clock times | Yes: the row leaves the list |
| Removing an empty cell | No, and nothing changed |
| Work time | Yes: the clock periods are in it |
| A project row hidden or shown | No. Hours on a hidden row are still in the list and in the token (SP:525-529) |
| Accepted blank days | Yes, through the version. They are stored only by a send and emptied by a reopen (`ApprovalPeriodRepository.cs:1929`, `:2064`), and both raise it. The send also works them out anew under the lock |
| HR saves on behalf of the person | Yes: same route, same rows, same lock |
| Vacation days revalued by an administrator's change | Yes: they are in it |
| The month sent, rejected or reopened by somebody else | Yes, through status and version |
| The same value saved again, or 7 and back to 6 | No, and rightly: what is shown is what is stored |
| A rebuild of the read tables | The same if the content is the same; different if anything was lost |

**Limit:** the planned hours of a day, or a customary day changed by an administrator, are not in it. That is limit (a) already written on QUAL-309.

**The server's check.** Under the person's lock, right after the three lists are read and before any other judgement of the content, the send compares for **exact equality**. Otherwise 409 `month_changed_since_read`, and nothing is written. It sits in `ExecuteSendAsync`, which both routes share (AE:2367). A save that lands after the send is refused by the month's lock, as today (SE:2942).

**Without a token** the send behaves as today, in line with ruling 5. There is a real sender without one: HR sends a leaver's last month from the follow-up list, where no hours are shown (`useHrFollowUp.ts:114-118`). The person's own page always sends it.

### Part D: a leaver's debt is a debt (QUAL-369)

*D2 waits for the owner (question 1). D1 starts now (ruling 21).*

**Can days owed stand in an earlier year at all?** *Trace 4.* **Yes, but not by ordinary booking.**

- A vacation day belongs to the year its *date* falls in, from 1 September to 31 August (`EntitlementPeriodResolver.cs`, `Resolve`). Days are **not** drawn from the oldest year first. A day in October 2025 counts in 2025/26, whatever is left of 2024/25.
- A booking above the year's full amount plus carried-over days is refused (SE:2035 on, and again under the lock). So draft 1's example, "got 25, took 27", **cannot be made by booking**.
- What makes a debt is a **later correction** that lowers the amount after the days were taken. The route for the hire date checks for registrations before the new date, not the vacation used (`EmploymentDateEndpoints.cs:262-318`).

**One person followed through.** Anna is recorded as hired on 1 September 2024. From November 2024 to August 2025 she takes 25 vacation days. Then HR corrects her hire date to 1 November 2024. She has nothing registered in September and October, so the change is accepted. She leaves on 30 November 2025. The year 2024/25 is settled after 31 December 2025.

| Step | Figure | From |
|---|---|---|
| Whole months, November to August | 10 | `AccrualMath.cs:72-90` |
| Earned | 10 × 2.08 = **20.80** | `AccrualMath.cs:94-104` |
| Carried in | 0 | |
| Used | **25.00** | The year's balance |
| Planned | 0 | |
| Earned + carried in − used − planned | **−4.20** | VSS:2074 |
| After the cut | **0** | VSS:2075 |
| On HR's list | **0**; the truth is 4.20 owed | VSS:835, :889 |

Two other ways, by reading: vacation days revalued upwards after a dated change of working hours, which is deliberately not limited (`EntitlementBalanceRepository.cs:192`), and carried-over days taken back when an older settlement is reversed (unproven).

**D1. The leaving year's debt in the balance views: told, fixed now.** A leaver who owes 2 days in the leaving year has 2 stored in the field that otherwise means "days left, waiting for a decision" (VSS:699). The views never ask which it is:

- the balance summary shows 2 days remaining (BE:422);
- the year overview's tile does the same (BE:1385);
- the year overview's closed year shows 2 days about to lapse (BE:1298). *This third place was in neither review.*

After D1: remaining is −2, nothing is about to lapse, and the answer carries a new field for days owed. After a waiver it is 0 with the waived number, as today.

**What the old fields hold for a debt** (ruling 27): `forfeitDays` is 0 and `forfeitPending` is false, in both balance answers (BE:423-428, :1299-1305). The 2 days stand only in the new field. The stored row is not changed.

**The rule and its home** (ruling 26). *Trace (c).* The Backend project refers to Infrastructure and SharedKernel; Infrastructure refers to SharedKernel and never to the Backend (the two `.csproj` files). The figures the rule needs already live in SharedKernel (`Models/VacationSettlementSnapshot.cs`), beside the other vacation arithmetic (`Calendar/AccrualMath.cs`). So the rule goes into **SharedKernel, as a new file in `Calendar/`**. It is given the kind of row and the snapshot, not the database row, which belongs to Infrastructure.

15709 writes the rule for the leaving year and lets `CrystallizeTermination` (VSS:1424-1432) use it, with the same figures as today. 15706 adds only the earlier year. The rule rounds in C# and is **never repeated in SQL**: HR's list is read with SQL (`HrFollowUpSettlementReadRepository.cs:155-170`), and PostgreSQL rounds a half the other way. The list fetches the snapshot and asks the rule.

**D2. The earlier year, if the owner chooses A.** Not planned in detail. What is fixed is **the one rule** that D1 starts and D2 extends:

| Kind of row | Remainder, from the figures stored with the row |
|---|---|
| The leaving year (TERMINATION) | earned + carried in − used (VSS:1426) |
| An earlier year of a leaver (YEAR_END with the leaver mark) | earned + carried in − used − planned |
| Any other row | Not judged: no debt |

The remainder is **rounded to two decimals first, half to even; then the sign is judged**. Below zero is days owed. So −0.004 and −0.005 are no debt, and −0.006 is 0.01 owed. The stored figures never change, so the answer is the same after a waiver. The same function serves the store, HR's choices, HR's list and the three views.

D2 then stores the size of the debt, allows "waive", refuses "tabt" (recorded as lost), postponing and "feriehindring" (prevented from taking vacation), and writes "Skylder 4,20 dage" on the list. The database allows it: no rule on `vacation_settlements` ties waiving to the kind of row (init.sql:3475 on). Waiving sends the event `TerminationClaimWaived` (VSE:781 on), whose name does not fit a year-end row. Ruling 22: it is reused if the owner chooses A, with a line in ADR-033. Payroll does not read it.

### Part E: an organisation's agreement must exist (QUAL-367)

**What happens today.** An administrator can store "HKK" on an organisation (AD:130, :321). People's agreements are not affected. The organisation's settings page looks up the organisation's code **together with the organisation's own OK version** (`ConfigEndpoints.cs:99-100`), finds nothing and fails.

**Proposal**

- Check **the pair that will be stored**, code and OK version, against today, whenever either is sent and differs from what is stored. ACF today works the version out from the date (ACF:45), so it gets a variant that takes the version.
- On creation the pair is always checked, defaults included. AC with OK24, the default, passes.
- On a change, take the row's lock first (`OrganizationRepository.LockActiveByIdAsync`, already used by the delete). Fields left out keep what the locked row holds. Today they are filled from an earlier read (AD:335, :368-370), so a rename can silently undo another person's change of agreement.
- Blank is refused, also when blank is stored. A blank code on *creation* still means AC, as now.
- 400 `agreement_code_not_in_force`. The Danish text people's codes have names only the code (ACF:68). For an organisation it names **code and OK version**, because the version can be what is wrong.

By reading, nothing seeded breaks: seeded organisations use AC and HK (init.sql:1124-1131), demo ones AC, HK or PROSA, and all three are published for OK24 and OK26. The page never sends a code when it creates an organisation.

## Do all parts fit one sprint?

Yes, now that half 2 is gone: one L, three M and four S, plus D2 if the owner answers in time. **If something must go,** `customary_days` leaves Part B; it has a check in code already. Nothing else.

## Tasks and order

| Task | What | Role | Size | After |
|---|---|---|---|---|
| 15701 | Part B. First commit: `btree_gist`. Then the census. Second commit: the rules together with the test repairs | data-model, test-qa | L | The second commit after 15703 and 15708 |
| 15702 | Part A: both rebuilds, the tool's failure code, the publisher's duplicate branch, the lock-to-commit traces | backend-infrastructure | M | – |
| 15703 | Approver lines | backend-infrastructure | S | – |
| 15704 | Part C server: the model and fingerprint, the month read, the stored absences in the save's answer, the check in the send | backend-infrastructure | M | – |
| 15705 | Part C page | ux | M | 15704 |
| 15706 | D2, the earlier year | backend-infrastructure, ux | M | The owner's answer, and 15709 merged |
| 15707 | Part E | backend-infrastructure | S | – |
| 15708 | One shared 409 for 23P01. None exists today; `ConfigLookupRefusalMiddleware` (`Program.cs:672`) is the pattern | backend-infrastructure | S | – |
| 15709 | D1: the one rule, its use in the leaving year's settlement, and the three balance views | backend-infrastructure, ux | S | – |

The first commit of 15701 holds no table, because the token needs none. Nobody waits for it.

**File ownership: no file has two owners at the same time**

| Files | Who |
|---|---|
| init.sql, `DatedRecordTimelineParityTests.cs`, and every test the census fells except those named below | 15701 |
| PBS, APBS, OP, `tools/ProjectionBackfill/`, and their tests in `tests/StatsTid.Tests.Regression/Outbox/` and `PhaseE/` | 15702 |
| RLE, RLR, reporting-line tests | 15703. The move and the deactivation need no change in AD, only tests, in **new files** |
| SE, AE, `Contracts/SkemaResponses.cs`, the fingerprint in a new file, new server tests | 15704 |
| US, SP, `skemaPageServer.tsx`, their tests | 15705 |
| BE, `BalanceResponses.cs`, balance tests, the rule in a new file in SharedKernel `Calendar/`, the balance page if the new field is shown | 15709 |
| VSS, `TerminationCrystallizationTests.cs` | 15709 first; 15706 after its merge |
| VSE, HR's follow-up list (read, endpoint, contract, `FollowUpLists.tsx`), settlement tests | 15706 |
| AD, ACF, `OrganizationRepository.cs`, organisation tests | 15707 |
| A new middleware file and its test | 15708 |
| `Program.cs`, `openapi.json`, `api-types.ts`, `docs/generated/db-schema.md`, ADR notes, registers | The Orchestrator, at merge |

**Not in this sprint:** refusing a late save; QUAL-326 to 329; role administration; hourly-paid staff; re-hire periods; buttons for HR's settlement choices; deduction from pay; the year-end debt of people still employed. TASK-15610 joins only if the owner answers before the plan (ruling 2).

## Open Questions

*One, for the owner, after the question already open (rulings 9 and 19).*

### Question 1: what can HR do with vacation days owed from an earlier year?

**Example.** Anna took 25 vacation days in 2024/25. Later HR corrects her hire date, and it turns out that she had earned only 20.80. She leaves in November 2025. The year she left in is right on HR's list. The earlier year says 0, but she owes 4.20 days. This is rare: the system refuses to book too many days, so it takes a later correction.

**What you should know first**

- **For everybody still employed, the debt ends with the year today.** If Anna had stayed, the year would have been closed at 0, and nobody would have been told. Option A therefore treats a leaver more strictly than a colleague who stays. That difference would be your choice, not a consequence of something already decided.
- **Setting the debt off against days left in the leaving year is not offered yet.** Anna may have 6 days left there, which are paid out. Offsetting across years is not researched or designed, and that comes first.
- **HR is not told at the correction itself.** When HR changes Anna's hire date, nothing says that she is now 4.20 days over. It shows only when the year is settled.

| Option | What HR gets | For and against |
|---|---|---|
| **A. As for the year she left in (recommended)** | "Skylder 4,20 dage". HR can waive the debt, or let the row wait until deduction exists | A person decides, and it is recorded. It is a **new rule**: waiving exists only for the leaving year today |
| B. Show it, no choice yet | "Skylder 4,20 dage", and the row stays open | Nobody waives by mistake. Rows pile up that cannot be closed |
| C. The debt ends with the year | The row says that 4.20 days too many were taken, and closes | Same treatment as for those who stay. The state gives up the days without anybody deciding it |

**Recommendation: A.** It shows the truth and leaves the decision with a person.

## Assumptions

1. No real data. Databases are seeded again; nothing is migrated (ruling 4).
2. `btree_gist` is available on the owner's other machine and in CI (unproven).
3. An outbox row is kept after publishing. If a clean-up is ever built, Part A must be read again.

## Acceptance Criteria

*Each names the wrong outcome it would catch. All are new tests unless said.*

**Part A**

1. An unpublished registration of 8 hours: after emptying and rebuilding, the month shows 8. A published registration with an unpublished removal: the cell is empty. *Catches: lost hours, and deleted hours coming back.*
2. The same with a stuck row, and a later row behind it. Both are there. *Catches: a stuck person losing everything since.*
3. Tables not emptied, an older published vacation-day value and a newer unpublished one: after a start the newer stands. *Catches: a restart changing vacation used.*
4. The publisher catches up, and a second rebuild changes no row. *Catches: hours counted twice.*

4a. The task report traces, for each of the seven event types and every place that writes one, the person's lock from where it is taken, past the outbox row, to the commit, with file and line. This includes every route that revalues vacation days. One that lets go early, or takes no lock, stops the task and is reported. *Catches: an order that was only assumed; and a revaluation slipping in between the send's comparison and its commit.*

5. A removal whose content is valid JSON of the wrong shape: the Backend starts, an Error names the event, the count of unreadable rows is 1, the test states the hours the cell then shows, and the tool ends with a failure code. *Catches: a rebuild that calls itself complete.*
6. Audit: rows from the Backend and the payroll service, unpublished, are there after a rebuild. Then the race, **forced, in both rebuilds**: the rebuild is paused between its two reads, the publisher copies one row and commits, and the rebuild goes on. The row is there exactly once. In the audit rebuild also a competing insert of the same row: no error, one row. *Catches: holes in the audit trail and lost hours, which a lucky run would hide.*
7. The event is already in the event log while its outbox row is still unpublished. **One** publisher runs: one event, the row marked published, no failed attempt counted, no error logged. *Catches: false failures. Two publishers that happen to miss each other would be green today.*

**Part B**

8. Per table: an overlap is refused; a row starting the day the other ends is accepted; an end before the start is refused (for `customary_days` already today). A row covering no days is accepted, on a start day no other row has, because today's unique indexes still apply. For `customary_days` it is refused. *Catches: a missing rule, and one that refuses ordinary changes.*
9. `customary_days`, for a date **and** for a yearly day: two rows without an agreement are refused; one with and one without are both accepted; a voided row blocks nothing. *Catches: a rule that guards half the table.*
10. Per table and per unique index, those on open rows included: one row that breaks both the old index and the new rule gives **23505**. Then one race on a *first* create through a real route, which gives that route's own answer of today, 409 or 412. *Catches: polite answers turned into 500.*
11. Every filled cell of the writer table above, once: through the real route where a program uses one, and at the repository for `role_config_overrides`, which no program uses. The task report also gives the census of writers: every place that writes one of the eleven tables, `LocalAgreementProfileMigrator.cs` and the demo seed included, with file and line and whether it closes first. *Catches: a writer the reading got wrong.*
12. init.sql applied twice gives no error and the same rules. The demo seed loads. *Catches: a database that does not start.*
13. An approver removed on 20 March, then a new one from 1 March: 409 naming 20 March, nothing stored. From 20 March: accepted. The import reports it on its row. *Catches: two approvers for one day.*
14. A line from 1 April is cancelled on 20 March, and another is assigned from 20 March: both succeed. **When the cancelled line had replaced an approver:** the old line still ends on 1 April; a new one from 20 March gets a 409 that names 1 April and says that the new approver can be chosen from that day and counts in the approval at once; from 1 April it is accepted, and that approver can approve the same day, 20 March. *Catches: a cancelled line that blocks today, and a refusal that reads like an error.*
15. A person with a future line is moved to another organisation; another is deactivated; a manager with a future line is removed. All succeed, and the line covers no days. *Catches: a 500 in three other places.*
16. The task report lists what the test census felled, and for each whether the test or the product was wrong. *Catches: a real error "repaired" in a test.*

**Part C**

17. The register's case: 8 stored; 7 typed and lost; 6 typed and stored; the lost 7 lands before the press. The page shows 7, names the cell and sends nothing. A second press sends. The same on a vacation cell: the second press sends, and shows no new line about vacation days. *Catches: hours sent that nobody saw.*

17a. An absence of 7.4 hours is 1 vacation day. An administrator's change makes it 2, and the hours stay. The press sends nothing and says "Feriedage for 14-10-2025 er ændret fra 1 til 2". The next press sends. The same when the vacation cards were read again in between. *Catches: a change the cells do not show.*
17b. While the page is open, HR sends the month and the leader rejects it. The press sends nothing and says "Måneden er afvist". The next press sends. One test also for clock times changed by HR. *Catches: a rejected month sent again without the reason being seen.*
17c. The person stores a vacation day, or working time on a day with a vacation row, and presses at once, before the vacation cards are read again. A new vacation day: sent at the first press. Working time that changed the row's vacation days: the line is shown, that press stops, the next one sends. The save's answer holds the absences of the touched days as stored, and no other days. *Catches: a page that takes its own save for somebody else's change.*
17d. An administrator changes 1 vacation day to 2. The person stores working time on that same day and then sends. "Feriedage for 14-10-2025 er ændret fra 1 til 2" is on the page before anything is sent. The same when the answer to the save was lost, and when the month was loaded again in between. And: 7.4 hours and 1 day become 8 and 2 elsewhere, the month is loaded, working time is saved, and the month is sent; "fra 1 til 2" was there before. *Catches: the person's own save carrying somebody else's change past them.*

18. The same, but the 7 lands after the page's read and before the send: 409, nothing sent, and the page shows 7. *Catches: a check only on the page.*
19. Saves answered in reverse: the page typed 7 and then 6, the server stored 6 and then 7, and both answers arrived. The month is not sent with 7 under a page showing 6. *Catches: trusting the answers instead of the read.*
20. Three cells saved at once, then send: succeeds at the first press. The same with 7,12345 typed. *Catches: a page refused for its own saves, or for decimals the server does not keep.*

20a. A cell cleared by typing 0, another by deleting its text, then send without loading the page again: succeeds at the first press. *Catches: 0 and nothing treated as different, so that the month can never be sent.*

21. The token changes for each "Yes" and stays for each "No" in the token table above, one test per row. And one per field of the model, vacation days, status and version included. *Catches: a change the token does not see.*
22. Read, empty and rebuild with the same content, send: accepted. Rebuild with one row lost: refused. *Catches: a rebuild that switches the check off.*

22a. **A real month read, then each real send route with its token, on an unchanged month: accepted.** The month has several entries on one day, an entry without a project, absences with and without vacation days, and several clock periods. On the function itself: 7.4 and 7.4000 give one token, "08:00" and "08:00:00" give one token, and an unreadable period gives a stable one. Two rows in one cell cannot be stored today; if a read shows them all the same, the page sends nothing and names the cell (ruling 48). *Catches: a read and a send that never agree, hidden by shared test data.*

23. Blank days: the dialog, "Send alligevel", sent with a fresh token. A value stored while the dialog was open: not sent. *Catches: the second way in.*
24. Both send routes. A send without a token works as today, HR's list included. *Catches: HR locked out of a leaver's month.*
25. The existing tests of the page's unsure saves are green unchanged. *Catches: S152 to S155 broken.*

**Part D**

26. D1, a debt. Earned 10, carried in 1, used 13, planned 3, left on 30 November 2025. **Two dates:** in December 2025 the year overview's tile says −2; in September 2026 the closed year says that nothing is about to lapse. The days owed say 2 in all, `forfeitDays` is 0 and `forfeitPending` false. After a waiver: 0, with 2 waived. The balance summary cannot be opened for a deactivated person; its rule is a guard, tested on a state made by hand (ruling 49). *Catches: a debt shown as vacation left, in any of these places; and planned days wrongly counted in the leaving year.*
27. D1, no debt: what is true today stays true, per kind of row, with carried-over and planned days that are not zero:

| Kind of row | Example | Shown | Read in |
|---|---|---|---|
| The leaving year, days left over | Earned 10, carried in 2, used 5, planned 3 | SETTLED, and **0** | The year overview's tile |
| An earlier year of a leaver, waiting for a decision | Earned 20, carried in 2, used 15, planned 3 | **4**, still waiting | The year overview, the closed year |
| A year not settled | Earned 10, carried in 2, used 5, planned 3 | **4** | The tile and the summary, for a person still employed |

Rounding, on the rule itself: −0.004 and −0.005 are no debt; −0.006 is 0.01 owed. At −0.004 the settlement is SETTLED, not PENDING_REVIEW. The existing `TerminationCrystallizationTests.cs` is green unchanged. *Catches: a leaver's settled year "repaired" into days left; a sign judged before rounding in the function itself. That every reader uses the function is criterion 28.*
28. D2, if A: a remainder of −0.005 is no debt in HR's list and in the balance answers (ruling 37). Anna above: the row and the list say 4.20 owed, the balance views agree, waiving closes it, and "tabt", postponing and "feriehindring" are refused. *Catches: a debt recorded as lost vacation.*
29. The ordinary year-end gives the same figures as before; its tests are green unchanged. *Catches: a change in `Partition`.*

**Part E**

30. Create with "HKK": 400, nothing stored, no event. With "HK", and with no code: created. *Catches: the check missing, or stopping the ordinary dialog.*
31. A code published only for OK26, with the version left out (OK24): 400. An organisation with that code and OK26, changed to OK24 alone: 400. The text names both code and version. *Catches: the wrong pair checked.*
32. Forced: a second connection changes the agreement and holds its transaction. The rename is sent and waits. The first commits. Both changes stand. *Catches: a rename that undoes an agreement.*
33. Rename an organisation whose stored code is no longer in force: succeeds. Blank sent over blank: 400. *Catches: an organisation that cannot be renamed.*

## Risks & Conflicts

| Risk | What we do |
|---|---|
| The census fells many tests, and Docker does not work on this machine | Census on a branch before the second commit, so nobody builds on a red base |
| The new database error comes before the old one | Criterion 10, per table |
| The page compares differently from how it loads, and refuses a good month | The same rules for empty and for decimals on both sides; criteria 17c, 20 and 20a |
| Two numbers with different trailing zeros give two tokens | One fixed form per field; criterion 22a |
| A send now waits for one more read | One read at the press. The page is locked meanwhile, as during a send today |
| Payroll also writes to `employee-…` streams | No effect on the seven types. Registered (ruling 7) |

## Points for the Orchestrator

1. **Ruling 24 says two decimals; the server stores four** (init.sql:2084, :2136, :2143). Drafted as four, which is the ruling's own aim, "as the server stores them". With two, a change from 7.375 to 7.38 would be called equal and sent unseen.
2. **The save's answer grows** with the stored absences of the touched days (rulings 23 and 43). Today it is only a count. This is why 15704 is M. The page's fake server in the tests must answer the same.
3. **ADR notes:** ADR-018 D4 (the duplicate explanation) and D13 (both sources, and why the order holds for seven types only); ADR-033 if A is chosen, with the reuse of `TerminationClaimWaived` (ruling 22); one on overlap rules in the database.

## Readiness

Parts A, B, C, D1 and E are ready to plan. D2 waits for question 1. Whether Part B is more than L is known only after the census.

## Revision history

- **Draft 1, 2026-12-24.** First draft.
- **Draft 2, 2026-12-24.** After review cycle 1 (both lenses BLOCKED) and rulings 10 to 19.

| Finding | Where it landed |
|---|---|
| Codex 1, 3; Fable "hole rule" | Part C rewritten: read, compare, exact token. Criteria 17 to 22 |
| Codex 2; Fable "half 2" | Half 2 removed, with its table, tasks and criteria |
| Codex 4; Fable "audit snapshot" | Part A, the audit rebuild. Criterion 6 |
| Codex 5 | Traced and confirmed. Fix in 15702. Criterion 7 |
| Codex 6; Fable note on order | The order is claimed for seven types only; the reason is the lock |
| Codex 7 | Met as ruling 13 (c) says, not as proposed: the Backend starts. Error, failure code, criterion 5 |
| Codex 8; Fable "repository" | Fix in `RemoveAsync`; rows without days ignored. Criteria 13 to 15 |
| Codex 9; Fable "customary days" | Strict rule kept, two rules. Criteria 8 and 9 |
| Codex 10; Fable "criterion 9" | Writer table; each route's own answer. Criteria 10 and 11 |
| Codex 11; Fable BLOCKER; Fable note on rounding | One rule, rounded first. D1. Criteria 26 to 28. A third place found |
| Codex 12, 13; Fable "wrong pair" | Part E rewritten. Criteria 30 to 33 |
| Codex 14 | Settled questions removed; the question rewritten |
| Fable "schema first" | Two commits, the second after the census and 15703 |
| Fable "owner's question" | Both facts added |
| Fable notes: other event-log readers; wrong-shaped JSON; the outbox id; demo seed; trace of one person; the event's name; the line's end after a move | Part A; criterion 5; token table (weighed, not chosen); census; Part D; D2; Part B |

No finding was left out. One was not followed as proposed (Codex 7), because the ruling decides otherwise.
- **Draft 3, 2026-12-24.** After review cycle 2 (Codex BLOCKED, Fable APPROVED-WITH-WARNINGS) and rulings 20 to 32.

| Finding, cycle 2 | Where it landed |
|---|---|
| Codex 1, BLOCKER; Fable note on status | Part C, "What is compared". Criteria 17a to 17c |
| Codex 2 | "Empty is one thing". By reading it does not happen today (SP:1545). Criterion 20a |
| Codex 3 | The model, field by field. Criterion 22a. Activity type and an entry's own times left the token |
| Codex 4; Fable note on the rule's place | Part D: SharedKernel; 15709 takes `CrystallizeTermination`. Task table and file table |
| Codex 5 | Criterion 27, per kind of row |
| Codex 6; Fable "three criteria" | A forced race in criteria 6, 7 and 32 |
| Codex 7 | Criteria 4a and 11; assumption 4 removed |
| Codex 8; Fable note on the owner's question | Question 1 |
| Fable "cancelled future approver" | Part B; criterion 14 |
| Fable note on rounding in SQL | Part D; criterion 27 with −0.005; criterion 28 for the readers |
| Fable note on the old answer fields | Part D; criterion 26 |
| Fable note on two dates | Criterion 26 |
| Fable note on `role_config_overrides` | Part B, tests; criterion 11 |
| Fable note on the 400 text | Part E; criterion 31 |
| Fable note on decimals | Confirmed: the field does not limit them. Four decimals on both sides; criterion 20 |
| Fable note on 15703's tests | File table |

No finding was left out or disputed. One fact in ruling 24 was corrected (point 1 for the Orchestrator).
- **Draft 3, corrected in place, 2026-12-24.** After review cycle 3 (Codex BLOCKED with one blocker) and rulings 36 to 38. The blocker, a save's answer moving the last known month in silence: Part C, "What is compared"; criteria 17c and 17d. It replaces the extra stop of ruling 35. The note on rounding: criteria 27 and 28.
- **Draft 3, corrected in place again, 2026-12-24.** After the plan's review, cycle 1, and rulings 39 to 56. Part C, "What is compared"; criteria 6, 8, 10, 17, 17b, 17c, 17d, 22a, 26 and 27.

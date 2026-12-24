# PLAN: Sprint 157, what is stored stays right

*Draft 2, 2026-12-24, by the `planner` (Opus 5.6). It carries out `.claude/plans/s157/refinement/REFINEMENT-s157-r3.md` ("REF") with rulings 1 to 56 in `.claude/plans/s157/rulings/orchestrator.md`. Rulings win over REF. Criterion numbers are REF's. Nothing was built or run for this plan; "(unproven)" marks what only a run can settle.*

| | |
|---|---|
| **Status** | Draft 2, for Step 0b cycle 2. The census may run during the review (ruling 44): a trial, never merged. The sprint log records this, and that this file is what was reviewed |
| **Base commit** | `324a81c5`, S156's close. Also the Step 7a base. Work continues on `s157-w0` (`695a7d8d` or later; no code differs) |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafts: `planner`. Review and rulings on Fable 5.2, the floor. `backend-infrastructure` on Opus; `ux`, `test-qa`, `constraint-validator` on Sonnet. External lens: Codex |
| **Owner's answers awaited** | S156's Question 1 (the month that is not over): only 15610. REF's question 1 (days owed from an earlier year): only 15706. One at a time |
| **Size** | 8 code tasks and 8 test tasks, plus the two that wait. No new table, column, route or event. 22 new database rules. Three answers change: the month read, the save, the balance |
| **CI** | The census, CI-1, CI-2, CI-3 on K, the close push |

## Plain-language summary

After S157, five things hold that do not hold today:

- **Rebuilding loses nothing.** Skema's lists can be rebuilt without losing hours that were saved a moment ago.
- **One day has one answer.** The database itself refuses two rows that both claim to be in force on the same day.
- **What is sent is what was seen.** The page reads the month again at the press. If anything has changed, it says what, and sends nothing.
- **A debt is a debt.** A leaver who used too much vacation is shown as owing days, not as having days left.
- **An organisation's agreement exists.** A misspelt agreement code is refused.

**The order.** The database rules can break other tests, so the sprint starts by adding them on a throwaway branch and counting what falls (the census). The other parts barely touch each other and are built meanwhile. The rules go in for real near the end, once the two tasks they depend on are merged.

## Rules for the build

1. Each task in its own worktree from `s157-w0`. **The brief names the sha. It must hold the merges under "Must hold" in the ledger, and the agent checks that first.** At most six agents at a time. Builds share one lock.
2. No file has two owners at the same time.
3. **Tests first.** Each server `-T` makes two commits: RED and GUARD first, which is what CI-1 takes; GATE second, in files of its own. A `-T` task is written from REF and "Contracts" by an agent that has not seen the code change. The implementer continues on that branch, and the pair merges as one. 15708 is small and writes its own.
4. An implementer never changes an expected value, only constructors and test-host wiring. In 15701 too: `test-qa` rewrites the values (15701-T2, ruling 51).
5. A code task may start when its `-T` is committed. It merges after CI-1 is read; page-only pairs may merge when their red run is recorded locally.
6. A contract changes only by ruling.

## Contracts

JSON is camelCase. **R/** = `tests/StatsTid.Tests.Regression/`, **U/** = `tests/StatsTid.Tests.Unit/`, **B/** = `src/Backend/StatsTid.Backend.Api/`, **E/** = `B/Endpoints/`, **I/** = `src/Infrastructure/StatsTid.Infrastructure/`, **SK/** = `src/SharedKernel/StatsTid.SharedKernel/`, **F/** = `frontend/src/`.

### K1. The token (15704)

The token is a fingerprint of the month's content. Equal content gives an equal token, whatever happened in between. It is made by one function in the new file `B/Services/MonthToken.cs`:

```csharp
public sealed record MonthContent /* lists already normalised; public because Backend.Api gives the test projects no access to internals */
{
    public static MonthContent From(
        IReadOnlyList<TimeEntryProjectionRow> entries, IReadOnlyList<AbsenceProjectionRow> absences,
        IReadOnlyList<WorkTimeProjectionRow> workTime, ApprovalPeriod? period);
    public string Token();   // SHA-256 of the text below, UTF-8, 64 lower-case hex characters
}
```

The text is these lines, each ended by `\n`, in this order. Within a section the lines are sorted ordinally and duplicates are kept.

| Line | Fields | Form |
|---|---|---|
| `v1` | – | Fixed |
| `P\|{id}\|{status}\|{version}` | The month's period | Id as `D`; no period: `P\|-\|-\|0` |
| `E\|{date}\|{project}\|{hours}` | One per entry row | No project: `-`. Else `=` and `Uri.EscapeDataString(taskId)` |
| `A\|{date}\|={type}\|{hours}\|{days}` | One per absence row | The type escaped the same way. No vacation days: `-` |
| `W\|{date}\|{from}-{to};{from}-{to}` | One per day with periods | `HH:mm:ss`, in stored order. A period `WorkClock.TryReadInterval` cannot read: `?`, the escaped start, `~`, the escaped end; a `~` inside a value is `%7E` (ruling 82) |

Dates `yyyy-MM-dd`. Numbers rounded to four decimals, away from zero, written `0.0000`, invariant. Rows with 0 hours and days without periods are left out. **One row per cell.** The database allows one current row per cell (`docker/postgres/init.sql:3438`, `:3442`), and nothing writes the old additive rows any more. K3 says what the page does if there are two all the same. Not in the token: an entry's activity type and its start and end time (ruling 34).

**Two adapters, one function.** The month read passes the rows it answers with (`E/SkemaEndpoints.cs:459`, `:470`, `:477`) and `stamp.Month` (`:674`): the very rows shown. They are read on separate connections, so a save in the middle can give a mixed month; its token then does not match, and the send answers 409. The send passes the rows it reads under the person's lock (`E/ApprovalEndpoints.cs:2677`, `:2679`, `:2692`) and `existing` (`:2420`).

**Where it travels**

- **The month read:** new top-level member `monthToken`, string, never null.
- **Both sends:** optional `monthToken` in `SendPeriodRequest` (`:2955`) and `EmployeeApproveRequest` (`:2967`). Absent or null: no check, as today. An empty or made-up text is a token that does not match.
- **The check** is in `ExecuteSendAsync` (`:2367`), directly after the three lists are read: after access and the existing status and version checks, before any judgement of the content and before any write.

409, nothing written, no event:

```json
{ "error": "month_changed_since_read",
  "message": "Måneden er ændret, siden den blev læst. Se timerne igennem, og send den igen." }
```

### K2. The save's new answer (15704)

```csharp
public sealed record SkemaSaveResponse(int Saved, IReadOnlyList<SkemaSavedDay> Days);
public sealed record SkemaSavedDay(DateOnly Date, IReadOnlyList<SkemaSavedAbsence> Absences);
public sealed record SkemaSavedAbsence(DateOnly Date, string AbsenceType, decimal Hours, decimal? Feriedage);
```

- Absences only: the page uses nothing else (ruling 43).
- `days`: the days this save changed (`touchedDates`, `E/SkemaEndpoints.cs:3209-3215`), ascending, each once. A day without absences is there with an empty list. A clear of nothing touches nothing. Nothing touched: `[]`.
- Read in the save's own transaction, after its last write and before the commit.

### K3. The page (15705)

**Later rulings win here.** Rulings 105 to 107 replace the stop texts, step 3 of "The press" and the sentence on the blank-days answer. The last known month lives in `frontend/src/lib/monthSeen.ts`.

**What the page remembers.** The *last known month*: for each absence (date and type) its hours and vacation days, and the month's status and version. It lives in `SkemaPage.tsx`; `cellRecords.ts` is not changed. The first load of a month sets it in silence. After that it changes only by Table A, by Table B or after a stop. The read for the vacation cards (`setRoundAbsences`) never changes it.

**"To name"** is to show the line "Feriedage for … er ændret fra … til …". It stays until the month is sent, the person changes month, or closes it. One line per date and type: "fra" is the first value named, "til" the newest; back to the first value, the line goes. No value and 0 are equal, and so are a missing row and 0 days.

**Table A: a save's answer.** The page keeps the list of cells *that very save* posted or cleared, with the hours it posted. For each absence in the answer's days, or known on those days, the first row that fits:

| The stored row | The page |
|---|---|
| 1. Its hours are not those on the screen (a missing row counts as 0) | Takes nothing. The press will name it |
| 2. The cell is in this save's list, and the hours posted are not the hours last known | The person's own change: takes the row whole, in silence |
| 3. Its vacation days are not those last known | **Names it**, then takes the row whole. Also for a cell in the list whose hours stayed the same: then the days are news |
| 4. Anything else | Takes the row whole, in silence |

- **An answer is not used at all** if the save was sent before the latest load of the month, or if the answer to a later save has already been taken in for that day. Skipping is always safe: the press compares with a new read.
- **The read-back of an unsure save** is Table A with that save's list, on that save's days. First its own cells get the stored hours on the screen, as today (`readBack`, `F/pages/SkemaPage.tsx:995`). If the stored hours are not the ones that save posted, the cell counts as not in the list.

**Table B: a later load of the month already held** (a change of preferences, a refused send, reopening). The screen is replaced as a whole.

| The stored row | The page |
|---|---|
| Its vacation days are not those last known, **whatever its hours are** | **Names it** |
| Anything else | No line |
| *Then, for all rows* | Screen and last known month take the whole stored month, status and version too |

**The press,** for the ordinary button and for "Send alligevel". The send waits for the page's saves as today. Then, between `F/pages/SkemaPage.tsx:2269` and `:2271`:

1. Read the month (`readMonth`). Not readable in time: stop.
2. Compare hours and clock times with **the screen**, and vacation days, status and version with **the last known month**. Two rows in one cell always count as a difference.
3. **Any difference, or a line that appeared or changed after the press began: stop.** One stop names everything found, so that no second stop is needed for the same news.
4. No difference and no new line: send, with that read's `monthToken` and its period id.

**After a stop,** the month just read becomes the page's month by Table B. Everything named is now both on the screen and last known, so the next press compares equal unless something new has happened. Vacation days are told in their lines; the stop's own text names cells, clock times and status, and says "feriedage (se linjerne)" when there are such lines.

**Two rows in one cell** (ruling 48): the page sends nothing and names the cell, at every press, because it can show only one of them. The database forbids it, so this is only a safeguard.

**The 409** `month_changed_since_read` is a plain refusal, never "uvist". The load that follows is handled as a stop: the screen before it is compared with the month loaded, and the differences are named with the 409's text. **The answer about blank days** also loads the month. If that load names anything, the dialog does not open; the lines are shown instead.

**Equal means:** a missing cell, an empty one and 0 are the same. Numbers are rounded to four decimals, half away from zero, on the number *as written*, not on its binary value. Clock times: `workTimeDayEquals`.

**Walked through by hand.** Start: 7.4 hours of vacation, 1 day, unless said. "K" is the last known month, written hours/days.

| What happens | Outcome | Presses |
|---|---|---|
| Somebody else makes 1 day 2. The person saves working time that day | A3 names "1 til 2", K 7.4/2. The press finds no difference. If the save was part of the press, the line is new and stops it | 1, or 2 |
| Somebody else makes it 8 hours, 2 days. A load. The person saves working time | B names "1 til 2"; screen 8, K 8/2. The save's answer is A4. Sent, and the line was there before the press | 1 |
| The person changes the absence to 3.7 hours | A2: K 3.7/0.5 in silence, because the days follow from the person's own hours | 1 |
| A lost save of 7 on a **project** cell. Read back as 8, then the 7 lands | The read has 7, the screen 8: stop, the cell is named, the screen shows 7. The next read is equal | 2 |
| A lost save of 3.7 on a **vacation** cell. Read back as 7.4/1, then the 3.7 lands | Stop: the cell is named, B names "1 til 0,5", K 3.7/0.5. The next read is equal, with no new line | 2 |
| Two saves of the vacation cell, 7 then 6; stored 6 then 7; answered in reverse | The answer 6 is A2. The answer 7 belongs to an earlier save and is skipped. The read has 7, the screen 6: stop, named, K takes 7. The next is equal. On a project cell the same without days | 2 |
| The same two saves, stored 7 then 6 | The answer 6 is A2, the answer 7 is skipped. The read has 6 | 1 |
| Working time saved twice; somebody else makes 1 day 2 in between; the second answer comes first | The second is A3 and names "1 til 2". The first, still with 1 day, is skipped | 1, or 2 |
| The month is sent and rejected meanwhile | The status differs: stop, "Måneden er afvist", K takes status and version. The next press sends the rejected month again | 2 |
| Working time saved, the answer lost, and somebody else made 1 day 2 | The read-back is A3 and names "1 til 2". Before the press: sent at once. During it: stop | 1, or 2 |
| The answer to the own 3.7 arrives after a load that did not have it yet | Skipped. The read has 3.7, the screen 7.4: stop, named, K 3.7/0.5 | 2 |
| Own 3.7 stored, then 5 typed and refused, so the screen goes back to 3.7. The answer 3.7 came while 5 was on the screen | A1 took nothing. The read has 3.7/0.5 against K 7.4/1: stop, "1 til 0,5". An extra stop, and true | 2 |
| The same, then somebody else makes it 2 days, and the person saves working time | The hours are the screen's, but the cell is not in this save's list: A3 names "1 til 2", K 3.7/2 | 1, or 2 |

No row sends content that was neither typed here, nor on the screen, nor named. None needs a third press, unless something new happens between the presses.

**Danish sentences.** Numbers with a comma, at most four decimals, no trailing zeros.

| Case | Text |
|---|---|
| Vacation days | "Feriedage for 14-10-2025 er ændret fra 1 til 2" |
| Another type with a quota | "Omsorgsdag for 14-10-2025 er ændret fra 1 til 2 dage", with the row's own label |
| Clock times | "Arbejdstiden for 14-10-2025 er ændret" |
| Hours | The cell's name as today (`cellName`) |
| Status | "Måneden er afvist" · "Måneden er allerede sendt" · "Måneden er godkendt" · "Måneden er genåbnet" |
| Same status, new version | "Måneden er ændret imens" |
| Two rows in one cell | "Der er gemt mere end én registrering i {cell}" |
| Vacation days, in the stop's text | "feriedage (se linjerne)" |
| The stop | "Måneden blev ikke sendt til godkendelse: {differences}. Se efter, og tryk »Godkend måned« igen." |
| Not readable | "Måneden blev ikke sendt til godkendelse: måneden kunne ikke læses igen. Prøv igen." |
| The 409 | "Måneden blev ikke sendt, fordi der er ændret i den, siden siden læste den. Se timerne igennem, og tryk »Godkend måned« igen." |

### K4. The rebuilds (15702)

**Hours** (`I/ProjectionBackfillService.cs`). One RepeatableRead transaction, as today. Read 1: the event log, as today. Read 2: `outbox_events` where `published_at IS NULL`, the seven types, not already in the event log by `event_id`, in `outbox_id` order. Read 2 is replayed after read 1. Stuck rows are included.

**Audit** (`I/AuditProjectionBackfillService.cs`). The same two reads in one RepeatableRead transaction, for every type that has a mapper and from every service. **The inserts run in an ordinary transaction afterwards.** `ON CONFLICT DO NOTHING` inside the snapshot fails with 40001 if another host inserted the row meanwhile.

**An unreadable row** cannot be deserialised, or lacks what the replay needs. It is skipped, and one Error line names the event id, and the person and date where they can be read. The Backend starts.

- `ProjectionBackfillResult` and `AuditProjectionBackfillResult` get `FromOutbox`; the first also `Unreadable`. Both last, default 0.
- The tool prints them. **Exit code 4** when any row could not be read in either target (0, 2 and 3 are taken). Both targets run first.
- For the tests: a public `Func<CancellationToken, Task>? BetweenReads { get; set; }` on both services, null in production.

### K5. The publisher (15702)

`I/Outbox/OutboxPublisher.cs`: the event is inserted with `ON CONFLICT (event_id) DO NOTHING`.

| Outcome | Then |
|---|---|
| One row | As today |
| No row | The version is read from the event already there, in the same transaction, and the outbox row is marked published. No failed attempt, no error logged |
| 23505 on another key (stream and version) | A loud failure, as today |

The comment at `:292-299` is corrected.

### K6. The database rules (15701)

The last segment of `docker/postgres/init.sql`, after `CREATE EXTENSION IF NOT EXISTS btree_gist`. Each rule is added only if `pg_constraint` lacks it.

- **`{table}_end_not_before_start`**, CHECK `effective_to IS NULL OR effective_to >= effective_from`. Added first.
- **`{table}_no_overlap`**, EXCLUDE USING gist over the key and `daterange(effective_from, effective_to, '[)') WITH &&`. A row covering no days overlaps nothing.

| Table | Key | Condition |
|---|---|---|
| `employee_profiles` | `employee_id` | |
| `user_agreement_codes` | `user_id` | |
| `user_organisations` | `user_id` | |
| `local_agreement_profiles` | `org_id`, `agreement_code`, `ok_version` | |
| `wage_type_mappings` | `time_type`, `ok_version`, `agreement_code`, `position` | |
| `entitlement_configs` | `entitlement_type`, `agreement_code`, `ok_version` | |
| `role_config_overrides` | `employment_category`, `agreement_code`, `ok_version` | |
| `employee_entitlement_eligibility` | `employee_id`, `entitlement_type` | |
| `employee_hr_facts` | `employee_id` | `status = 'ACTIVE'` |
| `reporting_lines` | `employee_id`, `relationship` | |

`customary_days` keeps its strict `customary_days_valid_to_check` and gets two rules over `daterange(valid_from, valid_to, '[)')`, only for `status = 'ACTIVE'`, with `COALESCE(agreement_code, '*')`:

- `customary_days_single_no_overlap`: `org_id`, agreement, `single_date`; where `single_date IS NOT NULL`.
- `customary_days_recurring_no_overlap`: `org_id`, agreement, `recurring_month`, `recurring_day`; where `single_date IS NULL`.

No other key column can be null in `init.sql` today. Every unique index of today stays, so that a clash of start days still answers 23505 (unproven; criterion 10 decides, per table).

### K7. The shared 409 (15708)

New `B/Http/DatedRowOverlapMiddleware.cs`, built like `ConfigLookupRefusalMiddleware` and registered right after it (`B/Program.cs:672`, by the Orchestrator). It catches a `PostgresException` with SqlState 23P01 while the answer has not started. Everything else passes untouched. **A route with a catch-all of its own never lets the error out.** 15708 therefore searches for catch-alls around every write to the eleven tables and lists them, with file and line. The import's is repaired in 15703; any other is reported, and the Orchestrator decides who takes it.

```json
{ "error": "dated_row_overlaps",
  "message": "Perioden overlapper en anden, der er gemt i mellemtiden. Genindlæs, og prøv igen." }
```

### K8. Approver lines (15703)

- **`RemoveAsync`** ends a line on the later of the given day and the line's own start. The returned row holds that end, and the events are written from it. All its callers get it.
- **`AssignAsync`**: the *earliest free day* is the latest `effective_to` among the person's closed lines of the same kind that cover at least one day. A start before it throws the new `ReportingLineStartTooEarlyException(DateOnly earliest)`. It must not derive from `InvalidOperationException`, which is answered 400 today. A start before the *current* line's own start gets the same 409, with that start and its own message (ruling 96; it was 400).

409, nothing stored:

```json
{ "error": "reporting_line_starts_too_early", "earliestDate": "2026-04-01",
  "message": "Den tidligere godkender gælder til 01-04-2026. Vælg den nye fra 01-04-2026; den nye tæller med i godkendelsen med det samme. Efter en flytning slutter den gamle godkender den dag, flytningen blev gemt." }
```

The import answers the same with `offendingEmployeeId`, and stores nothing of the file. Its catch-all, which answers 500 (`E/ReportingLineEndpoints.cs:1324`), lets 23P01 through to K7.

### K9. A debt (15709)

New `SK/Calendar/VacationDebt.cs`:

```csharp
public static class VacationDebt
{
    // Negative = owed. Two decimals, ToEven, rounded before anyone looks at the sign.
    // null = this kind of row is not judged for a debt.
    public static decimal? Remainder(string trigger, VacationSettlementSnapshot s);
    public static decimal DaysOwed(string trigger, VacationSettlementSnapshot s); // 0 when none
}
```

- `TERMINATION`: earned + carried in − used. Planned days do not count. Every other trigger: null until 15706.
- `CrystallizeTermination` (`I/VacationSettlementService.cs:1424`) uses it, with unchanged figures. The rule is never written in SQL.
- **The balance answers:** `SettlementDispositionInfo` (`B/Contracts/BalanceResponses.cs:26`) gets a last, eighth member `daysOwed`, never null.

| | `state` | Shown | `forfeitDays` | `forfeitPending` | `daysOwed` |
|---|---|---|---|---|---|
| A debt of 2, waiting | PENDING_REVIEW | In the year overview: −2 on the tile (`E/BalanceEndpoints.cs:1385`); 0 about to lapse in a closed year (`:1298`) | 0 | false | 2 |
| The same, waived | SETTLED | 0, with 2 waived, as today | as today | false | 0 |
| No debt | as today | as today | as today | as today | 0 |

**The balance summary** does not answer for a deactivated person, and a leaver's debt row exists only once the person is deactivated. `:422` gets the same rule all the same, as a guard, and is tested on a state made by hand (ruling 49).

A snapshot that cannot be read: the answer of today, and one Error line. No page reads `forfeitPending`, so no page changes.

### K10. An organisation's agreement (15707)

`E/Helpers/AgreementCodeInForceCheck.cs` gets a variant for a pair, code *and* OK version, on today's Copenhagen date.

- **Create** (`E/AdminEndpoints.cs:104`): the pair to be stored, defaults included, is always checked, after `OkVersionRefusal` (`:200`) and before the transaction. A blank code still means AC.
- **Change** (`:321`): 404, 403 and the 400 for an unknown version as today. Then, in the transaction, the row is locked (`LockActiveByIdAsync`). Fields left out come from the locked row, and so does the answer. The pair is checked when code or version was sent and differs from that row. Blank is always refused.

400, nothing stored: `{ "error": "agreement_code_not_in_force", "message": "Overenskomsten HKK med OK24 findes ikke eller gælder ikke den 24-12-2026." }`. Blank: same `error`, "Overenskomsten må ikke være tom."

## Task ledger

`-T` tasks: next section. "Orchestrator" files are never touched by a task.

| Task, role | What, and files it owns | Criteria | Must hold (besides its own `-T`) | Size |
|---|---|---|---|---|
| **15701** `backend-infrastructure`, extended to `docker/postgres/init.sql` (rulings 6, 42, 55) | **First the census** (below). Then K6 in `init.sql`. In tests only wiring. The writer census in its report | 8 to 12, 16 | 15703, 15708, 15701-T2 | L |
| **15702** `backend-infrastructure`, extended to `tools/ProjectionBackfill/` (ruling 55) | K4, K5. `I/ProjectionBackfillService.cs`, `I/AuditProjectionBackfillService.cs`, `I/Outbox/OutboxPublisher.cs`, `tools/ProjectionBackfill/`. **The lock-to-commit traces come first**; a route that lets go early, or takes no lock, stops the task | 1 to 7, 4a | – | M |
| **15703** `backend-infrastructure` | K8. `E/ReportingLineEndpoints.cs`, `I/ReportingLineRepository.cs` | 13 to 15 | – | S |
| **15704** `backend-infrastructure` | K1, K2. `B/Services/MonthToken.cs`; `E/SkemaEndpoints.cs`, `E/ApprovalEndpoints.cs`; `B/Contracts/SkemaResponses.cs` | 18, 21, 22, 22a, 24; server halves of 17c and 23 | – | M |
| **15705** `ux` | K3. `F/pages/SkemaPage.tsx`, `F/hooks/useSkema.ts` (both sends, `:945` and `:988`) | 17 to 17d, 18 to 20a, 23, 25 | 15704, the types commit | M |
| **15707** `backend-infrastructure` | K10. `E/AdminEndpoints.cs`, `E/Helpers/AgreementCodeInForceCheck.cs`; `I/OrganizationRepository.cs` only if `LockActiveByIdAsync` (`:54`) is not enough | 30 to 33 | – | S |
| **15708** `backend-infrastructure` | K7, with its own test: two new files. The search for catch-alls in its report | K7 | – | XS |
| **15709** `backend-infrastructure`, extended to `SK/Calendar/` (ruling 55) | K9. `SK/Calendar/VacationDebt.cs`, `I/VacationSettlementService.cs` (`CrystallizeTermination` only), `E/BalanceEndpoints.cs`, `B/Contracts/BalanceResponses.cs` | 26, 27, 29 | – | S |
| **15706** `backend-infrastructure`, then `ux` | **Waits for the owner.** The earlier year: `VacationDebt.cs` (a deferred year-end, minus planned days), `I/VacationSettlementService.cs:822-900`, `E/VacationSettlementEndpoints.cs`, `I/HrFollowUpSettlementReadRepository.cs` with its endpoint and contract, `FollowUpLists.tsx`, settlement tests | 28 (with −0.005 through list and balances), 29 | The answer; 15709 | M |
| **15610** `rule-engine`, then `ux` | **Waits for the owner, from S156.** One function in `SK/Calendar/AccrualMath.cs`; `F/pages/ArsoversigtPage.tsx`. Contract and tests: `PLAN-s156.md` K2 | S156's C-4, C-9a, C-12, the tile's label | The answer | S |
| **15710 to 15713** | Reserved for what the reviews find | | | |

**Knowledge-base entries for the briefs**

| Task | Entries |
|---|---|
| 15701 | ADR-017, 018, 020 to 023, 027; PAT-013, 025, 027 |
| 15702 | ADR-018, 026; PAT-013, 015, 019 |
| 15703 | ADR-018, 027; PAT-010, 024, 028; DEP-004 |
| 15704 | ADR-012, 018, 028, 032; PAT-010, 015, 031; DEP-004 |
| 15705 | ADR-011, 042; PAT-007, 012, 018, 034 |
| 15707 | ADR-014, 018, 041; PAT-010, 024 |
| 15708 | ADR-018, 019; PAT-010 |
| 15709 | ADR-032, 033; PAT-014, 031; DEP-001 |

### The census

The first thing 15701 does, before any test task needs its result.

1. Branch `ci/s157-census` from `s157-w0`, with K6 and nothing else. The agent first applies `init.sql` twice and loads the demo seed on the private PostgreSQL 16, never on port 5432.
2. The Orchestrator opens a pull request to master, because CI runs only then. The whole suite runs, Smoke and DemoSeed included. The branch is never merged.
3. The agent lists every failure: test, rule, the two rows, who wrote them, and **the verdict, test or product, with the writers of that table traced** (file and line). A test that inserts rows by hand does not by itself prove that the product cannot.
4. If the review changes K6 afterwards, the touched cases are run again (ruling 56).

| Found | Then |
|---|---|
| A test wrote rows by hand that the product cannot write | `test-qa` repairs it (15701-T2). Criterion 16's list says so |
| A route in the product wrote them, and 15703 repairs it | Expected: approver lines. Checked again in CI-2 |
| Any other route in the product wrote them | **Stop and report.** A ruling: repaired in 15710, or the table leaves the sprint |
| 23P01 comes where 23505 came | That table's rule is changed before the second commit; not the route |
| The image lacks `btree_gist`, or the demo seed does not load | Stop and report. Part B waits |
| More than 40 test classes need repair | The Orchestrator decides the cut. `customary_days` goes first |

**A quiet census does not prove which error comes first.** The branch holds no new tests, so it shows this only where an old test happens to break both rules. Criterion 10 in CI-2 is the proof.

### Tests first

`test-qa` for server tests, `ux` for page tests. A `-T` starts from the W0 sha, except 15701-T2 (after the census is sorted) and the second commit of 15705-T (after the types commit).

| Task | New | Existing tests it changes, and why |
|---|---|---|
| **15701-T** | `R/Infrastructure/DatedRowRulesTests.cs`: 8, 9, 10 per table, 12. `R/Concurrency/DatedRowWriterTests.cs`: 10's race, and 11 | None |
| **15701-T2** | – | What the census calls a wrong test, old and new value listed with the reason. Known already: `R/Infrastructure/DatedRecordTimelineParityTests.cs`, whose overlapping seeds (`:167-185`) cannot be stored any more, so the values that came from them (`:108-116`) change. The rows with gaps stay |
| **15702-T** | `R/Outbox/ProjectionBackfillUnpublishedTests.cs`: 1 to 4. `R/PhaseE/AuditBackfillUnpublishedTests.cs`: 6, the missing rows. GATE: `R/Outbox/ProjectionBackfillRaceTests.cs`: 5, 6, and an event in both sources; `R/PhaseE/AuditBackfillRaceTests.cs`: 6, and the competing insert. Case 7 in `R/Outbox/OutboxPublisherTests.cs` | To be read: `ProjectionBackfillClearTests`. A row that states today's loss of an unpublished event as the expected result now expects the event. Each is listed, old and new |
| **15703-T** | `R/ReportingLine/ApproverLineDatesTests.cs`: 13, 14. `R/ReportingLine/ApproverLineClosersTests.cs`: 15 | None expected. One that states an end before the start is listed |
| **15704-T** | `R/Skema/MonthTokenTests.cs`: 18, 21, 22, 22a, 23 (server: a refused token wins over blank days), 24. `R/Skema/SaveAnswerTests.cs`: 17c, server. `U/MonthTokenFunctionTests.cs` (GATE) | `R/Contracts/S120SkemaSpecRuntimeTests`: 19 members become 20, and `days` joins `saved` (`:87`) |
| **15705-T** | First commit: `SkemaPage.monthChanged.test.tsx`: 17 to 20a, 23, every row of K3's walk, two rows in one cell. `skemaPageServer.tsx` answers with `days` and `monthToken`, checks the token, and can change a row as "somebody else" | Second commit, after the types commit: `approvalTypedWire.test.ts:273-282` (a send now always has a body); `employeeTypedWire.test.ts:145`, `:325` (the new members). First commit: the fetch mocks in `SkemaPage.test`, `.blankDays`, `.clockReads`, `.earlierSaves`, `.namedRefusals` (one more month read per send). **No expectation about unsure saves changes** (criterion 25) |
| **15707-T** | `R/Organisation/OrganisationAgreementTests.cs`: 30 to 33 | `AdminEndpointsAgreementCodeCheckTests.cs:1086`, S156's guard that an organisation accepts any code. Its create with HKK and OK26 becomes a 400; the rest stays, under a new name |
| **15709-T** | `R/Balance/LeaverDebtBalanceTests.cs`: 26 and 27 in the year overview; the summary on a state made by hand, named so. `U/VacationDebtTests.cs` (GATE): −0.004, −0.005, −0.006, and the settlement's state for each | `S120BalanceSpecRuntimeTests:78-82`: 7 keys become 8. `TerminationCrystallizationTests` and `SettledYearReaderTests` unchanged |

**Criterion 17d has five rows** in 15705-T. An absence of 7.4 hours is 1 vacation day; somebody else makes it 2:

1. The person stores working time that day, reads the line, and sends. The line was there *before* the first press, and the first press sends.
2. Working time is typed and the button is pressed at once. The line appears, **nothing is sent**, and the second press sends.
3. The answer to the save is lost and the page reads back: as 1.
4. The month is loaded again by a change of preferences: as 1.
5. Somebody else makes it 8 hours and 2 days. A change of preferences loads the month, the person stores working time and sends. "… fra 1 til 2" was there before the press.

**Criterion 17 also on a vacation cell:** the lost 3.7 lands late. The first press names it; the second sends and shows no new line about vacation days. **17b goes on:** the next press sends the rejected month.

### Shared files

| File | Tasks, in order |
|---|---|
| `VacationSettlementService.cs`, `VacationDebt.cs`, balance and settlement tests | 15709, 15706 |
| Felled tests in a file another task owns | That task's `-T` first; 15701-T2 after its merge |
| `BalanceEndpoints.cs` | 15709 only |
| `S120SkemaSpecRuntimeTests` / `S120BalanceSpecRuntimeTests` | 15704-T / 15709-T |
| `Program.cs`; `openapi.json` and `api-types.ts` ("the types commit"); all of `docs/`, `db-schema.md` included | The Orchestrator |

## Waves

| Wave | Side by side (at most six) | Ends with |
|---|---|---|
| **W0** | 15701's census. 15702-T, 15703-T, 15704-T, 15707-T, 15709-T | **The census run**, read and decided |
| **W1** | 15701-T, 15705-T. 15708. 15702, 15703, 15709 as places come free | **CI-1**, the tests alone |
| **W2** | 15704, 15707, 15701-T2, and W1's code tasks to their end | Merged after CI-1 is read, 15703 and 15708 first. Then the types commit, and 15705-T's second commit |
| **W3** | 15701's rules. 15705 | **CI-2**, everything |
| **Any time** | 15706 after 15709; 15610 | Before K |

- The longest chain is 15704-T, 15704, the types commit, 15705. 15704-T starts first.
- If the owner's answers have not come when W3 is done: ask again, then move 15706 and 15610 to the next sprint. Nothing else waits for them.

**What is cut first:** `customary_days` in K6, which has a check in code already. Nothing else.

## What must be red

Branch `ci/s157-tests`: `s157-w0` with the first commit of every server `-T` merged; the GATE commits would not compile there. Server tests send raw JSON, so they compile without the new types. Trait `[Trait("S157","RED"|"GUARD"|"GATE")]`. **GATE** needs a type or member the sprint creates; it lives on the code branch, not here. **Any other red, or a RED that is green, is a finding.**

| Criterion | Class | Expected failure on CI-1 |
|---|---|---|
| 1, 2 | `ProjectionBackfillUnpublishedTests` | Expected 8 hours, actual none; expected an empty cell, actual 8 |
| 3 | Same | The older value stands (unproven) |
| 6, missing rows | `AuditBackfillUnpublishedTests` | Expected the rows, actual none |
| 7 | `OutboxPublisherTests` | Expected published and no attempts, actual a failed attempt |
| 8, overlap, every table; end before start, every table except `customary_days`; 9, two without an agreement | `DatedRowRulesTests` | Expected a database refusal, actual stored |
| 12, the rules exist | Same | Expected the names, actual none |
| 13 | `ApproverLineDatesTests` | Expected 409, actual success; also in the import |
| 14, 15 | Same, and `ApproverLineClosersTests` | Expected an end equal to the start, actual an end before it; expected 409, actual success |
| 17c, server | `SaveAnswerTests` | `days` missing |
| 18, 22 (one row lost) | `MonthTokenTests` | Expected 409, actual 200 |
| 21, 22a | Same | `monthToken` missing |
| 26 | `LeaverDebtBalanceTests` | Year overview only. The tile: expected −2, actual 2. The closed year: expected 0, actual 2 about to lapse. `daysOwed` missing. The hand-made summary: expected −2, actual 2 |
| 30, 31, 33 (blank) | `OrganisationAgreementTests` | Expected 400, actual 201 or 200 |
| 32 | Same | Expected the new agreement, actual the old one |

- **GUARD:** 4; 8's accepted rows, and its end before start for `customary_days` (`init.sql:959`); 9's accepted rows; 10; 11; 24 without a token; 27's three rows; 29; 30 with HK and with no code; 33's rename.
- **GATE:** 5, the forced races in 6 and the event in both sources (`Unreadable`, `BetweenReads`, `FromOutbox`); the function rows of 21 and 22a; the rounding rows of 27.
- **RED on the page,** shown locally with `VITEST_FS_MODULE_CACHE=false`: 17, 17a, 17b, 17d, 18, 19, 23 (a value stored under the dialog), two rows in one cell. **GUARD there:** 17c's vacation row, 20, 20a, 25. They pass today because nothing is compared; M10 and M11 prove they can fail.

**Tests that need care**

- **Forced, never hoped for** (ruling 29). 6 stops in `BetweenReads`, publishes one row and commits. A second case stops there while another connection writes the same audit row and commits: the rebuild ends without error 40001, and the row is there once. 18 on the server: a second connection holds the person's lock, the send is seen waiting, a row is changed, the lock is let go: 409. 7 puts the event in the log first and runs one publisher. 32 holds a transaction on a second connection, and waits until `pg_stat_activity` shows the rename waiting.
- **10, per table and per unique index.** A row with the same start day breaks the start-day index and the rule. Two *open* rows with different start days break the open-row index and the rule; this one also for `local_agreement_profiles` (`init.sql:898`) and `reporting_lines`, both kinds (`:2943`, `:2948`). `customary_days` has no unique index, and its test states the rule.
- **21 changes one thing at a time** through the real read. **22a uses the real read and both real sends**, never a hand-made token.
- **27 says where each row is read:** the leaving year on the tile; the earlier year waiting for a decision as "about to lapse" in the closed year; the year not settled on the tile and in the summary, for a person still employed.
- **26 uses two clocks:** December 2025 and September 2026.
- **31** needs a code published only for OK26, as S156's 15604-T made one.

**Where tests run.** Unit, vitest, tsc, lint, typecheck:e2e and build locally at every gate. Database classes one at a time on the private PostgreSQL 16, reported as "local PG16 green, CI-pending". The whole suite, Smoke and browser tests in the cloud only. Never locally: `DesignatedApproverCopenhagenDayTests`, `ManagerVikarEngineTests`, `ReportingLineRepositoryTests`, Smoke (port 5432).

| Run | Content | Expected |
|---|---|---|
| **Census** | The rules alone | Red. Read against the census table |
| **CI-1** | The tests alone | As the table above |
| **CI-2** | Sprint branch after W3 | Green, with browser, Smoke and DemoSeed |
| **CI-3** | K | Green |
| **Close push** | Documents only | Green |

**Close:** K, CI-3, both lenses at Step 7a against `324a81c5`, one close commit, the evidence PRs closed, then push.

## Deliberate errors

One at a time in the finished code. The named test must fail with a fitting text. **DB** = needs the private database.

| # | Task | The error | Caught by | DB |
|---|---|---|---|---|
| M1 | 15702 | The outbox read is left out | 1 | DB |
| M2 | 15702 | Stuck rows are left out | 2 | DB |
| M3 | 15702 | The outbox rows are replayed first | 3 | DB |
| M4 | 15702 | The second read runs outside the snapshot | 6, the forced race: the row is missing | DB |
| M4a | 15702 | Rows already in the event log are not excluded | An event in both sources: `FromOutbox` expected 0, actual 1 | DB |
| M4b | 15702 | The audit rows are inserted inside the snapshot | 6, the competing insert: 40001 | DB |
| M5 | 15702 | An unreadable row is skipped without being counted | 5 | DB |
| M6 | 15702 | The duplicate row is not marked published | 7 | DB |
| M7 | 15704 | Vacation days are left out of the text | 21 | DB |
| M8 | 15704 | Numbers are written without a fixed form | 22a: 7.4 and 7.4000 | |
| M9 | 15704 | The send checks before it holds the person's lock | 18 on the server, with the lock held by another connection | DB |
| M10 | 15705 | 0 and an empty cell are different | 20a | |
| M11 | 15705 | The page rounds to two decimals, or not at all | 20 | |
| **M12** | 15705 | **A save's answer sets the last known month without naming the change** | **17d, row 1** | |
| **M13** | 15705 | **A line that appears during the press does not stop it** | **17d, row 2** | |
| M13a | 15705 | "Changed here" is judged by the hours, not by the save's own list | The walk's last row | |
| M13b | 15705 | A later load names only rows whose hours are unchanged | 17d, row 5 | |
| M13c | 15705 | After a stop the last known month stays old | 17 on a vacation cell, and 17b: the second press | |
| M13d | 15705 | The answer to an earlier save is taken in | The walk's row on two savings of working time: the line goes, and the press stops | |
| M13e | 15705 | The last of two rows in one cell is compared | Two rows in one cell | |
| M14 | 15705 | The vacation cards' read updates the last known month | 17a, cards read in between | |
| M15 | 15705 | A later load sets everything in silence | 17d, row 4 | |
| M16 | 15705 | "Send alligevel" skips the read | 23 | |
| M17 | 15705 | The status is not compared | 17b | |
| M18 | 15701 | The range includes its last day (`[]`) | 8: a row starting the day the other ends | DB |
| M19 | 15701 | `COALESCE` is left out for `customary_days` | 9 | DB |
| M20 | 15701 | One rule for one table is missing | 8 | DB |
| M21 | 15703 | Lines without days count as closed lines | 14, first part | DB |
| M22 | 15703 | Lines of the other kind count | 13, with an acting approver | DB |
| M23 | 15703 | The end is corrected in the route, not in `RemoveAsync` | 15 | DB |
| M24 | 15707 | The code alone is checked | 31 | DB |
| M25 | 15707 | Fields left out come from the row read before the lock | 32 | DB |
| M26 | 15708 | Every database error becomes 409 | Its own test: 23505 passes through | |
| M27 | 15709 | Planned days are counted in the leaving year | 26: 5 owed | DB |
| M28 | 15709 | The sign is judged before rounding | 27, the settlement's state at −0.004: expected SETTLED, actual PENDING_REVIEW | |
| M29 | 15709 | The tile is forgotten | 26 | DB |

A test that does not catch its error is repaired by its `-T` role before CI-3.

## Reviews and documents

**`constraint-validator` runs on every code task before its review.** It was late in S156, so a 5a review does not start without its report.

| Task | Fable at 5a | Codex at 5a | What the reviewer must look at |
|---|---|---|---|
| **15701** | Yes | Yes | The key of every rule against the table's real columns. Criterion 16's list: is the test wrong, or the product? **Every expected value 15701-T2 changed, against the census list** |
| **15702** | Yes | Yes | The traces in 4a. Nothing is inserted inside the snapshot |
| **15703** | Yes | 7a | Every caller of `RemoveAsync` and `AssignAsync` |
| **15704 with 15705** | Yes, each | Yes, together | K3's two tables and the walk. Every way the last known month can change. No unchanged month is refused for ever |
| **15707** | Yes | 7a | Refusals keep their order, access first |
| **15708** | With 15701 | 7a | Only 23P01, only before the answer has started |
| **15709** | Yes | Yes | Settled figures are unchanged; the rule stands in one place |

Both lenses at 7a. 15708 is too small for a review of its own and is read with 15701.

**The Orchestrator writes.** *At the merges:* the registration in `Program.cs`, the types commit, `db-schema.md`. *ADR notes:* ADR-018 D4 and D13; ADR-033 if 15706 comes; one on overlap rules in the database. *At close:* QUAL-274, 325, 338, 367 and 369, the two new rows of ruling 7, a new row on HR opening a leaver's balance summary (ruling 49), in row 274 that two Backends starting together on emptied tables can still give one of them 40001 in the hours rebuild (today's behaviour), QUALITY, the sprint INDEX, `SPRINT-157.md`, the model-routing row.

## Risks, dearest first

1. **The census fells more than expected.** It is run first, nobody builds on it, and the cut is decided in advance.
2. **The page refuses a good month.** The person then cannot send at all. Criteria 17c, 20, 20a and 22a, and M10 and M11.
3. **The page takes in a change unseen.** It happened in every draft of the requirements. Two tables decide, the walk under them was done by hand, and M12 to M15 try the ways in.
4. **A lock is let go before the commit** somewhere among the seven event types. Then the order in K4 does not hold. 15702 traces it before it writes code.
5. **15701 merges last** and meets everybody's tests. It therefore runs the classes of the merged tasks locally before CI-2.

## Revision history

- **Draft 1**, 2026-12-24: for Step 0b. Codex's blocker from cycle 3 of the requirements is in K3, criterion 17d's four rows, M12, M13 and M15 (ruling 36); its note is in 15706's criteria (ruling 37).
- **Draft 2**, 2026-12-24: after Step 0b cycle 1 (Codex BLOCKED, Fable APPROVED-WITH-WARNINGS) and rulings 39 to 56.

| Finding (C = Codex, F = Fable) | Ruling | Where it landed |
|---|---|---|
| C1 A load leaves an old baseline | 45, 46 | K3, Tables A and B, the walk; 17d row 5; M13a, M13b |
| C2 Two rows in one cell | 48 | K1, "One row per cell"; K3; its test; M13e |
| C3 M4 proves nothing | 52 | M4, M4a |
| C4 RED rows that are green today; open-row indexes | 53 | RED and GUARD lists; criterion 10 |
| C5 A competing audit insert | 53 | "Forced, never hoped for"; M4b |
| C6 Page tests before the types | 50 | 15705-T's two commits; waves |
| C7 Who changes expected values | 51 | Rule 4; 15701-T2 |
| C8 Census verdicts need the writers | 51, 56 | The census, points 3 and 4 |
| F1 The summary is out of reach for a leaver | 49 | K9; criteria 26 and 27; RED table |
| F2 What is remembered after a stop | 47 | K3, "After a stop"; 17 and 17b; M13c |
| F3 GATE tests stop CI-1 | 50 | Rule 3; "Tests first"; the CI-1 branch |
| F4 Rule 4 against 15701 | 51 | As C7; the 5a review of 15701 |
| F5 M4 and M28 | 52 | M4, M4a, M28 |
| F notes: save's answer; `customary_days`; M9; server half of 23; scopes; Step 0b's order and knowledge-base entries; typed wire; catch-alls | 43, 44, 50, 53 to 55 | K2; GUARD list; M9; 15704-T; ledger; header and the entries table; 15705-T; K7 |
| F note: no value against 0 in the token | – | No change: harmless, as the note says |
| F note: 40001 in the hours rebuild | – | Not changed; register row 274 at close |
| F census: a quiet census | 55 | The census, last line |
| Draft 1's three decisions; 15701's role; the save's answer | 39 to 43 | K3, K2, ledger |

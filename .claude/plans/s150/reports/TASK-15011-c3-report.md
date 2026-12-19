TASK-15011-c3-REPORT

Branch `s150-15011-c3` in worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af4e5a02a1a12e00a`, created with `git checkout -B s150-15011-c3 3b73556f`. `git log --oneline -3` at the start:
- `3b73556f` S150 TASK-15011 (5a c2): one canonical order for an employee's worklist rows (R-5a-72) ...
- `2ceb514e` S150 TASK-15011-T: red-conditions notes for the overlay facts after the local mutation runs
- `1fda339a` S150 TASK-15011-T: overlay per member, customs lock census rows, worklist, void and ON_REQUEST facts

Label: `Backend + Infrastructure (cross-domain authorized: the ledger row's files)`. **Commit `c11bb41b`** on `s150-15011-c3`: one file, `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs` (+59 / −36). No test file. Not merged, not pushed.

---

## In plain words (for a product manager)

**The problem.** HR's backdate worklist lists every month already paid out that a change touches. To decide which paid months to look at, the code stopped at the end of the current month. It assumed no later month could have been paid out yet. That assumption is false: nothing in the product stops a future month from being sent, approved and exported early. On Wednesday 2 December 2026, January 2027 can already be exported. A change that reaches January was then not listed, so HR missed a paid month. The worklist must never miss one (P-9).

**The fix (ruling R-5a-80).** The code no longer asks the calendar where to stop. It asks the employee's own payroll records:
- **Changes with no end date** (a profile change, an agreement change, a transfer, a profile close, a configuration change) now list every paid month from the change's month onward, however far ahead.
- **Customary-day changes** (a day off such as 24 December) look at each day the custom covers. They now stop at the last day of the employee's latest paid month, instead of at the end of the current month.

Both bounds come from the employee's records. Neither can drop a paid month, and the report below proves it.

**What this does not change.** No new rule stops a month from being sent early; the ruling keeps that as a separate question for the owner. The canonical row order from part 1 (`WorklistRowOrder`) and both shortcut markers are untouched.

**The cost.** No extra database read. The customs writer now reads the employee's earliest and latest paid months in one query, which replaces the earliest-month query it made before. In the usual case it now examines fewer days, because the latest paid month is rarely after the current month.

**What will go red in CI.** Three existing Docker tests assert the old behaviour: they seed a month paid out ahead of time and check it is not listed. Under R-5a-80 it must be listed. I did not edit them. They are named, with their assertions and the values R-5a-80 implies, under "Found, not fixed" 1.

---

## The census (clips at a date derived from today)

Line numbers are at `3b73556f` (part 1's commit) unless marked "now" (at `c11bb41b`).

**In `HrBackdateWorklistRepository.cs`:**

| # | Site | What it clips | Relies on the premise? | Now |
|---|---|---|---|---|
| 1 | `:1374-1376`, `hi = … : FirstDayOfNextMonth(today)` in `SelectExportedMonthsAsync` (the open-ended branch) | the exported months an **open-ended** interval selects | **Yes**: "no month after the current Copenhagen month has an export yet" (`:1368-1370`) | **Removed**: `hi = DateOnly.MaxValue` (now `:1381-1383`) |
| 2 | `:1337-1338`, `CopenhagenBusinessDate.Today(_timeProvider)` passed to #1 by `WriteForExportedMonthsAsync` | feeds #1 | yes (only purpose) | **Removed** (now `:1347`) |
| 3 | `:1894-1895`, `var today = CopenhagenBusinessDate.Today(...)` in `WriteForConfigurationChangeAsync`, passed at `:1903` | feeds #1 for each matching interval | yes (only purpose; its remark: "The open-ended clip's today") | **Removed** (now `:1900`, `:1908`) |
| 4 | `:2103`, `exportClip = FirstDayOfNextMonth(today)`, used at `:2117` in `WriteForCustomaryDayChangeAsync` | the **days examined** for exported months | **Yes**: "no later month is exported yet" (`:2056`) | **Replaced** by `examinedUntil = FirstDayOfNextMonth(LatestMonthStart)` (now `:2123`, `:2127`) |
| 5 | `:2119`, `today` passed to `SelectExportedMonthsAsync` for each day | nothing: the interval is bounded (`[day, day+1)`), so `today` was never read there | no | parameter gone (now `:2129`) |

No other clip in the file. `BackdateWorklistDerivation` reads no clock. The settled-year date rule (`ThreatensSettledYearAsync`, `SettledYearSpan`) uses each settlement's own boundary and windows, never today.

**Who reaches #1** (the open-ended writers; every caller in `src`, grepped):
- `WriteForExportedMonthsAsync` with `toExclusive == null`:
  - `AdminEndpoints.cs:2542` (users PUT, open agreement row);
  - `:2684` (organisation transfer, always open);
  - `:3365` (agreement-code PUT, open row);
  - `:4750` (carry-forward, open row);
  - `EmployeeProfileEndpoints.cs:1164`, `:1175` (profile PUT, open row);
  - `:1799` (profile close, always open, `from = today`);
  - `EmploymentDateEndpoints.cs:766` and `SettlementReversalService.cs:449` (end-date change with a null side).
- `WriteForConfigurationChangeAsync`, for an open matching interval: `AgreementConfigEndpoints.cs:654`, `ConfigEndpoints.cs:456` (local profile), `PositionOverrideEndpoints.cs:218`, `:427`, `:578`, `:742`.

**Who reaches #4:** `CustomaryDayEndpoints.cs:162` (create), `:252` (withdraw), `:369` (reinstate), `:447` (void).

**Not clips (checked, left alone):**
- `EmploymentDateEndpoints.cs:999-1003`: a start date open towards the past. It is bounded below by the earliest export and above by the dated side. No today.
- `EmploymentDateEndpoints.cs:991`: both sides dated, bounded. No today.
- `ApprovalEndpoints.cs:2168` → `WriteForPriorMonthReopenedAsync`: exactly M+1. No today.
- `EmployeeProfileEndpoints.cs:1798-1799`: passes `today` as the close's **lower** bound and `EffectiveFrom`. That is the close's own date (business logic), not a clip on exported months. Kept.

**Callers that read today only to feed #4** (outside my file, so declared, not changed):
- `CustomaryDayEndpoints.cs:110-111` (create), `:200-201` (withdraw) and `:297-298` (reinstate) read `today` only to pass it to the writer, which no longer reads it.
- `:406-408` (void) also uses it for "not yet started" (`:435`), which stays.

Their remarks state the clip; see "Remarks rewritten" and "Found, not fixed" 2.

---

## The bound as built, and its proof

**Notation.** For a reached day `d`:
- `first(d)` is the first day of `d`'s month;
- `N(d)` is `SettlingMondayAfter(d + 1)`, the Monday after `d`'s Monday-to-Sunday week.

The per-day selection (`SelectExportedMonthsAsync(d, d+1)`, unchanged) picks every export record `m` with `first(d) ≤ start(m) < N(d)`. That is `d`'s own month, plus the next month when `d`'s week runs into it: S145 R5(a), where a straddling week is paid by the later month.

Let `E` and `L` be the first days of the employee's earliest and latest exported months.

**1. The customs writer's examined days: `[WeekStart(E), FirstDayOfNextMonth(L))`, intersected with each matching stretch** (now `:2117-2129`).
- **No day at or after the upper bound selects anything.** If `d ≥ U = FirstDayOfNextMonth(L)`, then `first(d) ≥ U > L ≥ start(m)` for every record `m`. So the condition `first(d) ≤ start(m)` fails, and nothing is selected.
- **No day before the lower bound selects anything** (the existing bound, unchanged). If `d < W = WeekStart(E)`, `d`'s week ends before `W`. So `N(d) ≤ W ≤ E ≤ start(m)`, and `start(m) < N(d)` fails.
- **Every day in between is still examined.** The loop only intersects the stretch with `[W, U)` (`Later`, `Earlier`, `CustomaryDayDays`). No reached day inside it is skipped.
- **Hence** the union over the examined days equals the union over all reached days. The answer is unchanged for every exported month, and no clock is involved.

**Why not the brief's candidate** (the end of the week that holds `L`'s last day). It is also exact, but not tight. The days between `L`'s last day and that Sunday belong to month `L+1`, so `first(d) > L` and they select nothing. Their week is paid by `L+1`, which is not exported. The selection never reaches back into an earlier month: its lower edge is the day's own month. The asymmetry with the lower bound is real. A later month reaches back into the earlier month's last days (so the lower bound uses the opening week's Monday), but an earlier month never reaches forward. The brief allowed "whatever bound is exact", so I took the tight one; it examines up to six fewer days.

**2. The open-ended selection: no upper bound** (now `:1376-1383`, `hi = DateOnly.MaxValue`).
- It selects every record with `start(m) ≥ first(from)`. That is exactly the months an open-ended correction reaches, because it changes every day from `from` on.
- The old bound added `start(m) < FirstDayOfNextMonth(today)`, which dropped any month exported ahead.
- No read is needed. The `WHERE employee_id = …` statement already stops at the employee's records, so the records are the bound.
- `DateOnly.MaxValue` is bound as PostgreSQL `'infinity'` (Npgsql's default, as `EmployeeProfileRepository.cs:705-707` records) or as 9999-12-31. Either is above every `make_date(year, month, 1)`. The `hi <= lo` guard stays and cannot fire for an open interval.

**The span read** (now `:1119-1127` statement, `:2415-2426` reader, both private). `SelectExportedMonthSpanSql`, `SELECT MIN(make_date(year, month, 1)), MAX(make_date(year, month, 1)) FROM payroll_export_records WHERE employee_id = @employeeId`, is read on the caller's `(conn, tx)`. It has the same shape as `SelectEarliestExportedMonthSql`, read the same way as `ReadEarliestExportedMonthStartAsync`, and returns `null` when nothing is exported. In the customs writer it replaces `ReadEarliestExportedMonthStartAsync` one for one. `ReadEarliestExportedMonthStartAsync` stays as it was: it is public, and `EmploymentDateEndpoints.cs:999` uses it.

**F14 (one line):** no added read per employee. The span read replaces the earliest-export read one for one, and the open-ended selection adds none. The examined days now end at the latest exported month instead of the current month, so there are no more of them unless a month was exported ahead, and then only the days that must be examined.

**Uses of the clock left as they are:**
- In this file: `_timeProvider.GetUtcNow()` at now `:1452` and `:1779` (a trigger's `AppendedAt` timestamp).
- The customs writer's `today` parameter: in the signature, no longer read (see "Declared deviations" 2).
- In callers: the profile close's `from`/`EffectiveFrom = today` (`EmployeeProfileEndpoints.cs:1798-1799`), the void's "not yet started" check (`CustomaryDayEndpoints.cs:435`), and every route's "today when omitted" date default.

---

## Remarks rewritten (PAT-032: what is true now, with the ruling id)

| At `3b73556f` | Now | Change |
|---|---|---|
| `:1018-1020` + `:1024-1025` (class remark, "Selection semantics") | `:1018-1022` | open-ended selects every exported month from `from`'s month on; nothing refuses an early send, so the records bound it (R-5a-80). The "open-ended clip is not widened" sentence is gone, because there is no clip. |
| `:1318-1319` (`WriteForExportedMonthsAsync` summary) | `:1328-1329` | "null = open-ended: every exported month from `from`'s month on, R-5a-80" |
| `:1345-1348` (`SelectExportedMonthsAsync` summary) | `:1354-1357` | open-ended "through the employee's latest exported month, whatever the calendar says (R-5a-80)"; names the customs hand-off as a sharer |
| `:1368-1373` (the open-ended comment, incl. the UTC-regression note naming the test) | `:1376-1380` | no upper bound; why (nothing compares a sent/approved/exported month with the calendar); the `MaxValue` binding |
| `:1846-1849` (configuration summary) | `:1853-1856` | open-ended "through the employee's latest exported month, R-5a-80"; "a write dated today reaches an exported month only when the current month, or a later one exported ahead of the calendar, is already exported" |
| `:1894` (`// The open-ended clip's "today"…`) | removed | with the read |
| `:2054-2058` (customs summary, the bound sentence) | `:2059-2064` | upper bound = last day of the latest exported month, with the reason; both read in one statement; "No clock bounds them: a month can be exported before it begins (R-5a-80)" |
| `:2079` (`today` "is the handler's one read of the business date (PAT-028)") | `:2085-2086` | "`today` is not read: the days examined are bounded by the employee's exported months, not by the calendar (R-5a-80)" |

**New remarks:**
- the span statement (`:1119-1121`);
- the loop's bound (`:2119-2121`);
- the reader's summary (`:2415-2416`).

**Remarks outside my file that state the premise** (not edited; declared):
- `CustomaryDayEndpoints.cs:110`, `:200`, `:297`: "the worklist's export clip".
- `CustomaryDayEndpoints.cs:406-407`: "…and the worklist's export clip compare against the same day".
- `EmployeeProfileEndpoints.cs:1791-1796`: "(the writer clips at the current Copenhagen month): in practice the current month when payroll has already recorded it … The retired scheduled rows lie after today and reach no exported month". The behaviour is now right (the open-ended call lists early-exported months), but the remark is stale.
- `AdminEndpoints.cs:4743-4747`: "A carry-forward's interval starts in the FUTURE, so it will **usually** touch no exported month". It leans on the premise but stays true as worded. No change needed.
- Not code: `.claude/plans/s150/reports/TASK-15011-report.md:307`, `:310` ("no month after the current Copenhagen month is exported yet"). It is the Orchestrator's record.

---

## What changed (line ranges at `c11bb41b`)

`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs` (+59 / −36), the only file:
- `:1018-1022`: the class remark (above).
- `:1119-1127` (new): the `SelectExportedMonthSpanSql` statement and its comment.
- `:1328-1329`: the `WriteForExportedMonthsAsync` summary.
- `:1347`: its call to the selection, with no clock read.
- `:1354-1357`: the `SelectExportedMonthsAsync` summary. The `DateOnly today` parameter is removed (was `:1356`).
- `:1376-1383`: the open-ended comment and `: DateOnly.MaxValue` (was `: FirstDayOfNextMonth(today)`).
- `:1853-1856`: the configuration summary.
- `:1900`: the `today` local and its comment are removed (were `:1894-1895`).
- `:1908`: the configuration call to the selection, without `today`.
- `:2059-2064` and `:2085-2086`: the customs summary.
- `:2109`: `exportClip` is removed (was `:2103`).
- `:2117-2129`: the span read, `firstExamined` (unchanged rule), `examinedUntil`, the loop bound and the per-day call without `today`.
- `:2415-2426` (new): `ReadExportedMonthSpanAsync`, private, returning `(DateOnly EarliestMonthStart, DateOnly LatestMonthStart)?`.

**Unchanged:**
- `WorklistRowOrder` (`:245-276`);
- the two shortcut markers (now `:2111` `pending`, `:2112` `F14`, verbatim);
- every public signature;
- the outbox and audit emission;
- `ReadEarliestExportedMonthStartAsync`.

---

## Fixtures for the test pass

All weekdays checked with `date -d` (GNU):
- Wed 2 Dec 2026;
- Mon 28 Dec 2026, Thu 31 Dec 2026;
- Fri 1 Jan 2027, Sat 2 Jan 2027, Sun 3 Jan 2027, Mon 4 Jan 2027;
- Sun 31 Jan 2027, Mon 1 Feb 2027;
- Sun 1 Nov 2026, Mon 30 Nov 2026;
- Wed 12 Mar 2025, Mon 12 May 2025;
- Fri 31 Jul 2026, Sat 1 Aug 2026.

The week Mon 28 Dec 2026 to Sun 3 Jan 2027 holds its Sunday in January, so January 2027 settles it (R5(a)).

**(a) The customs writer: an early-exported month is listed.**
- **Clock:** Wednesday 2 December 2026 (for example `2026-12-02T10:00:00Z`, 11:00 in Copenhagen, CET).
- **World:** an employee covered by the custom's organisation (for example `CustomaryDayWriteTestBase`'s STY01/HK employee, with membership open past January 2027). The test base's own March 2026 export and settled year are harmless here.
- **Seed** `payroll_export_records` for **November 2026 and January 2027**. December 2026 is not exported.
- **Writer:** `POST` create of a whole-day custom, `singleDate` **Saturday 2 January 2027**, `validFrom` Wednesday 2 December 2026, no agreement scope (→ `WriteForCustomaryDayChangeAsync`, reach `[2 Dec 2026, open)`).
- **Expected from this write:** exactly **one** EXPORTED_MONTH row, **(2027, 1)**:
  - one trigger `CUSTOMARY_DAY_CHANGE`, event id = the write's `CustomaryDayChanged` (CREATED), `EffectiveFrom` 2027-01-02;
  - no row for November 2026 (or March 2026): the day's own month is January, and its week is settled by January;
  - no SETTLED_YEAR row from this write: 2 January 2027 is after the test base's boundary of 31 December 2026 and outside VACATION 2025's span.
- **Red on `3b73556f`:** zero rows. `exportClip` = 1 Jan 2027 excludes 2 January.
- **Task-local mutations that turn it red:**
  - (m1) restore `Earlier(toExclusive, FirstDayOfNextMonth(today))`;
  - (m2) `examinedUntil = exported.LatestMonthStart`, an exclusive end one month early, which drops 2 January;
  - (m3) the span read yields the earliest month as the latest (`MIN` for `MAX`, or column 0 read twice). Then `examinedUntil` is 1 Dec 2026, or 1 Apr 2026 with the test base's March export. This is why two exported months are seeded.

**(b) Another open-ended writer: an early-exported month is listed.**
- **(b1) Endpoint level, the employee-profile PUT** (the natural host is `ScheduledProfileChangeEndpointTests`; clock F = **Wednesday 12 March 2025**):
  - employee with one open profile row `(F-400, open, 1.000, "Today", "Standard")`;
  - **exports March 2025 and May 2025**;
  - `PUT` dated **Monday 12 May 2025**, fraction 0.500, position "Scheduled", category "Standard", no carry-forward (→ open-ended `[12 May 2025, open)` → `WriteForExportedMonthsAsync(12 May 2025, null)`).
  - **Expected:** 200; exactly one EXPORTED_MONTH row **(2025, 5)** with a `PROFILE_CHANGE` trigger (`EffectiveFrom` 2025-05-12, event id = the PUT's profile event); no row for March 2025 (before `lo` = 1 May 2025); no SETTLED_YEAR row.
  - **Red on `3b73556f`:** zero EXPORTED_MONTH rows (`hi` = 1 April 2025).
  - This is the existing fact 9a's own world. See "Found, not fixed" 1 (c).
- **(b2) Repository level** (`HrBackdateWorklistRepositoryTests`, `RepositoryAt(2026-12-02T10:00:00Z)`):
  - **exports November 2026 and January 2027**;
  - `WriteForExportedMonthsAsync` with trigger `PROFILE_CHANGE` (`EffectiveFrom` Wed 2 Dec 2026), `from` 2026-12-02, `toExclusive` null.
  - **Expected:** `ids.Count == 1`; open rows `[(2027, 1)]`.
  - **Red on `3b73556f`:** zero rows.
- **Task-local mutation for (b1) and (b2):** restore a today-derived `hi` in the open-ended branch (`: FirstDayOfNextMonth(today)`, with `today` from `CopenhagenBusinessDate.Today(_timeProvider)`). Any finite `hi` at or before 1 January 2027 also turns them red.

**(c) The new bound lists nothing beyond the latest exported month.**
- **Why there is no bound mutation for this.** A month that was never exported can never be listed, because rows come only from export records. So what (c) can pin is that the bound does not reach back into the latest exported month from a day after it.
- **Clock:** Wednesday 2 December 2026.
- **Seed exports for November 2026 and December 2026**, so the latest is December, which ends on Thursday 31 December 2026. January 2027 is not exported.
- **Writer:** the same customs create as (a), `singleDate` **Saturday 2 January 2027**.
- **Expected from this write:** **no** EXPORTED_MONTH row. 2 January's own month is January (not exported); its week Mon 28 Dec to Sun 3 Jan is settled by January; December is never selected by a January day.
- **Green on `3b73556f` and on `c11bb41b`.** This is a non-regression pin of exactness at a straddling week, not a RED-first fact.
- **What can and cannot turn it red:**
  - A wider examined-day bound changes no answer, by the proof above. For example the brief's week-end candidate (Mon 4 Jan 2027 exclusive) stays green. So no examined-day bound mutation turns it red.
  - What turns it red is a change to the shared per-day selection in this file. Example: `lo` taken from the day's week, `new DateOnly(WeekStart(from).Year, WeekStart(from).Month, 1)`. Then 2 January's `lo` is 1 December 2026, and December is listed.
- **Optional companion, an open-ended writer:** clock Wed 2 Dec 2026; exports November 2026 and January 2027; `WriteForExportedMonthsAsync(from 2026-11-02, null)`.
  - Expected rows `[(2026, 11), (2027, 1)]`: nothing for December 2026 (not exported) and nothing after January.
  - Red on `3b73556f`: only `[(2026, 11)]`.

---

## The gate

- Every step ran foreground, `-m:2`, one at a time, inside the shared build lock.
- The wrapper is `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\c3-locked.sh`: a copy of part 1's `c2-locked.sh` (read first) whose `owner` line says `TASK-15011-c3 <step> <time>Z`. It uses the same lock directory, atomic `mkdir`, a wait of up to 300 s and an always-release trap.
- At first look the lock was held by `TASK-15011-T c2 L-22 12:32:12Z`, under a minute old. No stale lock was removed.
- Logs (same scratchpad folder): `c3-build.log`, `c3-unit.log`, `c3-demoseed.log`, `c3-regression.log`.

| Step | Result | Expected |
|---|---|---|
| Build `dotnet build StatsTid.sln -m:2` (lock after 8 s, 12:33:39-12:35:27Z) | **0 errors, 146 warnings**; none in the edited file | 0 / 146 |
| Unit `--no-build` (12:36:29Z) | **Passed 2014 / 2014** | 2014 |
| DemoSeed `--no-build` (12:38:45Z) | **Passed 180 / 180** | 180 |
| Regression `--filter "Category!=Docker"` `--no-build` (12:39:08Z) | **Passed 186 / 186** | 186 |
| GOLDEN-CHECK `git diff --stat 3b73556f HEAD -- <the five paths>` | **printed nothing** | nothing |
| `dotnet build-server shutdown` (inside the lock, 12:41:02Z) | MSBuild and compiler servers shut down | — |

- **No local red. No MSB4166.**
- The tests ran on exactly the committed text: no edit after the build.
- **The Docker-gated facts were not run** (Docker is unavailable locally). They are CI-pending, never green here. Three of them will go red; see "Found, not fixed" 1.

---

## Brief contradictions

1. **The candidate bound** ("the end of the week that holds the last day of the employee's latest exported month").
   - **What the code shows:** under the existing per-day selection (`HrBackdateWorklistRepository.cs`, `SelectExportedMonthsAsync`, `lo` = the day's own month, now `:1370`), the latest exported month can be selected only by its own days. The candidate is exact but examines up to six days that cannot select anything.
   - **Resolution:** the tight exact bound is the latest exported month's last day (exclusive: the first of the next month). The brief allowed "whatever bound is exact", so I built that one. This is not a spec departure.
2. **"Read the latest exported month the same way … as the existing earliest-export read".**
   - **The customs writer:** done, one statement for both bounds.
   - **The open-ended selection:** I added no read at all, because its one statement already stops at the employee's records. See "Declared deviations" 1.
3. **Line references.** All checked at `3b73556f` and correct:
   - `:1376`, `:2103`, `:1018-1020`, `:1368-1370`, `:2055-2057`;
   - `ApprovalEndpoints.cs:307-310`, `Program.cs:1098-1106` (as cited by part 1 and verified by the Orchestrator; not re-traced here).
   - The customs summary's premise sentence spans `:2054-2058`.

---

## Declared deviations

1. **The open-ended selection has no explicit data-derived bound; it has none at all (`DateOnly.MaxValue`).**
   - The ruling asks for a bound "by the data". Its one statement (`WHERE employee_id = … AND make_date(…) >= @lo AND make_date(…) < @hi`) returns only the employee's records, so the records are the bound.
   - Reading the latest month first and passing `FirstDayOfNextMonth(latest)` would give the same answer for one more query per call.
   - The `MaxValue` binding is spelled out in the remark (now `:1379-1380`).
2. **`WriteForCustomaryDayChangeAsync` keeps its `DateOnly today` parameter, now unread.**
   - Removing it touches `CustomaryDayEndpoints.cs` (four call sites, `:163`, `:253`, `:370`, `:448`), which is outside my one-file scope.
   - No test calls the method directly (grepped).
   - The remark says the parameter is not read (now `:2085-2086`).
   - No warning results: only the security analyzers are raised (`Directory.Build.props:38-39`), and the unused-parameter rule is not enforced.
   - Cross-domain need, below.

**Cross-domain needs (Backend, `CustomaryDayEndpoints.cs`; `EmployeeProfileEndpoints.cs`):**
- **(i)** Drop the `today` argument from the four customs calls and the parameter from the writer. Then:
  - drop the `today` reads that exist only for it: `CustomaryDayEndpoints.cs:110-111`, `:200-201`, `:297-298`;
  - keep `:408`, which serves the void's "not yet started" check at `:435`, and rewrite its remark `:406-407` to name only that check.
- **(ii)** Rewrite the remark `EmployeeProfileEndpoints.cs:1791-1796`. It should say that the close lists every exported month from today's month on, including one exported ahead (R-5a-80).

No other departure. Files: exactly the one authorized. No `tests/**`, `docs/**`, `frontend/**`, `init.sql` or generated-file edit.

---

## Not built / not checked

**Not built:**
- No send, approval or export guard against a month that has not begun (R-5a-80: an open owner question, not needed for correctness).
- No test file (the test pass adds the facts above).
- No change to `ReadEarliestExportedMonthStartAsync` or its caller (`EmploymentDateEndpoints.cs:999`): it is bounded by the dated side, not by today.
- No fix for part 1's one-row deadlock (ruled for W2d, TASK-15051).
- No removal of the customs `today` parameter (declared above).

**Not checked (could not, locally):**
- The new statement `SelectExportedMonthSpanSql` and the open-ended `DateOnly.MaxValue` binding against PostgreSQL. Every fact that runs them is Docker-gated (`HrBackdateWorklistRepositoryTests`, `CustomaryDayWorklistTests`, the endpoint suites): CI-pending.
- That no other Docker fact depends on the clip. I grepped the tests for:
  - export seeds after the pinned clock (absolute years, `AddMonths(+n)`, "later/next/future" month names, "far-future");
  - remarks naming the clip.

  Only the three facts below turned up. A seed computed some other way would show in CI.

---

## Found, not fixed

1. **Three Docker-gated facts encode the premise and will go red in CI** (Medium: they pin the under-list R-5a-80 removes). They are not edited, as briefed. Under R-5a-80 the expected values become:
   - **(a)** `tests/StatsTid.Tests.Regression/Worklist/HrBackdateWorklistRepositoryTests.cs:186`, `WriteForExportedMonths_OpenEnded_SelectsThroughCurrentCopenhagenMonth_NotBeyond`.
     - Seeds 2026-6, 2026-7, 2026-8 and 2999-1 (`:195`, "cannot legitimately exist; pins the clip"). Clock 2026-07-31 22:30Z. Open-ended from 5 Jul 2026.
     - The assertions `Assert.Equal(2, ids.Count)` (`:201`) and rows `new[] { (2026, 7), (2026, 8) }` (`:203-205`) now get **3** and **`(2026,7), (2026,8), (2999,1)`**.
     - The Copenhagen-versus-UTC question it guarded no longer exists: the selection reads no clock. The class remark `:50-57` cites it.
   - **(b)** `HrBackdateWorklistRepositoryTests.cs:1255`, `WriteForExportedMonths_OpenEnded_ClipIsNotWidenedIntoNextMonth`.
     - Seeds 2026-7, 2026-8 and 2026-9, at the same clock, open-ended from 5 Jul 2026.
     - The assertion `Assert.Equal(new[] { (2026, 7), (2026, 8) }, …)` (`:1271`) now gets **`(2026,7), (2026,8), (2026,9)`**. `:1272` (ids equal rows) still holds.
     - Its subject, the open-ended clip, is gone.
   - **(c)** `tests/StatsTid.Tests.Regression/EmployeeProfile/ScheduledProfileChangeEndpointTests.cs:549`, `PUT_FutureDated_InALaterMonth_RaisesNoWorklistRows`.
     - Clock Wed 12 Mar 2025. Exports May 2025 and March 2025. PUT dated Mon 12 May 2025, open-ended.
     - The assertion `Assert.Empty(await ReadWorklistRowsAsync(employeeId, "EXPORTED_MONTH"))` (`:568`) now gets **one row, (2025, 5)**. `:569` (no SETTLED_YEAR) still holds.
     - Its remark `:543-547` states the premise as intended ("structurally excludes a later month regardless of its export state").
   - Rewriting these is the test pass's job, and the Orchestrator's ruling. Rewritten as above, (a)/(b) become (b2)-style pins and (c) becomes (b1).
2. **Stale remarks and a dead read outside my scope.**
   - `CustomaryDayEndpoints.cs:110`, `:200`, `:297`, `:406-407` (remarks) and `:110-111`, `:200-201`, `:297-298` (a `today` read that now only feeds an unread parameter).
   - `EmployeeProfileEndpoints.cs:1791-1796` (remark).
   - Info/Low: remark and dead-code only, no behaviour. Declared above as cross-domain needs (i) and (ii).
3. **Part 1's Found 3 stands.** `ActiveSettlement` carries two `<summary>` blocks (Info, remark-only). Now at `HrBackdateWorklistRepository.cs:2362-2372`.

---

## Shortcuts taken

None. The unread `today` parameter is a scope boundary, declared as a cross-domain need, not a limit accepted on purpose. Both existing markers (`shortcut(pending)` now `:2111`, `shortcut(F14)` now `:2112`) are unchanged and remain the Orchestrator's.

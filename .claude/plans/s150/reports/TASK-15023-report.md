*Saved verbatim by the Orchestrator on 2026-12-02, from the `backend-infrastructure` agent's final message.*

TASK-15023-REPORT

## In plain words
Before an employee can send a month for approval, StatsTid checks that every working day has worked time or an absence on it. The check used to get its holidays from a database table. That table wrongly listed 5 June (Grundlovsdag) as a holiday, and it only covered 2024–2026, so in any other year no holiday was subtracted at all.

The check now asks the one holiday calendar (`DanishCalendar`, built in TASK-15021). It knows every year, and 5 June is an ordinary working day.

A second change: if an institution gives everyone a whole day off with pay (in the demo, 5 June and 24 December), that day now counts as covered even with nothing registered on it. The check picks the day off the same way payroll does, so the two cannot disagree. The old table is deleted, because nothing in the product reads it any more.

The trade-off: the check reads the employee's dated record once for each uncovered day, not once per month. That is simple and matches payroll exactly. The cost is that an almost empty month makes about 40 small database reads before it is refused. This is recorded as shortcut 1 below.

## First action
- HEAD before: `5b557e1e`. `git merge --ff-only s150-15021` fast-forwarded cleanly.
- HEAD after: `7c5a8e4c`, as required.
- My commit: `86109beb` on `worktree-agent-a162959974ca4d881`. Not merged, not pushed.

## What changed
In `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs` (line numbers at `86109beb`):
- **`:15`:** adds `using StatsTid.SharedKernel.Exceptions;`.
- **`/send` adapter, `:305-308`:** takes `IEmploymentProfileResolver` and `CustomaryDayRepository`. Its construction passes them at `:330`.
- **`employee-approve` adapter, `:1801-1803`:** the same two services, passed at `:1852`.
- **`WithoutGivenToAllDaysOffAsync`, `:2213-2282`:** the new customary-day test.
- **`ToPrecedenceInput`, `:2284-2299`:** turns a stored row into a `CustomaryDay`.
- **`SendCommandServices`, `:2306-2325`:** gains the two services.
- **The coverage step (5d), `:2587-2699`:**
  - the header is rewritten;
  - the old table read (the database query) is replaced by a remark;
  - the loop now tests `DanishCalendar.IsHoliday(d)` (`:2634`);
  - a new step 4b runs at `:2678-2684`.

In `docker/postgres/init.sql`, 54 lines are deleted (see "`init.sql`" below).

## The check as built
- **Holidays:** `DanishCalendar.IsHoliday(d)`, with no database read. The loop order is unchanged: weekend, then holiday, then employment window (ADR-040 D6).
- **Which days are tested:** only expected workdays that no registration covers. All of them are inside the employment window, so the code asks "employed?" before "what profile?" (ADR-040 D10).
- **When a day counts as covered:** the custom chosen by `CustomaryDayPrecedence.Select(candidates, profile.AgreementCode, day)` must match `{ Kind: "PAID_DAY_OFF", Part: "WHOLE_DAY", PaidMode: "GIVEN_TO_ALL" }`.
- **Never covered:**
  - a closure day;
  - a part day (`FROM_TIME`, `HOURS`);
  - an `ON_REQUEST` custom;
  - another agreement's or another organisation's custom.
- **The 422 refusal keeps its shape.** A covered day still counts in `totalWorkdays` and `coveredDays`, and drops out of `missingDays`.
- **Which organisation and agreement: R-D30, followed.**
  - Both are the ones in force on that day, from `GetByEmployeeIdAtAsync(employeeId, day)`.
  - Only that exact organisation's customs count (R-D22): one `GetByOrgAsync` per organisation, cached for the send.
  - A row with `Status == "VOIDED"` is marked `IsVoided`, so the precedence function skips it.
  - The rows come in the same order payroll's reader uses, so payroll's tie rule sees the same input.
- **No profile for the day (the resolver returns null):** the day stays uncovered, and the 422 names it.
- **A gap in the employee's records (`EmployeeProfileNotFoundException`):** caught and discarded without logging, because its message carries a date that can be an employment date (ADR-040 D7). Payroll handles it the same way. The day stays uncovered, and the 422 names it. It is never a 500.
- **The two services are dependency-injected** (`Program.cs:147`, `:157`). Request bodies don't carry them, so the API spec (OpenAPI) is unchanged and needs no regeneration.

## The lock check
**My edits change no lock.**
- **The send's order, before and after:**
  1. transaction at READ COMMITTED;
  2. the `employee-` lock as the first statement;
  3. when sending for someone else, their `users` row `FOR UPDATE`;
  4. the reads;
  5. the period transition, outbox event and audit row.
- **What is gone:** the holiday SELECT on the transaction connection. It was a plain read with no row lock.
- **What is new:** plain reads on their own pooled connections. They take no advisory lock and no row lock, and never wait on a writer's row lock.
- **Against every order in Block C:**
  - the send still never takes the pay-inputs lock;
  - it still takes `employee-` first, then the `users` row;
  - no order changes and nothing inverts.
- **Evidence:** the static lock census still counts 21 exclusive and 3 shared sites (among the 186 passing tests). My diff adds no lock call.
- **A finding (shortcut 2):**
  - The profile, agreement-code and organisation writers take this employee's `employee-` lock. The send therefore holds them off.
  - The customs writers take only the pay-inputs lock (`CustomaryDayEndpoints.cs:139`, `:201`, `:294`, `:404`). A customs write can commit while a send is in flight.
  - Closing that would mean changing the send's lock order, which this task may not do.

## `init.sql` (for your `db-schema.md` sync)
- **Removed, at base `7c5a8e4c`:**
  - `:164-171`: the comment, `CREATE TABLE danish_public_holidays` (`holiday_date DATE NOT NULL`, `holiday_name TEXT NOT NULL`, `ok_version TEXT NOT NULL`, `PRIMARY KEY (holiday_date, ok_version)`) and the blank line after it;
  - `:362-407`: the seed comment and the three INSERT blocks (2024, 2025, 2026), with their blank lines.
- No drop statement, because the database is reseeded.
- **For `docs/generated/db-schema.md`:**
  - remove the section `:157-167`;
  - remove row `:1615` and renumber the rows after it.
- `sed` left this worktree's working copy of `init.sql` with LF line endings. The commit itself contains only the 54 deletions.

## Remarks rewritten
- **The (5d) header (base `:2487-2501`):** "covered" now includes the custom, and "expected" now means "not a holiday in DanishCalendar". The S136/S138 history is cut down to the one sentence that is still true.
- **Base `:2503-2504`:** the "static reference data" remark is gone.
- **Base `:2517-2519`:** now says a customary day is not subtracted; step 4b may count it as covered.
- **Base `:2564`:** reworded to match the new calendar.
- **`frontend/e2e/helpers/dates.ts:146-158`:** not edited (R-D33, your merge item).
  - The remark at `:150-153` becomes false at this merge.
  - The test helper itself is still safe: `monthWeekdays` returns every weekday, more days than the check expects.

## Facts I expect to move (for TASK-15023-T; all Docker, CI-pending)
1. **The eight helpers that query the table fail** with "relation does not exist" (42P01), along with every fact that calls them:
   - `SelfApprovalGuardTests.cs:530`;
   - `SendCommandMatrixFixture.cs:137`, used across the send-command matrix classes;
   - `SendConcurrencyTests.cs:122`;
   - `LeaverHrOnlySupport.cs:236`, used by four Leaver test classes;
   - `AllocationGateTests.cs:365`;
   - `AllocationPredicateCharacterizationTests.cs:460`;
   - `SendCheckIntervalOnlyTests.cs:156`;
   - `OrganisationDriftGuardRoutesTests.cs:925`.

   All of them guard March 2026, October 2026 or 4 May 2026. There the calendar and the old rows agree, so once re-pointed at `DanishCalendar` the facts should pass again.
2. **No existing fact sends a June 2024–2026 month with an empty weekday 5 June.** The June 2026 sends set a one-day employment window, so 5 June falls outside it:
   - `SkemaCellClearTests.cs:539`, `:561`;
   - `SkemaCellClearRaceTests.cs:74`.
3. **No existing fact sends a month outside 2024–2026 that holds a weekday holiday.**
4. **The demo load (CI only).**
   - In a demo June, 5 June becomes an expected workday, and the generator still skips it (`DanishHolidays.cs:69`).
   - The demo seeds a whole paid `GIVEN_TO_ALL` 5 June custom for every organisation, valid from 1 January of the activity year (`ConfigStageSeed.cs:51-75`). The demo has exactly one activity month, so that custom covers it.
   - December is unchanged until TASK-15022.
   - So the demo should still load with this stack merged first, consistent with R-D31.
5. **Cases AC-2.21 should reach:**
   - 5 June 2026 empty with no custom: 422;
   - the same day with a whole paid `GIVEN_TO_ALL` custom: 200;
   - each "never covered" case;
   - a voided custom, and a custom stored on a MAO;
   - a mid-month transfer;
   - no profile, and a record gap: 422, never 500;
   - an empty weekday holiday outside 2024–2026: accepted.

   Candidate mutations:
   - drop step 4b;
   - set `IsVoided: false`;
   - use `user.PrimaryOrgId` instead of the dated organisation;
   - remove the `catch`;
   - drop the `Part` condition.

## Censuses
- **`danish_public_holidays`:** 19 hits at base, 14 after.
  - Gone (mine): `src` 1 and `docker` 4. `git grep -- src docker` now prints nothing.
  - Unchanged, `tests` 10: the eight helpers (TASK-15023-T's) and two DemoSeed remarks (TASK-15022-T's). The DemoSeed tests use copied arrays rather than reading `init.sql`, so they stay green.
  - Unchanged, `tools` 3: TASK-15022's.
  - Unchanged, `frontend` 1: R-D33, yours.
- **`SendCommandServices(`:** 3 hits, all mine: the record and its two constructions.
- **`CustomaryDayPrecedence.Select`:** 8 hits.
  - Two are calls: payroll's (`PeriodCalculationService.cs:1449`) and mine (`ApprovalEndpoints.cs:2269`).
  - Six are doc mentions: two of mine, four unchanged.

## Measured
| Run | Result |
|---|---|
| Full build (`--no-incremental`, `-m:2`) | 0 errors, 146 warnings (baseline 146); none in `ApprovalEndpoints.cs` |
| Unit | 2114 / 2114 |
| DemoSeed | 180 / 180 |
| Regression `Category!=Docker` | 186 / 186, lock census at 21 / 3 |
| GOLDEN-CHECK | prints nothing |

## Brief contradictions
- **(a) The "no lock" comparison.** The brief says my reads take no lock, "as the projection reads already in the send do". That is true. But the reasoning behind those lines (the `employee-` lock holds off the writers of what the send reads) does not hold for the customs writers. The code comment says what is true, and the limit is shortcut 2.
- **(a) Line numbers:** every base line number in the brief matched the code at `7c5a8e4c`.
- **(b) Required behaviour:** none.

## Declared deviations
- To deliver the services I also edited three things just outside the brief's named lines, all in `ApprovalEndpoints.cs`:
  - the two adapters' parameter lists;
  - one `using` directive;
  - the two new private methods, placed beside `IsWholeCalendarMonth` rather than inside the (5d) block.

## Not built / not checked
- **Not built:**
  - RQ-h's empty closure day (TASK-15051);
  - a log line for a record gap at the send check;
  - batching the dated-profile reads;
  - a pay-inputs lock on the send.
- **CI-pending:** every Docker fact, including AC-2.21, the eight re-pointed helpers and the demo load. The local PostgreSQL step (`init.sql`, then `99-demo-seed.sql`) is yours.
- **Not checked:**
  - whether every demo employee has a dated record covering 5 June and 24 December (a gap would refuse that demo send by name);
  - what happens to an already-sent month when a custom changes later.
- **Docs for you:** `db-schema.md`. ADR-043 D9 still describes the table and the send check (`:467-470`, `:491`).

## Found, not fixed
- **`src/SharedKernel/StatsTid.SharedKernel/Exceptions/EmployeeProfileNotFoundException.cs:3-9`.** The comment says the resolver never throws this exception and that it maps to a 500. In fact `EmploymentProfileResolver.cs:245` and `:279` throw it, and callers catch it by name. Severity Low; outside my scope.
- **`tools/StatsTid.DemoSeed/Generation/DanishHolidays.cs:69` still lists Grundlovsdag.** By its own reasoning at `:19-23`, an uncovered weekday 5 June would now break a generated month. Today the demo's custom always covers it. TASK-15022's move to `DanishCalendar` closes this.

## Shortcuts taken
1. **`ApprovalEndpoints.cs:2240`:** one dated-profile resolution (two reads) per uncovered day, while the send holds its `employee-` lock.
   - Trigger: send latency measured as a problem.
   - Severity: Low.
   - The code carries a `shortcut(pending)` comment.
2. **`ApprovalEndpoints.cs:2267`:** the customs read is not serialized with the customs writers, so a custom withdrawn while a send is in flight can still cover that send's day.
   - Trigger: the next time the send's lock order is opened.
   - Severity: Low.
   - The code carries a `shortcut(pending)` comment.

## Gate results
1. Build: 0 errors, 146 warnings (against 146).
2. Unit, DemoSeed and Regression `Category!=Docker`: all green. The lock census is unchanged at 21 exclusive / 3 shared.
3. GOLDEN-CHECK: empty.
4. Censuses: classified above.
5. Local PostgreSQL step: yours.

The same report is saved at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15023-report.md`.

reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS

Step 5a with the security review, TASK-15706 parts A and B, `git diff b54e7742 7b501736` without docs and `.claude`. I read the commit, not the worktree, and ran nothing. Rulings 33 to 36 and the three reports were read. The ten red tests for part C were not judged.
- **Code:** APPROVED-WITH-WARNINGS (0 BLOCKER, 1 WARNING, 7 NOTE).
- **Security:** APPROVED (0 BLOCKER, 0 WARNING, 4 NOTE).

**What holds (checked in the commit).**
- **1. Rule and states.** `StateOf` gives every row of REF's table, and a withdrawn claim covers no debt. The remainder is rounded half-to-even before its sign is read, so −0.005 is no debt and −0.006 is 0.01, and it is tested on the list, the decision and the employee's page. The three numbers survive the trip unchanged: unscaled `DECIMAL` columns, `GetDecimal`, a JSON number, a `decimal` compare, and unscaled `NUMERIC` in the new table.
- **2. Reader.**
  - **Years and people:** the SQL picks `used + pending_used_delta > carryover_in`, plus every year with a decision, and only years that ended on or before Copenhagen's today.
  - **Leaving year and reversed rows:** a leaving year with an active TERMINATION row is left out unless a decision exists; a reversed row lets the year back in.
  - **The shortcut is a true lower bound.** It uses the same `AccrualMath.EarnedToDate`, the same hire date and last day as the valuation, and the lowest quota of every config row. Earning never falls when the quota rises, and a non-monthly config credits the full quota, which is more. A changed agreement or a part year cannot break it. A year with a decision is never set aside.
  - **Errors** are caught per person, each in its own transaction.
- **3. Decision.** The checks run in the plan's order. The person's lock is the first statement, the organisation is re-checked under it, and the version, the numbers and the waiver are all read after it. Row, audit row, event and audit projection are in one transaction; every refusal leaves without a commit.
- **4. Settlement service.** The one behavioural change is in `SettleLeaverDeferredDispositionAsync`, behind `disposable == 0`. No other settlement path reads the new flag. The four `throw` sites only change the exception's type.
- **6. Tests.** The two old asserts had to name the subclass because `Assert.ThrowsAsync` wants the exact type; they are stricter, not weaker. The report's 24 deliberate errors match the tests I opened (criteria 2, 6, 8, 25).

WARNING C1: A hire-date change is shown as a "latest correction" on years it cannot have touched
In plain words: Any change of a person's hire date is listed on every one of their debt cases, even a year that began long after both the old and the new date.
Invariant / Trade-off: Domain correctness of the hint HR chooses the cause from; REF says "StatsTid suggests no cause".
Location: `src/Infrastructure/StatsTid.Infrastructure/VacationDebtReader.cs`, `CorrectionsSql` (the `EmployeeEmploymentStartDateSet` branch has no year condition; the recalculation branch has one).
Concrete case: Jonas was hired in 2015. In October 2026 HR corrects 1 March 2015 to 1 April 2015. He owes 2 days for 2025/26 because days were registered late. The row says "Seneste rettelse: ansættelsesdato, 12-10-2026". HR picks "en fejl eller en senere rettelse" and writes the hire date as the reason, which is wrong. It also takes one of the three places from a recalculation that is the real cause.
Fix: Keep the event only when the later of the old and the new date is after the year's first day. The dates stay inside the query. Add the case to criterion 25's test.
If we skip it: The record of why a debt arose can point at a correction that had nothing to do with it.

NOTES, code
- N1: corrections are read from `events`, which the outbox publisher fills after the commit (`Outbox/OutboxPublisher.cs:384`). Until it has run, a new case says "StatsTid kan ikke se, hvad der har ændret tallet". Say so in the reader's comment, or read the outbox as well.
- N2: the shortcut's gain depends on the lowest quota being the normal one; today every vacation row is 25. One new agreement with a lower quota, or a draft row at 0, sends the list back toward 9 seconds without any test going red, because the timing test seeds its own rows. Record this beside F17.
- N3: a withdrawal may send another cause than the stored one; the plan says it "sends the stored cause again". Either refuse a changed cause on `WITHDRAWN`, or say it is allowed.
- N4: `noLiveRules` is passed on as `deferredDisposition: true`, which also sets the snapshot's review mark on a read-only snapshot. Harmless today; a separate argument would stop the two meanings from drifting.
- N5 (unproven): for a leaving year the reader values "taken" from the balance, the close from the registered days up to the last day. They agree as long as nothing is registered after the last day, which the end-date guard enforces. Evidence needed: a test with a leaving year on both lists (criterion 23 in part C can carry it).
- N6: when nothing is owed, the 422 says "No days are owed for this vacation year, or it has not ended" also for a leaving year that the review list carries. A screen cannot tell the three apart. Fine for now, since no screen sends it.
- N7: CI must confirm the Docker-tagged classes; the report ran them on a local database only.

NOTES, security
- S1: scope and floor are right for both calls.
  - The list takes only organisations where the caller is HR, and every later read (decisions, corrections, "could not be worked out") is keyed on those people.
  - The decision checks the HR scope with leavers included, then own case, before anything is read.
  - An unknown person gets 403, the same answer as a person outside one's scope.
  - A person who is HR in A and leader in B is tested.
- S2: the reason has one path: request, row, audit table, and the answer to HR in scope. It is null on HR's list in the reader's own case. It is not in the event, the audit projection, an error or a log line; the test `Decision_WritesAllFour_ReasonStaysInTheTables` pins it.
- S3: the reason has no length limit. Add one (for example 2,000 characters, 422 above it). All SQL is parameterised; I found no place where input is built into a statement.
- S4: the 412 answer carries the stored version and the 422 the days owed. Both go only to HR who passed the scope check, so nothing new is learned. The log line for a year that cannot be worked out carries the exception text with employment dates, which is right for a log and is kept out of the answer.

Files:
- `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\VacationDebtReader.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\VacationDebtEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\VacationSettlementService.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\SharedKernel\StatsTid.SharedKernel\Calendar\VacationDebt.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s159\reports\15706b.md`

Model: claude-fable-5-2. Only lens this cycle; Codex has not reviewed.

reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS

Step 0b plan review, TASK-15706, cycle 1, on `PLAN-15706.md` draft 1 with `REFINEMENT-15706-r3.md` and rulings 29 to 31. Code was read, not run. Counts: 0 BLOCKER, 3 WARNING, 9 NOTE.

**Cycle 2, one line each.**
- **Closed in r3:** W7 (hand-over ruled both ways, criterion 23), N1 (criteria 9 and 24, no event in 6, numbers stored as read), N2, N3, N5, N6.
- **N4:** closed by ruling 29b and Risk 6; I still could not check the PAV sentence myself.
- **W8, N8 to N11:** these belong to the research, not r3. Ruling 30 corrects the claim and Risk 1 names the leaver. I did not re-open QUAL-383 or the dossier header this cycle.

**What holds (checked in code).**
- **Column types:** `used`, `carryover_in` and `pending_used_delta` are unscaled `DECIMAL` (`docker/postgres/init.sql:1883-1888`). Booked days are stored at four decimals (`:2143`), so the three numbers survive the trip through JSON and back.
- **Locks:** the waiver, the hire-date correction, bookings, profile changes and the settlement all take `EmployeeConsumptionLock` (`E/VacationSettlementEndpoints.cs:476`, `E/EmploymentDateEndpoints.cs:222`, `E/SkemaEndpoints.cs:2797`). A decision under the same lock cannot interleave with them into a wrong state. A change of an agreement's vacation rules takes no such lock, but it only makes the case come back as "changed".
- **Status order:** 403, 428, 422, then 404/409 under the lock, then 412, matches the neighbour (`:420-492`).
- **Mapper and registrations** are where the plan says (`I/AuditMappers/`, `Program.cs:406-407`).
- **Dates in tests:** a controllable clock exists (`Program.cs:524`), so criteria 2 and 7 can be tested.

WARNING P1: `corrections[]` has no criterion
In plain words: The list of "latest corrections" needs two event reads per row and has four rules of its own, but no criterion tests it.
Invariant / Trade-off: Auditability of the plan; "a field without a criterion".
Location: plan line 76; REF's texts "Seneste rettelse" and "StatsTid kan ikke se, hvad der har ændret tallet".
Concrete case: Its rules are at most three, newest first, the day the correction was made, and "a first hire date is no correction". The builder returns the hire date itself in `on`. No test is red, and for a leaver the field then carries an employment date the security review is told to keep out.
Fix: Add a criterion to REF and give it to T. Example 1 gives one `HIRE_DATE` entry dated 12-10-2026; a person with only a first hire date gets none; four recalculations give three. Otherwise cut the field now; it is already second on the cut list.
If we skip it: The one part of the list that reads event history ships untested.

WARNING P2: The speed remedy can drop a decided case, and has no second step
In plain words: Setting aside "whoever cannot owe anything" is right for people without a decision. It is wrong for a year where a claim stands and the debt is now 0.
Invariant / Trade-off: Domain correctness (criterion 5).
Location: plan line 142.
Concrete case: Mette's 3.01 days are claimed, then her vacation becomes sick days. She has taken no more than the lowest earning, so the remedy skips her, and "the claim must be withdrawn" never shows. That is cycle-1 W3(b) again by another route.
Fix: State that a person-year with a decision is never set aside, and that the screen calls `VacationDebt.DaysOwed(lowest earning, brought in, taken) == 0` and writes no inequality of its own. "Lowest quota" must cover every dated row of every agreement and OK version. Say what happens if 2 seconds still fails: stop and ask, not a second remedy by the builder.
If we skip it: The remedy, built late and under time pressure, undoes a criterion that is green before it.

WARNING P3: Two things are in the plan but not in REF, which "wins over this plan"
In plain words: The plan invents a text and a status code that REF does not have, so the word-for-word text check at Step 5a has nothing to check them against.
Invariant / Trade-off: Architectural integrity of the contract.
Location: plan line 79 ("Dagene kunne ikke beregnes. Kontakt en administrator." for `OTHER`); line 88 (428; REF names only 403, 409, 412, 422).
Concrete case: D builds the `OTHER` text from the plan. The reviewer checks texts against REF, finds no such row, and either passes an unreviewed Danish text or fails a correct one. T writes criterion 11 for a missing header and expects 412 or 428 by guess.
Fix: Add the `OTHER` text and the 428 row to REF (a revision note is enough), or have the plan say "additions to REF" in one list.
If we skip it: Small, but it is exactly where three agents working side by side will disagree.

NOTES
- N1: name the parts the builder would otherwise look up: `EmployeeConsumptionLock.AcquireAsync` for the PUT, and `EtagHeaderHelper.TryParseIfMatchOrIfNoneMatchStar` for the header. `TryParseIfMatch`, which the neighbour uses, rejects `If-None-Match: *` (`Helpers/EtagHeaderHelper.cs:62`, `:131`).
- N2: `VacationDebtReader` must take the `TimeProvider`. Otherwise criteria 2 and 7 cannot be made red or green by date.
- N3: the rule's tests are red on A's thrown exception, not on a wrong number. That is acceptable, but the deliberate-error table is the real proof; keep it mandatory.
- N4: for a leaving year that has both a decision and a TERMINATION row, the debt list shows today's number and the review row the snapshot's. After a correction they can differ. Say which one the review row's sentence names, or show none.
- N5: C changes the balance reader that ADR-033 D6 describes, but the amendment is written "at the end". Write it before C, or put the ruling in C's brief, so the Constraint Validator does not flag C against the old sentence.
- N6: A's worktree is red on `AuditRowBesideEventGuardTests` until the Orchestrator adds the catalogue row at the merge. Say so in A's brief, so the agent does not "fix" it.
- N7 (unproven): the security review of B and C is set on Sonnet, while the routing rule puts review on the newest Fable. Step 5a's two lenses still cover it. Evidence needed: whether `docs/WORKFLOW.md` § Model Routing counts a read-only security review as "review".
- N8: `hasLeft` and `decidedOn` have texts but no criterion; one assertion each in criteria 12 and 18 is enough. The audit table's `new_data` is "NOT NULL unless marked" here but nullable in the model it copies; harmless.
- N9: what I would cut is only what the plan already lists. The two tables, the event, the subclassed "missing" error and the hand-over refusals each have a criterion. The order, one owner per file, the worktrees from a named commit and the records are sound.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s159\PLAN-15706.md`
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s159\refinement\REFINEMENT-15706-r3.md`

Model: claude-fable-5-2. Only lens this cycle; Codex has not reviewed.

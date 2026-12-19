TASK-15091-REPORT

## In plain words

A manager can now tell the engine "for this person, this month, let the flex hours above the cap stand". The engine honours this at the month-end cap test only, as the owner ruled (OQ-W2e-1 = (b)).

- **At that test it removes nothing.** Where hours would have been removed, the month's state is `EXCEPTION` and no cash line is written.
- **Where nothing would have been removed,** the state stays `WITHIN_CAP` or `NO_CAP_CONFIGURED`. The record never claims an exception changed something when it did not.
- **A cap test just before someone leaves** the job or the flex scheme runs exactly as before. Leaving has its own rule (ADR-043 provisional item 8), so an exception can never hold back a 1:1 cash payment that the exit would then forfeit.
- **A half-excepted month is refused.** If the request's pieces disagree about the exception, it is refused with one fixed sentence.
- **A request without the new field** is evaluated exactly as before. The evaluation-model marker therefore stays `monthly-norm-v1`, and every stored month replays unchanged.

## First action

- Worktree `.claude/worktrees/w2e-15091`, branch `s150-15091`. HEAD was `b251e5fa`, the same as local master, so no fast-forward was needed. `git status --short` was empty.
- C: had 5.3 GB free at the start and 5.0 GB at the end.

## Commits (branch `s150-15091`, not merged, not pushed)

- `8a989e8c`: the request side (the member, its mapping, the refusal).
- `26bca01b`: the rule.

## What changed (line numbers at `26bca01b`)

- **`src/RuleEngine/StatsTid.RuleEngine.Api/Contracts/EvaluateTimelineRequest.cs`**
  - :23-31: a new class-remark paragraph.
  - :70-72: the piece's summary.
  - :96-103: the new member.
- **`src/RuleEngine/StatsTid.RuleEngine.Api/Rules/WeeklyTimelineCore.cs`**
  - :26-27 and :43-50: `ResolvedPiece`'s summary and its new member.
  - :92-93 and :101-108: `FlexDay`'s summary, and its new body and member.
  - :409-412: the day's construction.
- **`src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs`**
  - :476-490: the remark.
  - :530: the mapping.
  - :534-545: the refusal.
- **`src/RuleEngine/StatsTid.RuleEngine.Api/Rules/FlexBalanceRule.cs`**
  - :47-54: a new class bullet.
  - :76-78: the comment on the state constants.
  - :83: `CapException = "EXCEPTION"`.
  - :196-199: the caller.
  - :256-270: `CapTest`.
  - :344-348: the `CapState` remark.
- **`src/SharedKernel/StatsTid.SharedKernel/Models/FlexEvaluationResponse.cs`**
  - :58-61: the `CapState` remark, comment lines only (R-D76 grant).

## The member

- **`TimelinePieceRequest.FlexCapException`** is a `bool?`. Null, absent or false means no exception.
- **`ResolvedPiece` and `FlexDay`** each gain `bool FlexCapException { get; init; }`, default false, outside the positional list. `FlexDay` gained a body for it.
  - So the one `new FlexDay(…)` and all 25 `new ResolvedPiece(…)` constructions compile unchanged.
- **It is mapped** at `RuleRegistry.cs:530` as `piece.FlexCapException == true`.
- **It is copied onto each in-period day** at `WeeklyTimelineCore.cs:409-412`. The cap test reads it from its stretch's last day (`FlexBalanceRule.cs:198`).
  - Context days never become `FlexDay`s, so a context piece's value is never read.
- **For TASK-15061:** the member is `FlexCapException` and the wire key is `flexCapException`.
  - Payroll sends its pieces as camelCase JSON.
  - The engine sets no custom JSON options, so the web defaults bind the key.

## The rule as built (R-D73 item 3 via R-D76, OQ-W2e-1 = (b), not the brief's default (a))

The caller sets `honoursException = exitKind is null && <last day>.FlexCapException`. An exit kind of null means the test is the month-end test.

**What the test does:**
- **`CapTest(balance, config, honoursException)`** checks, in order:
  1. no plus cap: `NO_CAP_CONFIGURED`;
  2. at or below the cap: `WITHIN_CAP`;
  3. above the cap with `honoursException` set: `(0, EXCEPTION)`;
  4. otherwise: forfeited, or paid 1:1 if configured.
- **So W2e-8 holds by the order of the checks.** A cap test can only say `EXCEPTION` where it would have removed hours.
- **No `FLEX_PAYOUT` line is written under `EXCEPTION`.** A line is written only when the state is `PAID_1_1`.
- **A test before an exit** gets `honoursException` = false, so it runs exactly as today.

**Unchanged:**
- The exit closes the balance to 0.
- The minus-cap breach is still measured at the month-end test.
- `OFF_SCHEME` and "no evaluated day".
- `CheckFlexSettings` is still the first statement of every cap test.
- The identity (closing = opening + delta − removed − forfeited + deficit) still holds.

### Hand-worked figures

All cases use `FlexCases`: HK OK26, June 2026, 7.40 h a weekday. Every line was also checked against the built engine by a probe outside the repository, and all matched (`C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\probe15091\probe.fsx`, output `probe.out` beside it).

**1. Month-end test with removal.** Opening 30, +2.00 a day on 1-5 June, so the balance is 40 at the test. Cap 37.

| | State | Removed | Cash line | Closing |
|---|---|---|---|---|
| No exception, forfeit | `FORFEITED` | 3 | none | 37 |
| No exception, `PAY_1_1` | `PAID_1_1` | 3 | 3.00 h, 30 June | 37 |
| Exception, either action | `EXCEPTION` | 0 | none | 40 |

- Identity with the exception: 30 + 10 − 0 = 40.

**2. Month-end test without removal.** The same month, with the exception:
- cap 50: `WITHIN_CAP`, removed 0, closing 40;
- no cap: `NO_CAP_CONFIGURED`, closing 40;
- the minus-cap case (opening −5, delta −10, minus cap 10): `NO_CAP_CONFIGURED`, breach 5, closing −15.

**3. A test before an exit.** Opening 50, cap 37, on the scheme 1-9 June, then off. With or without the exception, the results are the same:
- forfeit: the test removes 13, the exit forfeits 37, closing 0;
- `PAY_1_1`: 13.00 h paid on 9 June, 37 forfeited at the exit, closing 0.
- The same holds when the exit falls on 30 June, and for a leaver with a 17 June cutoff.

**4. A month with an exit and a rejoin.** Opening 50, cap 37, `PAY_1_1`; on 1-9 June, off 10-19, on 20-30; +8.00 a day on 22-26 June.
- **On 9 June:** the test removes 13 and pays it; the exit forfeits 37; the balance is 0.
- **On 30 June:** the balance is 0 + 40 = 40.

| | State | Removed | Cash lines | Closing |
|---|---|---|---|---|
| No exception | `PAID_1_1` | 16 | two: 13 and 3 h | 37 |
| Exception | `EXCEPTION` | 13 | one: 13 h, 9 June | 40 |

- Identity with the exception: 50 + 40 − 13 − 37 + 0 = 40.
- This is the case R-D73 names: a month can say `EXCEPTION` with removed hours above 0.

## The refusal

- **Where:** `RuleRegistry.cs:534-545`, after the A-10 check and before the core runs. It is the last of the route's checks, and the remark that lists them in order (:485-490) now includes it.
- **The sentence, verbatim:** "Every piece holding a day of the period must carry the same FlexCapException."
- **Which pieces are compared:** those with `From <= PeriodEnd && To >= PeriodStart`.
  - Context pieces and pieces wholly after `PeriodEnd` are not compared.
  - An inverted period compares none.
- **How values are compared:** by meaning, true against not true. Null and false both mean no exception.

| Probe case | Result |
|---|---|
| true + null | refused |
| true + false | refused |
| false + null | accepted |
| context piece true, June null | accepted |
| context piece null, June true | accepted, state `EXCEPTION` |

## The marker

`monthly-norm-v1` is unchanged (`WeeklyTimelineCore.cs:254`). Its remark (:201-253) describes each version's arithmetic and names no inputs, so nothing in it became false and it needed no edit.

## The remarks changed

- **In my files:**
  - `FlexBalanceRule.cs`: the new bullet, the "is not built" comment rewritten, `CapTest`'s summary, and `CapState`.
  - `EvaluateTimelineRequest.cs`: the class, the piece, and the new member.
  - `WeeklyTimelineCore.cs`: both records' summaries and their new members.
  - `RuleRegistry.cs`: the `EvaluateTimeline` remark, including its ordered checks.
- **Outside my scope:** `FlexEvaluationResponse.cs`, the `CapState` remark only. The diff shows no non-comment line.
- **Left to their owners, now missing `EXCEPTION`:**
  - `PeriodCalculationResult.cs:47-49`, `PayrollExportGenerated.cs:86` and `RetroactiveCorrectionRequested.cs:107` belong to TASK-15061.
  - `BalanceResponses.cs` belongs to TASK-15060.

## The censuses

**1. The cap states.** 24 hit lines at base (18 + 2 + 4), 31 at tip.
- **Edited, in my files:** 24 lines in `FlexBalanceRule.cs` and 3 in `FlexEvaluationResponse.cs`.
- **Expected and unchanged:** the 4 payroll-side remarks (TASK-15061's).
- `CapTest`'s new `return (0m, CapException)` does not match: the regex is case-sensitive.

**2. `OnFlexScheme`.** 7 hits at base and at tip, the same lines shifted. All unchanged; `FlexCapException` runs beside each. The new member itself appears on 12 lines, all mine, none in tests.

**3. Constructions.** 34 hit lines at base, 35 at tip.
- The extra line is the new remark at `EvaluateTimelineRequest.cs:26`.
- **Edited:** `EvaluateTimelineRequest.cs:26`, `:39` and `:74`; `RuleRegistry.cs:527`; `WeeklyTimelineCore.cs:409`.
- **Unchanged:** `RuleRegistry.cs:364` (the legacy route, default false) and the 28 test lines. All compile.

## The failing tests

None.

## Measured

| Step | Result | Time |
|---|---|---|
| Build | 0 errors, 145 warnings | 2 min 43 s |
| Unit | 2533 passed | 9 s |
| DemoSeed | 203 passed | 4 s |
| Regression (`Category!=Docker`) | 220 passed | 14 s |
| Probe | 25 cases, all matching the hand figures | — |

The diff: 5 files, +96 / −22 lines.

## Brief contradictions

1. **The construction count.**
   - **The brief:** 23 `new ResolvedPiece(` constructions, "2 in `RuleRegistry.cs`, 21 in tests".
   - **The code:** the tests hold 21 lines but 23 constructions, because `ScreenParityTests.cs:216` and `:257` each hold two. That makes 25 in all. The 34-line census count is correct.
2. **The refusal's precedence.**
   - **The brief:** "last of the route's checks … so every existing refusal keeps its precedence".
   - **The code:** that is true for the route's own checks (`RuleRegistry.cs:496-525`). The core's structural checks run after mine (`Timeline.Create`, `WeeklyTimelineCore.cs:473-516`: overlapping pieces, null entries or absences, null `EmployeeId`).
   - **Consequence:** a request that both disagrees on the exception and has, say, overlapping pieces now gets the new sentence instead of "Timeline pieces overlap.". Both are 400 with a fixed sentence.
   - I excluded the inverted period explicitly, so its sentence keeps precedence. Severity low. `Timeline.Create` is outside my authorized lines.
3. **The disk figure.** The brief says 3.6 GB free; the prompt says 5.4 GB, and I measured 5.3 GB.

Every other `file:line` the contract cites matched the code. That includes `Program.cs:127-131` (the route answers the refusal with 400) and `:140-158` (`FlexDays` reaches no response).

## Declared deviations

1. **Rule 2 is (b), per R-D76 and R-D73 item 3**, not the brief's default (a).
2. **The refusal is built as the planner proposed** (accepted in R-D73 item 4): meaning comparison, last of the route's checks, the sentence as drafted.
   - "Holding a day of the period" is applied literally. A piece inside the period but after a leaver's cutoff is compared, although its days are not evaluated.
   - Payroll freezes the cutoff as the end of employment, so it sends no such piece.
3. **The constant is named `CapException`.** Plain `Exception` would shadow `System.Exception` inside the class.

## Not built / not checked

- **Not built:**
  - an exception over a range of months or for a group (W2e-16);
  - an exception on a context piece;
  - any change at an exit (by the owner's answer (b), an exit is unaffected);
  - a count of the hours an exception kept;
  - a route-level fact;
  - any test file (TASK-15091-T writes the facts).
- **Commit `8a989e8c` was not built on its own;** only the tip was. It compiles, and its remarks about the month-end test become true at `26bca01b`.
- **No Docker suite was run.** None was touched.

## Found, not fixed

- **The `EvaluateTimeline` remark is incomplete** (`RuleRegistry.cs:476-495`). It does not say that the core throws `TimelineInputException` for its own structural checks before anything else. This is the precedence point in contradiction 2. Low.
- **Cross-domain needs, already assigned:**
  - TASK-15061 adds `flexCapException` to payroll's piece body (the wire keys are listed in a comment at `PeriodCalculationService.cs:5634`) and rewrites the three payroll-side state remarks.
  - TASK-15060 rewrites `BalanceResponses.cs` and `FlexLedgerReadRepository.cs` per R-D73 item 3.

## Shortcuts taken

None.

## Gate results

| Gate step | Result |
|---|---|
| 1. Build (`-m:2 --no-incremental`, under the lock) | Exit 0. 0 errors, 145 warnings, the baseline; none in a touched file. |
| 2. Unit, DemoSeed, Regression `Category!=Docker` | Exit 0 each. 2533 / 203 / 220 passed, 0 failed. |
| 3. GOLDEN-CHECK against `b251e5fa` | Prints nothing. |
| 4. Scope diff | Prints nothing. `src/SharedKernel` lists only `FlexEvaluationResponse.cs`, comment lines only. |
| 5. Censuses | Every hit classified. |

Every exit status was read from the unpiped command.

The full report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15091-report.md`.
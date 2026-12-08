*Saved verbatim by the Orchestrator on 2026-12-08, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

TASK-15050-T-FIX4-REPORT

**In plain words**
The test that checks the Backend credits an institution's customary day the same way the engine does now also covers institutions that credit paid absence by office hours (08:00–16:00, Monday to Friday). Before, every case ran on the default basis (§ 7 nr. 2), so a Backend that ignored the office-hours setting would have passed. That gap is closed: under office hours a whole paid day must now credit 8.00 hours, not 7.40.

The closure-day check now works in both directions. A stored closure day on a working day must be flagged as a closure day, and nothing else may be. The old one-sided check could not notice a Backend that quietly treated the stored closure shape (no mode) as no custom at all. One mutation proves that gap was real: it stayed green under the old check and is red under the new one.

I also pinned the paid days given to everyone on the working day to hand-worked values, so they are no longer checked against the engine alone.

**Commit**
`a0b83606` on `worktree-agent-aa59245cabc2be51b` (parent `b759a0df`). It changes one file: `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aa59245cabc2be51b\tests\StatsTid.Tests.Unit\Rules\CustomOfTheDayParityTests.cs`. Not merged, not pushed.

**New cases and expected values**
- **The new dimension:** a credit basis, either the default (§ 7 nr. 2) or office hours (`PaidAbsenceCreditBasis = OFFICE_HOURS` plus the 08:00–16:00 window).
- **What office hours covers:** the three parts that can be computed (`WHOLE_DAY`, `HOURS` 3.70, `FROM_TIME` 12:00 with the window), for all 5 kind/mode shapes, 3 days and 2 fractions. That is 90 new cases, so the class now has 210 theory cases plus 1 fact. A clock-time custom with no window is left out under office hours, because that basis always has a window.
- **The hand values** apply to a paid day given to everyone on the working day; every other combination must credit 0:

| Part | Default basis (§ 7 nr. 2) | Office hours | Derivation |
|---|---|---|---|
| `WHOLE_DAY` | 7.40 / 3.70 | **8.00 / 4.00** | Credited as the day planned (ADR-043 D2, D-12.P2). Default: 37 × fraction ÷ 5. Office hours: 480 min × fraction ÷ 60 (D2, provisional item 14). |
| `HOURS` | 3.70 / 1.85 | 3.70 / 1.85 | 3.70 × fraction (D-12.P3, provisional item 15); the basis does not change it. |
| `FROM_TIME` 12:00 | 4.00 / 2.00 | 4.00 / 2.00 | The part of the window after 12:00: 240 min × fraction ÷ 60 (D-12.P3, item 15). |

  Every part fits the day's room of 8.00 × fraction, so the engine's credit is the custom's own hours.
- **The closure check:** the theory now asserts `Assert.Equal(kind == "CLOSURE_DAY" && DanishCalendar.IsWorkingDay(day), backend.IsClosureDay)`.
- **The non-vacuity fact** now requires:
  - 210 cases, 90 of them office hours;
  - at least one office-hours `WHOLE_DAY` case credited exactly 8.00;
  - still exactly 2 cases the engine refuses.

**Mutations** (run in a detached probe worktree at `a0b83606`, each reverted, probe removed)
- **L-20** (`CustomOfTheDay.cs:103` passes `null` as the basis): 3 tests red.
  - Office hours, `WHOLE_DAY`, working day, fraction 1.0: `Expected: 8 Actual: 7,4`.
  - Same at fraction 0.5: `Expected: 4,0 Actual: 3,70`.
  - The non-vacuity fact: `Assert.Contains() Failure: Filter not matched in collection`.
- **L-21** (`case (ClosureDayKind, null): return default;` inserted before the `(ClosureDayKind, _)` arm): 14 tests red. These are every closure day with no mode on the working day: 4 default-basis parts plus 3 office-hours parts, at both fractions. Each fails with `Assert.Equal() Failure: Values differ Expected: True Actual: False`. Under the old one-sided check all 14 would have passed, because both sides credit 0 and no flag was raised.

**Gate** (in the stack's worktree, exit codes read directly)
- Build with `--no-incremental`: exit 0, 0 errors, 145 warnings (same as before).
- Unit: exit 0, 2533/2533 passed (2443 + 90).
- GOLDEN-CHECK against `b759a0df`: no changes.
- Files changed against `b759a0df`: only the test file above. Working tree clean.

**Not built / not checked**
- I did not add closure or on-request shapes as a separate office-hours block; they are already part of the 90 cases.
- No Docker-gated tests were touched or run.

**Shortcuts taken:** none.
**Brief contradictions:** none. `CustomOfTheDay.cs:103` matches the brief.
**Declared deviations:** one addition beyond the brief: the hand-value assertion, which pins the given-to-all working-day credits on both bases and requires 0 everywhere else.
**Found, not fixed:** none.
**Cross-domain needs:** none.

Report appended to `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-T-fix-report.md`. Mutation log: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\t50t-c5-mut.out`.

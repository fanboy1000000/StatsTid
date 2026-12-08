*Saved verbatim by the Orchestrator on 2026-12-08, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

TASK-15050-T-FIX3-REPORT

## In plain words
The Backend (what the Skema screen shows and the save checks) and payroll's engine each decide for themselves which customary days earn hours. Both read the hours from one shared function, but the choice of who earns them is written twice. One new test now asks both sides about the same day in 120 situations and requires the same answer each time. If either side's rule changes alone, the test goes red instead of the screen quietly parting from the payslip. Two deliberately planted Backend mistakes each turn it red, and everything is green otherwise.

## Commit
`43ac757b` on `worktree-agent-aa59245cabc2be51b`, on top of `94517b88`. It adds one file, `tests/StatsTid.Tests.Unit/Rules/CustomOfTheDayParityTests.cs`, a sibling of `ScreenParityTests`. Nothing under `src/**` or `frontend/**` changed.

## The combinations and how each side answered
**How each side is reached:**
- **Engine:** the public path, `WeeklyTimelineCore.Evaluate` over a one-day timeline holding only the custom, as the case-table lane does. `AbsenceRule.CustomHours` is `private` (not `internal`), and the engine gives tests no `InternalsVisibleTo`. Its answer is the day's credits, its norm and its flex delta.
- **Backend:** `CustomOfTheDay.ValueOn`, which answers a credit, a closure flag and a paid-day-off flag.
- With no work, the engine's credit is the custom's own hours: every part here fits inside the planned day.

**The matrix: 5 × 4 × 3 × 2 = 120 theory cases, plus 1 non-vacuity fact (121, kind P, parity).**
- **Kind and mode:**
  - `PAID_DAY_OFF` with `GIVEN_TO_ALL` or `ON_REQUEST`;
  - `CLOSURE_DAY` with `GIVEN_TO_ALL`, `ON_REQUEST`, or no mode. I added the no-mode case because it is the only shape the database stores for a closure day.
- **Part:**
  - `WHOLE_DAY`;
  - `HOURS` (3.70 h);
  - `FROM_TIME` 12:00 with a Monday-Friday window of 08:00-16:00;
  - `FROM_TIME` 12:00 with no window.
- **Day:** Wednesday 10 June 2026 (a working day), Saturday 13 June 2026 (weekend), Thursday 14 May 2026 (Kristi himmelfartsdag).
- **Fraction:** 1.0 and 0.5.

**What each case checks:**
- The engine's credit equals the Backend's.
- The Backend's paid-day-off flag is set exactly when the engine credits the custom.
- The engine has no flags of its own, so each flag is compared with what the engine does with the day.

**How each side answered:**
- **Paid, given to everyone, on the working day:** both sides credit the same hours. At fraction 1.0 and 0.5:
  - `WHOLE_DAY`: 7.40 and 3.70;
  - `HOURS`: 3.70 and 1.85;
  - `FROM_TIME` with the window: 4.00 and 2.00.
- **On request (any part) on the working day:** both credit 0, and the Backend sets no flag.
- **Closure day (any mode or part) on the working day:**
  - the Backend sets `IsClosureDay` with credit 0;
  - the engine credits 0 and keeps the norm, so its delta is minus the norm (−7.40 or −3.70).
- **Weekend day or public holiday, every kind:** both credit 0. The Backend answers "no custom"; the engine plans and norms the day at 0.
- **`FROM_TIME` with no window, paid, given to everyone, on the working day (2 cases):** neither side credits it.
  - The Backend serves it marked as a paid day off, hours null, credit 0 (W2d-4).
  - The engine refuses the day by name with `AgreementConfigRefusedException`: "A customary day from a clock time needs a well-formed office-hours window on its weekday."
  - The same part on request, as a closure, or on a weekend or holiday is credited 0 by both, because both sides answer before they reach the window.
- **Non-vacuity:** all 120 combinations are present; at least one credits above 0, one is a closure, and one is neither; and exactly 2 are refused by the engine.

## The mutations and their red messages
Each ran alone in a detached probe worktree at `43ac757b` and was reverted. The probe's tree was clean before I removed it, and the stack's `src` was never edited.

| Mutation | Change in `CustomOfTheDay.cs` | Red | Message |
|---|---|---|---|
| **15050-T/L-18** | the `(PaidDayOffKind, OnRequestMode)` arm joins the given-to-all arm, so it credits the hours | **8 of 121**: every `ON_REQUEST` combination on the working day (4 parts × 2 fractions) | `Expected: 0 Actual: 7,4` (`WHOLE_DAY`, fraction 1.0) |
| **15050-T/L-19** | the `(ClosureDayKind, _)` arm falls through to the paid computation, so it credits the hours | **25 of 121**: all 24 closure combinations on the working day (3 modes × 4 parts × 2 fractions), plus the non-vacuity fact | `Expected: 0 Actual: 7,4`; non-vacuity: `Assert.Contains() Failure: Filter not matched in collection` (no closure outcome left) |

## The gate
All exit statuses were taken unpiped, at `43ac757b`.
- **Build** (full rebuild): exit 0, 0 errors, 145 warnings.
- **Unit:** exit 0, **2443/2443** = 2322 + 121.
- **GOLDEN-CHECK against `94517b88`:** prints nothing.
- **Files:** only the one new test file changed, and the working tree is clean.

The fix-3 section is appended to `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-T-fix-report.md`.

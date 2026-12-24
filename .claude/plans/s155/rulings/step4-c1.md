# S155, Step 4 cycle 1: rulings (Orchestrator, 2026-12-24)

Codex APPROVED-WITH-WARNINGS (0/6/1). Fable APPROVED-WITH-WARNINGS (0/5/6). Files: `.claude/reviews/S155-REFINEMENT-c1-*.md`.

1. **D1, the default (both).** An authenticated *fallback policy*, whose requirement is met when no route matched. An unknown address
   then answers 404 as today, for GET and POST, and nothing about the audit rule for denied calls changes
   (`PolicyDenialClassifier.cs` is not touched). The table rows on 401 and on extra audit rows fall away. D-4 becomes: unknown address
   without login, GET and POST: the same answer and the same log lines as on `c50530d1` (GUARD).
2. **D-1, the route test (Codex).** A route also fails the test when it allows anonymous access and is not on the exact list of six
   (service, method, address). A matched route with no rule: GET and POST both 401 without login.
3. **D3 (Fable).** Taken out of "answered already". A-18 and P-26 do not cover settlements, and SPRINT-148 left the reversal open. It is
   **Question 3** to the owner: all five doors (recommended), only the reversal, or none. Built as recommended if unanswered: it only
   tightens. The recorded "no self-target exclusion" at `TerminationPayoutRequestEndpoints.cs:78` is named as reversed. The refusal
   gets its own sentence about settlements. Whether one can reach the payout request for oneself today is established first; if not,
   the row is a GUARD, not red first.
4. **B1 (Codex).** The plan states, per role: own month or not decides the path, never the role name. An employee on somebody else's month is
   refused explicitly, whatever reporting lines exist. The payroll lock, version check and state-conditional update stay on both paths;
   the employed-month bound applies to one's own month for every role, as in today's leader path. B-2 gains: missing and stale version,
   an exported month, a state change in between, and an authorised reopening of another's approved month.
5. **A2 and A4 (both).** Every late answer is checked against the month on screen and against its own number: an older answer never
   overwrites a newer one, never opens a dialog and never touches another month. A save answered while a round of reads is out gives a new round.
   A failed re-read never makes a stored save look failed, and never lets a send pass the save gate. Criteria for each, with held reads.
6. **A3 (Codex).** The message separates "not saved" from "put back": a cell where the person typed something newer is not said to be put
   back. Tests: a newer edit, a clear, clock times, and more than five cells.
7. **A1 (both).** Option A is defined as `computeDayDiff`'s whole rule, paid customary days without a registration included. A-2 gets a third
   leg: the engine's flex movement for the same month (precedent `ScreenMonthNormTests`). The month also has an unpaid leave, a part and
   a full customary day, a change of flex membership and a change of agreement in the middle. A day with no known norm: as Skema does. The
   design consult answers: why not the engine's `evaluate-flex`; whether a paid month shows payroll's recorded figure; and a calculation that takes
   several people and a period, so that A5 can use it.
8. **The yearly page explains itself (Fable).** A row or a line shows the absence that is counted.
9. **C1 (Codex).** Not cut: the refusal and the way to clear the row belong together. It leaves the cut list. "Always clear" lifts
   only the project check, not employment, approval or payroll locks. Unknown project and a former organisation's project too.
   Known limit, told to the owner: after a move, hours on the old organisation's projects can be removed but not changed.
10. **15506 goes first (Fable).** One shared seed helper for a real project; 15506 is merged before any task whose tests save hours.
11. **A5 stays out (both).** Registered now, with the overtime figure as an open product question.
12. **B-4.** Trimming and 1000 characters tested; the order against 409 and 428 written down.

**Part-month vacation (QUAL-308)** is not in S155. It is pay law, changes ratified rulings and gets its own refinement
(`part-month-vacation-research.md`, verified in `part-month-vacation-verification.md`).

## After draft 2

- **Ruling 4, amended.** The planner's objection is accepted: the employed-month bound answers only for a person who is switched off, and their own
  month is refused earlier (403). The bound is not added on the own-month path; B-2 pins 403, never 422.
- **Ruling 1, extended.** The default asks whether one of *our* routes was found, so that 405 and 415 stay as today.
- **A-2's third leg** uses `evaluate-timeline`, which can price a month with a change in the middle.

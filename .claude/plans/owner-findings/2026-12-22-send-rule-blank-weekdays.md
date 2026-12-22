# Owner finding and ruling: a month with a blank weekday is blocked from sending (2026-12-22)

**Raised by:** the owner, clicking around the demo on the Docker machine after the S151 early run.
**Ruled by:** the owner, 2026-12-22: **option B**. A blank weekday gives a warning when the month is sent, not a block.
**Status:** NOT registered yet. The other machine's Orchestrator gives it the next free QUAL id, enters the row in
`docs/operations/quality-finding-register.md` and plans it into a sprint. No id is given here, because the register
has rows on branches that this machine has not seen.
**Written at:** `s151-early-run` (`3a38da81`). Line numbers are at that commit. S152's approval unit rewrites parts of
`ApprovalEndpoints.cs`, so check them again before use.

## The finding, in plain language

A month can only be sent when every weekday has something registered on it: a time entry or an absence. The days that
don't count are public holidays, days outside the employment period, and the institution's closure days and paid days
off. A part-timer who always has, say, Fridays off cannot meet that honestly:

- **The system does not know which days a part-timer works.** Part-time is a fraction spread evenly over Monday to
  Friday: a weekday's norm is `weekly × fraction ÷ 5` (`src/SharedKernel/StatsTid.SharedKernel/Calendar/DayNorm.cs:46-47`;
  owner ruling Q2 = A, 2026-10-01). To the system, a 0.8 part-timer's Friday is a workday that owes 5.92 h.
- **There is nothing honest to put on the day off.** A 0-hour row cannot be saved
  (`src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:1044-1079`), and none of the 13 absence codes means
  "my day off" (`src/SharedKernel/StatsTid.SharedKernel/Models/AbsenceEntry.cs:35-56`).
- So the month cannot be sent. The only ways round it are hours or an absence that did not happen.

**The rule is our own design choice, with no requirement behind it.** `SYSTEM_TARGET.md` asks for no registration on
every day. The agreement's norm is monthly, and how the hours fall across days and weeks does not matter (PAV 19.2.4.1;
`docs/references/overtime-flex-model-research.md`, V1). Since ADR-043 D1 a blank weekday is not lost either: it counts
as hours not worked, so the month's flex balance shows it.

**What the rule protects:** a forgotten day. If someone is sick or on vacation and forgets to register it, then without
a prompt they lose flex hours instead of using a sick or vacation day, and the vacation balance is wrong.

## The ruling: option B, a warning instead of a block

When a month with blank weekdays is sent, the employee sees the days listed and can send anyway with one click.
Suggested wording, final wording per UX: *"Du har ikke registreret noget på fre 6., fre 13., fre 20. og fre 27. Send
alligevel?"*

**Options the owner saw and did not choose:** (A) remove the rule, with no prompt at all; (C) keep the block for
full-timers only; (D) block only a completely empty week; B + D combined; and a dated work pattern (working weekdays)
on the employee profile, which the owner judged to be unnecessary complexity for this problem.

## What stays as it is

- **The month-outside-employment refusal** (`month_outside_employment_period`, `ApprovalEndpoints.cs:2647-2664`) is a
  different rule and stays a block.
- **The allocation gate** (5e, `ApprovalEndpoints.cs:2703` onward) stays a block. A blank day has 0 worked and 0
  allocated hours, so it never fails that gate.
- **The day list itself** is still worked out as today, including the customary-day step 4b
  (`WithoutCustomCoveredDaysAsync`, `:2242`, called at `:2687`), so the warning never lists a closure day or a paid day off.

## Today's code it touches (a starting census, not a plan)

- **Server:** the coverage step (5d), `ApprovalEndpoints.cs:2588-2701`, which today answers 422 with
  `{ error, message, missingDays, coveredDays, totalWorkdays }`.
- **Page:** `frontend/src/hooks/useSkema.ts:127-132` and `:200-216` (the `coverage` error kind) and
  `frontend/src/pages/SkemaPage.tsx:171-174` (today's error text).
- **Tests that assert the 422 today:** in `tests/StatsTid.Tests.Regression/`, `Approval/SendCheckCalendarTestBase.cs`,
  `Approval/SendCheckCalendarTests.cs`, `Approval/SendCommandBehaviourTests.cs`, `Approval/SendCommandMatrixFixture.cs`,
  `Approval/SendCommandTerminatedSubjectTests.cs` and `Outbox/AllocationPredicateCharacterizationTests.cs`.
- **Read-side flag:** `ApprovalEndpoints.cs:1478-1484`. The roster's `hasWarning` already does not mirror the coverage
  arm ("false ≠ sendable"). Check whether that comment and the flag still hold once coverage is no longer a block.

## Open for the refinement (not ruled by the owner)

1. **How "send anyway" reaches the server.** One shape that keeps today's contract: a send without acknowledgement
   still answers 422 with the list, the page shows the confirm step, and the page then sends again with an explicit
   acknowledgement, such as the dates it showed. So an old client cannot skip the warning by accident.
2. **Auditability (an invariant):** whether the send's event or audit row records that the employee was warned and
   which blank days they accepted.
3. **Whether the leader sees the blank days** on the approval view.
4. **The order with S152:** S152's approval unit changes the send path, so this change follows it or goes into it.

## Not fixed by this ruling (left as today)

Two smaller part-timer effects have the same cause, the even spread over five weekdays. They stay parked as ADR-043
provisional item 20, an expert question:

- A sick or vacation day on a long day is credited the spread figure, for example 5.92 h instead of 7.4 h
  (`src/SharedKernel/StatsTid.SharedKernel/Calendar/PlannedHours.cs:7-9`).
- A public holiday on a regular day off still lowers the norm (V1's exception).

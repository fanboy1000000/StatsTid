# S154: rulings on the plan's draft 1

2026-12-23.

1. **The bulk import records what an ordinary change records:** the closed line and the new line for a person who already had a manager, the new line for one who had none, plus the summary row. This replaces "one row per moved person" (`refinement-r1.md`, 2). Unchanged persons get none.
2. **A day with recorded hours is never blank,** also when the hours have no project. This narrows `step4-c1.md`, 9: blank means 0 clock hours, 0 hours in time entries of any kind, and no absence. The dialog says "nothing registered", which would be untrue, and payroll counts those hours. So `SendCommandBehaviourTests:92` stays as it is.
3. **A cancelled request** has an empty status in the access log, as drafted (K4).

## While the tests were written (2026-12-23)

- **A month that leaves the flex scheme.** Payroll counts the blank day in the month's movement, records it as an exit deficit and closes the balance at 0 (`FlexBalanceRule.cs:189-223`). `hoursUnderNorm` still counts it: it says how far the month is under the norm, not what is taken from a balance. A-11's parity is therefore with the month's movement.
- **Unknown organisation** when a project is created: 403, as today (K2, draft 2c).
- **Unreadable request:** logged with the status the caller got (K4, draft 2d).
- **An empty `from=` or `to=`** is not a date: 400 (K3).
- **The guard's limit** (15406-T) is accepted: it reads source text and does not follow which events reach a shared helper.

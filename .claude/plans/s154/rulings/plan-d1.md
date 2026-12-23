# S154: rulings on the plan's draft 1

2026-12-23.

1. **The bulk import records what an ordinary change records:** the closed line and the new line for a person who already had a manager, the new line for one who had none, plus the summary row. This replaces "one row per moved person" (`refinement-r1.md`, 2). Unchanged persons get none.
2. **A day with recorded hours is never blank,** also when the hours have no project. This narrows `step4-c1.md`, 9: blank means 0 clock hours, 0 hours in time entries of any kind, and no absence. The dialog says "nothing registered", which would be untrue, and payroll counts those hours. So `SendCommandBehaviourTests:92` stays as it is.
3. **A cancelled request** has an empty status in the access log, as drafted (K4).

# S151 W3 — the Orchestrator's rulings at dispatch (2026-12-21)

On `.claude/plans/s151/W3-brief-report.md`. TASK-15116's brief carries this block at its end.

- **The drafter's three corrections to the plan are accepted:**
  - AC-2's "the audit log shows that person as the sender" is read from the request log table `audit_log`
    (`docker/postgres/init.sql:366`), read-only from the database. The event audit (`GET /api/admin/audit`) has no row
    for project-hours or work-time saves.
  - The "is the demo loaded?" check reads Dorte's registered work time, not an `approval_periods` row, which her
    guaranteed unsent month does not write.
  - Every start-state repair (reopen, send, reject) goes through the API with real logins, since the leader's screen
    offers no reopen for a sent month.
- **Q-1 — the own-answers group runs three times on this machine, each with zero retries: yes.** That is the evidence for
  TASK-15114 c1 N-3 (unproven: the tab-lock handover may show the second-tab notice in the only tab). A notice seen in
  any run is a finding, reported with the run, never retried away.
- **Q-2 — every own-answers test gets its own named deliberate break, shown red: yes** (as F-W6 reads), not only MB-1's
  two late-401 tests.
- **Q-3 — if the panel's fixed strip covers a control a test presses (for example "Godkend måned"): report it, do not
  edit the panel's CSS or code** (TASK-15114's files). Probe it here first, as the brief says. The Orchestrator then
  dispatches the fix as a fallout task (TASK-15118, told: the owner's fix-now rule). Until then, no test works around it
  by scrolling or forcing a click.
- **Bases:** TASK-15116 starts from local master after the 15115 stack has merged, and merges master again before its
  gate.
- **The junction, reports path and build lock** are as in the W2 rulings (`rulings/w2-dispatch.md`).

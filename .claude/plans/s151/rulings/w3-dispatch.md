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

## Addendum at dispatch, after the 15115 stack merged (2026-12-21)

- **Base: local master `163b534e` or later.** The 15115 stack went through two fix-ups after the brief was drafted, so
  every `loginKeeper.ts` / `requestRecord.ts` line the brief cites "at `b36c2882`" has moved; the code governs. Two
  behaviours are new since the brief:
  - **The renewal has a 15 s deadline:** a login request that never answers becomes "Login kunne ikke fornyes" with
    "Prøv igen".
  - **A renewal follows the exact stored login:** after "Log ud" and a new login, even as the same person, an old
    renewal's answer is dropped and the work held before "Log ud" fails.
- **One own-answers case added: a renewal that never answers.** The login route is never answered. Within 20 s of the
  hold:
  - the page shows "Login kunne ikke fornyes" with "Prøv igen";
  - the typed value is still on screen and the page stays locked.

  Pressing "Prøv igen" with the login route now answering saves the value as the same person. This is the real-browser
  evidence for the deadline, which TASK-15115's fix-up 1 declared unchecked in a browser. Its own named break: the
  deadline timer removed.
- **One own-answers late-401 case added through the second request function, `apiFetchWithEtag`** (Fable c1 N-6 on
  TASK-15115). Use any page a cast member reaches that loads through it, for example an admin page whose hook calls it
  (`frontend/src/hooks/useReportingLines.ts`, `useAdmin.ts`); name the page and the request in the report.
  - A 401 to a replaced login on that request ends no session and does not reload.
  - The request is resent once with the same person's new login.
  - Its own named break: the guard off (MR-2's form).
- **TASK-15115 c1 Fable N-5 (unproven) is closed, not carried.** The order is: a 401 to the still-stored login while
  its renewal is in flight. It takes the product path, and that is what r11 (e) prescribes ("a 401 to the login now
  stored is handled exactly as today"). The shortcut at `loginKeeper.ts:33` states it as a limit. A constructed browser
  test could only restate that, so no case is owed.

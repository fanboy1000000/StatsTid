# ADR-012 — Two-Step Approval Flow (Employee → Manager)

> **Corrected S158, 2026-12-24, TASK-15805 (QUAL-329) to what is built:** who may take back or reopen a month, what happens to a rejected month, who may decide by organisation, and where the lock applies. The context is left as it was written.

| Field | Value |
|-------|-------|
| **ID** | ADR-012 |
| **Category** | decision |
| **Status** | approved |
| **Sprint** | S9 |
| **Domains** | Backend, Infrastructure, Frontend |
| **Tags** | approval, workflow, state-machine, period, two-step |

## Context

Sprint 7 introduced a single-step approval workflow: DRAFT → SUBMITTED → APPROVED | REJECTED. Sprint 9 requires a two-step flow where the employee self-approves before the manager reviews, with calendar-based deadlines.

## Decision

Replace the single-step approval with a two-step state machine:

```
DRAFT → EMPLOYEE_APPROVED → APPROVED
                          → REJECTED → EMPLOYEE_APPROVED (edited while REJECTED, sent again)
EMPLOYEE_APPROVED → DRAFT (its owner takes it back, or a manager or HR reopens it)
APPROVED → DRAFT (a manager or HR reopens it, never its owner; not after export to payroll)
```

*(Diagram and table corrected S158, 2026-12-24, TASK-15805, QUAL-329, to what the code does: `ApprovalEndpoints.cs`, the `/send` and `/reopen` routes. They said that only a manager could reopen, only a sent month, and that saving turned a rejected month into DRAFT.)*

### State Transitions

| From | To | Actor | Action |
|------|----|-------|--------|
| DRAFT, or SUBMITTED on old rows | EMPLOYEE_APPROVED | The month's owner, in any role, or HR on the owner's behalf | Send (`POST /api/approval/send`; on an existing month also `POST /api/approval/{id}/employee-approve`) |
| EMPLOYEE_APPROVED | APPROVED | The assigned approver or their stand-in, the leader of the employee's own unit, or HR | Manager approve (`POST /api/approval/{id}/approve`) |
| EMPLOYEE_APPROVED | REJECTED | The assigned approver or their stand-in, the leader of the employee's own unit, or HR | Manager reject (`POST /api/approval/{id}/reject`) |
| EMPLOYEE_APPROVED | DRAFT | The month's owner, in any role | Take back (`POST /api/approval/{id}/reopen`) |
| EMPLOYEE_APPROVED or APPROVED | DRAFT | The assigned approver or their stand-in, the leader of the employee's own unit, or HR | Reopen (`POST /api/approval/{id}/reopen`). Refused once the month is exported to payroll, and refused for one's own approved month |
| REJECTED | EMPLOYEE_APPROVED | The month's owner, in any role, or HR on the owner's behalf | Send again (`POST /api/approval/send`). The month stays REJECTED while it is edited; saving never changes a status, and a rejected month cannot be reopened |

### Manager-transition authorization (S74 / ADR-027 D13 amendment)

*(Corrected S158, 2026-12-24, TASK-15805: since S94 (ADR-035) a leader may not act by organisation. The rule is: the assigned approver or their stand-in, the leader of the employee's own unit (ADR-038 D4; both in `IsEffectiveApproverOrUnitLeaderAsync`), or LocalHR and above for the employee's organisation. What follows is how it was in S74.)*

The three **manager** transitions (`approve`, `reject`, `reopen` — the Leader+ arm) originally authorized on RBAC org-scope alone (LocalLeader+ whose scope covers the period's org). S74 (ADR-027 D13, owner ruling OQ-3a) adds an **additive OR-branch**: a manager transition is authorized if `(actor's RoleScope covers period.OrgId) OR (actor is the single resolved effective designated approver of the employee, within the same tree_root_org_id, at today)`. This lets a cross-afdeling designated approver (incl. one acting through an approver-owned vikar, ADR-027 D14) act on a report whose org their RBAC scope does not reach — bounded so cross-styrelse remains impossible (ADR-027 D2). The edge OR-branch lives ONLY in the Leader+ arm of `reopen` (its `EmployeeOrAbove`/`isEmployee` split); the **employee** transitions (`employee-approve`, and `submit`) are UNCHANGED — they do NOT inherit edge authority. The existing S50 REQUIRED-mode `428`-confirm-fallback flow is preserved. (Carries a mandatory Step-5a security review; the check-then-act revocation window is a deferred in-lock-hardening follow-up.)

### Deadlines

- **Employee deadline**: Last day of month + 2 calendar days
- **Manager deadline**: Last day of month + 5 calendar days
- Deadlines are set when the employee self-approves and stored on the `approval_periods` row

### Locking Behavior (amended S128 / TASK-12803 — status code; a second endpoint until S148)

- **DRAFT / REJECTED**: Employee can edit Skema cells freely
- **EMPLOYEE_APPROVED / APPROVED**: Skema cells are read-only. Batch save returns **409 Conflict**
  — this line originally said 403; the shipped contract has been 409 since the S127 sweep
  standardized locked-period refusals, and the ADR text lagged (caught by the S128 Step-0b
  external lens). The predicate and the 409 construction site are single-sourced in
  `ApprovalPeriodSaveLock` (S128/TASK-12803, lifted from SkemaEndpoints), and the same lock was
  also enforced on `POST /api/time-entries` until that route was retired in S148; Skema's save is now the only caller (it closed the S127 FU-D1 post-send-drift carry;
  legacy `SUBMITTED` deliberately stays writable per the S127 R6 ruling)
- **Manager reopen (→ DRAFT)**: Unlocks for employee editing again

### Backward Compatibility

- The existing `SUBMITTED` status remains valid in the CHECK constraint for historical data
- `approve` and `reject` endpoints accept both `SUBMITTED` and `EMPLOYEE_APPROVED` as input states
- `GET /api/approval/pending` returns both `SUBMITTED` and `EMPLOYEE_APPROVED` periods

## Alternatives Considered

1. **Three-step flow (DRAFT → SUBMITTED → EMPLOYEE_APPROVED → APPROVED)**: Rejected — adds unnecessary complexity. The employee's self-approval is the submission act.
2. **Reuse SUBMITTED for employee approval**: Rejected — semantically different. SUBMITTED (Sprint 7) meant "sent to manager". EMPLOYEE_APPROVED means "employee certifies correctness".

## Consequences

- `approval_periods` table gains 4 columns: `employee_approved_at`, `employee_approved_by`, `employee_deadline`, `manager_deadline`
- Status CHECK constraint expanded to include `EMPLOYEE_APPROVED`
- New events: `PeriodEmployeeApproved`, `PeriodReopened`
- Frontend Skema page enforces read-only mode based on period status
- ApprovalEndpoints gains 2 new routes (employee-approve, reopen)

## Note 2026-12-23 — a decision is tied to the version the person saw (S152, QUAL-309, QUAL-276)

The two steps are unchanged. Three things are added.

- **Approve, reject and reopen carry the month's version** (`If-Match`). If the month has changed status since the person opened it, the answer is 412 and nothing happens. A send carries no version. How the version works is in ADR-019's note of the same date.
- **Unreadable clock times stop a send and an approval** (422 `work_time_interval_unreadable`, naming the days). Reopen and reject stay possible, so the month can be corrected.
- **`SUBMITTED` is still accepted on old rows but written by nothing.** Saves stay open in that status (S127 R6), so a route that wrote it would let hours change under the approver. A source check, `ApprovalStatusSubmittedGuardTests`, fails if one does.

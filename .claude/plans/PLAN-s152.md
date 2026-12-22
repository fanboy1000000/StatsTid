# PLAN: Sprint 152, the top findings of the whole-project review

*Draft 3, 2026-12-22, by the `planner` (Opus 5.6), for Step 0b cycle 3, which reviews only the passages listed in the revision history. It implements `.claude/refinements/REFINEMENT-s152-review-fixes.md` r6 ("REF") and re-decides nothing in it. AC numbers are REF's. Earlier drafts: `PLAN-s152.d1.md` and `.d2.md`. Rulings: `.claude/plans/s152/rulings/step0b-c1.md` and `step0b-c2.md`. The Orchestrator writes the task briefs from this plan.*

| | |
|---|---|
| **Status** | **FINAL** (draft 3 plus the Orchestrator's cycle-3 edits). Step 0b closed at cycle 3: Codex APPROVED-WITH-WARNINGS 0 / 1 / 1, Fable APPROVED 0 / 0 / 4; the warning and notes are ruled in `.claude/plans/s152/rulings/step0b-c3.md` and written in here |
| **Base commit** | Work starts from branch `s152-review-fixes`, `71b3615c`. It contains S151's code, but S151 is not closed: its candidate K, CI on K, the owner's run and Step 7a are pending (`docs/sprints/SPRINT-151.md:1517-1520`) |
| **Step 7a base** | S151's close commit, which does not exist yet |
| **Orchestrator model** | Opus seat, never switched. Drafts: `planner` (Opus). Review and rulings: `reviewer` and `adjudicator` on Fable, the floor. Implementation by role name: `payroll-integration` and `backend-infrastructure` on Opus; `security`, `ux`, `test-qa`, `constraint-validator`, `trace` on Sonnet (`docs/WORKFLOW.md`, Model Routing). External lens: Codex |
| **Owner rulings** | REF "Open Questions": pay codes back in time only to fill a gap; "7.30" refused; payroll delivery is S153. Standing: reseed, never migrate; fix now or later is told, not asked; both lenses, at most five cycles |
| **Baseline** | S151's final counts, re-measured at the first gate |
| **Size** | 16 implementation tasks and 9 test tasks. One new column and one new route. No new table, event type or service |
| **CI** | 6 runs, plus 1 for mutations that cannot run locally (dropped if none) and 1 in reserve. One run by the owner on the other machine |

## Plain-language summary

The review found places where the system does something other than what the person sees, and says nothing. S152 fixes the most serious:

- **Hours:** "7:30" is no longer saved as 7, and half-typed work periods no longer disappear.
- **Agreements:** publishing no longer ignores unsaved edits, and quotas no longer lock for good.
- **Pay codes:** a pay line without a code stops the month instead of vanishing. A recorded month can always be shown with the codes it had. A missing code can be added back in time.
- **Approval:** a leader approves exactly what they saw, and never sees hours the employee has taken back.
- **Access:** a plain Employee role no longer opens colleagues' data.
- **Arithmetic:** a set of fixed months reveals any change to how pay is calculated.

**How it is built.** First this plan fixes the names and shapes that tests and code must share. Then come the tests that show today's errors, then the server work, and last the screens that S151 also changed.

The approval work is kept on a branch of its own until every part of it is finished. Halfway through, the server demands a version number that the screens do not send yet, so nobody could approve a month. That state never reaches the sprint branch.

## Rules for the build

1. **At most four Claude agents at a time,** each in its own worktree. Builds and tests run one at a time under the build lock.
2. **Each worktree checks its base commit first.** Merged worktrees are removed after each wave, `node_modules` links first.
3. **No behaviour change is merged before CI-1 has been read.** Work may begin in worktrees while it runs.
4. **Tests first.** A `-T` task is written from REF and the "Contracts" section alone, by an agent that has not seen the fix. The implementer continues on that branch, and the pair merges as one. Until then it stays off the sprint branch.
5. **A contract changes only by ruling.** An implementer who cannot meet one reports it and does not adjust the test.
6. **Generated files have one writer.** The Orchestrator regenerates `docs/api/openapi.json` and `frontend/src/lib/api-types.ts` at each merge, and in the same merge adds new fields to frontend test data that no longer type-checks.
7. **Recorded goldens change only in the task named for it,** with the reason in the commit.

## Branches

| Branch | Holds | Ends |
|---|---|---|
| **Sprint branch** `s152-review-fixes` | Only finished pairs. Always green | Becomes K |
| **Baseline** `ci/s152-w0` | Today's code, 15200 and the RED and GUARD **Regression** tests of every `-T` branch | Thrown away after CI-1, never merged |
| **Approval** `s152-approval`, cut from the sprint branch once 15210, 15211 and 15220 are on it | 15212, 15213, 15214, later 15243 | Merged whole |

**The approval branch comes home like this.** After S151 has closed, `master` is merged into the sprint branch, and 15201 with 15241, and 15242, are merged there. The sprint branch is then merged into the approval branch, where 15243 is built. CI-4 runs on the result. If it is green, the sprint branch is moved forward to that same commit, which is K. The branch's own green run and the run on K are therefore one run.

## Contracts

Fixed before any test is written. Names follow the existing code. JSON is camelCase.

### C1. The month's version

- **Column:** `approval_periods.version BIGINT NOT NULL DEFAULT 1`, like the other versioned tables (`init.sql:2386-2390`). Every status change adds 1. Nothing else changes it.
- **Which number to expect:** a first send inserts a `DRAFT` row and then changes its status in the same transaction (`ApprovalEndpoints.cs`, `ExecuteSendAsync`), so a sent month is at 2 or higher. **Tests never assert a fixed number,** only "higher than before" and "the same as the read". `"1"` is always out of date for a month sent through a route, and is used as the stale value.
- **Request header** on approve, reject and reopen: `If-Match: "<version>"`, a quoted number, read by the existing `EtagHeaderHelper.TryParseIfMatch` (ADR-019 D2). The two send routes take no header.
- **Field name.** `version` where the object is the month itself. `periodVersion`, or null when there is no month, where the object is about something else (the pattern of `primaryReportingLineVersion`, `RosterContracts.cs:82`).

| Answer | Field |
|---|---|
| `POST /api/approval/send`, `/{periodId}/employee-approve`, `/approve`, `/reject`, `/reopen` | `version`, plus the header `ETag: "<version>"` |
| `GET /api/approval/pending`, `/by-month`, `/{employeeId}` | `version` on each item |
| `GET /api/skema/{employeeId}/month` | `approval.version` (`approval` is null without a month, as today) |
| `GET /api/approval/team-overview` | `employees[].periodVersion` |
| `GET /api/approval/{employeeId}/allocation-breakdown` | `periodVersion` |
| `GET /api/compliance/{employeeId}/period` | `periodVersion`. The other members are unchanged. A Backend record carries it, not the shared model the rule engine answers with |
| `GET /api/balance/{employeeId}/summary` | `periodVersion` |
| HR lists `past-deadline`, `leaver-final-month`, `approved-not-exported` | `periodVersion` on each item |

**Refusals on approve, reject and reopen.** **Every check that exists today keeps its place, its status and its body.** Two are added:

- **428** `{ error }` for a missing or malformed header: first of all, before the month is looked up. Only the route's own login and role rule, and a request body that cannot be read, come before it.
- **412** `{ error: "Concurrency precondition failed", expectedVersion, actualVersion, currentState }` for an old version, where `currentState` is the status (ADR-019 D2): **last of all,** after every refusal below.

The tables list today's checks in the code's order (`ApprovalEndpoints.cs`). The first that applies gives the answer. From "In the transaction" on, the checks run after the locks are taken.

**Approve and reject** (role `LeaderOrAbove`)

| # | Check | Answer | Approve | Reject |
|---|---|---|---|---|
| 1 | The month does not exist | 404 | `:382` | `:715` |
| 2 | It is the caller's own month | 403 | `:392` | `:722` |
| 3 | The caller sent it | 403 | `:410` | `:735` |
| 4 | Status is not `SUBMITTED` or `EMPLOYEE_APPROVED` | 409 | `:421` | `:746` |
| 5 | No authority: neither HR in the organisation nor the person's approver | 403 | `:459-467` | `:764-771` |
| 6 | A deactivated employee without an employed day in the month | 422 `month_outside_employment_period` | `:472` | `:776` |
| | **In the transaction** | | | |
| 7 | The employee's organisation has changed | 409 | `:522-532` | `:805-814` |
| 8 | An approver's authority is gone | 403 | `:566` | `:825` |
| 9 | The caller has sent the month in the meantime | 403 | `:607` | `:858` |
| 10 | The status has changed in the meantime | 409 | `:616` | `:867` |
| **new** | **Approve only:** unreadable clock times (C3) | 422 | | - |
| **new** | Old version | 412 | | |

**Reopen, the employee's own way** (the caller's role is exactly `Employee`)

| # | Check | Answer | Line |
|---|---|---|---|
| 1 | The month does not exist | 404 | `:1915` |
| 2 | No access to the person | 403 | `:1932-1934` |
| 3 | The person has left | 403 | `:1950-1959` |
| 4 | Status is not `EMPLOYEE_APPROVED` | **403,** not 409 | `:1961` |
| | **In the transaction** | | |
| 5 | The month has been sent to payroll | 409, `kind: "payroll-locked"` | `:2095-2115` |
| 6 | The status has changed in the meantime | 409 | `:2131` |
| **new** | Old version | 412 | |

**Reopen, the leader's way** (every other role, also for one's own month)

| # | Check | Answer | Line |
|---|---|---|---|
| 1 | The month does not exist | 404 | `:1915` |
| 2 | It is the caller's own month **and it is approved** | 403 | `:1978` |
| 3 | No authority | 403, **before the status is judged** | `:2002-2015` |
| 4 | A deactivated employee without an employed day in the month | 422 `month_outside_employment_period` | `:2019` |
| 5 | Status is not `EMPLOYEE_APPROVED` or `APPROVED` | 409 | `:2024` |
| | **In the transaction** | | |
| 6 | The employee's organisation has changed | 409 | `:2051-2055` |
| 7 | An approver's authority is gone | 403 | `:2058-2066` |
| 8 | The month has been sent to payroll | 409, `kind: "payroll-locked"` | `:2095-2115` |
| 9 | The status has changed in the meantime | 409 | `:2131` |
| **new** | Old version | 412 | |

- **Both ways of reopening allow one's own sent month.** An employee, or an HR user who files their own hours, may take back a month that is not yet approved.
- **The checks after a lost race look at the locked row.** All three actions already hold that lock today: approve and reject through their UPDATE statement (`ApprovalPeriodRepository.cs:1967-1975`), reopen through its own `SELECT … FOR UPDATE` (`ApprovalEndpoints.cs:2084-2089`). Adding the version must not lose it.
- **Two approvals at once:** the loser gets 409 (row 10), because the month is already approved.
- **An approval, then a leader's reopen, with the same version:** the reopen gets 412. Its status rule allows an approved month, so only the version stops it.

### C2. A month that keeps changing

Skema month, compliance and balance summary: 409 `{ error: "month_changing", message: "Måneden er ved at blive ændret. Prøv igen." }` after three tries. The two snapshot reads never give this answer.

**One shared helper** holds the rule, so that it can be proved once: `StatsTid.Backend.Api.Services.StableMonthRead`.

```csharp
Task<StableMonthResult<TStamp, TContent>> RunAsync<TStamp, TContent>(
    Func<CancellationToken, Task<TStamp>> readStamp,
    Func<TStamp, bool> mayRead,
    Func<TStamp, CancellationToken, Task<TContent>> readContent,
    CancellationToken ct)
```

- **The stamp** is everything that decides what may be shown: status and version of the month and, for Skema and compliance, of the neighbouring months. Two stamps are equal when `Equals` says so.
- **One try** is: read the stamp, ask `mayRead`, read the content, read the stamp again. If the two are equal, the content is the answer. If not, the content is dropped and a new try starts with a new stamp.
- **The result** has `Outcome` (`Read`, `NotAllowed` or `Changing`), `Stamp` and `Content`. `Content` is null unless `Outcome` is `Read`. `NotAllowed` becomes today's 403, `Changing` the 409 above.
- **Nothing is reused between tries:** each try reads its own two stamps, so three failed tries read six.

### C3. Clock times

- **Shared parser:** `StatsTid.Backend.Api.Services.WorkClock`, with `bool TryReadInterval(string? start, string? end, out int seconds)` and `decimal DayHours(IEnumerable<(string Start, string End)> intervals)`. The second sums whole seconds and rounds once.
- **Skema month read:** each interval in `workTime` and `boundaryWorkTime` gets `invalid` (true or false, always present). It is true exactly when `TryReadInterval` refuses. `start` and `end` are returned as stored.
- **Save:** 400 `{ error: "work_time_interval_unreadable", date, message }`. A day with no periods at all keeps `skema_work_time_day_empty`.
- **Send and approve:** 422 `{ error: "work_time_interval_unreadable", days: ["yyyy-MM-dd"], message }`. On approve it comes after every check that exists today and before 412 (C1). It runs on the locked row, and in both cases: when the update would succeed (which is then rolled back or not made) and when it is refused only for an old version.

### C4. Pay codes

- **Refused month,** on `/api/payroll/calculate-and-export` and `/recalculate`: 422 `{ success: false, error, kind: "payroll-wage-type-unmapped", unmappedLines: [{ timeType, agreementCode, okVersion, position, uncoveredFrom, uncoveredTo }] }`. The two dates bound the gap the looked-up day falls in, read from the mapping history by payroll's own lookup (general mapping included): `uncoveredFrom` is the first day without a code, or null when no code ever existed before it; `uncoveredTo` is the first day covered again, or null. They are what a gap fill needs. `position` is the one the lookup used, empty when the person has none: without it an administrator could fill the general mapping, and give everyone a code meant for one position. **The segment's own first day is never returned:** it can be a hire date, and ADR-040 D7 keeps employment dates out of error bodies. Each combination appears once, sorted by time type, `position` and `uncoveredFrom`, null first. The body names no employee. The gap is read only when a month is refused.
- **In the proof:** `PlanInputs.WageTypeCodes`, JSON `wageTypeCodes`: a list of `{ segmentStart, timeType, wageType }` (type `FrozenWageTypeCode`), one per segment and time type that produced a line, sorted by date and then time type. A month without lines stores `[]`. The member is left out when null, so older proofs read as "not set", like `membershipTimeline` (`PlanInputs.cs:85-168`).
- **A damaged list** is refused as `replay-manifest-without-frozen-inputs`, before any engine call and so before the marker is compared. Damaged means: two entries for the same segment and time type (also when their codes agree), or an entry where a member is missing or null, or where `timeType` or `wageType` is empty. A date that cannot be read (an empty text included) makes the whole proof unreadable; that is refused as today, "manifest not found", also before any engine call. An entry that no line needs is ignored.
- **The three members of an entry are nullable in the type and must not be marked `[JsonRequired]`.** On the event path a required member that is missing makes the whole proof unreadable, and that is reported as "manifest not found" instead of by name (`PlanInputs.cs:107-115`; `IsComplete`, `PeriodCalculationService.cs:3644`). The check belongs there.
- **Replay refusals,** as `ReplayRefusedException.Reason`: `replay-manifest-without-frozen-inputs` (exists, `ReplayRefusedException.cs:46`) and the new `replay-wage-type-code-missing`.

### C5. Filling a gap: a new route

**`POST /api/admin/wage-type-mappings/gap-fills`,** `GlobalAdminOnly`, no `If-Match`.

**Why not the existing POST?** It refuses every date but today, and that refusal is a protection: a screen that sends yesterday by mistake is stopped, and two tests hold it in place (`WageTypeMappingEndpointTests.cs:196, 349`). If a past date meant "fill", the same mistake would silently write a row back in time. A route of its own makes the intention explicit and leaves today's route unchanged. The price is that its tests cannot be red for the right reason before it exists, so each has a named mutation.

- **Body:** `timeType`, `wageType`, `okVersion`, `agreementCode`, `position` (optional), `description` (optional), `effectiveFrom` (required), `effectiveTo` (optional, the first day **not** covered; left out means open-ended).
- **Answer:** 201 with `ETag: "<version>"` and the mapping's seven members plus `effectiveFrom` and `effectiveTo`. A reopened row keeps its row. Every new, changed or reopened row takes its key's highest version + 1 (ruling 52, QUAL-282), so a version is never used twice.

| Refusal | Answer |
|---|---|
| `effectiveFrom` is today or later; `effectiveTo` is not after `effectiveFrom`, or is after today | 422 `{ error: "gap_fill_dates_invalid", suppliedEffectiveFrom, suppliedEffectiveTo, today, message }` |
| Any day already covered, for a position also by the general mapping. An open-ended fill with anything covered later is included | 409 `{ error: "gap_fill_day_covered", coveredDate, message }`, with the first covered day. Nothing is written |

`effectiveTo` need not go past today: nothing can be mapped from a future date, so a later end would only create a new gap.

- **Events:** `WageTypeMappingCreated` and `WageTypeMappingUpdated` get `EffectiveFrom` and `EffectiveTo` (dates or null), and their audit details `effectiveFrom` and `effectiveTo`. The audit row's `new_data` holds the request, as today, so it carries both dates.
- **Lock:** create, change, delete and fill take one transaction lock per agreement, OK version and time type before they read anything. Losing to an ordinary create gives 409 `gap_fill_day_covered`. An ordinary create that loses keeps its 412.

### C6. Quotas

- **Read flag:** `entitlementsReadOnly` on `GET /api/agreement-configs/{configId}` (exists, `AgreementConfigEndpoints.cs:67-71`). True exactly when the three writes would refuse.
- **Refusal:** 409 `{ error: "entitlements_read_only", activeConfigId, message }`. Today's English sentence is replaced; no test reads it.
- **Number checks** on the agreement's own route: same status and body as the other route (`EntitlementConfigEndpoints.cs:172-175, 200-207`).

## Task ledger

Paths: "EP" is `src/Backend/StatsTid.Backend.Api/Endpoints/`; "PAY" is `src/Integrations/StatsTid.Integrations.Payroll/`; "INF" is `src/Infrastructure/StatsTid.Infrastructure/`; "REG" and "UNIT" are the two test projects. **I** is the internal lens, **C** is Codex. The constraint validator checks every task. "Sprint" and "approval" are the branches above.

### W0: tests first (`test-qa`)

Each task writes its own new files, so any two can run together. All can be built now. RED and GUARD **Regression** tests go to CI-1. GATE tests and all Unit tests are in files of their own and do not.

| Task | What | Criteria | Merges |
|---|---|---|---|
| **TASK-15200** | PIN-1 counts "skipping line item" warnings and fails on any. Files: `REG/PayPin/DemoWorldPayRun.cs`, and `REG/Payroll/PayrollHostFactory.cs` if the log cannot be read from the test. Lens: I | 23 | Sprint, after CI-1 |
| **15210-T** | Clock times | 6-9 | With 15210 |
| **15211-T** | Employee role | 30-32 | With 15211 |
| **15212-T** | Version on approve, reject, reopen and both sends | 25, 26, 42 | With 15212 |
| **15213-T** | The races on five reads, **with a database of its own** (its table locks must not meet another test's requests), and the shared helper | 28, 41 | With 15213 |
| **15220-T** | Missing pay code | 15-18 | With 15220 |
| **15221-T** | Stored codes; replay after deletion, edit and refill (written straight to the database) | 21, 35-38, 40 | With 15221 |
| **15222-T** | The gap fill | 19, 20, 22 | With 15222 |
| **15230-T** | Agreement quotas | 13, 14 | With 15230 |

### W1 and W2: server work and free screens

| Task | Role | What and files | Criteria | Build when | Merge when | Review |
|---|---|---|---|---|---|---|
| **TASK-15201** | `ux` | Strict hours parser; unreadable text is marked, not passed on, no green flash. `lib/locale.ts` or a sibling, `components/SkemaGrid.tsx`, `SkemaDayPanel.tsx`, tests | 1 | Now | **Sprint, together with 15241.** Alone it would leave the wrong stored value in place | I |
| **TASK-15250** | `test-qa` | Frozen worked months, at least five worked out by hand before the capture. New in UNIT; `EvaluationModelMarkerTests.cs` text | 33 | Now | Sprint, after review | I, C (legal rules) |
| **TASK-15230** | `backend-infrastructure` | One rule for who may edit quotas, **used by the read flag too**; number checks on both routes. `EP/AgreementEntitlementEndpoints.cs`, `EntitlementConfigEndpoints.cs`, **`AgreementConfigEndpoints.cs`**, a shared helper | 13, 14 | 15230-T | Sprint, after CI-1 | I, C (quotas) |
| **TASK-15231** | `ux` | Unsaved edits, emptied numbers, quota reload, Danish refusals, start month 9. `pages/admin/AgreementConfigEditor.tsx`, `components/admin/EntitlementSection.tsx`, tests | 10-12, 14 | 15230 | Sprint, after 15230 | I |
| **TASK-15210** | `backend-infrastructure` | C3; readers never crash. `EP/SkemaEndpoints.cs`, `ApprovalEndpoints.cs`, `BalanceEndpoints.cs`, `ComplianceEndpoints.cs`; `Services/QuotaUseDeriver.cs`, `WorkClock.cs`; `Contracts/SkemaResponses.cs` | 6-9 | 15210-T | Sprint, after CI-1 | I, C (compliance checks) |
| **TASK-15211** | `security` (into Backend endpoints, cross-domain authorized) | An Employee role gives no authority over others, in both validator cores. `INF/Security/OrgScopeValidator.cs`, `EP/ApprovalEndpoints.cs` (two lists), `OvertimeEndpoints.cs` | 30-32 | 15210, 15211-T | Sprint, after 15210 | I, C (access) |
| **TASK-15220** | `payroll-integration` | C4's refusal, for calculations only; replay unchanged; 20 seed rows; removes 15200's check, whose warning text goes away. `PAY/Services/PeriodCalculationService.cs`, `RetroactiveCorrectionService.cs`, `PAY/Program.cs`; `init.sql` (mapping rows); `ReplayDeterminismTests.cs`, `ReplayEchoRuleEngine.cs`, `ReplayTestKit.cs`, `ChildSickCallHomePayrollTests.cs`, `DemoWorldPayRun.cs` | 15-18 | 15200, 15220-T | Sprint, after CI-1 | I, C (payroll export) |
| **TASK-15221** | `payroll-integration` (into SharedKernel, cross-domain authorized) | C4's stored codes; replay reads only them; captures G4 and G1 line 159 again. `PlanInputs.cs`, `PeriodCalculationService.cs`, `ReplayRefusedException.cs`; golden files; the proof tests | 21, 35-40 | 15220, 15221-T | Sprint, after 15220 | I, C (payroll, corrections) |
| **TASK-15222** | `backend-infrastructure` (into the event models, cross-domain authorized) | C5; captures G1 lines 217-218 and 223-224. `EP/WageTypeMappingEndpoints.cs`, `Contracts/WageTypeMappingResponses.cs`, `INF/WageTypeMappingRepository.cs`, the two events and their audit mappers, G1 | 19, 20, 22; 21 (c) again through the route | 15221, 15222-T | Sprint, after 15221 | I, C (pay codes) |
| **TASK-15223** | `ux` | The fill in the mapping screen, with days and code to confirm. When the gap starts today, the ordinary create is offered, because a fill must start before today. `pages/admin/WageTypeMappingManagement.tsx`, `hooks/useWageTypeMappings.ts`, tests | 19 (screen) | 15222 | Sprint, after 15222 | I |
| **TASK-15212** | `backend-infrastructure` | C1's column, header, refusals and action answers. `init.sql` (`approval_periods`), `INF/ApprovalPeriodRepository.cs`, `EP/ApprovalEndpoints.cs`, `Contracts/ApprovalResponses.cs`; the header in existing test helpers and callers | 25, 26, 42 | 15211 and 15220 on the sprint branch; 15212-T | **Approval branch.** Sprint only as part of the whole | I, C (schema) |
| **TASK-15213** | `backend-infrastructure` | C1's read fields; snapshot or re-read; C2 and its helper `Services/StableMonthRead.cs`. `EP/ApprovalEndpoints.cs`, `SkemaEndpoints.cs`, `ComplianceEndpoints.cs`, `BalanceEndpoints.cs`, `HrFollowUpApprovalEndpoints.cs`; `INF/HrFollowUpApprovalReadRepository.cs`; `Contracts/*` | 28, 41 | 15212, 15213-T | **Approval branch,** as above | I, C (access) |
| **TASK-15214** | `backend-infrastructure` (into `tools/`, cross-domain authorized) | The demo loader sends the version. `tools/StatsTid.DemoSeed/Loading/ApiClient.cs`, `DemoLoader.cs`, loader tests | 29 (loader) | 15213 | **Approval branch,** as above | I |

15212, 15213 and 15214 share one gate. Between 15212 and 15214 the demo loader cannot approve, so DemoSeed and PIN-1 would fail at any gate in between.

### W3: after S151 has closed

| Task | Role | What and files | Criteria | Build when | Merge when | Review |
|---|---|---|---|---|---|---|
| **TASK-15241** | `ux` | Restore an unreadable cell, read back after a lost answer, stop "Godkend måned"; half-typed periods; the "ugyldig" mark from `invalid`. `pages/SkemaPage.tsx`, `SkemaGrid.tsx`, `SkemaDayPanel.tsx`, `hooks/useSkema.ts`, tests | 2-5, 7 (mark) | **S151 closed;** 15201, 15210 | Sprint, with 15201 | I, C (NOTE below) |
| **TASK-15242** | `ux` | Ticks belong to one month and to visible rows; failures are named. `pages/approval/TeamOversigt.tsx`, tests | 24 | **S151 closed** | Sprint | I |
| **TASK-15243** | `ux` | Every screen sends the version it showed; the panel reloads; the 412 and "måneden er ved at blive ændret" texts. `TeamOversigt.tsx`, `ManagerSkemaGrid.tsx`, **`pages/SkemaPage.tsx`**, `hooks/useAllocationBreakdown.ts`, `useTeamOverview.ts`, `useSkema.ts`, `useHrFollowUp.ts`, `opfoelgning/FollowUpLists.tsx`, `e2e-testpanel/demo-stack/support.ts`, tests | 27, 29, 41 (screen) | 15213; 15241 and 15242 on the approval branch | **Approval branch.** Then the whole goes to sprint | I, C (approval) |
| **TASK-15244** | `ux` | Added by ruling 74: the test panel and its checks, from S151's Step 7a. `src/testpanel/**`, `scripts/run-panel-tests.mjs`, `e2e/logout-waits.spec.ts`, `e2e-testpanel/**` except `demo-stack/support.ts` | S151 Step 7a | **S151 closed** | Sprint | I |

**Reserved for fallout:** TASK-15260 to 15264, dropped if unused.

**For four Step 5a briefs.** Codex judged this plan without seeing some of the code. Its review must open these paths:

| Task | Must open |
|---|---|
| 15212 | Both send handlers (`/send`, `/employee-approve`) and `ExecuteSendAsync` |
| 15221 | `FreezePlanInputs` (`PeriodCalculationService.cs:2142`) and the recheck before recording (`:2373, 2412`) |
| 15222 | Both mapping events, their audit mappers, and all four writes that take the lock |
| 15241 | The read-back after a lost answer |

### Files with more than one task

| File | Order |
|---|---|
| `ApprovalEndpoints.cs` | 15210, 15211, 15212, 15213 |
| `SkemaEndpoints.cs`, `ComplianceEndpoints.cs`, `BalanceEndpoints.cs` | 15210, 15213 |
| `PeriodCalculationService.cs` | 15220, 15221 |
| `docker/postgres/init.sql` | 15220, 15212 |
| `G1-events.golden` | 15221, 15222 |
| `DemoWorldPayRun.cs` | 15200, 15220 |
| `SkemaGrid.tsx`, `SkemaDayPanel.tsx` | 15201, 15241 |
| `SkemaPage.tsx`, `useSkema.ts` | 15241, 15243 |
| `TeamOversigt.tsx` | 15242, 15243 |

## Can it start, and can S151 still close?

**Can be built as soon as the reviews are clean:** all of W0, 15201 and 15250. Everything else in W1 and W2 follows its predecessors and never waits for S151. No W3 task can start before S151's close.

**The sprint branch stays green at every merge.** Each merge there is a finished pair. The states in between were checked:

| After merging | Why nothing breaks |
|---|---|
| 15210 | Today's screen already leaves out periods it cannot read, so it does not run into the new refusal |
| 15220, before 15221 | Replay still behaves as today |
| 15222, before 15223 | A route no screen uses yet |
| 15230, before 15231 | The editor reads the flag it always read |

**S151's close can be blocked by S152 in three ways.** Before S151 closes:

1. **No extra worktree may stand** (`docs/WORKFLOW.md:46`). Finished and half-finished work is parked as commits on branches. Branches do not block.
2. **No new source file may lie uncommitted,** and the main checkout goes back to `master`.
3. **S152's own records must not slip into S151's close commit.** Today `docs/sprints/SPRINT-152.md` and a change to `docs/sprints/INDEX.md` lie uncommitted in the main checkout. They must be committed on the S152 branch before the switch.

## Tests

| Kind | Where |
|---|---|
| Unit, DemoSeed, vitest, lint, type checks, build | Locally, at every gate |
| `init.sql` applies cleanly | Locally, in a throwaway PostgreSQL 16, after 15220 and 15212 |
| Regression (including PIN-1 and PIN-2), Smoke, browser tests | **CI only;** no Docker here. Reported as "CI-pending" until then |
| The test panel against a full demo | The owner's other machine, because 15243 changes its helper |

### Every new test: RED, GUARD or GATE

- **RED:** fails on today's code for the reason given. Regression tests are seen red in CI-1. Unit, DemoSeed and vitest tests are seen red locally and stay out of CI-1 and CI-M: CI runs them first, and one failure there skips all Regression tests (`.github/workflows/ci.yml:168-191`).
- **GUARD:** passes today and must keep passing. It proves nothing until it has been seen to fail, so its mutation is run at the task's gate.
- **GATE:** needs something the sprint creates. A failure because a column, field or route is missing does not count as red (`docs/AGENTS.md:168-186`). It is written now, left out of CI-1, and proved by its mutation at the gate.

A mutation is one deliberate, temporary error in the finished code. "Trips" names the assertion that must then fail. Mutations of Regression tests need a database. They run against the local PostgreSQL 16 where the test class can (S150's method). The rest run together in one CI run on a throwaway branch beside CI-3, **CI-M**, never on the owner's machine: each mutation must trip its own named assertion, and mutations that would hide each other are not put in the same run. If none is left, CI-M is dropped. A task's gate lists the mutations that wait for CI-M as open, and all must have been seen before K.

**Clock times and quotas**

| Criterion | Class | Today, or mutation and what it trips |
|---|---|---|
| 6 good and bad period | RED | 200; the bad one is dropped from the check but stored |
| 7 team overview, breakdown and send with "ab:cd" | RED | 500: `long.Parse` throws (`ApprovalEndpoints.cs:188-195`). **"8:5" does not crash, so the test must use letters** |
| 7 Skema, balance, compliance answer 200 | GUARD | Let the parser throw: the status 200 |
| 7 approving a sent month | RED | 200 instead of 422 |
| 7 `invalid` in the Skema read | GATE | Always return false: the mark on "ab:cd" |
| 8 one parser | RED | The source check finds the lax shared one and three copies |
| 9 the figures (Unit: `DayHours` and `AllocationBalance.Evaluate`) | GATE | Round each period instead of the day: 3.01 becomes 3.00 (three times 1.00) |
| 9 the three routes: 3.01 balanced, 3.00 not | GUARD | Let one route round each period itself: that route's verdict. Once per route |
| 13 the ACTIVE row edits; two drafts edit; flag; publish, and archive of a draft | RED | 409, and the flag is true, as soon as a second row exists |
| 13 a draft beside an ACTIVE row is refused | GUARD | Drop the "is this the ACTIVE row" test: the 409 |
| 13 stale write | RED | 409 for the wrong cause; 412 is never reached |
| 14 agreement's route | RED | No number check: -5 is not answered 400, nor start month 1 with 422 |
| 14 the other route | GUARD | Remove its number check: the 400 |

**Access**

| Criterion | Class | Today, or mutation and what it trips |
|---|---|---|
| 30 | RED | 200 and visible rows for colleagues in B |
| 31 own Skema, year overview, send | GUARD | Remove the own-record rule, once in each validator core: the 200 on the routes that use it |
| 31 own overtime request | GUARD | State the leader minimum for oneself too: the 201 |
| 32 own id on an HR-only route | GUARD | Let the own-record rule satisfy a stated minimum: the 403 |
| 32 leader | GUARD | Refuse every role below HR: the leader's 200 |
| 32 unit leader; stand-in | GUARD | Leave out the unit-leader path, then the stand-in path: that person's 200 |

**Pay codes**

| Criterion | Class | Today, or mutation and what it trips |
|---|---|---|
| 23 no skipped line | GUARD | Delete one seeded mapping the demo uses: the count 0, which the test checks before it compares the pay lines |
| 15 refusal; 16 refusal, then the same token | RED | 200; the line is skipped |
| 15 replay unchanged, with the mapping row removed by SQL after the month was recorded | GUARD | Run the refusal in replay too: the replay succeeds |
| 17 | RED for 20 cases: five time types × two OK versions × AC_RESEARCH and AC_TEACHING | No code. The other agreements are a GUARD: delete an HK code, and its name is listed |
| 18 | RED | The line is missing |
| 21 unfinished month (a), (b), (c) | RED | Replay reads today's table |
| 21 finished month (a), (b), (c) | GUARD | Look codes up as of today instead of reading the stored ones: the original code |
| 35 a proof without codes | RED | Replay accepts it |
| 35 a month without lines | GUARD | Treat an empty list as missing: the replay succeeds |
| 36 one code missing | GATE | Skip the line instead: the reason `replay-wage-type-code-missing` |
| 36 duplicate entry; empty member | GATE | Take the first entry; accept an empty code: the reason `replay-manifest-without-frozen-inputs`. One mutation each |
| 36 damaged entry on the event path: a member **left out** of the JSON; a member that is null | GATE | Left out: mark the members `[JsonRequired]`: the same reason, instead of "not found". Null: drop the null check: the same reason |
| 36 unneeded entry | GATE | Refuse unknown entries: the replay succeeds |
| 36 marker differs too | GATE | Refuse codes before the marker: the reason `replay-evaluation-model-changed` |
| 36 payout line before the flex ledger | GUARD | Drop the exception from replay: the replay succeeds |
| 37 no mapping lookup | RED | Replay calls the lookup |
| 37 rebuilt from events | GATE | Leave the member out of the event: the codes after the rebuild |
| 38 original replayed; correction with no code | RED | Shows the new code; skips the line |
| 38 only that segment moves | GUARD | Look the code up on the month's last day: days 1-24 keep the old code |
| 38 finished month | GUARD | Look the code up as of today: nothing moves |
| 39 | GATE | Rename the member: the G4 comparison |
| 40 one segment, one code | RED | One lookup per line, so two codes (`PeriodCalculationService.cs:5000`) |
| 40 stored equals exported | GATE | Look up again when storing: the two are equal |
| 19 unblocks a refused month | GATE | Set `effective_from` to today: the export succeeds |
| 19 bounded; open-ended | GATE | Ignore `effectiveTo`; default it to today: the stored end. One mutation each |
| 19 adjacent | GATE | Count the end day as covered: the 201 |
| 19 dates refused (C5) | GATE | Accept today as start: the 422 |
| 19 covered day | GATE | Check only the first day: the 409 for a later covered day |
| 19 covered by the general mapping | GATE | Drop the fallback from the gap check: that 409 |
| 19 reopened empty row | GATE | Always insert: 201 instead of a key violation |
| 19 general fill beside a position row | GATE | Let the general gap check include position rows: the 201 |
| 20 two fills (overlapping, bounded, different start days) | GATE | Remove the lock from the fill: both answer 201 and two rows overlap |
| 20 a general create, then an open-ended fill for one position | GATE | Remove the lock from the create, then from the fill: the fill answers 201 instead of 409. The two rows have different keys, so no unique index hides the fault |
| 22 inserted row | GATE | Leave the dates off the created event: the dates in its audit details |
| 22 reopened row | GATE | Leave the dates off the updated event: the dates in its audit details |

**Approval**

| Criterion | Class | Today, or mutation and what it trips |
|---|---|---|
| 25 stale `"1"`; header missing or malformed | RED | 200 instead of 412 and 428, and the month is changed |
| 25 after reloading, approve works | GATE | Return the version minus one from the read: the 200 |
| 25 wrong status with an old version: approve, reject and the leader's reopen 409; the employee's reopen 403 | GUARD | Judge the version before the status: that answer. Once per way |
| 25 no authority with an old version, for approve and the leader's reopen | GUARD | Judge the version before the authority: the 403 |
| 25 own month with an old version: approve, reject, and the leader's reopen of an approved one | GUARD | Judge the version before the own-month check: the 403 |
| 25 no authority over a draft, the leader's reopen | GUARD | Judge the status before the authority: the 403 |
| 25 sent to payroll, with an old version | GUARD | Judge the version before the payroll lock: `kind: "payroll-locked"` |
| 25 one's own sent month can be reopened, both ways | GATE | Refuse one's own month on reopen, as approve does: the 200 |
| 7 with 25: unreadable time and old version; unreadable time and wrong status | GATE | Judge the version first: the 422. Judge the clock times before the status: the 409 |
| C1 every read shows the version the last action answered with | GATE | Leave the field out of one read: equality for that read. Once per read |
| 26 each action raises the version | GATE | Drop the increment from one action: "higher than before" for that action. Run once per action |
| 26 two approvals at once | GUARD | Leave out the status and version check in the transaction: exactly one 200 |
| 26 an approval, then a leader's reopen, with the same version (read from the answer when the field exists; none is sent today) | RED | Both answer 200 |
| 42 no `SUBMITTED` | GUARD | Pass it in one call: the source check |
| 28 (a) all but Skema | RED | Unsent hours are shown |
| 28 (a) Skema | GUARD | Drop the second status read: unsent hours |
| 28 (b) Skema, team overview | RED | Old hours with the new `approval.employeeApprovedAt`; new hours with the old `submittedAt` |
| 28 (b) breakdown, compliance, balance | GATE | Read the hours outside the snapshot, or drop the second status read: hours and `periodVersion` belong together |
| 28 (c) Skema (both neighbours), compliance | RED | The unsent edge day is shown. After the fix also: leave the neighbours out of the second status read: the new edge day |
| 28 (d) balance | RED | The unsent vacation day is counted. After the fix also: move the second status read to just after the hours: the new total |
| 41 the limit (Unit, on the helper) | GATE | Allow a fourth try: `Changing` after three. Return the content with it: `Content` is null |
| 41 the endpoint's 409, for Skema, compliance and balance | GATE | Return the content when the outcome is `Changing`: the 409 |
| 41 "away today" fails | GUARD | Remove the savepoint: the 200 |
| 29 demo loader | GATE | Do not send the header: the header in the recorded request |

**Screens (vitest) and arithmetic**

| Criterion | Class | Today, or mutation and what it trips |
|---|---|---|
| 1 `7:30`, `7:20`, `7.30`, `7:75`, `7:`, `7,4,5`, `1e2` | RED | Read as 7, 7, 7.3, 7, 7, 7.4 and 100 (`locale.ts:31-33`) |
| 1 `7,5`, `7.5`, `abc` | GUARD | Refuse a dot as decimal sign: `7.5` |
| 2, 3, 4, 5, 10, 12, 24, 27, 29 | RED | The behaviour is missing: no restoring save, no read-back, a deleted period, silent publish and approve, no header |
| 7 "ugyldig" | RED | A period marked `invalid` in the test data is not shown as such |
| 11 emptied number | RED | Becomes 0 |
| 11 typed 0 | GUARD | Treat 0 as empty: "Gem" sends it |
| 14 Danish sentences; 41 screen text; 19 confirmation | RED | The text or step is missing |
| 33 | GATE | Change one rounding, then one holiday, in the engine: the "bump the marker" text |

### Pausing a request at the right moment

**How.** The test needs no hook in the product. Its own database transaction ("the blocker") takes `LOCK TABLE … IN ACCESS EXCLUSIVE MODE` on a table the request is about to read. It then waits until `pg_locks` shows a request waiting for that table, makes the change by SQL **in the same transaction**, and commits. The request goes on with the change in place.

- **The change by SQL** sets the status and the sent times, and raises `version` when the column exists (looked up in `information_schema`), so the same test runs on today's code and after the fix.
- **Every wait has a time limit** well below the 30 seconds after which a database command gives up. If the request never waits, the test fails with that message. It never passes by accident.
- **"Handover":** a second blocker asks for its lock while the first still holds one. PostgreSQL serves lock requests in order, so the second gets the lock before the request can return to that table. It is used when the request must be let past its first read of a table and stopped at the next.
- **The schedules are written for the read order after the fix:** status first (the neighbours' included), then the content, then the status again. The column "On today's order" says what the same schedule shows before the fix.
- **When two writers compete,** the test waits until both are waiting and records what each waits for, but does not fail on it. A mutation without the shared lock makes both wait for the table, and the test must still reach its named assertion.

| Case and request | The request is stopped at, and waits for | Then change | Must hold after the fix | On today's order |
|---|---|---|---|---|
| **28 (a), (b)** team overview | The month's registered hours (`ApprovalEndpoints.cs:1194`); `time_entries_projection` | (a) `DRAFT` and new hours. (b) New hours, sent again | (a) The sent month as it was. (b) Hours and version both old | (a) and (b) red |
| **28 (a), (b)** breakdown | The project hours, just after `:1629`; `time_entries_projection` | Same | Same | (a) red; (b) has no version to compare |
| **28 (a), (b)** compliance | The project hours (`ComplianceEndpoints.cs:194`); `time_entries_projection` | Same | (a) 403. (b) Hours and version both new | (a) red; (b) as above |
| **28 (a), (b)** balance | The project hours (`BalanceEndpoints.cs:192`); `time_entries_projection` | Same | Same as compliance | (a) red; (b) as above |
| **28 (a), (b)** Skema, new hours with an old status | The project hours (`SkemaEndpoints.cs:431`); `time_entries_projection` | Same | Same as compliance | Green: the status is read last |
| **28 (b)** Skema, old hours with a new version | The month's clock times (`:449`), after the project hours; `work_time_projection` | New **project hours**, sent again | Both new | Red: old hours with the new `employeeApprovedAt` |
| **28 (c)** compliance | The clock times (`:249`), after the previous month's status; `work_time_projection` | Previous month to `DRAFT`, new clock times on its last day | No finding built on the new times | Red |
| **28 (c)** Skema, one run per neighbour. Both neighbours are sent | **Handover** on `work_time_projection`. Blocker 1 stops the month's own clock times (`:449`) and lets go without a change. Blocker 2 stops the **neighbour's** clock times (`:690`), after its status has been read | Blocker 2: that neighbour to `DRAFT`, new clock times on its edge day | The new edge day is not in `boundaryWorkTime` | Red. The statuses are read at `:683-689`, between the two stops |
| **28 (d)** balance | The vacation balance (`:310`), after the hours; `entitlement_balances` | `DRAFT`, a vacation day saved, the used total raised | 403; the new total is never shown | Red |
| **41** the endpoint's 409, for Skema, compliance and balance | No stop. In the test's own database, `approval_periods` is renamed and replaced by a view that shows the same rows with `nextval(…)` as `version`, so every read finds a new version | - | 409 `month_changing`, and no hours in the answer | Cannot run: no version |
| **41** "away today" fails | No stop. `absences_projection` is renamed | - | 200, `awayToday` false on every row | Green |
| **26** two approvals | The blocker holds the month's row (`SELECT … FOR UPDATE`). The first waits for the **row** in its UPDATE; the second for the first one's **advisory lock** on the organisation (`:522`) | Nothing; let go | One 200, one 409 | Green |
| **26** an approval, then a leader's reopen, same version | Same: the approval waits for the row, the reopen for the advisory lock (`:2046`). The reopen is sent when the approval is seen waiting | Nothing; let go | 200, then 412 | Red: both 200 |
| **20** two fills | `wage_type_mappings` is locked in `SHARE` mode: reading is allowed, writing waits. The first waits for the **table** in its insert, the second for the first one's **shared mapping lock** | Nothing; let go | 201, then 409 `gap_fill_day_covered` | Cannot run: no route |
| **20** a general create from today, then an open-ended fill for one position | Same. The fill is sent when the create is seen waiting | Nothing; let go | 201, then 409 with today as `coveredDate` | Cannot run |
| **40** a calculation. The month has two lines of one time type in one segment, and no others | **Handover** on `wage_type_mappings`. Blocker 1 stops the first lookup (`PeriodCalculationService.cs:5000`) and lets go without a change | Blocker 2 gets the table after the first lookup and changes the code. Nobody need be waiting for it | One code for both lines, and the stored one is the same | Red: two codes |
| **27, 2, 3** screens | No database: answers the test releases by hand | - | As in REF | Red |

**All cases can be forced.** Three limits:

- **Three collisions in a row are not forced with locks.** A second blocker can meet the request at a later read in the same try, so three waits do not prove three tries. The limit is proved on the helper, with a list of stamps the test hands out one by one: `A B`, `B C`, `C D` gives `Changing` after three content reads; `A B`, `B B` gives the second content; a stamp that may not be read gives `NotAllowed`. Each endpoint proves one real collision in 28 (b).
- **The snapshot reads cannot give 409,** so AC-41 does not apply to the team overview and the breakdown.
- **"Last database read" is not fully provable by pausing.** (d) proves it for vacation. That nothing about the employee is read after the final status read is also checked in the source at 15213's review: in Skema the last read today is the HR facts (`SkemaEndpoints.cs:752`), in compliance the dated records (`:411`), in balance the settlements (`:367`).

## CI and close

| Run | Branch and content | Expected |
|---|---|---|
| **CI-1** | `ci/s152-w0`: today's code, 15200, the RED and GUARD **Regression** tests. No Unit, DemoSeed or vitest test | Exactly the RED Regression tests above fail, each for its stated reason. PIN-1 green with no skipped line. Then the branch is thrown away |
| **CI-2** | Sprint branch: 15230, 15231, 15210, 15211, 15220 to 15223, 15250 | All green; pins and unlisted goldens unchanged |
| **CI-3** | Approval branch, after 15214 and before W3 | All green **except one browser test:** `frontend/e2e/approval.spec.ts`, "emp001 registers and allocates a whole month in Skema, sends it, and mgr03 rejects then approves it". It must stop where mgr03 rejects (`:431-433`), because the screen does not send the version yet |
| **CI-M** | Throwaway branch: the approval branch after CI-3, with the Regression mutations that cannot run locally | Exactly their named assertions fail. **Read before CI-4, so before K.** Dropped if none is left |
| **CI-4** | Approval branch with everything, including W3. This commit becomes K | All green, browser tests included |
| **CI-5, CI-6** | The close push; the follow-up push | All green |
| Reserve | A fixed K | |

- **15212 may start before CI-2 has finished.** It is on its own branch, and fixes from CI-2 are merged into it.
- **In CI-3** the failed browser test leaves emp001's month sent. If another browser test fails, check that first; it is not accepted unread.
- **If CI-1 finds skipped lines,** the pinned pay lines rest on dropped lines. Stop before 15220 and rule.
- S151 measured 1.5 to 3 hours per run (`PLAN-s151.md:29`).
- **Close, as in S151:** K, CI-4, the owner's run on K, both lenses at Step 7a, a close commit with documents only, then push. Every task id needs an outcome in the sprint log.

## Cut order

1. **TASK-15250** (QUAL-307). It must then land before ADR-043 stage 2.
2. **15221, 15222, their tests and 15223 together.** The refusal and the seed rows stay, and AC-15 keeps replay as it is today. The cost: a refused past month stays blocked until the fill exists.

The approval branch stands or falls as a whole. If it is cut, the sprint branch is unaffected, and K is the sprint branch with its own run.

## Records owed (Orchestrator, AC-34)

| When | Record |
|---|---|
| 15220 to 15222 | ADR-020 D1 and D2; ADR-018 D14; ADR-016 D10 and D5b; `audit-projection-catalog.md`; QUAL-304 and 259 rows; the HR follow-up row for a refused month; the expert list (`SLS_0540`); `docs/references/danish-agreements.md` |
| 15210, 15230, 15231, 15201 | QUAL-276, 288, 310, 311 and 312 rows; ADR-012; SEC-033's correction |
| 15211 | SEC-077; R9b's remark; `docs/SECURITY.md:169` |
| 15212, 15213 | ADR-019's list; `db-schema.md`; QUAL-309's row (the `SUBMITTED` note and Fable's N5); SEC-006 (what the older reads still show) |
| 15241 to 15243 | QUAL-313, 314 and 309 rows; `docs/FRONTEND.md` |
| 15250 | QUAL-307's row |
| Close | INDEX, QUALITY, the model-routing row, `(unproven)` notes, S153's input |

## Risks

- **15212 is wide.** 32 Regression files name the approval routes, and most errors show only in CI. CI-3 now catches them before the screens are built on top.
- **The approval branch lives long** if S151 closes late. The sprint branch is merged into it after every merge there, so the two do not drift apart.
- **A late S151 fix** in `SkemaPage.tsx`, `useSkema.ts` or `TeamOversigt.tsx` reaches W3 through the merge from `master`.
- **The stored proof changes shape.** Months recorded before it can no longer be replayed; the database is reseeded.
- **The team overview's transaction.** Without the savepoint, one failed "away today" read would take the page down. AC-41 covers it.
- **SEC-077 sits in the check most reads pass through.** Its brief includes a sweep of every caller that states no minimum role.
- **There are many mutations.** Those that need Docker are seen only in CI-M. A mutation that does not trip there means a weak test, which must be repaired before K.

## Brief contradictions

From draft 3:

- **The lost-race look already has its lock on all three actions,** reopen included (`ApprovalEndpoints.cs:2084-2089`). C1 keeps it; nothing is added.
- **No screen shows the refused-month answer.** Nothing in `frontend/src` calls the payroll export, so nothing could open the fill screen filled in. Pre-filling waits for S153 (ruled).

From drafts 1 and 2:

1. **S151 touched more than four files S152 needs.** `frontend/e2e-testpanel/demo-stack/support.ts` is also S151's, so it is in W3. S152 does not need `docker-compose.yml`.
2. **Skema does not have the unsent-hours gap today for the month itself** (`SkemaEndpoints.cs:646-664` reads the status last). It does have it for the neighbouring months' edge days (`:683-697`).
3. **Draft 1 was wrong that `"1"` is the first sent version.** The first send raises it to 2 (C1).
4. **AC-7's unreadable example matters.** "8:5" is read as 8:05 today and crashes nothing.
5. **15200 may not need the host factory.** `DemoWorldPayRun.cs:109-116` already adds services to the payroll host, so a log reader can be added there. The scope is widened as ruled.

## Revision history

**Draft 3, 2026-12-22.** Absorbs Step 0b cycle 2 (`step0b-c2.md`). No finding is disputed. "Lines" are line numbers in this file; everything else is unchanged from draft 2.

| Ruling | What changed | Lines |
|---|---|---|
| 1 (order of refusals) | C1: 428 first, 412 last, one table per action; combined cases in the test list | 73-130, 374-381 |
| 2 (unreadable time on approve) | C1's table; C3; its test row | 95, 155, 380 |
| 3 (locking read) | C1, the checks after a lost race; the contradiction below | 128, 497 |
| 4 (`position`) | C4; opening the fill filled in is S153 (step0b-c2, ruling 11) | 159, 223, 498 |
| 5 (damaged list) | C4; three rows for AC-36 | 161-162, 342-344 |
| 6 (retries) | C2's helper; AC-41's rows; the first limit | 134-148, 392-393, 442 |
| 7 (schedules) | Two rules for reading the table; the table; mutations for 28 (c) and (d) | 390-391, 416-438, 440 |
| 8 (mutations) | AC-9, 20, 22 and 25 | 309-310, 363-366, 374-381 |
| 9 (Regression only) | "Branches"; W0; RED; CI-1 | 46, 196, 293, 450 |
| 10 (stale sentences, own database) | 15213-T; CI-M; records; risks | 204, 297, 453, 475, 491 |
| Found while drafting | 15213's helper; AC-23, 31, 32, 15, 38, 39, 19 and 26 | 225, 322-326, 332-334, 350-358, 383-384 |
| Header | | 3, 7 |

**Draft 2, 2026-12-22.** Absorbs Step 0b cycle 1.

| Ruling | Where |
|---|---|
| 1 (last read) | REF r5; the (d) row and the second limit under "Pausing" |
| 2 (approval is one unit) | "Branches"; "Merge when" in the ledger; "Can it start" |
| 3 (one more run) | CI-3; budget 6 plus 1 |
| 4 (15201 with 15241) | Ledger |
| 5 (CI-1's branch; RED, GUARD, GATE) | "Branches"; "Every new test"; rule 4. AC-9 is a GATE test |
| 6 (contracts) | "Contracts"; rule 5; 15222-T in W0 |
| 7 (read flag) | C6; 15230's files; AC-13's rows |
| 8 (pause schedules) | "Pausing a request at the right moment" |
| 9 (scopes) | 15200, 15243 |
| 10 (evidence) | "For four Step 5a briefs" |

**Draft 1, 2026-12-22.** First draft.

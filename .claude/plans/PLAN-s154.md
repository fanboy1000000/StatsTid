# PLAN: Sprint 154, the send warning, the project page and a complete audit trail

*Draft 1, 2026-12-23, by the `planner` (Opus 5.6), for Step 0b. It carries out `.claude/plans/s154/refinement/REFINEMENT-s154-r2.md` ("REF") with the rulings in `.claude/plans/s154/rulings/`: `refinement-r1.md`, `step4-c1.md`, `step4-c2.md` ("c2"), `owner.md` and `plan-d1.md`. Later ones win. A-, B- and C-numbers are REF's criteria. A-24 and A-25 are new and come from c2. Nothing was built or run for this plan.*

| | |
|---|---|
| **Status** | Draft, for Step 0b |
| **Base commit** | `2dc05fed`, S153's close. Also the Step 7a base. Work continues from `82730487` on `s154-w0` |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafts: `planner`. Review and rulings: `reviewer` and `adjudicator` on Fable 5.2, the floor. Implementation by role name: `backend-infrastructure`, `payroll-integration` on Opus; `ux`, `test-qa`, `constraint-validator`, `trace` on Sonnet. External lens: Codex |
| **Owner rulings** | Question 1 = A: a blank weekday up to and including today warns, one still ahead blocks. **Question 2 is open** and holds back one task, 15412. Standing: reseed, never migrate; at most five review cycles |
| **Baseline** | Run `51436002978` (PR #119): 4206 regression tests green in ten parts, the slowest 21 min 30 s |
| **Size** | 12 tasks, each with a test task before it. One new column, three new event types, no new route |
| **CI** | 4 runs: CI-1, CI-2, CI-3 on K, the close push |

*K is the commit that is reviewed and closed. 5a is the review of one task, 7a the review of the whole sprint.*

## Plain-language summary

After S154 a person with a blank weekday behind them is warned and can send anyway. The warning says what the days cost. The project page works on the organisation the person chose. The audit page shows every reporting-line change and every project change at once, and a crashed request leaves a line in the access log.

**The order.** Projects (B) and the audit trail (C) start first. The send (A) follows, because it changes two of the same files as the project work. Pages come last, because they need the server's answers. Only the leader's view waits for the owner.

## Rules for the build

1. At most four agents at a time, each in its own worktree, which first checks its base commit against the local sprint branch. Builds share one lock.
2. **No two tasks that run at the same time own the same file.** See "Shared files".
3. **Tests first.** A `-T` task is written from REF and "Contracts" by an agent that has not seen the code change. The implementer continues on that branch, and the pair merges as one.
4. **An implementer never changes an expected value.** Only constructors, test-host wiring and hand-written table copies.
5. A code task may start when its `-T` is committed. **It merges only after CI-1 has been read.**
6. Nobody edits `StatsTidWebApplicationFactory.cs`. It already has a fixed day (`:272`) and a throwing outbox (`:210`). A test that needs more derives its own host with `WithWebHostBuilder`.
7. A contract changes only by ruling.

## Contracts

JSON is camelCase. **R/** = `tests/StatsTid.Tests.Regression/`, **U/** = `tests/StatsTid.Tests.Unit/`, **B/** = `src/Backend/StatsTid.Backend.Api/`, **I/** = `src/Infrastructure/StatsTid.Infrastructure/`, **P/** = `src/Integrations/StatsTid.Integrations.Payroll/`, **F/** = `frontend/src/`.

### K1. The send

**Order of the checks:** employment period, unreadable clock times, allocation, blank days.

**Request.** `/api/approval/send` gets `acknowledgedBlankDays`, an optional list of `yyyy-MM-dd`. `/employee-approve` gets an optional body with the same field. No body at all must still work, as today.

**The 422.** Today's five fields stay (`ApprovalEndpoints.cs:2769-2780`). New:

| Field | Meaning |
|---|---|
| `kind` | `"coverage"` |
| `blankDays` | `[{ date, canAccept, reason }]`, in date order, the same dates as `missingDays` |
| `hoursUnderNorm` | The hours the days with `canAccept: true` count under the norm. Null when 0 or less, or when all of them are off the flex scheme |

`reason` is null when `canAccept` is true. Otherwise the first that applies:

| Order | `reason` | When |
|---|---|---|
| 1 | `no-employment-record` | No record covers the day |
| 2 | `no-agreement-configuration` | No published agreement configuration is in force on the day (c2, ruling 5) |
| 3 | `no-office-hours` | A paid day off counted by office hours, on a weekday with none |
| 4 | `ahead` | The day is after today, Danish calendar. Today itself can be accepted |

- **Blank** = 0 clock hours, 0 hours in time entries of any kind (with or without a project), no absence, and not covered by a closure day or a paid day off.
- The send succeeds only if every blank day can be accepted **and** is among the acknowledged dates. Extra acknowledged dates are ignored.
- A configuration *read* that fails answers 503 as today, and nothing is stored.
- `today` is the one date the command already reads (`:2445`).

**Recorded,** in the send's transaction, always the server's own list (empty when there is none):

| Place | Form |
|---|---|
| Event `PeriodEmployeeApproved` | `IReadOnlyList<DateOnly>? BlankWeekdays`. Null only on old events |
| Its audit row's details | `blankWeekdays` |
| `approval_periods.blank_weekdays` | `DATE[] NOT NULL DEFAULT '{}'`. Written by `StampSendAsync`, emptied by the change to `DRAFT` |

**The month read:** `SkemaApprovalInfo.BlankWeekdays`, never null. Empty unless `ApprovalVisibility.IsSubmittedToManager(status)`.

### K2. Projects

- Events `ProjectCreated`, `ProjectRenamed`, `ProjectDeactivated`, on stream `project-{projectId}`, with project id, organisation, code, `NameBefore` and `NameAfter`. On create `NameBefore` is null; on deactivate both are the same.
- The audit row belongs to the project's organisation. Details: `projectId`, `projectCode`, `nameBefore`, `nameAfter`.
- The order is `project_code COLLATE "C"`, in both reads. That is character by character, whatever sorting rule the database was made with.
- A used code answers 409. The insert uses `ON CONFLICT DO NOTHING`, because a caught error would leave the transaction unusable.
- `POST` answers 400 for a MAO (a ministry), after the 403. An unknown or closed organisation answers 403 to everybody, as today (`OrgScopeValidator.cs:509-511`).
- The 400 and the 409 have the body `{ error }`, a Danish sentence the page shows as it is.
- An unchanged name answers 200, and a repeated deactivation 204, as today. Neither records anything.
- `ProjectResponse` keeps `sortOrder`. Only the two request types lose it.

### K3. Audit page filter

`from` and `to` are `yyyy-MM-dd`. The filter is `occurred_at >= start(from)` and `occurred_at < start(to + 1 day)`. `CopenhagenBusinessDate.StartOfDayUtc(DateOnly)` returns a `DateTimeOffset` in UTC. 400 for a date that cannot be read, a `from` or `to` outside 2000-01-01 to 2100-12-31, both ends allowed (`9999-12-31` would otherwise crash the sum), or a from after the to: `{ error }` in Danish. The 400 comes after the access check.

### K4. Access log

| Case | `result` | `http_status` | `details` |
|---|---|---|---|
| Crash, no answer started | `failure` | 500 | `{"error":"<type name>"}`, the short name (`InvalidOperationException`), beside `manifest_id` when the request has one |
| Crash, answer started | `failure` | the status that was sent | the same |
| An unreadable request that escapes as `BadHttpRequestException`, no answer started | `failure` | the error's own status, normally 400, which is what the caller gets | the crash row's |
| The client gave up (`RequestAborted`, and the error is a cancellation) | `cancelled` | null, or the sent status if an answer had started | none |
| Everything else | as today | as today | as today |

- **A cancellation error while the client is still connected is a crash,** for example a server call that timed out. It follows the two crash rows above: 500, or the status already sent. Without `RequestAborted` it is never `cancelled`.
- The error is thrown on unchanged. The log write never uses the request's own cancellation token, or a cancelled request would leave no line.
- Orchestrator and External: `CorrelationIdMiddleware`, authentication, `PolicyDenialAuditRowMiddleware`, authorization, `AuditLoggingMiddleware` (the Backend's order, `B/Program.cs:643-655`).

### K5. Payroll's audit row

- `PayrollExportContext.ResolvedTargetOrgId` is **removed**, so nobody can fill it from a request again. New: `ActorOrgId`, from `GetActorContext().OrgId`. `RecalculateAsync` gets the same as a parameter.
- The target is `users.primary_org_id`, read on payroll's own transaction after `PayInputsLock.AcquireSharedAsync`. No row: an exception, and nothing is written.

### K6. Shared dialog

`F/lib/blankDays.ts`:

```ts
export type BlankDayReason = 'no-employment-record' | 'no-agreement-configuration' | 'no-office-hours' | 'ahead'
export interface BlankDay { date: string; canAccept: boolean; reason: BlankDayReason | null }
export interface BlankDaysRefusal { blankDays: BlankDay[]; hoursUnderNorm: number | null }
/** `rawError` is the client's raw answer text (`result.error`). Null when it is not a blank-day refusal; never throws. */
export function parseBlankDaysRefusal(status: number, rawError: string): BlankDaysRefusal | null
```

`F/components/BlankDaysDialog.tsx`:

```ts
export interface BlankDaysDialogProps {
  refusal: BlankDaysRefusal
  audience: 'self' | 'other'
  busy: boolean                                    // the page's; disables both buttons
  onSendAnyway: (acknowledgedDates: string[]) => void // the dates shown, yyyy-MM-dd, in order
  onClose: () => void
}
export function BlankDaysDialog(props: BlankDaysDialogProps)
```

- The dialog calls no server and holds no state of its own. The page owns busy, errors and whether it is open. A new refusal after "Send alligevel" is passed in as a new `refusal`.
- If any day has `canAccept: false`, there is no "Send alligevel", and the text says what to do, as in REF A2.
- `F/test/blankDaysFixtures.ts` (15409-T) holds real 422 bodies: four Fridays, one day of each reason, and a mix. 15410-T and 15411-T use them.

## Task ledger

TASK-15400, the CI split, is done. Every code task has a `-T` with the same number. **C** = Codex at Step 5a, beside the internal Reviewer.

### Code

| Task | Role | What, and the files it owns | Criteria | After | Size | C |
|---|---|---|---|---|---|---|
| **15401** Projects | `backend-infrastructure` | K2. `B/Endpoints/ProjectEndpoints.cs`; `I/ProjectRepository.cs`; three events in `src/SharedKernel/StatsTid.SharedKernel/Events/`; three mappers in `B/AuditMappers/`; `I/EventSerializer.cs`; `B/Program.cs`. Comments only: `B/Endpoints/SkemaEndpoints.cs:415-421, :517-523`, `docker/postgres/init.sql:1339-1353`, `tools/StatsTid.DemoSeed/Model/StructuralModels.cs:89-92` | B-1 to B-8, C-5 | 15401-T | M | **C** |
| **15402** Date filter | `backend-infrastructure` | K3. `B/Endpoints/AuditEndpoints.cs`; `I/AuditProjectionRepository.cs:269-276`; the filter record in `src/SharedKernel/StatsTid.SharedKernel/Audit/AuditProjectionRow.cs`; `CopenhagenBusinessDate.cs`; `B/Endpoints/CalendarEndpoints.cs:166`; `I/HrFollowUpApprovalReadRepository.cs:829` | C-7, C-8, C-9 (server) | 15402-T | S | |
| **15403** Access log | `backend-infrastructure`, cross-domain authorized | K4. `I/Security/AuditLoggingMiddleware.cs`; `Program.cs` in Orchestrator and External; wiring in `R/Security/ExternalSendAuthorizationAndEnvelopeTests.cs` (risk 2) | C-10 to C-13 | 15403-T | S | **C** |
| **15404** Payroll's organisation | `payroll-integration` | K5. `P/Program.cs`; `P/Services/PayrollExportService.cs`, `RetroactiveCorrectionService.cs`; wiring in the tests that build them (see "Wiring") | C-14, C-15, C-5 | 15404-T | S | **C** |
| **15405** The send | `backend-infrastructure` | K1. `B/Endpoints/ApprovalEndpoints.cs`; `B/Endpoints/SkemaEndpoints.cs`; `B/Contracts/SkemaResponses.cs`; new `B/Services/BlankWeekday.cs` (which days, whether they can be accepted, the cost) and `FlexMembership.cs` (moved out of `SkemaEndpoints.cs:761-775`); `I/ApprovalPeriodRepository.cs`; `ApprovalPeriod.cs`; the event and its mapper; `init.sql`; the table copies | A-1 to A-14, A-19 (server), A-20, A-22, A-24, A-25 | 15401, 15405-T | M to L | **C** |
| **15406** Reporting lines | `backend-infrastructure` | REF C1. `B/Endpoints/ReportingLineEndpoints.cs`, 11 places; `B/Endpoints/AdminEndpoints.cs:1508, :2784, :2808`, and the two comments there that say these events have no audit row | C-1 to C-6 | 15406-T | M | **C** |
| **15407** Project page | `ux` | REF B, "Page". `F/pages/admin/ProjectManagement.tsx` and its CSS; `F/hooks/useProjects.ts` | B-9, B-10 | 15401, regenerated types | M | |
| **15408** Audit page error | `ux` | `F/pages/admin/AuditLogView.tsx`: the 400 as a readable sentence | C-9 (page) | 15402 | S | |
| **15409** Shared dialog | `ux` | K6, two new files; the fixtures come with 15409-T | A-15, A-16 | 15409-T | S | |
| **15410** Month page | `ux` | `F/pages/SkemaPage.tsx`; `F/hooks/useSkema.ts`, `useBalanceSummary.ts`; `F/components/SkemaGrid.tsx`, `SkemaDayPanel.tsx`; `F/pages/approval/ManagerSkemaGrid.tsx` (the leader's grid shows payroll's total under every answer, ruling 24) | A-15 to A-19 | 15405, 15409, regenerated types | M | |
| **15411** HR's list | `ux` | `F/pages/admin/opfoelgning/FollowUpLists.tsx`; `F/hooks/useHrFollowUp.ts:115` | A-21 | 15405, 15409, regenerated types | S | |
| **15412** The leader's view, **QUESTION 2** | `backend-infrastructure`, then `ux`, one branch | `ApprovalEndpoints.cs` (team overview); `B/Contracts/ApprovalResponses.cs`; `I/ApprovalPeriodRepository.cs`; then `F/pages/approval/TeamOversigt.tsx` | A-23 | The owner's answer, 15405 | S | |
| **15413 to 15416** | | Reserved for what the reviews find | | | | |

**Notes**
- **15402** renames the filter's upper bound to say it is excluded. Today it is `<=` (`:276`). Keeping the old name would invite the old meaning back.
- **15405** also corrects the comments at `ApprovalEndpoints.cs:1549-1555` and `:1871-1872`, and reads the clock times earlier, because "blank" now needs them.
- **15405's cost** uses `MonthNorm.ForDay`, `ConsumptionCalculator`, `CustomOfTheDay.ValueOn` and `DayAllocation`. It calls no rule engine and copies no rule.
- **15412 by answer.** (a) The team overview row gets `blankWeekdays` (null when the month is not sent), a mark "4 tomme dage", and the dates in the opened row (`TeamRowDetail`, `TeamOversigt.tsx:225`). (b) The task is dropped. (c) As (a), plus a confirmation when approving, also in bulk. Nothing else in the plan changes.

### Tests first

Role `test-qa`, except 15407-T to 15412-T, which are `ux`. The server half of 15412-T is `test-qa`.

| Task | New | Existing tests it changes |
|---|---|---|
| **15401-T** | `R/Projects/ProjectWriteTests`, `ProjectAuditTests`, `ProjectOrderTests` | The six assertions on a stored sort order: `ProjectOrgBindingTests:203, :225, :249`, `S119ProjectSpecRuntimeTests:143, :154, :238`. Three order tests in `SkemaRowPreferencesFallbackRegressionTests` (`:65, :93, :133`) |
| **15402-T** | `R/Audit/AuditDateFilterTests`; cases in `U/CopenhagenBusinessDateTests` (last commit: they name the new method) | None. `U/Endpoints/CalendarServerDayTests` and `HrFollowUpApprovalEndpointTests` stay and prove C-8 |
| **15403-T** | `R/Security/AccessLogCrashTests` (Backend, Payroll), `AccessLogNewHostsTests` (Orchestrator, External) | None |
| **15404-T** | `R/Payroll/PayrollAuditOrganisationTests`; two cases in `PayInputsLockRaceTests` | None in value |
| **15405-T** | `R/Approval/SendBlankDaysTests`, `SendBlankDaysRecordTests`, `SendBlankDaysRaceTests`, `SendBlankDaysPayrollParityTests`; `R/Skema/SkemaBlankWeekdaysReadTests`; `U/Events/PeriodEmployeeApprovedBlankWeekdaysTests` (last commit) | See below |
| **15406-T** | `R/ReportingLine/ReportingLineAuditTests`, `ReportingLineImportAuditTests`; `U/ArchitectureConstraints/AuditRowBesideEventGuardTests` | None |
| **15407-T** | Cases in `ProjectManagement.test.tsx` | `projectsConfigTypedWire.test.ts:150-178`; test data in `ProjectManagement.test.tsx:40-41` |
| **15408-T** | `F/pages/admin/__tests__/AuditLogView.test.tsx` | None exists |
| **15409-T** | `F/components/__tests__/BlankDaysDialog.test.tsx` | None |
| **15410-T** | `F/pages/__tests__/SkemaPage.blankDays.test.tsx`; `F/hooks/__tests__/useSkema.blankWeekdays.test.ts`; a case in `BalanceSummary.test.tsx` and in `ManagerSkemaGrid.test.tsx` | `SkemaPage.test.tsx:2643` (the coverage answer) |
| **15411-T** | Cases in `FollowUpLists.leaverActions.test.tsx` | Its case at `:140` uses a body without `message`, which the server never sends |
| **15412-T** | Cases in the existing `TeamOverviewAggregateTests` and `TeamOversigt.test.tsx` | Check `S116ApprovalSpecRuntimeTests:290` (an 18-field row) |

**Existing tests 15405-T must change.** REF says they all stay. Three do not (`SendCommandBehaviourTests:92`, 7.4 hours without a project, stays: `rulings/plan-d1.md`, 2):

| Test | Today | After |
|---|---|---|
| `SendCommandMatrixFixture.AssertCoverage422Async` (`:301-310`), used in four classes | Demands that `kind` is absent | Demands `kind: "coverage"` |
| `AllocationPredicateCharacterizationTests:391` | Coverage refuses first | Allocation refuses |
| `S120SkemaSpecRuntimeTests:62-63` | Exact list of the approval's fields | One more field |

**Wiring, left to the implementer**
- 15404: `PayrollExportRecordTests`, `PayrollExportPeriodIdentityTests`, `PayrollSenderSeparationHostTests`, `PriorMonthExportRaceTests`, `RetroactiveCorrectionManifestTests`, `RetroactiveCorrectionTrailTests`; in Unit `PayrollExportEmptyCallTests`, `…MoreThanOneMonthTests`, `…NoPeriodTests`, `…NoRecheckTests`. `PayrollExportRecordTests` puts an organisation in its database but no person, so such classes also need a `users` row.
- 15405: the hand-written `approval_periods` copies in `TxContractTests:80`, `ForcedRollbackHarness:187`, `PayrollExportRecordsTestSchema:83`. `HarnessDdlMatchesInitSqlTests` goes red if one is forgotten. Also the call in `ApprovalPeriodSendPrimitivesTests:340`.

### Shared files

| File | Tasks, in order |
|---|---|
| Backend `Program.cs`, `EventSerializer.cs` | 15401 only. 15406 needs neither: its mappers are registered already (`Program.cs:354-368`) |
| `docker/postgres/init.sql` | 15401 (comments), 15405 (column) |
| `SkemaEndpoints.cs` | 15401 (comments), 15405 |
| `ApprovalEndpoints.cs`, `ApprovalPeriodRepository.cs` | 15405, 15412 |
| `AdminEndpoints.cs`, `ReportingLineEndpoints.cs` | 15406 only |
| `P/Program.cs`, `PayrollExportService.cs`, `RetroactiveCorrectionService.cs` | 15404 only |
| Orchestrator and External `Program.cs` | 15403 only |
| `StatsTidWebApplicationFactory.cs` | Nobody |
| `BlankDaysDialog.tsx`, `blankDays.ts` | 15409. Then read by 15410 and 15411 |
| `TeamOversigt.tsx`, `TeamOversigt.test.tsx` | 15412 only. `ManagerSkemaGrid.tsx` belongs to 15410 |
| `docs/api/openapi.json`, `F/lib/api-types.ts` | The Orchestrator, at the merge |

## Waves

| Wave | Side by side, at most four | Ends with |
|---|---|---|
| **W0** | 15405-T (the largest, on the longest chain), 15401-T, 15403-T, 15404-T. As places come free: 15402-T, 15406-T | CI-1 |
| **W1** | 15401, 15402, 15403, 15404. Each starts as soon as its tests and a place are there, also while CI-1 runs. When a place is free: 15407-T, 15409-T, 15408-T | Merged after CI-1 is read. Types regenerated |
| **W2** | 15405, 15406, 15407, and one `ux` agent with 15409 and then 15408. When a place is free: 15410-T, 15411-T, 15412-T | CI-2 |
| **W3** | 15410, 15411, 15412 | K, CI-3 |

- **15405 merges first in W2.** 15410, 15411 and 15412 all need it. They need not wait for the rest of W2, or for CI-2.
- **If the owner has not answered when W3 is otherwise done,** 15412 is the only thing missing. The Orchestrator then asks whether to wait or to move it out as a finding. Nothing else depends on it.
- **If the sprint gets too big,** a whole finding moves out and stays open: QUAL-316 (15402, 15408), SEC-080 (15403), SEC-048 (15404), or QUAL-315 (15406). No audit or security work is trimmed inside a task. 15405 never ships without 15410: the page would show +26.64 hours where payroll records +2.96.

## Files only the Orchestrator writes

| Gate | File |
|---|---|
| **Merge of 15401, same commit** | Three rows in `docs/operations/audit-projection-catalog.md`; `openapi.json`, `api-types.ts` |
| **Merge of 15402** | `openapi.json`, `api-types.ts`, if the 400 is declared |
| **Merge of 15403** | `docs/SECURITY.md`: which services log requests, and "cancelled" |
| **Merge of 15405, same commit** | `docs/generated/db-schema.md`; `openapi.json`, `api-types.ts`; `/employee-approve` leaves `tools/openapi-bodyless-declared.txt:14`; the catalogue's details for `PeriodEmployeeApproved`; ADR-028 lines 71-72 (the coverage check "must pass" no longer holds) |
| **Merge of 15406, same commit** | Three catalogue rows; the two "not shown" events in the list "Explicitly NOT audit-relevant"; one sentence in ADR-027 at line 70 |
| **Merge of 15412** | `openapi.json`, `api-types.ts` |
| **Close** | HRP register, the leaver row; register rows QUAL-283, 315, 316, 335, 336, SEC-048, SEC-080, the rest of SEC-038; `docs/FRONTEND.md`; QUALITY; sprint INDEX; the model-routing row; every task's outcome in `SPRINT-154.md` |

**Why "same commit".** `AuditProjectionParityTests` and `AuditProjectionVisibilityTests` read the catalogue. A row without its code is red. **Code without its row is green today,** because they look only that way. 15406-T adds the other direction.

## Evidence

### Where the tests run

| Kind | Where |
|---|---|
| Unit, vitest, tsc, lint, typecheck:e2e, build | Locally, at every gate. `VITEST_FS_MODULE_CACHE=false` when a deliberate error is tried |
| Regression with a database | First on a private PostgreSQL 16 on its own port, run by the Orchestrator (S152 and S153 method). Reported as "local PG16 green, CI-pending" |
| `init.sql` | Applied to a fresh private database after 15401 and 15405 |
| Only CI | Docker, Smoke, browser tests, and the whole suite together |

**Never locally:** `DesignatedApproverCopenhagenDayTests`, `ManagerVikarEngineTests`, `ReportingLineRepositoryTests` and all of Smoke, which name port 5432. **Also `ExternalSendAuthorizationAndEnvelopeTests`,** which reaches 5432 without naming it, until 15403 has fixed it (risk 2).

**RED** compiles today and fails for the stated reason. **GUARD** passes today. **GATE** needs something the sprint creates and goes in the `-T` branch's last commit, outside CI-1. Trait: `[Trait("S154","RED"|"GUARD"|"GATE")]`. GUARD and GATE prove something only when a deliberate error has made them fail.

### CI-1: what must be red

Branch `ci/s154-w0`: today's code with the RED and GUARD regression tests. No GATE, Unit or page tests; those are shown red locally. The `-T` reports give the exact list, and the Orchestrator adds the seen text. **Any other red test, or a red one with another text, stops the merges until it is explained.** A crash in a test host may reach the test as an exception and not as a 500.

| Criterion | Test class | Expected failure today |
|---|---|---|
| B-1 | `ProjectOrderTests`, the three fallback tests | Collections differ: ordered by the stored number |
| B-3 | `ProjectWriteTests` | Expected 400, actual 201 |
| B-4 | The six assertions | The stored number was changed: 6, 11, 8 and 9 in the renames, 7 in the creation |
| B-5, B-6 | `ProjectAuditTests` | Expected 1 row, actual 0. B-6: the name was changed although the audit table refuses the row |
| B-8 | `ProjectWriteTests` | Expected 409, actual 500 or `23505` |
| C-7 | `AuditDateFilterTests` | The chosen last day's row is missing |
| C-9 | `AuditDateFilterTests` | Expected 400, actual 200 |
| C-10, C-11, C-12 | `AccessLogCrashTests` | Expected 1 line, actual 0 |
| C-10, C-13 | `AccessLogNewHostsTests` | Expected 1 line, actual 0, also for a normal request |
| C-14 | `PayrollAuditOrganisationTests` | The row has the organisation from the request, and the actor's is the same |
| C-15 | `PayInputsLockRaceTests`, the run after a transfer, with the old organisation in the request | Expected the new organisation, actual the old |
| C-1, C-2 | `ReportingLineAuditTests`, `ReportingLineImportAuditTests` | Expected 1 row, actual 0. Import of three people, two of whom had a manager: expected 5 line rows (2 closed, 3 new) and 1 summary row, actual 0 and 0 |
| C-5 | One case in each family's class | The control fails: HR in the right organisation sees no row (projects, lines), or HR in the wrong one does (payroll) |
| A-1 | `SendBlankDaysTests` | `kind` is missing |
| A-2 | `SendBlankDaysTests` | Expected 200, actual 422 |
| A-6 | `SendBlankDaysTests` | A stored row of 0 hours covers the day: expected 422, actual 200 |
| A-7 | `AllocationPredicateCharacterizationTests:391` | Coverage answers instead of allocation |
| A-9, A-22, A-25 | `SendBlankDaysTests` | No `blankDays` in the answer |
| A-1 | Every caller of `AssertCoverage422Async` that meets a coverage refusal (`SendCheckCalendarTestBase`'s classes, `SendCommandBehaviourTests`, `SendCommandNoWriteTests`, `SendCommandTerminatedSubjectTests`) | `kind` is missing |
| A-19 | `S120SkemaSpecRuntimeTests`, the approval's fields | One field missing |
| A-11 | `SendBlankDaysPayrollParityTests` | No `hoursUnderNorm` in the answer |

- **GUARD in CI-1:** A-8, A-10, B-2, B-7 and the 403 in B-3; C-3; C-8; a crashed log write that does not change the answer; a refused routine read in the two new services, which still leaves no line.
- **GATE:** A-3, A-4, A-5, A-12, A-13, A-14, A-19 (server), A-20, A-24, C-6's new direction, and the unit cases of C-7.
- **Local red, no database:** `AuditRowBesideEventGuardTests` lists 14 places: eleven in `ReportingLineEndpoints.cs`, three in `AdminEndpoints.cs`. The page tests, among them A-18 (+26.64 instead of +2.96) and A-21 (the text has no dates).

### Tests that need care

- **A-24, the losing send.** The test holds the month's row locked in its own transaction. The send reads `SUBMITTED`, runs its checks, and waits at its update. The test waits until `pg_stat_activity` shows the send blocked on a lock in its `UPDATE approval_periods`, then approves and commits. Otherwise the send could lose at its first check, which proves nothing. The send must answer 409 on both routes, with the approval and its stored list kept, and no event and no audit row. This needs no change to product code.
- **A-13.** The same method with the employee lock, as `SendConcurrencyTests:539` does.
- **A-11** starts the Backend and Payroll hosts on one database, with the real engine. The same world gives both numbers. The four cases are REF's.
- **A-18 widened** (c2, ruling 1): −3.70 for a part-paid customary day (norm 7.40, credit 3.70), a change of fraction, and a month partly off the scheme.
- **A-21 widened** (c2, ruling 3): cancel; send after accepting; a new list if the days have changed; the row's new status and version.
- **A-22** uses `WithFixedToday`: yesterday and today can be accepted, tomorrow not, also when acknowledged. One more case on `WithFixedInstant` at 23:30 UTC: the day that has begun in Denmark can be accepted.
- **A-25** (c2, ruling 5): a blank day with no agreement configuration in force gives `no-agreement-configuration` and is refused also when acknowledged. A configuration read that fails gives 503.
- **No body.** `/employee-approve` with no body and no content type, and with `{}`, sends a fully covered month as today.
- **M2's test** holds the project's row locked, starts both renames, sees both waiting, then lets go.
- **C-12** has a twin: a cancellation error while the client is connected gives `failure`, with 500 before an answer has started and the sent status after.
- **C-5** always has a positive control: somebody who should see the row does. Two refusals beside it: HR in another organisation, and a person who is HR in A and leader in B when the row belongs to B. For projects the actor in the positive case belongs to another organisation than the project, as a global administrator does. For reporting lines also c2's ruling 4: an actor from A and a line in B, seen by HR in B, with A as the actor's organisation.
- **B-6** puts a trigger in the test's own database that refuses the audit row, and then finds the project unchanged and no event queued.
- **C-11** needs a request that starts its answer and then crashes. Suggestion: a probe placed after the application's own pipeline, on an address no route has. The author checks that it passes through the real log.

### The CI runs

| Run | Content | Expected |
|---|---|---|
| **CI-1** | After W0 | As the table above |
| **CI-2** | Sprint branch after W2 | Green, with browser and Smoke tests. Tests for the W3 tasks are not merged yet |
| **CI-3** | K, after W3 | Green |
| **Close push** | Documents only | Green |

The ten regression parts take about 21 minutes. A skipped test turns its part red. The number of CA2100 warnings (a query given as a variable) may not pass 114.

**Close:** K, CI-3, both lenses at Step 7a against `2dc05fed`, one close commit, the evidence PR closed, then push.

## Deliberate errors

One error at a time in the finished code. The named test must fail with a fitting text. **DB** = needs the private database. They are chosen where a wrong version would look right.

| # | Task | The error | Caught by | DB |
|---|---|---|---|---|
| M1 | 15401 | Order without `COLLATE "C"` | `ProjectOrderTests`: codes `B`, `a`, `AA1`, `Z1`, `AE`, after the test gives the column the sorting rule `"da-x-icu"` in its own database, and first asserts that this rule sorts them differently. The local and CI databases sort like "C" by default, so a plain test would not see this | DB |
| M2 | 15401 | Read the old name on a separate connection, without the lock | `ProjectAuditTests`: two renames at once give one unbroken chain of names | DB |
| M3 | 15401 | Record a rename to the same name | `ProjectAuditTests`: 0 rows | DB |
| M4 | 15401 | Put the 400 before the access check | `ProjectWriteTests`: 403 for the local administrator | DB |
| M5 | 15402 | End of the range = start + 24 hours | `CopenhagenBusinessDateTests`: 25 October 2026 has 25 hours | |
| M6 | 15402 | `<=` at the end | `AuditDateFilterTests`: the instant of the next midnight | DB |
| M7 | 15403 | Log the error's message | `AccessLogCrashTests`: the message is not in the row | DB |
| M8 | 15403 | Write the line with the request's cancellation token | `AccessLogCrashTests`: the cancelled request has a line | DB |
| M9 | 15403 | Swallow the error after logging | `AccessLogCrashTests`: the caller's answer | DB |
| M10 | 15403 | Refusal writer after authorization in Orchestrator | `AccessLogNewHostsTests`: a refused `POST /api/orchestrator/execute` has a line | DB |
| M11 | 15404 | Use the employee's organisation for the actor | `PayrollAuditOrganisationTests`: the actor is from a third organisation | DB |
| M12 | 15404 | Read the organisation before the lock | `PayInputsLockRaceTests`, a run that waited for a transfer | DB |
| M13 | 15405 | Record the browser's dates | `SendBlankDaysRecordTests`: a filled day and a never-blank date | DB |
| M14 | 15405 | Cost = the norm, credit forgotten | `SendBlankDaysPayrollParityTests`: 3.70, not 7.40 | DB |
| M15 | 15405 | Cost with the fraction on the month's first day | Same class, the change of fraction | DB |
| M16 | 15405 | Count days off the flex scheme | Same class, the month partly off | DB |
| M17 | 15405 | Blank = "no rows" | `SendBlankDaysTests`: the row of 0 hours | DB |
| M18 | 15405 | `today` cannot be accepted (`>=`) | `SendBlankDaysTests`, fixed day | DB |
| M19 | 15405 | Accept a day with a reason when it is acknowledged | `SendBlankDaysTests`: no employment record | DB |
| M20 | 15405 | Serve the stored days in every status | `SkemaBlankWeekdaysReadTests`: the returned month | DB |
| M21 | 15405 | Store the list before the conditional update, outside the transaction | `SendBlankDaysRaceTests`: the losing send | DB |
| M22 | 15406 | One place back to the plain queue call | `AuditRowBesideEventGuardTests` | |
| M23 | 15406 | Ask for the id and drop it | Same | |
| M24 | 15406 | The line's organisation as the actor's | `ReportingLineAuditTests`: actor from A, line in B | DB |
| M25 | 15406 | Import: rows for all lines, also those not changed | `ReportingLineImportAuditTests`: a fourth, unchanged person | DB |
| M26 | 15407 | Create in the person's own organisation | `ProjectManagement.test.tsx`: STYX2 chosen, sent to STYX2 | |
| M27 | 15410 | The page works out blank days itself | `useSkema.blankWeekdays.test.ts`: the leaver of 13 March | |
| M28 | 15410 | "Send alligevel" posts straight away | `SkemaPage.blankDays.test.tsx`: another month chosen; a save in flight | |
| M29 | 15411 | Return `message` before the dates | `FollowUpLists.leaverActions.test.tsx` | |
| M30 | 15412 | The mark ignores the status | `TeamOverviewAggregateTests` | DB |
| M31 | 15401 | The project's audit row under the actor's organisation | `ProjectAuditTests`: the actor belongs elsewhere | DB |
| M32 | 15403 | Every cancellation error is "cancelled" | `AccessLogCrashTests`: a timeout while the client is connected | DB |
| M33 | 15405 | The send's update without its status condition | `SendBlankDaysRaceTests`: the losing send | DB |
| M34 | 15405 | The hours include days that cannot be accepted | `SendBlankDaysTests`: a mix of both kinds | DB |
| M35 | 15405 | The body is required | `SendBlankDaysTests`: no body, no content type | DB |
| M36 | 15406 | A new plain queue call of a mapped event in another file | `AuditRowBesideEventGuardTests` | |
| M37 | 15406 | A mapped event's catalogue row removed | The new catalogue direction | |

The database ones run in batches after W1, W2 and W3. A test that does not catch its error is repaired by its `-T` role before CI-3.

## Security and constraint checks

| Task | What the reviewer must look at |
|---|---|
| **15401** | The access check comes first on all three writes. The old row is read bound to the organisation in the address, so a foreign id and an unknown id give the same 404. The 409 names only the organisation the caller may already administer. The picker can offer an organisation where the person is only HR: the write must still answer 403 |
| **15403** | No error text, address parameters or body in the new lines. The order of the two log parts in Orchestrator and External, so a request gives one line and never two. The routes of c2's ruling 6: `POST /api/orchestrator/execute` and `POST /api/external/send`. The Rule Engine stays without a database |
| **15404** | Both organisations: the actor's from the login, the target from the database. No path left that reads one from the request |
| **15405** | The answer about blank days comes after the role and organisation checks. `no-employment-record` names a date the person asked about, never an employment date. The month outside the employment stays free of dates |
| **15406** | The target follows the mapped event, the actor's organisation the login. Whether an import row can show a name to somebody outside its organisation |
| **All three families** | C-5's cases, read against `GetAccessibleOrgsAsync(actor, LocalHR)` in `AuditEndpoints.cs` |

`constraint-validator` runs on every code task before its review: the nine checks of `docs/AGENTS.md`, above all event types in `EventSerializer` (15401), authorization on every route, files inside the declared list, no database in the Rule Engine. Then Step 5a. The `security` agent is not used as a builder.

## Risks when building, dearest first

1. **The send looks right and costs the wrong hours.** The page, the 422 and payroll would then say three different things. A-11 and A-18 use the same examples, and M14 to M16 try the likely mistakes. This is why 15405 is one task with one owner.
2. **A local test writes to port 5432.** `ExternalHostFactory` gives the host no database address (`ExternalSendAuthorizationAndEnvelopeTests.cs:242-275`), so it uses `localhost:5432` from `External/Program.cs:15-16`. Today only its background work tries. After 15403 every request would write a log line there. 15403 gives that factory a closed port on 127.0.0.1 with a one-second timeout, which refuses at once, and the class is not run locally before that.
3. **15405 is on the critical path** and is the largest. If it is late, the three W3 tasks are late. It therefore starts the moment 15401 has merged.
4. **A forgotten table copy.** The new column breaks every test that builds `approval_periods` by hand. Three copies are known, and a test guards them.
5. **Tests that pass and prove nothing.** An audit row "hidden from others" is also hidden when it does not exist. Hence the positive control in every C-5 case.
6. **The guard test is too clever, or too narrow.** It reads the source text of every file under `src` and finds the queue calls and the registered mappers itself; it holds no list of known places. `_deliveries.EnqueueAsync` in payroll (`PayrollExportService.cs:411`, `RetroactiveCorrectionService.cs:629`) is the message queue to the pay system, not events, and is not counted. It must accept the events without a mapper by name (`OvertimeCompensationApplied`, `PeriodCalculationCompleted`, `SegmentManifestCreated`, `EntitlementBalanceAdjusted` and the two "not shown" ones), the three start-up seeders, and `PostgresEventStore`'s own implementation. It fails if a listed event gets a mapper.
7. **Two agents and one generated file.** Only the Orchestrator regenerates, after each merge. A page task starts from the regenerated types.

## For the Orchestrator

No requirement was found that cannot be built. The two points raised in draft 1 are ruled in `.claude/plans/s154/rulings/plan-d1.md` and carried into this text: the import records what an ordinary change records, and a day with recorded hours is never blank.

**Told, not asked**
- **The catalogue has no rows for the three reporting-line events,** although their mappers exist. `UserEnhederChanged` also lacks one; nothing writes it any more. The three rows come with 15406, and the new check exempts `UserEnhederChanged` by name.
- **REF's table of shared files is corrected.** Reporting lines need neither `Program.cs` nor `EventSerializer`. Projects and the send do share `SkemaEndpoints.cs`, which REF did not list.
- **REF's `StructuralModels.cs`** is in `tools/StatsTid.DemoSeed/Model/`.
- **A badly formed request that escapes as an error** may be answered 400 by the server, not 500. K4 follows c2 (500). 15403-T tries one such request. If the line would hold a status the caller did not get, it comes back for a ruling.
- **The status of a cancelled request** is left empty in K4, because no answer was given. REF does not say.

## Revision history

- **Draft 1**, 2026-12-23: for Step 0b. Part A follows the owner's answer A to question 1, so there is no waiting task for it and no payroll safeguard.
- **Draft 1a**, 2026-12-23: the Orchestrator's two rulings (`rulings/plan-d1.md`).
- **Draft 2**, 2026-12-23: Step 0b cycle 1 (`rulings/step0b-c1.md`).
- **Draft 2a**, 2026-12-23: K4, a server timeout after the answer has started (Codex, cycle 2).
- **Draft 2b**, 2026-12-23: Fable's cycle 2 points on K3, K4, K6 and the guard. Step 0b ends here: both lenses approve, no blocker.
- **Draft 2c**, 2026-12-23: K2, an unknown organisation stays 403 (found by 15401-T); M1's codes.
- **Draft 2d**, 2026-12-23: K4, an unreadable request keeps its own status (found by 15403-T).

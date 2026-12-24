# PLAN: Sprint 155, true figures, true approvals and three closed access gaps

*Draft 1, 2026-12-24, by the `planner` (Opus 5.6), for Step 0b. It carries out `.claude/plans/s155/refinement/REFINEMENT-s155-r2.md` ("REF") with the rulings in `.claude/plans/s155/rulings/step4-c1.md` and `step4-c2.md` ("c2"). Later ones win. A-, B-, C- and D-numbers are REF's criteria. Nothing was built or run for this plan.*

| | |
|---|---|
| **Status** | Draft, for Step 0b |
| **Base commit** | `c50530d1`, S154's close. Also the Step 7a base. Work continues from `91341355` on `s155-w0` |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafts: `planner`. Review and rulings: `reviewer` and `adjudicator` on Fable 5.2, the floor. Implementation by role name: `backend-infrastructure` on Opus; `security`, `ux`, `test-qa`, `constraint-validator` on Sonnet. External lens: Codex |
| **Owner rulings** | Three questions are open, see "The owner's three questions". Only 15510 waits for its answer. Standing: reseed, never migrate; at most five review cycles |
| **Baseline** | Run `51478407680` on S154's K: green on every job, regression in ten parts |
| **Size** | 10 tasks, each with a test task before it. No new table, column, event or route |
| **CI** | 4 runs: CI-1, CI-2, CI-3 on K, the close push |

*K is the commit that is reviewed and closed. 5a is the review of one task, 7a the review of the whole sprint.*

## Plain-language summary

After S155 the yearly overview no longer shows a person on vacation as far behind. Skema's figures follow what was just saved, and a refused save says which hours were not stored. A leader can take back their own sent month, and a rejection always has a reason. Hours can only be put on a real project. A new address in the system requires login unless somebody marks it as open, and nobody handles their own vacation settlement.

**The order.** The project check (C1) goes first and alone, because many tests save hours on made-up projects. Then the access and approval work. The figures and the pages come last, because they need the server's answers.

## Rules for the build

1. At most four agents at a time, each in its own worktree **made from `s155-w0`, whose sha is named in the brief**. The agent checks it first. Builds share one lock.
2. No two tasks that run at the same time own the same file.
3. **Tests first.** A `-T` task is written from REF and "Contracts" by an agent that has not seen the code change. The implementer continues on that branch, and the pair merges as one.
4. An implementer never changes an expected value, only constructors and test-host wiring.
5. A code task may start when its `-T` is committed. It merges only after CI-1 has been read. **15506 is the exception:** it merges before CI-1, on its own review and local database runs.
6. Nobody edits `StatsTidWebApplicationFactory.cs`. A test that needs more derives its own host.
7. A contract changes only by ruling.
8. **The sprint is not closed or pushed to master with 15506's refusal but without 15509's row** (c2, 1).

## Contracts

JSON is camelCase. **R/** = `tests/StatsTid.Tests.Regression/`, **U/** = `tests/StatsTid.Tests.Unit/`, **B/** = `src/Backend/StatsTid.Backend.Api/`, **E/** = `B/Endpoints/`, **I/** = `src/Infrastructure/StatsTid.Infrastructure/`, **F/** = `frontend/src/`.

### K1. Hours on a real project (15506, 15509)

- A posted entry whose code is not an active project in the employee's **current** organisation (`ProjectRepository.GetByOrgAsync`, the list Skema offers) answers **422**. Nothing in the save is stored:
  `{ error: "skema_project_unknown", date, projectCode, message }`, `message` = "Timerne den 03-03-2026 kan ikke gemmes: X-99 er ikke et aktivt projekt i medarbejderens organisation."
- **Place:** after the unknown-absence-type check (`E/SkemaEndpoints.cs:1306-1316`), before the engine call, the lock and the transaction. So 400s for shape and dates come before it.
- `cleared.entries` is never checked against projects. All other rules still apply to a clear.
- The page adds the name to `DANISH_SAVE_REFUSALS` in `useSkema.ts` and treats it as any other 422: the cell is put back.
- **Test helper:** `R/TestSupport/ProjectSeed.cs`, `static Task EnsureAsync(string connectionString, string orgId, params string[] codes)`. Plain SQL, repeatable, no host. A second helper of the same kind in Smoke uses the project route or an existing seeded code.

**The row on Skema** (C-3). It is shown when a code with hours in the month is not in `catalogs.projects`, whatever rows the person has chosen.

| Part | Text or behaviour |
|---|---|
| Label | "{code} (ikke et aktivt projekt)" |
| Cells | Read-only |
| Button per cell with hours | Accessible name "Fjern timer på {code}, 3. marts". Uses the existing clear |
| Locked month | The row is shown, without buttons |
| "N skjulte rækker har timer" | Does not count this row |

### K2. Approvals (15504, 15508, 15509)

**Reopen.** Whose month it is decides the path, never the role name. **Own month,** in this order:

| Check | Answer |
|---|---|
| No version header | 428 |
| Unknown month | 404 |
| Departed or switched off | 403, `DepartedSubject.DenyReason`. **Before the access validator** (c2, 5) |
| Approved, exported or not | 403. Employee: "Employee can only reopen EMPLOYEE_APPROVED periods". Others: the "self-reopen…" sentence and the warning in the log |
| Another wrong status | Employee 403 with today's sentence. Others 409 with today's "Cannot reopen period with status…" |
| Sent to payroll, under the row lock | 409 `kind: "payroll-locked"` |
| Approved in between, seen at the update | 409, today's "Period status changed concurrently…". The update runs **only from `EMPLOYEE_APPROVED`** |
| Old version | 412 |

No organisation lock and no approver check on one's own month. **Another's month:** the Employee role is refused first with 403, whatever reporting lines exist. The rest is today's leader path, unchanged. The comment at `ApprovalEndpoints.cs:2207-2214` is rewritten.

**Reject.** The reason is trimmed, then judged. The trimmed text is what is stored. 1000 characters are allowed.

| Case | Answer |
|---|---|
| Empty, only spaces or JSON `null` | 400 `{ error: "reason_required", message: "Skriv en begrundelse." }` |
| Above 1000 | 400 `{ error: "reason_too_long", message: "Begrundelsen må højst være 1000 tegn." }` |

Order: 428, 404, 403 own or sender, 409 status, 403 access, 422 outside employment, **400 reason**, 412. A body with no `reason` field at all is refused by the framework before any of these, as today.

**Dialogs.** "(valgfri)" is gone in both. The confirm buttons ("Afvis måned", "Bekræft afvisning") are off until the trimmed text has a character. HR's placeholder becomes "Begrundelse". Both fields stop at 1000 characters.

**Deadline.** `TeamOverviewEmployeeRow.managerDeadline`, `yyyy-MM-dd`, never null: the stored one, else `InstitutionalDeadlines.ManagerDeadlineFor(month end)`. The page writes "lederfrist 5. april".

**"Genåbn"** is not shown on one's own approved month.

### K3. Small rules (15502, 15503, 15505)

| Rule | Contract |
|---|---|
| Overtime for one day | `>` instead of `>=` at `E/OvertimeEndpoints.cs:195`. End before start is still 400; its text becomes "periodStart must not be after periodEnd" |
| Audit trail when vacation lapses | `ActorPrimaryOrgId` = `actor.OrgId` at `E/VacationSettlementEndpoints.cs:1094`. The target stays the employee's |
| Removing an approver | The count at `E/ReportingLineEndpoints.cs:397-438` and `RootInvariantViolationException` are deleted |
| Text on 409 | "Personens oplysninger er ændret imens. Genindlæs og prøv igen." |
| `relationship` on the ordinary route | Missing, empty or exactly `PRIMARY` works. Anything else: 400 `{ error: "Only PRIMARY can be assigned here; an acting manager is appointed through the acting route" }`. After the 403 for access, before the 428 |

### K4. Own vacation settlement (15503)

403 `{ error: "Access denied", reason }` and one warning with the clause name `own-settlement`. Reason: "Own vacation settlement cannot be handled by the person it concerns; a second administrator must do it".

- **Place:** right after the access check, before body and header checks, on decision, transfer agreement (POST and PUT), reconciliation and payout request.
- **On the reversal** it replaces today's end-date check (`E/SettlementReversalEndpoints.cs:126-137`), in the same place, before the access check, for both ways of reversing. An unknown `mode` is still 422 first.
- One helper in a new file, `E/OwnSettlementRefusal.cs`, beside the pattern in `AdminEndpoints.SelfChangeRefusal`.
- The comments at `TerminationPayoutRequestEndpoints.cs:78-79` and `SettlementReversalEndpoints.cs:44-45` are reversed. A departed person keeps the departed sentence on the other four doors.

### K5. Login is the default (15501)

- The fallback is set in `AuthorizationPolicies.AddStatsTidPolicies`, so all five services get it. **It refuses when in doubt.** Exempt are only: no endpoint at all, and the framework's own 405 and 415 stand-ins. How they are recognised is settled by consult 1.
- `.AllowAnonymous()` on exactly six: `POST /api/auth/login` (Backend), and `GET /health` in Backend, Rule Engine, Payroll, External and Orchestrator.
- A refused unmarked route: 401, one log line, and an audit row where the service has the writer. `PolicyDenialClassifier.cs` is not touched.

### K6. The yearly overview (15507)

`YearOverviewMonth` gets `creditedAbsenceHours` (number or null). `diff` changes meaning. `workedHours` and `normHours` do not.

| Field | Value |
|---|---|
| `diff` | The sum of `computeDayDiff` (`useSkema.ts:1506-1519`) over the days that count and are on the flex scheme. Each day is rounded to two decimals |
| `creditedAbsenceHours` | Over the same days: customary credit plus absence counted, after the room in the day |
| Both null | Future months, months with no day that counts, months wholly outside the scheme |

- `worked` is clock hours, as on Skema's page. The daily cap touches only that term.
- A day without a known norm is left out and no longer blanks the month.
- What is registered later in the current month counts too, for example booked vacation (0) or a closure day (minus the norm), as in Skema. A-3's organisation therefore has no closure day in December.
- **The page:** a row "Fravær medregnet" between "Arbejdstid" and "Diff. fra norm". Null shows "–".

### K7. Skema after a save (15509)

**One round (A2)** = balances, rest warnings and the month's absences. It starts when no save is waiting or unanswered. A save answered while a round is out gives one new round after it. Old figures stay on screen meanwhile. The month's cells are not replaced.

| Situation | Text |
|---|---|
| A read in the round failed or got no answer in 15 seconds | "Saldo, fravær og advarsler kunne ikke opdateres. Tallene kan være gamle." with "Prøv igen" |
| The month read after a failed send, a reopening or a row change got no answer in 15 seconds | "Måneden kunne ikke læses igen. Den på skærmen kan være gammel." with "Læs måneden igen" |

**Late answers (A4).** Each read has a number and a month. After 15 seconds the read is retired: it opens no dialog and starts nothing. It may still refresh the figures of the month on screen if no newer answer has come. The person's own typing is never overwritten.

**A refused save (A3).** The text after the server's reason, replacing "Dage: …":

- "Ikke gemt: Daglig drift, 3. marts, 7,50; Ferie, 4. marts, fjernet." Clock times: "Arbejdstid, 3. marts, 08:00-16:00".
- Then, only for cells that really show the stored value again: "Sat tilbage: Daglig drift, 3. marts."
- Each list names at most five, then " og 2 mere". An *uncertain* save keeps today's sentence, with the cells named after "Det drejer sig om:".

### K8. The leader sees blank days (15510, only on answer A or C)

`TeamOverviewEmployeeRow.blankWeekdays`: list of dates, null when the month is not sent. The list shows "4 tomme dage" ("1 tom dag"); the opened month shows "Tomme dage: 3., 4., 5. og 6. marts". With C, approving such a month asks "Måneden har 4 tomme dage. Godkend alligevel?", once for a bulk approval.

## Consults before code

Both are answered during W0 by the `adjudicator`, and by Codex if in doubt. The answer is written into `rulings/` and into this plan.

### Consult 1, security, before 15501

*Question: how does the fallback recognise the framework's 405 and 415 stand-ins so narrowly that nothing else that can run slips through, on .NET 10?*

**Recommendation.** Exempt only if `context.GetEndpoint()` is null, or all three hold: the endpoint is not a `RouteEndpoint`; its display name is exactly "405 HTTP Method Not Supported" or "415 HTTP Unsupported Media Type"; it carries no metadata. Everything else must be logged in. If a later framework version renames the stand-ins, a 405 becomes a 401 and D-4 turns red. That is the safe direction.

*To confirm:* that the stand-ins have no metadata (assumed, not run); that the request object reaches the policy in all five services; that an *invalid* token on an unknown address still answers 404.

### Consult 2, design, before 15507

*Question: where does the yearly difference get computed, from which building blocks, and may a paid month differ from payroll's recorded figure?*

**1. Not through the engine.** `evaluate-flex` takes one profile and one configuration for the whole period (`EvaluateFlexRequest.cs:7-23`). `evaluate-timeline` can price a change mid-month, but payroll charges every blank weekday and option A does not. It would also cost twelve calls and a copy of payroll's planning in the Backend. **Recommend:** a Backend service built from the shared pure functions, held to the engine by A-2.

**2. A paid month.** **Recommend:** compute it like the others, so the row always follows Skema. Payroll's recorded movement is already on the flex card (`BalanceEndpoints.cs:238-241`). The two can differ when there are blank days nobody accepted.

**3. The shape.** `B/Services/DayDifference.cs`: one pure function for a day, and one reader that takes several people and a period.

| Need | Existing piece |
|---|---|
| Employment records for many people | `DatedRecordTimeline.ReadAsync`: three reads in all, not one per day |
| Configuration per stretch | `DailyNormCalculator.ResolveConfigAsync` |
| Norm and planned hours | `MonthNorm.ForDay`, `ConsumptionCalculator.PlannedHoursOn` |
| Customary days | `ConsumptionCalculator.CustomReader()`: each organisation read once |
| Room, custom credit and absence | `QuotaUseDeriver.AllocateDay` |
| Flex membership | `EmployeeHrFactsRepository.GetOverlappingAsync`, `FlexMembership.IsOnScheme` |
| Accepted blank days | `approval_periods.blank_weekdays`, only when `ApprovalVisibility.IsSubmittedToManager` |

**The trap:** `DayBasisAsync` and `ComputeRangeAsync` each read the employment record once per working day (`ConsumptionCalculator.cs:196`, `DailyNormCalculator.cs:165`). Copying the month read's loop would add about 250 reads per year shown. The timeline avoids that. `normHours` stays on `ComputeRangeAsync`, so it cannot change.

*To confirm:* that `AllocateDay` with clock hours gives the page's figure also when project hours exceed clock hours (the month read uses the larger of the two, `SkemaEndpoints.cs:645-648`); and that a day with a gap in the records is left out here, although `ComputeRangeAsync` throws for it.

## The owner's three questions

| Question | Built on | If the answer is another |
|---|---|---|
| **1.** Which days count in the yearly difference | **A**, the same days as Skema | B: only the choice of days in 15507 and A-3's expected figure change. Best answered before 15507-T starts |
| **2.** Is the leader told about blank days | Nothing. **15510 waits** | A or C: K8 is built. B: dropped. No answer when W3 is otherwise done: it moves to a later sprint |
| **3.** May HR handle their own settlement | **A**, all five doors closed | B: only the reversal. C: K4 is dropped and 15503 is only C3. Reversible at any time before K |

## Task ledger

| Task, role | What, and files it owns | Criteria | After | Size |
|---|---|---|---|---|
| **15506** Real projects. `backend-infrastructure` | K1, server. `E/SkemaEndpoints.cs` | C-1, C-2 | – | S |
| **15501** Login default. `security` | K5. `src/Auth/StatsTid.Auth/AuthorizationPolicies.cs`; `E/ApiEndpoints.cs`; `E/AuthEndpoints.cs`; `Program.cs` in Rule Engine, Payroll, External, Orchestrator (one line each). Outside its usual scope, so authorised here | D-1 to D-4 | 15506, consult 1 | M |
| **15502** Reporting lines. `backend-infrastructure` | K3. `E/ReportingLineEndpoints.cs`; `I/ReportingLineRepository.cs` | C-6, D-5 | 15506 | S |
| **15503** Settlements. `backend-infrastructure` | K4 and the audit trail. `E/VacationSettlementEndpoints.cs`; `E/SettlementReversalEndpoints.cs`; `E/TerminationPayoutRequestEndpoints.cs`; new `E/OwnSettlementRefusal.cs` | C-5, D-6, D-7 | 15506 | S |
| **15504** Approvals, server. `backend-infrastructure` | K2. `E/ApprovalEndpoints.cs`; `B/Contracts/ApprovalResponses.cs` | B-1, B-2, B-3, B-5, B-6, B-8 | 15506 | M |
| **15505** Overtime for one day. `backend-infrastructure` | K3. `E/OvertimeEndpoints.cs` | C-4 | 15506 | XS |
| **15507** Yearly overview. `backend-infrastructure`, then `ux` | K6. New `B/Services/DayDifference.cs`; `E/BalanceEndpoints.cs`; `B/Contracts/BalanceResponses.cs`; `B/Program.cs`. Then `F/pages/ArsoversigtPage.tsx` and `.module.css` | A-1 to A-5 | 15506, consult 2 | L |
| **15508** Dialogs, deadline, approver text. `ux` | K2, K3. `F/pages/approval/TeamOversigt.tsx` and `.module.css`; `F/pages/admin/opfoelgning/FollowUpLists.tsx` and `.module.css`; `F/pages/admin/editPerson/ApproverSection.tsx` | B-7, B-8, C-7 | 15502, 15504, regenerated types | S |
| **15509** Skema. `ux` | K7, K1's row, "Genåbn". `F/pages/SkemaPage.tsx` and `.module.css`; `F/hooks/useSkema.ts`, `useBalanceSummary.ts`, `useCompliance.ts`; `F/components/SkemaGrid.tsx`, `ComplianceWarnings.tsx` and `BalanceSummary.tsx`, each with its `.module.css`; new `F/lib/withinDeadline.ts`, moved from `useProjects.ts:51-59` | A-6 to A-15, B-4, C-3 | 15504, 15506 | L |
| **15510** The leader's view, **QUESTION 2**. `backend-infrastructure`, then `ux` | K8. `E/ApprovalEndpoints.cs` (team overview); `B/Contracts/ApprovalResponses.cs`; `F/pages/approval/TeamOversigt.tsx` and `.module.css` | B-9 | The answer, 15504, 15508 | S |
| **15511 to 15514** | Reserved for what the reviews find | | | |

**15509 is built in this order,** each part committed alone: late answers (A4), the round (A2), refused cells (A3), the row and "Genåbn". If A3 is cut, nothing after it needs changing.

### Tests first

Role `test-qa`; 15508-T, 15509-T and the page half of 15507-T and 15510-T are `ux`. Test files belong to the `-T` task and then to the implementer on the same branch.

| Task | New | Existing tests it changes |
|---|---|---|
| **15506-T** | `R/TestSupport/ProjectSeed.cs`; `R/Skema/SkemaUnknownProjectTests` | See "Made-up project codes" |
| **15501-T** | `U/Security/RouteAccessCheckTests` (the checker itself); `R/Security/RouteAccessRuleTests`, `LoginDefaultTests`, for five services | `U/Security/AuthorizationPolicyTests` gets a case, none changes |
| **15502-T** | `R/ReportingLine/ApproverRemovalTests`, `ActingThroughOrdinaryRouteTests` | The comment at `R/Security/OrganisationDriftGuardRoutesTests.cs:555-582` |
| **15503-T** | `R/Settlement/OwnSettlementRefusalTests`, `ForfeitAuditOrganisationTests` | The comments at `TerminationPayoutRequestEndpointTests.cs:326` and `SettlementReversalEndpointTests.cs:248`. Its two own-record tests (`:253`, `:282`) stay green: the new sentence also says "second administrator" |
| **15504-T** | `R/Approval/ReopenOwnMonthTests`, `RejectReasonTests`; cases in `TeamOverviewAggregateTests` | The field count in the comment and name at `S116ApprovalSpecRuntimeTests:288` |
| **15505-T** | A case in `R/Contracts/S116OvertimePreApprovalSpecRuntimeTests` | None |
| **15507-T** | `R/Balance/YearOverviewDifferenceTests`, `YearOverviewDifferenceReadsTests`, `YearOverviewEngineParityTests`; `F/hooks/__tests__/useSkema.yearDifference.test.ts`; cases in `ArsoversigtPage.test.tsx` | The new field in `ArsoversigtPage.test.tsx:52, :55, :309`, `useYearOverview.test.ts`, `employeeTypedWire.test.ts` |
| **15508-T** | Cases in `TeamOversigt.test.tsx`, `FollowUpLists.version.test.tsx`, `F/pages/admin/__tests__/LifecycleSections.test.tsx` | Rejections without a reason: `TeamOversigt.test.tsx:681-707`, `TeamOversigt.version.test.tsx:136-142, :488-501` and the cases after it, `FollowUpLists.version.test.tsx:75-81` |
| **15509-T** | In `F/pages/__tests__/`: `SkemaPage.figuresAfterSave`, `.lateAnswers`, `.refusedCells`, `.unknownProject`, `.ownApprovedMonth` (`.test.tsx`) | "Dage: …" in `SkemaPage.test.tsx` and `SkemaPage.blankDays.test.tsx:310`; tests that count reads after a save |
| **15510-T** | Cases in `TeamOverviewAggregateTests` and `TeamOversigt.test.tsx` | None |

**Made-up project codes** (15506-T). The code stays as it is, and `ProjectSeed` makes it real. No expected value changes.

- *Outbox:* `ProjectionParityTests`, `SkemaCellDateRangeGuardTests`. *Skema:* `ChildSickSaveTests`, `PaidAbsenceDayBoundTests`, `SkemaCellClearTests`, `SkemaCellSupersessionTests`, `SkemaFullDayOnlyGuardTests`.
- *Security:* `DepartedSelfServiceTests`, `DepartedSelfServiceElevatedTests`, `EmploymentWindowRegistrationGateTests`, `TerminatedEmployeeAccessTests`. *Other:* `SkemaSaveMonthLockMatrixTests`, `PublisherStallReadYourWriteTests`, `LeaverGraceTests`, `AgreementCodeHttpDeterminismTests`; `SmokeTests.cs:149, :185`.
- `SendBlankDaysRaceTests` uses `DRIFT-01`, which is seeded per organisation (`init.sql:1361-1377`); check its organisation.
- 47 test files name the save route, and some build the code in a helper. **CI-1 finds the rest:** any red test with `skema_project_unknown` is a missed one.

### Shared files

| File | Tasks, in order |
|---|---|
| `ApprovalEndpoints.cs`, `ApprovalResponses.cs`, `TeamOverviewAggregateTests` | 15504, 15510 |
| `TeamOversigt.tsx`, `.module.css`, `TeamOversigt.test.tsx` | 15508, 15510 |
| `B/Program.cs` | 15507 only. 15501 marks the Backend's routes in their own files |
| `SettlementReversalEndpointTests`, `TerminatedEmployeeAccessTests` | 15503-T and 15506-T, one file each |
| `docs/api/openapi.json`, `F/lib/api-types.ts` | The Orchestrator, at the merge |

## Waves

| Wave | Side by side, at most four | Ends with |
|---|---|---|
| **W0a** | 15506-T, then 15506, alone in the code. Meanwhile the two consults, and the Orchestrator runs D-4's calls | 15506 merged to `s155-w0` |
| **W0b** | 15501-T, 15503-T, 15504-T, 15507-T. As places come free: 15502-T with 15505-T | CI-1 |
| **W1** | 15501, 15502, 15503, 15504. As places come free: 15508-T, 15509-T | Merged after CI-1 is read. Types regenerated |
| **W2** | 15505, 15507, 15508, 15509 | CI-2 |
| **W3** | 15510-T and 15510, only on answer A or C | K, CI-3 |

15509 is the longest chain: 15504 merges first in W1. 15507's page half starts when its server half is committed and the types are regenerated on its branch.

**What is cut first:** A3 (criteria A-13, A-14), then 15510. If C-3's row is cut, 15506's refusal is reverted too; the test helper stays. Part D and B1 to B3 are not cut.

## Files only the Orchestrator writes

| Gate | File |
|---|---|
| **Merge of 15501** | `docs/SECURITY.md`: login is the default, the six open routes |
| **Merge of 15503** | `docs/SECURITY.md`: own settlement needs a second person |
| **Merge of 15502** | ADR-035: a note at line 78 that the one-top rule is gone (line 43) |
| **Merge of 15504, 15506, 15507, 15510** | `openapi.json`, `api-types.ts` |
| **Close** | QUAL-317, 318, 319, 321, 330, 358, BF-027; SEC-065, 081, 083. QUAL-359 (the leader's list and absence) stays open. `docs/FRONTEND.md`, also lines 319-320, which describe old behaviour. HRP register: the settlement rows, now with a second person. Performance register: the year overview's new time. QUALITY, sprint INDEX, `SPRINT-155.md`, the model-routing row |

## Evidence

| Kind | Where |
|---|---|
| Unit, vitest, tsc, lint, typecheck:e2e, build | Locally, at every gate. `VITEST_FS_MODULE_CACHE=false` when a deliberate error is tried |
| Regression with a database | First on a private PostgreSQL 16 on its own port, run by the Orchestrator. Reported as "local PG16 green, CI-pending" |
| Only CI | Docker, Smoke, browser tests, and the whole suite together |

**Never locally:** `DesignatedApproverCopenhagenDayTests`, `ManagerVikarEngineTests`, `ReportingLineRepositoryTests` and all of Smoke, which use port 5432.

**RED** compiles today and fails for the stated reason. **GUARD** passes today. **GATE** needs something the sprint creates; it goes in the `-T` branch's last commit, outside CI-1. Trait: `[Trait("S155","RED"|"GUARD"|"GATE")]`.

### What must be red

Branch `ci/s155-w0`: `s155-w0` with 15506 merged, plus the RED and GUARD regression tests. Page tests are shown red locally. **Any other red test, or another text, stops the merges until it is explained.**

| Criterion | Test class | Expected failure today |
|---|---|---|
| C-1 | `SkemaUnknownProjectTests`, locally on `c50530d1`, before CI-1 | Expected 422, actual 200, three times |
| A-1 | `YearOverviewDifferenceTests` | Expected 0, actual −111.00 |
| A-2 | Same, the server's figure | Expected the hand-computed figure; the text names it |
| A-3 | Same, fixed day 3 December | Expected 0, actual the month's norm less two days |
| A-4, start on the 15th | Same | Expected a number, actual null |
| B-1 | `ReopenOwnMonthTests` | Expected 200, actual 403 |
| B-2, leader and HR without access: a payroll record, approved in between, old version | Same | Expected 409 or 412, actual 403 |
| B-5 | `RejectReasonTests` | Expected 400, actual 200; spaces stored |
| B-6, empty reason and old version | Same | Expected 400, actual 412 |
| B-8 | `TeamOverviewAggregateTests` | `managerDeadline` missing |
| C-4 | `S116OvertimePreApprovalSpecRuntimeTests` | Expected 201, actual 400 |
| C-5 | `ForfeitAuditOrganisationTests` | Expected X, actual Y |
| C-6 | `ApproverRemovalTests` | Expected 200, actual 409 "multiple roots" |
| D-1 | `RouteAccessRuleTests` | Lists the six open routes: no rule and no open mark |
| D-2 | `LoginDefaultTests` | Expected 401, actual 200, GET and POST |
| D-5 | `ActingThroughOrdinaryRouteTests` | Expected 400, actual 201 for `ACTING`. The unknown value's text is taken from the run |
| D-6 | `OwnSettlementRefusalTests` | Expected 403, actual another status, per door and role |
| D-7, active | Same | Expected 403, actual 404 or 422 |

- **RED on the page, locally:** A-1 (no row), A-6 to A-9, A-11 (the dialog), A-12 to A-14, B-4, B-7, B-8, C-3, C-7.
- **GUARD:** A-2's page and engine figures, A-4's "–" and "Arbejdstid" where they hold today, A-5, A-10, A-15, the rest of B-2, B-3, the rest of B-6, C-2, D-3, D-4, D-7 departed.
- **B-9** is written in W3 and shown red locally there.

### Tests that need care

- **D-4.** Six calls without login, per service: GET and POST to an unknown address; the wrong method on a protected and on an open address; the wrong content type on a protected and on an open POST. Where a service has no such address the call is left out: only the Backend has an open POST. The Orchestrator runs them on `c50530d1` in W0a. **The statuses, log lines and audit rows seen are written as plain values in the test.** A wrong content type may be answered by the stand-in or by the real route; the run decides which.
- **D-2.** The added route must be found by routing as our own are. S154's `AccessLogProbe` places probes on addresses *no route has*, so it cannot be copied as it is.
- **A-2.** The fixture has no blank day that nobody accepted, because payroll charges those. The hand calculation stands in the test, day by day. The engine leg follows `SendBlankDaysPayrollParityTests`.
- **A-5** counts configuration reads with a wrapper around the lookup, the method of `ScreenNoRecordRosterOrderTests.cs:102` (which counts refusals only). It also counts reads of employment records.
- **B-2, own exported month** is approved, so it answers 403. The payroll 409 is shown on *another* person's approved and exported month (c2, 4). For one's own month a payroll record is placed beside a month still `EMPLOYEE_APPROVED`, straight in the database, to reach the lock.
- **B-2, approved in between:** the test holds the row, starts the reopening, waits until it is seen blocked, then approves and commits. Expected 409, the approval stands, no event.
- **A-11, A-12:** both a late success and a late failure after the 15 seconds, *without* changing month, open no dialog (c2, 6). A late success may refresh the figures.
- **D-6** for a global administrator needs the actor to be the subject, with a settlement of their own.

### The CI runs

| Run | Content | Expected |
|---|---|---|
| **CI-1** | After W0b | As the table above |
| **CI-2** | Sprint branch after W2 | Green, with browser and Smoke tests |
| **CI-3** | K | Green |
| **Close push** | Documents only | Green |

**Time.** There is no fixed budget. The two timing classes only print. Today: year overview 386 ms, Skema month read 113 ms (`performance-finding-register.md:38`). The Orchestrator compares CI-2 with S154's last run. If the year overview's median is above 1.5 times that, it is registered and judged before K.

**Close:** K, CI-3, both lenses at Step 7a against `c50530d1`, one close commit, the evidence PR closed, then push.

## Deliberate errors

One at a time in the finished code. The named test must fail with a fitting text. **DB** = needs the private database.

| # | Task | The error | Caught by | DB |
|---|---|---|---|---|
| M1 | 15506 | The check also covers cleared cells | `SkemaUnknownProjectTests`, C-2 | DB |
| M2 | 15506 | Closed projects count as real | Same, C-1 | DB |
| M3 | 15501 | Exempt everything that is not in the list of named policies | `LoginDefaultTests`, D-2 | |
| M4 | 15501 | Exempt only "no endpoint" | Same, D-4: 405 becomes 401 | DB |
| M5 | 15501 | One `/health` loses its open mark | Same, D-3 | |
| M6 | 15501 | A seventh route is marked open | `RouteAccessRuleTests` | |
| M7 | 15502 | `ACTING` is quietly made `PRIMARY` | `ActingThroughOrdinaryRouteTests` | DB |
| M8 | 15503 | The check after the version header | `OwnSettlementRefusalTests`, no header | DB |
| M9 | 15503 | The reversal is checked only with an end date | Same, the bare reversal | DB |
| M10 | 15503 | The target also becomes the actor's organisation | `ForfeitAuditOrganisationTests` | DB |
| M11 | 15504 | Own month may be reopened from approved | `ReopenOwnMonthTests`, approved in between | DB |
| M12 | 15504 | The Employee role is not refused first on another's month | Same, B-3: an employee recorded as the approver | DB |
| M13 | 15504 | Own month asks the active-only access validator before the departed check | Same: a switched-off leader gets "Target employee not found" | DB |
| M14 | 15504 | The payroll lock left out on one's own month | Same, the month with a payroll record | DB |
| M15 | 15504 | The reason judged first | `RejectReasonTests`, B-6 | DB |
| M16 | 15504 | The stored deadline is ignored | `TeamOverviewAggregateTests`, B-8 | DB |
| M17 | 15507 | The daily cap left out | `YearOverviewDifferenceTests`, A-2 | DB |
| M18 | 15507 | Days outside the scheme counted | Same, A-2 and A-4 | DB |
| M19 | 15507 | Absence counted without the room in the day | Same, A-2 | DB |
| M20 | 15507 | A closure day with nothing registered left out | Same, A-2 | DB |
| M21 | 15507 | Configuration read per day | `YearOverviewDifferenceReadsTests`, A-5 | DB |
| M22 | 15508 | The button looks at the untrimmed text | TO and FL tests: only spaces | |
| M23 | 15509 | The round's number not compared | `.figuresAfterSave`, A-8 | |
| M24 | 15509 | A failed round marks the save as failed | Same, A-9 | |
| M25 | 15509 | **Sending waits for the round** (c2, 7) | `.lateAnswers`, A-10: a hanging read | |
| M26 | 15509 | **Sending does not look at a refused save when a round is out** (c2, 7) | Same, A-10: a refused save | |
| M27 | 15509 | The month is not compared before the dialog opens | Same, A-11 | |
| M28 | 15509 | The time limit frees the page but does not retire the read | Same, A-12: late answer without navigation | |
| M29 | 15509 | Every refused cell is called "sat tilbage" | `.refusedCells`, A-14 | |
| M30 | 15509 | The row is shown only for chosen projects | `.unknownProject`, C-3 | |
| M31 | 15510 | The mark ignores the status | `TeamOverviewAggregateTests`, B-9 | DB |

A test that does not catch its error is repaired by its `-T` role before CI-3.

## Security and constraint checks

| Task | What the reviewer must look at |
|---|---|
| **15501** | The exemption is as narrow as consult 1 says. The six marks, and no seventh. Containers start (`docker-compose.yml:43, :59, :83, :108, :131` call `/health`) |
| **15502** | 403 for access comes before 400 for the value. The other routes to an acting manager are unchanged |
| **15503** | All five doors, both forms of the transfer route. No date or amount in the refusal |
| **15504** | One's own approved month cannot be reopened by any role or race. The Employee role never reaches another's month |
| **15507** | Unaccepted blank days are not shown to a leader for a month not sent. The overview's access rules are untouched |

`constraint-validator` runs on every code task before its review, then Step 5a. Codex reviews 15501, 15503, 15504, 15507 and 15509 at 5a; the others at 7a.

## Risks, dearest first

1. **15509 changes Skema's save and send order,** where most findings in S152 to S154 came from. It is alone in those files, built in four commits, and fenced by A-8 to A-12 and A-15.
2. **The yearly figure is a third place that adds up a day.** A-2 holds all three to one hand-computed figure, and M17 to M20 try the likely mistakes.
3. **15506 turns more tests red than the list.** CI-1 is read for `skema_project_unknown` first, before anything else is judged.
4. **A wrong exemption in 15501** either opens a forgotten route or turns 405 into 401. Consult 1, D-2 and D-4 each guard one side.
5. **15507 makes the page slow again,** as before F10. A-5 and the time comparison.

## For the Orchestrator

**Where the rulings and the code do not quite meet**
- **c2, 3 speaks of "the six calls"; REF's D-4 has four kinds.** Drafted as six: the two last kinds each on a protected and an open address. *To confirm.*
- **c2, 4, one's own month and payroll.** In real use a month sent to payroll is always approved, so the lock on one's own month never decides. The check stays, and is tested with a constructed row.
- **The reversal answers before the access check,** unlike the other four doors. A departed person who tries a bare reversal of their own settlement then gets the settlement sentence, not the departed one. Still 403.

**Settled by reading, was "not checked" in REF**

| Point | Result |
|---|---|
| Yearly overview tests | None expects a minus for blank days. `YearOverviewTests.cs:198-252` has a fully worked month and stays. Three page test files need the new field |
| Empty reasons | Every server test and the browser test (`approval.spec.ts:427-431`) send one, also `MonthVersionTestBase.ActAsync`. Page tests that do not are listed under 15508-T |
| Unknown addresses | The tests for retired routes are all logged in, so the default does not touch them. The small test hosts with probes already mark their routes |
| Project codes | 15 regression classes and Smoke are known, listed under 15506-T |
| Time budget | None exists. See "The CI runs" |

**Told, not asked**
- `security` runs on Sonnet and builds 15501, as REF says. Consult 1 is therefore answered by the `adjudicator`, so nobody approves their own answer.
- REF's question about the leader's list is already registered as QUAL-359.

## Revision history

- **Draft 1**, 2026-12-24: for Step 0b.

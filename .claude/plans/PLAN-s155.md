# PLAN: Sprint 155, true figures, true approvals and three closed access gaps

*Draft 2, 2026-12-24, by the `planner` (Opus 5.6). It carries out `.claude/plans/s155/refinement/REFINEMENT-s155-r2.md` ("REF") with the rulings in `.claude/plans/s155/rulings/`: `step4-c1.md`, `step4-c2.md` ("c2"), `step0b-c1.md` and `consults-w0.md`. Later ones win. A-, B-, C- and D-numbers are REF's criteria. Nothing was built or run for this plan.*

| | |
|---|---|
| **Status** | Draft 2, after Step 0b cycle 1 (Codex BLOCKED, Fable APPROVED-WITH-WARNINGS) |
| **Base commit** | `c50530d1`, S154's close. Also the Step 7a base. Work continues from `91341355` on `s155-w0` |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafts: `planner`. Review and rulings: `reviewer` and `adjudicator` on Fable 5.2, the floor. Implementation by role name: `backend-infrastructure` and `rule-engine` on Opus; `security`, `ux`, `test-qa`, `constraint-validator` on Sonnet. External lens: Codex |
| **Owner rulings** | Three questions are open, see "The owner's three questions". Only 15510 waits for its answer. Told, not asked: a leader sees no yearly difference for a month that is not sent. Standing: reseed, never migrate; at most five review cycles |
| **Baseline** | Run `51478407680` on S154's K: green on every job, regression in ten parts |
| **Size** | 11 tasks. Ten have a test task before them; 15511 changes no behaviour and is held by the existing flex tests. No new table, column, event or route |
| **CI** | 5 runs: CI-0 on 15506's branch, CI-1, CI-2, CI-3 on K, the close push |

*K is the commit that is reviewed and closed. 5a is the review of one task, 7a the review of the whole sprint.*

## Plain-language summary

After S155 the yearly overview no longer shows a person on vacation as far behind. Skema's figures follow what was just saved, and a refused save says which hours were not stored. A leader can take back their own sent month, and a rejection always has a reason. Hours can only be put on a real project, and a figure too small to be stored is refused. A new address in the system requires login unless somebody marks it as open, and nobody handles their own vacation settlement.

**The order.** The project check (C1) goes first and alone, because many tests save hours on made-up projects. The whole regression suite is run on it before anything is built on top. Then the access and approval work. The figures and the pages come last, because they need the server's answers.

## Rules for the build

1. At most four agents at a time, each in its own worktree **made from `s155-w0`, whose sha is named in the brief**. The agent checks it first. Builds share one lock.
2. No two tasks that run at the same time own the same file.
3. **Tests first.** A `-T` task is written from REF and "Contracts" by an agent that has not seen the code change. The implementer continues on that branch, and the pair merges as one.
4. An implementer never changes an expected value, only constructors and test-host wiring.
5. A code task may start when its `-T` is committed. It merges only after CI-1 has been read. **15506 is the exception:** it merges before CI-1, after its own review and a green **CI-0**: the whole regression suite, in the cloud, on its branch, with no `skema_project_unknown` in the log.
6. Nobody edits `StatsTidWebApplicationFactory.cs`. A test that needs more derives its own host.
7. A contract changes only by ruling.
8. **The sprint is not closed or pushed to master with 15506's refusal but without 15509's row** (c2, 1).

## Contracts

JSON is camelCase. **R/** = `tests/StatsTid.Tests.Regression/`, **U/** = `tests/StatsTid.Tests.Unit/`, **B/** = `src/Backend/StatsTid.Backend.Api/`, **E/** = `B/Endpoints/`, **I/** = `src/Infrastructure/StatsTid.Infrastructure/`, **F/** = `frontend/src/`.

### K1. Hours on a real project (15506, 15509)

- A posted entry whose code is not an active project in the employee's **current** organisation (`ProjectRepository.GetByOrgAsync`, the list Skema offers) answers **422**. Nothing in the save is stored:
  `{ error: "skema_project_unknown", date, projectCode, message }`, `message` = "Timerne den 03-03-2026 kan ikke gemmes: X-99 er ikke et aktivt projekt i medarbejderens organisation."
- **Place:** after the unknown-absence-type check (`E/SkemaEndpoints.cs:1306-1316`), before the engine call, the lock and the transaction. So 400s for shape and dates come before it.
- **The check holds at the moment it is made.** Hours saved while a project is being closed are the same as hours saved a second earlier: they are stored, and the row below handles them. No lock.
- **Hours too small to store** (ruling 18). The column holds four decimals, so `0,00001` is stored today as 0, and payroll then counts a full absence day. A posted entry or absence is judged as it is stored, `Math.Round(hours, 4, MidpointRounding.AwayFromZero)`, at `E/SkemaEndpoints.cs:1077, :1098`. If that is 0 or less: the existing 400 `skema_cell_hours_not_positive`. The rounding mode must be named: the database rounds 0.00005 up to 0.0001, C#'s default rounds it to 0. The limit of 24 is unchanged.
- `cleared.entries` is never checked against projects. All other rules still apply to a clear.
- The page adds the name to `DANISH_SAVE_REFUSALS` in `useSkema.ts` and treats it as any other 422: the cell is put back.
- **Test helper:** `R/TestSupport/ProjectSeed.cs`, `static Task EnsureAsync(string connectionString, string orgId, params string[] codes)`. Plain SQL, `ON CONFLICT DO NOTHING`, no host. Smoke uses the seeded `DRIFT-01`.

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
| Departed or switched off | 403, `DepartedSubject.DenyReason`. **Before the access validator** (c2, 5). *Visible difference:* a departed leader's own approved month answers the "self-reopen…" sentence today (`E/ApprovalEndpoints.cs:2064`) |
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

- **Order on all five doors:** the access check, then this check, then body and headers. The doors are decision, transfer agreement (POST and PUT), reconciliation, payout request and reversal.
- **On the reversal** it replaces today's end-date check (`E/SettlementReversalEndpoints.cs:126-137`) and moves behind the access check, for both ways of reversing. The check of `mode` (`:107-125`), which comes first today, moves behind it too.
- A departed person therefore gets the departed sentence on every door.
- One helper in a new file, `E/OwnSettlementRefusal.cs`, beside the pattern in `AdminEndpoints.SelfChangeRefusal`.
- The comments at `TerminationPayoutRequestEndpoints.cs:78-79` and `SettlementReversalEndpoints.cs:44-45` are reversed.

### K5. Login is the default (15501)

- The fallback is set in `AuthorizationPolicies.AddStatsTidPolicies`, so all five services get it. It is built as consult 1 rules, and it refuses when in doubt.
- `.AllowAnonymous()` on exactly six: `POST /api/auth/login` (Backend), and `GET /health` in Backend, Rule Engine, Payroll, External and Orchestrator.
- **`RouteAccessRuleTests` demands two things** over all five services' routes: each of these six carries the open mark, and no other route does. Every other route has a named rule.
- A refused unmarked route: 401, one log line, and an audit row where the service has the writer. `PolicyDenialClassifier.cs` is not touched.

### K6. The yearly overview (15507)

`YearOverviewMonth` gets `creditedAbsenceHours` (number or null). `diff` changes meaning. `workedHours` and `normHours` do not.

| Field | Value |
|---|---|
| `diff` | The sum of Skema's day difference (`computeDayDiff`, `useSkema.ts:1506-1519`) over the days that count and are on the flex scheme. Worked hours are rounded to two decimals per day (`AllocationBalance.Round`), and so is each day's difference |
| `creditedAbsenceHours` | Over the same days: customary credit plus absence counted, after the room in the day |
| Both null | Future months, months with no day that counts, months wholly outside the scheme, and **for a leader every month that is not sent**. One's own and HR's view are not blanked |

- `worked` is clock hours, as on Skema's page. The daily cap touches only that term.
- **Who counts as a leader** is decided by `ApprovalReadTier.ClassifyMonthViewTierIncludingTerminatedAsync` (`B/ApprovalReadTier.cs:93`), and "sent" by `ApprovalVisibility.IsSubmittedToManager`, both as in Skema. Months' statuses are read **after** the hours, so a month reopened in between is withheld.
- A day without a known norm is left out and no longer blanks the month. A gap that fails the request today still does.
- What is registered later in the current month counts too, for example booked vacation (0) or a closure day (minus the norm), as in Skema. A-3's organisation therefore has no closure day in December.
- **The page:** a row "Fravær medregnet" between "Arbejdstid" and "Diff. fra norm". Null shows "–".
- **Two things the reader may notice.** A future month shows "–" here, while Skema shows a figure for it. And the rows do not add up in general (the daily cap, days outside the scheme), so the page must not say that they do.

### K7. Skema after a save (15509)

**One round (A2)** = balances, rest warnings and the month's absences. It starts when no save is waiting or unanswered, **also while an older round is out**. Sending never waits for a round. Old figures stay on screen meanwhile. The month's cells are not replaced.

| Situation | Text |
|---|---|
| A read in the round failed or got no answer in 15 seconds | "Saldo, fravær og advarsler kunne ikke opdateres. Tallene kan være gamle." with "Prøv igen" |
| The month read after a failed send, a reopening or a row change got no answer in 15 seconds | "Måneden kunne ikke læses igen. Den på skærmen kan være gammel." with "Læs måneden igen" |

**Late answers (A4).** Each read is numbered by itself and knows its month. An older answer never replaces a newer one. After 15 seconds the read is retired: it opens no dialog and starts nothing. It may still refresh the figures of the month on screen if no newer answer has come. The person's own typing is never overwritten.

**A refused save (A3).** The text after the server's reason, replacing "Dage: …":

- "Ikke gemt: Daglig drift, 3. marts, 7,50; Ferie, 4. marts, fjernet." Clock times: "Arbejdstid, 3. marts, 08:00-16:00".
- Then, only for cells that really show the stored value again: "Sat tilbage: Daglig drift, 3. marts."
- Each list names at most five, then " og 2 mere". An *uncertain* save keeps today's sentence, with the cells named after "Det drejer sig om:".

### K8. The leader sees blank days (15510, only on answer A or C)

`TeamOverviewEmployeeRow.blankWeekdays`: list of dates, null when the month is not sent. The list shows "4 tomme dage" ("1 tom dag"); the opened month shows "Tomme dage: 3., 4., 5. og 6. marts". With C, approving such a month asks "Måneden har 4 tomme dage. Godkend alligevel?", once for a bulk approval.

## Consults, ruled

Both are ruled by the `adjudicator`, 2026-12-24. The reasons are in `rulings/consults-w0.md`.

**Consult 1, security (15501).** The default is one requirement and one handler in `StatsTid.Auth`, set as the fallback policy in `AddStatsTidPolicies`. It is met when the caller is logged in, when the request has no endpoint, or when the endpoint is the framework's own 405 or 415 stand-in. A stand-in is recognised only when all four hold: it is not a `RouteEndpoint`; its display name is exactly `405 HTTP Method Not Supported` or `415 HTTP Unsupported Media Type`; its metadata is empty; its delegate's method is declared in the assembly that holds `RouteEndpoint`. If the resource handed to the handler is not an `HttpContext`, nothing is exempt. The 406 stand-in is not exempt. No `RequireAuthorization()` on route groups. Known limit, recorded under SEC-081: middleware that answers by itself, without an endpoint, is outside any policy. Tests: a small-host matrix (`LoginDefaultHostTests`), and D-4 gains an invalid and an expired token.

**Consult 2, design (15507, 15511).** The yearly difference is computed in the Backend, day by day, as Skema does, also for a paid month; not through the engine. The one-day arithmetic is not copied into the Backend. The daily cap on counted work and `counted + credits − (norm − reduction)` become one pure function in `SharedKernel/Calendar` (Rule Engine agent), which `FlexBalanceRule.Settle` calls too. `B/Services/DayDifference.cs` holds only which days count, the reads and the sums. Worked is clock hours, rounded per day with `AllocationBalance.Round`, and handed uncapped to `QuotaUseDeriver.AllocateDay`; never the month read's larger-of-two figure or its `creditedHours`. The reader also reads the year's project-hour rows, because a day with project hours and no clock time counts. A record gap is not swallowed: `ComputeRangeAsync` runs first and fails the request as today. A-2's fixture has project hours equal to clock hours on every worked day and no zero-hour absence row.

**The pieces 15507 uses.** All were checked: they exist, and the Backend can call them as they are. No repository file changes.

| Need | Existing piece |
|---|---|
| Employment records | `DatedRecordTimeline.ReadAsync` (`DailyNormCalculator.cs:746`): three reads for the whole year |
| Configuration per stretch | `DailyNormCalculator.ResolveConfigAsync` |
| Norm and planned hours | `MonthNorm.ForDay`, `ConsumptionCalculator.PlannedHoursOn` |
| Customary days | `ConsumptionCalculator.CustomReader()`: each organisation read once |
| Room, customary credit and absence | `QuotaUseDeriver.AllocateDay` |
| The day's sum | 15511's function |
| Flex membership | `EmployeeHrFactsRepository.GetOverlappingAsync`, `FlexMembership.IsOnScheme` |
| Project hours | `TimeEntryProjectionRepository.GetByEmployeeAndDateRangeAsync`, one read |
| Clock times, absences | `WorkTimeProjectionRepository`, `AbsenceProjectionRepository`, one read each |
| Accepted blank days and status | `ApprovalPeriodRepository.GetByEmployeeAsync`, all months in one read |

**The trap:** `DayBasisAsync` and `ComputeRangeAsync` each read the employment record once per working day (`ConsumptionCalculator.cs:196`, `DailyNormCalculator.cs:165`). Copying the month read's loop would add about 250 reads per year shown. `normHours` stays on `ComputeRangeAsync`, so it cannot change.

## The owner's three questions

| Question | Built on | If the answer is another |
|---|---|---|
| **1.** Which days count in the yearly difference | **A**, the same days as Skema | B: only the choice of days in 15507 and A-3's expected figure change. Best answered before 15507-T starts |
| **2.** Is the leader told about blank days | Nothing. **15510 waits** | A or C: K8 is built. B: dropped. No answer when W3 is otherwise done: it moves to a later sprint |
| **3.** May HR handle their own settlement | **A**, all five doors closed | B: only the reversal. C: K4 is dropped and 15503 is only C3. Reversible at any time before K |

## Task ledger

| Task, role | What, and files it owns | Criteria | After | Size |
|---|---|---|---|---|
| **15506** Real projects. `backend-infrastructure` | K1, server. `E/SkemaEndpoints.cs` | C-1, C-2, ruling 18 | – | M |
| **15511** The shared day sum. `rule-engine` | Consult 2. One new file in `src/SharedKernel/StatsTid.SharedKernel/Calendar/`; `FlexBalanceRule.cs` (`:134-148`) calls it. Every flex test passes unchanged | GUARD: flex tests | – | S |
| **15501** Login default. `security` | K5. `src/Auth/StatsTid.Auth/AuthorizationPolicies.cs` and new files for the requirement and handler beside it; `B/ApiEndpoints.cs`; `E/AuthEndpoints.cs`; `Program.cs` in Rule Engine, Payroll, External, Orchestrator (one line each). Outside its usual scope, so authorised here | D-1 to D-4 | 15506 | M |
| **15502** Reporting lines. `backend-infrastructure` | K3. `E/ReportingLineEndpoints.cs`; `I/ReportingLineRepository.cs` | C-6, D-5 | 15506 | S |
| **15503** Settlements. `backend-infrastructure` | K4 and the audit trail. `E/VacationSettlementEndpoints.cs`; `E/SettlementReversalEndpoints.cs`; `E/TerminationPayoutRequestEndpoints.cs`; new `E/OwnSettlementRefusal.cs` | C-5, D-6, D-7 | 15506 | S |
| **15504** Approvals, server. `backend-infrastructure` | K2. `E/ApprovalEndpoints.cs`; `B/Contracts/ApprovalResponses.cs` | B-1, B-2, B-3, B-5, B-6, B-8 | 15506 | M |
| **15505** Overtime for one day. `backend-infrastructure` | K3. `E/OvertimeEndpoints.cs` | C-4 | 15506 | XS |
| **15507** Yearly overview. `backend-infrastructure`, then `ux` | K6. New `B/Services/DayDifference.cs`; `E/BalanceEndpoints.cs`; `B/Contracts/BalanceResponses.cs`; `B/Program.cs`; `B/ApprovalReadTier.cs` (its comment says only Skema uses the method). Then `F/pages/ArsoversigtPage.tsx` and `.module.css` | A-1 to A-5, ruling 12 | 15506, 15511 | L |
| **15508** Dialogs, deadline, approver text. `ux` | K2, K3. `F/pages/approval/TeamOversigt.tsx` and `.module.css`; `F/pages/admin/opfoelgning/FollowUpLists.tsx` and `.module.css`; `F/pages/admin/editPerson/ApproverSection.tsx` | B-7, B-8, C-7 | 15502, 15504, regenerated types | S |
| **15509** Skema. `ux` | K7, K1's row, "Genåbn". `F/pages/SkemaPage.tsx` and `.module.css`; `F/hooks/useSkema.ts`, `useBalanceSummary.ts`, `useCompliance.ts`; `F/components/SkemaGrid.tsx`, `ComplianceWarnings.tsx` and `BalanceSummary.tsx`, each with its `.module.css`; new `F/lib/withinDeadline.ts`, moved from `F/hooks/useProjects.ts:51-59`, which it also owns | A-6 to A-15, B-4, C-3 | 15504, 15506 | L |
| **15510** The leader's view, **QUESTION 2**. `backend-infrastructure`, then `ux` | K8. `E/ApprovalEndpoints.cs` (team overview); `B/Contracts/ApprovalResponses.cs`; `F/pages/approval/TeamOversigt.tsx` and `.module.css` | B-9 | The answer, 15504, 15508 | S |
| **15512 to 15515** | Reserved for what the reviews find | | | |

**15509 is built in this order,** each part committed alone: late answers (A4), the round (A2), refused cells (A3), the row and "Genåbn". If A3 is cut, nothing after it needs changing.

### Tests first

Role `test-qa`; 15508-T, 15509-T and the page half of 15507-T and 15510-T are `ux`. Test files belong to the `-T` task and then to the implementer on the same branch.

| Task | New | Existing tests it changes |
|---|---|---|
| **15506-T** | `R/TestSupport/ProjectSeed.cs`; `R/Skema/SkemaUnknownProjectTests`; cases for hours too small in `SkemaCellHoursLimitTests` | Seeds only, see "Made-up project codes" |
| **15501-T** | First D-4's calls, on the code as it is. `U/Security/RouteAccessCheckTests` (the checker itself: an unmarked route, and a route with both a rule and an open mark); `R/Security/RouteAccessRuleTests`, `LoginDefaultTests`, for five services; `LoginDefaultHostTests`, a small host | `U/Security/AuthorizationPolicyTests` gets a case, none changes |
| **15502-T** | `R/ReportingLine/ApproverRemovalTests`, `ActingThroughOrdinaryRouteTests` | The comment at `R/Security/OrganisationDriftGuardRoutesTests.cs:555-582` |
| **15503-T** | `R/Settlement/OwnSettlementRefusalTests`, `ForfeitAuditOrganisationTests` | The comments at `TerminationPayoutRequestEndpointTests.cs:326` and `SettlementReversalEndpointTests.cs:248`. Its two own-record tests stay green: `:253` looks for "second administrator", which the new sentence has, and `:282` only for 403 |
| **15504-T** | `R/Approval/ReopenOwnMonthTests`, `RejectReasonTests`; cases in `TeamOverviewAggregateTests` | The field count in the comment and name at `S116ApprovalSpecRuntimeTests:288` |
| **15505-T** | A case in `R/Contracts/S116OvertimePreApprovalSpecRuntimeTests` | None |
| **15507-T** | `R/Balance/YearOverviewDifferenceTests`, `YearOverviewDifferenceReadsTests`, `YearOverviewEngineParityTests`; `F/hooks/__tests__/useSkema.yearDifference.test.ts`; cases in `ArsoversigtPage.test.tsx` | The new field, in `ArsoversigtPage.test.tsx:52, :55, :309` |
| **15508-T** | Cases in `TeamOversigt.test.tsx`, `FollowUpLists.version.test.tsx`, `F/pages/admin/__tests__/LifecycleSections.test.tsx` | `managerDeadline` in the row builders of `TeamOversigt.test.tsx`, `TeamOversigt.version.test.tsx`, `TeamOversigt.bulkApprove.test.tsx:36-44`, `TeamRowDetail.test.tsx:78` and `F/hooks/__tests__/approvalTypedWire.test.ts:142`. Rejections without a reason: `TeamOversigt.test.tsx:681-707`, `TeamOversigt.version.test.tsx:136-142, :488-501` and the cases after it, `FollowUpLists.version.test.tsx:75-81` |
| **15509-T** | In `F/pages/__tests__/`: `SkemaPage.figuresAfterSave`, `.lateAnswers`, `.refusedCells`, `.unknownProject`, `.ownApprovedMonth` (`.test.tsx`) | "Dage: …" in `SkemaPage.test.tsx` and `SkemaPage.blankDays.test.tsx:310`; tests that count reads after a save |
| **15510-T** | Cases in `TeamOverviewAggregateTests` and `TeamOversigt.test.tsx` | `blankWeekdays` in the same five row builders |

**A new required field and the type check.** The commit in which the Orchestrator regenerates the types also adds the field to every row builder above, so each branch type checks from the start.

**Made-up project codes** (15506-T). The codes stay as they are, and `ProjectSeed` makes them real. No expected value changes. A search for every posted `projectCode`, every helper that builds one and every class that inherits a helper gave **22 regression classes** that save hours over HTTP on a made-up project. Three seeds cover 13 of them.

| Seeded in | Organisation, codes | Classes covered |
|---|---|---|
| `SkemaCellClearFixture.InitializeAsync` (`SkemaCellClearTests.cs`) | STY01, STY02: `PRJ-1`, `PRJ-A`, `PRJ-B` | 8: `SkemaCellClearTests`, `SkemaCellClearBoundTests`, `SkemaCellHoursLimitTests`, `QuotaGateJudgedChangeTests`, `QuotaUseRederivationTests`, `ParkedSkemaSaveTests`, `SkemaCellClearPayrollTests`, `ProjectionBackfillClearTests`. The rest of the family posts no project hours |
| `SendCommandMatrixFixture.InitializeAsync` | STY02: `PROJ-S147`, `PROJ-S148`, `PROJ-S148-LK`, `PROJ-S136-NUL`, `-OK`, `-BAD`, `-POS`, `-WNL` | 4: `SkemaSaveMonthLockMatrixTests`, `DepartedSelfServiceTests`, `DepartedSelfServiceElevatedTests`, `EmploymentWindowRegistrationGateTests` |
| `ChildSickHost.StartAsync` (`ChildSickSaveTests.cs:135`) | STY01: `S148P` | 1: `ChildSickIllnessStartTests` |
| Each class itself | Its own | 9: `PaidAbsenceDayBoundTests`, `SkemaCellSupersessionTests` (STY01 and STY02), `SkemaFullDayOnlyGuardTests`, `SkemaCellDateRangeGuardTests`, `ProjectionParityTests` (codes built in a loop, `:104`), `PublisherStallReadYourWriteTests`, `LeaverGraceTests`, `TerminatedEmployeeAccessTests`, `AgreementCodeHttpDeterminismTests` |

- **A save refused for a later reason also needs a real project,** or it answers the wrong 422: the employment window in `EmploymentWindowRegistrationGateTests`, the full-day rule in `SkemaFullDayOnlyGuardTests`.
- **Smoke:** `SmokeTests.cs:149` changes to `DRIFT-01`. `:185` is refused with 403 before the check and stays.
- **No change:** `SendBlankDaysRaceTests` posts `DRIFT-01` in STY02, which is seeded (`init.sql:1360-1384`). The demo loader uses each organisation's own projects (`ProjectCatalog.cs:27-33`). Browser tests use the rows on the screen.
- **SQL or repository, never through the save, so untouched:** the allocation, projection, backfill, blank-day record and send-behaviour classes, and `TeamOverviewAggregateTests`.
- **CI-0 is the proof** that the list is complete.

### Shared files

| File | Tasks, in order |
|---|---|
| `ApprovalEndpoints.cs`, `ApprovalResponses.cs`, `TeamOverviewAggregateTests` | 15504, 15510 |
| `TeamOversigt.tsx`, `.module.css`, `TeamOversigt.test.tsx`, the five row builders | 15508, 15510 |
| `B/Program.cs` | 15507 only. 15501 marks the Backend's routes in their own files |
| `SettlementReversalEndpointTests`, `TerminatedEmployeeAccessTests` | 15503-T and 15506-T, one file each |
| `docs/api/openapi.json`, `F/lib/api-types.ts` | The Orchestrator, at the merge; on 15507's branch between its two halves |

## Waves

| Wave | Side by side, at most four | Ends with |
|---|---|---|
| **W0a** | 15506-T, then 15506. Beside them 15501-T, starting with D-4's calls, and 15511 | **CI-0**, then 15506 merged to `s155-w0` |
| **W0b** | The rest of 15501-T, 15503-T, 15504-T, 15507-T. As places come free: 15502-T with 15505-T | CI-1 |
| **W1** | 15501, 15502, 15503, 15504. As places come free: 15508-T, 15509-T | Merged after CI-1 is read, 15511 with them. Types regenerated |
| **W2** | 15505, 15507, 15508, 15509 | CI-2 |
| **W3** | 15510-T and 15510, only on answer A or C | K, CI-3 |

15509 is the longest chain: 15504 merges first in W1. 15507 starts from 15511's merge. Its page half starts when its server half is committed and the Orchestrator has regenerated the types on its branch.

**What is cut first:** A3 (criteria A-13, A-14), then 15510. If C-3's row is cut, 15506's project refusal is reverted too; the seeds and the refusal of too small hours stay. Part D and B1 to B3 are not cut.

## Files only the Orchestrator writes

| Gate | File |
|---|---|
| **Merge of 15501** | `docs/SECURITY.md`: login is the default, the six open routes. SEC-081's row: the known limit from consult 1 |
| **Merge of 15503** | `docs/SECURITY.md`: own settlement needs a second person. ADR-033: a note at line 136, where the check covered only the end date |
| **Merge of 15502** | ADR-035: a note at line 78 that the one-top rule is gone (line 43). ADR-027: D9 (lines 90-92) marked as superseded |
| **Merge of 15511** | One line in ADR-002's amendment list and one at `docs/ARCHITECTURE.md:62` |
| **Merge of 15504, 15506, 15507, 15510** | `openapi.json`, `api-types.ts` |
| **Close** | QUAL-317, 318, 319, 321, 330, 358, BF-027; SEC-065, 081, 083. QUAL-359 (the leader's list and absence) stays open. QUAL-333: "nothing stores such a row" is corrected. SEC-006: the two new yearly figures are withheld for months not sent. `docs/FRONTEND.md`, also lines 319-320, which describe old behaviour. HRP register: the settlement rows, now with a second person. Performance register: the year overview's new time. QUALITY, sprint INDEX, `SPRINT-155.md`, the model-routing row |

## Evidence

| Kind | Where |
|---|---|
| Unit, vitest, tsc, lint, typecheck:e2e, build | Locally, at every gate. `VITEST_FS_MODULE_CACHE=false` when a deliberate error is tried |
| Regression with a database | First on a private PostgreSQL 16 on its own port, run by the Orchestrator. Reported as "local PG16 green, CI-pending". The whole suite is run in the cloud only |
| Only CI | Docker, Smoke, browser tests, and the whole suite together |

**Never locally:** `DesignatedApproverCopenhagenDayTests`, `ManagerVikarEngineTests`, `ReportingLineRepositoryTests` and all of Smoke, which use port 5432.

**RED** compiles today and fails for the stated reason. **GUARD** passes today. **GATE** needs something the sprint creates; it goes in the `-T` branch's last commit, outside CI-1. Trait: `[Trait("S155","RED"|"GUARD"|"GATE")]`.

### What must be red

Branch `ci/s155-w0`: `s155-w0` with 15506 merged, plus the RED and GUARD regression tests. Page tests are shown red locally. **Any other red test, or another text, stops the merges until it is explained.**

| Criterion | Test class | Expected failure today |
|---|---|---|
| C-1 | `SkemaUnknownProjectTests`, locally on `c50530d1`, before CI-0 | Expected 422, actual 200, three times |
| Ruling 18 | `SkemaCellHoursLimitTests`, same place | 0.000049 as an entry and as an absence: expected 400, actual 200. (0.00005 stored as 0.0001 is GUARD) |
| A-1 | `YearOverviewDifferenceTests` | Expected 0, actual −111.00 |
| A-2 | Same, the server's figure | Expected the hand-computed figure; the text names it |
| A-3 | Same, fixed day 3 December | Expected 0, actual the month's norm less two days |
| A-4, start on the 15th | Same | Expected a number, actual null |
| B-1 | `ReopenOwnMonthTests` | Expected 200, actual 403 |
| B-2, leader and HR without access: a payroll record, old version | Same | Expected 409 and 412, actual 403 |
| B-2, approved in between, HR **with** access | Same | Expected 409, actual 412 |
| B-2, approved in between, leader | Same | Expected 409, actual 403, seen without waiting |
| B-5 | `RejectReasonTests` | Expected 400, actual 200; spaces stored |
| B-6, empty reason and old version | Same | Expected 400, actual 412 |
| B-8 | `TeamOverviewAggregateTests` | `managerDeadline` missing |
| C-4 | `S116OvertimePreApprovalSpecRuntimeTests` | Expected 201, actual 400 |
| C-5 | `ForfeitAuditOrganisationTests` | Expected X, actual Y |
| C-6 | `ApproverRemovalTests` | Expected 204, actual 409 "multiple roots" |
| D-1 | `RouteAccessRuleTests` | Names the six routes that lack the open mark |
| D-2 | `LoginDefaultTests` | Expected 401, actual 200, GET and POST |
| D-5 | `ActingThroughOrdinaryRouteTests` | Expected 400, actual 201 for `ACTING`. The unknown value's text is taken from the run |
| D-6 | `OwnSettlementRefusalTests` | Expected 403, actual another status, per door and role |
| D-7, active | Same | Expected 403, actual 404 or 422 |
| D-7, departed, reversal with an end date | Same | Expected the departed sentence, actual the end-date sentence (both 403) |

- **RED on the page, locally:** A-1 (no row), A-6 to A-9, A-11 (the dialog), A-12 to A-14, B-4, B-7, B-8, C-3, C-7.
- **GUARD:** A-2's page and engine figures, A-4's "–" and "Arbejdstid" where they hold today, A-5, A-10, A-15, the rest of B-2, B-3, the rest of B-6, C-2, D-3, D-4, D-7 departed on the payout request and the other doors, the flex tests for 15511.
- **B-9** is written in W3 and shown red locally there.
- **GATE:** the new yearly fields, also "a leader gets null for a month not sent, the person and HR do not"; `LoginDefaultHostTests`' cases with the new default.

### Tests that need care

- **D-4.** Eight calls. Six without login, per service: GET and POST to an unknown address; the wrong method on a protected and on an open address; the wrong content type on a protected and on an open POST. Where a service has no such address the call is left out: only the Backend has an open POST. Two more: an invalid and an expired token on an unknown address. 15501-T runs them first, on the code as it is. **The statuses, log lines and audit rows seen are written as plain values in the test,** log lines from Information and up. A wrong content type may be answered by the stand-in or by the real route; the run decides which.
- **`LoginDefaultHostTests`.** Each call anonymous, with a garbage token and with an expired one: unknown address 404; wrong method 405; wrong content type 415; unmarked GET and POST 401, and a flag proves the handler never ran; a route added after start 401; a health check through `MapHealthChecks` 401 unmarked and 200 marked open. A middleware before authorization that sets a copied stand-in, with the same name and empty metadata but its own code: 401, and that code did not run. One probe asserts the four properties on a real 405 and 415.
- **D-2.** The added route must be found by routing as our own are. S154's `AccessLogProbe` places probes on addresses *no route has*, so it cannot be copied as it is.
- **A-2.** The fixture has no blank day that nobody accepted, because payroll charges those. On every worked day project hours equal clock hours, and no absence has 0 hours. One day has work, customary credit and registered absence that together exceed the planned hours. The hand calculation stands in the test as a table, day by day. The engine leg follows `SendBlankDaysPayrollParityTests`.
- **A-5** has fixed upper limits, not only a comparison of two years, because one read per day is the same in both. *Configuration:* no more than `c50530d1` makes for the same year, plus one per unchanged stretch. *Employment records:* no more per-day lookups than `c50530d1` makes, one per working day for `normHours`; the new reader adds none. The fixture's stretches are counted in the test. Both are counted with a wrapper, the method of `ScreenNoRecordRosterOrderTests.cs:104` (which counts refusals only).
- **B-2, own exported month** is approved, so it answers 403. The payroll 409 is shown on *another* person's approved and exported month (c2, 4). For one's own month a payroll record is placed beside a month still `EMPLOYEE_APPROVED`, straight in the database, to reach the lock.
- **B-2, approved in between:** the test holds the row and starts the reopening. It then waits, **with a time limit**, until the call is either seen blocked or has answered; an early answer fails the test with that answer. Blocked: the test approves and commits. Expected 409, the approval stands, no event.
- **A-11, A-12:** both a late success and a late failure after the 15 seconds, *without* changing month, open no dialog (c2, 6). A late success may refresh the figures.
- **D-6** for a global administrator needs the actor to be the subject, with a settlement of their own. Every door is tried by an active and by a departed person.

### The CI runs

| Run | Content | Expected |
|---|---|---|
| **CI-0** | 15506's branch, before its merge. About 20 minutes | Green. No `skema_project_unknown` in any other test than its own |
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
| M3 | 15506 | Too small hours are judged before rounding | `SkemaCellHoursLimitTests`, ruling 18: 0.000049 | DB |
| M4 | 15501 | Exempt everything that is not in the list of named policies | `LoginDefaultTests`, D-2 | |
| M5 | 15501 | The assembly condition is left out of the stand-in check | `LoginDefaultHostTests`: the copied stand-in runs | |
| M6 | 15501 | Exempt only "no endpoint" | `LoginDefaultTests`, D-4: 405 becomes 401 | DB |
| M7 | 15501 | One `/health` loses its open mark | Same, D-3; and `RouteAccessRuleTests`, D-1 | |
| M8 | 15501 | A seventh route is marked open | `RouteAccessRuleTests` | |
| M9 | 15502 | `ACTING` is quietly made `PRIMARY` | `ActingThroughOrdinaryRouteTests` | DB |
| M10 | 15503 | The check after the version header | `OwnSettlementRefusalTests`, no header | DB |
| M11 | 15503 | The reversal is checked only with an end date | Same, the bare reversal | DB |
| M12 | 15503 | The own-settlement check before the access check | Same, D-7: a departed person gets the settlement sentence | DB |
| M13 | 15503 | The target also becomes the actor's organisation | `ForfeitAuditOrganisationTests` | DB |
| M14 | 15504 | Own month may be reopened from approved | `ReopenOwnMonthTests`, approved in between | DB |
| M15 | 15504 | The Employee role is not refused first on another's month | Same, B-3: an employee recorded as the approver | DB |
| M16 | 15504 | Own month asks the active-only access validator before the departed check | Same: a switched-off leader gets "Target employee not found" | DB |
| M17 | 15504 | The payroll lock left out on one's own month | Same, the month with a payroll record | DB |
| M18 | 15504 | The reason judged first | `RejectReasonTests`, B-6 | DB |
| M19 | 15504 | The stored deadline is ignored | `TeamOverviewAggregateTests`, B-8 | DB |
| M20 | 15511 | The daily cap left out of the shared function | `FlexCapTests` | |
| M21 | 15507 | Days outside the scheme counted | `YearOverviewDifferenceTests`, A-2 and A-4 | DB |
| M22 | 15507 | Absence counted without the room in the day | Same, A-2: the day that exceeds the plan | DB |
| M23 | 15507 | A closure day with nothing registered left out | Same, A-2 | DB |
| M24 | 15507 | Configuration read per day | `YearOverviewDifferenceReadsTests`, A-5 | DB |
| M25 | 15507 | The status of the month is not looked at for a leader | `YearOverviewDifferenceTests`, a leader and a month not sent | DB |
| M26 | 15508 | The button looks at the untrimmed text | TO and FL tests: only spaces | |
| M27 | 15509 | A new round waits for the one that is out | `.figuresAfterSave`, A-8 | |
| M28 | 15509 | A read's number is not compared with the newest shown | `.figuresAfterSave`, A-8 | |
| M29 | 15509 | A failed round marks the save as failed | `.figuresAfterSave`, A-9 | |
| M30 | 15509 | **Sending waits for the round** (c2, 7) | `.lateAnswers`, A-10: a hanging read | |
| M31 | 15509 | **Sending does not look at a refused save when a round is out** (c2, 7) | Same, A-10: a refused save | |
| M32 | 15509 | The month is not compared before the dialog opens | Same, A-11 | |
| M33 | 15509 | The time limit frees the page but does not retire the read | Same, A-12: late answer without navigation | |
| M34 | 15509 | Every refused cell is called "sat tilbage" | `.refusedCells`, A-14 | |
| M35 | 15509 | The row is shown only for chosen projects | `.unknownProject`, C-3 | |
| M36 | 15510 | The mark ignores the status | `TeamOverviewAggregateTests`, B-9 | DB |

A test that does not catch its error is repaired by its `-T` role before CI-3.

## Security and constraint checks

| Task | What the reviewer must look at |
|---|---|
| **15501** | The exemption has all four conditions from consult 1. The six marks, and no seventh. Containers start (`docker-compose.yml:43, :59, :83, :108, :131` call `/health`) |
| **15502** | 403 for access comes before 400 for the value. The other routes to an acting manager are unchanged |
| **15503** | All five doors in the same order, access first, both forms of the transfer route. No date or amount in the refusal |
| **15504** | One's own approved month cannot be reopened by any role or race. The Employee role never reaches another's month |
| **15507** | A leader gets neither the difference, the absence counted nor blank days for a month not sent. The overview's access rules are untouched |

The flex tests are unchanged after **15511**; a changed expected value there is a finding.

`constraint-validator` runs on every code task before its review, then Step 5a. Codex reviews 15501, 15503, 15504, 15507 and 15509 at 5a; the others at 7a.

## Risks, dearest first

1. **15509 changes Skema's save and send order,** where most findings in S152 to S154 came from. It is alone in those files, built in four commits, and fenced by A-8 to A-12 and A-15.
2. **The yearly figure is a third place that adds up a day.** A-2 holds all three to one hand-computed figure, the one-day sum is shared with payroll, and M20 to M23 try the likely mistakes.
3. **15506 turns more tests red than the list.** CI-0 runs the whole suite before the merge, so it is seen on its own branch and nowhere else.
4. **A wrong exemption in 15501** either opens a forgotten route or turns 405 into 401. `LoginDefaultHostTests`, D-2 and D-4 guard both sides.
5. **15507 makes the page slow again,** as before F10. A-5 and the time comparison.

## For the Orchestrator

**Where the rulings and the code do not quite meet**
- **c2, 4, one's own month and payroll.** In real use a month sent to payroll is always approved, so the lock on one's own month never decides. The check stays, and is tested with a constructed row.

**Settled by reading, was "not checked" in REF**

| Point | Result |
|---|---|
| Yearly overview tests | None expects a minus for blank days. `YearOverviewTests.cs:198-252` has a fully worked month and stays. Only `ArsoversigtPage.test.tsx` builds month rows, so only it needs the new field |
| Empty reasons | Every server test and the browser test (`approval.spec.ts:427-431`) send one, also `MonthVersionTestBase.ActAsync`. Page tests that do not are listed under 15508-T |
| Unknown addresses | The tests for retired routes are all logged in, so the default does not touch them. The small test hosts with probes already mark their routes |
| Project codes | 22 regression classes and one Smoke test, listed under 15506-T |
| Time budget | None exists. See "The CI runs" |

**Told, not asked**
- `security` runs on Sonnet and builds 15501, as REF says. The `adjudicator` ruled consult 1, so nobody approves their own answer.
- **To the owner:** a leader sees "–" for the yearly difference and the absence counted until the month is sent. Worked hours are shown as today (SEC-006). A paid month is computed like the others, so it follows Skema and can differ from payroll's movement when there are blank days nobody accepted.
- REF's question about the leader's list is already registered as QUAL-359.

## Revision history

- **Draft 1**, 2026-12-24: for Step 0b.
- **Draft 2**, 2026-12-24, after Step 0b cycle 1 (`rulings/step0b-c1.md`, by number) and the consults:
  - 1: K7, a new round also while an older one is out; every read has its own number; a deliberate error.
  - 2: K4, one order on all five doors, also `mode` on the reversal; tests for active and departed.
  - 3: K5, D-1 demands the open mark on six routes and on no other.
  - 4: B-2's race has a time limit and three RED rows.
  - 5: A-5 has fixed upper limits.
  - 6: A-2's fixture has a day that exceeds the plan, and a table day by day.
  - 7: K1 says when the project check holds; no lock.
  - 8: 15506 is size M, merges after CI-0; the list of project codes is made anew.
  - 9: C-6 expects 204.
  - 10: the typed row builders are owned and follow the regenerated types.
  - 11: notes in ADR-033 and ADR-027.
  - 12: K6, no yearly difference to a leader for a month not sent.
  - 13: new task 15511.
  - 14 and 18: hours that would be stored as 0 are refused, in 15506. No task 15512.
  - 15: `B/ApiEndpoints.cs`, `useProjects.ts` and `B/ApprovalReadTier.cs` have owners; types regenerated on 15507's branch.
  - Found while checking: two page test files listed under 15507-T build no month rows and are removed.
  - 16: two visible differences stated in K2 and K6.
  - 17: D-4 is eight calls, run first by 15501-T.
  - Consults: both rulings replace the recommendations; `LoginDefaultHostTests` added.

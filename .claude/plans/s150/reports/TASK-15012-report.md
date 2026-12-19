TASK-15012-REPORT

Commit `93e09b43` on branch `s150-15012` (base `19cf6280`, local master at dispatch), worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a0cfffdb90539745c`. Four files, +693 / −157. Not pushed, not merged. Label (R-D8): `Backend + Infrastructure (cross-domain authorized: the ledger row's files)`.

## In plain words (for a product manager)

**Why this exists.** Whether a person is on the flex scheme now feeds pay: payroll freezes it into each month's proof, and from W2c leaving the scheme will settle the flex balance the way leaving the job does. Until now the screen where HR records it behaved like a simple note. Three gaps followed:
- it did not take turns with payroll;
- a change dated into a month already paid was never flagged to HR;
- HR could not record a change it already knew about for the future.

**What HR can do now.**
- **Record a future change.** For example, "off the flex scheme from 1 July". It is stored as a *scheduled* change.
- **Cancel it (void).** Until the scheduled change starts, HR can cancel it. The row stays in the history, marked VOIDED, and the person's previous record is current again.
- **Replace it.** In one step, HR can cancel it and record a corrected one, with another date or other values.
- **Be told what is in the way.** A save dated before a scheduled change is refused. The refusal names that change, so HR knows what to cancel or replace first.
- **Still not allowed:** correcting history before the current record, and recording your own HR facts.

**What HR now sees on the worklist.** HR's worklist is the list of already-paid months that may need correcting. When a membership change touches days already paid, those months appear on it, starting one day before the first changed day. Why one day before: leaving the scheme from 1 June settles the flex balance on 31 May, so May's record is the one to fix. A change that alters no day's membership lists nothing: a regime-only edit, or "not recorded" turned into an explicit "on".

**Taking turns with payroll.** Every HR-facts save now waits for the "pay inputs" lock, the one lock payroll's recording of a month also takes. So a change and a recording can no longer interleave.

**What was given up, and why.**
- **Only the latest change can be cancelled or replaced.** If two changes are scheduled one after the other, HR cancels the later one first. This keeps one clear "current version" for the person's record.
- **The cancel answer has no body.** The editor re-reads the record after every save anyway.
- **One rare deadlock remains possible.** It needs a leader reopening an approval period at the same moment HR changes the same person's membership. It is the same, already recorded, class as two existing writers (R-5a-94). The fix is outside my files, so it is reported below rather than built.

## First action

- **HEAD before:** `5b557e1e` (S149 C-5). It was behind local master `19cf6280`.
- **Branch:** `git checkout -B s150-15012 master`. `git log --oneline -3`:
  - `19cf6280` S150 records: TASK-15012 dispatched from da7b2399 with R-D26
  - `da7b2399` S150 records: the W1 merge sweep …
  - `db79422b` S150 merge: the W1 merge sweep …
- **Base check:** `da7b2399` is an ancestor (checked). The worktree guard refused a `git -C` read of the main checkout, so I compared against the `master` ref inside the worktree.
- **Read before coding:** the brief in full, the TASK-15010 report and its c2, the TASK-15011 report and its c2 and c3, and the SWEEP-W1 report.

## What changed (line ranges at `93e09b43`)

**`src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs`** (659 lines)
- `:1-2`: `using System.Data`, `using Npgsql`.
- `:17-60`: the class remark, rewritten (R-D26). It covers future dates, void and replace, the token, the lock order (pay inputs, then the users row, then the facts rows, and no `employee-` lock), and the worklist hand-off. It ends: "a membership change dated into a month already exported is flagged to HR, never silent."
- `:63-65`: the route constants for void and replace.
- **GET `:73-110`:**
  - the remark on a scheduled open row (`:73-76`);
  - `LiveFactsId: live?.FactsId` (`:109`).
- **PUT `:112-256`:**
  - header comment `:112-118`;
  - the shared guards `:140-142`;
  - the date `:150-153`, which no longer calls `ValidateEffectiveFromTemporality`;
  - values `:155-157`;
  - READ COMMITTED `:166`;
  - pay-inputs lock `:170`;
  - users row, drift guard and timeline `:172-176`;
  - create with highest version + 1 `:188-191`;
  - date refusal and `shortcut(QUAL-BF-009)` `:206-216`;
  - the record tail `:242`.
- **Void `:258-331`** (new).
- **Replace `:333-430`** (new).
- **Helpers:**
  - `AdmitAsync` `:435-460`: scope and self, moved here unchanged;
  - `ValidateValuesAsync` `:462-479`;
  - `LockPersonAsync` `:481-503`;
  - `RefuseTargetAsync` `:505-531`, with the `shortcut(pending)` marker at `:522`;
  - `RecordAsync` `:533-586`: audit row, event, projection, the timeline after the write, worklist;
  - `OpenRow` `:588-590`;
  - `PredecessorOf` `:592-595`;
  - `BeforeScheduledRow` `:610-628`.
- `:645-658`: the `SaveHrFactsRequest` remark.

**`src/Infrastructure/StatsTid.Infrastructure/EmployeeHrFactsRepository.cs`**
- `:7-18`: the class remark (scheduled rows, VOIDED rows skipped).
- **Reads now filter `status = 'ACTIVE'`** (R-D26):
  - `GetCoveringAsync` `:30-54` (`:44`);
  - `GetLiveAsync` `:56-67` (`:62`).
- **`LockReturningLiveAsync` → `LockTimelineAsync` `:69-92`** (`:82`). It returns every ACTIVE row of the person, locked `FOR UPDATE`, ordered by start.
- **New:**
  - `ReadHighestVersionAsync` `:94-108` (deliberately includes VOIDED rows; see the deviations);
  - `VoidAsync` `:170-191`: status VOIDED, version + 1;
  - `ReopenAsync` `:193-215`: `effective_to` NULL, the given version.
- **`UpdateInPlaceAsync` and `CloseAsync`** (`:131-168`) gain `AND status = 'ACTIVE'` in their WHERE (`:142`, `:162`), as the customs writes do.
- **`InsertAuditAsync` remark** `:217-219` lists CREATED, UPDATED, SUPERSEDED, VOIDED and REPLACED (R-D18's stale remark).
- **`Read` maps `status`** (`:264`).
- **`EmployeeHrFactsRow`** `:268-279` gains `string Status`, last positional.

**`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs`**
- `:47-49`: `WorklistTrigger.EventId` names `EmployeeHrFactsChanged`.
- `:91-95`: the `EffectiveFrom` item for `HR_FACTS_CHANGE`.
- The kinds summary (about `:148-153`).
- `:232-244`: `HrFactsChange = "HR_FACTS_CHANGE"` and its remark.
- `:256`: `IsKnown`.
- `:541-542`: the explicit non-blocking arm.
- About `:1025-1080`: the pure `BackdateWorklistDerivation.HrFactsReachStart` (method `:1045`) and the private `ResolvedOnFlexScheme` (`:1068`).
- `:2323-2373`: the hand-off, `WriteForHrFactsChangeAsync`.

**`src/Backend/StatsTid.Backend.Api/Contracts/EmployeeHrFactsResponses.cs`**
- `:8-30`: `EmployeeHrFactsResponse` gains `Guid? LiveFactsId` (last), and its remark.
- `:32-36`: the `EmployeeHrFactsUpdatedResponse` remark (also the replace's 200).

**Remarks rewritten** (PAT-032):
- **Endpoints:**
  - the class summary;
  - the GET comment;
  - the PUT header;
  - steps (1)–(5);
  - the date-refusal comment and the `shortcut(QUAL-BF-009)` line;
  - the `SaveHrFactsRequest` doc.
- **Repository:**
  - the class remark;
  - `GetCoveringAsync`, `GetLiveAsync` and the lock method;
  - `UpdateInPlaceAsync` and `CloseAsync`;
  - `InsertAuditAsync`;
  - `EmployeeHrFactsRow`.
- **Contract:** both record docs.
- **Worklist:** the `WorklistTrigger` EventId and EffectiveFrom docs, and the kinds summary.

## The lock

| Route | Tx opened (READ COMMITTED, explicit) | `PayInputsLock.AcquireExclusiveAsync` | users row `FOR UPDATE` + drift guard + ACTIVE facts rows `FOR UPDATE` | write | audit row → outbox event → projection → timeline after → worklist | commit |
|---|---|---|---|---|---|---|
| PUT | `:166` | **`:170`** | `:172` (`LockPersonAsync` `:481-503`: users `:492`, drift `:499-500`, timeline `:502`) | `:181-240` | `:242` (`RecordAsync` `:533-586`) | `:244` |
| void | `:296` | **`:300`** | `:302` | `:312` void, `:314` reopen | `:316` | `:318` |
| replace | `:378` | **`:382`** | `:384` | `:410` void, `:412` close predecessor, `:413` insert | `:416` | `:418` |

**Nothing is held while a route waits for the pay-inputs lock.** Each of these finishes on its own connection before the transaction opens:
- the scope check;
- the self check;
- the agreement read for the regime check (`ValidateValuesAsync`).

This satisfies Block C's deadlock rule. The worklist hand-off runs on the route's `conn`/`tx` and takes no lock of its own.

**Order: pay inputs (X) → the person's `users` row → the person's ACTIVE facts rows → the write → audit row, event, projection, worklist rows.** There is no `employee-` lock: membership is not allocation (REF:151).

**Checked against every order in Block C:**
- **Re-deriving writers, the customs writer, user creation:** each takes the pay-inputs lock exclusive first, so they serialise with mine. No inversion is possible.
- **Settlement reversal (S or X), payroll export and correction (S):** shared and exclusive conflict, so they serialise with mine.
- **Skema save:** it takes the `employee-` lock only, never pay inputs, and my writer takes no `employee-` lock, so there is no advisory cycle. The resources they share:
  - **The `users` row.** An on-behalf save holds it `FOR UPDATE`. A self save takes `FOR KEY SHARE` through the foreign key when it inserts a new SETTLED_YEAR row.
  - **Worklist rows: none in common.** The Skema save writes SETTLED_YEAR rows only; mine are EXPORTED_MONTH only.
  - **`employee_hr_facts`:** the Skema save never touches it.
  - **My writer waits for the `users` row holding only the pay-inputs lock,** which the Skema save never wants. Once it holds the `users` row, it needs nothing the Skema save holds. **No cycle.**

**The two recorded one-row deadlocks (R-D26):**
- **R-5a-85** (an on-behalf Skema save holds `users` `FOR UPDATE`; a customs insert's foreign key waits on it): **it cannot deadlock with my writer.**
  - My worklist inserts check the `users` row my own transaction already holds.
  - The Skema save never needs a row my writer holds (disjoint row kinds, no facts rows).
- **R-5a-94** (a period reopen inserting a worklist row against a writer that holds the `users` row): **yes, my writer can deadlock with it.**
  1. My writer holds the person's `users` row `FOR UPDATE`, from its head.
  2. A period reopen of month M (`ApprovalEndpoints.cs:2168` → `WriteForPriorMonthReopenedAsync`) inserts a **new** EXPORTED_MONTH row K for M+1. Its index entry is in place, and its foreign-key check (`hr_backdate_worklist.employee_id REFERENCES users`, `init.sql:5174`, `FOR KEY SHARE` on `users`) waits behind my lock.
  3. My hand-off then upserts K (M+1 is in my open-ended reach). `ON CONFLICT` meets the reopen's uncommitted entry and waits for that transaction.
  4. Each waits for the other. PostgreSQL aborts one, and that request answers 500. Nothing is corrupted.
  - **Not fixed:** no fix inside my files keeps Block C's order. See "Found, not fixed" 2 for the options.

## The census

**n₂ = 3 new exclusive sites:**
- `src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs:170` (PUT)
- `src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs:300` (void)
- `src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs:382` (replace)

**`git grep -n "PayInputsLock.Acquire" -- src`: 26 hits at base, 29 after.**
- (a) Mine: 3 exclusive.
- (b) Unchanged: 18 exclusive and 3 shared code sites (TASK-15011's table), plus 5 doc-comment `<see cref>` mentions:
  - `EmployeeConsumptionLock.cs:43`;
  - `PayrollExportRecordRepository.cs:29`, `:160`;
  - `PeriodCalculationService.cs:1108`, `:2170`.
- After my change: **21 exclusive, 3 shared**.

**The row for TASK-15012-T**, sorted after `CustomaryDayEndpoints.cs` and before `EmployeeProfileEndpoints.cs`:
```csharp
        new("src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs", "Exclusive", 3,
            "EXCLUDED: membership is not allocation"),
```
- Change `// Exclusive, 18.` (`:1121`) and `Assert.Equal(18, …)` (`:1188`) to 21. The shared count stays 3.
- The disposition avoids the word `REDERIVES`.

**`git grep -n -E "employee_hr_facts|EmployeeHrFactsRow|EmployeeHrFactsChanged" -- src`: 48 hits at base, 74 after.** All new hits are in my three files, (a). Every reader and writer of the table:

| Read / write | Where | VOIDED filter |
|---|---|---|
| `GetCoveringAsync` (the resolver's covering read; the GET) | `EmployeeHrFactsRepository.cs:30-54` | `status = 'ACTIVE'` (`:44`) **added** |
| `GetLiveAsync` (the GET's ETag, start and id) | `:56-67` | `status = 'ACTIVE'` (`:62`) **added** |
| `LockTimelineAsync` (was `LockReturningLiveAsync`; the writers' lock, and the timeline after the write) | `:69-92` | `status = 'ACTIVE'` (`:82`) **added** |
| `ReadHighestVersionAsync` (the create's version) | `:94-108` | **none, on purpose**: the token's history (declared) |
| `UpdateInPlaceAsync`, `CloseAsync`, `VoidAsync`, `ReopenAsync` (writes by id) | `:131-215` | `AND status = 'ACTIVE'` |
| `InsertAsync`, `InsertAuditAsync` | `:110-129`, `:217-245` | n/a: new rows are ACTIVE by default; the audit table has no status |
| Payroll's `PostgresEmployeeHrFactsReader` | `src/Integrations/StatsTid.Integrations.Payroll/Services/PostgresEmployeeHrFactsReader.cs:13-20` | already `status = 'ACTIVE'` (b) |

The remaining (b) hits are unchanged:
- the audit mapper;
- `Program.cs:451-452`;
- `EventSerializer.cs:236`;
- the event itself;
- the resolver's CHECK remark (`:59`);
- payroll's reader remarks.

**`git grep -n -E "BEFORE_CURRENT_ROW|EFFECTIVE_FROM_NOT_TODAY_OR_PAST" -- src frontend/src tests`: 36 hits at base, 38 after.** The +2 are my remark mentions at `EmployeeHrFactsEndpoints.cs:33` and `:120`.
- **(a) Mine:** `EmployeeHrFactsEndpoints.cs:215`, the code. Its `:33` and `:120` are remarks.
- **(b) Not about HR facts, unchanged:**
  - `AdminEndpoints.cs:4393`, `AppliesFromValidation.cs:31` and `ProfileAlignmentValidator.cs:189`. The validator is still called by other routes, so I stopped calling it rather than change it.
  - Tests: `ConfigDateValidationTests`, `ProfileScheduledFutureRejectionTests`, `S119ProfileSpecRuntimeTests`, `ProfileRecreateRouteTests`, `TransferWriteTests`.
  - Frontend: `MondayDatePicker`, `ProfileEditor`, `useConfig`, `useEditPerson` and its test, `configEditors.nearestMondayOffer.test`, `CreateProfilePanel`, `nearestMondayOffer`.
- **TASK-15014's (frontend):** `HrFactsSection.tsx:73`, `:75`, `:276`, `:278` (a client-side future-date block) and `PersonDrawer.hrFacts.test.tsx:723`, `:727`.
- **TASK-15012-T's (tests):** `EmployeeHrFactsTests.cs:629`, `:642` (the inverted pin) and `:650`, `:662` (still true).
- **New codes:** `BEFORE_SCHEDULED_ROW` and `NOT_AFTER_PREVIOUS_ROW` appear only in `EmployeeHrFactsEndpoints.cs`.

## The routes as built (for TASK-15014 and the security consult)

**The shared refusals**, the same on every write, each date-free:
- **403 scope:** `{ "error": "Access denied", "reason": <the validator's reason> }`.
- **403 self**, every role: `{ "error": "Access denied", "reason": "Own HR facts cannot be modified; a second administrator must perform this change" }`, with the same WARNING log clause and the route name.
- **404 under the lock:** `{ "error": "Employee not found" }`.
- **409 drift:** `{ "error": "The user's organisation changed while this request was being processed; refresh and retry." }` (SEC-062, `OrganisationDriftGuard`).
- **412:** `{ "error": "Concurrency precondition failed", "expectedVersion", "actualVersion" }`. `actualVersion` is null when no row is open.

**Order on every write:**
1. 403 scope;
2. 403 self;
3. 428;
4. 400 values (PUT and replace only);
5. inside the transaction: 404, then 409 drift, then the route's own checks.

**GET `/api/admin/employees/{employeeId}/hr-facts?asOf=`**
- **200** `EmployeeHrFactsResponse`: `employeeId, asOf, agreementCode, allowedOvertimeRegimes, overtimeRegime, onFlexScheme, effectiveFrom, liveVersion, liveEffectiveFrom, liveFactsId`. The last member is **new**: a Guid, null when no row is open.
- ETag: the open row's version.
- The open row may be scheduled, starting after `asOf`. Then:
  - `liveEffectiveFrom` is its start, the earliest date a PUT may take;
  - `liveFactsId` is the id void and replace take;
  - the day's facts (`overtimeRegime`, `onFlexScheme`, `effectiveFrom`) come from the ACTIVE row covering `asOf`.
- VOIDED rows are never read.

**PUT `/api/admin/employees/{employeeId}/hr-facts`** (unchanged shape)
- **Body:** `{ effectiveFrom?: "YYYY-MM-DD" (omitted = Copenhagen today; past or future), overtimeRegime?: string|null, onFlexScheme?: bool|null }`.
- **Headers:** `If-None-Match: *` (create) or `If-Match: "<v>"`.
- **200** `EmployeeHrFactsUpdatedResponse { employeeId, factsId, effectiveFrom, overtimeRegime, onFlexScheme, version }`, with ETag `"<version>"`.
- **Values equal to the open row's:** 200 with the open row, nothing written.
- **428:** `{ "error": <the header message> }`.
- **400 regime:** `{ "error": "HR facts validation failed", "fields": [ { "field": "OvertimeRegime", "code": "UNKNOWN_VALUE" | "NOT_ALLOWED_FOR_AGREEMENT", "nearestValid": null } ] }`.
- **409** `{ "error": "HR facts already exist", "currentVersion" }`: `If-None-Match: *` while a row is open.
- **412**, as above.
- **400 `BEFORE_CURRENT_ROW`** (the open row has started; date before its start): `{ "error": "HR facts validation failed", "fields": [ { "field": "EffectiveFrom", "code": "BEFORE_CURRENT_ROW", "nearestValid": ["<open row's start>"] } ] }`.
- **400 `BEFORE_SCHEDULED_ROW`** (the open row is scheduled, its start after today; date before its start; **the scheduled-row refusal**): `{ "error": "HR facts validation failed", "fields": [ { "field": "EffectiveFrom", "code": "BEFORE_SCHEDULED_ROW", "nearestValid": ["<scheduled row's start>"] } ], "scheduledFactsId": "<the scheduled row's id>" }`.
  - The row is named by its id (`scheduledFactsId`) and its start (`nearestValid`).
  - A save on that start updates the scheduled row in place.
- **On the open row's start** (scheduled or not): UPDATED. **After it:** SUPERSEDED.

**POST `/api/admin/employees/{employeeId}/hr-facts/{factsId:guid}/void`** (new)
- **No body.** `If-Match: "<v>"` is required.
  - Missing → 428 `{ "error": "Missing If-Match: \"<version>\" precondition." }`.
  - `If-None-Match` sent → 428 with the strict helper's message.
- **204 No Content.** ETag `"<new version>"` when a predecessor was reopened; no ETag when no row remains (the next save is `If-None-Match: *`).
- **Refusals, in order, after drift:**
  - 412 (no open row, or a stale version);
  - 404 `{ "error": "HR facts row not found" }` (no ACTIVE row of this person with that id; a VOIDED id answers this too);
  - 409 `{ "error": "Only the open HR facts row can be voided or replaced" }`;
  - 409 `{ "error": "HR facts row has already started" }` (start ≤ today).

**POST `/api/admin/employees/{employeeId}/hr-facts/{factsId:guid}/replace`** (new)
- **Body** as the PUT's (`effectiveFrom` omitted = today). `If-Match: "<v>"` is required.
- **200** `EmployeeHrFactsUpdatedResponse` of the **substitute**, with ETag.
- **Same date and same values as the open row:** 200 with the open row, nothing written.
- **Refusals:** as the void's, plus:
  - 400 regime, as the PUT's;
  - **400 `NOT_AFTER_PREVIOUS_ROW`:** `{ "error": "HR facts validation failed", "fields": [ { "field": "EffectiveFrom", "code": "NOT_AFTER_PREVIOUS_ROW", "nearestValid": ["<predecessor's start + 1 day>"] } ] }`, when a predecessor exists and the date is on or before its start.

**For the security consult:** all three writes call the same `AdmitAsync` (`:435-460`):
- the scope check at the LocalHR floor through `ValidateEmployeeAccessWithOrgAsync`;
- then `ApprovalSelfGuard.IsSelf`.

Both run before the precondition, the validation and the transaction. All three compare the authorised organisation with the locked `users` row's (`LockPersonAsync` `:499-500`; a null authorisation fails closed). All three routes are `RequireAuthorization("HROrAbove")`.

## The date rule

- **Future dates are accepted** (P-10). The PUT no longer calls `ProfileAlignmentValidator.ValidateEffectiveFromTemporality`. That validator is unchanged and still used by other routes.
- **The regime check** against the agreement in force on the save's date now runs for every date (`ValidateValuesAsync` `:462-479`).
- **Ceiling: none beyond the date type.** 9999-12-31 is accepted. A far-future typo is now undoable: the row has not started, so HR voids it. No supersede or reach arithmetic adds a day to a start, so the last date cannot overflow. "One day before" is guarded at `DateOnly.MinValue`.
- **"Never before the open row" stays** (`:206-216`):
  - **started open row:** `BEFORE_CURRENT_ROW`;
  - **scheduled open row:** `BEFORE_SCHEDULED_ROW` naming it.
- **The rewritten line** (`EmployeeHrFactsEndpoints.cs:208`):
  `// shortcut(QUAL-BF-009): an HR-facts write is never dated before the open row's start, so history before the open row cannot be corrected (a save before a scheduled row waits until that row is voided or replaced); upgrade with stage 2's per-period regime history`

## The reach as built

- **The two timelines.**
  - **Old:** the ACTIVE rows `LockTimelineAsync` locked at the head of the transaction (`LockPersonAsync` `:502`).
  - **New:** the ACTIVE rows read again by the same method on the same transaction, after the write (`RecordAsync` `:583`).
  - Both go to `WriteForHrFactsChangeAsync` (`:584`).
- **The "one day before" function:** `BackdateWorklistDerivation.HrFactsReachStart(before, after)`, `HrBackdateWorklistRepository.cs:1045-1064`.
  - It tests every row start and end of either timeline in date order.
  - On each such day it compares the RESOLVED membership: the covering ACTIVE row with the latest start, null read as on; no row is on (R5; `ResolvedOnFlexScheme` `:1068-1080`).
  - At the first day that differs it returns that day minus one, on **the single line `:1061`**, which is M-16's mutation target (`day.AddDays(-1)` → `day`).
  - It returns null when no day differs.
- **Upper end: open.** `WriteForExportedMonthsAsync(…, from, toExclusive: null)` (`:2372`) selects every export record from `from`'s month on.
  - No upper bound and no clock (R-5a-80, R-D26).
  - A change wholly in the future still lists a month exported ahead of the calendar.
- **Exported months only** (R-D12). No settled years, so no skip-path report, and QUAL-289's two-line shape cannot arise.
- **`EffectiveFrom`:** the reach's first day, `HrFactsReachStart`'s result, on every row the write lands.
- **Event:** the write's own `EmployeeHrFactsChanged.EventId`.
- **Kind:** `HR_FACTS_CHANGE`, non-blocking (`:542`).
- **One trigger per (employee, month) per write** (A8): `uq_payroll_export_employee_month` gives one export record per month, and the writer is called once per write.
- **Row order (R-5a-72).** EXPORTED_MONTH rows only. They are upserted in the order `SelectExportedMonthsSql` returns them (`ORDER BY year, month`, integers), one by one in `UpsertAndEmitExportedMonthsAsync`. That is the canonical EXPORTED_MONTH arm.

**One line per write kind.** These are worked examples, not TASK-15012-T's fixtures, which I have not seen. Monday 1 June 2026 is used, a weekday checked with `date -d`, over an "on" history with May 2026 exported:
- **create** off from 1 Jun 2026, with no rows: differs on 1 Jun → reach from Sun 31 May → **May 2026** and every later exported month. A create that is "on" or null lists nothing.
- **in-place update** of the open row `[1 Jun, open)` from off to on, same date (the undo): differs on 1 Jun → **May 2026** onward.
- **supersede** of `[2 Mar, open)` on with off from 1 Jun: differs on 1 Jun → **May 2026** onward.
- **void** of the scheduled `[1 Jun, open)` off over `[2 Mar, 1 Jun)` on (today before 1 June, May exported ahead): differs on 1 Jun → **May 2026** onward.
- **replace** of scheduled off-from-1-Jul with off-from-15-Jul: the old timeline is off on 1 Jul, the new is on → reach from 30 Jun → **June 2026** onward.
- **A regime-only write, or null ↔ explicit on:** no day differs → nothing.

## The void and replace

- **Void.** The open row X must not have started (start > today, `today` read once per handler, PAT-028).
  - `VoidAsync` sets X `status = 'VOIDED'` and `version = v+1`. X keeps its values and dates, including `effective_to` NULL, and leaves both unique indexes.
  - Then the predecessor P (the ACTIVE row whose `effective_to` equals X's start) is reopened by `ReopenAsync`: `effective_to` NULL, `version = v+1`, so P is the open row and carries the new token.
  - With no predecessor, the person has no ACTIVE row.
  - **Audit action `VOIDED`:** `facts_id` = X, `previous_data` = X before (ACTIVE, v), `new_data` = X after (VOIDED, v+1).
  - **Event:** `Action = "VOIDED"`, `FactsId` = X, no `PrecedingFactsId`, `VersionBefore` v, `VersionAfter` v+1 (R-D21 / R-5a-65).
- **Replace.** X must be the open row and not yet started; the date must be after P's start.
  - X is voided (as above), then P is closed on the new date (`CloseAsync`), then the substitute Y is inserted `[date, open)` at `version = v+1`.
  - **Audit action `REPLACED`:** `facts_id` = Y, `previous_data` = X before, `new_data` = Y.
  - **Event:** `Action = "REPLACED"`, `FactsId` = Y, `PrecedingFactsId` = X, `VersionBefore` v, `VersionAfter` v+1 (R-D21).
- **Both actions pass the CHECK.** `employee_hr_facts_audit.action` allows VOIDED and REPLACED (`init.sql:1064`; TASK-15010 under R-D6). No STOP.
- **The token.** Every write moves the person's version from v to v+1. A create continues from the highest version any of the person's rows carried, so a client holding a voided row's version cannot match a newly created row (ADR-019).

## Measured

- **Diff:** 4 files, +693 / −157 (`git diff --stat 19cf6280 HEAD`).
- **Censuses:**
  - pay-inputs `Acquire` 26 → 29 (21 exclusive, 3 shared, 5 doc mentions);
  - the table, its row type and its event 48 → 74;
  - the date codes 36 → 38.
- **Not measured:** the hand-off's run time under the exclusive lock. It is one export-selection statement plus one upsert, one event and one audit row per listed month, per write.

## Brief contradictions

1. **Line references** (existing code; I went by the code).
   - **The endpoint file:** most cited lines are about 3 lower, because the W1 sweep grew the header:
     - PUT `:98-286` (not `:95-283`);
     - transaction `:168` (not `:165`);
     - users row `:173`;
     - facts lock `:183`;
     - validator call `:144`;
     - shortcut `:140`;
     - before-row `:211-217`;
     - in place `:228-232`;
     - supersede `:233-240`;
     - GET `:55-90`.
   - **The worklist repository** (pre-TASK-15011 numbers):
     - `WriteForExportedMonthsAsync` is `:1337-1349` (not `:1194-1207`);
     - `WorklistTriggerKinds` `:148-236`;
     - `IsKnown` `:226-235`;
     - `RecalcBlockedByForTrigger` `:500-521`;
     - `WorklistTrigger` docs `:27-93`;
     - `BackdateWorklistDerivation` `:466`.
   - **`init.sql`:** the indexes are `:1055-1058` and the audit CHECK `:1064` (not `:1043-1046` and `:1052`).
   - **Tests:**
     - `FutureDate_400_NothingWritten` is `EmployeeHrFactsTests.cs:632-645` (not `:580-599`);
     - the census table is `PayInputsLockCensusTests.cs:1116-1144`, with its asserts at `:1182-1189` (not `:1009-1091`).
   - No contradiction of substance.
2. **Hint, "`WriteForExportedMonthsAsync` clips an open interval at the current Copenhagen month (`:1235-1243`)".** False since R-5a-80, as R-D26 says. The open branch uses `DateOnly.MaxValue` (`:1381-1383`). I relied on that.
3. **"`EmployeeHrFactsResolver.cs:9-10` ('No calculation reads either fact yet …') becomes false".** The W1 sweep (A2, `db79422b`) already rewrote it. It now names payroll's reader and stays true after me: the resolver reads through `GetCoveringAsync`, which now skips VOIDED.
4. **"`BackdateWorklistRowCreated.cs:51` lists the trigger vocabulary … the plan is silent".** `:51` already names `HR_FACTS_CHANGE` (TASK-15010, R-D7). The two neighbouring lists do not; see "Found, not fixed" 1.
5. **"ROADMAP.md:342 item (3): a save dated before a scheduled row is refused, naming the row".** The ROADMAP's item (3) actually says that a back-dated save supersedes everything after its date, and that the reader needs a per-period history or a warning. The refusal is REF:175's P-14 ruling, which I built. Wording only.
6. **The class remark the brief quotes** ("No pay machinery … take no pay-inputs lock …", `:28-38`) had already been rewritten by the sweep to "What pay reads … The current limit …". I rewrote that version, as R-D26 asks.
7. **The never-extras row's "worklist rows for exported months and settled years".** I followed R-D12 and the ledger row: exported months only. This is not a contradiction under R-D12; recorded for completeness.

## Declared deviations

1. **Void and replace act on the open row only.** A not-yet-started row that is not the open row (a chain of scheduled rows) answers 409 "Only the open HR facts row can be voided or replaced"; HR voids the later rows first. Why:
   - it keeps the brief's "voiding reopens the predecessor" exact;
   - it keeps one token per aggregate whose value is the open row's version;
   - the scheduled-row refusal always names the open row, so the refusal–void–save path works for every case.
   - There is a `shortcut(pending)` marker at `EmployeeHrFactsEndpoints.cs:522`.
2. **`LockReturningLiveAsync` is renamed `LockTimelineAsync` and returns the ACTIVE timeline.** The brief names the old method. The reach needs the whole old timeline from the locked read. No caller outside the endpoint exists in `src` or `tests`.
3. **`ReadHighestVersionAsync` reads VOIDED rows on purpose.** R-D26 asks that every read skip them. This read is the token's history, not what is in force; without it, a create after voiding the only row would reuse version 1 (an ABA on the If-Match token, ADR-019).
4. **`EmployeeHrFactsRow` gains `Status`.** So the audit row's `previous_data`/`new_data` JSON gains a `"status"` key for every action. A void's audit row then shows ACTIVE → VOIDED; this is TASK-15011's F5 shape for customs.
5. **The GET response gains `liveFactsId`.** Without it the editor has no id to void or replace a scheduled row. This is a contract change: REGEN, and TASK-15012-T's key-set pin.
6. **The void answers 204 with no body.** The token rides the ETag when an open row remains.
7. **Create's version is "highest + 1".** That is 1 for a person with no rows, so it is unchanged except after a void.
8. **The regime check no longer has the "date invalid → no agreement read" branch,** because no date is refused before the transaction any more.

Files: exactly the four authorized. No `tests/**`, `frontend/**`, `docs/**`, `.claude/**`, `docker/**` or `src/SharedKernel/**` edit.

## Not built / not checked

**Not built:**
- No test file (TASK-15012-T).
- No void or replace of a non-open scheduled row (deviation 1).
- No 409 "already voided": a VOIDED id answers 404.
- No ceiling date.
- No per-period regime history (stage 2).
- No fix for the R-5a-94 deadlock.
- No `employee-` lock or re-derivation (membership is not allocation).
- No settled-year rows.
- No frontend change.
- No OpenAPI edit (REGEN).

**A predecessor separated by a gap is not reopened.** The predecessor is the ACTIVE row that *ends where the voided row starts*. If a gap separates them, nothing is reopened, the person is left with closed rows and no open row, and a following create is not refused. This writer never creates gaps. I did not inspect the demo seed's HR-facts rows for gaps.

**Not checked (Docker; CI-pending, never green here):**
- every route fact;
- the SQL of `LockTimelineAsync`, `ReadHighestVersionAsync`, `VoidAsync` and `ReopenAsync` against PostgreSQL, including the void-then-reopen order against `idx_employee_hr_facts_live`;
- the hand-off's rows;
- PIN-1.

I did not run the throwaway PostgreSQL cluster. The local unit and regression suites contain no fact that runs these statements.

## Found, not fixed

1. **`src/SharedKernel/StatsTid.SharedKernel/Events/BackdateWorklistRowCreated.cs`** (cross-domain, for the Orchestrator at merge, as briefed). Remarks only; G1 does not move.
   - The `TriggerEventId` list (`:52-59`) lacks "for `HR_FACTS_CHANGE` the write's own `EmployeeHrFactsChanged`".
   - The `TriggerEffectiveFrom` list (`:61-85`) lacks "`HR_FACTS_CHANGE`: one day before the earliest day whose resolved flex-scheme membership the write changed, one value for every row the write lands".
   - `SKEMA_SAVE` is missing from both lists too (the sweep's Found 2).
2. **R-5a-94's one-row deadlock now includes the HR-facts writer** (Low to Medium: a 500 on one of two valid requests, nothing corrupted; the trigger is narrow). The sequence is under "The lock". Options, all outside my files:
   - (a) the period reopen's transaction takes the pay-inputs lock shared at its head (`ApprovalEndpoints.cs`), serialising it with every exclusive writer; the order against its `reporting-org-`/`unit-org-` locks needs analysis;
   - (b) the HR-facts writers' drift-guard lock uses `FOR NO KEY UPDATE` (`UserRepository`, SEC-062's design; Security), which does not block a foreign key's `FOR KEY SHARE`;
   - (c) the same class fix as for the other `users`-holding writers.
3. **Frontend (TASK-15014):**
   - `frontend/src/pages/admin/opfoelgning/WorklistList.tsx:101-108` has no label for `HR_FACTS_CHANGE` (nor for `CUSTOMARY_DAY_CHANGE`); the default arm shows the raw string.
   - `frontend/src/pages/admin/editPerson/HrFactsSection.tsx:272-279` still blocks future dates client-side (`EFFECTIVE_FROM_NOT_TODAY_OR_PAST`) and has no text for `BEFORE_SCHEDULED_ROW` or `NOT_AFTER_PREVIOUS_ROW`.
   - There are no void or replace controls.
   - Its 409 branch reads every non-`currentVersion` 409 as organisation drift; the void and replace 409s ("Only the open …", "already started") need their own branch.
4. **Tests (TASK-15012-T):**
   - `EmployeeHrFactsTests.cs:31-38`: the class docstring says "a date in the future … refused".
   - `S148HrFactsSpecRuntimeTests.cs:78-81`: the exact key set lacks `liveFactsId`.
   - The two stale comments R-D26 names: `HrBackdateWorklistRepositoryTests.cs:21` and `ProfileRecreateRouteTests.cs:1240-1241`.
5. **The pay-inputs recheck remark's parenthetical in `PeriodCalculationService.cs`** (the two writers) is now true for both. It is the Orchestrator's, at merge.
6. **The regime is validated against the agreement read before the pay-inputs lock** (pre-existing, Low). An agreement change committing between the check and the write could store a regime the new agreement does not allow. The resolver reads such a value as "not recorded", so no wrong answer is served.
7. **Audit-projection catalog (for the Orchestrator):**
   - no new event type;
   - `EmployeeHrFactsChanged` is now emitted by three routes (PUT, void, replace), with Action CREATED, UPDATED, SUPERSEDED, VOIDED or REPLACED (TASK-15010's text);
   - `BackdateWorklistRowCreated` gains trigger kind `HR_FACTS_CHANGE`, emitted on `employee-{id}`;
   - scope, organisation resolution, subject, payload keys and mapper kind are unchanged.

## Shortcuts taken

- **`EmployeeHrFactsEndpoints.cs:208`, `shortcut(QUAL-BF-009)`, narrowed** (the register row is the Orchestrator's, merge item 9).
  - **Limit:** a write is never dated before the open row's start, so history before the open row cannot be corrected; a save before a scheduled row waits until that row is voided or replaced.
  - **Upgrade trigger:** stage 2's per-period regime history.
  - **Severity:** Low to Medium (unchanged class, narrower than before).
- **`EmployeeHrFactsEndpoints.cs:522`, `shortcut(pending)`, new.**
  - **Limit:** only the open row can be voided or replaced; an earlier row in a chain of scheduled rows is reached by voiding the later ones first.
  - **Upgrade trigger:** HR needs to change a scheduled row that is not the latest, in one step.
  - **Severity:** Low (extra steps, never a wrong result).

## Gate results

Every step ran in the foreground, `-m:2`, one at a time, inside the shared lock via `c3-locked.sh`. Each lock was taken after 0 s. There was no MSB4166.

Logs, all in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad`:
- `t15012-build.log`
- `t15012-unit.log`
- `t15012-demoseed.log`
- `t15012-regression.log`

| Step | Result | Baseline |
|---|---|---|
| `dotnet build StatsTid.sln -m:2` (14:26:45-14:28:41Z) | **0 errors, 146 warnings**; none in a changed file | 0 / 146 |
| Unit `--no-build` | **2051 / 2051** | 2051 |
| DemoSeed `--no-build` | **180 / 180** | 180 |
| Regression `Category!=Docker` `--no-build` | **185 / 186**, the one expected red | 186 |
| GOLDEN-CHECK `git diff --stat 19cf6280 HEAD -- <the five paths>` | **printed nothing** | — |
| `dotnet build-server shutdown` (inside the lock, 14:33:39Z) | shut down | — |

The tests ran on exactly the committed text: no edit between the build and the commit.

**The expected red (exactly one):** `StatsTid.Tests.Regression.Concurrency.PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition` (`PayInputsLockCensusTests.cs:1182`):
> the call sites and the disposition table differ. Without a disposition: [src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs Exclusive x3 (table: 0)]. In the table but not found: [].

It turns green with the row under "The census".

**The predicted Docker reds** (CI; TASK-15012-T's):
- **`EmployeeHrFactsTests.FutureDate_400_NothingWritten`** (`:632-645`): 2026-12-01 and 9999-12-31 are now accepted (200), so `AssertFieldRefusalAsync(… "EFFECTIVE_FROM_NOT_TODAY_OR_PAST" …)` fails on the first date. This is the inversion the brief names.
- **`S148HrFactsSpecRuntimeTests.HrFacts_Get_SchemaMatchesRuntime`:**
  - the exact key set (`:78-81`) meets the new `liveFactsId`;
  - until REGEN, the matcher against `docs/api/openapi.json` meets it too.
- **No other Docker fact is expected to move:**
  - `EmployeeHrFactsTests`'s race helper still finds the request waiting in `… FROM users … FOR UPDATE` (the pay-inputs lock is free in those facts);
  - its version expectations (create v1, supersede v2, update v2) hold;
  - `Edit_MembershipSupersede_CutsThePayrollMonthAt16March` now also lands one `HR_FACTS_CHANGE` row for March 2026, which it does not assert against;
  - `MembershipCustomsRecheckTests` writes the table by SQL.
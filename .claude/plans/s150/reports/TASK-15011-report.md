TASK-15011-REPORT

*Reconstructed after a forced restart by a second instance of the agent, from commit `cfa87b44`, the brief and the lost agent's transcript. The code and the gate are the first instance's; every claim below was checked against the committed code.*

Commit `cfa87b44` on branch `s150-15011`, base `f717007d` (the TASK-15010 + 15010-T stack tip). Worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5b0de2061ebb83bc`. Five files, +596 / −55. Not pushed, not merged. Label (R-D8): `Backend + Infrastructure (cross-domain authorized: the ledger row's files)`.

**How much of the first instance's reasoning survives.** Its transcript keeps its tool calls and short progress notes, but its thinking is redacted except one line (09:42:46Z: it added the in-code marker for the reach's over-listing). So the first instance's intent is recoverable only from the code, its comments, the commit message and the order of its actions. Where a heading below states a reading or a decision the transcript does not record, it is marked **(second instance's reading)**.

---

## In plain words (for a product manager)

**Why this task exists.** From wave 2 (W2) the pay engine will start pricing two inputs that already exist but that nothing has read for pay so far: an institution's **flex settings** and its **customary days**. A customary day is a day off the institution grants by custom, such as 24 December or 5 June from noon. Before anything prices them, two things must already be true:
- the settings must be written into every month's frozen proof, so a later recalculation can show what was in force;
- every change to a customary day must behave like every other change to a dated pay input.

**For an institution's local administrator (the customs editor):**
- **Cancel a mistake.** A custom that has not started yet can now be **voided**, with the new `POST …/customary-days/{id}/void`. The row is kept, marked `VOIDED`, with its dates, so the history stays visible. It no longer blocks a corrected custom on the same day.
- **No voiding once started.** A custom that has started cannot be voided (409 "Customary day has already started"). It can still be withdrawn, as before.
- **"On request" is refused.** Customs with the paid mode "on request" (`ON_REQUEST`) are refused with a named 400 (`NOT_SUPPORTED`), both when creating and when reinstating. How such a day would be credited is not designed yet ("cut 3": the plan dropped this feature for now). The interim is to book the day as leave with pay.
- **The list shows voided rows.** The customs list now shows every row with its status, voided rows included.

**For HR:**
- Every customs change (create, withdraw, reinstate, void) now lands entries on HR's **backdate worklist**, under the new reason `CUSTOMARY_DAY_CHANGE`.
- The entries name every **month already sent to payroll** and every **settled holiday year** that holds a day the change touches. This covers each employee of the organisation, or only those on the custom's agreement when the custom is narrowed to one.
- These are flags. Nothing recalculates by itself (ADR-013).
- The list can over-list (see "Shortcuts taken"): HR may dismiss a line the custom turns out not to affect. It never misses one.

**For payroll:**
- **The settings travel with the configuration.** The eighteen flex settings of an institution's local profile now travel with every resolved configuration. That means every month's frozen proof records them: flex caps, settlement period, what happens above the cap and at leaving, office hours, and the paid-absence credit basis.
- **No payslip moves.** Nothing computes with the settings in W1. The byte-identical pay pin (PIN-1) checks this at CI-W1.
- **Customs writes queue with payroll.** Customs writes now take the **"pay inputs" lock**, the one lock that makes a change to a dated pay input and payroll's recording of a month take turns. So a customs change can no longer slip in between payroll reading a month and recording it.

**What was given up, and why.**
- **The worklist over-lists rather than under-lists.** It does not yet ask whether another custom outranks this one on a day, nor whether the person was employed that day. Over-listing costs HR a dismissal; under-listing would cost a wrong payslip. That trade follows the configuration writers' precedent.
- **No quota recount yet.** The customs writer does not recount anyone's used holiday quota until TASK-15051 (W2d), so it takes no per-employee lock yet.

---

## First action

- **Base.** The dispatch prompt replaced Block A's "fast-forward to local master" with an explicit base: `git checkout -B s150-15011 f717007d`.
- **HEAD before.** The first instance ran `git log --oneline -1` in its worktree: `5b557e1e` "S149 C-5 (post-close): Test Verified …".
- **The comparison with local master.** Its first attempt combined that with a `git -C` read of the main checkout's master. The worktree guard refused it (09:22:00Z), so it never printed local master itself. The prompt had named the base explicitly.
- **Branch created** (09:22:19Z): `git checkout -B s150-15011 f717007d`. `git log --oneline -3` printed:
  - `f717007d` S150 TASK-15010-T (5a c2) …
  - `882cc004` S150 TASK-15010 (5a c2) …
  - `4fba324a` S150 TASK-15010-T: the precedence pin's red-conditions note …
- **Reading before editing.** It then read TASK-15010's two reports, the five authorized files, the worklist repository in sections, the census test, and the decision sections of ADR-017 and ADR-040. At 09:28Z, before editing, it ran the three census greps.

---

## What changed (line ranges at `cfa87b44`)

**`src/Infrastructure/StatsTid.Infrastructure/ConfigResolutionService.cs`** (+48 / −3; hunks `238-244`, `252-261`, `344-352`, `355-376`)
- `:236-263`: the `ApplyProfileOverlay` summary.
  - It now says the eighteen settings are the profile's alone and that a NULL column leaves the member null.
  - The mapping list gains the nine members (`:252-261`).
- `:344-352`: the member-by-member copy gains the nine members.
- `:356-376`: new private `OfficeHoursWindows(LocalAgreementProfile)`.

**`src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs`** (+196 / −24)
- `:10`: `using StatsTid.SharedKernel.Calendar` (for `CopenhagenBusinessDate`).
- `:16-48`: the class summary is rewritten: the routes, the lock order, why the lock and the worklist, and the `ON_REQUEST` refusal.
- `:56-62`: `PaidModeNotSupported = "NOT_SUPPORTED"` and `IsRefusedPaidMode`.
- `:70-72`: the GET remark (voided rows included).
- **Create (`:90-174`):**
  - `HrBackdateWorklistRepository` and `TimeProvider` are injected (`:95`, `:101`), and `today` is read once (`:110-111`).
  - Pay-inputs lock at `:141-143`.
  - The event id is captured (`:159`) and the worklist hand-off runs at `:161-163`.
- **Withdraw (`:176-264`):** injections (`:182`, `:188`), `today` (`:200-201`), lock (`:208-209`), the voided refusal (`:223-227`), the worklist (`:251-253`).
- **Reinstate (`:266-381`):** injections (`:276`, `:282`), `today` (`:297-298`), lock (`:305-306`), the voided refusal (`:320-324`), the `ON_REQUEST` refusal (`:330-335`), the worklist (`:368-370`).
- **New void route (`:383-459`).**
- `:464-476`: new helpers `Reach(...)` and `IsVoided(...)`.
- `:478-538`: `RecordAsync` now returns `Task<Guid>`, the event id (`:485`, `:537`).
- `:540-549`, `:616-617`: `ValidateCreate` refuses `ON_REQUEST`.
- `:656-658`: new `Voided()` answer.
- `:680`: `ToResponse` maps `Status`.
- `:690-698`: the request DTO remark.

**`src/Infrastructure/StatsTid.Infrastructure/CustomaryDayRepository.cs`** (+47 / −17)
- `:7-16`: the class remark (voiding is a dated fact; a voided row keeps its dates; the overlap guard skips it).
- `:29-31`: the `GetByOrgAsync` remark (voided rows included, each with its status).
- `:68-82`: the `LockOrganisationAsync` remark: it is now "the first row lock … right after the exclusive pay-inputs lock". It was "the first statement".
- `:92-94`: the `LockByIdAsync` remark (a voided row is returned, so a write can refuse it by name).
- `:106-113`, `:121`: `FindOverlapAsync` filters `status = 'ACTIVE'` (R-D18).
- `:170-171`, `:180`: `WithdrawAsync` filters `status = 'ACTIVE'`.
- `:190-208`: new `VoidAsync`.
- `:210`: the audit remark now lists VOIDED (R-D18's stale remark, `:183` at base).
- `:276`: `Read` maps `status`.
- `:284-287`, `:302`: `CustomaryDayRow` gains `string Status` (positional, after `ValidTo`).

**`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs`** (+297 / −8; hunks `46-48`, `86-89`, `112-134`, `144-146`, `214-225`, `234-235`, `485-486`, `909-967`, `1998-2186`)
- `:43-48`: the `WorklistTrigger.EventId` documentation names the customs write's own `CustomaryDayChanged`.
- `:86-89`: the `EffectiveFrom` documentation gains the `CUSTOMARY_DAY_CHANGE` item.
- `:111-128`: new record `CustomaryDayReach`.
- `:130-135`: the `CoveredEmployee` remark names both overloads.
- `:140-147`: the `WorklistTriggerKinds` summary names the Skema save and the customary-day write.
- `:214-224`: the constant `CustomaryDayChange = "CUSTOMARY_DAY_CHANGE"`.
- `:226-235`: `IsKnown` includes it.
- `:485-486`: `RecalcBlockedByForTrigger` gives the explicit non-blocking arm.
- `:910-944`: new pure `BackdateWorklistDerivation.CustomaryDayDays`.
- `:946-967`: new pure `BackdateWorklistDerivation.SettledYearSpan`.
- `:1998-2101`: section header and the new `WriteForCustomaryDayChangeAsync`.
- `:2103-2157`: the new customs overload of `GetCoveredEmployeesAsync`.
- `:2159-2180`: new private `CustomaryDayThreatensSettledYearAsync`.
- `:2182-2185`: helpers `Later` and `Earlier`.

**`src/Backend/StatsTid.Backend.Api/Contracts/CustomaryDayResponses.cs`** (+8 / −3)
- `:5-9`: the vocabulary header gains `status`, and the note that the writer refuses `ON_REQUEST`.
- `:11-20`: the `CustomaryDayResponse` remark.
- `:35`: new `[property: AllowedValues("ACTIVE", "VOIDED")] string Status`, after `ValidTo`.

**Remarks rewritten (PAT-032, brief item 7).** All in the authorized files:
- `ConfigResolutionService.cs:236-263`.
- `CustomaryDayEndpoints.cs`: `:16-48` (the base's "No pay machinery … take no pay-inputs lock … land no row on HR's worklist" paragraph, `:35-38` at base, replaced), `:70-72`, `:266-270`, `:478-484`, `:540-549`, `:690-698`.
- `CustomaryDayRepository.cs`: `:7-16`, `:29-31`, `:68-82`, `:92-94`, `:106-113`, `:170-171`, `:210`, `:284-287`.
- `CustomaryDayResponses.cs:5-9`, `:11-20`.
- `HrBackdateWorklistRepository.cs`: `:43-48`, `:86-89`, `:130-135`, `:140-147`.

---

## The overlay as built

`ConfigResolutionService.ApplyProfileOverlay` (`ConfigResolutionService.cs:264-354`) copies each member straight from the profile, **local only**:
- No central or override value is read for these nine.
- A NULL column leaves the member null ("not set").
- Nothing is logged for them, unlike the four legacy overrides.

| Member (`AgreementRuleConfig`) | Source column(s) on `local_agreement_profiles` | Line |
|---|---|---|
| `FlexSettlementPeriod` | `flex_settlement_period` | `:344` |
| `FlexCapTestPeriod` | `flex_cap_test_period` | `:345` |
| `FlexPlusCapHours` | `flex_plus_cap_hours` | `:346` |
| `FlexMinusCapHours` | `flex_minus_cap_hours` | `:347` |
| `FlexDailyCreditCapHours` | `flex_daily_credit_cap_hours` | `:348` |
| `FlexAboveCapAction` | `flex_above_cap_action` | `:349` |
| `FlexLeavingAction` | `flex_leaving_action` | `:350` |
| `OfficeHours` | the ten `office_hours_{mon,tue,wed,thu,fri}_{start,end}` | `:351`, via `OfficeHoursWindows` `:361-376` |
| `PaidAbsenceCreditBasis` | `paid_absence_credit_basis` | `:352` |

That is 7 + 10 + 1 = 18 columns (`init.sql:923-942`; `LocalAgreementProfile.cs:33-51`).

**`OfficeHours`.**
- It holds one `OfficeHoursWindow(day, start, end)` per weekday whose start and end are both set, in Monday-to-Friday order (`:364-368`, `:371-375`).
- It is `null`, not `[]`, when no weekday has a window (`:369`). That matches TASK-15010's shape.
- The table's CHECKs allow both or neither of a day's pair, so a half-set pair cannot reach the overlay.

**Both reads carry the overlay.**
- The pool read (`:140-147`) and the `(conn, tx)` read (`:150-158`) both run the one layering body `ResolveLayersAsync` (`:172-192`), which calls `ApplyProfileOverlay` at `:191`.
- Both `LocalAgreementProfileRepository.GetInForceAsync` overloads share one `SELECT *` (`LocalAgreementProfileRepository.cs:117-120`), and `MapReader` (`:744-783`) maps the eighteen columns. So the overlay receives real values on both paths. *(Checked by the second instance.)*
- `PositionOverrideConfigs.ApplyOverride` is untouched, as the brief says. The nine are null after the central and override layers, and the overlay sets them.

**PIN-1.** Expected unchanged: no arithmetic reads the nine in W1. It is not run locally (Docker), so it is CI-W1's to confirm.

---

## The lock

**Each route's transaction head.** All four routes open READ COMMITTED explicitly (PAT-015). The pay-inputs lock exclusive is the **first statement** of every transaction.

| Route | Tx opened | `PayInputsLock.AcquireExclusiveAsync` | `organizations` row `FOR NO KEY UPDATE` | custom's row `FOR UPDATE` | write | record (audit row → outbox event → audit projection) | worklist rows | commit |
|---|---|---|---|---|---|---|---|---|
| create `POST …/customary-days` | `:138` | **`:143`** | `:145` | (none; the overlap read `:151` runs under the org lock) | `InsertAsync` `:158` | `:159-160` | `:162-163` | `:164` |
| withdraw `POST …/{id}/withdraw` | `:205` | **`:209`** | `:211` | `LockByIdAsync` `:217` | `WithdrawAsync` `:247` | `:249-250` | `:252-253` | `:254` |
| reinstate `POST …/{id}/reinstate` | `:302` | **`:306`** | `:308` | `LockByIdAsync` `:314` | overlap `:358`, `InsertAsync` `:365` | `:366-367` | `:369-370` | `:371` |
| void `POST …/{id}/void` (new) | `:412` | **`:416`** | `:418` | `LockByIdAsync` `:424` | `VoidAsync` `:442` | `:444-445` | `:447-448` | `:449` |

(Line numbers are `CustomaryDayEndpoints.cs` at `cfa87b44`. `RecordAsync` writes the audit row at `:501`, the outbox event at `:527` and the audit-projection row at `:536`.)

**Nothing is held before the lock.** The scope check (`OrgScopeValidator`) and the create's agreement-code read (`CustomaryDayRepository.AgreementCodeExistsAsync`, `await using` its own connection, `:55-66`) finish on their own connections before the transaction opens. That satisfies Block C's deadlock rule.

**The worklist tail takes no lock of its own.** `WriteForCustomaryDayChangeAsync` runs on the route's `conn`/`tx` and only reads, without `FOR UPDATE` or `FOR SHARE`:
- `user_organisations`, `user_agreement_codes`, `payroll_export_records`, `vacation_settlements`, `users` and `entitlement_configs`.

It then upserts `hr_backdate_worklist` rows and enqueues `BackdateWorklistRowCreated` with its audit rows. It takes no advisory lock. The only explicit row lock in the file is the resolve path's (`HrBackdateWorklistRepository.cs:1250-1260`), which this writer does not call.

**The lock order, checked against every order in Block C:**
- **Customs writer (all four):** pay inputs (X) → `organizations` row `FOR NO KEY UPDATE` → `customary_days` row `FOR UPDATE` (not on create) → the write → audit row, event, audit projection → worklist rows.
- **Re-deriving writer** (pay inputs X → `employee-` × n → own locks → …): both start with pay inputs exclusive, so they can never hold locks at the same time; no inversion is possible. The customs writer takes no `employee-` lock (W1; brief item 2), so the rule "`employee-` right after pay inputs" holds vacuously.
- **Settlement reversal** (pay inputs S or X → `employee-` → `users` row → settlement rows): shared and exclusive conflict, so the two never overlap. The customs writer also never locks `users` or settlement rows.
- **Payroll export and correction** (pay inputs S, first): never overlap with a customs write.
- **User creation** (pay inputs X, first): serialized.
- **Skema save** (`employee-` only, never pay inputs): it can run beside a customs write. No advisory-lock cycle is possible, because the customs writer takes no `employee-` lock and the Skema save takes no pay-inputs lock. Neither locks `organizations` or `customary_days`. The only shared resource is an `hr_backdate_worklist` row both may append to (see Second-instance findings, F3). That is a row wait, not an inversion of a Block C order.
- **Not in Block C, checked anyway:** the organisation soft-delete and move (`AdminEndpoints.cs:448`, `:564`, `:598`) lock the `organizations` row `FOR UPDATE` without the pay-inputs lock. After it they touch only `organizations`, the outbox and the audit projection. A customs write waiting at its org lock holds nothing those need, so there is no cycle. The org create's `FOR SHARE` on the parent MAO (`AdminEndpoints.cs:226`) locks a different row than any customs write on an ORGANISATION, and blocks only behind a delete.

**Verdict: no inversion against any order in Block C.**

---

## The census

**n = 4 new exclusive sites**, one per route (no shared helper):
- `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs:143` (create)
- `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs:209` (withdraw)
- `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs:306` (reinstate)
- `src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs:416` (void)

**`git grep -n "PayInputsLock.Acquire" -- src`:** 22 hits at `f717007d`, 26 at `cfa87b44`. Each classified:
- **(a) authorized, new: 4 exclusive sites**, the four lines above.
- **(b) expected and unchanged: 14 exclusive + 3 shared code sites.** These are the existing table's:
  - `AdminEndpoints.cs:1032`, `:1877`, `:3058`
  - `AgreementConfigEndpoints.cs:523`
  - `ConfigEndpoints.cs:310`
  - `EmployeeProfileEndpoints.cs:457`, `:1536`
  - `EmploymentDateEndpoints.cs:214`, `:581`
  - `PositionOverrideEndpoints.cs:163`, `:372`, `:530`, `:693`
  - `SettlementReversalService.cs:189` (exclusive) and `:191` (shared)
  - `PayrollExportService.cs:300` (shared)
  - `RetroactiveCorrectionService.cs:379` (shared)
- **(b) expected and unchanged: 5 doc-comment `<see cref>` hits**, not sites (the test skips `///` lines):
  - `EmployeeConsumptionLock.cs:43`
  - `PayrollExportRecordRepository.cs:29`, `:160`
  - `PeriodCalculationService.cs:1027`, `:1880`
- **Total after:** 18 exclusive + 3 shared + 5 doc mentions = 26.
- The new remarks in the changed files cite `<see cref="PayInputsLock"/>` without `.Acquire`, so they add no hit.

**What TASK-15011-T adds to `tests/StatsTid.Tests.Regression/Concurrency/PayInputsLockCensusTests.cs`.** The table is at `:1016-1037` at `f717007d`. The row below is worded like the existing EXCLUDED rows. It sorts after the `ConfigEndpoints.cs` row (`:1022`) and before `EmployeeProfileEndpoints.cs` (`:1023`):

```csharp
        new("src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs", "Exclusive", 4,
            "EXCLUDED: customs re-derive quota use from W2d (TASK-15051)"),
```

Edits that go with it:
- `// Exclusive, 14.` (`:1018`) becomes `// Exclusive, 18.`.
- `Assert.Equal(14, …)` (`:1080`) becomes `Assert.Equal(18, …)`. The shared count stays 3.
- The docstring's "The expected result after W0 is **14 exclusive and 3 shared**" (`:1003`) and the Kind/Red-conditions note (`:1006-1007`) need the new totals.

**Caution for the wording.** The disposition must not contain the uppercase token `REDERIVES`.
- The test evidence-checks every `REDERIVES` row by requiring the literal `Rederive` in the file (`:1085-1090`).
- `CustomaryDayEndpoints.cs` says "re-derives" (hyphenated), not `Rederive`. So a `REDERIVES` disposition would fail the test.
- The brief's text (REF:151) is safe as written.

**The other two censuses.** Both were run at the base (09:28Z) and after (09:40Z):
- **`customary_days|CustomaryDayRow|CustomaryDayChanged`: 45 hits → 55.** Every reader and writer of `customary_days` in `src` is in `CustomaryDayRepository.cs`. Each was checked for a voided row:
  - `GetByOrgAsync` `:38`: unfiltered on purpose; the list shows the history.
  - `LockByIdAsync` `:99`: unfiltered on purpose; a write refuses a voided row by name.
  - `FindOverlapAsync` `:119-121`: filters `status = 'ACTIVE'`.
  - `InsertAsync` `:145`: a new row is ACTIVE by the column's DEFAULT.
  - `WithdrawAsync` `:178-180`: filters ACTIVE.
  - `VoidAsync` `:199-202`: filters ACTIVE.
  - `InsertAuditAsync` `:220`: the audit table.
  - The other hits are (b) unchanged or (a) authorized: the event type and its mapper (`CustomaryDayChangedAuditMapper.cs:10-15`), the DI registrations (`Program.cs:449-450`), the type map (`EventSerializer.cs:235`), the event itself, `CustomaryDay.cs:5`, and the endpoint, contract and worklist hits in the authorized files.
  - No other `src` code reads `customary_days` yet. TASK-15013's reader is not merged.
- **`WorklistTriggerKinds\.|ConfigPublished =|SkemaSave =`: 57 hits → 62.** All five new hits are (a), in `HrBackdateWorklistRepository.cs`:
  - `:48` and `:86` (remarks), `:486` (the non-blocking arm), `:2009` (remark), `:2058` (the trigger's construction).
  - The other 57 are (b) unchanged: `AdminEndpoints.cs` 7, `AgreementConfigEndpoints.cs` 2, `ConfigEndpoints.cs` 2, `EmployeeProfileEndpoints.cs` 4, `EmploymentDateEndpoints.cs` 3, `PositionOverrideEndpoints.cs` 2, `SkemaEndpoints.cs` 4, `SettlementReversalService.cs` 2, and the worklist repository's own 31.
  - No other `src` switch on the kinds needs the new one.
  - Outside `src`, the frontend's label switch does (see "Found, not fixed").
  - (At 09:40Z the first instance also ran the regex with `CustomaryDayChange =` added and got 63; the brief's regex gives 62.)

---

## The worklist as built

This section is written for TASK-15011-T's Docker facts. All lines are `HrBackdateWorklistRepository.cs` at `cfa87b44` unless named otherwise.

**Entry point.** It is called once per write, last in the write's transaction, after the record:

```csharp
public async Task<IReadOnlyList<Guid>> WriteForCustomaryDayChangeAsync(
    NpgsqlConnection conn, NpgsqlTransaction tx, CustomaryDayReach reach,
    Guid eventId, string actorId, DateOnly today, CancellationToken ct)   // :2044-2051
```

- `today` is the handler's one read of the business date, `CopenhagenBusinessDate.Today(timeProvider)` (PAT-028).
- Unlike `WriteForConfigurationChangeAsync`, it does not read the clock itself.

**(a) The reach rule.** `CustomaryDayReach(OrgId, AgreementCode, SingleDate, RecurringMonth, RecurringDay, From, ToExclusive)` (`:121-128`) is built by `CustomaryDayEndpoints.Reach(row, from, toExclusive)` (`CustomaryDayEndpoints.cs:466-473`) from the row as stored after the write:

| Write | `From` | `ToExclusive` | Call site |
|---|---|---|---|
| create | the new row's `valid_from` | null (open) | `CustomaryDayEndpoints.cs:162-163` |
| withdraw | the new `valid_to` | null (open: the row was open before) | `:252-253` |
| reinstate | the new row's `valid_from` | null (open) | `:369-370` |
| void | the row's `valid_from` | the row's `valid_to` (null if it was open) | `:447-448` |

**The reached days** are the custom's own days inside `[From, ToExclusive)`, never the whole stretch. They come from `BackdateWorklistDerivation.CustomaryDayDays(reach, from, toExclusive)` (`:917-944`), which is pure, lazy and in date order:
- **A single date** is reached when `lo ≤ date < hi`, where:
  - `lo` = the later of the call's `from` and `reach.From`;
  - `hi` = the earlier of the two ends, either of which may be open.
- **A recurring day** is `(month, day)` in every year from `lo` until `hi`. A recurring 29 February falls in leap years only.
- **An open recurring reach** runs to year 9999 lazily. Every caller bounds it or takes the first day.

**(b) Coverage.** A new public overload beside the configuration one (R22):

```csharp
public async Task<IReadOnlyList<CoveredEmployee>> GetCoveredEmployeesAsync(
    NpgsqlConnection conn, NpgsqlTransaction tx, CustomaryDayReach reach, CancellationToken ct)   // :2119-2157
```

How it matches:
1. **Organisation rows.** It reads `user_organisations` rows with `org_id = reach.OrgId` that overlap the stretch `[From, ToExclusive)` (`SelectOrganisationRowsInReachSql`, `:1173-1181`, read at `:2129-2130`). If there are none, it returns empty.
2. **Agreement rows, when the custom is narrowed.** If `reach.AgreementCode` is set, it also reads `user_agreement_codes` rows of that code overlapping the stretch (`SelectAgreementCodeRowsInReachSql`, `:1153-1161`, read at `:2137-2138`).
3. **Day-by-day matching.** Per employee (ordinal id order), it computes `BackdateWorklistDerivation.MatchingIntervals(stretch, …)`:
   - unscoped: the organisation rows alone;
   - scoped: the agreement rows, with the organisation rows as the second dimension (both on the same day).
   - An employee with organisation rows but no agreement rows of the code is skipped.
4. **Keep only real hits.** An employee is kept only when at least one matching interval holds a reached day (`:2152-2153`).
5. **Result.** `CoveredEmployee(EmployeeId, Intervals)`, with the intervals half-open.

Not applied: no `is_active` filter (a leaver's paid months can be stale), no employment window, no customs precedence (the shortcut below). The organisation is matched exactly; no parent or child walk.

**Per covered employee, the exported months (`:2066-2082`):**
- If the employee has no export record (`ReadEarliestExportedMonthStartAsync` is null), there is no exported-month row.
- Otherwise, for each matching interval, it walks each reached day from the later of the interval start and the Monday of the earliest exported month's opening week (`WeeklyContext.WeekStart(earliestExport)`), up to before the earlier of the interval end and `FirstDayOfNextMonth(today)`.
- For each such day it calls `SelectExportedMonthsAsync(conn, tx, employeeId, day, day.AddDays(1), today, ct)` (`:1317-1348`, the configuration hand-off's selection). That selects the day's month, plus the next month when the day's Monday-to-Sunday week runs into it (S145 R5(a), still F1 until W3).
- The selections are united in a `SortedDictionary` keyed by (year, month), so each month gets **one** upsert.
- Why the bound is safe: a day before that Monday has a week that ends before any exported month starts; no month after the current Copenhagen month is exported yet.
- Example: a single-date custom on Wednesday 31 December 2025 has the week Monday 29 December 2025 to Sunday 4 January 2026. It lists December 2025 and January 2026 when both are exported.

**Per covered employee, the settled years (`:2084-2097`):**
- It reads the ACTIVE settlements: the highest sequence per (type, year), not REVERSED, in (type, year) order (`:1096-1110`).
- A settlement is **selected once** when any reached day d in a matching interval, inside `SettledYearSpan(type, year)` (`:954-967`), passes `ThreatensSettledYearAsync(… d, d+1 …)` (`:2428-2445`). That test has two halves:
  - **(a)** d ≤ the settlement's boundary date, or the boundary is unknown;
  - **(b)** d lies in the accrual window or the taking window under the live reset month, or the reset month cannot be read (then true).
- `SettledYearSpan` is the hull of both windows over all twelve reset months. It bounds the open recurring walk. A day outside it fails half (b) under every reset month, so the bound changes no answer. In particular, with an unreadable reset month it flags only years holding a reached day, which is tighter than a per-interval call but never misses one. `ResolveForYear` cannot throw for reset months 1-12 (`EntitlementPeriodResolver.cs:134-190`; second instance checked).
- The selected settlements go to `UpsertAndEmitSettledYearsAsync` (the existing tail).

**(c) `EffectiveFrom`.** It is **the write's first reached day**: `CustomaryDayDays(reach, reach.From, reach.ToExclusive).Take(1)` (`:2055-2058`).
- It is computed once per write, before coverage, and the same value goes on every row the write lands, for every employee and period. This follows ruling A7's shape for configuration writes, documented at `:86-89`.
- If the reach holds no day at all (for example a single date before the custom's `valid_from`), the writer returns empty and lists nothing (`:2056-2057`).
- Example: a recurring 24 December custom created valid from 1 January 2025 has `EffectiveFrom` = 24 December 2025 on every row it lands, including a later year's row.

**The trigger.** `new WorklistTrigger(WorklistTriggerKinds.CustomaryDayChange, eventId, firstDay, actorId)` (`:2058`), validated by `ValidateTrigger` (`:2059`):
- `kind` = `"CUSTOMARY_DAY_CHANGE"`;
- `eventId` = the write's own `CustomaryDayChanged.EventId`, returned by `RecordAsync` (`CustomaryDayEndpoints.cs:537`);
- `actorId` = `actor.ActorId ?? "unknown"`.

**One trigger per (employee, month) and per (employee, year) per write** (ruling A8):
- The exported months are united before the upsert.
- Each active settlement is added to `selected` at most once.
- The existing upserts append one trigger element per row, with that row's baseline captured at append (PAT-026: the export's content hash, or the settlement's sequence and state). They emit one `BackdateWorklistRowCreated` plus its audit row per row, in the same transaction.

**No skip-path report.**
- No customs route calls `WriteForSkippedSettledYearsAsync`, so a settled-year row gets exactly one `CUSTOMARY_DAY_CHANGE` trigger per write, with no `storedUse`/`wouldBeUse` figures. QUAL-289's two-line shape cannot arise from this writer in W1.
- The kind is non-blocking: `RecalcBlockedByForTrigger` returns null for it (`:485-486`).

**The return value.** It is the affected row ids per employee in id order: exported months in month order, then settled years. The routes ignore it.

---

## The void route

**Shape** (`CustomaryDayEndpoints.cs:383-459`):

`POST /api/config/{orgId}/customary-days/{customId:guid}/void`
- **No request body.**
- `RequireAuthorization("LocalAdminOrAbove")`, plus the same LocalAdmin-floor scope check as the siblings (`:401-404`).
- **200** with `CustomaryDayResponse`, whose `status` is `"VOIDED"` (`:450`); `.Produces<CustomaryDayResponse>(200)` at `:459`.

**Refusals, in this order:**

| Condition | Status | Body |
|---|---|---|
| scope check fails | 403 | `{ error: "Access denied", reason }` (the validator's date-free reason) |
| organisation soft-deleted after the scope check (at the org lock) | 403 | `{ error: "Access denied", reason: "Organization not found" }` (`:418-422`, `:663-664`) |
| no such custom in this organisation | 404 | `{ error: "Customary day not found" }` (`:425-429`) |
| already voided | 409 | `{ error: "Customary day is voided" }` (`:430-434`, `:657-658`) |
| **started**: `valid_from <= today` | 409 | `{ error: "Customary day has already started" }` (`:435-439`) |

- **"Not yet started"** means `valid_from > today`, with `today` read once per handler (`:406-408`, PAT-028). It is the writer's check, not a CHECK (R-D18).
- **A withdrawn custom** that has not started can be voided too. Its reach is then `[valid_from, valid_to)`.
- **The write.** `VoidAsync` (`CustomaryDayRepository.cs:194-208`) sets `status = 'VOIDED'` and `version + 1`, keeping the dates (`WHERE … AND status = 'ACTIVE'`).
- **The audit action written** is `"VOIDED"`, through `RecordAsync(…, "VOIDED", before: current, voided, versionBefore: current.Version, …)` (`:444-445`). `customary_days_audit.action`'s CHECK allows VOIDED at the base (`init.sql:1020`; TASK-15010 under R-D6). No STOP was needed.
- **The event** is `CustomaryDayChanged` with `Action = "VOIDED"`, carrying the row's dates. The event has no status member (TASK-15010's vocabulary).
- **Then come** the audit-projection row and the worklist rows, which reach every day the custom would have covered.

**Voided rows elsewhere:**
- **The list shows voided rows.** `GetByOrgAsync` has no status filter (`CustomaryDayRepository.cs:32-49`), and each row carries `status`. TASK-15014 shows them.
- **The overlap guard** skips voided rows (`:121`), so a corrected custom can take the same day.
- **Withdraw and reinstate** of a voided row answer 409 "Customary day is voided" (`CustomaryDayEndpoints.cs:223-227`, `:320-324`).

---

## The `ON_REQUEST` refusal

**The code is `NOT_SUPPORTED`** (`CustomaryDayEndpoints.cs:59`). It is distinct from `UNKNOWN_VALUE`, so a client can tell "deferred" from "not in the vocabulary". It is returned in the house 400, `{ error: "Customary day validation failed", fields: [ { field: "PaidMode", code: "NOT_SUPPORTED", nearestValid: null } ] }` (`:640-649`). One predicate, `IsRefusedPaidMode` (`:61-62`), serves both routes.

**The routes that refuse it:**
- **Create.** It is refused in `ValidateCreate` (`:616-617`) before any transaction, so it never reaches the CHECK (no 500).
  - It runs after the presence rule. A `CLOSURE_DAY` that names a mode still answers `NOT_ALLOWED`, because a field keeps its first error (`:553-557`).
  - A `PAID_DAY_OFF` with `ON_REQUEST` answers `NOT_SUPPORTED`. With an invalid kind, `ON_REQUEST` also answers `NOT_SUPPORTED`.
- **Reinstate** (R-D9: "update" means reinstate). It is refused when the withdrawn row's stored mode is `ON_REQUEST` (`:330-335`), because the reinstate copies that mode (`:353`).
  - This runs inside the transaction, after the voided and not-withdrawn checks and before `BEFORE_WITHDRAWAL`. It is rolled back.
  - The field named is `PaidMode`, which the reinstate body does not carry; the cause is the stored row's mode.
- **Withdraw and void** write no paid mode and do not refuse.
- **The CHECK stays.** `init.sql:995` and the `PaidModes` vocabulary (`:54`) still list the value, and the response's `paidMode` `AllowedValues` still include it (`CustomaryDayResponses.cs`).
- **No seed or tool holds an `ON_REQUEST` row.** `git grep -c ON_REQUEST -- tools docker` finds only the CHECK, and the only inserts into `customary_days` outside the seeds are these two routes (`CustomaryDayEndpoints.cs:158`, `:365`). So no month can freeze one.

---

## The contract (for REGEN and TASK-15014)

- **`CustomaryDayResponse`** (`src/Backend/StatsTid.Backend.Api/Contracts/CustomaryDayResponses.cs:21-39`) gains `status: "ACTIVE" | "VOIDED"`, a required string after `validTo` and before `version` (`:35`).
  - It appears on the list rows, the create and reinstate 201s, the withdraw 200, and the void 200.
  - `paidMode` keeps `"GIVEN_TO_ALL" | "ON_REQUEST" | null`.
- **New route:** `POST /api/config/{orgId}/customary-days/{customId}/void`.
  - No request body.
  - It responds 200 with `CustomaryDayResponse`. OpenAPI will show only the 200, as for the siblings, which declare only their success.
  - Its error bodies are listed under "The void route".
- **New 400 code** `NOT_SUPPORTED` on field `PaidMode`, from create and reinstate.
- **New 409 body** `{ error: "Customary day is voided" }` from withdraw, reinstate and void. **New 409** `{ error: "Customary day has already started" }` from void.
- **The list** (`GET …/customary-days`) now includes voided rows.
- **No new 403 shape.** Every 403 is the scope validator's or `OrganisationNotFound`; both are date-free (ADR-040 D7).
- `docs/api/openapi.json` and `frontend/src/lib/api-types.ts` were **not** touched. They are REGEN on TASK-15012's branch.
- **The audit row's JSON** (`customary_days_audit.previous_data` and `new_data`) now carries `"status"`, because it serializes the whole `CustomaryDayRow` (`CustomaryDayRepository.cs:230-232`).
- **No new event type.** The audit-projection catalog rows for `CustomaryDayChanged` and `BackdateWorklistRowCreated` (`docs/operations/audit-projection-catalog.md:144`, `:152`) enumerate neither actions nor trigger kinds, so they need no new row. The Orchestrator may add that the void route also emits `CustomaryDayChanged`.

---

## Measured

- **Diff:** 5 files, +596 / −55 (`git diff --shortstat f717007d cfa87b44`).
- **Censuses** (first instance's, re-run read-only by the second instance with the same counts):
  - pay-inputs `Acquire` hits 22 → 26: 14 → 18 exclusive, 3 shared, 5 doc mentions;
  - customs hits 45 → 55;
  - trigger-kind hits 57 → 62.
- **Gate counts:** see "Gate results".
- **Not measured:** the hand-off's run time per covered employee under the exclusive pay-inputs lock (see F4).

---

## Brief contradictions

1. **The restart prompt's census breakdown.**
   - · Claim (this second instance's prompt): "26 after. That is 18 exclusive plus 3 shared code sites, plus one docstring mention."
   - · What the code shows: 18 + 3 + **five** doc-comment `<see cref>` hits (`EmployeeConsumptionLock.cs:43`, `PayrollExportRecordRepository.cs:29`, `:160`, `PeriodCalculationService.cs:1027`, `:1880`) = 26. The brief itself has it right ("plus five doc-comment hits", item 2).
   - · `git grep -n "PayInputsLock.Acquire" cfa87b44 -- src`.
2. **"update" in AC-1.5 and the ledger row.** There is no update route. R-D9 rules that "update" means reinstate, because reinstate copies the withdrawn row's paid mode (`CustomaryDayEndpoints.cs:353` at `cfa87b44`; `:287` at base).
   - The first instance refuses `ON_REQUEST` on **create and reinstate**.
   - The contract fact keeps its name `OnRequestCustom_RefusedOnCreateAndUpdate` (TASK-15011-T's).
3. **R-D18 vs brief item 4, on the list read** **(second instance's reading; the transcript records no reasoning).**
   - R-D18 (binding, takes precedence): "the overlap guard … and every customs read you add or touch filter `status = 'ACTIVE'`."
   - Brief item 4: "Whether the list read (`:27-46`) shows voided rows is yours; report it, because TASK-15014 shows them."
   - The code keeps two touched reads unfiltered, deliberately (their remarks say why):
     - `GetByOrgAsync` (`CustomaryDayRepository.cs:29-49`): the editor shows the history;
     - `LockByIdAsync` (`:92-104`): a write refuses a voided row by name with 409 rather than 404.
   - Every read that decides what is in force, and every write, does filter: `FindOverlapAsync` `:121`, `WithdrawAsync` `:180`, `VoidAsync` `:202`.
   - Listed under "Declared deviations" for a ruling.
4. **The brief's existing-code line references all hold at the base `f717007d`.** These cover the worklist repository's `:27-88`, `:122-197`, `:188-196`, `:428-447`, `:1217-1248`, `:1230-1243`, `:1719-1723`, `:1735-1739`, `:1800-1865`, `:1827` and `:2036-2043`; the endpoints' `:45`, `:73`, `:115`, `:118`, `:147`, `:170`, `:173`, `:224`, `:250`, `:253` and `:277-289`; the repository's `:101-130`, `:27-46` and `:183`; and `init.sql:995` and `:1016`.
   - One reference points to a body rather than a declaration: `WriteForConfigurationChangeAsync` "`:1766-1794`" is the method body; the declaration is at `:1745`.
   - The plan's `:202-281` for the overlay is pre-TASK-15003, as the brief itself notes.
   - No contradiction of substance.
5. **Item 3(c), `EffectiveFrom`** **(second instance's reading).** The brief says "the earliest day the change reaches." Built as the first **custom day** inside the write's stretch, not the stretch's start. A withdrawal dated 1 June 2026 of a recurring 24 December custom therefore carries 24 December 2026, not 1 June. That is the earliest day the change reaches, because a custom affects only its own days. Reported so TASK-15011-T expects it.

---

## Declared deviations

1. **Two customs reads do not filter `status = 'ACTIVE'`** (R-D18: "every customs read you add or touch").
   - `GetByOrgAsync` (`CustomaryDayRepository.cs:32-49`) returns voided rows with their status. Brief item 4 leaves this open, and TASK-15014 shows them.
   - `LockByIdAsync` (`:95-104`) returns a voided row so withdraw, reinstate and void can answer 409 "Customary day is voided" (`CustomaryDayEndpoints.cs:223-227`, `:320-324`, `:430-434`) instead of a misleading 404.
   - Neither read decides what is in force.
   - **(Recorded by the second instance. The first instance documented the behaviour in its remarks and commit message, but the transcript does not show it declaring this as a deviation.)** The Orchestrator rules.

No other departure from the brief, the invariants or the scope was found.
- Files: exactly the five authorized.
- No `tests/**`, `frontend/**`, `docs/**`, `init.sql` or generated-file edit.

---

## Not built / not checked

**Not built (deliberately):**
- No test file. TASK-15011-T writes the facts.
- No `employee-` lock and no quota re-derivation. The customs writer re-derives from W2d (TASK-15051).
- No skip-path report (TASK-15051).
- `ON_REQUEST` itself (cut 3).
- `FROM_TIME` validation against office hours (W2d).
- Customs precedence (P-12) and the employment window are not applied in the reach (the shortcut below).
- No If-Match or version precondition on the void, as on the sibling customs writes. The row's `version` still advances on every write.
- No frontend label for the new kind, and no editor change (see "Found, not fixed").

**Not checked (could not verify here):**
- Every Docker-gated fact is **CI-pending**:
  - `CustomaryDayVoidTests`, `OnRequestCustom_RefusedOnCreateAndUpdate`;
  - the worklist facts for the four writes;
  - `CustomEdit_TripsTheRecheck` (TASK-15013-T's);
  - PIN-1 2/2 at CI-W1.
- Whether any Docker fact pins, byte for byte, a resolved configuration built over a local profile that sets the eighteen. The forward-versus-replay fact (`FrozenConfigReplayTests`) compares two runs of the same overlay. `ConfigSeedParityTests` asserts no profile exists.
- The hand-off's run time for a large organisation (F4).
- The Skema save's settled-year append order (F3).
- Whether TASK-15013's reader matches a custom to employees by the exact organisation, as this coverage does (F2).

---

## Found, not fixed

1. **`src/SharedKernel/StatsTid.SharedKernel/Events/BackdateWorklistRowCreated.cs:51`.** Already covered by TASK-15010 under R-D7: at `cfa87b44` the `TriggerKind` remark lists `CUSTOMARY_DAY_CHANGE` (and `HR_FACTS_CHANGE`). Two neighbouring remarks in the same file still omit the new kind:
   - `:53-60`, the `TriggerEventId` list, does not name `CustomaryDayChanged` for `CUSTOMARY_DAY_CHANGE`. It also does not name `EntitlementBalanceRevalued` for `SKEMA_SAVE`, a gap that predates this task.
   - `:62-83`, the `TriggerEffectiveFrom` list, has no item for `CUSTOMARY_DAY_CHANGE` (nor for `SKEMA_SAVE`).
   - These are remark-only and do not move G1. They are SharedKernel (`data-model`), so they are a cross-domain need.
2. **`src/SharedKernel/StatsTid.SharedKernel/Events/CustomaryDayChanged.cs:4-5`.** The summary says "One event per write … (create, withdraw, reinstate)". The void now emits it too. The `Action` remark at `:22` already lists VOIDED. Remark-only, SharedKernel. The first instance found this one (09:40:35Z).
3. **`src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs:35-38`.** "No pay machinery … these writes take no pay-inputs lock … land no row on HR's worklist, are not frozen into a month's proof."
   - **Not falsified by this change.** It describes the HR-facts writers, which TASK-15011 does not touch.
   - It becomes false with TASK-15012 (the lock and the worklist) and TASK-15013 (freezing), and is theirs to rewrite.
   - The first instance's stale-remark grep found it at 09:40:31Z.
4. **`frontend/src/pages/admin/opfoelgning/WorklistList.tsx:99-110`.** `triggerKindLabel` has no case for `CUSTOMARY_DAY_CHANGE`. The `default` arm shows the raw string, so HR would read "CUSTOMARY_DAY_CHANGE" on its worklist. This is a cross-domain need (`ux`), with a vitest beside the existing ones at `__tests__/WorklistList.test.tsx:189-216`.
5. **`frontend/src/components/config/CustomaryDaysEditor.tsx:45`.** It still offers `ON_REQUEST` ("Efter anmodning"), which the server now refuses with 400 `NOT_SUPPORTED`. This is TASK-15014's, already planned (AC-1.5, the editor's vitest).
6. **Generated:** `docs/api/openapi.json` and `frontend/src/lib/api-types.ts` (for example `:5903`, `paidMode`). Both are REGEN, never hand-edited.

---

## Shortcuts taken

**`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:2063`.** The in-code marker is the first instance's (09:42:46Z):

```
// shortcut(pending): a reached day counts for every covered employee without the customs precedence (P-12) or the employment window, so a change on a day another custom outranks it, or on a day the employee was not employed, still lists that day's paid month or settled year (an over-list HR dismisses, never a missed one); upgrade when the stage-1 customs reader (TASK-15013) can say which custom wins a day and a re-deriving customs writer (TASK-15051) needs only the employees whose day actually changes
```

- **The limit:** the worklist over-lists. It never under-lists.
- **The trigger:** TASK-15013's reader and TASK-15051's re-deriving writer.
- **Severity estimate: Low.** The cost is an HR dismissal, never a missed recalculation.

The brief's likely shortcut "`QUAL-BF-009` narrowed, not closed: never before the open row" concerns the HR-facts writer (TASK-15012) and does not arise here.

---

## Gate results

From the first instance's transcript, 09:38-09:45Z. The second instance ran nothing.

**Build** (`dotnet build StatsTid.sln -m:2`):
- **0 errors, 146 warnings**, equal to the baseline (09:40:00Z).
- The final `--no-incremental` rebuild of the committed tree gave the same: 0 errors, 146 warnings (09:43:29-09:44:53Z).
- An intermediate incremental build (09:43:21Z), after a comment-only edit, reported 0 warnings. Only one project recompiled, so that count is not comparable.

**Tests:**
- **Unit:** Passed **1991 / 1991** (baseline at `f717007d`: 1991).
- **DemoSeed:** Passed **180 / 180**.
- **Regression `Category!=Docker`:** **185 / 186**, one red. It was re-run after the final rebuild with the same result (09:45:19Z).

**The expected-red list.** Exactly one:
- `StatsTid.Tests.Regression.Concurrency.PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition` (non-Docker), at `PayInputsLockCensusTests.cs:1075`, with the message:
  > the call sites and the disposition table differ. Without a disposition: [src/Backend/StatsTid.Backend.Api/Endpoints/CustomaryDayEndpoints.cs Exclusive x4 (table: 0)]. In the table but not found: [].
- It turns green when TASK-15011-T adds the row above and moves 14 to 18.
- No other red.

**GOLDEN-CHECK** (`git diff --stat f717007d -- tests/StatsTid.Tests.Unit/Serialization/Goldens tests/StatsTid.Tests.Regression/PayPin/Golden tests/StatsTid.Tests.DemoSeed/Golden docker/postgres/99-demo-seed.sql tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs`) printed nothing. G1 and G4 did not move.

**Censuses:** as under "The census", all classified. No unclassified hit.

**Cleanup:** `dotnet build-server shutdown` was run after the last build.

---

## Second-instance findings

None of these is a defect against the brief or an invariant. No missing `status = 'ACTIVE'` filter in a read that decides what is in force was found, nor a lock taken after another lock, a worklist row written outside the transaction, or an `ON_REQUEST` path left open. Each is a point the review or a later task should look at.

- **F1. A custom whose start has passed but whose day is still ahead cannot be voided** (Low, product note). `CustomaryDayEndpoints.cs:435-439`.
  - "Not started" means `valid_from > today`, as the brief defines it (item 4). Example: a single-date custom with `valid_from` 1 January 2026 and date 24 December 2026, viewed on 2 December 2026. It answers 409 "Customary day has already started", although its one day is still ahead. The administrator must withdraw it instead.
  - Correct by the spec. TASK-15014's wording should not suggest the day itself has passed.
- **F2. A custom recorded on a MAO covers no one in the worklist** (Low to Medium, cross-task consistency, not verified). `HrBackdateWorklistRepository.cs:2129-2130`, `:1173-1181`.
  - Coverage matches `user_organisations.org_id` exactly. Since ADR-035 (S92) the hierarchy is MAO over ORGANISATION, and employees belong to ORGANISATION rows (`init.sql:1128-1135`). So a custom stored on a MAO's org id (a GlobalAdmin can create one) lists nobody.
  - If TASK-15013's reader applies a MAO's customs to its organisations' employees, this hand-off under-lists, which means a missed paid month.
  - TASK-15013 should resolve customs by the same rule (the employee's exact organisation), or the coverage should follow the reader's rule. ADR-043 D9 says customs are "per institution".
- **F3. A Skema save and a customs write can append to the same employee's settled-year worklist row** (Low, not verified).
  - With no `employee-` lock in W1 (brief item 2), the two can run concurrently. That is a row-lock wait, not an inversion of Block C's orders.
  - A deadlock would need both to append to **two** settled-year rows of one employee in opposite orders. The customs writer appends in (type, year) order (`HrBackdateWorklistRepository.cs:1109`). The Skema save appends in its `settledReports` order (`SkemaEndpoints.cs:3562-3567`), which was not checked. PostgreSQL would abort one of the two (a 500).
  - The same exposure exists for the other worklist writers that take no `employee-` lock. TASK-15051's `employee-` lock removes it for customs.
- **F4. The hand-off holds the exclusive pay-inputs lock while it reads per employee** (Low, performance, not measured). `HrBackdateWorklistRepository.cs:2064-2098`.
  - Per covered employee it runs one exported-month query per reached day: for a recurring custom, one per year from the earliest exported week to the current month. Add the earliest-export, settlement, subject and reset-month reads.
  - Meanwhile every payroll export, correction and dated writer waits.
  - This is the same shape as the configuration hand-off, with more queries for a long-lived recurring custom. It is a candidate for the performance register if an organisation is large.
- **F5. The customs audit row's JSON gained `status`** (Info, for TASK-15011-T). `CustomaryDayRepository.cs:230-232` serializes the whole `CustomaryDayRow`, which now has `Status` (`:302`). A Docker fact comparing `previousData` or `newData` key by key sees a new `status` key: ACTIVE, or VOIDED in a void's `newData`. The existing `CustomaryDaysTests.CreateWithdrawReinstate_EachAudited` reads single properties, so it should be unaffected (not run).
- **F6. The reinstate's `NOT_SUPPORTED` names a field the reinstate body does not have** (Info, for TASK-15014). `CustomaryDayEndpoints.cs:333-334`. The error carries `field: "PaidMode"`; the reinstate request has only `ValidFrom`. The cause is the stored row's mode, so the editor should show it as a message on the row, not as a field highlight.
- **F7. One `EffectiveFrom` per write across all periods** (Info). `HrBackdateWorklistRepository.cs:2055-2058`, documented at `:86-89`. A recurring custom created from 2020 shows 24 December 2020 on a 2025 settled-year row. This follows ruling A7's configuration-write shape, and HR may find it surprising on a later year's row.

TASK-15054-REPORT

(The progress log written during the work is kept beside this file as TASK-15054-progress-log.md.)

**In plain words.** Since W2c, each month's payroll record stores what flex did that month, not only the balance: whether the institution's cap was hit and how many hours it removed, an exit (the person left the job or the flex scheme), how far below the minus cap they ended, and how many worked hours a daily cap left out. Until now the screens showed only the balance, so someone whose 12 hours were removed at the cap saw the balance drop with no reason. The balance summary and the leader's team overview now also serve that month's recorded outcome, as one new member, `flexOutcome`, beside `flexBalance` and `flexBalanceMonth`.
- **Who may see it is unchanged.** It travels on the two existing reads under their existing checks.
- **On the team overview it is withheld exactly as the balance is.** It is null unless the month is sent to the manager (OQ-5).
- **A leaver's exit date is never served** (ADR-040 D7, ruling W2d-14). The query itself blanks it, so no caller can serve it.
- **No lock, write or event.**
- **Status.** The build and the local suites are at baseline. One Docker-only contract test turns red by design (listed below). Commit `83b94355` on `s150-15054`; not merged, not pushed.

## First action
- Worktree `C:/Users/b200895/source/repos/StatsTid/.claude/worktrees/w2d-15054`, branch `s150-15054`.
- `git log --oneline -3` at start: `50565d6c` (HEAD), `99563f8d`, `bc450a65`. `git status --short`: clean.
- Local master was `50565d6c`. `git merge --ff-only master` printed "Already up to date" (exit 0). HEAD was `50565d6c` before and after.

## What changed (line ranges at HEAD `83b94355`)
- **`src/Infrastructure/StatsTid.Infrastructure/FlexLedgerReadRepository.cs`**
  - `RecordedFlexClosing` (8-79) gains eight positional members: `CapState`, `CapRemovedHours`, `ExitKind`, `ExitDate`, `ExitForfeitedHours`, `ExitDeficitHours`, `MinusCapBreachHours`, `DailyCapExcessHours`. Each column's meaning is restated in the parameter docs (contract 1, ADR-034 D4: this file does not reference payroll's code).
  - The class remark (84, 121-131, 145-146): one query still serves every shape, and the outcome is always the balance's own month's. It also describes the outcome columns, the CHECK's shapes, the last exit with the sums over every exit, why the stretches are not read, and that a `LEAVER` date never leaves the database.
  - The query (153-166) reads the eight columns, with `CASE WHEN flex_exit_kind = 'LEAVER' THEN NULL ELSE flex_exit_date END` (W2d-14).
  - The mapping (212-227): the cap state, the removed hours and the daily excess are read non-null (the CHECK guarantees them); the exit columns and the breach are read nullable.
- **`src/Backend/StatsTid.Backend.Api/Contracts/BalanceResponses.cs`**
  - New `FlexOutcomeInfo` (74-124), one record for both sites (PAT-012), with `[AllowedValues]` from the CHECK.
  - `BalanceSummaryResponse`: its summary (126, 137-142) and a trailing optional member `FlexOutcomeInfo? FlexOutcome = null` (158-160, R-D69).
- **`src/Backend/StatsTid.Backend.Api/Contracts/ApprovalResponses.cs`**
  - `TeamOverviewEmployeeRow`: the summary (115-116, 127-129) and a trailing optional `FlexOutcomeInfo? FlexOutcome = null` (204-211).
  - Comment only: the `NormExpected` inline note (154-159), restated to the per-day norm (see Declared deviations 5).
- **`src/Backend/StatsTid.Backend.Api/Endpoints/BalanceEndpoints.cs`**
  - The summary's flex block (222-225, 230): `flexOutcome`.
  - The response (477-478).
  - New `internal static FlexOutcomeInfo FlexOutcomeOf(RecordedFlexClosing)` (1478-1494), the one mapping.
- **`src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs`**
  - The team overview: the (2f) remark (1289-1294), the state remark (1464-1465), the row-count remark (1512-1513), and `FlexOutcome: submittedToManager && recordedFlex is not null ? BalanceEndpoints.FlexOutcomeOf(recordedFlex) : null` (1540-1545).
  - The carried `(2h1)` remark (1363-1371) and its log text (1383), per R-D69. The placeholders `{Year}`, `{Month}` and `{RosterCount}` are unchanged.
  - The send check and the send adapters are untouched.
- Diff totals: 5 files, +207 / −29. Nothing under `tests`, `frontend`, `docs`, `docker` or `tools`.

## The served figures
One new member per response, `flexOutcome` (`FlexOutcomeInfo`):
- on `GET /api/balance/{employeeId}/summary` it sits at the root;
- on `GET /api/approval/team-overview` it sits on each `employees[]` row.

Inside it, eight members. The column is the record's (`payroll_export_records`, the newest row with `opening_balance IS NOT NULL`, the month `flexBalanceMonth` names):

| Member (wire) | Column | Type | Null means |
|---|---|---|---|
| `capState` | `flex_cap_state` | enum `NO_CAP_CONFIGURED`, `WITHIN_CAP`, `FORFEITED`, `PAID_1_1`, `OFF_SCHEME`; non-null | never null inside (the CHECK) |
| `capRemovedHours` | `flex_cap_removed_hours` | number; non-null | never null; 0 = nothing removed, > 0 for `FORFEITED` and `PAID_1_1` |
| `exitKind` | `flex_exit_kind` | enum `LEAVER`, `LEFT_SCHEME`; nullable | the month had no exit (names the month's LAST exit) |
| `exitDate` | `flex_exit_date` | `yyyy-MM-dd`; nullable | no exit, **or the exit is `LEAVER`** (W2d-14: for every caller) |
| `exitForfeitedHours` | `flex_exit_forfeited_hours` | number; nullable | no exit (the sum over every exit of the month) |
| `exitDeficitHours` | `flex_exit_deficit_hours` | number; nullable | no exit (the sum over every exit, hours owed, never deducted) |
| `minusCapBreachHours` | `flex_minus_cap_breach_hours` | number; nullable | no month-end test ran (the month ended in an exit, or no day on the scheme) or no minus cap; **0 is a different answer** (the test ran, within the cap) |
| `dailyCapExcessHours` | `flex_daily_cap_excess_hours` | number; non-null | never null; 0 = nothing left out |

**The parent member's null and its withheld state:**
- **Balance summary:** `flexOutcome` is null exactly when `flexBalance` is (no ledger record, "ingen afregnet måned"). Nothing is withheld inside a 200: a leader reading an unsent month gets 403 before any figure is built.
- **Team overview:** `flexOutcome` is set exactly when `flexBalanceState` is `recorded`.
  - It is null when the state is `withheld` (the month is not submitted to the manager: DRAFT, REJECTED or no period) and when it is `none` (submitted, nothing recorded).
  - It is computed from the same two inputs as `flexBalance` and `flexBalanceState`: `submittedToManager` and `recordedFlex`.

**The generated schema** was checked by running `--openapi` into the scratchpad, never into `docs/`:
- `FlexOutcomeInfo` lists all 8 members as required, carries both enums, and marks `capState`, `capRemovedHours` and `dailyCapExcessHours` non-nullable.
- `flexOutcome` is required on both parents, as the S117 nullable-complex wrapper (`allOf [$ref]`, `nullable: true`).
- No `default` is emitted.
- The diff against the committed spec is +82 lines, additions only.

## Each endpoint that serves a new field, and its existing scope check (R11)
None of these checks changed. Every one runs before the flex read.

**1. `GET /api/balance/{employeeId}/summary`** (`BalanceEndpoints.cs:38-480`; the flex read at `:226`; the new member at `:230`, `:478`)
- `.RequireAuthorization("EmployeeOrAbove")` (`:479`): GlobalAdmin, LocalAdmin, LocalHR, LocalLeader or Employee (`AuthorizationPolicies.cs:36-39`).
- The Employee role reading another person gets 403 "Employee can only access own data" (`:67-69`).
- Any other role must pass `scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId)`, else 403 with the validator's reason (`:71-76`). This is the active-only overload: a subject switched off, or past the leaver grace by date, answers "Target employee not found" (`OrgScopeValidator.cs`).
- (Validation, not scope: 400 for an invalid year or month, `:79-80`.)
- The subject is read active-only (`UserRepository.GetByIdAsync`, `is_active = TRUE`), else 404 (`:83-85`).
- **The leader month gate** (`:104-109`): `ApprovalReadTier.IsLeaderTierReadAsync` is false for self and for HR-or-above covering scope at the LocalHR floor. Every other reader gets 403 through `ApprovalReadTier.MonthNotSubmittedForbidden()` unless the requested month's period is submitted to the manager. No period row also answers 403 (fail-closed).
- **Precision for the reviewer.** The gate judges the *requested* month. `flexOutcome`, like `flexBalance` since S146, describes the latest *recorded* month, which payroll exported after it was APPROVED and which cannot be reopened afterwards (ADR-034 D5). So the new member has exactly the posture `flexBalance` already has (S146 C5, OQ-5, RES-002).

**2. `GET /api/approval/team-overview`** (`ApprovalEndpoints.cs:1120-1550`; the flex read at `:1295-1296`; the new member at `:1543-1545`)
- `.RequireAuthorization("LeaderOrAbove")` (`:1549`): GlobalAdmin, LocalAdmin, LocalHR or LocalLeader, with org scope. **An Employee-role caller gets 403 from the policy.**
- (Validation: 400 for the year or month, `:1137-1140`.)
- No actor identity: 403 "No actor identity" (`:1143-1144`).
- **The roster is the scope** (`:1150`): `approvalRepo.GetTeamOverviewRosterAsync(actor.ActorId, year, month)` returns the actor's designated-act-authority set (ADR-027 D13), not org scope.
  - An employee outside it has **no row at all**, even when the leader has org scope over them. The flex read takes only the roster's ids (`:1296`).
  - A leader with no reports gets `{ "employees": [] }` (`:1151-1154`).
  - There is no per-employee 403.
- **Per-row withholding (OQ-5):** `submittedToManager = ApprovalVisibility.IsSubmittedToManager(status)` (`:1454`). `FlexOutcome` is set only when that is true and a ledger record exists (`:1543`), the same gate as `FlexBalance` and `FlexBalanceMonth` (`:1531-1532`) and the same two inputs as `flexBalanceState` (`:1467-1470`).
- In W2d-12's reworded terms: a 403 where the endpoint answers one (the role policy, for an Employee caller), and no row where scope is a roster filter.

**3. The HR-facts editor's pre-save balance** is endpoint 1, under W2d-11 (no new route). For an HR caller:
- `EmployeeOrAbove` admits LocalHR.
- The scope check is `ValidateEmployeeAccessAsync`, active-only. A departed subject past the grace is refused 403 "Target employee not found", the same family as QUAL-291 and OQ-W2d-1, both left open.
- HR-or-above covering scope is exempt from the leader month gate.
- The subject is read active-only (404).
- So HR in scope reads any month with 200.

## The pre-save balance as built
Ruling **W2d-11**: nothing built here. TASK-15053 reads `flexBalance` and `flexBalanceMonth` from `GET /api/balance/{employeeId}/summary` for the current Copenhagen month. That is the same one query, the latest recorded closing, under the checks in R11 item 3. The summary now also carries `flexOutcome`, which the editor does not need. No HR-facts file was touched.

## The censuses (true counts, base `50565d6c` → HEAD)
**C1** `git grep -n -E "FlexLedgerReadRepository|RecordedFlexClosing|GetLatestClosingsAsync|GetLatestClosingAsync" -- src tests`: **16 → 19**. 0 hits in `tests`.
- (a) authorized, edited:
  - `FlexLedgerReadRepository.cs`, 9 at HEAD (56, 122, 151, 171, 180, 185, 196, 202, 214);
  - `BalanceEndpoints.cs:226` (the summary's read) and `:1480`, `:1485` (the new helper);
  - `ApprovalEndpoints.cs:1295-1296` (the team overview's read).
- (b) expected and unchanged:
  - `BalanceEndpoints.cs:57`, `:695`: DI parameters;
  - `BalanceEndpoints.cs:1301`: the year overview's read; it maps only `ClosingBalance` and `MonthLabel` (`:1409-1410`), so the new members do not reach its tile (contract 9);
  - `Program.cs:171`: the singleton registration;
  - `PostgresEventStore.cs:125`: a history comment.
- (c) none.

**C2** `git grep -n -E "BalanceSummaryResponse|TeamOverviewEmployeeRow|TeamOverviewFlexBalanceState" -- src tests frontend/src`: **33 → 35**.
- (a) authorized:
  - `ApprovalResponses.cs` 9 (94, 99, 131, 181, 189, 191-193, 217);
  - `BalanceResponses.cs` 5 (43, 58, 77, 78, 143; the two new ones are the `FlexOutcomeInfo` doc cross-references);
  - `ApprovalEndpoints.cs` 7 (1154, 1395, 1438, 1468, 1470, 1471, 1514);
  - `BalanceEndpoints.cs` 2 (455, 480).
  - The construction sites are `ApprovalEndpoints.cs:1154` (an empty array), `:1514` (the row) and `BalanceEndpoints.cs:455`. All compile; the new member is optional.
- (b) unchanged:
  - `SkemaResponses.cs:25` (an S120 history comment, "TeamOverviewEmployeeRow 18"; see Found, not fixed);
  - `tests/.../S120BalanceSpecRuntimeTests.cs:56` (a doc line; its key list goes red, see below);
  - frontend `BalanceSummary.test.tsx:19`, `useBalanceSummary.ts:32`, `useTeamOverview.ts:12`, `:31`, `SkemaPage.test.tsx:175`, `TeamOversigt.test.tsx:22`. These are TASK-15053's, consuming the generated type after `gen:api`.
- (c) generated: `frontend/src/lib/api-types.ts:3960`, `:5902`, `:7084`, `:7119`. They are regenerated by TASK-15053's `npm run gen:api` after the REGEN, never edited.
- No test constructs either record.

**C3** `git grep -n -E "flex_cap_state|flex_exit_kind|flex_minus_cap_breach_hours|flex_daily_cap_excess_hours" -- src`: **16 → 24**.
- (a) mine:
  - `FlexLedgerReadRepository.cs` 7 (29, 37, 50, 54: the restated meanings; 159, 160, 162: the query);
  - `BalanceResponses.cs:116` (the `[AllowedValues]` authority).
- (b) unchanged, payroll's writers and readers:
  - `FlexLedgerOpening.cs:568`;
  - `PayrollExportRecordRepository.cs` ×9 (140, 245, 247, 251, 252, 354, 357, 361, 362);
  - `PayrollExportService.cs` ×6 (731-733, 770-772).
- The meanings are restated once, in `FlexLedgerReadRepository.cs`, with the contract record's docs on the wire side.

## The failing tests, for TASK-15054-T
1. **`tests/StatsTid.Tests.Regression/Contracts/S120BalanceSpecRuntimeTests.cs`, `Summary_Get200_Composite_OvertimeBalanceBothBranches_SettlementNullBranch`** (Docker, so argued, not run).
   - `SummaryKeys` (`:57-62`, "EXACT 15") is asserted by `AssertExactKeySet` at `:144`. The runtime root now has 16 keys: `flexOutcome`, which is null here because the fixture has no ledger record.
   - Cause: the new member, by design. A re-pin from the spec.
2. Not red, and why:
   - The spec-runtime matcher walks only the schema's declared properties (`SpecRuntimeMatcher.cs:323-330`), so `S116ApprovalSpecRuntimeTests` and the other matcher facts stay green before the REGEN. After the REGEN, `flexOutcome` is required and always present, null or an object.
   - `TeamOverviewAggregateTests`, `RejectedMonthVisibilityTests` and `FlexBalanceReadTests` assert members by name, not by key count.
   - No test scans these two bodies for a date that `exitDate` could now carry (a `LEAVER` date is null).
3. **CI's `tools/check_openapi_sync.py`** will report drift until the Orchestrator's REGEN: exactly the +82 lines described above. Not a test.
4. **For TASK-15053 (frontend, after `gen:api`):** typed mocks lacking the new required member will fail `tsc`.
   - `components/__tests__/BalanceSummary.test.tsx:24` (`summaryData: BalanceSummaryData`);
   - `pages/__tests__/SkemaPage.test.tsx` (the `BalanceSummaryData` mocks);
   - `pages/approval/__tests__/TeamOversigt.test.tsx:128` and `TeamRowDetail.test.tsx` (`TeamOverviewRow`).
   - These are TASK-15053's files.

## Measured
- **Statements per request:** +0 on either endpoint. The one existing query reads 8 more columns. The team overview is still one set-based statement over the roster, on its own connection.
- **Locks:** none taken. The static census by its own rule is 21 `AcquireExclusiveAsync` and 3 `AcquireSharedAsync`. `PayInputsLockCallSiteCensusTests` run alone: 1/1 passed. My diff adds 0 lock lines.
- **Payload:** +1 member per response or row (null, or an 8-member object).
- **Local SQL evidence**, on a throwaway PostgreSQL 16 cluster on port 55653, stopped and deleted afterwards:
  - `init.sql` applied (exit 0);
  - five ledger rows and one raw row seeded through the real CHECK (exit 0);
  - the repository's exact query text, extracted from the constant, then returned:
    - t1, 2026-04: `FORFEITED`, 12.00 removed, breach 0, excess 0.75 (the newer raw 2026-05 row is ignored);
    - t2: `LEAVER`, **date NULL**, forfeited 5.5;
    - t3: `LEFT_SCHEME`, 2026-02-09 served, deficit 3, breach NULL;
    - t4: no row;
    - t5: `NO_CAP_CONFIGURED`, 0 removed, breach NULL, excess 1.25.

## Brief contradictions
- **Contract 4's R11 list** names the policy and the roster as the team overview's checks. The code also answers **403 "No actor identity"** when the actor has no id (`ApprovalEndpoints.cs:1143-1144`). It is listed in the R11 section; it does not change the meaning.
- **R-D69** says the brief's line citations have moved. I reconciled every citation in the two endpoint files with master. They moved by 1-5 lines (for example, the summary's flex block is `:206-225`, not `:203-222`; the row is `:1505-1533` at base, not `:1500-1528`). None changed meaning, so none is listed further.
- I checked these claims and found them true:
  - `FlexLedgerReadRepository.cs`'s cited lines match exactly;
  - the `(2h1)` text at `:1360-1366` and `:1376-1378` (base) was as R-D69 quotes;
  - no test asserts the warning's text;
  - the failed fraction read now reaches only days no record covers (`DailyNormCalculator.cs`, `ComputeMonthNormAsync`: `dayRecord?.PartTimeFraction ?? standInFraction`).

## Declared deviations
1. **The shape: one nested member, not eight flat ones.**
   - What: `flexOutcome` (`FlexOutcomeInfo`) on both responses.
   - Why:
     - one withholding gate on the team overview instead of eight, so no member can slip past OQ-5;
     - truthful nullability inside: three members are guaranteed by the CHECK, which flat members could not express, since they would all be null when nothing is recorded;
     - one record for both sites (PAT-012's sibling rule);
     - one member for TASK-15053's mocks instead of eight.
   - The brief leaves the member names to this report. "Beside `flexBalance`" is read as a sibling member. For the Orchestrator to rule.
2. **Position.** As R-D69 suggests, the member is a trailing optional positional parameter (`= null`), so on the wire `flexOutcome` comes last (after `overtimeBalance` and `payrollExportedAt`). The schema still lists it as required, with no `default` (verified).
3. **W2d-14 applied inside the one query** (`CASE … 'LEAVER' THEN NULL`), not at the two endpoints. So no caller of the read, the year overview included, can get a leaver's date.
4. **`BalanceEndpoints.FlexOutcomeOf`**, a new `internal static` helper outside the summary handler's body. The grant for this file says "the summary's flex block and response". It is the one mapping, and the team overview calls it. Precedent: `SkemaEndpoints` calls `ApprovalEndpoints.EmployedMonthBoundAsync`.
5. **Comment-only edits beyond contract 6's list**, each in an authorized file, on a record or block this change edits:
   - `ApprovalResponses.cs:154-159`: the `NormExpected` note said "part-time fraction at month end ÷ 5", false since TASK-15050 (W2d-3);
   - the row's field count (`:115-116`; `ApprovalEndpoints.cs:1512-1513`);
   - the (2f) remark;
   - "the three members agree" became four (`:1464-1465`).
6. **The rulings as built:**
   - **W2d-9:** the norm-remark duty is struck; only the carried `(2h1)` remark and its log line are done, per R-D69 (the one non-comment line granted).
   - **W2d-11:** nothing built; the summary and its checks are named above.
   - **W2d-14:** the exit date is null for `LEAVER`, for every caller; the kind and both sums are served for both kinds.
   - **W2d-18 and contract 2:** the last exit's kind and date, and the two sums.
   - **W2d-12:** the R11 section uses the reworded terms.

## Not built / not checked
- **No test file** (TASK-15054-T). Nothing Docker-gated was run; the red above is argued from the code.
- **No HTTP run of the two endpoints** (no in-process harness was built). The wire shape is checked from the generated schema, and the SQL on the local cluster. `exitDate` serialising as `yyyy-MM-dd` (the minimal-API `DateOnly` default) was not observed on the wire.
- **The dated list of every exit** (contract 2): it stays on the two export events (NR-1); this screen read does not reach the event stream.
- **The year overview's tile** is left alone (contract 9). The new members do not reach it: `BalanceEndpoints.cs:1408-1410` builds the tile from `ClosingBalance` and `MonthLabel` only.
- **No HR surface for a departed person and no scope-rule change** (OQ-W2d-1, QUAL-291, both open).
- **The REGEN and `gen:api`** were not run. That is the Orchestrator's, then TASK-15053's.
- **`EXCEPTION`** is not admitted, because the CHECK does not list it. When the local-exception work adds it to the CHECK, `FlexOutcomeInfo.CapState`'s `[AllowedValues]` must gain it in the same change.

## Found, not fixed
- `src/Backend/StatsTid.Backend.Api/Contracts/BalanceResponses.cs:5-11` (header): "BYTE-IDENTICAL wire JSON except the ONE owner-ruled delta" is S120 history phrased in the present tense. It has been stale since S146 added `flexBalanceMonth`, and now `flexOutcome`. Low.
- `src/Backend/StatsTid.Backend.Api/Contracts/SkemaResponses.cs:25`: the S120 sibling-check note says "TeamOverviewEmployeeRow 18"; it is 21 now. A history comment outside my files. Low.

## Shortcuts taken
- None.

## Gate results
| Step | Result |
|---|---|
| 1. `dotnet build StatsTid.sln -m:2 --no-incremental` | exit 0: **0 errors, 145 warnings** (CA2100 114, xUnit 29, CS0618 1, CS0108 1), baseline 145, **none new**, none from my files. No NU1903 flag. |
| 2. Unit / DemoSeed / Regression `Category!=Docker` | exit 0 each: **2533 / 2533**, **203 / 203**, **220 / 220**. Lock census **21 / 3** (the static census fact passes). |
| 3. GOLDEN-CHECK `git diff --stat 50565d6c HEAD -- <the golden paths>` | prints nothing (exit 0) |
| 4. `git diff --stat 50565d6c HEAD -- tests frontend docs docker tools` | prints nothing (exit 0) |
| 5. Censuses | classified above |
| Extra | `tools/check_docs.py` (pgAdmin's Python): exit 0, "All hard checks passed", 40 shortcuts all registered. `tools/check_endpoint_contracts.py`: exit 0, advisory lines only. |

Every exit status was read from the unpiped command. All builds and tests ran through the shared lock, one at a time, in the foreground, with `-m:2`.

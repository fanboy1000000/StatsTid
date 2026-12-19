*Saved verbatim by the Orchestrator on 2026-12-03, from the `payroll-integration` agent's final message.*

TASK-15043-REPORT

## In plain words (for the PM)

Payroll now gives the rule engine (the separate service that does the pay arithmetic) three things it had frozen into each month's record but never sent. It also writes down everything the engine decides about flex. The three inputs are:
- the institution's customary days, such as a paid 24 December;
- whether the person was on the flex scheme over each stretch of days;
- whether they are on the scheme on the day after the month. This value decides whether someone who leaves the scheme on the last day settles their flex this month.

Before this, payroll credited no customary day and treated everyone as on the scheme.

Payroll now stores the engine's flex answer on the month's record and on both export events:
- the cap outcome;
- the hours removed above the cap;
- every exit from the scheme, with its date, kind and balance;
- the hours forfeited, and the deficit, at those exits;
- the minus-cap breach (how far the balance sat below the minus cap at month end);
- the hours above the daily credit cap.

It also stores the month's flex membership as readable text, for example `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON`. One new helper makes that text, from the frozen membership history only and never from employment dates, so correcting a hire date can never change it.

Most of the evidence is not final yet. Every Docker behaviour is CI-pending (it runs only in CI) and belongs to TASK-15043-T. That includes the window ruling 3 says my merge closes: the stub rule engines most Docker payroll tests use still return no cap state, so those tracked exports are still refused, now by my guard rather than the database CHECK. They pass only once TASK-15043-T updates the stubs. The two database writers themselves are proven against the real CHECK on a local PostgreSQL 16 cluster (14 of 14 cases). One local unit test is red, for a reason explained under "Gate results".

## First action
- The worktree HEAD was `5b557e1e`. `git merge --ff-only master` moved it to `b9d94383`, which equals local master and contains `f992b2be`.
- My commit is `a32d81a4` on branch `worktree-agent-a911dbec9683fa49b`. It is not merged or pushed.

## What changed (lines at `a32d81a4`)
| File | Change |
|---|---|
| `src/Integrations/StatsTid.Integrations.Payroll/Services/FlexMembershipStretches.cs` (new, 1–87) | The pure builder, `Cut` at `:54` |
| `…/Payroll/Services/PeriodCalculationService.cs` | Requests: `:5470-5520`, `:5531-5620`. Vocabulary and check: `:1468-1520`, called at `:1698-1705`. Segment lane: `:1798-1808`, `:5211-5235`, `PieceIndexCovering` `:5024-5036`. Outcome and stretches: `:1920-1949`. Result members: `:2021-2033`. `FlexLedgerWriteFor`: `:1186-1229`. Remarks: `:108-111`, `:145-147`, `:1284-1286`, `:1337-1338`, `:1594-1601`, `:1722-1730`, `:3672-3676`, `:4807-4812` |
| `…/Payroll/Services/PayrollExportRecordRepository.cs` | Header remark `:24-37`. `UpdateCorrectedRecordAsync` `:203-258` (new parameter `RecordedFlexOutcome outcome`). `AddFlexOutcomeParameters` `:260-283`. New public `RecordedFlexOutcome` `:327-397` |
| `…/Payroll/Services/PayrollExportService.cs` | ExportAsync docstring `:163-167`. Balances with the outcome `:368-387`. Event members `:416-427`. INSERT `:711-743`. `RecordedBalances` `:845`. `FlexLedgerWrite.FlexOutcome` `:1058-1071`, plus remarks |
| `…/Payroll/Services/RetroactiveCorrectionService.cs` | `recordedOutcome` `:322-333`. Event members `:522-534`. UPDATE call `:552-565`. Remarks `:147-150`, `:858-860` |
| `src/Infrastructure/…/AuditMappers/PayrollExportGeneratedAuditMapper.cs`, `RetroactiveCorrectionRequestedAuditMapper.cs` | The ten keys appended last (R-D52 Q4) |
| `src/SharedKernel/…/Segmentation/PlanInputs.cs` | `:201-202` and `:269-271`, comment lines only (R-D52 Q10) |

## The requests as built (R-D43)
**`POST /api/rules/evaluate-timeline`**, built at `PeriodCalculationService.cs:5602-5620`:

| Member (JSON) | Source | What a replay sends |
|---|---|---|
| `pieces[i].onFlexScheme` | `FrozenPiece.OnFlexScheme`. Forward: resolved from HR facts on the piece's first day (`:1388`, context pieces `:4410`) | `frozen.Pieces[i]` |
| `onFlexSchemeDayAfter` | `pieces[^1].OnFlexSchemeDayAfter`, sent unchanged, a leaver's too (R-D53 ruling 5) | the frozen value |
| `customaryDays` | one flat list: every piece's `EvaluationInputs.CustomaryDays[i]` joined in piece order, null lists skipped | `ConfigRuns[i].CustomaryDays` |

- Each custom is sent as `{date, kind, part, partFromTime?, partHours?, paidMode?}`.
- Membership and the day-after value both come from the frozen pieces, so they travel together.
- A manifest frozen before wave 1 sends `onFlexScheme` and `onFlexSchemeDayAfter` as null (read as on, and as no exit at month end) and `customaryDays` as `[]`.
- The membership timeline is not sent. TASK-15031 added no timeline member to the request; the timeline is the builder's input.

**`POST /api/rules/evaluate-absence`** (`:5499-5507`): `customaryDays` is the frozen list of the segment's own piece, `inputs.CustomaryDays[PieceIndexCovering(pieces, segment.StartDate)]`. It is null when the frozen list is null.

## The vocabulary check (R-5a-127)
- **Where it lives:** `PeriodCalculationService.cs:1471-1476`. Its sources are the `customary_days` CHECKs in `init.sql` (kind, part and paid-mode vocabularies, plus `customary_days_paid_mode_check`, `_part_from_time_check` and `_part_hours_check`). The customs writer, `CustomaryDayEndpoints.cs:52-54`, enforces the same.
- **When it runs:** in `EvaluateAsync`, after the existing invariant checks and before any engine call, on forward calculations and replays alike.
- **The refusal:** `InvalidOperationException` with the text `PeriodCalculationService evaluation invariant violated: frozen customary day {j} of piece {i} <defect>. ManifestId=<id>.` It names indexes only, never a date. The defects are:
  - `is missing`
  - `has an unknown kind`
  - `has an unknown part`
  - `does not carry a paid mode exactly when it is a paid day off`
  - `has an unknown paid mode`
  - `does not carry a clock time exactly when its part is FROM_TIME`
  - `does not carry hours exactly when its part is HOURS`
  - `falls on a date another frozen customary day already holds`

## The builder
`public static string FlexMembershipStretches.Cut(IReadOnlyList<FrozenMembershipRow> timeline, DateOnly timelineEnd, DateOnly from, DateOnly to)`

- **Inputs:** the frozen timeline and its last day, `timelineEnd`, which the rows do not carry.
- **It only cuts:** it clamps the first and last runs and never merges, splits or re-resolves a run.
- **Format:** written exactly to `init.sql`'s documented format, with culture-invariant `yyyy-MM-dd` dates.
- **M's window**, used at `:1941-1948`: `[MonthStart(PeriodStart), PeriodEnd+1]`, with `timelineEnd = PeriodEnd+1`.
- **Refusals** (each an `ArgumentException`):
  - a window outside the timeline: "The stretches window {from}..{to} lies outside the membership timeline {first}..{end}; only a window inside the timeline can be cut.";
  - an inverted window;
  - an empty timeline.
- **Worked examples** (verified in a scratch run, 12 of 12, every output matching the CHECK's regex, also under th-TH culture):
  1. June wholly on: `2026-06-01..2026-07-01 ON`. This equals `FlexLedgerSeed.DefaultStretches`, which R-D57 asks TASK-15043-T to assert.
  2. Off from the 10th, on from the 20th (February): `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON`.
  3. Off from 1 March:
     - March's record: `2026-03-01..2026-04-01 OFF`;
     - February's record: `2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF`.

## The recording
Each value comes from the engine's flex answer (`FlexEvaluationResponse`) onto the result, then to the record column and onto both events under the same member name:

| Result member | Column |
|---|---|
| `CapState` | `flex_cap_state` |
| `CapRemovedHours` | `flex_cap_removed_hours` |
| `Exits` (null when empty) | none; events only, as `{date, kind, balance}` |
| `LastExitKind` | `flex_exit_kind` |
| `LastExitDate` | `flex_exit_date` |
| `ExitForfeitedHours` | `flex_exit_forfeited_hours` |
| `ExitDeficitHours` | `flex_exit_deficit_hours` |
| `MinusCapBreachHours` | `flex_minus_cap_breach_hours` |
| `DailyCapExcessHours` | `flex_daily_cap_excess_hours` |
| `FlexMembershipStretches` (the builder's text) | `flex_membership_stretches` |

- **The closing** is `Flex.NewBalance`, recorded as before.
- **How the values travel:** the result goes through `RecordedFlexOutcome.From`. On export: `FlexLedgerWrite.FlexOutcome`, then `RecordedBalances.Outcome`, then the INSERT and `PayrollExportGenerated`. On correction: `RecordedFlexOutcome.From(newResult)`, then `UpdateCorrectedRecordAsync` and `RetroactiveCorrectionRequested`.
- **All ten members are null** under `UNTRACKED`, with no EMPLOYED day, on a refused calculation, and on a correction without flex (R-D53 ruling 2, where `OpeningFlexBalanceUsed` is null).
- **Removed hours and daily excess** cannot be null in `RecordedFlexOutcome`. Their values are the engine's, which are 0 whenever it sets a state (R-D57).
- **Ruling 3:** the export INSERT and the corrected-record UPDATE each write all nine columns in the same statement as the balances, through one parameter binding (`AddFlexOutcomeParameters`). The local cluster proves both (see "Measured").
- **A wholly off-scheme month:** the engine answers `OFF_SCHEME`, with 0 removed, 0 excess and no exit. Payroll records it as a ledger record by the usual link (the provenance from `FlexLedgerOpening` as today), never as a raw record.
- **The leaver (R-D50: cutoff kept):** payroll derives and freezes the cutoff as before (`SettlementCutoffFrom`, its remark rewritten). The engine evaluates no day after it and ends the stretch in `LEAVER`, closing 0. The day-after value goes unchanged; the engine's precedence puts `LEAVER` first.
- **The 1:1 payout lines:** each `FLEX_PAYOUT` line is filed under the segment holding its date, so several lines are kept. The `UNTRACKED` drop is unchanged.

## The identity
It holds by construction, with no guard. Every figure is copied from the engine, and the opening on the record is the one payroll sent.
- The identity is the engine's arithmetic (ADR-002), pinned by `FlexStretchIdentityTests` and mutation M-23.
- A payroll re-check would copy rule arithmetic across the payroll boundary.
- The record does not store the delta, so it could not re-check the identity on its own anyway.

## The 400 (R-D53 ruling 6)
Unchanged. A `FROM_TIME` custom on a weekday with no office-hours window makes either call fail. The month is then refused under R-6:
- the fixed `ErrorMessage` "Rule engine evaluation failed; no payroll figure is produced for this period";
- the host answers 422;
- no manifest, no record.

The engine's sentence appears only in the timeline log, and no reason is added to the response.

## Censuses (base `b9d94383` → `a32d81a4`)
**Contract 7's remark census: 29 hits → 18.**
- **(a) Mine, edited (11):**
  - `PayrollExportService.cs:1030`;
  - `PeriodCalculationService.cs` `:142`, `:1185`, `:1328`, `:1533`, `:1845`, `:1920`, `:5419`;
  - `RetroactiveCorrectionService.cs:832`;
  - `PlanInputs.cs:201`, `:269`.
- **(b) Still true (14):** the `UNTRACKED`-drops-`FLEX_PAYOUT` rule and constant (`Program.cs:624`; `FlexLedgerOpening.cs:57`, `:127`, `:136`, `:341`; `PeriodCalculationService.cs:1598`, `:1910`, `:3552`; `RetroactiveCorrectionService.cs:152`, `:338`, `:435`, `:444`), `:662` (a 1:1 payout pays hours above the cap), and `PayrollExportService.cs:198` (a list of line types).
- **(c) False, routed to W3 (4):** "week by week" at `PeriodCalculationService.cs:40`, `:883`, `:1721`, `:5209`. Reported, not edited.

**Census 1 (balances): 20 hits → 23** (3 new in `RecordedFlexOutcome`).
- (a) `PayrollExportService.cs:408-409` (the event; outcome added beside it), `PeriodCalculationService.cs:1192`, `:1996`, `:2014-2015`, and the repository's `:335`, `:375`, `:394`.
- (b) Unchanged:
  - `Program.cs:486`, `:1204`, `:1205`: the whole result is serialized, so the new members are included;
  - the refused result `:1858` carries no flex members, correctly;
  - the entry points and outcome type `:694`, `:699`, `:713`, `:822`, `:837`, `:2467`, `:3504`;
  - docs at `PayrollExportService.cs:1074` and `RetroactiveCorrectionService.cs:258`, `:882`.

**Census 2 (record writers): 16 → 17.**
- (a) `TryInsertRecordAsync` (`PayrollExportService.cs:387`, `:711`), `UpdateCorrectedRecordAsync` (`PayrollExportRecordRepository.cs:216`, caller `RetroactiveCorrectionService.cs:558`), and doc lines `:34`, `:208`, `:213`, `:268`.
- (b) Unchanged: `UpdateCurrentEffectiveLinesAsync` (`:296`; `RetroactiveCorrectionService.cs:566`; `RetroactiveCorrectionManifestTests.cs:142`, `:360`). A raw record writes no flex column.
- (b) Comments: `HrBackdateWorklistRepository.cs:478`, `PayrollExportRecordRepository.cs:16`, `:81`, `RetroactiveCorrectionService.cs:365`, `HrBackdateWorklistRepositoryTests.cs:241`.

**Contract 10 (M-19's patch):** none of my hunks lies inside base `:2100-2300` or tip `:2100-2300`. The recheck is unchanged in content and moved +105 lines: `RecheckPayInputsUnderLockAsync` is at `:2173` on base and `:2278` on the tip; the membership-timeline comparison went from `:2255` to `:2360`.

## Catalog rows (contract 8)
Both rows already list the ten keys, in my mappers' order: `capState, capRemovedHours, exits, lastExitKind, lastExitDate, exitForfeitedHours, exitDeficitHours, minusCapBreachHours, dailyCapExcessHours, flexMembershipStretches`.
- **`PayrollExportGenerated`:** TENANT_TARGETED; org from `employee → users.primary_org_id`; subject `employee_id`; mapper kind interface (cross-process).
- **`RetroactiveCorrectionRequested`:** TENANT_TARGETED; org from `employee → users.primary_org_id` via `EmploymentProfile.OrgId`; subject `employee_id`; mapper kind interface (cross-process).

Suggested text for each row: "mapped since TASK-15043; each key left out when null; `exits` is a list of `{date, kind, balance}`, never an empty array; the correction carries after-values only."

**R-D57, admin-only confirmation.** The only route that serializes `PeriodCalculationResult` is `/api/payroll/calculate-and-export`. It is `LocalAdminOrAbove` behind the terminated-inclusive org-scope check, floored at LocalAdmin. That covers its 200 response, `OkWithFlexNote`, and the 422 for a refused calculation, which carries no flex members. `/recalculate` (`GlobalAdminOnly`) returns `RetroactiveCorrectionResult`, which has no new members. The exit date also reaches the audit view (`/api/admin/audit`, `HROrAbove`). No employee-facing route carries it.

## Measured
- **The builder:** a scratch program (`C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\check15043\Program.cs`), 12 of 12 pass.
- **The record writers against the real CHECK:** PostgreSQL 16 on port 55443, `init.sql` applied (exit 0). The probe (`C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\probe15043\Program.cs`) called the compiled private `TryInsertRecordAsync` by reflection and the public `UpdateCorrectedRecordAsync`. 14 of 14 cases matched:
  - **Accepted:**
    - no cap, all on;
    - forfeited with breach 0;
    - paid 1:1;
    - `OFF_SCHEME` 0/0;
    - leaver closing 0;
    - intra-month exit closing +5;
    - last-day `LEFT_SCHEME` with a deficit;
    - a raw record;
    - two corrections, one of them a raw record's nulls filled.
  - **Refused with 23514 by `payroll_export_records_balances_paired`:**
    - `OFF_SCHEME` closing 1;
    - leaver closing 3;
    - a lowercase `on` in the stretches;
    - a correction to `OFF_SCHEME` closing 2.
  - The cluster is stopped and deleted.
- **Times:** solution build 1 min 47 s, then 1 min 24 s (no-incremental); Unit 9 s, Regression `Category!=Docker` 10 s.

## Brief contradictions
1. **The claim:** "members nothing local asserts", so the local facts are expected green (Gate 2). **The code:** `MembershipBoundaryFreezeTests.cs:534` compares the whole forward result with a replay as JSON. A replay of a manifest stripped of the wave-1 members has no frozen timeline, so its `FlexMembershipStretches` is null while the forward result's is set, and the fact is red.
2. **The claim:** a manifest written before wave 1 "is already refused by its marker" (contract 1). **The code:** that refusal (`EnsureEvaluationModelUnchanged`) runs after the engine call. A stripped manifest under the live marker is not refused, which is exactly what the fact in item 1 builds. No change was needed.
3. Every code line the brief cites matched at `b9d94383`, although the brief named `a2c5b9a3` as its reference.

## Declared deviations
1. **R-D52 Q4:** both audit mappers extended. **R-D52 Q10:** `PlanInputs.cs`, comment lines only.
2. **R-D53 ruling 6:** the 422 keeps R-6's fixed message. **Ruling 5:** the day-after value is sent unchanged.
3. **Contract 5:** the identity holds by construction, with no guard.
4. **New public type and signature:**
   - `RecordedFlexOutcome` is a new public type.
   - `UpdateCorrectedRecordAsync` gains a required `RecordedFlexOutcome outcome` parameter; its one caller is updated and no test calls it.
   - `FlexLedgerWrite.FlexOutcome` is not `required`, so existing test constructions still compile. `ExportAsync` refuses a tracked write without it, inside the transaction and before the INSERT, mirroring `MissingBalance`.
5. **The private `ConfigCovering` became `PieceIndexCovering`.** It is the same loop, now returning the piece's index, so one lookup serves both the config and the customs. It had one caller.
6. **A replay with no frozen timeline returns null stretches**, not a guessed "all on", because a missing timeline means "not set".
7. **The vocabulary check's part rules are two-way** (a clock time if and only if `FROM_TIME`, hours if and only if `HOURS`), as the table's CHECKs are. The brief's wording reads one-way.
8. **A non-whole-month period** is cut to `[M's first day, PeriodEnd+1]`. Every writing route takes whole months (R-47), so for them this equals M's days plus the day after.
9. **A manifest with no frozen customs** sends `[]` on the timeline call, not null. The engine reads both as no customary day.

## Not built / not checked
- **Every Docker behaviour is TASK-15043-T's, CI-pending:** AC-2.2, AC-2.5 to AC-2.9, AC-2.12, AC-2.22, the 400 refused end to end, and R-5a-69's pin.
- **Not built (out of reach):** a leaver rehired in the leaving month. Single-spell storage cannot hold it (`FlexLedgerOpening.cs:82-83`; `PLAN-s150.md:854`).
- **Not built (not asked):**
  - **The same-hash no-op compares the triple only.** On a re-export (an employed month with no lines), it still checks only opening, closing and provenance (`PayrollExportService.cs:815`), not the nine columns. Example: a re-export after a cap-configuration change would be a silent no-op. Low; for the Orchestrator to decide.
  - **The correction response's members.** The `/recalculate` response (`RetroactiveCorrectionResult`) gains no outcome members.
  - **A runtime "membership and day-after together" check.** They travel together by construction.
  - **The `part_hours > 0` and whole-minute checks** are not in the vocabulary check.
  - **A sorted-and-maximal check on the timeline** is not in the builder. `BuildMembershipTimeline` guarantees both.
- **Not touched:** PIN-1, which moves at CI-W2 by design.

## Found, not fixed
1. **Remarks my change makes false, outside my authorized files:**
   - `ICustomaryDayReader.cs:13-15`: "Nothing computes with customs yet";
   - `IEmployeeHrFactsReader.cs:13-15`: "Nothing computes with membership yet";
   - `docker/postgres/init.sql:928-930`: "no pay arithmetic uses it yet". This one is data-model's.
2. **F1-era remarks routed to W3:**
   - `PeriodCalculationService.cs:1721`: "week by week", the first line of the comment block whose bullets R-D55 had me rewrite;
   - `:1730-1731`: "(a week whose employed days all lie in the previous month was settled by that month)";
   - `PlanInputs.cs:43-47`.
3. **True only at the engine boundary:** `CustomaryDayHours.cs:31-41` ("the month is refused by name"). Payroll's 422 names no cause.
4. **Older stale remarks, not made false by me:** `RetroactiveCorrectionService.cs:33-34` and `:103-105`, "FlexBalanceRule's chained-balance hand-off", retired in S145.
5. **`FlexLedgerOpening.cs:131-135`** belongs to TASK-15044 (R-D52 Q14).

## Shortcuts taken
None. There is no `shortcut(pending)` comment.

## Cross-domain needs (TASK-15043-T, test files)
1. **Stub engines must return the engine's outcome fields for a tracked month** (at least `capState`, `capRemovedHours` and `dailyCapExcessHours`). Without them, a tracked export or correction is still refused, now by my guard instead of the CHECK:
   - `TestFixtures.cs:435-445` (`DefaultRuleEngineHandler`, used by `PayrollHostFactory` and about 18 files);
   - `FlexLedgerHostHarness.cs:152-165`;
   - `EmploymentEdgesTimelineTests.cs:328-335`;
   - `ReplayEchoRuleEngine.cs:156-165`.
2. **`PayrollExportRecordTests.cs:350-358`** must give `FlexLedgerWrite` a `FlexOutcome`.
3. **Re-pin `MembershipBoundaryFreezeTests.W0Manifest_*`** (Unit) and its Docker twin `W0ManifestReplayTests.Replay_OfAManifestStoredBeforeWaveOne_Succeeds_ByteIdentical`: compare the results without `FlexMembershipStretches`, and assert the replay's value is null.
4. **Mutation spots:**
   - M-29: `PayrollExportService.cs:372`, by making `balances` null for `OFF_SCHEME`;
   - M-41: `PeriodCalculationService.cs:1941-1948`, by feeding the builder a timeline built from the pieces.

## Gate results
1. **Build** (`--no-incremental`, `-m:2`): 0 errors, **145** warnings, equal to the baseline. None is in a changed file; one filter hit was the existing `Program.cs` CS0618.
2. **Tests:**
   - **Unit: 2225 of 2226.** The one red is `MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader`. The JSON differs only in `FlexMembershipStretches` (contradiction 1); it was green on the base.
   - **DemoSeed:** 203 of 203.
   - **Regression `Category!=Docker`:** 219 of 219.
   - **Lock census** (`PayInputsLockCallSiteCensusTests`): passed, **21 exclusive and 3 shared**.
3. **GOLDEN-CHECK** prints nothing.
4. `git diff --stat b9d94383 HEAD -- tests` prints nothing, and the same holds for `docs` and `docker`.
5. Censuses and contract 10 are reported above.

TASK-15013-REPORT

**In plain words.** Payroll now looks up two more facts, read-only:
- whether each person is on the flex scheme, from HR's dated records;
- each institution's customary days, such as a paid afternoon off on Christmas Eve.

It uses them three ways, and nothing calculates with them yet, so no payslip moves:
1. **A month is split where flex membership changes.** If someone leaves the flex scheme on 16 March, March is cut there, so each part has one membership, just as a mid-month transfer already splits a month. A change that does not change the actual answer adds no cut: a row that only changes the overtime regime, or a row that turns "not recorded" into an explicit "on".
2. **Every month's proof (the manifest) now freezes them:**
   - each part's membership;
   - the membership on the day after the month;
   - each part's customary days, with the paid mode;
   - the person's whole membership history from the first month of their flex ledger to the day after this month, regardless of employment.

   A replay reads only this frozen copy, never today's tables.
3. **The safety recheck covers them.** Payroll calculates a month, then rechecks under the "pay inputs" lock that nothing it used has changed before recording. It now also refuses with "payroll-inputs-changed" when a customary day or a membership changed in between.

**The cost the owner already accepted (R-D16).** Both readers are mandatory, so every test that builds the payroll service by hand without them now stops with a named error. Locally that is 73 Unit and 2 Regression tests, all with the same message. TASK-15013-T adds the two fakes to the fixtures by census.

**First action.** The worktree HEAD was `5b557e1e`, behind local master `71ba17c3`. As the dispatch says, I ran `git checkout -B s150-15013 f717007d`. `git log --oneline -3` then showed:
- `f717007d` S150 TASK-15010-T (5a c2): the pre-wave-1 facts read real stored bytes (R-5a-63); …
- `882cc004` S150 TASK-15010 (5a c2): remark-only fixes (R-5a-62 …, R-5a-64 …, R-5a-65 …, R-5a-66 …)
- `4fba324a` S150 TASK-15010-T: the precedence pin's red-conditions note …

The commit is `23e21ee8` on `s150-15013`. Not pushed, not merged.

**What changed** (`git diff --stat f717007d HEAD`: 6 files, +621 / −60; only the authorized files)

New files under `src/Integrations/StatsTid.Integrations.Payroll/Services/`:
- `IEmployeeHrFactsReader.cs` (48 lines): the interface and the row type `HrFactsMembershipRow(DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool? OnFlexScheme)`.
- `PostgresEmployeeHrFactsReader.cs` (52 lines).
- `ICustomaryDayReader.cs` (41 lines): returns the SharedKernel `CustomaryDay` that TASK-15010 built.
- `PostgresCustomaryDayReader.cs` (64 lines).

`PeriodCalculationService.cs` (line numbers at HEAD):
- Class remark on what is frozen: `:100-108`.
- Fields: `:245-258`.
- Constructor parameters, last: `:383-384`; assignments `:484-488`.
- `RequireEmployeeHrFactsReader`: `:541-565`. `RequireCustomaryDayReader`: `:567-589`.
- Window at the calculation: `:1021-1026`.
- `EvaluationInputs`, remark and two new members: `:1263-1311`.
- `DeriveEvaluationInputsAsync`, remark and body: `:1316-1418`.
- `ResolvePieceCustomsAsync`: `:1419-1458`.
- Customs count invariant in evaluation: `:1626-1632`.
- `FreezePlanInputs`, remark list and body: `:1941-2007`.
- The four pure membership functions: `:2009-2104`.
- Recheck remark and body: `:2124-2228`.
- `EnsurePayInputsUnchanged`: `:2231-2256`.
- Boundary merge: `:2655-2674`.
- Replay remark: `:3376-3379`.
- `FrozenEvaluationInputs`, remark and body: `:3561-3602`.
- `PlanHistories`: `:4140-4170` (remark from `:4141`).
- `ReadPlanHistoriesAsync`: `:4189-4274`.
- Context pieces, remark and edges: `:4343-4408`.

`Program.cs`: comment `:150-155`, registrations `:156-157`.

**The readers as built**
- **`IEmployeeHrFactsReader.GetMembershipRowsAsync(string employeeId, CancellationToken)`.** The SQL is a literal constant (`PostgresEmployeeHrFactsReader.cs:14-21`):
  `SELECT effective_from, effective_to, on_flex_scheme FROM employee_hr_facts WHERE employee_id = @employeeId AND status = 'ACTIVE' ORDER BY effective_from`
  - Void filter: in SQL (`status = 'ACTIVE'`).
  - Validity: not filtered in SQL. It reads all of the person's rows, unclipped (R-D17). End-exclusive coverage is applied by the pure `IsOnFlexScheme` (`PeriodCalculationService.cs:2020`).
  - The regime column is not read.
- **`ICustomaryDayReader.GetByOrgAsync(string orgId, CancellationToken)`.** The SQL (`PostgresCustomaryDayReader.cs:17-25`):
  `SELECT agreement_code, single_date, recurring_month, recurring_day, kind, part, part_from_time, part_hours, paid_mode, valid_from, valid_to FROM customary_days WHERE org_id = @orgId AND status = 'ACTIVE' ORDER BY valid_from, recurring_month, recurring_day, single_date, custom_id`
  - Rows are mapped to `CustomaryDay(..., IsVoided: false)`.
  - Void filter: in SQL. Validity `[valid_from, valid_to)` is applied per day by `CustomaryDayPrecedence.Select`, which also skips voided rows.
  - **R-D22:** it reads the piece's own `OrgId` only. No MAO is looked up or inherited.
- **Both readers** run on pooled connections of their own, outside any transaction, take no lock and write nothing (the `PostgresOrganisationHistoryReader` precedent).
- **Registration:** `Program.cs:156-157`.
- **Never silent (R-D16):**
  - The HR-facts check sits at the top of `ReadPlanHistoriesAsync` (`:4224`), immediately after `RequireOrganisationHistoryReader` and before any read.
  - The customs check comes first in `ResolvePieceCustomsAsync` (`:1432`). That runs after the configurations and before any rule-engine call or write, even for a plan with no piece.
  - Each message names the interface, the `Program.cs` registration and the fake a fixture should pass.
- **Checked on PostgreSQL 16:** I ran both statements verbatim through `psql` on a throwaway cluster (port 55432, `init.sql` applied, then stopped and deleted). They return the expected rows and skip a VOIDED HR-facts row and a VOIDED custom.

**The boundary**
- **Where membership dates join the planner:** `BuildPlanWithHistoriesAsync` merges them into `EmployeeProfileEffectiveDates` (`:2665-2674`), exactly as transfers are merged. They also become context-piece edges in `BuildContextPiecesAsync` (`:4383-4384`).
- **The source of those dates** is `MembershipChangeDates(rows, from, to)` (`:2080`): the start of every timeline row after the first. It runs over the period for the planner and over the context days for the context pieces.
- **Why a regime-only row adds none:** `BuildMembershipTimeline` starts a new row only where the resolved value (null = on, no covering row = on) differs from the day before. A regime-only row and a null → explicit-on row change no resolved value, so they produce no date.
- **No new `BoundaryCause`.** A membership cut is recorded as `EmployeeProfileChange`, like a transfer (see Cross-domain needs).
- **Demo:** 3,351 demo-seed rows plus 19 in `init.sql`, all on from 0001-01-01. So there is no demo membership change and no new demo segment.

**The freeze**
- **Per piece:** the RESOLVED value, `IsOnFlexScheme(rows, piece.From)`.
  - Segment pieces: `:1388`. Context pieces: `:4408`.
  - No piece spans a resolved change, because of the boundary above. So the value on its first day is the value throughout.
  - A null `OnFlexScheme` can now only come from a manifest written before W1.
- **The day after (R-D20):** `IsOnFlexScheme(rows, window.To)`, where `window.To` is M's last day plus one. It is set on the last element of `Pieces` only (`:1394-1395`) and is null elsewhere, for stayers and leavers alike. It is not tied to `SettlementCutoffFrom`. It equals the timeline's value on that day by construction, because both come from the same rows and the same day.
- **Timeline builder:** `internal static IReadOnlyList<FrozenMembershipRow> BuildMembershipTimeline(IReadOnlyList<HrFactsMembershipRow> rows, DateOnly from, DateOnly to)` (`:2047`).
  - Pure. It reads the HR-facts rows alone and is independent of employment and of the pieces.
  - The first row starts exactly on `from`, never on a row's own `effective_from` (R-D15).
  - It produces maximal runs and is never empty.
  - Its helper is `internal static bool IsOnFlexScheme(rows, day)` (`:2020`): the latest covering start wins, the `GetCoveringAsync` rule.
  - M-20 and M-38 can mutate it locally.
- **Window function:** `internal static (DateOnly From, DateOnly To) MembershipWindow(DateOnly periodStart, DateOnly periodEnd, DateOnly? ledgerStart)` (`:2097`).
  - `From` is S's month start when S is before M (the month of `periodStart`); otherwise M's first day.
  - `To` is `periodEnd + 1`. Every writing route plans exactly one calendar month (R-47, `Program.cs:1099`, `RetroactiveCorrectionService.cs:181`), so this is M's last day plus one.
  - It covers all four R-D15 cases.
- **S at the calculation:** `admitted.FlexOpening?.LedgerStart` (`:1024-1025`). That value already rides on the private `AdmittedCalculation`, taken from the records admission read. Nothing is read twice and no new member is added.
  - Its value is M itself when M starts the ledger or the ledger is empty, and S when M is before S. Both map to M's first day.
  - With no EMPLOYED day it is null, which also maps to M's first day.
- **S at the recheck:** none is read. The window start is `used.MembershipTimeline[0].From` (`:2191-2202`, R-D17).
- **Untracked month (M before S):** M's first day to M's last day plus one.

**The customs per run.** The flow:
- `ResolvePieceCustomsAsync` (`:1429-1458`) reads `GetByOrgAsync(piece.OrgId)`, once per organisation.
- For each day of the piece it calls `CustomaryDayPrecedence.Select(rows, piece.AgreementCode, day)`.
- Each hit becomes `new FrozenCustomaryDay(day, Kind, Part, PartFromTime, PartHours, PaidMode)`, ordered by date. A piece with none gets an empty list.
- The result is carried index-aligned as `EvaluationInputs.CustomaryDays`, then frozen as `FrozenConfigRun.CustomaryDays` in `FreezePlanInputs` (`:2004`).
- Every entry carries its paid mode, `ON_REQUEST` included.

**The recheck**
- **The timeline comparison:** `EnsurePayInputsUnchanged` (`:2256`) adds `?? FirstFrozenDifference("membership timeline row", used.MembershipTimeline, fresh.MembershipTimeline)` after the cutoff, piece and configuration-run comparisons.
  - Membership on a piece and customs on a run are already inside those comparisons, because the frozen JSON includes them.
  - When only the timeline differs, the message names "membership timeline row i differs".
- **A `used` with no timeline, or an empty one:**
  - The fresh timeline is built from M's first day.
  - The comparison then refuses with `payroll-inputs-changed`: "the membership timeline rows are frozen on one side only", or "0 membership timeline row(s) used, N now".
  - That is never a pass and never an index exception.
  - Why the comparison makes this refusal rather than a check before any read is under Declared deviations.
- **Remarks rewritten:** the writer list now includes a customary day and an HR-facts membership change. The rest of the recheck remark now states the one reuse exception (the window start, R-D17) and why it is sound.

**Replay**
- `FrozenEvaluationInputs` (`:3596-3600`) passes the frozen `ConfigRuns[i].CustomaryDays` and `MembershipTimeline` through unchanged. The pieces already carry their membership.
- Replay calls neither reader. Its remarks name both readers among those it never consults (`:3376-3379`, `:3565-3568`).
- `IsComplete` and `FrozenInputsDefect` are untouched. A W0 manifest has nulls in all the new members, is not refused for that, and replays with nulls.

**The fixture reds (contract item 1), counted**
- **Census of `new PeriodCalculationService(` over `src tests`:** 22 hits in 22 test files and 0 in `src`. I edited none of them. Classified:
  - **20 plan or calculate and need both readers.** Each passes an organisation reader:
    - Regression: `AgreementCodeMarqueeTests`, `EmployeeProfileMarqueeTests`, `EmploymentEdgesTimelineTests`, `EmploymentWindowLiveRulesetTests`, `EmploymentWindowPayrollTests`, `LocalProfileActivationKeyTests`, `RecalcBlockedLiveRulesetTests`, `RetroactiveCorrectionManifestTests`, `RetroactiveCorrectionTrailTests`, `RetroactiveCorrectionWindowTests`, `SplitMonthPayrollTests`, `WeeklyPayrollTests`, `DatedConfigBoundaryTests`, `FlexLedgerReplayTests`, `ProfileBoundaryHydrationTests`, `ReplayTestKit`, `TestFixtures`.
    - Unit: `EmploymentWindowPcsFixture`, `MonthEndCrossingTests`, `SplitMonthPcsTests`.
  - `OrganisationHistoryWiringTests` (Unit) omits the readers deliberately. It stays green: the organisation refusal comes first.
  - `RuleEngineFailureLoggingTests` (Unit) never plans; it invokes the private `CallTimeRuleAsync` only.
- **Local reds, all with the one HR-facts message:**
  - **Unit, 73 of 1991,** by class:
    - ConfigDateReadFailureTests 3
    - ConfigLookupFailClosedPayrollTests 1
    - EmploymentRecordGapDiagnosticsTests 3
    - EmploymentWindowAlignedWindowMergeTests 2
    - EmploymentWindowHydrationTests 9
    - EmploymentWindowSegmentSkipTests 13
    - FlexLedgerNeverSilentTests 1
    - FrozenInputsRefusalTests 6
    - ManifestPersistenceRefusalTests 6
    - MonthEndCrossingTests 6
    - PayInputsRecheckTests 4
    - PayrollAbsenceRequestTests 6
    - PcsNeverSilentTests 3
    - PieceCoverageTests 5
    - SplitMonthPcsTests 5

    How they surface:
    - 56 show the message directly: "PeriodCalculationService was asked to plan or calculate a month, which needs the employee's flex-scheme membership (the employee_hr_facts rows), on a service constructed WITHOUT an IEmployeeHrFactsReader. …".
    - 13 show it as the inner exception of an `Assert.Throws` type mismatch.
    - 4 show it as the truncated string of an `Assert.Contains`. Their fixtures pass an organisation reader, so it can only be this refusal.
  - **Regression `Category!=Docker`, 2 of 186:** `PayrollSegmentRequestWithoutConfigTests.Control_ConfigSent_TheMonthIsCalculated` and `.RefusedByTheFixedSentence_NothingWritten`, with the same message. The stack ends at `RequireEmployeeHrFactsReader` ← `ReadPlanHistoriesAsync` ← `BuildPlanWithHistoriesAsync`.
  - The customs refusal shows nowhere locally, because the HR-facts check comes first.
- **For TASK-15013-T:** `PayInputsRecheckTests.Frozen()` builds a `used` without a timeline.
  - Once the fixtures have both fakes, `ConfigurationReadThatFails_…` expects the 503. It reaches it, because the derivation refuses before the comparison.
  - Any recheck fact that expects a pass on a real derivation needs `Frozen()` to carry a timeline whose first row is the window start: Mar 1 for both the March and the Mar 16–Apr 15 facts.
  - In my first draft the timeline refusal ran before any read. It made three facts there (`DayTheFreshDerivationCannotCover_…`, `NoConfigurationInForce_…`, `PlannerSplitRefusal_…`) pass for the wrong reason, which would have masked M-52. Moving the refusal into the comparison keeps them honestly red until the fakes land.
- **The predicted Docker red (item 7):** `EmployeeHrFactsTests.Edit_CreatesNoPayrollBoundary` turns red.
  - The facts are on from 2 March, then `onFlexScheme = false` from Monday 16 March. That is a resolved change, so the second plan gains a segment edge at 16 March.
  - The first assertion to fail is `Assert.Equal(manifests[0].Segments, manifests[1].Segments)` at `:568`. `:569` (cause summary) and `:570` (`DoesNotContain("2026-03-16")`) would fail too.
  - This is intended (R5, P-7). TASK-15013-T re-pins it.

**Measured**
- **Build:** `dotnet build StatsTid.sln -m:2 --no-incremental` gave 0 errors and 146 warnings, equal to the baseline. The solution compiles with no test edit, because the new parameters go last.
- **Tests:** Unit 1918/1991 (73 expected reds); DemoSeed 180/180; Regression `Category!=Docker` 184/186 (2 expected reds).
- **Scope:** `git diff --name-only f717007d HEAD` lists exactly the six authorized files.
- **Build lock:** I waited 0 times, saw no stale lock and removed none. `dotnet build-server shutdown` ran after the gate's last build.
- **No MSB4166 or crashed node.**
- **Performance:** cheap, so no F-row.
  - Each calculation adds one HR-facts read and one customs read per distinct organisation.
  - The per-day precedence loop is about 31 days times a handful of rows.
  - A membership change date adds one dated-profile resolution, as a transfer date does.
  - The recheck's two new reads open and close their own connections in sequence, so they do not raise the concurrent pool use that SEC-066 describes.

**Brief contradictions**
- **Unit baseline:** the brief says 1973; the code at `f717007d` has 1991, which the dispatch already corrected.
- **Item 7:** the brief names `:570` as the red. The code goes red first at `:568` (`Assert.Equal` of the two plans' segments), then `:569` and `:570` (`EmployeeHrFactsTests.cs:568-570`).
- **Adjudication Ruling 1:** "21 of the 22 pass an organisation reader". The code shows 20. `OrganisationHistoryWiringTests.cs:47-58` omits the reader on purpose (its comment at `:58`), and `RuleEngineFailureLoggingTests.cs:128-137` omits it too.
- **R-D15 2.1:** "S … carried on the private `AdmittedCalculation`". That needed no new member: `AdmittedCalculation.FlexOpening` already carries `LedgerStart`, from the same records (`FlexLedgerOpening.cs:507`). Its value differs from S only where S is absent or not before M, and the window function maps both to M's first day.
- **The recheck's writer list (contract item 4):** it now names the customary-day and HR-facts writers as takers of the pay-inputs lock. At my base, neither writer takes it (`git grep PayInputsLock` over `CustomaryDayEndpoints.cs` and `EmployeeHrFactsEndpoints.cs` finds nothing). TASK-15011 and TASK-15012 add it.
  - The remark says so in a parenthetical, naming the two tasks.
  - If TASK-15013 merges before them, the window is real: a customs or membership edit committed during a recording is not serialised with it.
- **Brief line numbers checked against the code:** `Program.cs:149` is the organisation registration. `FlexLedgerOpening.cs:158-166` is `LedgerStartOf`, and `PeriodPlanner.cs:644-654` is `BoundarySources`; both are as claimed. `:1941-1960` is `EnsurePayInputsUnchanged` at base.

**Declared deviations**
- **When a `used` without a timeline is refused.** R-D17 and R-D20 say only that such a `used` is refused, by name, never with an index exception; they do not say when. I refuse it in the comparison, after the fresh derivation, rather than before any read.
  - The derivation's own refusals keep their order: a record gap, no configuration in force, a split, and the 503 `RecordingConfigUnavailableException` for a failed configuration read.
  - Existing mutation pins stay meaningful (see the fixture-reds section).
  - It writes nothing either way.
- **The HR-facts check sits second at the top of `ReadPlanHistoriesAsync`,** right after the organisation check, where R-D16 asks for it "first … beside RequireOrganisationHistoryReader". Both run before any read. I kept the organisation check first so that `OrganisationHistoryWiringTests` still fails only on its own refusal.
- **M's last day is the period's last day.** For production plans this is identical: one calendar month, by R-47. A fixture period that is not one calendar month gets a window from M's month start to its own last day plus one.

**Not built / not checked**
- **Not built:**
  - No arithmetic reads membership or customs. I did not touch the evaluation-model marker; nothing sent to the engine changed.
  - No new `BoundaryCause` for membership (see Cross-domain needs).
  - No MAO inheritance of customs (R-D22).
  - No wiring pins or fixture fakes (TASK-15013-T's).
  - A caller-built plan (the plan-first `CalculateWithOutcomeAsync`, used only by tests) is not re-cut at a membership change. Its pieces resolve membership on their first day, exactly as transfers behave for such plans.
- **Not run (Docker, CI-pending, TASK-15013-T's):**
  - `CustomEdit_TripsTheRecheck` (M-19).
  - `MembershipEdit_TripsTheRecheck`, with the before-M-after-S variant.
  - The re-pin of `Edit_CreatesNoPayrollBoundary`.
  - `HrFactsReachTests`.
  - PIN-1 (AC-1.4). I expect 2/2 byte-identical: the demo has no membership change, so no demo month gains a part, and PIN-1 renders export lines only, which the new frozen members do not reach.
- **Checked only partly:**
  - The readers' Npgsql type mapping (SMALLINT, TIME, NUMERIC, DATE, BOOLEAN) was not executed from .NET locally. Only the SQL was run, through `psql`.
  - Local unit mutations M-20 and M-38 are TASK-15013-T's.

**Found, not fixed** (R-D14: reported, not edited)
- `EmployeeHrFactsResolver.cs:9-10` ("No calculation reads either fact yet …") is now false. `init.sql:983` ("Nothing reads this for pay yet.") is arguable: payroll now reads and freezes the table, though not for arithmetic. The Orchestrator fixes both at merge.
- `BoundaryDetector.cs:180-181` and `PeriodPlanner.cs:634-637` (SharedKernel) say the `EmployeeProfileEffectiveDates` list "also holds the user_organisations start dates". It now also holds the resolved-membership change dates, so these remarks are incomplete.
- The W1 seed and emitter remarks are TASK-15022's, and the `golden-legacy-smoke.sql` remarks are TASK-15045's, as the dispatch says.

**Cross-domain needs**
- **Optional (SharedKernel):** a `BoundaryCause` of its own for a membership change, in `PeriodPlanner.cs` and `BoundaryDetector.cs`. Today a membership cut is recorded as `EmployeeProfileChange`, as a transfer is, and FAIL-007's naming convention is unaffected. A dedicated cause would let `boundary_cause_summary` say why a month was cut. Not built, not edited.

**Shortcuts taken.** None.

**Gate results**
1. Build: 0 errors, 146 warnings (= 146).
2. Unit 1918/1991, DemoSeed 180/180, Regression non-Docker 184/186. The expected-red list is the 73 Unit and 2 Regression tests above, every one the HR-facts refusal by name. There are no other reds.
3. GOLDEN-CHECK (`git diff --stat f717007d HEAD -- <the five paths>`) printed nothing.
4. Censuses:
   - **`employee_hr_facts|customary_days` in `src`:** 50 lines in 16 files. The only SQL readers under `src/Integrations` are mine, `PostgresEmployeeHrFactsReader.cs:17` and `PostgresCustomaryDayReader.cs:21`, both (a). The other 13 lines in my files are comments, docs and message text, also (a).
     - **Backend contracts and endpoints, (b):** `CustomaryDayResponses.cs` 2, `EmployeeHrFactsResponses.cs` 1, `CustomaryDayEndpoints.cs` 4, `EmployeeHrFactsEndpoints.cs` 1. They are the writers' vocabulary and remarks, unchanged.
     - **Infrastructure, (b):** `CustomaryDayRepository.cs` 10, `EmployeeHrFactsRepository.cs` 11, `EmployeeHrFactsResolver.cs` 1. They are the Backend's own reads and writes, unchanged.
     - **SharedKernel, (b):** `CustomaryDayChanged.cs` 2, `EmployeeHrFactsChanged.cs` 2, `CustomaryDay.cs` 1. They are event and model remarks, unchanged.
   - **`new PeriodCalculationService(` over `src tests`:** 22 hits, all (b) and unchanged by me, classified above: 20 need the readers (TASK-15013-T), 1 deliberately unwired, 1 never plans. There are 0 in `src`; production uses DI, and `Program.cs:156-157` fills the new parameters.
   - **`EmployeeProfileEffectiveDates` in `src`:** 10 hits.
     - **PCS, (a):** `:2668-2669` (the merge, edited), `:2713` (handed to `BoundarySources`), `:2845` (`CandidateSegmentStarts`, unchanged, now also sees membership dates), `:4156` (the `PlanHistories` member, unchanged), `:4367` (context edges, unchanged; membership edges were added beside it at `:4383`).
     - **SharedKernel, (b):** `BoundaryDetector.cs:175, :182` turn the list into `EmployeeProfileChange` boundaries, unchanged; the remark is reported above. `PeriodPlanner.cs:630, :653` are the parameter doc and declaration, unchanged; the doc is reported above.

*Saved verbatim by the Orchestrator on 2026-12-07, from the `payroll-integration` agent's final message.*

TASK-15044-REPORT

## In plain words (for the PM)

Each paid month already records the flex-scheme membership it was paid on, as readable text (for example `2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF`). Until now nothing checked that text again, so payroll could not tell when it went out of date.

**The problem.** Suppose HR changes someone's flex-scheme history after a month has been paid. That month's recorded balance may now be wrong. Payroll would still have opened the next month on it.

**What this change does.** Before any month is calculated or corrected, payroll now takes each paid month, oldest first. It asks one question: "if we cut today's membership history to this month's days, do we get exactly the text this month recorded?" The first month where the answer is no is refused with the existing message `payroll-prior-month-stale`, naming that month. HR corrects it; the correction rewrites its text from today's history, and the next attempt names the next stale month, if any. This is the same repair order the ledger already used for chain breaks.

Two rules keep it from misfiring:
- **No false alarms.** The text comes from membership facts only, never employment dates, so correcting a hire date does not trigger a refusal.
- **No dead ends.** A month with no employed day is never named, because correcting it could change nothing. The month after it is named instead.

**The cost.** A month can be held back by a change far in the past (told, not asked; REF:202). That is better than paying on a balance the owner's rule forbids.

**Evidence.** I proved the walk end to end on a throwaway PostgreSQL 16 database: real `init.sql`, the real CHECK, the real reader and the real builder. All 18 checks pass, covering the simple case, the undo, an employment-date correction, the no-employed-day case, R-5a-139's carry, null and explicit-on rows, and the deep repair sequence. Three existing Unit facts and twelve Docker facts (the Docker ones CI-pending) now go red. They share one cause: their in-memory fixture's ledger record carries no stretches. TASK-15044-T owns them.

## First action
- The worktree HEAD was `5b557e1e` (S149 C-5), behind local master `567cadb1`. `749d841c` is an ancestor of master.
- `git merge --ff-only master` moved HEAD to `567cadb1` ("S150 records: handoff (TASK-15044 in flight)").
- My commit is **`588cc5a0`** on branch `worktree-agent-af3b11d54b7a60fe6`. It is not merged or pushed, and it is signed with my harness line (`Co-Authored-By: Claude Opus 5.5`).

## What changed (lines at `588cc5a0`)

| File | Change |
|---|---|
| `src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs` | `using` (`:3`). Remarks: Terms `:23-28` (R-D57's `:24`), the walk `:67-100`, the guarantee `:103-109`, the repair sequence `:112-124`, `FlexPayoutTimeType` `:152-158` (R-D52 Q14). `Derive` overloads `:237-305`. Walk loop `:307-378`: S included `:312`, the stretch compare `:326-343`, the S link skip `:345-347`. `PriorMonthStaleSentence` `:479-488`. `FlexLedgerRecord` remark `:539-545` and members `:558-571`. `FlexOpening` remark `:606` and members `:613-625` |
| `…/Services/PayrollExportRecordRepository.cs` | `ReadFlexLedgerRecordsAsync` only: doc `:127-133`, SELECT `:139-140`, init members `:156-161` |
| `…/Services/PeriodCalculationService.cs` | The call site `:987` (one line, declared). `DeriveFlexOpeningAtAdmissionAsync` doc `:1077-1091`, body `:1092-1124`. `RecheckFlexOpeningUnderLockAsync` doc `:1144-1151`, body `:1174`, `:1191`, `:1195-1226`. `FlexLedgerWriteFor` is unchanged |

No test, `docs/`, `docker/` or golden file changed.

## The walk as built (`FlexLedgerOpening.cs:307-378`)
- **Which months.** X runs ascending from **S to P (M − 1), S included** (`:312`), only when S exists and M > S. That condition is unchanged.
- **The skips, in order:**
  1. A month with no EMPLOYED day is compared in neither way (`:317-318`; R-14, the R5 trace). Its successor is named per case 4c.
  2. A month with no ledger record (unrecorded or raw) has nothing to compare (`:323-324`).
- **Inside a month, two comparisons, stretches first:**
  1. **The stretches** (`:331-343`): `FlexMembershipStretches.Cut(timeline, timelineEnd, X, X + 1 month)`, compared with the record's `FlexMembershipStretches` by `string.Equals(…, Ordinal)` (R-D57). The window is X's calendar days plus the day after (R4).
  2. **The link** (`:346-374`), unchanged, and skipped for S because a ledger start is never re-derived (case 1).
  - The month named is the earliest X that fails either comparison. When both fail for the same X, the diagnostic reports the stretches.
- **The refusal.** The kind is `FlexLedgerRefusalException.PriorMonthStale`, naming X.
  - The body is the fixed, value-free `PriorMonthStaleSentence`, widened with the new cause (R-D52 contradiction 14): "…because a month before it was corrected, the employment dates changed, or the person's flex-scheme history changed, after it was paid…". It has no digit, no date and no id.
  - The diagnostic only (never the body) carries both texts and "(C3-R1, the stretches)". For example: `The month 2026-03 cannot be opened: the recorded month 2026-02 was paid on the flex-scheme membership '2026-02-01..2026-03-01 ON', but the person's membership history now gives '2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF' for it. 2026-02 is the earliest stale month; recalculate it first, then each later month in order (C3-R1, the stretches).`
  - The link refusals keep their diagnostics: "(S147 R-2)", and the inner kind for a refusing link.
- **Why every X from S to M − 1 lies inside the timeline (R-D61).** The timeline starts on `MembershipWindow(…, S).From`, which is S's first day whenever S < M, and the walk runs only then. X ≥ S, so X's first day is on or after the timeline's first day. X ≤ P, so X's last day plus one is at most M's first day, which is at most the period start, which is before `PeriodEnd + 1 = timelineEnd`. So `Cut` never meets its out-of-timeline refusal from admission. Under the lock, the one way a window could fall outside is an S that appeared since admission; it is refused before any cut (below).
- **The overloads.**
  - `Derive(month, records, windows, membershipTimeline, membershipTimelineEnd)` is public (`:252`). Both production callers use it.
  - The 3-argument `Derive` (`:268`) and the internal counter overload (`:280`) stay, as "the walk of the links alone", so the 39 link-fact calls compile unchanged.
  - The core is internal (`:293`), with both seams (timeline and counter), so TASK-15044-T can count link evaluations with a timeline.
- **Predicates (i) and (ii)** are not built: they are consequences of the comparison (contract 5).
- `FlexLedgerRecord` gains `FlexMembershipStretches`, `LastExitKind` and `LastExitDate` as non-positional init members (contract 1). The walk reads only the stretches; the exit members are carried as recorded.

## The timeline (ruling R-D52 Q12, as R-D61 restates it)
- **At admission** (`PeriodCalculationService.cs:1092-1124`), the method reads the records, takes `ledgerStart = LedgerStartOf(records)` and reads the windows as before. It then builds `MembershipWindow(PeriodStart, PeriodEnd, ledgerStart)` and `BuildMembershipTimeline(histories.HrFacts, window.From, window.To)`.
  - `histories.HrFacts` is the HR-facts rows admission already holds. They are the same `PlanHistories` object that becomes `AdmittedCalculation.Histories`, which the freeze reads. There is no second read and no new connection.
  - The method calls the 5-argument `Derive` and returns `opening with { MembershipTimeline, MembershipTimelineEnd = window.To }`.
  - **One line outside the two methods:** the call at `:987` passes `histories` (declared below).
- **Why it is the value the month then freezes.** The freeze (`EvaluateAdmittedAsync:1028`, then `DeriveEvaluationInputsAsync:1475` at `588cc5a0`) calls the same function over the same rows, with `MembershipWindow(…, opening.LedgerStart)`. `opening.LedgerStart` gives the same window in every reachable case:
  - case 2: `m` against no S; both give M;
  - case 3: `s` with M < S; both give M;
  - case 1 at M = S: `m = s`;
  - cases 4a and 4c: `s`.
  - The one divergence is a LEDGER_START record after S. No writer produces one, because cases 2 and 3 never store there. See "Not built".
- **The under-lock recheck** (`:1158-1236`) uses the timeline carried on `used` (`FlexOpening.MembershipTimeline` and `MembershipTimelineEnd`). I did not take the hint `PlanInputs.MembershipTimeline`, because the correction route calls the recheck from `RetroactiveCorrectionService.cs:405` with `outcome.FlexOpening` only, and that file is not mine. Carrying the timeline on the opening reaches both routes with no change to that file or to `FlexLedgerWriteFor`'s closure.
  - It is the same value as the frozen timeline, by the argument above.
  - A membership change committed between admission and the lock is refused by the pay-inputs recheck, which runs next in the same transaction (S148 PIL; TASK-15013's timeline compare).
  - A `used` without a timeline throws `InvalidOperationException` (`:1196-1203`); it is never passed. Admission always sets it.
  - **A new guard** (`:1206-1212`): if the under-lock S is before the timeline's first day, S has appeared since admission (S never moves once set). The recheck then answers `payroll-ledger-changed` before any cut, rather than letting `Cut`'s `ArgumentException` become a 500. The reachable trigger is two concurrent first exports, the earlier month committing first. M's link would also differ there (LEDGER_START against CHAINED or REHIRE), so the answer is the one the recheck gives today.

## Three worked cases (as the code now answers them; the local probe on real rows)
1. **The simple case (REF:303).** February is exported (S, all on, `2026-02-01..2026-03-01 ON`), then HR records "off from 1 March".
   - March's walk visits February, which is S, so it is compared. February's window cut today is `2026-02-01..2026-02-28 ON; 2026-03-01..2026-03-01 OFF`, which differs.
   - **409 `payroll-prior-month-stale`, month 2026-02.** Mutation M-28 targets exactly this.
2. **The undo (REF:301).** "Off from 1 June" made May exit `LEFT_SCHEME` on 31 May, close at 0, and record `2026-05-01..2026-05-31 ON; 2026-06-01..2026-06-01 OFF`. HR then saves "on" at 1 June.
   - June's walk: May's window today is `2026-05-01..2026-06-01 ON`, which differs. **June names 2026-05.**
   - May's correction rewrites its stretches and restores its closing (12 in the probe). **June then opens CHAINED 12.**
3. **An employment-date correction with unchanged membership.** February (interior off 10–19 Feb; hire on 5 Feb) and March are exported. The hire then moves to 20 Feb.
   - The timeline comes from HR facts alone, so the texts are identical. **April opens CHAINED 6 before and after.** Nothing is refused (M-27's fact).
- **R-5a-139 carry 1 (said, as R-D61 asks).** June is exported at +5 (`…07-01 ON`); HR takes the person off from 1 July; July is calculated.
  - The links alone would open July CHAINED 5, which the OFF_SCHEME CHECK refuses as a raw 500 at insert. The probe shows that with the 3-argument `Derive`.
  - The walk compares June first: its window today ends `2026-07-01..2026-07-01 OFF`, which differs. It refuses **July with `payroll-prior-month-stale` naming June**, at admission, before any calculation, manifest or record.
- **R-5a-139 carry 2 (the order of the two checks).**
  1. Admission's walk (`AdmitAsync:987`, before the hours read and any rule call).
  2. Then the calculation.
  3. Then, in `ExportAsync`: the pay-inputs lock, the ledger lock, the flex recheck (the walk again, `PayrollExportService.cs:321`), the pay-inputs recheck (`:332`), and only then the insert or the same-hash compare (`RecordedFlexMatches`, `:466`).
  - A month whose earlier month is stale is refused at admission, so it is never answered 200 as a same-hash no-op.
  - The two never judge the same month. The walk covers S to P only; the compare covers only M's own record. A re-export of M whose own text changed, with consistent earlier months, passes the walk and gets the compare's 409, which points to a correction that rewrites M's text.

## The censuses (base `567cadb1` → `588cc5a0`)
- **Census 1:** `git grep -n -E "FlexLedgerOpening\.Derive|DeriveLink\(" -- src tests`. 53 hits, now **54**.
  - **(a) Mine, edited (3):**
    - `PeriodCalculationService.cs:1077` (doc), `:1121` (admission, passes the timeline), `:1215` (the recheck, passes the timeline). These are the **two production callers**; neither is left without the timeline.
    - `FlexLedgerOpening.cs:619` (new doc line).
  - **(b) Unchanged (12 in `src`):**
    - `FlexLedgerOpening.cs:390` (`DeriveLink`: a single month's link, which compares no stretches by design) and `:440`, `:462` (its messages).
    - Crefs at `:576`, `:632`, `:641`, `IFlexLedgerReader.cs:7`, `PeriodCalculationService.cs:139`, `:759`, `:894`, `:957`. All still resolve. `:7` and `:759` are now incomplete (see "Found, not fixed").
  - **(b) Unchanged (39 in `tests`):** `FlexLedgerChainWalkTests.cs` (21), `FlexLedgerOpeningTests.cs` (17) and `FlexLedgerStaleChainHostTests.cs:38` (a doc `<c>`). All are link-chain facts on the 3-argument or counter overload. Their records carry no stretches and no comparison runs, so they stay green.
- **Census 2:** `git grep -n "new FlexLedgerRecord(" -- src tests`. **2 hits:**
  - (a) `PayrollExportRecordRepository.cs:151` sets the three members;
  - (b) `FlexLedgerOpeningTests.cs:373`, which compiles unchanged.
  - **The command misses six target-typed `new(…)` constructions**, all (b), compiling unchanged because the members are init-only. Four build ledger records with no stretches (`LedgerRecord`, `Ledger`); two build raw records (`Raw`), which the walk skips anyway:
    - `FlexLedgerChainWalkTests.cs:47-50`;
    - `FlexLedgerOpeningTests.cs:33-36`;
    - `tests/StatsTid.Tests.Unit/Payroll/InMemoryFlexLedgerReader.cs:46-47`;
    - `tests/StatsTid.Tests.Regression/TestSupport/FlexLedgerSeed.cs:156-157`.
- **Census 3:** `git grep -n "PriorMonthStale" -- src tests frontend/src`. **13 hits**, none in `frontend/src`.
  - (a) Mine: `FlexLedgerOpening.cs:246`, `:337` (new refusal), `:355`, `:368`, `:479`, `:484` (the widened sentence).
  - (b) `FlexLedgerRefusalException.cs:53` (the constant).
  - **Incomplete now, not mine:** `FlexLedgerRefusalException.cs:28` (see "Found, not fixed").
  - (b) Tests: `FlexLedgerChainWalkTests.cs:25` (doc), `:83` (the kind), `:85` (asserts the constant, not a literal, so it follows the widened sentence).
  - No test, screen or tool quotes the sentence's text. `"recorded flex balance of an earlier month"` and `payroll-prior-month-stale` have no hit in `tests` or `frontend/src`.

## The failing tests (for TASK-15044-T; none edited)
**One cause throughout.** Each fixture seeds a ledger record through `InMemoryFlexLedgerReader.LedgerRecord` or `ClosedAt` (Unit `InMemoryFlexLedgerReader.cs:46-51`; Regression `FlexLedgerSeed.cs:156-161`). Those records carry no stretches (null). The walk now compares S, the seeded month, so it names that month stale before the calculation runs.
- **The likely single repair** is to give both helpers `FlexMembershipStretches = FlexLedgerSeed.DefaultStretches(month)`. Their remark ("what a calculating export of that month stored") is no longer complete either.
- **The two Membership facts** have HR changes inside the seeded January. They need the cut of their own fixture history, not the default.

**Unit (local, red):**
1. `MembershipTimelineTests.FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne`, sub-case 3 (`:144`, `ClosedAt(Feb, 0)`). Diagnostic: "recorded month 2026-01 … '(none)' … now gives '2026-01-01..2026-01-11 ON; 2026-01-12..2026-02-01 OFF'".
2. `MembershipRecheckTests.MembershipEditedBeforeTheMonth_InsideTheWindow_IsNamedByTheTimelineAlone_NoLedgerRead` (`:183`). January is named the same way.
   - Note: with a correctly seeded January and the edit made between the calculation and the recording, the flex recheck passes (admission's timeline) and the pay-inputs recheck still refuses. So the fact's intent survives the repair. With the edit made before the calculation, the walk now names January at admission instead.
3. `EmploymentWindowSegmentSkipTests.FlexCarry_PassesThroughNotEmployedMiddleSegment_Unchanged` (`:506`, `ClosedAt(Mar01, …)`). February is named.

**Docker (expected red by the same cause, CI-pending, not run):**
4. `EmploymentWindowPayrollTests.TwoSpells_FlexDeltaCarriesThroughNotEmployedMiddleSegment` (`:352`).
5. `FrozenInputsSlotTests.Replay_ProjectionRowAbsent_LoadsFrozenInputsFromEvent_Succeeds` (`:180`).
6. Ten `ReplayFrozenInputsTests` facts that go through `CalculateSeptemberAsync` (`:96`, `ForwardAsync(…, openingFlexBalance: 5m)`, which seeds August through `ReplayTestKit.SeedOpening:134`):
   - `Replay_AfterBackdateAtFrozenStart1Sep_ByteIdentical`
   - `Replay_After31AugContextFractionChange_ByteIdentical`
   - `Replay_RecordedEntryIdAbsent_RefusesReplayEntriesMissing`
   - `Replay_SupersededBoundRow_IsNotAbsent_ReplaysByteIdentical`
   - `Replay_TamperedEntryRow_RefusesEntriesDigestMismatch`
   - `Replay_TamperedAbsenceRow_RefusesAbsencesDigestMismatch`
   - `Replay_EvaluationModelChanged_RefusesReplayEvaluationModelChanged`
   - `Replay_V3ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged`
   - `Replay_V4ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged`
   - `Replay_ManifestWithoutPlanInputs_RefusesManifestWithoutFrozenInputs`

**Checked and expected to stay green (Docker):**
- Every SQL seed writes `DefaultStretches` (`FlexLedgerSeed.cs:85`, `:128`), and no test passes a custom `stretches:`.
- `FlexRecordingWorld`'s seeds are May records whose fixtures' changes start in June, so May's window is all on.
- `MembershipCustomsRecheckTests`' two membership races still answer `payroll-inputs-changed`.
- `FlexReExportCompareTests.ReExport_AfterAWeekendIsMovedOffTheScheme…` has no earlier recorded month, so the walk compares nothing and the compare's 409 stands.
- `SchemeExitPlacementTests.Backdated…`: June is its own correction's M.
- The demo seed writes no export record.

**Mutation spots for TASK-15044-T (lines at `588cc5a0`):**
- M-26: guard the stretch compare `:331` with `x == p`.
- M-28: start the loop at `s.AddMonths(1)` (`:312`).
- M-42: move the stretch compare above the `EmployedIn` skip (`:317`).
- M-27 is the timeline's input at `PeriodCalculationService.cs:1119` (and TASK-15043's builder site).

## Measured
- **The walk stays O(n) in links.** Each month's link is evaluated once (the counter seam is unchanged), and each recorded window is **cut once, per month, not memoised**. Each cut is O(r) over the timeline's rows (r = resolved-membership changes since S, typically 1–3), so the walk is O(n·r). The timeline is built once per calculation, at admission.
- **End to end on real rows:** a throwaway PostgreSQL 16 cluster on port 55451, with `init.sql` applied (exit 0); it is now stopped and deleted. The probe is `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\probe15044\Program.cs`.
  - It writes each record's stretches exactly as the export writer does: `BuildMembershipTimeline` over `MembershipWindow`, called by reflection, then `FlexMembershipStretches.Cut`, from the HR facts as they were at that export. The CHECK validates every row.
  - It walks as admission does: the real `ReadFlexLedgerRecordsAsync`, S from the records, today's facts, then `Derive` with the timeline.
  - **18 of 18 pass:**
    - the reader round-trips the stretches and the exit kind and date (`LEFT_SCHEME 2026-05-31`);
    - the simple case names February;
    - the undo names May, then June chains 12 after May's correction;
    - the employment-date correction refuses nothing (CHAINED 6, before and after);
    - the R5 shape skips February (no employed day, changed membership) and names March by its link (REHIRE 0 against CHAINED 5);
    - carry 1: the links alone open July CHAINED 5, and the walk names June;
    - null and explicit-on rows refuse nothing (CHAINED 1);
    - deep: May names February, then March, then April after each correction, then May opens CHAINED 0.
- **Times:** solution build `--no-incremental` 1 min 27 s; Unit 9 s; Regression `Category!=Docker` 21 s; probe about 17 s.

## Brief contradictions
1. **Claim (contract 4, hint):** the recheck can use `PlanInputs.MembershipTimeline` on the outcome. **The code:** the correction route calls the recheck from `RetroactiveCorrectionService.cs:405-407` with only `flexOpening` (it holds `frozenInputs` at `:354` but does not pass it), and that file is outside my authorization. **As built:** the timeline rides `FlexOpening` (see "Declared deviations").
2. **Claim (Gate 2):** only the walk facts (`FlexLedgerChainWalkTests`, `FlexLedgerOpeningTests`) could go red, and "any other red is a finding". **The code:** those stay green (3-argument overload). The reds are three other Unit facts and twelve Docker facts, all from the in-memory reader helpers whose ledger records carry no stretches (`InMemoryFlexLedgerReader.cs:46-47`; `FlexLedgerSeed.cs:156-157`). I list them as findings for TASK-15044-T with that one cause. They are not product defects.
3. **Claim (contract 1 hint, census 2):** "the two constructions". **The code:** eight constructions, two by `new FlexLedgerRecord(` and six target-typed `new(…)` that the census command does not match. All compile unchanged.
4. **R-D61:** "`BuildMembershipTimeline` is at about `:1425`". **The code:** `:1425` is the freeze's call site; the definition is at `:2152` on master (`:2202` after my edit). This is minor.
5. **R-D61:** "the record reader … about `:133`". It is at `:133` (`:134` now). That matches.
6. Every other cited method, `FlexLedgerWriteFor` and its closure, `MembershipWindow(` at about `:1028`, and the walk's skip and loop matched the code at master.

## Declared deviations
1. **R-D52 Q12 / R-D61, "if the order forces any other line, stop at the smallest change and declare it".** `AdmitAsync`'s call at `PeriodCalculationService.cs:987` now passes `histories` to `DeriveFlexOpeningAtAdmissionAsync`. That is one argument on one line outside the two methods. Admission's derivation runs before the window and the freeze, and `PlannedCalculation` does not carry the histories, so there is no smaller way to build the timeline from the rows admission holds. `FlexLedgerWriteFor`'s closure is untouched, because the timeline does not need to ride it.
2. **The hint for the recheck's timeline** (contradiction 1) is replaced by `FlexOpening.MembershipTimeline` and `MembershipTimelineEnd` (new init members on a type in my file). Admission sets them and both routes pass that opening to the recheck. It is the same value as the frozen timeline (see "The timeline").
3. **A new `payroll-ledger-changed` arm in the recheck** (`:1206-1212`) for a ledger start that appeared before the timeline's first day since admission. It makes a reachable race answer 409, not a 500. This is the existing kind and sentence, with a new diagnostic text only.
4. **A recheck given an opening without a timeline** throws `InvalidOperationException` and is never passed. This is a defect path ("never silent", R-D16's spirit).
5. **The overloads.** The public 3-argument `Derive` stays and compares no stretches, so the 39 link-fact calls compile and stay green. I write no test file. The public 5-argument overload is the production path, and the internal core takes both seams.
6. **Inside a month the stretches are compared before the link.** When both fail for the same X, the diagnostic reports the stretches. The named month is the same either way (contract 3 leaves the order open).
7. **R-D52 Q14 / R-D57:** `FlexLedgerOpening.cs:24` and the `FLEX_PAYOUT` remark (`:152-158`, now naming `FlexBalanceRule.PayoutTimeType` and `Settle`'s `PAY_1_1` cap test) are made true. The other `FLEX_PAYOUT` remarks are classified as still true: `:60`, `:148` and `:424` (UNTRACKED drops every `FLEX_PAYOUT` line, `PeriodCalculationService.cs:1963-1968` at `588cc5a0`).
8. **Contradiction 14 (R-D52):** the body sentence is widened, still fixed and value-free.

## Not built / not checked
- **Docker: not run (CI-pending).** That covers every TASK-15044-T fact (AC-2.10, AC-2.11), the twelve expected Docker reds above, and R-5a-139 carry 1 end to end through the host. The local probe covers the walk on real rows, not the host routes.
- **Not built (unreachable):** a leaver rehired in the leaving month. Single-spell storage cannot hold it (`FlexLedgerOpening.cs:96-99`; ADR-040 D1).
- **Not built (not asked):**
  - predicates (i) and (ii) as code (contract 5);
  - any read of `LastExitKind` or `LastExitDate` by the walk (they are carried only);
  - a guard for a damaged ledger where a LEDGER_START record follows S. No writer produces one. There, admission's timeline would start at S while the freeze's starts at M. Both cut M's own window identically, so the recorded text is unaffected, but the "same value" claim would not hold for that ledger.
- **Not checked locally:** the recheck's new ledger-start arm and its defect throw. They need a `PeriodCalculationService` under a real transaction. I traced them; TASK-15044-T can pin them.
- **Not touched:** the builder, the writers, the CHECK, the pay-inputs recheck, `IFlexLedgerReader`'s signatures, the HRP row (O-7), `docs/`.

## Found, not fixed (outside my authorized files; the Orchestrator's comment fixes)
1. **`src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerRefusalException.cs:28-33` and `:49-52`** say the stale refusal names "a recorded month X **after the ledger start** … whose recorded opening no longer follows from its predecessor, or whose re-derivation refuses". This is now false in two ways: S is included, and a stretch mismatch is a cause. Suggested text: "a recorded month X from the ledger start to P whose recorded opening no longer follows from its predecessor, whose re-derivation refuses, or whose recorded flex-membership stretches differ from today's history (C3-R1)".
2. **`IFlexLedgerReader.cs:5-8`**: "rows with their balance columns". It is now incomplete; add "the membership stretches and the last exit's kind and date".
3. **`PeriodCalculationService.cs:757-765`** (`PeriodCalculationOutcome.FlexOpening`'s doc): it names the balance, provenance and S, but not the membership timeline the opening now carries for the recheck. It is incomplete, not false, and lies outside my two methods.
4. **`src/Infrastructure/StatsTid.Infrastructure/FlexLedgerReadRepository.cs:55`**: "the three balance columns all-null or all set". It has been incomplete since TASK-15040 (R-D57 named only `FlexLedgerOpening.cs:24` for me).
5. **Test-side remarks (TASK-15044-T's):** `InMemoryFlexLedgerReader.LedgerRecord`'s remark ("what a calculating export of that month stored"), in both the Unit and Regression copies, is incomplete without the stretches.
6. **ADR-034's D4 note (2026-10-29)** describes the walk as comparing links only, from after S. The Orchestrator's docs at the merge.

## Shortcuts taken
None. There is no `shortcut(pending)` comment.

## Gate results
1. `dotnet build StatsTid.sln --no-incremental -m:2`: **0 errors, 145 warnings**, equal to the R-D61 baseline. None is in a changed file (a grep of the full log for the three files prints 0).
2. **Tests:**
   - **Unit: 2244 of 2247.** The 3 reds are listed above, one cause, for TASK-15044-T.
   - **DemoSeed: 203 of 203.**
   - **Regression `Category!=Docker`: 220 of 220.**
   - **Lock census:** `PayInputsLockCallSiteCensusTests` run by name, 1 of 1 passed, so the table's **21 exclusive and 3 shared** hold. I take no lock.
   - The existing walk facts (`FlexLedgerChainWalkTests`, `FlexLedgerOpeningTests`) are all green.
3. **GOLDEN-CHECK:** `git diff --stat 567cadb1 HEAD -- <the five golden paths>` prints nothing.
4. `git diff --stat 567cadb1 HEAD -- tests` prints nothing, and the same holds for `docs` and `docker`. The diff is the three source files only.
5. The censuses are classified above.

The same text is saved at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15044-report.md`.

# Report — S150 plan, draft 1 (planner, 2026-12-01, at `5b557e1e`)

Written: `.claude/plans/PLAN-s150.md` (about 1,175 lines), draft 1 of the S150 sprint plan from refinement r3.1 (READY).
Nothing else edited; nothing committed; no build or test run (reading and `git grep` only). HEAD is `5b557e1e`, unchanged
since r1.

## The brief's requirements → where the plan meets them

1. **Dispatch ids by wave, with role, files, criteria and test, KB, review trigger, paired passes, reserved fallout ids** →
   § "Task ledger" (W0 TASK-15000 … 15006; W1 15010 … 15014; W2a 15020 … 15023; W2b 15030, 15031; W2c 15040 … 15045;
   W2d 15050 … 15054; W2e 15060 … 15064; W3 15070 … 15075; W4 15080, 15081; fallout 15090 … 15095), the review triggers
   in § "The merge checklist" (its table), § "Acceptance criteria → verifying test → task".
2. **Gates and CI checkpoints** → § "How the waves are built" (rules 1, 6, 8; the wave table), § "The merge checklist"
   (GATE, REGEN), § "CI evidence checkpoints and the close sequence" (CI-W0 and CI-W1 with PIN-1 byte-identical as a
   gate; CI-W2a, CI-W2, CI-W3, CI-W4 → K; C-2; Step 7a; the close; CI-M0 and CI-M2 for Docker mutations).
3. **The proof design** → § "The proof design" P-1 … P-7 and the mutation list (M-1 … M-35).
4. **The close obligations** → § "The Ponytail trial" (the keep-or-revert reading with the S148–S150 numbers known so far),
   O-11 (`(unproven)` → QUAL/SEC rows), O-15 (the routing row), O-1 … O-15 (docs, HRP rows, QUAL rows).
5. **Step 0b's list, with adjudication-c3 instruction 9** → § "Step 0b — what the lenses must verify", items 1–6, plus
   the plan's own DVs, BCs and NRs (items 7–12).
6. **Cut order with the marker rule** → § "Cut order", mapped to tasks; cut 5 marked infeasible as worded (NR-2).
7. **Brief contradictions with file:line** → § "Brief contradictions" (BC-1 … BC-14, and a "verified, no contradiction"
   line).
8. **The Orchestrator's 2026-12-01 migrator ruling** → the header's rulings row, the allow-list's entry 4 (§ censuses),
   TASK-15041's row, BC-6.

## What I verified at `5b557e1e` (opened, beyond r3.1's own list)

- **Engine:** `WeeklyTimelineCore.cs:154`, `:310-355`; `AbsenceRule.cs:20-33`, `:60-82`, `:119-152`;
  `FlexBalanceRule.cs:28-62`; `EvaluateAbsenceRequest.cs`; engine `Program.cs:54-63`; `NormCheckRule.cs:12-93` (ids,
  `EffectiveNormPeriodWeeks`); `SupplementRule.cs:56`; `DayNorm.cs:14`.
- **SharedKernel:** `AbsenceClassification.cs:80-140`; `CalculationResult.cs:10-14`; `CalculationResultMerger.cs:138-146`;
  `PlanInputs.cs:84-93`, `:144`, `:195`; `SegmentManifestCreated.cs:27-82`; `PayrollExportGenerated.cs:22-68`;
  `PeriodCalculationCompleted.cs`; `LocalAgreementProfile.cs:80-102`; `OkVersionResolver.cs:19`; `PlannedSegment.cs:46`.
- **Payroll:** `PeriodCalculationService.cs:1930-1948`, `:3379-3388`, `:4740-4768`, the `NormPeriodWeeks` lines, the F1
  members (`:903`, `:927`, `:3753`, `:4351`, `:4476`, `:4513`); `FlexLedgerOpening.cs:30-90`, `:255`, `:459-467`;
  `PayrollExportService.cs:334-341`, `:669`; `RetroactiveCorrectionService.cs:670-678`; the read-only reader precedent in
  Payroll `Program.cs:146`.
- **Backend:** `SkemaEndpoints.cs:868-876`, `:1928-1972`, `:2090-2125`, `:2112`; `EmployeeProfileEndpoints.cs:1148-1168`,
  `:2134-2172`; `EmployeeHrFactsEndpoints.cs:30-40`, `:205-240`; `ApprovalEndpoints.cs:2495-2530`; `ConsumptionCalculator.cs:215-224`;
  `EntitlementMapping.cs:55-76`; `FullDayOnlyGuard.cs:1-40`; `EmployeeConsumptionLock.cs:1-60`; `AllocationBalance.cs:72-108`;
  `ApprovalPeriodSaveLock.cs:28-31`; `EmploymentDateEndpoints.cs:998-1003`; the 13 exclusive and 2 shared
  `PayInputsLock.Acquire*` sites (`git grep`).
- **Infrastructure:** `HrBackdateWorklistRepository.cs:105-160`, the `WeeklyContext`/`SettlingMondayAfter`/
  `NextMonthReachOfReopen`/`WriteForSkippedSettledYearsAsync` lines; `SettlementReversalService.cs:105-190`;
  `LocalAgreementProfileMigrator.cs:18-40`, `:236-345`, `:386-400`; `ConfigResolutionService.cs` (`:137`, `:197-246`);
  `CustomaryDayRepository.cs:108-122`; `VacationSettlementService.cs:1008-1024`, `:1918-1930`;
  `EntitlementBalanceRepository.cs:598-618`; `StatsTid.Infrastructure.csproj` references.
- **Orchestrator:** `WeeklyCalculationPipeline.cs:75-96` (it does not call `/evaluate-absence`; only its remark names it).
- **init.sql:** `:165`, `:915`, `:928`, `:942`, `:995`, `:1504`, `:1507`, `:1709-1710`, `:1748-1749`, `:1838-1842`,
  `:1876-1887`, `:2690-2691`, `:4880-4894`, `:5158-5212`, `:5405-5418`.
- **Demo:** `DemoGenerator.cs:500-530`, `:580-598`, `:650-668`; `ConfigStageSeed.cs:20-78`; `DanishHolidays.cs:1-80`;
  `AllocatedMonthBuilder.cs:60-130`; `DemoLoader.cs:521`, `:574`; the four files naming the legacy column.
- **Tests and pins:** `DemoWorldPayRun.cs:170-211`; both PIN-1 golden headers and non-normal lines; `GoldenFile.cs`;
  `G1EventSerializerGoldenTests.cs:50-56`; `G2PayrollManifestGoldenTests.cs`; `G4PlanInputsGoldenTests.cs:26-29`;
  `PayInputsLockCensusTests.cs` (fact list, `:290-312`); `PayrollCalcAuditSmokeTests.cs:88-118`; `SmokeTests.cs` fact
  list; `DanishHolidaysTests.cs:1-40`; `GoldenLegacyPinTests.cs:7-18`; `frontend/src/hooks/__tests__/restParity.test.ts:91`.
- **Frontend:** `useSkema.ts:705`, `:1068-1135`, `:1140-1200`; `useBalanceSummary.ts:80-98`; `SkemaGrid.tsx:366-396`;
  the files r3.1's Frontend list names (located).
- **Censuses (`git grep -c`):** every W3 term per directory and per file (§ "The retirement censuses"); the marker
  literal (12 files).
- **Governance:** `docs/AGENTS.md:1-385`, `:499-757`; `docs/WORKFLOW.md:1-66`, `:274-546`; `ROADMAP.md:110-141`,
  `:338-346`, `:870-899`; `docs/operations/model-routing-register.md:70-100`, `:129-130`; `PLAN-s149.md` and `PLAN-s148.md`
  (structure, Blocks, the ledger and checkpoint forms); the three adjudications; the cycle-3 reviews; the censuses and
  traces.

## Brief contradictions (the plan's § "Brief contradictions" has the file:line for each)

1. **BC-1 — PIN-1 moves at W2a for three December persons, not one.** The demo writes work on 24 December today (its
   holiday list lacks it); W2a's customs skip removes it from `0001`, `0003`, `0016`. r3.1's golden table, W4's "two
   golden changes" and trace N-B (which scanned absences only) miss it. World 45 does not move from the skip (5 June is
   already skipped as Grundlovsdag). This is the one contradiction that changes what W4's hand derivations must say.
2. **BC-2 — r3.1's wave order leaves the demo unloadable from W2a to W2d** (the send check reads no customs until S1-9 in
   W2d). Drafted as DV-1.
3. **BC-3 — cut 5 is infeasible as worded:** all four items call `WeeklyContext`, which the never-cut F1 core deletes. →
   NR-2.
4. **BC-4 — the quota set is `EntitlementMapping`'s non-null-valued keys** (twelve keys, eight null); the fourth maps to
   `SPECIAL_HOLIDAY`; the full-day-only set is at `FullDayOnlyGuard.cs:17`.
5. **BC-5 — the marker literal is in 12 files**, not about 14.
6. **BC-6 — the migrator ruling's placement:** the recognition sets live in `LocalAgreementProfile.cs:87-102`, and the
   migrator already drops unknown keys without error; for the migrator alone to be the allow-list entry, the key's name
   must move into it. Drafted so.
7. **BC-7 — the grep's size in tests** (78 / 41 / 21 files) and the 104-vs-88 count for `norm_?period_?weeks`.
8. **BC-8 — `NORM_CHECK_MULTIWEEK` in four test files** beyond the engine.
9. **BC-9 — `BackdateWorklistRowCreated.cs` names `PRIOR_MONTH_REOPENED` five times**, outside r3.1's F1 list.
10. **BC-10 — two remarks** ("the absence route reads no configuration") that W0 makes false.
11. **BC-11 — the static census must cover shared takes too** (the bare reversal's new shared take).
12. **BC-12 — PIN-1's record line pins only opening, closing and provenance.** → DV-7.
13. **BC-13 — `danish_public_holidays` has one reader** (the send check). → DV-5.
14. **BC-14 — "payroll's manifest" is a record of inputs**, and the export events already mirror the ledger triple. → NR-1.

**Against the Orchestrator's brief itself:** the brief says "G1 moves four times per the r3.1 report". By the code and
DV-3, G1 is re-captured in **five tasks across four waves** (W2c holds two tasks that each change it: 15040's event
mirror and 15041's retirement), six with W2e. The count of waves is r3.1's; the count of re-captures is not.

## Declared deviations from r3.1 (for Step 0b to confirm)

- **DV-1** the send check's customary-day coverage moves from W2d to W2a (15023).
- **DV-2** the shared case table at `tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json` (the rest-parity precedent).
- **DV-3** the record's new flex columns mirrored onto `PayrollExportGenerated` and `RetroactiveCorrectionRequested` (S146's precedent).
- **DV-4** the settlement reversal reaches the planned hours through an interface in Infrastructure implemented in the Backend.
- **DV-5** `danish_public_holidays` dropped with its seeds.
- **DV-6** an extra evidence run, CI-W2a.
- **DV-7** PIN-1's canonical text v2 (the record line carries the new columns).
- **DV-8** the engine half of caps, forfeiture and exits in W2b (15031), not W2c.
- **DV-9** the served per-row allocation and its display in W2d, with their criterion.
- **DV-10** a W0 end-to-end test task (15006).

## Needs a ruling (each drafted in the plan as its lean)

- **NR-1 — where the clip list and the dated exit list persist.** Lean: optional members on the two export events (G1
  moves at W0 and W2c); alternatives: on `SegmentManifestCreated` (outputs in a record of inputs), or the response only
  (an auditor needs a replay to read a past month's clips).
- **NR-2 — cut 5.** Lean: strike it (the cut order becomes 1–4, 6).
- **NR-3 — `ON_REQUEST` has no criterion in r3.1.** Lean: the plan's drafted criteria (from `ADR-043:483-485`) are
  checked at Step 0b and ruled by the `adjudicator`; W2e keeps it as cut 3.
- **NR-4 — the trial's build block may be unevaluable** (S149's M5 "not reconstructable"; the rule reads that as false).
  Lean: report MIXED with the numbers, as the rule says; the alternative is re-reading S149's records first.

## Could not settle from the brief

- Whether any settlement path that sums rows' own days (`VacationSettlementService.cs:1019`, `:1924-1926`;
  `EntitlementBalanceRepository.cs:613`) can run for a year that is still settled. I did not trace their callers; it is
  Step 0b item 3, as instruction 9 asks.
- Whether a test replays a W2-recorded manifest across W3, which would decide whether W3 needs `monthly-norm-v2`
  (Step 0b item 10).
- The publish fan-out's lock ceiling (server configuration), carried from r3.1.

---

# Draft 2 section (planner, 2026-12-01, at `5b557e1e`)

Written: `.claude/plans/PLAN-s150.md` edited in place into draft 2 (1,319 lines; draft 1 backed up in the session
scratchpad before editing). Nothing else edited; nothing committed; no build or test run. Inputs: the adjudication
`.claude/reviews/S150-plan-adjudication-c1.md` (RULED, R1–R13), both cycle-1 reviews, the owner's Q3 = A (relayed by the
Orchestrator) and the R5 trace `.claude/plans/s150/trace-R5-no-employed-day.md` (PROVED).

## Each ruling → its plan lines (draft 2 numbering)

1. **Owner Q3 = A, "Update bookings"** → header "Owner rulings in force" `:16` (an owner ruling, not a told item; the
   remark `EmployeeProfileEndpoints.cs:2224-2235` named for 15003); the summary `:85-100`; Block C's settled-year line
   `:546`; 15003 `:593`; O-1 `:1053` (R13 (6) recorded as Q3 = A, not told); O-4 `:1056`.
2. **R1 (W3 order)** → the W3 wave row `:186`; shared-file row for `WeeklyContext.cs` `:155`; 15073 `:701` (no
   `WeeklyContext` deletion); 15070 `:703` (all four PCS sites); **TASK-15076** `:707` with the grep gate; 15072 depends on
   15076; the `WeeklyContext` census `:798`; the notes table.
3. **R2 (pending absolute, rows kept true)** → 15001 `:589` (the column's meaning, the event's withheld-use and
   pending-after members), 15001-T (round trip moved out); 15003 `:593` (rows rewritten on every route; the one method; the
   created-row rule; the helper's settled branch); 15003-T `:594` (facts 3, 4; M-37); 15004 `:595`; 15004-T `:596` (facts
   1, 2; M-36); shared-file rows `:140`, `:154`; P-5's G1 W0 cell; M-9 … M-11 `:343-345`, M-36, M-37 `:370-371`; AC-0.7
   `:892`, AC-0.12 `:893`; Block C `:546`; Step 0b item A `:1076`.
4. **R3 (the reversal in every mode)** → Block C's SHARED line `:529` and reversal line (the instruction-3 wording);
   15004 `:595`; 15004-T `:596` (supersede and TERMINATION facts; a new shared-wait census fact); AC-0.13 `:894`; M-40;
   the shared-file row for `SettlementReversalService.cs`; BC-11 reworded.
5. **R4 (membership window)** → 15010 `:608`; 15013 `:614`; 15013-T `:615` (the 20 February hire, the mid-month leaver,
   M-20's own fact); 15043 `:660` and its -T (the builder's facts, M-41); 15044 `:662`; 15044-T `:663`; AC-1.6 `:909`;
   AC-2.11 `:925`; P-5's G1 W1 cell.
6. **R5 (maximal runs) and its NOTE** → 15010, 15013, 15043, 15044 (null = on; a stretch only at a change);
   `RegimeOnlyEdit_RefusesNothing`, `NullToExplicitOn_RefusesNothing` in 15044-T; M-38. **The NOTE, via the trace:** 15044
   `:662` now states the proved rule (the stretch comparison skips months with no EMPLOYED day, as the walk does,
   `FlexLedgerOpening.cs:255-258`; the successor is calculated per case 4c `:371` or named if recorded CHAINED `:76-78`;
   the premise "export admits a zero-registration month" marked unverified); 15044-T's pin
   `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`; M-42; AC-2.11. No "(trace pending)" remains.
7. **R6 (DV-5)** → 15023-T `:632` (the census command, the eight helpers); 15022 `:629` (two `tools/` remarks); 15022-T
   `:630` (BC-15's remark); DV-5 `:852` ("the only reader in `src`"); BC-13.
8. **R7 (cut 3 now)** → 15063, 15063-T, 15064 CUT `:690-692` with the five open points; 15011 `:610` (the refusal) and
   15011-T `:611`; 15014 `:616`; 15030 `:641` and M-43; 15051 `:674` (conditional refusal removed); the cut table `:1138`;
   W2e's row `:185` and heading; shared-file rows for `CustomaryDayEndpoints.cs` and `CustomaryDaysEditor.tsx`; O-7's
   ROADMAP row `:1059`; DV-11 `:870`; AC-1.5 `:908`; AC-2.15.
9. **R8 (derivations first)** → 15080a `:718`, 15080b `:719`; P-4 `:252`; the W2d `:184` and W4 `:187` wave rows; CI-W2
   `:989`; O-10, O-13 `:1065`; AC-4.1, AC-4.2.
10. **R9 (direct assertions)** → P-7 item 6 `:320`; M-10 and M-20 rows; CI-M0 and CI-M2 compositions `:380`.
11. **R10 (W2d serial)** → the W2d row `:184`; rule 9 `:134`; 15053, 15054 dependencies.
12. **R11 (NOTEs)** → rule 8 `:131` (the seed applied after `init.sql`); P-5's W3 cell and CI-W3 `:991`; the round trip
    in 15003-T; AC-2.14 `:928` with M-39; P-4 and CI-W4 `:992` (no interim state on master); 15054 `:677` and its -T.
13. **R12** → NR-1, NR-2, NR-4 marked ruled; cut 5 struck (cut table; the allow-list's former entry 6); DV-5 as amended.
14. **R13** → O-1 `:1053`: (7) and (8) told; (6) is owner Q3 = A.
15. **Declined findings** (Fable's two NOTEs) → recorded in § "Step 0b cycle 1 → draft 2" `:1285`; no plan change beyond
    R11's interim sentence.

## Contradictions between a ruling and the code

None that changes a ruling. Three small ones, drafted as the code shows:
- **R6's census count** ("eight Regression readers and two `tools/` remarks") misses two DemoSeed test files:
  `DanishHolidaysTests.cs` and a remark at `AllocatedMonthTests.cs:13` (BC-15; given to 15022-T).
- **R8's ids** `15080a`/`15080b` read as one id, `TASK-15080`, to the close guard (`sprint-close-guard.ps1:737`); the
  ledger gate still passes but cannot tell them apart (BC-16).
- **R13 (6) against the Orchestrator's instruction:** the adjudication lists it as "told, not asked"; the owner has since
  been asked (Q3 = A), so per the Orchestrator it is recorded as an owner ruling and not as a told item (O-1).

Verified, no contradiction: every R1 caller; R2's helper lines (`:2203-2204`, `:2241-2248`, `:2224-2235`), the sum-of-rows
seed and `closedBalance?.Used ?? 0m`; R3's `:445`, `:175`, and bare mode refusing an end-date correction (`:544`, so
"exclusive with an end-date correction" only ever meets reverse-and-supersede); R4's `PeriodCalculationService.cs:1250`;
R5's `init.sql:1032-1041`; R7's `:45` lines; the trace's citations. **R4's own "not verified" premise holds at the code
level:** the HR-facts writer checks only "today or earlier" and "not before the open row"
(`EmployeeHrFactsEndpoints.cs:136-142`, `:209-214`) and reads no employment date, so membership can be dated before hire.

## Needs a ruling (Orchestrator)

- **R12's reading.** I read "NR-1, NR-2, NR-4 … stand. Both lenses confirm them" as the leans being ruled (NR-1 (a),
  NR-2 (a) cut 5 struck, NR-4 (a) report MIXED) and marked them so. If "stand" meant "remain open", those three marks
  revert.
- **The pending figure's starting value.** R2's absolute rule assumes `used` = Σ rows (over the seed's window) when a year
  is settled, so pending starts at 0. The code supports it (`used` moves only with rows: the save's delta,
  `SkemaEndpoints.cs:3224`; the revaluation's delta; a created row's Σ seed), but I did not check SPECIAL_HOLIDAY's
  taking window against the accrual window used elsewhere. Drafted as Step 0b item A for the lenses.
- Nothing else; the R5 trace closed the one open NOTE.

---

# Draft 3 section (planner, 2026-12-01, at `5b557e1e`)

Written: `.claude/plans/PLAN-s150.md` edited in place into draft 3 (1,415 lines; draft 2 backed up in the session
scratchpad first). Nothing else edited; nothing committed; no build or test run. Input: the adjudication
`.claude/reviews/S150-plan-adjudication-c2.md` (RULED, R14–R18, no owner question) and both cycle-2 reviews.

## Each ruling → its plan lines (draft 3 numbering)

1. **R14 (a writer reads its own change)** → Block C's "own writes are read on the transaction" `:564-568`; 15003
   `:621` (the `(conn, tx)` path, the in-hand record, the STOP rule, the hint) and its five added files
   (`DailyNormCalculator.cs`, `ConfigResolutionService.cs`, the three layer repositories); shared-file rows `:162`,
   `:164`, `:165`; 15004 `:623` and **its per-writer table `:628-643`**; 15003-T `:622` (the two local facts); M-44
   `:394`; the notes table; O-1 item (11) `:1100`; O-4's ADR-032 D4 note `:1103`; Step 0b item E `:1123`.
2. **R15 (settled-year audit)** → 15001 `:617` (event content; `TriggeringProfileEventId`); 15003 `:621` (one event per
   group, no `EntitlementBalanceAdjusted`; the remark `SkemaEndpoints.cs:3241-3243`); shared-file row `:154`; 15003-T
   `:622` (per-step assertions; `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted`); AC-0.7 `:939`; M-45 `:395` and CI-M0
   `:398`, `:1033`; O-4's ADR-032 clear-rule note; O-1 item (9).
3. **R16 (five pairs)** → M-26 `:376`, M-28 `:378`, M-38 `:388` (moved to 15013-T, local), M-40 `:390`, M-42 `:392`; 15004-T
   `:624`; 15013-T `:660`; 15043 `:705` (the builder only cuts); 15043-T `:706`; 15044-T `:708`; AC-0.13 `:941`; AC-2.11
   `:972`; CI-M0 `:1033` and CI-M2 `:1037`; the list's closing paragraph `:398`.
4. **R17 (NOTEs)** → Block C's affected set `:558-563`; 15004 `:623`, 15004-T `:624`
   (`Publish_WaitsForACoveredEmployeeWithoutRows`); O-4's performance-register item `:1103`; **15080a → TASK-15080
   `:763`, 15080b → TASK-15082 `:764`** everywhere outside the historical lines (25 lines changed; the renumbering note
   `:767`; BC-16 resolved `:1309`); CI-W4 `:1039`; CI-W2 `:1036` and P-7 item 1 `:325`; the GATE's demo seed `:455`;
   AC-1.2 `:952`; 15072 `:753`; 15050 `:717`; 15003's created-row sentence `:621`.
5. **R18** → O-1 `:1100`, items (9), (10), (11).
6. **The section and the history** → § "Step 0b cycle 2 → draft 3" `:1393`; the revision line `:1413`; Step 0b's cycle-3
   list E–H `:1123`.

## Recounts

- **Task ids:** 50 in all — 44 planned (W0 7 · W1 5 · W2a 4 · W2b 2 · W2c 6 · W2d 5 · W2e 5 · W3 7 · W4 3: 15080,
  15081, 15082), of which 2 CUT (15063, 15064), so **42 live**; plus six fallout ids (15090–15095). Every id is now a
  distinct number to the close guard. **Paired passes:** 29, one CUT (15063-T), **28 live**. Unchanged in number from
  draft 2; only 15080a/15080b were renamed.
- **Mutations:** **45** (M-1 … M-45; M-44 and M-45 new). By where they run: **local 24** (M-1 … M-7, M-14, M-15, M-17,
  M-18, M-20 … M-24, M-31 … M-33, M-35, M-38, M-41, M-43, M-44), **CI-M0 10** (M-8 … M-13, M-36, M-37, M-40, M-45),
  **CI-M2 11** (M-16, M-19, M-25 … M-30, M-34, M-39, M-42). M-38 moved from CI-M2 (Docker) and local (the builder) to
  local only (15013-T).

## Contradictions between a ruling and the code

- **R14's "eleven test fakes of `IAgreementConfigLookup`"**: `git grep` finds nine implementing classes under `tests`
  (listed in BC-17 `:1312`). No effect: the hinted narrow interface leaves them untouched whatever the count.
- Everything else R14–R17 cites was opened and matches (BC-17's "verified" line): the three pool reads and their own
  connections, the request cache, the seam, `TriggeringProfileEventId` (`EntitlementBalanceRevalued.cs:26`), the
  `EntitlementBalanceAdjusted` members (`:10-12`), the remark `SkemaEndpoints.cs:3241-3243`, the save's employee lock
  (`:2489`) and consumption read (`:2692`), and the remark at `AgreementConfigRepository.cs:714`.

## Needs a ruling (Orchestrator)

None. R14 leaves one STOP condition to the briefs, as ruled: if the seam's interval shape does not fit the user edit or
the agreement-code writer, that brief stops rather than reading committed data.

---

# Draft 4 section (planner, 2026-12-01, at `5b557e1e`)

Written: `.claude/plans/PLAN-s150.md` edited in place into draft 4 (1,501 lines; draft 3 backed up in the session
scratchpad first). Nothing else edited; nothing committed; no build or test run. Input: the adjudication
`.claude/reviews/S150-plan-adjudication-c3.md` (RULED, R19–R27, no owner question, with a convergence check) and both
cycle-3 reviews.

## Each ruling → its plan lines (draft 4 numbering)

1. **R19 (the Skema save's in-lock reads)** → Block C's own-writes rule `:582` and Skema line `:592`; 15003 `:645`; the
   per-writer table's Skema row `:665`; 15004-T `:648` (`SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm`); M-47
   `:409`; CI-M0 `:412`, `:1078`; O-1 (13) `:1145`; O-4's ADR-032 D4 note `:1148`.
2. **R20 (four mutation fixes)** → 15003-T `:646` (the sequence fact; the two slimmed facts; the cache fact's HTTP
   context); AC-0.7 `:984`; M-45 `:407` (frozen list = the two event facts); M-11 `:373` and M-40 `:402` (fixtures from a
   Skema save into a YEAR_END-settled year, spec literals; the TERMINATION fact no longer M-40's unique red); 15004-T
   `:648`; AC-0.13 `:986`; 15006 `:650` (its report); the CI-M0 row `:1078` ("frozen after 15006 merges"); M-46 `:408`.
3. **R21 (the audit mapper)** → 15003 `:645` (What and files); shared-file row `:173`; 15003-T `:646` (the mapper fact);
   checklist item 11 `:444` ("new or changed"); O-4 `:1148` (the catalog row).
4. **R22 (coverage)** → 15003 `:645`; shared-file row `:175`; Block C `:573`; 15004 `:647` (calls it for the publish, the
   local profile, the four override writes); 15004-T `:648` (`LockedSet_ContainsEveryEmployeeTheWorklistWriterMatches`).
5. **R23 (user creation)** → Block C `:561` (EXCLUSIVE list), `:573` (affected set), `:597` (creation line); 15004 `:647`
   (the lock, the census of 14, the STOP); 15004-T `:648` (`UserCreation_WaitsFirst_HoldsNothingElse`, the count); the
   per-writer table `:666`; O-1 (12); O-4.
6. **R24 (no pool read)** → Block C `:582`; 15003 `:645` (horizon or overloads, stated in the report); 15003-T `:646`
   (both facts assert no pool call); brief obligation 5 `:803`.
7. **R25 (`UsedDelta`'s reason)** → 15001 `:641`; O-4.
8. **R26 (the rest)** → 15001 `:641` (the deterministic triggering id); Block C `:573` and 15003 `:645` (one statement
   ordered by the hashed key; `EmployeeConsumptionLock.cs` in 15003's files; shared-file row `:172`); the per-writer
   table's user-edit row `:658` (fallback organisation); brief obligation 3.
9. **R27** → O-1 `:1145`, items (12) and (13).
10. **The convergence check** → § "Per-task brief obligations, verified at Step 5a" `:803` (the five obligations and the
    stop rule); the Status row; Step 0b items I–L `:1169`.
11. **The section and the history** → § "Step 0b cycle 3 → draft 4" `:1472`; the revision line `:1498`; the summary
    `:113`; the notes table `:834-835`.

## Recounts

- **Mutations: 47** (M-1 … M-47; M-46 and M-47 new). **Local 25** (M-1 … M-7, M-14, M-15, M-17, M-18, M-20 … M-24,
  M-31 … M-33, M-35, M-38, M-41, M-43, M-44, M-46); **CI-M0 11** (M-8 … M-13, M-36, M-37, M-40, M-45, M-47); **CI-M2 11**
  (M-16, M-19, M-25 … M-30, M-34, M-39, M-42). This matches the adjudication's instruction 7.
- **Task ids:** unchanged — 50 (44 planned, 2 CUT, 42 live; six fallout ids); 29 paired passes, 28 live.

## The five per-task brief obligations (now a named plan section)

1. 15003-T, 15004-T and 15006: per fact, its colour under every CI-M0 mutation, and each mutation's unique red; the
   Orchestrator checks overlap before pushing; lists frozen after 15006 merges.
2. 15004-T: the pending source of each reversal fixture.
3. 15003: the remark at `ConfigResolutionService.cs:80-82` made true; the `Program.cs` registrations counted honestly;
   the transactional entry does not null-guard `tx`, or the narrow interface hides it.
4. 15004: the seam's interval-shape STOP (R14) and the creation-lock STOP (R23).
5. 15003: the horizon-or-overload choice of R24, stated in its report.

Stop rule: a cycle-4 finding in classes 1 to 5 goes into the brief and is not a reason for cycle 5.

## Contradictions between a ruling and the code

None. Opened and matching: `SkemaEndpoints.cs:1576` (pre-lock `ComputeAsync`), `:2489` (the lock), `:2692` (the in-lock
read); `DailyNormCalculator.cs:137`, `:607-616` (the request stretch set; a fresh set when there is no HTTP context, which
is why R20's cache fact needs one), `:204` (`profile.OrgId ?? fallbackOrgId`), `:556-560` (the version-start reads);
`EntitlementBalanceRevaluedAuditMapper.cs:27-36` (the fixed field list); `HrBackdateWorklistRepository.cs:1658`
(`WriteForConfigurationChangeAsync`) and its SQL from `:1003`; `AdminEndpoints.cs:1020` (creation's transaction, no
isolation stated, no pay-inputs lock); `ProjectionBackfillService.cs:581-590` (the rebuild applies `Replacements`, never
replays `used`); `PayrollExportRecordRepository.cs:161-170` (one statement, ordered by the key);
`ConfigResolutionService.cs:80-82` (the remark obligation 3 makes true).

## Needs a ruling (Orchestrator)

None.

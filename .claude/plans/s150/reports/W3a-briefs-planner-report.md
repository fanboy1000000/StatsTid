I wrote seven templates and an assembler, ran it from the repo root (exit 0), and the seven group-A briefs are now in `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\`. All 59 earlier briefs still match their hashes (`sha256sum -c`: 59 OK, exit 0). I edited nothing under `docs/`, the plan, any existing brief, or group B's folder or briefs. I built and tested nothing.

**`REPORT.md` was not saved.** My standing instructions forbid writing report files, as they did for the W2e planner. This message is the report.

**Group B's five briefs were already in the folder when I assembled** (TASK-15072, -T, 15074, -T, 15075). My assembler writes only my seven names, and refuses to overwrite even those unless told to. I hashed group B's files before my final run and checked them after: unchanged.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15073 (`rule-engine`) | 244 | 504 |
| TASK-15073-T | 169 | 375 |
| TASK-15070 (`payroll-integration`) | 291 | 665 |
| TASK-15070-T | 184 | 434 |
| TASK-15071 (`backend-infrastructure`) | 261 | 601 |
| TASK-15071-T | 180 | 422 |
| TASK-15076 (`rule-engine`) | 136 | 304 |

- **Pasted text is checked at both ends.** The first and last line of every pasted range is anchored: 108 in the plan, 12 in r3.1, 12 in `docs/AGENTS.md`. A range with an unchecked end, or an anchor on a blank line, is refused.
- **Live quotes are found by their text, not by line number:** 14 from the sprint log and 24 from other files (the carry file, six ruling files, two task reports, seven register rows, two ADR-043 passages).
- **Guards, both tested:**
  - pointed at the W2e template folder, the assembler refused and wrote nothing;
  - a second run without `--overwrite-own` refused to overwrite.
- **Kept from W2e:** the "Co-Authored-By" refusal, and the `{{CONVENTIONS.md verbatim}}` and `{{KB verbatim: …}}` placeholders for you.

## 2. Brief contradictions (claim · what the code shows · file:line at `11b47f84`)

1. **The plan's lines moved, and it changed without a revision row.**
   - The standing blocks are now `:490-628`: A `:492-557`, B `:559-561`, C `:563-612`, D `:614-617`, G `:619-628`.
   - RETIRE-CHECK is at `:434-436`, the allow-list at `:931-948`, O-8 at `:1177`.
   - Commit `12081f11` edited AC-2.20 (`:1051`) with no "Final + 5" row in the revision history.
2. **The `WeeklyContext` caller list for TASK-15076 is out of date** (`PLAN:791`, `:909-914`).
   - `WeeklyTimelineCore.cs` has one caller left (`:561`), not four.
   - Payroll's sites moved: `PeriodCalculationService.cs:4305`, `:4457`, `:4520`, `:5026`, `:5028` (remarks `:4975`, `:4984`); `RetroactiveCorrectionService.cs:708`.
   - The worklist has 9 hits, not 8. **One caller is new and on no list:** `HrBackdateWorklistRepository.cs:2276`, the customary-day hand-off TASK-15051 added in W2d.
3. **The worklist's week rule (`SettlingMondayAfter`) has more users than the plan's TASK-15071 row names.**
   - The plan counts 4 hits (`PLAN:927`); there are 6.
   - Besides the dated-write reach (`:1508-1510`), the same rule runs in the customs hand-off (`:2273-2276`, `:2404-2413`), and the configuration hand-off shares the same selection.
   - All three are drafted into TASK-15071's contract 1.
4. **"`WeeklyTimelineCore.cs` deleted" (`PLAN:785`).** That file is the live monthly core: TASK-15030 rewrote it in place and its own remark says "keeps its S145 name" (`WeeklyTimelineCore.cs:146-147`). `RuleRegistry.cs:547` calls it, and 32 lines in 18 test files name the class. → Needs a ruling 1.
5. **TASK-15073-T's test list is incomplete** (`PLAN:786`; BC-8 at `:1363-1365`).
   - BC-8 searched for the text "NORM_CHECK_MULTIWEEK". It missed tests that use the constant `MultiWeekRuleId`, or that count the registry's 17 rules: `RuleRegistryClassificationTests.cs:69`, `:122`, `:134` and `RuleRegistryStageBClassificationTests.cs:76-77`.
   - It also missed WP9 (`WeeklyPayrollTests.cs:609-651`, a Docker test). WP9 asserts the norm period the engine reports, which TASK-15073 removes.
6. **Three tasks remove code that tests still name, but only TASK-15041 and TASK-15072 have a grant to delete such test lines.**
   - TASK-15070: the plan deletes `PriorMonthNotApprovedException` (`:917`), which `PriorMonthExportRaceTests.cs:196` and `ReplayFrozenInputsTests.cs:660` name; `PriorMonthToRecheck` (`:128`) and `PeriodNotCalculableException` (two unit tests) are named too.
   - TASK-15073: the multi-week members.
   - TASK-15071: `BackdateWorklistDerivationTests.cs:44-46`, `:499-509`, `:525-557`.
   - → Needs a ruling 2.
7. **Retiring "approve last month first" leaves its reader unused.** `IPriorPeriodApprovalReader`, `ApprovalPeriodPriorPeriodReader` and their registration (Payroll `Program.cs:143`) would have no reader; 32 test files pass it in. → Needs a ruling 3.
8. **`CalculationResultRetiredMemberTests` ("stored payloads still deserialise", `PLAN:788`).** No event or table stores a `CalculationResult` at master; the "payloads" are the engine's and payroll's JSON answers. The test still earns its place; its brief says so honestly.
9. **QUAL-BF-007 cannot close at TASK-15071** (`PLAN:449`, `:1177`).
   - The Monday rule stays for the weekly norm (`WeeklyNormHours`): r3.1 leaves that rule out of scope (REF:263).
   - ADR-043 provisional item 18 (`:751`) says the three central fields are Monday-only "for a different reason, which stage 1 removes"; the weekly norm's rule waits for an expert.
   - So the shortcut at `AgreementConfigRepository.cs:1042` can only narrow. → Needs a ruling 5.
10. **Q7 (b) (`PLAN:787`; ADR-043's table row "a correction names M+1").** The correction code's own remark (`RetroactiveCorrectionService.cs:686-694`) keeps the closing test, which is S146's rule (C4, R-48), not the week rule. Only the Sunday test (`:704-709`) is F1. Drafted as a proposal: the event's members stay.
11. **"`HoursReadStart` goes."** A night shift on the previous month's last day must still be counted in the month its after-midnight hours fall in (ADR-039 D5b; `PeriodCalculationService.cs:1750-1758`). So the hours read must still start the day before the month. Drafted as a proposal.
12. **The ledger rows' code lines moved** (each corrected in the brief).
    - TASK-15070: `:3753-3754` → `:4296-4305`; `:3890`/`:3948` → `:4457`/`:4520`; `:4448-4450` → `:5026-5028`; `:4476-4544` → `:5047-5122`, called at `:1018` and `:1020`, not `:903`; `NormPeriodWeeks` → `:5176`, `:5271`, `:5479`; `PayrollExportService.cs:337-341`/`:669` → `:335-345`/`:697`; `RetroactiveCorrectionService.cs:674` → `:708`.
    - TASK-15071: `:365`/`:431-432` → `:505-511`/`:583-584`; `:571-572` → `:723-724`; `:590-596` → `:742-750`; `:1190-1192` → `:1508-1510`; `ApprovalEndpoints.cs:2155-2168` → `:2175-2195`; `AgreementConfigRepository.cs:1027` → `:1042`.
    - BC-9's `:71` is `:74`.
    - The thresholds census row for `WeeklyTimelineCore.cs` (`PLAN:902`) is already 0 at master.
13. **The carry's line numbers moved** (all re-anchored in the briefs).
    - Of "the 15 remarks", one (TASK-15030's `PeriodCalculationService.cs:5419`) is already rewritten (now `:5665-5671`), so 14 are still false.
    - EE2's name is at `:137` (the carry says `:136`); its citation is at `WeeklyPayrollTests.cs:381-382` (the carry says `:368-369`).
    - R-D60's "week by week" lines map to `:40`, `:922`, `:1830`, `:1839-1841`, `:5324`.
14. **The sprint log says the "week by week" remarks were carried into `w3-carry.md`** (`SPRINT-150.md:5976`), but that file has no entry for them. I drafted them from R-D60 (`d60.md:34`).

## 3. What I verified at master

- **The lock census:** 23 exclusive and 3 shared call sites, as the test pins (`PayInputsLockCensusTests.cs:1524-1525`). No group-A task changes a lock site.
- **RETIRE-CHECK's counts for group A's terms match the plan** except the two above (`SettlingMondayAfter` 6, `WeeklyContext` 20 in `src`).
- **No golden moves in group A.** No golden holds a `CalculationResult`; the `normPeriodWeeks` hits in the goldens are the frozen configuration's, which are TASK-15072-T's.
- **PIN-1 should not move.** Both pinned demo months start on a Monday (1 December 2025, 1 June 2026), so F1's context days never reached them. CI-W3's expected PIN-1 diff stays "none".
- **The worklist change needs no REGEN.** Trigger kinds are free strings in `openapi.json` and `api-types.ts`, and the OpenAPI document carries no code remarks.
- **The recorder race is as described** (`PayrollSegmentRequestWithoutConfigTests.cs:193`, `:211`; `PeriodCalculationService.cs:5352`). The other three recording handlers already lock their lists.
- **A month already sent to payroll cannot be reopened** (`ApprovalEndpoints.cs:2071-2120`). So AC-3.4's "previous month recorded but not approved" needs a record seeded by SQL; the brief drafts it that way.
- **Dates and hand figures:**
  - April 2026 has 19 working days (2, 3 and 6 April are holidays): 140.60 h, or 70.30 h at half time;
  - October 2026 has 22 weekdays and no holiday: 162.80 h;
  - every weekday named in the briefs was checked by script.

## 4. The marker: confirmed, no bump to `monthly-norm-v2`

- **No test replays a manifest recorded by W2's code.** The stored fixtures are the pre-W1 JSON files (read-only checks, no replay), the demo seed's legacy manifests and the goldens (serialisation checks). Every replay test calculates and replays within one run.
- **Pay does not change on replay.** A replay sends its frozen pieces unchanged; the engine reads no day before the month. Only the norm row's total changes, and PIN-1's text does not hold it.
- **The same reasoning was already ruled.** R-5a-139 item 5 (R-D43's precedent) and the cycle-1 adjudicator's decline (`PLAN:1477`) kept the unreleased marker.
- **Group B's change is covered too:** after TASK-15073, no rule reads `NormPeriodWeeks` or the thresholds.
- **One residue:** the marker's own remark says to bump on any arithmetic change (`WeeklyTimelineCore.cs:206-207`). TASK-15073 adds one sentence explaining why it does not (a proposal).

## Needs a ruling (each drafted as its lean)

1. **What happens to the file the live core sits in (TASK-15073).** *Lean (a):* rename it and the class to `MonthlyTimelineCore`, with a rename-only grant on the test references and a comment grant for `DailyNormCalculator.cs:31`. (b) Rename it, and let the test projects fail to compile on the implementer's branch, as W2b allowed TASK-15030; then the implementer cannot run the Unit suite. (c) Keep the name and delete only the weekly parts: cheapest, but the name stays false.
2. **Deleting the test lines that stop compiling (TASK-15073, 15070, 15071).** *Lean:* a deletion-only grant (rename-only for the type under 1a), each line listed for the paired test pass, as TASK-15041 had. *Alternative:* W2b's rule, with the same blind Unit run.
3. **The reader nothing will read after TASK-15070.** *Lean:* delete both reader files, the registration and the constructor parameter. *Alternative:* keep them, ignored, which leaves dead code.
4. **Comment-only grants for remarks the tasks make false, in files outside their rows.**
   - TASK-15073: `DailyNormCalculator.cs:31`.
   - TASK-15070: payroll's `IRecordedHoursReader`, `ProjectionHoursReader`, `IOrganisationHistoryReader` and `HttpRuleClassificationProvider` (which will still say 17 rules when there are 16); SharedKernel's `PlanInputs`, `SplitBehavior`, `MergeStrategy`, `Span` and `RetroactiveCorrectionRequested`.
   - TASK-15071: `BackdateWorklistResponses.cs:14-16` and `BackdateWorklistEndpoints.cs:23-26`, `:271-272`.
   - *Lean:* grant them, comment lines only (R-D44's precedent).
5. **QUAL-BF-007: narrowed, not closed.** *Lean:* narrowed to the weekly norm, as ADR-043 item 18 says. This changes the plan's merge checklist and O-8 wording.

**Drafted as proposals, not questions:**
- **TASK-15073 (the norm row):**
  - the row's norm is the calendar-month norm, summed day by day, holidays out;
  - it counts the same days as today, on or off the flex scheme;
  - each day is reported under its own piece's norm model;
  - `NORM_CHECK_WEEKLY` keeps its classification;
  - days before the month are still accepted and read by nothing.
- **TASK-15070 (payroll):**
  - the hours read starts the day before the month;
  - the history reads start there too;
  - the same-code row starts go with the week check;
  - `PeriodNotCalculableException` is deleted;
  - only the Sunday half of Q7 (b) retires;
  - a replay sends its frozen pieces exactly as recorded.
- **TASK-15071 (the worklist):**
  - every reach covers the change's own dates only;
  - the block mechanism stays, with no id left, so the contract is unchanged;
  - `IsStrictlyInsideMonth` goes with the rule it served.
- **All test passes:** no test may spell a retired term, so a retirement is pinned by what remains (for example the registry's inventory of 16 rules).

## Departures from the W2e shape

1. **Block C is pasted into TASK-15070, 15071 and their test passes.** The plan's Block C list leaves them out, but Block C's own scope sentence covers them: Do 7 lives in the export's transaction, and the start-date hand-off runs inside a transaction that takes the pay-inputs lock.
2. **Each test brief states that RETIRE-CHECK also searches `tests`,** so no test may name a retired term.
3. **"First action" includes a re-anchor step** that names which earlier W3 merges are expected to move lines. None are expected to move group A's code anchors; only test files are shared between passes.
4. **"The machine" replaces W2e's disk note:** 8 vCPU, 32 GB, 170 GB free; at most one extra probe worktree.
5. **Plan text pasted inside a "Rulings" section carries a label.**
6. **The assembler guards against overwriting** (`--overwrite-own`), and the builder warns about any unused quote.
7. **No `REPORT.md`** (see the top).

## Cross-group items (what group B's briefs must agree with)

1. **`AgreementConfigRepository.cs` is edited by TASK-15071 first, then TASK-15072.** TASK-15071 rewrites the Monday-list summary whole (`:727-734`) and narrows the shortcut (`:1042`). That already settles TASK-15072's "remark at `:714`" item, now `:731`. Group B's TASK-15072 brief already checks for this at dispatch.
2. **`CalculationResult.NormPeriodWeeks` belongs to TASK-15070:** the member, the merger and payroll's three lines. Test assertions on the norm period an engine result reports belong to TASK-15073-T (WP9 included). Test configuration fields named `NormPeriodWeeks` belong to TASK-15072-T.
3. **The engine's `NormPeriodWeeks` row belongs to TASK-15073.** After it, nothing in the engine reads `AgreementRuleConfig.NormPeriodWeeks` or `ValidNormPeriodWeeks`, so TASK-15072 deletes them without touching the engine.
4. **`PRIOR_MONTH_REOPENED`:** TASK-15071 retires the kind and its writer; TASK-15075 removes the screen label (`WorklistList.tsx:104`) and its test.
   - After TASK-15071, nothing produces `QUAL-209` and `recalcBlockedBy` is always empty. The screen's `QUAL-209` text (`:117-121`) and remark (`:47-48`) then describe nothing; group B's TASK-15075 asks a ruling on it (its Needs a ruling 6).
5. **Shared test files, in this order:**
   - `ConfigDateValidationTests`: TASK-15071-T (arm 2) before TASK-15072-T (its norm-period arms);
   - `WeeklyPayrollTests`: TASK-15073-T retires WP9, which also removes the stale citation at `:611` from the carry; TASK-15070-T moves EE2's citation;
   - `NormCheckRuleTests`, `RegressionTests`, `Sprint11Tests`: the norm-row assertions are TASK-15073-T's, the configuration fields TASK-15072-T's.
6. **The rename, if ruled (a), reaches group B:** TASK-15072 and TASK-15075 re-anchor on `MonthlyTimelineCore`. The Orchestrator's weekly pipeline calls `NORM_CHECK_37H` (`WeeklyCalculationPipeline.cs:98-101`) and gets the month norm until TASK-15074 retires it, or for good if cut 6 is taken.
7. **`w3-carry.md` lines that are group B's:** lines 8-16 (the facts that vary `normPeriodWeeks`, TASK-15072-T), 17-19 (the stale citation, now moot through WP9's retirement; the free-text key in `Sprint6SecurityTests` and `Sprint7ApprovalTests`) and 20 (QUAL-290: no W3 action).
8. **For the Orchestrator at O-8 (registers):**
   - HRP-024 and QUAL-213 at TASK-15070's merge;
   - HRP-001b, QUAL-209, 210 and 212 at TASK-15071's;
   - QUAL-BF-007 narrowed (Needs a ruling 5);
   - HRP-003's paragraphs on the week rules, and HRP-001's sentences on next-month flagging, become false;
   - ADR-043's "What it retires" table cites S147 line numbers.
   - **Two recorded windows:**
     - from TASK-15073's merge to TASK-15070's, payroll still sends context pieces the engine ignores;
     - from TASK-15070's merge to TASK-15071's, the worklist still blocks a mid-week agreement change that payroll now pays, and the reopen hook still writes rows with Do 7 gone.

Files are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\w3abriefs\`:
- assemble.js
- build-assembler.js, the helper that froze the anchors and quote specs
- tpl\TASK-15073.md (and the six other templates beside it)

The assembled briefs are in `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\`:
- TASK-15073.md and TASK-15073-T.md
- TASK-15070.md and TASK-15070-T.md
- TASK-15071.md and TASK-15071-T.md
- TASK-15076.md

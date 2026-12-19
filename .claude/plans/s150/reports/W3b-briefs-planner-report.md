I wrote five templates, a build helper and an assembler, then ran the assembler from the repo root (exit 0). The five group-B briefs are in `.claude/plans/s150/`. All 59 earlier briefs match the hashes taken before I started (`sha256sum -c`: 59 OK, exit 0). I edited nothing under `docs/`, the plan, any existing brief or group A's folder, and I built and tested nothing.

`REPORT.md` was not saved: my standing instructions forbid report files, so this message is the report.

**Master moved during the run**, from `11b47f84` to `61262e49`. That commit only records group A's and group B's dispatch in the sprint log (+12 lines) and changes no code. I cite `11b47f84`'s lines. Group B dispatches after group A merges, so every brief starts with a "Re-anchor at your dispatch master" section that lists which anchors group A will move.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15072 | 257 | 596 |
| TASK-15072-T | 296 | 689 |
| TASK-15075 | 186 | 377 |
| TASK-15074 | 192 | 360 |
| TASK-15074-T | 158 | 333 |

- **Anchors:** both ends of every quoted range are checked: 90 in the plan, 16 in r3.1 and 8 in `docs/AGENTS.md`. A range nobody anchored is refused, and so is a blank anchor line. Output is all-or-nothing.
- **Quotes found by their text:** 11 from the sprint log and 15 from other live files: the carry file, d52, r5a135, d72, the register rows QUAL-290, QUAL-262, QUAL-209 and HRP-001b, two ADR-043 passages and two `init.sql` blocks.
- **The folder guard works:** pointed at W2e's template folder, the assembler refused and wrote nothing.

## 2. Brief contradictions (claim · what the code shows · file:line at `11b47f84`)

1. **The shared-file table, `PLAN:168`**, gives 15072 "the first two files" of the endpoints row, which are `AdminEndpoints.cs` and `PositionOverrideEndpoints.cs`. `AdminEndpoints.cs` names none of the three settings. The hits are in `AgreementConfigEndpoints.cs` (26 lines) and `PositionOverrideEndpoints.cs` (11 lines).
2. **Line numbers that moved:**
   - The remark at `AgreementConfigRepository.cs:714` (`PLAN:179`, `:792`) and the carry's `:734` are one summary, now at `:727-734`. It names `WeeklyTimelineCore` at `:731` and gives a reason for `HasOvertime` / `HasMerarbejde` that is no longer true at `:730-731`.
   - The QUAL-BF-007 shortcut is at `:1042`, not `:1027`.
3. **More moved lines in the plan's census:**
   - the thresholds in `ConfigResolutionService.cs` are at `:314-315` (not `:260-261`), and its norm-period line is `:324`;
   - in `AgreementRuleConfig.cs` the thresholds are at `:43-44` (not `:42-43`), `ValidNormPeriodWeeks` at `:7-15` and `NormPeriodWeeks` at `:60-61`;
   - `PositionOverrideConfigs.cs:90-91` (not `:92-93`);
   - in `init.sql`, `norm_period_weeks` is at `:1498`, `:1702`, `:1740` (not `:1504`, `:1710`, `:1749`); the thresholds are at `:1504-1505`; the ten agreement seeds span `:1619-1676` and the override seeds `:1763-1777`;
   - the threshold validation in `AgreementConfigEndpoints.cs` is at `:1006-1009` (not `:970-973`).
4. **One census row is already done:** the threshold row for `WeeklyTimelineCore.cs` (`PLAN:902`) has no hit at master. TASK-15030 took it in W2b.
5. **The counts moved:**
   - `NormPeriodWeeks` in `src`: the plan says 23 files; master has 18. W2c took the five role-override files, so the plan's "W2c took the role-override row" is true. Master has 91 lines; 15072's 13 files hold 69 of them.
   - Tests: 45 files and 192 lines for the norm period (the plan says 41 and 154); 24 files and 57 lines for the thresholds (the plan says 21 and 51).
   - `init.sql`: 16 norm-period lines, not 17; W2c took `:2691`.
   - The frontend counts hold.
6. **The carry's line numbers:**
   - `PayInputsLockCensusTests.cs:1082-1091` holds no norm period now. The norm period is at `:402`, `:418`, `:1264` and `:1303-1312`, and the facts also use the seeded override through `:1314-1320`.
   - `ConfigDateValidationTests.cs:448` is now `:449-451`; "the arm near `:548`" is `:550` and `:557`.
7. **`WeeklyPayrollTests.cs:611` cites `PositionOverrideConfigs.cs:27-36`.** The DEPARTMENT_HEAD entries are at `:25-32`, and `:34-42` is RESEARCHER. `SplitMonthPayrollTests.cs:233-234` cites the same range and says DEPARTMENT_HEAD is "the only position with an override", which is already false.
8. **P-6 says PIN-2 stays "unchanged and green throughout" (`PLAN:332-334`), but the ledger retires AC's four overrides.** PIN-2 asserts that the compiled override table is not empty (`ConfigSeedParityTests.cs:73`), and those four are the table's only entries (`PositionOverrideConfigs.cs:24-42`). → Ruling 1.
9. **No ledger row names the tests that read the four seeded overrides:**
   - `PayInputsLockCensusTests` `:417-470`;
   - `QuotaUseWriterCensusTests` `:311-380`, through `QuotaUseWriterTestBase.cs:281-287`;
   - the seed loop in `S118PositionOverrideSpecRuntimeTests`, `:116-124`.
10. **15074's row is incomplete:**
    - The control loop uses the pipeline at more than `:12-19`: also `:25`, `:54-58`, `:101-127` and `:214`. `OrchestratorScopeHelpers.cs` (`:46-50`, `:110`) and `OutputValidator.cs` (`:29`, `:47-51`) are missing too.
    - The QUAL-262 site is `WeeklyCalculationPipeline.cs:95`, not `:93`; the register row says `:93` as well.
11. **15074-T's row names only the smoke fact and `WeeklyCalculationPipelineFetchFailureTests`.** Master also has `WeeklyPipelineOnCoreTests` (which builds the pipeline), the allow-list facts (`OrchestratorScopeEnforcementTests`), the two read-gate classes (`OrchestratorReadAccessTests` and `OrchestratorTaskReadAuthorizationTests`) and four test docstrings.
12. **15074's grant is `src/Orchestrator/**` only.** The retirement makes seven remarks outside it false: `CentralAgreementConfigs.cs:10-11`, `ConfigResolutionService.cs:13-15`, `EvaluateAbsenceRequest.cs:16-19`, `AbsenceRule.cs:45-46` and `:75-78`, `RuleRegistry.cs:378-380`, `TimeEndpoints.cs:70-71`, `RuleEngineHeaderForwardingHandler.cs:16-18`. It also stops two Unit test files compiling. → Rulings 3 and 4.
13. **15075's row names only the `PRIOR_MONTH_REOPENED` label.** `WorklistList.tsx` also holds the `QUAL-209` block reason (`:47-55`, `:116-123`, test `:306-330`). Once 15071 retires that block, the label describes nothing. → Ruling 6.
14. **No ledger row covers `frontend/src/types.ts:26-35`**, a hand-written `WeeklyCalculationResult` that nothing imports. → Ruling 7.
15. **A small records point:** the plan's "Final + 4" was edited again at `12081f11` (AC-2.20's "verified by" column) without a revision-history row. It has no effect on W3.

No claim about required behaviour was contradicted.

## 3. What I verified at master

- **The lock census is 23 exclusive and 3 shared.** `git grep` finds exactly that, and the census test asserts it (`PayInputsLockCensusTests.cs:1524-1525`).
- **The RETIRE-CHECK regex prints 637 lines in 117 files.** Each file belongs to one owner (the full list is in `census-out.txt` in the scratch folder):
  - **15072:** 14 files (13 in `src`, plus `init.sql`).
  - **15072-T:** 35 files, including G1, G4 and PIN-2 (`ConfigSeedParityTests`).
  - **15075:** 18 `frontend/src` files.
  - **15073:** 4 files; **15073-T:** 7, including the comment at `RegressionTests.cs:67-69`.
  - **15070:** 9 files; **15070-T:** 11, including WP9 in `WeeklyPayrollTests`.
  - **15071:** 4 files; **15071-T:** 4.
  - **15076:** 2 files.
  - **Allow-list:** 9 files: entry 1 (1 file), entry 3 (3), entry 4 (1), entry 6 (2) and entry 7 (2).
  - `PriorMonthExportRaceTests` and `ReplayFrozenInputsTests` hold hits for both 15070-T and 15071-T.
- **What W2c, 15070 and 15073 already take, or will take, from the censuses:**
  - **W2c (done):** the five role-override files and `init.sql:2691`.
  - **15070:** `CalculationResult.cs:12`, `CalculationResultMerger.cs:91`, `:142`, and three `PeriodCalculationService.cs` lines (`:5176`, `:5271`, `:5479`).
  - **15073:** `NormCheckRule.cs` (8 lines), `WeeklyTimelineCore.cs` (8 lines) and the remark at `DayNorm.cs:14`.
- **No payslip moves (PIN-1's expected difference stays "none"):**
  - after 15073, nothing in pay reads the norm period or the thresholds;
  - the four AC overrides set only the norm period;
  - the pay-inputs recheck serialises both sides in the current shape (`PeriodCalculationService.cs:2463-2478`), so removed members cause no false difference;
  - the marker stays `monthly-norm-v1`.
- **Stored payloads still read:**
  - No `src` file sets an unmapped-member policy, so stored payloads holding the removed members still deserialise.
  - The two frozen PreWaveOne facts read real stored bytes that hold `normPeriodWeeks` and both thresholds, and neither fact asserts them (`PlanInputsStageOneMembersTests.cs:365-381`).
- **The goldens and events:**
  - In G1, only `SegmentManifestCreated` holds the three members (`:159`); in G4, its two lines do.
  - No config or override event carries them, so there is no catalog row to write.
- **The data:** the demo seed and `tools/` hold none of the three columns, so no DemoSeed task is needed.
- **QUAL-290:** 15072 does not reuse the migrator. Neither the migrator nor the legacy-key map names the three members, so no action is needed.
- **The weekly pipeline:**
  - The existing allow-list gate already refuses an unlisted task type with 403, naming it in the body (`OrchestratorScopeHelpers.cs:161-172`), before anything is stored (`Program.cs:63-68`).
  - After 15074, `/api/rules/evaluate-flex` and the engine's absence path with neither config nor entries have no caller in the repository.
  - The frontend never calls the Orchestrator or `GET /api/absences`.
- **Smoke stays at 10:** 9 facts in `SmokeTests.cs` and 1 in `PayrollCalcAuditSmokeTests.cs`.
- **Open owner questions:** no group-B brief touches the HR-facts routes. Only 15074 and 15074-T touch a departed person's rule (the read gate for a task whose subject has left, SEC-021), and both keep that rule unchanged.

## Needs a ruling (each drafted as its lean)

1. **PIN-2 versus retiring AC's four overrides.**
   - *Lean:* keep the compiled override table, now empty. 15072-T re-pins PIN-2's position check to "the code and the reseeded database both hold no override", and P-6 gets a Final + 5 amendment. PIN-2 keeps checking that seeds and code agree.
   - *Alternatives:* delete the compiled-override layer entirely, which is larger and runs into the Orchestrator's dispatcher; or keep four overrides that set nothing, which contradicts "retire".
2. **Allow-list entry 7.**
   - *Lean:* 15072-T renames the arbitrary `maxFlexBalance` key in `Sprint6SecurityTests` and `Sprint7ApprovalTests` to a live key, and the entry is removed. A shorter allow-list is easier to read honestly.
   - *Alternative:* keep both files allow-listed, with no test edit.
3. **15074's remark-only grants** for the seven remarks of contradiction 12.
   - *Lean:* grant, comment lines only. This sprint gave TASK-15061 and TASK-15091 the same kind of grant.
4. **15074's compile-breaking test deletion.**
   - *Lean:* grant 15074 the deletion of `WeeklyCalculationPipelineFetchFailureTests.cs` and `WeeklyPipelineOnCoreTests.cs`, following TASK-15041's precedent. Without it, 15074's own build gate fails.
5. **What only the pipeline used:** `/api/rules/evaluate-flex`, the engine's absence path with neither config nor entries, and the Backend's `GET /api/absences/{id}`.
   - *Lean:* leave them, make the remarks true, and register one Low QUAL row.
   - *Alternative:* a `rule-engine` fallout task in W3. No `rule-engine` fallout id is left (15090, 15091 and 15094 are used; 15092 and 15093 belong to other roles).
6. **15075 and the `QUAL-209` block reason.**
   - *Lean:* drafted in two branches. If 15071 keeps `recalcBlockedBy` in the contract, remove the `QUAL-209` arm and re-point the blocked-row test at a neutral id. If 15071 removes the field, remove the blocked notice too.
7. **The dead interface in `frontend/src/types.ts`.**
   - *Lean:* grant 15075 its deletion. It is unused whether or not cut 6 is taken.
8. **`ConfigDateValidationTests` arm 4 (confirmation only).** The carry says "re-pin on `WeeklyNormHours`, Mondays". Once the norm period goes, no override field outside the Monday rule is left, so the step's original subject disappears.
   - *Lean:* as drafted: re-pin it as the Monday positive control.

**Drafted as proposals, not questions:**
- the override-versions seed goes with the four override seeds;
- the task type is refused through the existing allow-list (403, the body names it);
- the weekly arm of the Orchestrator's read path goes, so a stored weekly task is readable only by GlobalAdmin (this narrows access and widens none);
- facts that varied a threshold are treated like those that varied the norm period, re-pinned and never deletion-only;
- the PreWaveOne facts are named as the proof that stored data still reads;
- there is no DemoSeed task and no marker change.

## Departures from the W2e shape

1. The standing blocks are re-anchored at Final + 4: Block A starts at `:492` and Block G ends at `:628` (W2e used `:488-624`).
2. Every brief has a "Re-anchor at your dispatch master" section.
3. 15072-T pastes Block C whole, because it edits lock-census and re-derivation facts. Block C's header does not list it.
4. Plan pastes that would start with a `##` heading begin below it (the censuses at `:878`, the cut order at `:1285`).
5. The assembler is stricter: it refuses any extra file in the template folder and any commit instruction that names a model. The build helper refuses a quote specification that no template uses.
6. Some sources are pasted in full: register rows, ADR-043 D1 and D4 (into 15072-T and 15075, which lack ADR-043 in their KB lists), and two `init.sql` blocks.

## Cross-group items (what group A's briefs must agree with)

1. **15072 assumes the engine has stopped reading `AgreementRuleConfig.NormPeriodWeeks` and `ValidNormPeriodWeeks` once 15073 merges.** 15072's brief STOPs if any engine read survives.
2. **`AgreementConfigRepository.cs:727-734`:** 15071 changes the Monday list that this summary describes, so it should rewrite the summary, including the `WeeklyTimelineCore` mention and the false reason. 15072 only fixes leftovers.
3. **`ConfigDateValidationTests`:** 15071-T owns arm 2 and merges first. 15072-T owns arms 3 and 4, the predecessor override arm and the omitted-date threshold.
4. **Configuration-member test uses that group A's passes keep fall to group B.** Examples: `NormCheckRuleTests.cs:27-39` and `ValidNormPeriodWeeks_IsExactlyTheDomainSet` (`NormPeriodWeeksConstantTests.cs:64-68`). Whatever survives becomes 15072's deletion-only edit and 15072-T's re-pin. Better that group A retires them with the multi-week facts.
5. **WP9 (`WeeklyPayrollTests.cs:610-651`) and its citation at `:611` are 15070-T's.** 15072-T only catches leftovers.
6. **Group A owns these carries:**
   - CI-M2's recorder race → 15070-T, as the sprint log names it;
   - R-D86's docstring at `CustomaryDayWorklistTests.cs:322` → 15071-T is the lean;
   - the "week by week" remarks, the 15 false remarks and the marker example values → 15070, 15071 and 15076;
   - `RegressionTests.cs:67-69` → 15073-T.
7. **15075's `QUAL-209` branch depends on 15071's contract choice for `recalcBlockedBy`.** If 15071 removes the field, master's TypeScript check stays red until 15075, because group A has no `ux` task. 15071's brief should state its choice.
8. **RETIRE-CHECK at each W3 GATE:** a hit owned by a later W3 task is classified, not failed. Only after the field stack merges must it print only the allow-list. Both groups' briefs should state the same rule.
9. **One false comment, for one wave:** 15073 makes the remark at `AgreementRuleConfig.cs:7-14` false ("the engine falls back to a 1-week norm"), but that file is outside 15073's files. The remark stays false until 15072 removes the member and the remark together.
10. **15074 must re-anchor its remark grants after 15073**, which edits `RuleRegistry.cs`.

Scratch files are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\w3bbriefs\`:
- assemble.js
- build-assembler.js
- tpl\TASK-15072.md (and the four other templates beside it)
- census-out.txt (the RETIRE-CHECK hit list behind section 3's per-owner counts)
- hashcheck.txt (the `sha256sum -c` output)

The assembled briefs are in `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\`:
- TASK-15072.md and TASK-15072-T.md
- TASK-15075.md
- TASK-15074.md and TASK-15074-T.md

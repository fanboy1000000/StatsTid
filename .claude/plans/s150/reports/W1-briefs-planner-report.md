W1-BRIEFS-PLANNER-REPORT

*Saved verbatim by the Orchestrator on 2026-12-02, from the `planner`'s (Opus 5.5) final message. The harness refused the report file the planner was asked to write in the scratchpad, so its report came back as its final message.*

I've written the nine wave-1 templates and the assembler. The assembler exited 0 and wrote the nine assembled briefs into `.claude/plans/s150/`; the W0 briefs are untouched. **REPORT.md was not written:** the harness refuses report files from a subagent, so the report is below.

The templates, the assembler and the assembled briefs are listed with their full paths at the end.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15010 | 177 | 378 |
| TASK-15010-T | 123 | 298 |
| TASK-15011 | 189 | 438 |
| TASK-15011-T | 179 | 439 |
| TASK-15012 | 185 | 417 |
| TASK-15012-T | 191 | 449 |
| TASK-15013 | 163 | 354 |
| TASK-15013-T | 166 | 365 |
| TASK-15014 | 143 | 308 |

The assembler ran from the repo root with exit 0 and printed one line per file (all nine listed, 24.8–42.2 KB each).
- **Anchors:** every cited range in the plan, r3.1 and AGENTS.md is anchored on at least its first line.
- **Sprint-log quotes:** each one is found by its own first line and checked on its last, on every run.
- **Placeholders:** `{{CONVENTIONS.md verbatim}}` and the KB placeholders are left for you. All 21 KB paths in the W1 ledger resolve.

## 2. Brief contradictions (the plan's W1 text against the code at master)

**Line numbers wave 0 moved** (drafted with master's lines; no requirement changes):
1. **Profile overlay.** `ConfigResolutionService.ApplyProfileOverlay` is cited at `:202-281`; it is now `ConfigResolutionService.cs:236-331`, because TASK-15003 added the `(conn, tx)` path above it.
2. **The recheck.** It is cited at `PeriodCalculationService.cs:1935-1945` (REF:169 `:1945`, ledger `:760` `:1944`). It is now `RecheckPayInputsUnderLockAsync` `:1884-1929` and `EnsurePayInputsUnchanged` `:1941-1960`.
3. **Employed-only pieces.** Cited at `:1250`; now `:1252-1253`.
4. **Payroll `Program.cs:146`.** That line is inside the comment block `:144-148`; the registration is `:149`. The file is unchanged since `5b557e1e`, so this was already off at plan time.
5. **Worklist repository.** The shared-file row's lines are stale: `WriteForSkippedSettledYearsAsync` is `:1551`, `WriteForConfigurationChangeAsync` `:1745-1798`, `GetCoveredEmployeesAsync` `:1800-1865`, and the SQL `:1048-1081`. The settled-year upsert's append (the sprint log says `:1100`) is now `:1105`. No W1 row depends on these, but W2e and W3 will need fresh lines.

**Claims about the existing code:**
6. **"Refuses `ON_REQUEST` on create and update."** There is no update route. The routes are create, withdraw and reinstate (`CustomaryDayEndpoints.cs:73-312`), and reinstate copies the withdrawn row's paid mode (`:277-289`). I drafted it as "create and reinstate" and kept the contract test name.
7. **"The `PostgresOrganisationHistoryReader` precedent" for TASK-15013.** That precedent never runs silently without its reader (`PeriodCalculationService.cs:503-512`). 22 test files construct `PeriodCalculationService` directly, so every fixture that plans or calculates without the two new readers will throw. TASK-15013-T's row counts no fixture edits.
8. **"Each omitted when null."** Only the event serializer omits nulls (`EventSerializer.cs:13`). Payroll's `JsonOptions` (`:327-332`) and `EngineRequestOptions` (`:340-343`) write `null`. TASK-15010 is asked to state its mechanism for each writer.

**Existing pins wave 1 inverts that no `-T` row names** (all drafted into the briefs):
9. `EmployeeHrFactsTests.Edit_CreatesNoPayrollBoundary` (`EmployeeHrFactsTests.cs:521-574`): its 16 March supersede sets `onFlexScheme=false` (`:556-557`). That becomes a planner boundary after TASK-15013, so `:570` goes red. TASK-15013-T re-pins it.
10. `EmployeeHrFactsTests.FutureDate_400_NothingWritten` (`:580-599`) is inverted by P-10. TASK-15012-T re-pins it.
11. The static lock census (`PayInputsLockCensusTests.cs:1009-1091`) is non-Docker. It goes red at TASK-15011's and TASK-15012's own local gates, so each brief lists it as an expected red.

**The plan disagrees with itself:**
12. The never-extras row `:846`, shared by 15011 and 15012, says "exported months and settled years". TASK-15012's ledger row `:685` and R2 say exported months only. I drafted it per the ledger row.
13. The wave table `:207` stacks TASK-15014 on 15012's REGEN tip; the ledger `:689` says "15011, 15012 merged (REGEN)". I drafted the stack.

**Verified, no contradiction:**
- The lock census is 14 exclusive and 3 shared at master.
- `EmployeeHrFactsEndpoints.cs:137`, `:209-214` and `:225-237` are unchanged.
- `PaidModes` `:45` and `MODE_OPTIONS` `:43-46` are where the plan says.
- `init.sql:923-942`, `:995` and `:1032-1046` are unchanged.
- The demo holds one HR-facts row per user from 0001-01-01, so no demo month gains a boundary and P-1 holds.
- The membership boundary needs no `PeriodPlanner.cs` edit: the transfer precedent shows how (`PeriodCalculationService.cs:2349-2360`).

**QUAL-289 (one change shown as two worklist lines).** Neither W1 writer adds a second trigger per change. The customs writer uses the date path only, because it re-derives nothing until TASK-15051; the HR-facts writer lists exported months only. The pattern comes back in W2d with TASK-15051's re-derivation and its skip-path report, so it is worth a line in that brief.

**CI-M2 risk.** The plan says the code M-16 and M-19 mutate is "unchanged since W1" (`:413`). TASK-15061 (W2e, `:760`) and TASK-15043 (W2c) both edit `PeriodCalculationService.cs`, including near the recheck M-19 targets, so its patch may need re-making. The `-T` briefs ask for the smallest patch with its function named.

## 3. Needs a ruling (each with my lean)

1. **The two audit tables' action CHECKs** (`init.sql:1016`, `:1052`) would make the void and replace audit rows fail with a 500. **Lean:** let TASK-15010 widen both; they mirror the action vocabulary it already widens. The brief currently says you rule at dispatch.
2. **`BackdateWorklistRowCreated.cs:51`** (the trigger-kind list) needs the two new kinds and is in no W1 file list. **Lean:** give it to TASK-15010 as a remark-only edit; TASK-15001 did the same for `SKEMA_SAVE`.
3. **Labels for TASK-15011 and 15012.** The ledger gives none. **Lean:** `Backend + Infrastructure (cross-domain authorized)`, as TASK-15003 and 15004 used.
4. **TASK-15013's readers** (item 7). **Lean:** keep them never silent, and let TASK-15013-T add the readers to the fixtures. A silently missing membership reader would make the pay result wrong from W2c with no error.
5. **"Update" means reinstate** (item 6). **Lean:** yes.
6. **TASK-15014's base** (item 13). **Lean:** stacked on 15012's REGEN tip.
7. **A direct unit test for the customs precedence function.** No ledger row names one. **Lean:** TASK-15010-T adds it.
8. **The membership timeline's ledger start** inside the pay-inputs recheck (which reads no ledger records, `:1902-1907`) and for an untracked month. **Lean:** the recheck re-reads the ledger records on its own connection, and the window is `[min(S, M).start, M.end+1]`, as `WindowsReadRange` does (`FlexLedgerOpening.cs:149-156`).
9. **The HR-facts reach has no stated upper end.** **Lean:** open-ended, clipped at the current month.
10. **Remarks made false by W1, in no W1 file list:**
    - `EmployeeHrFactsResolver.cs:9-10` and `init.sql:983`. **Lean:** you fix both at TASK-15013's merge.
    - Seed and emitter comments: `99-demo-seed.sql:7298`, `:7327` and `SqlEmitter.cs:202`, `:230`. **Lean:** leave to TASK-15022.
    - DemoSeed golden: `golden-legacy-smoke.sql:157`, `:174`. **Lean:** leave to TASK-15045.
11. **Settled years for HR facts** (item 12). **Lean:** exported months only.

## 4. Departures from the W0 shape

1. **A new `@@LOG:<key>@@` macro** quotes the sprint log, found by text rather than line number, because its handoff block is rewritten at every gate. It quotes:
   - ruling G1-R (in TASK-15010-T, as required);
   - rulings M-ID and R-5a-29, and the CI-M0 lesson;
   - the two-trigger design and R-5a-47;
   - R-5a-54 and QUAL-289.
2. **The assembler refuses a template folder** that does not hold exactly the nine W1 templates, so it cannot overwrite a W0 brief.
3. **Each status row names the sha the code was read at** (`0f384977` / `64578f4d`).
4. **Baselines are wave 0's gate counts** (Unit 1973, DemoSeed 180, Regression without Docker 186, vitest 1437), not S149's.
5. **No "Brief obligations" section:** none names a W1 task. The `-T` briefs instead carry the CI-M0 colour-table obligation. It covers each Docker mutation's setup path and assertion path, its unique red, and which other CI-M2 mutations could touch the same path. The W2 CI-M2 rows are pasted for that.
6. **The golden check includes `DrawFingerprintTests.cs`**, as the plan's checklist item does (`:426`).
7. **TASK-15014 has no never-extras row** in the plan; the brief says the plan is silent.

Files:
- `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\a53199d4-d7a2-4817-b112-717c0da76e21\scratchpad\w1briefs\assemble.js`
- `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\a53199d4-d7a2-4817-b112-717c0da76e21\scratchpad\w1briefs\tpl\TASK-15010.md` (and the eight other templates beside it)
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\TASK-15010.md`, `TASK-15010-T.md`, `TASK-15011.md`, `TASK-15011-T.md`, `TASK-15012.md`, `TASK-15012-T.md`, `TASK-15013.md`, `TASK-15013-T.md`, `TASK-15014.md`

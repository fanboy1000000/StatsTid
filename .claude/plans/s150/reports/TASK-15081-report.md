TASK-15081-REPORT

All five scenarios came out as derived by hand, so there is no STOP and no product finding. The class is `tests/StatsTid.Tests.Regression/PayPin/PinWideningFixtureTests.cs`, with five facts (the no-cap institution is a theory with two rows). It is committed as `1203270f` on the worktree branch, one file. Every fact passes on the local PostgreSQL cluster at my tip, and each is red under at least one product mutation. The class is Docker-gated, so it stays CI-pending until CI-W4.

## First action
- HEAD at start was `5b557e1e`. My branch had no commits, so I ran `git reset --hard 15c37767`.
- `git diff --stat 975d17d6 15c37767 -- src tests` printed nothing, as R-D116 says.

## AC-4.3, fact by fact
Every fact is kind R. Its docstring holds the hand derivation, repeated in outline below, plus its red conditions. Each fact asserts these things, none read from a run:
- the calculation answer and the stored record, field by field, against one hand-written `Flex`;
- the multiset of (time type, hours, wage type) over the export lines, every line `OK26` with amount equal to hours;
- the dated exit list, on the answer and on the event;
- the clip list;
- `AssertMirrors(record, ExportEventAsync)` for every month (W4-8).

Wage types are written by hand from `docs/references/danish-agreements.md`: `NORMAL_HOURS` SLS_0110, `SICK_DAY` SLS_0540, `VACATION` SLS_0510.

| Fact | Hand derivation | Local result |
|---|---|---|
| `ChainedHkMonths_MayForfeitsAboveTheCap_JuneChainsAndCreditsTheSickDay` | **May:** norm 19 × 7.40 = 140.60. Worked 15 × 7.40 + 4 × 10.40 = 152.60. Delta +12.00 against cap 10.00: `FORFEITED`, removed 2.00, closing 10.00 (`LEDGER_START`). 19 `NORMAL_HOURS` lines.<br>**June:** norm 162.80. Worked 20 × 7.40 + 5.40 = 153.40. Sick day credited 7.40. Delta −2.00. `CHAINED` 10.00, `WITHIN_CAP`, closing 8.00. 21 `NORMAL_HOURS` lines + 1 `SICK_DAY` 7.40. | green |
| `LeaverAboveTheCap_CapTestThenExit_ClosesAtZero` | Norm 13 × 7.40 = 96.20. Worked 102.20, delta +6.00. Opening 8.00 `CHAINED`, balance 14.00. The cap test removes 4.00 (`FORFEITED`), the exit forfeits 10.00, closing 0. Exit list (2026-06-17, LEAVER, +10.00). | green |
| `LeaverWithNoCap_NegativeBalance_DeficitRecordedNotDeducted` | Norm 74.00, worked 72.00. Opening −3.00, balance −5.00. `NO_CAP_CONFIGURED`, forfeited 0, deficit 5.00, closing 0. Exit list (2026-06-12, LEAVER, −5.00). | green |
| `InstitutionWithNoCap_AboveTheRetiredCentralCap_NothingForfeited` (theory: no profile / profile saved with no flex setting) | Norm 162.80, worked 167.80, delta +5.00. Opening 98.00 → closing 103.00, `NO_CAP_CONFIGURED`, removed 0. | green, both rows |
| `Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly` | Planned 7.00, norm 154.00, worked 136.00. Credited 7.00 + 4.00 + 7.00 = 18.00, so delta 0 and closing 0.00. Clip list: 8 June `SICK_DAY` 7.40→7.00, 9 June `SICK_DAY` 4.40→4.00, 10 June `VACATION` 7.40→7.00 (W4-7). 20 `NORMAL_HOURS` lines + `SICK_DAY` 7.00, `SICK_DAY` 4.00, `VACATION` 7.00. | green |

Set-up runs in the W4-6 order: profile writer first, then the seeded ledger month, hours, absences and approvals. The `VACATION` row was accepted by payroll, so there was no W4-7 STOP.

## Mutations
All were applied to `src` on base `1203270f`, run on the local cluster, then reverted with `git checkout -- src`; none was committed. Diffs are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15081\L-<n>.diff` and the run outputs in `L-<n>.out`.

I used my own worktree rather than a detached one. R-D114's text allows it ("applied to src, run, then reverted").

| Id | Mutation (file) | Facts red | Assertion failure |
|---|---|---|---|
| **L-1** | The month-end cap test removes nothing: `if (exitKind is null && testRemoved > 0m) { testRemoved = 0m; testState = WithinCap; }` before `balance -= testRemoved;` (`FlexBalanceRule.cs`, the stretch loop) | scenario 1 only | May expected `FORFEITED`, removed 2.00, closing 10.00; actual `WITHIN_CAP`, removed 0, closing 12.00 |
| **L-2** | The same line with `exitKind is not null`: the cap test before an exit is skipped | scenario 2 only | expected `FORFEITED`, removed 4.00, forfeited 10.00; actual `WITHIN_CAP`, removed 0, forfeited 14.00 |
| **L-3** | `if (exitKind is not null)` becomes `if (exitKind is not null && balance >= 0m)`: a negative balance at the exit is not settled | scenario 3 only | expected closing 0, `LEAVER`, deficit 5.00; actual closing −5.00, no exit kind, empty exit list |
| **L-4** | A missing plus cap falls back to 100 h: `var plusCap = config.FlexPlusCapHours ?? 100m;` replaces the `NoCapConfigured` return (`FlexBalanceRule.cs:265`) | scenarios 3, 4 (both rows) and 5 | scenario 5 expected `NO_CAP_CONFIGURED`; actual `WITHIN_CAP` |
| **L-5** | `: Math.Min(stored, room)` becomes `: stored` (`DayAllocation.cs:127`) | scenario 5 only | expected closing 0.00 and the 3-row clip list; actual closing +1.20 and an empty clip list |
| **L-6** | `new FlexOpening(closing, Chained, s)` becomes `new FlexOpening(0m, Chained, s)` (`FlexLedgerOpening.cs:443`) | scenarios 1, 2, 3 and 4 (both rows) | scenario 3 expected opening −3.00 and deficit 5.00; actual opening 0 and deficit 2.00 |

Every fact is red under at least one mutation, and each scenario's own behaviour has its own mutation.

Two notes on the mutations:
- My first L-1 and L-2 variants removed the hours but left the state `FORFEITED`. They went red through the database's own CHECK `payroll_export_records_balances_paired`, which refused the row, not through my assertions. I redid them with a consistent state (`WITHIN_CAP`) so the red is an assertion failure. The first-variant outputs are kept as `L-1-check.out` and `L-2-check.out`.
- Under L-6 the provenance still reads `CHAINED` while the opening is 0. The brief expected scenario 1's June to read opening 0, which is what shows.

## The local cluster run
- Port 55660, `STATSTID_LOCAL_PG_FRESH=1`, with `shim2.js` applied to two test files. The shim was never committed: `git status` is clean and no `tests/**` diff beyond my file exists.
- **My class:** 6 passed (5 facts, with the theory's two rows counted as 2), 0 failed.
- **Controls:** `LeaverFlexTests` and `OkTransitionFlexChainTests` together, 5 passed.
- **5432 search:** the classes that name 5432 are `DesignatedApproverCopenhagenDayTests`, `ManagerVikarEngineTests`, `ReportingLineRepositoryTests` and the Smoke project's `PayrollCalcAuditSmokeTests`. Every run was filtered by class name, so none ran.
- **Teardown:**
  - 11 per-class databases remained when I checked. They went away with the cluster, which I deleted (the `pg/` directory is gone).
  - `cluster-down.sh` reported "server does not shut down" and could not delete the data directory the first time. After a short wait the server was down and the directory removed.
  - Nothing listens on 55660 (`netstat` count 0).

## Measured
- Build `StatsTid.sln -m:2 --no-incremental`: 0 errors, 145 warnings, matching baseline. CA2100 is 114: 228 printed lines, each warning printed twice.
- Unit 2501, DemoSeed 203, Regression `Category!=Docker` 224. Arithmetic: 2501 + 0, 203 + 0, 224 + 0, since the new class is Docker-only.
- The searches:
  - `PinWideningFixtureTests` appears only in my file.
  - `PayInputsLock.Acquire` is unchanged, since I edited no `src` (15 files).
  - GOLDEN-CHECK (`15c37767..HEAD`) prints nothing.
  - RETIRE-CHECK prints exactly the 8 allow-listed files.
  - The widened spelling check prints only the two PreWaveOne fixtures.
  - BLOCK-CHECK prints only `BackdateWorklistS144SchemaTests.cs:66`.
  - `git diff --stat 15c37767 HEAD -- src docker tools frontend docs` prints nothing.
  - My file names no retired term and carries no `shortcut(pending)`.

## Brief contradictions
- **The W3c-14 search is not empty.** The brief says `git grep -n -E "GetNormCreditHours|GetNormReductionHours|Still200" -- src tests` prints nothing. It prints three test method names that exist on master and that I did not touch:
  - `TimeEntryRouteRetiredTests.cs:64` (`Post_Answers404Or405_GetStill200`);
  - `TerminatedEmployeeAccessTests.cs:430` (`YearOverview_ActiveTarget_LeaderInScope_Still200`);
  - `SkemaRowPreferencesMonthGetTests.cs:433` (`FullDayNorm_NoDatedProfile_NullAndStill200`).

  `GetNormCreditHours` and `GetNormReductionHours` have no hits. The `Still200` pattern was meant for the retired helper, so it also matches these unrelated names.
- **Absence lines' `SourceTimeType` is the absence code, not `ABSENCE_CALC`.** The brief counts lines "by `SourceTimeType`" and speaks of `ABSENCE_CALC` lines. In the code the `ABSENCE_CALC` string is the rule id (`SourceRuleId`); `SourceTimeType` is the stored code, `SICK_DAY` or `VACATION` (`AbsenceRule.cs:296-298`, `PayrollMappingService.cs:158-159`). I assert the time type, hours and wage type. The rule id is not asserted, because I derived none.

## Declared deviations
- Mutations ran in my own worktree, not a detached one (see above).
- L-1 and L-2 were reworked so the red is an assertion failure and not a CHECK violation. The brief's L-2 effect "removed 0, forfeited 14.00" is what shows, and the state is `WITHIN_CAP`.
- No fact was renamed.

## Not built / not checked
- **Not asserted:** each line's period range (W4-8; PIN-1 pins it for the demo months), each line's rule id, and the line's `EmployeeId`.
- **Not asserted:** the quota use of scenario 5's vacation row (W4-7). It is the Backend's count, pinned by W0's facts.
- **Not asserted:** the event's clip list in scenario 5. `Qual284RegisterExampleTests` pins it, and the event mirror covers the flex members.
- **Not run:** the whole Docker suite and Testcontainers itself. The class is CI-pending until CI-W4 reads it by name.
- **Not built:** a CI mutation run (declined by W4-5).

## Found, not fixed
- **`FlexRecordingWorld.cs:15-21`** lists its users and will not name `PinWideningFixtureTests`. The Orchestrator adds one comment line at merge (W4-12). Fix size: one line.
- **The three `Still200` test names** under "Brief contradictions" above. Fix size: either narrow the search pattern, or rename the three methods in `tests/**`.
- **The local tooling leaves a cluster running.** `.claude/sweeps/s150-cim2-tools/t15094/cluster-down.sh` is hard-wired to the old session's scratch path and port, and `pg_ctl stop` can time out while test hosts hold connections. Fix size: a few lines (stop with `-m immediate`, retry the delete). It sits outside `tests/**`.

## Shortcuts taken
None.

## Gate results
- Build 0 errors, 145 warnings. Unit 2501, DemoSeed 203, Regression non-Docker 224, all green.
- The class is 6/6 on the local cluster, the controls pass, and every fact is red under its mutation.
- All searches are as stated above.
- `git status` is clean; the commit holds only `PinWideningFixtureTests.cs`.
- Commit `1203270f`, signed with my harness line.
- Not merged.

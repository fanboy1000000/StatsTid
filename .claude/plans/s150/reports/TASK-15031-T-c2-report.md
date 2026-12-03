*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 2).*

TASK-15031-T-C2-REPORT

Cycle 2 is committed as `58368568` on top of `2ae38201`, on branch `worktree-agent-ab4022b6771b4291a`. The message starts `S150 TASK-15031-T (5a c2)` and ends with my Sonnet 5.5 Co-Authored-By line. I edited tests only and did not merge or push. The local gate is green and both new mutations turn their fact red. The re-pinned AC-C1k fact is CI-pending.

## 1. AC-C1k discriminates on `WeeklyNormHours` again
The file is `tests/StatsTid.Tests.Regression/Payroll/PositionOverrideDeactivationPayrollTests.cs`. The fact is renamed `DeactivatedBeforeMonth_FlexClosingIsUnchanged_NoCapIsRead` → `DeactivatedBeforeMonth_StopsApplying_WeeklyNormReverts`.

- **The override.** The fact now creates its own AC / OK26 override with `weeklyNormHours` 35.0, effective 1 May 2026, through the admin route, then deactivates it dated 4 May. It uses position `SPECIALIST`, because that position has no seeded AC / OK26 override, so the fact owns the key. The seeded `DEPARTMENT_HEAD` override has no weekly norm, so it cannot discriminate.
- **Employee A (override in force), by hand:**
  - day norm = 35.0 / 5 = 7.00;
  - norm = 22 × 7.00 = 154.00 and worked = 22 × 7.40 = 162.80, so delta = +8.80;
  - closing = 160.00 + 8.80 − 0 − 0 + 0 = 168.80.
- **Employee B (deactivated):** the agreement's 37.0 h applies, so day norm 7.40, norm 162.80, delta 0, closing 160.00.
- **Docker red conditions, named in the docstring.**
  - A payroll that applies the override whatever its status closes B at 168.80, and the 160.00 assertion fails.
  - A payroll that never applies a database override closes A at 160.00, and the control's 168.80 fails.
- **Stale text.** The "cap 200" control comment and the retired flex-cap narrative are gone.

## 2. Own-day-configuration facts (Unit, in `FlexCapTests`)
- **`TheMinusCapReadsItsOwnDaysConfiguration`.** The −15.00 fixture, with two pieces on the scheme.
  - Minus cap 20 on 1–14 June and 10 on 15–30 June: the test at 30 June reads 10, so the breach is 15 − 10 = 5.00.
  - Reversed (10, then 20): the breach is max(0, 15 − 20) = 0.
  - Closing is −15.00 in both legs. Identity: −5 − 10 − 0 − 0 + 0 = −15.
- **`TheDailyCapReadsItsOwnDaysConfiguration`.** Daily cap 10.00 on 1–14 June and none on 15–30 June.
  - 12.40 h on 8 June: counts 10.00, excess 2.40, delta +2.60.
  - 12.40 h on 22 June: counts in full, excess 0 (not null), worked 22 × 7.40 + 5.00 = 167.80, delta +5.00, closing 5.00.

| Mutation | Change (in `FlexBalanceRule.cs`) | Red | Assertion |
|---|---|---|---|
| `15031-T/L-15` | the breach reads `days[0].Config.FlexMinusCapHours` | 1 fact: `TheMinusCapReadsItsOwnDaysConfiguration` | breach Expected 5,00, Actual 0; the reversed leg Expected 0 (and is inverted too) |
| `15031-T/L-16` | the daily cap reads `days[0].Config.FlexDailyCreditCapHours` | 1 fact: `TheDailyCapReadsItsOwnDaysConfiguration` | 22 June excess Expected 0, Actual 2,40; worked Expected 167,80 (Actual lower, capped) |

Both ran in a detached worktree at `58368568`, over the whole Unit suite; each was reverted and the worktree removed. No Docker mutation.

## 3. Record hygiene
- **Fixture self-check.** `FlexStretchIdentityTests.TheFixturesFiguresSatisfyTheSumThemselves` is now labelled "Fixture self-check, not kind N (no product mutation can turn it red; R-5a-130 item 3)".
- **Retired text marked** at the three places named:
  - `WeeklyPayrollTests` WP4: the sentence "The frozen cutoff still tells a leaver from a stayer, but no longer through a line: both give +4.80 here" now carries `[Retired by S150 TASK-15031-T …]`.
  - `SplitMonthPayrollTests` FX2: "at the cap in force that day, 200 [retired by S150 TASK-15031-T: no cap is read]".
  - `FlexCapCrossingTests` export fact: a `[Retired by S150 TASK-15031-T …]` marker precedes the old cap and 3.00 h payout text.
- **Stale cap remarks.**
  - `FlexLedgerHostTests.cs:148` now says the stub engine closes at "a configured 100 h (a stub figure, not the engine's retired central cap)".
  - `:768` says "the stub engine now closes May at 50".

## 4. Gate (tip `58368568`), under the lock wrapper, foreground, `-m:2`
- **Build:** `--no-incremental` gives 0 errors and 145 warnings, against the baseline of 146. The one fewer is the removed unused code in the rewritten `PositionOverrideDeactivationPayrollTests` (unused usings and the seeded-override helper). That is my inference; I did not diff the warning lists.
- **Unit:** 2223 of 2223 pass (2221 + 2).
- **DemoSeed:** 202 of 202 pass.
- **Regression `Category!=Docker`:** 213 of 213 pass. The Docker rewrite adds no local fact.
- **Lock census:** `PayInputsLockCallSiteCensusTests` passes, so the pay-inputs lock stays at 21 exclusive and 3 shared.
- **GOLDEN-CHECK and `git diff --stat 8151e7a6 HEAD -- src tools docker frontend`:** both print nothing. The tree is clean.

## Docker facts re-pinned, for CI-W2 (all CI-pending)

| New name | Old name | Hand-derived value |
|---|---|---|
| **`PositionOverrideDeactivationPayrollTests.DeactivatedBeforeMonth_StopsApplying_WeeklyNormReverts` (AC-C1k, new this cycle)** | `…_FlexClosingIsUnchanged_NoCapIsRead` | A 168.80, B 160.00 (hand values above) |
| `WeeklyPayrollTests.Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480` (WP4) | `…_SeptemberFlexPlus480` | `LEAVER` exit dated 2026-09-30 at +4.80, forfeited 4.80, closing 0 |
| `WeeklyPayrollTests.Flex_TwoMonths_NoCentralCap_SeptemberCloses105_NoPayout_OctoberFed105` (WP11) | `…_SeptemberPaysOut500Dated30Sep_OctoberFed100_NoPayout` | 105.00, no line; October 105.00 |
| `FlexCapCrossingTests.Export_StoredSickDayCredit_CarriesTheBalanceOverTheOldCentralCap_NoPayout` | `…CrossesTheFlexCap_PaysTheExcessAsFlexPayout` | 98 + 5 = 103.00, no line |
| `FlexCapCrossingTests.Correction_StoredSickDayCredit_CarriesTheBalanceOverTheOldCentralCap_AddsNoFlexPayoutLine` | `…CrossesTheFlexCap_AddsTheFlexPayoutLine` | before 95.60, after 103.00, no correction line |
| `SplitMonthPayrollTests.Flex_AcToDepartmentHeadMidMonth_ClosesAt190_NoCapRead` (FX2) | `…_Cap200Applies` | 170 + 20 = 190.00, no line |
| `SplitMonthPayrollTests.Flex_SplitAfterWeek1_95Plus10Minus8_ClosesAt97_NoPayout` (FX1) | not renamed | 97.00 unchanged, premise only |

## Not built / not checked
- **The six Docker facts above:** not run here (Docker does not work on this machine).
- **AC-C1k's override creation:** it reuses `CreateOverrideAsync` and `OverrideBody` from the `DatedConfigDockerFixture` base. I could not exercise the `appliesFrom` "2026-05-01" create against a live database. If the route refuses a backdated create under the fixture clock, CI-W2 will show it at the create step, not at an assertion.
- **Routed elsewhere, untouched:** the payroll remarks (TASK-15043), R-D54 (TASK-15041), the ROADMAP note and `danish-agreements.md:294`.

## Brief contradictions, deviations, found-not-fixed, shortcuts
None new.

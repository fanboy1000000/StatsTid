# Report — S150 refinement r3 (planner, 2026-12-01, at `5b557e1e`)

Written: `.claude/plans/s150/REFINEMENT-s150-stage1-r3.md` (325 lines). Nothing else was edited; nothing committed; no build or test run. The code is unchanged since r1 (`git rev-parse` = `5b557e1e`).

## What I verified (opened at `5b557e1e`, beyond r1's and r2's lists)
- **HR facts:** `EmployeeHrFactsEndpoints.cs:216-262` — the idle-save return, the in-place update when the date equals the open row's (`:225-228`), the supersede otherwise (`:230-237`), the event.
- **Ledger walk:** `FlexLedgerOpening.cs:60-84` — the walk compares each employed ledger month's link with its recorded (opening, provenance) only; two employment spells cannot be stored (`:82-83`).
- **Screen:** `useSkema.ts:1143-1199` (`MonthDiffInputs`; `computeDayDiffs`, the empty-day skip at `:1186`; `computeMonthDiffTotal`); `useBalanceSummary.ts:90-99`; `SkemaGrid.tsx:366-394`; `SkemaPage.tsx:1370-1374`, `:1595-1600` (`cellValues: localCells`, the live state); `computeDayDiffs` callers (grep: the grid, the balance hook and their tests; `ManagerSkemaGrid.tsx` does not call it).
- **N-2:** `ApprovalPeriodSaveLock.cs:28-31`; `SkemaEndpoints.cs:870-874`, `:2628-2636`.
- **N-3:** `PayInputsLockCensusTests.cs` fact list and `:286-312` (`BareSettlementReversal_DoesNotWait`), `:568` (the shared-waiter precedent); `SettlementReversalService.cs:165-185` (r2).
- **N-1:** `ADR-032` D4 (`:39`: "NOT gated", "unclamped and visible"); `FullDayOnlyGuard.cs:1-41`.
- **R5:** `git grep -i max_flex_balance` over `tests/StatsTid.Tests.DemoSeed`, `tools`, `docker`; `ConfigStageSeedingTests.cs:28`.
- **R6:** `git grep -c NormPeriodWeeks -- src` (23 files, 88 occurrences, per file); the case-insensitive extras in `frontend/src` (16 files); test files naming it (42); `NormCheckRule.cs` in full; `CalculationResult.cs`; `CalculationResultMerger.cs:135-146`; `PeriodCalculationService.cs:4598`, `:4690-4695`, `:4892-4896`; `WeeklyTimelineCore.cs` uses; `AgreementRuleConfig.cs:13`, `:59-60`; `init.sql` columns `:1504`, `:1710`, `:1749`, `:2691`; the goldens G1–G5 for `normPeriodWeeks`, `normHoursTotal` and `ruleId`.
- **Traces:** `trace-N2-N4.md` read in full; its N-2 citations checked as above; its N-4 run is the generator's output and was not re-run.

## Citations in the adjudication — confirmed
`EmployeeHrFactsEndpoints.cs:230-237` (successive dated facts) and `:225-228` (same-date update in place); `FlexLedgerOpening.cs:64-73` (the walk compares links only) and `:82-83` (single spell); `useSkema.ts:1186` (an empty day skipped); `SkemaPage.tsx:1372`, `:1598` (live cells); `SqlEmitter.cs:181`; `NormPeriodWeeks` 88 occurrences in 23 files under `src`, including the three role-override events, `CalculationResult.cs:12`, `CalculationResultMerger.cs:142`, `PeriodCalculationService.cs:4693`, `:4894`, `NormCheckRule.cs:57-93`; `ADR-032:39`; `FullDayOnlyGuard.cs:5-17`, `:35`; `SettlementReversalService.cs:172-185`; `DemoGenerator.cs:655-668`. All correct. (Fable's `EmployeeHrFactsEndpoints.cs:236-240` for the in-place update is the supersede branch; the adjudicator's `:225-228` is right.)

## Brief contradictions (where the code disagrees with a ruling's premise; drafted per the ruling)
1. **N-3 · "the reversal's re-derivation takes the pay-inputs lock shared, then the employee lock" · an existing census fact asserts the opposite.** `BareSettlementReversal_DoesNotWait` (`PayInputsLockCensusTests.cs:295-309`) pins that a bare reversal completes while the test holds the pay-inputs lock; its red condition is "taking the lock for a bare reversal". Under N-3 the bare reversal waits (shared), so the fact turns red by design. r3 re-pins it as a shared waiter, like `CalculateAndExport_WaitsFirst_Shared_HoldsNothingElse` (`:568`), and keeps the end-date correction's exclusive take. The Orchestrator should know a named census negative is inverted on purpose.
2. **R5 · "`SqlEmitter.cs:181`, `99-demo-seed.sql` and `golden-legacy-smoke.sql` each name the column" · a fourth file does:** `tests/StatsTid.Tests.DemoSeed/ConfigStageSeedingTests.cs:28` holds the emitter's expected insert with `max_flex_balance`. r3 puts all four in W2c's DemoSeed task.
3. **R6 · "`CalculationResult.NormPeriodWeeks` retires … with … the moving golden named" · no literal golden moves for it.** None of G1–G5 carries a `CalculationResult` with norm figures (`normHoursTotal` 0 in each; G1's six `ruleId` hits are other shapes). The goldens that move for `NormPeriodWeeks` are G1 (the three role-override events and `SegmentManifestCreated`) and G4 (plan inputs), through `AgreementRuleConfig` and the role-override members. r3 says so in the table; the retired-member deserialisation test is the pin for `CalculationResult`.
4. **R1 · the CHECK's state clause · cannot survive stretches as r2 worded it.** r2 required "removed hours > 0 exactly for `FORFEITED` / `PAID_1_1`". With cap tests at each exit as well as at month end, a month can remove hours at an exit and still end `WITHIN_CAP`. r3 defines `flex_cap_state` as the outcome of the month's last cap test (`OFF_SCHEME` when no on-scheme day), sums `flex_cap_removed_hours` over every cap test, and weakens the clause to one direction (`FORFEITED` / `PAID_1_1` ⇒ removed > 0). Not ruled by the adjudication; a consequence of R1.
5. **The N-4 trace · "24 December is not a holiday under ADR-043 D9, so it is eligible if the rule needs it" · not under r2/r3's rule.** 24 December is a whole paid `GIVEN_TO_ALL` custom in the demo (`ConfigStageSeed.cs:51-75`), and RQ-f refuses paid absence on a fully credited day, so the wrap rule's "free" excludes it. It does not change the result (29 December comes first). The trace also scanned public holidays only, in world 47 only: absences on whole paid customs (24 December in world 47, 5 June in world 45) and world 45 were not scanned. The rule moves them the same way, and the DemoSeed task logs every move in both worlds; any extra move in an APPROVED month would be a second pinned-golden change to name.
6. **N-2 · "a save's re-derivation landing in a settled year is skipped" · the trace's sequence is a new booking, not a re-derivation.** The trace's example saves a new VACATION on 10 March 2026 into settled year 2025. Read literally, the rule would skip only other rows' re-derived use, and the new row's own use would be written into the settled year unreported, the very defect the S138 skip prevents. r3 applies the rule to "every use change the save would write into a settled year", the new or raised row's included, and the reversal's re-derivation (O-1) later writes the would-be figure. The plan must fix what the new row stores meanwhile (r3 leaves the settled year's figures untouched and carries the would-be figure on the SETTLED_YEAR row).

## Design readings (not contradictions; stated so the Orchestrator can check them)
- **Where R2's refusal runs.** R2 places it in case 4a with "M's side its frozen first-day membership". The walk evaluates the links of earlier months too (`FlexLedgerOpening.cs:64-73`) but has no frozen membership for them, so r3 runs the predicate only in the link of the month being calculated; earlier links keep comparing records only. This gives the ruled behaviour: the unworked-row cascade refuses May → April → March → February one calculation at a time, then recalculates forward.
- **The screen's planned figure.** P-3's room needs planned hours per day. In W0 that is the day norm the screen already receives; from W2d (S1-5) it differs (0 on a holiday, the office-hours window), so the month read serves it beside the norm. The diff stays worked + custom credit + bounded absence − norm.
- **Trimmed for length:** r2's writer-census table became one paragraph (same rows, same reasons); the r1 → r2 map stays in r2.

## The four "told, not asked" items
r3 gives them their own section: stretch-by-stretch settlement with possibly several exits; the stale-previous-month refusal; the ungated re-derived rise (ADR-032 D4 extended); no pay line for a 0-hour row. The cycle-1 three (RQ-j, RQ-d, the new-cap default) are listed beneath as carried.

## Needs a ruling (Orchestrator)
None blocks. Two points the Orchestrator may want to confirm rather than leave to the plan: contradiction 4 (the cap state as "the last cap test's outcome") and contradiction 6 (the skip covers a new booking's use, and what that row stores until the reversal).

## Could not settle
- The shared case table's location (vitest under `frontend/`, the C# lanes under `tests/`): left to the plan.
- Whether `SettlementReversalService` can reach the dated planned hours without moving Backend reads into Infrastructure (carried from r2 as a technical risk).
- The publish fan-out's exact lock ceiling (server configuration).

---

# r3.1 section (planner, 2026-12-01, at `5b557e1e`)

Written: `.claude/plans/s150/REFINEMENT-s150-stage1-r3.1.md` (396 lines), a copy of r3 with the cycle-3 adjudication (`.claude/reviews/S150-refinement-adjudication-c3.md`, RULED) and the N-B trace (`.claude/plans/s150/trace-NB-pinned-world-moves.md`) applied. r3 itself is unchanged. Nothing else edited; nothing committed; no build or test run.

## What I verified for r3.1 (opened at `5b557e1e`)
- **C3-R1:** `FlexLedgerOpening.cs:250-295` (the walk loop from S+1 to P; the earliest stale month named, "then each later month in order", `:279-290`); `EmployeeHrFactsEndpoints.cs:209-237`.
- **C3-R2:** `SkemaEndpoints.cs:1928-1940` (`replacedDays`, `signedDelta`), `:1962-1972` (`used = balance.Used − replacedDays`); `VacationSettlementService.cs:1012-1022`, `:1920-1928` and `EntitlementBalanceRepository.cs:600-616` (they sum rows' `feriedage`); `BalanceEndpoints.cs:195-200`, `:309`.
- **C3-R3, C3-R4, N-D:** `useSkema.ts:1068-1135` (the served `fullDayOnly` flag), `:1143-1155` (`MonthDiffInputs`: no membership, no custom), `:1167-1199`.
- **C3-R5:** `git grep -c -i -E "max_?flex_?balance" -- src` (26 files, 113 occurrences, per file; the table's six rows sum to both); `LocalAgreementProfileMigrator.cs:388-399`, `:567-583`; `LocalAgreementProfile.cs:80-95`; `ProfileMigrationTests.cs:76-95`, `:480-484`; `ProfileTestSchema.cs:82`.
- **N-C:** `DemoGenerator.cs:560-596` (one absence type per employee-month; `usedDays` per employee-month; the redraw on a used day).
- **N-E:** `G4PlanInputsGoldenTests.cs:28` and `G1EventSerializerGoldenTests.cs:53-54` (every optional member set; an alternate-nulls variant for G1); `SegmentManifestCreated.cs` members (it carries `PlanInputs`); the G1 events that could carry a flex result (`PeriodCalculationCompleted`, `OvertimeCalculated`, `PayrollExportGenerated`) carry none of the new result members.
- **N-B:** the trace read in full; its moves applied to S1-1, W2a and W4 as given.
- The adjudication's citations (`FlexLedgerOpening.cs:253-292`, `:289-290`; `SkemaEndpoints.cs:1968`, `:1935-1936`; `useSkema.ts:1174-1175`, `:1143-1155`, `:1068-1135`; `LocalAgreementProfileMigrator.cs:397`, `:567`, `:583`; `LocalAgreementProfile.cs:90`; `ProfileMigrationTests` `:76-95`, `:482`; `ProfileTestSchema.cs:82`; `DemoGenerator.cs:587-589`, `:662`; `EmployeeHrFactsEndpoints.cs:209-214`, `:230-237`): all correct.

## Brief contradictions (drafted per the ruling; reported)
1. **C3-R5 "a legacy `MaxFlexBalance` key is recognised, dropped by name" against instruction 6 "the allow-list unchanged".** Recognising the key by name keeps the literal `MaxFlexBalance` in `src` (the legacy-key map, `LocalAgreementProfile.cs:90`, or wherever the plan holds the dropped-key name), and the case-insensitive `max_?flex_?balance` pattern matches it, while the ruled allow-list has no `src` entry. r3.1 drafts both as ruled and points the W3 criterion here. The Orchestrator chooses: one named allow-list line for the retired-key name (with a reason and a QUAL row, R6's rule), or a pattern that excludes it. For comparison, TASK-14816 removed `FlexCarryoverMax` from the same map outright; I did not check how the migrator treats a key absent from the map.
2. **C3-R5's migrator · a consequence the ruling does not state.** The migrator's own assertion 4 refuses all-NULL profile rows (`LocalAgreementProfileMigrator.cs:391-399`, with the cap at `:397`). Once the cap is no longer copied, a legacy group whose only key was `MaxFlexBalance` would create an all-NULL row and fail that assertion. r3.1 says such a group creates no profile row; the plan pins it.
3. **N-E "G1 at W0, W2c and W3; r3:280 reads three times" · the code gives four.** G1 is built with every optional member set and `SegmentManifestCreated` carries `PlanInputs`, so W1's eighteen nullable members (and the membership timeline, and customs on the run) move G1 too. W2c also moves `SegmentManifestCreated`, because `AgreementRuleConfig.MaxFlexBalance` retires there, not only the role-override events. r3.1's golden table and risk line say four for G1 and three for G4 (W1, W2c, W3); W2e's exception, if built, adds one more to each.
4. **C3-R1 "the walk already visits every recorded month up to P" · it starts after the ledger start.** The loop runs from S+1 (`FlexLedgerOpening.cs:253`), so the ledger-start month S is never visited, and a membership change inside S would escape the comparison. r3.1 compares S's stored stretches too (its link is still never re-derived). A design reading inside the ruling; Step 0b should confirm.
5. **C3-R2 "a skipped row stores its own derived days" · other readers sum those days.** Settlement and the balance seed sum rows' `feriedage` (`VacationSettlementService.cs:1019`, `:1926`; `EntitlementBalanceRepository.cs:613`), so they would see a skipped row's days while `used` stays frozen. Fine at re-settlement after the reversal (it is the would-be figure), but a path that reads them for a still-settled year would contradict S138's guarantee. r3.1 lists it under Technical risks and in Readiness for Step 0b, which instruction 9 already charges with this check.

## Design readings in r3.1 (not contradictions)
- **"The save is never refused for the settlement itself":** N-2's "never refused" and C3-R2's gate meet here: a save is never refused *because* the year is settled, but a booking beyond the would-be remaining is refused by the ordinary quota rule.
- **The served-row guard (C3-R3):** a saved clipped row's credited hours are shown only while the day's cells and work intervals equal the served ones; once either changes, the row shows its typed value and the day total stays exact.
- **Cycle-3 ruling ids:** r3.1 cites them as C3-R1 … C3-R6 so they do not collide with cycle 2's R1–R8 in the same document.

## The traces, as used
- **N-B:** six moves, two in APPROVED months (`0016` 26 Dec → 29 Dec 2025; `0023` 5 Jun → 8 Jun 2026, both VACATION, both AC); four elsewhere (`0002`, `0004`, `0030` → 29 Dec; `0021` → 8 Jun). No collision, wrap or failure; nobody on 24 December; no pinned month holds the Ascension closure Friday. My r3 report's item 5 (24 December and world 45 not scanned) is now settled by this trace.

## Needs a ruling (Orchestrator)
- Contradiction 1 (the recognised legacy key against the unchanged allow-list). Nothing else; Readiness stays READY, and Step 0b verifies C3-R1 to C3-R5 on the plan.

## Could not settle
- The pending figure's exact home: r3.1 drafts C3-R2's default (a column beside `used` in `entitlement_balances`); the plan may choose an equivalent with a stated reason.
- The shared case table's location (vitest under `frontend/`, the C# lanes under `tests/`).

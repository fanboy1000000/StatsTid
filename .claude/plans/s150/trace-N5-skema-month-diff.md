# S150 trace — Fable N5 (unproven): does Skema compute the month's flex difference itself? (trace agent, 2026-11-30, verbatim)

**Conclusion: PROVED.** The Skema month "difference" is computed in the browser. It adds up the stored absence hours with no per-day cap, and nothing from payroll is involved. After QUAL-284's fix, the screen's month figure could still show flex that payroll no longer credits. The balance page's "Denne måned" figure is the same computation, so it would be wrong in the same way. Teamoversigt is not affected, because it shows a recorded figure that payroll produced.

**Concrete case.** An HK full-timer has 7.4 h of vacation stored on each weekday of June 2026. An administrator then publishes a 35 h weekly norm from 1 June, so the day norm is 7.0 h.
- The screen shows 7.4 − 7.0 = +0.4 on each of the 22 weekdays, +8.8 h for the month.
- After the fix, payroll credits at most max(0, planned − worked) per day, so it credits 7.0 h and closes the month at 0.
- The screen and payroll disagree by 8.8 h.

**Trace**

1. **Skema grid is computed in the browser.**
   - `SkemaGrid.tsx:379-391` calls `computeDayDiffs({cellValues, projectKeys, absenceKeys, workIntervals, dailyNorm})`.
   - `SkemaGrid.tsx:394` sets `diffSum = computeMonthDiffTotal(diffPerDay)`.
   - The comment at `SkemaGrid.tsx:369-372` calls it the one owner shared with the balance Flex card.
   - `useSkema.ts:1167-1190` computes the diff per day. Worked hours come from the work-time intervals (`:1175`). Absence is the plain sum of `cellValues` over all absence keys (`:1176-1180`). The day's diff is `round2(worked + absence - norm)` (`:1187`).
   - There is no `min`, `max` or bound against `norm − worked`. The only input from the Backend is the served per-day `dailyNorm`.
   - `computeMonthDiffTotal` (`useSkema.ts:1194-1198`) sums those per-day values.
   - So the stored absence hours are credited as stored.

2. **Balance page "Denne måned" uses the same browser function.**
   - `useBalanceSummary.ts:96-98`: `computeMonthFlexDelta` returns `computeMonthDiffTotal(computeDayDiffs(inputs))`.
   - The comment at `useBalanceSummary.ts:92-94` says `/summary.flexDelta` is only the last event's delta, so the month figure cannot come from the Backend summary.
   - `BalanceSummary.tsx:31` describes `flexDelta` as "Month-GET-derived", meaning derived from the month read.
   - The other figure on that page, `data.flexBalance` (`BalanceSummary.tsx:151-157`), is a settled, recorded month balance.

3. **Teamoversigt is not affected.**
   - `ApprovalEndpoints.cs:1286-1287` reads `FlexLedgerReadRepository.GetLatestClosingsAsync`, the latest recorded closing.
   - `ApprovalEndpoints.cs:1450-1455` turns that into a Withheld, None or Recorded state. `TeamOversigt.tsx:94-100` only formats it.
   - It is not derived from the stored rows, so it follows payroll.

4. **The Backend's norm calculator is separate from payroll's engine.**
   - `DailyNormCalculator` in `Backend.Api/Services` supplies the per-day norm to the screen. It computes a norm and does no absence crediting.
   - `ScreenParityTests.cs:15-29` and `:44-90` compare only the norm: the sum of `DailyNormCalculator` over one week (6.00 × 5 = 30.00) against `WeeklyTimelineCore`'s week norm. The test is titled `Fraction0811_RuleWeekNorm3000_EqualsSumOfDailyNormCalculator`.
   - It does not cover the absence credit, so nothing pins the two to the same flex result.

5. **Payroll's engine credits stored hours as stored today.** `WeeklyTimelineCore.cs:312-342` takes the norm from the dated config and the credit from the stored hours (cited in the QUAL-284 register row, `quality-finding-register.md:541`). The screen and the engine therefore agree today, because both over-credit. After the fix, only the engine is bounded.

**Where the fix sits**

- **Minimum:** `computeDayDiffs` at `useSkema.ts:1176-1180`. Cap the day's credited absence at `max(0, norm − worked)` for paid absence types.
- **Better:** have the Backend serve the credited-absence hours per day from the engine's rule. The browser would then stop re-deriving the credit, and the two cannot drift.
- **Parity test:** extend `ScreenParityTests` with an over-bound absence day, so a future drift fails a test.
- **Caveat:** the cap must follow the engine's per-type rules. Sick days are credited at planned hours since S147 (per the QUAL-284 row). The cap must not wrongly change types the engine credits differently. The engine's exact per-type logic was not read here.

**Related.** `useSkema.ts:1167` documents the diff as the single computation owner, so one edit there fixes both the grid and the balance card. The existing frontend tests that pin "full-absence day → 0,0" (`SkemaGrid.tsx:376-378`) hold only for in-bound days. They would need an over-bound case added.

**Brief contradictions.** None. The brief's claims match the code.

---
*Orchestrator's note (2026-12-01):* the caveat's "sick days are credited at planned hours since S147" repeats the QUAL-284 row's claim, which r1 and both cycle-1 lenses showed false: the engine credits every credit-class type at its stored hours (`AbsenceRule.cs:146-152`). The cap therefore applies to sick days too, through the shared day-level allocation.

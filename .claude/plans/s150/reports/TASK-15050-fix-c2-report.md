*Saved verbatim by the Orchestrator on 2026-12-08, from the `backend-infrastructure` agent's final message.*

TASK-15050-FIX-C2-REPORT

## In plain words
Some institutions cap how many hours of work a day can add to flex. Payroll stops counting at that cap, but the Skema screen could not see it, so a 15-hour day under a 13-hour cap showed more flex than payroll will pay out. The month read now sends each day's cap to the screen (`flexDailyCreditCapHours`), taken from the same configuration that payroll and the day's norm use. Nothing else changes: the save's day bound, the allocation and `creditedHours` do not read the cap. Using it on screen is the `ux` agent's job after the Orchestrator's REGEN. Two CI-only (Docker) tests that pin the old six fields will go red until `test-qa` adds the seventh.

## Commit
`15e583f2` on `2cdc1fb7`: *S150 TASK-15050 R-5a-144 item 3 (Backend): the Skema month read serves each day's flex daily credit cap*. Two files changed, 23 lines added and 5 removed:
- **`SkemaResponses.cs`:** `SkemaDayRow` gains `decimal? FlexDailyCreditCapHours`, placed last after `OnFlexScheme`. The XML doc gains a bullet covering:
  - what payroll does with the cap;
  - that it is configuration, not ADR-040 D7 data;
  - that it does not enter the bound, the allocation or `creditedHours`.
- **`SkemaEndpoints.cs:713-722`:** the month's per-day configurations are kept as `monthConfigs` instead of being used only for the minimum rest.
- **`SkemaEndpoints.cs:747-766`:** the `days[]` loop serves `monthConfigs[day].Config?.FlexDailyCreditCapHours`.
- `docs/api/openapi.json` is not regenerated (the Orchestrator's REGEN), and `tests/**` and `frontend/**` are untouched.

## Where the cap comes from, and why it is payroll's configuration for the day
- **Payroll:** each flex day is paired with its own piece configuration (`WeeklyTimelineCore.cs:393`), the configuration the day's planned hours are also formed from. `FlexBalanceRule.cs:123-127` then caps worked hours at that configuration's `FlexDailyCreditCapHours`, on flex-scheme days only.
- **The month read:** `DailyNormCalculator.ResolveConfigsAsync` (`DailyNormCalculator.cs:324`) resolves each day of the month from that day's own dated record:
  - the key is `FullChainKey(profile.OrgId ?? fallback, profile.AgreementCode, profile.Position, day)` at the day's OK version (`:339`);
  - this is the same key and the same per-request configuration cache that the day's norm uses (`ComputeRangeAsync`, `:175` → `:199`) and that its planned hours use (`DayBasisAsync` → `ResolveConfigForProfileAsync`, `ConsumptionCalculator.cs:200` → `DailyNormCalculator.cs:232`).
- So the cap is read from the same configuration (central agreement, position override, local profile) that payroll freezes for that day (ADR-043 D12, R-D30's keys). It is never a month-end value or another day's.
- No new database read: the month read already resolved these configurations for the minimum rest.

**Null:** when no cap is configured, or no dated record covers the day.

**One point to check against the brief.** The brief says the cap is null on "the same days `PlannedHours` is null". That holds on working days. On a weekend day or a public holiday, planned hours are 0 rather than null, while the cap is still served whenever a record covers the day. I did this deliberately: payroll caps work on every flex-scheme day, weekends and holidays included, so the screen needs the cap there too. This is not a departure from the two stated null conditions; I flag it only because the parenthetical in the brief does not hold on those days.

## Gate
- Build: exit 0, 0 errors, 145 warnings.
- Unit: exit 0, 2293 / 2293.
- Regression `Category!=Docker`: exit 0, 220 / 220.
- GOLDEN-CHECK `git diff --stat 2cdc1fb7 HEAD -- …`: prints nothing. No Unit serialization golden contains `SkemaDayRow`.

## Tests I could not keep green without editing them (for `test-qa`, R-5a-144 item 6)
Both are Docker-gated, so the build and the local suites pass:
- **`tests/StatsTid.Tests.Regression/Contracts/S120SkemaSpecRuntimeTests.cs:56-58`:** `DayRowKeys` lists exactly six members. The exact-key assertion at `:174` will fail on the seventh, `flexDailyCreditCapHours`.
- **`tests/StatsTid.Tests.Regression/Skema/SkemaDayAsPayCountsItTests.cs:75-76`:** the same six-key list, asserted at `:424` in `MonthRead_WeekdayHolidays_PlannedNormAndBasisZero_BasisEqualsPlannedEveryDay_NoEmploymentDate`.

No test builds `SkemaDayRow` positionally.

## Found, not fixed
- None.

The report is also at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-fix-c2-report.md`.

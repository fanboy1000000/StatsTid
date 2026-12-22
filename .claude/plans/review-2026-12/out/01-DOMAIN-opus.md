lens-model: claude-opus-5-6

**Slice 1, DOMAIN: the rule engine and shared kernel.** This was read-only, by reading and searching the code; I ran no build and no test.

**Overall:** the core is in good shape. I read these areas and found no defect:
- the calendar-month norm and the flex arithmetic
- exits and re-entries on the flex scheme
- the midnight split
- the 24-hour rest rule across clock changes
- the version cut at 1 April

The suggestions sit mostly at the edges: what HR may enter, what the law counts, and what is still kept from the weekly model.

**Limit of this review:** I read the test inventory and checked specific cases. I did not review the slice's tests in depth.

---

### DOMAIN-1: Count vacation for part months of employment by the day, not as whole months
- **Priority:** P1. The settlement payouts and the planned vacation work (ROADMAP epic E2) both build on this number.
- **Kind:** defect
- **Severity:** HIGH. The arithmetic is proven; the legal rule is from my own knowledge and must be verified first.
- **Invariant or trade-off touched:** Domain correctness (the payroll boundary)
- **Why it matters, in plain words:** Someone hired on the last day of a month earns a full month's vacation for that one day. The same happens in the month they leave. The number is shown on their balance, limits what they can book, and is frozen as the days paid out when they leave. As I know the Danish Holiday Act § 5, employment shorter than a month earns 0.07 day per day, up to 2.08 a month.
- **Concrete case:**
  - Hired 31 March 2026, last day 1 May 2026. The code counts March, April and May: 25 × 3 ÷ 12 = **6.25 days** for 32 days of employment.
  - Hired 15 September, last day 14 October. The code gives **4.17 days** for one month of employment, against about 2.08.
- **Where:**
  - `src/SharedKernel/StatsTid.SharedKernel/Calendar/AccrualMath.cs:91-102`
  - The leaver payout: `src/Infrastructure/StatsTid.Infrastructure/VacationSettlementService.cs:1911`
  - Special holiday days: `VacationSettlementService.cs:1008`
  - Booking limits: `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:2008`, `:2020`
  - Balances: `src/Backend/StatsTid.Backend.Api/Endpoints/BalanceEndpoints.cs:344`
- **The change:**
  1. Verify § 5 and the matching rule for særlige feriedage (special holiday days) in a short sourced dossier. No repo dossier I searched states the 0.07 rule.
  2. In `AccrualMath`, keep whole months for fully employed months. Count the hire month and the leave month by employed days × 0.07, capped at one month's worth.
  3. Keep one function for balance, booking and settlement, so the three always agree.
  4. Add tests for a hire on the last day of a month, a leaver on the first, and hire and exit in the same month. Today's hire tests start on the 1st, so they cannot see this.
  5. Record it as an ADR-030 amendment. Settled years keep their frozen snapshot.
  - **If we skip it:** joiners and leavers can be over-credited by up to about two days each time, and E2 is built on the wrong base.
- **Size:** M (plus the research)
- **Register status:** NEW as a register row. The whole-month basis is an owner ruling, not an oversight (SPRINT-70 D-B, "flagged for the SLS/legal dialogue"). That flag never became a register row or a backlog item that I could find.

### DOMAIN-2: Let the engine calculate for people employed above full time, since HR may already save them
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM. The failure is visible and nobody is paid wrongly, but the month cannot be calculated.
- **Invariant or trade-off touched:** Domain correctness; architectural integrity (two layers disagree about what is valid)
- **Why it matters, in plain words:** The state agreements know "plustid", employment above 37 hours. S148 deliberately ruled that the server must accept it. The engine still refuses any fraction above 1, so HR can save a legal employment that payroll can never process. Each side has tests pinning its own answer, and none pins them together.
- **Concrete case:**
  1. Save a profile with fraction 1.081 (40 hours) through the API: accepted.
  2. The timesheet plans 8.00 hours a day.
  3. Calculate the month: the engine answers 400, "must be greater than 0 and at most 1", and there is no result.
  - The admin form stops at 1.0, so today this is reachable through the API only.
- **Where:**
  - Accepts it: `src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeProfileEndpoints.cs:2159-2177`; pinned by `Put_PartTimeFractionAboveOne_Accepted_NoDomainCeiling` in `tests/StatsTid.Tests.Regression/Config/EmployeeProfileEndpointTests.cs`
  - Refuses it: `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/MonthlyTimelineCore.cs:481-482`; `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs:398-399`, `:498-499`
  - The form's limit: `frontend/src/pages/admin/editPerson/ProfileSection.tsx:164`
- **The change:**
  1. Define the allowed range once in SharedKernel (above 0, at most 9.999) and use it in all four checks.
  2. Check every reader of "is part time" for the case above 1.
  3. Raise the form's limit to match.
  4. Add one test that saves 1.081 and calculates the month.
  - **If we skip it:** the first plustid employee has no payroll result.
- **Size:** S to M
- **Register status:** KNOWN-BUT-CHANGED, SEC-033. Its note says there is no ceiling at 1.000. That is true of the save and false of the engine.

### DOMAIN-3: Give each person a dated weekday pattern, so a part-timer's sick day is worth the hours they would have worked
- **Priority:** P2
- **Kind:** design improvement (a known limit that is under-rated)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** The system spreads a part-timer's hours evenly over Monday to Friday. Many part-timers work full days and have fixed days off. When such a person is ill on a working day, they are credited too little and lose flex for being sick. The rule text says the credit is the hours they should have worked that day.
- **Concrete case:** Fraction 0.6, working Monday to Wednesday, 7.4 hours a day.
  - Sick on Monday: credited 4.44 hours. Worked: 14.80. Week's norm: 22.20.
  - Flex changes by **−2.96 hours** because of one sick day.
  - A public holiday on a Monday lowers the norm by 4.44, not 7.40.
- **Where:** `DayNorm.cs`, `PlannedHours.cs` and `MonthNorm.cs` in `src/SharedKernel/StatsTid.SharedKernel/Calendar/`
- **The change:**
  1. Add a register row and a backlog item now.
  2. Then add a dated set of hours per weekday to the employee profile. It is optional; an empty pattern means today's even spread.
  3. Have the planned-hours and month-norm functions read it. All screens and payroll already use them.
  4. Refuse a pattern that does not add up to the weekly norm × fraction.
  5. Mark the calculation version, so old months replay unchanged.
  - Decide this together with the roster record in ADR-043 stage 2, so there are not two sources for "should have worked".
  - **If we skip it:** every part-timer with fixed days off has a small, unexplained flex error for each absence and holiday.
- **Size:** L
- **Register status:** KNOWN only as "expert question" 20 in ADR-043 (line 758). It has no QUAL row or backlog item that I could find, so nothing shows its effect on flex.

### DOMAIN-4: Drop the rule that a weekly-norm change must start on a Monday
- **Priority:** P2
- **Kind:** simplification
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions); usability
- **Why it matters, in plain words:** Payroll used to judge whole weeks, so a new norm had to start on a Monday. It now adds up each day's own norm, and the weekly check is not among the rules payroll runs. The restriction still forces HR to enter a date they know is wrong.
- **Concrete case:** A new weekly norm takes effect on Wednesday 1 April 2026, the first day of OK26. The save is refused with `NOT_MONDAY_ALIGNED` and offers 30 March or 6 April. Either choice puts the wrong norm on two or more working days, and that reaches flex.
- **Where:**
  - `src/SharedKernel/StatsTid.SharedKernel/Models/LocalAgreementProfile.cs:129-148`
  - `src/Infrastructure/StatsTid.Infrastructure/AgreementConfigRepository.cs:1052-1064` (shared with position overrides)
  - The reason it remains: `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs:100`
  - The list payroll runs, without the weekly check: `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs:2969-2977`
- **The change:**
  1. Split ADR-043's provisional item 18. Whether a local norm override should exist is an expert question. The Monday rule is a technical leftover.
  2. Retire the weekly rule, or reclassify it so it no longer needs whole weeks.
  3. Remove the Monday check in all three write paths, and amend ADR-017 D9a.
  4. Add a test with a norm change on a Wednesday: the month's norm equals the sum of the days, on screen and in payroll.
  - **If we skip it:** a mid-week norm change cannot be recorded truthfully.
- **Size:** M
- **Register status:** KNOWN QUAL-BF-007, under-rated. The row waits for an expert, but this half needs none.

### DOMAIN-5: Make the 48-hour check average over time actually worked, not over sick weeks and weeks before hire
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM. The arithmetic is proven; the legal rule needs a source.
- **Invariant or trade-off touched:** Domain correctness (worker protection)
- **Why it matters, in plain words:** The check divides the month's hours by all the weeks in the month. Weeks when the person was ill, on vacation or not yet employed count as zero hours and pull the average down. The check is therefore quietest when someone works very long weeks around an absence. As I know it, the EU Working Time Directive (art. 16) says paid leave and sickness must be left out or be neutral.
- **Concrete case:** June: two weeks ill, two weeks at 60 hours. The code computes 120 ÷ 4.29 = **28.0 hours a week** and reports nothing. Over the two weeks worked, the average is 60. Someone hired on the 17th who works 60-hour weeks also passes.
- **Where:** `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RestPeriodRule.cs:623-654`; the whole month is sent by `ComplianceEndpoints.cs` in `src/Backend/StatsTid.Backend.Api/Endpoints/`
- **The change:**
  1. Verify the neutral-period rule.
  2. Pass the engine the employed days and the paid-absence days, and leave them out of the divisor.
  3. Do it in the same task as the 17-week reference period, because both need the same new input.
  4. Say in the finding how many weeks were averaged.
  - **If we skip it:** implementing the 17-week period alone makes the dilution worse, since a longer window holds more absence.
- **Size:** M
- **Register status:** KNOWN QUAL-123, incomplete. The row covers the unread 17-week setting only, not the wrong divisor.

### DOMAIN-6: Fix or retire the "norm fulfilled" verdict
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW. No pay line reads it, and I found no screen that shows it.
- **Invariant or trade-off touched:** Domain correctness; auditability (the figure is part of the payroll result)
- **Why it matters, in plain words:** Each payroll result says whether the person met their norm. It counts only hours worked, so anyone with a vacation or sick day "fails". For research and teaching staff the norm is spread over all 365 days, so it does not match working days either. Whoever later puts this on a screen will show false statements about people.
- **Concrete case:**
  - June 2025, full time, one vacation day: 140.60 worked against 148.00 reads −7.40, not fulfilled, while flex correctly shows 0.
  - AC_TEACHING, June 2026: the norm row says 1680 ÷ 365 × 30 = 138.08 hours, while flex expects 22 × 7.4 = 162.80.
- **Where:** `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/MonthlyTimelineCore.cs:296-331`; `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/NormCheckRule.cs:63-79`
- **The change:** Remove the "fulfilled" and "deviation" members and keep the norm and the worked hours. If they are wanted, count credited absence as flex does.
  - Also ask the domain expert whether 1680 is simply 1924 less vacation and public holidays (1924 − 185 − about 59 = 1680). If so, teaching staff have no reduced norm and the two settings mix gross and net. This part is `(unproven)`; the circular's paragraph would prove it.
  - **If we skip it:** a wrong figure stays in stored payroll results, ready to be used.
- **Size:** S
- **Register status:** NEW for the verdict. That research and teaching staff settle flex on the ordinary month norm is already ruled (S150 RQ-d), and I do not question it.

### DOMAIN-7: Refuse a vacation check that arrives without its limit
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW. The caller I read supplies the limit for the accruing types.
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** For days earned month by month, the caller must tell the engine how many can be booked. If it forgets, the engine silently uses the full year's allowance. A missing input should stop the check, not loosen it. The timeline route already works that way.
- **Concrete case:** A request with accrual model `MONTHLY_ACCRUAL`, quota 25, no bookable limit and 20 days requested is answered "allowed", even if only 2.08 days are earned.
- **Where:** `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/EntitlementValidationRule.cs:34`, `:64-68`
- **The change:** Return 400 with a fixed sentence when the model is monthly accrual and the limit is missing. Do the same for a per-episode type without its episode limit. Replace any test that pins the fallback.
  - **If we skip it:** the next caller that forgets the field over-allows quietly.
- **Size:** S
- **Register status:** NEW

### DOMAIN-8: Format numbers in engine messages the same way on every machine
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Architectural integrity (the engine gives the same output for the same input)
- **Why it matters, in plain words:** The engine's promise is that the same input gives the same answer everywhere. Its warning texts break that slightly, because decimals follow the computer's language setting.
- **Concrete case:** An average of 50.5 hours reads "50,5t" on a Danish Windows machine and "50.5t" on a host with neutral or English settings.
- **Where:** `RestPeriodRule.cs:348`, `:439`, `:605`, `:651`; `OvertimeGovernanceRule.cs:101`, `:123`; `EntitlementValidationRule.cs:82`, `:96` (all in `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/`)
- **The change:** Use one small helper with a fixed Danish format, since the texts are Danish. Add a test that runs a rule under two cultures and compares the output. An architecture test that forbids culture-dependent formatting in the engine would keep it true.
  - **If we skip it:** text comparisons can differ between a developer's machine and CI.
- **Size:** S
- **Register status:** NEW

### DOMAIN-9: Remove engine routes and rule methods that nothing calls
- **Priority:** P3
- **Kind:** simplification
- **Severity:** LOW
- **Invariant or trade-off touched:** Architectural integrity; shipping cadence
- **Why it matters, in plain words:** Several calculations are kept alive only by their own tests. They must be updated with each rule change, and a reader cannot tell which path produces pay. Removing them before stage 2 makes that work smaller.
- **Concrete case:** Searching `src` finds no caller for:
  - the routes `/api/rules/evaluate-flex` and `/api/rules/available/{okVersion}`
  - `AccrualCalculator`, which only forwards to `AccrualMath`
  - the separate methods `Evaluate48HCeiling`, `EvaluateMaxDailyHours`, `EvaluateMaxHours` and `EvaluatePreApproval`
- **Where:** `src/RuleEngine/StatsTid.RuleEngine.Api/Program.cs`; `RestPeriodRule.cs`, `OvertimeGovernanceRule.cs` and `AccrualCalculator.cs` in `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/`
- **The change:** Move any unique test case to the live path, then delete the methods and routes. Keep `SupplementRule.CalculateOverlapHours`, which is held for stage 2. Remove the outdated comments in `RuleRegistry.cs` ("until TASK-2008 lands") at the same time.
  - **If we skip it:** stage 2 carries and re-tests code that has no user.
- **Size:** S to M
- **Register status:** NEW. I did not check each method against the register one by one, so search it before opening a row.

### DOMAIN-10: Keep the list of agreement versions in one place, and refuse dates it does not cover
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** LOW `(unproven)`. No supported date is wrong today. A test dated 1 April 2028 would show it.
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions)
- **Why it matters, in plain words:** The versions and their dates are written in code in three places. OK26 ends on 31 March 2028. After that date the system would keep using OK26 without saying so. Missing one of the three lists when OK28 is added would give a half-changed system.
- **Where:** `src/SharedKernel/StatsTid.SharedKernel/Calendar/OkVersionResolver.cs`; `RuleRegistry.cs:43`; `ChildSickCallHomeDayByOkVersion` in the shared kernel
- **The change:** Derive the supported list from the resolver's table. Add a test that every version in the table has settings for every agreement. Then choose what an uncovered date does: refuse for payroll, and use the nearest version only on read-only screens.
  - **If we skip it:** OK28 is a search-and-hope change.
- **Size:** S
- **Register status:** NEW. It overlaps the ROADMAP item on applying a new agreement version as dated configuration (EM A17), so add it there.

### DOMAIN-11: Correct the claim that the default quota table is the single source of truth
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** LOW
- **Invariant or trade-off touched:** Architectural integrity
- **Why it matters, in plain words:** A code table of vacation and leave quotas calls itself the single source, and the agreement reference points agents to it. It covers three agreements, while the database covers five. Someone who changes a quota there may believe all staff are covered.
- **Concrete case:** The table has no rows for AC_RESEARCH or AC_TEACHING. The start-up seeder that reads it stops when the database already has any rows, so on a database built from `init.sql` it does nothing.
- **Where:** `src/SharedKernel/StatsTid.SharedKernel/Config/DefaultEntitlementConfigs.cs:5-12`; `src/Infrastructure/StatsTid.Infrastructure/EntitlementConfigSeeder.cs:20-28`; `docs/references/danish-agreements.md`
- **The change:** Preferably delete the seeder and the table, and name `init.sql` as the source. Otherwise add the two agreements and a test that compares the table with `init.sql`.
  - **If we skip it:** a quota correction can miss two agreements.
- **Size:** S
- **Register status:** NEW

slice-summary: 11 suggestions (P1 1, P2 4, P3 6); the one thing to do first: Count vacation for part months of employment by the day, not as whole months.

# TASK-15023-T task-local mutations (Docker, CI-M2)

Patches apply with `git apply` at TASK-15023's tip `86109beb`, and at the `-T` tips (`d4fc78ca` and its cycle-2 successor), which change no `src`. Each was built (`dotnet build` of `StatsTid.Backend.Api`: 0 errors) in a detached worktree and then reverted. All edit `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs` only. Facts are in `tests/StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs` (class `SendCheckCalendarTests`, 24 facts, collection `SendCommandMatrix`); names below drop the class prefix.

| Patch | Mutation | Expected red facts (by name) | Unique red |
|---|---|---|---|
| `15023-T_L-1.patch` | drop step 4b (the call of `WithoutGivenToAllDaysOffAsync` commented out) | **the full list, seven facts:** `June5_EmptyWithWholePaidGivenToAllCustom_Sent`, `CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing`, `December24_EmptyWithWholePaidGivenToAllCustom_Sent`, `Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent`, `AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent`, `June5_RecurringWholePaidGivenToAllCustom_Sent`, `EmployeeApprove_ByIdAdapter_December24WithCustom_Sent` | `December24_EmptyWithWholePaidGivenToAllCustom_Sent` |
| `15023-T_L-2.patch` | `IsVoided: false` in `ToPrecedenceInput` | `December24_VoidedCustom_NotCovered` | itself |
| `15023-T_L-3.patch` | the custom's organisation is `user.PrimaryOrgId`, not the dated profile's | `Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent`, `Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused` | `Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused` (12 June falls out of `missingDays`) |
| `15023-T_L-4.patch` | remove the `catch (EmployeeProfileNotFoundException)` | `RecordGap_Refused422_NamingTheDay_NotAServerError` (500 instead of 422) | itself |
| `15023-T_L-5.patch` | drop the `Part: "WHOLE_DAY"` condition | `December24_PartDayFromTime_NotCovered`, `December24_PartDayHours_NotCovered` | each of the two |
| `15023-T_L-6.patch` | the agreement given to `CustomaryDayPrecedence.Select` is the month-start agreement (`agreementCode` of step 5c), not the dated profile's | `AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent` (the AC custom does not cover 15 June), `AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused` (the HK custom covers 15 June, so it falls out of `missingDays`) | `AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused` |
| `15023-T_L-7.patch` | `ValidTo: null` in `ToPrecedenceInput` | `December24_WithdrawnCustom_NotCovered` | itself |
| `15023-T_L-8.patch` | `RecurringDay: null` in `ToPrecedenceInput` | `June5_RecurringWholePaidGivenToAllCustom_Sent` | itself |

## L-1's full red list, and how it was found

Census command: `git grep -l -E "customary_days|CustomaryDay" -- tests/StatsTid.Tests.Regression`, crossed (`comm -12` of the sorted lists) with the sending files, `git grep -l -E "approval/send|employee-approve|/send\b|PostSendAsync|ExecuteSend" -- tests`. The cross is exactly one file, `SendCheckCalendarTests.cs`. The thirteen other files that mention customs (`Config/CustomaryDay*`, `Worklist/CustomaryDayWorklistTests`, `Concurrency/MembershipCustomsRecheckTests`, `Concurrency/PayInputsLockCensusTests`, `Config/HrFactsWriteTestBase`, `Payroll/PayrollReadersReadBackTests`, `Segmentation/TestFixtures`, `PayPin/DemoWorldPayRun`) hold no send of an approval month (checked by grep for `send`, `/send` and `employee-approve`; the only hits are HTTP-send delegates). Outside the class the census misses one indirect caller *(corrected by the Orchestrator, 2026-12-03, Codex 5a c2 WARNING)*: the two PIN-1 facts, `PayPin.DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` and `…World20260715_June2026_EqualsGolden` (`DemoPayLinesPinTests.cs:44`, `:48`), call `DemoWorldPayRun.RunAsync`, whose loader failure becomes `Assert.Fail` (`DemoWorldPayRun.cs:99`). With step 4b gone a demo June (5 June) and December (24 December) are refused, so the load fails (FAIL-006) and **both PIN-1 facts are named reds of L-1**, nine in all. At CI-M2 (run at CI-W2's sha) PIN-1 is already red by design (the model moves it), so read these two by their assertion text: "the demo load failed", not a golden mismatch.

## Colour tables (CI-M0 form)

**L-1.** Setup: SQL seeds (organisations, employee rows, absences, `customary_days`). Assertion path: `POST /api/approval/send` and `/employee-approve`, step (5d) 4b. Reds: the seven above, each "sent expected, 422 returned" or the counts. **Run L-1 alone.** With step 4b gone the resolver is never called and every uncovered day stays missing, which is what the refusing facts expect, so L-1 masks:
- L-2 (voided fact: 422 either way),
- L-3 (its unique red, the wrong-side Transfer fact, still sees both days missing),
- L-4 (the record gap is never reached, so no 500),
- L-5 (the part-day facts expect 422),
- L-6 (its unique red, the wrong-side agreement fact, still sees both days missing),
- L-7 (the withdrawn fact expects 422),
- L-8 (its fact is red under L-1 already, so it has no red of its own).

**L-2.** Setup: `SeedCustomAsync(... status: "VOIDED")`. Assertion path: the mapping into `CustomaryDayPrecedence.Select`. Red: `December24_VoidedCustom_NotCovered` only; no other fact seeds a VOIDED row.

**L-3.** Setup: `SeedTransferAsync` (an organisation row closed at 15 June, a second opened, `users.primary_org_id` set to B). Assertion path: step 4b's organisation key. Reds: the two Transfer facts. No other fact has a dated organisation that differs from `users.primary_org_id`.

**L-4.** Setup: the agreement-code record moved to start 10 June (profile and organisation cover 5 June). Assertion path: the catch around `GetByEmployeeIdAtAsync`. Red: `RecordGap_...` (the unhandled exception answers 500; the assertion expects the coverage 422). `NoProfileForTheDay_Refused422_NamingTheDay` stays green: no profile is the resolver's null, not a throw.

**L-5.** Setup: `SeedCustomAsync(... part: "FROM_TIME" / "HOURS")`. Assertion path: the `Part` condition of the match. Reds: the two part-day facts. The closure fact stays green (it fails `Kind` and `PaidMode`; `Part` is not what refuses it), as do the `ON_REQUEST` and agreement facts.

**L-6.** Setup: `SeedAgreementChangeAsync` (the HK record closed at 15 June end-exclusive, an AC record opened, live cache AC; one organisation). Assertion path: the agreement key given to `Select`. Reds: the two AgreementChange facts. Every other employee is HK throughout, so for them the month-start and dated agreements are equal and no other fact moves.

**L-7.** Setup: `SeedCustomAsync(... validTo: Dec24)`, the end exclusive, so the custom does not hold on 24 December. Assertion path: the `ValidTo` test in `Select`. Red: `December24_WithdrawnCustom_NotCovered`; no other fact sets `valid_to`.

**L-8.** Setup: `SeedCustomAsync(date: null, recurring: (6, 5))`. Assertion path: the recurring-day match in `Select`. Reds: `June5_RecurringWholePaidGivenToAllCustom_Sent`, and *(Orchestrator, 2026-12-03, Codex 5a c2)* both PIN-1 facts: the demo's customs are recurring (`ConfigStageSeed.cs:61-67`), so under L-8 no demo custom covers its day and the demo load fails, read by the same "demo load failed" assertion text as under L-1. No other class fact seeds a recurring custom.

**Combination.** L-2 through L-8's red sets within the class do not overlap; L-1 runs alone. *(Orchestrator, 2026-12-03, Fable 5a c2 NOTE 1.)* L-8 shares the PIN-1 reds with L-1, so it also runs apart from L-1. **The patches do not all stack:** `git apply --check` of a concatenation fails for L-5 with L-6 (`ApprovalEndpoints.cs:2274`), L-2 with L-7 (`:2295`), L-3 with L-6 (`:2233`) and L-3 with L-4 (`:2243`); pairs L-7+L-8, L-4+L-6, L-2+L-8, L-3+L-5, L-4+L-5 and L-2+L-5 stack. W2c and W2d edit `ApprovalEndpoints.cs` again (TASK-15051, TASK-15054), so **every patch is re-made on CI-W2's green sha** before CI-M2, each as its own commit, grouped so each run's patches stack and each mutation keeps a red no other in its run produces.

**Overlap with CI-M2's plan mutations** (M-16, M-19, M-25 ... M-30, M-34, M-39, M-42): none of them edits the send command's coverage step or reads `customary_days` through it (the M-19 customs recheck, M-34 day bound and M-39 replay live in the customs writer, the Skema day bound and the replay). The Orchestrator checks the frozen lists before pushing.

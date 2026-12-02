# TASK-15023-T task-local mutations (Docker, CI-M2)

Patches apply with `git apply` at TASK-15023's tip `86109beb` (the `-T` commit changes no `src`, so they apply at its tip too); each was built (`dotnet build` of `StatsTid.Backend.Api`: 0 errors) in a detached worktree and then reverted. All edit `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs` only. Facts are in `tests/StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs` (class `SendCheckCalendarTests`, collection `SendCommandMatrix`); names below drop the class prefix.

| Patch | Mutation | Expected red facts (by name) | Unique red |
|---|---|---|---|
| `15023-T_L-1.patch` | drop step 4b (the call of `WithoutGivenToAllDaysOffAsync` commented out) | `June5_EmptyWithWholePaidGivenToAllCustom_Sent`, `CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing`, `December24_EmptyWithWholePaidGivenToAllCustom_Sent`, `Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent`, `EmployeeApprove_ByIdAdapter_December24WithCustom_Sent` | `December24_EmptyWithWholePaidGivenToAllCustom_Sent` (200 expected, 422 returned) |
| `15023-T_L-2.patch` | `IsVoided: false` in `ToPrecedenceInput` | `December24_VoidedCustom_NotCovered` | itself |
| `15023-T_L-3.patch` | the custom's organisation is `user.PrimaryOrgId`, not the dated profile's | `Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent`, `Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused` | `Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused` (12 June falls out of `missingDays`) |
| `15023-T_L-4.patch` | remove the `catch (EmployeeProfileNotFoundException)` | `RecordGap_Refused422_NamingTheDay_NotAServerError` (500 instead of 422) | itself |
| `15023-T_L-5.patch` | drop the `Part: "WHOLE_DAY"` condition | `December24_PartDayFromTime_NotCovered`, `December24_PartDayHours_NotCovered` | each of the two |

## Colour tables (CI-M0 form)

**L-1.** Setup: SQL seeds (organisations, employee rows, absences, customary_days). Assertion path: `POST /api/approval/send` and `/employee-approve`, step (5d) 4b. Reds: the five above, all "sent expected, 422 returned" or the counts. Everything else green: the refusing facts already expect 422. **Run L-1 alone**: with L-1 applied, L-2, L-3 and L-5 have no unique red, because a month with step 4b gone refuses everything, which is what their facts expect. (The Transfer wrong-side fact, L-3's unique red, still sees both days missing under L-1 and stays green.) Beyond this class, L-1 reddens every fact that sends a month leaning on a custom, among them the PIN-1 demo load; those are not this task's facts.

**L-2.** Setup: `SeedCustomAsync(... status: "VOIDED")`. Assertion path: the mapping into `CustomaryDayPrecedence.Select`. Red: `December24_VoidedCustom_NotCovered` only; no other fact seeds a VOIDED row.

**L-3.** Setup: `SeedTransferAsync` (an organisation row closed at 15 June, a second opened, `users.primary_org_id` set to B). Assertion path: step 4b's organisation key. Reds: the two Transfer facts. No other fact has a dated organisation that differs from `users.primary_org_id`, so no other fact moves.

**L-4.** Setup: the agreement-code record moved to start 10 June (profile and organisation cover 5 June). Assertion path: the catch around `GetByEmployeeIdAtAsync`. Red: `RecordGap_...` (the unhandled exception answers 500; the assertion expects the coverage 422). `NoProfileForTheDay_Refused422_NamingTheDay` stays green: no profile is the resolver's null, not a throw.

**L-5.** Setup: `SeedCustomAsync(... part: "FROM_TIME" / "HOURS")`. Assertion path: the `Part` condition of the match. Reds: the two part-day facts. The closure, `ON_REQUEST` and agreement facts stay green (guarded by `Kind`, `PaidMode` and the precedence's agreement match).

**Combination.** L-2, L-3, L-4 and L-5 may share a run: their red sets (voided; the two Transfer facts; the record gap; the two part-day facts) do not overlap, and none touches another's fixture. L-1 runs separately.

**Overlap with CI-M2's plan mutations** (M-16, M-19, M-25 ... M-30, M-34, M-39, M-42): none of them edits the send command's coverage step or reads `customary_days` through it (the M-19 customs recheck, M-34 day bound and M-39 replay live in the customs writer, the Skema day bound and the replay). The Orchestrator checks the frozen lists before pushing.

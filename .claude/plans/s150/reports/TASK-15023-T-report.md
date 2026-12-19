*Saved verbatim by the Orchestrator on 2026-12-02, from the `test-qa` agent's final message.*

TASK-15023-T-REPORT

Commit `d4fc78ca` is on `worktree-agent-a162959974ca4d881`, on top of `86109beb`. It is not merged or pushed. Nothing under `docs/` or `src/**` was touched. The local gate is green, but none of the 20 new AC-2.21 facts has run: they need Docker and are CI-pending.

## In plain words
TASK-15023 changed what the month-send check treats as a working day and as covered. This pass pins that from the spec. 5 June 2026 is an ordinary working day. A whole paid day off given to everyone counts as covered, but a closure day, a part day, an on-request day, a voided custom, another agreement's or organisation's custom, or one stored only on the MAO does not. A day with no profile, or a gap in the records, is refused by name, never a 500. The eight test helpers that asked the dropped table "does my month hold a holiday?" now ask the calendar.

## First action
- HEAD was `86109beb` and the tree was clean. `git log --oneline -3` showed `86109beb`, `7c5a8e4c`, `a022e9b6`.
- The main checkout's local master is `44b587e4`; I did not compare against it, because the dispatch fixes this branch's base.

## Facts
All 20 are in `tests/StatsTid.Tests.Regression/Approval/SendCheckCalendarTests.cs`, class `SendCheckCalendarTests`, `[Trait("Category","Docker")]`, collection `SendCommandMatrix`.

Each fact sends one month via `POST /api/approval/send` (one via `employee-approve`). Absences cover every other weekday. Each fact owns its organisation and employee, so one fact's customs cannot cover another's day. Every fact carries its kind and red conditions in its docstring.

All dates were derived by hand:
- June 2026 opens Monday 1 June and holds 22 weekdays.
- December 2026 opens Tuesday 1 December; 24 December is a Thursday and 25 December a Friday (Juledag), giving 22 expected days.
- Easter 2027 is Sunday 28 March.
- 25 December 2028 is a Monday.

| Fact | Kind | Asserts (spec value) | Fails today because |
|---|---|---|---|
| `June5_EmptyWithNoCustom_Refused_NamingTheDay` | F | 422, `missingDays` = `["2026-06-05"]`, total 22, covered 21 | the table lists 5 June (`init.sql:403`), so the month sends |
| `June5_EmptyWithWholePaidGivenToAllCustom_Sent` | R | 200 `EMPLOYEE_APPROVED` | (holds today too) |
| `CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing` | F | 5 June custom, 10 June empty: missing `["2026-06-10"]`, total 22, covered 21 | today total is 21 and covered 20 |
| `December24_EmptyWithWholePaidGivenToAllCustom_Sent` | F | 200 (25 December empty too) | 24 December is expected and no customs are read |
| `December24_EmptyWithoutCustom_Refused_NamingOnly24December` | R | 422, missing `["2026-12-24"]`, total 22, covered 21 | n/a |
| `December24_ClosureDay_NotCovered` | R | 422, missing `["2026-12-24"]` | n/a |
| `December24_PartDayFromTime_NotCovered` (12:00) | R | same | n/a |
| `December24_PartDayHours_NotCovered` (3.70) | R | same | n/a |
| `December24_OnRequestCustom_NotCovered` (seeded by SQL; the writer refuses it, R-D9) | R | same | n/a |
| `December24_VoidedCustom_NotCovered` | R | same | n/a |
| `December24_CustomOfAnotherAgreement_NotCovered` (AC custom, HK employee) | R | same | n/a |
| `December24_CustomOfAnotherOrganisation_NotCovered` (sibling organisation) | R | same | n/a |
| `December24_CustomStoredOnlyOnTheMao_NotCovered` | R | same | n/a |
| `Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent` | F | A's dated row ends 15 June, B's starts then; A's custom on Fri 12 June, B's on Mon 15 June: 200 | no customs are read, so both days refuse |
| `Transfer_CustomsOnTheWrongSideOfTheTransfer_Refused` | R | B's custom on 12 June, A's on 15 June: 422, missing `["2026-06-12","2026-06-15"]`, total 22, covered 20 | n/a |
| `NoProfileForTheDay_Refused422_NamingTheDay` (profile starts 10 June, a custom exists) | F | 422 naming 5 June | 5 June is a holiday today, so the month sends |
| `RecordGap_Refused422_NamingTheDay_NotAServerError` (agreement record starts 10 June) | F | 422, never 500 | same |
| `HolidayOutside2024To2026_Juledag2028_EmptyDay_Sent` | F | 200 | no 2028 row in the table |
| `EasterHolidays2027_EmptyDays_Sent` (25, 26 and 29 March empty) | F | 200 | no 2027 row in the table |
| `EmployeeApprove_ByIdAdapter_December24WithCustom_Sent` | F | 200 | 24 December is expected and uncovered |

The by-id fact is mine, not in the brief: the second adapter has its own injected services.

## Task-local mutations
The five patches are in `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\mutations-w2a\`:
- `15023-T_L-1.patch` through `15023-T_L-5.patch`
- `EXPECTED.md`, which lists each mutation's red facts by name and gives the CI-M0 colour tables

Each was made in a detached worktree at `86109beb` and compiled (0 errors, `StatsTid.Backend.Api` built once per patch). The worktree is removed and pruned.

| Patch | Mutation | Expected red facts |
|---|---|---|
| L-1 | drop step 4b | the five "sent" or count facts: June 5 sent, counts, December 24 sent, Transfer sent, by-id |
| L-2 | `IsVoided: false` | `December24_VoidedCustom_NotCovered` |
| L-3 | `user.PrimaryOrgId` instead of the dated organisation | both Transfer facts; unique red is the wrong-side one |
| L-4 | remove the `catch` | `RecordGap_...` (500 instead of 422) |
| L-5 | drop the `Part` condition | the FROM_TIME and HOURS facts |

Run L-1 alone: under L-1 the refusing facts stay green, so L-2, L-3 and L-5 would have no unique red. L-2 through L-5 can share a run, because their red sets do not overlap.

Overlap with CI-M2's M-16, M-19, M-25 through M-30, M-34, M-39 and M-42: I found none, by reading the plan rows. The Orchestrator checks the frozen lists.

## The table's readers (13 hits at master)
I re-pointed the eight helpers at `DanishCalendar` with a new shared `tests/StatsTid.Tests.Regression/TestSupport/CalendarAssert.cs`. It asserts, day by day, that `DanishCalendar.IsHoliday` is false for the month. Each remark is rewritten and labelled `// S150 DV-5:`.

No asserted value moved. March 2026, October 2026 and 4 May 2026 hold no weekday holiday in the calendar.

| Helper | Month checked |
|---|---|
| `SelfApprovalGuardTests.cs` (was `:530`) | March 2026 |
| `SendCommandMatrixFixture.cs` (was `:137`) | March 2026 |
| `SendConcurrencyTests.cs` (was `:122`) | March 2026 |
| `LeaverHrOnlySupport.cs` (was `:236`) | 2 to 13 March 2026, the spans its callers use |
| `AllocationGateTests.cs` (was `:365`) | March 2026 |
| `AllocationPredicateCharacterizationTests.cs` (was `:460`) | 4 May 2026 |
| `SendCheckIntervalOnlyTests.cs` (was `:156`) | March 2026 |
| `OrganisationDriftGuardRoutesTests.cs` (was `:925`) | October 2026 |

The other five hits are not mine:
- `tests/StatsTid.Tests.DemoSeed/DanishHolidaysTests.cs:9` and `AllocatedMonthTests.cs:13` belong to TASK-15022-T.
- `tools/.../AllocatedMonthBuilder.cs:14` and `DanishHolidays.cs:9` and `:13` belong to TASK-15022.

`git grep -n danish_public_holidays -- tests/StatsTid.Tests.Regression` now prints nothing. `-- tests tools` prints 5 hits.

`frontend/e2e/helpers/dates.ts:152` still names the table. It is R-D33's and is not edited. Reported, as ruled.

## Census of sending facts (the 20 files)
Command: `git grep -l -E "approval/send|employee-approve" -- tests`. It finds 20 files. No file leans on the old table, so there are no re-pins beyond the eight helpers above.

(b) Expected and unchanged:
- **March 2026 sends**, no holiday in the calendar: `SendCommandBehaviourTests`, `SendCommandNoWriteTests`, `SendCommandAuthorizationTests`, `SendAtomicityTests`, `SendCommandTerminatedSubjectTests` (not in the 20; it uses the base), `SelfApprovalGuardTests`, `SendConcurrencyTests`, `AllocationGateTests`, `SendCheckIntervalOnlyTests`, `S116ApprovalSpecRuntimeTests`, `S120SkemaSpecRuntimeTests`, the Leaver classes, `DepartedSelfServiceTests`.
- **`AllocationPredicateCharacterizationTests`**: sends via the base's March; its helper checks a 4 May case day.
- **`OrganisationDriftGuardRoutesTests`**: October 2026, no weekday holiday.
- **`SkemaCellSupersessionTests`**: March 2025, a one-day employment window, no holiday in that month.
- **`SkemaCellClearTests` (`:539`, `:561`) and `SkemaCellClearRaceTests` (`:74`)**: June 2026, but the employment window is one day (Thursday 11 June or Wednesday 10 June). 5 June is outside the window and not expected.
- **`DesignatedApproverAuthorityTests`**: its June period is for `/reject`, and its one `employee-approve` call is refused for scope before coverage. No send reaches coverage.
- **`WorkTimeProjectionAtomicTests`, `ReportingLineRepositoryTests`**: repository-level, no route send.
- **`DemoWorldPayRun`**: the Orchestrator's, not edited.

No seeded customs appear in the 20 (`git grep customary_days` over them is empty).

## Measured
| Run | Result |
|---|---|
| Build, full `--no-incremental -m:2` | 0 errors, 146 warnings (baseline 146) |
| Unit | 2114 / 2114 |
| DemoSeed | 180 / 180 |
| Regression `Category!=Docker` | 186 / 186; the lock census is among them and stayed green |
| GOLDEN-CHECK against `7c5a8e4c` | prints nothing |
| `git diff --stat 86109beb HEAD -- src tools docker frontend` | prints nothing |

I did not re-run the Regression `Category!=Docker` suite on the committed tree. The test sources were unchanged between that run and the commit.

My first build gave 147 warnings, because my own `ExecAsync` added a CA2100. I reused `S120ContractAssert.ExecAsync` instead, which brought it back to 146.

## Brief contradictions
- **(a) "None [of the four June files, or any of the 20] names a year outside 2024–2026."** Verified for sends, but not literally true. `SelfApprovalGuardTests.cs` uses 2020 to 2023, 2027 and 2028 as year blocks (`:265`, `:286`, `:306`, `:326`, `:445`, `:468`). Every one of them calls `/approve` or `/reopen` on a seeded period, not `/send`, so none reaches the coverage check.
- **(a) Line numbers:** every cited line matched, except that the eight `:NNN` locations came from master and are now different after my edits.
- **(a) Brief's "March 2026 and October 2026 hold no weekday holiday":** confirmed by the helpers asserting it against the calendar.
- **(b) Required behaviour:** none.

## Declared deviations
- I added one fact not listed (`EmployeeApprove_ByIdAdapter_...`) and a shared helper `CalendarAssert.cs`.
- No renamed tests, and no re-pinned expected values.
- The patch file names follow the dispatch (`15023-T_L-<n>.patch`), not the `task-local-...at-<tip>` name in the brief.

## Not built / not checked
- Not run: every Docker fact, which is CI-pending. They were written to compile and to be correct by reading, not run. The Docker facts' schema assumptions (`organizations`, `user_organisations`, `customary_days` columns) were read from `init.sql`, not executed.
- Not built:
  - Store Bededag before 2024 (Friday 5 May 2023, which the table never held).
  - A custom with a validity window (`valid_to` past or `valid_from` after the day).
  - A recurring-form custom (`recurring_month`/`recurring_day`).
  - A hire or leave-window case.
  - A record gap on the organisation row; it throws the same exception as the agreement one, so one fact covers it.
- No fact exercises the two registered shortcuts (`ApprovalEndpoints.cs:2240`, `:2267`), as ruled.

## Found, not fixed
- `src/SharedKernel/StatsTid.SharedKernel/Exceptions/EmployeeProfileNotFoundException.cs:3-9`: its comment says the resolver never throws it. This is already in TASK-15023's report, not new.
- `frontend/e2e/helpers/dates.ts:152`: still names the dropped table (R-D33).

## Shortcuts taken
None.

## Gate results
1. Build: 0 errors, 146 warnings.
2. Unit 2114, DemoSeed 180, Regression `Category!=Docker` 186, all green. The lock census is among the 186 and stayed green.
3. GOLDEN-CHECK: empty.
4. `git diff --stat 86109beb HEAD -- src tools docker frontend`: empty.
5. Census: classified above.

The same report is not saved as a full text file; `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15023-T-report.md` holds only a pointer line. This message is the report of record.

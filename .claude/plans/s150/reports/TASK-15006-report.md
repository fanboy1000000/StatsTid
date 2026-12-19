TASK-15006-REPORT

*Saved by the Orchestrator on 2026-12-02. This is a faithful condensation; the full text is in the agent transcript.*

**Branch `worktree-agent-a347ac185a15eaf6e`.** Two commits, `2edb8492` and `a9ec74ce`, on `c8972005`: 11 test files, +416 / −64. Not pushed. The diff against `c8972005` touches no `src` or `frontend` file.

## In plain words

The new tests run the wave's two worked examples the way an administrator would: publish the lower weekly norm through the real publish route, then let payroll calculate. All of them are Docker facts, so they wait for CI. Everything that can run locally passes.

## Facts (all Docker, CI-pending)

**`Qual284RegisterExampleTests.EndToEnd_RealPublish_ClosesZero`**, a theory of 3 (vacation, sick, unpaid leave), kind F.
- **Setup:** an HK employee with 7.4 h on each of June's 22 weekdays. The Backend clock is Mon 6 July 2026. A draft of HK/OK26 at 35 h, dated 1 June, is published through the real route, then June is calculated and exported.
- **Hand derivation:**
  - Each planned day is 7.00 h and is allocated 7.00 h.
  - `ABSENCE_CALC` is 22 × 7.00 = 154.00 h.
  - Flex closes at its opening, 10.00.
  - Each clip is (date, type, 7.4, 7.0).
  - For vacation, the stored use is 7.00 / 7.00 = 1.0000 on all 22 rows, and the year's use stays 22.0. A raw division would give 1.0571 and a year's use of 23.2571.
- **Red at `784d8a39`:** 162.80 h, and no clip list.

**`Qual284ZeroUseTests.Sick37Vacation37_Planned37_VacationZeroUseNoLineNamed`** (kind F).
- **Setup:** sick 3.7 h and vacation 3.7 h on Wed 10 June, the vacation stored at 0.5000. The other weekdays carry 3.7 h of work. The norm is published at 18.5 h from 1 June.
- **Hand derivation:**
  - Planned is 3.70 h. Sick is served first, so vacation is allocated 0.
  - The publish re-derives the use to 0 and writes one `EntitlementBalanceRevalued`: `CONFIG_PUBLISHED`, `usedDelta` −0.5, one replacement of 0.
  - Payroll pays sick 3.7 h and writes no vacation line.
  - The clip is (10 June, VACATION, 3.7, 0). Flex closes at 10.00.
- **Red at `784d8a39`:** the use stays 0.5000, a 3.7 h VACATION line is emitted, and there is no clip list.

**`Qual284RegisterExampleTests.PayrollHalf_UntrackedMonth_ExportEventStillNamesTheClippedRow`** (R-5a-3; kind N; `15006/L-3`).
- **Setup:** the ledger starts in July, and June holds one 7.4 h vacation row on Mon 1 June at 35 h.
- **Expected:** the clip is (1 June, VACATION, 7.4, 7.0), and `PayrollExportGenerated` names it with null or absent balances.
- **Red condition:** the ruling's `flex is { IsUntracked: false } ? flex.ClippedAbsences : null`.

**R-5a-46, in `SkemaFullDayOnlyGuardTests`:**
- **New `FullDay_CrossOkVersion_VacationFlagOnOk24Only_GuardReadsTheAbsenceDatedConfig`** (N; `15006/L-1`). `full_day_only` is TRUE on AC's OK24 VACATION row only. An OK26-live employee posts 3.7 h of VACATION on Mon 9 March 2026, an OK24 date. The answer is 422 `absence_full_day_only` with `requiredHours` 7.4, and nothing is written.
- **New `FullDay_CareDayConfigSoftDeleted_PartDayCareDay_Rejected422_NothingWritten`** (R; the existing `15003-T/L-6`). Both CARE_DAY configs are closed and 3.7 h is posted; the answer is 422 with 7.4.
- **Renamed:** `FullDay_CrossOkVersion_GuardReadsAbsenceDatedOkConfig` → `FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74`. The false "discriminator" paragraph is removed.
- **Renamed:** `MonthGet_NoDatedConfigCoversTheDate_ServesFullDayOnlyForCareAndSenior` → `…ForCareDay`. The 1960 birth date is dropped, and the SENIOR_DAY config is left alone.
- **The 2099 fixture's docstring is reworded:** it matches the soft-delete state only on the dated read, and the quota check is not skipped there.

**R-5a-58.**
- `SettledWorklistTriggerAsync(emp, publishEventId)` asserts that both triggers have kind `CONFIG_PUBLISHED` and the publish's own event id.
- `15006/L-2` gives the date-path trigger a fresh id. The count and the pick stay green, and the event-id assertion fails.
- `PublishWeeklyNormAsync` returns the config id, and `PublishEventIdAsync` is added.

**R-5a-4, R-5a-5 and R-5a-6 are applied as ruled.**
- The bare M-7 is relabelled at `DayAllocationCaseTableTests.cs:43` and `:104` (the brief said `:98`), and M-8 at `EvaluateAbsenceAllocationRouteTests.cs:35` and `:225`.
- The stale v3 name is corrected.
- The red-explanation parenthetical is fixed.
- The split-month fact asserts exact dates and hours per call.
- The Smoke cleanup deletes by `event_id` and logs a failed delete.

**Fixture helpers** in `Qual284PayrollFixture`:
- an optional `feriedage` on `SeedStoredAbsenceAsync`;
- `SeedVacationBalanceAsync`, `StoredUseAsync`, `SeedHkFlexAndApprovalsForJuneAsync` and `PublishClock`.

## Obligation 1: colours under the CI-M0 mutations

These are read from each patch against the facts' paths. None was run.

| Fact | M-8, 9, 10 | M-11, 12 | M-13 | M-36, 37, 40, 45, 47 |
|---|---|---|---|---|
| Zero-use end to end | . | . | **R** (use stays 0.5000) | . |
| Register theory ×3 | . | . | . (see contradiction 1) | . |
| Untracked month | . | . | . | . |
| The Skema full-day facts (two new, two renamed; corrected by the Orchestrator at Step 5a) | . | . | . | . |
| R-5a-58 (`BackdatedPublish_…`) | . | M-11 R (existing) | M-13 R (existing) | M-36, M-40 R (existing) |

- **Unique reds:** none of this task's facts is a mutation's only red. M-13's unique red stays 15004-T's `AgreementConfigPublish_Rederives`.
- **Frozen list:** M-13's frozen list gains the zero-use fact.
- **Own mutations:**
  - L-1 reddens only the VACATION-flag fact.
  - L-2 reddens only `BackdatedPublish_SkippedReported_ReversalRederives`.
  - L-3 reddens only the untracked fact.
  - L-4 (`entries.Take(1)` in `CallAbsenceRuleAsync`) was **run locally**: `SplitMonth_EachAbsenceCallCarriesItsOwnSegmentsConfigAndEntries` failed ("Expected [02-03 … 13-03], Actual [02-03]"), and so did `AbsenceCall_CarriesTheSegmentsConfigAndEntries`.
- **Patches:** stored as `.claude/plans/s150/ci-m0/task-local-15006_L-{1,2,3,4}.at-a9ec74ce.patch`. L-1, L-2 and L-3 compiled but were not run. All 24 stored patches pass `git apply --check` at `a9ec74ce` (checked by the Orchestrator).

## Brief contradictions (each ruled by the Orchestrator, see SPRINT-150.md)

1. **M-13 cannot reach the register example.** The seeded 7.4/7.4 and the re-derived 7.0/7.0 are both 1.0, and `RederiveIntervalAsync` skips a group whose rows did not move. The zero-use fact (0.5 → 0) is M-13's end-to-end fact, and the theory stays as a guard against the raw 1.0571.
2. **R-5a-46's red condition needs both read sites.** Changing only `SkemaEndpoints.cs:1394` is neutralised by the in-lock guard (`:1570`, `:2931`). L-1 replaces the read at both.
3. **R-5a-4's line:** `:104`, not `:98`.
4. **Naming:** the register theory's name is the agent's own; the zero-use name is the brief's.

## Declared deviations

- **The two renames above.**
- **Helper signatures:** `PublishWeeklyNormAsync` now returns `Task<Guid>`, and `SettledWorklistTriggerAsync` takes the publish event id.
- **The clock** is Mon 6 July 2026, not 10 November, so that the year-2025 vacation counting stays inside its holiday year.

## Not checked

- **No Docker fact was run.**
- **The real publish route's acceptance of the 18.5 h and 35 h draft body is unverified.** The body differs from the seeded HK row in overtime threshold 100 (44 vs 40), supplements off and `UDBETALING`. None of those can move these months; CI will show it. *(Orchestrator correction at Step 5a, from Fable's review: the body also differs in on-call, call-in and travel being off, rest derogation off and employee compensation choice off, `ConfigDateValidationTests.cs:101-143` against `init.sql:1646`; none of those can move these months either.)*

## Gate

- **Build:** 0 errors, 146 warnings.
- **Tests:** Unit 1973, DemoSeed 180, Regression `Category!=Docker` 186.
- **Golden check:** empty against `784d8a39` and `c8972005`.
- **`src` / `frontend` diff:** empty.

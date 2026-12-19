*Saved verbatim by the Orchestrator on 2026-12-08, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

## R-D65 addendum (with R-5a-142 item 1)

**In plain words.**
- **Team overview.** When the part-time-fraction read fails, a person whose records cover the month still gets their own norm. Only a day that no record covers falls back to full time. The renamed fact pins the first half and the new fact pins the second.
- **R-5a-142.** A new fact pins the blocker: the save accepts unpaid leave next to a kept care day, and pay then allocates that leave 0. It is red at the current tip, as ordered, until `backend-infrastructure` lands the fix.

### Commits
On `worktree-agent-aa59245cabc2be51b`, on top of `d1c709ff`, not merged or pushed, and only under `tests/**`:
- `2d4e56be` (R-D65): `TeamOverviewAggregateTests.cs`
- `f603ee22` (R-5a-142): `SkemaDayAsPayCountsItTests.cs`

### The facts and their expected values
**1. Re-pin, labelled `// S150 R-D65:`.**
- **Renamed:** `TeamOverview_ProfileReadFails_FallsBackToFullTime_No500` is now `TeamOverview_ProfileReadFails_RowsKeepTheirOwnNorm_No500`.
- **Expected, March 2026 (22 weekdays, no public holiday):**
  - the 0.811 employee: 22 × round(37 × 0.811 / 5, 2) = 22 × 6.00 = **132.00**;
  - the full-timer: 22 × 7.40 = **162.80**.
- **Docstring rewritten:**
  - the 200 and the roster are Kind N; their red is the named mutation that removes the try/catch;
  - the two norm values are Kind R, because they equal the healthy host's.

**2. New fact, Kind R:** `TeamOverview_FractionReadFails_OnlyTheDayNoRecordCoversFallsBackToFullTime_13340`.
- **The uncovered day:** I seeded one agreement-code row for the 0.811 employee by SQL, starting Tuesday 3 March 2026, before the host first boots. That leaves Monday 2 March with no covering record. The fixture already seeds its users and organisation rows the same way. The boot seeder adds no other row because the user already has an open one, and the fact asserts that the stored rows are exactly that one.
- **Expected, worked by hand:** the 21 covered days are 6.00 each, 126.00.
  - On the healthy host, 2 March uses the month-end fraction, 6.00, so the total is **132.00**.
  - On the failing host, 2 March uses 1.0, 7.40, so the total is **133.40**.
  - The full-timer is 162.80 on both hosts.

**3. New fact, Kind F-pending-fix, labelled `// S150 R-5a-142:`:** `SkemaDayAsPayCountsItTests.UnpaidLeaveBesideAKeptCareDay_AfterTheFractionIsRaised_Refused_MaxHoursZero`.
- **Steps:**
  1. An HK employee at fraction 0.5 saves a `CARE_DAY` of 3.70 h on Wednesday 10 June 2026. It is accepted (3.70 is the whole day at 0.5).
  2. The fraction is back-dated to 1.0 from Monday 1 June, so 10 June now plans 7.40.
  3. The employee posts `LEAVE_WITHOUT_PAY` 3.70 h on 10 June, without re-posting the care day.
- **The back-date uses a real writer:** `PUT /api/admin/employee-profiles/{id}` with `If-Match` set to the profile version, called as a GlobalAdmin. No SQL was needed.
- **Expected:** 422 `paid-absence-day-bound`, `plannedHours` 7.40, `maxHours` **0**, and only the care day stays stored. Pay gives the kept whole care day all the room left (7.40), and unpaid leave comes last, so it gets 0.
- **Without a care day:** the same leave on Thursday 11 June is accepted, since min(3.70, 7.40) = 3.70.

### Cluster runs
A fresh PostgreSQL 16 cluster on port 55650, and a probe worktree at `d1c709ff` carrying my files. Both are now stopped, deleted and removed.

| Run | Result |
|---|---|
| All of `TeamOverviewAggregateTests` (28 facts) plus `S120SkemaSpecRuntimeTests.Month_Get200_FullCompositeTree_ApprovalNullBranch`, whose spec check now binds to `days` | 29/29 green, including the renamed fact and the new one |
| `SkemaDayAsPayCountsItTests`, unmutated (15 facts) | 14 green; the R-5a-142 fact red, as required |

The R-5a-142 fact fails at step 3 with `expected the day-bound 422, got 200: {"saved":1}`. Its earlier steps passed: the care day at 0.5, the writer's 200, planned 7.40, and the 11 June leave.

### Mutation (15050-T/L-11)
- **The change:** in `ApprovalEndpoints.cs`, the row's stand-in fraction `: 1.0m` became `: datedRecords.On(r.EmployeeId, monthEnd).Record?.PartTimeFraction ?? 1.0m`.
- **Result:** the new fact goes red with `Expected: 133,40 Actual: 132,00`. The renamed fact and `TeamOverview_PartTime0811_NormExpected132` stay green. The mutation was reverted afterwards.

### The leaver flake
`StatsTid.Tests.Regression.Balance.LeaverAccrualEndCapTests.Summary_LeaverVacationEarned_StopsAtLeaveMonth(year: 2026, month: 2, expected: "12.50")`, the data row `[InlineData(2026, 2, "12.50")]` at `LeaverAccrualEndCapTests.cs:87`.
- It answered `Expected: OK Actual: NotFound` once in my wide parallel run, then passed when run alone. Not traced.

### Gate
- Build: 0 errors, 145 warnings, from a full rebuild. An incremental build had shown 144.
- Unit 2293/2293. DemoSeed 203/203. Regression `Category!=Docker` 220/220.
- GOLDEN-CHECK prints nothing, and nothing outside `tests/**` has changed since `d1c709ff`.
- The R-5a-142 fact is red on purpose until the fix lands; I'll show it green when asked.

The addendum is appended to `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-T-report.md`.

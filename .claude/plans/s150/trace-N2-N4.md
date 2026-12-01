# S150 trace — cycle-2 NOTEs N-2 and N-4, ordered as evidence by the adjudicator (trace agent, 2026-12-01, verbatim)

**N-2: PROVED.** Nothing in the Skema save refuses a date just because its holiday year is settled. A save can therefore reach such a date whenever its month is not locked.

- **Month lock is the only gate on dates.** The save reads the month's approval row (`SkemaEndpoints.cs:872`) and refuses only if `ApprovalPeriodSaveLock.IsPeriodLockedForSave` is true (`ApprovalPeriodSaveLock.cs:30-31`). That means status `EMPLOYEE_APPROVED` or `APPROVED`. The same test runs again inside the lock (`SkemaEndpoints.cs:2630-2635`). A month with no row, or in `DRAFT`, `REJECTED` or legacy `SUBMITTED`, is writable.
- **Every date is pinned to the requested month.** Absence and work-time dates outside it get a 400 (`SkemaEndpoints.cs:1015-1036`).
- **The save never looks at settlement.** `SkemaEndpoints.cs` contains no query of `vacation_settlements` and no use of `EntitlementPeriodResolver` as a lock. The only "settle" hit is a comment at line 2496, about the employee-record deactivation race.
- **`payroll-locked` is not a Skema guard.** It lives only in the reopen endpoint (`ApprovalEndpoints.cs:2071-2090`).
- **Settlement and approval are independent clocks.**
  - A year-end close runs only once the entitlement year's 31 December boundary has passed (`SettlementCloseService.cs:851`, `:1020-1026`; boundary per `EntitlementPeriodResolver.cs:28-31`).
  - Under the "Month ≥ 9" rule, a date from Sep E to Aug E+1 belongs to year E (`EntitlementPeriodResolver.cs:120`). Year E is therefore settled in January E+2, while those months can still be open.

**Input sequence:** an employee has no `APPROVED` or `EMPLOYEE_APPROVED` row for March 2026, so it is unsent, `DRAFT` or `REJECTED`. Year 2025 (Sep 2025 to Aug 2026) is settled after 31 December 2026, by the poll-driven year-end close. The employee then saves VACATION on 2026-03-10 through `POST /api/skema/{id}/save`, and it passes.

**Existing guards that narrow it.**
- `DepartedSubjectWriteFloor` blocks a leaver editing their own record (`DepartedSubjectWriteFloor.cs:94-110`). Termination settlements therefore mostly can't be reached by the employee.
- Active employees have no equivalent guard.

**The codebase already knows this risk.** The backdate worklist raises `SETTLED_YEAR` rows for settled years touched by corrections (`HrBackdateWorklistRepository.cs:750-756`, `:821-829`). Skema has no such hook, so the planned fix needs its own guard or a worklist raise.

**N-4: world 47's Dec 2025 holds vacation on 26 December, and the wrap rule moves it to Mon 29 December.**

I ran the generator in-process: `new DemoGenerator("smoke", 47, 2026-01-15).Generate()` (the PIN-1 world, `PinnedWorlds.cs:17`, `:23`). I used the prebuilt `tools/StatsTid.DemoSeed/bin/Debug/net10.0/StatsTid.Tools.DemoSeed.dll`, dated 2026-11-30 and newer than `DemoGenerator.cs` (2026-11-25). The runner is in the scratchpad at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\a53199d4-d7a2-4817-b112-717c0da76e21\scratchpad\trace-n2n4\run\Program.cs`. The golden file holds no dates, so this run is the only source.

`demo_styx1_0016`, Dec 2025, outcome APPROVED:

| Date | Day | Type |
|---|---|---|
| 2025-12-10 | Wed | VACATION |
| 2025-12-22 | Mon | VACATION |
| **2025-12-26** | Fri (public holiday) | VACATION |

`PickNonBoundaryWeekday` skips only weekends and the 1st and last day (`DemoGenerator.cs:656-668`), so it lands on holidays. The refinement report's inference was right (`.claude/plans/s150/REFINEMENT-s150-stage1-r1-report.md:16`).

**Where the wrap rule puts it.**
- 27 and 28 December are Sat and Sun, which the rule skips.
- 29 December (Mon) is free: it is not used, not a holiday and not a boundary day. Result: **26 Dec → 29 Dec**.
- 30 December would be the fallback. 31 December is the excluded last day.
- 24 December is not a holiday under ADR-043 D9, so it is eligible if the rule needs it.

**Other holiday-landers in world 47.** The same scan found three more:
- `demo_styx1_0002`: 26 Dec VACATION, REJECTED month. It also moves to 29 Dec.
- `demo_styx1_0004`: 25 Dec SICK_DAY, EMPLOYEE_APPROVED. It moves to 29 Dec (26 is a holiday, 27 and 28 are the weekend).
- `demo_styx1_0030`: 25 Dec CARE_DAY, REJECTED. It also moves to 29 Dec.

Only 0016 is in an APPROVED month, so only its move changes the pinned pay golden (`demo-2026-01-15.golden.txt`).

**Risks and gaps.**
- Moving 0016's day changes which days it works, and the pay golden's NORMAL_HOURS lines for 0016 will shift. Re-pin deliberately.
- I did not test the wrap rule itself, since it is not implemented; the placement above is derived by hand.
- Any rule change must not consume extra RNG draws, or every later draw in the world shifts. `DemoPinSeedSelectionTests` (`DemoPinSeedSelectionTests.cs:25-44`) would then flag a changed APPROVED count or a different first qualifying seed.

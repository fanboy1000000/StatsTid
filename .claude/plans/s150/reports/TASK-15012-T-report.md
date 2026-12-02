TASK-15012-T-REPORT

The full report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15012-T-report.md`, with per-fact derivations and the colour table. This message is the same report in compact form.

Branch `s150-15012-t`, tip `ca0604f5`: two commits on `93e09b43`. Only `tests/**` changed, and `git diff --stat 93e09b43 HEAD -- src` prints nothing. Nothing is pushed, merged, or edited in `docs/api/openapi.json`.

## In plain words
This pass proves the HR-facts changes work and can fail.
- **Paid months on HR's worklist:** five facts, one per kind of write (create, correct in place, supersede, void, replace).
  - Each lists from one day before the first day the flex membership changed.
  - Off from 1 June lists May. Cancelling or replacing a change scheduled for 1 July lists June.
  - A month paid ahead of the calendar is listed too (no upper bound, no "today" cut-off).
  - A change that moves no day (a regime-only edit, "not recorded" turned into "on") lists nothing.
- **Also covered:** future dates, void and replace, and the refusal that names the scheduled change.
- **Who may do it:** no one on their own facts, no one outside the person's organisation or below HR, and a mixed-role actor is not admitted. A foreign, voided or unknown row id answers 404, and organisation drift under the lock answers 409.
- **Taking turns with payroll:** the lock census lists the three routes, and each has a wait fact.
- **Proof the facts can fail:** M-16 turns 8 of the 13 new Unit facts red, observed locally.
- **Not proven here:** Docker does not run on this machine, so every route fact is CI-pending (compiled, never run).

## First action
`git checkout -B s150-15012-t 93e09b43`. `git log --oneline -3` printed `93e09b43` (TASK-15012), `19cf6280`, `da7b2399`.

## Facts
- **Unit** `tests/StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs`: 13 facts of kind N. They pin `HrFactsReachStart` directly for create, supersede, in-place undo, void with and without a predecessor, replace, regime-only, null to on, earliest differing day, a row end with no start, identical timelines, and a row that is only voided.
- **Docker** (kind F unless marked R), CI-pending:
  - `HrFactsReachTests`: 8 facts.
  - `HrFactsForwardDatingTests`: 4 methods, 5 cases.
  - `HrFactsVoidReplaceTests`: 34 cases.
  - Three lock wait facts in `PayInputsLockCensusTests`.
  - Shared base `HrFactsWriteTestBase` (clock Tuesday 30 June 2026). Exports are seeded by SQL after each fact's set-up writes, so each fact counts only its own write's triggers.

`HrFactsReachTests`, with the month derived by hand:

| Kind | Old timeline | New timeline | First differing day | Day before | Listed |
|---|---|---|---|---|---|
| Create | no row | off from Mon 1 Jun | 1 Jun | Sun 31 May | May |
| Supersede | on from 2 Mar | off from 1 Jun | 1 Jun | 31 May | May |
| In-place undo | off from 1 Jun | on from 1 Jun | 1 Jun | 31 May | May |
| Void | scheduled off from Wed 1 Jul | voided; the "on" row open again | 1 Jul | Tue 30 Jun | June |
| Replace | off from 1 Jul | off from Wed 15 Jul | 1 Jul | 30 Jun | June |

- **R-D26 facts:** May, June and July all exported lists all three (July is after the clock). A change wholly in the future, off from 15 July with July exported, lists July with `effectiveFrom` 2026-07-14.
- **No-change fact:** a regime-only edit and a null-to-on edit list nothing.
- **Each kind fact asserts:** the exact rows, one trigger each, kind `HR_FACTS_CHANGE`, the event id equal to the write's own `EmployeeHrFactsChanged`, `effectiveFrom`, the actor, and no figures.
- **Other facts:**
  - **Forward dating:** a future save succeeds, and the GET shows `liveFactsId`.
  - **Scheduled-row refusal:** 400 `BEFORE_SCHEDULED_ROW` with `nearestValid` ["2026-07-01"] and `scheduledFactsId`.
  - **Void and replace:** audit, event (R-D21), predecessor reopened or ended, the token continuing after a void so a stale `If-Match` answers 412, and 409, 404, 428 and 412 refusals.
  - **Voided reads:** every ACTIVE read skips a voided row, while `ReadHighestVersionAsync` deliberately does not.

## Census
The row `EmployeeHrFactsEndpoints.cs`, Exclusive, n₂ = 3, disposition `EXCLUDED: membership is not allocation`, labelled `// S150 P-9 (REF:170):`. Totals are 14 + 4 + 3 = **21 exclusive, 3 shared**, and the static census is now green.

## M-16
- **Patch:** `plan-M-16.by-15012-T.at-ca0604f5.patch` in the scratchpad reports folder. It changes `BackdateWorklistDerivation.HrFactsReachStart`'s return line (`:1061`) from `day.AddDays(-1)` to `day`.
- **Observed locally** (detached worktree at `332f2a16`, same `src`): 8 Unit facts red, 5 green. The 5 green are the ones where nothing differs, so the line is never reached.
- **Docker kind facts, by reasoning:** all five go red under M-16, not only the frozen list's in-place update and void. Create, supersede and replace go red on these dates too. Both R-D26 facts also go red.
- **Colour table:** setup runs the HR-facts PUT, void and replace routes and the worklist writer, with exports seeded by SQL and no payroll host. Assertions read worklist and outbox rows. The unique red is the kind facts' month and `effectiveFrom` assertions plus the 8 Unit facts. M-19, M-25 to M-30, M-34, M-39 and M-42 touch customs, payroll's stale-month walk, the migrator or the CHECK, none of which these fixtures run. M-16 has a unique red.
- **Task-local, Unit, observed:**

| Mutation | What it changes | Red facts |
|---|---|---|
| L-1 | compares raw flags | 2 |
| L-2 | skips row ends | 1 |
| L-3 | counts voided rows | 5 |

L-1 leaves the regime-only fact green, so no claim is made for it. The patches are `task-local-15012-T_L-{1,2,3}.at-ca0604f5.patch`.

## The consult's negative list
1. Out of scope, void and replace: `ScopeNotCoveringThePerson_403` (three scope arms per route).
2. Self at every role, GlobalAdmin included: `SelfWrite_403`, including a no-`If-Match` arm that answers 403, not 428.
3. A foreign row id: `AnotherPersonsRowId_404_NeitherPersonChanges`.
4. A voided id: `VoidedId_AndUnknownId_404`.
5. Mixed role: the `MixedRoleLeaderOverTarget` arms.

Also added: `BelowThePolicy_403` and the drift 409 on both routes. Every 403 asserts `{error:"Access denied", reason}`, and the self reason is checked against a date pattern.

## Re-pinned values
- `FutureDate_400_NothingWritten` is renamed `FutureDate_Accepted_StoredAsAScheduledRow` and labelled `// S150 P-10 (REF:171):`. It now expects 200, ETag "1", an open row from 2026-12-01, one CREATED audit row and one event.
- `S148HrFactsSpecRuntimeTests`'s key set gains `liveFactsId`, plus a non-empty-Guid check. Its OpenAPI matcher stays red until your REGEN.
- The `EmployeeHrFactsTests` class docstring and R-D26's two stale comments are corrected.
- No other expected value moved.

## Measured and gate
- **Build:** `dotnet build StatsTid.sln -m:2` gives 0 errors and 146 warnings, none in a changed file. I ran it twice, with the same result.
- **Unit:** 2064 / 2064 (2051 + 13).
- **DemoSeed:** 180 / 180.
- **Regression `Category!=Docker`:** 186 / 186, up from 185 / 186, so the lock census is green.
- **GOLDEN-CHECK:** prints nothing.
- **`git diff --stat 93e09b43 HEAD -- src`:** prints nothing.
- **Machine:** no MSB4166. `dotnet build-server shutdown` was run, and the mutation worktree is removed and pruned.
- **Docker facts:** CI-pending.

## Brief contradictions
- The cited lines are stale, as TASK-15012's report also found. `EmployeeHrFactsTests.cs:580-599` is `:632-645`. `PayInputsLockCensusTests.cs:1009-1091` is `:1112-1199`.
- M-16's frozen list names only the in-place-update and void kinds, but all five go red (see M-16).

## Declared deviations
- **Renamed:** `FutureDate_400_NothingWritten` → `FutureDate_Accepted_StoredAsAScheduledRow`.
- **Dropped:** the `9999-12-31` arm. TASK-15012 kept no ceiling and the spec names none, so no refusal is pinned.
- **Visibility changes in `EmployeeHrFactsTests.cs`:** some constants and assertion helpers became `internal`, and `RaceUsersRowAsync` gained a static overload that the three existing calls go through. Both let the new classes reuse them with no behaviour change.
- **Audit JSON `status` key:** it comes from TASK-15012's report (its deviation 4), not the spec. CI will show if it is spelled differently.

## Not built / not checked
- Not run (Docker): every route fact, M-16's Docker reds, and PIN-1.
- Not pinned: the S145 R5(a) boundary-week case, and the `MinValue` guard (no spec value).
- No `shortcut(pending)` introduced.

## Found, not fixed
No new production defect observed, though Docker behaviour is unverified. The R-5a-94 reopen deadlock is TASK-15012's recorded finding and is not pinned here, as ruled.

## Shortcuts taken
None.
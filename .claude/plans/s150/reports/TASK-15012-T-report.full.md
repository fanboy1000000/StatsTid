TASK-15012-T-REPORT

Branch `s150-15012-t`, tip `ca0604f5` (two commits on TASK-15012's `93e09b43`: `332f2a16`, `ca0604f5`). Tests only; `git diff --stat 93e09b43 HEAD -- src` prints nothing. Not pushed, not merged. `docs/api/openapi.json` not touched.

## In plain words (for a product manager)

TASK-15012 made the HR-facts screen's writer take turns with payroll, accept future-dated changes, cancel (void) or swap (replace) a scheduled change, refuse a save dated before a scheduled change, and list already-paid months on HR's worklist. This pass writes the proofs.
- **Which paid months HR is told about** (five facts, one per kind of write: create, correct in place, supersede, void, replace). Each starts one day before the first day whose flex membership changed. Off from 1 June lists May; cancelling or replacing a change scheduled for 1 July lists June. Also pinned: a month already paid ahead of the calendar is listed too (there is no upper bound and no "today" cut-off), and a change that moves no day (a regime-only edit, "not recorded" turned into "on") lists nothing.
- **Future dates, void, replace, and the refusal that names the scheduled change.**
- **Who may do it.** Nobody on their own facts (LocalHR and GlobalAdmin), nobody outside the person's organisation or below HR, a mixed-role actor is not admitted, another person's row id or a voided or unknown id answers 404, and a person moved to another organisation while HR was saving gets the drift 409.
- **Taking turns with payroll.** The lock census lists the three HR-facts routes (21 exclusive, 3 shared) and each route has a wait fact.
- **Proof the facts can fail.** M-16 ("list from the write's date, not one day before") turns 8 of the 13 new Unit facts red here, and every one of the five Docker kind facts by reasoning (CI to confirm).

**Not proven here:** Docker does not run on this machine. Every route fact is CI-pending (compiled, never run).

## First action

`git checkout -B s150-15012-t 93e09b43`; `git log --oneline -3` printed `93e09b43` (TASK-15012), `19cf6280`, `da7b2399`.
## Files (all `tests/**`)

- NEW `tests/StatsTid.Tests.Unit/Worklist/HrFactsReachStartTests.cs`: 13 Unit facts.
- NEW `tests/StatsTid.Tests.Regression/Config/HrFactsWriteTestBase.cs`: shared host (clock Tuesday 30 June 2026), clients, requests, reads, `TrailAsync`.
- NEW `.../Config/HrFactsReachTests.cs` (8 Docker facts), `HrFactsForwardDatingTests.cs` (5 Docker facts over 4 methods), `HrFactsVoidReplaceTests.cs` (the void/replace/guard/voided-reads facts).
- EDIT `.../Config/EmployeeHrFactsTests.cs`: `SelfReason`, `DriftError`, `ScopeReason`, `AssertDeniedAsync`, `AssertFieldRefusalAsync`, `AssertDriftAsync` made `internal` (no behaviour change); `RaceUsersRowAsync` gained a static `internal` overload the three existing calls go through; the re-pin and the class docstring (below).
- EDIT `.../Concurrency/PayInputsLockCensusTests.cs`: the census row, the totals, three Docker wait facts.
- EDIT `.../Contracts/S148HrFactsSpecRuntimeTests.cs`: key set gains `liveFactsId`.
- EDIT two stale comments (R-D26): `Worklist/HrBackdateWorklistRepositoryTests.cs:21`, `EmployeeProfile/ProfileRecreateRouteTests.cs:1240-1241`.

## Each fact

Seeding: exported months by SQL (`payroll_export_records`, the shape of `CustomaryDayWriteTestBase.SeedExportAsync`), always AFTER the set-up writes so a set-up write lands no worklist row. Set-up writes go through the real routes.

### `HrFactsReachTests` (Docker, F, CI-pending; red today = no HR-facts write lands a worklist row)
Each asserts: exactly the expected `EXPORTED_MONTH` rows, one trigger each, kind `HR_FACTS_CHANGE`, `eventId` = the write's own `EmployeeHrFactsChanged` (the person's latest event, action asserted), `effectiveFrom`, actor, no figures.

| Fact | Old timeline | New timeline | Earliest differing day | Day before | Listed |
|---|---|---|---|---|---|
| `Create_OffFrom1June_ListsMay` | no row (on everywhere) | off from Mon 1 Jun | 1 Jun | Sun 31 May | May 2026 |
| `Supersede_OnThenOffFrom1June_ListsMay` | on from Mon 2 Mar | on to 1 Jun, off from 1 Jun | 1 Jun | 31 May | May |
| `InPlaceUpdate_UndoOffFrom1June_ListsMay` | off from 1 Jun | on from 1 Jun | 1 Jun | 31 May | May |
| `Void_ScheduledOffFrom1July_ListsJune` | on to 1 Jul, off from Wed 1 Jul | on open; scheduled row VOIDED | 1 Jul | Tue 30 Jun | June |
| `Replace_OffFrom1JulyBecomesOffFrom15July_ListsJune` | on to 1 Jul, off from 1 Jul | on to Wed 15 Jul, off from 15 Jul | 1 Jul (differ 1-14 Jul) | 30 Jun | June |
| `ChangeFromMay_ListsEveryLaterExportedMonth_AheadOfTheCalendarToo` (R-D26) | no row | off from 1 Jun; May, June, July exported | 1 Jun | 31 May | May, June, July (July is after the clock) |
| `ChangeWhollyInTheFuture_ListsTheMonthExportedAhead` (R-D26) | no row | off from Wed 15 Jul; June, July exported | 15 Jul | Tue 14 Jul | July only (effectiveFrom 2026-07-14) |
| `RegimeOnlyEdit_AndNullToExplicitOn_ListNothing` (R) | on/regime A; null flag | regime B; explicit on | none | - | nothing, two people |

For the started-row kinds June is not exported and no June row exists; for void and replace July is not exported.

### `HrFactsForwardDatingTests` (Docker)
- `SaveDatedAfterToday_Succeeds_AndTheReadNamesTheScheduledRow` (F): create dated 1 Jul on the 30 Jun clock: 200, ETag "1", row open from 1 Jul; GET as of 30 Jun: not recorded, `liveVersion` 1, `liveEffectiveFrom` 2026-07-01, `liveFactsId` = the row.
- `SaveBeforeAScheduledRow_Refused_NamingIt_NothingWritten` (F, Theory 2026-06-30 and 2026-03-02): 400, `fields` exactly `[{EffectiveFrom, BEFORE_SCHEDULED_ROW, nearestValid ["2026-07-01"]}]`, `scheduledFactsId` = the row; trail unchanged.
- `SaveOnTheScheduledRowsStart_UpdatesItInPlace` (R, REF:59): 200, ETag "3", same id, UPDATED.
- `SaveAfterAScheduledRow_SupersedesIt` (R): scheduled row ends 3 Aug, new row version 3.
- `EmployeeHrFactsTests.BeforeCurrentRow_400_NamesItsStart` untouched and unedited.

### `HrFactsVoidReplaceTests` (Docker, F unless stated; red today = route absent, 404)
- `Void_ScheduledRow_KeepsItVoided_AndReopensThePredecessor_Audited`: 204, ETag "3"; voided row keeps start and open end, version 3; predecessor open at version 3; audit VOIDED (id, 2 to 3, Lise, ACTIVE then VOIDED); event VOIDED, `factsId` = voided, no `precedingFactsId`, 2 to 3; projection STY01; GET shows the predecessor and `liveFactsId`.
- `Void_OnlyRow_LeavesNoRow_AndTheNextCreateContinuesTheToken`: 204 without ETag; GET names no live row; a create returns ETag "3" (highest 2, plus 1); `If-Match` "1" and "2" answer 412, nothing written (the ABA case, ADR-019).
- `Replace_ScheduledRow_EndsThePredecessorAtTheNewDate_Audited`: 200, ETag "3", substitute id differs, version 3; predecessor ends 2026-07-15; voided row VOIDED; audit REPLACED (substitute, 2 to 3, previous_data = voided row); event REPLACED, `factsId` = substitute, `precedingFactsId` = voided row.
- `Replace_DatedOnOrBeforeThePredecessorsStart_Refused400_NothingWritten`: `NOT_AFTER_PREVIOUS_ROW`, `nearestValid ["2026-03-03"]`.
- Theories over void and replace: `StartedRow_409` ("HR facts row has already started"), `NotTheOpenRow_409` ("Only the open HR facts row can be voided or replaced"), `VoidedId_AndUnknownId_404` ("HR facts row not found"), `AnotherPersonsRowId_404_NeitherPersonChanges`, `Precondition_MissingIs428_StaleIs412`.
- Guards: `SelfWrite_403` (void and replace; LocalHR and GlobalAdmin; plus void with no `If-Match` = 403, not 428; exact `{error, reason}` body, reason date-free), `ScopeNotCoveringThePerson_403` (other organisation, mixed-role leader over target, parent organisation; each route), `BelowThePolicy_403` (Employee, Leader), `OrganisationChangedUnderTheLock_409` (both routes, the `RaceUsersRowAsync` seam).
- `EveryActiveRead_SkipsAVoidedRow_AndTheHighestVersionDoesNot` (R-D26): ACTIVE open row plus a VOIDED open row (SQL; the live index permits it): `GetCoveringAsync` (1 Jul), `GetLiveAsync` and `LockTimelineAsync` return the ACTIVE row only; `ReadHighestVersionAsync` = 2 (deliberately counts voided).

### Unit `HrFactsReachStartTests` (13 facts, kind N, run locally; derived by hand)
Create off 1 Jun -> 31 May; create on or null -> null; supersede -> 31 May; undo in place -> 31 May; void with predecessor -> 30 Jun; void of the only row -> 30 Jun; replace -> 30 Jun; regime-only -> null; null to on and back -> null; first differing day wins (31 Mar); a day where a row ENDS -> 31 May; identical timelines -> null; a row only voided -> null.

## The census (AC-1.2, P-9)

Row added in `PayInputsLockCallSiteCensusTests`: `EmployeeHrFactsEndpoints.cs`, Exclusive, n2 = 3 (`:170` PUT, `:300` void, `:382` replace), disposition `EXCLUDED: membership is not allocation` (no `REDERIVES`), labelled `// S150 P-9 (REF:170):`. Totals 14 + n1 (4) + n2 (3) = **21 exclusive, 3 shared**; the class remark and `Assert.Equal` updated. It was the one expected red at the base (Without a disposition ... x3 (table: 0)); it is **green** now. Three Docker wait facts: `HrFactsPut_WaitsFirst_HoldsNothingElse`, `HrFactsVoid_WaitsFirst_HoldsNothingElse`, `HrFactsReplace_WaitsFirst_HoldsNothingElse` (the `AssertWaitsFirstAsync` machinery; seeded rows by SQL before the lock is held).

## M-16

Patch file `plan-M-16.by-15012-T.at-ca0604f5.patch` (also at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\`). It applies to `src/**` unchanged since `93e09b43`. Function: `BackdateWorklistDerivation.HrFactsReachStart`, the single return line (`:1061` at this tip):
```
--- a/src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs
+++ b/src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs
@@ -1058,7 +1058,7 @@ public static class BackdateWorklistDerivation
         foreach (var day in boundaries)
         {
             if (ResolvedOnFlexScheme(before, day) != ResolvedOnFlexScheme(after, day))
-                return day == DateOnly.MinValue ? day : day.AddDays(-1); // one day before: the exit day (O-2)
+                return day == DateOnly.MinValue ? day : day; // one day before: the exit day (O-2)
         }
         return null;
     }
```
**Observed locally (detached worktree at `332f2a16`, Unit filter `HrFactsReachStartTests`): 8 red, 5 green.** Red: Create_OffFrom1June (31 May expected, 1 Jun actual), Supersede, InPlaceUpdate, Void_ScheduledOffFrom1July, Void_OnlyRow, Replace, FirstDifferingDayWins, ADayWhereARowEnds. Green (nothing differs, so the line is never reached): the null/on, regime-only, null-to-on and identical-timeline facts.

**Docker facts expected red under M-16 (all five kinds, by reasoning; CI-pending):**
- create: **red** (reach from 1 Jun: May not listed, nothing listed);
- supersede: **red** (same);
- in-place update (undo): **red** (same);
- void: **red** (reach from 1 Jul: June not listed);
- replace: **red** (same).
The plan's frozen list names only in-place update and void; on these dates create, supersede and replace go red too. Also red: `ChangeFromMay_ListsEveryLaterExportedMonth...` (starts at June, May missing) and `ChangeWhollyInTheFuture_...` (starts 15 Jul, July is still listed, so its `effectiveFrom` 2026-07-14 assertion fails). Green: `RegimeOnlyEdit_...`, the voided-read, guard, forward-dating and void/replace facts that read no worklist.

## The colour table (M-16)

- **Setup code path:** HR-facts PUT, void and replace routes (including the worklist writer, which runs `HrFactsReachStart`); export seeding is raw SQL, no payroll host runs.
- **Assertion path:** `hr_backdate_worklist` rows and `outbox_events` of the person.
- **Unique red:** the five kind facts' month and `effectiveFrom` assertions, and eight Unit facts (a direct assertion on the returned day).
- **Other CI-M2 mutations that could touch the path:** none by the plan's rows. M-19 (customs in the recheck), M-25 (ledger CHECK), M-26, M-27, M-28, M-42 (payroll's stale-month walk), M-29 (an off month's raw record), M-30 (migrator), M-34 (day bound), M-39 (customs replay) change payroll's calculation, the recheck, the migrator or customs; this task's fixtures run none of them (no payroll host; membership is written through the HR-facts routes only). M-16 therefore has a unique red.

## Task-local mutations (Unit, run locally at `332f2a16`)

Patches `task-local-15012-T_L-<n>.at-ca0604f5.patch` in the same folder.
- **L-1** (flags compared raw, null not read as on): **2 red**: `Create_OnOrNotRecorded...`, `NullToExplicitOn...`. The regime-only fact stays green (L-1 does not read the regime): no claim made for it.
- **L-2** (row ends not tested, starts only): **1 red**: `ADayWhereARowEnds_IsTested_NotOnlyRowStarts` (unique).
- **L-3** (voided rows counted): **5 red**: Void_OnlyRow, Void_ScheduledOffFrom1July, ARowThatIsOnlyVoided, Replace, FirstDifferingDayWins.
Their setup path is the pure function only (no Docker); the colour-table question does not arise. No Docker task-local mutation claimed.

## The security consult's negative list (coordinator's message) mapped

1. Out of scope, void and replace, one fact per route: `ScopeNotCoveringThePerson_403_NothingWritten` (void and replace rows of its Theory, three scope arms each).
2. Self, every role, GlobalAdmin included: `SelfWrite_403_NothingWritten` (void and replace; LocalHR, GlobalAdmin; no-precondition arm). The existing PUT self-test is kept as is.
3. Foreign row id under a permitted `employeeId` -> 404, neither person changes: `AnotherPersonsRowId_404_NeitherPersonChanges` (void and replace).
4. Voided id -> 404: `VoidedId_AndUnknownId_404_NothingWritten` (void and replace).
5. Mixed role (a non-HR scope covering the organisation does not admit, FAIL-001) -> 403: the `MixedRoleLeaderOverTarget` arms of the scope Theory, both routes.
Also: below-policy roles (`BelowThePolicy_403`), drift 409 on both routes. Every 403 carries `{error:"Access denied", reason}` with a date-free reason (`SelfWrite_403` additionally asserts the self reason matches no date pattern).

## Re-pinned values (each labelled)

- `EmployeeHrFactsTests.FutureDate_400_NothingWritten` -> **`FutureDate_Accepted_StoredAsAScheduledRow`** (renamed; `// S150 P-10 (REF:171):`). It now expects 200, ETag "1", one open row from 2026-12-01, one CREATED audit row and one event, and a GET as of the clock with `liveEffectiveFrom` 2026-12-01. The `9999-12-31` arm is dropped: TASK-15012 kept no ceiling and the spec names none, so no refusal is pinned.
- `S148HrFactsSpecRuntimeTests`: exact key set gains `liveFactsId` (`// S150 P-14 (R-D27)`), plus a non-empty-Guid assertion. Its OpenAPI matcher stays red until the REGEN.
- Docstrings: `EmployeeHrFactsTests` class (future date no longer refused), the two stale comments (R-D26).
- No other expected value moved.

## Measured

- Build `dotnet build StatsTid.sln -m:2`: **0 errors, 146 warnings** (baseline 146; none in a changed file). Run twice (before and after the docstring commit), same result.
- Unit **2064 / 2064** (2051 + 13 new).
- DemoSeed **180 / 180**.
- Regression `Category!=Docker` **186 / 186** (was 185 / 186; the lock census is green).
- GOLDEN-CHECK (`19cf6280` to HEAD over the five paths): prints nothing. `git diff --stat 93e09b43 HEAD -- src`: nothing.
- No MSB4166. `dotnet build-server shutdown` run. Mutation worktree removed and pruned.
- Docker facts: **CI-pending**, compiled, never run. Count: HrFactsReachTests 8; HrFactsForwardDatingTests 5 cases (4 methods); HrFactsVoidReplaceTests 34 cases (4 single facts, 1 repository fact, and Theory arms 2+2+2+2+4+5+6+4+2); 3 lock wait facts; 1 re-pinned.

## Brief contradictions

- **Line numbers.** The brief's `EmployeeHrFactsTests.cs:580-599` and `PayInputsLockCensusTests.cs:1009-1091` are `:632-645` and `:1112-1199` (TASK-15012's report agrees).
- **M-16's frozen list** (in-place update and void) is narrower than what goes red: all five kinds (see M-16).
- **R-D13 / the brief's "hr facts: a change wholly in the future lists nothing"** is superseded by R-D26 and pinned the R-D26 way.

## Declared deviations

- `FutureDate_400_NothingWritten` -> `FutureDate_Accepted_StoredAsAScheduledRow` (old -> new). The 9999-12-31 arm dropped (above).
- Visibility changes in `EmployeeHrFactsTests.cs` (private to internal, a static `RaceUsersRowAsync` overload) so the new classes reuse the assertions and the race seam rather than copy them.
- The void fact asserts the voided row's own version equals the new token (3) and that the audit JSON carries `status`/`version`/`factsId`. The version of the voided row follows R-D27's audit statement ("X before (ACTIVE) to X after (VOIDED)", v to v+1); the `status` JSON key is from TASK-15012's report (deviation 4 there), not the spec. If that key is spelled differently CI will say so.

## Not built / not checked

- **Not run (Docker, CI-pending):** all Docker facts above, including M-16's Docker reds and PIN-1.
- A reach starting on the Monday week boundary: a reach start of 30 June has its week (29 Jun to 5 Jul) settled partly in July (S145 R5(a)). The open-ended writer lists every exported month from the start month on, so an exported July is listed regardless; no fact seeds that exact case (not pinned).
- `DateOnly.MinValue` guard in `HrFactsReachStart` not pinned (no spec value).
- No fact for a replace of a not-open scheduled row (TASK-15012's declared limit 409) beyond `NotTheOpenRow_409`.
- No Docker task-local mutation claimed; no `shortcut(pending)` introduced.
- The "predecessor separated by a gap is not reopened" limit (R-D27: not mine).

## Found, not fixed

1. **R-D26's two stale comments** fixed (they are in my scope). No source defect found.
2. The one-row deadlock between a period reopen and a writer holding the `users` row (R-5a-94) is TASK-15012's recorded finding and is not pinned here, as ruled.
3. No new production defect observed. Docker behaviour is unverified, so none is excluded.

## Shortcuts taken

None.

## Gate results

| Step | Result | Baseline |
|---|---|---|
| `dotnet build StatsTid.sln -m:2` | 0 errors, 146 warnings | 0 / 146 |
| Unit `--no-build` | 2064 / 2064 | 2051 |
| DemoSeed `--no-build` | 180 / 180 | 180 |
| Regression `Category!=Docker` `--no-build` | 186 / 186 (census green) | 185 / 186 |
| GOLDEN-CHECK | prints nothing | - |
| `git diff --stat 93e09b43 HEAD -- src` | prints nothing | - |
| Docker facts | CI-pending | - |

Logs in the scratchpad: `t15012t-build.log`, `t15012t-build2.log`, `m16.log`, `l1.log`, `l2.log`, `l3.log`.

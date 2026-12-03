*Saved verbatim by the Orchestrator on 2026-12-03, from the `backend-infrastructure` agent's final message (Step 5a cycle 2, step 1).*

TASK-15041-C2-REPORT

The old legacy migrator no longer refuses to run on our own demo database. Its "no all-NULL profile rows" check (assertion 4) now looks only at profile rows the migrator created itself. Before the fix, `RebuildAsync` on `init.sql` plus the demo seed threw "All-NULL profile rows detected: 36"; after it, the run completes. I also corrected two stale comments. Committed as `d57338fd` on top of `57cb75d2`; no test or frontend file was touched, and nothing was merged or pushed.

## Item 1: the migrator's assertion 4
**The cause:** the check counted every row in `local_agreement_profiles` whose three legacy columns are NULL. Since S148 a profile that sets only the flex, office-hours or credit-basis settings is legitimate, and the 36 demo profiles set only `flex_plus_cap_hours`. So the migrator aborted with nothing to migrate.

**The fix** (`src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileMigrator.cs:407-432`):
- The query keeps the three legacy-column NULL tests and adds an `EXISTS` subquery (`:418-422`). It requires a `local_agreement_profile_audit` row with `action = 'MIGRATED_FROM_LEGACY'` and `actor_id = @actor`; `@actor` is bound to `SystemActorId` at `:425`. This is the same footprint assertion 1 uses (`:442`).
- The remark (`:407-411`) now says only the migration's own rows are checked, and why.
- The exception text is unchanged. No test pins it, and it is still true for the narrower count.

**Proof on a throwaway PostgreSQL 16 cluster** (port 55442, `init.sql` then the stack's `99-demo-seed.sql`, both exit 0; the cluster is stopped and deleted). A scratch file-based harness (`dotnet run migrate.cs`, outside the repository) called `RebuildAsync`. The database held 36 profiles (all NULL in the three legacy columns, all setting the plus cap), 2 legacy rows, and no profile for the legacy tuple.

| Run | Result |
|---|---|
| Before the fix | `FAILED MigrationValidationException: All-NULL profile rows detected: 36. …`; rolled back, every table unchanged |
| After the fix | `COMPLETED { ProfilesCreated = 0, RowsMigrated = 0, RowsDroppedDuplicates = 0, RowsDroppedInformational = 2, RowsDroppedUnknown = 0, TuplesSkipped = 0 }` |
| Second run, same tuple | After clearing run 1's two audit rows and adding a `WeeklyNormHours "36.0"` and a `MaxFlexBalance "80.0"` row: `{ ProfilesCreated = 1, RowsMigrated = 1, RowsDroppedInformational = 3, all else 0 }` |

In the second run:
- the migrated profile has `weekly_norm_hours 36.00` and passes the narrowed check;
- the `MaxFlexBalance` row was audited `DROPPED_INFORMATIONAL` with `previous_value "80.0"`;
- the 36 demo profiles were untouched (37 profiles in total).

**For TASK-15041-T's second fact** (the assertion still firing on an all-NULL row the run created): this cannot happen through the migrator's own input. It inserts a row only when at least one value parsed, and every value it buffers is a non-NULL value for one of the three checked columns. A test can only reach the assertion by NULLing the columns after the insert, for example with a trigger on the test schema.

## Item 3: two comments made true
- `src/Backend/StatsTid.Backend.Api/Endpoints/AgreementConfigEndpoints.cs:826`: "48-member" is now "47-member". No other "48-member" remains in `src` or `tools`.
- `tools/StatsTid.DemoSeed/Model/StructuralModels.cs:113-115` (comment only, as granted): it now names "the three legacy columns (weekly norm, overtime ceiling, pre-approval)". I checked this against the emitter, which writes three NULLs (`SqlEmitter.cs:183`, `:191`). I also dropped the old "that reach pay": only the weekly norm does (ADR-017 D1 note).

## Gate (shared lock, foreground, `-m:2`)
- Build `--no-incremental`: **0** errors, **145** warnings (CA2100 114).
- Unit **2226/2226**, DemoSeed **203/203**, Regression `Category!=Docker` **219/219**.
- Lock census **21** exclusive and **3** shared.
- The retirement grep over `src`, `init.sql` and `tools` prints only `LocalAgreementProfileMigrator.cs:118`.

## Brief contradictions
- **"It completes with zero counters":** the run completes, but with `RowsDroppedInformational = 2`. These are the two informational rows `init.sql` keeps for STY02/HK/OK24 (`PlanningStartDay`, `ApprovalCutoffDay`; kept by R-D52). No profile exists for that tuple, so the migrator correctly drops them (ADR-017 D4). Every other counter is 0.

## Declared deviations
None.

## Not built / not checked
- No test written; the red-first migrator fact is TASK-15041-T's next.
- The harness is not in the repository.
- The Docker `ProfileMigrationTests` are still waiting on CI.

## Found, not fixed
- **The migrator can run only once** (`LocalAgreementProfileMigrator.cs:436-478`). Assertions 1 and 2 count every `system` audit row ever written, not just this run's. A second run after one that wrote audit rows therefore aborts with a count mismatch: it drops the still-present legacy rows again, or creates no profile while earlier profile audits exist. I had to clear run 1's audit rows to make run 2. This predates the stack and fits the class remark's "production runs once"; the migrator has no production caller. Severity Low. Assertion 4 now uses the same footprint, so it inherits the same scope.

## Shortcuts taken
None.

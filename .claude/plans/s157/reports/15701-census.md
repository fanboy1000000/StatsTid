# TASK-15701, first half: the census (before the CI run)

**Result.** The rules are in and hold on PostgreSQL 16. By reading, two test classes fall. One finding matters for the order of work: `init.sql` with the rules cannot be applied over a database that was made without them.
Commit `905e2627` on `ci/s157-census`, `docker/postgres/init.sql` only (+80 lines, last segment). Local: solution builds, 0 errors. The tests that read `init.sql` without a database pass (Unit 74, `SelfDelegationCloseZoneTests` 5) and so does DemoSeed (222). Everything Docker-gated is CI-pending.

**Key columns, read from a live database made with the unchanged file.** All are NOT NULL, `wage_type_mappings.position` too (default `''`). Only `customary_days.agreement_code` and its date fields may be null, as K6 says. No table is created or altered after the segment.

**Proved on port 55661** (my databases are dropped)
- File applied to an empty database, again, demo seed, file again, demo seed again: no error. Because the seed's `ON CONFLICT DO NOTHING` could hide a refused row, I also counted rows in all 76 tables with and without the rules: the same.
- Ten tables: overlap 23P01; neighbour, row without days (inside a covered period) and other key accepted; end before start 23514; an UPDATE that grows into the next row 23P01.
- `customary_days`, both forms, with and without an agreement: overlap 23P01; neighbour, VOIDED row, and all-agreements beside one agreement accepted; a row without days 23514 (its strict rule stays); un-voiding into an overlap 23P01.

| A row that breaks the old index and the new rule | Two open rows | Same start, new row closed |
|---|---|---|
| `employee_profiles`, `user_agreement_codes`, `user_organisations`, `wage_type_mappings`, `entitlement_configs`, `role_config_overrides`, `employee_entitlement_eligibility`, `employee_hr_facts` | 23505 | 23505 |
| `local_agreement_profiles`, `reporting_lines` | 23505 | **23P01**: no unique index covers this; it was accepted before |
| `customary_days` | no unique index | 23P01 |

So nowhere does 23P01 replace a 23505. Four sessions racing on `customary_days`, 40 rounds: 120 losers, all 23P01, no deadlock seen (not proof that none can occur).

**Expected to fall**

| Test | Rule | Reason |
|---|---|---|
| `Infrastructure/DatedRecordTimelineParityTests` | three `_no_overlap` | Overlaps stored by hand (`:148-161`). Known in the plan |
| `Migrations/HarnessDdlMatchesInitSqlTests`, rows `TestFixtures.DockerHarness.SchemaDdl.WageTypeMappings` and `ForcedRollbackHarness.WageTypeMappings` | both on `wage_type_mappings` | **Not in the plan.** Compares hand-made table copies with `init.sql`: "constraint only in init.sql". Repair: the rules and `btree_gist` in `Segmentation/TestFixtures.cs` and `Outbox/ForcedRollbackHarness.cs` |

Method: 243 direct inserts in 140 files matched by script. I read those that state an end date, their callers, and the updates that move a date. Not traced: rows that tests write through routes or repositories. No approver-line test I read removes a line before it starts.

**Old-schema tests: the rules never reach them.** `EndExclusiveMigrationTests` runs one old block of `init.sql` over a hand-made table. `ProfileMigrationTests`, `ProfileUniquenessTests` and seven more classes use `ProfileTestSchema`, a hand-made copy without the rules. They stay green and prove nothing about them. `LocalAgreementProfileMigrator` has no caller in `src` or `tools`; it writes one open row per key.

**Brief contradictions**
- "The old-schema tests apply `init.sql` over older tables": they do not, see above.

**Declared deviations:** none.

**Found, not fixed**
1. **`init.sql:3095` with `:4766`.** The seed opens emp005's stand-in line and a run-once block closes it. Applying today's file again opens a second line for the same days. Over a database made before the rules, the new file therefore stops with 23P01 on `reporting_lines_no_overlap` (tried). CI starts empty; an existing local database must be reseeded. A database made with the rules is safe.
2. **`ON CONFLICT DO NOTHING` without columns now also skips an overlapping row in silence.** In the product only `EntitlementConfigSeeder.cs:41` does this on these tables; in tests `RegressionSeed.cs:135`, `:159` and others. When reading CI, a missing row can be this rule without any 23P01.
3. The `docs` job will be red on the pull request: `SPRINT-157.md` does not exist yet. Not from this change; `db-schema.md` is in step.

**Not built / not checked:** no `schema_migrations` row (K6 asks for none); the writer census (second half); the `postgres:16-alpine` image has not been tried with `btree_gist`.
**Shortcuts taken:** none.

# TASK-15701, first half: the census

Worktree `C:/Users/b200895/source/repos/StatsTid-wt/census`, branch `ci/s157-census`, from `s157-w0`. This branch is a trial and is never merged.

1. Read `.claude/plans/PLAN-s157.md` K6 and "The census", REF's Part B, and rulings 15 and 44.
2. Write K6 as the last segment of `docker/postgres/init.sql`. Nothing else in the file changes. Check every key column against the table: nullable, casing, a table that is created later or altered.
3. Prove it on the private PostgreSQL 16 on port **55661** (user `statstid`, no password; databases of your own named `census_*`, dropped again; never port 5432): the file applied twice without an error; the demo seed `docker/postgres/99-demo-seed.sql` loaded after it; per table, by hand in SQL: an overlap refused with 23P01, a neighbour accepted, a row without days accepted, an end before the start refused, and one row that breaks both the old unique index and the new rule (which SqlState comes? write it down per table). If the server on 55661 is not running, say so and stop; do not start one.
4. Look ahead without repairing: search the tests for direct inserts into the eleven tables that will fall, and list file, test and reason. The old-schema tests (`EndExclusiveMigrationTests`, `ProfileMigrationTests`, `ProfileUniquenessTests`, `LocalAgreementProfileMigrator.cs`) apply `init.sql` over older tables: say what happens there.
5. Commit. The Orchestrator runs the whole suite in the cloud and sends you the failures; you then sort them by the table in the plan.

Report: `.claude/plans/s157/reports/15701-census.md` in the main checkout. Return at most 40 lines.

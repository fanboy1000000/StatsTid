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

---

# Second half: what fell, silent rows, who writes

**Result.** All three failures are the tests' own doing; no product error. The trace did find what 15703 is already closing: HR can date an approver back into a removed one's days. No other product route can store two rows for one day. No seed row disappears with the rules.
Nothing in the product, tests or `init.sql` was changed in this half. The base is `905e2627`.

## (a) The three classes

| Test | Test or product | The two rows, and who wrote them | Product writers of the table |
|---|---|---|---|
| `DatedRecordTimelineParityTests` (1) | Test | POS-B [10-03, 24-03) against POS-D [22-03, 26-03), test SQL at `:150`. The other overlaps (POS-C/POS-B, OrgC/OrgB, PROSA/HK) would fall next | (c): none can write this |
| `HarnessDdlMatchesInitSqlTests` (2) | Test wiring | No rows. Two hand-made copies of `wage_type_mappings` lack the two rules | none |
| `ReportingLineAuditRaceTests` (2) | Test setup | L1 [01-01-2026, 24-12-2026) and L2 [01-02-2026, open). Both by the test: `RemoveAsync` at `:73` closes L1 on the real today, `AssignAsync` at `:74` dates L2 back into it. The stack trace ends in `InsertLineAsync` called from the test, not from the waiting request | (c): yes, see next |

**Can a real overtaken request meet 23P01? Confirms ruling 75.**
- **A reassignment (If-Match): no.** It either replaces the current line or is refused. The current line starts on or after every earlier line's end, and a start before the current line's is the existing 400. So the answers stay 200, 400 or 412.
- **A first assignment (If-None-Match, or an import row for a person with no open line): yes.** If the earlier line was removed and the new one is dated before that removal, the overlap was stored with 201 (import 200). With the rules alone it is 23P01, so 500; in the import the catch-all answers 500 and the whole file is rolled back. It needs no race: remove, then assign with an earlier date.
- **K8 changes that.** 15703's code (uncommitted in its worktree when I read it) looks up the earliest free day under the same locks before anything is closed or inserted, and answers the named 409, also in the import. After it I find no route that reaches 23P01 on `reporting_lines`.
- **K8 does not repair the test.** The same call at `:74` would throw `ReportingLineStartTooEarlyException` instead. The repair below satisfies both.
- Until 15703, removing a line that has not started gives 23514 (500): it used to store an end before the start.

## (b) `ON CONFLICT DO NOTHING` without columns

A row can newly vanish only if it passes the old unique indexes and overlaps a **closed** row. Tried on 55661: a closed quota or profile row, then the open one in this form: before `INSERT 0 1`, now `INSERT 0 0`, no error.

| Place (line of the INSERT) | Table | Can a row vanish now? |
|---|---|---|
| `EntitlementConfigSeeder.cs:39` (product) | `entitlement_configs` | No, see below |
| `init.sql:2748`, `:2771`, `:2989`, `:3095`, `:4460` | `role_config_overrides`, `employee_hr_facts`, `reporting_lines` twice, `wage_type_mappings` | No on an empty database (counted). Reseeding over an old one stops loudly (first half) |
| `99-demo-seed.sql:7255`, `:7302`, `:7332`, from `SqlEmitter.cs:183`, `:207`, `:236`; golden copy `golden-legacy-smoke.sql:138`, `:161`, `:179` | `local_agreement_profiles`, `customary_days`, `employee_hr_facts` | Demo seed: no (counted). Golden file: compared as text, never run |
| `RegressionSeed.cs:135`, `:159`, `:187` | profile, agreement code, organisation | Yes in principle: seeding a person again after closing their row. No test does (read) |
| `OpenApiSpecRuntimeTests:256`, `S112EmployeeProfileSpecRuntimeTests:146`, `SearchEndpointContractTests:128`, `S106SearchReadTests:161`, `AdminAtomicHttpTests:166`, `:169`, `AgreementCodeMarqueeTests:409` | profile; `:169` agreement code | No: new people |
| `S115ReportingLineSpecRuntimeTests:411`, `S116ApprovalSpecRuntimeTests:713`, `S116DelegationSpecRuntimeTests:229`, `DelegationEffectiveFromClockPinTests:567` | `reporting_lines` | No: new people |
| `WeeklyPayrollTests:911`, `ReplayTestKit:144` | `wage_type_mappings` | No: own key, or table seeded first |
| `SettlementAnchorCaptureTests:526`, `:552`, `TerminationSettlementTests:1129` | `entitlement_configs` | No closed row found before them |

**Compared by SQL:** row counts of all eleven tables after `init.sql`, with and without the rules: the same. For criterion 12: `wage_type_mappings` 269, `entitlement_configs` 50, `employee_hr_facts` 19, `reporting_lines` 14, `role_config_overrides` 8, the other six 0. The 19 test inserts above, replayed with stand-in values and foreign keys off: the same result one by one.
**Only read:** the order inside each test. A script followed helpers within each file (613 test files, 151 with such a seed) and listed seeds after a close or an insert on the same table. I read the four seeds after a close and those that share a table; each is about another person or key. It does not see base classes in other files or state shared between tests. **Ruling 62b's comparison per test class is therefore not done by running;** that takes a database run.

**The quota seeder.** It runs only when the table is empty (`:18-26`), so there is no older row to overlap, and `init.sql` has already filled the table. If a quota were skipped all the same: it is never tried again, and the log gives the number inserted but no warning. Saving absence then **skips the quota check** (`SkemaEndpoints.cs:1912`), days are not counted (`QuotaUseDeriver.cs:460`), the balance shows an empty row (`BalanceEndpoints.cs:1059`), and holiday settlement stops with an error (`VacationSettlementService.cs:1704`).

## (c) Who writes, and can it break a rule

| Table | Writers | Overlap or end before start? |
|---|---|---|
| `employee_profiles` | Create user `AdminEndpoints:1163`; save `EmployeeProfileEndpoints:639`, `:1220`, `:1316`; delete via `EmployeeProfileRepository:1321`, `:1341`; start-up seeder | No. All rows locked, `TemporalWriteRouter` picks the neighbour days, old row closed before the insert. The seeder takes only people with no row at all |
| `user_agreement_codes` | `AdminEndpoints:1232`, `:2175`, `:3181`, `:4656`; start-up seeder | No, same router. Seeder: see Found 1 |
| `user_organisations` | `AdminEndpoints:1320`, `:2689`; start-up seeder | No. A move before the open row's start is 400. Seeder: Found 1 |
| `local_agreement_profiles` | `ConfigEndpoints:377` | No. Earlier start refused; no route closes without a successor. The migrator has no caller and skips a key with **any** row (`:521`), not only an open one as I wrote |
| `wage_type_mappings` | `WageTypeMappingEndpoints:210`, `:244`, `:267` (create), `:464` (edit), `:607` (close), `:765`, `:798` (fill a gap) | No. Always today, or a gap checked under the key's lock |
| `entitlement_configs` | `EntitlementConfigEndpoints:258`, `:521`, `:790`; `AgreementEntitlementEndpoints:195`, `:449`, `:725`; seeder | No. Only today |
| `role_config_overrides` | `init.sql` only | No caller of the repository |
| `employee_entitlement_eligibility` | `EntitlementEligibilityEndpoints:236` | No. Only today |
| `employee_hr_facts` | `EmployeeHrFactsEndpoints:190`, `:234`, `:315`, `:416` (save, void, replace) | No. Person locked first; only the last, not started, row can be voided or replaced |
| `customary_days` | `CustomaryDayEndpoints:189`, `:421`, withdraw, void | No. `FindOverlapAsync` under a lock that lets one writer in at a time |
| `reporting_lines` | `AdminEndpoints:1519`, `:2819`; `ReportingLineEndpoints:214`, `:393`, `:696`, `:867`, `:1210`, `:1216`, `:1631`, `:1677`, `:1704` | **Yes, both**, until 15703: overlap at `:214`, `:696`, `:1216`; end before start at `:393`, `:867`, `:1677`, `:1704`, `AdminEndpoints:2819` |

The demo loader writes three tables by SQL (above) and the rest through these routes.

## What 15701-T2 must change

**1. `ReportingLineAuditRaceTests.cs:73`** (one argument, no expected value)
- Old: `repo.RemoveAsync(holder, tx, 1, emp, relationship)`. New: the same with `closeDate: new DateOnly(2026, 2, 1)`.
- Reason: L1 then ends where L2 starts. The waiting request (01-07-2026) still replaces L2, so the success branch the test exists for still runs. The three lines were accepted in SQL with the rules, and K8 allows them. The result no longer depends on the day it runs.

**2. `DatedRecordTimelineParityTests.cs:148-161`** (seeds only, no expected value). All dates March 2026 unless written; the end is not included.

| Old row | New rows |
|---|---|
| POS-B [10, 24) 1.000 | POS-B [10, 12) and POS-B [14, 22), both 1.000 |
| OrgB [08, open) | OrgB [08, 20) and OrgB [22, open) |
| HK [01-01-2026, 16) | HK [01-01-2026, 10) and HK [12, 16) |

- POS-A, POS-C, POS-D, OrgA, OrgC, PROSA and AC stay as they are.
- Reason: the overlap can no longer be stored. Old data read as "latest start wins" and new data compared in SQL for every day the test covers: no difference. All twelve expected values and the three kinds of gap stay.
- The texts at `:18-32`, `:44-65`, `:137-157` and the test's name ("Overlap") describe overlaps and must be rewritten.
- **What is lost:** the test no longer shows which row a reader takes when two overlap (QUAL-263). The database now rules that out; I found no other test of the `ORDER BY` in the readers (searched for QUAL-263).

**3. Nothing else.** No expected value changes, and no `ON CONFLICT` seed has to change.

## What 15701 must wire

In both `Segmentation/TestFixtures.cs` (`DockerHarness.SchemaDdl`, table at `:631`) and `Outbox/ForcedRollbackHarness.cs` (`ForcedRollbackSchema`, table at `:399`):
1. `CREATE EXTENSION IF NOT EXISTS btree_gist;` before the table.
2. `CONSTRAINT wage_type_mappings_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)`.
3. `CONSTRAINT wage_type_mappings_no_overlap EXCLUDE USING gist (time_type WITH =, ok_version WITH =, agreement_code WITH =, position WITH =, daterange(effective_from, effective_to, '[)') WITH &&)`.

The names must be exactly these: `init.sql` then skips them where it runs on top of a copy. The comparison test stays unchanged. **Tests that run on a copy alone have never met the rules in CI;** I read their pay-code inserts and found no overlap, so CI-2 is the first proof.

**Brief contradictions:** none. **Declared deviations:** none.
**Correction to the first half:** I missed the race test because I had read only SQL inserts and removals through routes, not tests that call the repository.

**Found, not fixed**
1. `UserAgreementCodeBackfillSeeder.cs:112` and `UserOrganisationBackfillSeeder.cs:49` insert from 01-01-0001 for a person with no **open** row, also if closed rows exist. That stored an overlap in silence; now it is 23P01, which they do not catch (only 23505), so **the backend would not start**. No route leaves a person without an open row, so only hand-edited data reaches it. Severity estimate: Low.
2. The quota seeder does not say when a quota was skipped (see (b)). Severity estimate: Low.

**Not built / not checked:** no test was run; the per-class comparison of ruling 62b (above); 15703's code was read before it was committed; `customary_days` in the demo data only through the first half's counts.
**Shortcuts taken:** none.

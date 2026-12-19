Both `_container` hits are unchanged context lines, not additions.

**Fix list (R-5a-175)**

- **Item 1, PASS:** `NormCheckRuleTests.cs:589-614`. The fact now asserts the three-id set over `GetAvailableRules("OK26")` (the accepted set) and over `GetAll()` (the classification). The docstring is corrected and records the new L-5b leg. I did not re-run the red, so the report's claim for it is untested here.
- **Item 2, PASS:** `WeeklyPayrollTests.cs:682-697`. The totals comparison is kept. The new per-segment assertion for the changed employee is `NORMAL_HOURS`, `SLS_0110`, 11 lines, 81.40 h and 81.40 amount for 1-15 and 16-30 September. A second assertion pins each line at 7.40 h. The red assertion texts are recorded in the docstring at line 638-646.
- **Item 3, PASS:** `MonthlyTimelineCoreTests.cs:519-524` now says where L-6 is made and that leg 1 has no observed red. `WeeklyPayrollTests.cs:46` no longer says "never locally green".
- **Item 4, not checkable:** the 12-fact list belongs in the agent's report, not the commit. I did not check the report.

**Scope**

- **PASS:** The commit touches 3 files, all under `tests/`. Nothing is in `src/`, `docs/`, `docker/`, `tools/` or `frontend/`.

**Shim residue**

- **FLAG, minor:** `WeeklyPayrollTests.cs:98` is an added line of whitespace only (`git diff --check` reports trailing whitespace). It sits between `GetConnectionString()` and `ApplyFullSchemaAsync`, where the shim edit probably was. It has no functional effect. Ask for the line to be removed.
- **PASS:** The diff adds no `STATSTID_LOCAL_PG_FRESH` and no 55660 or 5432. It adds no `DockerHarness` change and no connection-string rewiring. The `_container` lines at 95 and 97 are context lines, not additions.
- **PASS:** The "local PostgreSQL 16 cluster" text at `WeeklyPayrollTests.cs:46` is a comment saying CI is the run of record. It is not code.

**Test hygiene**

- **PASS:** The diff has no `Skip`, `Ignore` or disabled test, and no `shortcut(pending)`.
- **PASS:** The diff has no secrets, passwords or tokens.

**Commit**

- **PASS:** The subject starts `S150 TASK-15073-T: fix cycle 2 (R-5a-175)…`.
- **PASS:** The commit ends with `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`, which is the Sonnet line expected for test-qa.

**Observed, not in checklist**

- The new WP9 line assertion uses a tuple-list `Assert.Equal` with collection expressions. It also depends on `ExportLines` having `PeriodStart`, `PeriodEnd`, `SourceTimeType`, `WageType`, `Hours` and `Amount`. A CI build will confirm this. I did not build it.

**Brief contradictions:** none.

verdict: PASS-WITH-FLAGS

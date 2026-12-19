TASK-15082-FIX-C2-REPORT

Both additions are built and committed. The tip is `858554cd`, one commit on `2912c7d3`. Nothing is merged. The only reds in the gate are the two designed "awaiting capture (O-14)" rows.

`git log --oneline -3` at the start showed `2912c7d3`, `6d9f6103` and `171f3038`, as expected. I did not touch the six HandDerived files.

## Diff summary (test-only, `tests/StatsTid.Tests.Regression/PayPin/`)
- **`PayRecordJoinTests.cs`:**
  - Added a record for E1 in June 2025 with its own norm, 150.4.
  - The expected results are now 96.2, 140.6, 162.8, null and 150.4, with employees E2, E1, E1, E3 and E1.
  - The docstring names the new mutation `15082/L-y`.
- **`PayRecordReaderTests.cs`:**
  - Added a second probe row, `null_probe`, with only the NOT NULL columns set. All 12 nullable read columns are NULL, which the table's all-null CHECK branch allows.
  - The first row is now found by employee, since the fact reads two rows (asserted count 2).
  - The second row is asserted to equal a `PayRecord` whose 12 nullable members and `ResultNorm` are all null.
  - The docstring names the new mutation `15082/L-n`.

## Mutations (applied, run and reverted; none committed)
- **`15082/L-y`, the join matches on employee and month only (the year dropped from the key):**
  - Red: `PayRecordJoinTests.AttachNorms_MatchesOnEmployeeYearAndMonth`.
  - It fails because the 2025 and 2026 June rows of E1 get the same norm.
  - I did not run the constant-year variant separately; it has the same effect on these rows.
- **`15082/L-n`, the `IsDBNull` guard dropped on `flex_membership_stretches`:**
  - I replaced the `Str(...)` call with a direct `reader.GetString(...)`. That column is non-null in every demo month.
  - Red: `PayRecordReaderTests.ReadRecordsAsync_MapsEachColumnToItsMember` fails with `InvalidCastException: Column 'flex_membership_stretches' is null.`
  - Baseline on the same cluster, unmutated, with the shim: green.
- **Local cluster:**
  - It ran on port 55660, never 5432, with a fresh database per run, and I used the shim uncommitted.
  - I reverted the shim and the mutation (`git status` is clean).
  - I stopped and deleted the cluster, and port 55660 is confirmed free: `pg_isready` gives no response and netstat shows no listener.

## Counts and searches
- **Build:** `dotnet build StatsTid.sln -m:2 --no-incremental` gave 0 errors and 145 warnings.
- **Unit:** 2501, the baseline.
- **DemoSeed:** 203, the baseline.
- **Regression `Category!=Docker`:** 241 = 241 from fix cycle 1 + 0 new non-Docker facts, since the join case was added to an existing fact. 239 passed and 2 failed, the two designed "awaiting capture (O-14)" rows. The reader fact is Docker-gated and not in this count.
- **GOLDEN-CHECK:** exactly the two goldens deleted, 188 lines.
- **RETIRE-CHECK:** the same 8 allow-list files.
- **Widened spelling check:** the same 2 PreWaveOne fixtures.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`.
- **Narrowed W3c-14 search:** nothing.
- **`git diff --stat 7a19181f HEAD -- src docker tools frontend docs`:** nothing. `git status --short` is clean.

## The six blob ids (unchanged)
- `ddb72f5f61f77f7e7cf6c741746535de62bd959b`: `demo_styx1_0001_2025-12.txt`
- `d27c0e3f1b949f39304c228bfcaafb6125b47271`: `demo_styx1_0003_2025-12.txt`
- `3aeb5ad5dbbe44579b647638692e85d2a85843ac`: `demo_styx1_0016_2025-12.txt`
- `1ddd5efb477c42914fd1866a89efc164a2e65bdb`: `demo_styx1_0018_2026-06.txt`
- `5b631c986f700ec8e8ddcf499c90e558e02df1c3`: `demo_styx1_0023_2026-06.txt`
- `b6847da1678504ffc0679cc537ac9fafbfdebf05`: `demo_styx1_0028_2026-06.txt`

## Reading statement
- **Read this cycle:**
  - the ruling `r5a192.md`, the first 900 characters of each line;
  - my own test files under `PayPin/`.
- **Did not open:**
  - the two cycle-2 review files. The ruling already gave their findings, and I did not need them;
  - the goldens, CI output, the sprint log, the plan, or anything else under `.claude/reviews`.
- **Did not run:** PIN-1 or the demo payroll. The reader fact inserts two hand-written rows and calls neither.
- **A slip:** the first attempt to start the cluster with `setsid` never started it. I started it with PowerShell `Start-Process` on port 55660 and did not touch 5432.

## Found, not fixed
Nothing new.

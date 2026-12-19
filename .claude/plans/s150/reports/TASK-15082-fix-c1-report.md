TASK-15082-FIX-C1-REPORT

All seven items are built and committed on the same branch. The tip is `2912c7d3`, one commit on `6d9f6103`. Nothing is merged. The only reds are the two designed "awaiting capture (O-14)" rows.

`git log --oneline -3` at the start showed `6d9f6103`, `171f3038` and `ddb8d5e1`, as expected. I did not touch the six hand files; their blob ids are below.

## Diff summary (all under `tests/StatsTid.Tests.Regression/PayPin/`)
1. **Reader** (`DemoWorldPayRun.cs`):
   - `ReadRecordsAsync(connectionString)` is now `internal` and reads every column by `reader.GetOrdinal("<column>")`.
   - It no longer takes the norms, so it leaves `ResultNorm` null.
   - The SELECT list and the 15 columns it reads are unchanged.
2. **Norm join:**
   - A new pure function `AttachNorms(records, norms)` joins by (employee, year, month).
   - `RunAsync` calls it after the read.
   - Its loud failures are kept for none or two norm rows, and for a record left without a norm.
3. **Byte-strict reading** (`PinOracleTests.cs`):
   - New `ReadStrictUtf8(bytes, name)` is used for the golden and for every hand file.
   - It refuses a UTF-8, UTF-16 or UTF-32 BOM, invalid UTF-8, and NUL characters (which is how BOM-less UTF-16 would slip through).
   - The only normalisation left is CRLF to LF.
4. **Citation** (`PinOracleTests.cs` doc): the header's `lines:` counts are now class F, the sum of the c2 table's per-person lines (26+26+26 = 78; 28+28+27 = 83). They are no longer attributed to the wage-type table.
5. **Theory** (`PayLineCanonicaliserTests.cs`): `RecordsDifferingInOneMember_GiveDifferentText` now compares with `RecordText(EveryMember)`, and its docstring says why.
6. **Comments:**
   - `DemoPayLinesPinTests.cs`: the v2 golden is captured at CI-W4 on this branch and accepted only against the hand text.
   - `DemoWorldPayRun.cs`: the answer's `RuleResults` holds one merged norm row per month.

## New facts and their reds

| Fact | Kind | Docker | Red under |
|---|---|---|---|
| `PayRecordReaderTests.ReadRecordsAsync_MapsEachColumnToItsMember` | N | yes | `L-r1`, `L-r2` (below) |
| `PayRecordJoinTests.AttachNorms_MatchesOnEmployeeYearAndMonth` | N | no | `L-j` |
| `PinOracleTests.ByteStrictReader_RefusesBomAndNonUtf8_AndOnlyNormalisesCrlf` | N | no | `L-b` |

- **Reader fact:**
  - It inserts one `payroll_export_records` row whose 15 read columns are all distinct, non-null and non-zero, including exit kind `LEFT_SCHEME` and exit date 2026-06-17, then asserts every `PayRecord` member through `ReadRecordsAsync`.
  - It does not run PIN-1 or the demo payroll.
  - On the local PostgreSQL 16 cluster (port 55660, a fresh database per run, the shim uncommitted) it is green.
  - I applied the swaps as name swaps in the new reader, which is the equivalent of the ordinal swaps:
    - `L-r1`, forfeited ↔ deficit (old ordinals 10 ↔ 11): red, "Values differ".
    - `L-r2`, cap-removed ↔ daily-excess (old ordinals 7 ↔ 13): red, "Values differ".
  - After the runs I reverted the shim and the mutations; `git status` is clean. The cluster was stopped and deleted, and port 55660 is confirmed free.
  - In CI it runs on a Testcontainers Postgres like the other Docker facts, so it is CI-pending there.
- **Join fact:** it uses unequal norms (E1 May 140.6, E1 June 162.8, E2 June 96.2, E3 with none → null). Under `L-j`, the lookup replaced by `norms.Values.First()`, it fails.
- **BOM fact:** the in-memory probes are a UTF-8 BOM, a UTF-16 BOM, UTF-16 without a BOM, and invalid UTF-8, all refused, plus plain CRLF text accepted. Under `L-b`, the BOM check switched off, it fails.

## Mutations at the fix tip `2912c7d3`
- **Detached worktree:** I ran each mutation there, reverted it, and removed the worktree.
- **Baseline `L-0` (no change):** only the two oracle rows are red (21 tests, 19 passed).
- **L-1 … L-10, one new member omitted each:** member 1 is `flex_cap_state` … member 10 is `result_norm`.
  - Each turns red its own theory row plus `RecordLine_EveryMemberSet_IsTheV2Text` and `RecordLine_NullMembers_PrintTilde`, plus the two designed oracle rows.
  - Result: 5 failed, 16 passed for every one, so each omission reddens exactly its own row.
- **L-11, a null prints empty:**
  - Red: `RecordLine_NullMembers_PrintTilde` and v1's `ReversedInput_GivesIdenticalText`.
  - It changes the shared `Null` constant, so the v1 fact reddens by its own design.
- **L-12, the header reads v1:** red: `Header_FirstLine_IsPayPinGoldenV2`.
- **L-j:** red: `PayRecordJoinTests.AttachNorms_MatchesOnEmployeeYearAndMonth`.
- **L-b:** red: `PinOracleTests.ByteStrictReader_RefusesBomAndNonUtf8_AndOnlyNormalisesCrlf`.
- **Identity probe:**
  - I changed `demo_styx1_0001`'s closing by 0.10 (-0.6 to -0.5) in the worktree hand file.
  - The hand-side check turned red before the golden step. The message was: `demo_styx1_0001_2025-12.txt: opening + worked + absence + custom credit 7,40 - norm = -0,60, but the record says closing=-0.5`.

## Counts
- **Build:** 0 errors and 145 warnings, from a `--no-incremental` build. CA2100 is 114 and there are no warnings in `PayPin`. An incremental build prints fewer warnings (144); the figure above is from the no-incremental build.
- **Unit:** 2501, the baseline.
- **DemoSeed:** 203, the baseline.
- **Regression `Category!=Docker`:** 239 baseline-plus-previous + 2 new non-Docker facts (join, BOM) = 241 total. 239 passed and 2 failed, the designed "awaiting capture (O-14)" rows. The reader fact is Docker-gated and is not in this count.
- **GOLDEN-CHECK:** exactly the two goldens deleted, 188 lines.
- **RETIRE-CHECK:** the same 8 allow-list files, with no new file.
- **Widened spelling check:** only the two PreWaveOne fixtures.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`.
- **Narrowed W3c-14 search:** nothing.
- **`git diff --stat 7a19181f HEAD -- src docker tools frontend docs`:** nothing. `git status --short` is clean.

## The six blob ids (unchanged from `6d9f6103`)
- `ddb72f5f61f77f7e7cf6c741746535de62bd959b`: `demo_styx1_0001_2025-12.txt`
- `d27c0e3f1b949f39304c228bfcaafb6125b47271`: `demo_styx1_0003_2025-12.txt`
- `3aeb5ad5dbbe44579b647638692e85d2a85843ac`: `demo_styx1_0016_2025-12.txt`
- `1ddd5efb477c42914fd1866a89efc164a2e65bdb`: `demo_styx1_0018_2026-06.txt`
- `5b631c986f700ec8e8ddcf499c90e558e02df1c3`: `demo_styx1_0023_2026-06.txt`
- `b6847da1678504ffc0679cc537ac9fafbfdebf05`: `demo_styx1_0028_2026-06.txt`

## Corrected citation
In my first report's trace table, the header row's `lines:` counts cited the "R-5a-126 read-off", which is a CI-derived copy. They are class F, derived from the cycle-2 report alone: its closings table (lines 196-205) gives 26+26+26 = 78 for world 47 and 28+28+27 = 83 for world 45. The other header counts (`manifestApprovedMonths`, `loaderPeriodsApproved`, `monthsCalculated`) stay class I. They are 3 each, from the three approved months and the non-vacuity checks in `DemoWorldPayRun`. No hand-text change is needed.

## Reading statement
- **Read this cycle:**
  - the ruling `r5a191.md`;
  - the two cleared review files, `S150-T82-5a-fable-c1.raw.md` and `S150-T82-5a-codex-c1.raw.md`;
  - my own code under `PayPin/`, the `init.sql` record table and `DockerHarness`, to build the Docker fact.
- **Did not read:**
  - I opened nothing else under `.claude/reviews`;
  - no goldens, CI output, sprint log, plan, or any `.claude` file beyond the ruling and the two review files;
  - no printed PIN-1 text appeared in anything I read.
- **Did not run:** PIN-1 or the demo payroll. The reader fact inserts one hand-written row and never calls them.
- **One slip to disclose:** I ran `ls` on the Orchestrator's scratchpad folder, which showed file names only. I opened none of them except my own scripts.

## Found, not fixed
Nothing new.

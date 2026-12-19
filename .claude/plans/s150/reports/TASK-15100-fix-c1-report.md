TASK-15100-FIX-C1-REPORT

Fix cycle 1 is committed as `e15df6f2` on top of `ad907772`; `git log` at the start showed `ad907772` and `15c37767` (the third line was `dcd995a0`). Both facts pass at the tip on the local PostgreSQL 16 cluster. Under the widening mutation both fail on the April-zero line, as the ruling asked. Both classes are Docker-gated, so CI-W4 still has to read them by name.

**Diff** (the two Performance files, +28/−19):
- **April first.** In both facts the April-zero assertion now runs before the total, with a remark that a reach widened into April fails on that line.
- **Per-month checks.** `PayInputsLockTimingTests.LargePublishWhileExportsWait_Recorded` now asserts 300 in each of January, February and March. That closes the case where 300/300/299 plus one stray row passed.
- **Red-condition remarks.** They now say the April-zero assertion fails first on a widening, and a lost or stray month fails the total or a per-month check.
- **Warm-up wording.** The warm-up OK26 publish is described as dated 9 November 2026 and reaching from that date on (open-ended), where nothing is exported. This is fixed in the `ConfigPublishTimingTests.cs` docstring and in the comments in both files.
- **Seed wording.** Both seed docstrings say "five" statements.
- **"Thousands of months".** It is reworded to "every paid month it reaches".
- **Over-long line.** The `ConfigPublishTimingTests.cs:29` line is wrapped.
- **`ExportedMonths` tied to the seed.** `generate_series(1, @months)` is fed by `ExportedMonths` in both files, so the printed value cannot drift from what is seeded.

**Local runs.**
- **Setup.** Port 55661 with a fresh database per run. The shim was applied and then reverted, and `TestFixtures.cs` is clean in the commit. The cluster is stopped and deleted, and `pg_isready` on 55661 gives no response.
- **Green at the tip.** Both facts passed, and the printed lines show `exportedMonths=4 reachedMonths=3 rowsLanded=900`.
- **Red under the mutation.** I used `hi = toExclusive + 7 days` in `SelectExportedMonthsAsync`. Both facts fail on the April-zero assertion (`Expected: 0, Actual: 300`) with `rowsLanded=1200`.
  - `ConfigPublishTimingTests.cs:line 95`
  - `PayInputsLockTimingTests.cs:line 179`
- **Reverted.** The mutation was reverted with `git checkout -- src` and never committed.

**Gate:**
- **Build.** The `-m:2` build gave 0 errors and 145 warnings. An incremental build showed 144, so I rebuilt with `--no-incremental` to get the real figure.
- **Tests.** Unit 2501/2501, DemoSeed 203/203, Regression `Category!=Docker` 224/224.
- **GOLDEN-CHECK and RETIRE-CHECK.** GOLDEN-CHECK (`15c37767..HEAD`) prints nothing. RETIRE-CHECK prints the same eight files as in cycle 0, none of them mine.
- **Diff check.** `git diff --check` is clean.

**Found, not fixed:**
- **CRLF warning.** `git` warns "LF will be replaced by CRLF" for `ConfigPublishTimingTests.cs`. It is harmless and appeared on the first commit too.
- **The April-zero assertion in the lock fact.** It runs after the publish answers, so a widening reaches it only once the publish has landed. That is the intended order, and I changed nothing there.

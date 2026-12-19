Verdict per checklist item for TASK-15100 fix cycle 1 (`ad907772..e15df6f2`):

- **Files outside the grant: PASS.** The diff stat shows exactly two files. They are `tests/StatsTid.Tests.Regression/Performance/ConfigPublishTimingTests.cs` and `.../PayInputsLockTimingTests.cs`. `TestFixtures.cs` is not touched.
- **Renamed facts: PASS.** The hunk headers show `LargeCentralPublish_RowCountAndHold_Recorded` and `LargePublishWhileExportsWait_Recorded` with unchanged names. No `[Fact]` was added or removed.
- **Determinism: PASS.** The new assertions are COUNT queries on fixed constants. The per-month loop (`PayInputsLockTimingTests.cs:182`) uses `ReachedMonths`, and `ExportedMonths` (value 4) feeds `generate_series` at `ConfigPublishTimingTests.cs:143` and `PayInputsLockTimingTests.cs:474`. There is no clock, random or ordering dependence in the added lines. `gen_random_uuid()` was already in the seed and doesn't affect the counts.
- **Secrets and untagged `shortcut(pending)`: PASS.** The added lines contain neither. The `'dev-only'` password hash is pre-existing context, not an added line.
- **No local-PostgreSQL shim: PASS.** The added lines contain no `PostgreSqlBuilder`, `PostgreSqlContainer`, `55660`, `55661` or `STATSTID_LOCAL_PG_FRESH`. `TestFixtures.cs` is unchanged.
- **No `Skip =`, no `[Trait]` removed: PASS.** There is no `Skip =` in the added lines and no `Trait` in the removed lines.
- **RETIRE-CHECK terms: PASS.** The case-insensitive grep of the full term list over added lines returned no match.
- **Golden files: PASS.** None appear in the diff stat.
- **`// S150 TASK-15100:` remark on changed expected values: PASS.**
  - The 900 and April-zero expectations still sit under the remark at `ConfigPublishTimingTests.cs:93` and `PayInputsLockTimingTests.cs:177`.
  - The expected values themselves are unchanged (`Persons * ReachedMonths`, April 0). Only the order changed and a per-month loop was added.
  - The new April-first assertions and the added loop sit under that remark.
- **Commit prefix and `Co-Authored-By`: PASS.** The subject starts `S150 TASK-15100 fix c1:` and cites R-5a-190. The trailer is `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.

Brief contradictions: none.

Observed, not in checklist:
- The docstring edits say "reaches from that date on, open-ended" for the 9 November warm-up. That is a changed claim about reach semantics, and I did not verify it against the publish code.
- The comment "by five set-based statements" matches the five `ExecAsync` calls in `ConfigPublishTimingTests.cs`. I did not count the equivalent in `PayInputsLockTimingTests.cs`.
- The new April-first assertion is a reorder, so the test result is unchanged. It only makes the failure message more precise.

verdict: PASS

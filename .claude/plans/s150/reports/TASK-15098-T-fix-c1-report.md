TASK-15098-T-FIX-C1-REPORT

Both additions are in and the class runs green. The new stale-save fact turns red under a task-local mutation. I made one commit, `332becf5`, on the branch at tip `396fc0e7`. It is signed `Co-Authored-By: Claude Sonnet 5.5`, staged by explicit path, and I did not merge. It changes only `tests/StatsTid.Tests.Regression/Config/AgreementConfigSaveKeepsMembersTests.cs`.

**1. Stale save, NOTE 1: `EditorSave_StaleIfMatch_Refused412_NothingWritten` (R, Docker, CI-pending).**
- The off-defaults draft is saved once with its first ETag (200), then again with the same ETag.
- The second save must answer 412. The stored row must equal the first save's result, `updated_at` and `version` included. The draft must have exactly one `UPDATED` audit row.
- **Green at my tip.** The class ran 11 of 11 on the local cluster, this fact among them.
- **Red under the mutation.** I changed `UpdateDraftAsync`'s version check, `AgreementConfigRepository.cs:385`, to `if (false && currentVersion != expectedVersion)`. That is the draft-save check; the same condition at `:675` belongs to the archive and was left alone. The run was in a detached worktree at `332becf5` and the mutation is not committed. The fact then fails with:
  `a save with a stale If-Match expected 412, got 200: {"configId":"d1320dcd-…","agreementCode":"HK","okVersion":"OK26","status":"DRAFT","version":3,…"eveningRate":1.35,…}`
  This shows the second save wrote a third version.

**2. Fact 8's outbox leg, NOTE 2.** The check in `EditorSave_DifferentKey_Refused409_NothingWritten` now uses the stream form `stream_id = 'agreement-config-{id}' AND event_type = 'AgreementConfigUpdated'`.
- **Positive control:** a second off-defaults draft in the same database gets one real save, and the same count must read 1.
- **Delta:** the main draft's count is read before the two refused legs and must be unchanged after each one.
- **Result:** green at my tip. Fact 8 itself was not rerun on the parent or under L-4 after this change. Its earlier red, 200 where 409 is expected, comes at the 409 assertion, before the new leg is reached. So the new leg's own red has not been observed.

**Local run.** The cluster on port 55660 was in fresh mode, with the t15094 scripts and shim re-rooted. The shim was reverted before the commit and is not in it. After the run the cluster was stopped and deleted, nothing listens on 55660, and the probe worktrees are removed.

**Gate.**
- **Build:** 0 errors, 145 warnings.
- **Tests:** Unit 2490, DemoSeed 203, Regression `Category!=Docker` 220, all green.
- **Out-of-scope diff:** `git diff --stat 396fc0e7 HEAD -- . ':!tests'` prints nothing, and `git diff --check` is clean.
- **RETIRE-CHECK:** per-file counts identical to the base I recorded.
- **BLOCK-CHECK:** one line, `BackdateWorklistS144SchemaTests.cs`.
- **Widened spelling check:** only the two frozen `PreWaveOne-*.json` fixtures, which are allow-listed.

**Not checked:** the new stale-save fact is CI-pending, like the rest. Only `AgreementConfigSaveKeepsMembersTests` was run on the cluster; the other classes from the first report were not rerun, as nothing outside that class changed.

My first report above still stands for everything else.

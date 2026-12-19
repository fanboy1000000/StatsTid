# CI-W4 read list (S150, wave 4)

CI-W4 runs on **TASK-15082's reviewed tip** (`858554cd`; master `7a19181f` + TASK-15082). The goldens are absent there, so PIN-1 prints the capture. It is pushed as `ci/s150-w4`, a draft PR whose body's first line is "EVIDENCE ONLY — S150 checkpoint CI-W4; never merge". It is read by hand from the job logs and the trx files, never from the job colours.

**This file is the Orchestrator's; it holds no printed text, and none is ever pasted into a message to TASK-15082 or into a lens prompt (W4-3).**

## 0. Before the push (O-14a, W4-4)

The reviewed tip's sha and the six hand files' blob ids (`git ls-tree -r <tip> -- tests/StatsTid.Tests.Regression/PayPin/HandDerived`) are logged in the sprint log. From then on, a hand file changes only by a recorded ruling.

## 1. Expected reds, exactly (plan CI-W4 row; R17)

- `DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` and `…World20260715_June2026_EqualsGolden`, each failing "golden capture" with the v2 text between its markers;
- `PinOracleTests.GoldenEqualsHandDerivation`, both rows, failing "awaiting capture (O-14)".

**Anything else red is a STOP.**

## 2. Totals

| Suite | Expected |
|---|---|
| Unit | 2501 / 2501 |
| DemoSeed | 203 / 203 |
| Regression | all executed; only the four reds of § 1 |
| Smoke | 10 / 10 |
| E2E | 7 / 7 |
| vitest | 1679 / 1679 |
| docs | green |

## 3. Read by name: executed and green

- **AC-4.3:** `PinWideningFixtureTests`, six cases, including `Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly`. That is the renamed scenario 5 fact; the brief's name `…StoredSickHours…` is not expected (R-5a-189).
- **TASK-15082's Docker fact:** `PayRecordReaderTests.ReadRecordsAsync_MapsEachColumnToItsMember`.
- **TASK-15100:**
  - `ConfigPublishTimingTests.LargeCentralPublish_RowCountAndHold_Recorded` and `PayInputsLockTimingTests.LargePublishWhileExportsWait_Recorded`;
  - **the ancestor check:** `git merge-base --is-ancestor dff25183 <CI-W4 tip>` (TASK-15100's merge is in the run);
  - **both printed lines** show `exportedMonths=4 reachedMonths=3 rowsLanded=900` (R-5a-190, Fable NOTE 4).

## 4. After the read

- **F9's dated line** in `docs/operations/performance-finding-register.md` (R-5a-190, Fable NOTE 2): the publish fact lands 900 rows since TASK-15071 (AC-3.5), so its milliseconds compare per row, not with the 1,200-row figure.
- **O-14 (W4-11):**
  1. Cut both captured texts from the log (`scratchpad/cutpin.js`).
  2. Place them, uncommitted, as `PayPin/Golden/demo-2026-01-15.golden.txt` and `demo-2026-07-15.golden.txt` in a **detached worktree** of the CI-W4 tip.
  3. Run `PinOracleTests` there (non-Docker).
  4. **Only a green result is committed,** unchanged, onto TASK-15082's branch.
  5. **On red, nothing is committed.** The sprint log gets each differing cell by place only (file, line, field, and its class F / S / I).
  6. The agent is sent back with those places and nothing else, for one re-derivation.
- **Then** `PinOracleTests` green on the branch locally, then TASK-15082's merge and GATE, then C-1 … C-5.

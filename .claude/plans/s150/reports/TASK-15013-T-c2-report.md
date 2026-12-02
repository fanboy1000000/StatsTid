TASK-15013-T-c2-REPORT

**In plain words.** The cycle-2 fixes are done and are test-side only; `src/` is untouched. The three docstrings are corrected, three edge facts are added, M-7 was run for the open recheck note, and the Docker list is corrected to six. The gate is green: build 0 errors / 146 warnings; Unit 2025; DemoSeed 180; Regression `Category!=Docker` 186. Commits on `s150-15013-t`: `72204ecd`, tip `6a79d530` (on top of `31f83eac`). Nothing pushed. The report file `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15013-T-c2-report.md` holds this same text.

**R-5a-81 (docstrings).**
1. The leaver day-after fact in `MembershipBoundaryFreezeTests.cs` now names `15013-T/L-9` as its mutation. Its red condition now says L-9 (day-after left null when a cutoff exists) writes null and fails. L-5 does not redden it, because 31 March is also off there.
2. `W0ManifestReplayTests.cs` no longer claims a live-read "throws or differs". It now says the fixture only asserts "not refused, byte-identical". It points to the local twin `W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader` (neither reader wired) and to M-39 (CI-M2) for the live-customs read.
3. `MembershipEditedInsideTheMonthAfterTheCalculation_Refused`: **the lock allowed M-7.** Detached worktree at `72204ecd` (in the scratchpad, since the harness refuses a path under `.claude/worktrees`), `EnsurePayInputsUnchanged` returns before comparing; patch `scratchpad\mut-M-7.patch`. Filter: `MembershipRecheckTests` plus `PayInputsRecheckTests`; 20 of 29 red. Observed red: this fact for **both** routes, Export and Correction. The same run reddened `MembershipEditDatedTheDayAfterTheMonth_Refused_NamesTheLastPiece`, the timeline facts, the custom facts and the existing `PayInputsRecheckTests` arms. The docstring names M-7 as the observed red and says no single-comparison break can redden it, since pieces, runs and the timeline each catch the edit. L-14 (pieces and timeline removed) left it green.

**R-5a-82 (three edge facts, Unit, expected values from the spec).**
- `MembershipChangeOnTheFirstDayOfM_IsNoCutInsideM_ContextKeepsTheOldValue` (kind N). On until 28 Feb, off from Sun 1 Mar. Expected: one segment 1–31 Mar; pieces (23–28 Feb, on, day-after null) and (1–31 Mar, off, day-after false); timeline one row (1 Mar off). Mutation **L-15** (the boundary dates keep the timeline's first row): red (7, `scratchpad\mut-L-15.patch`). It reddens this fact; it also moves the piece indices, so six other freeze facts redden as a side effect.
- `MembershipEditDatedTheDayAfterTheMonth_Refused_NamesTheLastPiece` (kind N). Calculated with no rows (day-after true, asserted as non-vacuity); then off from Wed 1 Apr. Expected: 409 for March, detail "piece 1 differs" (piece 0 is the context week). The piece's day-after value and the timeline each catch it, so it has no single-member mutation. Observed red under M-7. The detail wording is the code's; the refusal itself is the spec.
- `CustomOnAContextDay_IsFrozenInTheContextRun` (kind N). "All" single date, Wed 25 Feb, paid day off, whole day, given to all. Expected: context run holds (25 Feb, PAID_DAY_OFF, WHOLE_DAY, no time, no hours, GIVEN_TO_ALL); March run empty. Mutation **L-16** (customs only for days in March): red, exactly this fact (`scratchpad\mut-L-16.patch`).
- Unit is now 2025 = 2022 + 3.

**R-5a-83 (CI-W1 read-off list), names confirmed against the code.** The new Docker facts are six:
- `CustomEdit_TripsTheRecheck` (`Concurrency/MembershipCustomsRecheckTests.cs`)
- `MembershipEdit_TripsTheRecheck` (same file)
- `MembershipEdit_DatedBeforeMAndAfterTheLedgerStart_TripsTheRecheck` (same file)
- `Replay_OfAManifestStoredBeforeWaveOne_Succeeds_ByteIdentical` (`Segmentation/W0ManifestReplayTests.cs`)
- `PostgresEmployeeHrFactsReader_ReadsEveryForm_AndSkipsAVoidedRow` (`Payroll/PayrollReadersReadBackTests.cs`)
- `PostgresCustomaryDayReader_ReadsEveryForm_SkipsAVoidedRow_AndNeverInheritsFromTheMao` (same file)

The two re-pinned facts in `Config/EmployeeHrFactsTests.cs` are `Edit_MembershipSupersede_CutsThePayrollMonthAt16March` and `Edit_RegimeOnlySupersede_CreatesNoPayrollBoundary`. The earlier report's "five Docker facts" is replaced by this list of six. The Docker facts are still CI-pending, not run here.

**R-5a-84 (L-3).** The Docker copy of L-3 (`task-local-15013-T_L-3.at-31f83eac.patch`) stays out of CI-M2. L-3 is recorded as proved locally by its five unit reds: `MembershipEditedBeforeTheMonth_…`, both `UsedWithNoTimeline_…`, `UsedWithAnEmptyTimeline_…` and `OnlyTheTimelineDiffers_…`. In the colour table, `MembershipEdit_DatedBeforeMAndAfterTheLedgerStart_TripsTheRecheck` therefore has no CI-M2 mutation claim; it is a kind F fact whose red is the base code not comparing a timeline. Only M-19 goes to CI-M2 from this task (patch `plan-M-19.by-15013-T.at-31f83eac.patch`, unchanged; `src` has not moved).

**Measured.**
- Build 0 errors / 146 warnings.
- Unit 2025/2025, DemoSeed 180/180, Regression `Category!=Docker` 186/186.
- GOLDEN-CHECK against `f717007d` empty; `git diff --stat 23e21ee8 HEAD -- src` empty.
- Gate ran as background lock-waiting scripts (one dotnet command per hold), as in the first report. `dotnet build-server shutdown` ran. No stale lock; no MSB4166.

**Not built / not checked.** Docker facts unrun (CI-pending). The not-mine items (stale `src` remarks, per-part totals against an uncut month, the `HrFactsSection.tsx` screen note) are untouched.

**Brief contradictions.** None new. **Declared deviations.** None new (the scratchpad mutation worktree is as declared before). **Found, not fixed.** Nothing new. **Shortcuts taken.** None.
TASK-15012-T-c2-REPORT

The full report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15012-T-c2-report.md`. This message is the same report in compact form.

Branch `s150-15012-t2`, tip `1224610f`, on `bca0b670`. Only `tests/**` changed, and `git diff --stat bca0b670 HEAD -- src` prints nothing. Nothing is pushed or merged. `git log --oneline -4` at the start: `bca0b670`, `18eec06b` (REGEN), `ca0604f5`, `332f2a16`.

## In plain words
The reviewers found that cancelling a scheduled HR change now records which earlier record came back, and that the last possible date (9999-12-31) is refused. This pass pins both and tightens three weak spots in the proofs.
- **Cancel names what came back:** the event and audit row now name the reopened earlier record. A cancel with nothing to reopen is pinned to name none.
- **9999-12-31 is refused** on the save and on the replace, with code `DATE_OUT_OF_RANGE`, and nothing is written.
- **"The earliest changed day wins" now bites.** The old fact could not tell a forward walk from a backward one; the new one can.
- **A weak fact made strict:** the "reads skip a cancelled row" fact only passed by insertion order, so the cancelled row is now inserted first.

Docker does not run here, so every route fact is CI-pending.

## Pins
1. **Void flipped**, labelled `// S150 R-5a-95:`. `Void_ScheduledRow_KeepsItVoided_AndReopensThePredecessor_Audited` now expects the VOIDED event's `precedingFactsId` and the audit `new_data.reopenedFactsId` to equal the reopened "on" row's id. `Void_OnlyRow_...` pins null or absent on the event and no `reopenedFactsId` key on the audit row.
2. **9999-12-31:**
   - `LastDateOfTheDateType_Refused_DateOutOfRange_NothingWritten` (Docker, Theory `put` and `replace`) expects 400 with `fields` exactly `[{EffectiveFrom, DATE_OUT_OF_RANGE, nearestValid null}]` and nothing written.
   - `LastDateWithUnknownRegime_BothFieldErrorsInOne400` expects both field errors in one 400.
   - **Premise:** "a regime in the body" is read as one the vocabulary refuses (`BOGUS`). A valid regime leaves only the date error, as the c2 report says.
3. **Earliest wins:**
   - New Unit fact `TheEarliestOfTwoDifferingBoundariesWins` expects Tuesday 30 June 2026, not 14 July.
   - `FirstDifferingDayWins_NotTheLastBoundary` stays beside it. Its docstring now says it does not pin the order, because only one boundary differs.
4. **Codex's pins:**
   - `ADifferenceBeginningAtMinValue_ReturnsMinValue`. It is not red under M-16, and no mutation is claimed.
   - `AVoidedRowThatDisappears_ChangesNoDay_StartsNothing`. **Premise, read from the caller:** `WriteForHrFactsChangeAsync` receives `LockTimelineAsync`'s ACTIVE rows on both sides, so a VOIDED row normally never reaches the function. The fact pins that the function skips one it is handed, and is red under L-3.
5. **`GetLiveAsync` fact:** the VOIDED row is inserted first. Its bite rests on heap order, which cannot be observed here.
6. **Patch path:** the patches live in `...\.claude\plans\s150\mutations-w1\`. My earlier report named the scratchpad `reports` folder, where I had written them. My sandbox refused a write into the plans folder, so the Orchestrator should copy `task-local-15012-T_L-4.at-1224610f.patch` there, and L-1 to L-3 if not yet kept.

## Mutation 15012-T/L-4 (boundaries walked latest first)
Applied as `foreach (var day in boundaries.Reverse())` in a detached worktree at `1224610f`. Result: **1 red of 16**, `TheEarliestOfTwoDifferingBoundariesWins`, and nothing else. The worktree is removed. The patch is `...\scratchpad\reports\task-local-15012-T_L-4.at-1224610f.patch`.

## Measured and gate
- **Build:** 0 errors. The first full build after my edits showed 147 warnings against 146: a CS8620 nullability warning in my new fact (`HrFactsVoidReplaceTests.cs:538`). I fixed it, and no HR-facts file warns now. I did not re-run a full-solution count after the fix, so 146 is inferred (147 minus the warning I removed), not measured. The incremental rebuild reported 142.
- **Unit:** 2067 / 2067 (2064 + 3 new).
- **DemoSeed:** 180 / 180.
- **Regression `Category!=Docker`:** 186 / 186.
- **GOLDEN-CHECK:** prints nothing.
- **Machine:** `dotnet build-server shutdown` was run.
- **Docker facts:** CI-pending.

## Brief contradictions
None.

## Declared deviations
None.

## Not built / not checked
- The Docker facts are not run.
- Whether "a regime in the body" means a refused regime (see pin 2); CI can confirm.
- No mutation on the `MinValue` fact.

## Found, not fixed
Nothing new. The Unit guard pins only the pure function, not the `-infinity` storage behaviour that TASK-15012's c2 report records.

## Shortcuts taken
None.
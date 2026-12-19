TASK-15061-T-REPORT

The test pass is done and committed on `s150-15061`, four commits on top of `69c646b8` (tip `17232f99`). Every red TASK-15061 listed is green again, and the new facts for the exception in pay are written. The 7 new Docker facts and the Docker fixtures I touched ran green on a throwaway local PostgreSQL 16 cluster, so they are CI-pending, not locally green. The one brief item I could not follow as written is the `FlexCapExceptionTests` class name for the recheck facts (see Brief contradictions).

## First action
- `git log --oneline -3` in the worktree showed `69c646b8`, `90b71447`, `2d73c345`; `git status --short` was empty.
- I added no other worktree. C: was above 4 GB throughout.

## Facts (all new; derived from the spec, none read back from a run)

**Unit, local, kind N** (`tests/StatsTid.Tests.Unit/Payroll/FlexCapExceptionFreezeTests.cs`, 5 facts):
- `ActiveException_CutMonth_FreezesTrueOnBothPieces_NeverOnTheContextPiece`:
  - March 2026 cut at 16 March; frozen pieces and the request to the engine are: context 23-28 Feb none, 1-15 Mar true, 16-31 Mar true.
  - The reader is asked only for (person, 2026, 3).
  - Source: r3.1 REF:205, ADR-043 D6.
- `NoException_MemberIsAbsentFromTheFrozenBytesAndTheRequest`:
  - No `flexCapException` anywhere, never false.
  - An exception month's piece keys differ from a no-exception month's by exactly that one key.
- `LeaverMonth_EveryInPeriodPieceCarriesTheException` (carry C-1):
  - Last day 15 March plus a profile change on 11 March gives two in-period pieces, both true, and the request agrees.
- `Replay_SendsTheFrozenException_NeverAsksTheReader_AndNeedsNone`:
  - Replays on a service whose live reader says no and counts its asks, and on a service built without the reader.
  - Both send the frozen true; the counting reader is asked zero times.
- `NoExceptionReader_Calculation_Throws_NamesRegistration_BeforeTheDerivationReadsAnything`:
  - Throws `InvalidOperationException` naming `IFlexCapExceptionReader` and the registration file.
  - The customs reader is never asked, the engine gets no call, nothing is stored.

**Docker, CI-pending** (7 facts):
- `Concurrency/FlexCapExceptionRecheckTests` (new class, 4 facts):
  - Fact 1 (F): `Revoke_BetweenCalculationAndRecording_TripsTheRecheck` — 409 `payroll-inputs-changed` with the export sentence, month 2026-03, nothing written; the retry answers 200 and the engine body has no key.
  - Fact 1 grant (F): `Grant_BetweenCalculationAndRecording_TripsTheRecheck` — same 409; the retry sends `flexCapException:true` on every in-month piece.
  - Fact 1b (F): `Grant_WhileACorrectionWaits_TripsTheCorrectionRecheck_NothingWritten` — 409 with the correction sentence; record, outbox, audit and idempotency marker unchanged.
  - Carry C-2 (N): `MonthWithoutAnException_PostsNoFlexCapExceptionKey_AndIsRecorded` — no key in any timeline piece, the month records.
- `Payroll/FlexCapExceptionPayTests` (new class, 3 facts, end to end through the real route, host and engine):
  - Fact 4 (F): `Exception_CoversItsMonthOnly_JuneKeepsTheHours_JulyForfeitsAsOrdinary`.
    - June: `EXCEPTION`, removed 0, closing 40.00, stretches `2026-06-01..2026-07-01 ON`, no `FLEX_PAYOUT`, stored pieces true.
    - July: opens `CHAINED` 40.00, `FORFEITED` 3.00, closing 37.00, stored pieces carry no member.
  - Fact 4b (F): `ExceptionWithinTheCap_RecordsWithinCap_AndTheStoredPiecesCarryTheMember` — plus cap 50, closing 40.00, `WITHIN_CAP`, pieces true.
  - Fact 4c (F): `Correction_AfterAGrant_RecordsException_AndTheCorrectionEventCarriesTheState` — export `FORFEITED` 3.00 / 37.00, grant, correction records `EXCEPTION`, removed 0, closing 40.00 (before 37.00, after 40.00); the correction event carries `EXCEPTION`.
  - Red conditions on master: the grant route or reader does not exist; pay ignoring the exception records `FORFEITED` 3.00 / 37.00.

Helpers I added to existing test files (`tests/**` only):
- `RecordingEngine.LatestTimelineBody()` in `Concurrency/PayInputsLockTestKit.cs`.
- `GrantExceptionAsync` and `FrozenPiecesAsync` in `Payroll/FlexRecordingWorld.cs`.

## CHECK reversal and harness copy
Moved to TASK-15060-T by W2e-7 and OQ-W2e-1 = (b), and already merged. I touched nothing there.

## G1 and G4 (deleted, re-run, capture copied unedited)
- **G1:** only the `SegmentManifestCreated` line moved. The `#nulls` line did not move, so there are no alternation flips to list.
  - Key-set difference: exactly `planInputs.pieces[0].flexCapException = false` and `pieces[1].flexCapException = true`. Nothing removed.
- **G4:** both literals (`1.serialize`, `2.reserialize`) gain the same two keys and nothing else.
- **Value changes:** 164 on G1 and 320 on G4, all explained by the factory's one running counter in name order. Each piece's new member consumes one step.
  - Piece 0's later members shift +1; piece 1's constructor members shift +1; everything visited after both pieces shifts +2.
  - Examples: `asOfOutboxId` 1043 → 1045; `absenceEventIds[0]` `0000002a…` → `0000002c…`; `pieces[1].from` 29 Mar → 30 Mar; `pieces[1].partTimeFraction` 0.25 → 7.40 (decimal pool index 5 → 0, +1); `pieces[0].onFlexScheme` False → True (+1); `pieces[1].onFlexScheme` False → True (+2).
  - Full diffs are in the scratchpad: `g1diff.txt`, `g4diff.txt`.
  - The factory sets the new member to false on piece 0; production never writes false, so that pins serialization only.
- **GOLDEN-CHECK** against `d4bd9613` lists only `G1-events.golden` (1 line) and `G4-planinputs.golden` (2 lines).

## Fixture repairs
- **Reader used:**
  - A declared fake, `NoFlexCapException`, added beside `NoCustoms` in `EmploymentWindowPcsFixture` (Unit) and `Segmentation/TestFixtures` (Regression).
  - It is passed in 25 files through a perl insert before each `customaryDayReader: new …NoCustoms()` line, with a `// S150 TASK-15061-T (R-D82):` comment: 8 Unit files, 17 Regression files.
  - `EmploymentWindowPcsFixture.BuildPcs` also gained an optional parameter.
  - `PostgresFlexCapExceptionReader(_db)` is used in `SplitMonthPayrollTests` and `WeeklyPayrollTests`, green on the local cluster.
  - Unit went 101 reds → 0 and Regression 2 → 0, including the 14 pre-emptions, which see their own refusal again.
  - No expected value changed. The only code edits are the added reader argument and the new fake classes.
- **Census (30 files that build the service):**
  - 25 edited as above.
  - 4 unchanged, none reaches the derivation: `OrganisationHistoryWiringTests`, `RuleEngineFailureLoggingTests`, `PcsConstructionCouplingTests`, `StaleMonthComparisonTests.RecheckPcs` (the recheck-opening path only).
  - 1 replay-only site in `MembershipBoundaryFreezeTests` (about line 519), unchanged on purpose.
- **Postgres reader tried in `TestFixtures.BuildPcs`, then reverted:** its harness database holds only the tables the harness DDL copies, not `flex_cap_exceptions`. 17 facts in 11 classes went red locally; with the fake they are green again (32/32 and 112/112 across the 31 classes touched).
- **`DatedPayrollFixture` and `ConfigLookupFailClosedPayrollTests` build no service by hand;** they use the real host, which has the real reader. TASK-15061's report guessed otherwise.

## Mutations (`15061-T/L-n`)
Applied in place on `PeriodCalculationService.cs`, then `git checkout -- src`. This was the patch method; R-D82 allows no extra worktree. `git status --short src` was empty after each run.

| id | change | facts red | one failure |
|---|---|---|---|
| L-1 | recheck's piece comparison nulls the member | Docker: `Revoke_…`, `Grant_BetweenCalculationAndRecording_…`, `Grant_WhileACorrectionWaits_…` (local cluster, 3 of the 4 recheck facts) | `expected 409 payroll-inputs-changed, got 200` |
| L-2 | member on the first piece only | `ActiveException_CutMonth…`, `LeaverMonth…`, `Replay_SendsTheFrozen…`, `NoException_MemberIsAbsent…` | Expected `("2026-03-01","2026-03-15","true")`, Actual `(… null)` |
| L-3 | member frozen as false instead of omitted | `NoException_MemberIsAbsent…`; Docker `Revoke_…` and `MonthWithoutAnException_…` | `Assert.DoesNotContain() Failure: Sub-string found` |
| L-4 | replay consults the reader | `Replay_SendsTheFrozen…` | `Assert.Empty() Failure … ("EMP-S150-15061T-FZ", 2026, 3)` |
| L-5 | a customs read before the refusal | `NoExceptionReader_Calculation_Throws…` | `Assert.Empty() Failure … ["STY01"]` |

Base sha for all: `a816649d`. Logs are `t61-umut2..5.log`, `t61-dmut1.log` and `t61-dmut3.log` in the scratchpad.

## Local PostgreSQL evidence
- A throwaway PG16 cluster on port 55657 and an untracked shim redirecting Testcontainers to it, excluded through `.git/info/exclude` per R-D79.
- My 7 new facts: 7/7 green.
- 31 classes through the changed builders: 112/112 green after the `TestFixtures` revert.
- The three port-5432 classes were never run.
- The cluster is stopped and deleted, the shim and the exclude line removed, and `git status --short` is clean.

## Measured (gate results)

| Step | Result |
|---|---|
| Build `-m:2` under the lock | 0 errors, 145 warnings (baseline held) |
| Unit | 2576/0 (2571 baseline + 5 new) |
| DemoSeed | 203/0 |
| Regression `Category!=Docker` | 220/0, both reds green; no new non-Docker facts |
| GOLDEN-CHECK vs `d4bd9613` | `G1-events.golden` and `G4-planinputs.golden` only |
| `git diff --stat 69c646b8 HEAD -- src frontend docs docker tools` | prints nothing |

## Brief contradictions
- **"Add your recheck facts to `FlexCapExceptionTests`."** That class sits on the Backend host fixture and has no payroll host or per-fact database. I put the recheck facts in `FlexCapExceptionRecheckTests` and the end-to-end facts in `FlexCapExceptionPayTests`. AC-2.20's "Verified by" column should name them.
- **"A Docker fixture gets the Postgres reader."** Only where the database holds `init.sql`'s tables (`SplitMonthPayrollTests`, `WeeklyPayrollTests`); the harness-DDL fixtures keep the fake, as above.
- **"23 files build the service" and TASK-15061's "16 Docker files should go red".** Neither holds. 30 files build it; `ConfigLookupFailClosedPayrollTests` uses the real host. All affected Docker classes pass with the repairs.

## Not built / not checked
- **CI-pending Docker facts (11):** the 7 new ones above, plus the existing Docker classes through the changed builders (`SplitMonthPayrollTests`, `WeeklyPayrollTests` and the 29 others in the filter). Local runs are evidence only.
- **The ordering "the customs reader is never asked" in the never-silent fact:** admission's own reads (HR facts, approval, hours) run before the refusal, per TASK-15061's report. I pinned only what the derivation reads.
- No CI-M mutation for the three end-to-end facts. The candidate is "pay ignores the exception" (turns fact 4 and 4c red); I did not run it.
- A damaged manifest carrying false is sent as no exception; no fact pins it.

## Declared deviations
- Class placement, as above.
- Mutations applied in place and restored with `git checkout -- src`, because R-D82 forbids an extra worktree.

## Found, not fixed
None new. TASK-15061's own report already names the unnamed database-failure inside the recheck.

## Shortcuts taken
None.

Files are in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15061\tests\`:
- `StatsTid.Tests.Unit\Payroll\FlexCapExceptionFreezeTests.cs`
- `StatsTid.Tests.Regression\Concurrency\FlexCapExceptionRecheckTests.cs`
- `StatsTid.Tests.Regression\Payroll\FlexCapExceptionPayTests.cs`
- `StatsTid.Tests.Unit\Serialization\Goldens\G1-events.golden`
- `StatsTid.Tests.Unit\Serialization\Goldens\G4-planinputs.golden`

The progress report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15061-T-report.md`.
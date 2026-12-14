TASK-15061-REPORT

## Summary

Pay now reads a manager's flex-cap exception, freezes it into the month's proof, sends it to the rule engine, and the pay-inputs recheck catches a grant or revoke that lands between calculation and recording. The build passes with 0 errors and 145 warnings (the baseline), and both diff checks print nothing.

The cost is 103 local test reds, all expected and all for TASK-15061-T: 101 are fixtures that build the payroll service without the new reader, and 2 are the G1 and G4 goldens. I edited no test. The full red list is in the report file.

## In plain words

A manager can already record that, for one person and one month, the flex cap removes nothing at the month's end (TASK-15060). The engine can already honour that (TASK-15091). Pay now connects the two:

- **It reads the decision** before it works out a month: does the person hold an ACTIVE exception for it?
- **It freezes the answer** on every piece of the month. A month without an exception freezes exactly the bytes it froze before.
- **It sends it to the engine**, whose month-end cap test then keeps the hours above the cap. A replay sends the frozen value and never asks again.
- **It catches a late change.** A grant or revoke between calculation and recording changes a piece, so the recording stops with `payroll-inputs-changed` (409) instead of paying on the old state.

## First action
- HEAD was `d4bd9613` and `git status --short` was empty, so no fast-forward was needed.
- C: had 4.8 GB free at the start and 4.7 GB at the end.

## Commits on `s150-15061` (not merged, not pushed)
- `4d7b5292`: the reader and its registration.
- `2d73c345`: the frozen member, the never-silent reader in the service, the wire, and the recheck remarks.
- `90b71447`: the three cap-state remarks.
- `69c646b8`: a remark precision fix (comment lines only).

8 files, +224 / -39.

## The reader
- **What it is:** `IFlexCapExceptionReader.HasActiveAsync(employeeId, year, month)` and `PostgresFlexCapExceptionReader`.
- **The query:** one `SELECT EXISTS (… FROM flex_cap_exceptions WHERE employee_id, year, month AND status = 'ACTIVE')`. It runs on its own connection and takes no lock, in the same shape as `PayrollExportService.cs:814-823`.
- **What it answers:** a month whose only row is REVOKED counts as no exception. A departed person is read like anyone else; the engine decides what the exception changes.
- **Registration:** `Program.cs:158-162`.
- **The never-silent refusal:** `RequireFlexCapExceptionReader` (`PeriodCalculationService.cs:620-631`), the first statement of `DeriveEvaluationInputsAsync`. It fires on every forward calculation and every recheck, before any engine call or write. The verbatim sentence is in the report file.
- **A replay never reaches it.** None of the 97 failure stacks that throw from the refusal passes through `ReplayAsync`. The red "Replay…" facts fail in their forward calculation first.

## The frozen member
- **Name:** `FrozenPiece.FlexCapException`, a `bool?` left out of the JSON when null.
- **Where it is set:** read at `:1446`, set at `:1506` on every EMPLOYED segment's piece.
- **Its values:** true when an exception exists, otherwise null, never false.
- **Context pieces carry none.**
- **The marked set is exactly the set the engine compares (carry C-1):**
  - context pieces end the day before the period, so the engine never compares them;
  - a NOT_EMPLOYED segment has no piece;
  - every segment piece lies inside the period, so all of them are compared, and they get the same value, unfiltered.
- **A month without an exception freezes unchanged JSON.** GOLDEN-CHECK prints nothing.

## The recheck (verified in code; TASK-15061-T pins it)
1. The writer takes the pay-inputs lock exclusive for both grant (`FlexCapExceptionEndpoints.cs:156`) and revoke (`:242`).
2. Both recordings re-check while holding that lock shared: export at `PayrollExportService.cs:330`, correction at `RetroactiveCorrectionService.cs:416`.
3. `RecheckPayInputsUnderLockAsync` re-runs `DeriveEvaluationInputsAsync`, which reads the exception afresh.
4. `EnsurePayInputsUnchanged` compares each piece's frozen JSON. A grant or revoke shows up as "piece 0 differs", which refuses the recording with 409 `payroll-inputs-changed`.

No new comparison was needed; I updated the remarks that list what is compared.

## The wire
- **The change:** the timeline piece body is now a private record, `TimelinePieceBody`, so `flexCapException` is left out when null.
- **Measured** by a probe outside the repository: with no exception the body is byte-identical to the old anonymous body (3 cases). With an exception it appends `"flexCapException":true`.
- **Why it matters:** every existing month and manifest sends the same body as before, which is the "no key" form carry C-2 expects.

## The engine half
TASK-15091 built it under R-D73 (only the month-end cap test honours an exception). I edited no file under `src/RuleEngine/**`.

## Remarks
- **In my files:** the service's remarks for the reader, the derivation, the freeze, the recheck, the replay and the timeline call, plus the registration's remark.
- **Comment lines only, as R-D72 W2e-9 grants:** `PeriodCalculationResult.cs:49-51`, `PayrollExportGenerated.cs:86` and `RetroactiveCorrectionRequested.cs:107` now list all six cap states, `EXCEPTION` among them.

## Censuses
1. **`OnFlexScheme`:** 29 hit lines at base, 30 at tip. The extra line is the record's parameter.
2. **Cap states:** 12 at base, 9 at tip. My 3 remarks no longer match because `EXCEPTION` now sits in the list; the other 9 lines are unchanged.
   - Contract 6 needs no change: payroll copies the engine's state without checking it, and the record CHECK admits `EXCEPTION` (`init.sql:4944`, `:5513`).
3. **Customs-reader pattern:** 15 at base, 17 at tip. Two new remarks cite the precedent.
4. **`new PeriodCalculationService(` in tests:** 23 files. Another 7 files build the service with a target-typed `new(`, so 30 build it in all.

Every hit is classified in the report file.

## Failing tests (TASK-15061-T's; I edited none)

| Suite | Passed | Failed | Total |
|---|---|---|---|
| Unit | 2470 | 101 | 2571 |
| DemoSeed | 203 | 0 | 203 |
| Regression `Category!=Docker` | 218 | 2 | 220 |

**Cause A, the service built without the new reader (101).**
- 85 Unit and 2 Regression (`PayrollSegmentRequestWithoutConfigTests`) show the plain refusal.
- 14 Unit are pre-emptions: my refusal fires before the record-gap, configuration or customs refusal the fact expects.
- The fix is a fake answering "no exception" in the shared builders: `EmploymentWindowPcsFixture.BuildPcs`, each file's own `BuildPcs`/`BuildPcsOver`/`RecheckPcs`, and `TestFixtures`, `ReplayTestKit` and `DatedPayrollFixture` in Regression.
- 16 Docker Regression files, listed in the report file, should go red in CI for the same cause (not run here).

**Cause B, the goldens (2).** G4 (both entries) and G1's `SegmentManifestCreated` line moved; no other golden did.
- The golden factory gives members their values from one running counter in name order. The new member therefore shifts the values of the members after it, so each moved line changes in more keys than the new one.
- TASK-15061-T should expect that when it re-pins.

## Brief contradictions
1. **"Refuses before anything is read" versus the customs reader's shape.** The customs check runs after admission's reads, so the literal reading does not hold. I built the customs shape: the refusal comes before anything the derivation reads, before any engine call and before any write.
2. **"30 files wire the customs reader."** 28 do. 30 is the number of files that build the service, because the census command misses target-typed `new(`.
3. **"G1 and G4 move by the new member."** They do, but each moved line also changes other keys, because of the factory's counter (Cause B).
4. **"Every cap test" in the brief's plain-language section** is superseded by R-D73: only the month-end test honours an exception.
5. **Disk:** the brief says 3.6 GB free; I measured 4.8 GB.

## Declared deviations
1. **The wire body is a record, not the anonymous object.** This keeps the key out when null and every existing request byte-identical.
2. **The refusal sits first in the derivation, not at the entry points.** It applies even to a month with no EMPLOYED day, like the customs reader. That placement causes the 14 pre-emption reds.
3. **The reader returns only whether an exception exists, not the row.** Pay needs nothing else; who decided stays in the table and the event.
4. **The month is the calendar month of the period start**, the month the export record is keyed by.
5. **The "follow the dispatch ruling" points, as built:** the `Program.cs` registration and the three remark files under W2e-9. The engine half is TASK-15091's.

## Not built / not checked
- **Not built:** any test file, an exception on a context piece, any cache of the read, range or group exceptions.
- **Not checked:**
  - Docker facts (CI-pending);
  - the reader's SQL against a real database (no Docker; the column names come from `init.sql:1031-1057`);
  - a damaged manifest carrying `false`, which would be sent as "no exception" rather than refused.

## Found, not fixed
**Database failures inside the recheck are not named consistently.** If the customs, HR-facts or exception read fails, the failure propagates unnamed. A configuration read failure gets the named 503 (`PeriodCalculationService.cs:2425-2428`). My reader follows the existing customs pattern. Low.

## Shortcuts taken
None.

## Gate results

| Step | Result |
|---|---|
| 1. Build `-m:2`, under the lock | Exit 0. 0 errors, 145 warnings, the baseline. The only warning in a touched file is the existing CS0618 at `Payroll/Program.cs:391`. |
| 2. Unit / DemoSeed / Regression `Category!=Docker` | 2470/101, 203/0, 218/2; every red listed with its cause. No lock changed. |
| 3. GOLDEN-CHECK against `d4bd9613` | Prints nothing. |
| 4. `git diff --stat d4bd9613 HEAD -- src/RuleEngine tests frontend docs docker tools` | Prints nothing. |
| 5. Censuses | All four run; every hit classified. |

One lock wait timed out (exit 99) behind the Orchestrator's frontend vitest gate. I waited and re-ran it, and never touched the lock.

Files are in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\`:
- TASK-15061-report.md

The probe and its output are in `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\probe15061\`:
- probe.cs
- probe.out
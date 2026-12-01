# TASK-15001-T report (test-qa, verbatim; branch `s150-15001-t`, tip `ab1db6d6`, one commit on `c0e38e31`; worked in TASK-15001's worktree `.claude/worktrees/agent-a5837fbe9ce3e7e9f`)

**Branch:** `s150-15001-t`, tip `ab1db6d6`, one commit on `c0e38e31`. The commit message ends with the required Co-Authored-By line.

**First action**
- I was dispatched into the main checkout, on master `289ec6ff` (same as local master), with no worktree of my own.
- Rather than add a worktree on a near-full disk (7 GB free), I used TASK-15001's existing worktree, `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5837fbe9ce3e7e9f`. I ran `git checkout -b s150-15001-t c0e38e31` there. `git log --oneline -3` shows `c0e38e31`, `289ec6ff`, `d454fafe`.

**G1 diff**
- I deleted `G1-events.golden`, rebuilt, and ran the serialize fact. It wrote 226 entries to `golden-capture/`, and I copied that file unedited into place.
- Six of 226 lines changed, all on events P-5's W0 cell names:
  - **`EntitlementBalanceRevalued` and `EntitlementBalanceRevalued#nulls`.** Added `triggerKind`, `withheldUsedDelta` and `pendingUsedDeltaAfter` on the full line. The `#nulls` line adds `triggerKind` and `withheldUsedDelta` only, since `GoldenInstanceFactory` leaves every second nullable member null. This is P-5's 15001-T cell (R2).
  - **`PayrollExportGenerated` and `PayrollExportGenerated#nulls`.** Added `clippedAbsences` (NR-1, R12).
  - **`RetroactiveCorrectionRequested` and `RetroactiveCorrectionRequested#nulls`.** Added `clippedAbsences` (NR-1, R12).
- **The six lines also changed in values outside the new members.** `GoldenInstanceFactory` fills members from a per-instance counter and alternates which nullable members it leaves null.
  - Adding one member shifts every generated value after it: ids, dates, numbers.
  - On the `#nulls` lines it also flips which existing optional members are present.
  - Examples on the `#nulls` lines: `PayrollExportGenerated#nulls` gains `periodId`, `manifestId` and `correlationId` and loses `openingFlexBalance`, `closingFlexBalance` and `flexProvenance`. `RetroactiveCorrectionRequested#nulls` loses `idempotencyToken`, `position`, `nextPeriodToRecalculateStart`, `closingFlexBalanceAfter` and `correlationId`, and gains `previousOkVersion` and others.
  - This is the factory's layout, not a change in any event's stored shape.
  - Judged by the changed keys (lines), it satisfies P-5. If you read "only the new members" as byte-level, it does not, and the only fix is a factory change that pins positions. I did not make that change.
  - The factory needed no edit: it set every new member by itself, so `GoldenInstanceFactory.cs` is untouched.
- No other line moved. G2–G5, PayPin, the DemoSeed goldens and `99-demo-seed.sql` have an empty diff.
- Line count is 226 before and after.

**The stored-event fact**
- File: `tests/StatsTid.Tests.Unit/Serialization/S150EntitlementBalanceRevaluedStoredReadTests.cs`. It has three facts and is kind N.
  - A hand-written literal with no `triggerKind`, `withheldUsedDelta` or `pendingUsedDeltaAfter`, written in the pre-S150 shape rather than produced by the serializer. It reads `TriggerKind == "PROFILE_CHANGE"` and both settled-year members null, with the pre-existing members read as written.
  - A stored `SKEMA_SAVE` with `-1.5` and `2.0` reads as written, so a default cannot swallow a real value.
  - A JSON `"triggerKind":null` also reads `PROFILE_CHANGE`. This pins TASK-15001's declared behaviour, which the spec does not contradict.
- **Mutation (extra proof, outside the M-list).**
  - Change: in `EntitlementBalanceRevalued.cs` I replaced the `PROFILE_CHANGE` default (field initialiser and the null mapping) with `""`.
  - Result: the stored-without-members fact and the null fact went red. The assertion was `Expected: "PROFILE_CHANGE"  Actual: ""`. The as-written fact stayed green, as designed.
  - Method deviation: I mutated in my own worktree and reverted with `git checkout -- src`, not in a detached worktree, because of the disk limit. `git diff --stat c0e38e31 HEAD -- src` prints nothing.

**Measured**
- Build: 0 errors, 143 warnings against the baseline of 146. This was an incremental build, so I take the lower count as a partial rebuild, not an improvement.
- Unit: 1902 passed, 0 failed. That is 1897 + 2 (the re-captured G1 facts) + 3 (new).
- DemoSeed: 180 passed.
- Regression with `Category!=Docker`: 185 passed.

**Brief contradictions:** none. I did not re-verify the line numbers the brief cites; my own findings are the two items under Declared deviations.

**Declared deviations**
- I worked in TASK-15001's worktree, not a detached one, for the mutation.
- I added one fact beyond the single required one: the set-value fact, plus the JSON-null fact.

**Not built / not checked**
- The `init.sql` and `99-demo-seed.sql` apply to a throwaway PostgreSQL 16 cluster is not in my brief's gate. I did not run it, so the schema change is still unverified locally and is yours at the W0 gate.
- Docker-gated facts were not run.
- The pending column's round trip is TASK-15003-T's, as the brief says.

**Found, not fixed:** nothing. The factory shift above is behaviour, not a defect.

**Shortcuts taken:** none.

**Gate results**
1. Build: 0 errors, 143 warnings.
2. Unit 1902, DemoSeed 180, Regression `Category!=Docker` 185: all green, G1 included.
3. GOLDEN-CHECK against `289ec6ff` lists only `G1-events.golden`, 6 insertions and 6 deletions.
4. `git diff --stat c0e38e31 HEAD -- src` prints nothing.

Files are under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a5837fbe9ce3e7e9f\tests\StatsTid.Tests.Unit\Serialization\`: `Goldens\G1-events.golden` and `S150EntitlementBalanceRevaluedStoredReadTests.cs`.

---
*Orchestrator's addition (2026-12-01): the throwaway-PostgreSQL check was run by the Orchestrator at `ab1db6d6`'s tree — `init.sql` and `99-demo-seed.sql` both applied with exit 0 to a PostgreSQL 16 `initdb` cluster on port 55432; `entitlement_balances.pending_used_delta` is `numeric`, default `0`, `NOT NULL`. The cluster was then stopped and deleted.*

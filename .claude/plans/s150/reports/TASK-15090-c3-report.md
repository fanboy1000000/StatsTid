*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 3).*

TASK-15090-REPORT (Step 5a cycle 3)

All seven R-5a-116 items are done and nothing departs from the ruling. The commit is `f2e8fa8e` on top of `5e15b87b`, in the same worktree and the same two files. I did not merge or push.

**Gate** (in `frontend\`, foreground, one at a time):
- `npx tsc --noEmit`: 0
- `npm run lint`: 0
- `npm run typecheck:e2e`: 0
- `npm run build`: 0
- `npx vitest run`: 1520 passed (1520) in 123 files. The hrFacts file went from 100 to 107 tests.
- No `dotnet` command was run.

**What changed**, all in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af0e84d9a34de0f71\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`:
1. **Run number for `saving` (Codex WARNING 2).** Each save, replace or void takes a number from `saveRun`, and a change of person bumps it. Every stale return, on the success and failure paths, and the end of the run, clears `saving` only while the run is still the latest. A late answer for A therefore cannot unlock B's Save, and (a-gen) stays green. Fact (r43) is Codex's case: A's 412 re-read returns after the switch, B's Save stays busy until B's own answer.
2. **The full reload treats the planned row's 403 as no-access (Codex WARNING 1).** `reload` now sets `noAccess` and clears the status line when the planned read answers 403, and returns `'forbidden'`. Fact (r40): today's read OK and the planned read 403 gives the no-access line. The form is not rendered at all, so nothing can be enabled. That is stricter than "disabled", and it is how today's own 403 already behaves.
3. **A stored save is not called a reset (Fable WARNING 1).**
   - A ref `storedText` holds the saved text when a write answered OK. It is cleared by the next successful reload or a change of person.
   - On a successful `reload('reset')` the existing saved text, "Oplysningerne om overarbejde og flex er gemt." (or the void or replace text), is shown instead of the reset line, and the stored entries are left out of `hadEntries`.
   - No new string.
   - Fact (r44): save OK, re-read 500, retry OK shows the saved text and no reset line.
4. **`&& hadEntries` is pinned (Fable WARNING 2).** Fact (r45): the first read answers 500, the retry succeeds, and there is no reset line. Deleting `&& hadEntries` turns it red (L-28).
5. **No line about the form beside the no-access line (Fable NOTE 1).** A 403 from the date read, the planned-only read or the reload's planned read clears the status message. Facts (r41), the must-choose line, and (r42), the changed text, cover it after a planned-only 403.
6. **`hideReadFailed` reads the latest render (Fable NOTE 2).** It uses a `live` ref (load state and date status) instead of the render at the press. A gated mock can reach this. Fact (r39): a date failure lands while the planned read runs, the changed-row reload starts, the text is hidden and returns on failure.
7. **Test comments relabelled (Fable NOTE 3).** r13 and r14 no longer name `dateForbidden`. The retired L-4 and L-5 headers at r25 and r26 are now L-21 and L-20. Every mutation below is named at its fact.

**Mutations** (`VITEST_FS_MODULE_CACHE=false`, file restored after each by script; source diff clean afterwards):

| Mutation | Facts that fail |
|---|---|
| L-24 end-of-run clear is unconditional | r43 |
| L-25 stale returns clear `saving` unconditionally | a-gen |
| L-26 the reload's planned 403 is a failed planned read | r40 |
| L-27 no stored-text record | r44 |
| L-28 `&& hadEntries` deleted | r45 |
| L-29 planned-only 403 leaves the status line | r41, r42 |
| L-30 `hideReadFailed` back to the render at the press | r39 |
| L-31 a retry start leaves the reset line | r29 |
| L-32 stored text not shown on retry | r44 |

**Test mock.** I added a `forbidAsOf` variable to the test's fake server, so a read as of one date answers 403. This is test infrastructure only.

**Rests only on jsdom.** The focus and live-region behaviour as before, and the race timings simulated with gated mock fetches. The once-only screen-reader announcement is still unverified in a real reader (Codex NOTE).

**Found, not fixed.**
- `docs/sprints/SPRINT-150.md:3499` still says "the stale return also clears `saving`" (Fable's record-drift note). It is under `docs/`, so I left it. The log should record that this half was withdrawn and why, and that the run-number design replaced it.
- The scratchpad directory is shared. Cycles 1 to 2 wrote my helper scripts there as `edit1.mjs` to `edit9.mjs`, and this cycle I found `edit10.mjs`, `edit11.mjs` and similar names that may be the Orchestrator's. My earlier `Write` of `edit10.mjs` may have overwritten one of them. I put this cycle's scripts in `scratchpad\ux15090\` and did not write `edit11` or later.

**Not built / not checked.**
- No action on Fable NOTE 4 (a 403 as a dead end), as ruled.
- No browser check.

The short report file is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15090-report.md`; this message is the full report.

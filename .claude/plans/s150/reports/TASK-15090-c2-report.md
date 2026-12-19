*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 2).*

TASK-15090-REPORT (Step 5a cycle 2)

All seven R-5a-115 items are addressed except one half of item 1, which I deliberately did not build (see below). The commit is `5e15b87b`, on top of `4182e2d7`, in the same worktree and the same two files. I did not merge or push.

**Gate** (in `frontend\`, foreground, one at a time):
- `npx tsc --noEmit`: 0
- `npm run lint`: 0
- `npm run typecheck:e2e`: 0
- `npm run build`: 0
- `npx vitest run`: 1513 passed (1513) in 123 files. The hrFacts file went from 94 to 100 tests.
- No `dotnet` command was run.

**What changed**, all in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af0e84d9a34de0f71\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`:
1. **Save during a retry (Fable WARNING 1).**
   - Save is now disabled while any retry runs (`canSave` includes `retrying == null`).
   - A retry cannot start while a save runs, and a save cannot start while a retry runs. So the planned retry's reload can no longer bump the generation under a save in flight.
   - **Not built: the stale-return `setSaving(false)`.** I built it, then removed it. The existing fact (a-gen), "a stale re-read of person A cannot unlock the Save of person B", failed with it, because a late answer from person A would unlock person B's Save mid-save. The block above closes the reported lock without that clear. The ruling asked for both, so this is a departure from it.
   - **Fact (r35):** Save is disabled while the read is gated, a click sends no PUT, and after release the form is enabled with no "Gemmer...".
2. **A retry no longer wipes a line that is still true (Fable WARNING 2).**
   - The start of a retry (`guarded`) clears only the reset line (`FORM_RESET`).
   - Every message is cleared only on the full-reload branch of the planned retry and in the status retry's full reload.
   - **Fact (r26):** the must-choose line shows before and after a planned-only retry, and Save stays disabled.
   - **Fact (r38):** a line about the old form is cleared where the form is replaced and the re-read fails.
3. **One model for a 403 (Codex WARNING 1, Fable NOTE 3).**
   - I read the GET endpoint: `scopeValidator.ValidateEmployeeAccessAsync` runs before the date is used, and its 403 does not depend on `asOf` (`EmployeeHrFactsEndpoints.cs`, from about line 71).
   - A 403 on any of the three reads, today, the date or the planned row, now sets `loadState = 'noAccess'`. That means the no-access line, the whole form disabled, and no retry. Only a successful full reload leaves it. A date read or a planned-only read cannot.
   - `dateForbidden` is removed. It had no remaining purpose.
   - **Facts:**
     - (r14) is Codex's overlap case: the planned read answers 403, then the date read succeeds, and the line stays with nothing enabled.
     - (r33) is a planned-only 403: Save and the fields are disabled, there is no retry, and focus goes to the heading.
     - (r11), (r13) and (r19) were rewritten to the new model.
4. **Planned failure announced each time (Codex WARNING 2, Fable NOTE 4).**
   - The panel's failure text now sits in its own `role="status"` span.
   - It is emptied while the planned retry runs and returns on the failure. With today's read failed the status line says it, so it is announced once.
   - **Fact (r36).**
5. **Status retry with today's read down (Fable NOTE 1).** It now runs `reload('reset')` and says the form was reset. **Fact (r34);** (r31) also asserts it for the planned retry.
6. **The date-failure branch of `hideReadFailed` (Fable NOTE 2).** It is reachable: a changed-row reload while a date read had failed. **Fact (r37)** pins it, and the mutation that turns the `else if` into a bare `return` fails it.
7. **The changed-row reload says why (Fable NOTE 5).**
   - `reload('changed')` shows the existing `CHANGED` text, "Oplysningerne er ændret i mellemtiden…", with no new string. It is shown whether or not HR had entries.
   - **Facts (r23), (r25).** (r25) checks that an edit made during the reload's read is replaced with that text, not silently.

**Danish strings.** None added or changed.

**Mutations** (`VITEST_FS_MODULE_CACHE=false`, file restored after each by script). New ones are L-14 to L-23; I also re-ran the still-valid L-1 to L-12 from cycle 1.

| Mutation | Facts that fail |
|---|---|
| L-14 a date read that succeeds sets the section ready | r14 |
| L-15 Save not blocked during a retry | r35 |
| L-16 planned failure text not taken out while the retry runs | r36 |
| L-17 status retry does not announce the reset | r34 |
| L-18 planned-only 403 sets no section state | r14, r29, r33 |
| L-19 date-failure branch of `hideReadFailed` removed | r37 |
| L-20 retry start clears every message | r26 |
| L-21 changed-row reload says "reset" instead of "changed" | r23, r25, r35 |
| L-22 full-reload branch keeps the earlier line | r38 (it survived until I added r38) |
| L-23 a date-read 403 sets no section state | r11, r13, r16, r19 |
| Re-run L-1 always full reload | r12, r14, r21 to r26, r30, r32, r35 |
| Re-run L-2 no id/version check | r23, r25, r35, r37 |
| Re-run L-3 planned-only also resets the form | r21, r22, r24 |
| Re-run L-6, L-7 | r27, r28 |
| Re-run L-8 date alone not counted as entries | r27, r28, r29, r31, r34 |
| Re-run L-10, L-12 | r30; r14, r32 |
| Re-run L-11 planned-only when today failed | i4, s12b, r15, r20, r27 to r29, r31 |

**Mutations retired.** cycle 1's L-4 (reset judged at the press) and L-5 (message regardless of entries) no longer have a fact, because the premise is gone.
- **L-4:** on the only path that announces a reset, today's read is down. The form is disabled then, so no edit can land during the read. Judging after the read is still what the code does, but no fact can tell it from judging at the press.
- **L-5:** the today-down helper always holds a changed date, so a no-entries case cannot be built. The changed-row path now announces unconditionally.

**Rests only on jsdom.** Focus moves, the live-region emptying and return, the `aria-disabled` busy state, and the race timing (simulated with gated mock fetches).

**Brief contradictions.** Item 1's second half (the stale-return `setSaving(false)`) breaks fact (a-gen), as above. I kept (a-gen) and relied on the Save block.

**Found, not fixed.**
- The save path's own `reload` still returns without clearing `saving` when it is superseded. That cannot happen now that Save and retries exclude each other, and an employee change resets `saving`.
- When today's read fails, `plannedFailed` and `planned` from an earlier load stay. That is the state the today-down facts rely on.

**Not built / not checked.** No browser check. After a 403 no recovery action exists except re-opening the drawer. That was already true for today's 403, and the ruling said only a full reload clears it.

The short report file is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15090-report.md`; this message is the full report.

*Saved by the Orchestrator on 2026-12-02 from the agent's report file (`scratchpad/reports/TASK-15090-report.md`).*

TASK-15090-REPORT

**In plain terms.** The planned panel's "Prøv igen" no longer wipes HR's work. While today's facts are on screen, it re-reads only the scheduled change and leaves the form (values, date, edit flags, replace mode, must-choose state) alone. A full re-read that resets the form now happens only in two cases, and then it says so by looking at what HR holds after the read, not at the button press. Every retry (status or planned) clears the previous retry's message when it starts.

**Start.** My worktree began on 5b557e1e, which lacks TASK-15015's merge. I fast-forwarded the (clean) branch to master's 6139ecd3 and built on that. Commit: `4182e2d7` (branch worktree-agent-af0e84d9a34de0f71), two files only. Not merged or pushed. I linked `frontend/node_modules` to the main checkout's (a junction, untracked).

**Design, and is a full reload still needed?**
- The planned panel (and so its retry) exists only when today's read succeeded: `current` holds the open row's id, version and start. The planned read needs only those, so no full reload is forced. The existing "same row and version" check now compares against `current`.
- Full reload remains in two cases:
  1. Today's read failed (`loadState !== 'ready'`). Confirmed by the code: the form is `inputsOff`, so HR can make no new entries; the old values it still shows are disabled. A full reload is the only way to recover.
  2. The planned read names another row id or version than today's read did. Today's facts on screen are then out of date, and the only way to a consistent screen is to read both again. I did not keep the stale `current` and mark the panel failed, because the retry would then never succeed.
- Neither case needed a stop: no id or version is available only from a fresh today read when today's read stands. See Brief contradictions for the wording of fact 4.

**Fixes** (`C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af0e84d9a34de0f71\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`)
- `readPlannedOnly` (533): reads only the planned row; applies it when id and version match `current`; a 403 shows the no-access line (via `dateForbidden`) and no retry; other failures leave the panel failed.
- `retryPlanned` (553): planned-only when `loadState === 'ready'`; otherwise, or on a changed row/version, `hideReadFailed()` then `reload(true)`. Focus rules unchanged (heading on success or 403).
- `reload(announceReset)` (229, 285): `hadEntries` is computed inside the reload, after the read, from the live `edited` flags and `held.current.date` (`date` added to `held`, 199-209). `FORM_RESET` is shown only when `announceReset` and entries existed. `FORM_RESET` and its clear-on-regime/flex-pick stay, because the path remains reachable.
- `guarded` (504): `setMessage(null)` at the start of every retry, so an earlier message never sits beside a later failure or 403.
- `loadGeneration` (209): bumped by `reload` and an employee change only, so the planned-only answer is dropped for those but a date change does not drop it.
- Comment above `FORM_RESET` (58) rewritten to say when it is reached.

**Danish strings.** None added or changed (`FORM_RESET` text unchanged).

**Facts** (`C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af0e84d9a34de0f71\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`). Run with `VITEST_FS_MODULE_CACHE=false`, file restored after each mutation (scripted, `git diff` clean after).

| Mutation | Facts that fail |
|---|---|
| L-1 planned retry always runs the full reload | r12, r21, r22, r23, r24, r30, r32 |
| L-2 planned-only answer applied without comparing id/version | r23, r25, r27, r28, r29 |
| L-3 planned-only success also resets regime and flex | r21, r22, r24 |
| L-4 reset judged at the start of the reload, not after the read | r25 (after I rewrote it to edit while today's read is held; first version of r25 survived L-4) |
| L-5 reset message after every announced reload | r23, r26 |
| L-6 regime pick does not clear the reset message | r27 |
| L-7 flex change does not clear it | r28 |
| L-8 a changed date alone is not "entries" | r28 |
| L-9 starting a retry does not clear the message | r29 |
| L-10 a failed planned-only read falls to the full reload | r30 |
| L-11 planned-only even when today's read failed | s12b, r15, r20, r31 |
| L-12 planned-only answer tied to the date generation | r32 |
| L-13 planned 403 does not show the no-access line | r19, r29 |

New facts: r22 (keeps EXEMPT, flex Nej, chosen date; shows planned values; no today re-read; no message), r23 (changed version falls back to full reload, no entries, no message), r24 (edit during the planned retry's read survives), r25 (edit during the full reload's read is announced), r26, r27, r28 (replace the old r24/r25 pins), r29 (stale message cleared at the next retry's start; no message beside a later 403), r30 (a repeat failure keeps entries, no full reload), r31 (today down: the planned retry is the full reload), r32 (a date change does not drop the planned answer). Rewritten because their premise (planned retry reads today) is gone: s12b, r12 (now gated on the planned date), r15, r20, r21 (new helper `todayDownBesidePlannedFailure`: a 412 save whose re-read finds today down). Old r23 and r24/r25 premises replaced. L-3 and L-1 were not both unique to one fact; some facts overlap by design.

**Gate** (in `frontend\`, foreground)
- `npx tsc --noEmit`: 0
- `npm run lint`: 0
- `npm run typecheck:e2e`: 0
- `npm run build`: 0
- `npx vitest run`: 1507 passed (1507), 123 files (baseline 1500; the hrFacts file went 87 to 94). No `dotnet` command run.

**Rests only on jsdom.** The focus rules (heading from the button, body or drawer frame), `aria-disabled` busy behaviour, the live-region announcement of the repeated failure and the reset message, and the planned 403 line were checked in jsdom only, as in TASK-15015. The race (edit during a read) is simulated by gating the mocked fetch.

**Brief contradictions**
- Contract 4, "the full-reload path, if it remains, is only reached with today's read failed": it is also reached when the planned read names another row id or version than today's read did (a concurrent change). I could not make that case keep HR's entries without leaving a retry that can never succeed, so it resets and says so (judged after the read), as contract 2 allows. The facts pin both entry conditions (r31 for today failed; r23, r25, r27-r29 for the changed row).
- Brief says planned retry 403 "shows the no-access line and no retry": for a planned-only read I reuse `dateForbidden` (the status line text and no retry); `dateForbidden` clears on the next date read, reload or replace start, like the other 403 on a date read.

**Found, not fixed**
- `HrFactsSection.tsx` `reload` when today's read fails leaves `plannedFailed` and `planned` from an earlier load, so the planned panel's retry can show beside a "today failed" status line; this is what makes case 1 reachable. It is harmless today, but it is why the planned retry cannot assume today's read stands.
- The planned panel's own failure text sits outside the live region, so a repeated planned-only failure is not announced (the status line is untouched by it). Pre-existing, and not asked.
- Line endings: the working tree is CRLF with `core.autocrlf=true`; my scripted edits preserved CRLF.

**Not built / not checked**
- No change to the status retry beyond the shared message clear.
- No real-browser check.

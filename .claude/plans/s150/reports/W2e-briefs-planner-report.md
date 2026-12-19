*Saved verbatim by the Orchestrator on 2026-12-13, from the `planner` agent's final message (W2e briefs, drafted at master `d6187692`).*

I wrote five templates and an assembler, then ran the assembler from the repo root (exit 0). The five W2e briefs are now in `.claude/plans/s150/`. All 51 earlier briefs, including those with appended rulings, match the hashes I took before writing anything. I edited nothing under `docs/`, the plan or any existing brief, and I built and tested nothing.

**`REPORT.md` was not saved.** My standing instructions forbid writing report files, as they did for the W2c and W2d planners. This message is the report. Note that the sprint log's dispatch note expects that file.

**Master moved during my run**, from `d6187692` to `cbf09d17`. That commit is records only: it rewrote the sprint log's handoff block and appended a dispatch note at the end. No quoted passage moved and no code changed. I cite `d6187692`'s lines.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15060 | 316 | 688 |
| TASK-15060-T | 227 | 548 |
| TASK-15061 | 222 | 479 |
| TASK-15061-T | 210 | 475 |
| TASK-15062 | 173 | 341 |

- **Anchors:** both ends of every quoted range are checked: 72 in the plan, 9 in r3.1 and 12 in `docs/AGENTS.md`. A range nobody anchored is refused, a blank anchor line is refused, and output is all-or-nothing.
- **Live quotes, found by their text:** 16 come from the sprint log. Each first line must occur exactly once, and each last line is checked. Another 7 come from other live files: QUAL-291, HRP-029, three ADR-043 passages, the carry file, and `init.sql`'s record comment.
- **The folder guard:** pointed at the W2d template folder, the assembler refused and wrote nothing.
- **Kept:** the "Co-Authored-By" guard, and the `{{CONVENTIONS.md verbatim}}` and `{{KB verbatim: …}}` placeholders for you.

## 2. Brief contradictions (claim · what the code shows · file:line at `d6187692`)

1. **Plan line numbers that moved.** Final + 2 added four rows to the shared-file table, so everything after it shifted.
   - R-D53 Ruling 1's amended rows `:758` and `:761` are now `:762` and `:765`. Line `:758` is now the W2e heading.
   - The standing blocks `:484-620` are now `:486-624`: Block A `:488-553`, B `:555-557`, C `:559-608`, D `:610-613`, G `:615-624`.
   - The obligations section, which W2d's briefs cite as `:805-826`, is now `:809-830`.
   - The log's CI-M2 note (`SPRINT-150.md:1656`) cites "the plan's `:413`"; that line is now `:417`.
2. **Code lines that moved.**
   - "the recheck's piece comparison, `PeriodCalculationService.cs:1944`" (`PLAN:764`, REF:205): the comparison is now `EnsurePayInputsUnchanged` at `:2403-2420`, with the piece step at `:2412`.
   - The record CHECK "at `init.sql:4889-4893` and `:5410-5417`" (REF:187; Block A at `PLAN:548-549`): it is now at `:4892-4921` and `:5458-5490`, with the state lists at `:4901` and `:5470`.
3. **A gap: nobody owns the engine half of "EXCEPTION on every cap test".**
   - The ledger gives this outcome to TASK-15061, whose files are payroll's and `PlanInputs.cs`.
   - But the cap test belongs to the Rule Engine. It knows five states (`FlexBalanceRule.cs:70-74`, `:247-257`) and says the exception "is not built" (`:68-69`).
   - The engine's piece contract has no member for it (`EvaluateTimelineRequest.cs:64-86`).
   - The plan gives `FlexBalanceRule.cs` to "15031 only" (`:195`).
   - Payroll cannot patch the result afterwards: the closing balance and the split between cap and exit are engine arithmetic. → Ruling 1.
4. **Two plan rows disagree on where the REGEN runs.** The wave row puts it after TASK-15061 (`:216`); TASK-15062's row says "on 15060's branch" (`:766`). → Ruling 2.
5. **TASK-15060 needs files its row does not name:**
   - `EventSerializer.cs` (the precedent is `:236`);
   - the Backend `Program.cs` (`:155`, `:451-452`) and `ApiEndpoints.cs` (`:37`);
   - the remarks in `BackdateWorklistRowCreated.cs` (`:51-90`);
   - the carry's `BalanceResponses.cs:89-93`, `:117-119` and `FlexLedgerReadRepository.cs:29-35`. → Ruling 3.
6. **TASK-15061's reader must be registered in Payroll `Program.cs`** (`:150-157`), but that file's row lists no W2e task (`:191`). → Ruling 9.
7. **A fixture cost the plan does not mention.**
   - A reader that refuses loudly when missing follows the house rule (`PeriodCalculationService.cs:586-597`), but it breaks every test fixture that calculates without it.
   - 23 test files construct the calculation service.
   - I drafted the repair into TASK-15061-T.
8. **R-D53 Ruling 1's split leaves a red window.** The CHECK changes in TASK-15060, but the fact pinning `EXCEPTION` as refused (`PayrollExportRecordCheckTests.cs:394-404`) and the test harness's copy of the table (`PayrollExportRecordsTestSchema.cs:56`) are TASK-15061-T's. Both Docker facts stay red from one merge to the next. → Ruling 7.
9. **An `EXCEPTION` month has no screen owner.** The explanatory lines come from `flexOutcomeLines` (`BalanceSummary.tsx:57-103`), which the team overview shares. Without a new line, an exception month shows a balance above the cap with no reason given. → Ruling 10.
10. **Smaller points:**
    - TASK-15061 and TASK-15062 have no contract-notes row (`:861` covers 15060 only), so I drafted their never-extras from the ledger.
    - AC-2.20 names one test class, `FlexCapExceptionTests`, for two passes. I drafted it as created by TASK-15060-T and extended by TASK-15061-T.
    - r3.1 says payroll "newly reads two Backend tables" (REF:339); with W2e it reads three.
    - W3's TASK-15073 deletes `WeeklyTimelineCore.cs` (`:192`), so W3's briefs must carry the new member forward.

## 3. What I verified at master

- **The lock census is 21 exclusive and 3 shared**, both in the code and in the census test's assertions (`PayInputsLockCensusTests.cs:1297-1298`). After TASK-15060's two write routes it should read 23 and 3.
- **The payroll record copies the cap state without filtering it** (`PayrollExportRecordRepository.cs:280`). So `EXCEPTION` flows through once the CHECK admits it.
- **The recheck compares each piece's full frozen form** (`:2403-2420`), on pieces derived by the same code the calculation uses (`:2361`). A new member on the piece is therefore covered with no new comparison.
- **The engine settles flex only on the month's own days** (`WeeklyTimelineCore.cs:355`, `:393`), so the earlier "context" pieces need no exception value.
- **The worklist refuses an unknown trigger kind** (`:2599`), so the new kind must be registered. The open-ended month selection it needs already exists (`:1447-1458`).
- **The approve route's authority pattern is the right sibling.** It has two arms (`ApprovalEndpoints.cs:457-468`), the self guard (`:392`), and a re-check under the reporting-tree and unit locks (`:497-567`).
  - The user edit is the only path that takes both the pay-inputs lock and those locks. It takes them in the order pay inputs, tree, unit (`AdminEndpoints.cs:1877`, `:1898`, `:1910`), the same order Ruling 6's lean uses.
- **Dates and hand-worked figures.**
  - 1 June 2026 is a Monday, 9 and 30 June are Tuesdays, 1 July is a Wednesday, and 1 March is a Sunday.
  - July 2026 has 23 weekdays and no holiday, so its norm is 23 × 7.40 = 170.20 h.
  - The forfeiture month with an exception closes at 40.00 (30 + 10).
  - The month with two cap tests closes at 40.00, with 50.00 forfeited at the exit and 0 removed.
  - A cap test followed by an exit closes at 0, with 50.00 forfeited.
  - July after June's exception opens at 40.00, forfeits 3.00 and closes at 37.00.
- **No W2e brief touches the HR-facts routes or QUAL-292.** TASK-15060 does touch departed people: it inherits the approve route's existing rule unchanged (the manager may act until day 5 after leaving, HR from day 6).

## Needs a ruling (each drafted as its lean)

1. **Who builds the engine half?** *Lean:* grant TASK-15061 four engine files, each limited to named lines. That keeps one owner for the whole path and follows the sprint's precedent of file grants. The alternative is the reserved spare task id TASK-15090 (`rule-engine`), merged first. That keeps the engine with its specialist, which `docs/AGENTS.md` favours, at the cost of one more task.
2. **Where the REGEN runs.** *Lean:* on TASK-15060's branch. TASK-15062 then builds on it and merges together with the TASK-15060 stack (rule 3), and TASK-15061 follows. The alternative is the wave row's order, which leaves the published contract behind the code for one stack's review cycle.
3. **TASK-15060's extra files (contradiction 5).** *Lean:* grant each, limited to the lines named.
4. **A separate audit table for exceptions.** *Lean:* none. Every sibling writer keeps one, but the ledger grants one table. The kept rows, the event and the audit row already reconstruct every state.
5. **A CHECK clause saying an exception removes nothing.** *Lean:* add it in both places. It goes beyond Ruling 1, which only adds the sixth state, but it matches the CHECK's purpose of refusing outcomes the engine never produces.
6. **How the decider's authority holds until the commit** (for the security consult). *Lean:* (b), the approve route's locks and in-lock re-check. Option (a), the HR-facts writer's shape, never re-checks a manager's authority under a lock and joins the R-5a-94 deadlock class.
7. **R-D53 Ruling 1's window (contradiction 8).** Drafted as ruled. *Lean:* move the fact's reversal and the harness copy into TASK-15060-T, the pass on the branch that changes the CHECK. Otherwise, record the window the way R-D53 Ruling 3 did.
8. **The cap state when the balance is within the cap, or no cap is set, in an exception month.** *Lean:* `EXCEPTION` at every cap test, the literal reading of REF:205 and the ledger. The alternative keeps `WITHIN_CAP` and `NO_CAP_CONFIGURED` there and uses `EXCEPTION` only where hours would have been removed.
9. **TASK-15061's extra files:** the Payroll `Program.cs` registration, and comment-only edits to four SharedKernel files whose remarks list the five states. *Lean:* grant both, by R-D44's precedent.
10. **TASK-15062's screen, and the explanatory line in `BalanceSummary.tsx`.** *Lean:* put the action in the team overview's expanded row (`TeamOversigt.tsx:174`), and grant the `EXCEPTION` line in the shared function.

**Drafted as proposals, not questions:**
- an exception covers one person and one month;
- the worklist reach is open-ended from that month;
- the piece carries the exception as true or omitted, so months without one keep today's bytes exactly;
- earlier "context" pieces carry none;
- the authority is the approve route's;
- the evaluation marker stays `monthly-norm-v1`;
- one event type records both grant and revoke;
- the read admits exactly whom the writes admit.

## Departures from the W2d shape

1. **Macros:** I dropped W2d's `@@R2@@` and `@@ADJC1@@`, because no W2e brief cites r2 or the gitignored adjudication. One helper script now freezes the anchors and passage specs, replacing W2d's three, and it refuses a template key that has no spec.
2. **The carry file** is pasted as its C-1 bullets (lines 7-14), with its title in the label. Its own headings would have broken the brief's heading levels.
3. **ADR-043's three passages** are pasted into TASK-15060, -T and 15062, because ADR-043 is not in their KB column.
4. **Block C** goes only into TASK-15060 and its pass. The other three briefs carry the one-line "your edits change no lock".
5. **Each brief has the disk note.** Each test-pass brief also has the local PostgreSQL 16 note, with Docker facts marked CI-pending.
6. **Rulings 1, 2 and 6 are drafted as "follow the dispatch ruling" with the lean built in,** so each brief can be dispatched whichever way you rule.

Files are in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\w2ebriefs\`:
- assemble.js
- tpl\TASK-15060.md (and the four other templates beside it)
- build-assembler.js, the helper that froze the anchors and passage specs
- before.sha256, the hashes of the 51 earlier briefs

The assembled briefs are in `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\`:
- TASK-15060.md and TASK-15060-T.md
- TASK-15061.md and TASK-15061-T.md
- TASK-15062.md
# S152 Step 0b cycle 2 (plan draft 2): rulings by the Orchestrator (2026-12-22)

Codex on inlined source: BLOCKED (1 / 4 / 1), `.claude/reviews/S152-plan-c2-codex-inlined.md`.
Fable: APPROVED-WITH-WARNINGS (0 / 4 / 7), `.claude/reviews/S152-plan-c2-reviewer.md`. All accepted.

1. **Codex BLOCKER, Fable N1: C1's common refusal table goes.** Checked in the code: approve, reject, the employee's
   reopen and the leader's reopen each have their own order today, and an employee may take back their own sent month.
   The contract becomes: **every existing check keeps its place, its status and its body.** Two are added: 428 before
   anything is looked up, and 412 last, after every existing refusal, the payroll-export lock included. Give one short table per
   action listing today's order from the code, for test authors. Add combined cases: the employee's own reopen of a
   sent month works; own approved month with a stale version 403; no authority with a stale version 403; wrong status
   with a stale version gives that arm's own answer.
2. **Fable N2:** on approve, the unreadable-clock-time 422 comes after every existing check and before 412.
3. **Fable N5:** the loser's second look uses the locking read on all three actions.
4. **Fable W2:** `position` joins each entry of `unmappedLines` and its uniqueness; empty when none. The fill screen
   pre-fills time type, agreement, OK version, position and the two days.
5. **Codex on `wageTypeCodes`:** a list holding two entries for the same segment and time type, or an entry with an empty
   member, is a damaged proof and refused like a missing list (`replay-manifest-without-frozen-inputs`, before any
   engine call), from the projection and from the event alike. An entry no line needs is ignored.
6. **Codex on retries: a different proof.** The re-read rule is one small shared helper used by the three re-read
   endpoints. The three-try limit and "no hours in the answer" are proved by a Unit test of that helper (GATE), with
   scripted status answers. The database tests prove one collision per endpoint. Drop the three-blocker schedule.
7. **Fable W3, Codex on schedules:** the Skema schedules are written for the read order after the fix, and say what they
   show on today's order. The neighbour case pauses on the neighbour's own hours read and gets the mutation "leave the
   neighbours out of the second status read". Every schedule names the request, the query it is stopped at and the
   lock it waits on. For competing writers: one waits on the table, the other on the shared lock (Fable N4).
8. **Fable W4, Codex on mutations:** AC-9 asserts independently worked-out figures. The fill lock's mutation gets a
   deterministic pair of writers and the failure it really causes. Inserted and reopened events, and the 403 and 409
   halves of the refusal order, get a mutation each.
9. **Fable W1: CI-1 and CI-M carry Regression tests only.** RED Unit, DemoSeed and vitest tests are seen red locally and kept
   out of the throwaway branches, because a failed Unit step skips Regression in `ci.yml`. No workflow edit.
10. **Fable N3 and N6, Codex NOTE:** the stale sentences about the owner's machine go; CI-M's assertions must be in before
    K. The race tests get a database of their own.

## Addendum on draft 3's questions (2026-12-22)
11. **Pre-filling is dropped from S152** (this replaces ruling 4's last sentence): no screen shows the refused answer, so
    nothing would use it. Moved to the S153 input. `position` in the answer stays.
12. **One database test per re-read endpoint for the 409 stays,** with the month table replaced by a view that shows a new
    version at every read. It needs no locks or timing and runs in the race tests' own database.
13. Ruling 3 was already met by the code on all three actions; C1 says it must stay so.

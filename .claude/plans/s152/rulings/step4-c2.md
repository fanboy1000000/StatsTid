# S152 refinement, Step 4 cycle 2: rulings by the Orchestrator (2026-12-22)

Fable on r3: APPROVED-WITH-WARNINGS (0 / 1 / 6), `.claude/reviews/S152-refinement-c2-reviewer.md`.
Codex on inlined source: BLOCKED (1 / 0 / 3), `.claude/reviews/S152-refinement-c2-codex-inlined.md`.

1. **Codex BLOCKER, accepted: status first can show a leader unsent hours.** Fable called the order sound, but judged
   only whether a wrong version could be approved, not what the leader is shown. Rule: every read that shows a leader
   an employee's hours takes status and version BEFORE the content, reads them AGAIN after it, and on any difference
   discards the content and starts over; after a small fixed number of tries it answers that the month is changing,
   with no hours. One database snapshot for the whole read is equally good where the read already runs on one
   connection. Applies to the Skema month read, the breakdown, the compliance read and the team overview, whose
   status-first order has the same gap today. Criterion: the reopen, save and read race, asserting that no unsent hours
   are returned; and the reverse (old hours, new version).
2. **Fable WARNING, accepted: the flex-payout exception also applies on replay,** from the stored provenance, before the
   missing-code check. Criterion: an untracked month with a payout line and no `FLEX_PAYOUT` code replays with the same
   lines.
3. **Fable N1:** missing codes are collected and refused after the marker check.
4. **Fable N2, Codex NOTE 2:** a fill always writes its own dated record, whichever way the row is stored: both the
   created and the updated event carry the from and to dates. AC-22 runs for an inserted and a reopened row; the golden
   table and `audit-projection-catalog.md` follow (N6).
5. **Fable N3:** AC-17's list of time types comes from the absence catalogue and the rules' own output, never from the seed.
6. **Fable N4:** add a source check that nothing in `src` writes `SUBMITTED`.
7. **Fable N5:** out of scope; the Orchestrator records it in QUAL-309's row.
8. **Codex NOTE 1:** when a save's answer is lost, the cell's stored value is unknown: read it back; until that succeeds,
   the cell shows an error and "Godkend måned" is stopped. Add both lost-answer cases to AC-3.
9. **Codex NOTE 3:** add a mapping change during a calculation (exported and stored codes equal), both send routes, and
   the test-panel caller to the criteria.
10. **Cut condition (Fable § 3):** if QUAL-259 and the fill are cut, QUAL-304 leaves replay on today's behaviour. Add to
    AC-15: replay of a recorded month is unchanged by the refusal alone.

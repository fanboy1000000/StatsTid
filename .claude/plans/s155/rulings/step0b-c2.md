# S155, Step 0b cycle 2: rulings (Orchestrator, 2026-12-24)

Both APPROVED-WITH-WARNINGS (Codex 0/1/0, Fable 0/1/3). **The plan is approved as draft 2 with these; they win over its text.** Building starts.

1. **Project hours without clock time (Codex).** 15507-T gets a test of its own, outside the engine comparison: a weekday with norm 7.40, project hours 6.00
   and no clock time counts -7.40. Deliberate error M37: the project-hour read left out.
2. **Typed row builders (Fable).** They belong to the Orchestrator's regeneration commit alone. 15508-T and 15510-T start from that commit and do not
   edit the builders. 15508-T therefore starts in W2, not W1.
3. **15511 does not round (Fable).** Rounding lives in `DayDifference.cs`. One new unit case: a day of 7.4049 hours gives the same flex as before.
4. **15511 goes on CI-1's branch** too, so that the flex and pay tests run on it before anything builds on it.
5. **ADR-033, line 136:** the note says that the payout request and the waiver now refuse one's own record, and that the line's re-examination is done.
6. The planner's readings are accepted: per-day employment lookups at most as many as at `c50530d1`; the upper limit of 24 hours unchanged; an unknown
   `mode` on the reversal is judged after access.
7. **Two more RED groups in CI-1** (15504-T): one's own draft month for a leader and for HR without access (409 expected, 403 today), and a departed person's own
   approved month (another sentence today). Both follow from K2.
8. **K4, a switched-off person on the two agreement doors** (15503-T). Their access check answers 403 "Target employee not found" before anything else, and the person cannot
   log in. That stays: no code for another sentence. The two cases become GUARD with today's text. The departed sentence holds for everyone the check lets through.
9. **15511's review** (Fable, APPROVED): 15507 names the arguments of `DayFlex.ForDay`, never passes a cap for a day off the scheme, and compares a day that has
   a cap, a credit and a reduction at once.
10. **More RED in CI-1** (15507-T): a month wholly off the scheme (null expected, a number today) and the extra cases pinning K6's sentences are accepted as listed in `reports/15507-T.md`.

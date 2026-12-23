# S153 Step 4, cycle 2 at `be9ac64a`: Codex APPROVED-WITH-WARNINGS (2 W / 1 N), Fable APPROVED-WITH-WARNINGS (1 W / 5 N)

The refinement is approved with these edits, made as r3. The plan review (Step 0b) checks them; no third cycle of its own.

1. **`FlexDelta` per key** (Codex 1, Fable N1): the corrected paid-out flex hours of that key, 0 for a key that goes away. If that differs from what the field means today for a month in one part, say so. P-13b gets a changed pay code
   and a flex key that disappears.
2. **Criteria for three promises** (Codex 2): the event's `TotalDifferenceHours` is 0 for a pure move; a caller without an id is refused before any read; a repeated token never calculates, also with another reason or profile
   (the calculator must not run).
3. **Særlige feriedage, both ways** (Fable W): the hand route refuses a payout already prepared, as for ordinary holiday: its check gets that bucket. In task 5 or, if task 5 is cut, kept. A P-10c case: prepared first, then settled by hand
   is refused. Registered as QUAL-349 (an older defect).
4. **Payroll's answers** (Fable N3): 4xx is "refused by payroll", 5xx is "a fault at payroll", no answer is "not reachable".
5. **The tile reads the settlement row** for "settled by hand" (Fable N5). HR sees the given-up payouts it can clear; a GlobalAdmin's items that nobody can clear are named in the HRP row.
6. **A pure transfer** (Fable 4): sent, as drafted. It is in "What is given up"; the owner was told on 2026-12-23.
7. **Tests that sign in with the corrected employee's own id** (Fable N4): found by search before the build and listed.
8. **The cut** (Codex 3): if task 5 goes, say what of task 6 stays, with its criteria. The event's comment says that line count and total use different grains (Fable N2).

# S152 refinement, Step 4 cycle 1: rulings by the Orchestrator (2026-12-22)

Lenses: Fable (`.claude/reviews/S152-refinement-c1-reviewer.md`, 3 / 5 / 7, BLOCKED) and Codex on inlined source
(`.claude/reviews/S152-refinement-c1-codex-inlined.md`, 2 / 6 / 3, BLOCKED; Codex judged a bundle, not the repository).
Every BLOCKER is accepted.

**Owner, 2026-12-22:** OQ-1 = (a), a missing pay code may be added back in time only to fill a gap. OQ-2 = (a), "7.30" is
refused with "Skriv 7,30 eller 7:30". OQ-3 = (b), waves 1 and 2 are S152; wave 3 (QUAL-305, 306, 258) is S153.

## S152

1. **What a gap is (Fable B3, Codex 1 and 2).** A day is a gap only when payroll's own dated lookup, general-position
   fallback included, returns nothing for it. A fill is a bounded, end-exclusive row that ends no later than the next
   covered day; it may be open-ended only when nothing later exists. A fill touching a covered day is refused whole.
   For a general (position '') fill, any position-specific row that overlaps is left untouched and still wins.
   Competing fills for one agreement, OK version and time type are serialised, so an overlap cannot be committed even
   when no row exists to lock. Audited like the other mapping writes. Amends ADR-020 D2 and ADR-018 D14 (the 422 rule).
2. **Replay (Codex 1, 10).** Accepted as a risk, solved without new storage: after S152 a forward calculation with an
   uncovered line is refused before anything is recorded, and data recorded before S152 is reseeded. So every recorded
   line had coverage, and a fill by ruling 1 can only touch days that had none. It cannot change a recorded line,
   also when it commits between a calculation and its recording. State this argument in the refinement and test it:
   replay of a recorded month is identical before and after a fill, and both commit orders. The planner checks the
   argument against the code (deleted mappings, unfinished months) and reports any case it does not cover. QUAL-259
   (the resolved code stored in the proof; owner ruling 2026-11-19) stays open and unchanged unless such a case exists.
3. **Refusal on export and on correction are separate criteria (Codex 3).** First export: nothing is recorded and the
   month can be reopened. Correction: the existing export lock, baseline, balances and token state are unchanged, and
   the same token works after the code is added. Never "reopened" for an exported month (ADR-034 D5). State plainly
   that a lost correction answer still loses its lines until S153.
4. **Own record (Fable B2, W1; Codex 4).** Admitted only when the caller passes no minimum role, in both validator
   cores, after the leaver rules, returning the person's own organisation. A stated minimum role is never satisfied by
   ownership. Record it as an amendment to R9b's remark. Taking back one's own sent month as a leader (QUAL-319 a) is
   refused today and stays out. Criteria: 403 for a person's own id on an HR-floored route in B; own Skema save, own
   yearly overview and own send work in B.
5. **`SUBMITTED` (Fable W4, Codex 5): the lock is not changed.** S127 R6 stands. Nothing in `src` writes that status,
   so the changed-content case is unreachable; say so in QUAL-309's row, to revisit if a writer returns.
6. **Version and content belong together (Fable W2, Codex 9).** The version sent on approve or reject is the one
   returned with the content shown: the detail panel sends its own read's version, and a row whose version changed
   reloads its panel. The planner reads the team overview, detail and by-month reads and says how each pairs version
   and content in one read. Criteria: Fable W2's sequence as a vitest; two concurrent transitions with one version;
   every status change raises the version; malformed header.
7. **Every caller (Fable W3).** List each approve, reject and reopen caller and the read that gives it its version,
   HR follow-up and the employee's own reopen included, with a criterion for each.
8. **Unreadable stored clock times (Codex 6).** Approve refuses such a month as the send does, naming the date and
   saying it must be reopened and corrected. Criteria cover draft, sent and approved months; valid periods still count.
9. **Restoring an hours cell (Fable W5, Codex 7).** Saves for a cell are ordered; the restoring save is sent after the
   earlier one is answered. If it fails or is refused, the cell shows the stored value and an error that stays, and
   "Godkend måned" is stopped while an hours cell is unreadable or its restore is unresolved. AC-2 asserts the posted
   body.
10. **Several drafts and no ACTIVE row (Codex 8).** Every draft may edit the shared quotas; the version check protects
    against overwriting. Drop "exactly one". Test two drafts and the publish and archive transitions.
11. **Notes taken:** N1 (reword AC-14 to what each agreement can produce at that OK version), N2 (assert time type and
    hours; put the shared `SLS_0540` on the expert list), N6 (first task: count the "skipping line item" warnings in a
    PIN-1 run in CI before behaviour changes), N7 (rounding edge criterion).
12. **Split (Codex 11).** Remove wave 3 from S152's approach, criteria and risks; keep one paragraph on what stays
    unsolved until S153. Record files owed: ADR-020 D2, ADR-018 D14, ADR-012, ADR-019's list, SECURITY.md.

## S153 input (kept, not lost)

Move wave 3's text and criteria to `.claude/plans/s153/INPUT-payroll-delivery.md`, with these rulings:
- **Order (Fable B1):** messages go out strictly in record order per employee; an undelivered one holds back the later
  ones for that employee. Criterion: export fails once, a correction is recorded, the receiver recovers: the export
  arrives first. Recorded in the ADR-034 amendment.
- N3 (the status code and what `Success` means while pending; PIN-1's harness accepts only 200), N4 (an outbound worker,
  switchable in test hosts; age and last error in the undelivered list), N5 (settlement dead letters after a fill).

## Addendum after r2 (2026-12-22)

13. **The unfinished-month case: option (a).** The planner showed that ruling 2's argument fails when a month recorded
    before it ends has its mapping deleted and the days are refilled. QUAL-259 is therefore built in S152, before the
    gap-fill: the resolved wage-type code of each line is stored in the month's proof, and replay uses it instead of the
    live table (owner ruling 2026-11-19, option (a)). A patch on the fill alone would leave replay wrong after a plain
    deletion. If the sprint is cut, QUAL-259 and the fill go together; the refusal (QUAL-304) and the seed rows stay.
    A correction that finds another code after an ordinary edit behaves as today; say so in the refinement.
14. **r2's own additions are accepted:** the self-request exception on overtime, dates on the mapping events, reopening
    a same-day deleted row, a confirmation step on a fill, the version in the send answer, and the reversed read order
    in the Skema month read.

# Sprint 159: rulings

1. **Owner, 2026-12-25 ("Yes and go with A"):** the list of law sources and the law research skill are built first, then used on the question of days owed. A month that is not over: option A, a month counts when it has ended (TASK-15610 is taken up again).
2. **Owner, 2026-12-25 ("Do the research first"):** a legal question is researched before a recommendation. The skill carries this.
3. **Told, not asked:** the month counts on its last day; the online check is run at sprint start and is not a CI gate; 90 days for sources checked by hand.
4. **Refinement cycle 1 (Codex BLOCKED 2/5/0, Fable A-W-W 0/7/6): everything is taken.** The table of callers replaces "only one caller". The tile's text follows the branch that made the number. The unit of the check is the line, with one way to keep an old citation: a bracket that names the new text.
5. **"In force" and "checked for amendments" are two columns.** The official status cannot show amendments.
6. **Part D checks the claim, not the numbering.** Five citations name a section that never said it (Fable W6).
7. **BEK 606/2026 was replaced by BEK 1017/2026 on 27 November 2026;** one sentence differs and no number changes. Found by the first try of the check. It joins Part D.
8. **The skill starts in `CLAUDE.md`,** because the mistake was made in conversation (Fable W7).
9. **The plan is reviewed together with requirements, draft 2.** The sprint is small, and the plan adds only who and when.
10. **Cycle 2, Fable A-W-W 0/5/5; W2 to W5 and the notes are taken.** One file-level note is allowed in research dossiers; a whole-year configuration gets its own text; the four rows that pass today are guards; the three records have an owner.
11. **W1 is taken in part.** Fable read § 12 stk. 1 alone. What it lost is still in stk. 2 and 3 of the same section, in both orders. New in substance is only "i umiddelbar forlængelse af arbejdet". The fact row says all of it.
12. **Codex hit its usage limit on 2026-12-25, until 30 December 12:43,** before it answered cycle 2. The owner is asked; nothing is built before the answer.
13. **Owner, 2026-12-25 ("A"):** build now with Fable alone; **the sprint does not close before Codex has reviewed the plan and all the finished work** (from 30 December 12:43). An exception for this sprint only.
14. **A leaving date is never shown to the employee or the leader (ADR-040 D7), found by 15610's builder.** After the last employed day the tile's date is the date read. REF's text table is corrected.
15. **The law site also lists amendments and replacements** (`/api/document/<id>/references/0`), so `--online` checks them too; ruling 5's two columns stay. It is not a documented interface: when it fails, the answer is "not checked".
16. **The AC agreement of 2019 (043-19) is cited in the source register for OK24 and OK26, and was replaced twice.** New TASK-15906: every claim is checked against CIR1H 9333/2025. No code changes in this sprint; a contradicted cell gets a register row and goes to the owner if pay depends on it.
17. **15902's two departures are accepted:** "Konsolideret ved" is demanded only for LOV and LBK, since the site has no such group for orders and circulars. Its open point, that a row's link may name another year or number than its id, is closed by a small rule after review.
18. **With no vacation configuration the tile shows no text under the number.** "As today" in REF's table would have kept a sentence that states the old rule.
19. **15905 after Fable (A-W-W 0/4/4): all accepted.** The passages were read again in the originals. The dossier separates the two causes, and the recommendation to the owner is Fable's fourth option: show, record and follow up. The skill gets five lines (criterion 8).
20. **15902 after Fable (A-W-W 0/1/4): all taken,** plus the builder's own open point (a link must match its id). Re-reviewed after the fix.
21. **15901 and 15903 after Fable (A-W-W 0/5/6): all taken.** My note that BEK 1017 touches the cut StatsTid models was wrong; § 27 stk. 1 governs it and is unchanged. Ruling 11's "new in substance" holds only for cuts after §§ 5 and 7-9.
22. **Every state circular has a CIR1H number, so none is a `hand` row.** Looking them up showed three unknown texts from December 2026: HK 076-26, care days 090-26, and 089-26, which changes særlige feriedage from 1 January 2027. New TASK-15907 reads them. What is built because of them is decided after that; anything touching pay or rights goes to the owner.
23. **15907:** the decisive sentences on særlige feriedage and care days were read again in the texts. QUAL-380 (High) and QUAL-381 are registered, and QUAL-382 for the agreement on vacation in advance. Nothing is built from them in S159: QUAL-380 is a change of its own, and it is first in line for the next sprint. Half care days go to the owner, whose earlier ruling did not know the text.

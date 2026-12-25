# Sprint 159 — law sources we can trust, and vacation earned when the month ends

| | |
|---|---|
| **Status** | **OPEN** since 2026-12-25. Closing with Fable as the only lens, by the owner's decision of 2026-12-26 (see below) |
| **Theme** | We know which law text is in force before we rest anything on it, and a month's vacation counts when the month has ended. |
| **Plan** | `.claude/plans/PLAN-s159.md` |
| **Requirements** | `.claude/plans/s159/refinement/REFINEMENT-s159-r2.md`. Rulings: `.claude/plans/s159/rulings/`. |
| **Predecessor** | S158, closed 2026-12-24 at `d93f1101`. |
| **Base commit (Step 7a)** | `d93f1101`, S158's close commit. |
| **Orchestrator model** | Opus 5.6 seat. Judgment: `reviewer` on Fable 5.2, the floor. Research: Sonnet. Implementation by role name. External lens: none; Codex only read the first draft of the requirements. |

## The exception: this sprint has one review lens

Codex reached its usage limit after the first review of the requirements, and answers again from 30 December 2026. The owner decided on 2026-12-25: build now with Fable as the only reviewer, and do not close the sprint before Codex has reviewed the plan and everything built. It holds for this sprint only.

**2026-12-26, the owner:** "Lets continue without codex". The sprint closes without Codex's review of the plan and the finished work. So nothing built here has been read by a second, independent model. To make up for some of it, two fresh Fable reviewers, who have not seen the work before, each read one half at the end (Step 7a). The close guard is told the truth: Codex's file says NOT-RUN, let through by `SPRINT-159-verdict-WAIVED.md`; no other gate is waived.

## Owner rulings

- **2026-12-25, vacation in a month that is not over:** a month counts when it has ended (option A). It was put again after the research, because the first recommendation rested on too few passages.
- **2026-12-25, law questions are researched first,** from a kept list of sources and with a fixed method (the `law-research` skill).
- **2026-12-25, vacation days owed from an earlier year:** option A. HR sees who owes days, how many and why; records what was decided (claimed back or given up) with a reason; for agreed vacation in advance StatsTid warns that a claim is doubtful; the case stays on HR's list until it is decided; the employee can see the debt and the outcome. StatsTid never moves the debt to the next year and never deducts pay for it. Put after TASK-15905.
- **2026-12-25, vacation in advance (QUAL-382):** option A. Employee and leader are both told, and the leader's approval is the agreement, which StatsTid stores. Built in the next sprint.
- **2026-12-25, care days (QUAL-381):** option A. Whole and half days; not single hours. Built in the next sprint.
- **2026-12-25, `SYSTEM_TARGET.md` (TASK-15806):** yes to E1 to E7 and E9 (`REFINEMENT-s158-r2.md`, Part E, group 1): the text catches up, no requirement changes.
- **2026-12-25, weekly periods (E7w):** yes, they leave the requirements. A month is approved as a whole.
- **2026-12-25, child's sick days (E8):** option A. Both lines corrected: the days are granted under the agreements, not a statutory right (found while asking), and the number follows agreement and version. No change in how StatsTid works.

## Plan Review

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Requirements, cycle 1 (draft 1) | BLOCKED (2/5/0) | APPROVED-WITH-WARNINGS (0/7/6) | Draft 2; rulings 1 to 7 |
| Requirements and plan, cycle 2 (draft 2) | **not run: usage limit** | APPROVED-WITH-WARNINGS (0/5/5) | Rulings 8 to 13 |

## Step 5a (per task)

| Task | Codex | Fable | What changed |
|---|---|---|---|
| 15901, 15902, 15903, 15906 | not run | A-W-W 0/6/10, then APPROVED 0/0/4 | Rulings 20 to 22: ordinary Danish citations are caught, every agreement is followed on the official site, a wrong note on compensatory rest is corrected |
| 15610 | not run | A-W-W 0/1/5, A-W-W 0/1/1 (wording) | Ruling 24, SEC-086 |
| 15904 | not run | APPROVED 0/0/1 | – |
| 15706 (requirements, plan) | not run | A-W-W 0/6/12, 0/1/7; plan 0/3/9, 0/1/4; contract APPROVED | Rulings 25 to 34 |
| 15706 (code) | not run | A+B A-W-W 0/1/7, security APPROVED; C+D A-W-W 0/2/8; fixes APPROVED 0/0/3 | Rulings 35 to 40, QUAL-383, 384 |
| 15806 (system target) | not run | A-W-W 0/2/4, then APPROVED 0/0/1 (V1 settled in the code); T1 as today's state, not as a requirement | QUAL-385 |
| 15907 (research) | not run | no review of its own; the decisive quotes re-read by the Orchestrator (ruling 23), and by Fable at the sprint end | QUAL-380, 381 |
| 15908 (research) | not run | A-W-W 0/1/4 | Ruling 30 |
| 15905 (research) | not run | A-W-W 0/4/4 | Ruling 19 |

## Each corrected citation, and the section that carries it

| Claim | Section, read in the text | Where we said it |
|---|---|---|
| Five weeks (25 days); the year runs 1 September to 31 August | Ferieloven § 4 (we cited § 8) | source register, ruleset audit, `init.sql`, `EntitlementConfigEndpoints.cs` |
| 2.08 days a month | § 5 stk. 1 | source register |
| Vacation above four weeks can be transferred, in writing, by 31 December | § 21 stk. 1-2 (we cited § 15) | source register |
| Vacation is held five days a week, in the same pattern as the work | § 6 stk. 2 | ADR-032, KB index |
| 11 hours of rest in 24 | BEK 1017/2026 § 3 | ADR-044, `RestPeriodRule.cs`, danish-agreements |
| Who is exempt, person by person | § 6 | ADR-044, danish-agreements |
| On-call at home; postponement | § 16 stk. 1 and 3 | ADR-043, ADR-044, QUAL-254 |
| The cut to 8 hours by agreement | § 19; compensatory rest § 27 stk. 1 | ADR-044, `RestPeriodRule.cs`, `SYSTEM_TARGET.md` |
| Short rests added together only when working at home | § 33 stk. 4 | ADR-044 |
| The AC agreement: 16 claims | `.claude/plans/s159/reports/15906.md` | source register, ruleset audit, danish-agreements |

## Task ledger

| Task | What | State |
|---|---|---|
| TASK-15901 | The list of law sources and the law research skill | built, approved by Fable |
| TASK-15902 | The check of the list | built, approved by Fable |
| TASK-15903 | Old references replaced, and five that named the wrong section | built, approved by Fable |
| TASK-15610 | A month's vacation counts when the month has ended | built and merged; approved by Fable but for one wording, now corrected |
| TASK-15904 | The texts on the vacation tile | built and merged, approved by Fable |
| TASK-15905 | Research: days owed when the person stays | done, reviewed by Fable |
| TASK-15906 | Research: the claims that cite the AC agreement of 2019 | done: 16 claims, the section numbers were wrong from the start; the three contradicted ones were known (QUAL-216, 232, 236) |
| TASK-15907 | Research: what three circulars from December 2026 change (HK, care days, særlige feriedage) | done: QUAL-380, 381; nothing built yet |
| TASK-15908 | Research: vacation earned during unpaid leave | done: QUAL-383; reviewed by Fable (A-W-W 0/1/4, taken) |
| TASK-15706 | HR sees and settles days owed from an earlier year | built and merged; approved by Fable, code and security; full CI green (run 51816011929, 17 of 17, at 14727f01) |
| TASK-15806 | Lines in `SYSTEM_TARGET.md` | all lines written, each approved by the owner; approved by Fable |

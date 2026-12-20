# Sprint 150 — stage 1: the monthly norm and flex by default (ADR-043), QUAL-284 first

| | |
|---|---|
| **Status** | **CLOSED 2026-12-20 (C-4)** (opened 2026-11-30). The refinement was READY at r3.1, and **the plan is FINAL** (draft 4, plus "final + 1" … "final + 9") after Step 0b READY on both lenses at cycle 4. **Everything planned and not cut is merged:** waves 0–3 and wave 4 (TASK-15081 `16efd3d0`, TASK-15082 `eca17e1e`). TASK-15063, 15063-T and 15064 are CUT (cut 3); all six reserved fallout ids were used and five more opened, so nothing is DROPPED (89 ledger rows: 86 DONE, 3 CUT). **Closed in the registers:** QUAL-284 (High), QUAL-216, QUAL-219, QUAL-189, QUAL-222, QUAL-294, QUAL-191, QUAL-209, QUAL-210, QUAL-212, QUAL-213, QUAL-007, QUAL-060, QUAL-142, QUAL-201, QUAL-BF-001, QUAL-BF-013; QUAL-217 narrowed. **The close candidate is K `bfd90fc4`. C-2 on K:** run `50618476981`, **green on all seven jobs** (Unit 2501 · DemoSeed 203 · Regression 3536 / 3536 · Smoke 10 · vitest 126 files / 1679 · e2e 7; PIN-1 2 / 2 on the committed goldens). **Step 7a (C-3), cycle 1 on K:** Codex APPROVED (0 / 0 / 0); Fable 5.2 APPROVED-WITH-WARNINGS (0 / 2 / 2), both warnings documents-only and absorbed in the close commit. The close commit is a documents-only child of K. **The Ponytail trial:** no part is MIXED or REVERT at the close. C-3 was clean (one Step-7a cycle per lens, no blocker). The review rule and the build block reach KEEP if C-5 finds post-close defects (M3) not worse; the shortcuts are KEEP, and the "Not built / not checked" section stays. The owner decides keep or revert at C-5. **C-5 (2026-12-20): the close run `50631446374` is green with C-2's counts, so M3 is 0 and every part reads KEEP; the owner kept all four parts and made the one line per `(unproven)` NOTE at each merge a checked step** (§ C-5). |
| **Plan** | `.claude/plans/PLAN-s150.md`, **FINAL (draft 4)**, changed after that only by ruling: "final + 1" … "final + 9", each a row of its revision history. Step 0b was READY on both lenses on 2026-12-01 after four cycles (see "Plan Review (Step 0b)"). Drafts 1-4 were written by the `planner` (Opus 5.5) and the final by the Orchestrator (brief obligations 6-11). **As planned:** 44 planned ids (TASK-15000 … 15082), two of them CUT at draft 2 (15063 and 15064, by cut 3), six fallout ids (15090-15095), 28 live paired test passes, 47 mutations and eleven CI runs. **As run:** all six fallout ids used, and TASK-15096 … 15100 opened for CI fallout and W3 (89 ledger rows: 86 DONE, 3 CUT); 26 CI runs before C-2, because CI-M0 ran as 3 runs and CI-M2 as 14 (R-D87) so no mutation's red could hide another's, and three checkpoints were repeated after a red that was not the product's (CI-W0, CI-W1, CI-W2); CI-M2's 43 mutations all proved. |
| **Theme** | Build ADR-043's **stage 1**: the norm becomes a calendar month for all three agreements, hours above it go to flex by default, and the weekly overtime rule is retired. It also brings the holiday-calendar split, the paid-absence credit through the planned-hours figure, the institutions' flex caps with recorded forfeiture, and paid customary and closure days. Payroll's evaluation-model marker moves to `monthly-norm-v1`. **First task: QUAL-284**, a backdated norm change that leaves stored paid absence above the day's new worth (ADR-043 D2's engine-side credit, min(stored, planned − worked), with a quota's consumption clipped to match). Every HK and PROSA demo payslip moves, so PIN-1 is re-pinned at its recorded seeds (47 and 45) and widened (S148 Step 7a, Fable W2). |
| **Owner rulings in force** | **ADR-043's nine forks and three tender questions** (S147, each on the recommended option). **"Register High; S149 first"** (2026-11-26): QUAL-284 is the stage-1 sprint's first task. **Q1 = (a) "Updates are S149"** (2026-11-27) moved stage 1 whole, QUAL-284 first, to S150; its content is unchanged (ROADMAP § 1, Impact Assessment). **OR-F7** (2026-11-30): repository-level dependency hygiene waits, "lets just focus on the system for now". **S150's own rulings (2026-12-01, AskUserQuestion):** **Q1 = A, "Settle like a leaver".** When HR takes someone off the flex scheme, a positive balance is forfeited (recorded, visible) and a negative one is recorded for HR, never deducted; rejoining opens at 0. It is provisional beside expert item 16. **Q2, "Defer".** The HR-entered opening flex balance (QUAL-225) is out of S150, with its interim named; it goes with the HR back office (E3). **Q3 = A, "Update bookings".** This amends the mechanism of S138's owner ruling OQ-2 (i): in a settled holiday year, each booking's own day count is kept true, while the year's counted total and the settlement stay frozen and every change is reported on HR's SETTLED_YEAR worklist row. |
| **Predecessor** | S149: close `853012af`, **CI GREEN `46421335263`** (all seven jobs; Smoke and E2E at a rerun after the runner could not reach Ubuntu's package mirror). C-5 `5b557e1e` pushed; its run `46449914141` was in progress at the open, with docs, gitleaks, lizard and the frontend build green. |
| **Base commit (Step 7a)** | **`853012af`**, the S149 close commit (`docs/WORKFLOW.md` step 7a), so the post-close commit `5b557e1e` falls inside S150's Step-7a diff |
| **Orchestrator model** | Opus 5.5 seat, never switched (owner ruling 2026-09-29). Census: `trace`. Drafting: `planner` (Opus 5.5). Judgment: `reviewer` on Fable 5.2; **requirement questions go to the `adjudicator`** (S149 C-5, ruling 1). Implementation by role name, on Opus and cheaper. |
| **Trials and checks this sprint runs** | **The Ponytail-ideas trial, third and last measured sprint: keep or revert is decided at this sprint's close; decided at C-5, 2026-12-20: all four parts kept** (§ C-5; `docs/WORKFLOW.md` § Trial; ROADMAP § 2 "Governance / docs"). Whatever the outcome, every `(unproven)` NOTE still open at the close that names an invariant becomes a QUAL or SEC row. From S149's C-5 rulings: **M4** counts every `(unproven)` mark, with the heading-only count beside it; **each M5 line names its cause** (the block, the brief or the implementer). **FAIL-009's ruling is in force:** the routing guard fails closed. |
| **Refinement** | `.claude/plans/s150/REFINEMENT-s150-stage1-r3.1.md`, **r3.1, READY** (2026-12-01). It took three Step-4 cycles on both lenses (r1 and r2 BLOCKED, r3 APPROVED-WITH-WARNINGS on both) and three `adjudicator` rulings, plus the owner's two answers. Drafts r1 … r3 and their reports are beside it under `.claude/plans/s150/` (tracked), so they reach the repository with the plan. |
| **Entropy scan (Step 0a)** | 2026-11-30 at `5b557e1e`.<br>**Worktrees:** none beyond the main checkout; local branches: master only.<br>**Remote:** origin holds master only (the 34 Dependabot branches and `ci/s149-k` were deleted at S149 C-5).<br>**Untracked:** `.claude/plans/s145/{b0,ca1,ca3,cb1,cb5}/`, `.claude/plans/s146/ADR-043-draft.md` and `Tidligere udbud/`, as at S149, none under `src/`, `tests/`, `tools/` or `frontend/`. **DRIFT, fixed in this sprint's first commit:** `.claude/plans/s149/C5-routing-row-draft.md` and its report are cited by `SPRINT-149.md`'s C-5 section but were never committed. S148's draft had the same miss, fixed at S149's open.<br>**Anti-patterns:** no `FindFirst("scopes")` (FAIL-001); only the two test projects reference the Rule Engine (PAT-005). The only endpoints without a visible authorization call are `/health` and `/api/auth/login`, both anonymous by design; no `Map*` line has changed since S149's scan. Hard-coded localhost appears only in the frontend's health page, which is QUAL-023, registered.<br>**KB paths:** by S149's method, the same 6 non-resolving, all benign: an elided path in PAT-010, ADR-018's never-created `EventStoreInterfaceTests.cs`, ADR-023's deleted `UserManagement.tsx`, and ADR-025's three unbuilt runbooks. A looser count also flags two other kinds of citation, neither of them stale. Short-form paths all resolve under their project folder. Fourteen citations name gitignored `.claude/refinements/` files that are no longer on this disk; they are provenance pointers and are untracked by design. CLEAN.<br>**Shortcuts (PAT-032):** 23 comments under 16 tags, as at S149. Every tag has a register row, and SEC-059's FIXED row names its two comments as known residuals. CLEAN. The SMALLEST COMPLETE CHANGE block is identical in all nine places (`f57be923033c5ab9`).<br>**Freshness (soft, `tools/check_docs.py` run locally on `5b557e1e`):** all hard checks pass. The same five anchored docs trail by more than three sprints: the security, quality and HR follow-up registers, `SPRINT-140.md`, and `docs/sprints/INDEX.md` (**DEBT**, as at S149). The local run prints no design-sync advisory; CI's docs job is the reading of record. |
| **Baseline** | S149 final (`SPRINT-149.md`, close run `46421335263`): Unit 1864 · DemoSeed 180 · Regression 3009 (CI) · Smoke 10 · vitest 122 files / 1409 · e2e 7. Build 0 errors / 146 warnings; CA2100 114 (baseline 114). Re-measured at the first gate, never carried forward |
| **Test Verified** | **C-2 GREEN `50618476981`** on K `bfd90fc4` (2026-12-20), all seven jobs, read from the job logs and the trx files by name, all on `net10.0`: Unit 2501 · DemoSeed 203 · **Regression 3536 / 3536** (executed 3536, Skipped 0; PIN-1 2 / 2 on the committed v2 goldens; `PinOracleTests` 3 / 3; `PinWideningFixtureTests` 6 / 6; `TokenPathPinTests` 14 / 14) · Smoke 10 · frontend build (OpenAPI freshness, typed-client lint, e2e typecheck, build, vitest 126 files / 1679) · e2e 7 · docs · gitleaks · lizard. Build 0 errors / 145 warnings; CA2100 114 (baseline 114). **Locally on K:** RETIRE-CHECK prints only the allow-list; BLOCK-CHECK only AC-3.7's absence fact; GOLDEN-CHECK only what P-5 allows; `PayPin/HandDerived` unchanged since O-14a; no `shortcut(pending)`. The read, and the name diff against S149 class by class and task by task: `.claude/plans/s150/rulings/c2-read.md`. **The close push (C-5):** the close commit `74087931` changes documents only. Its run `50631446374` is **green on all seven jobs with C-2's counts, the same test names in every suite** (Unit 2501 · DemoSeed 203 · Regression 3536 / 3536 · Smoke 10 · vitest 126 files / 1679 · e2e 7; PIN-1 2 / 2; build 0 errors / 145 warnings; the two `Performance/` facts at 3 months and 900 rows). |
## Plain-language summary

**What S150 changes.** Today StatsTid judges overtime week by week, ignores public holidays when it works out the hours a person owes, and pays out flex above a central cap automatically. S150 replaces that with ADR-043's **stage 1**, in this order:
- **Wave 0, QUAL-284 first.** A day of paid absence is never credited with more than the day is worth, minus any hours worked, and the vacation-day count always matches.
  - One shared day-by-day rule decides it, for payroll, the pay line, the vacation count and the Skema screen alike.
  - A settled holiday year is never changed silently. Each booking's own figure stays true, the settled total stays frozen, and HR sees every change (owner Q3 = A).
  - The demo payslips must not move.
- **Wave 1, the stored settings start to count.** S148 stored settings that nothing reads: the eighteen local-profile settings, the customary days and flex membership. Wave 1 freezes them into each month's proof, and their editors join the pay-inputs lock and HR's worklist. Again, no payslip moves.
- **Wave 2, the model move.**
  - The holiday calendar is split by what each day does. Grundlovsdag, 24 and 31 December and 1 May are working days.
  - The norm becomes the calendar month minus its weekday holidays, every hour above it is flex hour for hour, and the weekly overtime rule retires.
  - Flex above an institution's cap is forfeited and shown, or the calculation says "no flex cap configured".
  - A leaver's or a scheme-leaver's balance is settled (owner Q1 = A).
  - Paid customary days are credited, and closure days are shown.
  - Every HK and PROSA demo payslip changes. The new figures are checked against six employee-months worked out by hand before CI prints them.
- **Wave 3** retires the week-by-week settlement machinery.
- **Wave 4** re-records the payroll test (PIN-1) and widens it with a hand-built fixture: forfeiture, a sick day, a carried balance and leavers.

**What waits.**
- The HR-entered opening flex balance (owner Q2).
- On-request customary days (cut 3).
- Everything of stage 2: ordered overtime, the supplements and the overtime account.

**How it was planned.**
- **Research:** two censuses of the code and five traces.
- **The refinement:** three review cycles on both lenses (Codex and the Fable `reviewer`), r1 to r3.1.
- **The plan:** four review cycles on both lenses.
- **Rulings:** the `adjudicator` ruled every set of findings, and the owner answered three questions. The decisions recorded for the owner without asking are listed below.

## Told, not asked (decisions recorded for the owner)

Each of these is a mechanism, or follows from an owner ruling already in force. None needed the owner's answer. All are provisional where ADR-043 marks the topic provisional.
- **(a)** The central flex-cap columns are dropped, not left empty and unread, because "there is no central flex cap" (refinement c1, RQ-j).
- **(b)** AC's research and teaching staff settle flex on the same monthly norm as AC, which is today's behaviour (refinement c1, RQ-d).
- **(c)** A flex cap set or lowered after balances exist applies to the whole balance from its effective date; forward-dating is the notice (refinement c1).
- **(1)** Settlement runs stretch by stretch inside a month, so a month may hold several exits from the scheme (refinement c2).
- **(2)** A month refuses, naming the earliest recorded month whose flex-membership history no longer matches today's; HR corrects that month first (refinement c2, widened at c3).
- **(3)** A rise in quota use caused by a dated change, or by clearing mistaken work, is never refused, and a negative remaining balance stays visible (ADR-032 D4, extended).
- **(4)** A paid-absence row credited 0 hours produces no pay line. It is listed in the month's clip list instead.
- **(5)** In a settled holiday year the quota check still refuses overbooking, judging the frozen use plus everything booked since the settlement.
- **(6)** Not a told item: the owner was asked and answered (Q3 = A).
- **(7)** On-request customary days are deferred by cut 3, ahead of the cut order. Until they are built, such a day is booked as leave with pay.
- **(8)** The frozen flex-membership history runs to the month's end plus one day, independent of employment dates.
- **(9)** A booking or clear in a settled year is recorded as "revalued, total withheld", never as "balance moved".
- **(10)** Publishing a configuration change locks every employee it covers, not only those who already have bookings.
- **(11)** Configuration gains a read that sees the saving transaction's own change. ADR-032 D4 gets a dated note.
- **(12)** Creating a user takes the pay-inputs lock, so it waits behind a running export or publish.
- **(13)** A Skema save reads configuration on its own transaction after it takes its lock.

- **(W1, 2026-12-02) R-5a-101, the HR-facts screen note.** HR's flex-scheme and overtime section gets its own note, because the shared one ("bruges endnu ikke i nogen beregning") stopped being true for flex membership, which now cuts the payroll month.
  - **Adopted text, as proposed by Fable:** "Gemmes nu. Ordningen for over- og merarbejde bruges endnu ikke i nogen beregning. Om medarbejderen er omfattet af flexordningen, gemmes i hver måneds lønopgørelse, og et skift midt i en måned deler måneden i to perioder. Ingen beløb ændres endnu."
  - **Change it any time.** It is one string in `HrFactsSection.tsx`.
- **(W1, 2026-12-02) Two questions put to the owner, open and not blocking:**
  1. **The rare deadlock class** (R-5a-85, R-5a-94; the security consult's cure is `FOR NO KEY UPDATE` in the drift guard). Add it now as a W1 task, or register it and schedule it later?
  2. **Future months.** Should sending, approving or exporting a month that has not started or ended be refusable? HR's worklist is correct either way since R-5a-80.

## Task ledger

*Filled as tasks are dispatched. The close guard requires every `TASK-<n>` this log names to appear here with DONE, CUT, DEFERRED or DROPPED (`docs/WORKFLOW.md` step 7, gate 6).* *The log also cites four earlier sprints' tasks, none of them S150's: TASK-12800 (S128, for its rule on one absorbed flake, `:8197`), TASK-14818 (S148, `:8744`), and TASK-14900 and TASK-14901 (S149, in the M5 trace, `:9737-9748`). Each is DONE in its own sprint (`SPRINT-128.md:474`, `SPRINT-148.md:54`, `SPRINT-149.md:45-46`).*

| Task | Disposition | Merge on master | Note |
|---|---|---|---|
| TASK-15000 | DONE | `289ec6ff` | W0: `DayAllocation`; the engine's flex credit and `ABSENCE_CALC` bounded by it; marker `weekly-timeline-v4` (`2b787308`) |
| TASK-15000-T | DONE | `289ec6ff` | W0 paired pass (`ed03a61a`, fix-up `d454fafe`): the shared case table, 35 Unit and 6 Regression facts, nine mutations |
| TASK-15001 | DONE | `87f778dc` | W0: `entitlement_balances.pending_used_delta`; the revaluation event's `TriggerKind`, withheld use and pending-after; `ClippedAbsences` on the two export events (`c0e38e31`, fix-up `bcf2fa42`) |
| TASK-15001-T | DONE | `87f778dc` | W0 paired pass (`ab1db6d6`): G1 re-captured under ruling G1-R; the stored-event read facts |
| TASK-15002 | DONE | `857a29e4` | W0: payroll's absence call sends each segment's configuration and entries, written with `EngineRequestOptions`; the clip list on the result, both responses and both export events (`d9e39ceb`, fix-up `e6f36987`) |
| TASK-15002-T | DONE | `857a29e4` | W0 paired pass (`4bfb073a`, `03e0a9b8`, `059b7384`, fix-up `40b62c21`): R-D1's request pins, the register example's payroll half, the zero-use day, the split month, the Smoke hop |
| TASK-15003 | DONE | `67e11754` | W0: quota use derived from each day's state through the shared allocation, inside the writer's transaction; the settled-year pending figure (Q3 = A); the judged change J; the academic day at the source; the bound's rounding; whole-day by code (`fdf43df4`, `5954cdae`, fix-ups `80c08655`, `91a88b33`, `1407c4ea`). Step 5a took four cycles |
| TASK-15003-T | DONE | `67e11754` | W0 paired pass (`3cdfe672`, `fc8f0769`, fix-ups `f7df9bc0`, `6adadc0a`, `6c1c911a`): the table's use column and five rows; settled-year, judged-change, parity and whole-day facts; nine re-pins; ten CI-M0 patches |
| TASK-15005 | DONE | `67e11754` | W0, stacked on TASK-15003 after REGEN `4903c6b8`: the Skema day total bounded like payroll's; the shared table read in vitest; the worklist's SKEMA_SAVE kind and figures (`35f1f945`, `965281a0`, fix-up `96b9a751`) |
| TASK-15004 | DONE | `fcdcdebb` | W0: every dated writer re-derives quota use inside its transaction under one lock order (user edit, agreement-code route, publish, local profile, four overrides, the reversal in three modes); user creation takes the pay-inputs lock; `clippedAbsences` on both export events' audit rows (`f753ad5b`, fix-up `1c6c245e`) |
| TASK-15004-T | DONE | `fcdcdebb` | W0 paired pass (`e0015ee8`, fix-ups `759c2e21`, `f5bf66ed`): the lock and writer censuses, settled-year and reversal facts, parked saves, the mapper facts, CI-M0 patches |
| TASK-15006 | DONE | `08172a70` | W0's closing test task (`2edb8492`, `a9ec74ce`, fix-up `ed31ea52`, Orchestrator docstrings `62c9e7c1`): AC-0.1 and AC-0.3 end to end through the real publish route and payroll; R-5a-3, -4, -5, -6, -46, -58 |
| TASK-15010 | DONE | `38769815` | W1: the shapes. The eighteen local flex settings as nine nullable members; flex membership per piece and the day after; the membership timeline; per-day customs and their precedence; VOIDED on customs and HR facts; the audit CHECKs widened (`320962f3`, Step 5a c2 `882cc004`) |
| TASK-15010-T | DONE | `38769815` | W1 paired pass (`cd49c930`, `4fba324a`, Step 5a c2 `f717007d`). Every new member round-trips on every writer; pre-W1 manifests read from real stored bytes; the precedence is pinned; G1 and G4 re-captured under G1-R |
| TASK-15011 | DONE | `81b979eb` | W1: the local profile's eighteen flex settings in the overlay; the customs writer under the pay-inputs lock, its CUSTOMARY_DAY_CHANGE worklist rows, the void, the ON_REQUEST refusal (`cfa87b44`; report rebuilt after the restart). Step 5a fixes: the canonical worklist row order (`3b73556f`, R-5a-72), the data-bound export clip (`c11bb41b`, R-5a-80); QUAL-BF-013 and F14 registered |
| TASK-15011-T | DONE | `81b979eb` | W1 paired pass (`1fda339a`, `2ceb514e`; c2 `f8077069`..`e47f4089`; c3 `86d8d7e6`): the overlay per member and completeness over every member; the lock census row; the worklist, void and on-request facts; the boundary week; the ordering facts; the early-export re-pins; 30 task-local mutations |
| TASK-15013 | DONE | `3424d07e` | W1: payroll's two read-only readers (HR facts, customs), the cut at a resolved membership change, the frozen membership per piece and day after, the membership timeline, customs per run, the recheck over all three (`23e21ee8`) |
| TASK-15013-T | DONE | `3424d07e` | W1 paired pass (`9905210f`, `31f83eac`; Step 5a c2 `72204ecd`, `6a79d530`; c3 `549aabc1`, `a6fe17ef`): fixtures given both readers by census of 27 sites; 34 Unit facts; six Docker facts; `Edit_CreatesNoPayrollBoundary` split; M-20, M-38, M-7 and 17 task-local mutations |
| TASK-15012 | DONE | `e94ebd9a` | W1: the HR-facts writer under the pay-inputs lock; future dates; void and replace of a row not yet started; the scheduled-row refusal; HR_FACTS_CHANGE rows from one day before the earliest changed day; VOIDED reads skipped (`93e09b43`; Step 5a c2 `bca0b670`: VOIDED names the reopened predecessor, 9999-12-31 refused). QUAL-BF-014 registered |
| TASK-15012-T | DONE | `e94ebd9a` | W1 paired pass (`332f2a16`, `ca0604f5`; c2 `1224610f`): the reach per write kind and its boundaries, forward dating, void and replace, the security consult's negative facts, VOIDED reads, the lock census; M-16 and L-1..L-4. REGEN `18eec06b` on this branch |
| TASK-15014 | DONE | `e94ebd9a` | W1 UX, stacked on the TASK-15012 stack: HR's editors for both W1 writers (`3354da59`; Step 5a c2-c5 `f379bab2`, `b19db03a`, `251ae278`, `2e397adc`); five review cycles, three usability WARNINGs carried to TASK-15015 |
| TASK-15015 | DONE | `6139ecd3` | W1 UX follow-up (R-5a-106): the HR-facts editor's retry and status lines (`3874a4b1`; Step 5a c2-c5 `aee616ec`, `412363bb`, `70c6f46f`, `00614327`); five review cycles (R-5a-107..R-5a-111); final Codex APPROVED-WITH-WARNINGS, Fable APPROVED; residuals to TASK-15090 (R-5a-114); 5α PASS; GATE: tsc, lint, typecheck:e2e, build 0, vitest 1500 / 1500 |
| TASK-15090 | DONE | `a7f0c2a9` | W1 fallout (R-5a-114), `ux`: the planned retry keeps HR's entries (`4182e2d7`; Step 5a c2-c5 `5e15b87b`, `f2e8fa8e`, `79ef0969`, `43f887ff`); five review cycles (R-5a-115..R-5a-119); a person switch clears everything of the previous person (Fable c3 NOTE 4, reproduced); final Codex APPROVED-WITH-WARNINGS, Fable APPROVED; the midnight behaviour registered QUAL-BF-015 (R-5a-121); 5α PASS; GATE: tsc, lint, typecheck:e2e, build 0, vitest 1530 / 1530 |
| TASK-15020 | DONE | `84ef9c74` | W2a: the draw fingerprint for worlds 47 and 45, with the generator's tail draw and the invariant culture (`16e9a68c`; Step 5a c2 `3623b177`, `76d558f2`); both lenses APPROVED at c2 (R-5a-110, R-5a-112); 5α PASS (R-5a-113); merged after CI-W1 green; GATE: build 0/146, Unit 2067, DemoSeed 182, Regression 186 |
| TASK-15021 | DONE | `c374084b` | W2a: `DanishCalendar` (one holiday authority, keyed by date), `MonthNorm`, `PlannedHours` (R-D36); `SupplementRule` on the calendar; `DanishPublicHolidays` retired (`e08b357d`; Step 5a c2 `a022e9b6`) |
| TASK-15021-T | DONE | `c374084b` | W2a paired pass (`00d2c0d2`; c2 `7c5a8e4c`): AC-2.1's month norms, the calendar, every R-D36/R-D38 value and refusal, 2028, the two F supplement facts; M-21, M-22, L-1..L-12; stack GATE: build 0/146, Unit 2114, DemoSeed 182, Regression 186 |
| TASK-15023 | DONE | `b35232aa` | W2a: the send check reads `DanishCalendar`; a whole paid `GIVEN_TO_ALL` custom of the day's in-force organisation and agreement counts as covered (R-D30); the `danish_public_holidays` table dropped (DV-5); two shortcuts registered QUAL-BF-016, QUAL-BF-017 (`86109beb`) |
| TASK-15023-T | DONE | `b35232aa` | W2a paired pass (`d4fc78ca`; c2 `d772d977`): 24 Docker facts (AC-2.21, CI-pending), the eight helpers on the calendar, `CalendarAssert`, mutations L-1..L-8 for CI-M2; stack GATE: local PostgreSQL apply, build 0/146, Unit 2114, DemoSeed 182, Regression 186 |
| TASK-15022 | DONE | `c7d64063` | W2a, the DemoSeed task: the demo list on `DanishCalendar`; no work on a whole paid given-to-all custom; a pure draw-free move pass (the six moves equal trace N-B, BC-1); the seed regenerated (three note blocks); R-D29/R-D32 remarks true (`3bf50b7d`) |
| TASK-15022-T | DONE | `c7d64063` | W2a paired pass (`0c48eec1`): AC-2.19's move log and move-pass facts, the demo holiday tests re-pointed at the send check, the legacy golden re-captured (three note blocks); M-17, M-18, L-1..L-4; stack GATE: local PostgreSQL apply, build 0/146, Unit 2114, DemoSeed 202, Regression 186 |
| TASK-15080 | DONE | — (report only) | P-4's independent oracle: the six APPROVED demo months' figures by hand, independent of any system output (`.claude/plans/s150/reports/TASK-15080-c2-report.md`); Step 5a c1 Fable BLOCKED (OK version of two June months), c2 Codex APPROVED, Fable APPROVED-WITH-WARNINGS (wording, corrected in the O-13 copy, R-5a-126) |
| TASK-15030 | DONE | `be158184` | W2b, the monthly core (`ae6127fd`, `eb7cfb7a`): the month norm (7.4 h × working days × fraction, weekday søgnehelligdage out); every hour above it flex, for all agreements; no overtime, merarbejde or supplement line (`SettleWeek` and `CalculateSupplements` deleted); paid absence credited at `PlannedHours`; paid `GIVEN_TO_ALL` customs credited first via the new `CustomaryDayHours` (part days × fraction, R-D46); off-scheme days out of flex; marker `monthly-norm-v1`; refusals 400. Shortcuts QUAL-BF-018, -019 and -020 (the last added at merge, R-5a-127); `IsHoliday` measured, F15 |
| TASK-15030-T | DONE | `be158184` | W2b paired pass (`eccbcd5f`; c2 `2c7db3d8`, `11014bb6`; c3 `01c6c086`): `MonthlyCoreTests` and `MonthlyCoreRouteTests` from the spec; the 34 weekly facts re-pinned or retired (R-D47) and the 14 Docker facts re-pinned (R-D48, CI-pending, listed for CI-W2); RP8c (v4 refused by name); M-43 and L-1..L-8 red. Step 5a: c1 both APPROVED-WITH-WARNINGS (R-5a-127), c2 both APPROVED-WITH-WARNINGS (R-5a-128), c3 Fable APPROVED and Codex APPROVED-WITH-WARNINGS on the report (R-5a-129); 5α PASS. Merge GATE: build 0 / 146, Unit 2163, DemoSeed 202, Regression non-Docker 205, the four docs gates, GOLDEN-CHECK |
| TASK-15031 | DONE | `5796fb1b` | W2b, flex settled stretch by stretch (`8151e7a6`): settle, then the institution's plus cap (forfeit, or 1:1 `FLEX_PAYOUT` lines under `PAY_1_1`; `NO_CAP_CONFIGURED` without one), then the exit (`LEAVER` at the cutoff, before `LEFT_SCHEME`), closing the balance to 0 (a positive balance forfeited, a negative one a deficit, never deducted); the minus-cap breach read once at month end (R-D46); the daily credit cap; the identity by construction; `MaxFlexBalance` no longer read, the central clamp and automatic payout retired; R-D50: the cutoff kept, now deciding `LEAVER`; nine optional response members and `FlexExit` |
| TASK-15031-T | DONE | `5796fb1b` | W2b paired pass (`e3af85f7`, `2ae38201`; c2 `58368568`; c3 `20753f07`): the identity over 24 hand-worked fixtures; `SchemeExitTests` and `FlexCapTests` from the spec; the 22 compile errors and 9 failures re-pinned or retired; the cutoff-helper audit; 7 Docker facts re-pinned (CI-pending, for CI-W2) incl. AC-C1k on its own 35 h override (A 168.80, B 160.00); M-23, M-24, L-1..L-16 red. Step 5a: c1 both APPROVED-WITH-WARNINGS (R-5a-130), c2 both BLOCKED on AC-C1k's Friday create (R-5a-131), c3 both APPROVED; 5α PASS. Merge GATE: build 0 / 145, Unit 2223, DemoSeed 202, Regression non-Docker 213, the four docs gates, GOLDEN-CHECK |
| TASK-15040 | DONE | `9179a48c` | W2c, the flex record (`bd8c4a0c`; c2 `71aa7244`): `payroll_export_records` gains nine nullable flex columns (cap state, removed hours, exit kind/date/forfeited/deficit, minus-cap breach, daily-cap excess, membership stretches); the paired CHECK refuses every shape the engine cannot produce (REF:187 tightened by R-5a-132: both hours required, the exit date in the month, `OFF_SCHEME` zeros, no breach on a `LEAVER` or last-day exit, the stretches text's format by regex); five `>= 0` column CHECKs; `flex_above_cap_action IN ('FORFEIT', 'PAY_1_1')`; the export and correction events and `PeriodCalculationResult` gain ten optional members (after-values only on the correction, R-D53); opens the R-D53 window |
| TASK-15040-T | DONE | `9179a48c` | W2c paired pass (`9a01175e`; c2 `8c2bb4cd`): `PayrollExportRecordCheckTests` and `ProfileFlexAboveCapActionCheckTests` from the spec (Docker, CI-pending; 92 SQL rows proven on a throwaway cluster); the harness copy, `FlexLedgerSeed`/`FlexLedgerFill` and the balances schema facts repaired; G1 re-captured (the two export events only); old payloads read; M-25 and the c2 clause mutations red. Step 5a: c1 both APPROVED-WITH-WARNINGS (R-5a-132), c2 Fable APPROVED, Codex APPROVED-WITH-WARNINGS (R-5a-133); 5α PASS by R-5a-134. Merge GATE: build 0 / 145, Unit 2225, DemoSeed 202, Regression non-Docker 219, `init.sql` twice and the demo seed on local PostgreSQL, the four docs gates, GOLDEN-CHECK (G1 only) |
| TASK-15041 | DONE | `a396391d` | W2c retirement stack (`7fe6e3cd`; c2 `d57338fd`): the three flex caps nobody agreed (central, position-override, legacy profile) leave the model, compiled configs, `init.sql` and seeds, repositories, API and validators; the role override loses its two retired members; the legacy migrator drops `MaxFlexBalance` by its own constant as `DROPPED_INFORMATIONAL` (R-D53 Ruling 4) and its assertion 4 now checks only its own rows (R-5a-135); the writer and validator accept `PAY_1_1`; a daily credit cap below 7.40 h is refused (`BELOW_FULL_DAY_NORM`, R-D54/R-D59) |
| TASK-15041-T | DONE | `a396391d` | W2c paired pass (`2a7f19f9`, `b5cd3e18`; c2 `70df8d1e`): the migrator, `PAY_1_1` and the floor pinned; old payloads read and are never re-written; G1 and G4 re-captured; the hollow tests TASK-15041's deletions left repaired (incl. five position-override facts re-pinned on `WeeklyNormHours`, each proven red; R-5a-135); a red-first migrator fact; M-30 and L/T mutations red, the Docker ones on a local PostgreSQL 16 |
| TASK-15045 | DONE | `a396391d` | W2c, the DemoSeed task (`049f7a9e`): the demo seed stops writing the retired column and is regenerated (loads again); the legacy golden re-captured; the draw fingerprint unchanged; generator dates culture-invariant (`GeneratorCultureTests`, red on the base under th-TH); the move-pass label; `Fill`'s rule required |
| TASK-15042 | DONE | `a396391d` | W2c, the editors (`57cb75d2`; c2 `edf06d24`; on REGEN `d9ffc34e`): the cap fields leave the three editors and the history; the profile editor's `PAY_1_1` option ("Udbetales 1:1 efter aftale"); the `BELOW_FULL_DAY_NORM` sentence; the profile-settings note now says pay reads them; vitest 1532. Stack: Step 5a c1 both APPROVED-WITH-WARNINGS (R-5a-135), c2 Fable APPROVED, Codex APPROVED-WITH-WARNINGS (R-5a-136); 5α PASS by R-5a-137. Merge GATE: build 0 / 145, Unit 2226, DemoSeed 203, Regression non-Docker 219, vitest 1532, `init.sql` twice and the demo seed on local PostgreSQL, the four docs gates, GOLDEN-CHECK (G1, G4, the legacy golden, the seed) |
| TASK-15043 | DONE | `468929b0` | W2c, the recording (`a32d81a4`; c2 `a88ace3e`): payroll sends the engine the frozen customs (the vocabulary check first), each piece's flex membership and the day after; records the engine's flex outcome in the nine columns, in the same statement as the balances, and on both events (DV-3); a wholly off month a ledger record (`OFF_SCHEME` 0 → 0); the leaver's exit at the frozen cutoff; `FLEX_PAYOUT` lines under the segment holding their date; the stretches cut from the frozen timeline by the pure `FlexMembershipStretches.Cut` (R-D58); the same-hash re-export compares the recorded flex outcome too (R-5a-139) |
| TASK-15043-T | DONE | `468929b0` | W2c paired pass, on Opus by R-5a-138 (`570fb595`, `dc19caf4`, `d8685eae`, `cb4bd76b`, `225ac6fa`; c2 `a202af1a`, `d99a6546`, `16668329`): the stub engines answer like the real one (`StubFlexSettlement`, self-checked identity), closing the R-D53 window; AC-2.2, AC-2.5 to AC-2.9, AC-2.12 as Docker facts by hand values; the re-export compare red-first; the builder and request facts; M-41, M-29 and the L-series red; four leaver facts re-pinned to closing 0 (R-D50). Stack: Step 5a c1 Codex BLOCKED, Fable APPROVED-WITH-WARNINGS (R-5a-139); c2 both APPROVED (R-5a-140); 5α PASS. Merge GATE: build 0 / 145, Unit 2247, DemoSeed 203, Regression non-Docker 220, `init.sql` twice and the demo seed on local PostgreSQL, the four docs gates, GOLDEN-CHECK silent |
| TASK-15044 | DONE | `370f1b9a` | W2c, the stale-month refusal (`588cc5a0`; R-5a-141 `2ab5ccec`): the walk compares every recorded month's membership stretches, S included, with today's history cut to that month's days and the day after, before the link, and names the earliest that differs `payroll-prior-month-stale` (C3-R1); no-employed-day, raw and unrecorded months skipped; admission's timeline built from the rows it holds and carried on the opening into the recheck on both routes; a ledger start that appeared since admission answers `payroll-ledger-changed`; the body fixed and value-free; the links-only `Derive` internal, for tests only |
| TASK-15044-T | DONE | `370f1b9a` | W2c paired pass, on Opus by R-5a-138 (`efde53b6`, `6bc4ad77`, `80c4265a`, `3c9c5cc4`, `d40909df`): the fifteen reds repaired (the seeds carry their month's stretches); `StaleMonthComparisonTests` (12 Unit) and `StaleMonthWalkTests` (14 Docker: AC-2.10, AC-2.11, REF:301-308, R4, R5, the R5 trace, both R-5a-139 carries); M-26 (`InteriorOld`), M-27, M-28 and M-42 unique reds and L-1 to L-8 on a local cluster. Stack: Step 5a c1 both APPROVED (R-5a-141); 5α PASS. Merge GATE: see the merge record |
| TASK-15050 | DONE | `a435935f` | W2d, the Backend counts a day as pay does (`f19b55ee`; R-5a-142 `ad2ab6b5`; R-5a-144 `15e583f2`): the month read serves `days[]` (planned hours, closure, the custom of the day, its hours unclipped, flex membership in one range read, the day's daily flex credit cap) and each absence row's `creditedHours`; `MonthNorm.ForDay` / `PlannedHours.ForDay` on each day's own dated record; the custom of the day credited first (`CustomOfTheDay`); the day bound keeps its stored-hours check and refuses what `DayAllocation` would clip; the parity remarks name the employment window; REGENs `d1c709ff`, `68e6a3bf`; Step 5a Codex c1 BLOCKED → c2, c3 APPROVED, Fable c1-c5 (R-5a-142 … R-5a-150) APPROVED; 5α PASS (R-5a-148); merge items `6084a369` (F12); GATE: build 0 / 145, Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220, docs gates 4/4, GOLDEN-CHECK silent |
| TASK-15050-T | DONE | `a435935f` | W2d paired pass, on Opus by R-5a-138 (`3dbd315d`, `5158274d`, `c60a41d2`; R-D65 `2d4e56be`; R-5a-142 `f603ee22`; R-5a-144 `1ac4b35b`, `497cc357`, `f980acd8`; R-5a-148 `43ac757b`; R-5a-149 `a0b83606`): screen = payroll pinned (`ScreenParityTests`, the shared table's W2d, norm and cap rows read by both C# lanes and vitest), `SkemaDayAsPayCountsItTests` (19 Docker, CI-pending; local clusters green), the team-overview fallback re-pinned from the spec, `CustomOfTheDayParityTests` (210 + 1: the Backend's custom of the day equals the engine's for every kind, mode, part, basis, day and fraction); mutations 15050-T/L-1 … L-21 red |
| TASK-15052 | DONE | `a435935f` | W2d, the screens count a day as pay does, on Opus by R-5a-138 (`49c32dd8` … `a3fdcc52`; R-5a-144 `ec04d25b`, `1832af1b`, `82fb5e40`, `eddc2932`, `f41b009c`, `9965d073`; R-5a-146 `14afb835`, `a0a60c41`, `e3743091`; R-5a-147 `7259aafb`): `computeDayDiff` (the custom first from live work, an empty closure day −norm, an empty custom that fills the day shown, the daily flex cap on flex days, one flex total over on-scheme days); the custom's row; "ikke flex" and "Ikke på flexordning"; the saved-row mark ("medregnet", both directions); the flag and the 422 alert on the save's room and allocation; the day panel on the grid's arithmetic; the e2e journey past holidays; GATE: tsc, lint, typecheck:e2e, build 0, vitest 1595 / 1595 |
| TASK-15051 | DONE | `f97432fd` | W2d, the customs writer and the send, on Opus (`9a984ca9`, the first agent's WIP kept; `cc602a52`): every customary-day write (create, withdraw, reinstate, void) takes the covered employees' `employee-` locks and re-derives quota use on exactly the days whose custom of the day changes (payroll's precedence in the in-force state, the employment window; QUAL-BF-013 closed), with the worklist listing the same set and QUAL-289's skip report then date prediction; RQ-g in both directions (a clock-time custom needs its office-hours windows; the profile PUT cannot remove one an active custom needs); the send covers a whole-day closure day and a day a given-to-all paid custom fills (RQ-h, W2d-8, C-1) through `CustomOfTheDay`; R-5a-85 closed by the lock order; Step 5a Fable c1 APPROVED-WITH-WARNINGS, c2, c3 APPROVED; Codex c1 APPROVED-WITH-WARNINGS (two WARNINGs refuted for reachability by a trace), c2, c3 APPROVED (R-5a-151 … R-5a-153); 5α PASS, three FLAGs accepted; merge items `bc450a65` (F14 registered with its numeric trigger; QUAL-BF-017 restated); GATE: build 0 / 145, Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220, docs gates 4/4, GOLDEN-CHECK silent, eslint and tsc on the edited frontend file |
| TASK-15051-T | DONE | `f97432fd` | W2d paired pass, on Sonnet (`4fd5868e` … `ecfeebe3`; R-5a-151 `33318e20`, `d0fd36e8`, `3e6d8c21`, `7c50ba69`; R-5a-152 `7e840929`, `5bf1c3fd`): the custom over a vacation recounted, withdrawn, reinstated and voided (AC-2.13); replay after live edits reproduces the month (AC-2.14, M-39); RQ-g's 13 facts; the send's closure-day and filling-custom facts; the employee-lock race (kind F); QUAL-289's two triggers; the narrowing, outranked-booking and transfer facts; three reds re-pinned from the spec. 43 new Docker facts, CI-pending (local PostgreSQL 16 clusters green; F facts red on the base); mutations 15051-T/L-1 … L-12 red as recorded, M-39 for CI-M2 (four expected reds) |
| TASK-15054 | DONE | `1f91306d` | W2d, the flex screens read the month's recorded outcome, on Opus (`83b94355`; R-5a-154 comment fix `3232ee3f`, Orchestrator): the balance summary and the team overview serve the latest recorded month's flex outcome as one nested `flexOutcome` (`FlexOutcomeInfo`: the cap state, the hours removed at the cap, the last exit's kind and date with the sums over every exit, the minus-cap breach with null and 0 distinct, the daily-cap excess); one query, ledger rows only, so the outcome is always the balance's own month; withheld on the team overview exactly as the balance (OQ-5); a `LEAVER` exit date blanked inside the query (W2d-14); no scope check changed (R11 section); the `(2h1)` remark and log line made true; Step 5a Fable c1 APPROVED-WITH-WARNINGS, c2 APPROVED (R-5a-154, R-5a-155; no Codex row, PLAN :466); 5α PASS; merge items `8b80c56b`; GATE: build 0 / 145, Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220, docs gates 4/4, GOLDEN-CHECK silent; REGEN `93741633` (openapi.json +82; `api-types.ts` by TASK-15053) |
| TASK-15054-T | DONE | `1f91306d` | W2d paired pass, on Sonnet (`384b7cb5`; R-5a-154 `b5f6ebb9`): `FlexOutcomeSummaryTests` (10: each cap state, `WITHIN_CAP` with removed hours, the exits with the `LEAVER` date null, the breach's null and 0, no record), the team overview's recorded, withheld and none states and its per-row `LEAVER` null, the R11 refusals (the summary's three 403s on a real out-of-scope leader, the overview's Employee 403 and a non-approver's missing row), HR reading an unsent month (W2d-11), a populated `flexOutcome` through both spec-runtime matchers (live after the REGEN, proven in a probe), the key-set re-pin; 23 Docker facts, CI-pending (local clusters green; F facts red on the base); mutations 15054-T/L-1 … L-4 red |
| TASK-15053 | DONE | `495705c8` | W2d, the flex screens say why a balance moved, the last W2d task (`39c5fbf0` … `f7997a61`; R-5a-156 `5512e285`, `18431d82`): the balance card and the team overview's expanded row show the recorded month's outcome in Danish ("Fjernet ved flexgrænsen: X t" whenever removed hours show, whatever the state; "Ingen flexgrænse" only with no cap and nothing removed; a leaver by month, never the day; a scheme exit with its date; the exit sums, the breach and the daily excess when they show; nothing on a withheld, none or malformed row); HR's off-scheme warning, compared with the membership on the form's date, with the settlement, the latest settled balance, the payroll consequence keyed on the last day on the scheme, and "you can still save", announced as a live region, failing softly; the HR-facts note rewritten; the leaver list's settlement note; the card's norm relabelled "Dagsnorm ultimo" (C-1); Step 5a Fable c1 APPROVED-WITH-WARNINGS, c2 APPROVED (R-5a-156, R-5a-157; no Codex row); 5α PASS; merge items (the failed re-read clears the form-date membership; three comments); GATE: tsc, lint, typecheck:e2e, build, vitest |
| TASK-15060 | DONE | `d290595e` | W2e, the manager's flex-cap exception writer, on Opus (`d0883701` … `1ca3cb07`; R-5a-158 fix c1 `df87a125`, `ed651edd`; REGENs `bdd79c33`, `e1bf60ee`, Orchestrator): `flex_cap_exceptions` (ACTIVE / REVOKED, `HR_SCOPE` / `MANAGER_PATH`, one ACTIVE per person and month, table-level CHECKs), three `LeaderOrAbove` routes under `/api/flex-cap-exceptions/{employeeId}` (read, grant, revoke), a missing actor id refused first, the self check next for every role, the authority held to the commit under the pay-inputs, tree and unit-org locks, `FlexCapExceptionChanged` audited, `FLEX_CAP_EXCEPTION_CHANGE` worklist rows for a month already sent to payroll, `EXCEPTION` admitted in the record and the served outcome. Step 5a two cycles (R-5a-158, R-5a-162; Fable, Codex, security consult), 5α PASS; merge items `070b32ad`. |
| TASK-15060-T | DONE | `d290595e` | W2e paired pass, on Sonnet (`099bad5f` … `9060cb21`; fix c1 `7603da05`, `75867cfa`, `3d2627c2`): the writer's Docker facts (58 `FlexCapException` facts green on a local PostgreSQL 16 cluster; CI-pending), the lock census 23 / 3, the role floor, the read's self check, the audit organisation, the refusal body shape, a switched-off person, nine look-alike-id rows (all refused), the missing id, the three operations through the spec-runtime matcher; mutations L-1 to L-25 (no L-6). |
| TASK-15091 | DONE | `d046e348` | W2e, the engine half of the exception, on Opus (`8a989e8c`, `26bca01b`): `TimelinePieceRequest.FlexCapException`, honoured at the month-end cap test only (OQ-W2e-1 = (b)): removes nothing, `EXCEPTION` where hours would have been removed, a test before an exit unchanged; a period whose pieces disagree by meaning refused; no member = today, marker `monthly-norm-v1`. Step 5a three cycles (R-5a-159, R-5a-161, R-5a-163; Fable, Codex legal rule logic), 5α PASS; merge items `50b7eb4d`. |
| TASK-15091-T | DONE | `d046e348` | W2e paired pass, on Sonnet (`99903782`, `cc124cc4`; fix c1 `fbe6d459`; fix c2 `6157f084`): `FlexCapExceptionRuleTests` (35 cases), an explicit exit flag on `FlexCases` (13 of 25 fixtures) with a zero-balance leaver, null kept distinct from 0, field-by-field null/false checks; mutations L-1 to L-14 and M1-M5. |
| TASK-15062 | DONE | `3845e354` | W2e, the manager's exception screen, on Sonnet (`14712bde` gen:api, `53dfa06a`, `1083d6c7`; fix c1 `eb89bac0`, `30d16c64`; fix c2 `f6544985`, `390e6ef4`): the grant and revoke action in the team overview's expanded row, offered on a month the employee has submitted (R-5a-160 item 1, Orchestrator ruling told to the owner; HR's screen TASK-15095 reaches any month), a Danish confirm step (the settlement at an exit unchanged; the 1:1 sentence), 409 texts keyed on the action, `If-Match` on revoke, a silent re-read after every write, Escape closing only a dialog; the `EXCEPTION` line on the balance card and team overview; the worklist label. Step 5a three cycles (R-5a-160, R-5a-164, R-5a-165), 5α PASS; merge items `694ffba9` (the lint guard; QUAL-293). |
| TASK-15095 | DONE | `3e902309` | W2e, HR's exception screen (OQ-W2e-2 = (a)), on Sonnet (`cca36c99`, `7d192b81`, `54b642a0`; fix c1 `190cde2c`, `06444dcb`, `684590d9`; fix c2 `1d148111`, `887a236d`; fix c3 `8466c19e`): a "Flexgrænse" section in HR's person drawer hosting TASK-15062's component with a month stepper reaching any month (carry C-1); the shared `Drawer.tsx` ignores an Escape already handled or from inside a nested dialog (the toast race, found by the T facts and fixed); the removal panel `DangerSection.tsx` handles its own Escape. Brief by the planner; R-D81. Step 5a three cycles (R-5a-166 to R-5a-169), 5α PASS; merge item `6aa8dfcb`. |
| TASK-15061 | DONE | `aae8c476` | W2e, pay honours the exception, on Opus (`4d7b5292`, `2d73c345`, `90b71447`, `69c646b8`): `IFlexCapExceptionReader` and `PostgresFlexCapExceptionReader` (one read-only EXISTS over an ACTIVE row for the person and month); `FrozenPiece.FlexCapException`, true or omitted (never false), on every employed segment's piece of the month; `flexCapException` sent to the engine, left out when absent; the pay-inputs recheck catches a grant or revoke between calculation and recording, on export and on correction. Step 5a two cycles (R-5a-170, R-5a-171; Codex payroll export and corrections, Fable), 5α PASS; merge items `12081f11` (ADR-016 D10's S150 note, AC-2.20, G4 314). |
| TASK-15061-T | DONE | `aae8c476` | W2e paired pass, on Sonnet (`a816649d`, `41d945c8`, `f9386540`, `17232f99`; fix c1 `0064a0cf`): 5 unit freeze facts and 7 Docker facts (`FlexCapExceptionRecheckTests` 4, `FlexCapExceptionPayTests` 3; green on a local PostgreSQL 16 cluster, then on CI-W2); the 101 fixture reds green again with a declared fake reader; the ten full-schema classes on the production reader; G1/G4 re-captured (R-D82); the end-to-end red observed under L-6; mutations L-1 to L-6. |
| TASK-15096 | DONE | `38018fd1` | CI-W2 fallout (R-D83), Orchestrator under the Small Tasks Exception (`6307644c`): `DatedQuotaAnchorTests.DistinctWeekdays` skips Danish public holidays (`DanishCalendar.IsWorkingDay`), because since TASK-15050 a vacation on a weekday holiday is refused (RQ-f) and R6a / R6e's May 2026 band holds Ascension Day. Test-only; no assertion changes. Locally 7 / 7 with the fix, CI's exact red without it. Step 5a two cycles (R-5a-172, R-5a-173; Codex, Fable APPROVED), 5α PASS with a FLAG (the exception's line count). |
| TASK-15097 | DONE | `38018fd1` | Codex's 5a NOTE on TASK-15096 (R-D84), Orchestrator under the Small Tasks Exception (`4446b112`): the live-clock child's-sick fact in `SkemaEntitlementEligibilityGuardTests` steps to the next working day, holidays included, so a run on Friday 25 December 2026 or Friday 1 January 2027 cannot fail it. Merge item: two stale comment phrases (R-5a-173 item 1). |
| TASK-15094 | DONE | `8645f8e2` (planning files only, after CI-M2's read-off) | CI-M2's mutation set (R-D85), `test-qa` on Sonnet, the plan's reserved test fallout id; worktree `cim2-15094` on `s150-15094` at `d52c7d71`. 41 mutations and M-38's reading are re-made as patches at the green sha, each observed in Unit, non-Docker and on a local PostgreSQL 16 cluster, with `EXPECTED.md` and `INTERACTIONS.md` for the partition. No product or test change. **Stopped by the Orchestrator** when C: reached 90 MB free: all 43 patches made (one extra, `15011-T_L-30r`), each applying at `d52c7d71` with no offset; only M-16, M-19 and M-38 observed. See "TASK-15094 stopped for disk". **Resumed 2026-12-16** by a fresh `test-qa` agent (the owner's go), on a rebuilt cluster, with script guards for disk and cluster. The owner stopped that agent the same day; its queue ran on unattended and finished at 15:31, all 43 observed. M-39 and M-25 were re-run alone after a double queue. M-30 and 14 of the 15011-T runs proved noisy under the local reuse shim and are redone overnight on fresh databases. See "TASK-15094's queue, the double queue and the reuse noise". |
| TASK-15073 | DONE | `fd836574` | W3, `rule-engine` (`e104631f`): `NORM_CHECK_37H` reports the calendar month's norm (`MonthNorm`, søgnehelligdage out; April 2026 140.60 h); `NORM_CHECK_MULTIWEEK`, the multi-week mode, the reported norm period and the governing-day lookup retired; the core renamed `MonthlyTimelineCore` (W3-1); registry 16. No pay line moves; marker `monthly-norm-v1` kept (W3-8). Merge items: two engine remarks, `ROADMAP.md`, an ADR-016 footnote, QUAL-BF-018's file cell |
| TASK-15073-T | DONE | `fd836574` | W3 paired pass, `test-qa` on Sonnet (`c1d9b426`, `c1cfc2dc`; fix c1 `f5c23ac6`, c2 `cdbf9da0`, c3 `0ed1fd0a`): eight `MonthNorm_*` facts plus the June weekly-hours change and the norm-id facts; WP9 re-pinned on the production lookup and run on a local PostgreSQL 16 cluster with per-part lines and amounts; M-35, L-1..L-6 observed. Step 5a four cycles (R-5a-174..176; Fable BLOCKED c1 → APPROVED c3/c4; Codex APPROVED c1, c2, c4) |
| TASK-15070 | DONE | `afff4e98` | W3, `payroll-integration` (`bcf9deca`): payroll stops settling by the week (F1's pay path). A new calculation reads from the day before the month and pays only its own days (W3-6); the mid-week agreement-change refusal, "approve last month first" with its approval reader (W3-3), Do 7 and the Sunday half of Q7 (b) (W3-7) retire; `CalculationResult.NormPeriodWeeks` goes; the ledger's months-in-order refusal stays; no marker bump (W3-8). Merge items: three `src` remarks; ADR-016, -034, -039, -040, -043; the audit catalog; HRP-024 retired, HRP-003 noted, QUAL-213 closed |
| TASK-15070-T | DONE | `afff4e98` | W3 paired pass, `test-qa` on Sonnet (`a2727e0b`, `a0d70563`; fix c1 `1fa506e7`, c2 `978cd45e`): `PayrollF1RetiredTests` (1a, 1b), `CalculationResultRetiredMemberTests`, Do 7's re-pin at service and host level, the W3-8 replay fact (exactly one 30 September entry on replay), SP2; 13 Docker and 17 Unit facts re-pinned, the retired ones each with a reason; the recorder race fixed; Docker classes green on a local PostgreSQL 16 cluster (CI-pending). Step 5a three cycles (R-5a-177, -178; Fable APPROVED-WITH-WARNINGS c1, c2 → APPROVED c3; Codex APPROVED c1, c3) |
| TASK-15071 | DONE | `6a7a7b8c` | W3, `backend-infrastructure` (`952174d9`): HR's follow-up list leaves the weekly settlement. Every exported-month reach returns to the change's own dates (`SettlingMondayAfter` goes); the reopen hook and `PRIOR_MONTH_REOPENED` retire (HRP-001b); the `QUAL-209` block id and its week test retire, the empty mechanism staying until TASK-15092 (R-D91); the Monday rule leaves `HasOvertime`, `HasMerarbejde` and `NormModel` (QUAL-BF-007 narrowed); the hook's `worklistRepo` parameter removed (declared, ratified). Closes the two windows recorded at `afff4e98` |
| TASK-15071-T | DONE | `6a7a7b8c` | W3 paired pass, `test-qa` on Sonnet (`a6b55408`; fix c1 `6ecf5c88`, c2 `aead15db`, c3 `498a1b44`): AC-3.5 named clause by clause; the block-only facts retired with their reason (listed for TASK-15092-T), the others re-pinned on an unblocked row; `ReopenFlagsNextMonthTests` renamed `ReopenWritesNoWorklistRowTests`; the reopen facts on the reachable ledger-start state, with whole-row export snapshots; the July-only start date pinned ("nothing listed"); `TransferHandOffTests`' control retired (the W3c planner's find); Docker classes green on a local PostgreSQL 16 cluster (CI-pending). Step 5a four cycles (R-5a-179, -180, -181; Fable and Codex APPROVED-WITH-WARNINGS c1–c3 → APPROVED c4) |
| TASK-15076 | DONE | `295cb04a` | W3, `rule-engine` (`2c537fba`, `3421c6e4`; fix c1 `53f37841`): the week calendar (`WeeklyContext`) deleted with its tests, last, once nothing called it (R1); `DayNorm.ForDay` (holiday-blind) deleted, `MonthNorm.ForDay` the only per-date norm; the core's redundant period-end guard deleted, and the remaining entry bound pinned (`Core_EntryAfterPeriodEnd_InACoveringPiece_IsNotCounted`, red under P1); widened by R-D99. Step 5a two cycles (R-5a-182; Fable and Codex APPROVED-WITH-WARNINGS c1 → APPROVED c2) |
| TASK-15072 | DONE | `004440c9` | W3, the field stack, `backend-infrastructure` (`57d851e8`): the week-based settings leave the code and `init.sql` (`NormPeriodWeeks` with its week set, `OvertimeThreshold50`/`100`), and AC's four seeded position overrides with them (they set only the 4-week period); the override keeps the weekly norm and its Monday rule; a request that still sends a removed member is accepted and the member ignored; the norm rule's seeded name "Monthly Norm Check" (R-D100). One merge with -T, TASK-15092 + -T, the REGEN and TASK-15075; Step 5a closed at cycle 4 (R-5a-183 … R-5a-185) |
| TASK-15072-T | DONE | `004440c9` | W3 paired pass, `test-qa` on Sonnet (`bbd1bb93`, `c9497bb6`, `08d4f3d7`; fix c1 `bac10e6b`, `586e8302`, `ea380088`; fix c2 `408a33e2`; fix c3 `d5edf71c`): the override facts re-pinned on overrides each test creates; the four former AC keys answer none; G1 and G4 re-captured (exactly the three keys gone); PIN-2 as set equality; SEC-033's two norm-period facts retired; the "2026" flake fixed; replay equivalence of a stored config carrying the dropped members (as stored and as an in-memory variant); unknown request members ignored (R-D101) |
| TASK-15092 | DONE | `004440c9` | W3, the field stack, `backend-infrastructure` (`d2f6382b`): HR's follow-up list loses its "recalculation blocked" mechanism (R-D91): the derivation, the resolve's 409, the block members of three records, the event's `BlockedBy` and its audit line, and `resolution_blocked_by` with its four-column pairing check (three columns in both places of `init.sql`); `init.sql:168`'s rule count (R-D102) |
| TASK-15092-T | DONE | `004440c9` | W3 paired pass, `test-qa` on Sonnet (`0b00a278`, `5f7d3bb8`, `22649c30`): AC-3.7 clause by clause (exact member sets, every trigger kind resolvable, an unknown stored kind reads and resolves, the column gone and a resolved row needs no stamp); the three role-gate guards keep every 403; the retired-member fact; G1's second capture; `WorklistResidualBlockTests` retired (R-D103) |
| TASK-15075 | DONE | `004440c9` | W3, the field stack, `ux` on Sonnet (`e49b6abf`, `f961a193`; fix c1 `8a52afd9`, its source hunk in `586e8302`): the editor, the override page and the profile list lose the retired fields; the worklist loses the reopened label and the blocked notice; the resolve's two 409s told apart (SEC-062's drift sentence) and shown as toasts that survive the reload; the dead `WeeklyCalculationResult` deleted; vitest 1677 (R-D104) |
| TASK-15098 | DONE | `e7b22442` | W3, `backend-infrastructure` on Opus (`e3bc1121`; follow-up `f13cd537`): an agreement-config draft save changes no setting it does not carry (R-D105, R-D106 design A): the request merged over the stored draft read under its lock; the compliance members and the description kept when left out; the governance members and the key always the stored row's; the audit rows record the stored row (38 settings); a save naming another key refused 409 (SEC-034's rule); the visibility request's `isHidden` required (a found defect fixed in the sprint). QUAL-294 FIXED. Step 5a closed at cycle 2 (R-5a-186) |
| TASK-15098-T | DONE | `e7b22442` | W3 paired pass, `test-qa` on Sonnet (`5ee2d1c1`; fix c1 `332becf5`): AC-3.9 (`AgreementConfigSaveKeepsMembersTests`: the ten seeded configs cloned, saved and published equal their source in every other column, red on the parent with exactly HK's and PROSA's two settings × OK24/OK26; the null/absent/empty rules; the audit rows; the key refusal; a stale save 412 with nothing written); the two consumers (a 9-hour rest still a WARNING, HK's compensation choice still accepted); the visibility fact; two stale remarks fixed (R-D108) |
| TASK-15099 | DONE | `e7b22442` | W3, `ux` on Sonnet (`286bd1de`): the agreement editor's key fields read-only on an existing draft (OQ-98-1 = (a)), editable on a new one; `gen:api` (two schemas); the save-request test's remark; vitest 1679 (R-D109) |
| TASK-15074 | DONE | `2e82828e` | W3, `backend-infrastructure` on Opus (`dc5a27d3`; Orchestrator `b20db8ce`, `275454db`): the Orchestrator's weekly pipeline retires (cut 6 not taken): the pipeline, its registration and the control loop's branch deleted; the task type refused 403 by name before any task record is stored; a stored task of the type reads for a GlobalAdmin, 404 otherwise; seven remarks made true; the dead compose settings (`ServiceUrls__Backend`, `ServiceUrls__Orchestrator`) removed and the backend's rule-engine dependency declared. QUAL-262 narrows to two paths; QUAL-007, -060, -142 closed obsolete. Step 5a closed at cycle 2 (R-5a-187; no Codex row) |
| TASK-15074-T | DONE | `2e82828e` | W3 paired pass, `test-qa` on Sonnet (`b5a89c1b`; fix c1 `4ac9877c`): the refusal by name with the exact body (L-1 caught only by the body); the read of a stored retired-type task (404 / 200); a refused request stores nothing (`RefusedRetiredTaskType_StoresNoTaskRecord`, red under L-4); the smoke fact "refused by name" (Smoke 10); 8 facts retired with reasons; the false docstrings made true (R-D111) |
| TASK-15093 | DONE | `64da3c23` | W3, `rule-engine` on Opus (`fb443b93`; Orchestrator `80a08bb5`, `17af8131`, comment lines): the engine keeps one absence arithmetic (OQ-W3-2 = (b), R-D92): the absence route refuses a request without a configuration or time entries (ProfileConfig's sentence); the uncapped `AbsenceRule.Evaluate` overload and the stored-hours sums `GetNormCreditHours` / `GetNormReductionHours` deleted; tests deletion-only (W3c-4). No payslip moves (payroll sends both, entries as an empty list). QUAL-262 loses the absence path; QUAL-284 records one arithmetic. Step 5a closed at cycle 2 (R-5a-188) |
| TASK-15093-T | DONE | `64da3c23` | W3 paired pass, `test-qa` on Sonnet (`5e4cc951`; fix c1 `c12fd608`): every deleted fact back under its own name on the bounded arithmetic, hand-derived, each with its bound case; the reversal `EvaluateAbsence_RequestWithoutConfigOrEntries_Refused400FixedSentence`; the refusal matrix; the reflection fact (one `Evaluate`, no sum); the period filter (`Evaluate_AbsencesOutsideThePeriod_GiveNoLine`); mutations L-1 … L-12; the false remarks made true (R-D113, R-5a-188) |
| TASK-15100 | DONE | `dff25183` | W3 fallout (R-D115), `test-qa` on Sonnet (`ad907772`; fix c1 `e15df6f2`): the two `Performance/` publish facts re-pinned to the reach as ruled (900 = 300 × January to March; April 0, asserted first; per-month checks in both; the seed fed by `ExportedMonths`); proven locally (port 55661). Step 5a closed at cycle 2 (R-5a-190) |
| TASK-15081 | DONE | `16efd3d0` | W4, `test-qa` on Sonnet (`1203270f`; fix c1 `07aa2712`, `807a3635`): `PinWideningFixtureTests`, five hand-derived payroll months (AC-4.3, kind R): chained HK months, a leaver above a cap, a leaver with no cap (with a below-room absence), an institution with no cap, the QUAL-284 month with a vacation row; the answer, the record and its lines, the norm, the wage types, the exit and clip lists, the export event; mutations L-1 … L-9. Scenario 5's fact is `Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly`. Step 5a closed at cycle 2 (R-5a-189) |
| TASK-15082 | DONE | `eca17e1e` | W4, `test-qa` on Sonnet (`ddb8d5e1`, `171f3038`, `6d9f6103`; fix c1 `2912c7d3`; fix c2 `858554cd`; O-14 `682ecafa` by the Orchestrator): PIN-1's canonical text v2 (the nine flex columns and `result_norm`), the six hand-derived texts from TASK-15080's figures (frozen at O-14a), `PinOracleTests` (byte-strict, never skips), the reader by name and the norm join tested; the old goldens removed, then CI-W4's capture committed unchanged after the oracle passed (AC-4.2). Step 5a closed at cycle 3 behind the W4-3 wall (R-5a-191, R-5a-192) |
| TASK-15063 | CUT | — | `ON_REQUEST` customary days. Cut 3 was taken at plan draft 2, ahead of the cut order, because the feature is under-specified (Step 0b c1, R7). The writer refuses the value from W1 (TASK-15011). |
| TASK-15063-T | CUT | — | with TASK-15063 |
| TASK-15064 | CUT | — | with TASK-15063; TASK-15014 removes the option from the editor |

## Handoff (the Orchestrator rewrites this block at every gate)

| | |
|---|---|
| **As of** | 2026-12-20: **C-5, the sprint is closed.** The close run `50631446374` is green on all seven jobs with C-2's counts; the model-routing register's S150 row is in; the owner kept all four parts of the Ponytail trial; the teardown is done. |
| **Phase** | **Closed (C-5).** Nothing is owed. |
| **Pending gates** | None. The C-5 commit changes documents only; its push run is read at S151's open, as S149's C-5 run was at S150's. |
| **CI** | **The close run is green** (`50631446374` on the close commit `74087931`, all seven jobs, C-2's counts and test names). C-2: `50618476981` on K `bfd90fc4`. PR #106 was closed unmerged and `ci/s150-k` deleted before the master push. |
| **Worktrees** | The main checkout only; master is the only local branch (the 40 merged `s150-*` and `worktree-agent-*` branches were deleted at C-5). |
| **Next action** | **S151 opens with** payroll's `depends_on: rule-engine` (OQ-K-1), and the closed tag's mention at `CustomaryDayRederivationWorklistTests.cs:125` removed (§ C-5). **Then, by the owner's direction (2026-12-20, after the close): S151's theme is the test panel**, Part 1 (switch user): `.claude/plans/test-panel/REFINEMENT-test-panel.md`, r6, merged to master from `7031559b`. Its first step is R1, checking the refinement against S150's changes, before any plan is drafted (its Readiness line). Its owner rulings O-1 … O-3 stand. O-4's Opus review was a one-time thing for the refinement's own reviews on the other machine (owner, 2026-12-20), so S151 reviews on Fable as normal and owes no waiver file. |

## Refinement record (Step 4)

**r1** (2026-11-30, `planner`, Opus 5.5, at `5b557e1e`) was drafted from the two censuses, S148's build input (S1-1 … S1-11), ADR-043 and the Orchestrator's brief. It is `.claude/plans/s150/REFINEMENT-s150-stage1-r1.md` (256 lines), with its report `REFINEMENT-s150-stage1-r1-report.md` beside it.

**What r1 proposes, in plain words.** Six waves:
- **W0, QUAL-284 on today's weekly model.** No day's paid absence is credited above what the day is worth, and the quota use matches. The marker moves to `weekly-timeline-v4`, and the demo payslips must not move at all (a gate).
- **W1, the inputs plumbing.** The eighteen settings, the customary days and flex membership are frozen into each month's proof, and their writers join the pay-inputs lock and the worklist. Again no payslip moves (a gate).
- **W2, the model move.** The calendar split first, then the monthly norm, flex by default, the caps with forfeiture, the leaver, the customary and closure days, and an empty `SUPPLEMENT_CALC`. The marker becomes `monthly-norm-v1`.
- **W3, F1's retirement.** The weekly settlement machinery and the Orchestrator's weekly pipeline are retired.
- **W4, PIN-1.** Re-pinned at seeds 47 and 45, and widened by a hand-built fixture.
- **W5, records.**

A cut order names what goes first if the sprint cannot carry everything.

**The questions r1 leaves:**
- **Nine requirement questions (RQ-a … RQ-i), for the `adjudicator`:** the pay line, the quota side, the worked-hours source, the AC annual variants, care and senior days after a raised norm, absence on a fully credited day, the `FROM_TIME` fallback, an empty closure day, and a mid-month membership change.
- **One owner question (OQ-1):** whether to build the HR-entered opening flex balance (QUAL-225) now. The recommendation is to defer it.

**Census corrections the drafter verified:**
- **The profile route.** It already revalues quota use without a clip, so QUAL-284 also arises there.
- **A third flex cap.** AC department heads' 200 h position override reaches pay.
- **Holidays in the demo picker.** It does not skip public holidays.
- **Sick days.** They are credited at stored hours, so QUAL-284's register row is wrong to call them immune (a record correction).

**The Orchestrator's rulings on the drafter's three points (2026-11-30):**
- **(1) The central cap columns:** nullable and unread, or dropped. This departs from ADR-043 D6's wording ("nullable, seeded null"), so it goes to the `adjudicator` with the requirement questions. The Orchestrator leans to dropping them, because a column nobody reads that an editor still offers is QUAL-233's class of defect.
- **(2) The position override's 200 h cap retires with the central caps in S1-7.** D6's reasoning is that caps live only in the local profile, and that covers every central-level cap. No adjudication is needed.
- **(3) The manager's cap exception (HRP-029) and the 1:1 cash action are stage 1's.** ADR-043 D6's table and the build input's hand-offs place them there. Both are cuttable, the exception first.

**Cycle 1, both lenses: BLOCKED.**
- **Codex:** `.claude/reviews/S150-refinement-codex-c1.raw.md`. 2 BLOCKER, 3 WARNING, 1 NOTE (unproven).
- **Fable `reviewer`:** `.claude/reviews/S150-refinement-reviewer-c1.md`, `reviewed-by-model: claude-fable-5-2`. 1 BLOCKER, 12 WARNING, 6 NOTE (two of them unproven).

The two lenses agree on the largest point. **A person taken off the flex scheme becomes unpayable.** The month they are off records no balance. The ledger's months-in-order rule, which r1 keeps, then refuses every later month with "the previous month is not recorded", and correcting that month cannot help (Codex B2, Fable B1).

They also agree that **the clip must be shared per day, not per absence row.** On a day with two absences, the pay line and the quota use would otherwise disagree (Codex B1, Fable W2).

Their other findings:
- **Gaps in QUAL-284's fix:**
  - Unpaid leave gives the same free flex (Fable W1).
  - The revaluation misses writers and a lock (Fable W3).
  - Revaluation is undefined on a day credited at zero (Codex W3).
  - Settled holiday years are skipped (Codex W4).
- **Acceptance criteria that cannot fail for the right reason:**
  - No month spans 1 April 2026, so the OK-transition pin tests nothing (Codex W5, Fable W4).
  - The half-day row figure is wrong (Codex W5, Fable W3).
  - The retirement grep misses two spellings (Fable W11).
  - Nothing proves "no new draw" (Fable W9).
  - The independent oracle covers only two of six employee-months (Fable W10).
- **Recording gaps:**
  - Leaver and minus-cap outcomes have no place in the record (Fable W5).
  - The cap exception sits outside the recheck (Fable W7).
  - A wrong future HR-facts date cannot be undone (Fable W6).
  - Cutting the office-hours basis would leave a silent setting (Fable W12).
- **A wave-order error:** the demo cannot load between W2 and W4 (Fable W8).
- **A labelling point:** RQ-i (leaving the flex scheme) is the owner's policy, not a mechanism (Fable N1).

Both lenses confirm that **PIN-1 stays byte-identical across W0**. Fable gives a stronger argument for it: every stored demo absence already passed the save bound. Both also confirm the sick-day correction.

**The `adjudicator`** (`.claude/reviews/S150-refinement-adjudication-c1.md`, `adjudicated-by-model: claude-fable-5-2`, verdict RULED-WITH-QUESTIONS) ruled RQ-a … RQ-j and every finding of both lenses. Both BLOCKERs stand for r2 to fix; none is waived.

**The main rulings, in plain words:**
- **One day budget.** A shared SharedKernel function hands out each day's hours: the customary day first, then the other paid absence, then the quota types, then unpaid leave. The engine, the pay line and quota use all call it, so pay and the vacation count cannot disagree. Clipped days are shown, never silent.
- **Quota use follows the day.** It is derived from the day's state. Every dated writer of a pay input, and every Skema save, re-derives it for the days it touches, clears included.
- **An off-scheme month is still a ledger record,** marked `OFF_SCHEME`, so the months-in-order rule keeps working.
- **Exits close at 0.** A leaver's or scheme-leaver's closing after the exit action is 0, so nothing chains to a rehire.
- **Better acceptance pins:**
  - the March→April 2026 chain replaces a "month that spans" the OK transition, which cannot exist;
  - all six PIN-1 employee-months are derived by hand, the AC one included;
  - a draw fingerprint proves the demo generator changed no random draw.
- **The demo generator's absence move happens before the stricter save bound** (W2a), so the demo can always load.

**Told, not asked (recorded for the owner, 2026-12-01).** Each is a provisional default, labelled until a qualified agreement expert confirms it:
- **(RQ-j)** The central flex-cap columns (`agreement_configs.max_flex_balance` and the position override's cap) are dropped, not left nullable and unread. The owner's ruling is "there is no central flex cap", and a column nothing reads is QUAL-233's class of defect. ADR-043 D6 gets an "as built" note.
- **(RQ-d)** AC's research and teaching variants settle flex on the same monthly norm as AC, which is what flex already does today. This extends provisional item 4, with an expert question.
- A flex cap set or lowered after balances exist applies to the whole balance from its effective date. Settings are dated, so forward-dating is the notice.

**Evidence ordered by the adjudicator: Fable N5, PROVED** (`.claude/plans/s150/trace-N5-skema-month-diff.md`).
- Skema's month difference and the balance page's "Denne måned" are computed in the browser. They add up stored absence hours with no per-day bound (`useSkema.ts:1167-1190`; `useBalanceSummary.ts:96-98`).
- After QUAL-284's fix, the register's example would show +8.8 h on screen while payroll closes the month at 0. Teamoversigt is unaffected, because it reads the recorded closing.
- **The fix lands in W0:** the Backend serves each day's credited hours from the shared function, the browser stops re-deriving them, and `ScreenParityTests` gains an over-bound day.

**Owner answers (2026-12-01, AskUserQuestion, each after a plain-language explanation):**
- **Q1, an existing flex balance when HR takes someone off the scheme: A, "Settle like a leaver".**
  - On the last day on the scheme, a positive balance is forfeited (recorded and visible), and a negative one is recorded and shown to HR, never deducted.
  - Rejoining opens at 0.
  - HR can date the change forward, and the editor warns before saving.
  - It is provisional beside expert item 16. B (park and restore) and C (park and hand to HR) were not chosen.
- **Q2 (OQ-1), the HR-entered opening flex balance (QUAL-225): "Defer".** It is out of S150, with its interim named ("the ledger opens at 0; an earlier balance has no way in yet"). It goes with the HR back-office lane (E3).

**The Orchestrator's rulings on r2's two open points (2026-12-01):**
- **O-1, the settled-year repair route.** A quota-use change in a settled holiday year is skipped and reported, with the stored and would-be figures, as in S138. The repair is HR's existing settlement reversal, which gains one step: before the year is settled again, it re-derives the year's quota use with the shared function. Built in W0.
- **O-2, where a scheme exit sits.** It sits in the month holding the last day on the scheme, as a leaver's does. When the change starts on the 1st of M, the exit is in M−1, and M is `OFF_SCHEME` with 0 and 0.
  - A backdated change that reaches an exported M−1 is listed by the `HR_FACTS_CHANGE` worklist trigger, and M−1's correction writes the exit.
  - A forward-dated change settles in M−1's own calculation.

**r2** (`.claude/plans/s150/REFINEMENT-s150-stage1-r2.md`, `planner`) absorbs the adjudication. It is being finalized with the answers and rulings above, then goes to cycle 2 on both lenses.

**Cycle 2 (r2), both lenses.**
- **Codex:** `.claude/reviews/S150-refinement-codex-c2.raw.md`, **BLOCKED**. All six of its cycle-1 findings are RESOLVED. It raises one new BLOCKER and two WARNINGs:
  - **B7:** leaving and rejoining the scheme inside one month loses the hours earned after rejoining, or cannot be recorded.
  - **W8:** undoing an off-scheme change misses the previous month's exit, which is now wrong.
  - **W9:** the screen fix still leaves out an empty closure day's flex debit.
- **Fable `reviewer`:** `.claude/reviews/S150-refinement-reviewer-c2.md`, `reviewed-by-model: claude-fable-5-2`, **APPROVED-WITH-WARNINGS**. 0 BLOCKER, 6 WARNING, 6 NOTE (three of them unproven). Its cycle-1 BLOCKER is RESOLVED; W8 and N5 are only partly closed. Its new findings:
  - **W-A:** an undone or unworked off-scheme change leaves the wrong balance with nothing refusing it, the same defect family as Codex W8.
  - **W-B:** off and back on within one month, the same as Codex B7.
  - **W-C:** the W0 screen fix, as worded, breaks the live figure while the employee types.
  - **W-D:** W2c drops a column the demo seed still writes.
  - **W-E:** the W3 retirement grep cannot pass with the scope r2 names.
  - **W-F:** the customs writer's quota re-derivation has no criterion.
  - **N-1:** three drafted proposals are still unruled.
  - **N-6:** this log's handoff was stale. It was rewritten at this gate.

The lenses agree on where the remaining weakness sits: **the scheme-exit design (O-2 as drafted)**, for exits inside a month and for changes that are undone.

**The cycle-2 adjudication** (`.claude/reviews/S150-refinement-adjudication-c2.md`, `adjudicated-by-model: claude-fable-5-2`, verdict RULED, no owner question). Codex B7 (= Fable W-B) stands as a BLOCKER for r3 to fix; nothing is waived. Every other cycle-2 finding is accepted, accept-modified, or a NOTE with ordered evidence.

**The rulings, in plain words:**
- **R1, stretch by stretch.** A month is settled one on-scheme stretch at a time. When someone leaves the scheme on the 10th, the exit settles the balance at that point. If they rejoin on the 20th, they start again from 0 and keep what they earn after that. A month can hold several exits, so the record keeps the last exit's kind and date, plus two non-negative totals: hours forfeited and deficit hours recorded.
- **R2, a stale previous month refuses by name.** If HR undoes an off-scheme change, or never works the worklist row, the next month's calculation refuses with `payroll-prior-month-stale`, naming the previous month. That happens whenever the previous month's record contradicts today's membership. Every membership write, including an undo, lists the exported months it reaches. A wrong balance can therefore never stand silently.
- **R3 and R4, the screen.** The live Skema figure is computed in the browser as the day's bounded total (absence capped at the room left after work and the customary day), so it stays live while the employee types and still equals payroll. A shared table of cases ties the browser's formula to the engine's. An empty closure day shows its debit.
- **R5 and R6, keeping CI meaningful.**
  - The demo seed task moves into the wave that drops the legacy cap column.
  - The week-based setting is retired from every file that names it, under a 23-file disposition table.
- **R7, a test for the customs case.** A customary day created over a booked vacation gives the vacation day back.
- **N-1's three proposals are ruled:**
  - **(a)** A re-derived rise in quota use is not refused, by the same rule ADR-032 D4 applies to revaluation. Only what the employee books is gated.
  - **(b)** A row credited 0 gets no pay line, but is named in the clip list.
  - **(c)** The full-day-only set is the two types the database's CHECK names.

**Told, not asked (recorded for the owner, 2026-12-01).** Each follows from the owner's Q1 = A, or extends a ruling already in force:
- Settlement runs stretch by stretch, so a month may hold several exits.
- A month refuses, naming the previous month, when that month's record contradicts the person's membership. HR corrects the previous month first.
- A rise in quota use caused by a dated change (or by clearing mistaken work) is never refused. A negative remaining balance stays visible (ADR-032 D4, extended).
- A paid-absence row credited 0 hours produces no pay line. It is listed in the month's clip list instead.

**The evidence the adjudicator ordered** (`.claude/plans/s150/trace-N2-N4.md`, `trace`, 2026-12-01):
- **N-2, PROVED.** A Skema save can reach a date whose holiday year is already settled. The save's only date gate is the month lock (`EMPLOYEE_APPROVED` or `APPROVED`), while settlement runs on a separate clock: year E settles in January E+2. For example, an unsent March 2026 month accepts a vacation save after year 2025 is settled.
- **N-4.** The generator was run in-process for world 47. `demo_styx1_0016` (an APPROVED month) holds vacation on Fri 26 Dec 2025, a public holiday, and the wrap rule moves it to Mon 29 Dec. Three other holiday-landers move too, none in an APPROVED month. So only 0016's move changes the pinned pay golden: a named, deliberate change, with no extra random draw.

**r3** (`.claude/plans/s150/REFINEMENT-s150-stage1-r3.md`, `planner`, 324 lines, READY) applies R1-R8, N-1 (a)-(c) and both traces.

**The Orchestrator's confirmations of r3's two readings (2026-12-01):**
- **(contradiction 4) The cap state.** `flex_cap_state` is the outcome of the month's last cap test, and the hours removed are summed over every cap test in the month (a month can forfeit at an exit and still end within the cap).
- **(contradiction 6) Bookings into a settled year.** The settled-year skip covers every quota-use change a Skema save would write into a settled year, a new booking's own use included. The change is reported on the year's SETTLED_YEAR row with the stored and would-be figures, and the settlement reversal's re-derivation (O-1) later writes it. This also closes the gap N-2 proved: until S150, a booking into a settled year was charged silently.

r3 also re-pins one census fact on purpose: `BareSettlementReversal_DoesNotWait`. Under N-3's lock order, a bare reversal now waits on the pay-inputs lock, shared.

**Cycle 3 (r3), both lenses: APPROVED-WITH-WARNINGS, no BLOCKER.**
- **Codex:** `.claude/reviews/S150-refinement-codex-c3.raw.md`. Its cycle-2 B7, W8 and W9 are RESOLVED. Two new warnings:
  - **W10:** the served customary-day credit goes stale while the employee types work.
  - **W11:** the screen's month total still counts off-scheme days.
- **Fable `reviewer`:** `.claude/reviews/S150-refinement-reviewer-c3.md`, `reviewed-by-model: claude-fable-5-2`. Every cycle-2 finding is RESOLVED, except W-E (partly). 0 BLOCKER, 4 WARNING, 5 NOTE:
  - **W-1:** the stale-month refusal misses an undo made a month late and a change wholly inside an exported month.
  - **W-2:** in a settled holiday year, the quota gate reads a frozen figure, so overbooking passes.
  - **W-3:** the same defect as Codex W10.
  - **W-4:** a migration helper fails the retirement grep.

**The Orchestrator's process decision (2026-12-01).** Neither lens holds a BLOCKER at cycle 3. The remaining findings are therefore ruled by the `adjudicator` and applied by the `planner` as **r3.1**. Their resolution is verified by both lenses at **Step 0b**, on the plan built from r3.1, rather than in a fourth refinement cycle. The adjudicator may still require a cycle 4 for any finding it judges a BLOCKER. Refinement cycles used: 3 of 5.

**The cycle-3 adjudication** (`.claude/reviews/S150-refinement-adjudication-c3.md`, `adjudicated-by-model: claude-fable-5-2`, verdict RULED). There is no owner question and no cycle 4. Every finding is accepted:
- **R1, the stale-month check, widened.** The adjudicator found the hidden-membership hole reaches more than one month back, which neither of Fable's fixes caught. Each recorded month now stores its flex-membership stretches as readable text, and the ledger walk compares every recorded month with today's history. It refuses by naming the earliest month that no longer matches. Leaving the HR worklist as the only hand-off was rejected, because it would let payroll run on a balance the owner's Q1 = A forbids.
- **R2, settled-year bookings.** In a settled holiday year, the vacation-quota check reads the frozen use plus a durable "pending" figure for everything skipped since. Overbooking is refused as usual, a clear gives days back into the pending figure, and the settlement reversal writes the total and zeroes the pending figure.
- **R3 and R4, the screen.** The screen computes a customary day's credit from live work, and it leaves off-scheme days out of the flex total (they stay visible, marked as not flex).
- **R5, the migration helper.** It stops copying the dropped cap column, and a 26-file table covers every `max_flex_balance` occurrence.
- **NOTEs.** The demo's day-move rule is a pass over the finished picks, so it is draw-free by construction. The browser's full-day-only set is the two fixed types. One table lists every persisted golden's move per wave.

**Told, not asked, widened (recorded for the owner, 2026-12-01).** Item 2 now reads: a month refuses, naming the earliest recorded month whose flex-membership history no longer matches today's. HR corrects that month first. A new item 5: in a settled holiday year, the vacation-quota check still refuses overbooking. It judges the year's frozen use plus everything booked since the settlement.

**Evidence ordered: N-B** (`.claude/plans/s150/trace-NB-pinned-world-moves.md`, `trace`). Both pinned worlds were run in-process. Six absences sit on a day stage 1 credits in full; all move draw-free to the next free working day, with no collision or wrap. **Two are in APPROVED months, so they change the pinned pay goldens:**
- `demo_styx1_0016`'s vacation moves from Fri 26 Dec 2025, a public holiday, to Mon 29 Dec.
- `demo_styx1_0023`'s vacation moves from Fri 5 Jun 2026, a whole paid customary day, to Mon 8 Jun.

These are deliberate golden changes. The hand derivations for both use the moved dates.

**r3.1** (`.claude/plans/s150/REFINEMENT-s150-stage1-r3.1.md`, `planner`, 396 lines, **READY**) applies C3-R1 … R6 and N-B. Its report notes two points:
- G1, the stored-event golden, moves four times rather than three.
- The ledger walk skips the ledger-start month, so r3.1 compares that month as well.

**The Orchestrator's ruling on r3.1's open point (2026-12-01).** The legacy-profile migrator names the retired `MaxFlexBalance` key in order to drop it (C3-R5), so `LocalAgreementProfileMigrator.cs` is a named allow-list entry in the W3 retirement grep, with that reason recorded. It gets no QUAL row: it is not a dormant setting, and it recognises an input that exists nowhere else.

**The refinement is READY** after three cycles on both lenses and three adjudications, with the owner's two answers. A fresh `planner` is drafting the plan from r3.1.

## Plan Review (Step 0b)

**Draft 1** (`.claude/plans/PLAN-s150.md`, 1,175 lines, a fresh `planner`, 2026-12-01, at `5b557e1e`; report `.claude/plans/s150/PLAN-s150-draft-report.md`).

**The tasks:** 42 dispatch ids, `TASK-15000` …, plus six reserved fallout ids (15090 … 15095), DROPPED if unused. Per wave, with the paired test passes in brackets:

| Wave | Tasks |
|---|---|
| W0 | 7 (+5) |
| W1 | 5 (+4) |
| W2a | 4 (+3) |
| W2b | 2 (+2) |
| W2c | 6 (+4) |
| W2d | 5 (+3) |
| W2e (cuttable) | 5 (+3) |
| W3 | 6 (+5) |
| W4 | 2 |

**The CI runs: eleven, about 26 hours.**
- CI-W0 and CI-W1, each requiring PIN-1 to stay byte-identical.
- CI-W2a, CI-W2, CI-W3 and CI-W4 (the capture).
- Two mutation runs, CI-M0 and CI-M2.
- C-2 on K, the close push, and C-5.

**What the drafter found against r3.1:**
- PIN-1 moves at W2a for three December payslips, not one, because the demo writes work on 24 December today.
- r3.1's wave order would leave the demo unable to load between W2a and W2d. The plan fixes the order, with an extra checkpoint, CI-W2a.
- G1, the stored-event golden, is re-captured in five tasks.

There are ten declared deviations (DV-1 … DV-10) for Step 0b to confirm.

**The Orchestrator's rulings on the drafter's four points (2026-12-01), each as the drafter leaned:**
- **NR-1.** The month's clip list and dated exit list persist as optional members on the two payroll-export events, beside the month's other results, so an auditor can read a past month's clips without a replay.
- **NR-2.** Cut 5 is struck: F1's peripheral retirements are never cut.
- **NR-3.** The drafted criteria for `ON_REQUEST` customary days (from ADR-043 ~:483-485) are checked at Step 0b and ruled by the `adjudicator`.
- **NR-4.** If S149's M5 cannot be evaluated, the Ponytail trial's build block reports MIXED, with the numbers, as the trial's rule says. The keep-or-revert decision itself stays the owner's at the close.

**Cycle 1, both lenses: BLOCKED.**
- **Codex:** `.claude/reviews/S150-plan-codex-c1.raw.md`. 3 BLOCKER, 1 WARNING. DV-1 … DV-10 are judged reasonable.
  - **B1:** W3 deletes `WeeklyContext` before the tasks that remove its callers, so the first W3 gate cannot build.
  - **B2:** the frozen membership history ends at the month's first day, and employed pieces start at the hire date. A mid-month hire with an off-scheme stretch before the hire would get a stale-month refusal that no correction can clear.
  - **B3:** reverse-and-supersede re-settles a year inside the reversal without the re-derivation, so it settles on the old figure.
  - **W4:** W2d's parallel tasks share `ApprovalEndpoints.cs` and the API-types regeneration.
- **Fable `reviewer`:** `.claude/reviews/S150-plan-reviewer-c1.md`, `reviewed-by-model: claude-fable-5-2`. 1 BLOCKER, 6 WARNING, 7 NOTE.
  - **BLOCKER:** the settled-year "pending" figure, drafted as a sum of deltas, drifts after two backdated changes and double-counts a first booking into a settled year with no balance row. Either way the overbooking check judges a wrong figure.
  - **WARNINGs:**
    - The reversal's re-settle mode (the same as Codex B3).
    - Membership stretches must be maximal runs of equal *resolved* membership, so a regime-only edit refuses nothing.
    - Dropping the holiday table breaks eight Docker test helpers.
    - `ON_REQUEST` customary days are not buildable by their task as scoped.
    - The "independent" hand derivations come after CI has printed the answers.
    - Two mutation pairs mask each other.
  - Both lenses confirm the plan builds r3.1 faithfully, and that its ten declared deviations hold, except one fact behind DV-5.

**The Step-0b cycle-1 adjudication** (`.claude/reviews/S150-plan-adjudication-c1.md`, `adjudicated-by-model: claude-fable-5-2`, verdict RULED). Every finding of both lenses is accepted, several of them modified:
- **R1, W3's order.** A new task, TASK-15076, deletes `WeeklyContext` last, gated on a grep that finds no caller left.
- **R2, the pending figure.** In a settled year, every route keeps each booking row's own days true. The pending figure becomes "the rows' sum minus the frozen total", recomputed at each write, so it cannot drift. A balance row created in a settled year counts `used` as 0, which is what the settlement counted.
- **R3, the reversal.** The re-derivation runs in every reversal mode, before the superseding re-settle.
- **R4 and R5, the membership freeze.** The frozen membership history runs to the month's end plus one day, independent of employment. Stretches are maximal runs of equal *resolved* membership, so a regime-only edit refuses nothing.
- **R6, the holiday table.** The test census covers the eight Docker helpers that read it.
- **R7, `ON_REQUEST` customary days are cut now** (cut 3, taken ahead of order because the feature is under-specified, not too large). The writer refuses the value from W1, and the editor drops the option. The interim is to book `LEAVE_WITH_PAY`, and a ROADMAP row carries the five open points.
- **R8, the hand derivations.** The oracle is split: the figures are derived after W2a and before CI-W2 is pushed, and the canonical text is assembled in W4.
- **R9, R10 and R11.** Direct assertions for the masked mutations, a serial merge order in W2d, and the NOTEs.

**Owner Q3 (2026-12-01, AskUserQuestion, asked again after the owner requested pros and cons): A, "Update bookings".** It amends the mechanism of S138's owner ruling OQ-2 (i), the settled-year skip:
- In a settled holiday year, each vacation booking's own day count is kept up to date.
- The year's counted total and the settlement itself (rows, snapshot, transfers, payouts, forfeits) stay frozen and untouched.
- Every change is still reported on HR's SETTLED_YEAR worklist row, and HR's reversal and re-settlement apply it.
- **Why:** this is the version that stays correct by construction. It keeps what OQ-2 (i) protects, the settlement and HR's visibility. The alternative, B, would recompute the whole year from scratch on every change.

**Told, not asked (recorded for the owner, 2026-12-01).**
- **(7)** On-request customary days are deferred by cut 3, taken ahead of order. Until they are built, such a day is booked as leave with pay.
- **(8)** The frozen flex-membership history runs to the month's end plus one day, independent of employment dates.

**Evidence ordered: R5's NOTE, PROVED** (`.claude/plans/s150/trace-R5-no-employed-day.md`). An employment-date correction can leave an exported month with no employed day, and the month keeps its ledger record. Neither date writer refuses on export state, and the only guard is the strand check on live registrations. **Rule:** the stretch comparison skips months with no employed day, as the existing walk does, so its successor is the month that gets named. 15044-T pins it.

**Draft 2** (the `planner`, edited in place) absorbs R1-R13, owner Q3 = A and the R5 trace. **The Orchestrator's rulings on draft 2's points (2026-12-01):**
- **R12** stands as read: NR-1, NR-2 and NR-4 are ruled as the drafter leaned.
- **TASK-15080a and 15080b get distinct numeric ids in the final plan.** The close guard's task-ledger gate reads `TASK-<number>`, so a letter suffix would merge the two into one id.

**Cycle 2 (draft 2), both lenses: no BLOCKER.**
- **Codex: APPROVED** (`.claude/reviews/S150-plan-codex-c2.raw.md`). All four of its cycle-1 findings are RESOLVED, and it finds no new BLOCKER or WARNING. One unproven NOTE: the shared re-derivation must see the change its own transaction is saving.
- **Fable `reviewer`: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-plan-reviewer-c2.md`, `reviewed-by-model: claude-fable-5-2`). Every cycle-1 finding of both lenses is RESOLVED, and the pending figure starts at 0 for special holidays too. 0 BLOCKER, 3 WARNING, 7 NOTE:
  - **W-1:** a dated writer's re-derivation reads configuration on a separate connection, so it cannot see the change its own transaction is saving. This is Codex's NOTE made concrete.
  - **W-2:** a booking saved or cleared in a settled year has no defined audit event.
  - **W-3:** five mutation/fixture pairs cannot be proved as written.

Step 0b requires a verification review of every plan edit, so draft 3 goes to cycle 3 (cycles used: 2 of 5). **The Step-0b cycle-2 adjudication** (`.claude/reviews/S150-plan-adjudication-c2.md`, `adjudicated-by-model: claude-fable-5-2`, verdict RULED, no owner question). All three warnings and all seven NOTEs are accepted:
- **R14, a writer sees its own change.** Inside a re-deriving transaction, configuration is read on that transaction (a `(conn, tx)` path through the resolver chain), and the employee's own record is substituted in hand. TASK-15003 owns it, with five more files. Two local unit facts and M-44 let the local gate see it.
- **R15, settled-year audit.** Every settled-year change, a plain booking or clear included, emits one `EntitlementBalanceRevalued` ("revalued, total withheld", `UsedDelta` 0) and no `EntitlementBalanceAdjusted`. M-45 pins it.
- **R16.** The five mutation and fixture fixes.
- **R17.**
  - A publish locks every employee the configuration covers, not only those who already have bookings.
  - TASK-15080a and 15080b become **TASK-15080** and **TASK-15082**.
  - The CI-W2 and CI-W4 rows say what each can check.

**Told, not asked (recorded for the owner, 2026-12-01).** These are mechanisms; none changes what an employee sees.
- **(9)** A vacation booking or clear in a settled year is recorded as "revalued, total withheld", never as "balance moved".
- **(10)** Publishing a configuration change locks every employee it covers.
- **(11)** Configuration gains a read that sees the saving transaction's own change. ADR-032 D4 gets a dated note.

**Draft 3** (the `planner`, edited in place) applies R14-R18: 42 live tasks and 45 mutations.

**Cycle 3 (draft 3), both lenses: no BLOCKER.**
- **Codex: APPROVED** (`.claude/reviews/S150-plan-codex-c3.raw.md`). Every cycle-2 finding of both lenses is RESOLVED. Three NOTEs, two of them unproven:
  - transactional date boundaries;
  - mutation uniqueness needs fixture evidence;
  - R15's replay rationale is inaccurate, though the rule stands.
- **Fable `reviewer`: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-plan-reviewer-c3.md`, `reviewed-by-model: claude-fable-5-2`). 0 BLOCKER, 4 WARNING, 6 NOTE:
  - **W1:** a Skema save that waits behind a backdated publish still stores the old vacation count, because its pre-lock read fills the request's cache and its in-lock read reuses it.
  - **W2:** four mutation/fixture pairs mask each other or pass vacuously.
  - **W3:** the audit view's mapper for the revaluation event is in no task's files, so a settled-year booking shows nothing there.
  - **W4:** the publish task has no permitted place to put the "who does this configuration cover" read.

Cycles used: 3 of 5.

**The Step-0b cycle-3 adjudication** (`.claude/reviews/S150-plan-adjudication-c3.md`, `adjudicated-by-model: claude-fable-5-2`, verdict RULED, no owner question). Every finding of both lenses is accepted:
- **R19, a save waiting behind a publish.** After taking its lock, the save works out its figures on its own transaction, never from the copy it kept before waiting. M-47 pins it.
- **R20.** The four mutation fixes, plus M-46.
- **R21.** The audit view shows the withheld figure for a settled-year booking.
- **R22, coverage.** "Who does this configuration cover" gets one home, beside the worklist's existing definition, built by TASK-15003.
- **R23, user creation.** Creation takes the pay-inputs lock, so a new employee cannot appear in the middle of a publish.
- **R24-R26.** The transactional read makes no pool read, the reason for `UsedDelta` 0 is corrected, the triggering id is picked deterministically, and the lock is taken in one statement.

**The convergence check.**
- **What the cycles found.** Cycles 1-3 each went one layer deeper into the same seam: who reads what, on which connection, under which lock. R19, R23 and R24 close its last three readers.
- **Expectation.** The adjudicator expects cycle 4 to find NOTE-level items only.
- **What remains.** The residual risk is mutation bookkeeping, which depends on test bodies that do not exist yet. Five items are therefore carried as **per-task brief obligations, verified at Step 5a**.
- **Stop rule.** A cycle-4 finding in those classes goes into the brief and is not a reason for cycle 5.

**Told, not asked (recorded for the owner, 2026-12-01).**
- **(12)** Creating a user takes the pay-inputs lock, so it waits behind a running export or publish.
- **(13)** A Skema save reads configuration on its own transaction after it takes its lock.

The `planner` is writing draft 4.

**Draft 4** (the `planner`, edited in place) applies R19-R27 and adds the section "Per-task brief obligations, verified at Step 5a".

**Cycle 4 (draft 4), both lenses: APPROVED.**
- **Codex** (`.claude/reviews/S150-plan-codex-c4.raw.md`): every cycle-3 finding is RESOLVED, and it independently recounted the 47 mutations. One unproven NOTE falls in brief class 1.
- **Fable `reviewer`** (`.claude/reviews/S150-plan-reviewer-c4.md`, `reviewed-by-model: claude-fable-5-2`): every cycle-3 finding is RESOLVED. 0 BLOCKER, 0 WARNING, 6 NOTE, each one sentence of brief text.
  - Block C's "waited for" means the request cache, not the dated-profile read.
  - A second parked case covers the day bound.
  - The child's-sick-day read joins the in-lock reads.
  - "Touched" means a date the transaction emits an event for.
  - M-47's colour under M-13 is to be stated.
  - The census pins 14 exclusive and 3 shared lock sites.

Under adjudication c3's stop rule, the six NOTEs became **brief obligations 6-11** in the plan, with no cycle 5.

**Step 0b: READY on both lenses at cycle 4 of 5. The plan is FINAL** (draft 4, plus brief obligations 6-11 added by the Orchestrator).

## Wave 0: QUAL-284 on the weekly core (marker `weekly-timeline-v4`)

### TASK-15000: one day-level allocation; the engine's flex credit and pay line bounded by it (rule-engine)

- **Dispatched** 2026-12-01 with the brief `.claude/plans/s150/TASK-15000.md` (`61b6acbd`), assembled for dispatch with CONVENTIONS.md verbatim and the KB entries resolved.
- **Returned** on branch `worktree-agent-afd9f2c9dede001e5`, tip `2b787308`: one commit, 10 files, +507 / −77. The report is saved verbatim at `.claude/plans/s150/reports/TASK-15000-report.md`.

**In plain words.** A single function, `DayAllocation` (SharedKernel/Calendar), hands out each day's budget: the planned hours minus the hours worked. It goes to the day's absences in a fixed order: paid codes without a quota, then quota codes, then the full-day-only codes, then unpaid leave. Whatever does not fit is clipped, and every clipped row is named in `ClippedAbsences`, never silently.
- **Both lanes use it.** The flex credit and the `ABSENCE_CALC` pay line both draw on the function, so pay and flex tell one story.
- **The marker** is `weekly-timeline-v4`.
- **A day where every absence fits is byte-for-byte unchanged.** The scale rule keeps 7.4 from becoming 7.40.

**Measured locally:**
- **Build:** 0 errors, 146 warnings, the baseline.
- **Unit:** 1862 of 1864 pass. The two reds are the v3-marker pins that TASK-15000-T moves.
- **DemoSeed:** 180/180.
- **Regression without Docker:** 179/179.
- **Goldens:** the golden check is clean.
- **The register example:** a throwaway probe runs it and June closes at 0.00, not +8.8.

**Declared deviations,** for Step 5a to confirm:
- **(1)** A half-sent absence request (a configuration without entries, or entries without a configuration) is refused with a fixed 400.
- **(2)** Clipped unpaid-leave rows are named in `ClippedAbsences`.

**Found, not fixed.** `AbsenceRule.GetNormCreditHours` and `GetNormReductionHours` have had no production caller since S145. Their remarks were corrected; retiring them is a later candidate.

**Interim until TASK-15002.** Payroll still sends no configuration to the absence route, so its pay line stays at stored hours while flex is already bounded. That matters only in a clipped month, and the demo has none.

**TASK-15000-T** (`test-qa`) returned on branch `s150-15000-t`, tip `ed03a61a`, one commit on `2b787308`; worktree `.claude/worktrees/t-15000`. The report is `.claude/plans/s150/reports/TASK-15000-T-report.md`. It adds:
- the shared case table (`day-allocation-cases.json`, schema 1, 10 rows derived by hand from P-1);
- 34 Unit facts and 5 non-Docker Regression facts;
- the marker moved from v3 to v4, in 14 lines across 9 test files.

Six mutations were run in this first pass. Measured: Unit 1898/1898, DemoSeed 180/180, Regression without Docker 184/184, build 0 errors and 146 warnings, golden check clean, no `src` diff from TASK-15000's tip.

**5α:** PASS. Every changed file is in scope, the engine stays pure and the dependency direction holds.

**Step 5a, cycle 1.**
- **Codex:** `.claude/reviews/S150-TASK-15000-5a-codex-c1.raw.md`, **APPROVED**, three NOTEs: payroll parity is pending TASK-15002 (known); the mutation report overstates per-fact coverage; byte identity is unproven until PIN-1 runs at CI-W0.
- **Fable `reviewer`:** `.claude/reviews/S150-TASK-15000-5a-reviewer-c1.md`, **APPROVED-WITH-WARNINGS**, no wrong result and no invariant at risk. Three WARNINGs:
  - **W1:** the absence route's "the configuration must be the profile's own" check has no test that can fail.
  - **W2:** the mutation table shows 27 of 34 facts red, not 34, and the full-day-only rule has no mutation.
  - **W3:** several comments are true only once TASK-15002 and TASK-15003-T merge; until then payroll's pay line still carries stored hours.
  - **Unproven NOTE:** the decimal-scale rule that keeps clip-free output byte-identical (7.4, not 7.40) has no pin.

**The Orchestrator's dispositions (2026-12-01):**
- **W1, W2, the scale-rule NOTE and two doc NOTEs** go to a fix-up pass by TASK-15000-T, which runs tests only:
  - a profile-config refusal fact;
  - mutation M-7 for the full-day-only rule;
  - corrected evidence counts;
  - the scale-rule mutation, plus a serialized-text fact if the mutation survives.
- **W3** needs no code change in this stack. **It is recorded here:** the remarks about payroll sending both members, and about the pinned type sets, become true at TASK-15002 and TASK-15003-T. TASK-15002's Step 5a re-reads them. QUAL-284 closes only when CI-W0 has run on the whole wave.
- **Fable's NOTE on two arithmetic steps sharing `weekly-timeline-v4`** is accepted as a recorded choice. Between the TASK-15000 and TASK-15002 merges, no manifest is recorded outside a developer database (master is not pushed until the close).
- **TASK-15000's declared deviation (2) is accepted as a widening of the ledger's wording.** `ClippedAbsences` names clipped unpaid leave, whose `Credited` is the hours taken off the norm. TASK-15001, 15002 and 15005 must not present it as paid credit.
- **The table gaps Fable lists** go to TASK-15003-T's additions: no `SENIOR_DAY` row, no weekend row, and no check that every code has a place in the order.

**The fix-up** (TASK-15000-T, `d454fafe`, tests only; report `.claude/plans/s150/reports/TASK-15000-T-fixup-report.md`) adds:
- the profile-config refusal fact (red under M-8);
- the decimal-scale fact (red under M-9; deleting the scale rule left everything else green, so the rule had been unprotected);
- M-7, which turns the three care-day rows red;
- corrected evidence: **nine mutations; 31 of the 35 new Unit facts are mutation-red.** The other four are `fits-day-unchanged` (kind R) and the non-vacuity fact.

Measured: Unit 1899/1899, Regression without Docker 185/185, build 0 errors and 146 warnings.

**Step 5a, cycle 2, a verification of the fix-up range `ed03a61a..d454fafe`.**
- **Codex:** `S150-TASK-15000-5a-codex-c2.raw.md`, **APPROVED**. Its one NOTE asked for M-7's run evidence, which is in the fix-up report.
- **Fable:** `S150-TASK-15000-5a-reviewer-c2.md`, **APPROVED**. W1, W2 and the scale NOTE are RESOLVED. The test pass's reported gap at `RuleRegistry.cs:219` does not hold: `EngineConfigIdentityTests.ProfileRefusal` already goes through that line. **So no QUAL row is registered.** One cosmetic NOTE (the new route fact does not name "M-8") folds into TASK-15002-T's edits to the same file.

**Merged:** `289ec6ff` (`--no-ff` of `s150-15000-t`). The merged tree is identical to the reviewed tip `d454fafe`, so the pass's suite results apply. The Orchestrator's own build on master gives 0 errors and 146 warnings. Both worktrees and branches are removed. The disk is at 96% (6.5 GB free), so worktrees are pruned after every merge.

### TASK-15001: the settled-year pending column and the event members (data-model)

- **Dispatched** 2026-12-01 from master `289ec6ff`.
- **Returned** on branch `worktree-agent-a5837fbe9ce3e7e9f`, tip `c0e38e31`. The report is `.claude/plans/s150/reports/TASK-15001-report.md`.

**In plain words.** The vacation-balance table gains a "pending" figure, `entitlement_balances.pending_used_delta` (default 0). It holds the use a settled holiday year has accumulated since its settlement while the counted total stays frozen (owner Q3 = A).
- **The revaluation event** gains three members: `TriggerKind`, `WithheldUsedDelta` and `PendingUsedDeltaAfter`. An older stored event reads `PROFILE_CHANGE` as its trigger.
- **The two payroll export events** gain the optional `ClippedAbsences`.
- Everything is optional, so nothing existing breaks.

**Measured:**
- **Build:** 0 errors, 146 warnings.
- **Unit:** 1897 of 1899 pass. The two reds are G1's expected move (`G1EventSerializerGoldenTests`), which TASK-15001-T re-captures.
- **Regression without Docker:** 185/185.
- **DemoSeed:** 180/180.
- **Goldens:** the golden check is clean.

**Declared deviations,** for Step 5a:
- `TriggerKind` is a non-nullable string with a default, rather than `string?`.
- `ClippedAbsences` is an `IReadOnlyList`, which is PAT-001.

**Not verified locally:** the `init.sql` change against a real PostgreSQL. TASK-15001-T was asked to apply `init.sql` and the demo seed to a throwaway cluster; otherwise the Orchestrator does it at the W0 gate.

**TASK-15001-T** (`test-qa`) returned on branch `s150-15001-t`, tip `ab1db6d6`. It worked in TASK-15001's worktree: the Orchestrator's dispatch omitted `isolation`, so the main checkout was verified untouched. The report is `.claude/plans/s150/reports/TASK-15001-T-report.md`.
- **G1 re-captured.** 6 of 226 lines changed, all on the three named events.
- **Three stored-event read facts.** An event stored before S150 reads `PROFILE_CHANGE`; a set value survives; a JSON null reads the default. They were proved red by mutation.
- **Measured:** Unit 1902/1902, DemoSeed 180, Regression without Docker 185, golden check lists only G1.

**The Orchestrator applied `init.sql` and the committed demo seed to a throwaway PostgreSQL 16 cluster (port 55432).** Both ran with exit 0, and `pending_used_delta` is `numeric`, default 0, `NOT NULL`. The cluster was then deleted.

**5α:** PASS. **Owed by the Orchestrator at the merge:** regenerate `docs/generated/db-schema.md`, which the CI docs job would fail without.

**Step 5a, cycle 1.**
- **Codex:** `S150-TASK-15001-5a-codex-c1.raw.md`, **APPROVED**. Four NOTEs, all confirming:
  - the schema is right;
  - the trigger default keeps old events' meaning;
  - G1's movement is explained by the fixture;
  - the audit-mapper enrichment stays scheduled with TASK-15003.
- **Fable `reviewer`:** `S150-TASK-15001-5a-reviewer-c1.md`, **APPROVED-WITH-WARNINGS**. Nothing hidden in G1.
  - **W-1:** Block G's wording ("every changed key named") does not fit how G1 is built.
  - **W-2:** the event's class summary still says "Replay applies the replacement set + delta verbatim", the sentence R25 ruled wrong.
  - **N-1:** `TriggerKind`'s remark reads as a closed list.

**The Orchestrator's dispositions (2026-12-01):**
- **W-1, ruling G1-R.** **How Block G reads for G1 in every S150 task:**
  - only the lines of the events P-5 names for the task may move;
  - on each named event's full line, the key-set difference must be exactly the named keys;
  - on its `#nulls` line, flips in which existing optional members are present are the `GoldenInstanceFactory` alternation, not a shape change, and the report lists them.
  - Anything else is a STOP.
  - This goes into the briefs of TASK-15010-T, 15040-T, 15041-T, 15061-T and 15072-T.
- **W-2 and N-1:** a comment-only fix-up by TASK-15001's agent on `s150-15001-t`, followed by a verification review.
- **N-2** (no pin reads an export event stored without `clippedAbsences`): left to TASK-15002-T, which first writes the member.
- **N-3:** the audit-catalog rows are written when the mappers project the new keys (TASK-15003, R21; the payroll task for the export events), not at this merge.
- **The declared deviations are accepted:** `TriggerKind` is a non-nullable string with a default, and `ClippedAbsences` is an `IReadOnlyList`.

**The fix-up** (TASK-15001's agent, `bcf2fa42`, comments only) rewrites the event's class summary. It is now emitted by any writer that revalues bookings, and the rebuild applies `Replacements` only. The `TriggerKind` remark is made open-ended.

**Step 5a, cycle 2, a verification of `ab1db6d6..bcf2fa42`: both lenses APPROVED.**
- **Codex:** `S150-TASK-15001-5a-codex-c2.raw.md`.
- **Fable:** `S150-TASK-15001-5a-reviewer-c2.md`. W-2 and N-1 are RESOLVED, and **W-1 is RESOLVED by ruling G1-R**. Two NOTEs:
  - **N-4:** a line-number pointer in the summary will go stale. Optional.
  - **N-5:** G1-R must be pasted into the five later briefs when they are written. That is an Orchestrator obligation.

**Merged** as `87f778dc`, a `--no-ff` of `s150-15001-t`. The tree is identical to the reviewed tip `bcf2fa42`.
- `docs/generated/db-schema.md` was regenerated (one line).
- `tools/check_docs.py`: all hard checks pass.
- The Orchestrator's build on master: 0 errors, 146 warnings.
- The records were committed as `784d8a39`, and the worktree and branches removed.

### TASK-15002 and TASK-15003, in parallel

Both were **dispatched 2026-12-01 from master `784d8a39`**, each in its own worktree. Their authorized files do not overlap.
- **TASK-15002** (`payroll-integration`): payroll's absence-route request carries the segment's configuration and entries, so `ABSENCE_CALC` pays the allocated hours, and the clip list reaches the payroll records.
- **TASK-15003** (`backend-infrastructure`), the wave's largest task:
  - quota use derived from each day's state through the shared allocation;
  - the absolute settled-year pending figure;
  - the transaction-bound configuration read;
  - the Skema save's in-lock reads;
  - the coverage method;
  - the audit mapper.

**TASK-15002 returned** on branch `worktree-agent-a4ec95883855fb285`, tip `d9e39ceb`: one commit, 5 files, +73 / −20. The report is `.claude/plans/s150/reports/TASK-15002-report.md`, a faithful condensation; the full text is in the agent transcript.

**In plain words.** Payroll's absence call now always sends the segment's configuration and entries, so `ABSENCE_CALC` pays the allocated hours and pay and flex tell one story. The clip list reaches the calculation result, the `/calculate-and-export` response and both export events. The Rule Engine remarks TASK-15000's review flagged are now true.

**A defect the plan missed, caught and fixed in the task.** The absence call wrote its body with payroll's `JsonOptions`, whose string enums the engine host cannot bind (probe 0b). Sending the configuration that way would have refused every payroll month. The call moved to `EngineRequestOptions`, which the other two engine calls already use.

**Measured:**
- **Build:** 0 errors, 146 warnings (full rebuild).
- **Suites:** Unit 1902/1902, DemoSeed 180/180, Regression without Docker 185/185.
- **Goldens:** the golden check is clean; G1 did not move.
- **The in-process wire probe:**
  - the register example gives 22 lines of 7.0 h;
  - at 37 h, `7.4` keeps its scale;
  - zero use gives no `VACATION` line;
  - a configuration from another OK version is refused.

**Declared deviations,** for Step 5a:
- `FlexLedgerWrite.ClippedAbsences`, a member not named in the ledger, which avoids an out-of-scope `Program.cs` edit.
- The clip list is carried under `UNTRACKED`.
- The serializer switch.
- Empty is normalized to null.
- Three extra remarks were made true-now.

**Open, to be ruled after Step 5a:**
- The `/recalculate` response does not carry the clip list, though its event does. The S146 precedent mirrors the event's flex members onto that response.
- The two export events' audit mappers do not project `clippedAbsences`, and no task is assigned them.

**TASK-15002-T** was dispatched in its own worktree on this branch. Extra items assigned:
- make `EmploymentWindowPayrollTests`'s stub and comments true for payroll's new request;
- correct `EngineConfigRequiredTests`'s stale comment;
- name M-8 on the route fact;
- add the N-2 fact (an export event stored without `clippedAbsences` reads null).

**TASK-15002-T returned** on branch `s150-15002-t`, tip `059b7384`: three commits on `d9e39ceb`, in its own worktree `agent-a55b7d1787468c26e`. The report is `.claude/plans/s150/reports/TASK-15002-T-report.md`.

**What it adds, run locally (Unit, non-Docker):**
- R-D1's pin: payroll's request carries both members, with `normModel` as a JSON number;
- the clip list on the result, absent when empty;
- reads of export events stored before S150.

**What it adds for CI only (Docker):**
- the register example's payroll half: 22 lines of 7.00 h, 154.00 h, closing equals opening, and 22 clip rows;
- both events carry the clip list;
- the zero-use day: no `VACATION` line, and the row named;
- the v3-refused replay fact;
- a Smoke extension that proves the composed hop from `/calculate-and-export` to `/evaluate-absence`.

**The assigned items are done.** `EmploymentWindowPayrollTests`' vacations moved off worked days, so the stub's answer is the real rule's. The two comments are corrected and N-2's fact is added.

**Measured:** Unit 1909/1909 (+7), DemoSeed 180, Regression without Docker 185, build 0 errors and 146 warnings, golden check and `src` diff both empty. Five mutations each turn their facts red.

**The Orchestrator's rulings on its findings (2026-12-01):**
- **(a) Mutation ids, ruling M-ID.** The plan's ids `M-1` … `M-47` are the plan's only. A test pass labels any mutation of its own as `<task>/M-<n>`, so TASK-15000-T's M-1 … M-9 read as `15000-T/M-1` … `15000-T/M-9`. The bare "M-8" on `EvaluateAbsenceAllocationRouteTests` must be read as `15000-T/M-8`. The next test task that edits that file relabels it, and CI-M0 reads only the plan's ids.
- **(b) A stale name.** `RestPeriodNotCheckedTests.cs:294` still cites the v3-named marker fact. This goes to TASK-15006, W0's last test task, as a one-line correction.

**Step 5a** is running: Codex (payroll export) and the Fable `reviewer`. 5α follows when an agent slot frees.

**TASK-15003 returned** on branch `worktree-agent-a4f876d9bd7f59e67`, tip `5954cdae`: two commits on `784d8a39`. The report is `.claude/plans/s150/reports/TASK-15003-report.md`, a faithful condensation.

**In plain words.** A vacation, særlige feriedage, care or senior day now counts against its quota by the hours its day actually allowed it, divided by the day's planned hours. That is the same `DayAllocation` the engine's pay line and flex credit use. The count is recomputed whenever something feeding the day changes.

**How it is built.**
- **Transactional reads.** Every recomputation reads configuration on the writer's own transaction: `IAgreementConfigTransactionalLookup`, plus a transactional entry that never touches the request cache (R14, R19, R24).
- **The Skema save** reads the authoritative derivation, the day bound and the child's-sick-day check after its lock, on its own transaction.
- **A settled year** (owner Q3 = A) keeps each booking's own days true. It sets the absolute pending figure, emits one `EntitlementBalanceRevalued` with `UsedDelta` 0, and reports the stored and would-be figures on HR's worklist.
- **Also delivered:**
  - the coverage method (R22) and `AcquireManyAsync` (R26), ready for TASK-15004;
  - the audit mapper (R21);
  - the profile route's helper, moved into a reusable `QuotaUseDeriver`.

**Measured:** build 0 errors and 146 warnings; Unit 1902, DemoSeed 180, Regression without Docker 185; golden check clean. The new SQL was tried on a throwaway PostgreSQL 16.

**Eight declared deviations,** for Step 5a. The notable one is that the divisor is planned hours at 2 dp for every quota row, which changes academics' partial-day use in the 4th decimal.

**One shortcut:** horizon = day in the transactional entry, three configuration reads per weekday. It is Low in W0 and Medium once TASK-15004's publish fans out. The code carries `shortcut(pending)`, **registered and tagged by the Orchestrator at the merge**.

**Eight Docker facts its rule moves.** A full day no longer becomes 2.0 after a fraction drop. These go to TASK-15003-T to re-pin from the spec.

**Found, not fixed:**
- `AbsenceCleared.cs:7`'s remark is stale (data-model's file).
- `AdminEndpoints.cs:3268-3272` is stale (TASK-15004's file).
- There are three more private copies of the work-time interval parser, a QUAL candidate.

**TASK-15003-T** was dispatched in its own worktree. Assigned:
- the eight re-pins, derived from the spec;
- the table gaps (`SENIOR_DAY`, weekend, whole-day-with-work, every code placed);
- ruling M-ID.

**Step 5a on TASK-15002 and its pass, cycle 1** (range `784d8a39..059b7384`):
- **Codex:** **APPROVED**, three NOTEs. Saved verbatim as `.claude/reviews/S150-TASK-15002-5a-codex-c1.raw.md`.
- **Fable `reviewer`:** **APPROVED-WITH-WARNINGS**, one WARNING and six NOTEs. Saved verbatim as `.claude/reviews/S150-TASK-15002-5a-reviewer-c1.md`.
- Neither lens found a wrong result. Both confirm that pay and flex agree per segment by construction, and that the serializer switch is complete.

**The Orchestrator's dispositions (2026-12-01):**
- **WARNING: the `/recalculate` response does not name the cut absences. Fix now.** That is the route HR uses to repair a back-dated norm change, and r3.1 P-3 says a clip is never silent. TASK-15002 adds `ClippedAbsences` to `RetroactiveCorrectionResult` on a fix branch. TASK-15002-T extends `PayrollHalf_BothEventsCarryTheClipList` to read it from the `/recalculate` body.
- **NOTE (both lenses): the two export events' audit rows do not project `clippedAbsences`. Assigned to TASK-15004.** Auditability is an invariant, and TASK-15004 already works in the audit projections. `PayrollExportGeneratedAuditMapper` and `RetroactiveCorrectionRequestedAuditMapper` gain the member, and the catalog rows say so.
- **NOTE (both lenses): the register fact's "fails on master" sentence is half wrong.** Flex is already bounded since TASK-15000, so only the pay-line and clip-list assertions fail at this base. TASK-15002-T rewords the docstring, and its report is corrected.
- **NOTE (Codex): the request facts cover one segment only. Fixed in TASK-15002-T.** It adds a split-period request assertion: each absence call carries its own piece's configuration and entries.
- **NOTE (Fable): nothing pins the clip list on an `UNTRACKED` month's export event. Assigned to TASK-15006** as one Docker fact.
- **NOTE (Fable): the bare M-ids have no named owner. Assigned to TASK-15006,** beside the `RestPeriodNotCheckedTests.cs:294` correction. It relabels bare M-8 in `EvaluateAbsenceAllocationRouteTests` (`:35`, `:225`) and bare M-7 in `DayAllocationCaseTableTests` (`:43`, `:98`) under ruling M-ID.
- **NOTE (Fable, unproven): the Smoke cleanup runs only on success. Fixed in TASK-15002-T:** the delete moves into a `finally`.
- **NOTE (Fable): `EmploymentWindowPayrollTests.cs:646-648` reads the wrong way round. Fixed in TASK-15002-T** ("…is not cut at all").

**TASK-15002's fix-up** is on `s150-15002-fix`, tip `e6f36987`, one commit on `059b7384`. The only file is `RetroactiveCorrectionService.cs` (+15).
- **The change:** `RetroactiveCorrectionResult.ClippedAbsences` is set from the recalculation's result. It is nullable and omitted when null, so a clip-free `/recalculate` body is unchanged.
- **Measured:** build 0 errors and 146 warnings; Unit 1909, Regression without Docker 185; golden check empty.
- **Next:** TASK-15002-T fast-forwarded to it and is making its five test fix-ups. The implementation worktree is pruned.

**TASK-15002-T's fix-ups** are on `s150-15002-t`, tip `40b62c21`: one commit on `e6f36987`, 4 test files, +107 / −9. It fast-forwarded to TASK-15002's fix first.
- **The `/recalculate` body (Docker, CI-pending).** `PayrollHalf_BothEventsCarryTheClipList` reads `clippedAbsences` from the response and requires the event's rows. A new fact, `PayrollHalf_NoClip_RecalculateResponseOmitsClippedAbsences`, requires the key to be absent on a clip-free month. Their mutations are `15002-T/M-1` and `15002-T/M-2`, task-local labels as ruling M-ID asks.
- **Split month (Unit).** `PayrollAbsenceRequestTests.SplitMonth_EachAbsenceCallCarriesItsOwnSegmentsConfigAndEntries`: March splits at a profile change, 37 h, then 32 h. Run locally, it is red when every absence call is given the first segment's configuration, and the other five facts stay green.
- **Smaller fixes:**
  - the red explanation is reworded, and the report's line is corrected by the Orchestrator;
  - the Smoke row's cleanup is an `IAsyncDisposable` used as `await using`, so it also runs on a red path (no literal `finally`, which would have re-indented ~100 lines);
  - the comment now reads "is not cut at all".
- **Measured:** build 0 errors and 146 warnings; Unit 1910; Regression without Docker 185; the `src` diff against `e6f36987` is empty; the golden diff is empty.

**Step 5a cycle 2** (verification of `059b7384..40b62c21`): Codex is running. 5α (the constraint validator, on the whole range `784d8a39..40b62c21`) is running. Fable c2 follows when an agent slot frees.

**5α** on the whole range `784d8a39..40b62c21`: **PASS**.
- Every file is in its task's set, and the pipeline change is a comment only.
- Nothing protected is touched, the dependency direction holds, and no Rule Engine file changed.
- The trailers are present and the golden paths unchanged.

**Step 5a cycle 2** (verification of `059b7384..40b62c21`):
- **Codex:** **APPROVED**, three NOTEs (`.claude/reviews/S150-TASK-15002-5a-codex-c2.raw.md`).
- **Fable:** **APPROVED**, two NOTEs (`.claude/reviews/S150-TASK-15002-5a-reviewer-c2.md`). The agent's output again omitted the `reviewed-by-model` line. The artifact records the model from the `reviewer` definition, as for TASK-15001's c2.
- **The WARNING is closed:** the `/recalculate` response names the event's rows, and a clip-free body omits the key.

**Disposition of the cycle-2 NOTEs: all assigned to TASK-15006 as ruling R-5a-6.** All are in tests, and TASK-15006 already edits these classes.
- **One parenthetical in the red explanation** (both lenses). "Omits config or entries" gives stored hours only when both are missing; with one missing, the month is refused.
- **The split-month fact checks each call's dates fall in its segment, not the exact dates and hours** (Codex). Fable notes the single-segment fact pins completeness. The exact list is cheap, so it is added.
- **The Smoke cleanup** deletes by employee and date, not by the seeded `event_id` (Codex, unproven; Fable shows the seed replaces any row on that key). A failing delete would also hide the first assertion (Fable, unproven). Both are tightened.

**Merged** as `857a29e4` (`--no-ff` of `40b62c21` onto `784d8a39`).
- **The merge's tree equals the tested tip's tree** (`563a2de6`). The agents' gate therefore stands for master: build 0 errors and 146 warnings, Unit 1910, Regression without Docker 185, golden diff empty. No second build was run.
- **The Docker and Smoke facts run at CI-W0.**
- **The audit catalog is unchanged at this merge.** The rows for `PayrollExportGenerated` and `RetroactiveCorrectionRequested` list the projected keys. The clip list is not projected until TASK-15004 (R-5a-1), and those rows change then.

**TASK-15003-T returned** on branch `s150-15003-t`, tip `fc8f0769`: two commits on `5954cdae`. The report is `.claude/plans/s150/reports/TASK-15003-T-report.md`, a faithful condensation.

**In plain words.** The shared case table of worked days now carries each row's quota use, worked by hand. The vacation counter is tested against the same table as the engine's pay and flex lanes, so the three cannot drift. Five rows fill the gaps the plan review found: a senior day, a weekend, a care day sharing its day with work, and two crowded-out cases. The settled-year behaviour of owner ruling Q3 = A is pinned step by step. Every fact checks that used + pending equals the rows' sum after each write.

**Measured, local:**
- **Build:** 0 errors and 146 warnings.
- **Suites:** Unit 1942 (+40); DemoSeed 180; Regression without Docker 185.
- **Diffs:** the golden diff and the `src` diff are both empty.

**Mutations (local):**
- **M-7** turns six facts red.
- **M-44** turns two red. **M-46** turns exactly one red: the stretch-cache fact.
- **Four of the pass's own:** `15003-T/M-1`, `M-2`, `M-3`, `M-5`.
  - Under `15003-T/M-2`, the new senior-day row goes red. The old table could not see that mutation.
- **The five CI-M0 patches** (M-8, M-9, M-10, M-37, M-45) are copied to `.claude/plans/s150/ci-m0/`, each with its expected reds. M-11 to M-13, M-36, M-40 and M-47 are predicted to have no unique red here, because they belong to TASK-15004-T.

**Re-pins and CI-pending facts:**
- **Nine Docker facts re-pinned** (TASK-15003's report listed eight; the ninth is `FractionChange_RevaluationPastCap_...`). Each was re-derived from REF:148 or ruling R2, and each keeps its purpose.
- **Fourteen new Docker facts** are CI-pending.

**Not checked:**
- **26 other Docker files mention revaluation and were not hand-traced.** Both Step 5a lenses are asked to name any that would go red in CI.
- **Several Docker setups are untried:** an ARCHIVED configuration row, entries and work time in one save, a settled-year booking passing the advisory pre-check.

**Step 5a on the stack** `784d8a39..fc8f0769` is running: Codex (legal rule logic: entitlement quotas), the Fable `reviewer`, and 5α.

**5α** on `784d8a39..fc8f0769`: **PASS**.
- Every file is in its task's set, and the `src` and `tests` commits are split.
- Nothing protected changed; dependencies point inward; no Rule Engine file changed.
- Every new SQL is parameterized.
- `Program.cs` gains two DI registrations.
- The trailers are present and the golden paths unchanged.
- The one `shortcut(pending)` is the expected one.

**Step 5a cycle 1 on the TASK-15003 stack.**
- **Codex: BLOCKED** (`.claude/reviews/S150-TASK-15003-5a-codex-c1.raw.md`).
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15003-5a-reviewer-c1.md`).
- Neither lens found a wrong figure in the settled-year mechanics, the transactional reads, or the coverage and lock building blocks.

**The Orchestrator checked three of Codex's claims in the code, and all hold:**
- **BLOCKER 1: the academic day is rounded two ways.** For an ANNUAL_ACTIVITY (academic) employee the vacation counter takes planned hours as 7.4 × fraction rounded half away from zero. The pay engine uses `DayNorm`, half to even. At a midpoint fraction such as 0.325 (2.405 h) the counter plans 2.41 and the engine 2.40. A 1.20 h vacation then counts 0.4979 instead of 0.5000. The Skema day bound shares the counter's rounding, so that half of the mismatch is older than this sprint.
- **BLOCKER 2: a mixed save judges its whole change.** A save that books something new also judges the derived rise of a re-posted, unchanged row. N-1 (a) says derived rises are never gated. Fable recorded the same behaviour as a NOTE ("the conservative choice").
- **WARNING: `SkemaQuotaResaveTests` Q6 goes red in CI** (expected 26.0, now 14.0). Fable found it too.

**Fable adds three test WARNINGs:**
- Two hand-made test schemas lack `pending_used_delta`, so four existing Docker facts would crash in CI.
- The settled year's authoritative in-lock gate has no fact that can fail without the advisory check failing first.
- Three existing facts now pass for the wrong reason.

The lenses disagree, so the findings went to the `adjudicator` for rulings.

**The adjudicator's rulings on TASK-15003's Step 5a cycle 1** (2026-12-01; verbatim in `.claude/reviews/S150-TASK-15003-5a-adjudication-c1.md`, verdict RULED). No owner question now.

*Codex's two blockers are upheld, and both are fixed now by `backend-infrastructure`:*
- **R-5a-7: academic rounding is fixed at the source.**
  - The three ANNUAL_ACTIVITY fallbacks in `ConsumptionCalculator` return `DayNorm.ForWeekday(37, fraction)`, the engine's own figure. `RoundBasisTwoDp` becomes half-to-even.
  - The vacation counter, the Skema day bound, the full-day guard and the advisory check then all agree with pay (REF:132 item 7).
  - At midpoint fractions (0.025, 0.325, …) the academic day drops 0.01 h. No existing pin moves.
- **R-5a-8: the gate judges only what the save books, less what it gives back.**
  - The judged change J adds the created or raised rows and every give-back (clears, rows posted at lower hours). It excludes the change of a row re-posted at the same hours, and of a row the save does not post.
  - It is one public pure function on `QuotaUseDeriver`, called by both the advisory and the in-lock check. A settled year judges used + pending-before + J.
  - TASK-15003's deviation 4 (the whole signed change) is not accepted. Source: N-1 (a) as ruled at refinement c2 ("a rise from another row's edit on the day" is ungated).
  - **What is given up:** a side-effect fall on an unchanged row does not make room for a booking in the same save; a second save does.

*All of Fable's test WARNINGs are fixed now by `test-qa`:*
- **R-5a-9:** the two cut-down test schemas gain `pending_used_delta`, with a census of every copy.
- **R-5a-10:** `SkemaQuotaResaveTests` Q6 is re-pinned: 26 half days, so the halving reaches 26.0 > 25.
- **R-5a-11:** two facts on an always-allowing stub, so the settled year's in-lock gate can fail on its own. Mutation `15003-T/M-<n>` joins CI-M0, amending ruling M-ID's last clause.
- **R-5a-12:** the three facts that passed for the wrong reason, and `PayInputsLockTimingTests`, get bookings that actually move.

*The NOTEs:*
- **R-5a-13: stale comments.**
  - TASK-15003's agent: three in `SkemaEndpoints` and `ConsumptionCalculator`.
  - The Orchestrator: `AbsenceCleared.cs:6-8`, comment only, in the fix range.
  - TASK-15004: `AdminEndpoints.cs:3267-3272`, already R-5a-2.
  - `test-qa`: the re-pinned tests' text.
- **R-5a-14:** the ADR-032 amendment (D1, D3, D4) is the Orchestrator's, at the merge.
- **R-5a-15:** F12 is worded "Low in W0; at least Medium after TASK-15004, set on a measured figure", with the multiplier stated. TASK-15004 reports the measured count.
- **R-5a-16:** the pooled agreement-history read in `QuotaUseDeriver.GroupAsync` goes to TASK-15004 (pass the agreement in hand where it is the writer's own write) and TASK-15004-T (the evidence fact).
- **R-5a-17:** TASK-15003's agent traces whether the unguarded profile read on a clear can throw for a reachable employee.
- **R-5a-18:** the balance screen and a settled year's pending.
  - The adjudicator reads `BalanceEndpoints.cs:370-383` as serving remaining 0 for a settled year.
  - The Orchestrator traces every balance surface before any owner question. A `trace` agent is running.
- **R-5a-19:**
  - **This stack alone is not a checkpoint.** A settlement reversed before TASK-15004 keeps its pending; M-11 closes that.
  - R24's pin goes into F12's upgrade condition.
  - A TASK-15004-T heads-up (two hand-off facts that will move).
  - **For TASK-15050's brief:** the engine plans an academic day from the configuration's weekly hours, the Backend from 37. Confirm they cannot diverge when the divisor is rebuilt.
- **R-5a-20:** deviations 1, 2 and 5–8 accepted; 3 as amended by R-5a-7; 4 replaced by R-5a-8.

*How the rest runs:*
- **R-5a-21, the order:** `backend-infrastructure` (one `src` commit), then the Orchestrator's comment, then `test-qa` (one `tests` commit).
  - The new facts: academic midpoint parity; J's pure function; the mixed save in both shapes (re-posted and not); R-5a-11's two.
  - The five CI-M0 patches are regenerated against the new tip.
  - The Orchestrator runs it as in TASK-15002: a fix branch `s150-15003-fix` from `fc8f0769` in TASK-15003's worktree, then the paired pass fast-forwards onto it. The history is the same single line the ruling asks for.
- **R-5a-22:** cycle 2 verifies the fix range on both lenses, with a fixed wider read: both gate sites whole, every caller of the full-day figure, the patches, and "advisory never refuses what in-lock accepts". 5α reruns on the whole range.

**Brief edits made now:**
- `TASK-15004.md` gains R-5a-15 and R-5a-16. Its authorized files gain `QuotaUseDeriver.cs`, for the agreement parameter only.
- `TASK-15004-T.md` gains R-5a-16's evidence fact and R-5a-19's heads-up.
- **Dispatched:** TASK-15003's agent is resumed on the fix.

**R-5a-18's trace returned (a `trace` agent; read-only, against `fc8f0769`): no owner question.**
- **No balance surface reads `pending_used_delta`, so none can contradict the booking check.**
- **A settled year shows "0 left":**
  - on `/summary` (`BalanceEndpoints.cs:370-383`);
  - on the year overview's today-tile (`:1340-1346`).
- **The year overview's monthly `saldo`** counts the booked rows live and reads neither `used` nor pending (`:1072-1121`).
- **The Skema month GET** serves no balance.
- **The only figure that includes pending is the refusal text.** It is built from the 422 body (`SkemaPage.tsx:88-90`).
- **The case the NOTE described cannot occur:** a screen saying "1.5 left" while the check refuses 1.0.
- **"0 shown" against a check that can still admit a booking up to the cap** is the settled-year display ruled at S138. It is older than this sprint.

**One related defect the trace found, fixed now (Orchestrator ruling R-5a-23).**
- **The defect:** the quota refusal's `remaining` leaves carryover out, while the gate adds it back. Example: used 24, pending 2.5, carryover 2, a 1.0 booking. The gate refuses correctly, at 27.5 > 27, but the screen says "Du har −1,5 dage tilbage" when 0.5 is left.
- **Where:** `SkemaEndpoints.cs` ~`:3525` against `:3377-3385`, and the same on the open-year path (~`:3428-3431`).
- **The fix:** every refusal states the figures the gate judged. `requested` is J. `remaining` is cap + carryover − the would-be use before the save, never below 0. The body's shape is unchanged.
- **Who:** sent to TASK-15003's agent as an addendum to R-5a-8, because it rewrites the same lines.

**The grid sends only cells the employee edited** (`SkemaPage.tsx:1030-1051`, `:905-921`; `saveMonth` is unused by pages). An unchanged cell is re-sent only when retyped with the same value, which in a settled year appends one worklist trigger. That is R15 as written; no action, as the adjudicator's section 3 declined it.

**TASK-15003's fix-up returned** on `s150-15003-fix`, tip `80c08655`: one `src` commit on `fc8f0769`, three files, +288 / −162.
- **R-5a-7: the academic day.**
  - A private `AcademicDayHours` returns `DayNorm.ForWeekday(37, fraction)` for all three fallbacks, and `RoundBasisTwoDp` rounds half to even.
  - At 0.325 the day is 2.40, so 1.20 h counts 0.5000. At 0.335 the advisory 1.24 ÷ 2.48 equals the recorded 0.5000.
- **R-5a-8: one judged change for both checks.** `QuotaUseDeriver.JudgeChange` is called through one builder, `SkemaEndpoints.JudgeSave`, by the advisory and in-lock checks.
  - **Open year:** judged in the one guarded statement, by passing the cap `guardCap + (Δ − J)`.
  - **Settled year:** judged on used + pending before + J.
  - **Codex's case:** succeeds in both shapes, and a 3.6 h booking is refused in both.
- **R-5a-23:** every refusal states `requested` = J and `remaining` = max(0, cap + carryover − would-be use before), through one helper. No existing test pins those figures.
- **R-5a-13:** its three remarks are rewritten.
- **R-5a-17, no code change.** The resolver cannot throw at the clear's in-lock read for a row booked through the product's writers:
  - Organisation rows start at 0001-01-01 and transfers leave no gap.
  - Agreement-code rows never move their start later.
  - Every quota booking resolves its own day through the same resolver before the lock.
  - Only data written outside the writers reaches it, and the house rule then fails loud with a 500.
- **Measured:** build 0 errors and 146 warnings; Unit 1942; Regression without Docker 185; golden check empty. No test turned red.
- **Found, not fixed:** `SkemaQuotaBreachException`'s docs; `ComputeAsync`'s `fullDayOnlyRowIndices` parameter no longer changes any figure, a candidate to retire.

**The Orchestrator's comment-only commit** `40a34d02` on the same branch (Backend project build: 0 warnings, 0 errors):
- **R-5a-13:** `AbsenceCleared.cs`'s remark now says what a clear does in an open and in a settled holiday year.
- **The exception's docs:** `SkemaQuotaBreachException`'s docs now state the figures both throw sites pass.

**TASK-15003-T** was resumed for its round. Its scope:
- **Fast-forward** to `40a34d02`.
- **The test rulings R-5a-9 to R-5a-13.**
- **New facts:**
  - academic midpoint parity;
  - `JudgeChange`;
  - the mixed save in both shapes and the 3.6 h refusal;
  - R-5a-23's refusal with carryover.
- **CI-M0:** the five patches regenerated, plus the new in-lock mutation.

**TASK-15003-T's fix-up round returned** on `s150-15003-t`, tip `f7df9bc0`: one `tests` commit on `40a34d02`, 13 files, +602 / −70. The report is `.claude/plans/s150/reports/TASK-15003-T-fixup-report.md`.
- **R-5a-9:** both cut-down schemas gain `pending_used_delta`. The census finds 2 hits, both now fixed.
- **R-5a-10:** Q6 is re-pinned on 26 half days.
- **R-5a-11:** two facts on an always-allow stub, so the settled year's in-lock gate can fail on its own. Their mutation `15003-T/M-6` has a unique red, the first fact, which M-9 leaves green.
- **R-5a-12:** the facts that passed for the wrong reason are re-seeded:
  - 2.96 h / 0.5 on the 0.8 day;
  - 3.7 h / 0.5 outside the window;
  - the past-cap fact on 26 half days stepping over Easter 2025, with its SQL helper removed;
  - `PayInputsLockTimingTests` on rows that move.
- **New Unit facts, run locally:**
  - **`AcademicDayParityTests`:** at 0.325 every Backend entry gives 2.40, the engine's figure, and 1.20 h counts 0.5000. At 0.335 the advisory and recorded figures are both 0.5000.
  - **`QuotaJudgeChangeTests`:** six facts covering every inclusion and exclusion of J.
  - Each has a task-local mutation (`15003-T/M-7`, `M-8`, `M-9`), and every one turned its facts red.
- **New Docker facts (CI-pending):**
  - the mixed save, in both shapes, ending at used 25.0572;
  - the 3.6 h booking refused in both shapes, with nothing written;
  - the carryover refusal: `remaining` 1.0, and 0 rather than −0.5.
- **CI-M0:** the five patches are regenerated against `40a34d02`, plus the task-local `15003-T/M-6`. They are stored as `.claude/plans/s150/ci-m0/plan-M-<n>.by-15003-T.at-40a34d02.patch` and `task-local-15003-T_M-6.at-40a34d02.patch`. The earlier copies were replaced; their names did not say whose id each was. M-8 turns the not-re-posted mixed twin red, as the ruling asks.
- **Measured:** build 0 errors and 146 warnings; Unit 1950; DemoSeed 180; Regression without Docker 185; the `src` and golden diffs are empty.

**Step 5a cycle 2** (R-5a-22: verification of `fc8f0769..f7df9bc0` with the fixed wider read) is running on Codex and Fable. 5α is re-running on the whole range `784d8a39..f7df9bc0`.

**5α rerun** on the whole range `784d8a39..f7df9bc0`: **PASS**.
- The Orchestrator's commit `40a34d02` changes comments only.
- The one `shortcut(pending)` is still the expected one.

**Step 5a cycle 2 on the TASK-15003 stack** (verification of `fc8f0769..f7df9bc0`):
- **Codex: BLOCKED** (`.claude/reviews/S150-TASK-15003-5a-codex-c2.raw.md`). Both cycle-1 blockers are closed. One new BLOCKER came out of R-5a-22's wider read: the advisory check can still refuse what the in-lock check accepts.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15003-5a-reviewer-c2.md`; the agent wrote the `reviewed-by-model` line this time).
  - Both blockers and all four cycle-1 WARNINGs are closed.
  - Two new test WARNINGs:
    - the open-year in-lock gate has no fact that can fail;
    - the carryover refusal fact exercises the pre-check, not the two in-lock sites R-5a-23 fixed.

**Codex's new case, checked by the Orchestrator in the code:**
- **Two premises hold:**
  - The save rejects only hours ≤ 0, so absence hours of 3 decimals are accepted (`SkemaEndpoints.cs:971-992`).
  - The day bound uses unrounded worked hours, while `DayAllocation` rounds them to 2 decimals before forming the room.
- **The case:** work 3.706 h plus vacation 3.694 h passes the bound. The allocation then gives the vacation 3.69, so the advisory J is 0.4992 and the in-lock J is 0.4986. At used 24.501 against a cap of 25, the advisory check refuses a save the lock would accept.
- **The Orchestrator's working:** with absence hours of at most 2 decimals the gap cannot occur, because rounding never lifts worked hours above a 2-decimal ceiling they do not exceed. It needs absence hours with more than 2 decimals.
- **The lenses disagree** (Fable argued the gap cannot occur), so the findings went to the `adjudicator` with three fix options:
  - (a) the advisory check derives its days with the shared allocation;
  - (b) the save refuses absence hours with more than 2 decimals;
  - (c) the day bound uses the allocation's rounding.

**The adjudicator's rulings on cycle 2** (2026-12-01; verbatim in `.claude/reviews/S150-TASK-15003-5a-adjudication-c2.md`, RULED). No owner question.

*Codex's BLOCKER is upheld:*
- **R-5a-24: the fix is option (c), in the day bound.** `FindPaidAbsenceDayBoundBreachAsync` rounds worked hours as the allocation does, with `AllocationBalance.Round`. A save the bound accepts then has every paid row allocated its stored hours, so the advisory and in-lock checks count the same days for every input.
  - **What it gives up:** a band under one hundredth of an hour flips. Work 3.706 h + vacation 3.694 h is now refused, and 3.69 fits. Work 3.704 h + 3.70 h is now accepted.
  - **A side benefit:** it also removes an unregistered mismatch where payroll clipped an accepted save by under 0.01 h.
  - **The brief:** TASK-15003's "never what it computes" sentence gains the exception, `TASK-15003.md:125`.
- **R-5a-25:** (a) is larger and leaves the bound disagreeing with pay; (b) covers only newly posted rows and adds a 400 with no screen message. Neither is taken.

*Fable's cycle-2 parity argument was false at `f7df9bc0`* ("a save the lock accepts has every quota row allocated its stored hours"). R-5a-24 makes it true (R-5a-33).

*The tests:*
- **R-5a-26:** tests for R-5a-24:
  - the 3.706 + 3.694 refusal, the 3.704 + 3.70 acceptance, and the parity case at used 24.501, all Docker;
  - a Unit allocation table of 3-decimal cases;
  - one task-local mutation.
- **R-5a-27: Fable's two WARNINGs are upheld.**
  - An open-year in-lock fact on the always-allow host: carryover 3.0, used 27.0, two days, giving `requested` 2.0 and `remaining` 1.0.
  - A settled-year in-lock fact with carryover above 0.
  - Two task-local mutations.

*The NOTEs:*
- **R-5a-28:** stale comments. Two in `SkemaEndpoints` go to the agent. `EntitlementMapping.cs:40-41` goes to the Orchestrator.
- **R-5a-29:** task-local mutation ids take their own series. `15003-T/M-8` and `M-9` become `15003-T/L-1` and `L-2`; the new ones are `L-3` to `L-5`. `15003-T/M-6` and `M-7` keep their names.
- **R-5a-30:** "a settled year with no balance row but bookings" stays a hypothesis. TASK-15004's brief gains the census question.

*The run:*
- **R-5a-31, the order:**
  1. The Orchestrator fast-forwards `s150-15003-fix` to `f7df9bc0`.
  2. `backend-infrastructure` makes one `src` commit.
  3. The Orchestrator makes the `EntitlementMapping` comment.
  4. The paired pass fast-forwards.
  5. `test-qa` makes one `tests` commit and regenerates every CI-M0 patch.
- **R-5a-32:** cycle 3 verifies `f7df9bc0..<new tip>` on both lenses.
  - The fixed wider read: the bound whole at both call sites; every reader of `WorkedHoursOnDay`; the claim, attacked with kept rows, full-day-only rows and unpaid leave; the patches.
  - 5α reruns.
  - A third parity blocker returns to the adjudicator before any fix.
- **R-5a-33, the records:**
  - ADR-043 D2 gets a note at the merge: "the bound reads worked hours at 2 decimals, as the allocation does".
  - TASK-15005's brief gains the on-screen mirror check, written now.
  - **For TASK-15050's brief:** keep that rounding when the planned figure is rebuilt.

**Declined by the adjudicator and noted here:**
- Refusing absence hours with more than 2 decimals at the save, kept as optional hardening for the ROADMAP parking lot.
- An unproven hypothesis for the next quality sweep: hours typed with more than 4 decimals are stored rounded in the projection (`NUMERIC(8,4)`), while the event keeps the typed value.

**Done now:**
- The fix branch is fast-forwarded to `f7df9bc0`.
- TASK-15003's agent is resumed on R-5a-24 and its half of R-5a-28.
- `TASK-15003.md:125`, `TASK-15004.md` (R-5a-30) and `TASK-15005.md` (R-5a-33) are edited.

**R-5a-31 executed.**
1. **The Orchestrator fast-forwarded `s150-15003-fix`** to `f7df9bc0`.
2. **TASK-15003's agent made `91a88b33`** (two files, +40 / −24).
   - `FindPaidAbsenceDayBoundBreachAsync` judges `AllocationBalance.Round(worked)`, and its refusal body's `workedHours` and `maxHours` carry the rounded figures.
   - Its half of R-5a-28 is done: two remarks in `SkemaEndpoints`.
   - The `QuotaUseDeriver` class doc now says the bound and the allocation round worked alike.
   - The other readers of `WorkedHoursOnDay` are unchanged: the call-home rule's `> 0`, step 2c's `DeriveDay`, which rounds for itself, and the child's-sick chain.
   - **Gate:** build 0 errors and 146 warnings; Unit 1950; Regression without Docker 185; golden check empty; no test red.
3. **The Orchestrator committed `679c6795`,** comments only. R-5a-28's `EntitlementMapping.StandardDayHours` remark now names the academic day as `DayNorm.ForWeekday(37, fraction)`. The Backend project builds with 0 warnings and 0 errors.
4. **`s150-15003-t` was fast-forwarded** to `679c6795`.
5. **TASK-15003-T was resumed** on R-5a-26, R-5a-27, R-5a-29 and the regenerated CI-M0 patches.

**TASK-15003-T's second fix-up round returned** on `s150-15003-t`, tip `6adadc0a`: one `tests` commit on `679c6795`, 4 files, +200 / −2. The report is `.claude/plans/s150/reports/TASK-15003-T-fixup2-report.md`.
- **R-5a-26:**
  - Refusal: work 3.706 + vacation 3.694 gives the bound's 422 with `workedHours` 3.71 and `maxHours` 3.69, and writes nothing.
  - Acceptance: 3.704 + 3.70 gives 200 and records 0.5000.
  - Parity on both hosts at used 24.501: 200, with used 24.9996.
  - A Unit room table of 9 rows.
  - Mutation `15003-T/L-3` (rounding removed).
- **R-5a-27, on the always-allow host:**
  - The open-year in-lock fact with carryover: `requested` 2.0, `remaining` 1.0. Red under `15003-T/L-4` (J dropped) and `L-5` (carryover dropped).
  - A settled-year in-lock fact with carryover: 26.5 ≤ 28 is accepted; 28.5 > 28 is refused, with `remaining` 1.5.
- **R-5a-29:** local `M-8` and `M-9` become `15003-T/L-1` and `L-2`. The earlier task-local `15003-T/M-1`, `M-2`, `M-3` and `M-5` are not in CI-M0 and keep their names; the Orchestrator rules them left as they are.
- **CI-M0:** nine patches regenerated against `679c6795`. The Orchestrator copied them to `.claude/plans/s150/ci-m0/` as `plan-M-<n>.by-15003-T.at-679c6795.patch` and `task-local-15003-T_<id>.at-679c6795.patch`, and removed the `40a34d02` copies. All nine pass `git apply --check` at the tip.
- **Measured:** build 0 errors and 146 warnings; Unit 1959; DemoSeed 180; Regression without Docker 185; the `src` and golden diffs are empty.

**Step 5a cycle 3** (R-5a-32: verification of `f7df9bc0..6adadc0a` with the fixed wider read) is running on Codex and Fable. 5α is re-running on `784d8a39..6adadc0a`.

**5α rerun** on `784d8a39..6adadc0a`: **PASS**. Both Orchestrator commits (`40a34d02`, `679c6795`) change comments only.

**Step 5a cycle 3 on the TASK-15003 stack** (verification of `f7df9bc0..6adadc0a`). Both lenses return APPROVED-WITH-WARNINGS, and neither reports a BLOCKER.

**Codex** (`.claude/reviews/S150-TASK-15003-5a-codex-c3.raw.md`):
- **Its finding:** the rounding fix closes the cycle-2 gap. It found no further concrete parity failure "under unchanged configuration and state".
- **WARNING:** one colour-table cell is wrong. The new settled carryover fact is red under the plan's M-9.
- **NOTEs:** the parity comments overstate the claim for kept whole-day rows, which is harmless to J; and one test comment's L-5 description is wrong.

**Fable** (`.claude/reviews/S150-TASK-15003-5a-reviewer-c3.md`; the header line was again omitted and is recorded from the agent's definition):
- **WARNING 1: a parity case for whole-day codes.** When the dated entitlement config misses on the booked date, the whole-day rule and the senior age gate are skipped. Two half-day whole-day bookings can then share a day. The pre-check counts 0.5, while the lock records 1.0 or 0.
  - **Checked by the Orchestrator, and the premise holds:** `isFullDayOnly = cfg?.FullDayOnly ?? false`, and a new config can only start today.
  - Fable rates it a WARNING and leaves it to R-5a-32.
- **WARNING 2:** the same colour cell as Codex's.
- **NOTEs:** a midpoint row for the Unit room table; the "unique red" wording; call-home with under 0.005 h of work; the older task-local ids.

**Next:** the findings went to the `adjudicator`, as R-5a-32 requires for a parity case.

**The adjudicator's rulings on cycle 3** (2026-12-01; verbatim in `.claude/reviews/S150-TASK-15003-5a-adjudication-c3.md`, RULED). No owner question.

*Fable's whole-day case:*
- **R-5a-34: upheld as the third parity case under R-5a-32, and fixed before the merge.** It stays a WARNING in the record, because no seed produces that configuration.
  - The loophole dates from S73: a half care or senior day on a date with no dated configuration.
  - The disagreement is new: TASK-15003's "1.0 by code" creates it.
- **R-5a-35: Fable's fix.** One predicate decides whole-day: the dated flag, or the code being in `AbsenceClassification.FullDayOnlyTypes`. It is used at three sites:
  - the guard before the transaction;
  - the index helper that feeds the in-lock guard;
  - the month catalogue.

  This changes nothing for an existing configuration: the database refuses a care or senior config without the flag, and the seeds carry it. The save then enforces owner ruling D-A the way pay and the count already do. Option (a) is declined again.
- **R-5a-36:** the parity comments state the claim precisely. Every posted paid row is allocated its stored hours. A kept whole-day row may be allocated more or less, but its use stays 1.0, and kept rows are outside J.

*The tests and records:*
- **R-5a-37, tests:**
  - a CARE_DAY config dated after the booking: 3.7 h is refused, and 7.4 h records 1.0;
  - the catalogue serves `fullDayOnly` true;
  - mutation `15003-T/L-6`;
  - a census of tests that rely on "a miss means not whole-day".
- **R-5a-38: the colour cell is corrected.** The settled carryover fact is red under the plan's M-9. The Orchestrator corrected the report's cell with a footnote; the fact's comment goes to `test-qa`.
- **R-5a-39 and R-5a-40:**
  - a midpoint row (worked 0.025, paid 7.38) in the Unit room table;
  - "unique red" becomes "distinct pattern".
- **R-5a-41:** the older `15003-T/M-*` ids stay as they are. Any id prefixed `15003-T/` is task-local.
- **R-5a-42:** call-home with under 0.005 h of work needs no code change. TASK-15005's mirror item gains a note.
- **R-5a-43, records:**
  - **A new QUAL row (Medium), at the merge:** on a date no SENIOR_DAY config covers, the senior age gate is skipped, while the quota check falls back to the open config. It dates from S59 and is not fixed here.
  - **The ADR note at the merge:** the Skema whole-day rule follows the code for care and senior days, and the config flag for any other type.
  - **Codex's cycle-3 clearance was scoped** to "unchanged configuration and state". Fable's case sits outside that scope.

*The run and the merge:*
- **R-5a-44, the order:**
  1. `backend-infrastructure` makes one `src` commit.
  2. `test-qa` makes one `tests` commit, regenerates every patch, adds L-6 and redoes the colour table.
  - The Orchestrator runs it as before, on the fix branch fast-forwarded to `6adadc0a`, so the history stays one line.
- **R-5a-45: cycle 4 is one short verification on both lenses.** The Orchestrator may not self-verify.
  - It reads the predicate and its three call sites.
  - It attacks the claim with a posted whole-day row beside a kept one.
  - It checks L-6 and the patches.
  - 5α reruns.
  - A parity finding returns to the adjudicator. Cycle 5 is the last.
- **Merge condition:**
  - R-5a-35 to R-5a-40 committed;
  - cycle 4 APPROVED or APPROVED-WITH-WARNINGS on both lenses, with no parity finding;
  - 5α passing.

**Done now:**
- the fix branch is fast-forwarded to `6adadc0a`;
- TASK-15003's agent is resumed on R-5a-35 and R-5a-36;
- the report's colour cell is corrected;
- `TASK-15005.md` gains R-5a-42 and R-5a-35. The latter clarifies that the screen's room keeps its two-type constant, which is the code side of the server's rule.

**TASK-15003's cycle-3 fix `1407c4ea`** is on `6adadc0a`: two files, +66 / −30.

**What it changes:**
- **R-5a-35:** `IsWholeDay(absenceType, datedFlag) => datedFlag || AbsenceClassification.FullDayOnlyTypes.Contains(absenceType)` is used at the guard before the transaction, at the index helper that feeds the in-lock guard, and at the month catalogue.
- **R-5a-36:** five remarks now state the posted/kept claim.

**The config check:**
- Every seeded CARE_DAY and SENIOR_DAY config carries the flag from 0001-01-01: five agreements × OK24 and OK26, plus the default factory. The database CHECK forbids a false flag.
- So nothing changes on seeded data.

**Found along the way: the no-config state is reachable through the product.** An admin's soft-delete of a care or senior config closes it from today, and neither delete endpoint refuses these two types (`EntitlementConfigEndpoints.cs:688` → `:796`; `AgreementEntitlementEndpoints.cs:577` → `:712`).
- **Before this fix:** a part-day care or senior day after such a delete was accepted, while pay and the count treated it as 1.0.
- **Now:** it is refused.
- **R-5a-43's QUAL row widens to cover it** (Orchestrator, at the merge): on a date no care or senior config covers, the senior age gate and the quota's dated reads have not been traced.

**Measured:** build 0 errors and 146 warnings; Unit 1959; Regression without Docker 185; golden check empty; no test red.

**Found, not fixed:** `Endpoints/Helpers/FullDayOnlyGuard.cs:17` keeps its own `["CARE_DAY", "SENIOR_DAY"]` list instead of `AbsenceClassification.FullDayOnlyTypes`. This is Low (drift risk), below the QUAL floor, so it is recorded here only.

**Next:** `s150-15003-t` was fast-forwarded to `1407c4ea`, and TASK-15003-T was resumed on R-5a-37 to R-5a-41. Its census includes restoring the purpose of `FullDay_CrossOkVersion_GuardReadsAbsenceDatedOkConfig`, which the code clause now makes pass regardless.

**TASK-15003-T's third fix-up round returned** on `s150-15003-t`, tip `6c1c911a`: one `tests` commit on `1407c4ea`, 3 files, +82 / −3. The report is `.claude/plans/s150/reports/TASK-15003-T-fixup3-report.md`.
- **R-5a-37: a fixture with no dated config covering the date.** AC's CARE_DAY configs are moved to `effective_from` 2099. This is the dated-read state a soft-delete leaves; the quota path's open read still finds the config. Three facts use it, plus mutation `15003-T/L-6`:
  - a 3.7 h CARE_DAY is refused with 422 `absence_full_day_only`, `requiredHours` 7.4;
  - a 7.4 h CARE_DAY records 1.0;
  - the catalogue serves `fullDayOnly` true.
- **The census.** Only `FullDay_CrossOkVersion_GuardReadsAbsenceDatedOkConfig` closes a CARE_DAY config.
  - It still passes, but it no longer discriminates. Its docstring now says what it proves.
  - **Orchestrator ruling:** the lost discriminator is accepted as a residual and recorded here. Restoring it needs a type that is whole-day only by its config flag. None is seeded, and the agent could not show a safe fixture for one.
  - The dated flag read now matters only for such a type. Cycle 4's lenses are asked to weigh this.
- **R-5a-38:** the red conditions are corrected.
- **R-5a-39:** two midpoint rows (worked 0.025).
- **R-5a-40:** "distinct pattern".
- **CI-M0:** ten patches against `1407c4ea`, stored as `.claude/plans/s150/ci-m0/*.at-1407c4ea.patch`. All pass `git apply --check` at the tip.
- **Measured:** build 0 errors and 146 warnings; Unit 1961; DemoSeed 180; Regression without Docker 185; the `src` and golden diffs are empty.

**Step 5a cycle 4** (R-5a-45: a short verification of `6adadc0a..6c1c911a`) is running on Codex and Fable. 5α is re-running on `784d8a39..6c1c911a`.

**5α rerun** on `784d8a39..6c1c911a`: **PASS** (12 commits).

**Step 5a cycle 4 on the TASK-15003 stack** (R-5a-45: a short verification of `6adadc0a..6c1c911a`): no parity finding on either lens.
- **Codex: APPROVED**, three NOTEs (`.claude/reviews/S150-TASK-15003-5a-codex-c4.raw.md`).
  - It attacked the claim with a posted and a kept whole-day row, two whole-day codes, a whole-day row with work, and ordinary rows before kept whole-day rows. "No concrete advisory-refuses/in-lock-accepts case survives."
  - The predicate and its three sites agree. The 2099 fixture is sound. L-6 removes exactly the clause it tests. All ten patches are consistent.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15003-5a-reviewer-c4.md`).
  - It traced seven attack cases, and the claim holds in each.
  - One WARNING, explicitly not merge-blocking: the cross-OK fact no longer protects the dated version read. Fable gave a concrete flag-only fixture, and asked that this be owned work, not a closed residual.
- **The merge condition of R-5a-45 is met:** both lenses at APPROVED or APPROVED-WITH-WARNINGS with no parity finding, and 5α passes.

**The Orchestrator's dispositions (2026-12-01):**
- **Comment NOTEs, fixed in an Orchestrator comment-only commit `f5c1e68a`:**
  - Codex c4 NOTE 1: a kept whole-day row's use is 1.0 when it is allocated above 0, otherwise 0. Four remarks.
  - Codex c4 NOTE 3: the catalogue DTO's `FullDayOnly` carries `IsWholeDay`.
  - Fable c4: a stale line reference.
  - The same commit registers the transactional entry's shortcut as `shortcut(F12)`.
  - Only comment lines change. Step 7a's dual-lens review covers the commit.
- **Test leftovers, assigned to TASK-15006 as R-5a-46** (in its brief):
  - Fable's WARNING: restore the cross-OK discriminator with a VACATION flag-only fixture, plus its own mutation.
  - The catalogue fact's name.
  - The fixture docstring, and one soft-delete fact.

**The stack's gate (plan item 7: the later-merging stack merges master first):**
- **Merge:** master (`c7a2e17c`, TASK-15002 merged) went into `s150-15003-t` as `4d48fd0f`, with no conflicts.
- **Gate on the merged tree, run by the Orchestrator one at a time:** build 0 errors and 146 warnings; Unit **1969** (1961 + TASK-15002's 8); DemoSeed 180; Regression without Docker 185; golden check empty.

**REGEN `4903c6b8`.** `dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`: the worklist row gains `storedUse` and `wouldBeUse`.

**TASK-15005 (`ux`) dispatched,** stacked on `4903c6b8` in its own worktree, branch `s150-15005`.
- It links `frontend\node_modules` to the main checkout's copy by a junction, and runs no `npm install` (disk).
- The junction is unlinked at prune time.
- **The stack merges after TASK-15005** (build, 5α on the union, Fable 5a; no Codex row), so master's `tsc` is never red.
- **Records owed at that merge:**
  - the F12 register row;
  - the `EntitlementBalanceRevalued` catalog row;
  - the QUAL rows: R-5a-43 (the senior age gate and the no-config state, including soft-delete), and the parser copies;
  - the ADR-032 S150 note (R-5a-14, R-5a-35);
  - the ADR-043 D2 note (R-5a-33);
  - the ledger rows.

**Worktrees.** TASK-15003's implementation worktree is pruned. Its branches are contained in `s150-15003-t` and are deleted at the merge.

**TASK-15005 returned** on `s150-15005`, tip `965281a0`: two commits on the REGEN commit `4903c6b8`, 7 frontend files, +234 / −5. The report is `.claude/plans/s150/reports/TASK-15005-report.md`.

**In plain words.** The Skema screen's day total now counts absences the way payroll does: at most the day's room, and a care or senior day takes the whole room. A 7.0 h day with 7.4 h of vacation shows 0,0, not +0,4. The browser is tested against the same shared table as the engine and the vacation counter. HR's follow-up list shows "Skema gemt" and a settled year's stored and would-be use.

**What it measured and checked:**
- **Frontend tests:** 1435/1435 across 123 files. That is +26 against S149's 1409; the base was not re-run.
- **Gate:** `tsc`, lint, `typecheck:e2e` and build all at 0. No `src`, `tests` or `docs` diff.
- **Mutations:** M-14 turns 17 tests red. M-15 turns 2 red; it was emulated by adding VACATION to the two-type constant, because `computeDayDiffs` takes no flag.

**Two brief contradictions, both resolved in the task:**
- The stored and would-be figures are on the per-trigger DTO, not the row, so they are shown per trigger.
- An old SkemaGrid pin of the unbounded total (+0,6) now reads 0,0, and a work-only +0,6 day replaces it.

**Two ruling items with nothing to change:**
- R-5a-42: no on-screen mirror of rule B exists.
- R-5a-33: worked is already at 2 decimals in `periodsTotalHours`, so its case is kind R and cannot discriminate.

**Now running:** 5α on the union `784d8a39..965281a0`, and Fable's Step 5a on `4903c6b8..965281a0`. The plan has no Codex row for this task.

**5α on the union `784d8a39..965281a0`: PASS** (25 commits).
- TASK-15005 touched only its seven frontend files.
- `f5c1e68a` changes comments only.
- The REGEN touches only `openapi.json`.
- `api-types.ts` differs only by the two generated members.
- `shortcut(pending)` is gone, and `shortcut(F12)` is in place; its register row is owed at the merge.

**Step 5a on TASK-15005: Fable APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15005-5a-reviewer-c1.md`; the header was omitted again and is recorded from the definition). This is the only lens; the plan has no Codex row for this task.
- **No mismatch with the engine.** Fable compared the screen's formula against the engine's allocation order on about 390,000 generated days, including every case the table lacks, and found no mismatch.
- **Dispositions (Orchestrator, 2026-12-01):**
  - **WARNING, fixed now** by TASK-15005, with a task-local mutation `15005/L-1`: the "served flag is never read" pin cannot fail, because the flag never reaches `computeDayDiffs`. The fix is one SkemaGrid render test: a flagged VACATION of 7.4 h on an 8.0 h day expects "-0,6".
  - **NOTEs fixed now** by TASK-15005:
    - "1 dage" becomes "1 dag";
    - the R-5a-33 pin is retitled to what it asserts;
    - the parity test compares `diff + 0`, so −0 is not a false red.
  - **NOTE fixed by the Orchestrator:** the stale `SkemaGrid.tsx:17` header comment. The file is outside TASK-15005's set.
  - **NOTE, carried to the W2d briefs:** the parity test hard-codes the table's 15 rows. TASK-15050-T's added rows therefore turn vitest red until TASK-15052 updates the list, and that stack must merge them together.

**Carried into later briefs** (the Orchestrator pastes these when it writes them):
- **TASK-15050:** R-5a-19 (the academic day from the configuration's weekly hours against the Backend's 37) and R-5a-33 (keep the bound's 2-decimal rounding of worked hours).
- **TASK-15050-T and TASK-15052:** the parity test's row-count tripwire. Added table rows need the frontend list updated in the same stack merge.
- **TASK-15010-T, TASK-15040-T, TASK-15041-T, TASK-15061-T, TASK-15072-T:** ruling G1-R (N-5).

**Step 5a cycle 2 on TASK-15005: Fable APPROVED** (`.claude/reviews/S150-TASK-15005-5a-reviewer-c2.md`). The cycle-1 WARNING and NOTEs are closed.

Two NOTEs remain:
- **Carried to TASK-15052's brief:** the flag pin covers the grid's own call, not the Flex card's "Denne måned" call (`SkemaPage.tsx:1369`). TASK-15052 adds a flagged-VACATION case on a raised norm for the card's month total.
- **No action:** `+ 0` lets a null expected value equal 0, and no table row carries one.

**Merged: the TASK-15003 stack + TASK-15005 as one stack, `67e11754`** (`--no-ff` of `a98044f5` onto `ce0cfb33`).

**The gates stand for the merge.**
- The merge's `src`, `tests`, `frontend` and `docker` trees equal the tested tip's. The only difference is the records commit `ce0cfb33`.
- **Backend:** checked by the Orchestrator on the stack after it merged master: build 0 errors, 146 warnings; Unit 1969; DemoSeed 180; Regression without Docker 185; golden check empty.
- **Frontend:** checked by TASK-15005: `tsc`, lint, `typecheck:e2e` and build all at 0; vitest 1437/1437.
- **Docker, Smoke and e2e** run at CI-W0.

**Records written with the merge** (by the Orchestrator, from the drafts):
- **`docs/operations/performance-finding-register.md`:** the row and section **F12**, the transactional re-derivation's per-day configuration reads. It is worded per R-5a-15, Low in W0 and at least Medium after TASK-15004, set on a measured figure. The code's `shortcut(F12)` points at it.
- **`docs/operations/audit-projection-catalog.md`:** `EntitlementBalanceRevalued` now projects `triggerKind`, `withheldUsedDelta?` and `pendingUsedDeltaAfter?` (R21).
- **`docs/operations/quality-finding-register.md`:**
  - **QUAL-287** (M): on a date no care or senior config covers, the senior age gate is skipped while the quota still counts. Reachable by an admin's soft-delete. R-5a-43.
  - **QUAL-288** (M): three private copies of the work-time parser, one of them unrounded.
- **ADR-032:** an S150 note covering D1 (use = allocated ÷ planned), D2 (re-derived in the writer's transaction), D3 (the academic day, the bound's rounding, whole-day by code), D4 (the judged change J, the refusal figures) and the settled year (Q3 = A). This is R-5a-14.
- **ADR-043 D2:** an S150 note that the bound reads worked at 2 decimals, as the allocation does (R-5a-33).
- **The `PayrollExportGenerated` and `RetroactiveCorrectionRequested` catalog rows are unchanged until TASK-15004** (R-5a-1).

**Worktrees pruned after the merge.**
- TASK-15005's `node_modules` junction was unlinked first, with `rmdir` on the link; the main checkout's `node_modules` is intact.
- Both stack worktrees are removed, and the six merged branches are deleted.
- Disk: 7.1 GB free.

**TASK-15004 (`backend-infrastructure`) dispatched** in its own worktree, from local master `f4cad7bf`. Its brief was reassembled, so it carries R-D2, R-5a-1, R-5a-2, R-5a-15, R-5a-16 and R-5a-30. TASK-15004-T follows on its branch.

**TASK-15004 returned** on `worktree-agent-ad6ec26d8e92d8a51`, commit `f753ad5b` on `43228bf7`: 11 files, +738 / −70. The report is `.claude/plans/s150/reports/TASK-15004-report.md`, a faithful condensation.

**In plain words.** Every dated writer now re-derives the quota use of the bookings its change affects, in its own transaction: the user edit (transfer and agreement code), the agreement-code route, the publish, the local profile, the four override writes, and the settlement reversal in all three modes.
- **Locking:** each writer first locks every employee it covers, in one statement in hashed order. User creation now waits on the pay-inputs lock (R23).
- **The reversal:** it recounts the reversed year before any re-settle. `used` becomes Σ rows and pending 0.
- **The audit log:** both export events' rows now name the cut absences (R-5a-1).

**Obligations:**
- **Obligation 4:** neither STOP fires.
- **Obligation 6:** holds.

**R-5a-16, the agreement in hand:** the user edit's code change and the agreement route pass the agreement in hand. The other writers write no agreement row, so their committed read is correct.

**R-5a-30:** none of these writers records a quota absence. The only known path that books one without a balance row is QUAL-238.

**Census:** 14 exclusive pay-inputs sites and 3 shared.

**Lock orders:** no inversion found.

**R-5a-15, measured** (derived from the code and the demo generator; the timing is CI-pending):
- A backdated AC/OK26 publish on the full demo locks 1,915 employees and makes about 6,130 reads, of which about 4,840 are on the transaction.
- The fixed two reads per employee (3,830) dominate. F12's layer reads are 828.
- A set-based pre-read is the larger upgrade. Neither upgrade is built.

**Twelve declared deviations,** for Step 5a. The notable ones:
- The reversal's event fields: `WithheldUsedDelta` = −pending, the release.
- A copied day loop in `SettlementReversalQuotaUse`, because `QuotaUseDeriver.cs` was authorized for one parameter only.
- `agreementInHand` repeats part of the dated resolver's fallback chain. The cleaner fix is cross-domain.
- A reversal whose snapshot has no reset month now fails closed.

**Seven `shortcut(pending)` tags,** registered and tagged by the Orchestrator at the merge:
- six on the fan-out lock hold (publish, local profile, the four overrides): Medium, performance register F13;
- one on the copied day loop: Low, QUAL-BF-012.

**Predicted red:** `PayInputsLockCensusTests.BareSettlementReversal_DoesNotWait`, because the bare reversal now waits by design.

**Found, not fixed:** stale remarks in `HrBackdateWorklistRepository`, `PayInputsLock`, `EntitlementBalanceRevaluedAuditMapper`, `EntitlementBalanceRevalued`, `DatedEntitlementConfigResolver` and `EntitlementBalanceRepository`, all outside its files.

**Measured:** build 0 errors and 146 warnings; Unit 1969; DemoSeed 180; Regression without Docker 185; golden check empty; `init.sql` untouched.

**TASK-15004-T** was dispatched in its own worktree, on `s150-15004-t` from `f753ad5b`. On top of its brief:
- the predicted census red;
- R-5a-19's two re-pins;
- R-5a-16's evidence fact;
- R-5a-1's mapper facts;
- the reversal's event fields in all three modes;
- the double re-derivation of a user edit.

**TASK-15004-T returned:** `e0015ee8` on `s150-15004-t`, one `tests` commit on `f753ad5b`, 9 files, +1847 / −34. The report is `.claude/plans/s150/reports/TASK-15004-T-report.md`.

**Local facts (5):**
- **A static census of the pay-inputs lock sites** (non-Docker, F): 14 exclusive, 3 shared, each with a disposition.
- **R-5a-1's mapper facts** (4 Unit); `15004-T/L-1` turns red locally.

**Docker facts (32, CI-pending, never run; one container each):**
- the lock-census re-pins: the bare reversal now waits, shared; user creation waits;
- a writer census: each of the 13 writer paths re-derives, under the lock order seen from `pg_locks`, with its `TriggerKind`;
- R-5a-16's evidence: the created `total_quota` is the new agreement's 27, not AC's 25;
- settled-year re-derivation:
  - A then B;
  - two different publishes: pending 0.0139, not 0.0425;
  - a back-dated publish, then reversal;
- the reversal in all three modes: `used` 2.0, pending 0, withheld −1.0;
- parked Skema saves behind a publish (R17, R22, M-47, the day bound).

**Re-pinned, each labelled:**
- `PayInputsLockCensusTests.BareSettlementReversal_DoesNotWait` → `…_WaitsFirst_Shared_HoldsNothingElse`;
- R-5a-19's two hand-off facts → `…_RowsRewritten_UsedFrozen_PendingSet`.

**CI-M0:**
- Patches for the plan's M-11, M-12, M-13, M-36, M-40 and M-47, and the task-local `15004-T/L-1` to `L-3`, are stored as `.claude/plans/s150/ci-m0/*15004-T*.at-f753ad5b.patch`. All pass `git apply --check` at the tip.
- Each mutation has a unique red, and M-11, M-36 and M-40 split the reversal facts by mode (obligation 2).

**Brief contradiction:** a user edit that changes both organisation and code re-derives twice, and the second pass is a no-op unless a scheduled code change shortens the agreement reach. So the pass pinned "each booking moves once, and the deltas sum to the total".

**Measured:** build 0 errors and 143 warnings (incremental); Unit 1973; DemoSeed 180; Regression without Docker 186; the `src` and golden diffs are empty.

**Step 5a on the stack `43228bf7..e0015ee8` is running:** Codex (retroactive corrections), Fable, and 5α.

**5α on `43228bf7..e0015ee8`: PASS.**
- Every file is in its owner's set.
- The new interface keeps the dependency pointing inward.
- No raw SQL was added.
- The `Program.cs` change is one DI registration.
- There are seven `shortcut(pending)` tags, as expected.

**Step 5a cycle 1 on the TASK-15004 stack: Codex BLOCKED** (`.claude/reviews/S150-TASK-15004-5a-codex-c1.raw.md`) **and Fable BLOCKED** (`.claude/reviews/S150-TASK-15004-5a-reviewer-c1.md`).
- **The block is on the same test defect.** Neither lens found a wrong figure or a lock cycle in the production code.
- **Why it is not a production defect.** A dated writer that reaches a settled year writes two triggers on HR's SETTLED_YEAR row:
  - the date-path prediction, with no figures;
  - the skip-path report, with stored and would-be figures.

  The upsert appends (`HrBackdateWorklistRepository.cs:1100`). This has been the design since S138, and `ProfileBackdatingEndpointTests.cs:592` already pins two for the profile PUT.
- **What fails.** Three facts assume one trigger, or read the last one. They would be red in CI with no mutation: `TransferHandOffTests.cs:138`, `ConfigPublishHandOffTests.cs:365`, and `SettledYearRederivationTests` AC-0.6 through `QuotaUseWriterTestBase.cs:326-333`. The Orchestrator checked the call order and the upsert in the code.

**The Orchestrator's rulings (2026-12-01).** The lenses agree, so no adjudication was needed.
- **R-5a-47: the BLOCKER is upheld, and the fix is in the tests.** Assert both triggers, of the writer's kind and event, and read the figures from the one carrying `storedUse`. Correct the three docstrings. (`test-qa`)
- **R-5a-48: Fable's WARNING is upheld. M-11 has no unique red,** because M-10 (pending only rises) reddens everything M-11 does.
  - Add one fact on a give-back fixture, with pending negative before the reversal, asserting pending = 0. It is green under M-10 and red under M-11.
  - Correct the colour table's M-10 column.
  - Name the two re-pinned hand-off facts as M-36's unique reds, and add 15003-T's two settled profile facts to M-36's list. (`test-qa`)
- **R-5a-49: Fable's WARNING is upheld. The fan-out hold has a hard ceiling.**
  - Fable's local PostgreSQL probe of the lock statement at default settings: 12,000 keys work, 30,000 fail with "out of shared memory".
  - No code change. The six comments and `AcquireManyAsync`'s doc state the ceiling, with the trigger "before any dataset above about 10,000 covered employees per write, or when CI shows the wait". (TASK-15004, comments)
  - F13's row states the ceiling at the merge.
- **R-5a-50: R-5a-15's timing was not measured.** The read count is derived from the code, and the fixed per-employee cost dominates.
  - F12 is set to **Medium** at the merge (R-5a-15's floor).
  - CI-W0's `PayInputsLockTimingTests.LargePublishWhileExportsWait_Recorded` (`publishFromReleaseToAnswerMs`) is recorded against S148's figure.
  - F11 notes the about 32 fresh containers (roughly 10 to 20 minutes more).
- **R-5a-51:** QUAL-BF-012 (Low) registers the copied day loop, and the three copies of the per-employee writer loop (publish, local profile, override helper).
- **R-5a-52: comments that are no longer true.** TASK-15004 fixes them, comments only, cross-domain authorized for this round:
  - three in its files;
  - `HrBackdateWorklistRepository`, `DatedEntitlementConfigResolver`, `EntitlementBalanceRepository`, `PayInputsLock`, `EmployeeConsumptionLock`, `EntitlementBalanceRevaluedAuditMapper`, and the two settled-year fields of `EntitlementBalanceRevalued`.

  `test-qa` fixes `ScheduledProfileChangeEndpointTests.cs:668-671`.
- **R-5a-53:** the reset-month refusal gets a named failure, still a 500. (TASK-15004)
- **R-5a-54: duplicate keys, and one change shown twice.**
  - `WorklistList.tsx:383` keys the trigger lines by `eventId`, so React gets duplicate keys when one change yields two lines. The Orchestrator fixes the key, one line, under the small-task exception.
  - Whether HR should see one change once is a product question that predates the sprint. It is registered neutrally as a QUAL row at the merge, with no outcome presumed.
- **R-5a-55: Codex's NOTE 2.** The both-change user edit's fixture cannot tell HK's central 35 h norm from STY02's local 35 h.
  - Give them different norms, with a task-local mutation that drops the organisation substitution.
  - Add the scheduled-change fixture: a booking beyond a scheduled agreement boundary. (`test-qa`)
- **R-5a-56:** the transfer re-pin asserts the event count its docstring claims. (`test-qa`)
- **R-5a-57: recorded, no action now.** "A record gap inside a publish's span fails the whole publish" is unproven: no product path is known to leave a quota booking on a day with no agreement-code row.

**Order:**
1. TASK-15004's `src` comment round, on `s150-15004-fix` from `e0015ee8`.
2. The Orchestrator's key fix.
3. TASK-15004-T fast-forwards and makes its `tests` round.
4. Cycle 2 verifies on both lenses.

**The fix round for TASK-15004:**
- **TASK-15004's `1c6c245e`,** on `s150-15004-fix` from `e0015ee8`:
  - R-5a-49: the ceiling is stated in the six comments and in `AcquireManyAsync`'s doc.
  - R-5a-53: `SettlementSnapshotResetMonthMissingException`, still a 500.
  - R-5a-52: comments only across the named files, in and outside its set.
  - Gate: build 0 errors; Unit 1973; Regression without Docker 186; golden check empty.
  - Warnings are at 147 against 146. The extra one is a CS8604 in the paired pass's `ConfigPublishHandOffTests.cs:384`, now assigned to TASK-15004-T.
- **The Orchestrator's `0bfbd021`, R-5a-54:**
  - The worklist trigger line's React key adds its position, since one change can append two lines.
  - Checked in the worktree: `tsc` 0, and the five worklist test files pass, 86 tests.
  - The project's lint script covers a fixed list that leaves this file out.
  - The worktree's `node_modules` junction was made with PowerShell; Git Bash's `mklink /J` was mangled. It was then unlinked with `rmdir`, and the main copy is intact.
- **`s150-15004-t` fast-forwarded** to `0bfbd021`. TASK-15004-T is resumed on R-5a-47, R-5a-48, R-5a-55, R-5a-56, its half of R-5a-52, and the CS8604. CI-M0 patches are regenerated.

**TASK-15004-T's fix-up returned** on `s150-15004-t`, tip `f5bf66ed`: two `tests` commits on `0bfbd021`, 7 files, +151 / −33. The report is `.claude/plans/s150/reports/TASK-15004-T-fixup-report.md`.

**What it does:**
- **R-5a-47:** asserts both triggers, and selects the figure-bearing one by its fields.
- **R-5a-48:** adds `BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero`, now M-11's unique red. Pending −1.0 becomes 0. It stays green under M-10, because pending is 0 before and after there.
- **R-5a-55:**
  - The both-change fixture now separates STY02's local 36 h from HK's central 35 h, so the final figure is 0.5139. Task-local mutation `L-4` drops the organisation substitution.
  - A new scheduled-change fact: the second event carries only booking B, and `used` ends at 1.0278.
  - That fact assumes the repository ends the written code row at the scheduled boundary. Cycle 2 is asked to confirm it.
- **R-5a-56:** the event count.
- **The CS8604 warning** is removed.

**The corrected colour table:**
- M-36's unique reds are the two re-pinned hand-off facts.
- `SettledYearLocalProfileAThenB_…` is no longer unique to M-36, because M-10 reddens it too.
- 15003-T's two settled profile facts join M-36's list.

**CI-M0:** ten patches stored as `.claude/plans/s150/ci-m0/*at-0bfbd021.patch`; the `f753ad5b` copies are removed. All pass `git apply --check`.

**Measured:** build 0 errors and 146 warnings; Unit 1973; DemoSeed 180; Regression without Docker 186; golden check empty.

**Step 5a cycle 2** is running on both lenses: a verification of `e0015ee8..f5bf66ed`. 5α is re-running on `43228bf7..f5bf66ed`.

**5α rerun on `43228bf7..f5bf66ed`: PASS.**
- Outside the named exception and the Orchestrator's one-line key fix, the out-of-set edits are comments only.
- There are seven `shortcut(pending)` tags.

**Step 5a cycle 2 on the TASK-15004 stack** (a verification of `e0015ee8..f5bf66ed`):
- **Codex: APPROVED** (`.claude/reviews/S150-TASK-15004-5a-codex-c2.raw.md`).
  - The BLOCKER is closed.
  - The scheduled-change fact's assumption is confirmed in the code: `TemporalWriteRouter.cs:203`, `UserAgreementCodeRepository.cs:656`, `AdminEndpoints.cs:4499`.
  - One NOTE: the publish helper does not check the triggers' event identity. Assigned to **TASK-15006 as R-5a-58**.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15004-5a-reviewer-c2.md`).
  - The BLOCKER and both of its cycle-1 WARNINGs are closed, and Fable confirms the same assumption.
  - One WARNING, against the TASK-15003 stack: the stored patch `15003-T/L-3` no longer applied, because the Orchestrator's comment commit `f5c1e68a` changed its context line.
  - NOTEs:
    - the ceiling's idle-server figure exceeds PostgreSQL's documented guarantee, 64 × 100 = 6,400, shared by all sessions;
    - `DatedEntitlementConfigResolver`'s remark should say "entitlement config rows";
    - the Docker facts are traced, not run.

**The Orchestrator's dispositions:**
- **Fable's WARNING:** `15003-T/L-3` is regenerated at `13e3829d`. All 20 stored patches pass `git apply --check` there.
- **The resolver remark** is fixed in `13e3829d` (comments only).
- **The ceiling caveat** is written into F13's row and section.

**`13e3829d` (Orchestrator, comments only)** retags the seven shortcuts: the six fan-out holds and `AcquireManyAsync`'s doc become `shortcut(F13)`, and the copied reversal day loop becomes `shortcut(QUAL-BF-012)`. The Backend project builds with 0 errors.

**Merged as `fcdcdebb`** (`--no-ff` of `13e3829d` onto `43228bf7`).
- **The gate stands.** The merge's `src`, `tests`, `frontend` and `docker` trees equal the tip's, and the only change since the pass's gate is comments. The gate was build 0 errors and 146 warnings; Unit 1973; DemoSeed 180; Regression without Docker 186; golden check empty.
- **CI-pending:** the 32 Docker facts, Smoke and e2e.

**Records written with the merge:**
- **Performance register:**
  - **F13** (Medium): the fan-out lock hold. It covers the wait and the ceiling: 12,000 keys taken and 30,000 failing on an idle server, with a lower documented guarantee. The trigger is "before any dataset above about 10,000 covered employees per write". The candidates are a set-based pre-read, batches, or `max_locks_per_transaction`.
  - **F12** set to Medium (R-5a-50).
  - **F11:** a note on the about 32 new containers.
- **Quality register:**
  - **QUAL-BF-012** (Low): the copied reversal day loop, and the three copies of the per-employee writer loop.
  - **QUAL-289** (M, neutral): one dated change into a settled year shows on HR's worklist as two lines. The screen's key collision is fixed; whether HR should see one line is a product question.
- **Audit catalog:**
  - `clippedAbsences?` on `PayrollExportGenerated` and `RetroactiveCorrectionRequested` (R-5a-1);
  - `EntitlementBalanceRevalued`'s new emitters and kinds.
- **TASK-15006's brief** gains R-5a-58.

**Worktrees pruned after the TASK-15004 merge.** Both are removed, and the four merged branches are deleted. Disk: 17 GB free.

**TASK-15006 (`test-qa`) dispatched** in its own worktree, from local master `c8972005`. It is wave 0's last test task. Its brief was reassembled and carries R-5a-3 to R-5a-6, R-5a-46 and R-5a-58.

**TASK-15006 returned** on `worktree-agent-a347ac185a15eaf6e`: two commits on `c8972005`, `2edb8492` and `a9ec74ce`, 11 test files, +416 / −64. The report is `.claude/plans/s150/reports/TASK-15006-report.md`.

**What it adds.** Both worked examples now run end to end through the real publish route and then payroll (Docker, CI-pending):
- **The register example (AC-0.1),** run for vacation, sick leave and unpaid leave:
  - 22 lines × 7.00 h = 154.00 h, and flex closes equal to its opening;
  - 22 clip rows;
  - vacation use stays 1.0000 per day and 22.0 for the year (not 1.0571).
- **The zero-use day (AC-0.3):**
  - the publish re-derives the vacation from 0.5 to 0, as one `EntitlementBalanceRevalued` with `CONFIG_PUBLISHED`;
  - there is no vacation line, and the day is named in the clip list.

**The assigned leftovers are done:** R-5a-3 (an UNTRACKED month), R-5a-4, R-5a-5, R-5a-6, R-5a-46 and R-5a-58.

**Brief contradictions, ruled by the Orchestrator (2026-12-02), accepted as reported:**
- **M-13 cannot reach the register example.** A full day counts 1.0 under both 7.4 h and 7.0 h, and the re-derivation skips groups that did not move. The zero-use fact is therefore M-13's end-to-end red, and it joins M-13's frozen list. The register theory stays as a guard against raw division (1.0571).
- **R-5a-46's red condition needs both read sites.** `15006/L-1` replaces the dated read before the transaction (`:1394`) and the one inside the lock (`:1570`/`:2931`).

**Mutations:**
- `15006/L-4` was run locally and is red on both request facts.
- L-1 to L-3 compile but are unrun (Docker).
- The patches are stored as `.claude/plans/s150/ci-m0/task-local-15006_L-{1..4}.at-a9ec74ce.patch`. All 24 stored patches pass `git apply --check` at `a9ec74ce`.

**Measured:** build 0 errors and 146 warnings; Unit 1973; DemoSeed 180; Regression without Docker 186; golden check empty; `src` and `frontend` diff empty.

**Step 5a is running:** 5α, and Fable as the only lens (no Codex row).

**5α on TASK-15006: FAIL, one item.** The renamed `FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74`'s docstring states no kind or red conditions ("RED evidence"). The six other checks pass.

**Step 5a on TASK-15006: Fable APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15006-5a-reviewer-c1.md`).
- **Verified by hand:**
  - every derived figure, traced through the product code;
  - both brief contradictions are true;
  - every assigned ruling is met;
  - all 24 stored patches apply, and every plan mutation keeps its unique red;
  - seven new containers;
  - no CI-W0 hazard.
- **WARNING:** two comments still call the care-day fixture "the discriminator".
- **NOTEs:**
  - the frozen mutation lists need name-level updates before CI-M0;
  - L-1 to L-3 are unrun;
  - small record inaccuracies.

**The Orchestrator's dispositions (2026-12-02):**
- **Fixed now by TASK-15006,** in one commit of docstrings and comments, no assertion changed:
  - the 5α docstring;
  - the two comments;
  - the VACATION flag-only fact relabelled kind R with `15006/L-1`;
  - `Qual284PayrollFixture`'s "Why SQL" remark made true.
- **Applied at the CI-M0 freeze, recorded here** (Fable's NOTE):
  - M-13's frozen list gains `Qual284ZeroUseTests.Sick37Vacation37_Planned37_VacationZeroUseNoLineNamed`;
  - `PLAN-s150.md:652`'s "so M-13 reaches it" is corrected: the zero-use fact, not the register example, is M-13's end-to-end red;
  - `15003-T/L-6`'s list renames `MonthGet_…ForCareAndSenior` to `…ForCareDay` and gains `FullDay_CareDayConfigSoftDeleted_PartDayCareDay_Rejected422_NothingWritten`;
  - the task-local L-1 to L-3 ride the CI-M0 run.
- **Report corrections, by the Orchestrator:**
  - The draft body differs from the seeded HK row in more ways than the three listed. On-call, call-in and travel are off, rest derogation is off, and employee compensation choice is off.
  - "Three new Skema full-day facts" is two new facts and two renames.

**TASK-15006's fix-up `ed31ea52`** (docstrings and comments only) closed the 5α item and Fable's WARNING and NOTEs. The care-day fact is a kind-R pin whose red conditions are stated as behaviours: the CHECK keeps the OK24 CARE_DAY flag TRUE, so no single stored mutation reddens it.

**5α rerun: PASS. Step 5a cycle 2: Fable APPROVED** (`.claude/reviews/S150-TASK-15006-5a-reviewer-c2.md`).
- Fable confirmed that none of the 24 stored mutations reddens the care-day fact, and that kind R is acceptable (`PLAN-s150.md:512`).
- Its three wording NOTEs were fixed by the Orchestrator in `62c9e7c1`, docstrings only; the Regression project builds.

**Merged as `08172a70`** (`--no-ff` of `62c9e7c1` onto `c8972005`).
- The merge's tree equals the tip's.
- The pass's gate stands: build 0 errors and 146 warnings; Unit 1973; DemoSeed 180; Regression without Docker 186; golden check empty.
- **Every W0 task is now merged.**

**The W0 gate (local, on master `949c80da`, run by the Orchestrator one step at a time): PASS.**
- **Backend:** build `--no-incremental -m:2` 0 errors and 146 warnings; Unit **1973**; DemoSeed **180**; Regression without Docker **186**.
- **Frontend:** `tsc` 0; lint 0; `typecheck:e2e` 0; `vite build` 0; vitest **1437** across 123 files.
- **Golden check** against `784d8a39`: empty.
- **Database:** `init.sql` and then the committed `99-demo-seed.sql` applied to a throwaway PostgreSQL 16 cluster on port 55432. Both exited 0, with only "already exists, skipping" notices; 3,370 users. The cluster was stopped and removed.

**Against S149's close:** Unit 1864 → 1973 (+109); DemoSeed 180 (0); Regression without Docker 185 → 186 (+1, the static census). *(Corrected 2026-12-19, at C-1: against S149's close it is 179 → 186 (+7). S149 closed at 179 (`SPRINT-149.md:1499`; this log's `:530`). TASK-15000-T added 6 (179 → 185) and TASK-15004-T's static census 1 (185 → 186); 185 was the count after TASK-15000-T, not S149's.)* The S149 close's frontend figure was 1409, so vitest is +28. The Docker, Smoke and e2e counts come from CI-W0.

**CI-W0** runs next, on an evidence branch as a draft PR. **PIN-1 must be byte-identical** (the demo payslip goldens, seeds 47 and 45).

**CI-W0 pushed:**
- **The run:** `ci/s150-w0` at `64578f4d`, draft PR **#79**, run `46777311955`, started 2026-12-02T00:15:42Z.
- **What it is checked for:**
  - every job green;
  - **PIN-1 byte-identical**;
  - the trx files read by name, with the executed Docker facts counted. W0's new Docker facts must have run, not been skipped by a filter (plan § CI item 4).

**CI-W0 watch.** The background `gh run watch` was stopped by the host for low memory. It was not restarted (standing practice); the run is checked by hand.
- At about one hour, every job but `build-and-test` was green: Smoke, E2E, frontend build, docs consistency, gitleaks and lizard.
- `build-and-test`, which carries the Docker regression facts, was still running.

**CI-M0 cannot be one run with every mutation applied** (Orchestrator, 2026-12-02, while CI-W0 runs).

*In plain words:* a mutation run proves that a test can fail by breaking the code on purpose and watching the test turn red. When several breaks share one run, one break can hide another's red, or two breaks can together redden a test that neither reddens alone. Either way the run would record the wrong thing.

Two such interactions are known among the 21 Docker mutations (the 24 stored patches, less `15004-T/L-1`, `15004-T/L-3` and `15006/L-4`, which were proven by local runs):
- **Masking: M-10 hides M-11.**
  - M-11's only unique red is `BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero`. In that fixture the clear in a settled year sets pending to −1.0, and the reversal must release it to 0.
  - M-10 (`GREATEST(pending_used_delta, …)`) stops pending from ever falling, so it stays 0 at the clear.
  - M-11 then leaves it at 0, and the fact goes green with both applied.
- **Emergent red: `15003-T/L-6` with `15006/L-1`** reddens the care-day kind-R fact `FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74`.

**The plan provides for this.** P-7 item 6 (`PLAN-s150.md:350-354`): "a mutation with no unique red moves to a separate run rather than being recorded as proved".
- The repository is public and CI has no concurrency group, so separate evidence PRs run side by side.
- Splitting costs runner minutes, not wall time.

**The proposed partition** (three concurrent runs at `64578f4d`):
- **Run A:** M-11, M-12, M-13, M-36, M-40, M-47, `15004-T/L-4`, `15003-T/L-3`, `15003-T/L-4`, `15003-T/L-6`, `15006/L-3`.
- **Run B:** `15003-T/M-6`, M-9, M-10, M-37, M-45, `15003-T/L-5`.
- **Run C:** M-8, `15004-T/L-2`, `15006/L-1`, `15006/L-2`.

**Why these groups:**
- M-10 is away from M-11.
- `15006/L-2`'s only red (`BackdatedPublish_SkippedReported_ReversalRederives`) is also red under M-10, M-11, M-13, M-36 and M-40, so it shares a run with none of them.
- `15003-T/L-4` and `/L-5` share their only distinct red, the open-year carryover fact, so they are split.
- M-8 is away from `15003-T/L-4`, since both touch the open-year cap.
- `15006/L-1` is away from `15003-T/L-6`.

A fresh Fable read (read-only, `.claude/reviews/S150-CI-M0-partition-reviewer-c1.md`) is checking the partition adversarially before anything is pushed: each run's red set, each mutation's surviving unique red, and the pre-S150 Docker suites the mutations could redden.
- No Codex lens: this is an Orchestrator check, not a review gate, and the host is short of memory.

**The partition check: NEEDS CHANGES, with no BLOCKER and five WARNINGs, all accepted** (`.claude/reviews/S150-CI-M0-partition-reviewer-c1.md`, Fable 5.2, saved verbatim).
- **It confirmed** both known interactions, and that every mutation keeps a unique red in its run.
- **The Orchestrator checked WARNINGs 1 and 2 in the code:**
  - `AssertExportedMonths` asserts the trigger's `eventId` against the publish's own event (`ConfigPublishHandOffTests.cs:507`);
  - the profile fact asserts the rewritten 1.0 (`ProfileBackdatingEndpointTests.cs:677`).
- **W1:** M-36 also reddens `ProfileBackdatingEndpointTests.PUT_TodayDatedEdit_WhoseRevaluationSkipsASettledGroup_RaisesASettledYearRow`. Added to its list.
- **W2:** `15006/L-2` also reddens two S148 facts, `ConfigPublishHandOffTests.Ok24PublishMonday5January2026_ListsJanuaryToApril_NotMay` and `…PublishBeforeExportedMonth_LinesUnchanged_RowWithEventAndAudit`. Added. TASK-15006's report said "only one".
- **W3:** in run B, M-9 masks M-10 on `SettledYearSkemaSaveTests.AfterTheClear_ALaterBookingFits`. Recorded as expected green. M-10 keeps two unique reds.
- **W4:** in run B, M-6 made M-9's in-lock line and `15003-T/L-5`'s settled hunk unreachable. **M-6 moved to run C.**
- **W5:** an older report's M-37 prediction does not hold for the stored patch, which sums VACATION rows only. M-37's list is the first-save fact only.

**The final partition, cut from `64578f4d` with one commit per mutation:**
- **A, `ci/s150-m0a` at `87ea29ab`:** M-11, M-12, M-13, M-36, M-40, M-47, `15004-T/L-4`, `15003-T/L-3`, `15003-T/L-4`, `15003-T/L-6`, `15006/L-3`. 31 expected reds.
- **B, `ci/s150-m0b` at `a8ad4a58`:** M-9, M-10, M-37, M-45, `15003-T/L-5`. 17 expected reds.
- **C, `ci/s150-m0c` at `83ede9fa`:** `15003-T/M-6`, M-8, `15004-T/L-2`, `15006/L-1`, `15006/L-2`. 9 facts and one theory case.

**Checks before the push:**
- Each branch's changed lines were read: every mutation landed as stored, and nothing else changed.
- Each branch was compiled locally, Backend.Api (with Infrastructure) and, for A, Payroll: 0 errors. Payroll's one warning is the known CS0618.
- That closes the review's NOTE that eight 15003-T patches had never been compiled.

**The frozen lists**, with each mutation's unique red and the expected greens, are in `.claude/plans/s150/ci-m0/EXPECTED-runs.md`.
- **The plan's "Final + 1" row** records the split and corrects `PLAN-s150.md:652` ("so M-13 reaches it" is false for the register example).
- **The three branches are pushed only once CI-W0 is green.** The plan cuts CI-M0 from CI-W0's green sha.

### Wave 1 — the briefs (drafted while CI-W0 runs)

**The W1 briefs are drafted** by the `planner` (Opus 5.5), by wave 0's method.
- **The method:** templates with macros that a script expands into verbatim pastes of the plan, r3.1 and AGENTS.md, with anchor checks. The assembler exited 0.
- **The nine briefs** are `.claude/plans/s150/TASK-15010.md` … `TASK-15014.md`, 298 to 449 lines each.
- **The planner's report** is saved verbatim as `.claude/plans/s150/reports/W1-briefs-planner-report.md`. The harness refused the report file in the scratchpad, so it came back as the planner's final message.
- **One new macro** quotes the sprint log by text: rulings G1-R, M-ID and R-5a-29, the CI-M0 lesson, R-5a-47, R-5a-54 and QUAL-289.
- **The Orchestrator read** TASK-15010's template in full and checked that G1-R is in TASK-15010-T verbatim.

**The planner found 13 contradictions; the code shows each.**
- **Five are line numbers moved by wave 0** (for example `ApplyProfileOverlay`, now `ConfigResolutionService.cs:236-331`; the recheck, now `PeriodCalculationService.cs:1884-1960`). The briefs cite master's lines.
- **Existing code:**
  - there is no customs update route;
  - the organisation-history precedent throws without its reader;
  - only the event serializer omits nulls.
- **Three existing pins invert:** `EmployeeHrFactsTests.Edit_CreatesNoPayrollBoundary`, `…FutureDate_400_NothingWritten`, and the static lock census at the writers' own gates. Each is drafted into a `-T` brief.
- **Two places where the plan disagrees with itself:** never-extras `:846` against ledger `:685`, and the wave table `:207` against ledger `:689`.

**Verified by the planner:**
- the lock census at master is 14 exclusive and 3 shared;
- the demo holds one HR-facts row per user from 0001-01-01, so no demo month gains a boundary and PIN-1 holds;
- the planner reports that neither W1 writer adds a second trigger per change (QUAL-289).

**Two items carried to later briefs:**
- **TASK-15051's brief:** the QUAL-289 pattern returns with its re-derivation and skip-path report.
- **CI-M2:** the M-19 patch may need re-making, because TASK-15043 and TASK-15061 edit `PeriodCalculationService.cs` near the recheck (the plan's `:413` says that code is "unchanged since W1").

**The Orchestrator's dispatch rulings** (2026-12-02), appended to each brief at its dispatch by `s150-w1-assemble.js`:
- **R-D6** (Q1): TASK-15010 also widens the two audit tables' action CHECKs, `customary_days_audit` (`init.sql:1016`) and `employee_hr_facts_audit` (`:1052`), to exactly the void and the replace it adds. Without them a void's audit row fails. Checked in `init.sql`.
- **R-D7** (Q2): TASK-15010 adds the two new kinds to the `TriggerKind` remark at `BackdateWorklistRowCreated.cs:51`, remark only, as TASK-15001 did for `SKEMA_SAVE`.
- **R-D8** (Q3): TASK-15011 and TASK-15012 are labelled `Backend + Infrastructure (cross-domain authorized: the ledger row's files)`.
- **R-D9** (Q5): "update" means reinstate. No update route exists, and reinstate copies the paid mode. No seed holds an `ON_REQUEST` row (checked).
- **R-D10** (Q6): TASK-15014 is stacked on TASK-15012's tip after the REGEN and merges with it.
- **R-D11** (Q7): TASK-15010-T pins the customs precedence function directly.
- **R-D12** (Q11): each writer's reach follows its own ledger row. Customs reach exported months and settled years; HR facts reach exported months only.
- **R-D13** (Q9): the HR-facts reach has no further upper bound. A change wholly in the future lists nothing.
- **R-D14** (Q10): remarks that W1 makes false outside its files.
  - `EmployeeHrFactsResolver.cs:9-10` and `init.sql:983`: the Orchestrator, at TASK-15013's merge.
  - The seed and emitter comments: TASK-15022.
  - `golden-legacy-smoke.sql`: TASK-15045.

**Sent to the `adjudicator`, to be ruled before TASK-15013's dispatch:**
- **Q4:** must TASK-15013's two new readers be mandatory? If so, the 22 fixtures that construct the service directly need them.
- **Q8:** the membership timeline's window, for an untracked month, and in the pay-inputs recheck, which reads no ledger records.

**TASK-15010 is assembled for dispatch** (R-D6, R-D7, R-D11, R-D14) and waits only for CI-W0 to turn green.

**The adjudicator ruled Q4 and Q8** (`.claude/reviews/S150-W1-adjudication-15013-readers-window.md`, Fable 5.2, saved verbatim). **There is no owner question:** neither ruling changes a requirement.

- **Ruling 1, the readers must never be silently missing** (R-D16, for TASK-15013 and TASK-15013-T).
  - *In plain words:* payroll will read flex membership and customary days through two new readers. If one were left unwired and payroll assumed "everyone on flex, no customary days", pay would be wrong from W2c with no error.
  - **The mechanism:** a service built without them refuses by name at the point of use, as the organisation-history reader does (`PeriodCalculationService.cs:503-514`).
  - **TASK-15013-T:**
    - gives the fixtures stand-in readers, found by census: 22 files construct the service, about 21 need them;
    - places the fakes once in each shared test kit;
    - adds two wiring pins.
  - **Size M → L.** This is a brief-level widening of the ledger row; no requirement moves.
  - **The cost:** TASK-15013's branch is red locally until its test pass lands. The two merge as one stack, so master is never red.
- **Ruling 2, the membership window** (R-D17, with R-D15).
  - **The window:** it runs from the ledger start S's first day when S exists and is before M, otherwise from M's first day. It ends on M's last day plus one. An untracked month and a month with no EMPLOYED day start at M.
  - **The recheck:** the pay-inputs recheck does not read the ledger again. It reuses the frozen timeline's first row as the window's start.
  - **Why that is enough:** a change of S is caught first by the flex recheck, and S never moves once set (`FlexLedgerOpening.cs:60`).
  - **The planner's lean is rejected:** a ledger re-read would fail on the correction route for a month with no EMPLOYED day, where no flex recheck runs.
  - **What is given up:** the recheck's remark "nothing the calculation resolved is reused" names this one exception (PAT-032).
- **R-D15 is added to TASK-15010 and TASK-15010-T now, before dispatch.** The timeline's first row starts exactly on the window's first day, so the window can be read from the manifest alone.
- **R-D16 and R-D17 are queued** in the W1 assembler for TASK-15013's dispatch.
- **Carried to TASK-15044's brief (W2c):** the stale-month walk at admission calls the same pure builder over the rows admission already holds.

### CI-W0 — the result (run `46777311955` on `64578f4d`, completed 02:46:34Z)

**Six jobs green; `build-and-test` red on exactly one Regression fact, a wrong test expectation.** The product is correct (diagnosis below). CI-W0 is therefore **not yet green**: W1 may be dispatched (the plan's rule is "no W1 **merge** before CI-W0 is green", `PLAN-s150.md:132`, `:1085`), but nothing merges until the rerun is green.

**Read by name from the job logs and the trx files (O-2):**
- **Unit 1973 / 1973; DemoSeed 180 / 180.**
- **Regression: executed 3090, passed 3089, failed 1, Skipped 0** (S149's close: 3009, so +81).
  - **PIN-1 2 / 2 passed**, so the demo payslips are byte-identical (`DemoPayLinesPinTests.World20260115_December2025_EqualsGolden`, `…World20260715_June2026_EqualsGolden`). **QUAL-284's PIN-1 gate holds.**
  - `TokenPathPinTests` 14 / 14.
  - **Every W0 Docker fact executed.** A script listed every `[Fact]`/`[Theory]` method in the Regression files W0 changed (`5b557e1e..64578f4d`, 30 files, 24 of them holding facts): **226 methods, each found in the trx by name**. The script also reported seven misses, all its own errors. Two were `DisposeAsync`, which is not a fact. Five were facts in a second class in the same file (`PayInputsLockCallSiteCensusTests`, `QuotaUseRederivationTests`); each was found in the trx by hand, and each passed.
- **Build:** 0 errors, 146 warnings. **CA2100: 114 distinct sites, baseline 114.**
- **Smoke 10 / 10 · e2e 7 passed · frontend build: vitest 123 files / 1437.** Docs, gitleaks and lizard are green.
- **Timing, recorded, not judged** (`PayInputsLockTimingTests.LargePublishWhileExportsWait_Recorded`; F13's open measurement, `performance-finding-register.md` F13 "The timing"):
  - The 300-person publish answered **2,226 ms** after the release, and the five waiting exports answered in **2,301–2,315 ms**.
  - S148's CI-W5 measured 2,046 ms and 2,137–2,157 ms (`SPRINT-148.md:3584`). So W0's re-derivation adds about **180 ms (about 9 %)** to a 300-person publish whose people have no bookings.
  - This is one run, so the figure is noisy. It goes into F13 at the close.

**The one red:** `Skema.QuotaUseWriterCensusTests.UserEdit_OrganisationAndAgreementCode_ScheduledChange_SecondEventCarriesOnlyWhatTheFirstDidNotMove`, a new fact from TASK-15004-T's fix-up (`759c2e21`; R-5a-55) that had never run before.
- **In plain words:** one admin edit changes both an employee's agreement code and their organisation, so the vacation bookings are recounted in two passes. Each pass records an event.
  - The fact expected the second event to list only the booking the second pass moved.
  - The product lists every booking of the year's group, with the one the first pass already moved at its unchanged value.
  - Each event's `usedDelta` adds only the real moves, so nothing is counted twice: `used` ended at the correct 1.0278, and every other assertion in the fact passed.
- **Diagnosis:** a read-only `trace` (Opus 5.5), saved verbatim as `.claude/plans/s150/reports/CI-W0-red-trace-report.md`.
  - **The cause:** an open holiday year's event carries every row of a changed (type, year) group as absolute values (`QuotaUseDeriver.cs:521-522`, `:535`). This is deliberate: TASK-15003's report item 5 says "Open-year replacements … keep every row of a changed group. Settled-year and Skema sets carry only the changed rows."
  - **The Orchestrator checked** both key claims in the code before acting. One was its own misreading, corrected by the trace: `:160` is the second event's assertion.
  - **The fact's author had flagged the premise** as an "untested assumption" (`TASK-15004-T-fixup-report.md:27-37`). CI is where Docker facts are first proved, and it worked as designed here.
- **Verdict: the test premise was wrong; the product is correct.** No invariant is touched.
  - Auditability holds: each event carries absolute values, and its `usedDelta` reconciles with the moved rows.
  - Domain correctness holds: no booking is counted twice.
- **Not raised to the owner:** whether an open year's event should list only the changed rows, as settled years and Skema saves do. It is a deliberate, recorded design, both shapes reconcile, and no requirement asks for the change.
- **The fix is test-only, through the task's agent:** `test-qa` is dispatched in its own worktree from master `0d4d7bc5`.
  - The fact is renamed `…_SecondPassMovesOnlyWhatTheFirstDidNotMove`, because the old name made a false claim.
  - The second event now asserts the whole group, order-insensitive. Its `usedDelta` of 0.0139 and `used` of 1.0278 prove A moved once.
  - It must stay red under `15004-T/L-4`; CI-M0 run A's frozen list changes only by the name.
- **Blast radius, from the trace:**
  - three other facts use `.Single()` on `replacements`; they hold because their fixtures have one booking per group;
  - every `RederiveIntervalAsync` caller shares the open-year shape. Nothing else is red.

**What follows:**
1. **The fix's Step 5a, dual-lens.** It is then merged to master.
2. **The CI-W0 rerun.** The fixed master is pushed to `ci/s150-w0`, so the same draft PR #79 runs again.
3. **CI-M0 alongside the rerun.** The three branches are cut again from the fixed sha and pushed in parallel with the rerun.
   - **Why that is safe:** the plan cuts CI-M0 "from CI-W0's green sha" (`PLAN-s150.md:1086`). The sha is the same whether or not the rerun has finished.
   - **What is saved:** about 2 h 30 min of waiting.
   - **The risk:** if the rerun is red, the M0 runs are repeated. That costs CI time only, which is free on this public repository.
4. **TASK-15010 is dispatched once the fix's local gate is done.** Two agents' builds at once would breach the one-build-at-a-time limit.

**TASK-15004-T's CI-W0 fix-up returned** (`test-qa`, Opus 5.5). Its report is saved verbatim as `.claude/plans/s150/reports/TASK-15004-T-CIW0-fixup-report.md`. It is commit `e41fc9dd` on `0d4d7bc5`, +22/−8, one file.
- **It checked the trace's cause in the code** before editing.
- **The rename:** the fact is now `…_ScheduledChange_SecondPassMovesOnlyWhatTheFirstDidNotMove`.
- **What it asserts:**
  - event 1 holds the whole group, A and B both at 0.5139, compared order-insensitively;
  - event 1's `usedDelta` is 0.0139, B's move alone;
  - the stored rows A and B are each 0.5139;
  - `used` is 1.0278.
- **Under `15004-T/L-4`** it stays red, now first on the event count (1, not 2): pass 1 puts A at 0.5286, and pass 2 finds nothing to move.
- **Gate:** build 0 errors / 146 warnings; Regression `Category!=Docker` 186.

**Step 5a, cycle 1:**
- **Codex: APPROVED**, 0 / 0 / 4 (`.claude/reviews/S150-TASK-15004-T-CIW0-5a-codex-c1.raw.md`). It confirmed:
  - the diagnosis;
  - the values;
  - the in-place `UPDATE … WHERE event_id` the stored-row reads rely on (`EntitlementBalanceRepository.cs:277-293`);
  - L-4.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 1 / 3 (`.claude/reviews/S150-TASK-15004-T-CIW0-5a-reviewer-c1.md`).
  - It confirmed the diagnosis independently, including auditability: the backfill applies replacements in event order and never replays `used` (`ProjectionBackfillService.cs:581-590`).
  - It confirmed the three neighbouring `.Single()` reads are safe.
- **5α ran inline** as five commands. The scope is one test file. No SQL or secret was added. The trailer is present. The four golden paths are unchanged. **PASS.**

**The Orchestrator's rulings:**
- **R-5a-59, Fable's WARNING:** CI-M0 run A's frozen list named the fact by its old name. **Accepted and done.**
  - `EXPECTED-runs.md` carries the new name, with a dated note naming `e41fc9dd` and the new first-failing assertion.
  - Run A was re-cut on a base that contains the fix.
  - The historical mentions above stay as written.
- **R-5a-60, Fable's NOTE 1, a quality candidate for the close's register pass.** It is not an owner question now.
  - **The finding:** an open year's audit row reports `affectedAbsenceCount` as the number of rows listed, not the number that moved (`EntitlementBalanceRevaluedAuditMapper.cs`). In this fixture the transfer reads 2 affected with one booking moved.
  - **Unaffected:** balances and replay.
  - **The choice it raises:** whether open years should list only changed rows, as settled years and Skema saves do, or the count be renamed. That is a product-shape choice; the owner hears it in plain words with the register row.
- **R-5a-61, Fable's NOTE 2, done at once in a running task.** The event's own documentation gets one sentence stating the two shapes of `Replacements`: every row of the group in an open year, only rewritten rows in a settled year or a Skema save (`EntitlementBalanceRevalued.cs:19`, `:59`).
  - **Where it happens:** sent to TASK-15010 (`data-model`, already editing `src/SharedKernel/**`) as a remark-only addition. G1 does not move for it.
  - **Why it matters:** the gap is how the wrong premise was written.
- **No action:** Codex's four NOTEs and Fable's NOTE 3 (the fact now pins the whole-group shape exactly, by design).

**Merged** as `c1d0b096` (`--no-ff`). Its tree equals `e41fc9dd`'s, so the fix-up's gate stands for master. The Orchestrator's own build was skipped, because TASK-15010 may be building and the machine allows one build at a time.

**A review-effectiveness note** for the close's routing row:
- Both lenses at TASK-15004's Step 5a cycle 2 were asked about this fact's premise (Codex's item 5) and approved it.
- The fact's author had flagged it as untested.
- CI caught it the first time it ran. Docker-only premises are proved only in CI.

**Pushed 2026-12-02 08:19-08:20Z, four runs in parallel:**
- **The CI-W0 rerun:** `c1d0b096` fast-forwarded onto `ci/s150-w0` (PR #79), run `46840251866`.
- **CI-M0, re-cut from `c1d0b096`** with `scratchpad/cim0-branch.sh`, patches unchanged:
  - run A: `ci/s150-m0a` `d0898069`, PR #80, run `46840325896`;
  - run B: `ci/s150-m0b` `eb62b396`, PR #81, run `46840345445`;
  - run C: `ci/s150-m0c` `f87b247f`, PR #82, run `46840364161`.
- **Compiled without a build:** each branch differs from its compiled first cut only in the fixed test file (`git diff --stat`, outside `docs/` and `.claude/`).
- **Why in parallel:** the plan cuts CI-M0 from CI-W0's green sha (`PLAN-s150.md:1086`), and both test the same sha. If the rerun is red, the M0 runs are repeated, at CI time only.
- **Ignored:** each PR creation also fired the "Claude Code" `issue_comment` workflow, which was skipped.

### Wave 1 — TASK-15010 (the shapes)

**Dispatched** 2026-12-02 (`data-model`, Opus 5.5, worktree) from local master `0d4d7bc5`, with the brief `scratchpad/dispatch/TASK-15010.md` (R-D6, R-D7, R-D11, R-D14, R-D15).
- **Before CI-W0 was green.** The brief said "after CI-W0 is green", but the plan's rule is "no W1 *merge* before" (`PLAN-s150.md:132`). The Orchestrator dispatched it once the one red had been diagnosed as test-only. The stack merges only after the rerun is green.
- **It was started after the fix-up's local gate,** so the two agents' builds never overlapped.
- **R-5a-61 was sent to it mid-task** (a remark on `EntitlementBalanceRevalued.Replacements`).

**TASK-15010 (`data-model`) returned** at `320962f3`, branch `s150-15010`. Its report is saved verbatim as `.claude/plans/s150/reports/TASK-15010-report.md`.
- **In plain words:**
  - the three inputs S148 stored now have shapes a month's frozen proof can carry: an institution's flex settings, its customary days, and who is on the flex scheme;
  - a custom or HR-facts change scheduled for the future can be cancelled by marking it VOIDED, not deleted;
  - nothing reads or writes any of it yet, so every member is optional, and an old proof reads each as "not set".
- **The shapes:**
  - **`AgreementRuleConfig`:** nine nullable, null-omitted members carry the eighteen settings. `OfficeHours` is a list of `OfficeHoursWindow(Day, Start, End)`, so the ten start and end times live in one member.
  - **`FrozenPiece`:** `OnFlexScheme` and `OnFlexSchemeDayAfter`.
  - **`PlanInputs.MembershipTimeline`:** a list of `FrozenMembershipRow(From, OnFlexScheme)`. Its remark states R-D15's window and first row.
  - **`FrozenConfigRun.CustomaryDays`:** a list of `FrozenCustomaryDay`.
  - **`CustomaryDayPrecedence.Select`:** pure.
  - **The void status:** a `status` column (ACTIVE or VOIDED) with a CHECK on both tables. The two HR-facts unique indexes are partial on ACTIVE, so a voided row never blocks a replacement. The audit CHECKs are widened (R-D6).
  - **R-5a-61:** done.
- **Scope:** 8 files, all in `src/SharedKernel/**` and `docker/postgres/init.sql` (checked by `git diff --stat`). No test changed.
- **Gate:**
  - build 0 errors / 146 warnings; DemoSeed 180; Regression `Category!=Docker` 186; GOLDEN-CHECK empty;
  - `init.sql` and then the demo seed applied on a throwaway PostgreSQL 16 (exit 0, exit 0); 3,370 active HR-facts rows and 18 customs;
  - **Unit: 5 red.** G1 and G4 were expected. Three reflection pins the brief did not predict stop on the new nullable members: `PositionOverrideMergeCompletenessTests.ApplyOverride_CarriesEveryConfigMember`, and `FrozenConfigRoundTripTests.FrozenConfig_RoundTripsEveryMember` and `…FrozenInputs_ManifestSize_Recorded`. They are assigned to TASK-15010-T.
- **Obligations it names for later W1 tasks:**
  - TASK-15011 and 15012: the overlap guard and the HR-facts open-row and current-row lookups filter `status = 'ACTIVE'`.
  - TASK-15013: its readers skip voided rows.
  - **Carried into those briefs at their dispatch as ruling R-D18**, added to `s150-w1-assemble.js` for TASK-15011, 15012 and 15013 and their -T passes. It also covers the two stale audit-action remarks below.
- **Found, not fixed (R-D14):**
  - the stale audit-action remarks `CustomaryDayRepository.cs:183` and `EmployeeHrFactsRepository.cs:146` become false at TASK-15011 and 15012's writers. **Carried to those briefs.**
  - The rest are as R-D14 already assigns.
- **The Orchestrator's obligation at the stack's merge:** `init.sql` changed, so `docs/generated/db-schema.md` is regenerated with `tools/generate_db_schema.py` (pgAdmin's python). Otherwise `check_docs.py` fails CI's docs job.

**TASK-15010-T dispatched** (`test-qa`, worktree) on `s150-15010-t` from `320962f3`, with the brief `scratchpad/dispatch/TASK-15010-T.md` (R-D6, R-D7, R-D11, R-D15; G1-R). It also has the three reflection pins.
- **The override completeness pin:** the nine members are excluded by an explicit, commented list, and only after the code is shown not to carry them through the position-override layer.
- **The round-trip pins:** they are taught the new types, so the round-trip covers every new member.

**TASK-15010-T returned** (`test-qa`, Opus 5.5): `cd49c930` and `4fba324a` on `s150-15010-t`, from `320962f3`, `tests/**` only. Its report is saved verbatim as `.claude/plans/s150/reports/TASK-15010-T-report.md`.
- **In plain words:**
  - every new member survives being written and read back, on all three paths that store or send a month's frozen inputs;
  - a manifest written before wave 1 still opens, with every new member "not set";
  - an unset member leaves no key, so stored months keep their exact text;
  - the customs precedence rule is pinned directly (R-D11).
- **Facts, all Unit:**
  - `PlanInputsStageOneMembersTests`, 7 facts. They cover: the R4 round-trip on every path, whose timeline's first row is the window start (R-D15); the documented JSON forms; explicit false and empty lists kept; no key for null on every writer; the weekday as a name; two pre-W1 manifest literals.
  - `CustomaryDayPrecedenceTests`, 11 cases: every pairing and subset in every order, each skip reason, and the edges.
- **The three reflection pins:**
  - the override completeness pin skips an explicit, commented list of the nine local-profile members, and asserts each name is real. The exclusion is backed by `PositionOverrideConfigs.ApplyOverride` (`:69-117`) and the layer order (`ConfigResolutionService.cs:172-192`);
  - the round-trip pins are taught the new types.
  - **Manifest size:** unchanged for the seeded config (1,608 and 10,673 bytes); every-member-set grows by about 458 bytes per config run.
- **G1 and G4 re-captured under G1-R** (delete, run, copy unedited).
  - G1: one line moved, `SegmentManifestCreated`, with 24 keys added and none removed. That is exactly P-5's W1 cell; no `#nulls` flip.
  - G4: the same 24 keys.
- **Task-local mutations `15010-T/L-1` to `L-6`**, run locally, each red on its named facts.
  - Patches: `scratchpad/15010-T_L-1.patch` … `L-6.patch`.
  - L-6 proves the taught round-trip pin.
- **Gate:** build 0 errors / 146 warnings; Unit **1991 / 1991** (1973 + 18); DemoSeed 180; Regression `Category!=Docker` 186. GOLDEN-CHECK: only G1 and G4. Nothing under `src/`.
- **Found, not fixed:**
  - `ApplyProfileOverlay` copies none of the nine yet. That is already TASK-15011's contract item 1.
  - A stale "41 settings" docstring in `FrozenConfigRoundTripTests.cs`. Carried to TASK-15011-T, the next pass to touch that file.
- **Brief contradiction, accepted:** the timeline has no end member, so contract item 1's "ends Sunday 1 March" is not a stored value. The rows are pinned instead. R-D17's recheck derives the end from M.

**Step 5a, cycle 1, launched** on `0d4d7bc5..4fba324a`:
- 5α (`constraint-validator`);
- Fable (`reviewer`);
- Codex, with the plan row's schema focus (`scratchpad/codex-15010-5a-c1-prompt.txt`).

**The TASK-15010 stack, Step 5a cycle 1** (`0d4d7bc5..4fba324a`):
- **5α: PASS** on all eight items (`.claude/reviews/S150-TASK-15010-5alpha-c1.md`).
  - Each commit is within its authorization.
  - The `init.sql` hunks touch only the two tables, their indexes and the two audit CHECKs.
  - SharedKernel stays pure; no new event type.
  - Only G1 and G4 moved.
- **Codex: APPROVED-WITH-WARNINGS**, 0 / 1 / 1 (`.claude/reviews/S150-TASK-15010-5a-codex-c1.raw.md`).
  - **What it confirmed:**
    - members, null omission and PIN-1's files unchanged;
    - the status column and the partial indexes: no duplicate ACTIVE row admitted, and no VOIDED row blocking;
    - R-D6;
    - precedence per P-12, including 29 February;
    - the timeline serving R-D17;
    - the nine-member exclusion.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 1 / 6 (`.claude/reviews/S150-TASK-15010-5a-reviewer-c1.md`).
  - **What it confirmed:**
    - old bytes unchanged;
    - G1 and G4: 24 keys added, none removed, order kept;
    - no `ON CONFLICT` column target on either table;
    - the override exclusion: both callers of `ApplyOverride` run before the local overlay or without one.

**The Orchestrator's rulings:**
- **R-5a-62, Fable's WARNING: the day-after membership has one meaning.** TASK-15010's remark said "the day after the period's last day, on the settlement piece (the last piece)". TASK-15013's brief said "the piece holding the settlement cutoff freezes the cutoff's next day". They differ: a stayer has no cutoff, and for a leaver the two days differ.
  - **Ruled:** the resolved membership on **M's last day + 1**, on the **last piece** only.
  - **Why:** O-2 (`:191`) already decides it. The exit sits in the month holding the last day on the scheme, and "when the change starts on the 1st of M, the exit is in M−1", so M−1 needs its own last day + 1 for a stayer too. A leaver's exit stays at the frozen cutoff (TASK-15043).
  - **Not sent to the adjudicator:** an existing ruling decides it, and no requirement moves.
  - **What follows:** TASK-15010 tightens the remark ("the last piece", resolved, equal to the timeline's value on that day). TASK-15013's brief is corrected at dispatch by **R-D20**, queued in the assembler.
  - **In plain words:** if someone leaves the flex scheme from 1 March, February's payslip must settle their flex. February can only know that if its frozen record says "off on 1 March". Tying the value to the leaving date would have left every non-leaver's exit unplaced.
- **R-5a-63, Codex's WARNING: the old-manifest facts must use real stored bytes.**
  - The two pre-wave-1 facts read hand-written literals.
  - The committed G1 and G4 text at `0d4d7bc5` are real pre-W1 serializations, and brief item 2 asked for "a literal from before the change".
  - **The fix:** TASK-15010-T copies them unchanged into fixtures.
- **R-5a-64, Fable's NOTEs 1 and 2: resolved values, and never an empty timeline.**
  - **The remarks:** `OnFlexScheme` is the resolved value, and null appears only in a pre-W1 record, read as on. A set timeline is never empty.
  - **TASK-15013's recheck** refuses an empty `used` timeline as it refuses a missing one (R-D20).
- **R-5a-65, Fable's NOTE: which row each id names on `EmployeeHrFactsChanged`** for VOIDED and REPLACED, consistent with SUPERSEDED's convention.
  - TASK-15010 writes it into the remark now.
  - TASK-15012 emits it (**R-D21**, queued).
- **R-5a-66, Codex's NOTE:** `PositionOverrideConfigs.cs:61`'s doc states that the merge carries the central layer's members and excludes the nine local-only settings.
- **R-5a-67, the test-side NOTEs** (TASK-15010-T):
  - the stale "41 settings" docstring, raised by both lenses, is fixed now and dropped from R-D19;
  - the fixture vocabulary uses values the database CHECKs allow (`init.sql:923-942`), not "QUARTERLY", "PAY_OUT" or "PLANNED_HOURS";
  - one fixture gives `OnFlexScheme` and `OnFlexSchemeDayAfter` different values.
- **R-5a-68, no action:**
  - **The overlay pin:** Fable's NOTE is already R-D19, for TASK-15011-T.
  - **Remarks describing wave 1 as finished** (`init.sql:996-997`, `:1043-1044`; R-D7's trigger kinds): they become true when TASK-15011 and 15012 merge. If either is cut, the Orchestrator reverts them.
  - **G4's existing values moved** with the instance factory's counter. That is within G1-R, which judges key sets.
  - **`DELETED`** is pre-existing.
  - **The schema doc** is regenerated at merge, as already recorded.

**Cycle 2 is sequential** on one linear branch:
1. TASK-15010's agent is resumed with its context. It works on `s150-15010-c2` from `4fba324a` (R-5a-62, -64, -65, -66: remarks only; G1 and G4 must not move).
2. Then TASK-15010-T's agent, on top of that (R-5a-63, -67).
3. Then a verification cycle on both lenses.

**The TASK-15010 stack, Step 5a cycle 2.** The fixes ran sequentially on one linear branch.
- **TASK-15010, `882cc004`** (resumed agent; remarks only, three files in `src/SharedKernel/**`). It covers R-5a-62, -64, -65 and -66. Report: `.claude/plans/s150/reports/TASK-15010-c2-report.md`.
  - **R-5a-65's convention**, read from the SUPERSEDED write path (`EmployeeHrFactsEndpoints.cs:235-236`, `:252`):
    - SUPERSEDED and REPLACED put the new row in `FactsId` and the replaced row in `PrecedingFactsId` (for REPLACED, the voided row);
    - VOIDED puts the voided row in `FactsId`, with no `PrecedingFactsId`.
  - Build 0 / 146; Unit 1991.
- **TASK-15010-T, `f717007d`** (resumed agent; `tests/**`). It covers R-5a-63 and R-5a-67 (a)-(d). Report: `.claude/plans/s150/reports/TASK-15010-T-c2-report.md`.
  - **The real bytes:** the two pre-wave-1 facts now read two fixtures, `tests/StatsTid.Tests.Unit/Segmentation/PreWaveOne/*.json`, 7,952 bytes. They hold G1's `SegmentManifestCreated` line and G4's `1.serialize` line at `0d4d7bc5`, copied unchanged.
    - **The Orchestrator verified the copy**: equal md5 after stripping CR. Fable recomputed it.
    - **The golden capture cannot overwrite them:** it writes only named `*.golden` files (`GoldenFile.cs:58-66`).
  - The fixture vocabulary is now CHECK-valid.
  - `OnFlexScheme` and `OnFlexSchemeDayAfter` differ (true / false).
  - Build 0 / 146; Unit 1991; DemoSeed 180; Regression `Category!=Docker` 186. GOLDEN-CHECK: only G1 and G4, unchanged since cycle 1. Nothing under `src/`.
- **Codex cycle 2: APPROVED**, 0 / 0 / 1 (`.claude/reviews/S150-TASK-15010-5a-codex-c2.raw.md`). Its WARNING is closed.
- **Fable cycle 2: APPROVED**, 0 / 0 / 4 (`.claude/reviews/S150-TASK-15010-5a-reviewer-c2.md`). Its WARNING is closed.
  - **R-5a-62 checked against O-2 and against W2c's own use:** TASK-15043's stretches run "to M's calendar days plus the day after" (`PLAN-s150.md:733`), the same day the piece member freezes.

**The cycle-2 NOTEs, ruled:**
- **R-5a-69, carried to the W2c briefs:** TASK-15041, 15043 and their -T passes.
  - **Fable's NOTE 1:** for a leaver, the day-after value could be read as a second exit. **The rule for W2c:** the day-after value places a LEFT_SCHEME exit only when the last piece ends on M's last day. A leaver's exit, LEAVER at the frozen cutoff, takes precedence (`PLAN-s150.md:716`).
  - **The pin:** TASK-15041-T pins the case "leaver on 20 February, HR facts off from 1 March": one exit, LEAVER on 20 February.
  - **The same-day case is also pinned:** a leaver whose last day is the month's last day, with a scheme change starting on the 1st.
- **R-5a-70, Fable's NOTE 3, carried to TASK-15011-T (R-D19 extended):** both period settings now share the fixture value `MONTH`, the only one the CHECK allows. So the overlay pin gives each of the nine a member-distinct value, even where it is not CHECK-valid.
- **R-5a-71, no action:**
  - **Fable's NOTE 2:** the empty-timeline refusal remark runs ahead of the code. It is added to R-5a-68's revert-if-cut list, and TASK-15013-T pins the refusal under R-D20.
  - **Codex's NOTE and Fable's smaller point:** the null wording at `PlanInputs.cs:212` reads clearly with the sentence before it, as Fable judged.
  - **The text check:** `AssertIsPreWaveOneText` omits `onFlexSchemeDayAfter`. That is covered by the typed assertion and the hash-verified bytes.
  - **The line citation** in `PositionOverrideConfigs.cs:63`, and **the second `ApplyOverride` caller,** already found safe in cycle 1.
- **Why not a cycle 3 for the two one-line NOTEs:** both lenses approved, and neither NOTE changes behaviour or misleads alone.

**The GATE's database half, run by the Orchestrator** at the stack tip's files: a throwaway PostgreSQL 16 on port 55432.
- **Result:** `init.sql` exit 0, then `99-demo-seed.sql` exit 0. 3,370 HR-facts rows and 18 customs, all ACTIVE. The cluster was stopped and deleted.
- **Not run:** a follow-up probe of the partial indexes (second ACTIVE open row refused; void then replace on the same date accepted). A shell quoting error stopped it before it reached the database, and the cluster was already torn down.
  - The same probe was run by TASK-15010 on its own cluster (its report).
  - Both lenses checked the index logic in the code.
  - Not repeated: the index text is unchanged since TASK-15010's run.

**The TASK-15010 stack's GATE, code half,** run by the Orchestrator on a trial merge.
- **The trial merge:** worktree `.claude/worktrees/gate-15010`, branch `gate/s150-15010`, `c86540a9`. It merges master `4e511273` with `s150-15010-t` (`f717007d`). It is throwaway and never pushed.
- **Build:** `dotnet build StatsTid.sln -m:2`, 0 errors / 146 warnings.
- **Tests:** Unit **1991** / 1991; DemoSeed 180 / 180; Regression `Category!=Docker` 186 / 186.
- **GOLDEN-CHECK against `0d4d7bc5`:** only `G1-events.golden` and `G4-planinputs.golden` moved; PayPin, DemoSeed goldens, the seed and the draw fingerprint did not.
- **The docs check:** `check_docs.py` fails as expected on the unregenerated `db-schema.md`. It passes once `tools/generate_db_schema.py` has run (74 tables; +4 / −2).
  - At the real merge, the Orchestrator regenerates it on master.
  - The merge's tree must then equal the trial's plus that one file, so this GATE stands for it.
- **Not re-run:** the frontend (tsc, lint, vitest). The stack touches no frontend file.

**TASK-15011 dispatched** (`backend-infrastructure`, worktree) on `s150-15011` from `f717007d`, the TASK-15010 stack's approved tip, before that stack merges.
- **Why now:** the plan holds wave-1 *merges* until CI-W0 is green, not dispatches.
- **The order:** its stack merges after the 15010 stack.
- **The brief:** `scratchpad/dispatch/TASK-15011.md`, assembled with R-D6, R-D7, R-D8, R-D9, R-D12 and R-D18.
- **Its Unit baseline is 1991,** given at dispatch.
- **TASK-15013 follows** once TASK-15011 is past its first build. About 2 GB is free, so two concurrent builds risk being reclaimed by the host.

**The forced restart** (2026-12-02, about 09:46Z). The machine was restarted while TASK-15011 was finishing.
- **What survived:** TASK-15011 had committed `cfa87b44` on `s150-15011` after running its whole gate. Its worktree was clean, and its transcript was intact.
- **What was lost:** the report. The agent was collecting line numbers for it when the machine went down.
- **The gate, recovered from the transcript:**
  - build 0 errors / 146 warnings, confirmed by a `--no-incremental` rebuild of the committed tree;
  - Unit 1991 / 1991, DemoSeed 180 / 180;
  - Regression `Category!=Docker` 185 / 186. The one red is the predicted `PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition`, with "Without a disposition: [`CustomaryDayEndpoints.cs` Exclusive x4 (table: 0)]";
  - GOLDEN-CHECK empty;
  - pay-inputs lock sites in `src` went from 22 to 26: four new exclusive sites, `CustomaryDayEndpoints.cs:143`, `:209`, `:306`, `:416`.
- **The report is being rebuilt** by a second `backend-infrastructure` instance. It works read-only from the commit, the brief and the lost agent's transcript, and does not rebuild.
  - Any choice of the first instance it cannot recover, it marks as its own reading.
  - It also reports anything in the code that looks wrong, under "Second-instance findings".
- **In plain words:** the work and its checks were finished and saved. Only the written account of them was lost, and it is being rewritten from the saved work and the agent's own log.

**CI-M0 B — PASS** (run `46840345445` on `eb62b396`, PR #81, completed 09:44:19Z).
- **The jobs:** six green. `build-and-test` red, as designed.
- **Read by name from the trx files** (the `test-results` artifact):
  - Unit 1973 / 1973 and DemoSeed 180 / 180;
  - Regression: 3,090 executed, the same as CI-W0. 17 failed, 3,073 passed.
- **The red set equals the frozen list** in `EXPECTED-runs.md` exactly: 17 of 17, with none missing and none extra (a script compared the two).
- **The three expected greens passed:**
  - `AfterTheClear_ALaterBookingFits` (M-10 masked by M-9);
  - `BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero`;
  - `PUT_TodayDatedEdit_WhoseRevaluationSkipsASettledGroup_RaisesASettledYearRow`.
- **Proved,** each by its unique red: M-9 (both sites), M-10, M-37, M-45 and `15003-T/L-5`.
- **In plain words:** five deliberate breaks of the settled-year and reversal code were each caught by the test written to catch it, and by no test that should not have noticed.

**TASK-15013 dispatched** (`payroll-integration`, worktree) on `s150-15013` from `f717007d`, the TASK-15010 stack's approved tip.
- **Why now:** TASK-15011 is past its builds, so two agents' builds do not overlap.
- **The brief:** `scratchpad/dispatch/TASK-15013.md` (R-D14 to R-D18, R-D20).
- **Its Unit baseline is 1991.**
- **Its report** is kept in a file as it works, so a second restart cannot lose it.

**TASK-15011 returned** (`backend-infrastructure`, Opus 5.5): `cfa87b44` on `s150-15011`, from `f717007d`.
- **Scope:** five files, +596 / −55, all within the ledger row's files.
- **The report was rebuilt** by a second instance of the same agent. It worked read-only from the commit, the brief and the first instance's transcript, and did not rebuild. It is saved verbatim as `.claude/plans/s150/reports/TASK-15011-report.md`.
  - It is marked as reconstructed.
  - Where the transcript does not record the first instance's reasoning, the report marks the reading as the second instance's.
- **In plain words:**
  - an institution's eighteen local flex settings now travel with every resolved configuration, so each month's frozen proof records them. Nothing computes with them yet, so no payslip moves;
  - every customary-day change now waits its turn behind payroll, like every other change to a dated pay input;
  - it lists on HR's worklist each already-paid month and settled holiday year holding a day it touches;
  - a custom that has not started can be voided, and "on request" customs are refused.
- **Built:**
  - **The overlay:** `ApplyProfileOverlay` copies the nine members, from the local profile only.
  - **The lock:** create, withdraw, reinstate and void each take the pay-inputs lock exclusive as their first statement (`CustomaryDayEndpoints.cs:143`, `:209`, `:306`, `:416`).
  - **The worklist:** `CUSTOMARY_DAY_CHANGE` for exported months and settled years; one trigger per month and per year per write; `EffectiveFrom` is the write's first reached day; the trigger's event is the write's own `CustomaryDayChanged`.
  - **The void:** `POST …/customary-days/{id}/void`. It refuses a started custom and a voided one with 409, by name.
  - **`ON_REQUEST`:** refused with 400 `NOT_SUPPORTED` on create and on reinstate (R-D9).
  - **The response** gains `status`.
- **The lock order:** the report finds no inversion against any order in Block C.
- **Gate:** the first instance's, recorded above under "The forced restart".

**The Orchestrator's rulings on the report:**
- **R-D22, customs reach the employee's own organisation only** (the second instance's F2).
  - **The finding:** coverage matches the custom's exact organisation, so a custom stored on a MAO covers no one. If TASK-15013's reader applied a MAO's customs to the organisations under it, the worklist would under-list.
  - **Ruled:** both sides use the exact organisation, which TASK-15013's brief already says ("one organisation's rows"). It was sent to TASK-15013 mid-task. TASK-15011-T and TASK-15013-T pin it.
  - **Found, not fixed:** the create route accepts a MAO address, where a custom then reaches no one. It is a candidate for the QUAL register at close.
  - **In plain words:** HR's list and payroll must read the same customs. Otherwise a day payroll pays differently could be missing from HR's list.
- **R-D23, the two customs reads that keep voided rows, accepted** (the report's declared deviation from R-D18).
  - The list shows history, including voided rows.
  - The row lock refuses a voided row by name (409) rather than with a 404.
  - Neither read decides what is in force. TASK-15011-T pins both.
- **R-D24, TASK-15011 as built, for TASK-15011-T.**
  - **The census row text:** `EXCLUDED: customs re-derive quota use from W2d (TASK-15051)`, without the uppercase word `REDERIVES`. For such a row the test looks for the literal `Rederive` in the endpoint file.
  - **`EffectiveFrom`** is one value per write.
  - **The reach:** only the custom's own days in the write's span.
  - **Over-listing is by design.**
  - **The Orchestrator checked the settled-year path in the code** (`CustomaryDayThreatensSettledYearAsync`). It clips to the year's span but not to today. So voiding a future custom whose day lies inside a settled year can land a `SETTLED_YEAR` row, and brief item 5's "and nothing else" holds only outside every paid month and settled year. TASK-15011-T pins both cases from the spec.
  - **A correction made before dispatch:** the Orchestrator's first draft said every reach is clipped at the next month's first day. That is true only for exported months.
- **The report's brief contradiction:** the restart prompt said "one docstring mention". The census test skips five doc-comment hits, and the Orchestrator's prompt was wrong. No action.
- **F1** (a started single-date custom whose day is still ahead cannot be voided): this matches the spec ("not yet started" is `valid_from` after today). Withdraw is the route for such a custom. It is carried to TASK-15014 for the editor's wording.
- **F3** (a possible deadlock between this writer and a Skema save on one employee's worklist rows; not verified) and **F4** (one query per reached day per covered employee, under the exclusive lock; not measured):
  - both go to the 15011 stack's Step 5a as named focus items for both lenses;
  - F4 is entered in the performance register at the stack's merge, with the lenses' reading.
- **F5** (the audit row's JSON carries `status`), **F6** (`NOT_SUPPORTED` names `PaidMode` on reinstate, whose body has no such field) and **F7** (one `EffectiveFrom` per write, as ruling A7 does for a configuration write):
  - F5 and F7 are accepted;
  - F6 is carried to TASK-15014, which maps the field in the reinstate dialog.
- **Found, not fixed, outside TASK-15011's files:**
  - **SharedKernel remarks:** `BackdateWorklistRowCreated.cs:53-60` and `:62-83` lack the new kind, and `CustomaryDayChanged.cs:4-5` still says "create, withdraw, reinstate".
    - The Orchestrator fixes these at the 15011 stack's merge (remarks only; G1 does not move).
    - The HR-facts kind's entries follow at TASK-15012's merge.
  - **`WorklistList.tsx`'s label and `CustomaryDaysEditor.tsx`'s `ON_REQUEST` option** are already TASK-15014's.
- **The shortcut** at `HrBackdateWorklistRepository.cs:2063` (Low; over-listing) is registered at the merge (Step 5b).
- **The demo's plus cap.**
  - Every seeded local profile sets `flex_plus_cap_hours = 37` (`99-demo-seed.sql:7247-7275`). With the overlay, every demo month's frozen configuration therefore carries `FlexPlusCapHours: 37`.
  - PIN-1 compares pay lines only, so it does not move: `PayLineCanonicaliser` excludes the manifest.
  - The 15011 stack's Step 5a checks that no Docker fact pins a demo month's frozen-configuration bytes. CI-W1 is the proof.

**TASK-15011-T dispatched** (`test-qa`, worktree) on `s150-15011-t`, from `cfa87b44`.
- **Its own worktree:** TASK-15011's worktree is still locked by the lost agent. That follows TASK-15010-T's precedent.
- **The brief:** `dispatch/TASK-15011-T.md` in this session's scratchpad (`c5c4630d…`), assembled with R-D9, R-D12, R-D18, R-D19, R-D22, R-D23 and R-D24.
- **Its baseline:** Unit 1991; Regression `Category!=Docker` 185 / 186. The census red is the one its row must turn green.
- **The build lock.** About 1.5 GB of RAM was free, and TASK-15013 was building.
  - Both agents now take one shared lock directory around every `dotnet build` and `dotnet test`. It was sent to TASK-15013 mid-task, with R-D22.
  - Each agent keeps its report in a file as it works.

**CI-M0 C — PASS** (run `46840364161` on `f87b247f`, PR #82, completed 10:50:33Z).
- **The jobs:** six green, and `build-and-test` red as designed.
- **Read by name from the trx files:**
  - Unit 1973 / 1973 and DemoSeed 180 / 180;
  - Regression: 3,090 executed, 10 failed, 3,080 passed.
- **The red set equals the frozen list:** 9 facts plus one theory case. `MixedSave_ClearWorkAndBookWithinRemaining_Succeeds_UsedEnds250572` failed only for `repostUnchanged: False`; its `True` case passed.
- **The expected green passed:** `FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74`.
- **Proved,** each by its unique red: `15003-T/M-6`, M-8, `15004-T/L-2`, `15006/L-1` and `15006/L-2`.

**TASK-15013 returned** (`payroll-integration`, Opus 5.5): `23e21ee8` on `s150-15013`, from `f717007d`.
- **Scope:** six files, +621 / −60, exactly the ledger row's: `PeriodCalculationService.cs`, two reader pairs, and Payroll `Program.cs`.
- **The report** is saved verbatim as `.claude/plans/s150/reports/TASK-15013-report.md`.
- **In plain words:**
  - payroll now reads whether each person is on the flex scheme, and each institution's customary days;
  - a month is cut where membership really changes, as a mid-month transfer already cuts it;
  - each month's proof freezes both, plus the person's membership history from the flex ledger's first month to the day after the month;
  - the safety recheck before a recording refuses when either changed in between;
  - nothing calculates with them yet, so no payslip moves.
- **Built:**
  - **Two readers:** literal SQL, `status = 'ACTIVE'` in the SQL, pooled connections, no lock. They are registered at Payroll `Program.cs:156-157`.
    - The HR-facts reader reads all of a person's rows, unclipped (R-D17).
    - The customs reader reads the piece's own organisation (R-D22).
  - **Both refuse by name at call time** (R-D16). The HR-facts check comes second at the top of `ReadPlanHistoriesAsync`, after the organisation check. The customs check comes first in `ResolvePieceCustomsAsync`.
  - **The boundary:** membership change dates are merged into `EmployeeProfileEffectiveDates`, as transfers are.
  - **The pure functions:** `BuildMembershipTimeline`, `IsOnFlexScheme`, `MembershipChangeDates` and `MembershipWindow`.
  - **The frozen values:** the per-piece value is resolved; the day-after value is on the last piece (R-D20); customs are frozen per configuration run with P-12's precedence and the paid mode.
  - **The recheck** compares the timeline, building its fresh one from the frozen first row (R-D17).
  - **Replay** reads only the frozen copy. A W0 manifest has nulls in all the new members and is not refused for that.
- **Gate:**
  - build 0 / 146, no test edit, because the new parameters go last;
  - Unit 1918 / 1991 and Regression `Category!=Docker` 184 / 186. Every red is the HR-facts reader's refusal by name, in fixtures that build the service without the readers (R-D16's accepted cost);
  - DemoSeed 180; GOLDEN-CHECK empty;
  - the readers' SQL was run through `psql` on a throwaway PostgreSQL 16;
  - the build lock was never waited on.
- **The predicted Docker red:** `EmployeeHrFactsTests.Edit_CreatesNoPayrollBoundary`. Its 16 March supersede turns membership off, so it is now a cut, by design (R5, P-7). TASK-15013-T re-pins it.

**The Orchestrator's rulings on the report:**
- **Declared deviation 1, accepted: a `used` with no timeline, or an empty one, is refused in the comparison, after the fresh derivation.**
  - **Why:** the derivation's own refusals keep their order, and both refusals are by name and write nothing.
  - **The mutation pins:** TASK-15013's first draft refused it before any read. Three recheck facts then passed for the wrong reason, which would have masked M-52. The late refusal keeps those facts honest.
  - TASK-15013-T pins both refusals (R-D25).
- **Declared deviation 2, accepted:** the HR-facts check comes second, after the organisation check. Both run before any read, and `OrganisationHistoryWiringTests` keeps failing only on its own refusal.
- **Declared deviation 3, accepted:** the window ends on the period's last day plus one. Every writing route plans exactly one calendar month (R-47).
- **The brief contradiction on the recheck's writer list.**
  - The remark names the customs and HR-facts writers as takers of the pay-inputs lock. TASK-15011 makes that true for customs; TASK-15012 makes it true for HR facts.
  - **The merge order:** the TASK-15011 stack merges before the TASK-15013 stack. If TASK-15012 is cut, the Orchestrator reverts that parenthetical, which joins R-5a-68's revert-if-cut list.
  - **In plain words:** the recheck only catches an edit that waits its turn. Until the HR-facts writer waits, an HR-facts edit can slip in between the check and the recording. Nothing pays from membership in W1, so that changes no payslip.
- **The adjudication's "21 of 22" constructions, corrected to 20.** `OrganisationHistoryWiringTests` omits every reader on purpose, and `RuleEngineFailureLoggingTests` never plans. TASK-15013-T classifies all 22 itself.
- **The Size widening M → L for TASK-15013-T** is the adjudication's Ruling 1, a brief-level ruling. No requirement moves.
- **A new ruling, R-D25, for TASK-15013-T:** TASK-15013 as built. It covers:
  - the pure functions to pin;
  - S's four window cases;
  - the two timeline refusals, after a derivation that succeeds;
  - `PayInputsRecheckTests.Frozen()`, which needs a timeline;
  - the census of 20;
  - the cut's cause, `EmployeeProfileChange`, as for a transfer;
  - `Edit_CreatesNoPayrollBoundary`'s first red at `:568`.
  - **It adds Docker facts that read every column form back through each Postgres reader.** TASK-15013 ran the SQL only through `psql`, so the .NET type mapping has never executed.
- **The cross-domain need,** a `BoundaryCause` of its own for a membership change, in SharedKernel.
  - **Not built in W1:** the ledger row asks for the transfer precedent, which records the cut as `EmployeeProfileChange`.
  - It is recorded as a candidate for the close's backlog review. A dedicated cause would let `boundary_cause_summary` say why a month was cut.
- **Found, not fixed:** remarks the Orchestrator fixes at the 15013 stack's merge.
  - `EmployeeHrFactsResolver.cs:9-10` and `init.sql:983`, as R-D14 already assigns;
  - `BoundaryDetector.cs:180-181` and `PeriodPlanner.cs:634-637` (SharedKernel). These name the transfer dates but not the membership change dates. Remarks only; G1 does not move.
- **Performance:** each calculation adds one HR-facts read and one customs read per organisation. That is cheap, so no F-row.

**TASK-15013-T dispatched** (`test-qa`, worktree) on `s150-15013-t`, from `23e21ee8`.
- **The brief:** `dispatch/TASK-15013-T.md` in this session's scratchpad, assembled with the adjudication (R-D15, R-D16, R-D17), R-D18, R-D20, R-D22 and R-D25.
- **Its baseline:** Unit 1918 / 1991 and Regression `Category!=Docker` 184 / 186. Every red must turn green.
- **The build lock:** it shares the lock with TASK-15011-T.

**The CI-W0 rerun — GREEN** (run `46840251866` on `c1d0b096`, PR #79, completed 10:51:13Z).
- **All seven jobs green:** build-and-test, Smoke, E2E, frontend-build, docs, gitleaks and lizard.
- **Read by name from the trx files:** Unit 1973 / 1973, DemoSeed 180 / 180, Regression 3,090 / 3,090. The executed count is the same as the first CI-W0 run.
- **PIN-1 2 / 2:** `World20260115_December2025_EqualsGolden` and `World20260715_June2026_EqualsGolden` passed on the unchanged goldens.
- **The renamed fact passed:** `…ScheduledChange_SecondPassMovesOnlyWhatTheFirstDidNotMove` (R-5a-59).
- **In plain words:** W0 (QUAL-284 on the weekly core) is proved on CI. That opens the gate for wave-1 merges.

**CI-M0 A — PASS, after one extra red was traced** (run `46840325896` on `d0898069`, PR #80, completed 10:58:49Z).
- **The jobs:** six green; `build-and-test` red, as designed.
- **The counts:** Unit 1973 / 1973, DemoSeed 180 / 180; Regression 3,090 executed, 32 failed.
- **The 31 frozen reds** are all red.
- **The expected greens passed:**
  - `FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74`;
  - the day-bound parity theory, `DayBound_VacationFittingTheRoundedRoom_NearTheCap_Accepted_OnBothHosts`, both cases.
- **One extra red, a STOP under the read-off rule:** `SkemaCellClearRaceTests.ClearThenInLockQuotaRefusal_RollsBackTheClear`, "expected the in-lock quota 422, got 200: {"saved":2}". It passed in the CI-W0 rerun.
- **Traced** by a read-only `trace` agent:
  - **The cause:** `15003-T/L-4` alone. It changes the open-year in-lock gate's cap from `guardCap + (Δ − J)` to `guardCap + Δ` (`SkemaEndpoints.cs:3464`).
  - **The fact's values:** cap 25, `used` raised to 25 by SQL while the request waits in the queue, Δ = +1. So the mutated gate passes 26 ≤ 26 where the real one refuses 26 > 25.
  - **Every other mutation in run A is ruled out by its path:** L-3 is the day bound, L-6 the care-day guard, M-36 and L-4 the settled-year path, and the rest live in other files.
- **The verdict:**
  - It is a legitimate catch: the fact asserts the in-lock refusal the mutation breaks.
  - It is not flaky: the race is ordered by watching the lock queue.
  - It is not a fixture fault.
  - The partition check did not count this class among the facts that reach the gate.
- **Recorded:** the row is added to run A's list as a read-off addition, red under `15003-T/L-4` and not unique. `InLockGate_OpenYear_TwoDaysBeyondRemainingWithCarryover_Refused_WritesNothing` stays that mutation's unique red.
- **Proved,** each by its unique red: M-11, M-12, M-13, M-36, M-40, M-47, `15004-T/L-4`, `15003-T/L-3`, `15003-T/L-4`, `15003-T/L-6` and `15006/L-3`.
- **CI-M0 is complete:**
  - A, B and C all PASS. Every W0 mutation in the plan is proved on CI, apart from the three already proved by local runs.
  - The evidence PRs #79-82 stay open until master is pushed. They are closed before that push (the S149 #78 lesson).
- **In plain words:** every deliberate break of W0's code was caught by a test. One test caught a break nobody had predicted it would. It was doing its job, and the record now names it.

**The TASK-15010 stack merged:** `38769815` on master. It is a `--no-ff` merge of `s150-15010-t` (`f717007d`), with `docs/generated/db-schema.md` regenerated in the same commit (74 tables; +4 / −2).
- **The merge's code tree equals the GATE's trial merge** `c86540a9`. `git diff c86540a9 -- src tests docker tools frontend` printed nothing, so the GATE stands for it.
- **`check_docs.py`:** all hard checks passed.
- **Worktrees:** the merged ones (`s150-15010-t`, `s150-15010-c2`), the trial merge's (its branch `gate/s150-15010` deleted) and `ci-m0` are being removed.

**TASK-15011-T returned** (`test-qa`, Opus 5.5): `1fda339a` and `2ceb514e` on `s150-15011-t`, from `cfa87b44`.
- **Scope:** `tests/**` only, seven files, +1249 / −6.
- **The report** is saved verbatim as `.claude/plans/s150/reports/TASK-15011-T-report.md`, recovered from its transcript, because its file copy was condensed.
- **In plain words:** the tests prove the overlay copies each of the nine settings on its own, from the local profile only. They also prove the four customs routes wait on the lock, the worklist rows land exactly once per month and year with the write's own event, the void, and the on-request refusal.
- **Local:**
  - Unit 2014 / 2014 (+23), DemoSeed 180;
  - Regression `Category!=Docker` 186 / 186. The census red is now green.
  - **The census proof:** the new table reds "found 0" on `f717007d`, and with one lock removed it reds "x3, table 4".
  - Four local mutations, `15011-T/L-1` to `L-4`, bite the overlay facts.
- **Docker, CI-pending:** 17 facts.
  - **Lock census:** 4 facts.
  - **`CustomaryDayWorklistTests`:** 5, including R-D22's MAO fact.
  - **`CustomaryDayVoidTests`:** 6. These include R-D24's two void cases: beyond every paid month and settled year, nothing else is written; inside the settled year 2025, one `SETTLED_YEAR` row.
  - **`CustomaryDayOnRequestTests`:** 2.
  - Six Docker mutations, `L-5` to `L-10`, are saved for CI-M1. L-6 and L-7 mask each other, so they run separately.
- **Its brief contradictions:**
  - `EffectiveFrom` on a withdrawal is the first reached day, not the stretch's start. That matches R-D24.
  - A custom valid from today counts as started. That matches R-D18's "not yet started", read against today.
- **Docker-world assumptions it could not run:**
  - a GlobalAdmin can create a custom on `MIN01`;
  - the settled-year write needs only `vacation_settlements`;
  - `HK` exists in `agreement_configs`.

**The TASK-15011 stack's Step 5a, cycle 1, launched** on `f717007d..2ceb514e`.
- **5α (`constraint-validator`): PASS** on all eight items.
  - Each commit stays within its authorization.
  - No string-built SQL and no secrets; every commit has the trailer.
  - No golden moved.
  - The census row is present, with 18 exclusive and 3 shared.
  - The one `shortcut(pending)` is in the report.
  - The void route's authorization and LocalAdmin floor match its siblings (`CustomaryDayEndpoints.cs:387-458`).
- **Fable (`reviewer`) and Codex** are running. Codex's focus is the worklist reach (`scratchpad/codex-15011-5a-c1-prompt.txt`). Both lenses have F3, F4 and the demo plus cap as named focus items.

**The TASK-15011 stack, Step 5a cycle 1** (`f717007d..2ceb514e`).
- **5α: PASS** (recorded above).
- **Codex: BLOCKED**, 1 BLOCKER / 2 WARNINGs / 1 NOTE (`.claude/reviews/S150-TASK-15011-5a-codex-c1.raw.md`).
  - **What it confirmed:**
    - no under-listing found. Coverage intersects the exact organisation and the agreement histories per day, with no `is_active` filter; recurrence, transfers and agreement changes are handled; a change on 31 December 2025 reaches January 2026 through the week widening;
    - every route takes the exclusive lock first and writes its worklist rows in its transaction;
    - the void, the ACTIVE filters, the vocabulary and the `ON_REQUEST` refusals match the rulings;
    - the overlay copies from the profile only;
    - no golden pins a demo month's frozen configuration bytes;
    - the 17 Docker facts' F reds are supported, and the six patches target their paths;
    - `MIN01` creation, `HK` and the balance-free settled-year path all hold.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 2 / 6 (`.claude/reviews/S150-TASK-15011-5a-reviewer-c1.md`).
  - **What it confirmed:**
    - no under-listing in any case tried;
    - the lock order, with no inversion against Block C;
    - the void's audit trail, and each trigger naming its write's own event;
    - the overlay, run last and from the profile only;
    - the demo plus cap: PayPin compares pay lines and balances, and no golden holds a demo manifest;
    - the void route's access check;
    - no expected value taken from a run.

**The Orchestrator's rulings:**
- **R-5a-72: the deadlock (F3), Codex's BLOCKER and Fable's WARNING. Fixed now, in cycle 2.**
  - **The case:** a customs write holds the pay-inputs lock but no employee lock; a Skema save holds the employee lock but never the pay-inputs lock. So the employee's worklist rows are the only thing they share.
    - The customs writer appends settled-year rows in SQL order (type, year).
    - The Skema save appends them in the request's type order (`SkemaEndpoints.cs:3335`, `:3563`).
    - Fable's case: VACATION 2024 and SPECIAL_HOLIDAY 2023, both settled; a March 2025 save; a custom on 12 March 2025. The two transactions each wait for the other, and PostgreSQL aborts one.
  - **Ruled:** one canonical order for an employee's worklist rows inside a transaction.
    - EXPORTED_MONTH rows first, by (year, month);
    - then SETTLED_YEAR rows, by (type, ordinal string comparison) then year;
    - one helper, used by both writers, sorted in C# and never by SQL collation.
  - **Scope:** `SkemaEndpoints.cs` is cross-domain authorized for the order of its worklist writes only. The fix-up also delivers a census of every worklist-row writer and the lock that serialises it against the Skema save.
  - **Why now and not at W2d:** TASK-15051 gives the customs writer the employee locks, which also removes the collision. But the owner prefers the complete fix, the change is small, and the canonical order stays as a second safeguard after W2d.
  - **In plain words:** two people saving at the same moment could each grab half of what the other needed, and one would get an error. Making everyone grab things in the same order removes that.
- **R-5a-73: F4, the hand-off's cost under the exclusive lock** (Codex's WARNING, Fable's NOTE). **Registered as F14** in `docs/operations/performance-finding-register.md`.
  - **Not measured.** Codex estimates 10 to 40 seconds for a ten-year recurring custom across 3,370 employees; Fable estimates seconds for a 1,000-person organisation.
  - **The upgrade is carried to TASK-15051's brief,** because that task rewrites this writer in W2d: set-based reads, a batched selection, and a measurement under the lock.
  - **A `shortcut(F14)` marker** goes on the hand-off in cycle 2.
- **R-5a-74: the boundary week** (Fable's WARNING). No fact pins the week widening that keeps the worklist from under-listing.
  - TASK-15011-T adds a Docker fact: a custom on Tuesday 31 March 2026 with only April 2026 exported lists April, `EffectiveFrom` 2026-03-31.
  - It adds two Docker mutations (`firstExamined = earliestExport`; the day's own month only) for CI-M1.
- **R-5a-75: mutation evidence for eight Unit cases** (Codex's WARNING). Each gets a named local mutation with its red, or a stated reclassification under M-ID / R-5a-29. TASK-15011-T reports a table covering all 23.
- **R-5a-76: L-6 and L-7** (both lenses' NOTEs). Neither has a unique red fact. They are relabelled, and they run in separate CI-M runs.
- **R-5a-77: overlay completeness for every member** (Fable's NOTE). The completeness pin saw only three name prefixes.
  - TASK-15011-T adds a reflective fact over every `AgreementRuleConfig` property through `ApplyProfileOverlay`, on the model of `PositionOverrideMergeCompletenessTests`.
  - TASK-15041 and TASK-15072 edit this method next.
- **R-5a-78: the export clip's premise** (Fable's NOTE, unproven). Every open-ended writer since S138 assumes no month after the current one can be exported.
  - The cycle-2 backend agent traces the send, approval and export paths and answers with file:line. Report only.
  - If a future month can be exported, it is a finding against every writer, not only this one.
- **R-5a-79: wording.** `CustomaryDayVoidTests.cs:37`: 24 December 2027 is a Friday. `CustomaryDaysTests.cs:20`: four writes, not three.
- **No action:**
  - Codex notes that TASK-15011-T's "a custom starting today is unspecified" was not open: the binding rule is `valid_from > today`, and the pin follows it.
  - The MAO NOTE stays found-not-fixed, as a QUAL candidate at close.
  - The settled-year path's missing today clip is confirmed correct by Fable.

**Cycle 2 runs in parallel, on two branches:**
1. **TASK-15011 (5a c2)** (`backend-infrastructure`, a fresh worktree agent, because the first instance was lost to the restart): R-5a-72, R-5a-73's marker, and R-5a-78's answer, on `s150-15011-c2` from `2ceb514e`.
2. **TASK-15011-T (5a c2)** (its agent resumed with its context): R-5a-74, -75, -76, -77 and -79, on `s150-15011-t`.
   - When the backend fix-up returns, it merges `s150-15011-c2` and adds R-5a-72's ordering facts.
3. **Then a verification cycle on both lenses.**

**TASK-15013-T returned** (`test-qa`, Opus 5.5): `9905210f` and `31f83eac` on `s150-15013-t`, from `23e21ee8`.
- **Scope:** `tests/**` only, 33 files, +1878 / −23.
- **The report** is saved verbatim as `.claude/plans/s150/reports/TASK-15013-T-report.md`.
- **In plain words:** the tests prove TASK-15013's four changes:
  - the membership window and timeline;
  - the cut at a real membership change, and no cut for a regime-only or "now explicitly on" row;
  - the frozen values, including the day after for a stayer and a leaver, and customs per day by precedence;
  - the recheck refusing every change made after the calculation.
  - They found no defect in TASK-15013.
- **Local:**
  - Unit 2022 / 2022: 1991 + 31 new; the 73 reds are green.
  - DemoSeed 180.
  - Regression `Category!=Docker` 186 / 186: the 2 reds are green.
  - GOLDEN-CHECK empty, and no `src` change.
  - **No expected value changed.** `PayInputsRecheckTests.Inputs()` gained a timeline whose first row is 1 March (R-D25).
- **Fixtures:**
  - The brief's census command finds 22 files. Five more sites construct the service with target-typed `new(`.
  - Of the 27 sites, 25 got both fakes, from the two shared kits. `OrganisationHistoryWiringTests` stays unwired on purpose, and `RuleEngineFailureLoggingTests` never plans.
- **Mutations, run locally in a detached worktree in the scratchpad** (the harness refused one under `.claude/worktrees`; removed afterwards):
  - **M-20:** red on its own fact, `FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne`, and four more.
  - **M-38:** red on `FrozenTimeline_RegimeOnlyRow_OneRun` and three more.
  - **Task-local `15013-T/L-1` to `L-14`:** each red on its named facts.
  - **Not proved by a single mutation:** `MembershipEditedInsideTheMonthAfterTheCalculation_Refused`. Pieces, runs and the timeline each catch it. M-7 was not run because the build lock stayed busy, and the report says so.
- **M-19's CI-M2 patch:** `scratchpad/plan-M-19.by-15013-T.at-31f83eac.patch`, on the configuration-run comparison in `EnsurePayInputsUnchanged`.
- **Docker, CI-pending:**
  - `CustomEdit_TripsTheRecheck` and `MembershipEdit_TripsTheRecheck`, plus a variant dated before M and after S. The edits are made by SQL, because neither writer takes the pay-inputs lock on this base.
  - The W0 manifest replay.
  - The two readers' read-back facts (R-D25), including R-D22's MAO case.
  - **The re-pin:** `Edit_CreatesNoPayrollBoundary` is split into `Edit_MembershipSupersede_CutsThePayrollMonthAt16March` (F) and `Edit_RegimeOnlySupersede_CreatesNoPayrollBoundary` (R).
- **Brief contradictions:**
  - `MembershipChangeDates` is private, so the cut is pinned through `BuildPlanWithHistoriesAsync`.
  - The census is 27 sites, not 22.
  - A local twin of the replay fact was added.
- **The build lock:** about twelve waits. No stale lock and no MSB4166.

**The TASK-15013 stack's Step 5a, cycle 1, launched** on `f717007d..31f83eac`, with three lenses:
- 5α (`constraint-validator`);
- Fable (`reviewer`);
- Codex, with the plan row's focus on payroll export and retroactive corrections (`scratchpad/codex-15013-5a-c1-prompt.txt`).
- **It runs while the TASK-15011 stack's cycle-2 fix-ups run.** The merge order stays: 15011's stack, then 15013's.

**TASK-15011 (5a c2), part 1 returned** (`backend-infrastructure`, a fresh worktree agent): `3b73556f` on `s150-15011-c2`, from `2ceb514e`.
- **Scope:** two files, +60 / −6.
- **The report** is saved verbatim as `.claude/plans/s150/reports/TASK-15011-c2-report.md`.
- **R-5a-72 as built:**
  - **The helper:** `WorklistRowOrder.SettledYears` (`HrBackdateWorklistRepository.cs:245-276`), an ordinal comparer on (type, year).
  - **The customs writer** sorts `selected` with it (`:2140-2145`). Its exported months stay in a `SortedDictionary` by (year, month), written before the years.
  - **The Skema save** sorts `settledReports` (`SkemaEndpoints.cs:3568-3569`). That loop holds its only worklist upsert, and the save writes no EXPORTED_MONTH row.
  - **Why `settledReports` and not `balanceTypes`:** sorting the report list changes only the relative order of the worklist events.
  - **The IN-TX ORDER RULE remark** names the row order (`:2664-2673`).
  - **The `shortcut(F14)` marker** is at `:2106`.
- **The census of worklist-row writers** (14 rows, in the report): every writer except the customs writer either holds the employee lock or writes rows the Skema save never writes. No other ordering finding.
- **Gate:**
  - build 0 / 146, twice (the second `--no-incremental`, on the committed tree);
  - Unit 2014, DemoSeed 180, Regression `Category!=Docker` 186;
  - GOLDEN-CHECK empty.
  - **The build lock:** the PowerShell recipe tries once and lost the race three times, so the agent wrote a waiting wrapper, `scratchpad/c2-locked.sh`, on the same lock directory.
- **Declared deviation, accepted:** only the SETTLED_YEAR order is coded. Months are integers, ordered the same by SQL and by the `SortedDictionary`.

**Two new findings from part 1, ruled:**
- **R-5a-85: a one-row deadlock that ordering cannot prevent.**
  - **The case:** an on-behalf Skema save holds the employee's `users` row `FOR UPDATE` (`SkemaEndpoints.cs:2617` → `UserRepository.cs:434`). A customs write inserting a NEW worklist row for that employee waits on the foreign key's `FOR KEY SHARE`. The save then upserts that same new row, and the two deadlock.
  - **Ruled: closed by TASK-15051 (W2d).** The customs writer then takes the employee lock, as Block C requires, so the two serialise.
  - **Carried to TASK-15051's brief and its -T pass** as a Docker race fact. Two alternatives are noted for the record:
    - the hand-off taking `FOR KEY SHARE` on its covered `users` rows first;
    - the on-behalf read using `FOR NO KEY UPDATE`, which is Security's file and SEC-062's design.
  - **If TASK-15051 is cut,** this is registered as a QUAL row.
  - **In plain words:** in a rare case, HR saving someone's timesheet while an administrator changes a custom can still make one of them fail. The planned W2d change makes them take turns.
- **R-5a-80: a month after the current one CAN be sent, approved and exported** (the answer to R-5a-78).
  - **What the Orchestrator checked:** the send admission accepts any month from 2020 to 2100 (`ApprovalEndpoints.cs:307-310`), and payroll's `RefusePeriodNotAMonth` checks shape only (`Program.cs:1098-1106`).
  - **The consequence:** every open-ended worklist writer since S138, and the customs writer, clips its search at the next month's first day on the premise that later months are never exported. A change reaching an early-exported month is therefore not listed for HR. That breaks P-9's never-under-list, and it is pre-existing code.
  - **Ruled: remove the premise; do not guard the product.**
    - The writers bound their search by the employee's latest exported month, never by today. That is correct whether or not the product ever allows early sending.
    - **In this cycle:** the same file is next edited by TASK-15012, whose reach shares the premise.
    - **The resume failed.** Part 1's agent could not be resumed twice ("its worktree could not be verified"), so a fresh agent does part 2 on `s150-15011-c3`, from `3b73556f`.
  - **TASK-15012's brief is corrected at dispatch:** R-D13's "an exported month is past by definition, so a change wholly in the future lists nothing" rests on the same premise. It becomes ruling R-D26.
  - **An open question for the owner (not blocking; recorded neutrally):** should the product refuse sending, approving or exporting a month that has not started, or not ended? Nothing in the code decides it today. Correctness no longer depends on the answer.
  - **In plain words:** the worklist assumed nobody can pay out next month early. Nothing actually stops that, so the worklist now looks at what has really been paid instead of at the calendar.

**TASK-15011-T (5a c2) progress:**
- R-5a-74..79 are under way (`e52c11c6` seen).
- It was told to merge `s150-15011-c2` and add R-5a-72's ordering facts:
  - the comparer, ordinal and type before year;
  - the Skema save's event order;
  - the customs writer's order, proved by a reversal mutation.
- The part 2 merge (`s150-15011-c3`) and its facts follow when part 2 returns.

**The TASK-15013 stack, Step 5a cycle 1** (`f717007d..31f83eac`):
- **5α: PASS** on all eight items:
  - only the authorized Payroll files and tests changed;
  - literal parameterised SQL;
  - Payroll's own connections, with no new project reference;
  - the registrations at `Program.cs:156-157`, with the new parameters last and optional;
  - no golden moved and no shortcut added.
- **Codex: APPROVED**, 0 / 0 / 4 (`.claude/reviews/S150-TASK-15013-5a-codex-c1.raw.md`). It confirmed:
  - both routes recheck freshly calculated inputs, never stored manifests, so the refusal of a `used` plan without a timeline cannot block a legitimate W0 replay;
  - reusing the frozen start is sound;
  - the readers, the boundary, replay and the wiring of all 27 sites.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 1 / 10 (`.claude/reviews/S150-TASK-15013-5a-reviewer-c1.md`).
  - **It confirmed:** domain correctness, all four window cases checked against every `FlexOpening` construction, replay, the recheck, isolation, and the census of 26 files.
  - **No production defect.**

**The Orchestrator's rulings (the 15013 stack):**
- **Fable's WARNING:** `EmployeeHrFactsEndpoints.cs:35-38` says HR-facts writes are "not frozen into a month's proof and are not a payroll boundary", which is false after this stack.
  - Fixed by the Orchestrator at the 15013 merge.
  - It keeps "take no pay-inputs lock" and "no worklist row" until TASK-15012 merges, and the remark is named in TASK-15012's brief.
- **The merge's remark list** (remarks only): `EmployeeHrFactsResolver.cs:9-10`, `init.sql:983` and `:1031-1033`, `BoundaryDetector.cs:180-181`, `PeriodPlanner.cs:634-637`, and Fable's NOTE 1, `PeriodCalculationService.cs:3054-3055`, `:3112-3117` and `:3178-3180`.
  - It spans several domains, so a `sweep` agent applies it from the Orchestrator's exact text, and it is reviewed with the merge.
- **NOTE 2:** the recheck remark's parenthetical naming TASK-15011 and TASK-15012 is dropped when TASK-15012 merges. It is already on the revert-if-cut list.
- **Cycle 2, test-side only:**
  - **R-5a-81, three docstrings:** the leaver fact names L-9; the Docker replay fact claims only "not refused, byte-identical"; the mid-month recheck fact names its observed mutation (M-7 if the lock allows, else L-7, with the reason).
  - **R-5a-82, three edge facts** (Fable NOTE 8): a change on M's first day; an edit dated M's last day plus one arriving before the recording; a custom on a context day.
  - **R-5a-83:** the CI-W1 read-off names the six new Docker facts and the two re-pinned ones.
  - **R-5a-84:** L-3's Docker copy stays out of CI-M2, and L-3 is recorded as proved locally.
- **Carried:**
  - Fable's NOTE 3 (unproven), a month cut by membership totalling the same as the uncut month on the real engine, goes to TASK-15043-T.
  - NOTE 9's screen note in `HrFactsSection.tsx` goes to TASK-15014.
- **TASK-15013-T was resumed with its context** for cycle 2. A two-lens verification cycle follows.

**TASK-15011-T (5a c2) returned:** `f8077069`, `e52c11c6`, the merge `cdc1e393` (of `s150-15011-c2` at `3b73556f`, no conflict) and the tip `3c7e3a68`, on `s150-15011-t`.
- **The report** is saved verbatim as `.claude/plans/s150/reports/TASK-15011-T-c2-report.md`.
- **R-5a-74, the boundary week.** It adds `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom` (Docker, F). Two Docker mutations, L-11 and L-12, share that one red, so they run in separate CI-M runs.
- **R-5a-75, mutation evidence.** All 24 overlay cases now have a named, locally run mutation; L-13 to L-21 are new. None needed reclassifying.
- **R-5a-76:** L-6 and L-7 are relabelled: neither has a unique red, and they run separately.
- **R-5a-77, completeness over every member.** `TheOverlay_CarriesEveryMember_ExceptTheNineLocalOnlyOnes` covers every member except the nine, and the four profile-replaced members are listed and justified. L-21 proves it.
- **R-5a-79:** the two wording fixes.
- **R-5a-72, the ordering facts:**
  - `WorklistRowOrderTests` (Unit, two facts; L-22 and L-23);
  - `SkemaSaveWorklistOrderTests.SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder` (Docker, F; L-24);
  - `CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth` (Docker, N; L-25).
  - **The optional two-transaction deadlock fact was not built.** The held-lock pattern observes advisory locks at a route's first statement, and nothing can pause a route between its two upserts, so any version would depend on timing.
- **Gate at `3c7e3a68`:**
  - build 0 / 146; Unit 2017; DemoSeed 180; Regression `Category!=Docker` 186;
  - GOLDEN-CHECK empty;
  - in `src`, only the two merged files.
- **Still to come:** part 2's merge (`s150-15011-c3`, R-5a-80) and its facts.

**TASK-15013-T (5a c2) returned:** `72204ecd` and the tip `6a79d530`, on `s150-15013-t`. Tests only, three files.
- **The report** is saved verbatim as `.claude/plans/s150/reports/TASK-15013-T-c2-report.md`.
- **R-5a-81, the docstrings:**
  - the leaver day-after fact names L-9;
  - the Docker replay fact claims "not refused, byte-identical" and points to the unit twin and M-39;
  - **M-7 was run.** `MembershipEditedInsideTheMonthAfterTheCalculation_Refused` goes red on both routes, and its docstring names M-7.
- **R-5a-82, three edge facts:**
  - `MembershipChangeOnTheFirstDayOfM_IsNoCutInsideM_ContextKeepsTheOldValue` (L-15);
  - `MembershipEditDatedTheDayAfterTheMonth_Refused_NamesTheLastPiece` (red under M-7);
  - `CustomOnAContextDay_IsFrozenInTheContextRun` (L-16).
- **R-5a-83:** the CI-W1 read-off is six new Docker facts and the two re-pinned ones, by name.
- **R-5a-84:** L-3 is proved locally and stays out of CI-M2. Only M-19 goes to CI-M2 from this task.
- **Gate:**
  - build 0 / 146; Unit 2025; DemoSeed 180; Regression `Category!=Docker` 186;
  - GOLDEN-CHECK empty, and no `src` change.
- **5α, by the Orchestrator inline** (three test files): every file is under `tests/`, both commits carry the trailer, and no golden, `src` or `docker` file changed. PASS.

**The TASK-15013 stack, Step 5a cycle 2 (verification), launched** on `31f83eac..6a79d530`, with Fable and Codex.

**The TASK-15013 stack, Step 5a cycle 2 (verification)** (`31f83eac..6a79d530`).
- **Codex: APPROVED-WITH-WARNINGS**, 0 / 1 / 0 (`.claude/reviews/S150-TASK-15013-5a-codex-c2.raw.md`).
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 1 / 2 (`.claude/reviews/S150-TASK-15013-5a-reviewer-c2.md`).
- **Both found R-5a-81..84 met:**
  - the expectations come from the spec;
  - L-16 and M-7 redden their facts;
  - the CI-W1 read-off list is right;
  - L-3 stays out of CI-M2;
  - only three test files changed;
  - cycle-1 NOTEs 4-8 and 10 are closed or correctly carried.
- **The WARNING both lenses raised: the first-day fact's evidence.**
  - L-15 (removing `.Skip(1)` in `MembershipChangeDates`) does not redden the segment assertion its docstring names. The planner ignores a date on the period's own start.
  - It reddens the piece assertion instead, through an empty context piece (23-22 February), the same artefact behind its seven reds.
  - So the "no cut inside M" half has no observed red.

**The Orchestrator's rulings, for cycle 3 (test-side; TASK-15013-T resumed):**
- **R-5a-86:** rewrite the red condition honestly. State that the "no cut" half is held by the planner's strict lower bound, and add a fact-specific mutation if one exists (Fable's candidate: the timeline's first row read a day early).
- **R-5a-87** (Fable NOTE 1): the day-after fact asserts the last piece's index from `Pieces.Count - 1`, not the literal `1`, and L-5 is run against it for a single-member red.
- **R-5a-88** (Fable NOTE 2): name L-14 in the mid-month recheck docstring.
- **In plain words:** the tests are right. What is being fixed is the record of which deliberate break proves which test, so that later readers can trust it.

**TASK-15011 (5a c2), part 2 returned** (`backend-infrastructure`, a fresh worktree agent): `c11bb41b` on `s150-15011-c3`, from `3b73556f`.
- **Scope:** one file, `HrBackdateWorklistRepository.cs` (+59 / −36).
- **The report** is saved as `.claude/plans/s150/reports/TASK-15011-c3-report.md`.
- **R-5a-80 as built:**
  - **The census** found five clip sites: the open-ended selection's `FirstDayOfNextMonth(today)`, its two `today` feeds, the customs `exportClip`, and one unused `today` argument.
  - **The open-ended selection** (every writer without an end date: the users PUT, transfer, agreement code, carry-forward, profile PUT and close, end-date change with a null side, and the configuration hand-off) now has no upper bound (`DateOnly.MaxValue`). It lists every exported month from the change's month on. The export records themselves bound it.
  - **The customs writer** examines days in `[WeekStart(earliest export), FirstDayOfNextMonth(latest export))`. Both bounds come from one new read, `ReadExportedMonthSpanAsync`, which replaces the earliest-export read one for one, so there is no extra read and F14 is unchanged.
  - **The proof is in the report:**
    - no day at or after the upper bound can select an exported month, because its own month starts after the latest one;
    - no day before the lower bound can either, which is the existing argument;
    - every day between is examined.
  - **Why not the brief's candidate** (the end of the week holding the latest month's last day): it is exact but not tight. A later month reaches back into an earlier month's last week, but an earlier month never reaches forward.
- **Gate:** build 0 / 146; Unit 2014, DemoSeed 180, Regression `Category!=Docker` 186; GOLDEN-CHECK empty.
- **Three existing Docker facts encode the removed premise, and will go red at CI if left alone.** They seed a month exported ahead and assert that it is NOT listed:
  - `HrBackdateWorklistRepositoryTests.cs:186` and `:1255`;
  - `ScheduledProfileChangeEndpointTests.cs:549`.
  - They were not edited, as the rules require.

**The Orchestrator's rulings:**
- **R-5a-89:** TASK-15011-T (resumed) merges `s150-15011-c3`.
  - It re-pins the three facts from R-5a-80, labelled, renamed and reported old → new.
  - It adds the report's fixtures:
    - the customs writer lists January 2027 exported ahead;
    - the repository-level open-ended case;
    - a non-regression pin that nothing beyond the latest exported month is listed.
  - It adds four Docker mutations, with a colour table.
- **R-5a-90, accepted as declared:**
  - the customs writer keeps an unread `today` parameter, because its four call sites are outside the part-2 agent's one file;
  - stale remarks about "the worklist's export clip" remain in `CustomaryDayEndpoints.cs` (`:110`, `:200`, `:297`, `:406-407`) and `EmployeeProfileEndpoints.cs:1791-1796`.
  - **All of these go into the merge sweep:** the dead parameter and reads are removed, and the void's `today`, which feeds the "not yet started" check, is kept. This goes with the 15011 and 15013 remark lists, as exact edits applied by a `sweep` agent and reviewed with the merge.
- **The open product question stands:** whether to refuse sending a month that has not started or ended. Correctness no longer depends on its answer.

**The TASK-15013 stack, Step 5a cycle 3 (verification)** (`6a79d530..a6fe17ef`, test-side only):
- **5α, by the Orchestrator inline:** PASS. Two test files; both commits carry the trailer.
- **Codex: APPROVED**, 0 / 0 / 0 (`.claude/reviews/S150-TASK-15013-5a-codex-c3.raw.md`). R-5a-86..88 are met, and its cycle-2 WARNING is closed.
- **Fable: APPROVED**, 0 / 0 / 3 (`.claude/reviews/S150-TASK-15013-5a-reviewer-c3.md`). It traced L-17 and L-5 by reading and found the docstrings match.
  - **NOTEs 1-2,** two docstring wordings, go to the merge sweep.
  - **NOTE 3:** L-17, not L-15, is the first-day fact's proving mutation, for its timeline assertion. It is red on 3 facts: this one, `WindowEdges_…` and `ResolvedMembership_…`. L-15's earlier line is superseded.
    - The W1 mutation patches are now kept durably in `.claude/plans/s150/mutations-w1/`, not only in the scratchpad.

**R-5a-91: the merge order swapped.** The 15013 stack merged before the 15011 stack.
- **Why:**
  - it cleared review first;
  - the two stacks share no file;
  - whichever merges second runs its GATE on a master that includes the first, so nothing is run twice;
  - the only thing the order affected is the recheck remark. It names the tasks that bring the writers under the pay-inputs lock, so it stays honest either way.
- **In plain words:** the original order only mattered for one comment, and the comment is accurate in both orders.

**The TASK-15013 stack's GATE,** run by the Orchestrator on the trial merge `f30ae589` of master `aba5b1f5` with `s150-15013-t` (`a6fe17ef`), inside the shared build lock:
- build `--no-incremental` 0 errors / 146 warnings;
- Unit 2025 / 2025; DemoSeed 180 / 180; Regression `Category!=Docker` 186 / 186;
- GOLDEN-CHECK against master: empty. No `docker`, `frontend` or `docs` change. `check_docs.py`: all hard checks passed.

**The TASK-15013 stack merged:** `3424d07e` on master.
- Its code tree equals the trial merge's: `git diff f30ae589 -- src tests docker tools frontend` printed nothing.
- The trial merge and its branch are deleted, and the stack's agent worktrees are being removed.
- **Owed before TASK-15012 is dispatched:** the merge sweep of remarks. It covers:
  - Fable's c1 WARNING on `EmployeeHrFactsEndpoints.cs:35-38`;
  - NOTE 1's three `PeriodCalculationService.cs` remarks;
  - R-D14's `EmployeeHrFactsResolver.cs:9-10` and `init.sql:983`, plus `init.sql:1031-1033`;
  - the SharedKernel `BoundaryDetector.cs:180-181` and `PeriodPlanner.cs:634-637`;
  - the c3 docstring NOTEs.

**The TASK-15011 stack, Step 5a cycle 2 (verification)** (`2ceb514e..e47f4089`):
- **5α, by the Orchestrator inline:**
  - outside `tests/`, only `SkemaEndpoints.cs` and `HrBackdateWorklistRepository.cs` changed, as authorized by R-5a-72 and R-5a-80;
  - all seven non-merge commits carry the trailer.
- **Codex: APPROVED-WITH-WARNINGS**, 0 / 1 / 1 (`.claude/reviews/S150-TASK-15011-5a-codex-c2.raw.md`).
  - **F3 is closed:** both writers sort their full settled-year selections identically, and the census shows no other worklist-order cycle.
  - **R-5a-80's bounds and all three selector callers check out.** `DateOnly.MaxValue` excludes no month under either binding.
  - **The re-pins follow the ruling.**
  - **WARNING:** L-30 cannot redden the kind-R fact it is credited with. With November and December exported, the examined days end at 1 January 2027 exclusive, so the custom's 2 January never reaches the selector L-30 mutates.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 2 / 2 (`.claude/reviews/S150-TASK-15011-5a-reviewer-c2.md`).
  - **Both source fixes hold:**
    - F3 is closed for the multi-row case, and the census rows match the code;
    - R-5a-80 is exact and complete: three selector callers, none passes a clock, and the upper bound is right given that a straddling week is paid by the later month;
    - `DateOnly.MaxValue` binds as `infinity`;
    - the re-pins take their values from R-5a-80.
  - **WARNING 1, the same as Codex's:** the kind-R "nothing beyond the latest exported month" fact cannot fail, because its day is never examined. L-30's real reds are two repository facts whose start day begins a week in the previous month.
  - **WARNING 2:** four saved Docker patches (L-6, L-7, L-11, L-12) fail `git apply --check` at `e47f4089`. They were written before part 2 changed those lines.
  - **NOTE (unproven), a pre-existing one-row deadlock:**
    - **The case:** a period reopen (`ApprovalEndpoints.cs:2168`, which takes no lock) inserting a new worklist row while the users PUT holds the `users` row `FOR UPDATE` (`AdminEndpoints.cs:1936`) and then upserts the same row.
    - It is the same class as R-5a-85, but TASK-15051's employee locks do not close it, because the reopen takes none.
  - **NOTE:** report passages quote pre-part-2 code. The L-30 claim at `TASK-15011-c3-report.md:211-213` and the c2 report's `:49-51` and `:164-165` are stale.

**The Orchestrator's rulings (cycle 3, test-side; TASK-15011-T resumed):**
- **R-5a-92, the guard fact made reachable.** Seed November 2026, December 2026 and January 2027, with a custom on Saturday 2 January 2027.
  - **Expected:** exactly EXPORTED_MONTH (2027, 1). Under L-30, December is listed too.
  - The red-conditions remark is corrected, L-30's colour table is corrected, and the false sentence at `HrBackdateWorklistRepositoryTests.cs:1284-1285` is dropped.
- **R-5a-93:** the four stale patches are regenerated against the tip, and every saved Docker patch is checked with `git apply --check`.
- **Erratum, recorded here:**
  - `TASK-15011-c3-report.md:211-213`'s "L-30's unique red is the kind-R fact" is false.
  - `TASK-15011-T-c2-report.md:49-51` and `:164-165` quote code from before part 2.
  - The c3 test report corrects both.
- **R-5a-94, the reopen/users-PUT deadlock:** recorded as found-not-fixed, pre-existing, with R-5a-85. It is a QUAL candidate at close, noted as **not** closed by TASK-15051. It goes into TASK-15051's brief as a related case, so that its implementer can judge whether the same remedy reaches it.

**TASK-15011-T (5a c3) returned:** `86d8d7e6` on `s150-15011-t`. One commit, two test files, no `src` change.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15011-T-c3-report.md`.
- **R-5a-92, the re-seeded guard fact.** It now has November, December and January exported, and is renamed `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`.
  - It expects exactly EXPORTED_MONTH (2027, 1).
  - L-30 reddens it, together with the two repository facts the reviewers traced; none of the three is unique.
  - The false sentence at `HrBackdateWorklistRepositoryTests.cs:1284-1285` is replaced.
- **R-5a-93, the patches.** The four stale patches are regenerated, and all 15 Docker patches pass `git apply --check` at `86d8d7e6`.
  - They are kept in `.claude/plans/s150/mutations-w1/` as `.at-86d8d7e6`.
  - The superseded `.at-e47f4089` and `.at-295f6bb8` copies are deleted (Fable's cycle-3 NOTE).
- **Gate:** build 0 / 146, Unit 2017, DemoSeed 180, Regression `Category!=Docker` 186, GOLDEN-CHECK empty.

**The TASK-15011 stack, Step 5a cycle 3 (verification)** (`e47f4089..86d8d7e6`):
- **Codex: APPROVED**, 0 / 0 / 1 (`.claude/reviews/S150-TASK-15011-5a-codex-c3.raw.md`).
  - The day now reaches the selection, with bounds `[2027-01-01, 2027-01-04)`: January only.
  - L-30 lowers the start to 1 December.
  - All 15 patches apply.
- **Fable: APPROVED**, 0 / 0 / 3 (`.claude/reviews/S150-TASK-15011-5a-reviewer-c3.md`).
  - It traced the fact, the red conditions under L-26, L-27, L-29 and L-30, and the colour table.
  - **Its three NOTEs:**
    - the stale patch copies in the durable folder, now deleted;
    - L-30's full red list, which is taken from its CI-M run;
    - a class-summary clause, given to the merge sweep as item B7.
- **Step 5a is cleared.**

**The TASK-15011 stack's GATE,** run by the Orchestrator on the trial merge `e596e10c` of master (with the TASK-15013 stack) and `s150-15011-t` (`86d8d7e6`), inside the shared build lock:
- build `--no-incremental` 0 errors / 146 warnings;
- Unit 2051 / 2051 (1991 + 34 from TASK-15013-T + 26 from TASK-15011-T);
- DemoSeed 180 / 180; Regression `Category!=Docker` 186 / 186;
- GOLDEN-CHECK empty, and no `docker`, `frontend` or `docs` change.
- **`check_docs.py` failed one hard check:** the over-listing marker was still `shortcut(pending)`, which CI refuses on master (PAT-032).

**The TASK-15011 stack merged:** `81b979eb` on master.
- **Step 5b, in the same merge:**
  - the marker becomes `shortcut(QUAL-BF-013)`;
  - QUAL-BF-013 is registered in `docs/operations/quality-finding-register.md`, under "Shortcuts below the floor". It records the over-listing, upgraded by TASK-15051.
- **`check_docs.py`:** all hard checks passed.
- **Against the trial merge,** the merge's code differs by that one comment line: `git diff e596e10c -- src tests docker tools frontend` shows 1 line changed.
- **Worktrees:** the trial merge's, the lost agent's locked one, the two fix-ups' and the test pass's are being removed.

**The erratum** (recorded here; the agents' reports are kept as they returned):
- `TASK-15011-c3-report.md:211-213` says L-30's unique red is the kind-R fact. That is false: L-30's reds are listed above, and none is unique.
- `TASK-15011-T-c2-report.md:49-51` and `:164-165` quote code from before part 2. `TASK-15011-T-c3-report.md` gives the current text.

**The wave-1 merge sweep dispatched** (`backend-infrastructure`, worktree) on `s150-w1-sweep` from master, with the brief `dispatch/SWEEP-W1-remarks.md` in this session's scratchpad.
- **A1-A7, the TASK-15013 stack's false remarks:** `EmployeeHrFactsEndpoints.cs:35-38`, the resolver, `init.sql:983` and `:1029-1031`, `BoundaryDetector`, `PeriodPlanner`, three `PeriodCalculationService` remarks and two test docstrings.
- **B1-B5 and B7, the TASK-15011 stack's:**
  - `CustomaryDayChanged`, and the two `BackdateWorklistRowCreated` lists;
  - R-5a-90's unused `today` parameter and its dead reads;
  - `EmployeeProfileEndpoints.cs:1791-1796`;
  - the duplicate summary;
  - a class introduction.
- **Its Unit baseline is 2051.** It is reviewed on both lenses before TASK-15012 is dispatched.
- **TASK-15012's brief carries R-D26:**
  - R-D13's premise is corrected;
  - the canonical row order applies;
  - it checks its lock order against R-5a-85 and R-5a-94;
  - it makes the HR-facts header true.

**The W1 merge sweep returned** (`backend-infrastructure`): `a8c5b5e7` on `s150-w1-sweep`, from `81b979eb`.
- **Scope:** 14 files, +61 / −56, all on the brief's list.
- **The report** is saved as `.claude/plans/s150/reports/SWEEP-W1-report.md`. It lists every old and new sentence.
- **In plain words:** wave 1 changed what payroll reads, and several comments still described the system as it was before. They now say what is true. The one code change removes an input the customs writer stopped reading, so behaviour is unchanged.
- **Done:**
  - **A1-A7** (from the TASK-15013 stack):
    - the HR-facts route header now states the current limit: no pay-inputs lock and no worklist row yet;
    - the resolver;
    - `init.sql`'s customs remark and HR-facts rationale;
    - `BoundaryDetector` and `PeriodPlanner`;
    - three payroll override-run remarks;
    - two test docstrings.
  - **B1-B5 and B7** (from the TASK-15011 stack):
    - `CustomaryDayChanged` (void);
    - `BackdateWorklistRowCreated`'s two lists (`CUSTOMARY_DAY_CHANGE`);
    - the profile close's remark;
    - the duplicate summary;
    - a class introduction;
    - R-5a-90: the unread `today` parameter, its four call sites and three dead reads removed. The void keeps its read, which feeds "not yet started".
- **Declared deviations, accepted:**
  - the three `TimeProvider` handler parameters left unused were removed too. They are DI-resolved, so no binding or contract changes;
  - task ids and a no-longer-true "(R-21)" were dropped.
- **Gate (agent's):** build 0 / 146, Unit 2051, DemoSeed 180, Regression `Category!=Docker` 186, GOLDEN-CHECK empty, `check_docs.py` passes.
- **Found, not fixed:**
  1. The Backend's HR-facts reads (`EmployeeHrFactsRepository.GetCoveringAsync`, `GetLiveAsync`, `LockReturningLiveAsync`) do not skip VOIDED rows, while payroll's reader does and `init.sql` says every reader does.
  2. `SKEMA_SAVE` is missing from `BackdateWorklistRowCreated`'s two lists.
  3. A stale test docstring.
  4. QUAL-BF-013's trigger is half met.

**The sweep's Step 5a:**
- **5α, by the Orchestrator inline:** 14 files, all listed; the trailer is present.
- **Codex: APPROVED**, 0 / 0 / 1 (`.claude/reviews/S150-W1-SWEEP-5a-codex-c1.raw.md`). Every claim and the parameter removal check out. Found item 1 is valid and must be fixed before void writes exist.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 2 / 5 (`.claude/reviews/S150-W1-SWEEP-5a-reviewer-c1.md`). Every rewritten comment matches the code, and the code change is behaviour-free.
  - **WARNING 1:** the same stale "nothing reads these facts yet" survives outside the sweep's list:
    - `HrFactsSection.tsx:6-7`, with its on-screen note `profileSettingsCopy.ts:9-10`;
    - `99-demo-seed.sql:7297-7298` and `:7327`;
    - and, false since R-5a-80, `ProfileRecreateRouteTests.cs:1240-1241`.
  - **WARNING 2:** found item 1, confirmed. Once a void exists, `LockReturningLiveAsync` could pick a voided open row, and the next PUT would fail on the live index.
  - **NOTEs:**
    - the HR-facts header's limit clause leaves implicit that a membership change dated into an exported month is never flagged;
    - `SKEMA_SAVE`;
    - the test docstring;
    - QUAL-BF-013;
    - the deviations, which are fine.

**The Orchestrator's rulings:**
- **No cycle 2.** Both WARNINGs concern places outside the sweep's scope, and each is carried:
  - **TASK-15012** (R-D26, extended before dispatch):
    - filter every Backend read of `employee_hr_facts` on ACTIVE, with a census and TASK-15012-T pins;
    - rewrite the HR-facts header, including the exported-month consequence.
  - **TASK-15012-T:** correct the two stale test docstrings, `HrBackdateWorklistRepositoryTests.cs:21` and `ProfileRecreateRouteTests.cs:1240-1241`.
  - **TASK-15014** (UX, edits `HrFactsSection.tsx`):
    - the source remark;
    - the on-screen note "Gemmes nu, men bruges endnu ikke i nogen beregning og påvirker endnu ikke lønberegningen". Its second half is still true: no amount changes in W1. Its first half is arguable, because flex membership now cuts the payroll month and can refuse a recording.
    - TASK-15014 words it accurately, and the wording is reviewed. It is UX copy within an existing decision, not an owner ruling.
  - **TASK-15022:** the seed comments, as R-D14 already assigns.
  - **The Orchestrator, at TASK-15012's merge:** `SKEMA_SAVE`, with `HR_FACTS_CHANGE`, in `BackdateWorklistRowCreated`'s two lists.
- **QUAL-BF-013's register row** gets a dated note that the precedence half of its trigger is met (`CustomaryDayPrecedence.Select`). The operative half, TASK-15051's re-deriving writer, has not landed.

**The sweep merged:** `db79422b` on master.
- **The GATE was run by the Orchestrator on master itself after the merge,** inside the build lock (master differs from the sweep's base only by records):
  - build `--no-incremental` 0 / 146;
  - Unit 2051, DemoSeed 180, Regression `Category!=Docker` 186;
  - `check_docs.py`: all hard checks passed.

**TASK-15012 dispatched** (`backend-infrastructure`, worktree) on `s150-15012`, from master `da7b2399`.
- **What is on master:** all three merged W1 stacks and the sweep.
- **The brief:** `dispatch/TASK-15012.md` in this session's scratchpad (84 KB), assembled with R-D6, R-D7, R-D8, R-D10, R-D12, R-D13, R-D18, R-D21 and **R-D26**.
- **What R-D26 carries:**
  - R-D13's premise is corrected (R-5a-80): no upper bound and no today clip;
  - the canonical row order (R-5a-72);
  - its lock order is checked against R-5a-85 and R-5a-94;
  - every Backend read of `employee_hr_facts` filters ACTIVE (the sweep's found item 1);
  - the HR-facts header is rewritten, including the exported-month consequence;
  - two stale test docstrings go to TASK-15012-T.
- **Its baseline:** Unit 2051, with the expected census red.
- **Its merge checklist** includes a security consult on the void and replace routes (`.claude/reviews/S150-TASK-15012-security-consult.md`).

**TASK-15012 returned** (`backend-infrastructure`, Opus 5.5): `93e09b43` on `s150-15012`, from master `19cf6280`.
- **Scope:** four files, +693 / −157: the ledger row's files exactly.
- **The report** is saved verbatim as `.claude/plans/s150/reports/TASK-15012-report.md`.
- **In plain words:** HR can now record a known future change of flex-scheme membership, and cancel (void) or correct (replace) it before it starts.
  - A save dated before a scheduled change is refused, and the refusal names that change.
  - Every HR-facts save now takes turns with payroll's recording.
  - A membership change dated into a month already paid is put on HR's worklist, from one day before the first changed day: leaving the scheme on 1 June settles flex on 31 May. It is no longer silent.
- **As built:**
  - **The pay-inputs lock** is taken exclusive first on the PUT (`:170`), the void (`:300`) and the replace (`:382`). Then come the `users` row, with the drift guard, then the person's ACTIVE facts rows. No `employee-` lock, since membership is not allocation.
  - **Future dates are accepted** (P-10).
  - **"Never before the open row" stays:** `BEFORE_CURRENT_ROW` for a started row, `BEFORE_SCHEDULED_ROW` naming a scheduled one (`scheduledFactsId`). The `shortcut(QUAL-BF-009)` line is narrowed.
  - **Void and replace** act on the open row only, if not started.
    - **The void** marks the row VOIDED and reopens its predecessor.
    - **The replace** voids it, closes the predecessor on the new date, and inserts the substitute.
    - **The events follow R-D21:** VOIDED names the voided row; REPLACED names the substitute, with the voided row as `PrecedingFactsId`.
  - **The reach:** the pure `HrFactsReachStart` compares resolved membership and returns the first differing day minus one. M-16's target is `:1061`. There is no upper bound and no clock (R-5a-80). Exported months only. The kind is `HR_FACTS_CHANGE`, non-blocking.
  - **Every Backend read of the table filters ACTIVE** (R-D26): `GetCoveringAsync`, `GetLiveAsync`, and `LockTimelineAsync` (renamed).
  - **The GET** gains `liveFactsId`.
- **Gate:**
  - build 0 / 146;
  - Unit 2051, DemoSeed 180;
  - Regression `Category!=Docker` 185 / 186. The one red is the expected census red: "`EmployeeHrFactsEndpoints.cs` Exclusive x3 (table: 0)";
  - GOLDEN-CHECK empty.
- **Predicted Docker reds:** `FutureDate_400_NothingWritten` (inverted by P-10), and `S148HrFactsSpecRuntimeTests`' key set (`liveFactsId`).

**The Orchestrator's rulings on the report:**
- **Declared deviations, accepted:**
  1. **Void and replace act on the open row only.** A chain of scheduled rows is unwound from the latest. It is the `shortcut(pending)` at `EmployeeHrFactsEndpoints.cs:522` (Low), registered as a QUAL-BF row at the merge.
  2. **`LockReturningLiveAsync` becomes `LockTimelineAsync`,** which returns the ACTIVE timeline the reach needs.
  3. **`ReadHighestVersionAsync` reads VOIDED rows on purpose.** That is the token's history, the ABA guard of ADR-019. It decides nothing about what is in force, so R-D26 is not breached.
  4. **The audit JSON carries `status`,** as the customs writer's does.
  5. **The GET gains `liveFactsId`.** This is a contract change: the REGEN, the 15012-T key-set pin, and TASK-15014's controls.
  6. **The void answers 204 with no body.**
  7. **A create continues from the highest version.**
  8. **The regime check's date branch is removed.**
- **R-5a-94 now includes this writer.** The class: a writer holding the person's `users` row `FOR UPDATE` (the drift guard), against a new worklist row's foreign-key `FOR KEY SHARE`. It now has three members: the on-behalf Skema save (R-5a-85), the users PUT and the HR-facts writer.
  - The candidate cure is the drift guard taking `FOR NO KEY UPDATE`. That is Security's design (SEC-062), so the question goes to TASK-15012's security consult, launched now.
  - Not fixed in TASK-15012.
- **Found, not fixed, routed:**
  - `HR_FACTS_CHANGE` and `SKEMA_SAVE` in `BackdateWorklistRowCreated`'s two lists, and the recheck remark's parenthetical: the Orchestrator, at the 15012 merge.
  - **The frontend items, to TASK-15014's brief:**
    - `WorklistList.tsx`'s labels;
    - `HrFactsSection.tsx`'s client-side future-date block, its texts for `BEFORE_SCHEDULED_ROW` and `NOT_AFTER_PREVIOUS_ROW`, and its void and replace controls;
    - the 409 branch that reads every non-version 409 as organisation drift;
    - the 204 void;
    - `liveFactsId`.
  - **The test items, to TASK-15012-T (R-D27):** the inverted fact, the key set, and the class docstring.
  - **The regime is validated before the lock** (pre-existing, Low). The resolver reads a disallowed value as "not recorded". A QUAL candidate at close.
  - **The audit-projection catalog note** (new emitting routes, the new trigger kind): the Orchestrator, at the merge.

**TASK-15012-T dispatched** (`test-qa`, worktree) on `s150-15012-t` from `93e09b43`. The brief is `dispatch/TASK-15012-T.md` (60 KB), with R-D10, R-D12, R-D13, R-D18, R-D21, R-D26 and **R-D27** (TASK-15012 as built).
- **Its baseline:** Unit 2051; Regression 185 / 186 (the census red).
- **After it:** the Orchestrator's REGEN on its branch (`dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`). It covers both W1 contract changes: customs' `status` and HR facts' `liveFactsId`.

**TASK-15012's security consult launched** (`security`, read-only, on `93e09b43`):
- the three writes' admission and scope;
- binding a `factsId` to the path's employee;
- the self-write 403;
- drift (SEC-062);
- disclosure through `scheduledFactsId`;
- the token;
- **and the deadlock class's candidate cure.**

**TASK-15012's security consult: APPROVED-WITH-WARNINGS** (`security`, read-only, on `93e09b43`; saved as `.claude/reviews/S150-TASK-15012-security-consult.md`).
- **Verified by reading the code:**
  - **Admission:** the three writes are admitted identically (`AdmitAsync`: LocalHR floor scope, then the self guard, before any read or transaction; `HROrAbove` on each).
  - **No scope bypass:** no FAIL-001-class path.
  - **A row is reachable only through the person in the path.** A foreign `factsId` is a 404, and the writes use ids from the locked timeline, never the path value.
  - **The self 403 holds** at every role.
  - **Drift (SEC-062) is correct** on void and replace, and the lock order has no inversion against any `users`-locking writer.
  - **`BEFORE_SCHEDULED_ROW` leaks nothing new,** because the GET already returns both values to the same audience.
  - **No stale client can overwrite a newer row:** the token and the ABA guard hold.
- **Required before the merge:** negative access-control tests (out of scope, self at every role, a foreign `factsId`, a VOIDED id, a mixed role). Sent to TASK-15012-T mid-task.
- **NOTE, auditability:** a void that reopens the predecessor emits no event and no audit row naming it. The VOIDED event's `PrecedingFactsId` is null (the R-5a-65 convention). The predecessor can be derived, as the row ending where the voided one starts, but the event is not self-describing. It is weighed with the 15012 stack's Step 5a findings.
- **WARNING: the one-row deadlock class** (R-5a-85, R-5a-94, now with the HR-facts writer).
  - **The cure it recommends:** the drift guard's two `UserRepository` overloads (`GetByIdWithVersionAsync` `:113` and `GetByIdWithVersionIncludingTerminatedAsync` `:434`) take `FOR NO KEY UPDATE` instead of `FOR UPDATE`.
  - **Why it holds:** that mode still blocks the organisation-changing UPDATE, other row-lockers and DELETE. It stops blocking only the foreign-key `FOR KEY SHARE` of child inserts, which is what closes the cycle.
  - **The precedent:** `CustomaryDayRepository` already locks `organizations` this way.
  - **Its cost:** about 20 transactions use these overloads. No one has checked that none relies on the old mode to hold off child-row inserts. The consult marks this "unproven".
  - **So the cure is not two lines alone.** It also needs:
    - a census of those transactions;
    - Docker race facts showing that a child insert no longer waits, an organisation UPDATE still waits, and the writers still serialise;
    - a remark rewrite in SEC-062's design file.
- **The Orchestrator's ruling:** not built inside TASK-15012. It is outside the ledger row's files and Security's design.
  - **The scheduling is put to the owner** (open, not blocking): add it as a W1 task beside TASK-15014, so that CI-W1 proves it, or register it and schedule it later.
  - **Until then the class is recorded:** a rare 500 on one of two valid requests, nothing corrupted. It is a SEC or QUAL row candidate at close, if not scheduled.

**TASK-15012-T returned** (`test-qa`, Opus 5.5): `332f2a16` and `ca0604f5` on `s150-15012-t`, from `93e09b43`. Tests only.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15012-T-report.md` (compact) and `TASK-15012-T-report.full.md` (the file copy, with the per-fact derivations and the colour table).
- **What it covers:**
  - **Unit:** `HrFactsReachStartTests`, 13 facts pinning the reach function.
  - **Docker, CI-pending:**
    - `HrFactsReachTests`, 8 facts: one per write kind, each month derived by hand (off from 1 June lists May; void or replace of a 1 July change lists June). It also pins R-D26's two facts (a month exported ahead is listed; a change wholly in the future lists July) and the no-change case.
    - `HrFactsForwardDatingTests` and `HrFactsVoidReplaceTests`, 34 cases. They include the security consult's five required negative access-control facts.
    - Three lock-wait facts.
  - **The census row:** 21 exclusive, 3 shared.
- **Re-pinned:**
  - `FutureDate_400_NothingWritten` becomes `FutureDate_Accepted_StoredAsAScheduledRow` (P-10).
  - The spec-runtime key set gains `liveFactsId`.
  - The docstrings are corrected.
- **Mutations:**
  - M-16 makes 8 of the 13 Unit facts red, observed. The other 5 are no-change cases that never reach the line.
  - By reasoning, all five Docker kind facts go red too, not only the two on the frozen list.
  - L-1 to L-3 were observed.
  - The patches are kept in `.claude/plans/s150/mutations-w1/`.
- **Gate:** build 0 / 146; Unit 2064 (2051 + 13); DemoSeed 180; Regression `Category!=Docker` 186 / 186, so the census is green; GOLDEN-CHECK empty; no `src` change.

**The TASK-15012 stack, Step 5a cycle 1** (`19cf6280..ca0604f5`):
- **5α: PASS** on all nine items:
  - authorizations respected;
  - no string-built SQL and no secrets;
  - trailers present;
  - goldens unchanged;
  - the census at 21 and 3;
  - void and replace carry `HROrAbove` and `AdmitAsync` first;
  - both shortcut markers are reported;
  - negative facts for every consult category.
- **Codex: APPROVED-WITH-WARNINGS**, 0 / 1 / 3 (`.claude/reviews/S150-TASK-15012-5a-codex-c1.raw.md`).
  - **What it confirmed:** the reach holds for all five write kinds, from resolved membership, end-only boundaries, multiple changed rows, VOIDED filtering and the `MinValue` clamp. Both timelines and every worklist write share the locked transaction, and exported months are unbounded and ordered.
  - **WARNING:** the known deadlock class, now including this writer. The cure is with the owner.
  - **NOTE:** the reopened predecessor can be reconstructed from history, so no contract change is required.
  - **NOTE (unproven):** two boundary pins are missing: a difference at `DateOnly.MinValue`, and an old-only VOIDED row.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 3 / 6 (`.claude/reviews/S150-TASK-15012-5a-reviewer-c1.md`).
  - **What it confirmed:**
    - **The reach is right for every write kind.** Both timelines resolve to "on" before the first boundary. "One day before" matches O-2. The hand-off is open-ended, the old timeline is locked at the head and the new one is re-read on the same transaction.
    - **Writes:** the indexes are admitted, and the token is monotone.
    - **Seeds:** neither seed can produce a gap-separated predecessor.
    - **Locks:** no new deadlock member beyond R-5a-94.
    - **Tests:** the mutations bite, and the consult's negative facts are present.
    - **Header:** R-D26's header is true.
  - **WARNING 1:** a cancel or replace changes the predecessor row, but no audit row or event names it. VOIDED's `PrecedingFactsId` is null under R-5a-65, a convention set before the reopen existed. An audit query by the predecessor's id shows no change.
  - **WARNING 2:** 9999-12-31 is now accepted. Npgsql stores it as `infinity` while the event and audit hold "9999-12-31". The customs routes refuse it.
  - **WARNING 3:** `FirstDifferingDayWins_NotTheLastBoundary` would pass if the loop took the latest boundary.
    - **The real case:** a replace of off-from-1-July by on-from-15-July differs on both days. The right answer is 30 June; the wrong one is 14 July, which misses June.
  - **NOTEs:**
    - the `GetLiveAsync` skip fact holds by insertion order;
    - a replace with no date starts today, so the substitute cannot itself be voided;
    - R-5a-94 is no worse here;
    - a loose remark at `HrBackdateWorklistRepository.cs:233-234`;
    - a wrong patch path in the report: they are in `mutations-w1/`;
    - pre-existing: a route create dated 0001-01-01 stores `-infinity` while the seeds store the finite date. A QUAL candidate.

**The Orchestrator's rulings (cycle 2):**
- **R-5a-95, auditability.** The VOIDED event's `PrecedingFactsId` names the reopened predecessor, or is null when none was reopened. This amends R-5a-65 for VOIDED.
  - REPLACED keeps `FactsId` as the substitute and `PrecedingFactsId` as the voided row. Its remarks state that the predecessor now ends on the substitute's start.
  - The SharedKernel event remark is cross-domain authorized for this.
  - The audit-projection catalog note is the Orchestrator's, at the merge.
  - **In plain words:** each event should say what happened, so that no one has to know an unwritten rule to read the history.
- **R-5a-96:** refuse `DateOnly.MaxValue` on the PUT and the replace with `DATE_OUT_OF_RANGE`, as the customs routes do.
- **R-5a-97:**
  - **The source half:** the loose remark is made exact.
  - **The tests:**
    - a two-boundary reach case expecting 30 June;
    - Codex's two pins: a difference at `DateOnly.MinValue`, and an old-only VOIDED row;
    - the `GetLiveAsync` fact strengthened, with the VOIDED row inserted first;
    - the 9999-12-31 refusal pinned on both routes;
    - VOIDED's `PrecedingFactsId` flipped to the predecessor.
- **TASK-15014** always sends the replace date. Carried by R-D28's spirit, and told to it if needed.
- **The 0001-01-01 `-infinity` parity** is a pre-existing QUAL candidate at close.
- **The order:** TASK-15012 (5a c2) runs first, resumed with its context, on `s150-15012-c2` from the REGEN `18eec06b`. It re-runs the REGEN to check for a contract change. TASK-15012-T then adds the test half on top. TASK-15014 merges the new stack tip.

**The REGEN:** `18eec06b`, on the new branch `s150-15012-regen` from `ca0604f5`.
- **How it was run:** in its own worktree, with `dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`, inside the build lock.
- **What changed:** `docs/api/openapi.json` gained 131 lines and lost none:
  - the customs void route and the customs response's `status` (TASK-15011);
  - the HR-facts void and replace routes and `liveFactsId` (TASK-15012).
- **Why its own branch:** it was run on a separate branch so that the reviewers' worktree stayed untouched.
- **If Step 5a changes a contract,** the REGEN is re-run and TASK-15014 merges it.

**TASK-15014 dispatched** (`ux`, worktree) on `s150-15014`, from the REGEN commit `18eec06b`.
- **The brief:** `dispatch/TASK-15014.md` (46 KB), with R-D9, R-D10 and **R-D28**.
- **What R-D28 covers:**
  - both writers' routes, refusals and messages as built;
  - the 204 void;
  - the 409 branch that must stop reading every 409 as organisation drift;
  - `liveFactsId`;
  - the customs void's "not yet started" rule, which points the administrator to withdraw;
  - voided customs shown as history;
  - the reinstate `PaidMode` message;
  - a new HR-facts on-screen note, defined in `HrFactsSection.tsx`.
- **Why a new note.** The shared `D6_NOTE` ("bruges endnu ikke i nogen beregning") stays true for the flex settings and the customs, which are frozen but used in no calculation. It is no longer true for flex membership, which cuts the payroll month.
- **`node_modules`** is linked by a PowerShell junction to the main checkout's copy, with no `npm install`.

**TASK-15012 (5a c2) returned** (resumed with its context): `bca0b670` on `s150-15012-c2`, from the REGEN `18eec06b`.
- **Scope:** four files, +79 / −47: the three ledger files and R-5a-95's one SharedKernel remark.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15012-c2-report.md`.
- **R-5a-95.**
  - The VOIDED event's `PrecedingFactsId` is the reopened predecessor, or null.
  - The VOIDED audit row's `new_data` gains `reopenedFactsId`. This is the agent's judgement, as the ruling allowed: the per-table audit row would otherwise leave the reopen to inference.
  - `EmployeeHrFactsChanged.cs`'s remark states the amended convention. G1 did not move.
- **R-5a-96.** 9999-12-31 is refused on the PUT and the replace with `DATE_OUT_OF_RANGE`, in the customs routes' shape, before the transaction. The date and the regime errors come back in one 400, as before TASK-15012, which withdraws its cycle-1 deviation 8.
- **R-5a-97 (source):** the reach remark is exact.
- **The replace's today default** is now stated in the replace route's header. The editor always sends the date: TASK-15014 was told mid-task.
- **Gate:** build 0 / 146; Unit 2064 (G1 included), DemoSeed 180, Regression `Category!=Docker` 186; GOLDEN-CHECK empty.
- **The OpenAPI regenerated byte-identically,** with an equal git object hash, so there is no new REGEN commit. `DATE_OUT_OF_RANGE` is an error body, and the spec declares only the 200s.
- **The expected CI red:** `Void_ScheduledRow_KeepsItVoided_AndReopensThePredecessor_Audited`, the VOIDED event pin. It is flipped by TASK-15012-T.
- **Found, not fixed:** `DateOnly.MinValue` (0001-01-01) is stored as `-infinity` on a PUT create, or on a replace without a predecessor. The seeds store the finite date, so `asOf=0001-01-01` reads "not recorded".
  - **Ruled:** pre-existing, with the same mechanism as Fable's NOTE. Reachable only by a date nobody enters through the screens. A QUAL candidate at close, with the two options recorded: refuse `MinValue`, or bind as text cast to date.

**TASK-15012-T (5a c2) dispatched** (resumed with its context) on `s150-15012-t2`, from `bca0b670`. It covers:
- R-5a-95's pins: VOIDED names the reopened row, and the audit carries `reopenedFactsId`;
- R-5a-96's 9999-12-31 refusal on both routes;
- R-5a-97's two-boundary reach case, expecting 30 June, proved by a reversed-loop mutation;
- Codex's `MinValue` and old-only-VOIDED pins;
- the `GetLiveAsync` fact made to bite;
- the report path.

**TASK-15012-T (5a c2) returned** (resumed with its context): `1224610f` on `s150-15012-t2`, from `bca0b670`. Tests only.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15012-T-c2-report.md`.
- **R-5a-95:** the void pins are flipped. VOIDED names the reopened row in the event and in the audit's `reopenedFactsId`; the only-row void pins null and the key's absence.
- **R-5a-96:** `LastDateOfTheDateType_Refused_DateOutOfRange_NothingWritten` (PUT and replace), and both field errors in one 400 with an unknown regime.
- **R-5a-97:**
  - `TheEarliestOfTwoDifferingBoundariesWins` expects 30 June, not 14 July. Under `15012-T/L-4` (the boundaries walked latest first) it is the only red of 16.
  - Codex's pins: a difference at `MinValue`, and a voided row that disappears. The second's premise is read from the caller: the function only ever receives ACTIVE rows.
  - The `GetLiveAsync` fact inserts the VOIDED row first.
- **Gate:** Unit 2067 (2064 + 3), DemoSeed 180, Regression `Category!=Docker` 186; GOLDEN-CHECK empty.
  - **Build:** 0 errors. One warning, CS8620 in a new fact, was fixed afterwards. The final count of 146 is **inferred, not measured**; the Orchestrator's GATE measures it.
- **L-4's patch** is kept in `mutations-w1/`.

**The TASK-15012 stack, Step 5a cycle 2 (verification), launched** on `18eec06b..1224610f`, with Codex and Fable.
- **5α, by the Orchestrator inline:**
  - `src` changed only in the three ledger files and R-5a-95's one SharedKernel remark; the tests in two folders;
  - both commits carry the trailer.

**The TASK-15012 stack, Step 5a cycle 2 (verification)** (`18eec06b..1224610f`):
- **Codex: APPROVED-WITH-WARNINGS**, 0 / 1 / 2 (`.claude/reviews/S150-TASK-15012-5a-codex-c2.raw.md`).
  - R-5a-95..97 are met. VOIDED names exactly the predecessor `ReopenAsync` reopens, or null. The audit JSON change is additive. `MaxValue` is refused before both transactions. The earliest-wins fact distinguishes 30 June from 14 July. Codex's two NOTEs are closed.
  - **Its WARNING** is the carried deadlock class, with the owner.
- **Fable: APPROVED**, 0 / 0 / 6 (`.claude/reviews/S150-TASK-15012-5a-reviewer-c2.md`).
  - Its three cycle-1 WARNINGs are closed: the reopen can be reconstructed from the event alone and from the audit row alone; the refusal covers every date-bearing write; earliest-wins bites.
  - The convention is coherent across SUPERSEDED, REPLACED and VOIDED. `reopenedFactsId` is safe, because nothing in `src` reads the audit JSON.
  - **NOTEs:**
    - a stale test sentence, `EmployeeHrFactsTests.cs:633-634`, to fix at the next touch;
    - the `GetLiveAsync` fact's bite rests on heap order;
    - the catalog note, which is the Orchestrator's at the merge;
    - the warning count, now measured by the GATE.
- **The backend half of the stack's Step 5a is cleared.**

**TASK-15014 returned** (`ux`, Opus 5.5): `3354da59` on `s150-15014`, from the REGEN `18eec06b`.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15014-report.md`, and the full file copy, with the Danish copy and mutations, as `TASK-15014-report.full.md`.
- **What it built:**
  - **HR facts:** future dates; the scheduled row shown, with "Erstat" and "Annullér planlagt ændring"; the scheduled-row refusal in Danish; only the exact drift message read as drift; the replace always sends its date; its own on-screen note.
  - **Customs:** void offered only when `valid_from` is after today; voided rows shown as history; "Efter anmodning" gone; the reinstate `NOT_SUPPORTED` shown on the dialog.
  - **The worklist:** two labels.
  - **`api-types.ts`:** regenerated, +120 lines.
- **Gate:** `tsc`, lint, `typecheck:e2e` and build all exit 0. Vitest 1451 / 1451 in 123 files (1437 + 14). Four mutations, `15014/L-1` to `L-4`, each red. Nothing in `src`, `tests` or `docs`.
- **Declared deviation, ratified:** three lines in `frontend/src/lib/__tests__/api-typed-overloads.test.ts`, outside the authorized list. The test pins the typed POST union exactly, so the regenerated types broke `tsc` without them.
- **Noted:** `npm run lint` lints a fixed file list that includes none of these files, so its exit 0 is not evidence here.

**TASK-15014, Step 5a cycle 1** (`18eec06b..3354da59`). The plan's checklist names Fable only. Codex was run too, because dual-lens is the project's standing rule at every Step 5a.
- **Codex: BLOCKED**, 1 / 2 / 2 (`.claude/reviews/S150-TASK-15014-5a-codex-c1.raw.md`).
  - **The BLOCKER:** "Erstat" pre-fills today's values, not the scheduled change's.
    - The case: today on flex, scheduled off flex. A date-only replace sends `onFlexScheme: true` and silently drops the off-flex change.
  - **WARNINGs:**
    - replace mode survives a refusal reload;
    - a customs 409 "Customary day is voided" never refreshes.
  - **NOTE:** the version header after a void is unpinned.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 5 / 9 (`.claude/reviews/S150-TASK-15014-5a-reviewer-c1.md`).
  - **WARNINGs:**
    - the same replace defect, and the planned change is never shown;
    - the customs "Annullér" is a one-click permanent void under the word the product uses for "close without doing anything";
    - replace mode can get stuck;
    - the HR-facts note is not correct Danish and drops the still-true "the overtime scheme is used in no calculation";
    - the source remark is still false.
  - **NOTEs:** boundary pins, a docstring, the header after a void, a date field red on load, focus after a void, copy points, the voided-row presentation, button styles.

**The Orchestrator's rulings (TASK-15014 cycle 2; the agent resumed):**
- **R-5a-98:** replace loads the scheduled row's values, from the GET at its start date. The panel shows the planned values. A fact proves that a date-only replace sends them.
- **R-5a-99:** `reload()` clears replace mode; a customs "voided" 409 refreshes the list.
- **R-5a-100:** the customs void gets a label that cannot be read as "cancel", and the two-step confirm "Afslut" has. Cancelling actions are styled secondary.
- **R-5a-101:** Fable's proposed note is adopted (recorded under "Told, not asked"; the owner may change it):
  "Gemmes nu. Ordningen for over- og merarbejde bruges endnu ikke i nogen beregning. Om medarbejderen er omfattet af flexordningen, gemmes i hver måneds lønopgørelse, og et skift midt i en måned deler måneden i to perioder. Ingen beløb ændres endnu."
- **R-5a-102:** the source remark is made true.
- **Also, from the NOTEs:**
  - boundary pins (a start equal to today shows no control), each proved by `>` → `>=`;
  - both header cases after a void, and the 204 body never parsed;
  - the docstring;
  - the date field not red on load;
  - focus after a void;
  - the copy points;
  - the `HR_FACTS_CHANGE` label "Ændring af flexordning";
  - voided customs rows that look like history.

**The stack's GATE, the .NET half, run early on a trial merge.**
- **The trial merge:** `ef1a5820` on `gate/s150-15012`. It is master `86122254`, then `s150-15012-t2` (`1224610f`), then `s150-15014` (`3354da59`), merged in that order.
- **Results:** build `--no-incremental` 0 / 146, measured (the test pass had only inferred 146). Unit 2067, DemoSeed 180, Regression `Category!=Docker` 186.
- **Still to run:** the frontend half, on the final TASK-15014 tip.

**TASK-15014 (5a c2) returned** (resumed): `f379bab2` on `s150-15014`. Six frontend files.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15014-c2-report.md`, with the full file copy as `-c2-report.full.md`.
- **What it fixed:**
  - **R-5a-98:** "Erstat" loads the planned row's values from the GET at its start, and the panel shows them.
  - **R-5a-99:** a reload ends replace mode, and a customs "voided" 409 refreshes the list.
  - **R-5a-100:** the customs void is "Gør ugyldig", with a two-step confirm; the cancelling actions are secondary style.
  - **R-5a-101:** the note text. **R-5a-102:** the source remark.
  - **From the NOTEs:** boundary pins, both headers after a void, focus, copy, voided rows muted with a "Gjort ugyldig" badge, and the `HR_FACTS_CHANGE` label "Ændring af flexordning".
- **Its choice:** the date field is not defaulted to the planned start, because a save would then update the scheduled row in place with today's values. The refusal shows only after an edit.
- **Gate:** vitest 1459 / 1459 (+8). `tsc`, `typecheck:e2e` and build exit 0. Six mutations, L-5 to L-10, each red. Nothing in `src`, `tests` or `docs`.

**TASK-15014, Step 5a cycle 2 (verification)** (`3354da59..f379bab2`):
- **Codex: BLOCKED**, 1 / 0 / 3 (`.claude/reviews/S150-TASK-15014-5a-codex-c2.raw.md`). Its cycle-1 findings are closed.
  - **The new BLOCKER:** in replace mode, moving the date into a period under a different agreement silently substitutes the predecessor's allowed regime (`HrFactsSection.tsx:240`).
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 1 / 8 (`.claude/reviews/S150-TASK-15014-5a-reviewer-c2.md`). All five of its cycle-1 WARNINGs, and Codex's, are closed. The `If-Match` source is right, and the confirm cannot be bypassed.
  - **The new WARNING:** an ordinary save dated on or after the planned change starts from today's values. So changing one thing can silently undo a planned flex change.
  - **NOTEs:** a silent failed read; a no-op replace that reports success; the two reads unchecked against each other; the confirm-step focus; a stale void question; copy; the badge column; the facts hold.

**The Orchestrator's ruling (cycle 3; the agent resumed):**
- **R-5a-103, one rule for what the form shows when the date moves:**
  - untouched values follow the chosen date, including the scheduled row's values within its period;
  - replace mode keeps the replacement's values;
  - edited values stay put;
  - **never a silent substitution.** A regime the chosen date's agreement does not allow is cleared, and HR must choose.
  - **Facts for each case**, including Codex's agreement change and Fable's ordinary save, each proved by a mutation.
- **All eight of Fable's NOTEs** are in the same cycle.
- **In plain words:** whatever the form sends must be either what HR typed or what was really in force on the date HR picked, never a leftover from another date.

**The stack's GATE, frontend half, on the trial merge** (`8d1647c9`, with TASK-15014 at `f379bab2`): `tsc` 0, lint 0, `typecheck:e2e` 0, build 0; vitest 123 files, 1459 / 1459. It is re-run on the final tip.

**TASK-15014 (5a c3) returned** (resumed): `b19db03a` on `s150-15014`, four frontend files.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15014-c3-report.md`.
- **R-5a-103 as built:** one named function, `formValuesForDate`, decides the form's values on every date change.
  - Untouched values follow the date, including within the scheduled period.
  - Replace keeps the replacement's values.
  - Edits stay put.
  - A disallowed regime is cleared, and HR must choose.
- **Fable's eight NOTEs:**
  - a failed planned read is shown, with retry, and both actions are disabled;
  - an untouched replace is disabled;
  - the two reads are cross-checked by id and version, with one re-read;
  - the confirm-step focus;
  - the stale void question is cleared;
  - the copy;
  - the badge column is kept.
- **Gate:** vitest 1469 / 1469 (+10); `tsc`, `typecheck:e2e` and build exit 0. Eight mutations, L-11 to L-17 plus L-14b, each red.
- **The stack's frontend GATE was re-run on the refreshed trial merge** (`d715b7f4`): `tsc`, lint, `typecheck:e2e` and build 0; vitest 1469 / 1469.

**TASK-15014, Step 5a cycle 3 (verification)** (`f379bab2..b19db03a`). Both cycle-2 cases are closed, and both lenses confirm it.
- **Codex: BLOCKED**, 1 / 1 / 2 (`.claude/reviews/S150-TASK-15014-5a-codex-c3.raw.md`).
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 1 / 5 (`.claude/reviews/S150-TASK-15014-5a-reviewer-c3.md`).
- **Both found the same gap.**
  - After a regime is cleared for HR to choose, a **second** date change drops the requirement, because the empty regime then counts as "allowed".
  - With nothing recorded today, Save reopens, and the replacement sends `overtimeRegime: null` without HR choosing it.
- **Codex's WARNING:** a retry whose today read fails disables "Prøv igen" for good.
- **Fable's NOTEs:**
  - announce value changes;
  - give "Annuller" in the void question the question's `aria-describedby`;
  - "Afslut" focuses the date field;
  - focus after a retry, and the hint tied to Save;
  - copy;
  - test soft spots: a no-op "edit" in (s9) and (s9b), and the titles of (s13) and (s13b).

**The Orchestrator's ruling (cycle 4 of 5; the agent resumed):**
- **R-5a-104:**
  - **The must-choose requirement** survives every date change until HR explicitly picks a value, or the form is reset.
  - **The retry** stays usable after a failed retry.
  - **Facts** for the second date change, in replace and normal modes, and for the explicit pick, each with a mutation.
  - **Fable's NOTEs** in the same cycle.
- **The cap:** 5 cycles. A cycle-5 verification that surfaced a new BLOCKER would halt for the owner.

**TASK-15014 (5a c4) returned** (resumed): `251ae278` on `s150-15014`, four frontend files.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15014-c4-report.md`.
- **R-5a-104 as built:**
  - **`formValuesForDate` carries the must-choose flag.** It survives every date change in both modes, until an explicit pick or a reset.
  - **"Mangler" is not offered** while a choice is required.
  - **The retry is no longer disabled by `loadState`.**
  - **Fable's NOTEs:**
    - value changes are announced in the status region;
    - the void "Annuller" has `aria-describedby`;
    - "Afslut" focuses the date field;
    - focus moves after a retry;
    - the hint is tied to Save;
    - the must-choose text ends "Vælg en anden ordning";
    - (s9) and (s9b) use a real edit, and (s13), (s13b) and (s13c) are named for what they assert.
  - **The agent's choice:** it carried the requirement in normal mode too. Fable judged that sound.
- **Gate:** vitest 1473 / 1473 (+4); `tsc`, `typecheck:e2e` and build exit 0. Mutations L-18 to L-23, each red.
- **The stack's frontend GATE was re-run** on the refreshed trial merge (`c6de35ce`): every check 0; vitest 1473 / 1473.

**TASK-15014, Step 5a cycle 4 (verification)** (`b19db03a..251ae278`):
- **Codex: APPROVED**, 0 / 0 / 4 (`.claude/reviews/S150-TASK-15014-5a-codex-c4.raw.md`). Its BLOCKER and WARNING are closed. It traced every path and found no unintended regime or flex submission.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 1 / 5 (`.claude/reviews/S150-TASK-15014-5a-reviewer-c4.md`). Its cycle-3 WARNING and NOTEs are closed, and the no-silent-value walk holds on every path.
  - **The new WARNING, introduced by the announcements:** the red must-choose line in the status region is not cleared when HR picks a valid regime, so it sits beside an enabled Save.
  - **NOTEs:**
    - the text is shown twice, and also where nothing can be chosen;
    - two known limits of carrying the requirement in normal mode, both accepted;
    - a failed today read outside the planned panel has no retry (pre-existing);
    - a short window when leaving replace mode (unproven, pre-existing);
    - L-18's quoted message for (s8) looks inexact.

**The Orchestrator's ruling (cycle 5, the last under the cap):**
- **R-5a-105:**
  - clear the must-choose status line on a valid pick, asserted and mutated;
  - show the text once, and use the no-agreement case's own text where nothing can be chosen;
  - add a retry for a failed today read outside the planned panel;
  - correct L-18's quote.
- **NOTE 2 and NOTE 4 are recorded and accepted.**
- **The cap:** if cycle 5's verification surfaces a new BLOCKER, the Orchestrator halts and asks the owner.

**TASK-15014 (5a c5) returned** (resumed): `2e397adc` on `s150-15014`. It changes `HrFactsSection.tsx` and its test file.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15014-c5-report.md`.
- **R-5a-105:**
  - a date change's status line is the short "Vælg en ordning for den valgte dato.", and a pick clears it;
  - the full sentence shows once, as the helper;
  - the no-agreement and no-regimes cases use their own text;
  - "Prøv igen" appears for a failed today or date read outside the planned panel;
  - L-18's quote is corrected after a re-run.
- **Gate:** vitest 1475 / 1475 (+2); `tsc`, `typecheck:e2e` and build exit 0. Mutations L-24 to L-26, each red.

**TASK-15014, Step 5a cycle 5, the last under the cap** (`251ae278..2e397adc`):
- **Codex: APPROVED-WITH-WARNINGS**, 0 / 1 / 2 (`.claude/reviews/S150-TASK-15014-5a-codex-c5.raw.md`).
  - **WARNING:** the new retry stays enabled while its own read runs.
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 2 / 5 (`.claude/reviews/S150-TASK-15014-5a-reviewer-c5.md`). Its cycle-4 WARNING and NOTEs 1, 3 and 5 are closed, and no path lets the form send a value HR did not choose.
  - **WARNING 1:** "Prøv igen" after a failed *date* read reloads to today and silently discards HR's entries.
  - **WARNING 2:** the red must-choose line survives "Fortryd erstatning".
  - **NOTEs:** focus after the retry; no fact for the no-regimes text; the retry shown for a 403; the button inside the live region; a second entrance to the NOTE-4 window (unproven).
- **No new BLOCKER at cycle 5, so the halt rule does not fire.**

**The Orchestrator's ruling, R-5a-106:**
- **TASK-15014 merges with its three usability WARNINGs open.** They are fixed in a separately reviewed follow-up, **TASK-15015** (`ux`), before wave 1 is closed.
- **Why a new task and not a sixth cycle:**
  - the cap fixes five cycles for one task;
  - the remaining findings concern only the retry and the status messages, and none lets a wrong value be saved;
  - one of them, losing HR's entries on retry, should not ship unfixed;
  - a separate task with its own review fixes them without stretching the cap.
- **In plain words:** the screens are correct. What is left is how they recover from a failed read, which gets its own small, reviewed fix.

**The stack's GATE,** on the final trial merge `524400bf` (master `86122254`, `s150-15012-t2` at `1224610f`, `s150-15014` at `2e397adc`):
- **.NET:** build `--no-incremental` 0 errors / 146 warnings, measured. Unit 2067, DemoSeed 180, Regression `Category!=Docker` 186. Run at TASK-15014's first tip; nothing in `src` or `tests/` changed after.
- **Frontend:** `tsc`, lint, `typecheck:e2e` and build each exit 0. Vitest 123 files, 1475 / 1475.
- **The `node_modules` junction** in the trial worktree is unlinked at prune time.

**The stack merged: `e94ebd9a` on master.**
- **One octopus merge** of `s150-15012-t2` (TASK-15012, the REGEN, TASK-15012-T) and `s150-15014`. Master's `tsc` is never red between two merges.
- **Its code** equals the trial merge's, plus the merge items' comments.
- **The merge items:**
  - `SKEMA_SAVE` and `HR_FACTS_CHANGE` added to `BackdateWorklistRowCreated`'s two remark lists;
  - the recheck remark's task parenthetical dropped, now that both writers take the lock;
  - `shortcut(pending)` → `shortcut(QUAL-BF-014)`, and the row registered (only the open row can be voided or replaced);
  - the stale test sentence at `EmployeeHrFactsTests.cs:633-634`;
  - the audit-projection catalog note: `EmployeeHrFactsChanged`'s three senders and what `factsId` / `precedingFactsId` name per action; the VOIDED audit row's `reopenedFactsId`; the worklist's two new trigger kinds.
- **Re-run on the merged tree:** build 0 / 146 and Unit 2067. `check_docs.py`: all hard checks passed.

**Wave 1's planned tasks are all merged:** TASK-15010, 15011, 15012, 15013 and 15014 with their passes, plus the W1 merge sweep. TASK-15015, the follow-up, is running.

**CI-W1 pushed:** branch `ci/s150-w1` at `e94ebd9a`, draft PR #83, "S150 CI-W1 evidence (do not merge)".
- **The read-off:**
  - PIN-1 2 / 2 byte-identical (AC-1.4);
  - every job green;
  - every wave-1 Docker fact executed, read by name from the trx files. The names are in the reports of TASK-15011-T, TASK-15013-T and TASK-15012-T and their cycles. For TASK-15013-T: six new facts and two re-pins (R-5a-83).
- **The W1 Docker task-local mutations go to CI-M2** (the plan has no CI-M1): `15011-T/L-5`..`L-12`, `L-24`..`L-30` at `86d8d7e6`; `15013-T` M-19; `15012-T` M-16.

**TASK-15015 dispatched** (`ux`, worktree) on `s150-15015` from master. It covers:
- the three WARNINGs: a date-read retry that keeps HR's entries, the message cleared on "Fortryd erstatning", and the retry guarded while in flight;
- Fable's NOTEs 1-4: focus, the no-regimes fact, no retry on a 403, and the button outside the live region.

**CI-W1: not started, because of a GitHub Actions outage** (2026-12-02, 17:45-17:50Z).
- **What happened:**
  - PR #83 was opened at 17:45:21Z, mergeable and clean.
  - No Actions check suite or workflow run was created for `e94ebd9a`, not even a failed one. Only Vercel's checks ran.
  - A close and reopen at 17:49Z (the `reopened` event) also created none.
- **Actions is enabled** and the CI workflow is `active`.
- **GitHub's status page at 17:50Z:** "Partial System Outage". Actions: **major outage**. Webhooks and Pull Requests: degraded. Incident: "Incident with Webhooks and Actions — investigating".
- **Next:** when Actions recovers, check whether the run appears. If not, re-trigger by closing and reopening once more.
- **TASK-15015 continues locally;** it does not need CI.

### Wave 2a — the briefs (drafted while CI-W1 waits on GitHub)

**The worktree cleanup finished.** The merged W1 worktrees are removed, each `node_modules` junction unlinked first. Left: the main checkout and TASK-15015's. Disk free on C: is 18 GB.

**Still no CI-W1 run at about 18:20Z.** GitHub's status page still shows Actions in a major outage.

**The W2a briefs are being drafted** by the `planner` (Opus 5.5), by wave 1's method. Wave 1's briefs were drafted while CI-W0 ran.
- **The method:** templates, plus an assembler that pastes the plan, refinement r3.1 and AGENTS.md verbatim, with anchor checks. The templates are in this session's scratchpad, `w2abriefs/`. The seven assembled briefs go to `.claude/plans/s150/TASK-15020.md` … `TASK-15023-T.md`.
- **The plan's wave rule 1 holds:** no W2a task merges before CI-W1 is green (`PLAN-s150.md:1088`). TASK-15020's ledger dependency, "CI-W1 green; alone", is copied into its brief. When it is dispatched is the Orchestrator's decision, ruled when the briefs return.

**R-D29 (the Orchestrator's ruling, carrying R-D14 into TASK-15022's brief).** Wave 1 made two of the demo seed's comments false. TASK-15022 makes them true-now:
- the customs header in the generated `99-demo-seed.sql`, "No payslip moves: nothing reads customs yet; … the generated hours do not honour them";
- the HR-facts header there, "No payslip moves: nothing reads these facts yet";
- their source lines in `tools/StatsTid.DemoSeed/Generation/SqlEmitter.cs` (`:198-203`, `:226-230`). **That file joins TASK-15022's authorized list, for those two remark blocks only.**
- **Why they are false now:** since wave 1, payroll freezes customs and flex membership into each month's proof, and a membership change cuts the payroll month. After TASK-15022, the work builder also skips whole paid customs that apply to everyone.
- **In plain words:** the demo data's notes say "nothing reads this yet". That stopped being true in wave 1. The task that next regenerates the demo data corrects them.

### TASK-15015 — the HR-facts editor's retry and status lines (ux, the follow-up from R-5a-106)

**TASK-15015 returned:** `3874a4b1` on `s150-15015`, based on `e94ebd9a`. It changes `HrFactsSection.tsx` and its test file only. The report is saved as `.claude/plans/s150/reports/TASK-15015-report.md`. The agent did not write its report file; it came back as its final message.
- **What it fixes:**
  - "Prøv igen" after a failed date read re-reads that date and keeps HR's entries, the date and replace mode;
  - "Fortryd erstatning" clears the red line;
  - the retry is guarded while it runs, and focus moves to the heading;
  - no retry is shown for a 403;
  - the button sits outside the live region.
- **Gate:** vitest 1480 / 1480 (+5); `tsc`, lint, `typecheck:e2e` and build each exit 0. Mutations L-1 to L-7, each red.

**Step 5a cycle 1** (`e94ebd9a..3874a4b1`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15015-5a-codex-c1.raw.md`):
  - **WARNING 1:** a slow successful retry pulls focus to the heading after HR has moved to a flex radio.
  - **WARNING 2:** a 403 on a *date* read still offers the retry, because only today's read is checked for no access.
  - **NOTE (unproven):** an escaping exception would leave the read pending. Fable's review shows this cannot happen: `apiFetchWithEtag` catches network errors (`api.ts:664`).
- **Fable: APPROVED-WITH-WARNINGS**, 0 / 3 / 5 (`.claude/reviews/S150-TASK-15015-5a-reviewer-c1.md`, saved verbatim from the transcript). All seven scoped items are in the code, and no path sends a value HR did not choose.
  - **WARNING 1:** when the planned change's read has also failed, the new date retry is hidden. The only "Prøv igen" left resets the form, so the original defect returns through another door.
  - **WARNING 2:** the retry button unmounts while it runs, so a second failure leaves a keyboard user with no focus. A slow success can also interrupt a half-typed date.
  - **WARNING 3:** fact (r1) does not prove the edits are kept: its entered values equal today's recorded ones, and it runs in replace mode.
  - **NOTEs:** the planned-panel retry has no in-flight guard; a repeated failure of today's read is not announced; the 403 case on a date read (as Codex); the ref guard is redundant; the report's claims match the code.

**The Orchestrator's ruling, R-5a-107: cycle 2 fixes every WARNING, plus NOTEs 1 and 2.**
- **The status retry** shows whenever today's read succeeded and the date read failed. It stays mounted and disabled while it runs.
- **Focus** moves to the heading only if it is still on the button or the page. The same rule applies to the planned retry.
- **A 403 on a date read** shows the no-access text and no retry.
- **A normal-mode fact** pins that the entries are kept, proved by Fable's mutation (the edit flags cleared before the read).
- **The planned retry** gets the in-flight guard.
- **A repeated failure of today's read** is announced.
- **No action:** NOTE 4, which is harmless, and the escaping-exception note, which is refuted.
- **Why fix NOTEs 1 and 2 now:** each is a few lines in the same two files, on the same buttons. Leaving them would leave the two retry buttons behaving differently.
- **In plain words:** the fixes work. What is left is making the try-again buttons behave the same way in every failure combination, and keep a keyboard user's place.

**Cycle 2 sent** to the same agent, in the same worktree.

**TASK-15015 (5a c2) returned:** `aee616ec` on `s150-15015`, the same two files. The report is saved as `.claude/plans/s150/reports/TASK-15015-c2-report.md`.
- **What it fixes:**
  - the status retry shows whenever the date read failed;
  - it stays mounted and disabled while running;
  - focus moves only from the button, the page or the drawer frame;
  - a date-read 403 shows the no-access text;
  - a normal-mode fact keeps the entries;
  - one in-flight guard covers both buttons;
  - a repeated failure of today's read is announced.
- **Gate:** vitest 1487 / 1487 (+7); `tsc`, lint, `typecheck:e2e` and build each exit 0. Mutations L-8 to L-14, each red. Fable's mutation (L-9) turns the new normal-mode facts red.

**Step 5a cycle 2** (`3874a4b1..aee616ec`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15015-5a-codex-c2.raw.md`):
  - **WARNING 1:** "Erstat planlagt ændring" leaves the no-access line after a date-read 403.
  - **WARNING 2:** a repeated failure of today's read through the *planned* retry is still not announced.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15015-5a-reviewer-c2.md`). Every cycle-1 finding is resolved except half of WARNING 2. No path sends a value HR did not choose.
  - **WARNING 1:** in browsers that follow the HTML standard, a focused button that becomes `disabled` loses focus. The "keeps the keyboard user's place" fix is proved only in jsdom, the test DOM. Fable is about 80 % sure for Chrome and Edge.
  - **WARNING 2:** the shared "running" flag makes a phantom, greyed-out status retry flash up during the planned retry.
  - **NOTEs:**
    - the replace path leaves `dateForbidden`, the same as Codex's WARNING 1;
    - a retry answering 403 drops focus;
    - an escaping exception (unproven);
    - no fact for the planned retry's focus rule.

**The Orchestrator's ruling, R-5a-108: cycle 3 fixes every WARNING, plus NOTEs 1, 2 and 4.**
- **`aria-disabled` plus an ignored click** for the running state, on both buttons. The native `disabled` stays for disabled, locked and saving.
  - `frontend/src/pages/admin/EditPersonDrawer.module.css` is authorised for one addition: an `[aria-disabled="true"]` twin of the `.cancelBtn:disabled` rule.
- **The running flag names its button.**
- **Replace clears** the no-access line, and the clear in the date read is pinned.
- **The planned retry** re-announces a repeated failure.
- **A 403 retry** moves focus under the same rule.
- **A fact** for the planned retry's focus.
- **No action:** Fable NOTE 3 (unproven) and Codex's stale-result note (shown safe).
- **In plain words:** a greyed-out button can lose keyboard focus in real browsers. The fix greys it out a different way, so focus stays put. The rest are smaller consistency fixes between the two try-again buttons.

**Cycle 3 sent** to the same agent (3 of the cap's 5).

**The W2a briefs returned** from the `planner` (Opus 5.5). There are seven, 336 to 478 lines each: `.claude/plans/s150/TASK-15020.md` … `TASK-15023-T.md`.
- **The report** is saved verbatim as `.claude/plans/s150/reports/W2a-briefs-planner-report.md`.
- **The 21 W0 and W1 briefs** were checked byte-identical against hashes taken before the run.
- **The assembler checks** both ends of every quoted range: 86 ranges in the plan, 21 in r3.1 and 8 in AGENTS.md. It refuses a folder that does not hold exactly the seven templates, and builds all seven briefs before writing any.
- **13 contradictions were found.** The main ones:
  - no W2a line moved since `5b557e1e`;
  - deleting `DanishPublicHolidays` breaks the test projects until TASK-15021-T lands;
  - `golden-legacy-smoke.sql` moves in W2a, not W2c;
  - the committed seed holds no activity, so the demo goldens move only in the note blocks;
  - the generator must build customs before it fills in work;
  - the send command takes the employee lock, so Block C applies to TASK-15023.
- **The worked figures:** June 2026 162.80 h, June 2025 148.00 h, March 2026 162.80 h, April 2026 140.60 h, and December 2027 170.20 h (the M-22 case).

**The Orchestrator's dispatch rulings,** appended to each brief at its dispatch by `s150-w2a-assemble.js`:
- **R-D30, which organisation and agreement decide whether a customary day covers a day** (W2a planner Q3; TASK-15023 and TASK-15023-T). They are the ones **in force on that day**, read from the dated profile (`IEmploymentProfileResolver`). Payroll credits customary days under exactly those keys (`PeriodCalculationService.cs:1388`, `:1439-1449`), so the send check and pay can never disagree about a day.
  - **The match** is the one function payroll already uses, `CustomaryDayPrecedence.Select`, on the exact organisation (R-D22), skipping VOIDED rows.
  - **A day with no profile, or a gap in the records,** counts as not covered. It is refused by name, never a server error.
  - **The alternative, rejected:** the send row's own keys (today's organisation, the agreement at the start of the month). It is simpler, but in a month with a transfer or an agreement change it can accept a day that pay does not credit, or refuse one that pay does.
- **R-D31, merge order inside W2a** (W2a planner Q4). **The TASK-15023 stack (15023 + 15023-T) merges before the TASK-15022 stack (15022 + 15022-T).**
  - **Why:** once TASK-15022 skips the generated work on whole paid `GIVEN_TO_ALL` customs, a demo December holds an empty 24 December. Only TASK-15023's send check counts that day as covered. In the other order, master could not load a demo December between the two merges.
  - **Only Docker would show it,** so no local gate would catch it.
  - The two may still be **built in parallel** (their files are disjoint). The TASK-15022 stack **merges master before its gate** (wave rule 7), so its gate runs on TASK-15023's send check.
- **R-D32, R-D29 widened and its lines corrected** (W2a planner Q5, Q6, Q7 and contradiction 2; TASK-15022, and TASK-15022-T's re-capture).
  - **Corrected lines:** `SqlEmitter.cs`'s two note blocks are `:197-203` (customs) and `:224-230` (HR facts). In the generated seed they are `:7293-7299` and `:7321-7327`.
  - **Added to TASK-15022's authorized list, comment lines only**, each made true at TASK-15022's merge:
    - `tools/StatsTid.DemoSeed/StatsTid.DemoSeed.csproj:35-39` ("references exactly ONE type");
    - `tools/StatsTid.DemoSeed/Generation/ConfigStageSeed.cs:11-15` ("Why the rows change no pay is stated at each section head");
    - the local-profile note at `SqlEmitter.cs:174-180`, which wave 1 made false. It is the same file and the same regeneration, so the golden moves once, not twice. TASK-15045 still rewrites that block for the retired column in W2c.
  - **No code line** in the two newly added files changes.
- **R-D33, the frontend end-to-end comment that names the dropped table** (W2a planner Q8): `frontend/e2e/helpers/dates.ts:146-158`. **The Orchestrator fixes it at TASK-15023's merge**, as a merge item, as with wave 1's. TASK-15023 and TASK-15023-T do not edit it; they report it if their census finds it.
- **R-D34, the planner's contradictions, accepted as drafted** (`.claude/plans/s150/reports/W2a-briefs-planner-report.md`, § 2):
  - **Contradiction 5.** Deleting `DanishPublicHolidays` breaks compilation of the Unit and Regression test projects until TASK-15021-T lands (`Adr032RevaluationTests.cs:282` and the old test file). That is the expected state of TASK-15021's local gate, as in wave 1. TASK-15021 and TASK-15021-T merge as one, so master is never red.
  - **Contradiction 7.** `golden-legacy-smoke.sql`'s two note blocks (`:157`, `:174`) are emitted by the code R-D29 and R-D32 change, so that golden moves in **W2a**: TASK-15022-T re-captures it by running the generator. The diff must be exactly the note blocks R-D29 and R-D32 name. This supersedes R-D14's assignment of those lines to TASK-15045.
  - **Contradiction 8.** The committed seed holds no activity, so the demo's stored goldens move only in the R-D29 and R-D32 note blocks. **Any other changed line in the seed or a DemoSeed golden is a STOP, reported, not re-captured.**
  - **Contradiction 10.** The generator builds its customary days before it fills in work (`DemoGenerator.cs:125-130` moved ahead of `:116-123`). This is TASK-15022's. It draws no random number, leaves the emitted SQL unchanged, and the draw fingerprint proves both.
  - **Contradiction 11.** Block C is pasted into both TASK-15023 briefs, with the one-line negative that their edits change no lock.
  - **Contradiction 3:** the wave rule is cited at `PLAN-s150.md:132-134` and CI-W1's row at `:1087`, not `:1088`.
- **R-D35, TASK-15020 is dispatched before CI-W1 is green, and its merge waits for green** (the ledger's "CI-W1 green; alone", `PLAN-s150.md:699`).
  - **Why:** CI-W1 has not started, because GitHub Actions is in a major outage (2026-12-02, from 17:45Z). The dependency protects what the fingerprint is captured on: the generator as wave 1 left it.
  - **Why the capture is still sound:** master's code equals `e94ebd9a`, CI-W1's sha (only records commits since). `git diff e94ebd9a HEAD -- tools tests src` prints nothing at dispatch.
  - **The merge rule is unchanged:** no W2a task merges before CI-W1 is green (`:132-134`, `:1087`).
  - **If CI-W1 is red and its fix touches `tools/StatsTid.DemoSeed/**`,** the literals are re-captured on the fixed base before TASK-15020 merges, and the report says so.
  - **"Alone"** still holds: no other W2a task is dispatched until TASK-15020 merges.

**Sent to the `adjudicator`, to be ruled before TASK-15021's dispatch:** the planner's Q1 and Q2. They are ADR-043's provisional item 14, an expert question:
- what a day of paid absence is worth for a part-timer at an office-hours institution;
- what a weekday with no office window is worth.

The planner's leans: the window × the fraction, and the ordinary § 7 nr. 2 figure.

**TASK-15020 dispatched** (`test-qa`, worktree) from master `b6792886`, under R-D35. The brief is `dispatch/TASK-15020.md` in this session's scratchpad (39 KB). It runs alone in W2a.

**CI-W1 is running:** run `46936966176` on `e94ebd9a` (PR #83), created 18:13:27Z. GitHub delivered the trigger late, during the outage. The Orchestrator saw it at 18:49Z, while the status page still showed Actions in a major outage. One background watch is on it; it is read by hand when it completes.

**TASK-15015 (5a c3) returned:** `412363bb`, three files.
- **The authorised CSS selector:** `.cancelBtn[aria-disabled='true']` beside `.cancelBtn:disabled`.
- **The report** is saved as `.claude/plans/s150/reports/TASK-15015-c3-report.md`.
- **What it fixes:**
  - the running state uses `aria-disabled`, and the ref guard is the only block;
  - the running flag names its button;
  - replace clears the no-access line;
  - the planned retry re-announces a failure;
  - a 403 retry moves focus;
  - a new fact covers the planned retry's focus.
- **Gate:** vitest 1492 / 1492 (+5); `tsc`, lint, `typecheck:e2e` and build each exit 0. Mutations L-14 to L-21, each red.
- **Not yet seen in a real browser** (the report says so plainly): focus retention, what a screen reader speaks, and the look of the CSS twin.
- **Step 5a cycle 3** (both lenses) is running.

**TASK-15015, Step 5a cycle 3** (`aee616ec..412363bb`):
- **Codex: APPROVED**, no findings (`.claude/reviews/S150-TASK-15015-5a-codex-c3.raw.md`). The ref guard is set before any await and released in `finally` on every result. No hidden failure, no stuck-disabled path, and no path sends a value HR did not choose.
- **Fable: APPROVED**, 0 / 0 / 4 (`.claude/reviews/S150-TASK-15015-5a-reviewer-c3.md`). Every cycle-2 finding is resolved, browser behaviour still unseen. `aria-disabled` is announced as unavailable, and the button stays in the tab order, which is right for a briefly busy control. The CSS selector reaches no other button.
  - **NOTE 1:** in the double-failure state, the status button blinks out during a planned retry.
  - **NOTE 2:** one failure through the planned retry is silent when only the date read had failed. It self-corrects on the next press.
  - **NOTE 3:** `reload`'s new `'forbidden'` return has no fact; a mutation survives.
  - **NOTE 4:** the planned panel still offers a retry beside a no-access line.

**The Orchestrator's ruling, R-5a-109: one small cycle 4 closes all four NOTEs, plus (r12)'s stale title.**
- **What it fixes:**
  - a today-path twin of (r16);
  - no planned retry while no access shows;
  - the status button kept mounted while a planned retry hides its text;
  - the date-read failure text hidden too, so that failure is announced.
- **Why not merge now:** two lenses APPROVED, so merging was allowed. But NOTE 3 is a surviving mutation (an enforcement gap), and NOTE 4 offers a button the server will refuse. Each fix is a few lines in the same files, with one cycle left under the cap. The owner prefers complete fixes over deferral.
- **In plain words:** the editor is correct and approved. This last pass tidies four rare multi-failure corners, so both try-again buttons behave the same in every combination.

**Cycle 4 sent** (4 of the cap's 5).

### TASK-15020 — the draw fingerprint (test-qa, W2a, first and alone)

**TASK-15020 returned:** `16e9a68c`, one new file, `tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs`. The branch is named `s150-15020` by the Orchestrator; the harness named it `worktree-agent-af7a3bb86d0024686`. The report is saved as `.claude/plans/s150/reports/TASK-15020-report.md`.
- **The base:** `65016c97`, whose code equals `e94ebd9a` (R-D35).
- **What it pins:** one SHA-256 per pinned world, over the manifest with absence dates, work time and allocations left out.
  - World 47: `574ff4e4…`.
  - World 45: `a378f0d9…`.
- **Task-local mutation `15020/L-1`** (an extra draw inside the day picker) turned both red.
- **Gate:** build 0 / 146; Unit 2067; DemoSeed 182 (+2); Regression `Category!=Docker` 186.

**Step 5a cycle 1.** The plan's merge checklist marks no Codex lens for this task. The Orchestrator runs both lenses anyway, as for every unmarked task this sprint.
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15020-5a-codex-c1.raw.md`).
  - **WARNING 1:** the docstring's "any reordered draw" is too strong. Names, employment category, birth and start dates are drawn but never reach the manifest.
  - **WARNING 2:** generation inherits the current culture, so a non-Gregorian culture would change the hash (`DemoGenerator.cs:76`, `:322`, `:679`).
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15020-5a-reviewer-c1.md`).
  - **WARNING:** after the picking loop, where TASK-15022's move pass is planned to live, the pin sees the random stream only through the vikar reason, one of four values. Simulated, a stray draw there goes unnoticed in about one world in four.
  - **NOTEs:**
    - M-17 turns both worlds red (simulated);
    - which drawn values escape the manifest; all that feed pay are drawn before the first activity draw;
    - TASK-15022's allowed changes cannot move the fingerprint;
    - the pass is not vacuous;
    - (unproven) the first Linux run of these facts is CI-W2a.

**The Orchestrator's ruling, R-5a-110 (cycle 2):**
- **Fable's stronger fix B.** After `Generate()`, one further full-range draw is read from the generator's own `_rng`, by reflection, and appended to the canonical text. Both literals are re-captured on `65016c97`. A second task-local mutation, `15020/L-2`, adds a draw between the activity and vikar stages; it must turn both worlds red.
  - **Checked before ruling:** every stage after `GenerateVikars` consumes no `_rng` draw (`DemoGenerator.cs:107-128`). That covers the messy cases, the unit pass on its own derived Random, the allocated-month fill and the config stage. So the tail value moves only when a draw is added or removed, never with W2c's config change.
- **The docstring is made exact.** An added or removed draw is caught; a reorder, or a value-only change of an unkept drawn value, is not. `CommittedDemoSeedTests` and PIN-1 hold those.
- **Generation and serialisation run under the invariant culture.**
- **The decision rule for CI-W2a:** these facts green locally on the merged tip but red in CI means a platform difference, investigated and never re-captured.
- **In plain words:** the check now catches a stray random draw anywhere in the demo generator, not only inside the absence picker. It also gives the same answer on any machine.

**Cycle 2 sent** to the same agent.

**TASK-15015 (5a c4) returned:** `70c6f46f`, two files. The CSS file was not needed. The report is saved as `.claude/plans/s150/reports/TASK-15015-c4-report.md`.
- **What it fixes:**
  - (r18), the today-path twin of the 403 focus fact;
  - no planned retry beside a no-access line;
  - a `textHidden` flag keeps the status retry mounted, and busy, while a planned retry hides its text;
  - the date-read failure text is hidden too, so a failure is announced;
  - (r12) retitled.
- **Gate:** vitest 1496 / 1496 (+4); `tsc`, lint, `typecheck:e2e` and build each exit 0. Mutations L-22 to L-25, each red.

**Step 5a cycle 4** (`412363bb..70c6f46f`): both lenses APPROVED-WITH-WARNINGS, with the same WARNING.
- **Codex** (`.claude/reviews/S150-TASK-15015-5a-codex-c4.raw.md`).
- **Fable** (`.claude/reviews/S150-TASK-15015-5a-reviewer-c4.md`). All four cycle-3 NOTEs are resolved, and `textHidden` is safe on all four counts.
- **The WARNING (both lenses):** the planned panel's "Prøv igen" resets the form to today through `reload`. Nothing on screen tells HR that it differs from the status line's "Prøv igen", which keeps their entries.
  - It predates this cycle; it is the residual of Fable's cycle-1 WARNING 1.
  - Nothing wrong is saved.
- **Fable's NOTEs:**
  - a planned retry that answers 403 now drops keyboard focus, because the button unmounts;
  - a stale comment at `:517`.

**The Orchestrator's ruling, R-5a-111: cycle 5, the last under the cap, is a message only.**
- **When the planned retry succeeds** after HR had changed a value or the date, the status line says "Formularen er nulstillet til dagens oplysninger." It clears on the next edit. Facts pin it both ways.
- **Plus:** focus moves on a 403 planned retry, and the comment is amended.
- **The value path is not touched.** No entries are preserved, and `reload`, `formValuesForDate`, the must-choose flag and the replace pre-fill are unchanged, as Fable advises: there is no cycle left to verify a value change.
- **The halt rule:** only a new BLOCKER at cycle 5's verification would halt and go to the owner.
- **In plain words:** the panel's retry starts the form over, which is reasonable after a failed read. The screen will now say so, instead of leaving HR to notice.

**Cycle 5 sent** (5 of 5).

**TASK-15020 (5a c2) returned:** `3623b177` and `76d558f2`. The second commit adds only a `#pragma warning disable CA5394` around the tail draw, which brings warnings back to 146. The report is saved as `.claude/plans/s150/reports/TASK-15020-c2-report.md`.
- **The tail draw:** after generation, one full-range `Next()` is read from the generator's own `_rng` and appended as `#rng-tail:<value>`. A missing field fails by name.
- **The docstring is exact,** generation and serialisation run under the invariant culture, and the literals are re-captured on `65016c97`.
  - World 47: `f4047f2e…`, tail 55997089.
  - World 45: `d7b0ae85…`, tail 446331938.
- **`15020/L-1` and the new `15020/L-2`** (a draw between the activity and vikar stages) each turn both worlds red.
- **Gate:** build 0 / 146; Unit 2067; DemoSeed 182; Regression `Category!=Docker` 186. GOLDEN-CHECK lists only the new file.

**Step 5a cycle 2** (`16e9a68c..76d558f2`):
- **Codex: APPROVED**, no findings (`.claude/reviews/S150-TASK-15020-5a-codex-c2.raw.md`). The last `_rng` draw is in the vikar stage, and nothing later consumes `_rng`. The culture is restored in `finally`, and the pragma encloses only the tail draw.
- **Fable: APPROVED** (`.claude/reviews/S150-TASK-15020-5a-reviewer-c2.md`). All three cycle-1 WARNINGs are resolved; a hidden extra draw now needs a one-in-two-billion collision.
  - **NOTEs:**
    - the "not caught" sentence is slightly conservative: a reorder that changes a kept field is caught. Its list omits the agreement and OK version of people with no activity row;
    - one sentence calls the vikar stage "after the picking stages";
    - what could force an edit to the frozen file later: a rename of `_rng`, a second generator `Random`, or a change to a pinned world;
    - (unproven) the Linux hash.

**The Orchestrator's ruling, R-5a-112: no cycle 3.**
- **The docstring NOTEs err on the safe side.** They promise less than the test delivers. Fable judges them not worth a cycle, and the Orchestrator agrees.
- **What could force a later edit is the accepted cost of fix B.** A failure there is by name, never silent.
- **The Linux hash** rides R-5a-110's decision rule.
- **TASK-15020 merges after 5α and CI-W1 green** (R-D35).
- **In plain words:** the fingerprint is done and approved. It waits only for wave 1's CI proof before it can merge.

**TASK-15020 Step 5α:** the `constraint-validator` on `65016c97...s150-15020` (`.claude/reviews/S150-TASK-15020-5alpha-c1.md`). Items 1-3 and 5-7 PASS:
- one file, inside the authorized list;
- no protected path;
- GOLDEN-CHECK lists only the new file;
- one suppression (`CA5394`, `:75-77`, a single line);
- reflection only reads `_rng`.

**Item 4 FAILED** on the commit trailer: `16e9a68c` ends with `Co-Authored-By: Claude Sonnet 5.5`, not Opus 5.5.

**The Orchestrator's ruling, R-5a-113: the Sonnet trailer is the truthful one, and the defect is the Orchestrator's.**
- **The facts:**
  - `test-qa` and `ux` run on Sonnet (`.claude/agents/test-qa.md`, `ux.md`: `model: sonnet`). `rule-engine` and `backend-infrastructure` run on Opus.
  - The trailer `16e9a68c` carries is the agent's own harness attribution, which names the model that wrote it.
  - The "Opus 5.5" trailers on the Sonnet agents' later commits were dictated by the Orchestrator's cycle messages, which copied the Orchestrator's own attribution line:
    - TASK-15020: `3623b177`, `76d558f2`;
    - TASK-15015: `3874a4b1`, `aee616ec`, `412363bb`, `70c6f46f`.
  - No plan, AGENTS.md or WORKFLOW.md rule names the trailer's model. On master, no S150 commit carries a Sonnet trailer (`git log 853012af..master -- tests frontend`), so earlier Sonnet-agent commits in this sprint very likely carry the same misattribution.
- **5α item 4 is ruled PASS on its evidence:** every commit carries a Claude attribution trailer, and `16e9a68c`'s names the model that wrote it. **TASK-15020's 5α cell is PASS (R-5a-113).**
- **No history is rewritten.** The reviews name these exact shas (`reviewed-against-commit`), and master's history is shared.
- **From now on:**
  - every dispatch and cycle message tells the agent to end each commit with **its own harness attribution line**, the model it is running on, and never dictates a model;
  - the 5α checklist checks that the trailer matches the agent definition's model;
  - the model-routing register's S150 row is built from the agent definitions, not from trailers.
- **In plain words:** each commit records which AI model wrote it. The Orchestrator told the cheaper-model agents to sign as the stronger model, so several commit credit lines this sprint name the wrong model. Nothing in the code is affected. The credit lines are corrected going forward and noted here, so the record is honest.

**The adjudication of the planned-hours questions** (the `adjudicator`, Fable 5.2, `.claude/reviews/S150-W2a-adjudication-15021-planned-hours.md`): RULED, with no owner questions.
- **Q1, a part-timer under office hours:** the weekday's window × the person's fraction, rounded once from whole minutes to 2 decimals, half to even.
  - **Why:** an unscaled window would credit a half-timer 37 h for a week of absence against an 18.5 h norm. It also matches provisional item 1 ("a full-timer with a smaller norm"), § 7 nr. 2's proportional figure, and D9's scaled part-day customs.
  - **What is given up:** the reading in which a part-timer keeps the plain 7.4 h × fraction every weekday.
  - **A labelled default,** under the existing provisional item 14.
- **Q2, a weekday with no window:** § 7 nr. 2. This was already in force from S148's wave-6 adjudication and ADR-043 D2.
- **Confirmed:** the basis value is the switch. Null or `PARAGRAPH_7_NR_2` gives § 7 nr. 2 even when windows are set.

**The Orchestrator's dispatch ruling,** appended to TASK-15021 and TASK-15021-T:
- **R-D36, the planned-hours function under office hours** (W2a planner Q1 and Q2). Ruled by the `adjudicator` (Fable 5.2), `.claude/reviews/S150-W2a-adjudication-15021-planned-hours.md`. **Its "What it binds" section is pasted verbatim below and is contract.** It replaces this brief's "Two points the plan does not settle" (TASK-15021) and the "the two points … pin the ruling" line (TASK-15021-T). `<ruling id>` in the pasted text means R-D36.
  - **Q1:** a window scales by the fraction. This is a labelled default, ADR-043 provisional item 14. It needs no owner decision: the owner is told, not asked.
  - **Q2:** a weekday with no window falls back to § 7 nr. 2, as already ruled in S148.
  - **The Orchestrator's discretion on the adjudication's § 3:** an unknown non-null basis string makes the function **refuse (throw, naming the value)**. It never falls back silently to § 7 nr. 2. TASK-15021-T pins the refusal.
  - **Carried, not yours:**
    - ADR-043's provisional item 14 and D2 are amended by the Orchestrator at TASK-15021's merge;
    - `DayAllocation.cs:88`'s remark and the manifest-freezing obligation go to TASK-15030's brief (W2b).

**Told, not asked** (the owner is told this in the session; it is a labelled default inside F-4 = (b), the same way items 2, 4, 6 and 12 were set):
> At an institution with office hours, a part-timer's day of paid absence is credited the weekday's office hours times their fraction: a half-timer's sick day on a 7.5 h day is 3.75 h. No source decides this; it is a labelled default (provisional item 14) until an expert confirms it. The alternative was to give part-timers the plain 7.4 h × fraction every weekday.

**The TASK-15021 and TASK-15021-T briefs are assembled** (`dispatch/TASK-15021.md`, 49 KB; `dispatch/TASK-15021-T.md`, 39 KB). TASK-15021 is dispatched when TASK-15020 has merged, after CI-W1 is green (the ledger: "15020 merged").

**TASK-15015 (5a c5) returned:** `00614327`, two files. The report is saved as `.claude/plans/s150/reports/TASK-15015-c5-report.md`.
- **What it adds:**
  - the `FORM_RESET` message, "Formularen er nulstillet til dagens oplysninger.", set when the planned retry's reload succeeds and HR had changed a value or the date at the press;
  - the message clears on the next regime pick, flex change or date change;
  - focus moves on a 403 planned retry;
  - the comment is amended.
- **The value path is untouched.**
- **Gate:** vitest 1500 / 1500 (+4); `tsc`, lint, `typecheck:e2e` and build each exit 0. Mutations L-26 to L-30, each red.

**Step 5a cycle 5, the last under the cap** (`70c6f46f..00614327`):
- **Codex: APPROVED-WITH-WARNINGS**, 0 / 2 / 0 (`.claude/reviews/S150-TASK-15015-5a-codex-c5.raw.md`):
  - **WARNING 1:** an edit made *while* the planned retry's read runs is reset without the message. The edit state is captured at the press.
  - **WARNING 2:** a reset message left from an earlier retry stays beside a later 403 or failure, because nothing clears it when a new retry starts.
- **Fable: APPROVED**, 0 / 0 / 2 (`.claude/reviews/S150-TASK-15015-5a-reviewer-c5.md`). Each ruled item is met, the value path is unchanged, and no path sends a value HR did not choose.
  - **NOTE 1:** the same case as Codex's WARNING 1, at the size of one network round trip.
  - **NOTE 2:** the two "Prøv igen" buttons still differ in effect, by R-5a-111's choice.
- **No new BLOCKER at cycle 5, so the halt rule does not fire.**

**The Orchestrator's ruling, R-5a-114: TASK-15015 merges, after its 5α and the GATE.** Its three residuals go to one small fallout task, **TASK-15090** (`ux`, frontend only), with its own reviewed cycles. They are not registered, since a QUAL-BF row needs a code marker and the fix is scheduled now.
1. **Edits during the planned retry's read:** the edit flags are read after the read, from the object `reload` replaces (Fable's two-line fix).
2. **A new retry clears a stale reset message.**
3. **The planned retry keeps HR's entries when today's read succeeded,** so both "Prøv igen" buttons behave the same. This is the value-path change R-5a-111 declined in a last cycle; TASK-15090 has its own five.
- **Why a fallout task and not deferral:** the owner prefers the complete fix. The work is frontend only, disjoint from W2a's backend and tools work, so it runs beside W2a without slowing it. It uses a reserved fallout id (15090-15095).
- **In plain words:** the editor is approved and merges now. A small follow-up makes both retry buttons keep what HR typed, and tidies the two message edge cases.

**TASK-15015 Step 5α: PASS** (`.claude/reviews/S150-TASK-15015-5alpha-c1.md`).
- Three files, all authorized.
- The CSS hunk is exactly the one selector twin.
- No new network call, suppression or marker.
- The one new user-visible string is a constant.
- The trailers name a Claude model; their "Opus 5.5" is the known misattribution, R-5a-113.

**TASK-15015 merged:** `6139ecd3` on master, a `--no-ff` of `s150-15015` at `00614327`.
- **GATE on merged master:** `tsc`, lint, `typecheck:e2e` and build each exit 0. Vitest 123 files, 1500 / 1500.
- **.NET is unchanged:** `git diff e94ebd9a HEAD -- src tests tools docker` is empty.
- **`check_docs.py`:** all hard checks passed.
- **The worktree is removed;** its `node_modules` junction was unlinked first.
- **The merge commit's trailer** was added by amend before anything else touched it.

**TASK-15090 dispatched** (`ux`, worktree) from master `6139ecd3`, under R-5a-114.
- **What it does:** the planned panel's retry re-reads only the planned change when today's read has succeeded, so HR's entries are never discarded.
- **What follows from that:** the two message edge cases disappear with it, or are fixed on whatever full-reload path remains.
- **The agent signs commits with its own harness attribution** (R-5a-113).

**Wave 1's tasks are all merged:**
- TASK-15010 to TASK-15015 and their passes;
- the W1 sweep.

TASK-15090 is wave 1's fallout and runs beside W2a, frontend only. CI-W1, on `e94ebd9a`, is still the gate for every W2a merge.

### TASK-15090 — the planned retry keeps HR's entries (ux, W1 fallout, R-5a-114)

**TASK-15090 returned:** `4182e2d7`, named `s150-15090` by the Orchestrator. It changes two files. Its trailer is `Claude Sonnet 5.5`, the agent's own attribution (R-5a-113). The report is saved as `.claude/plans/s150/reports/TASK-15090-report.md`.
- **The design:**
  - with today's read standing, the planned panel's retry re-reads only the planned row and compares its id and version with today's `current`. Values, date, edit flags, replace mode and the must-choose state are untouched;
  - a full reload happens only when today's read has failed, or the planned read names another row or version. It is judged after the read;
  - every retry clears the previous message.
- **Gate:** vitest 1507 / 1507 (+7); `tsc`, lint, `typecheck:e2e` and build each exit 0. Mutations L-1 to L-13.

**Step 5a cycle 1** (`6139ecd3..4182e2d7`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-codex-c1.raw.md`):
  - **WARNING 1:** a date change overlapping a planned retry that answers 403 leaves a stale no-access line after access returns.
  - **WARNING 2:** a repeated failure of the planned read is not announced; its text sits outside the live region.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-reviewer-c1.md`). The contract holds on the main path, and the id and version check is correct.
  - **WARNING 1:** "Gem" pressed during a planned retry that falls to a full reload can lock the editor on "Gemmer...". The stale-generation return skips `setSaving(false)`. This is new: it is the first generation bump in the middle of a running action.
  - **WARNING 2:** the retry clears every message, including a still-true must-choose line.
  - **NOTEs:**
    - with today's read down, only the planned retry announces the reset;
    - one earlier pin may be lost (the date-failure branch of `hideReadFailed`);
    - reusing `dateForbidden` is odd;
    - the two found-not-fixed items are rightly left;
    - the changed-row reload could say why.

**The Orchestrator's ruling, R-5a-115 (cycle 2):**
- "Gem" is blocked while any retry runs, and the stale return also clears `saving`.
- A retry clears only the reset message. Every message is cleared only on the full-reload branch.
- **One model for a 403:** the server's access check does not depend on the date (`EmployeeHrFactsEndpoints.cs:89`, checked), so any 403 puts the whole section into the no-access state. Only a successful full reload clears it.
- The planned panel's failure is announced each time.
- The status retry's full reload with today's read down also announces the reset.
- The `hideReadFailed` date branch is pinned, or removed if unreachable.
- The changed-row reload uses the existing "Oplysningerne er ændret i mellemtiden…" text.
- **In plain words:** the main fix works. These close two new edge cases it opened, a stuck save button and a wiped hint, and make "no access" behave one way everywhere.

**Cycle 2 sent** to the same agent.

### CI-W1 — the docs job red, and the fix

**CI-W1, run `46936966176` on `e94ebd9a`:** the "Documentation consistency" job **failed**. The other finished jobs are green: Smoke, E2E, secret scan, lizard and frontend-build. `build-and-test`, which holds PIN-1 and the Docker facts, is still running.
- **The cause:** the typed-contract gate, `tools/check_openapi_convention.py`. Two operations are untyped and not grandfathered, each "missing requestBody schema (body verb)":
  - `POST /api/admin/employees/{employeeId}/hr-facts/{factsId}/void` (TASK-15012);
  - `POST /api/config/{orgId}/customary-days/{customId}/void` (TASK-15011).
  Both are route-parameter-only actions with a declared 204 response. That is exactly the S116 owner-ratified "declared body-less POST" case, but neither was on `tools/openapi-bodyless-declared.txt`.
- **Also printed, advisory only:** the design-sync drift warning (`.design-sync/config.json`, `Checkbox.tsx`, `Radio.tsx`, `Select.tsx` changed since the last Claude Design sync, PAT-011). It does not fail the job.
- **Why the GATE missed it:** the Orchestrator's merge GATEs ran `check_docs.py` only. The docs job also runs `check_endpoint_contracts.py`, `check_openapi_convention.py` and, in another job, `check_openapi_sync.py`.
  - **From now on, every GATE that touches an endpoint runs all four** with pgAdmin's Python (the memory note is updated).

**The fix:** `bc1408c1` on master adds the two routes to `tools/openapi-bodyless-declared.txt`, each with its reason. This is the Orchestrator's small-task exception, one tools manifest. Checked locally:
- `check_openapi_convention.py`: 153 typed, 7 declared body-less, exit 0;
- `check_openapi_sync.py`: in sync;
- `check_endpoint_contracts.py`: all hard checks passed.

**What it means for the gate:**
- **The plan's rule:** red where green was expected is fixed and repeated.
- **The repeat:** once `build-and-test` finishes and is read, CI-W1 runs again on current master. That run holds the fix and TASK-15015's merge, so it also proves wave 1's follow-up in CI.
- **No W2a task merges before that run is green.**

**R-D37 (the Orchestrator's dispatch ruling, appended to TASK-15021 and TASK-15021-T): TASK-15021 is dispatched before TASK-15020 merges, and merges after it.**
  - **Why "first and alone" existed:** the draw fingerprint had to be captured on the unchanged generator. That capture is done. TASK-15020 is approved by both lenses, with 5α PASS, and its literals are frozen on `s150-15020` at `76d558f2`.
  - **Why it is safe:** your authorized files (`src/SharedKernel/StatsTid.SharedKernel/Calendar/**`, `SupplementRule.cs`) are not the generator, and nothing in `tools/StatsTid.DemoSeed` references `DanishPublicHolidays` or the rule engine. You cannot move the fingerprint.
  - **Why now:** TASK-15020's merge waits for CI-W1 to be re-run green. CI-W1's docs job failed on two void routes missing from the declared-body-less list; the fix is `bc1408c1`. W2a should not idle for that.
  - **Your worktree** branches from current local master (`bc1408c1` or later), which does **not** yet hold `DrawFingerprintTests.cs`. Your gate's DemoSeed count is therefore **180**, not 182.
  - **At merge:** the TASK-15021 stack merges after TASK-15020. It merges master first (wave rule 7) and re-runs its gate there, where DemoSeed is 182 and the fingerprint is green.
  - **Unchanged:** no W2a task merges before CI-W1 is green.

**TASK-15021 dispatched** (`rule-engine`, worktree) from master `bc1408c1`, under R-D34, R-D36 and R-D37. The brief is `dispatch/TASK-15021.md`.

### TASK-15021 — the calendar, the month norm and planned hours (rule-engine, W2a)

**TASK-15021 returned:** `e08b357d` on `s150-15021` (the harness named it `worktree-agent-aaf94b7389f98691d`), from `0bfad439`. The trailer is Opus 5.5; `rule-engine` runs on Opus. The report is saved as `.claude/plans/s150/reports/TASK-15021-report.md`.
- **`DanishCalendar`** (SharedKernel `Calendar/`), keyed by date:
  - the ten søgnehelligdage, and Store Bededag (Easter + 26) only before 2024;
  - Grundlovsdag, 24 and 31 December and 1 May are not holidays;
  - two supplement windows (5 June from 12:00, 24 December from 14:00) that no rule reads yet;
  - members `ComputeEasterSunday`, `HolidaysIn`, `IsHoliday`, `IsWorkingDay` and `SupplementWindowFrom`.
- **`MonthNorm.ForDay` and `ForDays`:** the per-day norm on working days, inputs resolved per day by the caller.
- **`PlannedHours.ForDay`:** R-D36 as ruled.
  - The order: a weekend or holiday gives 0; the basis is the switch; a window × fraction is rounded once, half to even; no window gives § 7 nr. 2.
  - An unknown basis refuses by name on a working day.
- **`SupplementRule`** reads the calendar by date; it no longer reads the OK version. `DanishPublicHolidays` is deleted.
- **Checked by the agent with a scratch program:**
  - June 2026: 162.80 h;
  - June 2025: 148.00 h;
  - March 2026: 162.80 h;
  - April 2026: 140.60 h;
  - December 2027: 170.20 h;
  - every R-D36 value;
  - the supplement on 5 June 2026 (none), 5 May 2023 (holiday) and 26 April 2024 (none).
- **Gate:**
  - build: 0 errors in `src` and `tools`, the expected 14 `CS0103` in the two test projects, and 146 warnings;
  - DemoSeed: 180;
  - GOLDEN-CHECK: empty;
  - census: `src tools docker frontend/src` holds no `DanishPublicHolidays`.

**R-D38 (the Orchestrator's ruling on its report, appended to TASK-15021-T):**
- **Deviation 1, a malformed-window refusal, is accepted and pinned.** It refuses an inverted or non-whole-minute window by name, instead of wrapping around midnight into a wrong credit.
- **The order (d) before (c) is accepted and pinned both ways:** an unknown basis refuses on a working day and gives 0 on a weekend.
- **Deviation 2** (a background build, with the lock held) is noted.
- **The three brief contradictions** are factual, and accepted.
- **Orchestrator docs items, at the stack's merge:**
  - ADR-043's provisional item 14 and D2 (R-D36);
  - `docs/references/danish-agreements.md:67`;
  - ARCHITECTURE: `DanishCalendar` as the one holiday authority.

**TASK-15021-T dispatched** (`test-qa`) on TASK-15021's branch and worktree, with R-D34, R-D36, R-D37 and R-D38.

**TASK-15090 (5a c2) returned:** `5e15b87b` (Sonnet 5.5 trailer). The report is saved as `.claude/plans/s150/reports/TASK-15090-c2-report.md`.
- **What it changes:**
  - Save is blocked during a retry;
  - a retry clears only the reset line;
  - any 403 sets the section-wide no-access state, and `dateForbidden` is gone;
  - the planned failure is announced in its own live region;
  - the status retry announces the reset with today's read down;
  - the date branch of `hideReadFailed` is pinned;
  - the changed-row reload shows "Oplysningerne er ændret i mellemtiden…".
- **Gate:** vitest 1513 / 1513 (+6). Mutations L-14 to L-23, and the cycle-1 ones re-run.
- **Declared deviation:** the stale-return `setSaving(false)` was not built. It broke fact (a-gen), because a late answer for person A would unlock person B's Save.

**Step 5a cycle 2** (`4182e2d7..5e15b87b`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-codex-c2.raw.md`):
  - **WARNING 1:** the full reload's planned-row 403 still becomes "planned failed", not no-access.
  - **WARNING 2:** an older failure-path generation hole. A's save answers 412, the user switches to B and B saves, and A's stale re-read unlocks B's Save.
  - Codex agrees that leaving out the unconditional clear is justified.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-reviewer-c2.md`). Every cycle-1 finding from both lenses is resolved.
  - **On the deviation:** "the agent's resolution is right, and the mutual exclusion is complete", checked path by path. Fable proposes a run-number design that honours both the ruling and (a-gen).
  - **WARNING 1:** after a save that was stored but whose re-read failed, "Prøv igen" says the form was reset.
  - **WARNING 2:** the "only when HR had entries" condition is unpinned. The report's "cannot be built" premise is false: an initial read of 500, then a retry, reaches it.
  - **NOTEs:**
    - a form line can sit beside the no-access line;
    - a stale closure in `hideReadFailed`;
    - stale mutation labels in the tests;
    - (unproven) a 403 is a dead end.

**The Orchestrator's ruling, R-5a-116 (cycle 3):**
- **R-5a-115's "the stale return also clears `saving`" is withdrawn.** The agent was right that it unlocks another person's Save.
- **In its place, Fable's run-number design:** each save has a run number, a change of person bumps it, and a stale return clears `saving` only when its run is the latest. That also closes Codex's failure-path hole.
- **Also fixed:**
  - the reload's planned 403 becomes no-access;
  - a stored save is not called a reset;
  - the "had entries" condition is pinned;
  - the message clears where no-access is set;
  - `hideReadFailed` reads current state;
  - the test labels are corrected.
- **No action:** the 403 dead end, which is by ruling.
- **In plain words:** each round finds smaller corners. This one closes a rare case where switching between two people could unlock the wrong person's Save button, and one where a stored save was described as reset.

**Cycle 3 sent** (3 of 5).

### CI-W1 — the read-off (run `46936966176` on `e94ebd9a`, completed 20:49:01Z)

**Every expected-green job is green; the docs job is red.** Read by hand from the trx files and the job logs, not from the job colours.

| Job | Result |
|---|---|
| build-and-test | success, 18:13-20:49Z |
| E2E | 7 passed |
| Smoke | 10 / 10 |
| frontend-build | vitest 123 files, 1475 / 1475 |
| secret scan, lizard | success |
| Documentation consistency | **failure**: the typed-contract gate, fixed in `bc1408c1` (above) |

**The trx counts:** every suite executed everything and passed everything; nothing is not-executed.

| Suite | Passed |
|---|---|
| Unit | 2067 / 2067 |
| DemoSeed | 180 / 180 |
| Regression | **3174 / 3174** (CI-W0 3090) |
| Smoke | 10 / 10 |

**PIN-1 2 / 2, byte-identical (the gate, AC-1.4):** `DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` and `…World20260715_June2026_EqualsGolden` both passed, on the unchanged golden files.

**The facts R-5a-83 requires by name, all Passed:**
- TASK-15013-T's six new Docker facts:
  - `MembershipCustomsRecheckTests.CustomEdit_TripsTheRecheck`;
  - `.MembershipEdit_TripsTheRecheck`;
  - `.MembershipEdit_DatedBeforeMAndAfterTheLedgerStart_TripsTheRecheck`;
  - `W0ManifestReplayTests.Replay_OfAManifestStoredBeforeWaveOne_Succeeds_ByteIdentical`;
  - `PayrollReadersReadBackTests.PostgresEmployeeHrFactsReader_ReadsEveryForm_AndSkipsAVoidedRow`;
  - `.PostgresCustomaryDayReader_ReadsEveryForm_SkipsAVoidedRow_AndNeverInheritsFromTheMao`.
- The two re-pins: `EmployeeHrFactsTests.Edit_MembershipSupersede_CutsThePayrollMonthAt16March` and `.Edit_RegimeOnlySupersede_CreatesNoPayrollBoundary`.

**Every wave-1 Regression fact executed.** A name diff against CI-W0's Regression trx gives 90 added, every one Passed.

| Class | Added |
|---|---|
| HrFactsVoidReplaceTests | 37 |
| HrFactsReachTests | 8 |
| CustomaryDayWorklistTests | 7 |
| PayInputsLockCensusTests | 7 |
| CustomaryDayVoidTests | 6 |
| HrFactsForwardDatingTests | 5 |
| HrBackdateWorklistRepositoryTests | 4 |
| MembershipCustomsRecheckTests | 3 |
| EmployeeHrFactsTests | 3 |
| CustomaryDayOnRequestTests | 2 |
| PayrollReadersReadBackTests | 2 |
| CustomaryDayWorklistAheadTests | 2 |
| W0ManifestReplayTests | 1 |
| QuotaUseWriterCensusTests | 1 |
| SkemaSaveWorklistOrderTests | 1 |
| ScheduledProfileChangeEndpointTests | 1 |

**Six CI-W0 names are gone, each accounted for:**
- `QuotaUseWriterCensusTests…SecondEventCarriesOnlyWhatTheFirstDidNotMove`: renamed `…SecondPassMovesOnlyWhatTheFirstDidNotMove` by CI-W0's own fix-up `e41fc9dd`. The CI-W0 trx kept here predates it.
- `EmployeeHrFactsTests.FutureDate_400_NothingWritten`: inverted by P-10, now `FutureDate_Accepted_StoredAsAScheduledRow`.
- `EmployeeHrFactsTests.Edit_CreatesNoPayrollBoundary`: re-pinned as the two facts above.
- `HrBackdateWorklistRepositoryTests.WriteForExportedMonths_OpenEnded_SelectsThroughCurrentCopenhagenMonth_NotBeyond` and `…_ClipIsNotWidenedIntoNextMonth`: replaced by R-5a-80's data-bound facts (`…_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead` and three others).
- `ScheduledProfileChangeEndpointTests.PUT_FutureDated_InALaterMonth_RaisesNoWorklistRows`: inverted by R-5a-80, now `…_ListsTheMonthExportedAhead_NotTheEarlierOne`.

**Wave 1's Docker facts flip from CI-pending to CI-verified,** with run `46936966176`.

**The verdict:**
- **The wave's code is green.**
- **The gate is not yet met,** because the docs job is red.
- **By the plan's rule, CI-W1 repeats** on current master `4266b66d`. That holds the fix `bc1408c1` and TASK-15015's merge `6139ecd3`, so the repeat also proves TASK-15015 in CI (its vitest 1500 and the E2E).
- **Checked locally first:** all four docs-job scripts on `4266b66d` (`check_docs`, `check_endpoint_contracts`, `check_openapi_convention`, `check_openapi_sync`) exit 0.
- **Pushed to `ci/s150-w1`,** a fast-forward from `e94ebd9a`, which updates PR #83.

**TASK-15021-T returned:** `00d2c0d2` on TASK-15021's branch. The trailer is Sonnet 5.5, the agent's own. The report is saved as `.claude/plans/s150/reports/TASK-15021-T-report.md`.
- **New test files:**
  - `MonthNormTests`, 9 facts: AC-2.1's June 2026 162.80, June 2025 148.00, March 2026 162.80, April 2026 140.60, December 2027 170.20, a half-timer 81.40, and a mid-month fraction change 146.00;
  - `DanishCalendarTests`, 25 cases: the ten holidays for 2024-2027, the non-holidays, the windows, and Easter for 2023-2027;
  - `PlannedHoursTests`, 13 cases: every R-D36 and R-D38 value and refusal.
- **Two F facts** in `SupplementRuleTests`, both shown red on master `0bfad439`:
  - 5 June 2026 earns no holiday supplement;
  - Store Bededag 2023 under an OK24 config earns one.
- **`DanishPublicHolidaysTests`** is retired. Its cases were moved or re-pointed, and one was retired. `Adr032RevaluationTests.cs:282` needed a compile fix only.
- **Mutations:**
  - M-21 (Grundlovsdag kept): 17 of 59 red;
  - M-22 (a weekend holiday subtracted): `December2027`, `April2026` and `June2025` red;
  - `15021-T/L-1` to `L-4`, each red.
- **Gate:**
  - build: 0 errors, 146 warnings;
  - Unit: 2106 (2067 − 10 + 49);
  - DemoSeed: 180;
  - Regression `Category!=Docker`: 186;
  - GOLDEN-CHECK and the `src tools docker frontend` diff: empty;
  - census: no `DanishPublicHolidays` anywhere.

**Step 5a cycle 1 of the TASK-15021 stack** (`0bfad439..00d2c0d2`): Codex and Fable dispatched. Per the merge checklist (`PLAN-s150.md:453`), this is legal rule logic.

**TASK-15090 (5a c3) returned:** `f2e8fa8e`. The report is saved as `.claude/plans/s150/reports/TASK-15090-c3-report.md`.
- **What it builds:**
  - the run number for `saving`, on every exit;
  - the reload's planned 403 becomes no-access;
  - `storedText`: a stored write is reported with the existing saved text, never as a reset;
  - `hadEntries` pinned (r45);
  - the message cleared where no-access is set;
  - `hideReadFailed` reads a `live` ref;
  - the labels relabelled.
- **Gate:** vitest 1520 / 1520 (+7). Mutations L-24 to L-32.

**Step 5a cycle 3** (`5e15b87b..f2e8fa8e`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-codex-c3.raw.md`). The run number, `storedText` and `live` all hold.
  - **WARNING:** a date read still pending when a planned retry answers 403 can restore the must-choose line beside no-access.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-reviewer-c3.md`). Every cycle-2 finding is resolved, and no behaviour defect was found.
  - **WARNING 1:** the stale-write exit's guard (`:480`) has no fact.
  - **NOTEs:**
    - two of the three message-clear sites are unpinned, and harmless;
    - after a stored save, a planned 403 on the re-read shows no saved line (by ruling);
    - (unproven) `live` can lag one render;
    - (unproven, older than the task) person A's recorded values may sit under person B, because the section is not keyed and `current` is not cleared on a change of person.

**The Orchestrator's ruling, R-5a-117 (cycle 4, small):**
- once the section is no-access, no read result may set a status message;
- a fact for the stale-write exit;
- Fable's NOTE 4 is proven first with a drawer-level fact. If it reproduces, `current`, `planned` and the form are cleared on a change of person, so nothing of A's ever shows under B. If not, the fact stays as a pin.
- **No action:** NOTEs 1-3.
- **In plain words:** this round seals the last odd overlaps, and checks whether one person's details could briefly show under another's name.

**Cycle 4 sent** (4 of 5).

**The TASK-15021 stack, Step 5a cycle 1** (`0bfad439..00d2c0d2`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15021-5a-codex-c1.raw.md`). It confirmed the Easter results for 1900, 1954, 2038 and 2285, distinct holidays, the cut-off, the rounding and the precedence.
  - **WARNING 1:** the whole-minute check reads only the window's duration, so 08:00:30–16:00:30 credits 8.00.
  - **WARNING 2:** `MonthNorm.ForDays` throws when a range ends on 9999-12-31.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15021-5a-reviewer-c1.md`). The calendar, the month norm and planned hours are correct against D9, R-D36 and R-D38, and every hand-worked value re-derives.
  - **Version correctness holds:** `OkVersionResolver.cs:35-36` clamps every date before April 2024 to OK24. The old list was therefore wrong for Store Bededag 2023, and the new one corrects it.
  - **WARNING 1:** test docstrings claim reds the mutations cannot produce. M-21 never reaches `SupplementWindowFrom`, and L-4's quoted value is wrong. The window fact has no mutation evidence.
  - **WARNING 2:** three docs go false at merge beyond the report's list:
    - DEP-001 (`:14`, `:25`: holidays vary by OK version);
    - `danish-agreements.md:57` (Grundlovsdag paid at 2.0 today);
    - QUAL-227 (`quality-finding-register.md:487`).
  - **NOTEs:**
    - 5 June 2028 is 2. Pinsedag, unpinned, and its supplement window still answers 12:00;
    - the supplement output for 5 June changes under the same marker, as planned;
    - the fraction is unbounded and an empty basis is not normalised (W2b's loader);
    - the -T pass's final amends were not re-run on Regression and DemoSeed;
    - some facts carry no mutation evidence;
    - `IsHoliday` rebuilds the year's list on each call.

**The Orchestrator's ruling, R-5a-118 (cycle 2):**
- **TASK-15021, src:**
  - both window endpoints must be on whole minutes;
  - `ForDays` must not step past `DateOnly.MaxValue`;
  - one doc sentence: the holiday wins over a supplement window.
- **TASK-15021-T, after it:**
  - pin both src fixes (endpoint seconds; a range ending 9999-12-31);
  - correct the docstrings to what the runs showed;
  - give the window fact a task-local mutation;
  - add a 2028 row (5 June is a holiday that year, June 2028 = 155.40 h);
  - re-run the whole gate at the final tip, reading the lock census.
- **The Orchestrator, at the stack's merge:**
  - ADR-043 provisional item 14 and D2 (R-D36);
  - DEP-001 (`:14`, `:25`);
  - a dated note at `danish-agreements.md:57`;
  - a partial-status note on QUAL-227;
  - ARCHITECTURE: `DanishCalendar` as the one holiday authority.
- **Carried to TASK-15030's brief (W2b):**
  - bound the fraction and normalise an empty basis in the loader;
  - `IsHoliday`'s per-call rebuild, recorded in the performance register if the per-day loops make it measurable;
  - `DayAllocation.cs:88`'s remark;
  - the manifest-freezing obligation (R-D36).
- **In plain words:** the calendar is right. This round closes two edge cases in rare inputs and makes the test notes say exactly what was proven.

**Cycle 2 sent** to TASK-15021's agent.

**TASK-15090 (5a c4) returned:** `79ef0969`. The report is saved as `.claude/plans/s150/reports/TASK-15090-c4-report.md`.
- **Fable's NOTE 4 reproduced:** fact r47 failed in all three states (403, 500, loading) before the fix. Person A's recorded values stayed under person B.
- **The fix:** a change of person clears `current`, the etag, `planned`, the flags, the form, must-choose, date-touched and the edit flags before B's read.
- **Also:**
  - the no-access guard on the date read;
  - r46 pins the stale-write exit.
- **Gate:** vitest 1525 / 1525 (+5). Mutations L-33 to L-35.

**Step 5a cycle 4** (`f2e8fa8e..79ef0969`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-codex-c4.raw.md`):
  - **WARNING 1:** a change of `today` alone, at midnight for the same person, also wipes HR's edits.
  - **WARNING 2:** A's pending retry survives the switch to B, so B cannot retry or save until A's request ends.
  - **NOTEs:**
    - the guard reads the render, not state;
    - r47 is section-level and checks neither B's values nor B's etag.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-reviewer-c4.md`). All three ruled items are resolved; nothing of A shows under B, and B cannot submit A's values or etag.
  - **WARNING 1:** the midnight reset, as Codex. The form blinks, and after a failed read the edit is lost without the reset line.
  - **NOTEs:**
    - the `edited.current` reset is unpinned;
    - (unproven) the guard can miss a 403 that has not rendered;
    - r47 is section-level, an adequate stand-in, so the deviation is accepted. `StrukturPanel.tsx` may make the path unreachable in the product;
    - waits outside `act`.
  - Fable recommended recording the midnight case rather than spending the last cycle.

**The Orchestrator's ruling, R-5a-119: cycle 5, the last under the cap.**
- **What it fixes:**
  - a ref holding the last `employeeId`: A's facts are cleared only on a real change of person, never at midnight;
  - a retry run number, bumped by a change of person, so A's pending retry releases nothing for B;
  - a fact for the `edited.current` reset;
  - a no-access ref set with every `setLoadState('noAccess')`;
  - r47 extended to B's values and B's etag on Save;
  - the waits wrapped in `act`.
- **Why the last cycle and not a record:** both WARNINGs are side effects this task itself introduced. Each fix reuses a pattern already in the file: the run number and a last-value ref. The owner prefers the complete fix.
- **The halt rule:** only a new BLOCKER at cycle 5's verification halts and goes to the owner.
- **In plain words:** the fix that stopped one person's details showing under another's name was slightly too eager. It also emptied the form at midnight, and let one person's pending retry block the next person. This last round narrows it to exactly "a different person".

**Cycle 5 sent** (5 of 5).

**The TASK-15021 stack, cycle 2 returned:**
- TASK-15021 `a022e9b6`:
  - both window endpoints must sit on whole minutes, `PlannedHours.cs:105-107`;
  - `ForDays` iterates day numbers, `MonthNorm.cs:51-52`;
  - a doc sentence: the holiday wins over a supplement window.
  - Gate: build 0 / 146, Unit 2106, DemoSeed 180, Regression 186.
- TASK-15021-T `7c5a8e4c`:
  - pins for both fixes;
  - docstrings that quote the runs;
  - L-7 for the window fact;
  - a 2028 row, where June 2028 is 155.40 h;
  - L-8 to L-12 for the facts that lacked mutation evidence.
  - Gate at the tip: build 0 / 146, Unit **2114**, DemoSeed 180, Regression 186. The lock census fact passed (21 / 3, read from its table).
- **The reports** are saved as `TASK-15021-c2-report.md` and `TASK-15021-T-c2-report.md`.

**Step 5a cycle 2** (`00d2c0d2..7c5a8e4c`):
- **Codex: APPROVED**, no findings (`.claude/reviews/S150-TASK-15021-5a-codex-c2.raw.md`).
- **Fable: APPROVED** (`.claude/reviews/S150-TASK-15021-5a-reviewer-c2.md`). All cycle-1 findings are resolved, except the docs, which are the Orchestrator's at merge. The 2028 values, the range ends and every quoted mutation figure re-derive.
  - **NOTEs:**
    - L-9's row and docstring list one red where the code implies two (`PlannedHoursTests.cs:25`);
    - the background gate run does not weaken the evidence;
    - two new facts carry no mutation run;
    - the lock census figure was read from the table.

**The Orchestrator's ruling, R-5a-120: no cycle 3.**
- **At the merge:** L-9's docstring line names its second red, as a merge item.
- **The two facts without a mutation run** assert literals and are not vacuous, so they are accepted.
- **The stack's merge order:** 5α now. The merge comes after CI-W1's repeat is green and TASK-15020 has merged (R-D37). The merge item lands with it, and so do the docs items from R-5a-118.
- **In plain words:** the holiday calendar and the two norm functions are approved by both reviewers. They wait only for wave 1's CI proof and the fingerprint task's merge.

**The TASK-15021 stack, Step 5α: PASS** (`.claude/reviews/S150-TASK-15021-5alpha-c1.md`).
- Each commit stays within its task's authorized files.
- SharedKernel stays pure: no csproj change, and the only static fields are two immutable `TimeOnly` constants. The rule engine stays pure.
- The trailers match each agent's model: Opus for `rule-engine`, Sonnet for `test-qa` (R-5a-113).
- GOLDEN-CHECK and the `DanishPublicHolidays` census are empty, and no marker or suppression was added.
- **The stack is ready to merge.** It waits for CI-W1's repeat to be green and for TASK-15020 to merge (R-D37).

**R-D39 (the Orchestrator's dispatch ruling, appended to TASK-15023 and TASK-15023-T):**
  - **Why the dependency exists:** you need `DanishCalendar`. The TASK-15021 stack is approved by both lenses, with 5α PASS, at `s150-15021` tip `7c5a8e4c`. It waits only for CI-W1's repeat to be green and for TASK-15020 to merge.
  - **Your base:** fast-forward your worktree branch to `s150-15021` (`git merge --ff-only s150-15021`; your worktree starts behind it). Report HEAD before and after. Your diff is judged against `7c5a8e4c`.
  - **The calendar's members as built** are exact in `.claude/plans/s150/reports/TASK-15021-report.md`: `DanishCalendar.IsHoliday(date)`, `IsWorkingDay(date)`, `HolidaysIn(year)`, `ComputeEasterSunday(year)`. `DayNorm.IsWeekday` is the weekend test.
  - **Your gate's baselines on this base:** Unit **2114**, DemoSeed **180**, Regression `Category!=Docker` **186**, build 0 / 146.
  - **At merge:** the TASK-15021 stack merges first, then the TASK-15023 stack (R-D31 puts 15023's stack before 15022's). Yours merges master first and re-runs its gate there.
  - **Unchanged:** no W2a task merges before CI-W1 is green.

**TASK-15023 dispatched** (`backend-infrastructure`, worktree), to fast-forward onto `s150-15021` (`7c5a8e4c`), under R-D30, R-D31, R-D33, R-D34 and R-D39. The brief is `dispatch/TASK-15023.md` (61 KB). TASK-15022 follows when an agent slot frees; it is built in parallel and merges after the 15023 stack (R-D31).

**TASK-15090 (5a c5) returned:** `43f887ff`. The report is saved as `.claude/plans/s150/reports/TASK-15090-c5-report.md`.
- **What it adds:**
  - a `loadedFor` ref, so a person's facts are cleared only when `employeeId` changes;
  - a retry run number, bumped by a change of person;
  - `noAccessRef`, set beside every `setLoadState('noAccess')`;
  - facts r49 to r53, including B's values and B's `If-Match` on Save (r51);
  - waits wrapped in `act`.
- **Gate:** vitest 1530 / 1530 (+5). Mutations L-36 to L-44. L-42 and L-43 survive alone and fail together (L-44): the two clears are redundant with each other, which is not a gap.

**Step 5a cycle 5, the last under the cap** (`79ef0969..43f887ff`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15090-5a-codex-c5.raw.md`). "No BLOCKER."
  - **WARNING 1:** at midnight, a successful automatic re-read for the same person replaces HR's unsaved entries without a line.
  - **WARNING 2:** a failed midnight re-read clears the allowed options, so the chosen regime is hidden from view, though still held.
- **Fable: APPROVED**, 0 / 0 / 4 (`.claude/reviews/S150-TASK-15090-5a-reviewer-c5.md`). Every ruled item is met.
  - Nothing of A shows under B, and B never sends A's values or etag.
  - A's late answers touch nothing of B.
  - The no-access ref mirrors the state at every write.
  - **NOTEs:**
    - at midnight a failed read plus a retry says "reset", even with no entries (the date moved);
    - the report overstates r50's edit-flag coverage;
    - (unproven) the ref's advantage over the render is not pinned;
    - carried: the silent midnight replacement predates this task, and the section-level person switch is untraced against the real drawer.
- **No new BLOCKER at cycle 5, so the halt rule does not fire.**

**The Orchestrator's ruling, R-5a-121: TASK-15090 merges after its 5α and the GATE.**
- **The midnight behaviour is registered, not fixed.** It is older than this task, the cap is reached, and it loses only unsaved entries, never stored data. One register row, **QUAL-BF-015** (Low), covers both of Codex's WARNINGs and Fable's NOTE 1. Its `shortcut(QUAL-BF-015):` marker is added at the effect in `HrFactsSection.tsx` as a merge item, comment only.
  - **Upgrade when:** the HR-facts editor is next changed, or a midnight edit loss is reported. The fix then is a check that keeps HR's entries across a same-person re-read, or says so.
- **The section-level person-switch facts** are accepted as the deviation (R-5a-117). Tracing whether the real drawer can switch person without remounting is carried to the next `ux` brief that touches `PersonDrawer`.
- **Recorded:** r50 proves that the form stays mounted and that the reset line appears through the date difference. It does not prove that the edit flags were kept.
- **In plain words:** the planned-change retry now keeps what HR typed, and the person-switch protections are complete. One rare midnight case, older than this work, is recorded for later instead of fixed past the review limit.

**TASK-15090 Step 5α: PASS** (`.claude/reviews/S150-TASK-15090-5alpha-c1.md`).
- Two files, both authorized.
- No new endpoint, string, marker or suppression.
- All five trailers are Sonnet 5.5 (R-5a-113).
- `forbidAsOf` is reset in the test setup.

**TASK-15090 merged:** `a7f0c2a9` on master, a `--no-ff` of `s150-15090` at `43f887ff`.
- **Merge items (R-5a-121):**
  - the `shortcut(QUAL-BF-015):` comment at the effect in `HrFactsSection.tsx`;
  - the register row **QUAL-BF-015** (Low): the midnight behaviour.
- **GATE on the merged tree:**
  - `tsc`, lint, `typecheck:e2e` and build each exit 0;
  - vitest 123 files, 1530 / 1530;
  - `check_docs.py`: all hard checks passed, including the new BF row's marker.
- **The worktree is removed,** its `node_modules` junction unlinked first.
- **Wave 1's fallout is closed.** TASK-15090 is not a W2a task, so wave rule 1 does not hold its merge. CI-W2a is its first CI run.

### CI-W1 — the repeat is GREEN (run `46969561638` on `954f4ca9`, completed about 22:25Z)

**Every job is green,** read by hand. The commit holds `e94ebd9a`, plus TASK-15015's merge `6139ecd3`, plus the docs fix `bc1408c1`.

| Job | Result |
|---|---|
| build-and-test | success |
| Documentation consistency | success: `check_docs` and `check_endpoint_contracts` "All hard checks passed"; the convention gate 153 typed, 7 declared body-less; the design-sync drift is advisory |
| E2E | 7 passed |
| Smoke | 10 / 10 |
| frontend-build | vitest 123 files, **1500 / 1500**: TASK-15015 in CI |
| secret scan, lizard | success |

**The trx counts:** Unit 2067 / 2067, DemoSeed 180 / 180, **Regression 3174 / 3174**. The name set is identical to the first run's (0 added, 0 gone). Nothing is not-executed.

**PIN-1 2 / 2, byte-identical:** both `DemoPayLinesPinTests` facts passed on the unchanged goldens.

**CI-W1 is GREEN.** Wave 1's gate is met (AC-1.4), so **W2a merges are open** (wave rule 1).

**The evidence PRs are closed unmerged,** each with its branch deleted (the plan's mechanism):
- **#79:** CI-W0;
- **#80-82:** CI-M0 A, B and C;
- **#83:** CI-W1.

No `ci/*` branch remains, locally or on the remote.

**TASK-15023 returned:** `86109beb` on `s150-15023`, on top of `7c5a8e4c`. The trailer is Opus 5.5, and `backend-infrastructure` runs on Opus. The report is saved as `.claude/plans/s150/reports/TASK-15023-report.md`.
- **The send check reads `DanishCalendar`.** A day counts as covered when `CustomaryDayPrecedence.Select` picks a whole paid `GIVEN_TO_ALL` custom of the day's in-force organisation and agreement (R-D30).
  - A day with no profile, or a record gap, stays uncovered and is refused by name, never a 500.
  - The table and its seeds are dropped from `init.sql` (54 lines).
- **The lock check:** no lock changes, and the census stays 21 / 3.
- **Gate:** build 0 / 146; Unit 2114; DemoSeed 180; Regression `Category!=Docker` 186; GOLDEN-CHECK empty.
- **Two `shortcut(pending)` markers, to register at merge:**
  - one dated-profile resolution per uncovered day (Low);
  - the customs read is not serialized with the customs writers (Low).
- **Found, not fixed:** `EmployeeProfileNotFoundException.cs:3-9`'s remark is stale (Low).
- **For the Orchestrator:** the `db-schema.md` sync; ADR-043 D9 `:467-470`, `:491`; `dates.ts:146-158` (R-D33).

**TASK-15020 merged:** `84ef9c74`, a `--no-ff` of `s150-15020` at `76d558f2`. The merge waited for CI-W1 green (R-D35).
- **R-D35's re-capture condition did not fire:** `git diff 65016c97 HEAD -- tools/StatsTid.DemoSeed src tests/StatsTid.Tests.DemoSeed` is empty. The literals stand and are frozen (Block G).
- **GATE on master:** build `--no-incremental` 0 errors / 146 warnings (the MSBuild summary); Unit 2067; **DemoSeed 182**, with the fingerprint green; Regression `Category!=Docker` 186.

**The TASK-15021 stack merged:** `c374084b`, a `--no-ff` of `s150-15021` at `7c5a8e4c`, after TASK-15020 (R-D37).
- **The merge items (R-5a-118, R-5a-120):**
  - ADR-043's provisional item 14, now the R-D36 default, and its D2 note;
  - DEP-001 (`:14`, `:25`): the calendar is keyed by date, never by OK version;
  - `danish-agreements.md:57`: a dated note, Grundlovsdag no longer paid as a holiday;
  - QUAL-227: partly met;
  - ARCHITECTURE: `DanishCalendar` is the one holiday authority;
  - `PlannedHoursTests.cs`: L-9's docstring names its second red.
- **GATE on the merged tree:**
  - build 0 / 146;
  - Unit **2114**;
  - DemoSeed **182**, with the fingerprint green beside the calendar;
  - Regression `Category!=Docker` 186;
  - `check_docs`, `check_endpoint_contracts` and `check_openapi_convention` exit 0;
  - the `DanishPublicHolidays` census is empty.
- **Both merged worktrees are removed.** None had a `node_modules` junction.

**Wave 2a so far:**
- TASK-15020, TASK-15021 and TASK-15021-T are merged.
- TASK-15023's stack is in its test pass (TASK-15023-T).
- TASK-15022 is dispatched next, from master, which now holds the calendar. Its stack merges after TASK-15023's (R-D31).

**R-D41 (the Orchestrator's dispatch ruling, appended to TASK-15022 and TASK-15022-T):**
  - **Your base** is local master at `94592f40` or later. It holds TASK-15020's `DrawFingerprintTests.cs` (`84ef9c74`) and the TASK-15021 stack (`c374084b`): `DanishCalendar`, `MonthNorm`, `PlannedHours`. Fast-forward if your worktree starts behind, and report HEAD before and after.
  - **The calendar's members, exactly:** `DanishCalendar.IsHoliday(date)`, `IsWorkingDay(date)`, `HolidaysIn(year)` (ordered, with names), `ComputeEasterSunday(year)`, `SupplementWindowFrom(date)`. `DayNorm.IsWeekday` is the weekend test. See `.claude/plans/s150/reports/TASK-15021-report.md`.
  - **Your gate's baselines on this base:** build 0 / 146; Unit **2114**; DemoSeed **182**, including the two `DrawFingerprintTests` facts, which **must stay green and byte-identical** (P-3, Block G); Regression `Category!=Docker` **186**.
  - **The fingerprint is your proof of no draw added.** If it turns red, a draw moved: fix the generator, never the test (it is frozen).
  - **TASK-15023** (the send check) is being built in parallel on its own branch. Its stack merges before yours (R-D31). At your merge, yours merges master first and re-runs its gate there.

**TASK-15022 dispatched** (`backend-infrastructure`, the DemoSeed task, worktree) from master `94592f40`, under R-D31, R-D32, R-D34 and R-D41. The brief is `dispatch/TASK-15022.md` (58 KB).

**TASK-15023-T returned:** `d4fc78ca` on TASK-15023's branch (Sonnet 5.5 trailer). The report is saved as `.claude/plans/s150/reports/TASK-15023-T-report.md`.
- **AC-2.21:** 20 Docker facts in `SendCheckCalendarTests`, all CI-pending. Each fact owns its organisation and employee, and every date was derived by hand.
  - **The baseline cases:**
    - 5 June 2026 empty: 422, naming the day;
    - a whole paid `GIVEN_TO_ALL` custom: 200;
    - the counts.
  - **24 December:**
    - with the custom: 200;
    - without it: 422;
    - each "never covered" case: closure, `FROM_TIME`, `HOURS`, `ON_REQUEST`, VOIDED, another agreement, another organisation, MAO-only.
  - **Transfers:** a mid-month transfer, both ways.
  - **Missing records:** no profile and a record gap each give 422, never 500.
  - **Holidays outside 2024-2026:** Juledag 2028 and Easter 2027.
  - **A by-id fact** on the `employee-approve` adapter.
- **The eight table helpers** are re-pointed at `DanishCalendar` through a shared `CalendarAssert`. No value moved.
- **The census of the 20 sending files:** none leans on the old table.
- **Mutations:** `15023-T_L-1` to `L-5`, as patches with `EXPECTED.md` in `.claude/plans/s150/mutations-w2a/`, for CI-M2. L-1 runs alone.
- **Gate:**
  - build 0 / 146;
  - Unit 2114;
  - DemoSeed 180;
  - Regression `Category!=Docker` 186;
  - GOLDEN-CHECK and the `src tools docker frontend` diff: empty.

**Step 5a cycle 1 of the TASK-15023 stack** (`7c5a8e4c..d4fc78ca`): Codex and Fable dispatched. This is legal rule logic.

**The TASK-15023 stack, Step 5a cycle 1** (`7c5a8e4c..d4fc78ca`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15023-5a-codex-c1.raw.md`). Production coverage, the payroll tie order, the exception redaction and the lock order check out. The dropped table has no reader left. All five patches apply.
  - **WARNING 1:** the closure fact's stated red condition is false. `paidMode` null already refuses.
  - **WARNING 2:** no fact discriminates the dated agreement, so a month-start agreement would pass all 20.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15023-5a-reviewer-c1.md`). No day where the send check and payroll disagree: the same resolver, the same exact organisation, the same ORDER BY, and VOIDED equal to payroll's ACTIVE filter. The new reads are plain pooled SELECTs, with no wait and no deadlock. Both shortcuts are acceptable Lows.
  - **WARNING 1:** `SendCheckCalendarTests.cs:48` still names the dropped table, against the report's claim. W2a's grep gate would print it.
  - **WARNING 2:** recurring and withdrawn customs are unpinned. A `ValidTo: null` or `RecurringDay: null` mutation leaves all 20 facts green.
  - **NOTEs:**
    - shortcut 2's real question is a sent month whose custom changes later; serializing alone closes nothing;
    - a stale sibling comment ("a transfer takes no `employee-` lock");
    - `EXPECTED.md`: L-1 also masks L-4, and its full red list is not frozen;
    - the demo load between the merges is to be read at CI-W2a;
    - docs going false: `db-schema.md`, ADR-043 D9 `:467-470` and `:491`, `dates.ts`, QUAL-222 and QUAL-227's text, and `EmployeeProfileNotFoundException.cs`'s remark.

**The Orchestrator's ruling, R-5a-122: cycle 2 goes to TASK-15023-T, the tests only.**
- **What it adds:**
  - the table name removed from the test;
  - the closure docstring corrected, with every "never covered" fact's stated red checked;
  - a mid-month HK→AC agreement-change fact, its negative, and a month-start mutation;
  - a recurring-custom fact and a withdrawn-custom fact, each with a mutation patch;
  - `EXPECTED.md` with L-4 masked by L-1, L-1's full red list frozen by census, and the new mutations.
- **The Orchestrator's merge items:**
  - **register the two shortcuts:**
    - QUAL-BF-016, one dated-profile resolution per uncovered day (Low);
    - QUAL-BF-017, the customs read not serialized, worded per Fable NOTE 1: the open question is a sent month whose custom changes later (Low);
  - reword the stale "a transfer takes no `employee-` lock" sentence;
  - correct `EmployeeProfileNotFoundException.cs:3-9`'s remark;
  - regenerate `db-schema.md`;
  - ADR-043 D9 (`:467-470`, `:491`);
  - `frontend/e2e/helpers/dates.ts:150-153` (R-D33);
  - QUAL-222 and QUAL-227 status notes.
- **The demo load** is read by name at CI-W2a (Fable NOTE 4).
- **In plain words:** the send check is right, and it agrees with payroll day for day. The tests get three more cases institutions really use: a recurring day off, a withdrawn one, and a mid-month agreement change.

**TASK-15023-T (5a c2) returned:** `d772d977` (tests only). The report is saved as `.claude/plans/s150/reports/TASK-15023-T-c2-report.md`.
- The table name is gone from the Regression tests.
- The closure docstring is corrected, and every "never covered" red is checked.
- **Four new Docker facts:**
  - a mid-month HK→AC agreement change, sent, and its negative (L-6);
  - a recurring (6, 5) custom (L-8);
  - a withdrawn custom (L-7).
- **`EXPECTED.md`:** L-1 masks L-2 to L-8, and its seven-fact red list is frozen. The patches are in `.claude/plans/s150/mutations-w2a/`.
- **Gate:** build 0 / 146; Unit 2114; DemoSeed 180; Regression 186. `SendCheckCalendarTests` now holds 24 Docker facts.
- **Codex c2: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15023-5a-codex-c2.raw.md`). Every ruled item checks out.
  - **WARNING:** `EXPECTED.md`'s census misses an indirect caller. The PIN-1 facts (`DemoPayLinesPinTests`) run the demo load through `DemoWorldPayRun`, so they go red under L-1. They also go red under L-8, because the demo's customs are recurring (`ConfigStageSeed.cs:61-67`).
  - Fable c2 is still running.

**TASK-15022 returned:** `3bf50b7d` on `s150-15022`, from `44b587e4`. The trailer is Opus 5.5. The report is saved as `.claude/plans/s150/reports/TASK-15022-report.md`, with the full one beside it.
- **The demo list:**
  - it delegates to `DanishCalendar`;
  - the work fill skips whole paid `GIVEN_TO_ALL` customs through one day rule (`CustomaryDayPrecedence.Select`, exact organisation);
  - the config stage is built before the work fill, drawing nothing.
- **A pure move pass** over the finished picks (`MoveOffDaysOff`), with a `MovedAbsences` log.
- **The moves equal trace N-B exactly:**
  - world 47: `0002`, `0004`, `0016` and `0030` move to 29 Dec;
  - world 45: `0021` and `0023` move to 8 Jun;
  - none wraps.
- **The full-scale world** moves 69 absences: 29 onto the demo's 15 May closure day, which is a working day.
- **The fingerprint stays green.**
- **The seed** is regenerated by the tool. The diff is exactly the three note blocks.
- **Gate:**
  - build 0 / 146; Unit 2114; Regression 186;
  - DemoSeed 177 / 182. The five expected reds are three `DanishHolidaysTests` matches, `ExtendBeyondTheSeededYears` and the legacy golden. TASK-15022-T's.
- **Found, not fixed** (carried to TASK-15045's brief):
  - `Program.cs:95` mislabels a move-pass failure;
  - current-culture date formatting at six lines of `DemoGenerator.cs`.

**R-D42 (the Orchestrator's dispatch ruling, appended to TASK-15022-T):**
  - **Your base:** TASK-15022's branch `s150-15022` at `3bf50b7d`, in its worktree (`C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-ac6053a286e4a6d00`). Do not create another worktree.
  - **The members as built:**
    - `DanishHolidays.DemoWorkdayRule(customs, orgId, agreementCode)`;
    - `DemoGenerator.MoveOffDaysOff(employeeId, year, month, picks, isDemoWorkday)`, which is pure and internal;
    - `DemoGenerator.MovedAbsences` (`IReadOnlyList<MovedAbsence>`, with `MovedAbsence(EmployeeId, AbsenceType, Before, After)`);
    - the failure: `InvalidOperationException`, prefixed `[move pass]`, naming the employee, the month and the date.
  - **The five expected DemoSeed reds at TASK-15022's tip, and what to do with each:**
    - the three `DanishHolidaysTests` "match" cases and `ExtendBeyondTheSeededYears` (11 becomes 10): re-point at "the generator's expected workdays equal the send check's" (DV-5, BC-15). The send check reads `DanishCalendar` and counts a whole paid `GIVEN_TO_ALL` custom as covered (TASK-15023);
    - `GoldenLegacyPinTests.NoOverrideConfig_Sql_IsByteIdenticalToPreChangeGolden`: re-capture `golden-legacy-smoke.sql` by running the generator, never by hand. **The diff must be exactly the three note blocks** (`:130-136`, `:152-158`, `:168-174`, R-D29, R-D32, R-D34 contradiction 7). Any other changed line is a STOP: report it and do not re-capture.
  - **AC-2.19 facts (Unit, local):**
    - `MovedAbsenceLogTests.Worlds47And45_EqualTraceNB`: world 47 has `0002` VACATION 26→29 Dec, `0004` SICK_DAY 25→29 Dec, `0016` VACATION 26→29 Dec and `0030` CARE_DAY 25→29 Dec; world 45 has `0021` SICK_DAY 5→8 Jun and `0023` VACATION 5→8 Jun. These are exactly six; check the absence types against trace N-B.
    - **The move pass's rules,** as pure facts on `MoveOffDaysOff`:
      - never lands on an original pick (M-18's fact, `MovePass_NeverLandsOnAnOriginalPick`);
      - never on a holiday, a whole paid custom, a weekend, the 1st or the last day;
      - wraps to the month's earliest free day;
      - fails by name when none is free.
    - **The work fill honours customs:** in world 47, no activity month holds generated work on 24 December.
    - **The fingerprint green, unedited** (`DrawFingerprintTests`, both worlds).
  - **Mutations:**
    - **M-17,** the move made inside the picking loop with an extra draw on a collision: both fingerprint facts red.
    - **M-18,** a moved-to day may equal an original pick: `MovePass_NeverLandsOnAnOriginalPick` red.
    - **Task-local `15022-T/L-<n>`** as you see fit, for example "`Fill` called without the rule" making the 24 December fact red. All are local (DemoSeed is not Docker), run by Block A's kind-N method.
  - **Also yours:** `tests/StatsTid.Tests.DemoSeed/AllocatedMonthTests.cs:11` and `:13` (stale citations; make them true now, BC-15).
  - **Not yours** (carried to TASK-15045's brief, W2c's DemoSeed task):
    - `Program.cs:95` relabels a move-pass failure as "disjointness";
    - the current-culture date formatting at `DemoGenerator.cs:78`, `:420`, `:564`, `:587-588`, `:690`, `:777`.
  - **Your gate's baselines on this base:** build 0 / 146; Unit 2114; DemoSeed 182 plus your facts, all green after the re-points and the re-capture; Regression `Category!=Docker` 186.

**TASK-15022-T dispatched** (`test-qa`) on TASK-15022's branch and worktree.

**The TASK-15023 stack, Step 5a cycle 2** (`d4fc78ca..d772d977`):
- **Codex: APPROVED-WITH-WARNINGS.**
  - **WARNING:** `EXPECTED.md`'s census missed PIN-1, which goes red by name under L-1 and L-8.
- **Fable: APPROVED** (`.claude/reviews/S150-TASK-15023-5a-reviewer-c2.md`). Every cycle-1 finding is resolved. The four new facts are correct by reading:
  - the agreement records are end-exclusive with no gap, and they discriminate both wrong alternatives (month start, live cache);
  - the withdrawn custom pins the end-exclusive boundary;
  - the recurring form passes every CHECK.
  - All eight patches apply singly at `d772d977`.
  - **NOTEs:**
    - the patches do not all stack (L-5 with L-6, L-2 with L-7, L-3 with L-6, L-3 with L-4);
    - an older docstring at `:121-122` names the wrong failure mode;
    - the closure fact's `Kind` mutation is equivalent while `customary_days_paid_mode_check` holds (unproven, no action).

**The Orchestrator's ruling, R-5a-123: no cycle 3.** Both lenses passed. Codex's WARNING concerns a record, not code.
- **`EXPECTED.md` corrected by the Orchestrator** (`63eaa138`):
  - the two PIN-1 facts are named reds of L-1 and L-8, read at CI-M2 by the "demo load failed" assertion text, because PIN-1 is already red by design there;
  - the stacking conflicts are listed;
  - **every patch is re-made on CI-W2's green sha** before CI-M2, because TASK-15051 and TASK-15054 edit `ApprovalEndpoints.cs` again.
- **The `:121-122` docstring** is corrected as a merge item.
- **The closure fact's equivalent mutant** is recorded, with no action.
- **Next:** 5α, then the merge with R-5a-122's merge items, then the GATE, including the local PostgreSQL step (`init.sql`, then `99-demo-seed.sql`).

**The TASK-15023 stack, Step 5α: PASS** (`.claude/reviews/S150-TASK-15023-5alpha-c1.md`).
- Each commit stays in its authorized files.
- The two `init.sql` hunks (8 + 54 lines) remove only the table, its comment and its seeds.
- No route or policy changes. The send check adds no SQL, and the test SQL is parameterized.
- The trailers match each agent's model.
- Exactly the two declared markers.
- GOLDEN-CHECK and the census are empty.

**The TASK-15023 stack merged:** `b35232aa`, a `--no-ff` of `s150-15023` at `d772d977`, after the TASK-15021 stack (R-D31).
- **The merge items:**
  - `shortcut(QUAL-BF-016)` and `shortcut(QUAL-BF-017)`, with their register rows (Low); BF-017 is worded per Fable c1 NOTE 1;
  - the SEC-062 paragraph made true: a transfer takes the subject's `employee-` lock;
  - `EmployeeProfileNotFoundException`'s remark made true: the resolver itself throws it for a record gap;
  - ADR-043 D9 notes (`:467-470`, `:491`);
  - `frontend/e2e/helpers/dates.ts` (R-D33);
  - QUAL-222 and QUAL-227 notes;
  - the `SendCheckCalendarTests` docstring (Fable c2 NOTE 2);
  - `docs/generated/db-schema.md` regenerated (73 tables).
- **GATE on the merged tree:**
  - **local PostgreSQL 16, a throwaway cluster:** `init.sql`, then `99-demo-seed.sql`, then `init.sql` again, each exit 0; the table is absent and 18 customs are seeded;
  - build 0 / 146;
  - Unit 2114, DemoSeed 182, Regression `Category!=Docker` 186;
  - `check_docs`, `check_endpoint_contracts` and `check_openapi_convention` exit 0;
  - `typecheck:e2e` 0;
  - the `danish_public_holidays` census over `src`, `docker`, Regression and `frontend/src` is empty.
- **The worktree is removed.**

**Wave 2a:** TASK-15020, the TASK-15021 stack and the TASK-15023 stack are merged. The TASK-15022 stack (TASK-15022-T running) merges last, then **CI-W2a**.

**TASK-15022-T returned:** `0c48eec1` on TASK-15022's branch (Sonnet 5.5 trailer). The report is saved as `.claude/plans/s150/reports/TASK-15022-T-report.md`.
- **AC-2.19:**
  - `MovedAbsenceLogTests.Worlds47And45_EqualTraceNB`: the six moves, exactly, with the manifest carrying the after dates;
  - `MovePassTests`: never onto an original pick (M-18), an earlier move blocks a later one, the wrap, fail by name, a closure day stays a working day, the day rule's exact organisation;
  - the 24 December / 5 June no-work fact.
- **`DanishHolidaysTests` re-pointed** at "the generator's expected workdays equal the send check's", with a 2023 Store Bededag row; `AllocatedMonthTests` extended to the pinned worlds.
- **The legacy golden** was re-captured through the generator. Its diff is exactly the three note blocks.
- **Mutations:**
  - M-17 (the redraw inside the picking loop): both fingerprints red;
  - M-18: red;
  - `15022-T/L-1` to `L-4`: each red.
- **Gate:**
  - build 0 / 146;
  - Unit 2114;
  - **DemoSeed 202** (182 + 20), including both fingerprints, unedited;
  - Regression 186;
  - GOLDEN-CHECK: the seed and the legacy golden only;
  - the source diff is empty.

**Step 5a cycle 1 of the TASK-15022 stack** (`44b587e4..0c48eec1`): Codex and Fable dispatched. The merge checklist marks no Codex lens for this stack (`PLAN-s150.md:466`); both run, as for every task this sprint.

**The TASK-15022 stack, Step 5a cycle 1** (`44b587e4..0c48eec1`):
- **Codex: APPROVED**, no findings (`.claude/reviews/S150-TASK-15022-5a-codex-c1.raw.md`).
  - No RNG draw is added, removed or reordered.
  - The move candidates and the wrap are right.
  - The day rule matches the merged send check.
  - The production caller supplies `Fill`'s rule.
  - The six moves equal trace N-B.
  - The seed and golden change only in the three blocks.
  - `DrawFingerprintTests.cs` is byte-identical.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15022-5a-reviewer-c1.md`).
  - **No random draw moved:** the move pass is pure, and the config stage holds no RNG.
  - **The day rule:** every demo organisation carries the same three agreement-unscoped customs, so no demo person can get a different answer.
  - **PIN-1 moves exactly as BC-1 plans:**
    - world 47: `0001` and `0003` lose 24 December's work; `0016` loses it too, and its vacation moves to 29 December;
    - world 45: only `0023`'s vacation moves to 8 June.
  - **The 69 full-scale moves are acceptable,** including onto the closure day.
  - **WARNING:** `SqlEmitter.cs:32`'s class remark says every section head explains "why it changes no pay". The customs section now says the opposite.
  - **NOTEs:**
    - the branch lacks the merged send check until master is merged in; a trial merge is clean;
    - `Fill`'s optional rule;
    - one redundant assertion in `MovePassTests`;
    - the demo load is CI-pending.

**The Orchestrator's ruling, R-5a-124: no cycle 2.**
- **The WARNING is one comment line.** The Orchestrator authorises and makes it at merge, in the same words as `ConfigStageSeed.cs:13-16`, which was rewritten under R-D32 for the same reason.
- **Carried to TASK-15045's brief (W2c):** make `Fill`'s rule required, alongside `Program.cs:95` and the culture formatting.
- **The redundant assertion** is recorded, with no action.
- **The merge** merges master in (wave rule 7) and runs the whole GATE on the merged tree, with the local PostgreSQL step, because the seed changed.
- **CI-W2a** reads the demo load and PIN-1's text by name.

**The TASK-15022 stack, Step 5α: PASS** (`.claude/reviews/S150-TASK-15022-5alpha-c1.md`).
- Each commit stays in its authorized files.
- `ConfigStageSeed.cs`, the csproj and `SqlEmitter.cs` change only comment and note lines.
- The seed and the legacy golden change only `--` lines in the three blocks.
- No code line references a random source; three comment lines mention it.
- The trailers match each agent's model.

**The TASK-15022 stack merged:** `c7d64063`, a `--no-ff` of `s150-15022` at `0c48eec1`, last in W2a (R-D31). Master was merged in by the merge itself.
- **The merge item (R-5a-124):** `SqlEmitter.cs`'s class remark made true.
- **GATE on the merged tree:**
  - **local PostgreSQL 16:** `init.sql` and `99-demo-seed.sql` each exit 0;
  - **build:** 0 / 146;
  - **tests:** Unit 2114, DemoSeed **202**, Regression `Category!=Docker` 186;
  - **docs:** `check_docs`, `check_endpoint_contracts` and `check_openapi_convention` exit 0;
  - **W2a's census** (`danish_public_holidays` over `src`, `docker`, `tools`, `tests` and `frontend/src`) is **empty**.
- **The worktree is removed.** Only the main checkout remains: the wave-end prune is done.

**Wave 2a is merged:** TASK-15020, the TASK-15021 stack, the TASK-15023 stack and the TASK-15022 stack. Next is **CI-W2a**.

### CI-W2a — pushed; the W2b briefs drafted while it runs

**CI-W2a pushed:** `ci/s150-w2a` at `e69e4012`, a draft PR, **#84**. The body's first line is "EVIDENCE ONLY — S150 checkpoint CI-W2a; never merge". One background watch is on it, and it is read by hand.
- **PIN-1 is red by design.** Its printed actual text must differ from the golden by exactly BC-1's moves:
  - world 47: `0016`'s vacation 26 → 29 December, and the 24 December work gone for `0001`, `0003` and `0016`;
  - world 45: `0023`'s vacation 5 → 8 June.
  - **Each changed line's cause is named (O-10).**
- **Every other suite green,** the demo load included (DV-1, Fable 15022 c1 NOTE).
- **AC-2.21:** `SendCheckCalendarTests`, 24 Docker facts, executed and green by name.

**The W2b briefs (TASK-15030, -T, 15031, -T) and TASK-15080's are being drafted** by the `planner`, by W2a's method.
- **The carried items are pasted in:**
  - R-D36 and R-5a-118's TASK-15030 items: the manifest freezes the window list, basis and fraction; the loader bounds the fraction and normalises an empty basis; `DayAllocation.cs:88`; `IsHoliday`'s per-call rebuild measured;
  - the marker move to `monthly-norm-v1`.
- **TASK-15080 is the independent oracle (P-4).** Its brief names the paths it may not read: CI output, the recorded PIN-1 texts, and the PIN-1 goldens.
- **No W2b task merges before CI-W2a is green.**

**The W2b briefs returned** from the `planner` (Opus 5.5). There are five: TASK-15030, -T, TASK-15031, -T and TASK-15080, 407 to 555 lines each, in `.claude/plans/s150/`. The report is saved verbatim as `.claude/plans/s150/reports/W2b-briefs-planner-report.md`.
- **The 28 earlier briefs** are byte-identical.
- **The anchor checks:** 96 in the plan, 34 in r3.1 and 6 in AGENTS.md.
- **No CI-W2a text is quoted.** TASK-15080's brief is guarded against payslip text.
- **The contradictions:**
  - mostly code lines moved since the plan;
  - the manifest already freezes the window list, the basis and the fraction (`PlanInputs.cs:256-263`, `:180`; G4 carries them), so TASK-15030 only reads them;
  - TASK-15030 keeps the core's one `MaxFlexBalance` read, and TASK-15031 removes it;
  - **a plan gap:** payroll sends the engine neither the frozen customs nor flex membership (`PeriodCalculationService.cs:5472-5489`, `:5383-5391`), and no W2b-W2d task does it;
  - **a W2c gap:** the 1:1 cash action has no spelling, and the profile writer accepts only `FORFEIT`.
- **The worked figures:** June 2025 = 148.00 h, closing +6.00 h. Today the engine gives 155.40 h and −1.40 h, plus 3 h at +50 % and 3 h at +100 %.

**The Orchestrator's dispatch rulings** on the planner's Q1, Q5 and Q6:
- **R-D43, payroll sends the engine the frozen customs, membership and the day-after value: TASK-15043's** (W2b planner Q1; brief contradiction 7).
  - **The gap:** payroll sends the engine neither the frozen customary days nor flex membership (`PeriodCalculationService.cs:5472-5489`, `:5383-5391`), and no W2b-W2d task was given the job.
  - **The ruling:** TASK-15043 (`payroll-integration`, W2c), which already rewrites payroll's flex settlement, adds them to the engine requests (the per-day customs list, each piece's resolved membership, the last piece's day-after value, and the membership timeline for the stretches). Its brief carries this.
  - **W2b builds the engine side as optional inputs.** Until TASK-15043 merges, master's payroll credits no customary day and treats everyone as on the scheme. That is safe, because no month is recorded outside tests in between (the `SPRINT-150.md:511` reasoning). CI-W2 reads PIN-1 after W2c.
  - **Rejected:** a fallout task inside W2b (another task and review), and TASK-15030 reaching into payroll's file (a cross-domain edit).
- **R-D44, the settings remark** (W2b planner Q5): TASK-15030 and TASK-15031 may each rewrite `AgreementRuleConfig.cs:83-90` ("Nothing reads them for pay yet"), comment lines only, for exactly the settings its change starts reading. The later-merging one merges master first and keeps the other's wording.
- **R-D45, TASK-15080's forbidden list as drafted** (W2b planner Q6): the whole sprint log, every CI output, the whole Orchestrator scratchpad except the folder its prompt names, `.claude/reviews/**`, the PIN-1 goldens, `PLAN-s150.md` and census A, and no test or service run on a demo world. Its report states each item it did not read.

**Sent to the `adjudicator`:** Q2 (how a part-day custom is credited), Q3 (when a minus-cap breach is measured) and Q4 (the 1:1 action: its spelling, the writer, validator and editor gap, or taking cut 2 now). TASK-15030 and TASK-15031 are dispatched after the ruling.

**TASK-15080 dispatched** (`test-qa`, worktree), the independent oracle. It works only in `scratchpad/oracle15080/`, with its brief copied there, under R-D45, and commits nothing.

**The W2b adjudication** (the `adjudicator`, Fable 5.2, `.claude/reviews/S150-W2b-adjudication-15030-15031.md`): RULED, with no owner questions. Every cited line was checked at `e0670d77`, and the planner's contradiction 8 is right in every part.

**The Orchestrator's dispatch ruling,** appended to TASK-15030, -T, 15031 and -T:
- **R-D46, the W2b adjudication: part-day customs, the minus-cap breach, and the 1:1 action** (W2b planner Q2, Q3, Q4 and contradiction 8). Ruled by the `adjudicator` (Fable 5.2) in `.claude/reviews/S150-W2b-adjudication-15030-15031.md`. **Its "What it binds" section, pasted verbatim below, is contract.** `<ruling id>` in it means R-D46. No owner questions.
  - **Ruling 1, part-day customs scale by the fraction:**
    - an `HOURS` custom is worth hours × fraction;
    - a `FROM_TIME` custom is worth the window minutes after the time × fraction ÷ 60;
    - both are rounded once, half to even;
    - a weekend or holiday gives 0 first; the window is read whatever the basis; the time is clamped to the window;
    - `FROM_TIME` on a working weekday with no window is refused by name;
    - one pure function beside `PlannedHours`, labelled provisional item 15.
  - **Ruling 2:** the minus-cap breach is read once, at the month-end cap test of the last stretch. An exit records its deficit, never a breach. Null means not measured.
  - **Ruling 3:** the spelling is `PAY_1_1`; the cap state stays `PAID_1_1`.
  - **Ruling 4:** the feature is completed in W2c (TASK-15040, 15041, 15042 and their passes). **Cut 2 is not taken.** This is recorded as **DV-12**.
  - **The Orchestrator's authorisation for TASK-15030:**
    - one new file under `src/SharedKernel/StatsTid.SharedKernel/Calendar/` for Ruling 1's function;
    - `DayAllocation.cs`'s remark at `:88`, comment lines only (R-5a-118's carry).
  - **The Orchestrator does at merge:**
    - ADR-043 provisional item 15 (replaced) and item 11 (appended);
    - the W2c ledger notes, carried into the W2c briefs when they are drafted.


**DV-12, a declared deviation from the plan (R-D46 Ruling 4):** the 1:1 cash action is completed in W2c, not cut.
- **The CHECK:** TASK-15040 (`IN ('FORFEIT', 'PAY_1_1')`).
- **The writer and validator:** TASK-15041.
- **The editor option:** TASK-15042 (`profileSettingsCopy.ts`).
- **The test passes:** each task's own.
- **The W2c brief notes** (`PLAN-s150.md:727-734`, the cut table `:1274`, TASK-15050 `:745`) are carried into the W2c briefs.
- **Why:** the plan built the pay branch, but no task let an institution choose it.

**Told, not asked** (the owner is told this in the session; the first two are labelled defaults, the third completes a planned feature):
> A part-day customary day is credited in proportion to a part-timer's fraction: on a 'from 12:00' day with a 4-hour afternoon, a half-timer gets 2 hours. No source decides this; it is a labelled default (provisional item 15) until an expert confirms it. The alternative gave a half-timer a whole day off from a half-day custom.

> A minus-cap breach is read once, at month end; a negative balance when someone leaves the flex scheme is recorded as the exit deficit, not also as a breach (provisional item 11).

> An institution can now choose 'pay 1:1' for flex above its cap in the profile editor. The plan had built the calculation but no way to switch it on; two existing W2c tasks gain the missing pieces. The alternative was to drop the option for now (cut 2).

**TASK-15030 dispatched** (`rule-engine`, worktree) from master `d4f4a50b`, under R-D43, R-D44 and R-D46. The brief is `dispatch/TASK-15030.md` (84 KB). Its merge waits for CI-W2a green.

### TASK-15080 — the independent oracle's figures (P-4, O-13)

**TASK-15080 returned** (`test-qa`; it commits nothing). The report is saved as `.claude/plans/s150/reports/TASK-15080-report.md`; its inputs and scripts are in this session's scratchpad, `oracle15080/`.
- **Independence:** it states, item by item, that it read no sprint log, CI output, review, PIN-1 golden, plan or census A, and ran no test or service.
- **Inputs:** two runs of the generator (seeds 47 and 45 at PIN-1's reference dates), written outside the repo. `git status` stayed clean.
- **The six APPROVED months** are exactly `0001`, `0003` and `0016` (December 2025) and `0018`, `0023` and `0028` (June 2026). Each person has one activity month, so the opening is `LEDGER_START` with 0.
- **The fraction is 1.000** (the profile edits are stamped after the months), with 37 h a week. Everyone is on the scheme throughout, with no exits.

**The figures (O-13), copied here before CI-W2 is pushed:**

| Person | Month, agreement / OK | Norm | Worked (entries) | Credited absence | Custom | Delta = closing | Cap |
|---|---|---|---|---|---|---|---|
| `0001` | Dec 2025, HK / OK24 | 155.40 | 140.00 (25) | CARE_DAY 29 Dec, 7.40 | 7.40 (24 Dec) | **−0.60** | `WITHIN_CAP`, 0.00 removed |
| `0003` | Dec 2025, AC / OK24 | 155.40 | 137.60 (25) | VACATION 10 Dec, 7.40 | 7.40 | **−3.00** | `WITHIN_CAP` |
| `0016` | Dec 2025, AC / OK24 | 155.40 | 124.00 (23) | VACATION 10, 22, 29 Dec, 22.20 | 7.40 | **−1.80** | `WITHIN_CAP` |
| `0018` | Jun 2026, PROSA / **OK26** *(corrected at c2, R-5a-125)* | 162.80 | 146.50 (27) | CARE_DAY 18 Jun, 7.40 | 7.40 (5 Jun) | **−1.50** | `WITHIN_CAP` |
| `0023` | Jun 2026, AC / OK26 | 162.80 | 147.10 (27) | VACATION 8 Jun, 7.40 | 7.40 | **−0.90** | `WITHIN_CAP` |
| `0028` | Jun 2026, AC / **OK26** *(corrected at c2, R-5a-125)* | 162.80 | 146.50 (26) | CARE_DAY 2 Jun, 7.40 | 7.40 | **−1.50** | `WITHIN_CAP` |

- **The month norms:** December 2025 has 23 weekdays, less 25 and 26 December, so 21 × 7.40. June 2026 has 22 weekdays and no holiday.
- **The stretches:** `2025-12-01..2026-01-01 ON` and `2026-06-01..2026-07-01 ON`.
- **What CI-W2's v1 text can check:**
  - the `NORMAL_HOURS` lines (entry counts and hours);
  - the `ABSENCE_CALC` lines (one line of 7.40 per absence; `0016` has three);
  - the opening (0, `LEDGER_START`) and the closings;
  - **no** `OVERTIME_*`, `MERARBEJDE`, supplement or `FLEX_PAYOUT` line.
- **What waits for CI-W4's v2 text:** the norm, the custom's credit, the cap state and the stretches. *(Corrected 2026-12-19, R-D114 W4-1, W4-5: the record stores no norm, so the v2 text prints the calculation answer's month norm as `result_norm`; the custom's credit is checked by arithmetic on the hand text in `PinOracleTests`; the cap state and the stretches are record columns.)*
- **Brief contradiction:** P-4 labels `0001` as AC. The manifest says HK (OK24), and `0018` is PROSA. The figures do not change.
- **Not checked:** quota balances. The credit is taken as min(stored, room), independent of quota supply; `0016`'s three vacation days are the one input that could clip.

**Step 5a cycle 1 on the figures:** Codex and Fable re-derive them from the manifests and the rules, under the same independence list. **The worktree is removed.**

**TASK-15080, Step 5a cycle 1** (re-derivation, under the same independence list):
- **Codex: APPROVED** (`.claude/reviews/S150-TASK-15080-5a-codex-c1.raw.md`). Its own derivation agrees on every figure: the six months, the norms, the custom credits, worked hours, absences, closings, the cap state and the stretches.
- **Fable: BLOCKED** (`.claude/reviews/S150-TASK-15080-5a-reviewer-c1.md`). Every hour figure is right; the OK version of two months is not.
  - **BLOCKER:** `0018` and `0028` (June 2026) are labelled OK24. The OK version comes from the date (`OkVersionResolver.cs:18-19`: OK26 from 2026-04-01), and payroll stamps the resolved version on every line (`PeriodCalculationService.cs:1368-1377`), so their 55 lines end in `|OK26`. The report copied the person's stored label.
  - **WARNING:** on a two-entry day the lists give the day's total "×2", not each entry's own hours. Each entry is its own pay line.
  - **NOTEs:**
    - no quota path can silently clip a credit;
    - independence holds;
    - "working days" means days worked in the per-person lists;
    - the CI-W2 split is right, but should add the OK version and the line counts.

**The Orchestrator's ruling, R-5a-125 (cycle 2):**
- **The fixes:**
  - correct both OK versions to OK26 and state the rule;
  - give each entry's own hours on two-entry days, derived from the manifests;
  - add each line's OK version and each person's line count to what CI-W2 can check;
  - reword "working days".
- **The agent's worktree had been removed** after it returned, so the resume failed. A fresh `test-qa` agent makes the cycle-2 corrections. It has the same independence list and no worktree: it reads the repo read-only and writes only `oracle15080`.
- **Lesson** (memory `agent-worktrees-fill-the-disk`): never remove an agent's worktree before its review cycles finish, even when it commits nothing.
- **In plain words:** the oracle's arithmetic is right. It named the agreement period wrongly for two June months. A checker relying on it would have flagged correct payslips as wrong. The corrected figures replace the table above once cycle 2 is verified.

**TASK-15080 (5a c2) returned,** from a fresh `test-qa` agent under the same independence list. The report is saved as `.claude/plans/s150/reports/TASK-15080-c2-report.md`.
- **The OK versions:** all three June 2026 months are OK26; all three December 2025 months are OK24.
- **Each entry's own hours** are listed, including every two-entry split.
- **Each line's OK version and each person's line count** are added.
- **No hour figure changed.**

**Step 5a cycle 2:**
- **Codex: APPROVED**, no findings (`.claude/reviews/S150-TASK-15080-5a-codex-c2.raw.md`).
  - Every entry, split, count and total matches the manifests.
  - The December lines carry OK24 and the June lines OK26.
  - The line counts 26/26/26/28/28/27 are right.
  - OK24 and OK26 settings are identical for these people.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15080-5a-reviewer-c2.md`). Both cycle-1 findings are resolved, and the central configs differ only in the `OkVersion` label.
  - **WARNING:** the report says CI-W2 can check each line's date. The v1 text prints the segment's range on every line (`PayLineCanonicaliser.cs:76-86`), not the day.
  - **NOTEs:**
    - the `:1371` citation is imprecise; the version reaches the line via `:4630-4631` and `:5232`;
    - the label formats;
    - the header `lines:` figures, 78 and 83;
    - the record's provenance, `LEDGER_START`;
    - (unproven) two June weeks hold 37.30 h of work under the weekly core still on master: `0018` 8-12 June and `0023` 22-26 June. They would print about 0.3 h overtime or `MERARBEJDE` today; CI-W2 shows whether wave 2 removed them.

**The Orchestrator's ruling, R-5a-126: no cycle 3.** The WARNING is wording, so the Orchestrator corrects the O-13 copy here.
- **The two OK cells** in the table above are corrected in place, marked R-5a-125.
- **The CI-W2 read-off,** per Fable c2, supersedes "What CI-W2's v1 text can check" above:
  - **per person:** the count of `NORMAL_HOURS` lines and their hour values, including the two-entry splits (60/40: 7.4 → 4.44 + 2.96, 6.5 → 3.9 + 2.6, 8 → 4.8 + 3.2), and their total:

    | Person | Lines | Total |
    |---|---|---|
    | `0001` | 25 | 140.00 |
    | `0003` | 25 | 137.60 |
    | `0016` | 23 | 124.00 |
    | `0018` | 27 | 146.50 |
    | `0023` | 27 | 147.10 |
    | `0028` | 26 | 146.50 |

  - **the `ABSENCE_CALC` lines,** by code and hours, 7.4 each:
    - `0001` one `CARE_DAY`;
    - `0003` one `VACATION`;
    - `0016` three `VACATION`;
    - `0018` one `CARE_DAY`;
    - `0023` one `VACATION`;
    - `0028` one `CARE_DAY`;
  - **each line's OK version:** OK24 for the December people, OK26 for the June people;
  - **each person's line count:** 26 / 26 / 26 / 28 / 28 / 27;
  - **the header `lines:` figures:** 78 (world 47) and 83 (world 45);
  - **each record:** opening 0 with provenance `LEDGER_START`, and closing −0.6 / −3 / −1.8 / −1.5 / −0.9 / −1.5 (printed without trailing zeros);
  - **no** `OVERTIME_*`, `MERARBEJDE`, supplement or `FLEX_PAYOUT` line, especially for `0018`'s 8-12 June and `0023`'s 22-26 June.
  - **Every line is dated with the segment's range.** The moved dates are checked indirectly: `0016` shows three vacation lines only because 29 December is credited, and no worked line exists for 24 December or 5 June.
- **TASK-15080 is DONE:** report only, nothing committed.

### TASK-15030 — the monthly core (rule-engine, W2b)

**TASK-15030 returned:** two commits on `s150-15030`, from master `10964ad6`:
- `ae6127fd`, the change;
- `eb7cfb7a`, three remarks made exact (comments only).

The harness named the branch `worktree-agent-a0bace71e2038bdc9`. The trailer is Opus 5.5, and `rule-engine` runs on Opus. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15030-report.md`.

**In plain language: the engine now judges a month as a month.** Before, it cut the month into Monday-to-Sunday weeks, paid overtime above 37 h and 40 h each week, and kept the same hours in flex too.
- **The norm** is 7.4 h for each working day of the calendar month, times the person's fraction. A public holiday on a weekday (a *søgnehelligdag*) lowers it.
- **Every hour above the norm is flex,** hour for hour, for every agreement.
- **No overtime, merarbejde or supplement line is made any more.** Ordered hours earn nothing extra until stage 2 records who ordered what. That is a named interim limit, not an oversight.
- **A paid absence day is credited what the day was worth, never more.** The pay line and the flex credit read the same figure, so payroll pays what flex credits.
- **A paid customary day given to everyone** is credited automatically, as the day's first claim on its hours. A part day is scaled by the fraction (R-D46).
- **A day off the flex scheme** keeps its pay lines and adds nothing to flex.
- **ADR-043's worked example now comes out right.** An HK full-timer in June 2025 worked 154.00 h against a norm of 148.00 h and closes at **+6.00 h**, with no overtime line. The weekly core said norm 155.40 h, flex −1.40 h, plus 6 h of weekly overtime.
- **The marker is `monthly-norm-v1`.** A month recorded under the weekly arithmetic is refused on replay by name, instead of being recomputed silently.

**Declared deviations,** all accepted under R-D47 below:
- customs are one flat list per request, looked up by date;
- `OvertimeRule.SettleWeek` and `SupplementRule.CalculateSupplements` are deleted, because ADR-043 retires both in stage 1;
- the day functions refuse with `AgreementConfigRefusedException`, and the timeline route answers 400;
- the customs list is validated at the request boundary;
- the fraction is bounded in the core.

**Its gate,** on `ae6127fd`; `eb7cfb7a` changes comments only:
- **build:** 0 errors, 146 warnings, the same as the baseline;
- **DemoSeed:** 202/202;
- **Unit:** 2087/2114;
- **Regression `Category!=Docker`:** 179/186;
- **lock census:** 21 / 3;
- **GOLDEN-CHECK:** prints nothing;
- **no test file and nothing under `docs/` changed.**

**The 34 failing tests are expected.** Each one pinned the weekly world: a weekly overtime, merarbejde or supplement line, or the old marker. The report lists every one by name:
- **Unit (27):**
  - 2 marker facts;
  - 8 `SupplementRuleTests`;
  - 17 overtime or merarbejde facts, in `OvertimeRuleTests`, `WeeklyTimelineCoreTests`, `LegacyDispatchOnCoreTests` and `WeeklyPipelineOnCoreTests`.
- **Regression (7):** in `RegressionTests` and `OkVersionRuntimeRegressionTests`.

Nine `WeeklyTimelineCoreTests` facts fail at their first overtime assertion, so their later assertions have not run. TASK-15030-T must judge those as well.

**The spec values:** a scratch program checked 81 hand-worked values through the public entry points, and all 81 pass. That is evidence, not a test. TASK-15030-T pins the values from the spec, not from these outputs.

**`IsHoliday`, measured:**
- it is about 45 % of the core's time, about 5 to 6.5 µs per employee-month;
- one call costs 242 ns and allocates 640 B, against 4.2 ns for a precomputed lookup;
- **the verdict:** measurable, but small against one HTTP round trip per month.

It goes to the performance register at the stack's merge.

**Two shortcuts,** commented `shortcut(pending)`, registered by the Orchestrator at the merge:
- **`WeeklyTimelineCore.cs:232-233` (Medium):** an hour a leader ordered or accepted counts as flex like any other, with no +50 % and no overtime account. **Trigger:** stage 2 records decided hours (ADR-043 D3, D4, D8).
- **`AbsenceRule.cs:273-275` (Low):** working on a paid custom earns no more than an ordinary day. **Trigger:** the expert answers provisional item 15.

**Found, not fixed** (each is routed; none is TASK-15030's own file):
1. **The Skema screen and the payslip now disagree on a weekday søgnehelligdag.** The screen's norm still subtracts no holiday. The remarks at `DailyNormCalculator.cs:35` and `:197` say the two "agree to the cent", which is now false. **To TASK-15050 (W2c).**
2. **Payroll still runs the weekly-settlement machinery (F1)** that the engine no longer needs. That covers:
   - the context-day reads;
   - the wait for the prior month's approval;
   - the mid-week refusal (QUAL-209);
   - the `PRIOR_MONTH_REOPENED` worklist rows.

   ADR-043 retires these in stage 1. Until then, such a row flags a dependency that no longer exists; it does not block. **15 remarks are now false,** across `PeriodCalculationService`, `HrBackdateWorklistRepository`, `WeeklyContext`, `PlanInputs`, `SplitBehavior` and others. **To W3** (TASK-15070, 15071 and 15076).
3. **`AgreementConfigRepository.cs:734`:** the reason it gives for `HasOvertime` and `HasMerarbejde` is now false, because the engine reads neither. **To TASK-15071 / 15072.**
4. **A clock-time custom on a weekday with no office-hours window will refuse the month** once TASK-15043 sends customs. The customs editor does not check windows, and a later profile edit can remove one. **To TASK-15051's RQ-g, both directions.**
5. **`IsHoliday`'s per-call rebuild:** to the performance register (above).

**R-D47, the Orchestrator's ruling at TASK-15030-T's dispatch.** It is appended to `TASK-15030-T.md` and to the dispatch copy.
- **The base:** TASK-15030-T builds on TASK-15030's branch, in its worktree.
- **The deviations are pinned:** every refusal sentence by name, and every route's answer (400, never 500).
- **Each of the 34 failing tests is re-pinned or retired, with its reason.**
  - **Re-pinned** to stage 1's truth: no such line, and flex carries the hours.
  - **Retired** only where its premise, weekly settlement, is gone.
  - **Each carries a label,** `// S150 TASK-15030-T: re-pinned (…)` or `retired (…)`, and every new expected value is hand-derived in its docstring.
- **Not TASK-15030-T's:** the shortcuts, the 15 remarks, `DailyNormCalculator`, `AgreementConfigRepository.cs:734` and the `IsHoliday` measurement. The Orchestrator routes each of them.

**TASK-15030-T dispatched** (`test-qa`) on `s150-15030` at `eb7cfb7a`, in TASK-15030's worktree, under R-D43, R-D46 and R-D47. The brief is `dispatch/TASK-15030-T.md`. The stack's Step 5a (Codex and Fable) follows its return.

### CI-W2a — the read-off (run `46997992576` on `e69e4012`, completed 01:33:29Z): GREEN as planned

**In plain words:** wave 2a changed the demo data on purpose. The demo no longer has people working on 24 December, and two vacations that fell on days that are no longer holidays moved to the next working day.
- This run proves that those moves, and nothing else, changed the demo payslips.
- It records the exact text, so the next run (CI-W2, with the new monthly core) can be read against it, and against TASK-15080's hand figures.

Everything was read by hand from the trx files and job logs, not from the job colours.

| Job | Result |
|---|---|
| build-and-test | **failure, by design:** only PIN-1's two facts (below) |
| E2E | 7 passed |
| Smoke | 10 / 10 |
| frontend-build | vitest 123 files, 1530 / 1530 |
| Documentation consistency, secret scan, lizard | success |

| Suite | Result | Against CI-W1 (by name) |
|---|---|---|
| Unit | 2114 / 2114 | +57 W2a facts (`DanishCalendarTests` 27, `MonthNormTests` 14, `PlannedHoursTests` 14, `SupplementRuleTests` 2); the 10 deleted `DanishPublicHolidaysTests` gone (W2a deleted the class) |
| DemoSeed | 202 / 202 | +29 (`AllocatedMonthTests` 10, `DanishHolidaysTests` 7, `MovePassTests` 7, `MovedAbsenceLogTests` 3, `DrawFingerprintTests` 2); 7 gone, renamed or retired in W2a with the seeded-holiday table |
| Regression | **3196 / 3198**, the two failures PIN-1's | **+24, exactly `SendCheckCalendarTests`**, all Passed; nothing gone |

Every suite executed everything; nothing is not-executed.

**AC-2.21, the 24 send-check facts, all Passed by name.** They include:
- `June5_EmptyWithNoCustom_Refused_NamingTheDay`;
- `June5_EmptyWithWholePaidGivenToAllCustom_Sent`;
- `December24_EmptyWithoutCustom_Refused_NamingOnly24December`;
- the eight `December24_…_NotCovered` variants: another organisation, another agreement, on request, part day by hours, part day from a time, voided, withdrawn, stored only on the parent organisation, and closure;
- `EasterHolidays2027_EmptyDays_Sent`;
- `HolidayOutside2024To2026_Juledag2028_EmptyDay_Sent`;
- the agreement-change and transfer pairs;
- `RecordGap_Refused422_NamingTheDay_NotAServerError`;
- `NoProfileForTheDay_Refused422_NamingTheDay`.

**The demo load is green.** PIN-1 runs it (`DemoWorldPayRun`).
- Both facts failed only at the golden comparison, past every load check: 3 approved months planned, 3 loaded, 0 outcome failures, non-vacuity held.
- **The headers read:** `manifestApprovedMonths: 3`, `loaderPeriodsApproved: 3`, `monthsCalculated: 3`.

**PIN-1's printed text against the golden: exactly BC-1's moves (O-10).** The actual text is saved as `.claude/plans/s150/ci-w2a/pin1-demo-2026-01-15.actual.txt` and `pin1-demo-2026-07-15.actual.txt`; CI-W2 diffs against them.

| World | Person | Lines gone | Closing, golden → actual | Cause |
|---|---|---|---|---|
| 47 (Dec 2025) | `0001` | `NORMAL_HOURS` 2.96 + 4.44 | −15.4 → −22.8 (−7.40) | 24 December's 7.4 h of work, a 60/40 split, no longer generated |
| 47 | `0003` | `NORMAL_HOURS` 8 | −17.2 → −25.2 (−8.00) | 24 December's 8 h of work no longer generated |
| 47 | `0016` | `NORMAL_HOURS` 2.96 + 4.44, and 6.5 | −10.1 → −24 (−13.90) | 24 December's 7.4 h of work gone, and 29 December's 6.5 h of work replaced by the vacation moved from 26 December |
| 45 (Jun 2026) | `0023` | `NORMAL_HOURS` 7.4 | −0.9 → −8.3 (−7.40) | the vacation moved from 5 to 8 June, so 8 June's 7.4 h of work is replaced |

- **The header line counts:**
  - world 47: 84 → 78, which is −2 for `0001`, −1 for `0003` and −3 for `0016`;
  - world 45: 86 → 85.
- **Every closing moved by exactly the lost worked hours.** The weekly core still on master credits the same absence in both places, so no norm or credit changed.
  - `0016` still has three `VACATION` lines; the moved one is now on 29 December.
- **These match** TASK-15022's report (`0016` 19 → 17 work days, "24 Dec gone, 29 Dec now vacation") and TASK-15022-T's pinned moves.
- **No other line changed:** no OK version, wage type, rule id, other person or other record.

**Closed:** evidence PR #84 is closed unmerged, and the branch `ci/s150-w2a` is deleted.

**The gate for W2b's merges is now open:** "W2a merged, CI-W2a read".

**TASK-15030-T returned:** `eccbcd5f` on `s150-15030`, from `eb7cfb7a`; 24 files, all under `tests/`. The trailer is Sonnet 5.5, the agent's own (R-5a-113). The report is saved verbatim as `.claude/plans/s150/reports/TASK-15030-T-report.md`.

**In plain words:** the monthly core is now pinned by tests whose expected values were worked out by hand from the rules, not copied from what the code printed.
- **ADR-043's example** closes at +6.00 h, with no overtime, merarbejde or supplement line.
- **A sick day on a holiday** credits nothing.
- **Office hours** credit the window × the fraction. A half-timer with a 7.5 h window gets 3.75 h.
- **A paid customary day** is credited first, and an absence under it is clipped to 0. A part day is scaled by the fraction, exactly per R-D46's figures.
- **An on-request custom** credits nothing (M-43).
- **A closure day** still debits the norm.
- **Days off the flex scheme** keep their pay lines but change no flex figure.
- **A month recorded under the old marker** is refused by name.

**Its gate** at `eccbcd5f`:
- **build:** 0 errors, 146 warnings;
- **Unit:** 2161/2161, which is 2114 − 3 retired + 50 added;
- **DemoSeed:** 202/202;
- **Regression `Category!=Docker`:** 205/205, which is 186 + 19 (`MonthlyCoreRouteTests`), with the 7 failing facts re-pinned in place;
- **lock census:** 21 / 3;
- **GOLDEN-CHECK:** prints nothing;
- **`src`, `tools`, `docker` and `frontend`** are untouched.

Every F fact was run on master and failed there, each failure quoted.

**The 34 weekly facts:**
- **31 re-pinned** to "no such line, and flex carries the hours". Their later assertions, which had never run, were judged and added.
- **3 retired,** each with its reason:
  - Store Bededag 2023's holiday supplement; the calendar half is already pinned by `DanishCalendarTests`;
  - a week crossing a month end;
  - a week crossing the OK boundary.
- **21 renamed** so that no name claims an overtime line.
- **Three Regression facts that had gone vacuous** (comparing two empty line lists) gained flex-delta pins.

**The mutations,** run on Unit in a detached worktree:
- **M-43** turns red only `FrozenOnRequestCustom_CreditsNothing`.
- **15030-T/L-1 … L-7** each turn red their named facts. Each failure is quoted in the report.

**The marker census:**
- 14 code literals and 8 doc lines moved to `monthly-norm-v1`;
- 1 history line kept;
- the new RP8c (Docker) pins the v4 → v1 refusal.

**Found, not fixed:** about 15 Docker facts on the real engine still pin weekly overtime or merarbejde, and will be red at CI. They are in `WeeklyPayrollTests`, `SplitMonthPayrollTests`, `SplitMonthHostTests` and `PayrollHostRealEngineTests`. The agent did not edit them: it cannot run Docker, and their flex and export figures also move.

**R-D48, the Orchestrator's ruling: those Docker facts are TASK-15030-T's.**
- **R-D47's gap:** the plan row gives TASK-15030-T "the weekly core's tests", with no Docker exception. R-D47's "34" counted only the failures visible without Docker. The omission was the Orchestrator's.
- **Left alone,** CI-W2 goes red on them, at the cost of a fix cycle and a second run of about 2 h 20 min.
- **The census, done with the Step 5a cycle 1 findings,** covers every Docker fact whose asserted value depends on any of:
  - the engine's overtime, merarbejde or supplement lines, or their wage types;
  - the weekly norm or a week's settlement;
  - a flex, payout or export figure that the monthly core now computes differently.
- **Each value is hand-derived** at this stack's tip. W2c's test passes re-pin what W2c changes.
- **A fact is retired only where weekly settlement was its whole premise.**
- **Each re-pinned fact is listed by name** for CI-W2's read-off.
- **Both reviewers do an independent census,** to compare with the agent's 15.
- R-D48 is appended to `TASK-15030-T.md` and its dispatch copy.

**Step 5a cycle 1 dispatched** on `eccbcd5f`:
- **Codex:** `.claude/reviews/S150-TASK-15030-5a-codex-c1.raw.md`;
- **Fable** (`reviewer`).

**The TASK-15030 stack, Step 5a cycle 1** (`eccbcd5f`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15030-5a-codex-c1.raw.md`);
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15030-5a-reviewer-c1.md`).

**In plain words:** both reviewers re-derived the monthly core by hand and found no wrong figure.
- June 2025 gives a 148.00 norm and closes at +6.00.
- R-D46's part-day values are all right.
- Credits never exceed what a day was worth.
- No caller of the deleted methods remains, and refusals answer 400.

What they found is in the tests, not the engine.

**Codex:**
- **WARNING 1, the R-D48 census:** 14 Docker facts to re-pin, each with its new value. One of them, `TransferPayrollNormTests.cs:75`, is missing from the agent's list. WP11 and RP-B1 stay green.
- **WARNING 2:** the retired Store Bededag 2023 fact should be re-pinned. Its premise was how a holiday is treated, not weekly settlement.

**Fable:**
- **WARNING 1, the census:** 13 facts, the same as Codex's less `TransferPayrollNormTests`, which Fable judged "norm row only".
  - The Orchestrator read `:99`: it asserts `SLS_0210` present, so Codex is right.
  - Three of the facts (QP1, QA1, WP5) carry a guarantee that is still true and needs a surviving line to carry it.
- **WARNING 2:** a retirement dropped a guarantee that is still true: each day's norm comes from its own piece's configuration. A month cannot cross an OK version, but dated configurations and local profiles do change mid-month.
  - Nothing local would catch a mutant that judged a whole month by the first piece's configuration.
  - HK, June 2026, 37 h then 35 h from the 15th: the right norm is 158.00; the mutant gives 162.80.
- **NOTE 1:** docs that go false at merge: `danish-agreements.md:59` and `:84-86`, ADR-016 D10, the marker example values in two src remarks, and QUAL-216/217/284.
- **NOTE 2:** a third interim limit is not labelled: no § 13 supplement for ordered evening, weekend or holiday work until stage 2.
- **NOTE 3 (unproven):** a customs entry that no evaluated day reads is never validated.
- **NOTE 4:** the worked example's docstring should say +6.00 is the stage-1 figure.

**R-5a-127, the Orchestrator's ruling: cycle 2 to TASK-15030-T.** The engine is unchanged.
1. **Re-pin the 14 Docker facts,** the union of both censuses. Every value is hand-derived; retire none whole. Each surviving guarantee moves to a line that still exists:
   - each segment under its own position's or agreement's wage types;
   - each surplus hour in exactly one month;
   - the context piece and OK-version half;
   - transfer invariance.
2. **Re-pin Store Bededag 2023:** no supplement, norm 0, +7.40 flex.
3. **Add the per-day configuration fact** (158.00, with sick days crediting 7.40 and 7.00) and its mutation, L-8. Correct the retirement note.
4. **Add the stage-1 sentence** to the worked example's docstring.
5. **Re-run the gate,** and list the 14 Docker facts by name for CI-W2.

**Routed by the Orchestrator:**
- **At this stack's merge:**
  - NOTE 1's docs;
  - NOTE 2, as one `shortcut(pending)` comment line at `SupplementRule.cs`, registered with the other two shortcuts.
- **To W3's remark sweep:** the marker example values at `PeriodCalculationService.cs:729` and `PlanInputs.cs:82`.
- **To TASK-15043's brief (W2c):** NOTE 3, validating the customs list's vocabulary up front.
- **To TASK-15031-T's brief:** WP11 and `FlexCapCrossingTests` turn red when TASK-15031 removes the `MaxFlexBalance` read.

**Cycle 2 dispatched:** TASK-15030-T resumed, with the ruling at `rulings/r5a127.md`.

**TASK-15030-T (5a c2) returned:** `2c7db3d8` and the tip `11014bb6`; 8 test files, +336 / −117. The trailer is Sonnet 5.5. The report is saved as `.claude/plans/s150/reports/TASK-15030-T-c2-report.md`.

**R-5a-127, item by item:**
1. **The 14 Docker facts are re-pinned,** hand-derived and CI-pending. Each derivation agrees with both reviews' figures.
   - **The surviving guarantees** sit on lines that still exist:
     - QA1 and QP1: `NORMAL_HOURS` sums per agreement or position wage type: 77.00 for 1-15 March and 91.80 for 16-31 March;
     - WP3: each month's surplus derived from the seed, with the sum 34.80;
     - `TransferPayrollNormTests`: 164.80 normal hours each, and equal totals per wage type.
   - **WP5:** April's norm is 140.60 and flex +24.00. The OK26-key half is weaker: no April line is an overtime line any more. It now pins that every April `NORMAL_HOURS` line carries the OK26 mapping's code.
   - **WP11 and RP-B1 are untouched.**
   - **CI-W2 reads these 14 by their new names,** which are listed in the report.
2. **Store Bededag 2023 is re-pinned,** with no supplement, norm 0 and +7.40 flex.
3. **The per-day configuration fact is added** (norm 158.00; credits 7.40 and 7.00). Mutation L-8 turns red only that fact: `Expected: 158,00 Actual: 162,80`. The retirement note is corrected.
4. **The stage-1 sentence is added** to the worked example's docstring.
5. **The gate:**
   - build: 0 errors, 146 warnings;
   - Unit: 2163/2163;
   - DemoSeed: 202/202;
   - Regression `Category!=Docker`: 205/205;
   - lock census: 21 / 3;
   - GOLDEN-CHECK and the `src` diff print nothing.

**Step 5a cycle 2 dispatched** on `11014bb6`:
- **Codex:** `.claude/reviews/S150-TASK-15030-5a-codex-c2.raw.md`;
- **Fable:** the cycle-1 reviewer, resumed.

**The TASK-15030 stack, Step 5a cycle 2** (`11014bb6`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15030-5a-codex-c2.raw.md`);
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15030-5a-reviewer-c2.md`).

**Both lenses re-derived every new figure and confirm every R-5a-127 item:**
- the 14 Docker facts;
- Store Bededag 2023;
- the per-day configuration fact, which fails under L-8 (162.80 / 7.40);
- the stage-1 sentence;
- tests-only scope.

The guarantees are carried, and each can still fail:
- **QA1 and QP1:** a mutation keying the whole month on the first segment trips the exact list.
- **WP5:** the new `SLS_0110` pin catches a key taken from the OK24 context piece.

**The one WARNING, from both lenses: "red conditions" paragraphs that are no longer true.**
- **In plain words:** each Docker test's comment lists the deliberate bugs (mutations) it catches. The test bodies no longer assert overtime lines, but seven of these comments still promise to catch bugs that only showed up in overtime lines:
  - six `WeeklyPayrollTests` facts;
  - the October `PayrollHostRealEngineTests` fact.
- **The case that matters, MD-52:** a leaver's cutoff always null. WP4 now asserts no line and +4.80, which a stayer also gets, so nothing end to end checks payroll's derived cutoff any more, while the comment says it does.

**The NOTEs:**
- **Fable NOTE 1:** WP5 renames the OK24 wage code by an `UPDATE` without asserting that a row changed.
- **Fable NOTE 2:** Fable's own cycle-1 census missed `TransferPayrollNormTests`.

**R-5a-128, the Orchestrator's ruling: cycle 3 to TASK-15030-T,** tests only and narrow (`rulings/r5a128.md`).
1. **Make each paragraph true.** For every cited mutation, say whether it still reaches the fact and through which assertion. The history stays, marked as no longer reached.
2. **The leaver's cutoff, end to end.** Find whether any fact still observes payroll's derived cutoff under the monthly core.
   - **If none does,** try a mid-month-leaver fact: the case where the cutoff can still change a figure, because only employed days count toward the norm.
   - **First check** whether the core bounds the norm by the employment window independently of the cutoff, and say what follows.
3. **WP5** asserts that its `UPDATE` changed exactly one row.
4. **The gate again.**

**Cycle 3 dispatched:** TASK-15030-T resumed.

**TASK-15030-T (5a c3) returned:** `01c6c086`, tests only (`WeeklyPayrollTests.cs`, `PayrollHostRealEngineTests.cs`). The report is saved as `.claude/plans/s150/reports/TASK-15030-T-c3-report.md`.
- **The red-condition paragraphs** now say which S145 mutations still reach each fact, and through which assertion:
  - MD-20 via WP5's 30-31 March entries;
  - MD-41 via WP6 and WP7's flex (162.80 / −22.80 under it);
  - MD-42 and MD-21 via the October host fact.

  They also say which mutations no longer reach a fact, and why. The old claims are kept and marked.
- **The leaver's cutoff:** EE2 (`EmploymentEdgesTimelineTests`) observes payroll's derived cutoff at the request, and MD-52 trips it. Under the monthly core the cutoff cannot change a figure for payroll's own requests, because the pieces already end on the last employed day.
- **WP5** asserts that its `UPDATE` changed exactly one row.
- **The gate** is unchanged and green.

**Step 5a cycle 3** (`01c6c086`):
- **Fable: APPROVED** (`.claude/reviews/S150-TASK-15030-5a-reviewer-c3.md`).
  - Every claim is checked, and no payroll request has a cutoff earlier than its last piece's end.
  - **NOTE 1:** EE2's name and `:122-124` carry the weekly premise too.
  - **NOTE 2:** the report cites the wrong lines for `PieceIndexOn` (`:571-587`, not `:567-570`).
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15030-5a-codex-c3.raw.md`).
  - Everything else is verified.
  - **WARNING:** the cycle-3 report's line 36 says a core fact observes the cutoff on its own; none does.
  - **In plain words:** removing the engine's own cutoff check would turn no test red. The check is redundant for every request payroll sends today, but it is untested.

**R-5a-129, the Orchestrator's ruling: Step 5a closes after cycle 3. No cycle 4.**
- **The WARNING is about the record, not the code.** The Orchestrator corrects the saved report in place, marked R-5a-129, as R-5a-126 did for TASK-15080.
- **The test gap it reveals goes to TASK-15031.** R-D50 is appended to TASK-15031's and TASK-15031-T's briefs. TASK-15031 rewrites the exit work, where a last day is read, and decides:
  - **keep the cutoff,** and pin the core's bound with a fact that can fail;
  - or **remove it,** and let the pieces alone bound the days.

  R-D50 also carries EE2's name, cited correctly.
- **EE2's docstring sentence** (`:27-29`) is corrected by the Orchestrator at the merge, comment only. Fable agrees.

**The stack's final verdicts:** Fable APPROVED; Codex APPROVED-WITH-WARNINGS, the warning resolved by the record correction. Three cycles in all.

**The TASK-15030 stack, Step 5α: PASS** (`.claude/reviews/S150-TASK-15030-5alpha-c1.md`). All 10 items pass:
- every commit stays within its authorized files;
- the three SharedKernel files are comment-only where required;
- the engine stays pure;
- no dependency changed;
- no caller of a deleted member remains;
- exactly two `shortcut(pending)` comments were added;
- the marker census is classified;
- the trailers are Opus for TASK-15030's two commits and Sonnet for TASK-15030-T's four;
- 97 re-pin and retirement labels;
- no secrets.

**MERGED: the TASK-15030 stack** as `be158184` (`--no-ff`, from `01c6c086`), on master `4a3219aa`.

**In plain words:** from this commit, StatsTid's engine judges a calendar month instead of Monday-to-Sunday weeks, and every hour above the month's norm goes to flex. Overtime and supplements are not paid until stage 2 records which hours a leader ordered. That limit is now registered three times, once per rule it affects.

**The Orchestrator's merge items** (comments and docs only):
- **The three shortcut comments carry register ids,** because `check_docs` refuses an unregistered `shortcut(pending)` on master:
  - `WeeklyTimelineCore.cs:232`: `shortcut(QUAL-BF-018)`;
  - `AbsenceRule.cs:273`: `shortcut(QUAL-BF-019)`;
  - `SupplementRule.cs:40-41`: `shortcut(QUAL-BF-020)`, a new two-line comment (R-5a-127, Fable c1 NOTE 2).
- **The quality register:**
  - QUAL-BF-018 (ordered hours earn no +50 %; Medium), QUAL-BF-019 (work on a paid custom earns nothing extra; Low) and QUAL-BF-020 (no § 13 supplement for ordered unsocial hours; Medium);
  - status notes on QUAL-189, QUAL-216 and QUAL-217 (the engine half built; the status is set at the close);
  - QUAL-284 marked fixed in wave 0. CI-W0's rerun (run `46840251866`) proved it, but its status line was never updated; corrected now.
- **The performance register:** F15, the holiday calendar's per-call rebuild, about 45 % of the core's time. Registered, revisit.
- **ADR-043:** provisional item 15 replaced, and item 11 appended (R-D46).
- **`danish-agreements.md`:** three S150 notes. The supplement table, the overtime thresholds and the weekly settlement rules are no longer what the engine pays; they are kept as history. The `NormPeriodWeeks` bullet now says stage 1 was built in S150.
- **ADR-016 D10:** the 2026-12-03 marker footnote: v3 → v4 (wave 0) → `monthly-norm-v1` (wave 2b).
- **`EmploymentEdgesTimelineTests.cs:27-29`:** EE2's docstring no longer says the engine settles a week (R-5a-129).

**The merge GATE,** on the merged tree with the merge items:
- build `--no-incremental -m:2`: 0 errors, 146 warnings;
- Unit 2163/2163, DemoSeed 202/202, Regression `Category!=Docker` 205/205;
- `check_docs`: hard checks pass, once the shortcut tags were in;
- `check_endpoint_contracts`, `check_openapi_convention` and `check_openapi_sync` (119 paths, 227 schemas) pass;
- GOLDEN-CHECK against `10964ad6` prints nothing.

**Still open from the stack, routed:**
- the 14 re-pinned Docker facts and RP8c, CI-pending, read by name at CI-W2;
- R-D49 and R-D50, in TASK-15031's and TASK-15031-T's briefs;
- Fable c1 NOTE 3, to TASK-15043's brief (W2c);
- the 15 false remarks outside the engine, and the marker example values at `PeriodCalculationService.cs:729` and `PlanInputs.cs:82`, to W3's remark sweep;
- `DailyNormCalculator.cs:35` and `:197`, to TASK-15050;
- `AgreementConfigRepository.cs:734`, to TASK-15071 and TASK-15072.

### TASK-15031 — the engine half of the flex caps (rule-engine, W2b)

**TASK-15031 dispatched** (`rule-engine`, worktree) from master `a2c5b9a3`, which holds the merged TASK-15030 stack.
- **The brief:** `dispatch/TASK-15031.md`, under:
  - R-D43;
  - R-D44: TASK-15030's wording at `AgreementRuleConfig.cs:90-91` is kept;
  - R-D46: the minus-cap breach is read once at month end, and `PAY_1_1`;
  - R-D50: TASK-15031 decides whether the settlement cutoff stays, and pins whichever it chooses with a fact that can fail.
- **Its baselines** are the TASK-15030 merge GATE's: 0 / 146, Unit 2163, DemoSeed 202, Regression 205, lock census 21 / 3.
- **It writes no test file.** TASK-15031-T re-pins the expected reds, R-D49's Docker facts among them.

**The W2c briefs are being drafted** by the `planner`, in parallel, by the W2b method. There are ten: TASK-15040, -T, 15041, -T, 15042, 15043, -T, 15044, -T and 15045.
- They are drafted against TASK-15031's brief. The Orchestrator reconciles member names with TASK-15031's report at W2c dispatch.
- **Every carried item is listed for the planner:**
  - G1-R;
  - R-5a-69 and R-5a-77;
  - the TASK-15044 builder carry;
  - Fable's NOTE 3 for TASK-15043-T;
  - TASK-15045's three DemoSeed items;
  - R-D43;
  - R-D46 Ruling 4 and DV-12, with the adjudication's W2c section;
  - the `FROM_TIME`-custom refusal that TASK-15043 must surface;
  - R-5a-127's up-front vocabulary check;
  - the M-19 patch note for CI-M2;
  - R-D48's re-pins.
- **No W2c task is dispatched before W2b has merged.**

**TASK-15031 returned:** `8151e7a6` on `s150-15031`, from `a2c5b9a3`; source only. The harness named the branch `worktree-agent-ab4022b6771b4291a`. The trailer is Opus 5.5. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15031-report.md`.

**In plain words:** the engine no longer cuts every month down to a central cap that no agreement sets (HK 100 h, PROSA 120 h, AC 150 h), and no longer pays the rest out automatically. Flex is now settled one stretch at a time. A stretch is a run of days on the flex scheme.
- **An exit closes the balance to 0.** An exit is leaving the job (`LEAVER`, at payroll's cutoff) or leaving the scheme (`LEFT_SCHEME`). A positive balance is forfeited and shown. A negative one is recorded as a deficit and never deducted.
- **Each institution's own plus cap removes the hours above it.** They are forfeited, or paid 1:1 as a `FLEX_PAYOUT` line under `PAY_1_1`. With no cap set, the month says "no flex cap configured".
- **The minus cap only records a breach,** read once at month end (R-D46).
- **The daily credit cap** limits the worked hours that count toward flex on one day.
- **One identity holds by construction:** closing = opening + delta − removed − exit-forfeited + exit-deficit.
- **The brief's example closes at +5.** The opening is +10, the person is off the scheme on 10-19 June, and works +5 after; the exit on the 9th forfeits 10.

**R-D50, decided: the cutoff is kept.** It now decides the `LEAVER` exit, so it is no longer redundant: Docker WP4's leaver closes at 0, with 4.80 forfeited. The report gives a fact that can fail on the core's bound: a cutoff on 17 June closes at 0, and without the bound at 21.00.

**Ten declared deviations.** Among them:
- the legacy timeline sends no cutoff;
- `FlexPayout` became the list `FlexPayouts`, one line per paying cap test;
- `GetPayoutLineItem` is removed;
- an empty month's cap state is null;
- the settings are refused at each cap test, so a bad flex setting is now also refused on the legacy norm and overtime routes.

**Its gate:**
- **build:** 0 errors and 146 warnings in `src` and `tools`. The test projects do not compile, with 22 errors, on the two reshaped members.
- **DemoSeed:** 202/202.
- **On a reverted mechanical adaptation:** Unit 2156/2163 and Regression 203/205, every failure named.
- **lock census:** 21 / 3.
- **GOLDEN-CHECK and the `tests` diff** print nothing.
- **A scratch program** checked 140 hand-worked values, and all pass. It is evidence, not a test.

**Found, not fixed:**
- **eight payroll remarks now false** ("the engine's clamped closing", and `FlexLedgerOpening.cs:132`): to TASK-15043;
- **`init.sql`'s wage-type descriptions** call `FLEX_PAYOUT` an "auto-payout": to TASK-15040;
- **`danish-agreements.md:294`:** the Orchestrator, at the merge;
- **the day-after value must ship together with membership:** to TASK-15043. Otherwise a month ending on the scheme with the next day off does not exit, and the next month opens non-zero.

These carries are kept in `rulings/w2c-carry-from-15031.md` for the W2c dispatch.

**R-D51, the Orchestrator's ruling at TASK-15031-T's dispatch.** It is appended to `TASK-15031-T.md` and its dispatch copy.
- **Every deviation is pinned with a fact,** including the refusal sentences and the 400s.
- **The kept cutoff is pinned** by a fact that can fail, with its mutation.
- **The 22 compile errors and 9 failures** are re-pinned or retired, each labelled.
- **The cutoff helpers.** Ten test helpers send the period end as the cutoff, which now means "this person left on this day". Each fact's premise is made explicit, and **a fact passing only because of an unintended `LEAVER` exit is a finding to fix.**
- **R-D49's Docker census is made concrete:** WP11, `FlexCapCrossingTests` and WP4, plus every fact with a cut-down closing, a payout, or employment ending at the period's end. R-D48's 14 are re-read.
- **Mutations:** M-23, M-24, and task-local L-n covering the identity, the cap's own-day configuration, `PAY_1_1`, the breach's null-versus-0 rule, the daily cap and the exit order.

**TASK-15031-T dispatched** (`test-qa`) on `s150-15031` at `8151e7a6`, in TASK-15031's worktree.

### Wave 2c — the briefs (drafted while TASK-15031 ran)

**The W2c briefs returned** from the `planner` (Opus 5.5).
- **Ten briefs:** TASK-15040, -T, 15041, -T, 15042, 15043, -T, 15044, -T and 15045, 357 to 574 lines each, in `.claude/plans/s150/`.
- **The report** is saved verbatim as `.claude/plans/s150/reports/W2c-briefs-planner-report.md`. The harness refused the agent's own report file.
- **Integrity:** the 32 earlier briefs are byte-identical. The 33rd, `TASK-15031-T.md`, changed only by the Orchestrator's own R-D51 commit.
- **The anchors:** 131 plan anchors and 23 sprint-log quotes, each checked at both ends.
- **Two new assembler guards:**
  - one pastes the gitignored W2b adjudication into the six briefs it binds;
  - one refuses any brief that dictates a commit trailer (R-5a-113).

**In plain words:** W2c teaches payroll to record what the new engine says, removes the old central cap everywhere, gives the editors their 1:1 option, and refuses a month whose history changed after it was paid.

**The planner found 15 contradictions between the plan and the code.** The ones that change work:
- **The new database CHECK would break test data.** 37 test files insert export records, and the test harness keeps its own copy of the table's definition. TASK-15040-T repairs both.
- **One exact text format for membership** is needed by three tasks. It becomes TASK-15040's documented column format.
- **A legacy settings row at `init.sql:1275`** still names `MaxFlexBalance`. TASK-15041 deletes it.
- **The stale-month refusal's sentence** must name a changed membership history as a cause.

**It verified at master that a month the engine refuses becomes a visible 422,** with no manifest, lines or record (S145 R-6). That is the behaviour TASK-15043 must keep once customs reach the engine.

**R-D52, the Orchestrator's rulings on the eight scope and file-access questions** (`rulings/d52.md`, appended at W2c dispatch):
- TASK-15043 extends the two audit mappers;
- TASK-15040 rewrites the six "auto-payout" description strings;
- the frozen PreWaveOne fixtures go on W3's allow-list;
- TASK-15042 rewrites the false on-screen sentence, "not yet used in any calculation";
- TASK-15043 may change two `PlanInputs.cs` remarks;
- TASK-15044 may edit two `PeriodCalculationService.cs` methods;
- TASK-15045 gets its extra DemoSeed files;
- `FlexLedgerOpening.cs:131-135` is TASK-15044's.

The contradictions are accepted as drafted, and TASK-15031's carries are made binding.

**Sent to the `adjudicator` (Fable),** as R-D53, the six design questions:
1. whether `EXCEPTION` is allowed in the cap-state CHECK now;
2. what the correction event carries for the nine new members;
3. **the gap between the TASK-15040 and TASK-15043 merges,** when master's Docker exports would fail the new CHECK: accept it, or merge the two as one stack (R-D31's precedent);
4. how the migrator records a dropped `MaxFlexBalance` key;
5. where R-5a-69's leaver pin goes;
6. whether payroll's 422 says why a clock-time-custom month was refused.

**No W2c task is dispatched before W2b has merged.**

**R-D53, the W2c adjudication** (`adjudicator`, Fable 5.2; `.claude/reviews/S150-W2c-adjudication.md`; verdict RULED). The six design questions are ruled. **None needs the owner.** Two items are told to the owner, not asked: Ruling 3's window and Ruling 6's trip-wire.
1. **`EXCEPTION` is not in the cap-state CHECK now.** The CHECK lists only the five states the engine emits; TASK-15060 adds the sixth if W2e is built. Plan rows `:758` (TASK-15060) and `:761` (TASK-15061-T) are amended to say so.
2. **The correction event carries the after-values only,** under the export event's member names. When a correction settles no flex, all ten members are null.
   - **Why auditability holds:** every write of the record commits together with its event, and a correction with no line change still emits one. So each state the record ever held is on exactly one event, and "before" is the previous event for the same employee and month.
3. **The window between the TASK-15040 and TASK-15043 merges is accepted,** under four conditions.
   - **In plain words:** for that stretch of master, a Docker export of a tracked month is refused by the new CHECK. It fails loudly and stores nothing wrong, and no local gate runs it.
   - **The conditions:**
     - the window is recorded at TASK-15040's merge, together with its closing merge;
     - no CI, mutation or evidence run is based inside it;
     - if the TASK-15043 stack does not merge, the TASK-15040 stack is reverted;
     - the retirement stack's reviewers are told about it.
   - **Rejected:** one eight-task stack, which weakens the review; and R-D31's cure, because no merge order avoids the window here.
4. **The migrator audits a dropped `MaxFlexBalance` row as `DROPPED_INFORMATIONAL`,** with no new action. The label's definition is widened in three remarks so it stays true.
   - Provisional, lightly: a `DROPPED_RETIRED_KEY` action is the upgrade if the migrator ever runs on real data.
5. **R-5a-69 amended:** its leaver pin leaves TASK-15041-T, a cap-retirement task with no exit logic. The engine half is TASK-15031-T's. The end-to-end half is TASK-15043-T's fact 12, with hand values:
   - a leaver on 20 February closes at 0 with 6.00 forfeited and one `LEAVER` exit;
   - a same-day leaver on 31 March gives one `LEAVER` exit, never `LEFT_SCHEME`.
   - **Backstop:** at TASK-15043-T's dispatch, the Orchestrator checks master for both engine facts.
6. **Payroll's 422 keeps R-6's one fixed message.** Passing the engine's sentence through would tie payroll's public answer to every engine sentence.
   - The safe cure, a reason code, crosses two bounded contexts. It is recorded as a ROADMAP backlog row (Correctness / domain).
   - **Trip-wire:** if TASK-15051 (RQ-g, W2d) is cut or has not merged before CI-W2, this reopens as an S150 task.

**Each brief's "What it binds" sentences are appended at W2c dispatch,** with R-D52, R-D43 and R-D46 where they apply.

**Also for the Orchestrator:**
- `CustomaryDayHours.cs:31-41` says the month is "refused by name". That is true at the engine, but payroll answers with its fixed 422. A comment-only fix at TASK-15043's merge.
- **Unproven, for TASK-15043-T to report:** whether the HR-facts writer accepts a fact dated after the employment end.

**TASK-15031-T returned:** `e3af85f7` and the tip `2ae38201` on `s150-15031`, tests only. The trailer is Sonnet 5.5. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15031-T-report.md`.

**In plain words:** every new flex rule is pinned by a test whose expected value was worked out by hand. One check runs the identity (closing = opening + delta − removed − forfeited + deficit) over 24 hand-worked fixtures. The checks include:
- the off-on-off month closing at +5;
- two exits;
- a negative exit becoming a deficit, never a breach;
- the leaver at the cutoff;
- the cap reading its own day's configuration;
- `PAY_1_1`'s lines;
- the breach's null-versus-0 rule;
- the daily cap;
- the four refusals answering 400 on every route.

**Its gate** at `2ae38201`:
- **build:** 0 errors, 146 warnings, with every test project compiling again;
- **Unit:** 2221/2221, which is 2163 − 4 retired + 62 added;
- **DemoSeed:** 202/202;
- **Regression `Category!=Docker`:** 213/213, which is 205 + 8;
- **lock census:** 21 / 3;
- **GOLDEN-CHECK and the `src` diff** print nothing.

**The F fact** (the central `MaxFlexBalance` is not read) was run on the base, where it failed: 100.00 clamped and 5.00 paid out.

**The mutations:** M-23, M-24 and task-local L-1 … L-14 each turn red the facts they target, each failure quoted.

**The cutoff-helper audit.** Nine files and 11 helper sites sent the period end as the cutoff. Facts whose figure moved with the helper:
- three in `FlexBalanceRuleTests`, which had closed at 0 under an unintended `LEAVER` exit;
- one sick-day fact;
- `RegressionTests` 10 and 14.

Each is re-pinned with its premise made explicit. The leaver fact now also asserts its `LEAVER` exit.

**Seven Docker facts are re-pinned,** CI-pending, by their new names for CI-W2:
- **WP4,** the leaver: closes at 0, 4.80 forfeited, one `LEAVER` exit on 30 September;
- **WP11:** closes 105, no payout;
- the two **`FlexCapCrossingTests`** facts: 103.00, no payout line;
- **`PositionOverrideDeactivationPayrollTests`:** 160.00 each;
- **FX1** (97.00) and **FX2** (190.00).

**Found:**
- **AC-C1k's position-override deactivation fact no longer discriminates.** The retired flex cap was the seeded override's only pay-relevant member. A new discriminating member is needed; the Orchestrator routes it after Step 5a.
- Stale cap remarks in two stub-engine Docker facts.

**Step 5a cycle 1 dispatched** on `2ae38201`:
- **Codex:** `.claude/reviews/S150-TASK-15031-5a-codex-c1.raw.md`;
- **Fable:** the `reviewer`.

**The TASK-15031 stack, Step 5a cycle 1** (`2ae38201`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15031-5a-codex-c1.raw.md`). Codex's first run stopped at its usage limit; it was rerun after the reset, and the stopped run's log is kept as `…-c1.limit1.log`.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15031-5a-reviewer-c1.md`).

**In plain words:** both lenses re-derived the settlement by hand and found no wrong figure. The identity holds on every path; the order is settle → cap test → exit, with `LEAVER` first; and an absent day-after value closes nothing by accident. Under today's single-spell storage, no payroll request marks a stayer as a leaver. Their warnings are about tests that cannot fail.
- **Both lenses: AC-C1k no longer discriminates.** The test that proves a deactivated position override stops applying now expects 160.00 for both employees, because the retired cap was the override's only pay-relevant member. Both lenses name the cure independently: `WeeklyNormHours`, the one override member the monthly core still reads. An override of 35 h gives 168.80 against 160.00.
- **Fable: the minus cap and the daily cap** must each read the configuration in force on their own day. The code does, but no fact would fail if it read the month's first configuration (the plus cap is pinned by L-2).
- **Fable's NOTEs:**
  - **the multi-spell trap:** unreachable with single-spell storage; ROADMAP already notes per-spell cutoffs;
  - **Deviation 8:** accepted;
  - **a daily cap below the day norm** makes a full day negative;
  - two payroll remarks about the cutoff's purpose;
  - test docstrings keeping retired text, and a fixture self-check labelled kind N.

**R-5a-130, the Orchestrator's ruling: cycle 2 to TASK-15031-T,** tests only (`rulings/r5a130.md`).
1. **AC-C1k** is re-pinned on its own 35 h override: A 168.80, B 160.00, CI-pending.
2. **Two own-day-configuration facts:** the minus-cap breach is 5.00, and 0 reversed; the daily-cap excess is 2.40 on 8 June and 0 on 22 June. Mutations L-15 and L-16.
3. **Record hygiene.**
4. **The gate again.**

**Routed by the Orchestrator:**
- **R-D54, to TASK-15041 and -T:** the profile validator refuses a daily credit cap below 7.40 h, the full-time day norm. The fixed sentence is pinned, and null stays allowed.
- **R-D55, to TASK-15043:** the two cutoff remarks at `PeriodCalculationService.cs:1650-1655` and `:4698-4706`.
- **At the merge:** the ROADMAP note on re-hire spells, and `danish-agreements.md:294`.

**Cycle 2 dispatched:** TASK-15031-T resumed.

**TASK-15031-T (5a c2) returned:** `58368568`, tests only. The report is saved as `.claude/plans/s150/reports/TASK-15031-T-c2-report.md`.
- **AC-C1k is re-pinned on its own 35 h override:** A 168.80, B 160.00, CI-pending.
- **Two own-day-configuration facts are added,** with L-15 and L-16 red.
- **Record hygiene:** done.
- **The gate:**
  - build: 0 errors and 145 warnings, one fewer, credited to removed unused code;
  - Unit 2223, DemoSeed 202, Regression 213;
  - lock census: 21 / 3.

**Step 5a cycle 2** (`58368568`): **Codex BLOCKED, Fable BLOCKED,** on the same single point (`.claude/reviews/S150-TASK-15031-5a-{codex-c2.raw,reviewer-c2}.md`).
- **In plain words:** the re-pinned AC-C1k test creates its override dated Friday 1 May 2026. A weekly-hours change must start on a Monday (`PositionOverrideRepository.cs:719-723`), so the create is refused with a 400, and the test would fail at CI before it checks anything.
- **Docker facts cannot run on this machine, so only a reviewer's reading could catch this before CI.** Both did.
- **Everything else in cycle 2 is verified by both lenses:**
  - the own-day facts and their mutations;
  - the hygiene;
  - the scope;
  - the other create conditions: backdating under the fixture's November clock, key uniqueness, and the admin scope.
- **Both lenses note** that the 146 → 145 warning explanation is an inference.

**R-5a-131, the Orchestrator's ruling: cycle 3 to TASK-15031-T** (`rulings/r5a131.md`):
- date the create Monday 4 May and the deactivation Monday 11 May; the hand values are unchanged;
- re-read every create in the stack's facts for the date rules;
- name the vanished warning by diffing the two builds' warning lists.

**Cycle 3 dispatched:** TASK-15031-T resumed.

**TASK-15031-T (5a c3) returned:** `20753f07`, one test file. The report is saved as `.claude/plans/s150/reports/TASK-15031-T-c3-report.md`. The harness refused the agent's own report file; the report is its final message.
- **AC-C1k's override** is created on Monday 4 May and deactivated on Monday 11 May. The hand values are unchanged: A 168.80, B 160.00.
- **Every other create** in the stack's Docker facts was re-read for the date rules; none is at risk.
- **The vanished warning** is xUnit2029 at the old `PositionOverrideDeactivationPayrollTests.cs:82`, found by diffing the two builds' warning lists. **The build baseline is now 145.**
- **The gate:** green and unchanged (Unit 2223, DemoSeed 202, Regression 213, lock census 21 / 3).

**Step 5a cycle 3** (`20753f07`): **Codex APPROVED, Fable APPROVED** (`.claude/reviews/S150-TASK-15031-5a-{codex-c3.raw,reviewer-c3}.md`).
- Both lenses read the create and deactivate routes end to end and found every rule met: the Monday rule (only `WeeklyNormHours` triggers it), not-before-predecessor, the single-ACTIVE index, backdating, scope, and If-Match.
- **Fable NOTE (unproven):** the create re-derives quota use and writes worklist rows for the two seeded holders' May. This is trusted by precedent from the fact's earlier, deactivation-only version; CI-W2 settles it.
- **Small report corrections:**
  - the warning sat on the control's filtered `Assert.Empty` (Fable);
  - `FlexCapCrossingTests` removes the approval itself, before the save (Codex).

**The stack's Step 5a is closed after three cycles,** both lenses APPROVED.

**The TASK-15031 stack, Step 5α: PASS** (`.claude/reviews/S150-TASK-15031-5alpha-c1.md`). All 10 items pass:
- the files are within authorization;
- the two comment-only files are comment-only;
- the engine stays pure;
- no dependency changed;
- no caller of `GetPayoutLineItem` or the singular `FlexPayout` remains; the one remark naming it, `FlexLedgerOpening.cs:132`, is TASK-15044's under R-D52;
- `max_flex_balance` is absent from the engine;
- no new shortcut, and the three registered ones are unchanged;
- the trailers are Opus for one commit and Sonnet for four;
- 44 test labels;
- no secrets.

**MERGED: the TASK-15031 stack** as `5796fb1b` (`--no-ff`, from `20753f07`), on master `a59fd480`. **Wave 2b's code is complete:** the monthly core and the flex caps.

**In plain words:** the engine no longer cuts every month down to a central cap that no agreement sets, and no longer pays the excess automatically.
- Flex is settled one stretch at a time.
- Leaving the job or the scheme closes the balance to 0: a positive balance is forfeited, a negative one recorded and never deducted.
- Only an institution's own plus cap removes hours, and it pays them 1:1 only where the institution has chosen that.
- Payroll starts recording these outcomes in W2c (TASK-15043).

**The Orchestrator's merge items** (docs only):
- `danish-agreements.md:294`: the `FLEX_PAYOUT` row is now "flex above the institution's plus cap, paid 1:1 only under `PAY_1_1`".
- QUAL-219 (automatic payout above the cap): its status note says the engine half is built, payroll's recording is W2c, and the status is set at the close.
- ROADMAP, re-hire spells: an S150 note. The single cutoff now also decides the `LEAVER` exit, and a same-month rehire merges into one stretch (R-5a-130, Fable's unproven NOTE).

**The merge GATE,** on the merged tree with the merge items:
- build `--no-incremental -m:2`: 0 errors, **145** warnings (the new baseline);
- Unit 2223/2223, DemoSeed 202/202, Regression `Category!=Docker` 213/213;
- the four docs gates pass;
- GOLDEN-CHECK against `a2c5b9a3` prints nothing.

**Read at CI-W2 by name,** CI-pending:
- the 14 R-D48 facts, as renamed by TASK-15030-T;
- RP8c;
- TASK-15031-T's 7: WP4, WP11, the two `FlexCapCrossingTests` facts, AC-C1k, FX1 and FX2.

**Routed:**
- R-D54 (the daily-cap floor) to TASK-15041;
- R-D55 (two cutoff remarks) to TASK-15043;
- `FlexLedgerOpening.cs:131-135` to TASK-15044.

### Wave 2c — TASK-15040, the flex record's columns and CHECKs (data-model)

**TASK-15040 dispatched** (`data-model`, worktree) from master `1eb86988`, with waves 2a and 2b merged.
- **The brief:** `dispatch/TASK-15040.md`, under:
  - R-D52: the six "auto-payout" description strings granted;
  - R-D53, the W2c adjudication: five cap states, after-values only on the correction event, and the accepted window.
- **Its prompt names TASK-15031's final member names and null rules,** for the CHECKs to match.
- **Baselines** (the TASK-15031 merge GATE): 0 / **145**, Unit 2223, DemoSeed 202, Regression 213, lock census 21 / 3.
- **The local PostgreSQL step** is asked of the agent too, on a throwaway cluster that does not use port 5432.
- **Other ruled items:**
  - the expected local red is G1 (the event golden), which TASK-15040-T re-captures by its brief;
  - the Docker exports through the product stay red until TASK-15043 merges (R-D53 Ruling 3; the window is recorded at TASK-15040's merge).

**TASK-15040 returned:** `bd8c4a0c` on `s150-15040`, from master `d2f86b1f`. It changes four files: `init.sql`, the two export events, and `PeriodCalculationResult.cs`. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15040-report.md`; the harness refused the agent's own report file.

**In plain words:** payroll's monthly record can now store what the engine decides about a month's flex. The database refuses an inconsistent record, for example:
- a leaver whose month does not close at 0;
- a month wholly off the scheme with a balance;
- a cap state the engine cannot produce.

An institution can store "pay 1:1 above the cap". Both export events carry the same facts, so a past month can be read from the event stream alone.

**What it built:**
- **Nine nullable columns** on `payroll_export_records`, in the CREATE and the S146 segment alike: the cap state, removed hours, the exit kind, date, forfeited and deficit hours, the minus-cap breach, the daily-cap excess, and the membership stretches text in its documented format.
- **Five `>= 0` column CHECKs.**
- **The paired CHECK rewritten as REF:187.** It adds `IS NOT NULL` guards, because a CHECK that evaluates to NULL passes in Postgres; the agent's own probe caught that.
- **`flex_above_cap_action IN ('FORFEIT', 'PAY_1_1')`.**
- **The six "auto-payout" descriptions,** reworded (R-D52).
- **Ten members on both events and the result,** under TASK-15031's exact names. The correction event carries after-values only (R-D53 Ruling 2).

**Measured:**
- **On a throwaway local PostgreSQL 16 (port 55432):**
  - `init.sql` then the demo seed exit 0;
  - a re-run exercises the segment;
  - a 23-case probe of the CHECK matched every expectation.
- **The gate:**
  - build: 0 / 145;
  - Unit: 2222/2223, the one red the expected G1 event golden;
  - DemoSeed: 202;
  - Regression: 213;
  - GOLDEN-CHECK: clean.

**Found:** four remarks made incomplete, already routed (TASK-15043, TASK-15044); `db-schema.md` is regenerated at the merge.

**R-D56, the Orchestrator's ruling at TASK-15040-T's dispatch.** It is appended to `TASK-15040-T.md`.
- **The deviations are pinned:**
  - the `>= 0` CHECKs;
  - the NULL guards;
  - the month's last day, on 29 Feb 2028 and 31 Dec 2026;
  - the member names;
  - `FlexExit` reused;
  - `EXCEPTION` refused, its fact named for TASK-15061-T.
- **The probe is evidence, not tests.**
- **The repairs:** the seeds, the harness copy, and G1, re-captured.
- **The R-D53 window:** facts that export through the product stay red, listed and not re-pinned.

**TASK-15040-T dispatched** (`test-qa`) on `s150-15040` at `bd8c4a0c`, in TASK-15040's worktree. It may prove its Docker CHECK facts against a throwaway local cluster.

**TASK-15040-T returned:** `9a01175e` on `s150-15040`, tests only. The trailer is Sonnet 5.5. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15040-T-report.md`.

**In plain words:** every rule of the new record CHECK is pinned by a Docker fact derived from the spec, in `PayrollExportRecordCheckTests`:
- every valid shape is accepted;
- each inconsistent shape is refused by its constraint name;
- the month's last day is pinned on 30 June, 29 February 2028 and 31 December;
- `EXCEPTION` is refused, in a fact named for TASK-15061-T to reverse.

**`PAY_1_1` is pinned** on the profile CHECK: accepted, with `PAYOUT` refused.

**Proven locally:** every row of both CHECK classes was run by hand as SQL on a throwaway PostgreSQL 16 cluster (port 55433), and all 56 of 56 matched. The harness copy matches `init.sql` on columns, indexes and constraints.

**The repairs:**
- `FlexLedgerSeed` and `FlexLedgerFill` write `NO_CAP_CONFIGURED` and a default stretches text, formatted culture-independently; its 12 caller files inherit it unchanged;
- `PayrollExportBalancesSchemaTests` is re-pinned;
- the harness DDL is copied from `init.sql`;
- **G1 is re-captured.** Only the two export events and their `#nulls` lines moved (4 lines). The renumbered values and `#nulls` flips come from the golden factory's name-ordered counter.

**New local facts:**
- the CHECK text is identical in the CREATE and the segment;
- an old export or correction payload reads with all ten new members null;
- the default stretches text, including the turn of the year and a Thai-culture row.

**The mutations:**
- **M-25:** the `LEAVER` clause removed, proven on the cluster (55 of 56, the one failure its fact). It runs for real at CI-M2.
- **L-1 … L-4:** each red with its assertion quoted.

**The gate:**
- build: 0 / 145;
- Unit: 2225;
- DemoSeed: 202;
- Regression `Category!=Docker`: 219;
- GOLDEN-CHECK: G1 only;
- the `src` diff prints nothing.

**The R-D53 window is listed:**
- WP4, WP11, `FlexCapCrossingTests`;
- the R-D48 facts that export through the host;
- candidate classes by grep.

All are refused by the CHECK until TASK-15043 merges. None is re-pinned.

**A declared deviation:** an empty stretches text is refused. TASK-15040 built `<> ''`, which REF:187's wording does not say. It is put to the reviewers.

**Step 5a cycle 1 dispatched** on `9a01175e`:
- **Codex** (schema category): `.claude/reviews/S150-TASK-15040-5a-codex-c1.raw.md`;
- **Fable:** the `reviewer`.

**The TASK-15040 stack, Step 5a cycle 1** (`9a01175e`):
- **Codex** (schema category): **APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15040-5a-codex-c1.raw.md`);
- **Fable:** **APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15040-5a-reviewer-c1.md`).

**In plain words:** Fable traced every outcome the engine can produce against the new CHECK. **No valid month is refused,** the CHECK is safe against Postgres's "NULL passes" rule, and the month's-end arithmetic is right in a leap February and in December. The warnings are about what the CHECK still lets in.
- **Both lenses:** a tracked month with blank "hours removed" and "daily excess" is admitted. The engine always writes a figure, 0 if nothing was removed, and R-D52 required the CHECK to agree with the engine's null rules. The shared test seeds write exactly that blank shape.
- **Fable:** the membership-stretches text allows two spellings of the same history, for example one run, or two adjacent runs with the same state. TASK-15044 compares the text character by character, so a harmless HR edit could make a paid month look stale.
- **Fable's NOTEs:**
  - **more impossible shapes still admitted:** an exit dated outside the record's month, `OFF_SCHEME` with an exit, a leaver with a breach, a stretches text of one space;
  - `ADR-017:92` goes false;
  - three stale remarks;
  - five correction-event summaries missing the ruled phrase;
  - a segment re-run over old ledger rows fails loudly (reseed);
  - the window is real and bounded;
  - the seed default is a promise about TASK-15043;
  - a leaver's exit date will ride payroll's admin response.
- **The empty-stretches refusal** is supported by the brief's contract 2, "set (not empty)".

**R-5a-132, the Orchestrator's ruling: cycle 2, the complete fix** (`rulings/r5a132.md`).
- **Why tighten beyond REF:187:** R-D53 Ruling 3's "exactly as REF:187" forbids softening the CHECK for the window, not tightening it. R-D52 already binds the CHECK to the engine's null rules. Each new clause states an engine guarantee, so a record breaking it is a writer bug to refuse loudly.
- **TASK-15040 (`data-model`), resumed:**
  - the removed hours and daily excess are required on a ledger record;
  - four more clauses: the exit date lies in its month; `OFF_SCHEME` has no exit and zero hours; no breach when the month ends in an exit; the stretches text matches its format by regex. **Each is checked against every engine outcome before it is added;**
  - the stretches format specified completely: maximal runs, `d..d`, invariant dates, exact separators;
  - Ruling 2's phrase in five summaries.
- **TASK-15040-T, after it:**
  - the harness copy;
  - every seed writes 0 hours;
  - a refusing fact and a mutation for each clause;
  - two stale comments.
- **Routed:**
  - `ADR-017:92`, at the merge;
  - **R-D57**, to TASK-15043, -T and TASK-15044: the admin-only audience of `PeriodCalculationResult`, the exact stretches format, both hours written, a builder-equals-seed assertion, and `FlexLedgerOpening.cs:24`.

**Cycle 2 dispatched:** TASK-15040 resumed for the schema half.

**TASK-15040 (5a c2) returned:** `71aa7244` on top of `9a01175e`; `init.sql`, `PeriodCalculationResult.cs` and `RetroactiveCorrectionRequested.cs`, no test file. The report is saved as `.claude/plans/s150/reports/TASK-15040-c2-report.md`.

**In plain words:** the database now refuses more records that no valid engine run can produce.

**All four R-5a-132 items are done, and no clause had to be left out:** each was checked against TASK-15031's outcomes.
- **Removed hours and daily excess** are required on a ledger record.
- **The exit date** lies in the record's month.
- **`OFF_SCHEME`** has no exit and zero hours.
- **No breach** when the month ends in a `LEAVER` or a last-day exit.
- **The stretches text** matches an anchored format regex, which also replaces the old empty-text test.
- **The format** is specified in both remarks: maximal runs, `d..d`, invariant dates, one space, `"; "` joins.
- **Ruling 2's phrase** is in the five correction-event summaries.

**A second NULL hazard was found by the probe and closed.** `NULL ~ pattern` is NULL, and a NULL branch passes a CHECK, so the regex needs the `IS NOT NULL` guard in front of it.

**Proven on a throwaway PostgreSQL 16:**
- `init.sql` applied, re-applied, then the demo seed, each exit 0;
- 53 probe cases, every one as expected: the earlier 23 restated, plus each new clause both ways.

**The gate:**
- build: 0 / 145;
- Unit 2225, DemoSeed 202, Regression 219.

**Left for TASK-15040-T,** named:
- the seeds' two hour columns;
- the harness copy;
- the `FORFEITED`-with-null-removed rows.

**TASK-15040-T resumed** for the test half (R-5a-132 item 5).

**TASK-15040-T (5a c2) returned:** `8c2bb4cd` on top of `71aa7244`, tests only. The report is saved as `.claude/plans/s150/reports/TASK-15040-T-c2-report.md`.
- **The harness copy** re-copies `init.sql`'s CREATE unedited. On a local cluster its columns, indexes and constraints equal `init.sql`'s (33 lines each).
- **`FlexLedgerSeed` and `FlexLedgerFill`'s update** write removed hours 0 and daily excess 0, as does `PayrollExportBalancesSchemaTests`' insert. These are the only SQL ledger seeds.
- **Five refusing facts, one per new clause,** each with its bordering accepted rows:
  - the null hours;
  - the exit date outside the month;
  - `OFF_SCHEME` with an exit or hours;
  - a breach on a `LEAVER` or last-day exit;
  - the stretches format, null included.
- **Six mutations,** proven as SQL on a throwaway cluster (92 of 92 at baseline). Each turns its rows red, the regex's NULL guard included.
- **The stale comments** are fixed.
- **The gate:**
  - build: 0 / 145;
  - Unit 2225, DemoSeed 202, Regression 219;
  - GOLDEN-CHECK: G1 only since `bd8c4a0c`;
  - the `src` diff prints nothing.

**Step 5a cycle 2 dispatched** on `8c2bb4cd`:
- **Codex:** `.claude/reviews/S150-TASK-15040-5a-codex-c2.raw.md`;
- **Fable:** resumed.

**The TASK-15040 stack, Step 5a cycle 2** (`8c2bb4cd`):
- **Fable: APPROVED** (`.claude/reviews/S150-TASK-15040-5a-reviewer-c2.md`);
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15040-5a-codex-c2.raw.md`).

**In plain words:** both lenses re-traced every engine outcome against the tightened CHECK, and **none is refused.** Every clause is NULL-safe, and the CREATE, the segment and the harness copy are identical.

**Codex's WARNING:** the stretches pattern checks the text's shape, not that each date is a real calendar date or that the runs are merged; `2026-02-30..2026-03-01 ON` passes. Fable makes the same point as a NOTE.

**R-5a-133, the Orchestrator's ruling: Step 5a closes after cycle 2. No cycle 3.**
- **The WARNING restates the ruled scope.** R-5a-132 asked the database for the shape only. The column remark says so, and gives the content (real dates, maximal runs, coverage) to TASK-15043's builder and TASK-15044's comparer.
- **A date-by-date database check** of a variable-length list would need a function, for no gain over the builder's own facts.
- **The content is made the builder's to prove: R-D58,** appended to TASK-15043-T. Its facts pin one run for adjacent same-state facts, `d..d` for a single day, real dates in the month or the day after, and output equal to the seed default.
- **R-D58 also carries Fable c2 NOTE 2:** `FlexLedgerFill` overwrites only some columns; recheck its callers once the product writes exits.
- **Fable c2 NOTE 1** (three mutation runs reused databases) is settled at CI-M2 by name.

**The stack's final verdicts:** Fable APPROVED; Codex APPROVED-WITH-WARNINGS, the warning ruled. Two cycles in all.

**Step 5α dispatched** (`constraint-validator`) on `8c2bb4cd`.

**The TASK-15040 stack, Step 5α: FAIL on item 7, ruled PASS** (`.claude/reviews/S150-TASK-15040-5alpha-c1.md`).
- **Nine items pass:**
  - the files and every `init.sql` hunk are within authorization;
  - the CREATE and segment CHECKs are identical;
  - the events stay backward compatible;
  - no new event type;
  - no dependency change;
  - no shortcut;
  - only G1's four lines moved;
  - the labels;
  - no secrets.
- **Item 7 failed:** the two `data-model` commits are signed Sonnet 5.5, while the brief expected Opus.

**R-5a-134, the Orchestrator's ruling: the trailers are truthful, and the brief was wrong.**
- `.claude/agents/data-model.md` says `model: sonnet`, and the agent's transcript ran on `claude-sonnet-5-5`.
- R-5a-113's rule is each agent's own harness line. The Orchestrator wrote the 5α brief's expectation without reading the agent definition.
- **Item 7 passes on the rule.**
- The memory note now lists every role's model, with the instruction to read the definition before writing a 5α expectation.

**MERGED: the TASK-15040 stack** as `9179a48c` (`--no-ff`, from `8c2bb4cd`), on master `8f353c16`.

**In plain words:**
- payroll's monthly record now has a place for every flex fact the engine decides;
- the database refuses any combination the engine cannot produce;
- an institution can store "pay 1:1 above the cap";
- the export and correction events carry the same facts.

**THE R-D53 WINDOW OPENS HERE** (condition 1).
- **What it is:** from `9179a48c` until the TASK-15043 stack merges, master's Docker export of a tracked month is refused by the new CHECK. `PayrollExportService` writes the balances but none of the new columns. It fails loudly and stores nothing wrong.
- **Condition 2: no CI run, mutation branch or Docker evidence is based on a commit inside the window.** CI-W2 and CI-M2 run after it closes.
- **Condition 3:** if the TASK-15043 stack does not merge, this stack is reverted.
- **Condition 4:** the retirement stack's reviewers are told that a Docker export refused by this CHECK is the window, not a finding.
- **The window closes** at TASK-15043's merge.

**The Orchestrator's merge items:**
- `docs/generated/db-schema.md` regenerated (73 tables; the nine columns and the CHECK);
- the audit-projection catalog: the `PayrollExportGenerated` and `RetroactiveCorrectionRequested` rows list the ten optional keys (after-values only on the correction; mapped by TASK-15043);
- `ADR-017:92`: `flex_above_cap_action` is `FORFEIT` or `PAY_1_1`.

**The merge GATE,** on the merged tree with the merge items:
- build: 0 / 145;
- Unit 2225, DemoSeed 202, Regression `Category!=Docker` 219;
- **local PostgreSQL 16:** `init.sql`, `init.sql` again, then the demo seed, each exit 0;
- the four docs gates pass;
- GOLDEN-CHECK against `d2f86b1f`: `G1-events.golden` only, 4 lines (P-5's W2c cell).

**Read at CI-W2 by name:** `PayrollExportRecordCheckTests`, `ProfileFlexAboveCapActionCheckTests`, the re-pinned `PayrollExportBalancesSchemaTests`, and the harness drift guard. M-25 and the cycle-2 clause mutations run at CI-M2.

### Wave 2c — the retirement stack (TASK-15041 → 15041-T → 15045 → REGEN → 15042; one merge)

**TASK-15041 dispatched** (`backend-infrastructure`, worktree) from master `42b88626`.
- **The brief:** `dispatch/TASK-15041.md`, under:
  - R-D46: `PAY_1_1`;
  - R-D52: scope, and `init.sql:1275`'s legacy row deleted;
  - R-D53: Ruling 4, the migrator's `DROPPED_INFORMATIONAL`; Ruling 5, R-5a-69's pin is no longer this task's; and the window;
  - R-D54: the 7.40 h daily-cap floor.
- **Baselines** (the TASK-15040 merge GATE): 0 / 145, Unit 2225, DemoSeed 202, Regression 219, lock census 21 / 3.
- **The agent is told the R-D53 window is open.** A Docker export refused by the new CHECK is not a finding (condition 4).

**TASK-15041 returned:** `7fe6e3cd` on `s150-15041`, from `b6cfd675`. It changes the 24 authorized `src` files and `init.sql`, and makes compile-only deletions in 41 test files. The trailer is Opus 5.5; `backend-infrastructure` runs on Opus. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15041-report.md`.

**In plain words:** three flex caps that no agreement sets are gone from the model, the compiled configs, the database and its seeds, the repositories, the API and both validators:
- the central cap per agreement (HK 100 h, PROSA 120 h, AC 150 h);
- the cap per position override;
- the old one on the institution's profile.

Since W2b nothing read them, so an admin could change them and nothing would happen. **What else changed:**
- the role override loses its two retired members;
- the old migrator recognises the legacy cap key by its own constant, drops each row as `DROPPED_INFORMATIONAL` and never errors (R-D53 Ruling 4);
- the profile writer and validator accept `PAY_1_1`;
- a daily credit cap below 7.40 h is refused (R-D54).

**Its gate:**
- build: 0 / 145;
- Unit: 2222, with 10 red for TASK-15041-T: G1 ×2, G4 ×2 and `LocalProfileValidationTests` ×6;
- DemoSeed 202, Regression 219;
- lock census: 21 / 3;
- GOLDEN-CHECK: clean;
- `max_flex_balance` left in `src` and `init.sql`: only the migrator's constant;
- local `init.sql`: exit 0.
- **The committed demo seed fails at `:7291` on the dropped column,** as expected until TASK-15045.

**Its found-not-fixed items:**
- the migrator's assertion 4 checks every profile row, so it would abort on a database with an S148-only profile. It predates this task and is Low;
- `FlexBalanceRule.cs:56` and `:320-321` say the central cap "is not read";
- a stale test remark.

**R-D59, the Orchestrator's ruling at TASK-15041-T's dispatch.** It is appended to `TASK-15041-T.md` and `TASK-15042.md`.
- **Contradiction 1, accepted:** the validator speaks in codes the editor translates (ADR-017 D9a). The floor is therefore the code `BELOW_FULL_DAY_NORM`, and **TASK-15042 adds its Danish sentence** to `CODE_MESSAGES`.
- **TASK-15041-T pins:**
  - the floor, with 7.39 refused and 7.40 and null accepted;
  - the migrator, by R-D53's two facts and M-30;
  - `PAY_1_1`.
- **TASK-15041-T repairs:**
  - re-captures G1 and G4;
  - re-pins or retires the six validation rows;
  - re-pins `SEC033AdminConfigValidationTests` on a member that still has a range check;
  - repairs or lists the 24 Regression files' raw SQL.
- **Routed:**
  - the migrator's assertion 4: put to this stack's Step 5a, or registered at the merge;
  - `FlexBalanceRule.cs:56` and `:320-321`: a comment fix at the merge.

**TASK-15041-T dispatched** (`test-qa`) on `s150-15041` at `7fe6e3cd`, in TASK-15041's worktree.

**TASK-15041-T returned:** `2a7f19f9` and the tip `b5cd3e18` on `s150-15041`, tests only. The trailer is Sonnet 5.5. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15041-T-report.md`.

**In plain words:** the removal is proven clean.
- The migrator drops the old cap key by name and counts it.
- `PAY_1_1` saves, `PAYOUT` is refused, and a daily cap below 7.40 h is refused with `BELOW_FULL_DAY_NORM`.
- Old stored role-override payloads still read, and are never written back with a retired member.
- G1 and G4 are re-captured: only the retired members left, and the shifted sample values come from the factory.

**Beyond the brief: TASK-15041's compile-only deletions had left tests hollow.**
- Some facts had no assertion left; others kept an ignored parameter and would have failed at CI. Unknown JSON members are ignored, so bodies that sent only the cap were sending nothing.
- Each is re-pinned on a member that still exists: `MaxOvertimeHoursPerPeriod`, `normPeriodWeeks` or `WeeklyNormHours`.
- The DDL copies in `TxContractTests` and `ForcedRollbackHarness` are fixed; their `NOT NULL` cap column would have failed every insert.

**The Docker facts that matter ran green against a throwaway PostgreSQL 16 with the real Backend host over the full `init.sql`.** M-30 turns red exactly the two new migrator facts. They stay CI-pending.

**The gate:**
- build: 0 / 145;
- Unit 2226, DemoSeed 202, Regression 219;
- lock census: 21 / 3;
- GOLDEN-CHECK: G1 and G4 only;
- the `src` diff is empty.
- **The census:** the term in `tests` falls from 193 lines in 63 files to 62 lines in 35, each classified.

**Left for the stack's Step 5a cycle,** small:
- `PositionOverrideValidatorTests.cs:5-11` still cites 200 h; it was on the starting list but missed;
- three history comments from TASK-15031-T name the retired member: allow-list or rewrite;
- two stale comments in `SplitMonthPayrollTests` (`:286`, `:326-330`);
- **the two PreWaveOne fixtures go on W3's allow-list** (R-D52 Q7).
- **A W3 note:** several position-override facts now vary `normPeriodWeeks`, which TASK-15072 retires in W3, so they need re-pointing then.

**TASK-15045 dispatched** (`backend-infrastructure`) in the stack's worktree at `b5cd3e18`.

**TASK-15045 returned:** `049f7a9e` on the stack's branch, after TASK-15041-T. The trailer is Opus 5.5. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15045-report.md`.

**In plain words:** the demo world's committed SQL could no longer load after TASK-15041 dropped the column. The generator now stops writing it, and the seed is regenerated by the tool.
- **On local PostgreSQL 16,** `init.sql` and the seed both exit 0: 36 demo profiles, 3351 users.
- **The seed's note** now says what pay does with the 37 h plus cap: a month ending above it forfeits the excess, and nothing is paid 1:1. The old note said it did nothing in pay.
- **The diffs:** each of the seed and the legacy golden is one hunk, the note plus the INSERT, with each row losing one NULL (checked mechanically).
- **The draw fingerprint did not move,** and no `_rng` line was touched.

**The three carried defects are fixed:**
- **The failure label:** a generation failure now prints `GENERATION FAILED: …` instead of always "disjointness". The type is renamed `GenerationFailedException`.
- **The dates:** they are culture-proof at the seven emitting sites. The new fact `GeneratorCultureTests` runs the full world under the Thai Buddhist calendar and compares the SQL and the manifest. It is red on the base (`2569-06-15`), and a one-site probe proves it catches a single site.
- **`Fill`'s day rule** is required, so the six test call sites pass it.

**Its gate:**
- build: 0 / 145;
- DemoSeed: **203** (+1, the culture fact);
- Unit 2226, Regression 219;
- lock census: 21 / 3;
- GOLDEN-CHECK: the seed and the legacy golden only.

**Its found items, all Low:**
- `StructuralModels.cs:113-115` still names four legacy columns;
- two frozen remarks about current-culture formatting;
- current-culture dates in three error messages;
- the HR-facts note for TASK-15043 to revisit once payroll sends membership.

**REGEN `d9ffc34e`,** by the Orchestrator on the stack's branch: `dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`. In `docs/api/openapi.json`, `maxFlexBalance` leaves every schema and `flexAboveCapAction` gains `PAY_1_1`; nothing else moved.

**TASK-15042 dispatched** (`ux`) on the stack's branch at `d9ffc34e`, under:
- R-D52: the false on-screen sentence;
- R-D59: the Danish text for `BELOW_FULL_DAY_NORM`.

Its `node_modules` is a PowerShell junction to the main checkout's copy, unlinked at prune time.

**TASK-15042 returned:** `57cb75d2` on the stack's branch, after the REGEN; 26 frontend files, +61 / −123. The trailer is Sonnet 5.5. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15042-report.md`.

**In plain words:** the retired cap is gone from every screen, test and fixture.
- **The agreement editor loses its "Flex" group,** whose only field was the cap. The position-override screen and the configuration history lose their columns.
- **The profile editor offers the 1:1 choice,** labelled "Udbetales 1:1 efter aftale". The history shows that label, never the raw value.
- **A daily cap below a full day is refused** with "Må ikke være lavere end en fuld arbejdsdag (7,40 timer)." (R-D59).
- **The note under the profile's flex settings** now reads "Bruges i månedens lønberegning fra den dato, indstillingen gælder fra." It used to say the settings were not yet used in any calculation (R-D52 Q9).

**Its gate:**
- `gen:api`, `tsc`, `lint`, `typecheck:e2e` and `build` all exit 0;
- **mutation `15042/L-1`** (the `PAY_1_1` option removed) turns red both `PAY_1_1` facts.
- **The agent's last full vitest run was killed for low memory.** The Orchestrator re-ran it with two workers: **1532 / 1532, 123 files.** That is the baseline 1530, minus one row of the labels table (the Flex field), plus three new facts.

**Declared deviation:** one literal in `CustomaryDaysEditor.test.tsx:134`, which asserted the old note text.

**The retirement stack is complete:**
- TASK-15041 `7fe6e3cd`;
- TASK-15041-T `2a7f19f9`, `b5cd3e18`;
- TASK-15045 `049f7a9e`;
- REGEN `d9ffc34e`;
- TASK-15042 `57cb75d2`.

That is 144 files from `b6cfd675`.

**Step 5a cycle 1 dispatched** on `57cb75d2`, the whole stack as one merge:
- **Codex:** `.claude/reviews/S150-TASK-15041-5a-codex-c1.raw.md`;
- **Fable:** the `reviewer`.

The R-D53 window is named to both lenses as known (condition 4). The migrator's assertion-4 defect is put to them.

**The retirement stack, Step 5a cycle 1** (`57cb75d2`):
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15041-5a-codex-c1.raw.md`);
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15041-5a-reviewer-c1.md`).

**In plain words:** the removal is clean in the product.
- No code, SQL, seed, contract or screen still touches a removed cap.
- Old stored events and frozen month records still load, and are never written back with a retired field.
- `PAY_1_1` and the 7.40 h floor are consistent from the database to the screen.
- The demo seed changed only by the column.
- The REGEN holds exactly the 17 removals and `PAY_1_1`.

**Both lenses found the second failure mode the brief warned of:** tests that lost what they tested and still pass. Three position-override test files used the retired cap as the value that told two versions apart:
- the same-day tie-break;
- the dated version reads;
- a concurrency update.

The cap's assertions were deleted and nothing replaced them. A retroactive recalculation that read today's override instead of the one in force then would pass every test.

**The other findings:**
- **Codex: the migrator's assertion 4 fails on a real case.** Our own demo database makes the one-time migrator throw "All-NULL profile rows detected" with nothing to migrate, because the demo profiles set only the plus cap. Codex says fix it here; Fable, by NOTE, says W3 or a register row.
- **Docs that will contradict the code at merge:** `danish-agreements.md:41`, `:53`, `:357`; `ADR-017:91`; `ADR-010:30`.
- **Fable's NOTEs:**
  - about 20 stale comments across the domains;
  - the customs card's new sentence runs one merge ahead of TASK-15043;
  - the 7.40 floor does not follow a locally raised weekly norm (unproven);
  - the vitest arithmetic;
  - two pins not proven by mutation.

**R-5a-135, the Orchestrator's ruling: cycle 2, on the stack's branch, in three steps** (`rulings/r5a135.md`):
1. **TASK-15041 fixes assertion 4 in this stack.** The owner prefers the complete fix, the file is this stack's, the cure is small, and it fails today on the demo database. It also makes two remarks true.
2. **TASK-15041-T:**
   - writes the migrator fact red-first, proven red on `049f7a9e`;
   - re-pins the hollow position-override facts on `WeeklyNormHours`, with distinct values and each proven red under its own red condition;
   - fixes the test comments.
3. **TASK-15042:** fixes the frontend comments, runs a mutation for the floor sentence, and re-runs vitest in full.

**At the merge:** the docs, `FlexBalanceRule`'s remark, the PreWaveOne allow-list, a provisional-item line, and the customs-card window recorded beside R-D53's.

**Cycle 2, step 1 dispatched:** TASK-15041 resumed.

**TASK-15041 (5a c2, step 1) returned:** `d57338fd` on top of `57cb75d2`, with no test or frontend file. The report is saved as `.claude/plans/s150/reports/TASK-15041-c2-report.md`.
- **The migrator's assertion 4:**
  - **The fix:** it now counts only all-NULL profile rows that carry a `MIGRATED_FROM_LEGACY` audit row by the system actor, the footprint assertion 1 uses.
  - **Proven on a throwaway PostgreSQL 16 loaded with `init.sql` and the demo seed:** before the fix, `RebuildAsync` threw "All-NULL profile rows detected: 36". After it, the run completes with 2 informational rows dropped (the two kept legacy rows) and nothing else.
  - **A second run** that migrates a weekly-norm row also passes. It audits the cap row `DROPPED_INFORMATIONAL` with its value.
- **Two remarks made true:** `AgreementConfigEndpoints.cs:826` (47-member) and `StructuralModels.cs:113-115` (three legacy columns).
- **The gate:**
  - build: 0 / 145;
  - Unit 2226, DemoSeed 203, Regression 219;
  - lock census: 21 / 3.
- **Found, not fixed (Low):** the migrator can run only once. Its assertions 1 and 2 count every system audit row ever written, so a second run aborts on a count mismatch. This predates the stack and fits its own remark, "production runs once". The migrator has no production caller, and assertion 4 now shares that scope. **To be registered at the merge.**

**Cycle 2, step 2 dispatched:** TASK-15041-T resumed for:
- the red-first migrator fact;
- the hollow position-override facts on `WeeklyNormHours`, each proven red on the local cluster;
- the test comments.

**TASK-15041-T (5a c2, step 2) returned:** `70df8d1e`, tests only; 16 files, +133 / −63. The report is saved as `.claude/plans/s150/reports/TASK-15041-T-c2-report.md`.
- **The network failure:** the agent stopped on a lost connection (an API error) after its commit and before its report. It was resumed, found its commit complete, and delivered the report. No lock, cluster or worktree was left behind. The PostgreSQL processes still running are the installed service, from 2 December.
- **The migrator, red-first:** `ProfileMigrationTests.ProfileSettingOnlyThePlusCap_NoLegacyRows_MigratorCompletesWithNothingToDo` (Docker). It is red on `049f7a9e` with "All-NULL profile rows detected: 1" and green on the fix.
  - **The second fact is not constructible:** no input makes the run create an all-NULL row. The reason is in its docstring.
- **The five hollow position-override facts are re-pinned on `WeeklyNormHours`:**
  - the tie-break: 34, then A 35 and B 36 on one Monday, asserting 36, and 34 on the earlier Monday;
  - the three version reads, renamed;
  - the concurrency update: 35, then 36, kept after a refused stale write;
  - the dead parameter in the audit-transition facts.
- **Each is proven red on a local PostgreSQL 16 cluster** under a named mutation:
  - T-1, the tie-break order inverted;
  - T-2, M-14's head-row read;
  - T-3, an update that drops the norm.

  The docstrings were corrected where the reds showed more than they claimed.
- **The test comments** are rewritten, the three TASK-15031-T history comments included. The retirement grep over `tests` now prints only allow-listed or frozen files.
- **The gate:**
  - build: 0 / 145;
  - Unit 2226, DemoSeed 203, Regression 219;
  - no golden moved.
- **For W3:** `TxContractTests`, `PayInputsLockCensusTests` and `ConfigDateValidationTests` arm 4 vary `normPeriodWeeks`, which TASK-15072 retires.

**Cycle 2, step 3 dispatched:** TASK-15042 resumed for the frontend comments, a mutation for the floor sentence, and the full vitest run.

**TASK-15042 (5a c2, step 3) returned:** `edf06d24`, frontend only. The report is saved as `.claude/plans/s150/reports/TASK-15042-c2-report.md`.
- **The frontend comments are made true:**
  - the three overridable fields and 22 keys;
  - "pay reads them";
  - the customs card's sentence running one merge ahead until TASK-15043.
- **The mutation for fact (g)** (the `BELOW_FULL_DAY_NORM` entry removed) turns it red: "Unable to find an element with the text: Må ikke være lavere end en fuld arbejdsdag (7,40 timer).".
- **Vitest 1532 / 1532** with `--maxWorkers=2`; `tsc`, `lint`, `typecheck:e2e` and `build` all exit 0.

**The retirement stack, Step 5a cycle 2** (`edf06d24`):
- **Fable: APPROVED** (`.claude/reviews/S150-TASK-15041-5a-reviewer-c2.md`);
- **Codex: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15041-5a-codex-c2.raw.md`).

**What both lenses confirm:**
- **The migrator fix:** it no longer refuses a database whose profiles set only the plus cap, and it still catches its own all-NULL rows.
- **"Cannot be produced through input" is right,** so not writing the second fact is correct.
- **The five position-override facts discriminate again,** with distinct values on Mondays, each red under its mutation.
- **The comments are true, and each step stayed in its domain.**

**Codex's WARNING:** the audit-transition fact does not assert that the updated norm persisted.

**R-5a-136, the Orchestrator's ruling: Step 5a closes after cycle 2. No cycle 3.**
- **The guarantee is already pinned:** `PositionOverrideConcurrencyTests.EtagCycle_CreateThenUpdate_…` asserts 35, then 36, and is red when an update drops the norm (TASK-15041-T's T-3; Fable confirms). The audit-transition fact's subject is the version and audit trail, which it asserts.
- **Codex's NOTEs are recorded, no action:**
  - `TuplesSkipped` is not asserted in the new migrator fact;
  - a test-schema trigger could reach the defensive assertion.
- **Fable's NOTEs:**
  - **the migrator is single-run:** registered as **QUAL-290** at the merge;
  - **the facts that vary `normPeriodWeeks`** go hollow in W3 unless TASK-15072-T re-pins them on `WeeklyNormHours`;
  - **a stale line reference** at `WeeklyPayrollTests.cs:611`;
  - all collected for W3's briefs in `rulings/w3-carry.md`.

**The stack's final verdicts:** Fable APPROVED; Codex APPROVED-WITH-WARNINGS, the warning ruled. Two cycles in all.

**Step 5α dispatched** (`constraint-validator`) on `edf06d24`.

**The retirement stack, Step 5α: FAIL on item 6, ruled PASS** (`.claude/reviews/S150-TASK-15041-5alpha-c1.md`).
- **Nine items pass:**
  - every commit within authorization, including each `init.sql` and seed hunk;
  - all nine trailers match their roles' models;
  - the retirement census prints only the migrator's constant in `src`, `docker`, `tools` and `frontend/src`, and only allow-listed files in `tests`;
  - the events stay backward compatible;
  - no dependency change;
  - no shortcut;
  - the labels;
  - no secrets;
  - `api-types.ts` is exactly `gen:api`'s.
- **Item 6 failed on its letter:** `DrawFingerprintTests.cs` changed.

**R-5a-137, the Orchestrator's ruling: item 6 passes on its intent.**
- **The change is one comment** at `:54`, which the Orchestrator's own R-5a-135 ordered: "the generator formats dates with the current culture" became true after TASK-15045.
- **The check exists to protect the fingerprint SHAs and assertions.** Neither moved, and no `_rng` line changed.
- **The brief said "unchanged" where it meant "SHA literals and assertions unchanged";** the error was the Orchestrator's.
- **Also accepted:**
  - the `TASK-15041 (RQ-j)` labels on re-pinned facts;
  - TASK-15041's fixture signature edits, beyond pure deletions, on the S148 precedent;
  - `role_config_overrides` losing `norm_period_weeks` with the cap (the brief's "two retired members").

**MERGED: the retirement stack** as `a396391d` (`--no-ff`, from `edf06d24`), on master `9ae0503c`.

**In plain words:** StatsTid no longer carries flex caps that no agreement sets. An admin could change them before and nothing happened. They are gone from the code, the database, the API, the validators, the editors and the demo world.
- An institution can now choose "pay 1:1 above the cap" from the database to the screen.
- A daily credit cap below a full working day is refused, with a Danish message.
- The old one-time migrator drops the retired key by name, and no longer refuses a database holding today's profiles.

**The Orchestrator's merge items:**
- **`danish-agreements.md`:** an S150 note. The central and position-override cap rows and columns are history, and the S148 note's "keeps its central values" no longer holds.
- **`ADR-017:91`:** three overrides, not four.
- **`ADR-010:30`:** the "local ≤ central `MaxFlexBalance`" validation example is marked superseded.
- **`ADR-043`:** a note under the provisional items on the 7.40 h floor and a locally raised weekly norm (Fable c1 NOTE, unproven).
- **The plan's W3 allow-list:** entries 6 (the two frozen PreWaveOne fixtures, R-D52 Q7) and 7 (`Sprint6SecurityTests` and `Sprint7ApprovalTests`, a free-text key).
- **QUAL-290 registered (Low):** the legacy migrator is single-run.
- **`FlexBalanceRule.cs:56`, `:321`:** comment only; "the central cap is not read" now says it no longer exists.
- **`docs/generated/db-schema.md`:** regenerated (73 tables).

**The merge GATE,** on the merged tree with the merge items:
- build: 0 / 145;
- Unit 2226, DemoSeed 203, Regression `Category!=Docker` 219;
- **vitest 1532 / 1532** (123 files, two workers); `tsc` exits 0;
- **local PostgreSQL 16:** `init.sql`, `init.sql` again, then the demo seed, each exit 0;
- the four docs gates pass;
- **GOLDEN-CHECK** against `b6cfd675`: `G1-events.golden`, `G4-planinputs.golden`, `golden-legacy-smoke.sql`, `99-demo-seed.sql` (P-5's W2c cells) and the one comment in `DrawFingerprintTests.cs` (R-5a-137);
- **the retirement census:** only the migrator's constant.

**The customs card's sentence runs one merge ahead** (Fable c1 NOTE; R-5a-135). From this merge until TASK-15043's, `CustomaryDaysEditor.tsx:490` says customs are used in pay. It is recorded beside the R-D53 window and closes with it.

**The R-D53 window is still open:** a tracked Docker export is refused until TASK-15043 merges.

**Read at CI-W2 by name:**
- the migrator facts (two new, one red-first);
- the `PAY_1_1` and floor facts;
- the five re-pinned position-override facts;
- the re-pinned spec-runtime facts. These are red only until the REGEN, which is in this merge.
- M-30 runs at CI-M2.

**Carried to W3:** `.claude/plans/s150/rulings/w3-carry.md`, including the facts that vary `normPeriodWeeks`, which TASK-15072-T must re-pin.

### Wave 2c — TASK-15043, payroll records the flex (payroll-integration)

**TASK-15043 dispatched** (`payroll-integration`, worktree) from master `f992b2be`.
- **The brief:** `dispatch/TASK-15043.md`, under R-D43, R-D46, R-D52, R-D53 (Rulings 2, 3, 5 and 6), R-D55 and R-D57.
- **Its prompt names the final contracts it writes to:**
  - TASK-15031's members and null rules;
  - TASK-15040's tightened CHECK and the stretches format.
- **The two windows close at its merge:** the R-D53 window, and the customs card's sentence.
- **Baselines** (the retirement stack's merge GATE): 0 / 145, Unit 2226, DemoSeed 203, Regression 219, lock census 21 / 3.
- **Removed:** the retirement stack's worktree, after its `node_modules` junction was unlinked by PowerShell. The main checkout's copy is intact (188 entries).

**TASK-15043 returned:** `a32d81a4` on `s150-15043`, from `b9d94383`. It touches payroll's services, the two audit mappers, and `PlanInputs.cs` (comments only), plus one new file, `FlexMembershipStretches.cs`. The trailer is Opus 5.5. The report is saved verbatim as `.claude/plans/s150/reports/TASK-15043-report.md`.

**In plain words:** payroll now sends the engine three things it had frozen but never sent:
- the institution's customary days;
- whether the person was on the flex scheme over each stretch of days;
- whether they are on it the day after the month.

Before, payroll credited no customary day and treated everyone as on the scheme. **It now records the engine's flex answer** on the month's record and both export events:
- the cap outcome and the hours removed;
- every exit, with the hours forfeited and the deficit;
- the minus-cap breach and the daily excess;
- the membership as readable text.

**One new pure helper writes that text,** from the frozen membership history only and never from employment dates.

**How it is built:**
- **Requests:** `pieces[i].onFlexScheme` and `onFlexSchemeDayAfter` both come from the frozen pieces, so they always travel together. `customaryDays` is one flat list in piece order. A manifest from before wave 1 sends null and null, read as on the scheme and no exit, and `[]`.
- **Up-front vocabulary check of the frozen customs** (R-5a-127): fixed sentences naming indexes only, on forward calculations and replays alike.
- **The record writers:** the export INSERT and the corrected-record UPDATE write all nine columns in the same statement as the balances, through one binding. **Proven against the real CHECK on a local PostgreSQL 16:** 14 of 14 cases (the accepted shapes, plus four refusals with 23514).
- **The 422 keeps R-6's fixed message** (R-D53 Ruling 6). The identity holds by construction; no payroll guard re-checks it.
- **R-D57:** only `/api/payroll/calculate-and-export` (LocalAdmin or above) serializes the result. The exit date also reaches the HR audit view, and no employee-facing route carries it.

**Its gate:**
- build: 0 / 145;
- **Unit: 2225 / 2226.** The one red is `MembershipBoundaryFreezeTests.W0Manifest_…`: a replay of a pre-wave-1 manifest has no frozen timeline, so its stretches are null while the forward result's are set (contradiction 1);
- DemoSeed 203, Regression 219;
- lock census: 21 / 3;
- GOLDEN-CHECK and the `tests` diff print nothing.

**The window does not close at this commit alone.** The stub engines most Docker payroll facts use return no cap state, so a tracked export is now refused by TASK-15043's guard instead of the CHECK. It closes when TASK-15043-T updates the stubs and the stack merges.

**Found, not fixed:**
- **remarks outside its files:**
  - `ICustomaryDayReader.cs`, `IEmployeeHrFactsReader.cs` ("nothing computes with … yet");
  - `init.sql:928-930`;
  - `CustomaryDayHours.cs:31-41`;
- `RetroactiveCorrectionService.cs:33-34`, `:103-105`;
- the "week by week" remarks, for W3;
- **the same-hash re-export no-op** compares only the balance triple (`PayrollExportService.cs:815`), so the nine columns could go stale after a cap-configuration change (Low).

**R-D60, the Orchestrator's ruling at TASK-15043-T's dispatch.** It is appended to `TASK-15043-T.md`.
- **The stub engines answer like the real one,** and every window-red Docker fact is green again, by name.
- **The inherited red and its Docker twin** are re-pinned, comparing without the stretches and asserting null on replay.
- **The deviations are pinned.**
- **M-29 and M-41 are placed.**
- **The same-hash no-op** is put to this stack's reviewers.
- **The comment items are the Orchestrator's at the merge;** the "week by week" remarks go to W3.

**TASK-15043-T dispatched** (`test-qa`) on `s150-15043` at `a32d81a4`. It may run the Docker facts that matter on a local cluster.

**The Sonnet weekly limit, hit 2026-12-03 at 12:41:33Z, recorded and ruled 2026-12-07** (the date corrected at C-5 from the agent's transcript; the session sat idle in between). The first TASK-15043-T agent (`test-qa`, Sonnet) stopped on an HTTP 429: "You've hit your weekly limit · resets Dec 8, 12pm (Europe/Copenhagen)".
- **It had changed no file:** the worktree is clean at `a32d81a4`, no build lock is held, and no local cluster of its own is running. The only PostgreSQL processes are the installed service, from 2 December.

**R-5a-138, the Orchestrator's ruling: Opus stands in for the Sonnet roles until the reset.**
- **The roles affected until 8 December 12:00:** `test-qa`, `ux`, `data-model`, `constraint-validator`, `security`, `api-integration` and `trace`.
- **Waiting would stall wave 2c for a day.**
- **Why Opus is acceptable:** the model-routing rule puts implementation on "Opus and cheaper" (`docs/WORKFLOW.md` § Model Routing), so an Opus stand-in is within it. It is stronger and costs more, but changes no quality floor. The owner has accepted Opus as a stand-in when Fable was limited; this applies the same reasoning to a lower role, by analogy, not by an owner ruling.
- **Labelled honestly:** each stand-in agent signs with its own harness line (Opus), and 5α's trailer check expects Opus for those commits. The model-routing register's S150 row records the stand-in at the close.
- **Reviews are unaffected:** Fable (the `reviewer`, `adjudicator`) and Codex.

**TASK-15043-T re-dispatched** (`test-qa`, `model: opus`) on `s150-15043` at `a32d81a4`, from a clean tree. It is told to commit in pieces, so a stop loses little.

**TASK-15043-T returned, 2026-12-07** (`test-qa`, run on Opus by R-5a-138; report saved verbatim at `.claude/plans/s150/reports/TASK-15043-T-report.md`).
- **Commits on `s150-15043`:** `570fb595` (the stubs; the inherited replay red re-pinned), `dc19caf4` (the facts), `d8685eae` (corrections after a local-cluster run), `cb4bd76b` (red conditions as observed), `225ac6fa` (four leaver facts re-pinned). Each signed Opus.
- **In plain words:** the pass proves payroll's new flex recording end to end, by hand values from the spec. A month across the OK24 → OK26 change chains (March `FORFEITED` 2.00, April `NO_CAP_CONFIGURED`, April's norm 140.60 h). Every cap outcome and every way of leaving the scheme is recorded, and the record and both events always say the same thing. A month cut in two by a membership change pays the same lines as the uncut month.
- **The window, locally:** the stub engines now answer a tracked month like the real one (`StubFlexSettlement`), so the exports refused since the TASK-15040 merge pass again. On a throwaway PostgreSQL 16 cluster: the 27 new Docker facts and about 260 existing ones in the window's classes are green. Every Docker fact stays CI-pending.
- **Mutations:** M-41 (local) and M-29 (local cluster; CI-M2 is the run of record) each make the plan's named fact red; the L-series likewise.
- **Gate:** build 0 / 145; Unit 2247 (2226 + 21; the inherited red green); DemoSeed 203; Regression `Category!=Docker` 220 (219 + 1; lock census 21 / 3); GOLDEN-CHECK prints nothing; no change under `src`, `tools`, `docker`, `frontend` or `docs`.
- **Declared deviation 1, for ruling after Step 5a:** four existing leaver facts re-pinned from closing 2.5 to 0 with a `LEAVER` exit, because a stub that settles a leaver like the engine closes the leaving month at 0 (R-D50).
- **Found, not fixed** (put to the Step 5a reviewers; ruled with their findings):
  - the norm-check row's month norm ignores public holidays (`WeeklyTimelineCore.cs:278-279`: April 2026 162.80 h, where flex uses 140.60 h);
  - `RetroactiveCorrectionService.cs:680-705` still names the next month by the retired Sunday rule (routed to W3 as Q7 (b));
  - the HR-facts writer refuses a departed person (403).

**Step 5a cycle 1 dispatched on the TASK-15043 stack** (tip `225ac6fa`, base `b9d94383`, 33 files): Codex and the Fable reviewer, in parallel, with eight points to verify, including R-D60's question on the same-hash re-export no-op (`PayrollExportService.cs:815`).

**The TASK-15043 stack, Step 5a cycle 1:** Codex BLOCKED (`.claude/reviews/S150-TASK-15043-5a-codex-c1.raw.md`), Fable APPROVED-WITH-WARNINGS (`.claude/reviews/S150-TASK-15043-5a-reviewer-c1.md`).
- **Both lenses verified the core:**
  - the inputs come from the frozen manifest on forward calculation and replay;
  - the stretches always pass the CHECK;
  - the nine flex columns are written with the balances in one statement, and the record and both events agree;
  - no recorded opening differs from the one sent;
  - the hand values and M-41 and M-29 hold.

**R-5a-139, the Orchestrator's ruling** (`.claude/plans/s150/rulings/r5a139.md`):
- **The blocker (both lenses, R-D60's question):** a month re-exported unchanged in lines and balances, after a flex setting changed, answered "success" and kept a stale cap state, breach or stretches. Both lenses built a concrete case: a minus cap added (breach 5.00 left "not measured"), and a non-binding cap added (`NO_CAP_CONFIGURED` kept where `WITHIN_CAP` is true).
  - **The cure, in this stack:** the re-export compares all nine recorded flex columns as well as the balances, and a difference answers the existing 409 "use a correction".
  - **The order:** TASK-15043 cycle 2 makes the change; TASK-15043-T cycle 2 pins it red-first with the real engine and a mutation.
- **The stub's payout answer broke the identity** (Codex WARNING), by 6.5 h in one window fact. TASK-15043-T makes it consistent and gives `StubFlexSettlement` a self-check, so no stub can answer an impossible month.
- **Accepted:**
  - TASK-15043-T's four leaver re-pins (closing 0 with a `LEAVER` exit, R-D50);
  - TASK-15043's deviations;
  - the 140.60 h assertion as stated;
  - class counts in place of R-D60's by-name window list, since CI-W2 reads every fact by name.
- **Recorded, not fixed here:**
  - **Replay:** manifests written from the W2b merge to this merge replay with customs and membership they were not calculated with. R-D43's interval covers this; the marker is unreleased, and a database from that interval is reseeded.
  - **An off-scheme month chained from a non-zero closing,** exported before the earlier month's correction, hits the CHECK (500). It goes to TASK-15044-T as a named stale refusal.
  - **The norm-check month norm** goes to TASK-15073 (W3, `w3-carry.md`).
  - **The retired Sunday rule** stays with W3.
  - **The HR-facts writer refusing a departed person** becomes QUAL-291 at the merge, for the owner.
  - **The catalog's reading rule (ii)** is extended at the merge.
- **Cycle 2 dispatched:** TASK-15043 (`payroll-integration`, resumed) first.

**TASK-15043 cycle 2 returned** (`a88ace3e`, `payroll-integration`; report `.claude/plans/s150/reports/TASK-15043-c2-report.md`).
- **The change:** the same-hash re-export now compares the nine recorded flex columns beside the balances. A difference answers the existing 409 with a reworded sentence ("a different flex balance or recorded flex outcome … use a correction"). One file, `PayrollExportService.cs`.
- **No dead end:**
  - a month with no EMPLOYED day never reaches the compare (no flex write);
  - `UNTRACKED` against a ledger record was already refused;
  - wherever the new 409 fires, a correction rewrites the nine with the balances, and the next re-export is the no-op.
- **Proof on a local PostgreSQL 16 probe:** 12 of 12 at `a88ace3e`. On the old file, the four changed-outcome cases answered 200 with the stale record.
- **Gate:** build 0 / 145, Unit 2247, DemoSeed 203, Regression non-Docker 220.
- **For the merge:**
  - `Program.cs:587-589`'s route comment gains "or recorded flex outcome".
  - **Noted:** the 409 sends a LocalAdmin to `/recalculate`, which only a GlobalAdmin may run (ADR-034, existing).
- **TASK-15043-T cycle 2 dispatched** (resumed, Opus by R-5a-138): the compare's Docker facts red-first, the triple-only mutation, and the stub's identity with a self-check.

**TASK-15043-T cycle 2 returned** (Opus by R-5a-138; `a202af1a`, `d99a6546`, `16668329`; report `.claude/plans/s150/reports/TASK-15043-T-c2-report.md`).
- **The re-export compare, pinned end to end** with the real engine on months with no hours (R-54: only a month with no lines can be a same-hash re-export). Five facts in `FlexReExportCompareTests`:
  - (a) a minus cap added: breach 12.80, 409, record unchanged; the correction records it, and the next re-export is the no-op;
  - (b) a non-binding plus cap: `WITHIN_CAP`, 409;
  - (e) a weekend moved off the scheme: only the stretches text moves, 409;
  - (c) unchanged, and (d) `UNTRACKED`: still 200.
  - (a), (b) and (e) were red on the old file, each answering 200 with the stale record.
- **Mutations:**
  - L-13, the compare reduced to the triple: exactly (a), (b) and (e) red; 51 sibling facts green.
  - L-14, an over-strict compare: (c), (d) and (a)'s after-correction step red.
- **The stub:** the identity holds under a payout; the action comes from the fact's configuration; `StubFlexSettlement` refuses any impossible answer. 176 of 176 green on a local cluster.
- **Gate:** build 0 / 145, Unit 2247, DemoSeed 203, Regression non-Docker 220, lock census 21 / 3, GOLDEN-CHECK silent, only `tests/**`.
- A stray empty `StubFlexSettlement.cs.new` came in with `a202af1a`; it was removed in `16668329`.

**Step 5a cycle 2 dispatched** on tip `16668329` (`git diff 225ac6fa..16668329`, 10 files): Codex, and the Fable reviewer resumed.

**The TASK-15043 stack, Step 5a cycle 2 on `16668329`: both APPROVED.**
- **Codex: APPROVED, with four confirming notes** (`.claude/reviews/S150-TASK-15043-5a-codex-c2.raw.md`):
  - its cycle-1 BLOCKER is cured: all nine fields match the INSERT's bindings, with the right comparison semantics;
  - no correction dead end;
  - the hand values hold;
  - its cycle-1 WARNING is cured: every stub answer checks the identity.
- **Fable: APPROVED** (`.claude/reviews/S150-TASK-15043-5a-reviewer-c2.md`), with two notes:
  - **NOTE 1, a correction to R-5a-139 item 1's example.** "Fable's case" described a June with hours worked. Every calculation stamps its lines with its own manifest id, so a month with lines always meets the "different content" 409 first (R-54). The defect, and the widened compare, concern months with no pay lines only, which is how TASK-15043-T built its facts. The ruling stands; its example is corrected here.
  - **NOTE 2 (unproven):** the `UNTRACKED` all-null-nine clause cannot be made red, because the CHECK already implies it. It is kept as defence in depth.

**R-5a-140, the Orchestrator's ruling:**
- Cycle 2 closes Step 5a for the stack: two cycles, of a cap of five.
- Fable's NOTE 1 is recorded above.
- NOTE 2 is accepted as stated.

**5α dispatched** (`constraint-validator`, on Opus by R-5a-138), with the trailer exception for the eight TASK-15043-T commits.

**The TASK-15043 stack, Step 5α: PASS** (`.claude/reviews/S150-TASK-15043-5alpha-c1.md`; `constraint-validator` on Opus by R-5a-138). All ten items and the AGENTS.md checks pass:
- every commit within authorization (`PlanInputs.cs` comment lines only);
- all ten trailers as expected (TASK-15043-T's eight Opus by R-5a-138);
- the events unchanged in this range (the ten members came with TASK-15040);
- no dependency change, and the builder pure;
- payroll copies the engine's flex figures and computes none;
- no golden moved;
- no shortcut;
- the labels;
- no secrets;
- no stray file at the tip.

**The validator's brief contradictions:**
- item 3's premise: no event members were added here; the check passes, but trivially;
- the class label is spelt `S150 / TASK-15043-T`.

**Recorded, not a finding:** the add-and-delete pair of the stray `.new` file stays in branch history.

**The Orchestrator's slip, recorded.** Preparing the merge items, a "dry run" of the merge-items script wrote its edits into the stack's worktree. The dry-run guard was missing on one write.
- The edits sat uncommitted for about a minute, in 7 files, and were the merge items only.
- They were checked and restored with `git checkout`; the tip `16668329` never changed.
- The validator was told. It confirms it read every file at the commit level, none from the working tree.

**MERGED: the TASK-15043 stack** as `468929b0` (`--no-ff`, from `16668329`), on master `32e32b89`.

**In plain words:** payroll now hands the rule engine everything ADR-043's monthly flex settlement needs, and keeps what it answers.
- **What payroll sends:**
  - the institution's customary days, as frozen in the month's proof;
  - whether the person is on the flex scheme over each part of the month, and the day after it.
- **What it keeps:** the engine's flex answer, on the month's record and on both export events. That covers:
  - the cap state;
  - the hours removed;
  - any exit from the scheme;
  - the minus-cap breach;
  - the daily-cap excess;
  - the month's membership stretches, which TASK-15044 will compare to catch a month whose history changed after it was paid.
- **The re-export:** a month re-exported unchanged no longer hides a changed flex outcome behind a false "success"; it asks for a correction.

**The R-D53 window is CLOSED.** Since the TASK-15040 merge (`9179a48c`), tracked exports in the Docker facts had been refused. The stub engines now answer like the real one, so they pass again.
- **The local evidence:** the window's classes are green on a local PostgreSQL 16 cluster (TASK-15043-T).
- **The run of record is CI-W2,** which reads every window fact by name.
- **The customs card's sentence** (`CustomaryDaysEditor.tsx:490`, "used in pay") ran one merge ahead from the retirement stack; it is true from this merge.
- **Replay is covered by the same interval** (R-5a-139 item 5): a manifest written between the W2b merge and this one replays with customs and membership it was not calculated with. `monthly-norm-v1` is unreleased, and a database from that interval is reseeded, not replayed.
- **R-D53 condition 2 is lifted:** a CI run may again be based on master.

**The Orchestrator's merge items** (R-D60; R-5a-139):
- **Remarks made false by this stack, comment only:**
  - `ICustomaryDayReader.cs` and `IEmployeeHrFactsReader.cs` ("nothing computes with … yet", "once … reaches pay");
  - `init.sql`'s `customary_days` remark ("no pay arithmetic uses it yet");
  - `CustomaryDayHours.cs` ("refused by name": payroll answers its fixed refusal, R-6);
  - `RetroactiveCorrectionService.cs`'s two ADR-013 remarks (the retired `FlexBalanceRule` hand-off, now the engine's monthly settlement);
  - `Program.cs`'s 409 remark ("or recorded flex outcome").
- **The audit-projection catalog:**
  - both rows say the ten members are mapped since TASK-15043, each left out when null, with `exits` a list, never empty;
  - reading rule (ii) now says an absent flex member on a no-employed-day correction means "unchanged", not "cleared".
- **QUAL-291 registered (Medium, open for the owner):** the HR-facts routes refuse a departed person. Should HR's routes be terminated-inclusive, as payroll's calculate route is?

**The merge GATE,** on the merged tree with the merge items:
- build: 0 / 145;
- Unit 2247, DemoSeed 203, Regression `Category!=Docker` 220;
- **local PostgreSQL 16:** `init.sql`, `init.sql` again, then the demo seed, each exit 0;
- the four docs gates pass;
- **GOLDEN-CHECK** against `32e32b89` prints nothing;
- **vitest not re-run:** no `frontend` file changed since `a396391d`, where it measured 1532 / 1532.

**Read at CI-W2 by name:**
- the 27 new and the re-pinned Docker facts (TASK-15043-T and its cycle 2);
- every window class.
- **M-29 runs at CI-M2.**

**Carried:**
- to TASK-15044 (`rulings/w2c-carry-to-15044.md`): the off-scheme chain order, and the order of the compare against the walk;
- to W3 (`rulings/w3-carry.md`): the norm-check month norm (TASK-15073) and the "week by week" remarks.

**TASK-15044 dispatched from master `749d841c`** (`payroll-integration`, its own worktree; brief `dispatch/TASK-15044.md`, with R-D52, R-D57 and the new R-D61 appended).

**R-D61, the Orchestrator's dispatch ruling** (`.claude/plans/s150/rulings/d61.md`). The brief was drafted at `a2c5b9a3`, before TASK-15040 and TASK-15043 existed, so R-D61 reconciles it with master:
- **the names as merged:**
  - the columns `flex_membership_stretches`, `flex_exit_kind` and `flex_exit_date`;
  - the builder `FlexMembershipStretches.Cut`, with its window `[X's first day, X's last day + 1]` and its three refusals;
  - where admission, the recheck, `FlexLedgerWriteFor` and `MembershipWindow` now sit;
- **an order to resolve:** the membership window is computed after admission's walk today. Admission must take its timeline from the rows it already holds, never from a second read.
- **the baselines:** build 0 / 145, Unit 2247, DemoSeed 203, Regression non-Docker 220, lock census 21 / 3;
- **R-5a-139's two carries:** the off-scheme month chained from a non-zero closing must be named stale, never a 500; and the order of the walk against the same-hash re-export compare.
- **TASK-15044-T follows on its branch,** as a `test-qa` task: on Opus by R-5a-138 if dispatched before the Sonnet reset (2026-12-08 12:00), on Sonnet after it.

**TASK-15044 returned** (`588cc5a0`, `payroll-integration`; report `.claude/plans/s150/reports/TASK-15044-report.md`).
- **In plain words:** before a month is calculated or corrected, payroll now checks every paid month, oldest first. It asks whether today's flex-scheme history, cut to that month's days and the day after, gives exactly the text the month was paid on. The first month that does not is named `payroll-prior-month-stale`. Its correction rewrites the text, and the next attempt names the next one.
  - **No false alarm:** an employment-date correction changes no text.
  - **No dead end:** a month with no employed day is never named, and its successor is named instead.
- **As built:**
  - the walk runs from the ledger start S, S included, to M − 1;
  - inside a month, the stretches are compared before the link;
  - the body sentence is widened, fixed and value-free;
  - the texts appear only in the diagnostic;
  - admission builds the timeline from the HR-facts rows it already holds (one argument added at `AdmitAsync`, declared);
  - the under-lock recheck uses the timeline carried on `FlexOpening`, which reaches the correction route without touching its file;
  - a new `payroll-ledger-changed` arm answers a ledger start that appeared since admission.
- **R-5a-139's carries:**
  - July calculated before June's correction is now named stale at admission; the links alone gave the CHECK's raw 500;
  - the walk runs at admission, before the same-hash compare, and never judges M's own record.
- **Proof on a local PostgreSQL 16 probe:** 18 of 18 (the simple case, the undo, the date correction, the no-employed-day case, carry 1, null and explicit-on rows, and the deep sequence).
- **Gate:** build 0 / 145; Unit 2244 of 2247; DemoSeed 203; Regression non-Docker 220; lock census 21 / 3; GOLDEN-CHECK silent; three `src` files only.
  - **The three Unit reds, plus twelve Docker facts expected red, share one cause:** the test helpers seed ledger records without stretches, so the walk now names the seeded month. That is TASK-15044-T's repair.
- **Remarks made incomplete outside its files, for the merge:**
  - `FlexLedgerRefusalException.cs`;
  - `IFlexLedgerReader.cs`;
  - `PeriodCalculationService.cs:757-765`;
  - `FlexLedgerReadRepository.cs:55`;
  - ADR-034's D4 note.

**R-D62, TASK-15044-T's dispatch ruling** (`.claude/plans/s150/rulings/d62.md`):
- TASK-15044's deviations are accepted, and those that change behaviour are pinned;
- the fifteen reds are repaired with each fact's intent kept, and the twelve Docker ones are run on a local cluster;
- the R-5a-139 carry becomes a Docker fact, failing on master as the 500;
- the order of the two checks is pinned;
- the mutation spots M-26, M-27, M-28 and M-42.

**TASK-15044-T dispatched** (`test-qa`, on Opus by R-5a-138; the reset is 2026-12-08 12:00) on `588cc5a0`.

**TASK-15044-T returned** (tip `d40909df`; `test-qa` on Opus by R-5a-138; report `.claude/plans/s150/reports/TASK-15044-T-report.md`). Five commits on `588cc5a0`, all under `tests/**`.
- **In plain words:** the stale-month refusal is now proven end to end through payroll's own routes, with real months.
  - It names the right month in every shape the refinement lists: the undo, the simple case, the deep case, the late undo, the interior-old case, and a change inside the ledger's first month.
  - It raises no false alarm when an employment date is corrected, the overtime regime alone changes, or "not recorded" becomes an explicit "on".
  - It never leads to a dead end: a month left with no working day is skipped, and the month after it is named.
- **R-D62's fifteen reds, one cause:** the in-memory ledger seeds carried no stretches, so the walk named the seeded month. Each seed now carries its month's true history: the default all-on text, or the cut of the fixture's own history where the membership changes inside the month. Every change carries `// S150 R-D62:`.
  - **`MembershipRecheckTests` keeps its intent.** The edit still comes after the calculation, so the pay-inputs recheck is still the refusal it names, with its assertions unchanged.
  - **On a local PostgreSQL 16 cluster:** the twelve Docker facts are red at `588cc5a0` with the `'(none)'` diagnostic, and green at the tip.
- **New facts:**
  - `StaleMonthComparisonTests`: 12 Unit facts. They cover predicates (i) and (ii), S included, raw and no-employed-day months skipped, the earliest month named, the value-free body, the order inside a month, one HR read per calculation, and the recheck's three arms. That includes the correction route's stretch compare (deviation 2).
  - `StaleMonthWalkTests`: 14 Docker facts, CI-pending. Ten fail on master and four hold on master (no false alarm).
  - **R-5a-139 carry 1:** July is refused naming June, with nothing written. On master it is the raw 500 (`23514 … payroll_export_records_balances_paired`).
  - **Carry 2:** a re-export of July with a stale June is refused, never the same-hash 200.
- **Deviation 3's arm** (`payroll-ledger-changed` for a ledger start that appeared since admission) is reached in Docker by the existing race fact `FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_…`.
- **Deviation 5:** the public 3-argument `Derive` has no caller in `src`. Both production calls pass five arguments.
- **Mutations** (a detached probe worktree, the local cluster):
  - M-26's unique red is `InteriorOld`;
  - M-27's is `EmploymentDateCorrection_UnchangedMembership_RefusesNothing`;
  - M-28's is `ChangeInsideLedgerStartMonth_NamesS`;
  - M-42's is `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`;
  - the eight local probes L-1 to L-8 each turned exactly their listed facts red. CI-M2 is the run of record.
- **Wide local run at the tip:** 272 of 272 across 41 classes. Eight classes that build their own container were rerun pointed at the local cluster.
- **Gate:** build 0 / 145; Unit 2259 (2247 + 12); DemoSeed 203; Regression `Category!=Docker` 220; lock census 21 / 3; GOLDEN-CHECK silent; nothing outside `tests/**`.
- **Brief contradictions, for the reviewers:**
  1. The leaving month itself can never be named: under single-spell storage no later month has an employed day. The leaver fact pins the leaver's earlier month instead.
  2. The recheck's arms need no real transaction. They are pinned in Unit with stand-ins, and in Docker through the race fact.
  3. January is exported first in REF:304 and REF:306, so that the ledger start precedes the changed month (R16).
- **Not built:** a Docker race for the correction route's under-lock stretch compare. A membership write takes the pay-inputs lock exclusively, so it cannot commit between a correction's lock and its recheck. That compare is pinned in Unit.

**Step 5a, cycle 1, on the TASK-15044 stack** (`567cadb1..d40909df`, 12 files), both lenses dispatched in parallel:
- Codex: `.claude/reviews/S150-TASK-15044-5a-codex-c1.raw.md`;
- the Fable `reviewer`: `.claude/reviews/S150-TASK-15044-5a-reviewer-c1.md`.

**Put to both lenses:**
- false refusals and misses;
- whether a ledger record with null stretches is reachable (TASK-15043's deviation 6);
- admission's timeline as the frozen one;
- the recheck's arms;
- the public 3-argument `Derive`;
- the two carries;
- where the diagnostic's HR texts go;
- whether each repair keeps its fact's intent;
- the mutation uniqueness claims;
- the three brief contradictions.

**The TASK-15044 stack, Step 5a cycle 1: both lenses APPROVED.**
- Codex: APPROVED, one NOTE (`.claude/reviews/S150-TASK-15044-5a-codex-c1.raw.md`).
- Fable: APPROVED, seven NOTEs (`.claude/reviews/S150-TASK-15044-5a-reviewer-c1.md`).

**In plain words:** both reviewers traced the stale-month check independently and found no case where it names the wrong month, misses a stale one, leads HR into a correction that cannot help, or crashes instead of refusing. The notes are hardening and record-keeping, not defects.

**R-5a-141, ruled** (`.claude/plans/s150/rulings/r5a141.md`):
1. **The links-only `Derive` is internal now** (both lenses).
   - The old three-argument version skips the membership comparison. It is now `internal`, and its remark says it is for tests only.
   - The Orchestrator made the change under the Small Tasks Exception: `2ab5ccec`, on the stack's branch, before 5α. Build 0 errors; Unit 2259 / 2259.
   - **Residual, recorded:** code inside the payroll project can still call it. Its remark names the danger, and each review's census catches a new caller.
2. **A leaver's final month is never named** (Fable NOTE 2). No later month follows it, so nothing chains from it, and HR learns of a membership change inside it only through the worklist row. This is recorded on HRP-030 at the merge.
3. **A transient false "stale"** (NOTE 3): a month corrected milliseconds before admission reads the records can be named once. Nothing is written and a retry passes. Accepted.
4. **The log line carries membership dates beside the employee id** (NOTE 4). QUAL-151 gains this as item (5) at the merge.
5. **The timeline is built in two places** (NOTE 5). Admission and the freeze are equal by argument, pinned for case 4a. Making the freeze reuse the opening's timeline would reach past R-D52 Q12's two methods. Accepted and recorded.
6. **The two R5 Docker facts have no executed red** (NOTE 6). CI-M2 also runs M-38 and reads them red: an extra reading, not a uniqueness claim. Recorded in the new `.claude/plans/s150/rulings/ci-w2-m2-carry.md`, which lists every W2c fact and mutation CI-W2 and CI-M2 must read by name.
7. **`PeriodCalculationService.cs:137-148`'s class remark** gains the stretch comparison at the merge (NOTE 7).

**Step 5α dispatched** (`constraint-validator`, on Opus by R-5a-138) on the range `567cadb1...2ab5ccec`.

**The merge items are prepared and tried on a scratch copy** (never the reviewed worktree):
- the five remarks TASK-15044 found incomplete, plus NOTE 7's;
- ADR-034: a D4 note of 2026-12-07 (the walk compares membership), and D3 item 3 naming R-5a-139's widened compare;
- HRP-030, the stale-month hand-off (O-7);
- QUAL-151's item (5).

**The TASK-15044 stack, Step 5α: PASS** (`.claude/reviews/S150-TASK-15044-5alpha-c1.md`; `constraint-validator` on Opus by R-5a-138). All twelve items and the nine AGENTS.md checks pass:
- every commit stays within its authorized files: `PeriodCalculationService.cs` only in the two methods and the declared call line, `PayrollExportRecordRepository.cs` only in the record reader;
- all seven trailers as expected (TASK-15044-T's five, Opus by R-5a-138; the Orchestrator's `2ab5ccec`);
- no event, project reference or flex arithmetic added; the walk pure and ordinal;
- no golden moved; no shortcut;
- the refusal's body value-free, with the texts only in the log (`Program.cs:1168-1177`);
- the links-only `Derive` internal, with no `src` caller;
- the labels; no secrets; no stray file.

**Observed, not findings:**
- `FlexLedgerOpening.cs:291` still said "the public overloads", plural, after `2ab5ccec`. Fixed as a merge item.
- The internal counter-seam overload also compares no stretches. It is the same residual R-5a-141 item 1 records.
- `2ab5ccec`'s remark cites its ruling. Kept.

**MERGED: the TASK-15044 stack** as `370f1b9a` (`--no-ff`, from `2ab5ccec`), on master `561d6931`.

**In plain words:** payroll now refuses to build on a month whose flex-scheme history changed after it was paid.
- **How it works:** before any month is calculated or corrected, payroll checks every paid month, oldest first, against today's history. It names the earliest that no longer matches. HR corrects that month, and the next attempt names the next one, until the chain is clean.
- **What it doesn't do:**
  - An employment-date correction or a regime-only edit names nothing.
  - A month with no working day is never named; the month after it is.
- **Two earlier gaps are closed:**
  - an off-scheme month calculated before its predecessor is corrected now gets a named refusal, not a database error;
  - a re-sent month can no longer pass as "nothing changed" while an earlier month is stale.

**The Orchestrator's merge items** (`194ed27c`; comment and docs only):
- **Remarks made incomplete:**
  - `FlexLedgerRefusalException.cs`, the stale kind and its constant;
  - `IFlexLedgerReader.cs`;
  - `PeriodCalculationService.cs`: the class remark (R-5a-141 item 7) and the outcome's `FlexOpening`;
  - `FlexLedgerReadRepository.cs`, the CHECK remark;
  - `FlexLedgerOpening.cs`'s "public overloads".
- **ADR-034:**
  - a D4 note of 2026-12-07: the walk compares membership, S included, before the link;
  - D3 item 3 now names R-5a-139's widened same-hash compare. That remark was missed at the TASK-15043 merge.
- **HRP-030 registered** (O-7): correcting a paid month whose flex-scheme membership changed afterwards. It records:
  - the trigger, the roles (HR changes the membership; GlobalAdmin recalculates) and how it surfaces (the worklist row and the named 409);
  - the order of correction;
  - the leaver's final month, which is never named (R-5a-141 item 2);
  - NOT READY: no deadline source.
- **QUAL-151 item (5):** the diagnostic logs membership dates beside the employee id.

**The merge GATE,** on the merged tree with the merge items:
- build `--no-incremental`: 0 / 145;
- Unit 2259 (2247 + 12), DemoSeed 203, Regression `Category!=Docker` 220;
- the lock census 1 / 1 (21 exclusive and 3 shared);
- the four docs gates pass;
- **GOLDEN-CHECK** against `567cadb1` prints nothing.

**Not re-run, with reasons:**
- **vitest:** no `frontend` file changed since `a396391d`, where it measured 1532 / 1532.
- **`init.sql` on the local cluster:** no `docker` file changed in this stack.

**Read at CI-W2 and CI-M2 by name:** `.claude/plans/s150/rulings/ci-w2-m2-carry.md`. That covers:
- the 14 new and 12 repaired Docker facts;
- the race fact;
- M-26, M-27, M-28 and M-42;
- M-38's extra reading.

**Wave 2c is COMPLETE:**
- the TASK-15040 stack (`9179a48c`);
- the retirement stack (`a396391d`);
- the TASK-15043 stack (`468929b0`);
- the TASK-15044 stack (`370f1b9a`).

**Next: W2d.** Its eight briefs are not yet drafted: TASK-15050, -T, 15051, -T, 15052, 15053, 15054, -T. The `planner` drafts them now, from master `194ed27c`, by W2c's method. The request names every W2d carry the sprint log holds.

### Wave 2d — the briefs

**The W2d briefs returned** from the `planner` (Opus 5.5), drafted at master `b52b35cf`.
- **Eight briefs,** 350 to 586 lines each, in `.claude/plans/s150/`: TASK-15050, -T, 15051, -T, 15052, 15053, 15054 and -T.
- **The report** is saved verbatim as `.claude/plans/s150/reports/W2d-briefs-planner-report.md`. The agent's own report file is not written; its standing instructions forbid it.
- **Integrity:** the 43 earlier briefs are byte-identical to the hashes taken before drafting.
- **The anchors:** 133 anchors (93 in the plan, 22 in r3.1, 7 in r2, 8 in `docs/AGENTS.md`, 3 in the refinement adjudication c1), each checked at both ends.
- **Live quotes:** 30 sprint-log quotes, each found by its text, and 10 from other live files.

**In plain words:** W2d makes the screens and the Backend agree with the payslip.
- holidays are worth 0;
- a customary day is credited first;
- a closure day shows its debit;
- days off the flex scheme leave the flex total;
- the figures the engine now records (cap state, forfeited hours, exits) appear on the balance summary, the team overview and HR's view.

**The planner found 11 contradictions between the plan and the code.** Those that change work:
- **The balance summary** lives in `BalanceEndpoints.cs`, which no shared-file row lists; the plan's lines point at the team overview.
- **The vacation counter ignores customary days** (`QuotaUseDeriver.cs:193-195`), though AC-2.13 needs "custom first", and the file is in no W2d list.
- **Customs are read only on a separate connection** (`CustomaryDayRepository.cs:32-49`), so TASK-15051's re-derivation could not see a custom its own transaction just wrote.
- **F14 and QUAL-BF-013 live in `HrBackdateWorklistRepository.cs`,** which TASK-15051 is not given.
- **The parity test sits under `frontend/`,** so only TASK-15052 can update it. That confirms the stack must merge together.
- **HR's note "Ingen beløb ændres endnu"** ("no amount changes yet", `HrFactsSection.tsx:36-37`) has been false since W2c.

**Its 13 questions, each drafted as its lean,** go to the `adjudicator` (Fable), together with the contradictions that change file grants. The ones that matter most:
- **an earlier owner ruling:** S145 Q-1, under which the screens use the month-end part-time fraction, against AC-2.1 and QUAL-226, under which the screen equals the payslip when the fraction changes mid-month;
- **academic staff:** one norm call for every norm model;
- **the file grants:** `QuotaUseDeriver.cs`, a `(conn, tx)` customs read, `HrBackdateWorklistRepository.cs` and `BalanceEndpoints.cs`;
- **the spec questions:**
  - a clock-time custom with no office-hours window;
  - the recurring custom's window rule;
  - whether a part-day closure counts at the send check.

**No W2d task is dispatched before the adjudication is ruled.**

**The W2d adjudication** (`adjudicator`, Fable 5.2, at `b52b35cf`; `.claude/reviews/S150-W2d-adjudication.md`; verdict RULED-WITH-OWNER-QUESTIONS).
- **The planner's leans:** ten of its thirteen stand, most with a precision added, and three are amended.
- **Five defects the planner did not list:**
  - **A leaver's exit date is an employment date,** which ADR-040 D7 bars from employee-facing responses. It is served null for a `LEAVER` exit (W2d-14).
  - **An open-ended recurring custom has no last day.** The customs writer's re-derivation walks stored quota rows, never the custom's open reach (W2d-15).
  - **RQ-g direction 1 needs a profile read** for a custom that names no agreement. TASK-15051 is granted one read-only method (W2d-5).
  - **A second copy of "the custom of the day"** would remain in the send check. TASK-15051 routes it through TASK-15050's function (W2d-16).
  - **Two stale markers and one remark:** `shortcut(QUAL-BF-017)`, the F13 line, and `DailyNormCalculator.cs:378-417` (W2d-3, W2d-15, W2d-16).

**R-D63: the adjudication is adopted** (`.claude/plans/s150/rulings/d63.md`, which pastes it in full, because the adjudication file is gitignored). Rulings W2d-1 to W2d-18 bind the briefs they name. **In plain words:**
- **One count for every day** (W2d-2, W2d-3): the Backend calls the same month-norm and planned-hours functions as the engine, for every kind of staff. Each day uses its own part-time fraction.
- **The vacation counter credits a customary day first** (W2d-1), as payroll does.
- **A clock-time custom with no office-hours window:** the day is shown as marked with its hours unknown, never as a guessed figure and never as a server error (W2d-4).
- **The window rule for a clock-time custom** (W2d-7): every local profile in its scope must have an office-hours window on every weekday it can fall on. No profile counts as no window.
- **A part-day closure does not excuse an empty day** at the send check (W2d-8).
- **QUAL-BF-013 is upgraded now** (W2d-6). HR's worklist lists a customary-day change only where that custom is the one that counts for the person that day, and the person is employed. Where either cannot be decided, the day is listed.
- **The team overview's access criterion is reworded** (W2d-12). It filters by roster rather than answering 403 per person, so the fact pins three things: an Employee gets 403; an outside leader gets no row; an unsent month carries null.
- **HR's balance before an off-change** comes from the existing balance summary (W2d-11). No HR-facts route is touched.

**The plan is amended to match** (`PLAN-s150.md`, revision "Final + 2"):
- TASK-15051's row gains F14, QUAL-BF-013 and three narrow file grants, and is now size M–L;
- TASK-15054-T's 403 criterion is reworded;
- the shared-file table orders W2d's files, and gains rows for `BalanceEndpoints.cs`, `QuotaUseDeriver.cs`, `CustomaryDayRepository.cs` and the Backend's `Program.cs`.

**Told to the owner, not asked** (the adjudication's "Told" list):
1. **The screens' "hours expected" use each day's own part-time fraction,** as the payslip does. This replaces the S145 Q-1 answer of 2026-10-14 (the fraction at month end).
   - **Why this is not a new question:** Q-1 asked *when* the screens would use a fraction. ADR-043 D1, which the owner accepted on 2026-10-29, says one month-norm function serves payroll and the screens and closes QUAL-226. S148 kept the month-end answer only "until stage 1", and S150 is stage 1.
   - **Recorded for O-7:** ADR-043's "Supersedes" header must name Q-1.
2. **Academic staff now see a daily norm and a flex difference,** and their vacation day is planned from the configured weekly hours, as pay does. This is a labelled default (provisional item 4).
3. **A recurring "off from a clock time" custom** needs an office-hours window on all five weekdays.
4. **A part-day closure** does not excuse an empty day at the send check.
5. **A leaver's exit** is shown with its month, never its day.
6. **"The month's exits"** on screen are the last exit and the month's totals.
7. **HR's worklist** no longer lists a customary-day change on a day another custom outranks, or on a day the person was not employed.
8. **The HR-facts note is reworded.** The old "Ingen beløb ændres endnu" ("no amount changes yet") was false.

**Owner question OQ-W2d-1, open and not blocking: should HR be able to see a departed person's flex settlement?**
- **Today:**
  - the leaving month's flex is recorded when the month is exported, normally after the last day;
  - from six days after that day, HR's reads of the person answer "not found";
  - the leaver list holds only months not yet approved.
- So a leaver's negative balance is in the payroll record, the export and the audit trail, but on no HR screen. The refinement says "recorded and shown to HR".
- **The options:**
  - **(a)** build an HR surface for it after W2d;
  - **(b)** register it and decide it together with QUAL-291 (HR cannot correct a departed person's flex membership), because both turn on one question: what HR may do with someone who has left.
- **The adjudicator leans (b).**
- **Meanwhile:** W2d builds no such surface, and HRP-027 is to read "recorded; shown to HR only while the person is in scope".

**TASK-15050 dispatched** (`backend-infrastructure`) from master `800dbf99`, with R-D63 appended to its brief.

### Wave 2d — TASK-15050, the Backend's month norm (backend-infrastructure)

**TASK-15050 returned** (`f19b55ee`, on `800dbf99`; report `.claude/plans/s150/reports/TASK-15050-report.md`). 11 files, all within R-D63's grants.

**In plain words:** the Backend now counts a day the way payroll does.
- **The Skema screen:** a weekday public holiday is worth 0. The month figure counts each day at its own part-time fraction. Academic staff get the same norm as pay.
- **The save's day bound, the vacation divisor and the quota count** all use pay's planned-hours figure, and a paid customary day takes its share first.

**As built:**
- **one call each,** as the engine makes: `MonthNorm.ForDay` for the norm and `PlannedHours.ForDay` for the planned hours, for every norm model. `AcademicDayHours` and its fixed 37 are gone (R-5a-19, W2d-2);
- **a new `CustomOfTheDay` service** with payroll's keys. TASK-15051 will route the send check through it (W2d-16);
- **the custom resolved inside `DeriveUseAsync`,** its signature unchanged (W2d-1);
- **a clock-time custom with no window** served marked with null hours, and counted as 0 credit (W2d-4);
- **the month read serves `days[]`** (planned hours, the closure flag, the custom's unclipped hours, the day's flex membership) and each absence row's `creditedHours`;
- **`shortcut(QUAL-BF-001)` retired;** worked hours still rounded where R-5a-33 says.

**Worked days, by hand:**
- Thursday 14 May 2026, a holiday: norm 0, planned 0.
- An `OFFICE_HOURS` day with an 08:00–15:30 window at fraction 0.5: planned 3.75, norm 3.70.
- A whole paid customary day with 3 h typed: credit 4.40, difference 0.

**Gate:** build 0 / 145; Unit 2259; DemoSeed 203; Regression `Category!=Docker` 220; lock census unchanged; GOLDEN-CHECK silent; no test, frontend, docs, docker or tools file.

**Eight CI-only facts turn red, each for an intended cause.** They are TASK-15050-T's, except the e2e, which is TASK-15052's:
- the screens' month figure with a fraction change: 81.40 becomes 118.40 (W2d-3);
- April 2026's norm: 162.80 becomes 140.60 (three holidays);
- two year-overview facts;
- the month read's key set gains `days`;
- the dated-record parity test;
- **a smoke fact** that books vacation on the first weekday of the year. When that is New Year's Day, the save now answers 422;
- **the e2e `skema-registration.spec.ts`,** which can land on a holiday about once in 40 runs.

**One fact is green for the wrong reason.** It posts on Easter Monday 2026, which is now refused as a non-working day rather than for exceeding the quota.

**Declared deviations, for the reviewers:**
- the child's-sick chain treats a day whose paid custom fills the planned day as used up;
- the refusal body gains `customaryDayCredit`;
- a weekday holiday with no dated record no longer fails the month;
- the comment-only edits run a few lines past their granted ranges.

**Two new shortcuts:**
- one customs read per re-derived day (`ConsumptionCalculator.cs:274`);
- one HR-facts read per day of the month read (`SkemaEndpoints.cs:737`).

Both are Low, and registered at the merge.

**Found, not fixed:**
- `ApprovalEndpoints.cs:1355-1376`'s fallback remark, for TASK-15054;
- `IPartTimeFractionBatchReader.cs:7`, a merge item;
- `fullDayNormAtMonthEnd` can mislead under office hours (3.70 against 3.75);
- **a care or senior day cannot be booked on a day with a part-day paid custom,** because the full-day guard demands the whole planned day while the bound allows the planned day minus the custom. This is the same consequence as the owner's 2026-11-10 ruling on worked hours.

**R-D64, TASK-15050-T's dispatch ruling** (`.claude/plans/s150/rulings/d64.md`):
- R-D63 settles the brief's three open points (107.30; 6.00; null and 200);
- the six CI reds and the smoke fact are re-pinned from the spec; the e2e goes to TASK-15052;
- the Easter Monday fact moves to a working day and asserts the quota reason;
- TASK-15050's deviations are pinned;
- the stale test comments are corrected;
- M-34 runs on a local cluster.

**TASK-15050-T dispatched** (`test-qa`, on Opus by R-5a-138; the reset is 2026-12-08 12:00) on `f19b55ee`.

### Wave 2d — TASK-15050-T, the tests (test-qa, on Opus by R-5a-138)

**TASK-15050-T returned** (`c60a41d2`, three commits on `f19b55ee`: `3dbd315d`, `5158274d`, `c60a41d2`; report `.claude/plans/s150/reports/TASK-15050-T-report.md`). Only files under `tests/` changed, 16 of them.

**In plain words:** the tests check that the screen and the payslip now agree, day by day.
- **A May with two public holidays and a part-time change on the 18th:** 107.30 h on both sides.
- **An empty closure day:** −7.40 on both sides.
- **Ten days off the flex scheme:** +8.40 on both sides.
- **An academic on a 30 h week:** 6.00 h planned per day.
- **An office-hours half-timer:** 3.75 h planned, with the norm staying 3.70.

They also check that the save refuses what pay would clip: paid absence on a public holiday, paid absence on a fully credited customary day, and unpaid leave beyond the day's room.

**As built:**
- **Unit:** `ScreenParityTests` (6 new facts). The shared table grows from 15 to 21 rows (the six W2d rows), read by both C# lanes (+19 and +9 facts).
- **Docker:** `SkemaDayAsPayCountsItTests`, 14 new facts, all red on master `800dbf99`, CI-pending. The real Backend runs with its clock fixed at 31 December 2026.
- **Re-pins under R-D64,** each derived from the spec:
  - March's mid-month fraction: 81.40 becomes 118.40, and the fact is renamed;
  - April 2026: 162.80 becomes 140.60;
  - the year overview's straddle months and its academic months, which now have a figure every month (renamed);
  - the month read's `days` member;
  - the dated record's fraction;
  - the care-day quota fact, moved off Easter Monday;
  - the smoke picker, on working days only.
- **Mutations:** M-34 gave exactly one red across 85 facts on the local cluster. The ten task-local mutations `15050-T/L-1` … `L-10` gave one red each.

**Gate:** build 0 / 145; Unit 2293 (2259 + 34); DemoSeed 203; Regression `Category!=Docker` 220; lock census 21 / 3; GOLDEN-CHECK silent; nothing outside `tests/`.

**Local PostgreSQL evidence:**
- the 14 new facts: 14/14 green at the tip;
- the six listed reds: red at `f19b55ee`;
- a wide run over 12 classes: 138 of 140 green;
- a sweep of 16 more classes: 66/66 green.

**The browser's parity test is red by design** until TASK-15052 adds the six ids.

**Brief contradictions:**
1. TASK-15050's census missed one red, the STOP below.
2. `DayAllocationCaseTableTests` passed `customHours` only to `Allocate`, not to the core or the absence route. Now wired.
3. `AbsenceRule.DayInputsFor` is internal, so the planned day is read through `Evaluate`.
4. Fact 1's master value is 77.70 for the month figure and 118.40 for the per-day path. No spec value changes.

**Found, not fixed:**
- **A possible flake:** one leaver theory case answered 404 once under parallel load on the local cluster. It is named in the addendum and registered as a CI watch item.
- **The report's "M-12" claim is not confirmed.** It says the plan's M-12 ("the screens use each day's own fraction", carried by CI-M0) is now production behaviour and should come off the M-list. But the plan's M-12 (`PLAN-s150.md:380`) is the bare reversal's lock order, proved at CI-M0 (`ci/s150-m0a`), and no plan mutation is about the screen's fraction. Nothing comes off the list.

**W2d-18:** 0 rows. The committed `99-demo-seed.sql` holds no absence rows. The Orchestrator settles the loaded demo: the generator moves every absence off a day the demo does not work (`DemoGenerator.cs:197-217`), so there is no quota absence on a public holiday by construction.

**The STOP:** `TeamOverviewAggregateTests.TeamOverview_ProfileReadFails_FallsBackToFullTime_No500` is red at `f19b55ee` (`Expected 162,80 Actual 132,00`).
- **Why:** under W2d-3 each day takes its part-time fraction from its own dated record. The month-end batch read, whose failure the fact simulates, is now only the stand-in for a day no record covers.
- **So, by design:** when that read fails, a person whose records cover the month still gets their own norm. The screen stays right, rather than dropping everyone to full time.

**R-D65** (`.claude/plans/s150/rulings/d65.md`):
- re-pin from the spec, as TASK-15050-T proposes: 132.00 for the 0.811 row, 162.80 for the full-timer;
- rename the fact; the 200 and no-row-dropped halves stay Kind N by the named mutation;
- **add one fact keeping the fallback observable:** a day no record covers gives 6.00 on the healthy host and 7.40 on the failing host, so 132.00 against 133.40;
- run the S120 fact again after the REGEN;
- name the leaver flake.

Sent to TASK-15050-T as an addendum, in the same worktree.

**REGEN `d1c709ff`,** by the Orchestrator on the stack's branch (`dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`).
- The Skema month read gains `days[]` (`SkemaDayRow`: `date`, `plannedHours`, `closureDay`, `customaryDay`, `customaryDayHours`, `onFlexScheme`) and each absence row's `creditedHours`. That is 50 lines added.
- The four docs gates at `d1c709ff`: `check_endpoint_contracts`, `check_openapi_convention` and `check_openapi_sync` pass. `check_docs` fails only on the two `shortcut(pending)` markers, which are registered at the merge.

**R-D66, TASK-15052's dispatch** (`.claude/plans/s150/rulings/d66.md`, appended to its brief after R-D63):
- **its own worktree** `.claude/worktrees/w2d-15052` (branch `w2d-15052`, from `d1c709ff`), so it runs beside the TASK-15050-T addendum. The Orchestrator merges it into the stack's branch. `frontend/node_modules` is a junction, to be unlinked at prune;
- **the served members,** exact, with their null meanings;
- **a null custom's hours:** no credit, and the day says why (W2d-4);
- **a null planned figure:** no difference shown, never a guess;
- **the refusal alert** names `customaryDayCredit`;
- **the parity table's six ids;**
- **a file grant:** `frontend/e2e/skema-registration.spec.ts`, its date choice only, which must skip `DanishCalendar`'s holidays;
- **`SkemaDayPanel.tsx`:** reported, not edited;
- **`fullDayNormAtMonthEnd` under office hours** goes to TASK-15053 (it is `BalanceSummary.tsx`'s);
- the vitest baseline is 1532.

**TASK-15052 dispatched** (`ux`, on Opus by R-5a-138) on `d1c709ff`.

**The TASK-15050 stack's Step 5a, Codex cycle 1** (`.claude/reviews/S150-TASK-15050-5a-codex-c1.raw.md`). It reviewed the Backend and test part at `d1c709ff`, in a detached review worktree, with TASK-15052 not yet in the tree.
- **Verdict: BLOCKED.** One BLOCKER, two WARNINGs, two NOTEs.
- The Orchestrator checked each finding against the code; all three graded findings hold.

**In plain words:**
1. **The save could accept unpaid leave that pay then ignores.**
   - The steps: a care day saved at half time; HR back-dates a raise to full time; then half a day of unpaid leave is booked on the same day.
   - The save adds up the stored hours and sees room. Pay gives the care day the whole day, because whole-day codes take all the room left, and unpaid leave comes last, so it gets nothing.
   - Only unpaid leave is exposed, and it is new in the bound in this stack.
2. **The month screen could show a membership history that never existed.** The flex-scheme membership was read once per day, on separate connections, so an HR change committed during the read could be half-seen.
3. **Two code remarks promised more parity than exists.** On a day after a person has left, a profile record can still cover the day. The screens then count its norm while payroll skips it.

**R-5a-142** (`.claude/plans/s150/rulings/r5a142.md`):
- **1 (BLOCKER), fix:**
  - the bound judges each touched day against the allocation the derivation will make, so a kept care or senior day counts at the room it is given;
  - `test-qa` pins the case red first, added to TASK-15050-T's R-D65 addendum.
- **2 (WARNING), the complete fix:**
  - one read-only range method on `EmployeeHrFactsRepository` reads the month in one statement, resolved per day in memory with `GetCoveringAsync`'s exact rule;
  - the per-day shortcut is removed, so F16 is never created.
- **3 (WARNING), document the residual, comment lines only:**
  - hiding the norm after an exit would reveal the exit day, an employment date that ADR-040 D7 bars from employee-facing responses (W2d-14's reasoning);
  - recorded for O-7: QUAL-226's residual widens to "a day outside the employment window".
- **4 (NOTE), accepted as declared:** the customs read before the leader month gate.
- **5 (NOTE):** no action.
- **Next:** `backend-infrastructure` fixes items 1 to 3 on the stack's branch after the addendum. Codex cycle 2 then re-reviews the fixes, and Fable reviews the whole stack, with TASK-15052, as its cycle 1.

**TASK-15050-T's addendum returned** (R-D65 and R-5a-142 item 1; `2d4e56be`, `f603ee22`, tests only; report `.claude/plans/s150/reports/TASK-15050-T-addendum-report.md`).
- **R-D65, the renamed fact:** `TeamOverview_ProfileReadFails_RowsKeepTheirOwnNorm_No500` expects 132.00 and 162.80.
- **R-D65, the new fact, Kind R:** `TeamOverview_FractionReadFails_OnlyTheDayNoRecordCoversFallsBackToFullTime_13340`.
  - Monday 2 March 2026 is left uncovered by an agreement-code row starting on the 3rd, seeded by SQL in the fixture's own manner and reasoned in the docstring.
  - Expected: 132.00 on the healthy host, 133.40 on the failing host.
  - Mutation `15050-T/L-11`, the stand-in fraction taken from the month-end record, turns it red: `Expected: 133,40 Actual: 132,00`.
- **R-5a-142 item 1, red first:** `SkemaDayAsPayCountsItTests.UnpaidLeaveBesideAKeptCareDay_AfterTheFractionIsRaised_Refused_MaxHoursZero`.
  - The raise goes through the real profile writer, with no SQL.
  - It is red at the tip, as ordered: `expected the day-bound 422, got 200: {"saved":1}`.
- **Cluster:**
  - `TeamOverviewAggregateTests` (28) plus the S120 fact, whose spec check now binds to `days`: 29/29 green;
  - `SkemaDayAsPayCountsItTests`: 14 green, plus the red pin.
- **The leaver flake** is `LeaverAccrualEndCapTests.Summary_LeaverVacationEarned_StopsAtLeaveMonth(2026, 2, "12.50")` (`:87`): once `NotFound` under parallel load, green alone. Registered as a CI watch item.
- **Gate:** build 0 / 145 (full rebuild); Unit 2293; DemoSeed 203; Regression `Category!=Docker` 220; GOLDEN-CHECK silent.

**TASK-15050's agent resumed for R-5a-142 items 1 to 3,** on the stack's branch at `f603ee22`.

**TASK-15050's R-5a-142 fix returned** (`ad2ab6b5`, on `f603ee22`; report `.claude/plans/s150/reports/TASK-15050-fix-c1-report.md`). Five `src` files, within the grants.

**Item 1, the BLOCKER:**
- **The fix:** the day bound keeps its stored-hours check and adds a second check. It allocates the day with `DayAllocation` over the kept and posted rows (same planned hours, rounded worked hours and custom), and refuses when a posted code gets less than its stored hours. The 422 body keeps its eight fields.
- **The worked case:** 10 June 2026 now answers 422 with `maxHours` 0 and `totalHours` 3.70.
- **Why not count a kept whole-day row at its allocation:** that form would accept work typed onto a stored care day. The S148 owner ruling (a care or senior day only on a day with no work) and `MistakenCareDay_ClearThenWork_200_DayBack` both depend on that refusal.
- **Why the new check adds exactly one refusal:** credit rows are allocated before whole-day rows, so beside the first check it refuses only posted unpaid leave beside a kept whole-day row.

**Item 2:**
- `EmployeeHrFactsRepository.GetOverlappingAsync` reads the month's ACTIVE rows in one statement, and each day is resolved in memory with `GetCoveringAsync`'s rule.
- The per-day `shortcut(pending)` is removed, so F16 is never created. The merge script drops its F16 parts.

**Item 3:** the parity remarks now name the employment window: `DailyNormCalculator.cs` (two places), `ApprovalEndpoints.cs` (2h), `BalanceEndpoints.cs:164-174`, and the month read's `dailyNorm` remark (`SkemaEndpoints.cs:460-464`).

**Gate:**
- build 0 / 145;
- Unit 2293; DemoSeed 203; Regression `Category!=Docker` 220;
- GOLDEN-CHECK silent;
- `check_docs` flags only `ConsumptionCalculator.cs:274`, which is registered at the merge;
- the other three docs tools pass.

**Next:**
- `test-qa` shows the pin green on a local cluster, re-runs the bound and month-read classes, and runs mutation `15050-T/L-12` (the new check removed);
- **Codex cycle 2** is running on `ad2ab6b5` (`.claude/reviews/S150-TASK-15050-5a-codex-c2.raw.md`).

**The TASK-15050 stack's Step 5a, Codex cycle 2** (`.claude/reviews/S150-TASK-15050-5a-codex-c2.raw.md`, at `ad2ab6b5`). **Verdict: APPROVED.**
- **All three cycle-1 findings resolved:**
  - the BLOCKER case now answers 422 with `maxHours` 0;
  - membership comes from one statement, with `GetCoveringAsync`'s rule and no employment date;
  - the parity remarks are qualified by the employment window.
- **Three NOTEs, no action:**
  - no further accepted-but-clipped row and no new false refusal; the per-code comparison is safe;
  - **the stored-hours check is stricter than pay in one pre-existing case:** a kept care day of 7.40 after the norm is lowered to 3.70 refuses a posted sick hour that pay would allocate in full. It predates the stack, keeps the ruled clear-before-work behaviour, and the employee can clear the cell. Recorded here; below the register's Medium floor;
  - the R-D65 values follow the spec, and the seeded gap is reachable.
- **R-5a-143:** the cycle is accepted. Codex's lens on the Backend part is closed. Fable's cycle 1 on the whole stack follows TASK-15052's return.

**TASK-15050-T's pin run returned** (R-5a-142 item 1 green; report `.claude/plans/s150/reports/TASK-15050-T-pin-report.md`; no file edited).
- **The pin:** `SkemaDayAsPayCountsItTests.UnpaidLeaveBesideAKeptCareDay_AfterTheFractionIsRaised_Refused_MaxHoursZero` is green at `ad2ab6b5`. Unpaid leave beside the kept care day now gets 422 `paid-absence-day-bound` with `plannedHours` 7.40 and `maxHours` 0, and the same leave on a day without a care day is accepted.
- **The local cluster** (PostgreSQL 16, port 55650, deleted afterwards): 154 facts in 18 classes, all green. The classes cover the day bound and the full-day guard (including `MistakenCareDay_ClearThenWork_200_DayBack`), the Skema month read and `TeamOverviewAggregateTests` (28).
- **Mutation `15050-T/L-12`** (the new allocation loop removed, the stored-hours check kept): exactly one red over 21 facts, the pin, with its old failure `expected the day-bound 422, got 200: {"saved":1}`.
- **Gate at `ad2ab6b5`:** build 0 / 145 (full rebuild); Unit 2293; Regression `Category!=Docker` 220; GOLDEN-CHECK silent.

**TASK-15052 returned** (`ux`, on Opus by R-5a-138; `a3fdcc52`, on branch `w2d-15052` from the REGEN `d1c709ff`; report `.claude/plans/s150/reports/TASK-15052-report.md`). In plain words, the Skema grid now works out each day's difference as payroll will:
- **A paid customary day** ("kutymefridag") is credited first, from the work on screen. With 3 h typed on a 7.4 h custom day, the custom is credited 4.4 h and the day shows 0.0. The custom gets its own read-only row in the grid.
- **An empty closure day** ("lukkedag") shows −7.4, the debit payroll records, instead of a blank.
- **A public holiday** uses the served 0 norm and 0 planned hours as they are.
- **A day off the flex scheme** keeps its difference, uncoloured and marked "ikke flex". The month total and the Flex card's "Denne måned" leave it out, and a wholly off month says "Ikke på flexordning".
- **A saved vacation the day's room clips** shows its credited hours "(7)" under the stored 7.4, with a sentence under the grid, while the day is exactly as saved.
- **The red outline and the refusal alert** follow the room the save judges (planned − worked − the custom's credit), and the alert names the custom's credit.
- **The e2e registration test** steps past Danish public holidays (R-D66's grant). The old date choice hit a holiday about once in 55 runs.

The rest of the record:
- **Commits:** `49c32dd8` (gen:api: `SkemaDayRow`, `SkemaMonthResponse.days`, `SkemaAbsenceRow.creditedHours`) → `b2955983` (the hooks, the parity table's 21 rows) → `6a94f196` (the screens) → `a3fdcc52` (the e2e date choice).
- **Gate at `a3fdcc52`:** vitest 1567 / 1567 (1532 + 35; 123 files); tsc, lint, typecheck:e2e and build all exit 0; nothing under `src`, `tests`, `docs`, `docker` or `tools` changed.
- **Mutations:** M-31, M-32 and M-33 red (M-31 in two forms: the literal one is masked in the two parity custom rows by an unclamped negative room, the faithful one, clamped at 0, reddens them), plus L-1 to L-12 and the three F facts against `49c32dd8`.
- **Owner-visible choices declared:**
  - the grid's "I alt" row includes the custom's credit;
  - in a month with off-scheme days, the grid's total no longer equals the sum of the visible cells (r3.1, told);
  - the advisory flag also flags absence on a zero-planned day;
  - "Ikke på flexordning" is a sentence under the grid.
- **Found, not fixed:**
  - `SkemaDayPanel.tsx:181`, `:289` (not its file; R-D63 "TASK-15052 reports it"): the day panel shows worked minus norm, so on a custom day it shows −4.4 where the grid shows 0.0, and it also disagrees on a closure day;
  - `types.ts:114`'s stale doc;
  - `e2e/skema-registration.spec.ts:44-48`'s stale comment;
  - the untyped month fixtures (`TeamRowDetail.test.tsx:115` and others) lack `days` and `creditedHours`;
  - one stale test name.
- **Brief contradictions:** census 2 counts 31 files, not "about 24"; M-31's two forms (above).

**Merged onto the stack:** `w2d-15052` merged onto `ad2ab6b5` as `2cdc1fb7` (frontend only, no file overlap; made in the review worktree, then fast-forwarded onto the stack's branch).

**The TASK-15050 stack's Step 5a, Fable cycle 1, dispatched** (`reviewer`) on `2cdc1fb7`, the whole stack. Its weight is TASK-15052 and the seam between the screen and the Backend, which no external lens has seen (the plan gives TASK-15052 no Codex row; the stack's Codex lens closed at R-5a-143). It checks the screen's day against pay's allocation for every mix of absence types, the advisory flag and the refusal alert against the save's new allocation check, the clipped-row display, the four declared choices, the day panel's disagreement, and the Backend parts Codex did not centre on.

**The TASK-15050 stack's Step 5a, Fable cycle 1** (`.claude/reviews/S150-TASK-15050-5a-fable-c1.raw.md`, at `2cdc1fb7`). **Verdict: APPROVED-WITH-WARNINGS**, with no BLOCKER, four WARNINGs and four NOTEs.
- **What holds.** On every day Fable traced, the screen's day difference equals payroll's for each mix of absence types. The red outline judges the same room as the save. The clipped-row display shows no stale figure. No employment date reaches the response. `ad2ab6b5` changed no contract file, so the REGEN still matches.
- **W1, the refusal alert.** When the save refuses unpaid leave beside a kept whole care day (R-5a-142's case), the alert says "Dagen er allerede fyldt" while showing 7,4 free hours, and calls the leave "betalt fravær". The outline gave no warning beforehand.
- **W2, an empty paid custom under office hours.** The send check counts a whole-day custom as covered, so nobody types on it, and the screen leaves it blank. Payroll settles planned − norm for it, for example +0,60 for 8,00 against 7,40.
- **W3, the institution's daily flex credit cap.** Payroll counts at most the cap's hours of a flex-scheme day's work, and the screen counts all of it. Example: 15 h under a 13 h cap shows +7,6 where payroll settles +5,6.
- **W4, the day panel.** Its "Diff. fra normtid" is worked − norm, so on a custom day with 3 h typed it shows −4,4 where the grid shows 0,0. The kind is older than the stack; the stack widens it to every custom day with work.
- **NOTEs:**
  - the R-5a-142 pin's docstring is stale;
  - the parity table cannot catch a planned-versus-norm mix-up (it has no norm field);
  - the saved-row mark says "godskrevet" for unpaid leave and does not mark a kept whole-day row allocated above its stored hours;
  - TASK-15052's stale texts.

**Ruled: R-5a-144** (`.claude/plans/s150/rulings/r5a144.md`). All four WARNINGs are verified against the code and fixed in this stack before it merges, because W2d's contract is screen = payroll and the owner prefers complete fixes. No owner question arises: W2 changes a rule the Orchestrator wrote into TASK-15052's brief (`TASK-15052.md:38`), not r3.1 or an owner ruling.
- **W1:** "fravær" instead of "betalt fravær"; a fourth sentence for the whole-day case; the flag mirrors the allocation (a whole-day cell beside an unpaid-leave cell).
- **W2:** a day whose known custom hours fill its planned hours is never skipped. Under the norm basis a whole custom day now shows 0,0 where it was blank: the one visible change, given up knowingly, because the day is settled.
- **W3:** `SkemaDayRow` gains `FlexDailyCreditCapHours`, from the day's own dated configuration (configuration, not D7 data). The screen counts `min(worked, cap)` on flex-scheme days only, and a note names each capped day.
- **W4:** the panel uses one shared one-day form of the grid's arithmetic.
- **The NOTEs:** the saved-row mark becomes neutral ("medregnet") and also marks the upward case. The parity table gains optional `norm` and cap fields with spec-derived rows (office-hours custom +0,60 and +0,05; over the cap +5,6; off the scheme). There is a Docker fact for the served cap. The pin's docstring is updated, and the stale texts are fixed.
- **Not acted on:** the untyped month fixtures (they assert no difference).
- **The order:**
  - Phase A, now: TASK-15050's agent serves the cap (stack worktree) ∥ TASK-15052's agent does items 1, 2, 4, 5 and 7 (`w2d-15052`, fast-forwarded to `2cdc1fb7`).
  - Phase B: the REGEN, then `ux` takes the cap.
  - Phase C: `test-qa` (item 6).
  - Then: Fable cycle 2 on the fix diff, and Codex cycle 3 on the new Backend diff (the Codex lens reopens for the new `SkemaDayRow` member).

**R-5a-144 item 3, the Backend part, returned** (`15e583f2`; TASK-15050's agent; report `.claude/plans/s150/reports/TASK-15050-fix-c2-report.md`).
- **What it does:** the month read now serves each day's flex daily credit cap, `SkemaDayRow.FlexDailyCreditCapHours`.
  - **The source** is the day's own resolved configuration: the same per-day key and request cache that the day's norm and planned hours use (`DailyNormCalculator.ResolveConfigsAsync`, `:324`, `:339`), and the configuration payroll pairs with the day (`WeeklyTimelineCore.cs:393`).
  - **Null** when no cap is configured or no dated record covers the day.
  - **No new read:** the month already resolved these configurations for the minimum rest (`SkemaEndpoints.cs:713-722`, `:747-766`).
  - **Untouched:** the bound, the allocation and `creditedHours`.
- **One declared point:** the cap is served on weekend days and holidays a record covers, because payroll caps work on every flex-scheme day. The brief's parenthesis ("the same days `PlannedHours` is null") holds only on working days. **Accepted:** it is payroll's rule (`FlexBalanceRule.cs:118-127` skips only off-scheme days).
- **Gate:** build 0 / 145; Unit 2293; Regression `Category!=Docker` 220; GOLDEN-CHECK silent.
- **Reported for `test-qa`:** two Docker facts pin the six-member day row (`S120SkemaSpecRuntimeTests.cs:56-58`, `SkemaDayAsPayCountsItTests.cs:75-76`).

**REGEN `68e6a3bf`** on the stack: `docs/api/openapi.json` gains `SkemaDayRow.flexDailyCreditCapHours` (number, nullable, required) and nothing else; `check_openapi_convention` and `check_openapi_sync` are green.

**Phase C started early:** `test-qa` (TASK-15050-T's agent, resumed) works on R-5a-144 item 6's C# side on the stack's branch, in parallel with the `ux` agent. Its orders:
- the table's optional `norm` and `flexDailyCreditCapHours` fields with four spec rows (office-hours custom +0.60 and +0.05; over the cap +5.6; the same off the scheme +7.6), committed first so it can reach the `ux` agent early;
- the C# lanes honouring them;
- the two six-key lists;
- Docker facts for the served cap;
- the pin's docstring;
- the mutations.

**Refinement of item 6:** the vitest lane's reading of the two fields moves to the `ux` agent with the cap's frontend part, because the file is TASK-15052's and lands with the cap.

**Codex cycle 3 running** on the new Backend diff `2cdc1fb7..68e6a3bf` (detached at `68e6a3bf` in the review worktree).

**The TASK-15050 stack's Step 5a, Codex cycle 3** (`.claude/reviews/S150-TASK-15050-5a-codex-c3.raw.md`, at `68e6a3bf`). **Verdict: APPROVED**, with no BLOCKER or WARNING and five NOTEs, each confirming a point:
- **The served cap is payroll's for every day:** the dated organisation, agreement and position, the day's own OK version, and the request cache bounded by activation all hold across a mid-month change. The organisation fallback never substitutes another organisation.
- **Null and the weekend or holiday caps** match the ruled contract; payroll skips off-scheme days.
- **The minimum-rest read is unchanged**, and so are the bound, the allocation, `creditedHours` and every refusal.
- **Only the cap scalar is added,** under the month read's existing access and month gates; no employment date reaches the response.
- **The REGEN matches the record.**

**R-5a-145:** the cycle is accepted, and Codex's lens on the stack's Backend part closes again, now at `68e6a3bf`. Fable's cycle 2 reviews the whole fix diff after Phases B and C.

**R-5a-144 items 1, 2, 4, 5 and 7 returned** (`ux`, TASK-15052's agent on Opus by R-5a-138; `ec04d25b`, `1832af1b`, `82fb5e40` on `w2d-15052`; report `.claude/plans/s150/reports/TASK-15052-fix-c1-report.md`).
- **Item 1, the refusal alert:**
  - The bound's three sentences say "fravær", not "betalt fravær".
  - A fourth sentence fires when `maxHours` is 0 while planned − worked − the custom's credit is above 0. It says a whole care or senior day already takes the rest of the day and must be removed first.
  - The 422 body names no absence type, so the sentence says "dette fravær". Naming the type would need a Backend field; noted, not acted on.
  - The red outline now also flags a whole care or senior day beside unpaid leave, the only mix the bound's allocation check adds. The Orchestrator checked that `LEAVE_WITHOUT_PAY` is the only type payroll classifies as a reduction (`AbsenceClassification.cs:139`).
- **Item 2, an empty paid custom that fills the day:**
  - It is shown, not blank: 0,0 under the norm basis, +0,60 under office hours.
  - A part-day custom with nothing typed stays blank.
  - The parity lane's `whole-day-custom-work-cleared` is now shown at 0.
- **Item 4, the day panel:** it uses the grid's one-day arithmetic (`computeDayDiff`). A custom day with 3 h typed shows 0,0, an empty closure day −7,4, and a day the grid leaves blank "—".
- **Item 5, the saved-row mark:**
  - It says "medregnet".
  - It also marks a kept whole day counted above its stored hours, for example a care day stored 3,7 and counted 7,4, with its own sentence.
  - The function, prop and note ids are renamed because the marks go both ways (declared).
- **Item 7:** the stale texts are fixed, plus a second stale prefill comment in the e2e spec (`:178-179`; declared).
- **Gate at `82fb5e40`:** tsc, lint, typecheck:e2e and build exit 0; vitest **1578 / 1578** (1567 + 11). Mutations L-13 to L-19 are red and reverted.

**`test-qa`'s item 6, C# side, committed** on the stack's branch: `1ac4b35b` (the table's `norm` and cap fields, four rows) and `497cc357` (the engine lane settles each row with its norm, planned hours, cap and membership; the day row's seven keys; four Docker facts for the served cap; the R-5a-142 pin a plain Kind F fact). Its report is still to come.

**Phase B:** the stack's branch (at `497cc357`) merged into `w2d-15052` as `a2aa3e31`, with no overlap. The `ux` agent is resumed for the cap's frontend part:
- gen:api;
- `min(worked, cap)` on flex-scheme days, with the credit's room on uncapped worked;
- a note per capped day;
- the vitest lane reading `norm` and the cap over all 25 rows.

**R-5a-144 item 6, the C# side, returned** (`test-qa`, TASK-15050-T's agent on Opus by R-5a-138; `1ac4b35b`, `497cc357`; report `.claude/plans/s150/reports/TASK-15050-T-fix-report.md`; nothing outside `tests/**`).
- **The table:** optional `norm` and `flexDailyCreditCapHours`, and four rows each worked by hand:
  - an office-hours whole-day custom with nothing typed, 8.00 against 7.40 → **+0.60**;
  - its half-time form, 3.75 against 3.70 → **+0.05**;
  - 15 h under a 13 h cap on the flex scheme → **+5.6**;
  - the same day off the scheme → **+7.6**, the screen's figure, uncapped and not totalled.
- **The engine lane:** it builds each row's configuration from its norm, planned hours (an office-hours window where they differ) and cap, and lets the engine settle the day, so payroll's own cap rule decides. Off the scheme, the engine forms no difference and the lane invents none: it checks that nothing is totalled and that the day's own figures stay uncapped.
  - One existing expectation in its own lane changed: `off-scheme-day-8h-on-7.4` now checks delta 0 plus the day's figures, which is what payroll does, instead of +0.6.
  - `QuotaUseCaseTableTests` reads the rows but forms no difference, so the new fields do not apply to it.
- **Docker, four facts on the served cap,** seeded through the local-profile writer: 13 on every covered day of May, including a Saturday and a holiday; a change from 13 to 11 on 17 June; null with no cap; null on a day no record covers (the record ended by SQL, as `ScreenMonthNormTests` does, because the writer never ends a record).
- **The edits:** the day row's two key lists gain the seventh member, and the R-5a-142 pin is now a plain Kind F fact.
- **Mutations:**
  - `15050-T/L-13`, the cap from the month-end configuration: red;
  - `L-14`, the cap always null: red;
  - `L-15`, the lane feeding planned as the norm: rows (a) and (b) red;
  - `L-16`, the engine ignoring the cap: row (c) red.
- **The local cluster** (port 55650, deleted afterwards): `S120SkemaSpecRuntimeTests` 4, `SkemaDayAsPayCountsItTests` 19 and `TeamOverviewAggregateTests` 28: 51/51 green.
- **Gate:** build 0 / 145; Unit **2312** (2293 + 19); Regression `Category!=Docker` 220; GOLDEN-CHECK silent.
- **Found, not fixed:** none. The vitest lane's reading is the `ux` agent's, in flight.

**R-5a-144 item 3, the frontend part, returned** (`ux`, TASK-15052's agent on Opus by R-5a-138; `eddc2932` gen:api, `f41b009c`, `9965d073` on `w2d-15052`; report `.claude/plans/s150/reports/TASK-15052-fix-c1b-report.md`).
- **What changed on screen:**
  - On a flex-scheme day the screen counts at most the cap's hours of work (`flexCountedWorked`, `useSkema.ts:1277-1288`): 15 h under a 13 h cap shows +5,6, with a note under the grid saying 2 t do not count.
  - The same day off the scheme is not capped (+7,6, "ikke flex", not totalled). A null cap means no cap.
  - The custom's credit and the absence room keep reading uncapped worked, as payroll's allocation does.
  - The cap reaches the grid's cells, its total, "Denne måned" and the day panel through the one-day calculation.
- **The vitest lane** reads `norm` and the cap; all 25 rows are green.
- **13 new facts.** Mutations 15052/L-20 (cap ignored), L-21 (cap off the scheme) and L-22 (cap applied to the credit's room) are red and reverted.
- **Gate at `9965d073`:** vitest **1591 / 1591**; tsc, lint, typecheck:e2e and build exit 0; nothing outside `frontend/`.
- **Found, not fixed:** no table row combines the cap with a credit, so L-22 stayed green in the parity lane and only two hook facts caught it. The case needs planned hours above the cap, which only office hours give, because the cap's floor is 7.4.
  - **Acted on now:** `test-qa` adds two rows (office hours planned 8.00, norm 7.40, cap 7.40, 7.80 worked, a 3.70 custom or a 0.50 vacation → credit 0.20, +0.20). It works in `w2d-15052`, which has node_modules, with a grant to add the two ids to the vitest lane's list.

**The stack's branch** was fast-forwarded to `9965d073`, so it and `w2d-15052` hold the same tree. Next: `test-qa`'s two rows, then Fable's cycle 2 on the whole fix diff (`2cdc1fb7..` tip).

**The cap-with-credit rows returned** (`test-qa`, `f980acd8` on `w2d-15052`; report `.claude/plans/s150/reports/TASK-15050-T-fix2-report.md`).
- **Two rows,** each worked by hand. An office-hours day (planned 8.00, norm 7.40, cap 7.40) has 7.80 h worked, so its room is 8.00 − 7.80 = 0.20:
  - a 3.70 custom is credited **0.20**, and the day counts min(7.80, 7.40) + 0.20 − 7.40 = **+0.20**;
  - a 0.50 vacation is allocated **0.20** (0.025 days), **+0.20**.
  - A room read from capped worked would give +0.60 or +0.50.
- **Read by** the engine lane, the vacation-counter lane and the vitest parity lane (two ids added, 25 → 27, by grant).
- **Mutations:**
  - 15052/L-22 (the screen's room from capped worked): 3 red in the parity lane;
  - 15050-T/L-17 (the engine's day allocation fed capped worked, at `WeeklyTimelineCore.cs:370` and `AbsenceRule.cs:129-130`): 3 red in the engine lane.
- **Gate:** build 0 / 145; Unit **2322**; the parity file 31/31; full vitest **1593 / 1593**; GOLDEN-CHECK silent.

**The stack's branch** fast-forwarded to `f980acd8` (the same tree as `w2d-15052`).

**The TASK-15050 stack's Step 5a, Fable cycle 2, dispatched** (`reviewer`) on the fix diff `2cdc1fb7..f980acd8` (29 files), against R-5a-144 as its spec. For each fix it checks whether the fix closes the finding, introduces a regression, or rests on tests that prove less than they claim. It also says, for each cycle-1 finding, whether it is resolved.

**The TASK-15050 stack's Step 5a, Fable cycle 2** (`.claude/reviews/S150-TASK-15050-5a-fable-c2.raw.md`, at `f980acd8`). **Verdict: APPROVED-WITH-WARNINGS.** All four cycle-1 WARNINGs and its four NOTEs are resolved, and there is no regression in the save, the leader grid or the totals. On every day Fable constructed, the grid, its total, "Denne måned" and the day panel show one figure, payroll's. It found one new WARNING and five NOTEs.
- **WARNING: a custom entered as hours that fill the day reads as settled on screen, but the send still refuses the day.** The screen's new rule tests the custom's hours, and the send check tests its kind (whole day only, `ApprovalEndpoints.cs:2283-2285`).
  - **The case:** a 7.40 h `HOURS` custom for a full-timer shows 0,0, payroll's figure. The send names the day as uncovered, and absence on it is refused because the custom leaves no room.
- **NOTEs:**
  1. a half-typed period makes the panel and the grid differ for a moment;
  2. nothing pins the page handing the panel its day;
  3. the frontend planned-versus-norm mutation was not run;
  4. two test remarks are inaccurate;
  5. the panel has no "ikke flex" hint.

**Ruled: R-5a-146** (`.claude/plans/s150/rulings/r5a146.md`).
- **Where the WARNING's defect lies.** It is the send check's, not the screen's: payroll fully credits the day, so no registration is missing. Making the screen blank again would hide payroll's figure to match a check that is itself wrong, so that is rejected.
  - The whole-day-only coverage is TASK-15023's implementation, noted in ADR-043 D9, not an owner ruling on part days.
  - **In this stack:** the screen's remark states the truth.
  - **Carried to TASK-15051,** the next W2d stack, which already changes this coverage block for closure days (RQ-h): the send counts as covered a day a given-to-all paid custom fills, measured with payroll's own `CustomaryDayHours`, with Docker facts. The carry is `.claude/plans/s150/rulings/w2d-carry-to-15051.md`.
  - **No owner question:** the rule follows ADR-043 D2 (a paid day off is credited as the day planned) and D-12.P5. The demo seed sets only whole-day customs.
- **The NOTEs:**
  - NOTE 1: accepted, no action.
  - NOTEs 2, 3 and 5: `ux`. A page fact for the panel's wiring if the mutation stays green; the frontend planned-versus-norm mutation run; the panel's "ikke flex" hint.
  - NOTE 4: fixed by the Orchestrator, comments only, `753325dd` on the stack's branch. The no-record cap fact's state is reachable (soft-delete closes a record at today; a mid-month start), and the id remark counts six rows.
- **No Backend change this cycle,** so no Codex cycle. The `ux` agent is resumed on `w2d-15052` (fix cycle 2); Fable cycle 3 follows.

**R-5a-146 NOTEs 2, 3 and 5 returned** (`ux`, TASK-15052's agent on Opus by R-5a-138; `14afb835`, `a0a60c41`, `e3743091` on `w2d-15052`; report `.claude/plans/s150/reports/TASK-15052-fix-c2-report.md`).
- **The WARNING's remark:** `customFillsDay`'s remark (`useSkema.ts:1264-1267`) now says the true thing. Payroll settles the day with nothing typed; the send check today counts only a whole-day custom as covered; TASK-15051 aligns it. Comment only.
- **NOTE 2, the page hands the panel its day:**
  - Mutation W-1 (`servedDay={undefined}`) left 164/164 page facts green, so nothing pinned the wiring.
  - A new page fact (`SkemaPage.test.tsx:561-588`) opens the panel on a whole-day custom with 3 h worked (0,0 t) and on a capped day (+1,6 t). W-1 now reddens it.
- **NOTE 3, planned fed as the norm** in `computeDayDiff`: 9 existing facts red (5 parity rows, 4 hook facts), so no code was added.
- **NOTE 5:** the panel shows "ikke flex" under the figure of a day off the scheme. A new panel fact covers it; mutation 15052/L-23 is red.
- **Gate at `e3743091`:** vitest **1595 / 1595**; tsc, lint, typecheck:e2e and build exit 0; nothing outside `frontend/`.

**Merged:** `w2d-15052` merged into the stack's branch (which carries the Orchestrator's `753325dd`) as `94517b88`.

**Dispatched in parallel:**
- **Fable cycle 3** (`reviewer`) on the cycle-3 diff `f980acd8..94517b88` (6 files). It checks the remark, R-5a-146's disposition and carry, the page fact, the panel hint and the Orchestrator's comments.
- **5α** (`constraint-validator`, on Opus by R-5a-138) on the union `800dbf99...94517b88` (53 files). It checks:
  - files against the plan's table, the W2d rulings, the briefs, R-D63 to R-D66 and R-5a-142 / -144 / -146;
  - the trailers, with the stand-in;
  - events, dependencies and no rule logic copied into the Backend;
  - goldens, shortcuts, D7 and the contract's three copies;
  - Danish copy, test labels, secrets and stray files.

**The TASK-15050 stack's Step 5a, Fable cycle 3** (`.claude/reviews/S150-TASK-15050-5a-fable-c3.raw.md`, at `94517b88`). **Verdict: APPROVED-WITH-WARNINGS.** The second fix cycle does what R-5a-146 ordered, and nothing broke.
- **What holds:**
  - The `customFillsDay` remark is true.
  - R-5a-146's disposition is sound. Payroll fully credits the day, so the send's refusal catches no forgotten registration. The carried rule (hours from `CustomaryDayHours` ≥ planned > 0) is the same condition `customFillsDay` tests, so screen and send will agree by construction.
  - The panel's "ikke flex" hint is right, and the Orchestrator's two comment edits are accurate.
- **One WARNING, on a test, not the product.** The new page fact pins the panel's served day but not its cells, although its remark claims both. Handing the panel empty cells, stale saved cells or another day's cells leaves it green: on 5 March the custom takes all the room, and on 2 March the room is 0.
- **NOTEs:**
  1. the table row `office-hours-whole-day-custom-empty`'s `source` still says the send check counts such a day covered;
  2. the TASK-15051 carry should say that uncomputable hours must not become a 500 (`CustomaryDayHours.ForDay` throws for a `FROM_TIME` custom with no window);
  3. the hint's test name says "under it", though the hint sits beside the figure.
- **Cycle-2 findings:**
  - the WARNING is carried to TASK-15051 (C-1), with its remark resolved here;
  - NOTE 1 is accepted;
  - NOTE 2 is resolved for the served day and open for the cells (the WARNING);
  - NOTEs 3, 4 and 5 are resolved.

**Ruled: R-5a-147.** All are fixed now, because each is cheap and the owner prefers complete fixes.
- **The WARNING (`ux`, fix cycle 3):** the page fact gains 4 March (3,7 h vacation, no work, −3,7 t) and a stale-cells case (an absence typed in the grid, then the panel opened). Each of the three cell mutations must be shown red.
- **NOTE 1:** the Orchestrator narrowed the row's string (`d131aa35` on `w2d-15052`, a test-data string only). The send counts this row's whole-day custom covered, and an hours custom that fills the day only from TASK-15051.
- **NOTE 2:** the carry (`.claude/plans/s150/rulings/w2d-carry-to-15051.md`) now says that uncomputable hours stay uncovered, caught and never a 500, with a Docker fact.
- **NOTE 3:** `ux` renames the test.
- Fable cycle 4 follows, on the small diff. This is cycle 4 of 5.

**The TASK-15050 stack 5-alpha returned** (`constraint-validator`, on Opus by R-5a-138; the union `800dbf99...94517b88`, 53 files; report `.claude/plans/s150/reports/S150-TASK-15050-stack-5alpha.md`). **Verdict: PASS**, with no FAIL and two FLAGs.
- **PASS:**
  - every file is within its source (the plan's table, W2d-1 and W2d-9, the briefs, R-D63 to R-D66, R-5a-142, -144 and -146), and each role stayed in its domain;
  - every commit carries the Opus trailer (the stand-in recorded for `test-qa` and `ux`);
  - no event, SharedKernel, rule-engine, payroll, golden or build file changes;
  - `shortcut(QUAL-BF-001)` is retired, `shortcut(pending)` is registered at the merge as F12, and the one `#pragma` carries QUAL-073's reason;
  - no employment date appears in the new members;
  - the day row agrees across the record, `openapi.json` and `lib/api-types.ts`;
  - the new copy is Danish and reuses existing CSS;
  - the labels are present, the mutation ids are unique, and there are no secrets or stray files.
- **FLAG A: the Backend restates shared arithmetic in places.**
  - The day bound's first check (room, the custom's credit, `maxHours`; `SkemaEndpoints.cs:2332-2334`) uses the same arithmetic as `DayAllocation.cs:114-116`.
  - The child's-sick chain has a room calculation in place (`:2582`).
  - `CustomOfTheDay.cs:85-97` mirrors the engine's kind and mode dispatch (`AbsenceRule.cs:218-227`); its hours come from the shared `CustomaryDayHours.ForDay`.
  - `ConsumptionCalculator.CreditBasisOf` is a one-line copy.
- **FLAG B:** three comment-only edits run past their granted lines (`ApprovalEndpoints.cs:1401-1404`, `EntitlementMapping.cs:31`, `:33`, `EmployeeHrFactsRepository.cs:13`). Each was declared, but no ruling accepted them.
- **Observed:**
  - the e2e spec copies the holiday calendar (R-D66's grant);
  - the month read's worked hours repeat `QuotaUseDeriver`'s max(project, interval);
  - a type code no catalog offers can reach the new "medregnet" sentence through the existing label fallback.
- **Brief contradictions:** the generated file is `frontend/src/lib/api-types.ts`; the W2d rulings live in `.claude/reviews/S150-W2d-adjudication.md`, not the plan; W2d-9 also granted `EntitlementMapping.cs:40-43`.

**Ruled: R-5a-148.**
- **FLAG A:**
  - **(i) The first check's formula** is the brief's (TASK-15050 contract 3). The second check calls `DayAllocation.Allocate`, and the bound facts pin both. Accepted.
  - **(ii) `CustomOfTheDay`'s mirrored dispatch** is architecturally forced: the Backend may not reference the engine (PAT-005), and the engine's function is private (corrected at R-5a-149). Accepted with a drift control: `test-qa` adds a Unit parity theory comparing `CustomOfTheDay.ValueOn` with the engine for every kind, mode and part, on a working day, a weekend and a holiday, at fractions 1.0 and 0.5, with two mutations. `ScreenParityTests` pinned only the closure day.
  - **(iii) The child's-sick room** was accepted by R-D64.
  - **(iv) The one-line `CreditBasisOf`** is accepted.
- **FLAG B:** accepted. Each edit is comment-only, declared, and makes a remark true.
- **Observed:**
  - the e2e calendar copy is R-D66's grant; a drift shows as an e2e failure on a holiday, never as a wrong product figure;
  - the worked-hours copy is below the register's Medium floor (Codex c2 verified the two agree);
  - the label fallback is pre-existing (`useSkema.ts:1148`).
  
  All recorded, none acted on.

**Now running:** `ux` (R-5a-147, the panel's cells) and `test-qa` (R-5a-148, the customs parity theory). Fable cycle 4 then reviews both.

**R-5a-147 returned** (`ux`, TASK-15052's agent on Opus by R-5a-138; `7259aafb` on `w2d-15052`, on top of the Orchestrator's `d131aa35`; report `.claude/plans/s150/reports/TASK-15052-fix-c3-report.md`; test files only).
- **The page fact for the panel** (`SkemaPage.test.tsx:561-602`) now pins the cells as well as the served row. It reads four values:

  | Day | Expected |
  |---|---|
  | 5 March, a whole-day custom with 3 h worked | 0,0 |
  | 2 March, 9,5 h under a 9 h cap | +1,6 |
  | 4 March, 3,7 h vacation and no work | −3,7 |
  | 4 March again, after typing 2 into the vacation cell (unsaved) | −5,4 |

  Its remark now names the input each reading pins.
- **Mutations, each red on the extended fact alone and each reverted:**
  - W-1, the served row undefined;
  - W-2, empty cells;
  - W-3, the saved cells instead of the cells on screen;
  - W-4, another day's cells.
- **The hint's test name** now says the hint sits beside the figure.
- **Gate at `7259aafb`:** vitest **1595 / 1595**; tsc, lint, typecheck:e2e and build exit 0; nothing outside `frontend/`.
- The agent did not find the cycle-3 review at its gitignored path from its own worktree and worked from the Orchestrator's summary of the WARNING, which quoted the review's case in full.

**R-5a-148 returned** (`test-qa`, TASK-15050-T's agent on Opus by R-5a-138; `43ac757b` on the stack's branch; report `.claude/plans/s150/reports/TASK-15050-T-fix3-report.md`; one new test file).
- **`CustomOfTheDayParityTests`:** 120 theory cases plus one non-vacuity fact (kind P). They ask the Backend's `CustomOfTheDay.ValueOn` and payroll's engine about the same day, and require the same answer.
  - **The engine is reached through `WeeklyTimelineCore.Evaluate`** over a one-day timeline, because `AbsenceRule.CustomHours` is private and the engine gives tests no `InternalsVisibleTo`.
  - **The matrix:**
    - kind and mode: a paid day off given to everyone or on request; a closure day given to everyone, on request, or with no mode (the stored shape);
    - part: whole day, `HOURS` 3.70, `FROM_TIME` 12:00 with a window, `FROM_TIME` without one;
    - day: a working day, a Saturday, and Kristi himmelfartsdag;
    - fraction: 1.0 and 0.5.
  - **The answers agree on every case:**
    - a paid custom given to everyone credits the same hours on a working day (7.40 / 3.70; 3.70 / 1.85; 4.00 / 2.00);
    - on request, a closure day, a weekend and a holiday credit 0, and the closure day's norm still counts in the engine;
    - `FROM_TIME` with no window is credited by neither side: the Backend serves hours null and credit 0, and the engine refuses the day by name.
- **Mutations:** 15050-T/L-18 (on request credited) turns 8 cases red; L-19 (a closure day credited) turns 25 red.
- **Gate at `43ac757b`:** build 0 / 145; Unit **2443** (2322 + 121); GOLDEN-CHECK silent.

**Merged:** `w2d-15052` (`d131aa35`, `7259aafb`) merged into the stack as `b759a0df`. **Fable cycle 4 dispatched** on `94517b88..b759a0df` (4 files): the page fact's cells, the customs parity theory's fidelity, the narrowed string and the carry's added rule. This is cycle 4 of 5. `merge15050-docs.js` dry-runs clean at `b759a0df`.

**The TASK-15050 stack's Step 5a, Fable cycle 4** (`.claude/reviews/S150-TASK-15050-5a-fable-c4.raw.md`, at `b759a0df`). **Verdict: APPROVED-WITH-WARNINGS.** The third fix cycle does what R-5a-147 and R-5a-148 ordered, and nothing broke.
- **What holds:**
  - The page fact now reddens for every wrong wiring of the panel's cells. Its figures are derived, and its unsaved step is robust: a completed save could only weaken W-3, never flake.
  - The customs parity theory compares the real functions, and the engine path is a faithful proxy for kind, mode and part.
  - Which custom counts is the shared `CustomaryDayPrecedence.Select`, so a voided or narrowed custom is outside `ValueOn`.
  - The narrowed table string and the carry's never-a-500 rule are accurate.
- **One WARNING, on a test, not the product.** The theory never leaves the default credit basis (§ 7 nr. 2). The Backend passes the basis itself (`CustomOfTheDay.cs:103`), and `PlannedHours.ForDay` reads null and § 7 nr. 2 alike. So dropping the basis leaves all 121 cases green, while under office hours the screen would serve 7.40 where payroll credits 8.00. No other test catches it.
- **NOTEs:**
  1. the closure check is one-way; the stored `(CLOSURE_DAY, null)` shape is pinned only by `ScreenParityTests.cs:306`;
  2. three shapes sit outside the matrix (an unknown kind or mode, a malformed window, a 0 h given-to-all custom), and both sides agree by reading;
  3. R-5a-148 (ii) above calls the engine's `AbsenceRule.CustomHours` "internal". **Correction: it is `private`** (`AbsenceRule.cs:209`); the test's remark and the report have it right.
- **Cycle-3 findings:** all resolved. The hours-custom send-check mismatch stays carried to TASK-15051.

**Ruled: R-5a-149.**
- **The WARNING:** fixed now, test-only. `test-qa` adds the office-hours basis (08:00-16:00; a whole day 8.00 / 4.00) to the theory, with mutation L-20 (the basis passed as null).
- **NOTE 1:** fixed in the same pass. The closure check becomes two-way, with mutation L-21.
- **NOTE 2:** recorded, not acted on. Both sides agree by reading, and none of the three shapes is reachable through the writers' vocabulary checks.
- **NOTE 3:** corrected above.
- **Fable's pointer for TASK-15051** (the send check should reuse `CustomOfTheDay.ValueOn`, which already catches a missing or malformed window) is added to `.claude/plans/s150/rulings/w2d-carry-to-15051.md`.
- **Fable cycle 5 follows, the cap's last cycle.** A finding there that needs another cycle halts and goes to the owner (the review-cycle cap).

**R-5a-149 returned** (`test-qa`, TASK-15050-T's agent on Opus by R-5a-138; `a0b83606` on the stack's branch; report `.claude/plans/s150/reports/TASK-15050-T-fix4-report.md`; one test file).
- **The credit basis is now a dimension of `CustomOfTheDayParityTests`:** the default (§ 7 nr. 2), or `OFFICE_HOURS` with 08:00-16:00. That adds 90 cases, for 210 theory cases plus 1 fact.
- **A whole paid day given to everyone** must credit **8.00 / 4.00** under office hours, against 7.40 / 3.70 on the default basis. `HOURS` (3.70 / 1.85) and `FROM_TIME` 12:00 (4.00 / 2.00) do not depend on the basis.
- **A declared addition:** hand values for these working-day credits, so they are no longer checked against the engine alone; every other combination must credit 0.
- **The closure check is now two-way:** a closure day on a working day must be flagged, and nothing else may be.
- **Mutations:**
  - 15050-T/L-20, the basis passed as null: 3 red (`Expected: 8 Actual: 7,4`);
  - L-21, the stored no-mode closure dropped: 14 red, where the old one-way check let all 14 pass.
- **Gate:** build 0 / 145; Unit **2533** (2443 + 90); GOLDEN-CHECK silent.

**Fable cycle 5 dispatched, the cap's last,** on `b759a0df..a0b83606` (one test file).

**The TASK-15050 stack's Step 5a, Fable cycle 5** (`.claude/reviews/S150-TASK-15050-5a-fable-c5.raw.md`, at `a0b83606`). **Verdict: APPROVED.** There is no BLOCKER or WARNING.
- **What holds:**
  - The customs parity theory now pins the credit basis the Backend passes: L-20 reddens for the right reason, and an engine that dropped the basis would redden too.
  - The closure check is right on every day kind.
  - The hand values are derived.
  - The cycle-4 findings are resolved or recorded as ruled.
- **NOTEs:**
  1. The theory's remarks said a windowless clock-time custom "cannot arise" under office hours. It can: an office closed on Fridays is a valid profile. The skip is still sound, because that case behaves as the default-basis no-window case, but the sentence was false.
  2. An empty-string basis is outside the matrix. The database CHECK forbids it, and both sides read it as unset.

**Ruled: R-5a-150.**
- **NOTE 1:** fixed by the Orchestrator, comments only, `1c777825`. No further cycle is needed (Fable: "a comment-sized edit that needs no further review cycle").
- **NOTE 2:** recorded.
- **Step 5a closes at cycle 5 of 5.**
  - Codex: three cycles (c1 BLOCKED, c2 and c3 APPROVED).
  - Fable: five cycles, ending APPROVED.
- **5α:** PASS stands for the union (R-5a-148). The delta since 5α was checked by the Orchestrator: four test files and one test-data string, every commit carrying the Opus trailer, GOLDEN-CHECK silent.

**The TASK-15050 stack merged to master: `a435935f`** (TASK-15050, TASK-15050-T, two REGENs, TASK-15052, and the Step 5a fix cycles; master had moved by records only since `800dbf99`).
- **Merge items, `6084a369`:**
  - `ConsumptionCalculator.cs:274`'s per-day customs read is registered as `shortcut(F12)`, and F12's register row and section are aligned (W2d-10);
  - `IPartTimeFractionBatchReader.cs`'s remarks say the month-end fraction is only the stand-in for a day no record covers (W2d-3);
  - the stack's CI-W2 and CI-M2 reads are appended to `.claude/plans/s150/rulings/ci-w2-m2-carry.md`, with the leaver flake (`LeaverAccrualEndCapTests…(2026, 2, "12.50")`) as a watch item.
- **GATE on merged master:**
  - build 0 errors / 145 warnings;
  - Unit **2533**; DemoSeed 203; Regression `Category!=Docker` 220;
  - `check_docs`, `check_endpoint_contracts`, `check_openapi_convention`, `check_openapi_sync` all exit 0;
  - GOLDEN-CHECK against `800dbf99` silent;
  - frontend: tsc, lint, typecheck:e2e and build exit 0; vitest **1595 / 1595**.
- **Carries:**
  - to TASK-15051: `.claude/plans/s150/rulings/w2d-carry-to-15051.md` (C-1, the send covers a day a given-to-all custom's hours fill; never a 500; reuse `CustomOfTheDay.ValueOn`);
  - to TASK-15053: `.claude/plans/s150/rulings/w2d-carry-to-15053.md` (C-1, `fullDayNormAtMonthEnd` under office hours; C-2, the day panel already on the grid's arithmetic).
- **O-7 (after W2):** QUAL-226's residual widens to the employment window (R-5a-142 item 3).

**R-D67, TASK-15051 dispatch ruling** (`.claude/plans/s150/rulings/d67.md`; appended to `.claude/plans/s150/TASK-15051.md` after R-D63, which the brief lacked until now, together with the carry `w2d-carry-to-15051.md`).
- **The base:** master `cb5eebc0` or later, with the TASK-15050 stack merged. The brief predates it, so the agent reconciles every moved citation (Block A).
- **What TASK-15050 gives it:**
  - `CustomOfTheDay.ValueOn`, pinned against the engine, which catches a missing or malformed window;
  - the `(conn, tx)` customs read;
  - `DeriveDay` with the custom.
- **The open points are settled by R-D63:**
  - W2d-5: the three narrow file grants;
  - W2d-6: QUAL-BF-013 upgraded;
  - W2d-7: the window scope;
  - W2d-8: a whole-day closure only;
  - W2d-15: no open reach enumerated; the measurement covers the whole write;
  - W2d-16: the send check goes through `CustomOfTheDay`;
  - R-5a-94 judged, not cured.
- **The carry C-1 extends contract 7:** the send also covers a day a given-to-all paid custom's hours fill, measured against the day's planned hours from payroll's keys; never a 500.
- **Outside its files** (reported, routed by the Orchestrator): the frontend `customFillsDay` remark and ADR-043 D9's note.
- **F14's measurement** runs on a throwaway local PostgreSQL 16 cluster (port 55651).
- **Baselines:** Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220, vitest 1595.

**TASK-15051 dispatched** (`backend-infrastructure`, Opus) from master, in its own worktree. TASK-15051-T follows on its branch.

**TASK-15051 resumed** (2026-12-10). The first agent stopped on an API timeout at 09:38 Copenhagen time (08:38Z) on 2026-12-08, about 25 minutes in, before any build, commit or report.
- **What it left:** unbuilt edits to the three files W2d-5 grants. The Orchestrator saved them as found, as `9a984ca9` on the agent's branch (`worktree-agent-a6401b388da1fc048`):
  - `QuotaUseDeriver.cs`: the day filter on `RederiveIntervalAsync`;
  - `LocalAgreementProfileRepository.cs`: the one read-only method;
  - `HrBackdateWorklistRepository.cs`: the customs hand-off's rewrite, part done. It includes the removal of `ReadExportedMonthSpanAsync` and its SQL, which the agent found had no other caller, although W2d-5 calls it shared.
- **Its reasoning was lost:** it had written no design and no progress notes. Its transcript holds only its short running notes.
- **A fresh `backend-infrastructure` agent (Opus)** was dispatched on the same brief and rulings (R-D67), plus a resume section:
  - fast-forward to `9a984ca9`, and treat it as a draft to review, not as settled;
  - check three points: the removal above, any edit to `GetCoveredEmployeesAsync`, and the hunks in the shared `WorklistTriggerKinds` and `WorklistKinds`;
  - commit on top of the WIP; the gate's diff base stays master `3f166866`;
  - write progress notes into the report after each step.

**TASK-15051 returned** (2026-12-10; the resumed `backend-infrastructure` agent, Opus 5.5). Commit `cc602a52`, on the first agent's WIP `9a984ca9`, which it reviewed and kept whole. The report is `.claude/plans/s150/reports/TASK-15051-report.md`.
- **What it built, in plain words:**
  - a customary-day write recounts vacation use on every day whose custom changes, for every employee it covers, under the standard lock order;
  - a clock-time ("off from 12:00") custom cannot be saved where an office-hours window it needs is missing, and the window cannot be removed afterwards (RQ-g, both directions);
  - the send covers a whole-day closure day, and a day a given-to-all paid custom fills (RQ-h, W2d-8, C-1).
- **Gate:** 0 errors; Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220; GOLDEN-CHECK and the source check print nothing. Lock census: 21 exclusive and 3 shared, with `employee-` call sites 13 → 14 (one helper serves the four routes).
- **Three Docker reds, by design,** for TASK-15051-T:
  - `CustomaryDaysTests.CreateWithdrawReinstate_EachAudited` (RQ-g);
  - `ClockTimeCustomRefusalTests`' Friday fact (RQ-g);
  - `SendCheckCalendarTests.December24_ClosureDay_NotCovered` (RQ-h).
- **Nine declared deviations.** Among them:
  - the event is enqueued before the re-derivation, so the revaluation names it as trigger;
  - `ReadExportedMonthSpanAsync` was removed as dead;
  - RQ-g is read as a profile on every occurrence of a recurring custom, plus all five windows;
  - the profile PUT's refusal also refuses a no-op save.
  - Step 5a judges them.
- **F14 measured** on a local PostgreSQL 16 cluster:
  - the demo world (1,925 covered employees): about 1.0-1.5 s per write;
  - a constructed 3,251-employee case with 6,459 booking days re-derived: 60 s for the create, under the exclusive pay-inputs lock.
  - The remaining cost is a new `shortcut(pending)` at `CustomaryDayEndpoints.cs:706`, registered at the merge.
- **R-5a-85** is closed by the lock order. **R-5a-94** was judged, not reached; no cure built.

**R-D68, TASK-15051-T's dispatch ruling** (`.claude/plans/s150/rulings/d68.md`; appended, with R-D63 and the carry C-1, to `.claude/plans/s150/TASK-15051-T.md`). It settles:
- fact 3 on TASK-15051's RQ-g scope and codes, plus two added cases;
- fact 4: a part-day closure answers 422, plus C-1's five facts;
- fact 9 on W2d-6's "upgraded" branch, with the positive case;
- fact 7 pins both QUAL-289 triggers in order;
- the three reds re-pinned from the spec;
- deviations 3, 5, 6 and 7 pinned as built;
- M-39 for CI-M2, and at least four local mutations.

**TASK-15051-T dispatched** (`test-qa`, Sonnet; R-5a-138 has ended) on `cc602a52`, in TASK-15051's worktree.

**NU1903 pinned on master** (Orchestrator, small task, 2026-12-10).
- **The cause:** an advisory published that day, CVE-2026-128145 (GHSA-jhxf-6qff-p2jg), a .NET denial-of-service bug fixed in 10.0.16. It flags `Microsoft.Bcl.Cryptography` 10.0.2, which `Microsoft.IdentityModel.Tokens` 8.23.0 pulls in; 8.25.0 still asks for 10.0.2. With warnings as errors, the plain build failed at restore, on master too.
- **The fix:** a direct `Microsoft.Bcl.Cryptography` 10.0.16 reference in `StatsTid.Auth.csproj`, which every project referencing Auth inherits, and in `StatsTid.Tests.Smoke.csproj`, which does not reference Auth. Each carries a comment naming its removal trigger.
- **Verified:** all 11 projects that resolve the package now resolve 10.0.16. Build 0 errors, 145 warnings, with no flag. Unit 2533 and Regression `Category!=Docker` 220 pass.
- **Not covered by this pin:** the advisory also names the .NET runtime itself (10.0.0-10.0.15). The local runtime and the Docker images take 10.0.16 when updated or rebuilt. The pin covers only the NuGet package.
- TASK-15051-T builds with `-p:WarningsNotAsErrors=NU1903` until its stack merges over this commit.

**Owner request, out of sprint (2026-12-10):** "I want to implement gemini into our review proces like we use codex."
- **The refinement** is in progress (`.claude/refinements/REFINEMENT-gemini-review-lens.md`, gitignored; revision 2). Cycle 1 ran with Codex and Fable, both APPROVED-WITH-WARNINGS or FINDINGS with no BLOCKER. The adjudicator ruled (`.claude/reviews/REFINEMENT-gemini-lens-rulings-c1.md`, R1-R18).
- **The tool:** the Gemini models now run through Google's Antigravity CLI (`agy`), not the Gemini CLI.
- **The adjudicator's timing ruling (R5):** the lens joins live checkpoints from S151's open, and nothing tracked changes before S150's close. The reason is that S150 is the Ponytail trial's last measured sprint.
- **The owner's first answer:** Q1 = (a), all four checkpoints, like Codex. Q2-Q4 are open: whether it gates the close or is trialled first, the outage rule, and the account.
- **The owner's second answer (2026-12-10):** Q2 = required from S151. The lens gates the sprint close, like Codex; no three-sprint trial first. The close-guard change (R6) and a narrow Gemini-only waiver file (R7) are therefore in scope. Both land after S150's close commit, with their own dual-lens review. The keep-or-drop rule is still written in advance and read at S153's close; a "drop" outcome would remove the gate too.
- **Q3 (the outage rule)** was put to the owner at 22:10 UTC and was unanswered when the machine restarted. It was asked again on 2026-12-11.
- **The owner's third answer (2026-12-11):** Q3 = (a), stop and ask every time. The Orchestrator's lean was (c), carry on at refinements and plans and stop at task and sprint-end reviews. The owner chose the strictest option. A Gemini outage at any of the four checkpoints pauses that checkpoint until the owner decides; no review is skipped silently. At sprint end, the decision takes the form of the Gemini-only waiver (R7).
- **The owner's fourth answer (2026-12-11):** Q4 = (a), a personal Google account with telemetry off. This matches Codex's ChatGPT login. The owner was told first that whether telemetry-off also stops model training is unconfirmed, and that under Q3's rule each spent free-tier quota becomes a pause that waits for the owner. The answer also authorises the install, the owner's one-time sign-in and the global deny rules (R1). All four questions are answered. Next come the machine-only setup and probes, then the refinement's cycle 2 on both lenses. Nothing tracked changes before S150's close (R5).
- **Setup paused (2026-12-11).** The installer the guides name as official (`https://antigravity.google/cli/install.ps1`) downloaded (HTTP 200) into an empty scratchpad folder to be read before running. It was removed from disk at once, most likely by the machine's endpoint security; Defender's detection list showed nothing. No workaround was tried. The owner decides whether `agy` may be installed on this machine.

**The machine restarted** (between 2026-12-10 23:34 UTC and 2026-12-11). Nothing was lost:
- TASK-15051-T had finished at 23:34 UTC, before the restart. Its completion notice was queued but never read, because the session was waiting on Q3.
- Its final report existed only in its transcript. The Orchestrator recovered it from the subagent transcript to `.claude/plans/s150/reports/TASK-15051-T-report.md`. The scratchpad copy had stopped at progress note [10]; it is kept beside the report as the progress log.
- No build, test or cluster was left running. The agent had stopped and deleted its PostgreSQL cluster and removed its two probe worktrees.

**TASK-15051-T returned** (`test-qa`, Sonnet 5.5). Tip `ecfeebe3` on `worktree-agent-a2f0eb360e7d369fa`, 7 commits on `cc602a52` (`4fd5868e` … `ecfeebe3`), 15 files, all under `tests/**`. The report is `.claude/plans/s150/reports/TASK-15051-T-report.md`.
- **What it pins, in plain words:**
  - a whole-day custom over a booked vacation recounts that day to 0 vacation days, and withdrawing or voiding it brings the day back (AC-2.13);
  - replaying a recorded month after later edits to customs, flex membership and office hours reproduces the month exactly (AC-2.14, M-39's fact);
  - a clock-time custom is refused without its window, and the window cannot be removed under it (RQ-g, 13 facts, deviations 5 and 6 pinned as built);
  - the send covers an empty whole-day closure day and a day a given-to-all paid custom fills, and still refuses part days that leave room (RQ-h, C-1);
  - the customs write and HR's on-behalf Skema save queue behind the same employee lock instead of deadlocking (R-5a-85, kind R);
  - the narrowing of the worklist to the days whose custom changes (W2d-6, which reverses R-D24's instruction) and QUAL-289's two triggers in order.
- **Docker facts:** 40 new, 1 renamed re-pin, 2 edited re-pins, all CI-pending. On a local PostgreSQL 16 cluster: 162 of 162 green at the tip; at the merge base `3f166866`, 23 of its 67 facts red, exactly the F-labelled ones.
- **The three reds re-pinned** (`// S150 R-D68:`):
  - `CreateWithdrawReinstate_EachAudited` gets its windows through the profile writer first;
  - the Friday clock-time fact seeds its custom by SQL, so payroll's backstop stays pinned;
  - `December24_ClosureDay_NotCovered` became `December24_WholeDayClosureDay_Covers_Sent` (200).
- **Mutations** on a local probe: `15051-T/L-1` … `L-9`, each red as predicted. M-39's unique red is the replay headline (closing −3.40 against the recorded −10.80). M-39 also reddens three Unit facts outside its files, listed in the report for CI-M2.
- **Gate:** build 0 errors (145 warnings + 21 NU1903); Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220; lock census 21 / 3; GOLDEN-CHECK and the source check print nothing.
- **Four brief contradictions,** each argued in the report. Among them: R-D68's "a window ending before it starts" cannot exist, because `init.sql`'s CHECKs forbid it, so only the off-whole-minute half is pinned.
- **Found, not fixed,** already on the merge's routing list: `useSkema.ts:1263-1267`, `CustomaryDayHours.cs:33-37`, ADR-043 `:472` and `:495`.

**Step 5a, cycle 1, dispatched** (2026-12-11) on `3f166866..ecfeebe3`, both lenses in parallel:
- **Fable `reviewer`:** the brief is the invariant review (re-derivation, lock order, auditability, RQ-g, the send, replay, security, the tests, false remarks). Its review is saved verbatim to `.claude/reviews/S150-TASK-15051-5a-fable-c1.raw.md`.
- **Codex** (legal rule logic, the high-risk override), in a detached review worktree `.claude/worktrees/codex-15051` at `ecfeebe3`. Output: `.claude/reviews/S150-TASK-15051-5a-codex-c1.raw.md`.

**Step 5a, cycle 1: both lenses APPROVED-WITH-WARNINGS, no BLOCKER.**
- **Fable `reviewer`** (`.claude/reviews/S150-TASK-15051-5a-fable-c1.raw.md`, `reviewed-by-model: claude-fable-5-2`, against `ecfeebe3`): 1 WARNING, 8 NOTEs (two of them unproven).
  - **Verified by reading:**
    - the vacation recount agrees with pay on every employee-day it traced, using payroll's own precedence function in the right state for each of the four writes;
    - there is no lock inversion, R-5a-85 is closed and R-5a-94 is correctly judged not reached;
    - both clock-time refusals are sound, with no dead end;
    - the send's verdict matches the screen and payroll for every listed case, and is exact at the rounding edge;
    - replay uses the frozen customs, and the hand values check;
    - security is unchanged, and both 400 bodies are date-free.
  - **W (the lock span):** the `shortcut(pending)` at `CustomaryDayEndpoints.cs:706` says "Medium, when measured as a problem". The measured 60 s is twice the 30 s after which every waiting pay-input writer fails (F9, `PayInputsLock.cs:44-46`). The threshold is about 3,000 re-derived booking-days in one write.
  - **N:** two remarks go false at merge and are not routed: `SkemaEndpoints.cs:2811-2815` and `CustomaryDayRepository.cs:86-88`. The register rows QUAL-BF-013, QUAL-BF-017 and F13's writer list also need aligning.
  - **N:** the race fact is labelled R but is red on the base; its docstring quotes "Only 1 waiter" where the run saw "Only 0"; the T report's "the 23 red are exactly the F facts" is off by this fact.
  - **N:** `ReplayAfterLiveEditsTests` calls the paid day off it writes a "closure" (Codex raises the same point).
  - **N:** M-39's docstring names one Unit twin; the T pass observed three.
  - **N:** deviation 6 is stricter than payroll in two places (a weekend occurrence with no profile; an agreement whose first profile starts after the custom's day). Both have a way out.
  - **N (unproven):** an agreement-record gap on a booked day would make an all-agreements customs write answer 500.
  - **N (unproven):** a malformed office-hours window could still give a 500 at the send.
  - **N:** three behaviours have no fact of their own: a booking under an outranked custom left untouched, a transfer inside the reach, and reinstate's recount.
- **Codex** (`.claude/reviews/S150-TASK-15051-5a-codex-c1.raw.md`, exit 0): 2 WARNINGs, 1 NOTE. Replay reads the frozen customs; the closings and 0.6167 check out.
  - **W:** unknown custom hours can still give a 500 at the send (`ApprovalEndpoints.cs:2296`): under `OFFICE_HOURS`, a "legacy" off-minute window makes `PlannedHoursOn` throw before `ValueOn` can answer unknown. This is Fable's second unproven NOTE.
  - **W:** an agreement gap aborts the organisation's whole customs write (`CustomaryDayEndpoints.cs:713`, `QuotaUseDeriver.cs:414`), missing W2d-6's "where it cannot be decided, list the day". This is Fable's first unproven NOTE.
  - **N:** the replay class's "closure" wording.
- **The two lenses agree** on the two contested states. They differ on whether either can be reached through the system's own writers. Under the no-concrete-case rule, a read-only **`trace` agent** was dispatched (2026-12-11) to settle reachability of both, with cited writer paths and the smallest fix line. The rulings on those two wait for it.

**The trace returned (2026-12-11): both states can be made only by direct SQL.**
- **An agreement gap under a booked day.**
  - No writer ever ends, shortens or deletes an agreement record: the temporal router only creates or fills coverage, and no DELETE path exists.
  - The only uncovered stretch is before the first record. No booking can be made there, because the save needs profile resolution to succeed on the day.
  - Every re-deriving writer would fail closed the same way on such a state.
- **A malformed office-hours window at the send.**
  - The throw is real.
  - But the profile writer refuses both malformed shapes with a 400, no seed or migrator writes the columns, and `init.sql`'s CHECK blocks the inverted shape. An off-minute window is storable only by SQL.
  - Every other reader of that day fails on it too.
- **Found on the way, pre-existing:** a user created through the admin route has an organisation record from the beginning of time but an agreement record only from the day of creation. If HR backdates the profile to before that day, a timesheet save there answers a plain 500, where a day with no profile gets a named 422. Nothing is written or miscounted.

**R-5a-151, the Orchestrator's rulings on cycle 1** (`.claude/plans/s150/rulings/r5a151.md`). In plain words: the change is right; what remains is one registration that understates a measured limit, and test texts and labels that say slightly less than the truth.
- **1. The lock span (Fable W):** a registration at the merge, not a code change.
  - The class is already registered for the configuration publish (F9), and its cure is F12's set-based upgrade.
  - `shortcut(pending)` at `CustomaryDayEndpoints.cs:706` becomes `shortcut(F14)`. F14's row is rewritten: the hand-off's cost is retired, and the remaining cost is the whole write.
  - The marker and the row state the trigger in numbers: about 3,000 re-derived booking-days in one write, about 30 s (F9's wait limit), or F12's upgrade.
  - It stays Medium: the demo world's largest organisation stays under the threshold, about 19 s even if everyone had booked. Told to the owner.
- **2. Two remarks false at merge (Fable N):** merge items, with three register rows (QUAL-BF-013 closed, QUAL-BF-017 restated, F13's writer list).
- **3-5. Test fixes (Fable N, Codex N):**
  - the race fact relabelled F, with the observed message and its reason;
  - the replay class's "closure" renamed to a paid day off;
  - M-39's docstring names one Docker red and three Unit reds. CI-M2's expected list gets the same four.
- **6. Deviation 6's over-strictness (Fable N):** accepted as built. A recurring clock-time custom over a weekend gap, or before another agreement's first profile, is refused although payroll would not refuse it. Each has a way out, and nothing is miscounted. Told to the owner.
- **7. Coverage (Fable N):** three Docker facts are added:
  - a booking under an outranked custom stays untouched;
  - reinstate's recount;
  - a transfer between organisations inside the reach.
- **8, 9. The two contested states:** no change, recorded as reachable only by direct SQL.
  - The trace's catch-and-skip at the deriver is not taken: it would hide a data gap no worklist row reports, against the fail-closed rule.
  - A catch at the send alone would make one reader tolerant while every other reader of the day fails closed.
  - Codex's two WARNINGs are recorded as NOTEs refuted for reachability: a concrete state, but no path to it.
- **10. The trace's pre-existing find:** registered as **QUAL-292** (M, D-usability), with three remedies for later choice, recorded neutrally.

**TASK-15051-T fix c1 dispatched** (`test-qa`, Sonnet; tests only) on `ecfeebe3`, in the stack's worktree, for items 3, 4, 5 and 7.
- It reuses the first T pass's cluster scripts and shim, in one probe worktree at a time, because only about 4.9 GB is free.
- The report is written as it goes to the 2026-12-02 scratchpad's `reports/TASK-15051-T-fix-c1-report.md`.

**TASK-15051-T fix c1 returned** (`test-qa`, Sonnet 5.5). Tip `7c50ba69`, four commits on `ecfeebe3` (`33318e20`, `d0fd36e8`, `3e6d8c21`, `7c50ba69`), 4 test files, nothing outside `tests/**`. The full report was saved from its final message to `.claude/plans/s150/reports/TASK-15051-T-fix-c1-report.md`. The agent wrote its scratchpad copy only at the end, as a short summary, not as it went.
- **Item 3:** the race fact is kind F.
  - On the base the message is "Only 0" or "Only 1" waiters, depending on which of two 30-second clocks fires first: the HR save's own command timeout or the poll's.
  - A diagnostic base run saw 1. The customs write is never seen waiting.
- **Item 4:** the helper and the non-vacuity fact were renamed from "closure" to "paid day off", with the figures unchanged.
- **Item 5:** M-39's four expected reds are named.
- **Item 7:** three Docker facts, each red on the base `3f166866` and green at the tip on a local cluster:
  - a booking under an outranked custom stays untouched, with an AC control that is recounted (L-7 reddens it);
  - reinstate's recount, whose third event names `REINSTATED` (L-1 reddens it);
  - a transfer to another organisation and back, through the users PUT, not SQL. The booking on a day in the other organisation stays untouched; the one in the writer's organisation is recounted.
- **One honest limit:** the transfer fact has no single-guard mutation. The `ChangesDay` stretch test and two organisation-keyed reads each hold it, and only removing all three turns it red.
- **Gate:** 0 errors; Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220; lock census 21 / 3; GOLDEN-CHECK and the source check print nothing. The probes were removed and the cluster deleted; 4.9 GB free.

**Step 5a, cycle 2, dispatched** (2026-12-11) on `ecfeebe3..7c50ba69`, both lenses in parallel. Codex's review worktree was moved to `7c50ba69`. Codex is asked to contest rulings 8 and 9 only with a writer path. Both are asked whether the transfer fact's redundant guards are harmless.

**Step 5a, cycle 2: both lenses APPROVED.**
- **Codex** (`.claude/reviews/S150-TASK-15051-5a-codex-c2.raw.md`, exit 0): no findings.
  - Its cycle-1 NOTE is resolved, and the new facts' values are right.
  - The transfer fact earns its place, and the redundant guards are harmless.
  - The race fact's kind F is honest.
  - It did not contest rulings 8 and 9.
- **Fable `reviewer`** (`.claude/reviews/S150-TASK-15051-5a-fable-c2.raw.md`, `reviewed-by-model: claude-fable-5-2`, against `7c50ba69`): three optional NOTEs. Every cycle-1 finding is RESOLVED, ROUTED to the merge, or closed by ruling; none is OPEN.
  - **N (unproven):** the race docstring states an inferred cause ("the save's clock started first") as observed.
  - **N (unproven):** the transfer fact could catch the stretch guard alone. If the other organisation had a custom on that day, seeded by SQL so nothing had recounted (fact (a)'s method), removing the guard alone would recount the booking and turn the fact red.
  - **N:** two docstrings promise a detail the body does not assert: the AC event's trigger kind, and `usedDelta` −1.0 for 2024.

**R-5a-152, the Orchestrator's rulings on cycle 2** (`.claude/plans/s150/rulings/r5a152.md`). All three NOTEs are adopted, although Fable calls them optional. Each is a few lines, the owner has repeatedly preferred the complete fix, and the second closes a real gap: a guard no fact catches alone.
- **1:** the race docstring says what was observed, and marks the cause as inferred.
- **2:** the transfer fact gains the seeded STY02 custom, with its reason, and the expected values are unchanged.
  - It must be proven on the local cluster: red under L-10 alone, red on the base, green at the tip.
  - If L-10 alone stays green, the seed is removed and the observed values reported.
- **3:** two assertions are added instead of the text being trimmed.

**TASK-15051-T fix c2 dispatched** (`test-qa`, Sonnet; tests only) on `7c50ba69`, in the stack's worktree. Cycle 3 on both lenses follows (cap 5). R-5a-151's merge items stand.

**TASK-15051-T fix c2 returned** (`test-qa`, Sonnet 5.5). Tip `5bf1c3fd`: two commits (`7e840929`, `5bf1c3fd`), 2 test files, 14 insertions and 7 deletions. The report is `.claude/plans/s150/reports/TASK-15051-T-fix-c2-report.md`.
- **The race docstring** now separates what was observed (one base run read "Only 0", a diagnostic run "Only 1") from the inferred cause (two 30-second clocks starting within milliseconds).
- **The transfer fact** seeds the STY02 custom by SQL, with its reason. On the local cluster:
  - green at the tip, red on the base;
  - red under L-10 alone: the first-year check (`:294`) expected `(0, 0, 1)` and read `(0.0000, 0.0000, 2)`, because the 2026 booking was recounted and a second event written. The seed stays.
- **Two assertions:** fact (a) asserts the trigger kind `CUSTOMARY_DAY_CHANGE`, and fact (c) asserts `usedDelta` −1.0 for year 2024.
- **Gate:** 0 errors; Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220; GOLDEN-CHECK and the source check print nothing; the cluster and the probe were removed.
- **The report's "166 against 165 warnings" is not a new warning.** 166 is what TASK-15051 and the first T pass reported (145 + 21 NU1903); fix c1 counted distinct NU1903 texts (20). The merge GATE re-counts on master, where the pin removes NU1903.

**Step 5a, cycle 3: both lenses APPROVED at `5bf1c3fd`. Step 5a closes at cycle 3.**
- **Codex** (`.claude/reviews/S150-TASK-15051-5a-codex-c3.raw.md`): one cosmetic NOTE, a duplicated clause in the transfer fact's docstring.
- **Fable `reviewer`** (`.claude/reviews/S150-TASK-15051-5a-fable-c3.raw.md`, `reviewed-by-model: claude-fable-5-2`): every cycle-2 NOTE RESOLVED, plus three NOTEs:
  - the same duplicated clause;
  - the Orchestrator's own cycle-3 briefs misquoted the L-10 run as expecting `(1.0000, 1.0, 1)` (the figures above are the report's, and right);
  - the fact is proven against the first guard only, by design and as its docstring says.
- **R-5a-153** (`.claude/plans/s150/rulings/r5a153.md`):
  - the duplicated clause is deleted at the merge, comment only (Small Tasks Exception; Step 7a covers it);
  - the misquote is corrected here;
  - no action on the third NOTE.

**Step 5α** (the Constraint Validator) was dispatched in parallel with cycle 3, on `3f166866..5bf1c3fd`, commit by commit against each agent's declared scope.

**Step 5α: PASS** (`constraint-validator`; `.claude/plans/s150/reports/S150-TASK-15051-stack-5alpha.md`). All nine checks pass.
- Every commit stays in its agent's declared scope.
- Trailers: Opus on TASK-15051's two commits, Sonnet on the 13 test commits.
- No golden, seed, fingerprint, project or build file changed.
- No local-cluster shim was committed.
- **Three FLAGs, all accepted by the Orchestrator:**
  - `ReadExportedMonthSpanAsync` was removed. Its one caller was the customs hand-off this task rewrote; W2d-5's premise "another writer calls it" was wrong.
  - Remark-only hunks sit outside the granted methods in `HrBackdateWorklistRepository.cs`. Each remark became false with the change (PAT-032).
  - The send adapters inject `CustomOfTheDay` and `DailyNormCalculator`. This is a necessary consequence of W2d-16 and C-1; no route or authorisation changed.
  - Both Step 5a lenses had read the three deviations without objection.

**The TASK-15051 stack merged** (2026-12-11): `f97432fd`, a `--no-ff` merge of `5bf1c3fd`, with no conflict. Master's only changes since the base `3f166866` were records and the NU1903 pin.

**Merge items** `bc450a65` (Orchestrator; comments and records only):
- the marker `shortcut(pending)` → `shortcut(F14)` with its numeric trigger;
- five remarks made true (the Skema save's lock-order remark, the customs repository's lock order, `CustomaryDayHours`, the skip path's callers, `useSkema.ts`'s `customFillsDay`);
- the transfer fact's duplicated clause;
- ADR-043's two as-built notes (the decision text kept as written);
- F14 re-scoped with TASK-15051's measurements, and F13 gains the customs writer;
- QUAL-BF-013 closed, QUAL-BF-017 restated;
- the CI-W2 and CI-M2 carry for this stack, with M-39's four expected reds.

**GATE on master `bc450a65`: green.**
- build 0 errors, 145 warnings (no NU1903 flag; the pin holds);
- Unit **2533**, DemoSeed **203**, Regression `Category!=Docker` **220**;
- `check_docs`, `check_endpoint_contracts`, `check_openapi_convention` and `check_openapi_sync` all pass their hard checks;
- GOLDEN-CHECK against `3f166866` prints nothing;
- eslint and `tsc` on the one frontend file edited (a comment).

The stack's worktree and Codex's review worktree were removed, and the merged branch was deleted.

**R-D69, TASK-15054's dispatch ruling** (`.claude/plans/s150/rulings/d69.md`). It is appended to `.claude/plans/s150/TASK-15054.md` together with R-D63 and the W2d adjudication, which the brief lacked until now.
- **The base:** local master, carrying both merged W2d stacks and the NU1903 pin. The worktree is created by the Orchestrator from local master, so it does not start from the lagging `origin/master`.
- **The settled points:**
  - W2d-9: the norm remarks were TASK-15050's, so contract 6's remark duty is struck.
  - W2d-11: no HR-facts change; the HR editor reads the balance summary.
  - W2d-14: a `LEAVER` exit date is served null.
  - W2d-18: contract 2 is accepted.
- **The carry** (R-5a-142 item 3): the team overview's stale `(2h1)` remark and its log line, which still say a failed fraction read degrades every row. Since W2d-3, only the days no dated record covers fall back. The log string is the one non-comment line granted, and no test asserts it.
- **The tests stay compiling:** new response members must keep every existing construction compiling, or the agent stops and reports.
- **REGEN** is the Orchestrator's after the merge. Step 5a is Fable only (`PLAN-s150.md:466`); Codex reads this code at Step 7a.
- **Baselines:** build 0 / 145, Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220, lock census 21 / 3.

**TASK-15054 dispatched** (`backend-infrastructure`, Opus) in the worktree `.claude/worktrees/w2d-15054` (branch `s150-15054`), created by the Orchestrator from local master `50565d6c`. TASK-15054-T follows on its branch with its own dispatch ruling. The report is written as it goes to the 2026-12-02 scratchpad's `reports/TASK-15054-report.md`.

**TASK-15054 returned** (2026-12-11; `backend-infrastructure`, Opus 5.5). Commit `83b94355` on `s150-15054`, 5 files (+207 / −29), nothing under `tests`, `frontend`, `docs`, `docker` or `tools`. The report is `.claude/plans/s150/reports/TASK-15054-report.md`.
- **What it built, in plain words.** The balance summary and the leader's team overview now serve the latest recorded month's flex outcome beside the balance:
  - whether the cap was hit, and the hours it removed;
  - the month's exit, as the last exit's kind plus the sums over every exit;
  - the minus-cap breach, where null (not measured) and 0 (within the cap) are distinct answers;
  - the hours a daily cap left out.
  - **Who sees what is unchanged.** The figures ride the two existing reads under their existing checks, and the team overview withholds them exactly as it withholds the balance (OQ-5).
  - **A leaver's exit date is blanked inside the query** (W2d-14), so no caller can get it.
- **The R11 section** names each endpoint and every scope check by line; none changed.
  - The team overview also answers 403 "No actor identity", which the brief had missed.
  - The pre-save balance is the balance summary (W2d-11); nothing was built for it.
- **The carry:** the `(2h1)` remark and its log line now say a failed fraction read affects only the days no dated record covers.
- **Gate:** build 0 / 145; Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220; lock census 21 / 3; GOLDEN-CHECK and the source check print nothing; `check_docs` and `check_endpoint_contracts` pass.
  - The query was checked on a local PostgreSQL 16 cluster (port 55653) against rows seeded through the real CHECK; the cluster was then deleted.
- **One Docker red, by design:** `S120BalanceSpecRuntimeTests.Summary_Get200_Composite_…`, whose exact key set meets the 16th key.
  - `check_openapi_sync` will show drift until the REGEN (+82 lines).
  - TASK-15053's typed mocks will need the member after `gen:api`.
- **Six declared deviations.** The first needed a ruling: **one nested member `flexOutcome`** (`FlexOutcomeInfo`), not eight flat members.
- **Found, not fixed (Low):** stale history comments at `BalanceResponses.cs:5-11` and `SkemaResponses.cs:25`.

**R-D70, TASK-15054-T's dispatch ruling** (`.claude/plans/s150/rulings/d70.md`), appended to `.claude/plans/s150/TASK-15054-T.md` with R-D63 and the W2d adjudication.
- **TASK-15054's deviation 1 is accepted by the Orchestrator.** The nested `flexOutcome` gives one withholding gate instead of eight, types the three CHECK-guaranteed members non-null, and lets one record serve both endpoints (PAT-012). Deviations 2 to 6 are accepted too.
- **The facts settled:**
  - W2d-14: a `LEAVER` exit date is null, and a `LEFT_SCHEME` date is served;
  - the breach's null and 0 stay distinct;
  - `flexOutcome` is present on the team overview exactly when the state is `recorded`;
  - W2d-11: an HR caller reads the summary, exempt from the month gate;
  - W2d-12: an Employee gets 403; a non-approver leader with organisation scope gets no row; an unsent month's row carries null;
  - the summary's three 403s keep their bodies free of the outcome.
- **The re-pin:** the one red is re-pinned from the spec.
- **Mutations:** at least four, run on a local cluster (port 55654), one probe at a time, because about 5 GB is free.

**TASK-15054-T dispatched** (`test-qa`, Sonnet) on `83b94355`, in the worktree `.claude/worktrees/w2d-15054`.

**Gemini lens, out of sprint (2026-12-11 to 2026-12-13).**
- **The owner allowed the install** on this machine ("yes it may").
- **The official command could not run.** `irm https://antigravity.google/cli/install.ps1 | iex`, after the installer's text was read without saving it, failed: Windows PowerShell cannot reach any internet address, `microsoft.com` included, while Git's `curl` reaches Google's addresses directly with no proxy configured.
- **Two separate controls on this managed machine** target the installer's pattern: a downloaded `.ps1` is removed from disk, and PowerShell has no internet access.
- **Asked how to proceed** (check with IT, repeat the installer's steps with `curl`, or park), the owner answered "Retry now". The retry failed the same way.
- **The `curl` route was not taken.** It would go around both controls, so it waits for an explicit owner choice.
- **Recorded in** `.claude/refinements/REFINEMENT-gemini-review-lens.md`.

**TASK-15054-T returned** (`test-qa`, Sonnet 5.5). Commit `384b7cb5` on `s150-15054`: 6 test files (+599 / −5), nothing outside `tests/**`. The full report was saved from its final message to `.claude/plans/s150/reports/TASK-15054-T-report.md`; the scratchpad file held only its progress log, saved beside it.
- **The facts:** 20 new Docker facts plus the re-pin. 21 of 21 green at the tip on a local PostgreSQL 16 cluster (port 55654); at the base `50565d6c`, 17 red (F) and 4 green (R).
  - `FlexOutcomeSummaryTests` (9): each cap state; a `LEFT_SCHEME` exit with its date; a `LEAVER` exit with its date null and absent from the body; the breach's null and 0 as distinct answers; no record gives a null outcome, as the balance is.
  - `TeamOverviewAggregateTests` (+6): recorded, withheld (DRAFT, REJECTED, no period) and none; the per-row `LEAVER` null; the Employee caller's 403; a non-approver leader with organisation scope gets no row.
  - `SiblingReadMonthGateTests` (+5): the summary's three 403s with bodies free of any figure or date; a submitted month served; HR reads an unsent month's outcome (W2d-11).
- **The re-pin:** `S120BalanceSpecRuntimeTests`' key set goes from 15 to 16 (`// S150 R-D70:`), and asserts `flexOutcome` null for a no-record employee.
- **Mutations** `15054-T/L-1` … `L-4`, each red as predicted:
  - the withholding gate dropped;
  - a null breach mapped to 0;
  - the `LEAVER` `CASE` removed;
  - an outcome served with no recorded month.
- **Gate:** build 0 / 145; Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220; lock census 21 / 3; GOLDEN-CHECK and the source check print nothing.
- **A spec note:** the CHECK also allows a null breach on a `LEFT_SCHEME` exit that is not on the month's last day. It is pinned only as stored.

**Step 5a, cycle 1, dispatched** on `50565d6c..384b7cb5`, Fable alone (no Codex row, `PLAN-s150.md:466`). The brief asks Fable to weigh access control and the payroll-context boundary, since it is the only lens. **5α** was dispatched in parallel.

**Step 5α on the TASK-15054 stack: PASS** (`.claude/plans/s150/reports/S150-TASK-15054-stack-5alpha.md`). All nine checks pass.
- Both commits stay in scope: Opus on `83b94355`, Sonnet on `384b7cb5`.
- No Payroll or RuleEngine code is referenced.
- No route or authorisation changed; no frozen file changed; no shim was committed.
- Its two FLAGs, the helper `FlexOutcomeOf` and the comment-only edits, are deviations R-D70 had already accepted by name.

**Step 5a, cycle 1 (Fable alone): APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15054-5a-fable-c1.raw.md`, `reviewed-by-model: claude-fable-5-2`). 2 WARNINGs and 4 NOTEs; no BLOCKER.
- **Verified sound:**
  - the outcome is always the balance's own month (one query, ledger rows only, no tie);
  - every access check precedes the read;
  - the team overview gates the outcome with the same two inputs as the balance;
  - a `LEAVER` date never leaves the database;
  - the payroll boundary holds;
  - `[AllowedValues]` equal the CHECK;
  - the tests' values are literals and their mutations hit the right lines.
- **W1:** the restated cap state reads as "nothing was removed". The engine overwrites the state at every stretch's cap test but sums the removed hours, so `WITHIN_CAP` with removed hours above 0 is reachable when an earlier stretch was capped. A screen keyed on the state would hide forfeited hours.
- **W2:** no fact sends a populated `flexOutcome` through the spec-runtime matcher. A later `EXCEPTION` state could drift from the published enum unnoticed.
- **NOTEs:**
  - the breach's null reasons were incomplete;
  - the out-of-scope leader fact uses an unseeded actor (unproven);
  - the Employee-caller fact's body checks are vacuous;
  - merge items (two stale history comments, `EXCEPTION`'s carry, deviations 4 and 5).

**R-5a-154, the Orchestrator's rulings** (`.claude/plans/s150/rulings/r5a154.md`). The Orchestrator verified W1's case in `FlexBalanceRule`.
- **1. W1, in three parts:**
  - **(a)** the comments rewritten, comment only (Small Tasks Exception), at `3232ee3f`;
  - **(b)** the carry C-3 and C-4 to TASK-15053: the nested `flexOutcome`, and removed hours shown whenever above 0, never keyed on the state, worded as removed at the cap;
  - **(c)** a `WITHIN_CAP`-with-removed-hours fact.
- **2. W2:** a populated outcome through the matcher on both endpoints, with the post-REGEN behaviour proven in a probe.
- **3. NOTE 1:** done in `3232ee3f`.
- **4. NOTE 2:** a real leader seeded in a disjoint organisation, with the scope validator's refusal asserted, or the docstring softened to what is proven.
- **5. NOTE 3:** no action.
- **6. NOTE 4:**
  - the stale history comments are fixed at the merge;
  - `EXCEPTION` is carried to TASK-15060 (`.claude/plans/s150/rulings/w2e-carry-to-15060.md`);
  - deviations 4 and 5 stand accepted by R-D70.

**TASK-15054-T fix c1 dispatched** (`test-qa`, Sonnet; tests only) on `3232ee3f`, for items 1(c), 2 and 4. Cycle 2, Fable, follows.

**TASK-15054-T fix c1 returned** (`test-qa`, Sonnet 5.5). Commit `b5f6ebb9` on `3232ee3f`: 4 test files (+108 / −4), tests only. The report is `.claude/plans/s150/reports/TASK-15054-T-fix-c1-report.md`.
- **Item 1(c):** `Summary_WithinCap_WithRemovedHours_ServedAsRecorded` (F). It is the engine's off-and-back-on month: the first stretch settles at 47, its cap test removes 10, the exit forfeits 37, and the last stretch closes 6.5 within the cap. A mutation serving removed hours only under `FORFEITED` or `PAID_1_1` turns it red (10 against 0).
- **Item 2:** a populated `flexOutcome` goes through the spec-runtime matcher on the summary (S120) and on a team-overview row (S116), both F.
  - **The probe proof:** the spec was regenerated into a probe only (+82 lines), and both facts pass against it.
  - A bogus `capState` turns them red: on their own assertions with the committed spec, and from the matcher itself with the regenerated spec ("NOT in the schema's enum set").
- **Item 4:** the out-of-scope leader fact now uses the real leader `mgr02` (STY05, disjoint) and asserts the scope validator's reason, "Actor scope does not cover target organization".
  - The validator reads the token's scopes, so the response cannot tell a real leader from an unknown actor. The docstring now says so.
- **Gate:** build 0 / 145; Unit 2533, DemoSeed 203, Regression `Category!=Docker` 220; GOLDEN-CHECK and the source check print nothing.
  - The local cluster was stopped and deleted, and the probe was removed; no listener was left (the Orchestrator checked).

**Step 5a, cycle 2, dispatched** (Fable) over `384b7cb5..b5f6ebb9`: the Orchestrator's comment fix `3232ee3f` and the test fix.

**Step 5a, cycle 2 (Fable): APPROVED** (`.claude/reviews/S150-TASK-15054-5a-fable-c2.raw.md`, `reviewed-by-model: claude-fable-5-2`, against `b5f6ebb9`).
- **Cycle 1's findings:** both WARNINGs and NOTEs 1 and 2 are RESOLVED, NOTE 4 is ROUTED, and nothing was weakened.
  - The rewritten meanings were verified line by line against `FlexBalanceRule` and the CHECK.
  - The `WITHIN_CAP` fact follows the engine step by step.
  - The two matcher facts are consistent with the matcher's code, and live after the REGEN.
  - The out-of-scope leader fact's softened docstring is true.
  - The carries to TASK-15053 and TASK-15060 are sufficient.
- **Three NOTEs:**
  - one comment still let a cap change alone explain removed hours beside "within cap";
  - the two matcher facts seed a month the engine would not record (no effect on what they prove);
  - two pointer drifts.

**R-5a-155** (`.claude/plans/s150/rulings/r5a155.md`): **Step 5a closes at cycle 2.**
- The comment and the test docstring are fixed at the merge.
- The seeds stand, recorded.
- The carry's line pointer is corrected.

**The TASK-15054 stack merged** (2026-12-13): `1f91306d`, a `--no-ff` merge of `b5f6ebb9`, with no conflict.
- **Merge items** `8b80c56b`, comments and records only:
  - R-5a-155's two;
  - the stale history comments `BalanceResponses.cs:5-11` (restated as S120 history) and `SkemaResponses.cs:25` (the count at that check).
- **GATE on master: green.** Build 0 / 145; Unit **2533**, DemoSeed **203**, Regression `Category!=Docker` **220**; `check_openapi_sync`, `check_docs`, `check_endpoint_contracts` and `check_openapi_convention` all pass their hard checks; GOLDEN-CHECK against `50565d6c` prints nothing.
- **REGEN** `93741633`: `docs/api/openapi.json` gains `FlexOutcomeInfo` and `flexOutcome` on both responses (+82 lines, 229 schemas), and `check_openapi_sync` is green.
  - `frontend/src/lib/api-types.ts` was regenerated and then left unchanged on master (+20 lines when generated). With `flexOutcome` required, the frontend's typed mocks would stop compiling until updated.
  - So TASK-15053 runs `gen:api` in its worktree as its first action, with the mocks, as TASK-15052 did after the TASK-15050 stack's REGEN.
- The worktree was removed and the branch deleted.

**R-D71, TASK-15053's dispatch ruling** (`.claude/plans/s150/rulings/d71.md`). It is appended to `.claude/plans/s150/TASK-15053.md` with R-D63, the W2d adjudication, and the carry `w2d-carry-to-15053.md` (C-1, C-3, C-4).
- **The base:** master after the REGEN. The worktree `.claude/worktrees/w2d-15053` (branch `s150-15053`, at `5be8cc99`) was created by the Orchestrator, with a `node_modules` junction.
- **The first action:** `npm run gen:api`, committed alone. Then a data-only grant to add `flexOutcome` to any typed test mock that stops compiling, each file listed.
- **The settled points:**
  - the nested `flexOutcome`;
  - W2d-14: a leaver's month, never the day;
  - C-4: removed hours shown whenever above 0, never keyed on the state, and "Ingen flexgrænse" only for `NO_CAP_CONFIGURED` with 0 removed;
  - W2d-11: the pre-save balance from the summary, failing softly;
  - W2d-17 item 9: the HR-facts note rewritten;
  - W2d-13: the leaver list's note, with no figure;
  - C-1: the card's "full day" decided and reported.
- **Step 5a:** Fable alone (`PLAN-s150.md:466`).
- **The gate:** tsc, lint, `typecheck:e2e`, build, and vitest at 1595 plus the new tests.
- **Mutations:** at least three, with `VITEST_FS_MODULE_CACHE=false`.

**TASK-15053 dispatched** (`ux`) in `.claude/worktrees/w2d-15053`. The report is written as it goes to the 2026-12-02 scratchpad's `reports/TASK-15053-report.md`.

**TASK-15053 returned** (`ux`). Tip `f7997a61` on `s150-15053`: six commits, 11 files, frontend only. The report was saved from its final message to `.claude/plans/s150/reports/TASK-15053-report.md`.
- **What it built, in plain words:**
  - **The balance card and the team overview's expanded row** now say why a balance moved:
    - removed hours, whenever above 0, as "Fjernet ved flexgrænsen: X t", with "(flexgrænsen udbetaler timerne 1:1)" for `PAID_1_1`;
    - "Ingen flexgrænse" only with no cap and nothing removed;
    - "Ikke på flexordning i den afregnede måned";
    - a leaver's settlement by month, never the day; a scheme exit with its date when served;
    - the exit sums when above 0, the breach when above 0, and the daily excess.
    - A withheld or none row shows nothing.
  - **HR's editor** shows an off-scheme warning in four plain paragraphs: the settlement on the last day; the latest settled balance and what it is; the follow-up list and recalculation when the change is dated into a sent month; and that the save is still allowed. It fails softly ("Flexsaldoen kunne ikke hentes."), and Save stays enabled.
  - **The HR-facts note** is rewritten with R-D63's suggested text.
  - **The leaver list** carries a fixed settlement note with no figure.
  - **C-1:** the card's "Norm" is relabelled "Dagsnorm ultimo", with a tooltip.
- **Gate:** tsc, lint, `typecheck:e2e`, build, and vitest **1618 / 1618** (1595 + 23 new). Mutations L-2, L-2b, L-3, L-12 and L-13 … L-16 are red. The source check prints nothing.
- **Three declared deviations, for Step 5a:**
  - the shared helper `flexOutcomeLines` lives in `BalanceSummary.tsx`;
  - one `SkemaPage.test.tsx` assertion follows the relabel, beyond the data-only mock grant;
  - HR's balance shows only inside the warning, not on every visit.

**Step 5a, cycle 1 (Fable alone, `PLAN-s150.md:466`) and 5α dispatched** on `5be8cc99..f7997a61`.

**5α on TASK-15053: PASS** (`.claude/plans/s150/reports/S150-TASK-15053-5alpha.md`). All eight checks pass:
- frontend only;
- `api-types.ts` generator-shaped (+20);
- no hardcoded host;
- `useBalanceSummary.ts` unchanged;
- the typed mocks data only;
- no raw enum rendered.

Its FLAG is the declared `SkemaPage.test.tsx:636` assertion.

**Step 5a, cycle 1 (Fable alone): APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-TASK-15053-5a-fable-c1.raw.md`, `reviewed-by-model: claude-fable-5-2`). 4 WARNINGs and 4 NOTEs; no BLOCKER; all three deviations ruled acceptable.
- **Verified:**
  - removed hours show whenever above 0;
  - "Ingen flexgrænse" appears only when true;
  - a leaver is shown by month;
  - a null breach renders nothing;
  - no raw enum reaches the screen;
  - a withheld row shows nothing;
  - the warning never blocks the save and fails softly;
  - both notes are true.
- **W1:** the warning's payroll sentence says "dated into a month already sent". But "off from the 1st", saved after the previous month was paid, lists that month and holds later pay, because the reach starts one day before the change. The Orchestrator verified this at `EmployeeHrFactsEndpoints.cs:57`. The imprecise wording came from the brief's contract 3.
- **W2:** the warning compares today's membership, not the membership on the form's date. With a scheduled change it is missing before a real settlement in one reachable case, and spurious in another.
- **W3:** L-12's withheld half cannot fail, because a withheld row's panel never opens. The panel's withheld guard is pinned nowhere.
- **W4:** the warning is not announced to a screen-reader user.
- **NOTEs:**
  - tiny figures render "0 t" and "-0 t";
  - "noteres til HR" on the leaver list promises a screen that does not exist;
  - the 1:1 parenthesis in a mixed month (unproven);
  - test and comment drift.

**R-5a-156** (`.claude/plans/s150/rulings/r5a156.md`):
- **W1–W4:** all adopted.
  - The payroll sentence is keyed on the last day on the scheme.
  - The warning compares the membership on the form's date in normal mode, with two tests.
  - Two openable rows pin the withheld and malformed guards, with the mutation demonstrated.
  - The warning gets `role="status"` and `aria-describedby`.
- **NOTE 1:** lines that round to 0 are suppressed, and "-0" never shows.
- **NOTE 2:** "registreres" on the leaver list only.
- **NOTE 3:** no action.
- **NOTE 4:** the titles, four tests and the header line are fixed; the tooltip needs no action.
- **The three deviations are accepted.** The `SkemaPage.test.tsx:636` assertion is recorded as a grant.

**TASK-15053 fix c1 dispatched** (`ux`) on `f7997a61`. Cycle 2, Fable, follows.

**TASK-15053 fix c1 returned** (`ux`). Commits `5512e285` and `18431d82` on `f7997a61`: 7 files, frontend only. The report was saved from its final message to `.claude/plans/s150/reports/TASK-15053-fix-c1-report.md`.
- **The fixes:**
  - **The payroll sentence** is keyed on the last day on the scheme, with the "from the 1st" case spelled out. Old and new text are in the report.
  - **The warning** compares "Nej" with the membership on the form's date (`asOf.onFlex`); replace mode keeps today's facts. L-19 and L-20 pin the missing and the spurious case.
  - **Two openable rows** pin the withheld and malformed guards (`TeamRowDetail.test.tsx`), and M1 turns both red.
  - **The warning** is `role="status"`, with its id in "Nej"'s `aria-describedby` (L-21).
  - **A `shows()` gate** suppresses lines that round to 0, and `shownBalance` never shows "-0" (L-12, L-12b, L-22).
  - **The leaver list** says "registreres".
  - **Drift:** titles, four tests, the header line.
- **Gate:** tsc, lint, `typecheck:e2e`, build, vitest **1630 / 1630** (+12). Mutations M1, M2, M4a, M4b, M5a and M5b are red.
- **Process slips, recorded:**
  - the agent did not write its report file as it went, though its final message holds the full report;
  - one early targeted vitest run was started outside the shared lock, while no other agent was building.
- **Found, not fixed:** the `today == null` branch in `OffSchemeWarning` is unreachable, and L-23 pins the reachable behaviour.

**Step 5a, cycle 2 (Fable) dispatched** over `f7997a61..18431d82`.

**Step 5a, cycle 2 (Fable): APPROVED** (`.claude/reviews/S150-TASK-15053-5a-fable-c2.raw.md`, `reviewed-by-model: claude-fable-5-2`, against `18431d82`). There is no WARNING, and every cycle-1 finding is RESOLVED or ROUTED.
- **Verified:**
  - the payroll sentence against the HR-facts reach (`EmployeeHrFactsEndpoints.cs:56-58`; the worklist with no upper bound);
  - `asOf.onFlex`'s lifecycle. While a date read is in flight, Save is disabled, so no off-change can be saved against a stale warning;
  - the two openable rows and M1's reds;
  - the live-region markup;
  - the rounding gate at its edges.
- **Seven NOTEs:**
  - how a screen reader voices the warning (unproven);
  - "Ingen flexgrænse" beside a removal that rounds to 0,0;
  - a failed re-read that does not clear `asOf.onFlex`;
  - three drifted comments;
  - a same-day "Nej" on the open row's start (unproven);
  - a later month sent first (unproven);
  - test detail.

**R-5a-157** (`.claude/plans/s150/rulings/r5a157.md`): **Step 5a closes at cycle 2.**
- **The screen-reader check** is recorded as open, for a manual pass.
- **Merge items:**
  - the comment on "Ingen flexgrænse" is made true at one decimal;
  - a one-line state reset (`onFlex: null` on a failed re-read), under the Small Tasks Exception and covered by Step 7a;
  - three comments.
- **The two unproven edge cases** are recorded with what would prove them.

**TASK-15053 merged** (2026-12-13): `495705c8`, a `--no-ff` merge of `18431d82`, with no conflict. Merge items `14067774`.
- **GATE on master: green.** tsc, lint, `typecheck:e2e` and build exit 0; vitest **1630 / 1630**; `check_docs`, `check_endpoint_contracts` and `check_openapi_convention` pass; GOLDEN-CHECK against `50565d6c` prints nothing; `openapi.json` is unchanged since the REGEN.
  - The backend is unchanged since the TASK-15054 stack's GATE.
- The `node_modules` junction was unlinked first, then the worktree removed and the branch deleted.

**Wave 2d is complete:**
- the TASK-15050 stack (`a435935f`);
- the TASK-15051 stack (`f97432fd`);
- the TASK-15054 stack (`1f91306d`, REGEN `93741633`);
- TASK-15053 (`495705c8`).

**Next: W2e,** the manager's flex-cap exception (HRP-029): TASK-15060, -T, TASK-15061, -T, REGEN, TASK-15062.
- The plan builds it unless time runs short (`PLAN-s150.md:125`, the cut order's first item). No deadline makes time short in this project, so it is built.
- It merges before CI-W2 (`:216`).
- Its five briefs are not yet drafted. The `planner` drafts them from master, by W2c's and W2d's method. Then come the adjudication and each dispatch ruling.
- The carry to TASK-15060 (`.claude/plans/s150/rulings/w2e-carry-to-15060.md`, `EXCEPTION` in the served outcome) goes into the request.

**W2e briefs: the `planner` dispatched** (Opus, 2026-12-13) for TASK-15060, -T, TASK-15061, -T and TASK-15062, from master `d6187692`, by W2d's method: templates and an assembler in the 2026-12-02 scratchpad's `w2ebriefs\`, with the briefs landing in `.claude/plans/s150/`.
- **The request** is `planner-w2e-body.md`, in this session's scratchpad. It names the carries:
  - R-D53 Ruling 1 (`EXCEPTION` added to the CHECK by TASK-15060);
  - TASK-15040-T's "`EXCEPTION` is refused" fact, for TASK-15061-T to reverse;
  - ruling G1-R for TASK-15061-T;
  - the CI-M2 note on M-19;
  - the carry `w2e-carry-to-15060.md`;
  - where an `EXCEPTION` month renders on the W2d screens.
- The report is written as it goes to `w2ebriefs\REPORT.md`.

**The W2e briefs returned** (`planner`, Opus 5.5). Five briefs in `.claude/plans/s150/`: TASK-15060 (688 lines), -T (548), TASK-15061 (479), -T (475), TASK-15062 (341).
- **The method:** an assembler with 93 anchored ranges and 23 live quotes, with the folder guard proven. All 51 earlier briefs are byte-identical.
- **The report** was saved from its final message to `.claude/plans/s150/reports/W2e-briefs-planner-report.md`. The planner says its standing instructions forbid it writing a report file.
- **Ten brief contradictions.** Among them:
  - **No W2e row owns the engine half of "`EXCEPTION` on every cap test".** `FlexBalanceRule.cs` is the Rule Engine's, and the engine knows five states.
  - Two plan rows disagree on where the REGEN runs.
  - TASK-15060 and TASK-15061 need files their rows do not name.
  - R-D53 Ruling 1 leaves a red window between merges.
  - An `EXCEPTION` month has no screen owner.
  - Several plan and code line numbers moved.
- **Ten points need a ruling:**
  1. who builds the engine half;
  2. where the REGEN runs;
  3. TASK-15060's extra files;
  4. an audit table;
  5. a CHECK clause;
  6. how the decider's authority holds until the commit;
  7. the red window;
  8. the cap state in an exception month;
  9. TASK-15061's extra files;
  10. TASK-15062's screen.
- **Eight proposals,** drafted rather than asked.

**The W2e adjudication requested** (`adjudicator`, Fable). The request (`s150-w2eadj-body.md` in the 2026-12-02 scratchpad) asks for:
- rulings on the ten points and the proposals;
- the defects the planner missed;
- plan amendments ("Final + 3");
- the file ownership by merge order;
- owner questions written to be asked one at a time, and a told-not-asked list.

**The W2e adjudication** (`adjudicator`, Fable 5.2, against `cbf09d17`; `.claude/reviews/S150-W2e-adjudication.md`; verdict **RULED-WITH-OWNER-QUESTIONS**).
- **The planner's ten leans:** six stand, two are amended (3 and 9, files) and two are reversed (1 and 8).

**R-D72: the adjudication is adopted** (`.claude/plans/s150/rulings/d72.md`, which pastes it in full because the adjudication file is gitignored). Rulings W2e-1 to W2e-17 bind the briefs they name. **In plain words:**
- **The engine half is its own task** (W2e-1): TASK-15090 (`rule-engine`) and TASK-15090-T. It runs beside the TASK-15060 stack and has the "legal rule logic" lens. TASK-15061 keeps the payroll half only.
- **The payroll record says `EXCEPTION` only where the exception kept hours** (W2e-8). A month within the cap, or with no cap, keeps its true state, and "Ingen flexgrænse" stays.
- **The exception's authority holds until the commit** by the approve route's locks, in a fixed order (W2e-6). Nobody decides on their own balance, and the self check runs first (W2e-11). The record keeps which authority admitted the decider (W2e-12).
- **The engine refuses a month whose pieces disagree** about the exception (W2e-13). The correction route and the unused exception are pinned (W2e-14).
- **The rest:**
  - the REGEN runs on TASK-15060's branch (W2e-2);
  - TASK-15060's and TASK-15061's extra files are granted (W2e-3, W2e-9);
  - there is no separate audit table (W2e-4);
  - a CHECK clause says an exception removes nothing (W2e-5);
  - R-D53 Ruling 1's reversed fact moves to TASK-15060-T (W2e-7);
  - the manager's action lives in the team overview's expanded row, as a reusable component, with an `EXCEPTION` line on the balance card (W2e-10);
  - a bounded window between stacks is told (W2e-15);
  - all eight drafted proposals are accepted (W2e-16).
- **The plan is to be amended to "Final + 3"** (W2e-17): W2e becomes 4 tasks and 3 test passes, with new TASK-15090 rows, the lens table and the shared-file table.
- **Stacks:** A (15060, -T, REGEN, 15062) ∥ B (15090, -T) → C (15061, -T).

**Owner questions:**
- **OQ-W2e-1:** what an exception does just before someone leaves, where hours above the cap are paid as cash. Options: (a) every cap test, the refinement's reading and the briefs' default; (b) the month-end test only, the lean; (c) forfeiture only. Ask before TASK-15090's dispatch.
- **OQ-W2e-2:** an HR screen for the exception now, (a) the lean, for people still employed; or registered with OQ-W2d-1. Not blocking.

**Told, not asked:** eleven items, in the adjudication's list.

**Findings not acted on:**
- a later month can be exported on a stale closing after a grant (a candidate QUAL row at close);
- W3's TASK-15073 row deletes `WeeklyTimelineCore.cs`, the live core, which W3's planner reconciles.

**The `planner` dispatched** to assemble `TASK-15090.md` and `TASK-15090-T.md` from W2e-1's text.

**The owner's answer to OQ-W2e-1 (2026-12-14): (b), the month-end test only.**
- The owner was told first, in plain words: an exception applied to "every cap test" withholds a 1:1 cash payment at the test just before an exit, and the exit then forfeits those hours. In the fixture, opening 50, cap 37, cash, leaving on 9 June, the payout falls from 13 h to 0 and the forfeit rises from 37 to 50.
- Under (b), an exception never changes what happens at an exit.

**The engine briefs returned** (`planner`). It raised two points, both ruled in R-D73:
- **The id TASK-15090 is already held** by the W1 `ux` fallout (DONE `a7f0c2a9`, R-5a-114), which W2e-1 missed because the plan's reserved list was never updated.
- **Fact 1f's state** does not fit its fixture.

Its report is `.claude/plans/s150/reports/W2e-15091-briefs-planner-report.md`. The Orchestrator deleted the two uncommitted TASK-15090 files and re-ran the planner's assembler with the id `15091`: `TASK-15091.md` (562 lines) and `TASK-15091-T.md` (573).

**R-D73, the Orchestrator's W2e rulings after R-D72** (`.claude/plans/s150/rulings/d73.md`):
1. **The engine task is TASK-15091 and TASK-15091-T.** Wherever R-D72 says TASK-15090, read TASK-15091.
2. **Fact 1f expects `NO_CAP_CONFIGURED`.**
3. **OQ-W2e-1 = (b), and its consequences:**
   - TASK-15091's rule 2 is replaced: only the month-end cap test honours the exception, and a test just before an exit runs as without one;
   - W2e-5's CHECK clause is struck, because `EXCEPTION` may carry removed hours from an earlier, pre-exit test;
   - TASK-15060's remarks say so;
   - TASK-15062's `EXCEPTION` line shows independently of the removed-hours line, worded so it stays true;
   - r3.1 REF:205 is amended to "its month's month-end cap test only".
4. **The planner's proposals are accepted.**
5. **The plan's "Final + 3"** is made before TASK-15060's dispatch.

**The owner's answer to OQ-W2e-2 (2026-12-14): (a), build HR's exception screen now.**
- The owner was told first, in plain words: HR is a named decider, but the only screen is the leader's team overview. From six days after someone's last day, HR is the only decider left.
- It becomes **TASK-15095** (`ux`, the reserved id). It reuses TASK-15062's component on HR's employee page, with a month field, for people in HR's scope who are still employed. It follows TASK-15062's merge.
- Its brief is drafted after TASK-15062 returns, so it can cite the component.
- The departed-person half stays with OQ-W2d-1.

**The plan is amended to "Final + 3"** (`.claude/plans/PLAN-s150.md`; the revision log's new row names it).
- 21 replacements were applied by a script that refuses unless each target text occurs exactly once (`plan-final3.js` in this session's scratchpad; the plan before it is saved beside it).
- **The W2e rows:**
  - TASK-15060 gains W2e-3's grants, the self check first, the authority arm, and no CHECK clause;
  - TASK-15060-T gains W2e-7's reversal and R-D73's acceptance fact;
  - TASK-15061 loses the engine clause, gains W2e-9's grants and depends on TASK-15091;
  - TASK-15061-T gains W2e-14's facts;
  - TASK-15062 gains W2e-10;
  - new rows TASK-15091, -T and TASK-15095.
- **The rest:**
  - the wave row runs stack A ∥ stack B → stack C, then TASK-15095;
  - the legal-rule lens gains TASK-15091;
  - the reserved list marks TASK-15090, 15091 and 15095 used;
  - the shared-file table orders W2e's files;
  - the size reads W2e 5 (+3), with 44 live ids and 29 passes.
- **OQ-W2e-1's answer amends r3.1 REF:205** to "applied to its month's month-end cap test only".

**R-D74, TASK-15060's dispatch ruling** (`.claude/plans/s150/rulings/d74.md`), appended to `.claude/plans/s150/TASK-15060.md` with R-D72, R-D73 and the carry C-1.
- **The settled points:** W2e-3 (files), W2e-4 (no audit table), **no CHECK clause** (R-D73), W2e-6 (the approve route's locks), W2e-11, W2e-12, W2e-15.
- **The remarks** follow R-D73.
- **`init.sql`** is reseeded and proven on a local cluster (port 55655).
- **The lock census** becomes 23 / 3.
- **Step 5a:** Fable, Codex (auth; schema) and the `security` consult.
- **The worktree** `.claude/worktrees/w2e-15060` (branch `s150-15060`) was created at `bac5e7bb`.

**TASK-15060's dispatch is HELD: C: has 1.1 GB free** (2026-12-14). It was 3.6 GB on 2026-12-13 after TASK-15053's merge.
- **The 2.5 GB was not ours:** the temp folder is unchanged (4.0 GB, of which the Claude folders are 2.7 GB), and the repository's worktrees total 61 MB. Something else on the machine grew overnight.
- **A .NET worktree build needs about 1.5 GB,** and S148 filled C: to 0 bytes. No agent is dispatched until there is room.
- **Asked of the owner:**
  - whether the two closed-sprint temp folders may be deleted (`…\Temp\claude\8450206f0fca5a30\389c418e-…`, S149-era, 1.2 GB, last written 2026-11-25; `…\0175149f-…`, S148-era, 352 MB, last written 2026-11-18). Neither sprint log references them;
  - whether the owner can see what else grew.
- **The main checkout's build output** (643 MB) can be cleaned and rebuilt at the next GATE.

**Disk freed (2026-12-14, the owner's permission).**
- **Before deleting,** the two closed-sprint temp folders were checked for junctions. One was found: `389c418e-…\scratchpad\redbase\frontend\node_modules`, **pointing at the main checkout's `frontend/node_modules`**. A recursive delete would have emptied the project's frontend packages. It was unlinked alone, and the main packages were confirmed intact.
- **Then deleted:** `389c418e-…` (1.2 GB) and `0175149f-…` (352 MB), plus the main checkout's `bin/obj` (643 MB, rebuilt at the next GATE).
- **C: now has 3.0 GB free:** room for one .NET worktree build at a time.

**TASK-15060 dispatched** (`backend-infrastructure`) in `.claude/worktrees/w2e-15060` at `bac5e7bb`, with R-D72, R-D73 and R-D74. Its disk stop line is 1 GB for this dispatch.
- **Stack B (TASK-15091) waits for room.** After TASK-15060-T's builds, the stack's `bin/obj` are cleared (Step 5a reads sources only) before TASK-15091 is dispatched.

**TASK-15060 returned** (`backend-infrastructure`, Opus 5.5). Tip `1ca3cb07` on `s150-15060`: five commits, 13 files (+890 / −27). The report is `.claude/plans/s150/reports/TASK-15060-report.md`.
- **What it built, in plain words:**
  - the `flex_cap_exceptions` table: one person, one month, ACTIVE or REVOKED, `decided_via` and `revoked_via`, at most one active per month;
  - `EXCEPTION` in the payroll record's cap-state list, in both places, with no "removes nothing" clause;
  - three `LeaderOrAbove` routes under `/api/flex-cap-exceptions/{employeeId}`: read, grant, revoke;
  - the self check first (one fixed reason, every role);
  - the two-arm authority, held to the commit by the pay-inputs, tree and unit locks, with the predicate checked again under them;
  - `FlexCapExceptionChanged` with its audit mapper;
  - `FLEX_CAP_EXCEPTION_CHANGE` worklist rows from the month on, open-ended;
  - `EXCEPTION` admitted in the served outcome.
- **Gate:** build 0 / 145; Unit 2531 / 2533 and Regression non-Docker 219 / 220. The three reds are by design and are TASK-15060-T's: G1 ×2 and the lock census at 23 / 3.
  - `init.sql` and the demo seed apply on a local PostgreSQL 16 cluster, and the new CHECKs refuse what they should.
- **Routes probed live:** the built Backend ran against that cluster, and five seeded users exercised every answer. Self is 403 for a leader and for a GlobalAdmin; the manager's grant records `MANAGER_PATH`, HR's `HR_SCOPE`; the revoke answers 428, 412, 404, 200 and 409; the worklist rows and the audit rows are written; the summary serves `EXCEPTION`.
- **No lock inversion, and not in R-5a-94's class:** the writer takes only foreign-key locks on `users`.
- **Eight departures, for Step 5a.** Among them:
  - the in-lock predicate runs on the write's own transaction;
  - each route takes the pay-inputs lock itself (two census sites);
  - when both arms admit, the arm recorded is `MANAGER_PATH`.
- **Brief contradiction 1:** the tree-lock helper carries an allowlist ("exactly three callers", R9c). W2e-6's explicit naming is taken as the ruling that extends it. The remark is a merge item.
- **Merge items it reports:**
  - `tools/openapi-bodyless-declared.txt` (the revoke has no body);
  - `docs/generated/db-schema.md`;
  - the audit-projection catalog row (given in the report);
  - three stale remarks (`ReportingLineRepository.cs:776-781`, `TreeRootDriftRetry.cs:10`, `ApprovalSelfGuard.cs:18`);
  - a Danish worklist label for TASK-15062.

**R-D75, TASK-15060-T's dispatch ruling** (`.claude/plans/s150/rulings/d75.md`), appended to its brief with R-D72 and R-D73.
- **The facts:**
  - the self check with one reason for every role;
  - both authority arms pinned;
  - the lock census at 23 / 3, with the lock order from `pg_locks`;
  - fact 11 replaced: the `EXCEPTION` reversal, CHECK acceptance with removed hours above 0, and the harness copy;
  - the three reds re-pinned;
  - TASK-15060's six behavioural departures pinned as built;
  - the race facts with their kinds stated honestly.
- **Local cluster:** port 55656, one probe at a time, STOP below 1 GB.

**TASK-15060-T dispatched** (`test-qa`, Sonnet) on `1ca3cb07`.

**TASK-15060-T returned** (`test-qa`, Sonnet 5.5). Tip `9060cb21` on `s150-15060`, tests only. The report is `.claude/plans/s150/reports/TASK-15060-T-report.md`.
- **The facts:** 45 new Docker facts, every one F (no route or table at `bac5e7bb`), plus 3 Unit mapper facts.
  - own balance: 403 for every role, nothing written, refused without waiting for the lock;
  - the stand-in;
  - the role floor;
  - who may decide, with both arms and `MANAGER_PATH` when both admit;
  - the record and the revoke's refusal order;
  - the departed person at day 5 and day 6;
  - five worklist facts;
  - the event and the audit row;
  - the lock order from `pg_locks`, with the census at 23 / 3;
  - six race facts, each an interleaving forced over HTTP: authority lost while waiting, an organisation move, two grants, two revokes.
- **The re-pins:**
  - the G1 re-capture (2 lines);
  - the census row;
  - `ExceptionCapState_IsRefused_…` reversed to `…_IsAccepted`, plus `…_WithRemovedHoursAboveZero_IsAccepted`;
  - the harness copy at six states.
- **Mutations:** `15060-T/L-1` … `L-19`, each red as reported.
- **Gate:** build 0 / 145; Unit **2536** (+3); DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK shows only G1's 2 lines.
  - Locally the two spec-runtime facts are red by design until the REGEN, proven green in a probe with the regenerated spec.

**REGEN on TASK-15060's branch** (W2e-2), commit `bdd79c33` (Orchestrator):
- `docs/api/openapi.json` gains the three operations and `EXCEPTION` (+217 lines; 121 paths, 231 schemas);
- the revoke is declared body-less in `tools/openapi-bodyless-declared.txt`;
- `docs/generated/db-schema.md` is regenerated for `flex_cap_exceptions`.
- `check_openapi_sync`, `check_openapi_convention`, `check_endpoint_contracts` and `check_docs` pass in the worktree.
- The worktree's `bin/obj` was then cleared; Step 5a reads sources only. **C: has 5.4 GB free.**

**TASK-15091 dispatched** (`rule-engine`, stack B) in `.claude/worktrees/w2e-15091` (branch `s150-15091`, at `b251e5fa`), with R-D72, R-D73 and R-D76. Its rule 2 is the month-end-only rule.

**Stack A's Step 5a, cycle 1, dispatched** on `bac5e7bb..bdd79c33`, three lenses in parallel:
- Fable `reviewer` (the whole invariant review);
- Codex, on authorisation and schema, in `.claude/worktrees/codex-15060` at `bdd79c33`;
- the `security` agent's consult on the authority shape (four-eyes, the role floor, authority held to the commit, the recorded arm, disclosure).
- The shared brief is `review-15060-common.md`, in this session's scratchpad.

**R-D77, TASK-15062's dispatch ruling** (`.claude/plans/s150/rulings/d77.md`), appended to its brief with R-D72 and R-D73.
- **The base:** the REGEN `bdd79c33`. The worktree `.claude/worktrees/w2e-15062` (branch `s150-15062`) has a `node_modules` junction. `gen:api` comes first.
- **The action:** one reusable component in `TeamRowDetail`, offered on no leader's own row. The server's answers render in Danish.
- **The `EXCEPTION` line** shows independently of the removed-hours line (R-D73).
- **Also:** the worklist's Danish label; Fable alone at Step 5a.

**TASK-15062 dispatched** (`ux`).

**Stack A's Step 5a, cycle 1: all three lenses APPROVED-WITH-WARNINGS, no BLOCKER, no production defect.**
- **Fable `reviewer`** (`.claude/reviews/S150-TASK-15060-5a-fable-c1.raw.md`, `reviewed-by-model: claude-fable-5-2`): 3 WARNINGs, each a fact that stays green when its rule is removed:
  - the `LeaderOrAbove` policy;
  - the read route's self check;
  - the audit row's organisation.
  - 7 NOTEs; all eight departures ruled sound.
- **Codex**, authorisation and schema (`.claude/reviews/S150-TASK-15060-5a-codex-c1.raw.md`): 2 WARNINGs, the role-floor fact and the refusal-body shape.
- **The `security` consult** (`.claude/reviews/S150-TASK-15060-5a-security-c1.md`): notes only. Four-eyes, the role floor and the authority held to the commit all hold. Its notes:
  - an existence answer in the shared validator (pre-existing);
  - the JWT-held HR scope until token expiry (SEC-003);
  - a missing case-differing-id negative test;
  - an actor with no id writing "unknown".

**R-5a-158** (`.claude/plans/s150/rulings/r5a158.md`):
- **TASK-15060 fix c1 (production):**
  - an actor with no id is refused first, and the "unknown" fallbacks are removed;
  - the three CHECKs are declared at table level, so the schema document shows them;
  - the recorded-authority remark is worded exactly.
- **TASK-15060-T fix c1 (tests):**
  - the role floor as the only refusal;
  - the read's self check;
  - the audit organisation;
  - the refusal-body shape;
  - a switched-off person (the R9c lock);
  - a case-differing token id (STOP if not refused);
  - a no-id caller;
  - the three operations through the spec-runtime matcher;
  - stale remarks.
  - The new facts are F by construction. Mutations run in the stack's own worktree, with the shim excluded.
- **Merge items:**
  - `SECURITY.md`, RES-003, the audit-projection catalog and the db-schema regeneration;
  - three remarks;
  - two dated notes in the security register (SEC-072/073, SEC-003).
- **Recorded:** five accepted residuals.

**TASK-15060 fix c1 dispatched** (`backend-infrastructure`) on `bdd79c33`.

**TASK-15091 returned** (`rule-engine`, Opus). Tip `26bca01b` on `s150-15091`: two commits, 5 files (+96 / −22). The report is `.claude/plans/s150/reports/TASK-15091-report.md`.
- **What it built:**
  - `TimelinePieceRequest.FlexCapException`, carried onto each in-period `FlexDay`;
  - **only the month-end cap test honours it** (OQ-W2e-1 = (b)): it removes nothing, `EXCEPTION` where hours would have been removed, today's state where they would not. A test before an exit is unchanged;
  - a period whose pieces disagree by meaning is refused with one fixed sentence;
  - the marker stays `monthly-norm-v1`.
- **The hand-worked figures** for the four cases (with and without removal, before an exit, exit and rejoin) were checked against the built engine by a probe: 25 cases.
- **Gate:** build 0 / 145; Unit 2533, DemoSeed 203, Regression non-Docker 220; GOLDEN-CHECK silent; no red.
- **Brief contradiction 2 is accepted:** the refusal precedes the core's structural checks.

**R-D78, TASK-15091-T's dispatch ruling** (`.claude/plans/s150/rulings/d78.md`). **TASK-15091-T dispatched** (`test-qa`): engine unit facts only.

**Owner direction (2026-12-14): "Install gemini with curl."**
- The official installer's steps were repeated with Git's `curl`: the manifest (version 1.5.30), the binary from `storage.googleapis.com`, **SHA-512 matching the manifest**, and installation to `%LOCALAPPDATA%\agy\bin`. The security software did not remove the binary, and the user PATH gained the folder.
- **A premise to correct before the probes:** `--mode default` does not exist in 1.5.30. The modes are `accept-edits`, `auto` and `plan`.
- **Next for the lens (out of sprint):** the owner's sign-in (`agy login`), then the probes, then the refinement's cycle 2. Recorded in `.claude/refinements/REFINEMENT-gemini-review-lens.md`.

**Owner request, out of sprint (2026-12-14): a business-analyst review lens.**
- **The owner asked whether lacking a BA or SME agent is a gap.** The answer was "partly". The function is spread across the owner, the research dossiers, the planner, the adjudicator and the reviewers. **No lens walks the user journeys early.** S150's examples, all caught late:
  - OQ-W2e-1;
  - the hidden "within cap" removal;
  - the HR warning's sentence;
  - HR with no screen;
  - "noteres til HR".
- **The refinement** is `.claude/refinements/REFINEMENT-ba-review-lens.md` (gitignored; revision 1).
  - A read-only `business-analyst` agent on the review floor walks journeys, applies a standing edge-case catalogue, keeps a domain-claims ledger (SOURCED, PROVISIONAL, or a question) and flags Danish wording.
  - It **never answers agreement law**; unsourced claims become questions for the owner or the future human expert.
  - It runs at refinement, plan review and a wave's brief adjudication, and never gates the close.
  - A three-sprint trial from S151 beside Gemini, with keep-or-drop counted twice for uniqueness.
  - Calibration on two S150 artifacts.
  - No tracked change before S150's close.
- **Step 4 review:** cycle 1 is running on both lenses.

**TASK-15060 fix c1 returned** (`backend-infrastructure`, Opus; `df87a125`, `ed651edd`). R-5a-158 items 1-3. The report is `.claude/plans/s150/reports/TASK-15060-fix-c1-report.md`.
- **Item 1:** a token with no actor id is refused first on read, grant and revoke: 403 `{"error":"Access denied","reason":"No actor identity"}`. This follows the approval team-overview's precedent (`ApprovalEndpoints.cs:1143-1144`). The `?? "unknown"` fallbacks are gone.
- **Item 2:** the three vocabularies are now named table-level CHECKs. Old and new `init.sql` stored identical checks and accepted and refused the same 20 probe rows on a local PostgreSQL 16 cluster.
- **Item 3:** the recorded authority is worded exactly.
- **Gate:** build 0 / 145; Unit 2536, DemoSeed 203, Regression non-Docker 220; GOLDEN-CHECK only G1's two lines.
- **Found, not fixed:** two further remarks with the loose "admitted" wording (`FlexCapExceptionResponses.cs:13-15`, `FlexCapExceptionRepository.cs:19`, `:21`). These become merge items.

**REGEN on TASK-15060's branch** (`e1bf60ee`): `docs/generated/db-schema.md` only. `openapi.json` is unchanged and in sync, and the docs gates pass.

**R-D79, TASK-15060-T fix c1's dispatch** (`.claude/plans/s150/rulings/d79.md`): R-5a-158 items 4-12, on `e1bf60ee`. Item 10 pins the new 403. **Dispatched** (`test-qa`).

**TASK-15091-T returned** (`test-qa`; `99903782`, `cc124cc4`). 31 engine unit facts in `FlexCapExceptionRuleTests`, all passing at the tip.
- **12 mutations,** each red. They include option (a)'s behaviour, `EXCEPTION` without removal, raw-value comparison, and the exit skipped.
- **Unit 2564** (2533 + 31); DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK silent; `tests/**` only.
- **Brief contradiction 2:** the exit fields are `decimal?` (null without an exit), so they are compared as `?? 0`.

**TASK-15062 returned** (`ux`, Sonnet; `14712bde`, `53dfa06a`, `1083d6c7`).
- **What it built:** the manager's grant and revoke action in the team overview's expanded row (hook, component, confirm dialog in Danish, re-read after every write, `If-Match` on revoke); the `EXCEPTION` line on the balance card and team overview, independent of the removed-hours line; the worklist label.
- **Tests:** vitest 1645 (1630 + 15), and five mutations, each red.
- **Declared deviations:** a 3-line edit to `api-typed-overloads.test.ts`; a CSS module; an explicit focus-return effect.
- **Found, not fixed:** `frontend/package.json`'s `lint` script is a fixed file list, so the new hook and component are unlinted.

**Step 5a, cycle 1, dispatched:**
- **the TASK-15091 stack:** Fable, plus Codex on legal rule logic;
- **TASK-15062:** Fable only, per the lens table.

**Codex on the TASK-15091 stack: APPROVED** (`.claude/reviews/S150-TASK-15091-5a-codex-c1.raw.md`). No BLOCKER or WARNING. The exception is confined to the final stretch without an exit, the exit-and-rejoin identity holds, and the refusal compares by meaning. Two NOTEs:
- `AssertToday` does not prove complete response equality (null against 0);
- three test remarks are inexact.

**The business-analyst lens refinement (out of sprint).**
- **Cycle 1:** Codex and Fable, both APPROVED-WITH-WARNINGS, no BLOCKER (6 and 10 WARNINGs). Adjudicated by the `adjudicator` (Fable) into R1-R14 and three owner questions (`.claude/reviews/REFINEMENT-ba-lens-rulings-c1.md`). Revision 2 applied the rulings.
- **The owner's answers (2026-12-14):**
  - **Q1 = (a), "Reviewer mode":** for the trial, the lens is a second `reviewer` run with a business-analyst brief. No new agent and no hook change.
  - **Q2 = (a), "Vs old lenses":** a finding is unique if Codex and the standard reviewer did not raise it. The thresholds stand as proposed.
  - **Q3 = (b), "Stop and ask me":** when Fable is at its limit, the Orchestrator asks the owner about the lens's run.
- **Cycle 2:** Codex 1 WARNING; Fable 3 WARNINGs and 5 NOTEs. The findings: the keep-or-drop rule's KEEP and MIXED overlapped, and "run" was undefined; a sentence credited Gemini with a KEEP its own thresholds do not give; git history could leak answers into calibration.
- **Revision 3** folds in the answers and fixes these. **Cycle 3 is running** on both lenses.

**Step 5a, cycle 1, on the TASK-15091 stack: R-5a-159** (`.claude/plans/s150/rulings/r5a159.md`).
- **The lenses:** Fable APPROVED-WITH-WARNINGS (1 WARNING, 6 NOTEs); Codex APPROVED.
- **No production defect.** Fable worked ten cases by hand, two of its own, and every figure and the balance identity held.
- **The rulings:**
  - **TASK-15091-T fix c1:** two facts that would notice a break (a piece wholly after the period is not compared; the minus-cap breach is 0, not null, in an `EXCEPTION` month); the "null or false = today" facts compared field by field against the member-absent run, null kept distinct from 0; the inexact remarks corrected.
  - **Merge items:** `Program.cs:115-117`'s remark; ADR-043 D6's as-built note on OQ-W2e-1 = (b).
  - **Carried to TASK-15061** (`w2e-carry-to-15061.md`): the member is set on every piece of the month, never filtered by the cutoff; and one Docker fact for the JSON-absent form.
- **TASK-15091-T fix c1 dispatched.**

**Step 5a, cycle 1, on TASK-15062: Fable BLOCKED; R-5a-160** (`.claude/plans/s150/rulings/r5a160.md`).
- **The BLOCKER is a claim the code does not support.** The report and one test said the action shows in a withheld month. But a withheld row (an unsubmitted month) cannot be opened, so the action never mounts, and the test used a row shape the server never sends.
- **Orchestrator ruling (item 1, told to the owner, revisitable): the limit is accepted.** The manager acts on a month the employee has submitted.
  - **Why:** before submission the balance is withheld (OQ-5), so the decision would be blind. After submission the manager can still act before payroll, and after payroll HR's follow-up list takes the month.
  - **The alternative weighed:** a row-level action, as S127 R7 did for a rejection reason, would put a panel and a server read on nearly every row mid-month. It was not taken.
  - **HR's screen (TASK-15095) reaches any month:** carry `w2e-carry-to-15095.md`.
- **The WARNING:** the grant dialog's "gælder undtagelsen ikke" at an exit is false for someone who rejoins before month end. It is corrected to say the settlement at the exit is unchanged.
- **Also adopted:**
  - two 409 texts keyed on the action, with "organisation" for "enhed";
  - no first frame of "Ingen undtagelse";
  - "sendt til løn";
  - the 1:1 sentence;
  - six more pins.
- **Merge items:** the two new files join `frontend/package.json`'s lint list, and the fixed-list lint becomes a QUAL candidate; the earlier-removal-paid-1:1 display becomes a QUAL candidate.
- **TASK-15062 fix c1 dispatched** (`ux`).

**The business-analyst lens refinement (out of sprint), cycle 3:** Codex clean (APPROVED); Fable APPROVED-WITH-WARNINGS (2 WARNINGs, 3 NOTEs).
- The fixes: rule 2 needs a *unique* wrong-figure finding; the "÷ 5" test case is split into norm and overtime threshold; any git command voids a calibration run; the late-run rule for an uncommitted refinement is added.
- **Revision 3.1** applies them. Fable's cycle 4 is verifying.

**The business-analyst lens refinement (out of sprint): READY.**
- **The reviews:** Codex APPROVED at cycle 3 (clean); Fable APPROVED at cycle 4 (no BLOCKER or WARNING; 3 one-sentence NOTEs, applied as revision 3.2).
- **The decision, with the owner's answers Q1 = (a), Q2 = (a) and Q3 = (b):**
  - **The form:** for a three-sprint trial (S151-S153), a second `reviewer` run with a business-analyst brief: user journeys, a standing edge-case list, a claims ledger (VERIFIED, DECIDED, PROVISIONAL, SUPERSEDED or a question), and Danish wording flags.
  - **Where it runs:** refinement Step 4, plan review Step 0b, and, blind, beside a wave's brief adjudication.
  - **Its limits:** it never answers agreement law, and it never gates the close.
  - **The decision rule at S153's close,** applied in order: under 4 runs MIXED; 1 unique wrong-figure finding or 3 unique findings KEEP; exactly 2 MIXED; otherwise DROP. Unique means Codex and the standard reviewer did not raise it.
  - **Calibration:** on three S150 pre-ruling snapshots (in-sample; 4 of the 5 examples reachable), plus an S148 held-out run if one qualifies, before live use.
- **Tracked edits** (`docs/AGENTS.md`, `docs/WORKFLOW.md`, `SKILL.md`, `adjudicator.md:11`, `ROADMAP.md`, the routing register, `CLAUDE.md`, and Gemini's counting set) follow S150's close commit, with their own dual-lens review.
- **The record:** `.claude/refinements/REFINEMENT-ba-review-lens.md`, with revisions r1, r2, r3 and r3.1 beside it; the reviews and rulings in `.claude/reviews/REFINEMENT-ba-lens-*`.

**Low memory cut two fix passes short** (2026-12-14, about 14:35Z; the machine has 8 GB). Claude Code stopped agents' background watchers and one gate script. Nothing committed was lost, and nothing was restarted automatically (the memory rule). The Orchestrator then ran the remaining gates one at a time.
- **TASK-15060-T fix c1** (`7603da05`, `75867cfa`, `3d2627c2`): R-5a-158 items 4-12. The report is `.claude/plans/s150/reports/TASK-15060-T-fix-c1-report.md`.
  - **What it pinned:** the role floor, the read's self check, the audit organisation, the body shape, a switched-off person, a look-alike id (9 rows, all refused: no four-eyes hole), the missing id (403, exact body), and the three operations through the spec-runtime matcher.
  - **Mutations L-20 to L-25,** each red.
  - **On the local cluster,** 58 of 58 `FlexCapException` facts are green; they are CI-pending.
  - **L-6** was never a mutation: it was a second label of L-5.
- **The Orchestrator's gate on stack A at `3d2627c2`:** build 0 / 145; Unit 2536, DemoSeed 203, Regression non-Docker 220; `check_docs` and `check_endpoint_contracts` pass. **Stack A's Step 5a cycle 2** (Fable, Codex) is dispatched.
- **TASK-15062 fix c1, first pass** (`eb89bac0`): R-5a-160 items 1-7 committed. Its gate and mutations were cut short; the agent resumed on its own and is running the mutations.
  - **Found, not fixed:** Escape inside the confirm dialog collapses the open team-overview row mid-write. **R-5a-160 addendum, items 13-14:** fixed in the same task's second pass, with pins and a mutation.
- **TASK-15091-T fix c1** (`fbe6d459`): R-5a-159 items 1-4, with mutations M1-M5 each red. Unit 2567, DemoSeed 203, Regression non-Docker 220; GOLDEN-CHECK silent.
  - **Step 5a cycle 2:** Fable APPROVED-WITH-WARNINGS (the "null" row compares a run with itself); Codex APPROVED-WITH-WARNINGS (`HasExit` infers an exit from the figures, so a zero-balance exit would be misjudged). Ruled in **R-5a-161:** an explicit exit flag, a zero-balance exit fixture, the null row relabelled, L-7 rerun. **TASK-15091-T fix c2 dispatched.**

**W2e: stack A and stack B merged.**
- **Stack A, the TASK-15060 stack.**
  - **Step 5a cycle 2** (R-5a-162): Fable APPROVED (5 NOTEs), Codex APPROVED (clean). Both lenses confirmed the look-alike id cannot resolve to the actor's own record: the guard, the scope check and `users.user_id` all compare byte for byte.
  - **5α PASS** (`.claude/plans/s150/reports/S150-TASK-15060-stack-5alpha.md`).
  - **Merged `d290595e`.** Merge items `070b32ad`:
    - `SECURITY.md` four-eyes rule 4;
    - RES-003's note;
    - the audit-projection catalog row;
    - the security register's dated notes on SEC-073 and SEC-003;
    - six comment-only remarks.
  - **GATE:** build 0 / 145; Unit 2536, DemoSeed 203, Regression non-Docker 220; `check_docs`, `check_openapi_sync`, `check_openapi_convention`, `check_endpoint_contracts` and the schema check pass.
- **Stack B, the TASK-15091 stack.**
  - **Step 5a cycle 3** (R-5a-163): Fable and Codex APPROVED.
  - **5α PASS** (`.claude/plans/s150/reports/S150-TASK-15091-stack-5alpha.md`).
  - **Merged `d046e348`.** Merge items `50b7eb4d`: the Rule Engine `Program.cs` remark, and ADR-043 D6's S150 note on OQ-W2e-1 = (b) as built.
  - **GATE:** build 0 / 145; **Unit 2571** (2536 + 35), DemoSeed 203, Regression non-Docker 220; `check_docs` passes.
- **TASK-15062** (the manager's screen) is in fix c2 (R-5a-164): the stray `frontend/bak.tsx` is removed, and the Escape guard honours `defaultPrevented`.
- **Next:** TASK-15062's cycle 3 and merge; then stack C (TASK-15061, -T) on the merged master; TASK-15095 needs its brief.

**TASK-15062 merged.**
- **Step 5a:** cycle 2 (R-5a-164) caught a stray `frontend/bak.tsx` and an Escape gap in a real browser. Fix c2 (`f6544985`, `390e6ef4`) closed both, and cycle 3 (R-5a-165) was Fable APPROVED.
- **5α PASS** (`.claude/plans/s150/reports/S150-TASK-15062-5alpha.md`). Its three FLAGs are the declared deviations, ratified.
- **Merged `3845e354`.** Merge items `694ffba9`:
  - `useFlexCapException.ts` joins the typed-call lint guard (`eslint.config.mjs` and the `lint` list);
  - **QUAL-293 registered:** the guard's fixed file list misses new files.
- **Not registered, below the Medium floor** (R-5a-160 item 9): in a month whose last state is `EXCEPTION` or `WITHIN_CAP`, an earlier removal paid 1:1 reads as plain "Fjernet ved flexgrænsen". The served shape does not say how an earlier removal was settled. This is existing behaviour, recorded here.
- **GATE (frontend, master `694ffba9`):** `tsc`, `typecheck:e2e` and `build` pass; lint passes; vitest **1656** (124 files). `gen:api` produces no drift: the only change was line endings, discarded. The backend is unchanged since the last GATE (Unit 2571, DemoSeed 203, Regression non-Docker 220).
- **Wave-end hygiene:** worktrees `w2e-15060`, `w2e-15091`, `codex-15060` and `w2e-15062` removed, with `w2e-15062`'s `node_modules` junction unlinked first; their branches deleted.
- **W2e status:** A, B and TASK-15062 merged. **Stack C** (TASK-15061, `payroll-integration`) is in progress on `w2e-15061`. **TASK-15095** (HR's screen) is being briefed by the planner.

**TASK-15095, HR's exception screen (OQ-W2e-2 = (a)): merged.**
- **The brief:** drafted by the planner (`.claude/plans/s150/TASK-15095.md`). Its five points were ruled in **R-D81**, all leans upheld:
  - the files;
  - the shared `Drawer.tsx` Escape fix granted;
  - the dialog's 1:1 sentence kept;
  - TASK-15062's lens row (PLAN-s150 "Final + 4");
  - no client-side employment check.
- **Built** (`ux`, Sonnet):
  - a "Flexgrænse" section in HR's person drawer, hosting TASK-15062's component with a month stepper that reaches any month, past or future, submitted or not;
  - it never dirties the drawer's form and resets on a change of person.
- **Step 5a, three cycles** (Fable, the only lens; R-5a-166 to R-5a-169).
  - **Cycle 1:** fact 9 could not fail; fixed.
  - **The toast race,** found by the fix's own fact and proved real (it is pre-existing for `PersonPickerDialog` too). A toast mounting while a nested dialog is open let one Escape close the whole drawer. Fixed in the shared `Drawer.tsx`: an Escape from inside a nested dialog never closes the drawer (R-5a-167).
  - **Cycle 2:** that rule left Escape dead inside the "Fjern medarbejder" panel, which is marked as a dialog. Fixed: the panel handles its own Escape (R-5a-168).
  - **Cycle 3:** APPROVED.
- **Recorded below the Medium floor** (R-5a-169, keyboard usability, pre-existing):
  - after Escape or "Annullér" cancels the removal panel, focus falls to the page, so the next Escape needs a Tab first;
  - with a toast showing, Escape also cancels the panel and discards picked replacements, as "Annullér" does.
- **5α PASS.** Merged `3e902309`; merge item `6aa8dfcb`, the reused component's host comment.
- **GATE (frontend, master `6aa8dfcb`):** lint, `tsc`, `typecheck:e2e` and build pass; vitest **1679** (125 files). Worktree `w2e-15095` removed, its junction unlinked first.

**Stack C, TASK-15061-T returned** (`a816649d`, `41d945c8`, `f9386540`, `17232f99`).
- **Tests:** 5 unit freeze facts and 7 Docker facts:
  - the recheck on export and correction for a revoke and a grant;
  - the no-key wire;
  - the end-to-end June `EXCEPTION` and July `FORFEITED`;
  - 4b `WITHIN_CAP`;
  - 4c, the correction after a grant.
  - All are green on a local PostgreSQL 16 cluster; they are CI-pending.
- **The fixtures:** the 101 reds TASK-15061 caused are green again, with a declared fake reader. No expected value changed.
- **G1/G4:** re-captured with only the new member's keys added. The 164 and 314 value shifts (G4: 157 per literal; corrected from 320, R-5a-171) are each explained by the golden factory's counter (R-D82).
- **Gate:** Unit 2576, DemoSeed 203, Regression non-Docker 220; mutations L-1 to L-5 red.
- **Step 5a cycle 1:** Codex APPROVED (payroll export and corrections; 3 unproven NOTEs). Fable is reviewing.

**TASK-15061 stack (stack C): Step 5a closed and merged. W2e is complete.**
- **Step 5a:** cycle 2 (R-5a-171) was Fable APPROVED (3 unproven NOTEs) and Codex APPROVED (clean).
  - TASK-15061-T fix c1 (`0064a0cf`, R-5a-170): the three end-to-end facts' red is observed under L-6 ("pay ignores the exception"); the ten full-schema Docker classes are on the production reader; a wire-body fact is added; Unit 2577.
  - `FlexLedgerReplayTests` keeps the fake reader. It only replays, and a replay never asks the reader. The record's rule: replay-only and harness-DDL fixtures keep the fake.
- **5α PASS** (`.claude/plans/s150/reports/S150-TASK-15061-stack-5alpha.md`; its FLAG, `PlanInputs.cs` in SharedKernel, is granted by the ledger row).
- **Merged `aae8c476`.** Merge items `12081f11`:
  - ADR-016 D10's S150 note (the third read-only Backend table; the piece's frozen exception; the recheck covers it);
  - AC-2.20's Verified-by names the two new classes;
  - the sprint log's G4 count corrected to 314.
- **GATE (master `12081f11`):** build 0 / 145; **Unit 2577**, DemoSeed 203, Regression non-Docker 220; `check_docs`, `check_openapi_sync`, `check_openapi_convention`, `check_endpoint_contracts` and the schema check pass. The frontend is unchanged since `6aa8dfcb` (vitest 1679).
- **Hygiene:** the last W2e worktree is removed; only the main checkout remains.
- **W2e merged whole** (W2e-15's window is closed): stack A `d290595e`, stack B `d046e348`, TASK-15062 `3845e354`, TASK-15095 `3e902309`, stack C `aae8c476`.

**CI-W2 pushed:** `ci/s150-w2` at `a41736df`, a draft PR **#87**. The body's first line is "EVIDENCE ONLY — S150 checkpoint CI-W2; never merge". Run `49367114326`, read by hand.
- **The read-off** follows `PLAN-s150.md`'s CI-W2 row and `.claude/plans/s150/rulings/ci-w2-m2-carry.md`, which now includes the TASK-15054 stack's and W2e's reads (`a41736df`):
  - every W2 Docker fact executed and green;
  - PIN-1 red by design, its actual text read against TASK-15080's figures (O-13);
  - W2e moves no demo month;
  - Smoke, e2e and vitest green.
- **CI-M2 follows on a throwaway branch at CI-W2's green sha** (M-16, M-19, M-25 … M-30, M-34, M-39, M-42, plus M-38's extra reading).

### CI-W2 — the read-off (run `49367114326` on `a41736df`, completed 20:56:37Z): NOT green as planned, two unplanned reds

**In plain words:** this is the first CI run of the new monthly pay model on a real database. The model itself came out exactly right: the demo payslips match, line for line, the figures TASK-15080 worked out by hand without seeing any system output. Every test the waves handed to this run passed. But two old tests failed for a reason nobody predicted: they book vacation on 14 May 2026, which is Ascension Day (Kristi Himmelfartsdag). Since TASK-15050, the system correctly refuses vacation on a public holiday, because a holiday is not a working day and spends no vacation day. The product is right and the tests are out of date, so the tests' date picker gets fixed (R-D83) and CI-W2 is run again.

The background watcher was stopped by the system for low memory and was not restarted; the run was read by hand from the job logs and trx files, not from the job colours.

| Job | Result |
|---|---|
| build-and-test | **failure:** PIN-1's two facts (by design) and two `DatedQuotaAnchorTests` facts (**not planned**) |
| E2E | 7 passed |
| Smoke | 10 / 10 |
| frontend-build | vitest 125 files, **1679 / 1679** |
| Documentation consistency | success; the design-sync drift gate warned (not a failure): `Drawer.tsx` (TASK-15095) beside four files that drifted in S148 (`.design-sync/config.json`, `Checkbox.tsx`, `Radio.tsx`, `Select.tsx`). PAT-011: re-run the design sync when next designing |
| Secret scan, lizard | success |

| Suite | Result |
|---|---|
| Unit | **2577 / 2577** (master's GATE figure) |
| DemoSeed | **203 / 203** |
| Regression | **3497 / 3501**: the four failures below; nothing not-executed; 1 h 54 m |

**Every name in `.claude/plans/s150/rulings/ci-w2-m2-carry.md` executed and passed** (read from the trx by class and by fact):
- **TASK-15043 stack:** every class its two test reports name, all Passed: 61 Regression classes and 3 Unit ones (`FlexMembershipStretchesTests`, `MembershipBoundaryFreezeTests` 14, `PayrollFlexInputsRequestTests` 14). They include `FlexLedgerHostTests` 30, `LeaverHrOnlyFloorTests` 14, `LeaverPastGraceByDateTests` 14, `PayrollExportRecordTests` 14, `SickCodeVocabularyPayrollTests` 15, `PayrollHostWeeklyTests` 13, `PayrollHostRecalcBlockedTests` 11; the R-D53 window (`FlexCapCrossingTests` 2, the R-D48 host facts) green now that TASK-15043 is in.
- **TASK-15044 stack:** `StaleMonthWalkTests` 14 / 14; the 12 repaired facts (`TwoSpells_FlexDeltaCarriesThroughNotEmployedMiddleSegment`, `Replay_ProjectionRowAbsent_…`, `ReplayFrozenInputsTests` 15 / 15); `FlexLedgerRaceTests.TwoFirstExports_EarlierMonthFirst_…`; R-D48's `Leaver_LastDayWed30Sep_…`.
- **TASK-15050 stack:** `SkemaDayAsPayCountsItTests` 19 / 19; `TeamOverviewAggregateTests` 34 / 34 (theory rows; R-D65's two facts Passed); `S120SkemaSpecRuntimeTests` 4; `ScreenMonthNormTests` 3; `SkemaMonthRecordGapTests` 2; `YearOverviewTests` 31. **The watch item** `LeaverAccrualEndCapTests.Summary_LeaverVacationEarned_StopsAtLeaveMonth`: 5 / 5 rows Passed, no flake.
- **TASK-15051 stack:** `SendCheckClosureDayTests` 11; `December24_WholeDayClosureDay_Covers_Sent`; `CustomaryDayFromTimeValidationTests` 13; `CreateWithdrawReinstate_EachAudited`; `CustomaryDayRederivationTests` 5; `ReplayAfterLiveEditsTests` 4; `FromTimeCustom_OnAFridayWithNoOfficeHours_…`; `CustomaryDaySettledYearReportTests` 1; `CustomaryDayWorklistNarrowingTests` 7; `CustomaryDayEmployeeLockRaceTests` 1; `QuotaUseWriterCensusTests.CustomaryDayCreate_Rederives`; **the 17 hand-off facts unedited**: `CustomaryDayWorklistTests` 7 + `CustomaryDayWorklistAheadTests` 2 (same file) + `CustomaryDayVoidTests` 6 + `CustomaryDayOnRequestTests` 2.
- **TASK-15054 stack:** `FlexOutcomeSummaryTests` 10 / 10.
- **W2e:** `FlexCapExceptionTests` 45, `FlexCapExceptionRaceTests` 6, `PayInputsLockCensusTests` 34, `PayrollExportRecordCheckTests` 59, `HarnessDdlMatchesInitSqlTests` 6, `S150FlexCapExceptionSpecRuntimeTests` 3 (65 `FlexCapException`-named facts in all); `FlexCapExceptionRecheckTests` 4; `FlexCapExceptionPayTests` 3; the ten full-schema classes on the production reader, `SplitMonthPayrollTests` 8 and `WeeklyPayrollTests` 12, all Passed.

**PIN-1, red by design, read against TASK-15080's hand figures (O-13): every checkable cell matches.** The actual text is saved as `.claude/plans/s150/ci-w2/pin1-demo-2026-01-15.actual.txt` and `pin1-demo-2026-07-15.actual.txt`.

| Person | World | TASK-15080 closing | CI-W2 closing | `NORMAL_HOURS` count / total (oracle = CI) | `ABSENCE_CALC` | Lines | OK |
|---|---|---|---|---|---|---|---|
| `0001` | 47 (Dec 2025) | −0.60 | −0.6 | 25 / 140.00 | 1 | 26 | OK24 on all |
| `0003` | 47 | −3.00 | −3 | 25 / 137.60 | 1 | 26 | OK24 on all |
| `0016` | 47 | −1.80 | −1.8 | 23 / 124.00 | 3 | 26 | OK24 on all |
| `0018` | 45 (Jun 2026) | −1.50 | −1.5 | 27 / 146.50 | 1 | 28 | OK26 on all |
| `0023` | 45 | −0.90 | −0.9 | 27 / 147.10 | 1 | 28 | OK26 on all |
| `0028` | 45 | −1.50 | −1.5 | 26 / 146.50 | 1 | 27 | OK26 on all |

- No `OVERTIME_*`, `MERARBEJDE`, supplement or `FLEX_PAYOUT` line in either world, as the oracle requires. Openings 0, provenance `LEDGER_START`. Headers: 3 approved months planned, loaded and calculated in each world.
- **Not checkable from the v1 text:** each absence line's date. The v1 line carries the month, not the day, so TASK-15080's dates (`0016`: 10, 22, 29 Dec; `0023`: 8 Jun) wait for CI-W4's v2 text, with the month norm, the custom's credit and the cap state. *(Corrected 2026-12-19, R-D114 W4-5: no pay line carries an absence's own day, in v1 or v2. Payroll stamps every line with its segment's range (`PeriodCalculationService.cs:5013-5024`, `PayrollMappingService.cs:140-160`), so the moved dates stay checked indirectly, as R-5a-126 states: `0016` shows three vacation lines only because 29 December is credited, and `0023`'s vacation line exists only because it is not on 5 June.)*
- **Against CI-W2a's saved text, each changed line's cause (O-10):**
  - **The six closings** move from the weekly core's figures to the monthly model's: `0001` −22.8 → −0.6, `0003` −25.2 → −3, `0016` −24 → −1.8, `0018` −8.9 → −1.5, `0023` −8.3 → −0.9, `0028` −8.9 → −1.5. The cause is ADR-043 stage 1 (W2b-W2d): the norm is the calendar month (155.40 h in December 2025, 162.80 h in June 2026), and the customary day (24 December; 5 June) is credited at 7.40 h.
  - **Two lines gone in world 45:** `0018`'s `OVERTIME_50` 0.3 (paid 0.45) and `0023`'s `MERARBEJDE` 0.3. The weekly overtime rule is retired; hours above the norm go to flex unless overtime was ordered. Header 85 → 83.
  - **Nothing else changed:** no wage type, rule id, OK version or other person.
- **W2e moves no demo month:** the text equals the oracle, which TASK-15080 derived with no exception, and every one of the six months is `WITHIN_CAP` with no exception granted, so the exception has nothing to act on.

**The two unplanned reds, traced:**
- `DatedQuotaAnchorTests.R6a_OkVersion_ValidationUsesYearStartOk_NotLiveOk`: the first monthly save answered 422 `Entitlement absence on a non-working day`, date 2026-05-14 (the guard at `SkemaEndpoints.cs:1418`, from S66).
- `DatedQuotaAnchorTests.R6e_CommonLiveOk26_SuccessPath_Unchanged`: expected 200, got 422, the same refusal.
- **The cause:** both facts take "the next N weekdays from Monday 4 May 2026" (`DistinctWeekdays`, `DatedQuotaAnchorTests.cs:390` at `e3b98e8b`, `:395` after the fix), skipping only weekends. The band holds 14 May (Ascension Day), and R6a's also holds 25 May (Whit Monday). Before TASK-15050 (`f19b55ee`), a weekday holiday had a planned figure above 0, so the guard passed it; CI-W2a (`e69e4012`) predates TASK-15050 and was green on both. TASK-15050 made a søgnehelligdag planned 0 (ADR-043 D2, and its consequence at `ADR-043:483`: a vacation day on a holiday consumes nothing). The refinement ruling RQ-f chose how that shows at the save: paid absence on a zero-planned day is refused there, like a weekend, and nothing is consumed. That is the ruled behaviour, pinned by `SkemaDayAsPayCountsItTests.PaidAbsenceOnHoliday_Refused`.
- **Why it was missed:** TASK-15050-T's local runs covered the classes the pin run listed, and the class is Docker-only, so the full suite first met the change here. The same kind of slip was ruled for an e2e date band at R-D66 (`nonBoundaryWeekday`).
- **The other bands in the class are clear:** 3 Feb 2026 + 22 weekdays and 3 Nov 2025 + 10 cross no holiday, and their facts passed.

**R-D83, the fix (Orchestrator, Small Tasks Exception: one test file, a few lines, one domain):** `DistinctWeekdays` skips `DanishCalendar`'s holidays as well as weekends (`IsWorkingDay`), and R6a's comment is made true: 18 days in May, then 9 in June (27 > 25 ⇒ 422), so `dates[20]` is still a June day. No assertion changes. It is reviewed at Step 5a by both lenses, merged, and CI-W2 is repeated by fast-forwarding `ci/s150-w2` (the CI-W1 precedent, PR #83). PR #87 stays open until the repeat is read.

**TASK-15096 and TASK-15097: Step 5a closed at cycle 2, 5α PASS, merged `38018fd1`.**
- **In plain words:** the reviewers agreed the product is right and the old test was out of date. One reviewer (Codex) found a second test with the same weakness that had not failed yet. It picks its date from today's real date, so it would have failed on any CI run on a weekday holiday, and the next two (25 December and 1 January) fall inside this sprint. That one is fixed too.
- **Local proof (a throwaway PostgreSQL 16 database, standing in for CI's Docker):** `DatedQuotaAnchorTests` 7 / 7 with the fix. Run on master's version, R6a and R6e fail with CI's exact 422 on 2026-05-14, so the local run reproduces CI. `SkemaEntitlementEligibilityGuardTests` 13 / 13. A combined run of both classes ran the throwaway database out of connections ("too many clients already" in its log) on 4 facts' setup; alone they pass, and CI gives each class its own database. The temporary harness shim was never committed, and the database is deleted.
- **Cycle 1 (`6307644c`; R-5a-172):** Codex APPROVED with one NOTE, the live-clock fact, upheld as **R-D84 / TASK-15097**. Fable APPROVED with four NOTEs: the June half of R6a unrun (answered by the local run), this record's stale line citation and loose RQ-f citation (both corrected above), and the exception at the edge of its letter.
- **Cycle 2 (`4446b112`; R-5a-173):** Codex and Fable APPROVED. Both raised two stale comment phrases in the changed test, fixed at merge as a comment-only item. Fable notes that the new holiday path has not executed (today is a working day; the class has no clock seam). Codex notes that the pre-grant save asserts the status only; no action, because the eligibility gate runs before the day checks and the same request answers 200 once the grant is the only change.
- **5α: PASS with one FLAG.** Counting deleted lines, the two changes are 15 and 11 changed lines, over the Small Tasks Exception's "< 10 lines". Most are comments; each has one or two lines of real code, and both went through both lenses. **Recorded for next time:** when a fix, comments included, reaches ten changed lines, dispatch `test-qa` rather than stretch the exception.
- **GATE (master `ff3c5927`, the merge and its comment item):** build 0 errors / 145 warnings; Regression non-Docker **220**; `check_docs` passes (hard checks). Unit (2577) and the frontend (vitest 1679) are unchanged: only two Regression test files changed.
- **Hygiene:** the branch `s150-15096` and the review worktree `r15096` are removed.

### CI-W2 repeat — the read-off (run `49524371895` on `d52c7d71`, completed 13:43:48Z): PASS

- **In plain words:** the re-run confirms the fix. Every database test passed except the two demo-payslip pins, which fail on purpose until CI-W4 captures the new payslip text. The payslips they printed are, byte for byte, the ones CI-W2 printed, so the check against TASK-15080's hand figures still holds.
- **The jobs:** six green; `build-and-test` red only by PIN-1's design.
- **Read by name from the trx files** (the `test-results` artifact):
  - Unit 2577 / 2577, DemoSeed 203 / 203;
  - Regression: 3,501 executed, the same as CI-W2; 3,499 passed and 2 failed, `DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` and `World20260715_June2026_EqualsGolden` (red by design from CI-W2a to CI-W4);
  - `DatedQuotaAnchorTests` 7 / 7, with `R6a` and `R6e` Passed by name; `SkemaEntitlementEligibilityGuardTests` 13 / 13; `PaidAbsenceOnHoliday_Refused` passed;
  - the carried classes again all green: `StaleMonthWalkTests` 14, `ReplayFrozenInputsTests` 15, `SkemaDayAsPayCountsItTests` 19, `TeamOverviewAggregateTests` 34, `YearOverviewTests` 31, `LeaverAccrualEndCapTests` 9 (the watch item's case included), `ReplayAfterLiveEditsTests` 4, `SendCheckClosureDayTests` 11, every `CustomaryDay` fact (115), `FlexCapExceptionTests` 45, `FlexCapExceptionRecheckTests` 4, `FlexCapExceptionPayTests` 3, `PayInputsLockCensusTests` 34, `PayrollExportRecordCheckTests` 59.
- **PIN-1:** both worlds' printed actual text, cut from the log, equals CI-W2's saved text byte for byte (`.claude/plans/s150/ci-w2/pin1-demo-2026-01-15.actual.txt`, 87 lines, and `…07-15…`, 92 lines; `cmp` silent).
- **The other jobs:** Smoke 10 / 10; E2E 7 passed; vitest 1679 / 1679 in 125 files; docs: all hard checks pass, with the same advisory design-sync drift as CI-W2 (five files).
- **A slower run, not a hang:** Regression took 2 h 41 m against CI-W2's 1 h 54 m. The facts' own durations sum to 1,421 s against 1,018 s, and the slowest are the same lock-timing facts (30.9 s and 15.4 s). The extra time is per-class container start-up on a slower runner.
- **Closed:** PR #87 closed unmerged (`mergedAt` null), and `ci/s150-w2` deleted on the remote (it had no local branch). Wave 2's Docker facts move from CI-pending to CI-verified.

### CI-M2 — the census, R-D85 and TASK-15094 (2026-12-15, while the repeat ran)

- **In plain words:** CI-M2 proves, by breaking the code on purpose, that the new tests catch what they were written to catch. Gathering its contents showed it is much larger than the Handoff's list. At their merges, the sprint log had sent several tasks' own deliberate breaks there too, and many of the saved patches no longer fit today's code.
- **The census** (a read-only `general-purpose` agent on Sonnet; `.claude/plans/s150/ci-m2/CENSUS.md`):
  - **41 mutations plus M-38's reading, not 12.** The Handoff, the carry file and `PLAN-s150.md:1107` name the plan's ids only. Also sent there: `15011-T/L-5` … `L-12` and `L-24` … `L-30` (`:3141`), `15023-T/L-1` … `L-8` (`:4054`, `:4177-4179`), M-25's six cycle-2 clause mutations (`:5360`, `:5412`), and TASK-15044-T's probes (`:6043`).
  - **17 stored patches no longer apply** at `d52c7d71`: ten of `15011-T`'s and seven of `15023-T`'s, whose lines later W2 commits moved.
  - **Not saved as a patch:** M-25, M-29, M-34 and the six clause mutations exist only as a description; M-26, M-27, M-28, M-30 and M-42 exist only as edit scripts.
  - **Four sources existed only in an earlier session's scratchpad.** They are now copied to `.claude/plans/s150/ci-m2/sources/`: M-39's patch, the perl edits for M-26 / 27 / 28 / 42 and TASK-15044-T's probes, their run summary, and the node edit for M-30.
  - **Ten contradictions between sources.** Among them:
    - M-34's red was measured at `c60a41d2`, before R-5a-142 (`ad2ab6b5`) added a second check to the same function;
    - `15023-T`'s lists predate TASK-15051's closure-day facts;
    - every `init.sql` mutation should also redden the harness drift guard `HarnessDdl_Copies_MatchInitSqlSchema("PayrollExportRecordsTestSchema")`, which no list names.
- **R-D85** (`.claude/plans/s150/rulings/d85.md`):
  - every send stands;
  - TASK-15044-T's Unit-only probes (`L-1` … `L-6`, `L-8`) stay out, and `L-7` (its one Docker red) goes in;
  - **S148's NR-P25 is adopted:** each CI-M2 branch carries an "EVIDENCE ONLY" `ci.yml` commit with `if: ${{ !cancelled() }}` on the DemoSeed, init.sql and Regression steps. Seven mutations redden Unit facts, and `ci.yml` otherwise skips every later step once Unit fails. Master's CI is unchanged;
  - every patch is re-made at `d52c7d71`;
  - then the Orchestrator draws the partition, a fresh Fable read checks it, each branch is compiled locally, and the runs are pushed in parallel.
- **TASK-15094 dispatched** (`test-qa`, Sonnet; the plan's reserved test fallout id). It works in the worktree `.claude/worktrees/cim2-15094` on `s150-15094` at `d52c7d71`, from the brief `scratchpad/dispatch/TASK-15094.md`, which carries R-D85 and CONVENTIONS verbatim.
  - It commits only under `.claude/plans/s150/ci-m2/`: one patch per mutation, `EXPECTED.md` and `INTERACTIONS.md`.
  - Each mutation is observed in the full Unit and non-Docker suites, and on a local PostgreSQL 16 cluster (port 55659) for its Docker reach.
  - A mutation whose original break is no longer reachable is re-made as an `<id>r` variant, for the Orchestrator's ruling.

### TASK-15094 stopped for disk (2026-12-15)

**What happened.** Drive C: fell from 3.0 GB free to 90 MB while TASK-15094 ran, and the Orchestrator stopped the agent.
- About 1 GB of the fall was the local cluster. The Regression harness makes one database of about 14 MB per test class and never drops it, because CI throws its container away. Seventy of them had built up.
- The brief's "STOP below 1 GB" was an instruction to the agent, and the agent never checked it.
- The agent dropped its test databases and killed its queue. The Orchestrator deleted its own downloads of CI-W2's and the repeat's test results (125 MB; both runs are recorded above and still on GitHub).
- Free space is back to 1.1 GB. The rest of the morning's 3.0 GB is not traced.

**What exists** (the report is `scratchpad\reports\TASK-15094-report.md`).
- **43 patches**, untracked in the worktree's `.claude/plans/s150/ci-m2/`. Each is made with `git diff -- src docker` and applies at `d52c7d71` with no offset. They are the 41 mutations, M-38, and one extra, `15011-T_L-30r`.
- **Observed: M-16, M-19 and M-38.** Not yet built or run: the other 40.
  - **M-16:** 9 Unit reds, all in `HrFactsReachStartTests` (the census's unconfirmed eighth is two facts); non-Docker 0; 8 Docker reds. These are all five `HrFactsReachTests` kinds, not only the plan's two; the two R-D26 facts; and `SchemeExitPlacementTests.Backdated_IntoAnExportedJune_TheWorklistListsJune_JunesCorrectionWritesTheExit`.
  - **M-19:** 2 Unit reds (`MembershipRecheckTests`); non-Docker 0; Docker `MembershipCustomsRecheckTests.CustomEdit_TripsTheRecheck` ("expected 409 payroll-inputs-changed, got 200"). TASK-15061's comparison does not mask it.
  - **M-38:** 5 Unit reds; non-Docker 0; 3 Docker reds in `StaleMonthWalkTests` (`NullToExplicitOn_RefusesNothing`, `RegimeOnlyEdit_RefusesNothing`, `Undo_JuneNamesMay`). The census had observed none, and `Undo_JuneNamesMay` is shared with M-28.
  - At `d52c7d71`, unpatched, the c3 fact `CustomaryDayWorklistTests.CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` is green.
- **Textual conflicts** (both orders, all same-file pairs):
  - 15011-T: L-6/L-25, L-11/L-27, L-11/L-29, L-27/L-29;
  - 15023-T: L-1/L-3, L-1/L-6, L-3/L-4, L-3/L-6, L-2/L-7;
  - `init.sql`: M-25/M-c2-2a, M-c2-1/M-c2-2d, M-c2-1/M-c2-2d-null, M-c2-2d/M-c2-2d-null, M-c2-2b/M-c2-2c.

**The agent's brief contradictions.** All are open until they are observed; none is ruled yet.
- **15011-T:** the customs hand-off was restructured. The agent re-made L-11, L-12 and L-26 … L-29 at the new analogue sites. L-30 keeps its old site in `SelectExportedMonthsAsync`, which is no longer the customs path. `L-30r` carries the same rule in `ExportedMonthsSelectedBy`.
- **15023-T:** the old helper names are gone.
  - L-2, L-7 and L-8 now edit `CustomOfTheDay.ToPrecedenceInput`, which the Skema screen shares, so they may redden Skema facts too.
  - L-5 deletes the second PAID_DAY_OFF case outright: dropping `Part` alone is CS8120, a duplicate case. It therefore also removes the planned-hours path.
- **M-29:** its edit text was never recorded. It is made as `&& flex.FlexOutcome?.CapState != "OFF_SCHEME"` on the balances condition.
- **M-34:** the inserted line still feeds both day-bound checks after R-5a-142. Whether it keeps a unique red is unobserved.
- **`init.sql`'s line endings:** the brief said CRLF. It is CRLF only in the working tree (autocrlf); the index holds LF, so the patches are LF.

**Method for the resume.**
- The local cluster is slow: CREATE DATABASE took 7 to 96 s with the disk full, and the whole Docker category aborted after 10 minutes. So the Docker reach runs class by class.
- A local shim, never committed, reuses one wiped database for `DockerHarness`. Reuse is unsafe for the `CustomaryDayWriteTestBase` classes: two `CustomaryDayWorklistTests` facts go red unpatched under reuse and green on fresh databases. Those classes run with `STATSTID_LOCAL_PG_FRESH=1`.
- `DemoPayLinesPinTests` (PIN-1) cannot run locally.
- The remaining queue is about 13 minutes a mutation, about 8 hours in all.
- On the resume, the run script checks free space itself before each run, and drops the `t<32 hex>` databases after every class run.

**Resumed (2026-12-16).** By the morning, C: had 6.5 GB free. The local cluster had crashed at 02:05 with Windows error 0xC0000142: memory was exhausted, and a new process could not start. It had run with `fsync=off`, so the Orchestrator deleted it and built a fresh one: `init.sql` at `d52c7d71`, 0 errors, 74 tables.

The owner was asked first, because the old cluster's shell was among the low-memory kills. The owner chose "Resume now". Before dispatch, the Orchestrator added three guards to `runmut.sh` and `queue.sh`:
- refuse to start a mutation below 2 GB free;
- refuse to start if the cluster does not answer, because a dead cluster would read as Docker reds;
- drop the `t<32 hex>` databases at the start and after each Docker class run.

Exit 9 stops the queue. A fresh `test-qa` agent resumes from the report under the brief `scratchpad\dispatch\TASK-15094-resume.md`, which has the original brief, R-D85 and CONVENTIONS appended. It must not touch `tests/` while the queue runs, because the shim lives there. It must report L-30 against L-30r side by side, and L-5's wider edit and its unique red.

The owner also asked about the machine, a VMware VM with 2 vCPU, 8 GB RAM and a 150 GB disk. The Orchestrator recommended 4–8 vCPU, 16–32 GB RAM and 250–300 GB of disk, plus nested virtualization so Docker could run locally.

### TASK-15094's queue, the double queue and the reuse noise (2026-12-16)

**The queue ran to the end.** The original queue finished at 15:31 with no disk or cluster stop, so all 43 patches have been observed. Every mutation seemed to turn at least one test red; the overnight fresh re-runs showed that two did not (see the 2026-12-17 entry below). Most runs took 3–5 minutes; the 15011-T runs took 10–14, because they run 14 classes.

**Two queues for six minutes.** At 11:34 the resumed agent reported its queue killed for low memory, with M-39's patch left applied. Only its Monitor had been killed; the queue (pid 5753) ran on.
- On that report the Orchestrator ran `dotnet build-server shutdown` and `git checkout -- src docker` while M-39 was finishing. After the owner's second "Resume now", the agent started a second queue at 11:49:43, which ran M-25 alongside the original's. The agent stopped it within about a minute. The owner later stopped the agent; the original queue went on unattended.
- M-39 and M-25 were re-run alone after the queue ended (the owner's go). Both match the suspect runs test for test: M-39 Unit 14, non-Docker 0, Docker 1 of 82; M-25 Unit 0, non-Docker 0, fresh Docker 2 of 65. The suspect runs are kept as `runs\M-39.suspect-1216` and `runs\M-25.suspect-1216`.
- `queue.sh` now refuses to start while a `runmut.sh` runs or its `queue.lock` is held. This was checked against the live re-run without starting a second copy.
- The lesson is in the Orchestrator's memory: before cleaning up after a reported kill, check that the job's own process is gone.

**The machine.** The owner is having the VM upgraded (CPU, memory, disk). Until then the Orchestrator moves slow: no newly started heavy local work (builds, test queues, clusters) without asking. The Orchestrator's own background watcher was stopped for low memory at about 12:50; the queue was not affected.

**The reuse noise.** Counting which reds recur across runs of the same class set found 21 tests red in all 11 runs of the large 15011-T set. The errors are duplicate keys and leftover row counts, which is the reuse shim's signature (method finding 2 in the report). M-30's 8 reds, which the agent had already flagged, look the same.
- A baseline check on unpatched `d52c7d71` with the shim (the owner's go; `t15094\basecheck.sh`, results in `runs\BASE-1216`) settles it. The large 15011-T class set: 26 of 110 red on the reused database, 110 of 110 green on fresh ones. `ProfileMigrationTests`: 8 of 10 red reused, 10 of 10 green fresh. Each of the 21 always-red tests, and each of M-30's 8 reds, is among the unpatched reuse failures.
- So M-30 was not observed at all. In 14 of the 15011-T runs (the 11 large ones, plus L-5, L-8 and L-10, which share `PayInputsLockCensusTests`), the red lists may be incomplete in five classes: `PayInputsLockCensusTests`, `BackdateWorklistEndpointTests`, `ConfigPublishHandOffTests`, `EmploymentWindowHandOffTests` and `HrBackdateWorklistRepositoryTests`. A test already red from the noise cannot show whether the mutation also breaks it. Each of those runs still has a red of its own outside the noise.
- The flex group (9 runs) and the two 15023-T groups have no test red in every run. M-16, M-34 and L-24 ran alone, so this count cannot judge them.
- Fresh databases cost far more on this machine: the 110 tests took 42 minutes fresh against 2½ reused. The owner chose to run all 15 now, overnight, about 10 hours, over M-30 alone with the rest after the upgrade.

**The overnight re-run** (started 21:44). The five noisy classes, and `CustomaryDayEmployeeLockRaceTests` beside them, move to the fresh column of `queue.txt`. The four classes green unpatched under reuse stay reused. The old results are kept as `runs\<id>.reuse-1216`. `runmut.sh` now voids a run and stops the queue if the cluster is down after the run or a results file is missing: the run's results go to `summary.void.txt`, so a crash cannot read as reds.

### The overnight fresh re-runs (2026-12-17)

**All 15 ran clean.** The queue finished at 06:27, with no void run and no stop. M-30 took 4 minutes; the large 15011-T runs took 41–44 minutes each; L-5, L-8 and L-10 took 18–20.

**The noise is gone.** No test is red in every one of the 11 large 15011-T runs, against 21 before. The fresh runs lost 4 to 37 reds each, all of them noise, and gained only one: L-25's `EmploymentWindowHandOffTests.EndMovedFromTue30JunToFri31Jul2026_JuneExported_ListsJune`, which the noise had hidden.
- M-30 is now observed: 2 of `ProfileMigrationTests`' 10 facts red (`RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow`, `RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey`), as plain assertion failures.
- Red counts now: L-6 5, L-7 5, L-11 1, L-12 1, L-25 4, L-27 4, L-28 5, L-29 1, L-30 3, L-5 2, L-8 1, L-10 1.

**Two mutations turned nothing red: `15011-T_L-26` and `15011-T_L-30r`.** Both show 0 in Unit, non-Docker, the 18 reused facts and the 109 fresh ones. Under reuse they had seemed caught, but every red was noise. The census expected L-26 to redden `CustomaryDayWorklistTests.CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`, and the re-seeded c3 fact under L-26, L-27, L-29 and L-30. Whether each patch misses the path, the facts miss the behaviour (a test gap), or the mutation changes nothing observable is the analysis agent's first question.

**A second database leak.** `HarnessDdlMatchesInitSqlTests` (in M-25's and the M-c2 runs) makes `hdl_null_*`, `hdl_init_*` and `hdl_copy_*` databases and never drops them. 88 of them, about 1 GB, were dropped. `runmut.sh`'s clean-up now covers them. Windows also grew its page file from 5.4 to 7.4 GB overnight under memory pressure, which took most of the rest of the disk. 4.7 GB is free.

**The analysis dispatched.** A `test-qa` agent (Sonnet) works from `scratchpad\dispatch\TASK-15094-analysis.md`: the analysis section over the resume brief, the original brief, R-D85 and CONVENTIONS verbatim. It builds nothing and runs no tests. It writes `INTERACTIONS.md` and `EXPECTED.md`, settles the open points and L-26 and L-30r, commits only `ci-m2` files, and asks for any further run in its report. It leaves the cluster and the shim in place until the Orchestrator rules.

### TASK-15094's analysis, R1/R2 and R-D86 (2026-12-17)

**The analysis** (commit `5f8ce434` on `s150-15094`: the 43 patches, `INTERACTIONS.md` and `EXPECTED.md`, only `ci-m2` files; verified). The agent ran nothing. Its findings:
- **Why L-26 and L-30r looked uncaught: three classes never ran.** The queue named test files, and the filter matches class names. `CustomaryDayWorklistTests.cs` also holds `CustomaryDayWorklistAheadTests`, and `CustomaryDayRederivationWorklistTests.cs` holds `CustomaryDaySettledYearReportTests` and `CustomaryDayWorklistNarrowingTests`. None of the three ran under any 15011-T mutation. The Orchestrator confirmed it from the class declarations.
- **The disk filled at 01:16 overnight**, during L-25's run. The cluster log has "No space left on device". The free-space check runs only before a mutation; inside the run the page file grew while the fresh databases were made. L-25's three `EmploymentWindowHandOffTests` reds are `53100` faults. No other run carries such an error.
- **Confirmed by reading the runs:**
  - the HarnessDdl row is red under all seven `init.sql` mutations;
  - `Undo_JuneNamesMay` is shared by M-28 and M-38;
  - M-29 turns `OffMonth_OffSchemeZeroZero_RejoinChains` red;
  - M-34 keeps its unique red, so no `M-34r` is needed.
- **Differences from the census, each explained in the report:**
  - M-29 does not redden M-26's `Deep_` fact;
  - M-39 has 14 Unit reds, not 3, from facts added after its proof;
  - 15023-T L-5's wider edit adds four `SendCheckClosureDayTests` reds and keeps unique reds.
- **M-16, M-34 and L-24** have no red with a reuse signature.
- **PIN-1** reds for 15023-T L-1 and L-8 stay "predicted, not observed": that class has its own container, which the shim does not cover.

**R1 and R2** (the owner's go; six fresh runs, about 8 minutes each, 09:01–09:36). They ran only the missed classes, and L-25's disk-hit class, through `queue-r.sh`. Results go to `runs\<id>.r12`, beside the main runs, never over them. For this batch the start floor was raised to 3 GB.
- L-26: 2 red, both `CustomaryDayWorklistAheadTests` facts. It is caught.
- L-30r: 1 red, `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`. It is caught.
- L-30: 0 of the 10; its 3 overnight reds stand.
- L-27: 6 red, which gives it unique reds (the SettledYearReport fact and three Narrowing facts).
- L-29: the 2 Ahead facts.
- L-25: 22 of 22 green, so its three disk reds were the fault. Its one real red stands.
- Every one of the 43 mutations now has at least one observed red, apart from PIN-1's two predictions.

**R-D86** (`.claude/plans/s150/rulings/d86.md`): **CI-M2 carries both L-30 and L-30r.** They mutate two different live paths: `SelectExportedMonthsAsync` on the HR backdate selection, and `ExportedMonthsSelectedBy` on the customs path. Each has observed reds of its own.
- Found, not fixed: the docstring at `CustomaryDayWorklistTests.cs:322` names L-30 for a fact that only L-30r reaches. This is a comment-only test fix for the next `test-qa` task in that file, or W3.

**R1 and R2 folded in** (commit `9507ac98`, the two files only; verified). R9 for the 15011-T set:
- No unique red: L-6, L-7, L-11, L-12, L-25, L-26, L-29 and L-30r.
- Each lies inside another's set, so these pairs never share a run:
  - L-26 inside L-27 and L-29;
  - L-30r inside L-26, L-27 and L-29;
  - L-29 inside L-27;
  - L-25 inside L-6 and L-27;
  - L-11 and L-12 inside each other and inside L-7.
- Outside 15011-T: 15023-T L-8 inside L-1, and M-c2-2d inside M-c2-2d-null.
- The Orchestrator spot-checked L-29 inside L-27 against the summaries.
- R3 (completeness runs) and R4 (an unpatched baseline of the lone sets) were not approved.

### CI-M2's partition: R-D87, 14 runs (2026-12-17)

**In plain words.** CI-M2 stacks several deliberate breaks into one CI run to save branches. A stacked run proves something only if every break in it still shows a failing test that none of its run-mates causes (R9). The local runs chose each mutation's Docker classes by the code it reaches, so most "unique" claims rest on that reach rather than on observation. The partition therefore needs a line-by-line read as well as the data.

- **Three options were drawn by script** (`t15094/partition*.js`; copies in `.claude/sweeps/s150-cim2-tools/t15094/`).
  - **Loose, 9 runs:** counts a red as unique even in classes a run-mate never ran.
  - **Middle, 14 runs:** the same, but run-mates never edit the same source file.
  - **Strict, 18 runs:** unique only where the class ran under every run-mate.
  - The draft (`scratchpad\cim2-partition-draft.md`) recommended the middle option.
  - A first draw had a parsing bug: theory names with spaces dropped three init.sql mutations' reds. It was caught on reading the output and fixed before the review.
- **The fresh Fable read** (`.claude/reviews/S150-CI-M2-partition-reviewer-c1.md`, R-D85 item 5, CI-M0's precedent): **APPROVED-WITH-WARNINGS.** It endorses the middle option exactly as drawn. It read every reach-based pair from patch to code to test fact and found none that fails.
  - The loose option is unsound: M-16 with L-28, L-27 with L-6 or L-7, and L-30r with L-7 each share a red that was never observed.
  - The strict option is not required by R-D85.
  - One WARNING: runs F (L-6), L (L-7) and N (L-28) would show reds in classes those mutations never ran.
  - NOTEs: the M-28 / M-c2-2b reason was wrong, because the run-mate that changes M-28's CHECK red is M-29. PIN-1 is red in every run at `d52c7d71`. § 0 item 3 wrongly said `ReplayAfterLiveEdits` cannot run locally. The reach read is part of the method. An unproven extra red is possible under 15023-T L-8 in run E.
- **Applied** (TASK-15094's agent, `20b6f34c`, only the two `ci-m2` files, verified).
  - **Predicted, not observed:** 6 reds for L-7 (the facts asserting the trigger's event id), 4 for L-6 (row counts without the settled-year upsert) and 2 for L-28 (`HrFactsReachTests` :162 and :184, July clipped at the 30 June clock). Each carries its path. The agent added one fact the review missed (`CustomOutrankedByAnotherOnTheDay_...`, the same helper). It found no path for L-11 and L-12 into the missed classes.
  - **PIN-1:** both headers say every run carries PIN-1's two facts at base text, and that 15023-T L-1 and L-8 are read by the "demo load failed" text.
  - **The M-28 / M-29 reading:** the sentence is corrected, and M-29's effect is noted on M-28's entry.
  - **§ 0 item 3:** corrected.
  - **"UNIQUE":** relabelled "unique among the mutations that ran the class".
- **R-D87** (`.claude/plans/s150/rulings/d87.md`) rules the 14 runs, A to N, on branches `ci/s150-m2a` … `ci/s150-m2n`.
  - The method has two parts, the script and the reach read; both are required for any re-draw.
  - Run C carries the M-29 note, and run E the unproven L-8 note.
  - CI-M0's read-off rule applies.
- **The frozen lists** are `.claude/plans/s150/ci-m2/EXPECTED-runs.md`, generated by `t15094/mk-expected-runs.js` from `EXPECTED.md` at `20b6f34c`.
  - The 14 runs hold 8 to 34 expected reds each, 16 of them predicted.
  - Every member of every run keeps at least one unique observed red. A run-mate's predicted red counts as shared, and the script stops if any member has none.
- **Next:** the cut needs the owner's go. Fourteen local compiles are heavy on the current VM.

### CI-M2 cut and pushed (2026-12-17)

**The owner chose "Cut and push, no local compile".** R-D85's pending-gate line asked for each branch to be compiled locally first. It is dropped for CI-M2, because each of the 43 patches already built with 0 errors alone (TASK-15094's runs) and R-D87's partition never puts two run-mates that edit the same file in one run. A compile failure would show in CI's Build step within minutes and cost one CI run, not local load. It is recorded in R-D87.

**The cut** (`cim2-branch.sh`, CI-M0's method; copy in `.claude/sweeps/s150-cim2-tools/`). Each branch:
- starts at `d52c7d71`;
- has one commit per mutation, each patch read from `s150-15094` at `20b6f34c` with `git show`, never from a working tree;
- then has the "EVIDENCE ONLY" `ci.yml` commit (NR-P25), which adds `if: ${{ !cancelled() }}` to the DemoSeed, init.sql and Regression steps: three lines, nothing else.

There are 43 mutation commits and 14 evidence commits in all. Every branch touches only its mutated `src/`, `tests/` or `docker/` files and `ci.yml`, which was checked per branch before the push. Master has no code change since `d52c7d71` (7 records commits), so each PR's merge commit tests the same code.

**Pushed together, as draft PRs** titled "EVIDENCE ONLY — S150 CI-M2 run X; never merge". Each body names its mutations and the read-off rule. The runs started 09:52 UTC.

| Run | Branch | Tip | PR | Run id |
|---|---|---|---|---|
| A | `ci/s150-m2a` | `9cb345d2` | #89 | `50025102678` |
| B | `ci/s150-m2b` | `b775ef77` | #90 | `50025122350` |
| C | `ci/s150-m2c` | `182e8e59` | #91 | `50025139628` |
| D | `ci/s150-m2d` | `3c82cfef` | #92 | `50025154586` |
| E | `ci/s150-m2e` | `4bec1ff8` | #93 | `50025177024` |
| F | `ci/s150-m2f` | `d1adfc89` | #94 | `50025194968` |
| G | `ci/s150-m2g` | `ec6a06f5` | #95 | `50025212465` |
| H | `ci/s150-m2h` | `6fb6f72a` | #96 | `50025230943` |
| I | `ci/s150-m2i` | `39cefd68` | #97 | `50025250371` |
| J | `ci/s150-m2j` | `eac03b6b` | #98 | `50025266210` |
| K | `ci/s150-m2k` | `96cbdd2d` | #99 | `50025285848` |
| L | `ci/s150-m2l` | `0129c45d` | #100 | `50025306341` |
| M | `ci/s150-m2m` | `12b42372` | #101 | `50025324613` |
| N | `ci/s150-m2n` | `904d9da1` | #102 | `50025343033` |


**Torn down.** The cluster was stopped and deleted (`cluster-down.sh`; port 55659 no longer answers). The shim was restored (`git checkout -- tests`). `git diff --stat d52c7d71 HEAD -- src tests frontend docs docker tools .github` prints nothing, and `git status` is clean. 5.1 GB free. The scripts, including `shim2.js`, which re-makes the shim, and the authoritative summaries are kept in `.claude/sweeps/s150-cim2-tools/`.

### CI-M2 — the read-off: PASS (runs completed 2026-12-17, closed 2026-12-18)

**In plain words.** CI-M2 broke the code on purpose 43 times, in 14 CI runs, to check that the tests catch each break. Every break was caught by at least one test that no other break in its run could explain. Nine tests also failed that nobody had predicted. Each was traced to a break in its own run, reaching code its local run never exercised. That means the tests did their job. One more failure turned out to be a flaky test, not a break.

**The read.** All 14 runs completed between 11:26 and 12:50Z, each `build-and-test` red as designed, the other six jobs green. Each run's trx files were read by name with `readoff.js` against `.claude/plans/s150/ci-m2/EXPECTED-runs.md` (outputs and red lists in `.claude/sweeps/s150-cim2-tools/readoff/`).
- **Counts:** every run executed Unit 2577, Regression 3501 and DemoSeed 203, the CI-W2 repeat's counts.
- **Proofs:** all 43 mutations proved. Every listed unique red was red (43 of 43 proof lines full).
- **Exactly its list:** runs C (34), D (15), G (10), I (14), K (3), L (13) and N (9). L's seven predicted reds were all observed red.
- **PIN-1:** red at its base text in 12 runs, and by the "demo load failed" text in runs E and I, as the rule reads it.
- **The read tool's own defect:** run D's first read showed one false "extra", because the parser skipped the frozen list's single `non-Docker` line. Fixed; the tool now checks its parsed count against each section's stated count (202 lines: 165 Docker, 36 Unit, 1 non-Docker).

**Nine extra reds in six runs, each a STOP, each traced** (by the Orchestrator, reading patch to code to test; `readoff/TRACES.md`). Each is a reach of one of its own run's mutations into a class that mutation never ran locally:
- **A:** `CustomaryDayRederivationTests.VoidingANotYetStartedCustom_BringsTheUseBackToOne`, under 15023-T_L-2 (`CustomOfTheDay` stops seeing voids, and the quota rederivation reads the same custom).
- **B:** two `CustomaryDayRederivationTests` facts (withdraw, and reinstate after withdrawal), under 15023-T_L-7 (`valid_to` dropped).
- **E:** `CustomaryDayWorklistNarrowingTests.TransferToAnotherOrganisationAndBack_…`, under 15023-T_L-8 (the recurrence dropped); and `LeaverHrOnlyPayrollFloorTests.AdmittedLocalAdmin_MonthWithNoEmployedDay_…_March200`, under M-27 (an OFF membership row up to the hire date, so March is refused as stale).
- **F:** `CustomaryDayEmployeeLockRaceTests.OnBehalfSkemaSave_AndACustomsWriteLandingTheSameNewRow_…`, under 15011-T_L-6 (the settled-year upsert removed; a content assertion, not timing).
- **J:** two `EmployeeHrFactsTests` supersede facts, under M-38 (a payroll cut at every HR-facts row's start). One fact's docstring names M-38's shape as its red condition.
- **M:** `StaleMonthWalkTests.Undo_JuneNamesMay`, under M-16 (the reach starts on the differing day, not the day before).
- **Recorded** as CI-M0 did: a "Read-off additions" section at the end of `EXPECTED-runs.md`, each red under its mutation, none counted as a unique proof. The frozen lists themselves are unchanged.
- **Unlike CI-M0,** these traces were made by the Orchestrator, not a `trace` agent. Six of the nine have the same shape as a fact already predicted red for the same mutation.

**Run H's extra was a flake.** `PayrollSegmentRequestWithoutConfigTests.RefusedByTheFixedSentence_NothingWritten` (non-Docker) was red in attempt 1: no `/api/rules/evaluate` exchange recorded at all. No path from either mutation (M-19, 15011-T_L-30) was found.
- **The re-run** of the failed job (attempt 2, job `154371499812`, 14:11–16:00Z, same tip `6fb6f72a`) read exactly its list: 8 of 8, both proofs 3/3. The fact passed. The same code gave both results.
- **The cause, read in code:** the test's `RecordingHandler` records into a plain `List<Exchange>` (`PayrollSegmentRequestWithoutConfigTests.cs:193`, added at `:211`). The per-segment lane sends three engine calls at once through that one handler (`PeriodCalculationService.cs:5352`, `Task.WhenAll`), so concurrent adds can overwrite each other. This is the only source of nondeterminism found; that it caused this red is inferred, not observed.
- **Not registered:** one absorbed flake is not a finding (the TASK-12800 rule). Because the cause is visible in the code, the fix is carried to W3 anyway (`rulings/w3-carry.md`): make the recorder thread-safe, and census the other recording handlers a parallel lane reaches. Test code only.

**Closed.**
- PRs #89–#102 closed unmerged, each with a comment pointing here, and their branches deleted with them (`gh pr close --delete-branch`); no `ci/s150-m2*` branch is left locally or on origin.
- `s150-15094` merged into master at `8645f8e2` (planning files only: the 43 patches, `INTERACTIONS.md`, `EXPECTED.md`, the census sources; nothing under `src`, `tests`, `docker` or `docs`), then deleted.
- Both CI-M2 worktrees (`ci-m2`, `cim2-15094`) removed; the main checkout is the only worktree.

**The machine (2026-12-18).** The owner's VM upgrade is in: 8 vCPU, 32 GB RAM, a 300 GB disk with 170 GB free (it was 2 vCPU, 8 GB, about 5 GB free). The "move slow" constraint of 2026-12-16 is lifted.

### W3 — the briefs: two planners dispatched (2026-12-18)

**In plain words.** W3 removes the machinery that settled pay week by week (F1), the "approve last month first" rule it forced, and every setting that only made sense with weeks. Before any agent writes code, each of the twelve W3 tasks needs a brief: an exact work order with file grants, line anchors, the binding carries and the tests that prove it.

- **Two `planner` agents (Opus), in parallel, from master `11b47f84`**, by W2e's method (templates and an assembler, verbatim pastes, both ends of every range checked):
  - **group A, F1's chain:** TASK-15073, -T, 15070, -T, 15071, -T and 15076 (scratch `w3abriefs\`);
  - **group B, the week-based fields and the Orchestrator's weekly pipeline:** TASK-15072, -T, 15075, 15074 and -T (scratch `w3bbriefs\`).
  - Twelve briefs would be too large for one agent's context, so the work is split along the plan's own seam. Group B's tasks dispatch after group A's merge, so each brief re-anchors at its own dispatch master.
- **The request** is in this session's scratchpad (`C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\`): `planner-w3-common.md` and `planner-w3a-group.md` / `planner-w3b-group.md`. It names the binding carries: `rulings/w3-carry.md` (including CI-M2's recorder race, for TASK-15070-T), the sprint log's W3 items, the plan's "W3 without a marker bump", the RETIRE-CHECK census with allow-list entries 6 and 7, and the HRP and QUAL rows W3 retires or closes.
- **Integrity:** the 59 existing briefs were hashed before dispatch (`briefs-before-w3.sha256`); each planner checks them at the end.
- **Next:** both reports go to the `adjudicator` (Fable) with each brief's questions and contradictions. No W3 task is dispatched before the adjudication is ruled.

**The W3 briefs returned** (both `planner` agents, Opus 5.5; group B first). Twelve briefs in `.claude/plans/s150/`, 5,660 lines:
- **group A:** TASK-15073 (504), -T (375), 15070 (665), -T (434), 15071 (601), -T (422), 15076 (304);
- **group B:** TASK-15072 (596), -T (689), 15075 (377), 15074 (360), -T (333).
- **The reports** were saved verbatim from each agent's final message to `.claude/plans/s150/reports/W3a-briefs-planner-report.md` and `W3b-briefs-planner-report.md`. Neither agent wrote a report file; its standing instructions forbid it.
- **Integrity, checked by the Orchestrator:** the 59 earlier briefs are byte-identical to their pre-dispatch hashes. Each brief has its `{{CONVENTIONS.md verbatim}}` placeholder, and none names a model in a commit instruction. Group A hashed group B's briefs around its own assembler run: unchanged.

**In plain words.** The plan was written before W2 changed much of the code, so both planners found it out of date in places. Most findings are moved line numbers and changed counts. The ones that change work:
- **The file the plan says to delete is the live monthly core** (`WeeklyTimelineCore.cs`). TASK-15030 rewrote it in place in W2b and kept its old name. It can be renamed, not deleted.
- **A new caller of the weekly helper** (`HrBackdateWorklistRepository.cs:2276`, from TASK-15051 in W2d) is on no list. Its Monday rule has six users, not four.
- **Retiring AC's four position overrides would break PIN-2,** which the plan says stays green throughout.
- **"Approve last month first" leaves a reader nobody reads** after TASK-15070.
- **QUAL-BF-007 can only narrow, not close,** because the Monday rule stays for the weekly norm (ADR-043 item 18).
- **The Orchestrator's weekly pipeline is used in more places** than TASK-15074's row names, and makes seven remarks outside its grant false.
- **Several tasks remove code that tests still name**, so each needs a deletion-only test grant, as TASK-15041 had.
- **No payslip moves and no marker bump:** group A found no test that replays a W2-recorded manifest across W3, and both pinned demo months start on a Monday.

**Points needing a ruling: 13** (group A 5, group B 8), each drafted as its lean, plus two lists of cross-group items. The two planners agree on ownership: `AgreementConfigRepository.cs` 15071 then 15072; `CalculationResult.NormPeriodWeeks` 15070; the engine's row 15073; `PRIOR_MONTH_REOPENED` 15071 then the label 15075. One dependency is open between them: 15075's `QUAL-209` text depends on 15071's contract choice for `recalcBlockedBy`.

**A records gap fixed:** the sprint log (W2c, "Carried") says R-D60's "week by week" remarks went to `w3-carry.md`, but no line was written. Group A found it and drafted them from R-D60. The carry line is now added, with its re-anchored lines.

**The W3 adjudication requested** (`adjudicator`, Fable), against this commit. The request (`adj-w3-body.md` in this session's scratchpad) asks for the 13 rulings, the cross-group ownership by merge order, what the planners did not list (a payslip must not move; stored events and manifests holding retired members must still read; no deletion-only test edit may hollow a fact), the proposals ruled, any plan amendment (Final + 5, with the missing history row for `12081f11`), and owner questions apart from what is only told.

### W3 — the adjudication, R-D88, and TASK-15073 dispatched (2026-12-18)

**The W3 adjudication** (`adjudicator`, Fable 5.2, against `d234cfd3`; `.claude/reviews/S150-W3-adjudication.md`; verdict **RULED-WITH-OWNER-QUESTIONS**).
- **In plain words:** the twelve briefs are sound in the main. Of the planners' 13 leans, 9 stand and 4 are amended; none is reversed. The adjudicator found eight things neither planner listed, and left two scope questions for the owner. Neither question blocks the first two stacks.
- **The amendments:**
  - **PIN-2** is re-pinned as set equality between compiled and seeded overrides, both ways, the per-override loop kept, so it cannot go quiet (W3-13);
  - **allow-list entry 7's key** becomes a neutral made-up key, not a live setting's name (W3-14);
  - **`ConfigDateValidationTests` arm 4** keeps its subject: an override edit that leaves the weekly norm unchanged is accepted mid-week (W3-20);
  - **what only the weekly pipeline used:** two routes stay and are noted on QUAL-262; the engine's unbounded absence path goes to the owner (W3-17, OQ-W3-2).
- **Not listed by the planners:**
  - TASK-15070-T's fact 1b expected a refusal the ledger never gives: with no record at all the month opens at 0 (W3-10);
  - renaming the core breaks CI's docs job unless QUAL-BF-018's register row moves in the same merge (W3-1);
  - RETIRE-CHECK missed the refusal's wire name `prior-month-not-approved` (W3-12);
  - WP9 is the only proof that each part of a month is judged under its own position's configuration, so it may not simply be deleted (W3-9);
  - nothing pinned that Do 7 is gone or that a pre-W3 month still replays (W3-8, W3-11);
  - CI-W3's read list named no worklist or settings fact: AC-3.5 and AC-3.6 are added (W3-23);
  - the worklist's block mechanism is left with nothing that can trigger it (OQ-W3-1);
  - the engine keeps the pre-QUAL-284 absence arithmetic with no caller (OQ-W3-2).
- **Confirmed:** no payslip moves (CI-W3's PIN-1 diff stays "none"), and the marker stays `monthly-norm-v1` (W3-8).
- **One unproven finding, evidence ordered:** whether any product route can store an entry with clock times that crosses midnight on a month's last day. A read-only `trace` answers it.

**R-D88: the adjudication is adopted** (`.claude/plans/s150/rulings/d88.md`, which pastes it in full because the adjudication file is gitignored). Rulings W3-1 to W3-24 bind the briefs they name, appended at each dispatch. The plan's "Final + 5" (W3-24) is applied after the owner answers the two questions; the briefs carry the rulings meanwhile.

**R-D89, TASK-15073's dispatch ruling** (`rulings/d89.md`), appended with R-D88 to `.claude/plans/s150/TASK-15073.md` by the W3 dispatch assembler (`s150-w3-assemble.js` in this session's scratchpad, W2d's method). The rename is W3-1 (a), the test grants W3-2, and the comment grant W3-4. Baselines are `ff3c5927`'s. Step 5a: 5α, Fable and Codex (legal rule logic).

**TASK-15073 dispatched** (`rule-engine`, its own worktree, from master after this commit): `NORM_CHECK_37H` reports the month norm; the multi-week mode and `NORM_CHECK_MULTIWEEK` go; `WeeklyTimelineCore.cs` is renamed `MonthlyTimelineCore.cs`.

**The trace closes the unproven finding** (`trace`, `.claude/plans/s150/reports/W3-midnight-crossing-trace-report.md`). **No route can store a time entry with clock times today,** so none can cross midnight into the next month. The Skema save writes hours and a project only (`SkemaEndpoints.cs:3337-3352`). The legacy `POST /api/time-entries` is gone (`TimeEndpoints.cs` maps two GETs). Payroll does not read `work_time_projection`. Closed with that sentence, as the adjudication asked; the question returns at ADR-043 stage 2, when payroll starts reading intervals. QUAL-234's sentence "only the unrouted legacy route carries times" is annotated as no longer true.

**OQ-W3-1 answered by the owner: (b), remove the block mechanism** (R-D91, `rulings/d91.md`). TASK-15092 and -T join the field stack after TASK-15072-T, before the REGEN; TASK-15075 builds its second branch; TASK-15071 is unchanged (W3-18). Their briefs are drafted before the field stack is dispatched.

**TASK-15073 returned** (`rule-engine`, Opus 5.5). Commit `e104631f` on `worktree-agent-adf6034685b1a4c8b` (26 files, +124 / −191). Report: `.claude/plans/s150/reports/TASK-15073-report.md`.
- **In plain words:** the norm-check row now shows the same month norm flex uses (holidays out): April 2026 is 140.60 h, not 162.80 h. The engine's last week-based parts are gone (`NORM_CHECK_MULTIWEEK`, the reported norm period, the governing-day lookup). The core file is renamed `MonthlyTimelineCore.cs` (W3-1). No pay line, flex figure or payslip changes; the marker stays `monthly-norm-v1`.
- **Gate:** build 0 / 145; Unit 2576 (2549 passed, 27 red by design, each with its cause for TASK-15073-T; −1 is the deleted theory row under W3-2); DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty. Two Docker facts are expected red (WP9; a May 2026 fact through a helper the brief's census missed).
- **Scope, checked by the Orchestrator:** `src` changes are in `src/RuleEngine`, `DayNorm.cs`'s remarks and the granted `DailyNormCalculator.cs:31` comment only; the test changes are W3-1 renames and W3-2 deletions, which TASK-15073-T audits.
- **Carried:** `DayNorm.ForDay` (no caller, ignores holidays) to TASK-15076 (`w3-carry.md`); `RuleRegistry.cs:87-88`'s stale remark, `ROADMAP.md:827` and QUAL-BF-018's register row (W3-1) are the Orchestrator's at the merge.

**R-D90, TASK-15073-T's dispatch ruling** (`rulings/d90.md`), appended with R-D88. **TASK-15073-T dispatched** (`test-qa`) in TASK-15073's worktree at `e104631f`.

**OQ-W3-2 answered by the owner: (b), remove the engine's uncapped absence path in W3** (R-D92, `rulings/d92.md`). TASK-15093 and -T (`rule-engine`, re-designated) follow TASK-15074: the absence route refuses a request without configuration and worked hours, and the engine keeps one absence arithmetic. No payslip changes. Their briefs are drafted with TASK-15092's. **Both W3 owner questions are now answered**; the plan's "Final + 5" (W3-24) can be applied.

**TASK-15073-T returned** (`test-qa`, Sonnet 5.5, `c1d9b426`, `c1cfc2dc`; report `.claude/plans/s150/reports/TASK-15073-T-report.md`).
- **In plain words:** the month norm is pinned by eight new facts with hand-derived figures. The multi-week id is gone from every test, and the core's test class is renamed `MonthlyTimelineCoreTests`. The facts that only checked the retired norm period are retired with their reasons. WP9 still proves that each part of a month is judged under its own position's configuration: it took W3-9's fallback branch and creates its own SQL override.
- **Gate:** build 0 / 145; Unit **2567 / 2567** (2576 − 5 retired facts − 11 retired theory cases − 1 retired fact + 8 new); DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty; `src` untouched.
- **Mutations observed:** M-35 (11 reds), 15073-T/L-1, L-2, L-3.
- **CI-pending:** WP9 and the May 2026 fact (Docker, not run locally).

**Step 5α: PASS** (`constraint-validator`; `.claude/plans/s150/reports/S150-TASK-15073-stack-5alpha.md`): every file in scope, the W3-1 renames identifier-only, the W3-2 deletions within their limits, the QUAL-BF-018 shortcut word for word, each commit signed by its own agent.

**Step 5a, cycle 1, dispatched** on the stack's tip `c1cfc2dc` (detached worktree `.claude/worktrees/r15073`): Fable (`reviewer`, the whole stack) and Codex (legal rule logic; `codex-15073-5a-c1-prompt.txt` in this session's scratchpad).

**Step 5a, cycle 1, on `c1cfc2dc`: Fable BLOCKED, Codex APPROVED** (`.claude/reviews/S150-TASK-15073-5a-fable-c1.raw.md`, `S150-TASK-15073-5a-codex-c1.raw.md`).
- **In plain words:** both lenses find the engine change correct. They checked every hand figure, and that no pay line, flex figure or closing moved. Both found the same defect in the test pass: WP9's re-pin creates a position override in the database, but its payroll service reads configuration from a fake that knows only the compiled table. The override is never read, and the fact would be red at CI-W3. The Orchestrator confirmed it at `WeeklyPayrollTests.cs:876` (`CompiledLookup`).
- **Fable's other findings:** no fast fact pins the norm row across a weekly-hours change; the retired id's not-found answer is unpinned; fact 1h uses a shape the route would refuse; MU-41's red condition is unobserved; five stale remarks. Codex: the May 2026 Docker re-pin is correct but unrun.
- **R-5a-174** (`rulings/r5a174.md`) rules fix cycle 1 for TASK-15073-T, items 1–7. The main one: WP9 on the production lookup, run green and mutation-red on a local PostgreSQL 16 cluster, with the other Docker norm readers run there too. The `src` comment items are the Orchestrator's at the merge. Two carries are added to `w3-carry.md` (`DayNorm.cs:42` to TASK-15076; the norm row's display name in `init.sql` to TASK-15072).
- **Fix cycle 1 dispatched** to the same `test-qa` agent (resumed), in the stack's worktree. Cycle 2: both lenses.
- **Also running:** the `planner` applying the plan's "Final + 5" (W3-24, R-D91, R-D92; `planner-final5-body.md` in this session's scratchpad).

**The plan's revision "Final + 5" applied** (`planner`, Opus 5.5; reports `.claude/plans/s150/reports/Final5-planner-report.md`, and its follow-up on R-D93 in the session record). `PLAN-s150.md` +62 / −39, the only file changed.
- **In plain words:** the plan now describes W3 as the code stands and as ruled. The engine's core is renamed, not deleted. The retirement search gains the refusal's wire name and a per-GATE rule. PIN-2 is re-pinned on purpose. AC-3.4 is widened and AC-3.5 to AC-3.8 are added, so CI-W3 reads every W3 test pass's facts by name. The owner's two answers add TASK-15092, -T (the block mechanism, in the field stack) and TASK-15093, -T (the uncapped absence path, after TASK-15074).
- **All 29 W3-24 items applied, none refused;** every old text was found where the adjudication expected it.
- **R-D93** (`rulings/d93.md`) rules the planner's three questions and its brief contradictions. All follow from earlier rulings: AC-3.7 and AC-3.8; W3-2's test grant for 15092 and 15093; TASK-15094 marked used; W3-7's two O-8 items; stale clauses at the 15071 and 15072 rows; the 15070 and 15071 grants; four shared-file rows; the task count (79 agent tasks: 48 dispatch ids and 31 paired passes); contract-note rows for 15092 and 15093. Applied within the same revision.

**TASK-15073-T's fix cycle 1 returned** (`test-qa`, Sonnet 5.5, the same agent resumed; `f5c23ac6`, 3 test files; report `.claude/plans/s150/reports/TASK-15073-T-fix-c1-report.md`).
- **In plain words:** WP9 now builds payroll on the production configuration lookup, so it reads its own position override. It was **run on a local PostgreSQL 16 cluster**: green at the tip and on `7040595c`, red under "one configuration from the first piece" (`Expected: 158,40  Actual: 162,80`). One assertion changed in kind: the twins' export lines are compared by each wage type's total hours, because a mid-month position change splits the month into two segments with two date ranges. The lenses judge whether that is the right statement.
- **The other items:** a June 2026 weekly-hours-change fact (158.00, red under L-4); the norm-id set and the not-found answer pinned with a neutral id (L-5); fact 1h's pre-W3-shape leg; MU-41 observed green (the guard is dead), its red condition restated as leg 2 (L-6); three test remarks fixed.
- **The other Docker norm readers were run locally:** the May 2026 fact and the six other `NormTotal` readers, 9 facts, all green. One whole-class run of `WeeklyPayrollTests` showed one red in an untouched fact (`Flex_TwoMonths_NoCentralCap_…`), a `NullReferenceException` on the container the local shim removes; CI is its run of record.
- **Gate:** build 0 / 144; Unit 2569; DemoSeed 203; Regression non-Docker 220. The cluster was deleted and the shim reverted; the worktree is clean.
- **Carried:** the dead guard to TASK-15076 (`w3-carry.md`).
- **Step 5a, cycle 2, dispatched** on `f5c23ac6`: Fable, Codex, and 5α on the fix commit.
- **5α on `f5c23ac6`: PASS-WITH-FLAGS** (`.claude/plans/s150/reports/S150-TASK-15073-T-fix-c1-5alpha.md`): tests only, no shim residue, no skipped test, the agent's own attribution. Its two flags are evidence a diff cannot show (the local cluster run, the task-local mutations); the fix report records both, with the assertion texts.
- **Codex, cycle 2: hit its usage limit** at 13:58 (`.claude/reviews/S150-TASK-15073-5a-codex-c2.attempt1-usage-limit.log`: "You've hit your usage limit … try again at 2:40 PM"). Not proceeding single-lens: the same prompt re-runs automatically at 14:42. Fable's cycle 2 continues meanwhile.

**Step 5a, cycle 2, on `f5c23ac6`: Fable APPROVED-WITH-WARNINGS, Codex APPROVED** (`.claude/reviews/S150-TASK-15073-5a-fable-c2.raw.md`, `S150-TASK-15073-5a-codex-c2.raw.md`; Codex's re-run at 14:42 after its usage limit).
- **In plain words:** the WP9 blocker is resolved. WP9 now reads the settings the way production payroll does, and its mutation red is real. Fable judges the export assertion's change (totals per wage type instead of identical lines) correct, because a split month cannot have identical lines, not a weakening. Both lenses note what totals cannot see: an hour on the wrong part of the month, an amount error, errors that cancel.
- **Fable's one WARNING:** the new norm-id fact checks the classification list, not the accepted list, so a retired id answering again would still pass. A one-line fix.
- **R-5a-175** (`rulings/r5a175.md`), fix cycle 2 to TASK-15073-T: the accepted-set assertion with L-5 re-run; WP9's per-part lines (wage type, hours, amount) run on the local cluster with a boundary-shift mutation; two remarks; all 12 `WeeklyPayrollTests` facts accounted for. Cycle 3: both lenses.
- **Fix cycle 2 dispatched** to the same `test-qa` agent.

**TASK-15073-T's fix cycle 2 returned** (`cdbf9da0`, 3 test files; report `.claude/plans/s150/reports/TASK-15073-T-fix-c2-report.md`). The norm-id fact asserts the accepted set (`GetAvailableRules`) and the classification table; L-5b (an id accepted without a classification) is red on that leg only. WP9 asserts the changed employee's lines per part (11 `NORMAL_HOURS` lines on `SLS_0110`, 81.40 h and 81.40 amount each), run on the local cluster: green, and red under a one-day boundary shift. All 12 `WeeklyPayrollTests` facts green locally (the shim's missing container handled for the one that needed it). Gate unchanged: build 0 / 144; Unit 2569; DemoSeed 203; Regression non-Docker 220.

**Step 5a, cycle 3, on `cdbf9da0`: Fable APPROVED (merge-ready), Codex APPROVED-WITH-WARNINGS; 5α PASS-WITH-FLAGS** (`.claude/reviews/S150-TASK-15073-5a-fable-c3.raw.md`, `…-codex-c3.raw.md`; `.claude/plans/s150/reports/S150-TASK-15073-T-fix-c2-5alpha.md`).
- **Codex's WARNING:** WP9 asserts each line's hours but each part's amount only in total, so two lines at 8.40 and 6.40 would pass. Upheld: Fable's "errors cannot cancel" holds for hours only.
- **R-5a-176** (`rulings/r5a176.md`), fix cycle 3, the last: every line's amount asserted; an amount mutation that fails the lines assertions alone; `EvaluateTimeRule` called with the made-up id; the trailing whitespace and one remark. Cycle 4: both lenses, narrow.

**Step 5a, cycle 3's fix (R-5a-176) and cycle 4.** TASK-15073-T's fix cycle 3 (`0ed1fd0a`; report `.claude/plans/s150/reports/TASK-15073-T-fix-c3-report.md`): every WP9 line's amount asserted; an amount mutation (× 1.5 at `PayrollMappingService.cs:154`) fails only the lines assertions (22 of 22 lines; the norm assertions green), so they bite on their own; `EvaluateTimeRule` with the made-up id answers "Unknown time rule" (L-5c observed). All 12 `WeeklyPayrollTests` facts green on the local cluster. **Cycle 4 on `0ed1fd0a`: Fable APPROVED, Codex APPROVED; 5α PASS** (`.claude/reviews/S150-TASK-15073-5a-*-c4.raw.md`; `.claude/plans/s150/reports/S150-TASK-15073-T-fix-c3-5alpha.md`). Step 5a closed at cycle 4 of 5.

**The TASK-15073 stack merged** (`fd836574`, `--no-ff`, master `f6dfaac9` + `0ed1fd0a`).
- **In plain words:** the payslip's norm-check row now shows the same month norm flex pays on, holidays out. The engine's last week-based parts are gone, and its core is named for what it is. Nothing a person is paid changed.
- **The merge items, in the merge commit** (R-5a-174, W3-1): `NormCheckRule.cs:41` (`NORM_CHECK_ANNUAL` is live, not retired); `RuleRegistry.cs:87-88` (overtime's Window is a label; it has no week); `ROADMAP.md:827` (the renamed file); a dated footnote in ADR-016 (D2's three norm ids, now `NORM_CHECK_37H`, `_WEEKLY`, `_ANNUAL`; 16 rules); QUAL-BF-018's file cell (`MonthlyTimelineCore.cs`). `check_docs`: 40 shortcuts, all registered; all hard checks pass.
- **GATE on `fd836574`** (one background script, 15:04–15:05): build 0 errors / 145 warnings (CA2100 at 114, the cap); Unit **2569**; DemoSeed 203; Regression non-Docker 220. GOLDEN-CHECK against `f6dfaac9`: nothing moved.
- **RETIRE-CHECK (W3-12's per-GATE rule):** the terms TASK-15073 retires (`NORM_CHECK_MULTIWEEK`, `EffectiveNormPeriodWeeks`) have 0 hits. 565 lines in 108 files remain, against 643 in 118 before the merge. No file gained a retired term, and no file's count rose. The 10 files cleared are TASK-15073's and TASK-15073-T's. Every remaining file was assigned to a later W3 task or an allow-list entry in the planners' census at `11b47f84`.
- **Worktrees removed** (TASK-15073's and the review worktree); branch `worktree-agent-adf6034685b1a4c8b` deleted.
- **CI-pending:** WP9 and the May 2026 fact run in CI-W3 (both green locally on PostgreSQL 16).

**R-D94, TASK-15070's dispatch ruling** (`rulings/d94.md`), appended with R-D88 to `.claude/plans/s150/TASK-15070.md`. The reader is deleted (W3-3); the comment grants are W3-4's; the test grants are W3-2's. The hours read keeps the day before the month (W3-6); only the Sunday half of Q7 (b) retires (W3-7). The remarks TASK-15073 made false in payroll's files are made true here. Baselines: `fd836574`'s GATE. Step 5a: 5α, Fable, Codex (payroll export / retroactive corrections).

**TASK-15070 dispatched** (`payroll-integration`, its own worktree, from master after this commit): F1's pay path. The mid-week refusal, the prior-month approval rule and its reader, Do 7 and `CalculationResult.NormPeriodWeeks` go; HRP-024 retires.

**TASK-15070 returned** (`payroll-integration`, Opus 5.5). Commit `bcf9deca` on `worktree-agent-aee03c6af31aaf26b`: `src` 20 files (+261 / −1,117), `tests` 39 files (+44 / −316, deletions and removed arguments only). Report: `.claude/plans/s150/reports/TASK-15070-report.md`.
- **In plain words:** payroll no longer settles by the week. With it go the mid-week agreement-change refusal, the "approve last month first" rule and its reader (W3-3), the export's re-check of the previous month's approval under a lock (Do 7), the Sunday half of Q7 (b) (W3-7) and `CalculationResult.NormPeriodWeeks`. Payroll still reads one day before the month, so a night shift into the 1st keeps counting (W3-6; checked by a reverted probe of `MonthEndCrossingTests`). A previous month that is employed but unrecorded is still refused, now as `payroll-prior-month-not-recorded`. The export takes one row lock fewer; the lock census is unchanged at 23 / 3. No marker bump (W3-8).
- **Gate:** build 0 / 145 (CA2100 114); Unit 2542 / 2566 (24 red by design, each with its cause; −3 are facts deleted whole under W3-2); DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty. Many Docker facts are expected red (the 422 mid-week facts, the prior-month 409s, the race facts, the context-day facts), each listed.
- **Scope, checked by the Orchestrator:** `src` changes only in payroll and seven SharedKernel files (`CalculationResult`, the merger, `PlanInputs`, `SplitBehavior`, `MergeStrategy`, `Span`, `RetroactiveCorrectionRequested`); nothing in Backend, Infrastructure, RuleEngine, Orchestrator, `frontend`, `docs`, `docker` or `tools`.
- **Brief contradiction:** the census's `SameCodeRowStarts` never matched (the member is `SameAgreementCodeRowStarts`); W3-2's grant was read as every line the removals stopped compiling, beyond contract 10's list. TASK-15070-T audits it.
- **Found, for the merge (the Orchestrator's):** `BoundaryCause.cs:107-108` and `RetroactiveCorrectionRequestedAuditMapper.cs:24-25` (remarks now false); ADR-016 D4, D10 and inventory row 6, and ADR-034's D4 note and amendment item 2 (docs now false). **To TASK-15071:** the reopen hook's remark (`ApprovalEndpoints.cs:2177-2186`; `w3-carry.md`).

**R-D95, TASK-15070-T's dispatch ruling** (`rulings/d95.md`), appended with R-D88. It adds one binding step from the TASK-15073-T lesson: **every Docker class it edits or that TASK-15070 expects red runs on a local PostgreSQL 16 cluster before Step 5a.** **TASK-15070-T dispatched** (`test-qa`) in TASK-15070's worktree at `bcf9deca`.

**TASK-15070-T returned** (`test-qa`, Sonnet 5.5). Commits `a2727e0b` and `a0d70563` (the red-condition wording only) on TASK-15070's branch: `tests` 45 files (+1,200 / −1,684 against `bcf9deca`); nothing outside `tests`. Report: `.claude/plans/s150/reports/TASK-15070-T-report.md`.
- **In plain words:** the tests now say what payroll does after the week-based settlement retired. A month that opens mid-week calculates even when the previous month is only employee-approved. A previous month that is employed but never recorded is still refused. A Wednesday agreement change is paid in two parts, each under its own agreement (September 2026: 11 days × 7.40 = 81.40 h per part). A correction names the next month only when the closing changed and that month was exported. The export no longer waits on the previous month's approval row. A manifest frozen before this change replays to the same pay lines and closing as a fresh run. Stored results that still carry `normPeriodWeeks` read cleanly.
- **New facts:** `PayrollF1RetiredTests` (1a, 1b), `CalculationResultRetiredMemberTests`, Do 7's re-pin at service and host level (W3-11), the W3-8 replay fact, SP2 (the real engine, HK→AC on Wednesday 16 September), H12a / H12b / H13 (the correction's next-month naming). **Re-pinned or renamed** on the period's own days: 13 Docker facts and 17 Unit facts, each labelled `// S150 TASK-15070:`. **Retired, each with its reason:** H4, H6–H10 and H14, RP2, IB3 (replaced by SP2), one Unit piece-coverage fact, and the file `MidWeekAgreementCheckSameCodeTests`; their subjects are gone or covered by the new facts.
- **The recorder race** (CI-M2's flake, `w3-carry.md`): `PayrollSegmentRequestWithoutConfigTests.RecordingHandler` records into a `ConcurrentQueue`; 13 other recording handlers were already locked; one logger list is argued, not proven, safe.
- **Local PostgreSQL 16 evidence (R-D95, binding):** 356 / 356 green at the tip over the `Regression.Payroll` and `Regression.Segmentation` namespaces plus two seeder classes; on `0bd46dfa` the unedited payroll namespace was 304 / 304, and with the old expectations at the tip 23 facts were red, all from TASK-15070. 16 of the 35 host-level F facts were observed red on the base. The shim was never committed; the cluster is deleted.
- **Mutations (task-local):** L-1 (the hours read at the period start), L-2 (the mid-week opening refused again), L-3 (replay drops a piece before the period), L-4 (the Sunday test restored), L-5 (`NormPeriodWeeks` brought back), L-6 (Do 7 restored as a `FOR SHARE`): each fails its named facts.
- **Gate:** build 0 / 145; Unit **2566 / 2566**; DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty.
- **Brief contradictions:** Do 7's service-level fact is R, not F (only the host set `PriorMonthToRecheck`), so the host twin carries the F evidence; the `PRIOR_MONTH_REOPENED` hits are in `ReopenFlagsNextMonthTests` and `SkemaCellClearPayrollTests` (TASK-15071-T's), not `PriorMonthExportRaceTests`.
- **Checked by the Orchestrator:** `git diff --stat bcf9deca a0d70563 -- src docker tools frontend docs` is empty; `git diff --check` clean; no shim file in the diff.

**Step 5a, cycle 1, dispatched** on the stack's tip `a0d70563` (detached worktree `.claude/worktrees/r15070`; diff `0bd46dfa..a0d70563`, 86 files): 5α (`constraint-validator`), Fable (`reviewer`, the whole stack) and Codex (payroll export / retroactive corrections; `codex-15070-5a-c1-prompt.txt` in this session's scratchpad).

**Step 5a, cycle 1, on `a0d70563`: Fable APPROVED-WITH-WARNINGS, Codex APPROVED; 5α PASS-WITH-FLAGS** (`.claude/reviews/S150-TASK-15070-5a-fable-c1.raw.md`, `…-codex-c1.raw.md`; `.claude/plans/s150/reports/S150-TASK-15070-stack-5alpha.md`).
- **In plain words:** neither lens found anything wrong in what payroll now pays, exports, chains or corrects. The export takes one row lock fewer and keeps a consistent lock order; no event changed shape. The two warnings are about test comments: the new test file still spells the retired refusal's name, which the wave's retirement search would stop on, and two older tests describe a protection (a "context piece") that no longer exists, while the property is pinned elsewhere.
- **5α's two flags** are TASK-15070's declared W3-2 deletions (the comment lines describing removed arguments; two facts that lost a removed member's assertion, both rewritten by TASK-15070-T). Ratified.
- **R-5a-177** (`rulings/r5a177.md`): fix cycle 1 to TASK-15070-T on the same branch: the retired names out of the new file's remarks (W3-12); WP6 and WP7's red conditions restated; a census of the stale "context day / opening week" remarks in the payroll and segmentation tests (Fable's list, widened by the Orchestrator's own read: `PayrollHostRecalcBlockedTests`, `SplitMonthPayrollTests`, `TransferPayrollBoundaryTests`, `EmploymentWindowLiveRulesetTests`, `SplitMonthPcsTests`); two small items; the replay fact asserts the 30 September entry is sent, if it can reach the request; the report's per-line audit and recorder census completed.
- **Not acted on:** Fable NOTE 1 (the next-month hint and a night shift into the 1st) is answered by the W3 trace: no route stores clock times, so nothing can cross; recorded in `w3-carry.md` as a limit to re-read if a clock-time writer returns. Fable NOTE 5 (a misdescribed contradiction) is recorded only. Codex's NOTE (CI parity of the lock facts) is CI-W3's (AC-3.4).
- **Added to the merge items:** `PlanInputs.cs:223` and ADR-040 `:309` (Fable NOTE 4). **Carried** (`w3-carry.md`): `ApprovalEndpoints.cs:2190` widens TASK-15071's reopen-hook range; `BackdateWorklistResidualDerivationTests.cs:127` to TASK-15071-T.
- **TASK-15070-T resumed** with the fix list.

**TASK-15070-T's fix cycle 1 returned** (`1fa506e7`, `tests` only, 14 files +75 / −67; report `.claude/plans/s150/reports/TASK-15070-T-fix-c1-report.md`).
- **Built:** the new file's remarks no longer spell the retired names (the ruling's `git grep` prints nothing in `tests`); WP6 and WP7 say what they pin and name `SplitMonthHostTests.cs:164` as the per-piece pin; the "context day / opening week" census went from 89 hits to 62, the rest history or wording in files this stack did not edit; `SplitMonthPcsTests`' hours reader starts on 1 March (nothing read the earlier rows).
- **Two assertions added, both argued, not run under a mutation:** `TransferPayrollBoundaryTests`' one July piece carries STY02's `orgId`; the W3-8 replay fact asserts that a fresh calculation sends no entry before 1 October and that the replay sends the 30 September 9.00 h entry as recorded.
- **The report's two gaps filled:** R-D95's per-line `[V]`/`[A]` audit (each line's fact keeps a subject or was re-pinned or retired, with where) and the recorder census (four of the six handlers are stubs, two are locked).
- **Local PostgreSQL 16:** the seven edited Docker classes, 43 / 43 green. **Gate:** Unit 2566, DemoSeed 203, Regression non-Docker 220; the clean full build (0 / 145) ran before the last comment edits, and the final build was incremental (143 warnings, not comparable). The merge GATE runs a clean build.
- **Checked by the Orchestrator:** nothing outside `tests`; `git diff --check` clean; no shim file.

**Step 5a, cycle 2, dispatched** on `1fa506e7` (the review worktree moved there): Fable, Codex (`codex-15070-5a-c2-prompt.txt`) and 5α on the fix commit.

**Step 5a, cycle 2, on `1fa506e7`: Fable APPROVED-WITH-WARNINGS, Codex APPROVED-WITH-WARNINGS; 5α PASS-WITH-FLAGS** (`.claude/reviews/S150-TASK-15070-5a-fable-c2.raw.md`, `…-codex-c2.raw.md`; `.claude/plans/s150/reports/S150-TASK-15070-T-fix-c1-5alpha.md`).
- **In plain words:** both lenses confirm the fix moved no expected value and weakened no assertion. Every open finding is a test remark that still describes the retired weekly model or promises a protection that no longer exists. Fable found one listed line the fix missed (WP10) and six remarks claiming that S145's mutation MD-42 (the engine starts the month at the first piece payroll sends) is caught. Payroll no longer sends a piece before the month, so MD-42 changes nothing in those facts. Codex found two remarks that misdescribe what is sent.
- **5α's flag** (three assertions where the ruling said "at most two"; the replay pair is item 5's natural form, and each only adds a check): ratified.
- **R-5a-178** (`rulings/r5a178.md`): fix cycle 2 to TASK-15070-T. It covers WP10; the MD-42 claims; 28–30 September as September days; the flex-membership sentence; the replay asserting exactly one 30 September entry; what the STY02 assertion proves; three more files `bcf9deca` edited; five imprecise remarks; and a census that catches line-split phrases, counted like for like. The gate needs a clean build after the last edit.
- **Added to the merge items:** ADR-039 `:128-131` (the hours read's window; Fable NOTE 3).
- **TASK-15070-T resumed** with the fix list. Cycle 3 of 5 follows.

**TASK-15070-T's fix cycle 2 returned** (`978cd45e`, `tests` only, 9 files +48 / −44; report `.claude/plans/s150/reports/TASK-15070-T-fix-c2-report.md`).
- **Built:** WP10's remark; every MD-42 claim withdrawn, each remark saying what its fact pins now (payroll sends nothing before the month), with TASK-15073-T's fact 1h as the engine half and the replay fact as an argued payroll-level candidate; 28–30 September described as September days October never sends; the membership sentence names `OnFlexSchemeDayAfter`; the STY02 remark says it proves the frozen `orgId` only; the three stack-edited files and five imprecise remarks made true, plus two "context week is piece 0" claims in `MembershipRecheckTests` beyond the list.
- **One assertion tightened:** the replay request's entries before 1 October equal exactly `[(30 September, 9.00)]` (was `Contains`); green on the local cluster (20 / 20 over the three edited Docker classes); argued, not run under a mutation.
- **Census, like for like:** 177 lines before, 169 after, over the four directories with the wider pattern; the remaining hits in the stack-edited files read as history, true, or an identifier.
- **Cycle 1's two report statements corrected** (`InMemoryRecordedHoursReader` ignores date bounds; `SinglePlanEvaluationMergerTests` was edited by `bcf9deca`).
- **Gate:** a clean `--no-incremental` build after the last edit, 0 errors / 145 warnings; Unit 2566; DemoSeed 203; Regression non-Docker 220. **Checked by the Orchestrator:** nothing outside `tests`; `git diff --check` clean.

**Step 5a, cycle 3, dispatched** on `978cd45e`: Fable, Codex (`codex-15070-5a-c3-prompt.txt`) and 5α on the fix commit.

**Step 5a, cycle 3, on `978cd45e`: Fable APPROVED, Codex APPROVED; 5α PASS-WITH-FLAGS** (`.claude/reviews/S150-TASK-15070-5a-fable-c3.raw.md`, `…-codex-c3.raw.md`; `.claude/plans/s150/reports/S150-TASK-15070-T-fix-c2-5alpha.md`). Step 5a closed at cycle 3 of 5.
- **5α's flag** (that one 30 September row is seeded, and the local run, are not visible in a diff): checked by the Orchestrator. The fact seeds weekdays from Wednesday 30 September with 9.00 h on that day (`WeeklyPayrollTests.cs:520`); the local run is in the fix report (20 / 20).
- **Fable's four NOTEs:** NOTE 1, a fix-report sentence that overstates which remarks name both pins (WP8 and WP10 name both, RE1 names fact 1h, the header, WP9 and RE3 name neither; item 2 is met), recorded here. NOTEs 2–4 (WP8's "below" should be "above"; an unclosed parenthesis in `SplitMonthPayrollTests`; C-W2's gloss) are fixed in the merge commit, three comment lines.

**The TASK-15070 stack merged** (`afff4e98`, `--no-ff`, master `595e73e6` + `978cd45e`).
- **In plain words:** payroll no longer settles pay one Monday-to-Sunday week at a time. A month is calculated on its own days. It still reads the day before, so a night shift into the 1st counts once. A month with an agreement change on any day is paid part by part. No month waits for the previous month's approval, and the export no longer locks that month's approval row. A correction names the next month only when it changed the balance that month opened at. The flex ledger's own order still holds: after the ledger start, an employed previous month with no record is refused. No pay figure for a month that opens on a Monday moves.
- **The merge items, in the merge commit:**
  - three `src` remarks: `BoundaryCause.cs` (the week check is gone), the correction audit mapper (the next period comes from the closing test only), `PlanInputs.cs` (a context piece exists only in a manifest stored before this merge);
  - dated notes in ADR-016 (D4, D10 in three places, inventory row 6), ADR-034 (the export's lock order, the S145 cross-reference, amendment item 2), ADR-039 (the hours read's window), ADR-040 (replay's frozen pieces) and ADR-043 (the Q7 (b) row narrowed to its Sunday trigger, O-8);
  - the audit catalog's `RetroactiveCorrectionRequested` row (the next-period keys keep their shape and narrow their meaning; item 11);
  - **HRP-024 retired**, HRP-003's notes (the week check's 422 and items (2) and (3) no longer hold; item (1) narrows), **QUAL-213 closed as obsolete** (O-8);
  - three test remarks (Fable c3 NOTEs 2–4).
  - `check_docs`: all hard checks pass.
- **GATE on `afff4e98`** (one background script, 17:56–17:57, clean build): build 0 errors / 145 warnings (CA2100 at 114, the cap); Unit **2566**; DemoSeed 203; Regression non-Docker 220. Unit is 3 fewer than `fd836574`'s 2569: TASK-15070 deleted three facts whole under W3-2, because the removed member was their only subject; TASK-15070-T's retirements, folds and new rows net to zero (2566 at both tips).
- **GOLDEN-CHECK against `595e73e6`:** nothing moved.
- **RETIRE-CHECK (W3-12's per-GATE rule):** 485 lines in 90 files, against 565 in 108 before the merge. No file's count rose. 19 files are cleared, all the stack's. One new file, `CalculationResultRetiredMemberTests.cs`, is the allow-list's entry 2. `PriorMonthNotApproved`, `prior-month-not-approved` and `agreement-change-mid-week` have 0 hits. Every remaining file is the census's for a later W3 task or an allow-list entry. One hit sits in a file this stack edited: `SplitMonthPcsTests.cs:75`, a stub engine row that still sends `normPeriodWeeks = 5`. The census gives the term's test hits to TASK-15072-T, and it is carried there by name (`w3-carry.md`).
- **The two windows, from this merge to TASK-15071's** (the brief's "For the Orchestrator" item 3, recorded as R-D53 Ruling 3 recorded its own):
  - **(a)** HR's worklist still blocks a month with an agreement change dated inside a week as `QUAL-209`, while payroll now pays such a month. HR may be told to handle by hand a month payroll would pay. No money moves.
  - **(b)** The reopen hook still writes `PRIOR_MONTH_REOPENED` rows, while the export no longer locks the previous month's approval row (Do 7 gone). A reopen of M and the export of M+1 can both commit with no row. That row's subject, a week M+1 paid for M's days, has not existed since W2b (R-D47).
  - Both close at TASK-15071's merge; no CI run falls in between.
- **Worktrees removed** (TASK-15070's and the review worktree); branch `worktree-agent-aee03c6af31aaf26b` deleted.
- **CI-pending:** the stack's Docker facts run in CI-W3 (AC-3.4), all green locally on PostgreSQL 16.

**R-D96, TASK-15071's dispatch ruling** (`rulings/d96.md`), appended with R-D88 to `.claude/plans/s150/TASK-15071.md`. The test grants are W3-2's, the comment grants W3-4's, and QUAL-BF-007 is narrowed, not closed (W3-5). The `QUAL-209` id and its week test go; the block mechanism stays (W3-18; OQ-W3-1 = (b) moves its removal to TASK-15092, R-D91), and the report gives its census for that brief. Carries: the reopen hook's remark (`ApprovalEndpoints.cs:2177-2190`), `AgreementConfigRepository.cs:734`, `EmploymentDateEndpoints.cs:970`. Baselines: `afff4e98`'s GATE. Step 5a: 5α, Fable, Codex (schema; retroactive corrections).

**TASK-15071 dispatched** (`backend-infrastructure`, its own worktree, from master after this commit): F1 leaves HR's worklist. Every exported-month reach returns to the change's own dates; `PRIOR_MONTH_REOPENED` and its reopen hook retire; the `QUAL-209` block id and its week test go; the Monday rule leaves the three central fields. Its merge closes the two windows recorded at `afff4e98`.

**TASK-15071 returned** (`backend-infrastructure`, Opus 5.5). Commit `952174d9` on `worktree-agent-aedc89624cee97f77`: 8 files (+91 / −409), the tests part deletions only. Report: `.claude/plans/s150/reports/TASK-15071-report.md`.
- **In plain words:** HR's follow-up list no longer follows the weekly settlement. A backdated change lists exactly the exported months its own dates fall in. A change on Tuesday 29 September 2026 bounded at 1 October now lists September only, where it used to list September and October. A reopen writes no row (`PRIOR_MONTH_REOPENED` and its hook retire). No row is blocked as `QUAL-209`. The central `HasOvertime`, `HasMerarbejde` and `NormModel` may change on any day, while the weekly norm keeps its Monday rule until ADR-043 item 18 is ruled (`shortcut(QUAL-BF-007)` narrowed, W3-5). The block mechanism stays, empty, for TASK-15092 (R-D91); the report gives its census (55 hits plus related members).
- **The reopen and R-5a-94's class:** the reopen no longer writes a worklist row, so it takes no key-share lock on the person's `users` row. The reopen / users-PUT pair leaves the rare-deadlock class; the owner's open question keeps its other members.
- **Gate:** build 0 / 145; Unit 2536 / 2551 (15 red by design; 15 cases deleted under W3-2); DemoSeed 203; Regression non-Docker 220; lock census 23 / 3; GOLDEN-CHECK empty; `WeeklyContext` gone from `src/Infrastructure` and `src/Backend`.
- **Scope, checked by the Orchestrator:** the six `src` files of its row and grants, `BackdateWorklistRowCreated.cs` (remarks), and W3-2 deletions in one test file; `git diff --check` clean. **Declared deviation:** the hook's injected `worklistRepo` parameter at `ApprovalEndpoints.cs:1889-1890` is also removed (it existed only for the hook).
- **Brief contradictions:** the test census missed `ConfigPublishHandOffTests.cs`; W3-22's "reopen-row assertions in the two shared files" are in `ReopenFlagsNextMonthTests` and `SkemaCellClearPayrollTests`. Both are ruled in R-D97.
- **For the merge (the Orchestrator's):** `BackdateWorklistResponses.cs:48-49` (rows resolved before W3 may carry `QUAL-209`); the registers per O-8 (HRP-001b retires; QUAL-209, -210, -212 close; QUAL-BF-007's row reworded; HRP-001's and HRP-003's R5(a) sentences).

**R-D97, TASK-15071-T's dispatch ruling** (`rulings/d97.md`), appended with R-D88. It covers:
- the two contradictions;
- the block mechanism's facts: a fact whose only subject is the block retires, listed for TASK-15092-T; any other is re-pinned on an unblocked row;
- no fact may stay green on a premise that is gone;
- the binding local PostgreSQL run of every Docker class edited or predicted red, `PayInputsLockCensusTests` included.

**TASK-15071-T dispatched** (`test-qa`) in TASK-15071's worktree at `952174d9`.

**TASK-15071-T returned** (`test-qa`, Sonnet 5.5). Commit `a6b55408` on `worktree-agent-aedc89624cee97f77`, on `952174d9`: 12 test files (+546 / −900). Report: `.claude/plans/s150/reports/TASK-15071-T-report.md`.
- **In plain words:** the tests now say what HR's follow-up list does after TASK-15071. A change lists only the exported months its own dates fall in, a reopen lists nothing, and no row is blocked. The weekly norm keeps its Monday rule; the other three central fields may change on any weekday. Each clause of AC-3.5 is named against its facts.
- **Retired, each with its reason:**
  - the facts whose only subject was the block (listed with master lines for TASK-15092-T);
  - the guards of the week rule, which no mutation could turn red;
  - the four W3-2 deletions, audited: none kept a subject.
  - Facts with another subject (the typed row, If-Match, the role checks, the append) were re-pinned on an unblocked row.
- **Local PostgreSQL 16 evidence:** 15 Docker classes, 122 facts, all green at the tip, `PayInputsLockCensusTests` (34) among them. On `f31d9397` with the new tests: 15 Unit and 19 Docker facts red, each for its named reason. Task-local mutations `L-1` and `L-3` to `L-6` reddened their facts.
- **Gate:** build 0 / 145; Unit 2548 (2551 − 3); DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty.
- **Scope, checked by the Orchestrator:** `tests` only; `git diff --check` clean; no shim.
- **Its open points:** the July-only start date (the brief said July is listed, the code lists nothing) and the class name `ReopenFlagsNextMonthTests`. Both are ruled in R-5a-179.

**Step 5a, cycle 1, dispatched** on `a6b55408` (review worktree `.claude/worktrees/r15071`): Fable, Codex (`codex-15071-5a-c1-prompt.txt`: schema; retroactive corrections) and 5α on the union diff `f31d9397..a6b55408`.

**Step 5a, cycle 1: Fable APPROVED-WITH-WARNINGS, Codex APPROVED-WITH-WARNINGS; 5α PASS-WITH-FLAGS** (`.claude/reviews/S150-TASK-15071-5a-fable-c1.raw.md`, `…-codex-c1.raw.md`; `.claude/plans/s150/reports/S150-TASK-15071-stack-5alpha.md`).
- **In plain words:** neither lens found a wrong result. Both confirm the reach as built, the reopen, the empty block and the Monday list, and that both windows recorded at `afff4e98` are closed.
  - The two warnings that matter come from one premise that was wrong, in R-D97 and TASK-15071's report: "an exported October over an unexported September cannot be reached". It can. A person's first paid month opens at 0 as the ledger start, whatever the month before holds. So one fact was moved off a real scenario, and two test remarks state a false rule.
  - The reopen is still right not to write a row: that month opened at 0 and is never re-derived.
- **Codex's other warning:** a mid-week `NormModel` publish and the Orchestrator's weekly pipeline. **Not changed:** the pipeline evaluates with the compiled configuration, not the published one (QUAL-262), so the Monday rule never protected it. Fable's check 3 says the same.
- **5α's flags:** (1) whole facts deleted under W3-2 and (2) a comment reflow beside arm 3: ratified. (3) A possibly unused `using`: the Orchestrator checked it, and it is still used (`CopenhagenBusinessDate`).
- **R-5a-179** (`rulings/r5a179.md`): fix cycle 1 to TASK-15071-T. Six items:
  - the reopen's reachable state restored (October as the ledger-start month), with both docstrings corrected;
  - two remarks in `WorklistResidualBlockTests`;
  - the July-only start date, ruled "nothing listed", with its fact added;
  - `ReopenFlagsNextMonthTests` renamed `ReopenWritesNoWorklistRowTests`;
  - one assertion made unconditional;
  - two remarks in `LocalProfileActivationKeyTests` (left over from TASK-15070).
  - The night-shift read stays a recorded limit.
  - **Carried to TASK-15092-T:** the dead `if (blocked)` branch and retired mutation ids in `BackdateWorklistDerivationTests`, and a unit fact for a stored trigger of an unknown kind.
  - **Added to the merge items:** `AppliesFromValidation.cs:15`; the plan's ledger row for the rename; HRP-001's sentence that a change in M reaches M+1 only through M's recalculation; `ROADMAP.md:576`; ADR-040 `:245-246`; `danish-agreements.md:92`, `:113`; ADR-034 `:152`.
- **TASK-15071-T resumed** with the fix list. Cycle 2 of 5 follows.

**The `planner` dispatched for the last four W3 briefs** (TASK-15092, -T, 15093, -T; R-D91, R-D92, R-D93). Request: `scratchpad/planner-w3c-request.md`.
- **Sources:** TASK-15071's census of the block mechanism and TASK-15071-T's list of retired block facts.
- **Where it reads:** the worklist files at `a6b55408`, everything else at master.
- **Check:** the 71 existing briefs must stay byte-identical, verified against a hash list.

**TASK-15071-T's fix cycle 1 returned** (`6ecf5c88`, `tests` only, 5 files +84 / −46; report `.claude/plans/s150/reports/TASK-15071-T-fix-c1-report.md`).
- **Built:**
  - Both reopen facts seed October as a ledger-start record: the state the product reaches when October is a person's first paid month. Their docstrings now say why no row is needed.
  - The July-only start date has its fact (F).
  - `ReopenFlagsNextMonthTests` is renamed `ReopenWritesNoWorklistRowTests`.
  - One assertion is unconditional, and the remarks are corrected.
- **Local PostgreSQL 16:** 28 / 28 green at the tip over the five touched classes; 5 red on `f31d9397`, each for its named reason.
- **Gate:** a clean build, 0 / 145; Unit 2548; DemoSeed 203; Regression non-Docker 220.
- **Checked by the Orchestrator:** nothing outside `tests`; `git diff --check` clean; nothing listens on 55660, and only the owner's own service runs (5432).

**Step 5a, cycle 2, on `6ecf5c88`: Fable APPROVED-WITH-WARNINGS, Codex APPROVED-WITH-WARNINGS; 5α PASS-WITH-FLAGS** (`.claude/reviews/S150-TASK-15071-5a-fable-c2.raw.md`, `…-codex-c2.raw.md`; `.claude/plans/s150/reports/S150-TASK-15071-T-fix-c1-5alpha.md`).
- **In plain words:** both lenses confirm the cycle-1 findings are closed, the new seeds are valid ledger records, and nothing moved that should not. Codex accepts the reason its cycle-1 warning about the weekly pipeline was not acted on.
- **What is left:**
  - Codex: the reopen facts compare October's record only from after the reopen, and without its balance columns. The July-only fact does not check the stored date.
  - Fable: two test explanations in `LocalProfileActivationKeyTests` still send the reader to the retired week check, a few lines below the sentences the fix corrected.
- **5α's flag** (November seeded `CHAINED` in the reopen fact): ratified, since it is the state the product writes.
- **R-5a-180** (`rulings/r5a180.md`): fix cycle 2 to TASK-15071-T.
  - The exported months' whole records are snapshotted before the reopen.
  - The July-only fact checks the stored date, the event's dates and the weekday.
  - Three remarks in `LocalProfileActivationKeyTests` and two small ones elsewhere are fixed.
  - **Added to the merge items:** QUAL-201's "bounded as before" sentence and QUAL-213's file cell, both naming the retired reopen row.
- **TASK-15071-T resumed.** Cycle 3 of 5 follows.

**TASK-15071-T's fix cycle 2 returned** (`aead15db`, `tests` only, 5 files +50 / −14; report `.claude/plans/s150/reports/TASK-15071-T-fix-c2-report.md`).
- **Built:**
  - The exported months' records are snapshotted before the reopen and compared after the reopen and after the clear.
  - The July-only fact checks the stored date, the event's dates and the weekday.
  - The remarks are corrected.
- **Local PostgreSQL 16:** 28 / 28 green at the tip; the same 5 red on `f31d9397`.
- **Gate:** a clean build, 0 / 145; Unit 2548; DemoSeed 203; Regression non-Docker 220.
- **Checked by the Orchestrator:** nothing outside `tests`; `git diff --check` clean; nothing on 55660.

**Step 5a, cycle 3, on `aead15db`: Fable APPROVED-WITH-WARNINGS, Codex APPROVED-WITH-WARNINGS; 5α PASS** (`.claude/reviews/S150-TASK-15071-5a-fable-c3.raw.md`, `…-codex-c3.raw.md`; `.claude/plans/s150/reports/S150-TASK-15071-T-fix-c2-5alpha.md`).
- **In plain words:** the July-only fact now stands alone, and every remark item is closed.
- **The gap both lenses found:** the "whole record" the reopen tests compare is 14 of the record's 22 columns. A reopen that stamped an exit or breach figure on the sent October would pass unnoticed. No product path does that today, but a test should not claim more than it proves.
- **Fable also read the merge script:** all 21 replacements are true and match once. It found three document sentences the script missed:
  - ADR-034's "bounded as before" sentence;
  - ROADMAP's "one case stays manual";
  - `danish-agreements.md`'s "until wave 3 retires them".
- **R-5a-181** (`rulings/r5a181.md`): fix cycle 3 to TASK-15071-T.
  - The snapshot reads the whole row (`to_jsonb`), proven once by a task-local mutation.
  - Two remarks are corrected.
  - **The merge script gains four replacements and one wording fix** ("never refused as blocked"): 25 edits in 10 files, dry-run clean.
- **TASK-15071-T resumed.** Cycle 4 of 5 follows.

**The four last W3 briefs drafted** (`planner`, Opus 5.5): `TASK-15092.md` (718 lines), `TASK-15092-T.md` (530), `TASK-15093.md` (532) and `TASK-15093-T.md` (414). The report is `.claude/plans/s150/reports/W3c-briefs-planner-report.md`. All 71 earlier briefs are byte-identical (`sha256sum -c`, 71 OK).
- **In plain words:**
  - TASK-15092 removes HR's empty "recalculation blocked" machinery: the field on the screen's data, the resolve route's 409, the stored column and its CHECK. The data is reseeded, not migrated.
  - TASK-15093 removes the engine's absence arithmetic that credits stored hours unbounded. Its last caller, the weekly pipeline, goes with TASK-15074. Payroll always sends configuration and worked hours, so no payslip moves.
- **What the planner found:**
  - **A red test the TASK-15071 stack missed:** `TransferHandOffTests.cs:83` still asserts that a mid-week agreement change blocks. The class was neither in TASK-15071's census nor run. **Added to TASK-15071-T's running fix cycle 3** (R-5a-181's addendum). The Orchestrator checked the other Docker classes with a block-word hit; none needs a change.
  - **The ledger's search pattern misses part of the mechanism:** 55 lines against 83 with a wider pattern. One of the misses is the resolve event's `BlockedBy` member.
  - **AC-3.7's "no blocked refusal" already holds through HTTP since TASK-15071.** The planner drafted one fact that fails today and one proven by a mutation.
  - **"The dozen older tests" are 11** (22 cases), plus 6 call sites of two unused stored-hours sums.
- **Six points need a ruling**, each with a lean:
  - remove the event member;
  - delete the two unused sums;
  - a remark grant on the absence route;
  - W3-2's reading for TASK-15093;
  - the transfer test (already ruled);
  - AC-3.7's kind.
- **Dispatched:** the `adjudicator` (Fable), with the request `scratchpad/adj-w3c-body.md`. Its adjudication is saved as `.claude/reviews/S150-W3c-adjudication.md`.

**TASK-15071-T's fix cycle 3 returned** (`498a1b44`, `tests` only, 5 files +22 / −26; report `.claude/plans/s150/reports/TASK-15071-T-fix-c3-report.md`).
- **Built:**
  - Both reopen facts now compare the export record's whole row (`to_jsonb`, every column and NULL). A task-local mutation of a previously unread column (`flex_minus_cap_breach_hours`) turned both red, and was reverted.
  - `TransferHandOffTests`' control is retired, with both kinds asserted null.
  - The remarks are corrected.
- **Local PostgreSQL 16:** the three classes green at the tip, red under the mutation and on `f31d9397`.
- **Gate:** a clean build, 0 / 145; Unit 2548; DemoSeed 203; Regression non-Docker 220.
- **Checked by the Orchestrator:** nothing outside `tests`; `git diff --check` clean; no mutation marker left; nothing on 55660.

**Step 5a, cycle 4, on `498a1b44`: Fable APPROVED, Codex APPROVED; 5α PASS** (`.claude/reviews/S150-TASK-15071-5a-fable-c4.raw.md`, `…-codex-c4.raw.md`; `.claude/plans/s150/reports/S150-TASK-15071-T-fix-c3-5alpha.md`). Step 5a closed at cycle 4 of 5.
- **Codex:** no finding. The snapshot is scoped and ordered deterministically, no product write touches the records on a reopen or a clear, and the transfer fact keeps its subject.
- **Fable's two NOTEs:**
  - NOTE 1: two class-level remarks still said the Docker classes never ran locally. Fixed in the merge commit, two comment lines.
  - NOTE 2: the transfer fact checks the block by calling the function, not by reading the row. Carried to TASK-15092-T in `w3-carry.md`.
- **Recorded:** Fable's c4 message lost its `reviewed-by-model` line in extraction. The subagent transcript shows `claude-fable-5-2`, and the line is restored at the top of the raw file.

**The TASK-15071 stack merged** (`6a7a7b8c`, `--no-ff`, master `545a323a` + `498a1b44`).
- **In plain words:** HR's follow-up list no longer follows the weekly settlement.
  - A backdated change lists exactly the exported months its own dates fall in.
  - Reopening a month lists nothing. The later month either opened at zero as the person's first paid month, or chained from a recorded month, which cannot be reopened.
  - No row is marked "recalculation blocked".
  - The central agreement's `HasOvertime`, `HasMerarbejde` and `NormModel` may change on any weekday; the weekly norm keeps its Monday rule until the expert question (ADR-043 item 18) is ruled.
  - **The two windows recorded at `afff4e98` are closed.**
- **The merge items, in the merge commit** (`scratchpad/merge15071-items.js`, 25 replacements in 10 files, checked line by line by Fable in cycles 3 and 4; plus 2 test remarks):
  - two `src` remarks: `BackdateWorklistResponses.cs` (a row resolved earlier may keep `QUAL-209`) and `AppliesFromValidation.cs` (the Monday is for the weekly norm);
  - the plan's TASK-15071-T row (the rename, R-5a-179);
  - **HRP-001** noted (the reach on the change's own dates; no blocked text; a change in M reaches M+1 only through M's recalculation), **HRP-001b retired**, **HRP-003** noted;
  - **QUAL-209, QUAL-210 and QUAL-212 closed as obsolete**, QUAL-201 and QUAL-213 noted, **QUAL-BF-007 narrowed** to the weekly norm;
  - dated notes in ADR-016, ADR-034 (two places), ADR-040, `ROADMAP.md` (two places) and `danish-agreements.md` (three places);
  - `check_docs`: all hard checks pass.
- **GATE on `6a7a7b8c`** (one background script, 20:24–20:25, clean build):
  - build 0 errors / 145 warnings;
  - Unit **2548**, DemoSeed 203, Regression non-Docker 220.
  - **The first Unit run had 1 red, a flake that predates this stack.** `PayrollFlexInputsRequestTests.DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall` asserts that the refusal message does not contain "2026". The message ends with the manifest's random id, and this run's id held "2026" (`…22026b73c200`). The odds are about 1 in 2,000 per case.
  - The re-run of Unit without a rebuild was 2548 / 2548.
  - Carried to TASK-15072-T (`w3-carry.md`): check the digits on the message without the id.
  - Unit is 18 fewer than `afff4e98`'s 2566: TASK-15071 deleted 15 cases under W3-2 (their member was their only subject), and TASK-15071-T's retirements and new facts net −3.
- **GOLDEN-CHECK against `545a323a`:** nothing moved.
- **RETIRE-CHECK (W3-12's per-GATE rule):** 432 lines in 82 files, against 485 in 90 before the merge.
  - 8 files are cleared, all of them the stack's.
  - No file is new, and no file's count changed.
  - Every remaining file keeps the attribution recorded at `afff4e98`: `WeeklyContext` to TASK-15076, the worklist screen's `PRIOR_MONTH_REOPENED` label to TASK-15075, the week-based fields to TASK-15072 and -T, and the allow-list entries.
- **Worktrees removed** (TASK-15071's and the review worktree); branch `worktree-agent-aedc89624cee97f77` deleted.
- **CI-pending:** the stack's Docker facts run in CI-W3 (AC-3.5), all green locally on PostgreSQL 16.

**The W3c adjudication: RULED, no owner question** (`adjudicator`, Fable 5.2, against `7a93122d`; `.claude/reviews/S150-W3c-adjudication.md`). It is adopted whole as **R-D98** (`rulings/d98.md`, pasted in full, because the review file is gitignored).
- **In plain words:** the four briefs are sound. All six of the planner's leans are upheld, three of them amended.
  - The resolve event's "blocked by" list is removed too, with a test that old events still read (W3c-1).
  - The two unused stored-hours sums go with the uncapped absence function (W3c-2).
  - Every absence test TASK-15093 deletes comes back under its own name, each with a case where the day's bound cuts the hours (W3c-4, W3c-15).
  - "No blocked refusal" is pinned by one fact that fails today, one proven by a mutation, and one Unit fact (W3c-6).
  - The Global-Admin gate for recalculating an exported month is a named, non-retirable part of AC-3.7 (W3c-10).
  - A stored trigger of an unknown kind still reads and resolves: the pin carried by R-5a-179 (W3c-9).
  - TASK-15075 removes the blocked notice and everything behind it, with two more grants (W3c-12).
  - Two "nothing left" searches are added: BLOCK-CHECK at the field stack, and one for the absence sums (W3c-14).
  - **No payslip moves:** the absence route's only callers are payroll, which always sends both inputs, and the weekly pipeline, which TASK-15074 deletes first.
- **Told, not asked:**
  - the audit event loses its always-empty block list;
  - "Handled manually" stays;
  - the database column leaves the build script, not by a DROP statement;
  - the engine refuses an absence request without configuration in its sibling routes' words;
  - the follow-up screen loses the blocked notice, and nobody's buttons change.
- **The plan's "Final + 6"** (W3c-16, twelve amendments) is being applied by the `planner` as exact replacements.

**R-D99, TASK-15076's dispatch ruling** (`rulings/d99.md`), appended with R-D88 to `.claude/plans/s150/TASK-15076.md`.
- **The grep gate holds at master:** `WeeklyContext` is named only by its own file and its own tests. TASK-15073, TASK-15070 and TASK-15071 removed every other caller.
- **Three carries ruled.** They widen the task beyond the two deletions:
  - `DayNorm.ForDay` is deleted. It has no production caller, and it gives a public holiday the weekday's norm, the defect TASK-15073 removed. Its two `ForDay`-only facts retire, naming `MonthNormTests`' fact that already pins the weekend, holiday and weekday figures on the holiday-aware `MonthNorm.ForDay`.
  - The redundant guard in the core's `PieceIndexOn` is deleted, unless the agent's caller census finds a caller it still protects.
  - `ScreenParityTests`' past-tense remark stays.
- **Lenses:** 5α, Fable, and **Codex (legal rule logic)**. The plan's lens table has no Codex for TASK-15076, because it was planned as a pure deletion. The ruling adds edits to the engine's core and the calendar's norm helper, so the dual lens applies.
- **A known flake is named** for its Unit run: the "2026" in a random manifest id.

**TASK-15076 dispatched** (`rule-engine`, its own worktree, from master after this commit): `WeeklyContext` deleted last, with `DayNorm.ForDay` and the guard.

**The plan is at "Final + 6"** (W3c-16, R-D98).
- **The `planner` (Opus 5.5) applied the twelve amendments** as 17 exact replacements, each matched once and dry-run first:
  - the four ledger rows;
  - TASK-15075's two grants;
  - G1's second capture in W3 (P-5);
  - AC-3.7 and AC-3.8 widened;
  - `db-schema.md` regenerated by the Orchestrator;
  - the shared-file table;
  - BLOCK-CHECK in the merge checklist;
  - the revision row.
- **It reported six stale lines the amendments did not name.** The Orchestrator made them consistent under the same rulings, and the revision row says so:
  - G1 now moves in six tasks;
  - O-3's `db-schema.md` sentence;
  - BLOCK-CHECK on K and in the W3 wave row;
  - TASK-15093's search in the merge checklist;
  - "brief to be drafted" becomes "drafted, ruled R-D98";
  - 15092's contract-notes row gains the event's member.
- **One contradiction in the planner's brief to it:** the plan file is LF, not CRLF. Its script read the file's own line endings.
- `check_docs`: all hard checks pass.

**TASK-15076 returned** (`rule-engine`, Opus 5.5). Commits `2c537fba` and `3421c6e4` on `worktree-agent-a6aab46f7a23aa23f`: 6 files (+25 / −327). Report: `.claude/plans/s150/reports/TASK-15076-report.md`.
- **In plain words:** the old week calendar (`WeeklyContext`) is deleted with its tests, now that nothing calls it. The grep gate showed only its own two files before the deletion, and nothing after.
  - `DayNorm.ForDay`, which gave a weekday public holiday a full day's norm, is deleted. `MonthNorm.ForDay` is now the only per-date norm.
  - The engine's redundant "after the period's end" guard is deleted, because both callers bound the day first.
  - No payslip, golden or suite result changes beyond the 22 retired cases.
- **Gate:** build 0 / 145; Unit 2526 (2548 − 20 `WeeklyContextTests` cases − 2 `DayNormTests` facts); DemoSeed 203; Regression non-Docker 220; lock census 23 / 3; GOLDEN-CHECK empty.
- **Its own finding:** with the guard gone, one check alone keeps an entry dated after the month's last day out of the month's worked hours (`MonthlyTimelineCore.cs:515`). No test fails if it is removed (probe P1, observed).

**Step 5a, cycle 1, on `3421c6e4`** (review worktree `.claude/worktrees/r15076`): **Fable APPROVED-WITH-WARNINGS, Codex APPROVED-WITH-WARNINGS (legal rule logic); 5α PASS-WITH-FLAGS** (`.claude/reviews/S150-TASK-15076-5a-fable-c1.raw.md`, `…-codex-c1.raw.md`; `.claude/plans/s150/reports/S150-TASK-15076-5alpha.md`).
- **In plain words:** no engine or norm result changes, no caller of the deleted members remains, and every property the retired tests pinned is still pinned on `MonthNorm`.
  - **Both lenses raise the same gap.** The deletion turned a harmless edit into an undetected defect: a one-line change could now inflate a month's worked hours with every suite green.
  - **Codex corrects the report's scope:** absences are still bounded twice; only entries rely on the one check.
- **5α's flags:** the new remark on `PieceIndexOn` is accepted; `ScreenParityTests`' past-tense remark is left as history.
- **R-5a-182** (`rulings/r5a182.md`): fix cycle 1 to TASK-15076.
  - The entry-boundary fact is built now, shown red under P1.
  - Three remarks are made true.
  - **The year-9999 edge** (`InPeriodDays`' `AddDays`; it predates this task) joins the ROADMAP backlog item on a plausible date bound, as a note at the merge.
  - **Carried to TASK-15072-T:** the overtime-threshold wording and fact name in `DayNormTests`.
  - **The merge items:** ADR-002's amendment line; ADR-043's two cites.
- **TASK-15076 resumed.** Cycle 2 of 5 follows.

**TASK-15076's fix cycle 1 returned** (`53f37841`, 3 files +48 / −5; report `.claude/plans/s150/reports/TASK-15076-fix-c1-report.md`).
- **The entry-boundary fact** `Core_EntryAfterPeriodEnd_InACoveringPiece_IsNotCounted`: September 2026, a piece running to 4 October, and an entry on Thursday 1 October. The worked hours stay at 22 × 7.40 = 162.80.
  - Under P1 (removing the remaining bound) it is red: Expected 162,80, Actual 170,20. It is the only Unit fact P1 turns red.
- **Three remarks made true.** The report's scope is corrected: absences are bounded twice; only entries rely on the one check.
- **Gate:** a clean build, 0 / 145; Unit 2527; DemoSeed 203; Regression non-Docker 220.

**Step 5a, cycle 2, on `53f37841`: Fable APPROVED, Codex APPROVED; 5α PASS** (`.claude/reviews/S150-TASK-15076-5a-fable-c2.raw.md`, `…-codex-c2.raw.md`; `.claude/plans/s150/reports/S150-TASK-15076-fix-c1-5alpha.md`). Step 5a closed at cycle 2 of 5.
- **Fable's five NOTEs concern the Orchestrator's merge documents.** All are folded into the merge script:
  - ADR-043's citations re-anchored to the lines this fix shifted;
  - ADR-002's dated line naming the three sentences it replaces;
  - two ADR-043 lines pointing at deleted code;
  - the carry's line cites;
  - the ROADMAP note naming the engine's route, which a bound on admin writes would not reach.
- **Recorded:** Fable's c2 message lost its `reviewed-by-model` line in extraction. The subagent transcript shows `claude-fable-5-2`, and the line is restored.

**TASK-15076 merged** (`295cb04a`, `--no-ff`, master `8446a625` + `53f37841`).
- **In plain words:** the last piece of the old weekly settlement's calendar is gone. No code names `WeeklyContext`. The per-day norm that ignored public holidays is gone too, so a future caller cannot bring that bug back. One duplicate check in the engine is gone, and the check that remains now has a test.
- **The merge items** (`scratchpad/merge15076-items.js`, 6 replacements in 3 files):
  - ADR-002's S145 amendment gains a dated line;
  - ADR-043's `DayNorm` citations are re-anchored, and its retired `WeeklyContext` row is annotated;
  - the ROADMAP backlog item gains the engine loop's year-9999 edge.
  - `check_docs`: all hard checks pass.
- **GATE on `295cb04a`** (21:06–21:07, clean build): build 0 errors / 145 warnings; Unit **2527**; DemoSeed 203; Regression non-Docker 220. Unit is the stack's 2548 − 20 `WeeklyContextTests` cases − 2 retired `DayNormTests` facts + 1 new fact.
- **GOLDEN-CHECK against `8446a625`:** nothing moved.
- **RETIRE-CHECK:** 410 lines in 80 files, against 432 in 82. The two cleared files are `WeeklyContext.cs` and `WeeklyContextTests.cs`; no other count changed. `git grep -n -i "weeklycontext" -- src frontend/src docker tools tests` prints nothing.
- **Worktrees removed:** TASK-15076's and the review worktree. Branch deleted; only the main checkout remains.
- **The carry to TASK-15072-T** (`DayNormTests`' threshold wording) is re-anchored to `:24-26` and `:49`.

**R-D100, TASK-15072's dispatch ruling** (`rulings/d100.md`), appended with R-D88 and R-D98 to `.claude/plans/s150/TASK-15072.md`.
- **The field stack starts.** Five tasks build in turn on one branch (15072 → 15072-T → 15092 → 15092-T → REGEN → 15075). Step 5a runs once on the union, and the stack merges once.
- **The carries:**
  - The norm rule's seed name "Weekly Norm Check 37 Hours" becomes "Monthly Norm Check" in its six rows (reseed). Nothing reads the name.
  - TASK-15071's rewrite closes the false Monday-rule reason; TASK-15072 confirms it.

**TASK-15072 dispatched** (`backend-infrastructure`, its own worktree, from master after this commit). The week-based settings leave the code and `init.sql`: `NormPeriodWeeks`, `ValidNormPeriodWeeks` and the weekly overtime thresholds.

**TASK-15072 returned** (`backend-infrastructure`, Opus 5.5). Commit `57d851e8` on `worktree-agent-ab57b9dcce2c36a1a`, the field stack's branch: 32 files (+71 / −342). Report: `.claude/plans/s150/reports/TASK-15072-report.md`.
- **In plain words:** three settings that nothing read since pay became monthly are gone: the norm period in weeks and the two weekly overtime thresholds (37 h and 40 h). They leave the rule model, the built-in values, the database and its seeds, the repositories, the API and the validators.
  - AC's four built-in position overrides set only the 4-week period, so they are retired too. The override mechanism stays and can still change the weekly norm.
  - A request that still sends a removed setting is accepted, and the setting ignored.
  - The norm rule's seed name is now "Monthly Norm Check".
  - No payslip moves.
- **Local PostgreSQL evidence:** `init.sql` and the demo seed apply cleanly. The three columns are gone. Master's seed and the new one agree on all 44 remaining columns of the ten configs.
- **Gate:**
  - build 0 / 145;
  - Unit 2507 / 2515: 8 red by design (G1, G4, and four facts reading the emptied override table), all listed for TASK-15072-T; 12 cases deleted under W3-2;
  - DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty;
  - lock census 23 / 3.
- **Scope, checked by the Orchestrator:**
  - nothing under `frontend`, `docs`, `tools`, `src/Orchestrator`, `src/RuleEngine` or `src/Integrations`;
  - only `init.sql` under `docker`;
  - `git diff --check` clean.
- **Retirement search:** 212 lines in 54 files, from 410 in 80. The rest are TASK-15072-T's, TASK-15075's and the allow-list's.
- **For the Orchestrator at the stack's merge:**
  - the stale documents: `SYSTEM_TARGET.md:234-235`, `:254`; `ROADMAP.md:473`; the SEC-033 row; ADR-043 `:138`, `:248`;
  - `init.sql:168`'s "4 rules" comment, which is 5;
  - `db-schema.md` regenerated, and the REGEN.

**R-D101, TASK-15072-T's dispatch ruling** (`rulings/d101.md`), appended with R-D88 and R-D98 to `.claude/plans/s150/TASK-15072-T.md`.
- **The hollow facts:** none may stay green on a premise that is gone. Where a fact's subject is the override mechanism, it is re-pinned on an override the test creates itself, never on a seeded row.
- **AC-3.6's "exactly the three keys gone"** is read as follows: only G1's `SegmentManifestCreated` entries and G4's two entries move, and within them the key set loses exactly the three keys. Values may renumber, because of the golden factory's counter.
- **SEC-033's two facts** retire with their check.
- **Stale request bodies:** the removed members come out of them.
- **The carries:**
  - the `normPeriodWeeks` re-pins;
  - `SplitMonthPcsTests.cs:75`;
  - `DayNormTests`' threshold wording and the fact's rename;
  - the "2026" flake.
- **A binding local PostgreSQL run** of every Docker class edited or predicted red.

**TASK-15072-T dispatched** (`test-qa`) in the field stack's worktree at `57d851e8`.

**TASK-15072-T returned** (`test-qa`, Sonnet 5.5). Three commits on the field stack's branch: `bbd1bb93` (Unit), `c9497bb6` (Regression), `08d4f3d7` (a census date fix); 36 test files (+392 / −305). Report: `.claude/plans/s150/reports/TASK-15072-T-report.md`.
- **In plain words:** the tests that leaned on the three removed settings now pin what is left. The override mechanism is tested on overrides each test creates itself, with a distinct weekly norm (for example 32 against the base 37). The four former AC override keys are pinned to give no override. Facts that only checked a removed setting are retired with their reason. Ten deliberate code breaks (L-1 … L-10) each turn a named fact red.
- **Goldens (AC-3.6, R-D101's reading):** G1 moved one entry (`SegmentManifestCreated`) and G4 its two. A script compared the key sets: in each, exactly `normPeriodWeeks`, `overtimeThreshold50` and `overtimeThreshold100` are gone, and nothing is added. Values renumber because of the golden factory's counter, as ruled.
- **PIN-2** is set equality between the compiled and seeded override keys, both empty, proven red in each direction (L-8, L-9).
- **SEC-033's two norm-period facts retire:** the check went with its setting, and no other 400 path takes that body.
- **The "2026" flake is fixed:** the digit check reads the message with the manifest id removed; the exact-message assertion stays.
- **Allow-list entry 7 is empty:** the free-text key is renamed to a neutral made-up key (`sampleLocalKey`), as R-D88's W3-14 says.
- **Local PostgreSQL evidence** (port 55660, fresh database per fact): 35 Docker classes green at the tip, including PIN-2, the lock census (34/34; 23 exclusive / 3 shared) and the quota census (15/15).
  - The S118 contract pair fails against the committed spec and passes against a regenerated one (a probe, not committed). This clears at the REGEN.
  - `WageTypeMappingRegressionTests` and `SplitMonthPayrollTests` start their own container and are CI-pending.
  - The cluster is deleted, and nothing listens on 55660.
- **Gate:** build 0 / 145; Unit 2518 / 2518; DemoSeed 203; Regression non-Docker 220; RETIRE-CHECK: `src` allow-list entry 4 only, `tests` allow-list entries 1, 2, 3 and 6 only, `frontend/src` 18 files, all TASK-15075's.
- **Scope, checked by the Orchestrator:** `git diff --stat 57d851e8 HEAD -- . ':!tests'` is empty; `git diff --check` clean; GOLDEN-CHECK against `ed79cd99` lists only G1 (1 line) and G4 (2 lines); no shim committed; nothing on 55660.
- **Brief contradictions, all accepted.** In two places R-D101 paraphrased R-D88 wrongly, and the agent built R-D88's text, which governs:
  - W3-14 asks for a neutral made-up key, not a live one;
  - W3-20's last step is a Wednesday edit that leaves the weekly norm unchanged, accepted, not a Monday control. A Monday after that date would be in the future on the test's clock.

  The third: two facts the brief listed to re-pin had already been deleted whole by TASK-15072. One is re-created under a new name; the other is covered by the four-row `GetConfig` theory.
- **"Ignored members" fact:** not built (optional under R-D101), so the allow-list gains no entry.
- **Found, not fixed, read by the Orchestrator.** A deactivate or activate sent with no body defaults its date to today. For an override that sets the weekly norm, the Monday rule then refuses it on any other day.
  - This is S148's design (TASK-14818, QUAL-182, ADR-043 D12), not a W3 change.
  - The admin screen always sends an explicit date (`usePositionOverrides.ts:139-175`), so no user path hits it.
  - It follows QUAL-BF-007's Monday rule, which stays until ADR-043 item 18 is ruled. No action.
- **For the Orchestrator at the stack's merge:**
  - the SEC-033 register row: the norm-period-set check, the two retired facts and the "four seeded overrides" wording;
  - allow-list entry 7 struck;
  - the REGEN (the probe's spec diff is a 61-line pure deletion).
- **`init.sql:168`'s "4 rules x 3 agreements"** (the OK24 block seeds 5 × 3) is granted to TASK-15092, comment only (R-D102). It goes through the stack's Step 5a rather than an unreviewed merge edit.

**R-D102, TASK-15092's dispatch ruling** (`rulings/d102.md`), appended with R-D88 and R-D98 to `.claude/plans/s150/TASK-15092.md`.
- **Base:** `08d4f3d7`. Of TASK-15092's six `src` files, only `BackdateWorklistResponses.cs` changed since the brief's `a6b55408`: the TASK-15071 stack's merge-item sentence, which goes with `ResolutionBlockedBy`.
- **R-D98 governs:**
  - the event member goes, and its three files are granted (W3c-1);
  - the grant's boundary is what the build proves (W3c-4);
  - `TransferHandOffTests.cs:86-87` re-anchored (W3c-5);
  - the drafted proposals are upheld (W3c-8);
  - `init.sql` by its segment markers (W3c-11);
  - BLOCK-CHECK must print nothing in `src docker tools` after it (W3c-14).
- **The unknown-kind carry:** nothing TASK-15092 changes may refuse a stored trigger of an unknown kind. TASK-15092-T pins it (W3c-9).
- **The local cluster gains an upgrade leg** (W3c-8): the parent's `init.sql`, then the new one over it, must leave the three-column paired check, with the old column lingering unread.
- **Baselines at `08d4f3d7`:** build 0 / 145; Unit 2518; DemoSeed 203; Regression non-Docker 220; lock census 23 / 3.

**TASK-15092 dispatched** (`backend-infrastructure`) in the field stack's worktree at `08d4f3d7`.

**TASK-15092 returned** (`backend-infrastructure`, Opus 5.5). Commit `d2f6382b` on the field stack's branch: 15 files (+48 / −617), the test part deletions only. Report: `.claude/plans/s150/reports/TASK-15092-report.md`.
- **In plain words:** HR's follow-up list can no longer mark a month "recalculation blocked", because the mechanism is gone. Since TASK-15071 nothing could switch it on.
  - **Removed:** the block calculation; the resolve route's 409 that refused "recalculated"; the record of "what was blocking" on each resolved row, in the API answers, the resolve event and its audit row; and the database column.
  - **Unchanged:** which rows the list holds, the two "has it moved since" flags, the three verbs and who may use them (only a Global Admin may record *recalculated* or *handled manually* on an exported month), the version check, every resolution's event and audit row, and every lock.
- **The contract:** the trigger record has 12 members, the row 18, and the resolve answer 5. The Orchestrator checked all three lists against the source; they go into TASK-15092-T's reflection fact.
- **The database:**
  - The column is gone from the CREATE. The S144 segment's `ADD COLUMN` is removed. The pairing check is three columns in both places, which is exactly S138's original shape.
  - The S144 WHY comment says only what the segment still lands. The CAVEAT paragraph goes, because the three-column check cannot fail on any database the S138 check admitted.
  - `init.sql:168` now says "5 rules x 3 agreements" (R-D102's grant).
  - The Orchestrator read the diff.
- **Local cluster** (PostgreSQL 16, port 55660):
  - **Fresh leg:** `init.sql` twice, then the demo seed. No column, and the three-column pairing check. A resolve-shaped update succeeds on a row whose trigger kind is made up, and a half-resolved row is refused.
  - **Upgrade leg:** the parent's `init.sql`, then the new one. The same check; the old column lingers, nullable and unread.
  - The cluster is deleted, and nothing listens on 55660.
- **Gate:**
  - build 0 / 145, no new warning;
  - Unit 2481 run (2518 − 37 deleted cases), 2479 pass, 2 red by design (G1's `BackdateWorklistRowResolved` entries);
  - DemoSeed 203; Regression non-Docker 220; lock census 23 / 3 (the 31 `PayInputsLock.Acquire` lines byte-identical);
  - GOLDEN-CHECK empty against its base; RETIRE-CHECK byte-identical to its base.
- **BLOCK-CHECK (W3c-14):** `src docker tools` 52 lines → **nothing**. `tests` has 44 lines in 7 files (TASK-15092-T's), and `frontend/src` 33 lines in 5 files (TASK-15075's).
- **Scope, checked by the Orchestrator:**
  - nothing under `frontend`, `docs`, `tools`, `src/Integrations`, `src/RuleEngine` or `src/Orchestrator`;
  - under `docker` only `init.sql`; under `src/SharedKernel` only the event;
  - no added test line; `git diff --check` clean.
- **Declared deviation:** it amended its own unshared commit once, to fix a miscount in the message (13 → 17 whole facts); the tree is unchanged. All of W3c-8's proposals are built as drafted.
- **Found, not fixed:**
  - `BackdateWorklistRowResolved.cs:4-8`'s class summary names two of the three verbs;
  - `BackdateWorklistEndpoints.cs:41-42` omits the drift guard's 409 (SEC-062).

  Both are pre-existing, outside its grant, and comment only. **The Orchestrator takes them in the REGEN commit** (the small-task exception), so Step 5a's lenses read them.
- **Its doc list for the merge** (W3c-17, now with lines):
  - `audit-projection-catalog.md:145` (the row as built; the current row was already wrong: `kind` where the mapper writes `rowKind`, and no `action`, `triggerCount`, optional keys or `HANDLED_MANUALLY`);
  - `db-schema.md` (regenerate);
  - HRP-001 `:97`, HRP-003 `:100` and the design table `:312`;
  - `ROADMAP.md:707` and `:614-620` (re-read);
  - QUAL-165 `:364`; QUAL-149 `:347`, QUAL-150 `:348` and QUAL-181 `:446` (re-read);
  - `docs/FRONTEND.md:188`;
  - PAT-026 `:20`;
  - `docs/AGENTS.md:179` (its example mutation).

**R-D103, TASK-15092-T's dispatch ruling** (`rulings/d103.md`), appended with R-D88 and R-D98 to `.claude/plans/s150/TASK-15092-T.md`.
- **Base:** `d2f6382b`; "the parent" for F reds is `08d4f3d7`.
- **R-D98 governs:**
  - the member is gone, and G1's second capture may move only the two `BackdateWorklistRowResolved` lines (W3c-1);
  - fact 1b's three exact lists, pasted (W3c-6);
  - fact 8, the unknown kind (W3c-9);
  - the three role-gate guards keep every 403 (W3c-10);
  - BLOCK-CHECK leaves only the schema fact's file in `tests`, so absence is pinned by set equality, not by spelling a removed name (W3c-14).
- **G1** is read as R-D101 read AC-3.6: key sets by script, values may renumber.
- **`TransferHandOffTests`' two carries meet:** the fact is renamed after what it pins (the transfer's trigger on the listed row) and asserts on the row as the GET returns it.
- **TASK-15092's hollow facts and compiling stale remarks** are all TASK-15092-T's.
- **A binding local cluster run** of every predicted-red class, the edited ones and the lock census.

**TASK-15092-T dispatched** (`test-qa`) in the field stack's worktree at `d2f6382b`.

**TASK-15092-T returned** (`test-qa`, Sonnet 5.5). Three commits on `d2f6382b`: `0b00a278`, `5f7d3bb8`, `22649c30`; 15 test files (+662 / −517). Report: `.claude/plans/s150/reports/TASK-15092-T-report.md`.
- **In plain words:** the tests now prove the "recalculation blocked" mechanism is gone. They also prove that what stays still works:
  - no list row, trigger, resolve answer, resolve event or audit row carries a block member;
  - the column and its check are gone from a fresh database, and a resolved row needs no stamp;
  - a Global Admin can record "recalculated" on a row carrying every kind of change;
  - a stored change of an unknown kind still reads and resolves;
  - the three role-gate tests keep every refusal.
- **AC-3.7, fact by fact:**
  - fact 1 (the row's 18 and the trigger's 12 members, by set equality);
  - fact 1b (Unit, by reflection, all three records; red on the parent with 13, 20 and 6 members);
  - fact 2a (the resolve answer's 5 members);
  - fact 2b (every trigger kind, R, red under L-1);
  - fact 8 (the unknown kind, R, red under L-5);
  - the retired-member fact (a stored payload with `"blockedBy"` still reads and is written back without it);
  - the audit fact (exact detail keys);
  - the column fact, the stampless fact and the pairing fact.

  W3c-10's three guards are kept, with every 403 unchanged.
- **Retired with reasons:**
  - `WorklistResidualBlockTests` (the whole class; its only subject left is pinned for every kind by fact 2b);
  - two S144 schema facts whose subject was the stamp (their pairing subject now lives in the new pairing fact).

  Ten facts are renamed after what they now pin, among them `TransferBeforeExportedMonth_ListsTheMonthWithTheTransferTrigger`, which asserts the row as the list returns it (R-D103).
- **Mutations L-1 … L-5** each turn named facts red (a refusal put back; the stamp put back; an unmapped-member refusal on the serializer; the event member put back; an unknown kind refused).
- **Local PostgreSQL evidence** (port 55660, fresh database per fact): 7 classes, 90 / 0 at the tip.
  - On the parent's source, 12 of the new F facts are red, as they should be.
  - The lock census is 34 / 34 (23 exclusive / 3 shared).
  - The cluster is deleted, and nothing listens on 55660.
- **Gate:** build 0 / 145; Unit 2486 / 2486 (2481 + 5 added); DemoSeed 203; Regression non-Docker 220.
- **Scope, checked by the Orchestrator:**
  - `git diff --stat d2f6382b HEAD -- . ':!tests'` is empty, and `git diff --check` is clean;
  - GOLDEN-CHECK against `d2f6382b` lists only G1 (2 lines);
  - BLOCK-CHECK prints, in `src docker tools tests`, only `BackdateWorklistS144SchemaTests.cs:66` (the column-absence fact, W3c-14);
  - no shim file is in a commit; nothing on 55660.
- **G1's `#nulls` line, ruled by the Orchestrator** (the report's one open item).
  - **What the agent found:** the all-set line `BackdateWorklistRowResolved` loses exactly `blockedBy`. On the `#nulls` line, four present keys change (`exportId, entitlementType, reason, blockedBy` out; `year, month, entitlementYear, correlationId` in).
  - **Why:** `GoldenInstanceFactory` visits members in name order and leaves every second nullable member null (`GoldenInstanceFactory.cs:192`).
  - **The Orchestrator's check:**
    - Before, the nullable members in order were `ActorId, ActorRole, BlockedBy, CorrelationId, EntitlementType, EntitlementYear, ExportId, Month, Reason, Year`. The odd positions are null, which leaves `actorId, blockedBy, entitlementType, exportId, reason`; that is the old line.
    - With `BlockedBy` gone, every later member shifts one place. That leaves `actorId, correlationId, entitlementYear, month, year`, which is exactly the new line.
  - **Ruled:** the event's member set loses only `blockedBy`. The `#nulls` line's pattern is the factory's alternation, not a code change. Accepted, read as R-D101 read AC-3.6.
- **Brief contradictions, accepted.**
  - Fact 2b's "version 2": each of the nine trigger appends bumps the row's version, so the fact asserts version 9 and the resolve's ETag "10", per the existing append-bumps-version pin.
  - The audit fact is built from stored JSON, because naming the removed member would not compile.
- **Found, not fixed:** the two `src` remarks, taken by the Orchestrator in the REGEN commit (below).

**REGEN `3a97c1d0`** (Orchestrator, on the field stack's branch, from `22649c30`): `dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`.
- **`docs/api/openapi.json`:** 88 lines, deletions only.
  - `normPeriodWeeks` leaves six schemas (three agreement-config, three position-override), and `overtimeThreshold50` / `overtimeThreshold100` leave three each;
  - `recalcBlockedBy` leaves the worklist trigger and row, and `resolutionBlockedBy` leaves the row and the resolve answer;
  - nothing is added.
- **The contract scripts:** `check_openapi_sync` (121 paths, 231 schemas), `check_endpoint_contracts` and `check_openapi_convention` pass.
- **Two remarks made true** (TASK-15092's "Found, not fixed"; the small-task exception, comment only, read by Step 5a's lenses):
  - `BackdateWorklistRowResolved.cs`' summary names all three verbs;
  - the resolve route's summary names the organisation-drift guard's 409 (SEC-062).

**R-D104, TASK-15075's dispatch ruling** (`rulings/d104.md`), appended with R-D88 and R-D98 to `.claude/plans/s150/TASK-15075.md`.
- **Where:** on the field stack's branch, at `3a97c1d0`, not a worktree of its own (R-D100, W3c-11). `frontend\node_modules` is linked by a PowerShell junction to the main checkout's copy, with no install.
- **`api-types.ts`:** exactly the REGEN's members leave it (TASK-15072's and TASK-15092's). Anything else is a STOP.
- **W3-19:** the dead `WeeklyCalculationResult` is deleted. **W3c-12:** the blocked notice and everything behind it go; "Håndteret manuelt" stays; the role gates keep their assertions.
- **W3c-12's census, ruled:** it ends with only `EffectiveDatePicker.test.tsx:15` (`blockedReason="Blokeret."`), the date picker's own refusal prop, unrelated to the worklist.
- **W3c-12 amended: the resolve has two 409s.**
  - Besides "already resolved", SEC-062's organisation-drift guard answers 409 with a fixed sentence when the person was transferred mid-request. Today the screen calls that "Sagen er allerede løst af en anden", which is wrong: the row is still open.
  - The screen now tells the two apart by the exact sentence, as S150's HR-facts screen does (TASK-15014). It reuses that screen's Danish text: "Medarbejderen er flyttet til en anden institution i mellemtiden. Genindlæs siden."
  - Both arms are pinned in vitest.
- **One comment grant** (`w3-carry.md`): `nearestMondayOffer.ts:4` says the Monday rule covers the weekly norm alone.
- **Gate:** `tsc`, lint, `typecheck:e2e`, build and vitest, with the vitest baseline measured at the base first (last recorded 1679 in 125 files, CI-W2a). Mutations run with `VITEST_FS_MODULE_CACHE=false`.

**TASK-15075 dispatched** (`ux`) in the field stack's worktree at `3a97c1d0`.

**TASK-15075 returned** (`ux`, Sonnet 5.5). Two commits on the REGEN: `e49b6abf`, `f961a193`; 22 files, all under `frontend/src` (+173 / −315). Report: `.claude/plans/s150/reports/TASK-15075-report.md`.
- **In plain words:** the screens no longer send, show or ask for what the API dropped.
  - The agreement editor loses "Normperiode (uger)" and the two "Overarbejdsgrænse" fields.
  - The position-override page loses its norm-period column and input; the weekly norm stays.
  - The local profile's read-only list loses three rows.
  - HR's follow-up list loses the "Forrige måned genåbnet" label and the blocked notice. A Global Admin may mark any exported month "Genberegnet".
  - The resolve's two 409s are told apart: the organisation-drift answer shows "Medarbejderen er flyttet til en anden institution i mellemtiden. Genindlæs siden.", and every other 409 still says "Sagen er allerede løst af en anden."
  - The dead `WeeklyCalculationResult` is deleted.
- **`api-types.ts`** (by `npm run gen:api`): 28 deletions and no additions, exactly the REGEN's members, by schema.
- **Tests:**
  - 7 retired, each with its reason: the reopened label, the blocked notice ×2, two matrix cases, and the two blocked-409 tests.
  - 5 added: the raw-kind label, a Global Admin marking Recalculated, the save request's exact keys, the override list's columns, and the drift 409.
  - Mutations 15075/L-1 … L-5 each turn a named test red.
- **Gate:** `tsc`, lint, `typecheck:e2e` and build exit 0; vitest 1677 / 1677 in 125 files (1679 at the base − 7 + 5).
- **Scope, checked by the Orchestrator:**
  - `git diff --stat 3a97c1d0 HEAD -- . ':!frontend/src'` is empty, and `git diff --check` is clean;
  - `frontend\node_modules` is a junction (unlinked at prune).
  - Across the whole stack, RETIRE-CHECK prints only allow-list entries 1, 2, 3, 4 and 6, and BLOCK-CHECK only `BackdateWorklistS144SchemaTests.cs:66`.
- **Found, not fixed (pre-existing, read by the Orchestrator):** the agreement editor saves its whole form, and the form leaves out the five compliance fields on purpose (`AgreementConfigEditor.tsx:19-23`, since S118).
  - The server fills a missing field with its default (`AgreementConfigEndpoints.cs:1206-1210`: 13, 11, false, 17, true).
  - So a draft whose compliance values were set through the API would be reset to the defaults by a save from the editor. Seeded configs hold exactly the defaults, a PUT is allowed on drafts only, and a clone copies the values. *(Corrected 2026-12-19, R-5a-183: not true. HK and PROSA seed `rest_period_derogation_allowed` and `employee_compensation_choice` TRUE, so a clone of a live HK or PROSA agreement saved from the editor turns both off; and the request carries none of the four overtime-governance members, so no client can keep them.)*
  - It is not in any register. Put to the Step 5a lenses for a severity reading; registered or fixed at the merge as they judge.

**Step 5a cycle 1 on the field stack's union** (`ed79cd99..f961a193`: 103 files, +1336 / −2171; 11 commits), dispatched on a detached worktree `.claude/worktrees/rfs150`:
- **5α** (`constraint-validator`): scope per commit and the checklist;
- **Fable** (`reviewer`): the whole stack against the invariants, the briefs and the rulings, with three open points (the editor's save, `L-1`'s reach, the labels-test count);
- **Codex**: the schema and retroactive corrections.

**Step 5a cycle 1 on the field stack: results** (against `f961a193`).
- **5α: PASS, no flag** (`.claude/plans/s150/reports/S150-FIELDSTACK-5alpha.md`). Every commit is within its grants; TASK-15072's six added argument lines each differ only by the removed argument.
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-FIELDSTACK-5a-fable-c1.raw.md`, `reviewed-by-model: claude-fable-5-2`).
  - No invariant at risk in the stack's change. It re-ran G1's key-set comparison and agrees with the `#nulls` ruling.
  - **WARNING 1:** the editor's save resets settings, pre-existing, worse than recorded.
  - **WARNING 2:** the two 409 notices hang on a row the reload removes, so they are rarely seen.
  - **Seven NOTEs:** `L-1` suffices; two remarks' figures; HRP-001 should say RECALCULATED stays an unchecked assertion by design; replay equivalence is proven by census, not a fact; a vacuous assertion; stale remarks; docs lines on no list.
- **Codex: APPROVED-WITH-WARNINGS** (`…-codex-c1.raw.md`).
  - **WARNING:** the same editor reset, with a concrete case (clone HK, edit, save: the rest-period derogation turns off), Medium.
  - **Five NOTEs, all unproven,** each confirming statically what the local runs showed: the schema, stored payloads and replay, goldens, corrections, and the API ignoring retired members.

**R-5a-183** (`rulings/r5a183.md`).
- **Fix cycle 1:**
  - `ux` (TASK-15075's agent): the two 409 notices survive the reload; the save-request test says what it pins; two remarks' figures; the vacuous assertion; a stale line reference.
  - `test-qa` (TASK-15072-T's agent): two new facts.
    - **Replay equivalence:** a stored pre-stack payload carrying the retired members gives the same result as after a round trip in the current shape.
    - **Unknown request members are ignored**, with a made-up name, so the fact names no retired term.
  - **The Orchestrator:** one stale `src` remark, comment only, after the agents return.
- **Merge items:** 31, dry-checked. Additions: ADR-043's two inventory rows, the runbook's S144 row, and HRP-001's "assertion by design" sentence.
- **The editor's save resets settings** (both lenses' WARNING; pre-existing since S118 and S122; Medium). It does not block the stack, and is registered at the merge whatever the answer. The Orchestrator's sentence at "Seeded configs hold exactly the defaults" was wrong, and is corrected above with a dated note. **OQ-FS-1 to the owner:** fix it in S150 or schedule it.

**OQ-FS-1, answered by the owner: fix it in S150** (R-D105, `rulings/d105.md`).
- **The question as put:** the agreement editor's save quietly resets settings it never shows (clone the live HK agreement, change one rate, save and publish: HK's shorter-rest allowance and the employee's compensation choice both switch off; no pay figure moves; predates the sprint). Fix it in S150, or register it and schedule it? The Orchestrator recommended fixing it in S150.
- **Consequences:**
  - **TASK-15098 + TASK-15098-T** (`backend-infrastructure`, `test-qa`, plus `ux` as TASK-15099 only if the design needs the editor to change). They are dispatched from master after the field stack's merge, in their own stack.
  - **The design is a technical ruling:** the server keeps what a save does not carry, or the save carries every member. The `planner` drafts with its lean, and the `adjudicator` rules.
  - **The criterion (AC-3.9):** a save changes no member it does not carry, proven by a full-member census on a clone of every seeded live config.
  - The QUAL row is registered at the field stack's merge, pointing at TASK-15098. The plan gains "Final + 7".
- **The `planner` is dispatched** (`scratchpad/planner-15098-request.md`). It reads the code at the field stack's tip `584cc2b7` and censuses every config write surface for the same defect.

**Fix cycle 1 returned** (R-5a-183). The tip is `584cc2b7`: four agent commits and one Orchestrator commit on `f961a193`, 7 files (+236 / −37), only `tests/`, `frontend/src` and one comment block in `src`. `git diff --check` is clean. Reports: `.claude/plans/s150/reports/TASK-15075-fix-c1-report.md` and `TASK-15072-T-fix-c1-report.md`.
- **`ux` (`8a52afd9`):**
  - The worklist's two 409 answers now show as a toast, the success path's channel, so they survive the reload that drops the row. Both sentences are existing ones.
  - Each arm is pinned with a reload that returns an empty list; mutations M-1 and M-2 (the notice back on the row) turn each red, and L-4 and L-5 still discriminate the arms.
  - The save-request test says it pins the editor's current send set. The labels remark reads 20 untied labels and nine checkboxes. The vacuous assertion is removed, and so is the stale line reference.
  - vitest 1677 (two tests rewritten in place); the frontend gate is green.
- **`test-qa` (`bac10e6b`, `586e8302`, `ea380088`):**
  - **Replay equivalence:** `PlanInputsStageOneMembersTests.StoredConfigWithDroppedMembers_ReplaysAsTheRoundTrippedOne`, Unit, a 2-row theory on the two PreWaveOne fixtures. The stored configuration holds four keys the round trip drops (the three of this stack and an earlier task's flex cap), and the configuration sent to the engine is identical. Red under fix-c1/L-11 (an alias mapping a dropped key onto the weekly norm).
  - **Unknown request members ignored** (`SEC033AdminConfigValidationTests`, Docker): an agreement-config create and PUT, and a position-override create, each with a made-up member, answer and store exactly as without it. Red under fix-c1/L-12 (unmapped members refused). L-12 ran at `586e8302`; `ea380088` changed only the two row reads to literal SQL, and the class re-ran 14 / 14 on the local cluster.
  - Unit 2488, DemoSeed 203, Regression non-Docker 220; build 0 / 145. RETIRE-CHECK and BLOCK-CHECK unchanged.
- **An attribution slip, recorded and not rewritten:** `586e8302` (the `test-qa` commit) also carries the `ux` agent's `WorklistList.tsx` change, staged by the `ux` agent for its mutation restores and swept in. The content is the `ux` agent's, and the tip is correct.
- **Item 7** (Orchestrator, `584cc2b7`, comment only): the override routes' range-check remark says the body has one numeric field, the weekly norm.

**Step 5a cycle 2** on the fix diff (`f961a193..584cc2b7`): 5α, Fable and Codex dispatched. The review worktree `rfs150` is moved to `584cc2b7`.

**Step 5a cycle 2 on the field stack: results** (against `584cc2b7`; R-5a-184, `rulings/r5a184.md`).
- **5α: PASS-WITH-FLAGS** (`.claude/plans/s150/reports/S150-FIELDSTACK-fix-c1-5alpha.md`). The one FLAG is the recorded attribution slip in `586e8302`. 5α read that hunk: it is exactly the `ux` agent's item 1, the two toasts, and nothing else.
- **Codex: APPROVED-WITH-WARNINGS** (`…-codex-c2.raw.md`).
  - Its WARNING is the pre-existing editor reset, unchanged by the fix diff and assigned to TASK-15098 (R-D105).
  - The API evidence is now sufficient: every stored column is compared, and L-12's red holds at the tip.
  - The replay fact meets R-5a-183's requirement, but one of its remarks is inaccurate.
- **Fable: APPROVED-WITH-WARNINGS** (`…-fable-c2.raw.md`, `reviewed-by-model: claude-fable-5-2`).
  - Items 1, 2, 3, 4, 6 and 7 are resolved. The toast is the documented notification component and the page's own success channel. The 412, 403 and 428 notices rightly stay on the row: a concurrent resolve answers 409, never 412.
  - **WARNING 1:** the replay fact checks only the weekly norm against the stored text, so a dropped key leaking into another member (for example `minimumRestHours`) would pass, and its remark claims a red that does not happen.
- **Fix cycle 2** (TASK-15072-T's `test-qa` agent, tests only): compare every surviving key against the stored text, value for value; correct the remark; re-run L-11, and once aimed at another member.

**Fix cycle 2 returned** (`408a33e2`, `test-qa`, one test file, +30 / −4; report `.claude/plans/s150/reports/TASK-15072-T-fix-c2-report.md`).
- The replay fact now checks every key the written configuration holds against the stored text's own value.
- The mutation aimed at the weekly norm (L-11) and one aimed at `holidayRate` are red on both rows.
- An alias aimed at `minimumRestHours` stayed green: the JSON reader applies keys in the stored text's order, and `minimumRestHours` follows the dropped key, so the real key overwrites the alias. Both cycle-3 lenses confirmed this against the fixtures.
- Unit 2488; build 0 / 145.

**Step 5a cycle 3: results** (against `408a33e2`; R-5a-185, `rulings/r5a185.md`).
- **5α: PASS** (`S150-FIELDSTACK-fix-c2-5alpha.md`).
- **Codex: APPROVED-WITH-WARNINGS.** No surviving-member leak found by its reading. Its two WARNINGs: numbers are compared with their scale (`37.00` ≠ `37.0`), and the remark still names `minimumRestHours` as L-13's red.
- **Fable: APPROVED-WITH-WARNINGS.** The stored-text comparison is right.
  - **WARNING 1:** the same false remark.
  - **WARNING 2:** two leaks still pass. In both fixtures the dropped key at position 19 holds the same value as `holidayRate`, and the one at 20 the same as `weekendSundayRate`, so an alias onto either neighbour changes nothing the fact can see.
- **Fix cycle 3:** an in-memory variant of each stored text with the dropped keys moved to the end under unique values; numbers compared by value; the remark made true; three mutations red on both rows. The behaviour is not in question; these are the last proof gaps in one fact.

**Fix cycle 3 returned** (`d5edf71c`, `test-qa`, one test file, +59 / −24; report `.claude/plans/s150/reports/TASK-15072-T-fix-c3-report.md`). The replay fact is a 4-row theory: each fixture as stored, and each as an in-memory variant whose dropped keys are moved to the end of each config with values no other key holds. Numbers compare by value. The remark says what goes red: L-11 on all rows; L-13 (the minimum rest hours) and L-14 (the position-19 key onto `holidayRate`) on the variant rows only, each observed. Unit 2490.

**Step 5a cycle 4: closed.** 5α PASS (`S150-FIELDSTACK-fix-c3-5alpha.md`); Codex APPROVED, no finding (`…-codex-c4.raw.md`); Fable APPROVED (`…-fable-c4.raw.md`, `reviewed-by-model: claude-fable-5-2`).
- Fable tried every target an alias could reach and found no leak that passes.
- Its NOTEs are cosmetic, or one unproven point on test scaffolding that names no invariant; no action.
- In plain words: across four cycles the stack's product change drew no finding of its own after cycle 1. Cycles 2 to 4 tightened one test, the proof that an old stored month replays the same today, until both lenses could name no way to fool it.

**The field stack merged: `004440c9`** (`--no-ff`; 104 stack files and the merge items, 119 in all).
- **Merge items (32, from `scratchpad/mergefs-items.js`, each anchor checked to match once):**
  - SYSTEM_TARGET's parameter list and validation rules;
  - ROADMAP: the S145 design questions settled, QUAL-165's built entry removed, the toggle's reason reworded;
  - ADR-043: D1 and D4 as built, and two inventory rows annotated;
  - ADR-024's override note;
  - `danish-agreements.md`: the norm-period row, the threshold note and the position-override table, now history;
  - the registers: SEC-033; QUAL-149, -165 and -181 notes; QUAL-191 closed obsolete; **QUAL-294 registered** (the editor's save resets settings; R-D105, TASK-15098);
  - HRP-001 (with "RECALCULATED stays an assertion by design") and HRP-003;
  - the audit catalog's resolve row, rewritten from the mapper as built;
  - FRONTEND, PAT-026, AGENTS;
  - the runbook's S144 row;
  - the plan's allow-list entry 7 struck.
- **`db-schema.md`** regenerated (`tools/generate_db_schema.py`): `norm_period_weeks` leaves three tables, the two thresholds go, `resolution_blocked_by` goes, and the pairing check is three columns.
- **GATE at `004440c9`:**
  - build 0 / 145; Unit 2490; DemoSeed 203; Regression `Category!=Docker` 220;
  - `tsc`, lint, `typecheck:e2e` and build exit 0; vitest 1677 / 1677;
  - `init.sql` twice and the demo seed on a fresh PostgreSQL 16 cluster, all exit 0, with no retired column left (cluster deleted; 55660 free);
  - `check_docs`, `check_endpoint_contracts`, `check_openapi_convention` and `check_openapi_sync` (121 paths, 231 schemas) pass.
- **GOLDEN-CHECK** (`9a2f9fec..004440c9`): G1 (3 lines: `SegmentManifestCreated` and the two `BackdateWorklistRowResolved` lines) and G4 (2 lines), all ruled (R-D101, R-D103).
- **RETIRE-CHECK:** 30 lines in 8 files, all on the allow-list: entry 4 (the migrator), entry 3 (three legacy-migration test files), entries 1 and 2 (the two retired-member tests) and entry 6 (the two PreWaveOne fixtures). No hit in `frontend/src`, `docker` or `tools`. **AC-3.1 holds from the field stack's GATE on** (W3-12).
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`, the column-absence fact (W3c-14).
- **Worktrees:** the stack's worktree (after its `node_modules` junction was unlinked by PowerShell; the main copy is intact, 188 entries) and the review worktree `rfs150` are removed; the branch `worktree-agent-ab57b9dcce2c36a1a` is deleted. Left: the main checkout only.
- **Every Docker fact of the stack is CI-pending** until CI-W3. The names for the read are in the three `-T` reports and the two fix-cycle-1 reports.

**TASK-15098's briefs drafted** (`planner`, Opus 5.5).
- **The briefs:** `.claude/plans/s150/TASK-15098.md` (868 lines) and `TASK-15098-T.md` (789 lines). The report is `.claude/plans/s150/reports/TASK-15098-briefs-planner-report.md`, and the plan's "Final + 7" is drafted as nine replacements in `scratchpad/b15098/plan-final7.md`.
- **The other briefs:** all 75 are byte-identical (`sha256sum -c`).
- **No TASK-15099:** the lean needs no editor change.
- **In plain words, what the planner found beyond the request:**
  - **The audit table does not tell the truth either.** It records the request as the "after", and neither side holds the four overtime-governance settings, so today's reset leaves no trace in any audit record.
  - **A sibling of SEC-034:** the save ignores a different agreement code or OK version in the body, yet stamps the body's values on its event and audit row.
  - Two of the four governance settings reach no rule today, because the overtime check reads the compiled configuration (QUAL-262).
  - HK's and PROSA's compensation-choice seed is itself recorded as wrong (QUAL-221), and ADR-043 D8 retires that route.
  - The other config screens (entitlements, local profile, position override, wage-type mapping) are deliberate full replaces, not defects.
- **Five points for the `adjudicator`:**
  1. The design. The lean is A, the server keeps every stored value a save does not carry; B is a full replace, and C mixes the two.
  2. The description: absent keeps it.
  3. No `ux` task: the Orchestrator regenerates `api-types.ts` and fixes one test remark.
  4. The key rule, SEC-034's sibling: 409.
  5. No deletion-only test grant.

**The `adjudicator` dispatched** on the two briefs and the report (`scratchpad/adj-15098-body.md`), at master `cbe8a642`.

**The TASK-15098 adjudication** (`adjudicator`, Fable 5.2, against `cbe8a642`; `.claude/reviews/S150-TASK-15098-adjudication.md`): **RULED-WITH-OWNER-QUESTIONS**, T98-1 … T98-14. **Adopted in full as R-D106** (`rulings/d106.md`, the adjudication pasted).
- **In plain words:**
  - **The design:** the server keeps every stored setting a save leaves out. This protects the editor and any other client alike, and adds no new editable setting (T98-1).
  - **The description:** left out means kept, and an empty one clears it (T98-2).
  - **A save that names a different agreement code or OK version is refused** with 409. This is the owner's SEC-034 rule applied to the same defect in a sibling route, so it is told, not asked (T98-4).
  - **The audit table records the true stored row before and after,** all 38 settings (T98-5). Today it records the request, so the reset left no trace.
  - **Corrections:** a census count (T98-6), the baselines (T98-7), and AC-3.9 widened by two clauses, the key refusal and the description rule (T98-10).
  - **No W3-2 test grant** (T98-8).
  - **"Final + 7"** is upheld with corrections (T98-13), and no shared file with 15074 or 15093 (T98-14).
- **Told, not asked:**
  - the nine settings stay invisible in the editor; whether it should show the compliance settings is a separate product decision, for the ROADMAP;
  - `WeeklyMaxHoursReferencePeriod` is a dead setting: a `QUAL-BF` row, and no range invented.

**OQ-98-1, answered by the owner: (a), lock the two key fields now.**
- **The question as put:** on an existing draft agreement, the agreement-code and OK-version fields can still be typed into, but the server never allows them to change, and after TASK-15098 such a save is refused. Should the screen lock those two fields now, or register this and leave it? The Orchestrator recommended locking them now.
- **Consequence:** **TASK-15099** (`ux`) joins the stack. It makes the two inputs read-only once the draft exists, runs `npm run gen:api` after the REGEN, and writes the test remark in T98-11's text. Plan rule 3 stands, with no exception.

**R-D107, TASK-15098's dispatch ruling** (`rulings/d107.md`), appended with R-D106 to `.claude/plans/s150/TASK-15098.md`.
- **Where:** its own worktree, from local master after this records commit.
- **The stack:** 15098 → 15098-T → REGEN → 15099; one merge.
- **Its gate:** build, Unit, DemoSeed and Regression non-Docker; nothing outside its two `src` files.
- **Four predictions for TASK-15098-T:** the save sites' keys, the bodies without `description`, the facts it turns red, and the audit rows member by member.

**TASK-15098 dispatched** (`backend-infrastructure`). **The `planner` is resumed** to draft TASK-15099's brief and the final "Final + 7" with T98-13's corrections and TASK-15099 variants.

**Owner ruling (2026-12-19): fix-now-or-later is told, not asked.**
- **The question:** the owner asked whether they need to be stopped so often to decide whether a task goes into the sprint or is deferred.
- **The Orchestrator's answer:** mostly no. Every such question in W3 (OQ-W3-1, OQ-W3-2, OQ-FS-1, OQ-98-1) was answered with the complete fix, as since S132.
- **The rule, adopted on the owner's "Yes":** a defect or gap found along the way is fixed in the current sprint when the fix is about one task plus its test pass and its correct behaviour is not in doubt. The Orchestrator decides it and records it here under "Told, not asked", with the reason, so the owner can overturn it.
- **Still asked:**
  - product behaviour that is a real choice;
  - an agreement or legal rule the sources leave open;
  - anything that moves pay;
  - security posture;
  - a fix that needs its own design round, noticeably delays the close or adds a CI run;
  - an invariant escalation.
- **Growth check:** when told additions together make the sprint noticeably bigger, the owner is told.
- **Written into:**
  - `docs/WORKFLOW.md` § "Owner questions: what is asked and what is told";
  - the `adjudicator` definition's item 2 (`.claude/agents/adjudicator.md`: "scope preference" narrowed to the cases above);
  - the Orchestrator's memory.

**TASK-15099's brief and the final "Final + 7"** (`planner`, resumed). Report: `.claude/plans/s150/reports/TASK-15099-brief-and-final7-planner-report.md`.
- **`.claude/plans/s150/TASK-15099.md`** (`ux`, 577 lines):
  - the two key inputs on an existing draft become `readOnly`, not `disabled`, following the editor's own read-only fields and `EntitlementSection`, so they stay keyboard-reachable and labelled;
  - two tests: F for an existing draft, and R so the lock cannot spill onto a new configuration;
  - mutations L-1 … L-3;
  - `npm run gen:api` after the REGEN, expecting exactly the five compliance members to become nullable;
  - the save-request test's remark in T98-11's text.
- **Other briefs:** the 75 earlier briefs and TASK-15098-T.md are byte-identical, and TASK-15098.md is untouched.
- **Its three leans** (the remark keeps its test-kind label; no hint on the locked fields; a new test file allowed) are settled in its dispatch ruling, after the REGEN.
- **The plan is at "Final + 7"** (`.claude/plans/PLAN-s150.md`, 13 exact replacements, each checked to match once in order, applied by `scratchpad/apply-final7.js`). It adds:
  - the TASK-15098, -T and TASK-15099 ledger rows;
  - the shared-file rows;
  - the wave row (this stack after the field stack, before TASK-15074);
  - the lens rows (TASK-15099 in the `ux` row as TASK-15075);
  - **AC-3.9** (T98-10);
  - CI-W3's read list (AC-3.3 … AC-3.9);
  - the contract-notes row;
  - the revision row;
  - the size and cost lines (W3 11 tasks);
  - O-8's docs items for this stack.
- **One Orchestrator trim** (the planner's contradiction 5): the TASK-15098 row stated the key refusal twice, so the second statement was dropped.

**TASK-15098 returned** (`backend-infrastructure`, Opus 5.5). Commit `e3bc1121` on `worktree-agent-a768b0f93663844a3` (worktree `.claude/worktrees/agent-a768b0f93663844a3`): 2 files (+128 / −50). Report: `.claude/plans/s150/reports/TASK-15098-report.md`.
- **In plain words:** saving a draft agreement now changes only what the save carries. The server builds the row it stores from the draft, read and locked in the save's own transaction, so HK's and PROSA's shorter-rest allowance and compensation choice survive a clone, edit, save and publish.
  - **The audit table now records the true stored row before and after,** all 38 settings. It used to record the request, so the reset left no trace.
  - **A save naming another agreement code or OK version is refused (409)** before anything is written, and the event and audit rows take the stored key.
  - **A description left out is kept,** and an empty one clears it.
  - No pay figure, lock, event or golden moves.
- **Gate:** build 0 / 145; Unit 2490; DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty; locks 23 / 3.
- **No existing fact turns red:** the four HTTP save sites all send the stored key and a description.
- **The spec diff it previewed** (the Orchestrator's REGEN) adds exactly five `"nullable": true` lines.
- **Scope, checked by the Orchestrator:** only `AgreementConfigEndpoints.cs` and `AgreementConfigRepository.cs`; `git diff --check` clean; merge-base with master `d234da6d`.
- **Declared deviations, accepted:**
  1. **The worktree was created at `5b557e1e`,** origin's last pushed master, not at local master `d234da6d`. With no commits of its own, the agent moved the branch there with `git reset --hard` before any work. This is a harness behaviour; it is in the Orchestrator's memory, and dispatches with an isolated worktree now name the local base and tell the agent to move to it first.
  2. **A create's four overtime defaults are literals in the one shared builder,** with the limit stated: if the entity's default ever changes, these lines must change too.
- **Its five "found, not fixed", settled under the owner's new rule** (told, not asked):
  1. `WeeklyMaxHoursReferencePeriod` is a dead setting: a `QUAL-BF` row and a note on SEC-033 at the merge (T98-12).
  2. and 3. Two stale test remarks, `AgreementConfigCreateAtomicHttpTests.cs:139-141` (it cites the retired norm-period and threshold checks) and `OvertimeRuleTests.cs:210-211`: carried to TASK-15098-T.
  4. **RETIRE-CHECK's pattern misses the spellings "norm-period-weeks" and "threshold50/100".** A widened search finds exactly those two remarks and nothing else.
     - The two remarks are fixed by TASK-15098-T.
     - The W3 GATE runs the widened search as an extra check line: `git grep -n -i -E "norm[- ]period[- ]?weeks|threshold ?(50|100)\b" -- src frontend/src docker tools tests`, the allow-list files excepted.
     - The canonical pattern, quoted in every W3 brief, is not changed mid-wave.
  5. **The absence-type visibility request's `IsHidden` is not `required`,** so a body without it un-hides the type. That is the same defect class as AC-3.9, so it is **fixed now:** a one-line follow-up by the same agent makes it `required`, a full replace like its siblings. No screen sends this request.

**TASK-15098's follow-up returned** (`f13cd537`, one file).
- The absence-type visibility request's `isHidden` is `required` (`ConfigEndpoints.cs:838`), with a remark at `:834` calling it a full replace of both members.
- A body without `isHidden` is now refused with 400 instead of un-hiding the type.
- Every existing sender already sends it: two `S119ConfigSpecRuntimeTests` facts, `MixedRoleScopeLeakTests` and `SkemaSpecialHolidayRowTests`' helper; no frontend, `tools` or e2e sender.
- **Gate:** build 0 / 145; Unit 2490; DemoSeed 203; Regression non-Docker 220.
- **Scope, checked by the Orchestrator:** one file (+2 / −1); `git diff --check` clean.
- **The REGEN's expected spec diff, now six lines:**
  - five `"nullable": true` lines on `AgreementConfigRequest`'s compliance members;
  - `isHidden` added to `AbsenceTypeVisibilityRequest`'s `required` list.

**R-D108, TASK-15098-T's dispatch ruling** (`rulings/d108.md`), appended with R-D106 to `.claude/plans/s150/TASK-15098-T.md`.
- **Base:** `f13cd537`, on TASK-15098's branch. "The parent" for F reds is `d234da6d`.
- **The facts:** T98-9 and T98-10's, the class named as TASK-15099's remark will cite it, and one added visibility fact (F: a body without `isHidden` is refused 400 and the type stays hidden).
- **The two stale test remarks** carried from TASK-15098, and the widened spelling check, which must print nothing at its tip.
- **A binding local cluster run** of every edited class, the save sites' classes, the two consumer harnesses, the visibility senders and the lock census.

**TASK-15098-T dispatched** (`test-qa`) in TASK-15098's worktree.

**TASK-15098-T returned** (`test-qa`, Sonnet 5.5). Commit `5ee2d1c1` on TASK-15098's branch: 6 test files (+817 / −13). Report: `.claude/plans/s150/reports/TASK-15098-T-report.md`.
- **In plain words:** the tests prove that a save now changes nothing it does not carry.
  - All ten built-in agreements, cloned, saved with one changed rate and published, equal their source in every other column. On the old code, exactly the eight predicted settings were reset: HK's and PROSA's two, for OK24 and OK26.
  - A 9-hour rest under the cloned HK is still a warning, and HK's compensation choice is still accepted. On the old code these were a violation and a 400, quoted from the run.
- **AC-3.9's facts:** `AgreementConfigSaveKeepsMembersTests` (the name TASK-15099's remark cites) holds:
  - the ten-config census;
  - the nine-off-default draft;
  - the sent value that replaces;
  - the null and absent rules;
  - the empty description;
  - the create's defaults;
  - the zero minimum rest refused;
  - the audit rows (38 settings);
  - the key refusal.

  The two consumer facts are in `RestCheckDatedConfigTests` and `DatedLookupScreenTests`, and the visibility fact (`isHidden` left out is refused 400) is in `S119ConfigSpecRuntimeTests`.
- **Mutations L-1 … L-5** each turn named facts red. No mutation is claimed for the locked read (T98-3).
- **Local PostgreSQL evidence:**
  - At the tip: 19 classes, 178 / 0 (the lock census 34 / 34, 23 exclusive / 3 shared).
  - On the parent `d234da6d`: 10 of the 13 new facts red, and 3 green by design.
  - The cluster is deleted, and nothing listens on 55660.
- **Gate:**
  - build 0 / 145; Unit 2490; DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty;
  - RETIRE-CHECK and BLOCK-CHECK as at the parent;
  - **the widened spelling check prints only the two allow-listed PreWaveOne fixtures:** the two carried remarks are fixed.
- **Scope, checked by the Orchestrator:** tests only; `git diff --check` clean.

**REGEN `970834b6`** (Orchestrator, on the stack's branch): `docs/api/openapi.json` changes by exactly six lines.
- The five compliance members of `AgreementConfigRequest` gain `"nullable": true`.
- `isHidden` joins `AbsenceTypeVisibilityRequest`'s `required` list.
- `check_openapi_sync`, `check_endpoint_contracts` and `check_openapi_convention` pass.

**R-D109, TASK-15099's dispatch ruling** (`rulings/d109.md`), appended with R-D106 to `.claude/plans/s150/TASK-15099.md`.
- **Base:** the REGEN commit on the stack's branch, with the `node_modules` junction as R-D104.
- **`api-types.ts`:** exactly those two schemas move.
- **The planner's three leans, settled as told items:** the remark keeps its test-kind label, then T98-11's text naming `AgreementConfigSaveKeepsMembersTests`; no hint on the locked fields; a new test file allowed.

**TASK-15099 dispatched** (`ux`).

**TASK-15099 returned** (`ux`, Sonnet 5.5). Commit `286bd1de` on the stack's branch: 4 files, all under `frontend/src`. Report: `.claude/plans/s150/reports/TASK-15099-report.md`.
- **In plain words:** on an existing draft agreement, the "Overenskomstkode" and "OK-version" fields are now read-only, so the screen no longer offers an edit the server always refuses. They stay editable when creating a new agreement.
  - `readOnly` rather than `disabled`, so the fields keep their label and their place in the tab order. No hint text and no CSS change.
- **`api-types.ts`** (by `npm run gen:api`): exactly two schemas moved. The request's five compliance members are now nullable, and `isHidden` is now required.
- **The save-request test's remark** is T98-11's text, naming `AgreementConfigSaveKeepsMembersTests`, under a shortened test-kind label line (declared: the old tail repeated T98-11's text and was partly false).
- **Two tests,** F for an existing draft and R for a new one, in a new `AgreementConfigEditor.keyFields.test.tsx`. Mutations L-1 … L-3 each turn one red.
- **Gate:** `tsc`, lint, `typecheck:e2e` and build exit 0; vitest 1679 / 1679 in 126 files (1677 + 2).
- **Scope, checked by the Orchestrator:** only those four `frontend/src` files; `git diff --check` clean.

**Step 5a cycle 1 on the TASK-15098 stack's union** (`d234da6d..286bd1de`: 14 files, +1042 / −81; 5 commits), dispatched on a detached review worktree `.claude/worktrees/r98`:
- **5α** (`constraint-validator`);
- **Fable** (`reviewer`): the whole stack against the invariants, the briefs and the rulings;
- **Codex:** domain correctness (the settings a save keeps) and the contract.

**The merge items are prepared** (`scratchpad/merge98-items.js`, 6 edits, dry-checked):
- QUAL-294 closed as FIXED;
- QUAL-BF-021 (the dead setting); *(corrected 2026-12-19, R-5a-186: dropped. The setting is already registered as QUAL-123, which gains a note instead.)*
- notes on QUAL-221, SEC-034 and SEC-033;
- a ROADMAP backlog row: whether the editor should show the compliance settings, a product decision recorded by the adjudicator.

**Step 5a cycle 1 on the TASK-15098 stack: results** (against `286bd1de`; R-5a-186, `rulings/r5a186.md`).
- **5α: PASS, no flag** (`.claude/plans/s150/reports/S150-T98STACK-5alpha.md`).
- **Codex: APPROVED** (`.claude/reviews/S150-T98STACK-5a-codex-c1.raw.md`). The save keeps what it does not carry on every path, refusals write nothing, the audit rows carry all 38 settings, the contract matches, and the consumers read the kept values. One unproven NOTE (the create's event key from the request) is accepted with no action: a create stores the request's key.
- **Fable: APPROVED-WITH-WARNINGS** (`…-fable-c1.raw.md`, `reviewed-by-model: claude-fable-5-2`), **with no defect in the code.**
  - **Its WARNING was on the Orchestrator's prepared merge items:** the dead reference-period setting is already registered as QUAL-123 (Medium), so a new QUAL-BF-021 would have registered it twice. The merge items now note QUAL-123 instead and point SEC-033 at it.
  - **NOTEs:**
    - no HTTP fact for a stale save (412);
    - fact 8's outbox leg has no positive control;
    - a stale editor remark;
    - the create's defaults in three places (accepted);
    - ADR-014 lacks the save rule (a merge item now).
- **Fix cycle 1:**
  - `test-qa`: a stale-save fact (412, nothing written, red under a mutation) and fact 8's outbox leg with a positive control;
  - the Orchestrator: the editor remark, comment only, `396fc0e7`.
- **The merge items:** 8 edits, dry-checked.

**Fix cycle 1 returned** (`332becf5`, `test-qa`; report `.claude/plans/s150/reports/TASK-15098-T-fix-c1-report.md`).
- **`EditorSave_StaleIfMatch_Refused412_NothingWritten`** (R): a second save with the first version answers 412, the row equals the first save's result, and exactly one UPDATED audit row. Red under a mutation that drops `UpdateDraftAsync`'s version check: the second save wrote version 3.
- **Fact 8's outbox leg:** it counts by the stream query `AgreementConfigLifecycleAtomicHttpTests` proves, with a positive control (a real save counts 1) and a delta on the refused draft.
- Locally 11 / 11, the cluster deleted.

**Step 5a cycle 2: closed** (against `332becf5`). 5α PASS (`S150-T98STACK-fix-c1-5alpha.md`); Codex APPROVED (`…-codex-c2.raw.md`); Fable APPROVED (`…-fable-c2.raw.md`, `reviewed-by-model: claude-fable-5-2`).
- **Accepted, no action:**
  - **Codex's NOTE and Fable's NOTE B** (the stale-save fact does not also count the outbox). The row, the audit row and the outbox enqueue are one transaction that the 412 rolls back (`AgreementConfigEndpoints.cs:399-439`). `AgreementConfigLifecycleAtomicHttpTests` pins that the enqueue stays inside it.
  - **Fable's NOTE C** (the class summary does not name the eleventh fact): nothing in it is false.
- **Fable's NOTE A** (three loose phrases in the merge items) is taken with its exact wording.

**The TASK-15098 stack merged: `e7b22442`** (`--no-ff`; 14 stack files and 6 docs files).
- **Merge items (8, `scratchpad/merge98-items.js`, each anchor checked to match once):**
  - **QUAL-294 closed FIXED;**
  - **QUAL-123 noted** (the dead 48-hour reference-period setting: writable and never validated; no duplicate row);
  - QUAL-221 noted (the consumer fact);
  - SEC-034 noted (the sibling refusal) and SEC-033 noted (validation only when sent; no range invented);
  - a ROADMAP backlog row: whether the editor should show the compliance settings, a product decision;
  - plan O-8 corrected;
  - ADR-014's lifecycle gains the save rule.
- **`db-schema.md`** regenerated: unchanged, since there is no schema change.
- **GATE at `e7b22442`:**
  - build 0 / 145; Unit 2490; DemoSeed 203; Regression `Category!=Docker` 220;
  - `tsc`, lint, `typecheck:e2e` and build exit 0; vitest 1679 / 1679;
  - `init.sql` twice and the demo seed on a fresh PostgreSQL 16 cluster, all exit 0, no retired column (cluster deleted; 55660 free);
  - the four docs-job scripts pass.
- **The searches:**
  - GOLDEN-CHECK (`ce5cd692..e7b22442`): empty;
  - RETIRE-CHECK: the allow-list only (entries 1, 2, 3, 4, 6);
  - BLOCK-CHECK: the column-absence fact only;
  - the widened spelling check: only the two allow-listed PreWaveOne fixtures.
- **Worktrees:** the stack's worktree (its `node_modules` junction unlinked by PowerShell; the main copy intact, 188 entries) and the review worktree `r98` are removed. The branch `worktree-agent-a768b0f93663844a3` is deleted.
- **Every Docker fact of the stack is CI-pending** until CI-W3. The names for the read are in the `-T` report and its fix-cycle report.

**R-D110, TASK-15074's dispatch ruling** (`rulings/d110.md`), appended with R-D88, R-D92 and R-D98 to `.claude/plans/s150/TASK-15074.md`.
- **Cut 6 is not taken:** the Orchestrator's weekly pipeline retires.
- **Where:** its own worktree from local master `bcdec0e3`. The agent checks the base first and moves to it if the harness started it at the last pushed master (the S150 harness finding).
- **Its open points are ruled by R-D88:** W3-15 (seven comment-only remark grants), W3-16 (the two pipeline test files deleted), W3-17 (`/api/rules/evaluate-flex` and `GET /api/absences/{employeeId}` stay) and W3-21 (no security consult).
- **R-D98's W3c-13** amends its contract 7: no QUAL row for the absence path (TASK-15093 removes it, R-D92), and `/api/rules/evaluate-flex` is recorded on QUAL-262's row.
- **Re-anchored:** everything merged since its brief, through the TASK-15098 stack.
- **Baselines at `e7b22442`:** build 0 / 145; Unit 2490; DemoSeed 203; Regression non-Docker 220; vitest 1679; lock census 23 / 3.
- **RETIRE-CHECK and the widened spelling check** must still print only the allow-list.

**TASK-15074 dispatched** (`backend-infrastructure`).

**TASK-15074 returned** (`backend-infrastructure`, Opus 5.5). Commit `dc5a27d3` on `worktree-agent-aa799147c2417bacd` (worktree `.claude/worktrees/agent-aa799147c2417bacd`): 14 files (+29 / −763). Report: `.claude/plans/s150/reports/TASK-15074-report.md`.
- **In plain words:** the Orchestrator's weekly calculation task is retired. It called the rule engine five times for one employee and one week, with the compiled agreement rules instead of the published ones (QUAL-262), and nothing in the product used it.
  - The pipeline class, its registration and the control loop's branch are gone.
  - A request for the task is refused 403 with a body naming the type, decided before any task record is stored.
  - A stored weekly task still reads for a GlobalAdmin and is 404 for anyone else (fail-closed).
  - No payslip moves.
- **The harness again started the worktree at origin's last pushed master `5b557e1e`.** The agent moved to local master `a97bdab1` first, as R-D110 told it to.
- **Its remarks:** the seven granted remark rewrites (W3-15), each true whether or not TASK-15093 lands; the two pipeline test files deleted whole (W3-16).
- **Gate:** build 0 / 145; Unit 2485, with 13 red by design (all 13 predicted by name, for TASK-15074-T); DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty; RETIRE-CHECK, BLOCK-CHECK and the widened spelling check clean.
- **QUAL-262 after it:** two shortcut sites remain (`TaskDispatcher.cs:85`, `OvertimeEndpoints.cs:122`). The row's "three old paths" wording and its `WeeklyCalculationPipeline.cs:65` note are the merge's to correct, with its caller-less surfaces (`/api/rules/evaluate-flex`; `GET /api/absences/{employeeId}`; the absence route's neither-branch, struck at TASK-15093's merge).
- **Scope, checked by the Orchestrator:** `git diff --check` clean; merge-base `a97bdab1`.
- **Its five "found, not fixed", settled under the owner's 2026-12-19 rule:**
  - **1 and 2** (`GET /api/absences/{employeeId}` and `/api/rules/evaluate-flex` now have no caller in `src`): kept by W3-17's ruling and recorded on QUAL-262 at the merge.
  - **3, fixed** (Orchestrator `b20db8ce`): the orchestrator service's `ServiceUrls__Backend` leaves `docker-compose.yml`. Its only reader was the deleted pipeline, as a grep of `src` and `docker` confirms.
  - **4, fixed** (`b20db8ce`, comment only): three engine remarks (`NormCheckRule.cs:17`, `:27`; `RuleRegistry.cs:48`) named the retired "Orchestrator pipeline". The Orchestrator's surviving rule-evaluation task posts to `/api/rules/evaluate`, the id-based route these remarks describe, so they now name it.
  - **5, no action:** the Orchestrator's `external-integration` arms are unreachable through `/execute`, but deliberately so, documented at `OrchestratorScopeHelpers.cs:29-38` (SEC-054, S147; *corrected 2026-12-19, R-5a-187: the citation for these arms is SEC-023; SEC-054 is the payroll type*). Whether to keep them is a design question about future integration routing, not a defect with an undoubted fix.

**R-D111, TASK-15074-T's dispatch ruling** (`rulings/d111.md`), appended with R-D88 and R-D98 to `.claude/plans/s150/TASK-15074-T.md`.
- **Base:** `b20db8ce`; the parent is `a97bdab1`.
- **Its work:** every red and hollow fact re-pinned on what it still proves, or retired with its reason.
- **The refusal fact** asserts the exact body, because a mutation that puts the type back on the allow-list is still refused, with a different message.
- **The smoke fact** becomes "refused" (Smoke stays 10).
- **The false docstrings** are made true.
- **`OrchestratorTaskReadAuthorizationTests`** runs on the local cluster.

**TASK-15074-T dispatched** (`test-qa`).

**TASK-15074-T returned** (`test-qa`, Sonnet 5.5). Commit `b5a89c1b` on TASK-15074's branch: 8 test files (+170 / −218). Report: `.claude/plans/s150/reports/TASK-15074-T-report.md`.
- **In plain words:** the tests that described the weekly task now pin what is true.
  - The task type is refused by name; the exact body is asserted, so a mutation that puts the type back on the allow-list (still a 403, with another message) is caught.
  - A stored task of the type reads for a GlobalAdmin and is 404 for anyone else.
  - The smoke fact becomes "refused by name" (Smoke stays 10, CI-pending).
- **Removals and re-pins:** 8 facts are retired with their reasons (their subject, the weekly arm of the subject extraction, is gone). The rest are re-pointed to the rule-evaluation task or re-pinned, and the false docstrings are made true.
- **Mutations L-1 … L-3** are red. Five facts are red on the parent `a97bdab1`.
- **Locally:** `OrchestratorTaskReadAuthorizationTests` 9 / 9, with the cluster deleted afterwards.
- **Gate:** build 0 errors, 144 warnings; Unit 2481 green; DemoSeed 203; Regression non-Docker 220; GOLDEN-CHECK empty.
- **The census:** `weekly-calculation|WeeklyCalculation|weekly pipeline` in `tests` goes from 57 lines to 13, each intentional and labelled.

**Step 5a cycle 1 on the TASK-15074 stack** (`a97bdab1..b5a89c1b`, on a review worktree `r74`; R-5a-187, `rulings/r5a187.md`).
- **5α: PASS** (`.claude/plans/s150/reports/S150-T74STACK-5alpha.md`).
- **Fable: APPROVED-WITH-WARNINGS** (`.claude/reviews/S150-T74STACK-5a-fable-c1.raw.md`, `reviewed-by-model: claude-fable-5-2`), no invariant at risk.
  - The refusal is decided before anything is stored, access narrows and nowhere widens, no payslip moves, and the removed compose line had no other reader.
  - **WARNING 1:** nothing fails if a refused request starts leaving a task record (the property rests on the order of two lines).
  - **WARNING 2:** two test remarks are false.
  - **NOTEs:**
    - more docs lines go false, all now in the merge items;
    - the backend's sibling dead setting;
    - the `external-integration` citation is SEC-023;
    - an unpinned fallback (accepted);
    - a missing label;
    - CI-W3's four names.
- **No Codex row** for this stack (`PLAN-s150.md:486`).
- **Fix cycle 1:**
  - `test-qa`: a Docker fact that a refused request stores nothing (R, red under a mutation that stores before the decision); the two remarks; one label.
  - **The Orchestrator** (`275454db`, the owner's 2026-12-19 rule): the backend's `ServiceUrls__Orchestrator` (nothing reads it) and its start-order dependency on the orchestrator leave `docker-compose.yml`. CI and the runbook start the whole stack.
- **The merge items** (`scratchpad/merge74-items.js`, 15 edits, dry-checked):
  - QUAL-262 narrowed to two paths, with the caller-less surfaces;
  - QUAL-007, QUAL-060 and QUAL-142 closed obsolete;
  - QUAL-145 narrowed to the dispatcher;
  - ARCHITECTURE.md's service row;
  - DEP-004's endpoint row;
  - dated notes on ADR-014, ADR-032, ADR-039 and SEC-021.
- **CI-W3 reads, by name:**
  - `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`;
  - `StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404`;
  - `StoredTaskOfRetiredType_GlobalAdmin_Returns200`;
  - `Orchestrator_HostStarts_ValidatorResolves`;
  - fix cycle 1's new fact.

**Fix cycle 1 returned** (`4ac9877c`, `test-qa`; report `.claude/plans/s150/reports/TASK-15074-T-fix-c1-report.md`).
- **`RefusedRetiredTaskType_StoresNoTaskRecord`** (R, Docker): it counts the task table, posts the retired type with a valid token, and asserts 403, the exact body and an unchanged count. Red under L-4 (the store moved ahead of the decision): "Expected 3, Actual 4". Locally 10 / 10.
- **The two remarks** are true, and the label is added.
- **The build's "144 warnings" earlier was an artifact of an incremental build.** Clean builds at both ends give identical warnings.

**Step 5a cycle 2: closed** (against `4ac9877c`). 5α PASS (`S150-T74STACK-fix-c1-5alpha.md`); Fable APPROVED (`…-fable-c2.raw.md`, `reviewed-by-model: claude-fable-5-2`).
- **Fable's NOTE 1, built at the merge:** removing the backend's orchestrator dependency also removed its only declared start-order link to the rule engine, which it does call. The backend now declares `rule-engine: condition: service_started`.
- **NOTE 3:** CI-W3 reads the ruling's five names, including `Orchestrator_HostStarts_ValidatorResolves`.
- **NOTE 2** (the class summary) and **NOTE 4** (the scope-refusal case, unproven) are accepted.

**The TASK-15074 stack merged: `2e82828e`** (`--no-ff`; 24 stack files, the compose fix and the docs).
- **Merge items (15, `scratchpad/merge74-items.js`, each anchor checked to match once):**
  - QUAL-262 narrowed to two paths, with its caller-less surfaces (`/api/rules/evaluate-flex`; `GET /api/absences/{employeeId}`; the absence route's no-configuration branch, for TASK-15093);
  - QUAL-007, QUAL-060 and QUAL-142 closed obsolete;
  - QUAL-145 narrowed to the dispatcher;
  - ARCHITECTURE.md's service row;
  - DEP-004's endpoint row;
  - dated notes on ADR-014, ADR-032, ADR-039 and SEC-021.
- **The compose file:** the backend declares its rule-engine dependency.
- **`db-schema.md`** is unchanged.
- **GATE at `2e82828e`:**
  - build 0 / 145; Unit 2481; DemoSeed 203; Regression `Category!=Docker` 220;
  - `tsc`, lint, `typecheck:e2e` and build exit 0; vitest 1679 / 1679;
  - `init.sql` twice and the demo seed on a fresh cluster, all exit 0 (55660 free);
  - the four docs-job scripts pass.
- **The searches:**
  - GOLDEN-CHECK (`15f8ff84..2e82828e`): empty;
  - RETIRE-CHECK: the allow-list only;
  - BLOCK-CHECK: the column-absence fact only;
  - the widened spelling check: the two PreWaveOne fixtures only;
  - "weekly-calculation" in `src`: only the retirement record at `OrchestratorScopeHelpers.cs:42`.
- **Worktrees:** the stack's worktree (no `node_modules` junction) and the review worktree `r74` are removed, and the branch is deleted.
- **Every Docker and Smoke fact of the stack is CI-pending** until CI-W3. CI-W3 reads five names:
  - `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`;
  - `StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404`;
  - `StoredTaskOfRetiredType_GlobalAdmin_Returns200`;
  - `RefusedRetiredTaskType_StoresNoTaskRecord`;
  - `Orchestrator_HostStarts_ValidatorResolves`.

**R-D112, TASK-15093's dispatch ruling** (`rulings/d112.md`), appended with R-D92 and R-D98 to `.claude/plans/s150/TASK-15093.md`.
- **Cut 6 is not taken.** Its open points are ruled by R-D98: both stored-hours sums deleted (W3c-2); the route's remark granted, comment only (W3c-3); the grant's boundary is what the build proves (W3c-4).
- **Where:** its own worktree, from local master, checked against the base first (the harness finding).
- **Its re-anchors** include TASK-15074's rewritten remarks, now TASK-15093's to make true again: the request is refused.

**TASK-15093 dispatched** (`rule-engine`).

**TASK-15093 returned** (`rule-engine`, Opus 5.5). Commit `fb443b93` on `worktree-agent-a5f2cc7a2dc45069f`: 7 files (+24 / −371). Report: `.claude/plans/s150/reports/TASK-15093-report.md`.
- **In plain words:** the engine had two ways to count absence hours, and now has one.
  - The real one caps each absence by what its day was worth: the planned hours minus the hours worked (ADR-043 D2, the QUAL-284 fix).
  - The older one paid stored hours without a cap. Its only sender, the weekly pipeline, left with TASK-15074.
  - The absence route now refuses a request without a configuration or without time entries, with the fixed sentence its sibling routes give ("An agreement configuration is required.").
  - The uncapped `Evaluate` overload and the two stored-hours sums (`GetNormCreditHours`, `GetNormReductionHours`) are deleted (W3c-2).
  - Payroll always sends both inputs (`PeriodCalculationService.cs:5162-5187`, non-nullable parameters), so no payslip moves, and the marker does not move.
- **First action:** the worktree was at origin's `5b557e1e` (the harness finding), and the agent reset it to `16a628b5` before any work. No anchor in its files had moved.
- **Scope:**
  - `src`: the four granted files only (`Program.cs` comment lines only, W3c-3);
  - `tests`: deletion only (0 lines added; W3c-4's boundary): 17 lines that stopped compiling, 2 that stopped after them, and 18 whole facts (23 Unit cases and 1 Regression).
- **Gate:**
  - build 0 / 145;
  - Unit 2458 (1 red), DemoSeed 203, Regression `Category!=Docker` 219 (3 red). The four reds are TASK-15093-T's to re-pin;
  - GOLDEN-CHECK empty; RETIRE-CHECK, BLOCK-CHECK and the widened spelling check clean.
- **Its contradictions, ruled in R-D113:**
  - W3c-14's search pattern `Still200` matches three unrelated facts, so it is narrowed to `RequestWithoutConfig_Still200`;
  - the census missed three configured-overload test calls (unchanged, still compile);
  - one mark is `[—]`, not `[A]` (accepted).
- **Told, not asked (the owner's rule of 2026-12-19):**
  - **`RuleRegistry.cs:46`'s cref named a five-parameter dispatcher that no longer exists.** The Orchestrator fixed it on the branch: `80a08bb5`, one comment line.
  - **Two stale test remarks go to TASK-15093-T:** `ChildSickCallHomePayrollTests.cs:28` cites a line range, and `EmploymentWindowPayrollTests.cs:649` names the deleted function.
  - Both are about this task, and their correct text is not in doubt.

**R-D113, TASK-15093-T's dispatch ruling** (`rulings/d113.md`), appended with R-D92 and R-D98 to `.claude/plans/s150/TASK-15093-T.md`.
- **Where:** on TASK-15093's branch at `80a08bb5`.
- **W3c-14's search,** narrowed as above.
- **The traceability fact:** its absence leg comes back through the configured `Evaluate`, with expected hours from the bound, so "every line has a rule id" still covers the rule this task changed.
- **The reflection list** (five methods, `DeclaredOnly`).
- **The false remarks and unused helpers** are listed.
- **A bound mutation** for each re-pinned fact.

**TASK-15093-T dispatched** (`test-qa`).

**TASK-15093-T returned** (`test-qa`, Sonnet 5.5). Commit `5e4cc951` on TASK-15093's branch: 9 test files (+567 / −41). Report: `.claude/plans/s150/reports/TASK-15093-T-report.md`.
- **In plain words:** every fact TASK-15093 deleted is back under its own name, now checked against the capped arithmetic. Each value is derived by hand: 3.00 h worked on a 7.40 h day leaves 4.40 for absence.
- **The fact that pinned "200" reverses** to the refusal and is renamed `EvaluateAbsence_RequestWithoutConfigOrEntries_Refused400FixedSentence`. A three-row matrix covers the other refusals.
- **A reflection fact** pins one `Evaluate` and no stored-hours sum.
- **Mutations L-1 … L-9** are red.
- **The standing guard `PayrollAbsenceRequestTests`** is untouched and green: payroll's request always carries both inputs.
- **Gate:** Unit 2500 (2458 + 42), Regression `Category!=Docker` 224 (219 + 5), DemoSeed 203, build 0 / 145; GOLDEN-CHECK empty; the searches clean.

**Step 5a cycle 1 on the TASK-15093 stack** (`16a628b5..5e4cc951`, on a review worktree `r93`; R-5a-188, `rulings/r5a188.md`).
- **The lenses:** 5α PASS; Fable APPROVED-WITH-WARNINGS; Codex APPROVED-WITH-WARNINGS. No invariant is at risk, and no payslip moves.
- **Both lenses confirm that payroll sends an empty list, never null,** for a period without time entries, so no request payroll can build is refused.
- **Codex WARNING 1: a code outside the absence classification is paid its stored hours.** This is pre-existing (`DayAllocation.cs:111`'s neutral code), and it cannot be reached:
  - the Skema save, the one absence writer, refuses an unknown code (422);
  - payroll skips a line with no wage-type mapping.

  TASK-15093's new remark claimed no absence is paid unbounded, which was too strong. The Orchestrator made it true in `17af8131` (comment lines). Changing the behaviour, to refuse or to drop such a code, is a design choice beyond this task. Below the Medium floor, it is recorded here and gets no register row.
- **Codex WARNING 2:** three test remarks still say a request without both inputs gets stored hours. They go to fix cycle 1.
- **Fable WARNING:** three restored pins are red under none of L-1 … L-9, though two remarks and the report say they are. Fix cycle 1 runs L-10 (no lines) and L-11 (the rule id), and corrects the remarks and the evidence sentence.
- **Fable's NOTEs:**
  - **The period filter has no pin.** Told (the owner's rule): one fact, red under L-12.
  - **Payroll's remark is incomplete.** The Orchestrator fixed it in `17af8131`.
  - **A garbled remark** goes to fix cycle 1.
  - **The reflection fact pins the public shape only.** Accepted.
- **Fix cycle 1:** `test-qa`, plus the Orchestrator's `17af8131`.

**Fix cycle 1 returned** (`c12fd608`, `test-qa`; report `.claude/plans/s150/reports/TASK-15093-T-fix-c1-report.md`).
- **The remarks:** the three stale remarks (Codex W2), the garbled one, and the evidence remarks, each now naming the reds the logs show.
- **The mutations:**
  - **L-10** (the configured `Evaluate` returns no lines): 42 Unit and 6 Regression reds, including `Vacation_ProducesVacationTimeType`, all 12 golden rows and the traceability leg;
  - **L-11** (the rule id): 3 Regression reds, including the AC chain's restored assertion;
  - **L-12** (the period filter removed): 1 red, the new fact.
- **One pin is not mutation-proven, and is labelled so:** the AC chain's "no absences, no lines".
- **The new fact `Evaluate_AbsencesOutsideThePeriod_GiveNoLine`:** vacations on the day before, inside and the day after the period give exactly one line, 10 April 2024, 7.40.
- **Counts:** Unit 2501 (2500 + 1); Regression 224; DemoSeed 203.

**Step 5a cycle 2: closed** (against `c12fd608`).
- **5α:** PASS (`S150-T93STACK-fix-c1-5alpha.md`).
- **Fable:** APPROVED (`…-fable-c2.raw.md`, `reviewed-by-model: claude-fable-5-2`).
- **Codex:** APPROVED (`…-codex-c2.raw.md`). It independently confirmed that the demo generator uses only classified codes and loads them through the Skema save, and that the demo SQL seed holds no absence.
- **Fable's NOTEs, accepted:**
  - the payroll clause in the new remark is a second defence after the engine, true as written;
  - "no classified absence" assumes no code is ever classified Neutral. Recorded: whoever adds the first Neutral-effect code revisits `AbsenceRule.cs:43-49` and `DayAllocation.cs:108-111`;
  - one loose phrase in a test remark.

**The TASK-15093 stack merged: `64da3c23`** (`--no-ff`; 16 files). W3's last stack.
- **Merge items (2, `scratchpad/merge93-items.js`):**
  - QUAL-262's note loses the absence path (W3c-13);
  - QUAL-284's status records one absence arithmetic (W3c-17).
- **`db-schema.md`** is unchanged, and the openapi spec is unchanged.
- **The W3 GATE at `64da3c23`:**
  - build 0 / 145; Unit 2501; DemoSeed 203; Regression `Category!=Docker` 224;
  - `tsc`, lint, `typecheck:e2e` and build exit 0; vitest 1679 / 1679;
  - `init.sql` twice and the demo seed on a fresh cluster, all exit 0; retired columns 0; 55660 free;
  - the four docs-job scripts pass.
- **The W3 searches at `64da3c23`:**
  - GOLDEN-CHECK (`493c744e..64da3c23`): empty;
  - RETIRE-CHECK: the allow-list only (eight files);
  - BLOCK-CHECK: the column-absence fact only;
  - the widened spelling check: the two PreWaveOne fixtures only;
  - W3c-14 (narrowed): nothing;
  - "weekly-calculation" in `src`: the retirement record only.
- **Worktrees:** the stack's worktree and `r93` are removed (no `node_modules` junctions), and the branch is deleted. Only the main checkout remains.
- **W3 is merged whole.** Its Docker and Smoke facts stay CI-pending until CI-W3.

**CI-W3 pushed:** `ci/s150-w3` at `bb24d0d6`, a draft PR **#104** ("S150 CI-W3 evidence (do not merge)"). The body's first line is "EVIDENCE ONLY — S150 checkpoint CI-W3; never merge". Run `50502982939`, started 2026-12-19T15:08:48Z, read by hand. Master is not pushed.
- **The read list:** `.claude/plans/s150/rulings/ci-w3-read.md`.
  - The expected totals: Regression passes except PIN-1's two; Smoke 10; E2E 7; vitest 1679; DemoSeed 203.
  - PIN-1's actual text `cmp`'d against CI-W2's (expected diff: none);
  - PIN-2;
  - AC-3.3 … AC-3.9 by their tasks' named facts;
  - the TASK-15074 stack's five names;
  - every fact of the 87 Docker or Smoke classes W3 changed (`d52c7d71..bb24d0d6`), read from the trx by class.

**R-D114, the W4 adjudication adopted** (`rulings/d114.md`, which holds the adjudication in full; the `adjudicator`, Fable 5.2, against `2e496e92`). Verdict RULED: W4-1 … W4-12, no owner question.
- **In plain words:** wave 4 proves the payslips the sprint changed, and the rulings make sure the hand-written answer key stays independent of the system it checks.
  - **PIN-1's new text also prints the month's norm** (`result_norm`, from the calculation answer, because the payroll record stores no norm). The custom's credit becomes a named arithmetic check (W4-1).
  - **The cells TASK-15080 never derived** (wage type, rule id, amount, period, header counts) are typed by hand from named inputs and labelled "pinned, not independently verified" (W4-2).
  - **TASK-15082's reading list is an allow-list.** The same wall binds the review lenses and every message to the agent (W4-3).
  - **The hand texts freeze at the reviewed tip,** logged before CI-W4 is pushed (O-14a, W4-4).
  - **At O-14 the capture is compared in a detached worktree before it is committed** (W4-11). If it differs, the agent is told only the cells' places.
  - **Scenario 5 gains a vacation row**, the type QUAL-284 actually reached (W4-7).
  - **The fixture also pins wage types and the export event** (W4-8).
- **Scenarios 1 to 4** were re-derived by the adjudicator and stand. The leaver above a cap rests on r3.1 S1-6 (owner Q1 = A) and ADR-043 D6, not on an open rule.
- **The plan is at "Final + 8"** (11 exact replacements, `scratchpad/apply-final8.js`):
  - P-4 (the identifier cells; O-14 compares first; `ConfigStageSeed.cs:26`);
  - P-7 item 1;
  - DV-7;
  - AC-4.3's kind R;
  - merge checklist item 3;
  - Block G;
  - O-14a and O-14;
  - C-2;
  - the revision row.
- **The dated corrections** at the O-13 record ("What waits for CI-W4's v2 text") and the CI-W2 read-off ("Not checkable from the v1 text") say that no pay text can show an absence's day.
- **Growth check (the owner's rule):** one scenario row, three assertions, one oracle check, one log entry. No task, dispatch or CI run is added.
- **Told, not asked:** the adjudication's twelve items (`d114.md`, "Told, not asked").

### CI-W3 — the read-off (run `50502982939` on `bb24d0d6`, completed by 16:47Z): green on everything planned; two stale expectations (R-D115)

- **In plain words:** wave 3's first full run on a real database confirms the wave. Every database and smoke test that W3 changed or added ran and passed, and the demo payslips printed exactly what they printed at CI-W2. So the retirement of the weekly model moved no pay.

  Two older performance tests failed. They count the follow-up rows a big configuration change lands, and still expect January to April. Since TASK-15071, a change to the OK24 agreement version correctly stops at 31 March, because April is paid under OK26. The tests are stale, not the product: the product's own test for that rule passed in this run.

- **The read was done by hand from the job logs and the trx files** (`scratchpad/readtrx-w3.js`).

| Suite | Result |
|---|---|
| Unit | 2501 / 2501 |
| DemoSeed | 203 / 203 |
| Regression | **3508 / 3512**: PIN-1's two (red by design) and the two `Performance/` facts below; nothing skipped |
| Smoke | 10 / 10, including `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack` |
| E2E | 7 / 7 |
| vitest | 1679 / 1679 |
| docs, gitleaks, lizard | success |

- **The 87 W3-changed Docker and Smoke classes** (`rulings/ci-w3-read.md` § 6): every fact executed and passed. `FlexLedgerHostHarness` holds no facts (a helper).
- **The named facts:** all passed.
  - `StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404`;
  - `StoredTaskOfRetiredType_GlobalAdmin_Returns200`;
  - `RefusedRetiredTaskType_StoresNoTaskRecord`;
  - `TimeProviderRegistrationHostTests.Orchestrator_HostStarts_ValidatorResolves`;
  - the smoke refusal;
  - **PIN-2** (`ConfigSeedParityTests.EveryCompiledAgreementOkPosition_DatabaseConfigEqualsCompiled`).
- **PIN-1:** both worlds' printed text, cut from the log (`scratchpad/cutpin.js`), equals CI-W2's byte for byte. That is CI-W3's expected diff, none (P-5). The texts are saved under `.claude/plans/s150/ci-w3/` (87 and 92 lines). TASK-15082 may not read them (W4-3).
- **The two unplanned reds:** `ConfigPublishTimingTests.LargeCentralPublish_RowCountAndHold_Recorded` and `PayInputsLockTimingTests.LargePublishWhileExportsWait_Recorded`. Each expected 1,200 rows and got 900.
  - **The cause** (a `trace` agent): April is the missing month. TASK-15071 (`952174d9`) deleted `SettlingMondayAfter`, which had widened OK24's reach `[5 Jan, 1 Apr)` to Monday 6 April. Every reach now keeps its own dates (AC-3.5). April's pay reads OK26 (`PeriodCalculationService.cs:3404-3427`), so 900 is right.
  - **The rule is CI-proven in this run:** `ConfigPublishHandOffTests.Ok24PublishMonday5January2026_ListsJanuaryToMarch_NotAprilNorMay` passed.
  - **Missed because** nothing in `Performance/` changed in W3.
- **R-D115** (`rulings/d115.md`):
  - TASK-15100 re-pins both facts (900; 300 in each of January to March; 0 in April), proven on the local cluster;
  - CI-W4 reads them by name, and **CI-W3 is not repeated** (no CI run added);
  - TASK-15081's dependency "CI-W3 green" is ruled met for W4's purpose.
- **Told, not asked:** the re-pin (one task's effect, correct behaviour not in doubt), and carrying its CI proof to CI-W4 instead of a CI-W3 repeat (it adds no CI run).
- **Closed:** PR #104 closed unmerged (`mergedAt` null), and `ci/s150-w3` deleted on the remote.
- **W3's Docker facts move from CI-pending to CI-verified,** except the two `Performance/` facts, which are pending until CI-W4.

**TASK-15081 returned** (`test-qa`, Sonnet 5.5). Commit `1203270f`, one new file `PayPin/PinWideningFixtureTests.cs` (+335). Report: `.claude/plans/s150/reports/TASK-15081-report.md`.
- **In plain words:** five payroll months the demo never produces, each payslip and flex record checked against figures worked out by hand. All five came out as derived, so there is no product finding:
  - two chained HK months (2.00 forfeited above the 10-hour cap; then June closes 8.00 with a sick day);
  - a leaver above a cap (the cap test removes 4.00, then the exit forfeits 10.00);
  - a leaver with no cap (a deficit of 5.00 recorded, not deducted);
  - an institution with no cap (103.00, above the retired central 100);
  - the QUAL-284 month (sick 7.40 → 7.00, sick 4.40 → 4.00, vacation 7.40 → 7.00, closing 0).
- **The worktree** started at `5b557e1e` and was reset to `15c37767`.
- **Locally on PostgreSQL 16 (55660):** 6 / 6 green. Mutations L-1 … L-6 each red, each on its own scenario's rule. The cluster was deleted afterwards.
- **Gate:** build 0 / 145; Unit 2501; DemoSeed 203; Regression non-Docker 224; GOLDEN-CHECK empty; the searches clean.

**TASK-15081 Step 5a cycle 1** (R-5a-189, `rulings/r5a189.md`).
- **The lenses:** 5α PASS; Fable APPROVED-WITH-WARNINGS; Codex APPROVED-WITH-WARNINGS. Both lenses re-derived every figure, and all agree.
- **Fix cycle 1, told:**
  - the stored record's lines are compared with the hand lines (L-7);
  - one absence row below the day's room (L-8, the mirror of L-5);
  - the SQL-seeded prior months are labelled ledger stubs;
  - the month's norm is asserted on the answer (L-9).
- **Fable's WARNING:** scenario 5's fact is named `Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly`, not the brief's `…StoredSickHours…`. The new name is right, since W4-7 added a vacation row. The rename is recorded here and carried to CI-W4's read.
- **The plan's W3c-14 search is narrowed ("Final + 9").**

**TASK-15100 returned** (`test-qa`, Sonnet 5.5). Commit `ad907772`: 2 files under `Performance/` (+40 / −18). Report: `.claude/plans/s150/reports/TASK-15100-report.md`.
- **The re-pin:** both facts at 900, with 0 in April.
- **Locally on PostgreSQL 16 (55661):** both classes green at the tip; red on the parent (1200 vs 900); red under the widening mutation (900 vs 1200). The cluster was deleted afterwards.
- **Gate:** build 0 / 145; Unit 2501; DemoSeed 203; Regression non-Docker 224.

**TASK-15100 Step 5a cycle 1** (R-5a-190, `rulings/r5a190.md`).
- **The lenses:** 5α PASS-WITH-FLAGS (a long line); Fable APPROVED; Codex APPROVED-WITH-WARNINGS. Both confirm 900 is the product rule.
- **Fix cycle 1, told:**
  - the lock fact gains the per-month checks;
  - April-zero moves first in both facts, so it is the observed red;
  - the docstrings are made true;
  - `ExportedMonths` is tied to the seed.
- **Carried to CI-W4's read:**
  - the ancestor check and the printed `reachedMonths=3 rowsLanded=900`;
  - a dated line on the performance register's F9 (now 900 rows, compared per row).

**TASK-15081 Step 5a cycle 2: closed** (against `807a3635`).
- **The lenses:** 5α PASS (`S150-T81-fix-c1-5alpha.md`); Fable APPROVED (`…-fable-c2.raw.md`); Codex APPROVED (`…-codex-c2.raw.md`).
- **Scenario 3 is re-derived by both lenses:** worked 64.60, the 3.00 sick row credited 3.00, delta −6.40, deficit 9.40.
- **The new mutations** L-7 (the stored lines), L-8 (the stored side of the bound) and L-9 (the norm) are each red. L-1 … L-6 are re-run and red where they were.
- **`original_lines` is not compared in this fixture.** Accepted: `PayrollExportRecordTests.cs:340-341` pins it on a first export, and `RetroactiveCorrectionWindowTests` and `TransferPayrollBoundaryTests` pin it after a change.
- **Fable's NOTEs 1 and 3 (comments)** are fixed at the merge.

**TASK-15100 fix cycle 1** (`e15df6f2`, port 55661).
- April-zero comes first in both facts. Under the widening mutation, both fail on that line (Expected 0, Actual 300; `rowsLanded=1200`).
- The lock fact gains the per-month checks.
- The seed's month count is fed by `ExportedMonths`.
- The docstrings are made true.

**TASK-15100 Step 5a cycle 2: closed** (against `e15df6f2`).
- **The lenses:** 5α PASS; Codex APPROVED; Fable APPROVED-WITH-WARNINGS (WARNING 1: two over-long comment lines, re-wrapped at the merge, comment lines only; Fable judged no further cycle needed).
- **Fable's NOTE 1:** its cycle-1 review was not on disk; the Orchestrator had not saved it. It is restored from the agent's transcript (`.claude/reviews/S150-T100-5a-fable-c1.raw.md`, `reviewed-against-commit: ad907772`).

**The two merges:** TASK-15081 `16efd3d0` (W4) and TASK-15100 `dff25183` (W3 fallout).
- **At the merges, comment lines only (the Orchestrator):**
  - scenario 3's day count, and the class summary naming the stored lines and the norm (Fable c2 NOTEs 1, 3);
  - `FlexRecordingWorld`'s list of users gains `PinWideningFixtureTests` (W4-12);
  - TASK-15100's two over-long lines.
- **GATE at `dff25183`:**
  - build 0 / 145; Unit 2501; DemoSeed 203; Regression `Category!=Docker` 224;
  - `tsc`, lint, `typecheck:e2e` and build exit 0; vitest 1679;
  - `init.sql` twice and the demo seed, all exit 0; 55660 free;
  - the four docs-job scripts pass.

  The counts are unchanged, because both classes are Docker-gated.
- **The searches:**
  - GOLDEN-CHECK (`e7286524..dff25183`): empty;
  - RETIRE-CHECK: the allow-list only;
  - BLOCK-CHECK: the column-absence fact only;
  - the widened spelling check: the two PreWaveOne fixtures only;
  - the narrowed W3c-14 search: nothing;
  - nothing outside `tests/` changed.
- **Worktrees:** the four worktrees are removed (no junctions), and both branches are deleted.
- **CI-pending until CI-W4:** `PinWideningFixtureTests` (six cases), `ConfigPublishTimingTests.LargeCentralPublish_RowCountAndHold_Recorded` and `PayInputsLockTimingTests.LargePublishWhileExportsWait_Recorded`.

**R-D117, TASK-15082's dispatch ruling** (`rulings/d117.md`; it holds no printed text, W4-3), appended with R-D114 to `.claude/plans/s150/TASK-15082.md`.
- R-D114's W4-1, W4-2 and W4-3 settle the brief's three open points.
- W3c-14's search is narrowed.
- TASK-15081's renamed fact is named.
- The baselines are given; `PinOracleTests` red "awaiting capture (O-14)" on the branch, by design.

**TASK-15082 dispatched** (`test-qa`).

**TASK-15082 returned** (`test-qa`, Sonnet 5.5). Commits `ddb8d5e1`, `171f3038`, `6d9f6103`: 13 files, all under `PayPin/`. Report: `.claude/plans/s150/reports/TASK-15082-report.md`.
- **In plain words:** PIN-1's demo payslips now have an answer key written by hand from TASK-15080's figures, which were logged before CI-W2. The text also shows the month's flex outcome and norm. A new test, `PinOracleTests`, compares the recorded payslips with that key.
- **The old recordings are removed on this branch,** so CI-W4 prints the system's own fresh text. The Orchestrator compares it with the key before anything is committed (O-14).
- **What was built:**
  - DV-7: the record line gains the nine flex columns and `result_norm`, with the header at v2;
  - `DemoWorldPayRun` reads the 15 columns and joins the norm;
  - the six hand texts, each cell with its source class F, S or I;
  - `PinOracleTests`, which fails "awaiting capture (O-14)" while a golden is absent and never skips;
  - 13 canonicaliser cases, with mutations `15082/L-1` … `L-12`.
- **The reading statement (W4-3):** the agent read only its allowed list (contract 0 items 1–8, and no git history beyond `--oneline` and its own `--stat`). It never ran PIN-1 or the demo payroll.
- **Gate:** build 0 / 145; Unit 2501; DemoSeed 203; Regression `Category!=Docker` 239 (224 + 15), with only the two designed "awaiting capture" reds; GOLDEN-CHECK exactly the two goldens deleted; the searches clean.

**TASK-15082 Step 5a cycle 1** (before CI-W4, W4-10; R-5a-191, `rulings/r5a191.md`). Every lens prompt carried the W4-3 wall, and the review files were checked for printed text before saving (none).
- **The lenses:** 5α PASS; Fable APPROVED (six NOTEs); Codex APPROVED-WITH-WARNINGS (four).
- **Both lenses re-tallied all six hand texts** (161 lines) against TASK-15080's c2 figures, the record-column rules and the named inputs. Every cell matches, and every custom-credit identity holds.
- **Fix cycle 1, told.** It hardens the code around the hand texts, which stay untouched (W4-4):
  - the reader by column name, with a Docker fact of distinct values;
  - the norm join as a tested pure function;
  - a byte-strict comparison (no byte-order mark);
  - the header line counts cited to TASK-15080's own per-person lines (class F), not the earlier CI read-off;
  - the decorative assertion;
  - the mutations re-run at the tip, with an identity probe;
  - two comments.
- **The agent's reading list is extended** to the two cleared review files (recorded in R-5a-191).

**TASK-15082 fix cycle 1 returned** (`2912c7d3`). Every R-5a-191 item is built:
- the reader by column name, with the Docker fact `PayRecordReaderTests` (15 distinct values; red under both swaps);
- the pure `AttachNorms` join with `PayRecordJoinTests` (red under `First()`);
- the byte-strict reader (refuses byte-order marks, invalid UTF-8 and NULs);
- the line counts cited to TASK-15080's per-person lines (class F);
- the theory fixed;
- `15082/L-1` … `L-12` re-run at the tip, and the identity probe red on the hand side;
- the two comments.

The hand files are untouched. The agent disclosed listing the Orchestrator's scratchpad folder (names only, nothing opened).

**Step 5a cycle 2** (R-5a-192, `rulings/r5a192.md`).
- **The lenses:** 5α PASS; Fable APPROVED-WITH-WARNINGS (the year in the join key); Codex APPROVED-WITH-WARNINGS (the same, and the reader's null guards).
- **Both lenses confirm** the diff changes nothing PIN-1 prints.
- **Fix cycle 2, told:** `858554cd`, two test files. E1 2025-06 with its own norm in the join test (red under a join without the year), and a reader probe row with all twelve nullable columns null (red under a dropped null guard; local cluster on 55660).

**Step 5a cycle 3: closed** (against `858554cd`).
- **The lenses:** 5α PASS (`S150-T82-fix-c2-5alpha.md`); Codex APPROVED (`…-codex-c3.raw.md`); Fable APPROVED (`…-fable-c3.raw.md`).
- **Every review file** was searched before saving: no printed text.
- **Fable's two NOTEs** are the docstring of `PayRecordReaderTests` ("ONE row"; the order of its red conditions). They are fixed at the merge as comment lines only. The file is not executed by PIN-1, so the capture stays valid (W4-11).

**O-14a (W4-4), logged before CI-W4 is pushed.**
- **The reviewed tip is `858554cd`** (branch `worktree-agent-a34dc663349bad4e9`, on master `7a19181f`).
- **The six hand files' blob ids** (`git ls-tree -r 858554cd -- tests/StatsTid.Tests.Regression/PayPin/HandDerived`):

| Hand file | Blob |
|---|---|
| `demo_styx1_0001_2025-12.txt` | `ddb72f5f61f77f7e7cf6c741746535de62bd959b` |
| `demo_styx1_0003_2025-12.txt` | `d27c0e3f1b949f39304c228bfcaafb6125b47271` |
| `demo_styx1_0016_2025-12.txt` | `3aeb5ad5dbbe44579b647638692e85d2a85843ac` |
| `demo_styx1_0018_2026-06.txt` | `1ddd5efb477c42914fd1866a89efc164a2e65bdb` |
| `demo_styx1_0023_2026-06.txt` | `5b631c986f700ec8e8ddcf499c90e558e02df1c3` |
| `demo_styx1_0028_2026-06.txt` | `b6847da1678504ffc0679cc537ac9fafbfdebf05` |

- **The freeze:** from now on, at O-14, at the merge and on K, `git diff --stat 858554cd HEAD -- tests/StatsTid.Tests.Regression/PayPin/HandDerived` prints nothing, unless a W4-11 ruling recorded here names the cell that changed.
- **The read list:** `rulings/ci-w4-read.md`.

### C-1 preparation: the Ponytail trial's census and O-11

**The trial census** (`trace`, read-only; `.claude/plans/s150/reports/S150-trial-census-5a.md`). Step 5a over S150:
- **M1:** internal 48 chains and 122 cycles (mean 2.54); Codex 41 chains and 104 cycles (mean 2.54). Seven chains reached the cap of five.
- **M2, cycle 1:** internal 4 / 86 / 264, Codex 7 / 51 / 68 (B / W / N); a blocker in 4 of 48 and 6 of 41 first rounds.
- **M4:** 244 `(unproven)` marks (203 heading-only).
- **M5:** 0 counted.
- **M6:** 12 new shortcut tags, with 0 check-5 false positives.
- **The census's two contradictions:** the per-NOTE M4 lines were not kept at each merge, and Codex ran on four chains the lens table did not list.

**O-11 and the trial's reading** (the `adjudicator`, Fable 5.2, against `55359ec6`; `.claude/reviews/S150-O11-adjudication.md`, RULED-WITH-OWNER-QUESTIONS).
- **In plain words:** the trial let reviewers park a concern without a concrete case as an "(unproven)" NOTE. O-11 makes sure none of those quietly disappears when the trial ends.
  - Most were closed: fixed, proved and fixed, refuted by a trace, or settled by a CI run.
  - **Six become register rows, all Low,** each a trap for a later change or an accepted residual. None describes a wrong payslip that can be produced today.
  - **Two existing rows get dated notes.**
  - The census missed two open NOTEs, which are among the six, and listed three closed ones as open.
- **The rulings:**
  1. A NOTE names an invariant when it says the product might compute, record, expose or structure something wrongly. Notes on test evidence, unreproduced runs or usability do not.
  2. "Accepted, no action" is still open.
  3. O-11 overrides the Medium floor for these rows only.
  4. S150's M5 is 0 counted: the TASK-15012 consult's candidate traces to R-5a-65.
  5. M3 is read on the register's own convention.
- **Registered (told):**
  - **QUAL-295:** one settlement cutoff hides an earlier leaver once several spells are stored;
  - **QUAL-296:** the daily-cap floor does not follow a raised weekly norm;
  - **QUAL-297:** a neutral or unknown absence code keeps its stored hours;
  - **QUAL-298:** the membership timeline is built at two sites;
  - **QUAL-299:** the agreement-config create defaults live in three places;
  - **SEC-076:** five accepted residuals of the flex-cap exception writer;
  - **dated notes on QUAL-238** (the settled-year gate reads "no balance row" as "no booking") **and QUAL-234** (re-read the next-month rule when clock times return).
- **QUAL-300, the one-row worklist deadlock class** (told: the promise at R-5a-94 to register it at close).
  - Both cases found in S150 are closed. R-5a-85 was closed by TASK-15051, whose customs writer takes the employee lock first. R-5a-94 was closed by TASK-15071, after which a reopen writes no worklist row; `ApprovalEndpoints.cs` has no worklist write.
  - The row keeps the class: whether every remaining writer takes the employee lock before inserting is not proven.
  - **The owner question of 2026-12-02** (schedule the cure now, or register it) now applies to that residual class only.
- **S149's C-5 run** `46449914141` on `5b557e1e`: **success** (recorded here; S149's log never recorded its result).
- **The trial's reading, per part** (rule `ROADMAP.md:869-890`):

| Part | Reading at C-1 | If C-3 and C-5 come out clean |
|---|---|---|
| Review rule | No REVERT condition holds. M1 pooled S148–S150: internal 2.30 against a baseline of 2.02 (+0.28); Codex 2.39 against 2.19 (+0.20); none rises more than 0.5. M3 is pending C-5, and M4 has 0 hidden | KEEP |
| Build block | MIXED: S149's M5 was "not reconstructable" | A `trace` of S149's TASK-14900 and TASK-14901 reports decides between KEEP and REVERT |
| "Not built / not checked" | Stays (never empty) | Stays |
| Shortcuts | KEEP (used; 0 false positives) | KEEP |

- **The owner questions, asked one at a time at the close:**
  - **Q1, the build block:** after the S149 trace;
  - **Q2, the review rule:** at C-5, with the final numbers;
  - **Q3:** confirm the two parts the rule keeps.

**The S149 M5 trace** (`trace`, read-only; `.claude/plans/s150/reports/S149-M5-trace.md`; ordered by the O-11 adjudication). It looked at S149's two missing-machinery findings, whose cause S149's C-5 left "not reconstructable".
- **TASK-14900, the implementer.** The brief asked for populated instances and a hash fact; the implementer built an alternating-null factory and let M-2 stop short. Its report's "Not built" section does not cite the block.
- **TASK-14901, the brief.** The brief listed no `nbf`, missing-`exp` or `Identity.Name` pin; the lenses and the consult found those gaps. The report does not cite the block either.
- **Neither transcript's assistant messages mention "smallest complete".** S149's M5 is therefore **0** on the block, and the "not reconstructable" reading retires.
- **The build block now reads:** M5 = 0 in S148, S149 and S150. It is **KEEP if M3 is evaluated and not worse at C-5**.
- **So at C-1 no part of the trial is MIXED.** The review rule and the build block both reach KEEP if C-3 and C-5 are clean; the "Not built / not checked" section stays; the shortcuts are KEEP.
- **The outcome is the input to the owner's keep-or-revert decision,** asked at the close with the final numbers.
- **The adjudicator's Q2(b)** (make the per-NOTE line at each merge a checked item) is put to the owner with it.

### CI-W4 — the read-off (run `50523569165` on `858554cd`): exactly the planned reds; O-14 passed

- **In plain words:** this is the run that recorded the system's own new payslip text for the six demo employee-months. It is the first text that shows each month's flex outcome and norm.
  - **That text was then compared with the answer key** written by hand from TASK-15080's figures, which were logged before any of it existed (O-13), and frozen before this run (O-14a).
  - **They are equal.** The payslips the new monthly model computes are the ones worked out by hand, line for line, including the norm and the flex outcome.
- **The read was done by hand** from the log and the trx files (`rulings/ci-w4-read.md`).

| Suite | Result |
|---|---|
| Unit | 2501 / 2501 |
| DemoSeed | 203 / 203 |
| Regression | **3532 / 3536**: exactly the four planned reds below; nothing skipped |
| Smoke, E2E, frontend (vitest), docs, gitleaks, lizard | success |

- **The planned reds, exactly:**
  - `DemoPayLinesPinTests.World20260115_December2025_EqualsGolden` and `…World20260715_June2026_EqualsGolden` ("golden capture: … is absent", the v2 text between the markers);
  - `PinOracleTests.GoldenEqualsHandDerivation`, both rows ("awaiting capture (O-14)").
- **Read by name, executed and green:**
  - `PinWideningFixtureTests`, six cases, including `Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly` (AC-4.3);
  - `PayRecordReaderTests.ReadRecordsAsync_MapsEachColumnToItsMember`;
  - `PayRecordJoinTests`;
  - `PinOracleTests.ByteStrictReader_…`;
  - **TASK-15100's two facts**, with both printed lines showing `exportedMonths=4 reachedMonths=3 rowsLanded=900`. The ancestor check passed: `dff25183` and `16efd3d0` are ancestors of `858554cd`.
- **Counts:** Regression 3536 = CI-W3's 3512 + 24 (TASK-15081's 6 cases + TASK-15082's 18), the planner's forecast.
- **O-14 (W4-11):**
  1. Both capture texts were cut from the log (`scratchpad/cutgolden.js`): 87 and 92 lines, the v2 header, LF, no byte-order mark, one final newline.
  2. They were placed uncommitted in a detached worktree of `858554cd`, where `PinOracleTests` passed **3 / 3**.
  3. Only then were they committed unchanged onto TASK-15082's branch as **`682ecafa`** (each committed blob `cmp`-identical to the cut).
  4. `PinOracleTests` passed 3 / 3 again there.
- **The freeze:** `git diff --stat 858554cd 682ecafa -- …/PayPin/HandDerived` prints nothing.
- **No printed text is quoted in this log** (W4-3).
- **F9's dated line** (R-5a-190, Fable NOTE 2): the publish fact lands 900 rows since TASK-15071; CI-W4's 1,527 ms is about 1.70 ms a row against CI-W5a's 1.79. No real change.
- **Closed:** PR #105 closed unmerged; `ci/s150-w4` deleted.

## Sprint close

### In plain words

S150 built the first stage of the new overtime and flex model (ADR-043).
- **Before:** StatsTid judged working time week by week and turned every hour above a weekly norm into paid overtime. It did not lower the norm for public holidays, and it paid flex above a central cap out automatically.
- **Now:** the norm is the calendar month less its weekday public holidays, as the state agreements say, and every hour above it goes to flex. Above an institution's own cap, flex is forfeited and shown, or paid 1:1 only where the institution chose that.
- **First, the one High defect S148 left:** a backdated norm change could leave a day's stored paid absence worth more than the day.
- **The proof:** every demo payslip that moved was checked against figures a separate agent worked out by hand before any system printed them.

**What stage 1 does not do yet:**
- it does not pay ordered hours as overtime;
- it pays no evening or weekend supplement.

Both wait for stage 2, which records who ordered which hours.

### What shipped, wave by wave

- **Wave 0, QUAL-284 first, on the weekly core** (TASK-15000 … 15006; merged `289ec6ff` … `08172a70`).
  - **One shared day rule.** `DayAllocation` decides how much of a day each absence counts for: at most the day's planned hours minus the hours worked. The order is the customary day, then other paid absence, then quota types, then unpaid leave. A clipped row is always named.
  - **Who uses it:** the engine's flex credit and pay line, the vacation count and the Skema save.
  - **Every dated writer** of a pay input recounts quota use inside its own transaction, under one lock order.
  - **In a settled holiday year** each booking's own figure stays true, the settled total stays frozen, and HR sees every change (owner Q3 = A).
  - **The pin:** no demo payslip moved. PIN-1 was byte-identical at the CI-W0 rerun `46840251866`.
- **Wave 1, the stored settings start to count** (TASK-15010 … 15015, TASK-15090).
  - **Frozen into each month's proof:** the eighteen local-profile settings, customary days and flex membership. A month is cut where membership changes.
  - **Their editors** take the pay-inputs lock and list the paid months a change reaches on HR's worklist.
  - **HR facts** can be dated ahead, voided and replaced.
  - **HR's editors** were finished over three tasks and fifteen review cycles.
  - **The pin:** no demo payslip moved. PIN-1 was byte-identical at CI-W1 (`46969561638`).
- **Wave 2a, one holiday list** (TASK-15020 … 15023).
  - **`DanishCalendar`** is the one authority. Grundlovsdag, 24 and 31 December and 1 May are working days, and the database's holiday table is gone.
  - **The month-send check** reads the calendar.
  - **The demo generator** no longer puts work on a paid customary day. It moves six absences without drawing a new random number, proved by a fingerprint of the draws.
- **Wave 2b, the monthly core** (TASK-15030, 15031).
  - **The norm** is 7.4 h × working days × part-time fraction, holidays out. Every hour above it is flex, for HK, PROSA and AC alike.
  - **No automatic lines:** no overtime, merarbejde or supplement line.
  - **Settled stretch by stretch:** flex settles per stretch, then meets the institution's cap (forfeit, or 1:1 under `PAY_1_1`, or "no flex cap configured"), then the exit, which closes the balance at 0 (owner Q1 = A).
  - **The marker** is `monthly-norm-v1`.
- **Wave 2c, payroll records it** (TASK-15040 … 15045).
  - **The record:** each paid month stores its flex outcome in nine new columns, mirrored on both export events and guarded by a CHECK.
  - **Retired:** the three flex caps nobody agreed to.
  - **A stale month is refused:** a month whose recorded membership no longer matches the history is refused, naming the earliest such month (HRP-030).
- **Wave 2d, the screens count a day as pay does** (TASK-15050 … 15054).
  - **Skema's day difference** is pinned to payroll's.
  - **The balance card and Teamoversigt** say in Danish why a balance moved.
  - **Customary days:** changing one recounts exactly the bookings whose day it changes, and a closure day or a day a paid custom fills can be sent.
- **Wave 2e, the exception** (TASK-15060, 15061, 15062, 15091, 15095).
  - **Who and what:** a manager or HR can grant one person a one-month exception to the flex cap, honoured only at the month-end cap test (owner OQ-W2e-1 = (b)).
  - **Where:** in Teamoversigt and in HR's person drawer (owner OQ-W2e-2 = (a)).
  - **In the proof:** pay freezes the exception, and the pay-inputs recheck catches a late change.
- **CI-W2 fallout** (TASK-15096, 15097). Two old tests booked vacation on Ascension Day, which the product now correctly refuses. Their date pickers skip holidays.
- **Wave 3, the weekly machinery retires** (TASK-15070 … 15076, 15092, 15093, 15098, 15099; owner OQ-W3-1 = (b), OQ-W3-2 = (b), OQ-FS-1, OQ-98-1).
  - **Payroll** pays each month on its own days, never by the week.
  - **HR's worklist** follows each change's own dates, and nothing in it can be "blocked" any more.
  - **Gone:** the week calendar, the week-based settings and AC's four seeded overrides, the Orchestrator's weekly pipeline, and the engine's uncapped absence path.
  - **The norm-check row** reports the month norm.
  - **Fixed in passing:** an agreement-config draft save no longer resets settings it does not carry (QUAL-294).
  - **The pin:** retiring all this moved no pay. CI-W3's PIN-1 text was byte-identical to CI-W2's.
- **CI-W3 fallout** (TASK-15100). Two performance facts still expected the weekly reach. They are re-pinned to the rule: 900 rows, January to March.
- **Wave 4, the pin re-recorded and widened** (TASK-15080, 15081, 15082).
  - **The hand figures:** TASK-15080 worked out the six demo employee-months by hand, logged before CI-W2 (O-13).
  - **The widening:** TASK-15081 adds five payroll months the demo never produces (AC-4.3).
  - **The comparison:** TASK-15082 turns the hand figures into six expected texts and adds `PinOracleTests`, which compares PIN-1's capture with them.
  - **Results:** CI-W4 (run `50523569165` on `858554cd`) showed exactly the four planned reds. O-14 found the capture equal to the hand texts and committed it unchanged as `682ecafa`. TASK-15082 merged as `eca17e1e`.

**Also in the sprint:**
- **CI-M2's mutation set** (TASK-15094): 43 mutations in 14 CI runs, all proved.
- **A security advisory pinned the day it appeared:** NU1903, `Microsoft.Bcl.Cryptography` 10.0.16 (`:6930-6936`).

### What waits

- **The HR-entered opening flex balance** (owner Q2, "Defer"; QUAL-225). It goes with the HR back office (E3); the interim is named in the refinement.
- **On-request customary days** (cut 3: TASK-15063, -T, 15064, CUT).
  - The writer refuses the value since W1, and the editor no longer offers it.
  - Until it is built, such a day is booked as leave with pay.
  - The ROADMAP backlog row with its five open points and the interim (O-7) is at `ROADMAP.md:346`, added at C-1 (`76f34060`).
- **Stage 2.**
  - **Ordered overtime** at +50 %, and the overtime account: QUAL-BF-018 (Medium), QUAL-217's second half, QUAL-218, QUAL-220.
  - **The § 13 supplement and § 14 compensation:** QUAL-BF-020 (Medium), QUAL-227's supplement half.
  - **Payroll reading Skema's clock intervals** (ADR-043 D10).
  - **The plain-language cost:** until stage 2, an hour a leader ordered is paid as ordinary flex, below what the agreement gives.
- **Open owner questions:**
  - from 2026-12-02: whether to schedule a cure for the residual one-row deadlock class (now QUAL-300 only), and whether a month not yet started or ended may be sent, approved or exported;
  - QUAL-289 (one change shown twice on HR's worklist);
  - QUAL-291 (should HR's HR-facts routes reach a departed person?);
  - the trial's Q1–Q3 (below).
- **Expert questions:** ADR-043's provisional defaults, among them items 4, 14, 15 and 16, stand until a qualified agreement expert confirms them.
- **Out of sprint, from S151:**
  - the business-analyst lens's three-sprint trial (`:7776-7784`);
  - the Gemini lens, which gates the close from S151 (`:6937-6946`), once the `agy` installer question and the owner's sign-in are settled.
  - Their tracked edits land after S150's close commit.

### The counts, S149 → S150, each difference by name (plan P-6, AC-S.1)

*In plain words:* the plan requires every suite's count at C-2 to equal S149's, or every difference to be explained by name, task by task (`PLAN-s150.md:348-349`). The table shows the counts at each CI run; the lists below explain each step. Unit and DemoSeed are run whole by the local GATE, so each merge's GATE figure gives the step exactly. Regression's Docker facts run only in CI, so only some of its steps can be named fact by fact.

| Suite | S149 C-2 `46396951654` | CI-W0 | CI-W1 | CI-W2a | CI-W2 (+ repeat) | CI-W3 | CI-W4 | C-2 |
|---|---|---|---|---|---|---|---|---|
| Unit | 1864 | 1973 | 2067 | 2114 | 2577 | 2501 | 2501 | 2501 |
| DemoSeed | 180 | 180 | 180 | 202 | 203 | 203 | 203 | 203 |
| Regression, executed | 3009 | 3090 | 3174 | 3198 | 3501 | 3512 | 3536 (3532 passed: the four planned reds) | 3536 (3536 passed) |
| Smoke | 10 | 10 | 10 | 10 | 10 | 10 | 10 | 10 |
| vitest (files) | 1409 (122) | 1437 (123) | 1500 (123)* | 1530 (123) | 1679 (125) | 1679 | 1679 (126) | 1679 (126) |
| e2e | 7 | 7 | 7 | 7 | 7 | 7 | 7 | 7 |

*\* CI-W1's first run read 1475, before TASK-15015's merge; its repeat `46969561638` read 1500.*

**Unit, 1864 → 2501 (+637).** From each merge's GATE.
- **W0, +109:**
  - the TASK-15000 stack +35 (`DayAllocation` and its case table; 1864 → 1899);
  - the TASK-15001 stack +3 (→ 1902);
  - the TASK-15002 stack +8 (→ 1910);
  - the TASK-15003 stack with TASK-15005 +59 (→ 1969; TASK-15005 is frontend only);
  - the TASK-15004 stack +4 (→ 1973);
  - TASK-15006: 0.
- **W1, +94:**
  - the TASK-15010 stack +18 (→ 1991);
  - the TASK-15013 stack +34 (→ 2025);
  - the TASK-15011 stack +26 (→ 2051);
  - the TASK-15012 stack with TASK-15014 +16 (→ 2067).
  - TASK-15015 and TASK-15090 are frontend only.
- **W2a, +47:** the TASK-15021 stack adds 57 (`DanishCalendarTests` 27, `MonthNormTests` 14, `PlannedHoursTests` 14, `SupplementRuleTests` 2) and deletes the 10 `DanishPublicHolidaysTests` with their class. TASK-15020, 15022 and 15023: 0.
- **W2b–W2e, +463:**
  - the TASK-15030 stack +49 (→ 2163);
  - the TASK-15031 stack +60 (→ 2223);
  - the TASK-15040 stack +2 (→ 2225);
  - the retirement stack (TASK-15041, -T, 15045, 15042) +1 (→ 2226);
  - the TASK-15043 stack +21 (→ 2247);
  - the TASK-15044 stack +12, `StaleMonthComparisonTests` (→ 2259);
  - the TASK-15050 stack +274, of which `CustomOfTheDayParityTests` has 211 (→ 2533);
  - the TASK-15051 and TASK-15054 stacks: 0;
  - the TASK-15060 stack +3 (→ 2536);
  - the TASK-15091 stack +35, `FlexCapExceptionRuleTests` (→ 2571);
  - the TASK-15061 stack +6: five freeze facts and one wire-body fact (→ 2577).
  - TASK-15096 and 15097: 0.
- **W3, −76:**
  - the TASK-15073 stack −8: one theory row deleted; −5 facts, −11 theory cases and −1 fact retired; +8 new; +2 in the fix cycles (→ 2569);
  - the TASK-15070 stack −3, facts deleted whole under W3-2 (→ 2566);
  - the TASK-15071 stack −18: 15 cases deleted under W3-2, and the pass's retirements and new facts net −3 (→ 2548);
  - TASK-15076 −21: −20 `WeeklyContextTests` cases, −2 `DayNormTests` facts, +1 (→ 2527);
  - the field stack −37: TASK-15072 −12; TASK-15072-T +3; TASK-15092 −37; TASK-15092-T +5; the fix cycles +4 (→ 2490);
  - the TASK-15098 stack: 0;
  - the TASK-15074 stack −9 (→ 2481);
  - the TASK-15093 stack +20: −23 deleted, +42 re-homed on the bounded arithmetic, +1 new (→ 2501).
  - TASK-15100: 0.
- **W4, 0:** TASK-15081's and TASK-15082's tests are in Regression.
- **The sum:** 109 + 94 + 47 + 463 − 76 = 637.

**DemoSeed, 180 → 203 (+23).**
- TASK-15020 +2 (`DrawFingerprintTests`; → 182).
- W2a's DemoSeed work +20 (→ 202): `AllocatedMonthTests` 10, `DanishHolidaysTests` 7, `MovePassTests` 7 and `MovedAbsenceLogTests` 3 added, and 7 renamed or retired with the seeded-holiday table (CI-W2a's name diff, `:4581-4590`).
- TASK-15045 +1 (`GeneratorCultureTests`; → 203).

**Regression (CI, executed), 3009 → 3512 at CI-W3 (+503); 3536 / 3536 at C-2 (+527).** The local GATE's non-Docker count went 179 → 224 (+45), by task; the Docker facts are counted only in CI.
- **W0, +81.** Non-Docker +7: TASK-15000-T +6, and TASK-15004-T's static census +1. Docker +74, across TASK-15001-T, -15002-T, -15003-T, -15004-T and TASK-15006. **Not split by task in the log.** CI-W0's read found every one of the 226 fact methods in W0's 30 changed Regression files in the trx by name (`:1739-1740`). That proves they ran, not which task added how many.
- **W1, +84, by name.** CI-W1's name diff against CI-W0's trx (`:3712-3745`):
  - **90 added, by class:** `HrFactsVoidReplaceTests` 37, `HrFactsReachTests` 8, `CustomaryDayWorklistTests` 7, `PayInputsLockCensusTests` 7, `CustomaryDayVoidTests` 6, `HrFactsForwardDatingTests` 5, `HrBackdateWorklistRepositoryTests` 4, `MembershipCustomsRecheckTests` 3, `EmployeeHrFactsTests` 3, and eight classes of 1 or 2;
  - **6 gone, each named:** one rename, two inversions, one re-pin split in two, and two facts replaced by R-5a-80's data-bound facts.
- **W2a, +24, by name:** exactly `SendCheckCalendarTests` (TASK-15023-T, AC-2.21; `:4589`).
- **W2b–W2e, +303.** Non-Docker +34: the TASK-15030 stack +19, the TASK-15031 stack +8, the TASK-15040 stack +6, the TASK-15043 stack +1. Docker +269: **not reconciled by name in the log.** CI-W2's read names the classes it executed, but makes no added/gone diff against CI-W2a's trx as CI-W1 did. The task records give part of it:
  - `StaleMonthWalkTests` 14 (TASK-15044-T);
  - `SkemaDayAsPayCountsItTests` 19 (TASK-15050-T);
  - 43 new Docker facts (TASK-15051-T, `:128`);
  - 23 (TASK-15054-T);
  - 58 `FlexCapException` facts (TASK-15060-T);
  - 7 (TASK-15061-T);
  - `PayrollExportRecordCheckTests` and `ProfileFlexAboveCapActionCheckTests` (TASK-15040-T);
  - the AC-2.x facts (TASK-15043-T).
  These figures mix new facts with re-pins, so they do not sum to 269.
- **W3, +11.** Non-Docker +4: TASK-15093 −1 and TASK-15093-T +5. Docker +7 net, **not split by task in the log**. Facts retired and added across TASK-15070-T, -15071-T, -15072-T, -15073-T, -15074-T, -15092-T and -15098-T. CI-W3's read list asked for each difference from CI-W2 to be explained by name (`rulings/ci-w3-read.md:15`), and the read-off records none (`:9511-9547`).
- **W4, +24, confirmed by name at CI-W4 and C-2** (`rulings/c2-read.md`):
  - TASK-15081: `PinWideningFixtureTests`, 6 Docker cases (five facts, one a two-row theory);
  - TASK-15082: 17 non-Docker (13 canonicaliser cases, `PinOracleTests`' 2 rows, and the join and byte-order-mark facts) and 1 Docker (`PayRecordReaderTests`);
  - TASK-15100: 0 (re-pins).
  - The result: 3512 + 24 = **3536**. At CI-W4, 3532 passed with PIN-1's two and `PinOracleTests`' two red by design (`rulings/ci-w4-read.md` § 1); at C-2, 3536 / 3536 passed.
- **The gap, closed at C-2** (`rulings/c2-read.md`). C-2's trx fact names were diffed against S149's C-2 trx (run `46396951654`): 624 added, 97 gone, net +527, every class named. Each class was then traced to its file and to the S150 tasks whose commits touch that file, and every class resolved. That turns the three "not split" lines into names, as CI-W1 did, and meets AC-S.1. Where several tasks touched one file, the report names them all without dividing the facts between them.

**Smoke, 10 → 10.** Unchanged in count. TASK-15002-T changed the calculation-audit hop, and TASK-15074-T renamed the Orchestrator fact to `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`.

**vitest, 1409 → 1679 (+270; 122 → 126 files).**
- **W0:** TASK-15005 +28.
- **W1:** TASK-15014 +38, TASK-15015 +25, TASK-15090 +30.
- **W2:** TASK-15042 +2, TASK-15052 +63, TASK-15053 +35, TASK-15062 +26 (124 files), TASK-15095 +23 (125 files).
- **W3:** TASK-15075 −2 (−7 + 5), TASK-15099 +2 (126 files).
- **The sum:** 28 + 38 + 25 + 30 + 2 + 63 + 35 + 26 + 23 − 2 + 2 = 270.

**e2e, 7 → 7.** Unchanged in count. TASK-15052 made the Skema journey step past public holidays.

**Build.** 0 errors.
- **Warnings: 146 → 145** from TASK-15031's merge on, credited to removed unused code. Both lenses called that credit an inference (`:5099`, `:5111`).
- **CA2100: 114**, the cap.

### CI runs, in order

| Checkpoint | Run | Head | Result |
|---|---|---|---|
| CI-W0 | `46777311955` | `64578f4d` | Red 1 / 3090: a new fact's premise about an event's rows was wrong; the product was right. Fixed by `e41fc9dd` (merged `c1d0b096`) |
| CI-W0 rerun | `46840251866` | `c1d0b096` | **Green**, all seven jobs; PIN-1 2 / 2 byte-identical |
| CI-M0 A | `46840325896` | `d0898069` | PASS: its 31 frozen reds, plus one extra traced to its own mutation |
| CI-M0 B | `46840345445` | `eb62b396` | PASS, 17 of 17 |
| CI-M0 C | `46840364161` | `f87b247f` | PASS, 10 of 10 |
| CI-W1 | `46936966176` | `e94ebd9a` | Tests green, PIN-1 2 / 2; docs red on two undeclared body-less routes, fixed by `bc1408c1` |
| CI-W1 repeat | `46969561638` | `954f4ca9` | **Green**, all seven jobs |
| CI-W2a | `46997992576` | `e69e4012` | **Green as planned**: PIN-1 red by design, exactly the demo's moved days |
| CI-W2 | `49367114326` | `a41736df` | Two unplanned reds: a test date band holding Ascension Day (TASK-15096, TASK-15097, merged `38018fd1`). PIN-1 matched TASK-15080's hand figures |
| CI-W2 repeat | `49524371895` | `d52c7d71` | **PASS**: only PIN-1's two, red by design, with text byte-identical to CI-W2's |
| CI-M2 A–N | `50025102678`, `50025122350`, `50025139628`, `50025154586`, `50025177024`, `50025194968`, `50025212465`, `50025230943`, `50025250371`, `50025266210`, `50025285848`, `50025306341`, `50025324613`, `50025343033` | `9cb345d2` … `904d9da1` | **PASS**: all 43 mutations proved. Nine unpredicted reds were traced, each to its own run's mutation. Run H's flake was re-run as job `154371499812` |
| CI-W3 | `50502982939` | `bb24d0d6` | Green on everything planned; two stale `Performance/` expectations (R-D115 → TASK-15100) |
| CI-W4 | `50523569165` | `858554cd` | Red by design on exactly the four planned reds (PIN-1's two and `PinOracleTests`' two rows); Regression 3532 / 3536; O-14 committed the capture unchanged as `682ecafa` |
| C-2 | run `50618476981` | `bfd90fc4` | — |

**26 runs before C-2.** The plan budgeted eleven (`PLAN-s150.md:31`).
- **The mutation checkpoints** were split into runs: CI-M0 into 3, CI-M2 into 14 (R-D87), so that no mutation's red could hide another's.
- **Three checkpoints were repeated** after a red that was not the product's fault (CI-W0, CI-W1, CI-W2).
- **CI-W3 was not repeated:** its two stale expectations are read by name at CI-W4 (R-D115).
- **Evidence PRs** #79 … #84, #87, #89 … #102 and #104 were each closed unmerged, with their branches deleted.

### The task ledger is complete

- **What the ledger holds.** "## Task ledger" (`:73-167`) has **89 rows: 86 DONE and 3 CUT** (TASK-15063, 15063-T and 15064, by cut 3), and 0 DEFERRED, 0 DROPPED. TASK-15082's row is at `:164`. The close guard collects every `TASK-(\d+)` the log names (`.claude/hooks/sprint-close-guard.ps1:737`); the four earlier sprints' tasks the log cites are accounted for in the ledger's opening line (`:75`), each DONE in its own sprint.
- **The fallout ids:**
  - All six reserved ids are used, so **none is DROPPED** (`PLAN-s150.md:30`, `:838`):
    - TASK-15090, W1's `ux` fallout;
    - TASK-15091, W2e's engine half;
    - TASK-15092 and 15093, re-designated for W3;
    - TASK-15094, CI-M2's mutation set;
    - TASK-15095, HR's exception screen.
  - Five more were opened as the sprint needed them, all DONE: TASK-15096 and 15097 (CI-W2), TASK-15098 and 15099 (W3, R-D105), TASK-15100 (CI-W3).
- **One name to explain, not to list:** "TASK-15090-T" (`:7458`).
  - R-D72 first named the W2e engine pass that, before R-D73 renumbered it TASK-15091-T (`:7490-7497`), because TASK-15090 was already W1's `ux` fallout.
  - The guard reads only the digits, which TASK-15090's row covers. A reader looking for "15090-T" finds the explanation at `:7490-7497`.
- **TASK-15080's merge column is "— (report only)":** its figures went into the log (O-13), not into code.

### The close-time records (O-items owed at C-1)

| Item | Owed | Done |
|---|---|---|
| O-11 | every open `(unproven)` NOTE naming an invariant → a QUAL or SEC row; the trial's reading | `8e66ddf4`, `957d9cc1` (QUAL-295 … QUAL-300, SEC-076; dated notes on QUAL-238 and QUAL-234; the trial's reading per part) |
| O-12 | the QUALITY re-grade, ARCHITECTURE, FRONTEND, the INDEX row | the close candidate K (drafts: `quality-regrade.md`, `architecture-frontend.md`, `index-row.md`) |
| O-5, O-7, O-8: register status lines the merges deferred | QUAL-284's status head (still "OPEN"); QUAL-216, -217, -219, -189 ("the status is set at the S150 close"); QUAL-222; QUAL-226 (its residual: a day outside the employment window, `:6430`, `:6862`); QUAL-BF-001 (its comment retired at TASK-15050, `:6282`); QUAL-BF-009 narrowed (`:2725`); QUAL-186 and QUAL-201 re-read; R-5a-60 (`:1805`) registered or dropped | `76f34060` |
| O-7: ROADMAP | the backlog row for on-request customary days (cut 3), with its five open points and the interim | `76f34060` (the on-request row); `de9ff018` (three stale bullets) |
| F9, F13 | F9's dated line (900 rows since TASK-15071, after CI-W4's read); F13's CI-W0 timing (about 180 ms, 9 %, on a 300-person publish, `:1743-1746`) | F9 `79c27340`; F13 in K |

### The Ponytail trial at the close

- **At C-1** (`:9696` onward), no part is MIXED:
  - the review rule and the build block read KEEP if C-3 and C-5 are clean;
  - the shortcuts read KEEP;
  - the "Not built / not checked" section stays.
- **The owner's three questions** are asked one at a time at C-5, after the close run, with the adjudicator's Q2(b).
- **Outcome at the close:** no part is MIXED or REVERT. **C-3 was clean:** one Step-7a cycle per lens (the S145–S147 baseline is 5.33), no blocker, and both warnings documents-only. **The review rule and the build block** reach KEEP if C-5 finds post-close defects (M3) not worse, by the rule at `ROADMAP.md:869-890`; until then they stay conditional. **The shortcuts** are KEEP, and **the "Not built / not checked" section** stays. **The decision is the owner's, at C-5,** recorded there and in the model-routing register's S150 row.

### The close candidate

- **K:** `bfd90fc4`, the commit carrying these records.
- **C-2 on K:** run `50618476981`.
- **Locally on K** (plan C-2); all five held on 2026-12-20, run against `bfd90fc4` by commit id (`rulings/c2-read.md`):
  - RETIRE-CHECK: the allow-list only;
  - BLOCK-CHECK: the column-absence fact only;
  - GOLDEN-CHECK against `853012af`: only PIN-1's two goldens and the G1, G4 and DemoSeed captures P-5 allows;
  - `git diff --stat 858554cd K -- tests/StatsTid.Tests.Regression/PayPin/HandDerived`: prints nothing;
  - the `shortcut(pending)` search: prints nothing.

### C-2 judged: run `50618476981` on K `bfd90fc4`

**Green on all seven jobs.** Read from the job logs and the trx files by name (`rulings/c2-read.md`):
- **Counts:** Unit 2501 / 2501 · DemoSeed 203 / 203 · Regression 3536 / 3536 (executed 3536, none skipped) · Smoke 10 · vitest 126 files / 1679 · e2e 7; build 0 errors / 145 warnings. Each step from S149 is explained in the table above.
- **PIN-1** 2 / 2 on the committed goldens.
- **`PinOracleTests`** 3 / 3: the two oracle rows (red by design at CI-W4) and the byte-strict reader fact.
- **`PinWideningFixtureTests`** 6 / 6, including `Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly`.
- **`PayRecordReaderTests`** 1 / 1, and `PayRecordJoinTests` 1 / 1.
- **The two `Performance/` facts** passed, each printing `reachedMonths=3` and `rowsLanded=900`.
- **`DemoPinSeedSelectionTests`** (AC-4.4) 1 / 1.
- **The ratchet:** CA2100 114 (baseline 114).

### C-3, Step 7a (base `853012af`, K `bfd90fc4`)

| Lens | Verdict | B / W / N | Artifact |
|---|---|---|---|
| Codex (external) | **APPROVED**, one cycle | 0 / 0 / 0 | `.claude/reviews/SPRINT-150-step7a-codex.md` |
| `reviewer` (internal, Fable 5.2) | **APPROVED-WITH-WARNINGS**, one cycle; both warnings documents-only, absorbed in the close commit (no BLOCKER, so no verification cycle) | 0 / 2 / 2 | `.claude/reviews/SPRINT-150-step7a-reviewer.md` |

**The Step 7a rulings (the Orchestrator, documents-only; S149's precedent: no BLOCKER, so no verification cycle, each fix checked against its cited lines):**
- **Codex: APPROVED with no findings.** Its log shows a real review: full access, 35 commands, 153 source files named. S149's empty sandbox-blocked "no findings" did not recur.
- **Fable WARNING 1: the HR follow-up register.**
  - HRP-029 is marked built (S150's flex-cap exception, with its tasks, role floor, screens and worklist writer); it stays NOT READY because no source gives a deadline.
  - HRP-027's flex half is built; its owed-time-off half stays for stage 2.
  - HRP-001 names the four new worklist triggers (`CUSTOMARY_DAY_CHANGE`, `HR_FACTS_CHANGE`, `FLEX_CAP_EXCEPTION_CHANGE`, and `SKEMA_SAVE` for a settled year only).
  - HRP-002 records the settled year since owner Q3 = A.
- **Fable WARNING 2: this close section.** The pasted drafting preamble is deleted, the false sentence about the on-request ROADMAP row corrected, the three lines the Orchestrator's placeholder fill mangled rewritten, and the stray placeholders resolved. The fill now runs against a full list of `<<` in `docs/`.
- **Found while drafting the fix (the `planner`): the close guard's ledger gate would have refused the close.** The log cites four tasks from earlier sprints (TASK-12800, TASK-14818, TASK-14900, TASK-14901) with no ledger disposition. The ledger's opening line now names each as DONE in its own sprint. A replay of the gate's check prints "unaccounted: none".
- **Fable NOTE 1** (unproven; names domain correctness; O-11 applies): a dated note on QUAL-234. When clock-timed entries reach payroll (stage 2, ADR-043 D10), the Backend's worked figure must use payroll's midnight normaliser.
- **Fable NOTE 2:**
  - the register status heads dated "S150 close, 2026-12-19" are moved to the close date, 2026-12-20;
  - the handoff block is rewritten at C-4;
  - **the payroll service's start-order dependency on the rule engine** (`docker/docker-compose.yml`, payroll's `depends_on`): see below.
- **The owner's ruling, 2026-12-20 (OQ-K-1), "S151's first change":** payroll's missing `depends_on: rule-engine` is not fixed before the close. The fix is a configuration file, so it cannot go in the documents-only close commit; making a K′ would cost a C-2 rerun of about two hours and another Step 7a cycle, for a start-order line no test or figure depends on. **S151 opens with it** (one line, `rule-engine: condition: service_started` under payroll's `depends_on`), riding S151's first CI run.

### C-4, the close (2026-12-20)

A documents-only child of K. **No commit sits between K and it.** It holds:
- C-2's judgement;
- Step 7a's record;
- every filled placeholder;
- the rewritten header rows (`:5`, `:16`, `:169-178`).

**Owed at C-5:**
- the `**Test Verified**` line with the close run id;
- the model-routing register's S150 row, "log ALLOW N / transcripts M", with the Opus stand-ins of R-5a-138 labelled;
- the evidence PRs and branches closed;
- the handoff closed;
- the teardown: the worktrees, and the leftover local `s150-*` branches (`:177`).

### C-5, 2026-12-20

- **Test Verified:** the close commit `74087931` was pushed (`5b557e1e..74087931`, 718 commits). Its run `50631446374` (13:30Z → 15:04Z) is **green on all seven jobs**, read from the job logs and the trx files by name:
  - Unit 2501 · DemoSeed 203 · Regression 3536 / 3536 · Smoke 10 · vitest 126 files / 1679 · e2e 7;
  - PIN-1 2 / 2, `PinOracleTests` 3 / 3, `PinWideningFixtureTests` 6 / 6, `TokenPathPinTests` 14 / 14;
  - the two `Performance/` facts print `reachedMonths=3` and `rowsLanded=900`;
  - build 0 errors / 145 warnings, CA2100 as at C-2.
  - A name diff against C-2 adds and removes nothing in any suite. **M3 at C-5: 0.**
- **PR #106 was closed before the push** (S149's lesson), so GitHub marked nothing merged. `ci/s150-k` is deleted.
- **The model-routing register's S150 row.** Drafted by a `planner` (`.claude/plans/s150/C5-routing-row-draft.md`, its report beside it). The Orchestrator recounted the log tally and the pooled M1 arithmetic. **"log ALLOW 358 / transcripts 358"**, one to one, plus **1 BLOCK by the guard's rule**: log line 1602, a `general-purpose` launch without a model, re-issued 19 s later with `model: sonnet` (line 1603). The seven Opus stand-ins of R-5a-138 are labelled by launch (log lines 1518–1533). The register's `anchor-sprint` moves from 149 to 150.
- **The Orchestrator's rulings on the draft:**
  - **S149's M5 cell stays as written** (the drafter's proposal). The S150 row carries the correction: by the S150 trace, S149's M5 is 0 (`S149-M5-trace.md`).
  - **The date of Sonnet's weekly limit at `:5827` is corrected in place.** It was hit on 2026-12-03 at 12:41:33Z, and recorded and ruled on 2026-12-07. The time at `:6886` is now labelled Copenhagen time (08:38Z).
  - **Five judgment artifacts carry no model line:** `S150-TASK-15011-5a-reviewer-c3.md`, `S150-TASK-15012-5a-reviewer-c1.md`, `S150-TASK-15023-5a-reviewer-c1.md`, `S150-W1-SWEEP-5a-reviewer-c1.md` and `S150-W2b-adjudication-15030-15031.md`. Their transcripts show `claude-fable-5-2` only, so none is a below-floor review.
  - **O-11's told item 2 is closed.** TASK-15082's three `(unproven)` marks are test-evidence NOTEs with dispositions in `rulings/r5a192.md:10-13`: NOTE 1 was built as a null-column probe, and NOTEs 2 and 3 were accepted. Ruling 1 places them outside the invariants, so no register row is owed.
  - **A closed tag in a test docstring.** `CustomaryDayRederivationWorklistTests.cs:125` still mentions `shortcut(QUAL-BF-013)`, which closed at TASK-15051. It is history, not a live shortcut, but the tag count reads it, so 26 tags are live, not 27. Removing it is a code change, so it goes into S151's opening change (told, not asked).
- **The Ponytail trial is decided.** By the rule (`ROADMAP.md:869-890`; S148–S150 pooled against S145–S147), with M3 = 0 in all three sprints, every part reads KEEP:
  - **the review rule.** M1 pooled is 2.30 against 2.02 internal, 2.39 against 2.19 for Codex, and 1.00 against 5.33 at Step 7a: no cell rises by more than 0.5. No NOTE was hidden;
  - **the build block.** M5 = 0 in S148, S149 and S150;
  - **"Not built / not checked".** It stays: it was never empty;
  - **the shortcuts.** They were used, with no check-5 false positive.
- **The owner's answers, asked one at a time on 2026-12-20, each explained first:**
  - **Q1, the build block: (a) keep.** The SMALLEST COMPLETE CHANGE block is a standing rule, and its M5 tracking ends.
  - **Q2, the review rule: (b) keep, and make the line per NOTE at each merge a checked step.** `docs/WORKFLOW.md` Step 5c now requires it: the merge's entry counts the task's `(unproven)` marks from its review files and gives each NOTE its line with a disposition. Step 7a repeats the cross-check over the whole sprint before Codex runs. This is the checklist item S150 did not keep (item 10, `PLAN-s150.md:468-470`).
  - **Q3: both confirmed.** The "Not built / not checked" section stays, and so do the `shortcut(<tag>)` comments with CI check 5.
  - **Written into:**
    - `docs/WORKFLOW.md`: § Trial, and Steps 5c and 7a;
    - `docs/AGENTS.md`: `:268` and `:396`;
    - `ROADMAP.md` § Governance / docs: the entry is decided;
    - `docs/operations/model-routing-register.md`: the trial's measure section;
    - `docs/QUALITY.md`;
    - `docs/sprints/INDEX.md`.
- **S151's opening change (told):**
  - payroll gets `depends_on: rule-engine` with `condition: service_started` in `docker/docker-compose.yml` (OQ-K-1);
  - the closed tag's mention at `CustomaryDayRederivationWorklistTests.cs:125` is removed.
- **Teardown:** only the main checkout remains, and master is the only local branch. The 40 merged local `s150-*` and `worktree-agent-*` branches were deleted with `git branch -d`.
- **Left for the owner, untouched:**
  - Dependabot PR #88 (NuGet, 8 updates, opened 2026-12-14);
  - Dependabot PR #103 (npm, 16 updates, opened 2026-12-17);
  - the remote branch `test-panel`: one commit, `7031559b`, 2026-12-18, the owner's test-panel requirements, not on master.
    **2026-12-20, after the close (owner):** merged to master and named S151's theme (see Next action).

  OR-F7 ("focus on the system", 2026-11-30) still holds the dependency PRs.
- **The handoff is closed.**

---

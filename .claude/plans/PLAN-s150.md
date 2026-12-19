# PLAN — Sprint 150: ADR-043 stage 1 — QUAL-284 first, then the monthly norm and flex by default

**FINAL (draft 4), 2026-12-01.** Step 0b is READY on both lenses at cycle 4: Codex APPROVED (`.claude/reviews/S150-plan-codex-c4.raw.md`) and Fable APPROVED (`.claude/reviews/S150-plan-reviewer-c4.md`), with no BLOCKER and no WARNING. Fable's six NOTEs are carried as brief obligations 6-11 under the stop rule (§ "Per-task brief obligations"). From here the plan changes only by ruling, each change a "final + n" row of the revision history.

*Draft 4, 2026-12-01, by the `planner` (Opus 5.5): draft 3 with Step 0b cycle 3 absorbed — the adjudication
`.claude/reviews/S150-plan-adjudication-c3.md` (RULED, R19–R27, no owner question, with a convergence check); see
§ "Step 0b cycle 3 → draft 4" and § "Per-task brief obligations". For Step 0b cycle 4 on both lenses. Draft 3 was draft
2 with Step 0b cycle 2 absorbed (`.claude/reviews/S150-plan-adjudication-c2.md`, R14–R18; § "Step 0b cycle 2 → draft 3"). Draft 2 was draft 1 (from refinement r3.1, READY) with Step 0b cycle 1 absorbed —
the adjudication `.claude/reviews/S150-plan-adjudication-c1.md` (RULED, R1–R13), the owner's Q3 = A and the R5 trace
(`.claude/plans/s150/trace-R5-no-employed-day.md`); see § "Step 0b cycle 1 → draft 2"; it went to Step 0b cycle 2. The plan implements r3.1 as amended by those rulings and re-decides nothing in it. Where the code at HEAD disagrees with r3.1 it is a brief contradiction
(BC-n, § "Brief contradictions"); where the plan had to choose what r3.1 left open, or departs from its text, it is a
declared deviation (DV-n) for Step 0b to confirm; where a genuine fork remains it is a question (NR-n). "REF:n" below is
r3.1's line n. Every file:line this plan adds beyond r3.1's own was opened at `5b557e1e`. The per-task briefs are not
part of this draft: they are written wave by wave after Step 0b, from the ledger rows.*

| | |
|---|---|
| **Status** | **DRAFT 4**, for Step 0b cycle 4 (Codex and the internal `reviewer` on Fable 5.2). Cycle 3: Codex APPROVED (0 B / 0 W / 3 N, two unproven), Fable APPROVED-WITH-WARNINGS (0 B / 4 W / 6 N); every finding ruled (adjudication c3, R19–R27) and absorbed here; the adjudicator expects NOTE-level findings only at cycle 4, and a cycle-4 finding in the five brief-obligation classes goes to the brief, not to a cycle 5 (§ "Per-task brief obligations"). Cycle 2: Codex APPROVED (0 B / 0 W / 1 N unproven), Fable APPROVED-WITH-WARNINGS (0 B / 3 W / 7 N); every finding ruled (adjudication c2, R14–R18) and absorbed here. Cycle 1: both lenses BLOCKED (Codex 3 B / 1 W; Fable 1 B / 6 W / 7 N), ruled R1–R13, absorbed in draft 2. No code has changed. Refinement cycles used: 3 of 5 (cycle 3's findings ruled by the `adjudicator` and verified here, at Step 0b, per the Orchestrator's process decision, `docs/sprints/SPRINT-150.md:194`). |
| **Theme** | ADR-043 **stage 1**. The norm becomes a calendar month for all three agreements; every hour above it is flex; the weekly overtime rule retires; paid absence is credited with what the day was worth, never more; each institution's flex cap reaches pay (forfeit and show above it; "no flex cap configured" without one); a leaver's balance and a scheme-leaver's balance are settled in the month they leave (owner Q1 = A); paid customary and closure days are credited and shown. **First, QUAL-284 on today's weekly model** with the demo payslips frozen as the control. The evaluation marker moves twice: `weekly-timeline-v4` (W0), `monthly-norm-v1` (W2). PIN-1 is re-pinned at its seeds (47, 45) and widened. |
| **Owner rulings in force** | ADR-043's nine forks and three tender questions (S147). "Register High; S149 first" (2026-11-26), moved whole to S150 by **Q1 = (a) "Updates are S149"** (2026-11-27). **S150 Q1 = A** (2026-12-01): a balance is settled like a leaver's when HR takes someone off the flex scheme; rejoining opens at 0. **S150 Q2 = defer** QUAL-225 (the HR-entered opening balance; interim "the ledger opens at 0; an earlier balance has no way in yet"). **S150 Q3 = A, "Update bookings"** (2026-12-01, AskUserQuestion), amending the *mechanism* of S138's owner ruling OQ-2 (i), the settled-year skip: in a settled holiday year every route keeps each booking row's own days true; the year's counted `used` and the settlement itself (rows, snapshot, transfers, payouts, forfeits) stay frozen and untouched; every change is still reported on HR's SETTLED_YEAR worklist row (adjudication c1 R2). The code comment recording OQ-2 (i) (`src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeProfileEndpoints.cs:2224-2235`) is made true-now by TASK-15003. **OR-F7** (2026-11-30). Standing: reseed, don't migrate; the complete fix, without padding; owner questions one at a time, explained first; review cap 5 per lens; every review on both lenses, saved before anyone acts on it; FAIL-009 (2026-11-26): the routing guard fails closed. |
| **Orchestrator and adjudicator rulings in force** | Cycle 1: RQ-a … RQ-j (`.claude/reviews/S150-refinement-adjudication-c1.md`). O-1 (the settled-year repair is HR's settlement reversal plus one re-derivation step) and O-2 (an exit sits in the month holding the last day on the scheme) (`SPRINT-150.md:126-130`). Cycle 2: R1–R8, N-1 (a)–(c) (`…-adjudication-c2.md`). The confirmations of r3's report items 4 and 6 (`SPRINT-150.md:178-180`). Cycle 3: C3-R1 … C3-R6 (`…-adjudication-c3.md`). **2026-12-01:** the legacy-profile migrator recognises and drops a legacy `MaxFlexBalance` key by name, so `src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileMigrator.cs` is a named entry on W3's retirement allow-list, reason "names the retired legacy key in order to drop it", with no QUAL row. **Step 0b cycle 1:** R1–R13 (`.claude/reviews/S150-plan-adjudication-c1.md`), notably R2 (the settled-year pending figure absolute, rows kept true), R3 (the reversal re-derives in every mode), R4 (amends C3-R1's frozen input: the membership timeline runs to M's last day plus one, independent of employment), R5 (maximal resolved runs), R7 (cut 3 taken now) and R12 (NR-1, NR-2, NR-4 and DV-1 … DV-10 stand, DV-5 as amended). **Step 0b cycle 2:** R14–R18 (`.claude/reviews/S150-plan-adjudication-c2.md`): R14 (a writer reads its own change on its transaction: a `(conn, tx)` configuration path, the employee's own record in hand), R15 (a settled-year write emits one `EntitlementBalanceRevalued` with `UsedDelta` 0 and no `EntitlementBalanceAdjusted`), R16 (five mutation and fixture fixes), R17 (the affected set is coverage; 15080/15082; the notes), R18 (three told items). **Step 0b cycle 3:** R19–R27 (`.claude/reviews/S150-plan-adjudication-c3.md`): R19 (the Skema save's in-lock reads go through the transactional entry), R20 (four mutation fixes, M-46), R21 (the audit mapper, in 15003), R22 (one coverage method in `HrBackdateWorklistRepository.cs`, built by 15003), R23 (user creation takes the pay-inputs lock, with a STOP fallback), R24 (the transactional entry makes no pool read), R25 (`UsedDelta` 0's reason), R26 (a deterministic triggering id; one lock statement ordered by the hashed key; the user edit's fallback organisation), R27 (two told items); the convergence check's five brief obligations and stop rule. |
| **Predecessor** | S149: close `853012af`, CI GREEN `46421335263`; C-5 `5b557e1e`, CI GREEN `46449914141` (`SPRINT-150.md:9`, `:32`). |
| **Plan base** | master **`5b557e1e`** (HEAD). Working tree: only untracked planning files and `docs/sprints/SPRINT-150.md` (`git status`); no code changed. |
| **Base commit (Step 7a)** | **`853012af`**, the S149 close commit (`docs/WORKFLOW.md:38`), so `5b557e1e` falls inside S150's Step-7a diff. |
| **Orchestrator model** | **Opus 5.5 seat**, never switched (owner ruling 2026-09-29, `docs/WORKFLOW.md:500-503`). **Census:** `trace` (Sonnet). **Drafting:** `planner` (Opus 5.5). **Judgment:** `reviewer` and `adjudicator` on **Fable 5.2** (`claude-fable-5-2`, the review floor); a requirement, invariant or ruling question goes to the `adjudicator`, never the seat (S149 C-5 ruling 1, `docs/operations/model-routing-register.md:130`). **Implementation** by role name, never with a `model` override: `rule-engine`, `payroll-integration`, `backend-infrastructure` (Opus 5.5); `data-model`, `test-qa`, `ux`, `security`, `constraint-validator`, `trace` (Sonnet 5.5). **External lens:** Codex. Each tier's resolved id is read at its first spawn (`docs/WORKFLOW.md:465-470`). |
| **Refinement** | `.claude/plans/s150/REFINEMENT-s150-stage1-r3.1.md`, **READY** (REF:351-352), with its report `REFINEMENT-s150-stage1-r3-report.md` (r3 and r3.1 sections). Evidence: `census-A-pay-engine.md`, `census-B-stored-inputs.md`, `trace-N5-skema-month-diff.md`, `trace-N2-N4.md`, `trace-NB-pinned-world-moves.md`, all under `.claude/plans/s150/` (tracked). |
| **Entropy scan (Step 0a)** | Done 2026-11-30 at `5b557e1e` (`SPRINT-150.md:14`). |
| **Baseline** | S149 final (`SPRINT-150.md:15`): Unit **1864** · DemoSeed **180** · Regression **3009** (CI) · Smoke **10** · vitest **122 files / 1409** · e2e **7** · build 0 errors / **146** warnings · CA2100 **114** (CI ratchet `BASELINE` 114). Re-measured at the first GATE, never carried forward. |
| **Trials** | **The Ponytail-ideas trial, third and last measured sprint: keep or revert is read at this close** (`docs/WORKFLOW.md:286-295`; `ROADMAP.md:875-899`). The routing guard's second sprint failing closed (FAIL-009). |
| **Size** | **52 dispatch ids** (TASK-15000 … 15095 and 15098, 15099: 44 planned, two of them CUT at draft 2 (15063, 15064; cut 3, R7), and six fallout ids 15090–15095, DROPPED if unused; 15090 used in W1 (R-5a-114), 15091 and 15095 used in W2e (R-D73, OQ-W2e-2), 15092 and 15093 used in W3 (R-D91, R-D92), 15094 used for CI-M2's mutation set (R-D85); all six used; TASK-15098 and TASK-15099 added in W3, Final + 7, R-D105 and R-D106) **+ 30 paired passes** (one CUT, 15063-T; 15098-T added, Final + 7). Live: **48 ids + 32 passes**, counted as the sum of the per-wave figures below, which leave out the two fallout tasks outside the wave tables (15090, W1's `ux` fallout; 15094, CI-M2's mutation set; neither has a paired pass); **every used id: 50 + 32 passes** (the 42 planned ids not cut, all six fallout ids, and TASK-15098 and TASK-15099; R-D93, Final + 7). TASK-15096 and 15097 (CI-W2 fallout) are in the sprint log's task table, not counted here. Per wave (live): W0 7 (+5) · W1 5 (+4) · W2a 4 (+3) · W2b 2 (+2) · W2c 6 (+4) · W2d 5 (+3) · W2e 5 (+3, cuttable; 15091 and 15095 added, Final + 3) · W3 11 (+8; 15092 and 15093 added, Final + 5; 15098, 15099 and 15098-T added, Final + 7) · W4 3 (15080 is dispatched after W2a). |
| **CI budget** | 11 runs ≈ 26 h at ~2 h 20 min each: CI-W0, CI-M0, CI-W1, CI-W2a (DV-6), CI-W2, CI-M2, CI-W3, CI-W4 (the PIN-1 capture, on 15082's branch), C-2 on K, the close push, C-5's push. |

---

## Plain-language summary (read this first)

**What S150 is.** StatsTid today judges overtime week by week and pays it automatically, ignores public holidays when it
works out how many hours a person owes, and pays out flex above a cap nobody agreed. ADR-043 (the owner's S147 design)
replaces that with what the state agreements say. Stage 1, this sprint, delivers the core of it:
- **The norm is a calendar month:** 7.4 h for each working day, part-timers pro rata, minus public holidays on a
  weekday. June 2026 is 162.80 h, because Grundlovsdag (5 June) is *not* a public holiday.
- **Every hour above the norm is flex, hour for hour, for everyone.** No weekly overtime, no 50 %/100 % tiers. Hours a
  leader ordered earn nothing extra until stage 2, a named interim limit.
- **A day of paid absence is credited with what the day was worth, never more.** This is QUAL-284, and it comes first.
- **Each institution's own flex rules reach pay.** Above the institution's cap the hours are forfeited and shown; with
  no cap set nothing is forfeited and the month says so. A leaver's balance, and the balance of someone HR takes off the
  flex scheme, is settled in the month they leave (owner Q1 = A). Paid customary days off (24 December, say) are
  credited; closure days are shown with their flex debit.
- **Every demo payslip changes on purpose**, so the pay pin (PIN-1: the demo payslips frozen as a regression check) is
  re-recorded at the end, each figure first worked out by hand, and widened with hand-built cases.

**Why QUAL-284 comes first, on the old model.** If an administrator lowers a norm *backwards in time*, absence already
saved can be worth more than the day now is, and payroll credits flex nobody earned: 7.4 h of vacation
on each of June 2026's 22 weekdays, against a new 7.0 h day, give **8.8 h of free flex**. Fixing it while every other pay figure is still today's gives one
clean check, the demo payslips must not move at all, before stage 1 moves them all. The same holds for the next wave,
which only wires new inputs in. So the sprint has **two checkpoints where PIN-1 must be byte-identical** (CI-W0, CI-W1),
and only then lets it move.

**The order, and why.** One cause per checkpoint, so that a red test points at one thing:
0. **W0 — QUAL-284 on the weekly model.** One shared function hands each day's hours to its absences in a fixed order;
   the engine, the pay line, the vacation count and the screen all use it. Vacation counts are re-worked whenever a day
   changes. Settled holiday years are protected and reported, never silently changed. PIN-1 must not move.
1. **W1 — inputs, no arithmetic.** The institution's eighteen flex settings, the customary days and each person's flex
   membership are frozen into every month's proof; their editors join the "pay inputs" lock and HR's worklist. PIN-1
   must not move.
2. **W2 — the model move.** (a) The holiday calendar split and the demo's draw-free date moves; (b) the monthly core;
   (c) payroll's caps, forfeiture, leaver and scheme exit, and the stale-month check; (d) the screens and the Backend;
   (e) two cuttable extras. PIN-1 moves, and every move is recorded.
3. **W3 — retirements.** The weekly settlement machinery (F1) and every week-based setting leave the code, checked by a
   repository-wide search with a named allow-list.
4. **W4 — PIN-1 re-pinned and widened**, from six employee-months worked out by hand before the capture.
5. **W5 — records**, and the Ponytail trial's keep-or-revert reading.

**What this draft adds to r3.1, in plain words** (each is a declared deviation, a brief contradiction or a question):
- **The demo moves more than r3.1's golden table says.** The demo already writes work on 24 December 2025, because its
  holiday list lacks it; once the generator skips paid customary days, three December payslips change, not one (BC-1).
- **The demo could not be loaded between W2a and W2d** as r3.1 orders the waves: the generator stops writing work on
  24 December in W2a, but the send check only learns to count a customary day as covered in W2d. The plan moves that
  one check into W2a (DV-1, BC-2).
- **Cut 5 is struck.** All four "peripheral" items it would keep call the weekly calendar helper that the never-cut
  part of W3 deletes (BC-3; NR-2, ruled as its lean by R12).
- **The new flex columns are mirrored onto the two export events**, as S146 did for the balance itself, so the event
  stream still holds what the record holds (DV-3); the clip list and the dated exit list ride the same two events
  (NR-1, ruled as its lean by R12).
- **Three plan-level choices r3.1 left open:** the shared case table's place (beside the existing rest-check table, the
  precedent), a narrow interface so the settlement reversal can re-derive vacation use without Infrastructure reaching
  into the Backend, and the retired holiday table (DV-2, DV-4, DV-5).

**What the first plan review changed, in plain words (draft 2).**
- **A settled holiday year keeps every booking's own count true (owner Q3 = A).** Draft 1 kept a running "pending" note
  of skipped changes; the reviewers showed it drifts when a norm is changed and then changed back, and double-counts the
  first booking of someone with no earlier bookings that year. Now every route rewrites each booking's own day count as
  in an open year; only the year's counted total stays frozen, and "pending" is simply the bookings' sum minus that
  total, recomputed at every write, so it cannot drift. HR still sees every change on the worklist.
- **Re-settling a year applies those changes first, in every kind of reversal**, not only the bare one.
- **The frozen flex-membership history now covers the whole month plus one day, whether or not the person was employed
  all month**, so a mid-month hire cannot trigger a refusal its own correction could never clear; and a history entry
  that only changes the overtime regime no longer counts as a membership change.
- **On-request customary days are deferred now (cut 3)**, because the feature is under-specified; the editor stops
  offering the option in W1 and the interim is booking paid leave.
- **The six payslips are worked out by hand before CI first prints the new figures**, not after.
- **The weekly calendar helper is deleted last in W3**, after its last user, so every build gate can pass.

**What the second plan review changed, in plain words (draft 3).**
- **A change is re-worked with the change itself in view.** When an administrator saves a backdated norm, the vacation
  counts are re-worked inside the same save; the re-work now reads the configuration through that same save's
  connection, so it sees the new norm instead of the old one.
- **A booking in a settled year is recorded as "re-valued, total withheld"**, never as "balance moved", so the event
  history never claims the frozen total changed.
- **A backdated publish locks everyone it covers**, not only people who already have bookings, so a first booking
  saved at the same moment cannot slip past it.
- **Five deliberate-breakage checks were re-aimed** so each fails for its own reason, and the hand-derivation tasks got
  distinct numbers (TASK-15080 and TASK-15082) so the close check can tell them apart.

**What the third plan review changed, in plain words (draft 4).**
- **A save that had to wait behind a backdated publish works out its vacation count after the wait**, on its own
  connection, never from the figure it looked up before it queued.
- **One place answers "who does this configuration cover"**, shared with HR's worklist, and creating a new employee
  now waits for any publish in progress, so nobody can appear half-way through one.
- **The audit view of a settled-year booking shows the withheld figure**, not just "nothing changed".
- **Four deliberate-breakage checks were made independent of each other**, and the reviewers' remaining risk — how the
  checks are wired once the tests exist — is handed to the task briefs as five named obligations, checked at Step 5a.

**What it costs.** About 26 hours of CI over eleven runs, two agents at a time at most, 82 agent tasks (50 dispatch ids
and 32 paired test passes, every used id; 80 by the per-wave count, which leaves out 15090 and 15094; R-D93) if nothing
more is cut. W2e (now only the manager's cap exception) is the first thing to go if
time runs short.

---

## How the waves are built — read before the ledger

1. **Two byte-identical gates first.** No W1 merge before CI-W0 is green with PIN-1 2/2 byte-identical; no W2 merge
   before CI-W1 is green with the same. A PIN-1 red at either is a defect in the wave, fixed in the product, **never by
   re-pinning** (REF:98-99, :164, :283, :289).
2. **One cause per checkpoint.** Each CI-Wn runs on master after that wave's merges. W2 is split into sub-waves with a
   GATE between each; CI-W2a (DV-6) isolates the demo's moves from the model's in PIN-1's diff.
3. **Contract-changing backend tasks are stacked with their `ux` follow-up** (S146–S148's pattern): REGEN regenerates
   `docs/api/openapi.json` on the backend branch, the `ux` task branches from it and runs `npm run gen:api`, and the
   stack merges together, so master's `tsc` is never red between two merges.
4. **Removals that break compilation are stacked with every consumer.** The `max_flex_balance` retirement (W2c) merges
   as one stack with its DemoSeed task and its `ux` task, because `init.sql` drops a column the committed demo seed and
   the editors still write (REF:102; Fable W-D in cycle 2). The same for W3's week-based fields.
5. **Worktrees.** Every implementer, stacked `ux` task and test-only task runs with `isolation: "worktree"`, branched
   from LOCAL master (Block A's first instruction). A paired `-T` pass works on its implementer's branch after the
   implementer returns. **After each wave's merges the merged worktrees are pruned, unlinking any `node_modules`
   junction first** (merged worktrees filled the disk in S148). No `git stash` anywhere. The session cwd stays at the
   repo root.
6. **At most two Anthropic agents at once** (S149's rule, `PLAN-s149.md:89-91`); a paired `-T` counts as one; Codex
   runs do not count. Local builds and tests run **one at a time, in the foreground, `-m:2`** (a backgrounded build can
   be reaped for memory).
7. **Inside a wave the later-merging task merges master before its gate** (rebuild, re-run its suites); a test file two
   `-T` passes both touch is resolved by that rebuild, never by hand-merging assertions.
8. **Docker facts are judged only in CI.** Docker does not run on this machine; a Docker fact is "CI-pending" until a
   checkpoint run shows it green, then "CI-verified" with the run id. Smoke and e2e run only in CI. A gate that changes
   `init.sql` also applies it, **and then the committed `docker/postgres/99-demo-seed.sql`**, to a throwaway local
   PostgreSQL 16 cluster before CI, so a broken seed insert is found before the run (S148 CI-W4a lesson,
   `docs/operations/model-routing-register.md:129`; adjudication c1 R11).
9. **Generated contracts are regenerated from merged master, never hand-merged** (`docs/api/openapi.json`,
   `frontend/src/lib/api-types.ts`): where two stacks in one wave both change a contract, the later stack rebuilds on
   master after the earlier one merges, and its REGEN runs there (R10).

**Shared production files and their order** (w = wave; each task owns only the lines its row names)

| File | Tasks, in merge order |
|---|---|
| `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs` | 15003 (w0: the quota pre-check `:1928-1972`, its in-lock re-check, the touched-date re-derivation, the clear path, the settled-year event branch and its remark `:3224-3244`, R15) → 15050 (w2d: the day bound's planned figure `:2090-2125` and its `shortcut(QUAL-BF-001)` `:2112`, RQ-f, the month read's served fields `:397-512`) |
| `…/Endpoints/EmployeeProfileEndpoints.cs` | 15003 only (w0: the revaluation helper `:2120-2252`: its zero-divisor skip `:2169-2170`; its settled-year branch `:2241-2248`, which from W0 writes the row replacements and withholds only `used` (owner Q3 = A, R2); the OQ-2 (i) remark `:2224-2235` made true-now) |
| `…/Endpoints/AdminEndpoints.cs` · `PositionOverrideEndpoints.cs` · `AgreementConfigEndpoints.cs` · `ConfigEndpoints.cs` | 15004 (w0: the re-derivation inside the transactions opened at `AdminEndpoints.cs:1858`, `:2975`; `AgreementConfigEndpoints.cs:517`; `ConfigEndpoints.cs:305`; `PositionOverrideEndpoints.cs:156`, `:349`, `:492`, `:640`) → 15041 (w2c: the `max_flex_balance` lines, 26-file table) → 15051 (w2d: `ConfigEndpoints.cs` only, RQ-g's window-removal refusal) → 15072 (w3: `NormPeriodWeeks` and the thresholds in `AgreementConfigEndpoints.cs` and `PositionOverrideEndpoints.cs`) → 15098 (w3: `AgreementConfigEndpoints.cs` only: the create's and the draft save's request type, builder, validation, key check and audit rows; R-D105, R-D106) |
| `…/Endpoints/ApprovalEndpoints.cs` | 15023 (w2a: the send check `:2503-2515`, DV-1) → 15050 (w2d: comment lines only; W2d-9) → 15051 (w2d: RQ-h, an empty closure day accepted; the send check resolves the day's custom through 15050's function, W2d-16) → 15054 (w2d: the team overview's flex read `:1286-1455`) → 15071 (w3: the reopen's `PRIOR_MONTH_REOPENED` hook `:2155-2168`) |
| `…/Endpoints/CustomaryDayEndpoints.cs` | 15011 (w1: lock, worklist, void, and the `ON_REQUEST` refusal, `PaidModes` `:45`; cut 3 taken, R7) → 15051 (w2d: quota re-derivation, RQ-g) |
| `frontend/src/components/config/CustomaryDaysEditor.tsx` | 15014 only (w1: void; the `ON_REQUEST` option `:45` removed, R7) |
| `…/Endpoints/EmployeeHrFactsEndpoints.cs` | 15012 only (w1) |
| `…/Services/ConsumptionCalculator.cs` | 15003 (w0: use from the allocation) → 15050 (w2d: the planned-hours figure as divisor) |
| `…/Services/EmployeeConsumptionLock.cs` | 15003 only (w0: the multi-employee acquire, one statement ordered by the hashed key, R26) |
| `…/AuditMappers/EntitlementBalanceRevaluedAuditMapper.cs` | 15003 only (w0: `triggerKind`, the withheld use and pending-after in the details, `:27-36`, R21) |
| `…/Services/DailyNormCalculator.cs` | 15003 (w0: a transactional entry with a call-local stretch set, R14; the request cache `:234`, `:540-547` neither read nor filled by it) → 15050 (w2d, QUAL-226) → 15073 (w3: `:31`, comment only; W3-1, W3-4, R-D93) |
| `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs` | 15003 (w0: `SKEMA_SAVE`; the SETTLED_YEAR element's stored and would-be figures in `WriteForSkippedSettledYearsAsync` `:1492`; **the public coverage method**, sharing `WriteForConfigurationChangeAsync`'s matching `:1658-1700`, SQL `:1003-1027`, R22) → 15011 (w1: `CUSTOMARY_DAY_CHANGE`) → 15012 (w1: `HR_FACTS_CHANGE`, the R2 reach rule) → 15051 (w2d: the customs hand-off only: F14's set-based reads and QUAL-BF-013's narrowing; W2d-5, W2d-6) → 15060 (w2e: `FLEX_CAP_EXCEPTION_CHANGE`) → 15071 (w3: the F1 machinery: the `QUAL-209` id and its week test, `PRIOR_MONTH_REOPENED` and its writer, `SettlingMondayAfter` and its three users (the dated-write selection, the customs hand-off of W2d-6, the start-date hand-off)) → 15092 (w3: the block mechanism: `RecalcBlockedByForTrigger`, both `RecalcBlockedBy` overloads, `BackdateWorklistRecalcBlockedException` and the resolve's refusal, `ResolutionBlockedBy` and its stamp; R-D91) |
| `src/Backend/StatsTid.Backend.Api/Contracts/BackdateWorklistResponses.cs` · `…/Endpoints/BackdateWorklistEndpoints.cs` *(R-D93)* | 15003 (w0) → 15071 (w3: remarks only, `BackdateWorklistResponses.cs:14-16`, `BackdateWorklistEndpoints.cs:23-26`, `:271-272`; W3-4) → 15092 (w3: `RecalcBlockedBy` and `ResolutionBlockedBy` leave the response records; the resolve's 409 arm; R-D91) |
| `…/Infrastructure/ConfigResolutionService.cs` | 15003 (w0: a `(conn, tx)` resolution path with the same layering body as `:114-139`, R14) → 15011 (w1: the overlay of the eighteen settings in `ApplyProfileOverlay` `:202-281`) → 15041 (w2c: the legacy cap `:206-246`) → 15072 (w3: thresholds `:260-261`, `NormPeriodWeeks`) |
| `…/Infrastructure/AgreementConfigRepository.cs` · `PositionOverrideRepository.cs` · `LocalAgreementProfileRepository.cs` | 15003 (w0: one `(conn, tx)` overload of each `GetInForceAsync`, sharing the SQL text of the pool read, `AgreementConfigRepository.cs:55-67`, `PositionOverrideRepository.cs:79-83`, `LocalAgreementProfileRepository.cs:98-102`; R14) → 15041 (w2c: `max_flex_balance`) → 15051 (w2d: one read-only method in `LocalAgreementProfileRepository.cs`, RQ-g direction 1; W2d-5) → 15071 (w3: `AgreementConfigRepository.cs`'s Monday list, its summary rewritten whole, `shortcut(QUAL-BF-007)` narrowed (W3-5)) → 15072 (w3: `NormPeriodWeeks`, thresholds; the summary only if a false sentence is left) → 15098 (w3: `AgreementConfigRepository.cs` only: one in-transaction read of a draft row under `FOR UPDATE`; `UpdateDraftAsync`'s summary, comment only, T98-3; R-D105, R-D106) |
| `…/Endpoints/BalanceEndpoints.cs` | 15050 (w2d: comment lines only, `:164-173`, `:884-885`; W2d-9) → 15054 (w2d: the flex block and response, `:203-222`; W2d-17) |
| `…/Services/QuotaUseDeriver.cs` | 15050 (w2d: the custom in `DeriveDay`; W2d-1) → 15051 (w2d: one optional day filter on `RederiveIntervalAsync`; W2d-5, W2d-15) |
| `src/Infrastructure/StatsTid.Infrastructure/CustomaryDayRepository.cs` | 15050 only (w2d: one `(conn, tx)` overload of `GetByOrgAsync`; W2d-1) |
| `src/Backend/StatsTid.Backend.Api/Program.cs` | 15050 (w2d: the custom-of-the-day service's registration and the remark at `:473-475`; W2d-1) → 15060 (w2e: the exception repository, the mapper, its registered audit type; W2e-3) |
| `…/Infrastructure/SettlementReversalService.cs` | 15004 only (w0: the lock head `:165-186`; the re-derivation in every mode, after any end-date write and immediately before `ResettleSupersedingAsync` `:445`, R3) |
| `…/Infrastructure/EntitlementBalanceRepository.cs` | 15003 only (w0: the one method that sets `pending_used_delta`; a balance row created in a settled year seeds `used` 0, never the sum of rows `:266-279`, R2) |
| `src/SharedKernel/StatsTid.SharedKernel/Calendar/WeeklyContext.cs` | 15076 only (w3: deleted after its last caller is gone, R1) |
| `…/Infrastructure/LocalAgreementProfileMigrator.cs` | 15041 only (w2c: `:391-399`, `:567`, `:573`, `:583`, the retired key recognised by name) |
| `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs` | 15002 (w0: the absence lane `:4740-4768`, `CallAbsenceRuleAsync` near `:5021`, the clip list into the result) → 15013 (w1: the planner's boundary sources, the freeze, the recheck `:1935-1945`) → 15043 (w2c: the flex settlement and the record) → 15061 (w2e) → 15070 (w3: F1, and `NormPeriodWeeks` at `:4598`, `:4693`, `:4894`) |
| `…/Payroll/Services/FlexLedgerOpening.cs` | 15044 only (w2c: the walk `:253-292`, `FlexLedgerRecord` `:459-467`) |
| `…/Payroll/Services/PayrollExportService.cs` · `RetroactiveCorrectionService.cs` | 15002 (w0: the clip list on the events, NR-1's lean) → 15043 (w2c: the record's new columns and their event mirror, DV-3) → 15070 (w3: Do 7 `PayrollExportService.cs:337-341`, Q7 (b) `RetroactiveCorrectionService.cs:674`) |
| Payroll `Program.cs` | 15013 (w1: two read-only readers registered) → 15061 (w2e: the exception reader registered; W2e-9) → 15070 (w3: the `PriorMonthNotApproved` and mid-week arms; the approval reader's registration (W3-3)) |
| `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/WeeklyTimelineCore.cs` | 15000 (w0: `:154` marker, `:331-342` credit and reduction) → 15030 (w2b: replaced by the monthly core) → 15091 (w2e: `ResolvedPiece`, `FlexDay`, the day's member; W2e-1) → 15073 (w3: renamed `MonthlyTimelineCore.cs` with its class; the weekly parts deleted; W3-1) |
| `…/Rules/AbsenceRule.cs` · `RuleRegistry.cs` | 15000 (w0) → 15030 (w2b) → 15091 (w2e: `RuleRegistry.cs`'s piece mapping only) → 15073 (w3: `RuleRegistry.cs`; `AbsenceRule.cs` remarks only) → 15074 (w3: remarks only, re-anchored; W3-15) → 15093 (w3: the uncapped absence path; W3-22, R-D92) |
| `…/Rules/SupplementRule.cs` | 15021 (w2a: `DanishCalendar`) → 15030 (w2b: no lines) |
| `…/Rules/FlexBalanceRule.cs` | 15031 (w2b) → 15091 (w2e: the exception at the month-end cap test; W2e-1, R-D73) |
| `src/SharedKernel/StatsTid.SharedKernel/Models/AgreementRuleConfig.cs` | 15010 (w1: the eighteen members) → 15041 (w2c: `MaxFlexBalance`) → 15072 (w3: `NormPeriodWeeks`, `ValidNormPeriodWeeks`, thresholds `:42-43`) |
| `…/Segmentation/PlanInputs.cs` | 15010 (w1) → 15061 (w2e) |
| `…/Models/FlexEvaluationResponse.cs` · `TimelineEvaluationResponse.cs` | 15000 (w0) → 15030 (w2b: marker remark) → 15031 (w2b: the stretch result members) → 15091 (w2e: `FlexEvaluationResponse.cs` remark only) |
| `…/Models/PeriodCalculationResult.cs` | 15002 (w0) → 15043 (w2c) → 15061 (w2e: remark only) |
| `…/Events/PayrollExportGenerated.cs` · `RetroactiveCorrectionRequested.cs` | 15001 (w0, NR-1's lean) → 15040 (w2c, DV-3) → 15061 (w2e: remarks only) |
| `src/Backend/StatsTid.Backend.Api/Contracts/BalanceResponses.cs` · `src/Infrastructure/StatsTid.Infrastructure/FlexLedgerReadRepository.cs` | 15054 (w2d) → 15060 (w2e: `EXCEPTION` in the attribute and the restated meanings; W2e-3, R-D73) |
| `src/SharedKernel/StatsTid.SharedKernel/Events/BackdateWorklistRowCreated.cs` | … → 15060 (w2e: remarks, the new kind) → 15071 (w3) |
| `…/Events/BackdateWorklistRowResolved.cs` · its audit mapper | 14400 (S144) → 15092 (w3: `BlockedBy` removed; W3c-1) |
| `frontend/src/components/BalanceSummary.tsx` · `frontend/src/pages/approval/TeamOversigt.tsx` | 15053 (w2d) → 15062 (w2e: the `EXCEPTION` line; the action in the expanded row; W2e-10) → 15095 (w2e: reuses the component, `TeamOversigt.tsx` untouched) |
| `src/RuleEngine/StatsTid.RuleEngine.Api/Contracts/EvaluateTimelineRequest.cs` | 15091 (w2e: `FlexCapException` on the piece; W2e-1) → 15073 (w3: remarks only; W3-1, R-D93) |
| `src/RuleEngine/StatsTid.RuleEngine.Api/Contracts/EvaluateAbsenceRequest.cs` *(R-D93)* | 15000 (w0) → 15030 (w2b) → 15074 (w3: the remark `:16-19` only; W3-15) → 15093 (w3: a request without configuration and worked hours refused; R-D92) |
| `docker/postgres/init.sql` (Orchestrator-approved, reseed) | 15001 (w0: `entitlement_balances` `:1876-1887`, the pending column) → 15010 (w1: customs and HR-facts void status) → 15023 (w2a: `danish_public_holidays` `:165-170` and its seeds, DV-5) → 15040 (w2c: `payroll_export_records` columns and the CHECK at `:4889-4893` and `:5410-5417`; the 1:1 cash value at `:928` unless cut 2) → 15041 (w2c: `max_flex_balance` `:915`, `:1507`, `:1709`, `:1748`, the seeds, `role_config_overrides` `:2690-2691`) → 15060 (w2e) → 15072 (w3: `norm_period_weeks` `:1504`, `:1710`, `:1749`, the threshold columns and seeds) → 15092 (w3: `hr_backdate_worklist.resolution_blocked_by` and its CHECK clause, both places; the S144 `ADD COLUMN` removed; R-D91) |
| `tools/StatsTid.DemoSeed/**` and the generated `docker/postgres/99-demo-seed.sql` | 15022 (w2a) → 15045 (w2c) |
| `frontend/src/hooks/useSkema.ts` | 15005 (w0: `computeDayDiffs` `:1167-1190`) → 15052 (w2d) |
| `frontend/src/pages/admin/opfoelgning/WorklistList.tsx` | 15005 (w0) → 15014 (w1) → 15062 (w2e) → 15075 (w3) |
| `tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json` (new; a test file, listed because three passes add to it) | 15000-T (w0, creates) → 15003-T (w0, the use column) → 15050-T (w2d, the custom, closure and membership rows) |
| `tests/StatsTid.Tests.Regression/Concurrency/PayInputsLockCensusTests.cs` | 15004-T (w0) → 15011-T → 15012-T (w1) → 15051-T (w2d: the customs row becomes re-deriving; W2d-17) → 15060-T (w2e) |

| Wave | Tasks (parallel within a wave unless an order is stated) | Gate before the next wave |
|---|---|---|
| **W0** | 15000 + -T first (the shared function and the case table) → 15001 + -T → {15002 + -T, 15003 + -T} → REGEN → 15005 (stacked on 15003) → 15004 + -T → 15006 | GATE after each → **CI-W0** (PIN-1 byte-identical) → **CI-M0** |
| **W1** | 15010 + -T first → {15011 + -T, 15013 + -T} → 15012 + -T → REGEN → 15014 (stacked on both writers) | GATE after each → **CI-W1** (PIN-1 byte-identical) |
| **W2a** | **15020 first and alone** (the fingerprint, captured on the unchanged generator) → 15021 + -T → {15022 + -T, 15023 + -T} | GATE (the fingerprint, locally) → **CI-W2a** (DV-6) |
| **W2b** | 15030 + -T → 15031 + -T | GATE |
| **W2c** | 15040 + -T → the retirement stack (15041 → 15041-T → 15045 → REGEN → 15042; one merge) → 15043 + -T → 15044 + -T | GATE after each |
| **W2d** | **Merge order, serial (R10):** 15050 + -T → REGEN → 15052 (stacked; merged with 15050) → 15051 + -T → 15054 + -T → REGEN on merged master → 15053 (stacked after 15052's merge). Dispatch may overlap only where the files are disjoint. **15080** (dispatched after W2a merges) is returned before CI-W2 is pushed | GATE after each → **CI-W2** (read against 15080) → **CI-M2** |
| **W2e** (cuttable) | (15060 + -T → REGEN → 15062, one stack) ∥ (15091 + -T) → 15061 + -T, then 15095 after 15062 (W2e-1, W2e-2; R-D73; OQ-W2e-2). **15063, 15064 and 15063-T are CUT** (cut 3, R7). W2e merges before CI-W2, or CI-W3 names it as a second cause (R11) | rides CI-W2 if merged before it, else **CI-W3** |
| **W3** | 15073 + -T → 15070 + -T → 15071 + -T → **15076** (`WeeklyContext.cs` and its tests deleted; gate `git grep -n "WeeklyContext\b" -- src tests` prints nothing; R1) → the field stack (15072 → 15072-T → 15092 → 15092-T → REGEN → 15075; one merge; 15092 + -T by R-D91) → **the TASK-15098 stack** (15098 → 15098-T → REGEN → 15099; one merge; R-D105, R-D106; from master after the field stack's merge) → 15074 + -T (unless cut 6) → 15093 + -T (R-D92; lapses if cut 6) | GATE + RETIRE-CHECK (+ BLOCK-CHECK at the field stack's GATE, W3c-14) → **CI-W3** |
| **W4** | 15081 (the fixture) → 15082 on its own branch (canonical v2, the oracle test, the goldens removed) → **CI-W4 on 15082's tip** (capture; the fixture green) → O-14 commits the capture **onto 15082's branch** → 15082 merges with its goldens | GATE → C-1 … C-5 |

---

## The proof design — what holds the sprint honest

*Plain language:* a sprint that changes every payslip on purpose has no unchanged control after its second checkpoint.
So the proof is built in layers: two checkpoints where nothing may move; one table of worked cases that both pay and
the screen must agree with; a fingerprint that proves the demo generator drew no new random number; six payslips worked
out by hand before the system is allowed to produce them; and a list of deliberate breakages, each of which a new test
must catch.

### P-1. The two byte-identical gates (CI-W0, CI-W1)

PIN-1 (`DemoPayLinesPinTests.World20260115_December2025_EqualsGolden`, `…World20260715_June2026_EqualsGolden`; the
comparison `tests/StatsTid.Tests.Regression/PayPin/DemoWorldPayRun.cs:184-211`) must stay **2/2 green on the unchanged
golden files** at CI-W0 and CI-W1.
- **Why W0 cannot move it (REF:164).** Every demo absence is 7.4 h (`tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs:594`)
  on a day the work builder leaves empty (`AllocatedMonthBuilder.cs:89-91`), and it passed the save's day bound when it
  was loaded after the person's profile (`DemoLoader.cs:521` before `:574`); on the weekly core a holiday is still worth
  7.4 h (`DayNorm` ignores holidays). So for every demo day room = stored, the clip list is empty and the screen total
  equals the cells.
- **Why W1 cannot move it.** W1 freezes inputs and wires writers; no arithmetic reads them before W2 (REF:99, :166-175).
- **A red at either gate is a defect in the wave**, never a re-pin. The two golden files are in Block G's frozen list
  until TASK-15082.

### P-2. The shared case table (both C# lanes and vitest)

*Plain language:* one file of worked days ("on a 7.0 h day, 3.7 h sick and 3.7 h vacation give vacation 3.3 h and
0.4714 days") that the engine, the vacation counter and the browser are each tested against, so the three cannot drift.
- **Place (DV-2):** `tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json`, beside
  `rest-parity-scenarios.json`, which vitest already reads through `import.meta.glob`
  (`frontend/src/hooks/__tests__/restParity.test.ts:91`; the S148 precedent). `test-qa` owns the file; `ux` reads it.
- **Shape (schema 1, 15000-T):** each case names `planned`, `workedEntries`, `workedIntervals` (as clock periods),
  `customHours` (0 before W2), `closure`, `onFlexScheme` (W2d) and the rows (`type`, `stored`, `fullDayOnlyFlag`), and
  expects each row's `allocated` and `use` (4 dp), the day's credited total and the screen's day difference.
- **Readers:** the engine lane `DayAllocationCaseTableTests` (15000-T: `DayAllocation.Allocate` and the core's per-day
  credit); the Backend lane `QuotaUseCaseTableTests` (15003-T: the use derivation); vitest `dayAllocationParity.test.ts`
  (15005: `computeDayDiffs`' day total and difference). `ScreenParityTests` (`tests/StatsTid.Tests.Unit/Rules/ScreenParityTests.cs`)
  gains the over-bound day (W0) and the W2d rows.
- **Rows required, from r3.1:** the register's day (7.4 h stored, 7.0 h planned → 7.0); vacation 3.7 + special
  holiday 3.7 on a 3.7 h day → 3.7 / 1.0 and 0 / 0 (REF:274); sick 3.7 + vacation 3.7 on a 7.0 h day → vacation 3.3 h /
  0.4714; unpaid leave after credits; a care day after a raise to 40 h → 8.0 h / 1.0; the zero-use day (sick 3.7 +
  vacation 3.7, planned 3.7 → vacation 0 / 0, no line) (REF:275); entries 3.33 against intervals 3.3333 (REF:281);
  a flagged other type (`VACATION` with `fullDayOnly`) after a raise → stored hours, not the room (N-D, REF:144). **W2d
  adds (15050-T):** a whole-day custom with 3 h typed → credit 4.4, difference 0; a 3.7 h custom with 5 h typed → credit
  2.4, difference 0; saved work cleared on a custom day → the credit rises; an empty closure day → −norm; an off-scheme
  day → not flagged (REF:144, :314-315).
- **Rounding, stated so the lanes cannot disagree:** worked hours are rounded with the send gate's rule,
  `AllocationBalance.Round` (`src/Backend/StatsTid.Backend.Api/AllocationBalance.cs:86`, `Math.Round(x, 2)`, half to
  even); the browser's `round2` is half-up (`frontend/src/hooks/useSkema.ts:705`). They agree on every reachable value:
  interval minutes ÷ 60 never end in a third-decimal 5, and entries are stored at 2 dp. No table row may sit on a
  midpoint; a test author who finds a reachable one stops and reports it.

### P-3. The draw fingerprint (W2a)

*Plain language:* the demo generator is driven by a seeded random-number sequence; if the date-move change drew one
extra number, every later choice in both pinned worlds would shift and the re-pin would be measuring a different world.
- **What:** for each pinned world (seed 47 at 2026-01-15; seed 45 at 2026-07-15, `PinnedWorlds.cs`), the generator's
  manifest serialised canonically **minus** absence dates, work time and allocations, and **minus the config stage**
  (local profiles, customs, HR facts), so W2c's emitter change cannot move it (REF:109).
- **When:** TASK-15020 captures both as literals **on the unchanged generator**, alone and first in W2a; frozen from its
  merge (Block G). After TASK-15022 they must be byte-identical (REF:316). `DemoPinSeedSelectionTests` stays green.
- **Mutation:** M-17 (the move made inside the picking loop) must turn both red.

### P-4. The independent oracle (W2 figures, W4 text; R8)

*Plain language:* the six payslips are worked out by hand **before** CI first prints the new figures, so the hand
figures check the system rather than copy it.
- **The six employee-months** (census A § 7): world 47, December 2025: `demo_styx1_0001`, `0003`, `0016` (AC); world 45,
  June 2026: `0018`, `0023` (AC), `0028`.
- **TASK-15080 — the figures, before CI-W2.** A `test-qa` agent (not the `rule-engine` implementer of 15030/15031) is
  dispatched **after W2a merges** and returns **before CI-W2 is pushed**. From the generator's manifest it derives, per
  person, on the moved dates: `0016`'s vacation Mon 29 Dec 2025 (not Fri 26 Dec); `0023`'s Mon 8 Jun 2026 (not Fri 5 Jun)
  (REF:239); **no generated work on 24 December 2025 for `0001`, `0003`, `0016`** (BC-1). Each derivation states the
  month norm (December 2025: 23 weekdays − 25 and 26 Dec = 21 × 7.4 = **155.40 h**; June 2026: 22 × 7.4 = **162.80 h**),
  the custom's credit (24 Dec, 5 Jun: 7.4 h each), worked hours, credited absence, the closing, the cap state
  (`WITHIN_CAP` expected: the demo cap is 37 h, `ConfigStageSeed.cs:26`) and the stretches text. **Its brief forbids
  reading the sprint log's recorded PIN-1 texts or any CI output**, naming the paths (`docs/sprints/SPRINT-150.md`,
  `.claude/reviews/**`, CI artifacts), since a worktree alone does not hide a tracked sprint log; its report states that
  it read none of them. The Orchestrator logs the figures in the sprint log before CI-W2 is pushed (O-13); CI-W2's printed text is
  read against them (O-10).
- **TASK-15082 — the text, in W4.** From 15080's figures it assembles the canonical v2 text (DV-7) as the expected
  files (the cells 15080 did not derive, each line's wage type, rule id, amount and period and the header's counts, it
  derives by hand from a named input that is never the system's printed output, and labels them identifier cells:
  pinned, not independently verified; W4-2) and writes `PinOracleTests.GoldenEqualsHandDerivation`, which asserts each golden file equals its hand-derived
  text; it removes the two old golden files on its own branch.
- **No interim state on master (R11).** CI-W4 runs on 15082's tip, where the goldens are absent, so PIN-1 prints the
  capture; O-14 commits the capture **onto 15082's branch**, after the capture has been compared with the hand texts in a
  detached worktree and found equal (W4-11), and 15082 merges with its goldens. Between the removal and
  O-14 — on that branch only — `PinOracleTests` fails with a named "awaiting capture (O-14)" message, never skips; on
  master it always has its golden. A difference between golden and derivation is a STOP: the derivation or the product
  is wrong, and which one is ruled before anything is re-captured.

### P-5. The golden-move table (r3.1's, corrected)

*Every persisted golden moves only in the task named here, re-captured by deleting the data file, running its fact and
copying the capture unedited, with the diff in the task's report. Anything else that moves is a regression (Block G).*

| Golden | W0 | W1 | W2a | W2c | W2e (if built) | W3 | W4 |
|---|---|---|---|---|---|---|---|
| **G1** events (`tests/StatsTid.Tests.Unit/Serialization/Goldens/G1-events.golden`, every optional member set, `G1EventSerializerGoldenTests.cs:53-54`) | 15001-T: `EntitlementBalanceRevalued`'s `TriggerKind` and its withheld-use and pending-after members (R2); `ClippedAbsences` on `PayrollExportGenerated` and `RetroactiveCorrectionRequested` (NR-1, R12) | 15010-T: `SegmentManifestCreated` (the eighteen settings in its config runs, membership on the piece, the membership timeline to the month's end plus one day (R4), customs on the run) | — | 15040-T: the two export events mirror the record's new members (**DV-3**) and carry the dated exit list (NR-1); then 15041-T: the three role-override events lose `maxFlexBalance`, `normPeriodWeeks`, and `SegmentManifestCreated` loses `MaxFlexBalance` | 15060-T: the exception's events; 15061-T: `SegmentManifestCreated` (the exception on the piece) | 15072-T: `SegmentManifestCreated` (`NormPeriodWeeks`, thresholds gone); then 15092-T: `BackdateWorklistRowResolved` loses `blockedBy` (its two lines; W3c-1) | — |
| **G4** plan inputs (`G4PlanInputsGoldenTests.cs:28`) | — | 15010-T | — | 15041-T | 15061-T | 15072-T | — |
| **G2, G3, G5** | never | never | never | never | never | never | never |
| **PIN-1** pay goldens | byte-identical (gate) | byte-identical (gate) | **red by design**: world 47 — `0016`'s vacation 26 → 29 Dec and 24 December's generated work gone for `0001`, `0003`, `0016` (BC-1); world 45 — `0023`'s vacation 5 → 8 Jun. Actual text recorded at CI-W2a | red by design (the model, W2b–W2d; recorded at CI-W2, read against 15080) | — | red by design; **expected diff against CI-W2's text: none** (R11: 15073 changes what `NORM_CHECK_37H` reports, not the line values or rule ids the canonical text holds; both pinned months open on a Monday, so F1's context days never reached them; W2e, if it rides CI-W3, moves no demo month: no exception exists there) | 15082 removes both files on its branch; CI-W4 captures there; O-14 commits there |
| **DemoSeed goldens and the committed seed** (`CommittedDemoSeedTests`, `GoldenLegacyPinTests`, `99-demo-seed.sql`) | — | — | 15022 regenerates the seed by the tool; 15022-T re-captures any golden the moves or the customs skip change | 15045: the legacy column gone | — | — | confirmed unchanged since W2c (re-captured only if W3 moved one, with its diff) |
| **The draw fingerprint** (new) | — | — | captured by 15020; byte-identical across 15022 | unchanged | — | unchanged | unchanged |

G1 thus moves in **six tasks across four waves** (r3.1 counted four moves; W2c holds two tasks that each change it,
REF:111, :338; W3 holds two since W3c-1, 15072-T and 15092-T). G4 moves three times (W1, W2c, W3), four with W2e.

### P-6. The existing pins and the suite counts

- **Unchanged and green throughout:** `DemoPinSeedSelectionTests`,
  `SegmentSerializationParityTests`, `TokenPathPinTests`, `PasswordHashPinTests`, G2, G3, G5.
- **Re-pinned on purpose, each named in its task:** `BareSettlementReversal_DoesNotWait` becomes "waits first, shared,
  holds nothing else" (15004-T; REF:152, r3 report item 1); `EvaluationModelMarkerTests` and the twelve files that hold
  the literal `weekly-timeline-v3` (`git grep -l "weekly-timeline-v3" -- src tests`: 2 under `src`, 10 under `tests`;
  BC-5) move to v4 (15000-T) and later to `monthly-norm-v1` (15030-T); **PIN-2**
  (`ConfigSeedParityTests.EveryCompiledAgreementOkPosition_DatabaseConfigEqualsCompiled`): its position check becomes
  set equality between the compiled override keys and the seeded ones, both empty after 15072 (15072-T; W3-13); its
  agreement arm is unchanged.
- **Counts:** each suite's count at C-2 equals S149's (Unit 1864 · DemoSeed 180 · Regression 3009 · Smoke 10 · vitest
  1409 · e2e 7) or each difference is explained by name, task by task (REF:329).

### P-7. Gates that could go quiet

1. **PIN-1 is red by design from CI-W2a to CI-W4.** For that stretch it cannot catch a regression. Mitigation: at
   CI-W2a, CI-W2 and CI-W3 the Orchestrator records the printed actual text and diffs it against the previous run's,
   naming every changed line's cause (O-10); from CI-W2 on, the text is also read against 15080's hand figures (R8),
   and CI-W3's expected diff against CI-W2 is none (P-5). An unexplained line is a STOP. **What CI-W2 can check (R17):**
   PIN-1's v1 text carries pay lines and opening/closing only, so CI-W2 checks the worked hours, the credited lines and
   the closing; the month norm, the custom's credit, the cap state and the stretches are first checked at CI-W4 (v2),
   against figures logged before CI-W2 (O-13), so they stay independent: the cap state and the stretches as record
   columns; the month norm as `result_norm`, the calculation answer's figure, because the record stores no norm; the
   custom's credit by arithmetic on the same text, asserted by `PinOracleTests` on the hand side (W4-1). An absence's own
   day is on no pay line, so the moved dates stay checked indirectly, as R-5a-126 states (W4-5).
2. **The retirement search runs locally** (RETIRE-CHECK, merge checklist item 3) with `git grep`, not in CI; it runs at
   W3's GATE and on K, and its output goes in the sprint log.
3. **Vitest 5's on-disk module cache hides a mutation** unless `VITEST_FS_MODULE_CACHE=false` is set for the run (Block A).
4. **A Docker fact can be skipped silently** by a category filter: every checkpoint reads the trx files by name and
   counts executed facts (§ CI).
5. **A CI-M run passes vacuously** if a mutation does not apply: each CI-M branch's diff is read before the push, and
   the run must show exactly its frozen list red.
6. **A mutation can hide behind another in the same run (R9).** In every CI-M run each mutation has at least one red
   that no other mutation in that run produces, by a direct assertion on the value it breaks (M-10's fact asserts the
   pending value after the clear; M-20 has its own 15013-T unit fact on the frozen timeline's rows). The `-T` pass names
   that unique red in its report; the Orchestrator checks the frozen lists for overlap before pushing, and a mutation
   with no unique red moves to a separate run rather than being recorded as proved.

### The mutation list

*Where each runs:* a local mutation runs in a detached worktree at the task's reviewed tip (Block A, kind N); a frontend
mutation runs in the task's own worktree by the patch method with `VITEST_FS_MODULE_CACHE=false`; a Docker mutation is
listed by the `-T` pass (which facts it expects red) and run by the Orchestrator in a CI-M evidence run on a throwaway
branch that never merges. The sha used is recorded in the task's merge row.

| Id | Task (tip) | Mutation (keep the API, break one behaviour) | Expected red | Where |
|---|---|---|---|---|
| M-1 | 15000-T | `DayAllocation.Allocate` grants each row its stored hours (the `min` against the room dropped) | the table's over-bound rows (engine lane); `ScreenParityTests` over-bound day | local |
| M-2 | 15000-T | quota types allocated before non-quota credit types | "sick 3.7 + vacation 3.7 on a 7.0 h day → vacation 3.3" | local |
| M-3 | 15000-T | the full-day-only set includes `VACATION` | the flagged-other-type row | local |
| M-4 | 15000-T | worked hours not rounded to 2 dp | entries 3.33 vs intervals 3.3333 | local |
| M-5 | 15000-T | `AbsenceRule` emits a line for a row allocated 0 | the zero-use row's "no line" | local |
| M-6 | 15000-T | unpaid leave reduces the norm by its stored hours | "unpaid leave bounded after credits" | local |
| M-7 | 15003-T | use = stored ÷ planned instead of allocated ÷ planned | the Backend lane's use column | local |
| M-8 | 15003-T | the quota gate applied to a re-derived rise | `ClearingMistakenWork_RaiseUngated_RemainingNegative` | CI-M0 |
| M-9 | 15003-T | in a settled year the gate reads frozen `used` without pending | `SecondSaveBeyondRemaining_RefusedWithOrdinaryQuotaError` | CI-M0 |
| M-10 | 15003-T | a clear in a settled year does not re-set pending | `ClearInSettledYear_PendingEqualsRowsSumMinusUsed` (asserts the pending value after the clear, R9) | CI-M0 |
| M-11 | 15004-T | the reversal re-derives but leaves pending | `BareReversal_UsedEqualsWouldBe_PendingZero` (pending from a Skema save into a YEAR_END-settled year, a spec literal; R20) | CI-M0 |
| M-12 | 15004-T | the bare reversal takes `employee-` before the pay-inputs lock | `BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse` | CI-M0 |
| M-13 | 15004-T | the publish skips the re-derivation | `QuotaUseWriterCensusTests.AgreementConfigPublish_Rederives` | CI-M0 |
| M-14 | 15005 | `computeDayDiffs` sums absence cells unbounded | vitest over-bound row; `dayAllocationParity` | local |
| M-15 | 15005 | the screen's full-day-only test reads the served `fullDayOnly` flag | the flagged-other-type vitest row | local |
| M-16 | 15012-T | the reach lists from the write's date, not one day before the earliest differing day | the in-place-update and void kinds of `HrFactsReachTests` | CI-M2 |
| M-17 | 15022-T | the date move made inside the picking loop (an extra draw on a collision) | the fingerprint, both worlds | local |
| M-18 | 15022-T | a moved-to day may equal an original pick | `MovePass_NeverLandsOnAnOriginalPick` | local |
| M-19 | 15013-T | customs left out of the recheck | `CustomEdit_TripsTheRecheck` | CI-M2 |
| M-20 | 15013-T | the frozen timeline cut at M's first day (draft 1's window) | its own unit fact `FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne` (asserts the frozen rows, R9) | local |
| M-21 | 15021-T | `DanishCalendar` keeps Grundlovsdag | June 2026 = 162.80 h | local |
| M-22 | 15021-T | the month norm also subtracts a holiday on a weekend | December 2027 (25 Dec a Saturday) by hand | local |
| M-23 | 15031-T | the exit-deficit term's sign flipped | the identity on the negative-exit fixture | local |
| M-24 | 15031-T | the month-end cap test applied to the first stretch | intra-month on → off → on (closing +5 h) | local |
| M-25 | 15040-T | the CHECK's `LEAVER`-closing clause dropped (both places) | `LeaverWithNonZeroClosing_RefusedByCheck` | CI-M2 |
| M-26 | 15044-T | the walk compares P's stretches only | the "deep" and "interior, old" cases, **each changing a month other than S** (R16) | CI-M2 |
| M-27 | 15044-T | the stretches built with employment dates | `EmploymentDateCorrection_UnchangedMembership_RefusesNothing` | CI-M2 |
| M-28 | 15044-T | the ledger-start month S left out of the comparison | `ChangeInsideLedgerStartMonth_NamesS`, **the calculated month being S+1** (R16, so M-26 cannot produce it) | CI-M2 |
| M-29 | 15043-T | a wholly off month written as a raw record | `OffMonth_OffSchemeZeroZero_RejoinChains` | CI-M2 |
| M-30 | 15041-T | the migrator still copies the cap | `ProfileMigrationTests` (the retired-key facts) | CI-M2 |
| M-31 | 15052 | the custom's credit taken from a served, already clipped figure | the C3-R3 vitest rows | local |
| M-32 | 15052 | the flagged total sums every day | the wholly-off-month vitest row | local |
| M-33 | 15052 | an empty closure day skipped | the closure vitest row | local |
| M-34 | 15050-T | the day bound reads the § 7 nr. 2 day on a holiday | `PaidAbsenceOnHoliday_Refused` (RQ-f) | CI-M2 |
| M-35 | 15073-T | `NORM_CHECK_37H` reports the weekly norm | its month-norm fact | local |
| M-36 *(draft 2, R2)* | 15004-T | a dated writer leaves the rows unrewritten in a settled year (the helper's settled branch skips the replacements, as at HEAD) | `SettledYearLocalProfileAThenB_RowsAndPendingAtEachStep` (driven by two local-profile writes, not the publish, so M-13 cannot produce it) | CI-M0 |
| M-37 *(draft 2, R2)* | 15003-T | a balance row created in a settled year seeds `used` from the sum of rows | `FirstSaveIntoSettledYearWithoutBalanceRow_UsedZero_PendingOne_NextBookingFits` (asserts `used` = 0) | CI-M0 |
| M-38 *(draft 2, R5; re-aimed at draft 3, R16)* | 15013-T | the frozen timeline makes one run per HR-facts row (the maximal runs are 15013's; 15043's builder only cuts) | `FrozenTimeline_RegimeOnlyRow_OneRun`, `FrozenTimeline_NullToExplicitOn_OneRun` | local |
| M-39 *(draft 2, R11)* | 15051-T | replay re-reads live customs instead of the frozen list | `ReplayAfterLiveEditsTests` (AC-2.14) | CI-M2 |
| M-40 *(draft 2, R3; re-aimed at draft 3, R16; draft 4, R20)* | 15004-T | the re-derivation runs in bare mode only | **unique:** `ReverseAndSupersede_SuccessorUsedEqualsWouldBe` (the successor's used only, a spec literal, its pending from a Skema save into a YEAR_END-settled year, which M-36 does not touch); **shared with M-11:** `ReverseAndSupersede_PendingZero`; `TerminationSupersede_BalanceUsedEqualsRowsSum` asserts a literal but is no longer counted as its unique red (its colour under M-11, M-36, M-40 stated in 15004-T's report) | CI-M0 |
| M-41 *(draft 2, R4)* | 15043-T | M's stretches built from the employed pieces, not the frozen timeline | the builder's unit fact `Stretches_FromTimelineNotPieces_MidMonthHire` | local |
| M-42 *(draft 2, R5 trace)* | 15044-T | the stretch comparison also visits months with no EMPLOYED day | `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c`, **its fixture exporting the month first, then saving the membership change and the date correction** (R16) | CI-M2 |
| M-43 *(draft 2, R7)* | 15030-T | the core credits every frozen custom whatever its mode | `FrozenOnRequestCustom_CreditsNothing` | local |
| M-44 *(draft 3, R14)* | 15003-T | the derivation reads configuration through the pool path instead of `(conn, tx)` | `TransactionalDerivation_UsesTransactionConfig` | local |
| M-45 *(draft 3, R15; draft 4, R20)* | 15003-T | a settled-year posted row emits `EntitlementBalanceAdjusted` as in an open year (the emitted event only, never `used`) | its frozen list is the two event facts: `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted`, `SettledYearSequence_EachStepEmitsRevaluedWithheld_NoAdjusted` | CI-M0 |
| M-46 *(draft 4, R20)* | 15003-T | the transactional entry uses the request's stretch set | `TransactionalDerivation_IgnoresRequestStretchCache` (only that fact) | local |
| M-47 *(draft 4, R19)* | 15004-T | the Skema save's in-lock read goes back on the request path | `SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm` | CI-M0 |

W1's Docker mutations (M-16, M-19) ride CI-M2 on a branch at CI-W2's base, the code they mutate being unchanged since
W1. **CI-M0** carries M-8 … M-13, M-36, M-37, M-40, M-45, M-47; **CI-M2** carries M-16, M-19, M-25 … M-30, M-34, M-39, M-42
(M-38 left it at draft 3: it is now a local 15013-T mutation, R16). The two Docker facts `RegimeOnlyEdit_RefusesNothing`
and `NullToExplicitOn_RefusesNothing` stay in 15044-T with no mutation claim. W2e and W3 have no CI mutation run; their Docker pins are F facts whose red was observed on the base.

---

## The merge checklist — every task, paired pass and stack

1. **Report read.** "Brief contradictions", "Declared deviations", "Not built / not checked", "Found, not fixed",
   "Shortcuts taken" each dispositioned: factual ones by the Orchestrator; a requirement, invariant or ruling question
   to the `adjudicator`.
2. **Build.** 0 errors. Warnings reported against **146**, each new one by rule id and project. **CA2100 ≤ 114.**
3. **GOLDEN-CHECK and RETIRE-CHECK.** `git diff --stat <the wave's base> HEAD -- tests/StatsTid.Tests.Unit/Serialization/Goldens tests/StatsTid.Tests.Regression/PayPin/Golden tests/StatsTid.Tests.DemoSeed/Golden docker/postgres/99-demo-seed.sql tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs`
   lists only what § P-5 allows the merged task. **From TASK-15082's reviewed tip on (W4-4):** `tests/StatsTid.Tests.Regression/PayPin/HandDerived` is unchanged against the tip logged at O-14a, unless a recorded ruling names the cell. **From W3's GATE on**, RETIRE-CHECK: `git grep -n -i -E "max_?flex_?balance|overtime_?threshold|norm_?period_?weeks|WeeklyContext|PriorMonthNotApproved|agreement-change-mid-week|PRIOR_MONTH_REOPENED|PriorMonthReopened|SettlingMondayAfter|NORM_CHECK_MULTIWEEK|EffectiveNormPeriodWeeks|prior-month-not-approved" -- src frontend/src docker tools tests`
   prints only the allow-list's files (§ "The retirement censuses"): at each W3 stack's GATE every hit is attributed to a
   later named W3 task or an allow-list entry; from the field stack's GATE on it prints only the allow-list (W3-12).
   **BLOCK-CHECK (W3c-14), at the field stack's GATE and on K:** `git grep -n -i -E "worklist-recalc-blocked|RecalcBlockedBy|resolution_?blocked_?by" -- src frontend/src docker tools tests`
   prints only the file that holds AC-3.7's schema fact, which names the column in order to prove it absent. At
   TASK-15092-T's tip `frontend/src` still has hits; they are TASK-15075's. **And at TASK-15093's stack (W3c-14):**
   `git grep -n -E "GetNormCreditHours|GetNormReductionHours|RequestWithoutConfig_Still200" -- src tests` prints nothing (narrowed by R-D113; "Final + 9": the bare `Still200` also matched three unrelated test names).
4. **Step 5α — `constraint-validator`** on `git diff <base>...<branch>`; scope = the task's authorized files (a stack:
   the union; any `src/**` change in a `-T` pass's own commits is a violation).
5. **Security consult** where marked: a `security` spawn, told it is read-only, reads the brief and the diff, returns
   the negative-test list and any residual; saved as `.claude/reviews/S150-TASK-<n>-security-consult.md`.
6. **Step 5a — internal lens** (`reviewer`, Fable 5.2), saved as `.claude/reviews/S150-TASK-<n>-5a-reviewer.md`
   **before acting**. An `(unproven)` NOTE is recorded with its evidence requirement.
7. **Step 5a — Codex** on the rows marked: `codex exec "<prompt naming <base>..<tip>>" < /dev/null --output-last-message <file>`,
   saved as `.claude/reviews/S150-TASK-<n>-5a-codex.md` (+ `.log`). If its sandbox blocks its shell, the inlined-source
   fallback, and the verdict says so.
8. **Merge, then GATE** on master; the sprint-log row `task · branch · build · 5α · consult · 5a-R · 5a-C · mutation
   sha · merged sha`; the handoff row. **An empty 5α or 5a cell blocks the merge.** Cap: 5 cycles per lens per task.
9. **Shortcuts (PAT-032)** registered and re-tagged in the same merge; the code's `shortcut` comments checked both ways;
   a retired shortcut's comment and register row closed together (QUAL-BF-001 at 15050, QUAL-BF-007 narrowed at 15071 (the weekly norm's Monday rule; ADR-043 item 18),
   QUAL-262's pipeline site at 15074, QUAL-BF-009 narrowed at 15012).
10. **M4 and M5 at merge:** every `(unproven)` NOTE either lens raised is written into the task's sprint-log entry with
    its evidence requirement and disposition; every M5 line names its cause (the block, the brief or the implementer;
    S149 C-5 ruling, `SPRINT-150.md:12`).
11. **Catalog rows:** each new **or changed** event's `docs/operations/audit-projection-catalog.md` row (R21: `EntitlementBalanceRevalued`'s new members at 15001/15003's merge), written by the Orchestrator in
    the same merge (the agent reports it).
12. **Wave end:** prune the wave's merged worktrees, unlinking `node_modules` junctions first; `git worktree list` shows
    only the main checkout before the next wave dispatches.

| Task | 5α | Security consult | 5a internal | 5a Codex (category) |
|---|---|---|---|---|
| 15000 + -T, 15030 + -T, 15031 + -T, 15021 + -T, 15073 + -T, 15091 + -T, 15093 + -T (R-D92) | ✓ | — | ✓ | ✓ legal rule logic |
| 15001 + -T, 15010 + -T, 15040 + -T | ✓ | — | ✓ | ✓ schema |
| 15002 + -T, 15013 + -T, 15043 + -T, 15044 + -T, 15061 + -T, 15070 + -T | ✓ | — | ✓ | ✓ payroll export / retroactive corrections |
| 15003 + -T | ✓ | — | ✓ | ✓ legal rule logic (entitlement quotas) |
| 15004 + -T | ✓ | — | ✓ | ✓ retroactive corrections (re-derivation at every dated writer; the reversal) |
| 15011 + -T | ✓ | — | ✓ | ✓ retroactive corrections (the worklist reach) |
| 15012 + -T | ✓ | ✓ (the void and replace routes: self-write 403, scope, organisation drift) | ✓ | ✓ retroactive corrections |
| 15023 + -T, 15050 + -T, 15051 + -T | ✓ | — | ✓ | ✓ legal rule logic |
| the retirement stack (15041, -T, 15045, 15042) | ✓ (union) | — | ✓ | ✓ schema |
| the field stack (15072, -T, 15092, -T (R-D91), 15075), 15071 + -T | ✓ (union) | — | ✓ | ✓ schema; retroactive corrections |
| 15098 + -T (R-D105; one stack with 15099, R-D106) | ✓ (union) | — | ✓ | ✓ domain correctness (the compliance and overtime-governance settings a save keeps); the contract |
| 15060 + -T | ✓ | ✓ (four-eyes; 403 on one's own balance; the role floor) | ✓ | ✓ auth; schema |
| 15063 + -T, 15064 | CUT (cut 3, R7) | — | — | — |
| 15080, 15082, 15081 | ✓ | — | ✓ | ✓ payroll export (the oracle and the fixture) |
| 15005, 15014, 15020, 15022 + -T, 15042, 15052, 15053, 15054 + -T (its brief names each endpoint and its existing scope check; R11), 15062, 15095 (R-D81), 15074 + -T, 15075, 15099 (R-D106; on the TASK-15098 stack, whose union Codex reads), 15076, 15006 | ✓ | — | ✓ | — |

**GATE (the Orchestrator's post-merge gate).** Build `-m:2` in the foreground, one at a time; Unit; DemoSeed;
Regression `Category!=Docker`; GOLDEN-CHECK (and RETIRE-CHECK from W3). When the frontend changed: `npx tsc --noEmit`,
`npm run lint`, `npm run typecheck:e2e`, `npm run build`, `npx vitest run` (`docs/WORKFLOW.md:29`). When `init.sql`
changed: apply it, **and then the committed `docker/postgres/99-demo-seed.sql`**, to a throwaway local PostgreSQL 16
cluster in the scratchpad (rule 8; R17). Exit statuses read from the unpiped
command.

**REGEN (Orchestrator; `docs/**` is Orchestrator-only).** On the backend branch of each contract-changing stack:
`dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi` (writes `docs/api/openapi.json`), then the `ux`
task runs `npm run gen:api`. `docs/generated/db-schema.md` is regenerated by the Orchestrator with
`tools/generate_db_schema.py` (pgAdmin's Python) at each schema merge; CI's docs job arbitrates.

---

## Standing constraints — pasted verbatim into every agent prompt

**Block A — every agent.**
```
★ FIRST, BEFORE ANY WORK: check your worktree against master.
Run `git log --oneline -1` and compare with the main checkout's LOCAL master — not `origin/master`,
which lags by design because this project pushes only at sprint close. Fast-forward if you are
behind, and say in your report what you found.
```
```
Do NOT use `git stash` — it is repository-global, not per-worktree, and will collide with
other agents running concurrently. To prove a RED by reverting a production change:
    git diff > <scratch>/mychange.patch
    git checkout -- <the production files>
    ... run the test, capture the failure output ...
    git apply <scratch>/mychange.patch

RED-FIRST (docs/AGENTS.md § "RED evidence"). Every new or changed fact says in its docstring which
kind it is, and its "Red conditions":
 F  an assertion that FAILS ON TODAY'S CODE. Unit: run it on master before the implementation
    merges and quote the failure. Docker: you cannot run it; name the production behaviour that
    makes the assertion fail today. If no assertion fails today, it is NOT F: label it R.
 N  names a type or member this sprint creates. Prove RED by ONE named mutation from the plan's
    M-list, never by reverting: `git worktree add --detach <path outside the repo> <your reviewed
    tip>`, apply the mutation, run the fact, capture the assertion failure, `git -C <path> checkout
    -- .`, `git worktree remove --force <path>`, `git worktree prune` (never cp/Copy-Item a backup
    back: FAIL-005). A compile error never counts. Docker: name in your report every fact, in any
    suite, you expect the mutation to turn red; the Orchestrator runs it in a CI-M evidence run.
    A frontend mutation runs in your own worktree by the patch method, with
    VITEST_FS_MODULE_CACHE=false set for the vitest run (Vitest 5 caches modules on disk).
 R  a regression pin (an existing behaviour kept). Label it so.
EXPECTED VALUES COME FROM THE SPEC: the plan's acceptance criteria, r3.1's lines pasted in your brief
and the owner's rulings, never from what the code returns today.
TEST NAMES ARE CONTRACT where a brief gives them; if you must rename, report old → new.

CENSUS RULE. Where a brief changes a constructor, a signature, a vocabulary, a table, a route or a
marker, it states the census COMMAND (`git grep`, so bin/obj never match); classify EVERY hit as
(a) authorized for edit, (b) expected and unchanged (one-line reason), or (c) generated
(regenerated, never hand-edited). Report the true counts. An unclassified hit is a STOP.

GREP GATES run over `src tests frontend/src tools docker` only; hits under docs/** and .claude/**
are history.

DATES. Test dates are the ones the brief names (each weekday was checked); "today" in a fact comes
from the injected TimeProvider through CopenhagenBusinessDate.Today. Absences fall on weekdays unless
a fact is about a weekend or a holiday.

LOCAL RUNS. Docker does not run on this machine. Build and test ONE AT A TIME, in the foreground,
with -m:2; never background a build. Report Docker facts as "CI-pending".
```
- **`docs/CONVENTIONS.md` verbatim** — the Orchestrator pastes it into every prompt.
- **KB entries:** the ledger's "KB pasted" column, pasted whole. **r3.1's lines** the task relies on, pasted verbatim
  (the refinement is tracked, but a brief carries what it needs; `docs/AGENTS.md:218-246`).
- **Python is not installed locally:** `tools/check_docs.py`, `tools/check_openapi_*.py`,
  `tools/generate_db_schema.py` are CI-only.
- **Never edit a generated file by hand:** `docs/api/openapi.json`, `frontend/src/lib/api-types.ts`,
  `docs/generated/db-schema.md`, `docker/postgres/99-demo-seed.sql` (the DemoSeed tool writes it). **No agent edits
  `docs/**`**: report each new event's audit-projection catalog row (event, scope, org resolution, subject, payload
  keys, mapper kind) and the Orchestrator writes it.
- **No employment date in any employee-facing response, error body or DTO** (ADR-040 D7); every new 403 carries a
  date-free reason.
- **"Today" is read once per handler** (PAT-028) and passed down.
- **Reseed, don't migrate.** A schema change is an `init.sql` edit, in **both** places where a table has a legacy
  `ALTER` block (e.g. the ledger CHECK, `init.sql:4889-4893` and `:5410-5417`); no upgrade path, no runbook row.
- **Comments say what is true now** (PAT-032): a comment your change makes false (`PeriodCalculationService.cs:4747-4748`
  "the absence route reads no configuration"; `WeeklyCalculationPipeline.cs:92`) is rewritten in the same change.
- **Report anything the brief does not name.** **Contract vs. hint:** deviate from a hint freely and say so; from a
  contract only by reporting.

**Block B — every implementer and `ux` brief, verbatim from `docs/AGENTS.md:328-364`:** the SMALLEST COMPLETE CHANGE
block (identity `f57be923033c5ab9`, `SPRINT-150.md:14`) and the BRIEF CHALLENGE block. Each brief then names, from the
per-task notes, its **never-extras**, its **"Not built"** list and its **likely `shortcut(pending)` limits**.

**Block C — the pay-inputs lock (PIL), every brief that writes, edits or tests a transaction that takes it or the
`employee-` lock beside it** (15003, 15004, 15011, 15012, 15050, 15051, 15060 and their passes; 15041 and 15072 carry
its one-line negative, "your edits change no lock"):
```
PAY-INPUTS LOCK (S148 PIL, PayInputsLock in src/Infrastructure/StatsTid.Infrastructure/PayInputsLock.cs):
one transaction-scoped advisory lock in the two-integer key space, (148, 1).
  EXCLUSIVE, as the FIRST statement of the transaction, in every writer that dates a pay input into
  the past or changes one from a day a recording may still cover. From S150 W0 this includes user
  creation (R23); from W1 the customary-days writers and the HR-facts writers; from W2e the
  cap-exception writer.
  SHARED, as the FIRST statement, in the payroll export and the correction; and from S150 W0 in a
  settlement reversal of ANY mode without an end-date correction (one with an end-date correction
  keeps EXCLUSIVE).
Every transaction that takes it runs at READ COMMITTED, stated explicitly (PAT-015).
DEADLOCK RULE: a request waiting for the pay-inputs lock holds no lock on ANY connection; the lock
is taken only at a route's or an owning service's transaction head; a read on a separate connection
never takes it.
THE EMPLOYEE LOCKS (S150 W0). A transaction that re-derives quota use takes, directly after the
pay-inputs lock and before any other lock or FOR UPDATE, the employee- advisory lock
(EmployeeConsumptionLock, src/Backend/StatsTid.Backend.Api/Services/EmployeeConsumptionLock.cs:38-44)
of EVERY employee it will re-derive, ALL IN ONE STATEMENT, de-duplicated and ordered by the hashed
key (S150 R26; the PayrollExportRecordRepository.cs:161-196 precedent: two ids can hash to one key),
through 15003's multi-employee acquire. THE AFFECTED SET (S150 R17) is every employee the changed
configuration covers on any day in its reach, with or without rows (the Skema save never takes the
pay-inputs lock, so "has rows" is not stable under it; coverage is, because user creation takes the
pay-inputs lock too, R23), read through 15003's coverage method in HrBackdateWorklistRepository.cs
(R22). It is read first, without locks, under the pay-inputs lock; the rows to re-derive are read AFTER the
employee locks. A writer that cannot know its set before its own row locks reports it as a STOP; it
never takes an employee- lock after a row lock.
OWN WRITES ARE READ ON THE TRANSACTION (S150 R14, R19, R24). Inside a re-deriving transaction, and in
the Skema save after its employee lock, no input that transaction has written or waited for is read
on another connection, and no read uses the request's configuration cache: the transactional entry
makes NO pool read at all (version start dates included) and keeps a call-local stretch set. Configuration layers (central, position override, local profile)
are read through the (conn, tx) path; the employee's own record (agreement code, organisation,
profile) is passed in hand. The pending method and the rows to re-derive are read on (conn, tx).
  Re-deriving writer: pay inputs (exclusive) → employee- × n (one statement) → the writer's own locks as
    today → the write → the re-derivation → events, audit rows, worklist rows.
  Settlement reversal: pay inputs (shared; exclusive with an end-date correction) → employee- →
    users row → settlement rows → the re-derivation, in every mode, before ResettleSupersedingAsync.
  Skema save: employee- only; it never takes the pay-inputs lock. Every configuration read after
    EmployeeConsumptionLock.AcquireAsync (SkemaEndpoints.cs:2489) — the authoritative derivation, the
    in-lock gate, the day-bound re-check, the re-derivation of touched dates — goes through the
    transactional entry on the save's own (conn, tx); the pre-lock advisory read (:1576) is unchanged
    (R19).
  User creation: pay inputs (exclusive), the first statement, at READ COMMITTED (R23).
  Settled holiday year (owner Q3 = A): every route above rewrites the affected rows' own days as in
    an open year, never touches `used`, and sets pending_used_delta through the one repository
    method, under the employee- lock it already holds.
Verify your transaction against every other lock order in this block and report any inversion.
```

**Block D — every paired `-T` pass:** you are on another agent's branch. Edit only the listed files and **never
`src/**`**; a production defect is reported, not fixed. Change an expected value only where the brief lists it as
intentional, labelled `// S150 <ruling id>:`; any other value that changes is a **STOP and report**. Derive every new
expected value from the spec (r3.1's line, the ruling), never from a run of the code.

**Block G — goldens and frozen files, every brief.**
```
FROZEN until the named task: tests/StatsTid.Tests.Regression/PayPin/Golden/** (until TASK-15082,
which removes them on its own branch; the Orchestrator commits the capture there); the draw fingerprint literals (from
TASK-15020's merge, never edited); G2, G3, G5 under tests/StatsTid.Tests.Unit/Serialization/Goldens/
(never). G1 and G4 move ONLY in the tasks the plan's golden table names, by deleting the data file,
running the fact and copying golden-capture/<file> unedited; your report shows the diff, and every
changed key must be one the table names for your task. Any other golden that moves is a STOP: the
change is wrong, not the pin. Never re-pin PIN-1.
FROZEN from TASK-15082's reviewed tip (logged before CI-W4 is pushed): tests/StatsTid.Tests.Regression/PayPin/HandDerived/**
— a hand text changes only by a recorded ruling, never to match a capture.
```

---

## Task ledger

*Each brief will be `.claude/plans/s150/TASK-<id>.md`, pasted whole with Blocks A–D and G as they apply, r3.1's lines it
relies on (verbatim) and the KB entries in the "KB pasted" column. The sprint log carries a "## Task ledger" with DONE /
CUT / DEFERRED / DROPPED for every id below (close guard, `docs/WORKFLOW.md:47`). Cross-domain labels are written as the
sprint log will carry them (`docs/AGENTS.md:72-85`). Every implementer row is paired with a `test-qa` pass on its branch
(Block D) whose new pins are derived from the spec and proved RED first (Block A); review triggers are in the merge
checklist's table.*

### W0 — QUAL-284 on the weekly core (marker `weekly-timeline-v4`)

*Plain language:* one shared function decides, day by day, how many of a day's hours each absence may be credited; the
engine, the pay line, the vacation count and the screen all use it; vacation counts are re-worked whenever a day
changes, and a settled holiday year is never silently changed. The demo payslips must not move.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15000** | `rule-engine` — `Rule Engine (extended into src/SharedKernel/StatsTid.SharedKernel/Models/AbsenceClassification.cs, FlexEvaluationResponse.cs, TimelineEvaluationResponse.cs and one new Models record for a clipped row, cross-domain authorized)` | **P-1, P-2, P-5 (REF:125-136, :162-163).** `DayAllocation.Allocate(planned, worked, customCredit, rows)`, pure, in SharedKernel `Calendar/` beside `DayNorm`: the budget (worked rounded by `AllocationBalance.Round`'s rule, P-2); the custom first (0 in W0); non-quota credit types, then quota types, each in `AbsenceClassification.InDeclarationOrder` (`AbsenceClassification.cs:84-138`); `CARE_DAY` and `SENIOR_DAY` take the remaining room; norm-reducing rows last; the tie-break; per-row allocated hours and the custom's credit out. The quota-type set and the full-day-only set as SharedKernel constants. The weekly core credits the allocation per day, the reduction bounded the same way (`WeeklyTimelineCore.cs:331-342`); the absence route receives the segment's config and entries (`Contracts/EvaluateAbsenceRequest.cs`, engine `Program.cs:54-63`, `RuleRegistry.EvaluateAbsenceRule`), so `ABSENCE_CALC` (`AbsenceRule.cs:60-82`) carries each row's allocated hours and **no line for a row allocated 0**; `FlexEvaluationResponse.ClippedAbsences` (date, type, stored, credited; omitted when empty) names every row credited below stored, custom-displaced rows included. Marker `weekly-timeline-v4` (`:154`); `AbsenceRule`'s remarks (`:20-33`, "the stored hours, which the Skema save caps") made true-now | `src/SharedKernel/StatsTid.SharedKernel/Calendar/DayAllocation.cs` (new); the four Models files named; `src/RuleEngine/StatsTid.RuleEngine.Api/**` (the files named) | ADR-002, ADR-003, ADR-043, ADR-032, ADR-016, DEP-001, PAT-006 | — | L |
| TASK-15000-T | `test-qa` on 15000's branch | Creates the shared case table (P-2, schema 1, the W0 rows) and `DayAllocationCaseTableTests` (engine lane); `ScreenParityTests.OverBoundDay_ScreenEqualsPayroll`; the absence route's facts (allocated hours per line; no 0-hour line); `EvaluationModelMarkerTests` to v4 and the marker census (12 files, BC-5); M-1 … M-6 | `tests/**` as listed | ADR-002, ADR-043, PAT-023 | 15000 returned | M |
| **TASK-15001** | `data-model` — `Data Model (extended into docker/postgres/init.sql: entitlement_balances only, cross-domain authorized)` | `EntitlementBalanceRevalued` gains, non-positional and nullable: `TriggerKind` (a stored event without it reads `PROFILE_CHANGE`; REF:160) and, for a settled-year rewrite (R2), the **withheld use** (that `used` was not moved, and by how much it would have moved) and the **pending figure after** the write. **The pending figure (C3-R2's home, REF:155, with R2's meaning):** `entitlement_balances.pending_used_delta DECIMAL NOT NULL DEFAULT 0` (`init.sql:1876-1887`) and the balance model's member; its meaning is **absolute** — the sum of the year's current rows' stored days minus the frozen `used`, **set, never incremented** (15003 owns the one method that sets it); 0 in an open year. **The settled-year event (R15):** in a settled (type, year) a transaction that changes the rows' sum emits exactly one `EntitlementBalanceRevalued` for that group and no `EntitlementBalanceAdjusted`, posted and cleared rows included; its `TriggerKind` is the writer's (`SKEMA_SAVE` for a save or a clear), `UsedDelta` is **0** because the counted total did not move (R25: the rebuild applies `Replacements` and never replays `used`, `ProjectionBackfillService.cs:581-590`), the withheld use is the transaction's net change in the rows' stored days, pending-after is the column's value, and `Replacements` lists only existing rows whose days were rewritten (it may be empty). **`TriggeringProfileEventId`** (a required Guid, `EntitlementBalanceRevalued.cs:26`) holds a deterministic id (R26): for a Skema save, the first event, in append order, that the transaction emits for a date in that group; for a dated writer, that writer's own event; the member's name is unchanged. `BackdateWorklistRowCreated`'s trigger-vocabulary remark (`:51`) gains `SKEMA_SAVE`. **NR-1 (R12):** `ClippedAbsences` as an optional, non-positional member of `PayrollExportGenerated` and `RetroactiveCorrectionRequested` | those Events and Models files; `init.sql` | PAT-001, PAT-004, DEP-003, ADR-005, ADR-018, ADR-026, ADR-032 | 15000 merged | S–M |
| TASK-15001-T | `test-qa` | G1 re-captured (P-5's W0 cell only: `TriggerKind`, the withheld-use and pending-after members, `ClippedAbsences`); `EntitlementBalanceRevalued` stored without the new members deserialises and reads `PROFILE_CHANGE`. *(The pending column's round trip moved to 15003-T, which first reads it; R11.)* | `tests/**` | DEP-003, ADR-045 | 15001 returned | S |
| **TASK-15002** | `payroll-integration` — `Payroll Integration (extended into src/SharedKernel/StatsTid.SharedKernel/Models/PeriodCalculationResult.cs, and src/Orchestrator/StatsTid.Orchestrator/Services/WeeklyCalculationPipeline.cs:88-92, comment only, cross-domain authorized)` | **P-2's payroll half (REF:136-138).** The per-segment absence call sends the segment's config and entries (`PeriodCalculationService.cs:4740-4768`; the call near `:5021`), the remark `:4747-4748` true-now; `ClippedAbsences` from the timeline reply into `PeriodCalculationResult` and the response, and by NR-1's lean onto both export events (`PayrollExportService.cs`, `RetroactiveCorrectionService.cs`); a v3 manifest refused on replay by name (`EnsureEvaluationModelUnchanged`, `:3379-3388`, refuses any mismatch already: pinned, not rebuilt) | `PeriodCalculationService.cs`, `PayrollExportService.cs`, `RetroactiveCorrectionService.cs` (the members named); the two cross-domain lines | ADR-016, ADR-034, ADR-043, PAT-005, DEP-002, ADR-013 | 15001 merged | M |
| TASK-15002-T | `test-qa` | Docker: the register example's payroll half (the 35 h config from 1 June and the stored 7.4 h rows seeded by SQL; vacation, sick and unpaid leave each close +0.00, `ABSENCE_CALC` 7.0 h a day; REF:273); the zero-use day's payroll half (no line, named); a v3 manifest refused `replay-evaluation-model-changed`; **the composed hop** (`docs/WORKFLOW.md:310`): `PayrollCalcAuditSmokeTests` drives `/calculate-and-export`, whose segments call `/evaluate-absence`; extended with one absence row if its month reaches none | `tests/**` incl. `tests/StatsTid.Tests.Smoke/**` | ADR-016, PAT-008 | 15002 returned | M |
| **TASK-15003** | `backend-infrastructure` — `Backend + Infrastructure (cross-domain authorized)` | **P-4 (REF:147-159).** A shared quota-use derivation (`Services/QuotaUseDeriver.cs`, new): use = 0 when the allocation is 0 and a profile covers the day; 1.0 for a full-day-only row allocated above 0; else round(allocated ÷ planned, 4) (`ConsumptionCalculator.cs:218-223`); no covering profile → left as recorded; the zero-divisor skip goes. **Skema saves** re-derive use for every touched date, work-only saves and clears included; rows not re-posted get `EntitlementBalanceRevalued` (`SKEMA_SAVE`). **A writer sees its own change (R14):** inside a re-deriving transaction no input that transaction has written is read on another connection, and the derivation neither reads nor fills the request's configuration cache. 15003 builds, and 15004 uses: a **`(conn, tx)` read path for the configuration layers** — one `(conn, tx)` overload of `GetInForceAsync` in each of `AgreementConfigRepository.cs`, `PositionOverrideRepository.cs` and `LocalAgreementProfileRepository.cs`, sharing the pool read's SQL text (each pool read opens its own connection today, `AgreementConfigRepository.cs:55-59`, `PositionOverrideRepository.cs:79-83`, `LocalAgreementProfileRepository.cs:98-102`); a `(conn, tx)` resolution in `ConfigResolutionService.cs` with the same layering body as `:114-139`; a transactional entry in `DailyNormCalculator.cs` with a call-local stretch set (the request cache, `:234`, `:540-547`, would reuse a figure read before the write); and the derivation's path through `ConsumptionCalculator.cs`. *Hint:* a separate narrow interface, so the test fakes of `IAgreementConfigLookup` stay untouched. **The employee's own record** (the user edit, the agreement code, the profile PUT) is passed **in hand** through the existing seam (`ConsumptionCalculator.cs:127-142`, `EmployeeProfileEndpoints.cs:2158-2167`), the substituted profile used for every later read in the helper; if the helper's interval shape does not fit the user edit or the agreement-code writer, the brief reports a STOP and never reads committed. The pending method and the rows to re-derive are read on `(conn, tx)`. **The Skema save's in-lock reads (R19):** every configuration read the save makes after `EmployeeConsumptionLock.AcquireAsync` (`SkemaEndpoints.cs:2489`) — the authoritative derivation (`:2692`), the in-lock gate, the day-bound re-check and the re-derivation of touched dates — goes through the transactional entry on the save's own `(conn, tx)` with a call-local stretch set (today both reads reach `ComputeRangeAsync`'s request stretch set, `DailyNormCalculator.cs:137`, `:607-616`); the pre-lock advisory read (`:1576`) is unchanged. **No pool read in the transactional entry (R24):** version start dates are inputs a writer may have written, so the entry makes no pool read at all; the implementer chooses between resolving with horizon = day and `(conn, tx)` overloads of the three date reads (`DailyNormCalculator.cs:556-583`), and states the choice in its report. **Coverage (R22):** one public method in `HrBackdateWorklistRepository.cs` returns the employees a `ConfigurationChange` covers in its reach, on `(conn, tx)`, through the same matching code `WriteForConfigurationChangeAsync` uses (`:1658-1700`, SQL `:1003-1027`); the worklist writer calls it too and no SQL is copied. **The multi-employee lock (R26):** a multi-employee acquire in `EmployeeConsumptionLock.cs` takes several `employee-` locks in one statement, de-duplicated and ordered by the hashed key. **The audit mapper (R21):** `EntitlementBalanceRevaluedAuditMapper.cs:27-36` adds `triggerKind`, the withheld use and pending-after to the details, null-tolerant; the `triggeringProfileEventId` label is unchanged. **The gate** judges only a row the save creates or raises (N-1 (a)); a re-derived rise is ungated, negative remaining visible. **Settled years (N-2, C3-R2, owner Q3 = A, R2):** in a settled year **every route** — a Skema save, a clear, and (through the shared derivation, wired by 15004) every re-deriving dated writer — **rewrites the affected rows' own days exactly as in an open year**; `used` is **never** touched, nor the settlement's rows, snapshot, transfers, payouts or forfeits; then **one repository method** in `EntitlementBalanceRepository` **sets** `pending_used_delta` = Σ the year's current rows' stored days − frozen `used`, under the employee lock, at every settled-year write (summed over the same window as the balance seed, `:600-616`); would-be use is therefore always Σ rows. Each change is still reported on that year's SETTLED_YEAR row (`SKEMA_SAVE` for a save; would-be = stored + pending, via `WriteForSkippedSettledYearsAsync` `HrBackdateWorklistRepository.cs:1492`), and **every settled-year write — a posted or cleared row included — emits exactly one `EntitlementBalanceRevalued` for the group, with `UsedDelta` 0, the withheld use and the pending figure after, and no `EntitlementBalanceAdjusted`** (R15, 15001); the remark at `SkemaEndpoints.cs:3241-3243` (the `EntitlementBalanceAdjusted` emitted for every posted or cleared row) is made true-now. A created or raised booking in a settled year is judged against `used` + pending, refused with the ordinary quota error, the in-lock check authoritative. **The created-row rule:** a balance row created in a settled year takes `used` = 0 — no balance row means no booking existed when the year was settled, on every settlement path (YEAR_END `VacationSettlementService.cs:1892`; SPECIAL_HOLIDAY `:1019`; TERMINATION `:1926`; R17) — its quota from the standard seed chain and pending from the method above — **never** the sum-of-rows seed (`EntitlementBalanceRepository.cs:266-279`). **The profile route's helper** (`EmployeeProfileEndpoints.cs:2120-2252`) is re-pointed at the derivation; its settled branch (`:2241-2248`) writes the replacements and withholds only `used`; its OQ-2 (i) remark (`:2224-2235`) is made true-now (owner Q3 = A). The worklist's `SKEMA_SAVE` kind and the SETTLED_YEAR element's figures, and the worklist read's contract | `Services/QuotaUseDeriver.cs` (new), `Services/ConsumptionCalculator.cs`, **`Services/DailyNormCalculator.cs`** (the transactional entry, R14), **`Services/EmployeeConsumptionLock.cs`** (the multi-employee acquire, R26), **`AuditMappers/EntitlementBalanceRevaluedAuditMapper.cs`** (R21), **`Infrastructure/ConfigResolutionService.cs`**, **`Infrastructure/AgreementConfigRepository.cs`, `PositionOverrideRepository.cs`, `LocalAgreementProfileRepository.cs`** (one `(conn, tx)` overload each), the narrow interface if taken, `Endpoints/SkemaEndpoints.cs` (`:1928-1972` and its in-lock re-check; the touched-date re-derivation; the clear path; the event branch and remark `:3224-3244`), `Endpoints/EmployeeProfileEndpoints.cs` (`:2120-2252`), `Infrastructure/EntitlementBalanceRepository.cs` (the pending method; the created-row rule), `Infrastructure/HrBackdateWorklistRepository.cs` (the kind; `WriteForSkippedSettledYearsAsync`; the coverage method, R22), the worklist read's contract and endpoint, Backend `Program.cs` (the registrations it needs, counted honestly in its report) | ADR-032, ADR-033, ADR-040, PAT-015, PAT-024, PAT-026, PAT-028, PAT-031, ADR-018, DEP-003 | 15001 merged | L |
| TASK-15003-T | `test-qa` | The Backend lane `QuotaUseCaseTableTests` (adds the `use` column); `QuotaTypeSetTests.EqualsEntitlementMappingNonNullValues` (`EntitlementMapping.cs:56-76`, BC-4); `FullDayOnlySetTests.EqualsFullDayOnlyGuard` (`FullDayOnlyGuard.cs:17`); the RQ-c rounding pin; Docker: the half day and the cleared work (REF:276), the ungated rise (REF:277), the settled-year save sequence (AC-0.7: within N succeeds and the row stores its own days; a second save beyond refused; a clear, asserting the pending value after it; `used` unchanged throughout); **R2's facts 3 and 4:** `FirstSaveIntoSettledYearWithoutBalanceRow_UsedZero_PendingOne_NextBookingFits` and `SettledYear_AfterEveryWrite_UsedPlusPendingEqualsRowsSum`; the pending column's round trip (moved from 15001-T, R11); **R15 as amended by R20:** the per-step event assertions (the event type, `UsedDelta` 0, withheld = pending-after − pending-before, no `EntitlementBalanceAdjusted` for that year) live in their own fact `SettledYearSequence_EachStepEmitsRevaluedWithheld_NoAdjusted`, beside `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted`; `SecondSaveBeyondRemaining_RefusedWithOrdinaryQuotaError` and `ClearInSettledYear_PendingEqualsRowsSumMinusUsed` assert only the refusal and the pending value, so M-45 cannot stop them before their own assertion; **R14, local (non-Docker):** `TransactionalDerivation_UsesTransactionConfig` (a fake whose pool read answers 37 h and whose transactional read answers 35 h gives 3.7 ÷ 7.0 = 0.5286) and `TransactionalDerivation_IgnoresRequestStretchCache` (the same after a pool read of that day earlier in the request, **the calculator built with an HTTP context** so the request cache is live — the `ComputeMonthNormMemoBoundTests` precedent; R20); **both assert that the fake's pool methods were never called** (R24); **R21:** `EntitlementBalanceRevaluedAuditMapper_CarriesTriggerKindWithheldPendingAfter`, a unit fact on the mapper's output; its report lists, per fact, its colour under every CI-M0 mutation and names each mutation's unique red (brief obligation 1); M-7 … M-10, M-37, M-44, M-45, M-46 | `tests/**` | ADR-032, ADR-033, PAT-008, PAT-019 | 15003 returned | L |
| **TASK-15004** | `backend-infrastructure` — `Backend + Infrastructure (cross-domain authorized)` | **The dated-writer census and O-1 (REF:151-152, :160).** Re-derive with the shared derivation under Block C, reading the writer's own change per **the per-writer table below (R14)**, for **every employee the changed configuration covers on any day in its reach, with or without rows** — read through 15003's coverage method for the publish, the local profile and the four override writes (R22) — locked in one statement ordered by the hashed key before the rows to re-derive are read (R17, R26): the user edit (`AdminEndpoints.cs:1858`), the agreement code (`:2975`), the publish (`AgreementConfigEndpoints.cs:517`), the local profile (`ConfigEndpoints.cs:305`), the four override writes (`PositionOverrideEndpoints.cs:156`, `:349`, `:492`, `:640`); the profile PUT (`EmployeeProfileEndpoints.cs:464`) re-derives through 15003's helper. **User creation (R23):** `PayInputsLock.AcquireExclusiveAsync` becomes the first statement of the creation transaction (`AdminEndpoints.cs:1020`), at explicit READ COMMITTED, so a new employee cannot appear mid-publish and the static census counts **14** exclusive sites; if creation holds any lock before its transaction head, the task reports a STOP and the item becomes a QUAL row instead (brief obligation 4). Excluded, each with its reason in a remark and in the census: the profile close (`:1534`), the date PUTs (`EmploymentDateEndpoints.cs:214`, `:581`), the HR-facts writer, the cap-exception writer; the customs writer joins in W2d (15051). In a settled year each of these writers rewrites the rows and sets pending through 15003's method (R2). **The settlement reversal (O-1, N-3, R3):** the re-derivation runs **in every reversal mode**, after any end-date write and **immediately before `ResettleSupersedingAsync`** (`SettlementReversalService.cs:445`; YEAR_END reads the frozen `closedUsed`, `VacationSettlementService.cs:1892`): it rewrites each row's days (a TERMINATION re-settle sums rows, `:1924-1926`), writes `used` = Σ rows (the would-be figure) and zeroes pending. The pay-inputs lock is taken **shared in every mode without an end-date correction** (today `:175` takes it only with one) and exclusive with one, then the employee lock, the settled check and the config read after them (Block C); the planned hours reached through a narrow interface in Infrastructure, implemented by the Backend's derivation (DV-4). `TriggerKind` per writer | `AdminEndpoints.cs`, `AgreementConfigEndpoints.cs`, `ConfigEndpoints.cs`, `PositionOverrideEndpoints.cs` (the transaction bodies only), `SettlementReversalService.cs`, one new interface file under `src/Infrastructure/StatsTid.Infrastructure/`, its Backend implementation, Backend `Program.cs` (one registration) | ADR-032, ADR-033, ADR-040, PAT-015, PAT-024, PAT-031, RES-003 | 15003 merged | L |
| TASK-15004-T | `test-qa` | `PayInputsLockCensusTests`: `BareSettlementReversal_DoesNotWait` (`:300-310`) re-pinned as `BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse` (the `:568` precedent), and a new `ReverseAndSupersedeWithoutCorrection_WaitsFirst_Shared_HoldsNothingElse` (R3: shared in every mode without an end-date correction; `SettlementReversalWithEndDateCorrection_WaitsFirst_HoldsNothingElse`, `:256`, keeps the exclusive take); `EveryPayInputsLockCallSite_HasADisposition`, a static census of every `PayInputsLock.Acquire*` call site (13 exclusive and 2 shared at HEAD, `git grep -n "PayInputsLock.Acquire" -- src`; **14 exclusive after W0**, user creation included, R23) with its re-derivation disposition; Docker: `QuotaUseWriterCensusTests` (one fact per re-deriving writer: use re-derived, `TriggerKind`, the lock order) and the settled year end to end (REF:278); **R2's facts 1 and 2:** `SettledYearLocalProfileAThenB_RowsAndPendingAtEachStep` (after A the rows at 0.5286 and pending +0.0286; after B the rows back at 0.5000 and pending 0) and `SettledYearTwoDifferentPublishes_PendingEqualsSecondDifferenceOnly`; **R3's facts, as re-aimed by R16:** `BareReversal_UsedEqualsWouldBe_PendingZero` (M-11's unique red); `ReverseAndSupersede_SuccessorUsedEqualsWouldBe` (the successor's used only; M-40's unique red); `ReverseAndSupersede_PendingZero` (red under both M-11 and M-40); `TerminationSupersede_BalanceUsedEqualsRowsSum` (N: the balance's `used` after the reversal, red under M-40 and green under M-11; its successor-sum assertion is labelled R; no SQL-seeded stale row); **R17:** `Publish_WaitsForACoveredEmployeeWithoutRows`; **R22:** `LockedSet_ContainsEveryEmployeeTheWorklistWriterMatches`; **R23:** `UserCreation_WaitsFirst_HoldsNothingElse`; **R19 (Docker):** `SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm` (a save parked behind a 35 h publish stores 3.7 ÷ 7.0 = 0.5286; here because the publish's employee lock arrives with 15004); **R20:** `BareReversal_UsedEqualsWouldBe_PendingZero` and `ReverseAndSupersede_SuccessorUsedEqualsWouldBe` take their pending from **a Skema save into a YEAR_END-settled year** (AC-0.7's route, which M-36 does not touch) and assert **spec literals**; `TerminationSupersede_BalanceUsedEqualsRowsSum` asserts a literal too but is no longer counted as M-40's unique red; the report states each reversal fixture's pending source and its colour under M-11, M-36 and M-40 (brief obligation 2), and lists every fact's colour under every CI-M0 mutation (brief obligation 1); M-11 … M-13, M-36, M-40, M-47 | `tests/**` | ADR-032, ADR-033, PAT-015 | 15004 returned | L |
| **TASK-15005** | `ux` | **P-3, W0 (REF:139, :282).** `computeDayDiffs` (`useSkema.ts:1167-1190`): each day's absence total is min(Σ absence cells, room), room = max(0, planned − round(worked, 2) − custom credit), the whole room when a `CARE_DAY` or `SENIOR_DAY` cell is above 0 (never the served `fullDayOnly` flag, `:1068-1135`); planned = the served `dailyNorm` in W0. `dayAllocationParity.test.ts` reads the shared table; vitest over-bound and unsaved-edit cases beside the "full-absence day → 0,0" pins (`SkemaGrid.tsx:376-378`). `WorklistList.tsx`: `SKEMA_SAVE` and the SETTLED_YEAR row's stored and would-be figures. M-14, M-15 | `frontend/src/hooks/useSkema.ts` and its tests, `frontend/src/hooks/__tests__/dayAllocationParity.test.ts` (new), the `SkemaGrid` tests, `WorklistList.tsx` and its test, `api-types.ts` (generated) | ADR-011, PAT-007, PAT-012 | 15000-T merged; REGEN on 15003's branch | M |
| **TASK-15006** | `test-qa` | **W0 end to end (Docker).** The register example through the real publish (`Qual284RegisterExampleTests`, REF:273: vacation, sick and unpaid leave each close +0.00 with `ABSENCE_CALC` 7.0 h a day, use re-derived); the zero-use day end to end (REF:275, R7: vacation 0 h, use 0, no pay line, named in `ClippedAbsences`). **Its report names which CI-M0 mutations turn each of its facts red** (`Qual284RegisterExampleTests` runs the real publish, so M-13 reaches it); CI-M0's frozen lists are completed after 15006 merges (R20; brief obligation 1) | `tests/**` | ADR-043, ADR-032 | 15002, 15004 merged | M |

**TASK-15004's per-writer table (R14): what each re-deriving transaction holds in hand, and what it reads on its own
`(conn, tx)`.** Nothing that transaction has written is read on another connection; the derivation never reads or fills
the request's configuration cache. 15004's files stay "the transaction bodies only": the read path itself is 15003's.

| Writer (transaction) | Its own change, in hand | Read on `(conn, tx)` | Affected set (R17) |
|---|---|---|---|
| User edit (`AdminEndpoints.cs:1858`) | the employee's new organisation, agreement code or category, through the seam (`ConsumptionCalculator.cs:127-142`); **the fallback organisation is the new one** (the norm path keys on `profile.OrgId ?? fallbackOrgId`, `DailyNormCalculator.cs:204`; R26) | the configuration layers | the edited employee |
| Agreement code (`AdminEndpoints.cs:2975`) | the new agreement code, through the seam | the configuration layers | the employee |
| Profile PUT (`EmployeeProfileEndpoints.cs:464`, via 15003's helper) | the new fraction and position (`:2158-2167`), used for every later read in the helper | the configuration layers | the employee |
| Agreement-config publish (`AgreementConfigEndpoints.cs:517`) | — | the central layer (just written) and the others | every employee the agreement and OK version cover on a day in the publish's reach |
| Local-profile write (`ConfigEndpoints.cs:305`) | — | the local layer (just written) and the others | every employee of the organisation and agreement on a day in its reach |
| Four override writes (`PositionOverrideEndpoints.cs:156`, `:349`, `:492`, `:640`) | — | the position-override layer (just written) and the others | every employee holding the position under that agreement on a day in its reach |
| Settlement reversal (`SettlementReversalService.cs`, 15004's step) | — (the end-date write is not a derivation input) | the configuration layers, uniformly | the employee |
| **Skema save** (`SkemaEndpoints.cs`, after `:2489`; R19) | the save's own cells and work | every configuration read after the employee lock, through the transactional entry with a call-local stretch set; the pre-lock advisory read (`:1576`) stays on the request path | the employee |
| **User creation** (`AdminEndpoints.cs:1020`; R23) | — (no rows to re-derive) | — | — : it takes the pay-inputs lock first, so coverage cannot change under a publish |

If the seam's interval shape does not fit the user edit or the agreement-code writer, that writer's brief reports a STOP and
never falls back to a committed read (R14).

### W1 — inputs plumbing (no arithmetic; PIN-1 a gate)

*Plain language:* the institution's eighteen flex settings, its customary days and each person's flex membership are
frozen into every month's proof, and their editors start taking the "pay inputs" lock and telling HR which paid months
a change reaches. Nothing reads them for pay yet, so no payslip may move.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15010** | `data-model` — `Data Model (extended into src/SharedKernel/StatsTid.SharedKernel/Segmentation/PlanInputs.cs and docker/postgres/init.sql: customary_days and employee_hr_facts only, cross-domain authorized)` | **The shapes of P-6, P-7, P-8, P-11, P-12, P-14 (REF:167-175).** `AgreementRuleConfig` gains the eighteen settings as nullable members (`OfficeHours` a window list), each omitted when null; `PlanInputs`: `FrozenPiece.OnFlexScheme` (`bool?`, null = on), the settlement piece's day-after membership (O-2, kept for the exit arithmetic only), **the frozen membership timeline from the ledger start to M's last day plus one day, membership facts only and independent of employment** (C3-R1 as amended by R4; a plan-level member beside the pieces, since employed pieces cannot carry days outside employment, `PeriodCalculationService.cs:1250`), whose rows are **maximal runs of equal resolved membership**: null resolves to on, and a row exists only where the resolved value changes (R5; regime and membership share one HR-facts row, `init.sql:1032-1041`), `FrozenConfigRun`'s per-day customs (each entry carries the paid mode, so the core can credit `GIVEN_TO_ALL` only, R7); the customs precedence as a pure SharedKernel function (agreement-scoped before "all", a single date before a recurring one; `CustomaryDayRepository.cs:111-121`'s key leaves no tie); the void status of a customary day and of an HR-facts row not yet started, with their CHECKs; the events' action vocabulary (`CustomaryDayChanged`, `EmployeeHrFactsChanged`) | `Models/AgreementRuleConfig.cs`, `Segmentation/PlanInputs.cs`, the two Events, one new Models file, `init.sql` | PAT-001, PAT-004, DEP-003, ADR-005, ADR-016, ADR-017, ADR-018 | CI-W0 green | M |
| TASK-15010-T | `test-qa` | Every new member round-trips, the timeline's window and maximal runs included; a manifest written before reads each as "not set"; G1 and G4 re-captured (P-5's W1 cells only) | `tests/**` | ADR-016, ADR-045 | 15010 returned | M |
| **TASK-15011** | `backend-infrastructure` | **P-6's overlay, P-9 for customs, P-11 (REF:167, :170, :172).** The local-profile overlay of the eighteen (`ConfigResolutionService.ApplyProfileOverlay`, `:202-281`), local only; the customs writer takes the pay-inputs lock first, lands `CUSTOMARY_DAY_CHANGE` rows for the exported months and settled years the change reaches, and joins the lock census; a custom not yet started can be voided. **Cut 3, taken now (R7):** the writer refuses `ON_REQUEST` on create and update with a named 400 (`PaidModes`, `CustomaryDayEndpoints.cs:45`; the CHECK at `init.sql:995` stays), so no month can freeze one; interim: book `LEAVE_WITH_PAY` | `ConfigResolutionService.cs`, `CustomaryDayEndpoints.cs`, `CustomaryDayRepository.cs`, `HrBackdateWorklistRepository.cs` (the kind and its writer), the customs contract (REGEN) | ADR-017, ADR-040, PAT-015, PAT-019, PAT-026 | 15010 merged | M |
| TASK-15011-T | `test-qa` | The overlay per member (Unit); Docker: the custom's worklist rows; void a not-yet-started custom, refuse a started one; `OnRequestCustom_RefusedOnCreateAndUpdate` (F; R7); the lock census row | `tests/**` | PAT-015 | 15011 returned | M |
| **TASK-15012** | `backend-infrastructure` | **P-9 for HR facts, P-10, P-14 (REF:170-171, :175).** The HR-facts writer takes the pay-inputs lock first; every membership write (create, in-place update, supersede, void, replace) lands `HR_FACTS_CHANGE` rows listing the exported months from **one day before the earliest day whose membership differs between the old and the new timeline** (R2); facts may be dated forward; "never before the open row" stays (`EmployeeHrFactsEndpoints.cs:209-214`), its `shortcut(QUAL-BF-009)` (`:137`) rewritten to the remaining limit; a not-yet-started row can be voided or replaced; a save dated before a scheduled row is refused, naming the row to void or replace first (`ROADMAP.md:342` item (3)) | `EmployeeHrFactsEndpoints.cs`, its repository, `HrBackdateWorklistRepository.cs` (the kind and the reach writer), the HR-facts contract (REGEN) | ADR-040, PAT-025, PAT-026, PAT-015, RES-003, ADR-007 | 15011 merged (both edit the worklist repository) | M–L |
| TASK-15012-T | `test-qa` | `HrFactsReachTests`: the five write kinds each list from one day before the earliest changed day (an undone off-change lists the month holding its exit); future-dated facts; void and replace; a save before a scheduled row refused by name; the self-write 403 kept; the lock census row; M-16 | `tests/**` | ADR-040, PAT-015 | 15012 returned | M |
| **TASK-15013** | `payroll-integration` | **P-7, P-8, P-13 (REF:168-169, :174).** Two read-only cross-context readers (`employee_hr_facts`, `customary_days`; the `PostgresOrganisationHistoryReader` precedent, Payroll `Program.cs:146`); a change of **resolved** membership is a planner boundary (never a regime-only row, R5); `OnFlexScheme` frozen on each piece, the day after on the settlement piece (O-2's exit only); **the membership timeline built at the freeze from the HR-facts reader alone — from the ledger start to M's last day plus one day, independent of employment and of the pieces, in maximal runs of resolved membership (R4, R5)**; customs frozen per configuration run as a per-day list with P-12's precedence and each entry's paid mode; the recheck (`PeriodCalculationService.cs:1935-1945`) covers all three. No arithmetic reads them | `PeriodCalculationService.cs` (the boundary sources, the freeze, the recheck), two new reader pairs under `…/Payroll/Services/`, Payroll `Program.cs` (two registrations) | ADR-016, ADR-040, PAT-022, PAT-005, FAIL-007 | 15010 merged | M–L |
| TASK-15013-T | `test-qa` | `CustomEdit_TripsTheRecheck`, `MembershipEdit_TripsTheRecheck` (Docker, REF:287); boundary and freeze facts (Unit), with **M-20's own fact** `FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne` asserting the frozen rows (R9); **R4's cases:** a hire on 20 February with membership off from 10 February and on from 15 February (the timeline holds the off interval) and a mid-month leaver with a later membership change; a regime-only row and a null → explicit-on row add no boundary (R5), as the unit facts `FrozenTimeline_RegimeOnlyRow_OneRun` and `FrozenTimeline_NullToExplicitOn_OneRun` (M-38, moved here at draft 3, R16); a W0 manifest replays; M-19, M-20, M-38 | `tests/**` | ADR-016 | 15013 returned | M |
| **TASK-15014** | `ux` | `HrFactsSection.tsx` (future dates; void and replace; the refusal naming the scheduled row); `CustomaryDaysEditor.tsx` (void; **the `ON_REQUEST` option removed**, `:45`, R7); `WorklistList.tsx` (`CUSTOMARY_DAY_CHANGE`, `HR_FACTS_CHANGE`) | those files, their tests, `api-types.ts` | ADR-011, PAT-012, PAT-018 | 15011, 15012 merged (REGEN) | M |

### W2a — the calendar split and the demo's draw-free moves

*Plain language:* one holiday calendar for the whole system (Grundlovsdag is not a holiday), the two calculations
stage 1 needs (a month's norm, a day's planned hours), and a demo generator that no longer puts vacation on Christmas
Day — moving those days without drawing a single new random number.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15020** | `test-qa` | **The draw fingerprint (P-3; REF:109, :316)** for worlds 47 and 45, captured on the **unchanged** generator: an R pin, its literals frozen from this merge (Block G) | `tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs` (new) and its data | FAIL-006 | CI-W1 green; alone | S |
| **TASK-15021** | `rule-engine` | **S1-1's calendar, S1-2's and S1-5's pure functions (REF:178, :181, :183).** `DanishCalendar` (SharedKernel `Calendar/`), keyed by date: the ten holidays, Store Bededag before 2024, the two supplement windows (ADR-043 D9); `SupplementRule` reads it (`SupplementRule.cs:56`); `DanishPublicHolidays.cs` retires (its one reader moves); the month-norm function (each weekday's norm at its fraction, minus weekday holidays); the planned-hours function (0 on a holiday; under `OFFICE_HOURS` the weekday's window, unless cut 4; else § 7 nr. 2) | `src/SharedKernel/StatsTid.SharedKernel/Calendar/**`, `SupplementRule.cs` | ADR-043, DEP-001, ADR-003, PAT-002 | 15020 merged | M |
| TASK-15021-T | `test-qa` | June 2026 = 162.80 h; June 2025 = 148.00 h; March 2026 = 162.80 h; April 2026 = 140.60 h (2, 3, 6 April) by hand; Store Bededag 2023; `DanishPublicHolidaysTests` retired with its type, its cases moved to `DanishCalendarTests`; M-21, M-22 | `tests/**` | ADR-043 | 15021 returned | M |
| **TASK-15022** | `backend-infrastructure` — `Backend + Infrastructure (extended into tools/StatsTid.DemoSeed/** and the generated docker/postgres/99-demo-seed.sql, by the tool only, cross-domain authorized)` (the DemoSeed task) | **S1-1's generator moves (REF:179-180).** The demo holiday list delegates to `DanishCalendar` (`DanishHolidays.cs:55-72`); the work builder skips whole paid `GIVEN_TO_ALL` customs (`AllocatedMonthBuilder.cs:86`); a pass over the **finished** pick list moves an absence the picker landed on a holiday or a whole paid custom to the next free non-boundary working day of the month, wrapping to the month's earliest, failing the generator by name if none is free; no RNG draw added; a log of every moved absence (before, after); the committed seed regenerated by the tool; the two `tools/` remarks that name the dropped table made true-now (`AllocatedMonthBuilder.cs:14`; `DanishHolidays.cs:9-13`; R6) | `tools/StatsTid.DemoSeed/Generation/DanishHolidays.cs`, `AllocatedMonthBuilder.cs`, `DemoGenerator.cs`, the generated seed | FAIL-006, ADR-043 | 15021 merged | M |
| TASK-15022-T | `test-qa` | `MovedAbsenceLogTests.Worlds47And45_EqualTraceNB` (the six moves; REF:316); the wrap failure by name; the fingerprint green unedited; `DanishHolidaysTests` re-pointed at "the generator's expected workdays equal the send check's" (its premise, the table, goes with DV-5), and the remark at `tests/StatsTid.Tests.DemoSeed/AllocatedMonthTests.cs:13` made true-now (BC-15); the DemoSeed goldens re-captured, each diff reported; M-17, M-18 | `tests/StatsTid.Tests.DemoSeed/**` | FAIL-006 | 15022 returned | M |
| **TASK-15023** | `backend-infrastructure` — `Backend + Infrastructure (extended into docker/postgres/init.sql: danish_public_holidays only, cross-domain authorized)` | **The send check on the calendar (S1-1, REF:178), and S1-9's "a whole paid `GIVEN_TO_ALL` custom counts as covered" (REF:189) pulled into W2a by DV-1.** `ApprovalEndpoints.cs:2503-2515` reads `DanishCalendar`, and a day holding a whole paid `GIVEN_TO_ALL` custom for the employee's organisation and agreement counts as covered; the `danish_public_holidays` table and its seeds dropped (DV-5) | `ApprovalEndpoints.cs` (the send check), `init.sql` | ADR-043, ADR-040, DEP-004 | 15021 merged | S–M |
| TASK-15023-T | `test-qa` | June with 5 June empty: refused unless a custom covers it; 24 December covered by the custom; a census of Regression facts that send a June month leaning on Grundlovsdag, each re-pinned with its reason; **the table's readers (R6):** census command `git grep -n danish_public_holidays -- tests tools`, every hit classified; the eight Regression helpers that query the table (`Approval/SelfApprovalGuardTests.cs:530`, `Approval/SendCommandMatrixFixture.cs:137`, `Approval/SendConcurrencyTests.cs:122`, `Leaver/LeaverHrOnlySupport.cs:236`, `Outbox/AllocationGateTests.cs:365`, `Outbox/AllocationPredicateCharacterizationTests.cs:460`, `Outbox/SendCheckIntervalOnlyTests.cs:156`, `Security/OrganisationDriftGuardRoutesTests.cs:925`) re-pointed at `DanishCalendar`; the `tools/` and DemoSeed-test hits are 15022's and 15022-T's | `tests/**` | ADR-043 | 15023 returned | M |

### W2b — the monthly core (marker `monthly-norm-v1`)

*Plain language:* the engine stops judging weeks. A month's norm, a month's worked and credited hours, and the
difference goes to flex, settled one on-scheme stretch at a time.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15030** | `rule-engine` — `Rule Engine (extended into src/SharedKernel/StatsTid.SharedKernel/Models/TimelineEvaluationResponse.cs, its marker remark, cross-domain authorized)` | **S1-2, S1-3, S1-5, S1-6's day rule, S1-9's credit, S1-10, RQ-d (REF:181-184, :189-190).** The monthly core replaces the weekly core's evaluation: the month norm from 15021's function; credits through `DayAllocation`, planned from the planned-hours function and the custom first from the frozen per-day list — **`GIVEN_TO_ALL` customs only; a frozen `ON_REQUEST` entry credits nothing** (cut 3, R7); an off-scheme day's hours, credits and norm out of flex (its pay line and quota use unchanged); flex for everyone, hour for hour; `OVERTIME_CALC` a row id with no lines; `SupplementRule.Evaluate` returns no lines; `AC_RESEARCH` and `AC_TEACHING` settle on the same month norm; marker `monthly-norm-v1` | `src/RuleEngine/**`, the Models file | ADR-002, ADR-003, ADR-043, ADR-016, RES-001, PAT-006, DEP-002 | W2a merged, CI-W2a read | L |
| TASK-15030-T | `test-qa` | June 2025 = 148.00 h closing +6.00 h (`ADR-043:69-75`'s worked example); no `OVERTIME_*` or `MERARBEJDE` line, `SUPPLEMENT_CALC` empty, three timeline rows (REF:294); the custom first and worked hours on a custom; `FrozenOnRequestCustom_CreditsNothing` (R7, M-43); the marker census to v1, a v4 manifest refused by name; the weekly core's tests retired or re-pinned, each with its reason | `tests/**` | ADR-043 | 15030 returned | L |
| **TASK-15031** | `rule-engine` — `Rule Engine (extended into src/SharedKernel/StatsTid.SharedKernel/Models/FlexEvaluationResponse.cs and TimelineEvaluationResponse.cs, cross-domain authorized)` | **S1-6's stretches, S1-7's arithmetic, S1-8's exit (REF:184-188); the engine half, DV-8.** `FlexBalanceRule` rewritten: on-scheme stretches in date order; at an exit stretch's end settle, cap test, exit, balance 0; the next stretch from 0; the month-end cap test on the last stretch; the plus cap `FlexPlusCapHours` (forfeit; none → `NO_CAP_CONFIGURED`); the minus cap a recorded breach; the daily credit cap per day; `FLEX_PAYOUT` only as the configured 1:1 cash action (unless cut 2); `LEAVER` at the frozen `SettlementCutoff`, `LEFT_SCHEME` at the last day on the scheme; the dated exit list and the result's cap state, removed hours, exit sums, breach and daily excess; **the identity** closing = opening + delta − cap-removed − exit-forfeited + exit-deficit. The engine stops reading `MaxFlexBalance` | `FlexBalanceRule.cs`, the core, the two Models files | ADR-043, ADR-002 | 15030 merged | L |
| TASK-15031-T | `test-qa` | The identity on every fixture; intra-month on → off → on (opening +10, later stretch +5: exit on the 9th forfeits 10, closing +5); two exits; a negative balance at the exit; predicates (i) and (ii) as engine facts; M-23, M-24 | `tests/**` | ADR-043 | 15031 returned | M–L |

### W2c — payroll: the record, caps, the leaver, the scheme exit, the stale-month check

*Plain language:* payroll writes what the engine now decides: the cap's outcome, the hours forfeited, the exits, and
each month's membership history in readable text, so that a later change to that history stops payroll by name instead
of leaving a wrong balance. The central caps nobody agreed are dropped.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15040** | `data-model` — `Data Model (extended into docker/postgres/init.sql: payroll_export_records and the flex_above_cap_action CHECK only, cross-domain authorized)` | **The record and the CHECK (REF:186-187).** `payroll_export_records` gains `flex_cap_state`, `flex_cap_removed_hours`, `flex_exit_kind`, `flex_exit_date`, `flex_exit_forfeited_hours`, `flex_exit_deficit_hours`, `flex_minus_cap_breach_hours`, `flex_daily_cap_excess_hours`, `flex_membership_stretches` (readable text); the CHECK `payroll_export_records_balances_paired` rewritten in **both** places (`init.sql:4889-4893`, `:5410-5417`) exactly as REF:187; `flex_above_cap_action` gains the 1:1 cash value (`:928`; not if cut 2); **DV-3:** `PayrollExportGenerated` and `RetroactiveCorrectionRequested` mirror the new columns, and by NR-1's lean carry the dated exit list; `PeriodCalculationResult` gains the members | the Events and Models files, `init.sql` | ADR-034, ADR-018, DEP-003, PAT-001, ADR-026 | W2b merged | M |
| TASK-15040-T | `test-qa` | The CHECK refuses a `LEAVER` or last-day `LEFT_SCHEME` record with a non-zero closing, an `OFF_SCHEME` record with a non-zero balance, a ledger record without stretches (Docker); G1's W2c mirror cell; M-25 | `tests/**` | ADR-034 | 15040 returned | M |
| **TASK-15041** | `backend-infrastructure` — `Backend + Infrastructure (extended into src/SharedKernel Config/, Models/ and the three role-override Events; init.sql's max_flex_balance columns and seeds and role_config_overrides' max_flex_balance and norm_period_weeks; and the compile-breaking test lines, deletion only, cross-domain authorized)` (TASK-14816's precedent, `7b694f69`) | **S1-7's drop (REF:185, :225-234).** `max_flex_balance` leaves the 26 files of the C3-R5 table (113 occurrences under `src`) except the migrator's recognised key name; `role_config_overrides.max_flex_balance` and `norm_period_weeks` retire with their three events' members (types and registrations kept; stored payloads still deserialise); **the migrator** stops copying the cap (`LocalAgreementProfileMigrator.cs:567`, `:573`, `:583`), its assertion 4 loses the column (`:391-399`), and a legacy `MaxFlexBalance` key is recognised by a name held in the migrator, dropped and counted, never an error; a legacy group whose only key was it creates no profile row; the key leaves `LocalAgreementProfile.cs:90`'s map (BC-6). Test lines the removal stops compiling lose only those lines | the 25 other `src` files of the table, the migrator, `init.sql`, the compile-breaking test lines | ADR-017, ADR-024, DEP-003, ADR-043 | 15040 merged | L |
| TASK-15041-T | `test-qa` on the stack | `RoleConfigOverrideRetiredMemberTests` extended (`maxFlexBalance`, `normPeriodWeeks`); `ProfileMigrationTests` (`:76-95`, `:482`) and `ProfileTestSchema.cs:82` re-pinned (the retired key dropped by name and counted; a group whose only key was it creates no row); G1 and G4 re-captured (W2c's role-override cells); the census of the 78 test files that name the field (254 occurrences, BC-7), every hit classified; M-30 | `tests/**` | DEP-003, ADR-017 | 15041 returned | L |
| **TASK-15045** | `backend-infrastructure` (the DemoSeed task) — `Backend + Infrastructure (extended into tools/StatsTid.DemoSeed/Generation/SqlEmitter.cs, the generated docker/postgres/99-demo-seed.sql, tests/StatsTid.Tests.DemoSeed/ConfigStageSeedingTests.cs and tests/StatsTid.Tests.DemoSeed/Golden/golden-legacy-smoke.sql, cross-domain authorized)` | **R5 (REF:68, :102).** The emitter stops writing the legacy column (`SqlEmitter.cs:181`); the seed regenerated by the tool (`99-demo-seed.sql:7254`); the expected insert (`ConfigStageSeedingTests.cs:28`) and the legacy golden (`golden-legacy-smoke.sql:137`) lose it | those four files | FAIL-006 | 15041-T on the stack | S |
| **TASK-15042** | `ux` | The editors' cap fields gone: `ProfileEditor.tsx`, `AgreementConfigEditor.tsx`, `PositionOverrideManagement.tsx`, their tests and fixtures (23 `frontend/src` files name the field, `api-types.ts` among them) | those files | ADR-011, PAT-012 | REGEN on the stack | M |
| **TASK-15043** | `payroll-integration` | **The recording (REF:186, :188, :193-197).** The record writes the new columns from the engine's result; a wholly off month writes a ledger record by the usual link (`OFF_SCHEME`, opening = closing = 0, no cap test); the leaver's exit at the frozen cutoff, closing 0; `FLEX_PAYOUT` only for the 1:1 action; the exit list on the result; DV-3's mirror on both events; the identity holds on every record written. **M's stretches (R4, R5)** are written from the frozen membership timeline alone, cut to M's calendar days plus the day after, **never from the pieces**, by one pure builder that **only cuts** the timeline to the record's window: the maximal runs of equal resolved membership (null = on) are already the frozen timeline's, built by 15013 (R16), and the builder never sees an HR-facts row | `PeriodCalculationService.cs` (the flex settlement and the record), the stretch builder (a new pure helper under `…/Payroll/Services/`), `PayrollExportService.cs`, `PayrollExportRecordRepository.cs`, `RetroactiveCorrectionService.cs` | ADR-034, ADR-043, ADR-013, ADR-016, PAT-005, PAT-027 | the 15041 stack merged | L |
| TASK-15043-T | `test-qa` | The stretch builder's unit fact `Stretches_FromTimelineNotPieces_MidMonthHire` (M-41) (draft 2's two `…_SameStretches` facts removed at draft 3: the builder only cuts; R16); Docker: March and April 2026 chained (OK24 capped → `FORFEITED`; OK26 none → "no flex cap configured"; April's norm 140.60 h by hand; REF:293); forfeiture, no cap, minus-cap breach, daily excess, 1:1 cash only when configured (REF:296); intra-month, two exits, across months with a correction, a negative at the exit, off from the first month (REF:297-299); O-2 forward and backdated (REF:300); leaver and next-month rehire (REF:309); M-29 | `tests/**` | ADR-034, ADR-043 | 15043 returned | L |
| **TASK-15044** | `payroll-integration` | **The stale-month refusal (C3-R1, REF:198-201).** `FlexLedgerRecord` (`FlexLedgerOpening.cs:459-467`) gains the stretches and the last exit's kind and date; the walk (`:253-292`) compares every ledger record from S to P, **S included**, raw records skipped, with **M's frozen membership timeline cut to that record's own window** (its calendar days plus the day after; R4), built by 15043's builder, and refuses `payroll-prior-month-stale` naming the earliest month whose stored stretches differ (the inner kind in the diagnostic, never in the body, the walk's convention); the link comparison unchanged; then each later month in order (`:279-290`); on every calculation, corrections included. **A month with no EMPLOYED day is skipped by the stretch comparison too, as the walk already skips it (`:255-258`, R-14).** *Proved by the R5 trace* (`.claude/plans/s150/trace-R5-no-employed-day.md`): an employment-date correction can leave an exported month with no employed day while its ledger record stays as it was — neither date writer refuses on export state, the only guard being the strand check on live registrations (`EmploymentWindowStrandCheck.cs:57-80`), and the writers raise only `EMPLOYMENT_WINDOW_CHANGE` worklist rows. Naming such a month would be a dead end, because its correction derives nothing (`FlexLedgerOpening.cs:76-78`); **its successor is the month that is calculated or named**: it re-derives as REHIRE 0 (case 4c, `:371`), or is named stale if it was recorded CHAINED (`:76-78`). *(Unverified premise, which the rule does not depend on: whether export admits a zero-registration month.)* | `FlexLedgerOpening.cs`, the record reader | ADR-034, ADR-013, ADR-040, PAT-027 | 15043 merged | M–L |
| TASK-15044-T | `test-qa` | Docker: the undo (REF:301); the simple, deep, late-undo, interior-old and no-false-refusal cases (REF:302-308); a membership change inside S names S, **the calculated month being S+1** (M-28; R16), the deep and interior-old cases each changing a month other than S (M-26); predicates (i) and (ii) as unit facts of the comparison; **R4:** a hire on 20 February with membership off 10–14 February and on from the 15th — March refuses nothing; after a later change to February's membership March names February, and February's correction clears it (Codex B2's case); a mid-month leaver with a later membership change; **R5:** `RegimeOnlyEdit_RefusesNothing`, `NullToExplicitOn_RefusesNothing` (Docker, **no mutation claim**: M-38 is 15013-T's, R16); **the R5 trace's pin:** `NoEmployedDayMonthWithMembershipChange_NotNamed_SuccessorCase4c` — an exported month whose start-date correction leaves it with no employed day, holding a membership change inside it, is not named, and its successor is calculated per case 4c (M-42) — **the fixture exports the month first, then saves the membership change and the date correction** (R16); M-26 … M-28 | `tests/**` | ADR-034, ADR-040 | 15044 returned | L |

### W2d — the Backend's month norm and the screens

*Plain language:* the screens and the Backend learn what payroll now knows: holidays worth 0, customary days credited
as the day's first row, closure days showing their debit, and days off the flex scheme left out of the flex total.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15050** | `backend-infrastructure` | **S1-2 (QUAL-226), S1-5, RQ-f, P-3's served fields (REF:181, :183, :139-143).** `DailyNormCalculator` from 15021's month-norm function; the Skema day bound reads the planned-hours function (unpaid leave included), its `shortcut(QUAL-BF-001)` (`SkemaEndpoints.cs:2112`) retired; paid absence on a fully credited day refused like a weekend (RQ-f); the month read serves per day the planned hours, the closure flag, the custom's hours (**unclipped**, C3-R3; **`GIVEN_TO_ALL` customs only**, the same rule as pay, R17) and the flex membership (C3-R4), and per saved absence row its credited hours | `SkemaEndpoints.cs` (the bound `:2090-2125`; the month read `:397-512`), `DailyNormCalculator.cs`, `ConsumptionCalculator.cs` (the divisor), the Skema contract (REGEN) | ADR-043, ADR-032, PAT-010, PAT-031 | W2c merged | L |
| TASK-15050-T | `test-qa` | `ScreenParityTests` over a month with a holiday and a mid-month fraction change, the closure day and the intra-month membership case (REF:292, :313, :315); the shared table's W2d rows (P-2); RQ-f (Docker); M-34 | `tests/**` | ADR-043 | 15050 returned | M–L |
| **TASK-15051** | `backend-infrastructure` | **S1-9's writer, RQ-g, RQ-h (REF:189).** The customs writer re-derives quota use for its scope (Block C; R7); RQ-g: the customs editor refuses `FROM_TIME` without a window, and the local-profile writer refuses removing a window a `FROM_TIME` custom depends on; RQ-h: the send check accepts an empty closure day; if cut 4 is taken the profile validator refuses `OFFICE_HOURS` (the `ON_REQUEST` refusal is 15011's since draft 2, R7); **W2d-6:** F14's set-based hand-off (R-5a-73) and QUAL-BF-013's upgrade, in the customs hand-off | `CustomaryDayEndpoints.cs`, `ConfigEndpoints.cs` (the window-removal refusal), `ApprovalEndpoints.cs` (the closure day), `Validators/ProfileAlignmentValidator.cs` (only if cut 4); **W2d-5:** `HrBackdateWorklistRepository.cs` (the customs hand-off only), `QuotaUseDeriver.cs` (one optional day filter on `RederiveIntervalAsync`), `LocalAgreementProfileRepository.cs` (one read-only method) | ADR-043, ADR-032, PAT-015 | 15050 merged | M–L |
| TASK-15051-T | `test-qa` | Docker: the custom over a vacation (R7, REF:310); the office-hours change re-derives (unless cut 4); replay after live edits to customs, membership and office hours (REF:311), proved by M-39 (replay re-reads live customs; R11); RQ-g both directions; RQ-h (REF:312) | `tests/**` | ADR-043 | 15051 returned | M |
| **TASK-15052** | `ux` | **P-3, W2d (REF:139-143, :243).** `computeDayDiffs`: the closure flag (never skipped; −norm when empty); the custom's credit = min(custom hours, max(0, planned − round(worked, 2))) from live work; per-day membership and one flagged-days total for the grid's trailing total and "Denne måned"; an off-scheme day marked "not flex"; a wholly off month "Ikke på flexordning" and 0; a saved clipped row's credited hours shown only while the day's cells **and work intervals** equal the served ones. `SkemaGrid.tsx`, `ManagerSkemaGrid.tsx`, `SkemaPage.tsx`: holidays with 0 norm, customs as the day's row, closure days marked. M-31 … M-33 | those files, `useSkema.ts`, `useBalanceSummary.ts`, their tests, `api-types.ts` | ADR-011, PAT-007, PAT-012, PAT-018 | REGEN on 15050's branch | L |
| **TASK-15054** | `backend-infrastructure` | The figures the screens read from the record: the balance summary and the team overview (`ApprovalEndpoints.cs:1286-1287`, `:1450-1455`; `FlexLedgerReadRepository`) serve the month's cap state, forfeited hours, exits, minus-cap breach and daily excess (cross-context reads, ADR-034); the HR-facts editor's pre-save balance (the latest recorded closing). **The brief names each endpoint that serves a new field and its existing scope check** (R11, the unproven NOTE on 15054) | those reads and their contracts (REGEN on merged master, R10) | ADR-034, ADR-040, PAT-010 | 15051 merged (serial W2d order, R10) | M |
| TASK-15054-T | `test-qa` | Contract tests for the served figures; the withheld states unchanged; **no caller outside an endpoint's existing scope reaches a new field:** a 403 where the endpoint answers one (the balance summary per employee; the team overview's role policy), and no row where scope is a roster filter (the team overview) (R11; W2d-12) | `tests/**` | PAT-010, ADR-035 | 15054 returned | S–M |
| **TASK-15053** | `ux` | `BalanceSummary.tsx` (forfeited at the cap, the month's exits, the breach, the daily excess, "Ingen flexgrænse"); `TeamOversigt.tsx`; `HrFactsSection.tsx` (the balance and a warning before an off-change); HR's leaver list under `frontend/src/pages/admin/opfoelgning/` (named at dispatch) | those files, tests, `api-types.ts` | ADR-011, PAT-012, PAT-018 | 15052 merged; REGEN on merged master after 15054's merge (R10) | M |

### W2e — cuttable: the manager's cap exception (on-request customs CUT at draft 2)

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15060** | `backend-infrastructure` — `Backend + Infrastructure (extended into init.sql: the exception table, and `EXCEPTION` in `payroll_export_records_balances_paired`'s cap-state list, both places (W2c adjudication, Ruling 1); SharedKernel Events: its events, cross-domain authorized)` | **HRP-029 (REF:205; cut 1).** A dated exception for one person, decided by someone with approval authority over the person, never on one's own balance (403, the self check first, W2e-11); the decider's authority arm recorded (W2e-12); written under the pay-inputs lock with `FLEX_CAP_EXCEPTION_CHANGE` worklist rows, in the lock census; event, audit row, audit mapper; no "removes nothing" CHECK clause (W2e-5 struck by OQ-W2e-1 = (b), R-D73) | the writer and its repository, contract (REGEN), `init.sql`, Events; **granted (W2e-3):** `EventSerializer.cs`, Backend `Program.cs`, `ApiEndpoints.cs`, `BackdateWorklistRowCreated.cs` (remarks), `BalanceResponses.cs` (the attribute and remarks), `FlexLedgerReadRepository.cs` (remarks) | ADR-007, ADR-009, ADR-035, RES-003, ADR-026, ADR-018 | W2d merged | M |
| TASK-15060-T | `test-qa` | Four-eyes and the 403 (Docker); the lock census row; G1's W2e cell; reverses TASK-15040-T's "`EXCEPTION` is refused" fact and updates `PayrollExportRecordsTestSchema.cs` (W2e-7); the CHECK accepts `EXCEPTION` with removed hours above 0 (R-D73) | `tests/**` | RES-003 | 15060 returned | M |
| **TASK-15061** | `payroll-integration` — `Payroll Integration (extended into Segmentation/PlanInputs.cs, cross-domain authorized)` | Frozen on every piece of its month (the recheck's piece comparison covers it, `EnsurePayInputsUnchanged`, `PeriodCalculationService.cs:2403-2420`); the engine half is TASK-15091's (W2e-1, R-D73) | PCS, `PlanInputs.cs`, its reader; **granted (W2e-9):** Payroll `Program.cs` (the registration), remarks in `PeriodCalculationResult.cs`, `PayrollExportGenerated.cs`, `RetroactiveCorrectionRequested.cs` | ADR-016, ADR-043 | 15060 and 15091 merged | M |
| TASK-15061-T | `test-qa` | Revoking an exception trips the recheck (REF:317); the exception frozen on every piece; the correction route and the unused exception (W2e-14); G1 and G4 cells | `tests/**` | ADR-016 | 15061 returned | M |
| **TASK-15062** | `ux` | The manager's exception action, as one reusable component in the team overview's expanded row; `WorklistList.tsx` (`FLEX_CAP_EXCEPTION_CHANGE`); the `EXCEPTION` line in `flexOutcomeLines` (W2e-10, R-D73) | the screen, tests, `api-types.ts`; **granted (W2e-10):** `BalanceSummary.tsx` (`flexOutcomeLines` and its remark) | ADR-011, PAT-012 | REGEN on 15060's branch | S–M |
| **TASK-15091** | `rule-engine` | **The engine half of HRP-029 (W2e-1, R-D73).** The piece member `FlexCapException`; only the month-end cap test honours it (OQ-W2e-1 = (b)): it removes nothing, `EXCEPTION` where hours were kept; a test before an exit runs as without one; a period whose pieces disagree is refused (W2e-13); marker unchanged | `EvaluateTimelineRequest.cs`, `RuleRegistry.cs`, `WeeklyTimelineCore.cs`, `FlexBalanceRule.cs`; remark only: `FlexEvaluationResponse.cs` | ADR-002, ADR-043 | W2d merged | S |
| TASK-15091-T | `test-qa` | The engine unit facts (W2e-1, R-D73): the exception at the month-end test, the test before an exit unchanged, fact 1f `NO_CAP_CONFIGURED`, the mixed-pieces refusal, a request without the member returns today's result | `tests/**` | ADR-043 | 15091 returned | S |
| **TASK-15095** | `ux` | **HR's exception screen (OQ-W2e-2 = (a)).** TASK-15062's component on HR's employee page, with a month field, for people in HR's scope who are still employed; the departed-person half stays with OQ-W2d-1 | the screen, its tests | ADR-011, PAT-012 | 15062 merged | S |
| ~~TASK-15063~~ | **CUT** (cut 3, taken at draft 2; R7) | `ON_REQUEST` customs. Deferred because under-specified, not too large: crediting is engine arithmetic outside this task's scope, and five domain points are open — the absence type of the booked row; whether it has a pay line or a wage-type mapping; hours above the custom; behaviour after a void; whether the frozen custom carries its mode for this purpose. Interim: book `LEAVE_WITH_PAY`. The refusal is 15011's; a ROADMAP backlog row carries the five points (O-7) | — | — | — | — |
| ~~TASK-15063-T~~ | **CUT** (with 15063) | — | — | — | — | — |
| ~~TASK-15064~~ | **CUT** (with 15063; 15014 removes the option) | — | — | — | — | — |

### W3 — F1 and the week-based fields retire

*Plain language:* the machinery that settled pay week by week (F1), the "approve last month first" rule it forced, and
every setting that only made sense with weeks leave the code, proved by a repository-wide search.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15073** | `rule-engine` | `NormCheckRule` (`:35-93`): `NORM_CHECK_37H` (and its `WEEKLY` alias) reports the month norm, actual hours and deviation; the multi-week mode, `NORM_CHECK_MULTIWEEK` and `EffectiveNormPeriodWeeks` go; the annual mode keeps the annual norm for the norm report (RQ-d); `RuleRegistry.cs`'s aliases; `WeeklyTimelineCore.cs` renamed `MonthlyTimelineCore.cs`, its weekly parts deleted (W3-1); `DayNorm.cs:14`'s remark true-now. **`WeeklyContext.cs` is NOT deleted here** (R1: it still has callers in payroll, the worklist and the date endpoint; 15076 deletes it last) | `src/RuleEngine/**`, `src/SharedKernel/**/Calendar/**` (not `WeeklyContext.cs`); **granted (W3-1, W3-4):** `DailyNormCalculator.cs:31`, comment only; in `tests/**` the identifier `WeeklyTimelineCore` → `MonthlyTimelineCore` where it names the class, nothing else on the line (W3-1); **deletion only (W3-2):** the test lines that stop compiling, `RuleRegistryClassificationTests.cs:69`, `:122` and `NormPeriodWeeksConstantTests.cs:61-62` | ADR-002, ADR-015, ADR-043 | CI-W2 green | M |
| TASK-15073-T | `test-qa` | The month-norm report; `LegacyDispatchOnCoreTests`, `NormPeriodWeeksConstantTests`, `PlannerCellTests`, `PlannerPerfBudgetTests` re-pinned or retired, each with its reason; WP9 (W3-9); the registry inventory at 16; the parity fact and the piece-before-the-period fact (W3-8, W3-9); M-35 | `tests/**` | ADR-043 | 15073 returned | M |
| **TASK-15070** | `payroll-integration` — `Payroll Integration (extended into src/SharedKernel/StatsTid.SharedKernel/Models/CalculationResult.cs and Segmentation/CalculationResultMerger.cs, cross-domain authorized)` | **F1's pay path (REF:208).** All four `WeeklyContext` sites in `PeriodCalculationService.cs` go (R1): the opening-week part of `HoursReadStart` (the read starts the day before the month, ADR-039 D5b; W3-6), the context-day reads (`:3890`, `:3948`) and the mid-week check (`:4448-4450`); the mid-week refusal and `agreement-change-mid-week` (Payroll `Program.cs`, `PayrollPlanRefusalProblem.cs`, `PeriodNotCalculableException.cs`); the prior-month approval (`:4476-4544`, called `:903`) and `PriorMonthNotApprovedException` with its mappings; the approval reader and its registration (W3-3); Do 7 (`PayrollExportService.cs:337-341`, the throw `:669`); the Sunday half of Q7 (b) (`RetroactiveCorrectionService.cs:674`; W3-7); `CalculationResult.NormPeriodWeeks` (`CalculationResult.cs:12`, `CalculationResultMerger.cs:142`, PCS `:4598`, `:4693`, `:4894`) by TASK-14816's precedent. HRP-024 retires; the ledger's months-in-order refusals stay | listed; **comment only (W3-4):** `IRecordedHoursReader.cs`, `ProjectionHoursReader.cs`, `IOrganisationHistoryReader.cs`, `HttpRuleClassificationProvider.cs`, `Segmentation/PlanInputs.cs`, `SplitBehavior.cs`, `MergeStrategy.cs`, `Span.cs`, `Events/RetroactiveCorrectionRequested.cs`; **deletion only (W3-2):** the test lines its brief's contract 10 lists (R-D93) | ADR-016, ADR-034, ADR-013, DEP-003 | 15073 merged | L |
| TASK-15070-T | `test-qa` | A month opening mid-week with M−1 not approved calculates; a not-recorded M−1 is still refused after the ledger start (REF:323; W3-10); `CalculationResultRetiredMemberTests` (stored payloads still deserialise); the six `agreement-change-mid-week` and three `PriorMonthNotApproved` test files classified; Do 7's fact and the replay facts (W3-8, W3-11); the recorder race | `tests/**` | DEP-003 | 15070 returned | M–L |
| **TASK-15071** | `backend-infrastructure` — `Backend + Infrastructure (extended into src/SharedKernel/StatsTid.SharedKernel/Events/BackdateWorklistRowCreated.cs, remarks only, cross-domain authorized)` | **F1 in the worklist (REF:208).** `HrBackdateWorklistRepository.cs`: the `QUAL-209` id and its week test (`:365`, `:431-432`; the block mechanism itself is 15092's, W3-18, R-D91, R-D93), `PRIOR_MONTH_REOPENED` and its writer, `NextMonthReachOfReopen` (`:590-596`), `SettlingMondayAfter` and its users in the customs and start-date hand-offs (`:571-572`; the reach returns to the interval's own end, `:1190-1192`); the reopen hook (`ApprovalEndpoints.cs:2155-2168`); `EmploymentDateEndpoints.cs:1001`'s Monday; the Monday rule for the central `HasOvertime`, `HasMerarbejde`, `NormModel` and its `shortcut(QUAL-BF-007)` narrowed (`AgreementConfigRepository.cs:1027`). HRP-001b retires | listed; **comment only (W3-4):** `BackdateWorklistResponses.cs:14-16`, `BackdateWorklistEndpoints.cs:23-26`, `:271-272`; **deletion only (W3-2):** `BackdateWorklistDerivationTests.cs:44-46`, `:499-509`, `:525-557` (R-D93) | ADR-040, PAT-026, PAT-030 | 15070 merged | M–L |
| TASK-15071-T | `test-qa` | The worklist's reach on the interval's own end; `ReopenFlagsNextMonthTests` (renamed `ReopenWritesNoWorklistRowTests`, R-5a-179) and the other three `PRIOR_MONTH_REOPENED` test files; `BackdateWorklistDerivationTests`, `BackdateWorklistResidualDerivationTests` | `tests/**` | ADR-040 | 15071 returned | M |
| **TASK-15076** *(draft 2, R1)* | `rule-engine` — `Rule Engine (extended into tests/StatsTid.Tests.Unit/Calendar/WeeklyContextTests.cs, deletion only, cross-domain authorized)` | **`WeeklyContext` deleted last.** `src/SharedKernel/StatsTid.SharedKernel/Calendar/WeeklyContext.cs` and `WeeklyContextTests.cs` deleted once 15070 and 15071 have removed its last callers (the callers listed in TASK-15076's brief at `11b47f84`). **Gate:** `git grep -n "WeeklyContext\b" -- src tests` prints nothing, then the build | the two files | ADR-002 | 15071 merged | XS |
| **TASK-15072** | `backend-infrastructure` — `Backend + Infrastructure (extended into src/SharedKernel Config/ and Models/; init.sql's norm_period_weeks and overtime_threshold columns and seeds; the compile-breaking test lines, deletion only, cross-domain authorized)` | **The week-based fields (R6; REF:212-223).** `NormPeriodWeeks` leaves every row of the 18 files that remain not done elsewhere (W2c took the role-override row, 15070 the `CalculationResult` row, 15073 the engine row), with `ValidNormPeriodWeeks`; `OvertimeThreshold50/100` leave their files and `init.sql`; AC's 4-week position overrides retire (compiled values and seeds); the compiled override table stays, empty (W3-13); the summary at `AgreementConfigRepository.cs:714` (now `:727-734`), which names `WeeklyTimelineCore` (renamed `MonthlyTimelineCore` by 15073, not deleted; W3-1), is rewritten whole by 15071, and 15072 touches it only if a false sentence is left (W3-22, R-D93) | the files of the census tables below | ADR-014, ADR-017, ADR-024, ADR-043 | 15076 merged | L |
| TASK-15072-T | `test-qa` on the stack | G1 and G4 re-captured (W3 cells); the census of the 45 test files naming `norm_?period_?weeks` and the 24 naming the thresholds, every hit classified; PIN-2's position check; the facts that read the four seeded overrides; entry 7's key renamed (W3-13, W3-14) | `tests/**` | ADR-045 | 15072 returned | L |
| **TASK-15092** *(Final + 5, R-D91; brief drafted, ruled R-D98)* | `backend-infrastructure` — `Backend + Infrastructure (extended into docker/postgres/init.sql: hr_backdate_worklist.resolution_blocked_by and its CHECK clause, both places; and src/SharedKernel/StatsTid.SharedKernel/Events/BackdateWorklistRowResolved.cs: the BlockedBy member, cross-domain authorized)` | **The worklist's "recalculation blocked" mechanism retires (OQ-W3-1 = (b)).** After 15071 nothing can produce a "Genberegning blokeret" row, so the empty mechanism goes: the block members from the three worklist records (the trigger, the row, the resolve answer); `RecalcBlockedByForTrigger` and both `RecalcBlockedBy` overloads; `BackdateWorklistRecalcBlockedException` with the resolve's refusal and the route's 409 arm; `ResolutionBlockedBy` with the `resolution_blocked_by` column and its CHECK clause in both places of `init.sql` (the S144 `ADD COLUMN` removed; the pairing CHECK three columns in both places); the resolve event's `BlockedBy` and its audit-mapper line (W3c-1; reseed, don't migrate). On the field stack's branch after 15072-T and before the REGEN | `HrBackdateWorklistRepository.cs`, `BackdateWorklistResponses.cs`, `BackdateWorklistEndpoints.cs`, `init.sql`, `BackdateWorklistRowResolved.cs`, `BackdateWorklistRowResolvedAuditMapper.cs`, `EventSerializer.cs:224` (comment only); the full list from TASK-15071's census (W3-18), named in the brief; **deletion only (W3-2's four limits, R-D93):** the test lines its removal stops compiling, granted in its dispatch ruling | ADR-040, PAT-026, PAT-012 (drafts; the brief confirms, R-D93) | 15072-T returned (on the stack) | M |
| TASK-15092-T *(Final + 5, R-D91; brief drafted, ruled R-D98)* | `test-qa` on the stack | The facts that exercised the block mechanism (a blocked row, the resolve's 409, the stamped `resolution_blocked_by`) retired or re-pinned on what remains, each with its reason; the census `git grep -n -i -E "recalc[_-]?blocked\|blocked_?by" -- tests`, every hit classified; the retired-member fact for the event; G1's two `BackdateWorklistRowResolved` lines re-captured; a stored trigger of an unknown kind still reads and resolves (W3c-9) | `tests/**` | ADR-040 (draft; the brief confirms, R-D93) | 15092 returned | M |
| **TASK-15075** | `ux` | The 16 `frontend/src` files naming `normPeriodWeeks`, the 8 naming the thresholds; `WorklistList.tsx`'s `PRIOR_MONTH_REOPENED` label; `types.ts`' dead interface (W3-19); the `QUAL-209` reason and the blocked notice (W3-18's second branch, R-D91) | those files, `api-types.ts`; **granted (W3-19):** `frontend/src/types.ts:26-35`; **granted (W3c-12):** `useHrBackdateWorklist.ts` (comments), `OpfoelgningPage.test.tsx:65-66` | ADR-011, PAT-012 | REGEN on the stack | M |
| **TASK-15098** *(Final + 7, R-D105, R-D106)* | `backend-infrastructure` — `Backend + Infrastructure (cross-domain authorized)` | **A configuration save changes no setting it does not carry (OQ-FS-1 = fix it in S150).** Since S118 and S122 the agreement editor's draft save reset the five compliance settings the editor does not send (the request type's defaults) and the four overtime-governance settings no request carries (the entity's defaults), so a clone of HK or PROSA lost its rest derogation and its employee compensation choice when saved. The design, as ruled: the server keeps each stored value a save does not carry, merged from the draft row read under its lock (the five compliance members and the description are optional in the request; null or absent keeps, an empty description stores empty), and a create keeps its defaults; a save whose key differs from the stored row's is refused 409 (SEC-034's rule). The save's and the create's `agreement_config_audit` rows record the stored row before and after, every setting included; the save's event names the stored key; the brief carries the census of every configuration write surface (the others are deliberate full replaces). No pay figure moves; the clone, the publish, its Monday rule and the response records are unchanged. Its own stack, from master after the field stack's merge; REGEN on its branch | `src/Backend/StatsTid.Backend.Api/Endpoints/AgreementConfigEndpoints.cs` (the create and the draft save: the request type, the builder, the validation, the audit serializers, the key check); `src/Infrastructure/StatsTid.Infrastructure/AgreementConfigRepository.cs` (one in-transaction read of a draft row under `FOR UPDATE`) | ADR-014, ADR-019, PAT-012 (drafts; the brief confirms) | the field stack merged | S–M |
| TASK-15098-T *(Final + 7, R-D105)* | `test-qa` | AC-3.9: a clone of each of the ten seeded live configurations, saved with one changed rate through the editor's request and published, equals its source in every other stored column (a census of every column, so a new column joins by itself); a draft keeps each of its nine settings through a save; the null, absent and empty-description rule; the key refusal; the save's and the create's audit rows record the stored row; the two consumers (a 9-hour rest is still a WARNING under HK; HK's compensation choice still answers 200); the census of the tests that drive the agreement-config routes, every hit classified; the Docker facts run on a local PostgreSQL 16 cluster | `tests/**` | ADR-014, ADR-015 (drafts; the brief confirms) | 15098 returned | M |
| **TASK-15099** *(Final + 7, R-D106, OQ-98-1)* | `ux` | **The key fields read-only on an existing draft (OQ-98-1 = (a)).** The agreement editor's "Overenskomstkode" and "OK-version" inputs are read-only once the draft exists and editable on a new configuration, pinned by a vitest test red under a mutation; `npm run gen:api` after the stack's REGEN (the request's five compliance members become nullable, nothing else); the save-request test's remark in T98-11's text | `frontend/src/pages/admin/AgreementConfigEditor.tsx` (the two key inputs); the `AgreementConfigEditor*.test.tsx` files in `frontend/src/pages/admin/__tests__/`; `api-types.ts` (generated) | ADR-011, PAT-012 | REGEN on the stack | S |
| **TASK-15074** | `backend-infrastructure` — `Orchestrator (src/Orchestrator/**, cross-domain authorized)` | **Cut 6.** The Orchestrator's `WeeklyCalculationPipeline` retires: its registration (Orchestrator `Program.cs:19`) and its control-loop use (`OrchestratorControlLoop.cs:12-19`); `OrchestratorScopeHelpers.cs`, `OutputValidator.cs`; the weekly-calculation task type refused by name; QUAL-262's pipeline site (`WeeklyCalculationPipeline.cs:95`) closes | `src/Orchestrator/**`; **comment only (W3-15):** seven remark grants outside it; **deleted (W3-16):** two test files, `WeeklyCalculationPipelineFetchFailureTests.cs` and `WeeklyPipelineOnCoreTests.cs` | ADR-006, ADR-043 | the field stack merged | S–M |
| TASK-15074-T | `test-qa` | `Orchestrator_WeeklyCalculationPath_ComposedStack` (`SmokeTests.cs:392`) becomes "the task type is refused" (Smoke stays 10); `WeeklyCalculationPipelineFetchFailureTests` and `WeeklyPipelineOnCoreTests` retired; the allow-list and read-gate facts | `tests/**` | — | 15074 returned | S |
| **TASK-15093** *(Final + 5, R-D92; brief drafted, ruled R-D98)* | `rule-engine` (the reserved id re-designated, W3-24) | **The engine's uncapped absence path retires (OQ-W3-2 = (b)).** Once 15074 retires the weekly pipeline, an absence evaluated without configuration and worked hours (credited at its stored hours, the arithmetic QUAL-284 replaced) has no caller: the absence route refuses such a request, the uncapped function is deleted with the two stored-hours sums (W3c-2), and the engine keeps one absence arithmetic. No payslip changes and no marker moves: payroll always sends both. Lapses if cut 6 is taken | `Rules/RuleRegistry.cs`, `Rules/AbsenceRule.cs`, `Contracts/EvaluateAbsenceRequest.cs`, `Program.cs:56-59`, comment only (W3c-3); **deletion only (W3-2's four limits, R-D93):** the test lines its removal stops compiling, granted in its dispatch ruling | ADR-002, ADR-043 (drafts; the brief confirms, R-D93) | 15074 merged | S–M |
| TASK-15093-T *(Final + 5, R-D92; brief drafted, ruled R-D98)* | `test-qa` | The 11 tests (22 cases) that call the uncapped function and the 6 call sites of the two stored-hours sums re-pinned onto the bounded calculation with planned hours, each expected value derived by hand; `EvaluateAbsence_RequestWithoutConfig_Still200` (`EngineConfigRequiredTests.cs:227`) reverses to the refusal | `tests/**` | ADR-043 (draft; the brief confirms, R-D93) | 15093 returned | S–M |

### W4 — PIN-1 re-pinned and widened

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15080** *(draft 2, R8, as 15080a; renumbered at draft 3, R17; dispatched in W2)* | `test-qa` | **P-4's figures, before CI-W2.** Per person of the six, by hand from the generator's manifest after W2a: the month norm, the custom's credit, worked hours, credited absence, the closing, the cap state and the stretches text, on the moved dates and without 24 December's work (BC-1). **The brief forbids reading the sprint log's recorded PIN-1 texts or any CI output**, naming the paths; the report says it read none. Returned in the report (O-13); nothing committed | none (report only) | ADR-043, FAIL-006 | W2a merged; returned before CI-W2 is pushed | M |
| **TASK-15082** *(draft 2, R8, as 15080b; renumbered at draft 3, R17)* | `test-qa` | **P-4's text and DV-7, in W4.** `PayLineCanonicaliser` v2 (the record line gains the new columns) and its tests; the six expected canonical texts under `tests/StatsTid.Tests.Regression/PayPin/HandDerived/`, assembled from 15080's figures; `PinOracleTests.GoldenEqualsHandDerivation` (fails with "awaiting capture (O-14)" while a golden is absent, never skips); the two golden files removed **on this task's branch**, which CI-W4 runs on; O-14 commits the capture onto the branch before it merges | `tests/StatsTid.Tests.Regression/PayPin/**` | ADR-043, ADR-045, FAIL-006 | CI-W3 green; 15081 merged | M |
| **TASK-15081** | `test-qa` | **The widened fixture (REF:240):** two chained HK months (forfeiture, then a sick day); a leaver above a cap; a leaver with no cap; an institution with no cap; the QUAL-284 month; expected values written by hand | a new fixture class under `tests/StatsTid.Tests.Regression/PayPin/` | ADR-043, ADR-034 | CI-W3 green | M |

*Draft 3 (R17): draft 2's 15080a and 15080b are renumbered **TASK-15080** and **TASK-15082** (unused before), because the
close guard reads task ids as `TASK-(\d+)` (`.claude/hooks/sprint-close-guard.ps1:737`) and would see the two as one; the
new numbers apply to the ledger, Block G, the wave table, the brief names (`.claude/plans/s150/TASK-15080.md`,
`TASK-15082.md`) and the review-artifact names (`.claude/reviews/S150-TASK-15080-…`, `S150-TASK-15082-…`) (BC-16).*

**Reserved fallout ids (DROPPED if unused):** ~~TASK-15090~~ (used: the W1 `ux` fallout, R-5a-114), ~~15091~~ (used: W2e's engine half, `rule-engine`, R-D73), ~~15092~~
(used: the worklist's block mechanism, `backend-infrastructure`, OQ-W3-1 = (b), R-D91), ~~15093~~ (used: re-designated `rule-engine`, the engine's uncapped absence path, OQ-W3-2 = (b), R-D92), ~~15094~~ (used: CI-M2's mutation set, `test-qa`, R-D85; DONE, R-D93), ~~15095~~ (used: HR's exception screen, `ux`, OQ-W2e-2), each named at dispatch with its files.

---

## Per-task brief obligations, verified at Step 5a (adjudication c3's convergence check)

*Plain language:* three review cycles each went one layer deeper into the same question — who reads what, on which
connection, under which lock — and draft 4 closes its last readers. What remains depends on test bodies that do not
exist yet, so plan text cannot settle it. The adjudicator therefore names five obligations that **the Orchestrator
carries into the briefs** and that **Step 5a verifies** on each task's output.

| # | Task(s) | Obligation | Source |
|---|---|---|---|
| 1 | 15003-T, 15004-T, 15006 | Each report lists, **per fact, its colour under every CI-M0 mutation**, and names each mutation's unique red; the Orchestrator checks the lists for overlap before pushing CI-M0 (P-7 item 6), and the lists are frozen after 15006 merges | R9, R20 |
| 2 | 15004-T | The report states **the pending source of each reversal fixture** (a Skema save into a YEAR_END-settled year for the bare and reverse-and-supersede facts) and each fixture's colour under M-11, M-36 and M-40 | R20.2 |
| 3 | 15003 | The remark at `ConfigResolutionService.cs:80-82` ("no `(conn, tx)` overload") is made true; the Backend `Program.cs` registrations are counted honestly in the report; the transactional entry does not null-guard `tx`, or the narrow interface hides it, so a non-Docker fact can drive it | R26 |
| 4 | 15004 | **The two STOPs:** the seam's interval-shape STOP for the user edit and the agreement-code writer (R14), and the creation-lock STOP if creation holds any lock before its transaction head (R23) | R14, R23 |
| 5 | 15003 | The report states **the horizon-or-overload choice** for the transactional entry's version start dates (horizon = day, or `(conn, tx)` overloads of the three date reads, `DailyNormCalculator.cs:556-583`) | R24 |
| 6 | 15003, 15004 | Block C's "written or waited for" forbids two things only: a figure kept from before the wait (the request's stretch cache), and reading the transaction's own uncommitted write on another connection. The employee's dated profile may be read through `EmploymentProfileResolver` after the lock, because a new statement sees the committed state. It is then handed to the transactional entry, which itself makes no pool read | Fable c4 NOTE 1 |
| 7 | 15004-T | A second parked case on the same fixture: a work-only save parked behind a 35 h publish is refused by the day bound (7.0 − 0.2 < 7.0). M-47's wording names which read it puts back, and the colour table shows the bound case | Fable c4 NOTE 2 |
| 8 | 15003 | The in-lock reads moved to the transactional entry include the child's-sick-day check's planned-hours read (`SkemaEndpoints.cs:2331`, called in-lock at `:2871`), beside the other four | Fable c4 NOTE 3 |
| 9 | 15003 | A date counts as "touched" only when the transaction emits an event for it. A no-op clear touches nothing, so `TriggeringProfileEventId` always has a source | Fable c4 NOTE 4 |
| 10 | 15004-T | The report states the parked-save fact's colour under M-13. M-13's diff removes the re-derivation call only, never the publish's employee-lock take | Fable c4 NOTE 5 |
| 11 | 15004-T | The static census pins **14 exclusive and 3 shared** `PayInputsLock` sites after W0 | Fable c4 NOTE 6 |

**Stop rule.** A cycle-4 finding in classes 1 to 5 goes into the brief and is **not** a reason for a cycle 5.

---

## Per-task contract notes — never-extras, "Not built", likely shortcuts

*The SMALLEST COMPLETE CHANGE block (Block B) applies in every implementer brief. "Never-extras" is the machinery an
invariant, ADR, KB entry, ruling or checklist demands: the trial's M5 watch list. "Likely shortcut" is a limit r3.1
already accepts: the M6 list. A provisional agreement default (ADR-043's provisional items) is recorded in the ADR, not
as a shortcut.*

| Task | Never-extras (M5 watch) | Not built | Likely `shortcut(pending)` (M6) | Measured / owed |
|---|---|---|---|---|
| 15000 | every type `AbsenceClassification` lists placed in the order; the 0-hour rule only with `ClippedAbsences` naming the row; the remark true-now; the marker | the planned-hours function (W2a); customs (W2b); a per-day freeze of the full-day-only flag (declined, N-1 (c)) | none | the table's row count |
| 15001 | the stored-event read (`PROFILE_CHANGE`); no positional member | a history of pending changes (the SETTLED_YEAR row is the report) | none | — |
| 15002 | the composed hop; both remarks true-now; the replay refusal pinned | — | none | — |
| 15003 | the `(conn, tx)` configuration path and the in-hand employee record (R14), the request cache neither read nor filled; no pool read in the transactional entry (R24); the Skema save's in-lock reads on its own transaction (R19); the coverage method shared with the worklist writer (R22); the one-statement multi-employee lock (R26); the audit mapper's new members (R21); one `EntitlementBalanceRevalued` and no `EntitlementBalanceAdjusted` per settled-year group (R15); the gate per row (created or raised), never per day; the in-lock re-check; in a settled year the rows rewritten on every route, `used` never touched, pending **set** by the one method under the employee lock; the created-row rule; every touched date, clears included; `EntitlementBalanceRevalued` for rows not re-posted, with the withheld use and pending after in a settled year; both figures on the SETTLED_YEAR element; the OQ-2 (i) remark true-now | a save bound for unpaid leave before W2d (it comes with S1-5's bound in 15050, Fable cycle-1 W1) | the profile route's gap-fill deferral (`EmployeeProfileEndpoints.cs:2136-2156`, S138's ruled deferral) stays as recorded | the re-derived rows per save in the demo (descriptive) |
| 15004 | the per-writer table (R14), the Skema and creation rows included; the affected set = every covered employee through 15003's coverage method, rows read after the locks (R17, R22); user creation's pay-inputs lock or its STOP (R23); Block C's order on every writer; the census disposition for every exclusive and shared site; the reversal's re-derivation in every mode, before `ResettleSupersedingAsync`, and its shared take without an end-date correction; no `employee-` lock after a row lock | a bulk re-derivation job | the publish's fan-out holds one lock per affected employee for its transaction (performance register, O-4) | the demo publish's affected-employee count and transaction time (Docker, descriptive) |
| 15005 | the two-type constant; live cells and intervals as inputs; the table read | the served-row display (W2d) | none | vitest count |
| 15010 | every member nullable and omitted when null; an old manifest reads "not set"; DEP-003 | a per-period regime history (stage 2) | none | — |
| 15011, 15012 | the lock first, READ COMMITTED; worklist rows for exported months and settled years; the census rows; R2's reach for all five kinds; the `ON_REQUEST` refusal on create and update; the self-write 403 and the organisation-drift guard kept; date-free 403s | `ON_REQUEST` itself (cut 3); `FROM_TIME` validation (W2d) | `QUAL-BF-009` narrowed, not closed: never before the open row | — |
| 15013 | the readers read-only; the recheck; boundaries only at changes of resolved membership; the timeline independent of employment, to the month's end plus one day | any arithmetic on the new inputs | none | — |
| 15020, 15022 | no draw; the pass after picking; the named failure; the log; the config stage outside the fingerprint | the work builder skipping closure days (a closure day is not paid; RQ-h) | none | — |
| 15021 | the closed list of ten; Store Bededag before 2024; the supplement windows | per-organisation calendars | none | — |
| 15030 | the custom first; off-scheme days out of flex but in pay and quota | decided hours, +50 %, the +25 % supplement, § 14, AC claims (stages 2–3) | ordered hours earn nothing extra until stage 2 (ADR-043 D3; REF:20); work on a paid custom earns no more than an ordinary day (expert item 15; REF:189) | — |
| 15031 | the identity; settle, cap test, exit in that order; the last stretch's cap test | per-group caps; suspension in peak periods (REF:263) | none (the daily-cap reading and the whole-balance rule are provisional defaults, ADR notes) | — |
| 15040 | both CHECK places; optional mirror members | — | none | — |
| 15041 | the 26-file table; the migrator by name; deletion-only test lines; compiled values and seeds | carrying an old legacy value into `flex_plus_cap_hours` (reseed) | none | — |
| 15043, 15044 | `OFF_SCHEME` by the usual link; leaver closing 0; stretches from the frozen timeline alone, in maximal runs; S compared; raw records and months with no EMPLOYED day skipped; corrections included; the inner kind only in the diagnostic | a leaver rehired in the leaving month (unreachable under single-spell storage, `FlexLedgerOpening.cs:82-83`) | none | — |
| 15050, 15051 | the bound's planned figure for every credit and reduction class; the served fields; both RQ-g directions | — | none | — |
| 15052, 15053 | the guard on cells and intervals; one flagged total; Danish copy | — | none | e2e specs touched (CI) |
| 15060 | four-eyes; 403 on one's own balance; lock; worklist; event; audit; catalog row | a bulk exception | none | — |
| 15070, 15071, 15072 | months-in-order refusals stay; the retired-member tests; the reach on the interval's own end; compiled values, seeds, validators | multi-spell storage | none | — |
| 15092 *(R-D93)* | the contract it changes: the three worklist records lose their block members (`RecalcBlockedBy`, `ResolutionBlockedBy`), the resolve route its blocked refusal (409), and the resolve event its `BlockedBy` (W3c-1; G1's two lines re-captured by 15092-T); REGEN on the stack; the column and its CHECK clause gone in both places of `init.sql` (reseed) | a new blocking reason (rebuilt from git history if ever needed, OQ-W3-1) | none | — |
| 15098 *(R-D105, R-D106)* | the merge from the draft row read under its lock in the save's own transaction, never the pre-flight read; the audit rows' true before and after with every setting; the save's event key from the stored row; the key refusal before any write; SEC-033's checks on every sent value; the create's defaults; the request type's remark stating the rule | the four overtime-governance settings made writable or shown (QUAL-221, QUAL-262; ADR-043 D8 retires the employee's choice); a range on `WeeklyMaxHoursReferencePeriod`; the editor showing the compliance settings; a `PATCH` route | none | — |
| 15076 | the grep gate before the build | — | none | — |
| 15074 | the task type refused by name | — | none | — |
| 15093 *(R-D93)* | the contract it changes: the engine's absence route refuses a request without configuration and worked hours; the uncapped function deleted, one absence arithmetic; no marker move | — | none | — |
| 15080, 15082, 15081 | derivations by hand, never from a run; no sprint-log text or CI output read (15080); logged before CI-W2; values written by hand; the oracle fact fails, never skips, while a golden is absent | — | none | — |

---

## The retirement censuses (r3.1 asks the plan for one per grep term, REF:236)

*Plain language:* "the old fields are gone" is checked by one repository-wide search. Each table below says, file by
file, which task removes each hit, so the search can pass honestly. Counts at `5b557e1e`
(`git grep -c`; `src` unless named).*

**Final + 5 (W3-24):** counts re-taken at `11b47f84` are in the W3 briefs and the two planner reports
(`.claude/plans/s150/reports/W3a-briefs-planner-report.md`, `W3b-briefs-planner-report.md`); where they differ from this
section, the briefs govern.

**`NormPeriodWeeks`** — r3.1's 23-file table (REF:214-221; 88 case-sensitive occurrences, re-counted). The search pattern
`norm_?period_?weeks` finds **104** in the same 23 files (the SQL spellings) (BC-7). Assignment: the five role-override
files → **15041** (W2c); `CalculationResult.cs`, `CalculationResultMerger.cs`, PCS `:4598`, `:4693`, `:4894` → **15070**;
`NormCheckRule.cs`, `WeeklyTimelineCore.cs` → **15073** (15030 replaces the core first); the config, model, entity,
repository, resolver, contract, endpoint and validator rows → **15072**. `init.sql` (17) → 15072, `:2691` → 15041.
`frontend/src` (16 files, 37) → **15075**. `tests` (41 files, 154) → the removing task's `-T` pass.

**`max_flex_balance`** — r3.1's 26-file table (REF:227-234; 113, re-counted). Every row → **15041**, except
`FlexBalanceRule.cs` (6) → **15031** and `WeeklyTimelineCore.cs` (1) → **15030**; the migrator → 15041, keeping only the
recognised key's name (allow-listed). `docker/` (2 files: `init.sql`, the generated seed) → 15041 and **15045**; `tools/`
(`SqlEmitter.cs`, 1) → 15045; `frontend/src` (23 files, 61) → **15042**; `tests` (78 files, 254) → **15041-T**, the two
DemoSeed files → 15045.

**`overtime_?threshold`** (9 files, 41)

| File | Occ. | Task |
|---|---|---|
| `SharedKernel/Models/AgreementRuleConfig.cs` (`:42-43`), `AgreementConfigEntity.cs` | 2 + 4 | 15072 |
| `SharedKernel/Config/PositionOverrideConfigs.cs` (`:92-93`) | 2 | 15072 |
| `SharedKernel/Calendar/DayNorm.cs` (`:14`, a remark) | 1 | 15073 |
| `RuleEngine/Rules/WeeklyTimelineCore.cs` (`:194-195`) | 2 | 15030 (replaced), 15073 (deleted) |
| `Infrastructure/AgreementConfigRepository.cs`, `ConfigResolutionService.cs` (`:260-261`) | 8 + 2 | 15072 |
| `Backend/Contracts/AgreementConfigResponses.cs`, `Endpoints/AgreementConfigEndpoints.cs` (incl. `:970-973`) | 4 + 16 | 15072 |
| `docker/postgres/init.sql` | 12 | 15072 |
| `frontend/src` (8 files, `api-types.ts` generated) | 26 | 15075 |
| `tests` (21 files) | 51 | 15072-T |

**`WeeklyContext`** (6 files, 22) — **the type goes last (R1):** `WeeklyTimelineCore.cs` (4) → 15073;
`PeriodCalculationService.cs` (7: code at `:3754`, `:3890`, `:3948`, `:4448-4450`, the rest remarks) and
`RetroactiveCorrectionService.cs` (1, Q7 (b) `:674`) → 15070; `HrBackdateWorklistRepository.cs` (8: `:333-334`,
`:388-389`, `:431-432`, `:571-572`, `:593`) and `EmploymentDateEndpoints.cs` (1, `:1001`) → 15071; then
`Calendar/WeeklyContext.cs` (1, the type) and `WeeklyContextTests.cs` (21) → **15076**, gated on
`git grep -n "WeeklyContext\b" -- src tests` printing nothing. `BackdateWorklistResidualDerivationTests.cs` (7) → 15071-T.

**`PriorMonthNotApproved`** (5 files, 21): Payroll `Program.cs` (9), `PayrollExportService.cs` (3), PCS (6),
`PriorMonthNotApprovedException.cs` (2, deleted), `RetroactiveCorrectionService.cs` (1) → 15070. Tests (3 files, 13) →
15070-T.

**`agreement-change-mid-week`** (3 files, 5): Payroll `Program.cs` (2), `PayrollPlanRefusalProblem.cs` (2),
`PeriodNotCalculableException.cs` (1) → 15070. Tests (6 files, 22) → 15070-T.

**`PRIOR_MONTH_REOPENED` / `PriorMonthReopened`** (3 files, 18): `HrBackdateWorklistRepository.cs` (11) and
`ApprovalEndpoints.cs` (2, `:2155-2168`) → 15071; `Events/BackdateWorklistRowCreated.cs` (5, remarks; BC-9) → 15071.
`frontend/src` (2 files, 4) → 15075. Tests (4 files, 14) → 15071-T.

**`SettlingMondayAfter`** (`HrBackdateWorklistRepository.cs`, 4) → 15071; test (1 file) → 15071-T.
**`NORM_CHECK_MULTIWEEK`** (`NormCheckRule.cs`, `RuleRegistry.cs`, `WeeklyTimelineCore.cs`, 1 each) and
**`EffectiveNormPeriodWeeks`** (`NormCheckRule.cs`, `WeeklyTimelineCore.cs`, 1 each) → 15073; tests (4 files) → 15073-T.

**The allow-list (each entry by name, with its reason; RETIRE-CHECK prints nothing else):**
1. `tests/StatsTid.Tests.Unit/Events/RoleConfigOverrideRetiredMemberTests.cs` — stored role-override payloads holding the
   retired members still deserialise (DEP-003; TASK-14816's precedent).
2. The new `CalculationResultRetiredMemberTests.cs` (15070-T) — the same for `CalculationResult.NormPeriodWeeks`.
3. The legacy-schema migration tests: `tests/StatsTid.Tests.Regression/Config/ProfileMigrationTests.cs`,
   `LegacyProfileSchema.cs`, `EndExclusiveMigrationTests.cs` — the legacy key and schema are their subject; 15041-T
   confirms which of them still name a retired term after its re-pin.
4. `src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileMigrator.cs` — names the retired legacy key in order
   to drop it (the Orchestrator's ruling of 2026-12-01; no QUAL row).
5. `docker/postgres/init.sql` — only a remark recording a retirement; reseed needs no drop statement (TASK-14816 left
   none), so any other hit is a STOP.
6. *(Added at the retirement stack's merge, S150 R-D52 Q7.)* The two frozen W0 fixtures
   `PreWaveOne-PlanInputs-payroll.json` and `PreWaveOne-SegmentManifestCreated-event.json`: stored payloads from
   before wave 1, which must still deserialise as written; they are never edited (R-5a-63).
7. **STRUCK at the field stack's merge (S150 W3, 2026-12-19).** *(Added at the retirement stack's merge, from TASK-15041-T's census.)* `Sprint6SecurityTests` and
   `Sprint7ApprovalTests`: they use the string as an arbitrary free-text configuration key in event round trips, not
   the retired member. **Struck at the field stack's merge (W3-14):** 15072-T renames the key in both files to a neutral
   made-up one (`sampleLocalKey`, `SampleLocalKey`), so from that GATE on these two files are off the list.
*(Draft 1's sixth entry, cut 5's names, is gone: cut 5 is struck, NR-2 ruled as its lean by R12.)*

---

## Declared deviations from r3.1 (for Step 0b to confirm)

- **DV-1 — the send check learns customary days in W2a, not W2d.** S1-9's "a whole paid `GIVEN_TO_ALL` custom counts
  as covered at the send check" (REF:189) is built by 15023 in W2a with the calendar move, because W2a's work builder
  stops writing work on such days and the send check (`ApprovalEndpoints.cs:2503-2515`) would otherwise refuse every
  demo December from W2a to W2d (BC-2). No requirement changes; one criterion moves earlier (AC-2.21).
- **DV-2 — the shared case table's place** (r3.1 left it to the plan, REF:144; its report's "could not settle"):
  `tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json`, by the rest-parity precedent
  (`restParity.test.ts:91`).
- **DV-3 — the record's new flex columns are mirrored onto `PayrollExportGenerated` and `RetroactiveCorrectionRequested`.**
  S146 mirrored the ledger triple onto both events (`PayrollExportGenerated.cs:43-59`; `RetroactiveCorrectionRequested`
  carries before and after), so the event stream holds what the record holds (the auditability invariant). r3.1 adds the columns (REF:186) but no event member, and its golden table no G1 move for
  them (REF:115; its report's N-E reading, which is true of today's code). G1 moves for them in 15040-T.
- **DV-4 — the settlement reversal reaches the planned hours through a narrow interface** declared in Infrastructure and
  implemented in the Backend: Infrastructure cannot reference the Backend (`StatsTid.Infrastructure.csproj:4-5`) and the
  reversal's one caller is a Backend route (`SettlementReversalEndpoints.cs:98`). This resolves REF:343's technical
  risk without moving Backend reads into Infrastructure.
- **DV-5 — `danish_public_holidays` is dropped** with its seed rows (`init.sql:165-170`, rows from `:364`) when the send
  check moves to `DanishCalendar`: the send check is **the only reader in `src`** (`ApprovalEndpoints.cs:2507`), and a
  table nothing reads is the defect class RQ-j removed. r3.1 does not decide its fate. *(As amended by R6.)* The table's
  other readers are tests and remarks: eight Regression helpers query it, re-pointed at `DanishCalendar` by 15023-T
  under the census `git grep -n danish_public_holidays -- tests tools`; the two `tools/` remarks are 15022's; the
  DemoSeed tests (`DanishHolidaysTests`, the remark at `AllocatedMonthTests.cs:13`) are 15022-T's (BC-13, BC-15).
- **DV-6 — an extra evidence run, CI-W2a**, so PIN-1's change from the demo's moves alone is recorded before the model
  moves it (one cause per checkpoint), and the demo load with DV-1 is seen green in CI. Cost: one run, about 2 h 20 min.
- **DV-7 — PIN-1's canonical text v2.** The record line gains the new flex columns (`PayLineCanonicaliser`; today
  `record|…|opening=…|closing=…|provenance=…`, BC-12), so the re-pin also pins the cap state and the stretches. Without
  it PIN-1 could not see a wrong `flex_cap_state` on a demo month. The record line ends with `result_norm=<n>`, the month
  norm from the calculation answer, and the header's first line becomes `pay-pin-golden v2` (W4-1).
- **DV-8 — the engine half of caps, forfeiture and exits lands in W2b** (15031). r3.1's W2c row names payroll,
  data-model, backend and DemoSeed roles (REF:102), while the arithmetic is the engine's (ADR-002) and r3.1's own table
  puts `FlexBalanceRule.cs` in "W2b, W2c" (REF:234). W2c records what W2b computes.
- **DV-9 — the served per-row allocation and its display land in W2d** (15050, 15052), with their criterion (REF:314);
  W0's screen work is the bounded live total (REF:282).
- **DV-10 — W0 gains an end-to-end test task (15006)** for the two criteria that cross the Backend and payroll
  (REF:273, :275).
- **DV-11 *(draft 2, R7)* — cut 3 is taken now, out of cut order**, ahead of cuts 1 and 2, for specification reasons,
  not size: `ON_REQUEST`'s crediting is engine arithmetic outside 15063's scope and five domain points are open (the
  15063 row). The refusal lands in W1 (15011) so no month can freeze one; the interim (book `LEAVE_WITH_PAY`) is the
  pre-approved one; the owner is told, not asked (R13 (7)).

---

## Acceptance criteria → verifying test → task

*Kind: F fails on today's code · N names something the sprint creates, proved RED by its mutation · R a regression pin.
"CI" = Docker-gated, "CI-pending" until a checkpoint shows it green. Test names are contract unless a brief renames.*

**W0 — QUAL-284 (REF:272-283)**

| AC | Verified by | Kind | Owner |
|---|---|---|---|
| **AC-0.1** the register example (HK, June 2026, 22 × 7.4 h, 35 h from 1 June) closes +0.00 h for vacation, sick and unpaid leave; `ABSENCE_CALC` 7.0 h a day | `Qual284RegisterExampleTests` (Theory ×3): the payroll half with SQL-seeded inputs; end to end through the real publish | F (CI) | 15002-T, 15006 |
| **AC-0.2** one table, both lanes: 3.7 + 3.7 on a 3.7 h day; sick 3.7 + vacation 3.7 on a 7.0 h day → vacation 3.3 / 0.4714; unpaid leave after credits; a care day after a raise to 40 h → 8.0 / 1.0 | `DayAllocationCaseTableTests`, `QuotaUseCaseTableTests` | N (M-1, M-2, M-6, M-7) | 15000-T, 15003-T |
| **AC-0.3** zero use, named (R7): sick 3.7 + vacation 3.7, planned 3.7 → vacation 0 h, use 0, no line, in `ClippedAbsences` | `Qual284ZeroUseTests.Sick37Vacation37_Planned37_VacationZeroUseNoLineNamed` | F (CI) | 15006 |
| **AC-0.4** the half day (3.7 h kept; use 0.5000 → 0.5286, or 0.4714 with 3.7 h worked) and the cleared work (0.5286, `SKEMA_SAVE`) | `QuotaUseRederivationTests.HalfDay_*`, `…ClearedWork_UseBackTo05286_SkemaSaveTrigger` | F (CI) | 15003-T |
| **AC-0.5** the ungated rise: 0.02 days left, the clear succeeds, remaining negative | `…ClearingMistakenWork_RaiseUngated_RemainingNegative` | F (CI; M-8) | 15003-T |
| **AC-0.6** the settled year end to end (O-1, N-3); the census fact re-pinned | `SettledYearRederivationTests.BackdatedPublish_SkippedReported_ReversalRederives`; `PayInputsLockCensusTests.BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse` | F (CI; M-11, M-12) | 15004-T |
| **AC-0.7** a Skema save into a settled year (N-2, C3-R2, owner Q3 = A, R2): within N succeeds, **the row stores its own days**, `used` untouched, pending **set** to Σ rows − `used`, reported with `SKEMA_SAVE`, stored and would-be; a second save beyond refused with the ordinary quota error; a clear re-sets pending (its value asserted) and a later booking fits; frozen `used` unchanged throughout; after the reversal `used` = would-be and pending 0; **at each step one `EntitlementBalanceRevalued` with `UsedDelta` 0 and withheld = pending-after − pending-before, and no `EntitlementBalanceAdjusted` for that year** (R15), asserted in its own fact (R20) | `SettledYearSkemaSaveTests` (four facts; the second-save and clear facts assert only the refusal and the pending value); `SettledYearSequence_EachStepEmitsRevaluedWithheld_NoAdjusted` and `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted`; `BareReversal_UsedEqualsWouldBe_PendingZero` | N (CI; M-9, M-10, M-11, M-45) | 15003-T; the last fact 15004-T |
| **AC-0.12** *(draft 2, R2)* the settled-year figure cannot drift: (1) two local-profile writes A then B — after A the rows at 0.5286 and pending +0.0286, after B the rows back at 0.5000 and pending 0; (2) two different publishes — pending equals the second difference only; (3) the first save into a settled year with no balance row — `used` 0, pending 1.0, the next booking within N fits; (4) after every write in the settled-year sequence, `used` + pending = Σ current rows | `SettledYearLocalProfileAThenB_RowsAndPendingAtEachStep`; `SettledYearTwoDifferentPublishes_PendingEqualsSecondDifferenceOnly`; `FirstSaveIntoSettledYearWithoutBalanceRow_UsedZero_PendingOne_NextBookingFits`; `SettledYear_AfterEveryWrite_UsedPlusPendingEqualsRowsSum` | N (CI; M-36, M-37) | 15004-T (1, 2), 15003-T (3, 4) |
| **AC-0.13** *(draft 2, R3; draft 3, R16)* the reversal re-derives in every mode before re-settling: reverse-and-supersede — the successor's used = would-be, and, separately, pending 0; after a TERMINATION supersede the balance's `used` = Σ rows; the lock shared without an end-date correction | `ReverseAndSupersede_SuccessorUsedEqualsWouldBe` (a spec literal, its pending from a Skema save into a YEAR_END-settled year; R20); `ReverseAndSupersede_PendingZero`; `TerminationSupersede_BalanceUsedEqualsRowsSum` (a literal, not M-40's unique red; its successor-sum assertion R); the census fact | N (CI; M-40, M-11) | 15004-T |
| **AC-0.8** each re-deriving writer re-derives under the lock order; the static census lists every site with a disposition (BC-11) | `QuotaUseWriterCensusTests.*`; `PayInputsLockCensusTests.EveryPayInputsLockCallSite_HasADisposition` | F (CI; M-13) / R | 15004-T |
| **AC-0.9** entries 3.33 and intervals 3.3333 allocate alike in both lanes; the quota and full-day-only sets equal their Backend sources (BC-4) | `DayAllocationRoundingTests`; `QuotaTypeSetTests`; `FullDayOnlySetTests` | N (M-4) / R | 15000-T, 15003-T |
| **AC-0.10** the screen: an over-bound day (screen = payroll); vitest over-bound and unsaved-edit cases; both read the table | `ScreenParityTests.OverBoundDay_ScreenEqualsPayroll`; `dayAllocationParity.test.ts` | N (M-14, M-15) | 15000-T, 15005 |
| **AC-0.11** marker `weekly-timeline-v4`, v3 refused by name; **PIN-1 2/2 byte-identical at CI-W0**; goldens only per P-5's W0 column | `EvaluationModelMarkerTests`; the replay fact; PIN-1; GOLDEN-CHECK | N / R (CI) | 15000-T, 15002-T, the Orchestrator |

**W1 — inputs (REF:285-289)**

| AC | Verified by | Kind | Owner |
|---|---|---|---|
| **AC-1.1** each new member round-trips, the timeline included; G1 and G4 move only per P-5's W1 cells | `PlanInputsStageOneMembersTests`; G1, G4 | N | 15010-T |
| **AC-1.2** a custom edit and a membership edit trip the recheck; every membership write kind lists exported months from one day before the earliest changed day; both writers in the lock census | `CustomEdit_TripsTheRecheck`, `MembershipEdit_TripsTheRecheck`; `HrFactsReachTests` (five kinds); the census rows | F (CI; M-16, M-19); M-20 local (R17) | 15013-T, 15012-T, 15011-T |
| **AC-1.3** future-dated HR facts; voiding a not-yet-started HR-facts row and custom; a save before a scheduled row refused, naming it | `HrFactsForwardDatingTests`; `CustomaryDayVoidTests` | F (CI) | 15012-T, 15011-T |
| **AC-1.4** **PIN-1 2/2 byte-identical at CI-W1** | PIN-1 | R (CI) | the Orchestrator |
| **AC-1.5** *(draft 2, R7)* the customs writer refuses `ON_REQUEST` on create and update; the editor no longer offers it | `OnRequestCustom_RefusedOnCreateAndUpdate`; the editor's vitest | F (CI) | 15011-T, 15014 |
| **AC-1.6** *(draft 2, R4, R5)* the frozen membership timeline runs from the ledger start to M's last day plus one day, independent of employment, in maximal runs of resolved membership (null = on); a regime-only row and a null → explicit-on row add no boundary | `FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne`; the 20 February hire case; the mid-month leaver case | N (M-20) | 15013-T |

**W2 — the model (REF:291-317)**

| AC | Verified by | Kind | Owner |
|---|---|---|---|
| **AC-2.1** June 2026 = 162.80 h; June 2025 = 148.00 h closing +6.00 h; `ScreenParityTests` over a month with a holiday and a mid-month fraction change | `MonthNormTests`; `MonthlyCoreTests.June2025WorkedExample_ClosesPlus6`; `ScreenParityTests` | N (M-21, M-22) | 15021-T, 15030-T, 15050-T |
| **AC-2.2** March and April 2026 chained (OK24 capped, OK26 not): March `FORFEITED`, April "no flex cap configured", April's norm 140.60 h by hand | `OkTransitionFlexChainTests` | F (CI) | 15043-T |
| **AC-2.3** no `OVERTIME_*` or `MERARBEJDE` line; `SUPPLEMENT_CALC` empty; three timeline rows | `MonthlyCoreTests` | F | 15030-T |
| **AC-2.4** the identity on every fixture; the CHECK refuses a non-zero `LEAVER` or last-day `LEFT_SCHEME` closing and a non-zero `OFF_SCHEME` balance | `FlexStretchIdentityTests`; `PayrollExportRecordCheckTests` | N (M-23) / F (CI; M-25) | 15031-T, 15040-T |
| **AC-2.5** forfeiture; "no flex cap configured"; the minus-cap breach recorded, not deducted; daily-cap excess; 1:1 cash only when configured | `FlexCapOutcomeTests` | F (CI) | 15043-T |
| **AC-2.6** intra-month on → off → on: one exit dated the 9th forfeits 10 h, closing +5 h | `SchemeExitTests.IntraMonthOffOn_ClosesPlus5` (engine and Docker) | F (CI; M-24) | 15031-T, 15043-T |
| **AC-2.7** two exits in one month: dated the 9th and the 24th, both listed, both sums, the last exit's kind and date on the record | `SchemeExitTests.TwoExits_*` | F (CI) | 15043-T |
| **AC-2.8** on → off → on across months with a correction; a negative at the exit recorded, not deducted; someone off from their first month `LEDGER_START` 0 → 0 | `SchemeExitTests.*` | F (CI; M-29) | 15043-T |
| **AC-2.9** O-2: forward-dated → M−1's normal calculation writes the exit; backdated into an exported M−1 → `HR_FACTS_CHANGE` lists it, its correction writes the exit | `SchemeExitPlacementTests` | F (CI) | 15043-T |
| **AC-2.10** the undo: June refuses `payroll-prior-month-stale` naming May; May's correction restores; June chains it | `StaleMonthWalkTests.Undo_JuneNamesMay` | F (CI) | 15044-T |
| **AC-2.11** the walk: simple; deep; late undo; interior, old; no false refusal; predicates (i), (ii) as unit facts; *(draft 2)* the 20 February hire and its correction (R4); `RegimeOnlyEdit_RefusesNothing`, `NullToExplicitOn_RefusesNothing` (R5); a month left with no employed day by a start-date correction, holding a membership change, is not named, and its successor is calculated per case 4c (the R5 trace) | `StaleMonthWalkTests.*`; the stretch builder's unit fact; the frozen timeline's unit facts | F (CI; M-26 … M-28, M-42); local M-38 (15013-T), M-41 | 15013-T, 15043-T, 15044-T |
| **AC-2.12** a leaver closes at 0 with the exit recorded; a next-month rehire opens at 0 | `LeaverFlexTests` | F (CI) | 15043-T |
| **AC-2.13** a whole-day custom over a stored vacation re-derives use to 0 and removes the pay line, named; an office-hours change re-derives (unless cut 4) | `CustomaryDayRederivationTests` | F (CI) | 15051-T |
| **AC-2.14** replay after live edits to customs, membership and office hours reproduces the month | `ReplayAfterLiveEditsTests` | N (CI; M-39, replay re-reads live customs; R11) | 15051-T |
| **AC-2.15** customs whole and part, the custom first, worked hours on a custom; a frozen `ON_REQUEST` entry credits nothing (R7); RQ-f, RQ-g, RQ-h | `MonthlyCoreTests` (customs); `FrozenOnRequestCustom_CreditsNothing`; `PaidAbsenceOnFullyCreditedDay_Refused`; `CustomaryDayFromTimeValidationTests`; `SendCheckClosureDayTests` | F (CI; M-34, M-43) | 15030-T, 15050-T, 15051-T |
| **AC-2.16** an empty closure day shows −norm in the grid and "Denne måned"; parity pins it | vitest closure row; `ScreenParityTests` closure | N (M-33) | 15052, 15050-T |
| **AC-2.17** the custom from live work (C3-R3): 3 h typed → credit 4.4, difference 0; 3.7 h custom, 5 h typed → 2.4, 0; cleared work → the credit rises; a saved clipped row's credited hours hide once intervals change; the flagged-other-type row | vitest and the table's W2d rows | N (M-31) | 15052, 15050-T |
| **AC-2.18** membership on screen (C3-R4): a wholly off month "Ikke på flexordning", 0, days marked not flex; intra-month screen total = payroll's flex delta | vitest; `ScreenParityTests` intra-month | N (M-32) | 15052, 15050-T |
| **AC-2.19** W2a: the fingerprint byte-identical for 47 and 45; the move is a pass over the finished picks; the wrap fails by name; the moved-absence log equals trace N-B's six moves | `DrawFingerprintTests`; `MovePassTests`; `MovedAbsenceLogTests` | R / N (M-17, M-18) | 15020, 15022-T |
| **AC-2.20** marker `monthly-norm-v1`, a v4 manifest refused by name; W2e: revoking an exception trips the recheck, one's own balance → 403 | `EvaluationModelMarkerTests`; `FlexCapExceptionTests`; `FlexCapExceptionRecheckTests` and `FlexCapExceptionPayTests` (R-5a-170 item 8: the recheck and end-to-end facts live there, not in `FlexCapExceptionTests`) | N / F (CI) | 15030-T, 15060-T, 15061-T |
| **AC-2.21** *(plan-added, DV-1)* the send check reads `DanishCalendar` and counts a whole paid `GIVEN_TO_ALL` custom as covered; 5 June 2026 is an expected workday without one | `SendCheckCalendarTests` | F (CI) | 15023-T |
| **AC-2.22** *(plan-added, DV-3)* both export events carry the record's new members on every recorded month | `PayrollExportEventMirrorTests` | F (CI) | 15043-T |

**W3 — retirements (REF:319-323)**

| AC | Verified by | Kind | Owner |
|---|---|---|---|
| **AC-3.1** RETIRE-CHECK prints only the allow-list | the merge checklist's item 3, at W3's GATE and on K, output in the sprint log | — | the Orchestrator |
| **AC-3.2** `NORM_CHECK_37H` reports the month norm, actual hours and deviation; the two file tables hold | `NormCheckRuleTests.MonthNorm_*`; RETIRE-CHECK | N (M-35) | 15073-T |
| **AC-3.3** the migrator no longer copies the cap; a legacy `MaxFlexBalance` key dropped by name and counted; a group whose only key was it creates no row; `ProfileMigrationTests` green on the edited schema | `ProfileMigrationTests` (re-pinned) | F (CI; M-30) | 15041-T |
| **AC-3.4** *(widened at Final + 5; W3-10, W3-23)* a month opening mid-week with M−1 recorded but not approved calculates; after the ledger start, an employed M−1 with no record is still refused; a mid-week agreement change is paid part by part; a correction that leaves the closing unchanged names no next month, and one that changes it still does; the export does not wait on M−1's approval row; the weekly pipeline's task type refused (unless cut 6) | `PayrollF1RetiredTests`; the smoke fact | F (CI) | 15070-T, 15074-T |
| **AC-3.5** *(plan-added, W3-23)* a bounded change lists only the exported months its own dates fall in (a dated write, a customary day, a start date set from none); a reopen writes no worklist row; no row is blocked; `HasOvertime`, `HasMerarbejde` and `NormModel` publish mid-week while `WeeklyNormHours` is still refused | TASK-15071-T's named facts | F (CI) | 15071-T |
| **AC-3.6** *(plan-added, W3-23)* the week-based settings are gone and stored data still reads: PIN-2 green on set equality; G1 and G4 re-captured with exactly the three keys gone; the two PreWaveOne facts green; every fact that varied a retired member re-pinned with its red observed | TASK-15072-T's named facts | F / R (CI) | 15072-T |
| **AC-3.7** *(plan-added, R-D93)* no worklist row or trigger carries a block member; the resolve route has no blocked refusal (its answer carries no stamp; a Global Admin records RECALCULATED on a row carrying every trigger kind; a non-Global-Admin is still refused 403 on an exported month); the event and its audit row carry no block set, and a stored event that does still reads; a stored trigger of an unknown kind still reads and resolves; the `resolution_blocked_by` column and its CHECK clause are gone, reseeded | TASK-15092-T's named facts | F / R (CI; one F leg Unit) | 15092-T |
| **AC-3.8** *(plan-added, R-D93)* the absence route refuses a request without configuration and worked hours (each of the four member combinations pinned); the engine has one absence arithmetic (one `Evaluate`, no stored-hours sum); every re-pinned fact's value derived by hand, each with a case where the day bound cuts the hours, each deleted fact back under its own name | TASK-15093-T's named facts, `EvaluateAbsence_RequestWithoutConfig_Still200`'s reversal among them | F / R | 15093-T |
| **AC-3.9** *(plan-added, R-D105)* a save changes no member it does not carry: each of the ten seeded live configurations (AC, HK, PROSA, AC_RESEARCH, AC_TEACHING × OK24, OK26), cloned, saved with one changed rate through the editor's request and published, equals its source in every other stored column, by a census of every column; a draft whose nine compliance and overtime-governance members all differ from their defaults keeps each through the editor's save; a null or absent compliance member or description keeps the stored value, and an empty description stores empty; a sent value still replaces and a sent invalid one is still refused (SEC-033); a save whose agreement code or OK version differs from the stored row's is refused 409 with nothing written (SEC-034's rule); the save's and the create's audit rows record the stored row, every member included; under a cloned, saved and published HK a 9-hour rest is still a WARNING and an HK employee's compensation choice is still accepted | TASK-15098-T's named facts | F / R (CI) | 15098-T |

**W4 — PIN-1 (REF:325-326)**

| AC | Verified by | Kind | Owner |
|---|---|---|---|
| **AC-4.1** six hand derivations logged **before CI-W2 is pushed** (R8), `0016`'s and `0023`'s on the moved dates and with no 24 December work (BC-1), by an agent that read no recorded PIN-1 text or CI output | the sprint log (O-13); 15080's report | — | 15080, the Orchestrator |
| **AC-4.2** PIN-1 2/2 on new goldens equal to the derivations; the golden diff shows the moves as deliberate; on master the oracle fact always has its golden | `PinOracleTests.GoldenEqualsHandDerivation`; PIN-1 at C-2 | R | 15082, O-14 |
| **AC-4.3** the widened fixture green against hand-written values | `PinWideningFixtureTests` | R (CI); each fact proven able to fail by a task-local mutation on the local cluster (W4-5) | 15081 |
| **AC-4.4** `DemoPinSeedSelectionTests` green; the committed seed and the DemoSeed goldens current | those facts | R | C-2 |

**Suites and records (REF:328-330)**

| AC | Verified by | Owner |
|---|---|---|
| **AC-S.1** Unit, DemoSeed, Regression, Smoke, vitest, e2e green; each count difference from S149 explained by name; 0 errors; CA2100 ≤ 114 | C-2's trx files by name, the vitest summary, the e2e log | C-2 |
| **AC-S.2** the register rows; "told, not asked"; the Ponytail decision; every open `(unproven)` NOTE naming an invariant a QUAL or SEC row; the model-routing row | the O-items | the Orchestrator |

---

## CI evidence checkpoints and the close sequence

*Plain language:* Docker cannot run on this machine, so every database-backed fact, Smoke and e2e are first seen in CI.
Each wave runs in CI once, on a throwaway branch, before the next builds on it. Two of those runs must show the demo
payslips unchanged; from the third on, PIN-1 is red on purpose and the Orchestrator reads what it printed line by line.
The sprint is then reviewed on one fixed commit K that has itself run green, and the close commit (documents only, on
top of K) is pushed and watched.

**The mechanism (every run).** `git push origin <sha>:refs/heads/ci/s150-<name>`; a **draft** PR to master whose first
body line is "EVIDENCE ONLY — S150 checkpoint <name>; never merge"; ONE background watch command and its completion
notification (never polled; a watcher reaped for low memory is not restarted, the run is read by hand; `gh` by its full
path); confirm `headSha == <sha>`. **Judge from the trx files by name, not by job colour:** `gh run download <run> -n
test-results` and `-n smoke-test-results`; per suite the passed / failed / not-executed counts, every Docker fact of the
checkpoint executed, its named facts green; vitest from the frontend job's summary; e2e from its log. The Claude review
workflow that also fires on the PR is not evidence. Then close the PR unmerged, delete the remote and local branch,
record the run id, and only then flip the facts it showed green from "CI-pending" to "CI-verified". Red where green was
expected → a fix task through the merge checklist (a fallout id) → repeat.

| Run | Base (holds) | Expected — read by name |
|---|---|---|
| **CI-W0** | master after W0 | All seven jobs. **PIN-1 2/2 byte-identical** (the gate) and PIN-2; `CommittedDemoSeedTests`; every W0 Docker fact executed and green (AC-0.1, -0.3 … -0.8, -0.11); `PayrollCalcAuditSmokeTests` (the changed hop); vitest; e2e 7. Record the counts and the CA2100 line (O-2). **No W1 merge before green.** |
| **CI-M0** | a throwaway branch at CI-W0's green sha, one commit per mutation: M-8 … M-13, M-36, M-37, M-40, M-45, M-47 | Red by design: each mutation turns red exactly its frozen list (**15003-T's, 15004-T's and 15006's reports, frozen after 15006 merges**; R20), nothing else, and each has at least one red no other in the run produces (P-7 item 6, R9) |
| **CI-W1** | + W1 | **PIN-1 2/2 byte-identical** (the gate); AC-1.2, AC-1.3 executed and green; a W0 manifest replays. **No W2 merge before green.** |
| **CI-W2a** (DV-6) | + W2a | PIN-1 red by design; its printed actual text diffed against the golden shows exactly BC-1's moves (world 47: `0016`'s vacation 26 → 29 Dec and 24 December's work gone for `0001`, `0003`, `0016`; world 45: `0023`'s vacation 5 → 8 Jun), recorded (O-10); every other suite green, the demo load included (DV-1); AC-2.21 |
| **CI-W2** | + W2b, W2c, W2d (+ W2e if merged) | Every W2 Docker fact executed and green (AC-2.2 … -2.15, -2.20 … -2.22); PIN-1 red by design, its actual text recorded, **read against 15080's hand figures** (logged before this push, O-13; R8) **for what the v1 text carries — worked hours, credited lines and the closing** (month norm, custom credit, cap state and stretches wait for CI-W4's v2 text; R17), and each changed line's cause named (O-10); Smoke; e2e (the Skema screens); vitest |
| **CI-M2** | a throwaway branch at CI-W2's green sha: M-16, M-19, M-25 … M-30, M-34, M-39, M-42 | Red by design, each exactly its frozen list, each with a red no other in the run produces (R9) |
| **CI-W3** | + W3 (+ W2e if not in CI-W2, named as a second cause; R11) | AC-3.3 … AC-3.9, PIN-2; the smoke task-type refusal (Smoke 10); PIN-1 red by design, actual text recorded, **expected diff against CI-W2's text: none** (P-5's W3 cell; R11); RETIRE-CHECK's local output in the log |
| **CI-W4** | **15082's branch tip** (master + 15081 + 15082, the goldens removed there) | Red by design, and only these: PIN-1's two facts fail "golden capture" with the v2 canonical text, and **`PinOracleTests` fails "awaiting capture (O-14)"** beside them (R17); every other suite green, AC-4.3 (the widened fixture) executed and green. The Orchestrator commits the captured text unchanged **onto 15082's branch** (O-14); `PinOracleTests`'s green is then observed **locally on that branch** (it is non-Docker) before 15082 merges with its goldens, and **again at C-2 on K** with PIN-1 2/2; master never lacks a golden (R11) |

**C-1 — the close candidate.** After 15082's merge (with O-14) and the build-dependent O-items: the records written with the Step-7a
outcome and CI ids as marked placeholders; commit **K** on master, message `S150 close candidate: <summary>`, **without**
the phrase "sprint close" (the guard reads the whole Bash command). The sprint log's "## Task ledger" names every TASK id
with a disposition (unused fallout ids → DROPPED; a cut task → CUT). Not pushed.

**C-2 — the checkpoint on K**, branch `ci/s150-k`: all seven jobs; PIN-1 2/2 green on the committed goldens; the widened
fixture; every suite's count (AC-S.1). Locally on K: RETIRE-CHECK, BLOCK-CHECK (W3c-14), GOLDEN-CHECK against `853012af`, `PayPin/HandDerived` unchanged against O-14a's tip, and the shortcut
check `git grep -nE "shortcut\s*\(\s*pending" -- '*.cs' '*.ts' '*.tsx' '*.js' '*.jsx' '*.mjs' '*.cjs' '*.sql' '*.ps1' '*.psm1' '*.py' '*.sh' '*.yml' '*.yaml' ':!docs' ':!tools/check_docs.py'`
prints nothing (`docs/WORKFLOW.md:38`). Red → fix → K′ → repeat.

**C-3 — Step 7a, both lenses.** Base **`853012af`**: `codex review --base 853012af < /dev/null` (or, if its sandbox blocks
its shell as at S149, the inlined-source fallback, and the verdict says so); the `reviewer` on Fable 5.2
(`reviewed-by-model: claude-fable-5-2`; `reviewed-against-commit: <K>`). Artifacts saved before acting:
`.claude/reviews/SPRINT-150-step7a-{codex,reviewer}.md`. A code-touching fix makes K′ → C-2 again → a verification
cycle.

**C-4 — the close.** `S150 sprint close — …`, a documents-only child of K, run as
`cd <root> && git add … && git commit -m "S150 sprint close…"` with no other `cd` or subshell before the commit. **No
commit sits between K and the close commit:** every record after K stays uncommitted and goes into the close commit. The
guard's gates (`docs/WORKFLOW.md:41-47`): both Step-7a artifacts with `verdict:` and a `reviewed-against-commit`
prefixing HEAD, and the floor line (or the owner's narrow waiver); CI-health; no second consecutive CI-pending; no
untracked files under `src/`, `tests/`, `tools/`, `frontend/`; **no worktree but the main checkout**; every TASK id with
a ledger disposition. `git diff --stat K HEAD` lists only documents. Push; watch CI on the close sha to green.

**C-5 — follow-up.** The `**Test Verified**` line with the close run id; the model-routing register's S150 row; the
handoff block "closed"; push; watch to green; teardown (evidence branches).

---

## The Ponytail trial — what each task records, and the decision at this close

*Plain language:* since S148 four ideas from the Ponytail plugin have been on trial: an instruction to build the smallest
complete change, comments that state what is true now with every deliberate limit registered, and "no concrete case, no
blocker" for both review lenses. S150 is the third and last measured sprint; at its close the numbers decide, part by
part, whether each idea stays, goes, or goes to the owner as "mixed".

- **Every task with a 5a row records**, in its sprint-log entry at the merge: **M1** the cycles of each chain; **M2**
  each chain's cycle-1 B/W/N; **M4** every `(unproven)` mark with its evidence requirement and disposition, the
  heading-only count beside it (S149 C-5); **M5** any "Not built" item overruled and any review finding of missing
  machinery, **each line naming its cause: the block, the brief or the implementer** (S149 C-5; `SPRINT-150.md:12`), with
  the never-extras column as the reference; **M6** each `shortcut(pending)` registered and any check-5 false positive.
- **The sprint records:** M1 for Step 7a per lens; M3 post-close defects and every CI run by id; the spawn reconciliation
  "log ALLOW N / transcripts M", each gap explained (the register's counting rules,
  `docs/operations/model-routing-register.md:83-87`).
- **At C-1 the Orchestrator reads the rule** (`ROADMAP.md:886-899`) per part — the review rule, the build block,
  "Not built / not checked", the shortcuts — on S148–S150 pooled against the S145–S147 baseline (M1 5a internal 2.02,
  Codex 2.19; 7a 5.33 per lens; M3 0). Known so far: M1 5a internal S148 2.24 (42 chains), S149 1.64 (14); Codex 2.35
  (37), 1.71 (7); 7a one cycle per lens in each; M3 0 and 0; M5 S148 0, **S149 "not reconstructable"** (NR-4); M6 23
  comments, 0 false positives. The outcome per part (KEEP, REVERT or MIXED) is written up in plain language and put to
  the owner one question at a time, explained first (the outcome is the input to the owner's decision, `ROADMAP.md:896-897`).
- **Whatever the outcome**, every `(unproven)` NOTE still open at the close that names an invariant becomes a QUAL or SEC
  row (`docs/WORKFLOW.md:294-295`) — the refinement's and Step 0b's included (O-11).

---

## Orchestrator docs items (O; `docs/**` is Orchestrator-only)

| # | When | Item |
|---|---|---|
| **O-1** | the plan commit | `.claude/plans/PLAN-s150.md` and `.claude/plans/s150/**` (refinements, reports, censuses, traces) committed; the Step-0a drift fix (`.claude/plans/s149/C5-routing-row-draft*.md`, `SPRINT-150.md:14`); `SPRINT-150.md`'s Plan row, plain-language summary and **"Told, not asked"** section (REF:250-258), **with R13's items (7) `ON_REQUEST` deferred by cut 3, out of cut order, and (8) the membership freeze runs to the month's end plus one day**. R13's item (6), rows kept true in a settled year, is **not** a told item: the owner was asked and answered it, so it goes in the log's "Owner rulings in force" as **owner Q3 = A, "Update bookings"** (2026-12-01). **Draft 3 adds R18's three told items:** (9) settled-year changes are audited as "revalued, total withheld" (one `EntitlementBalanceRevalued`, `UsedDelta` 0, no `EntitlementBalanceAdjusted`; R15); (10) a publish locks every employee the configuration covers, not only those with bookings (R17); (11) configuration gains a transaction-bound read, with a dated note on ADR-032 D4 (R14). **Draft 4 adds R27's two:** (12) user creation takes the pay-inputs lock, so creating a user waits behind a running export or publish (R23); (13) the Skema save reads configuration on its own transaction after its lock (R19) |
| O-2 | CI-W0 | the counts, the e2e count and the CA2100 line; each tier's resolved model id from its first spawn |
| O-3 | every merge | the audit-projection catalog row of each new event; `db-schema.md` regenerated by the Orchestrator (`tools/generate_db_schema.py`, pgAdmin's Python) after each schema merge (W3c-7); REGEN |
| **O-4** | after W0 | **QUAL-284** widened (unpaid leave; sick days not immune; the profile route) and closed when CI-W0 verifies it; **the RQ-e QUAL row** (other types stay at stored hours after a backdated raise, repair by re-saving; a full-day-only flag set on another type keeps stored hours; REF:129, :190); **ADR-032 D4 extended** (use derived at every writer; a re-derived rise ungated on every route, negative remaining visible); **ADR-033** (the reversal's step in every mode, before the re-settle, and its lock); **owner Q3 = A recorded where S138's OQ-2 (i) is recorded** (the settled-year mechanism: rows kept true, `used` and the settlement frozen, every change reported), with the code remark at `EmployeeProfileEndpoints.cs:2224-2235` made true-now by 15003; ADR-016 D10 (`weekly-timeline-v4`); the performance register's row for the publish's per-employee locks — **one advisory lock per covered employee** (the affected set is coverage, R17), with the count for the demo and seeded worlds and PostgreSQL's shared lock-table bound (`max_locks_per_transaction` × (`max_connections` + `max_prepared_transactions`)); no batching built; **ADR-032 dated notes:** D4 (the transaction-bound configuration read inside a re-deriving transaction and in the Skema save after its lock, R14, R19; R18 (11), R27 (13)) and the clear rule (in a settled year a booking or clear emits `EntitlementBalanceRevalued` with the total withheld, never `EntitlementBalanceAdjusted`, R15; `UsedDelta` 0 because the counted total did not move, R25); **the pay-inputs lock's takers gain user creation** wherever the S148 PIL is documented (R23, R27 (12)); **the audit-projection catalog row of `EntitlementBalanceRevalued`** gains `triggerKind`, the withheld use and pending-after (R21); the HRP row of the SETTLED_YEAR hand-off gains the would-be figure (stored + pending, C3-R2) |
| O-5 | after W1 | ADR-016 D10 (membership and the day after on the piece; the timeline; customs on the run); ADR-017 (the overlay); QUAL-BF-009 narrowed; HRP-026 (membership now frozen into pay) |
| O-6 | after W2a | QUAL-227's calendar half closed; ARCHITECTURE (`DanishCalendar` the one holiday authority); DV-5's dropped table |
| **O-7** | after W2 | **ADR-043 stage-1 notes** (D1, D2, D6 "as built", D9, D12; stretch settlement and the stale refusal under D2's flex membership); provisional items 4, 6, 7, 8, 11, 15, 16 and the new defaults (the allocation order, a new cap on the whole balance, the daily-cap reading); QUAL-222, QUAL-226, QUAL-BF-001 closed; HRP-027 (the leaver's flex settlement, built; the exit's deficit shown to HR); HRP-029 (built in W2e, or deferred with cut 1); HRP-028 deferred (Q2); **a new HRP row for the stale-month refusal**: "payroll refuses a month whose recorded membership stretches, or a later month's, no longer match the history; HR corrects the named earliest month, then each later one the next calculation names" (REF:202, :246); `danish-agreements.md`; **a ROADMAP backlog row for `ON_REQUEST` customs** (cut 3, R7) carrying its five open points (the booked row's absence type; a pay line or wage-type mapping; hours above the custom; behaviour after a void; whether the frozen custom carries its mode for it) and the interim (book `LEAVE_WITH_PAY`) |
| O-8 | after W3 | QUAL-209, 210, 212, 213 closed; QUAL-BF-007 narrowed; QUAL-262 narrowed (open if cut 6); HRP-001b and HRP-024 retired; ADR-017, ADR-024 notes; `ROADMAP.md:341-345`; `SYSTEM_TARGET.md:234` flagged; QUAL-BF-018's file cell (at 15073's merge); QUAL-262's note on the surfaces left without a caller; re-read QUAL-007, -060, -186, -187, -191, -200, -201, -216, SEC-033, SEC-052, HRP-001, HRP-003 and HRP-021, which name F1 or the retired settings; ADR-043's "Q7 (b)" row narrowed to "its Sunday trigger", and `RetroactiveCorrectionRequested`'s catalog row reworded: the next period is named only for a changed closing (W3-7, R-D93); QUAL-294 closed at TASK-15098's merge (FIXED; the design, T98-1); SEC-034's row gains a dated note (the same refusal on the agreement-config draft save, T98-4); a note on QUAL-123 for `WeeklyMaxHoursReferencePeriod` (writable, never validated, read by nothing; the finding is already registered there, so no new row: R-5a-186) and a note on SEC-033; QUAL-221's row notes that `ClonedSavedPublishedHk_EmployeeCompensationChoice_StillAccepted` changes with the seed or the route |
| O-9 | each checkpoint | the handoff block rewritten |
| **O-10** | CI-W2a, CI-W2, CI-W3 | PIN-1's printed actual text recorded, diffed against the previous run's, every changed line's cause named; from CI-W2, every record line read against 15080's figures (R8); CI-W3's expected diff against CI-W2 is none |
| O-11 | C-1 | every open `(unproven)` NOTE naming an invariant → a QUAL or SEC row; the trial's reading (§ above) |
| O-12 | C-1 | QUALITY re-grade; ARCHITECTURE, FRONTEND; the sprint INDEX row |
| **O-13** | **before CI-W2's push** (R8) | the six hand derivations in the sprint log, verbatim from 15080's report, with its statement that it read no recorded PIN-1 text or CI output |
| **O-14a** | before CI-W4's push | 15082's reviewed tip and the six hand files' blob ids in the sprint log (W4-4) |
| **O-14** | after CI-W4 | the two captured goldens compared in a detached worktree, then committed unchanged (`tests/StatsTid.Tests.Regression/PayPin/Golden/`) **onto 15082's branch**, `PinOracleTests` green there, then 15082 merges (R11) |
| O-15 | C-5 | `**Test Verified**`; the model-routing register's S150 row; the handoff closed |

---

## Step 0b — what the lenses must verify

*Cycle 4 (draft 4) verifies the absorption of cycle 3: each row of § "Step 0b cycle 3 → draft 4" landed where it says
and introduced nothing contradictory. The adjudicator expects NOTE-level findings only; a finding in the five classes
of § "Per-task brief obligations" goes to the brief, not to a cycle 5. In particular:*

- **I. R19:** Block C's Skema line and own-writes rule; 15003's in-lock reads; the per-writer table's Skema row;
  `SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm` and M-47 in CI-M0.
- **J. R20:** the sequence fact and the two slimmed facts (AC-0.7, 15003-T); M-45's frozen list; M-40's and M-11's
  fixtures from a Skema save into a YEAR_END-settled year with spec literals (AC-0.13, 15004-T); 15006's report and
  CI-M0's lists frozen after it; the cache fact's HTTP context and M-46.
- **K. R21–R23:** the mapper in 15003's files and its fact; checklist item 11; the coverage method in
  `HrBackdateWorklistRepository.cs` and `LockedSet_ContainsEveryEmployeeTheWorklistWriterMatches`; user creation's lock,
  the census of 14 and `UserCreation_WaitsFirst_HoldsNothingElse`, with its STOP.
- **L. R24–R27:** the no-pool-read rule and the two assertions; 15001's corrected `UsedDelta` reason and deterministic
  triggering id; Block C's one-statement lock and `EmployeeConsumptionLock.cs` in 15003's files; the user edit's fallback
  organisation; O-1's items (12), (13).

*Cycle 3's list (draft 3; Codex APPROVED it, Fable's four warnings became R19–R22), kept for reference:*

*Cycle 3 (draft 3) verifies the absorption of cycle 2: each row of § "Step 0b cycle 2 → draft 3" landed where it says
and introduced nothing contradictory. In particular:*

- **E. R14.** Block C's "own writes are read on the transaction" rule; 15003's `(conn, tx)` path through the three
  repositories, `ConfigResolutionService.cs` and `DailyNormCalculator.cs` (a call-local stretch set, the request cache
  neither read nor filled) and its five added files; the in-hand employee record through the seam and the STOP if its
  interval shape does not fit; 15004's per-writer table; the two local facts and M-44. Check that no re-deriving writer
  is left reading a value its own transaction wrote on another connection.
- **F. R15.** 15001's event content (`UsedDelta` 0, withheld = net row change, pending-after, `Replacements` possibly
  empty) and `TriggeringProfileEventId`'s meaning for a non-profile trigger; 15003's one-event rule for posted and
  cleared rows and the remark at `SkemaEndpoints.cs:3241-3243`; AC-0.7's per-step assertions; M-45 in CI-M0; the
  ADR-032 note in O-4. G1's W0 cell needs no new member (R15).
- **G. R16.** M-40's unique reds against M-11; the TERMINATION fact as N on the balance's `used`; M-38 in 15013-T on the
  frozen timeline (15043's builder only cuts); M-42's fixture order; M-28's S+1 and M-26's non-S months; the CI-M0 and
  CI-M2 lists.
- **H. R17.** Block C's affected set as coverage, 15004 and `Publish_WaitsForACoveredEmployeeWithoutRows`, the
  performance-register item; TASK-15080 and TASK-15082 everywhere; the CI-W4 and CI-W2 rows and P-7 item 1; the GATE's
  demo seed; AC-1.2; 15072's remark; 15050's `GIVEN_TO_ALL`; 15003's created-row sentence. **R18:** O-1's items (9)–(11).

*Cycle 2's list (draft 2; Codex APPROVED it, Fable answered item A: pending starts at 0 for every type, SPECIAL_HOLIDAY
included), kept for reference:*

- **A. R2 and owner Q3 = A.** Every settled-year route rewrites rows and sets pending through one method; `used` and the
  settlement are untouched; the created-row rule. Check that **pending starts at 0 when a year is settled**, i.e. `used`
  = Σ rows over the seed's window at that moment: `used` moves only with rows (the save's `EntitlementBalanceAdjusted`,
  `SkemaEndpoints.cs:3224`; the revaluation's delta; a created row's Σ seed, `EntitlementBalanceRepository.cs:266-279`),
  and no route adjusts it by hand — confirm for SPECIAL_HOLIDAY's taking window. The four facts and M-36, M-37.
- **B. R3.** Block C's reversal line; 15004's re-derivation before `ResettleSupersedingAsync` (`SettlementReversalService.cs:445`)
  in every mode; an end-date correction exists only in reverse-and-supersede (`:544`), so "exclusive with an end-date
  correction" never meets bare mode; M-40's unique red against M-11.
- **C. R4, R5 and the R5 trace.** The timeline's window (ledger start to M's last day plus one, independent of
  employment) in 15010, 15013, 15043, 15044; maximal resolved runs; the no-employed-day skip and its successor rule
  (case 4c); re-check C3-R1's no-false-refusal and no-dead-end (items 1–2 below) under the new window.
- **D. R1:** W3's order and 15076's grep gate. **R6:** 15023-T's census, 15022's remarks, DV-5's wording. **R7:** the CUT
  rows, 15011's refusal, 15014, 15030, the cut table, the ROADMAP row. **R8:** 15080/b, P-4, O-10, O-13, CI-W2.
  **R9:** P-7 item 6, M-10's and M-20's direct assertions. **R10:** W2d's serial order and rule 9. **R11:** the seed in the
  local `init.sql` gate; CI-W3's expected diff; the pending round trip in 15003-T; M-39; the oracle's interim state;
  15054's brief and 403 fact.

*Cycle 1's list (draft 1; both reviews answered it — item 3 by Fable: the settle paths sit behind the active-settlement
guard, `VacationSettlementService.cs:180-203`, but the balance seed did not, now R2's created-row rule; item 10: no
marker bump, `monthly-norm-v1` stands), kept for reference:*

1. **C3-R1, no false refusal.** The stretches come from membership facts only (15044's row; AC-2.11's fact; M-27).
   Check also a hire or a leaver inside a month (the stretches cover calendar days regardless of employment, REF:186),
   a correction calculating its own month, and a month after S where the person had no EMPLOYED day (no record, not
   compared, `FlexLedgerOpening.cs:76`, `:255`).
2. **C3-R1, no dead end.** A named month's correction rewrites its stretches from today's timeline; S's correction keeps
   its recorded opening (case 1) and rewrites its stretches; after it, each later month is named in order
   (`FlexLedgerOpening.cs:279-290`); the correction route admits the named month while later months are recorded
   (ADR-013's single-period correction).
3. **C3-R2 against S138's settled-row guarantees.** Frozen `used` is never touched; the skip is reported as before.
   **The paths that sum rows' own days:** `VacationSettlementService.cs:1012-1019` (SPECIAL_HOLIDAY: `used` = the recorded
   sum over the taking window), `:1922-1926` (TERMINATION: the recorded sum to the cutoff), `EntitlementBalanceRepository.cs:600-616`
   (the balance seed). Can any of them run for a year that is still settled after a skipped row stored its own days? If
   only after O-1's reversal, the would-be figure is right; if earlier, the plan needs a rule.
4. **C3-R3:** the custom's hours served unclipped (15050), the credit from live work (15052), the guard on cells and
   intervals, the table's rows (P-2).
5. **C3-R4:** per-day membership served (15050); one flagged total (15052); "Ikke på flexordning"; the intra-month parity
   case (15050-T).
6. **C3-R5:** the 26-file table assigned (§ censuses); the migrator's disposition; BC-6's placement of the key's name; the
   allow-list's entry 4.
7. **The declared deviations DV-1 … DV-10** and the questions NR-1 … NR-4.
8. **The corrected golden table** (P-5): BC-1's PIN-1 cell, DV-3 and NR-1's G1 cells, G1's five tasks.
9. **Block C's lock order:** the employee locks directly after the pay-inputs lock in every re-deriving writer, against
   each writer's existing order (the user edit takes `reporting-org-` and `unit-org-` before the users row); the
   reversal's shared take.
10. **W3 without a marker bump.** F1's retirement changes the frozen piece set under `monthly-norm-v1`; no month is
    recorded on master between CI-W2 and W3 outside tests. Confirm no test replays a W2-recorded manifest across W3, or
    move W3 to `monthly-norm-v2`.
11. **P-1's argument** that W0 cannot move PIN-1 (every pinned absence passed the save bound after its profile was set).
12. **The composed hop** for W0's payload change (15002-T).

---

## Cut order (if the sprint must shrink) — r3.1's, mapped to tasks (REF:80-91)

*Two rules for every cut: a cut setting is refused by its validator; any remainder that could change a recordable month
ships under `monthly-norm-v2`.*

| Cut (first first) | Tasks marked CUT | What is refused, the interim | Marker |
|---|---|---|---|
| 1. The manager's cap exception (HRP-029) | 15060, 15061, 15062 and their passes | no writer exists, so no month holds one; HRP-029 deferred | none |
| 2. The 1:1 cash action | 15031's cash branch; 15040's CHECK value | `flex_above_cap_action` stays `FORFEIT`-only (`init.sql:928`) | none |
| 3. `ON_REQUEST` customs — **TAKEN at draft 2, out of order (R7, DV-11)** | 15063, 15064 and 15063-T | the customs writer refuses `ON_REQUEST` from W1 (**15011**; the CHECK at `init.sql:995` stays); the editor drops the option (15014); the core credits `GIVEN_TO_ALL` only (15030); book `LEAVE_WITH_PAY`; a ROADMAP row holds the five open points (O-7) | none |
| 4. The office-hours credit basis | 15021's `OFFICE_HOURS` branch | the profile validator refuses `OFFICE_HOURS` (15051; the CHECK at `:942` allows it); § 7 nr. 2 for every class | none; a later build is `monthly-norm-v2` |
| 5. F1's peripheral retirements | — (**struck**: infeasible as worded, BC-3; NR-2 ruled as its lean by R12) | — | — |
| 6. The weekly pipeline's retirement | 15074 and its pass; 15093 and its pass (R-D92: the question lapses, the pipeline keeps its absence path) | the pipeline stays (no pay path; QUAL-262 open, named) | none |

**Never cut:** W0 (the screen included); the calendar split; the monthly core; flex by default; forfeiture and "no flex
cap configured"; the leaver and the scheme exit; the off-scheme record and the stale-month refusal; whole-day
`GIVEN_TO_ALL` customs and closure days shown; `SUPPLEMENT_CALC` empty; the markers; the re-pin and widening; F1's pay-path
core (`WeeklyContext`, context days, the mid-week refusal, the prior-month approval) and the week-based settings (REF:91).

---

## Handoff block (the Orchestrator writes it at every gate into `SPRINT-150.md`)

| | |
|---|---|
| **As of** | <date, master sha> |
| **Phase** | <wave / gate / CI-Wn / C-n> |
| **Tasks** | `task · worktree/branch · build · 5α · consult · 5a-R · 5a-C · mutation sha · merged sha` — one row per task, pass and stack |
| **Pins** | PIN-1: byte-identical through CI-W1? its recorded actual texts (O-10); the fingerprint's merge sha; G1/G4 moves so far against P-5 |
| **Pending gates** | <next gate and its open boxes> |
| **CI** | CI-W0 · CI-M0 · CI-W1 · CI-W2a · CI-W2 · CI-M2 · CI-W3 · CI-W4 · C-2 · close · C-5 <run, headSha, result each> |
| **Worktrees** | <standing worktrees; pruned after wave n?> |
| **Cuts** | <cut n taken? its tasks marked> |
| **Judgment model** | Fable 5.2 available? <yes / limited since …>; stand-in artifacts so far |
| **Open rulings** | <id · question · who> |
| **Next action** | <one line> |

---

## Brief contradictions (claim · what the code shows · file:line at `5b557e1e`)

*Claims in r3.1 or its evidence about the existing code that the code contradicts. None changes a requirement; each is
drafted as the code shows, and the ones that move a plan element are cross-referenced.*

- **BC-1 · "PIN-1 at W2a: 0016 and 0023 moved"; "two golden changes are deliberate"; "no other pinned month holds a moved
  absence" (REF:118, :239)** · true of absences, but the demo writes work on 24 December 2025 today: its holiday list has
  no 24 December (`tools/StatsTid.DemoSeed/Generation/DanishHolidays.cs:55-72`), the work builder fills every expected
  workday not covered by an absence (`AllocatedMonthBuilder.cs:86-91`), 24 December is a whole paid `GIVEN_TO_ALL`
  custom for every organisation (`ConfigStageSeed.cs:65-68`), and nobody is absent that day (trace N-B). W2a's customs
  skip therefore removes a work day from `0001`, `0003` and `0016` too: three December payslips move, not one. World 45
  is unaffected: the demo list already skips 5 June as Grundlovsdag (`DanishHolidays.cs:68`), and after the delegation
  the custom keeps it skipped. Drafted into P-4, P-5 and CI-W2a's reading list.
- **BC-2 · r3.1's wave order (S1-9's send-check coverage in W2d, REF:103; the work builder's customs skip in W2a,
  REF:179)** · the send check expects every weekday minus `danish_public_holidays` covered and reads no customs
  (`ApprovalEndpoints.cs:2503-2515`), so from W2a to W2d a demo December with 24 December empty cannot be sent and the
  demo cannot load (FAIL-006 makes a refused send fail the load). Drafted as DV-1.
- **BC-3 · cut 5 "the dormant checks stay, named" (REF:88)** · all four items depend on `WeeklyContext`, which the never-cut
  F1 core deletes: Do 7 rechecks the prior-month approval that retires and throws `PriorMonthNotApprovedException`
  (`PayrollExportService.cs:337-341`, `:669`); Q7 (b) is `WeeklyContext.WeekEnd` (`RetroactiveCorrectionService.cs:674`);
  the QUAL-209 block is `WeeklyContext.MidWeekAgreementChange` over `SettledWeeks` (`HrBackdateWorklistRepository.cs:431-432`);
  `PRIOR_MONTH_REOPENED`'s reach is `WeeklyContext.WeekStart` (`:593`). The cut-5 allow-list would also need the
  `PriorMonthNotApproved` files. → NR-2.
- **BC-4 · "quota types `VACATION`, `CARE_DAY`, `SENIOR_DAY`, `SPECIAL_HOLIDAY_ALLOWANCE`"; "Backend tests assert it equals
  `EntitlementMapping`'s keys" (REF:51, :134)** · the map has twelve keys, eight mapped to null (`EntitlementMapping.cs:56-76`);
  the quota set is the keys with a non-null value, and the fourth maps to the entitlement type `SPECIAL_HOLIDAY`. The
  set-equality test compares the non-null-valued keys. Also: the full-day-only set is at `FullDayOnlyGuard.cs:17`; `:35`
  is its error text.
- **BC-5 · "the marker is a hard-coded string in about 14 test files" (census A § 1-2)** ·
  `git grep -l "weekly-timeline-v3" -- src tests` → 12 files: `WeeklyTimelineCore.cs`, `TimelineEvaluationResponse.cs`
  and 10 under `tests`.
- **BC-6 · "a legacy `MaxFlexBalance` key is recognised, dropped by name" with the migrator the allow-list's entry
  (REF:232; the 2026-12-01 ruling)** · the existing recognition sets live in `LocalAgreementProfile.cs:87-102`
  (`LegacyKeyToColumn`, `LegacyInformationalKeys`), not in the migrator, and the migrator already drops and counts any
  unmapped key without error (`LocalAgreementProfileMigrator.cs:327-336`, `DROPPED_UNKNOWN_KEY`; TASK-14816's
  `FlexCarryoverMax` took that path). For the ruled allow-list entry to be the migrator alone, the name must live in the
  migrator and leave `LocalAgreementProfile.cs:90`; drafted so in 15041.
- **BC-7 · the retirement grep's size** · REF:223 assigns test edits "to the task that removes the member" without the
  scale: `tests` holds 78 files / 254 occurrences of `max_?flex_?balance`, 41 / 154 of `norm_?period_?weeks`, 21 / 51 of
  `overtime_?threshold`; `docker/` holds 2 files for the cap and `tools/` 1. The pattern `norm_?period_?weeks` finds 104
  occurrences in the 23 `src` files (r3.1's 88 counts the PascalCase member). Assigned in § censuses.
- **BC-8 · the remaining grep terms (REF:236)** · `NORM_CHECK_MULTIWEEK` is in four test files beyond the engine
  (`LegacyDispatchOnCoreTests`, `PlannerCellTests`, `PlannerPerfBudgetTests`, `NormPeriodWeeksConstantTests`); assigned to
  15073-T.
- **BC-9 · W3's F1 list (REF:208)** · omits `Events/BackdateWorklistRowCreated.cs`, a persisted event whose trigger
  remarks name `PRIOR_MONTH_REOPENED` five times (`:10`, `:28`, `:51`, `:54`, `:71`), inside the grep's reach. Assigned to
  15071 (remarks only).
- **BC-10 · the absence route "reads no configuration" (REF:48)** · true today
  (`PeriodCalculationService.cs:4747-4748`), and also stated by `WeeklyCalculationPipeline.cs:92`; W0 makes both false and
  r3.1 names neither. The pipeline itself does not call `/evaluate-absence` (only its remark names it). Assigned to 15002.
- **BC-11 · "a static census test lists every `AcquireExclusiveAsync` call site" (REF:151)** · after W0 a reversal without an end-date correction (bare or reverse-and-supersede, R3)
  takes `AcquireSharedAsync`, as the two payroll routes already do (`PayrollExportService.cs:300`,
  `RetroactiveCorrectionService.cs:378`); an exclusive-only census would miss it. The census lists every
  `PayInputsLock.Acquire*` site.
- **BC-12 · "PIN-1 re-pinned" (REF:239)** · PIN-1's record line holds opening, closing and provenance only (the golden's
  `record|demo_styx1_0001|2025-12|opening=0|closing=-15.4|provenance=LEDGER_START`), so a re-pin as is pins none of the
  stage-1 record columns. → DV-7.
- **BC-13 · the send check's holiday source** · `danish_public_holidays` is read only by the send check **in `src`**
  (`ApprovalEndpoints.cs:2507`); *(draft 2, R6)* eight Regression helpers also query it (listed in 15023-T's row), and
  `DanishHolidaysTests` (`tests/StatsTid.Tests.DemoSeed/DanishHolidaysTests.cs:7-20`) pins the demo list against its
  literal rows. Draft 1 said "`git grep` finds no other", which was true of `src` only. → DV-5 as amended.
- **BC-14 · "payroll's response and manifest carry it" (REF:138, :186)** · payroll's manifest is `SegmentManifestCreated`,
  a record of inputs (`SegmentManifestCreated.cs:67-82`, segments and `PlanInputs`), and r3.1's golden table moves G1 for
  neither list; the export events carry the ledger triple today (`PayrollExportGenerated.cs:43-59`). → NR-1.
- **Verified, no contradiction:** the marker `:154`; the credit loop and reduction `WeeklyTimelineCore.cs:331-342`;
  `FlexBalanceRule.cs:39-41`; `EffectiveHours` `AbsenceRule.cs:146-152`; the absence lane `PeriodCalculationService.cs:4740-4768`;
  the recheck `:1940-1945`; the save lock `ApprovalPeriodSaveLock.cs:30-31`; the quota pre-check `SkemaEndpoints.cs:1935-1936`,
  `:1968`; the bound `:2095-2122`; `ToFeriedage` `ConsumptionCalculator.cs:218-223`; the 13 exclusive takers; the census
  fact `PayInputsLockCensusTests.cs:300-310` and `:568`; `EmployeeHrFactsEndpoints.cs:225-237`; the ledger CHECK at
  `init.sql:4889-4893`, `:5410-5417`; OK26 from 1 April 2026; the four demo files naming the legacy column; the migrator
  lines `:391-399`, `:567`, `:573`, `:583`; the picker `DemoGenerator.cs:587-589`, `:656-668`; `computeDayDiffs`
  `useSkema.ts:1167-1190` and its skip `:1186`; the 23-file and 26-file per-file counts.
- **BC-15 *(draft 2)* · R6's count "eight Regression readers and two `tools/` remarks"** · `git grep -n danish_public_holidays
  -- tests tools` also hits two DemoSeed test files: `DanishHolidaysTests.cs` (already 15022-T's) and a remark at
  `tests/StatsTid.Tests.DemoSeed/AllocatedMonthTests.cs:13`. Assigned to 15022-T; 15023-T's census classifies both.
- **BC-16 *(draft 2; resolved at draft 3)* · R8's ids "15080a" and "15080b"** · the close guard collects task ids as
  `TASK-(\d+)` (`.claude/hooks/sprint-close-guard.ps1:737`), so both read as `TASK-15080` and the gate could not tell them
  apart. R17 renumbered them TASK-15080 and TASK-15082 throughout.
- **BC-17 *(draft 3)* · R14's "the eleven test fakes of `IAgreementConfigLookup`"** · `git grep` finds nine classes
  implementing it under `tests` (`ScreenNoRecordRosterOrderTests.cs:102`, `PayInputsLockTestKit.cs:167`,
  `EngineConfigRequests.cs:206`, `ConfigLookupFailClosedPayrollTests.cs:49`, `EmploymentWindowPcsFixture.cs:138`,
  `PayInputsRecheckTests.cs:246`, `ComputeMonthNormMemoBoundTests.cs:85`, `ComputeMonthNormNoRecordDayTests.cs:118`,
  `ScreenParityTests.cs:101`). The count does not change the ruling: the hint (a separate narrow interface) leaves them
  all untouched either way.
- **Verified for draft 3, no contradiction:** the three pool reads opening their own connection
  (`AgreementConfigRepository.cs:55-59`, `PositionOverrideRepository.cs:79-83`, `LocalAgreementProfileRepository.cs:98-102`);
  the request cache (`DailyNormCalculator.cs:234`, `:540-547`); the seam (`ConsumptionCalculator.cs:127-142`);
  `TriggeringProfileEventId` a required Guid (`EntitlementBalanceRevalued.cs:26`); `EntitlementBalanceAdjusted`'s required
  `DeltaDays`, `NewUsed`, `NewRemaining` (`:10-12`); the remark `SkemaEndpoints.cs:3241-3243`; the employee lock in the save
  (`SkemaEndpoints.cs:2489`) and its consumption read (`:2692`); the remark naming `WeeklyTimelineCore` at
  `AgreementConfigRepository.cs:714`.
- **Verified for draft 2, no contradiction:** every R1 caller (`PeriodCalculationService.cs:3754`, `:3890`, `:3948`,
  `:4448-4450`; `RetroactiveCorrectionService.cs:674`; `HrBackdateWorklistRepository.cs:431-432`, `:572`, `:593`;
  `EmploymentDateEndpoints.cs:1001`); R2's helper lines (`EmployeeProfileEndpoints.cs:2203-2204`, the settled skip
  `:2241-2248`, the OQ-2 (i) remark `:2224-2235`), the sum-of-rows seed (`EntitlementBalanceRepository.cs:266-279`) and
  `closedBalance?.Used ?? 0m` (`VacationSettlementService.cs:1892`); R3's re-settle call (`SettlementReversalService.cs:445`)
  and conditional lock (`:175`), and bare mode refusing an end-date correction (`:544`); R4's employed-only pieces
  (`PeriodCalculationService.cs:1250-1251`); R5's shared HR-facts row (`init.sql:1032-1041`); R7's `PaidModes`
  (`CustomaryDayEndpoints.cs:45`) and `MODE_OPTIONS` (`CustomaryDaysEditor.tsx:45`); the eight Regression readers
  (R6); `PayLineCanonicaliser.cs:18`. **R4's unverified premise holds at the code level:** the HR-facts writer limits a
  date only to today or earlier and not before the open row (`EmployeeHrFactsEndpoints.cs:136-142`, `:209-214`); it
  reads no employment date, so membership can be dated before hire. The R5 trace's citations
  (`FlexLedgerOpening.cs:76-78`, `:257-258`, `:371`; `EmploymentWindowStrandCheck.cs:57-80`) match the code.

---

## Questions for the Orchestrator (each drafted as its lean)

*Draft 2: NR-1, NR-2 and NR-4 stand as their leans (R12); NR-3 is answered by R7 (cut 3 taken now). Kept for the record.*

- **NR-1 — where the clip list and the dated exit list persist** (REF:138, :186; BC-14). **Ruled (a), R12.** (a) **Lean:** optional members
  on `PayrollExportGenerated` and `RetroactiveCorrectionRequested`, beside DV-3's mirror, so a past month's clips and
  exits are readable from the event stream; G1 moves at W0 (15001-T) and W2c (15040-T). (b) On `SegmentManifestCreated`:
  mixes outputs into the record of inputs. (c) The response only: matches r3.1's golden table, but an auditor reads a
  past month's clips only by replaying it.
- **NR-2 — cut 5 is infeasible as worded** (BC-3). **Ruled (a), R12: cut 5 struck.** (a) **Lean:** strike it; the four items retire with `WeeklyContext` in
  15070 and 15071; the cut order is 1–4, 6. (b) Keep it with the week rule inlined in each dormant item and a wider
  allow-list: code nothing can reach, the class RQ-j removed. (c) Let `WeeklyContext` survive when cut 5 is taken:
  contradicts "never cut".
- **NR-3 — `ON_REQUEST` has no acceptance criterion in r3.1** (only REF:86, :104). **Answered by R7: (b), cut 3 taken now, the refusal in 15011 (not 15051).** The plan drafts `ADR-043:483-485`'s
  mechanism as 15063's criteria (a bookable row on the custom's day, credited as the first claimant when booked, decided
  in month approval; unbooked credits nothing). (a) **Lean:** the lenses check them at Step 0b, the `adjudicator` rules them, and W2e keeps
  them as cut 3. (b) Take cut 3 now, with 15051's refusal.
- **NR-4 — the trial's build block may be unevaluable.** **Ruled (a), R12.** S149's M5 is recorded "traced to the block: not reconstructable"
  (`docs/operations/model-routing-register.md:130`) and the rule reads an unevaluable condition as false
  (`ROADMAP.md:886-887`), so the build block's KEEP condition ("M5 = 0") cannot hold over S148–S150. (a) **Lean:** report
  MIXED with the numbers to the owner, as the rule says. (b) The Orchestrator re-reads S149's records before the close.

---

## Step 0b cycle 1 → draft 2

*Cycle 1: Codex BLOCKED (B1 W3's order, B2 the membership window, B3 the reversal; W4 W2d's order;
`.claude/reviews/S150-plan-codex-c1.raw.md`); Fable BLOCKED (the pending figure; six warnings; seven notes;
`.claude/reviews/S150-plan-reviewer-c1.md`). The adjudication (`.claude/reviews/S150-plan-adjudication-c1.md`, RULED)
accepted every finding; the owner answered the one that touched an earlier owner ruling (Q3 = A); the ordered R5 trace
came back PROVED. Where each landed:*

| Ruling | Finding | Where in draft 2 |
|---|---|---|
| **Owner Q3 = A** (2026-12-01) | amends S138 OQ-2 (i)'s mechanism | header "Owner rulings in force"; the summary; Block C; 15003 (the OQ-2 (i) remark `:2224-2235` true-now); O-1 (an owner ruling, not a told item); O-4 |
| **R1** | Codex B1 | the W3 wave row; 15073 (no `WeeklyContext` deletion); 15070 (the four PCS sites); **new TASK-15076** with its grep gate; 15072 depends on 15076; the shared-file row for `WeeklyContext.cs`; the `WeeklyContext` census; the notes table |
| **R2** | Fable BLOCKER | 15001 (the column's absolute meaning; the event's withheld-use and pending-after members; G1's W0 cell); 15003 (rows rewritten on every route; the one method; the created-row rule; the helper's settled branch); 15004 (the dated writers); Block C's settled-year line; AC-0.7, **AC-0.12**; P-5; M-9 … M-11 rewritten, **M-36, M-37**; the four facts in 15003-T and 15004-T; the shared-file rows for `EmployeeProfileEndpoints.cs` and `EntitlementBalanceRepository.cs` |
| **R3** | Codex B3 = Fable W | Block C's reversal line (verbatim from the adjudication's instruction 3) and its SHARED line; 15004 and 15004-T; **AC-0.13**; **M-40**; the shared-file row for `SettlementReversalService.cs` |
| **R4** | Codex B2 | 15010 (the window, plan-level); 15013 (built from the HR-facts reader alone; the 20 February hire and mid-month leaver cases); 15043 (stretches from the timeline alone, never from pieces); 15044 (each record compared with the timeline cut to its window); 15043-T, 15044-T; **AC-1.6**, AC-2.11; P-5's G1 W1 cell; **M-41**; M-20 re-aimed at the window |
| **R5** | Fable W (maximal runs) | 15010, 15013, 15043, 15044 (null = on; a stretch only where resolved membership changes); `RegimeOnlyEdit_RefusesNothing`, `NullToExplicitOn_RefusesNothing`; **M-38** |
| **R5's NOTE + the trace** | no-employed-day months | 15044 (the skip, the successor rule, the unverified premise), 15044-T's pin, **M-42**, AC-2.11 — the "(trace pending)" sentence replaced by what the trace proved (`.claude/plans/s150/trace-R5-no-employed-day.md`) |
| **R6** | Fable W (DV-5) | 15023-T (the census command and the eight helpers); 15022 (two `tools/` remarks); 15022-T (BC-15); DV-5 "the only reader in `src`"; BC-13 |
| **R7** | Fable W (NR-3) | cut 3 TAKEN: 15063, 15064, 15063-T CUT with the five open points; the refusal in **15011** (+ 15011-T's fact, **AC-1.5**); 15014 drops the option; 15030 credits `GIVEN_TO_ALL` only (**M-43**, AC-2.15); 15051 loses its conditional refusal; the cut table; W2e's row and heading; the shared-file rows for `CustomaryDayEndpoints.cs` and `CustomaryDaysEditor.tsx`; O-7's ROADMAP row; **DV-11** |
| **R8** | Fable W (derivations) | **15080a** (W2, before CI-W2) and **15080b** (W4); P-4; the W2d and W4 wave rows; CI-W2 ("read against 15080a"); O-10, O-13; AC-4.1, AC-4.2 |
| **R9** | Fable W (masking) | P-7 item 6; M-10's direct assertion; M-20's own unit fact (now local); CI-M0 and CI-M2 compositions |
| **R10** | Codex W4 = Fable N | the W2d wave row (serial); "How the waves are built" rule 9; 15053 and 15054's dependencies |
| **R11** | Fable NOTEs | rule 8 (the seed in the local `init.sql` gate); P-5's W3 cell and CI-W3 (expected diff none; W2e named as a second cause); the pending round trip in 15003-T; AC-2.14 + **M-39**; P-4 and CI-W4 (no interim state on master); 15054's brief and 15054-T's 403 fact |
| **R12** | NR-1, NR-2, NR-4, DV-1 … DV-10 | NR-1, NR-2, NR-4 marked ruled as their leans; cut 5 struck in the cut table and the allow-list; DV-5 as amended |
| **R13** | told, not asked | O-1: items (7) and (8) told; item (6) recorded as owner Q3 = A instead, since the owner was asked |
| *Declined by the adjudicator* | Fable N (commit the hand text as the golden); Fable N (W3 marker) | no change: capture-then-compare stands (only the interim sentence, R11); `monthly-norm-v1` stands through W3 |

---

## Step 0b cycle 2 → draft 3

*Cycle 2: Codex APPROVED (`.claude/reviews/S150-plan-codex-c2.raw.md`; one unproven NOTE on transaction visibility);
Fable APPROVED-WITH-WARNINGS (`.claude/reviews/S150-plan-reviewer-c2.md`; three warnings, seven notes). The adjudication
(`.claude/reviews/S150-plan-adjudication-c2.md`, RULED, no owner question) accepted every finding. Where each landed:*

| Ruling | Finding | Where in draft 3 |
|---|---|---|
| **R14** | Fable W-1 + Codex's unproven NOTE | Block C ("own writes are read on the transaction"); 15003's "What" and its five added files; the shared-file rows for `DailyNormCalculator.cs`, `ConfigResolutionService.cs` and the three layer repositories (15003 first); 15004 and its **per-writer table**; 15003-T's two local facts; **M-44**; the notes table; O-1 (11), O-4's ADR-032 D4 note |
| **R15** | Fable W-2, plus the `TriggeringProfileEventId` gap | 15001 (the event content; the triggering id); 15003 (one event per settled-year group, no `EntitlementBalanceAdjusted`; the remark `SkemaEndpoints.cs:3241-3243`); the shared-file row for `SkemaEndpoints.cs`; 15003-T; AC-0.7; **M-45** and CI-M0; O-4's ADR-032 clear-rule note; O-1 (9) |
| **R16** | Fable W-3 (five pairs) | M-40, M-38, M-42, M-28, M-26 rows; 15004-T (`ReverseAndSupersede_PendingZero`, `TerminationSupersede_BalanceUsedEqualsRowsSum`); 15013-T (M-38's facts); 15043 (the builder only cuts); 15043-T (the `…_SameStretches` facts removed); 15044-T; AC-0.13, AC-2.11; the CI-M0 and CI-M2 lists |
| **R17** | Fable's NOTEs | Block C's affected set; 15004, 15004-T (`Publish_WaitsForACoveredEmployeeWithoutRows`); O-4's performance-register item; **15080a → TASK-15080, 15080b → TASK-15082** throughout (ledger, Block G, wave table, brief and artifact names; BC-16 resolved); the CI-W4 row (`PinOracleTests` "awaiting capture"; its green observed on 15082's branch and at C-2); the CI-W2 row and P-7 item 1 (v1 checks worked hours, credited lines and the closing); the GATE's demo seed; AC-1.2 (M-20 local); 15072 (the remark `AgreementConfigRepository.cs:714`); 15050 (`GIVEN_TO_ALL` only); 15003's created-row sentence (every settlement path) |
| **R18** | told, not asked | O-1: items (9), (10), (11) |

---

## Step 0b cycle 3 → draft 4

*Cycle 3: Codex APPROVED (`.claude/reviews/S150-plan-codex-c3.raw.md`; three NOTEs, two unproven); Fable
APPROVED-WITH-WARNINGS (`.claude/reviews/S150-plan-reviewer-c3.md`; four warnings, six notes). The adjudication
(`.claude/reviews/S150-plan-adjudication-c3.md`, RULED, no owner question) accepted every finding and added a convergence
check. Where each landed:*

| Ruling | Finding | Where in draft 4 |
|---|---|---|
| **R19** | Fable W1 (a save parked behind a publish) | Block C's own-writes rule and Skema line; 15003 (the in-lock reads); the per-writer table's Skema row; 15004-T's Docker fact; **M-47**; CI-M0 |
| **R20** | Fable W2 + Codex's mutation NOTE | 15003-T (the sequence fact; the two slimmed facts; the cache fact's HTTP context); AC-0.7; M-45's frozen list; M-11, M-40 rows and 15004-T (fixtures from a Skema save into a YEAR_END-settled year, spec literals); AC-0.13; 15006's report; the CI-M0 row ("frozen after 15006 merges"); **M-46** |
| **R21** | Fable W3 (audit view) | 15003's "What" and files (`EntitlementBalanceRevaluedAuditMapper.cs`); the shared-file row; 15003-T's mapper fact; checklist item 11 ("new or changed"); O-4's catalog row |
| **R22** | Fable W4 (coverage home) | 15003's coverage method; the shared-file row for `HrBackdateWorklistRepository.cs`; Block C's affected set; 15004 calls it; 15004-T's `LockedSet_…` fact |
| **R23** | Fable NOTE (creation during a publish) | Block C (EXCLUSIVE list, affected set, the creation line); 15004 (creation, census of 14, its STOP); 15004-T (`UserCreation_WaitsFirst_HoldsNothingElse`, the count); the per-writer table; O-1 (12); O-4 |
| **R24** | both lenses' boundary NOTE | Block C ("no pool read at all"); 15003 (horizon or overloads, stated in the report); 15003-T (both facts assert no pool call); brief obligation 5 |
| **R25** | Codex NOTE (UsedDelta's reason) | 15001; O-4 |
| **R26** | the remaining NOTEs | 15001 (deterministic triggering id); Block C and 15003 (one-statement lock; `EmployeeConsumptionLock.cs` in its files; shared-file row); the per-writer table's user-edit row (fallback organisation); brief obligation 3 |
| **R27** | told, not asked | O-1: items (12), (13) |
| **Convergence check** | — | § "Per-task brief obligations, verified at Step 5a" (five obligations and the stop rule); the Status row; Step 0b items I–L |

---

## Step 0b cycle 4 → final (Orchestrator)

**Both lenses: APPROVED.**
- **Codex** (`.claude/reviews/S150-plan-codex-c4.raw.md`): every cycle-3 finding RESOLVED, 47 mutations recounted independently, and one unproven NOTE in brief class 1 (mutation independence, to be evidenced at Step 5a).
- **Fable** (`.claude/reviews/S150-plan-reviewer-c4.md`, `reviewed-by-model: claude-fable-5-2`): every cycle-3 finding RESOLVED, 0 BLOCKER, 0 WARNING, 6 NOTE. Each NOTE is one sentence of brief text.

Under adjudication c3's stop rule they are added as brief obligations 6-11, with no cycle 5. Nothing else changes. Step 0b used four of five cycles.

## Revision history

| Version | Date | By | Change |
|---|---|---|---|
| **Final + 9** | 2026-12-19 | Orchestrator | **W3c-14's search narrowed in the merge checklist** (R-5a-189, Fable NOTE 4 on TASK-15081): the pattern becomes `GetNormCreditHours|GetNormReductionHours|RequestWithoutConfig_Still200`, the narrowing R-D113 already ruled for TASK-15093-T, because the bare `Still200` also matches `TimeEntryRouteRetiredTests.Post_Answers404Or405_GetStill200`, `TerminatedEmployeeAccessTests.YearOverview_ActiveTarget_LeaderInScope_Still200` and `SkemaRowPreferencesMonthGetTests.FullDayNorm_NoDatedProfile_NullAndStill200`, which keep their names. TASK-15082's brief (`:239`, `:544`) is narrowed by its dispatch ruling. |
| **Final + 8** | 2026-12-19 | Orchestrator | **The W4 adjudication adopted (R-D114; `.claude/reviews/S150-W4-adjudication.md`, RULED, W4-1 … W4-12, no owner question, pasted in `.claude/plans/s150/rulings/d114.md`).** PIN-1's v2 record line ends with `result_norm`, the calculation answer's month norm, and the custom's credit becomes a named arithmetic check in `PinOracleTests` (W4-1; P-7 item 1, DV-7); TASK-15082 derives the cells 15080 did not and labels them identifier cells, pinned, not independently verified (W4-2; P-4); the hand texts freeze at TASK-15082's reviewed tip, logged before CI-W4 (O-14a; W4-4: merge checklist item 3, Block G, C-2); O-14 compares the capture in a detached worktree before committing it (W4-11; P-4, the O table); AC-4.3's kind is R (W4-5). No task, dispatch or CI run added. |
| **Final + 7** | 2026-12-19 | Orchestrator | **The owner's answer to OQ-FS-1, "fix it in S150" (R-D105), the adjudication of its design adopted (R-D106; `.claude/reviews/S150-TASK-15098-adjudication.md`, RULED-WITH-OWNER-QUESTIONS, T98-1 … T98-14, pasted in `.claude/plans/s150/rulings/d106.md`), and the owner's answer to OQ-98-1, (a) lock the two key fields now.** **TASK-15098** + -T (`backend-infrastructure`, `test-qa`) and **TASK-15099** (`ux`) join W3 as one stack, 15098 → 15098-T → REGEN → 15099, dispatched from master after the field stack's merge and merged before TASK-15074: a save of an agreement-configuration draft changes no setting it does not carry (the five compliance settings the editor omits and the four overtime-governance settings no request carries, reset by every save since S118 and S122; design A, T98-1); the save's and the create's audit rows record the stored row; the key refusal (SEC-034's rule, T98-4). The ledger gains the three rows and the contract-notes table a 15098 row; the shared-file table appends 15098 to the agreement-config endpoint and repository rows; **AC-3.9** is added in T98-10's text and CI-W3 reads AC-3.3 … AC-3.9; the lens table gains 15098 + -T (5α, internal 5a, Codex: domain correctness; the contract) and TASK-15099 joins the `ux` row (5α, internal 5a, no Codex), Step 5a reading the stack's union; the W3 wave row places the stack after the field stack; the header's size row and the cost paragraph count the three tasks (W3 11 (+8); 82 agent tasks, 50 ids, 32 passes, 80 by the per-wave count); O-8 gains QUAL-294's closure, SEC-034's note, the `WeeklyMaxHoursReferencePeriod` row and QUAL-221's note (T98-13). TASK-15099 (`ux`) joins the stack (OQ-98-1): the key fields read-only on an existing draft, `gen:api`, one test remark; plan rule 3 stands, with no REGEN exception. **Also recorded here:** at the field stack's merge (`004440c9`) the allow-list's entry 7 was marked struck (W3-14); that edit had no revision row. Drafted by the `planner` (Opus 5.5) as exact replacements; applied by the Orchestrator. No other change. |
| **Final + 6** | 2026-12-18 | Orchestrator | **The W3c adjudication's amendments** (R-D98; `.claude/reviews/S150-W3c-adjudication.md`, verdict RULED, no owner question, pasted in full in `.claude/plans/s150/rulings/d98.md`): W3c-1 … W3c-17, of which W3c-16 lists the plan's twelve amendments. **TASK-15092** (W3c-1, W3c-8; W3c-7 item 2): its role label and authorized files gain the resolve event's `BlockedBy` member (`BackdateWorklistRowResolved.cs`), its audit mapper and `EventSerializer.cs:224` (comment only); its row names the block members of the three worklist records (the trigger, the row, the resolve answer), the S144 `ADD COLUMN` removed and the pairing CHECK three columns in both places of `init.sql`. **TASK-15092-T:** the census pattern widens to `recalc[_-]?blocked\|blocked_?by` (W3c-7 item 3); the event's retired-member fact and G1's two `BackdateWorklistRowResolved` lines re-captured (W3c-1); a stored trigger of an unknown kind still reads and resolves (W3c-9). **TASK-15093** deletes the two stored-hours sums with the uncapped function (W3c-2) and gains `Program.cs:56-59`, comment only (W3c-3); TASK-15093-T's "dozen" is restated as 11 tests (22 cases) and the 6 call sites of the two sums (W3c-7 item 6). **TASK-15075** gains the W3c-12 grants (`useHrBackdateWorklist.ts`, comments; `OpfoelgningPage.test.tsx:65-66`). P-5's W3 cell for G1 gains 15092-T's second capture (W3c-1, W3c-11). **AC-3.7** is restated: no block member on a row or a trigger; the resolve answer carries no stamp; a Global Admin records RECALCULATED on a row carrying every trigger kind, and a non-Global-Admin is still refused 403 on an exported month; the event and its audit row carry no block set, and a stored event that does still reads; a stored trigger of an unknown kind still reads and resolves; kind F / R (CI; one F leg Unit) (W3c-1, W3c-6, W3c-9, W3c-10). **AC-3.8** gains the four member combinations, one `Evaluate` and no stored-hours sum, a day-bound case for each re-pinned fact and each deleted fact back under its own name (W3c-2, W3c-4, W3c-15). The REGEN paragraph: `db-schema.md` is regenerated by the Orchestrator with `tools/generate_db_schema.py` (pgAdmin's Python) at each schema merge (W3c-7 item 8). The shared-file table: `init.sql`'s 15092 entry names the S144 `ADD COLUMN` removed, and a row is added for `BackdateWorklistRowResolved.cs` and its audit mapper (14400 → 15092). The merge checklist's item 3 gains BLOCK-CHECK at the field stack's GATE and on K (W3c-14). The rest of W3c-1 … W3c-17 binds the four W3c briefs, the two earlier briefs it amends (TASK-15074 by W3c-13, TASK-15075 by W3c-12) and the Orchestrator's merge documents (W3c-17), not this plan. **Also recorded here:** at the TASK-15071 stack's merge (`6a7a7b8c`) the TASK-15071-T ledger row was annotated with the class rename (`ReopenFlagsNextMonthTests` renamed `ReopenWritesNoWorklistRowTests`, R-5a-179); that edit had no revision row. Applied by the `planner` (Opus 5.5) as exact replacements. **Then the Orchestrator made consistent the lines the planner reported as stale under the same rulings:** G1's count (six tasks, P-5); O-3's `db-schema.md` sentence (W3c-7); C-2's checks on K and the W3 wave row's gate (BLOCK-CHECK, W3c-14); TASK-15093's search added to the merge checklist's item 3 (W3c-14); the four new ledger rows' "brief to be drafted" (drafted, ruled R-D98); the contract-notes row for 15092 (the event's member, W3c-1); and a doubled bracket in 15092's row. No other change. |
| **Final + 5** | 2026-12-18 | Orchestrator | **The W3 adjudication's amendments** (R-D88; `.claude/reviews/S150-W3-adjudication.md`, verdict RULED-WITH-OWNER-QUESTIONS): W3-1 … W3-24, **and the owner's answers to OQ-W3-1 and OQ-W3-2.** **OQ-W3-1 = (b) (R-D91):** the worklist's "recalculation blocked" mechanism, which nothing can trigger after TASK-15071, is removed by **TASK-15092** + -T (`backend-infrastructure`, `test-qa`) in the field stack, after 15072-T and before the REGEN; TASK-15075 builds its second branch. **OQ-W3-2 = (b) (R-D92):** the engine's uncapped absence path, which has no caller once the weekly pipeline retires, is removed by **TASK-15093** + -T (`rule-engine`, re-designated; `test-qa`) after TASK-15074 merges; both lapse with cut 6. The engine's core is renamed `MonthlyTimelineCore`, not deleted (W3-1); the W3 ledger rows gain 15073's grants (W3-1, W3-2, W3-4), the approval reader's removal (W3-3), the read that still starts the day before the month (W3-6), the Sunday half of Q7 (b) (W3-7), the new facts of W3-8 … W3-11, 15074's remark grants and test-file deletions (W3-15, W3-16) and 15075's `types.ts` grant (W3-19); PIN-2 moves to "re-pinned on purpose" (W3-13); RETIRE-CHECK gains `prior-month-not-approved` and the per-GATE rule (W3-12); QUAL-BF-007 is narrowed, not closed (W3-5); allow-list entry 7 is struck at the field stack's merge (W3-14); AC-3.4 is widened, AC-3.5 and AC-3.6 are added (W3-10, W3-23); O-8 gains QUAL-BF-018's file cell, QUAL-262's note and thirteen register re-reads; the censuses defer to the W3 briefs' counts. The wave row, the shared-file table, the lens table, the reserved ids and cut 6 name 15092 and 15093. **R-D93 (the Orchestrator's rulings on this revision's planner report):** AC-3.7 (15092-T) and AC-3.8 (15093-T) are added, and CI-W3 reads AC-3.3 … AC-3.8 and PIN-2; 15092 and 15093 carry W3-2's deletion-only test grant; the four new rows' KB entries are drafts the briefs confirm; TASK-15094 is marked used (CI-M2's mutation set); O-8 gains W3-7's two items (ADR-043's "Q7 (b)" row, `RetroactiveCorrectionRequested`'s catalog row); 15072's remark clause and 15071's `QUAL-209` clause are made true; 15070's and 15071's rows gain their W3-2 and W3-4 grants; the shared-file table gains 15073's two grants and rows for the two worklist contract files and `EvaluateAbsenceRequest.cs`; the cost paragraph's task count is restated; the contract-notes table gains 15092 and 15093. Size: W3 9 (+7); live 46 ids + 31 passes by the per-wave count, 48 + 31 counting every used id (all six fallout ids used). The four new tasks' briefs are to be drafted. Applied by the `planner` (Opus 5.5) as exact replacements. No other change. |
| **Final + 4, amended** | 2026-12-14 | Orchestrator | R-5a-170 item 8: AC-2.20's "Verified by" names `FlexCapExceptionRecheckTests` and `FlexCapExceptionPayTests` (commit `12081f11`). Recorded late; no other change. |
| **Final + 4** | 2026-12-14 | Orchestrator | **TASK-15095's dispatch (R-D81).** The lens table gains TASK-15095 in TASK-15062's row (5α, internal 5a, no Codex, no security consult); the planner's brief left it out (contradiction 3). R-D81 also names the task's files ("the screen, its tests": a section file, the `PersonDrawer.tsx` mount, a test file, fetch-mock data) and grants the shared `Drawer.tsx` Escape fix (`if (e.defaultPrevented) return`), the same rule R-5a-164 applied on the team overview. No other row changes. |
| **Final + 3** | 2026-12-14 | Orchestrator | **The W2e adjudication's amendments** (R-D72; `.claude/reviews/S150-W2e-adjudication.md`, verdict RULED-WITH-OWNER-QUESTIONS), **R-D73**, and **the owner's two W2e answers.** The engine half is its own task, **TASK-15091** + -T (`rule-engine`; W2e-1, with the id corrected by R-D73 because TASK-15090 is W1's). **OQ-W2e-1 = (b):** only the month-end cap test honours an exception, a test before an exit runs as without one, so r3.1 REF:205's "applied to every cap test in its month" now reads "applied to its month's month-end cap test only", and W2e-5's CHECK clause is struck. **OQ-W2e-2 = (a):** **TASK-15095** (`ux`), HR's exception screen for people still employed. The W2e rows gain W2e-3's, W2e-9's and W2e-10's grants, W2e-7's moved reversal, W2e-12's authority arm and W2e-14's correction facts; the wave row runs stack A ∥ stack B → stack C, then 15095; the "legal rule logic" lens gains 15091; the reserved list marks 15090, 15091 and 15095 used; the shared-file table orders the engine files, the two `Program.cs` files, the remark files, the screens and `EvaluateTimelineRequest.cs` for W2e. Size: W2e 5 (+3); live 44 ids + 29 passes. No other change. |
| **Final + 2** | 2026-12-07 | Orchestrator | **The W2d adjudication's amendments** (R-D63; `.claude/reviews/S150-W2d-adjudication.md`, verdict RULED-WITH-OWNER-QUESTIONS): TASK-15051's row gains F14's set-based hand-off and QUAL-BF-013's upgrade, three narrow file grants and size M–L (W2d-5, W2d-6); TASK-15054-T's 403 criterion reworded for a roster-filtered endpoint (W2d-12); the shared-file table orders `ApprovalEndpoints.cs`, `HrBackdateWorklistRepository.cs`, `LocalAgreementProfileRepository.cs` and the lock census for W2d, and gains rows for `BalanceEndpoints.cs`, `QuotaUseDeriver.cs`, `CustomaryDayRepository.cs` and the Backend's `Program.cs` (W2d-1, W2d-9, W2d-16, W2d-17). No other change. |
| **Final + 1** | 2026-12-02 | Orchestrator | **CI-M0 runs as three concurrent runs, A, B and C, not one** (P-7 item 6). With every mutation applied at once, M-10 masks M-11's only unique red, and `15003-T/L-6` with `15006/L-1` together redden a fact neither reddens alone. The partition was checked adversarially by Fable (`.claude/reviews/S150-CI-M0-partition-reviewer-c1.md`; five WARNINGs, all applied: M-6 moved to C; the M-36, `15006/L-2`, M-10 and M-37 lists corrected). The frozen lists are `.claude/plans/s150/ci-m0/EXPECTED-runs.md`. Same wall time, three times the runner minutes; § CI's budget counts CI-M0 as one slot. **Correction to the TASK-15006 row (`:652`):** "so M-13 reaches it" is false for the register example. The seeded and re-derived use are both 1.0, so the re-derivation skips the group (TASK-15006's contradiction 1). M-13's end-to-end fact is `Qual284ZeroUseTests.Sick37Vacation37_Planned37_VacationZeroUseNoLineNamed`. |
| **Final** | 2026-12-01 | Orchestrator | Step 0b READY on both lenses at cycle 4 (Codex APPROVED; Fable APPROVED, 0 BLOCKER, 0 WARNING, 6 NOTE). Fable's six NOTEs added as brief obligations 6-11 under the stop rule. No other change. |
| Draft 4 | 2026-12-01 | `planner` (Opus 5.5) | Step 0b cycle 3 absorbed (§ "Step 0b cycle 3 → draft 4"): adjudication c3 R19–R27 and its convergence check. The Skema save's in-lock reads on its own transaction (M-47); four mutation fixes and M-46; the audit mapper, the coverage method and the multi-employee lock, all 15003's; user creation takes the pay-inputs lock (census of 14, with a STOP fallback); no pool read in the transactional entry; `UsedDelta` 0's reason corrected; a deterministic triggering id; told items (12), (13); a new § "Per-task brief obligations, verified at Step 5a" with the stop rule. Ids unchanged: 50 (44 planned, 42 live); 28 live passes. **47 mutations**: 25 local, 11 CI-M0, 11 CI-M2. |
| Draft 3 | 2026-12-01 | `planner` (Opus 5.5) | Step 0b cycle 2 absorbed (§ "Step 0b cycle 2 → draft 3"): adjudication c2 R14–R18. A `(conn, tx)` configuration read path and the in-hand employee record, owned by 15003 (five more files), with 15004's per-writer table; one `EntitlementBalanceRevalued` (`UsedDelta` 0) and no `EntitlementBalanceAdjusted` per settled-year write; the affected set is every covered employee; M-38, M-40, M-42, M-28, M-26 re-aimed; new M-44 (local) and M-45 (CI-M0); 15080a/15080b renumbered TASK-15080 and TASK-15082; three told items (9)–(11); BC-16 resolved, BC-17 added. Ids unchanged in number: 50 (44 planned, 42 live; six fallout); 29 passes (28 live); 45 mutations. |
| Draft 2 | 2026-12-01 | `planner` (Opus 5.5) | Step 0b cycle 1 absorbed (§ "Step 0b cycle 1 → draft 2"): adjudication c1 R1–R13, owner Q3 = A ("Update bookings"), and the R5 trace (PROVED). New TASK-15076 (`WeeklyContext` deleted last); 15080 split into 15080a (W2, before CI-W2) and 15080b (W4); 15063, 15064, 15063-T CUT (cut 3 taken, out of order, DV-11); cut 5 struck. The settled-year figure absolute with rows kept true; the reversal re-derives in every mode; the membership timeline to the month's end plus one day in maximal resolved runs, with the no-employed-day skip. New AC-0.12, AC-0.13, AC-1.5, AC-1.6; mutations M-36 … M-43; W2d serial; the seed in the local `init.sql` gate. BC-13 amended; BC-15, BC-16 added. 50 ids (42 live) and 29 passes (28 live). |
| Draft 1 | 2026-12-01 | `planner` (Opus 5.5) | First draft from refinement r3.1 (READY), the three adjudications, the owner's answers and the Orchestrator's rulings (including the 2026-12-01 migrator allow-list ruling), at `5b557e1e`. 42 dispatch ids and 6 reserved, 29 paired passes, eight CI evidence runs plus C-2, the close push and C-5. Ten declared deviations (DV-1 … DV-10), fourteen brief contradictions (BC-1 … BC-14), four questions (NR-1 … NR-4). The per-file censuses for every remaining grep term; the golden-move table corrected (PIN-1 at W2a; G1's five tasks). |

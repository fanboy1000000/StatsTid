# S151 W1 briefs — the drafter's report

*By the `planner` (Opus 5.5), 2026-12-21, from the FINAL plan (`.claude/plans/PLAN-s151.md`) at master `081046a3`. Every file:line below was opened at `081046a3`. Nothing outside `.claude/plans/s151/` was written; no code, no build, no test was run.*

## In plain words

Five wave-1 task briefs are written, one per agent task: the "Log ud" tests and fix (TASK-15111-T, TASK-15111), the leader page's month address and the cast file (TASK-15112), and the demo generator's two new guarantees and their test (TASK-15113, TASK-15113-T).

While checking the plan against the code I found:
- **one genuine fork** that the Orchestrator should rule before TASK-15113 is dispatched (Q-1, Klaus' guarantee);
- **two small scope or method gaps**, each with a proposal (Q-2, P-1);
- **a handful of line-number slips** in the plan, each corrected in the brief that carries it.

None changes a requirement in r11.

## 1. Files written

| Brief | Path |
|---|---|
| TASK-15111-T | `.claude/plans/s151/TASK-15111-T.md` |
| TASK-15111 | `.claude/plans/s151/TASK-15111.md` |
| TASK-15112 | `.claude/plans/s151/TASK-15112.md` |
| TASK-15113 | `.claude/plans/s151/TASK-15113.md` |
| TASK-15113-T | `.claude/plans/s151/TASK-15113-T.md` |

**How the verbatim parts were made.** Every verbatim block was copied by a script from its source lines, never retyped:
- the ledger rows, the shared-file rows, the never-extras rows, the mutation rows, PC-n, DV-2, P-2, P-5, P-6 and Blocks A, B, D, F and G, from the plan;
- r11's lines, from the refinement;
- `docs/AGENTS.md:328-364`;
- PRE-1, from `SPRINT-151.md:318-324`.

The script is `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\w1briefs\assemble.js`, with the templates `T-<id>.md` beside it. A marker `@@PLAN:a-b@@` (or `REF`, `AGENTS`, `SPRINT`) is replaced by those lines exactly. To change a brief, edit its template and re-run the script:

```
node assemble.js <repo> T-<id>.md <repo>/.claude/plans/s151/TASK-<id>.md
```

**Placeholders left on purpose:** `{{CONVENTIONS.md verbatim}}` (line 1) and one `{{KB verbatim: <path>}}` per ledger KB entry. Each path was checked to exist under `docs/knowledge-base/`.

## 2. Needs a ruling

### Q-1 — Klaus' guarantee: by name, or "the lowest-numbered report"? (blocks TASK-15113's dispatch)

**Plain words.** Today the demo generator guarantees that Marianne (the leader) has one month to approve. It picks whichever of her active, non-manager reports has the lowest number, which happens to be Klaus at the default seed (`tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs:718-750`; the pick `:720-726`; it skips only when she has no such report, `:728`). The plan does not say clearly whether S151 keeps that, or makes the guarantee name Klaus the way the two new ones name Dorte and Charlotte.

**The plan reads both ways.**
- **Naming him:** the ledger row (which governs) says "a guarantee **whose person** is not an active non-manager report of `demo_styx1_0025` is skipped and recorded (PC-17), **Klaus' included**" (`PLAN-s151.md:495`). PC-16 treats a person who is not such a report as "a guarantee that will skip" (`:110`). The skip line names a "\<user\>" (`:495`).
- **Keeping the pick:** the same row asks for "**the two ids** as constants" (`:495`), and r11 point 1 says the generator names "the leader itself … and **two** more people" (REF:88-89).

**Brief contradiction (the code against the brief and the sprint log).** The brief and `SPRINT-151.md:322-323` say that "at seed 43 all three guarantees skip". That holds only if Klaus' guarantee names Klaus.
- At seed 43 Marianne still has seven reports who manage no one and are active: `demo_styx1_0317`, `_0593`, `_0877`, `_1152`, `_1431`, `_1706`, `_1987`. That is the PRE-1 manifest `scratchpad/pre1/m-s43.json`; their rows in `pre1/seed-s43.sql` are `is_active TRUE`, and three were checked to have no `LOCAL_LEADER` row.
- So today's pick lands on one of them (the manifest gives `_0317` `EMPLOYEE_APPROVED`) and does **not** skip. Only Dorte's and Charlotte's would.

| Option | What it means | Trade-off |
|---|---|---|
| **(A) keep the pick** | Klaus' guarantee stays "the lowest-numbered report". It records a skip (naming the leader) only when Marianne has none. | Matches r11 point 1's wording and the "two ids". At seed 43 the skip list has **two** entries, and the sprint log's PRE-1 line needs correcting. A silent hazard stays: at a seed where Dorte or Charlotte is the lowest-numbered report, today's pick hands them Klaus' month, and the later guarantee overwrites it with no skip line. |
| **(B) name Klaus** *(lean)* | Klaus' guarantee names `demo_styx1_0304`, like the other two, under one rule. | Matches the ledger's "whose person … Klaus' included", PC-16, the skip line's "\<user\>" and the PRE-1 record. At seed 42 nothing changes: Klaus is today's pick at all three PRE-1 dates, and every demo load uses seed 42 (`.claude/skills/launch-demo-system/SKILL.md:63-65`, no `--seed`). **Given up:** where Klaus is not Marianne's report, the leader's guarantee skips (named) instead of falling back to someone else. `GeneratorStructuralTests.Full_LeaderPersona_AlwaysHasAPendingUnitMember_RegardlessOfMonth` (`:261-286`, seed 42 at 2026-06-15, 2026-08-01, 2026-02-01) keeps checking it; the brief makes a red there a STOP. |

**Where it lands.** TASK-15113 and TASK-15113-T are drafted on (B), with a boxed note at the top of each giving (A)'s exact replacement text:
- one bullet of contract item 3;
- "two ids" instead of three;
- the seed-43 skip list with two entries.

**Lean (B).**

### Q-2 — Authorize TASK-15113 to correct one comment in `ScaleConfig.cs`?

`tools/StatsTid.DemoSeed/Generation/ScaleConfig.cs:64-74` documents `CurateDemoPersonas` as "**Two** curations today", and lists them. After TASK-15113 there are four. PAT-032 says a comment a change makes false is rewritten in the same change, but `ScaleConfig.cs` is not in TASK-15113's authorized files (`PLAN-s151.md:495`).

**Proposal:** add "`ScaleConfig.cs` (the comment at `:64-74` only)" to TASK-15113's files at dispatch. The role label already reaches `tools/StatsTid.DemoSeed/**`.

**As drafted:** the brief tells TASK-15113 **not** to edit it, and to declare it as a cross-domain need with the sentence it should say.

### Q-3 — Where the agents write their reports

The brief names `.claude/plans/s151/reports/TASK-<id>-report.md`. A worktree agent's `.claude/plans/…` is its own copy, and its commits must stay task-only:
- CI-R1 pushes TASK-15111-T's tip;
- 5α counts any non-test file in a test pass.

S150 found "A worktree cannot write the main checkout's `.claude/plans`" (`.claude/plans/s150/rulings/d61.md:38`) and used the scratchpad instead.

**As drafted:** each brief gives the **main checkout's absolute path** (`C:/Users/b200895/source/repos/StatsTid/.claude/plans/s151/reports/TASK-<id>-report.md`), tells the agent never to commit the report on its branch, and names the scratchpad (`…\scratchpad\reports\TASK-<id>-report.md`) as the fallback if the write is refused.

**Confirm**, or make the scratchpad the primary.

### Q-4 — The build lock's path

The plan names "the S150 build lock" (`PLAN-s151.md:128-130`, Block A's LOCAL RUNS), but no lock script or directory exists in this session's scratchpad. The S150 practice was a `mkdir` directory lock with an `owner` file, a waiting wrapper (300 s) and a 20-minute stale rule (the memory note "parallel agents share a build lock").

**As drafted:** every brief names the lock directory `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/build.lock` and pastes a ten-line Git Bash waiting wrapper. **Confirm the path.**

## 3. Proposals (a clear best answer inside the plan; drafted, not asked)

### P-1 — TASK-15113-T's red needs two commits

The plan's F red for AC-4 reverts TASK-15113's change in a detached worktree **at 15113-T's tip** (`PLAN-s151.md:194`, `:496`). But 15113-T's skip-list test, in the same file and the same project, names `SkippedGuarantees`, which that revert removes. At a tip that holds the skip-list test, the reverted copy **does not compile**, and a compile error never counts (Block A).

**Drafted:**
- commit 1: the csproj link and the three-date Theory;
- the F red proven at commit 1's sha, then the tip;
- commit 2: the skip-list test;
- M-D1 and M-D2 at the final tip.

The brief allows the alternative (delete the skip-list test inside the throwaway copy only) if reported.

### P-2 — "Anything else opens today's month" (AC-1c, REF:316)

r11 says both "with the same range checks as the month grid" and "anything else opens today's month". The month grid checks **each field on its own**: an invalid year falls back to today's year and keeps a valid month (`frontend/src/pages/SkemaPage.tsx:323-332`, pinned by `frontend/src/pages/__tests__/SkemaPageParamInit.test.tsx:126-133`).

**Drafted:** TASK-15112 builds the month grid's per-field rule, and every out-of-range test case keeps the other field equal to today's, so the expected values hold under either reading. One case and the code change if the Orchestrator wants both fields to fall back together.

### P-3 — The row-preference actions are inputs that lead to a save

The manager modal "stays reachable on locked months" (`SkemaPage.tsx:1671-1681`). Its actions run `persistRowPreferences` under `withBusy` (`:1336-1351`): both flushes and a `PUT`, with no lock check. The ledger asks for the census "and the row-preference actions (`withBusy`, `:1338`)"; r11 REF:177 says "'Log ud' locks every input on the page that leads to a save".

**Drafted:** TASK-15111 must refuse them while any holder holds, and report how.

### P-4 — Comments and README true at the merge and after W2

The ledger asks TASK-15113 to write that the first active non-manager "is no longer a login persona" (`:374-375`) and that the README's "cast replaces the five logins" (`PLAN-s151.md:495`). But `LoginPage.tsx:26-52` keeps its five-person list, `demo_styx1_0284` included, until TASK-15114 (W2).

**Drafted:** each text names the cast file as the list of demo people and makes no claim about what the login page shows, so it is true at 15113's merge and after W2.

### P-5 — The drafter's added safety notes

- **Never `npm install` / `npm ci` in a `ux` worktree.** Its `frontend/node_modules` is a junction to the main checkout's, so either would rewrite the main checkout's packages.
- **Every generator run passes `--out` and `--manifest` outside the repository.** `tools/StatsTid.DemoSeed/Program.cs:84-86` defaults to the committed SQL, which is frozen.

## 4. Brief contradictions — line slips in the plan (claim · what the code shows · file:line)

Each is corrected in the brief that carries it; the ledger row is still pasted verbatim.

| Plan claim | What the code shows at `081046a3` | Where fixed |
|---|---|---|
| TASK-15111: "the day panel `:1645`" (`PLAN-s151.md:493`) | `:1645` is the **approval footer's** `locked={editLocked}` (`ApprovalFooter`, `SkemaPage.tsx:1640-1646`). The day panel (`:1651-1668`) takes no lock prop; its inputs reach the lock through `handlePanelPeriodsChange` (`:1205-1240`, check `:1207`) and `handlePanelAllocationChange` (`:1242-1247` → `handleCellChange`, check `:1031`) | TASK-15111 contract item 8, and its "Brief contradictions" section |
| TASK-15111: `busyCount` at `:547-551` | declared at `:550-551`; `:542-548` is its comment | TASK-15111 item 2 |
| TASK-15113: "edits … or adds one, as `:728-756` does" | the edit-or-add block is `:728-749`; `:753` starts `PickNonBoundaryWeekday` | TASK-15113 item 2 |
| TASK-15113-T: the sibling `GeneratorStructuralTests.cs:261-288` | the method is `:261-286`; `:287` closes the class | TASK-15113-T item 1 |
| The brief / `SPRINT-151.md:322-323`: at seed 43 "every guarantee skips" | true for Klaus only under Q-1 (B); see Q-1 | TASK-15113, TASK-15113-T (boxes) |
| `PLAN-s151.md:3`: "*Draft 2 … for Step 0b cycle 2 on both lenses*" | the Status row (`:18`) says FINAL; the italic intro was not updated. The cycle-3 edits sit in § "Step 0b cycle 2 → final" (`:816-818`), and the revision history has no row for them (`:825-829`) | not in any brief (informational) |
| `SPRINT-151.md:5-6`, `:95-100` | still say "draft 2 is being written" / "Read draft 2; run Step 0b cycle 2" | not in any brief (O-1, the Orchestrator's) |

## 5. Facts the briefs rely on that the plan did not state

These were checked at `081046a3` and put in the briefs:
- **TASK-15111-T's harness siblings:**
  - the real `AuthProvider` with a decodable token: `frontend/src/contexts/__tests__/AuthContext.login.test.tsx:22-47`;
  - a `SkemaPage` harness with a fake `fetch` and the one-second autosave: `frontend/src/pages/__tests__/SkemaPage.cellClearRefusal.test.tsx:95-138`.
- **In the app, "Log ud" unmounts the page through `RequireAuth`'s redirect** (`RequireAuth.tsx:78-80`), and an unmounting page sends its waiting saves (`SkemaPage.tsx:1100-1108`, `:1118-1133`). The brief suggests a small gate in the vitest harness that reproduces this.
- **The e2e windows:** `skema-registration.spec.ts` writes `emp001` 1-18 months ahead (`dates.ts:55`, `skema-registration.spec.ts:62`); `approval.spec.ts` writes `emp001` from 19 months ahead, up to 12 + 12 further (`approval.spec.ts:133-137`), leader `mgr03`. No spec registers time for `emp002` … `emp010`; `organisation.spec.ts:75-104` edits `emp002`'s name (not its months), as `admin01`. The choice is left to TASK-15111-T ("say which").
- **Existing "Log ud" callers:** `approval.spec.ts:305-308` presses it with nothing pending; `helpers/auth.ts:21` and `login.spec.ts:26` only check it is visible.
- **Every render of `TeamOversigt` is inside a router** (`App.tsx:85-97`; `TeamOversigt.test.tsx:155-161`, `:902-909`, `:993-1001`; `TeamRowDetail.test.tsx:212-219`), so reading the address breaks no existing test. The month label is `data-testid="month-label"` (`TeamOversigt.tsx:756`).
- **The cast values,** each from the committed SQL: names and agreements at `99-demo-seed.sql:30`, `:35`, `:59`, `:319`, `:338`, `:1458`, `:2020`; roles at `:3389`, `:3395-3396`, `:3416`, `:3666`.
  - Emil also holds `LOCAL_LEADER`, so 15113-T asserts the cast's role is **held**, not exclusive.
  - `demo_admin` is not a `DemoUser`; the SQL emitter writes it (`Generation/SqlEmitter.cs:44`, `:77-90`, `:126-134`).
  - Klaus' 0.849 and the password `password` are in every PRE-1 manifest.
- **M-D1's red appears at one date only.** In the PRE-1 manifests at seed 42, Charlotte has a random activity entry, `REJECTED` with one absence, at 2026-06-15 only, and none at 2026-12-01 or 2027-01-01. So M-D1 (absences not cleared) goes red at 2026-06-15 only. That is enough, but it rests on one date.

## 6. A heads-up for W2 (not a W1 question)

The cast file's Danish `roleLabel` and `use` texts will be shown by the login page and the panel (TASK-15114). PC-8 says "every text the panel shows is a constant in one panel text module", but these texts are **data** in the cast file. Whether they count as panel texts for PC-8 and the term list (P-3) is for TASK-15114's brief to settle. None of them contains a boundary term; the usernames carry `demo_styx1`, which is already on the list.

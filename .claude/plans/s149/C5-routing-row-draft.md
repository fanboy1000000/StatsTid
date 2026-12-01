# S149 C-5 — the model-routing register's S149 row (DRAFT 1)

| | |
|---|---|
| **Status** | DRAFT 1, for the Orchestrator to apply (`docs/**` is Orchestrator-only). Nothing here is decided. |
| **Drafted by** | `planner` (Opus 5.5), 2026-11-30, after the close |
| **Base** | the close commit `853012af` (2026-11-30 13:42:54 +01:00 = 12:42:54Z), a docs-only child of K `6fbfa02c` |
| **Window counted** | S148's C-5 commit `d092595f` (2026-11-26T12:00:07Z) → the close commit `853012af` (2026-11-30T12:42:54Z). Outside it: the synthetic `ALLOW` at log line 1285 (2026-11-26T11:57:03Z, S148 C-5's pipe test, not a spawn) and this drafting spawn (log line 1348, 2026-11-30T12:52:25Z). |
| **Sources** | the session transcript `a53199d4-….jsonl` and its `subagents\` folder under `~/.claude/projects/C--Users-b200895-source-repos-StatsTid/`; `.claude/telemetry/model-routing.log` lines 1286–1347; `docs/sprints/SPRINT-149.md`; `.claude/plans/PLAN-s149.md:15`, `:505-509`, `:541-543`, `:730-760`, `:898-912`, `:1143-1171`; the 171 S149 files in `.claude/reviews/`; `docs/operations/model-routing-register.md:1-115`, `:129`; `.claude/settings.json:7-26`; `docs/WORKFLOW.md:446-447`, `:505-511` |

**In one paragraph, for the owner.** S149 was a maintenance sprint. It moved every dependency to current and the
system to .NET 10, and proved that nothing changed. For the routing it was a quiet sprint. All 61 agent launches went to
the right tier: reviews on Fable 5.2, implementation on Opus, Sonnet and Haiku. The routing guard is the script that
checks each launch. Since S148's close it refuses any launch it cannot check ("fails closed"). It checked all 61 and had
to refuse none. The close was checked and passed on the review model, with no exception and no waiver. Two things stand
out. **First, the `adjudicator` never ran.** That is the Fable agent meant to rule on review findings. The Orchestrator,
on Opus, ruled every finding itself. That includes two rulings that widened what "nothing changed" allows. Each was then
re-reviewed on Fable. Whether this fits the plan's routing is a question for the Orchestrator ("Needs a ruling" below).
**Second, the Ponytail trial.** That is the three-sprint trial of leaner implementer briefs and stricter review rules.
This sprint needed fewer review rounds per task than S148 and the baseline. And for the first time, every "unproven"
review note has a recorded fate: 25 followed up, 9 left open, none hiding a defect. S149 is a refresh, not a feature
sprint, so its numbers are not like-for-like with S148's.

---

## Part A — the register row

*One table line, to go after the S148 row (`docs/operations/model-routing-register.md:129`). Copy the fenced line
exactly. One placeholder, ‹close run›, is for the Orchestrator to fill when run `46421335263` finishes. The
`anchor-sprint` marker at `:3` moves to 149 with it (it reads 147 today; see Part C, item 1).*

```markdown
| **S149 (eleventh live run — a dependency refresh, the second measured sprint of the Ponytail trial, and the first with the routing guard failing closed: it checked all 61 launches and refused none, and the close passed on the floor model with no exception and no waiver)** | **Opus 5.5 seat throughout** (one session, `a53199d4`, carried over from S148's close; client 2.1.332 on every day; all 2,010 seat assistant entries in the window are `claude-opus-5-5`), never switched (the 2026-09-29 ruling).<br>**Judgment: Fable 5.2 throughout**, no stand-in: the refinement (1 cycle), Step 0b (5 cycles; one `reviewer` spawn, resumed four times), all 23 Step-5a internal reviews (20 spawns, 3 resumes) and Step 7a (1 cycle).<br>**No `adjudicator` ran.** The seat ruled every finding (18 rulings files, each signed "Orchestrator") and wrote the seven "final + n" plan changes. The plan named the `adjudicator` for judgment (`PLAN-s149.md:15`) and sends it "a requirement, invariant or ruling question" (`:507-509`); see the Notes.<br>**The close** passed the guard on the floor model: one `close` line for S149, on `claude-fable-5-2`, PASS (2026-11-30T12:42:48Z, log line 1347), six seconds before the close commit `853012af`. That commit's Bash call carries no `hook_cancelled` and no `hook_non_blocking_error`. No waiver file exists, and none was needed.<br>**Drafting:** `planner` (Opus 5.5), 2 spawns (the plan, drafts 1–3; the ADR-045 draft).<br>**External lens:** Codex, 19 runs (refinement 1, Step 0b 5, Step 5a 12, Step 7a 1), plus a first Step 7a attempt that its sandbox blocked (not counted) | **61 subagent transcripts** from `d092595f` to the close commit, against **61 `ALLOW` spawn lines and 0 `BLOCK`** (log lines 1286–1346). **They reconcile one to one** ("log ALLOW 61 / transcripts 61"): each transcript's `toolUseId` is one of the seat's 61 Agent calls; paired in time order they agree role for role; each transcript starts 0.1–1.6 s after its line. No gap to explain.<br>**By role:** 23 `reviewer`, 16 `constraint-validator`, 6 `test-qa`, 5 `ux`, 4 `backend-infrastructure`, 3 `security`, 2 `planner`, 2 `sweep`. All by role name, with no `model` override. None was stopped, and none was launched by another agent. 29 resumes (`SendMessage`) are not counted; 7 of them were review cycles.<br>**Resolved ids, from the transcripts' assistant messages:**<br>• **`claude-fable-5-2` ×23:** `reviewer`.<br>• **`claude-opus-5-5` ×6:** 4 `backend-infrastructure`, 2 `planner`.<br>• **`claude-sonnet-5-5` ×30:** 16 `constraint-validator`, 6 `test-qa`, 5 `ux`, 3 `security`.<br>• **`claude-haiku-5-5` ×2:** `sweep` (TASK-14902's CI hygiene; TASK-14908's .NET 10 flip).<br>**Guard blocks: 0. Launches refused because the hook itself failed: 0** (no hook record of any kind on an Agent call; all 61 returned "launched successfully"). **Reviewer refusals: 0** | **5a, cycle 1, summed over chains (M2, descriptive only):**<br>• **Internal (Fable 5.2, 14 chains): 3 B / 14 W / 64 N.** Blockers on 3 chains: 14900 (about half the optional members never written into the goldens), the 14903 stack (the written security check said "no behaviour change" where the 401 header changes), 14914 (a comment described a loading behaviour the app does not have).<br>• **Codex (7 chains): 2 B / 6 W / 10 N.** Blockers on 14901 (a future `nbf` and a missing `exp` unpinned) and the 14903 stack (the same 401 header change).<br>• Every blocker was fixed before its merge.<br>**7a (one cycle per lens, on K `6fbfa02c`):** Codex APPROVED 0 B / 0 W / 2 N; Fable APPROVED-WITH-WARNINGS 0 B / 3 W / 5 N. All three warnings were records saying more than the evidence showed (ADR-045's list of exceptions, "mergeable on green", six stale "open" dispositions); absorbed docs-only in the close commit.<br>**Not M1 cells (descriptive):** the refinement, 1 cycle per lens; Step 0b, 5 per lens, with no blocker in any cycle | **8 runs listed by id: 7 checkpoint runs and 1 mutation run.**<br>• **The mutation run** `46269727655` was red by design: 4 of 9 S106 tests red, as planned, proving the database-command counter cannot pass on a count of zero.<br>• **6 checkpoint runs green:** CI-W0 `45997941910`, CI-W1 `46037401544`, CI-W2 `46269829410`, CI-W4b `46284902760`, CI-W3 `46285840828` (the first on .NET 10), C-2 `46396951654` (on K; Regression 3009/3009).<br>• **1 not green on its reading list:** CI-W4 `46270971829`. All seven jobs passed, but one browser journey passed only on its third try. It traced to a two-line S87 defect in the team overview's month stepper, which React 19's development mode runs twice. Fixed as TASK-14920 (`ux`, Sonnet 5.5), failing test first, and confirmed in a real browser at CI-W4b. CI's one product catch: development mode only, and not from an S149 implementer.<br>No checkpoint needed more than two runs. The close push's run: `46421335263`, ‹close run› | **0** so far (C-5, 2026-11-30) | **What this row says about the routing.**<br>• **The routing guard's first sprint failing closed** (FAIL-009's ruling "Routing guard only": `"onFailure": "block"`, `.claude/settings.json:14`, from `d092595f`). It ran on all 61 launches and refused none: no timeout, no start failure, no block. From an Agent call to its log line took 3.1 s in the middle case and at most 12.5 s, once two launches that first waited behind another command in the same message are timed from that command's end (41 s and 68 s raw). The close guard, still fail-open, ran before about 2,290 shell commands (the seat 678, agents 1,609): no timeout and no start failure. 8 slow starts are on record, 3.8–24.2 s, 6 of them over the old 10 s limit.<br>• **Judgment ran without the `adjudicator`.** In S148, 43 `adjudicator` spawns ruled the contested findings and the seat ruled the rest. In S149 the seat ruled all of them, including two that widened what "nothing changed" allows: TASK-14903 R-1 (a 401 no longer repeats a wrong audience; the sprint's second known change, plan "final + 2") and TASK-14905 AL-2 (an exact-value allow-list entry for `/tags`, "final + 3"). Both were then reviewed on Fable 5.2, at the next Step-5a cycle and at Step 7a. Whether they were "requirement questions" the plan sends to the `adjudicator` is the Orchestrator's call.<br>• **The Ponytail trial, M1–M6** (second measured sprint; descriptive; read over S148–S150 against the S145–S147 baseline; S149 is a refresh, so its M2 and M5 are not comparable cell for cell with S148's, `PLAN-s149.md:911-912`):<br>– **M1:** Step 5a internal 14 chains / 23 cycles, mean **1.64** (S148 2.24; baseline 2.02); Codex 7 chains / 12 cycles, mean **1.71** (S148 2.35; baseline 2.19). Step 7a one cycle per lens (S148 one; baseline 5.33). No chain reached the cap.<br>– **M2:** cycle 1 internal 3/14/64, Codex 2/6/10; a blocker in 3 of 14 internal and 2 of 7 Codex first rounds (S148: 4 of 42 and 14 of 37; baseline: 6 of 55 and 8 of 43).<br>– **M3:** 0 post-close defects so far; 8 CI runs listed (descriptive).<br>– **M4:** 34 `(unproven)` NOTEs (Step 5a: internal 27, Codex 2; Step 7a: internal 3, Codex 2); 28 by S148's heading-only count. **Followed up 25, left open 9, hidden 0.** The first sprint where the split is reconstructable: the log recorded each NOTE at its merge (checklist item 10), except two. Left open: 5 recorded as open or accepted; 2 awaiting C-5 (GitHub's reading of `dependabot.yml`, raised by both lenses); 2 not carried into the log.<br>– **M5: 0** "Not built" items overruled. Review findings of missing machinery on 14900 and 14901 are recorded as tracing "to the never-extras column", that is, to machinery the plan named as required. The records do not say whether the block caused them, so the count traced to the block is not reconstructable. 14903's traces to the written check's template.<br>– **M6:** 23 `shortcut(<tag>)` comments under 16 tags, unchanged across the sprint; no `shortcut(pending)`; one shortcut reported but not marked, because no `.cs` changed (14903: login tokens are still issued by the legacy handler, a "revisit before production" line). **Check-5 false positives: 0.**<br>• **Where the catches landed.** The Orchestrator's own text drew Step 0b cycle 4's warning (a `git grep -x` switch that does not exist), all three Step 7a warnings, and TASK-14920 R-5 (the briefs dictated an "Opus 5.5" commit trailer to Sonnet and Haiku agents). The plan's Step 7a Codex command could not run under Codex's sandbox. Implementer misses were caught at Step 5a: one agent skipped release notes its brief named (14906; Fable read them), and one comment reported a CI run before it happened (14915; 5α failed it). CI's one catch predates the sprint.<br>• **Session events, none of which lost work:** no usage limit, rate limit or API error in any transcript; on 2026-11-29, local vitest runs (TASK-14920) and a build (W3) overlapped and were stopped for low memory, each re-run alone; the session sat idle from the evening of 2026-11-27 until the owner answered OR-F6 at 11-29 11:30Z.<br>• **Housekeeping found by this row:** (1) this register's `anchor-sprint` stayed at 147 through S148's row; (2) the sprint log's M4 entries miss two `(unproven)` NOTEs, and TASK-14915's entry has no M4 line; (3) three M6 lines record items that are not shortcuts.<br>**Signals 1–4:** (1) no post-close defect; (2) no checkpoint needed more than two runs; (3) no reviewer refusal and no guard block of any kind; (4) every tier ran the newest id of its family (`docs/WORKFLOW.md:446-447`) |
```

---

## Part B — every number, and how it was produced

**In plain words.** Two independent records say which agents ran. The *transcripts* are what actually ran: one file
per agent. The *log* is what the routing guard saw: one line per launch it checked. If the guard runs every time, the
two agree. In S149 they agree exactly, and a third record, the seat's own Agent calls, agrees with both.

All scripts are in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\a53199d4-d7a2-4817-b112-717c0da76e21\scratchpad\c5-row\`.
They stream each transcript line by line. Their outputs (`agents-out.json`, `session-out.json`, `session-summary.txt`)
are in the same folder.

### B1. Which sessions and transcripts are in the window

- **Session files.** Only `a53199d4-….jsonl` was written in the window (last write 2026-11-30 13:52 +01:00). The others
  were last written before it opened: `af6dbb52` 2026-11-10 09:00 +01:00, `0175149f` 2026-11-18 10:01, `389c418e`
  2026-11-25 10:28. No subagent file under `0175149f\` or `389c418e\` is newer than 2026-11-26 12:00 (`find -newermt`).
- **Subagent transcripts.** `agents.js` scanned every `agent-*.jsonl` modified after the window opened: 62 files. 61 have
  their first timestamp in the window (2026-11-26T22:50:23.529Z → 2026-11-30T10:09:48.390Z). The 62nd is this drafting
  spawn (`agent-abd9bb238a7e42765`, 12:52:25Z), outside.
- **Client version.** `"version":"2.1.332"` on every in-window entry of the session (200 on 11-26, 2,004 on 11-27, 1,291 on
  11-29, 1,032 on 11-30; none on 11-28) and in all 61 subagent transcripts (`session.js`, `versions.js`).

### B2. Log versus transcripts, by role

| Role | Log `ALLOW` (lines 1286–1346) | Transcripts | Resolved id (assistant messages) | Gap |
|---|---|---|---|---|
| `reviewer` | 23 | 23 | `claude-fable-5-2` | — |
| `constraint-validator` | 16 | 16 | `claude-sonnet-5-5` | — |
| `test-qa` | 6 | 6 | `claude-sonnet-5-5` | — |
| `ux` | 5 | 5 | `claude-sonnet-5-5` | — |
| `backend-infrastructure` | 4 | 4 | `claude-opus-5-5` | — |
| `security` | 3 | 3 | `claude-sonnet-5-5` | — |
| `planner` | 2 | 2 | `claude-opus-5-5` | — |
| `sweep` | 2 | 2 | `claude-haiku-5-5` | — |
| **Total** | **61 + 0 `BLOCK`** | **61** | each transcript resolved to exactly one id | **"log ALLOW 61 / transcripts 61"** |

- Every log line in the window reads `inherit` (no per-spawn model). The window's 62 lines are 61 `spawn | … | ALLOW`
  and 1 `close | S149 | claude-fable-5-2 | PASS`. No `BLOCK` and no `S99` seam-test line (`match.js`; `sed -n
  '1286,1347p' … | grep -c 'S99\|BLOCK'` → 0).
- **Three-way match** (`match.js`): the seat made 61 Agent calls in the window (`session.js`). Each transcript's
  `meta.json` `toolUseId` equals one of them, and every call has a transcript. Paired in time order, log line *i* and
  call *i* agree role for role (61 of 61). Each transcript's first entry falls 0.1–1.6 s after its log line (median
  0.7 s).
- **Each `meta.json`:** `finished: true` on all 61; `spawnDepth: 1` on all 61 (none launched by an agent); no `isFork`.
  The `model` field equals the resolved id in every case.
- **All 61 Agent calls returned** "Async agent launched successfully", none with `is_error` (`results.js`). None carried a
  `model` parameter. Nine carried `isolation: worktree` (the implementers of 14900–14908).
- **Resumes** (`sendmsg.js`): 29 `SendMessage` calls. 7 resumed a `reviewer` for a further cycle (Step 0b cycles 2–5 on
  `a77dee9b29fe5b81d`; TASK-14901 cycles 2–3 on `a6e58b2744ec92c21`; TASK-14900 cycle 2 on `ae75e94ee0fd38f3a`). 2
  resumed the `planner` for drafts 2 and 3. 1 resumed TASK-14901's security consult. 19 went to implementers (fix-ups,
  STOP rulings). A resume writes into the existing transcript and adds no log line; the resumed reviewers' transcripts
  hold only `claude-fable-5-2` messages.
- **Not an agent:** one `TaskStop` (2026-11-30T08:14:02Z) stopped a backgrounded shell command (`br9ir8mls`), not an agent.
- **The seat's messages:** 2,010 assistant entries in the window, all `claude-opus-5-5`; no `<synthetic>` and no API-error
  entry. The 61 transcripts hold no API-error entry either.

### B3. The guards

| Guard | Runs in the window | Timed out at 60 s | Failed to start | Other records |
|---|---|---|---|---|
| **Routing guard** (before each Agent call; **fails closed**, `.claude/settings.json:14`) | **61** (each wrote its `ALLOW` line) | **0** | **0** | No hook record of any kind on an Agent call, so no failure and no block. Agent call → log line (`match.js`, `queued.js`): raw median 3.2 s, 90 % within 7.2 s, max 68.3 s; 5 over 10 s. Two of those were the second tool call in their assistant message and waited for the first, a Bash command, to finish: `toolu_01HrFDDqDpCsdoCbVpbGkFGm` (2026-11-27T16:34:05.756Z, behind `toolu_01N5cVHzMxUjWVKrqKkW43gB`, result 16:34:41.226Z) and `toolu_01JK9uebvvC6t7pPC2iTZtXc` (2026-11-29T12:37:52.743Z, behind `toolu_01QfGYvwHBnY9GeMmm6dHSSZ`, result 12:38:56.509Z). Timed from that result: median 3.1 s, 90 % within 6.8 s, max 12.5 s, 3 over 10 s. These are upper bounds on the guard's own time. |
| **Close guard** (before each Bash or PowerShell command; fail-open) | **about 2,287** (unique tool calls: the seat 653 Bash + 25 PowerShell; agents 1,556 Bash + 53 PowerShell) | **0** | **0** | **8** `hook_success` records, each written only because PowerShell printed its start-up error (`InitializeDefaultDrives … failed`): the seat 3 (3.8 s at 2026-11-27T12:08Z; 14.6 s at 11-29T14:05Z; 7.1 s at 11-30T08:35Z, on PowerShell), agents 5 (10.7 s, a `reviewer`, 11-27T15:50Z; 24.2 s and 15.6 s, 14905's implementer and 14904-T, both 11-29T12:14:17Z; 11.8 s and 15.9 s, 14909's implementer and the 14920 reviewer, both 11-29T15:56Z). 6 of 8 over 10 s; slowest 24.2 s. |

- Not in the denominator: 27 `Monitor` calls (the close guard's matcher is `Bash|PowerShell`, `.claude/settings.json:20`)
  and 1 call to a tool named `bash` in lower case (an `echo`, not a shell tool).
- The two pairs of slow starts at 12:14:17Z and 15:56:15–17Z each fell on two agents at the same second, the same
  clustering under load S148 saw.
- `hooks.js` lists every record. The whole `a53199d4` session file holds 3 hook records, all three in the window, and
  0 `hook_cancelled`, `hook_non_blocking_error`, `hook_blocking_error` or `hook_error`.

### B4. The close guard on the close commit

- The log's S149 `close` lines: exactly one, line 1347, `2026-11-30T12:42:48Z | close | S149 | claude-fable-5-2 | PASS |
  step-7a reviewer artifact on the floor model`.
- The close commit's own Bash call: `toolu_01Prc2z9iJzJh8c85fWperz8`, called 2026-11-30T12:42:44.738Z (`git add
  ROADMAP.md … docs/sprints/SPRINT-149.md && git commit -m "S149 sprint close — …"`); the guard's line at 12:42:48Z;
  the result at 12:42:54.803Z, `is_error: false`; the commit's own time 12:42:54Z; parent `6fbfa02c` (K). No hook record
  carries that `toolUseID`. It is the only call in the window whose command holds "sprint close", "S149" and
  `git commit`.
- No waiver file for S149 exists in `.claude/reviews/` (`ls | grep -i WAIVED` lists none for S149).

### B5. Review counts

**Artifacts.** 171 files in `.claude/reviews/` have `149` in their name.
- **Codex runs:** the `*codex*` names, with `.exit`, `.log`, `.raw.md` and `.md` stripped, give 20 distinct runs. One is
  the blocked first Step 7a attempt (`SPRINT-149-step7a-codex-attempt1-blocked`), not counted. That leaves 19:
  refinement 1, Step 0b 5 (c1–c5), Step 5a 12 (14900 ×2, 14901 ×3, 14903 ×3, 14904, 14905, 14907, W3 stack), Step 7a 1.
- **Internal review files:** 30 (`S149-*reviewer*.md` and `SPRINT-149-step7a-reviewer.md`): refinement 1, Step 0b 5,
  Step 5a 23, Step 7a 1. 29 carry `reviewed-by-model: claude-fable-5-2`. The 30th, `S149-W3-stack-5a-reviewer-c1.md`,
  has no model line; the Orchestrator's save note says so (`:133-135`); its transcript `agent-a69d815c57df1625f`
  resolved to `claude-fable-5-2` only.
- **Rulings files:** 18, all signed "Orchestrator": 15 Step-5a rulings, 2 STOP rulings (14905, 14905-T), 1 Step 7a.

**Chains (M1).** One lens on one scope, fix-up re-reviews included. No stack's cycle 1 was split this sprint, so no
convention was needed. Taken from the sprint log's per-task M1 entries and checked against the artifact names.

| Chain | Internal cycles | Internal c1 B/W/N | Codex cycles | Codex c1 B/W/N | Log lines |
|---|---|---|---|---|---|
| 14900 | 2 | 1/1/4 | 2 | 0/2/0 | `SPRINT-149.md:248-259` |
| 14901 | 3 | 0/4/4 | 3 | 1/4/0 | `:329-349` |
| 14902 | 1 | 0/0/4 | — | — | `:382`, `:401-403` |
| 14903 + 14903-T ("wave 1") | 3 | 1/0/5 | 3 | 1/0/1 | `:540-547` |
| 14912 | 1 | 0/2/6 | — | — | `:649-651` |
| 14913 | 3 | 0/1/4 | — | — | `:708-710` |
| 14914 | 2 | 1/0/4 | — | — | `:744-746` |
| 14904 + 14904-T | 1 | 0/1/4 | 1 | 0/0/2 | `:811-814` |
| 14905 + 14905-T | 1 | 0/1/4 | 1 | 0/0/1 | `:880-884` |
| 14906 | 1 | 0/1/5 | — | — | `:927-929` |
| 14907 | 1 | 0/0/5 | 1 | 0/0/3 | `:972-975` |
| 14915 | 1 | 0/1/4 | — | — | `:1019-1021` |
| 14920 | 2 | 0/1/4 | — | — | `:1189-1191` |
| W3 stack (14908 + 14909) | 1 | 0/1/7 | 1 | 0/0/3 | `:1309-1313` |
| **Total** | **23 over 14 chains (1.64)** | **3/14/64** | **12 over 7 chains (1.71)** | **2/6/10** | |

- Internal cycles per chain: 1 × 8, 2 × 3 (14900, 14914, 14920), 3 × 3 (14901, the 14903 stack, 14913). Codex: 1 × 4,
  2 × 1 (14900), 3 × 2 (14901, the 14903 stack). No Codex chain on 14902, 14906 or the W4 tasks (`:382`, `:912`, `:601`).
- B/W/N are the log's, as the register's rule requires. Spot-checked with S148's heading counter
  (`model-routing-register` S148 draft, B5 step 9) on six files; all six match: 14913 c1 0/1/4, 14914 c1 1/0/4, 14903
  c1 1/0/5, 14903 Codex c1 1/0/1, W3 c1 0/1/7, 14901 Codex c1 1/4/0.
- Step 7a (`:1591`): Codex 1 cycle, 0/0/2; Fable 1 cycle, 0/3/5 (heading list, `SPRINT-149-step7a-reviewer.md:27-105`).

**`(unproven)` NOTEs (M4).** Counted as every finding in a Step-5a or Step-7a artifact that carries an `(unproven)`
mark, in its heading or in its concrete-case line, as the sprint log's M4 entries do. Removed as repeats or non-findings:
closure-table rows (14903 c3 `:13`, 14913 c3 `:36`, 14914 c2 `:34`), a summary sentence (14901 c2 `:28`), a mention of a
deleted sentence (14920 c2 `:21`), lines *about* NOTEs (Step 7a W-3 and N-2), and the `.raw.md` copies of files that
also exist as `.md`. The W3 Codex run exists only as `.raw.md`.

| # | Chain, lens, cycle | The NOTE, in short | Disposition (source) | Class |
|---|---|---|---|---|
| 1 | 14900 Fable c1 N2 | the null lines depend on runtime reflection | settled, green through CI-W3 (`:264-267`) | followed up |
| 2 | 14900 Fable c2 | a frozen file could fail to compile | settled, 0 errors, no warning in a frozen file (`:268-270`) | followed up |
| 3 | 14901 Fable c1 N7 | L-9a catches only one exception type | closed by R-9 (`:360`) | followed up |
| 4 | 14901 Fable c2 N2 | BCrypt 4.2.0 keeps cost 11 | settled by TASK-14907 (`:361`) | followed up |
| 5 | 14901 Fable c2 N3 | three facts mint expired tokens through the library | closed by R2-3 (`:362`) | followed up |
| 6 | 14902 Fable c1 N2 | the gates check as much as before | closed at CI-W0 (`:406`, `:445-458`) | followed up |
| 7 | 14902 Fable c1 N3 | the Claude workflows are not exercised by a push | closed with a residual (`:413`, `:460-464`) | followed up |
| 8 | 14903 Fable c1 | a control character in the echoed issuer could turn a 401 into a 500 on Kestrel | open, SEC-074 (`:551`) | left open |
| 9 | 14903 Fable c1 | the browser reads the issued payload, unpinned | closed by R-4 (`:550`) | followed up |
| 10 | 14903 Fable c2 N2 | the header compared after parsing | closed by R2-5 (`:552`) | followed up |
| 11 | 14904 Fable c1 | the command-span filter has no pin | accepted residual (`:818`) | left open |
| 12 | 14904 Fable c1 | GSS probing cost | closed at CI-W2 (`:819`, `:1092`) | followed up |
| 13 | 14905 Fable c1 | a later naming policy would make the filter skip members | open, recorded for PAT-012 (`:887`) | left open |
| 14 | 14906 Fable c1 | IPv6 host ports | closed at CI-W2 (`:932`, `:1080`) | followed up |
| 15 | 14912 Fable c1 N-1 | Vitest 5's `clearMocks` default | closed, none found (`:654`) | followed up |
| 16 | 14913 Fable c1 | the test comment presents a React 18 measurement as version-free | proven, QUAL-285 (`:713`) | followed up |
| 17 | 14913 Fable c1 | the vitest wall-time rise | closed at CI-W4, no slowdown (`:714`, `:1133`) | followed up |
| 18 | 14913 Fable c2 | the fix may have no discriminating pin | proven none, QUAL-285 (`:715`) | followed up |
| 19 | 14913 Fable c3 | "cannot occur" is wider than what was measured | open, QUAL-285 says so (`:716`) | left open |
| 20 | 14913 Fable c3 | the React 18.3 history paragraph | **not in the log**; the reviewer: "Fix: None needed for S149" (`S149-TASK-14913-5a-reviewer-c3.md:50-56`) | left open |
| 21 | 14914 Fable c1 | login → shell on the real app | closed at CI-W4 (`:749`, `:1138`) | followed up |
| 22 | 14915 Fable c1 | the exact figure of 77 modules | **not in the log** (`S149-TASK-14915-5a-reviewer-c1.md:33`); R-2 attributes the 376 modules to 14914 but does not settle the 77 | left open |
| 23 | 14920 Fable c1 | the pins' trigger is not the user's path | settled by the one-click RED (`:1193`) | followed up |
| 24 | 14920 Fable c1 | the act warning is new noise | disproved, zero warnings (`:1193`) | followed up |
| 25 | W3 Fable c1 | CI cannot show container health | settled at CI-W3 D-5 (`:1316`, `:1366-1375`) | followed up |
| 26 | W3 Fable c1 | time zone and ICU data in the image | settled at CI-W3 D-5; ICU residual recorded at 7a N-3 (`:1375-1377`) | followed up |
| 27 | W3 Fable c1 | a transitive advisory could fail the build | closed at CI-W3 B-2 (`:1349`) | followed up |
| 28 | 14904 Codex c1 | port-5432 reachability | open, the failure is loud (`:817`) | left open |
| 29 | W3 Codex c1 | Linux and API parity CI-pending | settled at the W3 GATE and CI-W3 (`:1317`) | followed up |
| 30 | 7a Fable N-1 | C-2's Regression unfinished | settled, read by name (`:1585`) | followed up |
| 31 | 7a Fable N-3 | ICU on the images overstated | reworded, residual recorded (`:1587`) | followed up |
| 32 | 7a Fable N-5 | GitHub's acceptance of `dependabot.yml` | read at C-5 (`:1589`) | left open (C-5) |
| 33 | 7a Codex N1 | merged integration evidence pending | settled by C-2 (`:1585`) | followed up |
| 34 | 7a Codex N2 | GitHub acceptance pending | read at C-5 (`:1589`) | left open (C-5) |

- **Totals:** 34; followed up 25; left open 9. **Hidden = 0:** no open NOTE turned into a defect by C-5. The sprint's
  other finds were checked against the earlier NOTEs. CI-W4's stepper defect has no earlier NOTE: the W4 reviews before
  CI-W4 mention `TeamOversigt` once, about a ref callback (`S149-TASK-14913-5a-reviewer-c1.md:68`). The W4 GATE's npm
  advisories were a measured count in TASK-14912's record (`:620-625`), not a NOTE.
- **S148's heading-only method** (a heading line carrying the marker) gives 28: Step 5a internal 21, Codex 2; Step 7a 5.
  It drops #8, #13, #15, #21, #22 and #25, whose marker sits in a body line.

**M5.** 0 "Not built" items overruled (every task's M5 line). Findings of missing machinery: 14900 "two … trace to the
never-extras column" (`:272`); 14901 "several … trace to the never-extras column" (`:371`); 14903 "the header channel …
P-4's template had no line" (`:557`). Neither 14900's nor 14901's report cites the block for an omission (their "Not
built" sections, `S149-TASK-14900-report.md:47-51`, `S149-TASK-14901-report.md:42-46`).

**M6.** `git grep` with S148's commands (S148 draft, B5 step 10) at `d092595f` and at `853012af`: 23 comments, 16 tags,
0 `shortcut(pending)` at both. The docs job at C-2 reads "shortcut registry (23, all registered)" (`:1558`). O-7: "No
accepted suppression or shortcut" (`:1515`). The unmarked shortcut: `:556`.

### B6. CI runs

Taken from the sprint log only (handoff `:80`; sections `:431-458`, `:573-589`, `:1025-1031`, `:1048-1113`,
`:1115-1149`, `:1208-1232`, `:1338-1381`, `:1538-1562`). Not counted: S148's C-5 run `45815604149` on `d092595f`
(`:9`), which belongs to S148's C-5. The close push's run `46421335263` was still running at drafting.

### B7. The commands

Run from Git Bash. The scripts read and write in their own folder, so run them in a subshell there.

```bash
S=/c/Users/b200895/AppData/Local/Temp/claude/8450206f0fca5a30/a53199d4-d7a2-4817-b112-717c0da76e21/scratchpad/c5-row
P=~/.claude/projects/C--Users-b200895-source-repos-StatsTid
J=$P/a53199d4-d7a2-4817-b112-717c0da76e21.jsonl
R=/c/Users/b200895/source/repos/StatsTid
L=$R/.claude/telemetry/model-routing.log

# 1. Which session files and subagent folders were written in the window
ls -la --time-style=full-iso $P/*.jsonl
find $P/0175149f-*/ $P/389c418e-*/ -newermt '2026-11-26 12:00'                    # nothing

# 2. The transcripts: role, resolved ids, finished, depth, tools, hook records (61 in window)
( cd $S && node agents.js agents-out.json )
# 3. The seat: versions, models, Agent calls and results, shell counts, hooks, the close call
( cd $S && node session.js "$J" session-out.json > session-summary.txt )
# 4. Log lines 1286..1347 against the calls and the transcripts; the guard intervals
( cd $S && node match.js && node queued.js "$J" )
# 5. Every hook record; every Agent result; resumes and owner questions; client versions
( cd $S && node hooks.js && node results.js && node sendmsg.js "$J" && node versions.js )
sed -n '1286,1347p' $L | grep -c 'S99\|BLOCK'                                       # 0

# 6. Review artifacts
cd $R/.claude/reviews
ls | grep 149 | grep -i codex | sed -E 's/\.(exit|log|raw\.md|md)$//' | sort -u | sed -E 's/-c[0-9]$//' | sort | uniq -c
ls | grep -E '(S149-.*reviewer.*\.md|SPRINT-149-step7a-reviewer\.md)$' | wc -l      # 30
grep -h -m1 -o 'reviewed-by[a-z-]*: *[`]*claude-[a-z0-9-]*' $(ls | grep -E '(S149-.*reviewer.*\.md|SPRINT-149-step7a-reviewer\.md)$') | sed 's/.*: *//' | sort | uniq -c   # 29 fable-5-2
grep -n -i 'unproven' $(ls | grep -E '^(S149-.*-5a-(reviewer|codex).*\.md|SPRINT-149-step7a-(reviewer|codex)\.md)$')   # then dedupe by hand
ls | grep 149 | grep -i rulings | wc -l                                              # 18

# 7. Shortcuts at the window's start and at the close
for c in d092595f 853012af; do
  git -C $R grep -n -i -E '(//|#|--|/\*|^\s*\*)\s*shortcut\s*[:(]' $c -- src docker frontend tests tools ':!tools/check_docs.py' | wc -l
  git -C $R grep -h -o -i -E 'shortcut\((QUAL|SEC|F)[A-Z0-9-]*\)' $c -- src docker frontend tests tools ':!tools/check_docs.py' | sort -u | wc -l
done                                                                                 # 23 and 16, both

# 8. The register's anchor, then and now
git -C $R show 853012af:docs/operations/model-routing-register.md | sed -n '3p'      # anchor-sprint: 147
git -C $R log --format='%h %ad' --date=short -S'anchor-sprint: 147' -- docs/operations/model-routing-register.md   # 446ec114 (S147 C-5)
```

*Tokens by model* (measured, not for the row, since the register asks only on demand): the seat 3,069,359 output tokens,
all Opus 5.5; the agents Opus 1,945,612, Fable 1,289,335, Sonnet 1,066,210, Haiku 133,079 (`session.js`, `agents.js`).

---

## Part C — housekeeping found in the docs (for the Orchestrator; nothing fixed here)

1. **The register's `anchor-sprint` skipped a sprint.** `docs/operations/model-routing-register.md:3` reads
   `<!-- anchor-sprint: 147 -->`. It was set at S147's C-5 (`446ec114`). S148's C-5 (`d092595f`) added the S148 row at
   `:129` but did not move the marker (that commit adds one line to the file). With this row it moves to 149.
2. **Two `(unproven)` NOTEs are missing from the sprint log's M4 entries** (checklist item 10, `PLAN-s149.md:541-543`).
   - TASK-14913 cycle 3, the React 18.3 history-paragraph NOTE (`S149-TASK-14913-5a-reviewer-c3.md:50-56`). The log's
     14913 M4 (`SPRINT-149.md:712-716`) lists four NOTEs, not five.
   - TASK-14915 cycle 1, "(unproven) the exact figure of 77" (`S149-TASK-14915-5a-reviewer-c1.md:33`). TASK-14915's
     entry (`SPRINT-149.md:997-1023`) has no M4 line at all.
   - Neither affects a result. Both reviewers said no fix was needed.
3. **Three M6 lines record items that are not shortcuts.** M6 is "shortcuts registered and any check-5 false positive"
   (`model-routing-register.md:82`). These three are real observations about brief accuracy and agent diligence, filed
   under M6: `SPRINT-149.md:934` (14906's agent skipped release notes), `:1197` (14920's dictated commit trailer),
   `:1254` (14908's sweep named its own model). The row reports them under "Where the catches landed" instead.
4. **A count that differs by method, probably not a change:** `SPRINT-149.md:14` (Step 0a) says "24 comments under 16
   tags". The docs job at C-2 (`:1558`) and S148's command give 23 at `d092595f` and at the close.
5. **Recorded, not an error:** `S149-W3-stack-5a-reviewer-c1.md` has no `reviewed-by-model:` line. Its save note
   (`:133-135`) says so, and the transcript (`agent-a69d815c57df1625f`) shows `claude-fable-5-2`. Noted so a later
   reader does not take it for a below-floor review.

---

## Part D — what could not be established, and why

1. **The routing guard's own run time.** Only the interval from the Agent call to the log line can be measured. It
   includes any wait before the guard starts, so it is an upper bound (B3).
2. **The close guard's run time for runs that printed nothing** (about 2,279 of about 2,287). Claude Code records a
   hook's duration only when the hook fails, times out or prints something.
3. **M5 traced to the block.** The log traces 14900's and 14901's missing-machinery findings "to the never-extras
   column" and stops there. Whether the block, the brief or the implementer caused them is not recorded. So the row says
   "not reconstructable", not 0 ("Needs a ruling", item 2).
4. **The close push's CI result:** run `46421335263` was still running. The row carries ‹close run›.

---

## Notes for the Orchestrator (not for the register)

### Brief contradictions

1. **"The `anchor-sprint` marker at `:3` moves to 149."** True as an instruction, but the marker reads **147**, not 148
   (`docs/operations/model-routing-register.md:3`; set at `446ec114`, untouched by `d092595f`). Part C, item 1.
2. **"The sprint log (per-task M1/M2/M4/M5/M6 entries)."** TASK-14915's entry has no M4 line, and two `(unproven)`
   NOTEs are not carried into any M4 entry (Part C, item 2). M4 above counts them from the artifacts.
3. **"Your report: `.claude/reviews/S149-C5-routing-row-draft-report.md`."** That path is outside the planner's declared
   write scope (`.claude/refinements/**` and `.claude/plans/**` only). The report is at
   `.claude/plans/s149/C5-routing-row-draft-report.md` instead; move it if the archive needs it under `.claude/reviews/`.

Every other factual claim in the brief matched the records: the window's two commits and their times, the synthetic
`ALLOW` at 11:57:03Z (line 1285), the close line at 12:42:48Z (line 1347), the three older sessions last written before
the window, the CI run ids and outcomes, the Step 7a verdicts and counts, and the plan's line references (`:541`,
`:736`, `:898-912`).

### Needs a ruling

1. **Was the seat's judgment within the plan's routing?** No `adjudicator` ran. The plan sends "a requirement,
   invariant or ruling question" to it, and keeps factual findings for the Orchestrator (`PLAN-s149.md:507-509`). Two
   seat rulings widened what "nothing changed" allows: TASK-14903 R-1 (a second known behaviour change, "final + 2") and
   TASK-14905 AL-2 (an allow-list entry, "final + 3").
   - *(a) Within the plan.* Both are factual readings of library behaviour, each re-reviewed on Fable at the next cycle
     and at Step 7a. The row stays as drafted.
   - *(b) A disclosed deviation*, the way S141–S143's rows recorded rulings proposed off the floor. The row would say
     so in its Orchestrator column.
   - **Lean: (b) for R-1, (a) for AL-2.** R-1 added a user-observable change to the requirement's list of named
     changes, which reads as a requirement question. AL-2 widened only a comparison tool, for a value no consumer reads.
     The row as drafted states the facts without choosing.
2. **How should M5 read "traces to the never-extras column"?**
   - *(a) Count them as traced to the block.* The plan named the never-extras column as M5's reference
     (`PLAN-s149.md:906-907`). M5 becomes at least 4 (14900's two, and at least the two kinds 14901's entry names), but 14901's "several" is not an exact count.
   - *(b) Count 0.* The brief named the machinery, so the miss was the implementer's, not the block's.
   - *(c) Not reconstructable*, as drafted.
   - **Lean: (c) for S149, plus a one-line rule for S150:** each M5 line names its cause as block, brief or
     implementer.
3. **M4's method from here on.** The row gives 34 (every `(unproven)` mark, as the log's M4 entries count) and 28
   (S148's heading-only method). **Lean:** 34 as the primary figure from S149 on, since checklist item 10 now records
   the NOTEs that way, with the heading-only figure kept beside it for the three-sprint read against S148's 120.

---

## Revision history

| Draft | Date | By | Change |
|---|---|---|---|
| 1 | 2026-11-30 | `planner` (Opus 5.5) | First draft: the S149 register row; the reconciliation "log ALLOW 61 / transcripts 61", one to one, checked three ways; the guards (routing guard failing closed: 61 checked, 0 refused; close guard: 0 timeouts in about 2,287 commands); the close commit's own call; M1–M6 with the full M4 disposition table; Part C housekeeping (5 items); 3 questions for the Orchestrator. |

# S150 C-5 — the model-routing register's S150 row (DRAFT 1)

| | |
|---|---|
| **Status** | DRAFT 1, for the Orchestrator to apply (`docs/**` is Orchestrator-only). Nothing here is decided. Three placeholders stay for C-5: ‹close run›, ‹M3 at C-5› and ‹owner decision›. |
| **Drafted by** | `planner` (Opus 5.5), 2026-12-20, after the close |
| **Base** | the close commit `74087931` (2026-12-20T13:29:17Z), a documents-only child of K `bfd90fc4` |
| **Window counted** | S149's C-5 commit `5b557e1e` (2026-11-30T15:24:06Z) → the close commit `74087931` (2026-12-20T13:29:17Z). Outside it: log line 1348 (2026-11-30T12:52:25Z, S149's C-5 row drafter) and log line 1709 (2026-12-20T13:33:33Z, this drafting spawn, `agent-ac6a9947d657bfa0d`). S149's C-5 CI run `46449914141` belongs to S149's C-5, as in S149's own row. |
| **Sources** | the five session transcripts `a53199d4`, `c5c4630d`, `b452433a`, `3cfa3b9b`, `6a9c90d7` (`….jsonl`) and their `subagents\` folders under `~/.claude/projects/C--Users-b200895-source-repos-StatsTid/`; `.claude/telemetry/model-routing.log` lines 1349–1708; `docs/sprints/SPRINT-150.md` (header `:5-16`, R-5a-138 `:5827-5835`, C-1 `:9697-9753`, close `:9789-10101`); `docs/sprints/INDEX.md:119`; `.claude/plans/PLAN-s150.md:468-470`, `:1181-1206`; the trial census `.claude/plans/s150/reports/S150-trial-census-5a.md` with `m2.txt`, `unp_all.txt`, `unp_starts.txt`; `.claude/plans/s150/reports/S149-M5-trace.md`; the 508 files in `.claude/reviews/` with `150` in their name, including `S150-O11-adjudication.md`; `.claude/plans/s150/rulings/` (163 files); `ROADMAP.md:869-890`; `docs/operations/model-routing-register.md:1-130`; `.claude/settings.json:7-26`; `docs/WORKFLOW.md:469-470` |

**In one paragraph, for the owner.** S150 was the largest sprint so far. It built the first stage of the new
monthly overtime-and-flex model, over three weeks and five work sessions, with 358 agents launched. For the routing it
was clean. Every agent ran on the model its role calls for, with one honest exception. On 3 December Sonnet, the
cheapest model, the one the test, screen and check agents use, hit its weekly limit. When work resumed on 7 December the
Orchestrator ran seven of those jobs on Opus, the stronger implementation model, until Sonnet's reset the next day, and
labelled each one. The routing guard is the script that checks every launch before it starts. It checked all 359
attempts and refused one, correctly: a general-purpose agent launched without saying which model to use. It was
re-launched 19 seconds later on Sonnet. No launch was lost to a fault in the guard. All judgment ran on Fable 5.2 with no
stand-in. Requirement questions went back to the `adjudicator`, the Fable agent that rules them, which closes S149's
gap. The close passed the guard on the review model, with no exception and no waiver. **The Ponytail trial ends here.**
It tested, over three sprints, leaner instructions for implementers and the review rule "no concrete case, no blocker".
Review rounds per task rose a little but stayed inside the rule's tolerance. No parked review note hid a defect. No piece
of required work was found missing because of the leaner instructions. By the trial's own rule, every part reads KEEP,
provided no defects turn up after the close. Whether to keep or revert is your decision, at this step.

---

## Part A — the register row

*One table line, to go after the S149 row (`docs/operations/model-routing-register.md:130`). Copy the fenced line
exactly. Three placeholders are for the Orchestrator at C-5: ‹close run› (run `50631446374` was still running at
drafting), ‹M3 at C-5› and ‹owner decision›. The `anchor-sprint` marker at `:3` moves from 149 to 150 with it.*

```markdown
| **S150 (twelfth live run — the largest sprint so far, the third and last measured sprint of the Ponytail trial, and the first time Opus stood in for a cheaper tier: seven Sonnet-role launches ran on Opus while Sonnet was at its weekly limit; the routing guard checked all 359 launches and refused one by its rule, and the close passed on the floor model with no exception and no waiver)** | **Opus 5.5 seat throughout**, never switched (the 2026-09-29 ruling). Five sessions: `a53199d4`, carried over from S149's close; `c5c4630d` from 2026-12-02, after a forced machine restart; `b452433a` on 12-10; `3cfa3b9b` from 12-11, after a second restart; `6a9c90d7` from 12-18, after the VM upgrade. Client 2.1.332, 2.1.334, 2.1.337, 2.1.341 and 2.1.352 in turn, the same in every agent transcript of each session. All 10,384 seat assistant entries in the window are `claude-opus-5-5`, plus 6 synthetic error entries.<br>**Judgment: Fable 5.2 throughout, no stand-in:** the refinement (3 cycles), Step 0b (4 cycles), all 122 Step-5a internal cycles (114 spawns, 8 resumes), two checks of the mutation-run partitions, and Step 7a (1 cycle).<br>**Requirement questions went to the `adjudicator` again** (S149 C-5 ruling 1, `SPRINT-150.md:11`): 22 spawns. 20 were on S150's work: the refinement 3, Step 0b 3, TASK-15003's Step 5a 3, ten sets of brief questions, and O-11. 2 were on out-of-sprint lens refinements. The Orchestrator's own rulings are in `.claude/plans/s150/rulings/`: 53 Step-5a rulings and 96 dispatch rulings.<br>**The close** passed the guard on the floor model: one `close` line for S150, on `claude-fable-5-2`, PASS (2026-12-20T13:29:12Z, log line 1708), five seconds before the close commit `74087931`. That commit's Bash call carries no hook record of any kind, so no `hook_cancelled` and no `hook_non_blocking_error`. No waiver file exists, and none was needed.<br>**Drafting:** `planner` (Opus 5.5), 19 spawns.<br>**Censuses and traces:** `trace` (Sonnet 5.5), 14 spawns.<br>**External lens:** Codex, 112 runs (refinement 3, Step 0b 4, Step 5a 104, Step 7a 1), plus two runs stopped by Codex's own usage limit and re-run after its reset (not counted) | **358 subagent transcripts** from `5b557e1e` to the close commit, against **358 `ALLOW` spawn lines and 1 `BLOCK`** (log lines 1349–1707). **They reconcile one to one** ("log ALLOW 358 / transcripts 358"): the seat made 359 Agent calls; each of the 358 launched calls has the transcript whose `toolUseId` names it; paired in time order, the 359 calls and the 359 spawn lines agree on role and verdict; each transcript starts 0.1–3.6 s after its line. No gap to explain.<br>**By role:** 129 `reviewer`, 68 `constraint-validator`, 50 `test-qa`, 23 `backend-infrastructure`, 22 `adjudicator`, 19 `planner`, 14 `trace`, 13 `ux`, 8 `rule-engine`, 6 `payroll-integration`, 3 `data-model`, 2 `security`, 1 `general-purpose` (`sonnet`). 8 carried a `model` override: the 7 Opus stand-ins and the re-issued `general-purpose`. None was launched by another agent. Seven belong to two out-of-sprint refinements of new review lenses: Gemini (12-10; 1 `reviewer`, 1 `adjudicator`) and the business analyst (12-14; 4 `reviewer`, 1 `adjudicator`). 133 resumes (`SendMessage`) are not counted; 8 of them were Step-5a review cycles.<br>**Stopped or ended early:** TASK-15011's implementer was cut off by the forced restart (2026-12-02, about 09:46Z; its transcript has no finished mark). Its commit survived, and a second instance rebuilt its report. Two more ended on an API error and were replaced: TASK-15043-T's first `test-qa` (Sonnet's weekly limit) and TASK-15051's first implementer (a request timeout).<br>**Resolved ids, from the transcripts' assistant messages:**<br>• **`claude-fable-5-2` ×151:** 129 `reviewer`, 22 `adjudicator`.<br>• **`claude-opus-5-5` ×63:** 23 `backend-infrastructure`, 19 `planner`, 8 `rule-engine`, 6 `payroll-integration`, and **7 labelled Opus stand-ins for Sonnet roles** (R-5a-138): 3 `test-qa` (TASK-15043-T, 15044-T, 15050-T), 3 `constraint-validator` (the 5α checks of the 15043, 15044 and 15050 stacks) and 1 `ux` (TASK-15052). Log lines 1518, 1520, 1522, 1524, 1528, 1529 and 1533, each `model: opus`, 2026-12-07T12:14Z → 12-08T06:52Z.<br>• **`claude-sonnet-5-5` ×144:** 65 `constraint-validator`, 47 `test-qa`, 14 `trace`, 12 `ux`, 3 `data-model`, 2 `security`, 1 `general-purpose`.<br>No `sweep` ran, so no Haiku.<br>**Guard blocks: 1, not a routing fault.** At 2026-12-15T13:02:35Z (log line 1602) the seat launched a `general-purpose` agent, a read-only census of the CI-M2 mutation set, with no model. The guard's rule is that a generic agent's model must be chosen, not inherited from the seat. It was re-issued 19 s later with `model: sonnet`, allowed (line 1603), and ran on `claude-sonnet-5-5`. No block on a reviewer spawn, and none by the reviewer-brief detector.<br>**Launches refused because the hook itself failed: 0.** **Reviewer refusals: 0** | **5a, cycle 1, summed over chains (M2, descriptive only):**<br>• **Internal (Fable 5.2, 48 chains): 4 B / 86 W / 264 N.** Blockers on 4 chains: 15004 (three Docker facts red because one worklist row carries two triggers), 15062 (the action unreachable in a withheld month), 15073 (a fixture that never reads the override it creates), 15080 (the oracle gave OK24 for two June months that are OK26).<br>• **Codex (41 chains): 7 B / 51 W / 68 N.** Blockers on 6 chains: 15003 (2), 15004, 15011 (a deadlock risk), 15014 (a replace kept today's values), 15043 (stale flex data accepted as a success), 15050 (accepted unpaid leave could still be clipped).<br>• Every chain's last cycle is APPROVED (73) or APPROVED-WITH-WARNINGS (16). Seven chains reached the five-cycle cap; none passed it.<br>**7a (one cycle per lens, on K `bfd90fc4`):** Codex APPROVED 0 B / 0 W / 0 N, a real review this time (full access, 35 commands, 153 source files named); Fable APPROVED-WITH-WARNINGS 0 B / 2 W / 2 N. Both warnings were records (the HR follow-up register's status lines; drafting residue in the close section), absorbed docs-only in the close commit.<br>**Not M1 cells (descriptive):** the refinement, 3 cycles per lens (c1 BLOCKED on both, c2 BLOCKED by Codex, c3 APPROVED-WITH-WARNINGS on both); Step 0b, 4 per lens (c1 BLOCKED on both, c4 APPROVED on both); two Fable checks of the mutation-run partitions | **27 runs listed by id before the close push: 10 checkpoint runs and 17 mutation runs.**<br>• **The 17 mutation runs** were red by design, each PASS on its frozen list: CI-M0 A–C (`46840325896`, `46840345445`, `46840364161`; A with one extra red traced to its own mutation) and CI-M2 A–N, 14 runs `50025102678` … `50025343033` (all 43 mutations proved; nine unpredicted reds, each traced to its run's mutation; run H's flake re-run as job `154371499812`). They were split so no mutation's red could hide another's (R-D87).<br>• **6 checkpoint runs green, or red only by design:** CI-W0 rerun `46840251866`, CI-W1 repeat `46969561638`, CI-W2a `46997992576` (PIN-1 red by design), CI-W2 repeat `49524371895` (PIN-1 red by design), CI-W4 `50523569165` (exactly the four planned reds), C-2 `50618476981` (on K; all seven jobs green, Regression 3536/3536).<br>• **4 checkpoint runs not green as planned, none a product fault:**<br>– CI-W0 `46777311955`: red 1/3090; a new fact's premise was wrong and the product right.<br>– CI-W1 `46936966176`: tests green; the docs job red on two undeclared body-less routes.<br>– CI-W2 `49367114326`: two old tests booked vacation on Ascension Day, which the product now correctly refuses (TASK-15096, 15097).<br>– CI-W3 `50502982939`: green on everything planned, except two stale `Performance/` expectations, read by name at CI-W4 instead of a repeat (R-D115, TASK-15100).<br>No checkpoint needed more than two runs. The plan budgeted eleven runs (`PLAN-s150.md:31`). The close push's run: `50631446374`, ‹close run› | **0** so far (C-5, 2026-12-20); ‹M3 at C-5› | **What this row says about the routing.**<br>• **The routing guard's second sprint failing closed, at six times S149's launches.** It ran on all 359 launches: 358 allowed, 1 refused by its rule, 0 refused because the hook failed, no timeout at 60 s. From an Agent call to its log line took 2.6 s in the middle case and at most 28.6 s (once, 2026-12-03: a slow PowerShell start, 29.6 s in all). The close guard, still fail-open, ran before about 18,200 shell commands (the seat 3,629; agents 14,573): no timeout and no start failure. 43 slow starts are on record, 3.1–27.7 s, 39 of them over 10 s; each was recorded only because PowerShell printed a start-up error. One `hook_cancelled` (2026-12-16T10:51:51Z) was the owner interrupting a command, not a guard fault.<br>• **The first stand-in below the review floor (R-5a-138, the Orchestrator's ruling).** Sonnet hit its weekly limit on 2026-12-03: TASK-15043-T's first agent got HTTP 429 at 12:41:33Z, "resets Dec 8, 12pm". The session then sat idle until the owner's "Resume" on 12-07. The Orchestrator ruled that Opus stands in for the Sonnet roles until the reset. Its grounds: the routing rule's "Opus and cheaper" for implementation, and the owner's Fable stand-in, by analogy, not by an owner ruling. Seven launches and 14 resumes ran on `claude-opus-5-5`, all ended by 12-08T07:45Z, before the reset. Each commit carries an Opus trailer, and every record says "on Opus by R-5a-138". Opus is the stronger tier, so no quality floor moved, and no review was affected. Fable never ran out this sprint.<br>• **Requirement questions went back to the `adjudicator`,** correcting S149's disclosed deviation: 20 adjudications on S150's work, all on Fable 5.2, among them O-11's reading of the trial.<br>• **The Ponytail trial, M1–M6** (third and last measured sprint; final S150 figures). The trial census made at C-1 (`S150-trial-census-5a.md`) needs no additions: it already counts TASK-15074, 15081, 15082, 15093, 15098 and 15100 under stack names, and a recount of the review files agrees.<br>– **M1:** Step 5a internal 48 chains / 122 cycles, mean **2.54**; Codex 41 chains / 104 cycles, mean **2.54** (S149 1.64 and 1.71; S148 2.24 and 2.35; baseline 2.02 and 2.19). Seven chains reached the cap of five (internal 15014, 15015, 15050, 15090; Codex 15014, 15015, 15090). Step 7a one cycle per lens.<br>– **M2:** cycle 1 internal 4/86/264, Codex 7/51/68; a blocker in 4 of 48 internal and 6 of 41 Codex first rounds (S149: 3 of 14 and 2 of 7; S148: 4 of 42 and 14 of 37; baseline: 6 of 55 and 8 of 43). Step 7a cycle 1: Codex 0/0/0, Fable 0/2/2.<br>– **M3:** 0 post-close defects so far, ‹M3 at C-5›; 27 CI runs listed before the close push (descriptive).<br>– **M4:** 245 `(unproven)` marks (Step 5a 244: Codex 87, internal 157; Step 7a 1, Fable's NOTE 1), 204 by the heading-only count; repeats across cycles not fully removed (at least 12). **Hidden: 0:** the NOTEs that proved real were made concrete by evidence the Orchestrator ordered (O-11). The split between followed up and left open is not reconstructable mark by mark: the per-NOTE M4 line at each merge (checklist item 10, `PLAN-s150.md:468-470`) was not kept. O-11 turned every open NOTE that names an invariant into a register entry: QUAL-295 … QUAL-299 and SEC-076, all Low, and dated notes on QUAL-238 and QUAL-234; Step 7a's NOTE 1 added a second note on QUAL-234.<br>– **M5: 0** (O-11 ruling 4). No "Not built" item was overruled; the one candidate, the TASK-15012 consult's audit link, traces to R-5a-65. **S149's M5 is now 0 too:** the S150 trace found that 14900's gaps trace to the implementer and 14901's to the brief, neither to the block (`S149-M5-trace.md`).<br>– **M6:** 12 new `shortcut(<tag>)` tags (F12–F14, QUAL-BF-012 … 020) and QUAL-BF-001 retired: 27 tags at the close, against 16 tags in 23 comments at the open, and no `shortcut(pending)`. **Check-5 false positives: 0.** Check 5 caught unregistered `shortcut(pending)` comments locally at merges, each re-tagged.<br>• **The trial's reading at C-5, by the rule** (`ROADMAP.md:869-890`; S148–S150 pooled against S145–S147):<br>– **M1, four included cells, none rises:** 5a internal 239/104 = 2.30 against 2.02 (+0.28); 5a Codex 203/85 = 2.39 against 2.19 (+0.20); 7a 3/3 = 1.00 against 5.33 on each lens (−4.33). Every cell has at least 3 chains on both sides. S150 alone is +0.52 internal, but the rule reads pooled means.<br>– **M3:** S148 0, S149 0, S150 ‹M3 at C-5›; it worsens only at a total of 2 or more.<br>– **The review rule:** KEEP if M3 does not worsen; MIXED if it does. REVERT needs a hidden NOTE proved BLOCKER-class, or M1 rising while M3 worsens; neither holds.<br>– **The build block:** KEEP if M3 does not worsen (M5 = 0 in S148, S149 and S150); MIXED if it does. REVERT needs M5 ≥ 2.<br>– **"Not built / not checked":** stays (never empty).<br>– **The shortcuts:** KEEP (used; no false positive).<br>– **M3 is the one open input. The owner's decision at C-5: ‹owner decision›,** with the adjudicator's Q2(b): make the per-NOTE M4 line at each merge a checked item.<br>• **Where the catches landed.** CI caught no product defect: its four unplanned reds were a wrong test premise, a docs gate, two old test dates and two stale timing expectations. Every product blocker was found at Step 5a, and Step 7a found only records. While drafting Step 7a's fix, the `planner` found that the close guard's ledger gate would have refused the close: four earlier sprints' task ids were cited with no disposition (`SPRINT-150.md:10080`).<br>• **Session events, none of which lost committed work:** a forced machine restart (12-02, cutting off TASK-15011's implementer); a lost network (12-03; one `test-qa` paused, then resumed); Sonnet's weekly limit (12-03 → 12-08); request timeouts (12-08: TASK-15051's implementer and the seat three times); a second machine restart (12-10/11); Codex's own usage limit twice (TASK-15031 c1 on 12-03, TASK-15073 c2 on 12-18), each re-run; the login reaching its time limit (12-19 21:19Z, renewed 12-20 11:05Z); low-memory kills of watchers, vitest runs and a mutation queue (12-02 … 12-16); drive C: down to 90 MB free (12-15) and full overnight (12-17); the VM upgrade on 12-18 (2 → 8 vCPU, 8 → 32 GB). The owner's "move slow" (12-16) held until the upgrade.<br>• **Housekeeping found by this row:** (1) `SPRINT-150.md:5827` dates Sonnet's weekly limit 2026-12-07, the day of the ruling; the 429 was 2026-12-03T12:41:33Z. (2) The sprint log has no per-task M4 or M5 lines (checklist item 10). (3) Four Step-5a internal reviews and the W2b adjudication carry no model line; their transcripts show `claude-fable-5-2`. (4) S149's row still reads M5 "not reconstructable", which the S150 trace has settled at 0.<br>**Signals 1–4:** (1) no post-close defect so far (‹M3 at C-5›); (2) no checkpoint needed more than two runs; (3) no reviewer refusal, no block on a reviewer spawn and no detector block; the one block was the generic-agent rule; (4) every tier ran the newest id of its family (`docs/WORKFLOW.md:469-470`); the Opus stand-in is a stronger tier, not an older version |
```

---

## Part B — every number, and how it was produced

**In plain words.** Two independent records say which agents ran. The *transcripts* are what actually ran: one file
per agent. The *log* is what the routing guard saw: one line per launch it checked. If the guard runs every time, the
two agree. In S150 they agree exactly, and a third record, the seat's own Agent calls, agrees with both.

All scripts are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\c5-row\`. They stream each
transcript line by line and are adapted from S149's C-5 scripts. Their outputs (`agents-out.json`,
`agents-summary.txt`, `session-out.json`, `session-summary.txt`, `owner-msgs.txt`, `match-deltas.json`) are in the same
folder.

### B1. Which sessions and transcripts are in the window

- **Session files.** Seven `.jsonl` files sit in the project folder. Five have entries in the window (`session.js`, all
  seven scanned):

  | Session | First → last entry in the window | Entries | Client (entries per day) | Seat assistant entries |
  |---|---|---|---|---|
  | `a53199d4` | 2026-11-30T15:24:15Z → 12-02T09:22:30Z | 4,652 | 2.1.332 (11-30 309; 12-01 2,354; 12-02 1,129) | 1,668 Opus |
  | `c5c4630d` | 12-02T10:03:10Z → 12-08T18:10:49Z | 9,517 | 2.1.334 (12-02 3,288; 12-03 1,851; 12-07 1,290; 12-08 1,327) | 3,198 Opus + 5 synthetic |
  | `b452433a` | 12-10T20:27:26Z → 12-10T23:34:28Z | 575 | 2.1.337 (499) | 214 Opus |
  | `3cfa3b9b` | 12-11T12:48:21Z → 12-17T14:15:55Z | 7,205 | 2.1.341 (12-11 961; 12-13 555; 12-14 1,861; 12-15 1,182; 12-16 608; 12-17 842) | 2,543 Opus |
  | `6a9c90d7` | 12-18T08:08:58Z → 12-20T13:29:29Z (cut at the close) | 8,168 | 2.1.352 (12-18 3,440; 12-19 2,386; 12-20 720) | 2,761 Opus + 1 synthetic |

  `0175149f` (last entry 2026-11-18T09:01Z) and `389c418e` (last entry 2026-11-25T09:28Z) have none. No subagent file
  under their folders is newer than the window's start (`find -newermt '2026-11-30 16:24'` → 0). Opus here is
  `claude-opus-5-5`; the 10,384 Opus entries all carry it.
- **The 6 synthetic entries** are the client's error messages: `ENOTFOUND` (12-03T09:41:05Z); "You've hit your weekly
  limit · resets Dec 8, 12pm" (12-03T12:41:34Z); "Request timed out" three times (12-08T08:45:08Z, 11:28:05Z,
  18:10:49Z); "Login reached its time limit" (12-19T21:19:08Z).
- **Subagent transcripts.** `agents.js` scanned every `agent-*.jsonl` written after the window opened: 359 files. 358
  have their first timestamp in the window (2026-11-30T15:53:01.879Z → 2026-12-20T11:22:00.050Z). The 359th is this
  drafting spawn (13:33:34Z), outside. By session: `a53199d4` 78, `c5c4630d` 110, `b452433a` 4, `3cfa3b9b` 66,
  `6a9c90d7` 100.
- **Not agents:** `subagents\model-calls\calls.jsonl.record` under `3cfa3b9b` and `6a9c90d7` (18 and 15 lines) records
  the seat's own context compactions (`"source":"compact"`, `claude-opus-5-5`).
- **Client in the agent transcripts** (`versions.js`): each transcript carries its session's client only (78 × 2.1.332,
  110 × 2.1.334, 4 × 2.1.337, 66 × 2.1.341, 100 × 2.1.352).

### B2. Log versus transcripts, by role

| Role | Log `ALLOW` (lines 1349–1707) | Transcripts | Resolved id (assistant messages) | Gap |
|---|---|---|---|---|
| `reviewer` | 129 | 129 | `claude-fable-5-2` | — |
| `constraint-validator` | 68 | 68 | 65 `claude-sonnet-5-5`, 3 `claude-opus-5-5` (stand-ins) | — |
| `test-qa` | 50 | 50 | 47 `claude-sonnet-5-5`, 3 `claude-opus-5-5` (stand-ins) | — |
| `backend-infrastructure` | 23 | 23 | `claude-opus-5-5` | — |
| `adjudicator` | 22 | 22 | `claude-fable-5-2` | — |
| `planner` | 19 | 19 | `claude-opus-5-5` | — |
| `trace` | 14 | 14 | `claude-sonnet-5-5` | — |
| `ux` | 13 | 13 | 12 `claude-sonnet-5-5`, 1 `claude-opus-5-5` (stand-in) | — |
| `rule-engine` | 8 | 8 | `claude-opus-5-5` | — |
| `payroll-integration` | 6 | 6 | `claude-opus-5-5` | — |
| `data-model` | 3 | 3 | `claude-sonnet-5-5` | — |
| `security` | 2 | 2 | `claude-sonnet-5-5` | — |
| `general-purpose` | 1 (`sonnet`) | 1 | `claude-sonnet-5-5` | — |
| **Total** | **358 + 1 `BLOCK`** | **358** | each transcript resolved to exactly one id | **"log ALLOW 358 / transcripts 358"** |

- **The log's window** (`match.js`): 360 lines from 1349 to 1708. 359 are `spawn` lines (358 `ALLOW`, 1 `BLOCK` at line
  1602) and 1 is the `close | S150 | claude-fable-5-2 | PASS` line at 1708. 350 `ALLOW` lines read `inherit`, 7 read
  `opus` (the stand-ins) and 1 `sonnet` (line 1603). No `S99` seam-test line.
- **Three-way match** (`match.js`): the seat made 359 Agent calls in the window (78 + 110 + 4 + 67 + 100). 358 returned
  "Async agent launched successfully"; 1 returned the guard's refusal. Each of the 358 transcripts' `meta.json`
  `toolUseId` equals one launched call, every launched call has a transcript, and call and transcript agree on role
  (0 mismatches). Paired in time order, the 359 calls and the 359 spawn lines agree on role and on allowed or blocked,
  359 of 359. Each transcript's first entry falls 0.08–3.6 s after its log line (median 0.6 s).
- **`model` parameters on the calls:** 8. Seven `opus`, all in `c5c4630d` (TASK-15043-T 12-07T12:14:30Z; 5α 15043
  16:25:43Z; TASK-15044-T 17:22:31Z; 5α 15044 20:33:08Z; TASK-15050-T 22:27:56Z; TASK-15052 12-08T01:36:20Z; 5α 15050
  06:52:11Z). One `sonnet`, the re-issued census (12-15T13:02:51Z). Each `meta.json` `model` field reads `opus` or
  `sonnet` for these 8, and the role default for the other 350; the transcripts' assistant messages give the ids above.
- **Each `meta.json`:** `spawnDepth: 1` on all 358, no `isFork`, and no Agent call inside any transcript (none launched
  by an agent). `finished: true` on 357; `agent-a5b0de2061ebb83bc` (TASK-15011, 12-02T09:21:10Z → 09:45:44Z) has no
  finished mark. 50 calls carried `isolation: worktree`.
- **No agent went unanswered:** every transcript has at least one assistant message from a model.
- **API errors inside agent transcripts:** `agent-addb1d244260a2e3e` (TASK-15041-T, `ENOTFOUND` at 12-03T09:37:43Z,
  resumed by `SendMessage` at 11:29:20Z); `agent-a2c03a2f260e20f66` (TASK-15043-T, `rate_limit`, "You've hit your weekly
  limit · resets Dec 8, 12pm (Europe/Copenhagen)", 12-03T12:41:33.868Z, 47 Sonnet messages, no file changed per
  `SPRINT-150.md:5828`); `agent-a6401b388da1fc048` (TASK-15051, "Request timed out" at 12-08T08:38:00Z; a new agent
  resumed from its WIP on 12-10T20:32Z, `SPRINT-150.md:6886`).
- **Resumes** (`sendmsg.js`): 133 `SendMessage` calls, by the role they reached: 61 `test-qa`, 25 `ux`, 15 `planner`,
  14 `backend-infrastructure`, 8 `reviewer`, 4 `data-model`, 3 `payroll-integration`, 2 `rule-engine`, 1
  `constraint-validator`. The 8 reviewer resumes are Step-5a cycles: 15030 c2–c3, 15031 c2–c3, 15040 c2, the retirement
  stack c2, 15043 c2, 15096 c2. A resume adds no log line.
- **Not agents:** one seat `TaskStop` (12-01T15:13:27Z) stopped a background `du`, and 30 agent `TaskStop` calls stopped
  background shells.

### B3. The Opus stand-ins (R-5a-138)

| Log line | Launched (call) | Role | Task | Transcript | Opus messages | Last entry |
|---|---|---|---|---|---|---|
| 1518 | 12-07T12:14:30Z | `test-qa` | TASK-15043-T | `agent-a8358c82eab723e93` | 549 | 12-07T16:22:04Z |
| 1520 | 12-07T16:25:43Z | `constraint-validator` | 5α, the 15043 stack | `agent-a71b5ed4baac3e8d7` | 67 | 12-07T16:33:46Z |
| 1522 | 12-07T17:22:31Z | `test-qa` | TASK-15044-T | `agent-abc3e0e8607906417` | 459 | 12-07T20:13:45Z |
| 1524 | 12-07T20:33:08Z | `constraint-validator` | 5α, the 15044 stack | `agent-a65d5ad31f464efcd` | 85 | 12-07T20:41:40Z |
| 1528 | 12-07T22:27:56Z | `test-qa` | TASK-15050-T | `agent-a0b3c3aead68b28c0` | 1,022 | 12-08T07:45:37Z |
| 1529 | 12-08T01:36:20Z | `ux` | TASK-15052 | `agent-a61d9a3b6e17c083d` | 727 | 12-08T07:21:46Z |
| 1533 | 12-08T06:52:11Z | `constraint-validator` | 5α, the 15050 stack union | `agent-ac600409645502970` | 180 | 12-08T07:17:01Z |

- Every message in all seven is `claude-opus-5-5`. 14 resumes reached them (2 to TASK-15043-T, 1 to its 5α, 7 to
  TASK-15050-T, 4 to TASK-15052), the last at 12-08T07:35:15Z. The reset was 12-08 12:00 Copenhagen time (11:00Z).
- No Sonnet-role launch between the ruling (12-07T12:14Z) and the reset ran on Sonnet. The roles the ruling named but
  that were not launched in that time: `data-model`, `security`, `api-integration`, `trace`.
- **The limit's timing:** TASK-15043-T's first agent stopped at 12-03T12:41:33Z. The seat's own transcript carries the
  same message one second later, as its reply to the agent's failure notice, and then nothing until the owner typed
  "Resume" at 12-07T12:13:08Z. The seat recorded the event and ruled R-5a-138 at once (commit `1720bbd9`).

### B4. The guards

| Guard | Runs in the window | Timed out at 60 s | Failed to start | Other records |
|---|---|---|---|---|
| **Routing guard** (before each Agent call; **fails closed**, `.claude/settings.json:13-14`) | **359** (each wrote its log line) | **0** | **0** | 1 `hook_success` record: 12-03T08:42:21Z, 29.6 s, on the reviewer launch at line 1514 (written only because PowerShell printed its start-up error). Agent call → log line (`match.js`): min 0.9 s, median 2.6 s, 90 % within 5.8 s, max 28.6 s (that same launch); 10 over 10 s, none over 30 s. These are upper bounds on the guard's own time. |
| **Close guard** (before each Bash or PowerShell command; fail-open, `.claude/settings.json:20-26`) | **about 18,202** (unique tool calls: the seat 3,452 Bash + 177 PowerShell; agents 14,365 Bash + 208 PowerShell) | **0** | **0** | **43** `hook_success` records (42 Bash, 1 PowerShell), each written only because PowerShell printed its start-up error (`InitializeDefaultDrives … failed`): the seat 12, agents 31. Range 3.1–27.7 s; 39 over 10 s. **1** `hook_cancelled` (12-16T10:51:51.414Z, on the seat's PowerShell call `toolu_01R4PSeuciSRWgWoZpDA7BAR`): the owner typed a question at that moment, the client answered the call with "The user doesn't want to take this action right now", and the owner's message followed 0.1 s later. |

- `hooks.js` lists all 45 hook records in the window. None is `hook_non_blocking_error`, `hook_blocking_error`,
  `hook_error` or timed out.
- Not in the close guard's denominator: 137 `Monitor` calls (6 seat, 131 agents) and 1 call to a tool named `bash` in
  lower case. The close guard's matcher is `Bash|PowerShell` (`.claude/settings.json:20`).
- **The BLOCK** (`around.js` on `3cfa3b9b`, 12-15T12:58Z–13:04Z). The seat was reading how CI-M0 was split, so CI-M2 could
  follow the same method. At 13:02:32.350Z it called Agent (`toolu_01V1MrdZsJmN8TK6i1f48iTB`) with `subagent_type:
  general-purpose`, description "Census of CI-M2 mutations", and no `model`. The guard answered at 13:02:35.363Z:
  "model-routing-guard: BLOCKING this Agent spawn. subagent_type = 'general-purpose' model = '(none)'. A generic agent
  inherits the session model, which is usually the most expensive one; the choice must be conscious." The client labels
  this "PreToolUse:Agent hook error", but it is the guard's deliberate refusal, matching log line 1602's `BLOCK`, not a
  failure of the hook. At 13:02:51.190Z the seat re-issued the same prompt with `model: sonnet`
  (`toolu_01YWpVMS2oU7EZp4DJPayogk`); log line 1603 allowed it at 13:02:53Z; `agent-aaee43c93153ed222` ran with 122
  `claude-sonnet-5-5` messages.

### B5. The close guard on the close commit

- The log's S150 `close` lines: exactly one, line 1708, `2026-12-20T13:29:12Z | close | S150 | claude-fable-5-2 | PASS
  | step-7a reviewer artifact on the floor model`. `S150` appears on no other log line.
- The close commit's own Bash call: `toolu_01H9HtTzLLJgtix5iynFk82i`, called 2026-12-20T13:29:10.016Z (`git add
  docs/QUALITY.md … .claude/plans/s150/rulings/c2-read.md && git commit -m "S150 sprint close — …"`); the guard's line at
  13:29:12Z; the result at 13:29:18.155Z, `is_error: false`; the commit's own time 13:29:17Z; parent `bfd90fc4` (K). No
  hook record carries that `toolUseID`. It is the only call in the window whose command holds "sprint close", "S150" and
  `git commit`.
- No S150 waiver file exists in `.claude/reviews/` (`ls | grep -i WAIVED` lists none for S150).

### B6. Review counts

**Artifacts.** 508 files in `.claude/reviews/` have `150` in their name: 280 `.md` (including `.raw.md`), 114 `.log`
and 114 `.exit` (`reviews.js`).
- **Codex runs:** the `*codex*` names, with `.exit`, `.log`, `.raw.md` and `.md` stripped, give 115 distinct stems.
  Three are retries of two runs stopped by Codex's own usage limit, not cycles: `S150-TASK-15031-5a-codex-c1.limit1`
  (2026-12-03 05:23 local; `SPRINT-150.md:5069`) and `S150-TASK-15073-5a-codex-c2.attempt1` with its
  `…attempt1-usage-limit` log (2026-12-18 13:58 local; `:8311`). That leaves **112**: refinement 3, Step 0b
  (`plan-codex`) 4, Step 5a 104, Step 7a 1.
- **Out of the S150 counts:** the out-of-sprint lens refinements' Codex runs are named without `150`
  (`REFINEMENT-gemini-lens-codex-c1`, `REFINEMENT-ba-lens-codex-c1` … `c3`).
- **Internal review files:** Step 5a uses two names, `-5a-reviewer-cN.md` (67 files) and `-5a-fable-cN.raw.md` (55
  files): 122. 118 carry `reviewed-by-model: claude-fable-5-2`. Four carry no model line:
  `S150-TASK-15011-5a-reviewer-c3.md`, `S150-TASK-15012-5a-reviewer-c1.md`, `S150-TASK-15023-5a-reviewer-c1.md`,
  `S150-W1-SWEEP-5a-reviewer-c1.md`. All 129 `reviewer` transcripts resolved to `claude-fable-5-2` only. The refinement
  (3), Step 0b (4), the two partition checks and Step 7a each carry `reviewed-by-model: claude-fable-5-2`.
- **Adjudication files:** 20 with `150` in the name, one per S150 adjudicator spawn. 18 carry `adjudicated-by-model:
  claude-fable-5-2`; `S150-W1-adjudication-15013-readers-window.md` carries `reviewed-by-model: claude-fable-5-2`;
  `S150-W2b-adjudication-15030-15031.md` carries none (its transcript, `agent-a2af01da822dd97b4`, is Fable 5.2 only).
- **Rulings files** (`.claude/plans/s150/rulings/`, 163): 96 dispatch rulings (`d*.md`, R-D), 53 Step-5a rulings
  (`r5a127.md` … `r5a192.md`), 2 adjudication extracts (`adj2a.md`, `adj2b.md`), 3 CI read lists (`c2-read.md`,
  `ci-w3-read.md`, `ci-w4-read.md`) and 9 carry files (`ci-w2-m2-carry.md`, eight `w*-carry*.md`).
- **The 22 adjudicator spawns, by description:** refinement c1–c3; Step 0b c1–c3; TASK-15003 Step 5a c1–c3; TASK-15013
  readers and window; W2a; W2b; W2c; W2d; W2e; W3; W3c; TASK-15098; W4; O-11; and, out of sprint, the Gemini lens c1 and
  the business-analyst lens c1.
- **The 129 reviewer spawns:** Step 5a 114, refinement 3, Step 0b 4, the CI-M0 and CI-M2 partition checks 2, Step 7a 1,
  and out of sprint the Gemini lens 1 and the business-analyst lens 4 (c1–c4). 114 + the 8 reviewer resumes = the 122
  Step-5a internal cycles.

**Chains (M1).** One lens on one scope, fix-up re-reviews included. `chains.js` counts the distinct cycle numbers per
chain and lens from the file names (both internal naming styles, `.raw.md` and `.md` merged); no chain has a gap in its
cycle numbers.
- **Internal: 48 chains, 122 cycles, mean 2.542.** By cycles: 1 × 4 (15004-T-CIW0, 15022, 15044, W1-SWEEP), 2 × 26,
  3 × 10, 4 × 4 (FIELDSTACK, 15003, 15071, 15073), 5 × 4 (15014, 15015, 15050, 15090).
- **Codex: 41 chains, 104 cycles, mean 2.537.** By cycles: 1 × 4, 2 × 21, 3 × 9, 4 × 4, 5 × 3 (15014, 15015, 15090).
  Seven internal chains have no Codex chain: T74STACK, 15005, 15006, 15053, 15054, 15062, 15095.
- **The census's chain list is identical** (`S150-trial-census-5a.md:13-29`). The census uses stack names for the late
  chains: T74STACK (TASK-15074 + -T), T81 (TASK-15081), T82 (TASK-15082, 3 cycles per lens), T93STACK (TASK-15093 + -T),
  T98STACK (TASK-15098 + -T + 15099), T100 (TASK-15100), FIELDSTACK (15072/15092/15075). It was launched at
  2026-12-19T18:29:40Z (`agent-acf8f77979b286988`), after TASK-15082's cycle-3 review (18:25:06Z) and after `55359ec6`
  (18:26:48Z). No Step-5a review ran after it. **Additions: none.**
- **Final verdicts** (`finalverdict.js`): every chain's last cycle reads APPROVED (73) or APPROVED-WITH-WARNINGS (16),
  89 chain-lens pairs.
- **M2** is the census's heading counter, cited, not re-derived (`m2.txt`; census `:36-61`). Internal 4/86/264,
  Codex 7/51/68. The census spot-checked three chains against their rulings and warns internal N may run slightly high.
- **Step 7a:** Codex 1 run, `SPRINT-150-step7a-codex.md` ("No new BLOCKER, WARNING, or unproven NOTE findings"); Fable 1
  cycle, `SPRINT-150-step7a-reviewer.md` (WARNING 1 `:26`, WARNING 2 `:38`, NOTE 1 `:57`, NOTE 2 `:67`; verdict `:73`).

**`(unproven)` marks (M4).**
- Step 5a: the census's 244 (Codex 87, internal 157; every mark on a non-table line) and 203 heading-only (census
  `:65-73`; lists `unp_all.txt`, `unp_starts.txt`). The lists include TASK-15082's three (`S150-T82-5a-fable-c2.raw.md:60`,
  `:71`, `:79`).
- Step 7a: Fable NOTE 1 (`SPRINT-150-step7a-reviewer.md:57`, in its heading); Codex none. Total **245**, heading-only
  **204**.
- O-11 counted differently: "249 `(unproven)` lines in the S150 Step-5a files outside TASK-15082"
  (`S150-O11-adjudication.md:15`). Its method keeps lines the census drops as table rows. The row uses the census's
  method, the one S149's C-5 ruled primary.
- **Hidden = 0:** O-11 found none in the Step-5a records (`S150-O11-adjudication.md:182`); Step 7a raised no BLOCKER and
  turned no earlier NOTE into a defect (`SPRINT-150.md:10065-10086`); no post-close defect so far.
- **Followed up versus left open:** not reconstructable mark by mark. The sprint log has no per-task M4 or M5 lines: the
  only lines naming M4 or M5 are the C-1 summary (`SPRINT-150.md:9702-9705`) and the header (`:12`). The census traced
  about 10 dispositions as followed up and about 25 as accepted or recorded (`:75-105`). TASK-15082's three marks have
  dispositions in `rulings/r5a192.md:10-13` (NOTE 1 built as a null-column probe; NOTEs 2 and 3 accepted).
- **Registered at O-11** (`SPRINT-150.md:9719-9730`, `:10027`): QUAL-295 … QUAL-299, SEC-076, dated notes on QUAL-238 and
  QUAL-234; QUAL-300 under the separate promise of R-5a-94. Step 7a's NOTE 1 became a further dated note on QUAL-234
  (`:10081`).

**M5.** 0 counted (`S150-O11-adjudication.md:37`, Ruling 4; `SPRINT-150.md:9717`). The one candidate is
`S150-TASK-15012-security-consult.md:51`, traced to R-5a-65. S149's M5 trace: `S149-M5-trace.md:1`, `:28`, `:52`, `:56`.

**M6.** S149's commands (S149 draft, B7 step 7) run at four commits:

| Commit | Comment lines (S149's line command) | Distinct tags | `shortcut(pending)` |
|---|---|---|---|
| `5b557e1e` (the open) | 23 | 16 | 0 |
| `55359ec6` (O-11's base) | 39 | 27 | 0 |
| `bfd90fc4` (K) | 39 | 27 | 0 |
| `74087931` (the close) | 39 | 27 | 0 |

- Tag mentions at K add up to 43, the figure O-11 gives as "27 tags in 43 comments" (`S150-O11-adjudication.md:210`).
  The line command counts 39 because several mentions share a line or sit on a line that does not start a comment.
- New tags: F12, F13, F14, QUAL-BF-012 … QUAL-BF-020 (12). Gone: QUAL-BF-001. 16 + 12 − 1 = 27.
- Check-5 catches at merges, all local: census `:149-152` (`SPRINT-150.md` lines 2608, 4848, 6393, 6470).

### B7. The trial's pooled reading

| Cell | S148 | S149 | S150 | Pooled | Baseline | Difference | Included? | Rises (> 0.5)? |
|---|---|---|---|---|---|---|---|---|
| 5a internal | 94 / 42 | 23 / 14 | 122 / 48 | 239 / 104 = **2.30** | 113 / 56 = 2.02 | +0.28 | yes | no |
| 5a Codex | 87 / 37 | 12 / 7 | 104 / 41 | 203 / 85 = **2.39** | 94 / 43 = 2.19 | +0.20 | yes | no |
| 7a internal | 1 / 1 | 1 / 1 | 1 / 1 | 3 / 3 = **1.00** | 16 / 3 = 5.33 | −4.33 | yes (3 chains each side) | no |
| 7a Codex | 1 / 1 | 1 / 1 | 1 / 1 | 3 / 3 = **1.00** | 16 / 3 = 5.33 | −4.33 | yes (3 chains each side) | no |

- Sources: S148 and S149 from their register rows (`:129`, `:130`); the baseline from the register (`:89-91`); S150
  above. The first two rows match O-11's table (`S150-O11-adjudication.md:166-169`) and the C-1 reading
  (`SPRINT-150.md:9736`).
- O-11's sensitivities: without S149, internal 2.40 (+0.38), Codex 2.45 (+0.26); without the four Codex chains the plan
  did not list, Codex 2.35 (+0.16). None crosses 0.5 (`S150-O11-adjudication.md:171-174`).
- **Per part, by `ROADMAP.md:880-889`:** REVERT if any REVERT condition holds, else KEEP if every KEEP condition holds,
  else MIXED; a condition that cannot be evaluated is false.

  | Part | REVERT condition | KEEP condition | Reading |
  |---|---|---|---|
  | Review rule | a hidden NOTE proved BLOCKER-class (no: hidden 0), or M1 rises and M3 worsens (no: M1 does not rise) | an M1 cell included and none rises (yes), M3 evaluated and not worse (‹M3 at C-5›), no hidden NOTE (yes) | KEEP if M3's S148–S150 total stays at 0 or 1; else MIXED |
  | Build block | M5 ≥ 2 (no: 0), or M3 worsens with an M5 case among its causes (no M5 case) | M5 = 0 (yes, in all three sprints), M3 evaluated and not worse (‹M3 at C-5›) | KEEP if M3's total stays at 0 or 1; else MIXED |
  | "Not built / not checked" | — | — | stays: not empty in every report (O-11: 134 S150 reports carry it) |
  | Shortcuts | — | MIXED only if none used or a check-5 false positive outside PAT-032's classes (neither) | KEEP |

### B8. CI runs

Taken from the sprint log only (`SPRINT-150.md:9982-10005`, the C-2 section `:10053-10063`) and the INDEX row
(`docs/sprints/INDEX.md:119`). 26 runs before C-2 (the log's own count, `:10001`) plus C-2 = 27. Not counted: S149's C-5
run `46449914141` on `5b557e1e`, recorded at S150's C-1 as a success (`:9731`). The close push's run `50631446374`
was still running at drafting.

### B9. Session events, as the transcripts show them

| When (UTC) | What | Source |
|---|---|---|
| 2026-11-30 15:47:57 | "Open the next sprint" | `a53199d4`, owner message |
| 12-02 about 09:46 | forced machine restart; TASK-15011's implementer cut off (transcript ends 09:45:44Z) | `SPRINT-150.md:2009`; `agent-a5b0de2061ebb83bc` |
| 12-02 10:03:10 | "The machine was force restarted. Resume from where we left off" | `c5c4630d` |
| 12-03 about 04:23 | Codex usage limit, TASK-15031 c1, re-run after the reset | `SPRINT-150.md:5069`; the `.limit1` file times |
| 12-03 09:37–09:41 | `ENOTFOUND` (TASK-15041-T and the seat); owner "Resume lost my internet" 11:28:36 | `c5c4630d` |
| 12-03 12:41:33 | Sonnet weekly limit (HTTP 429), TASK-15043-T's first agent; the seat idle until 12-07 12:13:08 | `c5c4630d`; `agent-a2c03a2f260e20f66` |
| 12-08 08:38 → 18:10 | request timeouts: TASK-15051's implementer, then the seat three times; owner "Retry", "try again" | `c5c4630d`; `SPRINT-150.md:6886` |
| 12-10 20:27:26 | "I lost internet. Lets resume." (new session) | `b452433a` |
| 12-10 23:34 → 12-11 12:48 | machine restart ("THe machine restarted suddenly. Resume") | `3cfa3b9b`; `SPRINT-150.md:6949` |
| 12-15 | drive C: from 3.0 GB to 90 MB free; TASK-15094 stopped | `SPRINT-150.md:7988-7994` |
| 12-16 10:55:14 | owner: "lets just move slow until that happens" (the VM upgrade) | `3cfa3b9b`; `SPRINT-150.md:8045` |
| 12-17 01:16 | the disk filled overnight during a mutation run | `SPRINT-150.md:8073` |
| 12-18 08:08:58 | "The machine has now bene upgraded" (8 vCPU, 32 GB, 300 GB) | `6a9c90d7`; `SPRINT-150.md:8204` |
| 12-18 about 12:58 | Codex usage limit, TASK-15073 c2, re-run at 14:42 local | `SPRINT-150.md:8311` |
| 12-19 21:19:08 | "Login reached its time limit · Please run /login"; `/login` at 12-20 11:05:57 | `6a9c90d7` |

Low-memory kills: `SPRINT-150.md:1605`, `:5570`, `:7788`, `:7889`, `:8039`. No Fable or Opus usage limit appears in any
agent transcript.

### B10. The owner's rulings and answers in the window

From the transcripts' `AskUserQuestion` results (`asks.js`) and the owner's typed messages (`owner.js`), matched to the log:
- **2026-12-01:** the refinement's Q1 = A, "Settle like a leaver"; Q2, "Defer" (QUAL-225); Q3 = A, "Update bookings"
  (`SPRINT-150.md:8`).
- **2026-12-10/11, the Gemini lens (out of sprint):** Q1 (a) all four checkpoints; Q2 required from S151; Q3 (a) stop and
  ask; Q4 (a) a personal Google account; then the install question (answered 12-13) (`:6937-6948`).
- **2026-12-14:** OQ-W2e-1 = (b), OQ-W2e-2 = (a) (`:7487`, `:7509`); the business-analyst lens Q1 = (a), Q2 = (a),
  Q3 = (b) (`:7741-7744`); permission to delete two old temp folders.
- **2026-12-16/17:** "move slow" until the upgrade; six operational answers on CI-M2's local runs, their re-runs and the
  cut into 14 runs.
- **2026-12-18:** OQ-W3-1 = (b), OQ-W3-2 = (b) (`:8269`, `:8279`).
- **2026-12-19:** OQ-FS-1, fix in S150 (`:8942`); OQ-98-1 = (a) (`:9055`); "fix-now-or-later is told, not asked", on the
  owner's "Yes" at 11:39:18Z (`:9067-9075`).
- **2026-12-20:** OQ-K-1, payroll's start-order line opens S151 (`:10086`).

### B11. The commands

Run from Git Bash. The scripts read their inputs by absolute path and write into their own folder.

```bash
S=/c/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/c5-row
P=~/.claude/projects/C--Users-b200895-source-repos-StatsTid
R=/c/Users/b200895/source/repos/StatsTid
L=$R/.claude/telemetry/model-routing.log

# 1. Which session files and subagent folders were written in the window
ls -la --time-style=full-iso $P/*.jsonl
for d in $P/*/; do echo "$d $(find $d -name '*.jsonl' -newermt '2026-11-30 16:24' | wc -l)"; done

# 2. The transcripts: role, resolved ids, finished, depth, tools, hook records, API errors (358 in the window)
( cd $S && node agents.js agents-out.json > agents-summary.txt )
# 3. The seat, all seven session files: versions, models, Agent calls and results, resumes, hooks, the close call
( cd $S && node session.js session-out.json $P/a53199d4-*.jsonl $P/c5c4630d-*.jsonl $P/b452433a-*.jsonl \
    $P/3cfa3b9b-*.jsonl $P/6a9c90d7-*.jsonl $P/0175149f-*.jsonl $P/389c418e-*.jsonl > session-summary.txt )
# 4. Log lines 1349..1708 against the calls and the transcripts; the intervals
( cd $S && node match.js )
# 5. Hook records, resumes, client versions, owner answers and messages, one window of the seat's messages
( cd $S && node hooks.js && node sendmsg.js && node versions.js )
( cd $S && node asks.js $P/a53199d4-*.jsonl $P/b452433a-*.jsonl $P/3cfa3b9b-*.jsonl $P/6a9c90d7-*.jsonl )
( cd $S && node around.js $P/3cfa3b9b-*.jsonl 2026-12-15T12:58:00 2026-12-15T13:04:00 1200 )   # the BLOCK
( cd $S && node list.js 2026-12-03T10 2026-12-09 'test-qa|ux|constraint|data-model|security|trace' )  # stand-ins
sed -n '1349,1708p' $L | grep -c 'S99'                                                # 0

# 6. Review artifacts and chains
( cd $S && node reviews.js && node chains.js && node finalverdict.js )
ls $R/.claude/plans/s150/rulings | sed -E 's/[0-9]+.*//' | sort | uniq -c            # d 96, r 53, …

# 7. Shortcuts at the open, O-11's base, K and the close
for c in 5b557e1e 55359ec6 bfd90fc4 74087931; do
  git -C $R grep -n -i -E '(//|#|--|/\*|^\s*\*)\s*shortcut\s*[:(]' $c -- src docker frontend tests tools ':!tools/check_docs.py' | wc -l
  git -C $R grep -h -o -i -E 'shortcut\((QUAL|SEC|F)[A-Z0-9-]*\)' $c -- src docker frontend tests tools ':!tools/check_docs.py' | sort -u | wc -l
done                                                                                  # 23/16, then 39/27 three times
```

*Tokens by model* (measured, not for the row, since the register asks only on demand): the seat 16,269,692 output
tokens, all Opus 5.5; the agents Opus 27,218,774, Sonnet 11,715,588, Fable 10,046,926 (`session.js`, `agents.js`).

---

## Part C — housekeeping found in the docs (for the Orchestrator; nothing fixed here)

1. **The sprint log dates Sonnet's weekly limit to the ruling, not the event.** `SPRINT-150.md:5827` reads "The Sonnet
   weekly limit, 2026-12-07". The 429 came on 2026-12-03T12:41:33Z (`agent-a2c03a2f260e20f66`). The session then sat
   idle until the owner's "Resume" on 12-07T12:13:08Z, when R-5a-138 was ruled and recorded (`1720bbd9`). A dated
   correction would read: "hit 2026-12-03, recorded and ruled 2026-12-07".
2. **A time without its zone.** `SPRINT-150.md:6886` says TASK-15051's first agent stopped "at 09:38 on 2026-12-08". The
   transcript says 08:38:00Z, so 09:38 is Copenhagen time. Nearby lines give UTC (`:6944`, "22:10 UTC").
3. **Checklist item 10 was not kept.** `PLAN-s150.md:468-470` asks for every `(unproven)` NOTE and every M5 cause in the
   task's sprint-log entry at the merge. The log has no such lines; the census and O-11 rebuilt them afterwards. This is
   the adjudicator's Q2(b), already going to the owner. Related: O-11's told item 2 (apply Rulings 1 and 2 to TASK-15082's
   marks once the reading wall lifted, `S150-O11-adjudication.md:241`) is not recorded in the log. TASK-15082's three
   marks are test-evidence NOTEs with dispositions in `rulings/r5a192.md:10-13`, which Ruling 1 places outside the
   invariants, so no row looks owed; one line in the log would close the item.
4. **Five judgment artifacts carry no model line.** `S150-TASK-15011-5a-reviewer-c3.md`, `S150-TASK-15012-5a-reviewer-c1.md`,
   `S150-TASK-15023-5a-reviewer-c1.md`, `S150-W1-SWEEP-5a-reviewer-c1.md` and `S150-W2b-adjudication-15030-15031.md`. Every
   `reviewer` and `adjudicator` transcript shows `claude-fable-5-2` only, so none is a below-floor review. Recorded so a
   later reader does not take them for one. `S150-W1-adjudication-15013-readers-window.md` says `reviewed-by-model:`
   where the others say `adjudicated-by-model:`.
5. **S149's row still reads M5 "not reconstructable"** (`model-routing-register.md:130`). The S150 trace settled it at 0
   (`S149-M5-trace.md:1`). **Proposal:** leave S149's cell as written, as the register does for other cells that
   disagree with later evidence (`:99-102`), and let the S150 row carry the correction (it does, in M5).
6. **A closed shortcut tag survives in a test docstring.** At K, `CustomaryDayRederivationWorklistTests.cs:125` reads
   "Before W2d-6 (`shortcut(QUAL-BF-013)`) the second write lists the HK employee too". QUAL-BF-013 closed at TASK-15051.
   The sentence is history, not a live shortcut, but S149's tag command and O-11's "27 tags" both count it. Without it
   the live tags are 26.

---

## Part D — what could not be established, and why

1. **Whether Sonnet's weekly limit also stopped the Opus seat on 12-03.** The seat's transcript carries the same limit
   message one second after the agent's, then nothing until 12-07. It ran on Opus from 12-07T12:13Z, before the stated
   reset, so the limit did not block Opus then. Whether the seat could have continued on 12-03–12-06 is not recorded.
2. **M4's split between followed up and left open, mark by mark:** the per-NOTE lines were not kept (Part C, item 3).
3. **Whether every requirement question went to the `adjudicator`.** The row counts the 22 spawns and their 20 S150
   artifacts. I did not read the seat's 149 rulings files to check that none of them settled a requirement question.
4. **The guards' own run times.** Only the interval from the call to the log line can be measured for the routing guard
   (an upper bound). The close guard's time is recorded only when it prints something (43 of about 18,200 runs).
5. **The close push's CI result, M3 at C-5, and the owner's decision:** placeholders ‹close run›, ‹M3 at C-5›,
   ‹owner decision›.

---

## Notes for the Orchestrator (not for the register)

### Brief contradictions

1. **"The census was made before the last Step-5a chains closed; it names no TASK-15081, 15082, 15093, 15098, 15100 or
   15074 chain by number."** · It counts all six under stack names (T81, T82, T93STACK, T98STACK, T100, T74STACK), and
   it was launched after the last Step-5a review · `S150-trial-census-5a.md:16-29`; `m2.txt` (rows `T81`, `T82`, …);
   `agent-acf8f77979b286988` first entry 2026-12-19T18:29:40Z, against TASK-15082's cycle-3 review at 18:25:06Z and
   `55359ec6` at 18:26:48Z. A recount of the review files gives the same 48 / 122 and 41 / 104 (`chains.js`). **So there
   are no additions to show;** the final M1 and M2 are the census's plus Step 7a.
2. **"On 2026-12-07 the Sonnet weekly limit was hit."** · The 429 came on 2026-12-03T12:41:33Z; 2026-12-07 is the day the
   session resumed and R-5a-138 was ruled · `agent-a2c03a2f260e20f66` (`c5c4630d\subagents`); the seat's synthetic
   message at 12-03T12:41:34Z; the owner's "Resume" at 12-07T12:13:08Z. The row gives both dates; Part C item 1.
3. **"The sprint log: the per-task M1/M2/M4/M5/M6 entries."** · There are none. The only M-lines are the C-1 summary ·
   `SPRINT-150.md:9700-9705` (`grep -c '\bM4\b'` → 4 mentions, none per task). The census said so (`:105`, `:173`).
4. **"Owner rulings this sprint: the refinement's Q1 = A and Q3 = A …"** · The log records a third answer on the same
   day: Q2, "Defer" (the HR-entered opening flex balance) · `SPRINT-150.md:8`, `:268`. Part B10 lists it.

Every other factual claim in the brief matched the records: the window's two commits and their times; log line 1348
(S149's drafter, before the window); the close line at 13:29:12Z (line 1708); 358 `ALLOW` and 1 `BLOCK` in lines
1349–1707, the BLOCK at line 1602 (12-15T13:02:35Z, `general-purpose`); the five sessions and no other in the window;
R-5a-138 at `:5827-5835` and its role list; Step 7a's verdicts and counts; C-2's run and counts; the INDEX row at `:119`.

### Needs a ruling

None for the Orchestrator beyond the three placeholders. The keep-or-revert decision is the owner's (‹owner decision›),
asked with the adjudicator's Q2(b). Part C item 5 is drafted as a proposal: leave S149's cell as written.

---

## Revision history

| Draft | Date | By | Change |
|---|---|---|---|
| 1 | 2026-12-20 | `planner` (Opus 5.5) | First draft: the S150 register row; the reconciliation "log ALLOW 358 / transcripts 358", one to one, checked three ways; the one BLOCK explained from the transcript; the seven Opus stand-ins of R-5a-138 labelled by launch, role and id; the guards (routing guard failing closed: 359 checked, 1 refused by rule, 0 by hook fault; close guard: 0 timeouts in about 18,200 commands); the close commit's own call; M1–M6 final, with the census confirmed (no additions); the pooled S148–S150 reading per part, M3 the open input; Part C housekeeping (6 items); 4 brief contradictions. |

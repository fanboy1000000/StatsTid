I couldn't reconstruct every M4 disposition from the records, so that part is partial. M1, M2, M5, M6 and M3 are counted. I read, built and ran nothing, and edited no files.

Counts are in tool-readable form in `m2.txt` (per-chain cycle-1 B/W/N) and `unp_all.txt` and `unp_starts.txt` (every `(unproven)` line), all in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\`.

## M1, Step 5a: review cycles per chain

A chain is one lens on one scope. These tables list the chains by number of review cycles: how many rounds each one took before it was approved. The cap is 5 cycles, and 7 chains reached it.

Counts come from the review files on disk, which match the sprint log's "closed at cycle N" lines and the rulings wherever I checked. Usage-limit retries (`15031-codex-c1.limit1`, `15073-codex-c2.attempt1`) are not cycles. Adjudication files, the `15051` trace and the `15060` security consult are not reviews.

**Internal Fable lens: 48 chains, 122 cycles, mean 2.54.** The baseline is 2.02, S148 was 2.24 and S149 was 1.64.

| Cycles | Chains |
|---|---|
| 1 (4) | 15004-T-CIW0, 15022, 15044, W1-SWEEP |
| 2 (26) | T100, T74STACK, T81, T93STACK, T98STACK, 15000, 15001, 15002, 15004, 15005, 15006, 15010, 15012, 15020, 15021, 15023, 15040, 15041, 15043, 15053, 15054, 15060, 15061, 15076, 15080, 15096 |
| 3 (10) | T82, 15011, 15013, 15030, 15031, 15051, 15062, 15070, 15091, 15095 |
| 4 (4) | FIELDSTACK, 15003, 15071, 15073 |
| 5 (4) | 15014, 15015, 15050, 15090 |

**Codex: 41 chains, 104 cycles, mean 2.54.** The baseline is 2.19, S148 was 2.35 and S149 was 1.71.

| Cycles | Chains |
|---|---|
| 1 (4) | 15004-T-CIW0, 15022, 15044, W1-SWEEP |
| 2 (21) | T100, T81, T93STACK, T98STACK, 15000, 15001, 15002, 15004, 15010, 15012, 15020, 15021, 15023, 15040, 15041, 15043, 15060, 15061, 15076, 15080, 15096 |
| 3 (9) | T82, 15011, 15013, 15030, 15031, 15050, 15051, 15070, 15091 |
| 4 (4) | FIELDSTACK, 15003, 15071, 15073 |
| 5 (3) | 15014, 15015, 15090 |

- **Codex absences, not chains:** 7 internal chains have no Codex row: T74STACK, 15005, 15006, 15053, 15054, 15062 and 15095. All are "—" in `PLAN-s150.md:491-492`.
- **Plan deviation, not ruled in the records I read:** Codex did run on 15014, 15020 and 15022, which the plan table also marks "—". Codex ran on 15015 too, and the plan lists no row for it. I counted all four as chains.
- **Mapping choice:** 15041, 15045 and 15042 are one chain (the retirement stack). I counted the 15072/15092/15075 FIELDSTACK, T93STACK, T98STACK and T74STACK the same way.
- **Possible extra chains, not counted:** `S150-CI-M0-partition-reviewer-c1.md` and `CI-M2-partition-reviewer-c1.md` are not named "5a", so I left them out.

## M2: cycle-1 blockers, warnings and notes

These are the first-round findings. They fall by design under the trial's "no concrete case, no blocker or warning" rule, so they are descriptive only.

| Lens | Chains | B | W | N | First rounds with a blocker |
|---|---|---|---|---|---|
| Internal | 48 | 4 | 86 | 264 | 4 of 48, with 4 blockers |
| Codex | 41 | 7 | 51 | 68 | 6 of 41, with 7 blockers |

The baseline was 6 of 55 internal and 8 of 43 Codex. S148 was 4 of 42 and 14 of 37. S149 was 3 of 14 and 2 of 7.

The blockers, by lens:
- **Internal:**
  - 15004: three Docker facts red because the worklist row carries two triggers.
  - 15062: the action is unreachable in a withheld month.
  - 15073: WP9's fixture never reads the override it creates.
  - 15080: the oracle gives OK24 for two June months that are OK26.
- **Codex:**
  - 15003: two blockers (academic midpoint rounding; a mixed save gating an unchanged row).
  - 15004: three acceptance facts fail without a mutation.
  - 15011: a deadlock risk.
  - 15014: a replace keeps today's values.
  - 15043: stale flex metadata accepted as an idempotent success.
  - 15050: accepted unpaid leave can still be clipped.

**Caveat:** I counted B/W/N by headings with a script. I checked three tasks against their rulings and they agreed: 15051 (1 W / 8 N), 15053 (4 W / 4 N) and 15054 (2 W / 4 N). Counts for the other chains are not checked. Internal N may be slightly high where a "checked and correct" list uses NOTE-style lines. I found no file-versus-ruling disagreement.

## M4: `(unproven)` marks

**Counts, across the 5a reviews only.** I excluded the 8 marks in the `15060` security consult, the adjudication files, and the plan and refinement reviews.

| Count | Codex | Internal | Total |
|---|---|---|---|
| Every mark (non-table lines) | 87 | 157 | **244** |
| Heading-only (the mark sits in the NOTE's heading or bullet) | 81 | 122 | **203** |

- **Cycle-1 versus later:** 41 Codex and 77 internal marks are in cycle-1 files. 46 and 80 are in later cycles.
- **Not reconstructable exactly:** I did not fully remove repeats across cycles. I found at least 12 confirmed repeats. They are: 15020 (Linux hash), 15090 (the 403 notes), 15014 and 15015 (screen reader, focus, the NOTE-4 window), and the Codex "Docker facts are CI-pending" notes on 15011, 15012, 15023, 15030, 15031 and 15040. A further 9 table rows that only carry earlier marks forward are already excluded.

**Dispositions I could trace from the rulings.** Most marks have no per-mark ruling, so I can't give their disposition.

Followed up and proved or settled:
- **15096 R6a June half (r5a172):** proved. A local run gave 7/7 with the fix, and master was red with CI's exact 422.
- **15070 and 15071 night-shift tail (r5a177, r5a179, `w3-carry`):** refuted as reachable. A trace showed no route stores clock times; recorded as a limit under QUAL-234.
- **15051 agreement-gap 500 and malformed-window 500 (r5a151 items 8 and 9):** a trace showed them reachable only by direct SQL. Accepted.
- **15051 race docstring and transfer fact (r5a152):** adopted. Proved with seed added and L-10 alone observed red.
- **15054 out-of-scope leader (r5a154):** fixed with a real leader.
- **15073 MU-41 (r5a174):** run and restated.
- **15091 JSON-absent form (r5a159 item 8):** carried to 15061-T and proved with a Docker fact.
- **15091 c2 "two red conditions":** proved by M5 at c2; the one remaining was declared in a remark at c3.
- **15013 NOTE 3 (month with a membership change calculated part by part):** carried to 15043-T.
- **15095 toast and Escape (r5a166):** a drawer-level fact ordered.

Accepted or recorded, no action:
- 15011 export-clip premise (R-5a-78)
- 15004 record gap in a publish (R-5a-57)
- 15053 NOTEs 1, 3, 5 and 6 (r5a156, r5a157)
- 15060 NOTE 5 and the whitespace actor id (r5a158, r5a162)
- 15090 L-7 log (r5a163)
- 15062 c3 browser order (r5a165)
- 15095 c3, all four (r5a169)
- 15071 seed details (r5a180)
- 15031 multi-spell trap, recorded as a ROADMAP note (r5a130)
- 15041 7.40 h floor, recorded as an ADR-043 line (r5a135)
- 15044 leaver's final month, put on HRP-030
- 15044 membership dates in the log, added to QUAL-151 item (5)
- 15023 sent-month question, registered as QUAL-BF-017
- 15090 NOTE 4 (person A's values under person B), which the sprint log (line 101) says was reproduced and then fixed.

Not reconstructable, per mark: every other mark. The sprint log has no per-task M4 lines, so the plan's checklist item 10 was not kept as such. The log's `(unproven)` mentions are at lines 765 to 9342, and the lists above come from those and from the rulings.

**Open `(unproven)` NOTEs that I read as naming an invariant.** I judged "names an invariant" myself, and the Orchestrator should confirm it. Each is open or accepted by record, not proved. At close, each of these becomes a QUAL or SEC row unless it already has one.

Domain or payroll correctness:
- 15003 c2: a settled year with no balance row (R-5a-30, "stays a hypothesis").
- 15011 c1: the export clip assumes no later month is exported (R-5a-78).
- 15053 c2 NOTEs 5 and 6: a later month sent before an earlier one.
- 15031 c1: a daily credit cap below the day norm gives negative flex.
- 15031 c1: the stayer-as-leaver trap.
- 15041: the 7.40 h floor against a locally raised norm (an ADR-043 line only).
- 15021 c1: supplement output for 5 June changes while the marker stays `weekly-timeline-v4`.
- 15021 c1: `PlannedHours` does not bound the fraction.
- 15050 c4 and c5: shapes outside the matrix, and the empty-string basis.
- T93 c2: the assumption that no code is classified Neutral.
- 15061 Codex c1: months with no EMPLOYED day.
- 15080 c1 and c2: the oracle's premises (the 0016 quota clip; PROSA overtime flags).
- 15070, 15071: the night-shift tail, covered by QUAL-234.

Auditability and security:
- 15044 NOTE 2: a leaver's final month is never named by the walk (HRP-030, not a QUAL or SEC row).
- 15044 NOTE 4: membership dates in the log (QUAL-151 item 5, already a register row).
- 15060 Fable c1 NOTES 5 and 7, and c2 NOTE 4: timestamps stamped before the lock wait, and an actor id of "unknown" or whitespace.
- 15060 security consult NOTES 1 to 7 (the user-id existence oracle, SEC-003's revoked-scope residual, authority "today" rather than at the month, lock repetition). These are consult marks, not review marks, so they are outside the M4 count. They name the security invariant, so I list them for the register.
- FIELDSTACK Codex c1 (five notes on replay, goldens and correction paths): confirmed only by static reading. The sprint log says local runs showed the same (log line 8929).

## M5: required machinery missed, with cause

- **Overruled "Not built" items:** I found none. `r5a*.md` has no "Not built" overrule. The "Not built" mentions in the rulings are `d*` planning rulings that instruct agents what to list.
- **One candidate traces to the block.** The `15012` security consult says its recommendation was "Not built, as the 'smallest complete change' rule leaves it to the Orchestrator" (`S150-TASK-15012-security-consult.md:51`). The recommendation was that a void naming a reopened predecessor emit an audit event. Fable and Codex then raised it as WARNING 1 at c1, and R-5a-95 overruled it: the VOIDED event now names the reopened predecessor. Two causes mix here: the R-5a-65 convention set earlier, and the agent's own reading of the block. I count it as **1 candidate**, and it is not a "Not built" item in an implementer report.
- **Every other missing-machinery finding is the implementer or the brief, not the block.** No review or ruling cites the block. Cases:
  - 15062 c1: the action is unreachable in a withheld month. Implementer or brief; the fix was Orchestrator ruling R-5a-160.
  - 15073 c1: no test pins what a caller of the removed rule id receives. Implementer; the brief asked for it.
  - 15051 c1: the customs write misses W2d-6's "list the day". Brief-named, so implementer.
  - 15043 Codex: stale flex metadata accepted. Implementer.
  - 15004 and 15003: both are test or implementation errors. Implementer.

## M6: shortcuts

- **New in S150:** 12 tags. They are F12, F13 and F14 (performance register) and QUAL-BF-012 through QUAL-BF-020 (quality register rows at `quality-finding-register.md:419-427`).
- **Retired or narrowed:**
  - QUAL-BF-001 retired at 15050.
  - QUAL-BF-013 closed at 15051.
  - QUAL-BF-007, BF-009 and QUAL-262's pipeline site narrowed.
- **`shortcut(pending)` markers:** 23 mentions in the log, each re-tagged in its own merge. Check 5 (the docs-job check that refuses an unregistered `shortcut(pending)`) caught them locally:
  - the over-listing marker (log line 2608);
  - three at the 15031 merge (line 4848);
  - two at the 15050 stack (lines 6393 and 6470).
- **CI:** CI-W1's docs job was red, but on the typed-contract gate (line 3686), not on shortcuts.
- **Check-5 false positives:** 0 found.
- **Total at HEAD:** I did not count the S150 close figure. `git grep` shows about 30 distinct tags.

## M3: post-close defects of S148 and S149

None. I searched the sprint log and the rulings for post-close and S148/S149 attributions and found no defect. `5b557e1e` is S149's C-5 bookkeeping, not a defect, and the log never records the result of the C-5 run `46449914141`. The defects the 5a lenses found as older than their task were pre-existing, not post-close: QUAL-BF-015 (midnight behaviour), 15003's one-row deadlock, and 15090 NOTE 4. They are not S148/S149 defects.

## Draft S150 register row, Notes cell

> **The Ponytail trial, M1–M6** (third measured sprint; descriptive; S145–S147 baseline):
> – **M1:** Step 5a internal 48 chains / 122 cycles, mean **2.54** (S149 1.64; S148 2.24; baseline 2.02); Codex 41 chains / 104 cycles, mean **2.54** (S149 1.71; S148 2.35; baseline 2.19). Seven chains have no Codex row. Seven chains reached the cap of five (internal 15014, 15015, 15050, 15090; Codex 15014, 15015, 15090). Step 7a: `<pending C-3>`.
> – **M2:** cycle 1 internal 4/86/264, Codex 7/51/68; a blocker in 4 of 48 internal and 6 of 41 Codex first rounds (baseline: 6 of 55 and 8 of 43). Step 7a: `<pending C-3>`.
> – **M3:** `<pending C-3>` post-close defects of S150; none attributed to S148 or S149 in S150's records.
> – **M4:** 244 `(unproven)` marks (Codex 87, internal 157; 5a only), 203 heading-only; repeats across cycles are not fully removed. Followed up and proved or settled: about 10 by ruling; accepted or recorded: about 25; the rest have no per-mark ruling, so their split is not reconstructable. Hidden: `<pending C-3>`. Open invariant-naming NOTEs: listed above, each becomes a QUAL or SEC row at close.
> – **M5:** 0 "Not built" items overruled. One candidate traces to the block: the VOIDED-predecessor audit gap (the 15012 consult, R-5a-95). All other missing-machinery findings trace to the implementer or the brief.
> – **M6:** 12 new `shortcut(<tag>)` tags (F12–F14, QUAL-BF-012 to -020); four retired or narrowed; check-5 false positives 0; `shortcut(pending)` caught unregistered five times at merges, once locally on the over-listing marker.

## Brief contradictions

- **Brief said M4 counts "(S150's 5a reviews)", with entries recorded at merge.** The sprint log has no M4 lines at all; only the rulings carry dispositions, and only for a minority of marks.
- **The brief's sources are not the whole picture.** Codex files exist for 15014, 15015, 15020 and 15022, which the plan table (`PLAN-s150.md:491-492`) marks as having no Codex row. I counted them.

## Files

- `C:\Users\b200895\source\repos\StatsTid\docs\operations\model-routing-register.md`
- `C:\Users\b200895\source\repos\StatsTid\docs\sprints\SPRINT-150.md`
- `C:\Users\b200895\source\repos\StatsTid\.claude\reviews\` (the `S150-*-5a-*` files)
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\rulings\` (the `r5a*.md` files)

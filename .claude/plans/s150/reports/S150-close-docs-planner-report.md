I've written the four close-candidate drafts (O-12). My proposal is that no grade moves: every domain holds, most with an upward trend mark. Master moved from `55359ec6` to `957d9cc1` while I worked. The two new commits are your O-11 rows and the S149 M5 trace, so I filled in the O-11 rows from them instead of leaving a placeholder.

## Files

| File | Lines | What it is |
|---|---|---|
| `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\close150\quality-regrade.md` | 111 | The S150 section to insert above "## S149 re-grade", plus the anchor bump to 150 |
| `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\close150\index-row.md` | 33 | The S150 row, to insert after S149's row (`INDEX.md:118`) |
| `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\close150\architecture-frontend.md` | 425 | 26 exact old → new replacements, each with its reason; a script confirmed every old text occurs exactly once at `957d9cc1` |
| `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\close150\sprint-close-summary.md` | 342 | The "## Sprint close" section, in S149's order |

The scripts that build and check the architecture draft are in the `close150\tools\` folder. I wrote into the scratchpad as you directed, which is outside my usual `.claude/plans/**` folder; no repository file was touched.

## Grade movements: none

The common reason: stage 1 deliberately pays a leader-ordered hour as ordinary flex and pays no evening or weekend supplement (QUAL-BF-018, QUAL-BF-020). Ordered work is therefore paid below the agreement until stage 2. Several High rows also stay open, and CI-W4 and C-2 had not run yet.

1. **Domain Correctness, B+ held (trend up).** The weekly model that caused S146's drop is replaced, and CI-W2 matched TASK-15080's six hand-worked months cell for cell. It holds because of the stage-2 gap and QUAL-218, QUAL-220 and QUAL-256 (High). A move to A− would need stage 2 and QUAL-256.
2. **Payroll Integration, A− held (trend up).** Monthly settlement, the recorded flex outcome and the stale-month refusal are in. QUAL-211, -243, -244, -249, -259, -273 and the two remaining old compiled-config paths (QUAL-262) stay open.
3. **Rule Engine, B held.** The engine now has one monthly core and one absence calculation. The S133 blocker QUAL-123 is still open: the engine reads nothing of its setting (0 hits by grep).
4. **SharedKernel, A− held (trend up).** There is now one day-budget rule and one holiday list, pinned by parity tests; F15 and QUAL-297 stay open.
5. **Auditability, A held.** Frontend, A held. Test Suite, A held. Security, A− held. Backend API, A− held. Infrastructure, B+ held.
6. **Concurrency, Documentation, Governance and CI/Tooling** carry observations only, as before.

## Count differences I could not explain by name

Unit (+637), DemoSeed (+23), vitest (+270), Smoke (10) and e2e (7) reconcile exactly, merge by merge. Regression does not, because its database tests only run in CI:
1. **Wave 0, +74 database tests:** the log proves they ran, not which task added how many.
2. **Waves 2b–2e, +269 database tests:** CI-W2 never compared its test names with CI-W2a's, as CI-W1 did. The partial figures in the task records mix new tests with re-pinned ones, so they don't add up.
3. **Wave 3, +7 net database tests:** not split by task, although `rulings/ci-w3-read.md:15` asked for it.
4. **Wave 4, +24 to an expected 3536:** this is my own arithmetic (6 from TASK-15081, 18 from TASK-15082) and needs CI-W4 to confirm.

My recommendation is to compare C-2's test names against S149's C-2 test results (run `46396951654`, still downloadable). That turns all three gaps into named tests and fully satisfies the plan's count rule.

## Where the log and the registers disagree

These are all status updates the merges postponed to C-1. The QUALITY section's "closed at C-1" line depends on them.
1. **QUAL-284** (register line 550): the status still opens "OPEN", although the row itself and the log say it was fixed and proved by the CI-W0 rerun `46840251866`.
2. **QUAL-216, -217, -219, -189**: each row says "the status is set at the S150 close".
3. **QUAL-222** (488) is still REGISTERED, although the monthly norm built in W2b now subtracts weekday holidays.
4. **QUAL-226** (492) is unchanged since S148; the log widens its residual (`:6430`, `:6862`).
5. **QUAL-BF-001** (408) is still open, though its code comment was retired by TASK-15050 and none remains in the code.
6. **QUAL-BF-009** (416) still says future dates can't be entered. TASK-15012 built that, and the code comment now covers only the history half.
7. **QUAL-201 and QUAL-186** need their re-read. QUAL-201's own note says its residual is gone.
8. **R-5a-60** (`:1805`) was deferred to "the close's register pass" and is not registered.
9. **ROADMAP** has no backlog row yet for on-request customary days (cut 3).
10. **Inside the log:** `:1593` says the non-Docker Regression count went 185 → 186 "against S149's close", but S149 closed at 179 (`:530`; INDEX `:118`). The correct statement is 179 → 186.
11. **The log's header rows** (`:5`, `:6`) still describe the sprint's start.

## Brief contradictions
- **Master was `55359ec6`:** it is now `957d9cc1`, and O-11's rows exist (QUAL-295 to QUAL-300 and SEC-076, all Low).
- **ARCHITECTURE has more stale text than the brief expected.** The topology diagram was already wrong at S149: it shows the orchestrator calling payroll, payroll calling external, and every service using the database, none of which the compose file supports. S150 then removed the backend-to-orchestrator link's last trace. I drafted a corrected diagram.
- **Already true, no edit needed:** `ARCHITECTURE.md:14` (the retired weekly pipeline), the `DanishCalendar` line at `:60`, and the follow-up screen's removed blocked notice at `FRONTEND.md:188`.

## Needs a ruling
1. **The grades:** whether to keep everything held, or raise Domain Correctness. I lean hold.
2. **Older stale text in ARCHITECTURE:** whether this pass also takes Part B, three edits that were false before S150 began but sit on its subject. I lean yes; they are small.
3. **The Regression counts:** whether C-2's read adds the name comparison against S149 to close the count gaps. I lean yes.
4. **The new placeholders:** I added `<<close date>>` and `<<the capture commit>>` (O-14's commit), which the brief's list did not name.

*Saved verbatim by the Orchestrator on 2026-12-07, from the `planner` agent's final message.*

I wrote eight templates and an assembler, and ran the assembler from the repo root (exit 0). The eight W2d briefs are now in `.claude/plans/s150/`. All 43 earlier briefs (W0, W1, W2a, W2b and W2c, appended rulings included) are byte-identical to the hashes I took before writing anything. I edited nothing under `docs/`, the plan or any earlier brief, and I built and tested nothing.

**`REPORT.md` was not saved.** My standing instructions forbid writing report files, and the harness refused the same write in W2c. This message is the report.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15050 | 246 | 586 |
| TASK-15050-T | 209 | 509 |
| TASK-15051 | 261 | 584 |
| TASK-15051-T | 199 | 450 |
| TASK-15052 | 192 | 403 |
| TASK-15054 | 174 | 387 |
| TASK-15054-T | 150 | 350 |
| TASK-15053 | 173 | 353 |

- **Anchors:** both ends of every quoted range are checked: 93 in the plan, 22 in r3.1, 7 in r2, 8 in `docs/AGENTS.md` and 3 in the refinement adjudication c1. None ends on a blank line. A range nobody anchored is refused, and output is all-or-nothing.
- **Live quotes, found by their text:** 30 from the sprint log. Each first line must occur exactly once, and each last line is checked. Another 10 come from other live files: five quality-register rows, F14, HRP-027, HRP-030, the tracked R-D46 line for TASK-15050, and `init.sql`'s record comment.
- **The folder guard:** pointed at the W2c template folder, the assembler refused and wrote nothing.
- **Macros:** I added three.
  - `@@R2@@` pastes r2's RQ table, which r3.1 keeps by reference (REF:266).
  - `@@ADJC1@@` pastes the RQ-f, RQ-g and RQ-h rulings. They live in a gitignored file, so they would never reach an agent's worktree otherwise.
  - `@@TXT@@` pastes register rows by their text.
  - W2c's `@@ADJ@@` is dropped, because no W2d brief cites the W2b adjudication.
- **Kept:** the "Co-Authored-By" guard, and the `{{CONVENTIONS.md verbatim}}` and `{{KB verbatim: …}}` placeholders for you.

## 2. Brief contradictions (claim · what the code shows · file:line at `b52b35cf`)

1. **Plan line numbers that moved** (the W2d ledger `:738-752` and the wave row `:211` hold):
   - the day bound `SkemaEndpoints.cs:2090-2125` → `:2108-2243`;
   - its QUAL-BF-001 marker `:2112` → `:2214-2216`;
   - the month read `:397-512` → `:229-736`;
   - the send check `ApprovalEndpoints.cs:2503-2515` → `:2589-2700`, with its customs step at `:2213-2283`;
   - the team overview's flex read `:1286-1287`, `:1450-1455` → `:1279-1292`, `:1450-1460`;
   - the reopen hook `:2155-2168` → `:2156-2177`;
   - `PaidModes` `CustomaryDayEndpoints.cs:45` → `:54`, and its four lock sites (R-D24's numbers) → `:139`, `:201`, `:294`, `:404`;
   - `computeDayDiffs` `useSkema.ts:1167-1190` → `:1172-1201`;
   - the record's CHECK `init.sql:4889-4893`, `:5410-5417` → `:4892-4921`, `:5458-5490`;
   - the QUAL-BF-013 and F14 markers → `HrBackdateWorklistRepository.cs:2190-2191`;
   - the on-behalf save's lock `SkemaEndpoints.cs:2617` → `:2616-2618`.
2. **"The balance summary (`ApprovalEndpoints.cs:1286-1287`…)"** (`PLAN:750`) · Both cited lines belong to the team overview. The summary is in a different file, `BalanceEndpoints.cs:38-472`, which no shared-file row lists.
3. **"P-3 (the served fields)" and "DV-1 to DV-12"** · The plan's P-3 is the draw fingerprint (`:268`); the served fields are r3.1's P-3 (REF:138-145). The plan stops at DV-11; DV-12 is in the sprint log (`SPRINT-150.md:4329`).
4. **A gap: the vacation counter ignores customary days.** `QuotaUseDeriver.cs:193-195` passes the custom as 0. AC-2.13 needs it ("a whole-day custom over a stored vacation re-derives use to 0"), and so does RQ-f's "custom first". The file is in neither TASK-15050's nor TASK-15051's list.
5. **A gap: customs can only be read on a separate connection** (`CustomaryDayRepository.cs:32-49`). So TASK-15051's re-derivation could not see the custom its own transaction just wrote (Block C's R14).
6. **A gap: F14 and QUAL-BF-013 live in a file TASK-15051 does not have.** Both carried upgrades are in `HrBackdateWorklistRepository.cs:2173-2238`; neither its ledger row nor the shared-file row (`:177`) gives it that file.
7. **The parity test cannot be fixed by the test pass.** It sits under `frontend/` (`dayAllocationParity.test.ts:87-92`, `:122-124`), outside `test-qa`'s scope. Only TASK-15052 can update it, which confirms the carry: the stack must merge together.
8. **R-5a-94's reopen half goes away in W3.** The reopen's worklist insert (`ApprovalEndpoints.cs:2176-2177`) is removed by TASK-15071 (`PLAN:778`). I stated this in TASK-15051 to inform its judgement.
9. **An on-screen sentence is false since W2c.** HR's note ends "Ingen beløb ændres endnu" ("no amount changes yet", `HrFactsSection.tsx:36-37`), but an off-change now settles the balance. TASK-15053 rewrites it.
10. **A criterion that may not fit an endpoint (kind b, not substituted).** R11 says "an out-of-scope caller gets 403 for each endpoint". The team overview has no per-employee 403: it simply leaves an out-of-roster employee off the list (`:1149-1153`), and only the role policy answers 403 (`:1532`). Drafted as written, with a lean (ruling 12).
11. **Minor:**
    - `PLAN:202` omits TASK-15051-T, yet the customs row changes (`PayInputsLockCensusTests.cs:1230-1231`);
    - all ten W2c templates are still in the scratchpad, not two;
    - the log's last line says "from master `194ed27c`", while master is `b52b35cf` (a records commit on top).

## 3. What I verified at master

- **The lock census is 21 exclusive and 3 shared.** The customs row still reads `EXCLUDED: customs re-derive quota use from W2d (TASK-15051)`, and the test looks for the literal `Rederive` in the endpoint file (`:1299-1303`).
- **The engine reads `MonthNorm` (`WeeklyTimelineCore.cs:357`) and `PlannedHours` and `CustomaryDayHours` (`AbsenceRule.cs:187-241`). The Backend still uses `DayNorm.ForWeekday` (`DailyNormCalculator.cs:222`).** That is the root of the screen/payslip disagreement this wave fixes.
- **The day bound sums paid absence only, leaves unpaid leave out, and knows no customary day** (`SkemaEndpoints.cs:2196-2203`). It keeps worked hours at 2 decimals (`:2207-2212`), which R-5a-33 requires.
- **M-34's test must use a sick day, not a vacation.** A vacation on a zero-hour day is refused earlier by another check (`SkemaEndpoints.cs:1324-1339`), so the mutation could never turn it red. Drafted that way.
- **The send check refuses an empty closure day today** (`:2278-2280`). A closure day may have any part, not only a whole day (`init.sql:938-958`).
- **`CUSTOMARY_DAY_CHANGE` is already in the revaluation event's vocabulary** (`EntitlementBalanceRevalued.cs:39-41`), so no event file changes.
- **Dates and hand figures, checked:**
  - In 2026, Easter is 5 April, Ascension Thursday 14 May and Whit Monday 25 May (`DanishHolidaysTests.cs:42-43`).
  - May 2026 with the fraction falling from 1.0 to 0.5 on 18 May owes **107.30 h** (10 days × 7.40 + 9 days × 3.70). Master's screen gives **77.70 h**.
  - The June 2026 off/on case gives a flex total of **+8.40 h**.
  - 24 December 2026 is a Thursday, 15 May 2026 a Friday, and cut 4 is not taken.

## 4. Needs a ruling (each drafted as its lean)

1. **TASK-15050's file list is short.** *Lean:* grant `QuotaUseDeriver.cs` (count the custom first), one `(conn, tx)` read in `CustomaryDayRepository.cs` (R14's precedent), and one new "custom of the day" service with its registration in `Program.cs`.
2. **Academic (AC research and teaching) staff.** Their screen shows no daily norm (`DailyNormCalculator.cs:216-220`), while pay settles their flex on the month norm. Their planned day can also diverge: the Backend uses 37 h (`ConsumptionCalculator.cs:87-88`), the engine the configured weekly hours. That divergence is reachable through a position override. *Lean:* one `PlannedHours`/`MonthNorm` call for every norm model, which settles R-5a-19 by construction.
3. **An owner ruling may be overtaken.** S145 Q-1 (the screens use the month-end part-time fraction) conflicts with AC-2.1 and QUAL-226 (screen = payslip when the fraction changes mid-month). *Lean:* use each day's own fraction, because ADR-043 D1 (the owner's later design) and QUAL-226 ("owed to stage 1") supersede Q-1 for this figure. Confirm whether the owner should be told.
4. **What the month read serves for a clock-time custom on a weekday with no office-hours window.** *Lean:* null hours, with the custom still marked; never a silent 0 and never a server error.
5. **TASK-15051's access to `HrBackdateWorklistRepository.cs`.** *Lean:* the customs hand-off's methods only.
6. **Upgrade QUAL-BF-013 now?** *Lean:* yes. Its trigger is fully met, and one computation can decide both whose vacation is recounted and who is listed for HR.
7. **What "a custom without a window" means for a recurring custom.** *Lean:* r2's wording. Every profile in the custom's scope that is in force on its days must have a window on every weekday the custom can fall on.
8. **Does a part-day closure day count as covered at the send check?** *Lean:* no, only a whole-day closure, matching the rule for a paid day off.
9. **Remarks TASK-15050 makes false in `BalanceEndpoints.cs:164-173` and `ApprovalEndpoints.cs:1343-1354`, `:1398-1400`.** *Lean:* TASK-15054 rewrites them, comment lines only, because it edits both files next.
10. **The `shortcut(F12)` marker's trigger reads as met** (F12 is Medium since TASK-15004), in a file TASK-15050 edits. *Lean:* not W2d's work. TASK-15050 keeps the comment true, and you decide the wording at the merge.
11. **Where HR's balance before an off-change comes from.** *Lean:* the balance summary's existing `flexBalance` and `flexBalanceMonth`. No HR-facts route is touched, so QUAL-291 stays as it is.
12. **The 403 criterion for the team overview** (contradiction 10). *Lean:* pin two things: an Employee caller gets 403 from the role policy, and an employee outside a leader's roster is absent from the list.
13. **HR's leaver list.** Its months are not yet approved, so none has a recorded outcome to show (`FollowUpLists.tsx:399`). *Lean:* `LeaverFinalMonthList` gets a fixed Danish note on how flex is settled at leaving, and no figure.

## 5. Departures from the W2c shape

1. **The macro changes** in section 1.
2. **Block C** (the pay-inputs lock rules) goes into TASK-15050 and TASK-15051 and both their test passes, per the plan's list. TASK-15054 states that it takes no lock.
3. **TASK-15050, its test pass and TASK-15052 are drafted as one merging stack**, because of the parity-table carry.
4. **Duties beyond the ledger rows:**
   - TASK-15051 carries F14, QUAL-BF-013, R-5a-85 and R-5a-94;
   - TASK-15053 rewrites the HR note;
   - TASK-15050-T adds a sixth table row (a vacation under a whole-day custom), because otherwise AC-2.13's custom-first rule has no table case.
5. **The test-pass briefs carry hand-worked figures**, labelled as derived from the spec, and the local PostgreSQL 16 evidence method. Docker facts are marked CI-pending.

Files are in C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\w2dbriefs\:
- assemble.js
- tpl\TASK-15050.md (and the seven other templates beside it)
- mkanchors.js, findlog.js and build-assembler.js, the helpers that froze the anchors and passage specs
- before.sha256, the hashes of the 43 earlier briefs

The assembled briefs are in C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\:
- TASK-15050.md and TASK-15050-T.md
- TASK-15051.md and TASK-15051-T.md
- TASK-15052.md
- TASK-15053.md
- TASK-15054.md and TASK-15054-T.md

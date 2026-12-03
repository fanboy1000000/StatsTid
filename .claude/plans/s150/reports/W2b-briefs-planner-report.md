W2B-BRIEFS-PLANNER-REPORT

*Saved verbatim by the Orchestrator on 2026-12-03, from the `planner`'s (Opus 5.5) final message.*

I wrote the five templates and their assembler, ran the assembler from the repo root (exit 0), and the five briefs are in `.claude/plans/s150/`. All 28 earlier briefs (waves 0, 1 and 2a) are byte-identical, checked against hashes taken before the run. I edited nothing under `docs/`, the plan, or any earlier brief, and built or tested nothing.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15030 | 309 | 555 |
| TASK-15030-T | 258 | 458 |
| TASK-15031 | 268 | 479 |
| TASK-15031-T | 221 | 407 |
| TASK-15080 | 212 | 428 |

- **Anchors:** both ends of every quoted range are checked: 96 in the plan, 34 in r3.1, 6 in `docs/AGENTS.md`. A quoted range without a check is refused, and output is all-or-nothing.
- **Sprint-log quotes:** eight, each found by its own text and checked on its last line. They are the M-ID and R-5a-29 rulings, wave 1's "red locally" precedent, R-D36's carry, the owner's "told" sentence, R-5a-118's carry, Fable's NOTEs on TASK-15021, and R-5a-113's signing rule. I quote nothing from the CI-W2a section, because you rewrite it when the run completes.
- **The folder guard:** pointed at the wave-2a template folder, the assembler refused and named the seven files it found.
- **An added check for TASK-15080:** the assembler refuses to write anything if the oracle's brief contains payslip-text markers such as `record|demo_styx` or `closing=` followed by a number.
- **Placeholders:** `{{CONVENTIONS.md verbatim}}` and the `{{KB verbatim: …}}` placeholders are left for you.
- **Commit instructions:** each one says "ended with your own harness attribution line (R-5a-113)" and names no model.

## 2. Brief contradictions (what the brief or plan says · what the code shows · master's lines)

1. **"W0 to W2a moved some plan line numbers."** The plan file has not changed since `c22c2864`, so its own line numbers hold. What moved are the code lines it cites:
   - the marker: `WeeklyTimelineCore.cs:154` → `:169`;
   - the credit loop: `:331-342` → `:346-379`;
   - the overtime thresholds: `:194-195` → `:209-210` (census row `:891`);
   - the core's one read of the old central cap, `MaxFlexBalance` (census A says `:352`) → `:389`;
   - the demo cap: `ConfigStageSeed.cs:25` → `:26`. r3.1's `:32-41` and `:51-75` are now `:34-42` and `:52-76`;
   - `init.sql`: the 1:1 action's CHECK `:928` → `:874`; the credit basis `:942` → `:888`; the `ON_REQUEST` CHECK `:995` → `:943`; the eighteen local settings `:923-942` → `:869-888`;
   - the marker census: the plan counted 12 files for v3 (`:328-330`). The v4 census today is 25 lines in 16 files, 2 in `src` and 14 in tests.
2. **"R-5a-120 carries the 5 June marker NOTE."** R-5a-120 (`SPRINT-150.md:3861-3866`) carries no marker item. The NOTE is Fable's on TASK-15021 (`.claude/reviews/S150-TASK-15021-5a-reviewer-c1.md:54-58`, summarised at `SPRINT-150.md:3767`), and the marker move is the ledger's own (`PLAN-s150.md:714`). I drafted it from those two sources; nothing changes.
3. **"The W2d row for TASK-15080 (`:791`)."** `:791` is in the W4 table, marked "dispatched in W2"; the W2d wave row that names it is `:211`. Nothing changes.
4. **"The loader bounds the fraction to (0, 1]."** The timeline route already refuses a fraction outside that range (`RuleRegistry.cs:478-479`). Only the absence route and the legacy routes are unbounded (`AbsenceRule.cs:113-115`; `RuleRegistry.cs:346-366`), so the brief targets those.
5. **The manifest-freezing obligation is already met.** The adjudicator said it had not checked this. The record of each month already stores the window list and the credit basis inside the frozen configuration (`PlanInputs.cs:256-263`; `AgreementRuleConfig.cs:112-116`) and the fraction on each piece (`PlanInputs.cs:180`). The G4 golden carries all three, and a replay sends the frozen configuration (`PlanInputs.cs:95-103`). TASK-15030's duty is therefore only to read those three from the request and nowhere else, and to say where.
6. **The census gives TASK-15030 the core's one `MaxFlexBalance` read** (`:879`). That read feeds the settlement step, and `FlexBalanceRule.cs` is "15031 only" (`:191`). The brief therefore has TASK-15030 keep one read and TASK-15031 remove it. The W3 retirement check is unaffected.
7. **A gap in the plan, not just a stale line** (question 1 below). Payroll sends the engine neither the frozen customary days nor flex membership (`PeriodCalculationService.cs:5472-5489`, `:5383-5391`), and no task in W2b to W2d is given that job.
   - Without it, the engine work of TASK-15030 and TASK-15031 never reaches pay.
   - CI-W2's demo payslips would then credit nothing on 24 December or 5 June, and would disagree with TASK-15080's hand figures.
8. **A W2c gap, found while drafting.** The "pay 1:1 above the cap" option has no spelling anywhere. The profile's writer accepts only `FORFEIT` (`ConfigResponses.cs:115`; `ProfileAlignmentValidator.cs:95`), and TASK-15040's row adds the new value to the database check only (`:727`). Even after W2c, no institution could actually choose 1:1.
9. **The plan itself quotes an old demo payslip line** (BC-12, `PLAN-s150.md:1359-1361`), and census A § 7 describes the old payslips' contents. P-4's list of files the oracle may not read names neither, so I added both to TASK-15080's list (question 6).

## 3. What I verified at master

- **The calendar functions:** `MonthNorm`, `PlannedHours` (including its refusal of an unknown basis), `DayAllocation`, and `DanishCalendar.IsHoliday`, which rebuilds the year's holiday list on every call (`:92-93`).
- **The engine:** the weekly core, `FlexBalanceRule`, `AbsenceRule`, `RuleRegistry`, `SupplementRule`, the engine's routes, and the two request contracts.
- **The frozen W1 inputs:** the per-piece membership and the day-after value (`PlanInputs.cs:196-215`), the membership timeline, the frozen customary days, and the nine local settings with their CHECKs.
- **The hand-worked values in the test briefs:**
  - **June 2025** has 21 weekdays; Whit Monday (9 June) is a holiday, so the norm is 20 × 7.40 = 148.00 h. With 154.00 h worked the month closes at +6.00 h. Today the engine gives 155.40 h and −1.40 h, plus 3 h of overtime at 50 % and 3 h at 100 % for the week of 16–22 June.
  - The **custom, part-day, office-hours and off-scheme cases** each check out by hand.
  - **The twelve fixtures for TASK-15031** each satisfy the balance identity: closing = opening + delta − cap-removed − exit-forfeited + exit-deficit.
- **TASK-15080's inputs:**
  - the generator command matches PIN-1's (`Program.cs:91` against `DemoWorldPayRun.cs:52`);
  - the command's default output paths would overwrite the committed seed and the tracked demo manifest (`Program.cs:82-84`), so the brief forces both outputs outside the repo;
  - the profile fraction defaults to 1.000 (`init.sql:497`);
  - the weekly norm is 37 h for AC, HK and PROSA;
  - the demo's only local setting is the 37 h cap.
- **The test censuses:**
  - **For TASK-15030-T:** 40 test files name the weekly core, overtime or supplement terms (25 Unit, 15 Regression), and the v4 marker appears on 23 test lines in 14 files.
  - **For TASK-15031-T:** 15 test files pin the automatic payout or the old cap.
  - **Remarks outside the task's own files:** 20 hits for TASK-15030 and 21 for TASK-15031.
- **No brief obligation in the plan** (`:805-826`) names a W2b task.

## 4. Needs a ruling (each drafted as its lean, marked "follow the dispatch ruling")

1. **Who makes payroll send the customary days, the membership and the day-after value to the engine.**
   - **Lean:** TASK-15043 in W2c, which already edits payroll's flex settlement; add one line to its brief.
   - W2b builds the engine side as optional inputs. Until TASK-15043 merges, master's payroll credits no customary day and treats everyone as on the scheme. That is safe because no month is recorded outside tests, the same reasoning used at `SPRINT-150.md:511`.
   - **Alternatives:** a payroll fallout task (TASK-15091) inside W2b, which costs one more task and review; or extending TASK-15030 into payroll's file, which is a cross-domain edit.
2. **How a part-day customary day is credited.**
   - **Lean:** a "from 12:00" day is the office-hours window left after that time, × the person's fraction (the same scaling R-D36 uses), refused if the weekday has no window. An "N hours" day is N × the fraction.
   - **Alternative:** r2's literal wording, which does not scale the window. A half-timer would then get a whole day off from a half-day custom.
   - The demo has no part-day customs, so the payslip pin is unaffected.
3. **When a minus-cap breach is measured.**
   - **Lean:** at the month-end cap test of the last stretch. A balance below zero at an exit is recorded as the exit deficit, not as a breach.
   - **Alternative:** sum it over every cap test, as removed hours are summed.
4. **The 1:1 cash action's spelling.**
   - **Lean:** `PAY_1_1`. TASK-15040 and the profile's writer must adopt the same spelling (contradiction 8).
5. **May TASK-15030 and TASK-15031 rewrite `AgreementRuleConfig.cs:83-90` (comment only)?** The remark says "Nothing reads them for pay yet", which their changes make false.
   - **Lean:** yes, each for the settings it reads.
   - **Alternative:** you fix it as a merge item.
6. **TASK-15080's wider list of things it may not read.**
   - **Lean:** yes: the whole sprint log, your whole scratchpad except the folder you give it, the plan file, and census A.
   - Your scratchpad holds golden diffs and drafts of sprint-log text that could show it the answers.

## 5. Departures from the W2a shape

1. **No Block C** (the pay-inputs lock block). W2b changes no lock; each gate re-reads the 21-exclusive / 3-shared census.
2. **No sprint-log quotes in TASK-15080's brief.** It also may not open the plan; every plan line it needs is pasted in.
3. **The payslip-text check** on TASK-15080's brief (section 1).
4. **`DayAllocation.cs` (comment only) is authorised for TASK-15030 by R-5a-118's carry.** It is outside the ledger's file list but inside the rule-engine role's own scope.
5. **Both test passes gain facts their ledger rows do not name**, under Block B's "a test for a case your change reaches".
   - **TASK-15030-T:** planned hours in the engine, the off-scheme day, the AC research and teaching staff on the month norm, the loader, and closure days.
   - **TASK-15031-T:** the cap outcomes, the order at an exit, the daily cap, the old cap no longer read, and the wholly off-scheme month.
6. **Two of my readings, stated as such in the briefs:**
   - predicates (i) and (ii) as engine facts, read through the rule that an exit sits in the month holding the last day on the scheme;
   - the legacy single-period routes moving with the new core, under S145's one-arithmetic-path rule.
7. **TASK-15030 may be dispatched before CI-W2a is green**, as you instructed; it still merges only after. The ledger's "Depends on" literally says "CI-W2a read" (`:714`), and the brief cites the wave gate (`:208`).
8. **TASK-15031 and its test pass were drafted before TASK-15030 exists.** They point to TASK-15030's report for its exact member names, and take their test baselines from the dispatch prompt.

Files are in C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\w2bbriefs\:
- assemble.js
- tpl\TASK-15030.md (and the four other templates beside it)
- mkanchors.js, the one-off helper that wrote anchors.txt
- build-assembler.js, which splices anchors.txt into assemble.js
- before.sha256, the 28 hashes of the earlier briefs

The assembled briefs are in C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\:
- TASK-15030.md
- TASK-15030-T.md
- TASK-15031.md
- TASK-15031-T.md
- TASK-15080.md

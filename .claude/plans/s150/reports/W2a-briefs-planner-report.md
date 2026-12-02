W2A-BRIEFS-PLANNER-REPORT

*Saved verbatim by the Orchestrator on 2026-12-02, from the `planner`'s (Opus 5.5) final message.*

I wrote the seven wave-2a templates and their assembler and ran the assembler from the repo root (exit 0). The seven assembled briefs are in `.claude/plans/s150/`. I checked all 21 wave-0 and wave-1 briefs there against hashes taken before the run, and every one is byte-identical. I edited nothing under `docs/`, the plan, or any earlier brief, and built or tested nothing.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15020 | 157 | 336 |
| TASK-15021 | 214 | 390 |
| TASK-15021-T | 193 | 364 |
| TASK-15022 | 249 | 478 |
| TASK-15022-T | 191 | 400 |
| TASK-15023 | 201 | 421 |
| TASK-15023-T | 193 | 435 |

- **Anchors:** both the first and last line of every range a brief quotes are checked: 86 in the plan, 21 in r3.1, 8 in `docs/AGENTS.md`. The assembler also refuses to paste any quoted range that has no check.
- **Sprint-log quotes:** found by their own text, never by line number, and checked on their last line every run. There are eight: rulings M-ID, R-5a-29, R-D14, R-D22 and R-D29; the CI-M0 lesson; wave 1's "red locally until its test pass lands" precedent; and the wave-rule note.
- **The folder guard:** I pointed the assembler at the wave-1 template folder and it refused, naming the nine files it found. It also builds all seven briefs before writing any, so one bad template writes nothing.
- **Placeholders:** `{{CONVENTIONS.md verbatim}}` and the KB placeholders are left for your dispatch assembler. ADR-043 is 114 KB, so your assembler will turn it into its "read in full" pointer.

## 2. Brief contradictions (what the brief or plan says, what the code shows, master's lines)

1. **"W0 and W1 moved some W2a line numbers."** None moved. Every W2a line the plan cites is the same at master as at `5b557e1e`. That covers the send check (`ApprovalEndpoints.cs:2503-2515`, the table read at `:2507`), `SupplementRule.cs:56`, the old holiday list, all of the demo generator's lines, `init.sql:165-170` and its seed rows from `:364`, the eight test helpers, `AllocatedMonthTests.cs:13` and both pin files. The only changes since `5b557e1e` in those paths are `DayAllocation.cs` (new in W0) and `init.sql` below line 980.
2. **R-D29's and your brief's line numbers are slightly off.**
   - In `SqlEmitter.cs` the two notes are the blocks `:197-203` and `:224-230`; R-D29 says `:198-203` and `:226-230`.
   - In the generated seed they are `:7293-7299` and `:7321-7327`; your brief says "around :7295-7300" and ":7325-7329".
3. **"`PLAN-s150.md:1088`, wave rule 1"** (your brief, and the sprint log's line 3123). Line `:1088` is CI-W2a's row. The rule is at `:132-134` and in CI-W1's row at `:1087`. The briefs cite those.
4. **"The retirement censuses `:865-934` (`DanishPublicHolidays`, `danish_public_holidays`)."** That section only covers wave 3's terms. Neither W2a term has a census or a place in the final retirement search. So the `-T` briefs carry their own check: after W2a, a search for both names finds nothing in code, tests, tools or the database script.
5. **"`DanishPublicHolidays.cs` retires (its one reader moves)"** (`:700`). There is one production reader, but it uses the class twice: `SupplementRule.cs:56` and `:69` (its weekend test). Three test files also use it:
   - `DanishPublicHolidaysTests.cs`, which the plan names;
   - `Adr032RevaluationTests.cs:282`, which no ledger row names and which stops compiling when the class goes;
   - a comment at `DayNormTests.cs:117`.
   Deleting the class therefore breaks the Unit and Regression test projects until TASK-15021-T lands. I drafted that as the expected state of TASK-15021's local gate, using wave 1's precedent: the implementer's branch is red until its test pass lands, and the two merge as one, so master is never red.
6. **The holiday-table search finds 19 hits at master, not just `tests tools`.** One is outside the plan's census and outside every W2a task's files: a comment in `frontend/e2e/helpers/dates.ts:146-158` that names the table (question 8).
7. **R-D14 sent the golden file's two note lines (`golden-legacy-smoke.sql:157`, `:174`) to TASK-15045 in W2c.** But that golden is produced by the same code R-D29 has TASK-15022 rewrite, so it moves in W2a. I drafted TASK-15022-T to re-capture it by running the generator, with a diff that must be exactly those two note blocks.
8. **r3.1 expects the demo's stored goldens to change with the moved absences and the skipped work** (REF:119). They do not.
   - The committed seed holds no activity; absences and work are loaded later through the API (`99-demo-seed.sql:8-11`).
   - The demo manifest golden covers May 2026, which has no absence on a holiday and no paid customary day.
   So the seed changes only in R-D29's two note blocks, and the only golden that moves is `golden-legacy-smoke.sql`, in those same blocks. Any other changed line is drafted as a STOP.
9. **Comments outside TASK-15022's files that its change makes false**, reported for a ruling (questions 5 and 6):
   - `StatsTid.DemoSeed.csproj:35-39`: "references exactly ONE type";
   - `ConfigStageSeed.cs:11-15`: "Why the rows change no pay is stated at each section head".
   A third, the local-profile note at `SqlEmitter.cs:174-180`, was already made false by wave 1 but is not in R-D29 (question 7).
10. **The demo builds its customary days after it fills in work** (`DemoGenerator.cs:125-130` comes after `:116-123`). The work builder needs them first. I drafted the reorder; it draws no random number and leaves the emitted SQL unchanged.
11. **Block C's own header covers "a transaction that takes the employee- lock".** The send command takes that lock as its first statement (`ApprovalEndpoints.cs:2295`), yet TASK-15023 is not in Block C's task list. I pasted Block C into both 15023 briefs with its one-line negative: "your edits change no lock".
12. **The plan gives TASK-15023 no never-extras row, and gives TASK-15021-T no fact for the planned-hours function.** I drafted both: the never-extras from the invariants, and the facts under Block B's "a test for a case your change reaches".
13. **ADR-043 D9 still cites S147's line numbers** (for example the send check "at `ApprovalEndpoints.cs:2119`"). The briefs warn about this where ADR-043 is pasted.

## 3. What I verified at master

- **The two censuses:**
  - **`DanishPublicHolidays`:** 19 hits outside `docs/` and `.claude/`.
    - Source, 3 lines (TASK-15021's): the class itself, `SupplementRule.cs:56` and `:69`.
    - Tests, 16 lines (TASK-15021-T's): 14 in `DanishPublicHolidaysTests.cs`, plus `DayNormTests.cs:117` and `Adr032RevaluationTests.cs:282`.
  - **`danish_public_holidays`:** 19 hits.
    - TASK-15023: `ApprovalEndpoints.cs:2507` and `init.sql:165`, `:364`, `:379`, `:394`.
    - TASK-15023-T: the eight Regression helpers.
    - TASK-15022-T: `DanishHolidaysTests.cs:9` and `AllocatedMonthTests.cs:13`.
    - TASK-15022: `AllocatedMonthBuilder.cs:14`, `DanishHolidays.cs:9` and `:13`.
    - No W2a task: the frontend e2e comment.
- **Baselines and the lock census:** the briefs use wave 1's gate counts (build 0 errors / 146 warnings, Unit 2067, DemoSeed 180, Regression without Docker 186). The pay-inputs lock census is 21 exclusive and 3 shared; every brief whose gate runs it says W2a must not move it.
- **The expected values, worked by hand:**
  - June 2026 = 22 working days, 162.80 h;
  - June 2025 = 21 − 9 June = 20 days, 148.00 h;
  - March 2026 = 22 days, 162.80 h;
  - April 2026 = 22 − 2, 3 and 6 April = 19 days, 140.60 h;
  - December 2027 = 23 days, 170.20 h, because 25 and 26 December fall on a weekend (the case mutation M-22 must break);
  - Store Bededag 2023 is 5 May; Easter 2027 is 28 March;
  - the move-pass test dates in December 2025 check out.
- **Constraints the briefs now state:**
  - **The move pass must fail with `InvalidOperationException`.** `DemoPinSeedSelectionTests.cs:47-58` catches exactly that type when it rules a seed out; any other type would crash it.
  - **The two pinned worlds must be written out as literals** in the DemoSeed tests. `PinnedWorld` is internal to the Regression project, which the DemoSeed test project cannot see.
  - **The move log cannot go on the manifest or the dataset.** Neither file is TASK-15022's, and a manifest member would break `pre-s127-legacy-smoke.manifest.json`, which must never be regenerated (`LegacyUnchangedByS148Tests.cs:20`).
  - **The customary-day test is the one function payroll already uses** (`CustomaryDayPrecedence.Select`), matched on the exact organisation (R-D22), with voided customs skipped.
- **No per-task brief obligation names a W2a task** (`:805-826`). Each brief says so.

## 4. Needs a ruling (each with my lean)

1. **TASK-15021: what a day of paid absence is worth for a part-timer at an institution with office hours** (ADR-043 provisional item 14). **Lean:** the weekday's office window × the person's part-time fraction, rounded to 2 decimals. Otherwise a half-timer's sick day would be credited a full window, more than their own day is worth.
2. **TASK-15021: a weekday with no office window under the office-hours setting.** **Lean:** fall back to the ordinary daily norm (§ 7 nr. 2) for that weekday.
3. **TASK-15023: which organisation and agreement decide whether a customary day covers a day.**
   - **Lean:** the ones in force on that day, from the dated profile (`IEmploymentProfileResolver`). Payroll credits customary days under exactly those keys (`PeriodCalculationService.cs:1388`, `:1439-1449`), so the send check and pay always agree. A day with no profile, or a gap in the records, counts as not covered, never a server error.
   - **The alternative:** the send row's own keys (today's organisation, and the agreement at the start of the month). It is simpler, but in a month with a transfer it can disagree with pay.
4. **Merge order inside W2a.** **Lean:** TASK-15023's stack merges before TASK-15022's. In the other order, master could not load a demo December between the two merges, and only Docker would show it, so no local gate would catch it.
5. **Authorize `StatsTid.DemoSeed.csproj:35-39` (the comment only) for TASK-15022.** **Lean:** yes, as R-D29 did for `SqlEmitter.cs`.
6. **Authorize `ConfigStageSeed.cs:11-15` (the comment only) for TASK-15022.** **Lean:** yes.
7. **The local-profile note at `SqlEmitter.cs:174-180`.** **Lean:** add it to R-D29 now, since it is the same file and the same regeneration, so the golden moves once instead of twice. The alternative is to leave it to TASK-15045, which rewrites that block in W2c anyway.
8. **The frontend e2e comment `frontend/e2e/helpers/dates.ts:146-158`.** **Lean:** you fix it at TASK-15023's merge, as you did wave 1's merge items. The alternative is to carry it to a W2d `ux` brief.

All eight are drafted into the briefs as the lean, each marked "follow the dispatch ruling".

## 5. Departures from the W1 shape

1. **A new `@@AGENTS:a-b@@` macro** pastes each role's definition from `docs/AGENTS.md`. For `backend-infrastructure`, which that file does not define, it pastes the note saying the scope lives in the plan.
2. **Every quoted range is checked at both ends**, not mostly the first line, and an unchecked range is refused. Output is all-or-nothing.
3. **Each gate carries one line on wave 1's shared build lock**, used only if the dispatch prompt names it.
4. **Block C is pasted into TASK-15023 and TASK-15023-T** (contradiction 11).
5. **TASK-15021-T gains facts the plan's row does not name:** the planned-hours function, and one F fact that timed work on 5 June no longer earns a holiday supplement.
6. **TASK-15022-T re-points the coverage tests,** not just the comment at `:13`.
7. **TASK-15023-T's census of send tests is wider than "June months leaning on Grundlovsdag":** it covers every send the change reaches (20 files at master).
8. **CI-M0 colour-table duty:** W2a's plan mutations (M-17, M-18, M-21, M-22) all run locally, so only TASK-15023-T carries the colour table, and only for a Docker mutation of its own.
9. **TASK-15020 has no paired pass** and is bound by Blocks A, B and G only.

Files are in C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\w2abriefs\:
- assemble.js
- tpl\TASK-15020.md (and the six other templates beside it)
- mkanchors.js (the one-off helper that wrote the frozen anchor list into assemble.js)

The assembled briefs are in C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\:
- TASK-15020.md
- TASK-15021.md
- TASK-15021-T.md
- TASK-15022.md
- TASK-15022-T.md
- TASK-15023.md
- TASK-15023-T.md

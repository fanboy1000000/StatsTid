*Saved verbatim by the Orchestrator on 2026-12-03, from the `planner` agent's final message (the harness refused the agent's own report write).*

I wrote ten templates and an assembler, and ran it from the repo root (exit 0). The ten W2c briefs are in `.claude/plans/s150/`. Of the 33 earlier briefs, 32 are byte-identical to the hashes I took before any write. The 33rd, `TASK-15031-T.md`, changed because you committed `32959e3b` (TASK-15031 returned, R-D51 appended) while I was drafting. It equals HEAD; I never touched it. I edited nothing under `docs/`, the plan or any earlier brief, and built or tested nothing.

**`REPORT.md` was not saved:** the harness refused the write (agents may not write report files). This message is the report.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15040 | 239 | 482 |
| TASK-15040-T | 195 | 401 |
| TASK-15041 | 243 | 533 |
| TASK-15041-T | 213 | 459 |
| TASK-15042 | 161 | 357 |
| TASK-15043 | 271 | 574 |
| TASK-15043-T | 257 | 521 |
| TASK-15044 | 199 | 397 |
| TASK-15044-T | 193 | 398 |
| TASK-15045 | 182 | 363 |

- **Anchors:** both ends of every quoted range are checked: 131 in the plan, 28 in r3.1, 12 in `docs/AGENTS.md`, 10 in the W2b adjudication. No range ends on a blank line. A range nobody anchored is refused, and output is all-or-nothing.
- **Sprint-log quotes:** 23, each found by its own first line (it must occur exactly once) and checked on its last line. They are G1-R, R-5a-62, R-5a-69, R-5a-77, R-D16, R-D17, the TASK-15044 carry, Fable's NOTE 3, the three TASK-15045 carries, R-D43, R-D46, DV-12, the told 1:1 sentence, TASK-15030's found-not-fixed item 4, R-5a-127's carry, the M-19 note, R-D48, R-D50's carry, M-ID, R-5a-29, wave 1's "red locally" ruling, and R-5a-113. Nothing is quoted from CI-W2a or any PIN-1 text.
- **The folder guard:** pointed at the W2b template folder, the assembler refused and wrote nothing.
- **Two added guards:** an `@@ADJ@@` macro pastes the adjudication, which is gitignored and so never reaches a worktree. The adjudication's "W2c briefs and the plan's ledger rows" section is pasted whole into the six briefs it binds. The assembler also refuses any brief containing "Co-Authored-By", so no brief can dictate a commit trailer.
- **Placeholders:** `{{CONVENTIONS.md verbatim}}` and the `{{KB verbatim: …}}` lines are left for you.

## 2. Brief contradictions (claim · what the code shows · file:line at `a2c5b9a3`)

1. **"Master is `a2c5b9a3`"** · HEAD moved twice during my run, to `78aca47d` and then `32959e3b`; both are records-only commits. I cite `a2c5b9a3`'s lines.
2. **Plan code lines that moved:**
   - `init.sql`'s two CHECK places: `:4889-4893` → `:4849-4853`, and `:5410-5417` → `:5369-5377`.
   - The cap columns: `:915` → `:861`; `:1507` → `:1465`; `:1709` and `:1748` → `:1667` and `:1706`; seeds → `:1731` and `:1740-1741`; `:2690-2691` → `:2650-2651`. Ten `agreement_configs` INSERTs also name the cap (`:1584-1638`).
   - The overlay's legacy cap: `:206-246` → `:249`, `:268-285` and `:308`, inside `:236-354`.
   - The walk: `:253-292` → `:249-293`; the ledger record type `:459-467` → `:459-471`; case 4c `:371` → `:372-373`.
   - The demo emitter's insert: `:181` → `:182`.
   - The export event's members: `:43-59` → `:38-61`.
   - The recheck: `:1935-1945` → `:2173-2260`.
3. **"The 25 other `src` files"** (`PLAN-s150.md:729`) · TASK-15041 has 24 files and 106 lines: 23 plus the migrator. The census (`:879`) gives `FlexBalanceRule.cs` and `WeeklyTimelineCore.cs` to W2b.
4. **The test census, "78 files, 254 lines"** (`:730`, `:881`) · there are 87 files and 269 lines at master. They include the G1 and G4 goldens and two frozen PreWaveOne fixtures.
5. **A cap occurrence r3.1's table misses** · `init.sql:1275` is a legacy settings seed row with the key `MaxFlexBalance`. The retirement search allows only a retirement remark in `init.sql`, so this row would stop the check. No test reads it, so TASK-15041 deletes it.
6. **"ADR-043 D8 (the leaver)"** · D8 is the overtime account (`ADR-043:393`). The flex leaver is D6 (`ADR-043:358-363`), and provisional item 8 cites D6. I drafted from D6.
7. **R-5a-69 gives the leaver pin to TASK-15041-T** · that task retires caps and has nothing to do with exits. The ruling's own text cites TASK-15031's ledger row (`:716`). I drafted it as ruled (question 8 below).
8. **"TASK-15043-T sets them through the profile writer"** · R-D43 (`SPRINT-150.md:4283-4287`) does not mention the test pass. The profile writer holds the caps and the 1:1 action, not customary days or membership, which have their own writers. The adjudication requires the 1:1 action through the profile writer (`adjudication:149`). I drafted each input through its own writer.
9. **"The record reader"** (TASK-15044's file) · it is `PayrollExportRecordRepository.ReadFlexLedgerRecordsAsync` (`:128-151`), in a file TASK-15043 also edits. The shared-file table does not list that file. The two merge one after the other, so I split the file by method.
10. **The carried admission builder needs a file TASK-15044 does not have** · it means editing `PeriodCalculationService.cs`'s admission (`:1082-1102`) and under-lock recheck (`:1128-1179`). That file is not on TASK-15044's ledger row or its shared-file row (question 12).
11. **A gap: the new CHECK breaks test data and the test copy of the schema** · 37 test files insert export records, and 11 write balances (for example `FlexLedgerSeed.cs:30-70`). The test harness also keeps its own copy of the table's definition (`PayrollExportRecordsTestSchema.cs:21-41`), which a Docker drift guard compares with `init.sql`. The plan names neither, so I drafted both into TASK-15040-T.
12. **A gap: the membership text needs one exact format** · the test seeds (TASK-15040-T), the builder (TASK-15043) and the comparison (TASK-15044) must write and read the same text. The plan fixes it only by REF:186's example, so I made it TASK-15040's documented column format.
13. **Two small line omissions in TASK-15045's area:**
    - the demo seed test's expected row (`ConfigStageSeedingTests.cs:102`) also names the column; the ledger cites `:28` only;
    - making `Fill`'s rule required breaks six test call sites in `AllocatedMonthTests.cs` (`:273`, `:286`, `:287`, `:296`, `:315`, `:345`);
    - a seventh culture-formatting site exists at `DemoLoader.cs:520`.
14. **The stale-month refusal's sentence will be incomplete** · `FlexLedgerOpening.cs:400-404` lists its causes ("a month before it was corrected, or the employment dates changed"). A changed membership history is a new cause. I drafted TASK-15044 to widen the sentence, still fixed and value-free.
15. **The W2b report called the demo manifest "tracked"** · it is gitignored (`.gitignore:51`).

**Checked and holding:** every line the adjudication cites (`ConfigResponses.cs:14`, `:107`, `:115`; `ProfileAlignmentValidator.cs:86`, `:95`; `ProfileTestSchema.cs:92`; `profileSettingsCopy.ts:102`; `init.sql:874`); the customs editor checking no windows (`CustomaryDayEndpoints.cs:593-612`); `Program.cs:95`; and all six `DemoGenerator.cs` lines.

## 3. What I verified at master

- **What payroll does today when the engine refuses a month with a 400:** it refuses the whole month under S145 ruling R-6. It produces no manifest, no lines and no record, and the host answers 422 with a fixed message (`PeriodCalculationService.cs:1760-1810`). The engine's own sentence is only logged (`:5495-5512`, `:5543-5560`). This is the visible refusal TASK-15043 must keep.
- **Who uses the 1:1 action's value:** `init.sql:874`, `ConfigResponses.cs:115`, `ProfileAlignmentValidator.cs:95`, `profileSettingsCopy.ts:102`, and the generated `api-types.ts:6451`.
- **The audit view already shows the events' flex values:** `PayrollExportGeneratedAuditMapper.cs:35-45` and `RetroactiveCorrectionRequestedAuditMapper.cs:33-40`.
- **The demo:** its seed writes no export record, so it cannot meet the new CHECK. The legacy-golden check strips the profile section by its insert line, so changing that section keeps it green.
- **Dates and hand values:**
  - 20 Feb 2026 is a Friday and 31 Mar 2026 a Tuesday.
  - March 2026's norm is 162.80 h and April's 140.60 h.
  - The OK24 → OK26 chain closes March at 10.00 (2.00 forfeited) and April at 15.00.
  - Every exit fixture satisfies the identity: closing = opening + delta − cap-removed − exit-forfeited + exit-deficit.

**Members I depend on, written "per TASK-15031's contract" for you to reconcile.** Its report now exists, and it matches the drafts:
- the nine flex results: `CapState`, `CapRemovedHours`, `Exits` (`FlexExit {Date, Kind, Balance}`, in `FlexEvaluationResponse.cs`), `ExitForfeitedHours`, `ExitDeficitHours`, `LastExitKind`, `LastExitDate`, `MinusCapBreachHours`, `DailyCapExcessHours`;
- the day-after input: `EvaluateTimelineRequest.OnFlexSchemeDayAfter` (`onFlexSchemeDayAfter`);
- the 1:1 value `PAY_1_1`, with `FlexPayouts` now a list;
- R-D50: the cutoff is kept and decides the leaver's exit.

One mismatch: TASK-15031-T may rename the 14 Docker tests TASK-15030-T re-pinned (WP4's leaver now exits). Each W2c test-pass brief says to use the names at its base.

## 4. Needs a ruling (each drafted as its lean)

1. **Is `EXCEPTION` an allowed cap state in the CHECK now?** *Lean:* no. Only W2e writes it, and `init.sql:864-868`'s convention leaves out values nothing writes yet; TASK-15060 adds it if W2e is built.
2. **What the correction event carries.** *Lean:* the record's values after the correction only. The values before are already on the event that wrote them; the before-and-after pattern used for the balances would double nine members.
3. **A gap between two merges where Docker exports fail.** After TASK-15040 merges and before TASK-15043 merges, master's export writes ledger records without a cap state or membership text, so the new CHECK refuses them. *Lean:* accept it and say so in both briefs, because nothing runs Docker in between. The alternative, by R-D31's precedent, is to merge TASK-15040 and TASK-15043 as one stack after the retirement stack.
4. **Nobody updates the audit view for the new event members.** *Lean:* TASK-15043 extends the two audit mappers, as S146's payroll task and TASK-15004 did. That adds two files to its list.
5. **The "Flex balance auto-payout" wage-type description** (`init.sql:260-262`, `:334-336`). Your carry file names TASK-15040, but that section is outside its label and its role. *Lean:* grant TASK-15040 the six description strings only, otherwise make it a merge item.
6. **How the migrator records a dropped `MaxFlexBalance` key.** *Lean:* as `DROPPED_INFORMATIONAL`, counted with the informational keys. That needs no schema change; a new action would change two CHECKs and add a counter.
7. **The two frozen PreWaveOne fixtures still contain the retired fields, and the W3 allow-list misses them.** *Lean:* add them to allow-list entry 1 by name ("stored payloads still deserialise"). Editing them would undo R-5a-63.
8. **R-5a-69's pin in TASK-15041-T.** *Lean:* keep it as drafted, as an engine test, with the payroll half end to end in TASK-15043-T. Alternatively move it to TASK-15043-T: TASK-15031-T's fact 5 already pins a 17 June leaver.
9. **An on-screen sentence is false today.** Every profile flex setting says it is "not yet used in any calculation" (`profileSettingsCopy.ts:8-10`), but pay has used them since W2b. *Lean:* TASK-15042 rewrites it, with its test literal.
10. **Two remarks TASK-15043 makes false are outside its files** (`PlanInputs.cs:196-204` and `:265-272`). *Lean:* a comment-only authorisation, by R-D44's precedent.
11. **Should the 422 say why a month with a clock-time customary day and no office hours was refused?** *Lean:* no. Keep R-6's fixed message and the logged sentence; RQ-g prevents the state at the source in W2d.
12. **TASK-15044's access to `PeriodCalculationService.cs`.** *Lean:* the two methods only, plus `FlexLedgerWriteFor`'s recheck closure if the timeline must ride it.
13. **TASK-15045's extra files.** The carried items need `Program.cs`, `DemoGenerator.cs`, `AllocatedMonthBuilder.cs` and the six test call sites. *Lean:* grant those, plus `DemoLoader.cs:520` and one new culture test file.
14. **Who fixes `FlexLedgerOpening.cs:131-135`** (it names the retired `GetPayoutLineItem`). Your carry says TASK-15043, but the file is TASK-15044's. *Lean:* TASK-15044; that is how it is drafted.

## 5. Departures from the W2b shape

1. The new `@@ADJ@@` macro and the "Co-Authored-By" guard (section 1).
2. **Block C appears only as TASK-15041's one-line negative** ("your edits change no lock"). No W2c task takes a lock; every gate re-reads the 21 exclusive and 3 shared sites.
3. **TASK-15045 has no paired test pass.** It edits its two test files itself, by its label.
4. **Duties beyond the ledger rows,** under Block B's "every test and fixture it breaks":
   - TASK-15040-T repairs the test seeds and the harness copy;
   - TASK-15044 widens the refusal sentence;
   - the test-pass briefs carry R-D48's list of 14 facts.
5. **Edits after TASK-15031 returned** (`32959e3b`), limited to what I could verify at master:
   - the wage-type description became a ruling point (question 5);
   - `FlexLedgerOpening.cs:131-135` went into TASK-15044's remarks;
   - "membership and the day-after value always travel together" was added to TASK-15043;
   - the rename note on the 14 tests was added to every test-pass brief.
   
   Member names were not substituted; that reconciliation stays with you at dispatch.

Files are in C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\w2cbriefs\:
- assemble.js
- tpl\TASK-15040.md (and the nine other templates beside it)
- mkanchors.js, the helper that wrote anchors.txt
- build-assembler.js, which splices anchors.txt into assemble.js
- before.sha256, the 33 hashes of the earlier briefs

The assembled briefs are in C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\:
- TASK-15040.md and TASK-15040-T.md
- TASK-15041.md and TASK-15041-T.md
- TASK-15042.md
- TASK-15043.md and TASK-15043-T.md
- TASK-15044.md and TASK-15044-T.md
- TASK-15045.md

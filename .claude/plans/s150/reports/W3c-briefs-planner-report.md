I've drafted the four briefs and they are in `.claude/plans/s150/`. All 71 earlier briefs are unchanged: `sha256sum -c` against `briefs-before-w3c.sha256` printed 71 OK, exit 0. I edited nothing under `docs/`, the plan, any other brief, the W3a/W3b folders or either worktree, and I built and ran no tests. The same report is in `REPORT.md` in my scratch folder.

## 1. Files and the assembler run

| Brief | Template lines | Assembled lines |
|---|---|---|
| TASK-15092 | 292 | 718 |
| TASK-15092-T | 225 | 530 |
| TASK-15093 | 242 | 532 |
| TASK-15093-T | 196 | 414 |

- **Anchors:** both ends of every quoted range are checked (80 in the plan, 9 in r3.1, 8 in `docs/AGENTS.md`). A range with an unchecked or blank end is refused, and the run writes all four briefs or none.
- **Quotes found by their text:** 7 from the sprint log and 27 from other files: R-D91, R-D92 and R-D93 whole, eleven R-D88 passages, R-D96, two R-D97 passages, both TASK-15071 reports, four register rows and two `init.sql` passages.
- **Standing constraints:** pasted verbatim at the plan's current lines: Block A `:498-563`, B `:565-567` plus `AGENTS.md:328-364`, C `:569-618`, D `:620-623`, G `:625-634`.
- **Guards tested:** pointed at W3a's template folder, the assembler refused and wrote nothing. A second run without `--overwrite-own` also refused.
- **Citations:** every full-path `file:line` opens at its named commit; I checked the short ones by hand.

## 2. Brief contradictions (claim · what the code shows · file:line)

1. **Plan lines moved** when the plan's last revision (Final + 5) was applied.
   - The standing constraints sit at `:496-634`; the request said around `:490-631`.
   - The allow-list is at `:947-965` and the retirement search (RETIRE-CHECK) pattern at `:440-442`.
   - The lens table's field-stack row is `:476`. `d96.md:28` still cites it as `:470`.
   - Every other hint held, including the ledger rows `:800-801` and `:805-806`.
2. **"Both response records"** (`:800`). The block members sit in three records: the trigger record and the row (`BackdateWorklistResponses.cs:33`, `:63`), and the row and the resolve answer (`:72`, `:96`).
3. **The ledger's search pattern misses part of the mechanism.** `recalc_?blocked|resolution_?blocked_?by` finds 55 lines in `src` and `docker`. It misses:
   - the hyphenated refusal kind `worklist-recalc-blocked` (`BackdateWorklistEndpoints.cs:282`);
   - the event's `BlockedBy` (`BackdateWorklistRowResolved.cs:48`) and the audit mapper's line;
   - `WorklistResolveResult.BlockedBy`;
   - the frontend hook.

   A wider pattern finds 83 lines in `src` and `docker`, and 151 lines in tests where the ledger's finds 84. Both briefs carry both patterns.
4. **A test is already failing at TASK-15071-T's tip.** `TransferHandOffTests.cs:83` asserts that an agreement change on Wednesday 3 June 2026 *does* block. Since TASK-15071 that returns null (`HrBackdateWorklistRepository.cs:485`), so the assertion fails. It is a Docker test; TASK-15071 did not predict it and TASK-15071-T did not run it.
5. **AC-3.7 clause 2 cannot fail on today's code through the product.** "No blocked refusal": since TASK-15071 nothing produces a block, so any HTTP test of it already passes. I drafted two facts instead:
   - one that fails today: the resolve answer no longer has the stamp field;
   - one that already passes, proven able to fail by a task-local mutation: "recalculated" is accepted on a row carrying every kind of change.
6. **"The dozen older tests."** Exactly 11 tests (22 cases) call the uncapped function. Two other unbounded sums have 6 more test call sites.
7. **The event member has no home in the ledger.** The event file is in SharedKernel, which TASK-15092's role label does not reach. The plan's golden-move table (P-5) lets only TASK-15072-T move the G1 golden in W3.
8. **db-schema step.** The plan says `db-schema.md` is hand-synced because Python is not installed (`:491-492`). The sprint log's practice (`SPRINT-150.md:1846`) regenerates it with pgAdmin's python. I drafted the practice.
9. **Smaller points:** R-D88's W3-2 heading says "three limits" but lists four (`d88.md:79`). The audit catalog row `:145` is already stale.

## 3. What I verified

**The block mechanism (TASK-15092):**
- TASK-15071's census is correct hit by hit at `a6b55408`.
- Nothing outside the three worklist files, the generated `api-types.ts`, TASK-15075's files and the tests reads the block fields. The demo seed and `tools/` hold no worklist row.
- The S144 upgrade block's `ADD COLUMN` (`init.sql:5334`) also runs on a fresh database, so it must be removed, not kept.
- If the event field is removed, events already stored with it still read: the serializer does not refuse unknown fields (`EventSerializer.cs:9-14`).
- `LockedRow.Triggers` has one reader, the block derivation (`:2403`), so it can go too.

**The uncapped absence path (TASK-15093):**
- The function is `AbsenceRule.cs:75-92`. Its only production caller is `RuleRegistry.cs:399`, and the only sender of a request without configuration is the weekly pipeline (`WeeklyCalculationPipeline.cs:135-141`), which TASK-15074 deletes.
- Payroll always sends both configuration and worked hours (`PeriodCalculationService.cs:5165`, `:5167`, `:4911-4913`, `:5175-5184`), so no payslip changes.
- The refusal is 400 `{success: false, error: "An agreement configuration is required."}`, reusing the existing `ProfileConfig` check (`RuleRegistry.cs:612-620`), the same answer the three profile-shaped sibling routes give. There is no problem type or reason code.
- The engine's request contract is in no generated file or golden.
- TASK-15093-T's test classes are not Docker-gated, so all its results are observed locally.

**The hand figures:**
- The dates were checked for weekday and holiday: 8-12 April 2024 and 8 June 2026 are working days.
- Planned hours are 7.40 at full time and 3.70 at half time. With 3.00 and 1.00 hours worked the same day, the bound gives 4.40 and 2.70.

**Checks that found nothing to do:**
- The retirement search finds nothing in any file these four tasks edit.
- No line of `w3-carry.md` names TASK-15092, TASK-15093 or their tests.

## 4. Needs a ruling (each drafted as its lean)

1. **The resolve event's `BlockedBy` field (TASK-15092 and -T).** *Lean: remove it.* Otherwise the audit record keeps a field that can only ever say "nothing", which is the leftover shell the owner chose to remove. `CalculationResult.NormPeriodWeeks` is this wave's precedent. It needs:
   - a grant for the event file, the mapper line and `EventSerializer.cs:224`;
   - a P-5 amendment so TASK-15092-T may re-capture G1;
   - the catalog row rewritten at the merge.

   *Alternative:* keep it, always `[]`.
2. **The two stored-hours sums** (`AbsenceRule.cs:327-359`, no production caller). *Lean: delete both.* Otherwise AC-3.8's "one absence arithmetic" is not true. The cost is 5 more facts plus one line re-pinned, and I drafted their figures.
3. **The absence route's remark at `Program.cs:56-59`** goes false, but the file is not one of the ledger's three. *Lean:* a comment-only grant.
4. **How W3-2's first limit reads for TASK-15093.** *Lean:* the facts whose only computation is the deleted function are deleted whole, marked `[A]`, and re-pinned by the -T pass, the reading TASK-15071 used. *Alternative:* the test projects stay broken on TASK-15093's tip until the -T pass repairs them, which means TASK-15093's own unit gate cannot run.
5. **`TransferHandOffTests.cs:83` (TASK-15071 stack, now in review).** *Lean:* its current fix cycle re-pins that one assertion; otherwise it stays red unseen until CI-W3. TASK-15092 deletes it either way.
6. **AC-3.7 clause 2's kind:** confirm the two-fact approach in contradiction 5.

**Drafted as proposals, not questions:**
- The S144 `ADD COLUMN` is removed; the pairing CHECK becomes three columns in both places; no `DROP COLUMN` or runbook row.
- `LockedRow.Triggers` goes with the derivation.
- `HANDLED_MANUALLY` stays.
- The refusal reuses `ProfileConfig`.
- `EvaluateAbsenceRequest`'s member types are unchanged.
- Every re-pinned absence test gets a case where the day bound actually cuts the hours. Otherwise old and new arithmetic give the same number and the test proves nothing.

## 5. Departures from the W3 shape

1. The TASK-15092 briefs cite two code bases, each named: `a6b55408` for the worklist files and `162d2c76` for the rest.
2. The pay-inputs lock block (Block C) appears only as its one-line "you change no lock" in TASK-15092 and -T, and not at all in TASK-15093 and -T.
3. The TASK-15092 briefs carry both the ledger's and the wider search pattern.
4. The assembler uses the plan's current block lines, requires exactly these four templates, and keeps W3a's overwrite guard. The W3-12 passage starts at its heading because its first line ("**Decision.**") occurs 17 times in `d88.md`.
5. The TASK-15093-T brief carries every hand figure.

## 6. Cross-task items

- **The TASK-15071 stack:**
  - the failing `TransferHandOffTests.cs:83` (ruling 5);
  - its merge item on `BackdateWorklistResponses.cs:48-49` is superseded shortly after by TASK-15092;
  - its "re-pinned to `[]`" list is TASK-15092-T's starting list.
- **TASK-15072 and -T:**
  - TASK-15072 edits `init.sql` first, which moves TASK-15092's lines; the briefs re-anchor by the segment markers.
  - If ruling 1 removes the event field, G1 is re-captured twice on the same branch, so P-5 must name both captures.
  - One regeneration of the API types after TASK-15092-T carries both tasks' changes.
- **TASK-15075:**
  - Its "second branch" is now triggered by TASK-15092, not TASK-15071 (`TASK-15075.md:49`).
  - Its search (`:62`) misses `resolutionBlockedBy`, the 409 handler (`WorklistList.tsx:177-186`, `:275`) and `OpfoelgningPage.test.tsx:65-66`.
  - `useHrBackdateWorklist.ts:12`, `:53-54` is outside its authorized files and needs a comment grant.
- **TASK-15074 and -T:**
  - TASK-15074's lean to register a Low QUAL row for the absence path is superseded by R-D92.
  - Its remark edits should still be built, because they keep the remarks true until TASK-15093 merges.
  - TASK-15074-T edits `EngineConfigRequiredTests.cs:220-224` before TASK-15093-T reverses the test below it.
- **TASK-15076:** no shared file.
- **Orchestrator documents at the merges:**
  - TASK-15092: HRP-001 and HRP-003, `ROADMAP.md:702`, PAT-026's example, QUAL-165's row, the catalog row, `db-schema.md`, and `FRONTEND.md:188` if TASK-15075 makes it false.
  - TASK-15093: QUAL-262's note and, optionally, QUAL-284.

The four briefs are in `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\`:
- TASK-15092.md
- TASK-15092-T.md
- TASK-15093.md
- TASK-15093-T.md

My working files are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\w3cbriefs\`:
- REPORT.md
- assemble.js
- build-assembler.js
- hashcheck.txt
- tpl\ (the four templates)

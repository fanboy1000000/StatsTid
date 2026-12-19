I applied revision "Final + 5" to `C:\Users\b200895\source\repos\StatsTid\.claude\plans\PLAN-s150.md`: all 29 W3-24 items, with both owner answers folded in. Nothing is committed. The diff touches only that file (51 lines added, 35 removed) and line endings are unchanged. Every old text was found where W3-24 expected it (the plan has not changed since `d234cfd3`, and master's code has not changed either). I read each span before replacing it, and every hunk maps to a W3-24 item, R-D91 or R-D92. Line numbers below are the new ones.

## W3-24 items
1. **Revision history:** applied (`:1545-1546`). "Final + 5" (2026-12-18; R-D88, R-D91, R-D92) and "Final + 4, amended" (commit `12081f11`), newest first. I kept "Orchestrator" as the author and added "applied by the `planner`" to the text.
2. **`:168`:** applied. "in the first two files" → "in `AgreementConfigEndpoints.cs` and `PositionOverrideEndpoints.cs`".
3. **`:177`:** applied, with R-D91 folded in. The line now ends "→ 15092 (w3: the block mechanism …; R-D91)" instead of "if OQ-W3-1 = (b)".
4. **`:179`:** applied. I kept the file name in 15071's clause because that row covers three files.
5. **`:191`:** applied. 15070 gains "the approval reader's registration (W3-3)".
6. **`:192`:** applied. "renamed `MonthlyTimelineCore.cs` with its class; the weekly parts deleted; W3-1".
7. **`:193`:** applied (15073 → 15074, remarks only). I also added "→ 15093 (…; W3-22, R-D92)", following W3-22's ownership table.
8. **`:323`:** W3-24 says leave it unchanged. Confirmed present; no edit.
9. **P-6 (`:332-340`):** applied. PIN-2 moved from "unchanged" to "re-pinned on purpose".
10. **RETIRE-CHECK (`:437-439`):** applied. `|prior-month-not-approved` is added at the end of the search pattern, followed by the per-GATE sentence.
11. **Merge checklist item 9 (`:452`):** applied. "QUAL-BF-007 narrowed at 15071 (…)".
12. **Lens table (`:464`, `:473`):** applied. 15093 + -T join "legal rule logic"; 15092 + -T join the field-stack row.
13. **`:788` (TASK-15073):** applied. I kept the subject so the sentence reads "`WeeklyTimelineCore.cs` renamed `MonthlyTimelineCore.cs`, its weekly parts deleted (W3-1)". The files column gains the W3-1, W3-2 and W3-4 grants.
14. **`:789`:** applied.
15. **`:790`:** applied. W3-3, W3-6 and W3-7 are in; Q7 (b) keeps its file:line, with "W3-7" added.
16. **`:791`:** applied.
17. **`:792`:** applied.
18. **`:794`:** applied. The caller list → "the callers listed in TASK-15076's brief at `11b47f84`".
19. **`:795`:** applied word for word ("every row of the 18 files that remain not done elsewhere").
20. **`:796`:** applied. 41 → 45 and 21 → 24, plus the W3-13 and W3-14 work.
21. **`:799` (TASK-15075):** applied, with R-D91 folded in: "the `QUAL-209` reason and the blocked notice (W3-18's second branch, R-D91)". I also put the W3-19 `types.ts:26-35` grant in its files column.
22. **`:800` (TASK-15074):** applied. The two files go in "What"; the remark grants and the two test-file deletions go in the files column; `:93` → `:95`.
23. **`:801`:** applied.
24. **Reserved ids (`:818-819`):** applied as decided. 15092 and 15093 are struck through and marked used, the same way as 15090, 15091 and 15095.
25. **Census note (`:889-891`):** applied, as a paragraph under the section's opening note.
26. **Allow-list entry 7 (`:958-959`):** applied. The "Re-check at W3" sentence is replaced by "Struck at the field stack's merge (W3-14)". I did not strike the entry through, because the field stack has not merged yet.
27. **AC table (`:1074-1076`):** applied. AC-3.4 is widened (marked as such), and AC-3.5 and AC-3.6 are added.
28. **CI-W3 (`:1122`):** applied. It now reads "AC-3.3 … AC-3.6, PIN-2".
29. **O-8 (`:1191`):** applied.

Not applied: none.

## New rows and edits taken from R-D91 and R-D92
- **Ledger rows, all marked "brief to be drafted":**
  - **TASK-15092** (`:797`): `backend-infrastructure`, with an `init.sql` extension. Files: `HrBackdateWorklistRepository.cs`, `BackdateWorklistResponses.cs`, `BackdateWorklistEndpoints.cs`, `init.sql`. Depends on 15072-T, on the stack. Size M.
  - **TASK-15092-T** (`:798`): `test-qa` on the stack. Size M.
  - **TASK-15093** (`:802`): `rule-engine`. Files: `RuleRegistry.cs`, `AbsenceRule.cs`, `EvaluateAbsenceRequest.cs`, all under `src/RuleEngine`. Depends on 15074 merged. Size S–M.
  - **TASK-15093-T** (`:803`): `test-qa`. Re-pins the dozen tests and reverses `EngineConfigRequiredTests.cs:227`. Size S–M.
  - I checked where each removed member lives in the code: `HrBackdateWorklistRepository.cs:435`, `:537`, `:588`, `:598`; `init.sql:5229`, `:5250`, `:5277-5278`, `:5333-5348`.
- **Wave row (`:221`):** 15072 → 15072-T → 15092 → 15092-T → REGEN → 15075; then 15074 + -T → 15093 + -T (lapses if cut 6 is taken).
- **Size row (`:30`):** W3 9 (+7); live 46 ids + 31 passes.
- **`init.sql` row (`:205`):** gains 15092 (R-D91).
- **Cut-order row 6 (`:1309`):** gains 15093 and its pass (R-D92: if cut 6 is taken, the question lapses).

## Brief contradictions
1. **TASK-15094 has been used, but the plan still lists it as reserved** (`PLAN:819`). The sprint log shows it DONE, as CI-M2's mutation set (`docs/sprints/SPRINT-150.md:142`). In fact all six fallout ids are now used.
   - My "46 ids" keeps Final + 3's way of counting (the sum of the per-wave figures), which leaves out 15090 and 15094. Counting every used id gives 48.
   - I did not change this because it is not in W3-24. One sentence in the size row and one strike-through in the reserved list would fix it.
2. **W3-7 conflicts with W3-24.** W3-7 asks the O-8 note to narrow ADR-043's "Q7 (b)" row to "its Sunday trigger" and to reword the catalog row for `RetroactiveCorrectionRequested`. W3-24's O-8 item leaves both out, so O-8 does not carry them.
3. **Statements left stale because W3-24 does not list them** (not applied):
   - `:795` still says the remark at `AgreementConfigRepository.cs:714` names a file "deleted by 15073". It was renamed, not deleted, and 15071 rewrites that summary (W3-1, W3-22).
   - `:792` still says 15071 removes "the QUAL-209 block". After W3-18 and R-D91, 15071 removes only the id; 15092 removes the mechanism.
   - The ledger rows for 15070 and 15071 lack their W3-2 and W3-4 grants. Their briefs carry them.
   - The shared-file table (the plan's list of which tasks edit each shared file, in merge order):
     - `:176` (`DailyNormCalculator.cs`) and `:204` (`EvaluateTimelineRequest.cs`, "15091 only") miss 15073's comment and remark grants;
     - there is no row for `BackdateWorklistResponses.cs` or `BackdateWorklistEndpoints.cs` (15071's remarks, then 15092);
     - there is no row for `EvaluateAbsenceRequest.cs` (15074's remark, then 15093).
   - `:124` still says "70 agent tasks (42 + 28)". That has been stale since Final + 3; it is now 77.
   - The contract-notes table has no rows for 15092 or 15093.

## Needs a ruling
1. **No acceptance criterion covers 15092-T or 15093-T,** so the list of results CI-W3 must read does not reach them. 15092-T's worklist facts are Docker tests (`BackdateWorklistEndpointTests.cs:33`), so a category filter could skip them unseen. This is the gap W3-23 closed for 15071-T and 15072-T. *Lean:* add AC-3.7 (15092-T) and AC-3.8 (15093-T), and have CI-W3 read AC-3.3 … AC-3.8.
2. **Neither 15092 nor 15093 may delete test lines.** Their removals stop tests compiling, so without a grant their build gates fail. *Lean:* W3-2's deletion-only grant with its four limits, in their dispatch rulings.
3. **The KB entries are my proposals,** since no ruling gives them: ADR-040, PAT-026, PAT-012 for 15092; ADR-040 for 15092-T; ADR-002, ADR-043 for 15093; ADR-043 for 15093-T. The sizes are the pair sizes from the owner questions, applied to each row. Confirm when the briefs are drafted.

## For a product manager
The plan now describes wave 3 as the code actually stands: the engine's core is renamed rather than deleted, the main checks are tightened, and the acceptance criteria are widened.

It also adds the owner's two decisions as four new tasks. HR's "recalculation blocked" notice, which can no longer occur, is removed. So is the engine's old uncapped absence calculation. No payslip changes.

# S151 Step 7a, cycle 1: rulings (Orchestrator, 2026-12-22)

K `68d5cab8`, base `74087931`. Codex (two parts): APPROVED-WITH-WARNINGS. Fable 5.2: APPROVED-WITH-WARNINGS. No blocker, so no
second cycle. K stays: a code change now would need a new CI run and a new run by the owner, for defects that are older than S151
or exist only in test mode. The code fixes go to S152 (told), which changes the same files.

| Finding | Ruling |
|---|---|
| Fable W-1: a save still waiting after the month page is left is lost at "Log ud", or sent under the next login | **Upheld, confirmed by reading.** Older than S151, but the records called it closed. QUAL-337 registered; QUAL-242 and QUAL-302 corrected. Fixed in S152's TASK-15241 |
| Fable W-2: the build check proves the panel's texts absent, not its code | **Upheld.** PAT-033 and the log say so now. The import test: S152, TASK-15244 |
| Fable W-3: records out of date or too strong | **Upheld,** corrected in the close commit |
| Fable W-4: the shortcut tag in a CSS file is not checked | **Upheld.** S152, TASK-15244 (`check_docs.py`, the Step 7a search, the tag's form) |
| Codex A-1: "Bliv på siden" can leave the page locked up to 15 s | **Upheld,** test mode only. S152, TASK-15244 |
| Codex A-2: the field for another demo person accepts ordinary test accounts | **Upheld,** test mode and test accounts only. S152, TASK-15244 |
| Codex B-1: the recorded run was on `3a38da81`, not K | **Answered.** `git diff --name-only 3a38da81 68d5cab8` lists only `docs/` and `.claude/`; Fable checked the same. The log's C-2b line says it; Codex's bundle lacked that line |
| Codex B-2: PASS is possible with a skipped test outside the named groups | **Upheld.** Did not happen in the owner's run: 38 of 38 executed. S152, TASK-15244 |
| Codex B-3, B-4, B-5: Charlotte's correction not read back; the logout test's timing not asserted; the hourly test follows the code's own setting | **Upheld.** S152, TASK-15244 |
| Codex A note and B-6 (unproven): evidence not in the bundle | **Settled:** the boundary step is in CI's `frontend-build`; the red run is in TASK-15114's report, the generator checks in TASK-15113's |
| Fable note (unproven): Back after a switch might revive the previous person's page | **Open.** S152, TASK-15244 reads `pageshow.persisted` after a switch |
| Fable note (unproven): the owner run's "833 paths" | **Accepted.** The report states that the tracked-only status printed nothing; its output was not kept. The command should print that line itself: S152, TASK-15244 |
| Fable note: the five demo-stack journeys were never shown red | **Recorded** in the log and QUALITY |
| Fable note: two review agents missing from `docs/AGENTS.md` | **Fixed** in the close commit |
| Fable note: the W2 and W3 code first meets CI at C-2 | **C-2 is read by step name** before the close |

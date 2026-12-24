# S158: the Orchestrator's rulings

1. **Theme:** checks that prove what they claim, and documents that match the code. Scope to refine: QUAL-326 (close guard), QUAL-327 (demo data, schema document, vulnerability step), QUAL-328 (tests that check themselves), QUAL-329 (documents that brief agents).
2. **Joins if the owner answers in time:** TASK-15610 (vacation in a month that is not over) and TASK-15706 (days owed from an earlier year). Nothing waits for them.
3. **SYSTEM_TARGET.md is the owner's product specification.** Its changes are proposed as a list of old and new text; nothing there is changed before the owner has seen it.
4. **Weigh against size.** This is governance work in a hobby project. Prefer deleting a test or a sentence to building a new check. A new CI step has to say what it costs in minutes.
5. **Not in scope:** role administration, hourly-paid staff, new product behaviour.
6. **The close guard asks about K's own run, and no longer about master** (draft 1, point 1). It is told to the owner at the close, not asked: the gate gets stricter. The condition that carries it is that K's run tests K together with master; the guard also checks that master is an ancestor of K, or the condition is only assumed.
7. **"No run found for K" blocks; "GitHub cannot be asked" still allows with a note** (point 2, FAIL-009). The waiver is the way out.
8. **The init.sql comment** goes with 15803 (point 4). The register's notes are made at the close (point 3).
9. **Part E waits for the owner** and is put to them after the open question on vacation, one at a time. Nothing waits for it.

**After the first review of the requirements (Codex BLOCKED 1/8/2; Fable APPROVED-WITH-WARNINGS 0/6/10).** All findings are taken in, as follows.

10. **Master.** The guard asks the remote for master's tip (`git ls-remote origin master`) and requires it to be an ancestor of K. If not, the close blocks and names both ids. A remote that cannot be asked: allowed with a note, as FAIL-009. Assumption 2 goes.
11. **The run.** Workflow "StatsTid CI", exact id of K, any event, the newest by creation time. It is chosen first and judged after: anything but finished and green blocks. A rerun counts with its current attempt. The proof is true at the moment of the check; no more is claimed.
12. **The verdict.** It stands in the head of the file, before the first blank line. Its first word decides, and trailing text is allowed. None or two in the head: blocked. The body is not read. WORKFLOW says that the main file holds the last cycle only.
13. **Waivers.** The untracked-file waiver covers new files only, as today. Changed source has a waiver of its own. Every waiver needs a reason in the file, and the output names what was not proven. The waiver for all gates stays, but an empty one no longer counts.
14. **Protected paths** also hold `docs/generated`, `docs/api` and `.editorconfig`. A rename counts with both names. Ignored files are not looked at, and the text says so. The guard's own comments change with WORKFLOW.
15. **Tests that pin a default value stay** (Codex 6, Fable note 4): `Sprint5ModelTests` 143; `Sprint11Tests` 391 and 479; `Sprint6SecurityTests` 179, 406 and 428. The rest of the list goes, with the right reason per test. The refinement states the new count.
16. **The full-year norm** is pinned as today's formula, not as a rule: name and comment say provisional, with QUAL-334 and ADR-043 item 21. Compared at the precision the code returns, unrounded.
17. **Demo data** is loaded from a copy without `ON CONFLICT DO NOTHING`, so that a skipped row is an error. If init.sql's own rows collide with it, the refinement says which, and every table the file fills is counted instead. An overlapping `employee_hr_facts` row is one of the red cases. The cleanup must not hide a failure. The note in `SqlEmitter.cs` that the file is never loaded in CI is corrected only if that moves no golden file; else it is left and said.
18. **The schema document** shows one rule per name: a rule dropped by its automatic name (`<table>_<column>_check`) takes the column's rule with it. Criterion 10 asks for exactly one status rule. Criterion 12 compares names, and for rules with a list of allowed values also the values.
19. **The vulnerability step** is tested on exit status and text apart, also a bad status with a reassuring text, and one project failing among good ones.
20. **Part E** shows the full new text of every line, E6 above all. E6's role table keeps that a local leader's right follows from being the assigned approver. The note at 149 keeps its date and ADR-035. **E7's "weekly" and E8 are put to the owner as changes of a requirement,** apart from the rest. For E8 Fable's wording is used (set per agreement; today 2 and 3 days).
21. Fable's notes 5, 6 and 8 are taken in. Codex 11: what was not opened is marked as such.
22. **Scope and cut order stand.** Codex 9: criteria 5, 9 and 18 are sharpened as they say.

**On draft 2's points.**

23. **Four more tests stay, since ruling 15's reason fits them too:** `Sprint6SecurityTests` 231, `Sprint7ApprovalTests` 19, `Sprint4ModelTests` 105 and `Sprint14PositionOverrideTests` 151. `Sprint6SecurityTests` 202 goes; `Sprint7ApprovalTests` 19 checks the same defaults. **38 are deleted and ten kept.**
24. **`.claude/agents/reviewer.md`** changes with the guard, in 15801: verdict, commit and model stand first in the file.
25. **The length is accepted.** Part E has to show whole lines (ruling 20).

**After the second review (Codex and Fable both APPROVED-WITH-WARNINGS). The requirements stand with these changes, and the plan's review checks them.**

26. **The order in the guard is built, not hoped for.** All local gates are judged first, then the remote is asked, then GitHub. Each network question has its own limit of about 15 seconds and never waits for a password (`GIT_TERMINAL_PROMPT=0`), so the guard itself says "could not ask" inside its 60 seconds. Harness: a changed source file with an unreachable network blocks on the file; a slow answer ends in the note.
27. **`onFailure: block` is not set for this hook.** The guard sees every shell command, so a fault in it would stop all work (FAIL-009). Ruling 26 removes the known way to time out.
28. **All three lines are read from the head of the review file:** verdict, model and commit (Fable note 2). The harness has a case with a quoted line further down.
29. **Three outcomes for master, kept apart** (Codex N1): the remote does not answer: allowed with a note. It answers, and master is not proven to be in K (unknown here, not an ancestor, or git fails on the question): blocked. It answers without a master, or with something unreadable: blocked. The text says "cannot be proven", not "is by definition not in K".
30. **Criterion 7** says: each case of newly blocked behaviour passes the old guard with the other gates green; a protection that was there before blocks in both (Codex W1).
31. **Automatic names** cover `_check`, `_pkey` and `_key`; criterion 13 has `wage_type_mappings` as a case (Fable note 1).
32. **The claim about demo data in CI** is narrowed to what was read, or `docker-compose` is opened and cited (Codex N2). The scan's sentences and number of answers are taken from a real CI log before the step is written (N3, Fable note 4).
33. Whoever deletes a test reads its body first and says so in the report (N4).
34. **The scan's real output** is in `evidence/scan-log-51649355098.txt` (master's run after S157): one line per project, "The given project `X` has no vulnerable packages given the current sources.", 16 lines for 16 projects. `StatsTid.sln` has 27 `Project(` lines, of which 11 are folders, so only lines with `.csproj` count. The sentence for a project WITH a finding is not in this log; it stays (unproven) until taken from a real case or the tool's source.
35. **Demo data:** only `docker/docker-compose.demo.yml` mounts the file, and nothing under `.github` starts it. The claim holds as written.

**After the plan's first review (Codex BLOCKED 2/6/2; Fable APPROVED-WITH-WARNINGS 0/2/9). All findings are taken in.**

36. **The guard leaves a record.** On every close it judges it writes one line to a file under `.claude/telemetry/` (gitignored; the suppress switch holds): time, K, the outcome of every gate, the run's number and result, master's tip, seconds used; also when it says "could not ask". It writes "started" first, so that a killed or crashed guard is seen as such.
37. **Between the close commit and the push of master** the Orchestrator reads that line and checks: it is fresh, it names K, the commit's parent is K, and the commit changes no protected path. **No complete line means nothing is proven** (Codex 1): the guard is run again on K by hand, or every gate, local ones too, is checked by hand and recorded. Only an explicit "could not ask" with all local gates passed is settled by the two network facts alone. The rehearsal on K notes the seconds; above 40 the limits are lowered first.
38. **M10** runs the new assertions against the old parsing functions through a temporary driver, not `--selftest` on the old file, which would only write the document (Codex 2). `--selftest` ends with 0 when it passes, as `run_test_shard.py` does.
39. **M5** counts the network questions: a local gate that blocks leaves zero (Codex 3). **M4** is an ancestry question that fails with both ids known; the unknown tip and the non-ancestor are cases of their own (Codex 4).
40. **M1 and the harness** (Codex 5, Fable note 3): the harness takes the guard's path as a parameter, and the report's table says for each case which old seam or scratch checkout gave the old guard the same state, and which gate answered. The marker text that T25, T27, T30, T31 and T32 rest on stays as it is.
41. **The slow answer is a real child process with a child of its own.** The harness has its own deadline, and checks the time used, the note, and that both processes are gone (Codex 7). One focused test covers a path with spaces, a quoted `.cmd` call, stdout and stderr apart, and a bad exit status with a reassuring text (Codex 9, Fable note 4). `System.Diagnostics.Process` may be used instead of `cmd /c`.
42. **`ci.yml` has one owner, 15802.** The step for the generator's self-test is added there after 15803 is merged (Codex 8).
43. **M11** uses three different organisations (the actor's, the granted one, the target's own), and its errors are `request.OrgId` and `actor.OrgId` in place of the target's (Fable warning 2).
44. **15801 also changes `docs/WORKFLOW.md:49`.** The OpenAPI condition in 15805 goes: those comments do not reach the file. The scan step counts both sentences. The way back from a broken guard is a one-line `exit 0` written with the file tool, then git (Fable notes 1, 2, 5, 8). One staged move in a throwaway repository shows the rename handling (note 9).
45. **Stated exception:** the comments in `ApprovalPeriod.cs` and `ApprovalResponses.cs` (about a dozen lines, comments only) are changed by the Orchestrator in 15805 (note 7).
46. Codex 10: the build reviews get the bodies, the SQL and the logs. The local trials run the step's text as taken from the YAML file.
47. **Ruling 43 for a revoke:** the request has no organisation, so the error there is the assignment's own organisation. **Ruling 36:** "started" is written just below the untouched start of the guard. No line at all counts as nothing proven, so the gap is covered.

**After the plan's second review.**

48. **The fallback by hand** (Codex, cycle 2): a recorded check of every gate replaces points 1 and 2 of the check before the push, when the guard cannot finish twice. Points 3 and 4 always hold.
49. **The check before master is pushed becomes a standing rule** (Fable, cycle 2): `docs/WORKFLOW.md:39` joins 15801, with the four points and "no complete line, no push".
50. **Both record lines carry the process id.** "Fresh" means written after the close command was given (note 1).
51. **M11's case also checks the actor's home organisation,** `actor_primary_org_id` = MIN01 (note 3). **M10:** each new behaviour fails on the old functions; assertions that pass there are named as existing (note 4). 15802's late line is covered by Step 7a (note 5).

**During the build.**

52. **15803 also corrects the comments it found untrue:** six in `init.sql`, one more at `init.sql:1044`, and one in `SegmentManifestCreated.cs`. Comments only.
53. **15803, step 5a (Fable APPROVED-WITH-WARNINGS 0/3/3; the validator's FAIL on point 5 is the first warning and the comment at 1044).** All three warnings are met: later changes to a column are applied or stop the tool; a rule added under a name that already stands stops it; every stop has a self-test case. Of the notes, the message on a Windows console, the docstring and the comment on sorting are corrected. Not built: evaluating conditions, and automatic check names in shapes `init.sql` does not have. The comparison with a real database as a CI step is worth a row in the register, not a task here.
54. **15804, step 5a (Fable APPROVED, the validator PASS).** The trial run misspells an address without a neighbour that takes any text (`/admin/auditlog`). Two more deliberate errors cover the actor's own organisation. `ApplySchemaAsync` and the class name stay.
55. **15802: a third step runs the schema reader's own test in the documentation job**, because the reader now decides what the document may leave out.
56. **15805, step 5a (Fable APPROVED-WITH-WARNINGS 0/2/7).** Everything is met, notes included. ADR-012 now names the leader of the employee's own unit and stand-ins, and says "the month's owner, in any role". Two more comments with moved line numbers (`ApprovalVisibility.cs`, `SkemaResponses.cs`) are corrected too, comments only.
57. **15801/15802, step 5a (Codex APPROVED-WITH-WARNINGS 0/4/1).** All four are met: up to 1000 runs are asked for; an empty project count is red; WORKFLOW says commit K first, then review; the record names every gate, "not reached" where it was not asked, also under the full waiver. The missing evidence is the report's.
58. **15805, second round (Codex BLOCKED 1/2/1, Fable APPROVED-WITH-WARNINGS 0/1).** The sentence I added to ADR-008 could be read as permission to read below an organisation: replaced by "being admitted never opens the rows of one below it", and the old ADR-038 note is struck. ADR-012 names who may send, and from which states.
59. **15805, third round (Fable APPROVED-WITH-WARNINGS 0/1, Codex APPROVED).** The reviewer's own sentence is taken word for word; step 7a verifies it. Merged.
60. **15801/15802, step 5a (Fable APPROVED-WITH-WARNINGS 0/1/9).** The warning is Codex's second. Of the notes: an error in the guard itself now blocks and is recorded (this replaces the crash part of ruling 27; the full waiver is the way past a broken guard), `.gitignore` is protected, three sentences in WORKFLOW, FAIL-003 says the gate is wider, the demo step fails under 3000 users. Not taken: splitting the CI-health waiver; it is documented and approved in the plan.
61. **15801, second round (Codex APPROVED-WITH-WARNINGS).** 1000 runs is enough: one commit never has that many. Its note is right: an error while making the record turned a block into a pass (exit 1, tried); that part now blocks too.
62. **15801/15802, second round (Fable APPROVED-WITH-WARNINGS 0/1/4).** AGENTS.md no longer says to review uncommitted work; WORKFLOW names every way a missing line comes about; the finally block was fixed by ruling 61 (`968fe646`). Text only after that commit; step 7a verifies it. Merged.
63. **Step 7a, cycle 1 (Codex A-W-W 0/3/1, Fable A-W-W 0/3/6).** Everything is met. TASK-15807 fixes the schema reader now, not in the register, because a silent gap there is what the sprint is about. A new K follows, with its own run and a cycle 2.
64. **15807, its verification (Fable A-W-W 0/1/4).** The fix had a silent loss of its own (a long comment between `DO` and `$$`): fixed in `17d3e15e`, with stops for a single-quoted `DO` and for a line break in quoted text. A trigger stops the reader, on purpose.
65. **Step 7a, cycle 2 (Codex A-W-W 0/2/0, Fable A-W-W 0/1/3).** Codex found two more spellings the schema reader misreads (`$check$` as a tag, `DO LANGUAGE "plpgsql"`). Neither is in `init.sql`, and nobody here writes them: to the register (QUAL-379) with the lasting answer, a comparison with a real database in CI. K stands.

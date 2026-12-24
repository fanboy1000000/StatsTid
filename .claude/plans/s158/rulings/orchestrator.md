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

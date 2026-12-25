# S159: rules for every builder

Read first: `docs/CONVENTIONS.md`, then `.claude/plans/s159/refinement/REFINEMENT-s159-r2.md` (REF), `.claude/plans/PLAN-s159.md`, `.claude/plans/s159/rulings/orchestrator.md`. Rulings win over REF.

- Work only in your own worktree, named in your task. Check its branch and sha first. **Write nothing in the main checkout except your report file.** Nothing under `docs/` except what your task names.
- **Red first:** each new or changed test is seen failing before it counts; quote the failure in the report. Deliberate errors are never committed.
- Builds and test runs take the shared lock: `bash /c/Users/b200895/AppData/Local/Temp/claude/s/166417691975/scratchpad/s159/locked.sh <your name> <command...>`; it waits for its turn and always lets go. Run only the test classes you need, and independent light things side by side; no full suites, CI does that.
- **Never use port 5432.** Before a local database test: `git grep -n 5432 -- <the test files>`, and leave out every class that names it. A private server runs on `localhost:55660`, user `statstid`, no password; programs in `C:/Program Files/PostgreSQL/16/bin`. The redirect of the test harness to it is never committed. Drop the databases you make.
- Docker does not work here. Leave no process running when you finish.
- Comments in code: short, why and not what, no history, no task numbers.
- Commit on your branch when done; do not push or merge. Sign with your own model.
- **Report**, written as you go: what was built, the red-first quotes, each deliberate error with the test that caught it, what was not done, what you were unsure of. At most 80 lines. Answer the Orchestrator in at most 12 lines.

# Rules for every S152 task

**Read first, in your own worktree** (all are committed): `.claude/plans/PLAN-s152.md` ("Rules for the build", "Branches", "Contracts", your ledger row, "Tests") and `.claude/plans/s152/refinement/REFINEMENT-s152-r6.md` ("REF": your criteria and the approach text behind them). The plan and REF govern; your task text only points at them.

- **Where:** your worktree and branch are named in your task. First run `git -C <worktree> log --oneline -1` and check it is at or after the base named there. Work only in that worktree, with absolute paths. Never touch the main checkout or another worktree. Never `git stash`, never push.
- **Builds and tests:** only through the lock, one command at a time, in the foreground: `bash C:/Users/b200895/AppData/Local/Temp/claude/s/166417691975/scratchpad/locked.sh <task-id> dotnet build <worktree>/StatsTid.sln -m:2`. Set the tool timeout to 600000. Exit 99 means it stayed busy: call it again. If a lock's owner time is over 30 minutes old, report it; do not remove it.
- **Docker does not run here.** Never start a database and never connect to port 5432: it belongs to the owner. Never run the Smoke suite. Tests marked `[Trait("Category","Docker")]` are reported as "CI-pending", never as green. Run them neither locally nor through another door.
- **Frontend tasks:** `frontend/node_modules` is missing in a new worktree. Make a junction to the main checkout's (`cmd //c mklink /J`), never install or edit packages, and unlink it (`cmd //c rmdir <link>`, never `rm -rf`) before you finish.
- **Scope:** only the files your task names. Nothing under `docs/`. Generated files (`docs/api/openapi.json`, `api-types.ts`) are never committed by you.
- **Commit** on your branch in small steps, with your own harness's Co-Authored-By line. Leave the worktree clean.
- **Report** to the path named in your task, in the main checkout (the only file you write there), as you go, and return it as your final message, at most 60 lines: what you built; each test with its class and result; "Brief contradictions"; "Declared deviations"; "Found, not fixed"; "Not built / not checked"; "Shortcuts taken".

**Test tasks (`-T`), in addition:**
- You write tests only, from REF and the plan's Contracts. If a contract cannot be tested as written, report it; never adjust it.
- Read product code to learn how to set a test up and to check a RED claim, never to learn an expected value.
- **RED:** compiles on today's code, speaks through HTTP and SQL only, and fails for the reason in the plan's table. State the expected failure text in the docstring under "Red conditions". **GUARD:** passes today; the docstring names its mutation. **GATE:** needs something the sprint creates.
- **Files:** RED and GUARD Regression tests in files of their own. GATE Regression tests in separate files, RED Unit tests in separate files. A GATE test that would not compile today goes in the last commit, alone, titled "GATE: does not compile before <task>", so the commits before it always build.
- Put `[Trait("S152","RED")]`, `"GUARD"` or `"GATE"` on every new test.
- Reuse the suite's fixtures. Seed absences on weekdays. Two tests must never share state.

**Never run locally** (they hard-code port 5432, the owner's database): `ReportingLineRepositoryTests`, `ManagerVikarEngineTests`, and any other class `git grep -l "Port=5432" -- tests` finds. Take them out of every list made by search.

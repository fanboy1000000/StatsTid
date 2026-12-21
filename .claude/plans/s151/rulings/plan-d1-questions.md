# S151 — the Orchestrator's rulings on PLAN-s151.md draft 1's questions (2026-12-21)

The drafter's questions are in `.claude/plans/s151/PLAN-draft1-report.md` § 5 (and the plan's own Questions section).
Each is ruled on its lean; none is an owner question (no product, pay, legal or security-posture choice).

- **Q-1 — install Playwright's Chromium on this machine before W2: yes.** A per-user download into
  `%LOCALAPPDATA%\ms-playwright` by the project's own installed `playwright-core`, reversible by deleting the folder; not a
  system change like Docker/WSL (which stays the owner's). It lets the own-answers browser tests, including the
  r11-required red run of the two late-401 tests (MB-1), run here before the owner's machine.
- **Q-2 — an early, unrecorded run on the owner's other machine after W3 merges, before K: offered, not required.**
  It costs the owner's time, so it is offered when W3 merges; it would settle Fable c2's open `(unproven)` N-5 early.
- **Q-3 — AC-5's red-once in TASK-15114's worktree with the CI step's own script: yes** (no extra CI run, about 2 h saved).
  The report shows every absent term found in the red run (the plan's P-3).
- **Q-4 — Codex at Step 5a: yes for TASK-15114** (test-mode logins and the production-build boundary: the JWT/auth
  high-risk category, `docs/AGENTS.md:651-669`), **no for TASK-15116** (browser tests and the run command; not a
  high-risk category; Step 7a sees it on both lenses). Step 0b may challenge which other tasks meet a category.
- **Q-5 — TASK-15110 DONE when CI-R1 shows Smoke and E2E starting the stack: yes.**
- **Q-6 — fold CI-W2 into C-2 unless W2 needed a fallout task: yes.**
- **DV-1 and DV-2** (the declared deviations) are for Step 0b to confirm; not ruled here.

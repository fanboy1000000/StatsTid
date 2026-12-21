# S151 W2 — the Orchestrator's rulings at dispatch (2026-12-21)

On the questions in `.claude/plans/s151/W2-briefs-report.md`. Each brief carries this block at its end; where a brief
offers alternatives, the ruling below selects one.

- **Q-1 — "Anden demobruger" takes any username: ruled the lean.** Every user in the local stack is test data (the
  base test users such as `emp001` and `admin01` share the demo password with the `demo_…` people), the panel exists
  only under `npm run dev:test` on the owner's own machine (O-1, O-5), and a `demo_…`-only check would add a text and
  guard nothing. The field's label stays "Anden demobruger". The login is still a real login through
  `POST /api/auth/login`; a wrong name or password is refused by the server as for anyone.
- **The drafter's proposals P-1 … P-10 are accepted** (`W2-briefs-report.md` § "Proposals"): the switch's type
  declaration under `frontend/src/testpanel/`; the cast's names and labels are data, not panel texts; every export of
  the text module is a plain string; the switch's stop notice offers "Bliv på siden"; "cancel restores editing" means
  the stop notice's stay choice; the switch lands by the login answer's `role`; the blank page removes any stored login
  before it logs in; P-8's two choices; TASK-15115-T reads only the "Seams" section of 15115's report; TASK-15115-T uses
  the real `AuthProvider`.
- **Bases:** TASK-15114 starts from local master **at or after `6f400261`** (TASK-15117 merged as `f6b56205`). It
  edits none of `SkemaPage.tsx`, `Header.tsx`, `pageSaves.ts` or `useSkema.ts`, and merges master before its gate.
- **The junction (every `ux` worktree):** from PowerShell,
  `New-Item -ItemType Junction -Path <your worktree>\frontend\node_modules -Target C:\Users\b200895\source\repos\StatsTid\frontend\node_modules`.
  Never `npm install` or `npm ci` in a worktree.
- **Reports:** the main checkout's `.claude/plans/s151/reports/`; if that write is refused,
  `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/reports/`, and say so.
- **The build lock:** `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/build.lock`, as the briefs give it.
- **No W2 merge before CI-W1 is green** (`ci/s151-w1`, PR #108, run `50800795794`).

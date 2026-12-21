# S151 W2 briefs: the drafter's report

*By the `planner` (Opus 5.5), 2026-12-21, from the FINAL plan (`.claude/plans/PLAN-s151.md`, committed `081046a3`) and the refinement r11, read against the merged code at local master **`f6b56205`**. Every file:line below was opened at `f6b56205`. Nothing outside `.claude/plans/s151/` was written. No code, build or test was run; the only commands were `git` reads and `grep`.*

## In plain words

Three wave-2 briefs are written, one per agent task:
- **TASK-15114** builds the test panel's core: the test-mode switch, the login page's demo list, the strip, the one-tab lock, the record of the app's requests, the user switch with its blank login page, every text the panel shows, and the script that proves none of it reaches a production build.
- **TASK-15115** keeps the panel's login alive: an hourly renewal, a hold on a request that would leave with an ended login, and the guard against a late "not logged in" answer to a login the panel has already replaced.
- **TASK-15115-T** is TASK-15115's independent test pass. It tests that guard from outside, through the app's real request code.

**What I found** while checking the plan against wave 1's merged code:
- **One genuine fork for the Orchestrator** (Q-1, below): may the "Anden demobruger" field take any username, or only demo ones?
- **Ten points with a clear best answer** inside the plan, drafted into the briefs as proposals (P-1 … P-10).
- **One fact that moved while I drafted:** TASK-15117 merged (`f6b56205`), so the briefs name that commit as the minimum base. This is item C-1 below.
- **A few line slips and two tooling traps**, each corrected or warned about in the brief that carries it.

None of them changes a requirement in r11.

## 1. Files written

| Brief | Path | Lines |
|---|---|---|
| TASK-15114 | `C:/Users/b200895/source/repos/StatsTid/.claude/plans/s151/TASK-15114.md` | 831 |
| TASK-15115 | `C:/Users/b200895/source/repos/StatsTid/.claude/plans/s151/TASK-15115.md` | 615 |
| TASK-15115-T | `C:/Users/b200895/source/repos/StatsTid/.claude/plans/s151/TASK-15115-T.md` | 472 |

**How the verbatim parts were made.** As in W1, every verbatim block was copied by a script from its source lines, never retyped:
- **from the plan:** the ledger rows, the shared-file rows, the never-extras rows, the mutation rows, the AC rows, PC-n, DV-1, P-1 … P-6, O-5, O-6, BC-2, and Blocks A, B, D, F and G;
- **from the refinement:** r11's lines;
- **from `docs/AGENTS.md:328-364`:** Block B's text.

The script is `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/w2briefs/assemble.js` (W1's, unchanged), with the templates `T-15114.md`, `T-15115.md`, `T-15115-T.md` beside it. A line `@@PLAN:a-b@@` (or `REF`, `AGENTS`) is replaced by exactly those lines. To change a brief, edit its template and re-run:

```
node assemble.js C:/Users/b200895/source/repos/StatsTid T-<id>.md C:/Users/b200895/source/repos/StatsTid/.claude/plans/s151/TASK-<id>.md
```

**Placeholders left on purpose:**
- `{{CONVENTIONS.md verbatim}}` (line 1 of each brief);
- one `{{KB verbatim: <path>}}` per ledger KB entry: ADR-011, ADR-007, PAT-018 and PAT-032 for TASK-15114; ADR-007 and PAT-032 for TASK-15115; ADR-007 for TASK-15115-T. Each path exists under `docs/knowledge-base/`;
- the § "Orchestrator rulings at dispatch" at the end of each brief, with a line under each title saying that it governs.

**What each brief carries that the W1 briefs did not:**
- **The W1 junction ruling, corrected.** All three briefs give the PowerShell form, `New-Item -ItemType Junction -Path <worktree>\frontend\node_modules -Target C:\Users\b200895\source\repos\StatsTid\frontend\node_modules`, and say that the Git Bash `mklink` form fails on the slashes.
- **Wave 1's real names.** A section "What wave 1 left you, as merged" gives `pageSaves.ts`'s real exports with their signatures and lines, and the cast file's real fields.
- **The order of the three tasks.** TASK-15115 and TASK-15115-T depend on TASK-15114 merged, and the briefs say so. TASK-15115-T reads only one section of TASK-15115's report (P-9).

## 2. Needs a ruling

### Q-1: The "Anden demobruger" field: any username, or only demo users?

**Plain words.** r11 point 3 offers "a field for any other **demo** user" (REF:113). The panel only ever runs against the local test stack:
- it is bound to `localhost`;
- the dev server proxies `/api` to `localhost:5100` (`frontend/vite.config.ts:9-11`);
- r11 says "never on the server side" (REF:70-71).

In that stack the base test users share the demo users' password. `admin01` and `emp001` carry the same password hash as `demo_admin` (`docker/postgres/init.sql:1157`, `:1166`; `docker/postgres/99-demo-seed.sql:30`), so a field that takes any name can log in as them too.

| Option | What it means | Trade-off |
|---|---|---|
| **(A) Any username** *(lean)* | The field logs in whatever name is typed, with the shared password. A wrong name fails like any failed login. | The smallest change: no check and no extra text. Every user in this stack is test data, and the field's label says what it is for. **Given up:** the word "demo" in r11 is not enforced. |
| **(B) Only names starting `demo_`** | Anything else is refused with a panel text, a new constant on the boundary list. | Matches r11's wording literally. **Given up:** one more check and text, and no switch to the base test users (`admin01`, `emp001` …), who are just as much test data. It also adds nothing to r11's risk R6 ("never pointed at real people's data"), because the address the panel talks to is fixed to `localhost` in the config. |

**Lean (A).** **As drafted:** TASK-15114's brief does not choose. § 4d says "for any other demo user (see the Orchestrator's ruling on `W2-briefs-report.md` Q-1)". The ruling at dispatch settles it.

## 3. Proposals (a clear best answer inside the plan; drafted into the briefs, not asked)

**P-1. The compile-time switch's type declaration lives under `frontend/src/testpanel/`** (TASK-15114 § 1).
- `tsc` checks `src` only (`frontend/tsconfig.json:20`), so the `define`d boolean needs a declaration.
- `frontend/src/vite-env.d.ts` is outside TASK-15114's authorized files. A types-only `.d.ts` under `testpanel/**` is inside them and holds no code.
- **Alternative if you prefer:** authorize a one-line edit of `vite-env.d.ts` at dispatch.

**P-2. The cast's names and Danish labels are data, not panel texts** (TASK-15114 § 3; the W1 heads-up, `W1-briefs-report.md` §6).
- They stay out of the text module and off the boundary list.
- "Medarbejder", "Leder" and "HR" are product words: on the list they would turn the product's own build red.
- The cast's presence in a build is still caught by `demo_styx1` and `demo_admin`, which are on the list (P-3).

**P-3. Every export of the text module is a plain string** (TASK-15114 § 3).
- The plan's term-list test compares "every export" with the script's list, and the red fixture must "observably use every export" (P-3, `PLAN-s151.md:220-229`).
- A function-valued export would defeat both. A text that carries a name is put together from fixed constants in panel code.

**P-4. The switch's stop notice offers "Bliv på siden" for staying** (TASK-15114 § 3).
- r11 says only "the tester chooses 'Skift alligevel' or stays" (REF:162).
- The product's "Log ud" notice already uses that phrase for staying (`frontend/src/components/layout/Header.tsx:100`). PC-8 names it as a product text the panel may reuse, kept off the list.

**P-5. "Cancel restores editing" (AC-2) means the "stay" choice at the stop notice** (TASK-15114 § 4e). r11 offers no other cancel (REF:161-162), so no cancel button during the wait is built.

**P-6. Where the switch lands is decided by the login answer's `role`** (TASK-15114 § 4f; PC-14).
- A user typed into "Anden demobruger" has no cast row, so the cast's `roleId` cannot decide.
- The answer carries the first role assignment by hierarchy (`src/Backend/StatsTid.Backend.Api/Endpoints/AuthEndpoints.cs:104`, `:166`; ordered at `src/Infrastructure/StatsTid.Infrastructure/RoleAssignmentRepository.cs:25`; levels at `docker/postgres/init.sql:1101-1105`). So it matches the cast for every cast person: Emil, who holds both LOCAL_HR and LOCAL_LEADER, lands on HR's follow-up page as the cast intends.

**P-7. The blank page removes any stored login before it logs in** (TASK-15114 § 4f).
- Then "nothing from the previous person remains" (REF:167) even when the new login fails.
- A failed login leaves nobody logged in, and its way back is the login page.
- The switch has already flushed and checked the page before it left, so nothing unsaved is lost.

**P-8. Two practical choices about what the panel holds.**
- **The login a request carried stays in memory only:** never in storage, the console or the strip, since it is a credential (TASK-15114 § 4c).
- **The hold applies only to requests that carry a login** (TASK-15115 item 10). The app's own login request (`frontend/src/contexts/AuthContext.tsx:98`) and the health page's reads (`frontend/src/pages/HealthDashboard.tsx:30`) carry none. Holding the app's login request on a renewal would make it wait on the login it is trying to get.

**P-9. TASK-15115-T reads exactly one section of TASK-15115's report, pasted into its prompt** (TASK-15115 § Report; TASK-15115-T header).
- The pass must call the panel's install and renewal functions, so it needs their names. It must also stay blind to the implementer's reasoning (Block D).
- TASK-15115 writes a section headed `## Seams for TASK-15115-T`: names and signatures only, including the exact line MR-2 switches off and the comparison MR-3 widens. The Orchestrator pastes it in, which is the "inline what the agent needs" rule (`docs/AGENTS.md:238-246`).
- TASK-15114 likewise writes "the seams TASK-15115 builds on" for TASK-15115.
- These are the same pattern as W1's TASK-15111 → TASK-15114/15115 contract section and TASK-15113 → TASK-15113-T.

**P-10. TASK-15115-T uses the real `AuthProvider`, not the sibling's mocked `useAuth`** (TASK-15115-T contract item 2).
- The plan's harness pointer, `frontend/src/components/guards/__tests__/RequireAuth.test.tsx:163`, sits in a file whose `useAuth` mock has a `logout` that never touches storage (`:38-55`). Through that mock, "B is still stored, the session is not ended" (case 2) and "ends the session" (case 3) cannot be seen in storage.
- The real provider's `logout()` removes the stored login (`frontend/src/contexts/AuthContext.tsx:124-133`). The precedent is W1's TASK-15111-T, which used the real provider.
- A mock is allowed only if its `logout` clears storage the same way, with the reason stated.

**Also drafted, as named mutation forms** (TASK-15114 § 6; to be named in the report before running):
- **MN-1** ("the switch skips the product flush"): `flushAndLock()` replaced by `lock()`.
- **MN-4** ("the switch's page lock is not taken"): the merged `flushAndLock()` always takes a holder at the call (`frontend/src/lib/pageSaves.ts:89`), so the mutation's real form is releasing that holder as soon as the flush answers.

**Cases the plan's mutation list does not cover** get a mutation the agent names before running it (ruling F-W6):
- TASK-15114: the 1.5 s-since-click case, cancel, the tab lock's free-again case, and the term-list case;
- TASK-15115: cases 1, 2, 5, 8, 10, 11 and 13 of its list;
- TASK-15115-T: case 3 and case 4's after-"Log ud" half.

## 4. Brief contradictions (claim · what the code shows · file:line at `f6b56205`)

**C-1 · The Orchestrator's brief to me: "master `dc2d94b3`", and "TASK-15117 … running in parallel with 15114; it touches `SkemaPage.tsx`, `Header.tsx`, `useSkema.ts` alert wording and a `pageSaves` test"**
- **What the code shows.** TASK-15117 is **merged**: `8e06a89e`, `fcbbe08f`, merge `f6b56205`, after its brief `e1358876`.
  - `git diff --stat dc2d94b3 f6b56205` lists `SkemaPage.tsx` (6 lines), `Header.tsx` (4 lines, a comment), `Header.logoutHung.test.tsx` and `pageSaves.test.ts`.
  - It did **not** touch `useSkema.ts`; its own brief forbids it (`.claude/plans/s151/TASK-15117.md:27`). `pageSaves.ts` is unchanged.
- **Disposition in the briefs.**
  - All three briefs name **`f6b56205`** as the minimum base, or a later sha the Orchestrator names.
  - TASK-15114's brief keeps the instruction as given: it must not edit `SkemaPage.tsx`, `Header.tsx`, `pageSaves.ts` or `useSkema.ts` (nor 15117's two test files), and it merges LOCAL master before its gate.
  - Every citation of `SkemaPage.tsx` was re-read after 15117's merge: the registration at `:1199`, `editLocked` at `:583-584`, the two "refused while locked" guards at `:1442` and `:1552`.

**C-2 · The ledger row for TASK-15114: the month read at "`frontend/src/hooks/useSkema.ts:381`"** (`PLAN-s151.md:506`)
- **What the code shows.** The `GET /api/skema/{employeeId}/month` call is at **`:384`**; `:381` is the wait for the page's saves.
- It was at `:381` at the plan base `b311519f`; TASK-15111's fix-up 2 (`c745c348`, `c7bffd9b`) added three lines above it.
- **Disposition.** The ledger row is pasted verbatim; the brief's contract and its "Brief contradictions" section cite `:384`.

**C-3 · PC-5 (`PLAN-s151.md:99`): `flushAndLock()` "returns the outcome with its release"**
- **What the code shows.** `async flushAndLock(): Promise<{ outcome: SaveOutcome; kinds: SaveKind[]; release: () => void }>` (`frontend/src/lib/pageSaves.ts:88`). `kinds` was added by TASK-15111's fix-up 3 (`26413808`).
- The holder is taken synchronously, before the first `await` (`:89`).
- **Disposition.** The code governs, as the Orchestrator's brief to me says. All three briefs give the real signature. TASK-15114 may ignore `kinds`.

**C-4 · PC-5: `busyCount` at "`SkemaPage.tsx:547-551`"**
- **What the code shows.** `busyCount` is at `:576-577`, and the registry's lock is folded into `editLocked` at `:583-584`.
- **Disposition.** Context only (no W2 task edits `SkemaPage.tsx`); noted in TASK-15114's brief.

**C-5 · r11's fact rows that W2 relies on cite `SkemaPage.tsx` and `TeamOversigt.tsx` lines from `a92944b2`** (REF:50, :63)
- **What the code shows.** Wave 1 changed both files, so those numbers moved. For example, the address read is now `SkemaPage.tsx:325-330` and `TeamOversigt.tsx:445-456`.
- **Disposition.** The rows are pasted verbatim. Each brief's label over them says which files' lines moved, and the contract cites the current lines.

**C-6 · P-4's harness precedent "`frontend/src/lib/__tests__/api.test.ts:21-24`"**
- **What the code shows.** The reload stub spans `:21-26`: the comment at `:21`, the `defineProperty` at `:23-26`.
- **Disposition.** TASK-15115-T's brief cites `:21-26`. A slip only.

**C-7 · The W1 dispatch ruling's junction command, `cmd //c mklink /J …` (Git Bash)** (`.claude/plans/s151/rulings/w1-dispatch.md:20-24`)
- **What happened.** A W1 agent found it fails on the slashes (the Orchestrator's brief to me; `TASK-15117.md`'s header already uses the PowerShell form).
- **Disposition.** All three briefs give the PowerShell `New-Item -ItemType Junction …` form and say why.

## 5. Facts the briefs rely on that the plan did not state (checked at `f6b56205`)

**Two tooling traps, each warned about in TASK-15114's brief:**
- **A `.ts` test cannot import the boundary script directly.**
  - `frontend/tsconfig.json` is `strict` (`:14`), with no `allowJs`, and `npm run build` runs `tsc` over `src`. So `import … from '../../../scripts/check-build-boundary.mjs'` in the term-list test fails with TS7016 (an untyped module).
  - A declaration file beside the script is outside TASK-15114's files.
  - The house way to read a file outside `src` is `import.meta.glob(…, { eager: true })` (`frontend/src/hooks/__tests__/dayAllocationParity.test.ts:54-59`), with a non-vacuity check.
- **`LoginPage.module.css` ships in every build,** because the page imports it whatever the gate.
  - CSS-module class names reach the production CSS, so a class named with a boundary term (say `.testpanelCast`) would turn AC-5 red.
  - The brief says: panel styles go in a CSS module under `testpanel/`.

**Things checked so the briefs can rely on them:**
- **The cast file compiles as a plain JSON `import`.** Under `moduleResolution: "bundler"` (`frontend/tsconfig.json:9`), the installed TypeScript 5.9.3 defaults `resolveJsonModule` to on (`frontend/node_modules/typescript/lib/typescript.js:22026-22040`).
- **The gate is a literal `false` in vitest.** Vitest loads the Vite config with command `serve` and mode `test` (`frontend/node_modules/vitest/dist/chunks/index.6pLw0FLK.js:3899-3900`, `:9420`), so panel code is reached in tests only by importing it directly.
- **No product file contains a boundary term today except the login page's five usernames.**
  - `git grep -i -F` over `frontend/src` (outside `testpanel/`) and `frontend/index.html`: 0 hits for every P-3 text and for `/__test/`.
  - 4 hits for `demo_styx1` and 1 for `demo_admin`, all in `LoginPage.tsx:29-49`, which TASK-15114 removes.
  - "Log ud alligevel" is at `Header.tsx:101`.
- **Nobody reads the login page's demo list.** No vitest or browser test does (`git grep "Test-personaer\|Udfyld login" -- frontend` finds only `LoginPage.tsx:108`, `:119`). Nothing outside `frontend/` mentions `LoginPage` any more: `tools/`, `tests/`, `src/` and the launch skill are clean.
- **The switch needs a plain HTML route on the dev server, and nothing exists there yet.** `frontend/public/` and `frontend/scripts/` do not exist yet, and `frontend/index.html` has only `#root` and `main.tsx`.
  - HTML served by a custom middleware does not pass through Vite's HTML transform, so React's fast-refresh preamble is missing from it. The brief gives the two ways round this.
- **Renewing as "the same person" works through the token's `sub`.**
  - The JWT `sub` is the user id (`src/Auth/StatsTid.Auth/JwtTokenService.cs:27`; `AuthEndpoints.cs:157`, `:165`).
  - In the demo data the user id equals the username (`99-demo-seed.sql:30`, `:2020`).
- **The renewed login takes effect without a reload.** No product file takes `token` from `useAuth()`. Both request functions read the stored login as they send (`frontend/src/lib/api.ts:62`, `:597`). The header objects they pass are plain records (`:63-68`, `:598-603`), but `apiFetchWithEtag` also accepts `Headers` or arrays from callers (`:606-616`).
- **`src/` is unchanged since the plan base** (`git diff --stat b311519f f6b56205 -- src` is empty). PC-3's 401 census therefore still holds; its lines were re-opened:
  - `Program.cs:651-659`;
  - `DenialLoggingAuthorizationResultHandler.cs:106-111`;
  - `AuthEndpoints.cs:16`;
  - `ReportingLineEndpoints.cs:1890`, `:2026`, `:2378`, `:2529`, `:2593`, `:2877`.
- **P-4's calendar lines hold:**
  - `useCalendarBootstrap.ts:40`, `:243`, `:245-248`, `:276-278`, `:281-283`;
  - `RequireAuth.tsx:72-76`, `:87-89`;
  - the error screen's title at `CalendarErrorScreen.tsx:26`.

## 6. Points left to the agents, named so they are not missed

- **When the panel forgets "the employee it came from"** (for "Tilbage til medarbejderen"). TASK-15114 decides and reports.
- **Whether the strip offers a switch from the login page**, where no login is stored. It works: `flushAndLock()` answers "saved" with no page registered (`pageSaves.ts:91`). TASK-15114 reports what it built.
- **Whether the switch's stop notice names what failed** (using `kinds`). It is optional; any such text is a constant on the list.
- **Fable c2 N-2, `(unproven)`.** Does Vite write the mode name into the test-mode build? It is settled by TASK-15114's first clean run of the boundary script, which the brief asks it to quote. Product code reads no `import.meta.env` except `LoginPage.tsx:106`'s `DEV`, which TASK-15114 removes.

## Revision history

| Revision | Date | By | What |
|---|---|---|---|
| 1 | 2026-12-21 | `planner` (Opus 5.5) | The three W2 briefs and this report, at local master `f6b56205`. |

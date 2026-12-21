# PLAN-s151 draft 1 — the planner's report

*Drafter: `planner` (Opus 5.5), 2026-12-21, master `d292e657`. Written as the draft was made. The plan is
`.claude/plans/PLAN-s151.md`. Every file:line below was opened at `d292e657`.*

## 1. What was checked before drafting

- `git diff --stat 154efa70 d292e657 -- src frontend tools tests docker .github` is empty, so r11's code facts
  (checked at `a92944b2`/`154efa70`) still describe the code. Since S150's close (`74087931`) only
  `.claude/skills/launch-demo-system/SKILL.md`, `docker/docker-compose.yml` and one test comment changed outside
  documents (TASK-15110 and told item 6).
- Opened and confirmed every r11 code citation the plan relies on: `api.ts:13`, `:37-39`, `:41-45`, `:62`, `:71`,
  `:77-80`, `:104-105`, `:597`, `:620`, `:625-627`, `:664-665`; `AuthContext.tsx:17`, `:57-71`, `:98`, `:109-111`, `:124-133`;
  `useCalendarBootstrap.ts:40`, `:243`, `:245-248`, `:254-258`, `:264-273`, `:276-278`, `:281-283`;
  `RequireAuth.tsx:72-76`, `:78-80`, `:87-89`, `:91-93`; `App.tsx:85-86`, `:88`, `:91`, `:97`, `:125`;
  `Header.tsx:16-18`; `LoginPage.tsx:9-17`, `:26-52`, `:57`, `:106-110`; `SkemaPage.tsx:271`, `:317-332`,
  `:549-563`, `:584-603`, `:710-728`, `:801-822`, `:828-853`, `:855-864`, `:896-912`, `:939-943`, `:963-993`,
  `:1059-1065`, `:1073-1098`, `:1100-1135`, `:1141-1160`, `:1304-1306`, `:1338`, `:1443-1471`;
  `TeamOversigt.tsx:449`; `playwright.config.ts:19`, `:22`, `:40-45`; `vite.config.ts:7-12`, `:18-23`;
  `package.json:5-14`; `tsconfig.json:20`; `tsconfig.e2e.json:12`; `frontend/.gitignore:2-3`;
  `.github/workflows/ci.yml:171-179`, `:279-323`, `:325`, `:363-369`; `DemoGenerator.cs:49`, `:107`, `:130`, `:138`,
  `:185-190`, `:257-261`, `:374-375`, `:624-627`, `:634-641`, `:657`, `:664-694`, `:710-760`;
  `Program.cs:91-98` (DemoSeed); `ScaleConfig.cs:122`; `ReferenceDateResolver.cs:41`; `DemoLoader.cs:28-37`,
  `:610`, `:804`; `ApprovalEndpoints.cs:682`, `:1877`, `:2024-2028`; `99-demo-seed.sql:13`, `:30`, `:35`, `:59`,
  `:318`, `:319`, `:338`, `:1458`, `:2020`; `CommittedDemoSeedTests.cs:22-31`;
  `StatsTid.Tests.DemoSeed.csproj:37`; `GeneratorStructuralTests.cs:261-288`; `SKILL.md:8`, `:17-27`, `:33-34`,
  `:51`, `:63-65`, `:73-74`; `tools/StatsTid.DemoSeed/README.md:74-97`.
- **The 401 search r11 asks the plan to confirm (r11:147-152), re-run at `d292e657`:**
  `git grep -n -E "\b401\b|Unauthorized\(\)|Status401" -- 'src/*.cs'` and a search for status pass-through
  (`Results.StatusCode((int)…)`) in Backend, Infrastructure and Auth. Result: the same three places as at
  `154efa70` and nothing else. The login check, before any route (`Program.cs:651-659`;
  `DenialLoggingAuthorizationResultHandler.cs:106-111`, which hands the result to the built-in handler); the login
  route (`AuthEndpoints.cs:16`, its refusals `:66`, `:72`, `:97`, `:186`, `:192`); and the six reporting-line routes'
  first check (`ReportingLineEndpoints.cs:1890`, `:2026`, `:2378`, `:2529`, `:2593`, `:2877`). No Backend code
  passes a downstream status through. **Confirmed: no route answers 401 after writing.**
- **Is there a Playwright browser on this machine?** No. `%LOCALAPPDATA%\ms-playwright` does not exist; the node
  package is installed (`frontend/node_modules/playwright-core`). See Q-1.

## 2. How each r11 acceptance criterion was placed

| AC | Group (r11) | Task that writes the test | Where it runs | Red-first, and where it is recorded |
|---|---|---|---|---|
| AC-1 | demo stack | TASK-15116 | owner's other machine, the one command | none required by r11 (a journey test); first green run is the recorded close run |
| AC-1b | demo stack | TASK-15116 | owner's other machine | none required |
| AC-1c | CI | TASK-15112 | CI `frontend-build` (vitest) | the valid-month case F (red on the base, which opens on today's month); the out-of-range cases R (the base already opens today's month), proved by MT-1; 15112's report |
| AC-2 demo stack | demo stack | TASK-15116 | owner's other machine | none required |
| AC-2 own answers | own answers | TASK-15116 | owner's other machine (and here if Q-1) | none required |
| AC-2 CI | CI | TASK-15114 | CI `frontend-build` | N: named mutations MN-1, MN-2; 15114's report |
| AC-3 own answers | own answers | TASK-15116 | owner's other machine (and here if Q-1) | **r11-required:** the two late-401 tests red against the patch variant (in-app login, no empty page, guard off), MB-1; 15116's report |
| AC-3 CI, panel module | CI | TASK-15115 (the hold cases); its typing, quiet-time and cancel cases are AC-2's, written once by TASK-15114 | CI `frontend-build` | N: MR-1, MR-4 (and MN-1, MN-2); the two tasks' reports |
| AC-3 CI, guard (e) cases 1-4 | CI | TASK-15115-T | CI `frontend-build` | **r11-required:** cases 1 and 2 red with the guard off, MR-2; 15115-T's report. Case 2 delivered within the calendar read's 10-second limit (`useCalendarBootstrap.ts:40`; reviewer c5 N-1) |
| AC-3b vitest twin | CI | TASK-15111-T | CI `frontend-build` | **r11-required:** red on the base (written before the fix, through the UI only, so the red is an assertion and the file compiles there); seven cases F, three R (nothing pending, refused-before-click, "send month" after a refusal), each R with its mutation (MF-3, MF-4, MF-5); 15111-T's report and CI-R1 |
| AC-3b CI browser test | CI | TASK-15111-T | CI `e2e-tests` | **r11-required:** red on the base in CI-R1 (a throwaway run); the run id in the sprint log |
| AC-3c | CI | TASK-15115 | CI `frontend-build` | N: MR-4; 15115's report |
| AC-4 | CI | TASK-15113-T | CI `build-and-test` (DemoSeed step) | F: red with the cast file but with 15113's generator change reverted by Block A's patch; plus M-D1; 15113-T's report. The test names no member the sprint creates (no assertion on the new skip list), so it compiles on the base; a skipped guarantee fails its state assertions, which is what REF:327 asks. PRE-1 runs the generator at 2027-01-01 first. Byte identity of the committed SQL: `CommittedDemoSeedTests` unchanged plus the GOLDEN-CHECK |
| AC-5 | CI | TASK-15114 (the search script) + the Orchestrator (the CI step) | CI `frontend-build`, after the build | **r11-required:** red once by a deliberate import, run by 15114 in its worktree, every absent term reported found (P-3); 15114's report (Q-3 offers a CI-observed red instead) |

## 3. How each "the plan chooses" was settled (the plan's § "What the plan settles")

| r11 text | Choice | Why |
|---|---|---|
| r11:135 "The plan chooses the mechanism; the lean is to hold and renew in place" | **PC-1:** hold and renew in place, in a test-mode wrapper around `window.fetch` that the panel installs before the app's first request; the header is rewritten on release (r11:129-130's second option) | Both request functions call the global `fetch` (`api.ts:71`, `:620`) after reading the login (`:62`, `:597`), so a wrapper sees every app request at the moment it leaves and needs no product change, which keeps (d) (`handle401` unchanged) literally true. The lean holds; nothing in the code makes it fail |
| r11:126 "ends within a short margin" | **PC-2:** 120 seconds | Covers a browser clock up to two minutes behind; with the server's one minute (`JwtValidationSetup.cs:82`) a request is judged with three minutes to spare; the hourly renewal keeps a live login far from its end, so the margin only matters after a sleep |
| r11:141-145 (e) resend | **PC-3:** inside the same wrapper call; otherwise the wrapper rejects like a network error, which `api.ts:104-105`, `:664-665` turns into an ordinary failure (status 0) | Returning the 401 to `api.ts` would run `handle401` (`:77-80`) and clear the other person's login; a rejection never reaches it |
| r11:147-148 "The plan confirms that no route answers 401 after writing" | **Confirmed** at `d292e657` (§1 above) | — |
| r11:188-190 "the flush must also report it; the plan chooses how" | **PC-4:** both flushes return a three-valued outcome (saved, refused, failed); "send month" and the preference flush map refused to today's `true`; "Log ud" stops on refused or failed; "Log ud" runs both flushes, as the preference flush does (`SkemaPage.tsx:1304-1306`) | r11 says "reported as its own outcome"; a boolean cannot carry it. Running both saves more of what was typed before the notice |
| r11:118 "a page with delayed saves registers its flush" | **PC-5:** a module-level registry in product code | The panel lives in its own React root outside the app's providers (point 7), so a React context could not reach it; one module instance is shared by both roots |
| r11:87-88 "the login page reaches it behind the same gate" | **PC-6:** a compile-time boolean set by `vite.config.ts` from the mode (`testpanel`), false in every other mode; reached from `main.tsx` (which hands app start to the panel, needed for "loads nothing" in a second tab) and `LoginPage.tsx` only | A literal `false` is removed by the bundler; AC-5 proves it on every build |
| r11:328 "added by the plan once named" | **PC-8:** a closed list of panel-only texts, used verbatim | AC-5 needs the list before the code exists |
| r11:280-283 owners | **PC-9:** generator and README → `backend-infrastructure` (the DemoSeed task, S150's TASK-15022/15045 precedent); CI workflow and launch skill → Orchestrator; frontend tests → `ux` (separate spawns for the passes); AC-4 → `test-qa` | `docs/AGENTS.md:35`, `:40`; adjudication c1 N-5 |
| r11:161 "any write since the page was opened" | **PC-10:** since the app loaded in this tab | Every switch loads the app afresh (r11:167), so this is the page the tester worked on since the last switch; following route changes inside the app would need the panel to watch the router |
| r11:74-91 the cast file | **PC-11:** `frontend/src/testpanel/testpanel-cast.json`, JSON so the C# test reads it (the S150 shared-table precedent, `dayAllocationParity.test.ts:56`) | — |
| AC-5 "the step is shown red once by a deliberate import, recorded in the task report" | **PC-7:** the step runs a script owned by TASK-15114, which shows it red in its worktree with every absent term found | the red is the step's own logic on a real production build; Q-3 offers a CI-observed red |
| r11:314 "its own folder and setup, no retries" | **PC-12:** `frontend/playwright.testpanel.config.ts` and `frontend/e2e-testpanel/**`; outputs under the ignored folders; added to `tsconfig.e2e.json` | `playwright.config.ts:19`, `tsconfig.e2e.json:12`, `frontend/.gitignore:2-3` |
| r11:299-305 the one command | **PC-13:** `npm --prefix frontend run test:panel`, a node script; `--own-answers-only` for this machine | node is a prerequisite already; portable to the other machine |
| r11:168-169 landing | **PC-14:** roles other than the three named land on the app's root (`App.tsx:88`) | r11 names three roles only |
| r11:122-123, :158-162 what counts as a write | **PC-15:** every non-GET app request except `/api/auth/login`; the panel's own requests never | a mistyped password would otherwise stop the next switch |
| AC-4's 2027-01-01 run "outside the repository" | **PC-16 / PRE-1**, before TASK-15113 dispatches, by the Orchestrator, at all three dates, also checking the three reporting edges | the planner may not run builds |
| r11:96-98 the named skip line | **PC-17:** all three guarantees, Klaus' included, through a `SkippedGuarantees` list (the `MovedAbsences` precedent, `DemoGenerator.cs:49`, `:185-190`), printed by the command line | AC-4's wording covers all three |
| AC-2's typing (r11:317) | **PC-18:** Dorte's current month, never the guaranteed one | typing into the guaranteed month would unbalance it and break AC-1's send |

**Two declared deviations** for Step 0b (the plan's § "Declared deviations"): **DV-1**, the ended-login check also runs
every 30 seconds and on wake, so "typing is locked until the login is renewed" holds from the wake (AC-3's sleep
sentence); **DV-2**, "Log ud" runs both flushes even when the first fails, as the preference flush does, where "send
month" stops at the first.

## 4. Facts found that contradict r11 or the brief (all minor; none changes a requirement)

1. **r11:49 `.gitignore:51`** · `:51` ignores `tools/StatsTid.DemoSeed/demo-manifest*.json` (the pinned manifests);
   the rolling manifest the recipe writes is ignored by `:59` (`tools/StatsTid.DemoSeed/.local/`). r11's consequence
   ("a CI test must run the generator") holds.
2. **r11:45, :86 `LoginPage.tsx:26-53`** · the list closes at `:52`; `:53` is blank. Trivial.
3. **The brief: "Whether this machine has a Playwright browser is unknown."** · It has none (§1). Q-1.
4. **Not a contradiction, a constraint r11 does not state:** CI's Playwright run picks up every spec under
   `frontend/e2e/` (`playwright.config.ts:19`), and CI's typecheck of the browser layer covers only `e2e` and
   `playwright.config.ts` (`tsconfig.e2e.json:12`). So the panel's browser tests need their own folder and config,
   and that folder must be added to `tsconfig.e2e.json` to be typechecked in CI.
5. **Constraint:** a new output folder under `frontend/` that is not ignored would block the close (gate 4,
   `docs/WORKFLOW.md:45`); only `/playwright-report/` and `/test-results/` are ignored (`frontend/.gitignore:2-3`).
6. **Constraint:** anything under `frontend/public/` is copied into every production build, so the empty page
   must never live there.
7. **A proof hazard in AC-5 as written (P-3):** a minifier may write non-ASCII characters as escapes, so a
   search for "allerede åben" could miss a string that is present and pass. The plan requires the red run to show
   every absent term found.
8. **Sprint-log staleness (Orchestrator items, not plan content):** `SPRINT-151.md:13` (Refinement row) still says
   r6/r8; `:96` (Handoff "Phase") says "refinement Step 4"; `:89` lists TASK-15110 as "open" although it is
   committed (`a92944b2`). The close guard needs a DONE (Q-5).
9. **A behaviour change r11 implies but does not spell out:** moving the login page's list behind the test-mode
   gate means plain `npm run dev` (and CI's browser tests) no longer shows any demo list on the login page. Told
   consequence in the plan; the launch skill changes with it.

## 5. Questions for the Orchestrator (each with a lean; repeated in the plan)

- **Q-1** Install Playwright's Chromium on this machine (`npx playwright install chromium` in `frontend/`) before W2?
  **Lean: yes.** Without it the r11-required red run of the two late-401 browser tests (MB-1) and every own-answers
  test can first run on the owner's machine, at the slowest loop of the sprint.
- **Q-2** An early, unrecorded run on the owner's other machine after W3 merges, before K? **Lean: yes.** It settles
  Fable c2's open `(unproven)` N-5 (does the other machine have what the command needs) before the recorded run.
- **Q-3** AC-5's red-once: in 15114's worktree with the CI step's own script (lean), or a throwaway CI run
  (+1 run, about 2 hours)?
- **Q-4** Codex at Step 5a for TASK-15114 (lean yes: test-mode logins and the production-build boundary) and
  TASK-15116 (lean no: tests and a script; Step 7a sees it).
- **Q-5** Mark TASK-15110 DONE when CI-R1 shows Smoke and E2E starting the stack? **Lean: yes.**
- **Q-6** Fold CI-W2 into C-2 (lean yes, unless W2 needed a fallout task).

## 6. Needs a ruling

None for the owner. DV-1 (the wake check also locks and renews) and DV-2 (both flushes on "Log ud") are for Step 0b
to confirm; each lean follows r11's own text (AC-3's sleep sentence; point 8's "the same flush"). The cut order in the
plan changes r11 in every row, so any cut would need the owner.

## 7. Two points a reviewer may raise, answered in the plan

- **Why not a React context for the page-saves registry?** The panel is drawn outside the loading gate (point 7), in
  its own React root, so it sits outside every provider of the app (`App.tsx:60-70`).
- **Why may the renewal write only `localStorage`?** Nothing in `frontend/src` reads the React state's token except
  `isAuthenticated` (`AuthContext.tsx:142`; `git grep "\.token\b" -- frontend/src` finds only `data.token` in the
  login), and both request functions read the stored login on every request (`api.ts:62`, `:597`).

## Revision history

| Revision | Date | What |
|---|---|---|
| 1 | 2026-12-21 | Written with draft 1 of the plan; corrected while drafting (`api.ts:104-105` for the catch; AC-1c's and AC-3b's R cases with their mutations; AC-4 kept free of new members so its red is an assertion). |

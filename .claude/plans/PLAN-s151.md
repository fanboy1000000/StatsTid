# PLAN — Sprint 151: the test panel, Part 1 — switch user, and "Log ud" keeps the last entry (QUAL-302)

*Draft 2, 2026-12-21, by the `planner` (Opus 5.5), for Step 0b cycle 2 on both lenses. Draft 1 (`b311519f`) had Step 0b
cycle 1: Codex BLOCKED, Fable APPROVED-WITH-WARNINGS. Draft 2 carries the Orchestrator's rulings on both reviews
(`.claude/plans/s151/rulings/step0b-c1.md`) and on draft 1's questions (`.claude/plans/s151/rulings/plan-d1-questions.md`);
§ "Step 0b cycle 1 → draft 2" says where each landed. The plan implements the refinement
`.claude/plans/test-panel/REFINEMENT-test-panel.md` **r11 (READY)**, Part 1 only, including point 8 ("Log ud",
QUAL-302), and re-decides nothing in it. "REF:n" below is r11's line n. Every place r11 says "the plan chooses" is
settled in § "What the plan settles" (PC-n), with the reason; where the code disagrees with r11 or a brief it is a
brief contradiction (BC-n); where the plan departs from r11's text it is a declared deviation (DV-n), both now
confirmed. Every file:line was opened at `d292e657` (draft 1) or `b9181020` (draft 2's additions); both are
code-identical to the plan base. The drafting reports, with the citations checked, are
`.claude/plans/s151/PLAN-draft1-report.md` and `PLAN-draft2-report.md`. The per-task briefs are not part of this plan:
the Orchestrator writes them wave by wave from the ledger rows.*

| | |
|---|---|
| **Status** | **FINAL** (draft 2 + the Orchestrator's cycle-2 and cycle-3 edits). Step 0b: cycle 3 Codex **APPROVED**; Fable APPROVED-WITH-WARNINGS 0 / 2 / 2, its two warnings ruled in here with no further plan cycle needed (its own words), verified at TASK-15111's and TASK-15114's Step 5a. No code has changed in S151 except TASK-15110 (`a92944b2`). |
| **Drafter** | `planner` (Opus 5.5), 2026-12-21 (drafts 1 and 2). |
| **Plan base** | master **`b311519f`** (draft 1's commit). `git diff --stat 154efa70 b9181020 -- src frontend tools tests docker .github` is empty, so r11's code facts still hold; `b9181020` (the cycle-1 rulings and the sprint log) is documents only. Every brief names `b311519f` or later (ruling F-N5). Working tree: only untracked planning files (the S150-era `.claude/plans/s145/**`, `s146/ADR-043-draft.md`, `Tidligere udbud/`). |
| **Base commit (Step 7a)** | **`74087931`**, the S150 close commit (`docs/sprints/SPRINT-151.md:10`; `docs/WORKFLOW.md:38`), so `d3bf98bc`, `16704cbe`, `172e1881`, `44f178d2` and TASK-15110 fall inside S151's Step-7a diff. |
| **Inputs** | r11 (READY at Step 4 cycle 5); the adjudications `.claude/reviews/S151-refinement-adjudication-c1.md` and `-c2.md`; the review record at REF:359-403; the internal lens's last refinement note, `.claude/reviews/S151-refinement-reviewer-c5.md` (N-1: case 2 within the calendar read's 10-second limit); **Step 0b cycle 1:** `.claude/reviews/S151-plan-codex-c1.raw.md`, `.claude/reviews/S151-plan-reviewer-c1.md` and the rulings on them; `docs/sprints/SPRINT-151.md` (rulings in force, told items 1-8, the task ledger, the Plan Review at `:231`); `.claude/plans/PLAN-s150.md` (the structure followed here, scaled down); `docs/WORKFLOW.md` Steps 0-7 and § Model Routing; `docs/AGENTS.md`; the R1 census `.claude/plans/s151/reports/R1-test-panel-vs-S150.md`. |
| **Theme** | The test panel, **Part 1 (switch user)**: a coloured strip that says who you are and switches between the demo people with a real login each time, so a month can be followed from employee to leader and back in one click. Test equipment only: it exists when started with `npm run dev:test`, never in a production build, in CI's browser tests or on the server. **With it, one product fix (QUAL-302, told):** "Log ud" waits for the page's last saves before it removes the login, as "send month" already does. Parts 2 (chat) and 3 (a wrong number) are not in S151. |
| **Owner rulings in force** | `SPRINT-151.md:8`: OQ-K-1 (done as TASK-15110); the direction (test panel, Part 1 first); O-1 … O-3; O-4 was one-time, so **S151 reviews on Fable as normal and no review-floor waiver is owed**; the Ponytail ideas are standing rules, with the per-`(unproven)`-NOTE line at each merge a checked step (`docs/WORKFLOW.md:36`); fix-now-or-later is told, not asked (`docs/WORKFLOW.md:319-340`); OR-F7 (Dependabot PRs #88, #103 stay open); **QUAL-303 postponed** to the full login with Statens SSO; **O-5:** the panel runs on the owner's other machine, its local browser tests run there before the close, and the close records that run (REF:34). Standing: reseed, don't migrate; the complete fix; owner questions one at a time, explained first; review cap 5 per lens; every review on both lenses, saved before anyone acts on it. |
| **Orchestrator model** | **Opus 5.5 seat**, never switched (owner ruling 2026-09-29, `docs/WORKFLOW.md:523-534`). **Drafting:** `planner` (Opus 5.5). **Judgment:** `reviewer` and `adjudicator` on **Fable 5.2** (`claude-fable-5-2`, the floor); a requirement, invariant or ruling question goes to the `adjudicator`. **Implementation** by role name, never with a `model` override: `backend-infrastructure` (Opus 5.5); `ux`, `test-qa`, `constraint-validator`, `trace` (Sonnet 5.5) (`docs/WORKFLOW.md:370-380`). **External lens:** Codex. Each tier's resolved id is read at its first spawn (`docs/WORKFLOW.md:488-493`). |
| **Predecessor** | S150: close `74087931`, close run `50631446374` green; C-5 `d3bf98bc`, run `50672167747` green; `172e1881`, run `50677547965` green (`SPRINT-151.md:9`). |
| **Baseline** | S150 final (`SPRINT-151.md:15`): Unit 2501 · DemoSeed 203 · Regression 3536 · Smoke 10 · vitest 126 files / 1679 · e2e 7 · build 0 errors / 145 warnings · CA2100 114. Re-measured at the first gate, never carried forward. |
| **Size** | **6 dispatch ids + 3 paired passes = 9 agent tasks** (TASK-15111 … 15116; passes 15111-T, 15113-T, 15115-T), plus **3 reserved fallout ids** (TASK-15117 … 15119, DROPPED if unused; they also take TASK-15114's split if it runs long, F-N6, and a text TASK-15115 finds it needs, C-W3). One Orchestrator edit to `ci.yml` (AC-5's step) and the documents. No schema change, no contract change (`openapi.json` and `api-types.ts` untouched), no new event, no server change. |
| **CI budget** | **5 runs ≈ 7.5-15 h** at 1.5-3 h each: CI-R1 (red evidence on 15111-T's tip, the first CI run of S151), CI-W1, C-2 on K, the close push, C-5's push. Contingency +1 (a K′). CI-W2 is folded into C-2 (Q-6, ruled). Plus **one run by the owner on the other machine** (C-2b, after C-2 is green), and an early one offered, not required (Q-2, ruled). |

---

## Plain-language summary (read this first)

**What Part 1 is.** Testing a time-registration system by hand means following one month through several people:
Dorte sends her month, Marianne (her leader) approves it, Dorte sees it approved. Today that takes a logout, a login,
remembering which demo people belong together, and finding the month again. The panel puts a coloured strip on every
page that says who you are and offers "Skift til min leder", "Tilbage til medarbejderen", the whole cast of demo people
and a field for any other demo user. Each switch is a **real login**, so access rules, the two-person rule and the audit
trail are tested exactly as they are; nothing on the server changes.

**Why a switch is more than a button.** The month grid saves one second after typing, so a switch made in that second
could send the last value under the *next* person's login (HR may save on someone's behalf, so the server would even
accept it). The panel therefore locks typing, lets the page send what is waiting, waits until nothing is open, and only
then leaves the app for a blank page that logs in afresh. If a save fails, is refused or hangs, the switch stops at once
and says so, rather than waiting for a quiet moment that would never come. The panel also keeps its own login alive
(renewed every hour, and checked every 30 seconds and when the computer wakes), holds a request that would leave with
an ended login, and ignores a late "not logged in" answer that belongs to a login it has already replaced, sending the
request again with the current one. Three things can lock the page at the same moment ("Log ud", a switch, a login
renewal); each holds its own lock and lets go only of its own, so the page stays locked until the last one is done.
Each of these came from a concrete failure a reviewer showed in the refinement or in the plan's first review.

**The one product fix.** Today "Log ud" removes the login at once, so a value typed in the second before is refused and
lost (QUAL-302, confirmed by trial). From S151 "Log ud" does what "send month" already does, made a little stricter: at
the click it takes in every waiting and unanswered save of both kinds (hours and work time), waits at most 15 seconds
for all of them together, and only then logs out. If any of them failed, was refused or did not answer, it keeps the
login, says so ("Ikke alt er gemt"), and offers "Log ud alligevel" or "Bliv på siden"; closing the notice with Escape or
✕ counts as staying. This ships to every user.

**How the sprint is built.** Three small waves.
1. **W1 — the product parts and the demo data.** "Log ud" (its tests written first and shown failing on today's
   code); the leader's page learns to open on a month given in its address; the cast file; and the demo generator
   guarantees Dorte a filled, unsent month and Charlotte a rejected one.
2. **W2 — the panel.** First the switch (the strip, the one-tab lock, the request record, the switch order, the blank
   page, every text the panel shows); then the login renewal, the hold and the replaced-login guard, with an
   independent test pass for the guard.
3. **W3 — the panel's browser tests and the one command** the owner runs on the other machine. Those browser tests
   are first run here: a test browser was installed on this machine on 2026-12-21.

Then the close: one commit K, CI on K, and once CI is green **the owner's run on K on the other machine** (recorded
with commit, date and counts), both review lenses on the sprint, the close commit, the records.

**What this plan settles that r11 left to it, in plain words** (§ "What the plan settles"):
- The panel watches the app's network traffic at one point, the browser's `fetch`, so it sees every request at the
  moment it leaves and needs no change to the product's request code.
- A request held for an ended login goes out after renewal with the new login written into it.
- "Log ud" learns to tell a refused save apart from a saved one, and gathers both kinds of save at the click under one
  15-second limit; "send month" behaves exactly as today.
- Panel code is reachable from the product through one compile-time switch that is "true" only while the development
  server runs in test mode, and a literal "false" in every production build, even one made in test mode. A CI step
  searches two production builds (the normal one and one made in test mode) to prove nothing of the panel is in either.
- Who builds what: the screens and all frontend tests by the `ux` agent (the paired test passes by separate `ux`
  spawns), the demo generator by `backend-infrastructure` (the S150 precedent), the generator's test by `test-qa`,
  the CI step and the launch recipe by the Orchestrator.

**What it costs.** Nine agent tasks, two at a time at most; five CI runs (about 7.5-15 hours of waiting, mostly
overlapped with work); one run by the owner on the other machine at the close, after CI is green on the same commit.

---

## What the plan settles (each "the plan chooses" in r11)

| Id | r11 text | Choice | Why, and what is given up |
|---|---|---|---|
| **PC-1** | "The plan chooses the mechanism; the lean is to hold and renew in place, without the empty page" (REF:135) | **Hold and renew in place, in a test-mode wrapper around `window.fetch`** that the panel installs before the app's first request. A held request is released with its `Authorization` header **rewritten** to the stored login (REF:129-130's second option). | Both of the app's request functions call the global `fetch` (`frontend/src/lib/api.ts:71`, `:620`) after reading the stored login (`:62`, `:597`); the login request (`frontend/src/contexts/AuthContext.tsx:98`) and the health page's unauthenticated reads (`frontend/src/pages/HealthDashboard.tsx:30`) go through it too. So one wrapper sees every request at the moment it leaves, and the product's `request`, `apiFetchWithEtag` and `handle401` stay untouched, which keeps guarantee (d) literally true. Given up: the hold sits after the login is read, so the rewrite on release is mandatory and is pinned (MR-1). The lean holds; nothing in the code makes it fail. |
| **PC-2** | "ends within a short margin" (REF:126) | **120 seconds.** | With the server's one-minute tolerance (`src/Auth/StatsTid.Auth/JwtValidationSetup.cs:82`) a request the panel lets through is still valid on the server if the browser's clock trails by up to three minutes. The hourly renewal keeps a live login hours from its end, so the margin matters only after a sleep. |
| **PC-3** | (e)'s resend "inside the same request" (REF:141-145), and "the plan confirms that no route answers 401 after writing" (REF:147-148) | The wrapper resends **once, inside the same `fetch` call**, with the stored login when it is the same person's (the JWT `sub`), and returns only the final answer. When another person's login or none is stored, the wrapper **rejects as a network error does**, which the request functions turn into an ordinary failure (`api.ts:104-105`, `:664-665`, status 0). **Confirmed at `d292e657`:** the only 401 answers in `src/` are the login check before any route (Backend `Program.cs:651-659`; `DenialLoggingAuthorizationResultHandler.cs:106-111` hands the result to the built-in handler), the login route (`AuthEndpoints.cs:16`), which the request functions never send, and the six reporting-line routes' first check (`ReportingLineEndpoints.cs:1890`, `:2026`, `:2378`, `:2529`, `:2593`, `:2877`); no Backend code passes a downstream status through. | Handing the 401 back to `api.ts` would run `handle401` (`api.ts:77-80`) and clear the other person's login; a rejection never reaches it. |
| **PC-4** | "for 'Log ud' to stop on a refusal during its wait, the flush must also report it; the plan chooses how" (REF:188-190) | **A save's answer becomes three-valued: saved, refused or failed** (today a refused save, 422, counts as settled: `frontend/src/pages/SkemaPage.tsx:710-728`, `:963-993`). "Send month" (`:1443-1471`) and the row-preference flush (`:1304-1306`) keep their two flushes, in their order, and read refused as today's `true`, so they behave as today. **"Log ud", and the switch through the same registry entry (PC-5), use one coordinated flush (DV-2, as confirmed):** at the call it captures both save sets, cells and work time — every save of either kind already under way, and the waiting ones of both kinds, fired at once — keeps every outcome until all have answered, and puts **one** 15-second deadline on the whole set (`SAVE_QUEUE_WAIT_MS`, `:271`, applied once, where `flushBounded` bounds each flush separately, `:801-821`). Outcome: **failed** if any save failed or is unanswered at the deadline, else **refused** if any was refused, else **saved**. "Log ud" stops on refused or failed. | r11 says the refusal is "reported as its own outcome"; a boolean cannot carry it. One capture is needed because the two existing flushes run one after the other can forget a refusal: a work-time save refused while the cell flush waits has already left the in-flight set (`:773-774`) when the work-time flush takes its snapshot (`:806`); and two hanging flushes would get 15 seconds each, so the notice would come after 30 (Codex c1 W1, Fable c1 N-3). Given up: "Log ud" no longer reads exactly like "send month", which still stops at the first failed flush (`:1450-1453`); it is stricter. |
| **PC-5** | "a page with delayed saves registers its flush" (REF:118) | **A module-level registry in product code** (a hint: `frontend/src/lib/pageSaves.ts`), TASK-15111's contract. The open page registers its lock and its coordinated flush. The registry offers **`lock()`**, synchronous, which takes one holder's lock on the page and returns that holder's own release, with no flush; and **`flushAndLock()`**, which takes a lock the same way, runs the coordinated flush (PC-4), and returns the outcome with its release (the lock stays held until that release). **The lock is counted per holder, and the count lives in the registry** (`pageSaves.ts`), not on the page: the page is locked while any holder holds, and unlocks only when every holder has released; a release frees only its own holder, and calling it twice frees it once. The page reads the registry's count (beside its own `busyCount`, `SkemaPage.tsx:547-551`, which stays for `withBusy`), so **a page that registers while a holder holds starts locked**: leaving the month grid and coming back during a "Log ud" wait or a switch does not open it (Fable c2 W-1). **A holder is counted whether or not a page is registered,** and its release always decrements once: with nothing registered, `lock()` locks no page now (a page that registers before the release starts locked) and `flushAndLock()` answers "saved" at once, its holder still counted until released. **Every holder releases on every path** (Fable c3 W-1): the count outlives a logout, because logout does not reload. **Users:** "Log ud" and the switch call `flushAndLock()`; the renewal hold calls `lock()`, so it never waits on a save it is itself holding. | The panel lives in its own React root outside the app's providers (point 7), so a React context could not reach it; one module instance serves both roots. Only the month grid registers: it is the only page that holds a save on a timer (REF:51). Three users can hold the lock at once; a plain unlock by one would open the page under another, and a value typed during a switch could then never be sent (Fable c1 W-1; Codex c1 N1). |
| **PC-6** | "the login page reaches it behind the same gate" (REF:87-88; AC-5) | **One compile-time boolean, defined in `frontend/vite.config.ts` as `command === 'serve' && mode === 'testpanel'`** (the config takes Vite's function form; today it is a plain object, `vite.config.ts:5`). It is therefore a literal `false` in **every production build, whatever its mode** (`vite build --mode testpanel` included), and in every other development mode. Product code reaches panel code through it in exactly two places: `frontend/src/main.tsx` (in test mode it hands app start to the panel, which is what lets a second tab "load nothing") and `frontend/src/pages/LoginPage.tsx` (the cast list). The dev-server part (port **3002**, `strictPort`, bound to localhost; the `/__test/` blank page) applies only under the same condition and never lives under `frontend/public/`, which is copied into every build. | A literal `false` is removed by the bundler; AC-5's search proves it on **two** production builds, the default one and one made with `--mode testpanel` (Codex c1 B1: a gate keyed on the mode alone would put the panel into a production build made in that mode). Given up: the plain dev server (`npm run dev`, and so CI's browser tests) no longer shows any demo list on the login page; only `npm run dev:test` does (told consequence, O-1). |
| **PC-7** | AC-5: "The step is shown red once by a deliberate import, recorded in the task report" (REF:328) | The search is a script, `frontend/scripts/check-build-boundary.mjs` (TASK-15114), which the CI step runs after "Build frontend". It checks **two production builds:** `frontend/dist` (the default build just made) and a `vite build --mode testpanel` build that the script makes itself into a temporary folder outside the repository and removes afterwards. Each must carry no absent term and must carry "Log ud alligevel" (P-3). **The red run is local** (Q-3, ruled): in 15114's worktree, a deliberate import into a production entry; the default build must report **every** absent term found, each with the string that matched it (F-N7). **MN-7** shows the second build's check bite. CI first runs the step green at C-2. | The red is the step's own logic on a real production build, with no extra CI run (about 2 hours saved). The temporary folder sits outside the repository because a second output folder under `frontend/` would be untracked (the root `.gitignore:17` ignores `dist/` only) and would block the close (gate 4, `docs/WORKFLOW.md:45`). |
| **PC-8** | "every other text only the panel shows … added by the plan once named" (REF:328) | **Every text the panel shows is a constant in one panel text module** (a hint: `frontend/src/testpanel/texts.ts`), **created and owned by TASK-15114**, the renewal's texts included ("Fornyer login …", "Login kunne ikke fornyes", its retry button). The panel-only ones are contract strings, used verbatim, and are on the boundary script's list (P-3). **TASK-15115 uses these constants and adds no text of its own;** a text it genuinely needs goes in through a fallout task, and AC-5's red run is repeated. A text the product also shows ("Prøv igen", `frontend/src/components/guards/CalendarErrorScreen.tsx:31`; "Bliv på siden", which 15111 adds) may be a constant but is not on the list, since the production build rightly carries it. | AC-5 needs the list before the code exists, and 15114's red run can find every term only if every panel text exists by then (Codex c1 W3). |
| **PC-9** | owners (REF:280-283) | **Screens and every frontend test → `ux`** (`docs/AGENTS.md:40`), the paired passes by separate `ux` spawns that see only the spec. **The demo generator and its README → `backend-infrastructure`**, cross-domain authorized into `tools/StatsTid.DemoSeed/**`, the S150 precedent (TASK-15022, TASK-15045, `PLAN-s150.md:730`, `:759`): Opus, because the generator carries the committed demo SQL's byte identity and the draw discipline. **AC-4's test → `test-qa`** (`docs/AGENTS.md:35`). **`.github/workflows/ci.yml` and `.claude/skills/**` → the Orchestrator.** | Adjudication c1 N-5 fixed exactly this: frontend tests are in the `ux` scope. |
| **PC-10** | "any write since the page was opened" (REF:161) | **Since the app loaded in this tab.** | Every switch loads the app afresh (REF:167), so this is the page the tester has worked on since the last switch; following route changes inside the app would make the panel watch the router. Given up: a refused save on another page of the same session also stops a switch; "Skift alligevel" is the way past it. |
| **PC-11** | the cast file (REF:74-91) | **`frontend/src/testpanel/testpanel-cast.json`**, JSON so the C# generator test can read it (the S150 shared-table precedent, `frontend/src/hooks/__tests__/dayAllocationParity.test.ts:56`). Schema 1: `demoPassword`; per person `username`, `name`, `roleId` (`EMPLOYEE`, `LOCAL_LEADER`, `LOCAL_HR`, `LOCAL_ADMIN`, `GLOBAL_ADMIN`), `roleLabel` (Danish), `agreementCode`, `okVersion`, optional `partTimeFraction` (Klaus 0.849), optional `leader` (username), optional `guaranteedMonth` (`NONE`, `EMPLOYEE_APPROVED`, `REJECTED`), `use` (Danish). Values from REF:76-84 and the committed SQL rows (`docker/postgres/99-demo-seed.sql:30`, `:35`, `:59`, `:319`, `:338`, `:1458`, `:2020`). | — |
| **PC-12** | "A local browser test with its own folder and setup, no retries" (REF:314) | `frontend/playwright.testpanel.config.ts` and `frontend/e2e-testpanel/{demo-stack,own-answers}/**`; retries 0; webServer `npm run dev:test` on 3002; outputs under `test-results/testpanel/` and `playwright-report/testpanel/`, inside two of the four ignored folders (`frontend/.gitignore:2-5`); the folder and config added to `frontend/tsconfig.e2e.json` so CI typechecks them. **Never under `frontend/e2e/`**, which CI runs (`frontend/playwright.config.ts:19`). | An unignored output folder would block the close (gate 4, `docs/WORKFLOW.md:45`); an unincluded folder would escape CI's typecheck (`tsconfig.e2e.json:12`). |
| **PC-13** | "One command runs groups 2 and 3" (REF:299-305) | `npm --prefix frontend run test:panel`, a node script `frontend/scripts/run-panel-tests.mjs`. Option `--own-answers-only` skips group 2 and its Docker, .NET and manifest checks, for this machine. | node is already a prerequisite and runs the same on both machines. |
| **PC-14** | landing (REF:168-169) | Employee → `/tid/registrering`, LocalLeader → `/godkend/oversigt`, LocalHR → `/admin/opfoelgning` (`frontend/src/App.tsx:91`, `:97`, `:125`), each with `?year=&month=` where the page reads it; **any other role → the app's root** (`App.tsx:88`). | r11 names three roles only. |
| **PC-15** | what counts as a write (REF:122-123, :158-162) | Every app request that is not a GET, **except the login request** (`/api/auth/login`), which saves nothing. The panel's own requests (renewal, the blank page) are never counted. Pinned by MN-5. | A mistyped password on the login page would otherwise stop the next switch. |
| **PC-16** | AC-4: "The plan first runs the generator at 2027-01-01 outside the repository" (REF:327) | **PRE-1**, by the Orchestrator before TASK-15113 dispatches (the planner may not run builds): the full-scale generator at 2026-06-15, 2026-12-01 and 2027-01-01 to a scratch folder; each run's exit status, and from its manifest that Dorte, Klaus and Charlotte report to `demo_styx1_0025` as active non-managers. **Also one run at another seed** (`--seed 43` at 2026-12-01; the option, `tools/StatsTid.DemoSeed/Program.cs:6`, `:70`; output outside the repository; if seed 43 does not generate, the next seed, each one tried named), read the same way: a person who is not an active non-manager report of `demo_styx1_0025` there is a guarantee that will skip at that seed (F-N4). A failure at the three AC-4 dates is a finding brought back to the `adjudicator`, never a reason to drop the date. | The second seed is the only way, short of a generator seam, to see the skip path run (PC-17). |
| **PC-17** | the named skip line (REF:96-98) | **All three guarantees** (Klaus' included) record a skip in a `SkippedGuarantees` list on the generator, the `MovedAbsences` precedent (`tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs:49`, `:185-190`), and the command line prints one line per skip. **If PRE-1's other seed shows a guarantee that skips, 15113-T pins the skip list at that seed (M-D2);** if none skips at the seeds tried, its report says so and Fable c1's `(unproven)` N-4 stays open, recorded. | AC-4 reads "a guarantee that cannot be met is skipped with a named line" for all three; Klaus' skip prints nothing today (`DemoGenerator.cs:728`). |
| **PC-18** | AC-2's typing (REF:317) | AC-2's demo-stack tests type into **Dorte's current month**, never the guaranteed month AC-1 sends, on a weekday that is not a public holiday, and clear their own cells first so a re-run starts empty. | Typing into the guaranteed month would unbalance work against allocation and break AC-1's send. |

---

## How the waves are built — read before the ledger

1. **Stacks merge as one.** 15111-T + 15111 (the tests first, then the fix on the test branch); 15113 + 15113-T;
   15115 + 15115-T. Each stack's merge is one GATE.
2. **The QUAL-302 tests come first** (TASK-15111-T, from local master): they must fail on today's code, and writing
   them before the fix makes that red natural and lets CI-R1, the throwaway run that shows the CI browser test failing,
   overlap the implementation.
3. **Worktrees.** Every agent runs with `isolation: "worktree"`; Block A's first instruction names the local base sha,
   never older than the plan base `b311519f` (an isolated worktree can start at the last *pushed* master). A `ux`
   worktree uses the main checkout's `frontend/node_modules` through a junction the Orchestrator makes at dispatch. A
   paired pass works on its implementer's branch. **After each wave's merges the merged worktrees are pruned, junctions
   unlinked first.** No `git stash` anywhere. The session cwd stays at the repository root.
4. **At most two Anthropic agents at once**; Codex runs do not count. Local builds and tests run **one at a time, in
   the foreground**; the S150 build lock covers `dotnet build`, `npm run build`, the boundary script (it builds) and
   `vitest run`.
5. **Inside a wave, the later-merging task merges master before its gate** and re-runs its suites; a test file two
   tasks touch is resolved by that rebuild, never by hand-merging assertions.
6. **Docker facts are judged only in CI or on the owner's machine.** Docker does not run here; the AC-3b browser test
   is "CI-pending" until a run shows it, the demo-stack tests "owner-pending" until C-2b. The own-answers browser tests
   need no Docker and run here (Playwright's Chromium is installed, PRE-2).
7. **W2 may dispatch once CI-W1 is pushed; no W2 merge before CI-W1 is green.** W2 depends on W1's code, which the
   local gate has already proved; CI-W1 adds Docker facts W2 does not change.
8. **No schema, contract or event change** is expected; a task that finds it needs one stops and reports.

**Shared files and their order** (each task owns only what its row names)

| File | Tasks, in merge order |
|---|---|
| `frontend/src/pages/SkemaPage.tsx` | 15111 only (the registration; the three-valued answer; the coordinated flush; the two existing flush callers mapped) |
| `frontend/src/components/layout/Header.tsx` | 15111 only |
| `frontend/src/lib/pageSaves.ts` (new; name a hint) | 15111 (creates: `lock()`, `flushAndLock()`, per-holder release) → 15114 and 15115 (use; no edit) |
| `frontend/src/pages/approval/TeamOversigt.tsx` | 15112 only |
| `frontend/src/testpanel/testpanel-cast.json` (new) | 15112 (creates) → read by 15113-T, 15114, 15116; edited by none without a reported reason |
| `frontend/src/main.tsx` · `frontend/src/pages/LoginPage.tsx` (+ its CSS module) | 15114 only |
| `frontend/vite.config.ts` | 15114 only |
| `frontend/package.json` | 15114 (`dev:test`) → 15116 (`test:panel`) |
| `frontend/src/testpanel/texts.ts` (new; name a hint) | 15114 (creates; every panel text) → 15115 (uses; no edit — a new text is a fallout task) |
| `frontend/src/testpanel/**` (other code) | 15114 (creates: gate entry, strip, tab lock, wrapper, switch) → 15115 (the wrapper's hold, renewal and guard) |
| `frontend/scripts/check-build-boundary.mjs` (new) | 15114 only |
| `frontend/e2e/logout-waits.spec.ts` (new) | 15111-T only |
| `frontend/playwright.testpanel.config.ts`, `frontend/e2e-testpanel/**`, `frontend/scripts/run-panel-tests.mjs`, `frontend/tsconfig.e2e.json` | 15116 only |
| `tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs`, `tools/StatsTid.DemoSeed/Program.cs`, `tools/StatsTid.DemoSeed/README.md` | 15113 only |
| `tests/StatsTid.Tests.DemoSeed/**` | 15113-T only |
| `.github/workflows/ci.yml` | the Orchestrator (O-5, at 15114's merge) |
| `.claude/skills/launch-demo-system/SKILL.md` | the Orchestrator (O-7) |

| Wave | Tasks (two agents at a time at most) | Gate before the next wave |
|---|---|---|
| **PRE** | PRE-1 (the generator at three dates and at one other seed, PC-16); **PRE-2 done** (Playwright 1.65.1's Chromium installed here on 2026-12-21, `%LOCALAPPDATA%\ms-playwright\chromium-1255`; Q-1); Codex reachable | outcomes in the sprint log |
| **W1** | Slot A: **15111-T** (from local master) → the Orchestrator pushes **CI-R1** from 15111-T's tip → **15111** on 15111-T's branch → the stack merges. Slot B: **15113** → **15112** → **15113-T** on 15113's branch after 15112 merged (it needs the cast file) → the stack merges. | GATE after each merge → **CI-W1** |
| **W2** | **15114** (after 15111 and 15112 merged) → O-5 (AC-5's CI step) → **15115** → **15115-T** → the stack merges | GATE after each |
| **W3** | **15116** (after W2 and the 15113 stack merged), with MB-1 and the own-answers group run here; the early owner run offered when W3 merges (Q-2) | GATE → C-1 … C-5 |

---

## The proof design — what holds the sprint honest

*Plain language:* part of the proof can run only on the owner's other machine, because the demo people live in a
Docker stack this machine cannot run. So everything that does not need them runs in CI's existing jobs on every
build; the browser tests that supply their own answers also run here; what needs the demo people is run by one command
on the other machine, tied to the exact commit the reviews read. Every test r11 asks to see failing first is shown
failing, and each red is recorded where it happened.

### P-1. Where each test runs (REF:285-311)

| Group | What | Where | Recorded |
|---|---|---|---|
| **CI** | AC-1c, AC-2's and AC-3's vitest cases, AC-3's guard cases 1-4, AC-3b's vitest twin and browser test, AC-3c, AC-4, AC-5 | CI's existing jobs: vitest in `frontend-build` (`.github/workflows/ci.yml:321-323`), AC-3b's browser test in `e2e-tests` (`:325`, run at `:367-369`), AC-4 in `build-and-test` (`:171-179`), AC-5 a new step in `frontend-build` after `:317-319`. No job is added. | the run ids, read by name (§ CI) |
| **demo stack** | AC-1, AC-1b, AC-2's attribution checks | the owner's other machine, `npm --prefix frontend run test:panel`, after the launch recipe | the sprint log's "Test Verified", labelled "run by the owner on the other machine, not by CI" (REF:307-311) |
| **own answers** | AC-2's second-tab cases, AC-3's browser cases | here (`--own-answers-only`, PRE-2 done) while the tasks are built; then the same command on the other machine for the recorded run | 15116's report (here); the sprint log (the owner's run) |

### P-2. The red-first ledger — every red r11 asks for, and where it happens

| Red | Task | How | Recorded in |
|---|---|---|---|
| AC-3b's vitest twin fails on today's code | 15111-T | written before the fix; run on the base; each of the ten F cases quoted red, the three R cases green. The tests drive the product only through the rendered UI and a fake `fetch`, and import no module the sprint creates, so the red is an assertion, never an import error (`tsc` checks test files too, `frontend/tsconfig.json:20`) | 15111-T's report; again in CI-R1 |
| AC-3b's CI browser test fails on today's code | the Orchestrator | **CI-R1**: branch `ci/s151-r1` = **15111-T's tip itself** (local master plus test-only files, helpers included; F-N1); the e2e job must fail on exactly that spec | the sprint log, run id and failing test name |
| AC-1c fails on today's code | 15112 | run on the base (kind F) | 15112's report |
| AC-4 fails before the generator change | 15113-T | the cast file present and **15113's generator change reverted in a detached worktree** at 15113-T's tip: `git diff <15113's base sha> HEAD -- tools/StatsTid.DemoSeed \| git apply -R`, the test run red, then `git worktree remove --force` and `git worktree prune` (FAIL-005; F-N2). Block A's patch method cannot do it here: the change is committed on the branch, so `git diff` is empty. Plus M-D1 | 15113-T's report |
| AC-5's step fails on a deliberate import | 15114 | PC-7, P-3: the default build red, every absent term found and its matching string printed; plus MN-7 for the test-mode build | 15114's report |
| AC-3's two late-401 browser tests fail against the variant without the blank page **and** with the guard off | 15116 | **MB-1**, a patch applied in its worktree: the switch logs in inside the app (no blank page) and the guard of (e) is switched off; both tests run red **here** (PRE-2 done); the patch reverted | 15116's report, with the patch text |
| AC-3's guard cases 1 and 2 fail with the guard off | 15115-T | **MR-2** | 15115-T's report |

### P-3. The production-build boundary (AC-5)

*Plain language:* the panel must never be in what would be shipped. A CI step proves it by searching what a production
build produces for anything only the panel contains. It searches two builds, because a build can be made "in test
mode" by name and must still come out clean.

The step runs after "Build frontend" and runs `frontend/scripts/check-build-boundary.mjs`, which searches **file names
and contents** (REF:328) of two production builds: `frontend/dist` (the default build) and a `vite build --mode
testpanel` build that the script makes into a temporary folder outside the repository and removes afterwards (PC-6,
PC-7; Codex c1 B1).
- **Must be absent** from both (matched case-insensitively): `demo_styx1`, `demo_admin`, `/__test/`, `testpanel` (it
  covers the mode, the folder and the cast file's module name `testpanel-cast` wherever they appear; a statically
  imported JSON file may leave no module name in a bundle, so in the red run this term may match only through the
  heading "Testpanel", Fable c1 N-7), and every panel-only text in TASK-15114's text module (PC-8), fixed here as
  contract strings: "Testpanel", "Anden demobruger", "Skift til min leder", "Tilbage til medarbejderen", "Skifter
  bruger", "Skiftet er stoppet", "Skift alligevel", "StatsTid er allerede åben i en anden fane" (searched as "allerede
  åben i en anden fane"), "Fornyer login", "Login kunne ikke fornyes".
- **Must be present** in both: "Log ud alligevel" (the product's notice, TASK-15111).
- **The hazard this closes.** A minifier may write non-ASCII characters as escapes (`\u00e5`, `\xe5`), so a plain
  search for "allerede åben" could miss a string that is in the bundle, and the step would pass blind. The script
  therefore matches each term in its raw form and in the escaped forms, and **the red run imports the panel's entry
  module and the cast file into a production entry through a red fixture that observably uses every export of the
  text module and the cast** (for example passes them all to `console.log`); **the blank page's path `/__test/` is a
  constant in the text module** (it would otherwise sit only inside panel code the fixture does not call; Fable c3 W-2), because the optimizer drops exports nothing uses
  (Codex c2: a probe with the installed bundler kept only the used heading), **builds the default build, and must
  report every absent term as found, printing for each term the string that matched it** (F-N7). A term the red run
  cannot find is a STOP: the search is blind to it, or the term is not where the plan says. A red on `testpanel` in the
  test-mode build with no panel code present (Vite writes the mode name where code reads `import.meta.env.MODE`) is
  reported with its match, never cured by dropping the term (Fable c2 N-2). TASK-15114 also adds one vitest case:
  **every export of the text module is on the term list the script exports, except a short named list of texts the
  product also shows** (Fable c2 N-3, c3 N-2), and the script exports its list without running the builds on import.
- **MN-7** (15114): with the gate defined from the mode alone, the script must go red on the `--mode testpanel` build.
  This is the proof that the second search bites, which is the whole point of Codex c1 B1.
- The step is named "Production build carries no test-panel code (AC-5)" and prints every term it checked, for each
  build, so a CI reader sees the list, not just a green tick.

### P-4. The guard against a replaced login's 401 (guarantee (e))

Cases 1-4 run through the app's real request functions (`api.ts`) and the real `RequireAuth` with its calendar hook,
the panel's wrapper installed over a fake `fetch`, `window.location.reload` spied (the precedent
`frontend/src/lib/__tests__/api.test.ts:21-24`; the harness sibling `frontend/src/components/guards/__tests__/RequireAuth.test.tsx:163`).
**Case 2 holds login A's answer, renews to B by calling the renewal directly (never by advancing an hour), and delivers
the 401 and the resend's answer within the calendar read's 10-second limit** (`frontend/src/hooks/useCalendarBootstrap.ts:40`;
the race `:245-248`; the timeout branch `:276-278`; reviewer c5 N-1). Otherwise the hook takes its own timeout and
shows the error screen, and the case goes red for a reason that has nothing to do with the guard. With the guard off
(MR-2), case 1 goes red through `handle401` (`api.ts:77-80`) and case 2 through the first-read logout
(`useCalendarBootstrap.ts:281-283`, `RequireAuth.tsx:72-76`).

### P-5. Existing pins and the counts

- **Unchanged and green throughout, unedited:** `CommittedDemoSeedTests` (`tests/StatsTid.Tests.DemoSeed/CommittedDemoSeedTests.cs:22-31`:
  the committed SQL equals the generator at the pinned defaults; the generator change touches only activity, which the
  SQL does not carry, REF:110-112); `DrawFingerprintTests` (smoke scale, where the curated guarantees are off,
  `tools/StatsTid.DemoSeed/Generation/ScaleConfig.cs:75`, `:122`); the legacy goldens;
  `GeneratorStructuralTests.Full_LeaderPersona_AlwaysHasAPendingUnitMember_RegardlessOfMonth` (`:261-288`), the sibling
  AC-4 follows; `playwright.config.ts`'s retries (`:22`, owner ruling R3/OQ-2).
- **GOLDEN-CHECK** (merge checklist item 3): `git diff --stat 74087931 HEAD -- docker/postgres/99-demo-seed.sql tests/StatsTid.Tests.DemoSeed/Golden tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs frontend/playwright.config.ts`
  prints nothing at every gate and on K. This is AC-4's "byte-identical to its S150-close version".
- **Counts at C-2:** each suite equals the baseline or each difference is explained by name: e2e 7 → 8
  (`logout-waits.spec.ts`); vitest + the new files; DemoSeed + AC-4's three rows (+ one if M-D2's skip test exists);
  Unit, Regression and Smoke unchanged.

### P-6. Gates that could go quiet

1. **The panel's browser tests never run in CI** (by design). Mitigation: the owner's run is on K, the commit Step 7a
   reviews; any later change outside `docs/` and `.claude/` needs a new run or a named line (REF:310-311).
2. **AC-5 could pass blind** on escaped text: the every-term red, with each match printed (P-3).
3. **AC-5 could pass on the default build while a production build made in test mode carries the panel:** the step
   checks both builds (PC-7), and MN-7 shows the second check bite.
4. **Vitest 5's on-disk module cache hides a mutation** unless `VITEST_FS_MODULE_CACHE=false` is set for the run
   (Block A).
5. **A "red" that is really an import error:** 15111-T imports nothing the sprint creates; tests of new modules prove
   their red by a named mutation, never by reverting.
6. **A "red" from an empty revert:** on a branch where the change is committed, Block A's patch method reverts
   nothing; 15113-T uses the detached-worktree method of P-2.
7. **A panel test folder outside CI's typecheck** (`tsconfig.e2e.json:12`): 15116 adds it.
8. **An untracked output folder under `frontend/`** would block the close (gate 4): browser-test outputs only under the
   ignored folders; the boundary script's second build outside the repository.

### The mutation list

*Where each runs:* a frontend mutation in the task's own worktree by the patch method, with
`VITEST_FS_MODULE_CACHE=false`; a C# mutation in a detached worktree (Block A, kind N). Each mutation keeps the API
and breaks one behaviour; the expected red is named. **A kind-N case this list does not cover gets a mutation the
implementer names in its report before running it** (ruling F-W6). Ids marked † were added by the drafter in draft 2
to pin a ruling's new case; Step 0b may keep or strike them.

| Id | Run by (tip) | Mutation | Expected red |
|---|---|---|---|
| MF-1 | 15111 | the outcome maps refused to saved for "Log ud" | AC-3b "a save refused during the wait keeps the login" |
| MF-2 | 15111 | "Log ud" awaits only saves in flight at the click and fires none of the waiting ones | AC-3b "logout removes the login only after the page's saves have answered" |
| MF-3 | 15111 | "send month" stops on a refused save | AC-3b "'send month' still proceeds after a refused save" (an R pin, green on the base) |
| MF-4 | 15111 | the flush reports any refusal since the page opened, not only during the wait | AC-3b "refused before the click and never corrected: the logout proceeds" (an R pin on the base) and "refused and corrected before the click: the logout proceeds …" |
| MF-5 | 15111 | "Log ud" always waits a fixed 1.5 seconds before it logs out | AC-3b "nothing pending: logs out at once, with no wait" (an R pin on the base) |
| MF-6 † | 15111 | the coordinated flush reads the work-time saves when its work-time part starts, not at the click (the two existing flushes run one after the other) | AC-3b "a work-time save refused while a cell save waits, the cell save then succeeding: the logout still stops" |
| MF-7 † | 15111 | the two kinds are awaited one after the other, each with its own 15-second deadline, both captured at the click (so the second deadline starts when the first expires) | AC-3b "a cell save and a work-time save both unanswered: the notice shows at 15 seconds, not 30" |
| MF-9 | 15111 | a release clears the lock outright (applied in `pageSaves.ts`) | the registry test "two holders, one releases → still locked" |
| MF-10 | 15111 | `Header` does not release its holder on "saved" | "after a completed logout, a page that registers is unlocked" |
| MF-8 † | 15111 | closing the notice by Escape, ✕ or the overlay only hides it and does not release "Log ud"'s lock | AC-3b "closing the notice with Escape restores editing and keeps the login" |
| MT-1 | 15112 | the year and month are accepted without the range checks | AC-1c's out-of-range cases (R pins on the base) |
| MN-1 | 15114 | the switch skips the product flush | AC-2 "the switch calls the product flush before its own guards" |
| MN-2 | 15114 | the quiet time is measured from the click only | AC-2 "the switch waits for 1.5 s with no write open" |
| MN-3 | 15114 | the app starts although the tab lock was not granted | AC-2 "a second tab: the app is not started and the notice shows" |
| MN-4 | 15114 | the switch's page lock is not taken (it flushes without holding a lock through its wait) | AC-2 "typing during the switch's wait changes nothing" |
| MN-5 | 15114 | the login request counted as a write | "a failed login request is not a write: the next switch proceeds" (PC-15) |
| MN-6 † | 15114 | the stop conditions are checked only after the quiet time ends | "a hanging write ends the quiet time: the stop notice shows by 16 s after the click" |
| MN-7 † | 15114 | the gate defined from the mode alone (`mode === 'testpanel'`) | the boundary script red on the `--mode testpanel` build, on retained panel content, with the matches printed (every-term completeness is the default-build red run's job, P-3) |
| MR-1 | 15115 | a held request is released with the login it was held for | AC-3 "after renewal it goes out with the new login" |
| MR-2 | 15115-T | the guard of (e) switched off | guard cases 1 and 2 (r11's required red) |
| MR-3 | 15115-T | the resend also runs when another person's login is stored | guard case 4 |
| MR-4 | 15115 | renewal keeps running after "Log ud" | AC-3c "after 'Log ud' the hour passes and no login request is sent" |
| MR-5 | 15115 | the 30-second timer and the wake check removed | DV-1 "stored login ended, no request in flight: after 30 s the page is locked and exactly one login request is sent" and its `visibilitychange` twin |
| MR-6 | 15115 | a failed renewal releases the held requests | AC-3 "a failed renewal discards nothing" |
| MR-7 | 15115 | a release clears the lock outright, applied in `pageSaves.ts` as a temporary patch that is never committed, never in the test's page | "hold and switch overlap; the hold releases; typing is still refused" |
| MB-1 | 15116 | the variant of P-2 (in-app login, no blank page, guard off) | the two late-401 browser tests (r11's required red) |
| M-D1 | 15113-T | Charlotte's absences are not cleared | AC-4 "Charlotte REJECTED with no absence" only |
| M-D2 † | 15113-T, only if PRE-1's other seed skips | the skip not recorded | the skip-list test at that seed (PC-17) |

---

## The merge checklist — every task, paired pass and stack

1. **Report read.** "Brief contradictions", "Declared deviations", "Not built / not checked", "Found, not fixed",
   "Shortcuts taken" each dispositioned: factual ones by the Orchestrator; a requirement, invariant or ruling question
   to the `adjudicator`.
2. **GATE.** When the frontend changed: `npx tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e`, `npm run build`,
   `npx vitest run` (`docs/WORKFLOW.md:29`), and from 15114's merge on `node scripts/check-build-boundary.mjs` after
   the build (it makes the second, test-mode production build itself, so it runs under the build lock). When `tools/`
   or `tests/` changed: `dotnet build -m:2` (0 errors; warnings against **145**; CA2100 ≤ 114) and the DemoSeed suite.
   Exit statuses read from the unpiped command.
3. **GOLDEN-CHECK** (P-5) prints nothing.
4. **Step 5α — `constraint-validator`** on `git diff <base>...<branch>`; scope = the task's authorized files (a stack:
   the union; a `src/**` change anywhere is a violation; a test pass touching a non-test file is a violation).
5. **Step 5a — internal lens** (`reviewer`, Fable 5.2) where the table says, saved as
   `.claude/reviews/S151-TASK-<n>-5a-reviewer.md` **before acting**.
6. **Step 5a — Codex** where the table says: `codex review "<prompt>" < /dev/null --output-last-message <file>`
   (or `codex exec` naming `<base>..<tip>`), saved as `.claude/reviews/S151-TASK-<n>-5a-codex.md` (+ `.log`); if its
   sandbox blocks its shell, the inlined-source fallback, and the verdict says so.
7. **The `(unproven)` count — a checked step (`docs/WORKFLOW.md:36`, owner decision 2026-12-20).** Before the merge
   is recorded: `grep -n "(unproven)" .claude/reviews/S151-TASK-<n>-5a-*`. The task's sprint-log entry states the
   count and gives **each NOTE its own line with its evidence requirement and disposition** (proved, refuted, open),
   or says "none". A mark repeated across cycles shares one line. An open NOTE must be findable from the log alone.
8. **Merge, then GATE** on master; the sprint-log row `task · branch · build · 5α · 5a-R · 5a-C · (unproven) count ·
   mutation sha · merged sha`; the handoff row. **An empty 5α or 5a cell blocks the merge** (a "SKIP" with its reason
   is not empty). Cap: 5 cycles per lens per task.
9. **The panel's texts in one place:** at 15114's merge every panel text is in the text module and every panel-only one
   on the boundary script's list (PC-8); at 15115's merge its diff adds no user-visible text outside that module (a
   text it needs is a fallout task, and AC-5's red run is repeated).
10. **Shortcuts (PAT-032)** registered and re-tagged in the same merge; the code's `shortcut` comments checked both
    ways.
11. **Wave end:** prune the wave's merged worktrees, unlinking `node_modules` junctions first; `git worktree list`
    shows only the main checkout before the next wave dispatches.

*Not needed this sprint, and why:* REGEN (no contract change); the audit-projection catalog (no new event); a local
PostgreSQL cluster (no `init.sql` change); a composed-stack smoke probe (no new service hop,
`docs/WORKFLOW.md:310`).

| Task | 5α | 5a internal (Fable) | 5a Codex (category) |
|---|---|---|---|
| 15111-T + 15111 (stack) | ✓ (union) | ✓ — Security & access control (when a session ends) and the typed hours no longer lost | ✓ JWT/auth: session ending |
| 15112 | ✓ | **SKIP** — a pure UI change with no backend change (`docs/AGENTS.md:406`); Step 7a sees it | — |
| 15113 + 15113-T (stack) | ✓ (union) | ✓ — a cross-domain task (`docs/AGENTS.md:403`) | — (no high-risk category) |
| 15114 | ✓ | ✓ — a new pattern (test-mode gate, request wrapper) and the production-build boundary | ✓ (Q-4, ruled yes): JWT/auth (`docs/AGENTS.md:651-669`) — test-mode logins, the shared demo password's reach, the build boundary |
| 15115 + 15115-T (stack) | ✓ (union) | ✓ | ✓ JWT/auth: renewal and 401 handling |
| 15116 | ✓ | ✓ — a new pattern (the hand-run command) | — (Q-4, ruled no: tests and a script, not a high-risk category; Step 7a sees it on both lenses) |

---

## Standing constraints — pasted verbatim into every agent prompt

**Block A — every agent.**
```
★ FIRST, BEFORE ANY WORK: check your worktree against master.
Run `git log --oneline -1` and compare with the main checkout's LOCAL master — not `origin/master`,
which lags by design because this project pushes only at sprint close. Fast-forward if you are
behind, and say in your report what you found. The brief names the local master sha you must be at
or after (never older than the plan base b311519f); an isolated worktree can start at the last
PUSHED master instead.
```
```
Do NOT use `git stash` — it is repository-global, not per-worktree, and will collide with
other agents running concurrently. To prove a RED by reverting an UNCOMMITTED production change:
    git diff > <scratch>/mychange.patch
    git checkout -- <the production files>
    ... run the test, capture the failure output ...
    git apply <scratch>/mychange.patch
On a branch where the production change is already COMMITTED (a paired pass), `git diff` is empty
and this reverts nothing: use the method your brief names.

RED-FIRST (docs/AGENTS.md § "RED evidence"). Every new or changed test says in its docstring which
kind it is, and its "Red conditions":
 F  an assertion that FAILS ON TODAY'S CODE. Run it on the base before the implementation and quote
    the failure. An import or compile error is not a failure of an assertion: it is not F.
 N  names a module or member this sprint creates. Prove RED by ONE named mutation from the plan's
    list, never by reverting; a case the list does not cover gets a mutation you NAME IN YOUR
    REPORT BEFORE YOU RUN IT. Frontend — in your own worktree by the patch method, with
    VITEST_FS_MODULE_CACHE=false set for the vitest run (Vitest 5 caches modules on disk); C# — in a
    detached worktree outside the repository (`git worktree add --detach <path> <your tip>`, apply,
    run, capture, `git worktree remove --force <path>`, `git worktree prune`; never copy a backup
    back, FAIL-005). A compile error never counts.
 R  a regression pin (an existing behaviour kept). Label it so; the plan names a mutation for it.
EXPECTED VALUES COME FROM THE SPEC: the acceptance criteria and r11's lines pasted in your brief and
the owner's rulings, never from what the code returns today.
TEST NAMES AND CONTRACT STRINGS ARE CONTRACT where the brief gives them; if you must change one,
report old → new.

CENSUS RULE. Where a brief changes a function's return type, a signature or a vocabulary, it states
the census COMMAND (`git grep`, so build output never matches); classify EVERY hit as (a) authorized
for edit, (b) expected and unchanged (one-line reason), or (c) generated. Report the true counts. An
unclassified hit is a STOP.

GREP GATES run over `src tests frontend/src frontend/e2e frontend/e2e-testpanel frontend/scripts tools docker`
only; hits under docs/** and .claude/** are history.

LOCAL RUNS. Docker does not run on this machine. Build and test ONE AT A TIME, in the foreground,
taking the build lock the brief names (it covers dotnet build, npm run build, the boundary script
and vitest run); never background a build. Report Docker-backed tests as "CI-pending" and
demo-stack tests as "owner-pending". Playwright's Chromium IS installed here: browser tests that
supply their own answers run here. No local PostgreSQL cluster is needed this sprint (no init.sql
change); if one ever is, it uses ports 55660/55661, never 5432. Write your report to the file the
brief names as you go, and return it as your final message. Commit with your own harness's
Co-Authored-By line.
```
- **`docs/CONVENTIONS.md` verbatim** — the Orchestrator pastes it into every prompt.
- **r11's lines the task relies on, pasted verbatim** (the refinement is tracked, but a brief carries what it needs;
  `docs/AGENTS.md:238-246`), and the KB entries in the ledger's "KB pasted" column, pasted whole.
- **Report anything the brief does not name.** Contract vs. hint: deviate from a hint freely and say so; from a
  contract only by reporting.

**Block B — every implementer, `ux` task and test pass, verbatim from `docs/AGENTS.md:328-364`:** the SMALLEST
COMPLETE CHANGE block (identity `f57be923033c5ab9`, `SPRINT-151.md:14`) and the BRIEF CHALLENGE block. Each brief
then names, from § "Per-task contract notes", its **never-extras**, its **"Not built"** list and its **likely
`shortcut(pending)` limits**.

**Block D — every paired pass (15111-T, 15113-T, 15115-T).** You write tests only: edit only the files your brief
lists, **never a production file** (`src/**`, `tools/**`, or any non-test file under `frontend/`); a production defect
is reported, not fixed. You see the spec, not the implementer's reasoning: derive every expected value from r11's
lines and the rulings in your brief, never from a run of the code. Any existing expected value that changes is a
**STOP and report**.

**Block F — the test-mode boundary, every `ux` brief (15111, 15112, 15114, 15115, 15116 and the `ux` passes).**
```
THE PANEL IS TEST EQUIPMENT (r11, REF:70-71). It exists only under `npm run dev:test` (the Vite
dev server in mode `testpanel`). Never in a production build — in any mode — never in CI's browser
tests, never on the server.
- Panel code lives under frontend/src/testpanel/**. Product code reaches it ONLY through the one
  compile-time boolean defined in vite.config.ts as `command === 'serve' && mode === 'testpanel'`,
  and only in frontend/src/main.tsx and frontend/src/pages/LoginPage.tsx. Any other import of panel
  code from product code is a STOP.
- Nothing of the panel goes in frontend/public/ (copied into every build) or frontend/index.html.
  The panel makes its own root element at run time.
- The panel's browser tests live in frontend/e2e-testpanel/** with frontend/playwright.testpanel.config.ts,
  never in frontend/e2e/ (CI runs every spec there). Their output goes only under the ignored
  test-results/ and playwright-report/ folders.
- No new package (r11 Assumption 4). Web Locks, fetch and Playwright are already available.
- Texts are Danish. Every text the panel shows is a constant in the panel's text module, which
  TASK-15114 creates and owns; the plan's contract strings are used verbatim. TASK-15115 adds no
  text of its own: a text it needs is reported, and goes in through a fallout task.
- Buttons are pressed by name with exact matching, never by position (PAT-018; r11 fact row :66).
- The product's request code (frontend/src/lib/api.ts) and AuthContext are not changed by any task.
```

**Block G — frozen files, every brief.**
```
FROZEN for the whole sprint: docker/postgres/99-demo-seed.sql (AC-4: byte-identical to its S150-close
version); tests/StatsTid.Tests.DemoSeed/Golden/**; the draw-fingerprint literals in
tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs; frontend/playwright.config.ts (its retries are
an owner ruling, R3/OQ-2). A change to any of them is a STOP: the change is wrong, not the pin.
```

---

## Task ledger

*Each brief will be `.claude/plans/s151/TASK-<id>.md`, pasted whole with Blocks A, B, D, F and G as they apply.
The sprint log's "## Task ledger" carries DONE / CUT / DEFERRED / DROPPED for every id below (close guard,
`docs/WORKFLOW.md:47`). Fallout ids TASK-15117 … TASK-15119 are reserved and DROPPED if unused.*

*Paired test passes (the S150 pattern), task by task:* **15111 — yes**, 15111-T, and it runs first, because r11 asks
for both QUAL-302 tests to fail on today's code. **15112 — no:** a small page change whose own test is red on the base
and whose range checks carry a mutation (MT-1). **15113 — yes**, 15113-T (`test-qa`), the S150 shape. **15114 — no
separate pass:** its vitest cases are proved by mutation (MN-1 … MN-7), and 15116, a fresh `ux` spawn that sees only
the spec, is its independent pass in a real browser. **15115 — yes**, 15115-T, for the guard the refinement's last
blocker was about. **15116 — no:** it is itself a test task; the internal lens reviews it.

### W1 — the product parts and the demo data

*Plain language:* "Log ud" stops losing the last entry (its tests first, shown failing on today's code); the leader's
page can open on a given month; the cast file is written; the demo generator guarantees the two months the panel's
journeys need.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15111-T** | `ux` (test pass; a separate spawn that sees only the spec) | **AC-3b's tests, written first, from local master (the plan base `b311519f` or later; REF:325).** (1) The vitest twin, fake timers, **through the product path**: the app shell's `Header` with `SkemaPage` under the real `AuthProvider`, `fetch` faked at the boundary; it imports no module the sprint creates. Thirteen cases (names are contract): `logout removes the login only after the page's saves have answered` (F) · `a save that fails during the wait keeps the login and shows the notice; "Log ud alligevel" then logs out` (F) · `a save refused during the wait keeps the login and shows the notice` (F) · `a save unanswered for 15 seconds keeps the login and shows the notice` (F) · `nothing pending: logs out at once, with no wait` (R; MF-5) · `typing during the wait changes nothing; "Bliv på siden" restores editing` (F) · `two saves under way at the click, the first fails and the second succeeds: the logout still stops` (F) · `refused and corrected before the click: the logout proceeds and the corrected value is saved with the login` (F, because the test clicks while the correction's save still waits; MF-4) · `refused before the click and never corrected: the logout proceeds` (R; MF-4) · `"send month" still proceeds after a refused save` (R; MF-3) · **`a work-time save refused while a cell save waits, the cell save then succeeding: the logout still stops`** (F; MF-6; Codex c1 W1's order: the work-time save leaves first, "Log ud" is pressed while the cell save waits, the work-time answer 422 comes before the cell answer 200) · **`a cell save and a work-time save both unanswered: the notice shows at 15 seconds, not 30`** (F; MF-7; absent just before 15 s, present at 15 s) · **`closing the notice with Escape restores editing and keeps the login`** (F; MF-8). (2) **The CI browser test, panel off**: a project-hours value and a work-time value typed on a weekday that is not a public holiday, "Log ud" within one second, every save answer delayed 3 seconds (`page.route` then `route.continue`), then a fresh login: both values are there. **The two values are derived from `runNonce()` and `testInfo.retry`** (`frontend/e2e/helpers/dates.ts:66`), different on every attempt of a run, and the test asserts those exact values, so a value left by an earlier attempt cannot pass it (F-W4). It writes to a month or a baseline employee no other spec writes to (the windows of `frontend/e2e/skema-registration.spec.ts` and `frontend/e2e/approval.spec.ts:133-134`; say which); it keeps the configured retries (R3/OQ-2). **Contract strings:** the notice "Ikke alt er gemt", shown with `frontend/src/components/ui/Dialog.tsx` as it is (role `dialog`: the tests query `getByRole('dialog')`, never `alertdialog`), buttons "Log ud alligevel" and "Bliv på siden". Runs the vitest on the base and quotes each red; reports the e2e spec as "CI-pending (CI-R1)" | `frontend/src/components/layout/__tests__/Header.logoutWaits.test.tsx` (new), `frontend/e2e/logout-waits.spec.ts` (new), additive helpers under `frontend/e2e/helpers/` | ADR-011, PAT-018, PAT-007, ADR-007 | — | M |
| **TASK-15111** | `ux` | **"Log ud" waits (QUAL-302; point 8, REF:174-191; PC-4, PC-5), on 15111-T's branch.** **The registry (PC-5):** `lock()` (synchronous, no flush, returns its own release) and `flushAndLock()` (a lock, then the coordinated flush, returning the outcome and its release); the lock counted per holder, the page unlocked only when every holder has released, a release freeing only its own holder. **The holder count lives in `pageSaves.ts`** (PC-5); `SkemaPage` registers its coordinated flush, reads the registry's count beside its own `busyCount` (`:547-551`, which stays for `withBusy`, `:556-563`), starts locked if it registers while a holder holds, and removes the registration on unmount. **A registry test** (kind N; a hint: `frontend/src/lib/__tests__/pageSaves.test.ts`): two holders, one releases → still locked; a release called twice frees once; nothing registered → `lock()` does nothing and `flushAndLock()` answers "saved"; a page registering while a holder holds is locked. Its mutation **MF-9**: a release clears the lock outright, applied in `pageSaves.ts`. **The three-valued answer and the coordinated flush (PC-4):** every save answers saved, refused or failed; the coordinated flush captures both save sets at the call (both in-flight maps and the waiting saves of both kinds, fired at once), keeps every outcome, one 15-second deadline for the whole set; outcome failed > refused > saved. "Send month" (`:1450-1453`) and the preference flush (`:1304-1306`) keep their two flushes and their order, reading refused as `true` (census command `git grep -n "flushCellSave\|flushWorkTimeSave" -- frontend/src`). **`Header`** (`:16-18`) calls `flushAndLock()`, logs out at once on "saved", otherwise shows the notice with "Log ud alligevel" (logs out) and "Bliv på siden" (releases its own holder); **it releases its holder on every path: "saved", "Log ud alligevel", "Bliv på siden" and its own unmount** (Fable c3 W-1); two more registry or `Header` cases (kind N): "after a completed logout, a page that registers is unlocked" and "`lock()` with nothing registered, then a page registers: locked until the release"; their mutation **MF-10**: `Header` does not release on "saved"; **Escape, ✕ and the overlay act exactly as "Bliv på siden"** (`Dialog.tsx:29`, `:31`, `:42-46`; `Dialog.tsx` is not changed); the button shows its waiting state and cannot be pressed twice. Every input on the page that leads to a save honours the lock: report the census of `editLocked`'s readers (`:870`, `:1031`, `:1207`, the grid `:1626`, the day panel `:1645`) and the row-preference actions (`withBusy`, `:1338`). Makes 15111-T's tests green unedited; runs MF-1 … MF-10 | `frontend/src/lib/pageSaves.ts` (new; a hint), `frontend/src/lib/__tests__/pageSaves.test.ts` (new; a hint), `frontend/src/pages/SkemaPage.tsx`, `frontend/src/components/layout/Header.tsx` (+ its CSS module), their existing tests where a type changes | ADR-011, PAT-018, PAT-032, ADR-007 | 15111-T returned | M |
| **TASK-15112** | `ux` | **The leader's page reads `?year=&month=` (point 6, AC-1c, REF:316), and the cast file.** `TeamOversigt` (`frontend/src/pages/approval/TeamOversigt.tsx:449`) opens on the address's month with `SkemaPage`'s checks (`SkemaPage.tsx:321-332`: an integer year 2000-2100 and an integer month 1-12, anything else today's month); the arrows do not update the address, as on the month grid. Vitest `TeamOversigt.monthParam.test.tsx` (the harness sibling `frontend/src/pages/approval/__tests__/TeamOversigt.test.tsx`): a valid month (kind F, red on the base by the revert patch of Block A), and year 1999, year 2101, month 0, month 13, a non-integer, none (kind R, since the base already opens on today's month; MT-1). **The cast file (PC-11)**, data only; nothing imports it in W1 | `frontend/src/pages/approval/TeamOversigt.tsx`, `frontend/src/pages/approval/__tests__/TeamOversigt.monthParam.test.tsx` (new), `frontend/src/testpanel/testpanel-cast.json` (new) | ADR-011, PAT-018 | — | S |
| **TASK-15113** | `backend-infrastructure` — `Backend + Infrastructure (extended into tools/StatsTid.DemoSeed/**, cross-domain authorized)` (the DemoSeed task; S150's TASK-15022 precedent) | **The two guarantees (point 2, REF:92-112).** In `GenerateActivity`, after Klaus' guarantee and gated like it (`_config.CurateDemoPersonas`, `DemoGenerator.cs:718`): Dorte (`demo_styx1_1986`) gets an entry with outcome `NONE`, Charlotte (`demo_styx1_1424`) `REJECTED`, **both with their absences cleared**; each edits the person's existing entry or adds one, as `:728-756` does; **no `_rng` draw**. A guarantee whose person is not an active non-manager report of `demo_styx1_0025` is skipped and recorded (PC-17), Klaus' included; `Program.cs` prints one line per skip ("guarantee skipped: <user> — <reason>"). The two ids as constants beside `LeaderPersonaUserId` (`:627`), naming the cast file. **Comments made true-now:** `:374-375` (the first active non-manager is no longer a login persona; `Skip(1)` stays because it picks the cast's local admin and keeps the committed SQL byte-identical) and `:624-626` (mirrors the cast file, not `LoginPage.tsx`). **README** `tools/StatsTid.DemoSeed/README.md:74-97`: the cast replaces the five logins, the three guaranteed months, the cast file's path. The committed SQL is not regenerated and must not change (Block G) | `tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs`, `tools/StatsTid.DemoSeed/Program.cs`, `tools/StatsTid.DemoSeed/README.md` | FAIL-006, PAT-032 | PRE-1 green | S-M |
| **TASK-15113-T** | `test-qa` on 15113's branch | **AC-4 (REF:327).** `TestPanelCastTests` (Theory over 2026-06-15, 2026-12-01, 2027-01-01; full scale, seed 42; the sibling `GeneratorStructuralTests.cs:261-288`): every cast person exists with the cast's `name`, `roleId`, `agreementCode`, `okVersion` (and Klaus' `partTimeFraction`); Dorte, Klaus and Charlotte report to `demo_styx1_0025` and are active non-managers; the month before the reference date holds Dorte `NONE` with no absence, Klaus `EMPLOYEE_APPROVED`, Charlotte `REJECTED` with no absence (a skipped guarantee therefore fails it, REF:327). It names no member the sprint creates, so it compiles on the base. The cast file linked into the test output, the `StatsTid.Tests.DemoSeed.csproj:37` precedent. **Kind F, shown red by the detached-worktree revert of P-2** (`git diff <15113's base sha> HEAD -- tools/StatsTid.DemoSeed \| git apply -R`; F-N2), then green on the tip; M-D1. **If PRE-1's other seed showed a skip:** one more test at that seed asserting the `SkippedGuarantees` list (kind N, M-D2); otherwise its report says none skipped at the seeds tried. Merges master first (the cast file arrives with 15112) | `tests/StatsTid.Tests.DemoSeed/TestPanelCastTests.cs` (new), `tests/StatsTid.Tests.DemoSeed/StatsTid.Tests.DemoSeed.csproj` (one `None` link) | FAIL-006, FAIL-005 | 15113 returned, 15112 merged | S-M |

### W2 — the panel

*Plain language:* first the switch itself, and every text the panel will ever show; then the parts that keep the login
alive and stop a late "not logged in" answer from undoing a renewal, with a separate pass that tests that guard from
the outside.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15114** | `ux` | **The panel core (points 1, 3, 4, 5.2-5.5, 6, 7; PC-6, PC-7, PC-8, PC-10, PC-14, PC-15).** **The gate (PC-6):** `vite.config.ts` in Vite's function form defines the compile-time boolean as `command === 'serve' && mode === 'testpanel'`; under the same condition port 3002 `strictPort` on localhost and the `/__test/` blank page from a dev-server-only middleware; `package.json` `dev:test`. **`main.tsx`:** behind the gate, the panel starts first and starts the app. **`LoginPage.tsx`:** the hard-coded list goes (`:9-17`, `:25-58`, `:106-140`); behind the same gate it lists the cast from the cast file (click-to-fill, as today). **The text module (PC-8):** every text the panel shows, the renewal's included, as constants; the panel-only ones verbatim from P-3. **The panel** (`src/testpanel/**`): its own React root appended to `<body>`; **the tab lock** (Web Locks, exclusive, `ifAvailable`; a second tab shows "StatsTid er allerede åben i en anden fane" and never starts the app; the blank page takes the same lock before it logs in); **the request record**: the `fetch` wrapper installed before the app's first request (method, address, the login carried, how it ended; writes per PC-15; the latest `year`/`month` from the month reads `GET /api/skema/{employeeId}/month` and `GET /api/approval/team-overview`, `frontend/src/hooks/useSkema.ts:381`, `frontend/src/hooks/useTeamOverview.ts:56`); the panel's own requests bypass it; **the strip** (who you are; the cast; "Skift til min leder" when the cast names a leader; "Tilbage til medarbejderen" when the panel remembers the employee it came from; the "Anden demobruger" field for any demo user); **the switch order** (point 5): `flushAndLock()` through the registry first; then the quiet time (1.5 s since the click and 1.5 s with no write open), **which any stop condition ends at once** (C-W2): a failed flush, or a write since the app loaded that was refused, failed or is still unanswered 15 s after it left, shows "Skiftet er stoppet" with "Skift alligevel" or staying (which releases the switch's holder); then **leave the app** for `/__test/` with the target and the month; **the blank page** logs in through `POST /api/auth/login` with the cast's password, stores the login exactly as the app does (`AuthContext.tsx:109-111`), and lands per PC-14. **The boundary script** (P-3): both builds, the red run in the default build with each match printed, and MN-7. Vitest (AC-2's CI cases, P-1) on the panel module with the real registry and a minimal registered page, fake timers, a fake lock manager (jsdom has no `navigator.locks`): typing during the switch's wait changes nothing (MN-4); both quiet-time conditions (MN-2); cancel restores editing; the product flush before the panel's guards, both must agree (MN-1); **a hanging write the product flush does not track ends the quiet time: the stop notice shows by 16 s after the click** (MN-6); **a failed login request is not a write: the next switch proceeds** (MN-5); **a second tab: the app is not started and the notice shows** (MN-3); the tab lock is free when its holder ends. Runs MN-1 … MN-7 | `frontend/src/testpanel/**` (new), `frontend/src/main.tsx`, `frontend/src/pages/LoginPage.tsx` (+ `LoginPage.module.css`), `frontend/vite.config.ts`, `frontend/package.json` (`dev:test` only), `frontend/scripts/check-build-boundary.mjs` (new) | ADR-011, ADR-007, PAT-018, PAT-032 | 15111 and 15112 merged | L |
| **TASK-15115** | `ux` | **Renewal, the hold and the replaced-login guard (point 5.1 (a)-(e); PC-1, PC-2, PC-3; DV-1).** Hourly renewal as the same person while a login is stored and still valid (a new `POST /api/auth/login` with the cast's password, the panel's own uncounted request); the renewed login is stored under the app's key (`statstid_token`, `api.ts:13`), and nothing in `frontend/src` reads the React state's copy except `isAuthenticated` (`AuthContext.tsx:142`), so the app runs on the renewed login without a reload. **(a)** at the moment an app request leaves: if the stored login has ended or ends within 120 s, the request is held, the page locked (the registry's **`lock()`**, never `flushAndLock()`, so the hold never waits on a save it is itself holding; and the panel's notice "Fornyer login …") and a renewal started at once; the hold's release frees only its own holder. **(b)** on success each held request is released with its `Authorization` header rewritten to the stored login, if it is the same person's; otherwise it fails as an ordinary failure. **(c)** a failed renewal discards nothing: held requests stay held, the page stays locked, "Login kunne ikke fornyes" with the retry button. **DV-1 (confirmed):** the same check also runs every 30 s and when the tab wakes (`visibilitychange`, `focus`), and starts the lock and renewal without waiting for a request. **(e)** a 401 to an app request whose carried login is no longer stored never reaches `handle401` or the first-read logout: same person → resent once with the stored login inside the same call, the caller gets only the final answer; another person or none stored → rejected as a network error; a 401 to the stored login passes through unchanged. After "Log ud" (no login stored) nothing is renewed, held or resent; held requests fail. **Every text from 15114's text module; none added** (PC-8). **The limit** (REF:154-155) carries `shortcut(QUAL-303)` where it lives. Vitest (panel module, the real registry with a minimal registered page, fake timers): AC-3's cases (a request about to leave with an ended login, or one ending within the margin, is held and the page locked; after renewal it goes out with the new login, MR-1; a failed renewal discards nothing, MR-6; typing is blocked while held); **DV-1's cases with no app request in flight** (stored login ended: after 30 s the page is locked and exactly one login request is sent; the same on `visibilitychange`; after "Log ud" neither sends anything; MR-5); **the overlap case** (the hold and a switch overlap; the renewal's login request leaves while the held save is still held; the hold releases; typing is still refused until the switch releases; MR-7); AC-3c (MR-4) | `frontend/src/testpanel/**` except the text module | ADR-007, PAT-032 | 15114 merged | M-L |
| **TASK-15115-T** | `ux` (test pass; a separate spawn) on 15115's branch | **AC-3's guard cases 1-4 through the app's real request functions and the real `RequireAuth` with its calendar hook (REF:318-324; P-4).** Case 1: an ordinary request leaves with A, its answer held; renewal to B; the 401 delivered: B still stored, no reload, the request seen leaving a second time carrying B, the caller receives only the final answer, the value saved. Case 2: the same for the first calendar read, **delivered within the read's 10-second limit**; the read sent again with B, the session not ended, B stored, the app renders, neither the error screen nor the login page shows. Case 3 (controls): a 401 to a request that carried B clears the login and reloads; a 401 on a first calendar read that carried B ends the session. Case 4: a replaced login's 401 after "Log ud", or with another person's login stored, sends nothing again; what is stored is unchanged; no reload. MR-2 (cases 1, 2 red with the guard off), MR-3 | `frontend/src/testpanel/__tests__/replacedLoginGuard.test.tsx` (new) | ADR-007 | 15115 returned | M |

*If TASK-15114 runs long (Fable c1 N-6):* it splits under fallout ids into the gate, the login page, the text module and
the boundary script first, then the panel. AC-5's red run then belongs to the second part, because it needs the panel's
entry module.

### W3 — the panel's browser tests and the one command

*Plain language:* the tests that need a real browser (the ones that supply their own answers first run here), and the
single command the owner runs on the other machine, which checks its prerequisites, reads which month the demo load
guaranteed, runs everything and prints the commit and the counts per criterion.

| Task | Role | What | Authorized files | KB pasted | Depends on | Size |
|---|---|---|---|---|---|---|
| **TASK-15116** | `ux` (a fresh spawn; tests and a script) | **Groups 2 and 3 (REF:285-311; PC-12, PC-13, PC-18).** The config and the two folders. **Demo stack:** AC-1 (Dorte from the current month back with the arrow to the guaranteed month the command read; send; "Skift til min leder"; Marianne at the same month; Dorte's row; "Godkend måned" by name; "Tilbage til medarbejderen"; approved; first reopens the month if a run sent or approved it, `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:2024-2028`); AC-1b (Charlotte's month first brought to "rejected with the test's own reason" by real logins, reopen `:1877`, reject `:682`; the reason shown is that one; correct, send again, Marianne approves); AC-2's demo-stack cases (PC-18; the audit sender read through `GET /api/admin/audit`, `src/Backend/StatsTid.Backend.Api/Endpoints/AuditEndpoints.cs:14`, or the database read-only). **Own answers** (`page.route` supplies every answer; no backend), **run here** with `--own-answers-only`: AC-2's second-tab cases; AC-3's browser cases, among them the two late-401 tests and their red run MB-1; **the unanswered-save case asserts the stop notice visible within 20 s of the click** (C-W2); **the sleep case asserts that typing is refused before any save request is observed** (F-W2). Titles carry `[AC-n]`. **The command** (PC-13): prerequisites first (Docker running, the .NET SDK, the node packages, the Playwright browser), each missing one named with the command that installs it; the guaranteed month from the manifest the load used (`tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json`, `.claude/skills/launch-demo-system/SKILL.md:63-65`); the three people's months checked in the database (read-only, `approval_periods`, `docker/postgres/init.sql:1060`), else "reload"; prints the commit, whether the working folder is clean, and pass/fail counts per criterion. `tsconfig.e2e.json` gains the folder and config | `frontend/playwright.testpanel.config.ts` (new), `frontend/e2e-testpanel/**` (new), `frontend/scripts/run-panel-tests.mjs` (new), `frontend/package.json` (`test:panel` only), `frontend/tsconfig.e2e.json` | PAT-018, FAIL-002, ADR-011 | W2 merged; the 15113 stack merged | L |

---

## Per-task contract notes — never-extras, "Not built", likely shortcuts

*The SMALLEST COMPLETE CHANGE block applies in every brief. "Never-extras" is what an invariant, a ruling or this plan
demands; "Likely shortcut" is a limit r11 already accepts.*

| Task | Never-extras | Not built | Likely `shortcut(…)` |
|---|---|---|---|
| 15111-T | the tests compile and run on the base; red is an assertion; the notice queried by role `dialog`; the e2e values derived from `runNonce()` and `testInfo.retry` and asserted exactly; the e2e month or employee disjoint from the other specs; retries kept | — | none |
| 15111 | the per-holder lock and a synchronous `lock()`; one capture and one deadline for "Log ud"; the lock on every save-leading input (the census); "send month" and the preference flush unchanged; the notice through `Dialog.tsx` unchanged, taking focus, with Escape, ✕ and the overlay acting as "Bliv på siden"; the registration removed on unmount | other tabs (REF:184); a registration for pages without delayed saves (none exist, REF:51) | none |
| 15112 | the same range checks as the month grid | the arrows updating the address | none |
| 15113 | no `_rng` draw; full scale only; the skip lines for all three; comments true-now; the committed SQL untouched | guarantees at smoke scale | none |
| 15113-T | the three named dates; reads the cast file, never a copy of it; the red by the detached-worktree revert | a test of the skip line when no seed tried skips (no generator seam forces one; Fable c1 N-4 then stays open, recorded) | none |
| 15114 | the gate is `command === 'serve' && mode === 'testpanel'`, in two product files only; nothing in `public/` or `index.html`; the strip outside the loading gate; the blank page takes the tab lock; the login request and the panel's own requests not counted as writes; every panel text a constant in the text module, contract strings verbatim; a stop condition ends the quiet time at once; the boundary script checks both builds and prints each match in its red run | Parts 2 and 3; refusing to start on a network address (Part 2, AC-8); a tab lock handed across the blank page (a second tab could take it in that moment) | the blank page writes the app's stored-login keys itself (`AuthContext.tsx:109-111`); upgrade when the login moves to Statens SSO (QUAL-303) — `shortcut(pending)` |
| 15115 | the header rewritten on release, never sent with the login it was held for; one resend, same person only, inside the same call; nothing after "Log ud"; a failed renewal keeps everything; the hold takes `lock()`, never `flushAndLock()`, and releases only its own holder; the panel's own requests bypass the guard; no text of its own | a refresh token (the product has none); renewal across tabs | the limit of REF:154-155 — `shortcut(QUAL-303)` |
| 15115-T | case 2 within 10 s; through the real request functions and `RequireAuth` | — | none |
| 15116 | no retries; buttons by exact name; the start states repaired; the manifest read, never "last month"; prerequisites first; outputs under ignored folders; the commit and clean flag printed; the two bounded assertions (stop notice within 20 s; typing refused before any save request) | running in CI (by design) | none |

---

## Acceptance criteria → verifying test → task

| AC (REF) | Verifying test | Task | Runs in | Red first |
|---|---|---|---|---|
| **AC-1** (:314) | `e2e-testpanel/demo-stack/…` "[AC-1] Dorte sends, Marianne approves, Dorte sees it approved" | 15116 | owner's machine | — |
| **AC-1b** (:315) | "[AC-1b] Charlotte corrects a rejected month and sends it again; Marianne approves" | 15116 | owner's machine | — |
| **AC-1c** (:316) | `TeamOversigt.monthParam.test.tsx` | 15112 | CI vitest | F (15112) |
| **AC-2** demo stack (:317) | "[AC-2] typed values saved on the right person and the audit sender is that person" — to Marianne, to HR, and with the second save queued | 15116 | owner's machine | — |
| **AC-2** own answers | "[AC-2] a second tab loads and sends nothing", "…also when both open at once", "…a new tab works after the first is killed" | 15116 | here, then the owner's machine | — |
| **AC-2** CI | panel-module vitest: typing during the switch's wait changes nothing; both quiet-time conditions; cancel restores editing; the product flush before the panel's guards, both must agree; a hanging write ends the quiet time (stop notice by 16 s); a failed login request is not a write; a second tab does not start the app; the tab lock is free when its holder ends | 15114 | CI vitest | N: MN-1 … MN-6 |
| **AC-3** own answers (:318) | "[AC-3] a save answered 500 / refused / not at all stops the switch" (×3; the unanswered one within 20 s of the click), "…after a minute idle", "…first fails, second succeeds", "a hanging read does not stop the switch and a late 401 leaves the new login" (ordinary read; first calendar read, pressed on the loading screen), "a 401 on the new login's first calendar read ends that session", "after sleep typing is locked until renewal (refused before any save request); the next entry is saved", "clock past the login's end within the second: nothing leaves with the old login", "…with the login route answering 500", "a replaced login's 401 after renewal: no reload, value saved", "…after stepping to another month" | 15116 | here, then the owner's machine | **MB-1** for the two late-401 tests |
| **AC-3** CI, panel module | vitest: hold at send with an ended or ending login, page locked; released with the new login; failed renewal discards nothing; typing blocked while held; DV-1's 30-second and wake checks with no request in flight, and nothing after "Log ud"; the hold and a switch overlapping. AC-3's other three panel cases (typing during the switch's wait, both quiet-time conditions, cancel restores editing) are AC-2's, written once by 15114 | 15115 (and 15114) | CI vitest | N: MR-1, MR-5, MR-6, MR-7 (MN-1, MN-2, MN-4) |
| **AC-3** CI, guard (e) | `replacedLoginGuard.test.tsx` cases 1-4 | 15115-T | CI vitest | **MR-2** (cases 1, 2), MR-3 |
| **AC-3b** (:325) | `Header.logoutWaits.test.tsx` (thirteen cases) and `frontend/e2e/logout-waits.spec.ts` | 15111-T | CI vitest; CI `e2e-tests` | F on the base (ten cases; 15111-T); the e2e in **CI-R1**; MF-1 … MF-8 |
| **AC-3c** (:326) | panel-module vitest with fake timers: hourly renewal while valid; a failed renewal leaves the page locked with the reason; after "Log ud" the hour passes and no login request is sent | 15115 | CI vitest | N: MR-4; the failed-renewal case's mutation named in 15115's report before it runs (F-W6) |
| **AC-4** (:327) | `TestPanelCastTests` (three dates; + the skip-list test if PRE-1's other seed skipped) + `CommittedDemoSeedTests` unchanged + GOLDEN-CHECK | 15113-T | CI `build-and-test` | F (15113-T, detached-worktree revert); M-D1 (M-D2); PRE-1 first |
| **AC-5** (:328) | the CI step "Production build carries no test-panel code (AC-5)" running `frontend/scripts/check-build-boundary.mjs` over the default build and a `--mode testpanel` production build | 15114 (script) + O-5 (step) | CI `frontend-build` | the every-term red by deliberate import in the default build (15114, local), each match printed; MN-7 |

---

## CI evidence checkpoints and the close sequence

*Plain language:* each wave runs in CI once on a throwaway branch before the next builds on it, and one extra run
shows the logout browser test failing on today's code, as r11 requires. The sprint is then reviewed on one fixed
commit K that has run green in CI and, after that, has been run by the owner on the other machine; the close commit
(documents only, on top of K) is pushed and watched.

**The mechanism (every run).** `git push origin <sha>:refs/heads/ci/s151-<name>`; a **draft** PR to master whose first
body line is "EVIDENCE ONLY — S151 checkpoint <name>; never merge"; ONE background watch command and its completion
notification (never polled; a watcher reaped for low memory is not restarted, the run is read by hand; `gh` by its full
path); confirm `headSha == <sha>`. **Judge from the artefacts by name, not by job colour:** `gh run download <run> -n
test-results` (and `-n smoke-test-results`); per suite passed / failed / not executed; vitest from the frontend job's
log; e2e from its log, the named spec. The review workflow that also fires on the PR is not evidence. Then **close the
PR unmerged** (before any push of master, so GitHub cannot mark it merged), delete the remote and local branch,
record the run id. Red where green was expected → a fix task through the merge checklist (a fallout id) → repeat.

| Run | Base | Expected — read by name |
|---|---|---|
| **CI-R1** (red by design; S151's first CI run) | **15111-T's tip itself**: local master at dispatch (at or after `b311519f`) plus test-only files, helpers included (F-N1) | `e2e-tests` red on **exactly** `logout-waits.spec.ts` (all three attempts); `frontend-build` red at "Run vitest" on exactly the ten F cases of `Header.logoutWaits.test.tsx` (lint, typecheck and build green, so the files compile on the base); every other job green, **Smoke 10 and the E2E stack started from TASK-15110's compose file** (Q-5, ruled: TASK-15110 → DONE on that evidence) |
| **CI-W1** | master after W1 | All seven jobs green. e2e **8** (`logout-waits.spec.ts` green); vitest counts, the AC-3b and AC-1c files; DemoSeed + AC-4's rows; `CommittedDemoSeedTests` green; Smoke 10. Record counts and the CA2100 line. **No W2 merge before green.** |
| *(CI-W2)* | — | **Folded into C-2** (Q-6, ruled): W3 adds only browser tests that CI does not run, the command and a typecheck include; the local gate covers them. A W2 fallout task brings CI-W2 back. |

**C-1 — the close candidate.** After 15116's merge and the build-dependent O-items: the records written with the
Step-7a outcome, the owner's run and the CI ids as marked placeholders; commit **K** on master, message
`S151 close candidate: <summary>`, **without** the phrase "sprint close" (the guard reads the whole Bash command). The
sprint log's "## Task ledger" names every TASK id with a disposition (unused fallout ids → DROPPED). Not pushed to
master.

**C-2 — the checkpoint on K**, branch `ci/s151-k`: all seven jobs green; the AC-5 step green with its printed list for
both builds; `typecheck:e2e` covering `e2e-testpanel`; e2e 8; every suite's count against the baseline (P-5). Locally
on K: GOLDEN-CHECK; the boundary script; and the shortcut check `git grep -nE "shortcut\s*\(\s*pending" -- '*.cs' '*.ts' '*.tsx' '*.js' '*.jsx' '*.mjs' '*.cjs' '*.sql' '*.ps1' '*.psm1' '*.py' '*.sh' '*.yml' '*.yaml' ':!docs' ':!tools/check_docs.py'`
prints nothing (`docs/WORKFLOW.md:38`). Red → fix → K′ → repeat.

**C-2b — the owner's run on K, on the other machine (O-5; REF:307-311), started only after C-2 is green on K** (F-N5),
so the owner never runs a commit CI then turns red. The owner fetches `ci/s151-k`, runs the launch recipe (a **fresh
demo load** on the first run: Step 2, `down -v` and the rolling reseed) and `npm --prefix frontend run test:panel`,
and returns the output. Expected: commit = K, working folder clean, every criterion's count passing (AC-1, AC-1b, AC-2
both groups, AC-3 own answers). The sprint log's "Test Verified" quotes the commit, date and counts, labelled "run by
the owner on the other machine, not by CI". A red run is fixed (K′, then C-2 again) and re-run; a re-run needs no
reload (`.claude/skills/launch-demo-system/SKILL.md:51`). C-2b and C-3 may run in parallel, both on K. **Keep
`ci/s151-k` until C-2b has returned**; close its evidence PR before the master push.

**C-3 — Step 7a, both lenses.** Base **`74087931`**: `codex review --base 74087931 < /dev/null` (or the inlined-source
fallback, and the verdict says so); the `reviewer` on Fable 5.2 (`reviewed-by-model: claude-fable-5-2`;
`reviewed-against-commit: <K>`). Before Codex runs, Step 7a's per-NOTE cross-check over the whole sprint: every
Step-5a file's `(unproven)` marks against the log's NOTE lines (`docs/WORKFLOW.md:38`). Artifacts saved before
acting: `.claude/reviews/SPRINT-151-step7a-{codex,reviewer}.md`. A code-touching fix makes K′ → C-2 again → a
verification cycle → **a new owner run, or a named line in the sprint log saying what changed and why it cannot
affect the result** (REF:310-311).

**C-4 — the close.** `S151 sprint close — …`, a documents-only child of K, run as
`cd <root> && git add … && git commit -m "S151 sprint close…"` with no other `cd` or subshell before the commit. **No
commit sits between K and the close commit.** The guard's gates (`docs/WORKFLOW.md:41-47`): both Step-7a artifacts
with `verdict:` and a `reviewed-against-commit` prefixing HEAD, and the floor line; CI-health; no second consecutive
CI-pending; no untracked files under `src/`, `tests/`, `tools/`, `frontend/`; **no worktree but the main checkout**;
every TASK id with a ledger disposition. `git diff --stat K HEAD` lists only documents. Close every evidence PR, then
push master; watch CI on the close sha to green.

**C-5 — follow-up.** The `**Test Verified**` line with the close run id beside the owner's run; the model-routing
register's S151 row; the handoff block "closed"; push; watch to green; delete the evidence branches.

---

## Orchestrator docs items (O; `docs/**` is Orchestrator-only)

| # | When | Item |
|---|---|---|
| **O-1** | the plan commit | `.claude/plans/PLAN-s151.md` and `.claude/plans/s151/**` committed; `SPRINT-151.md`: the Plan row (the final draft), the Refinement row (still r6 at `:13`), the Handoff (`:96` still says "refinement Step 4"), and cycle 2 under "## Plan Review (Step 0b)" (`:231`) with every `(unproven)` NOTE's line. **Proposed told items:** (9) every save answers saved, refused or failed; "Log ud" gathers both kinds of save at the click under one 15-second limit and stops on a refusal or failure during that wait; "send month" unchanged (PC-4, DV-2); (10) the plain dev server no longer shows demo logins on the login page, only `npm run dev:test` does (PC-6); (11) the panel watches the app's requests at `fetch` and changes no product request code (PC-1); (12) the panel also checks its login every 30 seconds and on wake (DV-1, confirmed at Step 0b cycle 1) |
| O-2 | PRE | PRE-1's outcomes (the three dates and the other seed); PRE-2's install (done 2026-12-21: Playwright 1.65.1, `chromium-1255`); the first spawn's resolved model id per tier |
| O-3 | CI-R1 | the run id and the two expected reds by name; TASK-15110 → DONE (Q-5, ruled) |
| **O-4** | 15111's merge | **QUAL-302** → FIXED (CI-verified at CI-W1); **QUAL-242**: a dated note that "Log ud" now waits for the page's saves, so logout no longer feeds it except by the person's own "Log ud alligevel"; FRONTEND.md: the page-saves registry (`lock()`, `flushAndLock()`, the per-holder release, the coordinated flush) and the logout rule |
| **O-5** | 15114's merge | **`ci.yml`**: the step "Production build carries no test-panel code (AC-5)" in `frontend-build`, after "Build frontend" (`.github/workflows/ci.yml:317-319`), running `node scripts/check-build-boundary.mjs` in `frontend/` (which checks `dist` and makes and checks the `--mode testpanel` build; the Orchestrator's file; a self-checked small edit, Step 7a sees it); FRONTEND.md: test mode (`dev:test`, port 3002, the gate's two conditions, the boundary over two builds, the two product files that reach it, the text module); the shortcut registered |
| O-6 | 15115's merge | **QUAL-303**: a dated note that the panel, in test mode only, renews its login and ignores a replaced login's 401; the product is unchanged; the `shortcut(QUAL-303)` comment named |
| **O-7** | 15116's merge | **The launch skill** (`.claude/skills/launch-demo-system/SKILL.md`): the cast replaces the five logins (`:17-27`); the prerequisites add the Playwright browser and its install command (`:33-34`); Step 3 adds `npm --prefix frontend run dev:test` → http://localhost:3002; a new step names `npm --prefix frontend run test:panel`, says it runs on the other machine and is recorded at each close that touches the panel or login (REF:305, :314) |
| O-8 | C-1 | every open `(unproven)` NOTE naming an invariant → a QUAL or SEC row (Fable c1 N-4, if it stays open, names no invariant); QUALITY re-grade (frontend); the sprint INDEX row; KB proposals (e.g. a pattern for "test-mode code behind one compile-time gate that is false in every production build, proven absent by a search of two builds that must find every term in its red run"; and "a lock counted per holder, with a lock-only entry, when several parties lock one page") |
| O-9 | C-2b | the owner's run in "Test Verified", labelled |
| O-10 | C-5 | `**Test Verified**` (the close run); the model-routing register's S151 row; the handoff closed |

---

## Step 0b cycle 2 — what the lenses must verify

*Cycle 1 confirmed coverage, the red-first placement, the build boundary's design, PC-1 … PC-3, PC-9 … PC-14, PC-18,
the waves and the close sequence; those need no re-check unless an edit below touched them. Cycle 2 checks that each
ruling landed, and that nothing it added breaks what cycle 1 confirmed.*

- **A. The gate and AC-5 (C-B1, C-W3, F-N7).** PC-6's condition and Block F; P-3's two builds, the temporary folder
  outside the repository, the red run in the default build with every term found and its match printed; MN-7; the text
  module owned by 15114, and 15115 adding no text (PC-8; merge checklist item 9).
- **B. "Log ud" (C-W1, F-W3, F-W4, DV-2).** PC-4's single capture and single deadline against `SkemaPage.tsx:773-774`
  and `:806`; "send month" and the preference flush unchanged; AC-3b's thirteen cases, the registry cases and MF-1 … MF-10; the dialog
  role and Escape, ✕ and the overlay as "Bliv på siden"; the nonce values in the CI browser test.
- **C. The page lock (F-W1, C-N1).** PC-5's per-holder lock and `lock()`; the overlap case, which also shows the
  renewal starting while its save is held, and MR-7.
- **D. The switch's exit (C-W2).** 15114's order with the stop conditions ending the quiet time; MN-6; 15116's bounded
  browser case.
- **E. DV-1's tests (F-W2).** 15115's 30-second and wake cases with no request in flight, the "Log ud" case, MR-5;
  15116's sleep assertion.
- **F. The new mutations (F-W6).** MN-3 … MN-7, MR-5 … MR-7, MF-6 … MF-8, M-D2, each against the case it must turn
  red; the catch-all rule in Block A; the ids marked † (the drafter's additions) to keep or strike.
- **G. Evidence mechanics (F-N1, F-N2, F-N4, F-N5).** CI-R1 on 15111-T's tip; 15113-T's revert in a detached
  worktree; PRE-1's other seed and the conditional M-D2; C-2b after C-2; the plan base; P-6's former lint item dropped
  (§ "Step 0b cycle 1 → draft 2").
- **H. Review triggers (Q-4, ruled).** Whether any other task meets a high-risk category (`docs/AGENTS.md:651-669`);
  and the 401 search behind PC-3, which cycle 1's internal lens did not re-run (draft 1's report § 1 holds it).

---

## Cut order (if the sprint must shrink)

*r11 has no cut order, and every item below is in r11, so **each cut needs the owner's yes** (it changes a
requirement). Listed first first.*

| Cut | What goes | What stays, the interim |
|---|---|---|
| 1 | The "Anden demobruger" field (REF:113) | the cast list; another demo user through the login page |
| 2 | HR's landing on `/admin/opfoelgning` (REF:169) | HR lands on the app's root and goes there by the menu |
| 3 | The command's per-criterion counts (REF:299) | per-file pass/fail counts |

**Never cut:** QUAL-302's fix (told); AC-5; hold-and-renew and the replaced-login guard (the cycle-1 and cycle-2
blockers); the tab lock; the two demo guarantees and AC-4; AC-1 and AC-1b; the owner's recorded run.

---

## Handoff block (the Orchestrator writes it at every gate into `SPRINT-151.md`)

| | |
|---|---|
| **As of** | <date, master sha> |
| **Phase** | <PRE / W1 / CI-R1 / CI-W1 / W2 / W3 / C-n> |
| **Tasks** | `task · worktree/branch · build · 5α · 5a-R · 5a-C · (unproven) count · mutation sha · merged sha` — one row per task, pass and stack |
| **Red-first** | CI-R1 run id and reds; MB-1 and MR-2 recorded? AC-5's red (with MN-7) recorded? |
| **Pending gates** | <next gate and its open boxes> |
| **CI** | CI-R1 · CI-W1 · C-2 · close · C-5 <run, headSha, result each> |
| **Owner's run** | <early run (Q-2, offered)? · C-2b on K after C-2 green: commit, date, counts> |
| **Worktrees** | <standing worktrees; pruned after wave n?> |
| **Judgment model** | Fable 5.2 available? <yes / limited since …> |
| **Open rulings** | <id · question · who> |
| **Next action** | <one line> |

---

## Brief contradictions (claim · what the code shows · file:line at `d292e657`; BC-5 at `b9181020`)

*None changes a requirement; each is drafted as the code shows.*

- **BC-1 · "The demo manifest is ignored by git `.gitignore:51`" (REF:49)** · `:51` ignores
  `tools/StatsTid.DemoSeed/demo-manifest*.json` (the pinned manifests); the rolling manifest the recipe writes is
  ignored by `:59` (`tools/StatsTid.DemoSeed/.local/`). The consequence holds: a CI test must run the generator.
- **BC-2 · `LoginPage.tsx:26-53` (REF:45, :86)** · the list closes at `:52`; `:53` is blank. TASK-15114's brief cites
  `:25-58` (the comment, the list and `fillLogin`).
- **BC-3 · Draft 1's brief: "Whether this machine has a Playwright browser is unknown"** · at `d292e657` it had none;
  resolved by PRE-2 on 2026-12-21 (Q-1, ruled): `%LOCALAPPDATA%\ms-playwright\chromium-1255` for Playwright 1.65.1
  (`frontend/node_modules/@playwright/test/package.json:3`).
- **BC-4 · `SPRINT-151.md` is behind r11 in three places** · the Refinement row (`:13`) still names r6 and r8; the
  Handoff's Phase (`:96`) still says "refinement Step 4"; the ledger (`:89`) lists TASK-15110 as "open" although it is
  committed (`a92944b2`), and the close guard needs DONE. Still so at `b9181020`. O-1, Q-5.
- **BC-5 · Draft 2's brief: "master `b311519f` (draft 1 committed there)"** · master is `b9181020`, one commit later,
  adding only the cycle-1 rulings and the sprint log; `git diff --stat b311519f b9181020 -- src frontend tools tests
  docker .github` is empty. The plan base stays `b311519f`, as the brief and ruling F-N5 say.
- **Constraints r11 does not state, now placed:** CI runs every spec under `frontend/e2e/` (`playwright.config.ts:19`)
  and typechecks only `e2e` and `playwright.config.ts` (`tsconfig.e2e.json:12`) — PC-12; under `frontend/` four
  folders are ignored (`frontend/.gitignore:2-5`), and the root ignores `dist/` only (`.gitignore:17`) — PC-7, PC-12;
  `frontend/public/` is copied into every build — PC-6; a minifier may escape non-ASCII text — P-3; Vite's mode can be
  set on a production build, so a gate must also test the command — PC-6. The lint script names its files
  (`package.json:13`), but it is the typed-call guard, not a general linter (`frontend/eslint.config.mjs:40-48`), so
  leaving panel files out of it loses nothing.

## Declared deviations (both confirmed at Step 0b cycle 1)

- **DV-1 · The ended-login check also runs on its own — confirmed, with its tests.** REF:124-125 renews "every hour,
  while … the old login is still valid; a held request starts a renewal at once". AC-3 (REF:318) asks: "After the
  computer has slept past the login's end, **typing is locked until the login is renewed**, and the next entry is
  saved." With the check at send time only, typing after a wake is accepted until the first save is held a second
  later, so "typing is locked" would not hold from the wake. The plan runs the same check every 30 seconds and when the
  tab wakes (`visibilitychange`, `focus`), and it locks and renews when it finds an ended or ending login. Nothing
  changes after "Log ud" (no login stored). It adds to r11's send-time check and never replaces it. **Pinned** (Fable
  c1 W-2): 15115's cases with no app request in flight (30 s; `visibilitychange`; nothing after "Log ud") and MR-5;
  15116's sleep test asserts typing is refused before any save request is observed.
- **DV-2 · "Log ud" runs both kinds of save — confirmed, in the coordinated form.** "Send month" stops after the first
  failed flush (`SkemaPage.tsx:1450-1453`). "Log ud" instead captures both save sets at the click, keeps every outcome
  and has one 15-second deadline for the pair (PC-4), so more of what was typed is saved before any notice, no refusal
  between the two kinds is forgotten, and the notice comes at 15 seconds, not 30 (Codex c1 W1; Fable c1 N-3). The saves
  are the same ones the flushes send (REF:178). Pinned by AC-3b's cross-kind and both-hanging cases (MF-6, MF-7).

## Questions for the Orchestrator — all ruled

*Draft 1's six questions, each ruled on its lean (`.claude/plans/s151/rulings/plan-d1-questions.md`). Draft 2 raises
no new question.*

- **Q-1 · Install Playwright's Chromium here — ruled yes, and done** (2026-12-21; PRE-2). A per-user download by the
  project's own `playwright-core`, reversible by deleting the folder. MB-1 and the own-answers browser tests run here.
- **Q-2 · An early, unrecorded owner run after W3 merges, before K — ruled: offered, not required.** It costs the
  owner's time; it would settle Fable's refinement-c2 `(unproven)` N-5 (does the other machine have what the command
  needs) early.
- **Q-3 · AC-5's red-once — ruled: in TASK-15114's worktree with the CI step's own script** (no extra CI run). The
  report shows every absent term found (P-3).
- **Q-4 · Codex at Step 5a — ruled: yes for TASK-15114** (JWT/auth, `docs/AGENTS.md:651-669`: test-mode logins and the
  production-build boundary), **no for TASK-15116** (browser tests and the run command; Step 7a sees it on both
  lenses). Step 0b may challenge which other tasks meet a category (§ cycle 2, H).
- **Q-5 · TASK-15110 → DONE when CI-R1 shows Smoke and E2E starting the stack — ruled yes.**
- **Q-6 · Fold CI-W2 into C-2 unless W2 needed a fallout task — ruled yes.**

---

## Step 0b cycle 1 → draft 2

*Cycle 1 (2026-12-21): Codex **BLOCKED** — 1 BLOCKER, 3 WARNING, 1 NOTE (unproven)
(`.claude/reviews/S151-plan-codex-c1.raw.md`); Fable 5.2 **APPROVED-WITH-WARNINGS** — 0 BLOCKER, 6 WARNING, 7 NOTE, one
unproven (`.claude/reviews/S151-plan-reviewer-c1.md`). The Orchestrator ruled every finding without an adjudication, as
none changes a requirement in r11 (`.claude/plans/s151/rulings/step0b-c1.md`); it had ruled draft 1's questions earlier
(`plan-d1-questions.md`). Where each ruling landed:*

| Ruling | Finding | Where in draft 2 |
|---|---|---|
| **C-B1** | Codex BLOCKER: the gate keyed on the mode alone | PC-6 (the condition); PC-7 and P-3 (two builds, the temporary folder); Block F; 15114's row and never-extras; P-6 item 3; **MN-7 †**; AC-5's row; C-2; O-5; BC constraints line |
| **C-W1** (with Fable N-3) | Codex W1: sequential flushes forget a refusal; two 15 s budgets | PC-4 (one capture, one deadline); PC-5 (`flushAndLock()` runs it); DV-2 confirmed in that form; 15111-T's two new cases; 15111's row and never-extras; **MF-6 †, MF-7 †**; AC-3b's row (thirteen cases, ten F); CI-R1's expected reds; told item (9) |
| **C-W2** | Codex W2: the switch's timeout check behind an unfinishable wait | 15114's switch order (stop conditions end the quiet time) and vitest case; **MN-6 †**; 15116's bounded browser case (20 s); AC-2 CI and AC-3 own-answers rows; never-extras of 15114 and 15116; the summary |
| **C-W3** | Codex W3: AC-5's red before texts a later task creates | PC-8 (the text module owned by 15114; 15115 adds none; a fallout task and a repeated red otherwise); P-3's term list; Block F; the shared-file rows for the text module and `testpanel/**`; 15114's and 15115's rows, authorized files and never-extras; merge checklist item 9; the Size row |
| **C-N1** (unproven; merged with F-W1) | Codex: renewal needs a lock-only entry | PC-5 (`lock()`); 15115's (a) and its overlap case (the renewal's login request leaves while the held save is held) |
| **F-W1** | the page lock has three users and no release rule | PC-5 (per-holder lock, `lock()`, `flushAndLock()`, release frees its own holder); 15111's and 15115's rows and never-extras; the shared-file row for `pageSaves.ts`; **MR-7**; the summary; O-4 |
| **F-W2** | DV-1 has no test that can fail without it | DV-1 (confirmed, pinned); 15115's DV-1 cases; **MR-5**; 15116's sleep assertion; AC-3 rows; told item (12) |
| **F-W3** | the notice's role and Escape | 15111-T (role `dialog`, `getByRole('dialog')`; the Escape case); 15111 (Escape, ✕, overlay = "Bliv på siden"; `Dialog.tsx` unchanged); **MF-8 †**; never-extras of both; the summary |
| **F-W4** | the CI logout test can pass on a retry | 15111-T's browser test (values from `runNonce()` and `testInfo.retry`, asserted exactly) and its never-extras |
| **F-W5** | MB-1 had no guaranteed place to run | moot: PRE-2 done. The PRE wave row; "How the waves are built" item 6; Block A's LOCAL RUNS; P-1's own-answers row; P-2's MB-1 row; W3's row and 15116's; BC-3; Q-1; the summary |
| **F-W6** | kind-N tests without a mutation | **MN-3, MN-4, MN-5, MR-6** in the mutation list and against their cases in 15114's and 15115's rows and the AC table; the catch-all rule in the mutation list's preamble and Block A's kind N |
| **F-N1** | CI-R1 should push 15111-T's tip | P-2's CI-R1 row; the CI table; the W1 wave row |
| **F-N2** | the revert method for 15113-T | P-2's AC-4 row; 15113-T's row and never-extras; Block A (a committed change: use the brief's method); P-6 item 6; FAIL-005 added to 15113-T's KB |
| **F-N3** | DV-2's 30-second consequence | closed by C-W1's single deadline: DV-2; PC-4 |
| **F-N4** (unproven) | the skip line has no pin | PC-16 (PRE-1's run at `--seed 43`); PC-17; 15113-T's conditional test; **M-D2 †** (the id; the ruling names the mutation); P-5's counts; AC-4's row; O-2; O-8 |
| **F-N5** | small drift | C-2b after C-2 green (C-2b, the summary, the handoff block); the lint item **dropped, not real**: the lint is the typed-call guard only (`frontend/eslint.config.mjs:40-48`), and the panel makes no typed call, so P-6 no longer carries it and the BC constraints line says why; the plan base `b311519f` (header, Block A, "How the waves are built" item 3, 15111-T); `frontend/.gitignore:2-5`, four folders (PC-12, BC constraints line) |
| **F-N6** | TASK-15114 is the largest task | the split note after the W2 table; the Size row |
| **F-N7** | print which string matched each term | PC-7; P-3 (and the `testpanel` term's note); 15114's row and never-extras; AC-5's row |
| **DV-1, DV-2 confirmed** | — | § "Declared deviations" (both confirmed, with their final form); O-1's told items (9), (12) |
| **Q-1 … Q-6** (draft 1's questions) | — | § "Questions — all ruled"; the header's CI budget; the review table (Q-4); CI-R1 (Q-5); the CI table (Q-6); PC-7 (Q-3); the handoff block (Q-2) |
| *The drafter's additions (†)* | — | MF-6, MF-7, MF-8, MN-6, MN-7 and the id M-D2: each pins a case a ruling added, so that the case is shown to catch the wrong implementation it was added for; Step 0b may keep or strike them |

## Step 0b cycle 2 → final (Orchestrator)

**Cycle 2 on draft 2** (`c7980552`): **Codex APPROVED-WITH-WARNINGS**, 0 / 1 / 1 (`.claude/reviews/S151-plan-codex-c2.raw.md`);
**Fable 5.2 APPROVED-WITH-WARNINGS**, 0 / 1 / 4, one unproven (`.claude/reviews/S151-plan-reviewer-c2.md`). Both find every
cycle-1 ruling closed. Both keep all six † mutations; MF-7 and MN-7 are reworded. The Orchestrator's edits, one per
finding:

| Finding | Edit |
|---|---|
| Codex W (the red build may lack unused texts; the bundler drops unused exports) | P-3: the red fixture observably uses every text constant and the cast |
| Codex N / Fable N-1 (MF-7 can stay green) | MF-7 worded sequentially: the second deadline starts when the first expires |
| Fable W-1 (the per-holder count has no home; lost when the page is left and re-entered) | PC-5 and TASK-15111: the count lives in `pageSaves.ts`; a page registering while a holder holds starts locked; a registry test with four cases and mutation MF-9; MR-7 applied in `pageSaves.ts` |
| Fable N-2 (unproven: Vite may write "testpanel" into the test-mode build) | P-3: such a red is reported with its match, never cured by dropping the term; open until 15114's first run |
| Fable N-3 (term list not tied to the text module) | TASK-15114 adds a vitest case comparing the module's panel-only constants with the script's list |
| Fable c3 W-1 (the count outlives a logout; no release rule; a holder with no page) | PC-5: a holder counts whether or not a page is registered, its release decrements once; `Header` releases on every path; two more cases and MF-10. Verified at TASK-15111's Step 5a (Fable said no further plan cycle is needed once ruled in) |
| Fable c3 W-2 (`/__test/` not kept by the red fixture) | P-3: the blank page's path is a text-module constant; the fixture uses every export of the text module |
| Fable c3 N-1, N-2 (lists not carried; the term-list test could not fail) | MF ranges extended to MF-10; MR-7's patch temporary; the term-list test covers every export minus a named product list |
| Fable N-4 / Codex (MN-7 stricter than its purpose) | MN-7: red on the test-mode build on retained panel content, matches printed; every-term completeness stays with the default-build red run |

---

## Revision history

| Revision | Date | By | What |
|---|---|---|---|
| Final | 2026-12-21 | Orchestrator | Step 0b cycle 2 absorbed (§ "Step 0b cycle 2 → final"): the registry holds the lock count, with its own test and MF-9; the red fixture uses every text; MF-7 and MN-7 reworded; a vitest case ties the term list to the text module. |
| Draft 1 | 2026-12-21 | `planner` (Opus 5.5) | From r11 (READY at Step 4 cycle 5), for Step 0b cycle 1. Settles PC-1 … PC-18; BC-1 … BC-4; DV-1, DV-2; Q-1 … Q-6. |
| Draft 2 | 2026-12-21 | `planner` (Opus 5.5) | Step 0b cycle 1 absorbed (§ "Step 0b cycle 1 → draft 2"): the gate is `command === 'serve' && mode === 'testpanel'` and AC-5 searches two production builds; "Log ud" captures both kinds of save at the click under one 15-second deadline (DV-2 confirmed in that form); a stop condition ends the switch's quiet time; every panel text is a constant owned by TASK-15114; the page lock counted per holder with a lock-only entry; the notice is a `dialog` and Escape stays; the CI logout test's values from the run nonce; new mutations MN-3 … MN-5, MR-5 … MR-7 and the drafter's MF-6 … MF-8, MN-6, MN-7, M-D2; CI-R1 on 15111-T's tip; 15113-T's detached-worktree revert; PRE-1's second seed; C-2b after C-2 green; the lint item dropped; BC-3 resolved, BC-5 added; DV-1 and DV-2 confirmed; Q-1 … Q-6 ruled. Plan base `b311519f`. |

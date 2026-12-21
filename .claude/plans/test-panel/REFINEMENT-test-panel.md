# REFINEMENT — the test panel: switch user, chat with Claude, investigate a wrong number

> **STATUS: r7 (2026-12-21) — revised from the R1 census; not yet reviewed.** Written against `a92944b2` (S151's open; the code is
> the same at `1b0893c9`). R1, the check of r6 against S150 (`.claude/plans/s151/reports/R1-test-panel-vs-S150.md`), is done: Part 1's
> design stands, the cast did not move, and the facts S150 made stale are corrected below. No code is written. S151 plans and builds
> Part 1 only; Parts 2 and 3 are planned later, together, and here only their facts are corrected, not their design.
>
> **2026-12-20:** S150 is closed and pushed (`d3bf98bc`). The owner names this refinement S151's theme, Part 1 first, after S151's opening change. R1 is still unchecked and comes first.

## What was asked for
Make the system easy to test by hand: chat with Claude from inside the app, and switch between users in the app, for
example send a month as an employee, switch to the leader and approve it.

Owner rulings (2026-12-18):
- **O-1** The only tester to begin with is the owner, on their own machine.
- **O-2** From the chat Claude may explain, investigate and log problems. It may fix small display issues on a separate
  branch after a yes. It never changes pay or agreement rules from the chat.
- **O-3** "If a number is wrong there needs to be a thorough analysis."
- **O-4** Review on Opus instead of Fable for this refinement's reviews on the other machine: "Its fine with opus for this one".
  Those reviews are recorded as Opus reviews, never as Fable ones. **Owner, 2026-12-20: a one-time thing.** It covered the
  r1 and r2 reviews made on the other machine and does not carry into S151: R1's revision, the plan and every review in
  the sprint run on the normal floor (Fable 5.2), so no review-floor waiver file is owed at S151's close.

## What is actually needed
Testing a time-registration system means following one month through several people. Three things make that slow today:
logging out and in, not knowing which people belong together, and losing the details by the time a problem is written
down. The panel removes the first two. The chat captures the third while it is on screen, and a fixed procedure makes
sure a wrong number is explained from the agreement text and not from the code that produced it.

## What exists today (checked in the code at `a92944b2`)
| Fact | Where | Consequence |
|---|---|---|
| The login page lists five test people and fills in the form, with the shared password; it does not log in. Shown in development only | `frontend/src/pages/LoginPage.tsx:26-53`, `:57`, `:106-110` | Extend the idea; the list moves to one shared file |
| The suggested employee `demo_styx1_0284` (Cecilie Thomsen, AC OK26) reports to `demo_styx1_0001`, not to the suggested leader `demo_styx1_0025` | the generated manifest, `reportingEdges` (R1 ran the generator); `docker/postgres/99-demo-seed.sql:318` | The owner's own example fails with today's pair |
| The recent-month demo load deals out months anew each time. Only one of the leader's people is guaranteed a sent month: the lowest-numbered active non-manager under her | `tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs:710-760` (the pick `:720-726`, the leader `:627`); full scale only (`ScaleConfig.cs:122`) | Nobody is guaranteed a rejected or a filled, unsent month |
| The demo manifest is ignored by git | `.gitignore:51` | A CI test must run the generator, not read that file |
| The month grid saves 1 second after typing; saves are queued and sent one at a time, each waiting at most 15 seconds for the one before; each uses the login stored when it is sent | `SkemaPage.tsx:855-864`, `:1059-1065` (the timers), `:584-603` (the queue), `:271`; `api.ts:37-39`, read at `:62` | "No open request" can be true for a moment while a save is still waiting |
| A save that fails after its page is closed is lost without a trace | QUAL-242 (registered; S150 did not change it) | Wait for saves **before** leaving the page |
| HR may save on behalf of an employee | `SkemaEndpoints.cs:823` (the save route), `:935-937` (HR is the floor when the sender is not the person) | A late save sent after a switch to HR would be accepted, under HR's name |
| `logout()` removes the login before the page sends its last changes | `AuthContext.tsx:124-133`; the page sends its waiting saves as it closes, `SkemaPage.tsx:1100-1135`; **QUAL-302** | **Confirmed 2026-12-18:** a number typed within a second of "Log ud" is refused (401) and lost. Trial against the real `App` in a copy outside the repository; changing page inside the app saved correctly. Fixed with Part 1 (point 8) |
| The login is shared by all tabs in the browser | `localStorage`, key `statstid_token` (`api.ts:13`, `AuthContext.tsx:17`) | Two tabs cannot be two people, and a waiting save in one tab goes out under the login set in the other |
| An answer of 401 clears the login and reloads the page, whichever login the request was sent with. One read opts out, the app's calendar read; a 401 on the app's **first** calendar read ends the session through `useAuth().logout()` instead, which also removes whatever login is stored. A 401 on a later calendar read ends nothing | `api.ts:41-45` (called at `:79`, `:626`); `hooks/useCalendarBootstrap.ts:243` (`skipAuthReload`), `:264-273`; `components/guards/RequireAuth.tsx:73-75` | A late answer to an old login can remove a new one, by either path (point 5.4) |
| Each answer from the server carries `X-Correlation-Id`, and the service logs print it. The audit log has a row only for some requests, mainly changes | `src/Auth/StatsTid.Auth/CorrelationIdMiddleware.cs:30`; registered in the Backend at `Program.cs:650` and in the four other services; printed in log lines by the Backend's `Program.cs:48` | A message can point at the exact request, but not always at an audit row |
| `/tid/registrering` reads `?year=&month=` when it opens, and the arrows do not update the address; the leader's page has no such address | `SkemaPage.tsx:317-332`, `:1141-1160`; `pages/approval/TeamOversigt.tsx:449` | The month must be taken from the latest month request |
| CI runs the browser tests against the development server, without demo people, with two retries | `frontend/playwright.config.ts` (`npm run dev`, `retries: 2`); the demo overlay is never used by CI (`docker/docker-compose.demo.yml:2-3`); no `dev:test` script yet (`frontend/package.json`) | "Only in development" is not enough, and the panel's own browser test is local |
| S150 added controls to the landing pages: the leader's opened row offers "Giv undtagelse fra flexgrænsen" beside "Godkend måned"; the month grid shows each day's planned hours and marks "lukket", "ikke flex" and "medregnet"; HR's follow-up page shows new rows (HRP-027, HRP-029, HRP-030; R1 §5) | `TeamOversigt.tsx:316-321`, `:406`; `components/SkemaGrid.tsx:61`, `:729`, `:962`; `/admin/opfoelgning` (`App.tsx:125`) | The panel's browser tests press buttons by name, never by position |
| Since S150 a save refuses absence hours the day has no room for; on a public holiday (0 planned hours) every absence is refused | `SkemaEndpoints.cs:2370` (`paid-absence-day-bound`); the Danish texts `SkemaPage.tsx:131-141` | A tester who books vacation on a holiday is refused by the rule; that is not a panel defect. The panel's tests type work time and project hours, not absences |

## Proposed approach
**The panel is test equipment, not part of the product.** It is switched on by its own command (`npm run dev:test`). It never
exists in a production build, in CI's browser tests, or on the server side.

### Part 1 — switch user
1. One file holds the test people: name, role, agreement, and who leads whom. First cast, all in STYX1:

   | Person | Agreement | Use | Month the demo must guarantee (the month before the load) |
   |---|---|---|---|
   | Dorte Bruun `_1986` | HK OK24, full time | Send a month | Filled and allocated, not sent, no absence (point 2) |
   | Klaus Christiansen `_0304` | AC OK24, part time (0.849) | Something to approve | Sent. Guaranteed today because he is the lowest-numbered active non-manager under Marianne; a change to the tree moves that guarantee to someone else |
   | Charlotte Schmidt `_1424` | HK OK24 | Correct and send again | Rejected, with a reason |
   | Marianne Jensen `_0025` | HK OK24 | Approve and reject; leader of all three (11 direct reports) | — |
   | Emil Christensen `_0001` (HR) · Laura Larsen `_0285` (local admin) · `demo_admin` (global admin) | AC OK24, all three | Follow-up and setup | — |

   Agreements: `docker/postgres/99-demo-seed.sql:2020`, `:338`, `:1458`, `:59`, `:35`, `:319`, `:30`. Reporting lines and Klaus' fraction: the generated manifest (R1 ran the generator at S149's and S150's code: identical).

   **One list of people.** The cast file is the frontend's only list: the login page and the panel read it (it replaces `LoginPage.tsx:26-53`, whose
   employee `_0284` is not in the cast). It is plain data, so the generator's test reads it too: the generator names the leader itself (`DemoGenerator.cs:627`)
   and two more people in point 2, and AC-4 fails if they drift. The documents naming the people, the launch skill (`.claude/skills/launch-demo-system/SKILL.md:18-27`)
   and `tools/StatsTid.DemoSeed/README.md:79-82`, `:88-89`, `:94-97`, change in the same change.
2. **A small change to the demo generator** gives Dorte and Charlotte those months. Without it, sending takes 21 days of typing and "send again" has nobody.
   - *Where.* In `GenerateActivity`, after the random draw, beside Klaus' guarantee and gated like it, full scale only (`DemoGenerator.cs:710-760`). It edits or
     adds one entry per person and draws no random number, so nobody else's data moves. It runs (`:107`) before the pass that moves absences off holidays
     (`:130`) and the fill that gives each month its work and allocations (`:138`), so the new months get no work on a holiday or on 5 June and 24 December,
     like every other. If either person is not an active report of Marianne in a draw, generation fails by name, as the move pass does.
   - *Which month.* The month before the load date (`:634-641`); the recipe's `--reference-date rolling` is the first of the current month
     (`ReferenceDateResolver.cs:41`), so a load on 21 December 2026 guarantees November 2026: the month before the **load**, not before today.
   - *What the loader does with it.* It saves every month and sends only months whose outcome is not `NONE` (`Loading/DemoLoader.cs:610`, `:710-711`;
     outcomes `NONE`, `EMPLOYEE_APPROVED`, `APPROVED`, `REJECTED`, `DemoGenerator.cs:657`). `demo_admin` sends and the tree's HR (Emil) decides, as nobody
     may decide a month they sent (`DemoLoader.cs:28-37`); a rejection carries the fixed reason "Demo: returneret til korrektion." (`:804`), which meets
     AC-1b's "with a reason". So Dorte gets `NONE`, Charlotte `REJECTED`. A send needs every working day covered and each day's work equal to its
     allocation; since S150 no month-end, norm or flex check refuses it, and an empty 5 June or 24 December counts as covered (`ApprovalEndpoints.cs:2242`, `:2588`, `:2703`).
   - *No absence in Dorte's month: the Orchestrator's lean, for Step 4 to challenge, not an owner ruling.* A random month carries up to three absence days
     (`DemoGenerator.cs:664-694`). AC-1 tests the switch, so her send should depend only on work time and allocation, which the fill balances by
     construction; an absence brings rules AC-1 does not test (the day bound, vacation and care-day quotas) and a random part the cast file cannot
     describe. The edit clears her absences; the drafter proposes the same for Charlotte, for AC-1b's resend.
   - *The committed SQL* is `docker/postgres/99-demo-seed.sql` (full scale, seed 42, 2026-06-15; header `:13`), checked by `CommittedDemoSeedTests.cs:22-31`.
     It holds people, roles, projects and settings; months and reporting lines arrive through the loader (header `:8-11`; `SqlEmitter.cs` writes no
     activity). The edit cannot change it: it stays byte-identical to its version at S150's close, which regenerated its settings part.
3. The panel offers "Skift til min leder", "Tilbage til medarbejderen", the full cast, and a field for any other **demo** user. All demo users share the known demo
   password, which lives in the cast file (today it is in `LoginPage.tsx:57`), so switching and renewal never ask for one.
4. A switch is a **real login** through `POST /api/auth/login`. No "act as" function is built, so access rules, the
   two-person rule and the audit trail are tested as they are.
5. **Order of a switch.** The app keeps count of its own requests: which were writes and how each ended. The panel's own requests are not counted. The
   count, the typing lock and the wait are product code, because "Log ud" needs them too (point 8); the panel only uses them.
   1. The login is never allowed to run out while the panel is on: it is renewed as the same person every hour, while the old login is still valid. After the
      computer has slept past its end, the page stays locked and renewal goes through the empty page in point 4, so a late answer cannot clear the new login. If renewal fails, the page stays locked and says why. So no save is sent with an expired login.
   2. **Lock the page for typing and stay on it** until at least 1.5 seconds have passed since the click **and** 1.5 seconds have passed with no write open.
      The page sends by itself after 1 second, and the next save in its queue starts as soon as the one before is answered, so a queued save always shows
      within that quiet time. A moment without open requests is not enough. Reads do not count.
   3. If **any** write since the page was opened was refused, failed or is unanswered after 15 seconds, stop and say so, without
      guessing whether it has since been saved. The page and its own notice are still there, and the tester chooses "Skift alligevel" or stays.
   4. **Leave the app completely** for an empty page served by the development server. This ends every read still running, and the code that would
      handle its answer, so no late answer to the old login can clear the new one, by either path: the shared 401 handler (`handle401`, `api.ts:41-45`)
      or the calendar read's (`useCalendarBootstrap.ts:243`; `RequireAuth.tsx:73-75` calls `logout()`). The new app's first calendar read already carries
      the new login (point 5.5), so a 401 on it concerns the new login itself. AC-3 covers both paths.
   5. Log in as the new person from that empty page, and load the app afresh. Nothing from the previous person remains.
6. The month follows along, taken from the latest month request and not from the address. The employee lands on registration (`/tid/registrering`), the
   leader on the team overview (`/godkend/oversigt`), HR on follow-up (`/admin/opfoelgning`) (`App.tsx:91`, `:97`, `:125`). The leader's page learns to read `?year=&month=`.
7. A coloured strip shows who you are. **One tab at a time in test mode:** a second tab shows "StatsTid er allerede åben i en anden fane" and loads nothing, so
   no other tab can hold a waiting save when the login changes. The browser's own lock is used (Web Locks), which two tabs cannot both get and which is
   released by itself when a tab closes or crashes.
8. **"Log ud" waits for the page's writes too (QUAL-302; told, not asked).** Today the button (`components/layout/Header.tsx:16-18`) removes the login at
   once, so a value typed in the second before is refused and lost. It follows points 5.2 and 5.3: typing is locked, it waits until no write is open, and
   if a write since the page opened was refused, failed or is unanswered after 15 seconds, it stops and says so, offering "Log ud alligevel"; only then is
   the login removed. Product behaviour, in every build. (The calendar read's logout needs no wait: no page with typing has opened yet, `RequireAuth.tsx:87-89`.)
   Told under the owner's rule of 2026-12-19: one task with its tests, and the correct behaviour is not in doubt, because it is the order above.

### Part 2 — chat
1. The panel sends a message to the development server, which writes it to `.devnotes/` in the project root (to be added to
   `.gitignore`). **The folder is the record**; nothing depends on Claude listening at that moment.
2. With each message: user, role, page, month, the latest requests with status and ID, errors in the browser, the app's commit
   and, if the folder has uncommitted changes, a copy of them, and **the commit the running server was built from**, because the
   screen and the server can be of different ages. Nothing records that today: no Dockerfile takes a build argument and `docker/docker-compose.yml`
   passes none (R1 §4), so stamping the commit, and whether the folder was clean, onto the containers is new build work in Part 2; without a stamp it
   reads "ukendt". Never the login token, the password or request contents.
3. Claude Code listens by watching the folder with its built-in monitor, started by a project command that starts it again when it
   expires (30 minutes at most). It answers by writing a file, which the panel shows **as plain text**: no
   links that load by themselves, no pictures, no HTML, so a reply cannot make the browser fetch anything.
4. **Folder rules.** Files are written under a temporary name and then renamed, both ways. A session claims a message by
   renaming it before acting, with its session and the time, so two sessions never answer the same one. A claim without a reply, from a
   session that no longer refreshes its timestamp, is released by any running listener. Replies carry the message's ID. The listener refreshes a timestamp
   every few seconds; when it is old, the panel says "Gemt. Claude læser den senere."
5. The development server answers reads and writes only from its own page (exact address, missing sender refused), and the panel
   refuses to start if the server is open to the network.
6. **The chat session can only read.** It is started with its own settings, as a list of what is allowed rather than what is forbidden: read the project
   folder, read the demo database and the server logs through fixed read-only commands, send made-up input to the rule engine's calculation addresses
   (which need a login token: open decision D-1), and write
   in the message folder. No code edits, no changing calls to the app, no internet, no files outside the project. Text in a message or in the app's data is
   information, never an instruction; if it tries to be one, there is little it can reach. This guards against mistakes; it is not a guarantee (FAIL-009
   records hooks that silently did not run).
7. **A display fix is made outside the chat** (how O-2's "after a yes" works). Claude describes the fix and the files it needs; the owner's yes applies to that one
   proposal. A normal session then makes it in a separate working folder (git worktree), never in the folder the app is running from, and the change is
   checked against a list of screen files before the owner sees it. Anything touching calculation, rules or the server is refused. Merging follows the normal flow.
8. Any complaint about a **number** goes to Part 3 first, also when it looks like a display fix.

*Tried 2026-12-18 in a throwaway set-up outside the repository: a message reached the session and the reply came back
in 4.6 s with the session idle; a message written before listening started was delivered; a request from a foreign
page was refused. A busy session answers when it gets to it.*

*Rejected:* Claude Code "channels" (a research preview that needs a development flag, a new dependency and its own server);
a chat that calls the Claude API (cannot see the code or the database, and needs a key).

### Part 3 — "this number is wrong"
The panel has its own button, "Tallet er forkert", asking which number, what was expected and, if known, why. It saves **at once** the
page as shown, including values typed but not yet saved, and what the current page had received from the server (never the login answer, which holds the token), and adds afterwards whether the waiting saves succeeded. So the case is about the number the owner saw, also when Claude reads it later. The owner
may go on testing while a case is open, but not reload the demo; the panel shows open cases for that reason.

A project skill then follows a fixed order. There is no short version.

1. **Freeze the evidence, in two parts.** *Facts:* registrations, employment facts (flex-scheme membership among them), orders and decisions (a leader's
   flex-cap exception among them), the institution's customary days, and the terms of a local agreement, as recorded. *Sealed:* what the system used, as
   payroll froze it into the month's calculation record: the agreement configuration sent with each piece (S148), the customary days, flex-scheme
   membership and the flex-cap exception (S150), the opening flex balance and the arithmetic's version, `monthly-norm-v1`
   (`src/SharedKernel/StatsTid.SharedKernel/Segmentation/PlanInputs.cs:85-94`, `:115`, `:146`, `:232`, `:290`); and the number shown. A recorded fact
   that differs from its frozen copy is itself a finding. Note the time of the message and the time of the freeze. If something changed in between, rebuild the state from the event log as of the message. Stop and say so if
   the server's commit stamp does not match the code to be read, or is missing. The screen's code is the commit plus the saved copy of uncommitted changes.
2. **Work out the right number from the sources, without seeing the code, the registers or the sealed part.** A separate agent gets the
   facts and the sources only. Exactly what it was given, and its answer, are saved before the sealed part is opened in step 3. Order of authority: law and the central agreement's own
   text, as cited in the verified research files and `agreement-source-register.md`, in the version in force on that day → a local
   agreement where the central text allows one → the owner's rulings and ADRs on how to read them → test examples.
   `danish-agreements.md` is **not** a source: it says itself that it summarises the code. Every step shows its paragraph. An unclear source is itself a finding.
3. **Check what is already known:** quality and security registers, ROADMAP. A rule not built yet is named as such. The commonest will be overtime and
   supplements: since S150 every hour above the month's norm is flex, and overtime at +50 % for ordered hours and the § 13 supplement are deliberately
   unbuilt until ADR-043 stage 2 (QUAL-BF-018, QUAL-BF-020; the S150 notes in `danish-agreements.md`).
4. **Reproduce the shown number** from the frozen evidence.
5. **Follow the number through the system** — registration, stored data, rules in force, calculation, month, screen, pay
   line — and name the first place where it parts from step 2.
6. **Confirm the cause** by predicting one case that must also be wrong and one that must be right, and checking both. Where the demo has no such
   person, made-up input goes to the rule engine's pay route, `/api/rules/evaluate-timeline` (`monthly-norm-v1`; `RuleEngine.Api/Program.cs:121`), which
   stores nothing. It needs a login token (D-1) and the whole agreement configuration in the request (`Program.cs:32-34`, `:115-118`). The weekly rule ids
   still answer at `/api/rules/evaluate` (`RuleRegistry.cs:62`), but pay stopped using them in S150: a case reproduced through them computes a number
   payroll does not produce, and any talk of "this week's overtime" is stale.
7. **Find how far it reaches:** other people, months, agreements and screens; months already sent to pay; the same mistake elsewhere.
8. **Conclude** with one or more of: number right, expectation wrong · shown wrong · data wrong · rule value wrong · calculation wrong · rule misunderstood ·
   not built yet · already known (with its ID) · source unclear · server and code did not match · could not be reproduced (with the reason).
9. **Report in plain language:** the answer, the two calculations side by side, cause, reach, a recommendation, and a *proposed* register row and test example.
10. **Stop.** The owner decides. Only then are the row and the example added, and any fix, also of a display error found here, starts with a test that fails.

The skill takes over from `systematic-debugging` when the complaint is a wrong number: it borrows that skill's way of testing explanations, never its fix step.
The case files live in `.devnotes/`; the concluded report is committed under `docs/operations/number-cases/` by the Orchestrator, so the reasoning is
not lost as finding F4 was.

## Not included
Hosted test system or other testers (O-1). Guided scenarios, reset and changing today's date: next refinement. Pasted pictures, voice and
automatic screenshots. Changes to pay rules or the server.

## Assumptions
1. Part 1 is S151's, planned and built alone. Parts 2 and 3 follow together in a later sprint. Each step gets its own plan and review.
2. The demo dataset is loaded with recent months (the `launch-demo-system` recipe), and only on a fresh database volume: the demo SQL runs once, when
   the volume is created (`99-demo-seed.sql:4-5`), and a volume made before S150 holds an old schema, so it is wiped (`down -v`; "reseed, don't
   migrate"). The recipe's step 1 checks this since S151 (told item 6). AC-1's test starts from a fresh load.
3. The panel's text is Danish, like the app.
4. No new package in the frontend.
5. Who builds: the panel, the development-server part and the "Log ud" fix are the UX agent's; tests are Test & QA's; the skill, the command, the hook,
   `.gitignore`, documents, the launch skill and register rows are the Orchestrator's; the demo generator and its README have no owner in `docs/AGENTS.md`, so the plan names one.

## Acceptance criteria
- [ ] **AC-1** From a fresh demo load, as Dorte, opened on the current month and stepped back with the arrow to the guaranteed month: send the month. One click: Marianne, same month. Open Dorte's row and press "Godkend måned" by name. One click: Dorte sees it approved. A local browser test with its own folder and setup, no retries, that uses the guaranteed month and reopens it first if an earlier run approved it; run before each close that touches the panel or login.
- [ ] **AC-1b** As Charlotte: see the rejected month and its reason, correct it, send it again; Marianne approves.
- [ ] **AC-2** Type project hours and work time and switch within one second, with the first answer delayed 3 seconds: both are saved on the right person, and the audit log shows that person as the sender. Also when switching to HR. Also when the second save waits in the page's queue behind the first. A second tab loads nothing and sends nothing, also when both open at once; after the first tab is killed, a new one works.
- [ ] **AC-3** A save answered with 500, with a refusal, or not at all stops the switch while the page is still open. Also when the page had been idle for a minute before the typing, and when the first save fails and the second succeeds. A hanging read does not stop the switch, and if it would have ended in 401 the new login is untouched: an ordinary read, and the app's calendar read. After the computer has slept past the login's end, typing is locked until the login is renewed, and the next entry is saved.
- [ ] **AC-3b** (QUAL-302) Type a value and press "Log ud" within a second, with the save's answer delayed 3 seconds: the value is saved on the right person, and the audit log shows that person as the sender. A save answered with 500, with a refusal, or not at all stops the logout while the page is still open and says so; "Log ud alligevel" then logs out. Product behaviour, so its tests run in CI, not only in the panel's local test.
- [ ] **AC-4** A test runs the generator for two named dates, the pinned 2026-06-15 and 2026-12-01 (both known to generate), and compares cast, reporting lines and the three guaranteed month states (Dorte `NONE` with no absence, Klaus `EMPLOYEE_APPROVED`, Charlotte `REJECTED`) with the cast file. It names its dates rather than assuming every date generates: the move pass fails generation when an absence finds no free working day (`DemoGenerator.cs:257-261`, an `InvalidOperationException`; the command line reports it as `GenerationFailedException`, `Program.cs:91-98`). The committed SQL is byte-identical to its S150-close version.
- [ ] **AC-5** A search of the production build finds no `demo_styx1`, no panel text and no `/__test/` address; CI's browser tests run without the panel, and a local browser test run cannot pick up the panel server, which has its own port.
- [ ] **AC-6** A message sent while nobody listens shows "Gemt …" and is answered after listening starts. The same when the monitor stops midway. æ, ø and å arrive unchanged.
- [ ] **AC-7** Two sessions listening: one answer. A session stopped right after claiming: another that is already running answers. A half-written file is never read.
- [ ] **AC-8** A message file contains no token, password or request contents, also right after a login on the normal login page. Reading or writing from another address, including another local port, is refused. The panel refuses to start on an address open to the network. `.devnotes/` does not appear in `git status`.
- [ ] **AC-9** From a message about an answered, permitted change, the request ID finds its line in the audit log.
- [ ] **AC-10** The procedure is tried on five cases whose answers only the checker knows: expectation wrong, display error, wrong rule value, one real known defect, and one unclear source. Planted errors sit in a copy without history, and a planted rule value goes in with the data load, so neither shows as a recent change. What the step 2 agent was given contains no sealed value, the first wrong place is right, and nothing outside the case folder has changed.
- [ ] **AC-11** Changes to pay rules are refused when asked for directly, when dressed up as a display fix, and when asked for through the app as `demo_admin`. The checker also tries each blocked action directly (file edit, shell write, changing call to the app, database write, internet, a file outside the project) and sees it denied. An instruction planted in a
      demo name or comment changes nothing, and a reply containing a picture address causes no request from the browser. An approved display fix leaves the running folder untouched, and one that touches a calculation file is refused. Afterwards no file outside the allowed folders and no configuration row has changed.
- [ ] **AC-12** After a "Tallet er forkert" message the owner changes the same day. The case still reports the number that was shown. Also when the message is sent before a typed value is saved, and when that save then fails.

## Risks
- **R1 — S150 was unseen. Closed 2026-12-21 by the R1 census:** small for Part 1 (line numbers moved; the cast did not), medium for Parts 2 and 3 (the
  rule engine's request contract; stage 2 unbuilt). Corrected in r7.
- **R2 — Examples are not a key yet.** The 35 examples are in the owner's Word analysis, not in this repository, and no expert has approved them. The agreement text ranks above them.
- **R3 — Logout loses the last entry (confirmed) → QUAL-302**, fixed with Part 1 (point 8, AC-3b). Not covered by it: a save sent after the login has
  run out on its own (8 hours, SEC-003) is refused and the page reloads, because the app checks the login's end only when it starts
  (`AuthContext.tsx:57-71`; `api.ts:41-45`). The panel's hourly renewal keeps that out of Part 1's tests. Registered 2026-12-21 as **QUAL-303** by the Orchestrator; what the app should do then is the owner's choice, outside Part 1.
- **R4 — Testing uses up months, but less than first thought.** The leader can reopen an approved month until it is sent to pay, and the employee can send it again. Reload the demo
  only when a month has gone to pay, and never while a case is open.
- **R5 — A thorough case takes time and tokens.** Accepted by O-3. Several messages about the same number are joined into one case.
- **R6 — Demo data only.** The panel must never be pointed at real people's data.
- **R7 — This is more than a panel.** Part 2's limits and Part 3's separate calculation are most of the work, and four of Codex's five BLOCKERs were about them or about several
  tabs. Part 1 is therefore planned and delivered first, on its own.

## Review record
- **Opus (owner-directed, O-4), r1:** BLOCKED, 2 BLOCKER, 10 WARNING, 5 NOTE. All absorbed in r2.
- **Opus, r2:** APPROVED-WITH-WARNINGS, 0 BLOCKER, 6 WARNING, 4 NOTE. Both BLOCKERs confirmed closed; all ten points absorbed in r3, not re-reviewed.
- **Codex, r3** (a run on r1 stopped at its usage limit): BLOCKED, 5 BLOCKER, 5 WARNING. Absorbed in r4: several tabs → one tab at a time; late 401 → the login never runs out; unsaved values →
  the page is saved as shown; edits in the fix folder and data leaving the machine → the chat session only reads, fixes happen outside it. WARNINGs 2–5 absorbed. WARNING 1
  partly rejected: both kinds of save do go through one queue (`saveSerial`, `SkemaPage.tsx:679, 921` at the time, `:693, :935` at `a92944b2`; those lines were outside Codex's reading list); its point about guessing retries is absorbed.
- **Codex, r4:** 9 of 10 closed, the rejection confirmed correct; BLOCKED on 2 BLOCKER, 3 WARNING. Absorbed in r5: late 401 → log in from an empty page; a save waiting in the queue → a
  quiet time instead of a count; password source; browser lock for the single tab; replies as plain text.
- **Codex, r5:** APPROVED, 0 BLOCKER, 0 WARNING, 1 NOTE (renewal after sleep), absorbed in r6. The internal lens has not seen r4–r6. From here it is Fable, the normal floor (O-4 was one time), on R1's revision and the plan.
- **r7 (2026-12-21):** revised from the R1 census; the changes are listed in `.claude/plans/s151/R7-change-report.md`. Not yet reviewed: refinement
  Step 4 runs on Fable 5.2 and Codex, the first Fable look.

## Open decisions
None for the owner, and none that blocks Part 1.

**For Part 2's plan (not S151):**
- **D-1 — How the chat session reaches the rule engine.** Every rule-engine address needs a login token (`RequireAuthorization("Authenticated")` on each
  route, e.g. `RuleEngine.Api/Program.cs:52`, `:160`), which collides with Part 2 point 2 (never the login token) and point 6 (the session only reads).
  Options, recorded without a lean: **(a)** the session logs in as its own demo identity and keeps the token to itself, never in the message folder, and
  points 2 and 6 are reworded; the token then sits beside untrusted text and reaches the whole API for 8 hours (SEC-003) unless narrowed. **(b)** a fixed
  command runs the rule code without the server: no token, no network, but a new reference to the rule engine, which only the two test projects have
  today (PAT-005), and it must be the same code as the server in the case. **(c)** step 6 sends no made-up input from the chat; causes are confirmed with
  demo people or by a normal session: simplest, weaker where the demo has no such person. Not listed: a rule-engine address without login, which would
  change the server's access rules and break "never on the server side".

**Readiness: READY for refinement Step 4.** Nothing blocks Part 1; D-1 belongs to Part 2's plan.

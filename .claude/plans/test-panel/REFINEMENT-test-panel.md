# REFINEMENT — the test panel: switch user, chat with Claude, investigate a wrong number

> **STATUS: r6 (2026-12-18) — reviewed; waiting for S150.** Written against `5b557e1e` (S149 close). S150 is in progress on another machine and
> not pushed, so overlap with S150 is NOT checked (R1). No code is written. Two Opus and three Codex reviews are absorbed; the record is at the end.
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

## What exists today (checked in the code)
| Fact | Where | Consequence |
|---|---|---|
| The login page lists five test people and fills in the form; it does not log in | `frontend/src/pages/LoginPage.tsx` | Extend the idea; the list moves to one shared file |
| The suggested employee `demo_styx1_0284` reports to `demo_styx1_0001`, not to the suggested leader `demo_styx1_0025` | the generated manifest, `reportingEdges` | The owner's own example fails with today's pair |
| The recent-month demo load deals out months anew each time. Only one of the leader's people is guaranteed a sent month | `DemoGenerator.cs:612-634` (`CurateDemoPersonas`) | Nobody is guaranteed a rejected or a filled, unsent month |
| The demo manifest is ignored by git | `.gitignore:51` | A CI test must run the generator, not read that file |
| The month grid saves 1 second after typing; saves are queued and sent one at a time; each uses the login stored when it is sent | `SkemaPage.tsx:566-588, 1043-1055, 1089-1119`; `api.ts` `getToken()` | "No open request" can be true for a moment while a save is still waiting |
| A save that fails after its page is closed is lost without a trace | QUAL-242 (registered) | Wait for saves **before** leaving the page |
| HR may save on behalf of an employee | `SkemaEndpoints.cs`, save route | A late save sent after a switch to HR would be accepted, under HR's name |
| `logout()` removes the login before the page sends its last changes | `AuthContext.tsx` | **Confirmed 2026-12-18:** a number typed within a second of "Log ud" is refused (401) and lost. Trial against the real `App` in a copy outside the repository; changing page inside the app saved correctly |
| The login is shared by all tabs in the browser | `localStorage`, key `statstid_token` | Two tabs cannot be two people, and a waiting save in one tab goes out under the login set in the other |
| An answer of 401 clears the login and reloads the page, whichever login the request was sent with | `api.ts:41-45` | A late answer to an old login can remove a new one |
| Each answer from the server carries `X-Correlation-Id`, and the service logs print it. The audit log has a row only for some requests, mainly changes | `CorrelationIdMiddleware.cs`; `Program.cs:48` | A message can point at the exact request, but not always at an audit row |
| `/tid/registrering` reads `?year=&month=` when it opens, and the arrows do not update the address; the leader's page has no such address | `SkemaPage.tsx:306-322, 1126-1145`; `TeamOversigt.tsx:432` | The month must be taken from the latest month request |
| CI runs the browser tests against the development server, without demo people | `frontend/playwright.config.ts` | "Only in development" is not enough, and the panel's own browser test is local |

## Proposed approach
**The panel is test equipment, not part of the product.** It is switched on by its own command (`npm run dev:test`). It never
exists in a production build, in CI's browser tests, or on the server side.

### Part 1 — switch user
1. One file holds the test people: name, role, agreement, and who leads whom. First cast, all in STYX1:

   | Person | Use | Month the demo must guarantee (the month before the load) |
   |---|---|---|
   | Dorte Bruun `_1986` (HK, full time) | Send a month | Filled and allocated, not sent |
   | Klaus Christiansen `_0304` (AC, part time) | Something to approve | Sent (guaranteed today) |
   | Charlotte Schmidt `_1424` (HK) | Correct and send again | Rejected, with a reason |
   | Marianne Jensen `_0025` (leader of all three) | Approve and reject | — |
   | Emil Christensen `_0001` (HR) · Laura Larsen `_0285` (local admin) · `demo_admin` (global admin) | Follow-up and setup | — |

2. **A small change to the demo generator** gives Dorte and Charlotte those months, in the same way Klaus' is guaranteed
   today (an edit after the random draw, full scale only). Without it, sending takes 21 days of typing and "send again" has nobody.
   The committed SQL file must stay byte-identical. Done after S150 is pushed, because S150 may touch the generator.
3. The panel offers "Skift til min leder", "Tilbage til medarbejderen", the full cast, and a field for any other **demo** user. All demo users share the known demo
   password, which lives in the cast file (today it is in `LoginPage.tsx`), so switching and renewal never ask for one.
4. A switch is a **real login** through `POST /api/auth/login`. No "act as" function is built, so access rules, the
   two-person rule and the audit trail are tested as they are.
5. **Order of a switch.** The panel counts the app's requests itself (not its own), and knows which were writes and how each ended.
   1. The login is never allowed to run out while the panel is on: it is renewed as the same person every hour, while the old login is still valid. After the
      computer has slept past its end, the page stays locked and renewal goes through the empty page in point 4, so a late answer cannot clear the new login. If renewal fails, the page stays locked and says why. So no save is sent with an expired login.
   2. **Lock the page for typing and stay on it** until at least 1.5 seconds have passed since the click **and** 1.5 seconds have passed with no write open.
      The page sends by itself after 1 second, and the next save in its queue starts as soon as the one before is answered, so a queued save always shows
      within that quiet time. A moment without open requests is not enough. Reads do not count.
   3. If **any** write since the page was opened was refused, failed or is unanswered after 15 seconds, stop and say so, without
      guessing whether it has since been saved. The page and its own notice are still there, and the tester chooses "Skift alligevel" or stays.
   4. **Leave the app completely** for an empty page served by the development server. This ends every read still running, so no late answer to the
      old login can clear the new one (`handle401`).
   5. Log in as the new person from that empty page, and load the app afresh. Nothing from the previous person remains.
6. The month follows along, taken from the latest month request and not from the address. The employee lands on registration, the
   leader on the team overview, HR on follow-up. The leader's page learns to read `?year=&month=`.
7. A coloured strip shows who you are. **One tab at a time in test mode:** a second tab shows "StatsTid er allerede åben i en anden fane" and loads nothing, so
   no other tab can hold a waiting save when the login changes. The browser's own lock is used (Web Locks), which two tabs cannot both get and which is
   released by itself when a tab closes or crashes.

### Part 2 — chat
1. The panel sends a message to the development server, which writes it to `.devnotes/` in the project root (to be added to
   `.gitignore`). **The folder is the record**; nothing depends on Claude listening at that moment.
2. With each message: user, role, page, month, the latest requests with status and ID, errors in the browser, the app's commit
   and, if the folder has uncommitted changes, a copy of them, and **the commit the running server was built from**, because the
   screen and the server can be of different ages. The commit, and whether the folder was clean, is stamped on the containers when they are
   built; without a stamp it reads "ukendt". Never the login token, the password or request contents.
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
   folder, read the demo database and the server logs through fixed read-only commands, send made-up input to the rule engine's calculation addresses, and write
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

1. **Freeze the evidence, in two parts.** *Facts:* registrations, employment facts, orders and decisions, and the terms of a local agreement. *Sealed:* the
   rule values the system uses, and the number shown. Note the time of the message and the time of the freeze. If something changed in between, rebuild the state from the event log as of the message. Stop and say so if
   the server's commit stamp does not match the code to be read, or is missing. The screen's code is the commit plus the saved copy of uncommitted changes.
2. **Work out the right number from the sources, without seeing the code, the registers or the sealed part.** A separate agent gets the
   facts and the sources only. Exactly what it was given, and its answer, are saved before the sealed part is opened in step 3. Order of authority: law and the central agreement's own
   text, as cited in the verified research files and `agreement-source-register.md`, in the version in force on that day → a local
   agreement where the central text allows one → the owner's rulings and ADRs on how to read them → test examples.
   `danish-agreements.md` is **not** a source: it says itself that it summarises the code. Every step shows its paragraph. An unclear source is itself a finding.
3. **Check what is already known:** quality and security registers, ROADMAP. A rule not built yet is named as such.
4. **Reproduce the shown number** from the frozen evidence.
5. **Follow the number through the system** — registration, stored data, rules in force, calculation, month, screen, pay
   line — and name the first place where it parts from step 2.
6. **Confirm the cause** by predicting one case that must also be wrong and one that must be right, and checking both. Where the demo has no such
   person, made-up input goes to the rule engine's calculation addresses (`/api/rules/evaluate` and its siblings), which store nothing.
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
automatic screenshots. Changes to pay rules or the server. Fixing logout (R3).

## Assumptions
1. After S150 is pushed, in two steps: Part 1 alone, then Parts 2 and 3 together. Each step gets its own plan and review.
2. The demo dataset is loaded with recent months (the `launch-demo-system` recipe).
3. The panel's text is Danish, like the app.
4. No new package in the frontend.
5. Who builds: the panel and the development-server part are the UX agent's; tests are Test & QA's; the skill, the command, the hook,
   `.gitignore`, documents and register rows are the Orchestrator's; the demo generator has no owner in `docs/AGENTS.md`, so the plan names one.

## Acceptance criteria
- [ ] **AC-1** As Dorte, opened on the current month and stepped back with the arrow to the guaranteed month: send the month. One click: Marianne, same month. Approve. One click: Dorte sees it approved. A local browser test with its own folder and setup, no retries, that uses the guaranteed month and reopens it first if an earlier run approved it; run before each close that touches the panel or login.
- [ ] **AC-1b** As Charlotte: see the rejected month and its reason, correct it, send it again; Marianne approves.
- [ ] **AC-2** Type project hours and work time and switch within one second, with the first answer delayed 3 seconds: both are saved on the right person, and the audit log shows that person as the sender. Also when switching to HR. Also when the second save waits in the page's queue behind the first. A second tab loads nothing and sends nothing, also when both open at once; after the first tab is killed, a new one works.
- [ ] **AC-3** A save answered with 500, with a refusal, or not at all stops the switch while the page is still open. Also when the page had been idle for a minute before the typing, and when the first save fails and the second succeeds. A hanging read does not stop the switch, and if it would have ended in 401 the new login is untouched. After the computer has slept past the login's end, typing is locked until the login is renewed, and the next entry is saved.
- [ ] **AC-4** A test runs the generator for the fixed date and for a recent date and compares cast, reporting lines and the three guaranteed month states with the cast file. The committed SQL is unchanged.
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
- **R1 — S150 is unseen.** It changes norm and flex, so numbers, the demo generator and perhaps `SkemaPage.tsx` move. Check again when it is pushed, before planning.
- **R2 — Examples are not a key yet.** The 35 examples are in the owner's Word analysis, not in this repository, and no expert has approved them. The agreement text ranks above them.
- **R3 — Logout loses the last entry (confirmed).** A product defect related to QUAL-242, not panel work. It needs its own register row and fix; the row waits
  until S150 is pushed, because the register changes there too. The expired-login path (`handle401`) belongs in the same look.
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
  partly rejected: both kinds of save do go through one queue (`saveSerial`, `SkemaPage.tsx:679, 921`; those lines were outside Codex's reading list); its point about guessing retries is absorbed.
- **Codex, r4:** 9 of 10 closed, the rejection confirmed correct; BLOCKED on 2 BLOCKER, 3 WARNING. Absorbed in r5: late 401 → log in from an empty page; a save waiting in the queue → a
  quiet time instead of a count; password source; browser lock for the single tab; replies as plain text.
- **Codex, r5:** APPROVED, 0 BLOCKER, 0 WARNING, 1 NOTE (renewal after sleep), absorbed in r6. The internal lens has not seen r4–r6. From here it is Fable, the normal floor (O-4 was one time), on R1's revision and the plan.

## Open decisions
None for the owner.

**Readiness: READY for planning Part 1 once S150 is pushed and R1 is checked.**

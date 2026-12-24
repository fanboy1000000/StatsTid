# S155, Step 0b cycle 2: rulings (Orchestrator, 2026-12-24)

Both APPROVED-WITH-WARNINGS (Codex 0/1/0, Fable 0/1/3). **The plan is approved as draft 2 with these; they win over its text.** Building starts.

1. **Project hours without clock time (Codex).** 15507-T gets a test of its own, outside the engine comparison: a weekday with norm 7.40, project hours 6.00
   and no clock time counts -7.40. Deliberate error M37: the project-hour read left out.
2. **Typed row builders (Fable).** They belong to the Orchestrator's regeneration commit alone. 15508-T and 15510-T start from that commit and do not
   edit the builders. 15508-T therefore starts in W2, not W1.
3. **15511 does not round (Fable).** Rounding lives in `DayDifference.cs`. One new unit case: a day of 7.4049 hours gives the same flex as before.
4. **15511 goes on CI-1's branch** too, so that the flex and pay tests run on it before anything builds on it.
5. **ADR-033, line 136:** the note says that the payout request and the waiver now refuse one's own record, and that the line's re-examination is done.
6. The planner's readings are accepted: per-day employment lookups at most as many as at `c50530d1`; the upper limit of 24 hours unchanged; an unknown
   `mode` on the reversal is judged after access.
7. **Two more RED groups in CI-1** (15504-T): one's own draft month for a leader and for HR without access (409 expected, 403 today), and a departed person's own
   approved month (another sentence today). Both follow from K2.
8. **K4, a switched-off person on the two agreement doors** (15503-T). Their access check answers 403 "Target employee not found" before anything else, and the person cannot
   log in. That stays: no code for another sentence. The two cases become GUARD with today's text. The departed sentence holds for everyone the check lets through.
9. **15511's review** (Fable, APPROVED): 15507 names the arguments of `DayFlex.ForDay`, never passes a cap for a day off the scheme, and compares a day that has
   a cap, a credit and a reduction at once.
10. **More RED in CI-1** (15507-T): a month wholly off the scheme (null expected, a number today) and the extra cases pinning K6's sentences are accepted as listed in `reports/15507-T.md`.
11. **Due at the merge of 15504**, beside the plan's list: `docs/SECURITY.md:128-133`, ADR-034 lines 45 and 91, ADR-027 line 182 and SEC-062's "no case" row say "Employee arm" where it is now "one's own month, in every role".
12. **15503's review** (Fable, APPROVED): the service's own check also refuses a reversal without an end date (`SettlementReversalService.cs:162-173`), and the decision door's body row gets a `MODREGNING` case. Made with Codex's findings.
13. **15506's review** (Fable): on a save for somebody else the project list is read for the organisation the access check admitted; tests added for whose organisation counts.
    CI-0 is run once more with a throwaway commit that answers 418 in place of 422, so that a test asserting only "422" cannot hide the new refusal.
14. **K4 and unreadable bodies** (Codex's BLOCKER on 15503; Fable's fourth NOTE). The order access, own settlement, body, headers is about what the handler judges. A body the framework
    cannot read (broken JSON, a missing required member, a wrong type) gets the framework's 400 before any handler, after login and the role policy, as on every route.
    It reads nothing, writes nothing and says nothing about a person or a settlement, so no access rule rests on it. K4 gets this exception; reading bodies by hand on five doors would be a pattern of its own for no gain. `docs/SECURITY.md` says it at the merge.
15. **A-5's limit for employment records is 256**, not 255: measured on the code before 15507 (the run on `37d7c765`), where 255 came from reading. The rule is unchanged: no more than today.
16. **15504's tests** (Codex): an export that lands while the reopening waits, on both paths, and the two warnings. **15502's tests** (Fable): the new overtime text, and a middle manager's approver removed.
17. **CI-1 is the merged wave**, not the RED tests alone. Every RED test was seen red for its stated reason on the private database (15503-T, 15504-T, 15507-T; 15501-T and 15502-T beside the merge),
    and the code is reviewed. A cloud run of tests that must fail would add nothing. 15505 is reviewed with 15502 and merges with it. Merge order: 15506, 15511, 15501, 15503, 15504, 15502.
    Deliberate errors run on the merged code, one from each task per round: their tests are disjoint.
18. **15501's evidence column** (Fable): M4 is caught by the small host and on the database; M7 and M8 on the database only.
19. **15507, a month that changes while a leader's page is read** (both lenses). The periods are read once before the hours and once after; for a leader, a month whose period or version differs between the two is
    withheld like an unsent one. That covers a reopening, a sending and a reopening with a new sending. The employee and HR are not affected.
20. **15507, 0.01 against Skema** (both lenses). Accepted: it needs an absence whose decimals end exactly on half a cent (3.125), never touches pay, and clock times cannot cause it. K6's rounding stands;
    `docs/FRONTEND.md` says it at the merge. No code in two rounding orders for it.
21. **15507's tests:** clock time on a day without a known norm (A-4); HR reading a switched-off person's unsent month; a rejected month with a blank day; a month reopened, and one sent, in the middle of the read;
    and A-5 counts the request's database commands, so a read per day by any route shows. M21's figure in the docstrings is -8.00.
22. **15508, the button that is off says why** (Fable). Both reason fields are marked as required, visibly and to a screen reader, with the hint "En begrundelse er påkrævet." tied to the field.
    HR's row shows the server's own sentence on a 400, as Teamoversigt does. The time zone helper gets a test. The silent cut at 1000 characters is accepted for now and goes to the backlog.
23. **15509, the old test R3/B1** (`SkemaPage.test.tsx:938`) expected hours on a deactivated project to have no row and to count as hidden. K1 says the opposite; the expectation is changed to K1. The sums it guards are unchanged.
24. **15509's two deviations are accepted:** a round waits while a row change runs, since that action reads the month itself; and a month answer that comes after 15 seconds is dropped whole (K7 says "may").
25. **15509 after cycle 1 (both lenses BLOCKED).** Fixed now, each with a test seen red first. The aim: no typed hour is lost in silence, and no old figure stands as if it were right.
    a. **"Læs måneden igen" and "Prøv igen"** (every button that reads the month again) send what is typed and waiting before they read, as a change of month does. Hours and clock times.
    b. **A save left over from an earlier visit** starts a round when it settles, like any other save. The `shortcut(QUAL-330)` goes.
    c. **A withdrawal's read** starts an owed round when it ends.
    d. **Two dropped saves in one notice:** if either may have been stored, the notice says so (never "ikke gemt" for it). Both orders.
    e. **Every refused save names its cells** (quota, full day, day cap too), and "sat tilbage" is said only of cells that show the stored value again. The rule's own sentence stays; its fixed "Registreringen blev derfor sat tilbage" goes.
    f. **`skema_project_unknown`** joins `DANISH_SAVE_REFUSALS`: the server's sentence is shown (K1).
    g. **A sending refused for blank days** whose read is retired or overtaken says that the month was not sent, and why.
    h. **Keyboard focus** goes to a named place when either new button's message disappears.
    i. **A save that waits to be sent again** while a round is owed: the page says the figures may be old (K7's first sentence).
    j. **After leaving the page** no new read is started and no timer is left.
    k. **The day panel and closed projects:** the server serves only active chosen projects, so this needs a project closed after the month was read; f covers it. No filter, unless a case is shown with the server's real answers.
    Not now: `SkemaPage.tsx`'s size (the round as a hook of its own), the "medregnet" marks, the button's size in a browser (QUAL-BF-025's pass). To the backlog.
26. **15509 after cycle 2 (Codex BLOCKED, Fable APPROVED-WITH-WARNINGS).** Fixed now, tests first:
    a. **"Prøv igen" on the figures** never starts a round by itself: it marks one as owed and uses the same gate as every save, which counts an earlier visit's saves too. While a save is out, the line stays.
    b. **A refusal's message lets go of a cell** when a later save of that cell is stored, one at a time; with no cell left it goes. The same for rule alerts, the save message and the month notice.
    c. **At a change of month** a rule alert becomes a notice of its own month, as the save message does. At a change of person nothing stays.
    d. **No timer after leaving** covers the read of single cells too, and its counter is put back whatever happens.
    e. **Focus moves to the month title** only when the button that disappeared had it. A person working in the grid is not moved.
    f. **"Sat tilbage" for clock times** leaves out a day whose stored value is unknown, as for hours.
    `frontend/src/lib/pageSaves.ts` is accepted in 15509's files.
27. **15509, a second refusal of the same kind** joins the first in the same message: the newest reason, and every cell of both that is not stored since. The two tests in `497fb963` stand.
28. **15509 after cycle 3 (both lenses APPROVED-WITH-WARNINGS).** The last batch, tests first:
    a. **Leaving the page ends the read of a cell at once:** the cell counts as unknown and its save as answered, so a later visit's rounds are not held.
    b. **A round held back by a save from an earlier visit** says that the figures may be old, as for one's own waiting save.
    c. **"Uvist" belongs to the cell.** A joined message keeps what is known of each cell: a definite refusal stays "Ikke gemt" beside an uncertain one, and when the uncertain cell is stored the rest is no longer uncertain. The reason shown is that of the cells left. This narrows 25d; never "ikke gemt" for a cell that may have been stored.
    d. **A rule refusal of another month** than the alert on screen moves the first to its month's notice instead of dropping it.
    Accepted as they are, for the backlog: `confirmSaved` clears by day; the unproven notes on send order and on focus when a button is removed (QUAL-BF-025's browser pass).
29. **28a is narrowed** (and with it 25j and 26d): when "Godkend måned" waits for the read of a cell as the page is left, that read goes on, within its own limit of 15 seconds, and the month is sent if the answer allows it
    (the older test in `SkemaPage.clockReads.test.tsx` stands). With no sending waiting, leaving ends the read at once. In both cases the save counts as answered in the end, so no later round is held.
    The sentence "Det er uvist, om nogle af ændringerne blev gemt" is accepted.
30. **15509 after cycle 4 (both lenses, the same warning).** When a value may have been stored and the same value is sent again and refused or fails, the cell stays "uvist", with the newest reason. Only a stored save of the cell
    or a read of it settles that. Another value for the cell is a new word: "Ikke gemt" is true of it. Live message and month notice alike. The leave listener is removed when its read ends.
31. **Step 7a, cycle 1, Codex on the pages.** (a) BLOCKER met: every button that reads the month again uses the 15-second limit, "Prøv igen" after a month that kept changing and after a failed load too. If there is no month on
    screen when the limit passes, the page says so and offers the button again; it is never left empty or locked. (b) ADR-033 item 7(e) names the S155 ruling. (c) Not changed: "Sat tilbage" tells what happened when the save was
    refused, and stays true when the person types a new value.
32. **Step 7a, cycle 2** (Codex BLOCKED on the pages, Fable APPROVED-WITH-WARNINGS). (a) The page's own single retry after another month was answered has the 15-second limit too. (b) A month's notice is uncertain when any of its cells
    is. Both one line, made by the Orchestrator after `9d1d90c4` was seen red. (c) Accepted: "uvist" may stay longer than needed (QUAL-BF-029). It errs to the careful side, is dismissed by a click and never says that stored hours are missing.

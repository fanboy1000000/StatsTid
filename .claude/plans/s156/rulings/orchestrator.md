# S156: the Orchestrator's rulings

1. `GET /api/config/constraints` gets the 11 missing central values. They are the content of public agreements, nine of them are already open to every logged-in person, and the page is made for local administrators.
2. The single rounding sits inside the accrual method, as its last step, so the screen, the booking limit and the settlement cannot differ.
3. TASK-15604 also refuses a blank time type, agreement or version on a payroll code: a few lines beside the check that exists, and a blank key can never match.

## After Step 4, cycle 1 (Codex BLOCKED 3/8/2, Fable APPROVED-WITH-WARNINGS 0/5/8)

**The person drawer**

4. A field that could not be read is locked and is never sent. Checked in today's code: an unrelated save does not delete it, because the empty field equals its empty start value; but HR can type over a value they never saw. The test looks at what is sent, not only at the page.
5. A version from somebody else's change is never adopted, the child's-sick-day 409 included (`useEditPerson.ts:459-470` does it today). The answer is "ændret af en anden", and the drawer must be opened again.
6. The opening's number covers saves as well as reads: a save that ends after its drawer was closed or replaced closes nothing and writes no error in the new one. It still refreshes the lists, and a message names the person it was about.
7. The placement answers which steps were stored (unit, made leader, no longer leader). Messages name exactly those, so "ikke placeret" is never said of someone who was placed. A retry sends only what is not stored.

**Vacation**

8. C-5: a person hired 1 July 2025 has 0 særlige feriedage on every screen until 1 May 2026, and 2.52 from then.
9. Expected numbers in tests are literals worked out by hand. A helper that calls the method under test proves only the wiring and says so.
10. The part-time parameter is removed (always 1 in production, ADR-031). The rule engine's forwarder is removed too if it has no production caller. A missing hire date still means a full year.
11. Rounding is to-even, as the settlement has it. Fable's case (hired 26 February, 4.24) becomes a test row.
12. Scaling by the quota is a default for a case no agreement has today. It is written as that, not as law, and told to the owner.
13. The claim that bookings are the same under all three answers holds for vacation and særlige feriedage only. For any other type set to monthly earning, the limit is what is earned on the day; no agreement has one.
14. The tile subtracts all vacation registered in the vacation year, next summer's too, so a minus does not mean advance vacation. The calculation stays; the label says what it is: "Optjent til i dag minus al registreret ferie". The claim about the minus goes out of the draft.
15. New settlement criteria: earned 2.22 and used 5 gives a debt of 2.78 for review and no payout; a termination under an IMMEDIATE setting; a leaver at year end; an ordinary full year.
16. C-10 names the new fingerprints, and a pasted copy must turn it red. The old formula in comments is corrected in the same task. The new basis name is not stamped on year-end snapshots: the database is reseeded, and each stores its own figure.
17. The draft says what the system does about a person who leaves and comes back in the same year, with the place in the code.

**Server and the other pages**

18. Agreement code: the check asks whether the code is in force on the later of the change's first day and today, with the OK version of that same date. It does not prove that the code applied further back, and says so in a comment.
19. Hidden absence types: the route stays and gets its audit trail. Removing it would take a function away. DEP-004 is corrected. The last write wins on one yes or no; two equal changes at once give one event.
20. A tile has three states: first read ("Henter…"), read again (keeps its number), failed (no number). The payroll tile keeps its stricter rule.
21. "In force today" uses `CopenhagenBusinessDate.Today(timeProvider)`.
22. The promises without a criterion get one: ruling 3, an unknown OK version on creation, a made-up code in a planned change, a database error that is not about the name, and that a local administrator cannot grant a global role.

## After Step 4, cycle 2 (Codex BLOCKED 1/7/0, Fable APPROVED-WITH-WARNINGS 0/2/3)

23. **A half-saved change is not retried in place** (replaces the retry in ruling 7 and all of B4b's kept versions, baselines and repeated steps). When at least one step was stored and another was not:
    - the drawer says exactly which steps were stored and which were not, with the reason and the value that was typed for each one not stored;
    - the fields and "Gem" are locked, and one button, "Hent medarbejderen igen", opens the person again through the ordinary opening, with fresh values and versions;
    - the lists are read again.
    When nothing was stored, the drawer stays open with everything typed, as today. A refusal for an old version (412, or the child's-sick-day 409) always needs "Hent medarbejderen igen".
    Why: no rule about kept versions, dates, carry-forward choices or repeated leader steps is needed, so none can be wrong. The price is that HR types the missing field again, in a rare case.
24. The naming of stored and not stored steps is mandatory and belongs to 15608, transfers included (the person can have moved although a later step failed; both lists are then read again). A save that ends after its drawer was closed uses the same naming in its message. 15609 is dropped as a task; creating a person follows the same rule in 15608. Cut first, if needed: B2, then the "Genindlæs" button of B5.
25. The opening's number covers all three writers: "Gem", removal and the approver's section. Held success and held failure are tested for each.
26. The save itself refuses to send an unread field, even when its value differs or its switch was touched; tested at the save hook. A field read by "Prøv igen" uses its own row's version from that read; the person's version is never moved forward by it.
27. Agreement code: a positive test at the turn of the version (sent on 31 March 2026 with effect from 1 April, for a code in force only under OK26: accepted) and one for a code that takes effect later (refused).
28. Another type set to monthly earning gets one booking test with literals, the day before and on the month's last day.
29. C-8 compares only the same earning model and the same date; under IMMEDIATE the difference between balance and termination is on purpose and tested.
30. One row for a year-end valuation with the last day inside the year. ADR-030 D1 also records that the rule-engine function is gone.
31. The drawer sends only what HR has changed, and the save stops at the first refusal; the steps after it are named as not stored. Both make a half-saved change rare, which ruling 23 rests on. An effective date or a carry-forward choice counts as part of the change it belongs to. An answer that never came is "uvist" and locks the drawer.

## After Step 4, cycle 3 (Codex APPROVED-WITH-WARNINGS 0/2/2, Fable APPROVED 0/0/7): the requirements are accepted, for the plan

32. The opening's number covers every callback of the drawer, creating a missing profile included (`onProfileCreated`, `onPendingChange`). A test row for it.
33. "Opret" without an answer: the form stays open with everything typed and is not locked. It says "Det er uvist, om medarbejderen blev oprettet. Prøv igen: findes medarbejderen allerede, får du det at vide." The server refuses a second person with the same number, so trying again is safe. The plan confirms that in the code.
34. "Changed" is judged per field on the value that would be sent (number, trimmed text, empty as none), against the value at the opening. A switch turned on and off again is not a change. The date's start value is the one the drawer opened with, also past midnight. A part-time value that cannot be read is refused before anything is sent.
35. The message about what was not stored stays above the reloaded drawer until the next save or close. When the drawer must close, the text goes with it.
36. A held save answered half and half after its drawer was closed gets its own row: the message names stored, refused and not tried, and both lists are read again.
37. A step is never named as stored when the server could not store it. A cleared e-mail is such a case; the plan finds the smallest honest answer.
38. The backdated agreement code: the plan settles it in the server's code. If a date moved back for one field also moves an unchanged agreement code back, only the fields HR changed are sent with the date, and the case gets a test.

## On the plan (draft 1)

39. The two ticks in K6 are approved, off by default. Without them HR would lose a real correction: the present agreement or part-time began earlier than recorded. They replace B-9c.
40. The shared request for part-time and position is registered (QUAL-366); the drawer says so.
41. The scope crossings are allowed: `rule-engine` changes the calls of the method in Backend and Infrastructure (15602, 15609), `backend-infrastructure` changes `OkVersionResolver.cs` (15604).

## After Step 0b, cycle 1 (Codex BLOCKED 3/4/0, Fable APPROVED-WITH-WARNINGS 0/4/5)

42. **Place of the agreement check:** before the transaction, after every refusal that comes before it today (scope 403, departed-self 403, 404, 428, shape 400). Every refusal decided inside the transaction comes after it: the self-change 403, a transfer's date and unit, 412, 409. Nothing is revealed: codes are public. K3 lists it per route, creation's 409 for a known number included. A test sends one's own record with a made-up code: 400.
43. **Requests, not fields, have outcomes.** K6 lists the requests in order with the fields each can carry. All changed fields of one request share its outcome; only later requests are "ikke forsøgt". An unchanged field is never named, a transfer's name included. Rows: one request with several fields refused, and the same uncertain.
44. **Creation:** the texts "ikke placeret" and "ikke gjort til leder" are used only for a clear refusal. After creation, a placement or promotion without a clear answer reads "Medarbejderen er oprettet. Det er uvist, om medarbejderen blev placeret i {enhed}." and correspondingly for leader; later steps "ikke forsøgt". Two rows.
45. **Planned changes:** a carry-forward tick counts only while it is shown and its value is changed; when the value goes back or the date leaves the planned period, the tick is cleared. Today's assertions about sending the choice are kept.
46. **Reasons for unit and leader steps** are the fixed Danish sentences `useUnitMutations.ts` already gives for the status. The file stays with 15605.
47. **Editor inputs:** `ProfileEditor` gets `today` and `versionInForce` as props and the central row as the generated constraints type. The page reads today by the hook. 15607-T lists the six existing test files.
48. **15602:** keeps today's argument order, `asOf` before `employmentEnd`, both required. The plan names the tests it may delete or move (Fable's list). Every other test: only the call.
49. **The tile's label** ships with 15603 as the truth of today's rule: "Optjent med denne måned minus al registreret ferie". 15610 changes it if the answer is A or B.
50. **M3** points at a direct method row: year from 1 January 2025, hired 1 July 2025, read 31 May 2026: 2.52.
51. **Prerequisites:** each task's row names the commits its worktree must hold before it starts; the brief gives the sha. 15609-T1 and T2 start from the merge of 15602. The CI-1 branch is made of the merges in the plan's order.
52. **CI-1's table** gets the missing rows. Tests that need a type the sprint creates live on the code branch and are named as such. Page fixtures typed by the generated file are merged in the commit that regenerates it.
53. **B-22a** says how the other database error is made. 15606-T runs the six other files that show the position page.
54. **15609 runs the DemoSeed tests.** If the demo data books more than the new limit, the data changes, not the rule.
55. The unit step's 409 reads "Medarbejderen er ændret af en anden.", as drafted. Removing a leader who no longer is one (404) reads "Medarbejderen er ikke længere leder af enheden."; 15605 makes that sentence.
56. A 409 is a conflict on requests 1 to 6, except the refusal of a re-hire date, which is a refusal with the server's reason.

## After Step 0b, cycle 2 (both APPROVED-WITH-WARNINGS): the plan is accepted

57. After creation, 409 and 412 on the unit read "medarbejderen er ændret af en anden."; the leader step keeps its fixed sentence. Under a conflict the refused request has no second reason. The planned-change choice follows request 1 only when the agreement code is in it. C-9a's month-end row is written by 15609-T2, whatever the owner answers. 15611-T's page fixture is a commit of its own.

## During the build

58. (15612) Deleting a unit whose child clashes answers `error: "unit_name_clash"`; `unitName` is the child's name. A payroll key that is null is refused with the same 422 as an empty one (today: 500), so nine rows of B-23 are red with "got 500".
59. (15601) The total "Advarsler" and the filter "Advarsel" on the leader's page count a row with blank days, once per person also when both marks show. A mark in the column that the total does not know would be a new untruth.
60. (CI-1's table) Added rows: a made-up code with a stale version answers 400 before 412 (today 412); an e-mail with spaces around it is stored trimmed (today not); a null payroll key (today 500). The tests of 15604 live in `AdminEndpointsAgreementCodeCheckTests`, one database for the class.
61. (15612) When the clash is gone before the child is looked up, deleting answers 409 `unit_name_clash` with `unitName: null` and "Enheden blev ikke slettet, fordi enhederne blev ændret imens. Prøv igen." The page shows the server's `message` as it stands (15605).
62. (15602, review) The two old comments (`BalanceSeriesTests.cs:454`, `SpecialHolidayLeaverAccrualCapTests.cs:79`) go with 15609-T. 15609-T has at least one case through an endpoint or the settlement for each group of callers, with særlige feriedage and a figure that differs from vacation's: until then no test would notice a wrong type.
63. (15612, review) Create and rename answer 409 only for the name index too, as move and delete do: the same mistake on the same page, two lines, fixed now. The child lookup gets a case with other letter case, the deleted unit's own name and a namesake in another organisation. Ruling 61's answer without a name stays without a server test (it needs a seam in the code); the page's test shows its `message` (15605).
64. (15612, review) A payroll key with spaces around it is stored as typed by the server and never matched by payroll (`PayrollMappingService.cs:43`, exact comparison). The page trims it (`WageTypeMapping…`, `v.timeType.trim()`), so only a direct call can do it: Low, below the register's floor, not changed.
65. (15601, review: APPROVED, five notes) `BlankWeekdays` stays without `required`: only two readers exist and both are pinned. With the page half: the days are sorted where the opened month is shown too, one assertion reads the leader's row at the end of a `SendBlankDaysRecordTests` case, and the summary at `ApprovalEndpoints.cs:137-142` names the column.
66. (15605, 15606) (a) A failed tile shows "Henter…" while it is read again, and the message with "Prøv igen" stays on screen, its button off (`busy`), until every read has answered. (b) Roles page: a failed or running read of an organisation's users never shows another organisation's people, and "Ingen brugere fundet" and "Ingen roller tildelt" are said only after a read that succeeded. It is done in the page; `useAdmin.ts` belongs to 15608. (c) Choosing a user by keyboard on the roles page is not done: role management moves to Statens Brugeradministration. (d) Position page: "forældet" and "Genindlæs" are spelled with æ, and the one matcher on "Genindlaes" follows.
67. (15604, reviews c1: Codex BLOCKED 1/3, Fable APPROVED-WITH-WARNINGS 0/3/8)
    (a) "Also the planned change" writes a second row with a date of its own, so the code is checked there too: on the later of that row's first day and today, with that date's OK version, inside the transaction, before the second write. Refused: 400 `agreement_code_not_in_force` with that date, and nothing is stored, the first write included. K3's "checked date" is per write. A row that merely runs on past a version turn stays unchecked (ruling 18).
    (b) A missing, null or blank code answers 400 "AgreementCode is required." on creation; blank on change of person the same; null or left out there is still "not sent".
    (c) The organisation routes, POST and PUT, refuse an `okVersion` that `IsKnown` rejects, when one is sent: 400 `ok_version_unknown`, K3's text, after today's access and shape refusals. The organisation's own agreement code is registered, not checked.
    (d) Creation stores the e-mail as change does: blank becomes null, else trimmed.
    (e) The tests read row, event and audit row for cleared, trimmed, left out and null e-mail. A row for transferring oneself with a made-up code (400), and an assertion that the fixture's configuration rows were really inserted.
    (f) The helper's comment also names the refusal it gives wrongly: a code that ended with an earlier OK version cannot be used for a correction of that time. Registered.
68. (15608-T) The choices the tests make where K6 is silent hold: the field words, "Anna Andersen:" first in a late message, ticks as checkboxes with a label, "Prøv igen" in the section it belongs to. `POST …/leaders` never answers 409, so the hook's sentence for it cannot be met. How "not read" is told apart from "no row" for the child's sick day in `EditLiveState` is the implementer's choice; the save itself must refuse to send a value that was not read, and a hook test of the implementer's shows it.

69. (15611, review: APPROVED-WITH-WARNINGS 0/1/6) The audit row's content is pinned (`61016f68`); the event is in the audit catalogue, DEP-004 and ADR-018 D6 (`c4ba42b9`). `e9ed1c76` (page fixture) waits for the types commit.
70. (15604, Codex c2: APPROVED-WITH-WARNINGS 0/2/2) (a) A blank `okVersion` counts as sent on the organisation's POST too, and is refused; only left out or null becomes OK24. (b) The check on the planned change applies only when that row would really be changed: a planned row that already has the code is left alone and refuses nothing. (c) The types commit also covers 15604 (`agreementCode` optional on creation).
71. (15605, 15606, review: APPROVED-WITH-WARNINGS 0/1/6) (a) A switch that succeeded closes its step, whatever happened to the date meanwhile. (b) `usePositionOverrides` drops an answer older than the last read it sent. (c) "Ændringen gælder fra" is the new change's own date, not a stored value being edited, so it gets no "Gemt nu". (d) Visible Danish on the two pages is spelled with æ, ø and å; the matchers follow, no other expected value. (e) The comment in `ProcessTile.tsx` is brought up to date. (f) The focus after a retry that succeeds, and the test of the keyed panels, are not changed.
72. (15604: Codex c3 APPROVED 0/0/1, Fable c2 APPROVED 0/0/4) Nothing more is built there. For 15608, after its five parts: when the organisation's row is not in the list the drawer reads (the read failed, or it is stale), "Opret" is not offered; the drawer says "Organisationer kunne ikke hentes." with "Prøv igen", instead of sending an empty OK version (`PersonDrawer.tsx:550-551`).
73. (15608, after its build) (a) One refused field: the reason alone; several: the list. Holds. (b) When the drawer locks (`partial`, `conflict`, `uncertain`), name and e-mail are shown with what was typed, like every other field (ruling 23): "navn Anna Berg", "e-mail a@b.dk"; a cleared e-mail says "e-mail (tom)", and likewise any other cleared text field. Under `nothing` everything typed is still in the fields, so K6's sentence stands word for word there. An uncertain field shows its value too, in "Det er uvist, om {felt} blev gemt.": HR must be able to compare. A pinned text that contradicts (b) may be changed by the implementer; each is named in the report. (c) A profile that could not be read has "Prøv igen" (K6, "A field that was not read"), reading the profile alone; today's text goes. (d) Everything that can be written in the drawer is off under the lock, the flex cap exception included. (e) A late answer from the vikar and "reassign first" paths, and "Hent" for a person moved outside the view, get one test each.
74. (15607-T) (a) **What is on the page belongs to the choice on the page.** A late answer to `useCurrentProfile` or `useProfileHistory` for an earlier choice changes nothing; while the new choice is being read, the old profile and its version are not shown and cannot be saved. Nothing typed is carried over when organisation, agreement or version changes, both-without-a-profile included. The three pickers are off while a save is out, so its answer always meets the choice it was made for. (b) A value switched on and left blank counts as a change: "Gem" is on, and the press gives K7's refusal. (c) Several rows in force: the page opens on the first in the server's order. (d) No history test change where the plan expected one: the author is right. (e) The two files' Danish gets æ, ø and å in a commit of its own ("Gælder fra", "Gem ændringer", …); the implementer may change old matchers for that, and only that, each named in the report.
75. (15608, Codex c1 BLOCKED 1/3) (a) The baseline a planned change moves is compared as the save compares it: one normalisation, numeric for part-time, trimmed for text. (b) Pending reads are kept per field; a second press while the field's own read is out does nothing, and a superseded answer is dropped. (c) While "Opret" is out every field is off, and "Hent" uses the id the server answered with. (d) Codex's point 4 is rejected: a person found in a list just read is opened even if the other list failed; "the list cannot be read" in K6 is the case where no list read holds the person and at least one read failed. One row pins each half of (d). (e) The unit menu shows the person's own unit when it is not in the list, as the organisation menu does.
76. **CI-1 is read** (PR 126, run 51575844030): all RED rows failed for their stated reason, the rows with changed numbers failed on the old number, and nothing else failed. One label was wrong (`TickedCodeAlreadyOnThePlannedRow` is a guard). The four server tasks merge.
77. (15608, Fable c1 A-W-W 0/3/5; extends 75) (a) W1 is 75 (e); `placementLabel` uses the same name. (b) W2: a late answer to "Opret" is named by the name typed. (c) W3: when a request that carries the date is not stored, and the date is not the one the drawer opened with, each of its values says it: "overenskomst AC fra 01-11-2026", "deltid 0,8 fra 01-11-2026", organisation and position alike; the same under "Det er uvist, om …". Never under `nothing`. (d) N1: the flag is cleared when the drawer is not creating. (e) N2: the dead members, the sections' unreachable "kunne ikke gemmes" branches and the untrue "HTTP 0" text go. (f) N3: comments corrected, each history cut to a line. (g) N4: the notice is cleared when the row is not found. (h) N5: nothing now.

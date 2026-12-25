reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS

Step 5a on the rest of TASK-15706, merged on `s159-w0` at `1e2e934a`. I read the commits and nothing was run; the frontend suite and the Docker-tagged classes are as the reports state them. Codex has not reviewed.

| Part | Verdict | B / W / N |
|---|---|---|
| (a) fixes to A and B, `9220b091` | APPROVED | 0 / 0 / 1 |
| (b) part C, code | APPROVED-WITH-WARNINGS | 0 / 1 / 2 |
| (b) part C, security | APPROVED | 0 / 0 / 1 |
| (c) part D, screens | APPROVED-WITH-WARNINGS | 0 / 1 / 4 |
| (d) the whole against REF r3 | APPROVED-WITH-WARNINGS | 0 / 0 / 2 (the two warnings above are the whole's) |

**(a) Closed.**
- **C1:** a hire-date change is listed only when the later of the old and new date is after 1 September of the year; a removed date is passed over.
- **N3:** a withdrawal with another cause than the stored one gets 422.
- **S3:** the reason is limited to 1,000 characters on the server and in the form.
- **N1:** the comment about the outbox delay is there.
- Note A1: a change between two dates after the year ended is still listed, though it changes nothing. Harmless.

**(b) Part C: what holds.**
- **Leader by scope:** for a leader-tier read the reader is never called, in the monthly balance and in the year overview, so the answer is the recorded number and an empty list by construction.
- **Hand-over both ways under one lock:** the waiver reads the decision after `EmployeeConsumptionLock` (`E/VacationSettlementEndpoints.cs:477`, `:750`), and the decision reads the waiver under the same lock. A claim and a waiver cannot both commit.
- **Settled year:** the minus is shown only while the case is waiting or changed, as the D6 amendment says.

WARNING C2: A year still waiting for review shows days left where days are owed
In plain words: Ruling 38 keeps the recorded number for a settlement that waits for review. For a person still employed, that number is "days left", so the monthly balance can say days are left while the year overview says days are owed.
Invariant / Trade-off: Domain correctness; the owner's "the employee must not read 0 or settled where days are owed" (REF, "What You Actually Need").
Location: `E/BalanceEndpoints.cs`, the `PENDING_REVIEW` branch (about `:426`); only the `SETTLED` branch calls `OpenDebtAsync`. Ruling 38. The D6 amendment says "a settled year" without telling the two states apart.
Concrete case: Earned 25, brought in 5, taken 20 between March and August. The close pays out 5 and flags 5 for review. HR then corrects the hire date to 1 March 2026: earned 12.48, so she owes 2.52. Her monthly balance still shows 5 days waiting; her year overview says she took 2.52 days too many. HR can forfeit 5 days that do not exist.
Fix: Use the same open-debt read in the waiting-for-review branch for everyone but a leader, or say in the amendment and on screen that this state shows the recorded number. Add the case to criterion 19's test.
If we skip it: The employee's two pages contradict each other in exactly the case the owner named.

- Note C3: a year that is not settled shows the live minus to everyone, the leader too, and keeps showing it after HR has given the claim up. That follows the rulings, but with the close off it is every case. Tell the owner in those words (ruling 30 covers only the leader half).
- Note C4: the refused waiver's text is Danish and comes from the server, unlike every other error here. Accepted by ruling 35; give it a `code` when a screen starts to waive.
- Security note CS1: the year overview and the balance call the reader with "all organisations" for one person, after the existing access check, and never return the reason. The review row's outcome goes only to HR who already see the row. Nothing new leaks.

**(c) Part D: what holds.**
- **Texts:** heading, sub-heading, reminder, empty list, own case, leaver, the form's questions, the warning, the help line, 412 and both 409 texts match REF as amended by rulings 34 and 35.
- **Numbers sent back untouched:** `earned`, `broughtIn` and `taken` go back as the item's own values; only the display is rounded.
- **After 409 and 412:** the list is read again after every answer, the draft is kept, and "Gem" is disabled while the reading is out, so a stale version cannot be sent twice.
- **States:** at 0 days only "Træk kravet tilbage" is offered and the stored cause is sent; no button in one's own case. Cancel does not submit (`Button` defaults to `type="button"`).
- **Focus and labels:** a refusal takes focus, the form and both groups are named, and the warning is announced.

WARNING D1: The tile says 0 when every case could not be worked out
In plain words: The tile counts only waiting and changed cases. A person whose year cannot be calculated is in the list's warning box, but the tile shows "0 sager", so HR has no reason to open the list.
Invariant / Trade-off: Domain correctness; criterion 20, "one failure … or is silent".
Location: `frontend/src/pages/admin/opfoelgning/OpfoelgningPage.tsx` (`openDebts`, `stateMessage={tileState(vacationDebts)}`); `cannotCompute` is not read there.
Concrete case: Jonas has left, his vacation rules for 2025/26 are missing, and he took 25 days against 22.88 earned. The server reports him as "could not be worked out". The tile shows 0, and nobody sees him until somebody opens an apparently empty list.
Fix: Show the count on the tile ("1 kunne ikke beregnes") or add it to the state line; one test with only `cannotCompute` filled.
If we skip it: The debt the list was built to find is hidden one click away, with a zero in front of it.

- Note D2: the review row decides "this is a debt" from TERMINATION, waiting for review and days above 0. That is true today: the settlement sends a leaving year to review only when the remainder is negative (`I/VacationSettlementService.cs:1425-1434`). It breaks silently if another reason for review is ever added. A yes/no from the server would be safer.
- Note D3: a new debt after a withdrawn claim reads "0 dage dengang, 2,12 nu" (the builder's own point 4). True, but odd; "Kravet blev trukket tilbage. Medarbejderen skylder nu 2,12 dage" is clearer.
- Note D4: built without a criterion: "Begrundelse: …" under a decided case, the buttons "Afgør" and "Ret", and the three helpers in `lib/locale.ts`. All are small and needed by the texts; I would cut none. REF should list them.
- Note D5: when a decision is corrected, the cause is not prefilled. That is a fair choice, since HR decides anew.

**(d) Examples 1 to 5, from the database to the text.**
- **1, Mette:** 21.99 / 0 / 25 gives 3.01, "Venter på afgørelse", with the hire-date correction dated 12-10-2026. The employee reads "Du har holdt 3,01 flere feriedage …". HR in their own case sees the row with no button and no reason. A leader gets an empty list, and the minus only in a sent month of the unsettled year.
- **2, Ali:** on the list from 31 August 2027 with 4.6 days and "fratrådt"; "aftalt" with "kræv løn tilbage" shows the warning and can be saved.
- **3, Jonas:** 2.12 on the debt list. With the close on, his leaving year is on the review list as "Skylder 4,79 dage" and not on the debt list.
- **4, Mette again:** "Afgørelsen passer ikke længere: 3,01 dage dengang, 0 nu"; only the withdrawal is offered. The employee reads "Tallet … er rettet …", then "trukket kravet … tilbage".
- **5, settled first:** 0.01 with the sentence about 3 days moved on. The employee and HR see −0.01 in the monthly balance, a leader 0.
- Note W1: the decided lines show only when the employee looks at the calendar year the vacation year ended in. From January the default year hides them. REF says so; the owner may want them kept while a claim stands.
- Note W2: corrections appear a moment after they are made (the outbox), so example 1 can first say "StatsTid kan ikke se, hvad der har ændret tallet". The comment says it; the screen does not.

Files:
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\BalanceEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\VacationSettlementEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\admin\opfoelgning\OpfoelgningPage.tsx`
- `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\admin\opfoelgning\VacationDebtList.tsx`
- `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\admin\opfoelgning\FollowUpLists.tsx`
- `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\ArsoversigtPage.tsx`

Model: claude-fable-5-2.

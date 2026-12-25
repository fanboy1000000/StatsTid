# Refinement: TASK-15706, vacation days owed from an earlier vacation year

*Draft 3, final, 2026-12-25, by the planning drafter, after Fable's review of draft 2 (APPROVED-WITH-WARNINGS 0/1/7) and rulings 29 and 30. Codex has not seen it. Product code as at `bbe7ece9`; read, not run.*

Short paths: `I/` = `src/Infrastructure/StatsTid.Infrastructure/`, `E/` = `src/Backend/StatsTid.Backend.Api/Endpoints/`, `SK/` = `src/SharedKernel/StatsTid.SharedKernel/`, `F/` = `frontend/src/`. The law: `docs/references/vacation-debt-year-end-research.md` ("the dossier").

Four words used throughout:
- **Vacation year 2025/26** runs from 1 September 2025 to 31 August 2026. The code calls it 2025.
- **Debt**: the person took more vacation days in the year than they earned plus brought in.
- **The year-end close**: the job that settles a finished vacation year.
- **The leaving year**: the vacation year that holds a person's last day. Its settlement row is marked `TERMINATION`.

## What You Asked For

HR sees who owes vacation days from an earlier vacation year, how many and why, and records what was decided (owner, 2026-12-25, option A).

## What You Actually Need

Today such a debt is rounded up to 0 and nobody is told. Somebody has to decide about it, and waiting can lose the claim. So HR needs a list that finds the debt by itself, keeps the case until a person has decided, and brings it back when the facts behind the decision change. The employee must not read "0" or "settled" where days are owed, because that can itself create good faith (the dossier, "What it means").

StatsTid never moves the debt to the next year, never deducts pay and never decides.

## What the code does today

| Fact | Where |
|---|---|
| **Still employed:** the remainder is cut to 0. With nothing left over, the year is stored as settled and no event is sent | `I/VacationSettlementService.cs:2076`, `:380-381`, `:484-530` |
| **A leaver's earlier year:** the same cut, but the row waits for review with 0 days on it. A remainder of exactly 0 gives the same row | `:835`, `:844`, `:849` |
| **The leaving year** is right since S157 when the close is on: the debt is stored, and HR can waive it | `:1425-1434`; `E/VacationSettlementEndpoints.cs:746-829` |
| **The close is off** until a go-live date is set. When on, it settles 2025/26 on 1 January 2027 at the earliest, four months after the debt exists | `I/SettlementCloseService.cs:313`, `:1025-1028` |
| **A read that values a year without storing anything exists.** It stops earning at the last employed day. One person's failure does not empty the list that uses it | `I/VacationSettlementService.cs:1489-1502`, `:1933-1937`; `I/HrFollowUpSettlementReadRepository.cs:613-675` |
| **A correction in a settled year** changes neither the row nor the counted days (`used`). The difference is kept in `pending_used_delta`; the two together are always the days registered now | `I/EntitlementBalanceRepository.cs:297-311`, `:346` |
| **Some settled years cannot be settled again:** a year that moved days onwards is refused | `I/SettlementReversalService.cs:266-274` |
| **"Planned" days are always 0:** nothing in `src/` calls the only method that could store another number | `I/EntitlementBalanceRepository.cs:67-75` |
| **Unpaid leave does not reduce what a person earns.** That is right for the first 6 months of a leave, if the person comes back and takes the days in time; not for long leaves (QUAL-383) | `SK/Calendar/AccrualMath.cs:61-67`; `docs/references/unpaid-leave-vacation-earning-research.md` |
| **The booking limit is what the person can earn in the whole year** plus days brought in. The last day is left out of it on purpose. So a person who stays gets a debt only by a later correction; a leaver can get one by leaving | `E/SkemaEndpoints.cs:2022-2028`, `:2065-2072` |
| **The balance summary answers a leader** when the month is sent, and the code already knows whether the reader is a leader. A settled year shows 0 | `E/BalanceEndpoints.cs:102-109`, `:392-405` |
| **The mark `DeferredDisposition`** on a leaver's earlier year has one reader in the product: HR's "prevented from taking vacation" decision. It is reached only by a row that waits for review | `E/VacationSettlementEndpoints.cs:552-560`, `:675-676` |

**What follows:** the list cannot rest on the close, nor on the settled rows. It must work the debt out when it is read.

## Proposed Approach

1. **One rule, worked out live.** `SK/Calendar/VacationDebt.cs` learns the finished year: earned at 31 August (or the last employed day), plus brought in, minus taken. Planned days do not count: a day not held is not owed. A new reader, `I/VacationDebtReader.cs`, uses `ValuateForReadAsync` for every finished year, settled or not. "Taken" is `used` plus `pending_used_delta`. HR's list, the decision and the employee's page all use this reader.
2. **When a case exists.** From 31 August, when August is earned, never before. **The leaving year is included once it has ended, unless an active `TERMINATION` row carries it;** then HR has it on the review list. **A year with a decision stays on the debt list even then,** and the review row shows the decision.
3. **Which years are looked at.** Those where `used + pending_used_delta` is more than was brought in, plus every year that has a decision. The first part is safe because nobody earns less than 0. The debt rule itself is never written in SQL.
4. **One new table for the decision,** `vacation_debt_decisions`: one row per person and vacation year, with cause, outcome, reason, who, when, a version, and the three numbers it was made on: earned, brought in, taken, stored exactly as they were read (no rounding). An audit table keeps every earlier version. A settlement row cannot hold it: with the close off there is none.
5. **One list and one form for HR** in the follow-up page (`F/pages/admin/opfoelgning/`), with a tile. The tile counts waiting and changed cases. They come first in the list, decided ones below, where a decision can be corrected. A decision to give up whose debt is now 0 is not listed. New calls: `GET /api/hr/follow-up/vacation-debts` and `PUT /api/vacation-debts/{employeeId}/{entitlementYear}/decision`.
6. **The settlement stops hiding it.** A leaver's earlier year with nothing left, a debt or exactly 0, is stored as settled and not as a review of 0 days: there is nothing for HR to decide on that row. No event is sent, as for a person still employed (`:484-530`). A debt is on the new list. Rows with days left are as today.
7. **The employee** sees a line at the top of the year overview. In the monthly balance of a settled year, **the employee and HR** see the minus while the case is open. **A leader** sees the recorded number, always. Once decided, everybody sees the recorded number.
8. **Days the settlement moved on or paid out** are shown on the row, with a pointer to the correction list. They are not in the debt, and the number alone would mislead.
9. **The existing review list** says "Skylder 2 dage" for a debt in the leaving year. Today it shows a bare 2 (`FollowUpLists.tsx:676`).

**Writing a decision** follows the neighbouring settlement actions (`E/VacationSettlementEndpoints.cs:420-492`):
- HR access that covers the person, leavers included; nobody in their own case (`E/OwnSettlementRefusal.cs`).
- The person's lock, then the check that they have not changed organisation.
- Version check: `If-None-Match: *` the first time, `If-Match` after that. 412 when somebody else was first.
- The page sends the three numbers it showed. If one is another now, the answer is 409 with the new ones, and nothing is stored.
- Decision, audit row and event (`VacationDebtDecided`) are stored together or not at all. **The reason is in the row and the audit table, not in the event.**

**The hand-over between the two lists (leaving year only).** While the decision is "claimed", the waiver on the review list is refused (409); HR changes the decision first. With "given up" the waiver is allowed: both say the same. The other way round, "claimed" is refused (409) while the settlement stands as waived. (Rulings 30 and 31.) If a waived settlement is reversed and there is no decision, the case comes back as waiting.

**What HR sees as help with the cause:** earned, brought in and taken; the latest change of the hire date; the latest recalculations of the year's days (`EmployeeEmploymentStartDateSet`, `EntitlementBalanceRevalued`), three at most, with dates. StatsTid suggests no cause.

## States and transitions

The state is worked out on reading. No job moves it.

| Debt now | Stored decision | State | On HR's waiting list |
|---|---|---|---|
| 0 | none, given up, or claim withdrawn | **no case** (the decision is kept) | no |
| 0 | claimed | **changed**: the claim must be withdrawn | yes |
| above 0 | none | **waiting** | yes |
| above 0 | claimed or given up, on the same three numbers | **decided** | no |
| above 0 | any other decision | **changed**, larger or smaller alike | yes |

**Which outcome is possible:** with a debt, "claimed" or "given up". At 0, only "claim withdrawn", and only after a claim. A decision is always about all the days owed; there is no partial claim.

**Are the days alone enough to tell the cases apart? No.** Three days can be owed for two unrelated reasons. The three numbers behind them can tell:

| What happens after HR gave up 3.01 days (earned 21.99, taken 25) | Days alone | The three numbers |
|---|---|---|
| The correction is undone (0), then made again: earned 21.99, taken 25 | decided | **Decided.** Same facts, same decision. HR is not asked twice |
| The correction is undone (0), then 3.01 more days are registered: earned 25, taken 28.01 | decided, **wrongly**: nobody looked at this debt | **Changed.** Back on the list |
| HR claimed instead, withdrew the claim at 0, and a new debt comes, of any size | changed | **Changed.** A withdrawn claim covers no debt |

What is left: another cause with exactly the same three numbers is not seen. Then the person has taken and earned what HR decided about. The price: if earned and taken move together, HR is asked again though the days are the same. That is the safe side.

| Example | What happens |
|---|---|
| **1. Mette, still employed.** Recorded as hired 1 September 2025; took 25 days. On 12 October 2026 HR corrects the hire date to 15 October 2025. She had registered nothing before that day; otherwise the correction is refused (`E/EmploymentDateEndpoints.cs:311-319`) | Earned becomes 17 × 0.07 + 10 × 2.08 = 21.99. She owes 3.01 days. The case is on the list the same day. HR chooses "mistake or correction" and "claimed" with a reason; the row leaves the waiting list |
| **2. Ali: vacation agreed in advance, then he leaves.** Employed all of 2025/26. In autumn 2026 he takes 15 days, agreed with his leader. He then resigns; last day 31 January 2027. The booking limit does not look at the last day | 2026/27: earned 5 × 2.08 = 10.40, he owes 4.60. With the close off he is on the list from 31 August 2027. HR chooses "agreed in advance"; the warning is shown before "claimed" can be saved. It warns; it does not stop. **For somebody who stays, an agreed advance alone gives no debt today:** the year always ends fully earned. That case comes with QUAL-383 |
| **3. Jonas, a leaver.** Hired 1 October 2025, recorded as 1 September; took 25 days; last day 15 November 2026; took 10 days in 2026/27. HR corrects the hire date after he left | 2025/26: earned 22.88, he owes 2.12. 2026/27: earned 2 × 2.08 + 15 × 0.07 = 5.21, he owes 4.79. With the close on, that is a row on the review list from November 2026. With it off, it is on the new list from 31 August 2027 |
| **4. Mette, again.** On 20 November the correction proves wrong and is undone | The debt is 0, but a claim stands. The row comes back, and HR withdraws the claim with a reason. Both decisions are in the audit table. Had the days been given up, nothing would come back |
| **5. Mette's year was settled first.** Earned 25, took 22, 3 days moved to 2026/27 by agreement. Then the hire date is corrected | The debt is 0.01. The row also says that 3 days were moved on, and points to the correction list |

## Texts on screen (Danish)

**HR's list and tile**

| Place | Text |
|---|---|
| Heading and tile | Skyldige feriedage |
| Under the heading | Medarbejdere, der har holdt flere feriedage, end de optjente og fik overført i et afsluttet ferieår. StatsTid flytter ikke dagene og trækker ikke i løn. |
| Reminder on time | Afgør sagen hurtigt: Venter I, kan kravet gå tabt. Betales lønnen først tilbage i et senere kalenderår, end den blev udbetalt, skal kravet opgøres før skat. |
| Columns | Medarbejder · Ferieår · Skylder · Optjent, overført og holdt · Seneste rettelse · Ferieåret sluttede · Status |
| Age | 31-08-2026 (116 dage siden). Beside it, the latest corrections, one per line: 12-10-2026: Ansættelsesdatoen blev rettet. (or: 12-10-2026: De holdte dage blev genberegnet.) |
| No correction found; empty list | StatsTid kan ikke se, hvad der har ændret tallet. · Ingen skylder feriedage fra et tidligere ferieår. |
| Moved or paid out | Ved opgørelsen blev 3 dage overført til næste ferieår. Det er ikke med i tallet. Se listen over rettelser. (or: 3 dage udbetalt) |
| Status | Venter på afgørelse · Løn kræves tilbage · Eftergivet · Kravet er trukket tilbage |
| Status when changed | Afgørelsen passer ikke længere: 3,01 dage dengang, 0 nu. After a withdrawn claim: Kravet blev trukket tilbage. Medarbejderen skylder nu 2,12 dage. Same days, other numbers: Skylder stadig 3,01 dage, men tallene bag er ændret |
| Could not be worked out | Jonas Holm, 2025/26: Der mangler en overenskomst for perioden. HR skal rette oplysningen, før dagene kan beregnes. (or: stillingsoplysninger; or: ferieregler for overenskomsten, som en administrator skal rette). Any other fault: Dagene kunne ikke beregnes. Kontakt en administrator. |
| On the review list, when a decision exists; "claimed" after a waiver | Afgjort under Skyldige feriedage: løn kræves tilbage. (or: eftergivet; or: kravet er trukket tilbage) · Kravet er allerede eftergivet i afregningen af fratrædelsen. Intet er gemt. The refused waiver: Under Skyldige feriedage er det besluttet at kræve løn tilbage. Ret den afgørelse først. Intet er gemt. |
| Own case; a leaver | Din egen sag skal afgøres af en anden i HR. · Medarbejderen er fratrådt og kan ikke se sagen i StatsTid. |

**HR's form**

| Place | Text |
|---|---|
| Cause | Hvorfor skylder medarbejderen dage? ( ) Ferie på forskud, som var aftalt ( ) En fejl eller en senere rettelse |
| Outcome | Hvad er besluttet? ( ) Kræv løn tilbage for dagene. HR klarer kravet uden for StatsTid ( ) Eftergiv kravet. At 0 only: ( ) Træk kravet tilbage |
| Warning: agreed and claimed | Det er tvivlsomt, om I kan kræve betaling for ferie, der var aftalt på forskud. Få det vurderet, før I rejser kravet. |
| Help: mistake or correction | Som hovedregel skal medarbejderen kun betale tilbage, hvis vedkommende burde have indset fejlen. |
| Reason (required) | Begrundelse. Skriv ikke om helbred eller andre private forhold. |
| Numbers changed (409); someone else was first (412) | Tallene er ændret. Medarbejderen skylder nu 2,12 dage. Se sagen igen. Intet er gemt. · En anden har ændret sagen. Den er hentet igen. Intet er gemt. |

**The employee's year overview**

| When | Text |
|---|---|
| Days owed; waiting or changed | Du har holdt 3,01 flere feriedage, end du optjente og fik overført i ferieåret 2025/26. HR ser på sagen. |
| Changed, and nothing owed now | Tallet for ferieåret 2025/26 er rettet, og du skylder ingen dage. HR ser på sagen igen. |
| Claimed; given up | HR har den 05-11-2026 besluttet at kræve løn tilbage for 3,01 feriedage fra ferieåret 2025/26. Kontakt HR, hvis du har spørgsmål. · HR har den 05-11-2026 besluttet ikke at kræve løn tilbage for 3,01 feriedage fra ferieåret 2025/26. |
| Claim withdrawn | HR har den 24-11-2026 trukket kravet for ferieåret 2025/26 tilbage. |

A waiting or changed case is shown whichever year is on screen. A decided or withdrawn one is shown in the year the vacation year ended. Days given up whose debt is now 0 show no line.

**Exactly one day:** "1 feriedag mere, end du optjente …", "for 1 feriedag", "Skylder 1 dag", "skylder nu 1 dag", "blev 1 dag overført".

## Open Questions

None for the owner. He may want to change assumptions 1 and 2, and is told that a leader may see a minus (assumption 2).

## Assumptions (correct me if wrong)

1. **The employee does not see HR's reason,** only outcome and date. It is HR's note for the record; it can name the leader or a mistake.
2. **The leader sees neither case nor decision.** It is a pay matter between HR and the person. **But a leader may see a minus in a sent month's balance while the year is not settled, as today.** With the close off, the normal state now, no year is settled, so this holds for every finished year. Criterion 19 protects settled years only.
3. A person who has left cannot log in, so HR has to tell them. The row says so.
4. Age is counted from the end of the vacation year, with the latest correction's date beside it. An unrelated correction must not make an old case look new.
5. HR repairs a year that cannot be worked out; missing vacation rules for an agreement are an administrator's. No real data: the database is reseeded, nothing is migrated.

## Acceptance Criteria

| # | Criterion | Red when |
|---|---|---|
| 1 | Mette, example 1: 3.01 days on the day of the correction, **with the close off** | the list reads settled rows |
| 2 | The same year on 30 August 2026: no case. On 31 August: a case | the year is judged too early, or a day late |
| 3 | Example 5: 0.01 days, no new settlement needed, and the row says 3 days were moved. With 3 days paid out instead: the same, "udbetalt" | the snapshot is used, or the 3 days are not mentioned |
| 4 | **Nothing counted when settled:** year settled with 0 days taken, then 10 days registered (3 to 14 August 2026) and the hire date corrected to 1 August 2026 (earned 2.08): 7.92 days | the SQL looks at `used` alone |
| 5 | **Everything gone after a claim:** Mette's 3.01 days are claimed, then all her vacation that year becomes sick days: the row is back, "3,01 dage dengang, 0 nu" | a year with a decision is not fetched |
| 6 | A leaver's earlier year in the close: 2.12 owed, and exactly 0, are stored as settled with 0 days, no review row and no event. With 5 days left: a review row of 5, as today | the 0-day review still reaches HR |
| 7 | **Jonas's leaving year, close off:** not on the list on 30 August 2027; 4.79 days on 31 August and on 1 September 2027. With an active `TERMINATION` row: and no decision: not on the list, whether waiting or waived. With that row reversed: on the list as waiting | the leaving year is always left out, or shown twice |
| 8 | A remainder of −0.005 is no debt; −0.006 is 0.01. The same on the list, in the decision and for the employee | the rule is rounded or repeated in SQL |
| 9 | Every row of the state table. Given up on earned 21.99, brought in 0, taken 25 (3.01 owed). Then, in the same order: **21.99 / 0 / 24** (2.01), **21.99 / 0 / 26** (4.01) and **25 / 0 / 28.01** (3.01 again) are all back on the list; **21.99 / 0 / 25** again is not | a new debt counts as forgiven, or HR is asked twice about the same facts |
| 10 | At 0 without a claim: any decision 422. At 0 after a claim: only "withdrawn". With a debt: "withdrawn" 422. A blank reason or an unknown cause 422. Nothing stored | the check is only on the page |
| 11 | One of the three numbers changed between reading and saving: 409. Two at once: one is stored, the other gets 412. A missing or malformed version header: 428 | numbers or version are not checked under the lock |
| 12 | One's own case: 403, whatever the role. HR of another organisation, a leader, and HR in A who is leader in B for somebody in B: 403. HR for a leaver: allowed, and the row says that the person has left, without a date | the check follows the role and not the scope |
| 13 | The person moves to another organisation after the decision: the new HR sees case and decision, the old HR does not | scope follows the organisation at the decision |
| 14 | The settlement is reversed: the case and its decision are unchanged | they hang on the settlement row |
| 15 | A decision writes row, audit row, event and audit projection, or none. A correction keeps both versions. The reason is in neither event nor projection | something is outside the transaction, or the reason leaves the table |
| 16 | After any decision, next year's days brought in, pay lines and settled rows are unchanged | StatsTid moves or deducts |
| 17 | Ali, example 2 (4.60 days): "agreed" and "claimed" together show the warning before saving. It can be saved | the warning is missing, or it blocks |
| 18 | The employee sees days, outcome and date, never the reason. The same for a person in HR who meets their own case on HR's list: the reason is empty there. "Trukket tilbage" is its own text. A leader who asks for the year overview gets no case | the reason or the case leaks |
| 19 | **Monthly balance of the settled year, 3.01 owed:** employee and HR get −3.01, the leader 0. After the decision all three get 0. Changed again to 4.01 (21.99 / 0 / 26): −4.01, −4.01 and 0 | the leader can see the debt, or see HR decide |
| 20 | A year that cannot be worked out names the person, the year and what is missing, without dates; the others are listed. The employee's page says nothing, not "0" | one failure empties the list, or is silent |
| 21 | A leaver with no vacation rules dated at the year's start is in that group, not valued by today's rules | the reader is softer than the close (`I/VacationSettlementService.cs:1883-1892`) |
| 22 | The review list says "Skylder 2 dage" for a debt in the leaving year | it reads as days left |
| 23 | **Decided, then a `TERMINATION` row appears:** Jonas's 4.79 days are claimed, then the year is settled again. The case stays on the debt list, the review row shows the decision, and the waiver gets 409 with nothing stored. After "given up" the waiver goes through. With the settlement waived, "claimed" gets 409 | a claim and a waiver stand for the same days |
| 24 | One waiting, one changed, one claimed, and one given up whose debt is now 0: the tile says 2, the list shows 3 | the tile counts decided cases, or a closed one is shown |
| 26 | **A year waiting for review** (still employed): earned 25, brought in 5, taken 20, 5 flagged; then the hire date is corrected to 1 March 2026: the balance shows the employee and HR −2.52, before and after HR has decided; a leader the recorded 5 | the balance says days left where days are owed |
| 27 | **The tile when a year could not be worked out:** no case and one such year: "0 sager" and "1 kunne ikke beregnes" | somebody is silently missed |
| 25 | **Latest corrections:** Mette has one, "hire date", on 12-10-2026, the day it was made; the hire date itself is nowhere in the answer. A person with only a first hire date has none. After four recalculations of the days: the three newest, newest first | a first hire date counts as a correction, or an employment date leaks |

## Risks & Conflicts

1. **Long unpaid leave gives no debt (QUAL-383, not built here).** After 6 months of unpaid leave without pension, monthly-paid state staff earn nothing more, but StatsTid goes on counting. Somebody who stays, took vacation in advance and then had 9 months of leave owes days that nobody is told about. **A leaver is wrong at any length of leave:** days earned during unpaid leave lapse on leaving, but StatsTid counts them, so the debt shown is too small. When QUAL-383 is built, the list finds them with no change here, because it uses the same calculation.
2. **ADR-033 D6 must be amended, not only noted.** It says that balance readers show 0 for a settled year and never recalculate. New: while a debt is open, the employee and HR get the live minus. What is paid, moved and settled still follows the record.
3. **Speed.** Every person who took vacation is valued for every finished year, one at a time, and the tile pays the same price. Measure list and tile on a large seeded organisation and record it in the performance register. If it is slow, first set aside, with the same calculation in C#, those who took no more than anybody in their period of employment has earned; do not write the rule in SQL. (Size and limit: the plan.)
4. **The number can be a small part of the truth.** Days moved on or paid out in a settled year are not in the debt (example 5: 0.01 of 3.01). The row says so. A year that moved days cannot be settled again, so HR handles those days by hand.
5. **A correction to a leaving year that has a `TERMINATION` row** comes on the correction list, as today, and the debt follows when the year is settled again. It is on the new list only if it has a decision (criterion 23).
6. **The before-tax text is read and settled:** PAV 36.6.4 makes it depend on the calendar year the money is repaid, not on when the claim is made (`docs/references/vacation-debt-year-end-research.md:17`). Nothing is left to check.

## What is left out

- A debt in the running leaving year while the close is off (QUAL-384). The last pay is where it can be set off, and that choice is parked (`E/VacationSettlementEndpoints.cs:437`).
- A warning when vacation is taken in advance (QUAL-382); særlige feriedage, which cannot be booked in advance; entering a case by hand, partial claims, reminders, letters, any link to pay, and a button for settling a year again.

## Task split

| Part | Agent | What | Size |
|---|---|---|---|
| A | `data-model` | Two tables in `init.sql`, `db-schema.md` regenerated; the event, its serializer entry and audit mapper; `I/VacationDebtDecisionRepository.cs` | S |
| B-T, C-T | `test-qa` | Criteria 1 to 16, 18 to 21, 23 and 24 (the list) as failing tests first | M |
| B | `backend-infrastructure`, extended to `SK/Calendar/` | The rule, the reader, the leaver's settled row, the two calls | M |
| C | `backend-infrastructure`, after B | `E/BalanceEndpoints.cs` and its contract; the review row's decision and the waiver's refusal | S |
| D | `ux`, after the types | Tile, list, form, the employee's line; criteria 17, 22 and 24 (the tile), and the texts of 3, 5, 18, 20 and 23 | M |
| Records | Orchestrator | ADR-033 D6 amended, HRP-034, the event catalogue, QUAL-369 and QUAL-372; QUAL-383 and 384 are written | S |

Order: A, then the tests, B, C, D. One owner at a time for `VacationSettlementService.cs`. **B and C both get a security review.** If something must be cut: point 9 of the approach first. The employee's line is not cut; the owner decided it.

## Readiness: READY

The plan is `.claude/plans/s159/PLAN-15706.md`. One sentence in the hand-over goes further than ruling 30 and needs the Orchestrator's yes.

## Revision history

- **Draft 1**, 2026-12-25. **Draft 2**, 2026-12-25, after Fable (0/6/12), ruling 27 and the research on unpaid leave (example 2 is now one that happens today; Risk 1 names QUAL-383):
  - **W1:** any other number is "changed", for both outcomes; made stricter with the three numbers. **W2:** the finished leaving year is in (criterion 7); 4.79 days, not 4.8. **W3:** both cases in (4, 5); case (a) uses 10 days, since 25 do not fit in one August.
  - **W4:** the minus is for employee and HR, the leader keeps the recorded number (19); D6 is amended. **W5:** "optjente", money is claimed, and a withdrawn claim has its own outcome and texts. **W6:** moved and paid-out days are on the row; 0.01 expected (3).
  - **N1:** nothing to change. **N2:** settled: the mark's one reader never meets a settled row; exactly 0 is stored as settled (6). **N3:** criterion 21. **N4:** the latest correction's date beside the age. **N5, N6, N9:** texts; N6's year has a check in Risk 6. **N7:** the tile is measured too. **N8:** the row says what is missing and who repairs it. **N10:** no consumer reads the event today (Payroll picks four other types, `SettlementInboxLineRepository.cs:108`), and the reason is kept out of it. **N11:** criteria 9, 13, 14. **N12:** C gets the security review.
- **Draft 3**, 2026-12-25, after Fable (0/1/7), rulings 29 and 30:
  - **W7:** the hand-over is ruled and has criterion 23; criterion 7 and Risk 5 follow it. The opposite direction is added as a proposal.
  - **N1:** three numbers per case in criterion 9 (2.01 and 4.01 days instead of 2.00 and 4.00, because whole days taken give those); the tile and the decided list (24); no event for the leaver's settled year (6); numbers stored as read.
  - **N2:** assumption 2 says it in plain words. **N3:** the sentence on pay in advance is dropped. **N4:** Risk 6 is closed. **N5:** "Eftergiv kravet". **N6:** criterion 5 is on Mette. **N7:** nothing to change.
  - **After the plan review (Fable 0/3/9), ruling 32:** criterion 25; the text for any other fault; 428.
  - **W8** (the research, not this task): Risk 1 names the leaver.
  - **From the plan:** Risk 3 names a remedy that needs no stored mark. `VacationDebtTests.cs:100-101` stays. A finished year is judged on today's numbers, never on the stored snapshot, so what that test says is still true.

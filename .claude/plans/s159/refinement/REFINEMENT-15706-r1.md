# Refinement: TASK-15706, vacation days owed from an earlier vacation year

*Draft 1, 2026-12-25, by the planning drafter. Not reviewed yet. Base: branch `s159-w0` at `bbe7ece9`. Code was read, not run.*

Short paths: `I/` = `src/Infrastructure/StatsTid.Infrastructure/`, `E/` = `src/Backend/StatsTid.Backend.Api/Endpoints/`, `SK/` = `src/SharedKernel/StatsTid.SharedKernel/`, `F/` = `frontend/src/`. The law: `docs/references/vacation-debt-year-end-research.md` ("the dossier").

Three words used throughout:
- **Vacation year 2025/26** runs from 1 September 2025 to 31 August 2026. The code calls it 2025.
- **Debt**: the person took more vacation days in the year than they earned plus brought in.
- **The year-end close**: the job that settles a finished vacation year.

## What You Asked For

HR sees who owes vacation days from an earlier vacation year, how many and why, and records what was decided (owner, 2026-12-25, option A).

## What You Actually Need

Today such a debt is rounded up to 0 and nobody is told. Somebody has to decide about it, and waiting can lose the claim. So HR needs a list that finds the debt by itself, keeps the case until a person has decided, and brings it back if the number changes afterwards. The employee must not read "0" or "settled" where days are owed, because that can itself create good faith (the dossier, "What it means").

StatsTid never moves the debt to the next year, never deducts pay and never decides.

## What the code does today

| Fact | Where |
|---|---|
| **Still employed:** the remainder is cut to 0. With nothing left over, the year is stored as settled and no event is sent | `I/VacationSettlementService.cs:2076`, `:380-381`, `:484-530` |
| **A leaver's earlier year:** the same cut, but the row waits for review with 0 days on it | `:835`, `:844`, `:849` |
| **The leaving year** is right since S157: the debt is stored, and HR can waive it | `:1425-1434`; `E/VacationSettlementEndpoints.cs:746-829` |
| **The close is off** until a go-live date is set | `I/SettlementCloseService.cs:313` |
| **When on, it settles 2025/26 on 1 January 2027 at the earliest:** four months after the debt exists, and one day after the 31 December the dossier warns about | `:1025-1028` |
| **A read that values a year without storing anything exists**, and HR's list of transfer agreements uses it. One person's failure does not empty the list | `I/VacationSettlementService.cs:1489-1502`; `I/HrFollowUpSettlementReadRepository.cs:613-675` |
| **A correction in a settled year** changes neither the row nor the counted days. The difference is kept in `pending_used_delta`, and HR gets a line on the correction list | `docker/postgres/init.sql:1887-1888`; `I/HrBackdateWorklistRepository.cs:1327-1357` |
| **Some settled years cannot be settled again:** a year that moved days onwards is refused, and a leaver's earlier year can only be cancelled | `I/SettlementReversalService.cs:266-274`; `I/VacationSettlementService.cs:1290-1294`, `:1300-1302` |
| **"Planned" days are always 0:** nothing in `src/` calls the only method that could store another number | `I/EntitlementBalanceRepository.cs:67-75` |
| **Unpaid leave does not reduce what a person earns.** The calculation is not told about it | `SK/Calendar/AccrualMath.cs:61-67`; `Services/EntitlementMapping.cs:75` (Backend) |
| **The booking limit is what the person can earn in the whole year** plus days brought in. So a debt from an earlier year arises only when something is corrected later | `E/SkemaEndpoints.cs:2022-2028`, `:2070-2072` |
| **The leader** gets no debt on any page. The server answers a leader on the balance summary (when the month is sent) and on the year overview | `E/BalanceEndpoints.cs:102-109`, `:746`; `F/pages/ArsoversigtPage.tsx:171` |

**What follows from this:** the list cannot rest on the close, nor on the settled rows. It must work the debt out when it is read.

## Proposed Approach

1. **One rule, worked out live.** `SK/Calendar/VacationDebt.cs` learns the finished year: earned at 31 August, plus brought in, minus taken. Planned days do not count, as in the leaving year: a day not held is not owed. A new reader, `I/VacationDebtReader.cs`, uses `ValuateForReadAsync` for every finished year of a person, settled or not. It adds `pending_used_delta`, so a correction in a settled year counts at once. HR's list, the decision and the employee's page all use this reader.
2. **When a case exists.** From 31 August, when August is earned, never before. The leaving year is not in it; it has its own row. The SQL picks only years where more days are taken than were brought in. That is safe, because nobody earns less than 0. The debt rule itself is never written in SQL.
3. **One new table for the decision,** `vacation_debt_decisions`: one row per person and vacation year, with cause, outcome, reason, days at the decision, who, when and a version. An audit table keeps every earlier version. The settlement row cannot hold it: with the close off there is none, and it would come too late.
4. **One list and one form for HR** in the follow-up page (`F/pages/admin/opfoelgning/FollowUpLists.tsx`), with a tile. Waiting cases first, decided ones below, where a decision can be corrected. New calls: `GET /api/hr/follow-up/vacation-debts` and `PUT /api/vacation-debts/{employeeId}/{entitlementYear}/decision`.
5. **The settlement stops hiding it.** A leaver's earlier year with a debt is stored as settled, not as a review of 0 days: there is nothing left to dispose of, and "tabt" would be false. The case is on the debt list. The settled numbers do not change.
6. **The employee** sees a line at the top of the year overview. The monthly balance of a settled year with an undecided debt shows the minus, not 0 (`E/BalanceEndpoints.cs:405`).
7. **The existing review list** says "Skylder 2 dage" for a debt in the leaving year. Today it shows a bare 2 under "Markerede dage" (`FollowUpLists.tsx:676`).

**Writing a decision** follows the neighbouring settlement actions (`E/VacationSettlementEndpoints.cs:420-492`):
- HR access that covers the person, leavers included; nobody in their own case (`E/OwnSettlementRefusal.cs`).
- The person's lock, then the check that they have not changed organisation.
- Version check: `If-None-Match: *` the first time, `If-Match` after that. 412 when somebody else was first.
- The page sends the number of days it showed. If the number is another now, the answer is 409 with the new one, and nothing is stored.
- Decision, audit row and event (`VacationDebtDecided`) are stored together or not at all.

**What HR sees as help with the cause:** days earned, brought in and taken; the latest change of the hire date; the latest recalculations of the year's days (the events `EmployeeEmploymentStartDateSet` and `EntitlementBalanceRevalued`), three at most. StatsTid suggests no cause. HR chooses.

## States and transitions

The state is worked out on reading, from today's debt and the stored decision. No job moves it.

| Debt now | Stored decision | State | On HR's waiting list |
|---|---|---|---|
| 0 | none | no case | no |
| above 0 | none | **waiting** | yes |
| the same as decided | either outcome | **decided** | no |
| smaller than decided, or 0 | given up | **decided**: what was given up covers it | no |
| smaller than decided, or 0 | claimed back | **changed**: the claim is too large | yes |
| larger than decided | either outcome | **changed** | yes |

At 0 days the only possible outcome is "given up", which here means that the claim is withdrawn. The days are never partly claimed: a decision is about all the days owed on that day.

| Example | What happens |
|---|---|
| **1. Mette, still employed.** Recorded as hired 1 September 2025; took 25 days. On 12 October 2026 HR corrects the hire date to 15 October 2025. She had registered nothing before that day; otherwise the correction is refused (`E/EmploymentDateEndpoints.cs:311-319`) | Earned becomes 17 × 0.07 + 10 × 2.08 = 21.99. She owes 3.01 days. The case is on the list the same day. HR chooses "mistake or correction" and "claimed back" with a reason; the row leaves the list. In January the close stores the year as settled with 0; nothing about the case changes |
| **2. Agreed vacation in advance, with unpaid leave.** Ali and his leader agreed on early vacation; then he took unpaid leave | **Not found today:** StatsTid credits full earning during unpaid leave, so it sees no debt (see Risks). If his number is wrong for another reason, such as example 1's, the case appears. HR chooses "agreed in advance", and the warning is shown before "claimed back" can be saved. It warns; it does not stop |
| **3. Jonas, a leaver.** Hired 1 October 2025, recorded as 1 September; took 25 days; last day 15 November 2026. HR corrects the hire date after he left | 2025/26: earned 22.88, so he owes 2.12 days, whether the close is on or off. 2026/27 is his leaving year and keeps its own row |
| **4. Mette, again.** On 20 November the correction proves wrong and is undone | The debt is 0, but 3.01 days were claimed. The row comes back: "Afgørelsen passer ikke længere". HR withdraws the claim with a reason. Both decisions are in the audit trail. Had the days been given up, nothing would come back |

## Texts on screen (Danish)

**HR's list**

| Place | Text |
|---|---|
| Heading and tile | Skyldige feriedage |
| Under the heading | Medarbejdere, der har holdt flere feriedage, end de havde ret til i et afsluttet ferieår. StatsTid flytter ikke dagene og trækker ikke i løn. |
| Reminder on time | Afgør sagen hurtigt: Venter I, kan kravet gå tabt. Efter 31. december opgøres et krav før skat. |
| Columns | Medarbejder · Ferieår · Skylder · Optjent, overført og holdt · Seneste rettelser · Ferieåret sluttede · Status |
| Age | 31-08-2026 (116 dage siden) |
| No correction found | StatsTid kan ikke se, hvad der har ændret tallet. |
| Status | Venter på afgørelse · Kræves tilbage · Eftergivet · Afgørelsen passer ikke længere: 3,01 dage dengang, 0 nu |
| Empty | Ingen skylder feriedage fra et tidligere ferieår. |
| Could not be worked out | 2 ferieår kunne ikke beregnes og er ikke med på listen. (with the names below) |
| Own case | Din egen sag skal afgøres af en anden i HR. |

**HR's form**

| Place | Text |
|---|---|
| Cause | Hvorfor skylder medarbejderen dage? ( ) Ferie på forskud, som var aftalt ( ) En fejl eller en senere rettelse |
| Outcome | Hvad er besluttet? ( ) Kræves tilbage. HR klarer kravet uden for StatsTid ( ) Eftergives |
| Warning: agreed in advance and claimed back | Det er tvivlsomt, om I kan kræve betaling for ferie, der var aftalt på forskud. Få det vurderet, før I rejser kravet. |
| Help: mistake or correction | Som hovedregel skal medarbejderen kun betale tilbage, hvis vedkommende burde have indset fejlen. |
| Reason (required) | Begrundelse. Skriv ikke om helbred eller andre private forhold. |
| Number changed (409) | Tallet er ændret til 2,12 dage. Se sagen igen, før du gemmer. Intet er gemt. |
| Someone else was first (412) | En anden har ændret sagen. Den er hentet igen. Intet er gemt. |

**The employee's year overview**

| When | Text |
|---|---|
| Waiting, or changed with days still owed | Du har holdt 3,01 feriedage mere, end du havde ret til i ferieåret 2025/26. HR ser på sagen. |
| Changed, and nothing is owed now | Tallet for ferieåret 2025/26 er rettet, og du skylder ingen dage. HR ser på sagen igen. |
| Claimed back | HR har den 05-11-2026 besluttet at kræve de 3,01 dage tilbage. Kontakt HR, hvis du har spørgsmål. |
| Given up | HR har den 05-11-2026 besluttet ikke at kræve de 3,01 dage tilbage. |

A waiting or changed case is shown whichever year is on screen. A decided one is shown in the year the vacation year ended.

## Open Questions

None for the owner. Two proposals he may want to change are assumptions 1 and 2.

## Assumptions (correct me if wrong)

1. **The employee does not see HR's reason,** only the outcome and the date. The reason is HR's note for the record; it can name the leader or a mistake.
2. **The leader sees neither debt nor decision.** It is a pay matter between HR and the person. HR can ask the leader whether vacation in advance was agreed. As today, a sent month's balance can show a minus.
3. HR sees the employee's line when it opens the person's year overview through the server; no page for it is built.
4. A person who has left cannot log in, so HR has to tell them. As since S157.
5. Age is counted from the end of the vacation year, not from the correction. An unrelated correction must not make an old case look new.
6. No real data: the database is reseeded, nothing is migrated.

## Acceptance Criteria

| # | Criterion | Red when |
|---|---|---|
| 1 | Mette: 3.01 days on the list on the day of the correction, **with the close switched off** | the list reads settled rows |
| 2 | The same year on 30 August: no case. On 31 August: a case | the year is judged before August is earned, or a day late |
| 3 | Mette's year already settled, with days moved to the next year, then corrected: the case is on the list with no re-settlement | the stored snapshot is used |
| 4 | More days taken in a settled year (`pending_used_delta`): they count | only `used` is read |
| 5 | Jonas: 2.12 days for 2025/26, once. The leaving year is not on the list | the two are mixed or doubled |
| 6 | A leaver's earlier year with a debt is stored as settled, with no 0-day review row. With days left, the row is as today | the cut to 0 still reaches HR |
| 7 | A remainder of −0.005 is no debt; −0.006 is 0.01. The same on the list, in the decision and on the employee's page | the rule is rounded or repeated in SQL |
| 8 | Every row of the state table, tested one by one | a decided case stays lost, or comes back for nothing |
| 9 | A reason of blanks, an unknown cause, or "claimed back" at 0 days: 422, nothing stored | the check is only on the page |
| 10 | The number changed between reading and saving: 409. Two at once: exactly one is stored, the other gets 412 | the version or the days are not checked under the lock |
| 11 | One's own case: 403, whatever the role. HR of another organisation, a leader, and a person with HR in A and leader in B for somebody in B: 403. HR for a leaver: allowed | the check follows the role and not the scope |
| 12 | A decision writes row, audit row, event and audit projection, or none. A correction keeps both versions | something is stored outside the transaction |
| 13 | After any decision: next year's days brought in, pay lines and settled rows are unchanged | StatsTid moves or deducts |
| 14 | "Agreed" and "claimed back" together show the warning before saving. It can be saved | the warning is missing, or it blocks |
| 15 | The employee sees days, outcome and date, never the reason. A leader who asks the server gets no debt | the reason or the case leaks |
| 16 | A settled year with an undecided debt shows a minus in the month's balance, not 0 | "0" is shown where days are owed |
| 17 | One person whose year cannot be worked out is named; the others are still listed. Their own page says nothing rather than 0 owed | one failure empties the list, or is silent |
| 18 | The review list says "Skylder 2 dage" for a debt in the leaving year | it reads as days left |

## Risks & Conflicts

1. **Unpaid leave is invisible.** The owner's own example of an agreed advance does not produce a debt in StatsTid. Whether and how unpaid leave stops earning is **not researched** here. It needs the law research and a register row of its own; until then this task keeps its promise for corrections only.
2. **ADR-033 D6 says a settled year is read as recorded, never recalculated.** The debt list does recalculate, on purpose: it asks whether the record is still true, as the correction list does. ADR-033 needs a note. What is paid, moved and settled still follows the record.
3. **Speed.** Every person who took vacation is valued for every finished year, one at a time. The transfer list already does this for one year. Measure it on a large seeded organisation and record it in the performance register. If it is slow, the first step is to value only years changed since the last check, not to write the rule in SQL.
4. **Two lines for one correction:** the debt list and the correction list can both name the same year. They are different jobs: decide about the days, and settle the year again. Days already *paid out* in a settled year are the second job and are not on the debt list.
5. **A decision does not claim anything.** "Kræves tilbage" is a note. The text says that HR handles the money outside StatsTid.
6. **For a leaver, the close demands the agreement's terms at the time** (`I/VacationSettlementService.cs:1883-1892`), but the reading path can fall back to today's. The plan must make the reader as strict for leavers.

## What is left out

- The leaving year's own choices (set-off in the last pay is parked, `E/VacationSettlementEndpoints.cs:437`). With the close off, a debt there is still not shown to HR; this is a gap for the register.
- A warning when vacation is taken in advance (QUAL-382), and særlige feriedage, which cannot be booked in advance.
- Entering a case by hand, partial claims, reminders, letters to the employee, and any link to pay.
- A button for settling a year again. That is still done without a page.

## Task split

| Part | Agent | What | Size |
|---|---|---|---|
| A | `data-model` | Two tables in `init.sql`, `db-schema.md` regenerated; the event, its serializer entry and audit mapper; `I/VacationDebtDecisionRepository.cs` | S |
| B-T, C-T | `test-qa` | Criteria 1 to 13 and 15 to 17 as failing tests first. `VacationDebtTests.cs:100-101` says today that a finished year is not judged, and changes | M |
| B | `backend-infrastructure`, extended to `SK/Calendar/` | The rule, the reader, the leaver's settled row, the two calls | M |
| C | `backend-infrastructure`, after B | `E/BalanceEndpoints.cs` and its contract; the review list's debt | S |
| D | `ux`, after the types | Tile, list, form, the employee's line; criteria 14 and 18 | M |
| Records | Orchestrator | ADR-033 note, HRP-034, the event catalogue, QUAL-369 and QUAL-372, a row for unpaid leave and one for the leaving year | S |

Order: A, then the tests, B, C, D. One owner at a time for `VacationSettlementService.cs`. The access rules in B get a security review. **If something must be cut:** part 7 of the approach first, then the list of latest corrections. The employee's line is not cut; the owner decided it.

## Readiness: READY for review

Nothing blocks planning. Risk 1 needs the Orchestrator's ruling on where unpaid leave goes.

## Revision history

- **Draft 1**, 2026-12-25: first version, from the owner's option A and the Orchestrator's seven leans. Departures: no year-end row is used (leans 1 and 2); the debt is worked out live in settled years too; the unpaid-leave example does not arise (lean 3).

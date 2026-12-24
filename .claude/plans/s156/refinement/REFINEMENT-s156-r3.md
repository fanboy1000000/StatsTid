# Refinement: Sprint 156, the leader sees blank days, admin screens tell the truth, vacation is counted by the day

*Draft 3, 2026-12-24, by the Planning Drafter for the Orchestrator. Rulings: `.claude/plans/s156/rulings/owner.md` and `orchestrator.md`, cited below as "ruling 1" to "ruling 30". The code is the same as at S155's close, `5b59dbe8`. Nothing was built, tested or run: every "today" below comes from reading the code.*

| Short name | File |
|---|---|
| AE, AD, BE, SE, CE, UE | `ApprovalEndpoints.cs`, `AdminEndpoints.cs`, `BalanceEndpoints.cs`, `SkemaEndpoints.cs`, `ConfigEndpoints.cs`, `UnitEndpoints.cs`, all in `src/Backend/StatsTid.Backend.Api/Endpoints/` |
| VSS | `src/Infrastructure/StatsTid.Infrastructure/VacationSettlementService.cs` |
| AM | `src/SharedKernel/StatsTid.SharedKernel/Calendar/AccrualMath.cs` |
| TO, MG | `TeamOversigt.tsx`, `ManagerSkemaGrid.tsx` in `frontend/src/pages/approval/` |
| OP | `frontend/src/pages/admin/opfoelgning/OpfoelgningPage.tsx` |
| PO, WT, RM | `PositionOverrideManagement.tsx`, `WageTypeMappingManagement.tsx`, `RoleManagement.tsx` in `frontend/src/pages/admin/` |
| SPA, PD | `StrukturPanel.tsx`, `PersonDrawer.tsx` in `frontend/src/pages/admin/enhedsspor/` |
| CM, PE | `frontend/src/pages/config/ConfigManagement.tsx`, `frontend/src/components/config/ProfileEditor.tsx` |

## What You Asked For

The leader sees that a month was sent with blank days, admin screens stop showing "nothing" when something failed, and vacation in part months is counted by the day.

## What You Actually Need

| Finding | Verdict | What the person meets today |
|---|---|---|
| QUAL-358 | Confirmed | The leader's list says nothing about accepted blank days. The dates already reach the opened month, but nothing prints them |
| QUAL-322, follow-up tiles | Confirmed for 10 of 11 tiles | HR reads "0 måneder" when the read failed or has not finished. Only "Ikke modtaget af løn" is honest |
| QUAL-322, payroll codes page | **No longer true, fixed in S152** | Nothing left to do |
| QUAL-322, roles page | Confirmed | A global role can never be granted |
| QUAL-279 | Confirmed | On the position page, one administrator can overwrite another without a warning |
| QUAL-323, mix-up | Confirmed, but the register describes it wrongly | HR clicks Bo and can get Anna's details, with Bo's unit and approver around them |
| QUAL-323, retry | Confirmed | After a half-saved change every new try is refused, and nothing says what was saved |
| QUAL-324 | Confirmed, and wider | The page opens on an ended agreement version, and a change reaches back in time. A local administrator is also told, wrongly, that no central agreement exists |
| QUAL-320 a, b, d | Confirmed | Made-up agreement codes are stored, a hidden absence type leaves no trace, and a duplicate unit name gives a bare server error |
| QUAL-320 c | **No longer true, fixed in S152** | A blank pay code is refused by the server and by the table |
| QUAL-308 | Confirmed | Hired 31 March with last day 1 May gives 6.25 vacation days. The law gives 2.22 |
| QUAL-360 | Confirmed | Hired 1 July 2025, a person can book 5 særlige feriedage but has earned about 2.5 |

**Corrections a builder needs**

| The register says | The code shows |
|---|---|
| 322: a failed payroll-code edit or delete shows no message | Said in the row (`WT:760-764`), or above the list when the row is gone (`WT:509-521`). S152, TASK-15223 |
| 322: that page saves with a refreshed version | It sends the version the edit opened on, or one the person has seen and chosen (`WT:404-410`, `:729`). Pinned by `WageTypeMappingManagement.concurrency.test.tsx` |
| 322: "all" tiles show 0 | The eleventh tile already says "Kunne ikke hentes" (`OP:314-319`) |
| 279: `:294-334`, `:361` | The save is `PO:287-308`, the switch `PO:310-324`, the conflict banner `PO:351-362` |
| 323: "one person's data under another's name" | The drawer's title and fields are both the late person's (`PD:657`). The *surroundings* belong to the one clicked: unit, leader mark and approver come from the clicked row (`SPA:1823-1827`) |
| 324: `ConfigManagement.tsx:297` | `CM:287` |
| 320a: three places | Correct for create, change of user and change of agreement code. The user change can also write the code into a planned change (`AD:4541-4575`); one check before the write covers both |
| 320b: "accepts any text" | Correct. **No screen calls the route**; only the generated types mention it |
| 320c: a mapping may be blank | Refused at `WageTypeMappingEndpoints.cs:129`, `:415`, `:725`, and by a CHECK (`init.sql:144`). `WageTypeMappingBlankCodeTests.cs` holds it |
| 308: `VacationSettlementService.cs:1008` | `VSS:1007` and `:1911`, plus `:1913` |
| 360: `SkemaEndpoints.cs:2047`; `BalanceEndpoints.cs:1144` | S155 moved them: `SE:2074`, `BE:1161`. `BE:356` is unchanged |

**The shared causes.** Three small patterns explain most of Part B, and two of them already exist in the code:

1. *A failed read is dropped.* The hooks report the error, but the page does not use it (`OP`, `RM:59`, `:65`, `CM:99`, `:284`). One small component, `ReadFailed`, says "… kunne ikke hentes" and offers "Prøv igen". Today about a dozen files write this by hand; only the pages in this sprint switch to it.
2. *An edit sends the version from the list, not from the moment it was opened.* The payroll codes page has the finished pattern. The position page copies it.
3. *Part C has one cause too:* the calculation never looks at the day of the month and never stops at the end of the year. Both are corrected inside one method.

## Proposed Approach

No data is migrated; the database is reseeded.

### Part A: the leader sees blank days (QUAL-358)

The contract is K8 in `PLAN-s155.md`, ruled A by the owner.

- **The list.** Each row gets `blankWeekdays`, a list of dates. It is null when the month is not sent, by the same rule that hides the hours (`submittedToManager`, `AE:1549`, `ApprovalVisibility.cs:59`). A rejected or reopened month therefore shows nothing. The days are stored with the month (`ApprovalPeriod.cs:45`), and the list already reads the whole period row (`AE:1265-1268`), so no new query is needed.
- **The mark.** "4 tomme dage" or "1 tom dag" in the "Advarsler" column (`TO:1179-1187`), beside "Manglende fordeling" when both apply. No mark at none. It is text, not only a colour, and it neither blocks nor asks anything on approval.
- **The opened month.** "Tomme dage: 3., 4., 5. og 6. marts" above the grid in MG. The month read already brings the dates (`SE:780-781`, `MG:106`). HR's list for people who have left uses the same component (`FollowUpLists.tsx:430`) and gets the line with no extra work. HR's list itself gets no mark; the ruling is about the leader's list.

### Part B: admin screens tell the truth

**B1. The follow-up tiles (QUAL-322).** A tile has three states (ruling 20):

| State | The tile shows |
|---|---|
| First read under way | "Henter…" |
| Read again, for example after a decision | The number it had |
| The last read failed | "Kunne ikke hentes" and no number, also when there was one before |

- The payroll tile keeps its stricter rule from S153: it shows no number while it is being re-read either.
- One line above the tiles says which reads failed, with one "Prøv igen" that reads only those again. A button on each tile is not possible, because the whole tile is already a button (`ProcessTile.tsx`).
- **Found here:** the full lists behind "Forbi frist" and "Sidste måned ved fratrædelse" keep a failed read until the page is reloaded. The code counts a failure as "landed" (`OP:88-134`, `useLazyFollowUpLoad`). A failed list is read again the next time it is opened.

**B2. The roles page (QUAL-322). Smallest honest fix, not a rebuild.** Role administration moves to Statens Brugeradministration before go-live, so the page is not developed.

- With scope "Global", no organisation is sent and the field is hidden. The server's rule is right and stays (`AD:3532`).
- Failed reads of organisations and users use `ReadFailed`, instead of "Ingen brugere fundet" (`RM:174-177`).
- The page gets its first test. Nothing else is touched.
- *The alternative was to leave it.* It costs a few lines, and without it nobody can appoint a global administrator from the screen.

**B3. The position page (QUAL-279).** The edit and the switch on or off remember the row as it was when they were opened, and send that version. If the row has changed meanwhile, the page does as the payroll codes page does (`WT:442-444`, `:724-735`): it shows what is stored now beside what was typed, and the person chooses. A switch closes instead and says why, since nothing was typed. The quota dialog already works this way (`EntitlementSection.tsx:216-218`, `:407`).

**B4. The person drawer (QUAL-323, with QUAL-361). TASK-15608.**

- **One number per opening (rulings 6, 25).** Each opening takes a number, and closing takes one too. An answer with an old number changes nothing in the newer drawer. This covers the reads and all three writers: "Gem", removing the person, and the approver's section. Today a finished save or removal closes whichever drawer is open (`PD:638`, `:1017-1020`). A late write still refreshes the lists, and a message names the person.
- **A field that could not be read is locked, and the save itself refuses to send it (rulings 4, 26).** Today it looks "not filled in" (`PD:302-304`). "Prøv igen" reads that field alone. The child's sick day then uses its own version from that read; the person's version is never moved forward by it.
- **Somebody else's version is never adopted (ruling 5).** `useEditPerson.ts:459-470` does that today for the child's sick day, and is removed.
- **The person's own agreement code is always in the menu.** AC_RESEARCH is shown as "AC" today (`editPerson/types.ts:11`, `StamdataSection.tsx:107`).

**After "Gem" (rulings 23, 24)**

| Outcome | The drawer |
|---|---|
| Nothing was stored | Stays open with everything typed, and says why |
| Something was stored, but not all | Names each step: "Gemt: navn, organisation og enhed. Ikke gemt: deltid 0,8 – [årsag]. Leder af Drift – ikke forsøgt." Fields and "Gem" are locked, the lists are read again, and one button is left: **"Hent medarbejderen igen"** |
| A colleague changed the person (412, or 409 for the child's sick day), or no clear answer came | Locked, with the same button. An unclear answer is called "uvist", never "ikke gemt" (`lib/unknownOutcome.ts`) |

- Creating a person follows the same table. The button then opens the new person.
- **Telling the outcomes apart works for every step,** because each is one request and one transaction, a transfer with its new unit included. Two places drop the status code and must pass it on: `usePlacement.ts`, and creation (`useAdmin.ts:325`).
- **Opening again from inside works, if the lists are read first.** Unit, leader mark and approver come from the list row of the first click (`SPA:1823-1828`), which is out of date after a move. A person who was moved to another organisation is opened there, the way the search does it (`OrganisationOgMedarbejdere.tsx:129-135`). If the list cannot be read, which is silent today (`useRoster.ts:114`), the drawer stays locked and says so. If the person is no longer in a list HR may see, it closes and says so.

**Two changes keep the half-saved case rare** *(to confirm, see Points for the Orchestrator)*. Today the name request is always sent, and the server always stores it as a new version (`AD:2175-2194`, `useEditPerson.ts:297-298`). So every refused part-time change would count as half saved.

- The name request and the part-time request are sent only when something in them was changed, when the change is also to apply to a planned change, or when the date is not today.
- The save stops at the first refusal. Today it goes on (`useEditPerson.ts:192-194`).

**B5. The local agreement page (QUAL-324).** One read gives the whole page its facts: `GET /api/config/constraints`, which every logged-in person may already use (`CE:29-51`). It returns one row per agreement and version in force centrally.

- **The right version.** Each row says whether its version applies today. The server works it out with `OkVersionResolver` on the Danish date, `CopenhagenBusinessDate.Today(timeProvider)` (ruling 21), so the page does not open on the ended version just after midnight on 1 April. The page opens on that one. The two hand-written lists (`CM:47-58`) are replaced by the rows. An ended version can still be chosen, and then a line says that changes only affect days when it applied.
- **The right central values.** `CM:99` reads a list only global administrators may see (`AgreementConfigEndpoints.cs:45`) and drops the refusal. A local administrator, for whom the page is made, is therefore told "Ingen aktiv central konfiguration fundet". The page uses the read above instead. It lacks 11 of the 19 values shown (`PE:86-106`), so they are added (ruling 1).
- **The right date.** "Gælder fra" starts as today, not as the old profile's start (`PE:794`). For an ended version it starts empty. The date alone no longer counts as a change (`PE:200-204`), so "Gem" stays off until a value is changed on an existing profile.
- **The past is a choice.** An earlier date can still be picked, and then a line says so: "Ændringen gælder fra 1. maj 2026, også for måneder der allerede er godkendt eller sendt til løn." If the date is the profile's own start, it adds that the current period is corrected instead of a new one being started. That is what the server does (`LocalAgreementProfileRepository.cs:393-414`).
- **A changed weekly norm needs a Monday.** The date field empties itself and says so, as today (`MondayDatePicker.tsx`).
- The conflict banner says "Genindlæs" but has no button (`PE:343-353`). It gets one.
- A value switched on but left blank is saved as "inherit" without a word (`PE:822-829`). It is refused with "Udfyld værdien, eller slå den fra".

**B6. The server's checks (QUAL-320).**

- **a. Agreement code (ruling 18).** Creating a person, changing a person and changing the agreement code refuse, with 400 and a clear sentence, a code with no published agreement in force.
  - The question is asked for **one date: the later of the change's first day and today**, with the OK version that applies on *that same date*. It is the question the pay calculation asks (`GetInForceAsync`, `AgreementConfigRepository.cs:55-83`).
  - A change sent on 31 March 2026 with effect from 1 April is therefore checked under OK26 (ruling 27).
  - The check recognises a real code. It does **not** prove that the code applied further back: a correction dated March 2026 is checked under OK26, not OK24. A comment in the code says so.
  - A draft is not enough, so the customary-day helper (`CustomaryDayRepository.cs:72`) is not reused.
  - One check covers a planned change too, because the same code is written there (`AD:4541-4575`).
  - The OK version sent on creation (`AD:1048`) must be a known version.
- **b. Hidden absence types (ruling 19).** The route stays and gets its trail. An unknown type is refused with 400; the known ones are in `AbsenceTypeLabels`. The change, its event and its audit row are stored together, in the way units do it (`UE:1130-1152`). The last write wins, since it is one yes or no. Hiding what is already hidden writes nothing, and two equal changes at the same moment give one event, so the current value is read under a lock.
- **c. Payroll codes (ruling 3).** A blank time type, agreement or OK version is refused with 422, beside the existing check for a blank pay code (`WageTypeMappingEndpoints.cs:129`, `:415`, `:725`).
- **d. Units.** Move and delete answer 409, as create and rename do (`UE:265-268`, `:349-352`). The screen already has the sentence (`useUnitMutations.ts:61`). For a delete the answer names the unit that clashes, because deleting lifts the units below one level up (`UE:580`) and the person cannot guess which. Only the name rule (`idx_units_active_name`) is translated to 409; other database errors stay errors.

### Part C: vacation counted by the day (QUAL-308 with QUAL-360)

**Why.** Leavers get too many days on HR's payout list, and a debt can be hidden: someone who took 5 days and earned 2.22 owes 2.78, but StatsTid shows 1.25 left. No payslip is wrong today, because the pay codes are placeholders.

**C1. The rule, in one method (AM).** For each of the twelve months in the earning year, look at the days the person was employed in that month:

| The month | Vacation | Særlige feriedage |
|---|---|---|
| Employed the whole month | 2.08 | 0.42 |
| Employed part of it | 0.07 × calendar days, at most 2.08 | 0.42 × days ÷ days in the month |
| All twelve months whole | Exactly 25 | 5 |
| Not over yet | **0 (working assumption, Question 1)** | The same; see "not used before May" below |

- A month counts once its last employed day has come. That one condition covers both the ordinary month end and a leaver's last day.
- "Employed the whole month" is tested *first*. Otherwise all of February would give 1.96 instead of 2.08.
- The sum never exceeds the yearly quota. It is rounded once, to two decimals, as the last step in the method (ruling 2). Exactly half a hundredth goes to the even digit, as the settlement does today (ruling 11): 4.245 becomes 4.24.
- A missing hire date still means a full year, as today (ruling 10).
- **QUAL-360 disappears by itself:** the method counts only the twelve months of the earning year. No caller has to remember to stop.
- **Særlige feriedage are not used before May.** They are earned in one calendar year and used from 1 May the year after (`EntitlementPeriodResolver.cs:108-117`). A person hired 1 July 2025 therefore has 0 on every screen, and can book none, until 1 May 2026, and 2.52 from then (ruling 8). Today the screens show 2.5 already in December 2025, counted against the wrong year.

**C2. When the yearly quota is not 25 or 5.** The quota is a setting, while 2.08, 0.07 and 0.42 belong to 25 and 5. **As a default, the rates follow the quota in proportion** (ruling 12). No source says so, and no agreement needs it today; it only keeps the method from giving a wrong number if somebody changes the quota. The owner has been told. The comment in the code calls it a default, not law.

| Quota (only 25 and 5 are sourced) | A whole month | A day in a part month | Eleven whole months | Twelve |
|---|---|---|---|---|
| Vacation 25 | 2.08 | 0.07 | 22.88 | 25 |
| Vacation 30 | 2.496 | 0.084 | 27.46 | 30 |
| Vacation 20 | 1.664 | 0.056 | 18.30 | 20 |
| Særlige 5 | 0.42 | 0.42 ÷ days in the month | 4.62 | 5 |
| Særlige 6 | 0.504 | 0.504 ÷ days in the month | 5.54 | 6 |

All seeded agreements have 25 and 5 (`init.sql:1968` and on), so nobody meets the other rows today. Any *other* type set to monthly earning follows the second pattern (share of the month), scaled the same way. No seeded type does.

**C3. The callers.** Ten places in the Backend and the settlement call the method.

- **The rule engine's copy goes (ruling 10).** `AccrualCalculator` only passes the call on, and nothing uses it: no rule, no HTTP route (checked in the rule engine's `Program.cs`), no other service. Only its own tests do. The class and `AccrualCalculatorTests` are removed; cases that `AccrualMathTests` lacks move there. The comment in `ValidateEntitlementRequest.cs:26-30`, which refers to it, is corrected: the date fields no longer serve to work anything out.
- **The part-time parameter goes (ruling 10).** Production always sends 1, because part-timers earn the same number of days (ADR-031).
- The method must know which kind of days it counts, so it gets the type.
- The leaving date becomes a required argument (it may be null). Today it can be forgotten, and `VSS:1911`, `:1913` and `SE:2062` leave it out. The method's comment calls that harmless (`AM:51-53`); with day counting it is not. At `VSS:1911` a leaver would otherwise lose the last month. The two settlement calls pass it. At `VSS:1913` that also changes a number, when a year is valued at its end for a person whose last day is inside it: 25 becomes the day-counted figure (ruling 30).
- `SE:2062`, the booking limit for vacation, passes null on purpose, with the reason. Whether a person with a known last day may book beyond it is a recorded decision that belongs to tender epic E2 (the backlog's leaver cap), not here.
- New *termination* settlements get the basis name `S26_PART_MONTH_BY_DAY` instead of `S26_WHOLE_MONTH` (`VSS:88`, `:1985`). Year-end settlements get no name, as today: the database is reseeded, and each settlement stores its own earned figure (ruling 16). Tests that merely store the old name in a made-up settlement stay as they are.
- **Comments that describe the old formula are corrected in the same task** (ruling 16): `BE:337`, `:516`, `:621`; `SE:2042`; `VSS:997`, `:1399`, `:1899-1909`; `AM:25-56`; `DefaultEntitlementConfigs.cs:90`; `init.sql:1970`, `:1980`.

**A person who leaves and comes back in the same year (ruling 17).** StatsTid stores one hire date and one last day per person, so it cannot count two periods.

- **The normal way is refused.** Once the last day has passed, moving the hire date past it gives 409 (`EmploymentDateEndpoints.cs:274-289`). The refusal says that a rehire is a second period, which StatsTid does not have yet (ADR-040 D1).
- **One way round exists.** HR can clear the last day, if no settlement is active for the year (`:650-703`), or after the settlement was reversed. The person then counts as employed the whole time, and *the gap earns vacation*. That is so today too; this sprint neither causes nor cures it.
- **A second user record** for the same person is counted by itself, by its own dates. That gives the right days, in two places.
- The cure is the rehire part of ADR-040, already in the backlog (`ROADMAP.md:469`). The method's comment says that it counts one period.

**C4. What the person sees.**

- The Ferie card on the month page, the yearly table and the balance curve count to the end of the month shown. The card and the table are labelled "ved månedens udgang".
- The vacation tile in the yearly overview is the only figure that uses today's date (`BE:1371`). It subtracts all vacation registered in the vacation year, next summer's too (`BE:1366-1367`, `:1390`). The calculation stays, and the label says what it is: **"Optjent til i dag minus al registreret ferie"** (ruling 14).
- A minus there is therefore ordinary. Example on 15 October, with 15 days booked for July: 2.08 − 15 = −12.92. By July the person has earned enough. It is not a debt, and not vacation taken in advance.
- Example on 15 October, nothing registered: the tile shows 2.08 and the card 4.16. Without the labels that looks like an error.

**C5. What it changes in documents** (Orchestrator only): SPRINT-70 D-B is superseded; ADR-033 D9 (a) is answered; ADR-040 D9, ADR-030 D1 and D6 and ADR-031 D2 are amended; ADR-030 D1 also records that the rule engine's function is gone (ruling 30); `SYSTEM_TARGET.md:470` and `danish-agreements.md:204` get the day rule. The details are in the research file. For Part B, `DEP-004:99` is corrected: no screen calls the route for hidden absence types.

**If the owner answers Question 1 differently.** Only one condition in the method, the test rows for a month under way (C-4, C-9a, C-12) and the labels change. The card, the table, the settlements and the bookings of vacation and særlige feriedage are the same under all three answers. One exception exists on paper (ruling 13): for any *other* type set to monthly earning, a person may book what is earned on the day of absence (`SE:2074`), so there the answer would move the limit. No agreement has such a type.

## Do all three parts fit one sprint?

**Yes, as a full sprint.** Part A is S, Part B is M to L (the drawer is one task again, and simpler), and Part C is M: one method, few callers, but many test numbers.

They do not get in each other's way: Part C shares no code file with A or B. Only the generated API files and the documents are common, and those are the Orchestrator's.

**Order:** A and C first, because both are ruled by the owner. **If something must go, cut from the end of B:** first B2 (the roles page), then the "Genindlæs" button in B5 (ruling 24). The drawer is not cut. If the sprint is split instead, do A with C first, and B alone afterwards.

## Tasks and order

| Task | What | Role | Size | After |
|---|---|---|---|---|
| 15601 | A, server and then page | backend-infrastructure, then ux | S | – |
| 15602 | C1 to C3: the method, the callers, the forwarder removed, the basis name, comments, all test numbers | rule-engine, backend-infrastructure, test-qa | M | – |
| 15603 | C4, labels | ux | XS | 15602 |
| 15604 | B6 with ruling 3, and the read for B5 | backend-infrastructure | M | – |
| 15605 | `ReadFailed`, B1, B2 | ux | S | – |
| 15606 | B3 | ux | S | – |
| 15607 | B5, the page | ux | M | 15604, 15605 |
| 15608 | B4: the right person, unread fields, what was stored, open again | ux | M | 15605 |

15602 is one task because the method and its callers must change together to build.

**Shared files**

| File | Who |
|---|---|
| CE | 15604 alone: both the absence types and the read for B5 |
| `frontend/src/components/ui/index.ts` | 15605 adds `ReadFailed`; 15607 and 15608 wait for it |
| PD, SPA, `ApproverSection.tsx`, `OrganisationOgMedarbejdere.tsx`, `useEditPerson.ts`, `usePlacement.ts`, `useAdmin.ts`, `useRoster.ts` | 15608 alone |
| `init.sql` | 15602, two comments only |
| BE, SE, VSS | 15602 alone. Part A only *reads* what SE already sends |
| AE, `ApprovalResponses.cs`, TO, MG | 15601 alone |
| `openapi.json`, `api-types.ts`, registers, ADR notes, `FRONTEND.md`, the audit catalogue | The Orchestrator |

**Not in this sprint**

- The leader's hours for people on vacation (QUAL-359); unsaved text when changing form (QUAL-342); Danish letters (QUAL-340), except in sentences rewritten here.
- Other pages with a hand-written read error.
- Unpaid leave inside a month (§ 5 stk. 2-3 of the vacation act), and the booking limit for leavers (E2).
- Two employment periods for one person (ADR-040).

## Open Questions

*One question. It is already with the owner.*

### Question 1: what does a person have in a month that is not over?

Vacation is earned month by month. Today StatsTid gives the whole month from the 1st. Example: employed since before 1 September, nothing registered, looking on 15 October.

| Option | The tile shows | Good | Bad |
|---|---|---|---|
| **A. Nothing until the month is over** | 2.08 | It is what the state's guide says: a month is credited at its end | The tile and the card differ until 31 October, so both need a label |
| B. By the day | 3.13 | Grows evenly | Not the state's rule: the day rate is for part months of employment |
| C. The whole month at once, as today | 4.16 | No change for the reader | Shows days that are not earned yet |

What a person may book of vacation and særlige feriedage is the same under all three. The tile can go below zero under all three, when next summer is booked, so that is no argument either way. **Recommendation: A**, because it follows the guide. *Working assumption in this document: A.*

**Told, not asked:** 2.08 rather than 25 ÷ 12 and one rounding at the end (they follow from the sources); scaling by the quota (a default, not from a source); the roles page gets the smallest fix; "Gælder fra" starts as today (as in the agreement editor and the drawer).

## Assumptions

1. The database is reseeded. Nobody cleans up stored made-up agreement codes or settlements on the old basis.
2. The leader's mark follows the stored days: if the month is sent again, the new days replace the old.
3. The central agreement values in B5 may be read by every logged-in person. They are the content of public agreements, and 9 of them are open that way today (ruling 1).
4. HR may still correct a local profile back in time; it only has to be chosen.
5. The vacation figures do not change any pay calculation. The settlement line stays in StatsTid until real pay codes exist.
6. One person has one employment period. See C3 for what happens otherwise.

## Acceptance Criteria

*"Red first": the test is shown to fail on `483d50e2`. "GUARD": it passes there too, and must keep passing.*

| # | Criterion | Test |
|---|---|---|
| A-1 | A month sent with four blank days returns the four dates, and the list shows "4 tomme dage"; one day shows "1 tom dag"; none shows no mark. Red first | `TeamOverviewAggregateTests`, `TeamOversigt.test.tsx` |
| A-2 | A month that is a draft, rejected or reopened after being sent returns null and shows nothing. Red first (the field does not exist) | `RejectedMonthVisibilityTests`, `TeamOverviewAggregateTests` |
| A-3 | The opened month shows "Tomme dage: 3., 4., 5. og 6. marts" to a leader, and to HR for a person who has left. A month without any shows no line. Red first | `ManagerSkemaGrid.test.tsx`, `FollowUpLists.test.tsx` |
| A-4 | Both marks show when a month has blank days and missing allocation. Approving, one or many, asks no new question. The second part is a GUARD | `TeamOversigt.test.tsx`, `TeamOversigt.bulkApprove.test.tsx` |
| B-1 | For each of the 11 tiles: a first read shows "Henter…"; a failed read shows "Kunne ikke hentes" and no number, also when a number was shown before. Red first for ten | `OpfoelgningPage.test.tsx`, one row per tile |
| B-1a | A tile that showed 4 still shows 4 while it is read again after a decision, and then the new number. The payroll tile shows "Henter…" instead. GUARD | same |
| B-2 | With two failed reads, "Prøv igen" reads those two and no other. Red first | same |
| B-3 | A full list that failed is read again when it is reopened; one that succeeded is not. The first part red first | same |
| B-4 | Granting a role with global scope sends no organisation; with "Kun organisation" it sends one. Red first for global | new `RoleManagement.test.tsx` |
| B-4a | A local administrator who sends what the page now sends (global scope, no organisation) gets 403 and no row is stored, for an ordinary role and for GLOBAL_ADMIN. GUARD | `RoleAssignmentGrantRevokeEndpointTests` |
| B-5 | A failed read of organisations or users says so, and never "Ingen brugere fundet". Red first | same |
| B-6 | The list is re-read under an open edit on the position page, with the row changed: the stored values are shown beside the typed ones, and nothing is sent until the person chooses. An open switch closes and says why. Red first | `PositionOverrideManagement.test.tsx` |
| B-7 | The row is changed by another *without* a re-read: the version from the opening is sent, and 412 gives the banner with the typed values kept. GUARD | same |
| B-8 | Anna is clicked (slow), closed, and Bo is clicked. Anna's late answer, or late error, changes nothing in Bo's drawer. The same when Anna was opened by search. Red first | `StrukturPanel.test.tsx`, held reads |
| B-8a | For each of the three writers ("Gem", removal, the approver's section), held and then answered with success and with failure: Anna's drawer is closed, Bo's is opened and typed in. Bo's drawer stays open with the typing and no error, the lists are read again, and the message names Anna. The same when Anna is opened again instead of Bo. Red first for "Gem" and removal | `StrukturPanel.test.tsx`, six rows |
| B-8b | Somebody else creates the child's-sick-day setting first: our save gets 409, their version is not adopted, the drawer is locked, and nothing more is sent. The same for a 412 on the person. Red first | `PersonDrawer.test.tsx`, with a fake server that checks versions |
| B-9 | The name is stored and the part-time change is refused: the message names both, with the reason and the typed value. Fields and "Gem" are locked. "Hent medarbejderen igen" shows the stored name and the old part-time, and the next "Gem" succeeds. Red first | `PersonDrawer.test.tsx`, `useEditPerson.test.tsx`, same fake server |
| B-9b | Only the part-time is changed, and it is refused: one request was sent, nothing was stored, and the drawer stays open with what was typed. Red first (today two requests, and the first is stored) | same |
| B-9c | The date is moved back and the values are left alone: both requests are still sent. The same when "også den planlagte ændring" is ticked. GUARD against leaving out too much | `useEditPerson.test.tsx`, `PersonDrawer.scheduledChange.test.tsx` |
| B-9a | A transfer is stored and the part-time change is refused: the message says that organisation and unit are stored, and both organisations' lists are read again. "Hent medarbejderen igen" opens the person in the *new* organisation, with the new unit and approver. The same when the move is stored and "gør til leder" or "ikke længere leder" fails. Red first | `usePlacement.test.tsx`, `StrukturPanel.test.tsx` |
| B-10 | No answer comes, or the server answers 500: the message says "uvist", the drawer is locked, and nothing is called "ikke gemt". One row for each step, creation included. Red first | `useEditPerson.test.tsx`, `usePlacement.test.tsx` |
| B-10a | The list cannot be read after a half-saved change: the drawer stays locked and says so, and does not open on the old row. Red first | `StrukturPanel.test.tsx` |
| B-11 | The person is created but the placement fails: the message says "oprettet, men ikke placeret i [enhed]", and the button opens the new person. If only the leader step fails, it says "placeret i", never "ikke placeret". Pressing "Opret" again is not possible. Red first | `PersonDrawer.createProfile.test.tsx` |
| B-12 | A field was not read, and the save is asked to send another value for it, or its switch was touched: no request goes out for it. One row each for birth date, hire date and child's sick day. Red first | `useEditPerson.test.tsx`, at the save itself |
| B-12b | In the drawer the unread field is locked and says "Kunne ikke hentes", and saving a new name leaves the stored date as it was. The lock is red first | `PersonDrawer.test.tsx` |
| B-12a | "Prøv igen" reads that field alone and keeps what was typed elsewhere. The child's sick day can then be saved with the version from that read. If somebody else changed the person meanwhile, saving the birth date is still refused. Red first | same |
| B-13 | A person on AC_RESEARCH is shown as AC_RESEARCH, and saving another field does not change the code. The first part red first | same |
| B-14 | The local page opens on the version the read marks as in force. The read marks OK24 on 31 March 2026 and OK26 on 1 April, and on 31 March at 22:30 UTC (00:30 on 1 April in Denmark) it marks OK26. Red first | `ConfigManagement` test; `S119ConfigSpecRuntimeTests` with a fixed clock |
| B-15 | A **local** administrator sees the central values. A failed read says so, and never "Ingen aktiv central konfiguration". Red first | same |
| B-16 | A changed cap on a profile from 1 May, with the date untouched, is sent with today's date. With only the date changed, "Gem" is off. Red first | `ProfileEditor.test.tsx` |
| B-17 | An earlier date shows the sentence about the past; the profile's own start date also says that the current period is corrected. An ended version starts with an empty date. Red first | same |
| B-18 | After a conflict, "Genindlæs" fetches the profile. A value switched on but blank is refused and not sent. Red first | same |
| B-19 | Create a person, change a person, change the agreement code: "HKK", "hk" and a code that exists only as a draft each give 400, and nothing is stored, no event and no audit row. AC, HK, PROSA, AC_RESEARCH and AC_TEACHING pass. The refusals red first | `AdminEndpointsAgreementCodeTests` |
| B-19a | A made-up code dated ahead, and a made-up code sent with "bevar i den planlagte ændring", give 400, and the planned change is untouched. Red first | same |
| B-19b | Creating a person with OK version "OK99" gives 400 and stores nothing. Red first | same |
| B-19c | Sent on 31 March 2026 with effect from 1 April, for a code in force only under OK26: accepted. A published code that takes effect after the date checked: 400. The refusal is red first; the acceptance is a GUARD that fails if the check uses today | same, fixed clock |
| B-20 | A code published only under OK26: a correction dated March 2026, sent in December 2026, passes the check. That is the stated limit of ruling 18, not a proof that the code applied in March. A correction dated 2019 with a known code passes too. GUARD | same |
| B-21 | Hiding "CAREDAY" gives 400 and stores nothing. Hiding "CARE_DAY" stores the row, one event and one audit row with the actor and the organisation. If the event cannot be stored, neither is the row. Hiding it again writes nothing, and two equal changes at the same moment give one event and one audit row. An administrator of another organisation gets 403. Red first, except the 403 | new visibility regression test |
| B-22 | Moving a unit to where its name exists: 409, nothing changed. Deleting a unit whose child clashes one level up: 409 that names the child, and the unit is still there with its members and leaders. Red first | `S104UnitManagementTests` |
| B-22a | A database error that is not about the name is not answered with 409. GUARD, shown to fail when every database error is translated | same |
| B-23 | Creating or changing a payroll code, or filling a gap, with a time type, agreement or OK version that is missing, empty or only spaces gives a refusal and stores nothing, no event and no audit row. Red first | `WageTypeMappingBlankCodeTests` |
| C-1 | Hired 31 March, last day 1 May: 2.22 vacation days and 0.45 særlige. Red first | `AccrualMathTests` |
| C-2 | Whole February 2.08; 27 days of February 1.89; 30 of 31 days 2.08; hired 15 March, March alone 1.19; 1 September to 15 March 13.53; eleven whole months 22.88; twelve 25. Red first | same |
| C-3 | Særlige: hired 10 October, October alone 22/31 of 0.42 = 0.30; seven whole months 2.94; hired 2 January, the whole year 5 (not 5.03); hired 26 February 2026, the whole year 4.24 (not 4.25, ruling 11). Red first | same |
| C-4 | (Question 1 = A) On 15 October: 2.08. On 31 October: 4.16. With last day 20 October: 2.08 on the 19th, 3.48 on the 20th. Red first | same |
| C-5 | Hired 1 July 2025: **0** særlige feriedage in December 2025 and April 2026, and **2.52** from May 2026, on the card, in the yearly table and as the booking limit. Booking one day in December 2025 is refused. In May 2026, 3 days are refused and 2.5 pass. Red first | `BalanceSeriesTests`, `YearOverviewTests`, `SkemaAccrualCapTests`, with literal numbers |
| C-6 | The quotas in C2's table give its numbers, as the default they are. Quota 0 gives 0. A missing hire date gives a full year | `AccrualMathTests` |
| C-7 | Termination on 15 March stores 13.53 and the new basis name; the payout request copies 13.53. Red first | `TerminationSettlementTests`, `TerminationPayoutRequestEndpointTests` |
| C-7a | Hired 31 March, last day 1 May, 5 days used: the settlement waits for review with a debt of **2.78**, 0 days to pay out, the review event is stored, and no payout can be requested. Red first (today 1.25 to pay out) | same |
| C-7b | The same leaver as in C-7, under an agreement that grants the whole year at once ("IMMEDIATE"): the settlement stores 13.53, while the card shows 25. The difference is on purpose (ruling 29): the card says what may be taken, the settlement what was earned. The 13.53 is red first | `TerminationSettlementTests`, and the card's own test |
| C-7c | Last day 10 October 2026, and the vacation year that ended 31 August 2026 is still open: 25 earned for that year, sent to review, nothing paid out by itself. GUARD | same |
| C-7d | An ordinary employee's full year: 25 earned, with the same split between transfer, payout and expiry as today, and no basis name. GUARD | the existing year-end settlement tests |
| C-7e | A year valued at its end, with the last day 15 March inside it: 13.53, not 25. Read through the valuation that settles nothing (`VSS:1474-1486`). Red first | `TerminationSettlementTests` |
| C-8 | For the same person, the same earning model (monthly) and the same date, the card, the curve, the yearly table and the settlement give the same earned number, also for a hire and a leaver in the middle of a month. The number is a literal worked out by hand | `BalanceSeriesTests`, `YearOverviewTests` |
| C-9 | A whole-year employee may still book 25 days on 1 September. GUARD | `SkemaAccrualCapTests` |
| C-9a | (Question 1 = A) Another type set to monthly earning, quota 4 on the calendar year, employed since before 1 January 2026. On 30 March the limit is 0.67 and one day is refused. On 31 March it is 1.01 and one day passes. Red first (today 1 on both days) | same |
| C-10 | The new formula exists in AM only. The guard looks for its rates, `2.08m`, `0.07m` and `0.42m`, which no other executable line in `src` has today. A copy pasted into BE turns it red, and so does an AM without them; both are shown once. No leftover `/ 12m` is kept to please the old guard | `AccrualMathSingleSourceTests` |
| C-11 | The card and the yearly table say "ved månedens udgang". The tile says "Optjent til i dag minus al registreret ferie", and −12.92 shows its minus. The labels red first | `BalanceSummary.test.tsx`, `ArsoversigtPage.test.tsx` |
| C-12 | (Question 1 = A) On 15 October with 15 days booked for July, the server's tile is −12.92. Red first (today −10.83) | `YearOverviewTests` |

**Test numbers in Part C (ruling 9).**

- Expected numbers are written as literals, worked out by hand from C1's table. The task's report shows each old and new number.
- Some tests ask the method under test for the answer, so they pass whatever the formula says: `YearOverviewTests.cs:995`, `:1917-1942`. Such a helper proves only that the screen calls the method, and must say so in its comment. The rows for C-5 and C-8 do not use it.
- The research file lists 12 test files with lines. Not on its list, and to be read too: `SkemaAccrualCapTests.cs`, `TerminationCrystallizationTests.cs`, `YearOverviewSettlementClockParityTests.cs`, `RevaluationBalanceSeedTests.cs`.
- The single-source guard names `AccrualCalculator.cs` as a file that must exist. That row goes with the class.

## Risks & Conflicts

- **C changes many expected numbers at once.** A real error can hide among them. That is why each new number is worked out by hand, and why C-1 to C-3 use the official examples.
- **The new agreement-code check can turn tests red** that create people on made-up codes through the API. I found few such codes in the tests, but did not trace all. Only the test data may change.
- **B4 touches the drawer's save order,** which has been wrong twice before (S76 and S141, told in `useEditPerson.ts:291-376`). B-9 needs a fake server that refuses old versions, or it proves nothing.
- **Leaving out an unchanged request can go wrong the other way:** a date moved back with the values left alone is a real correction and must be sent. B-9c holds it.
- **B-7 is a guard against the wrong fix:** automatically taking over the new version after a conflict would make everything look fine and lose the other's change.
- **The audit projection** (ADR-026) needs a mapper and a catalogue line for the new event, or the guard tests fail.
- **ADR texts:** ADR-040 D9 calls the hire rule "already correct". It must be corrected in the same sprint, or the next reader finds two rules.

## Points for the Orchestrator

1. **To confirm before 15608 starts: the two changes in B4 that keep the half-saved case rare.** Ruling 23 calls the case rare. With today's code it is not: every refused HR field comes after a stored name request. The alternative is to lock the drawer each time, and HR types again after an ordinary typing error in the part-time field. That also works, but it is harsher than today.
2. **The register rows** QUAL-320 (c) and QUAL-322 (payroll codes) should say that S152 fixed them.

## Readiness

**READY for the next review.** Question 1 is open and has a working assumption. A different answer changes one condition, rows C-4, C-9a and C-12 and the labels, so 15602 can start, but those three rows wait for the answer.

## Findings of the reviews and where they landed

**Review 1**

*C = Codex, F = Fable, numbered in the order of each review. No finding is disputed.*

| Finding | Ruling | Where |
|---|---|---|
| C1 Unread fields can be saved | 4, 26 | B4, B-12, B-12a, B-12b. Partly confirmed: an unrelated save sends nothing today, but typing over the unseen value does |
| C2 Retry adopts another's version | 5, 23 | B4, B-8b |
| C3 An old save closes a new drawer | 6, 25 | B4, B-8a |
| C4 Placement failure described wrongly | 7, replaced by 23 and 24 | B4, B-9a, B-11 |
| C5 The open month can move a booking limit | 13 | "If the owner answers…", Question 1 |
| C6 Quota scaling shown as law | 12 | C2, C-6, Question 1 |
| C7 Part-time and rounding not stated | 10, 11 | C1, C3, C-3. The parameter is removed, so no test of 0.5 is possible |
| C8 Settlement outcomes not tested | 15 | C-7 to C-7d |
| C9 Version for the agreement check | 18, 27 | B6 a, B-19a, B-19c, B-20 |
| C10 Blank payroll keys | 3 | B6 c, B-23, TASK-15604 |
| C11 Tiles both keep and hide the number | 20 | B1, B-1, B-1a |
| C12 Leaving and coming back | 17 | C3, assumption 6, "Not in this sprint" |
| C13 Access and equal changes | 19, 22 | B6 b, B-4a, B-21 |
| F1 C-5 asked for a wrong number | 8 | C1, C-5 |
| F2 Tests that compute their own answer | 9 | "Test numbers in Part C", C-8 |
| F3 The minus on the tile | 14 | C4, C-11, C-12, Question 1. The closing suggestion is removed |
| F4 Ruling 3 missing | 3 | As C10 |
| F5 The single-source guard can pass wrongly | 16 | C-10 |
| F6 Rounding mode | 11 | C1, C-3 |
| F7 Part-time parameter and forwarder | 10 | C3 |
| F8 Scaling not in the told list | 12 | C2; the owner's file has it |
| F9 The hidden-types route has no screen | 19 | B6 b, C5 (DEP-004) |
| F10 Danish date and clock | 21 | B5, B-14 |
| F11 Promises without a criterion | 22 | B-1a, B-19a, B-19b, B-22a, B-4a |
| F12 No marker on year-end settlements | 16 | C3, C-7d |
| F13 Comments with the old formula | 16 | C3, TASK-15602 |

**Review 2** *(none disputed)*

| Finding | Ruling | Where |
|---|---|---|
| C1 Cutting 15609 drops a binding promise | 23, 24 | B4 is one task; 15609 is gone; the cut order starts with B2 |
| C2 The unread-field test proves too little | 26 | B-12, at the save itself |
| C3 The other writers have no criterion | 25 | B4, B-8a |
| C4 Retry ignores the date and the planned change | 23 | No retry in place. B-9c covers the same trap in the requests left out |
| C5 Transfer stored, then the profile fails | 24 | B4, B-9a |
| C6 Today and the later date not told apart | 27 | B6 a, B-19c |
| C7 Other monthly types have no booking test | 28 | C-9a |
| C8 Equality demanded where a difference is on purpose | 29 | C-7b, C-8 |
| F1 The late message says "not saved" when half was | 24 | B4, B-8a, B-9 |
| F2 B-8a covers only "Gem" | 25 | B-8a |
| F3 The child's sick day has its own version | 26 | B4, B-12a |
| F4 A year-end value with the last day inside the year | 30 | C3, C-7e |
| F5 ADR-030 D1 names a function that is gone | 30 | C3, C5 |

## Revision history

| Version | Date | Change |
|---|---|---|
| Draft 1 | 2026-12-24 | First version. Part C was first ordered as a sketch and is refined in full after the owner's ruling the same day |
| Draft 2 | 2026-12-24 | Review 1 (Codex BLOCKED, Fable APPROVED WITH WARNINGS) and rulings 1 to 22 worked in. B4 split in two tasks. Checked in the code: the rule engine's forwarder has no caller; what happens on a rehire |
| Draft 3 | 2026-12-24 | Review 2 (Codex BLOCKED, Fable APPROVED WITH WARNINGS) and rulings 23 to 30 worked in. No retry in place; B4 is one task. Checked in the code: opening again from inside the drawer, and telling "stored" from "not stored" |

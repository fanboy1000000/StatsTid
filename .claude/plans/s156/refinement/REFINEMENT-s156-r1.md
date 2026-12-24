# Refinement: Sprint 156, the leader sees blank days, admin screens tell the truth, vacation is counted by the day

*Draft 1, 2026-12-24, by the Planning Drafter for the Orchestrator. Rulings: `.claude/plans/s156/rulings/owner.md`. Code cited at `483d50e2` (the code is the same as at S155's close, `5b59dbe8`). Nothing was built, tested or run: every "today" below comes from reading the code.*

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

**B1. The follow-up tiles (QUAL-322).** Every tile gets the rule the payroll tile has: failed shows "Kunne ikke hentes", not yet read shows "Henter…", and a number is shown only when it was read.

- One line above the tiles says which reads failed, with one "Prøv igen" that reads only those again. A button on each tile is not possible, because the whole tile is already a button (`ProcessTile.tsx`).
- A tile that is re-read after a decision keeps its number meanwhile, so the page does not flicker. The payroll tile keeps its own stricter rule from S153.
- **Found here:** the full lists behind "Forbi frist" and "Sidste måned ved fratrædelse" keep a failed read until the page is reloaded. The code counts a failure as "landed" (`OP`, `useLazyFollowUpLoad`). A failed list is read again the next time it is opened.

**B2. The roles page (QUAL-322). Smallest honest fix, not a rebuild.** Role administration moves to Statens Brugeradministration before go-live, so the page is not developed.

- With scope "Global", no organisation is sent and the field is hidden. The server's rule is right and stays (`AD:3532`).
- Failed reads of organisations and users use `ReadFailed`, instead of "Ingen brugere fundet" (`RM:174-177`).
- The page gets its first test. Nothing else is touched.
- *The alternative was to leave it.* It costs a few lines, and without it nobody can appoint a global administrator from the screen.

**B3. The position page (QUAL-279).** The edit and the switch on or off remember the row as it was when they were opened, and send that version. If the row has changed meanwhile, the page does as the payroll codes page does (`WT:442-444`, `:724-735`): it shows what is stored now beside what was typed, and the person chooses. A switch closes instead and says why, since nothing was typed. The quota dialog already works this way (`EntitlementSection.tsx:216-218`, `:407`).

**B4. The person drawer (QUAL-323).**

- **Mix-up.** Each opening, by click or by search, takes a number, and closing takes one too. An answer with an old number is ignored: it fills nothing, shows no error, closes nothing and does not end the loading of the newer person. The search path already does this (`SPA:396`, `:448-462`); the click path does not (`SPA:888-901`), and it does not cancel a search under way either.
- **What was saved is said.** One "Gem" sends up to eight requests in turn. After a partial failure the drawer names both halves, for example: "Gemt: navn, e-mail, organisation og overenskomst. Ikke gemt: deltid og stilling. [årsag]". The save already keeps this per section (`useEditPerson.ts:177-186`), but nothing shows it. The list behind the drawer is read again.
- **The retry works.** The versions from the person's *own* finished writes are kept, also on failure. `usePlacement.ts:141-173` throws them away today and `PD:639-641` never gets them. A version from somebody else's change is never adopted: then the answer is still "ændret af en anden", and the drawer must be opened again.
- **Create.** If the person is created but placing them or making them leader fails, the drawer closes, the list is read again, and a message says: "Medarbejderen er oprettet, men ikke placeret i [enhed]: [årsag]. Åbn medarbejderen for at prøve igen." Today "Opret" again answers that the person already exists.
- **Two neighbours in the same drawer, seen by the review but never registered:**
  - A failed read of birth date, hire date or child's sick day shows as "not filled in" (`PD:302-304`). The field is locked and says "Kunne ikke hentes", with "Prøv igen" for that read alone.
  - A person on AC_RESEARCH is shown as "AC", because the menu knows three of the five codes (`editPerson/types.ts:11`, `StamdataSection.tsx:107`). The person's own code is always in the menu.

**B5. The local agreement page (QUAL-324).** One read gives the whole page its facts: `GET /api/config/constraints`, which every logged-in person may already use (`CE:29-51`). It returns one row per agreement and version in force centrally.

- **The right version.** Each row says whether its version applies today, worked out by the server (`OkVersionResolver`). The page opens on that one. The two hand-written lists (`CM:47-58`) are replaced by the rows. An ended version can still be chosen, and then a line says that changes only affect days when it applied.
- **The right central values.** `CM:99` reads a list only global administrators may see (`AgreementConfigEndpoints.cs:45`) and drops the refusal. A local administrator, for whom the page is made, is therefore told "Ingen aktiv central konfiguration fundet". The page uses the read above instead. It lacks 11 of the 19 values shown (`PE:86-106`), so they are added.
- **The right date.** "Gælder fra" starts as today, not as the old profile's start (`PE:794`). For an ended version it starts empty. The date alone no longer counts as a change (`PE:200-204`), so "Gem" stays off until a value is changed on an existing profile.
- **The past is a choice.** An earlier date can still be picked, and then a line says so: "Ændringen gælder fra 1. maj 2026, også for måneder der allerede er godkendt eller sendt til løn." If the date is the profile's own start, it adds that the current period is corrected instead of a new one being started. That is what the server does (`LocalAgreementProfileRepository.cs:393-414`).
- **A changed weekly norm needs a Monday.** The date field empties itself and says so, as today (`MondayDatePicker.tsx`).
- The conflict banner says "Genindlæs" but has no button (`PE:343-353`). It gets one.
- A value switched on but left blank is saved as "inherit" without a word (`PE:822-829`). It is refused with "Udfyld værdien, eller slå den fra".

**B6. The server's checks (QUAL-320).**

- **a. Agreement code.** Creating a person, changing a person and changing the agreement code refuse, with 400 and a clear sentence, a code with no published agreement in force. The check asks the same question as the pay calculation (`GetInForceAsync`, `AgreementConfigRepository.cs:55-83`), for the later of the change's first day and today. A draft is therefore not enough, and corrections far back in time are not refused by mistake. The customary-day helper (`CustomaryDayRepository.cs:72`) is not reused, because it accepts drafts. The OK version sent on creation (`AD:1048`) must be a known version.
- **b. Hidden absence types.** An unknown type is refused with 400; the known ones are in `AbsenceTypeLabels`. The change, its event and its audit row are stored together, in the way units do it (`UE:1130-1152`). Hiding what is already hidden writes nothing.
- **d. Units.** Move and delete answer 409, as create and rename do (`UE:265-268`, `:349-352`). The screen already has the sentence (`useUnitMutations.ts:61`). For a delete the answer names the unit that clashes, because deleting lifts the units below one level up (`UE:580`) and the person cannot guess which. Only the name rule (`idx_units_active_name`) is translated to 409; other database errors stay errors.

### Part C: vacation counted by the day (QUAL-308 with QUAL-360)

**Why.** Leavers get too many days on HR's payout list, and a debt can be hidden: someone who took 5 days and earned 2.22 owes 2.78, but StatsTid shows 1.25 left. No payslip is wrong today, because the pay codes are placeholders.

**C1. The rule, in one method (AM).** For each of the twelve months in the earning year, look at the days the person was employed in that month:

| The month | Vacation | Særlige feriedage |
|---|---|---|
| Employed the whole month | 2.08 | 0.42 |
| Employed part of it | 0.07 × calendar days, at most 2.08 | 0.42 × days ÷ days in the month |
| All twelve months whole | Exactly 25 | 5 |
| Not over yet | **0 (working assumption, Question 1)** | Not reached: these are used the year after they are earned |

- A month counts once its last employed day has come. That one condition covers both the ordinary month end and a leaver's last day.
- "Employed the whole month" is tested *first*. Otherwise all of February would give 1.96 instead of 2.08.
- The sum never exceeds the yearly quota, and it is rounded once, to two decimals, as the last step in the method. Then the screen, the booking limit and the settlement always show the same number.
- **QUAL-360 disappears by itself:** the method counts only the twelve months of the earning year. No caller has to remember to stop.

**C2. When the yearly quota is not 25 or 5.** The quota is a setting, while 2.08, 0.07 and 0.42 belong to 25 and 5. Told, not asked: **the rates are scaled by the quota.**

| Quota | A whole month | A day in a part month | Eleven whole months | Twelve |
|---|---|---|---|---|
| Vacation 25 | 2.08 | 0.07 | 22.88 | 25 |
| Vacation 30 | 2.496 | 0.084 | 27.46 | 30 |
| Vacation 20 | 1.664 | 0.056 | 18.30 | 20 |
| Særlige 5 | 0.42 | 0.42 ÷ days in the month | 4.62 | 5 |
| Særlige 6 | 0.504 | 0.504 ÷ days in the month | 5.54 | 6 |

All seeded agreements have 25 and 5 (`init.sql:1968` and on), so nobody meets the other rows today. Any *other* type set to monthly earning follows the second pattern (share of the month), scaled the same way. No seeded type does.

**C3. The callers.** Ten places call the method, and one in the rule engine passes the call on.

- The method must know which kind of days it counts, so it gets the type.
- The leaving date becomes a required argument (it may be null). Today it can be forgotten, and `VSS:1911`, `:1913` and `SE:2062` leave it out. The method's comment calls that harmless (`AM:51-53`); with day counting it is not. The two settlement calls pass it.
- `SE:2062`, the booking limit for vacation, passes null on purpose, with the reason. Whether a person with a known last day may book beyond it is a recorded decision that belongs to tender epic E2 (the backlog's leaver cap), not here.
- New settlements get the basis name `S26_PART_MONTH_BY_DAY` instead of `S26_WHOLE_MONTH` (`VSS:88`, `:1985`). Tests that merely store the old name in a made-up settlement stay as they are.

**C4. What the person sees.**

- The Ferie card on the month page, the yearly table and the balance curve count to the end of the month shown. The card and the table are labelled "ved månedens udgang".
- The vacation tile in the yearly overview is the only figure that uses today's date (`BE:1371`). Its line says "saldo i dag". It may go below zero, which shows that vacation was taken in advance.
- Example on 15 October, nothing taken: the tile shows 2.08 and the card 4.16. Without the labels that looks like an error.

**C5. What it changes in documents** (Orchestrator only): SPRINT-70 D-B is superseded; ADR-033 D9 (a) is answered; ADR-040 D9, ADR-030 D1 and D6 and ADR-031 D2 are amended; `SYSTEM_TARGET.md:470` and `danish-agreements.md:204` get the day rule. The details are in the research file.

**If the owner answers Question 1 differently.** Only one condition in the method, the test rows for a month under way (C-4) and the labels change. Bookings, the card, the table and the settlements are the same under all three answers.

## Do all three parts fit one sprint?

**Yes, as a full sprint.** Part A is S, Part B is M to L and smaller than registered (two of its points are already fixed), and Part C is M: one method, few callers, but many test numbers.

They do not get in each other's way: Part C shares no code file with A or B. Only the generated API files and the documents are common, and those are the Orchestrator's.

**Order:** A and C first, because both are ruled by the owner. **If something must go, cut from the end of B:** first the drawer's retry and create message (B4, the mix-up stays), then B2. If the sprint is split instead, do A with C first, and B alone afterwards.

## Tasks and order

| Task | What | Role | Size | After |
|---|---|---|---|---|
| 15601 | A, server and then page | backend-infrastructure, then ux | S | – |
| 15602 | C1 to C3: the method, the callers, the basis name, all test numbers | rule-engine, backend-infrastructure, test-qa | M | – |
| 15603 | C4, labels | ux | XS | 15602 |
| 15604 | B6, and the read for B5 | backend-infrastructure | M | – |
| 15605 | `ReadFailed`, B1, B2 | ux | S | – |
| 15606 | B3 | ux | S | – |
| 15607 | B5, the page | ux | M | 15604, 15605 |
| 15608 | B4 | ux | M | 15605 |

15602 is one task because the method and its callers must change together to build.

**Shared files**

| File | Who |
|---|---|
| CE | 15604 alone: both the absence types and the read for B5 |
| `frontend/src/components/ui/index.ts` | 15605 adds `ReadFailed`; 15607 and 15608 wait for it |
| BE, SE, VSS | 15602 alone. Part A only *reads* what SE already sends |
| AE, `ApprovalResponses.cs`, TO, MG | 15601 alone |
| `openapi.json`, `api-types.ts`, registers, ADR notes, `FRONTEND.md`, the audit catalogue | The Orchestrator |

**Not in this sprint**

- The leader's hours for people on vacation (QUAL-359); unsaved text when changing form (QUAL-342); Danish letters (QUAL-340), except in sentences rewritten here.
- Other pages with a hand-written read error.
- Unpaid leave inside a month (§ 5 stk. 2-3 of the vacation act), and the booking limit for leavers (E2).
- A blank time type, agreement or version on a payroll code (seen by the review; the screen refuses it, the server does not). The Orchestrator decides whether 15604 takes it along; it is a few lines beside the existing check.

## Open Questions

*One question. It is already with the owner.*

### Question 1: what does a person have in a month that is not over?

Vacation is earned month by month. Today StatsTid gives the whole month from the 1st. Example: employed since before 1 September, nothing taken, looking on 15 October.

| Option | The tile shows | Good | Bad |
|---|---|---|---|
| **A. Nothing until the month is over** | 2.08 | As the state's guide says. Vacation taken in advance becomes visible as a minus | The tile and the card differ until 31 October, so both need a label |
| B. By the day | 3.13 | Grows evenly | Not the state's rule: the day rate is for part months of employment |
| C. The whole month at once, as today | 4.16 | No change for the reader | Shows days that are not earned yet |

What a person may book is the same under all three. **Recommendation: A.** *Working assumption in this document: A.*

**Told, not asked:** 2.08 rather than 25 ÷ 12, one rounding at the end, and scaling by the quota (they follow from the sources); the roles page gets the smallest fix; "Gælder fra" starts as today (as in the agreement editor and the drawer).

## Assumptions

1. The database is reseeded. Nobody cleans up stored made-up agreement codes or settlements on the old basis.
2. The leader's mark follows the stored days: if the month is sent again, the new days replace the old.
3. The central agreement values in B5 may be read by every logged-in person. They are the content of public agreements, and 9 of them are open that way today (see point 1 below).
4. HR may still correct a local profile back in time; it only has to be chosen.
5. The vacation figures do not change any pay calculation. The settlement line stays in StatsTid until real pay codes exist.

## Acceptance Criteria

*"Red first": the test is shown to fail on `483d50e2`. "GUARD": it passes there too, and must keep passing.*

| # | Criterion | Test |
|---|---|---|
| A-1 | A month sent with four blank days returns the four dates, and the list shows "4 tomme dage"; one day shows "1 tom dag"; none shows no mark. Red first | `TeamOverviewAggregateTests`, `TeamOversigt.test.tsx` |
| A-2 | A month that is a draft, rejected or reopened after being sent returns null and shows nothing. Red first (the field does not exist) | `RejectedMonthVisibilityTests`, `TeamOverviewAggregateTests` |
| A-3 | The opened month shows "Tomme dage: 3., 4., 5. og 6. marts" to a leader, and to HR for a person who has left. A month without any shows no line. Red first | `ManagerSkemaGrid.test.tsx`, `FollowUpLists.test.tsx` |
| A-4 | Both marks show when a month has blank days and missing allocation. Approving, one or many, asks no new question. The second part is a GUARD | `TeamOversigt.test.tsx`, `TeamOversigt.bulkApprove.test.tsx` |
| B-1 | For each of the 11 tiles: failed shows "Kunne ikke hentes", not yet read shows "Henter…", and neither shows a number or a second count. Red first for ten | `OpfoelgningPage.test.tsx`, one row per tile |
| B-2 | With two failed reads, "Prøv igen" reads those two and no other. Red first | same |
| B-3 | A full list that failed is read again when it is reopened; one that succeeded is not. The first part red first | same |
| B-4 | Granting a role with global scope sends no organisation; with "Kun organisation" it sends one. Red first for global | new `RoleManagement.test.tsx` |
| B-5 | A failed read of organisations or users says so, and never "Ingen brugere fundet". Red first | same |
| B-6 | The list is re-read under an open edit on the position page, with the row changed: the stored values are shown beside the typed ones, and nothing is sent until the person chooses. An open switch closes and says why. Red first | `PositionOverrideManagement.test.tsx` |
| B-7 | The row is changed by another *without* a re-read: the version from the opening is sent, and 412 gives the banner with the typed values kept. GUARD | same |
| B-8 | Anna is clicked (slow), closed, and Bo is clicked. Anna's late answer, or late error, changes nothing in Bo's drawer. The same when Anna was opened by search. Red first | `StrukturPanel.test.tsx`, held reads |
| B-9 | The profile write is refused after the name was saved: both halves are named, and the next "Gem" succeeds with the new version. The same when placing in a unit fails last. Red first | `PersonDrawer.test.tsx`, `usePlacement.test.tsx`, with a fake server that checks versions |
| B-10 | Somebody else changes the person between the first try and the retry: 412 and nothing overwritten. GUARD | same |
| B-11 | The person is created but the placement fails: the drawer closes, the list is read again, and the message names the unit and the reason. Red first | `PersonDrawer.createProfile.test.tsx` |
| B-12 | A failed read of the birth date locks that field with "Kunne ikke hentes", and "Prøv igen" keeps what was typed elsewhere. The same for the hire date and the child's sick day. Red first | `PersonDrawer.test.tsx` |
| B-13 | A person on AC_RESEARCH is shown as AC_RESEARCH, and saving another field does not change the code. The first part red first | same |
| B-14 | On 24 December 2026 the local page opens on OK26. On 31 March 2026 the read marks OK24 as in force, on 1 April OK26. Red first | `ConfigManagement` test; `S119ConfigSpecRuntimeTests` with a fixed clock |
| B-15 | A **local** administrator sees the central values. A failed read says so, and never "Ingen aktiv central konfiguration". Red first | same |
| B-16 | A changed cap on a profile from 1 May, with the date untouched, is sent with today's date. With only the date changed, "Gem" is off. Red first | `ProfileEditor.test.tsx` |
| B-17 | An earlier date shows the sentence about the past; the profile's own start date also says that the current period is corrected. An ended version starts with an empty date. Red first | same |
| B-18 | After a conflict, "Genindlæs" fetches the profile. A value switched on but blank is refused and not sent. Red first | same |
| B-19 | Create a person, change a person, change the agreement code: "HKK", "hk" and a code that exists only as a draft each give 400, and nothing is stored, no event and no audit row. AC, HK, PROSA, AC_RESEARCH and AC_TEACHING pass. The refusals red first | `AdminEndpointsAgreementCodeTests` |
| B-20 | A correction dated 2019 with a known code is not refused by the new check. GUARD | same |
| B-21 | Hiding "CAREDAY" gives 400 and stores nothing. Hiding "CARE_DAY" stores the row, one event and one audit row with the actor and the organisation. If the event cannot be stored, neither is the row. Hiding it again writes nothing. Red first | new visibility regression test |
| B-22 | Moving a unit to where its name exists: 409, nothing changed. Deleting a unit whose child clashes one level up: 409 that names the child, and the unit is still there with its members and leaders. Red first | `S104UnitManagementTests` |
| C-1 | Hired 31 March, last day 1 May: 2.22 vacation days and 0.45 særlige. Red first | `AccrualMathTests` |
| C-2 | Whole February 2.08; 27 days of February 1.89; 30 of 31 days 2.08; hired 15 March, March alone 1.19; 1 September to 15 March 13.53; eleven whole months 22.88; twelve 25. Red first | same |
| C-3 | Særlige: hired 10 October, October alone 22/31 of 0.42 = 0.30; seven whole months 2.94; hired 2 January, the whole year 5 (not 5.03). Red first | same |
| C-4 | (Question 1 = A) On 15 October: 2.08. On 31 October: 4.16. With last day 20 October: 2.08 on the 19th, 3.48 on the 20th. Red first | same |
| C-5 | Hired 1 July 2025: 2.52 særlige feriedage in December 2025, May 2026 and June 2026, on the card, in the yearly table and as the booking limit. Booking 3 days is refused, 2.5 passes. Red first | `AccrualMathTests`, `YearOverviewTests`, `SkemaAccrualCapTests` |
| C-6 | The quotas in C2's table give its numbers. Quota 0 gives 0 | `AccrualMathTests` |
| C-7 | Termination on 15 March stores 13.53 and the new basis name; the payout request copies 13.53. Red first | `TerminationSettlementTests`, `TerminationPayoutRequestEndpointTests` |
| C-8 | For the same person and day, the card, the curve, the yearly table and the settlement give the same earned number, also for a hire and a leaver in the middle of a month | `BalanceSeriesTests`, `YearOverviewTests` |
| C-9 | A whole-year employee may still book 25 days on 1 September. GUARD | `SkemaAccrualCapTests` |
| C-10 | The formula exists in one file only, and the guard still fails if the file loses it | `AccrualMathSingleSourceTests` |
| C-11 | The card and the yearly table say "ved månedens udgang", the tile "saldo i dag", and a negative tile shows its minus. The labels red first | `BalanceSummary.test.tsx`, `ArsoversigtPage.test.tsx` |

**Changed test numbers in Part C.** The research file lists 12 test files with lines. `SkemaAccrualCapTests.cs`, `TerminationCrystallizationTests.cs` and `YearOverviewSettlementClockParityTests.cs` are not on its list and must be read too. A number may change only when the new one can be worked out by hand from C1's table; the task's report shows each old and new number.

## Risks & Conflicts

- **C changes many expected numbers at once.** A real error can hide among them. That is why each new number is worked out by hand, and why C-1 to C-3 use the official examples.
- **The new agreement-code check can turn tests red** that create people on made-up codes through the API. I found few such codes in the tests, but did not trace all. Only the test data may change.
- **B4 touches the drawer's save order,** which has been wrong twice before (S76 and S141, told in `useEditPerson.ts:291-376`). B-9 needs a fake server that refuses old versions, or it proves nothing.
- **A retry sends steps that already succeeded once more.** The name and unit writes should then be harmless. The builder checks the unit write, which strips a person's leader roles before they are given back.
- **B-7 is a guard against the wrong fix:** automatically taking over the new version after a conflict would make everything look fine and lose the other's change.
- **The audit projection** (ADR-026) needs a mapper and a catalogue line for the new event, or the guard tests fail.
- **ADR texts:** ADR-040 D9 calls the hire rule "already correct". It must be corrected in the same sprint, or the next reader finds two rules.

## Points for the Orchestrator

1. **B5 opens 11 more central values to every logged-in person** (hours for evening and night, rates, norm model). I see no harm, since they are the text of the agreements. The alternative is a new read for local administrators only, at the price of one more route. *To confirm.*
2. **The rounding sits inside the method,** not at each screen. The research file suggested keeping it at the screens. The ruling "rounded once" allows both; inside, the booking limit can never differ from the number shown.
3. **Two unregistered findings** are drafted into B4 (failed reads shown as blank, AC_RESEARCH shown as AC), one into B1 (a failed list is kept), and two into B5 (central values refused, blank override saved as inherit). They need register rows.
4. **The register rows** QUAL-320 (c) and QUAL-322 (payroll codes) should say that S152 fixed them.

## Readiness

**READY for planning.** Question 1 has a working assumption, and a different answer changes one condition, a few test rows and the labels. Point 1 should be confirmed before 15604 starts.

> **To go deeper, consider:** a person who takes vacation in advance now sees a minus on the tile. Should the leader see it too before approving the month, since the approval counts as the agreement on advance vacation?

## Revision history

| Version | Date | Change |
|---|---|---|
| Draft 1 | 2026-12-24 | First version. Part C was first ordered as a sketch and is refined in full after the owner's ruling the same day |

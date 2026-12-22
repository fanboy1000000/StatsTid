# Refinement: S152, the top findings of the whole-project review (r6)

Date: 2026-12-22. Drafted by the Planning Drafter for the Orchestrator. Branch `s152-review-fixes`, read at `71b3615c`. r5 makes one change after Step 4 cycle 3 (ruling 1 of `.claude/plans/s152/rulings/step0b-c1.md`). r6 adjusts five passages after plan review cycle 2 (`step0b-c2.md`). Earlier versions: `REFINEMENT-s152-review-fixes.r1.md` to `.r5.md`.

Nothing was built or run. Endpoint files are in `src/Backend/StatsTid.Backend.Api/Endpoints/`, payroll files in `src/Integrations/StatsTid.Integrations.Payroll/`, repositories in `src/Infrastructure/StatsTid.Infrastructure/`.

## What You Asked For

The owner, 2026-12-22: *"We should not spend too much time on the role management, as we will integrate to an external user administration system, Statens Brugeradministration, before we go live. [...] Lets start fixing the findings in a prioritised matter."*

| # | Goal | Findings |
|---|---|---|
| 1 | Skema never changes or loses hours | QUAL-312, 313, 276 with 288 |
| 2 | Agreements can be maintained safely | QUAL-311, 310 |
| 3 | No pay line is dropped without anyone knowing, and a recorded month can always be shown with the pay codes it had | QUAL-304, 259 |
| 4 | A leader approves only what they saw | QUAL-314, 309 |
| 5 | An Employee role gives no authority over others | SEC-077 |
| 6 | A change to the pay arithmetic cannot go unnoticed | QUAL-307 |

**Moved to S153** (owner): delivery to payroll, QUAL-305, 306 and 258. See `.claude/plans/s153/INPUT-payroll-delivery.md`.
**Out of scope:** role administration (SEC-078, 079, 082, 084), part-month vacation (QUAL-308), taking back one's own sent month as a leader (QUAL-319 a), the comment cleanup, and the rest of the pickup list.

## What You Actually Need

All findings are real in the code. Most share one shape: **the system does something other than what the person sees, and says nothing.** The fix is usually the same: do it right, or refuse and say why.

| Finding | In plain words | Where |
|---|---|---|
| QUAL-312 | "7:30" in an hours field is saved as 7. | `frontend/src/lib/locale.ts:31-33` |
| QUAL-313 | Half-typing one of a day's two work periods deletes it. | `frontend/src/pages/SkemaPage.tsx:1307-1342` |
| QUAL-276, 288 | The server checks a filtered copy of the clock times but stores the original. One reader crashes on an unreadable time. | check `SkemaEndpoints.cs:1208-1218`, store `:3375-3384`; crash `ApprovalEndpoints.cs:188-195` |
| QUAL-311 | "Publicer" ignores unsaved edits, and an emptied rate becomes 0. Changing a quota drops unsaved edits. | `AgreementConfigEditor.tsx:252-254, 301-341, 672` |
| QUAL-310 | Quotas lock for good once a second version of the agreement exists. The route lacks its twin's number checks. | `AgreementEntitlementEndpoints.cs:100-108, 309-317, 602-609`; twin `EntitlementConfigEndpoints.cs:172-175, 200-207` |
| QUAL-304 | A pay line with no payroll code is skipped with a log warning, and the month still exports and locks. | `Services/PeriodCalculationService.cs:5004-5011` |
| QUAL-259 | Replaying a recorded month can show another pay code than the one recorded, because the replay looks the code up again. | lookup `Services/PeriodCalculationService.cs:5000`; the proof (`PlanInputs.cs:85`) has no pay-code member |
| QUAL-314 | Ticks on the team page survive a change of month and a search. Failed approvals are not mentioned. | `TeamOversigt.tsx:471, 502-507, 561, 707, 722` |
| QUAL-309 | An old screen can approve a month that was reopened, changed and sent again. | `ApprovalEndpoints.cs:588-595, 843-850` |
| SEC-077 | Where a check states no minimum role, a plain Employee role opens colleagues' data. | `OrgScopeValidator.cs`, loops at `:201, :425` |
| QUAL-307 | Stored months name the arithmetic they used, but the test checks only the name. | `EvaluationModelMarkerTests.cs:44`; `MonthlyTimelineCore.cs:263` |

## Proposed Approach

### Wave 1: small and independent

**Hours fields (QUAL-312).** One strict shared parser reads the whole text or nothing.
- `7,5`, `7.5` and `7:30` mean 7,5 hours. `7:20` means 7,33, the figure clock times give.
- `7.30` is refused with "Skriv 7,30 eller 7:30" (owner, OQ-2). Everything else unreadable is marked, not saved, and gives no green flash.
- The page saves one second after a pause, so a half-typed "7" may already be stored. Leaving the cell unreadable therefore **saves the earlier value again**. Saves for one cell are ordered, so the restoring save goes out after the earlier one is answered.
- If restoring is refused, the cell shows what is stored, with an error that stays.
- **If a save's answer is lost** (the earlier one or the restoring one), nobody knows what is stored, so the page reads the month back. Until that succeeds the cell shows an error, never a guess.
- "Godkend måned" is stopped while an hours cell is unreadable, its restoring save is unanswered, or its stored value is unknown.

**Clock times on the server (QUAL-276, 288).** One strict shared parser: `HH:mm`, optional seconds, end after start, the day rounded once to two decimals. It replaces the lax shared one (`QuotaUseDeriver.cs:299-329`) and three private copies (`ApprovalEndpoints.cs:172-195`, `BalanceEndpoints.cs:1513-1542`, `ComplianceEndpoints.cs:539`).
- **Saving** a day with any unreadable period is refused, naming the date.
- **Already stored:** readers never crash. Valid periods still count, the unreadable one counts 0 and is logged, and Skema marks it "ugyldig".
- **Sending and approving** such a month are refused, naming the date. Approve also says that the month must be reopened and corrected.

**Agreement editor (QUAL-311).** "Publicer" is refused while there are unsaved edits. Leaving, archiving or cloning asks first. An emptied number stays empty and blocks "Gem"; a typed 0 is allowed. A quota change reloads only the quotas.

**Agreement quotas (QUAL-310).** Quotas belong to the agreement and OK version, not to one row.
- With an ACTIVE row, only that row edits them, and the others say where to go. With no ACTIVE row, **every draft may edit them**; the version check stops one from overwriting another.
- One shared rule replaces the four copies, the route gets its twin's number checks, and each refusal gets its own Danish sentence.
- Vacation's start month defaults to 9; today it is 1 (`EntitlementSection.tsx:83`), which the database refuses.

**Frozen worked months (QUAL-307).** 15-25 fixed inputs with the engine's full answers, in a file named after the marker. A changed answer says: "the arithmetic changed; bump `EvaluationModel` and capture again". At least five are also worked out by hand, because a captured answer proves "unchanged", not "right".

**Half-typed work period (QUAL-313).** *After S151 merges.* A half-typed stored period keeps its last valid value in what is sent, and other rows' edits are still saved. A new row that was never valid is left out, and a blanked row is removed. If the kept value would overlap an edit, nothing is sent. Closing the panel or "Godkend måned" says that the change was not saved.

**Bulk approval (QUAL-314).** *After S151 merges.* Ticks belong to one month. Count and approval cover only ticked rows on screen. Failures are named and stay until closed.

### Wave 2: approval, access and pay codes

**First task: prove the pins.** A PIN-1 run in CI on this branch counts "skipping line item" warnings before any behaviour changes. Expected: none.

**Approve what was seen (QUAL-309).** `approval_periods` gets a version (new column, reseed) that goes up on every status change. Approve, reject and reopen must send the version the person saw as `If-Match` (ADR-019).
- Missing or malformed: 428. Stale: 412, and the screen reloads and says the month changed. Every refusal the routes give today keeps its place and its answer, and 412 comes last. The check sits inside the one conditional UPDATE (`ApprovalPeriodRepository.cs:1967-1999`).
- **What a leader is shown must be a sent month.** Reading the status first is not enough: the employee can reopen and type between the two reads, and the leader then sees unsent hours. So status, version and hours must belong together, in one of two ways:
  - **Snapshot:** the whole read sees the database as it was at one moment: one read-only `REPEATABLE READ` transaction (the default, `READ COMMITTED`, takes a new snapshot per statement and does not close the race). Used where the hours are already read on one connection.
  - **Re-read:** read status and version, read the content, then read status and version again. **The second status read is the last database read about the employee in the request,** not merely the first one after the hours. On any difference, throw the hours away and start over. A month no longer sent gives the usual 403. After three tries: 409 `month_changing`, "Måneden er ved at blive ændret. Prøv igen.", with no hours.
  - Both work because hours change only after a reopen or a reject, and both raise the version.

| Read | One connection today? | Choice and reason |
|---|---|---|
| Team overview (`ApprovalEndpoints.cs:1120`) | **Yes** for status and every hours read (`:1173`, steps 2a-2g). The list of people before it, the part-time fractions and the norm use others, but hold no hours | **Snapshot.** Re-reading for up to 40 people would start over whenever one of them changes. "Away today" may fail on its own today (`:1301-1323`); inside a transaction a failure would stop the reads after it, so it gets a savepoint |
| Panel: allocation breakdown (`:1572`) | **Nearly:** all hours on one (`:1629`), the status on its own (`:1624`) | **Snapshot,** with the status moved in. The repository already has that variant (`ApprovalPeriodRepository.cs:138`). The status is read for everyone, not only leaders |
| Panel: compliance (`ComplianceEndpoints.cs:42`) | **No,** and it calls the rule engine over HTTP | **Re-read,** after the last read about the employee (the dated records, `:411`) and before the rule engine is called (`:458`), so no transaction waits on a network call |
| Panel: Skema grid (`SkemaEndpoints.cs:231`) | **No,** each repository opens its own. Hours first, status last (`:431-449`, `:646`) | **Re-read,** with the first status read moved to the top and the second after the HR facts (`:752`) |
| Balance summary (`BalanceEndpoints.cs:38`) | **No.** The same sent-months rule, status first (`:104-109`) | **Re-read,** the second time after the vacation balances and settlements (`:310`, `:367`). A saved vacation day changes the balance, so a check right after the hours would miss it |

- **Neighbouring months.** Skema and compliance show a leader the edge days of the previous month (Skema also the next) only if that month is sent (`SkemaEndpoints.cs:683-697`; `ComplianceEndpoints.cs:243-251`). Their status is part of the re-read.
- **HR's reads are not limited to sent months** (`ApprovalReadTier` exempts HR and the person themselves), so there is nothing to hide. The five reads above still pair version and hours for every caller. HR's follow-up lists show no hours.
- **Reads that carry no hours** return the version only: pending, by-month, one employee's list, the HR follow-up lists.
- **Still open, SEC-006:** some older reads show a leader hours with no sent-month rule at all (time entries, absences, year overview and others). This sprint does not change them.
- **The panel** has its own three reads and does not reload with the row list (`useAllocationBreakdown.ts:68`). It sends its own reads' version. If they disagree, or the row's version changes, it reloads before it can approve.
- `SUBMITTED` stays unlocked for saves (S127 R6). Nothing in `src` writes it, so it cannot be used to change an approvable month today, and a source check keeps it that way (AC-42). QUAL-309's row says to revisit if a writer returns.

**Callers that must send the version**

| Caller | Where | Gets it from |
|---|---|---|
| Leader: row and bulk approve, reject, reopen | `TeamOversigt.tsx:619, 663, 690` | Team overview row, as shown when the dialog opened |
| Leader: from the open panel | same actions | The panel's own reads |
| HR: leaver's final month, approve and reject | `useHrFollowUp.ts:110, 114`; `FollowUpLists.tsx:257, 270` | The list; after HR sends the month, the **send answer**, because the row does not reload before "Godkend" |
| Employee: reopen own month | `useSkema.ts:651` | Skema month read |
| Demo loader: approve, reject | `tools/StatsTid.DemoSeed/Loading/ApiClient.cs:216-220`; `DemoLoader.cs:794, 804` | By-month read, or the send answer |
| Test panel (its automated tests): reopen, reject | `frontend/e2e-testpanel/demo-stack/support.ts:102, 114` | Team overview read |
| Tests | 19 Regression files call the routes directly, others through shared helpers; four frontend test files check the exact call | Mechanical |

The send answer must therefore return the new version. Sending itself (`/send`, `/employee-approve`) needs none: `MyPeriods.tsx:115` and `useSkema.ts:569` are unchanged.

**Employee role (SEC-077).** For another person's record, a role below leader never admits, including a global one, and including the pending, by-month and overtime lists (`ApprovalEndpoints.cs:971, 1064`; `OvertimeEndpoints.cs:357`).
- **Own record:** admitted only when the caller states no minimum role, in **both** validator cores (`OrgScopeValidator.cs:148, 365`), after the leaver rules, returning the person's own organisation. A stated minimum is never satisfied by ownership. This amends R9b's "no own-data branch" remark (`:266`).
- **Overtime:** approve, reject and compensate state a leader minimum (`OvertimeEndpoints.cs:443, 572, 685`). Creating a request (`:186`) does so **only for another person**, because leaders may create their own.

**Missing pay code (QUAL-304).** Calculation collects every line without a code and refuses the month with 422 `payroll-wage-type-unmapped`, naming time type, agreement, OK version, position and **the days that have no code** (from and to, read from the mapping history). It names no segment or employment date: a segment can start on a hire date, and ADR-040 D7 keeps those out of error bodies. It sits beside today's "a rule call failed" refusal (`PeriodCalculationService.cs:1906-1944`), before anything is recorded. One exception: flex payout lines in a month before the flex ledger, which are dropped anyway (`:1971-1975`), are left out before the check. **A replay leaves the same lines out,** using the provenance stored in the proof; otherwise such a month could be recorded but never replayed.
- **Seed:** 20 missing rows. AC_RESEARCH and AC_TEACHING lack five types AC has, in both OK versions: `PARENTAL_LEAVE`, `SPECIAL_HOLIDAY_ALLOWANCE`, `FLEX_PAYOUT`, `ON_CALL_DUTY`, `CALL_IN_WORK`. They copy AC's codes (S37 decision, `init.sql:1407-1412`).

**Pay codes stored in the proof (QUAL-259).** A *replay* re-runs a recorded month to prove its figures. The month's *proof* already stores the agreement settings and the hours' ids, but for pay codes only the lookup key, so the replay reads today's table. The answer is now stored too.
- **What:** one entry per employed segment and time type: the segment's first day, the time type and the pay code used. It is a new member of `PlanInputs`, filled in `FreezePlanInputs` (`PeriodCalculationService.cs:2142`).
- **Where:** wherever the proof already goes: the event `SegmentManifestCreated` (the record of truth) and the column `segment_manifests.plan_inputs_jsonb`. No new table or column, and a rebuild from events carries it along.
- **Calculation** still looks codes up in the live table, but once per segment and time type. Today it asks once per line (`:5000`), so an edit in the middle could give one segment two codes.
- **Replay** uses only the stored codes and never reads the table.
- **A proof without the member** (recorded before S152) is refused as `replay-manifest-without-frozen-inputs`, before any engine call, as for the agreement settings in S148 (`IsComplete`, `:3644`). It is never filled in from today's table. Development data is reseeded. A month without lines stores an empty list, which is complete.
- **A damaged list** is refused the same way: two entries for one segment and time type, or an entry with an empty member. An entry that no line needs is ignored. A proof whose stored date cannot be read at all is refused as today ("not found"), also before any engine call.
- **A line without a stored code** is refused with a new reason, `replay-wage-type-code-missing`, never skipped. Missing codes are collected during the replay and refused only after the marker is compared, so changed arithmetic keeps its own refusal.
- **The recheck before recording** (`:2373, 2412`) compares named members only and does not compare pay codes. The code recorded is the code calculated.

**How a correction behaves when the code has changed since the export.** As today. A correction is a new calculation: it looks codes up in the live table for the segment's first day, stores them in its own proof, and compares with the exported lines pay code by pay code (`Services/RetroactiveCorrectionService.cs:731-795`).
- **Same code on that day:** no swap. This covers every month that was over when the mapping was changed, because changes and deletions work from today.
- **Another code on that day** (a month recorded before it ended): the correction takes the segment's hours off the old code and puts them on the new one. This is visible in the correction lines, and is caused by the administrator's change. Nothing moves unless someone corrects the month.
- **No code on that day:** the correction is refused as under QUAL-304, until the gap is filled.
- **Afterwards,** replaying the original shows the old code, and replaying the correction shows the new one.

**Filling a gap back in time (owner, OQ-1).** Payroll looks a code up on the segment's first day, but the screen accepts only today (`WageTypeMappingEndpoints.cs:113-119`). Without this, a refused past month could never be exported.
- **A gap** is a day for which payroll's own lookup, including its fallback to the general mapping (`WageTypeMappingRepository.cs:89-92`), finds nothing.
- **A fill** ends no later than the next covered day, and is open-ended only when nothing later exists. A fill touching a covered day is refused whole. A general fill leaves position-specific rows alone, and they still win.
- **Two at once:** create, change, delete and fill take one lock per agreement, OK version and time type.
- **Same start date as a row deleted the day it was created:** that empty row still holds the unique key (`init.sql:161-162`), so the fill reopens it instead of failing.
- **Audit:** today's events carry no dates. Both the created and the updated event get from and to dates, because a fill that reopens a row writes the updated one (`WageTypeMappingEndpoints.cs:269-273`). A fill always writes its own dated record.
- **A wrong fill cannot be edited afterwards**, because every change starts today. The screen shows days and code and asks for confirmation.

**Can a fill change something already recorded?** No. A replay reads the stored codes, whatever happens to the table. The recorded lines carry their own code, and settlement lines store theirs once (`SettlementExportEmitter.cs:327, 553, 738`; a reversal copies it, `:890`). Only a later **correction** looks at the table again, as described above.

### Order, cuts and S151

- Wave 1, then wave 2. QUAL-314 before 309 (same screen).
- Pay codes in this order: the pin run, the refusal and seed rows (QUAL-304), the stored codes (QUAL-259), the fill. The refusal comes first because it ensures that every recorded line has a code to store.
- **Cut order:** first QUAL-307, which must land before ADR-043 stage 2. Then **QUAL-259 and the fill together**; the refusal and the seed rows stay. The cost of that cut: a refused past month stays blocked until the fill is built, and a replay keeps today's behaviour, skipped lines included.
- S151 is not closed. It changed `SkemaPage.tsx`, `useSkema.ts`, `TeamOversigt.tsx` and `docker/docker-compose.yml`, nothing under `src/` and not `init.sql`. This branch contains its code, so only a late S151 fix can collide.

### What stays unsolved until S153

A month can still be locked with nothing sent to payroll, and a failed send is not repeated. **If the answer to a correction is lost, its lines are still lost.** Repeating an unchanged export is still refused. All of this is against the stand-in receiver only.

### Do the pinned pay lines move?

**No.** S152 recalculates no figure. The demo has no AC_RESEARCH or AC_TEACHING people, HK, PROSA and AC have codes for every absence type, and payroll does not read clock times yet. The pin run confirms it first. PIN-2 compares agreement settings, not pay codes. A moved pin is a defect, not something to re-capture.

**The changed proof does move two files of stored bytes.** They are captured again in the same commit as the change, with the reason stated. All are in `tests/StatsTid.Tests.Unit/Serialization/Goldens/` unless a path is given.

| File | Changes? | Why |
|---|---|---|
| `G4-planinputs.golden` | **Yes** | It is a full proof. The new member is added; nothing else in it may change |
| `G1-events.golden`, line 159 (`SegmentManifestCreated`) | **Yes** | The event carries the proof. Some made-up values later on the line shift too, because the test numbers its values in order |
| `G1-events.golden`, line 160 (same event, `#nulls`) | No | That example has no proof |
| `G1-events.golden`, lines 217-218 (`WageTypeMappingCreated`) and 223-224 (`WageTypeMappingUpdated`) | **Yes, from the fill** | Both events get from and to dates |
| `G2-manifest.golden`, `G3-digest.golden`, `G5-ids.golden` | No | Export lines, the hours checksum and the ids are unchanged |
| PIN-1 `demo-*.golden.txt` | No | Records and pay lines only, no proof |
| `tests/StatsTid.Tests.Unit/Segmentation/PreWaveOne/*.json` | No, never edited | Old proofs. They must still be readable, with the new member as "not set" |

**The marker stays `monthly-norm-v1`** (`MonthlyTimelineCore.cs:263`). It names the engine's arithmetic, and the pay code is added by payroll afterwards. Older proofs are refused for the missing member, not by the marker.

## Open Questions

- [x] **OQ-1:** (a) A missing pay code may be added back in time, only to fill a gap. *Owner, 2026-12-22.*
- [x] **OQ-2:** (a) "7.30" is refused with "Skriv 7,30 eller 7:30". *Owner, 2026-12-22.*
- [x] **OQ-3:** (b) Waves 1 and 2 are S152; payroll delivery is S153. *Owner, 2026-12-22.*
- [x] **The unfinished month (r2's open point):** (a) Build QUAL-259 in S152, before the fill. *Ruling 13, 2026-12-22, following the owner's ruling of 2026-11-19 to close QUAL-259.*

No question is open.

## Assumptions

1. Schema changes reseed; nothing is migrated.
2. "Mirror AC" (S37) covers all five missing types. It stays on the expert list, together with the shared code `SLS_0540` for both parental leave and sickness (`init.sql:238`).
3. Requiring `If-Match` breaks no caller outside the table above.
4. Work past midnight, "24:00" and the minute lost at 23:59 are not part of the clock-time rule.
5. Whether a leader may read a whole institution (SEC-006) stays open.

## Acceptance Criteria

Docker tests run in CI. "vitest" is a frontend test, "Unit" needs no database, "Regression" uses a real one.

**Skema**
- [ ] AC-1 `7,5`, `7.5` and `7:30` give 7,5; `7:20` gives 7,33; `7.30` is refused with its own text; `7:75`, `7:`, `7,4,5`, `1e2` and `abc` give no value. *vitest, table*
- [ ] AC-2 The cell held 8. "7" is typed and saved, then ":" is typed and the cell left. The **posted body** restores 8, after the first save was answered, also when that answer is slow. In grid and day panel. *vitest*
- [ ] AC-3 If the restoring save is refused, the cell shows the stored value and an error that stays. If the answer to (a) the first save or (b) the restoring save is lost after the server stored it, the month is read back and the cell shows what the server holds; if reading back fails too, the cell shows an error and no guess. "Godkend måned" is stopped until the stored value is known. *vitest*
- [ ] AC-4 With periods A and B stored, half-typing A leaves A stored. An edit to B is saved and A keeps its old value. Blanking A removes it. A kept value that would overlap sends nothing. *vitest on the posted body*
- [ ] AC-5 Closing the panel, or "Godkend måned", with a half-typed row says that the change was not saved. *vitest*
- [ ] AC-6 Saving one good and one bad period ("8:5", "25:00", end before start) answers 400 naming the date and stores nothing. *Regression*
- [ ] AC-7 With a good and an unreadable period on one day, written directly to the database, in a draft, a sent and an approved month: every reader answers 200 and counts the good one. Sending the draft and approving the sent month are refused, naming the date. *Regression*
- [ ] AC-8 Only one clock-time parser exists in the backend. *Unit, source check*
- [ ] AC-9 A day with three periods of 1:00:12 is 3,01 hours (10.836 seconds), not 3,00 as when each period is rounded first. With 3,01 project hours the send check, the team overview and the breakdown all find the day balanced; with 3,00 none of them does. *Unit for the figures; Regression for the three*

**Agreements**
- [ ] AC-10 With an unsaved edit, "Publicer" sends nothing and says why; after "Gem" it publishes. *vitest*
- [ ] AC-11 An emptied rate or quota is marked and cannot be saved; a typed 0 can. *vitest*
- [ ] AC-12 Adding, changing or removing a quota keeps unsaved edits. *vitest*
- [ ] AC-13 With an ACTIVE row, only it can edit quotas. With two drafts and no ACTIVE row, both can, and a stale write is refused. Publishing one draft locks the other. Archiving a draft leaves the remaining draft editable. (An ACTIVE row cannot be archived, only replaced by publishing a successor; that refusal stays.) All three writes and the read flag agree. *Regression*
- [ ] AC-14 A quota of -5 answers 400 and vacation with start month 1 answers 422, on both routes, each with its own Danish sentence. *Regression and vitest*

**Pay codes**
- [ ] AC-15 First export with unmapped lines: 422 naming every one with its position and the days that have no code, and no other date (tested with a person hired in the month). No export record, event, audit row or message, and the month can be reopened. Replay of a month recorded earlier is unchanged by this refusal alone. *Regression*
- [ ] AC-16 Correction with an unmapped line: 422. The export lock, baseline, balances and token are unchanged, and the **same token works after the code is added**. *Regression*
- [ ] AC-17 Every time type an agreement can produce at an OK version has a code there. The list comes from the absence catalogue and the rules' own output, never from the seed. *Regression*
- [ ] AC-18 An AC_RESEARCH month with parental leave exports a line with that time type and its hours. *Regression*
- [ ] AC-19 A fill unblocks a refused past month. It is refused when it touches a covered day, including one covered only by the general mapping. Adjacent, bounded, open-ended and reopened-empty-row fills work. A general fill leaves a position row in force. *Regression*
- [ ] AC-20 Two overlapping fills at once, and a fill against an ordinary create: one wins, and no overlap is stored. *Regression*
- [ ] AC-21 Replay of a recorded month gives the same lines and pay codes after its mapping is (a) deleted, (b) edited, (c) deleted and refilled with another code. Each for a finished month and for an unfinished one with a segment starting on or after the day of the change. For (c), a fresh calculation of the unfinished month gives the new code, which proves that the change was real. *Regression*
- [ ] AC-22 A fill's audit row and event carry its from and to dates, both for an inserted row and for a reopened one. *Regression*
- [ ] AC-35 A stored proof without pay codes is refused as `replay-manifest-without-frozen-inputs`, with no engine call, both from the projection row and from the event. A month without lines replays. *Unit for the engine call; Regression for both sources*
- [ ] AC-36 A proof lacking the code for one line is refused as `replay-wage-type-code-missing`. If the marker differs too, the answer is `replay-evaluation-model-changed`. A month from before the flex ledger, with a payout line and no `FLEX_PAYOUT` code, replays with the same lines. A damaged list (a duplicate entry, or an entry with an empty member) is refused as `replay-manifest-without-frozen-inputs`, with no engine call, both from the projection row and from the event. *Unit; Regression for both sources*
- [ ] AC-37 Replay succeeds on a service that has no mapping lookup. After the projection is rebuilt from events, the pay codes are the same. *Unit; Regression*
- [ ] AC-38 March is recorded on the 20th with a segment from the 25th, and the code is changed on the 23rd. A correction moves exactly that segment's hours from the old code to the new; days 1-24 keep the old. With the mapping deleted and not refilled, the correction is refused as in AC-16. Afterwards both replays show their own codes. For a finished month the same change moves nothing. *Regression*
- [ ] AC-39 Only the files marked "Yes" in the table of stored bytes change. In G4 the only difference is the new member. The marker is unchanged. *Unit goldens, plus review of the diff*
- [ ] AC-40 The mapping is changed while a calculation runs: the exported and the stored code are the same, and one segment never has two codes for one time type. *Unit for the lookup; Regression*
- [ ] AC-23 The first PIN-1 run logs no skipped line, and PIN-1 and PIN-2 pass at the end with unchanged files. *Regression*

**Approval and access**
- [ ] AC-24 Ticks do not follow to another month. A ticked row hidden by search is neither counted nor approved. Failures are named and stay on screen. *vitest*
- [ ] AC-25 A leader loads a month; the employee reopens, changes and re-sends it. Approve and reject answer 412 and change nothing; after reloading, approve works. Missing or malformed version: 428. Wrong status 409; four-eyes 403. *Regression*
- [ ] AC-26 Both send routes (`/send` and `/employee-approve`), approve, reject and reopen each raise the version. Two of them at once with the same version: one succeeds. *Regression*
- [ ] AC-27 The panel shows Anna at version 1; she reopens, changes and re-sends; the leader approves Bo and the list reloads. Approving from Anna's panel does not go through before the panel shows her new days. *vitest*
- [ ] AC-28 For each of the five reads, a leader's request is paused between status and hours, and in (d) after the hours, while the employee's month changes.
  - **(a) Reopened and saved:** the answer never contains the unsent hours. It is the sent month as it was, or 403.
  - **(b) Reopened, changed and sent again:** never old hours with the new version, nor new hours with the old.
  - **(c) The neighbouring month reopened** (Skema and compliance): its new edge day is not shown.
  - **(d) Balance summary, paused after the hours and before the vacation balance is read:** reopened, and a vacation day saved. The answer never contains that day in the vacation used.
  - *Regression, using a database lock to pause*
- [ ] AC-41 A month that keeps changing answers 409 `month_changing` after three tries, with no hours, and the screen says so. The limit of three tries, and that no hours are returned, are proved on the one shared helper; each of the three endpoints is shown one collision and the 409 itself. A failed "away today" read still leaves the team overview working. *Unit; Regression; vitest*
- [ ] AC-42 Nothing in `src` passes the status `SUBMITTED` to a status update. *Unit, source check*
- [ ] AC-29 Each caller works and sends the version it was given: leader approve, reject, reopen and bulk; HR approve and reject, **also right after HR sent the month**; the employee's own reopen; the demo loader; the test panel's reopen and reject. On 412 each says that the month changed. *vitest per screen; DemoSeed for the loader; the test panel's own run on the owner's other machine*
- [ ] AC-30 A person with Leader in A and Employee in B gets 403 on a colleague's Skema, balance, compliance and time in B, sees none of B's rows in the lists, and cannot decide overtime there. *Regression*
- [ ] AC-31 The same person, employed in B, can save their own Skema, read their own year overview, send their own month and create their own overtime request. *Regression*
- [ ] AC-32 A person with HR in A and Employee in B gets 403 on their **own** id on an HR-only route in B (for example assigning their own approver, `ReportingLineEndpoints.cs:111-114`). Existing leader, unit-leader and stand-in access is unchanged. *Regression*

**Arithmetic and records**
- [ ] AC-33 Changing one rounding or holiday in the engine fails the frozen-month test with the "bump the marker" text. The set covers part-time 0,811, a holiday month, a customary day, a reduced absence, the daily cap, a cap paid out, a cap exception, a leaver, and leaving and re-entering the flex scheme. *Unit, proved by a temporary code change*
- [ ] AC-34 These match the code: ADR-020 D1 (the key serves the calculation, no longer the replay) and D2 (filling a gap); ADR-018 D14 (it says that storing the code adds nothing, that a missing code is skipped, and explains the 422 rule by replay); ADR-016 D10 (its wage-type exception ends) and D5b's wage-type note; ADR-012, ADR-019's list, `docs/SECURITY.md:169`, R9b's remark, `audit-projection-catalog.md` (the two mapping events), the API description, and the registers (QUAL-259 closed; QUAL-309's `SUBMITTED` note; SEC-033's claim that all write routes had number checks). *docs check, plus review*

## Risks & Conflicts

- **Auditability: the stored proof changes shape.** A mistake here could make recorded months impossible to replay. AC-21 and AC-35 to 39 cover it. Months recorded before the change cannot be replayed afterwards, so development data is reseeded.
- **Accepted decisions are reversed.** ADR-018 D14 and ADR-016 D5b chose not to store the resolved code, on the argument that a dated lookup always gives the same answer. It does not for a month recorded before it ends. The ADRs are amended with that reason.
- **A correction can still move hours to a new code** (see above). This is today's behaviour, kept by ruling 13.
- **Security:** SEC-077 changes the check most reads pass through. AC-30, 31 and 32 land together, with a sweep of every caller that states no minimum role.
- **A refused month waits for a global administrator** to add the code. The refusal text says so, and the hand-off gets a row in the HR follow-up register.
- **Tests that rely on skipped lines:** `ReplayEchoRuleEngine.cs` uses unmapped types on purpose; its forward calculations need mappings. `ReplayDeterminismTests.cs:40` deletes a mapping and expects a new calculation to succeed; it will now be refused, so that half is rewritten, and its replay half can finally check the pay codes. `ChildSickCallHomePayrollTests.cs:32` describes the skip and must be reworded.
- **The consistent reads change five busy endpoints.** A leader may see "try again" while a month is changing. The team overview holds a database transaction a little longer.
- **Many approval tests need the header.** Wide but mechanical; the column's default keeps direct inserts working.

## Readiness: READY

Approved by both lenses in Step 4 cycle 3. The one change in r5 is checked in the next plan review. No question is open.

> **To go deeper, consider:** `/plan-sprint` for the task split, and a focused second look at the gap-fill and the stored pay codes, the parts with the most ways to go wrong.

## Revision history

**r6, 2026-12-22.** From plan review cycle 2 (`step0b-c2.md`): today's refusals keep their place (ruling 1); `position` in the refused-month answer and AC-15 (ruling 4); a damaged list of pay codes and AC-36 (ruling 5); how AC-41 is proved (ruling 6); AC-9's figures (ruling 8). Nothing else changed.

**r5, 2026-12-22.** One change, from Fable's cycle 3 warning A1 (accepted as ruling 1): the second status read is the last database read about the employee. Changed: the re-read rule, the table rows for compliance, Skema and balance, and AC-28 with the new case (d).

**r4, 2026-12-22.** Absorbs Step 4 cycle 2. No finding is disputed. "Lines" are line numbers in r4.

| Ruling | What changed | Lines |
|---|---|---|
| 1 (unsent hours) | Snapshot or re-read per endpoint; balance summary added; AC-28, 41; a risk | 77-93, 233-238, 257 |
| 2 (payout lines on replay) | "Missing pay code"; AC-36 | 115, 221 |
| 3 (refuse after the marker check) | "Pay codes stored in the proof" | 124 |
| 4 (dates on both events) | "Filling a gap"; table of stored bytes; AC-22, 34 | 138, 165, 219, 247 |
| 5 (AC-17's source) | AC-17 | 214 |
| 6 (`SUBMITTED` check) | The `SUBMITTED` note; AC-42 | 95, 239 |
| 7 (QUAL-309's row) | Nothing here; the Orchestrator records it | |
| 8 (lost answers) | "Hours fields"; AC-3 | 49-51, 196 |
| 9 (three more cases) | AC-26, 29, 40; the caller table's label | 106, 231, 240, 225 |
| 10 (cut condition) | AC-15 | 212 |


**r3, 2026-12-22.** Absorbs rulings 13 and 14.

| Ruling | What changed |
|---|---|
| 13 (QUAL-259 in S152, before the fill) | New sections "Pay codes stored in the proof" and "How a correction behaves"; order and cut order; table of stored bytes; AC-21 rewritten, AC-35 to 39 new; risks |
| 13 | "Checking that argument" and "The exception" removed: the stored codes make them unnecessary (kept in r2) |
| 14 (r2's additions accepted) | No change to the text |

Changed from r2: a replay no longer skips a line without a code; it refuses. Criteria keep their numbers.

**r2, 2026-12-22.** Absorbs Step 4 cycle 1. No finding is disputed.

| Finding | What changed |
|---|---|
| Fable B1 (order) | S153 input: approach 1, P-3 |
| Fable B2, W1; Codex 4 (own record) | "Employee role"; AC-31, 32 |
| Fable B3; Codex 2 (what a gap is) | "Filling a gap"; AC-19, 20 |
| Codex 1, 10 (replay, commit order) | "Checking that argument"; AC-21; one exception found |
| Fable W2; Codex 9 (version and content) | Read table and panel rule; AC-26, 27, 28 |
| Fable W3 (callers) | Caller table; AC-29 |
| Fable W4; Codex 5 (`SUBMITTED`) | Lock change withdrawn |
| Fable W5; Codex 7 (restoring a cell) | "Hours fields"; AC-2, 3 |
| Codex 3 (export and correction) | Split into AC-15, 16 |
| Codex 6 (sent months) | "Clock times"; AC-7 |
| Codex 8 (several drafts) | "Agreement quotas"; AC-13 |
| Codex 11 (split) | Wave 3 moved; "What stays unsolved" |
| N1, N2 | AC-17, 18; assumption 2 |
| N3, N4, N5 | S153 input: approach 2, 1 and 5 (N5 confirmed in the code) |
| N6, N7 | First task of wave 2 with AC-23; AC-9 |

Added by the drafter: own overtime requests, the send answer's version, dates on the fill's event, the empty deleted row, the Skema read order.

Old to new criteria: 1→1 · 2→2, 3 · 3→4 · 4→5 · 5→6 · 6→7 · 7→8 · 8→10 · 9→11 · 10→12 · 11→13 · 12→14 · 13→15, 16 · 14→17 · 15→18 · 16→19 · 17→P-1 · 18→P-2 · 19→P-4 · 20→P-5 · 21→P-6 · 22→P-7 · 23→P-8 · 24→23 and P-11 · 25→24 · 26→25 · 27→29 · 28→30 · 29→31, 32 · 30→33 · 31→34. New: 9, 20, 21, 22, 26, 27, 28.

**r1, 2026-12-22.** First draft, before Step 4 review.

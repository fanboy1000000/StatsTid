lens-model: claude-opus-5-6

I read the code only and ran nothing. The admin screens' main weakness is saves and reads that quietly do something other than what the screen says. I found nothing worth reporting in the test panel's code or its production boundary: one compile-time gate, and a CI search of two builds.

### FE-ADMIN-1: Block "Publicer" while the agreement draft has unsaved edits
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness (payroll boundary)
- **Why it matters, in plain words:** Publishing an agreement changes what people are paid. The button publishes the last *saved* draft, not what is on screen, then leaves the page, so typed changes vanish without a word. A published agreement cannot be edited. If we skip it, an administrator can put old rates into pay believing the new ones went live.
- **Concrete case:** Open a draft, change the evening rate, press "Publicer" and confirm without pressing "Gem". The request carries only the id, version stamp and date. The stored rate is published, the page navigates away, and the version check cannot object because nothing else changed. A second route: on a new, unique agreement, type a rate, then add an entitlement. The page refetches and resets the whole form to the stored values.
- **Where:** `frontend/src/pages/admin/AgreementConfigEditor.tsx:301-317` (publish), `:413-419` (button, disabled only by `saving`), `:226` and `:672` (form reset after an entitlement change)
- **The change:**
  - Compare the form with `configToForm(config)` to get a "dirty" flag.
  - While dirty, refuse publish with "Gem dine ændringer først", and confirm before Arkiver, Klon or leaving the page.
  - After an entitlement change, refresh only the entitlement list.
  - Add tests: edit then publish sends nothing; edit then add an entitlement keeps the edit.
- **Size:** S
- **Register status:** NEW (QUAL-294 is a different, fixed defect)

### FE-ADMIN-2: Let quotas be edited again after an agreement has been cloned or republished
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness; Usability
- **Why it matters, in plain words:** Vacation and care-day quotas are edited inside an agreement. They lock as soon as a second version of that agreement exists, including archived ones, and nothing can delete a version. The normal way to correct an agreement (clone, then publish) therefore locks its quotas for good. If we skip it, a wrong quota can only be corrected by calling the API by hand.
- **Concrete case:** Clone AC/OK26 and publish the clone. Two rows now share AC/OK26, one ACTIVE and one ARCHIVED. Open the ACTIVE one: the entitlement section is read-only, and the server answers 409 to any change. The other editor, `EntitlementConfigEditor.tsx`, is not routed.
- **Where:** `src/Backend/StatsTid.Backend.Api/Endpoints/AgreementConfigEndpoints.cs:67-71`; `AgreementEntitlementEndpoints.cs:98-108`, `:308`, `:600`; `src/Infrastructure/StatsTid.Infrastructure/AgreementConfigRepository.cs:137-146`; `frontend/src/App.tsx:161`
- **The change:**
  - Match the comment's own rule ("edits must target the canonical (ACTIVE) config"): allow edits when the parent is ACTIVE, or when it is the only row. Lock drafts and archived rows that have siblings, in both the read flag and the three write checks.
  - Show a link to the ACTIVE version when locked.
  - Delete the unrouted editor.
  - Say on screen that a quota change on an ACTIVE agreement takes effect without a publish step.
- **Size:** M
- **Register status:** NEW

### FE-ADMIN-3: Show "could not load" on the HR follow-up tiles instead of 0
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness (the payroll follow-up); Usability
- **Why it matters, in plain words:** The "Opfølgning" page exists so HR can see at a glance whether something is waiting. If a read fails, or is still loading, its tile says "0". "Nothing to do" and "we do not know" look the same. If we skip it, an outage of one read hides unsent payroll months.
- **Concrete case:** `GET /api/hr/follow-up/approved-not-exported` answers 500 while ten approved months wait for payroll. The tile reads "0 måneder", uncoloured. HR sees the error only by opening a tile that says there is nothing in it. All ten tiles behave this way.
- **Where:** `frontend/src/pages/admin/opfoelgning/OpfoelgningPage.tsx` (every `count={… ?? 0}`, and `worklistCount = worklist.data?.length ?? 0`); `ProcessTile.tsx` (`ProcessTileProps` has no loading or error input)
- **The change:**
  - Give `ProcessTile` `loading` and `error` inputs, showing "Henter…" and "Kunne ikke hentes – prøv igen" (calling the existing `reload`).
  - Never default a count to 0 in the page.
  - Add a test per state. `OpfoelgningPage.test.tsx` has no failed-read case today.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-4: Start a local profile change from today, not from the old profile's start date
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness (effective dating, payroll boundary)
- **Why it matters, in plain words:** Local settings such as the flex cap have a "from" date. The form fills it with the *existing* profile's start date, and saving on that same date rewrites history instead of adding a new period. The agreement editor and the person drawer both start from today. If we skip it, a routine change silently reaches back over months already paid.
- **Concrete case:** A profile has applied since 2026-05-01. In December a local administrator lowers the flex cap from 40 to 20 and presses "Gem" without touching the date. The server takes the same-date path and updates the row in place, so the 20-hour cap applies from 1 May.
- **Where:** `frontend/src/components/config/ProfileEditor.tsx:794`; `src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileRepository.cs:393-414`
- **The change:**
  - Default the date to today, or the next allowed Monday where that rule applies.
  - Offer "ret den gældende periode fra <dato>" as a separate, explicit choice with a sentence on what it changes.
  - Fix two neighbours in the same form: the conflict banner says "Genindlæs" but has no button (`:343-353`), and an override switched on but left blank is saved as "inherit" without telling anyone (`:822-829`).
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-5: Let HR retry in the person drawer after a save that half succeeded
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability; Auditability (what was saved is not stated)
- **Why it matters, in plain words:** One "Gem" sends several requests in turn. If the first succeeds and a later one is refused, the drawer shows only the error, not that part of the change is already stored. The next attempt fails because the drawer still holds the old version stamp. If we skip it, HR must close the drawer and retype everything, not knowing what was saved.
- **Concrete case:** HR changes a name and a part-time fraction. The name is stored and the person's version goes up; the profile save is refused. HR fixes the field and presses "Gem" again. The old version is sent and the server answers 412 (stale). Create mode has the same shape: the person is created, placing them in a unit fails, and "Opret" again meets a duplicate-user error.
- **Where:** `frontend/src/pages/admin/enhedsspor/PersonDrawer.tsx:638-641`, `:877`, `:915-917`; `frontend/src/hooks/usePlacement.ts` (drops `result.live`); the header comment at `frontend/src/hooks/useEditPerson.ts:17-21` says a follow-up save carries the new version, which is false for its only caller
- **The change:**
  - Return the updated versions and per-section results from `usePlacement`, and store them in the drawer on failure too.
  - Show which sections are saved, refresh the roster, and send only the unsaved sections on retry.
  - In create mode, switch to edit mode once the person exists.
  - Correct the comment, and test "second request fails, then retry succeeds".
- **Size:** M
- **Register status:** NEW (related to QUAL-138, which covers hand-passed versions but not this)

### FE-ADMIN-6: Stop a slow answer from putting one person's data in another person's drawer
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** Clicking a name fetches that person. If HR closes the drawer and clicks someone else, a late answer for the first person still lands in the open drawer. The search path on the same page already guards against this; the click path does not. If we skip it, HR can edit the wrong person.
- **Concrete case:** Click A (slow answer), close, click B. B's answer arrives, then A's. The drawer now holds A's user record together with B's unit, leader and approver. "Gem" writes to A with B's placement. If A's read fails instead, B's drawer closes.
- **Where:** `frontend/src/pages/admin/enhedsspor/StrukturPanel.tsx:888-901` (`openEditPerson`), `:903` (`closePersonDrawer`)
- **The change:** Use the existing request-number guard (`focusReqRef`) in `openEditPerson`. Raise it on every open and in `closePersonDrawer`, and ignore answers, errors and the loading reset when the number is old. Test it with two answers arriving out of order.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-7: Show failed payroll-code edits, and extend QUAL-279 to this page
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (payroll codes); Usability
- **Why it matters, in plain words:** This page decides which payroll code each kind of time gets. When an edit or delete fails, the error is written into a box that exists only while the "create" form is open, so the administrator sees nothing. If we skip it, a payroll code can be wrong while its editor believes it was changed.
- **Concrete case:** Administrator 1 deletes a mapping. Administrator 2, with an old list, edits its code and presses "Gem". The server answers 404 "Wage type mapping not found" and nothing appears on screen. Separately, after a conflict, "Genindlaes" fetches the new version stamp while the edit row keeps its old values. A second "Gem" then overwrites the other administrator's change.
- **Where:** `frontend/src/pages/admin/WageTypeMappingManagement.tsx:101-129` (edit and delete), `:248` (the only place the error is shown); `src/Backend/StatsTid.Backend.Api/Endpoints/WageTypeMappingEndpoints.cs:456`
- **The change:** Show edit and delete errors at page level or on the row. Capture the version stamp when the edit opens and send that one. After a conflict, close the edit or show both values.
- **Size:** S
- **Register status:** The silent error is NEW. The overwrite is KNOWN-BUT-CHANGED QUAL-279: the row names only `PositionOverrideManagement`, but this page has the same defect, and `frontend/src/components/admin/EntitlementSection.tsx:260-266` also uses the current row's version.

### FE-ADMIN-8: Make it possible to grant a global role from the roles page
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control (administration of it); Usability
- **Why it matters, in plain words:** The page offers "global" as a scope, but it always sends an organisation along, and the server rightly refuses that combination. Nobody can appoint a global administrator from the screen. If we skip it, appointing one requires a hand-made API call.
- **Concrete case:** Log in as admin01, choose an organisation (required to pick a person), pick a person, choose the global role and scope, press grant. The organisation is prefilled and the list has no empty choice. The answer is 400 "A GLOBAL-scoped role assignment must not carry an orgId".
- **Where:** `frontend/src/pages/admin/RoleManagement.tsx:101-123`; `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:3532`
- **The change:**
  - Hide the organisation field and leave `orgId` out when the scope is global.
  - Offer global choices only to a global administrator.
  - Show the user list's load error (`:61`) instead of "Ingen brugere fundet".
  - State whether the "Udløber" day is included.
  - Add the page's first test file.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-9: Open the local agreement page on the version in force, with real central values
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions); Usability
- **Why it matters, in plain words:** The page opens on OK24, which ended on 31 March 2026. For local administrators, who it is built for, it also says that no central agreement exists, because it reads a list only global administrators may see and ignores the refusal. If we skip it, local settings land on an expired agreement or are chosen without the values they override.
- **Concrete case:** Log in as ladm01 today and open the page. The selector says OK24, the central column shows "—", and the text says "Ingen aktiv central konfiguration fundet". Set a flex cap and save: it is stored under OK24 and has no effect on any day from 1 April 2026.
- **Where:** `frontend/src/pages/config/ConfigManagement.tsx:98` (global-only read, error unused), `:297` (`useState('OK24')`), `:42-57` (hard-coded lists); `frontend/src/components/config/ProfileEditor.tsx:468-471`, `:531`; `src/SharedKernel/StatsTid.SharedKernel/Calendar/OkVersionResolver.cs:16-20`
- **The change:**
  - Add a read, open to local administrators, that returns the active central values per agreement and version, plus which version applies today.
  - Fill the selectors and the default from it, and mark expired versions.
  - Show a load error as an error.
- **Size:** M
- **Register status:** NEW

### FE-ADMIN-10: Include the chosen end day in the audit log filter
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** "Til dato" is read as midnight at the *start* of that day, so everything that happened on the end day is left out, with no hint on screen. If we skip it, someone checking what happened yesterday is told "nothing".
- **Concrete case:** Set both "Fra dato" and "Til dato" to today after making a change today. The filter becomes "from 00:00 to 00:00" and returns no rows.
- **Where:** `frontend/src/pages/admin/AuditLogView.tsx:71`; `src/Backend/StatsTid.Backend.Api/Endpoints/AuditEndpoints.cs:41-42`; `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionRepository.cs:276` (`occurred_at <= @occurredAtTo`)
- **The change:** When `to` is a plain date, use "before the start of the next day" on the Danish calendar, and treat `from` the same way. Answer 400 to an unreadable date; today it is ignored, which widens the result. Test an event at 23:30 Danish time. Also page with the last *searched* filters, not the ones currently typed.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-11: Add browser journeys for the admin screens that change pay
- **Priority:** P2
- **Kind:** test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Enforcement layer, protecting Domain correctness
- **Why it matters, in plain words:** The existing browser tests are honest: they check stored results, not only clicks. But they cover login, time entry, approval, renaming a person and creating a unit. No browser test publishes an agreement, saves a local profile, grants a role or changes a payroll code. If we skip it, defects like suggestions 1, 8 and 9 keep passing CI.
- **Concrete case:** Suggestion 8 fails every time against the real server, yet CI is green because only the page's opening is tested. The route guard is also weaker than it says. `/admin/ledelseslinjer` is labelled `RoleManagement` but redirects to the organisation page. `/global/entitlement-configs` is labelled `ConfigManagement` but redirects to the agreement list. Remove the `/admin/brugerrettigheder` row and the guard stays green while `RoleManagement` is never loaded.
- **Where:** `frontend/e2e/` (six spec files); `frontend/e2e/lazy-routes.spec.ts` (the `ROUTES` table and the coverage test); `frontend/src/App.tsx:117-120`, `:161`
- **The change:** Add three journeys:
  - Clone, edit, save and publish an agreement with a future date, then read it back.
  - A local administrator (not admin01) saves a profile and sees the central values.
  - Grant and revoke a role.

  In the route table, mark redirects as redirects with their target, and do not count them as page coverage.
- **Size:** M
- **Register status:** NEW

### FE-ADMIN-12: Mark the current agreement per OK version in the agreement list
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions, as shown); Usability
- **Why it matters, in plain words:** The list marks as "Gaeldende" whichever version was *published last*, not the one that applies today. A late correction to the old agreement makes the list call the current one historical. If we skip it, administrators will edit or clone the wrong version.
- **Concrete case:** OK26 is active. Publish a correction to HK/OK24. HK/OK24 now shows "Gaeldende" and HK/OK26 shows "Historisk (aktiv)", although OK26 applies to every day since 1 April 2026.
- **Where:** `frontend/src/pages/admin/AgreementConfigList.tsx:96-125`
- **The change:** Decide the label from the OK version's dates (served by the backend, as in suggestion 9) and the "Gælder fra" date. Show that date as a column. Test a late OK24 correction.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-13: Make clearing a person's e-mail actually clear it
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness; Usability
- **Why it matters, in plain words:** Emptying the e-mail field and saving shows "Gemt", but the old address stays. A related problem: if the birth date, hire date or child-sick setting cannot be loaded, the field is shown as empty rather than as an error. If we skip it, HR is told something untrue about personal data.
- **Concrete case:** Open a person with an e-mail, delete it, press "Gem". The drawer says "Medarbejder opdateret". Reopen it: the old e-mail is back.
- **Where:** `frontend/src/hooks/useEditPerson.ts:220` (`email || undefined`); `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:2198` (`request.Email ?? lockedUser.Email`); `frontend/src/pages/admin/enhedsspor/PersonDrawer.tsx:302-304` (failed reads turned into blanks)
- **The change:** Send an empty string for "cleared", have the server store null for it, and keep "missing" as "unchanged". For failed reads, show "Kunne ikke hentes" and disable that field.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-14: Keep an emptied rate field empty instead of turning it into 0
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (payroll rates)
- **Why it matters, in plain words:** In the agreement editor an emptied or unreadable number becomes 0. The server refuses a weekly norm of 0 but accepts 0 for the evening, night, weekend and on-call rates. If we skip it, a supplement can be switched off by accident.
- **Concrete case:** Clear the evening rate to retype it, get interrupted, then save and publish. The rate is stored as 0; the server rejects only values below 0.
- **Where:** `frontend/src/pages/admin/AgreementConfigEditor.tsx:252-254` (`parseFloat(...) || 0`); `src/Backend/StatsTid.Backend.Api/Endpoints/AgreementConfigEndpoints.cs:1019-1021`
- **The change:** Keep the typed text in the form, mark an empty field as an error, and block saving. In the publish dialog, list rates that are 0 while their supplement is switched on, and ask for confirmation.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-15: Add an organisation selector to project administration
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability
- **Why it matters, in plain words:** Employees must divide their hours between projects before a month can be sent. The project page only handles the administrator's own home organisation, though the server supports any organisation they may manage. If we skip it, other organisations' projects need a hand-made API call.
- **Concrete case:** admin01 belongs to STY01 and may manage everything, but cannot create a project for STY02 on any screen. An account with no home organisation sees a spinner that never ends.
- **Where:** `frontend/src/pages/admin/ProjectManagement.tsx:20-21`; `frontend/src/hooks/useProjects.ts` (returns early with loading still on)
- **The change:** Add the organisation selector `RoleManagement` already uses, defaulting to the home organisation. With none chosen, show "Vælg en organisation" instead of the spinner. Connect the form's labels to their fields while there (`ProjectManagement.tsx:150-190`).
- **Size:** S
- **Register status:** NEW

slice-summary: 15 suggestions (P1 2, P2 11, P3 2); the one thing to do first: Block "Publicer" while the agreement draft has unsaved edits

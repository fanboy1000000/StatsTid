reviewed-by-model: claude-fable-5-2

Slice 8, FE-ADMIN. Read-only review; nothing was run. Coverage, declared:
- **Read in full:** `AgreementConfigEditor`, `WageTypeMappingManagement`, `RoleManagement`, `ConfigManagement`, `AuditLogView`, `TerminationPage`, `PersonDrawer`, `vite.config.ts`, both `scripts/`, and the e2e specs `approval`, `organisation` and `lazy-routes`.
- **Read in part:** `ProfileEditor`, `PositionOverrideManagement`, `ProjectManagement`, `AgreementConfigList`, `components/admin/EntitlementSection`, `FollowUpLists`, `WorklistList`, `DangerSection`, `StrukturPanel`, `EmploymentHistoryPage`, and the test panel sources through `switcher.ts`.
- **Not examined:** `HrFactsSection`, `CustomaryDaysEditor` beyond a handler scan, `OpfoelgningPage`, `UnitDrawer`/`OrgStructureDialogs`/`SearchOverlay`, the `e2e-testpanel/**` specs, `skema-registration`/`logout-waits`/`login` specs, and nearly all vitest files.

Every P1/P2 below was checked against the code at the cited lines.

### FE-ADMIN-1: Make "Publicer" refuse (or save first) when the agreement form has unsaved edits
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH (invariant-adjacent, correctness class: the agreement in force is not the one the administrator believes they published)
- **Invariant or trade-off touched:** Domain correctness (agreement configuration feeding the rule engine); Usability.
- **Why it matters, in plain words:** Publishing sends only the draft's id, version stamp and date, so the server publishes what was last saved. The form's current content is never sent and nothing tracks whether it differs. A published agreement cannot be edited, so the typed change is silently gone and the wrong value is live.
- **Concrete case:** Clone HK/OK26 to a draft, change "Aftentillæg sats" from 0 to 0.25, click "Publicer" (next to "Gem") and confirm. `publishConfig(configId, etag, date)` runs, the page navigates to the list, and the active HK config has rate 0. Repair needs a new clone and a second publish under the applies-from rules.
- **Where:** `frontend/src/pages/admin/AgreementConfigEditor.tsx:301-341` (`handlePublish`, call at `:314`), `:406-419` (the buttons), `:690` (dialog text). The three tests in `__tests__/AgreementConfigEditor.test.tsx` (`:135`, `:182`, `:205`) do not cover this.
- **The change:** Track dirtiness (`form` against `configToForm(config)`). When dirty, either disable "Publicer" with a note "Gem ændringerne først", or save then publish with the returned ETag. Add a vitest that edits a field, clicks Publicer and asserts no publish request leaves with the edit unsaved. Apply the same guard to "Arkiver" and "Tilbage".
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-2: Let the role dialog grant a GLOBAL-scoped role (today it always fails)
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM (fails closed; one of the screen's two scope types cannot be used)
- **Invariant or trade-off touched:** Usability; adjacent to Security & access control (the server rule is right, the screen cannot satisfy it).
- **Why it matters, in plain words:** The server requires a global role to carry no organisation. The dialog pre-fills the organisation with the one chosen on the page, and the dropdown has no way to clear it. Every attempt to grant "Global administrator" or any role with scope "Global" is refused with an English server sentence.
- **Concrete case:** As admin01 on `/admin/brugerrettigheder`: pick STY01, pick a user, "Tildel rolle", role Global administrator, scope Global, "Tildel". The request carries `orgId: "STY01"`; the server answers 400 "A GLOBAL-scoped role assignment must not carry an orgId".
- **Where:** `frontend/src/pages/admin/RoleManagement.tsx:92-99` (`setGrantOrgId(selectedOrgId)` at `:94`), `:109-115` (`orgId: grantOrgId || undefined`), `:285-293`; `frontend/src/components/ui/Select.tsx` (no empty option); server rule `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:3529-3532`, `:3561-3564`. No test names `RoleManagement`.
- **The change:** Send `orgId` only when scope is `ORG_ONLY`; hide or disable the organisation field when scope is Global; force scope Global when the role is GLOBAL_ADMIN. Translate the server refusals to Danish. Add a vitest for both scope types.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-3: Show wage-type mapping failures where the user is looking, and save with the version the edit opened on
- **Priority:** P2
- **Kind:** defect (two, same screen) + test gap
- **Severity:** HIGH for the silent failure (payroll-boundary configuration, an error that never shows); MEDIUM for the lost update
- **Invariant or trade-off touched:** Domain correctness at the payroll boundary; Auditability of who changed what (ADR-019 optimistic concurrency).
- **Why it matters, in plain words:** This screen decides which pay code each kind of time becomes. A failed row edit or delete (anything except a version conflict) writes its message into a box that is only drawn while the "Opret ny" form is open. With that form closed, nothing appears. Separately, a row edit sends the row's version as the list holds it at save time, so a list refresh in between lets one administrator overwrite another without the conflict banner.
- **Concrete case (a):** Click "Rediger" on a row, clear "Lønart", click "Gem"; the server refuses. `handleMutationError` calls `setFormError`, which renders only at `:247` inside `{showCreate && …}`. The row stays in edit mode with no message. A refused "Slet" behaves the same.
- **Concrete case (b):** A opens edit on row X. B changes X. A deletes row Y, which refetches the list (`useWageTypeMappings.ts:144`). A saves X with `item.etag`, now B's version. The server accepts and B's change is gone with no 412.
- **Where:** `frontend/src/pages/admin/WageTypeMappingManagement.tsx:45-52`, `:98-126`, `:247`; `frontend/src/hooks/useWageTypeMappings.ts:109-145`. No test names this page.
- **The change:** Add a row-level error slot above the table, as `PositionOverrideManagement.tsx:90-92` has (`rowError`). Capture the ETag in `startEdit` and send that one. Add vitests for a refused edit, a refused delete, and a list re-read under an open edit.
- **Size:** S
- **Register status:** NEW. Case (b) is the same class as KNOWN QUAL-279, which names only the position-override page; fix the two together.

### FE-ADMIN-4: Take agreement codes and OK versions from the server instead of three hand-written lists that disagree
- **Priority:** P2
- **Kind:** defect + design improvement
- **Severity:** MEDIUM (misinforms a reader; blocks the next OK-version change)
- **Invariant or trade-off touched:** Domain correctness across OK-version transitions; Usability.
- **Why it matters, in plain words:** The system has five agreement codes (AC, AC_RESEARCH, AC_TEACHING, HK, PROSA). The person drawer offers three, the local-configuration page offers five plus a fixed OK24/OK26, and the central editor and wage-type page take free text. A new OK version or code created centrally cannot be picked on the local page. The two research/teaching agreements cannot be given to a person on screen.
- **Concrete case:** (1) Clone AC to "OK28" and publish; on `/lokal/ok-konfiguration` the OK-version dropdown still offers only OK24 and OK26. (2) Open a person whose stored agreement is AC_RESEARCH: the select has no matching option, so the browser shows "AC" while the form state holds AC_RESEARCH. HR reads the wrong agreement, and once they touch the select they cannot choose the true one again. I did not check whether the server accepts AC_RESEARCH on a user write.
- **Where:** `frontend/src/pages/admin/editPerson/types.ts:11`; `editPerson/StamdataSection.tsx:99-113`; `frontend/src/pages/config/ConfigManagement.tsx:42-58` (its own comment records this having bitten once); free text at `AgreementConfigEditor.tsx:457-461`, `AgreementConfigList.tsx:312-331`, `WageTypeMappingManagement.tsx:195-217`.
- **The change:** Derive both option lists from the agreement configs already fetched (`useAgreementConfigs('ACTIVE')` is loaded in `ConfigManagement.tsx:99`). In the drawer, always include the person's stored code as an option. Offer wage-type and override keys as selects of existing keys.
- **Size:** M
- **Register status:** NEW

### FE-ADMIN-5: Make the lazy-routes browser test fail when a real route shows "page not found"
- **Priority:** P2
- **Kind:** test gap (a test that passes for the wrong reason)
- **Severity:** MEDIUM (misleads "every lazy route resolves, renders")
- **Invariant or trade-off touched:** Enforcement layer (CI's real coverage).
- **Why it matters, in plain words:** This spec is the only browser check for most admin pages. It fails a route only if it shows "Adgang naegtet" or stays empty. A route that falls through to the 404 page passes. Its coverage guard compares hand-typed page names, and two are wrong.
- **Concrete case:** Delete `<Route path="global/loenartstilknytning" …>` from `App.tsx`, keep the `lazy` line. Test 1 passes (the name is still in the table). Test 2 visits the path, gets NotFoundPage, `main` is non-empty, and `:126-130` checks NOT_FOUND only for `/no-such-route-xyz`: green. Labels: `/admin/ledelseslinjer` is labelled `RoleManagement` (`:62`) but redirects to OrganisationOgMedarbejdere; `/global/entitlement-configs` is labelled `ConfigManagement` (`:72`) but redirects to AgreementConfigList.
- **Where:** `frontend/e2e/lazy-routes.spec.ts:62`, `:72`, `:85-87`, `:123-131`; `frontend/src/App.tsx` (the redirects).
- **The change:** Fail any path other than the deliberate bad one whose body contains "Siden blev ikke fundet". Give each row a page-specific marker (heading or testid) and assert it. Correct the two labels. Show it red once with a deleted route.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-6: Keep the local-profile draft when the administrator looks at another tab, and give the conflict banner a reload button
- **Priority:** P2
- **Kind:** defect (lost input)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability (no lost input).
- **Why it matters, in plain words:** The local configuration page has four tabs. The tab component removes a tab's content when another is chosen, so opening "Historik" or "Centrale begrænsninger" throws away what was typed in "Lokal profil". Changing organisation, agreement or OK version does the same. After a version conflict the banner says "Genindlæs", but there is no button.
- **Concrete case:** On `/lokal/ok-konfiguration`, tick "Overskriv central" for the weekly norm, type 35, click "Centrale begrænsninger" to compare, click back. The override is unticked and "Gem ændringer" is disabled, with no warning.
- **Where:** `frontend/src/components/ui/Tabs.tsx` (`TabsPrimitive.Content` without `forceMount`); `frontend/src/pages/config/ConfigManagement.tsx:298-346`, `:380` (the header comment at `:9-10` promises "without losing tab state"); `frontend/src/components/config/ProfileEditor.tsx:174-189`, `:343-353`.
- **The change:** Lift the draft to `ConfigManagement`, or keep the profile tab mounted, and confirm before a tuple switch discards a dirty draft. Add a "Genindlæs" button to the 412 banner wired to `onSaved`/`refresh`, as the other pages have. Correct the header comment.
- **Size:** S–M
- **Register status:** NEW

### FE-ADMIN-7: Stop telling the administrator "read-only" for every 409 on agreement entitlements
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM (misinforms)
- **Invariant or trade-off touched:** Usability.
- **Why it matters, in plain words:** The server answers 409 for four different reasons on entitlement writes. The screen maps all of them to "Berettigelser er skrivebeskyttede … (delt aftale-kode/OK-version)". Someone adding a duplicate is told the section is locked.
- **Concrete case:** On a draft that already has VACATION, "Tilføj berettigelse" → VACATION → save. The server answers 409 "An open entitlement config already exists for this natural key; use PUT to edit."; the screen says the entitlements are read-only.
- **Where:** `frontend/src/components/admin/EntitlementSection.tsx:167-183` (`:174-176`); server 409s at `AgreementEntitlementEndpoints.cs:104`, `:155`, `:313`, `:366`, `:605`, `:691`.
- **The change:** Branch on the 409 body (better: a server `kind` code, per the ROADMAP reason-code item) and give each case its own Danish sentence. One vitest per case.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-8: Write the admin screens' Danish with æ, ø and å
- **Priority:** P3
- **Kind:** defect (texts)
- **Severity:** LOW individually, MEDIUM as a family (about fourteen files in this slice, mixed with correctly spelled text on the same screens)
- **Invariant or trade-off touched:** Usability.
- **Why it matters, in plain words:** Many labels are typed without Danish letters, and some become other words: "Arlig aktivitet" (Årlig), "Radighedsvagt" (Rådighedsvagt), "Er du sikker pa" (på), "Lordagssats", "Sondagssats", "Lonart", "Tilfoej", "Vaelg", "Udloeber". Newer screens (termination, follow-up, person drawer) are correct, so the product reads as two products.
- **Concrete case:** `/global/overenskomster/<id>` shows "Arlige normtimer" and "Radighedsvagt aktiveret" beside "Gælder fra" and "Prøv igen".
- **Where:** `AgreementConfigEditor.tsx:35`, `:487`, `:563`, `:567`, `:590-594`, `:690-691`; `WageTypeMappingManagement.tsx:131`, `:160`, `:179`; `RoleManagement.tsx:103`, `:165`, `:228`; `ProjectManagement.tsx:60`, `:114`, `:174`, `:224`; `ConfigManagement.tsx:150-157`, `:196`, `:236`, `:255`, `:311`, `:343`; `ProfileEditor.tsx:101-105`, `:235`, `:307`, `:325`, `:336`, `:345-346`, `:868-872`; `components/admin/EntitlementSection.tsx:169-175`, `:330-335`; also `PositionOverrideManagement.tsx`, `AgreementConfigList.tsx`, `MondayDatePicker.tsx`, `CreateProfilePanel.tsx`. Outside the slice: `ForbiddenPage.tsx:11` "Adgang naegtet", pinned by `e2e/lazy-routes.spec.ts:123`.
- **The change:** One mechanical pass with test strings updated alongside. Add a small vitest or lint check that fails on a short list of tell-tale spellings in `src/**` outside tests.
- **Size:** M
- **Register status:** NEW (no row in the QUAL register or ROADMAP names it)

### FE-ADMIN-9: Use the design system's Dialog and real buttons on the older admin pages
- **Priority:** P3
- **Kind:** design improvement / defect (accessibility)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability (accessibility).
- **Why it matters, in plain words:** Several admin pages draw their own pop-ups and make table rows clickable with the mouse only. A keyboard or screen-reader user cannot open an agreement, pick a user to manage roles, or expand an audit row.
- **Concrete case:** On `/global/overenskomster`, Tab reaches only "Klon"; the row that opens the config is a `<tr onClick>` with no focus or key handler. On `/admin/brugerrettigheder` the user rows are the same, so no role can be granted without a mouse.
- **Where:** `AgreementConfigList.tsx:270-274` (row), `:300-356` (clone overlay, no `role="dialog"`); `AgreementConfigEditor.tsx:677-760` (no `aria-modal`, no Escape, no focus trap); `RoleManagement.tsx:183-189`; `AuditLogView.tsx:248-258`; `ProjectManagement.tsx:132`, `:147`, `:158` (labels without `htmlFor`; the sort input's id is `project-description`); `WageTypeMappingManagement.tsx:118` and `components/admin/EntitlementSection.tsx:293` (`window.confirm`).
- **The change:** Replace the overlays with `components/ui/Dialog` (already used in RoleManagement and TerminationPage). Put a link or button in the first cell of clickable rows. Associate the labels.
- **Size:** M
- **Register status:** KNOWN in general (ROADMAP "Accessibility (WCAG)", `ROADMAP.md:697`), which names no sites; these are concrete ones to attach.

### FE-ADMIN-10: Add one browser journey each for central config publish, wage-type mapping and role grant
- **Priority:** P3
- **Kind:** test gap
- **Severity:** MEDIUM (HIGH-adjacent for the config journey: QUAL-294 lived on this path and FE-ADMIN-1 is open on it now)
- **Invariant or trade-off touched:** Enforcement layer; Domain correctness.
- **Why it matters, in plain words:** Of six browser specs, one touches an admin screen (organisation). The screens that change pay rules, pay codes and access rights get only the route-load check of FE-ADMIN-5. FE-ADMIN-2 would have been caught by a single journey.
- **Concrete case:** No spec clicks "Publicer", "Tildel", or "Gem" on a mapping row; `grep` for those page names under `e2e/` finds only `lazy-routes.spec.ts`.
- **Where:** `frontend/e2e/` (absent specs).
- **The change:** Three short specs as admin01 with a nonce: clone → edit a rate → save → publish → reopen and assert the rate; create/edit/delete a wage-type mapping; grant and revoke one ORG_ONLY and one GLOBAL role.
- **Size:** M
- **Register status:** NEW (the related ROADMAP item at `:813` is about running e2e against the built app, not coverage)

### FE-ADMIN-11: Tell HR when a person's birth date, hire date or child-sick eligibility could not be read
- **Priority:** P3
- **Kind:** defect (silent failure)
- **Severity:** MEDIUM (misinforms)
- **Invariant or trade-off touched:** Usability; adjacent to Domain correctness (entitlement facts).
- **Why it matters, in plain words:** When the drawer opens it reads four things. A failed profile read is handled ('unknown'). The other three are caught and turned into "nothing recorded", so a server error looks the same as a person with no birth date and no eligibility.
- **Concrete case:** `GET` birth date answers 500. The drawer shows an empty "Fødselsdato" with no message; HR concludes it was never entered.
- **Where:** `frontend/src/pages/admin/enhedsspor/PersonDrawer.tsx:302-304`, `:327-340`.
- **The change:** Have each fetch return a three-way result (value / none / failed); on failure show "kunne ikke hentes" with a retry and lock that field.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-12: Page the audit log with the filters that were searched, not the ones currently typed
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW–MEDIUM (the audit reader can be shown page 2 of a different query)
- **Invariant or trade-off touched:** Auditability (reading the trail); Usability.
- **Why it matters, in plain words:** "Næste" and "Forrige" re-read with whatever is in the filter boxes at that moment. Typing a new actor without pressing "Søg" and then paging shows page 2 of a search the user never ran.
- **Concrete case:** Search actor `admin01` (3 pages). Change the box to `mgr03`, click "Næste": the request is `page=2&actorId=mgr03`.
- **Where:** `frontend/src/pages/admin/AuditLogView.tsx:55-94`, `:105-118`.
- **The change:** Keep an "applied filters" state set by "Søg" and use it for paging. Show the applied filters as text above the table.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-13: Delete the unrouted EntitlementConfigEditor page
- **Priority:** P3
- **Kind:** simplification
- **Severity:** LOW–MEDIUM (a 753-line page with tests and a lint entry that no user can reach misleads the next change)
- **Invariant or trade-off touched:** Shipping cadence.
- **Why it matters, in plain words:** The page was replaced by the entitlement section inside the agreement editor, and its old route now redirects. It is still built, tested and linted.
- **Concrete case:** `App.tsx` has no import of it; `/global/entitlement-configs` redirects to `/global/overenskomster`; `docs/FRONTEND.md:187` lists it as orphaned.
- **Where:** `frontend/src/pages/admin/EntitlementConfigEditor.tsx`, `EntitlementConfigEditor.module.css`, `__tests__/EntitlementConfigEditor.test.tsx`; the `lint` list in `frontend/package.json`; `frontend/src/lib/entitlementConstants.ts` (mentions it).
- **The change:** Delete the three files, drop the lint entry, update the FRONTEND.md sentence, after checking nothing else imports its exports.
- **Size:** S
- **Register status:** NEW (documented in FRONTEND.md, no QUAL row)

### FE-ADMIN-14: Make CI say when a browser test only passed on a retry
- **Priority:** P3
- **Kind:** risk (unproven)
- **Severity:** LOW–MEDIUM
- **Invariant or trade-off touched:** Enforcement layer.
- **Why it matters, in plain words:** The main browser suite retries each test twice (owner-ruled, for Docker flake). The test panel's own config explains why it does not: a second attempt turns an intermittent defect into a green run. QUAL-207 was a real race first seen as an intermittent test.
- **Concrete case:** (unproven) No known defect is hidden today. Evidence that would prove it: the count of "flaky" outcomes in recent `e2e-tests` CI runs, which the report is uploaded only on failure.
- **Where:** `frontend/playwright.config.ts:22`; `frontend/playwright.testpanel.config.ts` (header comment); `.github/workflows/ci.yml:374-398`.
- **The change:** Keep the retries; add a JSON reporter in CI and a step that prints flaky tests to the job summary and uploads the report whenever the count is above zero.
- **Size:** S
- **Register status:** NEW

### FE-ADMIN-15: Show the part-time fraction with its decimals on the history and termination screens
- **Priority:** P3
- **Kind:** defect (display)
- **Severity:** LOW
- **Invariant or trade-off touched:** Auditability (a proof screen should show the stored value).
- **Why it matters, in plain words:** The fraction is stored with three decimals and drives the norm and pay. These two screens round it to a whole percent, so two different stored values can look identical on the screen meant to explain the change.
- **Concrete case:** A change from 0,811 to 0,814 shows "Deltid: 81 %" on both history rows, with "Deltidsbrøk" named as the changed field.
- **Where:** `frontend/src/pages/admin/ansaettelseshistorik/EmploymentHistoryPage.tsx:100-101`, `:150`; `frontend/src/pages/admin/termination/TerminationPage.tsx:43-45`.
- **The change:** Format as the drawer does (three decimals with a comma, e.g. `0,811`), or one-decimal percent.
- **Size:** S
- **Register status:** NEW

slice-summary: 15 suggestions (P1 1, P2 5, P3 9); the one thing to do first: Make "Publicer" refuse (or save first) when the agreement form has unsaved edits

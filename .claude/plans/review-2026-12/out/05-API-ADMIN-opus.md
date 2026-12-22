lens-model: claude-opus-5-6

*Paths are under `C:\Users\b200895\source\repos\StatsTid\`; endpoint files are in `src\Backend\StatsTid.Backend.Api\Endpoints\`. Everything below comes from reading the code; nothing was run. The case in each entry follows from the statements at the cited lines.*

### API-ADMIN-1: Let an administrator revoke the role of someone who has left
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Security & access control; Auditability
- **Why it matters, in plain words:** When a person leaves, their account is switched off, and the natural clean-up is to take their administrator role away. The system cannot do it: the revoke always fails with a server error and undoes itself. The role stays marked active. If the account is switched on again (HR clearing a wrong end date does this), the old rights come back unnoticed. If we skip it, leavers' roles can never be closed through the product.
- **Concrete case:** A LOCAL_ADMIN's end date passes and the account is deactivated. A GlobalAdmin calls `POST /api/admin/roles/revoke` with that assignment id.
  - The UPDATE runs, then the handler reads the person with a query that only finds active users.
  - It gets nothing, throws "disappeared mid-revoke", rolls back and answers 500, every time.
  - `GET /api/admin/users/{id}/roles` also answers 404 for the same person, so the leftover role cannot be listed either.
- **Where:** `AdminEndpoints.cs:3836-3844` (the read and the throw), `:3472` (the list); `src\Infrastructure\StatsTid.Infrastructure\UserRepository.cs:99-107` (`AND is_active = TRUE`).
- **The change:**
  - Use the existing `GetByIdIncludingTerminatedAsync(conn, tx, …)` in the revoke.
  - Make the role list terminated-inclusive as well, keeping its scope check.
  - Do QUAL-280's one-line guard (`AND is_active = TRUE`, 409 on zero rows) in the same edit.
  - Add tests: revoke for a deactivated user answers 200 and writes one audit row; the list returns a leaver's roles.
- **Size:** S
- **Register status:** NEW (same handler as QUAL-280 and SEC-072; neither mentions this)

### API-ADMIN-2: Make it possible to give a role back after it was revoked or expired
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Security & access control; usability
- **Why it matters, in plain words:** Someone covers as HR for a month, the role ends, and next year they cover again. The second grant fails with a bare server error, permanently, because the database allows one row per person, role and organisation for all time, including ended ones. There is no way round it in the product. If we skip it, every temporary role can be used only once per person.
- **Concrete case:** Grant LOCAL_HR on STY02 to `emp005`, revoke it, grant it again. The second INSERT breaks `UNIQUE (user_id, role_id, org_id)`; nothing catches the error, so the answer is 500. An expired role does the same, because its row also remains. GLOBAL roles have the opposite problem: `org_id` is NULL, so the constraint never matches and duplicates are accepted.
- **Where:** `docker\postgres\init.sql:769`; `AdminEndpoints.cs:3608-3622` (the plain INSERT, with no `23505` handling).
- **The change:**
  - Replace the constraint with a unique index covering only active rows, treating a NULL organisation as a value.
  - On a grant, close an already-expired row in the same transaction, with its own audit row.
  - Answer 409 "already holds this role" for a genuine duplicate.
  - Test grant, revoke, grant; and grant, expire, grant.
- **Size:** S
- **Register status:** KNOWN QUAL-280, under-rated and misdescribed. The row lists this as an "unproven race" note. It needs no race: it happens every time, in sequence. Give it its own row.

### API-ADMIN-3: Record a deactivation as a deactivation, and give administrators a way to undo it
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Security & access control
- **Why it matters, in plain words:** Switching off an account is among the most important things an administrator does. Done through the user edit, the history shows an "update" whose before and after are identical. Done through "remove person", only one internal table says so; the event and the audit page show an update with no content. Nothing in the API can switch the person back on, so a mistaken removal is permanent. If we skip it, nobody can answer "who switched this account off?" from the audit page.
- **Concrete case:**
  - (a) `PUT /api/admin/users/emp005` with `{"isActive": false}`: `users_audit` previous and new data hold the same name, e-mail, organisation and agreement. `UserUpdated` has no active flag.
  - (b) Remove `emp005` by mistake: the user PUT only finds active users (404). The end-date route reactivates only people it switched off itself (`ComputeEndDateLifecycle`, the "manually-deactivated user keeps is_active=false" arm).
- **Where:** `AdminEndpoints.cs:2205-2321`; `ReportingLineEndpoints.cs:1775-1823`; `src\Infrastructure\StatsTid.Infrastructure\EmploymentEndDateLifecycleWriter.cs:304-332`.
- **The change:**
  - Remove `isActive` from the user PUT (no screen sends it) so remove-person is the only manual door; it also handles reports and stand-ins.
  - Add `IsActive` to `UserUpdated` and its audit mapper, or add a `UserDeactivated` event.
  - Add an audited reactivate route.
- **Size:** M
- **Register status:** KNOWN SEC-067, and the row is wrong. It says the act leaves "a `users_audit` DEACTIVATED row" (the table's CHECK does not allow that word) and that "another administrator can reverse it" (no route does). Its "Low (audited and reversible)" rating rests on both.

### API-ADMIN-4: Stop refusing to remove an approver because the organisation has more than one top manager
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness; usability
- **Why it matters, in plain words:** An old rule said each organisation has exactly one person at the top. That rule was retired in S95, but the "remove approver" button still enforces it. Assigning approvers does not, so an organisation easily ends up with two top managers. From then on nobody's approver can be removed, and the screen gives a false reason: "the person is at the top of the line".
- **Concrete case:** In STY02, `ladm01` is the top manager. Assign `emp003` a new manager who has no approver of their own; this is accepted, and STY02 now has two tops. Now remove `emp010`'s approver. `emp010` manages nobody, but the check counts two top managers in the whole organisation and answers 409.
- **Where:** `ReportingLineEndpoints.cs:389-432`; `docs\knowledge-base\decisions\ADR-035-flat-authority-model.md:43` (D9 "SUPERSEDED (S95)"); `frontend\src\pages\admin\editPerson\ApproverSection.tsx:203-217`.
- **The change:** Delete the two root-count queries and the 409, and the matching frontend message. If the owner wants a "no orphans" rule here, compare the count before and after this one removal instead. Add a test with two top managers; none exists for this refusal.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-5: Keep entitlements editable after an agreement has been republished
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (agreement upkeep); usability
- **Why it matters, in plain words:** Holiday, care-day and similar quotas are edited on the agreement's page. The page locks them whenever another version of the same agreement exists. Changing an agreement always creates another version, and old versions are kept, so the first normal update locks the quotas for good. The older quota page is redirected away. If we skip it, a changed quota can only be entered by calling the API by hand.
- **Concrete case:** Clone the HK/OK26 agreement and publish the clone. The old row is ARCHIVED, the new one ACTIVE: two rows, so `Count > 1`. Open the ACTIVE agreement: "Skrivebeskyttet". A POST, PUT or DELETE under it answers 409. An unused draft has the same effect.
- **Where:** `AgreementConfigEndpoints.cs:67-71` (the comment says edits should target the ACTIVE config, but the code locks that one too); `AgreementEntitlementEndpoints.cs:100-108`, `:309-317`, `:601-609`; `frontend\src\App.tsx:161`.
- **The change:** Replace "more than one sibling" with "this config is not the ACTIVE one", or allow a lone DRAFT when no ACTIVE exists. Put it in one shared helper for all four sites. Test clone, publish, then edit an entitlement on the new ACTIVE config.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-6: Close the side door that lets HR appoint an acting manager
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control; Auditability
- **Why it matters, in plain words:** Appointing an acting manager is reserved for local administrators. The ordinary "set approver" route, open to HR, accepts the type of relationship as free text, so HR can make the same appointment there. The effect is limited, since HR may already set the normal approver and stand-ins. But a rule enforced at one of two doors is not a rule, and an acting manager overrides both.
- **Concrete case:** A LocalHR user calls `POST /api/admin/reporting-lines` with `"relationship": "ACTING"` and `If-None-Match: *`, and gets 201. The same person calling `/acting` gets 403. The audit row says ASSIGNED, not ACTING_ASSIGNED. A misspelt value such as `"BACKUP"` breaks the database CHECK and answers 500.
- **Where:** `ReportingLineEndpoints.cs:103`, `:112-113`, `:189`, `:3334`; compare `:648-649` and `:826`.
- **The change:** Remove `relationship` from the request and always write PRIMARY (no screen sends it). Regenerate the API spec and types. Add a deny test for HR.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-7: Show approver changes on the audit page when they happen
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** The audit page reads a prepared table that most actions fill as they happen. Changes to who approves whom do not fill it. They appear only after the next server restart, when a catch-up job runs. An administrator checking "who changed this approver today?" sees nothing and may conclude nothing happened.
- **Concrete case:** Change `emp005`'s approver, then open `GET /api/admin/audit?eventTypes=ReportingLineAssigned`. The change is absent. Restart the backend and it appears, without the actor's organisation, because the catch-up job leaves that field empty.
- **Where:** `ReportingLineEndpoints.cs:244`, `:263`, `:467`, `:766`, `:785`, `:930`, `:1271`, `:1624`, `:1638`, `:1665`, `:1693`; `AdminEndpoints.cs:1508` and the false comment at `:2752-2755` ("reporting lifecycle events carry no audit_projection row"); mappers registered at `src\Backend\StatsTid.Backend.Api\Program.cs:355-358`.
- **The change:** Add one small emit helper like `UnitEndpoints.EmitAsync` (`UnitEndpoints.cs:1130`) and use it at these sites. Then add a guard test: an event type with a registered mapper may not be sent through plain `EnqueueAsync`.
- **Size:** M
- **Register status:** NEW

### API-ADMIN-8: Put the "applies from" date and the changed values in the configuration events
- **Priority:** P2
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Domain correctness
- **Why it matters, in plain words:** Publishing an agreement or changing a position rule can now take effect on a past or future day, and that day decides which months' pay it touches. The permanent event record says that something was published, but not from which day or what changed. The day is stored only in a separate table. If we skip it, every new publish adds an event that can never answer the question on its own.
- **Concrete case:** On 22 December, publish HK/OK26 to apply from 1 November. `AgreementConfigPublished` holds the config id, code, version and archived id; no date. Publishing from today produces the same fields. `PositionOverrideUpdated` holds neither the date nor the new weekly norm. `EntitlementConfigCreated` carries both and is the pattern to follow.
- **Where:** `AgreementConfigEndpoints.cs:571-580`; `PositionOverrideEndpoints.cs:186-195`, `:392-401`, `:544-553`, `:707-716`; `WageTypeMappingEndpoints.cs:498-520` (no effective date either).
- **The change:** Add optional `AppliesFrom` to the publish and position-override events, plus `WeeklyNormHours` on the override events and `EffectiveFrom` on the wage-type events. Include them in the audit mappers. Optional fields keep old events readable.
- **Size:** M
- **Register status:** NEW

### API-ADMIN-9: Refuse an unknown agreement code when a person is created or moved to a new agreement
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** The agreement code decides a person's hours, holiday and pay rules. The API stores any text. A typo is accepted without comment, and the failure appears later on that employee's own screens as a server error they can do nothing about.
- **Concrete case:** `POST /api/admin/users` with `"agreementCode": "HKK"` answers 201. The new employee opens their time sheet, no configuration exists for "HKK", and the answer is 500 `config_not_in_force`. The same goes for `PUT …/agreement-code` (which checks only that the text is not blank) and for `okVersion` on create.
- **Where:** `AdminEndpoints.cs:1046-1047` (create), `:2140` (user PUT), `:3018` and `:3124` (agreement-code PUT). There is no foreign key at `init.sql:471` or `:620`. The check already exists at `src\Infrastructure\StatsTid.Infrastructure\CustomaryDayRepository.cs:72`, used only by customary days.
- **The change:** Move `AgreementCodeExistsAsync` to the agreement repository and call it on the three writers, answering 400 with the house field-error shape. Validate `okVersion` against the known versions.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-10: Record when a role expires, and refuse an expiry in the past
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Security & access control
- **Why it matters, in plain words:** Granting someone administrator rights for a week and granting them forever are very different decisions. In every history the system keeps, they look the same. The end date sits only on the live row. The API also accepts an end date that has passed and reports success for a role that never works.
- **Concrete case:** Grant LOCAL_ADMIN with `expiresAt` 2027-01-01, and a second one with none. The two audit rows, the two events and the two audit-page entries contain the same fields, none naming an expiry. A grant with `expiresAt` 2020-01-01 answers 201, and the person gets no rights.
- **Where:** `AdminEndpoints.cs:3628-3661`; `RoleAssignmentGranted` and its audit mapper.
- **The change:** Add optional `ExpiresAt` to the event, the mapper and the audit details. Answer 400 when the expiry is not in the future.
- **Size:** S
- **Register status:** NEW (next to QUAL-161, which covers what happens when a role expires; it does not say the grant itself omits the date)

### API-ADMIN-11: Audit and validate hiding an absence type
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** A local administrator can hide an absence type, such as care days, from everyone in an institution. The change overwrites the previous setting and leaves no history: no event and no audit row. It also accepts a misspelt type and reports success while hiding nothing. No screen uses the route today, so this is the cheap moment to fix it.
- **Concrete case:** Administrator A hides `CARE_DAY`; B shows it again. The table now names only B, and nothing shows it was ever hidden. Then post `{"absenceType": "CAREDAY", "isHidden": true}`: 200, and employees still see care days.
- **Where:** `ConfigEndpoints.cs:691-713`; `src\Infrastructure\StatsTid.Infrastructure\AbsenceTypeVisibilityRepository.cs` (`SetVisibilityAsync` opens its own connection).
- **The change:** Refuse types not in `AbsenceTypeLabels`. Write the row, an audit row and an `AbsenceTypeVisibilityChanged` event in one transaction. If the feature is not wanted, delete the write route instead.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-12: Apply the same quota checks on both entitlement routes
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** There are two ways to save a holiday or care-day quota. The older one refuses nonsense such as a negative number of days. The newer one, used by the product's agreement page, does not; only the browser form stands in the way. A wrong quota applies to everyone on the agreement from the same day.
- **Concrete case:** `PUT /api/agreement-configs/{id}/entitlements/{eid}` with `"annualQuota": -5` answers 200; the same body on `/api/admin/entitlement-configs/{id}` answers 400. A new VACATION entitlement with `resetMonth: 1` answers 500 here (the database refuses it) and 422 there.
- **Where:** `AgreementEntitlementEndpoints.cs:73-140` and `:283-345` (no `ValidateRanges`, no VACATION month check); compare `EntitlementConfigEndpoints.cs:172-206`, `:413-416`. The database has no check on the quota (`init.sql:1773`).
- **The change:** Call the shared validator and the VACATION check from both files. Better: extract one create/update/delete service, since the two files are near copies and have already drifted. If the older route has no user, remove it.
- **Size:** S for the checks, M for the merge
- **Register status:** NEW

### API-ADMIN-13: Do not give a manager authority before their start date
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control; Domain correctness
- **Why it matters, in plain words:** An approver change carries a start date, and the API accepts a future one. The date is stored and shown but not obeyed: the new manager can approve at once, and the old one loses the right at once. The screens always send today's date, so only direct API use and the bulk import can cause it.
- **Concrete case:** On 22 December, set a new approver with `effectiveFrom` 2027-02-01. The old line gets an end date of 1 February, so it no longer counts as open. The lookup takes the open line and ignores its start date. The new manager can approve December today, while the history says they start in February.
- **Where:** `ReportingLineEndpoints.cs:190`, `:716`, `:1017-1018`; `src\Infrastructure\StatsTid.Infrastructure\ReportingLineRepository.cs:299` (close) and `QueryActiveLineAsync` (`effective_to IS NULL` only).
- **The change:** Answer 400 for a future date on the assign, acting and import routes. Supporting scheduled approver changes would be a design round of its own.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-14: Refuse an unreadable date filter on the audit page
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Auditability; usability
- **Why it matters, in plain words:** If the audit page's date filter gets a date it cannot read, it silently drops the filter and returns everything. The reader believes they are looking at one period when they are not.
- **Concrete case:** `GET /api/admin/audit?from=2026-13-01` answers 200 with the full history. A plain date such as `2026-12-01` is read in the server's own time zone, so the boundary moves with the machine.
- **Where:** `AuditEndpoints.cs:41-42`.
- **The change:** Answer 400 for an unreadable value. Read a plain date as a Copenhagen day, "to" inclusive, and state this in the API spec.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-15: Correct the comments that state things the code no longer does
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** LOW
- **Invariant or trade-off touched:** Architectural integrity (contributors work from these texts)
- **Why it matters, in plain words:** These notes are wrong, not just long. Agents are briefed from the code, so a false note becomes a false instruction.
- **Concrete case:**
  - `src\Backend\StatsTid.Backend.Api\Program.cs:418-420` says no code sends the unit events yet; `UnitEndpoints.cs` sends them all. `docs\operations\audit-projection-catalog.md:84` repeats it.
  - `Program.cs:637-638` says the audit catch-up "has zero markers" and exits at once; it now covers many event types.
  - `AdminEndpoints.cs:2943` describes a "`<= today` validator" on the agreement-code route; the same comment block says further down that the refusal was lifted.
  - `AdminEndpoints.cs:4357` calls the date "required" for a field that may be left out on a transfer.
  - `ReportingLineEndpoints.cs:1746` promises a "users_audit DEACTIVATED" row; the code writes UPDATED. SEC-067 repeats the error.
- **Where:** as listed.
- **The change:** Correct or delete each sentence (PAT-032). Fix the catalog line and SEC-067's text in the same commit.
- **Size:** S
- **Register status:** NEW (SEC-067's text: see API-ADMIN-3)

slice-summary: 15 suggestions (P1 2, P2 10, P3 3); the one thing to do first: Let an administrator revoke the role of someone who has left

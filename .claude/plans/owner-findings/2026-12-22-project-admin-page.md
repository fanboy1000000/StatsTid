# Owner finding and rulings: the project admin page (2026-12-22)

**Raised by:** the owner, clicking the demo as Demo Global Admin on the Docker machine.
**Status:** NOT started. **The owner moved the work to the other machine** (2026-12-22): "Giving we need audit, i instead want us to do the change on the other machine." The other machine's Orchestrator plans it into a sprint, registers any new finding with the next free id, and runs the Step 4 review again. The scope grew (rulings Q-4 and Q-2 below), and the review floor (Fable) is available there.
**Written at:** `s151-early-run` (`3a38da81`). Its code is identical to `71b3615c`. Line numbers are at that commit.

## The owner's rulings (2026-12-22), the ones in force

- **Q-0, order:** the timesheet's default project order is the **project code**. Employees who arranged their own rows keep their order.
- **Q-1 = (a):** `POST /api/projects/{orgId}` refuses an organisation that is not of type ORGANISATION. The scope check runs first, then the type check, answering **400** like the other "must be an Organisation" guards (`AdminEndpoints.cs:910-911`, `:1726-1727`, `:3552-3553`; `UnitEndpoints.cs:212-213`). Nothing is stored.
  - **This partly replaces S127 ruling B's ministry clause** ("all organisations should have projects", `docker/postgres/init.sql:1333-1347`). That clause existed so "a user later homed at a MAO" could still send. Since S95 nobody can be homed at a ministry (the home guard, `AdminEndpoints.cs:902-911`, `:1720-1727`), except `demo_admin` via the raw seed. So the clause's reason is gone, which fits ADR-035 ("a MAO holds no employees") and ADR-038 D5.
  - The owner confirmed (a) after being told this. Update the `init.sql` comment and the `StructuralModels.cs:89-92` doc comment to match (comment-only edits).
- **Q-3, plain code order:** "by code" means the database's plain character order, the same everywhere: the timesheet, the admin list's default view and its "Projektkode" header.
  - The live Postgres (alpine, libc) sorts by bytes although it reports `en_US.utf8`: `PROJ-10` before `PROJ-9`, capitals before small letters, and Æ/Ø/Å outside Danish order.
  - So the page's code header compares by character code (a plain `<`), never `localeCompare(..., { numeric: true })`. The "Projektnavn" header may use `localeCompare('da')`.
  - Tests use letters-only codes of equal length, so byte, glibc and ICU order agree.
- **Q-4, audit is in scope:** project create, rename and deactivate must be audited, which closes **QUAL-283** (`docs/operations/quality-finding-register.md:551`).
  - Today `AuditLoggingMiddleware` (`src/Infrastructure/StatsTid.Infrastructure/Security/AuditLoggingMiddleware.cs:32-52`) records each request: actor, method, path and status. It does not record what changed (for example the old and new name), and no event is emitted.
  - The picker makes this matter more: a global admin can now rename or deactivate any organisation's project from the screen.
  - Design per ADR-026 (the audit projection catalog, `docs/operations/audit-projection-catalog.md`).
- **Q-2 (review lens), superseded.** Here the owner had approved an Opus-only internal lens for a small fix on this machine. With the work moved and the scope grown, the normal review floor applies on the other machine.

## The problem, in plain language

1. **The page manages the wrong organisation for a global admin.** It always manages the actor's home organisation (`frontend/src/pages/admin/ProjectManagement.tsx:21-22`). It has no picker and never names the organisation.
   - `demo_admin` is homed at the ministry `MINX`, and no employee belongs to a ministry. Employees only see their own organisation's projects (`ProjectRepository.cs:118`).
   - So nothing a global admin does on this page reaches any employee, and they cannot reach STYX1–STYX5's projects at all.
   - The owner's own test project "012312 Test" sits in `MINX` for that reason. It goes at the next reseed.
2. **"Sortering" is a hidden setting.** It is `projects.sort_order`, the timesheet's default row order for employees who haven't arranged their own rows. The page doesn't explain it. The owner wants it removed, and wants search plus sorting by code or name instead.
3. **The same page** spells "Tilfoej", "paakraevet", "aendringer" and "Bekraeft" without æ/ø/å, and its deactivate toast says "Slettet" (deleted).

## The worked-out approach (Step 4 cycle 1 here: Opus + Codex, 0 blockers; to be reviewed again on the other machine)

**Server**
- **The organisation's project order becomes the code.**
  - `ProjectRepository.GetByOrgAsync` changes `ORDER BY sort_order, project_code` → `ORDER BY project_code` (`:20`). It also serves the Skema catalog, the legacy `projects` field and `/api/projects/{orgId}/available` (`ProjectEndpoints.cs:79-102`).
  - The container-less arm of `GetSelectedByEmployeeAsync` changes to `ORDER BY p.project_code` (`:111`).
  - The user-preference arm (`ups.sort_order, p.project_code`) is unchanged.
- **The admin writes stop taking a sort number.**
  - `CreateProjectRequest.SortOrder` and `UpdateProjectRequest.SortOrder` are removed (`ProjectEndpoints.cs:182`, `:188`).
  - `UpdateAsync` writes only `project_name`. `CreateAsync` leaves `sort_order` at its column default 0 (`init.sql:1254`).
- **No schema change:** the column stays, unused for ordering. Dropping it, and the seeded ministry projects, becomes a ROADMAP backlog item ("reseed, never migrate").
- **`ProjectResponse` keeps its four members** (shared with the Skema family by the S120 sibling rule). Its `SortOrder` doc comment says what the value is on each surface:
  - the dense position on the row-preference surfaces;
  - the stored legacy number on the organisation-catalog surfaces, which nothing orders by and no screen reads (`SkemaPage.tsx:1366`, `useSkema.ts:1125-1126`; the Codex reader audit found no other consumer).
- **Comments that state the old order** are made true: `SkemaEndpoints.cs:383-388`, `:537-538`; `ProjectRepository.cs:95-101`; the test text at `SkemaRowPreferencesMonthGetTests.cs:185-205`.
- **The Orchestrator regenerates** `docs/api/openapi.json` and `frontend/src/lib/api-types.ts`, and again at the merge with S152, never merging them by hand.
- **Plus Q-1's refusal and Q-4's audit.**

**Page**
- **An "Organisation" picker,** reusing the Konfiguration pattern (`useOrganizations()` + `Select`, `ConfigManagement.tsx:283-292`, `:353-360`).
  - It lists only `orgType === 'ORGANISATION'`, labelled "Navn (ID)".
  - The preselection is derived from the *loaded* list: the actor's own organisation if it is listed, or the only entry. Otherwise the page shows "Vælg en organisation for at se dens projekter."
  - The organisation fetch gets loading, error and retry states, and a real empty state.
  - The card title names the organisation. The project section is keyed by organisation, with `useProjects` inside it, so a switch closes any open form or delete confirmation.
- **A write answered 403** shows "Du har ikke adgang til at ændre projekter i denne organisation." This covers a mixed-role actor: the list is LocalHR-floored, the writes LocalAdmin-floored.
- **"Sortering" is removed.**
- **A search box** on code or name: case-insensitive substring, with the empty state "Ingen projekter matcher søgningen".
- **Sortable headers** with `aria-sort`, toggling ascending and descending. Before any click, the list is in server order.
- **`useProjects`:** the request types and bodies lose `sortOrder` (`useProjects.ts:24-33`).
- **Text:** æ/ø/å on this page only, and "Deaktiveret" on the toast. The same ASCII spelling is spread across other pages (for example `EntitlementSection.tsx:335`, `ProfileEditor.tsx:481`), and fixing those is a separate cleanup.

**Tests**
- **vitest:** `ProjectManagement.test.tsx` and `projectsConfigTypedWire.test.ts` are updated. New cases cover:
  - the preselection, with *asynchronous* mocks;
  - ministries not listed;
  - a switch closing the form;
  - the loading and error states;
  - search, sorting by code and by name;
  - request bodies without `sortOrder`;
  - the 403 message.
- **Regression:** `SkemaRowPreferencesFallbackRegressionTests.cs` is rewritten so that **every** ordering fixture gives `sort_order` against code order, across the legacy `projects`, `rowPreferences.projects` and `catalogs.projects`. Each test is recorded red on base: tests 1 and 2 today use data that agree with code order (`:69-81`, `:97-113`), so a rewritten assertion alone would stay green.
- **Six existing assertions break:** `ProjectOrgBindingTests.cs:203,225,249` (SEC-070) and `S119ProjectSpecRuntimeTests.cs:143,154,238`. They are rewritten to "the name changed AND `sort_order` equals its seeded value", and none is deleted.
- **New facts:**
  - the admin GET is in code order;
  - Q-1: a GlobalAdmin POST to MIN01 answers 400 with no row stored, and a LocalAdmin of an Organisation answers 403 (the ministry type is not disclosed);
  - Q-4's audit rows and events.

## Acceptance (before Q-4's design adds its own)

- [ ] As `demo_admin`: nothing is preselected. The picker lists STYX1–STYX5 and STY01–STY05, and no ministry.
- [ ] Choosing STYX1 shows its four projects under its name.
- [ ] As `demo_styx1_0285` (local admin): STYX1 is preselected.
- [ ] A project created in STYX2 is stored with `org_id = 'STYX2'`. A switch closes an open form.
- [ ] No "Sortering". No `sortOrder` key in create or update bodies.
- [ ] The search finds by part of the code or of the name.
- [ ] Each header sorts ascending and descending, and the code order equals the server's.
- [ ] The timesheet: a container-less employee's rows and the addable catalog follow code order even when `sort_order` disagrees. An employee's own arrangement is kept.
- [ ] Q-1's 400 and 403. Q-4's audit.
- [ ] Gates: build, the CA2100 ratchet, the OpenAPI drift gate, vitest, `tsc`, lint, `typecheck:e2e`, and the touched Regression classes against Postgres.

## Out of scope / backlog

- Dropping `projects.sort_order`, and the seeded ministry projects (MIN01, MIN02, MINX).
- æ/ø/å on other pages.
- The duplicate-code 500 on create (`init.sql:1257` UNIQUE, unhandled in `ProjectRepository.CreateAsync`), pre-existing.

## The review record here (Step 4 cycle 1, 2026-12-22, superseded by the re-review on the other machine)

- **Internal: Opus (`claude-opus-5-5`; not the Fable floor; owner ruling Q-2, now superseded).** BLOCKER 0 / WARNING 5 / NOTE 5:
  - the code-order conflict (→ Q-3);
  - non-falsifiable fixtures;
  - the six broken assertions;
  - ruling B's reversal (→ Q-1, confirmed);
  - QUAL-283 (→ Q-4);
  - NOTEs on the refusal order and status, the served `sortOrder`, the loading states, generated-file ownership, and small items.
- **External: Codex (`gpt-5.6-sol`, xhigh).** BLOCKER 0 / WARNING 5 / NOTE 2. It overlaps the above, and adds:
  - the mixed-role 403 (→ the message);
  - the existing ministry projects (→ backlog);
  - the stale test text.
- Its reader audit found no missed consumer of the organisation-level order.
- The full refinement, with both lenses' findings verbatim in summary, is in the gitignored `.claude/refinements/REFINEMENT-project-admin-org-picker.md` on the Docker machine. It is not needed: this file carries everything it decided.

# StatsTid Frontend Reference
> Design system, component patterns, routing, and test infrastructure for UX Agent context.

## Technology Stack
- React 19 + TypeScript 5 (TypeScript 6+ is held back: [ADR-045](knowledge-base/decisions/ADR-045-dotnet-10-platform-and-refresh-proof-standard.md) D3)
- Vite (dev port 3000, proxy `/api` to `localhost:5100`)
- react-router 8, imported from `react-router` (it replaced `react-router-dom` in S149); BrowserRouter, declarative Routes
- CSS Modules + CSS custom properties (`tokens.css`)
- vitest + @testing-library/react (jsdom environment)
- **Supported browsers:** Vite 8's default build target: Chrome and Edge 111+, Firefox 114+, Safari 16.4+ (early-2023 versions; S149 TASK-14912 R-1). An older floor would be one `build.target` line in `vite.config.ts`.

## Design System (ADR-011, palette amended S57)
- Inspired by designsystem.dk; palette re-skinned S57 to the oes.dk (Økonomistyrelsen) AA-safe scheme
- Font: IBM Plex Sans
- Primary color: `#066b43` (oes-green), hover `#055638`, pressed `#04412b`
- Border radius: `0px` (sharp corners -- Danish gov style)
- Borders: `1px solid` hairlines; no shadows/gradients beyond `--shadow-sm`
- Spacing: 8px baseline grid (`--space-1` through `--space-12`)
- Shadows: minimal (`--shadow-sm: 0 1px 2px rgba(0,0,0,0.05)`)
- Focus ring: `2px solid` gray-600 with `2px` offset (accessibility)

## Design Tokens (`src/styles/tokens.css`)

> **`tokens.css` is canonical** — the values below mirror it as of S57/ADR-011-amended; if they ever disagree, the CSS file wins.

### Colors
| Token | Value | Usage |
|-------|-------|-------|
| `--color-primary` | `#066b43` | Primary actions (6.58:1 on white) |
| `--color-primary-hover` / `--color-primary-dark` | `#055638` | Hover states |
| `--color-primary-darker` | `#04412b` | Pressed/active states |
| `--color-text` | `#343536` | Body text (12.3:1) |
| `--color-text-secondary` | `#6b6b6e` | Secondary text, AA-safe (5.31:1) |
| `--color-gray-50` to `--color-gray-600` | Warm-neutral scale `#f7f6f6`…`#55565a` | Backgrounds, borders, muted text (gray-400 is UI-only, NOT text) |
| `--color-white` | `#FFFFFF` | Card backgrounds |
| `--color-border` / `--color-border-strong` | `#e8e6e6` / `#55565a` | Hairlines / strong rules |
| `--color-success` / `--color-success-light` | `#0f766e` / `#ccfbf1` | Success states |
| `--color-error` / `--color-error-light` | `#cc0000` / `#fee2e2` | Error states |
| `--color-warning` / `--color-warning-light` | `#8a6a00` / `#fef9c3` | Warning states |
| `--color-info` / `--color-info-light` | `#1a6a86` / `#ddeaf3` | Informational states (info-light = current-period highlight) |
| `--color-link` | `#3e72a6` | Hyperlinks |
| `--color-link-visited` | `#6b4d8a` | Visited links |

### Spacing (8px baseline)
| Token | Value |
|-------|-------|
| `--space-1` | `4px` |
| `--space-2` | `8px` |
| `--space-3` | `12px` |
| `--space-4` | `16px` |
| `--space-6` | `24px` |
| `--space-8` | `32px` |
| `--space-10` | `40px` |
| `--space-12` | `48px` |

### Typography
| Token | Value |
|-------|-------|
| `--font-family` | `'IBM Plex Sans', system-ui, sans-serif` |
| `--font-weight-regular` | `400` |
| `--font-weight-medium` | `500` |
| `--font-weight-semibold` | `600` |
| `--font-weight-bold` | `700` |

### Borders & Focus
| Token | Value |
|-------|-------|
| `--border-radius` | `0px` |
| `--border-color` | `var(--color-gray-200)` |
| `--border-focus` | `var(--color-gray-600)` |
| `--border-width` | `1px` |
| `--focus-outline` | `2px solid var(--color-gray-600)` |
| `--focus-outline-offset` | `2px` |

## Component Library (`src/components/`)

### Scratch-built Components
| Component | File | Description |
|-----------|------|-------------|
| Alert | `ui/Alert.tsx` | Status messages (success, error, warning, info). `role="alert"`; `announce={false}` for an item inside a live region, which announces it (S157) |
| ReadFailed | `ui/ReadFailed.tsx` | A read that failed: "… kunne ikke hentes." with "Prøv igen", instead of an empty list or a 0. Keep it on screen while reading again (`busy`), so the keyboard focus stays |
| Badge | `ui/Badge.tsx` | Status indicator labels |
| Button | `ui/Button.tsx` | Primary action element |
| Card | `ui/Card.tsx` | Content container with border |
| Checkbox | `ui/Checkbox.tsx` | Boolean input |
| Divider | `ui/Divider.tsx` | Horizontal separator |
| Drawer | `ui/Drawer.tsx` | Slide-in side panel (admin person/unit edit surfaces). An Escape already handled inside it, or one from a nested dialog, is left to that layer (S150, TASK-15095) |
| FormField | `ui/FormField.tsx` | Label + input + error wrapper |
| Input | `ui/Input.tsx` | Text input field |
| Label | `ui/Label.tsx` | Form label |
| Radio | `ui/Radio.tsx` | Radio button input |
| Spinner | `ui/Spinner.tsx` | Loading indicator |
| Table | `ui/Table.tsx` | Data table |
| Textarea | `ui/Textarea.tsx` | Multi-line text input |

### Radix-wrapped Components
| Component | File | Description |
|-----------|------|-------------|
| Dialog | `ui/Dialog.tsx` | Modal dialog (Radix Dialog primitive). On close the focus returns to what opened it, unless the page has already moved it. `returnFocusTo` names another element, for example a send button that was disabled during the request (S154). `describedBy` names the text a screen reader reads first |
| DropdownMenu | `ui/DropdownMenu.tsx` | Dropdown menu (Radix DropdownMenu) |
| Select | `ui/Select.tsx` | Select dropdown (Radix Select) |
| Tabs | `ui/Tabs.tsx` | Tab navigation (Radix Tabs) |
| Toast | `ui/Toast.tsx` | Notification toast (Radix Toast) |
| Tooltip | `ui/Tooltip.tsx` | Hover tooltip (Radix Tooltip) |

All UI components are barrel-exported from `ui/index.ts`.

### Domain Components
| Component | File | Description |
|-----------|------|-------------|
| BalanceSummary | `BalanceSummary.tsx` | Employee balance overview (norm, flex, absence). Since S150 it says in Danish why the latest settled month's flex balance moved: removed at the cap, no cap, an exit, a minus-cap breach, daily-cap excess (`flexOutcomeLines`, exported so Teamoversigt shows the same words); the day norm is labelled "Dagsnorm ultimo" |
| ~~FlexBalanceCard~~ | — | Deleted in S146 (TASK-14608): the flex balance shows on the Skema balance card, the year tile and the team overview |
| FlexCapExceptionAction | `FlexCapExceptionAction.tsx` | Grant or revoke a manager's or HR's exception to the flex cap for one person and one month, with a Danish confirm step and 409 texts per action (S150, TASK-15062). Hosted in Teamoversigt's expanded row (a month the employee has submitted) and in the "Flexgrænse" section of HR's person drawer (`pages/admin/editPerson/FlexCapExceptionSection.tsx`, any month; TASK-15095) |
| SkemaGrid | `SkemaGrid.tsx` | Monthly spreadsheet grid (days x projects/absence rows); supports read-only/locked rendering (S55). Since S150 each day's difference is counted as pay counts it (`computeDayDiff` in `useSkema.ts`, pinned to payroll by the shared case table): the custom of the day first, an empty closure day −norm, the daily flex cap; days off the flex scheme marked "ikke flex"; a saved row the day could not fully hold shows its stored and credited hours ("medregnet") |
| AllocationSummary | `AllocationSummary.tsx` | Work-time allocation reconciliation summary (S56/ADR-028) |
| ComplianceWarnings | `ComplianceWarnings.tsx` | EU-WTD compliance warnings in one polite live region (S148; see "Accessibility patterns"), and (since S147) one month-level notice, "Hviletid ikke kontrolleret for N dage", for days the 11-hour rest check could not measure. The sentence is built by `restNotCheckedNotice`, exported from this module by design so Teamoversigt shows the same words. Since S148 the rest check reads Skema's clock intervals, so the notice lists only days whose hours are not all on the clock; it stays, in the informational style rather than the warning style (owner ruling R-22; QUAL-234) |
| ~~ProjectPicker~~ | — | Deleted in S72 (the Skema redesign, `c91f63d2`) |
| ~~TimeEntryForm~~ | — | Deleted in S148 (TASK-14803, `b8316737`) with the unrouted `TimeRegistration` page, when the old time-entry route `POST /api/time-entries` was retired (TASK-14802); hours are saved only through Skema |
| WeekGrid _(legacy)_ | `WeekGrid.tsx` | Superseded by SkemaGrid; imported by nothing since `WeeklyView` was deleted (S66, `0abcc84e`) |

> Removed S56 (ADR-028 timer retirement): `TimerControl.tsx` and the `useTimer` hook no longer exist.

### Layout Components
| Component | File | Description |
|-----------|------|-------------|
| AppLayout | `layout/AppLayout.tsx` | Main layout: `Header` → `TopNav` → (`Sidebar` + `<Outlet/>`) |
| Header | `layout/Header.tsx` | Top bar with user info |
| TopNav | `layout/TopNav.tsx` | Level-1 group tabs (S54 two-level nav), role-gated by group prefix |
| Sidebar | `layout/Sidebar.tsx` | Level-2 nav: items for the active group only, each filtered by `hasMinRole` |

### Route Guards
| Component | File | Description |
|-----------|------|-------------|
| RequireAuth | `guards/RequireAuth.tsx` | Redirects to `/login` if unauthenticated |
| RequireRole | `guards/RequireRole.tsx` | Checks `hasMinRole`, renders ForbiddenPage if insufficient |

## Layout System (two-level navigation — S54)
`AppLayout` wraps all authenticated routes: `Header` → `TopNav` → (`Sidebar` + `<Outlet/>`).
Guards compose via nested `<Route element={<RequireRole minRole=.../>}>` wrappers (see `App.tsx`).

**Level 1 — `TopNav` group tabs** (visible by role, Danish labels):

| Tab | Path prefix | Min Role | First route |
|-----|-------------|----------|-------------|
| Min tid | `/tid` | any auth | `/tid/registrering` |
| Godkend tid | `/godkend` | LocalLeader | `/godkend/oversigt` (S87 — was `/godkend/godkendelser`, now redirects) |
| Administration | `/admin` | LocalHR | `/admin/ledelseslinjer` (S91 — was `/admin/medarbejdere`, page removed) |
| Lokale tilpasninger | `/lokal` | LocalAdmin | `/lokal/ok-konfiguration` |
| Global administration | `/global` | GlobalAdmin | `/global/overenskomster` |

**Level 2 — `Sidebar`** shows items for the active group only, each filtered by `hasMinRole`:
- **Min tid**: Registrering (`/tid/registrering`), Oversigt (`/tid/oversigt`)
- **Godkend tid**: Oversigt (`/godkend/oversigt`, the S87 Teamoversigt), Vikariering (`/godkend/vikariering`)
- **Administration**: Medarbejder administration (LocalHR — S91), Audit log (LocalHR), Projekter, Brugerrettigheder (LocalAdmin)
- **Lokale tilpasninger**: Lokal OK konfiguration, Lokale stillingstilpasninger
- **Global administration**: Overenskomster, Organisation, Lønartstilknytning

## Pages & Routes

Routes are defined in `frontend/src/App.tsx`. Unauthenticated → `/login`; authenticated index → `/tid/registrering`.

| Route | Page Component | Min Role | Notes |
|-------|---------------|----------|-------|
| `/login` | `LoginPage` | Public | Redirects to `/tid/registrering` if already authenticated |
| `/` (index) | → redirect | — | → `/tid/registrering` |
| `/tid/registrering` | `SkemaPage` | any auth | Monthly time registration (three-row work-time, S56) |
| `/tid/oversigt` | `ArsoversigtPage` | any auth | The year month by month: hours, absence counted, difference from the norm, and absence balances |
| `/tid/mine-perioder` | `MyPeriods` | any auth | Own submitted periods (no nav item) |
| `/godkend/oversigt` | `TeamOversigt` | LocalLeader | S87 leader Teamoversigt — per-employee table + KPI + bulk-approve over `GET /api/approval/team-overview`; expandable detail = P2/S88; since S150 the expanded row says why a flex balance moved and offers the flex-cap exception |
| `/godkend/godkendelser` | → redirect | — | S87 → `/godkend/oversigt` (`ApprovalDashboard` retained dead-but-tested until S88) |
| `/godkend/vikariering` | `DelegationPage` | LocalLeader | Delegation / vikariering (ADR-027) |
| `/admin/auditlog` | `AuditLogView` | LocalHR | Audit log viewer (ADR-026). Dates are Danish days, the last day included; a refused or failed search removes the earlier rows (S154) |
| `/admin/projekter` | `ProjectManagement` | LocalAdmin | Projects of the organisation chosen in the picker. Everything is locked while a save is out, at most 15 seconds, so its result is always told in the right place (S154) |
| `/admin/ledelseslinjer` | → redirect | LocalHR | **RETIRED at the S109 cutover** → `<Navigate replace>` to `/admin/organisation-medarbejdere`. `MedarbejderAdministration.tsx` DELETED (its capabilities — roster/approver/vikar + the status tiles + the orphan overview — are on the merged page; the "Vis niveau" control was owner-approved-dropped). |
| `/admin/organisation-medarbejdere` | `OrganisationOgMedarbejdere` | LocalHR | **THE Enhedsspor merged admin surface (S107–S109, Phase 3b — FEATURE-COMPLETE).** The 3-region "Organisation & medarbejdere" page (`design_handoff_org_medarbejdere` Model A): left org-structure tree + recursive right "Struktur" + Afgrænsning scope + search + the status-tiles/orphan overview. Renders structure+people from the S106 reads (S107, read-only) AND edits both: the **structure** (Unit drawer + org/MAO mutations, capability-gated; S108) and the **people** (Person drawer + the 4-case placement routing + cross-unit "Ret"/"Tildel leder"; S109). Capability-gated to the live floors (LocalHR/LocalAdmin/GlobalAdmin; the backend re-checks). The single admin surface — both old pages now redirect here. |
| `/admin/brugerrettigheder` | `RoleManagement` | LocalAdmin | Role / access-rights assignment |
| `/lokal/ok-konfiguration` | `ConfigManagement` | LocalAdmin | Local agreement (OK) config overrides |
| `/lokal/stillingstilpasninger` | `PositionOverrideManagement` | LocalAdmin | Local position overrides |
| `/global/overenskomster` | `AgreementConfigList` | GlobalAdmin | Agreement config overview |
| `/global/overenskomster/new` | `AgreementConfigEditor` | GlobalAdmin | Create agreement config |
| `/global/overenskomster/:configId` | `AgreementConfigEditor` | GlobalAdmin | Edit agreement config; the agreement code and OK version are read-only on an existing draft (S150, TASK-15099), and a save keeps every stored value the form does not carry (QUAL-294) |
| `/global/organisation` | → redirect | GlobalAdmin | **RETIRED at the S109 cutover** → `<Navigate replace>` to `/admin/organisation-medarbejdere`. `OrganisationPage.tsx` DELETED (the org tree create/rename/move/delete is on the merged page, GlobalAdmin-gated). |
| `/global/loenartstilknytning` | `WageTypeMappingManagement` | GlobalAdmin | Wage type mapping administration |
| `/global/entitlement-configs` | → redirect | GlobalAdmin | → `/global/overenskomster` |
| `/health` | `HealthDashboard` | any auth | Service health (hidden from nav) |
| `*` | `NotFoundPage` | any auth | 404 fallback |

No page in source is unrouted. (`EntitlementConfigEditor` was deleted in S152, TASK-15231, with its hook: quotas are edited on the agreement's own page. `AbsenceRegistration` and `WeeklyView`, formerly listed here, have since been deleted from source, and so has `TimeRegistration`, deleted in S148 with the old time-entry route, TASK-14803. **`OvertimePreApprovalManagement` left this list in S140** — it was finished and unit-tested but had never been routed, so no user in any role could reach it, and it is now routed under the leader tier with a `Sidebar.tsx` entry in "Godkend tid"; quality row QUAL-162.)

**New in S140 — the HR follow-up surface.** Route `/admin/opfoelgning` ("Opfølgning") inside the `RequireRole minRole="LocalHR"` group, with a `Sidebar.tsx` entry in the Administration group. It is the shape the owner ruled from the S139 HR follow-up register: **one landing page, one tile per process** (open count + age of the oldest item), each process's own list behind its tile. `pages/admin/opfoelgning/WorklistList.tsx` (the backdate worklist, S140) is the first of those lists and takes `{ onResolved }` so the landing page can refresh its tiles after a resolve. **The lists are read-only in S140** (owner ruling OQ-4): the four process actions they point at — reconcile payout, resolve a flagged settlement, record a §21 transfer agreement, settlement reversal — have no frontend yet and are S141 items, so those lists say so rather than offering a form. Two role rules to preserve when extending it: the payroll-recalculation card is Global-Admin-only, renders **no payload** and makes **no network call** (the browser genuinely cannot reach the Payroll host — `/api/*` proxies to the Backend only, and the typed client is generated from the Backend's specification alone), and, since S150 W3, it shows on every exported-month row for a Global Admin: the blocked notice that used to replace it is gone with the block mechanism (R-D91; TASK-15092, TASK-15075). Note also that `RequireRole` renders a **403 `ForbiddenPage` card and does not redirect** — pin that behaviour, not a redirect.

**New in S153:** the eleventh tile, "Ikke modtaget af løn", and its list: months, corrections and payouts that payroll has not received, in one read. The list is read-only; there is no "send now" (owner OQ-1 = B). The tile says "Henter…" while the read is out and "Kunne ikke hentes" when it fails, never "0 sager". Since S156 all eleven tiles do (QUAL-322), and one line above them, "N af 11 kunne ikke hentes." with "Prøv igen", reads only the failed ones again. It never carries urgency colour.

**New in S159:** the twelfth tile, "Skyldige feriedage", with a list and a form (`VacationDebtList.tsx`): who owes vacation days from a finished year, why, and what HR decided. `ArsoversigtPage` shows the employee the days and the outcome, never the reason.

## Hooks (`src/hooks/`)

| Hook | Description |
|------|-------------|
| `useAdmin` | Admin CRUD operations (orgs, users, roles) |
| `useAgreementConfigs` | Agreement config CRUD for GlobalAdmin |
| `useAllocationBreakdown` | Per-employee project-time allocation breakdown for the leader Teamoversigt detail row (S88) |
| `useApprovals` | Lists of months for approval; reads only. The decisions are sent by the screens themselves, with the month's version (see "The month's version on screen") |
| `useAuth` | Legacy auth hook (prefer AuthContext) |
| `useBalanceSummary` | Employee balance summary — norm, flex, absence (typed contract, S120); since S150 with the latest settled month's flex outcome (`flexOutcome`) |
| `useCompensationChoice` | Overtime compensation-model choice |
| `useCompliance` | EU-WTD compliance warnings |
| `useConfig` | Local configuration management |
| `useDelegation` | Acting-manager delegation / vikariering |
| `useEditPerson` | Multi-PUT save orchestration for the admin person drawer (per-section If-Match, partial-failure tolerant; S76b) |
| `useEntitlementEligibility` | HR-only per-employee entitlement eligibility — CHILD_SICK opt-in + senior-day gate (ADR-029) |
| ~~`useFlexBalance`~~ | Deleted in S146 (TASK-14608): the flex balance comes with `/summary`, the year overview and the team overview |
| `useFlexCapException` | Read, grant and revoke one person's flex-cap exception for one month (`/api/flex-cap-exceptions/{employeeId}`, `If-Match` on revoke; S150) |
| `useForest` | Org forest (organizations ⊕ units) for the merged admin page's structure tree (S107) |
| `useOrgMutations` | Organisation/MAO structure mutations for the merged admin page (S108) |
| `usePlacement` | Person→unit placement routing over the stamdata/unit PUTs (merged admin drawer; S109) |
| `usePositionOverrides` | Position override CRUD for GlobalAdmin |
| `useProjects` | Projects of one organisation: read, create, rename, deactivate (S154) |
| `useReportingLines` | Reporting-line hierarchy (ADR-027) |
| `useRoster` | Unit-tagged per-Organisation roster for the merged admin page's Struktur panel (S107) |
| `useSearch` | Server-side units+people search overlay for the merged admin page (S107) |
| `useSkema` | Monthly skema data + approval/reopen plumbing; `computeDayDiff`, the day's difference counted as pay counts it (S150) |
| `useTeamOverview` | Leader Teamoversigt aggregate rows (S87); since S150 each row carries the recorded flex outcome, withheld exactly as the balance is, and since S156 the blank weekdays the employee accepted when sending the month |
| `useTimeEntries` | Read-only list of an employee's time entries (`GET /api/time-entries/{employeeId}`). Its register call left with the retired `POST /api/time-entries` (S148, TASK-14803), and since then **no production code uses it**: its only caller is its typed-wire test (`hooks/__tests__/employeeTypedWire.test.ts`) |
| `useUnitMutations` | Unit structure mutations — create/rename/move/delete, If-Match (ADR-038; S108) |
| `useKeepFocus` | Gives the focus back to the control that had it, after a save that disabled it (S152) |
| `useWageTypeMappings` | Wage type mapping CRUD for GlobalAdmin, and the gap fill for past days without a code (S152) |
| `useYearOverview` | Read-only year overview for ArsoversigtPage (S65). Its difference is the sum of Skema's day differences (S155). A day whose absence ends on half a cent, such as 3.125 hours, can differ from Skema by 0.01 |

> Removed S56: `useTimer` (timer retired, ADR-028). 33 hook files total (excluding tests; S150 added `useFlexCapException`). Not yet described above: `useCalendarBootstrap`, `useEmploymentHistory`, `useHrBackdateWorklist`, `useHrFollowUp`, `useTermination`. A previously-listed `useAbsences` does not exist on disk (absence entry rides the skema/time-entry hooks).

## State Management

### AuthContext (`src/contexts/AuthContext.tsx`)
React Context provider wrapping the entire app. Decodes JWT on login and exposes:
- `user`, `role`, `orgId`, `agreementCode` -- from JWT claims
- `isAuthenticated` -- boolean
- `login(token)` / `logout()` -- state transitions

### apiClient (`src/lib/api.ts`)
Centralized fetch wrapper. All API calls go through this client.
- Typed return: `ApiResult<T> = { ok: true; data: T } | { ok: false; error: string; status: number }`
- Automatic `Authorization: Bearer <token>` header injection
- 401 handling: clears token from localStorage, reloads page
- 204 No Content handling: returns `undefined` as data
- Methods: `get<T>`, `post<T>`, `put<T>`, `delete<T>`

### Role Utilities (`src/lib/roles.ts`)
- `ROLE_LEVELS`: Maps role names to numeric hierarchy (GlobalAdmin=1 ... Employee=5)
- `hasMinRole(userRole, minRole)`: Returns true if user's role level is at or above the minimum

## CSS Conventions
- **CSS Modules** for all component styling (`*.module.css` co-located with `.tsx`)
- Global styles in `src/styles/` (only `tokens.css` currently)
- Never hardcode colors or spacing -- always use CSS custom properties from `tokens.css`
- Class names: camelCase in CSS modules (e.g., `.formField`, `.submitButton`)
- Border radius is always `0px` -- do not override
- Import pattern: `import styles from './Component.module.css'`

## Accessibility patterns

### Live regions (screen-reader announcements) — S148
- **One polite live region per changing panel, always mounted.** A panel whose content should be announced when it changes is a single `role="status"` (or `aria-live="polite"`) element that stays in the page and is filled in place; a region inserted with its text already in it is often not announced. The items inside carry no role of their own, so a changed set is announced once. Examples: the compliance warnings panel (`components/ComplianceWarnings.tsx:85-92`, S148 TASK-14814; empty while loading, and `.region:empty` takes the empty region out of the layout) and Skema's month status and removal announcement (`pages/SkemaPage.tsx:1536-1546`; the removal has a region of its own, because the status region speaks "Gemmer…" during a save and would overwrite it).
- **A note that does not change with what the user does is not a live region.** `Alert` is `role="alert"` (`components/ui/Alert.tsx:16`), which interrupts a screen reader and is announced again after every save, so a fixed explanatory note uses a plain element (S148 TASK-14807, review W-1).
- **Information is not a warning.** The "Hviletid ikke kontrolleret for N dage" notice uses the informational style (`--color-info`, the `.info` rule in `ComplianceWarnings.module.css`), not the breach style (S148, owner ruling R-22).
- **Escape closes the innermost layer only (S150).** A confirm step or dialog inside a drawer handles its Escape and marks it handled (`e.preventDefault()`); the drawer then ignores it, and also ignores an Escape that comes from inside a nested dialog (`components/ui/Drawer.tsx:57-61`; `pages/admin/editPerson/DangerSection.tsx:77-81`). Found by TASK-15095's tests: a toast above a dialog took the Escape, and the press closed the whole drawer.
- **Known gap** (below the quality register's floor; recorded in `docs/sprints/SPRINT-148.md`, C-1): Teamoversigt's detail row gives each warning line its own `role="status"` (`pages/approval/TeamOversigt.tsx:326-349`), against this pattern.

## Test Infrastructure
- **Runner**: vitest (configured in `vite.config.ts`)
- **Environment**: jsdom
- **Globals**: `true` (no need to import `describe`, `it`, `expect`)
- **Setup file**: `src/test/setup.ts`
- **CSS modules**: `classNameStrategy: 'non-scoped'` so class names are stable in tests
- **Test locations**: `__tests__/` directories co-located with source
  - `src/components/__tests__/`
  - `src/components/ui/__tests__/`
  - `src/hooks/__tests__/`
  - `src/pages/__tests__/`
  - `src/pages/admin/__tests__/`
- **Test count (component tier)**: see the test progression in `docs/sprints/INDEX.md`, or run `npm run test` for the live number — this doc previously pinned a count (468/37 files) that froze at S82 while the suite kept growing
- **`testTimeout` / `hookTimeout`**: 30000 (S82) — the grown userEvent-heavy suite (~200s) tripped the default 5s per-test ceiling under vitest's parallel pool even though tests pass <1s in isolation (the FAIL-002/SkemaPage load-contention class); the raised ceiling keeps the gated CI `frontend-build` (no retries) reliably green.

## End-to-End Tests (Playwright — S82, the A-ceiling lifter)
- **Runner**: Playwright (`@playwright/test`), config `frontend/playwright.config.ts` (chromium-only headless, `retries: 2`, trace/video on first-retry).
- **Location**: `frontend/e2e/` (kept OUT of the vitest `src/**` include so the two tiers never collide). `frontend/e2e/helpers/` holds the shared `login()` + the runtime UTC non-boundary-date + per-run-nonce helpers.
- **What it drives**: a REAL browser against the REAL app — the 7-service docker-compose stack (`:5100-5700`) + the vite **dev** server (`:3000`, whose `server.proxy` forwards `/api`→`:5100`). The dev server is a choice, not a necessity: `vite preview` (`:3001`) has its own `preview.proxy` and serves the built bundle, and S149's CI evidence runs drove the journeys against it with `E2E_BASE_URL=http://localhost:3001`; master CI drives only the dev server (a ROADMAP backlog row asks for the built-app pass). `baseURL` is parameterized via `E2E_BASE_URL` (default `http://localhost:3000`) so the same journeys can later target a staging environment.
- **Journeys (7 tests in 5 spec files, as of S150)**: `login.spec.ts` (`emp001` logs in and lands on the registration dashboard); `skema-registration.spec.ts` (`emp001` registers a Sygedag absence on a non-boundary working day, stepping past Danish public holidays since S150 because a holiday plans 0 hours and the save refuses paid absence there, and it persists across reload); `approval.spec.ts` (`emp001` registers and allocates a whole month in Skema and sends it; `mgr03` rejects it, then approves it, stepping Teamoversigt month by month to it); `organisation.spec.ts` (`admin01` edits a person, and creates, renames and deletes a unit, on the merged Organisation & medarbejdere page); `lazy-routes.spec.ts` (every lazy page in `App.tsx` is covered by a route, and every lazy route renders without blanking the shell).
- **Run locally**: `cd frontend && npm run e2e` (with the compose stack up + the dev server running; the config's `webServer` auto-starts/reuses the dev server). 
- **CI**: a dedicated **gated** `e2e-tests` job (`.github/workflows/ci.yml`), independent of `build-and-test`/`smoke-tests` (the S63 "one red must not blind another" lesson): compose up → host `/health` wait (5100-5700) → `playwright install chromium` → `npm run e2e`; on failure it uploads the Playwright report/traces + the compose logs, and `docker compose down -v` runs `if: always()`.
- **Grade note**: this harness lifted the Frontend grade **B→A−** (S82). The remaining residual to reach **A** is a visual-regression baseline + a component-docs pass (tracked follow-ups).

## Saving before leaving: the page-save registry and "Log ud" (S151, QUAL-302)

**Why.** The month grid saves a typed value one second after typing stops. Before S151, "Log ud" removed the login at
once, so a value typed in the last second left without a login, was refused and was lost with no message (QUAL-302).
"Log ud" now waits for the page's saves first.

- **The registry** `src/lib/pageSaves.ts` is a module, not a React context, so the test panel's separate React root
  reaches the same instance. The month grid registers one coordinated flush. Callers take a lock on the page:
  - `lock()` (synchronous, sends nothing) or `flushAndLock()` (lock, then the coordinated flush), which hands
    out `{ release, answer, shown }` at once (S152). `release` works while the answer is still awaited, so "Bliv på
    siden" unlocks at once. `answer` is `{ outcome: 'saved' | 'refused' | 'failed', kinds }`. The caller calls
    `shown` when it has told the person what failed;
  - the page is locked while any holder holds. A holder counts whether or not a page is registered, and each release
    frees only its own holder, once;
  - `kinds` names what did not get through: `save`, `approve` ("Godkend måned"), `preferences` (a row change) or
    `agreement` (unsaved edits in the agreement editor, S152).
- **The coordinated flush** captures every unsettled save of both kinds (cells and work time), including one an
  earlier timeout stopped waiting for, plus any "Godkend måned" or row-preference action under way. It waits for all
  of them under **one 15-second deadline**. Outcome: failed beats refused beats saved; no answer by the deadline is
  failed. A value refused before the click, corrected or not, does not stop it.
- **The logout rule** (`src/components/layout/Header.tsx`):
  - "Log ud" calls `flushAndLock()`. On "saved" it logs out at once.
  - Otherwise it keeps the login and shows **"Ikke alt er gemt"**, with one line per kind that did not get through
    (saves first), **"Log ud alligevel"** and **"Bliv på siden"**. Escape, ✕ and the overlay act as "Bliv på siden".
  - While it waits, the button reads "Logger ud…" with `aria-busy`.
  - The header releases its holder on every path, including its own unmount.
- **A save outlives its page and belongs to one login (S152, QUAL-337).** Unanswered saves are counted in the registry
  (`trackSave`), so "Log ud" waits for them after the person has left the month page too. Each save is tied to the login
  it was typed under, and is never sent without it or under another person's.
- **"Send month" and the preference flush** keep their own flushes and order. A refused save counts as answered there, but the month
  is not sent when a value has changed since "Godkend måned" was pressed, as when a refusal puts a cell back.
- **Tests:** `components/layout/__tests__/Header.logoutWaits.test.tsx` (13 contract cases, written first),
  `Header.logoutHung.test.tsx`, `Header.release.test.tsx`, `lib/__tests__/pageSaves.test.ts`, and the CI browser test
  `e2e/logout-waits.spec.ts`, red in CI-R1 and green in CI-W1.

## The cell record: the month page never guesses what is stored (S152, QUAL-312)

**Why.** When an answer is lost, the page cannot know whether the hours were stored. Showing a guess could send a month
with other hours than the person saw.

- `src/lib/cellRecords.ts` keeps one record per hours cell, shared by the grid and the day panel: the value before the
  cell was entered, the writes not yet answered, whether the stored value is known, and text that cannot be read.
- **A cell is settled only when no write is unanswered and the stored value is known.** Only a read makes an unknown
  value known. Until then the sums show "?", "Godkend måned" is stopped, and typed hours stay on screen marked "Ikke
  bekræftet". "Læs igen" reads the month again.
- **A month page that opens waits for the saves an earlier page left** (`src/lib/pageSaves.ts`), at most 15 seconds. The cells
  of a save still unanswered then are unknown until they are read after its answer.
- **Hours are read by `readHours`** (`src/lib/locale.ts`). "7:30" and "7,30" are 7,5; "7.30" is refused with "Skriv 7,30
  eller 7:30". Text that cannot be read is marked, and the earlier value is kept.
- **Tests:** `src/lib/__tests__/cellRecords.model.test.ts` generates random orders of typing, answers and reads. One
  order only the server can close is QUAL-338.

## After a save: one round of reads (S155, QUAL-330)

**Why.** Hours change balances, rest warnings and absence figures. An old figure must not stand as if it were right.

- When no save waits or is unanswered, the page reads all three in one round. A save never waits for a round.
- **Nothing old replaces something newer.** Each read has a number and knows its month. After 15 seconds
  (`src/lib/withinDeadline.ts`) a read is given up: it opens no dialog and never replaces typed hours.
- **The page says when figures may be old:** "Tallene kan være gamle", with "Prøv igen". "Læs måneden igen" first sends what
  is typed.
- **A refused save names its cells:** "Ikke gemt", and "Sat tilbage" only for cells that show the stored value again. If the
  outcome is unknown, it says so and never "ikke gemt".
- **Hours on a closed project** have a read-only row, "{code} (ikke et aktivt projekt)", with a button to remove them.
- **Tests:** `SkemaPage.figuresAfterSave`, `lateAnswers`, `refusedCells`, `unknownProject` and `corrections`.

## The month's version on screen (S152, QUAL-309)

- Approve, reject and reopen send the version of the month that was shown (`If-Match`): the leader's row, bulk action and
  panel, HR's leaver list, and the employee's own reopen. A tick holds the version it was made on.
- **412:** the screen says "Måneden er ændret, siden du åbnede den", loads the month again and sends nothing by itself.
  403 and 409 can mean the same, because the server judges access and status first.
- **409 `month_changing` on a read:** the month kept changing while it was read. The screen shows the server's sentence
  and "Prøv igen". The leader's panel then shows no hours beside it. The employee's own page keeps its grid,
  which holds their own typing; a side card that could not be read says so.
- The leader's panel lets a decision through only when its three reads agree with the row.
- The texts are in `src/lib/monthVersion.ts`.

## Blank weekdays when a month is sent (S154, QUAL-335)

The server decides which weekdays are blank, what they cost and whether they can be accepted; the page never works it out.
A send with blank weekdays is refused (422, `kind: "coverage"`) with the list. `lib/blankDays.ts` reads it, and gives null for
anything it does not fully understand, so that the page falls back to its ordinary error. `BlankDaysDialog` shows the days, and
"Send alligevel" sends exactly those dates back. The month page uses it for the employee, HR's list for a leaver, where the
dialog names the person. After the send, the month read carries the accepted days (`blankWeekdays`), and the grid, the flex
card and the day panel show those days' ordinary difference: the norm less any credit the day has, and nothing for a day off the
flex scheme. Payroll counts the same.

A send or a save without an answer, or with a 5xx other than 503, is told as "Det er uvist, om …": it may have been stored.
A refusal (4xx, 503) is told as not done. The server's own text is shown only where it is known to be Danish.

## Test mode: the test panel (S151; test equipment, never in a production build)

**Why.** Testing by hand means following one month through several people. The panel switches between the demo people
with a real login each time, so access rules and the audit trail are tested as they are.

- **Start:** `npm run dev:test` (`vite --mode testpanel`). The dev server runs on **port 3002** (strict, localhost
  only), with a coloured strip on every page:
  - who you are;
  - the seven demo people from `src/testpanel/testpanel-cast.json`;
  - "Skift til min leder" and "Tilbage til medarbejderen";
  - a field "Anden demobruger" for any other user.
- **A switch is a real login, never "act as":**
  1. It calls the product's `flushAndLock()`, then the panel's own guards: the page has been quiet for 1.5 s since the
     click, and 1.5 s have passed with no write open.
  2. It stops with "Skiftet er stoppet" ("Skift alligevel" / "Bliv på siden") if a write since the page opened failed,
     was refused or hangs for 15 s. "Skift alligevel" waits for the product flush.
  3. It leaves the app for the dev-server-only blank page **`/__test/`**, which clears the old login, logs in afresh
     through `POST /api/auth/login`, and lands by role with the month carried over.
- **One tab at a time** (Web Locks): a second tab shows only a notice.
- **The gate:** the panel exists only behind one compile-time boolean, `__TESTPANEL__`, defined in `vite.config.ts`
  as `command === 'serve' && mode === 'testpanel'`. It is a literal `false` in every production build, whatever the
  mode. Product code reaches the panel only in `src/main.tsx` and `src/pages/LoginPage.tsx`.
- **Every text the panel shows** is a constant in `src/testpanel/texts.ts`.
- **The boundary (AC-5):** `frontend/scripts/check-build-boundary.mjs` builds the default production build and a
  `--mode testpanel` one (in a temporary folder). It searches both, file names and contents, with escapes decoded and
  NFC-normalised, for every panel-only text, the cast's names and the mode name, and requires the product text "Log ud
  alligevel". It runs in CI's `frontend-build` job ("Test-panel build boundary (AC-5)"). It was shown red once by a
  deliberate import, finding all 23 terms in each build.
- **The panel's own login write** (`src/testpanel/storedLogin.ts`) is the registered shortcut QUAL-BF-021.
- **Parts 2 and 3** of the refinement (chat with Claude; "Tallet er forkert") are not built
  (`.claude/plans/test-panel/REFINEMENT-test-panel.md`).

## File Structure Summary
```
frontend/
  src/
    App.tsx                    # Root component, route definitions
    contexts/
      AuthContext.tsx           # Auth state provider
    components/
      ui/                      # 20 reusable UI components (14 scratch + 6 Radix)
        index.ts               # Barrel export
      layout/                  # AppLayout, Header, TopNav, Sidebar
      guards/                  # RequireAuth, RequireRole
      BalanceSummary.tsx        # Domain: balance overview
      SkemaGrid.tsx             # Domain: monthly spreadsheet (lockable)
      AllocationSummary.tsx     # Domain: work-time allocation (S56)
      ComplianceWarnings.tsx    # Domain: EU-WTD warnings + the rest-not-checked notice (S147)
      WeekGrid.tsx              # Domain: legacy (unrouted)
    hooks/                     # 28 data-fetching hooks
    lib/
      api.ts                   # apiClient fetch wrapper
      jwt.ts                   # JWT decode utility
      roles.ts                 # Role hierarchy + hasMinRole
    pages/
      SkemaPage.tsx            # Main employee page
      LoginPage.tsx            # Authentication
      HealthDashboard.tsx      # Service health
      ForbiddenPage.tsx        # 403 display
      NotFoundPage.tsx         # 404 display
      admin/                   # Admin pages (9, all routed)
      approval/                # Approval pages (MyPeriods, ApprovalDashboard, ApprovalDetailPanel)
      delegation/              # DelegationPage (vikariering)
      config/                  # Config pages (ConfigManagement)
    styles/
      tokens.css               # Design tokens (colors, spacing, typography)
    test/
      setup.ts                 # vitest setup
  vite.config.ts               # Vite + vitest configuration
```

# HR follow-up process register — every hand-off the system leaves for a human

<!-- anchor-sprint: 141 -->

**Status:** DRAFT rev 3.1 (S139 TASK-13904) — **cycle 3: both lenses APPROVED** (Codex APPROVED; Reviewer APPROVED with one phrasing NOTE, applied). Consolidated from three read-only sweeps; **two dual-lens cycles
absorbed** (cycle 1: Codex BLOCKED 2B/4W/2N, Reviewer APPROVED-WITH-WARNINGS 0B/5W/5N; cycle 2: Codex BLOCKED on
two residuals — the NOT-READY column still described aging behaviour, and HRP-005b was a row in the table but not
in the counts — Reviewer APPROVED-WITH-WARNINGS 0B/1W/4N; details in `SPRINT-139.md` § Review). **Owner rulings recorded 2026-09-08** (§ Owner rulings, below): shape 3; the HRP-010 reminder; the payroll cutoff ratified provisionally (HRP-011/012/022 → READY); QUAL-154 first in S140. Row ids
are `HRP-NNN` and are **stable** — rows relocated by review keep their id and say where they went. Line numbers in
`AdminEndpoints.cs`, `EmployeeProfileEndpoints.cs` and `ApprovalPeriodRepository.cs` were re-cited against the S139 CLOSE
tree after the last product edit (they shifted three times during the sprint as the clock-seam work ran alongside the
reviews). **"Revisit, not shield"** semantics as in the SEC and QUAL registers.

## What this register is, in plain language

StatsTid increasingly hands HR a list and walks away. A backdated correction lands a row on a worklist; a
holiday-year close that cannot lawfully forfeit days parks the settlement for a human decision; a leaver's
last month must still be approved and sent by someone; an approved month reaches payroll only when an admin
calls the export by hand; a manager's stand-in expires and the reports fall back to an absent approver. Each
was designed on its own, usually well, and each stops at the same point: the system records the debt
truthfully and nothing escalates it. Nobody had looked at those hand-offs **together**, so the Increment-4
question — one HR "to-do" surface, or a list per process? — had no evidence to stand on.

This register puts every hand-off in one table with the same columns: what creates it, who owns it, by when
and on whose authority, how (or whether) it surfaces today, what happens when it ages, and how its resolution
is audited. Four headline findings, recomputed from the rows after two review cycles:

1. **Fifteen hand-offs are HR's or an admin's to resolve. Almost none are visible.** Two appear as count
   tiles embedded in the organisation page; three have an API list nobody's screen calls; one is write-only;
   the other nine have no surface in any form — the person must already know which employee and year to look
   at. The refinement's claim "HR has no follow-up surface" is confirmed for the worklist and the whole
   settlement family, nuanced by the organisation page's two tiles, and worse in one place: a finished
   overtime pre-approval worklist page was never given a route (a leader tool, so outside this register's
   rows, but a real defect).
2. **Nothing escalates.** Not one of the fifteen computes "this has been open too long". One process computes
   an expiry and acts on it (the stand-in poller closes a lapsed delegation) and tells nobody. The single UI
   label that claims a deadline — "godkendere efter frist", approvers past deadline — counts every manager
   with a pending month and never reads the deadline stored on the period.
3. **Only one hand-off is decision-ready.** Accountable roles are known for every row except one half of one
   (who acts when an HR or Admin role assignment itself lapses). But a **deadline with a stated source** exists
   for exactly one: the §21 vacation-transfer agreement (31 December, Ferieloven). The other fourteen have
   never had "by when" ruled — not by law, not by the agreements, not by the institution. Two values in code
   look like deadlines (month-end + 2 and + 5 days on approval periods) but are developer defaults no one has
   ratified. Under the owner's ruling, an aging rule is therefore proposed for one row; for the rest the
   register names the missing fact and what settling it would make possible — no rule is proposed for them.
   **Post-close ruling (2026-09-08):** the owner ratified the month-end + 2 / + 5 defaults as provisional institutional
   deadlines and set the export cutoff at the manager deadline, making HRP-011/012/022 decision-ready — four of fifteen.
4. **The biggest gap was outside every sweep's universe.** Every approved month reaches payroll only when a
   Local Admin calls `calculate-and-export` per employee and month. No job does it, no screen calls it, and
   no list shows approved months that have not gone. SYSTEM_TARGET names "cutoff dates" as configuration;
   none exists. The internal review lens found it; the register carries it as HRP-022.

## Method (vetted by the S139 refinement's dual-lens review; reproducible)

**Definition.** A hand-off is a system state that requires a LATER human action by an accountable person to
resolve. **Inclusion rule:** IN if the resolver is Local HR, Local Admin or Global Admin (roles per
`SYSTEM_TARGET.md` §F), or if the item BECOMES theirs by aging (an unapproved month at the payroll cutoff, an
expired delegation with no cover, a leaver whose last month is never sent). OUT: employee and leader steps
inside the designed §H approval flow — listed once as **B-rows**, not analysed; same-actor work in progress is
not a hand-off. Ops-facing dead-ends with no HR role are listed once as **O-rows**. Specification-stated
duties with no code, and computed-but-never-persisted facts, are kept as **gap rows** outside the strict
definition so they are not lost.

**Universes and coverage (three read-only `trace` agents, Sonnet tier; reports under
`.claude/sweeps/S139/TASK-1390{1,2,3}-*.md`, gitignored — the evidence is carried in the rows):**

| Universe | Coverage | What was swept |
|----------|----------|----------------|
| (i) Backend endpoint layer — `src/Backend/StatsTid.Backend.Api/Endpoints/*.cs` | **EXHAUSTIVE**: all 25 endpoint files (26 347 lines) + `ApiEndpoints.cs` + the 4 `Endpoints/Helpers/` files (plumbing only) | three seed families: 169 "HR must / manual / by hand / worklist…" comment hits in 15 files; ~180 409/422 sites in 19 files, each classified CORRECTED-REQUEST (caller retries → OUT) or LATER-HUMAN-ACTION (IN); 259 `HROrAbove` / `LocalAdminOrAbove` / `GlobalAdminOnly` mutations in 24 files asked "is this the resolution step of a hand-off?" Caveat: ~15–20 org-hierarchy 409s in `AdminEndpoints.cs` (the org/unit block) classified by pattern against read siblings |
| (ii) Infrastructure + hosted services + event vocabulary + DB lifecycle columns | **EXHAUSTIVE**: 87 source files under `src/Infrastructure/StatsTid.Infrastructure/` (9 IN, 78 OUT with reasons); all 94 event types in `EventSerializer.EventTypeMap` (`EventSerializer.cs:16-219`); all 68 tables in `docs/generated/db-schema.md` (6 IN, 62 OUT) | the three hosted services (`Program.cs:44-46`): `OutboxPublisher`, `DelegationExpiryService`, `SettlementCloseService`; status / `*_at` columns with no writer for the resolved side |
| (iii) Rule engine compliance, Orchestrator control loop, frontend surface, spec sources | **SAMPLED** (declared): every route in `frontend/src/App.tsx` with its `minRole` gate (exhaustive over routes; 6 admin config pages grep-checked only); `RestPeriodRule.cs`, `ComplianceEndpoints.cs`, `OrchestratorControlLoop.cs`, Orchestrator `Program.cs` in full; `SYSTEM_TARGET.md` §F/§H/§K/§N; ADR-013, ADR-033, ADR-040; `danish-agreements.md` grepped for deadline vocabulary | 8 spec-stated HR obligations extracted |
| **Review probes (cycles 1–2)** | the Payroll host's endpoints and export service, the External host, `EmploymentDateEndpoints.cs` in full, SYSTEM_TARGET §H/§K/§N and the payroll section, GDPR mentions; every citation re-opened and every negative claim re-grepped by both lenses | three missed hand-offs (HRP-022, HRP-005b, HRP-023) and two O-rows added; eleven cells corrected |

**Evidence bar.** Every cell cites `file:line` or `doc §:line`. `VERIFIED` = read in code by a sweep and re-opened
by the Reviewer; `UNVERIFIED` = stated with what would settle it. Orchestrator spot-checks (2026-09-07) are cited
"[Orch]". All greps excluded `.claude/worktrees/`.

**Columns.** Trigger · Accountable role (source: code authorization / spec) · Deadline + SOURCE (law / agreement /
institutional / `NONE` → Phase B) · Surfacing today (`UI` / `embedded tile` / `API list` / `API write-only` /
`log only` / `nothing`) · Aging (none / expiry / escalation) · Resolution + audit trail · Classification (`designed
workflow` / `API-only list` / `silent state` / `fail-loud dead-end`) · **Decision-readiness** (deadline source AND
accountable role both known → READY; else NOT READY, missing fact named) · Increment-4 relevance.

**The nine ROADMAP-named members, mapped:** (1) backdate worklist → HRP-001/002 · (2) ADR-033 settlement review →
HRP-005/005b/006/007/009/010 · (3) leaver lifecycle → HRP-011 (+ HRP-007 §26; deactivation itself is automatic,
`SettlementCloseService.cs:454-641`) · (4) window-edit strand refusals → HRP-004, ruled not a hand-off · (5)
ADR-013 recalculation → HRP-003 · (6) config DRAFT→ACTIVE → HRP-017, ruled same-actor WIP · (7) compliance
warnings / compensatory rest → gap rows HRP-019/020 · (8) "hired today" default → HRP-016, ruled not a hand-off ·
(9) undated-employee / data-integrity → HRP-015.

## The rows — HR / admin hand-offs (15 at S139; S145 added HRP-001b and HRP-024; S147 designed HRP-025 … HRP-029 for ADR-043; S148 built HRP-025 and HRP-026)

### Time-control corrections (ADR-013 / ADR-040)

| Id | Process | Trigger | Accountable role | Deadline + source | Surfacing today | Aging | Resolution + audit | Class | Ready? | Inc-4 |
|----|---------|---------|------------------|-------------------|-----------------|-------|--------------------|-------|--------|-------|
| **HRP-001** | **Backdate worklist — EXPORTED_MONTH row** | a dated profile / agreement-code / category correction touches an already-exported payroll month — `EmployeeProfileEndpoints.cs:752-765`, `AdminEndpoints.cs:2188-2190` (users PUT) and `:2783-2785` (the dedicated agreement-code PUT); writer `HrBackdateWorklistRepository.cs:671-733`. **S145 (TASK-14509; R5(a), R5(c)):** a bounded correction now also reaches the month that *settled* its last week. The writer extends the interval to the Monday after the week holding its last day, so a correction effective Tuesday 29 September 2026 and bounded at 1 October also flags October, which pays that week (Q3 = F1). And reopening month M while M+1 is already exported writes a separate, non-blocking `PRIOR_MONTH_REOPENED` row on M+1 (HRP-001b) **S148 (O-15; TASK-14820, TASK-14821, TASK-14823):** the triggers now also include a configuration write dated into the past (`CONFIG_PUBLISHED`: the agreement-config publish, the four position-override writes and an institution's local-profile write; each lists every exported month and settled year it reaches, once per month and year per write), a backdated organisation transfer (`ORGANISATION_TRANSFER`) and an employment-date change (`EMPLOYMENT_WINDOW_CHANGE`), each with its settled-year flag (HRP-002); the profile close lists under the existing profile trigger. The worklist page names the three new kinds in Danish (TASK-14824: "Konfigurationsændring", "Organisationsskift", "Ansættelsesperiode-ændring"). | Local HR floor, `HROrAbove` — `BackdateWorklistEndpoints.cs:100, 212`; spec ADR-040 D8 "readable by HROrAbove only" | **NONE** — ADR-013 forbids cascade and names no time bound | **API list + worklist page.** *S139 analysis, kept as written:* **API list**: `GET /api/hr/backdate-worklist` (`:60-101`); no frontend route, page or hook — only the generated type (`frontend/src/lib/api-types.ts:3448, 3481`) and a type-contract test. *Since S140* the rows are listed on the worklist page under `/admin/opfoelgning` (`frontend/src/App.tsx:125-126`; `WorklistList.tsx`), which also shows the S145 block text in the resolution column (`WorklistList.tsx:110-114, :409`). This row's Class and Inc-4 cells are the S139 analysis too; see "What S140 BUILT" below *(made consistent S145 Step 7a, N-5)* | none — `recalculatedSince` / `reversedSince` say whether data MOVED, not how long the row waited (PAT-026) | `POST …/{id}/resolve` Recalculated / Dismissed with If-Match; `BackdateWorklistRowResolved` event + ADR-026 audit row, one tx (`BackdateWorklistEndpoints.cs:171-204`; repo `:993-1047`); the fix itself is HRP-003. **S144 (QUAL-165 built):** a third outcome, **`HANDLED_MANUALLY`** ("Håndteret manuelt": HR fixed the month outside the system). On an EXPORTED_MONTH row it is Global-Admin-only, the same gate as Recalculated; on SETTLED_YEAR any HR may use it. `RECALCULATED` on a row the system knows it cannot recalculate (`recalcBlockedBy` non-empty) is now refused server-side for every role: 409 `{ error, kind: "worklist-recalc-blocked", blockedBy }`, nothing written. Every resolution, Dismissed included, records the block set in force at the claim on the row (`resolution_blocked_by`) and on the event (`blockedBy`), so the audit record says whether the month was blocked when it was closed. **S145 Stage B:** `recalcBlockedBy` now holds at most one id, `QUAL-209`, for an agreement change inside a Monday–Sunday week the month settles, on a day other than its Monday (the same week rule payroll applies), and the worklist shows it with a Danish explanation ("overenskomstskift midt i en uge — ugen kan ikke afregnes efter to overenskomster"). Profile, category and Monday agreement changes no longer block (before Stage B they derived `QUAL-149` / `QUAL-150`). The derivation judges hires and leavers without their employment window (QUAL-210) and only the open row's own triggers (QUAL-212) | API-only list | **NOT READY** — missing: by when a correction reaching an exported month must be recalculated (institutional: before the next payroll export of a later month?) | the worklist UI |
| **HRP-001b** *(added S145, 2026-10-14; retires with F1 in S148 stage 1, ADR-043)* | **Backdate worklist — EXPORTED_MONTH row from a prior-month reopen (`PRIOR_MONTH_REOPENED`)** | a month M is reopened while M+1 is already exported **and** M+1 starts mid-week, so M+1's opening week (settled with M+1 under Q3 = F1) read days of M. Written in the reopen transaction (`ApprovalEndpoints.cs` reopen handler → `HrBackdateWorklistRepository.WriteForPriorMonthReopenedAsync`, TASK-14509, R5(c), R36: M+1 only, never the widened path) | as HRP-001 | **NONE** (as HRP-001) | as HRP-001; the worklist page labels it "Forrige måned genåbnet" (TASK-14510) | none (as HRP-001) | same resolve verb. **Non-blocking**: the trigger's `EffectiveFrom` is the Monday of M+1's opening week (Mon 28 Sep 2026 for September), a day in M, so it never blocks M+1's recalculation. **Known gap closed by TASK-14512 Do 7 (merged `250fcdf`):** a reopen and a concurrent M+1 export could interleave so that both committed with no row. The export now takes M's approval row `FOR SHARE` and rechecks APPROVED inside its own transaction: if the reopen commits first, the export answers 409 and exports nothing; if the export commits first, the reopen sees its record and lands the row (`ApprovalEndpoints.cs:1771-1776`, pinned in `PriorMonthExportRaceTests.cs`). A correction (`/recalculate`) of M+1 is not under that lock (QUAL-201) | API list + worklist page | as HRP-001 | as HRP-001 |
| **HRP-002** | **Backdate worklist — SETTLED_YEAR row** (reverse-then-re-settle) | a correction reaches a settled holiday year; the revaluation SKIPS the year and flags it — `HrBackdateWorklistRepository.cs:745-892` | as HRP-001 | **NONE** | as HRP-001 | none | same resolve verb; the fix is the reversal (HRP-009) then re-settle on ADR-033 rails | API-only list | **NOT READY** — same missing fact, plus whether a settled year may stay stale across a ferieår boundary | worklist UI; the reversal must be reachable FROM the row |
| **HRP-003** | **Manual recalculation after a correction (ADR-013)** | any correction to an exported month (HRP-001 is its diagnostic list). ADR-013:25 says an administrator can manually trigger corrections for downstream periods and :37 that administrators must manually identify and correct them; a "cascade assistant" is named there as a future enhancement | **Global Admin** — `POST /api/payroll/recalculate` is `GlobalAdminOnly` (Payroll `Program.cs:441`, `:540` (at the S144 close)) | **NONE** | **nothing** beyond HRP-001's list; no "which periods are affected" view exists | none | the recalculation evolves the corrections manifest (ADR-034 D5) and is audited in the Payroll context; confirmation against the payroll system is manual. **S145 Stage B (R-64), as it stands now:** the calculating routes (`/api/payroll/recalculate`, `/api/payroll/calculate-and-export`) pay a month with a mid-month profile, category or Monday agreement change part by part, each part under its own dated wage-type codes. The one manual case is an agreement change inside a settled week (a Monday–Sunday week the month pays, on a day other than its Monday): the payroll routes that plan a month (the two calculating routes since S147; four until then) answer the week-check **422** `{"success":false,"error":"…","kind":"payroll-recalc-blocked","reason":"agreement-change-mid-week","interiorBoundaryCauses":["AgreementCodeChange"]}`, with no rule id, no date and no employee id, and write nothing; the worklist id is `QUAL-209`. *(Until S147 the raw `/api/payroll/export` and `/export-period` routes, which mapped every line under one profile, also refused every split month, with **422** `reason: "split-month-single-profile-route"`, and pointed to the calculating routes. TASK-14716 retired them (SEC-054, merged `169e9980`), and that reason went with them.)* `HANDLED_MANUALLY` stays the resolution for the residual. **Three things the admin must know since S145:** (1) **recalculate M+1 too**: a week that crosses a month boundary is paid by the month holding its Sunday, so when a correction of M names the next pay period in its response (`nextPeriodToRecalculateStart` / `End`; also on its event and audit row), recalculate that month as well (Q7 (b); the tracked follow-up is QUAL-213); (2) **a month's last-days overtime is paid with the next month**: the overtime of a week that ends in the next month is dated that week's Sunday and appears on the next month's export (Q3 = F1); (3) **approve the previous month first**: a month whose first week reaches back into the previous month is calculated only once that month is APPROVED, otherwise the calculating routes answer 409 `payroll-prior-month-not-approved` (HRP-024). **A fourth since S147 (QUAL-229, TASK-14700, merged `f78ddba8`):** (4) **repair a stale chain in order.** After a correction of month M moves its closing, any month built on the old figure is stale. A later export or correction is refused **409** `payroll-prior-month-stale`, writing nothing and naming the **earliest** stale month in the response's `month`; the body carries no employee id and no digit. Recalculate that month, then the next, in order, until the export goes through. Recalculating the named month never meets its own staleness. If the month was named because its own employed predecessor has no ledger record, it answers the case-4b refusal (also 409; every flex-ledger refusal kind maps to 409, `FlexLedgerRefusalException.cs:35`) naming that predecessor, so that one is exported or corrected first. **A fifth since S147 (SEC-054; owner OQ-3 = (a) + (i); TASK-14715 merged `9cbf164b`, TASK-14716 merged `169e9980`):** (5) **a month first reaches payroll only from its own approved month, through `/calculate-and-export`.** The raw routes, which let one administrator send hand-written lines, are retired, so a paid month changes only through `/recalculate`, this row's path. A month before the employee's ledger start is paid like any other, with its flex "not tracked": no flex payout and no balance recorded. With pay lines it is locked, and a correction keeps its flex untracked. With none, nothing was recorded, so `/recalculate` refuses it as never exported (**422** `payroll-not-exported`), and the month is reopened and edited instead. A correction needs only the month's export record, so a month the raw routes recorded before S147 can still be corrected, although no approved month stands behind it; and a case-4b refusal naming a month "exported without a flex balance" can now only concern such a month. *(S144, kept for the record:)* a month with a mid-month agreement-code change could not be recalculated or exported automatically, because the live whole-week rules could not be split. The calculating routes answered the planner's 422 (`employedSegmentCount: 2`, `interiorBoundaryCauses: ["AgreementCodeChange"]`, `ruleId: "OVERTIME_CALC"`) and wrote nothing, and such a month went to the manual path, recorded on the worklist as `HANDLED_MANUALLY`, until QUAL-149/150 landed. Before S144 these months had been exported with wrong wage-type lines. An agreement code set and withdrawn on the same day leaves a zero-width row that counts as a change, by design (the read has no exclusions); and from the S144 close the raw routes re-planned and refused the same months (TASK-14410; QUAL-183). A Rule Engine outage makes every payroll route that plans answer 503 (`payroll-rules-unavailable`) with no payroll write (the refused request is still audited). `/export-corrections` formats and writes nothing, so it has no outage case; the operator retries, and no manual step is needed (TASK-14412, QUAL-185) | fail-loud dead-end (the need lives only in the worklist row it came from) | **NOT READY** — missing: the institutional "before the next payroll run" rule | the worklist's "recalculate" action calls this path — note the role mismatch (checklist) |

### Vacation settlement (ADR-033)

| Id | Process | Trigger | Accountable role | Deadline + source | Surfacing today | Aging | Resolution + audit | Class | Ready? | Inc-4 |
|----|---------|---------|------------------|-------------------|-----------------|-------|--------------------|-------|--------|-------|
| **HRP-005** | **Settlement flagged PENDING_REVIEW** (§34 forfeiture / §22 feriehindring — fail-closed, never auto-forfeit, ADR-033 D10) | the period-close poller finds an over-cap remainder it may not forfeit → row written `PENDING_REVIEW` + `SettlementManualReviewFlagged` — `SettlementCloseService.cs:354-429` → `VacationSettlementService.cs:364, 496` (year-end), `:676` (TERMINATION negative pre-clamp), `:770` (leaver-deferred) | `HROrAbove` — `VacationSettlementEndpoints.cs:1052`; spec ADR-033 D9 amendment 7(e) | **NONE** — ADR-033 D5/D10 name no SLA; the statutory §34 boundary is when the settlement is DUE, not when the review must finish | **nothing**: no GET lists PENDING_REVIEW rows org-wide — not even API-only; the only visibility is the per-employee `/api/balance/{employeeId}/summary` "still pending" flag (`BalanceEndpoints.cs:373-380`) | **none — and by design the poller never revisits it**: ADR-033 D5 makes the due-check skip `PENDING_REVIEW` (ADR-033:38), so the row is raised once | `POST …/{employeeId}/{type}/{year}/resolve` FORFEIT / DEFER / WAIVED / FERIEHINDRING — atomic CAS + outbox event + ADR-026 audit (`VacationSettlementEndpoints.cs:357-1052`) | **silent state** (undiscoverable without the key) | **NOT READY** — missing: how long a flagged year may sit unreviewed (the §34 lapse date is the natural outer bound — Phase B to confirm) | a "pending settlement reviews" list — a NEW read |
| **HRP-005b** | **Refused TERMINATION settlement (R7b) — flagged, no row** | a leaver's target ferieår already holds an active YEAR_END row → the termination settle is REFUSED via `RefuseTerminationConflictAsync` with `SettlementManualReviewFlagged` + ADR-026 audit + log and **writes NO settlement row** (`VacationSettlementService.cs:180-196, 1000-1032`); the R3 anti-join keeps the tuple out of later polls (`SettlementCloseService.cs:392-400`) | `HROrAbove` (the reversal + re-settle path) | **NONE** | **log / event only** — even HRP-005's per-employee balance flag cannot show it, because there is no `PENDING_REVIEW` row to read | none; never re-fires | fix = reverse the YEAR_END row (HRP-009) then re-settle as TERMINATION (ADR-033 D9) | **silent state** | **NOT READY** — as HRP-005 | the same list must include event-only flags |
| **HRP-006** | **§24 payout-pending reconciliation** | settlement SETTLED with `payout_days > 0` and `payout_reconciled_at IS NULL` — `VacationSettlementEndpoints.cs:1103-1105` | `HROrAbove`, org-scoped — `:1134` | **NONE** — waits on the external payroll system (SLS) | **API list**: `GET /api/vacation-settlements/payout-pending` (`:1060-1136`), oldest-first; no frontend caller | none (ordering only) | `POST …/reconcile-payout` CAS write of `payout_reconciled_at/by` + `AppendAuditAsync` (`:1337`) — **no outbox event**: `IOutboxEnqueue` is injected only at `:365` (resolve), the reconcile handler (`:1143-1361`) enqueues nothing → QUAL candidate | API-only list | **NOT READY** — missing: the SLS reconciliation window (payroll calendar) | payout-pending tile + list |
| **HRP-007** | **§26 termination payout REQUEST** | TERMINATION settlement SETTLED with `CrystallizedDays > 0` after the end date — `TerminationPayoutRequestEndpoints.cs:41-60, 216-254`; the settlement itself is automatic (`SettlementCloseService.cs:678-809` → `VacationSettlementService.cs:657`) | `HROrAbove` — `:372`; spec ADR-033 D9 "HR-recorded" | **explicitly none, by design**: `:70-72` "NO statutory-deadline validation is applied to requestDate … the recorded follow-up owns deadline semantics" | **nothing**: the file has exactly one route (`:92`, the POST); no GET lists settled terminations without a request; no frontend | none | `TerminationPayoutRequested` event + ADR-026 audit, one tx (`:334-344`); consumed by the Payroll host (O-rows) | **silent state** — if HR forgets, nothing surfaces it | **NOT READY** — missing: the §26 payment deadline as a date rule (Ferieloven §26 — Phase B) | "settled terminations awaiting request" — a NEW read |
| **HRP-009** | **Bare settlement reversal → "needs re-settling"** | discovered REACTIVELY: the end-date PUT returns 409 naming `reversalEndpoint` and every blocking settlement row (`EmploymentDateEndpoints.cs:559-591` — the ONE 409/422 site in the endpoint layer classified LATER-HUMAN-ACTION) | `HROrAbove` — `SettlementReversalEndpoints.cs:243` | **NONE** | **reactive only**; after a bare reversal the state "this ferieår must be re-settled" is recorded NOWHERE: `SettlementReversalEndpoints.cs:19` calls it "TERMINAL in 3b"; `SettlementReversalService.cs` has no worklist write [Orch, Reviewer] | none | two-aggregate CAS, no ETag by declaration (`:78-83`); `SettlementReversed` event | **fail-loud dead-end** | **NOT READY** — missing: when a reversed year must be re-settled | the reversal must leave a row HRP-002 can show |
| **HRP-010** | **§21 vacation-transfer agreement recording** | the employee wants to carry the 5th week forward; HR records the written agreement — `POST` / `PUT /api/vacation-transfer-agreements/{employeeId}` (`VacationSettlementEndpoints.cs:344, 347`; handler `:110-348` calls only `transferRepo.InsertAsync/UpdateAsync`, `:283, :301`) | `HROrAbove`; spec ADR-033 D8 "HR-recorded" | **31 December — Ferieloven §21 (law)**; after it the untaken week falls to §24 auto-payout | **API write-only**: POST + PUT exist, **no GET or list anywhere** (the file's only `MapGet` is payout-pending, `:1060`) [Orch, Codex, Reviewer] | none | the repository writes its own `vacation_transfer_agreement_audit` (`VacationTransferAgreementRepository.cs:213-222`); **no outbox event exists or is defined** for a transfer agreement (`EventTypeMap` has only the unrelated `FeriehindringTransferred`; ADR-033:42) → QUAL candidate | **silent / write-only state** | **READY** — role known, deadline statutory | a "5th week not yet agreed" list from 1 Nov; the record-agreement action; a GET for what was recorded |

### Employment lifecycle, approval flow and organisation

| Id | Process | Trigger | Accountable role | Deadline + source | Surfacing today | Aging | Resolution + audit | Class | Ready? | Inc-4 |
|----|---------|---------|------------------|-------------------|-----------------|-------|--------------------|-------|--------|-------|
| **HRP-011** | **Leaver's final month — approval + send** | employee deactivated while a month sits DRAFT / SUBMITTED / REJECTED — `ApprovalEndpoints.cs:1868-1930` (the S136 dead-end, opened for HR in S138) | Local HR floor forced for a terminated subject — `:1857-1864, 1908-1929` | **NONE** for a month never created; deadlines exist only on period rows that exist (HRP-012) | **nothing proactive**: `GET /api/approval/pending` (`:597-679`) lists SUBMITTED and EMPLOYEE_APPROVED rows (`ApprovalPeriodRepository.cs:141, 154, 293`) — a never-drafted final month has no row | none | standard send-command outbox + audit. **S147 (QUAL-230 closed; owner OQ-2; TASK-14710 … 14714, merged by `652f26aa`): whose turn it is now depends on the day.** D is the last day employed. **D+1 to D+5** (the manager's grace): the leaver is still active, cannot log in, and their manager approves, rejects or reopens the month from Teamoversigt as before; HR can act too, as for any employee. **From D+6** only HR may act, decided by the date (S147 Step 7a, TASK-14725, merged `2cfae13c`: whether or not the leaver job has switched the person off yet; the job's switch-off stays as a second guard. Before TASK-14725 the hand-over waited for the job's poll, SEC-058. If the job missed the switch-off, `/remove` of the leaver works only to D+5; from D+6 HR switches the person off directly through `PUT /api/admin/users/{userId}` or the end-date correction, or reassigns the reports one by one): approve, reject and reopen at the LocalHR floor, and payroll's `/calculate-and-export` at LocalAdmin, for a month that holds an employed day (a month with none gets a date-free 422). The list shows the final month from D itself, because it keys on the end date, never on `is_active` (`HrFollowUpApprovalReadRepository.cs:373-378`). **The hand-over date:** each leaver row says whose turn it is, for example "Leder til og med 18. marts 2026, kun HR fra 19. marts 2026" (`FollowUpLists.tsx:217-222`). It is derived from the end date plus `ManagerGraceCalendarDays` (`HrFollowUpApprovalReadRepository.cs:733-737`); nothing new is stored, and this HR-scoped row is the one place the dates may appear (ADR-040 amendment 2026-11-03, D7 precision). **The HR actions on the row:** "Åbn måned" opens the month in the same read-only grid the manager sees; "Send måned" appears where no period exists or it is DRAFT or REJECTED; "Godkend" and "Afvis" appear where the month is SUBMITTED or EMPLOYEE_APPROVED (`FollowUpLists.tsx:281-282`). Each is offered only where the server accepts it, and refusals are shown in Danish. If HR sends the month, a second HR-tier person approves it (SEC-053). **Aging is unchanged:** the row is aged from the month's manager deadline, month-end + 5 (`HrFollowUpApprovalReadRepository.cs:331`, `:349`), not from the hand-over date | **silent state** | **READY** (owner ruling 2026-09-08: the cutoff for a leaver's last month = the manager deadline, month-end + 5, provisional) | the termination screen's checklist ("last month sent?") |
| **HRP-012** | **Unsubmitted / unapproved month past deadline** (aging INTO HR) | period stays OPEN past `employee_deadline` or SUBMITTED past `manager_deadline`; both **hard-coded at period creation, month-end + 2 and + 5 days** (`SkemaEndpoints.cs:524-525`), stored per period (`ApprovalPeriodRepository.cs:1804`) | Leader (B-row flow); becomes HR's by aging — the organisation page is HR's (`App.tsx:101`, LocalHR) | **NONE stated** — the +2 / +5 are developer defaults nobody has ratified; SYSTEM_TARGET §G:167 names "cutoff dates" as configuration that does not exist | **embedded tiles** on `admin/organisation-medarbejdere`: "Ikke indsendt" = non-orphan employees with `periodStatus === 'OPEN'` (`StrukturPanel.tsx:942`), "Ikke godkendt … godkendere efter frist" = managers with any pending SUBMITTED month (`:941-943, 1304-1328`) | **none computed — and the label overclaims**: nothing reads the stored deadlines except the Skema DTO (`SkemaEndpoints.cs:517-518`); no hosted service reads `approval_periods`; "efter frist" is a static caption [Orch, Reviewer] | approve / reject / reopen in `TeamOversigt` (cross-page) | designed workflow with a **mislabelled tile** | **READY** (owner ruling 2026-09-08: +2 / +5 ratified as provisional institutional deadlines) | fix the tile to compute from the stored deadlines before any aging colour is trusted |
| **HRP-013** | **Employee with no approver (orphan)** | no structural approver resolves for the employee (`isOrphan` on the roster row) | Local HR / Local Admin (`canEditUnits` gate) | **NONE stated**; consequence: nobody can approve the month | **embedded card** "mangler godkender" with inline assign (`StrukturPanel.tsx:940, 1331-1367`) — per-organisation scope, no cross-org roll-up | none | assign approver; audited via the reporting-line write | designed workflow | **NOT READY** — missing: whether an orphan is tolerable at all, or must be fixed before the month's manager deadline (itself HRP-012's unratified value) | keep; add a cross-org roll-up. **S147 note (C-1, 2026-11-04; tidy item 21a):** since TASK-14712 a departed manager stops counting as an approver the day after their last working day, while the 5-day grace keeps them switched on, and their reports' months go to the next manager up. This row's cross-organisation roll-up (`HrFollowUpApprovalReadRepository.cs:410-436`) and the per-organisation card (`ApprovalPeriodRepository.cs:1237`) still count any open PRIMARY reporting line as cover. So from day 1 to day 5 such an employee reads as covered by the departed manager, whether or not anyone above can approve. Not fixed in S147: the roll-up promises to equal the card (`HrFollowUpApprovalReadRepository.cs:398-409`), so both reads must change together, and a stand-in appointed before the manager left still covers (owner Q-B = (c)), so "covered" needs a stated rule. An S148 stage-0 input (ROADMAP § 1). **S148 note (O-6, 2026-11-25; TASK-14806 `5c76266f` with fix-up `38b800f6`, -T `ae3968a0` and `fee20add`, merged `81705338`; CI-verified at CI-W1, run 43011040973: the five `OrphanCoverageTests`, AC-21a-a … -d and the shape-F fact):** the card and the roll-up now share one rule, `ApproverCoverage.ClassifyAsync` (`ApproverCoverage.cs`; called at `ApprovalPeriodRepository.cs:1233` and `HrFollowUpApprovalReadRepository.cs:786`), so they agree by construction. An employee is **covered** when the approval walk names a designated approver for that day (`ReportingLineRepository.ResolveDesignatedApproverAsync`, called as it is): it skips a manager who has left from the day after their last day, keeps a stand-in appointed before the manager left, honours an acting line and climbs the chain, so the S147 gap above (a departed manager counting as cover from day 1 to day 5) is closed. The wording is "a designated approver is named", not "someone can approve": the approve routes also require a leader role in the same organisation, and a unit leader may approve where the walk names nobody (TASK-14806 report). An uncovered person is a **root**, kept off the list, only when nobody is named, they hold no open PRIMARY line of their own and someone in the read reports to them (ADR-027 D9's root that also has a report; the fourth reading, adjudication item 2a, which moves shape F's middle manager onto the list); every other uncovered person is an **orphan**. R-19's `(unproven)` NOTE is disposed: reading (i) ("someone's approver" = another person in the read reports to them) was settled against (ii) by AC-21a-d green at CI-W1, then narrowed by the fourth reading; lines from people outside the read do not count (the code's choice, `ApproverCoverage.cs:52-53`; no fact discriminates it). No F-row: the roster card's S106 cost guard stayed within 5 commands at CI-W1; an HR scope over several organisations costs three prefetch reads per organisation (QUAL-BF-002). The row stays NOT READY: whether an orphan is tolerable is still unruled. |
| **HRP-014** | **Expired stand-in (vikar) / expired role assignment — no cover** | (a) `manager_vikar.until_date` passes → `DelegationExpiryService` closes it every 5 min, emits `ManagerVikarEnded` (SYSTEM actor) + audit (`DelegationExpiryService.cs:72-168`) — **nobody is told**; (b) `role_assignments.expires_at` is **written at grant** (`POST /api/admin/roles/grant`, `AdminEndpoints.cs:2866`; INSERT `:2960-2970`) and manually revocable (`POST /api/admin/roles/revoke`, `:3049`); when the date passes the row silently stops granting authority at the next check (`RoleAssignmentRepository.cs:24`, `DesignatedApproverAuthorizer.cs:557`, `IAuthorityFactsSource.cs:130`, `ReportingLineEndpoints.cs:2682`) — **no automatic closer, event, audit row or list for the expiry transition** [Codex, Reviewer] | (a) self-service: the delegating leader (`LeaderOrAbove`, `ReportingLineEndpoints.cs:1721, 2006`); admin-on-behalf `HROrAbove` (`:2191, 2424, 2573`) · (b) **nobody named** | the expiry date IS a deadline, but nothing acts when it passes; **NONE** for "someone must re-cover" | **reactive only**: `GET /api/reporting-lines/delegate` self-only (`:1647-1721`); admin GET per manager (`:2155`); `DelegationPage` shows the leader's OWN delegation (`App.tsx:89`); no org-wide "who has no acting cover"; the orphan card does not fire (the structural approver still exists, they are just away) | (a) **expiry computed and acted on** (the close), no notice; (b) none | revoke / re-delegate write audit rows. **S147 (owner Q-B = (c), 2026-10-28; TASK-14712):** a departed manager's stand-in keeps signing until its end date, and HR revokes it (`DELETE /api/admin/reporting-lines/{managerId}/vikar`) or reassigns the team with `/remove`, which closes it. Nothing ends it when the manager leaves: neither the manager's last day nor the day-6 switch-off. A stand-in who has herself left grants nothing; the month goes back to the manager she covered, or further up if that manager has left too (ADR-040 amendment 2026-11-03) | **silent state** | **NOT READY** — missing: is an uncovered approver a condition HR must fix, and by when; and who acts when an HR/Admin ROLE assignment lapses (an org losing its only HR) | an "uncovered approvers" tile; (b) needs its own row once a role is named |
| **HRP-015** | **Undated employee / profile without a covering agreement row** | an `employee_profiles` row exists with no `user_agreement_codes` row covering the date → the EMPLOYEE gets 422 `employment_profile_missing` when registering a pro-rated absence (`SkemaEndpoints.cs:1288-1292`); other consumers fail closed or soft (`BalanceEndpoints.cs:139, 754`, `DailyNormCalculator.cs:210`, `ComplianceEndpoints.cs:114`, `PeriodCalculationService.cs:458`) [Orch] | HR / Admin fix it through the profile / agreement-code surfaces — but the 422 goes to the employee and **no census or report lists the gap** [Orch] | **NONE stated** — the consequence (the employee is blocked) makes urgency obvious, but no rule states it | **nothing** | none | n/a (fail-closed; nothing written). **Since S148 (2026-11-25), for a closed profile:** the edit drawer's "Opret ny profil" re-creates it (QUAL-268, CI-verified at CI-W6), audited like any profile change, with the worklist hand-off | **fail-loud dead-end** (blocks the employee, HR is never told) | **NOT READY** — missing: whether, and by when, a registration-blocking data gap must be fixed (no rule states it) | a data-integrity tile ("employees who cannot register") |
| **HRP-022** | **Approved month awaiting payroll export** *(added by the cycle-1 Reviewer; outside all three sweep universes)* | a period reaches APPROVED; it reaches payroll only when a person calls `POST /api/payroll/calculate-and-export` per employee and month (Payroll `Program.cs:248`, `LocalAdminOrAbove` `:388`); no hosted service exports (`Program.cs:29, :51` — `OutboxPublisher` + the staging-only `SettlementExportEmitter`) | **Local Admin** (code); SYSTEM_TARGET §H:178 "approved by a leader before payroll export" states the sequence, not the exporter | **NONE stated** — SYSTEM_TARGET §G:167 lists "cutoff dates" as operational configuration; none exists in code | **nothing for HR/Admin**: no frontend caller of any `api/payroll` route (grep excluding generated types: 0) [Orch]; no read anywhere lists APPROVED periods lacking a `payroll_export_records` row — the Backend's reads of that table are the leader's team-overview per-employee `payrollExported` flag (`ApprovalEndpoints.cs:986-1000`, used to hide the reopen button), the reopen guard (`:1628`), and the worklist repository's baseline lookups (`HrBackdateWorklistRepository.cs:514, 611`) [Orch, Reviewer, Codex] | none | the export writes the lock record + `PayrollExportGenerated` + audit (ADR-034 D2); a failed downstream delivery leaves a `failed` outbox envelope "for ops" (O-rows) | **silent state** | **READY** (owner ruling 2026-09-08: the export cutoff = the manager deadline, month-end + 5, provisional) | an "approved, not exported" tile — a NEW read (ADR-034 D4 permits the read-only cross-context lookup) |
| **HRP-024** *(added S145, 2026-10-20; retires with F1 in S148 stage 1, ADR-043: no month waits for the previous one once the norm is monthly)* | **Approve the previous month first** (months in order; R5(b), R16) | the calculating routes (`/api/payroll/recalculate`, `/api/payroll/calculate-and-export`) answer **409** `{ "kind": "payroll-prior-month-not-approved", "periodStart", "periodEnd" }`, naming the previous month's pay period. It fires when the month's first Monday–Sunday week holds EMPLOYED days of the previous month (M−1), whose hours this month settles (Q3 = F1), and M−1 is not APPROVED; EMPLOYEE_APPROVED is not enough (`PriorMonthNotApprovedException.cs:3-23`; host mapping `Payroll/Program.cs:450-455, :549-557, :718, :891` (re-pointed 2026-10-29; was `:743-748`)). **The R16 case:** a month exported through the raw `/export` or `/export-period` routes bypasses approval and has no APPROVED row, so it does not satisfy the check; the next month answers the 409 until M−1 is approved after the fact, or until the next month also goes through the raw route. *(S147: the raw routes are retired (SEC-054; TASK-14716, merged `169e9980`), so only the first way remains, and the case arises only from a month the raw routes recorded before S147.)* A first month, a hire, and any month whose opening week holds no EMPLOYED day of M−1 need no prior approval | **M−1's approver**: the employee's designated approver, through `POST /api/approval/{periodId}/approve` (`LeaderOrAbove`, `ApprovalEndpoints.cs:199, :437`). The payroll operator who meets the 409 (Global Admin for `/recalculate`, Local Admin or above for `/calculate-and-export`) is usually not that person | **inherited from HRP-012**: M−1's own `manager_deadline` (month-end + 5, ratified as provisional by the owner, 2026-09-08); the 409 adds no deadline of its own | **only the 409 body, to the payroll operator**; nothing tells M−1's approver. M−1 shows on the approver's pending list (HRP-012's surfaces) only while it has a SUBMITTED or EMPLOYEE_APPROVED period row; a raw-exported month may have none | none: the 409 is raised per request and stored nowhere | M−1's approver approves M−1 (the standard approval command, with its outbox event and audit row); the operator then retries. The refused request calculates, writes and exports nothing (`PriorMonthNotApprovedException.cs:34-38`). *Corrected 2026-11-25:* that holds for the admission refusal only; when the export transaction's re-check refuses, the month's calculation manifest is already written and stays (`Payroll/Program.cs:560-569`), while the 409 body still says "Nothing was calculated, written or exported" (`PriorMonthNotApprovedException.cs:35-39`; below the QUAL floor, S148 C-1). The export route rechecks M−1 under its row lock, so a concurrent reopen of M−1 cannot slip past (TASK-14512 Do 7); the correction route does not (QUAL-201) | **fail-loud dead-end** (the refusal reaches the operator, not the approver who must act) | **READY by inheritance**: the role and the deadline are HRP-012's (owner ruling 2026-09-08); the R16 case adds no new fact | a hint on the approver's pending list that the next month's payroll waits on this approval (a NEW read); none built |

### Overtime and flex (ADR-043; designed S147, built from S148 — none of it is live)

*In plain words.* ADR-043 (ACCEPTED 2026-10-29) creates new things HR, or an approver, must do by hand. They are registered here as they are designed, so S148 builds each one with an owner and a place it shows up, rather than as a silent state. **None exists in code yet:** every "Surfacing today" cell reads *not built*, and each row names the S148 stage that builds it. The leader's decision on marked hours is listed with the B-rows; HRP-021, the overtime deadline, stays a gap row and is now decision-ready in design; the AC merarbejde claims (ADR-043 D5) get their row when S148 stage 3 designs them.

| Id | Process | Trigger | Accountable role | Deadline + source | Surfacing today | Aging | Resolution + audit | Class | Ready? | Inc-4 |
|----|---------|---------|------------------|-------------------|-----------------|-------|--------------------|-------|--------|-------|
| **HRP-025** *(designed S147, 2026-10-29; built S148, 2026-11-24)* | **Record a person's overtime regime** (ADR-043 D4; owner F-8 = (b)) | a hire, or a change that moves a person across a regime boundary: HK pay crossing the pay ceiling (441,037 kr. a year at the 31 March 2012 level) or a special post, a PROSA pay-group change (1–2 ↔ 3–4), an AC category change. StatsTid holds no pay, so it cannot detect the trigger | HR | **NONE stated** by any source; the value must be right before a month that depends on it is calculated | the HR-facts section of the edit-person drawer (S148 TASK-14837): the regime is dated and audited (TASK-14836) and offered only from the values the person's agreement allows on the chosen date; a missing regime shows as "Mangler – ikke registreret". Every AC person `init.sql` seeds starts missing | none designed | a dated, audited attribute on the employee (HK: overtime or exempt; PROSA: overtime or merarbejde; AC: CONTRACTUAL / DISCRETIONARY / NONE, provisional), resolved as of each day (ADR-040) and frozen into the month's manifest; seeded from position, and for AC from ADR-024's per-category rows | built S148: a dated, audited editor; no deadline, list or reminder (none is sourced) | **NOT READY**: no deadline source, and the trigger happens in the payroll system | the HR editor |
| **HRP-026** *(designed S147, 2026-10-29; built S148, 2026-11-24)* | **Record whether a person is on the flex scheme** (ADR-043 D2; owner F-5 = D-8a (b)) | a hire, or a change of position or local agreement that puts a person on or off flex (sampled local agreements leave out e.g. special and chief consultants, managers, flex-job staff) | HR | **NONE stated** | the same drawer section (S148 TASK-14837), dated and audited (TASK-14836); every person `init.sql` seeds, and every demo person the demo generator creates (S148 TASK-14839), starts on the flex scheme (R-17; QUAL-BF-010) until HR records an exception | none designed | a dated, audited yes/no per person, seeded from position and resolved as of each day; someone off the scheme keeps no flex balance, and no settlement or forfeiture runs for them | built S148: a dated, audited editor; no deadline, list or reminder (none is sourced) | **NOT READY**: no deadline source | the same HR editor as HRP-025 |
| **HRP-027** *(designed S147, 2026-10-29)* | **A leaver's flex balance and owed overtime time off** (ADR-043 D6 R-4; D8 D-5.P9), beside HRP-011 | an employee leaves with a flex balance other than 0, or with overtime time off still owed | HR for the leaver's final month (OQ-2), as HRP-011 | **the leaving month**; its cutoff is HRP-011's manager deadline, month-end + 5 (owner ruling 2026-09-08, provisional) | *not built* (S148 stage 1 for flex; stage 2 for owed time off) | none designed | the leaving action settles flex as a dated, recorded movement in the leaving month, never silently: by default a positive balance not taken during notice is forfeited and shown, and a negative one is recorded and shown to HR, not deducted (a pay deduction is a local option; ADR-043 provisional item 8). Owed overtime time off is paid in the leaving month (a labelled default; research R-C) | designed workflow (not built) | **READY by inheritance** from HRP-011 (role and deadline known) | the termination checklist (HRP-011's input) gains "flex settled; owed time off paid" |
| **HRP-028** *(designed S147, 2026-10-29)* | **Enter an opening flex balance** (ADR-043 D6 R-5; QUAL-225) | a new employee brings a flex balance from another state employer, or a month whose flex was not tracked needs an opening | HR | **NONE stated** | *not built*; S148's refinement schedules it (stage 1 or later) | none designed | HR enters the balance at the ledger start with a reason; an event and an audit row | designed workflow (not built) | **NOT READY**: no deadline source | an HR action on the employee's flex view |
| **HRP-029** *(designed S147, 2026-10-29)* | **Grant a flex cap exception** (ADR-043 D6, R-2 amendment (v)) | an employee's flex is above the institution's cap, and the default (forfeit, recorded) should not apply | someone with approval authority over that person (the month approver, a stand-in, or HR), never on their own balance (403) | **NONE stated**; in effect before the month is calculated, since the calculation otherwise records the default forfeiture (an inference, not a source) | *not built* (S148 stage 1, with forfeiture) | none designed | a dated record for one person, with its decider and an audit row; the month's calculation records either the forfeiture or the exception | designed workflow (not built) | **NOT READY**: no deadline source | the forfeiture line on the employee's and HR's flex view |
| **HRP-030** *(designed and built S150, 2026-12-07; TASK-15044)* | **Correct a paid month whose flex-scheme membership changed afterwards** (ADR-043 D2; C3-R1; ADR-034's D4 note of 2026-12-07) | HR records a membership change (HRP-026) that reaches a month already sent to payroll, so that month's recorded membership no longer matches the history: e.g. "off from 1 March" saved after February was paid | HR records the change; the correction itself is `/recalculate`, GlobalAdmin only (ADR-034 Consequences; as HRP-003) | **NONE stated**; in effect before the next month is calculated, because payroll refuses every later month of that person until the named month is corrected (an inference, not a source) | **built:** the membership write lists every exported month from the day before the earliest changed day on HR's worklist (`HR_FACTS_CHANGE`, S148/S150); the next calculation or correction of any later month answers 409 `payroll-prior-month-stale` naming the earliest stale month as `yyyy-MM`, with a fixed sentence and no figures | none designed; the person's later months simply wait | recalculate the named month: the correction rewrites its recorded membership and flex outcome (an event and an audit row, as every correction); the next attempt names the next stale month, if any, until the chain is clean. A month with no employed day is never named; its successor is. An employment-date correction or a regime-only edit names nothing. A leaver's final month is never named, because no later month is calculated after it: nothing chains from it, and a membership change inside it reaches HR through the worklist row alone (R-5a-141 item 2) | built (S150): a refusal plus a worklist row; no deadline or reminder | **NOT READY**: no deadline source; the correction route is GlobalAdmin-only while HR makes the change (as HRP-003) | the worklist row's instruction card (HRP-003's) gains "recalculate the earliest listed month first, then each later one" |

## Gap rows — outside the strict definition, kept so they are not lost (4)

| Id | What | Evidence | Why outside | Disposition |
|----|------|----------|-------------|-------------|
| **HRP-019** | **Compliance violations (DAILY_REST, WEEKLY_REST, MAX_DAILY_HOURS, WEEKLY_MAX_HOURS)** are pure results recomputed on every read and never persisted; a VIOLATION has no owner and no escalation path if the leader never expands the row | `RestPeriodRule.cs:52-88`; `ComplianceEndpoints.cs:41-247`; shown on `SkemaPage.tsx:238, 993-994` (employee) and `TeamOversigt.tsx:155-179` (leader); no compliance table in `init.sql` | no persisted state, no accountable HR/admin role | **NOT READY** — Phase B: who is accountable for an open working-time violation (the employer's statutory duty needs an institutional owner); a persisted "open violation" fact is the prerequisite for any tile |
| **HRP-020** | **Compensatory rest (EU-WTD) is a dead feature**: table (`init.sql:1452-1466`), repository (`CompensatoryRestRepository.cs:16-77`), GET (`ComplianceEndpoints.cs:269`) and FE hook exist, but `CreateAsync` / `GrantAsync` have **zero callers** (only the DI registration at `ComplianceEndpoints.cs:252`); the GET always returns empty; the hook is referenced only from a test | [Orch, Reviewer] | not a process today | → **QUAL row at S139 close** (misleading surface); Increment 4 decides: wire it to `RestPeriodRule` or remove it |
| **HRP-021** | **Overtime time off due within 3 months, else paid** (HK and PROSA § 10; § 14 weekend compensation by the end of the following norm period) — **no code counterpart yet**: no expiry field in `OvertimeBalanceRepository.cs`, `CompensationModel.cs`, `OvertimeBalance.cs`, and the yearly balance is never fed | `docs/references/danish-agreements.md:108`; ADR-043 D8 (D-5.P4, D-5.P7) | was: the accountable party is not named in the agreement text. **S147 (2026-10-29), ADR-043 D8, decided in design:** *trigger* an earning's deadline approaching or passed; *accountable* the employee's month approver (the employer arranges time off, PAV 19.2.7.1); *surfacing* a leaders' "time off due" list and the employee's account screen, each earning with its deadline; *resolution* time off granted, pay by default at the deadline, a postponement both parties sign, or a saved-days election, each audited; the default pay is computed in the month's calculation and shown on the payslip, never silently. Still outside the strict definition until built, because the resolver is the approver, not HR | **DECISION-READY in design** (deadline: § 10, 3 months from the end of the month worked; accountable: the month approver). Built in S148 stage 2 with the overtime account; re-read then, and moved to the main table if the built shape leaves an HR step |
| **HRP-023** | **Pre-go-live manual settlement** *(added by the cycle-1 Reviewer)* — by spec, every ferieår whose boundary closed before the settlement go-live date is settled by a "manual operator-recorded process"; the close service is DORMANT when `Settlement:GoLiveDate` is unconfigured; **no endpoint records a manual settlement** (the only settlement writes are resolve / reverse / reconcile / transfer-agreement) | SYSTEM_TARGET:365; ADR-033 D3 clarification (ADR-033:30); `SettlementCloseService.cs:49-58`; `VacationSettlementEndpoints.cs:344, 347, 357, 1060, 1143`; `SettlementReversalEndpoints.cs:91` | spec-only | **NOT READY** — owner: is this owed at all before go-live, and by whom |

## Ruled OUT or relocated by review (with the alternative reading recorded)

- **HRP-004 — window-edit strand refusal (ADR-040 D3)**: HR narrows an employment window while registrations sit
  outside it → synchronous 409 naming the affected months (`EmploymentDateEndpoints.cs:594-609, 798-827`; the query
  is `EmploymentWindowStrandCheck.QueryStrandedMonthsAsync`). Nothing persists, nothing ages → **not a hand-off**.
  Alternative reading: if HR cannot correct the stranded registrations itself, it becomes one. Increment-4 input:
  the termination screen shows the affected months, not a raw 409.
- **HRP-016 — admin-create "hired today" default (S137)**: an omitted hire date defaults to today, audited with
  `employmentStartDateDefaulted` (`POST /api/admin/users`, `AdminEndpoints.cs:833`; flag `:941`, recorded `:991-1002`)
  → **not a hand-off** (immediate, audited default; a later correction routes through HRP-001). Increment-4 input:
  the create form pre-fills an editable hire date (the S137 owed item).
- **HRP-017 — config DRAFT → ACTIVE promotion**: a DRAFT is its author's own work in progress — `GlobalAdminOnly`
  at every step (`AgreementConfigEndpoints.cs:43, 73, 89, 172, 306, 425, 596, 707`; POST `:98`, clone `:179`,
  publish `:435`), listed by `GET /api/agreement-configs?status=DRAFT` and shown in `AgreementConfigList.tsx`
  (`App.tsx:122-124`), publish atomically archives the prior ACTIVE with outbox + audit for both legs
  (`:513-596`). **Ruled OUT as same-actor WIP** (Codex BLOCKER 1) — and kept here as **the pattern to copy**:
  one role, a list, a UI, an audited state flip. The sibling config surfaces share the shape (schema walk: OUT).
- **HRP-018 — overtime pre-approval**: the resolver is the **leader** — request `OvertimeEndpoints.cs:147-240`,
  list `:300-355`, approve `:359-435`, reject `:439-508`, all `LeaderOrAbove` → **B-row** (Codex BLOCKER 2). The
  finding stands as a UX/QUAL defect: a finished, unit-tested worklist page (`OvertimePreApprovalManagement.tsx:1-167`,
  PENDING / APPROVED / REJECTED tabs, Godkend / Afvis actions) has **no route in `App.tsx`, no sidebar link, and never
  had one** (`git log -S OvertimePreApprovalManagement -- frontend/src/App.tsx`: empty) → QUAL row at close;
  Increment-4 input: route it under its intended tier.
  **S147 (2026-10-29), ADR-043 D3:** the record this page manages, an hours budget for a period that names no hours,
  changes shape in S148 stage 2 (orders and roster spans naming a date and a clock span; employee marks decided in
  month approval), with a reseed, so routing the page as built is moot. Its successor on the leader side is the
  decision step on marked hours inside month approval (B-rows, below); whether the order record's leader screen
  reuses this page is S148's. HRP-018 stays relocated as a B-row.
- **HRP-008 — termination payout request stuck OPEN** → **O-row** (Codex): the Payroll host promotes
  `OPEN → LINE_STAGED` when it consumes the settlement event (`SettlementExportEmitter.cs:597-598`,
  `SettlementInboxLineRepository.cs:287-290`) [Orch]; a failed consumption lands in the settlement inbox
  `RETRY_PENDING` / `DEAD_LETTER`, which no endpoint exposes — the Payroll host serves only `/health` + five POSTs
  (`Program.cs:166-480`) [Reviewer]. Ops, not HR.
- `ReportingLineEndpoints.cs:1360-1368` "transferred to a different styrelse … resolve it manually first, then
  retry" — the batch rolls back atomically and the same operator retries; nothing persists. OUT despite the word
  "manually" (both lenses concur).
- The ~180 other 409/422 sites — CORRECTED-REQUEST shapes (version conflicts, body-shape 422s, wrong-state 409s,
  "already exists / resolved / reconciled", the settlement "stand down" 409 at `VacationSettlementEndpoints.cs:1269-1277`).
- `ConfigEndpoints.cs:191-195` — local-agreement-profile activations are "today onwards only" (ADR-017 D2); admins
  are told to use external calendar reminders. A design choice to remember when the aging model is designed.

### B-rows — the designed §H flow, listed once, not analysed

Employee registers (`TimeEndpoints.cs:24`, Skema saves) → submits (`ApprovalEndpoints.cs:159`, `employee-approve
:1411`) → leader approves / rejects / reopens (`:199, :421, :1478`; `TeamOversigt.tsx`); **overtime pre-approval**
request / list / approve / reject / compensate (`OvertimeEndpoints.cs:147, 300, 359, 439, 512` — `LeaderOrAbove`;
see HRP-018 above for the unrouted page); the leader's own vikariering self-service (`DelegationPage.tsx`);
`PeriodSubmitted / Approved / Rejected / EmployeeApproved / Reopened` events; `approval_periods.status` DRAFT →
SUBMITTED → APPROVED / REJECTED (`ApprovalPeriodRepository.cs`, the status writers); `compensatory_rest.status`
PENDING → GRANTED (`CompensatoryRestRepository.cs:71` — dead, HRP-020).

**Added S147 (2026-10-29), ADR-043 D3; built in S148 stage 2.** The leader's **decision on marked hours**: accept or
reject the hours an employee marks in Skema as ordered or necessary, inside month approval in Teamoversigt, before the
month is approved (the month cannot be approved while a mark is undecided); and the leader's **order or roster span**,
recorded beforehand. Decided by whoever holds the month's approval authority, never on their own hours and never on a
mark they raised. A B-row by this register's rule (a leader step inside the §H flow): an undecided mark keeps the month
unapproved, so a late decision surfaces as HRP-012's month past its deadline. This is the listing ADR-043's
Consequences call "the leader's decision step on marked hours (D3)".

### O-rows — ops-facing dead-ends with no HR role (listed once)

- **Outbox quarantine** — after 10 failed publish attempts or a correlation mismatch a row is excluded from
  `ReadBatchAsync` forever and the log says "manual reconcile required" (`OutboxPublisher.cs:64, 131, 209-227,
  290-317, 445-484`); the "ops-dashboard query" its own comment promises (`:59-61`) does not exist.
- **Failed ordinary payroll delivery** — the export RECORD (the lock) is committed regardless; a failed downstream
  POST leaves a `failed` `outbox_messages` envelope "for ops", not an unlocked month (`PayrollExportService.cs:232-243`).
  No surface. [Codex]
- **Settlement export inbox dead-letter** (Payroll host) — `RETRY_PENDING` / `DEAD_LETTER` in
  `SettlementExportEmitter.cs` / `SettlementInboxLineRepository.cs`; no endpoint exposes it. Includes HRP-008.
- **External host delivery dead-letter** — `DeliveryTracker.cs:52` `MarkDeadLetterAsync`, driven by
  `EventConsumerService.cs`; the host exposes only `/health` + `POST /api/external/send` (`Program.cs:45, 54`). [Reviewer]
- **Orchestrator failed task** — `Status = "failed"` + `ErrorMessage` persisted (`OrchestratorControlLoop.cs:85-98,
  241-267`) with a status index built for a list query (`init.sql:121`), but the service exposes only `POST /execute`
  and `GET /tasks/{id}` (`Program.cs:48, 79`) — discoverable only by GUID. The service is the repo's own build tooling
  as much as product.

## Cross-cutting analysis

### Counts (recomputed from the rows after cycle 2; HRP-005b counted as the row it is)

| | Rows |
|--|------|
| **HR / admin hand-offs (IN)** | **15**: HRP-001, 002, 003, 005, 005b, 006, 007, 009, 010, 011, 012, 013, 014, 015, 022 |
| designed workflow | HRP-012 (mislabelled tile), HRP-013 — **2** |
| API-only list | HRP-001, 002, 006 — **3** |
| silent state | HRP-005, 005b, 007, 010 (write-only), 011, 014, 022 — **7** |
| fail-loud dead-end | HRP-003, 009, 015 — **3** |
| **Surfacing** | embedded tile 2 (012, 013) · API list 3 (001, 002, 006) · API write-only 1 (010) · nothing / reactive / log-only 9 (003, 005, 005b, 007, 009, 011, 014, 015, 022) |
| **Aging** | 0 compute escalation · 1 computes expiry and acts on it, telling nobody (HRP-014a) |
| **Decision-ready** | at review time **1** (HRP-010); **after the 2026-09-08 ruling 4** (HRP-010, 011, 012, 022) · **NOT READY 11** — all eleven lack a stated deadline source; HRP-014(b) additionally lacks a named role |
| Gap rows (outside the strict rule) | 4: HRP-019, 020, 021, 023 |
| Ruled not a hand-off / relocated | 5: HRP-004, 016 (not a hand-off) · HRP-017 (same-actor WIP) · HRP-018 (B-row) · HRP-008 (O-row) |

### The refinement claim, adjudicated

"HR has admin pages but no follow-up or worklist surface at all; the S138 worklist exists only as an API and
a TypeScript type." **Confirmed** for the worklist (`api-types.ts` + one type-contract test are the only frontend
hits) and **extended** to the entire ADR-033 settlement family (payout-pending, reconcile, transfer agreements,
PENDING_REVIEW resolve, termination payout request: zero frontend callers — ADR-033:148 says so itself) and to the
payroll export trigger (HRP-022). **Nuanced**: the organisation page embeds two live open-item surfaces (the period
tiles and the missing-approver card) — a different mechanism (count + filter inside an org browser) that covers
none of the settlement, correction or export items. **Worse than claimed** in one place: the overtime pre-approval
worklist page exists, is tested, and is unreachable (a leader tool — HRP-018).

### Three shapes for Increment 4, with what each gives up

1. **One HR to-do surface** — a single table of open items across processes. Gains: one place to look, one
   answer to "is anything open?". Gives up: the processes have DIFFERENT resolution verbs (recalculate / dismiss ·
   forfeit / defer / waive · reconcile · send · export · assign · record agreement), so one table either flattens
   them into "go there" links or grows a verb per row type. (Context ownership is NOT the obstacle: ADR-034 D4
   permits the Backend a read-only cross-context read of `payroll_export_records`, which it already performs at
   `ApprovalEndpoints.cs:986-1000`, `:1628` and in the worklist repository — corrected after the cycle-1 Reviewer.)
2. **Per-process lists** — each process gets its own page. Gains: no new concept; each page speaks its process's
   language; the settlement family already has most APIs. Gives up: seven or more pages HR must open daily, and
   no view answers "is anything open at all?" — the failure mode this register documents (recorded, never
   escalated) is reproduced one page at a time.
3. **Hybrid — one landing tile per process, per-process detail behind it.** An HR "Opfølgning" landing page with
   one tile per process showing the open count and the age of the oldest item — **an age FACT (days since
   `created_at`), not an aging RULE; no colour or threshold is implied for rows without a ruled deadline** — each
   tile opening that process's list with its own verbs. Gains: the one-glance answer AND the right verbs; each tile
   needs only a count + oldest-age read per process. Gives up: a new page and a small read model per process;
   aging rules are ruled per tile, only where a deadline exists (OQ-2 (b)).

**Recommendation: shape 3.** The organisation page's tiles are already a working proto-version of it; the
processes differ in VERB too much for shape 1; shape 2 reproduces the failure mode. No proposal introduces an
automatic downstream action: no auto-recalculation (ADR-013), no auto-forfeit (ADR-033 D10) — both lenses
verified this.

### Aging / escalation — proposed for the DECISION-READY row only (OQ-2 (b))

| Row | Proposal | Owner ruling needed |
|-----|----------|---------------------|
| **HRP-010 §21 transfer agreement** | from 1 November list employees with an untaken 5th week and no recorded agreement; the tile shows the count and days to 31 December; after 31 December the item lapses by law into §24 payout (HRP-006) — the existing automated close, no new action; a GET/list for recorded agreements is added so HR can see what was recorded. **Caveat (cycle-2 Reviewer):** before the 31 December close the system has no exact §21 residual, only an accrual-side projection (the S65 research records this owner-ratified caveat, `docs/references/ferie-transfer-timing-research.md:9`; the exact partition is computed only at settlement, `VacationCarryoverExecuted`, ADR-033:42). The candidate set would therefore come from the beyond-cap projection at `BalanceEndpoints.cs:1162-1167` (the "Til udløb" figure) and can list an employee the close later clears | confirm 1 November as the reminder start; **accept a projection-based candidate list** (approximate before the close, authoritative after) |

### The missing fact per NOT-READY row — and what settling it would make possible

_Information for the owner, not proposals: no aging rule, threshold or escalation step is proposed for these rows
(OQ-2 (b)). Missing-FACT rulings are welcome at close; a row whose fact is ruled becomes READY and gets its proposal
in a later cycle._

| Row | Missing fact | What a ruling would make possible |
|-----|--------------|-----------------------------------|
| HRP-001 / 002 / 003 | by when a correction reaching an exported month must be recalculated (institutional); whether a settled year may stay stale across a ferieår boundary | a computable age and a truthful "overdue" count for worklist rows |
| HRP-005 / 005b | how long a PENDING_REVIEW settlement or a refused termination may sit (the §34 lapse date as the outer bound — confirm) | a "pending settlement reviews" list that can show days remaining |
| HRP-006 | the SLS reconciliation window (payroll calendar) | an "overdue" count on payout-pending rows |
| HRP-007 | the §26 payment deadline as a date rule (Ferieloven §26) | a "settled terminations awaiting request" list that can show days remaining |
| HRP-009 | when a reversed year must be re-settled | a row HRP-002 can show, with an age |
| HRP-011 / 012 / 022 — **RULED 2026-09-08 → READY** | **the institutional payroll cutoff** — one ruling answers three rows: ratify or replace the month-end + 2 / + 5 defaults (`SkemaEndpoints.cs:524-525`) and state the export cutoff SYSTEM_TARGET §G:167 promises | the "efter frist" tile computing truthfully from the stored deadlines; "approved, not exported" and "leaver month not sent" counts that can be called overdue |
| HRP-013 | whether an orphan employee is tolerable at all | the orphan card inheriting HRP-012's deadline |
| HRP-014 | is an uncovered approver a condition HR must fix, and by when; who acts when an HR/Admin role assignment itself lapses | an "uncovered approvers" tile; a role-assignment expiry row with an owner |
| HRP-015 | whether, and by when, a registration-blocking data gap must be fixed | a data-integrity census tile |
| HRP-019 / 021 / 023 | see the gap rows — Phase B / owner |  |

## What S140 BUILT — read this before treating any "Surfacing today" cell above as current

The rows above describe the system **as analysed in S139**, when almost nothing was visible. **S140 built the surface**, so those
"Surfacing today" cells are now historical for the rows listed here. The analysis is kept verbatim rather than rewritten in place,
because the point of the register is to make the *gap* comparable across processes; this section records what closed.

**The surface:** nine new read operations on eight new paths, behind `/admin/opfoelgning` ("Opfølgning"), Local-HR tier, one tile per process (open count + age of the oldest item),
each process's list behind its tile — the owner's **shape 3**, ruled 2026-09-08.

| Row | Was | Now (S140) |
|-----|-----|------------|
| **HRP-001 / 002** backdate worklist | API only — no route, page or hook; just a generated type | **A screen.** Row kind, period, triggers, provenance; Resolve with reason under an admin-strict `If-Match`. The two "since" fields are worded as *has this moved*, never as an age (PAT-026), because the row genuinely carries none. The SETTLED_YEAR row shows the reversal route as text |
| **HRP-003** manual recalculation | nothing beyond the worklist row | **A Global-Admin-only instruction card** naming the process, the row identity and the Payroll-host endpoint with its gate, pointing at the request contract the operator assembles. It renders **no payload** and makes **no network call** — the browser cannot reach the Payroll host, and a fabricated request would mislead the only role permitted to act. Replaced by a blocked notice when the row carries `recalcBlockedBy` |
| **HRP-005** flagged settlement reviews | **nothing** — no org-wide list existed at all | **A list**, `PENDING_REVIEW` rows plus (HRP-005b) the refused-termination flags that write **no row at all** and were previously unfindable, read from the event stream with the publisher lag disclosed in the response |
| **HRP-007** §26 requests outstanding | **nothing** — the file had exactly one route, the POST | **A list**, excluding what HR cannot act on: reversed settlements, waived claims, zero-day terminations |
| **HRP-010** §21 fifth week | **write-only** — POST and PUT with no reader anywhere | **A read of what was recorded**, plus the "still needs an agreement" list for the ferieår whose deadline is *this* 31 December, with days remaining, gated to open 1 November, and a `cannotCompute` count so one employee's missing dated history cannot empty the tile |
| **HRP-011** leaver's final month | nothing proactive | **A list** — the month containing a passed end date, missing or not approved, aged from that month's manager deadline |
| **HRP-012** past deadline | an **embedded tile whose label overclaimed**: "efter frist" counted every pending month | **Employee-late and approver-late counted separately** from the stored deadlines, with NULL deadlines computed from the ratified defaults and flagged `computed` rather than read as on-time; the roster read gains the past-deadline subset so the tile's label becomes true (QUAL-163 FIXED) |
| **HRP-013 / 014a** uncovered approvers | per-organisation card only; expired stand-ins told nobody | **A cross-organisation roll-up** plus delegations the expiry sweep closed in the last 30 days, distinguished from manual closes by the event's `endReason` (the table has no end-reason column), with `approverHasActiveCover` so a re-covered approver is not miscounted |
| **HRP-015** cannot register | **nothing** — the employee got a 422 and HR was never told | **A list** of employees employed today whose profile has no covering agreement-code row |
| **HRP-016** hire date | server-side silent default | **Pre-filled and editable at create**, so a backdated hire is a seen choice |
| **HRP-018** overtime page | finished, tested, **routed nowhere** | **Routed** under the leader tier (QUAL-162 FIXED) |
| **HRP-022** approved, not exported | **nothing** — no read listed it | **A list**, via the read-only cross-context lookup ADR-034 D4 permits, aged from the ratified export cutoff |

**Deliberately NOT built (owner ruling OQ-4, 2026-09-08 — the date the ruling was given; corrected from an earlier 09-09 typo): the four write forms.** Reconcile payout, resolve a flagged settlement,
record a §21 agreement, and settlement reversal all remain API-only; their lists say so instead of offering a form. Two of the four
are domain-heavy (the settlement resolve carries the §34-versus-§22 residual partition; the §21 record feeds a carryover write), and
they were never in the reviewed refinement — the plan review caught them being smuggled in as "the process's existing action" when
no such frontend existed. They are named S141 items.

**Still NOT READY, unchanged:** the eleven rows whose missing fact is a *deadline nobody has ruled* are still missing it. Building a
list does not make a process decision-ready — HRP-005, 007, 013, 014, 015 now have a surface and still have no stated "by when".
Four rows are decision-ready (010, 011, 012, 022), exactly as after the owner's 2026-09-08 cutoff ruling.

**New findings from building it:** QUAL-164 (a stand-in's start date reported from two clocks), QUAL-165 (the blocked-row rule
exists only in the screen — owner ruled to S141), QUAL-166 (generated contracts under-describe two required inputs), QUAL-167 (an
employee deactivated without an end date accrues overdue months for ever — a policy gap the implementer declined to paper over).

### Increment-4 design inputs (citable checklist)

- [ ] The HR landing page (shape 3): one tile per process — worklist (HRP-001/002), pending settlement reviews
      incl. event-only flags (HRP-005/005b — NEW read), payout-pending (HRP-006), settled terminations awaiting a §26
      request (HRP-007 — NEW read), leaver months not sent (HRP-011 — NEW read), **approved months not exported
      (HRP-022 — NEW read, ADR-034 D4 read-only)**, uncovered approvers (HRP-014 — NEW read), profile-integrity gap
      (HRP-015 — NEW census read), 5th-week agreements from 1 Nov (HRP-010 — NEW read, projection-based).
- [ ] The worklist UI itself (HRP-001/002) with the recalculate action calling the manual ADR-013 path (HRP-003) and
      the SETTLED_YEAR row opening the reversal path (HRP-009 must then leave a row behind). **Role mismatch to
      resolve first:** the worklist is `HROrAbove` but `POST /api/payroll/recalculate` is `GlobalAdminOnly` (Payroll
      `Program.cs:475`; ADR-034 D5) — an HR user would see the row and be unable to press the button; either the UI
      hides the action below Global Admin or the role floor gets its own ruling (the register does not propose
      lowering the gate).
- [ ] The termination screen: end date + the strand months as a list, not a 409 (HRP-004); the "last month sent?"
      checklist item (HRP-011); the §26 request (HRP-007); the refused-termination flag (HRP-005b).
- [ ] The admin-create form: hire date pre-filled and editable (HRP-016) — the S137 owed item.
- [ ] Fix the "efter frist" tile to compute from the stored deadlines (HRP-012) before any aging colour is trusted;
      the deadline values themselves await the owner's ruling.
- [ ] Route `OvertimePreApprovalManagement` under its intended tier (HRP-018 — a leader tool).
- [ ] QUAL rows at S139 close: HRP-020 dead compensatory-rest feature; HRP-006's reconcile emits no outbox event;
      HRP-010's transfer agreement has no outbox event defined; HRP-014(b) role-assignment expiry has no closer,
      event, audit or list; HRP-018 the unrouted page.

## Owner rulings (2026-09-08, post-close; asked one question at a time, recorded in `SPRINT-139.md`)

1. **Shape → 3.** Increment 4 builds one HR landing page with a tile per process (open count + age of the oldest
   item) and each process's own list with its own actions behind the tile. Shapes 1 and 2 declined for the
   trade-offs stated above.
2. **HRP-010 aging → accepted as proposed.** From 1 November, a list of employees with an untaken 5th week and no
   recorded agreement, showing days to 31 December; the owner accepts that the list is projection-based until the
   year-end close makes it exact; after 31 December the item lapses by law into the existing §24 payout. A GET for
   recorded agreements is added.
3. **The institutional payroll cutoff → ruled.** The month-end + 2 (submit) and + 5 (approve) developer defaults are
   **ratified as provisional institutional deadlines**, and the **export cutoff is the manager deadline** (month-end
   + 5). Provisional: to be made configurable per institution later. Consequence: **HRP-011, HRP-012 and HRP-022 are
   now DECISION-READY** — four of fifteen — and the "efter frist" tile can be computed honestly (QUAL-163). Their aging
   proposals are drafted below for S140's refinement to review; they have not yet been through the review lenses.
4. **QUAL-154 (the second-tranche clock conversion) → the first task of S140**, before Increment 4's own work.

### Unlocked by ruling 3 — proposals for S140's refinement (drafted post-close; NOT yet lens-reviewed)

| Row | Proposal (to be reviewed in S140) |
|-----|-----------------------------------|
| HRP-012 unsubmitted / unapproved month | compute "past deadline" from the STORED `employee_deadline` / `manager_deadline`; the tile shows the past-deadline counts truthfully (today it counts every pending month); a period past the manager deadline surfaces on the HR landing page |
| HRP-011 leaver's final month | a "deactivated employees whose final period is missing or not approved" read; ages against the manager deadline of that month |
| HRP-022 approved month awaiting export | an "approved, not exported" read (ADR-034 D4 read-only cross-context lookup); ages against the export cutoff = the manager deadline; the export call itself stays a manual admin action (ADR-013 / ADR-034 unchanged) |

## S141 update — HRP-015 widened, and it had been filtering out the very employees it exists to find

**The row above describes HRP-015 as detecting "a profile row with no covering agreement row". That was true, and it was also
the bug.** The read inner-joined a profile record covering today *before* looking for the agreement gap — so an employee missing
a **profile** was excluded from the one list meant to surface them, while payroll and compliance failed closed for them every
day. Found by the S141 implementer of the widening, not by a review.

**What changed:**
- The detector finds **both** kinds of gap, a missing profile record and a missing agreement record. The inner join is gone.
- Each row now says **which** record is missing, and **when** a scheduled record will cover the employee again.
- **That second field carries a distinction HR needs and the screen now makes.** A gap with a scheduled end is **not broken** —
  it heals itself on a known date, and HR must **not** "fix" it, because the most likely correction would destroy a colleague's
  scheduled change. A gap with no scheduled end is a real data error needing action. The list reads "Planlagt fra {date}" for
  the first and "Skal rettes" for the second.
- **Why the state became reachable at all:** S141 lets HR schedule a change ahead, so an employee can now have a record that
  ended with a replacement that has not started. Before S141 this shape could only arrive from seeded, imported or legacy data.
- **The boot seeders cannot be the fix**, which the refinement had implied. The live partial-unique index means an employee
  whose only record is in the future *already has* an open row, so a seeder converted to "has no row covering today" would try
  to insert a second and collide. The hole is unfillable that way; the detector is the answer.
- **Two of the three fail-closed consumers now name the condition** instead of throwing anonymously, and point here. The third
  sat outside the implementing agent's domain and became its own task — which is where a **live data-protection violation** was
  found and fixed: the error type embeds its as-of date in its message, and for a mid-month starter that date is their hire date.

**Clock note — the exception is GONE (S142, owner ruling OQ-3).** The detector asks on the **Copenhagen business day**, the
same day as everything else in this register's read family.

> **This is the 2026-09-14 ruling being satisfied, not reversed.** That ruling said the detector must ask on the *writers'*
> clock, because it asks a data-integrity question about records written and dated on that clock — and it named its own
> expiry condition: *"the roadmap item to move business dates to the Danish day would make the exception unnecessary."*
> **S142 is that item.** Every writer moved, so asking on the writers' clock and asking on the Copenhagen day are now the
> same question. Had the detector been left behind, it would have reported gaps that do not exist for one to two hours every
> night — the precise failure the original ruling was written to prevent, arriving from the opposite direction.
>
> QUAL-157 and QUAL-172, which registered the two-clock split, are both closed by this sprint. The "DO NOT correct this"
> notes at the two code sites are deleted, not edited: *a comment warning against a correction that has since been ruled
> correct is worse than no comment.*

**Still owed, unchanged:** nobody has ruled *by when* a registration-blocking data gap must be fixed. The gap is now visible and
legible; its deadline is still unstated.

## S148 update — HRP-015 and payroll's record-gap refusal

**Re-read at the TASK-14831 stack's merge (2026-11-23; the pair's 5a adjudication, merge paperwork).** Payroll's refusal for a missing employment record now also fires for a record that **ends inside a month** while the person stays employed (QUAL-265, fixed by TASK-14847): the calculation answers 422 `payroll-employment-record-gap` ("An HR administrator must repair the employment record"), and a recording racing the change answers 409 `payroll-inputs-changed`. Before, such a month was paid silently on the ended profile.

- **What HRP-015's list shows:** people with no record covering *today*. A gap that is still open today shows there, and payroll's refusal and the list agree.
- **What it does not show (QUAL-266, M, OPEN):** a gap in the past that HR has since moved past (a new profile starting later). The month stays refused, and the list is empty for the person. Payroll's log line currently says the employee "should appear" on this list; that is reworded with QUAL-266.
- **Still owed, unchanged:** nobody has ruled *by when* a registration-blocking data gap must be fixed.
- **Re-read 2026-11-24 (TASK-14849, QUAL-267 and QUAL-268).** A restart no longer fills a closed profile with an invented full-time one, so a person whose profile HR closed while they stay employed now stays on this list until repaired. **There is no product route to repair it yet:** the profile edit answers 404 when no row covers today (QUAL-268, owner question). Until it is ruled and built, the hand-off's resolution step for this case is missing. **Corrected 2026-11-25:** it is ruled (2026-11-24) and built (the QUAL-268 stack, CI-pending): the drawer offers "Opret ny profil" when the server allows a re-create, and HR's list names the action.

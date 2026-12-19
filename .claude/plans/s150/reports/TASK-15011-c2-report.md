TASK-15011-c2-REPORT

Branch `s150-15011-c2` in worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a1e9417e39144c105`, created with `git checkout -B s150-15011-c2 2ceb514e`. `git log --oneline -3` at the start:
- `2ceb514e` S150 TASK-15011-T: red-conditions notes for the overlay facts after the local mutation runs
- `1fda339a` S150 TASK-15011-T: overlay per member, customs lock census rows, worklist, void and ON_REQUEST facts
- `cfa87b44` S150 TASK-15011: the local profile's eighteen flex settings reach the configuration; the customs writer takes the pay-inputs lock, ...

Label: `Backend + Infrastructure (cross-domain authorized: SkemaEndpoints.cs, the order of the Skema save's worklist writes only)`. Two files changed, no test file. **Commit `3b73556f`** on `s150-15011-c2` (2 files, +60 / −6). Not merged, not pushed.

---

## In plain words (for a product manager)

**The problem.** Two kinds of request can add a note to the same employee's entries on HR's backdate worklist at the same moment:
- a **customary-day change** (an administrator adds, withdraws, reinstates or voids a day off such as 24 December), and
- a **timesheet save** (the Skema save).

Nothing makes those two take turns: each holds a different lock. Adding a note to an entry locks that entry until the request finishes. If the two requests touched two entries **in opposite order**, each would end up holding the entry the other needs next. The database notices and fails one of them. That user gets an error (a 500) for a perfectly valid request. No data is damaged, but the request is lost.

**The fix.** Both requests now touch an employee's entries in **one fixed order**:
1. paid months first, earliest first;
2. then settled holiday years, sorted by holiday type and then year.

Holiday types are sorted by their plain character codes, not by language rules, so every database and the C# code agree. It works like two people who always take keys from a key cabinet left to right: neither can be holding a key the other needs before reaching it.

**What it does not cover (found while checking).** The two requests share one more thing the brief did not name: the **employee's own record**.
- When HR saves *someone else's* timesheet, that save locks the employee's record.
- A customary-day change that creates a **new** worklist entry for that employee must check the employee record exists, so it waits for the timesheet save.
- If the timesheet save then wants that same new entry, each waits for the other again, and one fails.
- This involves a single entry, so no ordering can prevent it. The trigger is narrower (an HR save on someone's behalf, and a brand-new entry both requests want) and the consequence is the same (one request fails, nothing corrupted).
- It goes away with W2d (TASK-15051), when the customary-day change takes the employee lock and the two simply take turns.
- I did not fix it: it needs a lock change, which is the Orchestrator's call. Details under "Found, not fixed".

**The second question (R-5a-78): can a month after the current one be paid out early?** Yes.
- Nothing compares the month with today's date: not the timesheet save, the send, the approval, or the export.
- So "no month after this one can have been exported yet", which the customs writer and the other open-ended writers rely on, is a hope rather than a rule anything enforces.
- If it happens, a change touching that early-exported month is **not** listed for HR, which is a missed paid month. The worklist is meant never to miss one.
- No code changed, as ruled.

**Also added (R-5a-73).** A `shortcut(F14)` marker records the customs hand-off's known cost: it makes many small queries while it holds the lock payroll waits for. Its upgrade belongs to TASK-15051.

---

## The order as built

**The helper.** `src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs:245-276` (remark `:245-266`, class `:267-276`), namespace `StatsTid.Infrastructure`:

```csharp
public static class WorklistRowOrder
{
    public static IComparer<(string EntitlementType, int EntitlementYear)> SettledYears { get; }   // :270
}
```

- `SettledYears.Compare(x, y)` compares `string.CompareOrdinal(x.EntitlementType, y.EntitlementType)` first, then `x.EntitlementYear.CompareTo(y.EntitlementYear)`, ascending (`:270-275`). It is built with `Comparer<T>.Create`, the platform's comparer.
- **The full canonical order is stated on the helper's remark** (`:245-266`):
  - EXPORTED_MONTH rows first, by (year, month) ascending;
  - then SETTLED_YEAR rows by (entitlement type ordinal, year) ascending;
  - the why: F3, PAT-015's "two paths take locks in the same order", and that it stays a second safeguard after TASK-15051.
- **The EXPORTED_MONTH arm has no comparer of its own** (declared below). (year, month) are integers, ordered identically by SQL `ORDER BY year, month` and by C#'s `SortedDictionary<(int Year, int Month), …>` default tuple comparer. Only text needed the C# comparer, because `ORDER BY` on TEXT follows the database collation.

**For the test pass, the exact call shape both writers use:**
```csharp
items.OrderBy(i => (i.EntitlementType, i.EntitlementYear), WorklistRowOrder.SettledYears)
```

---

## Each writer's sort site

**Customs writer** (`WriteForCustomaryDayChangeAsync`, `HrBackdateWorklistRepository.cs:2086`):
- **Exported months:** unchanged, from `SortedDictionary<(int Year, int Month), ExportedMonth>` (`:2110`), upserted in key order (`:2124-2125`) before the settled years. This is the EXPORTED_MONTH arm, then the cross-kind rule.
- **Settled years:** `selected` is sorted with the helper at `:2140-2144` (`var ordered = selected.OrderBy(..., WorklistRowOrder.SettledYears).ToList()`) and upserted at `:2145`. Before the change, the order was `ReadActiveSettlementsAsync`'s SQL `ORDER BY v.entitlement_type, v.entitlement_year` (`:1142`, collation-dependent).
- **Nothing else upserts on this path.** `UpsertAndEmitExportedMonthsAsync` (`:1433`) and `UpsertAndEmitSettledYearsAsync` (`:1759`) upsert in the order given, one row per element.
- **Employees** are visited in ordinal id order (`GetCoveredEmployeesAsync`, `:2167`), so the writer's row locks follow one total order across employees too.

**Skema save** (`SkemaEndpoints.cs`):
- The `settledReports` loop now iterates `settledReports.OrderBy(r => (r.EntitlementType, r.EntitlementYear), WorklistRowOrder.SettledYears)` (`:3568-3569`). Each iteration still calls `WriteForSkippedSettledYearsAsync` with one (type, year) (`:3571-3574`).
- **Choice: sort `settledReports`, not `balanceTypes`.** The brief offered both. The per-type loop makes no worklist upsert (next section), so sorting `settledReports` makes every worklist upsert canonical and changes nothing else observable:
  - `balanceTypes` (`:3340-3342`) still orders the balance-row updates, the `EntitlementBalanceRevalued`/`EntitlementBalanceAdjusted` events and the quota-breach check, exactly as before.
  - Only the order of the `BackdateWorklistRowCreated` events (and their audit rows) among themselves can change.

---

## Every Skema worklist upsert found

**Path read:** from the employee lock (`SkemaEndpoints.cs:2592-2593`) to the commit (`:3577`).

**Every awaited call on the transaction was listed**, and every `src` reference to a worklist writer was grepped:
- `git grep "WriteFor[A-Za-z]*Async|worklistRepo"`: the only call in `SkemaEndpoints.cs` is `:3571`.
- `QuotaUseDeriver.cs` (whose `ApplySettledYearAsync` at `:3427`/`:3551` and `ApplyOpenYearAsync` at `:3559` receive `WorklistTriggerKinds.SkemaSave`) references the worklist only in remarks (`:123`, `:332`, `:337-338`, `:554`). It uses the kind for its `EntitlementBalanceRevalued` event and writes no worklist row.

So the only upserts are:

| Site | Entry point | Row kind |
|---|---|---|
| `SkemaEndpoints.cs:3568-3574` (the `settledReports` loop) | `WriteForSkippedSettledYearsAsync` (`HrBackdateWorklistRepository.cs:1684`) → `UpsertAndEmitSettledYearsAsync` → `UpsertSettledYearAsync` (`:2535`) | SETTLED_YEAR, one per report |

`settledReports` is filled in two places:
- `:3451`: the per-type loop's settled branch;
- `:3555`: the re-derived groups' settled branch.

The re-derived groups' loop around `:3546-3562` (the brief's `:3550-3556` pointer) makes no worklist call. `ApplySettledYearAsync`/`ApplyOpenYearAsync` write balances and events only.

---

## Does the Skema save write EXPORTED_MONTH rows?

**No.** Its only worklist call is `WriteForSkippedSettledYearsAsync` (`SkemaEndpoints.cs:3571`). That writer lands SETTLED_YEAR rows only: `UpsertSettledYearSql`, `HrBackdateWorklistRepository.cs:1231-1241`, `kind` literal `'SETTLED_YEAR'` at `:1236`.

---

## The writer census and its lock table

**Repository entry points that upsert rows** (`HrBackdateWorklistRepository.cs`):
- `WriteForExportedMonthsAsync` `:1327` (EXPORTED_MONTH)
- `WriteForPriorMonthReopenedAsync` `:1407` (EXPORTED_MONTH, one row)
- `WriteForSettledYearsAsync` `:1496` (SETTLED_YEAR)
- `WriteForSettledYearsOpenTowardsThePastAsync` `:1567` (SETTLED_YEAR)
- `WriteForSkippedSettledYearsAsync` `:1684` (SETTLED_YEAR)
- `WriteForConfigurationChangeAsync` `:1878` (both)
- `WriteForCustomaryDayChangeAsync` `:2086` (both)

All of them go through `UpsertExportedMonthAsync` `:2517` / `UpsertSettledYearAsync` `:2535`.

**Also a writer, but not an upsert:** `ResolveAsync` `:2281`, which locks one row `FOR UPDATE` and resolves it.

**Which lock can serialise a writer against the Skema save.** Only the `employee-` lock can. The Skema save never takes the pay-inputs lock (Block C; `SkemaEndpoints.cs:2584-2593` takes only `EmployeeConsumptionLock`), so the pay-inputs lock serialises nothing against it. (See "Brief contradictions" 2.)

| # | Writer, caller `file:line` (worklist calls) | Rows | Locks held at the worklist write | Serialised against the Skema save by |
|---|---|---|---|---|
| 0 | **Skema save** `SkemaEndpoints.cs:3571` | SETTLED_YEAR | `employee-` (`:2592`); on behalf, the subject's `users` row `FOR UPDATE` (`:2617` → `UserRepository.cs:434`) | (itself) |
| 1 | **Customs**: create / withdraw / reinstate / void `CustomaryDayEndpoints.cs:162`, `:252`, `:369`, `:447` | both | pay-inputs X (`:143`, `:209`, `:306`, `:416`), `organizations` `FOR NO KEY UPDATE`, the custom's row `FOR UPDATE` (not on create) | **none**: the canonical order covers the multi-row case; a one-row case remains (Found 1) |
| 2 | Users PUT (organisation / agreement change) `AdminEndpoints.cs:2542`, `:2544`, `:2561`→`:4750`/`:4752`, `:2592`, `:2684`, `:2686`, `:2700` | both | pay-inputs X + `employee-` (`:1877-1878`), taken under the same condition as these writes | employee lock |
| 3 | Agreement-code PUT `AdminEndpoints.cs:3365`, `:3367`, `:3382`→`:4750`/`:4752`, `:3417` | both | pay-inputs X `:3058` + `employee-` `:3063` | employee lock |
| 4 | Agreement-config publish `AgreementConfigEndpoints.cs:644`, `:654` | both | pay-inputs X `:523` + `employee-` × covered set `:534` | employee lock |
| 5 | Local-profile PUT `ConfigEndpoints.cs:446`, `:456` | both | pay-inputs X `:310` + `employee-` × covered set `:321` | employee lock |
| 6 | Position override create / edit / deactivate / activate `PositionOverrideEndpoints.cs:214`→`:895`, `:218`; `:422`→`:895`, `:427`; `:574`→`:895`, `:578`; `:737`→`:895`, `:742` | both | pay-inputs X (`:163`, `:372`, `:530`, `:693`) + `employee-` × covered set (helper `:856-861`, called `:172`, `:380`, `:538`, `:701`) | employee lock |
| 7 | Employee-profile PUT `EmployeeProfileEndpoints.cs:1164`, `:1166`, `:1168`, `:1175`, `:1177` | both | pay-inputs X `:457` + `employee-` `:468` | employee lock |
| 8 | Employee-profile close (DELETE) `EmployeeProfileEndpoints.cs:1799` | EXPORTED_MONTH only | pay-inputs X `:1536`; no `employee-` | **none**, but it shares no row with the Skema save (it writes only EXPORTED_MONTH; the Skema save writes only SETTLED_YEAR) |
| 9 | Employment start-date PUT `EmploymentDateEndpoints.cs:408` → `:991`, `:992`, `:1003`, `:1006` | both | pay-inputs X `:214` + `employee-` `:222` | employee lock |
| 10 | Employment end-date PUT `EmploymentDateEndpoints.cs:766`, `:768` | both | pay-inputs X `:581` + `employee-` `:587` | employee lock |
| 11 | Period reopen `ApprovalEndpoints.cs:2168` | one EXPORTED_MONTH row | **neither**: the leader arm takes `reporting-org-` and `unit-org-` advisories (`:2017-2029`), plus the approval row lock; the employee arm takes none | **none**, but one EXPORTED_MONTH row, disjoint from the Skema save's rows |
| 12 | Settlement reversal `SettlementReversalService.cs:449`, `:451` | both | pay-inputs S, or X with an end-date correction (`:188-191`), + `employee-` (`:196-200`) | employee lock |
| 13 | Resolve `BackdateWorklistEndpoints.cs:245` → `ResolveAsync` `:2281` | one row of either kind | the row `FOR UPDATE` only | **none**, but it locks one row, writes, and commits; it waits for nothing the Skema save holds |

**Findings against the brief's test** ("a writer other than the customs writer that holds neither lock, and so can interleave with a Skema save on the same employee's rows"):
- Rows 11 (reopen) and 13 (resolve) hold neither lock, but **neither can deadlock with the Skema save on worklist rows**:
  - the reopen writes only an EXPORTED_MONTH row, which the Skema save never writes;
  - the resolve holds a single row and waits for nothing after it.
- Row 8 holds only the pay-inputs lock and writes only EXPORTED_MONTH rows: also disjoint.
- **No worklist-order finding** among the non-customs writers. Nothing to fix with the helper.

**Among the other writers themselves:**
- All pay-inputs holders serialise with each other (X with X, X with S). Two shared holders, settlement reversals without an end-date correction, serialise per employee on `employee-`.
- So their own SQL orders cannot meet in a cycle; they keep them.

---

## The R-5a-78 answer

**Question:** can a period after the current Copenhagen month be sent, approved or exported?

**Answer: yes. No guard refuses it at any step.**

1. **Register.** The Skema save builds the month from the request's (year, month) (`SkemaEndpoints.cs:912-914`). Its only clock-based refusal is the departed-subject floor (`:906-909`). The file has no future-date check (grep for `future`, `> today`, `after today`: only an unrelated remark at `:612`).
2. **Send.**
   - `POST /api/approval/send` admits year 2020-2100 and month 1-12 (`ApprovalEndpoints.cs:307-310`) and derives the month (`:315-317`).
   - `ExecuteSendAsync` (`:2251`) reads `today` once (`:2262`), only for the departed-subject floor (`:2434`).
   - Its content gate is coverage: every expected workday must carry a registration (`:2582-2602`). A future month can satisfy that, for example a month of booked vacation or entries typed ahead. The allocation gate (`:2640-2665`) compares hours, not dates.
3. **Approve.** `POST /api/approval/{periodId}/approve` (`:332-670`) uses `today` only for who may approve now (`asOf: today`, `:459`, `:476`, `:559`, `:572`).
4. **Export.**
   - `POST /api/payroll/calculate-and-export` (`src/Integrations/StatsTid.Integrations.Payroll/Program.cs:247-339`) refuses on:
     - scope (`:284-294`);
     - body hours (`:301`);
     - body opening balance (`:308`);
     - **shape only**: `RefusePeriodNotAMonth` (`:313`, `:1098-1106`, a whole calendar month);
     - the employed-month bound, for switched-off subjects only (`:321-324`);
     - not APPROVED (`:327-339`);
     - four-eyes (`:346-350`);
     - typed entries (`:354-357`).
   - `PayrollExportService.ExportAsync` (`PayrollExportService.cs:189-347`) and `PeriodCalculationService` read no clock. A grep for `Today(` / `GetUtcNow` / `UtcNow` in `src/Integrations/StatsTid.Integrations.Payroll` finds only `exportedAt` (`PayrollExportService.cs:280`), a manifest timestamp (`PeriodCalculationService.cs:3659`), the recalculate route's departed check (`Program.cs:680`) and the corrections export's timestamp (`Program.cs:878`).
   - The flex-ledger admission (`FlexLedgerOpening.cs`, case 4b `:44`, `:362-364`) requires the previous employed month to be recorded. The current month can satisfy that if it was itself exported early.

**The missing guard.** Nothing says "a month after the current Copenhagen month (or one not yet ended: a product choice) cannot be sent, approved or exported". The natural sites would be:
- the send command (`ExecuteSendAsync`, beside the source-state gate `:2446-2458`);
- and/or payroll admission, beside `RefusePeriodNotAMonth` (`Program.cs:313`).

**Consequence for the worklist.** The clips at `HrBackdateWorklistRepository.cs:1376` (every open-ended writer) and `:2103` (`exportClip`, the customs writer) rest on an assumption nothing enforces. So do the remarks stating it: `:1018-1020` (the class remark the brief cites as `:987` at base), `:1368-1370` (`:1335-1338` at base), and the customs summary `:2055-2057`.
- **Example:** on 2 December 2026, January 2027 has been exported early. A custom created today for 2 January 2027 examines days before 1 January 2027 only, so January's export is not listed. That is an under-list.
- Bounded writers widen to `SettlingMondayAfter(bound)` and are not clipped, so they would list it.

No code changed. Listed under "Found, not fixed" 2.

---

## What changed (line ranges at the commit)

**`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs`** (+50 / −2)
- `:245-276` (new): `WorklistRowOrder`, with the remark (`:245-266`) and `SettledYears` (`:269-275`).
- `:2067-2075` (new paragraph in `WriteForCustomaryDayChangeAsync`'s summary): "**Row order.**", with the canonical order and the why (R-5a-72, F3, PAT-015), and that the settlement read's `ORDER BY` follows the collation, so the sort is in C#.
- `:2084-2085`: the `<returns>` now names the settled years' order (was "then the settled years").
- `:2106` (new): the `shortcut(F14)` marker, verbatim from R-5a-73, directly under the unchanged `shortcut(pending)` (`:2105`) and above the per-employee loop (`:2107`).
- `:2140-2145`: the settled years sorted with the helper (`:2140-2141` comment, `:2142-2144` sort), then upserted from `ordered` (`:2145`; was `selected`).

**`src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs`** (+10 / −4)
- `:2664-2673`: the IN-TX ORDER RULE remark. Its order sentence now ends "…then the approval-period status check; the worklist rows come last, appended in WorklistRowOrder's canonical order (the settled years by entitlement type, ordinal, then year; this save writes no EXPORTED_MONTH row), because a customary-day write appends to the same rows without this lock and two transactions taking those row locks in different orders deadlock (R-5a-72; F3, PAT-015)" (`:2666-2671`). The existing precedence sentence follows unchanged, rewrapped (`:2671-2673`), so it stays next to the "that precedence holds only INSIDE the tx" paragraph that refers to it.
- `:3568-3569`: the `settledReports` loop iterates the list sorted with the helper.
- No other line in the file changed.

**Remarks touched:** exactly those named in R-5a-72 item 5 (the helper's, the customs writer's, the IN-TX ORDER RULE) plus the R-5a-73 marker. No other remark was edited.

---

## The shortcut markers (R-5a-73)

- `HrBackdateWorklistRepository.cs:2105`: `// shortcut(pending): a reached day counts for every covered employee without the customs precedence (P-12) or the employment window, ...`. Unchanged; the Orchestrator registers it at the merge.
- `HrBackdateWorklistRepository.cs:2106`: `// shortcut(F14): about one query per reached day per covered employee, all while the exclusive pay-inputs lock is held, so payroll and every dated writer wait for the whole hand-off; upgrade in TASK-15051 (set-based reads of the earliest export and the active settlements per employee, the month selection batched, measured under the lock)`. New, verbatim from the ruling.

---

## The gate

Every step ran foreground, `-m:2`, inside the shared build lock. The lock was contended: TASK-15013-T held it from 11:50Z and TASK-15011-T from 11:57Z. Each step was wrapped in a bounded acquire loop (`mkdir`, the PowerShell recipe's semantics) so it took the lock as soon as it was free. No stale lock was removed. Logs: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\c2-build.log`, `c2-unit.log`, `c2-tests.log`, `c2-rebuild.log` in the same folder.

| Step | Result | Baseline at `2ceb514e` |
|---|---|---|
| Build (`dotnet build StatsTid.sln -m:2`, 11:58-12:01Z) | **0 errors, 146 warnings** | 0 / 146 |
| Unit (`--no-build`, 12:02Z) | **Passed 2014 / 2014** | 2014 |
| DemoSeed (`--no-build`, 12:06Z) | **Passed 180 / 180** | 180 |
| Regression `Category!=Docker` (`--no-build`, 12:07Z) | **Passed 186 / 186** | 186 |
| Rebuild of the committed tree (`--no-incremental`, 12:11-12:15Z) | **0 errors, 146 warnings** | 0 / 146 |
| GOLDEN-CHECK (`git diff --stat 2ceb514e HEAD -- <the five paths>`) | **printed nothing** | — |
| `dotnet build-server shutdown` (12:16Z, inside the lock so no other agent's build was cut off) | MSBuild and compiler servers shut down | — |

- **Why a rebuild.** After the tests, I rewrapped the IN-TX ORDER RULE remark (comment-only) so its precedence sentence stays next to the paragraph that refers back to it. So the `--no-incremental` rebuild is of the exact committed tree. The tests ran on the 11:58Z build, which already held both code changes (the helper and both sorts); only comment text differs.
- **No red, no MSB4166.**
- **Docker-gated facts were not run** (Docker is unavailable locally): CI-pending, never green here.

---

## Brief contradictions

1. **"The only resource they share is the employee's rows on HR's backdate worklist."** The code shows a second one: the employee's `users` row.
   - `hr_backdate_worklist.employee_id REFERENCES users(user_id)` (`docker/postgres/init.sql:5170`). Inserting a **new** worklist row runs the foreign-key check, which takes `FOR KEY SHARE` on the employee's `users` row.
   - A Skema save on someone else's behalf holds that row `FOR UPDATE` (`SkemaEndpoints.cs:2616-2617` → `UserRepository.GetByIdWithVersionIncludingTerminatedAsync`, SQL at `UserRepository.cs:434`). `FOR UPDATE` conflicts with `FOR KEY SHARE`.
   - This makes a one-row deadlock that the canonical order cannot prevent (Found 1). Appending to an existing open row runs no FK check (the key column does not change), so the multi-row case F3 describes is fully covered by the order.
2. **The census's three options ("the employee lock; the pay-inputs lock; or none").** The pay-inputs lock never serialises a writer against the Skema save, because the Skema save never takes it (Block C; `SkemaEndpoints.cs:2584-2593`). Only the employee lock can. The table above reads "serialised by" accordingly. This is presentation, not substance.
3. **Line references.** All checked at `2ceb514e`:
   - `HrBackdateWorklistRepository.cs:1109`, `:2091-2097`, `:2061`, `:2074`, `~:2064`;
   - `SkemaEndpoints.cs:3335-3337`, `:3446`, `:3563-3568` (the call spans to `:3569`), `~:2592`, `~:2664`, `:3337-3560`, `:3550-3556`.
   - All hold. The brief's `:987` is the class remark's "an export for a later month cannot exist yet" (`:985-987`), and `:1337` is inside the explanatory comment (`:1335-1340`); the clip in code is `:1343` at base. No contradiction of substance.

---

## Declared deviations

1. **The helper codes only the SETTLED_YEAR arm.** R-5a-72 item 1 says "Put this order in one place: a small comparer or sort helper".
   - The full order is stated in one place, the helper's remark (`HrBackdateWorklistRepository.cs:245-266`). The comparer implements the one arm whose result can differ between SQL and C# (text).
   - The EXPORTED_MONTH arm and the cross-kind rule are not coded:
     - (year, month) are integers, ordered identically everywhere;
     - the customs writer keeps its `SortedDictionary` as ruled, and upserts months before years by statement order;
     - the Skema save writes no EXPORTED_MONTH row.
   - So no caller would use a coded EXPORTED arm or a cross-kind comparer. The Orchestrator rules whether one is wanted.

2. **The gate's lock wrapper** (process, not code).
   - The brief's PowerShell recipe tries once and returns on LOCK-HELD. With three agents taking turns, I lost the race three times.
   - So each step ran through `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\c2-locked.sh`, which uses the same lock directory, the same atomic `mkdir`, an `owner` file (`TASK-15011-c2 <step> <time>Z`) and an always-release trap, and waits up to 300 s to acquire.
   - Every command was started in the foreground. Two (the DemoSeed+Regression run and the rebuild) passed the tool's 180 s mark and were moved to the background by the harness; both completed with exit 0 and their logs are listed above.

No other departure. Files: exactly the two authorized. No `tests/**`, `docs/**`, `frontend/**`, `init.sql` or generated-file edit.

---

## Not built / not checked

**Not built:**
- No test file (the test pass adds the ordering facts).
- No EXPORTED_MONTH or cross-kind comparer (see the deviation).
- No re-ordering in the other writers: each is serialised against the Skema save by the employee lock, or shares no row kind with it (census).
- No fix for the `users`-row deadlock (Found 1): it needs a lock change.
- No future-month guard (R-5a-78 is report-only).

**Not checked:**
- **The absence of the deadlock itself.** It needs two concurrent transactions on PostgreSQL (Docker-gated, CI). The analysis is source-traced, like the reviews' F3.
- The test pass's facts.

**Note for the test pass, not binding.**
- A fixture that tells the old customs order from the new needs two entitlement types whose database-collation order differs from their ordinal order. That is unlikely with today's upper-case, underscore type names under common collations, so the customs Docker fact may not be able to fail on the old code.
- The Skema save is the distinguishing side: its old order was the request's type order. A save posting VACATION before SPECIAL_HOLIDAY, both settled, emits the SETTLED_YEAR `BackdateWorklistRowCreated` events in request order before the change and in SPECIAL_HOLIDAY-then-VACATION order after it, read from `outbox_events` by `outbox_id` on stream `employee-{id}`.
- A unit fact on `WorklistRowOrder.SettledYears` can pin the ordinal comparison directly. For example, `("Z", 1)` sorts before `("a", 1)` ordinally, while culture-aware comparison puts `a` first.

---

## Found, not fixed

1. **A one-row deadlock remains between a customary-day write and a Skema save made on someone's behalf** (Low to Medium: the same consequence as F3, a 500 on a valid request with no corruption, but a narrower trigger).
   - **The sequence:**
     1. The on-behalf save takes the subject's `users` row `FOR UPDATE` (`SkemaEndpoints.cs:2617`; SQL `UserRepository.cs:434`) right after its employee lock.
     2. A customs write then **inserts** a new SETTLED_YEAR row K for that employee (`HrBackdateWorklistRepository.cs:2145` → `UpsertSettledYearAsync` `:2535`). Its FK check (`init.sql:5170`) waits for `FOR KEY SHARE` on the `users` row, behind the save.
     3. The save reaches `:3571` and upserts K. Its `ON CONFLICT` meets the customs write's uncommitted index entry and waits for that transaction.
     4. Each waits for the other, and PostgreSQL aborts one.
   - One row suffices, so no ordering helps.
   - **Not reachable on the paths that are not customs:**
     - the self-save takes no `users` lock (`SkemaEndpoints.cs:2618`, plain read, `UserRepository.cs:386`);
     - the profile close and the reopen write only EXPORTED_MONTH rows;
     - the remaining writers hold the employee lock.
   - **Options** (Orchestrator's call):
     - (a) TASK-15051's employee locks for the customs writer remove it (planned);
     - (b) the customs hand-off takes `FOR KEY SHARE` on its covered employees' `users` rows in ordinal id order before its first worklist write. This is a new lock in Block C's order, not analysed in full;
     - (c) the on-behalf read uses `FOR NO KEY UPDATE`. That is `UserRepository`, SEC-062's design, Security's domain.
   - Not fixed here: outside the ruling and a lock-order change.
2. **No guard refuses sending, approving or exporting a month after the current Copenhagen month** (Low to Medium: the worklist's open-ended clips can then under-list a paid month; a product rule is needed for what "too early" means). Sites and consequence under "The R-5a-78 answer": `ApprovalEndpoints.cs:2251`, `src/Integrations/StatsTid.Integrations.Payroll/Program.cs:313`; the clips `HrBackdateWorklistRepository.cs:1376`, `:2103`.
3. **`HrBackdateWorklistRepository.cs:2352-2362`** (Info, below the Medium floor, pre-existing). `ActiveSettlement` carries two `<summary>` blocks; the first is a leftover. Remark-only.

---

## Shortcuts taken

None new. The two markers above are the Orchestrator's (F14, registered) and TASK-15011's (`pending`, unchanged).

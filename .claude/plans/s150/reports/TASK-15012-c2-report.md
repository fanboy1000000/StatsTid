TASK-15012-c2-REPORT

Commit `bca0b670` on `s150-15012-c2`, on top of `18eec06b` (the REGEN). Four files changed, +79 / −47. Not pushed, not merged. Label: `Backend + Infrastructure (cross-domain authorized: the ledger row's files; R-5a-95's one SharedKernel remark)`.

## In plain words (for a product manager)

**The cancel now says what came back.** Cancelling a scheduled HR-facts change (a "void") does two things: it marks the scheduled row cancelled, and it makes the person's previous record current again. Until now the system's record of the cancel named only the cancelled row. Nobody reading the history could see which record came back, or tell "a previous record came back" from "nothing is left". Now both the event and the audit row name the record that came back, or say there was none.

**9999-12-31 is refused again.** The database quietly stores the last possible date, 31 December 9999, as "infinity", while the event and the audit row say "9999-12-31". The stored fact and its proof would then disagree, which this codebase treats as an audit defect. The HR-facts save and the replace now refuse that one date, with the same code the customary-days screen already uses.

**One comment made exact.** It now says the worklist lists months from the day *before* the first changed day, not from that day.

**Nothing else moves:**
- The OpenAPI contract is byte-identical after regenerating it.
- Every local suite is green.
- One Docker test, which pinned the old "a cancel names no other row", will go red in CI as the ruling expects.

## Branch

- `git checkout -B s150-15012-c2 18eec06b`. `git log --oneline -3` at the start:
  - `18eec06b` S150 REGEN: docs/api/openapi.json regenerated on the TASK-15012 stack …
  - `ca0604f5` S150 TASK-15012-T: docstrings corrected (L-1 reaches only the null-to-on facts)
  - `332f2a16` S150 TASK-15012-T: HR-facts reach, forward dating, void and replace, guards, voided reads, lock census rows
- The working tree was clean. The test commits changed no `src` file (`git diff --stat 93e09b43 HEAD -- src` was empty).

## R-5a-95: the VOIDED event names the reopened predecessor

- **The event.** The void route now passes `precedingFactsId: predecessor?.FactsId` (`EmployeeHrFactsEndpoints.cs:317-320`).
  - **VOIDED:** `FactsId` is the voided row X. `PrecedingFactsId` is the reopened predecessor P, or null when none was reopened.
  - **REPLACED is unchanged:** `FactsId` is the substitute Y, `PrecedingFactsId` the voided X.
  - The ADR-026 projection copies `precedingFactsId` already (`EmployeeHrFactsChangedAuditMapper.cs`), so the audit view names P with no mapper change.
- **The audit row also says it (my judgement).** The VOIDED `employee_hr_facts_audit` row is keyed to X. P's change (its end cleared, and the person's next version) has no audit row of its own, so a reader of the per-table trail would otherwise have to infer P from dates.
  - `InsertAuditAsync` gained an optional `Guid? reopenedFactsId` (`EmployeeHrFactsRepository.cs:217-230`).
  - When set, it adds `"reopenedFactsId": "<P>"` to `new_data`. The JSON is built with `SerializeToNode`, the same camelCase options, and one added property.
  - The void passes it through `RecordAsync`'s new optional parameter (`EmployeeHrFactsEndpoints.cs:555-573`).
  - Every other action's audit JSON is unchanged.
  - No new audit action was needed: the CHECK could not take one.
- **The remarks (amended convention):**
  - **The one authorized SharedKernel remark.** `src/SharedKernel/StatsTid.SharedKernel/Events/EmployeeHrFactsChanged.cs:18-24`, the `Action` doc, now says:
    - VOIDED names the voided row in `FactsId` and, in `PrecedingFactsId`, the predecessor it reopened (its end cleared, so it is the open row again), or null when no row was reopened and the person has no open row;
    - for REPLACED, the predecessor (the ACTIVE row that ended on the voided row's start) now ends on the new row's start.
    - Remark only. **G1 did not move:** the Unit suite, G1's literal fact included, passed 2064/2064.
  - **`RecordAsync`'s doc** (`:556-562`) states what `precedingFactsId` names per action, citing R-5a-65 as amended by R-5a-95.
  - **The void route header** (`:258-263`) says the VOIDED event and audit row name the reopened row.

## R-5a-96: 9999-12-31 refused on the PUT and the replace

- **`ValidateValuesAsync` became `ValidateDateAndValuesAsync`** (`EmployeeHrFactsEndpoints.cs:465-497`). It is called before the transaction by the PUT (`:156`) and the replace (`:376`).
- **`effectiveFrom == DateOnly.MaxValue`** is refused in the customs routes' shape: 400 `{ "error": "HR facts validation failed", "fields": [ { "field": "EffectiveFrom", "code": "DATE_OUT_OF_RANGE", "nearestValid": null } ] }`.
- **With a regime in the body, both errors are reported in one 400,** one per field, as before TASK-15012.
  - A refused date skips the agreement read; the regime then gets only the vocabulary check (`UNKNOWN_VALUE`).
  - That is the pre-TASK-15012 shape (`dateError is null ? … : IsOvertimeRegime ? null : "UNKNOWN_VALUE"`). It also withdraws my cycle-1 declared deviation 8.
  - So no `GetByUserIdAtAsync` call ever binds `MaxValue`.
- **Order is unchanged:** 403 scope → 403 self → 428 → 400 date and values → the transaction.
- **Remarks:**
  - the class summary (`:19-22`, "any day, past or future, but the date type's last");
  - the PUT header (`:120-123`);
  - step (4) (`:152-153`);
  - the replace header (`:341-344`);
  - the request body doc (`:668-670`).

**Does `DateOnly.MinValue` (0001-01-01) reach a write path? Yes, two of them. Report only; no change.**
- **How the bindings behave.** The repository binds dates as typed `NpgsqlDbType.Date` parameters. Npgsql's default infinity conversion stores `DateOnly.MinValue` as `-infinity` (`EmployeeProfileRepository.cs:704-719` documents this).
- **Write paths that reach it:**
  - a **PUT create** dated 0001-01-01 when the person has no open row (`InsertAsync`, `effective_from = -infinity`), while the event and the audit JSON say "0001-01-01";
  - a **replace with no predecessor** dated 0001-01-01: the same insert.
- **Paths that cannot reach it:**
  - **supersede, and the replace's close of the predecessor:** each needs a date strictly after an existing start, so never `MinValue`;
  - **in-place update:** writes no date;
  - **reopen:** writes NULL.
- **Read-side effects** (not writes, recorded for completeness):
  - **The GET.** `GET …?asOf=0001-01-01` binds `day` as `-infinity`. The 19 seed rows' finite `DATE '0001-01-01'` start then fails `effective_from <= -infinity`, so that one day reads "not recorded".
  - **The worklist selection.** When the earliest changed day is the seed rows' 0001-01-01, `HrFactsReachStart` returns 0001-01-01 (the guard), and `lo` binds `-infinity`. Every exported month is selected, which is the right answer.
- The seed rows (`init.sql:2783-2798`, `DATE '0001-01-01'`) are untouched.

## R-5a-97 (source half): the remark made exact

`HrBackdateWorklistRepository.cs:233-239`, the `HrFactsChange` remark, now says:
- the write changed a person's resolved membership on some day, "and a month already sent to payroll holds the day before the earliest such day, or a later day";
- the leaving settlement falls "on the last day on it";
- it is "raised for that person's exported months only, every one from the month holding the day before the earliest changed day on, open-ended".

## Also: the replace's today default

No code change. The replace header (`EmployeeHrFactsEndpoints.cs:338-340`) now says: "Omitted, it means today, as on the PUT, so the substitute has started at once and cannot itself be voided; the editor sends the date."

## What changed (line ranges at `bca0b670`)

- **`src/Backend/StatsTid.Backend.Api/Endpoints/EmployeeHrFactsEndpoints.cs`:**
  - `:19-22` (class summary);
  - `:120-123` (PUT header);
  - `:152-157` (PUT steps 4 and 5);
  - `:258-263` (void header);
  - `:317-320` (the void's record call);
  - `:336-344` (replace header);
  - `:376` (the replace's validation call);
  - `:464-497` (`ValidateDateAndValuesAsync`);
  - `:556-573` (`RecordAsync` doc, signature and audit call);
  - `:668-670` (request doc).
- **`src/Infrastructure/StatsTid.Infrastructure/EmployeeHrFactsRepository.cs`:** `:217-230` (the `InsertAuditAsync` doc, the optional parameter and the `reopenedFactsId` key) and `:246` (`newData` written).
- **`src/Infrastructure/StatsTid.Infrastructure/HrBackdateWorklistRepository.cs`:** `:233-239` (R-5a-97).
- **`src/SharedKernel/StatsTid.SharedKernel/Events/EmployeeHrFactsChanged.cs`:** `:18-24` (R-5a-95's authorized remark).

## Gate

Every step ran in the foreground, `-m:2`, one at a time, inside the shared lock via `c3-locked.sh`. Each lock was taken after 0 s. There was no MSB4166.

Logs, all in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad`:
- `t15012c2-build.log`
- `t15012c2-unit.log`
- `t15012c2-demoseed.log`
- `t15012c2-regression.log`
- `t15012c2-openapi.log`

| Step | Result | Expected |
|---|---|---|
| `dotnet build StatsTid.sln -m:2` (15:20:08-15:22:32Z) | **0 errors, 146 warnings**; none in a changed file | 0 / 146 |
| Unit `--no-build` | **2064 / 2064** (G1 included) | 2064 |
| DemoSeed `--no-build` | **180 / 180** | 180 |
| Regression `Category!=Docker` `--no-build` | **186 / 186** | 186 |
| GOLDEN-CHECK `git diff --stat 18eec06b HEAD -- <the five paths>` | **printed nothing** | empty |
| `dotnet run --project src/Backend/StatsTid.Backend.Api --no-build -- --openapi` (15:24:50Z, in the lock) | wrote `docs/api/openapi.json` in this worktree. **No content change:** `git hash-object` = `c3dffc5c…` = `HEAD:docs/api/openapi.json`, and `git diff --quiet` exits 0. I restored the file's timestamp-only modification with `git checkout --`. | — |
| `dotnet build-server shutdown` (in the lock, 15:26:26Z) | shut down | — |

- **No `S150 REGEN (5a c2)` commit:** the spec did not change. The only contract-visible change, the 400 code `DATE_OUT_OF_RANGE`, is an error body; OpenAPI declares only the 200s.
- The tests ran on exactly the committed text: no edit between the build and the commit.

**Expected red (CI only; I did not edit it):** `HrFactsVoidReplaceTests.Void_ScheduledRow_KeepsItVoided_AndReopensThePredecessor_Audited` (`tests/StatsTid.Tests.Regression/Config/HrFactsVoidReplaceTests.cs:108`).
- It asserts the VOIDED event has no `precedingFactsId`. The event now carries the reopened "on" row's id.
- Its docstring (`:68`) says the same.
- Its audit-row assertions read `status` and `version` from `new_data` one property at a time, so the added `reopenedFactsId` does not affect them.

**Not expected to move:**
- `Void_OnlyRow_LeavesNoRow_AndTheNextCreateContinuesTheToken` (`:131`): no predecessor, so `precedingFactsId` stays null and no `reopenedFactsId` is written.
- `Replace_ScheduledRow_EndsThePredecessorAtTheNewDate_Audited` (`:202`): REPLACED is unchanged.
- No test pins acceptance of 9999-12-31 (`git grep` over the HR-facts test files). `FutureDate_Accepted_StoredAsAScheduledRow` uses 2026-12-01.

## Brief contradictions

None of substance.
- **The cited lines** are at the same places or within a few lines:
  - the void's record call was `:316-317`;
  - the event remark `:18-22`;
  - the worklist remark `:233-234`;
  - the replace default `:370`.
- **`EmployeeProfileRepository.cs:704-719`** holds the infinity binding note, as cited.

## Declared deviations

1. **The VOIDED audit row's `new_data` gains a `reopenedFactsId` key** when a predecessor was reopened. The ruling offered it as optional; I judged the per-table audit row needs it (reason above).
2. **The validation helper is renamed `ValidateValuesAsync` → `ValidateDateAndValuesAsync`.** It again reports the date and the regime in one 400, as the PUT did before TASK-15012.

Files: the three ledger files and the one SharedKernel remark R-5a-95 authorizes. No `tests/**`, `docs/**`, `frontend/**` or `docker/**` edit. `docs/api/openapi.json` was regenerated, found byte-identical, and restored.

## Not built / not checked

- **No refusal of `DateOnly.MinValue`** (report only, as ruled). The two write paths that store `-infinity` are named above.
- **No test edits:** TASK-15012-T adds the pins (the `precedingFactsId` of a VOIDED event with a reopened predecessor, the `reopenedFactsId` key, `DATE_OUT_OF_RANGE` on the PUT and the replace).
- **CI-pending (Docker):**
  - the void's event and audit JSON against PostgreSQL;
  - the 400 for 9999-12-31 through the routes.
- **The deadlock class:** not mine (with the owner).

## Found, not fixed

1. **`DateOnly.MinValue` stored as `-infinity`** on a PUT create or a replace with no predecessor dated 0001-01-01 (Low: the event and audit say "0001-01-01" while the row holds `-infinity`; it needs a deliberate date that far back).
   - **The same Npgsql default also shifts the GET's `asOf=0001-01-01` read** against the seed rows' finite 0001-01-01: that day reads "not recorded".
   - **Options:**
     - refuse `MinValue` beside `MaxValue`;
     - or bind the HR-facts dates as text cast to `::date`, the `EmployeeProfileRepository` precedent.
   - Owner or Orchestrator call.
2. **The audit-projection catalog row for `EmployeeHrFactsChanged`** (Orchestrator's): the payload keys are unchanged. The catalog may note that VOIDED now carries the reopened predecessor in `precedingFactsId`.

## Shortcuts taken

None new. The two markers from cycle 1 are unchanged:
- `shortcut(QUAL-BF-009)` at `EmployeeHrFactsEndpoints.cs:208`;
- `shortcut(pending)` at `:540`.
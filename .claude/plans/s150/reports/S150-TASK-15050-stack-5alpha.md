*Saved verbatim by the Orchestrator on 2026-12-08, from the `constraint-validator` agent's final message (run on Opus, R-5a-138).*

I found no FAILs and two FLAGs for the Orchestrator. Both concern how the code is written; neither changes a figure or crosses a boundary.

**In plain words.** The stack stays inside its authorised files and roles. Every commit carries the Opus trailer. It leaves alone the rule engine, payroll, the events, the goldens and the build files. The new day row agrees field for field across the C# record, the API description (`openapi.json`) and the generated frontend types.
- **Flag 1 (for the Reviewer):** the Backend restates a few lines of the shared day-allocation arithmetic instead of calling the shared function for them. The results are the same today, so this is a drift risk, not a wrong figure.
- **Flag 2:** three comment-only edits run a few lines past the line ranges their rulings granted. The agents declared them, but no ruling accepted them.

## FAIL items
None.

## FLAG items (for the Orchestrator)

**FLAG A: item 4, the Backend restates shared arithmetic in places.** The checklist asks this to be reported.
- **The day bound's first check, `SkemaEndpoints.cs:2332-2334`:**
  ```
  var roomBeforeCustom = Math.Max(0m, plannedHours - workedHours);
  var customaryDayCredit = Math.Min(basis.Custom.Credit, roomBeforeCustom);
  var maxHours = roomBeforeCustom - customaryDayCredit;
  ```
  - This is the same arithmetic as `DayAllocation.cs:114-116` (the room, then the custom's credit taken from it). The `Max` line existed at base (`800dbf99`, `:2229`); the custom's credit and the subtraction are new.
  - The brief prescribed this formula (`TASK-15050.md:50`, contract 3).
  - The second check does call the shared function, `DayAllocation.Allocate` (`:2350`), and its result's `CustomCredited` would give the same credit figure.
  - The inputs are rounded the same way on both sides (`RoundBasis`, and `AllocationBalance.Round` = `Math.Round(x, 2)`, round half to even), so the numbers agree today.
- **The child's-sick chain, `SkemaEndpoints.cs:2582`:** `planned - basis.Custom.Credit <= 0m` is a room calculation done in place. The behaviour itself is a declared deviation that R-D64 accepted (`d64.md:20`).
- **`CustomOfTheDay.cs:85-97`:** the kind and paid-mode switch mirrors the engine's `AbsenceRule.CustomHours` (`AbsenceRule.cs:218-227`). The hours come from the shared `CustomaryDayHours.ForDay` (`:101-103`) and the choice of custom from `CustomaryDayPrecedence.Select` (`:156`). The engine's version is `internal`, and the Backend may not reference the rule engine (PAT-005), so this is a mirrored dispatch, not copied arithmetic.
- **`ConsumptionCalculator.cs:116-117` (`CreditBasisOf`):** a one-line copy of `AbsenceRule.cs:194` (an empty basis read as none).
- **Calls the shared functions with no copy:**
  - `DailyNormCalculator.cs:176`, `:218` and `:440` call `MonthNorm.ForDay`;
  - `ConsumptionCalculator.cs:112` calls `PlannedHours.ForDay`;
  - the month read's credited hours go through `QuotaUseDeriver.AllocateDay` (`QuotaUseDeriver.cs:222`), which calls `DayAllocation.Allocate`.

**FLAG B: item 1, three comment-only edits past their granted lines.** Each was declared, but no ruling accepts it.
- **`ApprovalEndpoints.cs:1401-1404`:** W2d-9 granted `:1398-1400`.
- **`EntitlementMapping.cs:31` and `:33`:** W2d-9 granted `:40-43`. The changes are "REAL per-day norm" → "planned hours" and "exactly three" → "exactly two"; the second follows from removing a list item.
- **`EmployeeHrFactsRepository.cs:13`:** R-5a-142 granted "that one method only" (`r5a142.md:21`). The edit changes "The two reads" to "The reads".

Every hunk is comment lines only, checked commit by commit in `f19b55ee` and `ad2ab6b5`. Where they were declared:
- `TASK-15050-report.md:127`;
- `TASK-15050-fix-c1-report.md:44`;
- `docs/sprints/SPRINT-150.md:6266`.

R-D64 accepted only the behaviour deviations (`d64.md:19-23`).

## PASS items

**AGENTS.md checks 1-9: PASS.**
1. No `using StatsTid.RuleEngine` is added anywhere. The only `using` lines added are in `CustomOfTheDay.cs:1-4`: Npgsql, Infrastructure, SharedKernel.
2. Nothing under `src/RuleEngine` changes.
3. No `http://` is added in `src`.
4. No new event type.
5. No new `Map*` endpoint.
6. No JWT or claims code changes in `src`.
7. Every file is in scope (item 1).
8. No `FindFirst` is added.
9. The markers have the right form (item 7).

**1. Files within authorisation: PASS, apart from FLAG B.**
- **`backend-infrastructure` stayed in `src/**`.** Its commits `f19b55ee`, `ad2ab6b5` and `15e583f2` touch no file outside `src/`. Each file and its source:
  - `SkemaEndpoints.cs`: PLAN `:166` and `:749`, `TASK-15050.md:81`; R-5a-142 items 1-2 (`ad2ab6b5`); R-5a-144 item 3 (`15e583f2`).
  - `SkemaResponses.cs`: `TASK-15050.md:84`; R-5a-144 item 3 (`r5a144.md:21`).
  - `DailyNormCalculator.cs`: PLAN `:176`, `TASK-15050.md:82`.
  - `ConsumptionCalculator.cs`: PLAN `:173`, `TASK-15050.md:83`.
  - `QuotaUseDeriver.cs`: PLAN `:181`, W2d-1. The diff adds a `customHours` parameter to `DeriveDay` and extracts `AllocateDay`; the extraction is declared at `TASK-15050-report.md:124`.
  - `CustomOfTheDay.cs` (new): W2d-1, "one new file under `Services/`" (`S150-W2d-adjudication.md:24`).
  - `Program.cs`: PLAN `:183`, W2d-1. The diff is the registration at `:475` and the remark.
  - `CustomaryDayRepository.cs`: PLAN `:182`, W2d-1. The diff is one `(conn, tx)` overload (`:51`) sharing the SQL text `ByOrgSql` (`:31`).
  - `EmployeeHrFactsRepository.cs`: R-5a-142 item 2. The diff is `GetOverlappingAsync` (`:63`), plus FLAG B's one word.
  - `ApprovalEndpoints.cs` and `BalanceEndpoints.cs`: W2d-9 and R-5a-142 item 3. Both commits' hunks are comment lines only; I counted 0 non-comment changed lines in each.
  - `EntitlementMapping.cs`: W2d-9 (`:40-43`), comment lines only.
- **`test-qa` stayed in `tests/**`, plus one file.**
  - Its commits `3dbd315d`, `5158274d`, `c60a41d2`, `2d4e56be`, `f603ee22`, `1ac4b35b`, `497cc357` and `f980acd8` touch 16 files, all under `tests/` (source: PLAN `:750`; `day-allocation-cases.json` also PLAN `:205`).
  - The one file outside `tests/` is `dayAllocationParity.test.ts`, changed in `f980acd8` only. The change adds two ids (`:141-142`) and moves the count from 25 to 27 in two places. Source: the grant at `SPRINT-150.md:6598` and `:6607`.
- **`ux` stayed in `frontend/**`.** Its 13 commits touch only `frontend/`. Each file and its source:
  - `SkemaGrid.tsx`, `ManagerSkemaGrid.tsx`, `SkemaPage.tsx`, `useSkema.ts`, `useBalanceSummary.ts`, their tests and `dayAllocationParity.test.ts`: `TASK-15052.md:69-71`.
  - `SkemaDayPanel.tsx` and its two test files: R-5a-144 item 4 and R-5a-146 NOTE 5.
  - `types.ts`: R-5a-144 item 7.
  - `e2e/skema-registration.spec.ts`: R-D66 (`d66.md:35`) and R-5a-144 item 7.
  - `lib/api-types.ts`: `TASK-15052.md:72`, by `gen:api` only.
- **Declared deviations that pass (test-fixture shape only):**
  - the 7 sibling SkemaPage fixtures gain `days`, `creditedHours` and `flexDailyCreditCapHours: null`;
  - `BalanceSummary.test.tsx`'s `computeMonthFlexDelta` block adds a `days` input. That function lives in `useBalanceSummary.ts:96`.
- **The Orchestrator's commits:**
  - `d1c709ff` and `68e6a3bf` change only `docs/api/openapi.json`;
  - `753325dd` changes comment text only, in two test files (R-5a-146 NOTE 4);
  - the three merges are clean: `git show --remerge-diff` is empty for `2cdc1fb7`, `a2aa3e31` and `94517b88`.
- **Never touched:** `*.sln`, `*.csproj`, `docker/**` and `tools/**` have no changes. Under `docs/**` only `openapi.json` changes, and only in the REGEN commits. `api-types.ts` changes only in `49c32dd8` and `eddc2932`.

**2. Commit trailers: PASS.** Every commit has exactly one trailer, `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. The role models are in `.claude/agents/*.md`. All commits are dated 2026-12-07 23:23 to 2026-12-08 07:49 (+01:00), before R-5a-138's reset at 12:00.

| Commits | Role, its model | Trailer | Result |
|---|---|---|---|
| `f19b55ee`, `ad2ab6b5`, `15e583f2` | backend-infrastructure, opus | Opus 5.5 | PASS |
| the eight test-qa commits | test-qa, sonnet; Opus by R-5a-138 | Opus 5.5 | PASS |
| the thirteen ux commits | ux, sonnet; Opus by R-5a-138 | Opus 5.5 | PASS |
| `d1c709ff`, `68e6a3bf`, `2cdc1fb7`, `a2aa3e31`, `94517b88`, `753325dd` | Orchestrator, Opus 5.5 | Opus 5.5 | PASS |

**3. Events: PASS.** Nothing under `src/SharedKernel` changes. `src/Infrastructure/StatsTid.Infrastructure/EventSerializer.cs` is unchanged. No `DomainEventBase` or `_eventTypeMap` line appears in the diff.

**4. Dependency rules: PASS, except FLAG A.** No project file changes, nothing in SharedKernel or the rule engine changes, and the rule engine is untouched.

**5. Payroll boundary: PASS.** The diff stat over `src/Integrations` and `src/RuleEngine` is empty.

**6. Golden and frozen files: PASS.** The diff stat prints nothing, and all five paths exist at the tip, so the check could have failed.

**7. Shortcuts: PASS.**
- **Retired:** `shortcut(QUAL-BF-001)` in `SkemaEndpoints.cs`, as contract 3 requires. It is registered at `quality-finding-register.md:408`.
- **Added, as expected:** `shortcut(pending)` at `ConsumptionCalculator.cs:274`. `scratchpad/merge15050-docs.js:8-10` rewrites it to `shortcut(F12)`.
- **Restated:** `shortcut(F12)` at `DailyNormCalculator.cs:261-263`. The trigger now uses W2d-10's wording; the F12 row is at `performance-finding-register.md:40`.
- **Added then removed:** a per-day `shortcut(pending)` that `f19b55ee` added at `SkemaEndpoints.cs:737`, which `ad2ab6b5` removed as R-5a-142 ruled. The net change is none.
- **Suppressions:** one `#pragma warning disable CA2100` was added, at `SkemaDayAsPayCountsItTests.cs` (`ExecAsync`). Its stated reason is "each sql is a literal at its call site; values flow through parameters (QUAL-073)", the same as at `PayInputsLockCensusTests.cs:1118`. No `[SuppressMessage]`, `eslint-disable` or `@ts-ignore` was added.

**8. ADR-040 D7, no employment dates: PASS.**
- `SkemaDayRow`'s members (`SkemaResponses.cs:109-116`) are a calendar-day `Date`, decimal and boolean figures only.
- `SkemaAbsenceRow.CreditedHours` (`:59`) is `decimal?`.
- The 422 body (`SkemaEndpoints.cs:2364-2374`) adds `customaryDayCredit`, `plannedHours` and `workedHours`, all decimals. Its `date` is the request's own date, as before.
- The only exception text added is the fixed sentence at `CustomOfTheDay.cs:94-96`. No log call is added.

**9. The contract: PASS.** The record (`SkemaResponses.cs:109-116`), `openapi.json:10692` and `lib/api-types.ts:7012` agree on all seven members: `date` is a date string; `plannedHours`, `customaryDayHours` and `flexDailyCreditCapHours` are nullable numbers; `closureDay`, `customaryDay` and `onFlexScheme` are booleans; all seven are required. `creditedHours` and `days` also agree. `useSkema.ts:11` derives the type from the generated file, not a hand copy.

**10. Frontend conventions: PASS.**
- **No raw enum or type code on screen.** No `kind` or type code is rendered; the alerts use Danish labels.
- **Every new string is Danish**, for example:
  - `SkemaGrid.tsx:58` "Kutymefridag / lukkedag";
  - `:61` "ikke flex";
  - `:938` "Ikke på flexordning i denne måned…";
  - `SkemaDayPanel.tsx` "ikke flex";
  - the four 422 sentences in `SkemaPage.tsx`.
- **No CSS file changed.** Every class the added lines use exists: `metaHint` at `SkemaDayPanel.module.css:76`, and each `SkemaGrid` class was checked against `SkemaGrid.module.css`.

**11. Test labels and mutation ids: PASS.**
- **A sample of 13 facts, each carrying an S150 label:**
  1. `TeamOverviewAggregateTests.cs:1157` (R-D65)
  2. `TeamOverviewAggregateTests.cs:1178/1201` (R-D65)
  3. `ScreenMonthNormTests.cs:152` (R-D64)
  4. `YearOverviewTests.cs:1208` (R-D64)
  5. `SkemaDayAsPayCountsItTests.cs:372` (R-5a-142)
  6. `SkemaDayAsPayCountsItTests.cs:667/679` (R-5a-144)
  7. `SkemaDayAsPayCountsItTests.cs:699/711` (R-5a-144)
  8. `SkemaDayAsPayCountsItTests.cs:736/746` (R-5a-144)
  9. `SkemaDayAsPayCountsItTests.cs:758/772` (R-5a-144)
  10. `SkemaPage.test.tsx:561` (R-5a-146 NOTE 2)
  11. `SkemaDayPanel.test.tsx:136` (R-5a-146 NOTE 5)
  12. `SkemaGrid.test.tsx:947` and `:963` (TASK-15052)
  13. `ManagerSkemaGrid.test.tsx:79` (TASK-15052)

  The other facts in `SkemaDayAsPayCountsItTests` and `ScreenParityTests` carry the label at class level (`:21`, `:43`).
- **Each mutation id is defined once in its series:**
  - 15050-T: L-1 to L-17. L-12 is defined in the pin report and only referenced in the fix report.
  - 15052: L-1 to L-23 and W-1.
  - The plan's own ids: M-31 to M-34.

**12. No secrets: PASS.** The only key-like value is the test `DevSigningKey` at `SkemaDayAsPayCountsItTests.cs:55`. It is the existing dev constant already used in at least 5 other test files at `800dbf99`.

**13. No stray files: PASS.**
- Only two files are added, `CustomOfTheDay.cs` and `SkemaDayAsPayCountsItTests.cs`, and both are authorised.
- The smallest changed file at the tip is 1,923 bytes, so none is empty.
- No `.new`, `.bak`, `.orig`, probe or scratch path was committed.

## Brief contradictions
- **The api-types path:** the brief names `frontend/src/api-types.ts`, which does not exist at `94517b88`. The generated file is `frontend/src/lib/api-types.ts`; I checked that one.
- **Where the W2d rulings are:** a search for "### W2d-" in `PLAN-s150.md` finds nothing. The rulings are in `.claude/reviews/S150-W2d-adjudication.md:37-237` and pasted into `TASK-15050.md:633+`.
- **W2d-9's grant is wider than the brief says:** it also grants comment lines in `EntitlementMapping.cs:40-43` (adjudication `:148`), which the brief does not mention.

## Observed, not in checklist
- **The e2e test copies the holiday calendar:** `frontend/e2e/skema-registration.spec.ts:72-95` re-implements `DanishCalendar`'s Easter-based holiday list in TypeScript. R-D66 granted it, but it will drift if the calendar changes.
- **A Backend-internal copy:** the month read's worked hours (`SkemaEndpoints.cs:617-621`) repeat `QuotaUseDeriver.cs:413-415`'s max(project hours, interval hours) rather than calling it.
- **A type code can reach a new note:**
  - `SkemaGrid.tsx:774` falls back to the raw row key;
  - an absence type no catalog offers is already labelled by its code (`useSkema.ts:1148`, unchanged);
  - so such a code can now appear in the new "medregnet" sentence at `SkemaGrid.tsx:962`.
- **The cap's null days:** `flexDailyCreditCapHours` is null on days no dated record covers (`SkemaEndpoints.cs:766`), the same coverage pattern `consumptionBasis` already serves. R-5a-142 item 3 discussed this; no new date member is added.

verdict: PASS

# TASK-15001 report (data-model, verbatim; branch `worktree-agent-a5837fbe9ce3e7e9f`, tip `c0e38e31`, on master `289ec6ff`)

**Branch / tip:** `worktree-agent-a5837fbe9ce3e7e9f`, commit `c0e38e31`. Not merged.

**First action:** HEAD was `5b557e1e`, behind local master `289ec6ff`. I fast-forwarded to `289ec6ff`.

**What changed** (all additive, nothing required)
- `docker/postgres/init.sql:1885-1886`: `pending_used_delta DECIMAL NOT NULL DEFAULT 0` in the `entitlement_balances` CREATE TABLE, with a one-line comment.
- `Models/EntitlementBalance.cs:12-19`: `public decimal PendingUsedDelta { get; init; }`. It is not `required` and defaults to 0, so existing constructions compile unchanged.
- `Events/EntitlementBalanceRevalued.cs`: remarks rewritten for `UsedDelta` (0 in a settled year, R25) and `TriggeringProfileEventId` (R26). The new members are listed below.
- `Events/BackdateWorklistRowCreated.cs:51`: the vocabulary remark gains `SKEMA_SAVE`.
- `Events/PayrollExportGenerated.cs` and `Events/RetroactiveCorrectionRequested.cs`: `using StatsTid.SharedKernel.Models;` plus `ClippedAbsences`.

**Members exactly as built**
- `EntitlementBalanceRevalued.TriggerKind`: `string`, non-positional, not required.
  - It is a get/init property with a private backing field defaulting to `"PROFILE_CHANGE"`; the init setter maps a null to that default.
  - A stored event with no `triggerKind` key keeps the default, so it reads `PROFILE_CHANGE`. A JSON null reads the same.
  - Values the writers use: `PROFILE_CHANGE`, `SKEMA_SAVE`, `SETTLEMENT_REVERSAL` (R-D2).
- `EntitlementBalanceRevalued.WithheldUsedDelta`: `decimal?`, init, null by default. Null in an open year and on earlier events.
- `EntitlementBalanceRevalued.PendingUsedDeltaAfter`: `decimal?`, init, null by default.
- `EntitlementBalance.PendingUsedDelta`: `decimal`, init, default 0.
- `PayrollExportGenerated.ClippedAbsences` and `RetroactiveCorrectionRequested.ClippedAbsences`: `IReadOnlyList<ClippedAbsence>?`, init, null by default.
  - The remark says that for unpaid leave `Credited` is hours taken off the norm, not paid credit.
  - The serializer already writes with `WhenWritingNull`, so these keys are absent when null.

**Catalog-row text (contract item 6)**
- `EntitlementBalanceRevalued`: scope, organisation resolution, subject and mapper kind are unchanged (TASK-15003 owns the mapper). New payload keys to add:
  - `triggerKind` (always present; `PROFILE_CHANGE` on old events);
  - `withheldUsedDelta` and `pendingUsedDeltaAfter` (present only for a settled-year rewrite).
- `PayrollExportGenerated` and `RetroactiveCorrectionRequested`: one optional payload key, `clippedAbsences`, a list of `{date, absenceType, stored, credited}`, present only when some row was clipped. Scope, organisation, subject and mapper kind are unchanged.
- Whether the two existing mappers project the new keys is a decision for TASK-15003 and the payroll task, not for this change. The current mappers do not know them.

**`EventSerializer` check:** `EntitlementBalanceRevalued` is already in the type map (`EventSerializer.cs:75`). No new event type was added, so no entry is needed.
- Options are camelCase with `DefaultIgnoreCondition = WhenWritingNull`, which suits the optional members.
- The file was not edited.

**Censuses**
- Constructions (`git grep` of the brief's pattern):
  - `new EntitlementBalanceRevalued`: 2 (`EmployeeProfileEndpoints.cs:2281`, `Adr032BackfillFeriedageTests.cs:133`).
  - `new EntitlementBalance` (matched with `\b`): 4 (`TxContractTests.cs:956`, `SkemaProjectionAtomicTests.cs:159`, `:262`, `:358`).
  - `new PayrollExportGenerated`: 2 (`PayrollExportService.cs:385`, `AuditPayloadFormatPinTests.cs:118`). The other hits were `new PayrollExportGeneratedAuditMapper()`, which the pattern's prefix match caught.
  - `new RetroactiveCorrectionRequested`: 11 hits (the service at `RetroactiveCorrectionService.cs:476`, and tests in `Sprint5ModelTests`, `Sprint11Tests`, `AuditProjectionCrossProcessTests`), counting the `...AuditMapper()` ones.
  - Class (b): none needed an edit, because every new member is optional. The full file list is not exhaustive per line.
- Second census (`pending_used_delta|PendingUsedDelta|ClippedAbsences|TriggerKind`):
  - Mine: `init.sql:1886`, `EntitlementBalance.cs`, `EntitlementBalanceRevalued.cs`, and the two export events.
  - Pre-existing: `BackdateWorklistRowCreated`'s own `TriggerKind`, the `WorklistTriggerKinds` uses, and TASK-15000's `ClippedAbsences` in the Rule Engine, the Models and the tests.
  - Nothing unclassified.
- `entitlement_balances` in `init.sql`: exactly one hit, the CREATE TABLE. There is no legacy `ALTER` block and no second place.

**Measured:** build 0 errors, 146 warnings, the same as the baseline of 146.

**Brief contradictions:**
- The brief gives `EntitlementBalanceRevalued.cs:26` for `TriggeringProfileEventId`; one place says `:25`. The code had it at `:25` before my edit. This is cosmetic.
- No other brief claim about existing code was wrong.

**Declared deviations**
- `TriggerKind` is a non-nullable `string` with a default, not a `string?`. The brief says "nullable", but also that a stored event without it reads `PROFILE_CHANGE` and that the mechanism is mine. A nullable member would hand every reader a fallback to write. The G1 builder, the stored read and a JSON null all behave as specified.
- `ClippedAbsences` is `IReadOnlyList<ClippedAbsence>?`, not `List<>`. That matches the immutability rule (PAT-001) and the `IReadOnlyList` already on `EntitlementBalanceRevalued.Replacements`.

**Not built / not checked**
- No repository read or write of the new column, no audit mapper changes, no `SKEMA_SAVE` constant. These belong to TASK-15003 and the payroll task.
- No history of pending changes, as the brief says.
- I wrote no tests (TASK-15001-T does).
- I did not run the throwaway-PostgreSQL apply of `init.sql` and the demo seed (a hint), so the schema change is **unverified locally**. The edit is one added column with a default.
- Docker facts did not run.

**Found, not fixed:** nothing.

**Shortcuts taken:** none.

**Gate results**
- Build: 0 errors, 146 warnings.
- Unit: 1897 passed, 2 failed (1899 total).
  - The brief expected only G1 red. Both failures are in `G1EventSerializerGoldenTests`. One is the serialize-equals-literals fact; the other is the "read the literals and write them again" round-trip fact, which fails against the same committed file. Both are the expected G1 move.
  - Re-capture is TASK-15001-T's, so I did not touch the test or the golden.
- Regression (`Category!=Docker`): 185 passed, 0 failed.
- DemoSeed: 180 passed, 0 failed.
- GOLDEN-CHECK: the diff stat of `289ec6ff` to HEAD over the goldens, PayPin and `99-demo-seed.sql` prints nothing.

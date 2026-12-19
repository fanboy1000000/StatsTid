*Saved verbatim by the Orchestrator on 2026-12-14, from the `constraint-validator` agent's final message (on `d4bd9613..0064a0cf`). PASS. The FLAG is accepted: `Segmentation/PlanInputs.cs` is granted by the plan's ledger row ("extended into Segmentation/PlanInputs.cs, cross-domain authorized") and R-D72 W2e-9.*

Stack C passes all nine checks and the extra checks, with no FAIL. I read the full source diff `d4bd9613..0064a0cf` and grepped the tests diff. I did not read the three agent reports or the test bodies, and I did not build or run anything.

## FAIL
None.

## FLAG
- **The scope list says `PlanInputs.cs` but names no namespace.** The changed file is `src/SharedKernel/StatsTid.SharedKernel/Segmentation/PlanInputs.cs`. It adds `FlexCapException` to `FrozenPiece` and matches the ruled scope. It is not under `src/Integrations`, so a literal reading of "payroll-integration scope" could trip on it. Only the Orchestrator's list makes it clearly in scope.

## PASS
1. **PAT-005:** No `using StatsTid.RuleEngine` appears in any added line in `src` or `tests`. The payroll side sends `flexCapException` to the engine in the timeline call body, in the new `TimelinePieceBody` record in `PeriodCalculationService.cs`.
2. **No RuleEngine change and no database types there:** The changed-file list contains no path under `src/RuleEngine`. The only non-`src`, non-`tests` entries are none, so no other file changed.
3. **No hardcoded URLs:** The added lines contain no `http://` and no `localhost:`, in `src` or `tests`.
4. **DEP-003 (events):** No `DomainEventBase` subclass is added. `PayrollExportGenerated` and `RetroactiveCorrectionRequested` changed by one comment line each.
5. **ADR-007 (routes):** No `MapGet`, `MapPost`, `MapPut` or `MapDelete` is added. `Program.cs` gains only one `AddSingleton` and its remark (5 added lines).
6. **No anonymous types:** No anonymous types or `new {` appear in added `src` lines, and none are used in JWT claims. The timeline piece is a named record.
7. **Scope:**
   - **TASK-15061 files:** The changed files are `PeriodCalculationService.cs`, `IFlexCapExceptionReader.cs`, `PostgresFlexCapExceptionReader.cs`, `Program.cs` and `Segmentation/PlanInputs.cs`.
   - **Remark files:** `PeriodCalculationResult.cs` has the `OFF_SCHEME` comment extended by one line pair. `PayrollExportGenerated.cs` and `RetroactiveCorrectionRequested.cs` each have one `<summary>` comment line replaced. All three are `///` lines only.
   - **TASK-15061-T:** Every changed file is under `tests/**`, including the G1 and G4 `.golden` files.
8. **FAIL-001:** No `.FindFirst` appears in the added lines.
9. **PAT-032:** No `shortcut` comment appears in added `src` or `tests` lines.

**Extra checks**
- **Trailers:** TASK-15061 (`4d7b5292`, `2d73c345`, `90b71447`, `69c646b8`) is signed Claude Opus 5.5. TASK-15061-T (`a816649d`, `41d945c8`, `f9386540`, `17232f99`, `0064a0cf`) is signed Claude Sonnet 5.5. None differ.
- **Reader is read-only:** `PostgresFlexCapExceptionReader.cs` runs one `SELECT EXISTS ... FROM flex_cap_exceptions WHERE ... status = 'ACTIVE'`. It has no `INSERT`, `UPDATE`, `DELETE` or `FOR UPDATE`, takes no lock, and opens its own connection with no transaction.
- **No shim or exclude artifact:** No path matching `.git`, `exclude` or `shim` is in the diff, and the only non-`.cs` test files are the two goldens.

## Observed, not in checklist
- `PeriodCalculationService.cs` has a `RequireFlexCapExceptionReader` guard that throws when the reader is not registered. It follows the existing customary-day reader precedent, and I saw no problem.

## Brief contradictions
None.

Relevant paths, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15061\src`:
- `Integrations\StatsTid.Integrations.Payroll\Services\PostgresFlexCapExceptionReader.cs`
- `Integrations\StatsTid.Integrations.Payroll\Services\IFlexCapExceptionReader.cs`
- `Integrations\StatsTid.Integrations.Payroll\Services\PeriodCalculationService.cs`
- `Integrations\StatsTid.Integrations.Payroll\Program.cs`
- `SharedKernel\StatsTid.SharedKernel\Segmentation\PlanInputs.cs`
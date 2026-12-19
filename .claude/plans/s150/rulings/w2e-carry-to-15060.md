# Carried to TASK-15060 from the TASK-15054 stack (R-5a-154 item 6)

Read this with TASK-15060's brief at dispatch; its dispatch ruling names it.

## C-1: `EXCEPTION` must reach the served outcome in the same change

- **Why.** TASK-15060 adds `EXCEPTION` to the cap-state list of `payroll_export_records_balances_paired` (`init.sql`, both places). Since TASK-15054, the Backend serves the cap state to the screens as `FlexOutcomeInfo.CapState`, with `[AllowedValues]` copied from that CHECK (`src/Backend/StatsTid.Backend.Api/Contracts/BalanceResponses.cs`, about `:118` after `3232ee3f`). The Backend restates the column's meaning in `src/Infrastructure/StatsTid.Infrastructure/FlexLedgerReadRepository.cs` (ADR-034 D4).
- **The order.** In the same change that admits `EXCEPTION` in the CHECK:
  - add `EXCEPTION` to `FlexOutcomeInfo.CapState`'s `[AllowedValues]`;
  - restate its meaning in both files' remarks;
  - regenerate the OpenAPI and the frontend types (REGEN).
- **Otherwise** the runtime serves `capState: "EXCEPTION"` outside the published enum, and the generated TypeScript union is wrong.
- **The guard.** From the TASK-15054 stack's fix pass (R-5a-154 item 2), the spec-runtime matcher also checks a populated `flexOutcome`, so the drift goes red after the REGEN. Run it.
- **Files:** these are outside TASK-15060's ledger row today. Its dispatch ruling grants them, or routes them to a paired task.

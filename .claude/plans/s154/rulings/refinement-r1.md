# S154: the Orchestrator's rulings on refinement r1

2026-12-23. These answer the refinement's section "Needs a ruling from the Orchestrator".

1. **The two events without a mapper** (`ReportingLineManagerDeactivated`, `FallbackTraversalWarning`) stay off the audit page. The catalogue lists both as "not shown", with the reason: the first follows from a deactivation that is itself audited, the second is a warning and changes nothing. ADR-027 gets one sentence saying so.
2. **Bulk import:** one audit row per moved person, plus the summary row. Without it the page cannot say who was moved.
3. **A used project code answers 409** with a Danish text. The create path is being rewritten anyway.
4. **TASK-15400, new, first:** CI runs the regression tests as ten parts. Of 180 minutes in S153's CI-4, 28 were tests and 152 were starting a fresh database for almost every test. The larger gain, one database server per part with a copied template, is a separate finding and not in this task.

Open with the owner: question 1 (blank days ahead) and question 2 (what the leader sees).

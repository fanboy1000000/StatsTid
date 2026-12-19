# W2e carry to TASK-15061 and TASK-15061-T (from the TASK-15091 stack's Step 5a, R-5a-159)

- **C-1 (R-5a-159 item 7), to TASK-15061.** Payroll sets `flexCapException` on each timeline piece from the month: true on **every** piece of an exception month, never filtered by a leaver's cutoff or by any other per-piece condition.
  - **Why:** the engine compares every piece holding a day of the period (`RuleRegistry.cs:534-545` at `cc124cc4`) and refuses a disagreement with a 400: "Every piece holding a day of the period must carry the same FlexCapException."
  - A leaver's piece inside the period but after the cutoff is compared too, although its days are not evaluated.
  - **The wire key** is `flexCapException` (camelCase; `bool?`; null or absent means no exception).
- **C-2 (R-5a-159 item 8), to TASK-15061-T.** One Docker fact: a month without an exception, posted with **no** `flexCapException` key in the piece bodies, gives today's result. This proves the JSON-absent form at the route; the engine's unit facts prove only a null on the object.

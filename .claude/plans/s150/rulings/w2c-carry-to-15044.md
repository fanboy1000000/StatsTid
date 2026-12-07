- **Carried to TASK-15044 / TASK-15044-T, binding at their dispatch** (from R-5a-139 on the TASK-15043 stack).
  - **Item 6 (Fable NOTE 1, unproven): an off-scheme month chained from a non-zero closing.**
    - **The case:**
      1. June is exported at +5.
      2. HR takes the person off the scheme from 1 July.
      3. July is exported before June is corrected.
    - **Until TASK-15044 merges:** July opens `CHAINED` 5 while wholly off the scheme, so the CHECK (`init.sql:4914-4917`, `OFF_SCHEME` requires 0 and 0) refuses the insert with a raw 500.
    - **After TASK-15044:** June's stored stretches (day after = 1 July ON) differ from the timeline cut to June's window (1 July OFF), so the walk must refuse July with `payroll-prior-month-stale`, naming June.
    - **TASK-15044-T pins that order as a named refusal**, the record unwritten.
  - **The same-hash re-export compare now covers the nine recorded flex columns** (R-5a-139 item 1). TASK-15044's walk and that compare must not contradict each other. A month refused as stale by the walk is never answered 200 as a same-hash no-op first; state the order of the two checks.

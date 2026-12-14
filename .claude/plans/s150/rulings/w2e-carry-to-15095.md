# W2e carry to TASK-15095, HR's flex-cap exception screen (from TASK-15062's Step 5a, R-5a-160)

- **C-1 (R-5a-160 item 10).** HR's screen chooses the month freely: past, current or future, unsubmitted months included.
  - **Why:** the manager's team overview offers the action only on a row it can open, a month the employee has submitted (R-5a-160 item 1). HR's screen is the route for every other month.
  - **Reuse:** `frontend/src/components/FlexCapExceptionAction.tsx`, which takes `employeeId`, `year` and `month`.
  - **It reveals no withheld figure** (owner ruling OQ-5): the exception is a decision, not a figure.

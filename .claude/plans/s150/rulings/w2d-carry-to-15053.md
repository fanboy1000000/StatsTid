# Carried to TASK-15053 from the TASK-15050 stack

Read this with TASK-15053's brief at dispatch; its dispatch ruling names it.

## C-1: `fullDayNormAtMonthEnd` can mislead under office hours

- **What it is.** The Skema month read serves `fullDayNormAtMonthEnd`, a month-end display scalar (`SkemaEndpoints.cs`, the month GET). `BalanceSummary.tsx` uses it as "a full day" when it turns hours into days.
- **The problem** (TASK-15050's report, "Found, not fixed"; R-D64). Under the office-hours credit basis, a day's planned hours (the window, e.g. 3.75 h at half time) differ from the norm share (3.70 h). Since W2d, the screens count a day by its planned hours and norm separately, per day. A month-end scalar can then disagree with the day the employee looks at, for example 3.70 against 3.75.
- **The order.** When TASK-15053 reworks `BalanceSummary.tsx`, decide what "a full day" means on that card. Either:
  - read it from the served per-day figures (`days[]`: `plannedHours`; the norm row); or
  - keep the scalar and label it as the month-end norm share.
  
  Say which in the report. A figure computed one way must not be labelled as the other.

## C-2: the day panel's off-scheme figure (done in the TASK-15050 stack)

- No action. Recorded so the brief's reader knows the day panel now uses the grid's arithmetic (`computeDayDiff`, R-5a-144 item 4) and shows "ikke flex" (R-5a-146 NOTE 5). TASK-15053's flex screens should not re-derive a day's difference.

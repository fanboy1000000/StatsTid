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

# Carried to TASK-15053 from the TASK-15054 stack (R-D70; R-5a-154)

## C-3: the served outcome is one nested member, `flexOutcome`

- **What the screens read.** TASK-15054 serves the latest recorded month's flex outcome as **one nested member, `flexOutcome`** (`FlexOutcomeInfo`), on the balance summary's root and on each team-overview row. It is not eight flat fields. R-D70 accepted this.
  - Its members: `capState`, `capRemovedHours`, `exitKind`, `exitDate`, `exitForfeitedHours`, `exitDeficitHours`, `minusCapBreachHours`, `dailyCapExcessHours`.
  - The meanings and null rules are in `.claude/plans/s150/reports/TASK-15054-report.md`, "The served figures".
- **When it is null:**
  - on the summary, exactly when `flexBalance` is null;
  - on the team overview, unless `flexBalanceState` is `recorded`.
- **After `gen:api`,** the typed mocks need the member: `BalanceSummary.test.tsx:24`, the `BalanceSummaryData` mocks in `SkemaPage.test.tsx`, `TeamOversigt.test.tsx:128` and `TeamRowDetail.test.tsx`.

## C-4: show removed hours whenever there are any, never keyed on the cap state (R-5a-154 item 1)

- **Why.** The cap state is the month's **last** cap test alone. The engine gives each stretch on the scheme its own cap test and keeps the last one's state, but it sums the removed hours over all of them (`FlexBalanceRule.cs`).
  - **The case.** A person is off and back on the scheme in one month. The first stretch is capped (10 h removed); the second ends within the cap. The record holds `WITHIN_CAP` with `capRemovedHours` 10.
  - With a cap lifted mid-month, `NO_CAP_CONFIGURED` with 10 removed is possible too. `OFF_SCHEME` always has 0.
- **The rule.** The screen shows the removed hours whenever `capRemovedHours > 0`, whatever `capState` says. Words such as "Ingen flexgrænse" describe the last test only, and must never stand where removed hours exist.
- **The words for removed hours.** Removed hours can mix forfeited and paid-out hours, when a cap's 1:1 payment setting changes mid-month. Name them as removed at the cap ("fjernet ved flexgrænsen"), not as "forfeited", unless the state and the month leave no doubt. Report the Danish wording you choose.
- **A leaver's exit:** the screen names the month, never the day (W2d-14). `exitDate` is null for `LEAVER`.

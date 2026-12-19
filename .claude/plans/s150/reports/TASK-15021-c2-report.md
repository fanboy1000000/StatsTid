*Saved verbatim by the Orchestrator on 2026-12-02, from the `rule-engine` agent's final message (Step 5a cycle 2).*

TASK-15021-REPORT (Step 5a cycle 2)

Both warnings are fixed and the doc sentence is added, in commit **`a022e9b6`** on top of `00d2c0d2`. The gate is green. The commit touches only the calendar files, follows ruling R-5a-118, and adds no test file. Not merged, not pushed.

**1. Office-hours window refusal (Codex warning 1), `src/SharedKernel/StatsTid.SharedKernel/Calendar/PlannedHours.cs:99-118`, check at `:105-107`**
- A window is now refused unless its start and its end each fall on a whole minute, with no seconds or fractions of a second, and it ends after it starts.
- Codex's 08:00:30–16:00:30 is now refused instead of crediting 8.00. The window's length is computed in whole minutes only after that check.
- The message still names the weekday and the window. It now shows fractions of a second when an endpoint has them, for example `08:00:00.5-16:00:00`. The parameter name is still `officeHours`.
- I updated the remarks that describe this refusal (`:36-39`, `:64-65`).
- I checked with a scratch program outside the repo. These are all refused:
  - 08:00:30–16:00:30;
  - 08:00:30–16:00;
  - a start or end off a whole minute by a fraction of a second;
  - an equal start and end;
  - an inverted window.

  Every earlier R-D36 value still holds.

**2. Month-norm sum at the top of the date range (Codex warning 2), `src/SharedKernel/StatsTid.SharedKernel/Calendar/MonthNorm.cs:47-55`, loop at `:51-52`**
- `ForDays` now counts day numbers instead of stepping a date forward, so a run ending on 9999-12-31 never steps past the last valid date.
- Nothing else changes: both ends are included and a run that ends before it starts sums to 0. The remark at `:45-46` says so.
- Checked:
  - a single day on 9999-12-31 gives 7.40;
  - the last week of 9999 gives 37.00;
  - the first valid date, 0001-01-01 (Nytårsdag), gives 0;
  - an empty run ending on the last date gives 0;
  - June 2026 is still 162.80.

**3. Supplement windows on a holiday (Fable note), `src/SharedKernel/StatsTid.SharedKernel/Calendar/DanishCalendar.cs:105-106`**
- Added to `SupplementWindowFrom`'s doc comment: "The answer reads the date alone, so when the date is also a søgnehelligdag (5 June 2028 is 2. Pinsedag), a reader must let the holiday win."
- Behaviour is unchanged. Confirmed: on 5 June 2028 the window is still 12:00, 5 June 2028 is a holiday, and June 2028 = 155.40 h.

**Gate** (each step through the lock wrapper, with `-m:2`)

| Step | Result |
|---|---|
| Build, incremental | 0 errors, 0 warnings |
| Build, full rebuild (`--no-incremental`) | 0 errors, 146 distinct warnings against 146; none in a changed file |
| Unit | 2106/2106 |
| DemoSeed | 180/180 |
| Regression `Category!=Docker` | 186/186 |
| GOLDEN-CHECK against `0bfad439` | empty |

The incremental build reported no warnings because only internals of SharedKernel changed, so the projects that depend on it were not recompiled. That is why I ran the full rebuild for the warning count.

The commit message starts `S150 TASK-15021 (5a c2):` and ends with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. The working tree is clean.

The report file is `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15021-report.md`, with this cycle appended.

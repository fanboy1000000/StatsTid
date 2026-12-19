# Carried to TASK-15051 from the TASK-15050 stack's Step 5a (R-5a-146)

Read this with TASK-15051's brief at dispatch. It extends RQ-h's change to the send check's coverage block (`ApprovalEndpoints.cs`, `WithoutGivenToAllDaysOffAsync`, about `:2240-2286` at `f980acd8`). The dispatch ruling must name it.

## C-1: the send covers a day a given-to-all paid custom fills

- **Today.** A day is covered only when its counting custom is `Kind: PAID_DAY_OFF, Part: WHOLE_DAY, PaidMode: GIVEN_TO_ALL` (TASK-15023; ADR-043 D9's S150 note).
- **The gap (Fable c2 WARNING, R-5a-146).** A given-to-all paid custom of part `HOURS` or `FROM_TIME` can fill the day's planned hours. Examples:
  - 7.40 h for a full-timer on the norm basis;
  - a `FROM_TIME` custom at or before the office-hours window's start.
  
  Payroll credits the whole planned day, and the Skema screen shows the settled figure (0,0 on the norm basis) since the TASK-15050 stack (R-5a-144 item 2, `customFillsDay`). But the send refuses the day as uncovered. The employee cannot cover it with absence either, because the day bound refuses it: the custom leaves no room.
- **The rule to build.** A day also counts as covered when its counting custom is a given-to-all paid day off whose hours on that day fill the day's planned hours.
  - **The counting custom:** the same precedence and keys as today (R-D30).
  - **Its hours:** payroll's own `CustomaryDayHours` on the day's planned basis (fraction, office-hours window), not a re-derivation.
  - **The test:** the hours ≥ the day's planned hours > 0.
  - **Unchanged:**
    - a whole-day custom stays covered;
    - a part day that leaves room stays uncovered (the employee registers the rest);
    - a custom whose hours cannot be computed stays uncovered (payroll refuses it until repaired; W2d-4). **It must never become a 500** (Fable c3 NOTE, R-5a-147): `CustomaryDayHours.ForDay` throws `ArgumentException` for a `FROM_TIME` custom on a weekday with no office-hours window (`CustomaryDayHours.cs:97-100`), and the coverage block's own contract is "never a 500" (`ApprovalEndpoints.cs:2229-2231`). Catch that refusal and leave the day uncovered, so the 422 names it;
    - a closure day follows RQ-h as ruled.
- **Facts (`test-qa`, Docker):**
  - an `HOURS` custom that fills the day → covered;
  - an `HOURS` custom that leaves room → uncovered, named in the 422;
  - a `FROM_TIME` custom at the window's start → covered;
  - a half-timer whose scaled `HOURS` custom does not fill the day → uncovered;
  - a `FROM_TIME` custom on a weekday with no office-hours window → uncovered, a 422 naming the day, never a 500.
- **Reuse, do not re-derive** (Fable c4, R-5a-149). The send check should take the day's custom hours through `CustomOfTheDay.ValueOn` (`src/Backend/StatsTid.Backend.Api/Services/CustomOfTheDay.cs`), not call `CustomaryDayHours.ForDay` itself. `ValueOn` already catches the office-hours refusal (`ParamName == "officeHours"`, `:105`) for both a missing and a malformed window, and answers unknown hours. The send check then inherits that catch, and the Backend's screen, save and send use one custom-of-the-day function, pinned against the engine by `CustomOfTheDayParityTests`.
- **Screen.** Nothing changes. `customFillsDay` (`frontend/src/hooks/useSkema.ts`) already tests the same condition on the served figures. After this change, update its remark: the send check then agrees.
- **Why it is not an owner question.** It follows ADR-043 D2 (a paid day off is credited as the day planned) and D-12.P5 (one credit per day). The send check's purpose is to catch a forgotten registration, and a fully credited day has none to forget.

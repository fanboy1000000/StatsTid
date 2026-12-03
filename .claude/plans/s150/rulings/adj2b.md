- **R-D46, the W2b adjudication: part-day customs, the minus-cap breach, and the 1:1 action** (W2b planner Q2, Q3, Q4 and contradiction 8). Ruled by the `adjudicator` (Fable 5.2) in `.claude/reviews/S150-W2b-adjudication-15030-15031.md`. **Its "What it binds" section, pasted verbatim below, is contract.** `<ruling id>` in it means R-D46. No owner questions.
  - **Ruling 1, part-day customs scale by the fraction:**
    - an `HOURS` custom is worth hours × fraction;
    - a `FROM_TIME` custom is worth the window minutes after the time × fraction ÷ 60;
    - both are rounded once, half to even;
    - a weekend or holiday gives 0 first; the window is read whatever the basis; the time is clamped to the window;
    - `FROM_TIME` on a working weekday with no window is refused by name;
    - one pure function beside `PlannedHours`, labelled provisional item 15.
  - **Ruling 2:** the minus-cap breach is read once, at the month-end cap test of the last stretch. An exit records its deficit, never a breach. Null means not measured.
  - **Ruling 3:** the spelling is `PAY_1_1`; the cap state stays `PAID_1_1`.
  - **Ruling 4:** the feature is completed in W2c (TASK-15040, 15041, 15042 and their passes). **Cut 2 is not taken.** This is recorded as **DV-12**.
  - **The Orchestrator's authorisation for TASK-15030:**
    - one new file under `src/SharedKernel/StatsTid.SharedKernel/Calendar/` for Ruling 1's function;
    - `DayAllocation.cs`'s remark at `:88`, comment lines only (R-5a-118's carry).
  - **The Orchestrator does at merge:**
    - ADR-043 provisional item 15 (replaced) and item 11 (appended);
    - the W2c ledger notes, carried into the W2c briefs when they are drafted.

*The adjudication's "What it binds" (verbatim):*

## What it binds

### TASK-15030.md — replace `:71-73` ("How much" and its two lean bullets)

> - **How much (ruled, S150 wave-2b adjudication, `<ruling id>`; contract, not a lean).** One pure function beside `PlannedHours` in `src/SharedKernel/StatsTid.SharedKernel/Calendar/` gives a custom's hours for a day; TASK-15050 will serve the same figure. Its docstring says "provisional (ADR-043 provisional item 15)".
>   - **Order:** on a weekend day or a public holiday the custom is worth 0, whatever its part, and nothing is refused.
>   - `WHOLE_DAY`: the day's planned hours (contract 2).
>   - `HOURS`: `Math.Round(hours × fraction, 2, MidpointRounding.ToEven)`.
>   - `FROM_TIME`: minutes = window end − max(window start, the clock time), never below 0; the custom is `Math.Round(minutes × fraction / 60m, 2, MidpointRounding.ToEven)`. Round once, from whole minutes. A time at or after the window's end gives 0 and no refusal.
>   - **The window is read whenever the weekday has one, whatever `PaidAbsenceCreditBasis` is.**
>   - **`FROM_TIME` on a working weekday with no window is refused by name**, with the route's fixed, value-free sentence. Report how the refusal reaches the caller.
>   - The custom is then clipped by `DayAllocation` as before.

### TASK-15030-T.md — replace `:73-78` (fact (c))

> - **(c) The two part forms (ruled, `<ruling id>`), each derived by hand in its docstring.** Friday 5 June 2026, HK OK26, norm 7.40 at fraction 1.0 and 3.70 at 0.5.
>   - `HOURS` 3.70, fraction 1.0, 5.00 h worked: credited min(3.70, 7.40 − 5.00) = **2.40**, delta **0.00**.
>   - `HOURS` 3.70, fraction 0.5, 1.00 h worked: custom **1.85**, credited **1.85**, delta **−0.85**.
>   - `HOURS` 3.25, fraction 0.5, no work: 1.625 → **1.62** (half to even, not 1.63), delta **−2.08**.
>   - `FROM_TIME` 12:00, Friday window 08:00–16:00, basis `OFFICE_HOURS`, no work: fraction 1.0 → 240 × 1.0 ÷ 60 = **4.00**, delta **−3.40**; fraction 0.5 → **2.00**, delta **−1.70**.
>   - The same custom and window, basis null, fraction 1.0: custom **4.00**, delta **−3.40** (the window is read whatever the basis).
>   - Round once: window 08:00–15:40, from 12:00 (220 min), fraction 0.5: 1.8333… → **1.83**. Rounding the hours first gives 1.84, which is wrong.
>   - Clamp: from 07:00 with the 08:00–16:00 window, basis `OFFICE_HOURS`, fraction 1.0: credited **8.00**. From 16:00: credited **0**, delta **−7.40**, not refused.
>   - No window: windows Monday to Thursday only, `FROM_TIME` on Friday 5 June 2026: **refused by name**.
>   - Order: the same windows, `FROM_TIME` on Good Friday 3 April 2026 and on Saturday 6 June 2026: credited **0**, **not refused**.
>   - **Task-local mutations to prove red:** "the window part is not scaled" (2.00 turns to 4.00); "`HOURS` is not scaled" (1.85 turns to 2.70, the room); "the no-window refusal runs before the holiday check" (the Good Friday fact refuses).

### TASK-15031.md — replace `:68` and `:71-72`

> - **(2.5) The value is `PAY_1_1` (ruled, `<ruling id>`).** Null or `FORFEIT` forfeits; `PAY_1_1` pays; any other non-null value is refused by name. Each cap test that pays emits one `FLEX_PAYOUT` line dated that test's day. Cut 2 is not taken. The CHECK, the writer, the validator and the editor adopt the value in W2c (TASK-15040, 15041, 15042).
> - **(2.6) Ruled, `<ruling id>`:** the breach is `max(0, −balance − minus cap)`, read once, at the month-end cap test of the last on-scheme stretch, with the minus cap of the configuration in force that day. An exit records its negative balance as the exit deficit and never as a breach. The breach member is **null** when no month-end test ran or no minus cap is set, and **0** when the test ran and the balance was within the cap.

### TASK-15031-T.md — amend facts 7 and 9

> - **Fact 7, last bullet:** the action's value is `PAY_1_1` (`<ruling id>`). Add: the action `PAYOUT` (not in the vocabulary) is **refused by name**.
> - **Fact 9, ruled (`<ruling id>`).** Keep the fixture: closing **−15.00**, breach **5.00**. Add:
>   - **Within:** the same fixture with minus cap 20: breach **0**, not null.
>   - **No minus cap:** the same fixture, no minus cap: breach **null**.
>   - **An exit is not a breach:** opening **−18.00**, minus cap 10, on 1–9 June, off from 10 June and on the day after. One exit on 9 June, deficit **18.00**, closing **0**, breach **null**. Identity: −18 + 0 − 0 − 0 + 18 = 0.
>   - **Not summed:** opening **−18.00**, minus cap 10, on 1–9 June, off 10–19, on from 20 June; **4.40 h** instead of 7.40 on 22–26 June, so the last stretch stands at **−15.00**. Deficit **18.00**, breach **5.00**, closing **−15.00**. Identity: −18 − 15 − 0 − 0 + 18 = −15.
>   - **Mutation:** "the breach is measured at every cap test and summed" turns 5.00 to **13.00** in the last fact.

### W2c briefs and the plan's ledger rows

- **TASK-15040 (`PLAN-s150.md:727`):** "`flex_above_cap_action` gains the 1:1 cash value" becomes "the CHECK reads `IN ('FORFEIT', 'PAY_1_1')` (`init.sql:874`)"; strike "not if cut 2". `flex_minus_cap_breach_hours` is nullable, null meaning not measured.
- **TASK-15040-T (`:728`):** add "the CHECK accepts `PAY_1_1` and refuses another value".
- **TASK-15041 (`:729`):** add "the profile writer and validator accept `PAY_1_1` (`ConfigResponses.cs:115` and its remark at `:14`; `ProfileAlignmentValidator.cs:95`)".
- **TASK-15041-T (`:730`):** add "`ProfileTestSchema.cs:92`'s CHECK copy and `LocalProfileNewColumnsTests` gain `PAY_1_1`; a save with `PAY_1_1` is accepted and one with `PAYOUT` is refused".
- **TASK-15042 (`:732`):** add "`profileSettingsCopy.ts:102` gains the option `PAY_1_1` (suggested label 'Udbetales 1:1 efter aftale') with its vitest; `api-types.ts` by REGEN"; add `profileSettingsCopy.ts` to its authorised files.
- **TASK-15043-T (`:734`):** "1:1 cash only when configured" sets `PAY_1_1` through the profile writer, not by SQL.
- **The cut table (`:1274`):** note "not taken (`<ruling id>`); if taken later, 15031's branch is removed in the same cut".
- **TASK-15050 (W2d, `:745`):** the month read serves the custom's hours from Ruling 1's function and must not fail on a `FROM_TIME` custom with no window; its brief says what is served instead.


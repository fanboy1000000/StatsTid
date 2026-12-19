- **R-D36, the planned-hours function under office hours** (W2a planner Q1 and Q2). Ruled by the `adjudicator` (Fable 5.2), `.claude/reviews/S150-W2a-adjudication-15021-planned-hours.md`. **Its "What it binds" section is pasted verbatim below and is contract.** It replaces this brief's "Two points the plan does not settle" (TASK-15021) and the "the two points … pin the ruling" line (TASK-15021-T). `<ruling id>` in the pasted text means R-D36.
  - **Q1:** a window scales by the fraction. This is a labelled default, ADR-043 provisional item 14. It needs no owner decision: the owner is told, not asked.
  - **Q2:** a weekday with no window falls back to § 7 nr. 2, as already ruled in S148.
  - **The Orchestrator's discretion on the adjudication's § 3:** an unknown non-null basis string makes the function **refuse (throw, naming the value)**. It never falls back silently to § 7 nr. 2. TASK-15021-T pins the refusal.
  - **Carried, not yours:**
    - ADR-043's provisional item 14 and D2 are amended by the Orchestrator at TASK-15021's merge;
    - `DayAllocation.cs:88`'s remark and the manifest-freezing obligation go to TASK-15030's brief (W2b).

*The adjudication's "What it binds" (verbatim):*

## What it binds

### TASK-15021.md — replace `:66-68` ("Two points the plan does not settle" with its (a) and (b))

> - **Ruled (S150 wave-2a adjudication, `<ruling id>`); contract, not a lean:**
>   - **(a) A window scales by the fraction.** Under `OFFICE_HOURS`, on a weekday that has a window and is not a holiday, planned hours = `Math.Round(windowMinutes × fraction / 60m, 2, MidpointRounding.ToEven)`. Round once, from whole minutes; never round the window's hours first and then scale. The fraction is the one `DayNorm` takes, applied as given. The weekly hours are not read on this path. This is a provisional default: the docstring says "provisional (ADR-043 provisional item 14)".
>   - **(b) No window, no office hours for that day.** Under `OFFICE_HOURS`, a weekday with no window is `DayNorm.ForWeekday(weekly, fraction)`; so is every weekday if `OfficeHours` is null. The function never throws for a missing window (S148 ruling, `ProfileAlignmentValidator.cs:109-110`; ADR-043 D2).
>   - **(c) The basis value is the switch.** Null or `PARAGRAPH_7_NR_2` gives § 7 nr. 2 even when windows are set.
>   - **(d) Order:** a holiday or a weekend gives 0 before anything else, window or not.
>   - Report what the function does with an unknown non-null basis string.

Also amend `:26`: "…at an institution that set office hours, it is that weekday's office hours **times the person's part-time fraction**."

### TASK-15021-T.md — replace `:72` (keep `:71`)

> - **The ruled facts (S150 wave-2a adjudication, `<ruling id>`), each derived by hand in its docstring.** Dates: Monday 8 June 2026 and Friday 12 June 2026 are ordinary weekdays; weekly hours 37.
>   - **Scaling, basis `OFFICE_HOURS`:**
>     - Monday 08:00–15:30 (450 min), fraction 0.5: 450 × 0.5 ÷ 60 = **3.75**; fraction 1.0: **7.50**.
>     - Monday 08:00–16:00 and Friday 08:00–13:00, fraction 0.5: **4.00** and **2.50**; fraction 1.0: **8.00** and **5.00**.
>     - 08:00–15:24 (444 min), fraction 0.811: 6.0014 → **6.00**, equal to `DayNorm.ForWeekday(37, 0.811)`.
>   - **Rounding, basis `OFFICE_HOURS`:**
>     - Round once: 08:00–15:40 (460 min), fraction 0.5: 3.8333… → **3.83**. Rounding the window to 7.67 first gives 3.835 → 3.84, which is wrong.
>     - Half to even: 08:00–13:00 (300 min), fraction 0.813: 4.065 → **4.06**, not 4.07.
>   - **No window:** windows Monday to Thursday only, basis `OFFICE_HOURS`, Friday 12 June 2026: **7.40** at fraction 1.0, **3.70** at 0.5, **6.00** at 0.811. `OfficeHours` null under `OFFICE_HOURS`: **7.40**, and no exception.
>   - **The switch:** Monday 08:00–16:00 set, basis null: **7.40**; basis `PARAGRAPH_7_NR_2`: **7.40**. Neither is 8.00.
>   - **Order:** Thursday 2 April 2026 (Skærtorsdag) with a Thursday window under `OFFICE_HOURS`: **0**; a Saturday: **0**.
>   - **Task-local mutations to prove red:**
>     - "the window is not scaled": 3.75 turns to 7.50.
>     - "a missing window gives 0": 7.40 turns to 0.
>     - "the window is read whenever set": the switch facts turn to 8.00.


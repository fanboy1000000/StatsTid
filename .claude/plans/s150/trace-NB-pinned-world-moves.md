# S150 trace — N-B: which pinned-world absences move under the stage-1 day-move rule (trace agent, 2026-12-01, verbatim)

Four absences in the December 2025 world and two in the June 2026 world sit on a fully credited day. Only two of those six are in APPROVED months, so only those two change the pinned pay goldens.

I ran the generator in-process for both worlds and applied the move rule in code. The runner is `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\a53199d4-d7a2-4817-b112-717c0da76e21\scratchpad\trace-nb\run\Program.cs`.

Both worlds are 12 persons, all in org STYX1 (the only org in the manifest), so every person's org has the 5 June and 24 December customs. Those customs are `GIVEN_TO_ALL` / `WHOLE_DAY` and valid from 1 January of the activity year (`tools/StatsTid.DemoSeed/Generation/ConfigStageSeed.cs:51-75`).

Fully credited days used:
- **December 2025:** Wed 24 Dec (the custom), Thu 25 Dec and Fri 26 Dec (public holidays).
- **June 2026:** Fri 5 June (the custom). I confirmed there is no weekday public holiday in June 2026 from the calendar. Whit Monday was 25 May.
- **Ascension closure Friday:** 15 May 2026 (Easter 5 April plus 40 days), and the 2025 one fell in May too. No pinned month holds it, and no absence falls on it.
- **24 December:** nobody in the December world has an absence on it.

Moved-to dates come from my in-code application of the rule, not from a product implementation. I skipped the 1st and last day, weekends, credited days, and days already holding an absence.

**Seed 47, December 2025** (4 moves)

| Person | Original date | Type | Month outcome | Moved to |
|---|---|---|---|---|
| demo_styx1_0002 (PROSA) | Fri 26 Dec | VACATION | REJECTED | Mon 29 Dec |
| demo_styx1_0004 (AC) | Thu 25 Dec | SICK_DAY | EMPLOYEE_APPROVED | Mon 29 Dec |
| demo_styx1_0016 (AC) | Fri 26 Dec | VACATION | **APPROVED** | Mon 29 Dec |
| demo_styx1_0030 (HK) | Thu 25 Dec | CARE_DAY | REJECTED | Mon 29 Dec |

- For 0016 the month's other absences are 10 Dec and 22 Dec, so 29 Dec is free.
- Every move lands on Mon 29 Dec because 27 and 28 Dec are a weekend, and 29 Dec is the next free working day for all four. Different people, so there is no collision.
- Dec 29 and 30 are legal targets (30 is not the last day, 31 is).
- Other December absences, none on a credited day: 0001 (APPROVED, 29 Dec CARE_DAY), 0003 (APPROVED, 10 Dec VACATION), 0007, 0008, 0009, 0011, 0025 and 0029.

**Seed 45, June 2026** (2 moves)

| Person | Original date | Type | Month outcome | Moved to |
|---|---|---|---|---|
| demo_styx1_0021 (HK) | Fri 5 Jun | SICK_DAY | NONE (no period row) | Mon 8 Jun |
| demo_styx1_0023 (AC) | Fri 5 Jun | VACATION | **APPROVED** | Mon 8 Jun |

- Mon 1 Jun is the first day and excluded, so the first free day after Fri 5 Jun is Mon 8 Jun.
- 0021 also has an absence on 19 Jun, so it is not a collision.
- All other June absences are on ordinary working days. 0010 has 4 Jun, which is adjacent to but not on 5 Jun.

**Conclusion**

The moves in APPROVED months, which change the pinned pay goldens, are exactly these two:
1. **December 2025:** demo_styx1_0016's VACATION on Fri 26 Dec moves to Mon 29 Dec.
2. **June 2026:** demo_styx1_0023's VACATION on Fri 5 Jun moves to Mon 8 Jun.

The other four moves are in months that are REJECTED, EMPLOYEE_APPROVED or NONE. Payroll does not run on those, so they do not change the pay goldens. They do change the manifest and the demo SQL.

Things that stand out:
- Both APPROVED moves are VACATION. A vacation day on a credited day (a paid holiday or paid custom) is the case where the day's draw changes, so these are the ones to inspect in the golden diff.
- Five of the six moves are on a Thursday or Friday and all land on the following Monday. That follows from the weekend gap and the rule taking the next free day.
- The moved days have no collisions or wrap-arounds, and the "fail by name" path is never hit in either world.
- The generator emits no weekend absences in either world.

Files read:
- `tests/StatsTid.Tests.Regression/PayPin/PinnedWorlds.cs`
- `tools/StatsTid.DemoSeed/Generation/ConfigStageSeed.cs`
- `tools/StatsTid.DemoSeed/Model/DemoManifest.cs`
- The prebuilt `tools/StatsTid.DemoSeed/bin/Debug/net10.0/StatsTid.Tools.DemoSeed.dll`, run via the runner above

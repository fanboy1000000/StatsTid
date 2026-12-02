*TASK-15010-T (`test-qa`, Opus 5.5): the agent's final message, saved verbatim by the Orchestrator 2026-12-02. Branch `s150-15010-t` (`cd49c930`, `4fba324a`) on `320962f3`; worktree `.claude/worktrees/agent-a93b24bb337859938`.*

---

TASK-15010-T-REPORT

**In plain words.** Every new member from TASK-15010 now survives being written and read back. That holds on all three paths that store or send a month's frozen inputs, including the R4 case's membership timeline. A manifest written before this wave still opens, with every new member reading "not set". A member that is not set leaves no key in the JSON, so old months keep their exact stored text. The customs precedence rule is pinned directly. G1 and G4 are re-recorded, and only the plan's W1 cells moved. The three tests that stopped on the new members are taught about them. Nothing under `src/**` was touched. Docker is not run here; no fact of mine is Docker-gated.

Commits on `s150-15010-t`: `cd49c930` and `4fba324a` (a comment-only follow-up), on `320962f3`. Not pushed, not merged.

**First action.** `git checkout -B s150-15010-t 320962f3` ran as ordered. `git log --oneline -3` printed `320962f3`, `0d4d7bc5`, `69c4923e`. Master was not merged.

## Facts (all kind N, all Unit, none Docker)

**`PlanInputsStageOneMembersTests`** (7 facts, in `tests/StatsTid.Tests.Unit/Segmentation/`):
- `EveryNewMember_RoundTrips_OnEveryPath` writes the R4 case and reads it back on three paths: the event serializer, the event's `planInputs` read with payroll's options, and payroll's write and read. It checks the nine config members, `OnFlexScheme` and `OnFlexSchemeDayAfter`, the four customs (WHOLE_DAY, closure with no paid mode, FROM_TIME 12:00, HOURS 3.5), and the timeline.
  - The R4 timeline is on from 1 Feb, off from 10 Feb, on from 15 Feb. The first row is the window's start (R-D15).
  - The window's end, 1 March, is not a stored member (rows have no end date), so it cannot be asserted.
- `NewMembers_AreWrittenInTheirDocumentedForm` pins the exact JSON text of the timeline and the office-hours window list, key order for customs, and time and decimal forms. Those forms are TASK-15010's documented shapes, not a spec value.
- `ExplicitFalseAndEmptyLists_AreKept_AndDifferFromNull` shows a `false` is written, and `[]` is kept and reads back empty, not null.
- `NullMembers_LeaveNoKey_OnEveryWriter` shows no key for any null member on the event serializer, payroll's options and the Rule Engine request options.
- `OfficeHoursWeekday_IsItsName_OnTheEngineRequestOptions` shows the weekday is `"Monday"` even where the writer's enums are numeric.
- Two old-manifest facts: `ManifestWrittenBeforeWaveOne_Event_…` and `…_Projection_…`. They read through `EventSerializer` and payroll's options and assert every new member is null.
  - Old values read as before: opening flex 3.5, provenance LEDGER_START, weekly norm 37.
  - **Literals:** hand-written, not from a serializer run. Their key set and key form come from the committed G1 and G4 text at `0d4d7bc5`, with the config's required members and a few defaults. Brief item 2 asked for "a literal from before the change"; no pre-W1 bytes sit in the repo at a size worth embedding (G4 alone is 6.8 KB of escaped text), hence hand-written.

**`CustomaryDayPrecedenceTests`** (11 cases, R-D11; the brief's "pin the precedence function directly"):
- no candidates gives none;
- all six pairings, in both input orders;
- every non-empty subset of the four forms in every order (the best form present wins);
- each non-applying candidate is skipped and the next best counts: voided, other agreement, not yet in force, ended (end-exclusive), another date, another month or day;
- no applicable candidate gives none;
- ValidFrom inclusive and ValidTo exclusive at the edges.

Expected order is P-12's: agreement-scoped before "all", then single date before yearly.

## The three extra pins

- **`PositionOverrideMergeCompletenessTests.ApplyOverride_CarriesEveryConfigMember`.**
  - It now skips an explicit, commented list of the nine local-profile members (`LocalProfileOnlyMembers`), not a type skip. A new member of any type is still walked and caught.
  - It also asserts every listed name is a real member, so a rename cannot silently widen the exclusion.
  - **Evidence the exclusion is right:**
    - `PositionOverrideConfigs.ApplyOverride` (`src/SharedKernel/.../Config/PositionOverrideConfigs.cs:69-117`) copies none of the nine.
    - `ConfigResolutionService.ResolveLayersAsync` (`:172-192`) applies central, then the position override, then the local profile. The override's input therefore never holds them.
    - `ApplyProfileOverlay` (`:287-330`) is the other copy site. It also copies none yet; see "Found, not fixed".
- **`FrozenConfigRoundTripTests.FrozenConfig_RoundTripsEveryMember` and `.FrozenInputs_ManifestSize_Recorded`.**
  - `NonDefault()` now gives non-default values for nullable decimals and for the office-hours list (Monday and Friday windows).
  - Member comparison now compares lists element by element, in order.
  - `EngineRequestOptions()` went from private to internal so the new fact reuses it.
  - Purpose and expected values are unchanged.
  - Arm 2 (members at their CLR defaults) leaves the nine at non-default, since a null default is covered by the omitted-when-null fact.
- **Recorded manifest size** (bytes of `planInputs` with config runs):

| Case | Before (`0d4d7bc5`) | After |
|---|---|---|
| HK OK26 as compiled, 1 piece | 1608 | 1608 |
| HK OK26 as compiled, 8 pieces | 10673 | 10673 |
| every member non-default, 1 piece | 1675 | 2133 |
| every member non-default, 8 pieces | 11209 | 14873 |

The seeded config is unchanged because nulls are omitted. The all-non-default growth is the nine new members: about 458 bytes per config run, including the two-window office-hours list.

## G1 and G4 diffs (ruling G1-R; captured by delete, run, copy unedited)

- **G1.** One line moved: `SegmentManifestCreated` (full line, 4554 to 6265 chars).
  - Keys added, and nothing removed:
    - **Config, nine:** `flexSettlementPeriod`, `flexCapTestPeriod`, `flexPlusCapHours`, `flexMinusCapHours`, `flexDailyCreditCapHours`, `flexAboveCapAction`, `flexLeavingAction`, `officeHours[]{day,start,end}`, `paidAbsenceCreditBasis`.
    - **Piece:** `onFlexScheme`, `onFlexSchemeDayAfter`.
    - **Config run:** `customaryDays[]{date,kind,part,partFromTime,partHours,paidMode}`.
    - **Plan inputs:** `membershipTimeline[]{from,onFlexScheme}`.
  - These are exactly P-5's W1 cell.
  - **`#nulls` flips: none.** The `SegmentManifestCreated#nulls` line carries no `planInputs` at all (the alternation nulls it, before and after), so it did not move.
  - `CustomaryDayChanged` and `EmployeeHrFactsChanged` did not move.
- **G4.** `1.serialize` and `2.reserialize` moved by the same 24 added keys, none removed.
- `GoldenInstanceFactory` needed no change: it sets every settable member by reflection.

## Task-local mutations (patches in the scratchpad dir `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\a53199d4-d7a2-4817-b112-717c0da76e21\scratchpad\`)

All run on a detached worktree at `cd49c930` (later removed and pruned). All five Stage-One and precedence mutations are labelled `15010-T/L-n` (ruling M-ID). Each ran only the filter named; the rest of Unit was not run under a mutation.

| Id | Patch | Change | Facts red | Assertion quoted |
|---|---|---|---|---|
| L-1 | `15010-T_L-1.patch` | drop the omit attribute from `FrozenPiece.OnFlexScheme` | `NullMembers_LeaveNoKey_OnEveryWriter` | "payroll options: onFlexScheme written when null" |
| L-2 | `15010-T_L-2.patch` | `[JsonRequired]` on `MembershipTimeline` | both pre-W1 facts, plus the no-key fact | "JSON deserialization … missing required properties including: 'membershipTimeline'" |
| L-3 | `15010-T_L-3.patch` | `[JsonIgnore]` on `FrozenConfigRun.CustomaryDays` | round-trip, documented-form, explicit-false (the last two end in an NRE) | "event path: the customs read back null" |
| L-4 | `15010-T_L-4.patch` | precedence rank weights swapped | pairing (1,2) and the every-subset fact | `Assert.Same()` Failure: values are not the same instance (the "all" single custom came back instead of the agreement-yearly one) |
| L-5 | `15010-T_L-5.patch` | drop the weekday converter on `OfficeHoursWindow.Day` | `OfficeHoursWeekday_IsItsName_OnTheEngineRequestOptions` | Expected `"day":"Monday"`, actual `"day":1` |
| L-6 | `15010-T_L-6.patch` | `[JsonIgnore]` on `OfficeHours` | `FrozenConfig_RoundTripsEveryMember` and `FrozenInputs_ManifestSize_Recorded` | "OfficeHours was [OfficeHoursWindow {…}] and read back as null" |

L-6 proves the taught extra pin, not a Stage-One fact. The position-override pin has no new mutation, since its logic is unchanged.

## Measured (gate)
- **Build:** 0 errors, 146 warnings (equal to the baseline). One intermediate build had 148, from my two xUnit2004 asserts; fixed.
- **Unit:** 1991/1991. That is the 1973 gate figure plus 18 new facts: 7 in `PlanInputsStageOneMembersTests` and 11 cases in `CustomaryDayPrecedenceTests`. TASK-15010's 5 reds are all green, G1 and G4 included.
- **DemoSeed:** 180/180.
- **Regression `Category!=Docker`:** 186/186.
- **GOLDEN-CHECK** against `0d4d7bc5`: only `G1-events.golden` and `G4-planinputs.golden` changed. Nothing in PayPin, DemoSeed goldens, the seed, or the draw fingerprint.
- **`git diff --stat 320962f3 HEAD -- src`:** prints nothing.
- **Not run here:** PIN-1 and Docker-gated facts (CI-pending).

## Brief contradictions
- Contract item 1 says the timeline ends "Sunday 1 March 2026". The timeline has no end member, so that end is not testable as a stored value. I pinned the rows only and noted it in the class docstring.

## Declared deviations
None. No test was renamed.

## Not built / not checked
- The pre-W1 literals are hand-written (see above), not copied from a stored real manifest.
- Arm 2 of `FrozenConfig_RoundTripsEveryMember` does not set the new nullable members to null. That case is covered by `NullMembers_LeaveNoKey_OnEveryWriter` and the old-manifest facts.
- The Rule Engine's HTTP reader of the new members was not checked.
- PIN-1 and Docker facts are CI-pending.

## Found, not fixed
- `ConfigResolutionService.cs:287-330` (`ApplyProfileOverlay`) rebuilds `AgreementRuleConfig` explicitly and copies none of the nine new members. When TASK-15011 fills them from the local profile, it must add them there, or they will be dropped at the overlay. The completeness pin for the position-override layer does not cover this method.
- `FrozenConfigRoundTripTests.cs` carries a pre-existing docstring that says "41 settings". It is now stale (50 public members), though not touched by my change.

## Shortcuts taken
None.

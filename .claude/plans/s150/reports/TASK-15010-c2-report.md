*TASK-15010's Step 5a cycle-2 fix-up (`data-model`, Opus 5.5, resumed): the agent's final message, saved verbatim by the Orchestrator 2026-12-02. Commit `882cc004` on `s150-15010-c2`, from `4fba324a`.*

---

TASK-15010-C2-REPORT

The four rulings are in as remark-only edits. Commit `882cc004` on `s150-15010-c2`, branched from `4fba324a`. Not pushed, not merged. No member, type, attribute or JSON form changed, so G1 and G4 cannot move.

**Diff per ruling** (`git diff --stat 4fba324a HEAD`: three files under `src/SharedKernel/**`, +23/−13)
- **R-5a-62, `Segmentation/PlanInputs.cs`, `OnFlexSchemeDayAfter`.**
  - The remark now says "the last piece", not "the settlement piece".
  - It says the value is the RESOLVED membership on the month's last day plus one, equal to the `MembershipTimeline` value on that day.
  - It says the member is not tied to a settlement cutoff, so it is set for a stayer too, and gives the O-2 reasoning (a change starting on the 1st of M exits in M−1).
  - It says null means a record written before wave 1, read as not set (not as on).
- **R-5a-64, same file.**
  - `OnFlexScheme`: the frozen value is the resolved one. Null appears only in a pre-wave-1 record and reads as on.
  - `MembershipTimeline`: when set, it is never empty and always has at least the first row, on the window's start (R-D15). A writer never produces `[]`, and TASK-15013's recheck refuses an empty one as it refuses a missing one.
- **R-5a-65, `Events/EmployeeHrFactsChanged.cs`, `Action` doc.**
  - I read the existing convention first. The SUPERSEDED write path (`EmployeeHrFactsEndpoints.cs:235-236, :252`) sets `PrecedingFactsId = live.FactsId`, and the event carries the row state after the write. So `FactsId` is the new row and `PrecedingFactsId` is the old one.
  - The remark now reads: "SUPERSEDED and REPLACED name the NEW row in `FactsId` and the row it replaced in `PrecedingFactsId` (for REPLACED, the voided row); VOIDED names the voided row in `FactsId` and has no `PrecedingFactsId`."
  - This is a vocabulary statement of the convention. TASK-15012 implements against it.
- **R-5a-66, `Config/PositionOverrideConfigs.cs`, `ApplyOverride` doc.**
  - It now says the merge carries the central layer's members and deliberately excludes the nine local-profile-only settings.
  - It says the local overlay applies them after the merge. I confirmed the cited lines: `ConfigResolutionService.cs:186` is `ApplyOverride` and `:191` is `ApplyProfileOverlay`.

**Gate**
- Build: 0 errors, 146 warnings.
- Unit: 1991/1991 passed.
- `git diff --stat 4fba324a HEAD` shows only the three remark edits in `src/SharedKernel/**`.

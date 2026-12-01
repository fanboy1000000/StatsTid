TASK-15004-REPORT

*Saved by the Orchestrator, 2026-12-01: a faithful condensation of the agent's report. The full text is in the agent transcript.*

**Branch `worktree-agent-ad6ec26d8e92d8a51`, commit `f753ad5b`**, on local master `43228bf7` (contains `67e11754`). Not pushed.

## In plain words
**Every screen that changes what a day is worth now recounts the bookings it affects, in the same save:**
- a transfer or agreement-code change;
- a configuration publish;
- an institution's local profile;
- any of the four position-override writes.

**Each writer locks every employee it touches, in one fixed order.** Creating a user waits for such a writer, so a new hire cannot appear mid-publish.

**HR's settlement reversal now recounts the reversed year in every mode before anything re-settles it.** `used` becomes the true sum of the bookings and pending goes back to 0.

**The audit log of the two payroll export events names the absences that were cut.**

**Trade-off:** a publish holds one lock per covered employee for its whole save. That is up to 1,915 on the full demo data, and their Skema saves wait for it.

## Files (line ranges at `f753ad5b`)

**`AdminEndpoints.cs`:**
- user creation `:1020-1033`;
- the user edit (handler parameter `:1645-1646`; locks `:1865-1881`; in-hand change `:2323-2345`; agreement re-derivation `:2554-2594`; transfer `:2676-2678`, `:2689-2702`);
- the agreement-code route (`:2980-2981`, lock `:3056-3068`, the R-5a-2 remark `:3355-3359`, re-derivation `:3375-3416`);
- `ApplyAgreementCarryForwardAsync` now returns its write result (`:4534-4536`, `:4579`, `:4755`).

**The other writers:**
- `AgreementConfigEndpoints.cs` (publish): `:461-463`, `:521-536`, `:623-647`.
- `ConfigEndpoints.cs` (local profile): `:138-140`, `:308-323`, `:424-449`.
- `PositionOverrideEndpoints.cs` (four override writes):
  - lock-order remark `:85-91`;
  - create `:160-172`, `:212-217`; PUT `:370-381`, `:420-425`;
  - deactivate `:528-539`, `:572-577`; activate `:691-702`, `:735-741`;
  - helpers `:845-898`.
- `SettlementReversalService.cs`: remarks `:21-25`, `:73-78`; constructor; lock head `:182-191`; event id `:317-320`; re-derivation `:461-463` (supersede) and `:499-504` (bare); `EventId` `:514`; helper `:572-596`.

**New files and wiring:**
- `ISettlementReversalQuotaUse.cs` (Infrastructure) and `SettlementReversalQuotaUse.cs` (Backend);
- `Program.cs:480-481` (one registration).

**Other edits:**
- `QuotaUseDeriver.cs` (R-5a-16 only): optional `agreementInHand` on `RederiveIntervalAsync` and `GroupAsync` (`:340-358`, `:402`, `:435-446`, `:476-486`), and its doc (`:308-310`).
- The R-5a-1 mappers: `PayrollExportGeneratedAuditMapper.cs:42-45`, `RetroactiveCorrectionRequestedAuditMapper.cs:37-40`.

## Per-writer table (each reads on its own `(conn, tx)`)

| Writer | Held in hand | Affected set | Lock | TriggerKind |
|---|---|---|---|---|
| User creation `Admin:1022/1032` | — | — | pay-inputs exclusive, first statement, explicit READ COMMITTED | — |
| User edit `Admin:1836` | new organisation from the transfer date; new code over the written plus carried-forward rows; fallback org = the new one (R26) | the employee | `AcquireManyAsync([userId])` `:1878`, after pay-inputs, only when an organisation or code is sent | `AGREEMENT_CODE_CHANGE` `:2584`; `ORGANISATION_TRANSFER` `:2694` |
| Agreement code `Admin:3051` | new code over `[writtenFrom, carry end)` | the employee | `:3063` | `AGREEMENT_CODE_CHANGE` `:3401` |
| Profile PUT (TASK-15003's) | fraction and position | the employee | `AcquireAsync` `EmployeeProfileEndpoints.cs:468` | `PROFILE_CHANGE` |
| Publish `AgreementConfig:516` | — | `GetCoveredEmployeesAsync(existing key, appliesFrom)`, read before the key's row locks; the key never changes | `:534` | `CONFIG_PUBLISHED` |
| Local profile `Config:301` | — | same, with `OrgId` | `:321` | `CONFIG_PUBLISHED` |
| Four overrides `PositionOverride:156/365/523/686` | — | same, with `PositionCode` | `LockCoveredHoldersAsync` `:859` | `CONFIG_PUBLISHED` |
| Settlement reversal | — | the employee | existing `employee-` statement `:197` | `SETTLEMENT_REVERSAL` |

- **The profile PUT is reached** at `EmployeeProfileEndpoints.cs:1121-1131`.
- **Each covered employee is re-derived once,** over the hull of its covered days, so each (type, year) gets one revaluation event.
- **Settled years go to `WriteForSkippedSettledYearsAsync`** under the writer's trigger.

## Obligations
- **Obligation 4: neither STOP fires.**
  - **STOP 1, the seam:** it fits. The in-hand delegate takes the day, the user edit's organisation and code reaches are substituted per day, and the year-start agreement read is in hand (R-5a-16).
  - **STOP 2:** creation holds no lock before its transaction head. Its pre-transaction reads are pooled or autocommit.
- **Obligation 6, the dated profile read:**
  - For the dated writers it is read after the locks through `IEmploymentProfileResolver`, in `RederiveIntervalAsync`. For the reversal it is read at `SettlementReversalQuotaUse.cs:116`.
  - The only own writes that read would see are substituted in hand.

## Census (item 7)
**14 exclusive pay-inputs sites:**
- creation `Admin:1032` (new, R23);
- user edit `:1877`; agreement code `:3058`;
- publish `AgreementConfig:523`; local profile `Config:310`;
- profile PUT `EmployeeProfile:457`;
- the excluded sites: profile close `:1536` (no profile after it) and the date PUTs `EmploymentDate:214`, `:581` (the strand guard);
- the four overrides;
- reversal with an end-date correction `SettlementReversal:189`.

**3 shared:**
- reversal without an end-date correction `:191` (new, R3; re-derives);
- `PayrollExportService.cs:300` and `RetroactiveCorrectionService.cs:379` (excluded: they write no quota).

**Plus:**
- 5 doc-comment hits;
- writers with no lock yet: HR facts, cap exceptions (W2e), customs (W2d).

**R-5a-30:** none of TASK-15004's writers records a quota absence; they rewrite existing rows.
- A settled year without a balance row gets one created at used 0, pending = Σ rows.
- An open year gets one created at used = Σ rows.
- The only known path that books a quota code without touching a balance row is QUAL-238, which is not a TASK-15004 writer.

**R-5a-16:**
- The user edit's agreement change and the agreement route read their own uncommitted row, so the agreement is passed in hand.
- The transfer, publish, local profile, overrides, profile PUT and reversal write no agreement row, so their committed read is correct.

**Transaction heads touched:** all explicit READ COMMITTED.

## Lock orders: no inversion found
- **The order:** pay-inputs exclusive → `employee-` × n in one statement → the writer's own locks → write → re-derivation → worklist.
- **The `employee-` sites:** 42 other sites take `employee-` first or right after pay-inputs.
- **Multi-employee acquires** all run under the exclusive pay-inputs lock.
- **The `position-override-` rule** holds: a transaction holding it takes no other advisory lock.
- **The reversal's order:** pay-inputs (shared, or exclusive with an end-date correction) → `employee-` → users row → settlement rows → re-derivation → re-settle.

## The reversal by mode
| Mode | Pay-inputs | Re-derivation |
|---|---|---|
| Bare | shared `:191` | `:503`, before emission |
| Supersede, no end date | shared | `:463`, before `ResettleSupersedingAsync` |
| Supersede with end date | exclusive `:189` | `:463`, after the end-date write and its worklist rows, before the re-settle |

- **What the step does:** it rewrites each row's days, sets used = Σ rows and pending = 0, and emits one `EntitlementBalanceRevalued` with its audit row.
- **The re-settle sees it:** it reads on the same transaction (`VacationSettlementService.cs:1890`, `:1924`).

## R-5a-1 mapper key sets
- **`PayrollExportGenerated`.** Before: `action, employeeId, year, month, exportId, contentHash, exportedAt, periodId`, plus `openingFlexBalance`, `closingFlexBalance`, `flexProvenance` and `manifestId` when set. After: the same, plus `clippedAbsences`.
- **`RetroactiveCorrectionRequested`.** Before: `employeeId, originalPeriodStart, originalPeriodEnd, agreementCode, okVersion, reason, correctedByActorId, correctionLineCount, totalDifferenceHours, manifestId`, plus the two next-period keys and the four flex keys when set. After: the same, plus `clippedAbsences`.
- **`clippedAbsences`** is an array of `{date, absenceType, stored, credited}`, appended last, and absent when null or empty.

## Measured (R-5a-15)
**Status:** the transaction time and the demo affected count are Docker facts, CI-pending. The read count below is derived from the code and the demo generator, not timed.

**Per covered employee:**
- 2 transaction reads, always;
- with bookings in reach, +1 transaction read and +1 pooled;
- per booked weekday, +3 transaction reads (F12) and +2 pooled;
- per (type, year), about 3 pooled.

**Full demo seed:** 1,915 AC employees.
- **A backdated AC/OK26 publish:** 1,915 locks and about 6,130 reads. Of these, about 4,840 run on the transaction (3,830 fixed and 828 F12) and about 1,290 are pooled.
- **A today-dated publish:** 3,830 reads.

**What dominates** is the fixed per-employee cost, not F12. There are two upgrades, neither built:
- a transaction-scoped stretch set (F12);
- a set-based pre-read of the covered employees' users and quota rows that skips employees with no bookings in reach.

## Brief contradictions
- `UpdateUserRequest` carries no category, so only the organisation and the code are held in hand.
- The resolver always sets `OrgId`. So the new organisation is substituted as the record's `OrgId` from the transfer date, and the fallback is set to it too.
- DV-4's "planned hours through a narrow interface" would force a second copy of `DeriveDay`, which PAT-031 forbids. The interface exposes the reversal's re-derivation step instead.
- Two line numbers have moved: the profile PUT's lock is at `:457` and the profile close at `:1536`.

## Declared deviations
1. **Trigger kind:** the reversal's is `SETTLEMENT_REVERSAL` (R-D2). It is not a worklist kind, so it writes no worklist row.
2. **The reversal's event:**
   - `UsedDelta` = used after − before;
   - `WithheldUsedDelta` = −pending, the release;
   - `PendingUsedDeltaAfter` = 0;
   - the replacements are rows whose stored days differ, including null-stored ones.
3. **The interface** exposes the whole step.
4. **The reversal's day loop copies `RederiveIntervalAsync`'s,** restricted to one type, because `QuotaUseDeriver.cs` was authorized for one parameter only. It carries `shortcut(pending)` at `SettlementReversalQuotaUse.cs:108`.
5. **`agreementInHand` is an optional parameter after `ct`.** `GroupAsync` repeats the rest of `ResolveDatedConfigAsync`'s fallback chain from that code. The cleaner fix, an agreement argument on `DatedEntitlementConfigResolver.ResolveDatedConfigAsync`, is outside these files: a cross-domain need.
6. **Edits beyond "the transaction bodies only":**
   - handler parameters on 8 handlers;
   - `ApplyAgreementCarryForwardAsync`'s return type;
   - two private helpers.
7. **Single-employee writers use `AcquireManyAsync([id])`.** It is the same lock as `AcquireAsync`.
8. **The re-derivation span is the hull of the covered days.** Gap days are re-derived under their committed record, which is a no-op when their rows are already true.
9. **A user edit changing both organisation and code** runs two re-derivations, so a (type, year) can get two events.
10. **Each writer's own event and audit row come before the re-derivation (R26),** in the profile PUT's order.
11. **A reversal whose snapshot has no reset month now fails closed** with 500. A bare reversal of this kind used to succeed.
12. **Mappers drop an empty list.**

## Not built / not checked
- **No test file.** That is TASK-15004-T's. Every Docker fact is CI-pending.
- **Predicted red:** `PayInputsLockCensusTests.BareSettlementReversal_DoesNotWait` (`:301`). The bare reversal now waits, on the shared lock.
- **Stay green but no longer test their names:**
  - `ConfigPublishHandOffTests.LocalProfileWriteIntoSettledYear_..._NoRevaluation` (`:328`);
  - `TransferHandOffTests.TransferIntoSettledYear_..._NoRevaluation` (`:97`).

  Both seed no bookings (R-5a-19).
- **Not built:**
  - a bulk re-derivation job;
  - one shared helper for the six configuration writers (the loop now exists in three copies);
  - the set-based pre-read.
- **Not checked:** pool pressure from pooled reads made inside a locked transaction.
- **Not handled:** a record gap (no agreement row) on a booked day in a hull gap would make the resolver throw and fail the whole publish.

## Found, not fixed (stale remarks outside these files)
- `HrBackdateWorklistRepository.cs:1513-1523`, `:142-143`, `:166`, `:1693-1694`.
- `PayInputsLock.cs`: the class remark, and "two callers" on `AcquireSharedAsync` (now three).
- `EntitlementBalanceRevaluedAuditMapper.cs:11-13`: the emitters.
- `EntitlementBalanceRevalued.cs`: the docs of the two settled-year fields.
- `DatedEntitlementConfigResolver.cs:35-38`: "two callers".
- `EntitlementBalanceRepository.cs:220`: "the one production call".

## Shortcuts taken
- **The fan-out lock hold.** At `AgreementConfigEndpoints.cs:531`, `ConfigEndpoints.cs:318` and `PositionOverrideEndpoints.cs:168/376/534/697`, the writer holds one `employee-` lock per covered employee for the whole transaction (performance register, O-4).
  - **Trigger:** the CI transaction time shows the wait.
  - **Severity:** Medium.
- **The copied day loop:** `SettlementReversalQuotaUse.cs:108`. Low.

## Gate
- **Build:** 0 errors, 146 warnings (`--no-incremental`); none in these files.
- **Unit:** 1969; **DemoSeed:** 180; **Regression `Category!=Docker`:** 185.
- **The golden check** is empty, and `init.sql` is not touched.

## Catalog notes (for the Orchestrator)
- **New emitters of `EntitlementBalanceRevalued`:** the user edit, the agreement route, the publish, the local profile, the four overrides, and the reversal (from Infrastructure, through the Backend implementation, in the same transaction).
- **New kinds:** `AGREEMENT_CODE_CHANGE`, `ORGANISATION_TRANSFER`, `CONFIG_PUBLISHED`, `SETTLEMENT_REVERSAL`.

# S150 trace — Step 0b c1 adjudication R5: can a date correction leave a ledger record in a month with no employed day? (trace agent, 2026-12-01, verbatim)

**Conclusion: PROVED at code level.** Nothing in either employment-date writer refuses a change just because it leaves an exported month with no employed day. The only guard is a registrations check. A flex-ledger month can therefore end up with no employed day, and nothing stops that month from also holding a membership change. I did not find a test or a record confirming that such a state has occurred in practice. My recommendation is that the stretch comparison should skip months with no employed day, as the existing walk does.

**1. The writers and their guards**
- Only two writers move the window. `UserRepository.cs:520` sets `employment_end_date`, and `UserRepository.cs:602` sets `employment_start_date`. A grep for assignments in `src/**/*.cs` found no others. The routes are the start-date PUT (`EmploymentDateEndpoints.cs:145`) and the end-date PUT (`:516`). The end-date PUT also runs through the shared `EmploymentEndDateLifecycleWriter` (`:734`) and `SettlementReversalService.cs:367`.
- The start-date PUT's refusals are:
  - the organisation-drift guard (`:253`);
  - the re-hire guard, which checks only the recorded end date (`:274`);
  - the inverted-window check (`:297`);
  - the strand guard (`:311`).
- The end-date PUT's refusals are:
  - the inverted-window check (`:634`);
  - the active-settlement guard on vacation settlements (`:645-706`);
  - the strand guard (`:715`).
- None of these reads `payroll_export_records` or any export or approval state. The pay-inputs lock (`:214`, `:581`) only serialises concurrent writes. It does not refuse anything.
- The strand guard (`EmploymentWindowStrandCheck.cs:57-80`) refuses only if a live registration row lies outside the proposed window. It looks at `time_entries_projection` and `absences_projection` rows with `superseded_by_outbox_id IS NULL`, and `work_time_projection` rows with `cleared_by_outbox_id IS NULL`. It never looks at export records. Its own comment at `:910-913` says approved-month status is deliberately not queried.
- So an exported month passes the guard whenever it has no live registrations outside the new window. Examples are a month with only superseded or cleared rows, or an employed month in which nothing was registered. I did not verify that export allows a zero-registration month. That is the one premise left unproven.

**2. What happens to the ledger record**
- Nothing happens to it. The writers do not reverse, flag or delete the record. `WriteStartDateHandOffAsync` (`:976-1008`) and the end-date hand-off (`:760-769`) only write `EMPLOYMENT_WINDOW_CHANGE` worklist rows for exported months in the changed interval. That is a hand-off for HR to follow up, not a block.
- Later, `FlexLedgerOpening.Derive` skips that month (`:257-258`, R-14). The month keeps the opening it was paid at. Its successor re-derives as REHIRE 0 (case 4c, `:371`). If the successor was recorded as CHAINED, it is named as stale. The doc comment at `:76-78` states this on purpose.

**Concrete sequence**
1. An employee starts 2026-01-15. January and February are exported, so both have flex records.
2. HR corrects the start date to 2026-03-10, or sets an end date of 2026-01-10. The change is legal because no live registration lies outside the new window.
3. February now has no employed day and still holds a ledger record with balance columns set. If the employee's flex-scheme membership changed in February, February's stored stretches differ from today's history.

**One line on the check:** the stretch comparison should skip months with no employed day. Naming such a month would be a dead end, because a correction of it derives nothing (`FlexLedgerOpening.cs:76-78`). The successor month is the one that gets named.

**Brief contradictions:** none. The line references, `~:253-292` and the skip at `~:255-258`, match the code.

**Related failure:** the same month is also skipped by the existing walk, so a stale stretch in a no-employed-day month would be caught only through its successor. The successor must be written to name the right month.

Files:
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\EmploymentDateEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\EmploymentWindowStrandCheck.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.Payroll\Services\FlexLedgerOpening.cs`

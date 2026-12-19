**Answer: No.** No route in the product today can store a time entry with clock times. That means no entry can cross midnight from a month's last day into the next month's first day. There is one writer of time entries: the Skema save, `POST /api/skema/{employeeId}/save`. It builds each `TimeEntryRegistered` event with hours, a project code and the source marker `SKEMA`, and no start or end time (`SkemaEndpoints.cs:3337-3352`). The request body type has only date, project code and hours (`SkemaEndpoints.cs:4197-4202`). The old route that carried clock times, `POST /api/time-entries`, is gone: `TimeEndpoints.cs` now maps only two GETs (`:15`, `:73`). The ADR-039 D5b month-end handling is therefore correct but has nothing to act on today. It guards data that cannot yet exist. I only read code, as instructed. I ran no tests and no database.

## 1. Every writer of payroll-read hours

**Time entries (`time_entries_projection`)**
- **Skema save.**
  - Route: `POST /api/skema/{employeeId}/save` (`SkemaEndpoints.cs:823`).
  - Event: `TimeEntryRegistered` is built at `:3337-3352` with `Hours`, `TaskId = entry.ProjectCode`, `ActivityType = "NORMAL"` and `Source = HoursSource.Skema`. `StartTime` and `EndTime` are never set.
  - Repository call: `timeEntryProjectionRepo.InsertAsync` at `:3358`.
  - Insert statement: `TimeEntryProjectionRepository.cs:101-113` writes both `start_time` and `end_time`. Its parameters (`:118-119`) are bound from `@event.StartTime` and `@event.EndTime`, which are null here, so the columns get NULL.
- **Backfill.** `ProjectionBackfillService.cs:200-212` (run by `tools/ProjectionBackfill`) replays events into the same table. It can only copy times that an event already carries, and no current writer puts any on an event.
- **Seed.** The demo seed has no direct SQL insert into `time_entries_projection`. `SqlEmitter.cs` emits only org, user, role, project, agreement, customary-day and HR-facts inserts. Hours go through the live save route (`tools/StatsTid.DemoSeed/Loading/ApiClient.cs:93-95`).
- **init.sql.** It has no `INSERT INTO time_entries_projection`. The table's columns are at `init.sql:2069-2110`. `start_time` and `end_time` are nullable `TIME` columns with no constraint on them. A time of day cannot span two dates, so the schema allows no crossing in a single row either way.
- **Other routes.** I found no integration or import route that writes hours. The only import route is the reporting-line import (`ReportingLineEndpoints.cs:964`). The only other source files that construct or insert these events are the two writers above plus test fixtures. `new TimeEntryRegistered` appears once in `src` and `tools`.

**Absences (`absences_projection`)** are day-keyed hours with no clock times. The code comment at `PeriodCalculationService.cs:1750` says so: "absences … cannot cross midnight".

**Skema clock intervals (`work_time_projection`)** are the only place clock times are stored. They go in the same save, as the `WorkTime` array of `{Start, End}` strings (`SkemaEndpoints.cs:4207-4217`). The table is `init.sql:2189`. Payroll does not read this table. `grep` for `work_time` and `WorkTime` under `src/Integrations` returns nothing.

## 2. Can a stored interval cross midnight?

No, not as one interval. In the Skema save, each interval is kept only if `endSec > startSec` (`SkemaEndpoints.cs:1208-1218`). A "22:00" to "02:00" interval is therefore dropped. A day left with no positive-length interval is refused with `skema_work_time_day_empty` (`:1222-1233`). Every posted day must also fall inside the requested month (`:1186-1193`). The comments at `:1242-1248` confirm that the clock parser accepts hours 0 to 23 only.

Even if a night shift were entered as two intervals, for example 22:00–23:59 on the 30th and 00:00–02:00 on the 1st, the save accepts only one month at a time. Entries and work-time days outside the requested month are refused (`:1167-1172`, `:1186-1193`), so the two halves would be separate month saves. Either way, payroll does not read intervals today.

## 3. The claims you were given

- **QUAL-234 (confirmed).** The register row (`quality-finding-register.md:500`) says Skema's time entries carry hours and a project and no start or end, and that clock times live only in `work_time_projection`. The code agrees (`SkemaEndpoints.cs:3337-3352`). One part of the row is out of date. It still says "Only the unrouted legacy `POST /api/time-entries` carries times", but the route no longer exists.
- **ADR-043 stage 0 retired `POST /api/time-entries` (confirmed).** `ADR-043…md:683` says "`POST /api/time-entries` retired" in TASK-14802. `TimeEndpoints.cs` has no POST, and comments in `SkemaEndpoints.cs:217` and `:923` say the route was "retired in S148". The legacy route's clock times went with it (`ADR-043…md:540`).

One wording point in the ADR: it says payroll "refuses a month holding a typed entry". In `Program.cs:1023-1060` and `PeriodCalculationService.cs`, "typed" means an `ActivityType` other than null or "NORMAL". It does not mean a row with clock times. I found no payroll refusal keyed on clock times.

## 4. Seed and import paths

None of them can create timed rows, as the writers list shows. Rows written before S148 by the old route could in principle exist. The project's rule is "reseed, don't migrate", and I found no such data in the repository.

## 5. How payroll turns stored rows into hours

- `ProjectionHoursReader.ReadCurrentAsync` (`ProjectionHoursReader.cs:71-103`) reads current time-entry and absence rows in one snapshot, from `HoursReadStart(periodStart)` to `periodEnd`.
- `GetByEmployeeAndDateRangeAsync` reads current rows only, those with `superseded_by_outbox_id IS NULL`. Its doc comment is at `TimeEntryProjectionRepository.cs:166-170`.
- `PeriodCalculationService.ToTimeEntries` (`:4310-4332`) copies each row one to one, including `StartTime` and `EndTime`, which are NULL for Skema rows. Each row stays on its own `Date`.
- `MidnightCrossingNormalizer.Normalize` is the step that splits a timed shift at midnight. I did not read its internals. Its split needs start and end times, so for timeless rows it has nothing to split. The Skema writer never sets those fields.
- An entry on a month's last day therefore contributes hours only to that date. Nothing reaches the next month. The extra read day, `HoursReadStart` (`:4304`), only brings in the day before the opening Monday. For a month starting on a Thursday, that Monday is in the previous month. That day's hours count once as context days and never as after-midnight hours.

## Not determined

- I did not run the normalizer or the tests (for example `MonthEndCrossingTests`), so I have not checked its behaviour on timeless rows in practice. The conclusion rests on the writer, the schema and the read path.
- I did not check git history for rows the legacy route may have left in a developer's local database.
- I did not read the planned ADR-043 stage 2, where payroll's read grows to include `work_time_projection`. That is the point at which a month-end crossing could become real. The interval rule at `SkemaEndpoints.cs:1208-1218` and the one-month-per-save rule at `:1167-1193` would then decide whether a night shift can be entered at all.

Files:
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\SkemaEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\TimeEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\TimeEntryProjectionRepository.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\ProjectionBackfillService.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.Payroll\Services\ProjectionHoursReader.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.Payroll\Services\PeriodCalculationService.cs`
- `C:\Users\b200895\source\repos\StatsTid\docker\postgres\init.sql`
- `C:\Users\b200895\source\repos\StatsTid\docs\operations\quality-finding-register.md`
- `C:\Users\b200895\source\repos\StatsTid\docs\knowledge-base\decisions\ADR-043-overtime-flex-monthly-norm.md`

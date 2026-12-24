// =============================================================================
// S27 / TASK-2705 — One-shot Projection Backfill (CLI wrapper)
// =============================================================================
//
// Thin CLI wrapper around `ProjectionBackfillService`. SQL + tx + replay logic
// lives in the service so it can ALSO be invoked from Backend.Api startup and
// from regression tests, with a single source of truth.
//
// To rebuild the hours from empty: stop every Backend BEFORE the tables are emptied,
// and start them again when the tool has ended. A save made in between would leave a
// newer row that the rebuild collides with.
//
// The audit list (ADR-026) cannot be rebuilt here. Its rebuild needs the mapper of
// every event type, and most mappers, with their registration, live in the Backend
// host (its AuditMappers folder and Program.cs), which this tool does not reference.
// With only the shared ones it would leave holes and call the list complete. The
// Backend rebuilds it at every start; the tool says so and fails.
//
// CLI:
//   dotnet run --project tools/ProjectionBackfill -- --connection "<connstr>"
//   dotnet run --project tools/ProjectionBackfill -- --connection "<connstr>" --target audit_projection
//   dotnet run --project tools/ProjectionBackfill -- --connection "<connstr>" --target all
// Or env var:
//   POSTGRES_CONNECTION_STRING="Host=...;..." dotnet run --project tools/ProjectionBackfill
//
// --target options:
//   time_absences (default)  — rebuild time_entries_projection,
//                              absences_projection and work_time_projection
//   audit_projection         — not possible here: names the service that does it, exit 5
//   all                      — time_absences, then the answer of audit_projection
//
// Exit codes:
//   0  success
//   2  missing connection string
//   3  unknown --target value
//   4  at least one event could not be read; its Error line names it (wins over 5)
//   5  the audit list was asked for and was not rebuilt

using Microsoft.Extensions.Logging;
using StatsTid.Infrastructure;

string? connStr = null;
string target = "time_absences";
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--connection" && i + 1 < args.Length)
    {
        connStr = args[i + 1];
    }
    else if (args[i] == "--target" && i + 1 < args.Length)
    {
        target = args[i + 1];
    }
}
connStr ??= Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING");

if (string.IsNullOrWhiteSpace(connStr))
{
    Console.Error.WriteLine("Usage: dotnet run --project tools/ProjectionBackfill -- --connection <postgres-conn-string> [--target time_absences|audit_projection|all]");
    Console.Error.WriteLine("       (or set POSTGRES_CONNECTION_STRING env var)");
    return 2;
}

if (target != "time_absences" && target != "audit_projection" && target != "all")
{
    Console.Error.WriteLine($"Unknown --target value '{target}'. Valid: time_absences, audit_projection, all.");
    return 3;
}

using var loggerFactory = LoggerFactory.Create(builder => builder
    .SetMinimumLevel(LogLevel.Information)
    .AddSimpleConsole(o =>
    {
        o.SingleLine = true;
        o.TimestampFormat = "HH:mm:ss ";
    }));

var dbFactory = new DbConnectionFactory(connStr);
var exitCode = 0;

if (target == "time_absences" || target == "all")
{
    var logger = loggerFactory.CreateLogger<ProjectionBackfillService>();
    var service = new ProjectionBackfillService(dbFactory, logger);
    var result = await service.RunAsync();
    Console.WriteLine($"Scanned: {result.Scanned} (not yet published: {result.FromOutbox})");
    Console.WriteLine($"time_entries_projection: inserted={result.InsertedTime}, conflicts={result.ConflictsTime}");
    Console.WriteLine($"absences_projection: inserted={result.InsertedAbsences}, conflicts={result.ConflictsAbsences}");
    Console.WriteLine($"superseded (Skema re-saves): time={result.SupersededTime}, absences={result.SupersededAbsences}");
    Console.WriteLine($"cleared (Skema cell clears): time={result.ClearedTime}, absences={result.ClearedAbsences}, workTime={result.ClearedWorkTime}");
    Console.WriteLine($"stream_version fallback warnings: {result.FallbackWarnings}");
    if (result.UnknownEventTypes > 0)
    {
        Console.WriteLine($"unknown event types skipped: {result.UnknownEventTypes}");
    }
    Console.WriteLine($"unreadable events skipped: {result.Unreadable}");
    if (result.Unreadable > 0)
        exitCode = 4;
}

if (target == "audit_projection" || target == "all")
{
    Console.Error.WriteLine("audit_projection was NOT rebuilt: this tool does not have the audit mappers. The Backend (StatsTid.Backend.Api) rebuilds audit_projection at every start; restart it.");
    if (exitCode == 0)
        exitCode = 5;
}

return exitCode;

// Program is internal by design: this console tool gets ASP.NET Core's PublicProgramSourceGenerator
// through Infrastructure's FrameworkReference, and that generator makes a top-level Program public
// unless the app declares Program itself, so this declaration keeps it internal (ADR-045).
internal partial class Program { }

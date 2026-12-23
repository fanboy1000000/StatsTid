using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// The sender delivers at least once, so a known messageId is not stored again (ADR-034, amendment 2026-12-23).
// One lock covers the check, the store and the list: a repeat may arrive while the first is being handled.
var gate = new Lock();
var receivedExports = new List<JsonElement>();
var knownIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "mock-payroll" }));

app.MapPost("/api/payroll/receive", async (HttpRequest request) =>
{
    var body = await request.ReadFromJsonAsync<JsonElement>();
    var messageId = body.ValueKind == JsonValueKind.Object
        && body.TryGetProperty("messageId", out var id) && id.ValueKind == JsonValueKind.String
            ? id.GetString()
            : null;

    bool alreadyReceived;
    int count;
    lock (gate)
    {
        alreadyReceived = messageId is not null && !knownIds.Add(messageId);
        if (!alreadyReceived)
            receivedExports.Add(body);
        count = receivedExports.Count;
    }

    Console.WriteLine(alreadyReceived
        ? $"[Mock Payroll] Already received message {messageId}"
        : $"[Mock Payroll] Received message #{count}: {body}");
    return Results.Ok(new { success = true, exportId = Guid.NewGuid(), receivedAt = DateTime.UtcNow, alreadyReceived });
});

app.MapGet("/api/payroll/received", () =>
{
    lock (gate)
        return Results.Ok(receivedExports.ToArray());
});

app.Run();

// Program is internal by design: in the test projects, `Program` means Backend.Api's public Program
// alone. ASP.NET Core's PublicProgramSourceGenerator makes a top-level Program public unless the app
// declares Program itself, so this declaration keeps it internal (ADR-045).
internal partial class Program { }

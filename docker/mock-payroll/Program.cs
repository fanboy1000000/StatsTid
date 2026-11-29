var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var receivedExports = new List<object>();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "mock-payroll" }));

app.MapPost("/api/payroll/receive", async (HttpRequest request) =>
{
    var body = await request.ReadFromJsonAsync<object>();
    receivedExports.Add(body!);
    Console.WriteLine($"[Mock Payroll] Received export #{receivedExports.Count}: {body}");
    return Results.Ok(new { success = true, exportId = Guid.NewGuid(), receivedAt = DateTime.UtcNow });
});

app.MapGet("/api/payroll/received", () => Results.Ok(receivedExports));

app.Run();

// Program is internal by design: in the test projects, `Program` means Backend.Api's public Program
// alone. ASP.NET Core's PublicProgramSourceGenerator makes a top-level Program public unless the app
// declares Program itself, so this declaration keeps it internal (ADR-045).
internal partial class Program { }

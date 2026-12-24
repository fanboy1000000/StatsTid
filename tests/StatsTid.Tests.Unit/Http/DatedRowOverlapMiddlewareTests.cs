using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Backend.Api.Http;

namespace StatsTid.Tests.Unit.Http;

/// <summary>
/// K7: when the database refuses two rows for the same day (SqlState 23P01), every route answers with the same 409.
/// The errors are built by hand, so no database is needed; that <c>Program.cs</c> registers the middleware is not
/// tested here.
/// </summary>
[Trait("S157", "GATE")]
public sealed class DatedRowOverlapMiddlewareTests
{
    private const string EmployeeId = "emp-secret-1";
    private const string Route = "HTTP: PUT /api/admin/reporting-lines/{employeeId}";
    private const string Constraint = "reporting_lines_no_overlap";

    private readonly CapturingLogger _logger = new();

    /// <summary>Red condition: the error leaves the middleware (a 500), or the body differs from K7's.</summary>
    [Fact]
    public async Task OverlapRefusedByTheDatabase_AnswersTheShared409_AndNothingOfTheDatabasesOwn()
    {
        var context = NewContext();

        await Run(context, _ => throw DatabaseError("23P01"));

        Assert.Equal(409, context.Response.StatusCode);
        var body = BodyOf(context);
        using var json = JsonDocument.Parse(body);
        // The whole body: a third member would be the database's own text.
        Assert.Equal(["error", "message"], json.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("dated_row_overlaps", json.RootElement.GetProperty("error").GetString());
        Assert.Equal(
            "Perioden overlapper en anden, der er gemt i mellemtiden. Genindlæs, og prøv igen.",
            json.RootElement.GetProperty("message").GetString());

        var headers = string.Join('\n', context.Response.Headers.Select(h => $"{h.Key}: {h.Value}"));
        foreach (var own in new[] { EmployeeId, Constraint, "reporting_lines", "2026-04-01", "conflicting key", "23P01" })
        {
            Assert.DoesNotContain(own, body);
            Assert.DoesNotContain(own, headers);
        }
    }

    /// <summary>Mutation M26: every database error becomes the 409.</summary>
    [Theory]
    [InlineData("23505")] // two rows with the same key: each route has its own answer
    [InlineData("23514")] // an end before the start: a defect, not an overtaken save
    public async Task AnotherDatabaseError_PassesThroughUnchanged(string sqlState)
    {
        var context = NewContext();
        var error = DatabaseError(sqlState);

        var thrown = await Assert.ThrowsAsync<PostgresException>(() => Run(context, _ => throw error));

        Assert.Same(error, thrown);
        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal("", BodyOf(context));
        Assert.Empty(_logger.Entries);
    }

    /// <summary>Mutation: the check that the answer has not started is removed.</summary>
    [Fact]
    public async Task AnAnswerAlreadyBegun_IsNotRewritten()
    {
        var context = NewContext(started: true);
        var error = DatabaseError("23P01");

        var thrown = await Assert.ThrowsAsync<PostgresException>(() => Run(context, async ctx =>
        {
            await ctx.Response.Body.WriteAsync("begun"u8.ToArray());
            throw error;
        }));

        Assert.Same(error, thrown);
        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal("begun", BodyOf(context));
        Assert.Empty(_logger.Entries);
    }

    /// <summary>Mutation: the error itself, or the request's path, is logged.</summary>
    [Fact]
    public async Task TheRefusal_IsLoggedOnce_WithTheRuleAndTheRoute_AndNoPersonalData()
    {
        await Run(NewContext(), _ => throw DatabaseError("23P01"));

        var (level, message, exception) = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains(Constraint, message);
        Assert.Contains(Route, message);
        Assert.DoesNotContain(EmployeeId, message);
        Assert.DoesNotContain("2026-04-01", message);
        // The error's own text can carry the row's key values, so it is not handed to the log.
        Assert.Null(exception);
    }

    private Task Run(HttpContext context, RequestDelegate next) =>
        new DatedRowOverlapMiddleware(next, _logger).InvokeAsync(context);

    private static PostgresException DatabaseError(string sqlState) => new(
        messageText: $"conflicting key value violates exclusion constraint \"{Constraint}\"",
        severity: "ERROR",
        invariantSeverity: "ERROR",
        sqlState: sqlState,
        detail: $"Key (employee_id, daterange)=({EmployeeId}, [2026-04-01,)) conflicts with existing key.",
        schemaName: "public",
        tableName: "reporting_lines",
        constraintName: Constraint);

    private static DefaultHttpContext NewContext(bool started = false)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        if (started)
            context.Features.Set<IHttpResponseFeature>(new StartedResponse());
        context.Request.Method = "PUT";
        context.Request.Path = $"/api/admin/reporting-lines/{EmployeeId}";
        context.SetEndpoint(new Endpoint(requestDelegate: null, metadata: null, displayName: Route));
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static string BodyOf(HttpContext context) =>
        Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());

    private sealed class StartedResponse : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class CapturingLogger : ILogger<DatedRowOverlapMiddleware>
    {
        public readonly List<(LogLevel Level, string Message, Exception? Exception)> Entries = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception), exception));
    }
}

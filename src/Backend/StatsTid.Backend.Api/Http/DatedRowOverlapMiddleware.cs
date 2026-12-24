using Npgsql;

namespace StatsTid.Backend.Api.Http;

/// <summary>
/// The Backend's one answer when the database refuses two rows for the same day: a <see cref="PostgresException"/>
/// with SqlState 23P01, from the <c>*_no_overlap</c> rules on the dated tables, becomes 409
/// <c>{ "error": "dated_row_overlaps", "message": "…" }</c>. It is the net under the routes' own checks: a route that
/// can name the clash answers before the database does.
/// <para>Every other error passes through untouched, 23505 included, because each route has its own answer to it; so
/// does 23P01 once the response has started. A route with a catch-all of its own must let 23P01 out. The body is
/// fixed: the database's text, names and key values never reach the caller (ADR-040 D7).</para>
/// <para>Registered directly after <see cref="ConfigLookupRefusalMiddleware"/>, inside
/// <see cref="StatsTid.Infrastructure.Security.AuditLoggingMiddleware"/>, so the audit row records the 409. The write
/// rolls back as with any exception: the refusal leaves the handler before its commit.</para>
/// </summary>
public sealed class DatedRowOverlapMiddleware
{
    private const string OverlapError = "dated_row_overlaps";
    private const string OverlapMessage =
        "Perioden overlapper en anden, der er gemt i mellemtiden. Genindlæs, og prøv igen.";

    private readonly RequestDelegate _next;
    private readonly ILogger<DatedRowOverlapMiddleware> _logger;

    public DatedRowOverlapMiddleware(RequestDelegate next, ILogger<DatedRowOverlapMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (PostgresException ex) when (
            ex.SqlState == PostgresErrorCodes.ExclusionViolation && !context.Response.HasStarted)
        {
            // The rule and the route's template only: the error's text can carry the row's key values, and the
            // request's path can carry an employee id.
            _logger.LogWarning(
                "The database refused a row that overlaps another for the same day ({Constraint}) on {Route}; answered 409",
                ex.ConstraintName, context.GetEndpoint()?.DisplayName);

            await Results.Json(
                    new { error = OverlapError, message = OverlapMessage },
                    statusCode: StatusCodes.Status409Conflict)
                .ExecuteAsync(context);
        }
    }
}

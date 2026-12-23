using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using StatsTid.Auth;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Infrastructure.Security;

/// <summary>
/// Writes one <c>audit_log</c> line for every request that passed authorization, however the request ended: answered,
/// crashed, or given up by the client (SEC-080). A crash is recorded by the error's type name only, because its message
/// can carry personal data. Writing the line is best effort: it never changes the answer or replaces the original error.
/// </summary>
public sealed class AuditLoggingMiddleware
{
    /// <summary>
    /// HttpContext.Items key used by endpoints that compute a segment manifest (TASK-2008) to
    /// hand the resulting <c>ManifestId</c> back to the audit middleware. When present, the
    /// manifest id is serialised into the <c>audit_log.details</c> JSONB column as
    /// <c>{"manifest_id":"&lt;guid&gt;"}</c> (ADR-016 D10, amended 2026-04-29), beside
    /// <c>"error"</c> when the request crashed.
    /// </summary>
    public const string ManifestIdItemKey = "audit:manifest_id";

    private readonly RequestDelegate _next;
    private readonly ILogger<AuditLoggingMiddleware> _logger;

    public AuditLoggingMiddleware(RequestDelegate next, ILogger<AuditLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, AuditLogRepository auditRepo)
    {
        // Skip health endpoints
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await _next(context);
            return;
        }

        try
        {
            await _next(context);
        }
        catch (Exception error)
        {
            await WriteLineAsync(context, auditRepo, error);
            throw;
        }

        await WriteLineAsync(context, auditRepo, error: null);
    }

    private async Task WriteLineAsync(HttpContext context, AuditLogRepository auditRepo, Exception? error)
    {
        try
        {
            // Both are needed: a cancellation while the client is still connected is a server call that timed out.
            var givenUp = error is OperationCanceledException && context.RequestAborted.IsCancellationRequested;
            var status = StatusOf(context.Response, error, givenUp);
            var actorContext = context.GetActorContext();

            var entry = new AuditLogEntry
            {
                ActorId = actorContext.ActorId,
                ActorRole = actorContext.ActorRole,
                Action = $"{context.Request.Method} {context.Request.Path}",
                Resource = context.Request.Path.Value ?? "/",
                CorrelationId = actorContext.CorrelationId,
                HttpMethod = context.Request.Method,
                HttpPath = context.Request.Path.Value,
                HttpStatus = status,
                Result = givenUp ? "cancelled" : error is null && status < 400 ? "success" : "failure",
                Details = givenUp ? null : BuildDetailsPayload(context, error),
                IpAddress = context.Connection.RemoteIpAddress?.ToString()
            };

            // Without the request's own cancellation token: a given-up request would otherwise leave no line.
            await auditRepo.AppendAsync(entry);
        }
        catch (Exception ex)
        {
            // Audit logging failures must never block the response
            _logger.LogWarning(ex, "Failed to write audit log entry");
        }
    }

    /// <summary>
    /// The status the caller got. After an error with no answer started, the response still holds whatever the handler
    /// had set, which is never sent: the server answers an unreadable request with the error's own status and any other
    /// error with 500. A client that gave up got none.
    /// </summary>
    private static int? StatusOf(HttpResponse response, Exception? error, bool givenUp)
    {
        if (error is null || response.HasStarted)
            return response.StatusCode;
        if (givenUp)
            return null;
        return error is BadHttpRequestException unreadable
            ? unreadable.StatusCode
            : StatusCodes.Status500InternalServerError;
    }

    /// <summary>
    /// Builds the JSONB payload for the <c>audit_log.details</c> column. Returns <c>null</c>
    /// (not an empty object) when no fields contribute.
    /// </summary>
    private static string? BuildDetailsPayload(HttpContext context, Exception? error)
    {
        var details = new Dictionary<string, string>();
        if (error is not null)
            details["error"] = error.GetType().Name;
        if (ManifestIdOf(context) is { } manifestId)
            details["manifest_id"] = manifestId.ToString();

        return details.Count == 0 ? null : JsonSerializer.Serialize(details);
    }

    private static Guid? ManifestIdOf(HttpContext context)
    {
        if (!context.Items.TryGetValue(ManifestIdItemKey, out var manifestObj) || manifestObj is null)
        {
            return null;
        }

        var manifestId = manifestObj switch
        {
            Guid g => g,
            string s when Guid.TryParse(s, out var parsed) => parsed,
            _ => Guid.Empty
        };

        return manifestId == Guid.Empty ? null : manifestId;
    }
}

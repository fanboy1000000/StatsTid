using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;
using StatsTid.Auth;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using static StatsTid.Tests.Regression.Payroll.FlexLedgerHostFixture;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15313-T — who calls <c>/api/payroll/recalculate</c> and what is in the body: the sign-ins the correction
/// pins need (a chosen id, and one with no id at all) and the request body. Sign-ins carry the GlobalAdmin role and scope,
/// so the route's policy lets every one of them through and the answer is the route's own.
/// </summary>
internal static class CorrectionCaller
{
    internal const string Route = "/api/payroll/recalculate";
    internal const string AccessDenied = "Access denied";
    internal const string OwnMonthReason = "An employee cannot correct their own month";
    internal const string NoIdReason = "The caller could not be identified";
    internal const string TokenUsedKind = "payroll-correction-token-used";

    /// <summary>A GlobalAdmin signed in as <paramref name="id"/>.</summary>
    internal static string SignIn(string id) => new JwtTokenService(Settings()).GenerateToken(
        employeeId: id, name: "caller", role: StatsTidRoles.GlobalAdmin, agreementCode: "AC", orgId: null,
        scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") });

    /// <summary>
    /// A GlobalAdmin whose sign-in gives no id: <paramref name="kind"/> <c>null</c> (none of the three id claims),
    /// <c>empty</c> or <c>blank</c> (a <c>sub</c> of "" or spaces). <c>GetActorContext</c> reads <c>sub</c>, then the name
    /// identifier, then <c>employee_id</c>, and only <c>sub</c> is present here.
    /// </summary>
    internal static string SignInWithoutId(string kind)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Name, "caller"),
            new(StatsTidClaims.Role, StatsTidRoles.GlobalAdmin),
            new(StatsTidClaims.Scopes,
                JsonSerializer.Serialize(new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") }),
                JsonClaimValueTypes.JsonArray),
        };
        if (kind != "null")
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, kind == "empty" ? "" : "   "));

        var settings = Settings();
        var token = new JwtSecurityToken(
            issuer: settings.Issuer, audience: settings.Audience, claims: claims,
            expires: DateTime.UtcNow.AddMinutes(60),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static JwtSettings Settings() => new()
    {
        Issuer = "statstid",
        Audience = "statstid",
        SigningKey = PayrollHostFactory.DevSigningKey,
        ExpirationMinutes = 60,
    };

    internal static object Body(string employeeId, DateOnly month, Guid? token, string reason = "S153 correction pin",
        EmploymentProfile? profile = null) => new
    {
        profile = profile ?? Profile(employeeId),
        entries = Array.Empty<TimeEntry>(),
        absences = Array.Empty<AbsenceEntry>(),
        periodStart = MonthStart(month),
        periodEnd = MonthEnd(month),
        reason,
        idempotencyToken = token,
    };

    /// <summary>The messages to payroll that corrections of these employees have queued.</summary>
    internal static Task<int> CountMessagesAsync(FlexLedgerHostFixture fx, params string[] employeeIds) => fx.CountAsync(
        "SELECT COUNT(*) FROM payroll_deliveries WHERE kind = 'CORRECTION' AND employee_id = ANY(@e)", ("e", employeeIds));

    internal static async Task<(HttpStatusCode Status, string Json)> PostAsync(HttpClient client, string bearer, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>As <see cref="PostAsync"/>, for the concurrency pins: in a payroll test host an unhandled error reaches the
    /// caller as an exception, not as a 500, so it is turned into a status 500 carrying its text ("never 500" then fails).</summary>
    internal static async Task<(HttpStatusCode Status, string Json)> PostNeverThrowAsync(HttpClient client, string bearer, object body)
    {
        try
        {
            return await PostAsync(client, bearer, body);
        }
        catch (Exception ex)
        {
            return (HttpStatusCode.InternalServerError, "unhandled: " + ex.GetBaseException().Message);
        }
    }

    /// <summary>The 403 the two refusals answer (C7 rows 2 and 3), exactly.</summary>
    internal static void AssertRefused((HttpStatusCode Status, string Json) response, string reason)
    {
        Assert.True(response.Status == HttpStatusCode.Forbidden, $"expected 403, got {(int)response.Status}: {response.Json}");
        using var doc = JsonDocument.Parse(response.Json);
        Assert.Equal(AccessDenied, doc.RootElement.GetProperty("error").GetString());
        Assert.Equal(reason, doc.RootElement.GetProperty("reason").GetString());
    }

    /// <summary>The 409 of a token used for another employee or month (C7 row 5); the answer names nobody.</summary>
    internal static void AssertTokenUsed((HttpStatusCode Status, string Json) response, params string[] employeeIds)
    {
        Assert.True(response.Status == HttpStatusCode.Conflict, $"expected 409, got {(int)response.Status}: {response.Json}");
        using var doc = JsonDocument.Parse(response.Json);
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(TokenUsedKind, doc.RootElement.GetProperty("kind").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("error").GetString()));
        foreach (var employeeId in employeeIds)
            Assert.DoesNotContain(employeeId, response.Json);
    }

    /// <summary>Two answers that differ at most in <c>delivery</c> (C7: the first answer and every repeat are built from the
    /// same stored text).</summary>
    internal static void AssertSameAnswer(string first, string repeat)
    {
        var a = JsonNode.Parse(first)!.AsObject();
        var b = JsonNode.Parse(repeat)!.AsObject();
        a.Remove("delivery");
        b.Remove("delivery");
        Assert.True(JsonNode.DeepEquals(a, b), $"the answers differ beyond delivery.\nfirst:  {first}\nrepeat: {repeat}");
    }
}

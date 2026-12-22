using System.Globalization;
using System.Net;
using System.Text.Json;
using StatsTid.Tests.Regression.Contracts;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / 15230-T (AC-13, AC-14, contract C6): the shared routes and reads of the agreement-quota facts. A
/// quota ("entitlement config") belongs to the agreement code and OK version, so every fact works on a
/// test-unique code, and the clock is pinned by the caller (<c>AdminAt</c>).
/// </summary>
public abstract class AgreementQuotaFixture : DatedConfigDockerFixture
{
    protected static readonly DateOnly Today = new(2026, 11, 9);
    protected const string PreviousMonday = "2026-11-02";
    protected const string TodayText = "2026-11-09";

    protected static string Json(object value) => JsonSerializer.Serialize(value);

    /// <summary>A valid child-route quota body; a fact varies the numbers.</summary>
    protected static object Quota(
        string type, decimal annualQuota = 2m, decimal carryoverMax = 0m, int? resetMonth = null, int? minAge = null) => new
    {
        entitlementType = type,
        annualQuota,
        accrualModel = "IMMEDIATE",
        resetMonth = resetMonth ?? (type == "VACATION" ? 9 : 1),
        carryoverMax,
        proRateByPartTime = true,
        isPerEpisode = false,
        minAge,
        fullDayOnly = type is "CARE_DAY" or "SENIOR_DAY",
    };

    /// <summary>The same body for the other route, which also names the agreement key.</summary>
    protected static object TwinQuota(
        string code, string type, decimal annualQuota = 2m, decimal carryoverMax = 0m, int? resetMonth = null, int? minAge = null) => new
    {
        entitlementType = type,
        agreementCode = code,
        okVersion = Ok26,
        annualQuota,
        accrualModel = "IMMEDIATE",
        resetMonth = resetMonth ?? (type == "VACATION" ? 9 : 1),
        carryoverMax,
        proRateByPartTime = true,
        isPerEpisode = false,
        minAge,
        fullDayOnly = type is "CARE_DAY" or "SENIOR_DAY",
    };

    protected static Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, object? body = null, long? ifMatch = null)
        => client.SendAsync(SpecRuntimeTestSupport.JsonRequest(method, url, body is null ? null : Json(body), ifMatch));

    protected static string ChildUrl(Guid configId) => $"/api/agreement-configs/{configId}/entitlements";

    protected static string ChildUrl(Guid configId, Guid quotaId) => $"{ChildUrl(configId)}/{quotaId}";

    protected static async Task<JsonElement> ExpectAsync(HttpResponseMessage response, HttpStatusCode status, string what)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status,
            $"{what}: expected {(int)status}, got {(int)response.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    /// <summary>Creates a quota through the agreement's own route; returns its id (version 1).</summary>
    protected static async Task<Guid> CreateQuotaAsync(HttpClient client, Guid configId, object body, string what)
    {
        using var response = await SendAsync(client, HttpMethod.Post, ChildUrl(configId), body);
        var root = await ExpectAsync(response, HttpStatusCode.Created, what);
        return root.GetProperty("configId").GetGuid();
    }

    protected static async Task<bool> ReadOnlyFlagAsync(HttpClient client, Guid configId)
    {
        using var response = await client.GetAsync($"/api/agreement-configs/{configId}");
        var root = await ExpectAsync(response, HttpStatusCode.OK, $"read of {configId}");
        return root.GetProperty("entitlementsReadOnly").GetBoolean();
    }

    /// <summary>
    /// Everything the quota writes can leave behind for <paramref name="code"/>: the rows with their numbers and
    /// versions, the audit rows and the outbox events. Equal before and after means nothing was written.
    /// </summary>
    protected async Task<string> QuotaStateAsync(string code)
    {
        var rows = await ScalarAsync<string>(
            """
            SELECT COALESCE(string_agg(
                entitlement_type || ':' || annual_quota || ':' || carryover_max || ':' || reset_month || ':'
                || COALESCE(min_age::text, '-') || ':v' || version || ':' || COALESCE(effective_to::text, 'open'),
                ',' ORDER BY entitlement_type, effective_from), '')
            FROM entitlement_configs WHERE agreement_code = @code
            """, ("code", code));
        var audit = await CountAsync(
            "SELECT COUNT(*) FROM entitlement_config_audit WHERE agreement_code = @code", ("code", code));
        var events = await CountAsync(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id LIKE @stream",
            ("stream", $"entitlement-config-%-{code}-{Ok26}"));
        return string.Create(CultureInfo.InvariantCulture, $"rows=[{rows}] audit={audit} events={events}");
    }

    /// <summary>
    /// The row may edit: the flag is false and create, change and delete all succeed, using
    /// <paramref name="freeType"/> (no quota of that type may exist yet for the code).
    /// </summary>
    protected async Task AssertMayEditAsync(HttpClient client, Guid configId, string freeType, string what)
    {
        Assert.False(await ReadOnlyFlagAsync(client, configId), $"{what}: entitlementsReadOnly must be false");

        var id = await CreateQuotaAsync(client, configId, Quota(freeType, annualQuota: 2m), $"{what}: create");
        using (var put = await SendAsync(client, HttpMethod.Put, ChildUrl(configId, id), Quota(freeType, annualQuota: 3m), 1))
        {
            var root = await ExpectAsync(put, HttpStatusCode.OK, $"{what}: change");
            Assert.Equal(3m, root.GetProperty("annualQuota").GetDecimal());
        }
        using var delete = await SendAsync(client, HttpMethod.Delete, ChildUrl(configId, id), ifMatch: 2);
        await ExpectAsync(delete, HttpStatusCode.NoContent, $"{what}: delete");
    }

    /// <summary>
    /// The row may not edit: the flag is true, all three writes answer 409 and nothing is written.
    /// <paramref name="activeConfigId"/> non-null also asserts the C6 body naming that row.
    /// </summary>
    protected async Task AssertMayNotEditAsync(
        HttpClient client, Guid configId, string code, Guid existingQuotaId, string existingType, long existingVersion,
        Guid? activeConfigId, string what)
    {
        Assert.True(await ReadOnlyFlagAsync(client, configId), $"{what}: entitlementsReadOnly must be true");
        var before = await QuotaStateAsync(code);

        var writes = new (string Name, HttpMethod Method, string Url, object? Body, long? IfMatch)[]
        {
            ("create", HttpMethod.Post, ChildUrl(configId), Quota("SENIOR_DAY"), null),
            ("change", HttpMethod.Put, ChildUrl(configId, existingQuotaId), Quota(existingType, annualQuota: 9m), existingVersion),
            ("delete", HttpMethod.Delete, ChildUrl(configId, existingQuotaId), null, existingVersion),
        };
        foreach (var write in writes)
        {
            using var response = await SendAsync(client, write.Method, write.Url, write.Body, write.IfMatch);
            var root = await ExpectAsync(response, HttpStatusCode.Conflict, $"{what}: {write.Name}");
            if (activeConfigId is { } active)
            {
                Assert.Equal(
                    new[] { "activeConfigId", "error", "message" },
                    root.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
                Assert.Equal("entitlements_read_only", root.GetProperty("error").GetString());
                Assert.Equal(active, root.GetProperty("activeConfigId").GetGuid());
                Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
            }
        }

        Assert.Equal(before, await QuotaStateAsync(code));
    }
}

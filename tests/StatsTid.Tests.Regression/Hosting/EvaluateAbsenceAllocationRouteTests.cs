using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using StatsTid.Auth;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Security;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Regression.Hosting;

/// <summary>
/// S150 TASK-15000-T (AC-0.2 / REF:275; the absence route's facts) - the real Rule Engine host, in
/// process, with no database. Not Docker-gated.
///
/// <para>
/// <b>Plain language.</b> When payroll sends an absence request with the segment's agreement
/// configuration and time entries, each <c>ABSENCE_CALC</c> pay line must carry the hours its day allocates
/// the absence, and an absence that gets nothing must have no line at all (a 0-hour line is noise at the
/// payroll boundary); the timeline route must name that absence as clipped instead, so nothing vanishes
/// silently. A request carrying only one of the two new members is refused with a fixed sentence (the
/// implementation's own reading, TASK-15000's declared deviation 1, pinned as built). A request carrying
/// neither is refused too, with the config sentence (S150 TASK-15093-T, R-D92);
/// <c>EngineConfigRequiredTests.EvaluateAbsence_RequestWithoutConfigOrEntries_Refused400FixedSentence</c> and its
/// refusal matrix pin that.
/// </para>
///
/// <para>
/// <b>Kind N</b> (names <c>ClippedAbsences</c> and the route's new <c>config</c> and <c>entries</c>
/// members). Expected values by hand from r3.1 P-1 / P-2: a 35-hour week plans 7.0 h a day, so a 7.4 h vacation
/// row is allocated 7.0; an 18.5-hour week plans 3.7 h a day, sick 3.7 takes it all and vacation 3.7 gets 0.
/// Red conditions: 15000-T/M-1 (a row granted its stored hours) turns the 7.0 line red; 15000-T/M-5 (a line emitted for a row
/// allocated 0) turns the "no VACATION line" fact red; 15000-T/M-2 turns the clip list red where the quota row would
/// be the one served first; 15000-T/M-8 (the profile/config check, <c>ProfileConfig</c>, replaced with a pass-through)
/// turns <c>ConfigOfAnotherOkVersion_IsRefused_400FixedSentence</c> red, and the half-sent request fact too,
/// because the pass-through also drops the null-config refusal.
/// </para>
/// </summary>
public sealed class EvaluateAbsenceAllocationRouteTests
    : IClassFixture<RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly DateOnly Wednesday = new(2026, 9, 16);

    private readonly RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory _factory;

    public EvaluateAbsenceAllocationRouteTests(RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory factory)
    {
        _factory = factory;
    }

    private static object Profile() => new
    {
        employeeId = "EMP001",
        agreementCode = "HK",
        okVersion = "OK26",
        employmentCategory = "STANDARD",
    };

    private static AgreementRuleConfig Week(decimal weeklyHours) =>
        EngineConfigRequests.With(EngineConfigRequests.Config("HK", "OK26"), nameof(AgreementRuleConfig.WeeklyNormHours), weeklyHours);

    private static object Absence(string type, decimal hours) => new
    {
        employeeId = "EMP001",
        date = Wednesday,
        absenceType = type,
        hours,
        agreementCode = "HK",
        okVersion = "OK26",
    };

    /// <summary>
    /// Kind N. The register's day: 7.4 vacation on a 35-hour week (7.0 planned): one line, 7.0 hours.
    /// Red conditions: 15000-T/M-1 gives 7.4.
    /// </summary>
    [Fact]
    public async Task ConfigAndEntries_LineCarriesTheAllocatedHours()
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile(),
            absences = new[] { Absence(AbsenceTypes.Vacation, 7.4m) },
            periodStart = Wednesday,
            periodEnd = Wednesday,
            config = Week(35.0m),
            entries = Array.Empty<object>(),
        });

        Assert.Equal(HttpStatusCode.OK, status);
        var lines = body.GetProperty("lineItems").EnumerateArray().ToList();
        Assert.Single(lines);
        Assert.Equal("VACATION", lines[0].GetProperty("timeType").GetString());
        Assert.Equal(7.0m, lines[0].GetProperty("hours").GetDecimal());
    }

    /// <summary>
    /// Kind N. The zero-use day (REF:275): sick 3.7 and vacation 3.7 on a 3.7 h day: the sick line is 3.7,
    /// and the vacation row, allocated 0, has no line. Red conditions: 15000-T/M-5 adds a 0-hour VACATION line.
    /// </summary>
    [Fact]
    public async Task ARowAllocatedZero_HasNoLine()
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile(),
            absences = new[] { Absence(AbsenceTypes.SickDay, 3.7m), Absence(AbsenceTypes.Vacation, 3.7m) },
            periodStart = Wednesday,
            periodEnd = Wednesday,
            config = Week(18.5m),
            entries = Array.Empty<object>(),
        });

        Assert.Equal(HttpStatusCode.OK, status);
        var lines = body.GetProperty("lineItems").EnumerateArray()
            .Select(l => (l.GetProperty("timeType").GetString(), l.GetProperty("hours").GetDecimal())).ToList();
        Assert.Equal([("SICK_DAY", 3.7m)], lines);
    }

    /// <summary>
    /// Kind N. The same zero-use day on the timeline route: the clipped row is named, stored 3.7, credited 0
    /// (the other half of "a row allocated 0 emits no line on condition that ClippedAbsences names it"), and
    /// the flex difference is 0. Red conditions: a core that credited stored hours leaves the member absent
    /// (null is not written) and the credit 7.4.
    /// </summary>
    [Fact]
    public async Task Timeline_NamesTheRowAllocatedZero_InClippedAbsences()
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = Wednesday,
            periodEnd = Wednesday,
            pieces = new[]
            {
                new
                {
                    from = Wednesday,
                    to = Wednesday,
                    partTimeFraction = 1.0m,
                    agreementCode = "HK",
                    config = Week(18.5m),
                },
            },
            entries = Array.Empty<object>(),
            absences = new[] { Absence(AbsenceTypes.SickDay, 3.7m), Absence(AbsenceTypes.Vacation, 3.7m) },
            previousFlexBalance = 0m,
        });

        Assert.Equal(HttpStatusCode.OK, status);
        var flex = body.GetProperty("flex");
        var clipped = flex.GetProperty("clippedAbsences").EnumerateArray().ToList();
        Assert.Multiple(
            () => Assert.Equal(3.7m, flex.GetProperty("absenceNormCredits").GetDecimal()),
            () => Assert.Equal(0m, flex.GetProperty("delta").GetDecimal()),
            () => Assert.Single(clipped),
            () => Assert.Equal("VACATION", clipped[0].GetProperty("absenceType").GetString()),
            () => Assert.Equal(3.7m, clipped[0].GetProperty("stored").GetDecimal()),
            () => Assert.Equal(0m, clipped[0].GetProperty("credited").GetDecimal()));
    }

    /// <summary>
    /// Kind R (a day where everything fits keeps the old response shape): no clipped row, so the member is
    /// absent from the JSON, not an empty list. Red conditions: an empty list written for a clip-free day.
    /// </summary>
    [Fact]
    public async Task Timeline_WithNothingClipped_OmitsClippedAbsences()
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = Wednesday,
            periodEnd = Wednesday,
            pieces = new[]
            {
                new { from = Wednesday, to = Wednesday, partTimeFraction = 1.0m, agreementCode = "HK", config = Week(37.0m) },
            },
            entries = Array.Empty<object>(),
            absences = new[] { Absence(AbsenceTypes.Vacation, 7.4m) },
            previousFlexBalance = 0m,
        });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(body.GetProperty("flex").TryGetProperty("clippedAbsences", out _));
    }

    /// <summary>
    /// Kind N (TASK-15000's declared deviation 1, pinned as built). Entries without a config is refused
    /// with the config sentence; a config without entries with the entries sentence; the body holds
    /// <c>success</c> and <c>error</c> only (value-free, SEC-039). Red conditions: either half answered 200
    /// (the missing member silently treated as empty or as stored-hours).
    /// </summary>
    [Fact]
    public async Task HalfSentRequest_IsRefused_400FixedSentence()
    {
        var entriesOnly = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile(),
            absences = new[] { Absence(AbsenceTypes.Vacation, 7.4m) },
            periodStart = Wednesday,
            periodEnd = Wednesday,
            entries = Array.Empty<object>(),
        });
        var configOnly = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile(),
            absences = new[] { Absence(AbsenceTypes.Vacation, 7.4m) },
            periodStart = Wednesday,
            periodEnd = Wednesday,
            config = Week(35.0m),
        });

        AssertRefusal(entriesOnly.Status, entriesOnly.Body, "An agreement configuration is required.");
        AssertRefusal(configOnly.Status, configOnly.Body, "The time entries are required with an agreement configuration.");
    }

    /// <summary>
    /// Kind N (names the route's new <c>config</c> member; the refusal is <c>ProfileConfig</c>, A-10). An
    /// HK/OK26 profile with an OK24 config and entries is refused with the fixed sentence, so a pay line is
    /// never bounded by another OK version's norm. Red conditions: 15000-T/M-8 (the <c>ProfileConfig</c> call in
    /// <c>RuleRegistry.EvaluateAbsenceRule</c> replaced with a pass-through) answers 200.
    /// </summary>
    [Fact]
    public async Task ConfigOfAnotherOkVersion_IsRefused_400FixedSentence()
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile(),
            absences = new[] { Absence(AbsenceTypes.Vacation, 7.4m) },
            periodStart = Wednesday,
            periodEnd = Wednesday,
            config = EngineConfigRequests.Config("HK", "OK24"),
            entries = Array.Empty<object>(),
        });

        AssertRefusal(status, body, "The agreement configuration names another agreement code or OK version than the profile.");
    }

    private static void AssertRefusal(HttpStatusCode status, JsonElement body, string sentence)
    {
        Assert.Equal(HttpStatusCode.BadRequest, status);
        var members = body.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { "error", "success" }, members);
        Assert.False(body.GetProperty("success").GetBoolean());
        Assert.Equal(sentence, body.GetProperty("error").GetString());
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string path, object body)
    {
        var tokenService = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory.DevSigningKey,
            ExpirationMinutes = 60,
        });
        var token = tokenService.GenerateToken(
            employeeId: "system:evaluate-absence-allocation-test",
            name: "Absence allocation test",
            role: StatsTidRoles.Employee,
            agreementCode: "system");

        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, Web), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _factory.CreateClient().SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
    }
}

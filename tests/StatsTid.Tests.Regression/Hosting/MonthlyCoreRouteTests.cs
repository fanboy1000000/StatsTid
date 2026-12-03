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
/// S150 TASK-15030-T (AC-2.3's three timeline rows; AC-2.20's marker; R-D47's pins of TASK-15030's accepted
/// deviations) - the real Rule Engine host, in process, with no database. Not Docker-gated.
///
/// <para>
/// <b>Plain language.</b> The engine's HTTP routes are what payroll talks to. A request the engine cannot read
/// (an unknown credit basis, a customary day it cannot value, a part-time fraction outside 0 to 1) must come back
/// as a fixed 400 sentence that echoes no value, never as a crash (500) and never as a silently guessed answer.
/// And the timeline route answers three result rows, in a fixed order, and the new evaluation marker.
/// </para>
///
/// <para>
/// <b>Kinds.</b> The three rows and the marker are kind R / F (the marker: <c>monthly-norm-v1</c> fails on the base,
/// which answers <c>weekly-timeline-v4</c>). The 400 facts for the unknown basis, the customs and the fraction
/// bound on the absence and legacy routes are kind F (master answers 200 or does not read the member); the customs
/// rows are kind N (they send <c>customaryDays</c>), proven red by the mutation named on the unit fact they mirror
/// (<c>MonthlyCoreTests.AnUnreadableCustomaryDay_IsRefusedByName_OnBothEntryPoints</c>: the check removed answers
/// 200). Expected sentences are the spec's fixed texts as TASK-15030 declared them.
/// </para>
/// </summary>
public sealed class MonthlyCoreRouteTests
    : IClassFixture<RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private const string BasisSentence =
        "The agreement configuration's PaidAbsenceCreditBasis must be PARAGRAPH_7_NR_2, OFFICE_HOURS or none, " +
        "and each office-hours window must start and end on whole minutes and end after it starts.";
    private const string WindowSentence = "A customary day from a clock time needs a well-formed office-hours window on its weekday.";
    private const string PartSentence =
        "A customary day needs a part of WHOLE_DAY, FROM_TIME with a clock time on a whole minute, or HOURS with hours of at least 0.";
    private const string KindSentence =
        "A customary day needs Kind PAID_DAY_OFF with PaidMode GIVEN_TO_ALL or ON_REQUEST, or Kind CLOSURE_DAY.";
    private const string ListSentence = "CustomaryDays may not contain null or two entries for one day.";
    private const string TimelineFractionSentence = "A piece's PartTimeFraction must be greater than 0 and at most 1.";
    private const string AbsenceFractionSentence = "The profile's PartTimeFraction must be greater than 0 and at most 1.";

    private static readonly DateOnly Friday = new(2026, 6, 5);
    private static readonly DateOnly Monday = new(2026, 6, 8);

    private readonly RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory _factory;

    public MonthlyCoreRouteTests(RuleClassificationsLeastPrivilegeAcceptTests.RuleEngineHostFactory factory)
    {
        _factory = factory;
    }

    private static object Profile(decimal fraction = 1.0m) => new
    {
        employeeId = "EMP001",
        agreementCode = "HK",
        okVersion = "OK26",
        employmentCategory = "STANDARD",
        partTimeFraction = fraction,
    };

    private static object Absence(DateOnly day) => new
    {
        employeeId = "EMP001",
        date = day,
        absenceType = AbsenceTypes.Vacation,
        hours = 7.4m,
        agreementCode = "HK",
        okVersion = "OK26",
    };

    private static AgreementRuleConfig Hk26() => EngineConfigRequests.Config("HK", "OK26");

    private static object Custom(string kind, string part, string? mode, string? fromTime = null, decimal? hours = null) => new
    {
        date = Friday,
        kind,
        part,
        partFromTime = fromTime,
        partHours = hours,
        paidMode = mode,
    };

    private static (AgreementRuleConfig Config, object?[] Customs, string Sentence) Refused(string name)
    {
        var friday = EngineConfigRequests.With(
            EngineConfigRequests.With(Hk26(), nameof(AgreementRuleConfig.PaidAbsenceCreditBasis), "OFFICE_HOURS"),
            nameof(AgreementRuleConfig.OfficeHours),
            new List<OfficeHoursWindow> { new(DayOfWeek.Friday, new TimeOnly(8, 0), new TimeOnly(16, 0)) });
        return name switch
        {
            "unknown-basis" => (EngineConfigRequests.With(Hk26(), nameof(AgreementRuleConfig.PaidAbsenceCreditBasis), "FOO"), [], BasisSentence),
            "from-time-without-a-window" => (Hk26(), [Custom("PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL", "12:00:00")], WindowSentence),
            "unknown-part" => (friday, [Custom("PAID_DAY_OFF", "QUARTER_DAY", "GIVEN_TO_ALL")], PartSentence),
            "unknown-kind" => (friday, [Custom("HALF_DAY_OFF", "WHOLE_DAY", "GIVEN_TO_ALL")], KindSentence),
            "two-entries-for-one-day" => (friday,
                [Custom("PAID_DAY_OFF", "WHOLE_DAY", "GIVEN_TO_ALL"), Custom("PAID_DAY_OFF", "WHOLE_DAY", "ON_REQUEST")], ListSentence),
            "a-null-entry" => (friday, [null], ListSentence),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };
    }

    // ===========================================================================================
    // The timeline route: three rows, the marker, the month's flex
    // ===========================================================================================

    /// <summary>
    /// <b>Kind F for the marker and the overtime row, R for the order</b> (AC-2.3; AC-2.20; REF:294). ADR-043's worked
    /// example over HTTP: HK, OK24, 1-30 June 2025, 7.40 h on each of the 20 working days (every weekday but Monday
    /// 9 June) plus 6.00 h on Tuesday 17 June. The answer holds three result rows in the order <c>OVERTIME_CALC</c>,
    /// <c>NORM_CHECK_37H</c>, <c>FLEX_BALANCE</c>; the overtime row has no line; <c>evaluationModel</c> is
    /// <c>monthly-norm-v1</c>; flex worked 154.00, norm 148.00, delta and new balance +6.00. Red conditions: on master
    /// the marker is <c>weekly-timeline-v4</c>, the overtime row holds OVERTIME_50 3.00 and OVERTIME_100 3.00, and the
    /// delta is -1.40; a reordered or dropped row fails the ordered rule-id list.
    /// </summary>
    [Fact]
    public async Task Timeline_AnswersThreeRowsInOrder_TheMarker_AndTheMonthsFlex()
    {
        var entries = new List<object>();
        for (var day = new DateOnly(2025, 6, 2); day <= new DateOnly(2025, 6, 30); day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || day == new DateOnly(2025, 6, 9))
                continue;
            entries.Add(new { employeeId = "EMP001", date = day, hours = 7.40m, agreementCode = "HK", okVersion = "OK24" });
        }
        entries.Add(new { employeeId = "EMP001", date = new DateOnly(2025, 6, 17), hours = 6.00m, agreementCode = "HK", okVersion = "OK24" });

        var (status, body) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = new DateOnly(2025, 6, 1),
            periodEnd = new DateOnly(2025, 6, 30),
            pieces = new[]
            {
                new
                {
                    from = new DateOnly(2025, 6, 1),
                    to = new DateOnly(2025, 6, 30),
                    partTimeFraction = 1.0m,
                    agreementCode = "HK",
                    config = EngineConfigRequests.Config("HK", "OK24"),
                },
            },
            entries,
            absences = Array.Empty<object>(),
            previousFlexBalance = 0m,
        });

        Assert.Equal(HttpStatusCode.OK, status);
        var rows = body.GetProperty("results").EnumerateArray().ToList();
        var flex = body.GetProperty("flex");
        Assert.Multiple(
            () => Assert.Equal(["OVERTIME_CALC", "NORM_CHECK_37H", "FLEX_BALANCE"], rows.Select(r => r.GetProperty("ruleId").GetString()).ToList()),
            () => Assert.Equal(0, rows[0].GetProperty("lineItems").GetArrayLength()),
            () => Assert.Equal("monthly-norm-v1", body.GetProperty("evaluationModel").GetString()),
            () => Assert.Equal(154.00m, flex.GetProperty("workedHours").GetDecimal()),
            () => Assert.Equal(148.00m, flex.GetProperty("effectiveNorm").GetDecimal()),
            () => Assert.Equal(6.00m, flex.GetProperty("delta").GetDecimal()),
            () => Assert.Equal(6.00m, flex.GetProperty("newBalance").GetDecimal()));
    }

    // ===========================================================================================
    // The refusals: a fixed 400 sentence, never a 500 (R-D47: TASK-15030's accepted deviations)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind F / N</b> (R-5a-118's carry; deviations 4 and 5 of TASK-15030, accepted at R-D47). The timeline route
    /// answers a configuration or customary day it cannot read with a fixed 400 whose body holds <c>success</c> and
    /// <c>error</c> only (value-free, SEC-039), with the sentence by name; the day is Friday 5 June 2026 and holds
    /// an absence, so the day's inputs are read. Red conditions: a route without the catch answers 500 (an unhandled
    /// <c>AgreementConfigRefusedException</c>); a core without the check answers 200.
    /// </summary>
    [Theory]
    [InlineData("unknown-basis")]
    [InlineData("from-time-without-a-window")]
    [InlineData("unknown-part")]
    [InlineData("unknown-kind")]
    [InlineData("two-entries-for-one-day")]
    [InlineData("a-null-entry")]
    public async Task Timeline_UnreadableInput_Is400FixedSentence_Never500(string name)
    {
        var (config, customs, sentence) = Refused(name);

        var (status, body) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            pieces = new[]
            {
                new { from = Friday, to = Friday, partTimeFraction = 1.0m, agreementCode = "HK", config },
            },
            entries = Array.Empty<object>(),
            absences = new[] { Absence(Friday) },
            previousFlexBalance = 0m,
            customaryDays = customs,
        });

        AssertRefusal(status, body, sentence);
    }

    /// <summary>
    /// <b>Kind F / N</b> (R-5a-118's carry; deviations 4 and 5). The absence route, the same unreadable inputs, the
    /// same fixed 400 sentences. Red conditions: master ignores the basis and the customs (200).
    /// </summary>
    [Theory]
    [InlineData("unknown-basis")]
    [InlineData("from-time-without-a-window")]
    [InlineData("unknown-part")]
    [InlineData("unknown-kind")]
    [InlineData("two-entries-for-one-day")]
    [InlineData("a-null-entry")]
    public async Task AbsenceRoute_UnreadableInput_Is400FixedSentence_Never500(string name)
    {
        var (config, customs, sentence) = Refused(name);

        var (status, body) = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile(),
            absences = new[] { Absence(Friday) },
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            config,
            entries = Array.Empty<object>(),
            customaryDays = customs,
        });

        AssertRefusal(status, body, sentence);
    }

    /// <summary>
    /// <b>Kind N</b> (deviation 5). Customary days sent on the stored-hours absence path (no config, no entries) are
    /// refused with the fixed sentence, 400. Red conditions: the customs are silently dropped (200).
    /// </summary>
    [Fact]
    public async Task AbsenceRoute_CustomsWithoutConfigAndEntries_Is400()
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile(),
            absences = new[] { Absence(Friday) },
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            customaryDays = new[] { Custom("PAID_DAY_OFF", "WHOLE_DAY", "GIVEN_TO_ALL") },
        });

        AssertRefusal(status, body, "Customary days are read only with an agreement configuration and time entries.");
    }

    /// <summary>
    /// <b>Kind F</b> (R-5a-118's carry). The absence route with a config and entries refuses a profile fraction of 0
    /// or 1.01 with the fixed 400 sentence. Red conditions: master answers 200.
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.01)]
    public async Task AbsenceRoute_FractionOutsideZeroToOne_Is400(double fraction)
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-absence", new
        {
            profile = Profile((decimal)fraction),
            absences = new[] { Absence(Monday) },
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            config = Hk26(),
            entries = Array.Empty<object>(),
        });

        AssertRefusal(status, body, AbsenceFractionSentence);
    }

    /// <summary>
    /// <b>Kind R</b> (the timeline route's existing refusal). A piece with a fraction of 0 or 1.01 is refused 400 with
    /// its fixed sentence. Red conditions: the check removed answers 200 on a norm of 0 or 1.01 times the day.
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.01)]
    public async Task Timeline_FractionOutsideZeroToOne_Is400(double fraction)
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            pieces = new[]
            {
                new { from = Monday, to = Monday, partTimeFraction = (decimal)fraction, agreementCode = "HK", config = Hk26() },
            },
            entries = Array.Empty<object>(),
            absences = Array.Empty<object>(),
            previousFlexBalance = 0m,
        });

        AssertRefusal(status, body, TimelineFractionSentence);
    }

    /// <summary>
    /// <b>Kind F</b> (deviation 6: the fraction bound in the core, so every route that reaches it is held to it).
    /// <c>evaluate-flex</c> with a profile fraction of 0 answers 400 with its existing fixed failure text; the legacy
    /// <c>evaluate</c> route (<c>OVERTIME_CALC</c>) answers 400 with a failed result carrying the sentence. Neither is
    /// a 500. Red conditions: master answers 200 on both.
    /// </summary>
    [Fact]
    public async Task LegacyAndFlexRoutes_FractionOfZero_Is400_NotA500()
    {
        var flex = await PostAsync("/api/rules/evaluate-flex", new
        {
            profile = Profile(0m),
            entries = Array.Empty<object>(),
            absences = Array.Empty<object>(),
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            previousBalance = 0m,
            config = Hk26(),
        });
        var legacy = await PostAsync("/api/rules/evaluate", new
        {
            ruleId = "OVERTIME_CALC",
            profile = Profile(0m),
            entries = Array.Empty<object>(),
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            config = Hk26(),
        });

        Assert.Multiple(
            () => Assert.Equal(HttpStatusCode.BadRequest, flex.Status),
            () => Assert.Contains("Flex balance evaluation failed", flex.Body.GetRawText()),
            () => Assert.Equal(HttpStatusCode.BadRequest, legacy.Status),
            () => Assert.False(legacy.Body.GetProperty("success").GetBoolean()),
            () => Assert.Equal(TimelineFractionSentence, legacy.Body.GetProperty("errorMessage").GetString()));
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
            employeeId: "system:monthly-core-route-test",
            name: "Monthly core route test",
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

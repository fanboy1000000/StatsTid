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
    /// <b>Kind N</b> (deviation 5). Customary days sent with no config and no entries are refused, 400, with the
    /// config sentence the route gives any request without a configuration (S1). Customs are never dropped silently.
    /// S150 TASK-15093-T (R-D92): kind F, re-pinned: on the parent the refusal
    /// was a sentence of its own, produced by a path the engine no longer has. Red conditions: the customs are
    /// silently dropped (200), or the request is answered from stored hours (15093-T/L-7).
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

        // S150 TASK-15093-T: re-pinned onto S1
        AssertRefusal(status, body, "An agreement configuration is required.");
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

    // ===========================================================================================
    // S150 TASK-15031-T: the stretch settlement over HTTP (R-D51: the accepted deviations, the JSON spelling)
    // ===========================================================================================

    private static List<object> June2026Entries()
    {
        var entries = new List<object>();
        for (var day = new DateOnly(2026, 6, 1); day <= new DateOnly(2026, 6, 30); day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            // 12.40 h on Monday 22 June (an extra 5.00), 7.40 h on every other weekday.
            var hours = day == new DateOnly(2026, 6, 22) ? 12.40m : 7.40m;
            entries.Add(new { employeeId = "EMP001", date = day, hours, agreementCode = "HK", okVersion = "OK26" });
        }

        return entries;
    }

    private static object June(int from, int to, bool on) => new
    {
        from = new DateOnly(2026, 6, from),
        to = new DateOnly(2026, 6, to),
        partTimeFraction = 1.0m,
        agreementCode = "HK",
        config = Hk26(),
        onFlexScheme = on,
    };

    /// <summary>
    /// <b>Kind N</b> (R-D51: the new result members' JSON spelling is contract; TASK-15031's report). The timeline route
    /// answers the stretch settlement of the intra-month fixture (opening +10.00; on 1-9 June, off 10-19, on from 20; 12.40 h
    /// on Monday 22 June; <c>onFlexSchemeDayAfter</c> true) with camelCase members: <c>capState</c>
    /// <c>NO_CAP_CONFIGURED</c>, <c>capRemovedHours</c> 0, <c>exits</c> one entry (<c>date</c> 2026-06-09, <c>kind</c>
    /// <c>LEFT_SCHEME</c>, <c>balance</c> 10.00), <c>exitForfeitedHours</c> 10.00, <c>exitDeficitHours</c> 0,
    /// <c>lastExitKind</c> <c>LEFT_SCHEME</c>, <c>lastExitDate</c> 2026-06-09, <c>dailyCapExcessHours</c> 0,
    /// <c>newBalance</c> 5.00, and <b>no</b> <c>minusCapBreachHours</c> member (null is left out). A month with no exit
    /// (the same request, one piece on the scheme all month, opening 10.00) answers no <c>exits</c>, <c>exitForfeitedHours</c>,
    /// <c>exitDeficitHours</c>, <c>lastExitKind</c> or <c>lastExitDate</c> member, but <c>capRemovedHours</c> 0 and
    /// <c>newBalance</c> 15.00. Identities: 10 + 5 - 0 - 10 + 0 = 5; 10 + 5 - 0 - 0 + 0 = 15. Red conditions: a route that
    /// drops a member, spells it otherwise or leaves the null ones in fails the member lists; 15031-T/L-1 gives 0 for the
    /// forfeited sum.
    /// </summary>
    [Fact]
    public async Task Timeline_AnswersTheStretchSettlement_WithTheContractsJsonSpelling()
    {
        var (status, body) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            pieces = new[] { June(1, 9, true), June(10, 19, false), June(20, 30, true) },
            entries = June2026Entries(),
            absences = Array.Empty<object>(),
            previousFlexBalance = 10m,
            onFlexSchemeDayAfter = true,
        });
        var (noExitStatus, noExitBody) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            pieces = new[] { June(1, 30, true) },
            entries = June2026Entries(),
            absences = Array.Empty<object>(),
            previousFlexBalance = 10m,
            onFlexSchemeDayAfter = true,
        });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(HttpStatusCode.OK, noExitStatus);
        var flex = body.GetProperty("flex");
        var exit = Assert.Single(flex.GetProperty("exits").EnumerateArray());
        var noExit = noExitBody.GetProperty("flex");
        Assert.Multiple(
            () => Assert.Equal("NO_CAP_CONFIGURED", flex.GetProperty("capState").GetString()),
            () => Assert.Equal(0m, flex.GetProperty("capRemovedHours").GetDecimal()),
            () => Assert.Equal("2026-06-09", exit.GetProperty("date").GetString()),
            () => Assert.Equal("LEFT_SCHEME", exit.GetProperty("kind").GetString()),
            () => Assert.Equal(10.00m, exit.GetProperty("balance").GetDecimal()),
            () => Assert.Equal(10.00m, flex.GetProperty("exitForfeitedHours").GetDecimal()),
            () => Assert.Equal(0m, flex.GetProperty("exitDeficitHours").GetDecimal()),
            () => Assert.Equal("LEFT_SCHEME", flex.GetProperty("lastExitKind").GetString()),
            () => Assert.Equal("2026-06-09", flex.GetProperty("lastExitDate").GetString()),
            () => Assert.Equal(0m, flex.GetProperty("dailyCapExcessHours").GetDecimal()),
            () => Assert.Equal(5.00m, flex.GetProperty("newBalance").GetDecimal()),
            () => Assert.False(flex.TryGetProperty("minusCapBreachHours", out _)),
            () => Assert.Equal(0m, noExit.GetProperty("capRemovedHours").GetDecimal()),
            () => Assert.Equal(15.00m, noExit.GetProperty("newBalance").GetDecimal()),
            () => Assert.False(noExit.TryGetProperty("exits", out _)),
            () => Assert.False(noExit.TryGetProperty("exitForfeitedHours", out _)),
            () => Assert.False(noExit.TryGetProperty("exitDeficitHours", out _)),
            () => Assert.False(noExit.TryGetProperty("lastExitKind", out _)),
            () => Assert.False(noExit.TryGetProperty("lastExitDate", out _)));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D51: the four setting refusals, each sentence by name, 400 on the routes). A configuration whose
    /// flex setting cannot be read is refused on the timeline route with the fixed, value-free 400 body (<c>success</c>
    /// and <c>error</c> only). The settings are the four of the unit fact
    /// <c>FlexCapTests.ABadFlexSetting_IsRefusedByName_AtTheCapTest</c> (<c>WEEK</c>, <c>YEAR</c>, <c>PAYOUT</c>,
    /// <c>PAY_NEGATIVE</c>), each sentence asserted. Red conditions: a route without the catch answers 500; a core without
    /// the check answers 200 (mutation: the setting check removed from the cap test).
    /// </summary>
    [Theory]
    [InlineData("FlexSettlementPeriod", "WEEK", "The agreement configuration's FlexSettlementPeriod must be MONTH or none.")]
    [InlineData("FlexCapTestPeriod", "YEAR", "The agreement configuration's FlexCapTestPeriod must be MONTH or none.")]
    [InlineData("FlexAboveCapAction", "PAYOUT", "The agreement configuration's FlexAboveCapAction must be FORFEIT, PAY_1_1 or none.")]
    [InlineData("FlexLeavingAction", "PAY_NEGATIVE", "The agreement configuration's FlexLeavingAction must be FORFEIT_POSITIVE_RECORD_NEGATIVE or none.")]
    public async Task ABadFlexSetting_Is400FixedSentence_OnTheTimelineRoute(string setting, string value, string sentence)
    {
        var bad = EngineConfigRequests.With(Hk26(), setting, value);

        var (status, body) = await PostAsync("/api/rules/evaluate-timeline", new
        {
            employeeId = "EMP001",
            periodStart = new DateOnly(2026, 6, 1),
            periodEnd = new DateOnly(2026, 6, 30),
            pieces = new[]
            {
                new
                {
                    from = new DateOnly(2026, 6, 1), to = new DateOnly(2026, 6, 30), partTimeFraction = 1.0m,
                    agreementCode = "HK", config = bad,
                },
            },
            entries = Array.Empty<object>(),
            absences = Array.Empty<object>(),
            previousFlexBalance = 0m,
        });

        AssertRefusal(status, body, sentence);
    }

    /// <summary>
    /// <b>Kind N</b> (accepted deviation 8's consequence, R-D51: every route runs the flex settlement, so a bad flex setting
    /// is refused on the legacy norm and overtime routes too). The bad above-cap action (<c>PAYOUT</c>) on the flex route
    /// and on the legacy <c>evaluate</c> route for <c>OVERTIME_CALC</c> and <c>NORM_CHECK_37H</c>: 400 with the fixed
    /// sentence. Red conditions: as the timeline fact.
    /// </summary>
    [Theory]
    [InlineData("evaluate-flex", null)]
    [InlineData("evaluate", "OVERTIME_CALC")]
    [InlineData("evaluate", "NORM_CHECK_37H")]
    public async Task ABadFlexSetting_Is400_OnTheFlexAndLegacyNormAndOvertimeRoutes(string route, string? ruleId)
    {
        var bad = EngineConfigRequests.With(Hk26(), "FlexAboveCapAction", "PAYOUT");
        var periodStart = new DateOnly(2026, 6, 1);
        var periodEnd = new DateOnly(2026, 6, 30);

        var (status, body) = route == "evaluate-flex"
            ? await PostAsync("/api/rules/evaluate-flex", new
            {
                profile = Profile(), entries = Array.Empty<object>(), absences = Array.Empty<object>(),
                periodStart, periodEnd, previousBalance = 0m, config = bad,
            })
            : await PostAsync("/api/rules/evaluate", new
            {
                ruleId, profile = Profile(), entries = Array.Empty<object>(),
                periodStart, periodEnd, config = bad,
            });

        AssertRefusal(status, body, "The agreement configuration's FlexAboveCapAction must be FORFEIT, PAY_1_1 or none.");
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

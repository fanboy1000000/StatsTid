using StatsTid.Tests.Shared;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

public class SupplementRuleTests
{
    private static EmploymentProfile CreateProfile(string agreement = "HK") => new()
    {
        EmployeeId = "EMP001",
        AgreementCode = agreement,
        OkVersion = "OK24",
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m
    };

    private static TimeEntry CreateEntry(DateOnly date, decimal hours, TimeOnly? start = null, TimeOnly? end = null) => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        StartTime = start,
        EndTime = end,
        AgreementCode = "HK",
        OkVersion = "OK24"
    };

    [Fact]
    public void AC_AllSupplementsDisabled_ReturnsEmpty()
    {
        var profile = CreateProfile("AC");
        var config = EngineConfigRequests.Config("AC", "OK24");
        var monday = new DateOnly(2024, 4, 6); // Saturday
        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 8m, new TimeOnly(9, 0), new TimeOnly(17, 0))
        };

        var result = SupplementRule.Evaluate(profile, entries, monday, monday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, REF:190: <c>SupplementRule.Evaluate</c> returns no lines in stage 1; the
    /// timed supplements wait for stage 2's decided hours). Kind F: master returns one EVENING_SUPPLEMENT line of 4 h at 1.25. HK, OK24, Tuesday 9 April 2024, 4 h worked 18:00-22:00 (evening window 17-23): no line.
    /// </summary>
    [Fact]
    public void HK_EveningWork_ReturnsNoSupplementLine()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var tuesday = new DateOnly(2024, 4, 9);
        var entries = new List<TimeEntry>
        {
            CreateEntry(tuesday, 4m, new TimeOnly(18, 0), new TimeOnly(22, 0))
        };

        var result = SupplementRule.Evaluate(profile, entries, tuesday, tuesday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (no evening line)
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, REF:190: <c>SupplementRule.Evaluate</c> returns no lines in stage 1; the
    /// timed supplements wait for stage 2's decided hours). Kind F: master returns one NIGHT_SUPPLEMENT line of 3 h at 1.50. HK, OK24, Wednesday 10 April 2024, 3 h worked 23:00-02:00: no line.
    /// </summary>
    [Fact]
    public void HK_NightWork_ReturnsNoSupplementLine()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var wednesday = new DateOnly(2024, 4, 10);
        // 23:00 to 02:00 = 3 hours night work (crosses midnight)
        var entries = new List<TimeEntry>
        {
            CreateEntry(wednesday, 3m, new TimeOnly(23, 0), new TimeOnly(2, 0))
        };

        var result = SupplementRule.Evaluate(profile, entries, wednesday, wednesday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (no night line)
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, REF:190: <c>SupplementRule.Evaluate</c> returns no lines in stage 1; the
    /// timed supplements wait for stage 2's decided hours). Kind F: master returns one WEEKEND_SUPPLEMENT line at 1.50. HK, OK24, Saturday 6 April 2024, 8 h worked 09:00-17:00: no line.
    /// </summary>
    [Fact]
    public void HK_SaturdayWork_ReturnsNoSupplementLine()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var saturday = new DateOnly(2024, 4, 6);
        var entries = new List<TimeEntry>
        {
            CreateEntry(saturday, 8m, new TimeOnly(9, 0), new TimeOnly(17, 0))
        };

        var result = SupplementRule.Evaluate(profile, entries, saturday, saturday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (no weekend line)
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, REF:190: <c>SupplementRule.Evaluate</c> returns no lines in stage 1; the
    /// timed supplements wait for stage 2's decided hours). Kind F: master returns one WEEKEND_SUPPLEMENT line at 2.0. HK, OK24, Sunday 7 April 2024, 6 h worked 10:00-16:00: no line.
    /// </summary>
    [Fact]
    public void HK_SundayWork_ReturnsNoSupplementLine()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var sunday = new DateOnly(2024, 4, 7);
        var entries = new List<TimeEntry>
        {
            CreateEntry(sunday, 6m, new TimeOnly(10, 0), new TimeOnly(16, 0))
        };

        var result = SupplementRule.Evaluate(profile, entries, sunday, sunday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (no weekend line)
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, REF:190: <c>SupplementRule.Evaluate</c> returns no lines in stage 1; the
    /// timed supplements wait for stage 2's decided hours). Kind F: master returns one HOLIDAY_SUPPLEMENT line at 2.0. HK, OK24, Juledag 2024 (Wednesday 25 December), 7.4 h worked 08:00-15:24: no line.
    /// </summary>
    [Fact]
    public void HK_HolidayWork_ReturnsNoSupplementLine()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        // Juledag 2024 = Dec 25, Wednesday
        var holiday = new DateOnly(2024, 12, 25);
        var entries = new List<TimeEntry>
        {
            CreateEntry(holiday, 7.4m, new TimeOnly(8, 0), new TimeOnly(15, 24))
        };

        var result = SupplementRule.Evaluate(profile, entries, holiday, holiday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (no holiday line)
    }

    /// <summary>
    /// S150 TASK-15021-T, kind F. HK timed work on Friday 5 June 2026 (Grundlovsdag, not a holiday under
    /// ADR-043 D9) earns no HOLIDAY line. Red conditions: the retired holiday list held 5 June, so the
    /// rule emits a HOLIDAY_SUPPLEMENT line and the empty-list assertion fails.
    /// </summary>
    [Fact]
    public void HK_Friday5June2026_Grundlovsdag_EarnsNoHolidaySupplement()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var day = new DateOnly(2026, 6, 5);
        var entries = new List<TimeEntry>
        {
            CreateEntry(day, 7.4m, new TimeOnly(8, 0), new TimeOnly(15, 24))
        };

        var result = SupplementRule.Evaluate(profile, entries, day, day, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, S1-5; ADR-043 D9). Kind F (master returns one HOLIDAY_SUPPLEMENT line, and
    /// a norm of 7.40 for the day). Store Bededag, Friday 5 May 2023 (Easter 9 April + 26), is a holiday whatever the OK
    /// version of the config (the calendar is keyed by date). HK, an OK24 config, 7.4 h worked 08:00-15:24: the supplement
    /// rule returns no line (stage 1 pays no timed supplement), and the day carries no norm, so its 7.40 worked hours are
    /// flex: norm <b>0</b>, worked 7.40, delta <b>+7.40</b>. Renamed from
    /// HK_StoreBededag2023_UnderOK24Config_EarnsHolidaySupplement. Red conditions: a core that counts the holiday's norm gives
    /// delta 0; a supplement rule that emits a line fails the empty assertion.
    /// </summary>
    [Fact]
    public void HK_StoreBededag2023_UnderOK24Config_NoSupplementLine_NormZero_Flex740()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var day = new DateOnly(2023, 5, 5);
        var entries = new List<TimeEntry>
        {
            CreateEntry(day, 7.4m, new TimeOnly(8, 0), new TimeOnly(15, 24))
        };

        var supplement = SupplementRule.Evaluate(profile, entries, day, day, config);
        var flex = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId, new DateOnly(2023, 5, 1), new DateOnly(2023, 5, 31), null,
            [new ResolvedPiece(day, day, 1.0m, config)], entries, [], 0m)).Flex;

        Assert.True(supplement.Success);
        Assert.Empty(supplement.LineItems);
        Assert.Equal(0m, flex.NormHours);
        Assert.Equal(7.40m, flex.WorkedHours);
        Assert.Equal(7.40m, flex.Delta);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, REF:190: <c>SupplementRule.Evaluate</c> returns no lines in stage 1; the
    /// timed supplements wait for stage 2's decided hours). Kind F: master returns one HOLIDAY_SUPPLEMENT line, not a WEEKEND one. HK, OK24, Saturday 1 January 2028 (Nytaarsdag), 5 h worked 09:00-14:00: no line (there is no holiday-over-weekend precedence to pin when no supplement is paid).
    /// </summary>
    [Fact]
    public void Holiday_OnASaturday_ReturnsNoSupplementLine()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        // Nytaarsdag 2028 = Jan 1 is a Saturday
        var nytaarsdag = new DateOnly(2028, 1, 1);
        var entries = new List<TimeEntry>
        {
            CreateEntry(nytaarsdag, 5m, new TimeOnly(9, 0), new TimeOnly(14, 0))
        };

        var result = SupplementRule.Evaluate(profile, entries, nytaarsdag, nytaarsdag, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (no holiday or weekend line)
    }

    [Fact]
    public void NoStartEndTime_NoSupplements()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var monday = new DateOnly(2024, 4, 8);
        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 7.4m) // No start/end time
        };

        var result = SupplementRule.Evaluate(profile, entries, monday, monday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems);
    }

    [Fact]
    public void MidnightCrossingOverlap_CalculatesCorrectly()
    {
        // 22:00 to 01:00 = 3 hours total
        // Evening window 17-23: 22:00-23:00 = 1 hour
        // Night window 23-06: 23:00-01:00 = 2 hours
        var eveningHours = SupplementRule.CalculateOverlapHours(
            new TimeOnly(22, 0), new TimeOnly(1, 0), 17, 23);
        var nightHours = SupplementRule.CalculateOverlapHours(
            new TimeOnly(22, 0), new TimeOnly(1, 0), 23, 6);

        Assert.Equal(1m, eveningHours);
        Assert.Equal(2m, nightHours);
    }

    /// <summary>
    /// S150 TASK-15030-T: re-pinned (r3.1 S1-10, REF:190: <c>SupplementRule.Evaluate</c> returns no lines in stage 1; the
    /// timed supplements wait for stage 2's decided hours). Kind F: master returns one EVENING_SUPPLEMENT line. PROSA, OK24, Tuesday 9 April 2024, 2 h worked 19:00-21:00: no line, the same as HK.
    /// </summary>
    [Fact]
    public void PROSA_EveningWork_SameAsHK()
    {
        var profile = CreateProfile("PROSA");
        var config = EngineConfigRequests.Config("PROSA", "OK24");
        var tuesday = new DateOnly(2024, 4, 9);
        var entries = new List<TimeEntry>
        {
            CreateEntry(tuesday, 2m, new TimeOnly(19, 0), new TimeOnly(21, 0))
        };

        var result = SupplementRule.Evaluate(profile, entries, tuesday, tuesday, config);

        Assert.True(result.Success);
        Assert.Empty(result.LineItems); // S150 TASK-15030-T: re-pinned (no evening line)
    }
}

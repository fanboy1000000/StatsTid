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

    [Fact]
    public void HK_EveningWork_ReturnsEveningSupplement()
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
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Evening, result.LineItems[0].TimeType);
        Assert.Equal(4m, result.LineItems[0].Hours);
        Assert.Equal(1.25m, result.LineItems[0].Rate);
    }

    [Fact]
    public void HK_NightWork_ReturnsNightSupplement()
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
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Night, result.LineItems[0].TimeType);
        Assert.Equal(3m, result.LineItems[0].Hours);
        Assert.Equal(1.50m, result.LineItems[0].Rate);
    }

    [Fact]
    public void HK_SaturdayWork_ReturnsWeekendSupplement_AtSaturdayRate()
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
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Weekend, result.LineItems[0].TimeType);
        Assert.Equal(1.50m, result.LineItems[0].Rate);
    }

    [Fact]
    public void HK_SundayWork_ReturnsWeekendSupplement_AtSundayRate()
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
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Weekend, result.LineItems[0].TimeType);
        Assert.Equal(2.0m, result.LineItems[0].Rate);
    }

    [Fact]
    public void HK_HolidayWork_ReturnsHolidaySupplement()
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
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Holiday, result.LineItems[0].TimeType);
        Assert.Equal(2.0m, result.LineItems[0].Rate);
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
    /// S150 TASK-15021-T, kind F. Store Bededag Friday 5 May 2023 (Easter 9 April + 26) earns the HOLIDAY
    /// line even under an OK24 config: the calendar is keyed by date, not OK version (ADR-043 D9). Red
    /// conditions: the old list drops Store Bededag under OK24, so no line is emitted today.
    /// </summary>
    [Fact]
    public void HK_StoreBededag2023_UnderOK24Config_EarnsHolidaySupplement()
    {
        var profile = CreateProfile("HK");
        var config = EngineConfigRequests.Config("HK", "OK24");
        var day = new DateOnly(2023, 5, 5);
        var entries = new List<TimeEntry>
        {
            CreateEntry(day, 7.4m, new TimeOnly(8, 0), new TimeOnly(15, 24))
        };

        var result = SupplementRule.Evaluate(profile, entries, day, day, config);

        Assert.True(result.Success);
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Holiday, result.LineItems[0].TimeType);
    }

    [Fact]
    public void Holiday_TakesPrecedence_OverWeekend()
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
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Holiday, result.LineItems[0].TimeType);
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
        Assert.Single(result.LineItems);
        Assert.Equal(SupplementTypes.Evening, result.LineItems[0].TimeType);
    }
}

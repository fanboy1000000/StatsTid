using StatsTid.Backend.Api.Services;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 R-5a-148 (5α FLAG A) - the Backend's customary day equals payroll's, for every kind, paid mode and part.
///
/// <para>
/// <b>Plain language.</b> What a customary day is worth is decided in two places: payroll's engine
/// (<c>AbsenceRule.CustomHours</c>, which the monthly core calls for each day) and the Backend, which the Skema screen and
/// the save read (<see cref="CustomOfTheDay.ValueOn"/>). The hours come from one shared function
/// (<see cref="CustomaryDayHours.ForDay"/>), but which customs earn them is a dispatch each side writes for itself: the
/// Backend may not reference the engine (PAT-005), and the engine's function is private. Nothing else ties the two
/// dispatches together, so if one changed, the screen and the save would part from payroll without a sound. This class is
/// the drift control: for every combination it asks both sides about the same day and requires the same answer.
/// </para>
///
/// <para>
/// <b>How each side is asked.</b> The Backend: <see cref="CustomOfTheDay.ValueOn"/>, which answers the credit, a closure
/// flag and a paid-day-off flag. The engine: its public path, <see cref="WeeklyTimelineCore.Evaluate"/> over a one-day
/// timeline holding the custom and nothing else (no work, no absence), as the case-table lane does; the private
/// <c>AbsenceRule.CustomHours</c> is not reachable from a test. The engine's answer is the day's credits
/// (<see cref="FlexDay.Credits"/>), its norm and its flex delta. Its credit is the custom's hours clipped by the day's room;
/// with no work the room is the planned day, and every part here stays within it (whole day = planned; 3.70 h x fraction and
/// the window's 4 h after 12:00 x fraction are below 7.40 x fraction), so the engine's credit is the custom's own hours.
/// </para>
///
/// <para>
/// <b>The flags.</b> The engine has no flag of its own; each is compared with what the engine does with the day:
/// <list type="bullet">
///   <item><description><b>Paid day off</b> (the Backend's <c>IsPaidDayOff</c>) ⇔ the engine credits the custom (every
///   part here has hours above 0 on a working day).</description></item>
///   <item><description><b>Closure day</b> (the Backend's <c>IsClosureDay</c>) ⇒ the engine credits nothing and the norm
///   counts, so the day's delta is minus its norm, above 0 (ADR-043 D-12.P6).</description></item>
///   <item><description><b>A clock-time custom with no office-hours window</b> (paid, given to everyone, on a working day):
///   the Backend serves it marked as a paid day off with its hours <c>null</c> and a credit of 0 (W2d-4); the engine refuses
///   the day by name (<see cref="AgreementConfigRefusedException"/>, "needs a well-formed office-hours window on its
///   weekday"). Neither side credits it.</description></item>
/// </list></para>
///
/// <para>
/// <b>The combinations:</b> kind <c>PAID_DAY_OFF</c> or <c>CLOSURE_DAY</c>; paid mode <c>GIVEN_TO_ALL</c> or
/// <c>ON_REQUEST</c> (and for a closure day also none, the shape the database stores); part <c>WHOLE_DAY</c>, <c>HOURS</c>
/// (3.70 h), <c>FROM_TIME</c> 12:00 with a Monday-Friday window of 08:00-16:00, and <c>FROM_TIME</c> 12:00 with no window;
/// the day Wednesday 10 June 2026 (a working day), Saturday 13 June 2026 (a weekend day) or Thursday 14 May 2026 (Kristi
/// himmelfartsdag, a weekday søgnehelligdag); the fraction 1.0 or 0.5. HK OK26, credit basis § 7 nr. 2.
/// </para>
///
/// <para>
/// <b>Kind P</b> (parity): the expected values are the engine's. Red conditions: either side's dispatch changed alone. The
/// Backend crediting an on-request entry (15050-T/L-18) or a closure day (15050-T/L-19) turns those combinations red on a
/// working day.
/// </para>
/// </summary>
public sealed class CustomOfTheDayParityTests
{
    private const string Emp = "EMP-S150-CUSTOM-PARITY";
    private static readonly DateOnly WorkingDay = new(2026, 6, 10);  // Wednesday
    private static readonly DateOnly WeekendDay = new(2026, 6, 13);  // Saturday
    private static readonly DateOnly HolidayDay = new(2026, 5, 14);  // Thursday, Kristi himmelfartsdag

    private static readonly (string Kind, string? Mode)[] KindsAndModes =
    {
        ("PAID_DAY_OFF", "GIVEN_TO_ALL"),
        ("PAID_DAY_OFF", "ON_REQUEST"),
        ("CLOSURE_DAY", "GIVEN_TO_ALL"),
        ("CLOSURE_DAY", "ON_REQUEST"),
        ("CLOSURE_DAY", null),
    };

    private static readonly string[] Parts = { "WHOLE_DAY", "HOURS", "FROM_TIME_WITH_WINDOW", "FROM_TIME_NO_WINDOW" };
    private static readonly string[] Days = { "working", "weekend", "holiday" };
    private static readonly double[] Fractions = { 1.0, 0.5 };

    public static IEnumerable<object?[]> Combinations() =>
        from km in KindsAndModes
        from part in Parts
        from day in Days
        from fraction in Fractions
        select new object?[] { km.Kind, km.Mode, part, day, fraction };

    /// <summary>
    /// Kind P. For one combination: the engine's credit equals the Backend's; the Backend's paid-day-off flag holds exactly
    /// when the engine credits the custom; a Backend closure day is a day the engine credits nothing and keeps the norm; and a
    /// clock-time custom with no window is credited by neither (the Backend: marked, hours null, credit 0; the engine: refused
    /// by name). Red conditions: the class remark's.
    /// </summary>
    [Theory]
    [MemberData(nameof(Combinations))]
    public void BackendCustomOfTheDay_EqualsTheEngine(string kind, string? mode, string part, string dayName, double fractionValue)
    {
        var (day, fraction, config, backendCustom, engineCustom) = Setup(kind, mode, part, dayName, fractionValue);

        var backend = CustomOfTheDay.ValueOn(day, backendCustom, config, fraction);
        var engine = TryEngine(day, fraction, config, engineCustom);

        if (engine.Refusal is { } refusal)
        {
            // The one case the engine refuses: a paid day given to everyone, from a clock time, on a working day with no window.
            Assert.Multiple(
                () => Assert.Equal(("PAID_DAY_OFF", "GIVEN_TO_ALL", "FROM_TIME_NO_WINDOW", true),
                    (kind, mode, part, DanishCalendar.IsWorkingDay(day))),
                () => Assert.Contains("office-hours window", refusal.Message, StringComparison.Ordinal),
                () => Assert.True(backend.IsPaidDayOff),
                () => Assert.False(backend.IsClosureDay),
                () => Assert.Null(backend.Hours),
                () => Assert.Equal(0m, backend.Credit));
            return;
        }

        var (credits, norm, delta) = engine.Day!.Value;
        Assert.Multiple(
            () => Assert.Equal(credits, backend.Credit),
            () => Assert.Equal(credits > 0m, backend.IsPaidDayOff),
            () => Assert.True(!backend.IsClosureDay || (credits == 0m && norm > 0m && delta == -norm),
                $"a Backend closure day must be a day the engine credits nothing and keeps the norm (credits {credits}, norm {norm}, delta {delta})"));
    }

    /// <summary>
    /// Kind P, non-vacuity: over all the combinations, at least one is credited hours above 0, one is a closure day, one is
    /// neither, and exactly the expected number are refused by the engine (the no-window clock-time paid day given to
    /// everyone on the working day, at both fractions). Red conditions: a matrix that no longer reaches one of the three
    /// outcomes (a combination list emptied, or every case falling into one branch).
    /// </summary>
    [Fact]
    public void Combinations_ReachACredit_AClosure_AndNone()
    {
        var outcomes = Combinations().Select(c =>
        {
            var (day, fraction, config, backendCustom, engineCustom) =
                Setup((string)c[0]!, (string?)c[1], (string)c[2]!, (string)c[3]!, (double)c[4]!);
            var backend = CustomOfTheDay.ValueOn(day, backendCustom, config, fraction);
            var engine = TryEngine(day, fraction, config, engineCustom);
            return (backend, refused: engine.Refusal is not null);
        }).ToList();

        Assert.Multiple(
            () => Assert.Equal(120, outcomes.Count),
            () => Assert.Contains(outcomes, o => o.backend.Credit > 0m),
            () => Assert.Contains(outcomes, o => o.backend.IsClosureDay),
            () => Assert.Contains(outcomes, o => !o.backend.IsClosureDay && !o.backend.IsPaidDayOff && o.backend.Credit == 0m),
            () => Assert.Equal(2, outcomes.Count(o => o.refused)));
    }

    // ---------------------------------------------------------------------------------------------

    private static (DateOnly Day, decimal Fraction, AgreementRuleConfig Config, CustomaryDay Backend, FrozenCustomaryDay Engine)
        Setup(string kind, string? mode, string part, string dayName, double fractionValue)
    {
        var day = dayName switch
        {
            "working" => WorkingDay,
            "weekend" => WeekendDay,
            "holiday" => HolidayDay,
            _ => throw new ArgumentOutOfRangeException(nameof(dayName)),
        };
        var fraction = (decimal)fractionValue;
        var config = CentralAgreementConfigsHk();
        if (part == "FROM_TIME_WITH_WINDOW")
        {
            config = EngineConfigRequests.With(config, nameof(AgreementRuleConfig.OfficeHours),
                new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
                    .Select(d => new OfficeHoursWindow(d, new TimeOnly(8, 0), new TimeOnly(16, 0))).ToList());
        }

        var storedPart = part.StartsWith("FROM_TIME", StringComparison.Ordinal) ? "FROM_TIME" : part;
        TimeOnly? fromTime = storedPart == "FROM_TIME" ? new TimeOnly(12, 0) : null;
        decimal? hours = storedPart == "HOURS" ? 3.70m : null;

        var backend = new CustomaryDay(
            AgreementCode: null, SingleDate: day, RecurringMonth: null, RecurringDay: null, Kind: kind, Part: storedPart,
            PartFromTime: fromTime, PartHours: hours, PaidMode: mode, ValidFrom: new DateOnly(2026, 1, 1), ValidTo: null,
            IsVoided: false);
        var engine = new FrozenCustomaryDay(day, kind, storedPart, fromTime, hours, mode);
        return (day, fraction, config, backend, engine);
    }

    private static AgreementRuleConfig CentralAgreementConfigsHk() => EngineConfigRequests.Config("HK", "OK26");

    /// <summary>The engine's answer for the one day: its credits, norm and flex delta, or the refusal it raised.</summary>
    private static ((decimal Credits, decimal Norm, decimal Delta)? Day, AgreementConfigRefusedException? Refusal) TryEngine(
        DateOnly day, decimal fraction, AgreementRuleConfig config, FrozenCustomaryDay custom)
    {
        try
        {
            var core = WeeklyTimelineCore.Evaluate(new TimelineCoreInput(
                Emp, day, day, null,
                [new ResolvedPiece(day, day, fraction, config)],
                Array.Empty<TimeEntry>(), Array.Empty<AbsenceEntry>(), 0m)
            {
                CustomaryDays = [custom],
            });
            var flexDay = Assert.Single(core.FlexDays);
            return ((flexDay.Credits, flexDay.Norm, core.Flex.Delta), null);
        }
        catch (AgreementConfigRefusedException ex)
        {
            return (null, ex);
        }
    }
}

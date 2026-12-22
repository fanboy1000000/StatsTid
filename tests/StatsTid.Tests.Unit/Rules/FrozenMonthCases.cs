using StatsTid.RuleEngine.Api.Contracts;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>One fixed month: everything the engine is given (QUAL-307, S152 AC-33).</summary>
internal sealed record FrozenMonthCase(
    string Name,
    DateOnly Start,
    DateOnly End,
    List<TimelinePieceRequest> Pieces,
    List<TimeEntry> Entries,
    List<AbsenceEntry> Absences,
    decimal Opening,
    DateOnly? Cutoff = null,
    List<FrozenCustomaryDay>? Customs = null,
    bool? OnFlexDayAfter = null);

/// <summary>
/// The engine's full answer for a month: the timeline call, plus the three rules payroll evaluates per
/// segment. These are the rules <see cref="MonthlyTimelineCore.EvaluationModel"/> names (ADR-016 D10).
/// </summary>
internal sealed record FrozenMonthAnswer(
    TimelineEvaluation Timeline,
    List<CalculationLineItem> Absence,
    List<CalculationLineItem> OnCall,
    List<CalculationLineItem> Supplement);

/// <summary>
/// The inputs of the frozen months. The configurations are literals here, not the compiled or seeded
/// tables: a change of an agreement's configured value is not a change of the arithmetic, and must not
/// ask for a new marker.
/// </summary>
internal static partial class FrozenMonthCases
{
    private const string Emp = "EMP-FROZEN";

    public static FrozenMonthAnswer Run(FrozenMonthCase month)
    {
        var timeline = new RuleRegistry().EvaluateTimeline(new EvaluateTimelineRequest
        {
            EmployeeId = Emp,
            PeriodStart = month.Start,
            PeriodEnd = month.End,
            SettlementCutoff = month.Cutoff,
            Pieces = month.Pieces,
            Entries = month.Entries,
            Absences = month.Absences,
            PreviousFlexBalance = month.Opening,
            CustomaryDays = month.Customs,
            OnFlexSchemeDayAfter = month.OnFlexDayAfter,
        });

        var absence = new List<CalculationLineItem>();
        var onCall = new List<CalculationLineItem>();
        var supplement = new List<CalculationLineItem>();
        var lastDay = month.Cutoff is { } cutoff && cutoff < month.End ? cutoff : month.End;
        foreach (var piece in month.Pieces)
        {
            var from = piece.From > month.Start ? piece.From : month.Start;
            var to = piece.To < lastDay ? piece.To : lastDay;
            if (from > to)
                continue;
            var config = piece.Config!;
            var profile = new EmploymentProfile
            {
                EmployeeId = Emp,
                AgreementCode = config.AgreementCode,
                OkVersion = config.OkVersion,
                EmploymentCategory = "Standard",
                PartTimeFraction = piece.PartTimeFraction,
            };
            absence.AddRange(AbsenceRule.Evaluate(
                profile, month.Absences, from, to, config, month.Entries, month.Customs).LineItems);
            onCall.AddRange(OnCallDutyRule.Evaluate(profile, month.Entries, from, to, config).LineItems);
            supplement.AddRange(SupplementRule.Evaluate(profile, month.Entries, from, to, config).LineItems);
        }

        return new FrozenMonthAnswer(timeline, absence, onCall, supplement);
    }

    // ---- builders ------------------------------------------------------------------------------

    private static DateOnly D(int year, int month, int day) => new(year, month, day);

    private static AgreementRuleConfig Config(
        string agreement,
        DateOnly from,
        decimal? plusCap = null,
        string? aboveCap = null,
        decimal? minusCap = null,
        decimal? dailyCap = null,
        string? creditBasis = null,
        IReadOnlyList<OfficeHoursWindow>? officeHours = null,
        NormModel normModel = NormModel.WEEKLY_HOURS,
        decimal weekly = 37.0m) => new()
    {
        AgreementCode = agreement,
        OkVersion = OkVersionResolver.ResolveVersion(from),
        WeeklyNormHours = weekly,
        HasOvertime = agreement is "HK" or "PROSA",
        HasMerarbejde = agreement.StartsWith("AC", StringComparison.Ordinal),
        EveningSupplementEnabled = agreement is "HK" or "PROSA",
        NightSupplementEnabled = agreement is "HK" or "PROSA",
        WeekendSupplementEnabled = agreement is "HK" or "PROSA",
        HolidaySupplementEnabled = agreement is "HK" or "PROSA",
        OnCallDutyEnabled = agreement is "HK" or "PROSA",
        OnCallDutyRate = 0.33m,
        NormModel = normModel,
        AnnualNormHours = 1924m,
        FlexPlusCapHours = plusCap,
        FlexAboveCapAction = aboveCap,
        FlexMinusCapHours = minusCap,
        FlexDailyCreditCapHours = dailyCap,
        PaidAbsenceCreditBasis = creditBasis,
        OfficeHours = officeHours,
    };

    private static TimelinePieceRequest Piece(
        DateOnly from, DateOnly to, AgreementRuleConfig config, decimal fraction = 1.0m,
        bool onFlex = true, bool capException = false) => new()
    {
        From = from,
        To = to,
        PartTimeFraction = fraction,
        AgreementCode = config.AgreementCode,
        Config = config,
        OnFlexScheme = onFlex,
        FlexCapException = capException,
    };

    /// <summary>One entry per listed day of the month, each at <paramref name="hours"/>.</summary>
    private static List<TimeEntry> Work(int year, int month, decimal hours, params int[] days) =>
        days.Select(day => Entry(D(year, month, day), hours)).ToList();

    private static TimeEntry Entry(DateOnly day, decimal hours, string? activity = null) => new()
    {
        EmployeeId = Emp,
        Date = day,
        Hours = hours,
        AgreementCode = "HK",
        OkVersion = OkVersionResolver.ResolveVersion(day),
        ActivityType = activity,
    };

    private static AbsenceEntry Absent(DateOnly day, string type, decimal hours) => new()
    {
        EmployeeId = Emp,
        Date = day,
        AbsenceType = type,
        Hours = hours,
        AgreementCode = "HK",
        OkVersion = OkVersionResolver.ResolveVersion(day),
    };

    private static FrozenCustomaryDay PaidDayOff(
        DateOnly day, string part = "WHOLE_DAY", TimeOnly? fromTime = null, decimal? hours = null) =>
        new(day, "PAID_DAY_OFF", part, fromTime, hours, "GIVEN_TO_ALL");

    /// <summary>September 2026: Tuesday 1 to Wednesday 30, 22 weekdays, no public holiday.</summary>
    private static readonly int[] Sep26Weekdays =
        [1, 2, 3, 4, 7, 8, 9, 10, 11, 14, 15, 16, 17, 18, 21, 22, 23, 24, 25, 28, 29, 30];

    private static FrozenMonthCase Month(
        string name, int year, int month, List<TimelinePieceRequest> pieces, List<TimeEntry> entries,
        decimal opening = 0m, List<AbsenceEntry>? absences = null, DateOnly? cutoff = null,
        List<FrozenCustomaryDay>? customs = null, bool? onFlexDayAfter = null) =>
        new(name, D(year, month, 1), D(year, month, DateTime.DaysInMonth(year, month)), pieces, entries,
            absences ?? [], opening, cutoff, customs, onFlexDayAfter);
}

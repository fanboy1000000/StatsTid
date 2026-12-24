using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>What the days that count come to: <see cref="Difference"/> is how far they are above or below the norm,
/// <see cref="CreditedAbsence"/> the hours counted for absence and paid customary days.</summary>
public readonly record struct CountedHours(decimal Difference, decimal CreditedAbsence);

/// <summary>
/// The yearly overview's difference from the norm, day by day as Skema shows it (<c>computeDayDiff</c> in
/// <c>useSkema.ts</c>), so the two screens agree. This class holds which days count (<see cref="Counts"/>), the reads
/// and the sums. The arithmetic is shared with payroll: the day's room is <see cref="QuotaUseDeriver.AllocateDay"/>
/// and the day's sum <see cref="DayFlex.ForDay"/>.
///
/// <para>It is not payroll's recorded flex movement: payroll also charges a blank weekday nobody accepted.</para>
///
/// <para><b>Reads.</b> One statement per source for the whole range, and one configuration per stretch of unchanged
/// days, which the request already holds from the norm (<see cref="DailyNormCalculator"/>). No read per day
/// (performance register F10). Stateless ⇒ singleton-safe.</para>
/// </summary>
public sealed class DayDifference
{
    private readonly DbConnectionFactory _connectionFactory;
    private readonly DailyNormCalculator _dailyNormCalculator;
    private readonly ConsumptionCalculator _consumptionCalculator;
    private readonly EmployeeHrFactsRepository _hrFactsRepo;
    private readonly TimeEntryProjectionRepository _timeEntryProjectionRepo;
    private readonly ApprovalPeriodRepository _approvalPeriodRepo;

    public DayDifference(
        DbConnectionFactory connectionFactory,
        DailyNormCalculator dailyNormCalculator,
        ConsumptionCalculator consumptionCalculator,
        EmployeeHrFactsRepository hrFactsRepo,
        TimeEntryProjectionRepository timeEntryProjectionRepo,
        ApprovalPeriodRepository approvalPeriodRepo)
    {
        _connectionFactory = connectionFactory;
        _dailyNormCalculator = dailyNormCalculator;
        _consumptionCalculator = consumptionCalculator;
        _hrFactsRepo = hrFactsRepo;
        _timeEntryProjectionRepo = timeEntryProjectionRepo;
        _approvalPeriodRepo = approvalPeriodRepo;
    }

    /// <summary>
    /// The figures of January to <paramref name="throughMonth"/> of <paramref name="year"/>, by month number. A month
    /// is absent when no day in it counts, when it is wholly off the flex scheme, and for a leader when the employee
    /// has not sent it or it changed while it was read.
    /// </summary>
    /// <param name="workedByDate">Each day's clock hours. Never project hours: a day's work is its clock time
    /// (ADR-043 D10).</param>
    /// <param name="absences">The employee's current absence rows; days outside the range are ignored.</param>
    /// <param name="leaderPeriodsBefore">For a leader (<see cref="ApprovalReadTier"/>), the employee's periods as read
    /// before any of the hours; null for every other reader.</param>
    /// <remarks>The periods are read again here, after the hours. Every change of a month's status raises its version,
    /// and a sent month's hours are locked (<see cref="ApprovalPeriodSaveLock"/>; the legacy status SUBMITTED is writable
    /// and visible to the leader by ruling), so for a leader a month with the same period and version in both reads has
    /// the hours that were sent; any other month is withheld. An employment-record gap on a working day is the caller's to refuse
    /// (<see cref="DailyNormCalculator.ComputeRangeAsync"/> throws on it); here such a day has no known norm.</remarks>
    public async Task<IReadOnlyDictionary<int, CountedHours>> ForYearAsync(
        string employeeId,
        int year,
        int throughMonth,
        IReadOnlyDictionary<DateOnly, decimal> workedByDate,
        IReadOnlyList<AbsenceProjectionRow> absences,
        IReadOnlyList<ApprovalPeriod>? leaderPeriodsBefore,
        CancellationToken ct = default)
    {
        var months = new Dictionary<int, CountedHours>();
        if (throughMonth < 1)
            return months;

        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, throughMonth, DateTime.DaysInMonth(year, throughMonth));

        var absencesByDate = absences.ToLookup(
            a => a.Date, a => new QuotaUseRow(a.EventId, a.AbsenceType, a.Hours, a.Feriedage));
        var projectHours = (await _timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(employeeId, from, to, ct))
            .ToLookup(e => e.Date, e => e.Hours);
        var hrFacts = await _hrFactsRepo.GetOverlappingAsync(employeeId, from, to, ct);
        DatedRecordTimeline records;
        await using (var conn = _connectionFactory.Create())
        {
            await conn.OpenAsync(ct);
            records = await DatedRecordTimeline.ReadAsync(conn, new[] { employeeId }, from, to, ct);
        }

        var leaderTierRead = leaderPeriodsBefore is not null;
        var periodsBefore = ByMonth(leaderPeriodsBefore ?? [], year);
        var periods = ByMonth(await _approvalPeriodRepo.GetByEmployeeAsync(employeeId, ct), year);

        var customs = _consumptionCalculator.CustomReader();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var period = periods.GetValueOrDefault(day.Month);
            var sentMonth = ApprovalVisibility.IsSubmittedToManager(period?.Status) ? period : null;
            if (leaderTierRead && sentMonth is null)
                continue;
            if (leaderTierRead && !IsSameVersion(periodsBefore.GetValueOrDefault(day.Month), period))
                continue;
            if (!FlexMembership.IsOnScheme(hrFacts, day))
                continue;

            var worked = workedByDate.GetValueOrDefault(day);
            var isWorkingDay = DanishCalendar.IsWorkingDay(day);
            var record = records.On(employeeId, day).Record;
            if (isWorkingDay && record is null)
                continue; // no known norm

            // A weekend day or a søgnehelligdag has norm, planned hours and custom 0 whatever the configuration says;
            // only the daily cap on work done that day needs it.
            var norm = 0m;
            var planned = 0m;
            decimal? dailyCap = null;
            DayCustom custom = default;
            if (record is not null && (isWorkingDay || worked > 0m))
            {
                var fraction = record.PartTimeFraction!.Value; // the timeline always fills it
                var config = await _dailyNormCalculator.ResolveConfigAsync(
                    record.OrgId, record.AgreementCode, record.Position, day, horizonEnd: to, ct);
                norm = MonthNorm.ForDay(day, config.WeeklyNormHours, fraction);
                planned = ConsumptionCalculator.PlannedHoursOn(day, config, fraction);
                custom = await customs.OnDayAsync(record.OrgId, record.AgreementCode, day, config, fraction, ct);
                dailyCap = config.FlexDailyCreditCapHours;
            }

            var counted = ForDay(
                norm, planned, custom, dailyCap, worked,
                projectHours: projectHours[day].Sum(),
                absences: absencesByDate[day].ToList(),
                acceptedBlank: sentMonth?.BlankWeekdays.Contains(day) ?? false);
            if (counted is not { } hours)
                continue;

            var sum = months.GetValueOrDefault(day.Month);
            months[day.Month] = new CountedHours(
                sum.Difference + hours.Difference, sum.CreditedAbsence + hours.CreditedAbsence);
        }

        return months;
    }

    /// <summary>The periods that are whole calendar months of <paramref name="year"/>, by month number.</summary>
    private static Dictionary<int, ApprovalPeriod> ByMonth(IReadOnlyList<ApprovalPeriod> periods, int year) =>
        periods
            .Where(p => p.PeriodStart.Year == year && p.PeriodStart.Day == 1
                && p.PeriodEnd == p.PeriodStart.AddMonths(1).AddDays(-1))
            .ToDictionary(p => p.PeriodStart.Month);

    private static bool IsSameVersion(ApprovalPeriod? before, ApprovalPeriod? after) =>
        before?.PeriodId == after?.PeriodId && before?.Version == after?.Version;

    /// <summary>
    /// One day on the flex scheme whose norm is known, or null when the day does not count. The absences share the
    /// room the actual work leaves, so <paramref name="dailyCap"/> limits the worked hours that count and never widens
    /// that room. Each figure is rounded to 2 decimals. Pure.
    /// </summary>
    public static CountedHours? ForDay(
        decimal norm,
        decimal planned,
        DayCustom custom,
        decimal? dailyCap,
        decimal worked,
        decimal projectHours,
        IReadOnlyList<QuotaUseRow> absences,
        bool acceptedBlank)
    {
        worked = AllocationBalance.Round(worked);
        if (!Counts(planned, custom, worked, projectHours, absences, acceptedBlank))
            return null;

        var allocation = QuotaUseDeriver.AllocateDay(planned, worked, custom.Credit, absences);
        var credits = allocation.CustomCredited;
        var reduction = 0m;
        for (var i = 0; i < absences.Count; i++)
        {
            var hours = allocation.Allocated[i];
            if (AbsenceClassification.IsCredit(absences[i].AbsenceType))
                credits += hours;
            else if (AbsenceClassification.IsReduction(absences[i].AbsenceType))
                reduction += hours;
        }

        var flex = DayFlex.ForDay(
            worked: worked, credits: credits, norm: norm, reduction: reduction, dailyCap: dailyCap);
        return new CountedHours(
            AllocationBalance.Round(flex.Difference), AllocationBalance.Round(credits + reduction));
    }

    /// <summary>
    /// Whether something is known about the day, Skema's rule and the one place it is chosen: work, absence or project
    /// hours; a closure day; a paid customary day that fills the planned hours; or a blank day the employee accepted
    /// when sending. Any other blank day, past or to come, says nothing.
    /// </summary>
    private static bool Counts(
        decimal planned, DayCustom custom, decimal worked, decimal projectHours,
        IReadOnlyList<QuotaUseRow> absences, bool acceptedBlank) =>
        worked != 0m
        || AllocationBalance.Round(absences.Sum(a => a.Hours)) != 0m
        || AllocationBalance.Round(projectHours) != 0m
        || custom.IsClosureDay
        || (custom is { IsPaidDayOff: true, Hours: { } paid } && planned > 0m && paid >= planned)
        || acceptedBlank;
}

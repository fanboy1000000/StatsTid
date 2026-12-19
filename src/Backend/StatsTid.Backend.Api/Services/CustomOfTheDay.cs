using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// What a working day's customary day does for an employee (ADR-043 D9; <see cref="CustomOfTheDay.ValueOn"/>). The
/// default value is "no custom".
/// </summary>
/// <param name="IsClosureDay">The custom that counts is a closure day: it credits nothing, and the day's norm
/// counts, so an empty closure day costs its norm in flex (D-12.P6).</param>
/// <param name="IsPaidDayOff">The custom that counts is a paid day off given to everyone: credited automatically,
/// first among the day's claims (RQ-f), and shown as the day's row (D-12.P4).</param>
/// <param name="Hours">That paid day off's hours before the day's room clips them
/// (<see cref="CustomaryDayHours.ForDay"/>); null when they cannot be computed, a <c>FROM_TIME</c> custom on a weekday
/// with no office-hours window (S150 W2d-4). Read only when <see cref="IsPaidDayOff"/>.</param>
public readonly record struct DayCustom(bool IsClosureDay, bool IsPaidDayOff, decimal? Hours)
{
    /// <summary>
    /// What the day's allocation takes as the custom's claim (<see cref="DayAllocation.Allocate"/>'s
    /// <c>customCredit</c>): the paid day off's hours, else 0. Hours that cannot be computed count 0 (W2d-4): until the
    /// window is set or the custom voided, a booking on such a day counts as stored, and payroll refuses the month
    /// (R-D53 Ruling 6).
    /// </summary>
    public decimal Credit => IsPaidDayOff ? Hours ?? 0m : 0m;
}

/// <summary>
/// The customary day that counts on a day for an employee, and what it is worth: the one Backend reading of
/// ADR-043 D9's customs, so the Skema day bound, the served month, the quota derivation and the send check read
/// one custom per day (S150 W2d-1, W2d-16).
///
/// <para><b>The keys are payroll's</b> (S150 R-D30, R-D22): the organisation and agreement of the employee's dated
/// record that day (ADR-040 D4), that exact organisation's rows, the one custom
/// <see cref="CustomaryDayPrecedence.Select"/> picks, voided rows skipped. Payroll freezes a piece's customs under the
/// same keys with the same function (<c>PeriodCalculationService.ResolvePieceCustomsAsync</c>), so the screen, the
/// save and pay pick the same custom for every day.</para>
///
/// <para><b>What it is worth</b> mirrors the engine's <c>AbsenceRule.DayInputsFor</c> (R17; cut 3): only a paid day off
/// given to everyone credits, at <see cref="CustomaryDayHours.ForDay"/> with the day's configuration and fraction; an
/// on-request entry credits nothing (on-request booking is not built, R7), and a closure day credits nothing and is
/// reported as one. A weekend day or a søgnehelligdag carries no custom: no norm, no planned hours and no credit.</para>
///
/// <para><b>Reads.</b> A <see cref="Reader"/> reads each organisation's rows once, on pooled connections or on the
/// caller's transaction (<see cref="OnPool"/>, <see cref="On"/>). A transaction that writes a custom, or the Skema
/// save after its employee lock, reads through a reader made on its own <c>(conn, tx)</c> after the lock, never one
/// filled before it (Block C, R14).</para>
/// </summary>
public sealed class CustomOfTheDay
{
    private const string PaidDayOffKind = "PAID_DAY_OFF";
    private const string ClosureDayKind = "CLOSURE_DAY";
    private const string GivenToAllMode = "GIVEN_TO_ALL";
    private const string OnRequestMode = "ON_REQUEST";
    private const string FromTimePart = "FROM_TIME";

    private readonly CustomaryDayRepository _repository;

    public CustomOfTheDay(CustomaryDayRepository repository)
    {
        _repository = repository;
    }

    /// <summary>A reader on pooled connections.</summary>
    public Reader OnPool() => new(_repository, null, null);

    /// <summary>A reader on the caller's <paramref name="conn"/> and <paramref name="tx"/>.</summary>
    public Reader On(NpgsqlConnection conn, NpgsqlTransaction tx) => new(_repository, conn, tx);

    /// <summary>
    /// The custom's worth on <paramref name="day"/> under the day's <paramref name="config"/> and
    /// <paramref name="partTimeFraction"/> (the class summary's rule). Pure.
    /// </summary>
    /// <exception cref="ArgumentException">A kind or paid mode outside the vocabulary, or whatever
    /// <see cref="CustomaryDayHours.ForDay"/> refuses other than a <c>FROM_TIME</c> custom's office-hours window,
    /// which answers unknown hours instead (W2d-4).</exception>
    public static DayCustom ValueOn(
        DateOnly day, CustomaryDay? custom, AgreementRuleConfig config, decimal partTimeFraction)
    {
        if (custom is null || !DanishCalendar.IsWorkingDay(day))
            return default;

        switch (custom.Kind, custom.PaidMode)
        {
            case (ClosureDayKind, _):
                return new DayCustom(IsClosureDay: true, IsPaidDayOff: false, Hours: 0m);
            case (PaidDayOffKind, OnRequestMode):
                return default;
            case (PaidDayOffKind, GivenToAllMode):
                break;
            default:
                throw new ArgumentException(
                    "A customary day needs Kind PAID_DAY_OFF with PaidMode GIVEN_TO_ALL or ON_REQUEST, or Kind CLOSURE_DAY.",
                    nameof(custom));
        }

        try
        {
            return new DayCustom(false, true, CustomaryDayHours.ForDay(
                day, custom.Part, custom.PartFromTime, custom.PartHours, config.WeeklyNormHours, partTimeFraction,
                ConsumptionCalculator.CreditBasisOf(config), config.OfficeHours));
        }
        catch (ArgumentException ex) when (custom.Part == FromTimePart && ex.ParamName == "officeHours")
        {
            return new DayCustom(false, true, Hours: null);
        }
    }

    /// <summary>
    /// Reads customs for one caller: each organisation's rows once, on pooled connections or on one transaction.
    /// Used by one thread at a time, for one request or one transaction; never kept across a lock it did not read
    /// under.
    /// </summary>
    public sealed class Reader
    {
        private readonly CustomaryDayRepository? _repository;
        private readonly NpgsqlConnection? _conn;
        private readonly NpgsqlTransaction? _tx;
        private readonly Dictionary<string, List<CustomaryDay>> _byOrg = new(StringComparer.Ordinal);

        internal Reader(CustomaryDayRepository? repository, NpgsqlConnection? conn, NpgsqlTransaction? tx)
        {
            _repository = repository;
            _conn = conn;
            _tx = tx;
        }

        /// <summary>A reader that reads nothing: every day has no custom. What a <see cref="ConsumptionCalculator"/>
        /// built without the service reads (a test's direct construction).</summary>
        public static Reader None { get; } = new(null, null, null);

        /// <summary>
        /// The one custom of <paramref name="orgId"/> that counts on <paramref name="day"/> for
        /// <paramref name="agreementCode"/> (<see cref="CustomaryDayPrecedence.Select"/>), or null when none does.
        /// The organisation's rows are read on this reader's first question about it.
        /// </summary>
        public async Task<CustomaryDay?> SelectAsync(
            string orgId, string agreementCode, DateOnly day, CancellationToken ct = default)
        {
            if (_repository is null)
                return null;

            if (!_byOrg.TryGetValue(orgId, out var candidates))
            {
                // The repository's order is payroll's reader's (PostgresCustomaryDayReader), so the precedence
                // function's tie rule sees the same input.
                var rows = _conn is null
                    ? await _repository.GetByOrgAsync(orgId, ct)
                    : await _repository.GetByOrgAsync(_conn, _tx!, orgId, ct);
                candidates = rows.Select(ToPrecedenceInput).ToList();
                _byOrg[orgId] = candidates;
            }

            return CustomaryDayPrecedence.Select(candidates, agreementCode, day);
        }

        /// <summary>
        /// <see cref="ValueOn"/> of the custom that counts on <paramref name="day"/>. A weekend day or a
        /// søgnehelligdag answers "no custom" without a read.
        /// </summary>
        public async Task<DayCustom> OnDayAsync(
            string orgId, string agreementCode, DateOnly day, AgreementRuleConfig config, decimal partTimeFraction,
            CancellationToken ct = default) =>
            DanishCalendar.IsWorkingDay(day)
                ? ValueOn(day, await SelectAsync(orgId, agreementCode, day, ct), config, partTimeFraction)
                : default;

        /// <summary>A stored row as <see cref="CustomaryDayPrecedence.Select"/> reads it: a <c>VOIDED</c> row maps to
        /// <see cref="CustomaryDay.IsVoided"/>, so the precedence skips it, as payroll's reader, which returns ACTIVE
        /// rows only, never offers it.</summary>
        private static CustomaryDay ToPrecedenceInput(CustomaryDayRow row) => new(
            AgreementCode: row.AgreementCode,
            SingleDate: row.SingleDate,
            RecurringMonth: row.RecurringMonth,
            RecurringDay: row.RecurringDay,
            Kind: row.Kind,
            Part: row.Part,
            PartFromTime: row.PartFromTime,
            PartHours: row.PartHours,
            PaidMode: row.PaidMode,
            ValidFrom: row.ValidFrom,
            ValidTo: row.ValidTo,
            IsVoided: string.Equals(row.Status, "VOIDED", StringComparison.Ordinal));
    }
}

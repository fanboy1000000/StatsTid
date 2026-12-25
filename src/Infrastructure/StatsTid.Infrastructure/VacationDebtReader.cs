using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Infrastructure;

/// <summary>
/// Who owes vacation days from a finished vacation year, worked out when it is read. The one reader behind HR's
/// list, the decision and the employee's own page, so that the three cannot disagree. It never writes.
///
/// <para>
/// <b>Which years.</b> Those that ended on or before today, settled or not: from 31 August, when August is earned.
/// A leaving year that an active <c>TERMINATION</c> settlement carries is on the review list instead, unless HR
/// has already decided it here.
/// </para>
///
/// <para>
/// <b>The numbers.</b> Earned comes from the settlement's own valuation. Brought in and taken come from one read of
/// the balance row; taken is <c>used + pending_used_delta</c>, because the valuation leaves out what was registered
/// after a settlement. The rule itself is <see cref="VacationDebt"/> and is never repeated in SQL.
/// </para>
/// </summary>
public sealed class VacationDebtReader(
    DbConnectionFactory connectionFactory,
    VacationSettlementService settlementService,
    VacationDebtDecisionRepository decisionRepo,
    TimeProvider timeProvider,
    ILogger<VacationDebtReader> logger)
{
    private const string VacationType = "VACATION";
    private const int VacationResetMonth = 9; // fixed by a CHECK on entitlement_configs

    // The first part only sets aside years where nothing can be owed: nobody earns less than 0, so a person who took
    // no more than was brought in owes nothing. A year with a decision is always looked at.
    private const string CandidatesSql =
        """
        SELECT u.user_id, u.display_name, u.employment_start_date, u.employment_end_date, k.entitlement_year,
               COALESCE(b.carryover_in, 0), COALESCE(b.used + b.pending_used_delta, 0),
               COALESCE(s.transfer_days + s.feriehindring_transfer_days, 0.00), COALESCE(s.payout_days, 0.00)
        FROM (
            SELECT employee_id, entitlement_year
            FROM entitlement_balances
            WHERE entitlement_type = @vacationType AND used + pending_used_delta > carryover_in
            UNION
            SELECT employee_id, entitlement_year
            FROM vacation_debt_decisions
        ) k
        JOIN users u ON u.user_id = k.employee_id
        LEFT JOIN entitlement_balances b
          ON b.employee_id = k.employee_id AND b.entitlement_type = @vacationType
         AND b.entitlement_year = k.entitlement_year
        LEFT JOIN vacation_debt_decisions d
          ON d.employee_id = k.employee_id AND d.entitlement_year = k.entitlement_year
        LEFT JOIN vacation_settlements s
          ON s.employee_id = k.employee_id AND s.entitlement_type = @vacationType
         AND s.entitlement_year = k.entitlement_year AND s.settlement_state <> 'REVERSED'
        WHERE k.entitlement_year <= @lastFinishedYear
          AND (@allOrgs OR u.primary_org_id = ANY(@orgIds))
          AND (@employeeId IS NULL OR k.employee_id = @employeeId)
          AND (@entitlementYear IS NULL OR k.entitlement_year = @entitlementYear)
          AND (d.employee_id IS NOT NULL OR s.trigger IS DISTINCT FROM 'TERMINATION')
        """;

    // A first hire date has no old date and is no correction, and a change between two dates before the year began
    // cannot have touched it (GREATEST passes over a removed date). The outbox writes to events a moment after the
    // commit, so a correction just made can be missing. Only the day the event happened leaves the query,
    // never the hire date it holds (ADR-040 D7). The time is the event's own: the column events.occurred_at holds the
    // time the outbox took it in.
    private const string CorrectionsSql =
        """
        SELECT k.employee_id, k.entitlement_year, c.event_type, c.occurred_at
        FROM unnest(@employeeIds, @years) AS k(employee_id, entitlement_year)
        CROSS JOIN LATERAL (
            SELECT e.event_type, (e.data->>'occurredAt')::timestamptz AS occurred_at, e.global_position
            FROM events e
            WHERE e.stream_id = 'employee-' || k.employee_id
              AND ((e.event_type = 'EmployeeEmploymentStartDateSet'
                    AND e.data->>'oldStartDate' IS NOT NULL
                    AND e.data->>'oldStartDate' IS DISTINCT FROM e.data->>'newStartDate'
                    AND GREATEST((e.data->>'oldStartDate')::date, (e.data->>'newStartDate')::date)
                        > make_date(k.entitlement_year, 9, 1))
                OR (e.event_type = 'EntitlementBalanceRevalued'
                    AND e.data->>'entitlementType' = @vacationType
                    AND e.data->>'entitlementYear' = k.entitlement_year::text))
            ORDER BY (e.data->>'occurredAt')::timestamptz DESC, e.global_position DESC
            LIMIT 3
        ) c
        ORDER BY c.occurred_at DESC, c.global_position DESC
        """;

    /// <summary>
    /// Every case in the given organisations (null = all), or of one person. Waiting and changed cases come first,
    /// then the oldest year, then the person's id. A year that cannot be worked out is reported beside the others
    /// and does not stop them, unless nothing can be owed for it at all.
    /// </summary>
    public async Task<VacationDebtList> ReadListAsync(
        IReadOnlyCollection<string>? accessibleOrgIds, string? employeeId = null, CancellationToken ct = default)
    {
        var today = CopenhagenBusinessDate.Today(timeProvider);
        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);

        List<Candidate> candidates;
        Dictionary<(string, int), VacationDebtDecisionRow> decisions;
        // One snapshot for the years and their decisions.
        await using (var tx = await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
        {
            candidates = await ReadCandidatesAsync(conn, tx, accessibleOrgIds, employeeId, year: null, today, ct);
            if (candidates.Count == 0) // most people, on their own page
                return new VacationDebtList([], []);
            var people = candidates.Select(c => c.EmployeeId).Distinct().ToList();
            decisions = (await decisionRepo.GetForEmployeesAsync(conn, tx, people, ct))
                .ToDictionary(d => (d.EmployeeId, d.EntitlementYear));

            // A valuation makes about ten database reads, and nearly everybody has taken vacation. So the years where
            // nothing can be owed are set aside first; a year with a decision never is.
            var lowestQuota = await ReadLowestQuotaAsync(conn, tx, ct);
            candidates.RemoveAll(c =>
                !decisions.ContainsKey((c.EmployeeId, c.EntitlementYear)) && NothingCanBeOwed(c, lowestQuota));
        }

        var cases = new List<VacationDebtCase>();
        var cannotCompute = new List<VacationDebtCannotCompute>();
        foreach (var candidate in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                // A transaction each, so that one failed statement does not stop the next person.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                var decision = decisions.GetValueOrDefault((candidate.EmployeeId, candidate.EntitlementYear));
                if (await WorkOutAsync(conn, tx, candidate, decision, today, ct) is { } found)
                    cases.Add(found);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex,
                    "Vacation debt: the year {EntitlementYear} of {EmployeeId} could not be worked out.",
                    candidate.EntitlementYear, candidate.EmployeeId);
                cannotCompute.Add(new VacationDebtCannotCompute(
                    candidate.EmployeeId, candidate.EmployeeName, candidate.EntitlementYear,
                    (ex as VacationYearInputMissingException)?.Missing));
            }
        }

        var corrections = await ReadCorrectionsAsync(conn, cases, ct);
        return new VacationDebtList(
            cases
                .Select(c => c with { Corrections = corrections[(c.EmployeeId, c.EntitlementYear)].ToList() })
                .OrderBy(c => c.State is VacationDebt.Waiting or VacationDebt.Changed ? 0 : 1)
                .ThenBy(c => c.EntitlementYear)
                .ThenBy(c => c.EmployeeId, StringComparer.Ordinal)
                .ToList(),
            cannotCompute
                .OrderBy(c => c.EntitlementYear)
                .ThenBy(c => c.EmployeeId, StringComparer.Ordinal)
                .ToList());
    }

    /// <summary>
    /// One person's year on the caller's transaction, for the decision: the caller holds the person's lock and has
    /// read <paramref name="decision"/> under it. Null when there is no case, or the year has not ended. Throws when
    /// the year cannot be worked out. The corrections are not read.
    /// </summary>
    public async Task<VacationDebtCase?> ReadYearAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, int entitlementYear,
        VacationDebtDecisionRow? decision, CancellationToken ct = default)
    {
        var today = CopenhagenBusinessDate.Today(timeProvider);
        var candidates = await ReadCandidatesAsync(
            conn, tx, accessibleOrgIds: null, employeeId, entitlementYear, today, ct);
        return candidates.Count == 0
            ? null
            : await WorkOutAsync(conn, tx, candidates[0], decision, today, ct);
    }

    private async Task<VacationDebtCase?> WorkOutAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Candidate candidate, VacationDebtDecisionRow? decision,
        DateOnly today, CancellationToken ct)
    {
        var hasLeft = candidate.LastDay < today;
        // A leaver's year is not valued by today's rules when its own are missing; the close refuses the same.
        var earned = (await settlementService.ValuateForReadAsync(
            conn, tx, candidate.EmployeeId, VacationType, candidate.EntitlementYear, ct, noLiveRules: hasLeft)).Earned;

        var state = VacationDebt.StateOf(earned, candidate.BroughtIn, candidate.Taken, decision is null
            ? null
            : new VacationDebtDecision(decision.Outcome, decision.Earned, decision.BroughtIn, decision.Taken));
        if (state is null)
            return null;

        return new VacationDebtCase(
            candidate.EmployeeId, candidate.EmployeeName, candidate.EntitlementYear, state,
            VacationDebt.DaysOwed(earned, candidate.BroughtIn, candidate.Taken),
            earned, candidate.BroughtIn, candidate.Taken, candidate.DaysMovedOn, candidate.DaysPaidOut,
            today.DayNumber - YearEnd(candidate.EntitlementYear).DayNumber, hasLeft, decision, Corrections: []);
    }

    private static async Task<List<Candidate>> ReadCandidatesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, IReadOnlyCollection<string>? accessibleOrgIds,
        string? employeeId, int? year, DateOnly today, CancellationToken ct)
    {
        var lastFinishedYear = YearEnd(today.Year - 1) <= today ? today.Year - 1 : today.Year - 2;

        await using var cmd = new NpgsqlCommand(CandidatesSql, conn, tx);
        cmd.Parameters.AddWithValue("vacationType", VacationType);
        cmd.Parameters.AddWithValue("lastFinishedYear", lastFinishedYear);
        cmd.Parameters.AddWithValue("allOrgs", accessibleOrgIds is null);
        cmd.Parameters.AddWithValue("orgIds", accessibleOrgIds?.ToArray() ?? []);
        cmd.Parameters.Add(new NpgsqlParameter("employeeId", NpgsqlDbType.Text) { Value = (object?)employeeId ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("entitlementYear", NpgsqlDbType.Integer) { Value = (object?)year ?? DBNull.Value });

        var rows = new List<Candidate>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new Candidate(
                EmployeeId: reader.GetString(0),
                EmployeeName: reader.GetString(1),
                Hired: reader.IsDBNull(2) ? null : reader.GetFieldValue<DateOnly>(2),
                LastDay: reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3),
                EntitlementYear: reader.GetInt32(4),
                BroughtIn: reader.GetDecimal(5),
                Taken: reader.GetDecimal(6),
                DaysMovedOn: reader.GetDecimal(7),
                DaysPaidOut: reader.GetDecimal(8)));
        return rows;
    }

    /// <summary>
    /// True when the person owes nothing even at the lowest yearly quota of any agreement: the real quota is that or
    /// more, and more is never earned from less. It is the same calculation and the same rule as the valuation, so it
    /// can only set aside, never find, a debt.
    /// </summary>
    private static bool NothingCanBeOwed(Candidate c, decimal lowestQuota)
    {
        var period = EntitlementPeriodResolver.ResolveForYear(VacationType, VacationResetMonth, c.EntitlementYear);
        var earnedAtLeast = AccrualMath.EarnedToDate(
            VacationType, lowestQuota, period.AccrualStart, c.Hired, period.AccrualEnd, c.LastDay);
        return VacationDebt.DaysOwed(earnedAtLeast, c.BroughtIn, c.Taken) == 0m;
    }

    /// <summary>Over every dated row of every agreement and OK version; 0 when there is none.</summary>
    private static async Task<decimal> ReadLowestQuotaAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT COALESCE(MIN(annual_quota), 0) FROM entitlement_configs WHERE entitlement_type = @vacationType", conn, tx);
        cmd.Parameters.AddWithValue("vacationType", VacationType);
        return (decimal)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task<ILookup<(string, int), VacationDebtCorrectionMade>> ReadCorrectionsAsync(
        NpgsqlConnection conn, IReadOnlyCollection<VacationDebtCase> cases, CancellationToken ct)
    {
        var rows = new List<((string, int) Key, VacationDebtCorrectionMade Correction)>();
        await using var cmd = new NpgsqlCommand(CorrectionsSql, conn);
        cmd.Parameters.AddWithValue("vacationType", VacationType);
        cmd.Parameters.AddWithValue("employeeIds", cases.Select(c => c.EmployeeId).ToArray());
        cmd.Parameters.AddWithValue("years", cases.Select(c => c.EntitlementYear).ToArray());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add((
                (reader.GetString(0), reader.GetInt32(1)),
                new VacationDebtCorrectionMade(
                    IsHireDate: reader.GetString(2) == "EmployeeEmploymentStartDateSet",
                    On: CopenhagenBusinessDate.FromInstant(reader.GetFieldValue<DateTimeOffset>(3)))));
        return rows.ToLookup(r => r.Key, r => r.Correction);
    }

    private static DateOnly YearEnd(int entitlementYear) =>
        EntitlementPeriodResolver.ResolveForYear(VacationType, VacationResetMonth, entitlementYear).AccrualEnd;

    private sealed record Candidate(
        string EmployeeId, string EmployeeName, DateOnly? Hired, DateOnly? LastDay, int EntitlementYear,
        decimal BroughtIn, decimal Taken, decimal DaysMovedOn, decimal DaysPaidOut);
}

/// <summary>The cases, and the years that could not be worked out.</summary>
public sealed record VacationDebtList(
    IReadOnlyList<VacationDebtCase> Cases, IReadOnlyList<VacationDebtCannotCompute> CannotCompute);

/// <summary>One person's case. <see cref="State"/> is <see cref="VacationDebt.StateOf"/>'s answer; earned, brought
/// in and taken are exactly as read.</summary>
public sealed record VacationDebtCase(
    string EmployeeId, string EmployeeName, int EntitlementYear, string State, decimal DaysOwed,
    decimal Earned, decimal BroughtIn, decimal Taken, decimal DaysMovedOn, decimal DaysPaidOut,
    int AgeDays, bool HasLeft, VacationDebtDecisionRow? Decision, IReadOnlyList<VacationDebtCorrectionMade> Corrections);

/// <summary>A correction of the hire date, or else a recalculation of the year's days, and the day it was made.</summary>
public sealed record VacationDebtCorrectionMade(bool IsHireDate, DateOnly On);

/// <summary><see cref="Missing"/> is null for a fault that is not a missing input.</summary>
public sealed record VacationDebtCannotCompute(
    string EmployeeId, string EmployeeName, int EntitlementYear, VacationYearInput? Missing);

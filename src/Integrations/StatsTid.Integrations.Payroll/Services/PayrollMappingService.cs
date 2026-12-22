using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Integrations.Payroll.Services;

public sealed class PayrollMappingService
{
    private readonly DbConnectionFactory _connectionFactory;
    private readonly WageTypeMappingRepository? _wageTypeMappingRepository;
    private readonly ILogger<PayrollMappingService> _logger;

    public PayrollMappingService(
        DbConnectionFactory connectionFactory,
        ILogger<PayrollMappingService> logger,
        WageTypeMappingRepository? wageTypeMappingRepository = null)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
        _wageTypeMappingRepository = wageTypeMappingRepository;
    }

    /// <summary>
    /// Position-aware wage type mapping lookup.
    /// Canonical convention: empty string (<c>''</c>) in the <c>position</c> column is the
    /// generic fallback. The DB column is NOT NULL with DEFAULT '', so we must never query
    /// <c>position IS NULL</c> (Codex BLOCKER fix, TASK-1802).
    /// Precedence: position-specific match wins over the generic ('') row.
    ///
    /// <para>
    /// ADR-020 D1 / Implications §7 (S29 TASK-2907): when <paramref name="asOfDate"/> is
    /// supplied, the lookup routes through
    /// <see cref="WageTypeMappingRepository.GetByKeyAtAsync"/> for an effective-dated read
    /// (closed rows queryable at past dates per S29 effective-dating). When null, the
    /// existing current-row query path is preserved unchanged (Implications §7 "no retroactive
    /// recomputation"). No production code calls this method: the export reads all its codes in one statement
    /// through <see cref="GetWageTypesAtAsync"/>.
    /// </para>
    /// </summary>
    public async Task<WageTypeMapping?> GetMappingAsync(
        string timeType, string okVersion, string agreementCode, string? position = null,
        CancellationToken ct = default, DateOnly? asOfDate = null)
    {
        // ADR-020 D1 / Implications §7 — dated read. The repo
        // method replicates the (position = @position OR position = '') fallback at the
        // dated read (TASK-2904 Assumption #17 in REFINEMENT-s29-phase-4d1.md); we do
        // NOT duplicate the fallback logic here.
        if (asOfDate.HasValue)
        {
            if (_wageTypeMappingRepository is null)
            {
                throw new InvalidOperationException(
                    "PayrollMappingService.GetMappingAsync was called with asOfDate set but " +
                    "no WageTypeMappingRepository was supplied at construction. The dated-read " +
                    "path (ADR-020 D1) requires the repository dependency. Wire it in DI.");
            }
            return await _wageTypeMappingRepository.GetByKeyAtAsync(
                timeType, okVersion, agreementCode, position ?? "", asOfDate.Value, ct);
        }

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        NpgsqlCommand cmd;

        // Treat null or empty position identically as "generic lookup".
        if (!string.IsNullOrEmpty(position))
        {
            // Position provided: prefer position-specific row, fall back to generic ('').
            // ORDER BY (position = '') ASC puts the specific match first (false < true).
            cmd = new NpgsqlCommand(
                """
                SELECT time_type, wage_type, ok_version, agreement_code, position, description
                FROM wage_type_mappings
                WHERE time_type = @timeType AND ok_version = @okVersion AND agreement_code = @agreementCode
                  AND (position = @position OR position = '')
                ORDER BY (position = '') ASC
                LIMIT 1
                """, conn);
            cmd.Parameters.AddWithValue("timeType", timeType);
            cmd.Parameters.AddWithValue("okVersion", okVersion);
            cmd.Parameters.AddWithValue("agreementCode", agreementCode);
            cmd.Parameters.AddWithValue("position", position);
        }
        else
        {
            // Generic-only lookup: match the canonical empty-string row.
            cmd = new NpgsqlCommand(
                """
                SELECT time_type, wage_type, ok_version, agreement_code, position, description
                FROM wage_type_mappings
                WHERE time_type = @timeType AND ok_version = @okVersion AND agreement_code = @agreementCode
                  AND position = ''
                LIMIT 1
                """, conn);
            cmd.Parameters.AddWithValue("timeType", timeType);
            cmd.Parameters.AddWithValue("okVersion", okVersion);
            cmd.Parameters.AddWithValue("agreementCode", agreementCode);
        }

        await using (cmd)
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                _logger.LogWarning("No mapping found for {TimeType}/{OkVersion}/{Agreement}/{Position}",
                    timeType, okVersion, agreementCode, string.IsNullOrEmpty(position) ? "(generic)" : position);
                return null;
            }

            // position column is NOT NULL (DEFAULT ''), so GetString is safe.
            return new WageTypeMapping
            {
                TimeType = reader.GetString(0),
                WageType = reader.GetString(1),
                OkVersion = reader.GetString(2),
                AgreementCode = reader.GetString(3),
                Position = reader.GetString(4),
                Description = reader.IsDBNull(5) ? null : reader.GetString(5)
            };
        }
    }

    /// <summary>
    /// The pay code of every lookup, or the gap in the mapping history its day falls in. The position's own row wins
    /// over the general one, and both cover, as in <see cref="WageTypeMappingRepository.GetByKeyAtAsync"/>.
    ///
    /// <para>
    /// ONE statement, so all codes and gaps are the table as it was at one moment, however the codes are edited
    /// meanwhile (QUAL-304): a gap named here existed, and one calculation never sees two codes for one lookup. The
    /// history is read only for a lookup without a code. A row whose two dates are equal covers no day and bounds
    /// nothing.
    /// </para>
    /// </summary>
    public async Task<IReadOnlyDictionary<WageTypeLookup, WageTypeAnswer>> GetWageTypesAtAsync(
        IReadOnlySet<WageTypeLookup> lookups, CancellationToken ct)
    {
        var asked = lookups.ToArray();
        var answers = new Dictionary<WageTypeLookup, WageTypeAnswer>(asked.Length);

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT q.n, code.wage_type, gap.uncovered_from, gap.uncovered_to
            FROM unnest(@timeTypes, @okVersions, @agreementCodes, @positions, @days)
                 WITH ORDINALITY AS q(time_type, ok_version, agreement_code, position, day, n)
            LEFT JOIN LATERAL (
                SELECT m.wage_type
                FROM wage_type_mappings m
                WHERE m.time_type = q.time_type AND m.ok_version = q.ok_version AND m.agreement_code = q.agreement_code
                  AND (m.position = q.position OR m.position = '')
                  AND m.effective_from <= q.day AND (m.effective_to IS NULL OR m.effective_to > q.day)
                ORDER BY (m.position = '') ASC
                LIMIT 1) code ON TRUE
            LEFT JOIN LATERAL (
                SELECT max(m.effective_to) FILTER (WHERE m.effective_to <= q.day) AS uncovered_from,
                       min(m.effective_from) FILTER (WHERE m.effective_from > q.day) AS uncovered_to
                FROM wage_type_mappings m
                WHERE code.wage_type IS NULL
                  AND m.time_type = q.time_type AND m.ok_version = q.ok_version AND m.agreement_code = q.agreement_code
                  AND (m.position = q.position OR m.position = '')
                  AND (m.effective_to IS NULL OR m.effective_to > m.effective_from)) gap ON TRUE
            """, conn);
        cmd.Parameters.AddWithValue("timeTypes", asked.Select(l => l.TimeType).ToArray());
        cmd.Parameters.AddWithValue("okVersions", asked.Select(l => l.Key.OkVersion).ToArray());
        cmd.Parameters.AddWithValue("agreementCodes", asked.Select(l => l.Key.AgreementCode).ToArray());
        cmd.Parameters.AddWithValue("positions", asked.Select(l => l.Key.Position ?? "").ToArray());
        cmd.Parameters.AddWithValue("days", asked.Select(l => l.AsOfDate).ToArray());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            answers[asked[reader.GetInt64(0) - 1]] = new WageTypeAnswer(
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetFieldValue<DateOnly>(2),
                reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3));
        }

        return answers;
    }

    /// <summary>
    /// Canonical <see cref="PayrollExportLine"/> shape constructor — the one source of truth for an export
    /// line's shape, used by <c>PeriodCalculationService.MapSegmentToExportLines</c> (the planner-driven,
    /// per-segment path) with the segment's dates and OK version. (Its per-line-date caller served only the
    /// raw export routes and was deleted with them in S147 TASK-14716.)
    ///
    /// <para>
    /// Internal so PCS can call it without re-exposing the type via a public surface;
    /// <see cref="System.Runtime.CompilerServices.InternalsVisibleToAttribute"/> on
    /// <c>StatsTid.Integrations.Payroll</c> is not needed because the consumer lives in the
    /// same assembly.
    /// </para>
    /// </summary>
    internal static PayrollExportLine BuildLine(
        CalculationLineItem lineItem,
        CalculationResult result,
        EmploymentProfile profile,
        string wageType,
        DateOnly periodStart,
        DateOnly periodEnd,
        string okVersion,
        Guid manifestId)
        => new()
        {
            EmployeeId = profile.EmployeeId,
            WageType = wageType,
            Hours = lineItem.Hours,
            Amount = lineItem.Hours * lineItem.Rate,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            OkVersion = okVersion,
            SourceRuleId = result.RuleId,
            SourceTimeType = lineItem.TimeType,
            ManifestId = manifestId,
        };
}

/// <summary>One pay-code lookup: the time type, the segment's natural key and the segment's first day.</summary>
public sealed record WageTypeLookup(string TimeType, WtmNaturalKey Key, DateOnly AsOfDate);

/// <summary>
/// The answer to a <see cref="WageTypeLookup"/>: its code, or, when <paramref name="WageType"/> is <c>null</c>, the gap
/// the day falls in. <paramref name="UncoveredFrom"/> is the first day without a code, <c>null</c> when none existed
/// before it; <paramref name="UncoveredTo"/> is the first day covered again, or <c>null</c>.
/// </summary>
public sealed record WageTypeAnswer(string? WageType, DateOnly? UncoveredFrom, DateOnly? UncoveredTo);

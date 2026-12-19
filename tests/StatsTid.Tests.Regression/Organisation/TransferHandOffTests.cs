using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Organisation;

/// <summary>
/// S148 / TASK-14820-T (AC-C13f Docker half; AC-C13i) — a transfer dated into the past tells HR.
///
/// <para>
/// <b>In plain language.</b> If HR moves someone from a date inside a month that payroll has already
/// received, that month lands on HR's correction worklist with the reason "organisation transfer"; if the
/// date falls in a holiday year that has already been settled, that year is flagged. Nothing is
/// recalculated automatically (no payroll block, no holiday-balance revaluation): HR decides.
/// </para>
///
/// <para>
/// <b>Fixture.</b> Fixed clock Tuesday 10 November 2026; a <see cref="TestSupport.RegressionSeed"/> person
/// in STY01 moved to STY02 by a GlobalAdmin. The month and the settlement are seeded by SQL as
/// <c>ProfileBackdatingEndpointTests</c> does. Docker-gated: the class ran green on a throwaway local PostgreSQL 16 cluster in
/// TASK-15071-T; CI is the run of record.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class TransferHandOffTests : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _host = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
        _host = _factory.WithFixedToday(Clock);
        _ = _host.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _host?.Dispose();
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// <b>F.</b> June 2026 was exported for the person; a move STY01 → STY02 dated Monday 25 May 2026
    /// lands ONE EXPORTED_MONTH row for (2026, 6) whose single trigger is <c>ORGANISATION_TRANSFER</c>,
    /// dated 2026-05-25, carrying the transfer event's id. Asserted on the stored row and on the row as HR's list
    /// (<c>GET /api/hr/backdate-worklist</c>) returns it. Was <c>TransferBeforeExportedMonth_RowWithTransferTrigger_NoBlock</c>
    /// (S150 R-D103: the block no longer exists; the fact keeps the transfer's trigger row).
    /// <para><b>Red conditions.</b> Before C-13 a transfer writes no worklist row: the
    /// <c>Assert.Single</c> on the EXPORTED_MONTH rows fails (and <c>ORGANISATION_TRANSFER</c> is not
    /// even a known trigger kind). A transfer that writes the trigger with another kind, date or event id fails the
    /// trigger assertions, on the stored row and on the list's answer.</para>
    /// </summary>
    [Fact]
    public async Task TransferBeforeExportedMonth_ListsTheMonthWithTheTransferTrigger()
    {
        var cs = _harness.ConnectionString;
        var userId = await SeedPersonAsync(cs, "STY01");
        await SeedExportRecordAsync(cs, userId, 2026, 6);

        var rsp = await PutUserAsync(GlobalAdminClient(_host), cs, userId,
            new { primaryOrgId = "STY02", effectiveFrom = "2026-05-25" });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var row = Assert.Single(await ReadWorklistRowsAsync(cs, userId, "EXPORTED_MONTH"));
        Assert.Equal((2026, 6), (row.Year, row.Month));
        var trigger = Assert.Single(row.Triggers);
        Assert.Equal("ORGANISATION_TRANSFER", trigger.GetProperty("kind").GetString());
        Assert.Equal("2026-05-25", trigger.GetProperty("effectiveFrom").GetString());
        var evt = Assert.Single(await ReadEventsAsync(cs, userId, "UserOrganisationTransferred"));
        Assert.Equal(evt.EventId, trigger.GetProperty("eventId").GetGuid());

        // S150 R-D103: the row as HR's list returns it (the read model), not only as stored.
        using var listed = JsonDocument.Parse(await GlobalAdminClient(_host)
            .GetStringAsync($"/api/hr/backdate-worklist?employeeId={userId}"));
        var listedRow = Assert.Single(listed.RootElement.EnumerateArray());
        Assert.Equal("EXPORTED_MONTH", listedRow.GetProperty("kind").GetString());
        Assert.Equal(2026, listedRow.GetProperty("year").GetInt32());
        Assert.Equal(6, listedRow.GetProperty("month").GetInt32());
        var listedTrigger = Assert.Single(listedRow.GetProperty("triggers").EnumerateArray());
        Assert.Equal("ORGANISATION_TRANSFER", listedTrigger.GetProperty("kind").GetString());
        Assert.Equal("2026-05-25", listedTrigger.GetProperty("effectiveFrom").GetString());
        Assert.Equal(evt.EventId, listedTrigger.GetProperty("eventId").GetGuid());
    }

    /// <summary>
    /// <b>F.</b> // S150 REF:148 (owner Q3 = A): this fact was `TransferIntoSettledYear_SettledYearRow_NoRevaluation`; a transfer
    /// now re-derives the bookings it moves, so "no revaluation" is no longer the rule. The person's VACATION year 2025 is
    /// settled (an ACTIVE YEAR_END settlement whose valuation boundary is 2026-12-31, the
    /// <c>ProfileBackdatingEndpointTests</c> shape; balance total 25, used 0.5) and holds ONE booking, 3.7 h on Wednesday
    /// 3 June 2026 stored at 3.7 / 7.40 = 0.5000. STY02's local (AC, OK26) profile sets 35 h a week (in force since 5 January
    /// 2026). A move dated Monday 1 June 2026 lands ONE SETTLED_YEAR row (VACATION, 2025) holding TWO <c>ORGANISATION_TRANSFER</c>
    /// triggers of the transfer's one event, both dated 2026-06-01 (the fact's original purpose; R-5a-47): the date-path
    /// prediction (no figures) and the skip-path report (stored use 0.5000, would-be use 0.5286); the upsert appends, as
    /// <c>ProfileBackdatingEndpointTests</c> pins for the profile PUT. And the counted total stays FROZEN at its exact values (total 25,
    /// used 0.5): the booking row is rewritten to 3.7 / 7.00 = 0.5286, pending is set to 0.5286 - 0.5 = 0.0286, and exactly ONE
    /// <c>EntitlementBalanceRevalued</c> is written (<c>usedDelta</c> 0, withheld 0.0286, trigger <c>ORGANISATION_TRANSFER</c>).
    /// <para><b>Red conditions.</b> Before C-13 a transfer writes no worklist row: the <c>Assert.Single</c> on the SETTLED_YEAR
    /// rows fails. Before TASK-15004 the transfer re-derives nothing: the row stays 0.5000 and no event is written.</para>
    /// </summary>
    [Fact]
    public async Task TransferIntoSettledYear_SettledYearRow_RowsRewritten_UsedFrozen_PendingSet()
    {
        var cs = _harness.ConnectionString;
        var userId = await SeedPersonAsync(cs, "STY01");
        await ExecAsync(cs,
            """
            INSERT INTO vacation_settlements
                (employee_id, entitlement_type, entitlement_year, sequence,
                 settlement_state, trigger, snapshot)
            VALUES (@e, 'VACATION', 2025, 1, 'SETTLED', 'YEAR_END',
                    jsonb_build_object('settlementBoundaryDate', '2026-12-31'))
            """, ("e", userId));
        await ExecAsync(cs,
            """
            INSERT INTO entitlement_balances
                (balance_id, employee_id, entitlement_type, entitlement_year, total_quota, used)
            VALUES (gen_random_uuid(), @e, 'VACATION', 2025, 25, 0.5)
            """, ("e", userId));
        await ExecAsync(cs,
            """
            INSERT INTO absences_projection (event_id, employee_id, date, absence_type, hours, feriedage,
                                             agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, DATE '2026-06-03', 'VACATION', 3.7, 0.5000, 'AC', 'OK26', NOW(), 0)
            """, ("e", userId));
        await ExecAsync(cs,
            """
            INSERT INTO local_agreement_profiles
                (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to, weekly_norm_hours, created_by, version)
            VALUES (gen_random_uuid(), 'STY02', 'AC', 'OK26', DATE '2026-01-05', NULL, 35, 'S150-TEST', 1)
            """);

        var rsp = await PutUserAsync(GlobalAdminClient(_host), cs, userId,
            new { primaryOrgId = "STY02", effectiveFrom = "2026-06-01" });

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var row = Assert.Single(await ReadWorklistRowsAsync(cs, userId, "SETTLED_YEAR"));
        Assert.Equal(("VACATION", 2025), (row.EntitlementType, row.EntitlementYear));
        // S150 R-5a-47: the date path (transfer date, no figures) then the skip path (the figures), the same kind and event.
        Assert.Equal(2, row.Triggers.Count);
        var transferEvent = Assert.Single(await ReadEventsAsync(cs, userId, "UserOrganisationTransferred"));
        foreach (var t in row.Triggers)
        {
            Assert.Equal("ORGANISATION_TRANSFER", t.GetProperty("kind").GetString());
            Assert.Equal("2026-06-01", t.GetProperty("effectiveFrom").GetString());
            Assert.Equal(transferEvent.EventId, t.GetProperty("eventId").GetGuid());
        }
        var figures = Assert.Single(row.Triggers, t => t.TryGetProperty("storedUse", out _));
        Assert.Multiple(
            () => Assert.Equal(0.5000m, figures.GetProperty("storedUse").GetDecimal()),
            () => Assert.Equal(0.5286m, figures.GetProperty("wouldBeUse").GetDecimal()));

        // The counted total is frozen; the row is rewritten; pending holds the difference; one event reports it.
        Assert.Equal((25m, 0.5m), await ReadBalanceAsync(cs, userId));
        Assert.Equal(0.5286m, await ScalarDecimalAsync(cs,
            "SELECT feriedage FROM absences_projection WHERE employee_id = @e AND absence_type = 'VACATION'", ("e", userId)));
        Assert.Equal(0.0286m, await ScalarDecimalAsync(cs,
            "SELECT pending_used_delta FROM entitlement_balances WHERE employee_id = @e AND entitlement_type = 'VACATION' AND entitlement_year = 2025",
            ("e", userId)));
        Assert.Equal(1L, await ScalarLongAsync(cs,
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued'", ("s", $"employee-{userId}")));
        var revalued = JsonSerializer.Deserialize<JsonElement>((await ScalarStringAsync(cs, "SELECT event_payload::text FROM outbox_events WHERE stream_id = @s AND event_type = 'EntitlementBalanceRevalued'", ("s", $"employee-{userId}")))!);
        Assert.Multiple(
            () => Assert.Equal("ORGANISATION_TRANSFER", revalued.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0m, revalued.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(0.0286m, revalued.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(0.0286m, revalued.GetProperty("pendingUsedDeltaAfter").GetDecimal()));
    }

    private static async Task<decimal> ScalarDecimalAsync(string cs, string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToDecimal(await cmd.ExecuteScalarAsync());
    }

    // ─── helpers ─────────────────────────────────────────────────────────

    private sealed record WorklistRow(
        int? Year, int? Month, string? EntitlementType, int? EntitlementYear, IReadOnlyList<JsonElement> Triggers);

    private static async Task<IReadOnlyList<WorklistRow>> ReadWorklistRowsAsync(string cs, string employeeId, string kind)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT year, month, entitlement_type, entitlement_year, triggers::text
            FROM hr_backdate_worklist
            WHERE employee_id = @e AND kind = @k ORDER BY created_at, worklist_id
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("k", kind);
        var rows = new List<WorklistRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var triggers = JsonSerializer.Deserialize<JsonElement>(reader.GetString(4)).EnumerateArray().ToList();
            rows.Add(new WorklistRow(
                reader.IsDBNull(0) ? null : reader.GetInt32(0),
                reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetInt32(3),
                triggers));
        }
        return rows;
    }

    private static Task SeedExportRecordAsync(string cs, string employeeId, int year, int month) =>
        ExecAsync(cs,
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month,
                 original_lines, current_effective_lines, content_hash)
            VALUES (gen_random_uuid(), NULL, @e, @y, @m, '[]'::jsonb, '[]'::jsonb, @hash)
            """, ("e", employeeId), ("y", year), ("m", month), ("hash", $"hash-{year}-{month}"));

    private static async Task ExecAsync(string cs, string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): SQL is a compile-time test constant at every call site; values go
        // through parameters, never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<(decimal Total, decimal Used)> ReadBalanceAsync(string cs, string employeeId)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT total_quota, used FROM entitlement_balances
            WHERE employee_id = @e AND entitlement_type = 'VACATION' AND entitlement_year = 2025
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "expected the seeded entitlement_balances row.");
        return (reader.GetDecimal(0), reader.GetDecimal(1));
    }
}

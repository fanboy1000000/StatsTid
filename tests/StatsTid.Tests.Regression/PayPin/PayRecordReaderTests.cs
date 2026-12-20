using Npgsql;
using StatsTid.Tests.Regression.Hosting;
using Testcontainers.PostgreSql;

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// S150 / TASK-15082 (R-5a-191) — <c>DemoWorldPayRun.ReadRecordsAsync</c> maps every <c>payroll_export_records</c> column to
/// the right <see cref="PayRecord"/> member.
///
/// <para>
/// <b>Why, in plain language.</b> In the two demo worlds most of these columns hold the same value in every month (null,
/// or 0), so two columns read in each other's place would print the same text and PIN-1 could never notice. This fact
/// inserts one row whose 15 read columns all hold different, non-null, non-zero values (an exit kind and an exit date
/// included), and a second with every nullable column null, reads both back and checks each member. It runs neither
/// PIN-1 nor the demo payroll.
/// </para>
///
/// <para>
/// <b>Kind: N</b> (names the reader's new internal entry point), Docker-gated (<c>[Trait("Category","Docker")]</c>):
/// CI-pending until a CI run; run on a local PostgreSQL 16 cluster for the mutation evidence. <b>Red conditions:</b>
/// <c>15082/L-r1</c>, the reader's exit-forfeited and exit-deficit columns swapped (the old ordinals 10 and 11), and
/// <c>15082/L-r2</c>, cap-removed and daily-cap-excess swapped (ordinals 7 and 13): the swapped members' assertions
/// fail; <c>15082/L-n</c>, a dropped <c>IsDBNull</c> guard (on the stretches column): the reader throws on the second,
/// all-null probe row.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayRecordReaderTests
{
    [Fact]
    public async Task ReadRecordsAsync_MapsEachColumnToItsMember()
    {
        await using var container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("statstid_test")
            .WithUsername("statstid")
            .WithPassword("statstid_test")
            .Build();
        await container.StartAsync();
        var connectionString = container.GetConnectionString();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(connectionString);

        await using (var conn = new NpgsqlConnection(connectionString))
        {
            await conn.OpenAsync();
            // CA2100-justified (QUAL-073 ratchet): a literal on a throwaway test database; no input reaches it.
#pragma warning disable CA2100
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO payroll_export_records
                  (export_id, employee_id, year, month, original_lines, current_effective_lines, content_hash,
                   opening_balance, closing_balance, balance_provenance,
                   flex_cap_state, flex_cap_removed_hours, flex_exit_kind, flex_exit_date,
                   flex_exit_forfeited_hours, flex_exit_deficit_hours, flex_minus_cap_breach_hours,
                   flex_daily_cap_excess_hours, flex_membership_stretches)
                VALUES
                  (gen_random_uuid(), 'reader_probe', 2026, 6, '[]'::jsonb, '[]'::jsonb, 'probe',
                   11.5, 9.25, 'CHAINED',
                   'FORFEITED', 3.5, 'LEFT_SCHEME', DATE '2026-06-17',
                   4.75, 1.25, 2.5,
                   0.75, '2026-06-01..2026-06-17 ON; 2026-06-18..2026-07-01 OFF');
                INSERT INTO payroll_export_records
                  (export_id, employee_id, year, month, original_lines, current_effective_lines, content_hash)
                VALUES
                  (gen_random_uuid(), 'null_probe', 2026, 6, '[]'::jsonb, '[]'::jsonb, 'probe')
                """,
                conn);
#pragma warning restore CA2100
            await cmd.ExecuteNonQueryAsync();
        }

        var records = await DemoWorldPayRun.ReadRecordsAsync(connectionString);
        Assert.Equal(2, records.Count);
        var record = Assert.Single(records, r => r.EmployeeId == "reader_probe");

        Assert.Equal(
            new PayRecord(
                "reader_probe", 2026, 6, 11.5m, 9.25m, "CHAINED",
                "FORFEITED", 3.5m, "LEFT_SCHEME", new DateOnly(2026, 6, 17),
                4.75m, 1.25m, 2.5m,
                0.75m, "2026-06-01..2026-06-17 ON; 2026-06-18..2026-07-01 OFF", null),
            record);

        // The all-NULL row (the table's CHECK allows it): every nullable member reads as null, none throws.
        Assert.Equal(
            new PayRecord("null_probe", 2026, 6, null, null, null, null, null, null, null, null, null, null, null, null, null),
            Assert.Single(records, r => r.EmployeeId == "null_probe"));
    }
}

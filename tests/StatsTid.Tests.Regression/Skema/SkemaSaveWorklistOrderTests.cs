using Npgsql;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S150 TASK-15011-T (5a c2, R-5a-72) - a Skema save lists the settled years it wrote into in one canonical order.
///
/// <para>
/// <b>In plain language.</b> A Skema save that books into two settled holiday years tells HR's worklist about each. A customary-day
/// write appends to the same employee's worklist rows under a different lock, so the two requests cannot wait for each other as long
/// as both take the rows in the SAME order (otherwise each could hold one row and wait for the other's, and the database would abort
/// one of two valid requests). The agreed order is: the settled years by entitlement type (plain character order, not the database's
/// language-dependent order), then by year. This fact books VACATION first and SPECIAL_HOLIDAY second in one request and checks that
/// the worklist rows still come out SPECIAL_HOLIDAY first: the order is the rule's, not the request's.
/// </para>
///
/// <para>
/// <b>Fixture</b> (<see cref="QuotaUseWriterTestBase"/>, clock Monday 1 June 2026; dates checked): an HK employee employed since 2024.
/// Tuesday 10 March 2026 lies in the VACATION holiday year 2025 (1 September 2025 to 31 August 2026); Wednesday 11 March 2026 lies in the
/// SPECIAL_HOLIDAY year 2024 (accrual 2024; taking window 1 May 2025 to 30 April 2026, so a day before 1 May belongs to the taking window
/// that opened in May 2025). Both years are settled <c>YEAR_END</c> by SQL. Docker-gated: <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class SkemaSaveWorklistOrderTests : QuotaUseWriterTestBase
{
    private const string SpecialHolidayAbsence = "SPECIAL_HOLIDAY_ALLOWANCE";

    /// <summary>
    /// <b>F (CI).</b> One request posts 7.4 h of VACATION on Tuesday 10 March 2026 and then 7.4 h of SPECIAL_HOLIDAY_ALLOWANCE on Wednesday
    /// 11 March 2026, each into its settled year. The employee's <c>BackdateWorklistRowCreated</c> events, read by <c>outbox_id</c>, are
    /// (<c>SETTLED_YEAR</c>, <c>SPECIAL_HOLIDAY</c>, 2024) then (<c>SETTLED_YEAR</c>, <c>VACATION</c>, 2025): the canonical order (type, ordinal,
    /// then year), not the request's order.
    /// <para><b>Red conditions (F).</b> Before the canonical order the save listed its settled years in the request's order (the order its
    /// absence types were first posted), so the events come out VACATION first and the sequence assertion fails. Under mutation
    /// <c>15011-T/L-24</c> (the sort removed at <c>SkemaEndpoints.cs</c>'s settled-report loop) it fails the same way. The fact's premise, that
    /// both rows exist, is asserted first: a year the save did not write into would fail there with the actual list.</para>
    /// </summary>
    [Fact]
    public async Task SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder()
    {
        var emp = await SeedEmployeeAsync("HK", employmentStart: new DateOnly(2024, 1, 1));
        await ExecAsync(
            """
            INSERT INTO vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence, settlement_state, trigger, snapshot)
            VALUES (@e, 'VACATION', 2025, 1, 'SETTLED', 'YEAR_END', jsonb_build_object('settlementBoundaryDate', '2026-12-31', 'resetMonth', 9)),
                   (@e, 'SPECIAL_HOLIDAY', 2024, 1, 'SETTLED', 'YEAR_END', jsonb_build_object('settlementBoundaryDate', '2026-04-30', 'resetMonth', 1))
            """, ("e", emp));

        await SaveOkAsync(emp, Save(
            absences: new[] { (Tue10Mar, Vac, 7.4m), (new DateOnly(2026, 3, 11), SpecialHolidayAbsence, 7.4m) }, year: 2026, month: 3),
            "VACATION then SPECIAL_HOLIDAY_ALLOWANCE, both into settled years", EmployeeClient(emp, "HK"));

        var order = new List<string>();
        await using (var conn = new NpgsqlConnection(Fx.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                SELECT event_payload->>'entitlementType', event_payload->>'entitlementYear'
                FROM outbox_events WHERE stream_id = @s AND event_type = 'BackdateWorklistRowCreated' ORDER BY outbox_id
                """, conn);
            cmd.Parameters.AddWithValue("s", $"employee-{emp}");
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                order.Add($"{reader.GetString(0)}-{reader.GetString(1)}");
        }

        Assert.Equal(new[] { "SPECIAL_HOLIDAY-2024", "VACATION-2025" }, order);
    }
}

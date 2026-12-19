using System.Net;
using System.Text.Json;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T (TASK-15030's "Found, not fixed" item 4; R-D46 ruling 1; R-D53 ruling 6; S145 ruling R-6) - a paid
/// customary day "from 12:00" on a weekday whose institution has no office hours that day cannot be valued, so the month
/// is refused visibly, never paid as an empty or zero month; the same custom on a Saturday is worth nothing and refuses
/// nothing.
///
/// <para>
/// <b>In plain language.</b> "Paid time off from 12:00" is worth the office hours after noon. If the institution's profile
/// sets no office hours for Fridays, a Friday custom of that kind has no value the engine can work out. Since TASK-15043
/// payroll sends customs to the engine, such a month is refused with payroll's fixed, value-free message (no date, no
/// employee, nothing of the engine's reason), and nothing is written. On a Saturday the custom falls on no working day, so
/// it is worth 0 and the month is paid as usual.
/// </para>
///
/// <para>
/// <b>Inputs.</b> The profile (office hours Monday to Thursday 08:00-16:00, none on Friday) through the profile writer, the
/// custom (<c>PAID_DAY_OFF</c>, <c>FROM_TIME</c> 12:00, <c>GIVEN_TO_ALL</c>, a single date, valid from 1 January 2026)
/// through the customs writer (the Friday custom by SQL, S150 R-D68: the writer now refuses it); hours and approvals by SQL. June 2026, HK OK26, 7.40 h every weekday. Docker-gated:
/// <b>CI-pending</b>.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ClockTimeCustomRefusalTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private const string FixedMessage = "Rule engine evaluation failed; no payroll figure is produced for this period";

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public ClockTimeCustomRefusalTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>F (CI).</b> The custom on Friday 5 June 2026: <c>/calculate-and-export</c> answers <b>422</b> with
    /// <c>errorMessage</c> exactly "Rule engine evaluation failed; no payroll figure is produced for this period" (R-D53
    /// ruling 6), which holds no date, no employee id and nothing of the engine's sentence; and nothing is written: no export
    /// record (so no ledger record and no export line), no manifest, no export event.
    /// <para><b>Red conditions (F).</b> On master payroll sends no customs, so the engine never sees the Friday custom and
    /// pays June (200 with a record; the window aside), failing the 422; an empty-month answer would be a 200 with no lines.</para>
    /// <para><b>S150 R-D68 (re-pin).</b> The Friday custom is now seeded by SQL: the customs writer refuses it on creation (RQ-g,
    /// W2d-7), so only a state the editors can no longer make reaches payroll, which keeps its refusal as the backstop. The
    /// expected answer is unchanged. The Saturday fact below still goes through the writer.</para>
    /// </summary>
    [Fact]
    public async Task FromTimeCustom_OnAFridayWithNoOfficeHours_RefusesTheMonth_422_NothingWritten()
    {
        var p = await PersonWithTheCustomOnAsync(new DateOnly(2026, 6, 5));

        var response = await _w.ExportAsync(p, Jun);

        Assert.True(response.Status == HttpStatusCode.UnprocessableEntity, $"expected 422, got {(int)response.Status}: {response.Json}");
        using var body = JsonDocument.Parse(response.Json);
        var message = body.RootElement.GetProperty("errorMessage").GetString();
        Assert.Multiple(
            () => Assert.Equal(FixedMessage, message),
            () => Assert.DoesNotContain("2026", message!),
            () => Assert.DoesNotContain(p.EmployeeId, message!),
            () => Assert.DoesNotContain("office", message!, StringComparison.OrdinalIgnoreCase),
            () => Assert.DoesNotContain("FROM_TIME", message!));
        Assert.Equal(
            (0, 0, 0),
            (await _fx.CountRecordsAsync(p.EmployeeId), await _fx.CountManifestsAsync(p.EmployeeId), await _fx.CountExportEventsAsync(p.EmployeeId)));
    }

    /// <summary>
    /// <b>R (CI).</b> R-D46 ruling 1: the same custom on Saturday 6 June 2026 is worth 0 and refuses nothing: the export
    /// answers 200 and records June as usual (<c>LEDGER_START</c> 0 to 0 at the norm, <c>NO_CAP_CONFIGURED</c>, stretches
    /// <c>2026-06-01..2026-07-01 ON</c>).
    /// <para><b>Red conditions (R).</b> An engine or payroll check that refused a clock-time custom on any day without a
    /// window (not only on a working weekday) refuses this month too, failing the 200.</para>
    /// </summary>
    [Fact]
    public async Task FromTimeCustom_OnASaturday_IsWorthNothing_RefusesNothing()
    {
        var p = await PersonWithTheCustomOnAsync(new DateOnly(2026, 6, 6));

        var result = Ok(await _w.ExportAsync(p, Jun), "June");

        var expected = new Flex(0m, 0m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-06-01..2026-07-01 ON");
        var record = await _w.RequireRecordAsync(p, Jun);
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)));
    }

    private async Task<Person> PersonWithTheCustomOnAsync(DateOnly day)
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", new DateOnly(2026, 4, 1), new Dictionary<string, object?>
        {
            ["officeHoursMonStart"] = "08:00:00", ["officeHoursMonEnd"] = "16:00:00",
            ["officeHoursTueStart"] = "08:00:00", ["officeHoursTueEnd"] = "16:00:00",
            ["officeHoursWedStart"] = "08:00:00", ["officeHoursWedEnd"] = "16:00:00",
            ["officeHoursThuStart"] = "08:00:00", ["officeHoursThuEnd"] = "16:00:00",
        });
        if (day.DayOfWeek == DayOfWeek.Saturday)
        {
            // A Saturday is no working day, so RQ-g does not check it: the writer takes the custom.
            await _w.AddCustomAsync(p, new
            {
                singleDate = Iso(day),
                kind = "PAID_DAY_OFF",
                part = "FROM_TIME",
                partFromTime = "12:00:00",
                paidMode = "GIVEN_TO_ALL",
                validFrom = "2026-01-01",
            });
        }
        else
        {
            // S150 R-D68: by SQL. The customs writer now refuses this custom on creation (RQ-g, direction 1: no Friday window,
            // 400 OFFICE_HOURS_WINDOW_MISSING), so the state exists only if a window was removed or a row came in by other
            // means. Payroll's refusal is the backstop for exactly that state, and this fact pins it.
            await _w.ExecAsync(
                """
                INSERT INTO customary_days (custom_id, org_id, single_date, kind, part, part_from_time, paid_mode, status, valid_from, created_by)
                VALUES (gen_random_uuid(), @org, @day, 'PAID_DAY_OFF', 'FROM_TIME', TIME '12:00', 'GIVEN_TO_ALL', 'ACTIVE', DATE '2026-01-01', 'S150-TEST')
                """, ("org", p.OrgId), ("day", day));
        }
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, Jun30);
        return p;
    }
}

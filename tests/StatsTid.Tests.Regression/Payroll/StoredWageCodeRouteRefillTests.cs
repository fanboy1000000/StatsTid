using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.Hosting;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;
using static StatsTid.Tests.Regression.Payroll.WageCodeProofKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 / TASK-15222 (AC-21 c, through the routes; ruling 13) — a recorded June keeps its pay codes when an administrator
/// deletes the normal-hours mapping and later fills the gap with another code, both on the real admin routes.
/// (<see cref="StoredWageCodeMappingChangeTests"/> makes the same change with SQL.) June has 18 weekdays of 7.40 h before
/// the 25th (133.20 h) and 4 from it (29.60 h). Each test owns a database. Docker-gated, CI-pending.
/// </summary>
[Trait("Category", "Docker")]
public sealed class StoredWageCodeRouteRefillTests : IAsyncLifetime
{
    private const string Old = "SLS_0110";
    private const string New = "SLS_0199";
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Jun25 = new(2026, 6, 25);

    private readonly FlexLedgerHostFixture _fx = new();
    private FlexRecordingWorld _w = null!;

    public async Task InitializeAsync()
    {
        await _fx.InitializeAsync();
        _w = FlexRecordingWorld.Create(_fx);
    }

    public async Task DisposeAsync()
    {
        await _w.DisposeAsync();
        await _fx.DisposeAsync();
    }

    /// <summary>
    /// The mapping is deleted on 20 June (the segment from the 25th starts after it) or on 1 July (June is finished), and
    /// the gap is filled ten days later. For the unfinished month a correction, which is a fresh calculation, moves the
    /// 29.60 h to the new code, so the change was real; for the finished month it moves nothing. The recorded month's
    /// replay shows the recorded codes either way.
    /// <para><b>Red conditions.</b> Mutation: let the replay look the codes up in the table instead of reading the stored
    /// ones: for the unfinished month the last segment shows <c>SLS_0199</c>.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [InlineData("2026-06-20", true)]
    [InlineData("2026-07-01", false)]
    public async Task DeletedAndRefilledThroughTheRoutes_TheReplayKeepsTheRecordedCodes(string deletedOn, bool unfinished)
    {
        var day = DateOnly.ParseExact(deletedOn, "yyyy-MM-dd");
        var p = await CutPersonAsync(_w, Jun);
        var recorded = Ok(await _w.ExportAsync(p, Jun), "June, recorded");
        var expected = new (DateOnly, string, string, decimal)[] { (Jun, NormalHours, Old, 133.20m), (Jun25, NormalHours, Old, 29.60m) };
        Assert.Equal(expected, Summary(recorded.ExportLines));
        var original = await NewestManifestAsync(_fx, p.EmployeeId);

        using (var backend = new StatsTidWebApplicationFactory(_fx.ConnectionString))
        {
            using (var deleteDay = backend.WithFixedToday(day))
            using (var admin = GapFill.AdminClient(deleteDay))
                await GapFill.AssertStatusAsync(204, await GapFill.DeleteAsync(admin, NormalHours, version: 1, ok: "OK26"));

            using (var fillDay = backend.WithFixedToday(day.AddDays(10)))
            using (var admin = GapFill.AdminClient(fillDay))
            {
                var body = GapFill.FillBody(NormalHours, day, null, wageType: New);
                body["okVersion"] = "OK26";
                await GapFill.AssertStatusAsync(201, await GapFill.FillAsync(admin, body));
            }
        }

        var correction = OkCorrection(await _w.RecalculateAsync(p, Jun), "June, corrected after the refill");
        Assert.Equal(
            unfinished ? new[] { (Old, -29.60m), (New, 29.60m) } : [],
            correction.CorrectionLines.Select(l => (l.WageType, l.DifferenceHours))
                .OrderBy(t => t.WageType, StringComparer.Ordinal).ToArray());

        var replay = await ReplayRealAsync(_fx, original);

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Equal(expected, Summary(replay.ExportLines));
    }
}

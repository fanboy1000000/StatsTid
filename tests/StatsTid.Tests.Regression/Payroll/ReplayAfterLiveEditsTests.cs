using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;
using static StatsTid.Tests.Regression.Segmentation.ReplayTestKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 TASK-15051-T (AC-2.14; r3.1 REF:311; ADR-016 D10, ADR-043 D9, D12; R11; M-39) - replaying a recorded month after the live world
/// changed gives back the recorded month: a customary day changed on one of its days, the person's flex membership changed inside it, and
/// the office-hours window changed, all by their writers, move nothing in the replay.
///
/// <para><b>In plain language.</b> A payslip must be provable after the fact. "Replay" re-runs a past month from the inputs that month
/// recorded about itself, never from today's customs, membership or office hours. June 2026 is calculated and recorded. Afterwards an
/// administrator records a whole-day paid day off, given to all, for 12 June (a day nobody worked), HR takes the person off the flex scheme from 22 June,
/// and the Friday office hours are cut from 08:00-16:00 to 08:00-14:00. Replaying June must still give the month that was recorded, the
/// evaluation marker <c>monthly-norm-v1</c> included. If the replay peeked at today's customs, the 12th would suddenly be a paid day.</para>
///
/// <para><b>The world, with the figures by hand.</b> HK, OK26, a full-timer (7.40 h a day), in an organisation of their own
/// (<see cref="FlexRecordingWorld"/>: the real Backend host for the writers, the real Payroll host with the real Rule Engine for the
/// month). June 2026 has 22 weekdays (1-5, 8-12, 15-19, 22-26, 29-30) and no holiday, so the norm is 22 x 7.40 = 162.80 h. The profile
/// has the Monday-to-Friday window 08:00-16:00. A <c>FROM_TIME</c> 12:00 paid day off is recorded for Friday 19 June (the credit is the
/// window after noon, 4.00 h). Every weekday is worked 7.40 h except Friday 12 June and Friday 19 June, which are empty. So the month's
/// flex: 20 worked days = 148.00, plus the 4.00 credit on the 19th, minus the norm 162.80 = <b>-10.80</b> (opening 0), all on the scheme
/// (<c>2026-06-01..2026-07-01 ON</c>), no exit.</para>
///
/// <para><b>Kinds.</b> The headline fact is <b>N</b> for the customs half, proved by mutation <b>M-39</b> (the replay reads the live
/// customs instead of the list frozen on the manifest; <c>ReplayAsync</c>), and <b>R</b> for the membership and office-hours halves (their
/// frozen readings are older: <c>MembershipBoundaryFreezeTests</c>, <c>FrozenConfigReplayTests</c>; they are asserted here in the same
/// replay so a later change cannot undo them quietly). The three non-vacuity facts show each live edit WOULD have moved the month had it
/// been in the world when it was recorded. Docker-gated: <b>CI-pending</b>, never locally green.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ReplayAfterLiveEditsTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly Jun = new(2026, 6, 1);
    private static readonly DateOnly Apr1 = new(2026, 4, 1);
    private static readonly DateOnly Jun12 = new(2026, 6, 12);
    private static readonly DateOnly Jun19 = new(2026, 6, 19);

    private const string Marker = "monthly-norm-v1";

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public ReplayAfterLiveEditsTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    // ─── the replay itself ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind N (CI) under <b>M-39</b> for the customs edit; kind R for the membership and office-hours edits. AC-2.14, REF:311.</b>
    /// June 2026 is calculated and recorded through the real Payroll host (premises asserted from the class remark: closing
    /// <b>-10.80</b>, stretches <c>2026-06-01..2026-07-01 ON</c>, no exit, the marker <c>monthly-norm-v1</c> on the stored manifest). Then,
    /// through the writers: (1) a whole-day paid day off (<c>GIVEN_TO_ALL</c>, not a closure day, which credits nothing) for the empty Friday 12 June (customs route), (2) HR takes the person
    /// off the flex scheme from Monday 22 June (HR-facts route), (3) the Friday window is cut to 08:00-14:00 from 1 June (profile PUT). The
    /// replay by manifest id succeeds and equals the recorded month <b>byte for byte</b> (the whole result as canonical JSON, manifest ids
    /// included), and the stored marker is unchanged.
    /// <para><b>Red conditions.</b> <b>M-39</b> (<c>PeriodCalculationService.ReplayAsync</c>: after <c>FrozenEvaluationInputs</c>,
    /// <c>inputs = inputs with { CustomaryDays = await ResolvePieceCustomsAsync(frozen.Pieces, ct) };</c>) sends the live customs, so the
    /// 12th is credited 7.40 h: the canonical comparison fails and the closing reads -3.40, not -10.80.</para>
    /// <para><b>Expected reds under M-39: four, one Docker and three Unit.</b> The one Docker red is this class's headline fact (the only red among the 30 replay facts of six classes run
    /// under M-39). The three Unit reds sit outside this file, because each builds a replay service that has no
    /// customs reader or compares what the replay sends, and M-39 makes the replay read or send the live customs:
    /// <c>MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader</c>,
    /// <c>PayrollFlexInputsRequestTests.Replay_SendsTheFrozenValues_NotTheLiveOnes</c> and
    /// <c>PayrollFlexInputsRequestTests.Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership</c>.</para>
    /// </summary>
    [Fact]
    public async Task ReplayOfARecordedMonth_AfterLiveEditsToCustomsMembershipAndOfficeHours_ReproducesIt()
    {
        var p = await WorldAsync();
        var recorded = Ok(await _w.ExportAsync(p, Jun), "June, recorded");
        var manifestId = await ManifestIdAsync(p);
        Assert.Multiple(
            () => Assert.Equal(-10.80m, recorded.ClosingFlexBalance),
            () => Assert.Equal("2026-06-01..2026-07-01 ON", recorded.FlexMembershipStretches),
            () => Assert.Null(recorded.LastExitKind));
        Assert.Equal(Marker, await MarkerOfAsync(manifestId));

        await _w.AddCustomAsync(p, WholeDayPaidDayOffBody("2026-06-12"));
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 22), onFlexScheme: false);
        var cut = await _w.TrySaveProfileAsync(p, "OK26", Jun, Windows(end: "14:00:00"), await _w.OpenProfileVersionAsync(p, "OK26"));
        Assert.True(cut.Status == System.Net.HttpStatusCode.OK, $"set-up: the office-hours change should answer 200, got {(int)cut.Status}: {cut.Body}");

        var replay = await Pcs().ReplayAsync(manifestId, "Bearer " + FlexLedgerHostFixture.MintGlobalAdminToken());

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Equal(Canonical(recorded, withManifestIds: true), Canonical(replay, withManifestIds: true));
        Assert.Equal(-10.80m, replay.ClosingFlexBalance);
        Assert.Equal(Marker, await MarkerOfAsync(manifestId));
    }

    // ─── non-vacuity: each edit, made BEFORE the recording, would have moved the month ─────────────────────────

    /// <summary>
    /// <b>Kind R (CI), the non-vacuity of the customs edit.</b> The same world, but the whole-day paid day off (given to all) for 12 June is recorded
    /// <i>before</i> June is calculated: the 12th is credited 7.40 h, so the month's flex is 148.00 + 7.40 + 4.00 - 162.80 =
    /// <b>-3.40</b>, not -10.80. This is the difference M-39 would introduce into a replay.
    /// <para><b>Red conditions (R).</b> A customs reader or a payroll that ignored a whole-day paid day off on an empty day keeps -10.80.</para>
    /// </summary>
    [Fact]
    public async Task NonVacuity_ThePaidDayOffRecordedBeforeTheMonth_MovesTheClosingToMinus340()
    {
        var p = await WorldAsync();
        await _w.AddCustomAsync(p, WholeDayPaidDayOffBody("2026-06-12"));

        var recorded = Ok(await _w.ExportAsync(p, Jun), "June, recorded with the paid day off");

        Assert.Equal(-3.40m, recorded.ClosingFlexBalance);
    }

    /// <summary>
    /// <b>Kind R (CI), the non-vacuity of the office-hours edit.</b> The Friday window is 08:00-14:00 from 1 June <i>before</i> June is
    /// calculated: the 19th's credit is the window after noon, 2.00 h, so the month's flex is 148.00 + 2.00 - 162.80 = <b>-12.80</b>, not
    /// -10.80.
    /// <para><b>Red conditions (R).</b> A pricing that ignored the profile's window keeps -10.80.</para>
    /// </summary>
    [Fact]
    public async Task NonVacuity_TheShorterFridayRecordedBeforeTheMonth_MovesTheClosingToMinus1280()
    {
        var p = await WorldAsync();
        var cut = await _w.TrySaveProfileAsync(p, "OK26", Jun, Windows(end: "14:00:00"), await _w.OpenProfileVersionAsync(p, "OK26"));
        Assert.True(cut.Status == System.Net.HttpStatusCode.OK, $"set-up: the office-hours change should answer 200, got {(int)cut.Status}: {cut.Body}");

        var recorded = Ok(await _w.ExportAsync(p, Jun), "June, recorded with the shorter Friday");

        Assert.Equal(-12.80m, recorded.ClosingFlexBalance);
    }

    /// <summary>
    /// <b>Kind R (CI), the non-vacuity of the membership edit.</b> HR takes the person off the scheme from 22 June <i>before</i> June is
    /// calculated: the month ends in a <c>LEFT_SCHEME</c> exit, where the original month has none.
    /// <para><b>Red conditions (R).</b> A calculation that ignored the HR-facts rows records no exit.</para>
    /// </summary>
    [Fact]
    public async Task NonVacuity_TheLeaveRecordedBeforeTheMonth_EndsTheMonthInAnExit()
    {
        var p = await WorldAsync();
        await _w.SaveMembershipAsync(p, new DateOnly(2026, 6, 22), onFlexScheme: false);

        var recorded = Ok(await _w.ExportAsync(p, Jun), "June, recorded with the leave");

        Assert.Equal("LEFT_SCHEME", recorded.LastExitKind);
    }

    // ─── helpers ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The original world (see the class remark): a person with the Monday-to-Friday 08:00-16:00 window (profile writer, from 1 April
    /// 2026), the 12:00 custom for Friday 19 June (customs writer), 7.40 h worked on every June weekday but the 12th and the 19th, and
    /// June approved.
    /// </summary>
    private async Task<Person> WorldAsync()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", Apr1, Windows(end: "16:00:00"));
        await _w.AddCustomAsync(p, new
        {
            singleDate = "2026-06-19", kind = "PAID_DAY_OFF", part = "FROM_TIME", partFromTime = "12:00:00",
            paidMode = "GIVEN_TO_ALL", validFrom = "2026-01-01",
        });
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 30), skip: new[] { Jun12, Jun19 });
        await _w.ApproveMonthAsync(p, Jun);
        return p;
    }

    /// <summary>08:00 to <paramref name="end"/> on every weekday.</summary>
    private static Dictionary<string, object?> Windows(string end)
    {
        var settings = new Dictionary<string, object?>();
        foreach (var day in new[] { "Mon", "Tue", "Wed", "Thu", "Fri" })
        {
            settings[$"officeHours{day}Start"] = "08:00:00";
            settings[$"officeHours{day}End"] = end;
        }
        return settings;
    }

    private static object WholeDayPaidDayOffBody(string singleDate) => new
    {
        singleDate, kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom = "2026-01-01",
    };

    /// <summary>The payroll host's own calculation service (the singleton the export route used).</summary>
    private PeriodCalculationService Pcs() => _fx.RealEngineHost.Services.GetRequiredService<PeriodCalculationService>();

    /// <summary>The person's one manifest (the month's calculation).</summary>
    private async Task<Guid> ManifestIdAsync(Person p)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT manifest_id FROM segment_manifests WHERE employee_id = @e ORDER BY created_at DESC LIMIT 1", conn);
        cmd.Parameters.AddWithValue("e", p.EmployeeId);
        return (Guid)(await cmd.ExecuteScalarAsync() ?? throw new Xunit.Sdk.XunitException($"no segment_manifests row for {p.EmployeeId}"));
    }

    /// <summary>The evaluation marker stored on the manifest's frozen inputs.</summary>
    private async Task<string?> MarkerOfAsync(Guid manifestId)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT plan_inputs_jsonb->>'evaluationModel' FROM segment_manifests WHERE manifest_id = @id", conn);
        cmd.Parameters.AddWithValue("id", manifestId);
        return await cmd.ExecuteScalarAsync() as string;
    }
}

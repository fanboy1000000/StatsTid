using StatsTid.Integrations.Payroll.Services;
using static StatsTid.Tests.Regression.Segmentation.ReplayTestKit;

namespace StatsTid.Tests.Regression.Segmentation;

/// <summary>
/// S150 / TASK-15013-T (CI-W1, r3.1 P-5 and W1's "a W0 manifest replays") - a month whose proof was stored before wave 1 (no
/// membership timeline, no membership on any piece, no customary days on any run) still replays, under the same evaluation
/// marker <c>monthly-norm-v1</c>, to the identical result.
///
/// <para>
/// <b>In plain language.</b> Wave 1 puts new facts into every month's proof. Months already recorded in the database hold the
/// older, shorter proof. They must keep replaying: nobody may be told "cannot be proved" for a month that was proved when it
/// was recorded, and replay must not go and read today's membership or customs to fill the gap. The fact calculates September
/// 2026, then rewrites the stored proof in the database to what a pre-wave-1 service wrote (the new members removed from the
/// stored JSON, by SQL), and replays it by manifest id.
/// </para>
///
/// <para>
/// <b>Kind R</b> (a regression pin: an existing behaviour kept). Docker-gated; <b>CI-pending</b>. The local twin, which
/// needs no database and also builds the replay service with neither new reader, is
/// <c>MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader</c>. The precedent
/// is <see cref="ReplayFrozenInputsTests"/> (RP1's byte-identity, RP9's stored-slot rewrite).
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class W0ManifestReplayTests : IAsyncLifetime
{
    private const string Emp = "EMP-RPL-15013";

    private static readonly DateOnly Aug31 = new(2026, 8, 31);
    private static readonly DateOnly Sep1 = new(2026, 9, 1);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);

    private TestFixtures.DockerHarness _harness = null!;
    private HoursSeeder _seed = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await PrepareDatabaseAsync(_harness);
        _seed = new HoursSeeder(_harness);
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    /// <summary>
    /// <b>R (CI).</b> September 2026 is calculated forward (the proof now holds the wave-1 members: asserted first, so the
    /// fact cannot pass by the members never having been written). The stored <c>plan_inputs_jsonb</c> is then rewritten to the
    /// pre-wave-1 shape: <c>membershipTimeline</c> removed, <c>onFlexScheme</c> and <c>onFlexSchemeDayAfter</c> removed from every
    /// piece, <c>customaryDays</c> removed from every configuration run (asserted gone). The replay by manifest id succeeds and is
    /// byte-identical to the forward result in every member but one: S150 R-D60, a manifest without a frozen membership timeline
    /// has no stretches text, so the replay's <c>FlexMembershipStretches</c> is null (asserted) where the forward result holds
    /// <c>2026-09-01..2026-10-01 ON</c> (September with no HR-facts row: on from the 1st to the day after the month), and the
    /// canonical JSON is compared with that one member removed.
    /// <para><b>Red conditions (kind R).</b> A replay that required the new members (an <c>IsComplete</c> that refused a null
    /// timeline) (mutation 15013-T/L-8) is refused <c>replay-manifest-without-frozen-inputs</c> and fails the
    /// success assertion. This fixture's service is built by <c>ReplayTestKit.BuildPcs</c>, which passes the two fakes, so it cannot
    /// prove that a replay never reads live membership or customs: the fact asserts only "not refused, byte-identical". The local
    /// twin <c>MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader</c> builds the
    /// replay service with neither reader, and M-39 (CI-M2) guards the live-customs read.</para>
    /// </summary>
    [Fact]
    public async Task Replay_OfAManifestStoredBeforeWaveOne_Succeeds_ByteIdentical()
    {
        var approval = new FakeApprovalReader(); // S145 R26: M-1 is treated as APPROVED
        var pcs = BuildPcs(_harness, new ReplayEchoRuleEngine(), approval, RealHoursReader(_harness));
        var replayPcs = BuildPcs(_harness, new ReplayEchoRuleEngine(), approval, RealHoursReader(_harness));

        await _seed.WeekdaysAsync(Emp, Aug31, Sep30, 7.4m);
        var forward = await ForwardAsync(pcs, Emp, Sep1, Sep30);

        var stored = await ReadPlanInputsAsync(_harness, forward.ManifestId);
        Assert.NotNull(stored);
        Assert.Contains("\"membershipTimeline\"", stored);
        Assert.Contains("\"onFlexScheme\"", stored);
        Assert.Contains("\"customaryDays\"", stored);

        await ExecAsync(_harness,
            """
            UPDATE segment_manifests SET plan_inputs_jsonb =
                (plan_inputs_jsonb - 'membershipTimeline')
                || jsonb_build_object(
                    'pieces', (SELECT jsonb_agg(p - 'onFlexScheme' - 'onFlexSchemeDayAfter')
                               FROM jsonb_array_elements(plan_inputs_jsonb -> 'pieces') AS p),
                    'configRuns', (SELECT jsonb_agg(r - 'customaryDays')
                                   FROM jsonb_array_elements(plan_inputs_jsonb -> 'configRuns') AS r))
            WHERE manifest_id = @id
            """, ("id", forward.ManifestId));

        var w0 = await ReadPlanInputsAsync(_harness, forward.ManifestId);
        Assert.NotNull(w0);
        Assert.DoesNotContain("membershipTimeline", w0);
        Assert.DoesNotContain("onFlexScheme", w0);
        Assert.DoesNotContain("customaryDays", w0);
        Assert.Contains("\"monthly-norm-v1\"", w0); // the same marker (the live engine's; S150 r3.1 S1-2: v4 -> v1: the stored proof's purpose is unchanged)

        var replay = await replayPcs.ReplayAsync(forward.ManifestId);

        Assert.True(replay.Success);
        // S150 R-D60: a manifest without a frozen timeline has no stretches, so the replay's text is null while the forward
        // result's is September's all-on text (no HR-facts row is on; the month's days plus the day after). What is compared
        // byte for byte is every other member of the result: the canonical JSON with only flexMembershipStretches removed.
        Assert.Equal("2026-09-01..2026-10-01 ON", forward.Result.FlexMembershipStretches);
        Assert.Null(replay.FlexMembershipStretches);
        Assert.Equal(WithoutStretches(forward.Result), WithoutStretches(replay));
    }

    /// <summary>The canonical JSON (manifest ids kept) with the one member a replay without a frozen timeline cannot carry removed.</summary>
    private static string WithoutStretches(StatsTid.SharedKernel.Models.PeriodCalculationResult result)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(Canonical(result, withManifestIds: true))!.AsObject();
        node.Remove("flexMembershipStretches");
        return node.ToJsonString();
    }
}

using System.Net;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Payroll.WageCodeProofKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 / TASK-15221-T (AC-35; contract C4) - a recorded proof without pay codes is refused by name, with no engine call, from
/// the projection row and from the event alike; a month without lines replays; an unreadable date is refused, on the event as
/// "not found" and on the row by name.
///
/// <para><b>In plain language.</b> Months recorded before pay codes were stored cannot be replayed: guessing the code from today's
/// table is what this sprint removes. The proof lives in two places (the fast table and the permanent event log), so both are
/// tried: for the event case the table row is deleted after the event is published.</para>
///
/// <para>Every test seeds its own person, so the shared database is not shared state. Docker-gated: <b>CI-pending</b>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class StoredWageCodeProofRefusalTests : IClassFixture<FlexLedgerHostFixture>
{
    private static readonly DateOnly Jun = new(2026, 6, 1);

    private readonly FlexLedgerHostFixture _fx;

    public StoredWageCodeProofRefusalTests(FlexLedgerHostFixture fx) => _fx = fx;

    /// <summary>
    /// <b>RED (AC-35).</b> The stored proof loses its <c>wageTypeCodes</c> member: the replay throws
    /// <c>replay-manifest-without-frozen-inputs</c> and asks the Rule Engine nothing.
    /// <para><b>Red conditions.</b> Today no proof holds pay codes and the replay accepts it: "Assert.Throws() Failure: No
    /// exception was thrown". After the fix, a replay that falls back to the live table for a missing list fails the same way.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData(ProofSource.Projection)]
    [InlineData(ProofSource.Event)]
    public async Task ProofWithoutPayCodes_IsRefused_BeforeTheEngine(ProofSource source)
    {
        var (employeeId, manifestId) = await ProofWorld.RecordAsync(_fx, source, withHours: true);
        await ProofWorld.DamageAsync(_fx, source, manifestId, "d - 'wageTypeCodes'");
        var calls = _fx.Engine.CallCountFor(employeeId);

        var refused = await Assert.ThrowsAsync<ReplayRefusedException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.Equal("replay-manifest-without-frozen-inputs", refused.Reason);
        Assert.Equal(calls, _fx.Engine.CallCountFor(employeeId));
    }

    /// <summary>
    /// <b>GUARD (AC-35, a month without lines).</b> A month with no recorded hours stores an empty list, which is complete: its
    /// replay succeeds with no export lines.
    /// <para><b>Red conditions (mutation).</b> "Treat an empty list as missing": the replay throws
    /// <c>replay-manifest-without-frozen-inputs</c>.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GUARD")]
    [InlineData(ProofSource.Projection)]
    [InlineData(ProofSource.Event)]
    public async Task MonthWithoutLines_Replays(ProofSource source)
    {
        var (_, manifestId) = await ProofWorld.RecordAsync(_fx, source, withHours: false);

        var replay = await ReplayStubAsync(_fx, manifestId);

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Empty(replay.ExportLines);
    }

    /// <summary>
    /// <b>GUARD (C4, an unreadable date).</b> On the event path a proof with an unreadable stored date is refused as "manifest not
    /// found" before any engine call. (The projection row's answer is the next fact's.)
    /// <para><b>Red conditions (mutation).</b> "Catch the decode failure of the event and replay without frozen inputs" (or answer a
    /// refusal of another name): the exception type and "not found" assertions fail.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task UnreadableDateOnTheEvent_IsRefusedAsNotFound_BeforeTheEngine()
    {
        var (employeeId, manifestId) = await ProofWorld.RecordAsync(_fx, ProofSource.Event, withHours: true);
        await ProofWorld.DamageAsync(_fx, ProofSource.Event, manifestId, "jsonb_set(d, '{pieces,0,from}', '\"\"')");
        var calls = _fx.Engine.CallCountFor(employeeId);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.Contains("not found", refused.Message);
        Assert.Equal(calls, _fx.Engine.CallCountFor(employeeId));
    }

    /// <summary>
    /// <b>GUARD (S152 ruling 8, an unreadable date in the table row).</b> The row was found, so its damage is named: refused
    /// <c>replay-manifest-without-frozen-inputs</c> before any engine call, never answered from the event.
    /// <para><b>Red conditions (mutation).</b> In <c>PostgresSegmentManifestStore.DecodeProjectionRow</c> delete the <c>throw</c>
    /// and return <c>null</c> after the warning (or fall back to the event): the replay throws "not found"
    /// (<c>InvalidOperationException</c>) or succeeds.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task UnreadableDateOnTheRow_IsRefusedByName_BeforeTheEngine()
    {
        var (employeeId, manifestId) = await ProofWorld.RecordAsync(_fx, ProofSource.Projection, withHours: true);
        await ProofWorld.DamageAsync(_fx, ProofSource.Projection, manifestId, "jsonb_set(d, '{pieces,0,from}', '\"\"')");
        var calls = _fx.Engine.CallCountFor(employeeId);

        var refused = await Assert.ThrowsAsync<ReplayRefusedException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.Equal("replay-manifest-without-frozen-inputs", refused.Reason);
        Assert.Equal(calls, _fx.Engine.CallCountFor(employeeId));
    }
}

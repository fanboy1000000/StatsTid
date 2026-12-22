using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;
using static StatsTid.Tests.Regression.Payroll.WageCodeProofKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 / TASK-15221-T (AC-36; contract C4) - a stored pay-code list that is damaged, incomplete or has spare entries.
/// <b>GATE</b>: these need the <c>wageTypeCodes</c> member TASK-15221 creates; each is proved by the named mutation at the gate.
///
/// <para><b>In plain language.</b> Pay codes are part of the proof. A proof that says two things about one code, or leaves part of
/// an entry out, is damaged and refused at once; a proof that simply lacks the code of one line is refused by its own name; one
/// spare entry nobody needs is ignored. The seeded month is June 2026, one segment, one time type (<c>NORMAL_HOURS</c>,
/// <c>SLS_0110</c>), so <c>wageTypeCodes[0]</c> is that entry.</para>
///
/// <para>Every test seeds its own person. Docker-gated: <b>CI-pending</b>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class StoredWageCodeGateTests : IClassFixture<FlexLedgerHostFixture>
{
    private readonly FlexLedgerHostFixture _fx;

    public StoredWageCodeGateTests(FlexLedgerHostFixture fx) => _fx = fx;

    public static IEnumerable<object[]> Damages()
    {
        const string entry = "d->'wageTypeCodes'->0";
        var damages = new (string Name, string Sql)[]
        {
            ("duplicate, same code", $"jsonb_set(d, '{{wageTypeCodes}}', (d->'wageTypeCodes') || ({entry}))"),
            ("duplicate, other code", $"jsonb_set(d, '{{wageTypeCodes}}', (d->'wageTypeCodes') || jsonb_set({entry}, '{{wageType}}', '\"SLS_9999\"'))"),
            ("segmentStart left out", "d #- '{wageTypeCodes,0,segmentStart}'"),
            ("timeType left out", "d #- '{wageTypeCodes,0,timeType}'"),
            ("wageType left out", "d #- '{wageTypeCodes,0,wageType}'"),
            ("segmentStart null", "jsonb_set(d, '{wageTypeCodes,0,segmentStart}', 'null')"),
            ("timeType null", "jsonb_set(d, '{wageTypeCodes,0,timeType}', 'null')"),
            ("wageType null", "jsonb_set(d, '{wageTypeCodes,0,wageType}', 'null')"),
            ("timeType empty", "jsonb_set(d, '{wageTypeCodes,0,timeType}', '\"\"')"),
            ("wageType empty", "jsonb_set(d, '{wageTypeCodes,0,wageType}', '\"\"')"),
        };
        foreach (var source in new[] { ProofSource.Projection, ProofSource.Event })
            foreach (var (name, sql) in damages)
                yield return new object[] { source, name, sql };
    }

    /// <summary>
    /// <b>GATE (AC-36, damaged list).</b> Every damage is refused <c>replay-manifest-without-frozen-inputs</c> with no engine call,
    /// from both sources.
    /// <para><b>Red conditions (mutations, one each).</b> "Take the first entry" (duplicates succeed); "accept an empty code or time
    /// type" (empty cases succeed); "mark the three members <c>[JsonRequired]</c>" (event, left out: refused as not found, so the
    /// exception type is <c>InvalidOperationException</c>, not <c>ReplayRefusedException</c>); "drop the null check" (null cases
    /// succeed or crash).</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [MemberData(nameof(Damages))]
    public async Task DamagedPayCodeList_IsRefused_BeforeTheEngine(ProofSource source, string name, string sql)
    {
        var (employeeId, manifestId) = await ProofWorld.RecordAsync(_fx, source, withHours: true);
        await ProofWorld.DamageAsync(_fx, source, manifestId, sql);
        var calls = _fx.Engine.CallCountFor(employeeId);

        var refused = await Assert.ThrowsAsync<ReplayRefusedException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.True(refused.Reason == "replay-manifest-without-frozen-inputs", $"{name}: {refused.Reason}");
        Assert.Equal(calls, _fx.Engine.CallCountFor(employeeId));
    }

    /// <summary>
    /// <b>GATE (AC-36, one code missing).</b> The only entry is removed (the list is then empty, not damaged): refused
    /// <c>replay-wage-type-code-missing</c>.
    /// <para><b>Red conditions (mutation).</b> "Skip the line with no stored code": the replay succeeds with fewer lines.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [InlineData(ProofSource.Projection)]
    [InlineData(ProofSource.Event)]
    public async Task LineWithoutAStoredCode_IsRefusedByItsOwnName(ProofSource source)
    {
        var (_, manifestId) = await ProofWorld.RecordAsync(_fx, source, withHours: true);
        await RequireOneStoredCodeAsync(source, manifestId);
        await ProofWorld.DamageAsync(_fx, source, manifestId, "d #- '{wageTypeCodes,0}'");

        var refused = await Assert.ThrowsAsync<ReplayRefusedException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.Equal("replay-wage-type-code-missing", refused.Reason);
    }

    /// <summary>
    /// <b>GATE (AC-36, the marker differs too).</b> A missing code and a different evaluation marker: the answer is
    /// <c>replay-evaluation-model-changed</c>.
    /// <para><b>Red conditions (mutation).</b> "Refuse missing codes before comparing the marker": the reason is
    /// <c>replay-wage-type-code-missing</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task MissingCodeAndOtherMarker_IsRefusedForTheMarker()
    {
        var (_, manifestId) = await ProofWorld.RecordAsync(_fx, ProofSource.Projection, withHours: true);
        await RequireOneStoredCodeAsync(ProofSource.Projection, manifestId);
        await ProofWorld.DamageAsync(_fx, ProofSource.Projection, manifestId,
            "jsonb_set(d #- '{wageTypeCodes,0}', '{evaluationModel}', '\"monthly-norm-v0\"')");

        var refused = await Assert.ThrowsAsync<ReplayRefusedException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.Equal("replay-evaluation-model-changed", refused.Reason);
    }

    /// <summary>
    /// <b>GATE (AC-36, an entry no line needs).</b> A spare <c>OVERTIME_50</c> entry is ignored: the replay succeeds with the
    /// recorded lines.
    /// <para><b>Red conditions (mutation).</b> "Refuse entries no line needs": the replay throws.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task SpareEntry_IsIgnored()
    {
        var (employeeId, manifestId) = await ProofWorld.RecordAsync(_fx, ProofSource.Projection, withHours: true);
        await RequireOneStoredCodeAsync(ProofSource.Projection, manifestId);
        await ProofWorld.DamageAsync(_fx, ProofSource.Projection, manifestId,
            "jsonb_set(d, '{wageTypeCodes}', (d->'wageTypeCodes') || jsonb_build_object('segmentStart', '2026-06-01', 'timeType', 'OVERTIME_50', 'wageType', 'SLS_0210'))");

        var replay = await ReplayStubAsync(_fx, manifestId);

        Assert.True(replay.Success, replay.ErrorMessage);
        var record = await _fx.RequireRecordAsync(employeeId, new DateOnly(2026, 6, 1));
        Assert.Equal(Summary(record.CurrentLines), Summary(replay.ExportLines));
    }

    /// <summary>
    /// <b>GATE (C4, an unreadable date in the list).</b> On the event path an empty <c>segmentStart</c> text makes the whole proof
    /// unreadable: "manifest not found", before any engine call.
    /// <para><b>Red conditions (mutation).</b> "Type <c>segmentStart</c> as a string": the proof decodes and the replay is refused
    /// by name (or succeeds), so the exception type assertion fails.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task EmptyDateInTheList_OnTheEvent_IsNotFound_BeforeTheEngine()
    {
        var (employeeId, manifestId) = await ProofWorld.RecordAsync(_fx, ProofSource.Event, withHours: true);
        await ProofWorld.DamageAsync(_fx, ProofSource.Event, manifestId, "jsonb_set(d, '{wageTypeCodes,0,segmentStart}', '\"\"')");
        var calls = _fx.Engine.CallCountFor(employeeId);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.Contains("not found", refused.Message);
        Assert.Equal(calls, _fx.Engine.CallCountFor(employeeId));
    }

    /// <summary>
    /// <b>GATE (S152 ruling 8, an unreadable date in the list on the table row).</b> The row was found, so it is refused by name:
    /// <c>replay-manifest-without-frozen-inputs</c>, before any engine call.
    /// <para><b>Red conditions (mutation).</b> As for the event above: with <c>segmentStart</c> typed as a string and no check of
    /// it, the proof decodes and the replay ends in another refusal.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task EmptyDateInTheList_OnTheRow_IsRefusedByName_BeforeTheEngine()
    {
        var (employeeId, manifestId) = await ProofWorld.RecordAsync(_fx, ProofSource.Projection, withHours: true);
        await RequireOneStoredCodeAsync(ProofSource.Projection, manifestId);
        await ProofWorld.DamageAsync(_fx, ProofSource.Projection, manifestId, "jsonb_set(d, '{wageTypeCodes,0,segmentStart}', '\"\"')");
        var calls = _fx.Engine.CallCountFor(employeeId);

        var refused = await Assert.ThrowsAsync<ReplayRefusedException>(() => ReplayStubAsync(_fx, manifestId));

        Assert.Equal("replay-manifest-without-frozen-inputs", refused.Reason);
        Assert.Equal(calls, _fx.Engine.CallCountFor(employeeId));
    }

    private async Task RequireOneStoredCodeAsync(ProofSource source, Guid manifestId)
    {
        // Non-vacuity: the recorded proof holds exactly the one entry the damage removes or extends.
        var count = source == ProofSource.Projection
            ? await ProofWorld.CodeCountAsync(_fx, manifestId)
            : (int?)await ScalarAsync(_fx,
                "SELECT jsonb_array_length(data->'planInputs'->'wageTypeCodes') FROM events " +
                "WHERE event_type = 'SegmentManifestCreated' AND data->>'manifestId' = @id::text", ("id", manifestId));
        Assert.Equal(1, count);
    }
}

/// <summary>
/// S152 / TASK-15221-T (AC-37, AC-40, AC-21 the stored side) - the <b>GATE</b> facts that edit the mapping table, so each owns a
/// database. Docker-gated: <b>CI-pending</b>.
/// </summary>
[Trait("Category", "Docker")]
public sealed class StoredWageCodeGateMappingTests : IAsyncLifetime
{
    private static readonly DateOnly Jun = new(2026, 6, 1);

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
    /// <b>GATE (AC-37, rebuilt from events).</b> A recorded June; the projection is emptied and rebuilt from the events, and the
    /// mapping is then deleted: the replay shows <c>SLS_0110</c> on both segments.
    /// <para><b>Red conditions (mutation).</b> "Leave <c>wageTypeCodes</c> out of the event": the rebuilt proof has no codes and the
    /// replay is refused.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task RebuiltFromEvents_ReplaysTheSameCodes()
    {
        var p = await CutPersonAsync(_w, Jun);
        Ok(await _w.ExportAsync(p, Jun), "June, recorded");
        var manifestId = await NewestManifestAsync(_fx, p.EmployeeId);
        await PayrollOutboxDrain.DrainAsync(_fx.Db);
        await ExecAsync(_fx, "TRUNCATE TABLE segment_manifests");
        Assert.True(await SegmentManifestProjectionRebuilder.RebuildAsync(_fx.Db, NullLogger.Instance) >= 1);
        await DeleteMappingAsync(_fx, NormalHours, "OK26", Jun.AddDays(1));

        var replay = await ReplayRealAsync(_fx, manifestId);

        Assert.True(replay.Success, replay.ErrorMessage);
        Assert.Equal(
            new (DateOnly, string, string, decimal)[]
            {
                (Jun, NormalHours, "SLS_0110", 133.20m), (new DateOnly(2026, 6, 25), NormalHours, "SLS_0110", 29.60m),
            },
            Summary(replay.ExportLines));
    }

    /// <summary>
    /// <b>GATE (AC-40, stored equals exported).</b> The mapping changes while the calculation runs: the proof holds the one code the
    /// lines carry, <c>SLS_0110</c>, for the segment from 1 June.
    /// <para><b>Red conditions (mutation).</b> "Look the code up again when storing": the stored code is <c>SLS_0777</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task MappingChangedDuringACalculation_TheStoredCodeIsTheExportedOne()
    {
        var (person, _) = await MappingRace.RunAsync(_fx, _w);
        var manifestId = await NewestManifestAsync(_fx, person.EmployeeId);

        var stored = await ScalarAsync(_fx,
            "SELECT plan_inputs_jsonb->'wageTypeCodes' FROM segment_manifests WHERE manifest_id = @id", ("id", manifestId)) as string;

        Assert.NotNull(stored);
        using var doc = JsonDocument.Parse(stored!);
        var entry = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal("2026-06-01", entry.GetProperty("segmentStart").GetString());
        Assert.Equal(NormalHours, entry.GetProperty("timeType").GetString());
        Assert.Equal("SLS_0110", entry.GetProperty("wageType").GetString());
        Assert.All((await _w.RequireRecordAsync(person, Jun)).CurrentLines, l => Assert.Equal("SLS_0110", l.WageType));
    }
}

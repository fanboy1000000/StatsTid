using System.Net;
using StatsTid.Tests.Regression.TestSupport;
using static StatsTid.Tests.Regression.Payroll.WageCodeProofKit;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>Where a replay loads the proof from: the projection row, or (the row deleted) the published event.</summary>
public enum ProofSource { Projection, Event }

/// <summary>
/// S152 / TASK-15221-T - a recorded June on the stub-engine host (whose engine calls can be counted), and the damage of its stored
/// proof. The SQL fragment is a jsonb expression over <c>d</c>, the proof object (<c>planInputs</c> on the event).
/// </summary>
internal static class ProofWorld
{
    private static readonly DateOnly Jun = new(2026, 6, 1);

    internal static async Task<(string EmployeeId, Guid ManifestId)> RecordAsync(
        FlexLedgerHostFixture fx, ProofSource source, bool withHours)
    {
        var employeeId = $"EMP-S152-PROOF-{Guid.NewGuid():N}";
        await fx.SeedEmployeeAsync(employeeId);
        await fx.SeedApprovedMonthAsync(employeeId, Jun);
        if (withHours)
            await fx.SeedWeekdayHoursAsync(employeeId, Jun, new DateOnly(2026, 6, 30));
        var exported = await fx.CalculateAndExportMonthAsync(employeeId, Jun);
        Assert.True(exported.Status == HttpStatusCode.OK, $"export: {(int)exported.Status}: {exported.Json}");
        var manifestId = await NewestManifestAsync(fx, employeeId);

        if (source == ProofSource.Event)
        {
            await PayrollOutboxDrain.DrainAsync(fx.Db);
            Assert.Equal(1, await ExecAsync(fx, "DELETE FROM segment_manifests WHERE manifest_id = @id", ("id", manifestId)));
            var replay = await ReplayStubAsync(fx, manifestId);
            Assert.True(replay.Success, "set-up: the intact event replays: " + replay.ErrorMessage);
        }
        return (employeeId, manifestId);
    }

    internal static async Task DamageAsync(FlexLedgerHostFixture fx, ProofSource source, Guid manifestId, string expression)
    {
        var sql = source == ProofSource.Projection
            ? $"UPDATE segment_manifests SET plan_inputs_jsonb = (SELECT {expression} FROM (SELECT plan_inputs_jsonb AS d) x) " +
              "WHERE manifest_id = @id"
            : $"UPDATE events SET data = jsonb_set(data, '{{planInputs}}', (SELECT {expression} FROM (SELECT data->'planInputs' AS d) x)) " +
              "WHERE event_type = 'SegmentManifestCreated' AND data->>'manifestId' = @id::text";
        Assert.Equal(1, await ExecAsync(fx, sql, ("id", manifestId)));
    }

    /// <summary>The number of stored codes on the projection row, or null when the member is absent.</summary>
    internal static async Task<int?> CodeCountAsync(FlexLedgerHostFixture fx, Guid manifestId) =>
        await ScalarAsync(fx,
            "SELECT jsonb_array_length(plan_inputs_jsonb->'wageTypeCodes') FROM segment_manifests WHERE manifest_id = @id",
            ("id", manifestId)) is int n ? n : null;
}

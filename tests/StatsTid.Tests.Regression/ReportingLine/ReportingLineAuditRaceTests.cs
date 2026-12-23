using System.Net;
using System.Text.Json;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Tests.Regression.TestSupport;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;
using F = StatsTid.Tests.Regression.ReportingLine.ReportingLineAuditFixture;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S154 / TASK-15406 (QUAL-315) — the audit record of a reporting-line change is true and whole.
///
/// <para>
/// <b>Plain language.</b> Each line carries a version number that starts again at 1 when a line is removed and a
/// new one is assigned. So a reassignment that looked up the line, waited, and then only compared version numbers
/// can close a different line from the one it looked up, and write the old one into the audit trail. The first
/// test makes that happen. The other two check that a change whose audit row cannot be written does not happen.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ReportingLineAuditRaceTests : IClassFixture<ReportingLineAuditFixture>
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    private readonly F _f;

    public ReportingLineAuditRaceTests(F fixture) => _f = fixture;

    // ── The race ──

    /// <summary>
    /// Request A reassigns the line it knows as version 1. While it waits for the organisation's reporting lock,
    /// the lock's holder removes that line (L1) and assigns another (L2, also version 1), with the product's own
    /// repository calls, and commits. A may then succeed or be refused. If it succeeds, what it records as closed
    /// is L2; if it is refused, it records nothing and L2 stands.
    ///
    /// <para><b>Red conditions</b>: RED on <c>d3633173</c> (both routes), because the old line is read before the
    /// transaction and only its version is compared inside: A answers 200 and the closing row names L1, failing as
    /// "Assert.Equal() Failure: Strings differ / Expected: (L2's id) / Actual: (L1's id)".</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("PRIMARY")]
    [InlineData("ACTING")]
    public async Task AReassignmentOvertakenByANewLine_NeverRecordsTheLineItDidNotClose(string relationship)
    {
        var tag = relationship == "PRIMARY" ? "p" : "a";
        var org = "RLX_" + tag.ToUpperInvariant();
        string actor = $"rlx_{tag}_actor", emp = $"rlx_{tag}_emp", first = $"rlx_{tag}_m1",
            second = $"rlx_{tag}_m2", next = $"rlx_{tag}_m3";
        await _f.SeedAsync(F.ActorOrg, actor);
        await SeedIntoAsync(org, emp, first, second, next);
        await _f.SeedLineAsync(emp, first, relationship, org);
        var (oldId, _) = await ActiveLineAsync(emp, relationship);

        var db = new DbConnectionFactory(_f.ConnectionString);
        var repo = new ReportingLineRepository(db, new ManagerVikarRepository(db));
        var client = _f.Admin(actor, org);

        await using var holder = new NpgsqlConnection(_f.ConnectionString);
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await ReportingLineRepository.AcquireTreeLockAsync(holder, tx, org);

        var a = relationship == "PRIMARY"
            ? F.SendAsync(client, HttpMethod.Post, "/api/admin/reporting-lines",
                new { employeeId = emp, managerId = next, effectiveFrom = "2026-07-01" }, F.IfMatch(1))
            : F.SendAsync(client, HttpMethod.Post, $"/api/admin/reporting-lines/{emp}/acting",
                new { managerId = next, effectiveFrom = "2026-07-01" }, F.IfMatch(1));
        await WaitUntilWaitingForTreeLockAsync(org, a);

        await repo.RemoveAsync(holder, tx, 1, emp, relationship);
        var replacement = await repo.AssignAsync(holder, tx, null, new ReportingLineModel
        {
            ReportingLineId = Guid.Empty,
            EmployeeId = emp,
            ManagerId = second,
            OrganisationId = org,
            Relationship = relationship,
            EffectiveFrom = new DateOnly(2026, 2, 1),
            Source = "MANUAL",
            Version = 0,
            CreatedBy = "TEST",
        });
        Assert.Equal(1, replacement.Version);
        await tx.CommitAsync();

        var response = await a.WaitAsync(Limit);
        var newId = replacement.ReportingLineId.ToString();
        var rows = await F.AuditPageAsync(_f.GlobalAdmin("rlx_reader"), actor);
        var events = await QueuedEventsAsync($"reporting-line-{emp}");
        var active = await ActiveLineAsync(emp, relationship);

        if (response.IsSuccessStatusCode)
        {
            var closed = Assert.Single(rows, r => r.EventType == "ReportingLineSuperseded");
            Assert.Equal(newId, closed.Detail("reportingLineId"));
            Assert.Equal(second, closed.Detail("previousManagerId"));
            Assert.Equal(next, closed.Detail("newManagerId"));
            Assert.Equal(newId, closed.TargetResourceId);
            var assigned = Assert.Single(rows, r => r.EventType == "ReportingLineAssigned");
            Assert.Equal(next, assigned.Detail("managerId"));
            Assert.Equal(2, rows.Count);

            var closedEvent = Assert.Single(events, e => e.Type == "ReportingLineSuperseded");
            Assert.Contains(newId, closedEvent.Payload);
            Assert.DoesNotContain(oldId, closedEvent.Payload);
            Assert.Equal(next, active.ManagerId);
        }
        else
        {
            Assert.InRange((int)response.StatusCode, 400, 499);
            Assert.Empty(rows);
            Assert.Empty(events);
            Assert.Equal((newId, second), active);
        }

        // Neither the seeding nor the removal writes this table, so a row for L1 could only be A's.
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM reporting_line_audit WHERE reporting_line_id::text = @p", oldId));
    }

    // ── All or nothing ──

    /// <summary>
    /// The audit table refuses the row (a trigger, for this test's organisation only). The assignment then does
    /// not happen: no line, no queued event, no row.
    ///
    /// <para><b>Red conditions</b>: GUARD, green on <c>d3633173</c>. Goes red by MUTATION: write the audit row
    /// outside the change's transaction (commit the line and the event first, or insert on a connection of its own);
    /// the line and the event then survive the refusal.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task AuditRowRefused_TheAssignmentDoesNotHappen()
    {
        const string org = "RLG_AS", actor = "rlg_as_actor", emp = "rlg_as_emp", mgr = "rlg_as_mgr";
        await _f.SeedAsync(F.ActorOrg, actor);
        await SeedIntoAsync(org, emp, mgr);
        await RefuseAuditRowsForAsync(org);
        var client = _f.Admin(actor, org);

        var status = await TrySendAsync(() => F.SendAsync(client, HttpMethod.Post, "/api/admin/reporting-lines",
            new { employeeId = emp, managerId = mgr, effectiveFrom = "2026-06-01" }, F.FirstAssignment));

        Assert.Equal(0L, await CountAsync("SELECT COUNT(*) FROM reporting_lines WHERE employee_id = @p", emp));
        Assert.Empty(await QueuedEventsAsync($"reporting-line-{emp}"));
        Assert.Empty(await F.AuditPageAsync(_f.GlobalAdmin("rlg_reader"), actor));
        Assert.False(status is >= 200 and < 300, $"The assignment answered {status} although its row was refused.");
    }

    /// <summary>
    /// The same for the import: one person who would move and one who would get a first line. Neither happens.
    ///
    /// <para><b>Red conditions</b>: GUARD, green on <c>d3633173</c>; the same mutation as for the assignment, or
    /// each imported row committed on its own.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task AuditRowRefused_TheImportDoesNotHappen()
    {
        const string org = "RLG_IM", actor = "rlg_im_actor", old = "rlg_im_old", next = "rlg_im_new",
            moved = "rlg_im_moved", first = "rlg_im_first";
        await _f.SeedAsync(F.ActorOrg, actor);
        await SeedIntoAsync(org, old, next, moved, first);
        await _f.SeedLineAsync(moved, old, orgId: org);
        var before = await ActiveLineAsync(moved, "PRIMARY");
        await RefuseAuditRowsForAsync(org);
        var client = _f.GlobalAdmin(actor);

        var status = await TrySendAsync(() => F.SendAsync(
            client, HttpMethod.Post, "/api/admin/reporting-lines/import", new
            {
                organisationId = org,
                rows = new[] { moved, first }
                    .Select(e => new { employeeId = e, managerId = next, effectiveFrom = "2026-06-01" }),
            }));

        Assert.Equal(before, await ActiveLineAsync(moved, "PRIMARY"));
        Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM reporting_lines WHERE employee_id = @p", moved));
        Assert.Equal(0L, await CountAsync("SELECT COUNT(*) FROM reporting_lines WHERE employee_id = @p", first));
        foreach (var stream in new[] { $"reporting-line-{moved}", $"reporting-line-{first}", $"reporting-line-import-{org}" })
            Assert.Empty(await QueuedEventsAsync(stream));
        Assert.Empty(await F.AuditPageAsync(_f.GlobalAdmin("rlg_reader"), actor));
        Assert.False(status is >= 200 and < 300, $"The import answered {status} although its rows were refused.");
    }

    // ── Helpers ──

    private async Task SeedIntoAsync(string org, params string[] ids)
    {
        foreach (var id in ids)
            await RegressionSeed.SeedEmployeeAsync(_f.ConnectionString, id, org, "HK");
    }

    /// <summary>
    /// Returns once another database session is queued on the organisation's reporting lock. Only this test's
    /// request uses that organisation, and it reads the old line before it asks for the lock.
    /// </summary>
    private async Task WaitUntilWaitingForTreeLockAsync(string org, Task<HttpResponseMessage> request)
    {
        var deadline = DateTime.UtcNow + Limit;
        while (await CountAsync(
                   """
                   SELECT COUNT(*) FROM pg_locks
                   WHERE locktype = 'advisory' AND NOT granted
                     AND ((classid::bigint << 32) | objid::bigint) = hashtext('reporting-org-' || @p)::bigint
                   """, org) == 0)
        {
            if (request.IsCompleted)
                Assert.Fail($"The request ended ({(int)(await request).StatusCode}) without waiting for the lock.");
            Assert.True(DateTime.UtcNow < deadline, "The request did not reach the reporting lock within the limit.");
            await Task.Delay(50);
        }
    }

    private async Task<(string Id, string ManagerId)> ActiveLineAsync(string employeeId, string relationship)
    {
        await using var conn = new NpgsqlConnection(_f.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT reporting_line_id::text, manager_id FROM reporting_lines " +
            "WHERE employee_id = @e AND relationship = @r AND effective_to IS NULL", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("r", relationship);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"No active {relationship} line for {employeeId}.");
        return (reader.GetString(0), reader.GetString(1));
    }

    private async Task<IReadOnlyList<(string Type, string Payload)>> QueuedEventsAsync(string streamId)
    {
        await using var conn = new NpgsqlConnection(_f.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT event_type, event_payload::text FROM outbox_events WHERE stream_id = @s", conn);
        cmd.Parameters.AddWithValue("s", streamId);
        var events = new List<(string, string)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            events.Add((reader.GetString(0), reader.GetString(1)));
        return events;
    }

    private async Task<long> CountAsync(string sql, string parameter)
    {
        await using var conn = new NpgsqlConnection(_f.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // every caller passes a literal of this class
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("p", parameter);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task RefuseAuditRowsForAsync(string org)
    {
        // org is a constant of the test (letters and '_'); a trigger's WHEN takes no parameter.
        var name = "s154_refuse_" + org.ToLowerInvariant();
        await using var conn = new NpgsqlConnection(_f.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // built from the test's own constant organisation id
        await using var cmd = new NpgsqlCommand(
            $"CREATE FUNCTION {name}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 's154 injected fault'; END $$;" +
            $"CREATE TRIGGER {name} BEFORE INSERT ON audit_projection FOR EACH ROW WHEN (NEW.target_org_id = '{org}') EXECUTE FUNCTION {name}()",
            conn);
#pragma warning restore CA2100
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>The status, or null when the test host let the unhandled error through as an exception.</summary>
    private static async Task<int?> TrySendAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            using var response = await send();
            return (int)response.StatusCode;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

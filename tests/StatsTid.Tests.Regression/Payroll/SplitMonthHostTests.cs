using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;
using Testcontainers.PostgreSql;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S145 Stage B / TASK-14524 - HOST-LEVEL pins for the Payroll host once a split month is payable (R50: a new
/// file, because <c>PayrollHostRecalcBlockedTests</c> belongs to TASK-14522-T). Two facts: SP1 (the positive,
/// real-engine split month) and SP2 (an agreement change in the middle of a week, paid part by part). (RB3 and RB4, the raw
/// export routes, Q6 (a), went with the routes in S147 SEC-054.)
///
/// <para>
/// <b>The story, in plain language.</b> An employee whose weekly hours drop from 37 to 30 on Wednesday 16
/// September 2026 is now PAID for September: the host answers 200, exports exactly the overtime the owner's
/// per-working-day rule gives (2.67 at 50% and 4.53 at 100%, dated Sunday 20 September), and records a manifest
/// with the two parts. An agreement change in the middle of a week (HK to AC on Wednesday 16 September) is paid the same
/// way: two parts, each under its own agreement (SP2; S150 TASK-15070 retired the week check that refused it). (S147
/// SEC-054: the two raw export routes, which refused a two-part month under their own single-profile reason, are retired.)
/// </para>
///
/// <para>
/// <b>The factory (C-B9, R-58).</b> ONE <c>PayrollHostFactory(cs, new RuleRegistry().GetAll(), useRealRuleEngine:
/// true)</c> for the class. The shared stub answers payroll's delivery call with 404, which turns a COMMITTED
/// export into a 422 (<c>PayrollHostRecalcBlockedTests.cs:198-207</c>); the real-engine option answers it with 200
/// (<c>PayrollHostFactory.cs:61-82</c>), so a 200 here means "calculated and exported". SP1 needs the real engine;
/// it is harmless to IB3.
/// </para>
///
/// Docker-gated (Testcontainers Postgres + full init.sql): CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SplitMonthHostTests : IAsyncLifetime
{
    private const string ImageTag = "postgres:16-alpine";
    private const string OrgId = "STY_S145_SPLITHOST";
    private const decimal DayNorm = 7.4m;
    private const decimal DayNormAfter = 6.00m;

    private PostgreSqlContainer _container = null!;
    private DbConnectionFactory _db = null!;
    private PayrollHostFactory _factory = null!;
    private long _outboxSeq = 20000;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder(ImageTag)
            .WithDatabase("statstid_test")
            .WithUsername("statstid")
            .WithPassword("statstid_test")
            .Build();
        await _container.StartAsync();

        var cs = _container.GetConnectionString();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(cs);
        _db = new DbConnectionFactory(cs);
        await TestFixtures.SeedWageTypeMappingsAsync(_db);

        // C-B9: the LIVE rule set for the planner, the REAL engine for every rule call (delivery answers 200).
        _factory = new PayrollHostFactory(cs, new RuleRegistry().GetAll(), useRealRuleEngine: true);
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    // =====================================================================
    // SP1 - the positive, real-engine split month
    // =====================================================================

    /// <summary>
    /// SP1 (refinement :686-692). September 2026, HK, fraction 1.0 to 0.811 effective Wed 16 Sep, hours seeded in
    /// the projections (14-18 Sep at 8 h; every other weekday, 31 August included, at its per-day norm: 81.40 for
    /// the 11 weekdays 1-15 Sep and 66.00 for the 11 weekdays 16-30 Sep), August and September APPROVED.
    /// <c>POST /api/payroll/calculate-and-export</c> answers <b>200</b> and:
    /// <list type="bullet">
    /// <item>pays exactly OVERTIME_50 2.67 and OVERTIME_100 4.53, whose rule lines are dated Sunday 20 Sep, and the
    /// export record carries them under SLS_0210 2.67 and SLS_0220 4.53 (segment 2's codes; one agreement and
    /// position across the split, so the key does not differ) - the NORMAL_HOURS lines are there as usual (one
    /// per September weekday);</item>
    /// <item>records a manifest with two EMPLOYED segments and the boundary cause EmployeeProfileChange;</item>
    /// <item>reports the merged NORM_CHECK_37H row with NormHoursTotal 147.40 (81.40 + 66.00).</item>
    /// </list>
    /// (The flex figure +7.20 is WS1's, read through the recorder: the host result exposes no flex balance.)
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: no weekly overtime line, so no overtime export). Docker-gated,
    /// CI-pending. The rest is unchanged and already monthly: one export record (the NORMAL_HOURS lines), the 22 September
    /// NORMAL_HOURS dates, norm 147.40 (11 x 7.40 + 11 x 6.00), the manifest. The month's flex is +7.20 (worked 154.60 - norm
    /// 147.40; WS1 reads it through the recorder). Renamed from
    /// CalculateAndExport_September_FractionChangeWed16Sep_PaysSplitWeek267And453_Dated20Sep_RealEngine.
    /// </para>
    ///
    /// Red conditions (Docker-gated, CI-verified): MB-7 (the evaluated-set filter disabled) lets the
    /// AlignedWindow rules reach the planner, which refuses the split month: the route answers 422 instead of 200.
    /// MB-3 and MB-8 at Unit level: MB-3 (the timeline covers only the first part) changes the lines and the norm
    /// total; MB-8 (the merge is given the per-segment rows again) fails the three timeline rules' merged rows
    /// (<c>SplitMonthPcsTests.TwoEmployedSegments_TimelineAwareRules_MergedRowIsTheTimelineRow</c>).
    /// </summary>
    [Fact]
    public async Task CalculateAndExport_September_FractionChangeWed16Sep_PaysNoOvertime_RealEngine()
    {
        const string employeeId = "EMP-S145-SP1";
        await SeedEmployeeAsync(employeeId, "HK", "OK26");
        await SupersedeProfileAsync(employeeId, fraction: 0.811m, effectiveFrom: Sep16);
        await SeedApprovalAsync(employeeId, "HK", "OK26", Aug01, Aug31);
        await SeedApprovalAsync(employeeId, "HK", "OK26", Sep01, Sep30);
        await SeedWeekdaysAsync(employeeId, "HK", Aug31, Sep30, d =>
            d >= Sep14 && d <= Sep18 ? 8.0m
            : d < Sep16 ? DayNorm
            : DayNormAfter);

        var response = await PostAsGlobalAdminAsync("/api/payroll/calculate-and-export",
            CalculateBody(employeeId, "HK", "OK26", Sep01, Sep30));
        var json = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"expected 200, got {(int)response.StatusCode}: {json}");
        var result = JsonSerializer.Deserialize<PeriodCalculationResult>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var overtime = result.RuleResults
            .SelectMany(r => r.LineItems)
            .Where(li => li.TimeType is "OVERTIME_50" or "OVERTIME_100" or "MERARBEJDE")
            .OrderBy(li => li.TimeType, StringComparer.Ordinal)
            .Select(li => (li.TimeType, li.Hours, li.Date))
            .ToList();
        var normalDates = result.RuleResults.SelectMany(r => r.LineItems)
            .Where(li => li.TimeType == "NORMAL_HOURS").Select(li => li.Date).OrderBy(d => d).ToList();
        var norm = result.RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H");

        var exportRecords = await CountExportRecordsAsync(employeeId, 2026, 9);
        IReadOnlyList<PayrollExportLine> exported = exportRecords == 1
            ? await ReadExportedLinesAsync(employeeId, 2026, 9)
            : Array.Empty<PayrollExportLine>();
        var exportedOvertime = exported
            .Where(l => l.SourceTimeType is "OVERTIME_50" or "OVERTIME_100")
            .OrderBy(l => l.WageType, StringComparer.Ordinal)
            .Select(l => (l.WageType, l.Hours))
            .ToList();

        var manifest = await ReadManifestAsync(employeeId);

        Assert.Multiple(
            () => Assert.Empty(overtime), // S150 TASK-15030-T: re-pinned (was OVERTIME_50 2.67 + OVERTIME_100 4.53 dated 20 September)
            () => Assert.Equal(1, exportRecords),
            () => Assert.Empty(exportedOvertime), // S150 TASK-15030-T: re-pinned (was SLS_0210 2.67 + SLS_0220 4.53)
            () => Assert.Equal(Weekdays(Sep01, Sep30).ToList(), normalDates),
            () => Assert.Equal(147.40m, norm.NormHoursTotal),
            () => Assert.True(norm.Success, norm.ErrorMessage),
            // The manifest: two EMPLOYED segments (an EMPLOYED segment carries no employmentStatus member) and the
            // profile-change boundary.
            () => Assert.Equal(2, manifest.Segments.Count),
            () => Assert.All(manifest.Segments, s => Assert.False(s.TryGetProperty("employmentStatus", out _))),
            () => Assert.Contains("EmployeeProfileChange", manifest.BoundaryCauseSummary));
    }

    // =====================================================================
    // SP2 - an agreement change in the middle of a week is paid part by part: HK -> AC on Wednesday 16 September
    // =====================================================================

    /// <summary>
    /// SP2 (kind F; S150 TASK-15070: replaces <c>Recalculate_AgreementChangeWed18Mar_Returns422_AgreementChangeMidWeek_LinesUnchanged</c>,
    /// which pinned the retired refusal). September 2026, HK, the agreement changing to AC effective <b>Wednesday 16 September</b>
    /// (the middle of a Monday-Sunday week), a recorded 7.40 h on every weekday, September APPROVED.
    /// <c>POST /api/payroll/calculate-and-export</c> answers <b>200</b> and, by hand (September 2026 has 22 weekdays, 11 on 1-15
    /// September and 11 on 16-30 September, no public holiday):
    /// <list type="bullet">
    /// <item>exports ONE record whose NORMAL_HOURS lines form two parts, each its own period range: 1-15 September (11 lines,
    /// 81.40 h) and 16-30 September (11 lines, 81.40 h);</item>
    /// <item>records a manifest with two EMPLOYED segments and the cause <c>AgreementCodeChange</c>, whose frozen pieces are 1-15
    /// September under HK and 16-30 September under AC, none before 1 September;</item>
    /// <item>reports the norm row 162.80 (22 x 7.40).</item>
    /// </list>
    ///
    /// <para>
    /// <b>Red conditions</b> (Docker-gated, CI-pending). On <c>0bd46dfa</c> the week-based agreement check answered <b>422</b>
    /// for a change on a Wednesday, so the status assertion fails and nothing is written. A
    /// payroll that paid the month under one agreement would freeze one piece, one part and one manifest segment.
    /// </para>
    /// </summary>
    [Fact]
    public async Task CalculateAndExport_September_AgreementChangeWed16Sep_PaysEachPartUnderItsOwnAgreement_RealEngine()
    {
        const string employeeId = "EMP-S150-SP2";
        Assert.Equal(DayOfWeek.Wednesday, Sep16.DayOfWeek);
        await SeedEmployeeAsync(employeeId, "HK", "OK26");
        await SupersedeAgreementCodeAsync(employeeId, "AC", Sep16);
        await SeedApprovalAsync(employeeId, "HK", "OK26", Sep01, Sep30);
        await SeedWeekdaysAsync(employeeId, "HK", Sep01, Sep30, _ => DayNorm);

        var response = await PostAsGlobalAdminAsync("/api/payroll/calculate-and-export",
            CalculateBody(employeeId, "HK", "OK26", Sep01, Sep30));
        var json = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"expected 200, got {(int)response.StatusCode}: {json}");
        var result = JsonSerializer.Deserialize<PeriodCalculationResult>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var norm = result.RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H");

        Assert.Equal(1, await CountExportRecordsAsync(employeeId, 2026, 9));
        var parts = (await ReadExportedLinesAsync(employeeId, 2026, 9))
            .Where(l => l.SourceTimeType == "NORMAL_HOURS")
            .GroupBy(l => (l.PeriodStart, l.PeriodEnd))
            .OrderBy(g => g.Key.PeriodStart)
            .Select(g => (g.Key.PeriodStart, g.Key.PeriodEnd, Lines: g.Count(), Hours: g.Sum(l => l.Hours)))
            .ToList();
        var manifest = await ReadManifestAsync(employeeId);

        Assert.Multiple(
            () => Assert.Equal(
                new[] { (Sep01, Sep15, 11, 81.40m), (Sep16, Sep30, 11, 81.40m) },
                parts),
            () => Assert.Equal(162.80m, norm.NormHoursTotal),
            () => Assert.Equal(2, manifest.Segments.Count),
            () => Assert.Contains("AgreementCodeChange", manifest.BoundaryCauseSummary),
            () => Assert.Equal(
                new[] { (Sep01, Sep15, "HK"), (Sep16, Sep30, "AC") },
                manifest.Pieces));
    }

    // =====================================================================
    // (RB3 / RB4, the raw export routes, were retired with the routes in S147 SEC-054.)
    // =====================================================================

    // =====================================================================
    // Dates
    // =====================================================================

    private static readonly DateOnly Aug01 = new(2026, 8, 1);
    private static readonly DateOnly Aug31 = new(2026, 8, 31);
    private static readonly DateOnly Sep01 = new(2026, 9, 1);
    private static readonly DateOnly Sep14 = new(2026, 9, 14);
    private static readonly DateOnly Sep15 = new(2026, 9, 15);
    private static readonly DateOnly Sep16 = new(2026, 9, 16);
    private static readonly DateOnly Sep18 = new(2026, 9, 18);
    private static readonly DateOnly Sep20 = new(2026, 9, 20);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);

    private static IEnumerable<DateOnly> Weekdays(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            yield return d;
        }
    }

    // =====================================================================
    // HTTP
    // =====================================================================

    private async Task<HttpResponseMessage> PostAsGlobalAdminAsync(string path, object body)
    {
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body, body.GetType()),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MintGlobalAdminToken());
        return await client.SendAsync(request);
    }

    private static string MintGlobalAdminToken()
    {
        var tokenService = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = PayrollHostFactory.DevSigningKey,
            ExpirationMinutes = 60,
        });
        // GLOBAL scope: the resource guard admits a GLOBAL-scoped actor for any employee. The host forwards this
        // token to the Rule Engine, which validates it against the same dev key.
        return tokenService.GenerateToken(
            employeeId: "ROOT-S145",
            name: "ROOT-S145",
            role: StatsTidRoles.GlobalAdmin,
            agreementCode: "AC",
            orgId: null,
            scopes: new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") });
    }

    private static EmploymentProfile Profile(string employeeId, string agreementCode, string okVersion) => new()
    {
        EmployeeId = employeeId,
        AgreementCode = agreementCode,
        OkVersion = okVersion,
        EmploymentCategory = "Standard",
        PartTimeFraction = 1.0m,
        OrgId = OrgId,
    };

    /// <summary>A calculating-route body with NO hours (R14): empty lists are accepted, non-empty ones answer 400.</summary>
    private static object CalculateBody(
        string employeeId, string agreementCode, string okVersion, DateOnly periodStart, DateOnly periodEnd) => new
    {
        profile = Profile(employeeId, agreementCode, okVersion),
        entries = Array.Empty<TimeEntry>(),
        absences = Array.Empty<AbsenceEntry>(),
        periodStart,
        periodEnd,
        // S146 R-14: no opening balance in the body — it comes from the recorded ledger; any value is now a 400.
    };

    // =====================================================================
    // Seeding
    // =====================================================================

    /// <summary>users + employee_profiles + user_agreement_codes (history-covering '0001-01-01' rows) + the
    /// organization. Employment dates NULL: employed throughout.</summary>
    private async Task SeedEmployeeAsync(string employeeId, string agreementCode, string okVersion)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await RegressionSeed.SeedEmployeeAsync(
            conn, employeeId, OrgId, agreementCode, okVersion, partTimeFraction: 1.0m);
    }

    /// <summary>Closes the live profile row at <paramref name="effectiveFrom"/> (end-exclusive) and inserts the
    /// successor with the new fraction.</summary>
    private async Task SupersedeProfileAsync(string employeeId, decimal fraction, DateOnly effectiveFrom)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var close = new NpgsqlCommand(
            "UPDATE employee_profiles SET effective_to = @from WHERE employee_id = @id AND effective_to IS NULL", conn, tx))
        {
            close.Parameters.AddWithValue("id", employeeId);
            close.Parameters.AddWithValue("from", effectiveFrom);
            Assert.Equal(1, await close.ExecuteNonQueryAsync());
        }
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO employee_profiles (
                profile_id, employee_id, part_time_fraction, position,
                effective_from, effective_to, version, employment_category)
            VALUES (gen_random_uuid(), @id, @fraction, NULL, @from, NULL, 1,
                    (SELECT u.employment_category FROM users u WHERE u.user_id = @id))
            """, conn, tx))
        {
            insert.Parameters.AddWithValue("id", employeeId);
            insert.Parameters.AddWithValue("fraction", fraction);
            insert.Parameters.AddWithValue("from", effectiveFrom);
            Assert.Equal(1, await insert.ExecuteNonQueryAsync());
        }
        await tx.CommitAsync();
    }

    /// <summary>Closes the live agreement-code row at <paramref name="effectiveFrom"/> (end-exclusive) and
    /// inserts the successor.</summary>
    private async Task SupersedeAgreementCodeAsync(string employeeId, string newAgreementCode, DateOnly effectiveFrom)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var close = new NpgsqlCommand(
            "UPDATE user_agreement_codes SET effective_to = @from WHERE user_id = @id AND effective_to IS NULL", conn, tx))
        {
            close.Parameters.AddWithValue("id", employeeId);
            close.Parameters.AddWithValue("from", effectiveFrom);
            Assert.Equal(1, await close.ExecuteNonQueryAsync());
        }
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @id, @code, @from, NULL, 2)
            """, conn, tx))
        {
            insert.Parameters.AddWithValue("id", employeeId);
            insert.Parameters.AddWithValue("code", newAgreementCode);
            insert.Parameters.AddWithValue("from", effectiveFrom);
            Assert.Equal(1, await insert.ExecuteNonQueryAsync());
        }
        await tx.CommitAsync();
    }

    /// <summary>An APPROVED monthly approval row for any month: the month's own approval (the
    /// <c>/calculate-and-export</c> guard; no calculation asks for the previous month's approval any more).</summary>
    private async Task SeedApprovalAsync(
        string employeeId, string agreementCode, string okVersion, DateOnly periodStart, DateOnly periodEnd)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO approval_periods (
                period_id, employee_id, org_id, period_start, period_end, period_type, status,
                submitted_at, submitted_by, approved_by, approved_at, agreement_code, ok_version)
            VALUES (
                gen_random_uuid(), @emp, @org, @start, @end, 'MONTHLY', 'APPROVED',
                NOW(), @emp, 'ROOT-S145', NOW(), @agreement, @ok)
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("org", OrgId);
        cmd.Parameters.AddWithValue("start", periodStart);
        cmd.Parameters.AddWithValue("end", periodEnd);
        cmd.Parameters.AddWithValue("agreement", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    /// <summary>One RAW time-entry projection row per WEEKDAY in [from, to] (a current TIME_POST row).</summary>
    private async Task SeedWeekdaysAsync(
        string employeeId, string agreementCode, DateOnly from, DateOnly to, Func<DateOnly, decimal> hoursFor)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        foreach (var date in Weekdays(from, to))
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO time_entries_projection
                    (event_id, employee_id, date, hours, agreement_code, ok_version,
                     voluntary_unsocial_hours, occurred_at, outbox_id)
                VALUES
                    (gen_random_uuid(), @emp, @date, @hours, @agreement, 'OK26', FALSE, NOW(), @outbox)
                """, conn);
            cmd.Parameters.AddWithValue("emp", employeeId);
            cmd.Parameters.AddWithValue("date", date);
            cmd.Parameters.AddWithValue("hours", hoursFor(date));
            cmd.Parameters.AddWithValue("agreement", agreementCode);
            cmd.Parameters.AddWithValue("outbox", _outboxSeq++);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
    }

    // =====================================================================
    // Reads
    // =====================================================================

    private async Task<int> CountExportRecordsAsync(string employeeId, int year, int month)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM payroll_export_records WHERE employee_id = @e AND year = @y AND month = @m", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<string> ReadCurrentEffectiveLinesAsync(string employeeId, int year, int month)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT current_effective_lines::text FROM payroll_export_records WHERE employee_id = @e AND year = @y AND month = @m", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("m", month);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "no payroll_export_records row");
        return reader.GetString(0);
    }

    /// <summary>The export record's current effective lines, through the production manifest deserializer.</summary>
    private async Task<IReadOnlyList<PayrollExportLine>> ReadExportedLinesAsync(string employeeId, int year, int month) =>
        PayrollExportManifest.Deserialize(await ReadCurrentEffectiveLinesAsync(employeeId, year, month));

    private sealed record PersistedManifest(
        IReadOnlyList<JsonElement> Segments, IReadOnlyList<string> BoundaryCauseSummary,
        IReadOnlyList<(DateOnly From, DateOnly To, string AgreementCode)> Pieces);

    /// <summary>The employee's ONE persisted manifest (the projection row).</summary>
    private async Task<PersistedManifest> ReadManifestAsync(string employeeId)
    {
        await using var conn = _db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT segments_jsonb::text, boundary_cause_summary, plan_inputs_jsonb::text FROM segment_manifests WHERE employee_id = @e", conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"no segment_manifests row for {employeeId}");

        using var doc = JsonDocument.Parse(reader.GetString(0));
        var segments = doc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
        var summary = ((string[])reader.GetValue(1)).ToList();
        using var inputs = JsonDocument.Parse(reader.GetString(2));
        var pieces = inputs.RootElement.GetProperty("pieces").EnumerateArray()
            .Select(p => (
                DateOnly.Parse(p.GetProperty("from").GetString()!, CultureInfo.InvariantCulture),
                DateOnly.Parse(p.GetProperty("to").GetString()!, CultureInfo.InvariantCulture),
                p.GetProperty("agreementCode").GetString()!))
            .ToList();
        Assert.False(await reader.ReadAsync(), "more than one manifest row for the employee");
        return new PersistedManifest(segments, summary, pieces);
    }
}

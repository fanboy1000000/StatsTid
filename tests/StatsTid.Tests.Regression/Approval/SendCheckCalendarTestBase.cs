using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.TestSupport;
using System.Text.Json;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// The world the send check's calendar and coverage facts share (<see cref="SendCheckCalendarTests"/>, S150 TASK-15023-T, and
/// <see cref="SendCheckClosureDayTests"/>, S150 TASK-15051-T): the dates, the case-unique organisation and employee seeds, the
/// customary day by SQL, the month covered by absences and the two answers (sent, or the coverage 422 with its counts). The members
/// moved here unchanged from <see cref="SendCheckCalendarTests"/> (S150 R-D68), so a second class can use them; the only addition is the
/// optional <c>partTimeFraction</c> of <see cref="SeedOrgAndEmployeeAsync"/> (default 1.000, the earlier behaviour). Docker-gated:
/// <b>CI-pending</b>.
/// </summary>
public abstract class SendCheckCalendarTestBase : SendCommandMatrixTestBase
{
    protected SendCheckCalendarTestBase(SendCommandMatrixFixture fx) : base(fx) { }

    protected static readonly DateOnly Jun5 = new(2026, 6, 5);     // Friday
    protected static readonly DateOnly Jun10 = new(2026, 6, 10);   // Wednesday
    protected static readonly DateOnly Jun12 = new(2026, 6, 12);   // Friday
    protected static readonly DateOnly Jun15 = new(2026, 6, 15);   // Monday
    protected static readonly DateOnly Dec24 = new(2026, 12, 24);  // Thursday
    protected static readonly DateOnly Dec25 = new(2026, 12, 25);  // Friday, Juledag

    /// <summary>Case-unique organisation (id <c>o_&lt;employee&gt;</c>) and an HK employee in it; the profile and the
    /// agreement-code record start at <paramref name="profileFrom"/> (the beginning of time by default).</summary>
    protected async Task<string> SeedOrgAndEmployeeAsync(string emp, string? parentId = null, DateOnly? profileFrom = null, decimal partTimeFraction = 1.000m)
    {
        var org = "o_" + emp;
        await SeedOrgAsync(org, parentId);
        await RegressionSeed.SeedEmployeeAsync(
            Fx.ConnectionString, emp, org, "HK", "OK24", partTimeFraction: partTimeFraction, effectiveFrom: profileFrom, ensureOrg: false);
        return org;
    }

    protected Task SeedOrgAsync(string orgId, string? parentId = null, string type = "ORGANISATION") => ExecAsync(
        """
        INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
        VALUES (@org, @org, @type, @parent, @path, 'HK', 'OK24')
        ON CONFLICT (org_id) DO NOTHING
        """,
        ("org", orgId), ("type", type), ("parent", (object?)parentId ?? DBNull.Value),
        ("path", parentId is null ? $"/{orgId}/" : $"/{parentId}/{orgId}/"));

    /// <summary>An employee who is in <paramref name="orgA"/> until Sunday 14 June 2026 and in <paramref name="orgB"/>
    /// from Monday 15 June (A's dated row ends at 15 June, end-exclusive; the live cache is B).</summary>
    protected async Task<(string OrgA, string OrgB)> SeedTransferAsync(string emp, string orgA, string orgB)
    {
        await SeedOrgAsync(orgA);
        await SeedOrgAsync(orgB);
        await RegressionSeed.SeedEmployeeAsync(Fx.ConnectionString, emp, orgA, "HK", "OK24", ensureOrg: false);
        await ExecAsync("UPDATE user_organisations SET effective_to = @t WHERE user_id = @e AND effective_to IS NULL",
            ("t", Jun15), ("e", emp));
        await ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, @org, @t, NULL, 1)
            """, ("e", emp), ("org", orgB), ("t", Jun15));
        await ExecAsync("UPDATE users SET primary_org_id = @org WHERE user_id = @e", ("org", orgB), ("e", emp));
        return (orgA, orgB);
    }

    /// <summary>An HK employee whose agreement becomes AC on Monday 15 June 2026 (the HK record ends at 15 June,
    /// end-exclusive; an AC record starts there; the live cache is AC). One organisation throughout. Returns it.</summary>
    protected async Task<string> SeedAgreementChangeAsync(string emp)
    {
        var org = await SeedOrgAndEmployeeAsync(emp);
        await ExecAsync("UPDATE user_agreement_codes SET effective_to = @t WHERE user_id = @e AND effective_to IS NULL",
            ("t", Jun15), ("e", emp));
        await ExecAsync(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, 'AC', @t, NULL, 1)
            """, ("e", emp), ("t", Jun15));
        await ExecAsync("UPDATE users SET agreement_code = 'AC' WHERE user_id = @e", ("e", emp));
        return org;
    }

    /// <summary>A customary day on one date (default: whole day, paid, given to everyone, every agreement, active),
    /// valid from 1 January 2026, written by SQL as <c>CustomaryDayWriteTestBase.SeedCustomAsync</c> does.</summary>
    protected Task SeedCustomAsync(
        string orgId, DateOnly? date, string kind = "PAID_DAY_OFF", string part = "WHOLE_DAY",
        string? paidMode = "GIVEN_TO_ALL", string status = "ACTIVE", string? agreementCode = null,
        TimeOnly? fromTime = null, decimal? hours = null, (int Month, int Day)? recurring = null,
        DateOnly? validTo = null) => ExecAsync(
        """
        INSERT INTO customary_days (custom_id, org_id, agreement_code, single_date, recurring_month, recurring_day,
                                    kind, part, part_from_time, part_hours, paid_mode, status, valid_from, valid_to, created_by)
        VALUES (gen_random_uuid(), @org, @agr, @sd, @rm, @rd, @kind, @part, @pft, @ph, @pm, @st, DATE '2026-01-01', @vt, 'S150-TEST')
        """,
        ("org", orgId), ("agr", (object?)agreementCode ?? DBNull.Value), ("sd", (object?)date ?? DBNull.Value),
        ("rm", recurring is { } r ? (object)(short)r.Month : DBNull.Value),
        ("rd", recurring is { } r2 ? (object)(short)r2.Day : DBNull.Value),
        ("vt", (object?)validTo ?? DBNull.Value), ("kind", kind), ("part", part),
        ("pft", (object?)fromTime ?? DBNull.Value), ("ph", (object?)hours ?? DBNull.Value),
        ("pm", (object?)paidMode ?? DBNull.Value), ("st", status));

    /// <summary>A full-day absence on every weekday of the month except <paramref name="gaps"/>; weekends are skipped
    /// (a zero-norm day is rejected by the product and skipped by revaluation, S138 / QUAL-153). Holidays are not
    /// skipped: an absence on a holiday changes no verdict, so no case depends on the calendar to build its month.</summary>
    protected async Task CoverMonthExceptAsync(string emp, int year, int month, params DateOnly[] gaps)
    {
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || gaps.Contains(d))
                continue;
            await InsertAbsenceAsync(emp, d, "VACATION", 7.4m);
        }
    }

    protected Task ExecAsync(string sql, params (string Name, object Value)[] ps) =>
        S120ContractAssert.ExecAsync(Fx.ConnectionString, sql, ps);

    protected async Task AssertSentAsync(string emp, string org, int year, int month)
    {
        using var client = EmployeeClient(emp, org);
        await AssertOkEmployeeApprovedAsync(await PostSendAsync(client, emp, year, month));
    }

    /// <summary>The coverage 422 (<c>kind:"coverage"</c>), with <c>missingDays</c> exactly <paramref name="missing"/>,
    /// <c>totalWorkdays</c> <paramref name="total"/> and <c>coveredDays</c> total minus the missing ones.</summary>
    protected async Task AssertCoverage422CountsAsync(string emp, string org, int year, int month, int total, string[] missing)
    {
        using var client = EmployeeClient(emp, org);
        var rsp = await PostSendAsync(client, emp, year, month);
        await AssertCoverage422Async(rsp);
        var root = JsonDocument.Parse(await rsp.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(missing, root.GetProperty("missingDays").EnumerateArray().Select(e => e.GetString()).ToArray());
        Assert.Equal(total, root.GetProperty("totalWorkdays").GetInt32());
        Assert.Equal(total - missing.Length, root.GetProperty("coveredDays").GetInt32());
    }
}

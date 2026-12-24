using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Infrastructure;

/// <summary>
/// S148 T14b FU-T (5a ruling T12) - the screens' set-based reader of the dated employment record (<see cref="DatedRecordTimeline"/>)
/// answers every day exactly as the per-day resolver the rest of the system uses (<see cref="EmploymentProfileResolver"/>).
///
/// <para>
/// <b>In plain language.</b> Teamoversigt, the balance and compliance read an employee's record for a whole month in three queries
/// (<c>DatedRecordTimeline</c>) instead of asking the resolver once per day. It is a second reader of the same rule (QUAL-registered,
/// M), so this fact keeps the two from drifting: over one employee's March 2026 it compares the two for every day from Friday 27
/// February to Thursday 2 April. All three dated tables change value within the month, by rows that follow one another or leave a
/// gap: two rows covering one day cannot be stored (the no-overlap rules in <c>init.sql</c>, QUAL-263), so this fact does not say
/// which row a reader takes in that case. The record has each of the three gap kinds: no profile (before 1 March and from 26
/// March), a profile without its organisation row (5-7 March), and a profile without its agreement-code row (16-17 March).
/// </para>
///
/// <para>
/// <b>The mapping of outcomes.</b> The resolver answers a profile, <c>null</c> or throws <see cref="EmployeeProfileNotFoundException"/>;
/// <see cref="DatedRecordTimeline.On"/> answers a record or a null record with the missing table named. A profile equals a record when
/// the agreement code, position, organisation and part-time fraction are equal (the fraction since S150 TASK-15050: the record carries
/// it for the screens' month figure, each day at its own fraction, W2d-3); resolver <c>null</c> (no profile row covers the day) corresponds to a null
/// record naming <c>employment_profile</c>; the resolver's exception (a profile covers, the organisation or the agreement-code row does
/// not) corresponds to a null record naming <c>organisation</c> or <c>agreement_code</c>.
/// The profile rows POS-C (0.500) and POS-D (0.750) differ from the rest in position and fraction, so a reader that took the
/// agreement and position from the right row but the fraction from another fails. Docker-gated, so CI is the verifier.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class DatedRecordTimelineParityTests : DatedConfigDockerFixture
{
    private const string Employee = "t12_e1";
    private const string OrgA = "T12ORGA";
    private const string OrgB = "T12ORGB";
    private const string OrgC = "T12ORGC";

    /// <summary>
    /// <b>Kind N (CI).</b> T12. For each day from 2026-02-27 to 2026-04-02, <c>DatedRecordTimeline.On</c> equals the resolver's outcome
    /// under the mapping above; and the fixture really holds what it claims (explicit expectations, derived from the row dates, not
    /// read back): 3 March reads (HK, POS-A, T12ORGA); 10 March reads (PROSA, POS-B, T12ORGB); 12 March reads (HK, POS-C, T12ORGB);
    /// 20 and 21 March read (AC, POS-B, T12ORGC); 22, 23 and 25 March read (AC, POS-D, T12ORGB); 6 March misses the organisation,
    /// 16 March the agreement code, 27 February and 26 March the profile.
    ///
    /// <para>
    /// <b>Red conditions</b> (Docker-gated; CI-pending). Any day on which the two readers differ appears in the mismatch list and fails
    /// the first assertion, for example a reader that ignored an end date or treated it as included (the three gap kinds), left out a
    /// row's first day, took the fraction from another row than the agreement and position, or answered a record where the
    /// organisation or the agreement-code row is missing; the explicit-expectation assertions fail if the fixture ever stops
    /// containing one of the changes of value or one of the gap kinds. Which of two rows covering one day a reader takes is not a
    /// red condition: the database stores no such pair (QUAL-263).
    /// </para>
    /// </summary>
    [Fact]
    public async Task EveryDay_OnEqualsTheResolver_ChangingRowsAndThreeGapKinds()
    {
        await SeedRecordAsync();
        var resolver = new EmploymentProfileResolver(Db, new UserAgreementCodeRepository(Db));
        var from = new DateOnly(2026, 2, 27);
        var to = new DateOnly(2026, 4, 2);

        DatedRecordTimeline timeline;
        await using (var conn = Db.Create())
        {
            await conn.OpenAsync();
            timeline = await DatedRecordTimeline.ReadAsync(conn, new[] { Employee }, from, to);
        }

        var mismatches = new List<string>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var (record, missing) = timeline.On(Employee, day);

            DatedRecord? resolvedRecord = null;
            var resolverGap = false;
            var resolverNull = false;
            try
            {
                var profile = await resolver.GetByEmployeeIdAtAsync(Employee, day);
                if (profile is null)
                    resolverNull = true;
                else
                    resolvedRecord = new DatedRecord(profile.AgreementCode, profile.Position, profile.OrgId!, profile.PartTimeFraction); // S150 R-D64: the record carries its fraction
            }
            catch (EmployeeProfileNotFoundException)
            {
                resolverGap = true;
            }

            var agree = resolvedRecord is not null
                ? record == resolvedRecord && missing is null
                : resolverNull
                    ? record is null && missing == "employment_profile"
                    : resolverGap && record is null && missing is "organisation" or "agreement_code";
            if (!agree)
                mismatches.Add($"{day:yyyy-MM-dd}: On={record?.ToString() ?? "null"}/{missing}; resolver={resolvedRecord?.ToString() ?? (resolverNull ? "null" : "gap")}");
        }

        Assert.True(mismatches.Count == 0, "Days on which the two readers differ:\n" + string.Join("\n", mismatches));

        // S150 R-D64: each expected record carries its profile row's fraction (POS-A and POS-B 1.000, POS-C 0.500, POS-D 0.750).
        Assert.Equal((new DatedRecord("HK", "POS-A", OrgA, 1.000m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 3)));
        Assert.Equal((new DatedRecord("PROSA", "POS-B", OrgB, 1.000m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 10)));
        Assert.Equal((new DatedRecord("HK", "POS-C", OrgB, 0.500m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 12)));
        Assert.Equal((new DatedRecord("AC", "POS-B", OrgC, 1.000m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 20)));
        Assert.Equal((new DatedRecord("AC", "POS-B", OrgC, 1.000m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 21)));
        Assert.Equal((new DatedRecord("AC", "POS-D", OrgB, 0.750m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 22)));
        Assert.Equal((new DatedRecord("AC", "POS-D", OrgB, 0.750m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 23)));
        Assert.Equal((new DatedRecord("AC", "POS-D", OrgB, 0.750m), (string?)null), timeline.On(Employee, new DateOnly(2026, 3, 25)));
        Assert.Equal(((DatedRecord?)null, (string?)"organisation"), timeline.On(Employee, new DateOnly(2026, 3, 6)));
        Assert.Equal(((DatedRecord?)null, (string?)"agreement_code"), timeline.On(Employee, new DateOnly(2026, 3, 16)));
        Assert.Equal(((DatedRecord?)null, (string?)"employment_profile"), timeline.On(Employee, new DateOnly(2026, 2, 27)));
        Assert.Equal(((DatedRecord?)null, (string?)"employment_profile"), timeline.On(Employee, new DateOnly(2026, 3, 26)));
    }

    /// <summary>The employee with the changes of value and the three gap kinds (the dates are on the class remark).</summary>
    private async Task SeedRecordAsync()
    {
        foreach (var org in new[] { OrgA, OrgB, OrgC })
        {
            await ExecAsync(
                """
                INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
                VALUES (@org, @org, 'ORGANISATION', NULL, @path, 'HK', 'OK24')
                ON CONFLICT (org_id) DO NOTHING
                """, ("org", org), ("path", $"/{org}/"));
        }

        await RegressionSeed.SeedEmployeeAsync(ConnectionString, Employee, OrgA, "HK", "OK24");
        await ExecAsync("DELETE FROM employee_profiles WHERE employee_id = @e", ("e", Employee));
        await ExecAsync("DELETE FROM user_organisations WHERE user_id = @e", ("e", Employee));
        await ExecAsync("DELETE FROM user_agreement_codes WHERE user_id = @e", ("e", Employee));

        // Every end date is the first day NOT covered. Profile rows: POS-A 1-9 March, POS-B 10-11 and again 14-21, POS-C 12-13,
        // POS-D 22-25; none from 26 March. The fractions of POS-C and POS-D differ from 1.000 so the rows are not interchangeable.
        await InsertProfileAsync("POS-A", "2026-03-01", "2026-03-10");
        await InsertProfileAsync("POS-B", "2026-03-10", "2026-03-12");
        await InsertProfileAsync("POS-C", "2026-03-12", "2026-03-14", 0.500m);
        await InsertProfileAsync("POS-B", "2026-03-14", "2026-03-22");
        await InsertProfileAsync("POS-D", "2026-03-22", "2026-03-26", 0.750m);

        // Organisation rows: A to 4 March, none 5-7, B 8-19, C 20-21, B again from 22 (open).
        await InsertOrganisationAsync(OrgA, "2026-01-01", "2026-03-05");
        await InsertOrganisationAsync(OrgB, "2026-03-08", "2026-03-20");
        await InsertOrganisationAsync(OrgC, "2026-03-20", "2026-03-22");
        await InsertOrganisationAsync(OrgB, "2026-03-22", null);

        // Agreement-code rows: HK to 9 March, PROSA 10-11, HK again 12-15, none 16-17, AC from 18 (open).
        await InsertAgreementCodeAsync("HK", "2026-01-01", "2026-03-10");
        await InsertAgreementCodeAsync("PROSA", "2026-03-10", "2026-03-12");
        await InsertAgreementCodeAsync("HK", "2026-03-12", "2026-03-16");
        await InsertAgreementCodeAsync("AC", "2026-03-18", null);
    }

    private Task InsertProfileAsync(string position, string from, string? to, decimal fraction = 1.000m) =>
        ExecAsync(
            """
            INSERT INTO employee_profiles (employee_id, part_time_fraction, position, effective_from, effective_to, employment_category)
            VALUES (@e, @fraction, @position, @from::date, @to::date, (SELECT u.employment_category FROM users u WHERE u.user_id = @e))
            """, ("e", Employee), ("position", position), ("fraction", fraction), ("from", from), ("to", (object?)to ?? DBNull.Value));

    private Task InsertOrganisationAsync(string org, string from, string? to) =>
        ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, @org, @from::date, @to::date, 1)
            """, ("e", Employee), ("org", org), ("from", from), ("to", (object?)to ?? DBNull.Value));

    private Task InsertAgreementCodeAsync(string code, string from, string? to) =>
        ExecAsync(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, @code, @from::date, @to::date, 1)
            """, ("e", Employee), ("code", code), ("from", from), ("to", (object?)to ?? DBNull.Value));
}

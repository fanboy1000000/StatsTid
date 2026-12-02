using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Config;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15013-T (R-D25) - the two Postgres readers payroll reads membership and customary days through, read back from
/// .NET: every value form the table allows comes back as the value that was stored, through the reader itself.
///
/// <para>
/// <b>In plain language.</b> TASK-15013 ran the readers' SQL only in a database console. The step that turns a stored number,
/// date, time or yes/no into a .NET value (the mapping of SMALLINT, TIME, NUMERIC, DATE and BOOLEAN) had never run. These
/// facts store one row of every shape the tables allow, read them back through <see cref="PostgresEmployeeHrFactsReader"/>
/// and <see cref="PostgresCustomaryDayReader"/>, and compare with the values written, including that a cancelled (VOIDED) row
/// is not returned and that an organisation never receives the customs stored on its parent MAO (R-D22).
/// </para>
///
/// <para>
/// <b>Kind R</b> for both facts: they pin the readers' mapping, which a later change of the SQL or the mapping would break. Docker-gated;
/// <b>CI-pending</b>. The expected values are the ones the fact writes (derived from the table's CHECK constraints in
/// <c>init.sql</c>), never read back from a run.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollReadersReadBackTests : DatedConfigDockerFixture
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    /// <summary>
    /// <b>R (CI).</b> HR facts: a person's rows come back in start order with <c>on_flex_scheme</c> null, true and false, an
    /// open and a closed <c>effective_to</c>, and a VOIDED row skipped. Rows written: [5 Jan 2026, 10 Feb 2026) not recorded
    /// (null); [10 Feb, 2 Mar) on; [2 Mar, open) off; a VOIDED row [1 Apr, open) on. Expected back, in this order:
    /// (5 Jan, 10 Feb, null), (10 Feb, 2 Mar, true), (2 Mar, null, false). Another person's row is not returned.
    /// <para><b>Red conditions (kind R).</b> A reader that did not filter <c>status = 'ACTIVE'</c> returns a fourth row; one that
    /// mapped NULL to false returns false for the first row; one that read <c>effective_to</c> without its NULL test throws on
    /// the open row.</para>
    /// </summary>
    [Fact]
    public async Task PostgresEmployeeHrFactsReader_ReadsEveryForm_AndSkipsAVoidedRow()
    {
        var person = "usr_s150_hrf_" + Guid.NewGuid().ToString("N")[..8];
        var other = "usr_s150_hrf_" + Guid.NewGuid().ToString("N")[..8];
        await RegressionSeed.SeedEmployeeAsync(ConnectionString, person, "STY01", "HK", "OK24");
        await RegressionSeed.SeedEmployeeAsync(ConnectionString, other, "STY01", "HK", "OK24");

        await ExecAsync(
            """
            INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from, effective_to, status) VALUES
                (@p, NULL,  DATE '2026-01-05', DATE '2026-02-10', 'ACTIVE'),
                (@p, TRUE,  DATE '2026-02-10', DATE '2026-03-02', 'ACTIVE'),
                (@p, FALSE, DATE '2026-03-02', NULL,              'ACTIVE'),
                (@p, TRUE,  DATE '2026-04-01', NULL,              'VOIDED'),
                (@o, FALSE, DATE '2026-01-05', NULL,              'ACTIVE')
            """, ("p", person), ("o", other));

        var rows = await new PostgresEmployeeHrFactsReader(Db).GetMembershipRowsAsync(person);

        Assert.Equal(
            new[]
            {
                new HrFactsMembershipRow(D(2026, 1, 5), D(2026, 2, 10), null),
                new HrFactsMembershipRow(D(2026, 2, 10), D(2026, 3, 2), true),
                new HrFactsMembershipRow(D(2026, 3, 2), null, false),
            },
            rows.ToArray());
    }

    /// <summary>
    /// <b>R (CI).</b> Customs: every form the table allows comes back as written, through the reader, for STY01.
    /// <list type="bullet">
    ///   <item>a single date and a recurring day (single 17 March 2026 scoped to HK; recurring 24 December for all);</item>
    ///   <item>the three parts: WHOLE_DAY, FROM_TIME with its time (12:00) and HOURS with its hours (3.50 and 2.25);</item>
    ///   <item>a PAID_DAY_OFF with GIVEN_TO_ALL, one ON_REQUEST, and a CLOSURE_DAY with a null paid mode;</item>
    ///   <item>an agreement-scoped row (HK) and an unscoped one (null);</item>
    ///   <item><c>valid_to</c> open and closed (24 December's row ends 1 January 2027, end-exclusive);</item>
    ///   <item>a VOIDED row, skipped.</item>
    /// </list>
    /// And R-D22: the parent MAO MIN01's own custom (single 18 March 2026) is NOT returned for STY01 (an ORGANISATION under
    /// MIN01), while the reader returns it for MIN01 itself (so the fact proves the row exists and the reader is exact, not
    /// that the row is missing). Expected values are the ones written; the reader's order is not asserted (rows are compared
    /// sorted).
    /// <para><b>Red conditions (kind R).</b> A reader that also read the parent's rows returns the 18 March custom for STY01; one
    /// that mapped SMALLINT with the wrong width throws; one that dropped the status filter returns the VOIDED row (a fourth
    /// 2026-07 row); one that read the paid mode as non-null throws on the CLOSURE_DAY rows.</para>
    /// </summary>
    [Fact]
    public async Task PostgresCustomaryDayReader_ReadsEveryForm_SkipsAVoidedRow_AndNeverInheritsFromTheMao()
    {
        await ExecAsync(
            """
            INSERT INTO customary_days
                (org_id, agreement_code, single_date, recurring_month, recurring_day, kind, part, part_from_time, part_hours,
                 paid_mode, status, valid_from, valid_to, created_by) VALUES
              ('STY01', 'HK', DATE '2026-03-17', NULL, NULL, 'PAID_DAY_OFF', 'WHOLE_DAY', NULL,       NULL, 'GIVEN_TO_ALL', 'ACTIVE', DATE '2026-01-01', NULL,              'S150-15013-T'),
              ('STY01', NULL, NULL,              12,   24,   'PAID_DAY_OFF', 'FROM_TIME',  TIME '12:00', NULL, 'GIVEN_TO_ALL', 'ACTIVE', DATE '2025-01-01', DATE '2027-01-01', 'S150-15013-T'),
              ('STY01', NULL, NULL,              6,    5,    'CLOSURE_DAY',  'HOURS',     NULL,       3.50, NULL,           'ACTIVE', DATE '2026-01-01', NULL,              'S150-15013-T'),
              ('STY01', 'AC', DATE '2026-05-14', NULL, NULL, 'PAID_DAY_OFF', 'HOURS',     NULL,       2.25, 'ON_REQUEST',   'ACTIVE', DATE '2026-01-01', NULL,              'S150-15013-T'),
              ('STY01', NULL, DATE '2026-05-15', NULL, NULL, 'CLOSURE_DAY',  'WHOLE_DAY', NULL,       NULL, NULL,           'ACTIVE', DATE '2026-01-01', NULL,              'S150-15013-T'),
              ('STY01', NULL, DATE '2026-07-01', NULL, NULL, 'CLOSURE_DAY',  'WHOLE_DAY', NULL,       NULL, NULL,           'VOIDED', DATE '2026-06-01', NULL,              'S150-15013-T'),
              ('MIN01', NULL, DATE '2026-03-18', NULL, NULL, 'PAID_DAY_OFF', 'WHOLE_DAY', NULL,       NULL, 'GIVEN_TO_ALL', 'ACTIVE', DATE '2026-01-01', NULL,              'S150-15013-T')
            """);

        var reader = new PostgresCustomaryDayReader(Db);

        var sty01 = await reader.GetByOrgAsync("STY01");
        Assert.Equal(
            Sorted(
                new CustomaryDay("HK", D(2026, 3, 17), null, null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL", D(2026, 1, 1), null, false),
                new CustomaryDay(null, null, 12, 24, "PAID_DAY_OFF", "FROM_TIME", new TimeOnly(12, 0), null, "GIVEN_TO_ALL", D(2025, 1, 1), D(2027, 1, 1), false),
                new CustomaryDay(null, null, 6, 5, "CLOSURE_DAY", "HOURS", null, 3.50m, null, D(2026, 1, 1), null, false),
                new CustomaryDay("AC", D(2026, 5, 14), null, null, "PAID_DAY_OFF", "HOURS", null, 2.25m, "ON_REQUEST", D(2026, 1, 1), null, false),
                new CustomaryDay(null, D(2026, 5, 15), null, null, "CLOSURE_DAY", "WHOLE_DAY", null, null, null, D(2026, 1, 1), null, false)),
            Sorted(sty01.ToArray()));

        // R-D22: the MAO's own custom is stored (the reader returns it for the MAO itself) and never reaches STY01.
        var mao = await reader.GetByOrgAsync("MIN01");
        Assert.Equal(
            new[] { new CustomaryDay(null, D(2026, 3, 18), null, null, "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL", D(2026, 1, 1), null, false) },
            mao.ToArray());
        Assert.DoesNotContain(sty01, c => c.SingleDate == D(2026, 3, 18));
    }

    private static CustomaryDay[] Sorted(params CustomaryDay[] rows) =>
        rows.OrderBy(r => r.ToString(), StringComparer.Ordinal).ToArray();
}

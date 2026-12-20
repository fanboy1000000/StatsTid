namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// S150 / TASK-15082 (R-5a-191) — the norm join in <c>DemoWorldPayRun.AttachNorms</c> matches on (employee, year, month).
///
/// <para>
/// <b>Why, in plain language.</b> Both pinned worlds hold three months with the same norm each, so a join that took ANY
/// norm (the first one, say) would give the same text there. This fact uses unequal norms across employees and months, so
/// only a join on the full key passes. Pure; not Docker; runs in the local gate.
/// </para>
///
/// <para>
/// <b>Kind: N.</b> <b>Red conditions:</b> <c>15082/L-j</c>, the lookup replaced by <c>norms.Values.First()</c>: the second
/// and third records get the first norm and the assertions fail; <c>15082/L-y</c>, a join on employee and month only
/// (or with a constant year): the 2025 and 2026 June rows of E1 get the same norm and the assertions fail.
/// </para>
/// </summary>
public sealed class PayRecordJoinTests
{
    private static PayRecord Record(string employee, int year, int month) =>
        new(employee, year, month, 0m, 0m, "LEDGER_START", "WITHIN_CAP", 0m, null, null, null, null, null, 0m, "x", null);

    [Fact]
    public void AttachNorms_MatchesOnEmployeeYearAndMonth()
    {
        var norms = new Dictionary<(string Employee, int Year, int Month), decimal>
        {
            [("E1", 2026, 5)] = 140.6m,
            [("E1", 2026, 6)] = 162.8m,
            [("E2", 2026, 6)] = 96.2m,
            [("E1", 2025, 6)] = 150.4m,
        };

        var joined = DemoWorldPayRun.AttachNorms(
            new[] { Record("E2", 2026, 6), Record("E1", 2026, 5), Record("E1", 2026, 6), Record("E3", 2026, 6), Record("E1", 2025, 6) }, norms);

        Assert.Equal(new decimal?[] { 96.2m, 140.6m, 162.8m, null, 150.4m }, joined.Select(r => r.ResultNorm).ToArray());
        Assert.Equal(new[] { "E2", "E1", "E1", "E3", "E1" }, joined.Select(r => r.EmployeeId).ToArray());
    }
}

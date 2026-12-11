using System.Text.Json;
using StatsTid.Tests.Regression.Contracts;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// S150 / TASK-15054-T — the one assertion for the served flex outcome (<c>flexOutcome</c>, a nested member on the balance
/// summary's root and on each team-overview row). Plain language: the screens show why a flex balance moved (the cap's
/// outcome, the hours it removed, an exit, a minus-cap breach, the daily excess), read from the month's payroll record.
/// This helper checks ALL eight members at once against values the calling fact wrote into the record from the spec
/// (init.sql, payroll_export_records_balances_paired), so a figure on the wrong member, a dropped null or a phantom
/// member fails with a named difference.
/// </summary>
internal static class FlexOutcomeAssert
{
    private static readonly string[] Members =
    {
        "capState", "capRemovedHours", "exitKind", "exitDate", "exitForfeitedHours", "exitDeficitHours",
        "minusCapBreachHours", "dailyCapExcessHours",
    };

    /// <summary>The exact 8-member object, every value stated: null means JSON null, never 0 (the breach's two answers differ).</summary>
    public static void Equal(
        JsonElement outcome, string capState, decimal capRemoved, string? exitKind, string? exitDate,
        decimal? exitForfeited, decimal? exitDeficit, decimal? minusCapBreach, decimal dailyCapExcess)
    {
        S118ContractAssert.AssertExactKeySet(outcome, Members, "flexOutcome");
        Assert.Equal(capState, outcome.GetProperty("capState").GetString());
        Assert.Equal(capRemoved, outcome.GetProperty("capRemovedHours").GetDecimal());
        Assert.Equal(exitKind, NullableString(outcome, "exitKind"));
        Assert.Equal(exitDate, NullableString(outcome, "exitDate"));
        Assert.Equal(exitForfeited, NullableNumber(outcome, "exitForfeitedHours"));
        Assert.Equal(exitDeficit, NullableNumber(outcome, "exitDeficitHours"));
        Assert.Equal(minusCapBreach, NullableNumber(outcome, "minusCapBreachHours"));
        Assert.Equal(dailyCapExcess, outcome.GetProperty("dailyCapExcessHours").GetDecimal());
    }

    private static string? NullableString(JsonElement o, string name)
    {
        var p = o.GetProperty(name);
        return p.ValueKind == JsonValueKind.Null ? null : p.GetString();
    }

    private static decimal? NullableNumber(JsonElement o, string name)
    {
        var p = o.GetProperty(name);
        return p.ValueKind == JsonValueKind.Null ? null : p.GetDecimal();
    }
}

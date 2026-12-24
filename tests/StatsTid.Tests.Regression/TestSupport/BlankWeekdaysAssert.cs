using System.Text.Json;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// S156 K1: <c>blankWeekdays</c> on a team-overview row. Null when the month is not sent to the leader, else the
/// stored list, which may be empty. The presence check comes first, so a server without the member fails with the
/// message below and not with a bare <c>KeyNotFoundException</c>.
/// </summary>
internal static class BlankWeekdaysAssert
{
    /// <summary>The month is sent: exactly <paramref name="expected"/>, ascending; none means an empty array.</summary>
    public static void Listed(JsonElement row, params string[] expected)
    {
        var member = Member(row);
        Assert.Equal(JsonValueKind.Array, member.ValueKind);
        Assert.Equal(expected, member.EnumerateArray().Select(d => d.GetString()!).ToArray());
    }

    /// <summary>The month is not sent: null, never an empty array.</summary>
    public static void Withheld(JsonElement row) => Assert.Equal(JsonValueKind.Null, Member(row).ValueKind);

    private static JsonElement Member(JsonElement row)
    {
        Assert.True(row.TryGetProperty("blankWeekdays", out var member),
            $"blankWeekdays is missing from the team-overview row of {row.GetProperty("employeeId").GetString()}");
        return member;
    }
}

using System.Text.Json;
using Xunit;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// S150 TASK-15092-T (AC-3.7, R-D91) — the exact member lists of what a resolution of an HR follow-up row writes and
/// answers, as the contract states them (the resolve answer's five members; the resolve event's remaining members), and
/// the one assertion that compares a JSON object's member names to such a list. <b>Plain language:</b> the follow-up
/// list no longer records which reasons blocked a "recalculated" claim, on the answer, in the event or in its audit
/// row. Pinning absence by set equality means a member added back under any name fails, and no test has to spell a
/// retired name.
///
/// <para>The event's three envelope members <c>actorId</c>, <c>actorRole</c> and <c>correlationId</c> are optional here:
/// the request's actor context decides whether they are written, not this contract.</para>
/// </summary>
public static class WorklistResolveShapes
{
    /// <summary>The resolve route's 200 body (<c>BackdateWorklistResolveResponse</c>).</summary>
    public static readonly string[] ResolveAnswer = { "worklistId", "employeeId", "resolution", "resolvedAt", "version" };

    /// <summary>The resolve event's payload for an EXPORTED_MONTH row (null members are omitted by the serializer).</summary>
    public static readonly string[] ResolvedEventExportedMonth =
    {
        "eventType", "eventId", "occurredAt", "version", "worklistId", "employeeId", "kind", "year", "month", "exportId",
        "resolution", "reason", "triggerCount", "versionBefore", "versionAfter",
    };

    /// <summary>The resolve event's payload for a SETTLED_YEAR row.</summary>
    public static readonly string[] ResolvedEventSettledYear =
    {
        "eventType", "eventId", "occurredAt", "version", "worklistId", "employeeId", "kind", "entitlementType",
        "entitlementYear", "resolution", "reason", "triggerCount", "versionBefore", "versionAfter",
    };

    private static readonly string[] EnvelopeOptional = { "actorId", "actorRole", "correlationId" };

    /// <summary>Asserts <paramref name="obj"/> holds exactly <paramref name="expected"/>, plus any of the envelope members when <paramref name="envelopeOptional"/>.</summary>
    public static void AssertExactMembers(JsonElement obj, string[] expected, bool envelopeOptional = false)
    {
        var names = obj.EnumerateObject().Select(p => p.Name).ToArray();
        if (envelopeOptional) names = names.Where(n => !EnvelopeOptional.Contains(n)).ToArray();
        Assert.Equal(
            expected.OrderBy(n => n, StringComparer.Ordinal).ToArray(),
            names.OrderBy(n => n, StringComparer.Ordinal).ToArray());
    }
}

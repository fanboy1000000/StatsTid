using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15011-T (AC-1.5; r3.1 REF:82-86 cut 3, R7; R-D9) - a custom whose paid mode is "on request" is refused.
///
/// <para>
/// <b>In plain language.</b> A customary day can be "given to all" or "on request". How an "on request" day would be credited has not
/// been designed, so the customs writer refuses it rather than store a day nobody can price: the interim is to book the day as leave
/// with pay. A new custom with <c>ON_REQUEST</c> is refused with a 400 that names the field and the code <c>NOT_SUPPORTED</c> (not
/// the "unknown value" code: the value is known, only not supported yet). There is no route that edits a custom in place; the only
/// route that writes a paid mode besides the create is the reinstate, which copies the withdrawn row's mode, so that is what "update"
/// means here (R-D9): reinstating a withdrawn <c>ON_REQUEST</c> row is refused the same way. No such row can be written any more, so the
/// fact seeds one by SQL. The database still allows the value (its CHECK is unchanged).
/// </para>
///
/// <para><b>Fixture.</b> <see cref="CustomaryDayWriteTestBase"/>. Docker-gated: <b>CI-pending</b>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayOnRequestTests : CustomaryDayWriteTestBase
{
    /// <summary>
    /// <b>F (CI).</b> AC-1.5, R7, R-D9. (1) A create with <c>paidMode = ON_REQUEST</c> is refused 400 with the house body
    /// <c>{ error: "Customary day validation failed", fields: [ { field: "PaidMode", code: "NOT_SUPPORTED", nearestValid: null } ] }</c>
    /// (exactly one field error) and nothing is written. (2) A reinstate of a withdrawn <c>ON_REQUEST</c> row (seeded by SQL; valid from
    /// Monday 5 January 2026, withdrawn from Monday 2 March 2026; reinstated from Monday 9 March 2026) is refused the same way
    /// (400, <c>PaidMode</c>, <c>NOT_SUPPORTED</c>) and nothing is written: the withdrawn row is unchanged and no new row exists. Both arms
    /// leave no audit row, event, projection row or worklist row.
    /// <para><b>Red conditions (F).</b> On <c>f717007d</c> the create accepts <c>ON_REQUEST</c> and answers 201, so arm 1's
    /// <c>Assert.Equal(HttpStatusCode.BadRequest, …)</c> fails first. Once the create refuses it, a reinstate that does not refuse the
    /// copied mode (mutation <c>15011-T/L-10</c>: the reinstate's refusal block removed) answers 201 and arm 2's status assertion fails
    /// with "the reinstate of an ON_REQUEST row should answer 400".</para>
    /// </summary>
    [Fact]
    public async Task OnRequestCustom_RefusedOnCreateAndUpdate()
    {
        var admin = LocalAdmin();
        var withdrawn = await SeedCustomAsync("STY01", new DateOnly(2026, 12, 24), recurring: null,
            validFrom: new DateOnly(2026, 1, 5), validTo: new DateOnly(2026, 3, 2), paidMode: "ON_REQUEST");
        var before = await SnapshotAsync("STY01", withdrawn);

        // 1. Create with ON_REQUEST.
        using (var create = await admin.PostAsJsonAsync("/api/config/STY01/customary-days", new
        {
            singleDate = "2026-12-24", kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "ON_REQUEST", validFrom = "2026-07-01",
        }))
        {
            await AssertNotSupportedAsync(create, "the create with ON_REQUEST");
        }
        Assert.Equal(before, await SnapshotAsync("STY01", withdrawn));
        Assert.Equal(1L, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM customary_days WHERE org_id = 'STY01'"));

        // 2. Reinstate of a withdrawn ON_REQUEST row: the reinstate copies the stored mode.
        using (var reinstate = await admin.PostAsJsonAsync($"/api/config/STY01/customary-days/{withdrawn}/reinstate", new { validFrom = "2026-03-09" }))
        {
            await AssertNotSupportedAsync(reinstate, "the reinstate of an ON_REQUEST row");
        }
        Assert.Equal(before, await SnapshotAsync("STY01", withdrawn));
        Assert.Equal(1L, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM customary_days WHERE org_id = 'STY01'"));
        Assert.Equal(0L, await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM customary_days_audit WHERE org_id = 'STY01'"));
    }

    /// <summary>
    /// <b>R (CI).</b> The refusal is only for <c>ON_REQUEST</c>: the same withdrawn row with <c>GIVEN_TO_ALL</c>, reinstated from the same
    /// date, is accepted (201, a new row from Monday 9 March 2026 with its mode copied). Pins that the reinstate's check reads the copied
    /// mode and does not refuse reinstatement wholesale.
    /// <para><b>Red conditions (R).</b> Holds on <c>f717007d</c> (reinstate already worked); a reinstate that refused every mode fails
    /// the 201 assertion.</para>
    /// </summary>
    [Fact]
    public async Task ReinstateOfAGivenToAllRow_StillAccepted()
    {
        var withdrawn = await SeedCustomAsync("STY01", new DateOnly(2026, 12, 24), recurring: null,
            validFrom: new DateOnly(2026, 1, 5), validTo: new DateOnly(2026, 3, 2), paidMode: "GIVEN_TO_ALL");

        var body = await PostOkAsync(LocalAdmin(), $"/api/config/STY01/customary-days/{withdrawn}/reinstate", new { validFrom = "2026-03-09" },
            HttpStatusCode.Created, "the reinstate of a GIVEN_TO_ALL row");

        Assert.Equal("GIVEN_TO_ALL", body.GetProperty("paidMode").GetString());
        Assert.Equal("2026-03-09", body.GetProperty("validFrom").GetString());
    }

    /// <summary>The house 400 for the refused mode: exactly one field error, field <c>PaidMode</c>, code <c>NOT_SUPPORTED</c>, no nearest valid value.</summary>
    private static async Task AssertNotSupportedAsync(HttpResponseMessage rsp, string what)
    {
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.BadRequest, $"{what} should answer 400, got {(int)rsp.StatusCode}: {text}");
        var json = JsonSerializer.Deserialize<JsonElement>(text);
        Assert.Equal("Customary day validation failed", json.GetProperty("error").GetString());
        var field = Assert.Single(json.GetProperty("fields").EnumerateArray());
        Assert.Equal("PaidMode", field.GetProperty("field").GetString());
        Assert.Equal("NOT_SUPPORTED", field.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, field.GetProperty("nearestValid").ValueKind);
    }
}

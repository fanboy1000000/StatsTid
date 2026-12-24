using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Backend.Api.Endpoints.Helpers;

/// <summary>
/// "Is this agreement code in force on this date, with that date's OK version?" The one answer for the three
/// routes that write a person's agreement code: creation, change of person and the agreement-code route. A code
/// without a published configuration would leave the person without rules to be calculated by.
///
/// <para>
/// <b>What it does not prove.</b> The checked date is the later of the change's first day and today, so a change
/// dated back is checked on today only. That the code also applied further back is not shown; nor that it stays
/// in force after the checked date, for example across the next OK version.
/// </para>
///
/// <para>
/// <b>Place.</b> Each route asks last before its transaction, after every refusal decided before it. Refusals the
/// transaction decides (412, the self-change 403) come after. The answer reveals nothing: codes are public.
/// </para>
/// </summary>
internal static class AgreementCodeInForceCheck
{
    /// <summary>
    /// The 400 to answer with, or <c>null</c> when the code is in force. <paramref name="today"/> is the caller's
    /// one Copenhagen-day read. The OK version is the checked date's (ADR-003), never the person's stored one.
    /// </summary>
    public static async Task<IResult?> RefusalAsync(
        AgreementConfigRepository agreementConfigRepo, string agreementCode, DateOnly firstDay, DateOnly today,
        CancellationToken ct)
    {
        var checkedDate = firstDay > today ? firstDay : today;
        var inForce = await agreementConfigRepo.GetInForceAsync(
            agreementCode, OkVersionResolver.ResolveVersion(checkedDate), checkedDate, ct);
        if (inForce is not null)
            return null;

        return Results.BadRequest(new
        {
            error = "agreement_code_not_in_force",
            message = $"Overenskomsten {agreementCode} findes ikke eller gælder ikke den {checkedDate:dd-MM-yyyy}.",
        });
    }
}

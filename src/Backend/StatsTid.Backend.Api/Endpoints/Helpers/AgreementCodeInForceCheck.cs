using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Endpoints.Helpers;

/// <summary>
/// "Is this agreement code in force on this date, with that date's OK version?" The one answer for the three
/// routes that write a person's agreement code: creation, change of person and the agreement-code route. A code
/// without a published configuration would leave the person without rules to be calculated by.
/// <see cref="PairRefusalAsync(AgreementConfigRepository, string, string, DateOnly, CancellationToken)"/> asks the
/// same of an organisation (QUAL-367), whose OK version is stored with its code. The paragraphs below are about
/// persons.
///
/// <para>
/// <b>What it does not prove.</b> Each write is checked on one date, the later of its first day and today. A
/// change dated back is therefore checked on today only: that the code also applied further back is not shown.
/// Nor is it shown that the code stays in force after the checked date, for example across the next OK version.
/// </para>
///
/// <para>
/// <b>What it refuses wrongly.</b> For the same reason, a code that ended with an earlier OK version cannot be
/// used for a correction of that time, although it was right then.
/// </para>
///
/// <para>
/// <b>Place.</b> Each route asks last before its transaction, after every refusal decided before it. Refusals the
/// transaction decides (412, the self-change 403) come after. "Also the planned change" writes a second row with
/// a first day of its own, known only inside the transaction, so that row is asked for there, before it is
/// written, and only when it would be changed. The answer reveals nothing: codes are public.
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
        var checkedDate = CheckedDate(firstDay, today);
        return Answer(agreementCode, checkedDate, await agreementConfigRepo.GetInForceAsync(
            agreementCode, OkVersionResolver.ResolveVersion(checkedDate), checkedDate, ct));
    }

    /// <summary>
    /// The same question on the caller's transaction, so that it takes no second connection while the caller holds
    /// locks. The read itself locks no row. On a refusal the caller rolls back.
    /// </summary>
    public static async Task<IResult?> RefusalAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        AgreementConfigRepository agreementConfigRepo, string agreementCode, DateOnly firstDay, DateOnly today,
        CancellationToken ct)
    {
        var checkedDate = CheckedDate(firstDay, today);
        return Answer(agreementCode, checkedDate, await agreementConfigRepo.GetInForceAsync(
            conn, tx, agreementCode, OkVersionResolver.ResolveVersion(checkedDate), checkedDate, ct));
    }

    /// <summary>
    /// An organisation's agreement: the 400 to answer with, or <c>null</c> when the code is in force on
    /// <paramref name="today"/> with <paramref name="okVersion"/>. The version is the one to be stored, not the
    /// date's: the organisation's settings are looked up by exactly that pair.
    /// </summary>
    public static async Task<IResult?> PairRefusalAsync(
        AgreementConfigRepository agreementConfigRepo, string agreementCode, string okVersion, DateOnly today,
        CancellationToken ct) =>
        PairAnswer(agreementCode, okVersion, today, await agreementConfigRepo.GetInForceAsync(
            agreementCode, okVersion, today, ct));

    /// <summary>The same question on the caller's transaction, which holds the organisation's row lock.</summary>
    public static async Task<IResult?> PairRefusalAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        AgreementConfigRepository agreementConfigRepo, string agreementCode, string okVersion, DateOnly today,
        CancellationToken ct) =>
        PairAnswer(agreementCode, okVersion, today, await agreementConfigRepo.GetInForceAsync(
            conn, tx, agreementCode, okVersion, today, ct));

    private static DateOnly CheckedDate(DateOnly firstDay, DateOnly today) => firstDay > today ? firstDay : today;

    private static IResult? Answer(string agreementCode, DateOnly checkedDate, AgreementConfigEntity? inForce) =>
        inForce is not null
            ? null
            : NotInForce($"Overenskomsten {agreementCode} findes ikke eller gælder ikke den {checkedDate:dd-MM-yyyy}.");

    // Names the version too: it can be what is wrong.
    private static IResult? PairAnswer(
        string agreementCode, string okVersion, DateOnly today, AgreementConfigEntity? inForce)
    {
        if (string.IsNullOrWhiteSpace(agreementCode))
            return NotInForce("Overenskomsten må ikke være tom.");
        return inForce is not null
            ? null
            : NotInForce(
                $"Overenskomsten {agreementCode} med {okVersion} findes ikke eller gælder ikke den {today:dd-MM-yyyy}.");
    }

    private static IResult NotInForce(string message) =>
        Results.BadRequest(new { error = "agreement_code_not_in_force", message });
}

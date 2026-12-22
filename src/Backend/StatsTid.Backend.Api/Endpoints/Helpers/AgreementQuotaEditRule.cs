using Npgsql;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Endpoints.Helpers;

/// <summary>
/// Which version of an agreement may edit its quotas (QUAL-310). Quotas belong to the agreement code and OK
/// version, not to one <c>agreement_configs</c> row: the ACTIVE row may edit them; when none is ACTIVE, every
/// DRAFT may; an ARCHIVED row never. The read flag <c>entitlementsReadOnly</c>
/// (<see cref="AgreementConfigEndpoints"/>) and the three writes (<see cref="AgreementEntitlementEndpoints"/>)
/// both ask <see cref="Decide"/>, so they cannot disagree. Public, not internal: the assembly declares no
/// <c>InternalsVisibleTo</c>, and the rule is unit-tested.
/// </summary>
public static class AgreementQuotaEditRule
{
    /// <summary>
    /// Decides for <paramref name="configId"/> among <paramref name="versions"/>, every row of its key. Also
    /// returns the key's ACTIVE row, null when there is none.
    /// </summary>
    public static (bool MayEdit, Guid? ActiveConfigId) Decide(
        Guid configId, IReadOnlyCollection<(Guid ConfigId, AgreementConfigStatus Status)> versions)
    {
        Guid? active = null;
        AgreementConfigStatus? own = null;
        foreach (var (id, status) in versions)
        {
            if (status == AgreementConfigStatus.ACTIVE)
                active = id;
            if (id == configId)
                own = status;
        }

        var mayEdit = active is null ? own == AgreementConfigStatus.DRAFT : active == configId;
        return (mayEdit, active);
    }

    /// <summary>
    /// The writes' check, decided under a lock the caller's transaction keeps until it ends: null when
    /// <paramref name="configId"/> may edit, otherwise the 409. It locks every row of the key in id order, the
    /// lock a publish takes (<c>AgreementConfigRepository.LockKeyAsync</c>), so a publish either has finished
    /// before the decision or waits for this write. The statuses are read by a second statement, because at
    /// READ COMMITTED only a new statement sees a row created while the first one waited. Lock order: the key's
    /// rows, then the quota row.
    /// </summary>
    internal static async Task<IResult?> RefuseUnderLockAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid configId, string agreementCode, string okVersion, CancellationToken ct)
    {
        await using (var lockCmd = new NpgsqlCommand(
            """
            SELECT config_id FROM agreement_configs
            WHERE agreement_code = @agreementCode AND ok_version = @okVersion
            ORDER BY config_id
            FOR UPDATE
            """, conn, tx))
        {
            lockCmd.Parameters.AddWithValue("agreementCode", agreementCode);
            lockCmd.Parameters.AddWithValue("okVersion", okVersion);
            await lockCmd.ExecuteNonQueryAsync(ct);
        }

        var versions = new List<(Guid, AgreementConfigStatus)>();
        await using (var readCmd = new NpgsqlCommand(
            "SELECT config_id, status FROM agreement_configs WHERE agreement_code = @agreementCode AND ok_version = @okVersion",
            conn, tx))
        {
            readCmd.Parameters.AddWithValue("agreementCode", agreementCode);
            readCmd.Parameters.AddWithValue("okVersion", okVersion);
            await using var reader = await readCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                versions.Add((reader.GetGuid(0), Enum.Parse<AgreementConfigStatus>(reader.GetString(1))));
        }

        var (mayEdit, activeConfigId) = Decide(configId, versions);
        if (mayEdit)
            return null;

        return Results.Conflict(new
        {
            error = "entitlements_read_only",
            activeConfigId,
            message = activeConfigId is null
                ? "Denne version er arkiveret. Kvoterne kan kun redigeres på en kladde."
                : "Kvoterne kan kun redigeres på den aktive version af overenskomsten.",
        });
    }
}

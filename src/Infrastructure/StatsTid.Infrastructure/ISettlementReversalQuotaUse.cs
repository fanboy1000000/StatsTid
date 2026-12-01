using Npgsql;

namespace StatsTid.Infrastructure;

/// <summary>
/// S150 O-1 (N-3, R3; plan DV-4) — the one step of a settlement reversal that needs the Backend: re-deriving
/// the reversed holiday year's quota use. In plain words: while a year is settled, its bookings keep their
/// true days but the year's counted <c>used</c> stays frozen and the difference waits as the balance's
/// pending figure (owner Q3 = A). Reversing the settlement is where that difference lands: the year's
/// bookings are re-derived, <c>used</c> becomes the sum of their days (the would-be figure) and pending
/// returns to 0, before any re-settlement values the year.
///
/// <para><b>Why an interface.</b> A booking's use is its allocated hours ÷ the day's planned hours, and the
/// planned hours come from the Backend's <c>DailyNormCalculator</c> through the shared derivation
/// (<c>QuotaUseDeriver</c>, ADR-032 D1). Infrastructure cannot reference the Backend
/// (<c>StatsTid.Infrastructure.csproj</c>), and a second copy of the rule here would be a second
/// implementation of a legal quantity (PAT-031). So <see cref="SettlementReversalService"/> calls this, and
/// the Backend implements it with that derivation.</para>
///
/// <para><b>The caller's part</b> (Block C's reversal line): the pay-inputs lock (shared, or exclusive with an
/// end-date correction), then the employee's <c>employee-</c> lock, the users row and the settlement rows, all
/// taken before this call on <paramref name="conn"/>/<paramref name="tx"/>; the active settlement row is
/// already REVERSED. Everything this step reads that the transaction can have written or waited for is read
/// on that transaction; it opens no transaction and takes no lock.</para>
/// </summary>
public interface ISettlementReversalQuotaUse
{
    /// <summary>
    /// Re-derives every current quota row of (<paramref name="entitlementType"/>, <paramref name="entitlementYear"/>)
    /// with the shared derivation, writes the rows whose days moved, sets <c>used</c> to the sum of the year's
    /// rows and pending to 0, and emits one <c>EntitlementBalanceRevalued</c> (trigger kind
    /// <c>SETTLEMENT_REVERSAL</c>) with its ADR-026 audit row, all in the caller's transaction. Writes and emits
    /// nothing when nothing moved.
    /// </summary>
    /// <param name="resetMonth">The year's <c>reset_month</c>, as the reversed settlement's snapshot recorded it;
    /// with the type and year it fixes the year's dates.</param>
    /// <param name="employeeOrgId">The employee's organisation: the audit row's target, and the organisation a
    /// dated record without one keys the norm on.</param>
    /// <param name="liveAgreementCode">The employee's current agreement code, the seed chain's live fallback.</param>
    /// <param name="reversalEventId">The reversal's own <c>SettlementReversed</c> event, the trigger the
    /// revaluation points at.</param>
    Task RederiveAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        string entitlementType,
        int entitlementYear,
        int resetMonth,
        string employeeOrgId,
        string liveAgreementCode,
        Guid reversalEventId,
        string actorId,
        string actorRole,
        string? actorOrgId,
        Guid? correlationId,
        CancellationToken ct);
}

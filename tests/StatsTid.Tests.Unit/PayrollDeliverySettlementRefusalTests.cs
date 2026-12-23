using Microsoft.Extensions.Configuration;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

/// <summary>
/// S153 / TASK-15310-T (P-12; contract C2) — every message to payroll goes through one way in, and that way in refuses
/// settlement lines (placeholder pay codes, ADR-033 slice 1b): for a correction as for an export, before the database is
/// touched. No database here: the connection is null, so a way in that reached it first fails with something else.
/// <para><b>Red conditions (GATE).</b> <c>PayrollDeliveryRepository</c> and <c>PayrollMessage</c> do not exist before
/// TASK-15310. Mutations: remove the refusal call at the top of <c>EnqueueAsync</c>; remove the <c>SLS_TBD_</c> prefix rule
/// (the sentinel with delivery enabled is then accepted).</para>
/// </summary>
[Trait("S153", "GATE")]
public sealed class PayrollDeliverySettlementRefusalTests
{
    private const string GuardMessageFragment = "Settlement export line delivery is disabled";

    private static PayrollDeliveryRepository Repository(bool? deliveryEnabled)
    {
        var items = new Dictionary<string, string?>();
        if (deliveryEnabled is not null)
            items["Settlement:LineDeliveryEnabled"] = deliveryEnabled.Value ? "true" : "false";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(items).Build();
        var factory = new DbConnectionFactory(
            "Host=127.0.0.1;Port=1;Database=none;Username=x;Password=y;Timeout=1;Command Timeout=1");
        return new PayrollDeliveryRepository(factory, configuration, TimeProvider.System);
    }

    private static PayrollExportLine ExportLine(string wageType, string timeType) => new()
    {
        EmployeeId = "emp1",
        WageType = wageType,
        Hours = 5m,
        Amount = 0m,
        PeriodStart = new DateOnly(2026, 3, 1),
        PeriodEnd = new DateOnly(2026, 3, 31),
        OkVersion = "OK24",
        SourceTimeType = timeType,
    };

    private static CorrectionExportLine CorrectionLine(string wageType, string timeType) => new()
    {
        EmployeeId = "emp1",
        WageType = wageType,
        PeriodStart = new DateOnly(2026, 3, 1),
        PeriodEnd = new DateOnly(2026, 3, 31),
        OkVersion = "OK24",
        OriginalHours = 0m,
        OriginalAmount = 0m,
        CorrectedHours = 5m,
        CorrectedAmount = 0m,
        DifferenceHours = 5m,
        DifferenceAmount = 0m,
        SourceTimeType = timeType,
    };

    private static PayrollMessage ExportMessage(params PayrollExportLine[] lines) =>
        PayrollMessage.ForExport(Guid.NewGuid(), "emp1", 2026, 3, lines, DateTimeOffset.UnixEpoch);

    private static PayrollMessage CorrectionMessage(params CorrectionExportLine[] lines) =>
        PayrollMessage.ForCorrection(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "emp1", 2026, 3, lines, DateTimeOffset.UnixEpoch);

    private static async Task<InvalidOperationException> AssertRefusedByEnqueueAsync(
        PayrollDeliveryRepository repository, PayrollMessage message)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.EnqueueAsync(null!, null!, message, CancellationToken.None));
        Assert.Contains(GuardMessageFragment, ex.Message);
        return ex;
    }

    [Theory]
    [InlineData("SLS_TBD_S24", "VACATION_SETTLEMENT_PAYOUT")]
    [InlineData("SLS_TBD_S26", "VACATION_TERMINATION_PAYOUT")]
    public async Task SentinelPayCode_Refused_EvenWithDeliveryEnabled_ForBothKinds(string wageType, string timeType)
    {
        var repository = Repository(deliveryEnabled: true);
        var lines = new[] { ((string?)wageType, (string?)timeType) };

        var direct = Assert.Throws<InvalidOperationException>(() => repository.RefuseSettlementLines(lines));
        Assert.Contains(GuardMessageFragment, direct.Message);
        Assert.Contains(wageType, direct.Message);
        Assert.Contains(wageType, (await AssertRefusedByEnqueueAsync(
            repository, ExportMessage(ExportLine("SLS_0110", "NORMAL_HOURS"), ExportLine(wageType, timeType)))).Message);
        Assert.Contains(wageType, (await AssertRefusedByEnqueueAsync(
            repository, CorrectionMessage(CorrectionLine("SLS_0110", "NORMAL_HOURS"), CorrectionLine(wageType, timeType)))).Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public async Task SettlementTimeType_WithoutSentinel_RefusedUnlessEnabled_ForBothKinds(bool? enabled)
    {
        var repository = Repository(enabled);

        Assert.Throws<InvalidOperationException>(
            () => repository.RefuseSettlementLines([("SLS_9999_REAL", "VACATION_SETTLEMENT_PAYOUT")]));
        await AssertRefusedByEnqueueAsync(
            repository, ExportMessage(ExportLine("SLS_9999_REAL", "VACATION_SETTLEMENT_PAYOUT")));
        await AssertRefusedByEnqueueAsync(
            repository, CorrectionMessage(CorrectionLine("SLS_9999_REAL", "VACATION_SETTLEMENT_PAYOUT")));
    }

    /// <summary>The control: the rule refuses settlement lines only.</summary>
    [Fact]
    public void OrdinaryLines_AndAnEnabledSettlementLine_ArePassed()
    {
        Repository(deliveryEnabled: null).RefuseSettlementLines(
            [("SLS_0110", "NORMAL_HOURS"), ("SLS_0610", "FLEX_PAYOUT"), (null, null)]);
        Repository(deliveryEnabled: true).RefuseSettlementLines([("SLS_9999_REAL", "VACATION_SETTLEMENT_PAYOUT")]);
    }

    /// <summary>An empty line list is a programming error (callers skip the call).</summary>
    [Fact]
    public async Task EmptyLineList_IsAProgrammingError()
    {
        var repository = Repository(deliveryEnabled: null);

        var exportError = await Record.ExceptionAsync(
            async () => await repository.EnqueueAsync(null!, null!, ExportMessage(), CancellationToken.None));
        var correctionError = await Record.ExceptionAsync(
            async () => await repository.EnqueueAsync(null!, null!, CorrectionMessage(), CancellationToken.None));

        Assert.IsType<ArgumentException>(exportError);
        Assert.IsType<ArgumentException>(correctionError);
    }
}

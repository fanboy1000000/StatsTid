using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.Tests.Regression.Payroll;
using Xunit.Sdk;

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// AC-23: PIN-1 fails on any pay line that payroll skipped. These facts prove its counter can count, on the real payroll
/// host's logging set-up. No database: the host builds against a connection string that reaches none, and nothing here
/// sends a request.
///
/// <para>
/// <b>Red conditions</b> (mutations of <see cref="SkippedPayLineLog"/>): a marker that does not match the warning's
/// text fails the first fact (an empty list); a <c>Read</c> without its probe check fails the second (no exception).
/// </para>
/// </summary>
[Trait("S152", "GUARD")]
public sealed class SkippedPayLineLogTests
{
    private const string Unreachable = "Host=localhost;Port=1;Database=na;Username=na;Password=na;Timeout=1;Command Timeout=1";

    [Fact]
    public async Task CountsTheSkippedLineWarning_AndNoOtherWarning()
    {
        var log = new SkippedPayLineLog();
        await using var payrollBase = new PayrollHostFactory(Unreachable, new RuleRegistry().GetAll());
        await using var payroll = payrollBase.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(log)));
        var logger = payroll.Services.GetRequiredService<ILogger<PeriodCalculationService>>();

        // The product's own message template (PeriodCalculationService.MapSegmentToExportLinesAsync).
        logger.LogWarning(
            "No wage type mapping for {TimeType}/{OkVersion}/{Agreement} at {AsOfDate} — skipping line item from rule {RuleId}",
            "NORMAL_HOURS", "OK24", "AC", new DateOnly(2026, 1, 1), "NORM_CHECK_37H");
        logger.LogWarning("another warning");

        var skipped = Assert.Single(log.Read(payroll.Services));
        Assert.StartsWith("No wage type mapping for NORMAL_HOURS/OK24/AC at ", skipped);
        Assert.EndsWith("skipping line item from rule NORM_CHECK_37H", skipped);
    }

    [Fact]
    public async Task ALogThatDoesNotReachTheCounter_FailsInsteadOfCountingZero()
    {
        await using var payroll = new PayrollHostFactory(Unreachable, new RuleRegistry().GetAll());

        // Never registered with the host, so it captures nothing.
        var detached = new SkippedPayLineLog();

        var failure = Assert.Throws<FailException>(() => detached.Read(payroll.Services));
        Assert.Contains("arrived 0 times; expected exactly 1", failure.Message);
    }
}

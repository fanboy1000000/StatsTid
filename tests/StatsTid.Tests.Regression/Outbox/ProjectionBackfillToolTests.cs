using System.Diagnostics;

namespace StatsTid.Tests.Regression.Outbox;

/// <summary>
/// S157 / TASK-15702, ruling 71. <c>tools/ProjectionBackfill</c> cannot rebuild the audit list (it has no audit
/// mappers), so asked for it, it must say that nothing was rebuilt, name the service that does it, and fail. No database:
/// the tool answers before it connects.
/// </summary>
public sealed class ProjectionBackfillToolTests
{
    /// <summary>
    /// RED. Red conditions: a tool without mappers that runs the audit rebuild anyway reads nothing and reports success:
    /// exit code Expected: 5, Actual: 0.
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AuditTarget_SaysThatNothingWasRebuilt_AndFails()
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[]
                 {
                     Path.Combine(AppContext.BaseDirectory, "StatsTid.Tools.ProjectionBackfill.dll"),
                     "--connection", "Host=nowhere.invalid", "--target", "audit_projection",
                 })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("the backfill tool did not end within 60s");
        }

        Assert.True(process.ExitCode == 5, $"exit code Expected: 5, Actual: {process.ExitCode}: {await output}{await error}");
        Assert.Contains("NOT rebuilt", await error);
        Assert.Contains("StatsTid.Backend.Api", await error);
    }
}

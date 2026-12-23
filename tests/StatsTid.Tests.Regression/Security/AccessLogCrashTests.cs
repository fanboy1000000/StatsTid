using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Payroll;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Security;

/// <summary>The Backend and Payroll hosts, which already keep the access log, over one database.</summary>
public sealed class AccessLogCrashHosts : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _backendRoot = null!;
    private PayrollHostFactory _payrollRoot = null!;
    private readonly Dictionary<string, (HttpClient Client, AccessLogProbe Probe)> _hosts = new();
    private readonly List<IAsyncDisposable> _derived = new();

    public string ConnectionString => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(ConnectionString);

        // Refuses every log line whose path contains "/logfail-", so a test can make the write fail for its own
        // request only.
        await using (var conn = new NpgsqlConnection(ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                CREATE FUNCTION s154_refuse_line() RETURNS trigger LANGUAGE plpgsql AS
                    $$ BEGIN RAISE EXCEPTION 's154 the access log cannot be written'; END $$;
                CREATE TRIGGER s154_refuse_line BEFORE INSERT ON audit_log
                    FOR EACH ROW WHEN (NEW.http_path LIKE '%/logfail-%') EXECUTE FUNCTION s154_refuse_line();
                """, conn);
            await cmd.ExecuteNonQueryAsync();
        }

        _backendRoot = new StatsTidWebApplicationFactory(ConnectionString);
        _payrollRoot = new PayrollHostFactory(ConnectionString, new RuleRegistry().GetAll());

        var backendProbe = new AccessLogProbe();
        var backend = _backendRoot.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.AddSingleton<IStartupFilter>(backendProbe)));
        _derived.Add(backend);
        _hosts["backend"] = (backend.CreateClient(), backendProbe);
        AccessLog.AssertNotOnTheOwnersDatabase(backend.Services);

        var payrollProbe = new AccessLogProbe();
        var payroll = _payrollRoot.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.AddSingleton<IStartupFilter>(payrollProbe)));
        _derived.Add(payroll);
        _hosts["payroll"] = (payroll.CreateClient(), payrollProbe);
        AccessLog.AssertNotOnTheOwnersDatabase(payroll.Services);
    }

    internal (HttpClient Client, AccessLogProbe Probe) Host(string name) => _hosts[name];

    public async Task DisposeAsync()
    {
        foreach (var (client, _) in _hosts.Values)
            client.Dispose();
        foreach (var host in _derived)
            await host.DisposeAsync();
        if (_backendRoot is not null)
            await _backendRoot.DisposeAsync();
        if (_payrollRoot is not null)
            await _payrollRoot.DisposeAsync();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }
}

/// <summary>
/// SEC-080, S154 C-10 to C-12, contract K4: a request that crashes, or that the client gives up on, still leaves exactly
/// one line in the access log (<c>audit_log</c>), in the REAL Backend and Payroll hosts. The Payroll host runs in
/// Production (as deployed) and the Backend in Development.
///
/// <para>The crashes are made by <see cref="AccessLogProbe"/>, which sits after each host's own pipeline, so every
/// request runs through the real log. <see cref="NormalRequest_LeavesOneSuccessLine"/> proves that.</para>
///
/// Docker-gated: CI-verified, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class AccessLogCrashTests(AccessLogCrashHosts hosts) : IClassFixture<AccessLogCrashHosts>
{
    /// <summary>
    /// C-10. <para><b>Red conditions</b> (RED): today the line is written only after the request has finished
    /// normally, so "expected 1 line, actual 0". The answer to the caller already matches.</para>
    /// </summary>
    [Theory]
    [InlineData("backend", true)]
    [InlineData("payroll", false)]
    [Trait("S154", "RED")]
    public async Task Crash_BeforeTheAnswer_LeavesAFailureLineWith500(string host, bool development)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.AssertCrashReachesCallerAsync(client, AccessLog.ProbeRequest("crash", id), development);

        AccessLog.AssertCrashLine(await Lines(probe, id), 500, "crash", nameof(AccessLogProbeException));
    }

    /// <summary>
    /// K4: the error's type name stands beside <c>manifest_id</c> when the request has one.
    /// <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("backend", true)]
    [InlineData("payroll", false)]
    [Trait("S154", "RED")]
    public async Task Crash_WithAManifest_KeepsTheManifestIdBesideTheError(string host, bool development)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();
        var manifest = Guid.NewGuid();
        var request = AccessLog.ProbeRequest("crash-manifest", id);
        request.Headers.Add(AccessLogProbe.ManifestHeader, manifest.ToString());

        await AccessLog.AssertCrashReachesCallerAsync(client, request, development);

        AccessLog.AssertCrashLine(
            await Lines(probe, id), 500, "crash-manifest", nameof(AccessLogProbeException), manifest);
    }

    /// <summary>
    /// C-11. <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("payroll")]
    [Trait("S154", "RED")]
    public async Task Crash_AfterTheAnswerStarted_LeavesTheStatusThatWasSent(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.AssertBrokenStartedAnswerAsync(probe, client, AccessLog.ProbeRequest("crash-started", id), id);

        AccessLog.AssertCrashLine(
            await Lines(probe, id), AccessLogProbe.StartedStatus, "crash-started", nameof(AccessLogProbeException));
    }

    /// <summary>
    /// K4: a cancellation error while the client is still connected (a server call that timed out) is a crash, not
    /// "cancelled". <para><b>Red conditions</b> (RED): "expected 1 line, actual 0". Once the log exists, the named
    /// mutation M32 ("every cancellation error is cancelled") turns it red: expected "failure", actual "cancelled".</para>
    /// </summary>
    [Theory]
    [InlineData("backend", true)]
    [InlineData("payroll", false)]
    [Trait("S154", "RED")]
    public async Task Timeout_WhileTheClientIsConnected_IsAFailureWith500(string host, bool development)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.AssertCrashReachesCallerAsync(client, AccessLog.ProbeRequest("timeout", id), development);

        Assert.False(probe.For(id).AbortedAtThrow, "the client had gone: the test proved nothing");
        AccessLog.AssertCrashLine(await Lines(probe, id), 500, "timeout", nameof(TaskCanceledException));
    }

    /// <summary>
    /// K4: the same timeout after the answer started keeps the sent status.
    /// <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("payroll")]
    [Trait("S154", "RED")]
    public async Task Timeout_AfterTheAnswerStarted_IsAFailureWithTheSentStatus(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.AssertBrokenStartedAnswerAsync(
            probe, client, AccessLog.ProbeRequest("timeout-started", id), id);

        Assert.False(probe.For(id).AbortedAtThrow, "the client had gone: the test proved nothing");
        AccessLog.AssertCrashLine(
            await Lines(probe, id), AccessLogProbe.StartedStatus, "timeout-started", nameof(TaskCanceledException));
    }

    /// <summary>
    /// C-12. <para><b>Red conditions</b> (RED): "expected 1 line, actual 0". The named mutation M8 (write the line
    /// with the request's own cancellation token) turns it red the same way.</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("payroll")]
    [Trait("S154", "RED")]
    public async Task ClientGivesUp_BeforeTheAnswer_IsCancelledWithNoStatus(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.GiveUpBeforeTheAnswerAsync(probe, client, AccessLog.ProbeRequest("client-gone", id), id);

        var lines = await Lines(probe, id);
        Assert.True(probe.For(id).AbortedAtThrow, "the server never saw the client give up");
        AccessLog.AssertCancelledLine(lines, null, "client-gone");
    }

    /// <summary>
    /// C-12 and K4: given up after the answer started, the line holds the status that was sent.
    /// <para><b>Red conditions</b> (RED): "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("payroll")]
    [Trait("S154", "RED")]
    public async Task ClientGivesUp_AfterTheAnswerStarted_IsCancelledWithTheSentStatus(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.GiveUpAfterTheAnswerStartedAsync(client, AccessLog.ProbeRequest("client-gone-started", id));

        var lines = await Lines(probe, id);
        Assert.True(probe.For(id).AbortedAtThrow, "the server never saw the client give up");
        AccessLog.AssertCancelledLine(lines, AccessLogProbe.StartedStatus, "client-gone-started");
    }

    /// <summary>
    /// K4 (draft 2b): <c>cancelled</c> needs BOTH a cancellation error and a client that is gone. A broken connection
    /// that shows up as another error is <c>failure</c>. <para><b>Red conditions</b> (RED): "expected 1 line, actual
    /// 0". Once the log exists, "every aborted request is cancelled" turns it red: expected "failure", actual
    /// "cancelled".</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("payroll")]
    [Trait("S154", "RED")]
    public async Task ClientGone_WithAnErrorThatIsNotACancellation_IsAFailure(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        await AccessLog.GiveUpBeforeTheAnswerAsync(
            probe, client, AccessLog.ProbeRequest("client-gone-broken-connection", id), id);

        var lines = await Lines(probe, id);
        Assert.True(probe.For(id).AbortedAtThrow, "the server never saw the client give up");
        AccessLog.AssertCrashLine(lines, 500, "client-gone-broken-connection", nameof(IOException));
    }

    /// <summary>
    /// A request that succeeds is logged as before; it also proves the probe runs through the real log.
    /// <para><b>Guard</b>: mutation: remove <c>UseMiddleware&lt;AuditLoggingMiddleware&gt;()</c> from the host, and
    /// this fails with "expected 1 line, actual 0".</para>
    /// </summary>
    [Theory]
    [InlineData("backend")]
    [InlineData("payroll")]
    [Trait("S154", "GUARD")]
    public async Task NormalRequest_LeavesOneSuccessLine(string host)
    {
        var (client, probe) = hosts.Host(host);
        var id = Guid.NewGuid();

        using var response = await client.SendAsync(AccessLog.ProbeRequest("ok", id));
        Assert.Equal(200, (int)response.StatusCode);
        Assert.Equal("ok", await response.Content.ReadAsStringAsync());

        var line = AccessLog.Single(await Lines(probe, id));
        Assert.Equal(("success", (int?)200, (string?)null), (line.Result, line.HttpStatus, line.Details));
    }

    /// <summary>
    /// C-11: a log line that cannot be written never changes the answer, for a request that succeeds or one that
    /// crashes. The database refuses the line (a trigger), so no line exists afterwards.
    /// <para><b>Guard</b>: mutation: let a failed log write escape (no try/catch around the write on either path). The
    /// caller then gets the database error instead of its own answer.</para>
    /// </summary>
    [Theory]
    [InlineData("backend", true)]
    [InlineData("payroll", false)]
    [Trait("S154", "GUARD")]
    public async Task LogWriteThatFails_DoesNotChangeTheAnswer(string host, bool development)
    {
        var (client, probe) = hosts.Host(host);
        var normal = Guid.NewGuid();
        var crash = Guid.NewGuid();

        using var response = await client.SendAsync(AccessLog.ProbeRequest("logfail-ok", normal));
        Assert.Equal(200, (int)response.StatusCode);
        Assert.Equal("ok", await response.Content.ReadAsStringAsync());
        await AccessLog.AssertCrashReachesCallerAsync(
            client, AccessLog.ProbeRequest("logfail-crash", crash), development);

        Assert.Empty(await Lines(probe, normal));
        Assert.Empty(await Lines(probe, crash));
    }

    private Task<List<AccessLine>> Lines(AccessLogProbe probe, Guid id) =>
        AccessLog.LinesAsync(probe, hosts.ConnectionString, id);
}

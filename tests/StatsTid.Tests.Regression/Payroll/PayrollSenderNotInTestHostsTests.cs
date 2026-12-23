using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.RuleEngine.Api.Rules;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15311-T (P-9b) — no payroll test host runs the background sender, and the product host does.
///
/// <para><b>Why, in plain language.</b> A test host that keeps the sender would send other tests' queued messages
/// behind their backs, so a test could pass or fail by timing. And if the product forgot to start the sender,
/// nothing would ever reach payroll while every other test stayed green.</para>
///
/// <para><b>GATE, no database</b> (runs locally): the hosts are built with an address nobody answers.
/// <b>Mutations:</b> leave the sender in one test host; remove its registration from the product.</para>
/// </summary>
public sealed class PayrollSenderNotInTestHostsTests
{
    private const string Unreachable = "Host=localhost;Port=1;Database=na;Username=na;Password=na;Timeout=1;Command Timeout=1";

    private const string RemovalText = "typeof(PayrollDeliverySender)";

    [Fact]
    [Trait("S153", "GATE")]
    public void TheProductHost_RunsTheSender()
    {
        using var factory = new ProductHost();

        _ = factory.Services;

        Assert.Single(factory.Registered, d => d.ImplementationType == typeof(PayrollDeliverySender));
    }

    /// <summary>
    /// The product's client for the sender follows no redirect, so a page a redirect leads to can never count as payroll's
    /// yes (ruling 15311-c1). <b>Red conditions:</b> the default client follows redirects: "the sender's client follows
    /// redirects".
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public void TheProductsClientForTheSender_FollowsNoRedirect()
    {
        using var factory = new ProductHost();

        var handler = factory.Services.GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler(nameof(PayrollDeliverySender));
        while (handler is DelegatingHandler { InnerHandler: { } inner })
            handler = inner;

        var follows = handler switch
        {
            SocketsHttpHandler sockets => sockets.AllowAutoRedirect,
            HttpClientHandler client => client.AllowAutoRedirect,
            _ => throw new InvalidOperationException($"unexpected primary handler {handler.GetType()}"),
        };
        Assert.False(follows, "the sender's client follows redirects");
    }

    [Fact]
    [Trait("S153", "GATE")]
    public void TheRegressionPayrollHost_RunsNoSender()
    {
        using var factory = new PayrollHostFactory(Unreachable, new RuleRegistry().GetAll());

        var hosted = factory.Services.GetServices<IHostedService>();

        Assert.DoesNotContain(hosted, s => s is PayrollDeliverySender);
    }

    /// <summary>Found by search, so a payroll host added later is held to the same rule: every test file that
    /// builds a host from a public type of the payroll assembly names the sender's type, to remove it.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void EveryPayrollTestHost_FoundBySearch_NamesTheSenderToRemoveIt()
    {
        var payrollTypes = typeof(RetroactiveCorrectionService).Assembly.GetExportedTypes().Select(t => t.Name).ToHashSet();
        var hostShape = new Regex(@"(?::|\bnew)\s+(?:[\w.]+\.)?WebApplicationFactory<(\w+)>\s*(?:\(|\{|\r|\n|,)");

        var hostFiles = Directory
            .EnumerateFiles(Path.Combine(RepoRoot(), "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => hostShape.Matches(File.ReadAllText(f)).Any(m => payrollTypes.Contains(m.Groups[1].Value)))
            .ToList();

        var names = hostFiles.Select(Path.GetFileName).ToList();
        Assert.Contains("PayrollHostFactory.cs", names);
        Assert.Contains("PayrollHostValidateOnBuildTests.cs", names);
        var keepTheSender = hostFiles.Where(f => !File.ReadAllText(f).Contains(RemovalText)).Select(Path.GetFileName).ToList();
        Assert.Empty(keepTheSender);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StatsTid.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    /// <summary>The product's registrations as they stand, read before the product's background services are taken out so that
    /// nothing runs against the unreachable database.</summary>
    internal sealed class ProductHost : WebApplicationFactory<RetroactiveCorrectionService>
    {
        public IReadOnlyList<ServiceDescriptor> Registered { get; private set; } = Array.Empty<ServiceDescriptor>();

        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(cfg => cfg.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:EventStore"] = Unreachable,
                    ["Jwt:SigningKey"] = PayrollHostFactory.DevSigningKey,
                    ["Jwt:Issuer"] = "statstid",
                    ["Jwt:Audience"] = "statstid",
                    ["ServiceUrls:RuleEngine"] = "http://rule-engine.test",
                }));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Production);
            builder.ConfigureTestServices(services =>
            {
                var hosted = services.Where(d => d.ServiceType == typeof(IHostedService)).ToList();
                Registered = hosted;
                // Only the product's own services; the web server hosted service stays.
                foreach (var descriptor in hosted.Where(d => d.ImplementationType?.Assembly.GetName().Name?.StartsWith(
                             "StatsTid", StringComparison.Ordinal) == true))
                    services.Remove(descriptor);
            });
        }
    }
}

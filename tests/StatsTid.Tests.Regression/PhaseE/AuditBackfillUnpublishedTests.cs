using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Backend.Api.AuditMappers;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Audit;
using StatsTid.Infrastructure.AuditMappers;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Regression.PhaseE;

/// <summary>
/// S157 / TASK-15702 (QUAL-274), criterion 6 of REF: the audit rebuild also reads the outbox rows that are not published,
/// for every type that has a mapper and from every service (PLAN-s157 K4).
/// </summary>
[Trait("Category", "Docker")]
public sealed class AuditBackfillUnpublishedTests : IAsyncLifetime
{
    private AuditBackfillWorld _world = null!;

    public async Task InitializeAsync() => _world = await AuditBackfillWorld.StartAsync();

    public async Task DisposeAsync() => await _world.DisposeAsync();

    /// <summary>
    /// One row from the Backend (an organisation created) and one from the payroll service (a retroactive correction),
    /// both unpublished and therefore absent from <c>events</c>: after the rebuild each has its audit row, with the
    /// outbox row's id and its organisation.
    ///
    /// <para>RED. Red conditions: today the rebuild reads <c>events</c> only, so no row is written:
    /// <c>Assert.Equal() Failure: Collections differ</c>, expected the two rows, actual <c>[]</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task UnpublishedRowsFromBackendAndPayroll_GetTheirAuditRows()
    {
        var created = AuditBackfillWorld.OrganisationCreated();
        var correction = AuditBackfillWorld.Correction();
        var createdId = await _world.EnqueueAsync("backend-api", "org-" + AuditBackfillWorld.Org, created);
        var correctionId = await _world.EnqueueAsync("payroll", "employee-" + AuditBackfillWorld.Employee, correction);

        await _world.Service.RunAsync();

        Assert.Equal(
            new[]
            {
                (created.EventId, createdId, "OrganizationCreated", (string?)AuditBackfillWorld.Org),
                (correction.EventId, correctionId, "RetroactiveCorrectionRequested", (string?)AuditBackfillWorld.Org),
            },
            await _world.AuditRowsAsync());
    }
}

/// <summary>A small database for the audit rebuild: the existing test schemas, one organisation and one employee, and the
/// product's own rebuild service with the product's mappers for a Backend type and a payroll type.</summary>
internal sealed class AuditBackfillWorld : IAsyncDisposable
{
    public const string Org = "ORG_S157_AUDIT";
    public const string Employee = "emp_s157_audit";

    private Segmentation.TestFixtures.DockerHarness _harness = null!;
    private ServiceProvider _services = null!;

    public string ConnectionString => _harness.ConnectionString;
    public Outbox.RebuildLog Log { get; } = new();
    public AuditProjectionBackfillService Service => _services.GetRequiredService<AuditProjectionBackfillService>();

    public static async Task<AuditBackfillWorld> StartAsync(bool organisationMapperFails = false)
    {
        var world = new AuditBackfillWorld
        {
            _harness = await Segmentation.TestFixtures.DockerHarness.StartAsync(),
        };
        await Outbox.OutboxTestSchema.ApplyAsync(world.ConnectionString);
        await AuditProjectionTestSchema.ApplyAsync(world.ConnectionString);
        await world.ExecAsync(
            """
            INSERT INTO organizations (org_id, org_name, org_type, materialized_path)
            VALUES (@org, 'S157 audit', 'ORGANISATION', '/ORG_S157_AUDIT/');
            INSERT INTO users (user_id, username, password_hash, display_name, primary_org_id)
            VALUES (@emp, @emp, 'x', 'S157', @org)
            """, ("org", Org), ("emp", Employee));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(world.Log);
        services.AddSingleton(world._harness.Factory);
        services.AddSingleton<AuditProjectionRepository>();
        services.AddSingleton<IAuditProjectionMapperRegistry, AuditProjectionMapperRegistry>();
        services.AddSingleton<AuditProjectionBackfillService>();
        if (organisationMapperFails)
            services.AddSingleton<IAuditProjectionMapper<OrganizationCreated>, FailingOrganisationMapper>();
        else
            services.AddSingleton<IAuditProjectionMapper<OrganizationCreated>, OrganizationCreatedAuditMapper>();
        services.AddSingleton(new RegisteredAuditEventType(typeof(OrganizationCreated), nameof(OrganizationCreated)));
        services.AddSingleton<IAuditProjectionMapper<RetroactiveCorrectionRequested>, RetroactiveCorrectionRequestedAuditMapper>();
        services.AddSingleton(new RegisteredAuditEventType(
            typeof(RetroactiveCorrectionRequested), nameof(RetroactiveCorrectionRequested)));
        world._services = services.BuildServiceProvider();
        return world;
    }

    /// <summary>A second service over the same database and mappers, as a second Backend would be.</summary>
    public AuditProjectionBackfillService SecondService() =>
        ActivatorUtilities.CreateInstance<AuditProjectionBackfillService>(_services);

    private sealed class FailingOrganisationMapper : IAuditProjectionMapper<OrganizationCreated>
    {
        public AuditProjectionRowData Map(OrganizationCreated @event, AuditProjectionContext context) =>
            throw new InvalidOperationException("S157: the mapper fails");
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _harness.DisposeAsync();
    }

    public static OrganizationCreated OrganisationCreated() => new()
    {
        OrgId = Org,
        OrgName = "S157 audit",
        OrgType = "ORGANISATION",
        MaterializedPath = "/ORG_S157_AUDIT/",
        AgreementCode = "AC",
        OkVersion = "OK24",
    };

    public static RetroactiveCorrectionRequested Correction() => new()
    {
        EmployeeId = Employee,
        OriginalPeriodStart = new DateOnly(2026, 5, 1),
        OriginalPeriodEnd = new DateOnly(2026, 5, 31),
        AgreementCode = "AC",
        OkVersion = "OK26",
        Reason = "S157",
        CorrectedByActorId = "admin",
        CorrectionLineCount = 1,
        TotalDifferenceHours = 1m,
    };

    /// <summary>An unpublished outbox row, as a service's save leaves it. Returns its outbox id.</summary>
    public async Task<long> EnqueueAsync(string serviceId, string streamId, DomainEventBase evt)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO outbox_events (service_id, stream_id, event_id, event_type, event_payload)
            VALUES (@svc, @s, @id, @t, @p::jsonb) RETURNING outbox_id
            """, conn);
        cmd.Parameters.AddWithValue("svc", serviceId);
        cmd.Parameters.AddWithValue("s", streamId);
        cmd.Parameters.AddWithValue("id", evt.EventId);
        cmd.Parameters.AddWithValue("t", evt.EventType);
        cmd.Parameters.AddWithValue("p", NpgsqlDbType.Text, EventSerializer.Serialize(evt));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    public async Task<(Guid EventId, long OutboxId, string Type, string? Org)[]> AuditRowsAsync()
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT event_id, outbox_id, event_type, target_org_id FROM audit_projection ORDER BY outbox_id", conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<(Guid, long, string, string?)>();
        while (await reader.ReadAsync())
            rows.Add((reader.GetGuid(0), reader.GetInt64(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3)));
        return rows.ToArray();
    }

    public async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the text is a constant of the calling test; every value is a parameter
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }
}

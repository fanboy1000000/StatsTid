using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Exceptions;
using ReportingLineModel = StatsTid.SharedKernel.Models.ReportingLine;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S157 / TASK-15703 (contract K8). The refusal belongs to <c>AssignAsync</c> itself, so that every route that
/// assigns gets it, and it is a type of its own: the assigning routes answer an
/// <see cref="InvalidOperationException"/> with 400, and this one is a 409.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ApproverLineStartTooEarlyTests : IClassFixture<ApproverLineFixture>
{
    private readonly ApproverLineFixture _f;

    public ApproverLineStartTooEarlyTests(ApproverLineFixture fixture) => _f = fixture;

    /// <summary>
    /// <b>GATE.</b>
    /// <para><b>Red conditions.</b> Mutations: the type derives from <see cref="InvalidOperationException"/>
    /// ("Assert.False() Failure"); the check is made in the routes and not in the repository
    /// ("Assert.Throws() Failure: No exception was thrown").</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GATE")]
    public async Task TheRepositoryItselfRefusesATooEarlyStart_WithItsOwnType()
    {
        Assert.False(typeof(InvalidOperationException)
            .IsAssignableFrom(typeof(ReportingLineStartTooEarlyException)));

        const string person = "s157ag_p1", a = "s157ag_a1", c = "s157ag_c1";
        await _f.SeedPeopleAsync(person, a, c);
        await _f.Base.SeedLineAsync(person, a);
        var db = new DbConnectionFactory(_f.Base.ConnectionString);
        var lines = new ReportingLineRepository(db, new ManagerVikarRepository(db));
        await lines.RemoveAsync(1, person, "PRIMARY", closeDate: ApproverLineFixture.Today);

        await Assert.ThrowsAsync<ReportingLineStartTooEarlyException>(() => lines.AssignAsync(null,
            new ReportingLineModel
            {
                ReportingLineId = Guid.Empty,
                EmployeeId = person,
                ManagerId = c,
                OrganisationId = ApproverLineFixture.Org,
                Relationship = "PRIMARY",
                EffectiveFrom = ApproverLineFixture.Today.AddDays(-1),
                Source = "MANUAL",
                Version = 0,
                CreatedBy = "TEST",
            }));
        Assert.Equal($"PRIMARY {a} 2026-01-01..2026-03-20", await _f.LinesAsync(person));
    }
}

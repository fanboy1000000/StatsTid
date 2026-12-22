using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Validation;

/// <summary>
/// S152 / TASK-15230 (AC-13): who may edit an agreement's quotas. The ACTIVE version may; when none is ACTIVE,
/// any DRAFT may; an ARCHIVED one never. The flag and the writes that use the rule are proved by the
/// Docker-gated <c>AgreementQuota*Tests</c>.
/// </summary>
public class AgreementQuotaEditRuleTests
{
    /// <summary>
    /// The first status is the asked row's, the rest are the other versions of the key.
    /// <para><b>Red conditions</b> (mutation): answer "not ACTIVE" with "true": the ARCHIVED row with no ACTIVE
    /// fails; ignore the ACTIVE row: the DRAFT beside it fails.</para>
    /// </summary>
    [Theory]
    [InlineData(true, "DRAFT")]
    [InlineData(true, "DRAFT", "DRAFT")]
    [InlineData(true, "DRAFT", "ARCHIVED")]
    [InlineData(true, "ACTIVE")]
    [InlineData(true, "ACTIVE", "DRAFT", "ARCHIVED")]
    [InlineData(false, "DRAFT", "ACTIVE")]
    [InlineData(false, "ARCHIVED", "ACTIVE")]
    [InlineData(false, "ARCHIVED", "DRAFT")]
    [InlineData(false, "ARCHIVED")]
    public void Decide_ActiveElseAnyDraft_NeverArchived(bool mayEdit, params string[] statuses)
    {
        var versions = statuses.Select(s => (Guid.NewGuid(), Enum.Parse<AgreementConfigStatus>(s))).ToList();
        Guid? active = versions.Where(v => v.Item2 == AgreementConfigStatus.ACTIVE).Select(v => (Guid?)v.Item1).SingleOrDefault();

        Assert.Equal((mayEdit, active), AgreementQuotaEditRule.Decide(versions[0].Item1, versions));
        versions.Reverse();
        Assert.Equal((mayEdit, active), AgreementQuotaEditRule.Decide(versions[^1].Item1, versions));
    }
}

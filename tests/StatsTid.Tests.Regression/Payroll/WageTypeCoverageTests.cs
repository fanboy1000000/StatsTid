using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S152 TASK-15220-T (REF AC-17) - every time type an agreement can produce at an OK version has a payroll code there.
///
/// <para><b>Where the list comes from</b> (never from the seed or a copied list): the absence codes of
/// <see cref="AbsenceClassification"/> (the vocabulary the Skema save accepts), with the child's sick-day codes
/// limited to those the OK version offers (<c>ChildSickCodesOffered</c>); plus every time type the rules themselves
/// put on a line when run on each agreement's configuration with every optional rule switched on. The switches
/// (on-call, call-in, travel, flex cap paid 1:1) are configuration an administrator can publish for any agreement, so
/// "can produce" counts them on.</para>
///
/// <para>A code "exists" when the general (no position) mapping covers a day of the version, the lookup a person
/// without a position gets. Docker-gated: CI-pending, never run locally.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class WageTypeCoverageTests : IClassFixture<WageTypeCoverageTests.Schema>
{
    private readonly Schema _schema;

    public WageTypeCoverageTests(Schema schema) => _schema = schema;

    public sealed class Schema : IAsyncLifetime
    {
        private TestFixtures.DockerHarness _harness = null!;

        public string ConnectionString => _harness.ConnectionString;

        public async Task InitializeAsync()
        {
            _harness = await TestFixtures.DockerHarness.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        }

        public async Task DisposeAsync() => await _harness.DisposeAsync();
    }

    private static readonly (string OkVersion, DateOnly Day)[] Versions =
        { ("OK24", new DateOnly(2025, 6, 4)), ("OK26", new DateOnly(2026, 6, 3)) }; // both Wednesdays

    public static IEnumerable<object[]> AcVariantCases() => Cases(a => a is "AC_RESEARCH" or "AC_TEACHING");

    public static IEnumerable<object[]> OtherAgreementCases() => Cases(a => a is not ("AC_RESEARCH" or "AC_TEACHING"));

    private static IEnumerable<object[]> Cases(Func<string, bool> agreements)
    {
        foreach (var (ok, day) in Versions)
            foreach (var agreement in CentralAgreementConfigs.GetSupportedAgreements(ok).Where(agreements))
                foreach (var timeType in AbsenceCodes(agreement, ok).Concat(RuleTimeTypes(agreement, ok, day))
                             .Distinct().OrderBy(t => t, StringComparer.Ordinal))
                    yield return new object[] { agreement, ok, timeType };
    }

    private static IEnumerable<string> AbsenceCodes(string agreement, string okVersion)
    {
        var childSick = DefaultEntitlementConfigs.GetConfigsForAgreement(agreement, okVersion)
            .Single(c => c.EntitlementType == "CHILD_SICK");
        var offered = DefaultEntitlementConfigs.ChildSickCodesOffered(childSick);
        return AbsenceClassification.InDeclarationOrder.Select(kv => kv.Key)
            .Where(code => !DefaultEntitlementConfigs.ChildSickCodes.Contains(code) || offered.Contains(code));
    }

    /// <summary>The time types on the lines of every rule, keyed by rule id, for one agreement and version.</summary>
    private static Dictionary<string, List<string>> RuleLines(string agreement, string okVersion, DateOnly day)
    {
        var node = JsonSerializer.SerializeToNode(CentralAgreementConfigs.GetConfig(agreement, okVersion))!.AsObject();
        node["OnCallDutyEnabled"] = true;
        node["CallInWorkEnabled"] = true;
        node["TravelTimeEnabled"] = true;
        node["FlexPlusCapHours"] = 0m;
        node["FlexAboveCapAction"] = "PAY_1_1";
        var config = node.Deserialize<AgreementRuleConfig>()!;

        var profile = new EmploymentProfile
        {
            EmployeeId = "COVERAGE",
            AgreementCode = agreement,
            OkVersion = okVersion,
            EmploymentCategory = "Standard",
            PartTimeFraction = 1.0m,
            OrgId = "COVERAGE",
        };
        var entries = new[] { null, "ON_CALL", "CALL_IN", "TRAVEL_WORK", "TRAVEL_NON_WORK" }
            .Select(activity => new TimeEntry
            {
                EmployeeId = "COVERAGE",
                Date = day,
                Hours = 4m,
                ActivityType = activity,
                AgreementCode = agreement,
                OkVersion = okVersion,
            })
            .ToList();

        var registry = new RuleRegistry();
        var lines = registry.GetAvailableRules(okVersion)
            .Where(id => id != AbsenceRule.RuleId && id != FlexBalanceRule.RuleId)
            .ToDictionary(id => id, id =>
            {
                var result = registry.Evaluate(id, profile, entries, day, day, config);
                Assert.True(result.Success, $"{id}: {result.ErrorMessage}");
                return result.LineItems.Select(l => l.TimeType).ToList();
            });
        var flex = registry.EvaluateFlexBalanceWithPayout(profile, entries, [], day, day, 1000m, config);
        lines[FlexBalanceRule.RuleId] = flex.Payouts.Select(l => l.TimeType).ToList();
        return lines;
    }

    private static IEnumerable<string> RuleTimeTypes(string agreement, string okVersion, DateOnly day) =>
        RuleLines(agreement, okVersion, day).Values.SelectMany(v => v);

    /// <summary>
    /// The derivation is not vacuous: the norm, on-call, call-in, travel and flex rules each put at least one line out,
    /// so their time types are in the lists below (the supplement and overtime rules answer with no lines in this
    /// stage, ADR-043 D2).
    ///
    /// <para><b>Guard conditions.</b> Passes today. Mutation: leave one activity type out of the derivation's entries:
    /// that rule produces nothing and its <c>Assert.NotEmpty</c> trips.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GUARD")]
    [InlineData("AC_RESEARCH", "OK26")]
    [InlineData("HK", "OK24")]
    public void TheRuleDerivation_ReachesEveryRuleThatPaysLines(string agreement, string okVersion)
    {
        var lines = RuleLines(agreement, okVersion, Versions.Single(v => v.OkVersion == okVersion).Day);

        foreach (var ruleId in new[]
                 {
                     NormCheckRule.RuleId, OnCallDutyRule.RuleId, CallInWorkRule.RuleId, TravelTimeRule.RuleId, FlexBalanceRule.RuleId,
                 })
            Assert.NotEmpty(lines[ruleId]);
    }

    /// <summary>
    /// <c>AC_RESEARCH</c> and <c>AC_TEACHING</c>, one case per time type.
    ///
    /// <para><b>Red conditions.</b> Today 20 cases fail (five time types: parental leave, special holiday allowance,
    /// flex payout, on-call duty, call-in work; two OK versions; two agreements), each with "Assert.Equal() Failure"
    /// showing the message "no pay code: AGREEMENT/OKnn/TIME_TYPE" in the actual list; the other cases pass.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [MemberData(nameof(AcVariantCases))]
    public async Task AcVariants_EveryProducibleTimeType_HasAPayCode(string agreement, string okVersion, string timeType) =>
        await AssertCoveredAsync(agreement, okVersion, timeType);

    /// <summary>
    /// AC, HK and PROSA: the same rule.
    ///
    /// <para><b>Guard conditions.</b> Passes today. Mutation: delete an HK code from the seed (for example
    /// <c>('CALL_IN_WORK', …, 'OK26', 'HK', …)</c> in <c>init.sql</c>): that case fails and names HK, the version and
    /// the time type.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GUARD")]
    [MemberData(nameof(OtherAgreementCases))]
    public async Task OtherAgreements_EveryProducibleTimeType_HasAPayCode(string agreement, string okVersion, string timeType) =>
        await AssertCoveredAsync(agreement, okVersion, timeType);

    private async Task AssertCoveredAsync(string agreement, string okVersion, string timeType)
    {
        var day = Versions.Single(v => v.OkVersion == okVersion).Day;
        await using var conn = new NpgsqlConnection(_schema.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*) FROM wage_type_mappings
            WHERE time_type = @t AND ok_version = @ok AND agreement_code = @a AND position = ''
              AND effective_from <= @d AND (effective_to IS NULL OR effective_to > @d)
            """, conn);
        cmd.Parameters.AddWithValue("t", timeType);
        cmd.Parameters.AddWithValue("ok", okVersion);
        cmd.Parameters.AddWithValue("a", agreement);
        cmd.Parameters.AddWithValue("d", day);
        var missing = (long)(await cmd.ExecuteScalarAsync())! == 0
            ? new[] { $"no pay code: {agreement}/{okVersion}/{timeType}" }
            : Array.Empty<string>();

        Assert.Equal(Array.Empty<string>(), missing);
    }
}

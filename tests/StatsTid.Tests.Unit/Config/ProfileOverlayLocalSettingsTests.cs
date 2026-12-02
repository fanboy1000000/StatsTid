using System.Globalization;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Config;

/// <summary>
/// S150 TASK-15011-T (P-6, REF:167; R-D19) - the institution's eighteen local flex settings reach the resolved
/// configuration, member by member, from the local profile only.
///
/// <para>
/// <b>In plain language.</b> An institution's local profile can set eighteen things that the pay engine will start
/// reading in a later wave: how flex is settled, the caps, what happens above a cap and at leaving, the office hours
/// (a start and an end for each weekday) and how a paid absence is credited. Every month payroll freezes carries the
/// configuration it was calculated under, so these settings must travel with it now, before anything computes with
/// them. Nine members of the resolved configuration hold them (the ten office-hours columns become one list). Each
/// fact below takes a profile, runs the one place that layers a profile on top of the agreement's configuration
/// (<c>ConfigResolutionService.ApplyProfileOverlay</c>, reached by reflection as <see cref="ProfileResolutionTests"/>
/// does, with no database) and checks what came out.
/// </para>
///
/// <para>
/// <b>Why every value is different.</b> Two of the nine (the settlement period and the cap-test period) may only hold
/// <c>MONTH</c> in the database, so a fixture built from database-valid values could not tell them apart: an overlay
/// that copied one column into the other member would pass. These facts are in memory, so each of the nine gets its
/// own value (R-D19), and a fact that sets one column asserts that the other eight members stayed empty.
/// </para>
///
/// <para>
/// <b>Expected values come from the spec</b> (REF:167: "overlaid from the local profile only"; the profile's NULL means
/// "not set"; <c>OfficeHours</c> is one window per weekday that has both a start and an end), never from a run.
/// Kind <b>N</b> for every fact: they name members TASK-15010 created. Each one's red is a task-local mutation of the
/// overlay (<c>15011-T/L-1</c> ... <c>L-4</c>), listed on the fact.
/// </para>
/// </summary>
public sealed class ProfileOverlayLocalSettingsTests
{
    /// <summary>The nine members of the resolved configuration, in the order the overlay copies them.</summary>
    private static readonly string[] Members =
    [
        nameof(AgreementRuleConfig.FlexSettlementPeriod),
        nameof(AgreementRuleConfig.FlexCapTestPeriod),
        nameof(AgreementRuleConfig.FlexPlusCapHours),
        nameof(AgreementRuleConfig.FlexMinusCapHours),
        nameof(AgreementRuleConfig.FlexDailyCreditCapHours),
        nameof(AgreementRuleConfig.FlexAboveCapAction),
        nameof(AgreementRuleConfig.FlexLeavingAction),
        nameof(AgreementRuleConfig.OfficeHours),
        nameof(AgreementRuleConfig.PaidAbsenceCreditBasis),
    ];

    /// <summary>The eighteen profile columns the nine members are read from (the ten office-hours columns are five weekday pairs).</summary>
    private static readonly string[] Columns =
    [
        nameof(LocalAgreementProfile.FlexSettlementPeriod),
        nameof(LocalAgreementProfile.FlexCapTestPeriod),
        nameof(LocalAgreementProfile.FlexPlusCapHours),
        nameof(LocalAgreementProfile.FlexMinusCapHours),
        nameof(LocalAgreementProfile.FlexDailyCreditCapHours),
        nameof(LocalAgreementProfile.FlexAboveCapAction),
        nameof(LocalAgreementProfile.FlexLeavingAction),
        nameof(LocalAgreementProfile.OfficeHoursMonStart), nameof(LocalAgreementProfile.OfficeHoursMonEnd),
        nameof(LocalAgreementProfile.OfficeHoursTueStart), nameof(LocalAgreementProfile.OfficeHoursTueEnd),
        nameof(LocalAgreementProfile.OfficeHoursWedStart), nameof(LocalAgreementProfile.OfficeHoursWedEnd),
        nameof(LocalAgreementProfile.OfficeHoursThuStart), nameof(LocalAgreementProfile.OfficeHoursThuEnd),
        nameof(LocalAgreementProfile.OfficeHoursFriStart), nameof(LocalAgreementProfile.OfficeHoursFriEnd),
        nameof(LocalAgreementProfile.PaidAbsenceCreditBasis),
    ];

    private static readonly AgreementRuleConfig Central = new()
    {
        AgreementCode = "HK",
        OkVersion = "OK26",
        WeeklyNormHours = 37.0m,
        HasOvertime = true,
        HasMerarbejde = false,
        MaxFlexBalance = 80m,
        EveningSupplementEnabled = true,
        NightSupplementEnabled = true,
        WeekendSupplementEnabled = true,
        HolidaySupplementEnabled = true,
    };

    // ─── the value each member is given: pairwise different ───

    private const string SettlementPeriod = "SETTLEMENT_PERIOD_VALUE";
    private const string CapTestPeriod = "CAP_TEST_PERIOD_VALUE";
    private const decimal PlusCap = 11.25m;
    private const decimal MinusCap = 22.5m;
    private const decimal DailyCreditCap = 3.75m;
    private const string AboveCapAction = "ABOVE_CAP_ACTION_VALUE";
    private const string LeavingAction = "LEAVING_ACTION_VALUE";
    private const string CreditBasis = "CREDIT_BASIS_VALUE";

    /// <summary>One weekday's window, each different from every other weekday's (start and end both).</summary>
    private static readonly OfficeHoursWindow[] ExpectedWindows =
    [
        new(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(16, 0)),
        new(DayOfWeek.Tuesday, new TimeOnly(8, 30), new TimeOnly(16, 30)),
        new(DayOfWeek.Wednesday, new TimeOnly(9, 0), new TimeOnly(17, 0)),
        new(DayOfWeek.Thursday, new TimeOnly(7, 0), new TimeOnly(15, 0)),
        new(DayOfWeek.Friday, new TimeOnly(7, 30), new TimeOnly(12, 30)),
    ];

    /// <summary>What the member must hold when its column(s) are set, as the text <see cref="Render"/> gives it.</summary>
    private static string Expected(string member) => member switch
    {
        nameof(AgreementRuleConfig.FlexSettlementPeriod) => SettlementPeriod,
        nameof(AgreementRuleConfig.FlexCapTestPeriod) => CapTestPeriod,
        nameof(AgreementRuleConfig.FlexPlusCapHours) => Render(PlusCap),
        nameof(AgreementRuleConfig.FlexMinusCapHours) => Render(MinusCap),
        nameof(AgreementRuleConfig.FlexDailyCreditCapHours) => Render(DailyCreditCap),
        nameof(AgreementRuleConfig.FlexAboveCapAction) => AboveCapAction,
        nameof(AgreementRuleConfig.FlexLeavingAction) => LeavingAction,
        nameof(AgreementRuleConfig.OfficeHours) => Render(ExpectedWindows),
        nameof(AgreementRuleConfig.PaidAbsenceCreditBasis) => CreditBasis,
        _ => throw new ArgumentOutOfRangeException(nameof(member), member, "not one of the nine"),
    };

    private static string Read(AgreementRuleConfig config, string member) => Render(
        typeof(AgreementRuleConfig).GetProperty(member)!.GetValue(config));

    /// <summary>A comparable text for a member's value: <c>null</c> for null, the invariant text for a number, the windows in order.</summary>
    private static string Render(object? value) => value switch
    {
        null => "null",
        decimal d => d.ToString(CultureInfo.InvariantCulture),
        IEnumerable<OfficeHoursWindow> windows => string.Join("; ", windows.Select(w => $"{w.Day} {w.Start:HH:mm}-{w.End:HH:mm}")),
        _ => value.ToString()!,
    };

    /// <summary>A profile with exactly <paramref name="members"/> set (a member's columns: all ten office-hours columns for <c>OfficeHours</c>).</summary>
    private static LocalAgreementProfile Profile(params string[] members)
    {
        bool Has(string member) => members.Contains(member, StringComparer.Ordinal);
        var office = Has(nameof(AgreementRuleConfig.OfficeHours));
        return new()
        {
            ProfileId = Guid.NewGuid(),
            OrgId = "STY01",
            AgreementCode = "HK",
            OkVersion = "OK26",
            EffectiveFrom = new DateOnly(2026, 1, 5), // Monday
            FlexSettlementPeriod = Has(nameof(AgreementRuleConfig.FlexSettlementPeriod)) ? SettlementPeriod : null,
            FlexCapTestPeriod = Has(nameof(AgreementRuleConfig.FlexCapTestPeriod)) ? CapTestPeriod : null,
            FlexPlusCapHours = Has(nameof(AgreementRuleConfig.FlexPlusCapHours)) ? PlusCap : null,
            FlexMinusCapHours = Has(nameof(AgreementRuleConfig.FlexMinusCapHours)) ? MinusCap : null,
            FlexDailyCreditCapHours = Has(nameof(AgreementRuleConfig.FlexDailyCreditCapHours)) ? DailyCreditCap : null,
            FlexAboveCapAction = Has(nameof(AgreementRuleConfig.FlexAboveCapAction)) ? AboveCapAction : null,
            FlexLeavingAction = Has(nameof(AgreementRuleConfig.FlexLeavingAction)) ? LeavingAction : null,
            OfficeHoursMonStart = office ? ExpectedWindows[0].Start : null,
            OfficeHoursMonEnd = office ? ExpectedWindows[0].End : null,
            OfficeHoursTueStart = office ? ExpectedWindows[1].Start : null,
            OfficeHoursTueEnd = office ? ExpectedWindows[1].End : null,
            OfficeHoursWedStart = office ? ExpectedWindows[2].Start : null,
            OfficeHoursWedEnd = office ? ExpectedWindows[2].End : null,
            OfficeHoursThuStart = office ? ExpectedWindows[3].Start : null,
            OfficeHoursThuEnd = office ? ExpectedWindows[3].End : null,
            OfficeHoursFriStart = office ? ExpectedWindows[4].Start : null,
            OfficeHoursFriEnd = office ? ExpectedWindows[4].End : null,
            PaidAbsenceCreditBasis = Has(nameof(AgreementRuleConfig.PaidAbsenceCreditBasis)) ? CreditBasis : null,
            CreatedBy = "test",
            CreatedAt = DateTime.UtcNow,
            Version = 1,
        };
    }

    private static AgreementRuleConfig Overlay(LocalAgreementProfile profile, AgreementRuleConfig? central = null) =>
        ProfileResolutionTests.InvokeApplyProfileOverlay(central ?? Central, profile);

    public static TheoryData<string> NineMembers() => new(Members);

    /// <summary>
    /// <b>N (Unit).</b> A profile with only this member's column(s) set yields that member with the profile's value, and
    /// the other eight members stay null. Expected from REF:167 (local profile only, each member from its own column).
    /// <para><b>Red conditions (mutations).</b> <c>15011-T/L-1</c>: the overlay drops <c>FlexMinusCapHours</c> (it is left
    /// out of the rebuilt configuration): the <c>FlexMinusCapHours</c> case fails with "expected 22.5, got null".
    /// <c>15011-T/L-2</c>: the overlay copies <c>FlexCapTestPeriod</c> from the profile's settlement period: the
    /// <c>FlexSettlementPeriod</c> case fails because <c>FlexCapTestPeriod</c> is not null, and the <c>FlexCapTestPeriod</c>
    /// case fails with "expected CAP_TEST_PERIOD_VALUE, got null". <c>15011-T/L-3</c>: the office-hours builder skips
    /// Friday: the <c>OfficeHours</c> case fails (four windows, not five).</para>
    /// </summary>
    [Theory]
    [MemberData(nameof(NineMembers))]
    public void AProfileWithOnlyThisMember_YieldsThatMember_AndNoOtherMemberMoves(string member)
    {
        var resolved = Overlay(Profile(member));

        Assert.Equal(Expected(member), Read(resolved, member));
        foreach (var other in Members.Where(m => m != member))
            Assert.True(Read(resolved, other) == "null", $"{other} moved when only {member} was set: {Read(resolved, other)}");
    }

    /// <summary>
    /// <b>N (Unit).</b> A profile whose column for this member is null leaves the member null (REF:167: NULL is "not set"),
    /// while the other eight members, all set on the profile, hold their own values.
    /// <para><b>Red conditions (mutations).</b> Under <c>15011-T/L-1</c> (<c>FlexMinusCapHours</c> dropped) every case but the
    /// <c>FlexMinusCapHours</c> one fails on "the other eight hold their values" (that member comes out null); that case's own null
    /// assertion holds. Under <c>L-2</c> and <c>L-3</c> the cases whose "other eight" include the broken member fail. This fact
    /// carries no base value, so it stays green under <c>L-4</c> (the local-only fact below turns red).</para>
    /// </summary>
    [Theory]
    [MemberData(nameof(NineMembers))]
    public void AProfileWithThisMemberNull_LeavesItNull_WhileTheOtherEightAreCopied(string member)
    {
        var resolved = Overlay(Profile(Members.Where(m => m != member).ToArray()));

        Assert.Equal("null", Read(resolved, member));
        foreach (var other in Members.Where(m => m != member))
            Assert.Equal(Expected(other), Read(resolved, other));
    }

    /// <summary>
    /// <b>N (Unit).</b> All nine set at once: each member holds its own value (pairwise different, R-D19), and
    /// <c>OfficeHours</c> is five windows, Monday to Friday, each with its own start and end.
    /// <para><b>Red conditions.</b> Any overlay that copies one column into another member (L-2) or leaves out a member (L-1)
    /// or a weekday (L-3) fails the member's own assertion.</para>
    /// </summary>
    [Fact]
    public void AllNineSet_EachMemberHoldsItsOwnValue()
    {
        var resolved = Overlay(Profile(Members));

        Assert.Multiple(Members.Select<string, Action>(member => () => Assert.Equal(Expected(member), Read(resolved, member))).ToArray());
        var windows = Assert.IsAssignableFrom<IReadOnlyList<OfficeHoursWindow>>(resolved.OfficeHours);
        Assert.Equal(ExpectedWindows, windows.ToArray());
    }

    /// <summary>
    /// <b>N (Unit).</b> One weekday's pair (Wednesday) yields exactly one window, for Wednesday, with its start and end; the
    /// other four weekdays add nothing. The ten office-hours columns are five independent pairs.
    /// <para><b>Red conditions.</b> A builder that reads Wednesday's pair from another weekday's columns yields no window (those are
    /// null) and fails <c>Assert.Single</c>; one that labels the window with another weekday fails the equality. No mutation of its
    /// own was run (L-3 is covered by the five-window facts).</para>
    /// </summary>
    [Fact]
    public void OneWeekdayPair_YieldsOneWindowForThatWeekday()
    {
        var profile = new LocalAgreementProfile
        {
            ProfileId = Guid.NewGuid(),
            OrgId = "STY01",
            AgreementCode = "HK",
            OkVersion = "OK26",
            EffectiveFrom = new DateOnly(2026, 1, 5),
            OfficeHoursWedStart = new TimeOnly(9, 0),
            OfficeHoursWedEnd = new TimeOnly(17, 0),
            CreatedBy = "test",
            CreatedAt = DateTime.UtcNow,
            Version = 1,
        };

        var resolved = Overlay(profile);

        var window = Assert.Single(resolved.OfficeHours!);
        Assert.Equal(new OfficeHoursWindow(DayOfWeek.Wednesday, new TimeOnly(9, 0), new TimeOnly(17, 0)), window);
    }

    /// <summary>
    /// <b>N (Unit).</b> The configuration is "local only" (REF:167). A base configuration that somehow holds a value for each of
    /// the nine is not inherited: over a profile that sets none of them, all nine come out null. Nothing falls back to the
    /// central or the position-override layer for these members.
    /// <para><b>Red conditions (mutation).</b> <c>15011-T/L-4</c>: the overlay copies <c>FlexPlusCapHours</c> as
    /// <c>profile.FlexPlusCapHours ?? baseConfig.FlexPlusCapHours</c>; the <c>FlexPlusCapHours</c> assertion fails with
    /// "expected null, got 99.5".</para>
    /// </summary>
    [Fact]
    public void ABaseConfigurationValue_IsNotInherited_TheNineAreLocalOnly()
    {
        var baseWithValues = new AgreementRuleConfig
        {
            AgreementCode = "HK",
            OkVersion = "OK26",
            WeeklyNormHours = 37.0m,
            HasOvertime = true,
            HasMerarbejde = false,
            MaxFlexBalance = 80m,
            EveningSupplementEnabled = true,
            NightSupplementEnabled = true,
            WeekendSupplementEnabled = true,
            HolidaySupplementEnabled = true,
            FlexSettlementPeriod = "BASE_SETTLEMENT",
            FlexCapTestPeriod = "BASE_CAP_TEST",
            FlexPlusCapHours = 99.5m,
            FlexMinusCapHours = 98.5m,
            FlexDailyCreditCapHours = 97.5m,
            FlexAboveCapAction = "BASE_ABOVE",
            FlexLeavingAction = "BASE_LEAVING",
            OfficeHours = [new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(1, 0), new TimeOnly(2, 0))],
            PaidAbsenceCreditBasis = "BASE_BASIS",
        };

        var resolved = Overlay(Profile(), baseWithValues);

        Assert.Multiple(Members.Select<string, Action>(member => () => Assert.Equal("null", Read(resolved, member))).ToArray());
    }

    /// <summary>
    /// <b>N (Unit).</b> The central configuration carries none of the nine (REF:167, "local only"): every compiled central
    /// configuration (every agreement of OK24 and OK26) has all nine null, and the overlay of a profile that sets none leaves
    /// them null.
    /// <para><b>Red conditions.</b> A compiled central configuration that set one of the nine (say a default
    /// <c>FlexPlusCapHours</c> on <c>CentralAgreementConfigs</c>) fails the "carries none" assertion for that agreement and member.</para>
    /// </summary>
    [Fact]
    public void TheCompiledCentralConfigurations_CarryNoneOfTheNine()
    {
        var checkedConfigs = 0;
        foreach (var okVersion in new[] { "OK24", "OK26" })
        foreach (var code in CentralAgreementConfigs.GetSupportedAgreements(okVersion))
        {
            var central = CentralAgreementConfigs.GetConfig(code, okVersion);
            foreach (var member in Members)
                Assert.True(Read(central, member) == "null", $"{code}/{okVersion} carries {member}: {Read(central, member)}");
            var resolved = Overlay(Profile(), central);
            foreach (var member in Members)
                Assert.True(Read(resolved, member) == "null", $"{code}/{okVersion} resolved with {member}: {Read(resolved, member)}");
            checkedConfigs++;
        }
        Assert.True(checkedConfigs > 0, "no compiled central configuration was checked");
    }

    /// <summary>
    /// The four members the overlay legitimately replaces from a profile column (<c>ConfigResolutionService.ApplyProfileOverlay</c>
    /// sets each to the profile's value when the column is set, else keeps the base's: the profile's weekly norm, flex cap, overtime
    /// cap and pre-approval flag). Every other member is carried from the base, except the nine local-only ones, which come from the
    /// profile alone.
    /// </summary>
    private static readonly string[] ReplacedFromAProfileColumn =
    [
        nameof(AgreementRuleConfig.WeeklyNormHours),
        nameof(AgreementRuleConfig.MaxFlexBalance),
        nameof(AgreementRuleConfig.MaxOvertimeHoursPerPeriod),
        nameof(AgreementRuleConfig.OvertimeRequiresPreApproval),
    ];

    /// <summary>
    /// <b>N (Unit), R-5a-77.</b> The overlay carries EVERY member of the configuration (the model of
    /// <c>PositionOverrideMergeCompletenessTests</c>). A base configuration has every public member set to its own non-default value
    /// (pairwise different where the type allows: a number or text per member, so a member copied from another is caught); the nine
    /// local-only members are set on it too, so inheriting one would show. (1) Over a profile that sets nothing, the result equals the
    /// base on every member except the nine, which are null. (2) Over a profile that sets the four columns the overlay replaces
    /// (<see cref="ReplacedFromAProfileColumn"/>), exactly those four take the profile's values and every other member still equals
    /// the base. <c>ApplyProfileOverlay</c> rebuilds the configuration member by member, so a member added later and forgotten there
    /// comes out as its default and turns this red.
    /// <para><b>Red conditions (mutation).</b> <c>15011-T/L-21</c>: the rebuild drops <c>MinimumRestHours = baseConfig.MinimumRestHours</c>
    /// (a member that is none of the nine): part (1) fails with "The overlay changed: MinimumRestHours".</para>
    /// </summary>
    [Fact]
    public void TheOverlay_CarriesEveryMember_ExceptTheNineLocalOnlyOnes()
    {
        var all = typeof(AgreementRuleConfig).GetProperties();
        var defaults = (AgreementRuleConfig)Activator.CreateInstance(typeof(AgreementRuleConfig), nonPublic: true)!;
        var baseConfig = (AgreementRuleConfig)Activator.CreateInstance(typeof(AgreementRuleConfig), nonPublic: true)!;
        for (var i = 0; i < all.Length; i++)
        {
            var property = all[i];
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object value;
            if (property.Name == nameof(AgreementRuleConfig.OfficeHours))
                value = new[] { new OfficeHoursWindow(DayOfWeek.Monday, new TimeOnly(1, 0), new TimeOnly(2, 0)) };
            else if (type == typeof(string)) value = $"V{i}_{property.Name}";
            else if (type == typeof(bool)) value = !(property.GetValue(defaults) is true);
            else if (type == typeof(int)) value = 1000 + i;
            else if (type == typeof(decimal)) value = 100.5m + i;
            else if (type == typeof(NormModel)) value = Enum.GetValues<NormModel>().First(v => !v.Equals(property.GetValue(defaults)));
            else throw new InvalidOperationException($"No non-default value for {property.Name} ({property.PropertyType.Name}).");
            property.SetMethod!.Invoke(baseConfig, [value]);
            Assert.False(Equals(property.GetValue(defaults), property.GetValue(baseConfig)), $"The base must be non-default on {property.Name}.");
        }

        var nothing = Overlay(Profile(), baseConfig);
        var differs = all.Where(p => !Members.Contains(p.Name) && !Equals(p.GetValue(baseConfig), p.GetValue(nothing))).Select(p => p.Name).ToList();
        Assert.True(differs.Count == 0, "The overlay changed: " + string.Join(", ", differs));
        foreach (var member in Members)
            Assert.True(Read(nothing, member) == "null", $"The local-only member {member} was inherited: {Read(nothing, member)}");

        var withFour = new LocalAgreementProfile
        {
            ProfileId = Guid.NewGuid(),
            OrgId = "STY01",
            AgreementCode = "HK",
            OkVersion = "OK26",
            EffectiveFrom = new DateOnly(2026, 1, 5),
            WeeklyNormHours = 7.77m,
            MaxFlexBalance = 66.6m,
            MaxOvertimeHoursPerPeriod = 5.55m,
            OvertimeRequiresPreApproval = !(baseConfig.OvertimeRequiresPreApproval ?? false),
            CreatedBy = "test",
            CreatedAt = DateTime.UtcNow,
            Version = 1,
        };
        var replaced = Overlay(withFour, baseConfig);
        Assert.Equal(7.77m, replaced.WeeklyNormHours);
        Assert.Equal(66.6m, replaced.MaxFlexBalance);
        Assert.Equal(5.55m, replaced.MaxOvertimeHoursPerPeriod);
        Assert.Equal(withFour.OvertimeRequiresPreApproval, replaced.OvertimeRequiresPreApproval);
        var moved = all.Where(p => !Members.Contains(p.Name) && !ReplacedFromAProfileColumn.Contains(p.Name)
                && !Equals(p.GetValue(baseConfig), p.GetValue(replaced))).Select(p => p.Name).ToList();
        Assert.True(moved.Count == 0, "A profile that sets the four replaceable columns also changed: " + string.Join(", ", moved));
    }

    /// <summary>
    /// <b>N (Unit).</b> The completeness pin (R-D19). The nine member names and the eighteen profile columns this class covers
    /// are exactly the profile's flex, office-hours and credit-basis columns, and exactly the nine members of the
    /// configuration with those names. A column or member added later is not in this class's lists, so this fact turns red and
    /// names it: whoever adds one must add its overlay copy and its fact rows here. (<c>ApplyProfileOverlay</c> rebuilds the
    /// configuration member by member, so a forgotten one would otherwise be dropped silently.)
    /// <para><b>Red conditions.</b> Adding a <c>Flex...</c>, <c>OfficeHours...</c> or <c>PaidAbsence...</c> property to
    /// <c>LocalAgreementProfile</c>, or one to <c>AgreementRuleConfig</c> whose name starts the same way, without extending the
    /// two lists above, makes the set comparison fail with the extra name.</para>
    /// </summary>
    [Fact]
    public void TheEighteenColumnsAndNineMembers_AreTheCompleteSet()
    {
        static bool IsLocalSetting(string name) =>
            name.StartsWith("Flex", StringComparison.Ordinal)
            || name.StartsWith("OfficeHours", StringComparison.Ordinal)
            || name.StartsWith("PaidAbsence", StringComparison.Ordinal);

        var profileColumns = typeof(LocalAgreementProfile).GetProperties().Select(p => p.Name).Where(IsLocalSetting)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var configMembers = typeof(AgreementRuleConfig).GetProperties().Select(p => p.Name).Where(IsLocalSetting)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();

        Assert.Equal(18, Columns.Length);
        Assert.Equal(Columns.OrderBy(n => n, StringComparer.Ordinal).ToArray(), profileColumns);
        Assert.Equal(Members.OrderBy(n => n, StringComparer.Ordinal).ToArray(), configMembers);
    }
}

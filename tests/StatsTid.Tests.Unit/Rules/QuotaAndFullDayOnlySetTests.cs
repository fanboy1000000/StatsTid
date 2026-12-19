using System.Reflection;
using StatsTid.Backend.Api.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15003-T (AC-0.9, BC-4; r3.1 REF:134) — the two code sets SharedKernel restates equal their Backend
/// sources.
///
/// <para><b>Plain language.</b> The day allocation lives in SharedKernel, which cannot see the Backend, so it
/// carries its own copy of two lists: the codes that draw on a yearly quota (vacation, care, senior, særlige
/// feriedage) and the codes that are always whole days (care and senior). The Backend keeps the originals
/// (<c>EntitlementMapping</c> for the first, <c>FullDayOnlyGuard</c> for the second). If one of the two drifted,
/// pay and quota would disagree about which rows are quota rows. These facts compare the copies with the originals
/// and with the spec's literal sets, so a drift on either side turns one red.</para>
///
/// <para><b>Seam.</b> Both Backend types are <c>internal</c> and the Backend declares no
/// <c>InternalsVisibleTo</c>, so the facts read them by reflection (the public map, the guard's private list).
/// Renaming either member fails the fact with the member's name, never silently.</para>
///
/// <para><b>Kind R</b> (the sets existed before S150's Backend lane; nothing here names a type the sprint
/// creates). Red conditions: see each fact; checked by a mutation of the SharedKernel set
/// (<c>15003-T/M-1</c>, CARE_DAY removed from <see cref="AbsenceClassification.QuotaTypes"/>; <c>15003-T/M-2</c>,
/// SENIOR_DAY removed from <see cref="AbsenceClassification.FullDayOnlyTypes"/>).</para>
/// </summary>
public class QuotaTypeSetTests
{
    private static readonly Assembly Backend = typeof(ConsumptionCalculator).Assembly;

    /// <summary>
    /// Red conditions: the SharedKernel quota set differs from the keys of <c>EntitlementMapping</c> with a
    /// non-null entitlement type (the map has twelve keys, eight mapped to null: child sick days, parental leave,
    /// leave with and without pay, sick day), or from the spec's four (REF:51).
    /// </summary>
    [Fact]
    public void EqualsEntitlementMappingNonNullValues()
    {
        var mapType = Backend.GetType("StatsTid.Backend.Api.Services.EntitlementMapping", throwOnError: true)!;
        var map = (IReadOnlyDictionary<string, string?>)mapType
            .GetField("AbsenceToEntitlementType", BindingFlags.Public | BindingFlags.Static)!
            .GetValue(null)!;

        var mapped = map.Where(kv => kv.Value is not null).Select(kv => kv.Key).Order(StringComparer.Ordinal).ToList();

        Assert.Multiple(
            () => Assert.Equal(mapped, AbsenceClassification.QuotaTypes.Order(StringComparer.Ordinal).ToList()),
            () => Assert.Equal(
                new[] { "CARE_DAY", "SENIOR_DAY", "SPECIAL_HOLIDAY_ALLOWANCE", "VACATION" },
                AbsenceClassification.QuotaTypes.Order(StringComparer.Ordinal).ToArray()));
    }
}

public class FullDayOnlySetTests
{
    /// <summary>
    /// Red conditions: the SharedKernel whole-day set differs from <c>FullDayOnlyGuard</c>'s private list
    /// (<c>FullDayOnlyGuard.cs:17</c>), or from the owner's ruling D-A, <c>CARE_DAY</c> and <c>SENIOR_DAY</c> alone.
    /// </summary>
    [Fact]
    public void EqualsFullDayOnlyGuard()
    {
        var guardType = typeof(ConsumptionCalculator).Assembly
            .GetType("StatsTid.Backend.Api.Endpoints.Helpers.FullDayOnlyGuard", throwOnError: true)!;
        var guarded = ((string[])guardType
            .GetField("FullDayOnlyTypes", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!).Order(StringComparer.Ordinal).ToList();

        Assert.Multiple(
            () => Assert.Equal(guarded, AbsenceClassification.FullDayOnlyTypes.Order(StringComparer.Ordinal).ToList()),
            () => Assert.Equal(
                new[] { "CARE_DAY", "SENIOR_DAY" },
                AbsenceClassification.FullDayOnlyTypes.Order(StringComparer.Ordinal).ToArray()));
    }
}

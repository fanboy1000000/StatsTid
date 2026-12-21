using System.Text.Json;
using System.Text.RegularExpressions;
using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// S151 / AC-4 — the demo generator against the test-panel cast file (<c>frontend/src/testpanel/testpanel-cast.json</c>,
/// the one list of demo people the frontend uses), at four reference dates: the pinned 2026-06-15, 2026-12-01,
/// 2027-01-01 (a year boundary) and 2026-04-01 (where Dorte has a random month with two absences, so it is the one
/// row that pins her absences being cleared, `DemoGenerator.cs:785`, and the outcome overwrite, `:764`). Full scale, seed 42. The cast file is read from the test output, never copied
/// (csproj link "Cast\testpanel-cast.json"), so the generator and the frontend cannot drift apart unnoticed.
///
/// <para>The generator only PRINTS a skipped guarantee (FAIL-006: a printed warning reaches nobody); this test is what
/// fails when a guarantee is missing. The expected month states are AC-4's, not read from the generator:
/// Dorte <c>NONE</c> with no absence, Klaus <c>EMPLOYEE_APPROVED</c>, Charlotte <c>REJECTED</c> with no absence, all in the
/// month before the reference date, all three active non-managers reporting to <c>demo_styx1_0025</c>.</para>
///
/// <para><c>demo_admin</c> is not a <see cref="DemoUser"/>: <see cref="SqlEmitter"/> writes it, so it is checked from
/// <c>SqlEmitter.Emit(dataset)</c> (its users row and its GLOBAL_ADMIN role row) and <c>SqlEmitter.DemoAdminId</c>.</para>
/// </summary>
public sealed class TestPanelCastTests
{
    // AC-4 (r11 REF:327): the three guaranteed month states. The cast file must agree with these.
    private static readonly Dictionary<string, string> GuaranteedMonths = new()
    {
        ["demo_styx1_1986"] = "NONE",              // Dorte: filled, not sent
        ["demo_styx1_0304"] = "EMPLOYEE_APPROVED", // Klaus: sent
        ["demo_styx1_1424"] = "REJECTED",          // Charlotte: rejected
    };

    private static (string Password, JsonElement[] People) ReadCast()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Cast", "testpanel-cast.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return (doc.RootElement.GetProperty("demoPassword").GetString()!,
            doc.RootElement.GetProperty("people").EnumerateArray().Select(p => p.Clone()).ToArray());
    }

    /// <summary>
    /// Kind: F — fails on the generator before the guarantees were added (Dorte had no month, Charlotte's was random,
    /// Klaus' was whoever was lowest-numbered). It names no member the guarantees create, so it compiles on the base.
    /// Red conditions: a cast person missing or differing in name, role, agreement, OK version or Klaus' part-time
    /// fraction; a guaranteed person not an active non-manager report of the cast's leader; or, in the month before the
    /// reference date, Dorte not <c>NONE</c> or carrying an absence, Klaus not <c>EMPLOYEE_APPROVED</c>, Charlotte not
    /// <c>REJECTED</c> or carrying an absence (a skipped guarantee is therefore red); a guaranteed person outside the
    /// leader's unit; a profile edit giving a part-time fraction to a cast person whose cast row has none; the cast's
    /// password differing from the generator's; or the cast file absent or not listing its seven people.
    /// </summary>
    [Theory]
    [InlineData(2026, 6, 15)]
    [InlineData(2026, 12, 1)]
    [InlineData(2027, 1, 1)]
    [InlineData(2026, 4, 1)] // Dorte, Klaus have a random March 2026 month (Dorte REJECTED with 2 absences, Klaus APPROVED): pins the clearing and the outcome overwrite
    public void Full_Seed42_TheCastExistsAndTheThreeGuaranteedMonthsHold(int y, int m, int d)
    {
        var reference = new DateOnly(y, m, d);
        var ds = new DemoGenerator("full", 42, reference).Generate();
        var (castPassword, cast) = ReadCast();
        Assert.Equal(castPassword, ds.Manifest.Password); // the panel's logins use the cast's password

        // Non-vacuity: the file was found and lists the seven cast people.
        Assert.Equal(7, cast.Length);
        Assert.Equal(GuaranteedMonths.Keys.OrderBy(k => k),
            cast.Where(p => p.TryGetProperty("guaranteedMonth", out _)).Select(p => p.GetProperty("username").GetString()!).OrderBy(k => k));

        var users = ds.Users.ToDictionary(u => u.UserId);
        var roles = ds.EmployeeRoles.Concat(ds.PrivilegedRoles).ToList();
        var sql = SqlEmitter.Emit(ds);
        var month = reference.AddMonths(-1); // the month before the load date

        foreach (var p in cast)
        {
            var id = p.GetProperty("username").GetString()!;
            var name = p.GetProperty("name").GetString()!;
            var roleId = p.GetProperty("roleId").GetString()!;
            var agreement = p.GetProperty("agreementCode").GetString()!;
            var ok = p.GetProperty("okVersion").GetString()!;

            if (id == SqlEmitter.DemoAdminId)
            {
                // Not a DemoUser: its users row and role row come from the emitter.
                Assert.Equal("GLOBAL_ADMIN", roleId);
                Assert.Matches(new Regex(@"\('demo_admin', 'demo_admin', '[^']*', '" + Regex.Escape(name) + @"', '[^']*', '[^']*', '" + agreement + "', '" + ok + "',"), sql);
                Assert.Contains("('demo_admin', 'GLOBAL_ADMIN', NULL, 'GLOBAL',", sql);
                continue;
            }

            Assert.True(users.TryGetValue(id, out var u), $"cast person {id} is not in the generated users");
            Assert.Equal(name, u!.DisplayName);
            Assert.Equal(agreement, u.AgreementCode);
            Assert.Equal(ok, u.OkVersion);
            Assert.True(roles.Any(r => r.UserId == id && r.RoleId == roleId), $"{id} does not hold role {roleId}");

            if (p.TryGetProperty("partTimeFraction", out var fraction))
            {
                var edit = Assert.Single(ds.Manifest.ProfileEdits, e => e.EmployeeId == id);
                Assert.Equal(fraction.GetDecimal(), edit.PartTimeFraction);
            }
            else
            {
                // No fraction in the cast means full time: the generator must not give this person one.
                Assert.DoesNotContain(ds.Manifest.ProfileEdits, e => e.EmployeeId == id);
            }

            if (!p.TryGetProperty("guaranteedMonth", out var guaranteed)) continue;

            var leader = p.GetProperty("leader").GetString()!;
            Assert.Equal("demo_styx1_0025", leader);
            Assert.True(u.IsActive, $"{id} must be active");
            Assert.False(u.IsManager, $"{id} must be a non-manager");
            Assert.Contains(ds.Manifest.ReportingEdges, e => e.EmployeeId == id && e.ManagerId == leader);
            // In the leader's unit too (DemoUnit.MemberUserIds of the unit keyed by the leader). Her team page lists her
            // designated-approver set, which follows the reporting line (ApprovalEndpoints.cs:1146-1150), not the unit;
            // the unit is pinned as well so the three also sit in her unit at the default seed.
            Assert.NotNull(ds.Manifest.UnitPlans);
            Assert.True(ds.Manifest.UnitPlans!.SelectMany(up => up.Units).Any(un => un.UnitKey == leader && un.MemberUserIds.Contains(id)),
                $"{id} must be a member of the unit led by {leader}");

            var outcome = guaranteed.GetString()!;
            Assert.Equal(GuaranteedMonths[id], outcome); // the cast agrees with AC-4
            var entries = ds.Manifest.Activity.Where(a => a.EmployeeId == id && a.Year == month.Year && a.Month == month.Month).ToList();
            Assert.True(entries.Count == 1, $"{id} must have exactly one {month:yyyy-MM} activity entry (has {entries.Count})");
            var entry = entries[0];
            Assert.True(entry.PeriodOutcome == outcome, $"{id}'s {month:yyyy-MM} month must be {outcome} (is {entry.PeriodOutcome})");
            if (outcome != "EMPLOYEE_APPROVED")
                Assert.True(entry.Absences.Count == 0, $"{id}'s {month:yyyy-MM} month must carry no absence (has {entry.Absences.Count})");
        }
    }

    /// <summary>
    /// Kind: N — names <c>DemoGenerator.SkippedGuarantees</c>, which this sprint creates; its red is proven by mutation
    /// M-D2 (the skip is not recorded), never by reverting.
    /// Red conditions: at seed 43 (reference 2026-12-01, full scale) Dorte, Klaus and Charlotte all report to leaders other than
    /// <c>demo_styx1_0025</c>, so all three guarantees must be recorded as skipped, each naming its person and giving a
    /// non-empty reason; red when a skip is not recorded, when a person other than the three is recorded, or when a reason
    /// is empty. This is the only place the skip path runs (the four-date Theory has no skips).
    /// </summary>
    [Fact]
    public void Full_Seed43_AllThreeGuaranteesAreRecordedAsSkipped()
    {
        var generator = new DemoGenerator("full", 43, new DateOnly(2026, 12, 1));
        generator.Generate();

        var skipped = generator.SkippedGuarantees.OrderBy(s => s.UserId, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { "demo_styx1_0304", "demo_styx1_1424", "demo_styx1_1986" }, skipped.Select(s => s.UserId));
        Assert.All(skipped, s => Assert.False(string.IsNullOrWhiteSpace(s.Reason), $"{s.UserId}'s skip must name a reason"));
    }
}

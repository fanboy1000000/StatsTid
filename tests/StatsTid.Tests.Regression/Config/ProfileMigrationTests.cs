using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Tests.Regression.Hosting;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// D11 fixtures #1–#5 — exercises <see cref="LocalAgreementProfileMigrator"/>'s big-bang
/// rewrite of the legacy <c>local_configurations</c> patch-bag into typed
/// <c>local_agreement_profiles</c> rows (ADR-017 D4 + S21 Migration Plan deliverable #3).
///
/// <para>
/// Each test seeds a specific legacy-row shape, runs <see cref="LocalAgreementProfileMigrator.RebuildAsync"/>,
/// then asserts the post-migration state of <c>local_agreement_profiles</c> +
/// <c>local_configuration_audit</c>. Validates the four classification paths:
/// </para>
/// <list type="bullet">
///   <item>Multi-row collision on overridable key (#1)</item>
///   <item>Informational key drop (#2), including the retired flex-cap key (S150 TASK-15041)</item>
///   <item>Unknown / typo key drop (#3)</item>
///   <item>Expired-but-active filter (#4)</item>
///   <item>Happy-path one-row-per-overridable-key (#5)</item>
///   <item>The eligibility window is the DANISH calendar day, not UTC and not the DB server's
///     (#6 — S142 / TASK-14208)</item>
/// </list>
///
/// <para>
/// <b>Why every fact now pins the clock (S142 / TASK-14208, owner ruling OQ-7).</b> "Which legacy
/// rows are currently effective?" is a business-date question. Until S142 the migrator asked
/// Postgres, via <c>CURRENT_DATE</c> — so the answer depended on the timezone of whatever container
/// the database happened to be running in, and no test could pin it. The migrator now takes a
/// <see cref="TimeProvider"/> and derives the day through <c>CopenhagenBusinessDate</c>, so these
/// tests inject a <see cref="FixedTimeProvider"/> and the outcome is a pure function of
/// (seed, pinned instant). <see cref="PinnedToday"/> is the everyday pin — comfortably inside every
/// legacy fixture's window, so facts #1–#5 keep asserting exactly what they always asserted, now
/// without a hidden dependency on the calendar day CI runs on.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ProfileMigrationTests : IAsyncLifetime
{
    /// <summary>
    /// The everyday pinned "today" for fixtures #1–#5: later than every seeded
    /// <c>effective_from</c> (latest is 2025-06-01) and later than the expired fixture's
    /// <c>effective_to</c> (2024-12-31), so the eligible/expired split those facts assert is
    /// unchanged from the pre-S142 wall-clock behaviour — just deterministic now.
    /// </summary>
    private static readonly DateOnly PinnedToday = new(2026, 3, 2);

    private Segmentation.TestFixtures.DockerHarness _harness = null!;

    /// <summary>
    /// Builds the migrator under test with an explicit clock. Defaults to
    /// <see cref="PinnedToday"/> at UTC midnight, where the UTC and Copenhagen calendar days agree
    /// (Denmark's offset is never negative), so a fact that does not care about the zone is
    /// unaffected by it. Fact #6 passes its own instant, chosen so the two calendars DISAGREE.
    /// </summary>
    private LocalAgreementProfileMigrator NewMigrator(TimeProvider? clock = null) =>
        new(_harness.Factory,
            NullLogger<LocalAgreementProfileMigrator>.Instance,
            clock ?? new FixedTimeProvider(PinnedToday));

    public async Task InitializeAsync()
    {
        _harness = await Segmentation.TestFixtures.DockerHarness.StartAsync();
        await ProfileTestSchema.ApplyAsync(_harness.ConnectionString);
        await ProfileTestSchema.SeedOrganizationAsync(_harness.ConnectionString);
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task MultiRowPerKeyCollision_KeepsMostRecentEffectiveFrom()
    {
        // S150 TASK-15041 (RQ-j): the example key is WeeklyNormHours, an overridable key that remains.
        // Seed: two rows for (STY02, HK, OK24, WeeklyNormHours), both is_active=TRUE,
        // effective_to NULL, distinct effective_from. Newer row should win; older row
        // should produce a DROPPED_DUPLICATE_AT_MIGRATION audit entry.
        var olderId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "WeeklyNormHours", "35",
            new DateOnly(2024, 1, 1), effectiveTo: null);
        var newerId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "WeeklyNormHours", "37",
            new DateOnly(2025, 6, 1), effectiveTo: null);

        var migrator = NewMigrator();
        var result = await migrator.RebuildAsync();

        Assert.Equal(1, result.ProfilesCreated);
        Assert.Equal(1, result.RowsMigrated);
        Assert.Equal(1, result.RowsDroppedDuplicates);

        var profile = await GetSingleProfileAsync("STY02", "HK", "OK24");
        Assert.NotNull(profile);
        Assert.Equal(37m, profile!.Value.WeeklyNormHours);
        // effective_from = MIN of source effective_froms (winner here is newer; the loser
        // contributes its own effective_from to the MIN consideration only if it is older).
        // Since only the winner was absorbed (loser was dropped), effective_from comes from
        // the winner row (2025-06-01). The migrator's own logic uses the winner's
        // effective_from rather than the per-key MIN — since each overridable key
        // contributes one winner, "earliest among winners" reduces to "winner's".
        Assert.Equal(new DateOnly(2025, 6, 1), profile.Value.EffectiveFrom);

        // The 35-value loser must surface as DROPPED_DUPLICATE_AT_MIGRATION.
        var dropAction = await GetAuditActionForConfigAsync(olderId);
        Assert.Equal("DROPPED_DUPLICATE_AT_MIGRATION", dropAction);
        // The winner produces no DROPPED_* audit entry (it was absorbed).
        Assert.Null(await GetAuditActionForConfigAsync(newerId));
    }

    [Fact]
    public async Task InformationalKey_PlanningStartDay_DroppedWithAudit()
    {
        // Seed: PlanningStartDay is in LegacyInformationalKeys → DROPPED_INFORMATIONAL.
        var configId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "PlanningStartDay", "\"MONDAY\"",
            new DateOnly(2024, 1, 1), effectiveTo: null);

        var migrator = NewMigrator();
        var result = await migrator.RebuildAsync();

        Assert.Equal(0, result.ProfilesCreated);
        Assert.Equal(1, result.RowsDroppedInformational);

        var profile = await GetSingleProfileAsync("STY02", "HK", "OK24");
        Assert.Null(profile);

        var auditAction = await GetAuditActionForConfigAsync(configId);
        Assert.Equal("DROPPED_INFORMATIONAL", auditAction);
    }

    [Fact]
    public async Task TypoKey_MaxOvetimeHoursPerPeriod_DroppedWithAudit()
    {
        // Seed: MaxOvetimeHoursPerPeriod (typo for MaxOvertime…) → DROPPED_UNKNOWN_KEY.
        var configId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "MaxOvetimeHoursPerPeriod", "150",
            new DateOnly(2024, 1, 1), effectiveTo: null);

        var migrator = NewMigrator();
        var result = await migrator.RebuildAsync();

        Assert.Equal(0, result.ProfilesCreated);
        Assert.Equal(1, result.RowsDroppedUnknown);

        var profile = await GetSingleProfileAsync("STY02", "HK", "OK24");
        Assert.Null(profile);

        var auditAction = await GetAuditActionForConfigAsync(configId);
        Assert.Equal("DROPPED_UNKNOWN_KEY", auditAction);
    }

    [Fact]
    public async Task ExpiredButActiveRow_IgnoredEntirely()
    {
        // Seed: row with effective_to in the past but is_active=TRUE → filtered out by the
        // discovery query (effective_to >= CURRENT_DATE). Row stays in local_configurations
        // but contributes nothing to the migration; no profile, no audit.
        var configId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "WeeklyNormHours", "36", // S150 TASK-15041 (RQ-j): was MaxFlexBalance
            new DateOnly(2024, 1, 1), effectiveTo: new DateOnly(2024, 12, 31));

        var migrator = NewMigrator();
        var result = await migrator.RebuildAsync();

        Assert.Equal(0, result.ProfilesCreated);
        Assert.Equal(0, result.RowsMigrated);
        Assert.Equal(0, result.RowsDroppedDuplicates);
        Assert.Equal(0, result.RowsDroppedInformational);
        Assert.Equal(0, result.RowsDroppedUnknown);

        var profile = await GetSingleProfileAsync("STY02", "HK", "OK24");
        Assert.Null(profile);

        // No audit emission — the row was filtered out before any classification step.
        Assert.Null(await GetAuditActionForConfigAsync(configId));

        // Legacy row is still present — preserved for audit-history reads.
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM local_configurations WHERE config_id = @id", conn);
        cmd.Parameters.AddWithValue("id", configId);
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }

    /// <summary>
    /// One legacy row per overridable key, plus one for the retired flex carryover key, on one
    /// (org, agreement, OK). The three live keys migrate into one profile; the retired key is dropped
    /// as an unknown key and audited.
    ///
    /// <para><b>Kind F (CI, Docker; not run locally).</b> Red conditions: <c>RowsMigrated == 3</c> (S150 TASK-15041: the cap key is retired and no longer migrates, so 3, not 4),
    /// <c>RowsDroppedUnknown == 1</c> and the <c>DROPPED_UNKNOWN_KEY</c> audit row fail on the code before
    /// S148 C-7, where <c>LegacyKeyToColumn</c> still mapped the key, so that row migrated (5 migrated,
    /// 0 dropped, no audit row for it).</para>
    /// </summary>
    [Fact]
    public async Task OneRowPerOverridableKey_HappyPath()
    {
        // S148 C-7: the retired key is now an unknown key. Seed: one row per live overridable key (3)
        // plus the retired one on (STY02, HK, OK24), distinct effective_from dates → one profile row
        // with all 3 columns populated; one drop (unknown key).
        var d1 = new DateOnly(2024, 1, 1);
        var d3 = new DateOnly(2024, 7, 1);
        var d4 = new DateOnly(2024, 10, 1);
        var d5 = new DateOnly(2025, 1, 1);

        await InsertLegacyConfigAsync("STY02", "HK", "OK24", "WeeklyNormHours", "36", d1);
        var retiredKeyRowId = await InsertLegacyConfigAsync("STY02", "HK", "OK24", "FlexCarryoverMax", "10", d3);
        await InsertLegacyConfigAsync("STY02", "HK", "OK24", "MaxOvertimeHoursPerPeriod", "50", d4);
        await InsertLegacyConfigAsync("STY02", "HK", "OK24", "OvertimeRequiresPreApproval", "true", d5);

        var migrator = NewMigrator();
        var result = await migrator.RebuildAsync();

        Assert.Equal(1, result.ProfilesCreated);
        Assert.Equal(3, result.RowsMigrated); // S150 TASK-15041 (RQ-j): was 4, the cap key no longer migrates
        Assert.Equal(0, result.RowsDroppedDuplicates);
        Assert.Equal(0, result.RowsDroppedInformational);
        Assert.Equal(1, result.RowsDroppedUnknown);
        Assert.Equal("DROPPED_UNKNOWN_KEY", await GetAuditActionForConfigAsync(retiredKeyRowId));

        var profile = await GetSingleProfileAsync("STY02", "HK", "OK24");
        Assert.NotNull(profile);
        Assert.Equal(36m, profile!.Value.WeeklyNormHours);
        Assert.Equal(50m, profile.Value.MaxOvertimeHoursPerPeriod);
        Assert.True(profile.Value.OvertimeRequiresPreApproval);

        // effective_from = MIN(picked rows' effective_from) — all 3 migrated rows are winners, so MIN = d1.
        Assert.Equal(d1, profile.Value.EffectiveFrom);
    }

    /// <summary>
    /// S150 TASK-15041 (AC-3.3, ADR-043 D6; R-D53 ruling 4) — <b>the retired flex-cap key is dropped by
    /// name and counted, never an error, and its value is not carried anywhere.</b>
    ///
    /// <para><b>In plain words.</b> The old per-institution flex cap (legacy key <c>MaxFlexBalance</c>) no
    /// longer has a place in the profile model. A legacy group holding it next to a live key must still
    /// migrate: the live key becomes the profile row, the cap row is audited as dropped and counted as
    /// informational. Source: r3.1 REF:232 ("recognised, dropped by name and counted, not an error") and
    /// R-D53 ruling 4.</para>
    ///
    /// <para><b>Spec values.</b> One group {<c>MaxFlexBalance</c> 100, <c>WeeklyNormHours</c> 37} gives
    /// one profile row (norm 37), one audit row <c>DROPPED_INFORMATIONAL</c> whose <c>previous_value</c> is
    /// 100, <c>RowsMigrated</c> 1, <c>RowsDroppedInformational</c> 1, <c>RowsDroppedUnknown</c> 0,
    /// <c>RowsDroppedDuplicates</c> 0, and no exception.</para>
    ///
    /// <para><b>Kind N / F (CI, Docker; not run locally).</b> Red conditions: M-30 (the migrator's named
    /// recognition of the key deleted, so the row falls to the unknown-key branch): the audit action reads
    /// <c>DROPPED_UNKNOWN_KEY</c> and <c>RowsDroppedUnknown</c> reads 1 against 0. On the code before
    /// TASK-15041 the migrator copied the value into a column that no longer exists.</para>
    /// </summary>
    [Fact]
    public async Task RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey()
    {
        var capRowId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "MaxFlexBalance", "100", new DateOnly(2024, 1, 1));
        await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "WeeklyNormHours", "37", new DateOnly(2024, 6, 1));

        var result = await NewMigrator().RebuildAsync();

        Assert.Equal(1, result.ProfilesCreated);
        Assert.Equal(1, result.RowsMigrated);
        Assert.Equal(1, result.RowsDroppedInformational);
        Assert.Equal(0, result.RowsDroppedUnknown);
        Assert.Equal(0, result.RowsDroppedDuplicates);

        var profile = await GetSingleProfileAsync("STY02", "HK", "OK24");
        Assert.NotNull(profile);
        Assert.Equal(37m, profile!.Value.WeeklyNormHours);

        Assert.Equal("DROPPED_INFORMATIONAL", await GetAuditActionForConfigAsync(capRowId));
        Assert.Equal("100", await GetAuditPreviousValueAsync(capRowId));
    }

    /// <summary>
    /// S150 TASK-15041 (AC-3.3; R-D53 ruling 4) — <b>a legacy group whose only key is the retired cap
    /// creates no profile row</b>, so the migrator's own "no all-NULL profile rows" assertion holds; each
    /// of its rows, the newest included, is dropped as informational and none as a duplicate.
    ///
    /// <para><b>Spec values.</b> Group {<c>MaxFlexBalance</c> 80 from 2024-01-01, <c>MaxFlexBalance</c> 100
    /// from 2025-06-01}: <c>ProfilesCreated</c> 0, <c>RowsMigrated</c> 0, <c>RowsDroppedInformational</c> 2,
    /// <c>RowsDroppedDuplicates</c> 0, <c>RowsDroppedUnknown</c> 0, two <c>DROPPED_INFORMATIONAL</c> audit
    /// rows (previous values 80 and 100), no profile row.</para>
    ///
    /// <para><b>Kind N / F (CI, Docker; not run locally).</b> Red conditions: M-30 gives
    /// <c>RowsDroppedUnknown</c> 2 and <c>DROPPED_UNKNOWN_KEY</c> audit rows. A migrator that treated the
    /// older row as a duplicate of the newer would give <c>RowsDroppedDuplicates</c> 1 and
    /// <c>RowsDroppedInformational</c> 1.</para>
    /// </summary>
    [Fact]
    public async Task RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow()
    {
        var olderId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "MaxFlexBalance", "80", new DateOnly(2024, 1, 1));
        var newerId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "MaxFlexBalance", "100", new DateOnly(2025, 6, 1));

        var result = await NewMigrator().RebuildAsync();

        Assert.Equal(0, result.ProfilesCreated);
        Assert.Equal(0, result.RowsMigrated);
        Assert.Equal(2, result.RowsDroppedInformational);
        Assert.Equal(0, result.RowsDroppedDuplicates);
        Assert.Equal(0, result.RowsDroppedUnknown);

        Assert.Null(await GetSingleProfileAsync("STY02", "HK", "OK24"));
        Assert.Equal("DROPPED_INFORMATIONAL", await GetAuditActionForConfigAsync(olderId));
        Assert.Equal("DROPPED_INFORMATIONAL", await GetAuditActionForConfigAsync(newerId));
        Assert.Equal("80", await GetAuditPreviousValueAsync(olderId));
        Assert.Equal("100", await GetAuditPreviousValueAsync(newerId));
    }

    /// <summary>
    /// S150 TASK-15041-T (5a c2, R-5a-135 item 1; ADR-043 D6) - <b>a profile that sets only the plus cap is
    /// legitimate, and the migrator must not abort on it.</b>
    ///
    /// <para><b>In plain words.</b> Since S148 an institution can save a profile that sets only the new flex
    /// settings and leaves the three old columns empty (the 36 demo profiles are exactly that). The migrator's
    /// last safety check once refused any profile with no old value, so on such a database it threw "All-NULL
    /// profile rows detected" even with nothing to migrate. It now checks only the rows its own run created.</para>
    ///
    /// <para><b>Spec values.</b> One profile row (<c>flex_plus_cap_hours</c> 37, the three legacy columns NULL),
    /// no legacy rows at all: <c>RebuildAsync</c> completes, every counter is 0, and the profile row is still
    /// there untouched.</para>
    ///
    /// <para><b>Kind F (CI, Docker; also run on a local PostgreSQL 16 cluster).</b> Red conditions: on
    /// <c>049f7a9e</c> (assertion 4 counting every profile row) <c>RebuildAsync</c> throws
    /// <c>MigrationValidationException</c> "All-NULL profile rows detected: 1".</para>
    ///
    /// <para><b>The second fact R-5a-135 asks for, that the assertion still fires on an all-NULL row the run
    /// itself created, is not written:</b> the migrator inserts a profile row only when a value parsed, and every
    /// buffered value fills one of the three checked columns, so no input can make the run create an all-NULL row.
    /// A fact would need a production seam that does not exist.</para>
    /// </summary>
    [Fact]
    public async Task ProfileSettingOnlyThePlusCap_NoLegacyRows_MigratorCompletesWithNothingToDo()
    {
        await using (var conn = new NpgsqlConnection(_harness.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO local_agreement_profiles
                    (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to,
                     flex_plus_cap_hours, created_by, version)
                VALUES (gen_random_uuid(), 'STY02', 'HK', 'OK24', DATE '2026-03-02', NULL, 37, 'seed', 1)
                """, conn);
            await cmd.ExecuteNonQueryAsync();
        }

        var result = await NewMigrator().RebuildAsync();

        Assert.Equal(0, result.ProfilesCreated);
        Assert.Equal(0, result.RowsMigrated);
        Assert.Equal(0, result.RowsDroppedDuplicates);
        Assert.Equal(0, result.RowsDroppedInformational);
        Assert.Equal(0, result.RowsDroppedUnknown);

        await using var check = new NpgsqlConnection(_harness.ConnectionString);
        await check.OpenAsync();
        await using var count = new NpgsqlCommand(
            "SELECT COUNT(*) FROM local_agreement_profiles WHERE org_id = 'STY02' AND flex_plus_cap_hours = 37 AND effective_to IS NULL", check);
        Assert.Equal(1L, Convert.ToInt64(await count.ExecuteScalarAsync()));
    }

    /// <summary>
    /// S142 / TASK-14208 (owner ruling OQ-7) — <b>fixture #6: "currently effective" is the DANISH
    /// calendar day.</b>
    ///
    /// <para>
    /// <b>The problem, in plain language.</b> StatsTid decides what is in force "today". Denmark is
    /// one or two hours ahead of UTC, so between Copenhagen midnight and UTC midnight the two
    /// calendars name DIFFERENT days. A migration run in that window used to ask the database
    /// server which day it was — and got the answer for the server container's timezone, which
    /// nobody sets, sees or tests. If that answer was yesterday, a configuration row that took
    /// effect this morning was treated as not yet in force, and the migration silently dropped it.
    /// </para>
    ///
    /// <para>
    /// <b>How this test proves the fix rather than restating it.</b> The clock is pinned at
    /// 2099-12-31 <b>23:30 UTC</b>, so in Copenhagen it is already 2100-01-01 00:30 — the two
    /// calendars disagree, and the expected dates below are written as LITERALS, never computed by
    /// calling the helper under test (which would only prove the helper agrees with itself). Two
    /// rows straddle the boundary from opposite sides:
    /// <list type="bullet">
    ///   <item><c>WeeklyNormHours</c> starts ON 2100-01-01 — in force under the Copenhagen day,
    ///     not yet in force under the UTC day.</item>
    ///   <item><c>MaxOvertimeHoursPerPeriod</c> ends ON 2099-12-31 — still in force under the UTC day,
    ///     expired under the Copenhagen day.</item>
    /// </list>
    /// Exactly one of the two survives, and WHICH one is the entire assertion.
    ///
    /// <para><b>Why a FAR-FUTURE WINTER instant, and not the 2026 summer one this fixture first
    /// used (S142 Step-5a WARNING 2).</b> Two separate traps, and the choice avoids both.
    /// <list type="bullet">
    ///   <item><b>Far-future, because a near-dated pin cannot detect the defect actually removed.</b>
    ///     The original pin sat at 2026-06-30. Against a regression back to SQL <c>CURRENT_DATE</c> —
    ///     the database server's clock, which is what this task deleted — the real clock is already
    ///     past 2026-07-01, so the row starting 2026-07-01 is eligible and the row ending 2026-06-30
    ///     is expired: <i>exactly the expected outcome</i>. The test would have passed against the
    ///     very bug it was written to catch. Dated 2100, <c>CURRENT_DATE</c> inverts both rows.</item>
    ///   <item><b>Winter 23:30Z, because a summer instant would encode a legal assumption with an
    ///     expiry date.</b> A far-future SUMMER pin only works while Denmark still observes daylight
    ///     saving; if the EU abolishes seasonal clock changes, correct future tz data would put
    ///     2099-06-30 22:30Z back on the same Danish day and this test would fail because the law
    ///     changed. At <b>23:30Z</b> both a +01:00 and a +02:00 Copenhagen land on the next day, so
    ///     the pin survives either outcome. (Same reasoning as the startup probe in
    ///     <c>CopenhagenBusinessDate</c>, which anchors on immutable past offsets for the mirror-image
    ///     reason.)</item>
    /// </list></para>
    /// (Docker-gated: verified in CI, not runnable on the author's machine.)
    /// </para>
    /// </summary>
    [Fact]
    public async Task EligibilityWindow_UsesCopenhagenCalendarDay_NotUtcAndNotTheServerClock()
    {
        // In force from the Copenhagen "today" (2100-01-01) onward — invisible to a UTC reading,
        // and invisible to the database server's CURRENT_DATE, which is decades earlier.
        await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "WeeklyNormHours", "36",
            new DateOnly(2100, 1, 1), effectiveTo: null);
        // Expired as of the Copenhagen "today" — but still open on the UTC day (2099-12-31),
        // and still open to CURRENT_DATE for the same reason.
        var utcOnlyRowId = await InsertLegacyConfigAsync(
            "STY02", "HK", "OK24", "MaxOvertimeHoursPerPeriod", "50", // S150 TASK-15041 (RQ-j): was MaxFlexBalance
            new DateOnly(2024, 1, 1), effectiveTo: new DateOnly(2099, 12, 31));

        // 23:30 UTC on 31 Dec = 00:30 on 1 Jan in Copenhagen — under +01:00 AND under +02:00,
        // so the pin does not depend on whether seasonal clock changes still exist in 2099.
        var migrator = NewMigrator(new FixedTimeProvider(
            new DateTimeOffset(2099, 12, 31, 23, 30, 0, TimeSpan.Zero)));
        var result = await migrator.RebuildAsync();

        Assert.Equal(1, result.ProfilesCreated);
        Assert.Equal(1, result.RowsMigrated);

        var profile = await GetSingleProfileAsync("STY02", "HK", "OK24");
        Assert.NotNull(profile);
        // The Copenhagen-day row was absorbed …
        Assert.Equal(36m, profile!.Value.WeeklyNormHours);
        Assert.Equal(new DateOnly(2100, 1, 1), profile.Value.EffectiveFrom);
        // … and the row that only a UTC reading would still call live was NOT.
        Assert.Null(profile.Value.MaxOvertimeHoursPerPeriod);

        // Expired rows are filtered out before classification, so they emit no audit at all
        // (the fixture-#4 contract). A UTC reading would have absorbed this row instead.
        Assert.Null(await GetAuditActionForConfigAsync(utcOnlyRowId));
    }

    /// <summary>
    /// S143 / QUAL-176 — <b>fixture #7: every row one migration writes carries the SAME creation
    /// instant, and that instant comes from the INJECTED clock.</b>
    ///
    /// <para>
    /// <b>What changed and why it needs a test.</b> S143 moved this migrator's
    /// <c>local_agreement_profiles.created_at</c> stamp off <c>DateTime.UtcNow</c> and onto the
    /// injected <see cref="TimeProvider"/>, and moved the read OUT of the per-tuple loop so it
    /// happens once per run. Both are behavioural claims and neither had any coverage — the S143
    /// Step-5a review flagged exactly that. This fact pins both.
    /// </para>
    ///
    /// <para>
    /// <b>Why an ADVANCING clock rather than a frozen one.</b> A <see cref="FixedTimeProvider"/>
    /// answers the same instant on every call, so under a frozen clock ONE read per run and ONE read
    /// per ROW produce identical rows — a frozen-clock test cannot tell the two apart, and asserting
    /// "all rows equal" against one would be a line that cannot fail. <see cref="SteppingTimeProvider"/>
    /// advances one second per call, so a per-row implementation would stamp row 1 and row 2 a second
    /// apart while a once-per-run implementation stamps them identically. The steps are seconds, far
    /// too small to move the Copenhagen business day off <see cref="PinnedToday"/>, so the migration's
    /// eligibility behaviour is unchanged by the instrument.
    /// </para>
    ///
    /// <para>
    /// <b>The two RED conditions, each reasoned from the source.</b> (1) Revert the parameter and
    /// read <c>DateTime.UtcNow</c> inside <c>InsertProfileRowAsync</c>: the stored instants land on
    /// the real wall-clock day, failing the <see cref="PinnedToday"/> assertion — <see cref="PinnedToday"/>
    /// is 2026-03-02 and drifts further from the wall clock every day, so this can never pass by
    /// coincidence. (2) Keep the injected clock but read it per row: the two rows' instants differ by
    /// one second, failing the equality assertion. Neither was executed on the authoring machine —
    /// Docker is unavailable there (standing project constraint), so this fact first runs, RED or
    /// GREEN, in the sprint close's watched CI job.
    /// </para>
    /// </summary>
    [Fact]
    public async Task OneRun_StampsEveryRowWithTheSameInjectedInstant()
    {
        // A SECOND Organisation, so one run writes TWO profile rows — the minimum that can tell a
        // once-per-run read from a once-per-row read at all.
        await ProfileTestSchema.SeedOrganizationAsync(_harness.ConnectionString, SecondOrg);

        var effectiveFrom = new DateOnly(2024, 1, 1);
        await InsertLegacyConfigAsync("STY02", "HK", "OK24", "WeeklyNormHours", "37", effectiveFrom); // S150 TASK-15041 (RQ-j): was MaxFlexBalance
        await InsertLegacyConfigAsync(SecondOrg, "HK", "OK24", "WeeklyNormHours", "35", effectiveFrom);

        var clock = new SteppingTimeProvider(
            new DateTimeOffset(PinnedToday.Year, PinnedToday.Month, PinnedToday.Day, 0, 0, 0, TimeSpan.Zero),
            step: TimeSpan.FromSeconds(1));

        var result = await NewMigrator(clock).RebuildAsync();
        Assert.Equal(2, result.ProfilesCreated);

        var stamps = await GetAllProfileCreatedAtAsync();
        Assert.Equal(2, stamps.Count);

        // (1) CADENCE — one read for the whole run. Under a per-row read these differ by the
        //     provider's one-second step.
        Assert.Equal(stamps[0], stamps[1]);

        // (2) SOURCE — the instant came from the injected clock, not the wall clock. Asserted as the
        //     LITERAL pinned day; never by asking the provider what it would answer now.
        Assert.Equal(PinnedToday, DateOnly.FromDateTime(stamps[0].ToUniversalTime()));

        // The clock WAS consumed more than once overall (the business day is one read, the stamp
        // another) — asserted so a future reader does not mistake claim (1) for "the migrator reads
        // the clock exactly once", which is not what it does and not what is being pinned.
        Assert.True(clock.CallCount >= 2,
            $"Expected the migrator to read the clock at least twice (business day + stamp); saw {clock.CallCount}.");
    }

    // ─── helpers ──────────────────────────────────────────────────────────────

    /// <summary>The second Organisation fixture #7 needs so one run produces two profile rows.</summary>
    private const string SecondOrg = "STY03";

    /// <summary>
    /// A <see cref="TimeProvider"/> that answers a DIFFERENT instant on every call, advancing by a
    /// fixed step. It exists because a frozen clock cannot distinguish "read once" from "read once
    /// per row" — see fixture #7's doc for the reasoning. Deliberately local to this file: it is an
    /// instrument for a cadence assertion, not a general fixture, and promoting it would invite use
    /// where <see cref="FixedTimeProvider"/> is the right tool.
    /// </summary>
    private sealed class SteppingTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _start;
        private readonly TimeSpan _step;
        private int _calls;

        public SteppingTimeProvider(DateTimeOffset start, TimeSpan step)
        {
            _start = start;
            _step = step;
        }

        /// <summary>How many times the code under test has read this clock.</summary>
        public int CallCount => _calls;

        // Unsynchronised _calls++ is safe HERE and only here: this provider is handed to a directly
        // constructed migrator that runs to completion on the test's own thread, with no hosted
        // service sharing it. The host-wide stepping provider in
        // DelegationEffectiveFromClockPinTests deliberately uses Interlocked instead, because there
        // background sweeps read the same instance concurrently.
        public override DateTimeOffset GetUtcNow() => _start + (_step * _calls++);
    }

    /// <summary>
    /// Every active profile row's <c>created_at</c>, ordered by <c>org_id</c> for a stable sequence.
    /// Read as <see cref="DateTime"/> and not <see cref="DateOnly"/>: the instant's TIME component is
    /// what the cadence assertion compares, and a day-granularity read would silently pass a per-row
    /// implementation whose stamps differ only by seconds.
    /// </summary>
    private async Task<IReadOnlyList<DateTime>> GetAllProfileCreatedAtAsync()
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT created_at FROM local_agreement_profiles WHERE effective_to IS NULL ORDER BY org_id", conn);
        var stamps = new List<DateTime>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            stamps.Add(reader.GetDateTime(0));
        return stamps;
    }

    private async Task<Guid> InsertLegacyConfigAsync(
        string orgId, string agreementCode, string okVersion,
        string configKey, string rawValue,
        DateOnly effectiveFrom, DateOnly? effectiveTo = null)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        var configId = Guid.NewGuid();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO local_configurations (
                config_id, org_id, config_area, config_key, config_value,
                effective_from, effective_to, agreement_code, ok_version,
                is_active, created_by)
            VALUES (
                @id, @org, 'WORKING_TIME', @key, @val::jsonb,
                @from, @to, @ac, @ok,
                TRUE, 'test')
            """, conn);
        cmd.Parameters.AddWithValue("id", configId);
        cmd.Parameters.AddWithValue("org", orgId);
        cmd.Parameters.AddWithValue("key", configKey);
        cmd.Parameters.AddWithValue("val", rawValue);
        cmd.Parameters.AddWithValue("from", effectiveFrom);
        cmd.Parameters.AddWithValue("to", (object?)effectiveTo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        await cmd.ExecuteNonQueryAsync();
        return configId;
    }

    private async Task<ProfileSnapshot?> GetSingleProfileAsync(
        string orgId, string agreementCode, string okVersion)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT effective_from, weekly_norm_hours,
                   max_overtime_hours_per_period, overtime_requires_pre_approval
            FROM local_agreement_profiles
            WHERE org_id = @org AND agreement_code = @ac AND ok_version = @ok
              AND effective_to IS NULL
            """, conn);
        cmd.Parameters.AddWithValue("org", orgId);
        cmd.Parameters.AddWithValue("ac", agreementCode);
        cmd.Parameters.AddWithValue("ok", okVersion);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new ProfileSnapshot(
            EffectiveFrom: DateOnly.FromDateTime(reader.GetDateTime(0)),
            WeeklyNormHours: reader.IsDBNull(1) ? null : reader.GetDecimal(1),
            MaxOvertimeHoursPerPeriod: reader.IsDBNull(2) ? null : reader.GetDecimal(2),
            OvertimeRequiresPreApproval: reader.IsDBNull(3) ? null : reader.GetBoolean(3));
    }

    private async Task<string?> GetAuditActionForConfigAsync(Guid configId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT action FROM local_configuration_audit WHERE config_id = @id LIMIT 1", conn);
        cmd.Parameters.AddWithValue("id", configId);
        var result = await cmd.ExecuteScalarAsync();
        return result as string;
    }

    /// <summary>The audit row's <c>previous_value</c> (JSONB) as text, for the row of a legacy config.</summary>
    private async Task<string?> GetAuditPreviousValueAsync(Guid configId)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT previous_value::text FROM local_configuration_audit WHERE config_id = @id LIMIT 1", conn);
        cmd.Parameters.AddWithValue("id", configId);
        return await cmd.ExecuteScalarAsync() as string;
    }

    private readonly record struct ProfileSnapshot(
        DateOnly EffectiveFrom,
        decimal? WeeklyNormHours,
        decimal? MaxOvertimeHoursPerPeriod,
        bool? OvertimeRequiresPreApproval);
}

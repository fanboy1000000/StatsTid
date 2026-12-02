using System.Text.Json;
using Npgsql;
using StatsTid.Backend.Api.AuditMappers;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Worklist;

/// <summary>
/// S138 / TASK-13803 — Docker-gated repository pins for <see cref="HrBackdateWorklistRepository"/>
/// (the HR backdate diagnostic worklist, ADR-040 D8 / Increment 3). RED-FIRST: every expected row
/// set below is DERIVED FROM THE REFINEMENT SPEC (rev 4.2, TASK-13803 + Assumptions 3/12), not
/// from observing the code — Docker is unavailable on the authoring machine, so these verify in CI.
///
/// <para>Pinned:</para>
/// <list type="bullet">
///   <item>exported-month selection = every <c>payroll_export_records</c> row whose month intersects
///     <c>[from, toExclusive)</c>; the open-ended case has no upper bound and no clock (R-5a-80), the employee's export records bound it; approved-but-not-
///     exported months (no export row) yield NOTHING;</item>
///   <item>settled-year selection, S138 / TASK-13810 (owner ruling 2026-09-03) = the ACTIVE
///     settlement (highest sequence, state ≠ REVERSED — a REVERSED-only tuple is NOT selected)
///     that the correction THREATENS, which takes TWO conjoined tests: it starts before the
///     settlement's VALUATION BOUNDARY (the last day it counted; renamed from "crystallization date" at Step-7a) AND overlaps that year's entitlement window, with a
///     conservative flag whenever either half cannot be evaluated. Both halves are pinned by the
///     case that fails without them — window-only raised a row on an ordinary present-day edit
///     (taking windows commonly run past today); boundary-only raised a row for every settlement
///     frozen after an old, narrow correction;</item>
///   <item>the SECOND settled-year entry point (<c>WriteForSkippedSettledYearsAsync</c>): a row for
///     every group the caller's revaluation ACTUALLY skipped, whatever the dates say, collapsing
///     with the date path into ONE row carrying two triggers;</item>
///   <item>append-on-open: a second trigger APPENDS to the open row with its OWN baseline (hash /
///     sequence captured at append time, never inherited), bumps version, emits the Created event
///     with <c>appended = true</c>, and returns the SAME row id;</item>
///   <item>both partial UNIQUEs at the DB level and that resolving frees the key;</item>
///   <item>resolve: version guard (stale → <see cref="OptimisticConcurrencyException"/>), the
///     Resolved event + ADR-026 row in the same tx, already-resolved refused;</item>
///   <item>the derived flags against LIVE current state (hash advanced in place; reverse-then-
///     re-settle AND bare reversal legs);</item>
///   <item>the org-subtree read filters on the employee's <c>users.primary_org_id</c>.</item>
/// </list>
/// </summary>
[Trait("Category", "Docker")]
public sealed class HrBackdateWorklistRepositoryTests : IAsyncLifetime
{
    private const string Actor = "hr_s138_actor";

    /// <summary>
    /// 2026-07-31 22:30 UTC: the last evening of July in UTC, and already 2026-08-01 00:30 in Copenhagen
    /// (CEST, UTC+02:00). The exported-month selection reads no clock since S150 R-5a-80 (an open-ended write
    /// reaches every exported month from the change's month on), so the facts that use this instant show that the
    /// answer does not depend on it; see
    /// <see cref="WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead"/>.
    /// </summary>
    private static readonly DateTimeOffset LastEveningOfJulyAlreadyAugustInCopenhagen =
        BoundaryInstants.SummerMonthEndAlreadyNextMonthInCopenhagen; // promoted at the wave-2 merge: two tasks had defined this independently

    private TestFixtures.DockerHarness _harness = null!;
    private HrBackdateWorklistRepository _repo = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _repo = RepositoryAt(TimeProvider.System);
    }

    public async Task DisposeAsync()
    {
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// The class's repository, wired against a caller-chosen clock. Every fact but the month-clip one
    /// is clock-independent and shares the <see cref="TimeProvider.System"/> instance built in
    /// <see cref="InitializeAsync"/>; the month-clip fact builds its own pinned-instant instance
    /// rather than pinning the whole class, so no other fact's timestamps move with it.
    /// </summary>
    private HrBackdateWorklistRepository RepositoryAt(TimeProvider timeProvider) =>
        new(
            _harness.Factory,
            new PostgresEventStore(_harness.Factory, new OutboxServiceContext("backend-api")),
            new BackdateWorklistRowCreatedAuditMapper(),
            new BackdateWorklistRowResolvedAuditMapper(),
            new AuditProjectionRepository(_harness.Factory),
            timeProvider);

    /// <inheritdoc cref="RepositoryAt(TimeProvider)"/>
    private HrBackdateWorklistRepository RepositoryAt(DateTimeOffset pinnedInstant) =>
        RepositoryAt(new FixedTimeProvider(pinnedInstant));

    // ════════════════════════════════════════════════════════════════════════
    // EXPORTED_MONTH selection
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task WriteForExportedMonths_SelectsMonthsIntersectingInterval_OneRowPerMonth_BaselineHashPerRow()
    {
        const string emp = "wl_emp_exp_select";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        var janId = await SeedExportAsync(emp, 2026, 1, "h-2026-01");
        var febId = await SeedExportAsync(emp, 2026, 2, "h-2026-02");
        var marId = await SeedExportAsync(emp, 2026, 3, "h-2026-03");
        var aprId = await SeedExportAsync(emp, 2026, 4, "h-2026-04");

        // Interval [10 Feb, 1 Apr): Feb (partially covered) + Mar (fully) intersect; Jan is before
        // `from`.
        // S145 R5(a): April is now flagged too. The last day, Tue 31 March, sits in a week that ends
        // Sun 5 April, which payroll settles with April, so `hi` widens from 1 Apr to Mon 6 Apr and
        // reaches April (it used to stop at 1 Apr, where the half-open interval excluded April).
        Assert.Equal(DayOfWeek.Tuesday, new DateOnly(2026, 3, 31).DayOfWeek);
        var trigger = Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 2, 10));
        var ids = await RunExportedAsync(emp, trigger, new DateOnly(2026, 2, 10), new DateOnly(2026, 4, 1));

        Assert.Equal(3, ids.Count); // S145 R5(a): was 2
        var rows = await _repo.GetOpenAsync(emp);
        Assert.Equal(3, rows.Count); // S145 R5(a): was 2
        Assert.All(rows, r => Assert.Equal(WorklistKinds.ExportedMonth, r.Kind));
        Assert.Equal(new[] { (2026, 2), (2026, 3), (2026, 4) }, rows.Select(r => (r.Year!.Value, r.Month!.Value)).ToArray()); // S145 R5(a): April added
        Assert.Equal(new[] { febId, marId, aprId }, rows.Select(r => r.ExportId!.Value).ToArray()); // S145 R5(a): April added
        Assert.Equal(new[] { "h-2026-02", "h-2026-03", "h-2026-04" }, rows.Select(r => r.Triggers.Single().BaselineContentHash).ToArray()); // S145 R5(a): April's own baseline hash
        Assert.All(rows, r =>
        {
            Assert.Equal(1L, r.Version);
            Assert.Null(r.ResolvedAt);
            Assert.Equal(Actor, r.CreatedBy);
            Assert.Null(r.EntitlementType);
            Assert.Null(r.EntitlementYear);
            var t = r.Triggers.Single();
            Assert.Equal(WorklistTriggerKinds.ProfileChange, t.Kind);
            Assert.Equal(trigger.EventId, t.EventId);
            Assert.Equal(new DateOnly(2026, 2, 10), t.EffectiveFrom);
            Assert.Equal(Actor, t.ActorId);
            Assert.Null(t.BaselineSettlementSequence);
            // Current state rides with the row: the export's CURRENT hash == the baseline right now.
            Assert.Equal(t.BaselineContentHash, r.Current.CurrentContentHash);
        });
        Assert.DoesNotContain(rows, r => r.ExportId == janId); // S145 R5(a): April is no longer excluded

        // ADR-018 D3: one Created event per row on employee-{id}, none appended; ADR-026 rows.
        var events = await OutboxEventsAsync(emp, "BackdateWorklistRowCreated");
        Assert.Equal(3, events.Count); // S145 R5(a): was 2
        Assert.All(events, e => Assert.False(e.GetProperty("appended").GetBoolean()));
        Assert.Equal(new[] { 2, 3, 4 }, events.Select(e => e.GetProperty("month").GetInt32()).OrderBy(m => m).ToArray()); // S145 R5(a): April added
        Assert.Equal(3, await CountAsync( // S145 R5(a): was 2
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'BackdateWorklistRowCreated' AND target_resource_id = @p0", emp));
        Assert.Equal(3, await CountAsync( // S145 R5(a): was 2
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'BackdateWorklistRowCreated' AND target_resource_id = @p0 AND target_org_id = 'STY_WL_A' AND visibility_scope = 'TENANT_TARGETED'", emp));
    }

    /// <summary>
    /// // S150 R-5a-80: this fact was <c>WriteForExportedMonths_OpenEnded_SelectsThroughCurrentCopenhagenMonth_NotBeyond</c>
    /// (old: 2 rows, July and August; the 2999-1 export "pins the clip" and was NOT listed). It encoded the premise R-5a-80
    /// removed: that no month after the current one can be exported. Nothing in the product compares a sent, approved or
    /// exported month with the calendar, so an open-ended write reaches EVERY exported month from the change's month on,
    /// one exported ahead of the clock included, and the worklist must list it (it never misses a paid month).
    ///
    /// <para><b>The rule now</b> (expected from R-5a-80 and the selection rule, not from a run). An open-ended write from
    /// Sunday 5 July 2026 over exports for June (before the change's month), July, August and January 2999 lists
    /// <b>3</b> rows: (2026, 7), (2026, 8) and (2999, 1). June is not listed. The selection reads no clock now; the
    /// pinned instant (2026-07-31 22:30 UTC, which is 1 August in Copenhagen) is kept to show the answer does not depend
    /// on it.</para>
    ///
    /// <para><b>Red conditions (F against <c>3b73556f</c>).</b> There the upper bound is the first day of the month after
    /// the Copenhagen today, so the 2999-1 export is dropped and <c>Assert.Equal(3, ids.Count)</c> fails with 2. Mutation
    /// <c>15011-T/L-28</c> restores that bound.</para>
    /// </summary>
    [Fact]
    public async Task WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead()
    {
        const string emp = "wl_emp_exp_open";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        // June (before `from`), July and August (in range), and January 2999 (exported far ahead of the clock).
        await SeedExportAsync(emp, 2026, 6, "h-two-back");
        await SeedExportAsync(emp, 2026, 7, "h-prev");
        await SeedExportAsync(emp, 2026, 8, "h-current");
        await SeedExportAsync(emp, 2999, 1, "h-far-future"); // S150 R-5a-80: listed (was: "pins the clip", not listed)

        var repo = RepositoryAt(LastEveningOfJulyAlreadyAugustInCopenhagen);
        var ids = await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.AgreementCodeChange, new DateOnly(2026, 7, 5)),
            from: new DateOnly(2026, 7, 5), toExclusive: null, repo: repo);

        Assert.Equal(3, ids.Count); // S150 R-5a-80: was 2
        var rows = await repo.GetOpenAsync(emp);
        Assert.Equal(
            new[] { (2026, 7), (2026, 8), (2999, 1) }, // S150 R-5a-80: (2999, 1) added
            rows.Select(r => (r.Year!.Value, r.Month!.Value)).ToArray());
    }

    [Fact]
    public async Task WriteForExportedMonths_ApprovedButNotExported_NoRowsNoEvents()
    {
        const string emp = "wl_emp_exp_none";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        // No payroll_export_records rows at all — an approved-but-not-exported month needs no row
        // (the next export reads dated history; refinement discovery 2).

        var ids = await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 1, 15)),
            new DateOnly(2026, 1, 15), null);

        Assert.Empty(ids);
        Assert.Empty(await _repo.GetOpenAsync(emp));
        Assert.Empty(await OutboxEventsAsync(emp, "BackdateWorklistRowCreated"));

        // An EMPTY / inverted interval also yields nothing, even with an export row present.
        await SeedExportAsync(emp, 2026, 1, "h1");
        Assert.Empty(await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 1, 15)),
            new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 15)));
        Assert.Empty(await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 1, 15)),
            new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 10)));
    }

    // ════════════════════════════════════════════════════════════════════════
    // Append-on-open + per-trigger baseline capture + derived flags (exported month)
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Append-on-open: a second trigger on an exported month with an open row joins that row (same id, version 2),
    /// each trigger keeping the baseline hash it saw when appended; the derived flags read the live state.
    /// <para><b>Red conditions</b> (Docker-gated — cannot run locally; CI-verified). S145 B3 (R-72, R-121): the
    /// <c>RecalcBlockedBy(row)</c> assertion rests on two Unit mutations of <c>RecalcBlockedByForTrigger</c>.
    /// MB-6r (the residual arm returns null) leaves the Wed 20 May agreement trigger unblocked: <c>[]</c>. MB-6p
    /// (PROFILE returns QUAL-149 strictly inside the month, R-117) blocks the Sun 10 May profile trigger:
    /// <c>["QUAL-149", "QUAL-209"]</c>. MB-6 does not trip it (20 May is strictly inside May).</para>
    /// </summary>
    [Fact]
    public async Task WriteForExportedMonths_AppendOnOpenRow_CapturesBaselineAtAppendTime_BumpsVersion_EmitsAppended()
    {
        const string emp = "wl_emp_exp_append";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        var exportId = await SeedExportAsync(emp, 2026, 5, "h1");

        var first = Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 5, 10));
        var firstIds = await RunExportedAsync(emp, first, new DateOnly(2026, 5, 10), new DateOnly(2026, 6, 1));
        var worklistId = Assert.Single(firstIds);

        // A correction export commits: the Payroll writer advances content_hash IN PLACE
        // (PayrollExportRecordRepository.UpdateCurrentEffectiveLinesAsync — no timestamp moves).
        await ExecAsync(
            """
            UPDATE payroll_export_records
            SET content_hash = 'h2', current_effective_lines = '[{"corrected":true}]'::jsonb
            WHERE export_id = @p0
            """, exportId);

        var second = Trigger(WorklistTriggerKinds.AgreementCodeChange, new DateOnly(2026, 5, 20));
        var secondIds = await RunExportedAsync(emp, second, new DateOnly(2026, 5, 20), new DateOnly(2026, 6, 1));

        // SAME row id (append, not a second open row); version bumped; both triggers in order,
        // EACH with the baseline it saw at ITS append time.
        Assert.Equal(worklistId, Assert.Single(secondIds));
        var row = await _repo.GetByIdWithVersionAsync(worklistId);
        Assert.NotNull(row);
        Assert.Equal(2L, row!.Version);
        Assert.Equal(2, row.Triggers.Count);
        Assert.Equal(WorklistTriggerKinds.ProfileChange, row.Triggers[0].Kind);
        Assert.Equal("h1", row.Triggers[0].BaselineContentHash);
        Assert.Equal(WorklistTriggerKinds.AgreementCodeChange, row.Triggers[1].Kind);
        Assert.Equal("h2", row.Triggers[1].BaselineContentHash); // captured NOW, never inherited
        Assert.Equal(second.EventId, row.Triggers[1].EventId);
        Assert.Single(await _repo.GetOpenAsync(emp));

        // Derived flags against the LIVE state: the first trigger's baseline is stale (recalculated
        // since), the second's is current; the ROW is recalculated only when EVERY trigger is.
        Assert.Equal("h2", row.Current.CurrentContentHash);
        Assert.True(BackdateWorklistDerivation.RecalculatedSinceForTrigger(row, row.Triggers[0]));
        Assert.False(BackdateWorklistDerivation.RecalculatedSinceForTrigger(row, row.Triggers[1]));
        Assert.False(BackdateWorklistDerivation.RecalculatedSince(row));
        // S145 B3: only the AGREEMENT trigger (Wed 20 May, mid-week in a week May settles) blocks, with the residual id; the PROFILE trigger no longer blocks (was ["QUAL-149", "QUAL-150"], owner ruling OQ-3 (a)).
        Assert.Equal(new[] { "QUAL-209" }, BackdateWorklistDerivation.RecalcBlockedBy(row));
        Assert.Null(BackdateWorklistDerivation.ReversedSince(row));

        // Events: the first Created (appended=false, rowVersion 1) + the appended one (true, 2).
        var events = await OutboxEventsAsync(emp, "BackdateWorklistRowCreated");
        Assert.Equal(2, events.Count);
        Assert.Equal(new[] { false, true }, events.Select(e => e.GetProperty("appended").GetBoolean()).ToArray());
        Assert.Equal(new[] { 1L, 2L }, events.Select(e => e.GetProperty("rowVersion").GetInt64()).ToArray());
        Assert.Equal("h2", events[1].GetProperty("baselineContentHash").GetString());
        Assert.All(events, e => Assert.Equal(worklistId, e.GetProperty("worklistId").GetGuid()));
    }

    // ════════════════════════════════════════════════════════════════════════
    // SETTLED_YEAR selection
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// S138 / TASK-13810 — the DATE rule (both halves conjoined): a settlement is flagged when the
    /// correction reaches back PAST the moment it was frozen AND overlaps that year's entitlement
    /// window. Three settlements, one correction, all three answers pinned — plus the
    /// reverse-then-re-settle baseline (the ACTIVE row is the highest sequence, not the REVERSED
    /// one) and a bare-reversal employee who has no active settlement at all.
    /// </summary>
    [Fact]
    public async Task WriteForSettledYears_SelectsOnlySettlementsFrozenAfterTheCorrection_ReversedOnly_NotActive()
    {
        await EnsureVacationConfigAsync(resetMonth: 9);

        // The correction is June 2025. Employee A, three settlements:
        //   VACATION 2023  window [1 Sep 2023, 31 Aug 2024] + taking → 31 Dec 2024, frozen
        //                  31 Aug 2024 — BOTH halves fail (June 2025 is outside the window AND
        //                  after the freeze) ⇒ no row.
        //   VACATION 2024  window [1 Sep 2024, 31 Aug 2025] contains June 2025, frozen 31 Aug 2025
        //                  ⇒ both halves hold. Reverse-then-re-settled (seq 1 REVERSED, seq 2
        //                  SETTLED, the ADR-033 D4/D5 shape) ⇒ row, baseline = seq 2.
        //   SPECIAL_HOLIDAY 2024 taking window [1 May 2025, 30 Apr 2026] contains June 2025, frozen
        //                  30 Apr 2026 ⇒ both halves hold ⇒ row.
        const string empA = "wl_emp_set_a";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, empA, "STY_WL_A");
        await SeedSettlementAsync(empA, "VACATION", 2023, 1, "SETTLED", new DateOnly(2024, 8, 31));
        await SeedSettlementAsync(empA, "VACATION", 2024, 1, "REVERSED", new DateOnly(2025, 8, 31));
        await SeedSettlementAsync(empA, "VACATION", 2024, 2, "SETTLED", new DateOnly(2025, 8, 31));
        await SeedSettlementAsync(empA, "SPECIAL_HOLIDAY", 2024, 1, "SETTLED", new DateOnly(2026, 4, 30));

        // Employee B: VACATION 2024 REVERSED only (bare reversal, no re-settle) — NOT active.
        const string empB = "wl_emp_set_b";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, empB, "STY_WL_A");
        await SeedSettlementAsync(empB, "VACATION", 2024, 1, "REVERSED", new DateOnly(2025, 8, 31));

        var from = new DateOnly(2025, 6, 1);
        var to = new DateOnly(2025, 7, 1);
        var trigger = Trigger(WorklistTriggerKinds.EmploymentCategoryChange, from);

        var idsA = await RunSettledAsync(empA, trigger, from, to);
        var idsB = await RunSettledAsync(empB, trigger, from, to);

        Assert.Equal(2, idsA.Count);
        Assert.Empty(idsB);
        Assert.Empty(await _repo.GetOpenAsync(empB));

        var rowsA = await _repo.GetOpenAsync(empA);
        Assert.Equal(2, rowsA.Count);
        Assert.All(rowsA, r =>
        {
            Assert.Equal(WorklistKinds.SettledYear, r.Kind);
            Assert.Null(r.Year);
            Assert.Null(r.Month);
            Assert.Null(r.ExportId);
            Assert.Equal(1L, r.Version);
            Assert.Null(r.Triggers.Single().BaselineContentHash);
        });
        var vacation = Assert.Single(rowsA, r => r.EntitlementType == "VACATION");
        Assert.Equal(2024, vacation.EntitlementYear);
        Assert.Equal(2, vacation.Triggers.Single().BaselineSettlementSequence); // the ACTIVE (highest) row, not the REVERSED seq 1
        Assert.Equal("SETTLED", vacation.Triggers.Single().BaselineSettlementState);
        Assert.Equal(2, vacation.Current.HighestSettlementSequence);
        Assert.Equal(new[] { 1 }, vacation.Current.ReversedSettlementSequences.OrderBy(s => s).ToArray());
        Assert.False(BackdateWorklistDerivation.ReversedSince(vacation)); // baseline 2 is the live one

        var special = Assert.Single(rowsA, r => r.EntitlementType == "SPECIAL_HOLIDAY");
        Assert.Equal(2024, special.EntitlementYear);
        Assert.Equal(1, special.Triggers.Single().BaselineSettlementSequence);

        // Outside its window AND frozen before the correction begins — untouchable either way.
        Assert.DoesNotContain(rowsA, r => r.EntitlementType == "VACATION" && r.EntitlementYear == 2023);

        var events = await OutboxEventsAsync(empA, "BackdateWorklistRowCreated");
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal("SETTLED_YEAR", e.GetProperty("kind").GetString()));
        Assert.Equal(2, await CountAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'BackdateWorklistRowCreated' AND target_resource_id = @p0", empA));
    }

    /// <summary>
    /// S138 / TASK-13810 — THE FALSE POSITIVE THE RULING REMOVES, stated as one falsifiable fact,
    /// and the reason the FREEZE-MOMENT half is load-bearing. A VACATION ferieår 2024 (reset_month
    /// 9) is frozen on 31 Aug 2025; its TAKING window runs on to the §21 deadline of 31 Dec 2025. A
    /// correction dated 1 Oct 2025 therefore sits INSIDE that taking window, so the geometry half
    /// holds and the OLD window-only rule raised a SETTLED_YEAR row — but it starts AFTER the
    /// boundary, so nothing the settlement valued can have moved. No row.
    /// </summary>
    [Fact]
    public async Task WriteForSettledYears_CorrectionAfterTheFreeze_RaisesNothing_EvenInsideTheTakingWindow()
    {
        await EnsureVacationConfigAsync(resetMonth: 9);

        const string emp = "wl_emp_set_afterfreeze";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedSettlementAsync(emp, "VACATION", 2024, 1, "SETTLED", new DateOnly(2025, 8, 31));

        var from = new DateOnly(2025, 10, 1);
        var ids = await RunSettledAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, from), from, new DateOnly(2025, 11, 1));

        Assert.Empty(ids);
        Assert.Empty(await _repo.GetOpenAsync(emp));
        Assert.Empty(await OutboxEventsAsync(emp, "BackdateWorklistRowCreated"));
    }

    /// <summary>
    /// S138 / TASK-13810 — the conservative leg of the FREEZE-MOMENT half, exercised through the
    /// conjunction. When the settlement's snapshot carries no usable valuation-boundary date, that half
    /// cannot exonerate the year, so a correction whose interval DOES overlap the year's window is
    /// flagged rather than silently skipped: a dismissable row beats a stale settlement nobody was
    /// told about. Both unusable shapes are pinned — the key ABSENT, and the key present holding the
    /// <c>0001-01-01</c> that an uninitialized snapshot serializes. The geometry half is deliberately
    /// SATISFIED here so the boundary half is the only thing under test; the sibling assertion below
    /// shows an unknown boundary does not rescue a correction that misses the window.
    /// </summary>
    [Fact]
    public async Task WriteForSettledYears_UnreadableBoundary_FlagsConservatively_BothShapes()
    {
        await EnsureVacationConfigAsync(resetMonth: 9);

        const string emp = "wl_emp_set_noboundary";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedSettlementAsync(emp, "VACATION", 2024, 1, "SETTLED");                    // '{}' — key absent
        await SeedSettlementAsync(emp, "SPECIAL_HOLIDAY", 2024, 1, "SETTLED", default(DateOnly)); // "0001-01-01"

        // June 2025 lies inside VACATION 2024's accrual window [1 Sep 2024, 31 Aug 2025] AND inside
        // SPECIAL_HOLIDAY 2024's taking window [1 May 2025, 30 Apr 2026]. Neither boundary can be
        // read ⇒ both flagged.
        var from = new DateOnly(2025, 6, 1);
        var ids = await RunSettledAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, from), from, new DateOnly(2025, 7, 1));

        Assert.Equal(2, ids.Count);
        var rows = await _repo.GetOpenAsync(emp);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(WorklistKinds.SettledYear, r.Kind));

        // A second employee, same unreadable snapshots, a correction that MISSES both windows
        // (Feb 2023 predates every window here): the unknown boundary does not rescue it.
        const string other = "wl_emp_set_noboundary_miss";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, other, "STY_WL_A");
        await SeedSettlementAsync(other, "VACATION", 2024, 1, "SETTLED");
        var missFrom = new DateOnly(2023, 2, 1);
        Assert.Empty(await RunSettledAsync(other, Trigger(WorklistTriggerKinds.ProfileChange, missFrom),
            missFrom, new DateOnly(2023, 3, 1)));
    }

    /// <summary>
    /// S138 / TASK-13810 (conjunction ruled 2026-09-03) — the reason the GEOMETRY half is
    /// load-bearing, as the mirror of the false-positive pin above. One narrow, OLD correction (a
    /// single week of March 2021) against two settled ferieår, BOTH frozen after it:
    ///   • VACATION 2020 — accrual [1 Sep 2020, 31 Aug 2021], frozen 31 Aug 2021: the week is inside
    ///     it ⇒ ROW;
    ///   • VACATION 2024 — accrual [1 Sep 2024, 31 Aug 2025], frozen 31 Aug 2025: the week merely
    ///     PREDATES the freeze and is nowhere near the window ⇒ NO row.
    /// Under the freeze-moment half alone, correcting one week of 2020 would raise a row for 2020
    /// and for every year settled since — dismissals crowding out the one true row.
    /// </summary>
    [Fact]
    public async Task WriteForSettledYears_OldNarrowCorrection_FlagsOnlyTheYearWhoseWindowItOverlaps()
    {
        await EnsureVacationConfigAsync(resetMonth: 9);

        const string emp = "wl_emp_set_narrow_old";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedSettlementAsync(emp, "VACATION", 2020, 1, "SETTLED", new DateOnly(2021, 8, 31));
        await SeedSettlementAsync(emp, "VACATION", 2024, 1, "SETTLED", new DateOnly(2025, 8, 31));

        var from = new DateOnly(2021, 3, 1);
        var ids = await RunSettledAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, from),
            from, new DateOnly(2021, 3, 8));

        Assert.Single(ids);
        var row = Assert.Single(await _repo.GetOpenAsync(emp));
        Assert.Equal("VACATION", row.EntitlementType);
        Assert.Equal(2020, row.EntitlementYear);
        Assert.Single(await OutboxEventsAsync(emp, "BackdateWorklistRowCreated"));
    }

    [Fact]
    public async Task WriteForSettledYears_AppendOnOpenRow_BaselineSequenceCapturedAtAppendTime_ReversedSinceBothLegs()
    {
        await EnsureVacationConfigAsync(resetMonth: 9);

        // Leg 1 — reverse-then-re-settle (the correct ADR-033 D4/D5 fix).
        const string empA = "wl_emp_set_append";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, empA, "STY_WL_A");
        await SeedSettlementAsync(empA, "VACATION", 2024, 1, "SETTLED", new DateOnly(2025, 8, 31));
        var from = new DateOnly(2025, 3, 1); // before the 31 Aug 2025 freeze ⇒ the date rule selects
        var to = new DateOnly(2025, 4, 1);

        var firstIds = await RunSettledAsync(empA, Trigger(WorklistTriggerKinds.ProfileChange, from), from, to);
        var worklistId = Assert.Single(firstIds);

        await ExecAsync("UPDATE vacation_settlements SET settlement_state = 'REVERSED' WHERE employee_id = @p0 AND entitlement_type = 'VACATION' AND entitlement_year = 2024 AND sequence = 1", empA);
        await SeedSettlementAsync(empA, "VACATION", 2024, 2, "SETTLED", new DateOnly(2025, 8, 31));

        var secondIds = await RunSettledAsync(empA, Trigger(WorklistTriggerKinds.AgreementCodeChange, from), from, to);
        Assert.Equal(worklistId, Assert.Single(secondIds));

        var row = await _repo.GetByIdWithVersionAsync(worklistId);
        Assert.NotNull(row);
        Assert.Equal(2L, row!.Version);
        Assert.Equal(2, row.Triggers.Count);
        Assert.Equal(1, row.Triggers[0].BaselineSettlementSequence);
        Assert.Equal("SETTLED", row.Triggers[0].BaselineSettlementState); // what it saw THEN
        Assert.Equal(2, row.Triggers[1].BaselineSettlementSequence);      // captured NOW
        Assert.Equal(2, row.Current.HighestSettlementSequence);
        Assert.Contains(1, row.Current.ReversedSettlementSequences);
        Assert.True(BackdateWorklistDerivation.ReversedSinceForTrigger(row, row.Triggers[0]));
        Assert.False(BackdateWorklistDerivation.ReversedSinceForTrigger(row, row.Triggers[1]));
        Assert.False(BackdateWorklistDerivation.ReversedSince(row));
        Assert.Null(BackdateWorklistDerivation.RecalculatedSince(row));
        Assert.Empty(BackdateWorklistDerivation.RecalcBlockedBy(row)); // never a re-plan blocker on a settled-year row

        var events = await OutboxEventsAsync(empA, "BackdateWorklistRowCreated");
        Assert.Equal(new[] { false, true }, events.Select(e => e.GetProperty("appended").GetBoolean()).ToArray());
        Assert.Equal(2, events[1].GetProperty("baselineSettlementSequence").GetInt32());

        // Leg 2 — a BARE reversal (no re-settle yet): the baseline row itself is now REVERSED.
        const string empB = "wl_emp_set_bare";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, empB, "STY_WL_A");
        await SeedSettlementAsync(empB, "VACATION", 2024, 1, "SETTLED", new DateOnly(2025, 8, 31));
        var bareId = Assert.Single(await RunSettledAsync(empB, Trigger(WorklistTriggerKinds.ProfileChange, from), from, to));
        await ExecAsync("UPDATE vacation_settlements SET settlement_state = 'REVERSED' WHERE employee_id = @p0 AND entitlement_type = 'VACATION' AND entitlement_year = 2024 AND sequence = 1", empB);

        var bare = await _repo.GetByIdWithVersionAsync(bareId);
        Assert.NotNull(bare);
        Assert.Equal(1, bare!.Current.HighestSettlementSequence);
        Assert.Equal(new[] { 1 }, bare.Current.ReversedSettlementSequences.ToArray());
        Assert.True(BackdateWorklistDerivation.ReversedSince(bare));
    }

    // ════════════════════════════════════════════════════════════════════════
    // SETTLED_YEAR — the SKIP path (S138 / TASK-13810)
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The half of the ruling that dates cannot express. The revaluation refused to re-record a
    /// (type, year) group because that holiday year is settled; the correction was therefore
    /// WITHHELD, and HR must be told — even when the correction starts AFTER the freeze and the
    /// date rule (correctly) raises nothing. The dates here are exactly the "no row" case pinned
    /// above, so the row this produces can only have come from the skip path.
    /// </summary>
    [Fact]
    public async Task WriteForSkippedSettledYears_RaisesARow_EvenWhenTheDateRuleDoesNot()
    {
        await EnsureVacationConfigAsync(resetMonth: 9);

        const string emp = "wl_emp_skip_only";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedSettlementAsync(emp, "VACATION", 2024, 1, "SETTLED", new DateOnly(2025, 8, 31));

        var from = new DateOnly(2025, 10, 1); // after the freeze — the date path stays silent
        var trigger = Trigger(WorklistTriggerKinds.ProfileChange, from);
        Assert.Empty(await RunSettledAsync(emp, trigger, from, new DateOnly(2025, 11, 1)));

        var ids = await RunSkippedAsync(emp, trigger, new[] { ("VACATION", 2024) });

        Assert.Single(ids);
        var row = Assert.Single(await _repo.GetOpenAsync(emp));
        Assert.Equal(WorklistKinds.SettledYear, row.Kind);
        Assert.Equal("VACATION", row.EntitlementType);
        Assert.Equal(2024, row.EntitlementYear);
        Assert.Equal(1L, row.Version);
        var stored = Assert.Single(row.Triggers);
        Assert.Equal(WorklistTriggerKinds.ProfileChange, stored.Kind);
        Assert.Equal(1, stored.BaselineSettlementSequence);   // the baseline is captured, exactly as on the date path
        Assert.Equal("SETTLED", stored.BaselineSettlementState);
        Assert.Null(stored.BaselineContentHash);

        var created = Assert.Single(await OutboxEventsAsync(emp, "BackdateWorklistRowCreated"));
        Assert.Equal("SETTLED_YEAR", created.GetProperty("kind").GetString());
        Assert.False(created.GetProperty("appended").GetBoolean());
    }

    /// <summary>
    /// A year reached by BOTH paths in one transaction — the shape the profile PUT produces for a
    /// genuine backdate into a settled year — collapses to ONE worklist row carrying TWO triggers,
    /// via the same partial UNIQUE and the same append semantics. HR works the year once; the row
    /// records both reasons honestly.
    /// </summary>
    [Fact]
    public async Task BothSettledYearPaths_InOneTransaction_YieldOneRowWithTwoTriggers()
    {
        await EnsureVacationConfigAsync(resetMonth: 9);

        const string emp = "wl_emp_both_paths";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedSettlementAsync(emp, "VACATION", 2024, 1, "SETTLED", new DateOnly(2025, 8, 31));

        var from = new DateOnly(2025, 3, 1); // BEFORE the freeze — the date path selects too
        var trigger = Trigger(WorklistTriggerKinds.ProfileChange, from);

        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var dateIds = await _repo.WriteForSettledYearsAsync(
            conn, tx, emp, trigger, from, new DateOnly(2025, 4, 1), CancellationToken.None);
        var skipIds = await _repo.WriteForSkippedSettledYearsAsync(
            conn, tx, emp, trigger, new[] { ("VACATION", 2024) }, CancellationToken.None);
        await tx.CommitAsync();

        Assert.Equal(Assert.Single(dateIds), Assert.Single(skipIds)); // the SAME row

        var row = Assert.Single(await _repo.GetOpenAsync(emp));
        Assert.Equal(2L, row.Version);
        Assert.Equal(2, row.Triggers.Count);
        Assert.All(row.Triggers, t => Assert.Equal(1, t.BaselineSettlementSequence));

        var events = await OutboxEventsAsync(emp, "BackdateWorklistRowCreated");
        Assert.Equal(new[] { false, true }, events.Select(e => e.GetProperty("appended").GetBoolean()).ToArray());
    }

    /// <summary>
    /// Degrade, do not fail (S138 Step-7a — this pin previously demanded the opposite).
    ///
    /// <para>
    /// The caller reports a skip because IT saw an ACTIVE settlement in this same transaction. This
    /// path's own lookup is stricter, so the two can in principle disagree — unreachable through
    /// production writes today (the ADR-033 D5 state machine plus the single-active unique index
    /// keep them aligned), but the schema permits it. The ORIGINAL pin required an
    /// <c>InvalidOperationException</c> here, on the reasoning that dropping the row would hide the
    /// thing the path exists to surface. That reasoning was half right and the remedy was wrong:
    /// this code runs INSIDE the correction's transaction, so throwing rolls back and answers 500,
    /// DESTROYING a valid correction because a diagnostic note could not be decorated. The
    /// correction is the user's work; the row is our comment about it.
    /// </para>
    ///
    /// <para>
    /// So the row IS raised, with no baseline — <c>reversedSince</c> then reads "unknown", which is
    /// the honest answer when the settlement state is inconsistent, and a diagnostic list is exactly
    /// where an inconsistency belongs. Nothing is hidden and nothing is lost.
    /// </para>
    /// </summary>
    [Fact]
    public async Task WriteForSkippedSettledYears_TupleWithNoActiveSettlement_DegradesToAnUnknownBaseline()
    {
        const string emp = "wl_emp_skip_ghost";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedSettlementAsync(emp, "VACATION", 2024, 1, "REVERSED", new DateOnly(2025, 8, 31));

        var trigger = Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2025, 3, 1));
        var ids = await RunSkippedAsync(emp, trigger, new[] { ("VACATION", 2024) });

        Assert.Single(ids);
        var row = Assert.Single(await _repo.GetOpenAsync(emp));
        var stored = Assert.Single(row.Triggers);
        Assert.Equal(WorklistTriggerKinds.ProfileChange, stored.Kind);
        // The whole point: raised, but with NO baseline, so the read side says "unknown"
        // rather than inventing a sequence it could not observe.
        Assert.Null(stored.BaselineSettlementSequence);
        // …and the HR-visible consequence, not just the stored null: the derivation answers UNKNOWN,
        // never a reassuring false, at both the trigger and the row level (post-close Codex NOTE).
        Assert.Null(BackdateWorklistDerivation.ReversedSinceForTrigger(row, stored));
        Assert.Null(BackdateWorklistDerivation.ReversedSince(row));
    }

    /// <summary>An empty skip list is a no-op — the caller passes it on every ordinary correction.</summary>
    [Fact]
    public async Task WriteForSkippedSettledYears_EmptyList_WritesNothing()
    {
        const string emp = "wl_emp_skip_empty";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedSettlementAsync(emp, "VACATION", 2024, 1, "SETTLED", new DateOnly(2025, 8, 31));

        var ids = await RunSkippedAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2025, 3, 1)),
            Array.Empty<(string, int)>());

        Assert.Empty(ids);
        Assert.Empty(await _repo.GetOpenAsync(emp));
    }

    // ════════════════════════════════════════════════════════════════════════
    // Partial UNIQUEs at the DB level + resolve frees the key
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task PartialUniques_OneOpenRowPerKey_BothKinds_ResolvedRowFreesKey()
    {
        const string emp = "wl_emp_unique";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        var exportId = await SeedExportAsync(emp, 2026, 7, "h1");
        var monthId = Assert.Single(await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 7, 10)),
            new DateOnly(2026, 7, 10), new DateOnly(2026, 8, 1)));

        const string triggerJson =
            """[{"kind":"PROFILE_CHANGE","eventId":"22222222-2222-2222-2222-222222222222","effectiveFrom":"2026-07-10","appendedAt":"2026-09-03T08:00:00+00:00","actorId":"x","baselineContentHash":"h1"}]""";

        var dupMonth = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(
            """
            INSERT INTO hr_backdate_worklist (worklist_id, employee_id, kind, year, month, export_id, triggers, created_by)
            VALUES (@p0, @p1, 'EXPORTED_MONTH', 2026, 7, @p2, @p3::jsonb, 'x')
            """, Guid.NewGuid(), emp, exportId, triggerJson));
        Assert.Equal("23505", dupMonth.SqlState);

        await ExecAsync(
            """
            INSERT INTO hr_backdate_worklist (worklist_id, employee_id, kind, entitlement_type, entitlement_year, triggers, created_by)
            VALUES (@p0, @p1, 'SETTLED_YEAR', 'VACATION', 2025, @p2::jsonb, 'x')
            """, Guid.NewGuid(), emp, triggerJson);
        var dupYear = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(
            """
            INSERT INTO hr_backdate_worklist (worklist_id, employee_id, kind, entitlement_type, entitlement_year, triggers, created_by)
            VALUES (@p0, @p1, 'SETTLED_YEAR', 'VACATION', 2025, @p2::jsonb, 'x')
            """, Guid.NewGuid(), emp, triggerJson));
        Assert.Equal("23505", dupYear.SqlState);

        // Resolve the month row through the repository → its key is free; the next correction
        // opens a FRESH row (version 1, ONE trigger — its own history, not the resolved row's).
        await RunResolveAsync(monthId, expectedVersion: 1, WorklistResolutions.Dismissed, "S138 pin");
        var freshId = Assert.Single(await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 7, 12)),
            new DateOnly(2026, 7, 12), new DateOnly(2026, 8, 1)));
        Assert.NotEqual(monthId, freshId);
        var fresh = await _repo.GetByIdWithVersionAsync(freshId);
        Assert.Equal(1L, fresh!.Version);
        Assert.Single(fresh.Triggers);
        Assert.Equal(2, (await _repo.GetAllAsync(emp)).Count(r => r.Kind == WorklistKinds.ExportedMonth));
        Assert.Single((await _repo.GetOpenAsync(emp)).Where(r => r.Kind == WorklistKinds.ExportedMonth));
    }

    // ════════════════════════════════════════════════════════════════════════
    // Resolve
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// S144 / TASK-14401 — the resolve version guard, and the pin that the recalculation-blocked
    /// refusal does not fire on an unblocked row (S144's FENCEPOST pin; since S145 Stage B the row
    /// is unblocked by its trigger's kind, not its date).
    ///
    /// <para><b>Plain language.</b> S145 B3 (docstring reworded; the seed is unchanged): the seeded
    /// trigger is a PROFILE_CHANGE effective on 1 August. Since Stage B a profile change never
    /// blocks a month, because payroll pays such a month part by part, so this row is unblocked
    /// whatever the date of the trigger. (Before Stage B the date mattered: QUAL-149 blocked only a
    /// trigger strictly inside the month, and the 1st was the fencepost.) A RECALCULATED
    /// resolution on this row must therefore succeed and record an EMPTY block set — this is the pin
    /// that the refusal does not fire on an unblocked row.</para>
    ///
    /// <para><b>Red conditions.</b> (1) S145 B3 (R-117): no derivation mutation of this sprint trips
    /// it. MB-6p restores Stage A's profile arm (QUAL-149 only strictly inside the month), and the 1st
    /// is not strictly inside; MB-6 and MB-6r touch only AGREEMENT triggers; and the old <c>&gt;=</c>
    /// in <c>IsStrictlyInsideMonth</c> no longer applies, because the derivation does not call that
    /// method. A derivation that blocked a PROFILE trigger on any date would trip it: the fresh
    /// RECALCULATED call would throw the blocked exception. (2) Stamp a
    /// non-empty or NULL set for an unblocked row → the event's <c>blockedBy</c> is not an empty array
    /// / <c>resolution_blocked_by = '{}'</c> counts 0. (3) Run the already-resolved check AFTER the
    /// version guard → the stale-version-1 repeat throws <see cref="OptimisticConcurrencyException"/>
    /// instead of <see cref="BackdateWorklistAlreadyResolvedException"/>.</para>
    /// </summary>
    [Fact]
    public async Task Resolve_VersionGuard_StaleThrows_FreshBumpsVersion_EmitsResolvedEvent_RepeatRefused_UnknownNotFound()
    {
        const string emp = "wl_emp_resolve";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedExportAsync(emp, 2026, 8, "h1");
        var id = Assert.Single(await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 8, 1)),
            new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 1)));

        // Stale token → OptimisticConcurrencyException carrying expected/actual (the endpoint's 412 body).
        var stale = await Assert.ThrowsAsync<OptimisticConcurrencyException>(
            () => RunResolveAsync(id, expectedVersion: 99, WorklistResolutions.Recalculated, "stale"));
        Assert.Equal(99L, stale.ExpectedVersion);
        Assert.Equal(1L, stale.ActualVersion);
        Assert.Null((await _repo.GetByIdWithVersionAsync(id))!.ResolvedAt); // nothing written
        Assert.Empty(await OutboxEventsAsync(emp, "BackdateWorklistRowResolved"));

        // Fresh token → resolved; version 1 → 2; the operator's verb + reason recorded.
        var result = await RunResolveAsync(id, expectedVersion: 1, WorklistResolutions.Recalculated, "Re-planned via /api/payroll/recalculate");
        Assert.Equal(1L, result.VersionBefore);
        Assert.Equal(2L, result.NewVersion);
        Assert.Equal(emp, result.EmployeeId);
        var row = await _repo.GetByIdWithVersionAsync(id);
        Assert.NotNull(row!.ResolvedAt);
        Assert.Equal(Actor, row.ResolvedBy);
        Assert.Equal(WorklistResolutions.Recalculated, row.Resolution);
        Assert.Equal("Re-planned via /api/payroll/recalculate", row.ResolutionReason);
        Assert.Equal(2L, row.Version);
        Assert.Empty(await _repo.GetOpenAsync(emp));
        Assert.Single(await _repo.GetAllAsync(emp));

        // The Resolved event + its ADR-026 row ARE the audit record (W8).
        var resolved = Assert.Single(await OutboxEventsAsync(emp, "BackdateWorklistRowResolved"));
        Assert.Equal(id, resolved.GetProperty("worklistId").GetGuid());
        Assert.Equal("RECALCULATED", resolved.GetProperty("resolution").GetString());
        Assert.Equal(1L, resolved.GetProperty("versionBefore").GetInt64());
        Assert.Equal(2L, resolved.GetProperty("versionAfter").GetInt64());
        Assert.Equal(1, resolved.GetProperty("triggerCount").GetInt32());
        // S144: nothing blocked (S145 B3: a PROFILE trigger never blocks) → the event carries an EMPTY array and the row
        // is stamped with the EMPTY set (not NULL — NULL means "still open").
        var blockedBy = resolved.GetProperty("blockedBy");
        Assert.Equal(JsonValueKind.Array, blockedBy.ValueKind);
        Assert.Empty(blockedBy.EnumerateArray());
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM hr_backdate_worklist WHERE worklist_id = @p0 AND resolution_blocked_by = '{}'", id));
        Assert.Equal(1, await CountAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'BackdateWorklistRowResolved' AND target_resource_id = @p0 AND target_org_id = 'STY_WL_A'", emp));

        // Already resolved → refused even with the fresh token; unknown id → KeyNotFound.
        await Assert.ThrowsAsync<BackdateWorklistAlreadyResolvedException>(
            () => RunResolveAsync(id, expectedVersion: 2, WorklistResolutions.Dismissed, "again"));
        // S144: ...and refused with a STALE version too (already-resolved outranks the version guard).
        await Assert.ThrowsAsync<BackdateWorklistAlreadyResolvedException>(
            () => RunResolveAsync(id, expectedVersion: 1, WorklistResolutions.Dismissed, "again-stale"));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => RunResolveAsync(Guid.NewGuid(), expectedVersion: 1, WorklistResolutions.Dismissed, "ghost"));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => RunResolveAsync(id, expectedVersion: 2, "IGNORED", "bad verb"));
    }

    // ── S144 / TASK-14405 — the block is binding for RECALCULATED where the row is LOCKED ───
    //
    // Plain language: a worklist row whose month contains a mid-week agreement change is "blocked"
    // (S145 B3: QUAL-209 - a Monday-Sunday week cannot be judged under two agreements, so payroll
    // refuses to re-plan such a month; before Stage B a mid-month PROFILE change blocked it, as
    // QUAL-149). Until S144 the endpoint only
    // showed that as a flag, and the verb RECALCULATED could still be recorded — an HR "I
    // recalculated it" assertion for a month that could not have been. Now the repository
    // (which holds the row lock) refuses RECALCULATED on a blocked row, and the new verb
    // HANDLED_MANUALLY records "paid by hand" together with WHICH blocks were in force.
    //
    // Three SEPARATE facts (one mutation each, attributable in the evidence runs): a fact stops
    // at its first failed assertion, so folding them together would let one mutation mask another.
    // S145 B3: the blocked row is seeded via an AGREEMENT_CODE_CHANGE trigger on Wed 2026-08-19 (a
    // non-Monday inside a week August settles, so the residual QUAL-209 applies; the week-rule
    // matrix is pinned in unit). It was a PROFILE_CHANGE on Sat 2026-08-15, which no longer blocks.

    private async Task<Guid> SeedBlockedAugustRowAsync(string employeeId)
    {
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, employeeId, "STY_WL_A");
        await SeedExportAsync(employeeId, 2026, 8, "h1");
        return Assert.Single(await RunExportedAsync(employeeId,
            Trigger(WorklistTriggerKinds.AgreementCodeChange, new DateOnly(2026, 8, 19)), // S145 B3: was PROFILE_CHANGE on 2026-08-15
            new DateOnly(2026, 8, 19), new DateOnly(2026, 9, 1)));
    }

    /// <summary>
    /// (1a) RECALCULATED on a blocked row, matching version → <see cref="BackdateWorklistRecalcBlockedException"/>
    /// carrying the worklist id and <c>BlockedBy = ["QUAL-209"]</c> (S145 B3: the residual; was QUAL-149); the fact observes NOTHING
    /// COMMITTED: the row is still open at version 1, no <c>BackdateWorklistRowResolved</c> event,
    /// no audit row. Stated plainly, this does NOT prove the refusal precedes any write: the
    /// helper's transaction is disposed (rolled back) when the exception propagates, so a write
    /// made before the throw would be undone and the assertions would still pass. It pins the
    /// outcome (nothing persisted), not the order of the throw relative to the write.
    ///
    /// Red conditions (Docker-gated — cannot run locally; CI-verified): mutation M-1 — in
    /// <c>HrBackdateWorklistRepository.ResolveAsync</c> remove the
    /// <c>throw new BackdateWorklistRecalcBlockedException(…)</c> branch. The row then resolves
    /// normally and <c>Assert.ThrowsAsync&lt;BackdateWorklistRecalcBlockedException&gt;</c> trips
    /// (no exception thrown). Observed in evidence run 1 (E1) at close.
    /// S145 B3, also: MB-6r (TASK-14521's Unit mutation: the residual arm returns null) leaves the
    /// seeded Wed 19 Aug agreement trigger unblocked, so the same assertion trips.
    /// </summary>
    [Fact]
    public async Task Resolve_Recalculated_OnBlockedRow_ThrowsRecalcBlocked_WritesNothing()
    {
        const string emp = "wl_emp_blocked_recalc";
        var id = await SeedBlockedAugustRowAsync(emp);

        var ex = await Assert.ThrowsAsync<BackdateWorklistRecalcBlockedException>(
            () => RunResolveAsync(id, expectedVersion: 1, WorklistResolutions.Recalculated, "Re-planned"));

        Assert.Equal(id, ex.WorklistId);
        Assert.Equal(new[] { "QUAL-209" }, ex.BlockedBy); // S145 B3: the residual (was QUAL-149)

        var row = await _repo.GetByIdWithVersionAsync(id);
        Assert.Null(row!.ResolvedAt);
        Assert.Null(row.Resolution);
        Assert.Equal(1L, row.Version);
        Assert.Single(await _repo.GetOpenAsync(emp));
        Assert.Empty(await OutboxEventsAsync(emp, "BackdateWorklistRowResolved"));
        Assert.Equal(0, await CountAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'BackdateWorklistRowResolved' AND target_resource_id = @p0", emp));
    }

    /// <summary>
    /// (1b) PRECEDENCE: RECALCULATED with a STALE version on a blocked row → the version guard
    /// answers first (<see cref="OptimisticConcurrencyException"/>, expected 99 / actual 1), not the
    /// block. A stale token means the caller is looking at an outdated row — telling them "blocked"
    /// about data they no longer hold would be a verdict on a snapshot the lock has not confirmed.
    ///
    /// Red conditions (Docker-gated — cannot run locally; CI-verified): mutation M-3 — in
    /// <c>ResolveAsync</c> move the block check BEFORE the version guard. The call then throws
    /// <see cref="BackdateWorklistRecalcBlockedException"/> and
    /// <c>Assert.ThrowsAsync&lt;OptimisticConcurrencyException&gt;</c> trips. Observed in evidence
    /// run 2 (E2, M-3 alone — M-1 and M-3 cancel each other in one build) at close.
    /// S145 B3: MB-6r does not trip this fact on its own (a stale token is refused before any block
    /// is derived), so it stays attributable to M-3 only.
    /// </summary>
    [Fact]
    public async Task Resolve_Recalculated_OnBlockedRow_StaleVersion_ThrowsConcurrencyBeforeBlock()
    {
        const string emp = "wl_emp_blocked_stale";
        var id = await SeedBlockedAugustRowAsync(emp);

        var stale = await Assert.ThrowsAsync<OptimisticConcurrencyException>(
            () => RunResolveAsync(id, expectedVersion: 99, WorklistResolutions.Recalculated, "stale"));

        Assert.Equal(99L, stale.ExpectedVersion);
        Assert.Equal(1L, stale.ActualVersion);
        Assert.Null((await _repo.GetByIdWithVersionAsync(id))!.ResolvedAt);
        Assert.Empty(await OutboxEventsAsync(emp, "BackdateWorklistRowResolved"));
    }

    /// <summary>
    /// (1c) HANDLED_MANUALLY on the same blocked row SUCCEEDS (that is the point of the verb) and
    /// records the block set that was in force — on the ROW (<c>ResolutionBlockedBy</c>) and in the
    /// EVENT (<c>blockedBy</c>, the audit record) — both exactly <c>["QUAL-209"]</c> (S145 B3: the residual; was QUAL-149).
    ///
    /// Red conditions (Docker-gated — cannot run locally; CI-verified): mutation M-2 — in
    /// <c>ResolveAsync</c> stamp <c>Array.Empty&lt;string&gt;()</c> (<c>{}</c>) on the write and the
    /// event instead of the derived <c>blockedBy</c>. <c>ResolutionBlockedBy</c> then reads <c>[]</c>
    /// and <c>Assert.Equal(new[] { "QUAL-209" }, row.ResolutionBlockedBy)</c> trips. Observed in
    /// evidence run 1 (E1) at close; it also trips TASK-14401's endpoint stamp facts.
    /// S145 B3, also: MB-6r (the residual arm returns null) stamps an empty set for the seeded Wed
    /// 19 Aug agreement trigger, so the same assertion trips.
    /// </summary>
    [Fact]
    public async Task Resolve_HandledManually_OnBlockedRow_StampsBlockSetOnRowAndEvent()
    {
        const string emp = "wl_emp_blocked_manual";
        var id = await SeedBlockedAugustRowAsync(emp);

        var result = await RunResolveAsync(id, expectedVersion: 1, WorklistResolutions.HandledManually, "Paid by hand");

        Assert.Equal(1L, result.VersionBefore);
        Assert.Equal(2L, result.NewVersion);
        var row = await _repo.GetByIdWithVersionAsync(id);
        Assert.NotNull(row!.ResolvedAt);
        Assert.Equal("HANDLED_MANUALLY", row.Resolution);
        Assert.NotNull(row.ResolutionBlockedBy);
        Assert.Equal(new[] { "QUAL-209" }, row.ResolutionBlockedBy); // S145 B3: the residual (was QUAL-149)

        var resolved = Assert.Single(await OutboxEventsAsync(emp, "BackdateWorklistRowResolved"));
        Assert.Equal("HANDLED_MANUALLY", resolved.GetProperty("resolution").GetString());
        Assert.Equal(new[] { "QUAL-209" }, // S145 B3: the residual (was QUAL-149)
            resolved.GetProperty("blockedBy").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    // ════════════════════════════════════════════════════════════════════════
    // Org-subtree listing
    // ════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task GetOpenForOrgSubtree_FiltersByEmployeePrimaryOrg_NullUnrestricted_EmptyNothing()
    {
        const string emp1 = "wl_emp_org1";
        const string emp2 = "wl_emp_org2";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp1, "STY_WL_ORG1");
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp2, "STY_WL_ORG2");
        await SeedExportAsync(emp1, 2026, 2, "h1");
        await SeedExportAsync(emp2, 2026, 2, "h2");
        var t = Trigger(WorklistTriggerKinds.ProfileChange, new DateOnly(2026, 2, 5));
        await RunExportedAsync(emp1, t, new DateOnly(2026, 2, 5), new DateOnly(2026, 3, 1));
        await RunExportedAsync(emp2, t, new DateOnly(2026, 2, 5), new DateOnly(2026, 3, 1));

        var org1Only = await _repo.GetOpenForOrgSubtreeAsync(new[] { "STY_WL_ORG1" });
        Assert.Equal(new[] { emp1 }, org1Only.Select(r => r.EmployeeId).ToArray());

        var both = await _repo.GetOpenForOrgSubtreeAsync(new[] { "STY_WL_ORG1", "STY_WL_ORG2" });
        Assert.Equal(new[] { emp1, emp2 }, both.Select(r => r.EmployeeId).OrderBy(x => x).ToArray());

        var unrestricted = await _repo.GetOpenForOrgSubtreeAsync(null);
        Assert.Contains(unrestricted, r => r.EmployeeId == emp1);
        Assert.Contains(unrestricted, r => r.EmployeeId == emp2);

        Assert.Empty(await _repo.GetOpenForOrgSubtreeAsync(Array.Empty<string>()));
        Assert.Empty(await _repo.GetOpenForOrgSubtreeAsync(new[] { "STY_WL_NOWHERE" }));
    }

    // ─── run helpers (the caller's tx — the writer never commits) ───────────────

    private static WorklistTrigger Trigger(string kind, DateOnly effectiveFrom) =>
        new(kind, Guid.NewGuid(), effectiveFrom, Actor);

    /// <param name="repo">
    /// Defaults to the class's shared <see cref="TimeProvider.System"/> repository. The month-clip
    /// fact passes its own pinned-instant instance instead (S142 / TASK-14206), because the
    /// open-ended upper bound is the only thing in this file that reads a clock.
    /// </param>
    private async Task<IReadOnlyList<Guid>> RunExportedAsync(
        string employeeId, WorklistTrigger trigger, DateOnly from, DateOnly? toExclusive,
        HrBackdateWorklistRepository? repo = null)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ids = await (repo ?? _repo).WriteForExportedMonthsAsync(conn, tx, employeeId, trigger, from, toExclusive, CancellationToken.None);
        await tx.CommitAsync();
        return ids;
    }

    private async Task<IReadOnlyList<Guid>> RunSettledAsync(string employeeId, WorklistTrigger trigger, DateOnly from, DateOnly? toExclusive)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ids = await _repo.WriteForSettledYearsAsync(conn, tx, employeeId, trigger, from, toExclusive, CancellationToken.None);
        await tx.CommitAsync();
        return ids;
    }

    /// <summary>The SKIP path (S138 / TASK-13810) — the groups the caller's revaluation declined to
    /// re-record. No dates: this path is about what happened, not about when.</summary>
    private async Task<IReadOnlyList<Guid>> RunSkippedAsync(
        string employeeId, WorklistTrigger trigger, IReadOnlyCollection<(string EntitlementType, int EntitlementYear)> skipped)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ids = await _repo.WriteForSkippedSettledYearsAsync(conn, tx, employeeId, trigger, skipped, CancellationToken.None);
        await tx.CommitAsync();
        return ids;
    }

    private async Task<WorklistResolveResult> RunResolveAsync(Guid worklistId, long expectedVersion, string resolution, string reason)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var result = await _repo.ResolveAsync(conn, tx, worklistId, expectedVersion, resolution, reason,
            new WorklistActor(Actor, "LocalHR", Guid.NewGuid()), CancellationToken.None);
        await tx.CommitAsync();
        return result;
    }

    // ─── seed helpers ────────────────────────────────────────────────────────

    private async Task<Guid> SeedExportAsync(string employeeId, int year, int month, string contentHash)
    {
        var exportId = Guid.NewGuid();
        await ExecAsync(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, original_lines, current_effective_lines, content_hash)
            VALUES (@p0, NULL, @p1, @p2, @p3, '[]'::jsonb, '[]'::jsonb, @p4)
            """, exportId, employeeId, year, month, contentHash);
        return exportId;
    }

    /// <summary>
    /// A settlement row whose immutable snapshot carries the VALUATION BOUNDARY (the last day it counted) the S138 /
    /// TASK-13810 date rule keys on. <paramref name="boundaryDate"/> <c>null</c> seeds a bare
    /// <c>{}</c> snapshot (the key absent — the conservative "unknown valuation boundary" leg);
    /// <c>default(DateOnly)</c> seeds the <c>0001-01-01</c> that an uninitialized snapshot
    /// serializes, which is the SAME unknown leg through a different door.
    /// </summary>
    private Task SeedSettlementAsync(
        string employeeId, string entitlementType, int entitlementYear, int sequence, string state,
        DateOnly? boundaryDate = null)
    {
        var snapshotJson = boundaryDate is { } boundary
            ? $$"""{"settlementBoundaryDate":"{{boundary:yyyy-MM-dd}}"}"""
            : "{}";
        return ExecAsync(
            """
            INSERT INTO vacation_settlements
                (employee_id, entitlement_type, entitlement_year, sequence, settlement_state, trigger, snapshot)
            VALUES (@p0, @p1, @p2, @p3, @p4, 'YEAR_END', @p5::jsonb)
            """, employeeId, entitlementType, entitlementYear, sequence, state, snapshotJson);
    }

    /// <summary>The live VACATION config for the seeded employees' (AC, OK24) with the given reset
    /// month (upsert-by-hand) — it is what places the entitlement window for half (b) of the
    /// settled-year date rule, so every geometry-sensitive test states it rather than inheriting
    /// the seeded default.</summary>
    private async Task EnsureVacationConfigAsync(int resetMonth)
    {
        var updated = await ExecAsync(
            """
            UPDATE entitlement_configs SET reset_month = @p0
            WHERE entitlement_type = 'VACATION' AND agreement_code = 'AC' AND ok_version = 'OK24' AND effective_to IS NULL
            """, resetMonth);
        if (updated == 0)
        {
            await ExecAsync(
                """
                INSERT INTO entitlement_configs (entitlement_type, agreement_code, ok_version, annual_quota, reset_month)
                VALUES ('VACATION', 'AC', 'OK24', 25, @p0)
                """, resetMonth);
        }
    }

    private async Task<List<JsonElement>> OutboxEventsAsync(string employeeId, string eventType)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_payload::text FROM outbox_events
            WHERE stream_id = @stream AND event_type = @type
            ORDER BY outbox_id
            """, conn);
        cmd.Parameters.AddWithValue("stream", $"employee-{employeeId}");
        cmd.Parameters.AddWithValue("type", eventType);
        var result = new List<JsonElement>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result.Add(JsonDocument.Parse(reader.GetString(0)).RootElement.Clone());
        return result;
    }

    private async Task<int> CountAsync(string sql, params object[] args)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): SQL is a compile-time test constant; values go
        // through parameters below — never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<int> ExecAsync(string sql, params object[] args)
    {
        await using var conn = _harness.Factory.Create();
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): SQL is a compile-time test constant; values go
        // through parameters below — never user input.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue("p" + i, args[i]);
        return await cmd.ExecuteNonQueryAsync();
    }

    // ════════════════════════════════════════════════════════════════════════
    // S145 / TASK-14504 — A6: a backdate reaches the month that SETTLES it (R5(a))
    // ════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// S145 / TASK-14504 (refinement A6, R5(a); plan fact W1) — a backdate that ends inside a week
    /// must also flag the month that SETTLES that week.
    ///
    /// <para><b>Plain language.</b> A payroll month is paid for whole Monday-to-Sunday weeks, and the
    /// week that straddles two months is paid with the LATER month. 1 October 2026 is a Thursday, so
    /// the week Monday 28 September to Sunday 4 October is settled by the October run (the 28th to
    /// 30th are September days, paid late). A correction effective Tuesday 29 September, written on a
    /// row that ends at 1 October (a later row already starts there), therefore changes what October
    /// was paid — but the writer clips at the written row's OWN end, and 1 October is not before
    /// 1 October, so October was never flagged and HR was never told to re-plan it. R5(a) extends the
    /// upper bound to the Monday after the week containing the last corrected day (<c>hi − 1</c>), so
    /// here <c>hi</c> becomes Monday 5 October and October's month start (1 October) falls inside.</para>
    ///
    /// <para><b>Fixture.</b> August, September, October and November are all exported. The call is
    /// <c>[29 Sep, 1 Oct)</c> — the exact shape the profile and agreement-code endpoints hand the writer.
    /// Expected, derived from the spec and not from the code: exactly September and October, in that
    /// order, one row each. August lies before the interval's first month and stays unflagged;
    /// November's month start (1 November) lies beyond the Monday the widening stops at (5 October).
    /// The trigger keeps the REAL backdate (29 September) on both rows — only the SELECTION is widened,
    /// the recorded cause is not rewritten. No clock is read (the interval is bounded).</para>
    ///
    /// <para><b>Red conditions</b> (Docker-gated — cannot run locally; CI-verified). Mutation
    /// <b>MD-47</b>: the R5(a) widening removed from
    /// <c>HrBackdateWorklistRepository.WriteForExportedMonthsAsync</c> (<c>hi</c> stays the written
    /// row's own bound). This is also TODAY's code, so the fact is red before the implementation
    /// exists. October's month start is then not below <c>hi</c>, the writer returns one id, and the
    /// first assertion trips: expected months <c>[(2026, 9), (2026, 10)]</c>, actual
    /// <c>[(2026, 9)]</c>. A widening that overshoots the settling week (for example to the end of
    /// October) would instead trip the same assertion from the other side, with November present.</para>
    /// </summary>
    [Fact]
    public async Task WriteForExportedMonths_BackdateTue29Sep_BoundedAt1Oct_FlagsSeptemberAndOctober()
    {
        // The calendar premise the whole fact stands on — stated, so a wrong year cannot hide it.
        var backdate = new DateOnly(2026, 9, 29);
        var rowEnd = new DateOnly(2026, 10, 1);
        Assert.Equal(DayOfWeek.Tuesday, backdate.DayOfWeek);
        Assert.Equal(DayOfWeek.Thursday, rowEnd.DayOfWeek); // so 28 Sep – 4 Oct is ONE week, settled in October

        const string emp = "wl_emp_exp_settle";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedExportAsync(emp, 2026, 8, "h-2026-08");              // before the interval's first month
        var sepId = await SeedExportAsync(emp, 2026, 9, "h-2026-09");  // the month the backdate sits in
        var octId = await SeedExportAsync(emp, 2026, 10, "h-2026-10"); // the month that settles the week
        await SeedExportAsync(emp, 2026, 11, "h-2026-11");             // past the settling week

        var trigger = Trigger(WorklistTriggerKinds.ProfileChange, backdate);
        var ids = await RunExportedAsync(emp, trigger, from: backdate, toExclusive: rowEnd);

        var rows = (await _repo.GetOpenAsync(emp)).OrderBy(r => r.Year).ThenBy(r => r.Month).ToList();
        Assert.Equal(new[] { (2026, 9), (2026, 10) }, rows.Select(r => (r.Year!.Value, r.Month!.Value)).ToArray());

        // The writer's own contract: the returned ids are the affected rows, in month order.
        Assert.Equal(rows.Select(r => r.WorklistId).ToArray(), ids.ToArray());
        Assert.Equal(new[] { sepId, octId }, rows.Select(r => r.ExportId!.Value).ToArray());
        Assert.Equal(new[] { "h-2026-09", "h-2026-10" }, rows.Select(r => r.Triggers.Single().BaselineContentHash).ToArray());
        Assert.All(rows, r =>
        {
            Assert.Equal(WorklistKinds.ExportedMonth, r.Kind);
            Assert.Equal(1L, r.Version);
            var t = r.Triggers.Single();
            Assert.Equal(WorklistTriggerKinds.ProfileChange, t.Kind);
            Assert.Equal(trigger.EventId, t.EventId);
            Assert.Equal(backdate, t.EffectiveFrom); // the real backdate, not the widened bound
        });

        // ADR-018 D3: one Created event per NEW row (none appended) — an unaudited row is not a result.
        var events = await OutboxEventsAsync(emp, "BackdateWorklistRowCreated");
        Assert.Equal(new[] { 9, 10 }, events.Select(e => e.GetProperty("month").GetInt32()).OrderBy(m => m).ToArray());
        Assert.All(events, e => Assert.False(e.GetProperty("appended").GetBoolean()));
    }

    /// <summary>
    /// <b>W1-G (guard).</b> R5(a) widens a bounded <c>hi</c> to the Monday after the week holding the
    /// interval's LAST day, <c>hi - 1</c>, not the week holding <c>hi</c>. Interval
    /// <c>[Tue 22 Sep, Mon 28 Sep 2026)</c>: the last day is Sun 27 Sep, which closes its week that
    /// same day, so <c>hi</c> stays Mon 28 Sep and October (whose export is seeded) must NOT be
    /// flagged. Only September is.
    ///
    /// <para><b>Red conditions</b> (Docker-gated; CI-verified). A guard: green before and after
    /// TASK-14509. It goes red only under the off-by-one that widens from <c>hi</c> instead of
    /// <c>hi - 1</c>: Mon 28 Sep opens a week ending Sun 4 Oct, so that wrong widening moves
    /// <c>hi</c> to Mon 5 Oct, reaches October, and the second (October) row trips the
    /// exact-September assertion.</para>
    /// </summary>
    [Fact]
    public async Task WriteForExportedMonths_BackdateBoundedAtMonday28Sep_DoesNotFlagOctober()
    {
        var from = new DateOnly(2026, 9, 22);
        var to = new DateOnly(2026, 9, 28);
        Assert.Equal(DayOfWeek.Tuesday, from.DayOfWeek);
        Assert.Equal(DayOfWeek.Monday, to.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, to.AddDays(-1).DayOfWeek);

        const string emp = "wl_emp_exp_guard_28sep";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        var sepId = await SeedExportAsync(emp, 2026, 9, "h-2026-09");
        await SeedExportAsync(emp, 2026, 10, "h-2026-10");

        var trigger = Trigger(WorklistTriggerKinds.ProfileChange, from);
        var ids = await RunExportedAsync(emp, trigger, from, to);

        var rows = await _repo.GetOpenAsync(emp);
        Assert.Equal(new[] { (2026, 9) }, rows.Select(r => (r.Year!.Value, r.Month!.Value)).ToArray());
        Assert.Equal(new[] { sepId }, rows.Select(r => r.ExportId!.Value).ToArray());
        Assert.Equal(rows.Select(r => r.WorklistId).ToArray(), ids.ToArray());
    }

    /// <summary>
    /// // S150 R-5a-80: this fact was <c>WriteForExportedMonths_OpenEnded_ClipIsNotWidenedIntoNextMonth</c> (old: July and
    /// August, the September export NOT listed, because the open-ended clip stopped at the end of the current month and
    /// was "not widened"). Its subject, the open-ended clip, is gone, so it is renamed, not deleted: it pins the realistic
    /// case beside (a)'s far-future one, a NEXT month exported ahead of the calendar. Nothing refuses an early send, so an
    /// open-ended write from Sunday 5 July 2026 over exports for July, August and September lists all three:
    /// (2026, 7), (2026, 8), (2026, 9), once each, with the ids the rows carry.
    ///
    /// <para><b>Red conditions (F against <c>3b73556f</c>).</b> There the clip is 1 September 2026 and September is
    /// dropped (two rows), so the row assertion fails. Mutation <c>15011-T/L-28</c> restores the clip.</para>
    /// </summary>
    [Fact]
    public async Task WriteForExportedMonths_OpenEnded_ListsTheNextMonthExportedAhead_WithTheCurrentOnes()
    {
        const string emp = "wl_emp_exp_open_nowiden";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedExportAsync(emp, 2026, 7, "h-2026-07");
        await SeedExportAsync(emp, 2026, 8, "h-2026-08");
        await SeedExportAsync(emp, 2026, 9, "h-2026-09");

        var repo = RepositoryAt(LastEveningOfJulyAlreadyAugustInCopenhagen);
        var from = new DateOnly(2026, 7, 5);
        var ids = await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.AgreementCodeChange, from),
            from: from, toExclusive: null, repo: repo);

        var rows = await repo.GetOpenAsync(emp);
        Assert.Equal(new[] { (2026, 7), (2026, 8), (2026, 9) }, rows.Select(r => (r.Year!.Value, r.Month!.Value)).ToArray()); // S150 R-5a-80: (2026, 9) added
        Assert.Equal(rows.Select(r => r.WorklistId).ToArray(), ids.ToArray());
    }

    /// <summary>
    /// <b>F (CI), S150 R-5a-80 (b2).</b> An open-ended write from Wednesday 2 December 2026 over exports for November 2026 (before
    /// the change's month) and January 2027 (exported ahead of the clock, Wednesday 2 December 2026) lists exactly
    /// <c>[(2027, 1)]</c>: one row, a single id. December 2026 is not exported, so it is not listed.
    /// <para><b>Red conditions (F against <c>3b73556f</c>).</b> The open-ended clip there is 1 January 2027 and January is
    /// dropped: zero rows, so <c>Assert.Single(ids)</c> fails. Mutation <c>15011-T/L-28</c> restores that clip.</para>
    /// </summary>
    [Fact]
    public async Task WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember()
    {
        const string emp = "wl_emp_exp_open_ahead";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedExportAsync(emp, 2026, 11, "h-2026-11");
        await SeedExportAsync(emp, 2027, 1, "h-2027-01");

        var repo = RepositoryAt(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));
        var from = new DateOnly(2026, 12, 2);
        var ids = await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.AgreementCodeChange, from),
            from: from, toExclusive: null, repo: repo);

        Assert.Single(ids);
        var rows = await repo.GetOpenAsync(emp);
        Assert.Equal(new[] { (2027, 1) }, rows.Select(r => (r.Year!.Value, r.Month!.Value)).ToArray());
    }

    /// <summary>
    /// <b>F (CI), S150 R-5a-80 (c, optional companion).</b> From Monday 2 November 2026, open-ended, over exports for November 2026
    /// and January 2027 (December 2026 not exported): exactly <c>[(2026, 11), (2027, 1)]</c>. Nothing for December (never exported),
    /// nothing after January. (2 November 2026 is a Monday, its own week start, so this fact does not distinguish a month-based lower
    /// bound from a week-based one; <c>..._From2December_...</c> does.)
    /// <para><b>Red conditions (F against <c>3b73556f</c>).</b> There the clip drops January: the list is <c>[(2026, 11)]</c>.
    /// Mutation <c>15011-T/L-28</c> restores that clip.</para>
    /// </summary>
    [Fact]
    public async Task WriteForExportedMonths_OpenEnded_From2November_ListsNovemberAndJanuary_NothingForTheUnexportedDecember()
    {
        const string emp = "wl_emp_exp_open_gap";
        await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, emp, "STY_WL_A");
        await SeedExportAsync(emp, 2026, 11, "h-2026-11");
        await SeedExportAsync(emp, 2027, 1, "h-2027-01");

        var repo = RepositoryAt(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));
        var from = new DateOnly(2026, 11, 2);
        await RunExportedAsync(emp, Trigger(WorklistTriggerKinds.AgreementCodeChange, from),
            from: from, toExclusive: null, repo: repo);

        var rows = await repo.GetOpenAsync(emp);
        Assert.Equal(new[] { (2026, 11), (2027, 1) }, rows.Select(r => (r.Year!.Value, r.Month!.Value)).ToArray());
    }
}

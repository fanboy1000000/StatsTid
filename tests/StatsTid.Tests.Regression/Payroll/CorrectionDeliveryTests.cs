using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S153 / TASK-15313-T (P-1 correction, P-6 "one message", P-7, P-13 totals; contracts C2, C5, C7) - a correction of a paid
/// month reaches payroll: its message is saved with the correction, sent once and in order, and what payroll then holds is
/// the month as it now is. The payroll system is <see cref="FakePayrollReceiver"/>; the real sender is driven one turn at a
/// time. All hours are worked out by hand from REF section 3, never read from the code.
///
/// <para>
/// HK full-timer, June 2026, 7.4 h on each of 22 weekdays = 162.80 h, pay code <c>SLS_0110</c>, OK26. The receiver drops a
/// key whose new total is 0, so a missing key and 0 hours are the same thing in every total below.
/// </para>
/// <para>One container per test: the sender takes every due message in the database. Docker-gated: CI-verified.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CorrectionDeliveryTests : DatedPayrollFixture
{
    private const string FromOrg = "STY01";
    private const string ToOrg = "STY02";
    private const string Normal = "NORMAL_HOURS";

    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun10 = new(2026, 6, 10);
    private static readonly DateOnly Jun12 = new(2026, 6, 12);
    private static readonly DateOnly Jun14 = new(2026, 6, 14);
    private static readonly DateOnly Jun15 = new(2026, 6, 15);
    private static readonly DateOnly Jun16 = new(2026, 6, 16);
    private static readonly DateOnly Jun17 = new(2026, 6, 17);
    private static readonly DateOnly Jun22 = new(2026, 6, 22);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    private readonly FakePayrollReceiver _receiver = new();
    // The host stamps messages with the system clock; an hour ahead of it, every queued message is due.
    private readonly PayrollDeliveryWorld.SettableClock _clock = new(DateTimeOffset.UtcNow.AddHours(1));

    /// <summary>
    /// P-13 turn, P-7 lines once: REF's worked example. Export (transfer on 15 June), correction 1 (2 h move from 12 to 15
    /// June), correction 2 (the transfer was really on 17 June). After each delivery payroll holds the hand-worked totals;
    /// each correction arrives once, under its own id, with the answer's lines, and each line's "original" is what payroll
    /// held before it.
    ///
    /// <para><b>Red conditions</b> (GATE; today no correction is queued): the turn after correction 1 gives
    /// "Expected: Delivered, Actual: NothingDue". Mutations: queue nothing; leave out the "corrected 0" lines (the 1-14 and
    /// 15-30 totals survive correction 2); send the difference as "corrected"; write the export id as the correction's
    /// message id (the receiver drops it as known).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WorkedExample_PayrollHoldsTheHandWorkedTotals_AfterEachDelivery()
    {
        const string employeeId = "EMP-S153-DEL-EXAMPLE";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await RecordTransferAsync(employeeId, Jun15);
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun30);
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
        var exportId = await ExportAsync(employeeId);
        await DeliverOneAsync();
        AssertHeld(employeeId, (Jun01, Jun14, Normal, 74.00m), (Jun15, Jun30, Normal, 88.80m));

        await SetHoursAsync(employeeId, Jun12, 5.4m);
        await SetHoursAsync(employeeId, Jun15, 9.4m);
        var first = await CorrectAsync(employeeId, ToOrg);
        await DeliverOneAsync();
        AssertHeld(employeeId, (Jun01, Jun14, Normal, 72.00m), (Jun15, Jun30, Normal, 90.80m));
        AssertMessage(1, exportId, first);
        Assert.Equal(new[] { 74.00m, 88.80m }, first.Lines.Select(l => l.OriginalHours).ToArray());

        await MoveTransferAsync(employeeId, Jun17);
        var second = await CorrectAsync(employeeId, ToOrg);
        await DeliverOneAsync();
        AssertHeld(employeeId, (Jun01, Jun16, Normal, 88.80m), (Jun17, Jun30, Normal, 74.00m));
        AssertMessage(2, exportId, second);
        Assert.Equal(new[] { 72.00m, 0m, 90.80m, 0m }, second.Lines.Select(l => l.OriginalHours).ToArray());

        Assert.Equal(
            new[] { exportId, first.CorrectionId, second.CorrectionId }, _receiver.AcceptedIds);
    }

    /// <summary>
    /// P-13, the pay type in the key: 10 June is sick (7.4 h), then turned into parental leave. Both share pay code
    /// <c>SLS_0540</c>. Payroll must end with 7.40 h parental leave, no sick leave, and the 155.40 h worked (21 days).
    ///
    /// <para><b>Red conditions</b> (GATE): today nothing is queued, "Expected: Delivered, Actual: NothingDue". Mutation:
    /// leave the pay type out of the key: no lines, so no message.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task SickDayToParentalLeave_PayrollHoldsOnlyParentalLeave()
    {
        const string employeeId = "EMP-S153-DEL-ABSENCE";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun10.AddDays(-1));
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun10.AddDays(1), Jun30);
        await ExecAsync(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, feriedage,
                 agreement_code, ok_version, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @e, @d, 'SICK_DAY', 7.4, 1.0, 'HK', 'OK26', NOW(), 9100000)
            """, ("e", employeeId), ("d", Jun10));
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
        await ExportAsync(employeeId);
        await DeliverOneAsync();
        AssertHeld(employeeId, (Jun01, Jun30, Normal, 155.40m), (Jun01, Jun30, "SICK_DAY", 7.40m));

        await ExecAsync(
            "UPDATE absences_projection SET absence_type = 'PARENTAL_LEAVE' WHERE employee_id = @e AND date = @d",
            ("e", employeeId), ("d", Jun10));
        await CorrectAsync(employeeId, FromOrg);
        await DeliverOneAsync();

        AssertHeld(employeeId, (Jun01, Jun30, Normal, 155.40m), (Jun01, Jun30, "PARENTAL_LEAVE", 7.40m));
    }

    /// <summary>
    /// P-7: a correction that changes nothing queues no message. While the export is undelivered it answers
    /// <c>PENDING</c>; after delivery, a repeat of its token and a second empty correction answer <c>DELIVERED</c>.
    ///
    /// <para><b>Red conditions</b> (GATE): today the answer has no <c>delivery</c> ("the answer has no delivery").
    /// Mutations: queue an empty message; answer <c>NOTHING_TO_SEND</c> for every correction without lines; answer
    /// <c>DELIVERED</c> always; store <c>delivery</c> in the saved answer (the repeat stays PENDING).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task CorrectionWithoutLines_QueuesNothing_AndSaysWhereTheMonthStands()
    {
        const string employeeId = "EMP-S153-DEL-NOLINES";
        await SeedFullJuneAsync(employeeId);
        await ExportAsync(employeeId);
        var token = Guid.NewGuid();

        var whilePending = await CorrectAsync(employeeId, FromOrg, token);
        Assert.Empty(whilePending.Lines);
        Assert.Equal("PENDING", whilePending.Delivery);
        Assert.Equal(0, await CorrectionMessagesAsync(employeeId));

        await DeliverOneAsync(); // the export, and nothing behind it
        Assert.Equal("DELIVERED", (await CorrectAsync(employeeId, FromOrg, token)).Delivery);
        Assert.Equal("DELIVERED", (await CorrectAsync(employeeId, FromOrg)).Delivery);

        Assert.Equal(0, await CorrectionMessagesAsync(employeeId));
        Assert.Equal(DeliveryTurn.NothingDue, await TurnAsync());
        Assert.Single(_receiver.Requests);
    }

    /// <summary>
    /// P-7, a month exported with no lines (an employed month with no hours): an empty correction says
    /// <c>NOTHING_TO_SEND</c>; once hours are recorded, the correction is queued under the month's export id, its lines say
    /// "original 0", and payroll then holds 162.80 h.
    ///
    /// <para><b>Red conditions</b> (GATE): today the first answer has no <c>delivery</c>. Mutations: skip the message when
    /// the export sent none; answer <c>PENDING</c> for a month without messages.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task MonthExportedWithoutLines_SendsItsCorrection()
    {
        const string employeeId = "EMP-S153-DEL-EMPTY";
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
        var exportId = await ExportAsync(employeeId);
        Assert.Equal(DeliveryTurn.NothingDue, await TurnAsync());

        var empty = await CorrectAsync(employeeId, FromOrg);
        Assert.Empty(empty.Lines);
        Assert.Equal("NOTHING_TO_SEND", empty.Delivery);

        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun30);
        var correction = await CorrectAsync(employeeId, FromOrg);
        Assert.Equal("PENDING", correction.Delivery);
        Assert.Equal((0m, 162.80m), (Assert.Single(correction.Lines).OriginalHours, correction.Lines[0].CorrectedHours));
        await DeliverOneAsync();

        AssertMessage(0, exportId, correction);
        AssertHeld(employeeId, (Jun01, Jun30, Normal, 162.80m));
    }

    /// <summary>
    /// P-6 "one message": a repeat of a token whose correction has lines adds no second message, and payroll receives the
    /// correction once; the repeat then says <c>DELIVERED</c>.
    ///
    /// <para><b>Red conditions</b> (GATE): today no correction message is written: "Expected: 1, Actual: 0". Mutation:
    /// queue a message on the repeat: the count is 2.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task RepeatedToken_OneMessage_SentOnce()
    {
        const string employeeId = "EMP-S153-DEL-REPEAT";
        await SeedFullJuneAsync(employeeId);
        var exportId = await ExportAsync(employeeId);
        await DeliverOneAsync();
        await SetHoursAsync(employeeId, Jun22, 9.4m);
        var token = Guid.NewGuid();

        var first = await CorrectAsync(employeeId, FromOrg, token);
        Assert.Equal(1, await CorrectionMessagesAsync(employeeId));
        var repeat = await CorrectAsync(employeeId, FromOrg, token);
        Assert.Equal(1, await CorrectionMessagesAsync(employeeId));
        Assert.Equal("PENDING", repeat.Delivery);
        Assert.Equal(first.CorrectionId, repeat.CorrectionId);
        await DeliverOneAsync();

        AssertMessage(1, exportId, first);
        Assert.Equal("DELIVERED", (await CorrectAsync(employeeId, FromOrg, token)).Delivery);
        Assert.Equal(DeliveryTurn.NothingDue, await TurnAsync());
        AssertHeld(employeeId, (Jun01, Jun30, Normal, 164.80m));
    }

    /// <summary>
    /// A correction made while the export is undelivered waits behind it. The export is refused once (the correction is not
    /// sent), then accepted; the correction is refused once, then accepted: it arrives after the export, once, and payroll
    /// holds the corrected 164.80 h.
    ///
    /// <para><b>Red conditions</b> (GATE): today no correction is queued, so after the export is delivered the refused turn
    /// gives "Expected: Failed, Actual: NothingDue". Mutations: drop "no earlier undelivered message" from the sender (the
    /// correction is sent while the export waits); mark a refused message delivered.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task RefusedThenAccepted_TheCorrectionArrivesAfterTheExport_Once()
    {
        const string employeeId = "EMP-S153-DEL-ORDER";
        await SeedFullJuneAsync(employeeId);
        var exportId = await ExportAsync(employeeId);
        await SetHoursAsync(employeeId, Jun22, 9.4m);
        var correction = await CorrectAsync(employeeId, FromOrg);

        _receiver.Refuse();
        Assert.Equal(DeliveryTurn.Failed, await TurnAsync());
        Assert.Equal(DeliveryTurn.NothingDue, await TurnAsync()); // the correction waits behind the export
        _clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(DeliveryTurn.Delivered, await TurnAsync());
        _receiver.Refuse();
        Assert.Equal(DeliveryTurn.Failed, await TurnAsync());
        Assert.Equal(DeliveryTurn.NothingDue, await TurnAsync());
        _clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(DeliveryTurn.Delivered, await TurnAsync());
        Assert.Equal(DeliveryTurn.NothingDue, await TurnAsync());

        Assert.Equal(new[] { exportId, correction.CorrectionId }, _receiver.AcceptedIds);
        Assert.Equal(
            new Guid?[] { exportId, exportId, correction.CorrectionId, correction.CorrectionId },
            _receiver.Requests.Select(r => r.MessageId).ToArray());
        AssertHeld(employeeId, (Jun01, Jun30, Normal, 164.80m));
    }

    /// <summary>
    /// P-1, correction: the message cannot be written (a trigger refuses the insert), so the correction fails and leaves
    /// nothing: baseline, event, audit row, stored answer and message are as before. Without the trigger the same token
    /// then corrects the month, with one of each.
    ///
    /// <para><b>Red conditions</b> (GATE): today a correction writes no message, so it answers 200: "expected 500, got
    /// 200". Mutation: write the message after the commit: the baseline has moved.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task MessageCannotBeWritten_TheCorrectionLeavesNothing()
    {
        const string employeeId = "EMP-S153-DEL-ATOMIC";
        await SeedFullJuneAsync(employeeId);
        await ExportAsync(employeeId);
        await SetHoursAsync(employeeId, Jun22, 9.4m);
        var before = await BaselineAsync(employeeId);
        var token = Guid.NewGuid();
        await ExecAsync(
            """
            CREATE FUNCTION s153_no_message() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'S153 test: the message is refused'; END $$
            """);
        await ExecAsync(
            "CREATE TRIGGER s153_no_message BEFORE INSERT ON payroll_deliveries FOR EACH ROW EXECUTE FUNCTION s153_no_message()");

        var refused = await PostNeverThrowAsync(employeeId, token);

        Assert.True(refused.Status == HttpStatusCode.InternalServerError, $"expected 500, got {(int)refused.Status}: {refused.Json}");
        Assert.Equal(before, await BaselineAsync(employeeId));
        Assert.Equal(0L, await CorrectionEventsAsync(employeeId));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM audit_projection WHERE event_type = 'RetroactiveCorrectionRequested' AND target_resource_id = @e",
            ("e", employeeId)));
        Assert.Equal(0L, await CountAsync("SELECT COUNT(*) FROM payroll_corrections WHERE idempotency_token = @t", ("t", token)));
        Assert.Equal(0, await CorrectionMessagesAsync(employeeId));

        await ExecAsync("DROP TRIGGER s153_no_message ON payroll_deliveries");
        var accepted = await CorrectAsync(employeeId, FromOrg, token);

        Assert.Single(accepted.Lines);
        Assert.NotEqual(before, await BaselineAsync(employeeId));
        Assert.Equal(1L, await CorrectionEventsAsync(employeeId));
        Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM payroll_corrections WHERE idempotency_token = @t", ("t", token)));
        Assert.Equal(1, await CorrectionMessagesAsync(employeeId));
    }

    // ── Sender ────────────────────────────────────────────────────────────

    private Task<DeliveryTurn> TurnAsync() => PayrollDeliveryWorld.TurnAsync(new PayrollDeliverySender(
        Db, _receiver.ClientFactory,
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ServiceUrls:MockPayroll"] = PayrollDeliveryWorld.PayrollBaseUrl })
            .Build(),
        _clock, PayrollSenderLimits.Default, new PayrollDeliveryWorld.ListLogger<PayrollDeliverySender>()));

    /// <summary>Exactly one message is due, and payroll takes it.</summary>
    private async Task DeliverOneAsync()
    {
        Assert.Equal(DeliveryTurn.Delivered, await TurnAsync());
        Assert.Equal(DeliveryTurn.NothingDue, await TurnAsync());
    }

    // ── What payroll got ──────────────────────────────────────────────────

    private void AssertHeld(string employeeId, params (DateOnly Start, DateOnly End, string Type, decimal Hours)[] expected) =>
        Assert.Equal(
            expected.OrderBy(t => t.Start).ThenBy(t => t.Type, StringComparer.Ordinal)
                .Select(t => (t.Type == Normal ? "SLS_0110" : "SLS_0540", t.Start, t.End, "OK26", t.Type, t.Hours)).ToArray(),
            _receiver.Totals(employeeId)
                .OrderBy(t => t.Key.PeriodStart).ThenBy(t => t.Key.SourceTimeType, StringComparer.Ordinal)
                .Select(t => (t.Key.WageType, t.Key.PeriodStart, t.Key.PeriodEnd, t.Key.OkVersion, t.Key.SourceTimeType!, t.Value.Hours))
                .ToArray());

    /// <summary>The stored body at <paramref name="index"/> (C2): the correction's id and kind, the month's export id, a
    /// calculation id, and the answer's lines.</summary>
    private void AssertMessage(int index, Guid exportId, Correction answer)
    {
        using var doc = JsonDocument.Parse(_receiver.AcceptedBodies[index]);
        var root = doc.RootElement;
        Assert.Equal("CORRECTION", root.GetProperty("kind").GetString());
        Assert.Equal(answer.CorrectionId, root.GetProperty("messageId").GetGuid());
        Assert.Equal(exportId, root.GetProperty("exportId").GetGuid());
        Assert.NotEqual(Guid.Empty, root.GetProperty("manifestId").GetGuid());
        Assert.True(root.GetProperty("correctedAt").TryGetDateTimeOffset(out _));
        Assert.Equal(answer.Lines.Select(Shape).ToArray(), Lines(root.GetProperty("lines")).Select(Shape).ToArray());
    }

    private static (string, DateOnly, DateOnly, string, string?, decimal, decimal, decimal) Shape(CorrectionExportLine l) =>
        (l.WageType, l.PeriodStart, l.PeriodEnd, l.OkVersion, l.SourceTimeType,
            l.OriginalHours, l.CorrectedHours, l.DifferenceHours);

    private static IReadOnlyList<CorrectionExportLine> Lines(JsonElement lines) =>
        lines.Deserialize<List<CorrectionExportLine>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    // ── Routes ────────────────────────────────────────────────────────────

    /// <summary>A 200 answer. The members this sprint adds are read only when a test asks, so a test fails first on what
    /// payroll got, not on the answer's shape.</summary>
    private sealed record Correction(JsonElement Answer)
    {
        public Guid CorrectionId => Member("correctionId").GetGuid();
        public string Delivery => Member("delivery").GetString()!;
        public IReadOnlyList<CorrectionExportLine> Lines => CorrectionDeliveryTests.Lines(Member("correctionLines"));

        private JsonElement Member(string name)
        {
            Assert.True(Answer.TryGetProperty(name, out var value), $"the answer has no {name}: {Answer.GetRawText()}");
            return value;
        }
    }

    private async Task<Guid> ExportAsync(string employeeId)
    {
        var response = await CalculateAndExportAsync(employeeId, "HK", Ok26, FromOrg, Jun01, Jun30);
        AssertOk(response);
        return await ScalarAsync<Guid>(
            "SELECT export_id FROM payroll_export_records WHERE employee_id = @e", ("e", employeeId));
    }

    private async Task<Correction> CorrectAsync(string employeeId, string orgId, Guid? token = null)
    {
        var response = await RecalculateAsync(employeeId, "HK", Ok26, orgId, Jun01, Jun30, token: token);
        AssertOk(response);
        using var doc = JsonDocument.Parse(response.Json);
        return new Correction(doc.RootElement.Clone());
    }

    /// <summary>In a payroll test host an unhandled error arrives as an exception; it counts as the 500 it would be.</summary>
    private async Task<(HttpStatusCode Status, string Json)> PostNeverThrowAsync(string employeeId, Guid token)
    {
        try
        {
            return await RecalculateAsync(employeeId, "HK", Ok26, FromOrg, Jun01, Jun30, token: token);
        }
        catch (Exception ex)
        {
            return (HttpStatusCode.InternalServerError, "unhandled: " + ex.GetBaseException().Message);
        }
    }

    // ── Seeding and reading ───────────────────────────────────────────────

    private async Task SeedFullJuneAsync(string employeeId)
    {
        await SeedEmployeeAsync(employeeId, FromOrg, "HK");
        await SeedWeekdayHoursAsync(employeeId, "HK", Ok26, Jun01, Jun30);
        await SeedApprovedMonthAsync(employeeId, FromOrg, "HK", Ok26, Jun01, Jun30);
    }

    private Task SetHoursAsync(string employeeId, DateOnly day, decimal hours) =>
        ExecAsync(
            "UPDATE time_entries_projection SET hours = @h WHERE employee_id = @e AND date = @d",
            ("h", hours), ("e", employeeId), ("d", day));

    private async Task<int> CorrectionMessagesAsync(string employeeId) => (int)await CountAsync(
        "SELECT COUNT(*) FROM payroll_deliveries WHERE employee_id = @e AND kind = 'CORRECTION'", ("e", employeeId));

    private Task<long> CorrectionEventsAsync(string employeeId) => CountAsync(
        "SELECT COUNT(*) FROM outbox_events WHERE event_type = 'RetroactiveCorrectionRequested' AND stream_id LIKE @s",
        ("s", $"retro-correction-{employeeId}-%"));

    private async Task<string> BaselineAsync(string employeeId) => (await ScalarAsync<string>(
        "SELECT current_effective_lines::text FROM payroll_export_records WHERE employee_id = @e", ("e", employeeId)))!;

    /// <summary>A transfer to STY02 written by SQL in the route's row shape, as in <c>CorrectionByPartHostTests</c>.</summary>
    private async Task RecordTransferAsync(string employeeId, DateOnly effectiveFrom)
    {
        await ExecAsync(
            "UPDATE user_organisations SET effective_to = @d WHERE user_id = @u AND effective_to IS NULL",
            ("d", effectiveFrom), ("u", employeeId));
        await ExecAsync(
            """
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @u, @o, @d, NULL, 2)
            """, ("u", employeeId), ("o", ToOrg), ("d", effectiveFrom));
        await ExecAsync("UPDATE users SET primary_org_id = @o WHERE user_id = @u", ("o", ToOrg), ("u", employeeId));
    }

    /// <summary>The recorded transfer was really later: the new row's start first, then the old row's end, so the two never overlap.</summary>
    private async Task MoveTransferAsync(string employeeId, DateOnly effectiveFrom)
    {
        await ExecAsync(
            "UPDATE user_organisations SET effective_from = @d WHERE user_id = @u AND org_id = @o",
            ("d", effectiveFrom), ("u", employeeId), ("o", ToOrg));
        await ExecAsync(
            "UPDATE user_organisations SET effective_to = @d WHERE user_id = @u AND org_id = @o",
            ("d", effectiveFrom), ("u", employeeId), ("o", FromOrg));
    }
}

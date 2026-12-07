using System.Globalization;
using System.Text.Json;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// The flex outcome a stand-in Rule Engine adds to its <c>/api/rules/evaluate-timeline</c> answer, so that a stub answers
/// a tracked month the way the real engine does (ADR-043 D6; r3.1 S1-6, S1-8; R-D60): a cap state, the removed hours and
/// the daily excess whenever a day is evaluated, the month's exits where the request has them, and the minus-cap breach
/// where the month-end test runs with a minus cap. Payroll records these with the balances and refuses a tracked write
/// without them (<c>PayrollExportService.ExportAsync</c>; the CHECK <c>payroll_export_records_balances_paired</c>).
///
/// <para>
/// <b>What it reads from the request</b>, exactly as the engine's <c>FlexBalanceRule.Settle</c> does, at piece rather than
/// day level: the evaluated days are each piece's days inside <c>periodStart</c>..<c>periodEnd</c>, cut at the
/// <c>settlementCutoff</c>; a piece's <c>onFlexScheme</c> null is on; a stretch is a run of consecutive on pieces; a
/// stretch ends in an exit when its last day is the cutoff (<c>LEAVER</c>, which wins), when an off piece follows
/// (<c>LEFT_SCHEME</c>), or when it ends on <c>periodEnd</c> and <c>onFlexSchemeDayAfter</c> is false
/// (<c>LEFT_SCHEME</c>); no evaluated day on the scheme is <c>OFF_SCHEME</c>; no evaluated day at all sets no state.
/// </para>
///
/// <para>
/// <b>What it does not do: the arithmetic.</b> A stub has no day-by-day balance: it is given the opening, the month's delta
/// and, where a fact configures one, the hours the last cap test removed and how (<c>PAID_1_1</c> or <c>FORFEITED</c>, as the
/// fact's configuration says). Its balance after the last cap test is opening + delta - removed. Otherwise nothing is above
/// a cap (<c>WITHIN_CAP</c> when the piece's configuration sets a plus cap, <c>NO_CAP_CONFIGURED</c> when not), the daily
/// excess is 0, an exit before the last stretch closes a balance of 0, and an exit that ends the last stretch closes that
/// balance and answers 0, as the engine's exit does. The real engine's figures are pinned by the facts that run it.
/// </para>
///
/// <para>
/// <b>The identity is checked on every answer</b> (R-5a-139 item 2): closing = opening + delta - removed - exit-forfeited +
/// exit-deficit (r3.1 "The record"). <see cref="Settle"/> throws <see cref="InvalidOperationException"/> rather than return an
/// answer that breaks it, so no stub can hand payroll a month the engine could never answer.
/// </para>
/// </summary>
internal sealed record StubFlexSettlement(
    string? CapState,
    decimal? CapRemovedHours,
    IReadOnlyList<object>? Exits,
    decimal? ExitForfeitedHours,
    decimal? ExitDeficitHours,
    string? LastExitKind,
    string? LastExitDate,
    decimal? MinusCapBreachHours,
    decimal? DailyCapExcessHours,
    decimal NewBalance)
{
    private sealed record Span(DateOnly From, DateOnly To, bool On, decimal? PlusCap, decimal? MinusCap);

    /// <summary>
    /// The outcome of the timeline request <paramref name="root"/> for a stub that answers <paramref name="opening"/> and
    /// <paramref name="delta"/>, with <paramref name="removed"/> hours taken by the last cap test as
    /// <paramref name="removedAs"/> (<c>PAID_1_1</c> or <c>FORFEITED</c>; required when hours are removed). The balance after
    /// the last cap test is opening + delta - removed; <see cref="NewBalance"/> is the closing to answer: 0 when the last
    /// stretch ends in an exit, else that balance. Throws when hours are removed in a month with no cap test (no evaluated
    /// day on the scheme), and when the answer would break the identity.
    /// </summary>
    public static StubFlexSettlement Settle(
        JsonElement root, decimal opening, decimal delta, decimal removed = 0m, string? removedAs = null)
    {
        if (removed != 0m && removedAs is not ("PAID_1_1" or "FORFEITED"))
        {
            throw new ArgumentException(
                "Hours removed by a cap test need the state the fact configured: PAID_1_1 or FORFEITED.", nameof(removedAs));
        }
        var closing = opening + delta - removed;

        var periodStart = Day(root.GetProperty("periodStart"));
        var periodEnd = Day(root.GetProperty("periodEnd"));
        DateOnly? cutoff = root.TryGetProperty("settlementCutoff", out var c) && c.ValueKind == JsonValueKind.String
            ? Day(c)
            : null;
        bool? dayAfter = root.TryGetProperty("onFlexSchemeDayAfter", out var da)
            && da.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? da.GetBoolean()
                : null;
        var lastEvaluated = cutoff is { } cut && cut < periodEnd ? cut : periodEnd;

        var spans = new List<Span>();
        if (root.TryGetProperty("pieces", out var pieces) && pieces.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in pieces.EnumerateArray())
            {
                var from = Day(p.GetProperty("from"));
                var to = Day(p.GetProperty("to"));
                if (from < periodStart)
                    from = periodStart;
                if (to > lastEvaluated)
                    to = lastEvaluated;
                if (from > to)
                    continue;

                var on = !(p.TryGetProperty("onFlexScheme", out var o) && o.ValueKind == JsonValueKind.False);
                var config = p.TryGetProperty("config", out var cfg) && cfg.ValueKind == JsonValueKind.Object ? cfg : default;
                spans.Add(new Span(from, to, on, Hours(config, "flexPlusCapHours"), Hours(config, "flexMinusCapHours")));
            }
        }

        if (removed != 0m && !spans.Any(s => s.On))
            throw new ArgumentException("Hours removed by a cap test need an evaluated day on the flex scheme.", nameof(removed));
        if (spans.Count == 0)
            return new StubFlexSettlement(null, null, null, null, null, null, null, null, null, closing).Checked(opening, delta);
        if (!spans.Any(s => s.On))
            return new StubFlexSettlement("OFF_SCHEME", 0m, null, null, null, null, null, null, 0m, closing).Checked(opening, delta);

        // The stretches: each the index of its last span.
        var stretchEnds = new List<int>();
        for (var i = 0; i < spans.Count; i++)
        {
            if (spans[i].On && (i + 1 == spans.Count || !spans[i + 1].On))
                stretchEnds.Add(i);
        }

        string? state = null;
        decimal? breach = null;
        var exits = new List<object>();
        var forfeited = 0m;
        var deficit = 0m;
        string? lastKind = null;
        string? lastDate = null;
        var newBalance = closing;
        for (var k = 0; k < stretchEnds.Count; k++)
        {
            var last = spans[stretchEnds[k]];
            var isLastStretch = k + 1 == stretchEnds.Count;
            var exitKind =
                last.To == cutoff ? "LEAVER"
                : stretchEnds[k] + 1 < spans.Count ? "LEFT_SCHEME"
                : last.To == periodEnd && dayAfter == false ? "LEFT_SCHEME"
                : null;

            state = isLastStretch && removed != 0m ? removedAs
                : last.PlusCap is null ? "NO_CAP_CONFIGURED"
                : "WITHIN_CAP";
            if (exitKind is not null)
            {
                var balance = isLastStretch ? closing : 0m;
                var date = last.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                exits.Add(new { date, kind = exitKind, balance });
                forfeited += Math.Max(0m, balance);
                deficit += Math.Max(0m, -balance);
                lastKind = exitKind;
                lastDate = date;
                if (isLastStretch)
                    newBalance = 0m;
            }
            else if (last.MinusCap is { } minusCap)
            {
                breach = Math.Max(0m, -closing - minusCap);
            }
        }

        var answer = exits.Count == 0
            ? new StubFlexSettlement(state, removed, null, null, null, null, null, breach, 0m, newBalance)
            : new StubFlexSettlement(state, removed, exits, forfeited, deficit, lastKind, lastDate, breach, 0m, newBalance);
        return answer.Checked(opening, delta);
    }

    /// <summary>
    /// The self-check (R-5a-139 item 2): this answer, given <paramref name="opening"/> and <paramref name="delta"/>, satisfies
    /// closing = opening + delta - removed - exit-forfeited + exit-deficit (a null read as 0), or it is never returned.
    /// </summary>
    private StubFlexSettlement Checked(decimal opening, decimal delta)
    {
        var identity = opening + delta - (CapRemovedHours ?? 0m) - (ExitForfeitedHours ?? 0m) + (ExitDeficitHours ?? 0m);
        if (identity != NewBalance)
        {
            throw new InvalidOperationException(
                $"A stub's flex answer breaks the identity: closing {NewBalance} but opening {opening} + delta {delta} - removed " +
                $"{CapRemovedHours ?? 0m} - exit-forfeited {ExitForfeitedHours ?? 0m} + exit-deficit {ExitDeficitHours ?? 0m} = " +
                $"{identity}.");
        }
        return this;
    }

    private static DateOnly Day(JsonElement value) =>
        DateOnly.Parse(value.GetString()!, CultureInfo.InvariantCulture);

    private static decimal? Hours(JsonElement config, string name) =>
        config.ValueKind == JsonValueKind.Object
            && config.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
                ? value.GetDecimal()
                : null;
}

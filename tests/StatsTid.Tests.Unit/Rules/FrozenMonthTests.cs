using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.Tests.Unit.Serialization.Goldens;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// Twenty-five fixed months and the engine's full answer for each (QUAL-307, S152 AC-33).
///
/// <para>
/// <b>Why.</b> A stored payroll month names the arithmetic it was calculated with
/// (<see cref="MonthlyTimelineCore.EvaluationModel"/>), and a replay refuses another marker (ADR-016 D10).
/// Nothing else notices a change to the arithmetic under an unchanged marker; these months do. The
/// captured answers are in <c>Serialization/Goldens/frozen-months.&lt;marker&gt;.golden</c>, one month a
/// line. They prove "unchanged", not "right"; thirteen months are also worked out by hand
/// (<see cref="FrozenMonthHandWorkedTests"/>).
/// </para>
///
/// <para>
/// <b>Frozen on purpose, known wrong or not built yet.</b> Month 17: on-call hours paid and also counted as
/// worked (QUAL-232). Months 02 and 09: no supplement for work on a holiday (QUAL-BF-020). Month 08 (and 25):
/// hours above the norm off the scheme earn nothing. That is the rule for hours nobody ordered; an ordered
/// hour would be owed overtime, which cannot be recorded before stage 2 (ADR-043 D3). QUAL-BF-018 is the same
/// gap for hours on the scheme. Month 24: a 0-hour absence is counted from a 37-hour week (QUAL-333). Month
/// 18: whether the unrounded yearly norm on the norm row, beside flex's 132.00, is meant is an open question
/// (QUAL-334).
/// </para>
///
/// <para>
/// <b>Capture.</b> After a marker bump: run this test, and copy the file it writes under the test output's
/// <c>golden-capture/</c> into <c>Serialization/Goldens/</c>, unedited. Delete the old marker's file.
/// After a changed input or a new answer field under the same marker: delete the golden and its copy under
/// the test output's <c>Serialization/Goldens/</c>, then run and copy as above.
/// </para>
///
/// <para>
/// <b>Red conditions</b> (mutation): DayNorm.ForWeekday rounding to 1 decimal, or 2. Pinsedag removed
/// from DanishCalendar, turns <see cref="Every_frozen_month_answers_as_captured_under_this_marker"/> red
/// with the "bump EvaluationModel" text.
/// </para>
/// </summary>
[Trait("S152", "GATE")]
public sealed class FrozenMonthTests
{
    private const string WhatToDo =
        "The arithmetic changed; bump MonthlyTimelineCore.EvaluationModel and capture again, with the reason " +
        "in the constant's summary (ADR-016 D10). If only a month's input was changed, capture again and say " +
        "so in the commit. A new field in the answer alone needs a new capture, not a new marker.";

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new ValueOnlyDecimal(), new JsonStringEnumConverter() },
    };

    [Fact]
    public void Every_frozen_month_answers_as_captured_under_this_marker()
    {
        var actual = FrozenMonthCases.All().ToDictionary(
            month => month.Name,
            month => JsonSerializer.Serialize(FrozenMonthCases.Run(month), Options));

        GoldenFile.AssertMatches($"frozen-months.{MonthlyTimelineCore.EvaluationModel}.golden", actual, WhatToDo);
    }

    /// <summary>A decimal by its value: 7.4 and 7.40 are the same arithmetic.</summary>
    private sealed class ValueOnlyDecimal : JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetDecimal();

        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
            writer.WriteRawValue(value.ToString("0.############################", CultureInfo.InvariantCulture));
    }
}

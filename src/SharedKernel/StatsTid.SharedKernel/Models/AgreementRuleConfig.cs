using System.Text.Json.Serialization;

namespace StatsTid.SharedKernel.Models;

public sealed class AgreementRuleConfig
{
    /// <summary>
    /// The valid norm-period lengths in weeks (1, 2, 4, 8, or 12). Single domain source of truth,
    /// relocated here (SEC-033) from <c>RuleEngine.Api.Rules.NormCheckRule</c> so BOTH the Rule
    /// Engine (which falls back to a 1-week norm for any value outside this set) and the Backend
    /// admin-config write surfaces (which reject out-of-set values) can share it WITHOUT a
    /// Backend→RuleEngine project reference — ARCHITECTURE.md hard rule #2 forbids that edge; both
    /// projects already reference SharedKernel.
    /// </summary>
    public static readonly IReadOnlySet<int> ValidNormPeriodWeeks = new HashSet<int> { 1, 2, 4, 8, 12 };

    public required string AgreementCode { get; init; }
    public required string OkVersion { get; init; }
    public required decimal WeeklyNormHours { get; init; }
    public required bool HasOvertime { get; init; }
    public required bool HasMerarbejde { get; init; }
    public required decimal MaxFlexBalance { get; init; }

    // Supplement toggles
    public required bool EveningSupplementEnabled { get; init; }
    public required bool NightSupplementEnabled { get; init; }
    public required bool WeekendSupplementEnabled { get; init; }
    public required bool HolidaySupplementEnabled { get; init; }

    // Supplement time windows (hour of day)
    public int EveningStart { get; init; } = 17;
    public int EveningEnd { get; init; } = 23;
    public int NightStart { get; init; } = 23;
    public int NightEnd { get; init; } = 6;

    // Supplement rates
    public decimal EveningRate { get; init; } = 1.25m;
    public decimal NightRate { get; init; } = 1.50m;
    public decimal WeekendSaturdayRate { get; init; } = 1.50m;
    public decimal WeekendSundayRate { get; init; } = 2.0m;
    public decimal HolidayRate { get; init; } = 2.0m;

    // Overtime thresholds (weekly hours)
    public decimal OvertimeThreshold50 { get; init; } = 37.0m;
    public decimal OvertimeThreshold100 { get; init; } = 40.0m;

    // On-call duty (rådighedsvagt)
    public bool OnCallDutyEnabled { get; init; }
    public decimal OnCallDutyRate { get; init; } = 0.33m;

    // Call-in work (tilkald)
    public bool CallInWorkEnabled { get; init; }
    public decimal CallInMinimumHours { get; init; } = 3.0m;
    public decimal CallInRate { get; init; } = 1.0m;

    // Travel time (rejsetid)
    public bool TravelTimeEnabled { get; init; }
    public decimal WorkingTravelRate { get; init; } = 1.0m;
    public decimal NonWorkingTravelRate { get; init; } = 0.5m;

    // Norm period length in weeks (valid values: see ValidNormPeriodWeeks above)
    public int NormPeriodWeeks { get; init; } = 1;

    // Norm model (default WEEKLY_HOURS for backward compatibility)
    public NormModel NormModel { get; init; } = NormModel.WEEKLY_HOURS;

    // Annual norm hours for ANNUAL_ACTIVITY model (1924h standard = 37h x 52w)
    public decimal AnnualNormHours { get; init; } = 1924m;

    // Working time compliance (Sprint 16)
    public decimal MaxDailyHours { get; init; } = 13.0m;
    public decimal MinimumRestHours { get; init; } = 11.0m;
    public bool RestPeriodDerogationAllowed { get; init; }
    public int WeeklyMaxHoursReferencePeriod { get; init; } = 17;
    public bool VoluntaryUnsocialHoursAllowed { get; init; } = true;

    // Overtime governance & compensation (Sprint 17)
    public string DefaultCompensationModel { get; init; } = "AFSPADSERING";
    public bool EmployeeCompensationChoice { get; init; }
    public decimal MaxOvertimeHoursPerPeriod { get; init; }
    public bool OvertimeRequiresPreApproval { get; init; }

    // Flex-settlement, office-hours and credit-basis settings (ADR-043 D6; the local profile's eighteen
    // columns as nine members). Set by the organisation's local profile only: the central and position-override
    // layers carry none of them, so every member is nullable, NULL = not set, and has no initializer (an
    // omitted member decodes to its initializer, and a frozen configuration must read back as it was written).
    // Each is omitted from the JSON when null, by its own attribute, because the Payroll writers
    // (PeriodCalculationService.JsonOptions and EngineRequestOptions) set no ignore condition: with the
    // attribute all three writers leave a null out, so a configuration without them keeps its bytes.
    // The Rule Engine reads OfficeHours and PaidAbsenceCreditBasis for pay: a day's planned hours and a
    // customary day's hours (ADR-043 D2, D9). It reads the seven flex settings when it settles flex
    // (ADR-043 D6; FlexBalanceRule): the plus, minus and daily credit caps and the above-cap action act;
    // the two periods and the leaving action admit only their one value, or none, and any other is refused.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlexSettlementPeriod { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlexCapTestPeriod { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? FlexPlusCapHours { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? FlexMinusCapHours { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? FlexDailyCreditCapHours { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlexAboveCapAction { get; init; }
    /// <summary>The leaving default is provisional (ADR-043 provisional item 8).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlexLeavingAction { get; init; }

    /// <summary>
    /// The office hours as weekday windows: one <see cref="OfficeHoursWindow"/> per weekday whose profile
    /// start and end are both set (the profile's ten <c>office_hours_*</c> columns), ordered Monday to Friday.
    /// Null = no office hours set.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<OfficeHoursWindow>? OfficeHours { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PaidAbsenceCreditBasis { get; init; }
}

/// <summary>
/// One weekday's office-hours window in <see cref="AgreementRuleConfig.OfficeHours"/>. The weekday is written
/// as its name by its own converter, so the three Payroll and event writers (which differ on enums) agree.
/// </summary>
public sealed record OfficeHoursWindow(
    [property: JsonRequired, JsonConverter(typeof(JsonStringEnumConverter<DayOfWeek>))] DayOfWeek Day,
    [property: JsonRequired] TimeOnly Start,
    [property: JsonRequired] TimeOnly End);

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// S148 / TASK-14800 (PIN-1) — the demo-payslip pin: every demo payslip comes out as the golden text says.
///
/// <para>
/// <b>What it does, in plain language.</b> Each fact builds one demo world with the project's own generator (a fixed
/// seed, a fixed reference date), loads it through the same Skema-and-approval calls the demo loader makes, sends every
/// month the loader approved to payroll (the real Rule Engine behind it), and writes what payroll produced as one fixed
/// text (<see cref="PayLineCanonicaliser"/>). That text is compared, byte for byte, with the golden file committed from
/// CI's capture. An hour or a krone that moves on any demo payslip turns the fact red. The goldens hold canonical text
/// v2 (the record line also shows the month's flex outcome and norm) and were accepted only after
/// <c>PinOracleTests</c> showed each equal to a text derived by hand beforehand (P-4).
/// </para>
///
/// <para>
/// <b>It cannot pass on an empty world</b> (R-2, A-7, NR-14): before the golden step each fact fails, naming the
/// employee-month and what happened, when an APPROVED month is refused, when fewer months were calculated than the
/// loader approved, when the world holds fewer than three APPROVED months, when an APPROVED month yields no pay line, or
/// when the loader's approved count differs from the generator's plan or it reports an outcome failure (FAIL-006); and
/// (f), checked right after the world's SQL is applied, when the database does not hold the generated local profiles,
/// customary days and HR facts, counted by the dataset's own ids (12, 6 and 31 in both worlds), so a dropped section
/// cannot let the pay text pass for the wrong reason. It also fails, listing them, when payroll logged a "skipping line
/// item" warning, that is, dropped a pay line that had no pay code (AC-23; <see cref="SkippedPayLineLog"/>). Arm (f) is kind F (CI): on the base of S148's demo rows the world
/// holds none of them and the arm fails naming the table; argued, not run locally (Testcontainers).
/// </para>
///
/// <para>
/// <b>Capture.</b> While the golden file is absent the fact FAILS, on purpose, with the words <c>golden capture</c> and
/// the whole text between markers in its message; CI keeps it in <c>test-results</c> and the Orchestrator commits it
/// unchanged. When the file exists the fact compares and never writes anything.
/// </para>
///
/// <para>
/// <b>Kind: R</b> (a regression pin: the v2 golden is captured at CI-W4 on the TASK-15082 branch and accepted only against the hand text), Docker-gated
/// (<c>[Trait("Category","Docker")]</c>): <b>CI-pending</b>, never locally green. <b>Red conditions</b> (argued, not run
/// locally): at the capture run each fact fails at <c>golden capture</c> by design; afterwards each fails on any change
/// to a demo payslip line (hours, amount, wage type, period, rule, time type, OK version), to an export record's opening
/// or closing balance or provenance, to its flex outcome (cap state and hours removed, the exit's kind, date and hours,
/// the minus-cap breach, the daily-cap excess, the membership stretches) or to the month's norm (<c>result_norm</c>), or
/// to the number of approved months; M-1a/M-1b-style canonicaliser breakage is
/// covered by PIN-1b.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class DemoPayLinesPinTests
{
    [Fact]
    public async Task World20260115_December2025_EqualsGolden() =>
        DemoWorldPayRun.AssertEqualsGolden(PinnedWorld.December2025, await DemoWorldPayRun.RunAsync(PinnedWorld.December2025));

    [Fact]
    public async Task World20260715_June2026_EqualsGolden() =>
        DemoWorldPayRun.AssertEqualsGolden(PinnedWorld.June2026, await DemoWorldPayRun.RunAsync(PinnedWorld.June2026));
}

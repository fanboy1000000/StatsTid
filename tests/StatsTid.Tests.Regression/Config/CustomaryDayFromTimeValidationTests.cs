using System.Net;
using System.Text.Json;
using StatsTid.Tests.Regression.Payroll;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15051-T (AC-2.15's name; RQ-g in both directions; TASK-15030's item 4; rulings W2d-7 and R-D68) - the two editors of a
/// clock-time ("paid day off from 12:00") customary day protect its office-hours window, so payroll never meets a clock-time custom it
/// cannot price.
///
/// <para><b>In plain language.</b> "Off from 12:00" is worth the office hours after noon. If the institution's office-hours profile has
/// no window for that weekday there is no value, and payroll refuses the whole month. So the custom editor refuses to <i>create</i>
/// (or reinstate) such a custom where a window it needs is missing, and the profile editor refuses to <i>remove</i> a window an
/// active clock-time custom needs. Both refusals are the house 400 and name the field, never a date. Payroll's own refusal stays as the
/// backstop (<c>ClockTimeCustomRefusalTests</c>).</para>
///
/// <para><b>The rule as ruled and built</b> (W2d-7; TASK-15051's report). The scope is the organisation's profiles for the custom's
/// agreement, or for every agreement that has a profile in force on or after its start when it names none. No profile is no window. A
/// window is both times set, on whole minutes, the end after the start. Both kinds of custom are checked. The days checked are a
/// single date's own weekday when that is a working day (a Saturday is never priced, so it is not checked), and for a recurring custom
/// every occurrence from its start, with all five weekday windows (a recurring custom can fall on any of them), weekend occurrences
/// included. Direction 1 answers 400 <c>OFFICE_HOURS_WINDOW_MISSING</c> on <c>PartFromTime</c>; direction 2 answers 400
/// <c>REQUIRED_BY_CUSTOMARY_DAY</c>, one entry per missing weekday naming its start field (<c>OfficeHoursFriStart</c>).</para>
///
/// <para><b>Fixture.</b> <see cref="FlexRecordingWorld"/> (the real Backend host; each person has an organisation of their own), HK OK26.
/// Profiles and customs go through their writers (the profile PUT, the customs POST); the cases the writers cannot make by design are
/// seeded by SQL and say so. Dates, each checked: Friday 5 June 2026, Monday 8 June 2026, Wednesday 10 June 2026, Saturday 6 June 2026
/// and Sunday 6 June 2027. OK26 starts on 1 April 2026. Docker-gated: <b>CI-pending</b>, never locally green. Every refusal is
/// asserted date-free (ADR-040 D7) and to have written nothing.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class CustomaryDayFromTimeValidationTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private const string CreateRefusal = "Customary day validation failed";
    private const string ProfileRefusal = "Profile validation failed";

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public CustomaryDayFromTimeValidationTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    // ─── direction 1: create ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (CI), direction 1.</b> Windows Monday to Thursday only (08:00-16:00, through the profile writer, from 1 April 2026). A
    /// single-date <c>FROM_TIME</c> 12:00 custom on Friday 5 June 2026 is refused <b>400</b>, exactly one entry, field
    /// <c>PartFromTime</c>, code <c>OFFICE_HOURS_WINDOW_MISSING</c>, no nearest value, and the body holds no date; no custom is written.
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> the customs writer checks no window, so the same POST answers 201 and the
    /// 400 assertion fails. Mutation <c>15051-T/L-3</c> (the check skipped on reinstate) leaves this green.</para>
    /// </summary>
    [Fact]
    public async Task Create_SingleDateFromTime_OnAFridayWithNoWindow_Refused400_OnPartFromTime()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu");

        var (status, body) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-05"));

        AssertRefusal(status, body, CreateRefusal, ("PartFromTime", "OFFICE_HOURS_WINDOW_MISSING"));
        Assert.Equal(0, await _w.CountAsync("SELECT COUNT(*) FROM customary_days WHERE org_id = @o", ("o", p.OrgId)));
    }

    /// <summary>
    /// <b>Kind R (CI), direction 1, the non-vacuity of the fact above.</b> The same profile and the same custom on Monday 8 June 2026,
    /// which has a window: <b>201</b>.
    /// <para><b>Red conditions (R).</b> A check that refused every <c>FROM_TIME</c> custom (or read the wrong weekday) answers 400 here.</para>
    /// </summary>
    [Fact]
    public async Task Create_SingleDateFromTime_OnAMondayWithAWindow_Created201()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu");

        var (status, body) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-08"));

        Assert.True(status == HttpStatusCode.Created, $"expected 201, got {(int)status}: {body}");
        Assert.Equal(1, await _w.CountAsync("SELECT COUNT(*) FROM customary_days WHERE org_id = @o", ("o", p.OrgId)));
    }

    /// <summary>
    /// <b>Kind F (CI), direction 1, recurring.</b> Windows Monday to Thursday only. A recurring <c>FROM_TIME</c> custom (10 June every
    /// year, from Monday 8 June 2026) can fall on a Friday in a later year, so it needs all five windows: refused <b>400</b> on
    /// <c>PartFromTime</c>, even though its first occurrence, Wednesday 10 June 2026, has a window.
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> the writer takes it (201). A check of the first occurrence's weekday only
    /// accepts it too.</para>
    /// </summary>
    [Fact]
    public async Task Create_RecurringFromTime_WithWindowsOnlyMondayToThursday_Refused400()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu");

        var (status, body) = await _w.TryAddCustomAsync(p, FromTimeBody(recurringMonth: 6, recurringDay: 10, validFrom: "2026-06-08"));

        AssertRefusal(status, body, CreateRefusal, ("PartFromTime", "OFFICE_HOURS_WINDOW_MISSING"));
        Assert.Equal(0, await _w.CountAsync("SELECT COUNT(*) FROM customary_days WHERE org_id = @o", ("o", p.OrgId)));
    }

    /// <summary>
    /// <b>Kind R (CI), direction 1, recurring (R-D68).</b> The same recurring custom with all five windows set: <b>201</b>.
    /// <para><b>Red conditions (R).</b> A recurring custom refused whatever the windows (or one that demanded a sixth) answers 400.</para>
    /// </summary>
    [Fact]
    public async Task Create_RecurringFromTime_WithAllFiveWindows_Created201()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu", "Fri");

        var (status, body) = await _w.TryAddCustomAsync(p, FromTimeBody(recurringMonth: 6, recurringDay: 10, validFrom: "2026-06-08"));

        Assert.True(status == HttpStatusCode.Created, $"expected 201, got {(int)status}: {body}");
    }

    /// <summary>
    /// <b>Kind F (CI; red on <c>3f166866</c>, run on a local cluster), TASK-15051's declared deviation 6 (R-D68; pinned as built, Step 5a judges it).</b> All five windows exist, in a
    /// profile in force from Monday 8 June 2026. A recurring <c>FROM_TIME</c> custom on 6 June from Monday 1 June 2026 has a
    /// <i>weekend</i> first occurrence, Saturday 6 June 2026, when no profile is in force: refused <b>400</b> on <c>PartFromTime</c> (a
    /// recurring custom needs a profile on every occurrence). That is the only gap: the same custom starting on Monday 8 June 2026, whose
    /// first occurrence is Sunday 6 June 2027 with the profile in force, is <b>201</b>.
    /// <para><b>Red conditions (R).</b> A check that skipped weekend occurrences accepts the first request (201); one that asked for the
    /// windows on a weekend day, or ignored the profile's start, refuses the second.</para>
    /// </summary>
    [Fact]
    public async Task Create_RecurringFromTime_WeekendOccurrenceWithNoProfileInForce_Refused400_TheOnlyGap()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", new DateOnly(2026, 6, 8), Windows("Mon", "Tue", "Wed", "Thu", "Fri"));

        var (refused, refusedBody) = await _w.TryAddCustomAsync(p, FromTimeBody(recurringMonth: 6, recurringDay: 6, validFrom: "2026-06-01"));
        var (created, createdBody) = await _w.TryAddCustomAsync(p, FromTimeBody(recurringMonth: 6, recurringDay: 6, validFrom: "2026-06-08"));

        AssertRefusal(refused, refusedBody, CreateRefusal, ("PartFromTime", "OFFICE_HOURS_WINDOW_MISSING"));
        Assert.True(created == HttpStatusCode.Created, $"the same custom starting after the gap: expected 201, got {(int)created}: {createdBody}");
        Assert.Equal(1, await _w.CountAsync("SELECT COUNT(*) FROM customary_days WHERE org_id = @o", ("o", p.OrgId)));
    }

    /// <summary>
    /// <b>Kind F (CI), direction 1, "no profile is no window" (W2d-7 precision 1).</b> An organisation with no local profile at all: a
    /// single-date <c>FROM_TIME</c> custom on Wednesday 10 June 2026 is refused <b>400</b> on <c>PartFromTime</c>.
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> it is created (201). A check that treated an absent profile as "nothing to
    /// check" also accepts it.</para>
    /// </summary>
    [Fact]
    public async Task Create_FromTime_WhereTheOrganisationHasNoProfileAtAll_Refused400()
    {
        var p = await _w.NewPersonAsync();

        var (status, body) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-10"));

        AssertRefusal(status, body, CreateRefusal, ("PartFromTime", "OFFICE_HOURS_WINDOW_MISSING"));
        Assert.Equal(0, await _w.CountAsync("SELECT COUNT(*) FROM customary_days WHERE org_id = @o", ("o", p.OrgId)));
    }

    /// <summary>
    /// <b>Kind F (CI), both kinds are checked (W2d-7 precision 2).</b> A <c>CLOSURE_DAY</c> from 12:00 (<c>FROM_TIME</c>) on Friday 5 June
    /// 2026 with no Friday window is refused <b>400</b> on <c>PartFromTime</c> too: ADR-043 D9 allows a clock-time part only where
    /// office hours are set, for either kind.
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> it is created (201); a check limited to <c>PAID_DAY_OFF</c> accepts it too.</para>
    /// </summary>
    [Fact]
    public async Task Create_ClosureDayFromTime_OnAFridayWithNoWindow_Refused400()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu");

        var (status, body) = await _w.TryAddCustomAsync(p, new
        {
            singleDate = "2026-06-05", kind = "CLOSURE_DAY", part = "FROM_TIME", partFromTime = "12:00:00", validFrom = "2026-01-01",
        });

        AssertRefusal(status, body, CreateRefusal, ("PartFromTime", "OFFICE_HOURS_WINDOW_MISSING"));
    }

    /// <summary>
    /// <b>Kind R (CI), a non-working day is never priced (R-D46 ruling 1).</b> No profile at all, and a single-date <c>FROM_TIME</c>
    /// custom on Saturday 6 June 2026: <b>201</b>; payroll values it at 0 (<c>ClockTimeCustomRefusalTests</c>'s Saturday fact).
    /// <para><b>Red conditions (R).</b> A check that did not skip a non-working day refuses it.</para>
    /// </summary>
    [Fact]
    public async Task Create_SingleDateFromTime_OnASaturdayWithNoProfile_Created201()
    {
        var p = await _w.NewPersonAsync();

        var (status, body) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-06"));

        Assert.True(status == HttpStatusCode.Created, $"expected 201, got {(int)status}: {body}");
    }

    /// <summary>
    /// <b>Kind F (CI), "a window is one payroll can price" (TASK-15051's declared deviation 6; R-D68).</b> The organisation's HK profile
    /// has a Friday window whose start is not on a whole minute (08:00:30-16:00:00), <b>seeded by SQL</b>: the profile writer refuses
    /// <c>NOT_WHOLE_MINUTE</c>, so only a row from outside the editors can hold it. <c>CustomaryDayHours</c> would refuse to price from it,
    /// so it counts as no window: a single-date <c>FROM_TIME</c> custom on Friday 5 June 2026 is refused <b>400</b>.
    /// <para>The other half of R-D68's sentence, a window <i>ending before it starts</i>, cannot be built: <c>init.sql</c>'s CHECK
    /// <c>local_agreement_profiles_office_hours_fri_check</c> (and the other four) requires start &lt; end and both set or neither, so
    /// no row can hold it (reported as a brief contradiction).</para>
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> the writer takes the custom (201). A window test of "both times set" alone
    /// accepts the half-minute start.</para>
    /// </summary>
    [Fact]
    public async Task Create_FromTime_WhereTheFridayWindowIsOffWholeMinutes_CountsAsNoWindow_Refused400()
    {
        var p = await _w.NewPersonAsync();
        await _w.ExecAsync(
            """
            INSERT INTO local_agreement_profiles (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to,
                                                  office_hours_fri_start, office_hours_fri_end, created_by, version)
            VALUES (gen_random_uuid(), @o, 'HK', 'OK26', DATE '2026-04-01', NULL, TIME '08:00:30', TIME '16:00:00', 'S150-TEST', 1)
            """, ("o", p.OrgId));

        var (status, body) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-05"));

        AssertRefusal(status, body, CreateRefusal, ("PartFromTime", "OFFICE_HOURS_WINDOW_MISSING"));
    }

    // ─── direction 1: reinstate ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (CI), direction 1, reinstate.</b> Windows Monday to Friday. A single-date <c>FROM_TIME</c> custom on Friday 5 June 2026
    /// is created (201) and withdrawn (200, from 2 January 2026, so it is no longer in force); the profile then drops its Friday window
    /// through the profile writer from 1 May 2026 (allowed: nothing in force needs it, <b>200</b>); the reinstate from 2 January 2026
    /// is refused <b>400</b> on <c>PartFromTime</c>, and no new row is written.
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> the reinstate answers 201. Mutation <c>15051-T/L-3</c> (the window check
    /// skipped on reinstate, the create's kept) turns this red and no other fact here.</para>
    /// </summary>
    [Fact]
    public async Task Reinstate_AfterTheWindowItNeededWasRemoved_Refused400()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu", "Fri");
        var (created, createdBody) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-05"));
        Assert.True(created == HttpStatusCode.Created, $"set-up: the create should answer 201, got {(int)created}: {createdBody}");
        var customId = JsonDocument.Parse(createdBody).RootElement.GetProperty("customId").GetGuid();
        var (withdrawn, withdrawnBody) = await _w.PostCustomRouteAsync(p, customId, "withdraw", new { validTo = "2026-01-02" });
        Assert.True(withdrawn == HttpStatusCode.OK, $"set-up: the withdraw should answer 200, got {(int)withdrawn}: {withdrawnBody}");
        var dropped = await _w.TrySaveProfileAsync(p, "OK26", new DateOnly(2026, 5, 1), Windows("Mon", "Tue", "Wed", "Thu"),
            await _w.OpenProfileVersionAsync(p, "OK26"));
        Assert.True(dropped.Status == HttpStatusCode.OK, $"set-up: dropping a window nothing in force needs should answer 200, got {(int)dropped.Status}: {dropped.Body}");

        var (status, body) = await _w.PostCustomRouteAsync(p, customId, "reinstate", new { validFrom = "2026-01-02" });

        AssertRefusal(status, body, CreateRefusal, ("PartFromTime", "OFFICE_HOURS_WINDOW_MISSING"));
        Assert.Equal(1, await _w.CountAsync("SELECT COUNT(*) FROM customary_days WHERE org_id = @o", ("o", p.OrgId)));
    }

    // ─── direction 2: the profile PUT ──────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (CI), direction 2.</b> Windows Monday to Friday; an ACTIVE single-date <c>FROM_TIME</c> custom falls on Friday 5 June 2026
    /// (created through the writer). A profile PUT from 1 May 2026 that clears the Friday window is refused <b>400</b> "Profile
    /// validation failed", exactly one entry naming <c>OfficeHoursFriStart</c> with code <c>REQUIRED_BY_CUSTOMARY_DAY</c>, no nearest
    /// value, no date in the body; the profile is unchanged (same version, still one row).
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> the PUT answers 200 and supersedes the profile. Mutation
    /// <c>15051-T/L-6</c> (the profile PUT's check skipped) turns this and the no-op fact below red.</para>
    /// </summary>
    [Fact]
    public async Task ProfilePut_ClearingTheFridayWindow_WhileAFridayFromTimeCustomIsActive_Refused400_NamingTheFridayField()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu", "Fri");
        var (created, createdBody) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-05"));
        Assert.True(created == HttpStatusCode.Created, $"set-up: the create should answer 201, got {(int)created}: {createdBody}");
        var versionBefore = await _w.OpenProfileVersionAsync(p, "OK26");

        var (status, body, _) = await _w.TrySaveProfileAsync(p, "OK26", new DateOnly(2026, 5, 1), Windows("Mon", "Tue", "Wed", "Thu"), versionBefore);

        AssertRefusal(status, body, ProfileRefusal, ("OfficeHoursFriStart", "REQUIRED_BY_CUSTOMARY_DAY"));
        var versionAfter = await _w.OpenProfileVersionAsync(p, "OK26");
        var profileRows = await _w.CountAsync("SELECT COUNT(*) FROM local_agreement_profiles WHERE org_id = @o", ("o", p.OrgId));
        Assert.Multiple(
            () => Assert.Equal(versionBefore, versionAfter),
            () => Assert.Equal(1, profileRows));
    }

    /// <summary>
    /// <b>Kind R (CI), direction 2, the non-vacuity.</b> The same world; a profile PUT from 1 May 2026 that clears the <i>Monday</i>
    /// window (no custom needs it) and keeps the Friday one: <b>200</b>.
    /// <para><b>Red conditions (R).</b> A check that refused any change to the windows while a clock-time custom exists answers 400.</para>
    /// </summary>
    [Fact]
    public async Task ProfilePut_ClearingAWindowNoCustomNeeds_Saved200()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu", "Fri");
        var (created, createdBody) = await _w.TryAddCustomAsync(p, FromTimeBody(singleDate: "2026-06-05"));
        Assert.True(created == HttpStatusCode.Created, $"set-up: the create should answer 201, got {(int)created}: {createdBody}");

        var (status, body, _) = await _w.TrySaveProfileAsync(p, "OK26", new DateOnly(2026, 5, 1), Windows("Tue", "Wed", "Thu", "Fri"),
            await _w.OpenProfileVersionAsync(p, "OK26"));

        Assert.True(status == HttpStatusCode.OK, $"expected 200, got {(int)status}: {body}");
    }

    /// <summary>
    /// <b>Kind F (CI; the second answer is red on <c>3f166866</c>, which checks nothing), TASK-15051's declared deviation 5 (R-D68; pinned as built, Step 5a judges it).</b> The profile has windows Monday
    /// to Thursday. A save that changes nothing (the same effective date, the same windows, <c>If-Match</c> the current version) is
    /// <b>200</b> while no clock-time custom exists. An ACTIVE <c>FROM_TIME</c> custom on Friday 5 June 2026 is then added <b>by
    /// SQL</b> (the customs writer refuses it: no Friday window; this is the state a profile that already lacks a window is in), and
    /// the same save is refused <b>400</b> naming <c>OfficeHoursFriStart</c>: the profile as it stands lacks the window too, so the
    /// check also refuses a save that would be a no-op.
    /// <para><b>Red conditions (R).</b> A check that ran only on saves that remove a window (or after the no-op short circuit) answers
    /// 200 the second time. Mutation <c>15051-T/L-6</c> turns the second answer 200.</para>
    /// </summary>
    [Fact]
    public async Task ProfilePut_ThatChangesNothing_IsRefused400_WhileAnActiveFromTimeCustomLacksItsWindow()
    {
        var p = await PersonWithWindowsAsync("Mon", "Tue", "Wed", "Thu");
        var version = await _w.OpenProfileVersionAsync(p, "OK26");
        var same = Windows("Mon", "Tue", "Wed", "Thu");

        var (control, controlBody, _) = await _w.TrySaveProfileAsync(p, "OK26", new DateOnly(2026, 4, 1), same, version);
        Assert.True(control == HttpStatusCode.OK, $"the control: a save that changes nothing, with no clock-time custom, should answer 200, got {(int)control}: {controlBody}");

        await _w.ExecAsync(
            """
            INSERT INTO customary_days (custom_id, org_id, single_date, kind, part, part_from_time, paid_mode, status, valid_from, created_by)
            VALUES (gen_random_uuid(), @o, DATE '2026-06-05', 'PAID_DAY_OFF', 'FROM_TIME', TIME '12:00', 'GIVEN_TO_ALL', 'ACTIVE', DATE '2026-01-01', 'S150-TEST')
            """, ("o", p.OrgId));
        var (status, body, _) = await _w.TrySaveProfileAsync(p, "OK26", new DateOnly(2026, 4, 1), same, await _w.OpenProfileVersionAsync(p, "OK26"));

        AssertRefusal(status, body, ProfileRefusal, ("OfficeHoursFriStart", "REQUIRED_BY_CUSTOMARY_DAY"));
    }

    // ─── helpers ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A person of an organisation of their own whose HK/OK26 profile has 08:00-16:00 windows on the given weekdays, saved through the profile writer from 1 April 2026.</summary>
    private async Task<Person> PersonWithWindowsAsync(params string[] days)
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", new DateOnly(2026, 4, 1), Windows(days));
        return p;
    }

    private static Dictionary<string, object?> Windows(params string[] days)
    {
        var settings = new Dictionary<string, object?>();
        foreach (var day in days)
        {
            settings[$"officeHours{day}Start"] = "08:00:00";
            settings[$"officeHours{day}End"] = "16:00:00";
        }
        return settings;
    }

    /// <summary>A <c>FROM_TIME</c> 12:00 paid day off given to all, on a single date or recurring, from <paramref name="validFrom"/>.</summary>
    private static object FromTimeBody(string? singleDate = null, int? recurringMonth = null, int? recurringDay = null, string validFrom = "2026-01-01") => new
    {
        singleDate, recurringMonth, recurringDay, kind = "PAID_DAY_OFF", part = "FROM_TIME", partFromTime = "12:00:00",
        paidMode = "GIVEN_TO_ALL", validFrom,
    };

    /// <summary>
    /// The house 400: the status, the <c>error</c> text and EXACTLY the given (field, code) entries with no nearest value; and the body
    /// holds no date (ADR-040 D7: nothing in a refusal can be an employment date).
    /// </summary>
    private static void AssertRefusal(HttpStatusCode status, string body, string error, params (string Field, string Code)[] fields)
    {
        Assert.True(status == HttpStatusCode.BadRequest, $"expected 400, got {(int)status}: {body}");
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Equal(error, root.GetProperty("error").GetString());
        var entries = root.GetProperty("fields").EnumerateArray()
            .Select(f => (f.GetProperty("field").GetString()!, f.GetProperty("code").GetString()!, f.GetProperty("nearestValid").ValueKind)).ToArray();
        Assert.Equal(fields.Select(f => (f.Field, f.Code, JsonValueKind.Null)).ToArray(), entries);
        Assert.DoesNotContain("2026", body, StringComparison.Ordinal);
        Assert.DoesNotContain("2027", body, StringComparison.Ordinal);
    }
}

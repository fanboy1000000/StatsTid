using System.Net;
using System.Text;
using System.Text.Json;
using StatsTid.Tools.DemoSeed.Loading;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// S152 TASK-15214 (AC-29, the demo loader): approve and reject carry the version of the month the loader saw, as
/// <c>If-Match: "&lt;version&gt;"</c> (PLAN-s152 C1). The real <see cref="DemoLoader"/> runs against <see cref="FakeApi"/>,
/// which answers from memory. The version numbers are arbitrary and differ per person, so neither a constant nor another
/// person's version can pass.
/// </summary>
public sealed class MonthVersionLoadTests
{
    private const string Admin = "demo_admin";
    private const string Root = "root";
    private const string Org = "ORG";

    /// <summary>Red conditions: before the change no header is sent (expected ["5"], actual []).
    /// Mutations: send a constant; send no header.</summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("APPROVED", "approve")]
    [InlineData("REJECTED", "reject")]
    public async Task ANewMonth_IsDecidedOnTheVersionTheSendAnswered(string outcome, string act)
    {
        var api = new FakeApi();
        var first = api.WillSend("e1", version: 5);
        var second = api.WillSend("e2", version: 9);

        var result = await LoadAsync(api, Row("e1", outcome), Row("e2", outcome));

        Assert.Equal(new[] { "\"5\"" }, api.IfMatchOf(first, act));
        Assert.Equal(new[] { "\"9\"" }, api.IfMatchOf(second, act));
        Assert.Equal(0, result.PeriodOutcomeFailures);
        Assert.Equal(2, result.PeriodsApproved + result.PeriodsRejected);
    }

    /// <summary>A rejected month is read at one version and then sent again, which raises it: the send's answer counts.
    /// Red conditions: as above. Mutation: keep the version that was read.</summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task AMonthSentAgain_IsDecidedOnTheSendsVersion_NotTheOlderRead()
    {
        var api = new FakeApi();
        var id = api.Holds("e1", "REJECTED", version: 3);
        api.WillSend("e1", version: 4);

        await LoadAsync(api, Row("e1", "APPROVED"));

        Assert.Equal(new[] { "\"4\"" }, api.IfMatchOf(id, "approve"));
    }

    /// <summary>Red conditions: before the change no header is sent. Mutation: do not read <c>version</c> from the list.</summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("APPROVED", "approve")]
    [InlineData("REJECTED", "reject")]
    public async Task AResumedLoad_DecidesOnTheVersionItRead(string outcome, string act)
    {
        var api = new FakeApi();
        var id = api.Holds("e1", "EMPLOYEE_APPROVED", version: 7);

        var result = await LoadAsync(api, Row("e1", outcome));

        Assert.Equal(new[] { "\"7\"" }, api.IfMatchOf(id, act));
        Assert.DoesNotContain(api.Requests, r => r.Path == "/api/approval/send");
        Assert.Equal(0, result.PeriodOutcomeFailures);
    }

    /// <summary>A refused decision is a failed outcome, and is not tried again on a newer version.
    /// Mutations: count a 412 as a success; try again after a 412.</summary>
    [Theory]
    [Trait("S152", "GUARD")]
    [InlineData("APPROVED", "approve", 412)]
    [InlineData("REJECTED", "reject", 412)]
    [InlineData("APPROVED", "approve", 428)]
    [InlineData("REJECTED", "reject", 428)]
    public async Task ARefusedVersion_IsAFailedOutcome_AndIsNotRetried(string outcome, string act, int status)
    {
        var api = new FakeApi { DecisionStatus = (HttpStatusCode)status };
        var id = api.WillSend("e1", version: 5);

        var result = await LoadAsync(api, Row("e1", outcome));

        Assert.Equal(1, result.PeriodOutcomeFailures);
        Assert.Equal(0, result.PeriodsApproved + result.PeriodsRejected);
        Assert.Single(api.Requests, r => r.Path == $"/api/approval/{id}/{act}");
        Assert.Single(api.Requests, r => r.Path == "/api/approval/by-month");
        Assert.Contains(result.Warnings, w => w.Contains(status.ToString()));
    }

    /// <summary>Without a version the loader does not know what it would approve, so it approves nothing.
    /// Red conditions: before the change the month is approved. Mutation: fall back to a constant.</summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ASendAnswerWithoutAVersion_IsAFailedOutcome_AndNothingIsApproved()
    {
        var api = new FakeApi();
        api.WillSend("e1", version: null);

        var result = await LoadAsync(api, Row("e1", "APPROVED"));

        Assert.DoesNotContain(api.Requests, r => r.Path.EndsWith("/approve", StringComparison.Ordinal));
        Assert.Equal(1, result.PeriodOutcomeFailures);
    }

    /// <summary>The same for a resumed month whose list item carries no version. Mutation: fall back to a constant.</summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task AResumedMonthWithoutAVersion_IsAFailedOutcome_AndNothingIsApproved()
    {
        var api = new FakeApi();
        api.Holds("e1", "EMPLOYEE_APPROVED", version: null);

        var result = await LoadAsync(api, Row("e1", "APPROVED"));

        Assert.DoesNotContain(api.Requests, r => r.Path.EndsWith("/approve", StringComparison.Ordinal));
        Assert.Equal(1, result.PeriodOutcomeFailures);
    }

    /// <summary>The Skema month may answer 409 <c>month_changing</c> (C2), which means "ask again": the loader does, and
    /// finds the month complete. Red conditions: before the change it asks once and saves the month again.
    /// Mutation: ask once.</summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ASkemaMonthThatIsChanging_IsReadAgain()
    {
        var api = new FakeApi { ChangingReads = 1 };

        var result = await LoadAsync(api, WithOneAbsence(Row("e1", "NONE")));

        Assert.Equal(2, api.Requests.Count(r => r.Path == "/api/skema/e1/month"));
        Assert.Equal(1, result.MonthsAlreadyComplete);
        Assert.DoesNotContain(api.Requests, r => r.Path == "/api/skema/e1/save");
    }

    /// <summary>A month that never settles is given up after three reads and treated as any other failed read: the month is
    /// saved. Red conditions: before the change it is read once. Mutation: no limit (the test then never ends) or another one.</summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ASkemaMonthThatKeepsChanging_IsReadThreeTimes_ThenSaved()
    {
        var api = new FakeApi { ChangingReads = 5 };

        await LoadAsync(api, WithOneAbsence(Row("e1", "NONE")));

        Assert.Equal(3, api.Requests.Count(r => r.Path == "/api/skema/e1/month"));
        Assert.Single(api.Requests, r => r.Path == "/api/skema/e1/save");
    }

    /// <summary>Only <c>month_changing</c> means "ask again". Mutation: read again on every 409.</summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task ASkemaMonthRefusedForAnotherReason_IsReadOnce()
    {
        var api = new FakeApi { ChangingReads = 5, ChangingError = "another_reason" };

        await LoadAsync(api, WithOneAbsence(Row("e1", "NONE")));

        Assert.Single(api.Requests, r => r.Path == "/api/skema/e1/month");
    }

    private static DemoActivity Row(string employee, string outcome) => new()
    {
        EmployeeId = employee,
        OrgId = Org,
        Year = 2026,
        Month = 5,
        PeriodOutcome = outcome,
    };

    private static DemoActivity WithOneAbsence(DemoActivity row)
    {
        row.Absences.Add(new DemoAbsence { Date = "2026-05-04", AbsenceType = "VACATION", Hours = 7.4m });
        return row;
    }

    private static async Task<DemoLoader.LoadResult> LoadAsync(FakeApi api, params DemoActivity[] activity)
    {
        var manifest = new DemoManifest
        {
            AdminUserId = Admin,
            Password = "password",
            Trees = { new DemoTree { OrganisationId = Org, RootEmployeeId = Root } },
            Activity = activity.ToList(),
        };
        using var client = new ApiClient("http://demo.test", api);
        return await new DemoLoader(client, manifest, 200, _ => { }).LoadAsync(CancellationToken.None);
    }

    /// <summary>The few routes the activity stage calls, answered from memory; every request is kept.</summary>
    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, (Guid Id, string Status, long? Version)> _held = new();
        private readonly Dictionary<string, (Guid Id, long? Version)> _sends = new();

        public List<(string Path, string? IfMatch)> Requests { get; } = new();
        public HttpStatusCode DecisionStatus { get; init; } = HttpStatusCode.OK;

        /// <summary>How many reads of the Skema month answer 409 with <see cref="ChangingError"/> before one succeeds.</summary>
        public int ChangingReads { get; set; }
        public string ChangingError { get; init; } = "month_changing";

        public Guid Holds(string employee, string status, long? version)
        {
            var id = Guid.NewGuid();
            _held[employee] = (id, status, version);
            return id;
        }

        public Guid WillSend(string employee, long? version)
        {
            var id = _held.TryGetValue(employee, out var held) ? held.Id : Guid.NewGuid();
            _sends[employee] = (id, version);
            return id;
        }

        /// <summary>The If-Match of each such decision on the month; a decision without the header adds nothing.</summary>
        public IEnumerable<string> IfMatchOf(Guid id, string act) =>
            Requests.Where(r => r.Path == $"/api/approval/{id}/{act}" && r.IfMatch is not null).Select(r => r.IfMatch!);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add((path, request.Headers.TryGetValues("If-Match", out var v) ? string.Join(",", v) : null));

            switch (path)
            {
                case "/api/auth/login":
                    return Json(HttpStatusCode.OK, new { token = "t" });
                case "/api/approval/by-month":
                    return Json(HttpStatusCode.OK, _held.Select(h =>
                    {
                        var item = new Dictionary<string, object>
                        {
                            ["periodId"] = h.Value.Id,
                            ["employeeId"] = h.Key,
                            ["status"] = h.Value.Status,
                        };
                        if (h.Value.Version is { } version)
                            item["version"] = version;
                        return item;
                    }));
                case "/api/approval/send":
                    using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)))
                    {
                        var (id, version) = _sends[body.RootElement.GetProperty("employeeId").GetString()!];
                        return version is null
                            ? Json(HttpStatusCode.OK, new { periodId = id, status = "EMPLOYEE_APPROVED" })
                            : Json(HttpStatusCode.OK, new { periodId = id, status = "EMPLOYEE_APPROVED", version });
                    }
                case var p when p.EndsWith("/month", StringComparison.Ordinal):
                    return ChangingReads-- > 0
                        ? Json(HttpStatusCode.Conflict, new { error = ChangingError, message = "Prøv igen." })
                        : Json(HttpStatusCode.OK, new { absences = new[] { 1 }, entries = Array.Empty<int>(), workTime = Array.Empty<int>() });
                case var p when p.EndsWith("/save", StringComparison.Ordinal):
                    return Json(HttpStatusCode.OK, new { });
                case var p when p.EndsWith("/approve", StringComparison.Ordinal) || p.EndsWith("/reject", StringComparison.Ordinal):
                    return Json(DecisionStatus, new { });
                default:
                    throw new InvalidOperationException($"The fake API has no route {request.Method} {path}.");
            }
        }

        private static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
    }
}

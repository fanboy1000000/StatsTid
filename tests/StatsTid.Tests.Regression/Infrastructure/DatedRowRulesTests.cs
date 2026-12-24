using Npgsql;
using StatsTid.Tests.Regression.Hosting;
using Testcontainers.PostgreSql;

namespace StatsTid.Tests.Regression.Infrastructure;

/// <summary>
/// S157 TASK-15701-T (criteria 8, 9, 10 per table, 12; contract K6): the database refuses two rows that cover the same
/// day for one key, and a row that ends before it starts. Direct SQL against the real <c>init.sql</c> on a plain
/// container (ruling 65: not <c>DockerHarness</c>, which makes its own copies of some tables first). No insert here uses
/// <c>ON CONFLICT DO NOTHING</c> (ruling 62 c), so a refused row is never silent. Every fact uses keys of its own.
///
/// <para><b>Unique indexes per table</b> (ruling 58; 23505 is expected only where one covers the collision):
/// <c>employee_profiles</c>, <c>user_agreement_codes</c>, <c>user_organisations</c>, <c>wage_type_mappings</c>,
/// <c>entitlement_configs</c>, <c>role_config_overrides</c>, <c>employee_entitlement_eligibility</c>,
/// <c>employee_hr_facts</c> (ACTIVE rows) each have one on the key among open rows and one on key + start;
/// <c>local_agreement_profiles</c> has only the one among open rows; <c>reporting_lines</c> only the two among open rows
/// (PRIMARY, ACTING); <c>customary_days</c> has none (criterion 9 covers it).</para>
///
/// <para>Docker-gated: CI-pending, never locally green.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class DatedRowRulesTests : IClassFixture<DatedRowRulesTests.Database>
{
    public sealed class Database : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("statstid_test").WithUsername("statstid").WithPassword("statstid_test").Build();

        public string Cs => _container.GetConnectionString();

        public async Task InitializeAsync()
        {
            await _container.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Cs);
        }

        public async Task DisposeAsync() => await _container.DisposeAsync();
    }

    private const string Customs = "customary_days";

    private readonly Database _db;

    public DatedRowRulesTests(Database db) => _db = db;

    private static DateOnly D(int month, int day) => new(2030, month, day);

    public static TheoryData<string> Tables() => new()
    {
        "employee_profiles", "user_agreement_codes", "user_organisations", "local_agreement_profiles",
        "wage_type_mappings", "entitlement_configs", "role_config_overrides", "employee_entitlement_eligibility",
        "employee_hr_facts", "reporting_lines",
    };

    // ═══ Criterion 8 ═════════════════════════════════════════════════════════

    /// <summary><b>Red conditions.</b> Without <c>{table}_no_overlap</c> (M20 for one table) the second
    /// row is stored: "expected a database refusal (23P01 ...), but the row was stored". The two rows start on
    /// different days and both are closed, so no unique index covers them.</summary>
    [Theory, MemberData(nameof(Tables))]
    [Trait("S157", "RED")]
    public async Task OverlappingRow_IsRefusedByTheOverlapRule(string table)
    {
        var row = await NewRowAsync(table);
        await InsertAsync(table, row, D(1, 1), D(3, 1));

        var refusal = await TryInsertAsync(table, row, D(2, 1), D(4, 1));

        AssertRefused(refusal, "23P01", $"{table}_no_overlap");
    }

    /// <summary>A changed row is held to the rule too: a closed row whose end is moved into the next row's days.
    /// <b>Red conditions.</b> Without <c>employee_profiles_no_overlap</c> the change is stored. Both rows stay closed,
    /// so no unique index covers them.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task ClosedRowGrownIntoItsNeighbour_IsRefused()
    {
        var row = await NewRowAsync("employee_profiles");
        await InsertAsync("employee_profiles", row, D(1, 1), D(3, 1));
        await InsertAsync("employee_profiles", row, D(3, 1), D(5, 1));

        var refusal = await Record.ExceptionAsync(() => ExecuteAsync(
            "UPDATE employee_profiles SET effective_to = @to WHERE employee_id = @k AND effective_from = @from",
            ("to", D(4, 1)), ("k", row["employee_id"]), ("from", D(1, 1))));

        AssertRefused((PostgresException?)refusal, "23P01", "employee_profiles_no_overlap");
    }

    /// <summary>A voided row over an active one's days cannot be made active again. <b>Red conditions.</b> Without
    /// <c>employee_hr_facts_no_overlap</c> the change is stored.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task VoidedRowMadeActiveOverAnother_IsRefused()
    {
        var row = await NewRowAsync("employee_hr_facts");
        await InsertAsync("employee_hr_facts", row, D(1, 1), D(3, 1));
        await InsertAsync("employee_hr_facts", new Dictionary<string, object>(row) { ["status"] = "VOIDED" }, D(2, 1), D(4, 1));

        var refusal = await Record.ExceptionAsync(() => ExecuteAsync(
            "UPDATE employee_hr_facts SET status = 'ACTIVE' WHERE employee_id = @k AND status = 'VOIDED'",
            ("k", row["employee_id"])));

        AssertRefused((PostgresException?)refusal, "23P01", "employee_hr_facts_no_overlap");
    }

    /// <summary><b>Red conditions (GUARD, M18).</b> A rule over <c>[]</c> instead of <c>[)</c> counts the end day, so
    /// the row starting that day is refused and the insert throws 23P01.</summary>
    [Theory, MemberData(nameof(Tables))]
    [Trait("S157", "GUARD")]
    public async Task RowStartingTheDayTheOtherEnds_IsAccepted(string table)
    {
        var row = await NewRowAsync(table);
        await InsertAsync(table, row, D(1, 1), D(3, 1));

        await InsertAsync(table, row, D(3, 1), null);

        Assert.Equal(2L, await CountForKeyAsync(table, row));
    }

    /// <summary><b>Red conditions.</b> Without <c>{table}_end_not_before_start</c> the row is stored: "expected a
    /// database refusal (23514 ...), but the row was stored".</summary>
    [Theory, MemberData(nameof(Tables))]
    [Trait("S157", "RED")]
    public async Task EndBeforeStart_IsRefused(string table)
    {
        var row = await NewRowAsync(table);

        var refusal = await TryInsertAsync(table, row, D(3, 1), D(2, 1));

        AssertRefused(refusal, "23514", $"{table}_end_not_before_start");
    }

    /// <summary>A row that covers no days (how a row is retired) is accepted inside a covered period.
    /// <b>Red conditions (GUARD).</b> A CHECK of <c>effective_to &gt; effective_from</c> answers 23514; a rule that
    /// counts an empty row as covering answers 23P01.</summary>
    [Theory, MemberData(nameof(Tables))]
    [Trait("S157", "GUARD")]
    public async Task RowCoveringNoDays_IsAccepted(string table)
    {
        var row = await NewRowAsync(table);
        await InsertAsync(table, row, D(1, 1), D(3, 1));

        await InsertAsync(table, row, D(2, 1), D(2, 1));

        Assert.Equal(2L, await CountForKeyAsync(table, row));
    }

    /// <summary>Two rows over the same days that differ in one key column (or, for <c>employee_hr_facts</c>, a voided
    /// row) are both accepted. <b>Red conditions (GUARD).</b> A rule whose key lacks that column (or lacks the
    /// <c>status = 'ACTIVE'</c> condition) refuses the second row with 23P01.</summary>
    [Theory]
    [InlineData("employee_profiles", "employee_id")]
    [InlineData("user_agreement_codes", "user_id")]
    [InlineData("user_organisations", "user_id")]
    [InlineData("local_agreement_profiles", "org_id")]
    [InlineData("local_agreement_profiles", "agreement_code")]
    [InlineData("local_agreement_profiles", "ok_version")]
    [InlineData("wage_type_mappings", "time_type")]
    [InlineData("wage_type_mappings", "ok_version")]
    [InlineData("wage_type_mappings", "agreement_code")]
    [InlineData("wage_type_mappings", "position")]
    [InlineData("entitlement_configs", "entitlement_type")]
    [InlineData("entitlement_configs", "agreement_code")]
    [InlineData("entitlement_configs", "ok_version")]
    [InlineData("role_config_overrides", "employment_category")]
    [InlineData("role_config_overrides", "agreement_code")]
    [InlineData("role_config_overrides", "ok_version")]
    [InlineData("employee_entitlement_eligibility", "employee_id")]
    [InlineData("employee_entitlement_eligibility", "entitlement_type")]
    [InlineData("employee_hr_facts", "employee_id")]
    [InlineData("employee_hr_facts", "status")]
    [InlineData("reporting_lines", "employee_id")]
    [InlineData("reporting_lines", "relationship")]
    [Trait("S157", "GUARD")]
    public async Task RowForAnotherKey_IsAccepted(string table, string column)
    {
        var row = await NewRowAsync(table);
        await InsertAsync(table, row, D(1, 1), D(3, 1));
        var other = new Dictionary<string, object>(row) { [column] = await OtherValueAsync(column) };

        await InsertAsync(table, other, D(2, 1), D(4, 1));
    }

    // ═══ Criteria 8 and 9, customary_days ════════════════════════════════════

    /// <summary><b>Red conditions.</b> Without the two <c>customary_days</c> rules the second row is stored. With
    /// <c>agreement_code</c> null on both, it is also RED when <c>COALESCE</c> is left out (M19).</summary>
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, "HK")]
    [InlineData(true, "HK")]
    [Trait("S157", "RED")]
    public async Task Customary_OverlapForTheSameDayAndAgreement_IsRefused(bool yearly, string? agreementCode)
    {
        var row = await NewCustomAsync(yearly, agreementCode);
        await InsertAsync(Customs, row, D(1, 1), D(3, 1));

        var refusal = await TryInsertAsync(Customs, row, D(2, 1), D(4, 1));

        AssertRefused(refusal, "23P01",
            yearly ? "customary_days_recurring_no_overlap" : "customary_days_single_no_overlap");
    }

    /// <summary>A row for all agreements beside one for HK; another organisation; another date, month or day; a voided
    /// row. <b>Red conditions (GUARD).</b> A rule whose key lacks that column, or counts voided rows, answers
    /// 23P01.</summary>
    [Theory]
    [InlineData(false, "agreement_code")]
    [InlineData(true, "agreement_code")]
    [InlineData(false, "org_id")]
    [InlineData(true, "org_id")]
    [InlineData(false, "single_date")]
    [InlineData(true, "recurring_month")]
    [InlineData(true, "recurring_day")]
    [InlineData(false, "status")]
    [InlineData(true, "status")]
    [Trait("S157", "GUARD")]
    public async Task Customary_RowThatDoesNotCollide_IsAccepted(bool yearly, string column)
    {
        var row = await NewCustomAsync(yearly, null);
        await InsertAsync(Customs, row, D(1, 1), D(3, 1));
        var other = new Dictionary<string, object>(row) { [column] = await OtherValueAsync(column) };

        await InsertAsync(Customs, other, D(2, 1), D(4, 1));
    }

    /// <summary><b>Red conditions (GUARD, M18).</b> A <c>[]</c> range refuses the row starting on the end day.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("S157", "GUARD")]
    public async Task Customary_RowStartingTheDayTheOtherEnds_IsAccepted(bool yearly)
    {
        var row = await NewCustomAsync(yearly, null);
        await InsertAsync(Customs, row, D(1, 1), D(3, 1));

        await InsertAsync(Customs, row, D(3, 1), null);

        Assert.Equal(2L, await CountForKeyAsync(Customs, row));
    }

    /// <summary>The strict rule stays: an end on or before the start is refused, so a custom never covers no days.
    /// <b>Red conditions (GUARD).</b> Dropping <c>customary_days_valid_to_check</c> (or loosening it to
    /// <c>&gt;=</c> for the equal case) stores the row.</summary>
    [Theory]
    [InlineData(2, 28)]
    [InlineData(3, 1)]
    [Trait("S157", "GUARD")]
    public async Task Customary_EndNotAfterStart_IsRefused(int endMonth, int endDay)
    {
        var row = await NewCustomAsync(yearly: false, agreementCode: null);

        var refusal = await TryInsertAsync(Customs, row, D(3, 1), D(endMonth, endDay));

        AssertRefused(refusal, "23514", "customary_days_valid_to_check");
    }

    // ═══ Criterion 10, per table and per unique index ════════════════════════

    /// <summary>One row that breaks both the start-day index and the overlap rule gives 23505 from the index.
    /// <b>Red conditions (GUARD).</b> Creating the overlap rules before the unique indexes makes the answer
    /// 23P01.</summary>
    [Theory]
    [InlineData("employee_profiles", "idx_employee_profiles_history")]
    [InlineData("user_agreement_codes", "idx_user_agreement_codes_history")]
    [InlineData("user_organisations", "idx_user_organisations_history")]
    [InlineData("wage_type_mappings", "idx_wtm_natural_key_history")]
    [InlineData("entitlement_configs", "idx_ec_natural_key_history")]
    [InlineData("role_config_overrides", "idx_role_config_overrides_history")]
    [InlineData("employee_entitlement_eligibility", "idx_employee_entitlement_eligibility_history")]
    [InlineData("employee_hr_facts", "idx_employee_hr_facts_history")]
    [Trait("S157", "GUARD")]
    public async Task SameStartDay_KeepsAnswering23505_FromTheStartDayIndex(string table, string index)
    {
        var row = await NewRowAsync(table);
        await InsertAsync(table, row, D(1, 1), D(3, 1));

        var refusal = await TryInsertAsync(table, row, D(1, 1), D(5, 1));

        AssertRefused(refusal, "23505", index);
    }

    /// <summary>Two open rows with different start days break the open-row index and the overlap rule.
    /// <b>Red conditions (GUARD).</b> As above: the rule created first answers 23P01.</summary>
    [Theory]
    [InlineData("employee_profiles", "idx_employee_profiles_live", null)]
    [InlineData("user_agreement_codes", "idx_user_agreement_codes_live", null)]
    [InlineData("user_organisations", "idx_user_organisations_live", null)]
    [InlineData("local_agreement_profiles", "uq_local_agreement_profile_active", null)]
    [InlineData("wage_type_mappings", "idx_wtm_natural_key_open", null)]
    [InlineData("entitlement_configs", "idx_ec_natural_key_open", null)]
    [InlineData("role_config_overrides", "idx_role_config_overrides_live", null)]
    [InlineData("employee_entitlement_eligibility", "idx_employee_entitlement_eligibility_live", null)]
    [InlineData("employee_hr_facts", "idx_employee_hr_facts_live", null)]
    [InlineData("reporting_lines", "uq_reporting_line_active_primary", "PRIMARY")]
    [InlineData("reporting_lines", "uq_reporting_line_active_acting", "ACTING")]
    [Trait("S157", "GUARD")]
    public async Task TwoOpenRows_KeepAnswering23505_FromTheOpenRowIndex(string table, string index, string? relationship)
    {
        var row = await NewRowAsync(table, relationship);
        await InsertAsync(table, row, D(1, 1), null);

        var refusal = await TryInsertAsync(table, row, D(2, 1), null);

        AssertRefused(refusal, "23505", index);
    }

    /// <summary>Ruling 58: these two tables have no start-day index, so a second row with the same start day that is
    /// closed is refused by the overlap rule. <b>Red conditions.</b> Without <c>{table}_no_overlap</c> the row is
    /// stored: "expected a database refusal (23P01 ...), but the row was stored". The first row is open
    /// (<paramref name="firstIsOpen"/>) or closed.</summary>
    [Theory]
    [InlineData("local_agreement_profiles", null, true)]
    [InlineData("local_agreement_profiles", null, false)]
    [InlineData("reporting_lines", "PRIMARY", true)]
    [InlineData("reporting_lines", "PRIMARY", false)]
    [InlineData("reporting_lines", "ACTING", true)]
    [InlineData("reporting_lines", "ACTING", false)]
    [Trait("S157", "RED")]
    public async Task SameStartDay_WithoutAStartDayIndex_IsRefusedByTheOverlapRule(
        string table, string? relationship, bool firstIsOpen)
    {
        var row = await NewRowAsync(table, relationship);
        await InsertAsync(table, row, D(1, 1), firstIsOpen ? null : D(3, 1));

        var refusal = await TryInsertAsync(table, row, D(1, 1), D(5, 1));

        AssertRefused(refusal, "23P01", $"{table}_no_overlap");
    }

    // ═══ Criterion 12 ════════════════════════════════════════════════════════

    /// <summary>The 22 new rules exist, and applying <c>init.sql</c> a second time changes none of the constraints on
    /// the eleven tables. <b>Red conditions.</b> Without a rule, its name is
    /// missing from the actual list.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task TheTwentyTwoRules_Exist_AndASecondApplyKeepsThem()
    {
        var expected = new List<string>();
        foreach (var table in new[]
                 {
                     "employee_profiles", "user_agreement_codes", "user_organisations", "local_agreement_profiles",
                     "wage_type_mappings", "entitlement_configs", "role_config_overrides",
                     "employee_entitlement_eligibility", "employee_hr_facts", "reporting_lines",
                 })
        {
            expected.Add($"{table}:{table}_end_not_before_start:c");
            expected.Add($"{table}:{table}_no_overlap:x");
        }
        expected.Add("customary_days:customary_days_recurring_no_overlap:x");
        expected.Add("customary_days:customary_days_single_no_overlap:x");
        expected.Sort(StringComparer.Ordinal);
        const string NewRules = """
            SELECT conrelid::regclass::text || ':' || conname || ':' || contype::text FROM pg_constraint
            WHERE conname LIKE '%\_no\_overlap' OR conname LIKE '%\_end\_not\_before\_start'
            """;

        var actual = (await StringsAsync(_db.Cs, NewRules)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(expected, actual);

        var before = await ConstraintDefinitionsAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_db.Cs);
        Assert.Equal(before, await ConstraintDefinitionsAsync());
    }

    /// <summary>
    /// <c>init.sql</c> applies twice and the demo seed loads; the rows of the eleven tables are all there, so no rule
    /// skipped one in silence (rulings 60, 62 d).
    ///
    /// <para><b>How each number was found</b>, by reading the files, not from a run. <c>init.sql</c> once:
    /// <c>wage_type_mappings</c> 269 = the tuples of its 13 INSERTs (61+64+6+18+19+18+19+6+14+14+10+10+10), all
    /// distinct on key + start; <c>entitlement_configs</c> 50 and <c>role_config_overrides</c> 8 = the tuples of their
    /// one INSERT; <c>employee_hr_facts</c> 19 = the 19 users of its explicit list; <c>reporting_lines</c> 14 = 13 lines
    /// (12 PRIMARY + 1 ACTING) + the stand-in line of emp005; the other six tables have no seed row. The demo seed
    /// (<c>99-demo-seed.sql</c>, header: 6 organisations, 3350 users + demo_admin) adds
    /// <c>local_agreement_profiles</c> 36 = 6 x 3 agreements x 2 OK versions, <c>customary_days</c> 18 = 6 x 3,
    /// <c>employee_hr_facts</c> 3351.</para>
    ///
    /// <b>Red conditions (GUARD).</b> A rule that refuses a seeded row lowers a count, or the apply throws.
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task InitSqlTwice_AndTheDemoSeed_LoadEveryRow()
    {
        var cs = await CreateEmptyDatabaseAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(cs);
        Assert.Equal(
            "employee_profiles=0 user_agreement_codes=0 user_organisations=0 local_agreement_profiles=0 "
            + "wage_type_mappings=269 entitlement_configs=50 role_config_overrides=8 "
            + "employee_entitlement_eligibility=0 employee_hr_facts=19 customary_days=0 reporting_lines=14",
            await SeededCountsAsync(cs));

        var demo = await File.ReadAllTextAsync(Locate("99-demo-seed.sql"));
        await ExecuteScriptAsync(cs, demo);
        const string AfterDemo =
            "employee_profiles=0 user_agreement_codes=0 user_organisations=0 local_agreement_profiles=36 "
            + "wage_type_mappings=269 entitlement_configs=50 role_config_overrides=8 "
            + "employee_entitlement_eligibility=0 employee_hr_facts=3370 customary_days=18 reporting_lines=14";
        Assert.Equal(AfterDemo, await SeededCountsAsync(cs));

        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(cs);
        await ExecuteScriptAsync(cs, demo);
        Assert.Equal(AfterDemo, await SeededCountsAsync(cs));
    }

    // ═══ Rows ════════════════════════════════════════════════════════════════

    private static string NewKey() => "t157_" + Guid.NewGuid().ToString("N")[..12];

    private async Task<string> NewOrgAsync()
    {
        var org = NewKey();
        await ExecuteAsync(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
            VALUES (@o, @o, 'ORGANISATION', NULL, '/' || @o || '/', 'AC', 'OK24')
            """, ("o", org));
        return org;
    }

    /// <summary>A bare user: no dated row in any of the tables under test.</summary>
    private async Task<string> NewUserAsync()
    {
        var user = NewKey();
        await ExecuteAsync(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, primary_org_id, agreement_code, ok_version)
            VALUES (@u, @u, 'dev-only', @u, 'STY01', 'AC', 'OK24')
            """, ("u", user));
        return user;
    }

    /// <summary>The columns of one row of <paramref name="table"/> without its two date columns, for a key no other fact
    /// uses.</summary>
    private async Task<Dictionary<string, object>> NewRowAsync(string table, string? relationship = null) => table switch
    {
        "employee_profiles" => new()
        {
            ["employee_id"] = await NewUserAsync(), ["employment_category"] = "Standard",
        },
        "user_agreement_codes" => new()
        {
            ["assignment_id"] = Guid.Empty, ["user_id"] = await NewUserAsync(), ["agreement_code"] = "AC",
        },
        "user_organisations" => new()
        {
            ["assignment_id"] = Guid.Empty, ["user_id"] = await NewUserAsync(), ["org_id"] = "STY01",
        },
        "local_agreement_profiles" => new()
        {
            ["org_id"] = await NewOrgAsync(), ["agreement_code"] = "HK", ["ok_version"] = "OK24", ["created_by"] = "t157",
        },
        "wage_type_mappings" => new()
        {
            ["time_type"] = NewKey(), ["wage_type"] = "SLS_1", ["ok_version"] = "OK24", ["agreement_code"] = "AC",
            ["position"] = "",
        },
        "entitlement_configs" => new()
        {
            ["entitlement_type"] = NewKey(), ["agreement_code"] = "AC", ["ok_version"] = "OK24", ["annual_quota"] = 1m,
        },
        "role_config_overrides" => new()
        {
            ["employment_category"] = NewKey(), ["agreement_code"] = "AC", ["ok_version"] = "OK24",
            ["created_by"] = "t157", ["created_by_role"] = "SYSTEM_SEED",
        },
        "employee_entitlement_eligibility" => new()
        {
            ["employee_id"] = await NewUserAsync(), ["entitlement_type"] = "CHILD_SICK", ["eligible"] = true,
        },
        "employee_hr_facts" => new() { ["employee_id"] = await NewUserAsync(), ["status"] = "ACTIVE" },
        "reporting_lines" => new()
        {
            ["employee_id"] = await NewUserAsync(), ["manager_id"] = await NewUserAsync(), ["organisation_id"] = "STY01",
            ["relationship"] = relationship ?? "PRIMARY", ["created_by"] = "t157",
        },
        _ => throw new ArgumentOutOfRangeException(nameof(table), table, "not one of the dated tables"),
    };

    private async Task<Dictionary<string, object>> NewCustomAsync(bool yearly, string? agreementCode)
    {
        var row = new Dictionary<string, object>
        {
            ["org_id"] = await NewOrgAsync(), ["agreement_code"] = (object?)agreementCode ?? DBNull.Value,
            ["kind"] = "CLOSURE_DAY", ["part"] = "WHOLE_DAY", ["status"] = "ACTIVE", ["created_by"] = "t157",
        };
        if (yearly)
        {
            row["recurring_month"] = (short)5;
            row["recurring_day"] = (short)4;
        }
        else
        {
            row["single_date"] = D(5, 4);
        }
        return row;
    }

    /// <summary>A second value for one key column (or <c>status = VOIDED</c>).</summary>
    private async Task<object> OtherValueAsync(string column) => column switch
    {
        "employee_id" or "user_id" => await NewUserAsync(),
        "org_id" => await NewOrgAsync(),
        "agreement_code" => "PROSA",
        "ok_version" => "OK26",
        "position" => "Specialist",
        "time_type" or "employment_category" => NewKey(),
        "entitlement_type" => "CARE_DAY_T157",
        "relationship" => "ACTING",
        "status" => "VOIDED",
        "single_date" => D(5, 5),
        "recurring_month" => (short)6,
        "recurring_day" => (short)5,
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "not a key column"),
    };

    private async Task InsertAsync(string table, Dictionary<string, object> row, DateOnly from, DateOnly? to)
    {
        var (fromColumn, toColumn) = table == Customs ? ("valid_from", "valid_to") : ("effective_from", "effective_to");
        var columns = new Dictionary<string, object>(row) { [fromColumn] = from, [toColumn] = (object?)to ?? DBNull.Value };
        if (columns.ContainsKey("assignment_id"))
            columns["assignment_id"] = Guid.NewGuid();
        await ExecuteAsync(
            $"INSERT INTO {table} ({string.Join(", ", columns.Keys)}) VALUES ({string.Join(", ", columns.Keys.Select(c => "@" + c))})",
            columns.Select(c => (c.Key, c.Value)).ToArray());
    }

    private async Task<PostgresException?> TryInsertAsync(string table, Dictionary<string, object> row, DateOnly from, DateOnly? to)
    {
        try
        {
            await InsertAsync(table, row, from, to);
            return null;
        }
        catch (PostgresException ex)
        {
            return ex;
        }
    }

    private static void AssertRefused(PostgresException? refusal, string sqlState, string constraint)
    {
        Assert.True(refusal is not null,
            $"expected a database refusal ({sqlState}, {constraint}), but the row was stored");
        Assert.Equal((sqlState, constraint), (refusal!.SqlState, refusal.ConstraintName));
    }

    /// <summary>Rows of the fact's own key: the user, organisation or fresh text the row was built on.</summary>
    private async Task<long> CountForKeyAsync(string table, Dictionary<string, object> row)
    {
        var key = new[] { "employee_id", "user_id", "org_id", "time_type", "entitlement_type", "employment_category" }
            .First(row.ContainsKey);
        return await ScalarAsync(_db.Cs, $"SELECT COUNT(*) FROM {table} WHERE {key} = @k", ("k", row[key]));
    }

    // ═══ Database ════════════════════════════════════════════════════════════

    private Task<List<string>> ConstraintDefinitionsAsync() => StringsAsync(_db.Cs,
        """
        SELECT conrelid::regclass::text || ':' || conname || ':' || pg_get_constraintdef(oid) FROM pg_constraint
        WHERE conrelid::regclass::text IN ('employee_profiles', 'user_agreement_codes', 'user_organisations',
            'local_agreement_profiles', 'wage_type_mappings', 'entitlement_configs', 'role_config_overrides',
            'employee_entitlement_eligibility', 'employee_hr_facts', 'customary_days', 'reporting_lines')
        ORDER BY 1
        """);

    private static async Task<string> SeededCountsAsync(string cs)
    {
        var tables = new[]
        {
            "employee_profiles", "user_agreement_codes", "user_organisations", "local_agreement_profiles",
            "wage_type_mappings", "entitlement_configs", "role_config_overrides", "employee_entitlement_eligibility",
            "employee_hr_facts", "customary_days", "reporting_lines",
        };
        var counts = new List<string>();
        foreach (var table in tables)
            counts.Add($"{table}={await ScalarAsync(cs, $"SELECT COUNT(*) FROM {table}")}");
        return string.Join(' ', counts);
    }

    private async Task<string> CreateEmptyDatabaseAsync()
    {
        var name = NewKey();
        await ExecuteAsync($"CREATE DATABASE {name}");
        return new NpgsqlConnectionStringBuilder(_db.Cs) { Database = name }.ConnectionString;
    }

    private static string Locate(string file)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "docker", "postgres", file);
            if (File.Exists(candidate))
                return candidate;
        }
        throw new InvalidOperationException($"Could not locate docker/postgres/{file} above {AppContext.BaseDirectory}.");
    }

    private static async Task ExecuteScriptAsync(string cs, string script)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the script is the committed demo seed file.
        await using var cmd = new NpgsqlCommand(script, conn) { CommandTimeout = 300 };
#pragma warning restore CA2100
        await cmd.ExecuteNonQueryAsync();
    }

    private Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters) =>
        WithCommandAsync(_db.Cs, sql, parameters, async cmd => await cmd.ExecuteNonQueryAsync());

    private static Task<long> ScalarAsync(string cs, string sql, params (string Name, object Value)[] parameters) =>
        WithCommandAsync(cs, sql, parameters, async cmd => (long)(await cmd.ExecuteScalarAsync())!);

    private static Task<List<string>> StringsAsync(string cs, string sql) =>
        WithCommandAsync(cs, sql, [], async cmd =>
        {
            var values = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                values.Add(reader.GetString(0));
            return values;
        });

    private static async Task<T> WithCommandAsync<T>(
        string cs, string sql, (string Name, object Value)[] parameters, Func<NpgsqlCommand, Task<T>> run)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // every sql is built from this class's literals and table names; values are parameters.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return await run(cmd);
    }
}

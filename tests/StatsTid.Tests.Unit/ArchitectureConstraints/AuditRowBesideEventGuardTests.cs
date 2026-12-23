using System.Text;
using System.Text.RegularExpressions;

namespace StatsTid.Tests.Unit.ArchitectureConstraints;

/// <summary>
/// S154 / TASK-15406 (QUAL-315, REF C1) — every event that has an audit mapper gets its audit row in the code
/// that queues it.
///
/// <para>
/// <b>Plain language.</b> An "outbox event" is the durable record a change leaves behind; the audit page reads a
/// second table, <c>audit_projection</c>, which the write must fill in the same transaction. Nothing forces the two
/// together: a site that queues the event with the plain call (<c>EnqueueAsync</c>) compiles and works, and the
/// audit page stays silent about the change until a restart replays it. This guard reads the source of every file
/// under <c>src</c>, finds the queue calls and the registered mappers itself (it holds no list of known places),
/// and names file and line of each call that queues a mapped event without its row.
/// </para>
///
/// <para>
/// <b>What counts as an offence.</b> (1) A plain <c>EnqueueAsync</c> of an event that has a mapper. (2) An
/// <c>EnqueueAndReturnIdAsync</c> of a mapped event whose id is thrown away, or is never handed to an
/// <c>InsertAsync</c> for that event. (3) A queued event that has no mapper and is not named in
/// <see cref="UnauditedEvents"/>. (4) A queue call whose event the scan cannot name, unless it is a helper that
/// queues whatever it is given and writes the row for it itself. It also fails when an event
/// named as unaudited has gained a mapper, or an exemption no longer matches anything.
/// </para>
///
/// <para>
/// <b>Red conditions</b>: RED today, listing 14 places (eleven in <c>ReportingLineEndpoints.cs</c>, three in
/// <c>AdminEndpoints.cs</c>) as "... queues ReportingLineAssigned ... with EnqueueAsync, so no audit row is
/// written". After TASK-15406 it is green, and goes red again by MUTATION (in an isolated worktree):
/// M22 one of those places back to <c>EnqueueAsync</c>; M23 ask for the id and drop it
/// (<c>_ = await outbox.EnqueueAndReturnIdAsync(...)</c>); M36 a new plain queue call of a mapped event in
/// another file. The catalogue fact goes red by M37 (a mapped event's catalogue row removed).
/// </para>
/// </summary>
public class AuditRowBesideEventGuardTests
{
    /// <summary>Events that are queued on purpose without an audit row. A mapper on any of them fails the guard.</summary>
    private static readonly Dictionary<string, string> UnauditedEvents = new(StringComparer.Ordinal)
    {
        ["OvertimeCompensationApplied"] = "no audit row by design (ADR-018 D3 Pattern C)",
        ["PeriodCalculationCompleted"] = "rule-engine internals",
        ["SegmentManifestCreated"] = "period-calculation internals",
        ["EntitlementBalanceAdjusted"] = "balance projection",
        ["ReportingLineManagerDeactivated"] = "follows from a deactivation that is itself audited",
        ["FallbackTraversalWarning"] = "a warning that changes nothing",
        ["TimeEntryRegistered"] = "high-volume; visible through the hours projections",
        ["AbsenceRegistered"] = "high-volume; visible through the hours projections",
        ["WorkTimeRegistered"] = "high-volume; visible through the hours projections",
    };

    /// <summary>Files whose queue calls are not judged, by name, each with its reason.</summary>
    private static readonly Dictionary<string, string> ExemptFiles = new(StringComparer.Ordinal)
    {
        ["src/Infrastructure/StatsTid.Infrastructure/EmployeeProfileSeeder.cs"] = "start-up seeder, no actor",
        ["src/Infrastructure/StatsTid.Infrastructure/UserAgreementCodeBackfillSeeder.cs"] = "start-up seeder, no actor",
        ["src/Infrastructure/StatsTid.Infrastructure/UserOrganisationBackfillSeeder.cs"] = "start-up seeder, no actor",
        ["src/Infrastructure/StatsTid.Infrastructure/PostgresEventStore.cs"] =
            "the outbox itself: its plain call is implemented by the id-returning one",
    };

    /// <summary>Payroll's delivery queue to the pay system takes messages, not domain events.</summary>
    private const string PayrollProjectDir = "src/Integrations/StatsTid.Integrations.Payroll/";
    private const string PayrollDeliveryReceiver = "_deliveries";

    /// <summary>Mapped events with no catalogue row, by name, each with its reason.</summary>
    private static readonly Dictionary<string, string> UncataloguedEvents = new(StringComparer.Ordinal)
    {
        ["UserEnhederChanged"] = "no writer emits it any more; its mapper stays for replay",
    };

    /// <summary>Events that are never shown on the audit page and must be listed as such in the catalogue.</summary>
    private static readonly string[] NotShownEvents = { "ReportingLineManagerDeactivated", "FallbackTraversalWarning" };

    private const string CatalogRelativePath = "docs/operations/audit-projection-catalog.md";
    private const string NotAuditRelevantHeading = "## Explicitly NOT audit-relevant";

    [Fact]
    [Trait("S154", "RED")]
    public void EveryQueuedEventWithAnAuditMapper_HasItsAuditRow()
    {
        var sources = ReadSources(LocateRepoRoot());
        var mapped = FindMappedEvents(sources);
        var scan = Scan(sources, mapped);

        // A scan that finds nothing would pass while proving nothing.
        Assert.True(mapped.Count >= 80, $"Only {mapped.Count} registered audit mappers were found; the scan is broken.");
        Assert.True(scan.CallCount >= 80, $"Only {scan.CallCount} queue calls were found; the scan is broken.");

        var gainedMapper = UnauditedEvents.Keys.Where(mapped.Contains).ToList();
        Assert.True(gainedMapper.Count == 0,
            "Events exempt as unaudited now have an audit mapper; take them out of the exemption list: " +
            string.Join(", ", gainedMapper));

        var staleFiles = ExemptFiles.Keys.Where(f => !scan.ExemptFilesSeen.Contains(f)).ToList();
        Assert.True(staleFiles.Count == 0,
            "Exempt files that no longer hold a queue call (remove the exemption): " + string.Join(", ", staleFiles));
        Assert.True(scan.PayrollDeliveryCalls > 0, "The payroll delivery exemption matches no call; remove it.");

        Assert.True(scan.Offences.Count == 0,
            $"{scan.Offences.Count} queue call(s) leave the audit page without a row:{Environment.NewLine}" +
            string.Join(Environment.NewLine, scan.Offences.Select(o => "  - " + o)));
    }

    /// <summary>
    /// The guard's own detector, on text it has never seen: without it, a scanner that silently stops matching
    /// would look like a clean tree.
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public void TheScan_ReportsEachKindOfOffence_AndAcceptsTheCorrectShape()
    {
        const string sample = """
            class S
            {
                async Task M()
                {
                    // outbox.EnqueueAsync(conn, tx, "c", new Mapped()) in a comment is not a call
                    var good = new Mapped { A = "x, y", B = 1 };
                    var id = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"s-{x.Id}", good, ct);
                    await auditRepo.InsertAsync(conn, tx, good.EventId, id, good.EventType, row, ctx, ct);
                    await outbox.EnqueueAsync(conn, tx, $"s-{x.Id}", new Mapped { A = "1" }, ct);
                    var dropped = new Mapped();
                    _ = await outbox.EnqueueAndReturnIdAsync(conn, tx, "s", dropped, ct);
                    var unused = new Mapped();
                    var other = await outbox.EnqueueAndReturnIdAsync(conn, tx, "s", unused, ct);
                    await outbox.EnqueueAsync(conn, tx, "s", new Unmapped(), ct);
                    await outbox.EnqueueAsync(conn, tx, "s", whoKnows, ct);
                    await outbox.EnqueueAsync(conn, tx, "s", new FallbackTraversalWarning(), ct);
                    var viaHelper = new Mapped();
                    var hid = await outbox.EnqueueAndReturnIdAsync(conn, tx, "s", viaHelper, ct);
                    await WriteRowAsync(viaHelper, hid);
                }
                async Task WriteRowAsync(Mapped e, long i) { await auditRepo.InsertAsync(conn, tx, e, i, ct); }
                async Task Emit<TEvent>(TEvent any) { await outbox.EnqueueAsync(conn, tx, "s", any, ct); }
            }
            """;

        var scan = Scan(
            new[] { new SourceFile("src/X/S.cs", Mask(sample)) },
            new HashSet<string>(StringComparer.Ordinal) { "Mapped" });

        Assert.Equal(9, scan.CallCount);
        Assert.Equal(
            new[] { 9, 11, 13, 14, 15, 22 },
            scan.Offences.Select(o => int.Parse(Regex.Match(o, @":(\d+)").Groups[1].Value)).ToArray());
    }

    /// <summary>
    /// REF C-6, the direction the catalogue tests in <c>PhaseE</c> do not look: they start from the catalogue, so
    /// a mapper with no row is green there.
    ///
    /// <para><b>Red conditions</b>: GATE (needs the catalogue rows that merge with TASK-15406). Today it fails as
    /// "Audit mappers with no catalogue row: ReportingLineAssigned, ReportingLineBulkImported,
    /// ReportingLineSuperseded". Mutation M37: remove one mapped event's row from the catalogue.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GATE")]
    public void EveryAuditMapper_HasACatalogueRow_AndTheNotShownEventsAreListedAsSuch()
    {
        var root = LocateRepoRoot();
        var mapped = FindMappedEvents(ReadSources(root));
        var catalog = File.ReadAllText(Path.Combine(root, CatalogRelativePath));

        var rows = Regex.Matches(catalog, @"^\|\s*`(\w+)`\s*\|", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        Assert.True(rows.Count >= 80, $"Only {rows.Count} catalogue rows were parsed; the parser is broken.");

        var missing = mapped.Where(e => !rows.Contains(e) && !UncataloguedEvents.ContainsKey(e))
            .OrderBy(e => e, StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Audit mappers with no catalogue row: " + string.Join(", ", missing));

        var start = catalog.IndexOf(NotAuditRelevantHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"The catalogue has no '{NotAuditRelevantHeading}' section.");
        var end = catalog.IndexOf("\n## ", start + NotAuditRelevantHeading.Length, StringComparison.Ordinal);
        var section = end < 0 ? catalog[start..] : catalog[start..end];

        foreach (var name in NotShownEvents)
        {
            Assert.False(rows.Contains(name), $"{name} is not shown on the audit page, so it has no table row.");
            Assert.True(section.Contains($"`{name}`", StringComparison.Ordinal),
                $"{name} is missing from the catalogue's '{NotAuditRelevantHeading}' list.");
        }
    }

    // ── The scan ────────────────────────────────────────────────────────────────────────────────────

    /// <summary><paramref name="Code"/> is the file with comments and literal contents blanked, same length.</summary>
    private sealed record SourceFile(string Path, string Code);

    private sealed record ScanResult(
        List<string> Offences, int CallCount, HashSet<string> ExemptFilesSeen, int PayrollDeliveryCalls);

    private static readonly Regex QueueCall = new(
        @"(?<![\w@])(?<method>EnqueueAsync|EnqueueAndReturnIdAsync)\s*\(", RegexOptions.Compiled);

    private static IReadOnlyList<SourceFile> ReadSources(string root)
    {
        var src = Path.Combine(root, "src");
        return Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Select(f => (Full: f, Relative: Path.GetRelativePath(root, f).Replace('\\', '/')))
            .Where(f => !f.Relative.Contains("/bin/", StringComparison.Ordinal)
                        && !f.Relative.Contains("/obj/", StringComparison.Ordinal))
            .OrderBy(f => f.Relative, StringComparer.Ordinal)
            .Select(f => new SourceFile(f.Relative, Mask(File.ReadAllText(f.Full))))
            .ToList();
    }

    private static HashSet<string> FindMappedEvents(IEnumerable<SourceFile> sources)
    {
        var registration = new Regex(@"\bAdd\w*<\s*(?:\w+\.)*IAuditProjectionMapper<\s*(?:[\w]+\.)*(\w+)\s*>\s*,");
        return sources
            .SelectMany(s => registration.Matches(s.Code).Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static ScanResult Scan(IReadOnlyList<SourceFile> sources, HashSet<string> mapped)
    {
        var offences = new List<string>();
        var exemptSeen = new HashSet<string>(StringComparer.Ordinal);
        var calls = 0;
        var deliveries = 0;

        foreach (var file in sources)
        {
            var code = file.Code;
            foreach (Match call in QueueCall.Matches(code))
            {
                var before = code[..call.Index];
                // A declaration ("Task EnqueueAsync(", "Task<long> EnqueueAndReturnIdAsync(") is not a call.
                if (Regex.IsMatch(before, @"\bTask(<[\w?]+>)?\s+$"))
                    continue;

                if (ExemptFiles.ContainsKey(file.Path))
                {
                    exemptSeen.Add(file.Path);
                    continue;
                }

                var receiver = Regex.Match(before, @"([\w@]+)\s*\??\.\s*$").Groups[1].Value;
                if (receiver == PayrollDeliveryReceiver &&
                    file.Path.StartsWith(PayrollProjectDir, StringComparison.Ordinal))
                {
                    deliveries++;
                    continue;
                }

                calls++;
                var line = before.Count(c => c == '\n') + 1;
                var where = $"{file.Path}:{line}";
                var args = Arguments(code, call.Index + call.Length);
                var eventArgument = args.Count > 3 ? Regex.Replace(args[3], @"^\s*\w+\s*:(?!:)", "").Trim() : "";
                var eventName = EventTypeOf(eventArgument, before);

                // A helper that queues whatever its caller hands it (an event typed as the interface or as a type
                // parameter) cannot be named here; it is judged on the shape alone: it must keep the id and use it.
                // shortcut(pending): (accepted) a helper's callers are not checked per event type, and the scan reads text, not
                // types; upgrade when a helper takes events it cannot write rows for, or the text shape stops matching.
                if (eventName is "IDomainEvent" or "TEvent" or "DomainEventBase")
                {
                    var helperId = IdVariable(before);
                    if (call.Groups["method"].Value != "EnqueueAndReturnIdAsync" || helperId is null ||
                        !IsHandedToAnInsert(code, call.Index, helperId, null))
                        offences.Add($"{where} queues any event it is given and writes no audit row for it");
                    continue;
                }

                if (eventName is null)
                {
                    offences.Add($"{where} queues '{eventArgument}', and the guard cannot tell which event that is");
                    continue;
                }

                if (!mapped.Contains(eventName))
                {
                    if (!UnauditedEvents.ContainsKey(eventName))
                        offences.Add($"{where} queues {eventName}, which has no audit mapper and is not named as unaudited");
                    continue;
                }

                if (call.Groups["method"].Value == "EnqueueAsync")
                {
                    offences.Add($"{where} queues {eventName}, which has an audit mapper, with EnqueueAsync, " +
                                 "so no audit row is written");
                    continue;
                }

                var id = IdVariable(before);
                if (id is null)
                {
                    offences.Add($"{where} throws away the audit id of {eventName}");
                    continue;
                }

                var eventVariable = Regex.IsMatch(eventArgument, @"^@?\w+$") ? eventArgument : null;
                if (!IsHandedToAnInsert(code, call.Index, id, eventVariable))
                    offences.Add($"{where} keeps the audit id of {eventName} in '{id}' but writes no audit row with it");
            }
        }

        return new ScanResult(offences, calls, exemptSeen, deliveries);
    }

    /// <summary>The variable the awaited call's result goes into; null when it is thrown away.</summary>
    private static string? IdVariable(string before)
    {
        var id = Regex.Match(before, @"([\w@]+)\s*=\s*await\s+(?:[\w@]+\s*\??\.\s*)*$").Groups[1].Value;
        return id.Length == 0 || id == "_" ? null : id;
    }

    /// <summary>The event's type name: written inline, or assigned to the variable nearest above the call.</summary>
    private static string? EventTypeOf(string argument, string before)
    {
        var inline = Regex.Match(argument, @"^new\s+(?:\w+\.)*(\w+)\b");
        if (inline.Success)
            return inline.Groups[1].Value;

        if (!Regex.IsMatch(argument, @"^@?\w+$"))
            return null;

        var name = Regex.Escape(argument);
        var assigned = Regex.Matches(before, $@"(?<![\w@.]){name}\s*=\s*new\s+(?:\w+\.)*(\w+)\b").LastOrDefault();
        var declared = Regex.Matches(before, $@"\b(?:\w+\.)*([A-Z]\w*)\s+{name}\s*(?==|[,)])").LastOrDefault();

        if (assigned is not null && (declared is null || assigned.Index >= declared.Index))
            return assigned.Groups[1].Value;
        return declared?.Groups[1].Value;
    }

    /// <summary>
    /// Is there, further down the same block, a call that receives the id (and, when the event is a variable, that
    /// event) and writes the row: an <c>InsertAsync</c>, or a method of the same file whose body calls one?
    /// </summary>
    private static bool IsHandedToAnInsert(string code, int callIndex, string id, string? eventVariable)
    {
        var depth = 0;
        var end = callIndex;
        for (; end < code.Length; end++)
        {
            if (code[end] == '{') depth++;
            else if (code[end] == '}' && --depth < 0) break;
        }

        var rest = code[callIndex..end];
        foreach (Match insert in Regex.Matches(rest, @"(?<![\w@])(\w+)\s*(?:<[\w, ]+>)?\s*\("))
        {
            var name = insert.Groups[1].Value;
            if (!Regex.IsMatch(name, @"^Insert\w*Async$") && !WritesTheRow(code, name))
                continue;

            var args = Arguments(rest, insert.Index + insert.Length);
            bool Uses(string value) => args.Any(a => Regex.IsMatch(a, $@"(?<![\w@]){Regex.Escape(value)}(?!\w)"));
            if (Uses(id) && (eventVariable is null || Uses(eventVariable)))
                return true;
        }

        return false;
    }

    /// <summary>Does this file declare a method or local function of that name whose body inserts the row?</summary>
    private static bool WritesTheRow(string code, string name)
    {
        var declaration = Regex.Match(code, $@"\bTask\s+{Regex.Escape(name)}\s*(?:<[\w, ]+>)?\s*\(");
        if (!declaration.Success)
            return false;

        var open = code.IndexOf('{', declaration.Index);
        var depth = 0;
        var i = open;
        for (; i >= 0 && i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) break;
        }

        return open >= 0 && Regex.IsMatch(code[open..i], @"\bInsertAsync\s*\(");
    }

    /// <summary>The top-level arguments of the call whose opening parenthesis ends just before <paramref name="from"/>.</summary>
    private static List<string> Arguments(string code, int from)
    {
        var args = new List<string>();
        var current = new StringBuilder();
        var depth = 0;
        for (var i = from; i < code.Length; i++)
        {
            var c = code[i];
            if (c is '(' or '{' or '[') depth++;
            else if (c is ')' or '}' or ']')
            {
                if (depth == 0) break;
                depth--;
            }

            if (c == ',' && depth == 0)
            {
                args.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        args.Add(current.ToString());
        return args.Select(a => a.Trim()).ToList();
    }

    /// <summary>
    /// Blanks comments and the contents of string and character literals (interpolation holes included), keeping
    /// every line break, so brackets and line numbers can be counted on what is left.
    /// </summary>
    private static string Mask(string source)
    {
        var literal = new Regex(
            "//[^\n]*" +
            @"|/\*.*?\*/" +
            "|\\$*(\"{3,}).*?\\1" +
            "|(?:\\$@|@\\$|@)\"(?:\"\"|[^\"])*\"" +
            "|\\$\"(?:\\\\.|\\{\\{|\\{(?:[^{}\"]|\"(?:\\\\.|[^\"\\\\])*\"|\\{[^{}]*\\})*\\}|[^\"\\\\{])*\"" +
            "|\"(?:\\\\.|[^\"\\\\\n])*\"" +
            "|'(?:\\\\.[^'\n]*|[^'\\\\\n])'",
            RegexOptions.Singleline);
        return literal.Replace(source, m =>
        {
            var comment = m.Value.StartsWith('/');
            var masked = Regex.Replace(m.Value, "[^\r\n]", " ");
            return comment ? masked : "\"" + masked[1..^1] + "\"";
        });
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (dir.GetFiles("*.sln").Length > 0)
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate the repository root (a directory with *.sln) above {AppContext.BaseDirectory}");
    }
}

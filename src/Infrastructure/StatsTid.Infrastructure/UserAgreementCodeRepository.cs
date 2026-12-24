using Npgsql;
using StatsTid.Infrastructure.Temporal;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Infrastructure;

/// <summary>
/// S34 / TASK-3402 — Phase 4e versioned-history store for the per-user agreement-code
/// assignment (ADR-023 D2 option (b)). Mirrors the S29 <see cref="WageTypeMappingRepository"/>
/// / S33 <see cref="EmployeeProfileRepository"/> bitemporal shape: each row carries
/// <c>effective_from</c> + <c>effective_to</c> under end-exclusive <c>[from, to)</c>
/// semantics (ADR-018 D9) and a monotonic <c>version</c> column for ADR-019 admin-strict
/// If-Match optimistic concurrency. The partial-unique-index
/// <c>idx_user_agreement_codes_live</c> enforces "at most one live (open) row per user".
///
/// <para>
/// <b>S141 / TASK-14102 — future-dating (ADR-040 Increment 4).</b> A change can now be dated ahead
/// on this timeline too. Two things in this file moved with it, both for the same underlying reason
/// — the open row stops being the row covering today: <see cref="GetCurrentAsync"/> is now an
/// as-of-today read (it feeds the LOGIN TOKEN, so leaving it would have minted JWTs carrying a
/// not-yet-effective agreement), and the future-dating refusal in the writer is gone.
/// <see cref="GetAsOfTodayWithScheduledAsync"/> is new: it returns today's code alongside the next
/// scheduled one, so a screen can say a change is coming (refinement B0). The dead
/// <c>GetCurrentWithVersionAsync</c> was DELETED rather than converted — it handed out
/// <c>user_agreement_codes.version</c>, which is not this aggregate's client token, so keeping a
/// dated version of it would have preserved a trap rather than a capability.
/// </para>
///
/// <para>
/// <b>Canonical-write contract.</b> All writes to <c>user_agreement_codes</c> MUST flow
/// through this repository. <c>users.agreement_code</c> is a denormalized cache for
/// today-only consumers (JWT mint via <see cref="GetCurrentAsync"/>, current-row reads by
/// Skema/Overtime/Compliance endpoints) meaning "the agreement as of TODAY". <b>Since S138 /
/// TASK-13801 the cache write happens INSIDE <see cref="SupersedeAndCreateAsync"/></b>, sourced
/// from the row covering today (never from the request) and bumping <c>users.version</c> — the
/// ONE client concurrency token of the agreement-code aggregate; the calling endpoint no longer
/// writes the cache itself (pre-S138 it did, in the same tx — TASK-3407). Past-period readers
/// MUST route through <see cref="GetByUserIdAtAsync"/> — never read <c>users.agreement_code</c>
/// for replay-sensitive paths (payroll export effective-date lookup, PCS planner snapshot
/// resolution). Enforced by D-tests asserting cache-canonical agreement after PUT (TASK-3414).
/// </para>
///
/// <para>
/// <b>Step 0b BLOCKER 1 absorption — no SoftDelete method.</b> Soft-delete is
/// semantically meaningless for <c>agreement_code</c>: every user must have an
/// agreement at all times; admins change it, never NULL it. The bitemporal
/// <c>effective_to</c> column stays in the schema (TASK-3401) for the Case C
/// predecessor-close path of <see cref="SupersedeAndCreateAsync"/>; the public
/// repository surface does not expose a soft-delete method.
/// </para>
///
/// <para>
/// <b>Atomic-outbox contract (ADR-018 D5).</b> <see cref="SupersedeAndCreateAsync"/> is
/// a <c>(conn, tx)</c> overload — the endpoint owns the transaction, threading audit +
/// outbox writes into the same atomic unit. Read methods are self-managed.
/// </para>
/// </summary>
public sealed class UserAgreementCodeRepository
{
    private readonly DbConnectionFactory _dbFactory;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// S139 / TASK-13907 — server-"today" seam. <paramref name="timeProvider"/> is OPTIONAL and
    /// defaults to <see cref="TimeProvider.System"/>, so PRODUCTION BEHAVIOUR IS UNCHANGED and the
    /// existing direct test constructions keep compiling. DI fills it from the <c>TimeProvider</c>
    /// singleton registered in <c>Program.cs</c>; a date-sensitive test host may register a FIXED
    /// provider instead, so the dated write path below observes the same "today" the suite fixes.
    /// S142 / TASK-14202: the instant this provider yields is UTC, but the DAY derived from it is
    /// the Europe/Copenhagen calendar day — see <see cref="Today"/> for why.
    /// </summary>
    public UserAgreementCodeRepository(DbConnectionFactory dbFactory, TimeProvider? timeProvider = null)
    {
        _dbFactory = dbFactory;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    // ------------------------------------------------------------------
    // Reads — self-managed connections. Live + as-of + with-version flavors.
    // ------------------------------------------------------------------

    /// <summary>
    /// S34 / TASK-3402 — dated lookup of the agreement code in effect for
    /// <paramref name="userId"/> on <paramref name="asOfDate"/>. Returns the
    /// <c>agreement_code</c> of the row whose history window
    /// <c>[effective_from, effective_to)</c> contains <paramref name="asOfDate"/>, or
    /// <c>null</c> if no row covers that date for the user.
    ///
    /// <para>
    /// <b>End-exclusive predicate</b> per ADR-018 D9: a row with
    /// <c>effective_to = '2026-06-01'</c> covers <c>2026-05-31</c> but NOT
    /// <c>2026-06-01</c> — boundary days belong to the successor. Live rows
    /// (<c>effective_to IS NULL</c>) cover every day from <c>effective_from</c> forward.
    /// </para>
    ///
    /// <para>
    /// <b>This is the canonical past-period source.</b> Payroll export effective-date
    /// lookup (ADR-018 D14 export-time pattern) and PCS planner snapshot resolution
    /// MUST route through this method — never read <c>users.agreement_code</c> for
    /// replay-sensitive paths.
    /// </para>
    /// </summary>
    public async Task<string?> GetByUserIdAtAsync(
        string userId, DateOnly asOfDate, CancellationToken ct = default)
    {
        await using var conn = _dbFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT agreement_code
            FROM user_agreement_codes
            WHERE user_id = @userId
              AND effective_from <= @asOfDate
              AND (effective_to IS NULL OR effective_to > @asOfDate)
            -- S141 Step-5a BLOCKER (external lens) — DETERMINISTIC SINGLE ROW.
            -- The retired `effective_to IS NULL` predicate could not match twice: the partial
            -- unique index `WHERE effective_to IS NULL` forbade it at the database level. This
            -- predicate has NO such backing — non-overlap of DATED rows is only a writer-side
            -- invariant, and the history index is on (user_id, effective_from), which permits
            -- overlap. Without this ORDER BY ... LIMIT 1 an overlapping pair makes the row
            -- returned arbitrary, and `ExecuteScalar` would silently take whichever the planner
            -- happened to emit first. The most important consumer of this read is the LOGIN
            -- TOKEN, so "arbitrary" would mean a JWT carrying an agreement code chosen by the
            -- query planner. Latest start wins, which is the same tie-break the sibling profile
            -- read, EmploymentProfileResolver.GetByEmployeeIdAtAsync's profile SELECT, uses
            -- since S148 (QUAL-263).
            ORDER BY effective_from DESC
            LIMIT 1
            """, conn);
        cmd.Parameters.AddWithValue("userId", userId);
        cmd.Parameters.AddWithValue("asOfDate", asOfDate);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null or DBNull ? null : (string)result;
    }

    /// <summary>
    /// S34 / TASK-3402 — convenience read of the agreement code in force for
    /// <paramref name="userId"/> TODAY. Returns <c>null</c> when no row covers today.
    ///
    /// <para>
    /// <b>S141 / TASK-14102 (B1) — this used to read "the row with no end date" and call it
    /// current.</b> That was correct only because every write dated after today was refused, which
    /// made the open row and today's row the same row by accident. With Increment 4 a scheduled
    /// change can exist, and the open row is then the one that has NOT started — so this read, whose
    /// single most important consumer is the login token, would have minted JWTs carrying an
    /// agreement code that is not yet in force. That is a domain-correctness AND a security defect
    /// (the token's <c>agreement_code</c> is an authorization-adjacent claim), and it is the precise
    /// reason the retired future-dating guard existed. The predicate is now the end-exclusive
    /// as-of-today one, so the question is asked rather than inferred.
    /// </para>
    ///
    /// <para>
    /// Equivalent to <see cref="GetByUserIdAtAsync"/> with <c>asOfDate = today</c>, and now
    /// literally so — it uses the same predicate and therefore the same
    /// <c>(user_id, effective_from)</c> index rather than the live partial index the old form hit.
    /// The plan is marginally wider; login is rare relative to general traffic, which is the same
    /// budget argument that justified adding this SELECT to the login path in the first place.
    /// "Today" is the writers' day off the injected <see cref="TimeProvider"/> — the same day the
    /// cache and the writers use, so a change scheduled for the 1st becomes visible to login at the
    /// same midnight the row itself takes effect at. Since S142 / TASK-14202 that midnight is
    /// COPENHAGEN midnight (see <see cref="Today"/>), which is also the midnight the admin endpoints
    /// stamp their <c>effective_from</c> values at — the two must agree or this read returns null for
    /// a row that was written moments ago.
    /// </para>
    ///
    /// <para>
    /// Consumed by JWT mint (TASK-3406 sign-in path) and by live-only endpoint reads
    /// (Skema/Overtime/Compliance "today's" agreement). NOT for replay-sensitive paths — "today" is
    /// a live read; those go through <see cref="GetByUserIdAtAsync"/> with their own date.
    /// </para>
    /// </summary>
    public async Task<string?> GetCurrentAsync(
        string userId, CancellationToken ct = default)
        => await GetByUserIdAtAsync(userId, Today(), ct);

    /// <summary>
    /// S141 / TASK-14102 (refinement B0, owner requirement 2026-09-11) — today's agreement code PLUS
    /// the next code change already SCHEDULED after today, in one statement.
    ///
    /// <para>
    /// <b>Why the agreement side needs this too.</b> The edit drawer writes the agreement code on
    /// every save, dated, exactly like the profile fields — so a scheduled agreement change is a
    /// second dated field on the same screen, and a visibility requirement that covered only the
    /// profile fields would leave the same defect one field over: HR sees a code, does not know
    /// another is coming, re-sends what they see, and pulls a not-yet-effective agreement into force
    /// early. Returning it in the payload means no screen has to discover it, and no screen can
    /// forget to.
    /// </para>
    ///
    /// <para>
    /// Returns <c>null</c> when no row covers today (the HRP-015 "cannot register" hole — an employee
    /// with no agreement in force today); <see cref="ScheduledAgreementCodeChange"/> is <c>null</c>
    /// when nothing is scheduled, which is every employee until the date picker ships. The token a
    /// client holds for this aggregate is <c>users.version</c> and is stamped by the users GET, so
    /// this read deliberately returns no version of its own.
    /// </para>
    /// </summary>
    public async Task<AgreementCodeAsOfTodayHit?> GetAsOfTodayWithScheduledAsync(
        string userId, CancellationToken ct = default)
    {
        var today = Today();
        await using var conn = _dbFactory.Create();
        await conn.OpenAsync(ct);
        // The scheduled row rides in a LATERAL on the same statement so the pair can never describe
        // two different moments. A ZERO-WIDTH row [f, f) is excluded: it covers no day and is a
        // retirement trace, not a scheduled change (the same rule the profile side applies).
        // The rule is stated once, with its reasoning, in EmploymentTimelineSql.ScheduledRowPredicate
        // (S141 / TASK-14116); the predicate below is character-identical and is spelled out here
        // because this statement also SELECTS the scheduled row's values.
        await using var cmd = new NpgsqlCommand(
            """
            SELECT
                uac.agreement_code,
                nxt.effective_from   AS scheduled_from,
                nxt.effective_to     AS scheduled_to,
                nxt.agreement_code   AS scheduled_code
            FROM user_agreement_codes uac
            LEFT JOIN LATERAL (
                SELECT s.effective_from, s.effective_to, s.agreement_code
                FROM user_agreement_codes s
                WHERE s.user_id = uac.user_id
                  AND s.effective_from > @today
                  AND (s.effective_to IS NULL OR s.effective_to > s.effective_from)
                ORDER BY s.effective_from
                LIMIT 1
            ) nxt ON TRUE
            WHERE uac.user_id = @userId
              AND uac.effective_from <= @today
              AND (uac.effective_to IS NULL OR uac.effective_to > @today)
            ORDER BY uac.effective_from DESC
            LIMIT 1
            """, conn);
        cmd.Parameters.AddWithValue("userId", userId);
        cmd.Parameters.AddWithValue("today", today);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        ScheduledAgreementCodeChange? scheduled = null;
        if (!reader.IsDBNull(1))
        {
            scheduled = new ScheduledAgreementCodeChange(
                EffectiveFrom: reader.GetFieldValue<DateOnly>(1),
                EffectiveTo: reader.IsDBNull(2) ? null : reader.GetFieldValue<DateOnly>(2),
                AgreementCode: reader.GetString(3));
        }
        return new AgreementCodeAsOfTodayHit(reader.GetString(0), scheduled);
    }

    /// <summary>
    /// S144 / TASK-14403 (QUAL-150 groundwork) — every <c>effective_from</c> of
    /// <paramref name="employeeId"/>'s <c>user_agreement_codes</c> rows strictly after
    /// <paramref name="afterExclusive"/> and on or before <paramref name="toInclusive"/>, distinct,
    /// ascending. It is the payroll planner's <c>AgreementCodeChange</c> segment-boundary feed: a
    /// boundary date is the FIRST day of the NEW segment, which is exactly a row's
    /// <c>effective_from</c>. The sibling of
    /// <see cref="EmployeeProfileRepository.GetEffectiveFromDatesAsync"/> — same predicate, same
    /// fencepost, same reason. (<c>user_id</c> IS the employee id; the table just names it that.)
    ///
    /// <para>
    /// <b>Why this read exists (plain language).</b> Before S144 the calculation never asked "did
    /// this employee's agreement change during the month?", so a mid-month change from, say, HK to
    /// AC was paid as one month under one agreement — wrong lines for half the month, silently.
    /// Feeding these dates to the planner makes the change a boundary; under today's live rule set
    /// the planner then REFUSES the month (it goes to the manual path) instead of paying it wrong.
    /// </para>
    ///
    /// <para>
    /// <b>Range semantics (the recurring fencepost hazard):</b> <paramref name="afterExclusive"/>
    /// is EXCLUDED — the planner passes the period start because a row taking effect ON the period
    /// start creates no INTERIOR boundary (the segment already starts there);
    /// <paramref name="toInclusive"/> is INCLUDED.
    /// </para>
    ///
    /// <para>
    /// <b>Deliberately NO <c>effective_to</c> filter and NO other exclusion</b> (not even the
    /// zero-width-row exclusion <see cref="GetAsOfTodayWithScheduledAsync"/> applies). The live
    /// row's <c>effective_from</c> is a change date exactly like a closed predecessor's; and this
    /// table has no soft-delete column — a "deletion" is a zero-width close, after which no row
    /// covers the date — so a closed row's start date is STILL a date on which the agreement
    /// changed. The asymmetry decides it: over-detecting a boundary makes the planner refuse or
    /// split (safe — at worst the month goes to manual handling); under-detecting one pays the
    /// month under the wrong agreement, which is the defect this read exists to close.
    /// </para>
    ///
    /// <para>
    /// <b>Self-managed connection, LIVE + HISTORY rows, read-only, outside locks</b> — planning is
    /// a pure read that never rides a write transaction. <c>idx_user_agreement_codes_history</c>
    /// already allows at most one row per <c>(user_id, effective_from)</c>; the <c>DISTINCT</c>
    /// states the contract rather than leaning on the index.
    /// </para>
    /// </summary>
    public async Task<IReadOnlyList<DateOnly>> GetEffectiveFromDatesAsync(
        string employeeId, DateOnly afterExclusive, DateOnly toInclusive,
        CancellationToken ct = default)
    {
        const string sql =
            """
            SELECT DISTINCT effective_from
            FROM user_agreement_codes
            WHERE user_id = @userId
              AND effective_from > @afterExclusive
              AND effective_from <= @toInclusive
            ORDER BY effective_from
            """;
        await using var conn = _dbFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("userId", employeeId);
        cmd.Parameters.AddWithValue("afterExclusive", afterExclusive);
        cmd.Parameters.AddWithValue("toInclusive", toInclusive);
        var dates = new List<DateOnly>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            dates.Add(reader.GetFieldValue<DateOnly>(0));
        return dates;
    }

    /// <summary>
    /// The writers' "today": the Europe/Copenhagen calendar day off the injected clock
    /// (QUAL-157 / S139 seam for the SOURCE; S142 / TASK-14202, census row 52, for the DAY).
    ///
    /// <para>
    /// <b>What changed and why (plain language).</b> This used to read
    /// <c>DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime)</c> — the UTC calendar day.
    /// Denmark is one hour ahead of UTC in winter and two in summer, so from Danish midnight until
    /// UTC midnight the UTC day is still YESTERDAY in Copenhagen. Every one of this helper's three
    /// consumers is a BUSINESS date and every one was therefore wrong in that nightly window:
    /// <see cref="GetCurrentAsync"/> (which the login token's agreement code is minted from),
    /// <see cref="GetAsOfTodayWithScheduledAsync"/> (today's code plus the next scheduled one), and
    /// <see cref="SupersedeAndCreateAsync"/>, which passes it BOTH to the pure temporal router and
    /// to <c>RefreshAgreementCodeCacheAsync</c> — the query that decides which row's code is written
    /// into the denormalised <c>users.agreement_code</c>.
    /// </para>
    ///
    /// <para>
    /// <b>Why it ships in the same commit as the admin endpoints (AdminEndpoints.cs:960, 1647,
    /// 2612).</b> Those endpoints STAMP <c>user_agreement_codes.effective_from</c>; this helper asks
    /// which row covers "today". Stamping and asking must use one calendar. Split across two
    /// commits, a user created at 23:30Z would get a row starting on the Copenhagen day while this
    /// helper still asked for the UTC day: no row would cover today, the cache refresh's COALESCE
    /// would quietly keep the value the users INSERT wrote, and <see cref="GetCurrentAsync"/> would
    /// return null so login fell through <c>AuthEndpoints</c>' defensive
    /// <c>canonicalAgreementCode ?? dbUser.AgreementCode</c> branch — logging a warning about an
    /// "inconsistent state" that would resolve itself at UTC midnight. That is a defect that hides,
    /// which is worse than one that fails, and it is the reason the slice is by domain not by layer.
    /// </para>
    ///
    /// <para>
    /// INSTANTS in this file are untouched: <c>created_at</c> / <c>updated_at</c> stay <c>NOW()</c>
    /// on the database's UTC clock and the outbox keeps its UTC ordering (ADR-018). Re-basing an
    /// instant on a local calendar would corrupt replay, which is an inviolable invariant.
    /// </para>
    /// </summary>
    private DateOnly Today() => CopenhagenBusinessDate.Today(_timeProvider);

    // ------------------------------------------------------------------
    // Writes — atomic-outbox (conn, tx) overload only (ADR-018 D5).
    // ADR-020 D2 3-case routing under SELECT ... FOR UPDATE.
    // ------------------------------------------------------------------

    /// <summary>
    /// S34 / TASK-3402, generalized by S138 / TASK-13801 (ADR-040 D8 as amended 2026-09-02) — the
    /// canonical dated write for a user's agreement-code assignment: records a change AT ANY
    /// PAST-OR-TODAY DATE, splitting the row that covers that date. Routing is the pure
    /// <see cref="TemporalWriteRouter"/> (case table A / B' / C' / E / G / T; DB-free matrix tests)
    /// applied to the LOCK-HELD snapshot of the whole timeline (ADR-020 D2: the decision is made on
    /// the locked rows, never on a pre-lock read). The sibling
    /// <see cref="EmployeeProfileRepository.SupersedeAndCreateAsync"/> carries the shared
    /// plain-language contract; what differs here is the TOKEN and the CACHE.
    ///
    /// <para>
    /// <b>One concurrency token per aggregate — for agreement codes it is <c>users.version</c>.</b>
    /// The client never sees <c>user_agreement_codes.version</c> (no GET stamps it as an ETag);
    /// what the admin holds is the users ETag, which the users PUT already validates before calling
    /// this method. So EVERY timeline write here — including a history-only correction that leaves
    /// the code as of today unchanged — bumps <c>users.version</c> atomically with the agreement-row
    /// write (see the cache rule below), and the endpoint stamps
    /// <see cref="SaveUserAgreementCodeResult.UsersVersionAfter"/> as the new ETag and writes the
    /// <c>users_audit</c> row for that transition. Two admins backdating against the same users
    /// ETag serialize and the second gets a 412. The agreement rows' own <c>version</c> column keeps
    /// its repository-internal per-row semantics (a content edit bumps the edited row; a successor
    /// inherits <c>predecessor + 1</c>) because <c>user_agreement_codes_audit.version_before/after</c>
    /// narrate that row version — its existing contract. <paramref name="expectedVersion"/> keeps
    /// its pre-S138 defence-in-depth meaning: the OPEN row's version the caller observed under its
    /// own lock (the users PUT passes the FOR-UPDATE'd predecessor version); a mismatch is still 412.
    /// </para>
    ///
    /// <para>
    /// <b>Cache rule.</b> <c>users.agreement_code</c> means "the agreement as of TODAY" (it feeds
    /// the login token and ~200 live-only reads). After the row write this method re-reads the row
    /// covering today and writes <c>UPDATE users SET agreement_code = &lt;that code&gt;, version =
    /// version + 1</c> — never the REQUEST value, so a historical-only correction leaves the cached
    /// code untouched by construction while still moving the token. For a today-covering write the
    /// effect is byte-identical to the pre-S138 endpoint cache write (the new code as of today).
    /// Not gated on <c>is_active</c> — HR corrects departed employees' history. The repository does
    /// not know the actor, so it returns the users version pair + old/new cached value for the
    /// endpoint's <c>users_audit</c> row.
    /// </para>
    ///
    /// <para>
    /// <b>Same-values no-op (the S23 shape).</b> A request whose code equals the COVERING row's is
    /// a no-op decided inside the lock after the If-Match check: no row, no version bump (neither
    /// table), <see cref="SaveUserAgreementCodeResult.IsNoOp"/> set. A backdated code equal to
    /// TODAY's code still writes (it changes history) — the pre-S138 endpoint predicate "equal to
    /// the live code ⇒ skip" is exactly the silent no-op this closes (S138 Reviewer discovery 8).
    /// </para>
    ///
    /// <para>
    /// <b>Locking, futures, the employment floor, T.</b> As for the profile writer: one
    /// <c>SELECT … FOR UPDATE</c> over the whole timeline, open row first
    /// (<see cref="LockTimelineAsync"/>), so writers serialize on the open row and gap-inserters on
    /// the history rows; the caller-supplied <c>req.EmploymentStartDate</c> floors the date
    /// (date-free refusal); case T re-creates an open row at the repository level. The unique
    /// indexes stay the collision backstop — every INSERT path re-throws 23505 as
    /// <see cref="ConcurrentSeedConflictException"/> (the S35 catch, generalized from Case A).
    /// <b>S141 / TASK-14102: <c>from &gt; today</c> is no longer refused</b> (ADR-040 Increment 4) —
    /// it routes through C' like any other split. Two consequences follow from the split rule and are
    /// worth stating here rather than leaving a caller to discover: a TODAY-dated write made while a
    /// change is already scheduled produces a CLOSED row <c>[today, scheduledFrom)</c>, so the edit
    /// expires on that date; and <c>users.agreement_code</c> (the cache below) keeps following the
    /// row covering TODAY, so a future-dated write leaves the cache and the login token alone until
    /// the date arrives — which is correct, and is also why something must eventually refresh the
    /// cache when that date passes (refinement B2, a different task).
    /// </para>
    ///
    /// <para>
    /// <b>Atomic-outbox contract (ADR-018 D5).</b> Caller owns the transaction (ReadCommitted or
    /// stricter); this method writes <c>user_agreement_codes</c> and <c>users</c>. The endpoint
    /// emits audit + outbox rows in the same tx from the result
    /// (<see cref="SaveUserAgreementCodeResult.Outcome"/> / <see cref="SaveUserAgreementCodeResult.Kind"/>,
    /// the covering pre-image, the new interval, the users version pair).
    /// </para>
    /// </summary>
    /// <exception cref="TemporalWriteRejectedException">
    /// <see cref="TemporalWriteRejection.PrecedesEmploymentStart"/> when the
    /// caller supplied <c>req.EmploymentStartDate</c> and the date precedes it. Raised before any
    /// lock; the endpoint maps to a date-free 422.
    /// <see cref="TemporalWriteRejection.FutureDated"/> is no longer raised (S141 / B3).
    /// </exception>
    /// <exception cref="OptimisticConcurrencyException">
    /// <paramref name="expectedVersion"/> non-null and (a) no open row exists
    /// (<c>ActualVersion = null</c>) or (b) the open row's <c>version</c> differs. Endpoint maps to 412.
    /// </exception>
    /// <exception cref="ConcurrentSeedConflictException">
    /// An INSERT lost a race on <c>idx_user_agreement_codes_live</c> / <c>idx_user_agreement_codes_history</c>
    /// (unique-violation 23505). The transaction is aborted; refresh and retry. Endpoint maps to 409.
    /// </exception>
    public async Task<SaveUserAgreementCodeResult> SupersedeAndCreateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        UserAgreementCodeSupersedeRequest req, long? expectedVersion,
        CancellationToken ct = default)
    {
        // "Today" is the Europe/Copenhagen calendar day, read via the injected TimeProvider — the
        // same day the admin endpoints stamp their effective_from values on (S139 / TASK-13907 moved
        // the SOURCE of that clock onto the DI seam; S142 / TASK-14202 moved the DAY it yields off
        // the UTC calendar — see Today()). It is used TWICE below and the two uses must agree: the
        // pure router's routing decision (step 5) and the cache refresh that picks the row feeding
        // `users.agreement_code` and the login token (step 6). The router below stays PURE:
        // `today` is passed IN (PAT-025).
        var today = Today();

        // 0. Pure refusals BEFORE any lock — nothing to roll back, nothing to contend on.
        //
        //    S141 / TASK-14102 (B3) — the FUTURE-DATING refusal that stood here is GONE (ADR-040
        //    Increment 4): "she moves to the AC agreement on 1 November" is now a legal write, and it
        //    routes through the router's existing C' split with no new case. The employment-start
        //    FLOOR stays; there is deliberately no ceiling (see
        //    TemporalWriteRouter.PrecedesEmploymentStart).
        if (TemporalWriteRouter.PrecedesEmploymentStart(req.EffectiveFrom, req.EmploymentStartDate))
            throw new TemporalWriteRejectedException(TemporalWriteRejection.PrecedesEmploymentStart, "agreement-code");

        // 1. Lock the whole timeline (open row first).
        var timeline = await LockTimelineAsync(conn, tx, req.UserId, ct);
        var live = timeline.FirstOrDefault(r => r.EffectiveTo is null);

        // 2. Repository-internal If-Match on the open row (defence in depth — the CLIENT token is
        //    users.version, validated by the endpoint before it calls us).
        if (expectedVersion is not null)
        {
            if (live is null)
            {
                throw new OptimisticConcurrencyException(
                    $"No live agreement-code assignment exists for user_id='{req.UserId}', " +
                    $"but caller sent If-Match: \"{expectedVersion.Value}\"; refresh and retry.",
                    expectedVersion: expectedVersion,
                    actualVersion: null);
            }
            if (live.Version != expectedVersion.Value)
            {
                throw new OptimisticConcurrencyException(
                    $"User agreement-code assignment version is {live.Version}, but caller sent " +
                    $"If-Match: \"{expectedVersion.Value}\"; refresh and retry.",
                    expectedVersion: expectedVersion,
                    actualVersion: live.Version);
            }
        }

        // 3. Route on the locked snapshot (pure); match the anchor back by start date.
        //    S141: the router no longer has a future-dating branch, so there is no post-route
        //    re-check here either — the second of B3's two sites in this file.
        var (decision, anchor) = Route(timeline, req.EffectiveFrom, today);

        // 4. Same-values no-op — against the COVERING row, inside the lock, after If-Match.
        if (anchor is not null && ChangesNothing(decision, anchor, req.AgreementCode))
        {
            return new SaveUserAgreementCodeResult(anchor.AssignmentId, anchor.Version, SaveUserAgreementCodeOutcome.NoOp)
            {
                Kind = TemporalWriteKind.NoOp,
                IsNoOp = true,
                NewEffectiveFrom = anchor.EffectiveFrom,
                NewEffectiveTo = anchor.EffectiveTo,
                Covering = anchor,
            };
        }

        // 5. Execute the case. Every INSERT path shares the unique-violation backstop.
        SaveUserAgreementCodeResult result;
        try
        {
            result = decision.Case switch
            {
                TemporalWriteCase.Create or TemporalWriteCase.InsertTrailing
                    => await ExecuteOpenInsertAsync(conn, tx, req, decision, timeline, ct),
                TemporalWriteCase.UpdateInPlace
                    => await ExecuteUpdateInPlaceAsync(conn, tx, req, decision, anchor!, ct),
                TemporalWriteCase.SplitCovering
                    => await ExecuteSplitAsync(conn, tx, req, decision, anchor!, ct),
                TemporalWriteCase.InsertBeforeFirst or TemporalWriteCase.InsertInGap
                    => await ExecuteGapInsertAsync(conn, tx, req, decision, ct),
                _ => throw new InvalidOperationException($"Unhandled TemporalWriteCase '{decision.Case}'."),
            };
        }
        catch (PostgresException ex) when (ex.SqlState == "23505")
        {
            throw new ConcurrentSeedConflictException(req.UserId);
        }

        // 6. Cache + token — users.agreement_code follows the row covering TODAY (never the
        //    request); users.version moves on every timeline write.
        var cache = await RefreshAgreementCodeCacheAsync(conn, tx, req.UserId, today, ct);
        return result with
        {
            UsersVersionBefore = cache.VersionBefore,
            UsersVersionAfter = cache.VersionAfter,
            PreviousAgreementCodeCache = cache.PreviousValue,
            NewAgreementCodeCache = cache.NewValue,
        };
    }

    /// <summary>
    /// Whether <see cref="SupersedeAndCreateAsync"/> would write anything for this code and date: the same lock,
    /// routing and same-values rule, without the write. For a caller that must decide something before the write.
    /// The timeline rows are locked for the rest of the caller's transaction, so the answer holds until then.
    /// </summary>
    public async Task<bool> WouldChangeAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string userId, string agreementCode, DateOnly effectiveFrom, CancellationToken ct = default)
    {
        var timeline = await LockTimelineAsync(conn, tx, userId, ct);
        var (decision, anchor) = Route(timeline, effectiveFrom, Today());
        return anchor is null || !ChangesNothing(decision, anchor, agreementCode);
    }

    /// <summary>Routes a date on the locked timeline (pure) and matches the anchor back by its start date.</summary>
    private static (TemporalWriteDecision Decision, UserAgreementCodeRowPreImage? Anchor) Route(
        IReadOnlyList<UserAgreementCodeRowPreImage> timeline, DateOnly effectiveFrom, DateOnly today)
    {
        var decision = TemporalWriteRouter.Decide(
            timeline.Select(r => new TemporalInterval(r.EffectiveFrom, r.EffectiveTo)),
            effectiveFrom, today);
        var anchor = decision.Anchor is { } anchorInterval
            ? timeline.Single(r => r.EffectiveFrom == anchorInterval.From)
            : null;
        return (decision, anchor);
    }

    /// <summary>
    /// The same-values rule: the covering row already has the code. It must not swallow a zero-width reopen:
    /// after a same-day create and soft-delete the anchor is a <c>[from, from)</c> row covering no dates, and
    /// writing the same code there still has to extend it (<see cref="TemporalWriteDecision.ReopensZeroWidthAnchor"/>,
    /// ADR-020 D2 Case C).
    /// </summary>
    private static bool ChangesNothing(
        TemporalWriteDecision decision, UserAgreementCodeRowPreImage anchor, string agreementCode) =>
        !decision.ReopensZeroWidthAnchor
        && string.Equals(anchor.AgreementCode, agreementCode, StringComparison.Ordinal);

    // ------------------------------------------------------------------
    // Private helpers — the S138 timeline lock, the four case executors, the row primitives
    // (insert / update-in-place / close) and the users cache + token write. Mirrors
    // EmployeeProfileRepository's S138 shape; the differences (per-row version semantics, the
    // unconditional users.version bump) are the two aggregates' different token contracts.
    // ------------------------------------------------------------------

    /// <summary>
    /// Locks EVERY row of the user's agreement-code timeline via <c>SELECT … FOR UPDATE</c>,
    /// open row first then history ascending (PostgreSQL locks in output order, so all writers
    /// share one lock order: no deadlock between two of them, and gap-inserters serialize on the
    /// history rows). Re-entrant with the users PUT's own FOR-UPDATE pre-read of the open row.
    /// Returns an empty list when the user has no rows at all (case A).
    /// </summary>
    private static async Task<IReadOnlyList<UserAgreementCodeRowPreImage>> LockTimelineAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string userId, CancellationToken ct)
    {
        await using var lockCmd = new NpgsqlCommand(
            """
            SELECT assignment_id, agreement_code, effective_from, effective_to, version
            FROM user_agreement_codes
            WHERE user_id = @userId
            ORDER BY (effective_to IS NULL) DESC, effective_from
            FOR UPDATE
            """, conn, tx);
        lockCmd.Parameters.AddWithValue("userId", userId);
        var rows = new List<UserAgreementCodeRowPreImage>();
        await using var reader = await lockCmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new UserAgreementCodeRowPreImage(
                AssignmentId: reader.GetGuid(0),
                AgreementCode: reader.GetString(1),
                EffectiveFrom: reader.GetFieldValue<DateOnly>(2),
                EffectiveTo: reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3),
                Version: reader.GetInt64(4)));
        }
        return rows;
    }

    /// <summary>
    /// Cases A and T — INSERT the (only) open row at max(version over the user's rows) + 1
    /// (1 on an empty timeline — the S34 Case-A baseline).
    /// </summary>
    private static async Task<SaveUserAgreementCodeResult> ExecuteOpenInsertAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, UserAgreementCodeSupersedeRequest req,
        TemporalWriteDecision decision, IReadOnlyList<UserAgreementCodeRowPreImage> timeline,
        CancellationToken ct)
    {
        var nextVersion = timeline.Count == 0 ? 1L : timeline.Max(r => r.Version) + 1;
        var (newId, newVersion) = await InsertRowAsync(
            conn, tx, req, decision.NewEffectiveFrom, decision.NewEffectiveTo, nextVersion, ct);
        return new SaveUserAgreementCodeResult(newId, newVersion, SaveUserAgreementCodeOutcome.Created)
        {
            Kind = TemporalWriteRouter.KindOf(decision),
            NewEffectiveFrom = decision.NewEffectiveFrom,
            NewEffectiveTo = decision.NewEffectiveTo,
        };
    }

    /// <summary>
    /// Case B' — UPDATE the row that starts on the requested date (open or history); its own
    /// version bumps (a content edit of that row — the audit narrates before → after).
    /// </summary>
    private static async Task<SaveUserAgreementCodeResult> ExecuteUpdateInPlaceAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, UserAgreementCodeSupersedeRequest req,
        TemporalWriteDecision decision, UserAgreementCodeRowPreImage anchor, CancellationToken ct)
    {
        var (id, version) = await UpdateRowAsync(conn, tx, req, anchor.AssignmentId, decision.NewEffectiveTo, ct);
        return new SaveUserAgreementCodeResult(id, version, SaveUserAgreementCodeOutcome.Updated)
        {
            Kind = TemporalWriteKind.Updated,
            NewEffectiveFrom = decision.NewEffectiveFrom,
            NewEffectiveTo = decision.NewEffectiveTo,
            Covering = anchor,
        };
    }

    /// <summary>
    /// Case C' — close the covering row at the requested date (version untouched: a close is
    /// lifecycle, not a content edit) and INSERT <c>[from, covering.oldTo)</c> at
    /// <c>covering.Version + 1</c> — the successor inherits the predecessor's version + 1 whether
    /// the covering row was open (the S34 Case C rule) or history (the audit chain keeps narrating
    /// "predecessor v → successor v+1").
    /// </summary>
    private static async Task<SaveUserAgreementCodeResult> ExecuteSplitAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, UserAgreementCodeSupersedeRequest req,
        TemporalWriteDecision decision, UserAgreementCodeRowPreImage anchor, CancellationToken ct)
    {
        await ClosePredecessorAsync(conn, tx, anchor.AssignmentId, decision.NewEffectiveFrom, ct);
        var (newId, newVersion) = await InsertRowAsync(
            conn, tx, req, decision.NewEffectiveFrom, decision.NewEffectiveTo, anchor.Version + 1, ct);
        return new SaveUserAgreementCodeResult(newId, newVersion, SaveUserAgreementCodeOutcome.Superseded)
        {
            Kind = TemporalWriteRouter.KindOf(decision),
            NewEffectiveFrom = decision.NewEffectiveFrom,
            NewEffectiveTo = decision.NewEffectiveTo,
            Covering = anchor,
        };
    }

    /// <summary>
    /// Cases E and G — INSERT a history row into a gap at version 1 (no predecessor); nothing is closed.
    /// </summary>
    private static async Task<SaveUserAgreementCodeResult> ExecuteGapInsertAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, UserAgreementCodeSupersedeRequest req,
        TemporalWriteDecision decision, CancellationToken ct)
    {
        var (newId, newVersion) = await InsertRowAsync(
            conn, tx, req, decision.NewEffectiveFrom, decision.NewEffectiveTo, 1L, ct);
        return new SaveUserAgreementCodeResult(newId, newVersion, SaveUserAgreementCodeOutcome.Inserted)
        {
            Kind = TemporalWriteRouter.KindOf(decision),
            NewEffectiveFrom = decision.NewEffectiveFrom,
            NewEffectiveTo = decision.NewEffectiveTo,
        };
    }

    /// <summary>
    /// INSERT one row with the caller-supplied interval and version. <c>assignment_id</c> is
    /// generated client-side (S29 WTM + S33 precedent) so the endpoint can put it in the outbox
    /// event body. The two unique indexes are the collision backstop; the caller translates 23505.
    /// </summary>
    private static async Task<(Guid AssignmentId, long Version)> InsertRowAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, UserAgreementCodeSupersedeRequest req,
        DateOnly effectiveFrom, DateOnly? effectiveTo, long version, CancellationToken ct)
    {
        var newAssignmentId = Guid.NewGuid();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO user_agreement_codes (
                assignment_id, user_id, agreement_code,
                effective_from, effective_to, version)
            VALUES (
                @assignmentId, @userId, @agreementCode,
                @effectiveFrom, @effectiveTo, @version)
            RETURNING assignment_id, version
            """, conn, tx);
        cmd.Parameters.AddWithValue("assignmentId", newAssignmentId);
        cmd.Parameters.AddWithValue("userId", req.UserId);
        cmd.Parameters.AddWithValue("agreementCode", req.AgreementCode);
        cmd.Parameters.AddWithValue("effectiveFrom", effectiveFrom);
        cmd.Parameters.Add(new NpgsqlParameter("effectiveTo", NpgsqlTypes.NpgsqlDbType.Date)
        {
            Value = effectiveTo is { } to ? to : DBNull.Value,
        });
        cmd.Parameters.AddWithValue("version", version);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            // Defense-in-depth — INSERT ... RETURNING always yields one row on success.
            throw new InvalidOperationException(
                $"InsertRowAsync produced no row for user_id='{req.UserId}' " +
                $"at effective_from='{effectiveFrom:yyyy-MM-dd}'.");
        }
        return (reader.GetGuid(0), reader.GetInt64(1));
    }

    /// <summary>
    /// Case B' — UPDATE the (locked) row that starts on the requested date: refresh
    /// <c>agreement_code</c>, set <c>effective_to</c> to the decided end (unchanged for a normal
    /// in-place edit; re-extended for a zero-width row — the ADR-020 D2 Case C reopen), bump
    /// <c>version</c>, stamp <c>updated_at</c>. <c>assignment_id</c> and <c>effective_from</c> are
    /// immutable across in-place edits.
    /// </summary>
    private static async Task<(Guid AssignmentId, long Version)> UpdateRowAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, UserAgreementCodeSupersedeRequest req,
        Guid assignmentId, DateOnly? effectiveTo, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE user_agreement_codes SET
                agreement_code = @agreementCode,
                effective_to = @effectiveTo,
                version = version + 1,
                updated_at = NOW()
            WHERE assignment_id = @assignmentId
            RETURNING assignment_id, version
            """, conn, tx);
        cmd.Parameters.AddWithValue("assignmentId", assignmentId);
        cmd.Parameters.AddWithValue("agreementCode", req.AgreementCode);
        cmd.Parameters.Add(new NpgsqlParameter("effectiveTo", NpgsqlTypes.NpgsqlDbType.Date)
        {
            Value = effectiveTo is { } to ? to : DBNull.Value,
        });
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            // Defense-in-depth — unreachable while FOR UPDATE holds the lock.
            throw new InvalidOperationException(
                $"UpdateRowAsync produced no row for assignment_id='{assignmentId}'; " +
                "FOR UPDATE invariant violated.");
        }
        return (reader.GetGuid(0), reader.GetInt64(1));
    }

    /// <summary>
    /// Case C' — close the covering row by stamping <c>effective_to = closeDate</c> under
    /// end-exclusive semantics (ADR-018 D9 — its history window becomes
    /// <c>[effective_from, closeDate)</c>). The version column is NOT bumped: a close is a
    /// lifecycle event, not a content edit (mirrors S22 ArchiveProfileAsync + S29 WTM CloseRowAsync
    /// + S33 EmployeeProfile ClosePredecessorAsync). Caller must already hold the timeline lock.
    /// </summary>
    private static async Task ClosePredecessorAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid assignmentId, DateOnly closeDate, CancellationToken ct)
    {
        await using var closeCmd = new NpgsqlCommand(
            "UPDATE user_agreement_codes SET effective_to = @closeDate WHERE assignment_id = @assignmentId",
            conn, tx);
        closeCmd.Parameters.AddWithValue("closeDate", closeDate);
        closeCmd.Parameters.AddWithValue("assignmentId", assignmentId);
        await closeCmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// The cache + token write (see <see cref="SupersedeAndCreateAsync"/>): re-read the code of the
    /// row covering TODAY after the write, lock the users row, then
    /// <c>UPDATE users SET agreement_code = &lt;today's code&gt;, version = version + 1</c> — the
    /// version bump is UNCONDITIONAL (every timeline write moves the client token), the cached
    /// value only changes when today's row changed. If no row covers today (cannot happen for
    /// agreement codes, which have no soft-delete, but guarded) the cached value is kept via
    /// COALESCE. Not gated on <c>is_active</c>.
    /// </summary>
    private static async Task<(long VersionBefore, long VersionAfter, string PreviousValue, string NewValue)>
        RefreshAgreementCodeCacheAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx, string userId, DateOnly today, CancellationToken ct)
    {
        string? todayCode;
        await using (var todayCmd = new NpgsqlCommand(
            """
            SELECT agreement_code
            FROM user_agreement_codes
            WHERE user_id = @userId
              AND effective_from <= @today
              AND (effective_to IS NULL OR effective_to > @today)
            -- Same determinism requirement as the as-of read above, and for the same reason:
            -- this predicate has no unique index behind it. An arbitrary row here would write an
            -- arbitrary value into the cached `users.agreement_code`, which many live-only
            -- consumers read.
            ORDER BY effective_from DESC
            LIMIT 1
            """, conn, tx))
        {
            todayCmd.Parameters.AddWithValue("userId", userId);
            todayCmd.Parameters.AddWithValue("today", today);
            var scalar = await todayCmd.ExecuteScalarAsync(ct);
            todayCode = scalar is null || scalar is DBNull ? null : (string)scalar;
        }

        string cachedCode;
        long cachedVersion;
        await using (var usersCmd = new NpgsqlCommand(
            """
            SELECT agreement_code, version
            FROM users
            WHERE user_id = @userId
            FOR UPDATE
            """, conn, tx))
        {
            usersCmd.Parameters.AddWithValue("userId", userId);
            await using var reader = await usersCmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                // The user_id FK guarantees the users row; reaching here is a programming error.
                throw new InvalidOperationException(
                    $"users row for user_id='{userId}' not found while refreshing the agreement_code cache.");
            }
            cachedCode = reader.GetString(0);
            cachedVersion = reader.GetInt64(1);
        }

        await using var updateCmd = new NpgsqlCommand(
            """
            UPDATE users
               SET agreement_code = COALESCE(@agreementCode, agreement_code),
                   version = version + 1,
                   updated_at = NOW()
             WHERE user_id = @userId
            RETURNING agreement_code, version
            """, conn, tx);
        updateCmd.Parameters.AddWithValue("userId", userId);
        updateCmd.Parameters.Add(new NpgsqlParameter("agreementCode", NpgsqlTypes.NpgsqlDbType.Text)
        {
            Value = (object?)todayCode ?? DBNull.Value,
        });
        await using var updated = await updateCmd.ExecuteReaderAsync(ct);
        if (!await updated.ReadAsync(ct))
        {
            throw new InvalidOperationException(
                $"users cache write for user_id='{userId}' matched no row; FOR UPDATE invariant violated.");
        }
        return (cachedVersion, updated.GetInt64(1), cachedCode, updated.GetString(0));
    }
}

// ------------------------------------------------------------------
// Request + result records — colocated with the repository per S33 EmployeeProfile +
// S29 WTM precedent.
// ------------------------------------------------------------------

/// <summary>
/// S141 / TASK-14102 (refinement B0) — an agreement-code change already SCHEDULED to take effect
/// after today: the next row starting strictly after today, with the interval it will occupy and the
/// code it will bring. <see cref="EffectiveTo"/> is <c>null</c> when that row is the open one.
/// Zero-width rows are excluded upstream — they cover no day and are a retirement trace, not a
/// change.
/// </summary>
public sealed record ScheduledAgreementCodeChange(
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string AgreementCode);

/// <summary>
/// S141 / TASK-14102 — what an as-of-today agreement-code read returns: the code in force TODAY and
/// B0's next scheduled change (<c>null</c> when nothing is scheduled). No version: the client token
/// for this aggregate is <c>users.version</c>, which the users GET stamps.
/// </summary>
public sealed record AgreementCodeAsOfTodayHit(
    string AgreementCode,
    ScheduledAgreementCodeChange? Scheduled);

/// <summary>
/// S34 / TASK-3402 — payload for
/// <see cref="UserAgreementCodeRepository.SupersedeAndCreateAsync"/>. Drives the routing via the
/// explicit <see cref="EffectiveFrom"/> date (the endpoint reads the clock — no clock dependency
/// in the repo for the DATE; seeders + admin-POST + admin-PUT supply it directly).
///
/// <para>
/// <b>S138 / TASK-13801 addition (trailing, defaulted — every 3-argument construction compiles
/// unchanged).</b> <see cref="EmploymentStartDate"/> is the caller-supplied employment-start
/// floor: when set, a date before it is refused with
/// <see cref="Temporal.TemporalWriteRejection.PrecedesEmploymentStart"/> (date-free). Caller-
/// supplied rather than read from <c>users</c> because the admin user-create POST legitimately
/// writes the first row at today for a hire whose start date is in the future.
/// </para>
/// </summary>
public sealed record UserAgreementCodeSupersedeRequest(
    string UserId,
    string AgreementCode,
    DateOnly EffectiveFrom,
    DateOnly? EmploymentStartDate = null);

/// <summary>
/// S138 / TASK-13801 — the PRE-IMAGE of one <c>user_agreement_codes</c> row as it stood under the
/// lock before the write. Carried on <see cref="SaveUserAgreementCodeResult.Covering"/> so the
/// endpoint sources audit <c>previous_data</c>, the mutation predicate and the Superseded event's
/// predecessor fields from the row actually touched — never from the open row (for a backdate the
/// two differ). <see cref="EffectiveTo"/> null = it was the open row.
/// </summary>
public sealed record UserAgreementCodeRowPreImage(
    Guid AssignmentId,
    string AgreementCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    long Version);

/// <summary>
/// S34 / TASK-3402 — result of
/// <see cref="UserAgreementCodeRepository.SupersedeAndCreateAsync"/>. <see cref="Outcome"/>
/// discriminates the coarse, event-oriented branch so the endpoint emits the correct event type
/// (<c>UserAgreementCodeChanged</c> always on a real write; <c>UserAgreementCodeSuperseded</c>
/// additionally on C') and stamps the right audit <c>action</c>; the S138 members below carry what
/// a temporal write additionally needs. All S138 members are init-only with defaults — the
/// 3-argument construction and every existing reader compile unchanged.
/// </summary>
/// <param name="AssignmentId">The <c>assignment_id</c> of the row this call produced or edited: a
/// fresh UUID for every INSERT case, the anchor's id for an in-place edit or a no-op.</param>
/// <param name="Version">The post-write <c>version</c> column value on the row identified by
/// <see cref="AssignmentId"/> — the repository-internal ROW version that
/// <c>user_agreement_codes_audit.version_after</c> records (its existing contract). A / T → max + 1
/// (1 on an empty timeline); B' → <c>prior + 1</c>; C' → <c>covering.Version + 1</c>; E / G → 1;
/// no-op → the covering row's unchanged version. This is NOT the client token — that is
/// <see cref="UsersVersionAfter"/>.</param>
/// <param name="Outcome">Which branch the call routed through.</param>
public sealed record SaveUserAgreementCodeResult(
    Guid AssignmentId,
    long Version,
    SaveUserAgreementCodeOutcome Outcome)
{
    /// <summary>S138 — the fine-grained case (A / B' / C'-open / C'-history / E / G / T / no-op).</summary>
    public TemporalWriteKind Kind { get; init; } = DefaultKind(Outcome);

    /// <summary>S138 — true when the request equalled the covering row and nothing was written
    /// (no row, no version bump on either table); the endpoint skips audit/events/worklist.</summary>
    public bool IsNoOp { get; init; }

    /// <summary>S138 — start of the interval the write produced / edited (the request date; for a
    /// no-op the covering row's start).</summary>
    public DateOnly? NewEffectiveFrom { get; init; }

    /// <summary>S138 — end (exclusive) of that interval; <c>null</c> = the row is open. For C' this
    /// is where the covering row USED to end — the worklist interval is
    /// <c>[NewEffectiveFrom, NewEffectiveTo)</c>.</summary>
    public DateOnly? NewEffectiveTo { get; init; }

    /// <summary>S138 — the covering row's pre-image (B' / C' / no-op); <c>null</c> for A / E / G / T.</summary>
    public UserAgreementCodeRowPreImage? Covering { get; init; }

    /// <summary>S138 — <c>users.version</c> before the token/cache write (the client token the
    /// caller validated); <c>null</c> only on a no-op.</summary>
    public long? UsersVersionBefore { get; init; }

    /// <summary>S138 — <c>users.version</c> after the write — the NEW client token the endpoint
    /// stamps as ETag; <c>null</c> only on a no-op.</summary>
    public long? UsersVersionAfter { get; init; }

    /// <summary>S138 — the <c>users.agreement_code</c> value before the write; <c>null</c> only on a no-op.</summary>
    public string? PreviousAgreementCodeCache { get; init; }

    /// <summary>S138 — the <c>users.agreement_code</c> value after the write (the row covering
    /// today's code — equal to the previous value after a historical-only correction);
    /// <c>null</c> only on a no-op.</summary>
    public string? NewAgreementCodeCache { get; init; }

    /// <summary>S138 — true when this write touched the <c>users</c> row (every non-no-op write
    /// does; the endpoint then owes a <c>users_audit</c> row for the version transition).</summary>
    public bool UsersCacheWritten => UsersVersionAfter is not null;

    private static TemporalWriteKind DefaultKind(SaveUserAgreementCodeOutcome outcome) => outcome switch
    {
        SaveUserAgreementCodeOutcome.Created => TemporalWriteKind.Created,
        SaveUserAgreementCodeOutcome.Updated => TemporalWriteKind.Updated,
        SaveUserAgreementCodeOutcome.Superseded => TemporalWriteKind.Superseded,
        SaveUserAgreementCodeOutcome.Inserted => TemporalWriteKind.InsertedInGap,
        SaveUserAgreementCodeOutcome.NoOp => TemporalWriteKind.NoOp,
        _ => TemporalWriteKind.Created,
    };
}

/// <summary>
/// S34 / TASK-3402 — routing discriminator, read by the endpoints to map each case to its outbox
/// event type and audit <c>action</c>; extended additively in S138 / TASK-13801:
/// <list type="bullet">
///   <item><description><see cref="Created"/> → <c>UserAgreementCodeAssigned</c> / CREATED (a new
///     OPEN row with no predecessor closed: case A, and case T after a trailing gap).</description></item>
///   <item><description><see cref="Updated"/> → <c>UserAgreementCodeChanged</c> / UPDATED (case B':
///     the row starting on the date edited in place — open or history).</description></item>
///   <item><description><see cref="Superseded"/> → <c>UserAgreementCodeChanged</c> +
///     <c>UserAgreementCodeSuperseded</c> / SUPERSEDED (case C': covering row closed at the date +
///     a new row <c>[from, oldTo)</c>; <c>NewEffectiveTo</c> tells open from history).</description></item>
///   <item><description><see cref="Inserted"/> (S138) → <c>UserAgreementCodeChanged</c> / CREATED
///     (cases E / G: a history row inserted into a gap; nothing closed).</description></item>
///   <item><description><see cref="NoOp"/> (S138) → nothing emitted (the S23 shape).</description></item>
/// </list>
/// </summary>
public enum SaveUserAgreementCodeOutcome
{
    /// <summary>Case A (empty timeline) or T (trailing gap): INSERT produced a brand-new open
    /// assignment row.</summary>
    Created,
    /// <summary>Case B': a row started on the requested date; UPDATE-in-place with version bump
    /// (<c>assignment_id</c> and <c>effective_from</c> unchanged).</summary>
    Updated,
    /// <summary>Case C': the covering row was closed at end-exclusive
    /// <c>effective_to = request.EffectiveFrom</c> (version unchanged) and a new row inserted at
    /// <c>covering.Version + 1</c> for the remainder of its old interval.</summary>
    Superseded,
    /// <summary>S138 — cases E / G: a history row was inserted into a gap; no row was closed.</summary>
    Inserted,
    /// <summary>S138 — the request equalled the covering row; nothing was written.</summary>
    NoOp,
}

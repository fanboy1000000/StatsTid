import { useState, useCallback, useMemo, useRef, useEffect, Fragment, type ReactNode } from 'react'
import { useSearchParams } from 'react-router'
import { useAuth } from '../../contexts/AuthContext'
import { useCalendarToday } from '../../contexts/CalendarContext'
import { NO_SETTLED_MONTH, formatMonthLabel, formatYearMonthWord } from '../../lib/locale'
import { apiFetchWithEtag } from '../../lib/api'
import { formatVersionAsIfMatch } from '../../lib/etag'
import { MONTH_CHANGED, monthChangingMessage } from '../../lib/monthVersion'
import { useSkema } from '../../hooks/useSkema'
import { Dialog } from '../../components/ui/Dialog'
import { Alert } from '../../components/ui/Alert'
import { ManagerSkemaView } from './ManagerSkemaGrid'
import { useTeamOverview, type TeamOverviewRow } from '../../hooks/useTeamOverview'
import { useAllocationBreakdown } from '../../hooks/useAllocationBreakdown'
import { useCompliance } from '../../hooks/useCompliance'
import { restNotCheckedNotice } from '../../components/ComplianceWarnings'
import { BALANCE_LABELS } from '../../lib/entitlementConstants'
import { flexOutcomeLines } from '../../components/BalanceSummary'
import { FlexCapExceptionAction } from '../../components/FlexCapExceptionAction'
import styles from './TeamOversigt.module.css'

// ── Status mapping (the 4 display statuses) ──────────────────────────────────
// SUBMITTED + EMPLOYEE_APPROVED → Indsendt (the leader-approves bucket);
// APPROVED → Godkendt; REJECTED → Afvist; DRAFT → "Ikke indsendt".
// S124 / TASK-12402 — the leader-facing label is "Ikke indsendt", NOT "Kladde". A kladde is the
// employee's own working state and naming it here implies the leader can look inside one; from this
// side the only true statement is that nothing has arrived yet. The EMPLOYEE's own view
// (MyPeriods) still says "Kladde" — there it is accurate and it is their own draft.
type DisplayStatus = 'Indsendt' | 'Godkendt' | 'Afvist' | 'Ikke indsendt'

interface StatusMeta {
  label: DisplayStatus
  badgeClass: string
  /** Sort rank: Indsendt 0, Afvist 1, Godkendt 2, "Ikke indsendt" 3 (per the hifi). */
  rank: number
  /** A pending (leader-approvable) row → has Godkend/Afvis actions + selectable. */
  isPending: boolean
  /** A decided row (Godkendt/Afvist) — used for sort rank + display. */
  isDecided: boolean
  /** Reopen-eligible: APPROVED only (→ the Genåbn control, S89; gated on !payrollExported,
   *  S90). A REJECTED period is NOT reopenable — the backend reopen 409s it; the employee
   *  re-submits instead — so it shows no Genåbn (was a dead button pre-S91). */
  isReopenable: boolean
  isDraft: boolean
}

function statusMeta(status: TeamOverviewRow['status']): StatusMeta {
  switch (status) {
    case 'SUBMITTED':
    case 'EMPLOYEE_APPROVED':
      return { label: 'Indsendt', badgeClass: styles.badgeIndsendt, rank: 0, isPending: true, isDecided: false, isReopenable: false, isDraft: false }
    case 'APPROVED':
      return { label: 'Godkendt', badgeClass: styles.badgeGodkendt, rank: 2, isPending: false, isDecided: true, isReopenable: true, isDraft: false }
    case 'REJECTED':
      return { label: 'Afvist', badgeClass: styles.badgeAfvist, rank: 1, isPending: false, isDecided: true, isReopenable: false, isDraft: false }
    default:
      return { label: 'Ikke indsendt', badgeClass: styles.badgeKladde, rank: 3, isPending: false, isDecided: false, isReopenable: false, isDraft: true }
  }
}

// ── Danish number formatting (decimal comma, 1 dp) ───────────────────────────
function daNum(n: number, dec = 1): string {
  return Number(n).toFixed(dec).replace('.', ',')
}

/**
 * S124 / TASK-12402 — a withheld figure renders as an em dash, never as 0,0.
 *
 * `normRegistered` / `overtime` / `hasWarning` / `flexBalance` / `ferieUsed` / `blankWeekdays` all arrive NULL when
 * the employee has not sent the period — the owner rule is that a manager sees NOTHING before a
 * month is submitted — so the server omits them (see ApprovalEndpoints.cs). Every read here keys
 * off that NULL rather than re-deriving the status rule: one copy of the predicate, on the server,
 * is the point. "0,0 t" would claim the employee registered nothing, which is a different and
 * false statement. `normExpected` and `ferieTotal` survive as the honest denominators — both are
 * standing contract/quota facts that no registration can move.
 */
const WITHHELD = '—'
function daNumOrWithheld(n: number | null, dec = 1): string {
  return n === null ? WITHHELD : daNum(n, dec)
}

function flexText(flex: number): string {
  return (flex >= 0 ? '+' : '−') + daNum(Math.abs(flex)) + ' t'
}

function flexColorClass(flex: number): string {
  if (flex > 0.05) return styles.flexPositive
  if (flex < -0.05) return styles.flexNegative
  return styles.flexZero
}

/** S146 / TASK-14608 (OQ-5, R-33 item 5) — the flex cell's three visibly different states,
 *  read from the server's `flexBalanceState` discriminator (never re-derived from the status):
 *  - withheld : the employee has not submitted the row's month -> em dash (unchanged);
 *  - none     : submitted, but no month has been settled      -> "ingen afregnet måned";
 *  - recorded : the latest settled month's closing balance     -> value, month as "pr. <måned>".
 *  FAILS CLOSED (the 5a review's W2): only an explicit `none` shows "ingen afregnet måned". An
 *  absent or unrecognised state, and a `recorded` row whose balance or month is null or malformed
 *  (a contract slip), render the withheld dash with no month — because the dash is the OQ-5-safe
 *  answer, and "ingen afregnet måned" on an unsubmitted row would itself disclose something. */
function flexCell(row: TeamOverviewRow): { text: string; cls: string; month: string | null } {
  const withheld = { text: WITHHELD, cls: '', month: null }
  if (row.flexBalanceState === 'none') return { text: NO_SETTLED_MONTH, cls: styles.secondary, month: null }
  if (row.flexBalanceState === 'recorded' && row.flexBalance !== null) {
    const word = formatYearMonthWord(row.flexBalanceMonth)
    if (word !== null) {
      return { text: flexText(row.flexBalance), cls: flexColorClass(row.flexBalance), month: `pr. ${word}` }
    }
  }
  return withheld
}

/** da-DK long date, e.g. "29. marts 2026"; null-safe. */
function daDate(iso: string | null): string {
  if (!iso) return ''
  return new Date(iso).toLocaleDateString('da-DK', { day: 'numeric', month: 'long', year: 'numeric' })
}

/** "5. april" for a date without a time (`yyyy-MM-dd`): read and written as UTC, so the device's
 *  time zone cannot move the day. */
function daDayMonth(date: string): string {
  return new Date(`${date}T00:00:00Z`).toLocaleDateString('da-DK', { day: 'numeric', month: 'long', timeZone: 'UTC' })
}

/** The blank weekdays the month was sent with; 0 while it is not sent (the list is then null). */
function blankCount(row: TeamOverviewRow): number {
  return row.blankWeekdays?.length ?? 0
}

/** Whether the column "Advarsler" holds a mark: the total and the filter count such a row once. */
function hasMark(row: TeamOverviewRow): boolean {
  return row.hasWarning === true || blankCount(row) > 0
}

type FilterKey = 'alle' | 'afventer' | 'godkendt' | 'advarsel'
type SortKey = 'navn' | 'status' | 'norm' | 'flex'
type SortDir = 'asc' | 'desc'

/** One write's answer: done, refused (with the reason to show the leader), or `unknown` when
 *  no answer arrived, so the month may or may not be approved. */
type ApproveResult =
  | { outcome: 'approved' }
  | { outcome: 'conflict' | 'error' | 'unknown'; reason: string }

type Verb = 'godkende' | 'afvise' | 'genåbne'

/** The actions that did not confirm, with the month and the action they belong to. */
interface Failures {
  monthLabel: string
  verb: Verb
  items: { periodId: string; name: string; reason: string; outcome: 'conflict' | 'error' | 'unknown' }[]
}

/** Why an action was not confirmed, in Danish, from the server's answer (status 0 = no answer). */
function refusalReason(status: number, errorBody: string, verb: Verb): string {
  if (status === 0) return 'intet svar fra serveren – se status i listen'
  // A commit whose acknowledgement fails also answers 500, so a 5xx may have been stored.
  if (status >= 500) return 'serveren svarede med en fejl – se status i listen'
  if (status === 412) return MONTH_CHANGED.charAt(0).toLowerCase() + MONTH_CHANGED.slice(1)
  let body: { reason?: string; message?: string; kind?: string } = {}
  try {
    body = JSON.parse(errorBody) ?? {}
  } catch {
    // Not JSON: the status alone decides the wording.
  }
  if (status === 409) {
    if (body.kind === 'payroll-locked') return 'måneden er sendt til lønkørsel og kan ikke genåbnes'
    return 'måneden er ændret eller behandlet i mellemtiden'
  }
  if (status === 403) {
    // The server sends no code for this refusal; its reason text names it.
    if (body.reason?.startsWith('self-reopen')) return 'du kan ikke genåbne din egen godkendte måned'
    if (body.reason?.includes('four-eyes')) return `du har selv indsendt måneden og kan derfor ikke ${verb} den`
    if (body.reason?.startsWith('self-approval')) return `du kan ikke ${verb} din egen måned`
    return `du har ikke adgang til at ${verb} måneden`
  }
  if (status === 404) return 'perioden findes ikke længere'
  // A 422 carries the server's own Danish explanation.
  if (body.message) return body.message
  return `serveren svarede med en fejl (${status})`
}

// ── TeamRowDetail (the S88 expandable detail panel) ──────────────────────────
// Lazy by construction: this only mounts when its row is expanded, so the
// breakdown + compliance fetches fire on expand. NO SECOND SAVE PATH: the footer
// calls the PARENT's onApprove/onReject/onReopen props (= the page's status-aware
// handleApprove/openReject/handleReopen) — it never re-implements a mutation, never
// calls apiClient for writes. The reject Dialog state lives in the parent
// TeamOversigt.
interface TeamRowDetailProps {
  id: string
  row: TeamOverviewRow
  year: number
  month: number
  busy: boolean
  /** The panel's reads do not agree with the row; the page reloads once, then leaves it to the person. */
  onStale: (periodId: string) => void
  onAgreed: (periodId: string) => void
  onRetry: (periodId: string) => void
  onApprove: (row: TeamOverviewRow) => void
  onReject: (row: TeamOverviewRow) => void
  onReopen: (row: TeamOverviewRow) => void
  /** S125 / TASK-12500 — the two collapsible sections. State is owned by the PAGE, not here, and
      that is the whole mechanism behind "session-sticky": this panel UNMOUNTS when a row collapses
      (the accordion keeps one row open), so per-row state would reset on every expand. Held one
      level up, a fold survives moving between employees and resets only on reload. */
  overblikOpen: boolean
  skemaOpen: boolean
  onToggleOverblik: () => void
  onToggleSkema: () => void
}

/** A collapsible section header inside the detail panel. A real <button> with `aria-expanded`, so it
    is keyboard- and screen-reader-operable rather than a clickable div. */
function DetailSection({
  title, open, onToggle, testId, children,
}: {
  title: string
  open: boolean
  onToggle: () => void
  testId: string
  children: ReactNode
}) {
  return (
    <section className={styles.detailSection}>
      <button
        type="button"
        className={styles.detailSectionHead}
        aria-expanded={open}
        onClick={onToggle}
        data-testid={testId}
      >
        <span className={`${styles.detailSectionCaret} ${open ? styles.detailSectionCaretOpen : ''}`}>▸</span>
        {title}
      </button>
      {open && children}
    </section>
  )
}

function TeamRowDetail({
  id, row, year, month, busy, onStale, onAgreed, onRetry, onApprove, onReject, onReopen,
  overblikOpen, skemaOpen, onToggleOverblik, onToggleSkema,
}: TeamRowDetailProps) {
  const meta = statusMeta(row.status)
  // Lazy fetches — fire on mount (mount == expand).
  const { data: breakdown, loading: bdLoading, error: bdError } =
    useAllocationBreakdown(row.employeeId, year, month)
  // Per-employee fault-isolated: a failed compliance call sets `error` (it does
  // NOT throw) → we render a soft message and STILL render the rest of the panel.
  const { result: compliance, loading: compLoading, error: compError } =
    useCompliance(row.employeeId, year, month)
  // Read here, not in the grid, so the month is read also while the Skema section is folded.
  const skema = useSkema(row.employeeId, year, month)

  // The panel acts only when its three reads are of the row's version (QUAL-309).
  const settled =
    !bdLoading && !compLoading && !skema.loading &&
    (breakdown !== null || bdError !== null) &&
    (compliance !== null || compError !== null) &&
    (skema.data !== null || skema.error !== null)
  const failed = bdError !== null || compError !== null || skema.error !== null
  const agreed =
    settled && !failed && row.periodVersion !== null &&
    breakdown!.periodVersion === row.periodVersion &&
    compliance!.periodVersion === row.periodVersion &&
    skema.data!.approval?.version === row.periodVersion
  const moved = settled && !failed && !agreed && row.periodVersion !== null
  const { periodId } = row
  useEffect(() => {
    if (!periodId) return
    if (moved) onStale(periodId)
    else if (agreed) onAgreed(periodId)
  }, [periodId, moved, agreed, onStale, onAgreed])
  const changing =
    monthChangingMessage(bdError) ?? monthChangingMessage(compError) ?? monthChangingMessage(skema.error)
  const failedReads = [
    bdError !== null && 'fordelingen',
    compError !== null && 'advarslerne',
    skema.error !== null && 'skemaet',
  ].filter((name): name is string => name !== false)
  const listed = failedReads.map((name, i) =>
    i === 0 ? name : `${i === failedReads.length - 1 ? ' og ' : ', '}${name}`).join('')
  const notRead = listed.charAt(0).toUpperCase() + listed.slice(1)
  const retry = () => { if (periodId) onRetry(periodId) }

  const overtimeLabel = row.agreement === 'AC' ? 'Merarbejde' : 'Overarbejde'

  // Allocation bars — width relative to the max project hours (fallback: worked).
  const allocations = breakdown?.allocations ?? []
  const barBasis = Math.max(
    breakdown?.worked ?? 0,
    ...allocations.map(a => a.hours),
    0.0001,
  )

  const flex = flexCell(row)
  const imbalance = breakdown?.hasAllocationImbalance ?? false
  const under = breakdown?.underAllocated ?? 0
  const over = breakdown?.overAllocated ?? 0

  // Compliance alerts — warnings + violations both surface as "Advarsel".
  const complianceMessages = compliance
    ? [...(compliance.warnings ?? []), ...(compliance.violations ?? [])].map(v => v.message)
    : []
  // S147 / TASK-14707 — one month-level line for days the rest check could not measure.
  const restNotice = restNotCheckedNotice(compliance)

  // A month that kept changing shows no hours at all here, only the sentence (QUAL-309).
  if (changing) {
    return (
      <td colSpan={9} className={styles.detailCell} id={id}>
        <div className={`${styles.detailAlert} ${styles.detailAlertWarn}`} role="status">
          {changing}{' '}
          <button type="button" className={styles.cancelBtn} onClick={retry}>Prøv igen</button>
        </div>
      </td>
    )
  }

  return (
    <td colSpan={9} className={styles.detailCell} id={id}>
      <div className={styles.detailInner}>
        {/* S125 / TASK-12500 — the summary row is ONE collapsible "Overblik" section. The old
            "SALDI" column label is retired: the section title carries the name, so keeping both
            would say it twice. Folding Overblik hides the balances AND the Fordeling split — they
            are one at-a-glance summary. */}
        <DetailSection
          title="Overblik"
          open={overblikOpen}
          onToggle={onToggleOverblik}
          testId={`toggle-overblik-${row.employeeId}`}
        >
        <div className={styles.detailColumns}>
          {/* Balances — reuses the row figures, NO extra fetch. */}
          <div className={styles.detailCol}>
            <div className={styles.saldiGrid}>
              <div className={styles.saldiCell}>
                <div className={styles.saldiCellLabel}>Flex saldo</div>
                <div className={`${styles.saldiCellValue} ${flex.cls}`} data-testid={`flex-state-${row.employeeId}`}>
                  {flex.text}
                </div>
                {flex.month && <div className={styles.saldiCellLabel}>{flex.month}</div>}
                {/* Why the balance moved: the server's `flexOutcome`, shown only where the flex cell itself shows a recorded balance (state recorded, valid month). A
                    withheld or `none` row shows nothing of it, whatever the member holds. */}
                {flex.month && row.flexOutcome &&
                  flexOutcomeLines(row.flexOutcome).map((line) => (
                    <div key={line} className={styles.saldiCellLabel} data-testid={`flex-outcome-${row.employeeId}`}>
                      {line}
                    </div>
                  ))}
              </div>
              <div className={styles.saldiCell}>
                <div className={styles.saldiCellLabel}>{BALANCE_LABELS.VACATION}</div>
                <div className={styles.saldiCellValue}>
                  {daNumOrWithheld(row.ferieUsed, 0)} / {daNum(row.ferieTotal, 0)} dage
                </div>
              </div>
              <div className={styles.saldiCell}>
                <div className={styles.saldiCellLabel}>Normtimer</div>
                <div className={styles.saldiCellValue}>
                  {daNumOrWithheld(row.normRegistered)} / {daNum(row.normExpected)} t
                </div>
              </div>
              <div className={styles.saldiCell}>
                <div className={styles.saldiCellLabel}>{overtimeLabel}</div>
                <div className={styles.saldiCellValue}>
                  {row.overtime === null ? WITHHELD : `${daNum(row.overtime)} t`}
                </div>
              </div>
            </div>
          </div>

          {/* Fordeling af arbejdstid — lazy breakdown. */}
          <div className={styles.detailCol}>
            <div className={styles.fordelingHead}>
              <span className={styles.detailLabel}>Fordeling af arbejdstid</span>
              {breakdown && (
                <span className={styles.fordelingSum}>
                  {daNum(breakdown.allocated)} / {daNum(breakdown.worked)} t
                </span>
              )}
            </div>
            {bdLoading ? (
              <div className={styles.detailMuted}>Henter fordeling…</div>
            ) : bdError ? (
              <div className={styles.detailMuted}>Kunne ikke hente fordeling</div>
            ) : breakdown ? (
              <div className={styles.fordelingList}>
                {allocations.length === 0 && (
                  <div className={styles.detailMuted}>Ingen fordeling registreret</div>
                )}
                {allocations.map(a => (
                  <div key={a.taskId} className={styles.allocEntry}>
                    <div className={styles.allocLine}>
                      <span className={styles.allocLabel}>{a.taskId}</span>
                      <span className={styles.allocValue}>{daNum(a.hours)} t</span>
                    </div>
                    <div className={styles.allocTrack}>
                      <div
                        className={styles.allocFill}
                        style={{ width: `${Math.min(100, (a.hours / barBasis) * 100)}%` }}
                      />
                    </div>
                  </div>
                ))}
                {/* Ikke fordelt — amber + bold ONLY when the per-day imbalance flags
                    (matches the row chip), muted otherwise. */}
                <div className={`${styles.allocEntry} ${imbalance ? styles.allocImbalance : ''}`}>
                  <div className={styles.allocLine}>
                    <span className={styles.allocLabel}>Ikke fordelt</span>
                    <span className={styles.allocValue}>{daNum(under)} t</span>
                  </div>
                  <div className={styles.allocTrack}>
                    <div
                      className={`${styles.allocFill} ${imbalance ? styles.allocFillImbalance : styles.allocFillMuted}`}
                      style={{ width: `${Math.min(100, (under / barBasis) * 100)}%` }}
                    />
                  </div>
                </div>
              </div>
            ) : null}
          </div>
        </div>
        </DetailSection>

        {/* S150 / TASK-15062 — the manager's flex cap exception for the month on screen (ADR-043 D6).
            This panel opens only for a submitted month (`canExpand`), so the action is offered only
            there (R-5a-160 item 1; HR's screen reaches any month). Inside the panel it does not
            depend on `flexBalanceState`: it is a decision, not a figure. The component offers
            nothing on the leader's own row; the server decides everyone else. */}
        <FlexCapExceptionAction employeeId={row.employeeId} year={year} month={month} />

        {/* Alerts — both allocation alerts gated behind hasAllocationImbalance so
            the detail never contradicts the row chip. */}
        {imbalance && under > 0 && (
          <div className={`${styles.detailAlert} ${styles.detailAlertWarn}`} role="status">
            {daNum(under)} t af {daNum(breakdown?.worked ?? 0)} t er ikke fordelt på projekter.
            Medarbejderen skal fordele hele sin registrerede tid.
          </div>
        )}
        {imbalance && over > 0 && (
          <div className={`${styles.detailAlert} ${styles.detailAlertWarn}`} role="status">
            {daNum(over)} t er fordelt på projekter ud over den registrerede tid.
          </div>
        )}
        {/* Advarsel — compliance, fault-isolated. */}
        {compError ? (
          <div className={`${styles.detailAlert} ${styles.detailAlertWarn}`} role="status">
            Advarsler kunne ikke hentes
          </div>
        ) : compLoading ? null : (
          complianceMessages.map((msg, i) => (
            <div key={i} className={`${styles.detailAlert} ${styles.detailAlertWarn}`} role="status">
              <strong>Advarsel:</strong> {msg}
            </div>
          ))
        )}
        {!compError && !compLoading && restNotice && (
          <div className={`${styles.detailAlert} ${styles.detailAlertInfo}`} role="status">
            {restNotice}
          </div>
        )}
        {/* S127 / TASK-12713 (owner ruling R7) — "Begrundelse for afvisning" USED to render here.
            It was production-dead: R1 withholds `normRegistered` for a REJECTED month and the page
            keys `canExpand` on exactly that field, so this panel cannot open for any row that
            carries a reason. Promoted to row level (see the `rejectionReason` sub-row in the table
            body) rather than duplicated — one field, one render site (S91). Do not re-add it here:
            the row-level site renders whether or not a panel is open, so a copy here could only
            ever be dead or a second source of truth. */}

        {/* S124 / TASK-12403 — the skema is the DEFAULT view: summary above, the full day-by-day
            grid below it, decision buttons after. Approving without seeing which days carried the
            hours is what this ordering prevents — the evidence sits between summary and verdict.
            S125 / TASK-12500 — now collapsible, still open by default. Read-only; the panel only
            renders for a month the employee actually sent. */}
        <DetailSection
          title="Skema"
          open={skemaOpen}
          onToggle={onToggleSkema}
          testId={`toggle-skema-${row.employeeId}`}
        >
          <ManagerSkemaView
            employeeId={row.employeeId}
            year={year}
            month={month}
            data={skema.data}
            loading={skema.loading}
            error={skema.error}
            onRetry={retry}
          />
        </DetailSection>

        {settled && !agreed && row.periodVersion !== null && (
          <div className={`${styles.detailAlert} ${styles.detailAlertWarn}`} role="status">
            {failed ? `${notRead} kunne ikke hentes.` : `${MONTH_CHANGED}.`}{' '}
            <button type="button" className={styles.cancelBtn} onClick={retry}>Prøv igen</button>
          </div>
        )}

        {/* Footer — status line + the large action buttons (parent handlers). */}
        <div className={styles.detailFooter}>
          <div className={styles.detailStatusLine}>
            {meta.isPending ? (
              `Indsendt ${daDate(row.submittedAt)} · lederfrist ${daDayMonth(row.managerDeadline)}`
            ) : row.status === 'APPROVED' ? (
              `Godkendt ${daDate(row.decisionAt)}`
            ) : row.status === 'REJECTED' ? (
              `Afvist ${daDate(row.decisionAt)} · afventer ny indsendelse`
            ) : (
              // No "· kladde" suffix: from the leader's side there is nothing to characterise.
              'Ikke indsendt endnu'
            )}
          </div>
          <div className={styles.detailFooterActions}>
            {meta.isPending && row.periodId ? (
              <>
                <button
                  type="button"
                  className={styles.detailRejectBtn}
                  onClick={() => onReject(row)}
                  disabled={busy || !agreed}
                >
                  Afvis måned
                </button>
                <button
                  type="button"
                  className={styles.detailApproveBtn}
                  onClick={() => onApprove(row)}
                  disabled={busy || !agreed}
                >
                  Godkend måned
                </button>
              </>
            ) : meta.isReopenable && row.periodId && row.payrollExported ? (
              // S90 — the month is sent to lønkørsel: corrections-only, no reopen.
              <span className={styles.exportedBadge} title="Måneden er sendt til lønkørsel og kan ikke genåbnes">
                Sendt til lønkørsel
              </span>
            ) : meta.isReopenable && row.periodId ? (
              <button
                type="button"
                className={styles.detailReopenBtn}
                onClick={() => onReopen(row)}
                disabled={busy || !agreed}
              >
                Genåbn måned
              </button>
            ) : null}
          </div>
        </div>
      </div>
    </td>
  )
}

/**
 * S143 / TASK-14304 — parse the server-confirmed day (`useCalendarToday()`, `yyyy-MM-dd`) into
 * year + 1-based month, for the INITIAL year/month seed only. Owner ruling OQ-1a/1b: the SERVER
 * is the authority on "today," not the browser clock — see `contexts/CalendarContext.tsx`.
 */
function parseTodayYearMonth(today: string): { year: number; month: number } {
  const [y, m] = today.split('-')
  return { year: Number(y), month: Number(m) }
}

export function TeamOversigt() {
  const { orgId } = useAuth()
  const calendarToday = useCalendarToday()
  const [searchParams] = useSearchParams()

  // The initial year/month this view opens on comes from `?year=&month=` when valid, else from the
  // server-confirmed day, not `new Date()` — a wrong device clock/zone must never seed the wrong
  // month here. The address is read once, with the month grid's own checks and per field
  // (SkemaPage); the arrows do not write it back.
  // Year and month are ONE state value so a step is a single pure updater: an updater that calls
  // another setter is double-run by StrictMode and skipped a year at a year boundary.
  const [ym, setYm] = useState(() => {
    const t = parseTodayYearMonth(calendarToday)
    const paramYear = Number(searchParams.get('year'))
    const paramMonth = Number(searchParams.get('month'))
    return {
      year: Number.isInteger(paramYear) && paramYear >= 2000 && paramYear <= 2100 ? paramYear : t.year,
      month: Number.isInteger(paramMonth) && paramMonth >= 1 && paramMonth <= 12 ? paramMonth : t.month,
    }
  })
  const { year, month } = ym

  const { rows, loading, error, refetch } = useTeamOverview(year, month)
  // `refetch` is bound to the month of the render that created it. An approval can end after the
  // leader has changed month, so every reload after a write goes through the current one; an old
  // one would put another month's rows under this month's heading.
  const refetchRef = useRef(refetch)
  useEffect(() => { refetchRef.current = refetch }, [refetch])
  const reload = useCallback(() => refetchRef.current(), [])
  // The month on screen now, for a message about an approval that ended after a change of month.
  const shownMonthRef = useRef('')
  useEffect(() => { shownMonthRef.current = formatMonthLabel(year, month).toLowerCase() }, [year, month])
  const forMonth = (runMonthLabel: string) =>
    runMonthLabel === shownMonthRef.current ? '' : ` for ${runMonthLabel}`

  // Toolbar / view state
  const [search, setSearch] = useState('')
  const [filter, setFilter] = useState<FilterKey>('alle')
  const [sortKey, setSortKey] = useState<SortKey>('status')
  const [sortDir, setSortDir] = useState<SortDir>('asc')
  // Ticks are keyed by periodId and hold the version ticked: a month sent again is not ticked.
  const [selected, setSelected] = useState<Record<string, number>>({})

  // Accordion: the expanded employeeId (one open at a time; null = all closed).
  const [expanded, setExpanded] = useState<string | null>(null)
  // S125 / TASK-12500 — the detail panel's two section folds. Deliberately PAGE-level, not per row:
  // the panel unmounts when a row collapses, so per-row state would reset on every expand. Here it
  // is SESSION-STICKY — fold Overblik once while reviewing twenty people and it stays folded — and
  // both default OPEN, so pressing an employee shows everything until you say otherwise.
  const [overblikOpen, setOverblikOpen] = useState(true)
  const [skemaOpen, setSkemaOpen] = useState(true)
  // Refs to the per-row toggle buttons so Escape can return focus to the toggle.
  const toggleRefs = useRef<Record<string, HTMLButtonElement | null>>({})

  // Reject dialog state
  const [rejectTarget, setRejectTarget] = useState<TeamOverviewRow | null>(null)
  const [rejectReason, setRejectReason] = useState('')
  const [rejecting, setRejecting] = useState(false)

  // Per-action busy + toast. One single action at a time; a reject stays out when its dialog is
  // cancelled, so writes are counted.
  const [writesOut, setWritesOut] = useState(0)
  // "Prøv igen" in the panel: a new number is a new panel, so its three reads are made again.
  const [panelReads, setPanelReads] = useState(0)
  const [toast, setToast] = useState<string | null>(null)
  const toastTimer = useRef<ReturnType<typeof setTimeout>>(undefined)

  // Bulk state; `failures` also holds a single action's, until closed or the next action.
  const [bulkRunning, setBulkRunning] = useState(false)
  const [failures, setFailures] = useState<Failures | null>(null)

  // One automatic reload per month whose panel reads disagree with its row; after that the panel
  // says so and waits for "Prøv igen", so a month that keeps moving cannot loop.
  const reloadedForRef = useRef(new Set<string>())
  const handleStale = useCallback((periodId: string) => {
    if (reloadedForRef.current.has(periodId)) return
    reloadedForRef.current.add(periodId)
    void reload()
  }, [reload])
  const handleAgreed = useCallback((periodId: string) => { reloadedForRef.current.delete(periodId) }, [])
  // The person asked: the panel reads again, and may reload the list once more if it still disagrees.
  const handleRetry = useCallback((periodId: string) => {
    reloadedForRef.current.delete(periodId)
    setPanelReads(n => n + 1)
  }, [])
  const writing = writesOut > 0 || bulkRunning

  // After each load: a tick goes when its month is no longer waiting for approval (so a month
  // reopened and sent again is not already ticked), and an "unknown" line goes when the month
  // turns out to be approved.
  useEffect(() => {
    const pending = new Set(rows.filter(r => statusMeta(r.status).isPending).map(r => r.periodId))
    setSelected(prev => {
      const kept = Object.entries(prev).filter(([id]) => pending.has(id))
      return kept.length === Object.keys(prev).length ? prev : Object.fromEntries(kept)
    })
    const approved = new Set(rows.filter(r => r.status === 'APPROVED').map(r => r.periodId))
    setFailures(prev => {
      if (!prev || prev.verb !== 'godkende') return prev
      const items = prev.items.filter(i => !(i.outcome === 'unknown' && approved.has(i.periodId)))
      if (items.length === prev.items.length) return prev
      return items.length > 0 ? { ...prev, items } : null
    })
  }, [rows])

  const showToast = useCallback((message: string) => {
    clearTimeout(toastTimer.current)
    setToast(message)
    toastTimer.current = setTimeout(() => setToast(null), 4000)
  }, [])
  useEffect(() => () => clearTimeout(toastTimer.current), [])

  // Ticks belong to the month on screen: a change of month drops them.
  const goPrevMonth = useCallback(() => {
    setSelected({})
    setYm(p => (p.month === 1 ? { year: p.year - 1, month: 12 } : { year: p.year, month: p.month - 1 }))
  }, [])
  const goNextMonth = useCallback(() => {
    setSelected({})
    setYm(p => (p.month === 12 ? { year: p.year + 1, month: 1 } : { year: p.year, month: p.month + 1 }))
  }, [])

  // ── KPIs (FULL team, unfiltered) ───────────────────────────────────────────
  const kpiAfventer = rows.filter(r => statusMeta(r.status).isPending).length
  const kpiAdvarsler = rows.filter(hasMark).length
  const kpiGodkendt = rows.filter(r => r.status === 'APPROVED').length
  const kpiFravaer = rows.filter(r => r.awayToday).length
  // S124 / TASK-12402 — Norm-opfyldelse averages ONLY rows the employee actually sent. Averaging
  // over the whole team would re-leak the withheld hours in aggregate form (a single draft row's
  // registrations, recoverable from the team %), and would also drag the figure down with rows
  // that have no reportable number at all. Denominator = the rows counted, not the team size.
  // An all-draft team (every month starts that way) has NOTHING to average. Rendering 0% there
  // would state that the team registered nothing — the same fabricated-zero lie as "0,0 t".
  const normRows = rows.filter(r => r.normRegistered !== null)
  const kpiNorm: number | null = normRows.length > 0
    ? Math.round(normRows.reduce((s, r) => s + (r.normExpected > 0 ? r.normRegistered! / r.normExpected : 0), 0) / normRows.length * 100)
    : null

  // ── Filter + sort ──────────────────────────────────────────────────────────
  const view = useMemo(() => {
    const q = search.trim().toLowerCase()
    const filtered = rows.filter(r => {
      if (q && !`${r.displayName} ${r.employeeId}`.toLowerCase().includes(q)) return false
      if (filter === 'afventer') return statusMeta(r.status).isPending
      if (filter === 'godkendt') return r.status === 'APPROVED'
      if (filter === 'advarsel') return hasMark(r)
      return true
    })
    const dir = sortDir === 'asc' ? 1 : -1
    return [...filtered].sort((a, b) => {
      let av: number | string
      let bv: number | string
      if (sortKey === 'navn') { av = a.displayName; bv = b.displayName }
      else if (sortKey === 'status') { av = statusMeta(a.status).rank; bv = statusMeta(b.status).rank }
      else if (sortKey === 'norm') {
        // A withheld figure sorts BELOW every real ratio (-1), so un-submitted rows group at one
        // end deterministically instead of masquerading as 0% fulfilment.
        av = a.normRegistered === null ? -1 : a.normExpected > 0 ? a.normRegistered / a.normExpected : 0
        bv = b.normRegistered === null ? -1 : b.normExpected > 0 ? b.normRegistered / b.normExpected : 0
      } else {
        // Flex can legitimately be negative, so a withheld balance sorts at -Infinity rather than
        // at a magic number a real balance could collide with.
        av = a.flexBalance ?? Number.NEGATIVE_INFINITY
        bv = b.flexBalance ?? Number.NEGATIVE_INFINITY
      }
      if (av < bv) return -1 * dir
      if (av > bv) return 1 * dir
      return 0
    })
  }, [rows, search, filter, sortKey, sortDir])

  // ── Bulk selection (visible pending only) ──────────────────────────────────
  // Only rows on screen count: a ticked row hidden by the search or a filter is neither counted
  // nor approved, and the button's number is the number sent.
  const pendingVisible = view.filter(r => statusMeta(r.status).isPending && r.periodId && r.periodVersion !== null)
  const isTicked = (r: TeamOverviewRow) => r.periodId !== null && selected[r.periodId] === r.periodVersion
  const allChecked = pendingVisible.length > 0 && pendingVisible.every(isTicked)
  const tickedVisible = pendingVisible.filter(isTicked)

  const toggleAll = () => {
    setSelected(prev => {
      const next = { ...prev }
      pendingVisible.forEach(r => {
        if (allChecked) delete next[r.periodId!]
        else next[r.periodId!] = r.periodVersion!
      })
      return next
    })
  }
  const toggleOne = (row: TeamOverviewRow) => {
    if (isTicked(row)) clearSelection(row.periodId!)
    else setSelected(prev => ({ ...prev, [row.periodId!]: row.periodVersion! }))
  }
  const clearSelection = (periodId: string) => {
    setSelected(prev => { const next = { ...prev }; delete next[periodId]; return next })
  }

  const sortBy = (k: SortKey) => {
    setSortDir(prev => (sortKey === k && prev === 'asc' ? 'desc' : 'asc'))
    setSortKey(k)
  }
  const arrow = (k: SortKey) => (sortKey === k ? (sortDir === 'asc' ? ' ↑' : ' ↓') : '')

  // ── Accordion expand/collapse (one open at a time) ─────────────────────────
  const toggleExpand = useCallback((employeeId: string) => {
    setExpanded(prev => (prev === employeeId ? null : employeeId))
  }, [])

  // Escape collapses the open row and returns focus to its toggle button.
  useEffect(() => {
    if (!expanded) return
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        // A dialog (the flex cap exception's confirm step) owns Escape. defaultPrevented: Radix
        // handles Escape in a capture-phase listener and closes the dialog, which React flushes
        // before this bubble-phase listener runs, so the dialog is already gone from the DOM.
        // The open-dialog check: mid-write the dialog stays open and a disabled button drops focus
        // to <body>, so e.target cannot say it is a dialog's Escape.
        if (e.defaultPrevented || document.querySelector('[role="dialog"]')) return
        const id = expanded
        setExpanded(null)
        // Return focus to the toggle after the row collapses.
        toggleRefs.current[id]?.focus()
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [expanded])

  // ── The three writes ───────────────────────────────────────────────────────
  // Each sends the version of the month that was shown (If-Match; QUAL-309). Nothing is sent again
  // by itself. A thrown error is reported as unknown, like no answer.
  const write = useCallback(async (
    row: TeamOverviewRow, verb: Verb, reason = '',
  ): Promise<ApproveResult> => {
    if (!row.periodId || row.periodVersion === null) return { outcome: 'error', reason: 'måneden er ikke indsendt' }
    const params = { path: { periodId: row.periodId } }
    const ifMatch = formatVersionAsIfMatch(row.periodVersion)
    try {
      const result = verb === 'godkende'
        ? await apiFetchWithEtag('/api/approval/{periodId}/approve', { method: 'POST', params, ifMatch })
        : verb === 'afvise'
          ? await apiFetchWithEtag('/api/approval/{periodId}/reject', { method: 'POST', params, ifMatch, body: { reason } })
          : await apiFetchWithEtag('/api/approval/{periodId}/reopen', { method: 'POST', params, ifMatch, body: { reason } })
      if (result.ok) return { outcome: 'approved' }
      return {
        outcome: result.status === 409 || result.status === 412 ? 'conflict' : result.status === 0 || result.status >= 500 ? 'unknown' : 'error',
        reason: refusalReason(result.status, result.error, verb),
      }
    } catch {
      return { outcome: 'unknown', reason: refusalReason(0, '', verb) }
    }
  }, [])

  const fail = (row: TeamOverviewRow, verb: Verb, monthName: string, result: { outcome: 'conflict' | 'error' | 'unknown'; reason: string }) =>
    setFailures({ monthLabel: monthName, verb, items: [{ periodId: row.periodId!, name: row.displayName, ...result }] })

  const handleApprove = async (row: TeamOverviewRow) => {
    if (!row.periodId) return
    setWritesOut(n => n + 1)
    setFailures(null)
    const runMonthLabel = formatMonthLabel(year, month).toLowerCase()
    try {
      const result = await write(row, 'godkende')
      if (result.outcome === 'approved') {
        clearSelection(row.periodId)
        showToast(`${row.displayName} godkendt${forMonth(runMonthLabel)}.`)
      } else {
        fail(row, 'godkende', runMonthLabel, result)
      }
      if (result.outcome !== 'error') await reload()
    } finally {
      setWritesOut(n => n - 1)
    }
  }

  // ── Reject (kit Radix Dialog, required reason) ─────────────────────────────
  const openReject = (row: TeamOverviewRow) => {
    setRejectTarget(row)
    setRejectReason('')
    setRejecting(false)
  }
  const closeReject = () => {
    setRejectTarget(null)
    setRejectReason('')
    setRejecting(false)
  }

  const handleReject = async () => {
    // The row as it was when the dialog opened, with its version.
    const target = rejectTarget
    if (!target?.periodId) return
    setRejecting(true)
    setWritesOut(n => n + 1)
    setFailures(null)
    const runMonthLabel = formatMonthLabel(year, month).toLowerCase()
    try {
      const result = await write(target, 'afvise', rejectReason.trim())
      if (result.outcome === 'approved') {
        clearSelection(target.periodId)
        showToast(`${target.displayName} afvist${forMonth(runMonthLabel)}.`)
      } else {
        fail(target, 'afvise', runMonthLabel, result)
      }
      closeReject()
      if (result.outcome !== 'error') await reload()
    } finally {
      setWritesOut(n => n - 1)
    }
  }

  // ── Reopen (leader+; S89 Phase 1 — was LocalHR+) ───────────────────────────
  const handleReopen = async (row: TeamOverviewRow) => {
    if (!row.periodId) return
    setWritesOut(n => n + 1)
    setFailures(null)
    const runMonthLabel = formatMonthLabel(year, month).toLowerCase()
    try {
      const result = await write(row, 'genåbne', 'Genåbnet af leder')
      if (result.outcome === 'approved') {
        showToast(`${row.displayName} genåbnet${forMonth(runMonthLabel)}.`)
      } else {
        fail(row, 'genåbne', runMonthLabel, result)
      }
      if (result.outcome !== 'error') await reload()
    } finally {
      setWritesOut(n => n - 1)
    }
  }

  // ── Bulk approve (FE loop of the hardened single-approve, sequential) ───────
  const handleBulkApprove = async () => {
    const targets = tickedVisible
    if (targets.length === 0) return
    // The month the leader pressed the button on; the screen may show another when the loop ends.
    const runMonthLabel = formatMonthLabel(year, month).toLowerCase()
    setBulkRunning(true)
    setFailures(null)
    const failed: Failures['items'] = []
    const succeeded: string[] = []
    try {
      for (const row of targets) {
        // Sequential by design (same tree advisory lock) — do NOT parallelize.
        const result = await write(row, 'godkende')
        if (result.outcome === 'approved') {
          succeeded.push(row.periodId!)
        } else {
          // The row stays ticked while its version is unchanged, so it can be retried.
          failed.push({ periodId: row.periodId!, name: row.displayName, reason: result.reason, outcome: result.outcome })
        }
      }
    } finally {
      setBulkRunning(false)
    }
    // Clear selection of the succeeded rows.
    setSelected(prev => {
      const next = { ...prev }
      succeeded.forEach(id => { delete next[id] })
      return next
    })
    setFailures(failed.length > 0 ? { monthLabel: runMonthLabel, verb: 'godkende', items: failed } : null)
    if (succeeded.length > 0) showToast(`${succeeded.length} godkendt${forMonth(runMonthLabel)}`)
    await reload()
  }

  const isEmpty = view.length === 0
  const monthLabel = formatMonthLabel(year, month)
  const teamCount = rows.length

  const filterDef: { key: FilterKey; label: string; count: number }[] = [
    { key: 'alle', label: 'Alle', count: rows.length },
    { key: 'afventer', label: 'Afventer', count: kpiAfventer },
    { key: 'godkendt', label: 'Godkendt', count: kpiGodkendt },
    { key: 'advarsel', label: 'Advarsel', count: kpiAdvarsler },
  ]

  return (
    <div className={styles.page}>
      {/* Page header */}
      <div className={styles.pageHeader}>
        <div>
          <h2 className={styles.title}>Teamoversigt</h2>
          <p className={styles.subline}>
            {orgId ? `${orgId} · ` : ''}{teamCount} medarbejdere
          </p>
        </div>
        <div className={styles.monthStepper}>
          <button type="button" className={styles.stepperBtn} onClick={goPrevMonth}>
            &larr; Forrige
          </button>
          <span className={styles.stepperLabel} data-testid="month-label">{monthLabel}</span>
          <button type="button" className={styles.stepperBtn} onClick={goNextMonth}>
            Næste &rarr;
          </button>
        </div>
      </div>

      {toast && (
        <div className={styles.alertSuccess} role="status">
          {toast}
        </div>
      )}

      {failures && (
        <Alert variant="error" onDismiss={() => setFailures(null)}>
          {[
            { heading: `Kunne ikke ${failures.verb}`, items: failures.items.filter(i => i.outcome !== 'unknown') },
            { heading: 'Ukendt resultat', items: failures.items.filter(i => i.outcome === 'unknown') },
          ].filter(group => group.items.length > 0).map(group => (
            <Fragment key={group.heading}>
              {group.heading} for {failures.monthLabel}:
              <ul>
                {group.items.map(item => (
                  <li key={item.periodId}>{item.name}: {item.reason}</li>
                ))}
              </ul>
            </Fragment>
          ))}
        </Alert>
      )}

      {/* KPI band */}
      <div className={styles.kpiBand}>
        <div className={`${styles.kpiCard} ${styles.kpiCardPrimary}`}>
          <p className={styles.kpiLabel}>Afventer din godkendelse</p>
          <p className={`${styles.kpiValue} ${styles.kpiValuePrimary}`}>{kpiAfventer}</p>
        </div>
        <div className={styles.kpiCard}>
          <p className={styles.kpiLabel}>Advarsler</p>
          <p className={`${styles.kpiValue} ${kpiAdvarsler > 0 ? styles.kpiValueWarning : ''}`}>{kpiAdvarsler}</p>
        </div>
        <div className={styles.kpiCard}>
          {/* The tile changed meaning: it now covers only the rows that were actually sent, so it
              says so rather than silently averaging a different population than before. */}
          <p className={styles.kpiLabel}>
            Norm-opfyldelse
            {rows.length > 0 && (
              <span className={styles.kpiSuffix}> · {normRows.length} af {rows.length} indsendt</span>
            )}
          </p>
          <p className={styles.kpiValue} data-testid="kpi-norm-value">
            {kpiNorm === null ? WITHHELD : <>{kpiNorm}<span className={styles.kpiSuffix}>%</span></>}
          </p>
        </div>
        <div className={styles.kpiCard}>
          <p className={styles.kpiLabel}>Fravær i dag</p>
          <p className={styles.kpiValue}>{kpiFravaer}</p>
        </div>
        <div className={styles.kpiCard}>
          <p className={styles.kpiLabel}>Godkendt</p>
          <p className={styles.kpiValue}>{kpiGodkendt}<span className={styles.kpiSuffix}> / {teamCount}</span></p>
        </div>
      </div>

      {/* Toolbar */}
      <div className={styles.toolbar}>
        <input
          className={styles.search}
          value={search}
          onChange={e => setSearch(e.target.value)}
          placeholder="Søg medarbejder…"
          aria-label="Søg medarbejder"
        />
        <div className={styles.chips}>
          {filterDef.map(f => (
            <button
              key={f.key}
              type="button"
              className={`${styles.chip} ${filter === f.key ? styles.chipActive : ''}`}
              onClick={() => setFilter(f.key)}
              aria-pressed={filter === f.key}
            >
              {f.label} <span className={styles.chipCount}>{f.count}</span>
            </button>
          ))}
        </div>
        <div className={styles.toolbarSpacer} />
        {(bulkRunning || tickedVisible.length > 0) && (
          <button
            type="button"
            className={styles.bulkBtn}
            onClick={handleBulkApprove}
            disabled={writing || loading}
          >
            {bulkRunning ? 'Godkender…' : `Godkend ${tickedVisible.length} valgte`}
          </button>
        )}
      </div>

      {/* Table */}
      <div className={styles.tableCard}>
        {error ? (
          <div className={styles.alert} role="alert">{error}</div>
        ) : loading ? (
          <div className={styles.emptyTable}>Henter teamoversigt…</div>
        ) : (
          <table className={styles.table}>
            <thead>
              <tr className={styles.headRow}>
                <th className={styles.checkboxCell}>
                  <input
                    type="checkbox"
                    checked={allChecked}
                    onChange={toggleAll}
                    disabled={pendingVisible.length === 0}
                    aria-label="Vælg alle"
                  />
                </th>
                <th className={styles.sortable} onClick={() => sortBy('navn')}>Medarbejder{arrow('navn')}</th>
                <th>Overenskomst</th>
                <th className={styles.sortable} onClick={() => sortBy('status')}>Status{arrow('status')}</th>
                <th className={styles.sortable} onClick={() => sortBy('norm')}>Norm / registreret{arrow('norm')}</th>
                <th className={`${styles.sortable} ${styles.right}`} onClick={() => sortBy('flex')}>Flex{arrow('flex')}</th>
                <th>{BALANCE_LABELS.VACATION}</th>
                <th>Advarsler</th>
                <th className={styles.handlingHead}>Handling</th>
              </tr>
            </thead>
            <tbody>
              {view.map(row => {
                const meta = statusMeta(row.status)
                const flexTd = flexCell(row)
                // null ⇒ withheld (not sent): no ratio, so no progress bar — a bar at 0% would
                // read as "registered nothing this month".
                const ratio = row.normRegistered === null
                  ? null
                  : row.normExpected > 0 ? row.normRegistered / row.normExpected : 0
                const barColor = ratio === null
                  ? ''
                  : ratio >= 1 ? styles.barGreen : ratio >= 0.95 ? styles.barInfo : styles.barWarn
                const checked = isTicked(row)
                const lostRace = !!failures?.items.some(f => f.outcome === 'conflict' && f.periodId === row.periodId)
                // Expandable only when there is a sent period to inspect. Keyed on the withheld
                // marker, so it can never drift from what the server actually released.
                const canExpand = row.normRegistered !== null
                const isExpanded = canExpand && expanded === row.employeeId
                const detailId = `team-detail-${row.employeeId}`
                // S127 / TASK-12713 — owner ruling R7. The rejection reason is the leader's own
                // PAST DECISION, not the month's in-progress content, so R1 does not withhold it:
                // the server still serves `rejectionReason` on a REJECTED row. But its only render
                // site sat INSIDE the detail panel, and `canExpand` above is keyed on one of the
                // five figures R1 withholds — so for exactly the rows that carry a reason the
                // panel can no longer open and that branch was production-dead (found by
                // TASK-12707). It is read here instead, at row level, OUTSIDE `isExpanded`.
                //
                // `canExpand` is deliberately NOT relaxed to rescue the old site: re-opening the
                // panel for a rejected row would hand back all five withheld figures and partially
                // undo R1. Nothing on this sub-row reads a withheld field — only `status` and
                // `rejectionReason`, both of which the server still sends.
                const rejectionReason = row.status === 'REJECTED' ? row.rejectionReason : null
                return (
                  <Fragment key={row.employeeId}>
                    {/* The whole-row click is gated on `canExpand` alongside the chevron. Left
                        ungated it was a dead affordance (pointer cursor + hover on a row that
                        cannot open — the S91 discipline) AND actively harmful: it set `expanded`
                        to an id that can never render, silently COLLAPSING whichever row was
                        open, and armed the Escape handler on an id with no toggleRef. */}
                    <tr
                      className={`${styles.bodyRow} ${canExpand ? styles.clickableRow : ''} ${checked || isExpanded ? styles.rowSelected : ''} ${rejectionReason ? styles.rowWithReason : ''}`}
                      data-testid={`team-row-${row.employeeId}`}
                      onClick={canExpand ? () => toggleExpand(row.employeeId) : undefined}
                    >
                      {/* stopPropagation: checkbox cell must not toggle the row. */}
                      <td className={styles.checkboxCell} onClick={e => e.stopPropagation()}>
                        <input
                          type="checkbox"
                          checked={checked}
                          onChange={() => { if (row.periodId) toggleOne(row) }}
                          disabled={!meta.isPending || !row.periodId || row.periodVersion === null}
                          aria-label={`Vælg ${row.displayName}`}
                        />
                      </td>
                      <td>
                        {/* S124 / TASK-12402 — NO expander on a row the employee has not sent. The
                            detail panel's whole purpose is the un-submitted content: withheld
                            Normtimer/overtid, plus a LAZY fetch of "Fordeling af arbejdstid" (the
                            per-task hour split) and the compliance warnings. Rendering a chevron
                            that opens a panel with nothing legitimate in it would also fire two
                            requests per row for data the manager may not read. */}
                        {canExpand ? (
                          <button
                            type="button"
                            ref={el => { toggleRefs.current[row.employeeId] = el }}
                            className={styles.chevronBtn}
                            aria-expanded={isExpanded}
                            aria-controls={isExpanded ? detailId : undefined}
                            aria-label={`${isExpanded ? 'Skjul' : 'Vis'} detaljer for ${row.displayName}`}
                            onClick={e => { e.stopPropagation(); toggleExpand(row.employeeId) }}
                          >
                            <span className={`${styles.chevron} ${isExpanded ? styles.chevronOpen : ''}`}>▸</span>
                          </button>
                        ) : (
                          <span className={styles.chevronBtn} aria-hidden="true" />
                        )}
                        <span className={styles.empName}>{row.displayName}</span>
                        <span className={styles.empId}>{row.employeeId}</span>
                      </td>
                      <td className={styles.secondary}>{row.agreement}</td>
                      <td>
                        <span className={`${styles.badge} ${meta.badgeClass}`}>{meta.label}</span>
                      </td>
                      <td className={styles.nowrap}>
                        <div>{daNumOrWithheld(row.normRegistered)} / {daNum(row.normExpected)} t</div>
                        {ratio !== null && (
                          <div className={styles.barTrack}>
                            <div
                              className={`${styles.barFill} ${barColor}`}
                              style={{ width: `${Math.min(100, Math.round(ratio * 100))}%` }}
                            />
                          </div>
                        )}
                      </td>
                      <td className={`${styles.right} ${styles.flexCell} ${flexTd.cls}`}>
                        {flexTd.text}
                        {/* The month is VISIBLE text (a title tooltip is invisible to keyboard and touch). */}
                        {flexTd.month && <div className={styles.secondary} data-testid={`flex-month-${row.employeeId}`}>{flexTd.month}</div>}
                      </td>
                      {/* The QUOTA stays (a standing entitlement, the honest denominator); only the
                          USED count is withheld — it moves the moment the employee drafts a day off. */}
                      <td className={styles.secondary}>
                        {daNumOrWithheld(row.ferieUsed, 0)} / {daNum(row.ferieTotal, 0)} dage
                      </td>
                      <td>
                        {row.hasWarning && (
                          <span className={styles.warnChip} title="Manglende fordeling på projekter">
                            Manglende fordeling
                          </span>
                        )}
                        {blankCount(row) > 0 && (
                          <span className={styles.warnChip}>
                            {blankCount(row)} {blankCount(row) === 1 ? 'tom dag' : 'tomme dage'}
                          </span>
                        )}
                        {!hasMark(row) && <span className={styles.emDash}>—</span>}
                      </td>
                      {/* stopPropagation: Handling cell must not toggle the row. */}
                      <td className={styles.handlingCell} onClick={e => e.stopPropagation()}>
                        {meta.isPending && row.periodId ? (
                          <div className={styles.handlingActions}>
                            <button
                              type="button"
                              className={styles.approveBtn}
                              onClick={() => handleApprove(row)}
                              disabled={writing || row.periodVersion === null}
                            >
                              Godkend
                            </button>
                            <button
                              type="button"
                              className={styles.rejectBtn}
                              onClick={() => openReject(row)}
                              disabled={writing || row.periodVersion === null}
                            >
                              Afvis
                            </button>
                            {lostRace && <span className={styles.outcomeConflict}>Ændret</span>}
                          </div>
                        ) : meta.isReopenable && row.periodId && row.payrollExported ? (
                          // S90 — the month is sent to lønkørsel: corrections-only, no reopen.
                          <span className={styles.exportedBadge} title="Måneden er sendt til lønkørsel og kan ikke genåbnes">
                            Sendt til lønkørsel
                          </span>
                        ) : meta.isReopenable && row.periodId ? (
                          <button
                            type="button"
                            className={styles.reopenBtn}
                            onClick={() => handleReopen(row)}
                            disabled={writing || row.periodVersion === null}
                          >
                            Genåbn
                          </button>
                        ) : row.status === 'REJECTED' && row.periodId ? (
                          // S91 — a rejected month is not reopenable (the employee re-submits);
                          // no dead Genåbn button. The Status column already shows "Afvist".
                          <span className={styles.notSubmitted}>Afventer ny indsendelse</span>
                        ) : (
                          // S124 / TASK-12402 — the Status badge now READS "Ikke indsendt", so
                          // repeating it here said the same thing twice across two columns. There is
                          // no action to offer either, so the Handling cell is simply empty.
                          <span className={styles.notSubmitted} aria-hidden="true">{WITHHELD}</span>
                        )}
                      </td>
                    </tr>
                    {/* The reason strip. Rendered from the row map, not from the panel, so it is
                        on screen with everything collapsed; the row above drops its own bottom
                        border (`rowWithReason`) so the two read as one unit. */}
                    {rejectionReason && (
                      <tr className={styles.reasonRow} data-testid={`team-rejection-${row.employeeId}`}>
                        <td className={styles.checkboxCell} />
                        <td colSpan={8} className={styles.reasonCell}>
                          <div className={styles.reasonInner}>
                            <span className={styles.reasonLabel}>Begrundelse for afvisning:</span>{' '}
                            {rejectionReason}
                          </div>
                        </td>
                      </tr>
                    )}
                    {isExpanded && (
                      <tr className={styles.detailRow} data-testid={`team-detail-row-${row.employeeId}`}>
                        <TeamRowDetail
                          // A new version of the row is a new panel: all three reads are made again, also
                          // when the list's reload is too quick to take the table down.
                          key={`${row.periodId}:${row.periodVersion}:${panelReads}`}
                          onStale={handleStale}
                          onAgreed={handleAgreed}
                          onRetry={handleRetry}
                          id={detailId}
                          row={row}
                          year={year}
                          month={month}
                          busy={writing}
                          onApprove={handleApprove}
                          onReject={openReject}
                          onReopen={handleReopen}
                          overblikOpen={overblikOpen}
                          skemaOpen={skemaOpen}
                          onToggleOverblik={() => setOverblikOpen(o => !o)}
                          onToggleSkema={() => setSkemaOpen(o => !o)}
                        />
                      </tr>
                    )}
                  </Fragment>
                )
              })}
            </tbody>
          </table>
        )}
        {!loading && !error && isEmpty && (
          <div className={styles.emptyTable}>Ingen medarbejdere matcher søgningen.</div>
        )}
      </div>

      {/* Reject dialog (kit Radix Dialog, required reason) */}
      <Dialog
        open={rejectTarget !== null}
        onOpenChange={next => { if (!next) closeReject() }}
        title="Afvis måned"
        description={
          rejectTarget
            ? `Du er ved at afvise ${rejectTarget.displayName}s registrering for ${monthLabel}. Medarbejderen kan herefter rette og indsende måneden igen.`
            : undefined
        }
      >
        {rejectTarget && (
          <>
            <label className={styles.dialogLabel} htmlFor="reject-reason">
              Begrundelse
            </label>
            <textarea
              id="reject-reason"
              className={styles.dialogTextarea}
              rows={3}
              maxLength={1000}
              value={rejectReason}
              onChange={e => setRejectReason(e.target.value)}
              placeholder="Skriv en kort begrundelse til medarbejderen…"
              required
              aria-required="true"
              aria-describedby="reject-reason-hint"
              autoFocus
            />
            <p id="reject-reason-hint" className={styles.dialogHint}>En begrundelse er påkrævet.</p>
            <div className={styles.dialogActions}>
              <button type="button" className={styles.cancelBtn} onClick={closeReject}>
                Annullér
              </button>
              <button
                type="button"
                className={styles.confirmRejectBtn}
                onClick={handleReject}
                disabled={rejecting || !rejectReason.trim()}
              >
                {rejecting ? 'Afviser…' : 'Afvis måned'}
              </button>
            </div>
          </>
        )}
      </Dialog>
    </div>
  )
}

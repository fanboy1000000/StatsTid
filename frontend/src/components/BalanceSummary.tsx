// S72 / TASK-7205 — the 4-card balance strip (design_handoff_skema README §2 +
// solA.jsx BalancePanel). EXACTLY four cards — Flex saldo / Ferie / Særlige
// feriedage / Omsorgsdage — per owner ruling D-A (HOURS-FIRST display over the
// day-denominated authoritative record). The old Normtimer / Merarbejde /
// dynamic additional-entitlement cards are REMOVED (SPRINT-72 R10 — recorded
// information relocation; those balances remain on Årsoversigt).
//
// Sourcing is HYBRID (R10 / Reviewer W3): the headline saldi come from
// `/summary` (the `data` prop); everything month-scoped — the Flex card's
// "Denne måned", the day-norm scalar ("Dagsnorm ultimo"), and the "Afholdt i <måned>" usage — arrives
// as props the PAGE derives from the month GET (one source; the Flex value uses
// the R2 arithmetic so it reconciles with the grid's Diff total by
// construction). This component performs NO fetching and NO norm math beyond
// the D-A display conversion days × fullDayNormAtMonthEnd.
//
// D-A fail-soft pin: when `fullDayNormAtMonthEnd` is null (no dated profile /
// ANNUAL_ACTIVITY) the hours headline renders an em-dash while the DAYS value
// still shows — the cards never invent a norm client-side (Step-0b B1).
import type { BalanceSummary as BalanceSummaryData } from '../hooks/useBalanceSummary'
import type { MonthAbsenceUsage } from '../hooks/useBalanceSummary'
import { DANISH_MONTHS, NO_SETTLED_MONTH, formatDanishNumber, formatYearMonthWord } from '../lib/locale'
import { BALANCE_LABELS } from '../lib/entitlementConstants'
import styles from './BalanceSummary.module.css'

interface BalanceSummaryProps {
  /** `/summary` — the headline saldi (R10 HYBRID). */
  data: BalanceSummaryData | null
  loading: boolean
  /** The viewed month (1–12) — names the "Afholdt i <måned>" sub-line. */
  month: number
  /** Month-GET-derived flex delta (R2 arithmetic — equals the grid's Diff
      total by construction). Null while month data is unavailable. */
  monthFlexDelta: number | null
  /** The served D-A norm scalar (month GET). Null → hours headline em-dash. */
  fullDayNormAtMonthEnd: number | null
  /** Per-absence-type served month usage (hours Σ; days Σ skipping null
      feriedage rows — R10). */
  monthAbsenceUsage: ReadonlyMap<string, MonthAbsenceUsage>
}

const EM_DASH = '—'

/** The recorded month's flex outcome as the server serves it (`flexOutcome`; null = nothing recorded). */
export type FlexOutcomeData = NonNullable<BalanceSummaryData['flexOutcome']>

function danishLongDate(iso: string): string {
  return new Date(`${iso}T00:00:00Z`).toLocaleDateString('da-DK', {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  })
}

const shows = (n: number | null): n is number => n !== null && Math.round(n * 10) / 10 > 0

/** Why the recorded month's balance moved, one Danish sentence per fact, shared by the employee's
    balance card and the leader's team overview (the server serves the same `flexOutcome` to both).
    Every figure shows only when it is a number above 0 at the screen's one decimal (a figure that rounds to 0,0 is not a line): the removed hours key on `capRemovedHours`
    alone, never on `capState`, which names the month's LAST cap test (a month can hold removed hours
    and still end `WITHIN_CAP`). "Ingen flexgrænse" stands only where no removal shows at the screen's
    one decimal: a removal that rounds to 0,0 is below what the screen can show, and "no cap at the
    month's last test" is still true (S150 R-5a-157). `EXCEPTION` (the month-end test kept hours
    above the cap by a manager's exception, ADR-043 D6) shows its own line whenever that is the
    state, independent of the removed-hours line: an earlier, pre-exit test of the month may also
    have removed hours, so the line says nothing about hours removed elsewhere in the month. A null
    breach is "not measured" and a 0 breach is within the minus cap: neither renders. A leaver's exit
    names the month, never the day (`exitDate` is null for a leaver). */
export function flexOutcomeLines(o: FlexOutcomeData): string[] {
  const lines: string[] = []
  if (o.capState === 'OFF_SCHEME') lines.push('Ikke på flexordning i den afregnede måned')
  if (shows(o.capRemovedHours)) {
    lines.push(
      `Fjernet ved flexgrænsen: ${formatDanishNumber(o.capRemovedHours, 1)} t` +
        (o.capState === 'PAID_1_1' ? ' (flexgrænsen udbetaler timerne 1:1)' : ''),
    )
  } else if (o.capState === 'NO_CAP_CONFIGURED') {
    lines.push('Ingen flexgrænse')
  }
  if (o.capState === 'EXCEPTION') {
    lines.push('Undtagelse fra flexgrænsen: timerne over grænsen blev ikke fjernet ved månedens udgang')
  }
  if (o.exitKind === 'LEAVER') {
    lines.push('Fratrådt: flexsaldoen er gjort op i måneden')
  } else if (o.exitKind === 'LEFT_SCHEME') {
    lines.push(
      o.exitDate !== null
        ? `Udtrådt af flexordningen den ${danishLongDate(o.exitDate)}: flexsaldoen er gjort op`
        : 'Udtrådt af flexordningen i måneden: flexsaldoen er gjort op',
    )
  }
  if (shows(o.exitForfeitedHours)) {
    lines.push(`Bortfaldet ved afregningen: ${formatDanishNumber(o.exitForfeitedHours, 1)} t`)
  }
  if (shows(o.exitDeficitHours)) {
    lines.push(
      `Minus ved afregningen: ${formatDanishNumber(o.exitDeficitHours, 1)} t (noteret, ikke trukket)`,
    )
  }
  if (shows(o.minusCapBreachHours)) {
    lines.push(`Under minusgrænsen med ${formatDanishNumber(o.minusCapBreachHours, 1)} t`)
  }
  if (shows(o.dailyCapExcessHours)) {
    lines.push(
      `Timer over den daglige grænse, ikke talt med: ${formatDanishNumber(o.dailyCapExcessHours, 1)} t`,
    )
  }
  return lines
}


/** Signed 1-decimal Danish hours value ("+4,2" / "-0,1" / "0,0") — matches the
    grid Diff row's formatSignedDiff so the R2 reconciliation is textual too. */
function formatSigned1(v: number): string {
  const s = v.toFixed(1).replace('.', ',')
  return v > 0 ? `+${s}` : s
}

function round1(n: number): number {
  return Math.round(n * 10) / 10
}

const NO_USAGE: MonthAbsenceUsage = { hours: 0, days: 0 }

interface DayCardProps {
  label: string
  /** Available days from `/summary` (entitlement.remaining); null = unknown. */
  remainingDays: number | null
  norm: number | null
  usage: MonthAbsenceUsage
  monthName: string
  /** Vacation earned by the month: the figure counts to the end of the month shown, and says so. */
  atMonthEnd?: boolean
}

/** A D-A hours-first day card: `<days × norm> t tilbage` headline, `<days> dage`
    sub, `Afholdt i <måned> <X,X> t · <Y> dage` month line. */
function DayCard({ label, remainingDays, norm, usage, monthName, atMonthEnd }: DayCardProps) {
  const hours =
    remainingDays !== null && norm !== null ? round1(remainingDays * norm) : null
  return (
    <div className={styles.card}>
      <p className={styles.label}>{label}</p>
      <p className={styles.value}>
        <span className={styles.num}>
          {hours !== null ? formatDanishNumber(hours, 1) : EM_DASH}
        </span>
        <span className={styles.unit}>t tilbage</span>
      </p>
      <p className={styles.sub}>
        {remainingDays !== null
          ? `${formatDanishNumber(remainingDays, 1)} dage`
          : `${EM_DASH} dage`}
        {atMonthEnd ? ' ved månedens udgang, når alt registreret er trukket fra' : ''}
      </p>
      <p className={styles.month}>
        Afholdt i {monthName} <b>{formatDanishNumber(usage.hours, 1)} t</b>
        {' · '}
        {formatDanishNumber(usage.days, 1)} dage
      </p>
    </div>
  )
}

function SkeletonCard() {
  return (
    <div className={styles.skeleton}>
      <div className={styles.skeletonLabel} />
      <div className={styles.skeletonValue} />
    </div>
  )
}

export function BalanceSummary({
  data,
  loading,
  month,
  monthFlexDelta,
  fullDayNormAtMonthEnd,
  monthAbsenceUsage,
}: BalanceSummaryProps) {
  if (loading && !data) {
    return (
      <div className={styles.container}>
        <SkeletonCard />
        <SkeletonCard />
        <SkeletonCard />
        <SkeletonCard />
      </div>
    )
  }

  if (!data) {
    return null
  }

  const monthName = DANISH_MONTHS[month - 1].toLowerCase()
  // A malformed month (contract slip) is null -> the empty state, never a number without its month.
  const settledMonth = formatYearMonthWord(data.flexBalanceMonth)
  // The outcome belongs to the settled month the headline names: shown only beside a shown balance.
  const outcomeLines =
    data.flexBalance !== null && settledMonth !== null && data.flexOutcome
      ? flexOutcomeLines(data.flexOutcome)
      : []

  const remainingFor = (type: string): number | null => {
    const entitlement = data.entitlements?.find((e) => e.type === type)
    if (entitlement) return entitlement.remaining
    // Legacy `/summary` shapes (pre-entitlements) carried vacation as two flat
    // fields — keep the Ferie card alive on them; the other types fail soft.
    if (type === 'VACATION') {
      return data.vacationDaysEntitlement - data.vacationDaysUsed
    }
    return null
  }

  return (
    <div className={styles.container}>
      {/* 1 — Flex saldo: headline from /summary; sub-line LEFT = the month-GET-
          derived delta (R10 HYBRID, R2); sub-line RIGHT = the D-A norm scalar. */}
      <div className={styles.card}>
        <p className={styles.label}>Flex saldo</p>
        {/* S146 / TASK-14608 — the headline is the closing balance of the latest SETTLED
            (paid) month, which can be earlier than the viewed month, so the month is named
            ("pr. september 2026"). No settled month -> words, no number. `flexDelta` is on the
            wire but deliberately NOT rendered. */}
        {data.flexBalance !== null && settledMonth !== null ? (
          <>
            <p className={styles.value}>
              <span
                className={`${styles.num} ${data.flexBalance >= 0 ? styles.pos : styles.neg}`}
              >
                {formatSigned1(data.flexBalance)}
              </span>
              <span className={styles.unit}>t</span>
            </p>
            <p className={styles.month} data-testid="flex-balance-month">
              pr. {settledMonth}
            </p>
          </>
        ) : (
          <p className={styles.month} data-testid="flex-balance-none">
            {NO_SETTLED_MONTH}
          </p>
        )}
        {outcomeLines.length > 0 && (
          <div data-testid="flex-outcome">
            {outcomeLines.map((line) => (
              <p key={line} className={styles.sub}>
                {line}
              </p>
            ))}
          </div>
        )}
        <p className={`${styles.month} ${styles.monthRow}`}>
          <span>
            Denne måned{' '}
            <b
              className={
                monthFlexDelta !== null && monthFlexDelta < 0 ? styles.neg : styles.pos
              }
            >
              {monthFlexDelta !== null ? `${formatSigned1(monthFlexDelta)} t` : EM_DASH}
            </b>
          </span>
          {/* C-1 (R-D64): the served month-end norm share, labelled as such. A day's own planned hours
              and norm are per day (the grid); this scalar only converts the cards' days into hours. */}
          <span
            className={styles.norm}
            title="Normen for en hel dag ved månedens udgang; bruges til at omregne dage til timer"
          >
            Dagsnorm ultimo{' '}
            <b>
              {fullDayNormAtMonthEnd !== null
                ? `${formatDanishNumber(fullDayNormAtMonthEnd, 1)} t`
                : EM_DASH}
            </b>
          </span>
        </p>
      </div>

      {/* 2–4 — the D-A hours-first day cards */}
      <DayCard
        label={BALANCE_LABELS.VACATION}
        remainingDays={remainingFor('VACATION')}
        norm={fullDayNormAtMonthEnd}
        usage={monthAbsenceUsage.get('VACATION') ?? NO_USAGE}
        monthName={monthName}
        atMonthEnd
      />
      <DayCard
        label={BALANCE_LABELS.SPECIAL_HOLIDAY}
        remainingDays={remainingFor('SPECIAL_HOLIDAY')}
        norm={fullDayNormAtMonthEnd}
        usage={monthAbsenceUsage.get('SPECIAL_HOLIDAY') ?? NO_USAGE}
        monthName={monthName}
        atMonthEnd
      />
      <DayCard
        label={BALANCE_LABELS.CARE_DAY}
        remainingDays={remainingFor('CARE_DAY')}
        norm={fullDayNormAtMonthEnd}
        usage={monthAbsenceUsage.get('CARE_DAY') ?? NO_USAGE}
        monthName={monthName}
      />
    </div>
  )
}

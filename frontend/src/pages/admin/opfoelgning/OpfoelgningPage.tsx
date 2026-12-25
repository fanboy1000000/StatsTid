// SPRINT-140 / TASK-14006 (refinement B4) — the HR follow-up landing page.
// S139 catalogued fifteen processes the system hands HR and then forgets;
// nine had no screen at all, one was write-only. The owner ruled the shape
// (S139 "Three shapes for Increment 4", shape 3): ONE landing page, ONE tile
// per process — an open count and the age of the oldest item — with each
// process's own list behind its tile, on the SAME page (a route param, not a
// navigation away). This is that page: it owns every fetch and renders one
// `ProcessTile` per process (`./ProcessTile`), plus whichever list the
// route param selects.
//
// COLOUR IS LICENSED, NOT DERIVED (S139 OQ-2 (b)): only four of the
// processes have a ruled "by when" — the §21 transfer agreement, the
// leaver's final month, past-deadline, and approved-not-exported. Every other
// tile gets `decisionReady={false}`, structurally, so a review can check
// this file's literals rather than re-derive readiness from a response —
// those processes have no ruled deadline
// AT ALL, so no response field could carry that fact for them anyway.
//
// TWO READS ARE SUMMARY-FIRST (past-deadline, leaver-final-month): the task
// spec calls these out specifically as "the two enumeration reads" — an
// (employee x month) scan the full item list is comparatively expensive to
// produce just to render a tile count, so the initial paint asks for
// `?summary=true` and the full list is fetched lazily, the first time
// that tile is opened, and kept (`useLazyFollowUpLoad`): a fetch that succeeded is not repeated on a
// leave-and-return, but the cache can be marked stale (`invalidate`, after a leaver-month write) and a
// fetch that failed, or was cancelled before it landed, is retried on the next activation. A tile
// whose read is pending or failed says so instead of a number. The other reads are not
// enumerations; the task spec does not ask for summary mode on them, so they
// are fetched in full on the first paint and reused as both the tile count
// source and the list content. The payroll-undelivered list changes while the
// page is open, so opening it reads it again (S153 Step 7a ruling 4).
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { ProcessTile } from './ProcessTile'
import { useHrBackdateWorklist, type BackdateWorklistRow } from '../../../hooks/useHrBackdateWorklist'
import { useHrFollowUp, type HrPastDeadlineResponse, type HrLeaverFinalMonthResponse } from '../../../hooks/useHrFollowUp'
import type { ApiResult } from '../../../lib/api'
import WorklistList from './WorklistList'
import { VacationDebtList, isOpenDebtCase } from './VacationDebtList'
import { ReadFailed } from '../../../components/ui/ReadFailed'
import {
  PastDeadlineList,
  LeaverFinalMonthList,
  ApprovedNotExportedList,
  UncoveredApproversList,
  CannotRegisterList,
  SettlementReviewsList,
  TerminationPayoutsList,
  TransferAgreementsList,
  PayoutPendingList,
  PayrollUndeliveredList,
} from './FollowUpLists'
import { formatDaLongDate } from '../../../lib/locale'
import { daysBetween, daysLabel, formatDaDate } from './followUpFormat'
import styles from './OpfoelgningPage.module.css'

type LoadState<T> = { loading: boolean; error: string | null; data: T | null }
type Loaded<T> = LoadState<T> & { reload: () => void }

const IDLE = <T,>(): LoadState<T> => ({ loading: true, error: null, data: null })

/** Fetches once on mount and exposes `{ loading, error, data, reload }`.
    `fetcher` is expected to be a stable callback (every `useHrFollowUp`
    fetcher is a `useCallback` with an empty dep array). `reload` lets the
    tiles refresh their counts after a list's write: `WorklistList`'s Resolve,
    and (S147 tidy item 23b) the leaver list's send / approve / reject. Only the
    latest read's answer is kept: an older one can arrive after it. `error` stays until an answer
    replaces it, so a read that failed is still known as failed while it is read again. */
function useFollowUpLoad<T>(fetcher: () => Promise<ApiResult<T>>): Loaded<T> {
  const [state, setState] = useState<LoadState<T>>(IDLE<T>)
  const latestRef = useRef(0)
  const load = useCallback(() => {
    const read = ++latestRef.current
    setState((s) => ({ ...s, loading: true }))
    void fetcher().then((result) => {
      if (read !== latestRef.current) return
      if (result.ok) setState({ loading: false, error: null, data: result.data })
      else setState({ loading: false, error: result.error, data: null })
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  useEffect(() => {
    load()
  }, [load])
  return { ...state, reload: load }
}

/** Fetches the first time `active` becomes true and keeps the result — the lazy "full list" fetch
    behind past-deadline and leaver-final-month's summary-first tiles. A fetch that LANDED is not
    repeated on a leave-and-return; `invalidate()` marks the cache stale so the NEXT activation
    refetches (an open list is never reloaded in place); a fetch that failed, or was cancelled before
    it landed (leaving the tile mid-fetch, StrictMode's mount-cleanup-mount), is retried on the next
    activation. */
function useLazyFollowUpLoad<T>(
  active: boolean,
  fetcher: () => Promise<ApiResult<T>>,
): LoadState<T> & { invalidate: () => void; reload: () => void } {
  const [state, setState] = useState<LoadState<T>>({ loading: false, error: null, data: null })
  const [reloads, setReloads] = useState(0)
  // True while the list still owes a fetch. It starts true, `invalidate` sets
  // it (the next ACTIVATION refetches; an open list is never reloaded in place, because the effect only
  // runs when `active` changes), and a fetch that is cancelled before it lands sets it back (cleanup:
  // leaving the tile mid-fetch, or React.StrictMode's mount, cleanup, mount in dev), so the next
  // activation fetches again instead of leaving the list on "loading". A fetch that succeeded is never
  // repeated: the cleanup after a landing leaves the flag false, so a normal click fetches once.
  const needsFetchRef = useRef(true)
  const invalidate = useCallback(() => {
    needsFetchRef.current = true
  }, [])
  // Fetches again while the list is open (an old version of a month was refused; QUAL-309).
  const reload = useCallback(() => {
    needsFetchRef.current = true
    setReloads((n) => n + 1)
  }, [])
  useEffect(() => {
    if (!active || !needsFetchRef.current) return
    needsFetchRef.current = false
    let cancelled = false
    let landed = false
    setState((s) => ({ ...s, loading: true }))
    void fetcher().then((result) => {
      if (cancelled) return
      landed = true
      if (!result.ok) needsFetchRef.current = true
      if (result.ok) setState({ loading: false, error: null, data: result.data })
      else setState({ loading: false, error: result.error, data: null })
    })
    return () => {
      cancelled = true
      if (!landed) needsFetchRef.current = true
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [active, reloads])
  return { ...state, invalidate, reload }
}

const TILE_KEYS = [
  'worklist',
  'past-deadline',
  'leaver-final-month',
  'approved-not-exported',
  'uncovered-approvers',
  'cannot-register',
  'settlement-reviews',
  'termination-payouts',
  'transfer-agreements',
  'payout-pending',
  'payroll-undelivered',
  'vacation-debts',
] as const
type TileKey = (typeof TILE_KEYS)[number]

function isTileKey(value: string | undefined): value is TileKey {
  return value !== undefined && (TILE_KEYS as readonly string[]).includes(value)
}

export function OpfoelgningPage() {
  const params = useParams<{ tile?: string }>()
  const navigate = useNavigate()
  const activeTile: TileKey | null = isTileKey(params.tile) ? params.tile : null

  const openTile = useCallback(
    (key: TileKey) => {
      navigate(activeTile === key ? '/admin/opfoelgning' : `/admin/opfoelgning/${key}`)
    },
    [activeTile, navigate],
  )

  const { fetchWorklist } = useHrBackdateWorklist()
  const {
    fetchPastDeadline,
    fetchLeaverFinalMonth,
    fetchApprovedNotExported,
    fetchUncoveredApprovers,
    fetchCannotRegister,
    fetchSettlementReviews,
    fetchTerminationPayoutsUnrequested,
    fetchTransferAgreementsNeeded,
    fetchPayoutPending,
    fetchPayrollUndelivered,
    fetchVacationDebts,
  } = useHrFollowUp()

  const worklist = useFollowUpLoad<BackdateWorklistRow[]>(fetchWorklist)
  const pastDeadlineSummary = useFollowUpLoad<HrPastDeadlineResponse>(
    useCallback(() => fetchPastDeadline(true), [fetchPastDeadline]),
  )
  const pastDeadlineFull = useLazyFollowUpLoad<HrPastDeadlineResponse>(
    activeTile === 'past-deadline',
    useCallback(() => fetchPastDeadline(false), [fetchPastDeadline]),
  )
  const leaverSummary = useFollowUpLoad<HrLeaverFinalMonthResponse>(
    useCallback(() => fetchLeaverFinalMonth(true), [fetchLeaverFinalMonth]),
  )
  const leaverFull = useLazyFollowUpLoad<HrLeaverFinalMonthResponse>(
    activeTile === 'leaver-final-month',
    useCallback(() => fetchLeaverFinalMonth(false), [fetchLeaverFinalMonth]),
  )
  const approvedNotExported = useFollowUpLoad(fetchApprovedNotExported)
  // S147 tidy item 23b — a leaver-month send/approve/reject changes more than one tile: the leaver
  // summary (HRP-011), approved-not-exported (an approve moves the month there, HRP-022) and the
  // past-deadline summary (the same month can be listed there too). Reload all three.
  const reloadLeaverSummary = leaverSummary.reload
  const reloadApprovedNotExported = approvedNotExported.reload
  const reloadPastDeadlineSummary = pastDeadlineSummary.reload
  // The two lazily cached FULL lists would otherwise come back from the cache with the old status
  // (an approved month still "Indsendt", still offering Godkend). Mark them stale: the next time
  // the tile is opened they refetch. The open list is NOT reloaded (that would remount its rows and
  // lose the row's outcome sentence). approvedNotExported's list is not lazy: it is the same load
  // as its tile, reloaded above.
  const invalidateLeaverFull = leaverFull.invalidate
  const invalidatePastDeadlineFull = pastDeadlineFull.invalidate
  const onLeaverMonthResolved = useCallback(() => {
    reloadLeaverSummary()
    reloadApprovedNotExported()
    reloadPastDeadlineSummary()
    invalidateLeaverFull()
    invalidatePastDeadlineFull()
  }, [reloadLeaverSummary, reloadApprovedNotExported, reloadPastDeadlineSummary, invalidateLeaverFull, invalidatePastDeadlineFull])
  const reloadLeaverFull = leaverFull.reload
  const onLeaverMonthStale = useCallback(() => {
    onLeaverMonthResolved()
    reloadLeaverFull()
  }, [onLeaverMonthResolved, reloadLeaverFull])
  const uncoveredApprovers = useFollowUpLoad(fetchUncoveredApprovers)
  const cannotRegister = useFollowUpLoad(fetchCannotRegister)
  const settlementReviews = useFollowUpLoad(fetchSettlementReviews)
  const terminationPayouts = useFollowUpLoad(fetchTerminationPayoutsUnrequested)
  const transferAgreements = useFollowUpLoad(fetchTransferAgreementsNeeded)
  const payoutPending = useFollowUpLoad(fetchPayoutPending)
  const payrollUndelivered = useFollowUpLoad(fetchPayrollUndelivered)
  // One read for the tile and the list: the server works every case out when it is asked.
  const vacationDebts = useFollowUpLoad(fetchVacationDebts)
  // A decision also changes what the settlement review rows say.
  const reloadVacationDebts = vacationDebts.reload
  const reloadSettlementReviews = settlementReviews.reload
  const onDebtChanged = useCallback(() => {
    reloadVacationDebts()
    reloadSettlementReviews()
  }, [reloadVacationDebts, reloadSettlementReviews])
  // Read again each time the list is opened. Arriving on its address is not an
  // opening: the mount read covers it. A layout effect, so the old answer is
  // never painted under the newly opened list.
  const payrollOpen = activeTile === 'payroll-undelivered'
  const payrollWasOpenRef = useRef(payrollOpen)
  const reloadPayrollUndelivered = payrollUndelivered.reload
  useLayoutEffect(() => {
    if (payrollOpen && !payrollWasOpenRef.current) reloadPayrollUndelivered()
    payrollWasOpenRef.current = payrollOpen
  }, [payrollOpen, reloadPayrollUndelivered])

  // ── past-deadline tile numbers (from the summary response) ──────────────
  const pdOldestEmployee = useMemo(() => {
    const d = pastDeadlineSummary.data
    if (!d?.oldestEmployeeLateAnchor) return null
    return daysBetween(d.oldestEmployeeLateAnchor, d.today)
  }, [pastDeadlineSummary.data])
  const pdOldestApprover = useMemo(() => {
    const d = pastDeadlineSummary.data
    if (!d?.oldestApproverLateAnchor) return null
    return daysBetween(d.oldestApproverLateAnchor, d.today)
  }, [pastDeadlineSummary.data])
  const pdOldestOverall = useMemo(() => {
    const candidates = [pdOldestEmployee, pdOldestApprover].filter((v): v is number => v !== null)
    return candidates.length > 0 ? Math.max(...candidates) : null
  }, [pdOldestEmployee, pdOldestApprover])

  // Leaver-final-month and approved-not-exported are "open = all" (S139
  // ruling): unlike past-deadline (whose items are only ever listed once
  // overdue), these two list an item whether or not its deadline has passed
  // yet, so `oldestAnchor` can be in the FUTURE (a leaver whose final month is
  // the current one). `daysBetween` is unclamped by design (past-deadline's
  // tile relies on it never needing a floor), so these two calls clamp to 0
  // here — never "Ældste: -23 dage" — mirroring the list row's own clamp
  // (`FollowUpLists.tsx`'s `daysPastAnchor > 0 ? … : '—'`).
  const leaverOldest = useMemo(() => {
    const d = leaverSummary.data
    if (!d?.oldestAnchor) return null
    return Math.max(0, daysBetween(d.oldestAnchor, d.today))
  }, [leaverSummary.data])

  const notExportedOldest = useMemo(() => {
    const d = approvedNotExported.data
    if (!d?.oldestAnchor) return null
    return Math.max(0, daysBetween(d.oldestAnchor, d.today))
  }, [approvedNotExported.data])

  const cannotRegisterOldest = useMemo(() => {
    const d = cannotRegister.data
    if (!d?.oldestGapSince) return null
    return daysBetween(d.oldestGapSince, d.today)
  }, [cannotRegister.data])

  const uncoveredOldest = useMemo(() => {
    const d = uncoveredApprovers.data
    if (!d?.oldestExpiry) return null
    return daysBetween(d.oldestExpiry, d.today)
  }, [uncoveredApprovers.data])

  const settlementOldest = useMemo(() => {
    const items = settlementReviews.data?.items ?? []
    return items.length > 0 ? Math.max(...items.map((i) => i.ageDays)) : null
  }, [settlementReviews.data])

  const terminationPayoutsOldest = useMemo(() => {
    const items = terminationPayouts.data?.items ?? []
    return items.length > 0 ? Math.max(...items.map((i) => i.ageDays)) : null
  }, [terminationPayouts.data])

  const payoutPendingOldest = useMemo(() => {
    const items = payoutPending.data?.items ?? []
    if (items.length === 0) return null
    const earliest = items.reduce((min, i) => (i.settledAt < min ? i.settledAt : min), items[0].settledAt)
    return formatDaDate(earliest)
  }, [payoutPending.data])

  const payrollUndeliveredOldest = useMemo(() => {
    const d = payrollUndelivered.data
    if (!d?.oldestAnchor) return null
    return Math.max(0, daysBetween(d.oldestAnchor, d.today))
  }, [payrollUndelivered.data])

  const openDebts = (vacationDebts.data?.items ?? []).filter(isOpenDebtCase)
  const openDebtOldest = openDebts.length > 0 ? Math.max(...openDebts.map((i) => i.ageDays)) : null

  const debtsNotComputed = (vacationDebts.data?.cannotCompute ?? []).length

  // A failed or pending read must not look like "nothing to do". A read that is out again keeps the
  // tile's number, except after a failure (there is none) and on the payroll tile, whose list changes
  // while the page is open.
  const tileState = (read: LoadState<unknown>) =>
    read.loading && read.data === null ? 'Henter…' : read.error !== null ? 'Kunne ikke hentes' : undefined
  const payrollUndeliveredState = payrollUndelivered.loading ? 'Henter…' : tileState(payrollUndelivered)

  // One entry per tile.
  const tileReads = [
    worklist,
    pastDeadlineSummary,
    leaverSummary,
    approvedNotExported,
    uncoveredApprovers,
    cannotRegister,
    settlementReviews,
    terminationPayouts,
    transferAgreements,
    payoutPending,
    payrollUndelivered,
    vacationDebts,
  ]
  const failedReads = tileReads.filter((read) => read.error !== null)
  const retryFailedReads = () => failedReads.forEach((read) => read.reload())

  const worklistCount = worklist.data?.length ?? 0

  return (
    <div className={styles.root}>
      <h1 className={styles.pageTitle}>Opfølgning</h1>
      <p className={styles.pageIntro}>
        Åbne opgaver systemet overlader til HR — én flise pr. proces, med den ældste sag øverst i hver liste.
      </p>

      {failedReads.length > 0 && (
        <ReadFailed
          what={`${failedReads.length} af ${tileReads.length}`}
          onRetry={retryFailedReads}
          busy={failedReads.some((read) => read.loading)}
        />
      )}

      <div className={styles.grid} data-testid="opfoelgning-tile-grid">
        <ProcessTile
          title="Bagudrettede rettelser"
          testId="tile-worklist"
          stateMessage={tileState(worklist)}
          decisionReady={false}
          onOpen={() => openTile('worklist')}
          count={worklistCount}
          countLabel="åbne sager"
          oldestLabel={null}
        />

        <ProcessTile
          title="Forbi frist"
          testId="tile-past-deadline"
          stateMessage={tileState(pastDeadlineSummary)}
          decisionReady
          onOpen={() => openTile('past-deadline')}
          count={pastDeadlineSummary.data?.employeeLateCount ?? 0}
          countLabel="medarbejder forsinket"
          secondary={{ label: 'Godkender forsinket', value: pastDeadlineSummary.data?.approverLateCount ?? 0 }}
          oldestLabel={pdOldestOverall !== null ? daysLabel(pdOldestOverall) : null}
          footnote={pastDeadlineSummary.data ? `Ser 12 måneder tilbage (fra ${pastDeadlineSummary.data.lookbackFloor}).` : undefined}
        />

        <ProcessTile
          title="Sidste måned ved fratrædelse"
          testId="tile-leaver-final-month"
          stateMessage={tileState(leaverSummary)}
          decisionReady
          onOpen={() => openTile('leaver-final-month')}
          count={leaverSummary.data?.count ?? 0}
          countLabel="fratrådte"
          oldestLabel={leaverOldest !== null ? daysLabel(leaverOldest) : null}
          footnote={leaverSummary.data ? `Ser 12 måneder tilbage (fra ${leaverSummary.data.lookbackFloor}).` : undefined}
        />

        <ProcessTile
          title="Godkendt, ikke eksporteret"
          testId="tile-approved-not-exported"
          stateMessage={tileState(approvedNotExported)}
          decisionReady
          onOpen={() => openTile('approved-not-exported')}
          count={approvedNotExported.data?.count ?? 0}
          countLabel="måneder"
          oldestLabel={notExportedOldest !== null ? daysLabel(notExportedOldest) : null}
          footnote={approvedNotExported.data ? `Ser 12 måneder tilbage (fra ${approvedNotExported.data.lookbackFloor}).` : undefined}
        />

        <ProcessTile
          title="Uden godkenderdækning"
          testId="tile-uncovered-approvers"
          stateMessage={tileState(uncoveredApprovers)}
          decisionReady={false}
          onOpen={() => openTile('uncovered-approvers')}
          count={uncoveredApprovers.data?.orphanCount ?? 0}
          countLabel="forældreløse"
          secondary={{ label: 'Udløbne delegeringer', value: uncoveredApprovers.data?.expiredDelegationCount ?? 0 }}
          oldestLabel={uncoveredOldest !== null ? `${daysLabel(uncoveredOldest)} (delegering)` : null}
        />

        <ProcessTile
          title="Kan ikke registrere tid"
          testId="tile-cannot-register"
          stateMessage={tileState(cannotRegister)}
          decisionReady={false}
          onOpen={() => openTile('cannot-register')}
          count={cannotRegister.data?.count ?? 0}
          countLabel="medarbejdere"
          oldestLabel={cannotRegisterOldest !== null ? daysLabel(cannotRegisterOldest) : null}
        />

        <ProcessTile
          title="Afregninger til gennemgang"
          testId="tile-settlement-reviews"
          stateMessage={tileState(settlementReviews)}
          decisionReady={false}
          onOpen={() => openTile('settlement-reviews')}
          count={settlementReviews.data?.count ?? 0}
          countLabel="sager"
          oldestLabel={settlementOldest !== null ? daysLabel(settlementOldest) : null}
        />

        <ProcessTile
          title="§26-udbetalinger uden anmodning"
          testId="tile-termination-payouts"
          stateMessage={tileState(terminationPayouts)}
          decisionReady={false}
          onOpen={() => openTile('termination-payouts')}
          count={terminationPayouts.data?.count ?? 0}
          countLabel="fratrædelser"
          oldestLabel={terminationPayoutsOldest !== null ? daysLabel(terminationPayoutsOldest) : null}
        />

        {transferAgreements.data && !transferAgreements.data.windowOpen ? (
          <ProcessTile
            title="§21 — femte ferieuge"
            testId="tile-transfer-agreements"
            decisionReady
            onOpen={() => openTile('transfer-agreements')}
            stateMessage={`Åbner ${formatDaLongDate(transferAgreements.data.windowOpensOn)}`}
          />
        ) : (
          <ProcessTile
            title="§21 — femte ferieuge"
            testId="tile-transfer-agreements"
            decisionReady
            onOpen={() => openTile('transfer-agreements')}
            stateMessage={tileState(transferAgreements)}
            count={transferAgreements.data?.count ?? 0}
            countLabel="mangler aftale"
            oldestLabel={null}
            footnote={
              transferAgreements.data
                ? `${transferAgreements.data.daysToDeadline} dage til fristen (${formatDaLongDate(transferAgreements.data.deadline)}).`
                : undefined
            }
          />
        )}

        <ProcessTile
          title="Udbetaling afventer afstemning"
          testId="tile-payout-pending"
          stateMessage={tileState(payoutPending)}
          decisionReady={false}
          onOpen={() => openTile('payout-pending')}
          count={payoutPending.data?.count ?? 0}
          countLabel="sager"
          oldestLabel={payoutPendingOldest}
        />

        <ProcessTile
          title="Ikke modtaget af løn"
          testId="tile-payroll-undelivered"
          decisionReady={false}
          onOpen={() => openTile('payroll-undelivered')}
          stateMessage={payrollUndeliveredState}
          count={payrollUndelivered.data?.count ?? 0}
          countLabel="sager"
          oldestLabel={payrollUndeliveredOldest !== null ? daysLabel(payrollUndeliveredOldest) : null}
        />

        <ProcessTile
          title="Skyldige feriedage"
          testId="tile-vacation-debts"
          stateMessage={tileState(vacationDebts)}
          decisionReady={false}
          onOpen={() => openTile('vacation-debts')}
          count={openDebts.length}
          countLabel="sager"
          oldestLabel={openDebtOldest !== null ? daysLabel(openDebtOldest) : null}
          footnote={debtsNotComputed > 0 ? `${debtsNotComputed} kunne ikke beregnes` : undefined}
        />
      </div>

      <p className={styles.overlapCaveat} data-testid="tile-overlap-caveat">
        En fratrådt medarbejders sidste måned kan tælle med på BÅDE "Forbi frist" og "Sidste måned ved
        fratrædelse" — de to lister hører til forskellige roller, og tallene må ikke lægges sammen.
      </p>

      {activeTile && (
        <div className={styles.listPanel} data-testid="opfoelgning-list-panel">
          {activeTile === 'worklist' && <WorklistList onResolved={worklist.reload} />}
          {activeTile === 'past-deadline' && (
            <PastDeadlineList data={pastDeadlineFull.data} loading={pastDeadlineFull.loading} error={pastDeadlineFull.error} />
          )}
          {activeTile === 'leaver-final-month' && (
            <LeaverFinalMonthList
              data={leaverFull.data}
              loading={leaverFull.loading}
              error={leaverFull.error}
              onResolved={onLeaverMonthResolved}
              onStale={onLeaverMonthStale}
            />
          )}
          {activeTile === 'approved-not-exported' && (
            <ApprovedNotExportedList data={approvedNotExported.data} loading={approvedNotExported.loading} error={approvedNotExported.error} />
          )}
          {activeTile === 'uncovered-approvers' && (
            <UncoveredApproversList data={uncoveredApprovers.data} loading={uncoveredApprovers.loading} error={uncoveredApprovers.error} />
          )}
          {activeTile === 'cannot-register' && (
            <CannotRegisterList data={cannotRegister.data} loading={cannotRegister.loading} error={cannotRegister.error} />
          )}
          {activeTile === 'settlement-reviews' && (
            <SettlementReviewsList data={settlementReviews.data} loading={settlementReviews.loading} error={settlementReviews.error} />
          )}
          {activeTile === 'termination-payouts' && (
            <TerminationPayoutsList data={terminationPayouts.data} loading={terminationPayouts.loading} error={terminationPayouts.error} />
          )}
          {activeTile === 'transfer-agreements' && (
            <TransferAgreementsList data={transferAgreements.data} loading={transferAgreements.loading} error={transferAgreements.error} />
          )}
          {activeTile === 'payout-pending' && (
            <PayoutPendingList data={payoutPending.data} loading={payoutPending.loading} error={payoutPending.error} />
          )}
          {activeTile === 'payroll-undelivered' && (
            <PayrollUndeliveredList data={payrollUndelivered.data} loading={payrollUndelivered.loading} error={payrollUndelivered.error} />
          )}
          {activeTile === 'vacation-debts' && (
            <VacationDebtList
              data={vacationDebts.data}
              loading={vacationDebts.loading}
              error={vacationDebts.error}
              onChanged={onDebtChanged}
            />
          )}
        </div>
      )}
    </div>
  )
}

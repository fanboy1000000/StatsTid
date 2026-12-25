// SPRINT-140 / TASK-14006 (refinement B4) — the HR follow-up reads the
// landing page (`/admin/opfoelgning`) renders behind ProcessTile, plus the
// pre-existing payout-pending read (HRP-006). All are HROrAbove, org-scoped
// server-side (`GetAccessibleOrgsAsync(actor, LocalHR)`, empty scope -> 403 —
// this hook does not paper over that; it surfaces the fetch error like every
// other read here). The backdate worklist rides its own
// existing `useHrBackdateWorklist` (S140/TASK-14007) — not duplicated here.
//
// `?summary=true` is used ONLY for the two (employee x month) ENUMERATION
// reads (past-deadline, leaver-final-month) on the landing page's first
// paint, per the task spec: those two are the reads whose full item list is
// expensive to compute purely to render a tile count. The other reads
// are fetched in full on first paint — none of them is an enumeration, and
// the task spec does not ask for summary mode on them.
//
// Every call rides the GENERATED spec-keyed typed client (PAT-012) — no
// hand-written wire shapes.
import { useCallback } from 'react'
import { apiClient, apiFetchWithEtag } from '../lib/api'
import { formatVersionAsIfMatch } from '../lib/etag'
import type { components } from '../lib/api-types'

type Schemas = components['schemas']

export type HrFollowUpMonthItem = Schemas['StatsTid.Backend.Api.Contracts.HrFollowUpMonthItem']
export type HrPastDeadlineResponse = Schemas['StatsTid.Backend.Api.Contracts.HrPastDeadlineResponse']
export type HrLeaverFinalMonthResponse = Schemas['StatsTid.Backend.Api.Contracts.HrLeaverFinalMonthResponse']
export type HrApprovedNotExportedResponse = Schemas['StatsTid.Backend.Api.Contracts.HrApprovedNotExportedResponse']
export type HrUncoveredApproversResponse = Schemas['StatsTid.Backend.Api.Contracts.HrUncoveredApproversResponse']
export type HrOrphanEmployee = Schemas['StatsTid.Backend.Api.Contracts.HrOrphanEmployee']
export type HrExpiredDelegation = Schemas['StatsTid.Backend.Api.Contracts.HrExpiredDelegation']
export type HrCannotRegisterResponse = Schemas['StatsTid.Backend.Api.Contracts.HrCannotRegisterResponse']
export type HrCannotRegisterEmployee = Schemas['StatsTid.Backend.Api.Contracts.HrCannotRegisterEmployee']
export type PendingSettlementReviewListResponse =
  Schemas['StatsTid.Backend.Api.Contracts.PendingSettlementReviewListResponse']
export type PendingSettlementReviewItem = Schemas['StatsTid.Backend.Api.Contracts.PendingSettlementReviewItem']
export type TerminationPayoutUnrequestedListResponse =
  Schemas['StatsTid.Backend.Api.Contracts.TerminationPayoutUnrequestedListResponse']
export type TerminationPayoutUnrequestedItem =
  Schemas['StatsTid.Backend.Api.Contracts.TerminationPayoutUnrequestedItem']
export type VacationTransferAgreementNeededListResponse =
  Schemas['StatsTid.Backend.Api.Contracts.VacationTransferAgreementNeededListResponse']
export type VacationTransferAgreementNeededItem =
  Schemas['StatsTid.Backend.Api.Contracts.VacationTransferAgreementNeededItem']
export type VacationTransferAgreementCannotComputeItem =
  Schemas['StatsTid.Backend.Api.Contracts.VacationTransferAgreementCannotComputeItem']
export type PayoutPendingListResponse = Schemas['StatsTid.Backend.Api.Contracts.PayoutPendingListResponse']
export type PayoutPendingItem = Schemas['StatsTid.Backend.Api.Contracts.PayoutPendingItem']
export type HrPayrollUndeliveredResponse =
  Schemas['StatsTid.Backend.Api.Contracts.HrPayrollUndeliveredResponse']
export type HrPayrollUndeliveredItem = Schemas['StatsTid.Backend.Api.Contracts.HrPayrollUndeliveredItem']

export type VacationDebtListResponse = Schemas['StatsTid.Backend.Api.Contracts.VacationDebtListResponse']
export type VacationDebtItem = Schemas['StatsTid.Backend.Api.Contracts.VacationDebtItem']
export type DecideVacationDebtRequest = Schemas['StatsTid.Backend.Api.Contracts.DecideVacationDebtRequest']

export function useHrFollowUp() {
  const fetchPastDeadline = useCallback((summary: boolean) => {
    return apiClient.get('/api/hr/follow-up/past-deadline', { query: { summary } })
  }, [])

  const fetchLeaverFinalMonth = useCallback((summary: boolean) => {
    return apiClient.get('/api/hr/follow-up/leaver-final-month', { query: { summary } })
  }, [])

  const fetchApprovedNotExported = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/approved-not-exported')
  }, [])

  const fetchUncoveredApprovers = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/uncovered-approvers')
  }, [])

  const fetchCannotRegister = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/cannot-register')
  }, [])

  const fetchSettlementReviews = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/settlement-reviews')
  }, [])

  const fetchTerminationPayoutsUnrequested = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/termination-payouts-unrequested')
  }, [])

  const fetchTransferAgreementsNeeded = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/transfer-agreements-needed')
  }, [])

  const fetchPayoutPending = useCallback(() => {
    return apiClient.get('/api/vacation-settlements/payout-pending')
  }, [])

  const fetchPayrollUndelivered = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/payroll-undelivered')
  }, [])

  const fetchVacationDebts = useCallback(() => {
    return apiClient.get('/api/hr/follow-up/vacation-debts')
  }, [])

  return {
    fetchVacationDebts,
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
  }
}

// S147 / TASK-14714 (HRP-011) - the leaver row's actions. From day 6 only HR can finish a
// leaver's final month (TASK-14713). Each action rides an EXISTING typed endpoint; nothing here
// decides anything. A failure comes back as the client produces it: { ok: false, status, error }
// where `error` is the RAW response text (the client sets no parsed `body` on this path), so the
// list parses `error` itself to word a refusal.
export function useLeaverMonthActions() {
  // `acknowledgedBlankDays`: the blank weekdays HR was shown and sends anyway (QUAL-335).
  const sendMonth = useCallback((employeeId: string, year: number, month: number, acknowledgedBlankDays?: string[]) => {
    return apiClient.post('/api/approval/send', {
      body: { employeeId, year, month, ...(acknowledgedBlankDays && { acknowledgedBlankDays }) },
    })
  }, [])

  // `version` is the version of the month the row shows (If-Match; QUAL-309).
  const approvePeriod = useCallback((periodId: string, version: number) => {
    return apiFetchWithEtag('/api/approval/{periodId}/approve', {
      method: 'POST', params: { path: { periodId } }, ifMatch: formatVersionAsIfMatch(version),
    })
  }, [])

  const rejectPeriod = useCallback((periodId: string, version: number, reason: string) => {
    return apiFetchWithEtag('/api/approval/{periodId}/reject', {
      method: 'POST', params: { path: { periodId } }, ifMatch: formatVersionAsIfMatch(version),
      body: { reason },
    })
  }, [])

  return { sendMonth, approvePeriod, rejectPeriod }
}

/** HR's decision on one vacation debt. `version` is the stored decision's, or null the first time:
    the server then refuses if somebody else decided first (412). */
export function useDecideVacationDebt() {
  return useCallback(
    (employeeId: string, entitlementYear: number, version: number | null, body: DecideVacationDebtRequest) => {
      const route = '/api/vacation-debts/{employeeId}/{entitlementYear}/decision'
      const call = { params: { path: { employeeId, entitlementYear } }, body }
      return version === null
        ? apiFetchWithEtag(route, { method: 'PUT', ...call, ifNoneMatch: '*' })
        : apiFetchWithEtag(route, { method: 'PUT', ...call, ifMatch: formatVersionAsIfMatch(version) })
    },
    [],
  )
}

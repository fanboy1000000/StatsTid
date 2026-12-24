import { useState, useEffect, useCallback, useRef } from 'react'
import type { components } from '../lib/api-types'
import { apiClient } from '../lib/api'
import { monthChangingMessage } from '../lib/monthVersion'
import { computeDayDiffs, computeMonthDiffTotal, type MonthDiffInputs } from './useSkema'

// S120 / TASK-12001 (Typed API Contract retrofit Pass 7, PAT-012) — the
// summary read rides the TYPED spec-keyed form; the hand-written
// `BalanceSummary`/`EntitlementInfo`/`OvertimeBalanceInfo` interfaces were
// DELETED. Lie-audit deltas vs the deleted interfaces:
//  - the served `employeeId`/`year`/`month` scalars were OMITTED;
//  - each entitlement row's REQUIRED (nullable-complex) `settlement` member
//    was OMITTED — the S117 settlement disposition surfaces additively
//    (display-only this pass; no consumer branches on it);
//  - `entitlements` and `overtimeBalance` are REQUIRED on the wire (always
//    emitted; `overtimeBalance` null-valued when absent) — the hand-written
//    optionality was a lie kept harmless by `?.` consumers.

/** The S117 settlement disposition record (spec-shared with year-overview). */
export type SettlementDispositionInfo =
  components['schemas']['StatsTid.Backend.Api.Contracts.SettlementDispositionInfo']

/** One entitlement row of the summary (10 members + `settlement`). */
export type EntitlementInfo =
  components['schemas']['StatsTid.Backend.Api.Contracts.BalanceEntitlementRow']

/** S61/ADR-030: overtime/afspadsering balance block returned verbatim by
    `/api/balance/{id}/summary`. Display values only — never recomputed client-side. */
export type OvertimeBalanceInfo =
  components['schemas']['StatsTid.Backend.Api.Contracts.BalanceSummaryOvertimeInfo']

export type BalanceSummary =
  components['schemas']['StatsTid.Backend.Api.Contracts.BalanceSummaryResponse']

export function useBalanceSummary(employeeId: string, year: number, month: number) {
  const [data, setData] = useState<BalanceSummary | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  // Reads are numbered, so an older answer never replaces a newer one: not one of an earlier month
  // (below the last visible read's number), nor one older than the answer shown.
  const latestRequestId = useRef(0)
  const monthFloor = useRef(0)
  const shownRequestId = useRef(0)

  /** `quiet`: no loading state and, on failure, no error and no change of the figures shown.
      Answers whether the read succeeded. */
  const read = useCallback(async (quiet: boolean): Promise<boolean> => {
    if (!employeeId) return true
    const requestId = ++latestRequestId.current
    if (!quiet) {
      monthFloor.current = requestId
      setLoading(true)
      setError(null)
    }
    const result = await apiClient.get('/api/balance/{employeeId}/summary', {
      params: { path: { employeeId } },
      query: { year, month },
    })
    if (requestId < monthFloor.current || requestId < shownRequestId.current || (quiet && !result.ok)) return result.ok
    shownRequestId.current = requestId
    if (result.ok) {
      setData(result.data)
      setError(null)
    } else {
      // A month that kept changing leaves no earlier figures beside the refusal (QUAL-309).
      if (monthChangingMessage(result.error)) setData(null)
      setError(result.error)
    }
    setLoading(false)
    return result.ok
  }, [employeeId, year, month])

  const fetchBalance = useCallback(async () => { await read(false) }, [read])
  const refresh = useCallback(() => read(true), [read])

  useEffect(() => {
    fetchBalance()
  }, [fetchBalance])

  return { data, loading, error, refetch: fetchBalance, refresh }
}

// ════════════════════════════════════════════════════════════════════════════
// S72 / TASK-7205 — pure month-GET derivations for the 4-card balance strip
// (SPRINT-72 R10 HYBRID sourcing + owner ruling D-A). `/summary` keeps serving
// the headline saldi; everything month-scoped derives from the month GET's data
// via these PURE helpers — one computation owner shared by SkemaPage (over its
// LOCAL grid state, so the Flex card reconciles with the grid's Diff total BY
// CONSTRUCTION — the R2 pin) and ApprovalDetailPanel (over the served data).
// ════════════════════════════════════════════════════════════════════════════

function round2(n: number): number {
  return Math.round(n * 100) / 100
}

/** The Flex-card inputs ARE the R2 diff inputs — one shape, one owner (W1). */
export type MonthFlexDeltaInputs = MonthDiffInputs

/**
 * R2 — the month flex delta ("Denne måned"): a pure delegation to useSkema's
 * single computation owner (computeDayDiffs + computeMonthDiffTotal, the one
 * flex total, which sums only the days on the flex scheme: r3.1 P-3, C3-R4) —
 * the same helpers the grid's Diff row and trailing total read, so the Flex
 * card reconciles with the grid by construction. `/summary.flexDelta` is the
 * LAST event's delta — never a month aggregate — so this value can NOT come
 * from `/summary` (Reviewer W3, R10).
 */
export function computeMonthFlexDelta(inputs: MonthFlexDeltaInputs): number {
  return computeMonthDiffTotal(computeDayDiffs(inputs))
}

/** Per-absence-type month usage for the day cards' "Afholdt i <måned>" line. */
export interface MonthAbsenceUsage {
  /** Σ the type's served absence HOURS in the viewed month. */
  hours: number
  /** Σ the type's served recorded `feriedage` — null rows SKIPPED (ADR-032
      persists null feriedage on zero-norm days; SPRINT-72 R10 / Reviewer N4). */
  days: number
}

/**
 * S72 Step-7a Reviewer W1 — the served `absences[].absenceType` is the ABSENCE
 * type, not the entitlement type the cards key on. The backend's
 * `EntitlementMapping.AbsenceToEntitlementType` resolves e.g.
 * `SPECIAL_HOLIDAY_ALLOWANCE` → `SPECIAL_HOLIDAY`; without the alias the
 * Særlige card would show "Afholdt 0,0 t" for a month whose I alt includes
 * those hours (rows reach the projection via non-Skema surfaces today). Only
 * the card-relevant non-identity aliases are mirrored here — everything else
 * aggregates under its own key.
 */
const ABSENCE_TO_ENTITLEMENT_ALIASES: ReadonlyMap<string, string> = new Map([
  ['SPECIAL_HOLIDAY_ALLOWANCE', 'SPECIAL_HOLIDAY'],
])

/**
 * R10 — sums the served month absences per ENTITLEMENT key (absence types
 * resolved through the alias map above). `feriedage` is the ADR-032 recorded
 * day-equivalent served verbatim by the month GET; rows where it is
 * null/undefined contribute their HOURS but are skipped in the DAYS sum.
 */
export function deriveMonthAbsenceUsage(
  absences:
    | readonly { absenceType: string; hours: number; feriedage?: number | null }[]
    | undefined,
): Map<string, MonthAbsenceUsage> {
  const map = new Map<string, MonthAbsenceUsage>()
  for (const a of absences ?? []) {
    const key = ABSENCE_TO_ENTITLEMENT_ALIASES.get(a.absenceType) ?? a.absenceType
    const usage = map.get(key) ?? { hours: 0, days: 0 }
    usage.hours = round2(usage.hours + a.hours)
    if (a.feriedage !== null && a.feriedage !== undefined) {
      usage.days = round2(usage.days + a.feriedage)
    }
    map.set(key, usage)
  }
  return map
}

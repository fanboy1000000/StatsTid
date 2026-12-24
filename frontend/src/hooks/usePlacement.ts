// The placement routing of the person drawer's save (S109; contract K6, S156): `useEditPerson` sends
// the person's own requests, and this adds unit and leader, each only when it changed. It returns
// one `verdict` and `steps` for the whole sequence, stopping at the first request not stored.
//
//   1. CREATE: POST /users (homes at the Organisation, no unit) → PUT /users/{id}/unit with the
//      create's version → the leader step.
//   2. EDIT, Organisation changed: ONE PUT /users/{id} with primaryOrgId and unitId (a cross-Org
//      unit-assign answers 422) → the leader step.
//   3. EDIT, same Organisation: the person's requests → PUT /users/{id}/unit with the FINAL
//      users.version (each request on the person's row moves it).
//   4. The unit move strips the person's leaderships, so the leader step comes after it, and a move
//      or a transfer needs no removal.
//
// Every request goes to an existing endpoint; the backend re-checks floor, scope and version.

import { useCallback } from 'react'
import {
  useEditPerson,
  failureKind,
  refusalReason,
  verdictOf,
  type EditSaveInput,
  type EditLiveState,
  type FailureKind,
  type SaveStep,
  type StatusError,
  type StepOutcome,
  type Verdict,
} from './useEditPerson'
import { useUnitMutations, type UnitMutationResult } from './useUnitMutations'
import type { WithEtag, User } from './useAdmin'

/** The create-mode placement intent. */
export interface CreatePlacementArgs {
  mode: 'create'
  /** The create POST body (threaded straight to `createPerson`). */
  createBody: {
    userId: string
    username: string
    password: string
    displayName: string
    email?: string
    primaryOrgId: string
    agreementCode: string
    okVersion: string
    approverId?: string
    // SPRINT-140 / TASK-14007 (HRP-016) — the hire date (`AdminEndpoints.cs:3616`
    // `CreateUserRequest.EmploymentStartDate`, optional). The drawer pre-fills
    // today and lets HR edit it; omitted, the backend itself defaults to today
    // and records an audited "defaulted" flag (S137 ruling) — this field lets a
    // backdated hire be recorded at create time instead of only via a later edit.
    employmentStartDate?: string
  }
  /** The chosen Placering unit (null = home directly at the Organisation). When a
      unit is chosen, the create POST is followed by PUT /users/{id}/unit (v=1). */
  targetUnitId: string | null
  /** When set, designate the new person as a leader of `targetUnitId` AFTER the
      unit-assign (the promote checkbox; only meaningful with a non-null unit). */
  designateUnitId: string | null
}

/** The edit-mode placement intent. */
export interface EditPlacementArgs {
  mode: 'edit'
  userId: string
  /** The saveEdit input (stamdata/profile/entitlement) WITHOUT `unitId` — the
      router injects `unitId` itself on the transfer branch. */
  editInput: EditSaveInput
  live: EditLiveState
  /** Did the Organisation change? → the cross-Org transfer branch (case 2). */
  orgChanged: boolean
  /** The chosen Placering unit (null = home at the Organisation). */
  targetUnitId: string | null
  /** Same-Org only: did the unit actually change vs the person's current unit? →
      whether to fire PUT /users/{id}/unit (case 3). Ignored on a transfer (the
      transfer always applies `targetUnitId`). */
  unitChanged: boolean
  /** Promote: designate the person as a leader of this unit AFTER placement
      (null = no promote). */
  designateUnitId: string | null
  /** Demote: remove the person's leadership of this unit (null = no demote). Only
      needed when NO unit change happened (a same-Org move auto-strips leadership
      server-side; a transfer re-anchors edges). */
  removeLeaderUnitId: string | null
}

export type PlacementArgs = CreatePlacementArgs | EditPlacementArgs

export interface PlacementResult {
  ok: boolean
  verdict: Verdict
  /** The changed fields, in the order they are sent: saveEdit's (or `created`), then unit and leader. */
  steps: SaveStep[]
  userId: string | null
  /** The final users.version after the whole sequence (for read-your-write). */
  version: number | null
  /** The failed request's reason (the 422 transfer block, the unit hook's sentence), null on success. */
  error: string | null
}

const CREATE_TAKEN = 'Der findes allerede en medarbejder med dette nummer eller brugernavn.'

interface ExtraRequest {
  field: 'unit' | 'leaderAdded' | 'leaderRemoved'
  typed: string
  send: () => Promise<UnitMutationResult & { version?: number | null }>
}

export function usePlacement() {
  const { createPerson, saveEdit } = useEditPerson()
  const { assignUserUnit, designateLeader, removeLeader } = useUnitMutations()

  const savePlacement = useCallback(
    async (args: PlacementArgs): Promise<PlacementResult> => {
      let userId: string | null = null
      let version: number | null = null
      let steps: SaveStep[] = []
      let failure: FailureKind | null = null
      let error: string | null = null
      const extras: ExtraRequest[] = []

      // Sent after the person's own requests, one at a time, stopping at the first not stored. The
      // unit (request 6) conflicts on 409 and 412; the leader step conflicts on 412 only.
      const runExtras = async () => {
        for (const extra of extras) {
          let outcome: StepOutcome = 'notTried'
          let reason: string | undefined
          if (failure === null) {
            const result = await extra.send()
            if (result.ok) {
              outcome = 'stored'
              version = result.version ?? version
            } else {
              failure =
                result.status === 409 && extra.field !== 'unit' ? 'refused' : failureKind(result.status)
              error = result.error
              outcome = failure === 'uncertain' ? 'uncertain' : 'refused'
              // The leader step keeps its fixed sentence under a conflict too (the creation text).
              if (failure === 'refused' || (outcome === 'refused' && extra.field !== 'unit')) reason = result.error
            }
          }
          steps.push({ field: extra.field, typed: extra.typed, outcome, ...(reason === undefined ? {} : { reason }) })
        }
      }
      const done = (): PlacementResult => ({
        ok: failure === null,
        verdict: verdictOf(steps, failure),
        steps,
        userId,
        version,
        error,
      })

      const addLeader = (unitId: string, id: () => string) =>
        extras.push({ field: 'leaderAdded', typed: unitId, send: () => designateLeader(unitId, id()) })

      // ── CASE 1 — CREATE: POST /users (homes at the Organisation), then the unit, then the leader.
      if (args.mode === 'create') {
        let created: WithEtag<User>
        try {
          created = await createPerson(args.createBody)
        } catch (err) {
          const e = err as StatusError
          const status = e.status ?? 0
          // 409 is a taken id or username, not an old version: nothing is stored.
          failure = status === 409 ? 'refused' : failureKind(status)
          error = status === 409 ? CREATE_TAKEN : failure === 'uncertain' ? null : refusalReason(e)
          steps = [
            failure === 'uncertain'
              ? { field: 'created', outcome: 'uncertain' }
              : { field: 'created', outcome: 'refused', reason: error ?? undefined },
          ]
          return done()
        }
        userId = created.userId
        version = created.version
        steps = [{ field: 'created', outcome: 'stored' }]
        const newId = created.userId
        const target = args.targetUnitId
        if (target !== null) {
          extras.push({ field: 'unit', typed: target, send: () => assignUserUnit(newId, target, version as number) })
        }
        if (args.designateUnitId !== null) addLeader(args.designateUnitId, () => newId)
        await runExtras()
        return done()
      }

      // ── CASE 2 — Organisation changed: the unit goes in the one users PUT (never a /unit call).
      // ── CASE 3 — same Organisation: the unit is its own request, with the FINAL users.version.
      userId = args.userId
      const personId = args.userId
      const result = await saveEdit(
        args.orgChanged
          ? { ...args.editInput, unitId: args.targetUnitId, unitChanged: args.unitChanged }
          : args.editInput,
        args.live,
      )
      steps = [...result.steps]
      version = result.live.user.version
      if (!result.ok) {
        failure = result.verdict === 'conflict' || result.verdict === 'uncertain' ? result.verdict : 'refused'
        error = result.error
      }

      if (!args.orgChanged && args.unitChanged) {
        extras.push({
          field: 'unit',
          typed: args.targetUnitId ?? '',
          send: () => assignUserUnit(personId, args.targetUnitId, version as number),
        })
      }
      // ── CASE 4 — the unit move strips leaderships, so the leader comes after it; a unit move or a
      // transfer needs no explicit removal.
      if (args.designateUnitId !== null) {
        addLeader(args.designateUnitId, () => personId)
      } else if (!args.unitChanged && !args.orgChanged && args.removeLeaderUnitId !== null) {
        const unitId = args.removeLeaderUnitId
        extras.push({ field: 'leaderRemoved', typed: unitId, send: () => removeLeader(unitId, personId) })
      }
      // An unreadable part-time sends nothing at all, unit and leader included.
      if (result.ok || result.steps.length > 0) await runExtras()
      return done()
    },
    [createPerson, saveEdit, assignUserUnit, designateLeader, removeLeader],
  )

  return { savePlacement }
}

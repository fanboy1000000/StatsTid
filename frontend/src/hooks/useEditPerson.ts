// The person drawer's save (S76b; contract K6, S156). One save is an ordered list of requests:
// users, employee-profile, birth date, hire date, child's sick day. A request goes out only when a
// field in it changed and carries only those fields; each request on the person's row sends the
// version the one before returned (the child's sick day has its own version). The save stops at the
// first request that is not stored, and nothing is retried: the answer names every changed field as
// stored, refused, uncertain or not tried. A field that was not read is never sent.
// Unit and leader (requests 6 and 7) follow in `usePlacement`.

import { useCallback, useState } from 'react'
import { useOrgUsers, type WithEtag, type User } from './useAdmin'
import { useEntitlementEligibility } from './useEntitlementEligibility'
import {
  saveEmployeeProfile,
  type EmployeeProfileSnapshot,
} from '../pages/admin/editPerson/employeeProfileApi'
import {
  type ProfileFields,
  type EntitlementFields,
  type StamdataFields,
} from '../pages/admin/editPerson/types'
import { useCalendarToday } from '../contexts/CalendarContext'
import { formatEffectiveDateLong } from '../pages/admin/editPerson/EffectiveDatePicker'
import { UNPLACEABLE_REFUSAL } from '../components/config/profileSettingsCopy'

// S34 TASK-3409 (ADR-023 D8) introduced this call as `todayIsoUtc()`, matching the backend's
// then-UTC `same-day-only-edit` reference. S142 / TASK-14209 renamed it `todayIso()` and pointed it
// at `copenhagenDate.ts`'s Europe/Copenhagen day. S143 / TASK-14313 (Step-7a review) found that
// `todayIso()` was ITSELF one of the five remaining sites reading the DEVICE's clock for a value
// that gets STORED (this hook's own headline defect: the `effective_from` on a profile edit) — the
// zone was right, but the authority was still the browser, not the server (ADR-042). `todayIso()`
// is deleted; both its callers now read `useCalendarToday()` directly, since that hook already
// returns exactly the `YYYY-MM-DD` string `todayIso()` used to compute, just sourced from the
// server-confirmed day (`contexts/CalendarContext.tsx`) instead of a client-side `Intl` call — a
// wrapper adding nothing of its own would just be another layer of indirection:
//   - THIS file's own use (three lines below, in `saveEdit`) — the value stamped as the write's
//     `effective_from` when the caller omits one.
//   - `PersonDrawer.tsx`'s render-time default (see that file's own S143 comment) — moved in the
//     SAME commit, since it depended on this file's now-deleted export.
//
// `useCalendarToday()` is a HOOK, unlike the plain function it replaces — it MUST be called during
// render (top level of a component or another hook), never inside an event-handler callback. That
// is why `today` below is read once at the TOP of `useEditPerson()` (this hook's own render), not
// inside `saveEdit`'s body, even though `saveEdit`'s fallback is the only place that consumes it:
// `saveEdit` is a `useCallback`-wrapped function that RUNS LATER, on a user's Save click — well
// after this hook's render has finished — so it closes over the already-resolved `today` instead of
// asking the hook for it itself.
//
// This also retires the old "NO DEGRADED MODE" throw for this path: `copenhagenToday()` could throw
// if the runtime could not resolve Europe/Copenhagen (a client-side `Intl` lookup, per-call).
// `useCalendarToday()` throws for a DIFFERENT reason — a missing `CalendarContext` provider, i.e. a
// wiring bug, not a runtime fact about this browser — and by construction (`CalendarContext.tsx`'s
// own doc comment) it never happens here: `PersonDrawer` (this hook's only production caller, via
// `usePlacement`) renders only under `RequireAuth`, which does not mount its children until the
// calendar gate is `ready`.

export type StepOutcome = 'stored' | 'refused' | 'uncertain' | 'notTried'
export type SaveField =
  | 'created' | 'displayName' | 'email' | 'organisation' | 'agreement' | 'partTime' | 'position'
  | 'birthDate' | 'hireDate' | 'childSick' | 'unit' | 'leaderAdded' | 'leaderRemoved'
/** One changed field and what became of it. `typed` is the value that was to be sent (an id for
    organisation, unit and leader); `reason` is set only when the server refused the field. */
export interface SaveStep {
  field: SaveField
  outcome: StepOutcome
  typed?: string
  reason?: string
}
export type Verdict = 'stored' | 'nothing' | 'partial' | 'conflict' | 'uncertain'
export type FailureKind = 'refused' | 'conflict' | 'uncertain'

/** A status-tagged error (the shape thrown by the user, profile, date and eligibility writes). */
export interface StatusError extends Error {
  status?: number
  body?: {
    error?: string
    message?: string
    expectedVersion?: number
    actualVersion?: number
    recordedEmploymentEndDate?: unknown
    fields?: { field?: string; code?: string; nearestValid?: string[] }[]
  }
}

/** 412 is an old version. So is 409, except the hire date's "a rehire is a new period", which names
    the recorded end date and is an ordinary refusal. No answer, or 500 and above: it may have been
    stored. */
export function failureKind(status: number, body?: StatusError['body']): FailureKind {
  if (status === 412) return 'conflict'
  if (status === 409) return body?.recordedEmploymentEndDate !== undefined ? 'refused' : 'conflict'
  return status === 0 || status >= 500 ? 'uncertain' : 'refused'
}

export function verdictOf(steps: SaveStep[], failure: FailureKind | null): Verdict {
  if (failure === null) return steps.length > 0 ? 'stored' : 'nothing'
  if (failure !== 'refused') return failure
  return steps.some((s) => s.outcome === 'stored') ? 'partial' : 'nothing'
}

/** The server's own words: `message`, else `error`, never the raw body. */
export function refusalReason(err: StatusError): string {
  return err.body?.message ?? err.body?.error ?? `Serveren afviste ændringen (HTTP ${err.status ?? 0}).`
}

/** The two date refusals of a transfer (`PUT /users/{id}`, 400) in Danish; anything else is the
    server's reason. */
function userPutReason(err: StatusError): string {
  const transferField =
    err.status === 400
      ? err.body?.fields?.find(
          (f) =>
            f.field === 'EffectiveFrom' &&
            (f.code === 'EFFECTIVE_FROM_NOT_TODAY_OR_PAST' || f.code === 'BEFORE_CURRENT_ORGANISATION'),
        )
      : undefined
  if (!transferField) return refusalReason(err)
  if (transferField.code === 'EFFECTIVE_FROM_NOT_TODAY_OR_PAST') {
    return 'En flytning til en anden organisation kan ikke dateres frem i tiden.'
  }
  const nearest = transferField.nearestValid?.[0]
  return nearest
    ? `Flytningen kan tidligst gælde fra ${formatEffectiveDateLong(nearest)}, hvor medarbejderen kom til sin nuværende organisation.`
    : UNPLACEABLE_REFUSAL
}

/** The part-time fraction as typed, or NaN. */
function readFraction(typed: string): number {
  const t = typed.trim().replace(',', '.')
  return t === '' ? Number.NaN : Number(t)
}

const UNREADABLE_FRACTION = 'Deltid skal være et tal.'

/** Live state the edit-save needs: the captured ETags / versions per section. */
export interface EditLiveState {
  user: WithEtag<User>
  profile: EmployeeProfileSnapshot | null
  birthDateVersion: number | null
  birthDateInitial: string
  employmentStartVersion: number | null
  employmentStartInitial: string
  childSickRowExists: boolean
  childSickVersion: number | null
  /** The child's sick day as read; null when it was not read, and then it is never sent. */
  childSickInitial: boolean | null
}

/** What the drawer passes to `saveEdit`: the form values and the choices beside them. */
export interface EditSaveInput {
  stamdata: StamdataFields
  profile: ProfileFields
  entitlement: EntitlementFields
  /** What the agreement and profile fields were filled with, when that is not the opening's value
      (a planned change, when the date falls inside it). */
  filled?: { agreementCode?: string; partTimeFraction?: string; position?: string }
  /** "Lad også overenskomsten / deltid og stilling gælde fra datoen": the unchanged value counts as
      changed. */
  applyAgreement?: boolean
  applyProfile?: boolean
  /** A transfer only: whether the landing unit differs from the person's unit (default: a unit was
      named). */
  unitChanged?: boolean
  /** True when the actor may write the HR sections (LocalHR+). */
  isHr: boolean
  /**
   * S109 / TASK-10902 — the CROSS-Organisation TRANSFER's landing unit, threaded
   * into the stamdata `PUT /users/{id}` body. Present (incl. `null` = home at the
   * new Organisation) ONLY on a transfer; the placement router (usePlacement)
   * leaves it `undefined` on a same-Organisation save so the unit is changed via
   * `PUT /users/{id}/unit` instead. On a non-transfer PUT the backend ignores it.
   */
  unitId?: string | null
  /**
   * S141 / OQ-6 (a) — set ONLY when a scheduled AGREEMENT-CODE change exists
   * AND HR is editing the agreement code today: `true` = also carry the
   * edited value into the scheduled row (the backend touches only the
   * field(s) that actually differ from today's); omitted/`false` = the
   * default "apply until the scheduled change" behaviour. Threaded into the
   * users PUT (step 1) — the agreement code is a second dated field on that
   * same request.
   */
  stamdataCarryForward?: boolean
  /** S141 / OQ-6 (a) — the PROFILE-section counterpart of the above
      (partTimeFraction / position / employmentCategory), threaded into the
      employee-profiles PUT (step 2). */
  profileCarryForward?: boolean
  /**
   * S141 / TASK-14111 — the effective date for BOTH of this save's dated
   * writes (the users PUT below, which carries the agreement-code field, and
   * the employee-profiles PUT) — the drawer's new effective-date picker,
   * threaded through as ONE date for the whole save rather than one per
   * write, because HR makes one save decision, not two. Optional so every
   * existing caller (and this file's own BLOCKER-regression test) keeps
   * working unchanged: omitted defaults to today, exactly the previous
   * hardcoded behaviour.
   */
  effectiveFrom?: string
}

export interface StaleConflict {
  expected?: number
  actual?: number
}

export interface SaveEditResult {
  /** Every request that was sent is stored. */
  ok: boolean
  verdict: Verdict
  /** The changed fields, in the order they are sent. */
  steps: SaveStep[]
  /** The state with the versions the stored requests returned. */
  live: EditLiveState
  /** Set when a request answered 412. */
  staleConflict: StaleConflict | null
  /** The failed request's reason; null when ok. */
  error: string | null
}

interface Change {
  field: SaveField
  typed?: string
}
interface PlannedRequest {
  changes: Change[]
  send: () => Promise<void>
  reason?: (err: StatusError) => string
}

export function useEditPerson() {
  // `useOrgUsers('')` gives us the user mutation helpers without binding to an
  // org list (the drawer doesn't own a roster — it's handed a user to edit).
  const { createUser, updateUser, fetchUser } = useOrgUsers('')
  const {
    setChildSick,
    setBirthDate,
    setEmploymentStartDate,
  } = useEntitlementEligibility()
  // S143 / TASK-14313 — the server-confirmed Europe/Copenhagen day (ADR-042), read ONCE per render
  // here (a hook call must happen during render, never inside `saveEdit`'s callback body below,
  // which runs later on a Save click). `saveEdit` closes over this value as its `effectiveFrom`
  // fallback — see this file's own header comment for why the old `todayIso()` wrapper is gone.
  const today = useCalendarToday()

  const [saving, setSaving] = useState(false)

  const saveEdit = useCallback(
    async (input: EditSaveInput, startLive: EditLiveState): Promise<SaveEditResult> => {
      let live: EditLiveState = startLive
      // One date for both dated writes: the drawer's picker, else the server-confirmed day.
      const effectiveFrom = input.effectiveFrom ?? today
      const userId = startLive.user.userId
      const requests: PlannedRequest[] = []

      // Each response's version is carried into both the person's row and the next request.
      const restamp = (version: number, etag: string) => ({ ...live.user, version, etag })

      // (1) users PUT
      const displayName = input.stamdata.displayName.trim()
      const email = input.stamdata.email.trim()
      const orgChanged = input.stamdata.primaryOrgId !== startLive.user.primaryOrgId
      const agreementChanged =
        !!input.applyAgreement ||
        input.stamdata.agreementCode !== (input.filled?.agreementCode ?? startLive.user.agreementCode)
      const userChanges: Change[] = []
      if (displayName !== startLive.user.displayName.trim()) userChanges.push({ field: 'displayName', typed: displayName })
      if (email !== (startLive.user.email ?? '').trim()) userChanges.push({ field: 'email', typed: email })
      if (orgChanged) userChanges.push({ field: 'organisation', typed: input.stamdata.primaryOrgId })
      if (agreementChanged) userChanges.push({ field: 'agreement', typed: input.stamdata.agreementCode })
      if (orgChanged && (input.unitChanged ?? input.unitId != null)) {
        userChanges.push({ field: 'unit', typed: input.unitId ?? '' })
      }
      if (userChanges.length > 0) {
        const has = (field: SaveField) => userChanges.some((c) => c.field === field)
        requests.push({
          changes: userChanges,
          reason: userPutReason,
          send: async () => {
            const updated = await updateUser(
              userId,
              {
                ...(orgChanged || agreementChanged ? { effectiveFrom } : {}),
                ...(has('displayName') ? { displayName } : {}),
                ...(has('email') ? { email } : {}),
                ...(orgChanged ? { primaryOrgId: input.stamdata.primaryOrgId } : {}),
                ...(agreementChanged ? { agreementCode: input.stamdata.agreementCode } : {}),
                // The transfer lands the unit atomically; a move within the organisation is request 6.
                ...(orgChanged && input.unitId !== undefined ? { unitId: input.unitId } : {}),
                ...(agreementChanged && input.stamdataCarryForward !== undefined
                  ? { carryForwardToScheduledChange: input.stamdataCarryForward }
                  : {}),
              },
              live.user.etag,
            )
            // The PUT response has no `username`, so it is merged over the previous row.
            live = { ...live, user: { ...live.user, ...updated } }
          },
        })
      }

      // (2) employee-profiles PUT. The server demands both values (QUAL-366).
      if (input.isHr && startLive.profile) {
        const profile = startLive.profile
        const ptf = readFraction(input.profile.partTimeFraction)
        if (!Number.isFinite(ptf)) {
          return {
            ok: false,
            verdict: 'nothing' as const,
            steps: [],
            live,
            staleConflict: null,
            error: UNREADABLE_FRACTION,
          }
        }
        const position = input.profile.position.trim()
        const filledPtf =
          input.filled?.partTimeFraction === undefined
            ? profile.partTimeFraction
            : Number(input.filled.partTimeFraction)
        const filledPosition = (input.filled?.position ?? profile.position ?? '').trim()
        const changes: Change[] = []
        if (input.applyProfile || ptf !== filledPtf) {
          changes.push({ field: 'partTime', typed: String(ptf).replace('.', ',') })
        }
        if (input.applyProfile || position !== filledPosition) changes.push({ field: 'position', typed: position })
        if (changes.length > 0) {
          requests.push({
            changes,
            send: async () => {
              const updated = await saveEmployeeProfile(profile.employeeId, live.user.etag, {
                effectiveFrom,
                partTimeFraction: ptf,
                position: position || null,
                ...(input.profileCarryForward !== undefined
                  ? { carryForwardToScheduledChange: input.profileCarryForward }
                  : {}),
              })
              live = { ...live, profile: updated, user: restamp(updated.version, updated.etag) }
            },
          })
        }
      }

      // (3) birth date. A date that was not read has no version, and is not sent.
      const birthDate = input.entitlement.birthDate
      if (input.isHr && startLive.birthDateVersion !== null && birthDate !== startLive.birthDateInitial) {
        requests.push({
          changes: [{ field: 'birthDate', typed: birthDate }],
          send: async () => {
            const saved = await setBirthDate(userId, birthDate || null, live.user.version)
            live = {
              ...live,
              birthDateInitial: saved.birthDate ?? '',
              birthDateVersion: saved.version,
              user: restamp(saved.version, `"${saved.version}"`),
            }
          },
        })
      }

      // (4) hire date
      const hireDate = input.entitlement.employmentStartDate
      if (input.isHr && startLive.employmentStartVersion !== null && hireDate !== startLive.employmentStartInitial) {
        requests.push({
          changes: [{ field: 'hireDate', typed: hireDate }],
          send: async () => {
            const saved = await setEmploymentStartDate(userId, hireDate || null, live.user.version)
            live = {
              ...live,
              employmentStartInitial: saved.employmentStartDate ?? '',
              employmentStartVersion: saved.version,
              user: restamp(saved.version, `"${saved.version}"`),
            }
          },
        })
      }

      // (5) child's sick day, with its own version (If-None-Match: * when there is no row).
      const eligible = input.entitlement.childSickEligible
      if (input.isHr && startLive.childSickInitial !== null && eligible !== startLive.childSickInitial) {
        requests.push({
          changes: [{ field: 'childSick', typed: eligible ? 'ja' : 'nej' }],
          send: async () => {
            const saved = await setChildSick(userId, eligible, live.childSickRowExists, live.childSickVersion)
            live = {
              ...live,
              childSickRowExists: saved.rowExists,
              childSickVersion: saved.version,
              childSickInitial: saved.eligible,
            }
          },
        })
      }

      setSaving(true)
      const steps: SaveStep[] = []
      let failure: FailureKind | null = null
      let staleConflict: StaleConflict | null = null
      let error: string | null = null
      for (const request of requests) {
        let outcome: StepOutcome = 'notTried'
        let reason: string | undefined
        if (failure === null) {
          try {
            await request.send()
            outcome = 'stored'
          } catch (err) {
            const e = err as StatusError
            failure = failureKind(e.status ?? 0, e.body)
            if (e.status === 412) {
              staleConflict = { expected: e.body?.expectedVersion, actual: e.body?.actualVersion }
            }
            error = (request.reason ?? refusalReason)(e)
            outcome = failure === 'uncertain' ? 'uncertain' : 'refused'
            if (failure === 'refused') reason = error
          }
        }
        steps.push(
          ...request.changes.map((c) => ({ ...c, outcome, ...(reason === undefined ? {} : { reason }) })),
        )
      }
      setSaving(false)
      return { ok: failure === null, verdict: verdictOf(steps, failure), steps, live, staleConflict, error }
    },
    [updateUser, setBirthDate, setEmploymentStartDate, setChildSick, today],
  )

  /**
   * Create a new person. `POST /api/admin/users` (LocalAdmin) creates the
   * profile with DEFAULTS (part-time=1.0 / position=null / enhed=null). A non-HR
   * actor cannot set the HR fields at create (they'd 403 on the follow-up profile
   * PUT) — the drawer hides them, so create only carries the stamdata + creds.
   *
   * S76b / TASK-7603 — the OPTIONAL `approverId` (the drawer's create-mode
   * approver picker) threads into the SAME create POST so the backend's S74 R9
   * atomic create+assign plants the PRIMARY reporting line in ONE tx (no orphan
   * window). Omitted ⇒ no reporting line is created. Throws on failure so the
   * drawer surfaces the message.
   */
  const createPerson = useCallback(
    async (body: {
      userId: string
      username: string
      password: string
      displayName: string
      email?: string
      primaryOrgId: string
      agreementCode: string
      // The backend CreateUserRequest REQUIRES OkVersion (AdminEndpoints.cs:452) —
      // the create POST 400s without it. The drawer derives it from the selected
      // org's `okVersion` (Organization carries it).
      okVersion: string
      approverId?: string
      // SPRINT-140 / TASK-14007 (HRP-016) — optional hire date, forwarded
      // verbatim to the spec `CreateUserRequest.employmentStartDate`.
      employmentStartDate?: string
    }): Promise<WithEtag<User>> => {
      setSaving(true)
      try {
        return await createUser(body)
      } finally {
        setSaving(false)
      }
    },
    [createUser],
  )

  return {
    saving,
    saveEdit,
    createPerson,
    fetchUser,
  }
}

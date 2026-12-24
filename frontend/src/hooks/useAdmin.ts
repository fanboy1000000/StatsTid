import { useState, useEffect, useCallback, useRef } from 'react'
import { apiClient, apiFetchWithEtag } from '../lib/api'
import type { components } from '../lib/api-types'
import { formatVersionAsIfMatch, resolveEtag } from '../lib/etag'

// S35 TASK-3507 (Phase 4d ETag propagation). Admin user-management hooks
// migrated from raw `apiClient` to `apiFetchWithEtag<T>` per the S25 admin-
// strict If-Match contract; PUT/POST/GET now carry the row-version through
// ETag headers and the consuming page (UserManagement.tsx) renders the
// banner-with-retry shape on 412. Types are declared locally because the
// previous `import { Organization, User, RoleAssignment } from '../types'`
// pointed at non-existent exports (the project's `types.ts` does not define
// admin entities) — this fixes the pre-existing baseline compile error.
//
// S112 / TASK-11203 — the user/org/role slice call-sites switched to the TYPED
// structured forms (PAT-012): reads via the spec-keyed `apiClient.get` /
// `apiFetchWithEtag(pathKey, { method: 'GET', params })`, mutations via the
// typed `apiClient.post/put` and the typed etag overload (`ifMatch` takes the
// ready RFC 7232 string).
//
// S115 / TASK-11502 — the S112 audit's ONE deliberate explicit-`T` survivor
// (`GET /api/admin/organizations/{orgId}/users`) CLOSED: the backend typed it
// in TASK-11501 (`OrgUserListItem[]`, strict), so `fetchUsers` now rides the
// spec-keyed typed GET and this file is on the FULL eslint ban tier.
//
// S113 / TASK-11301 — the generated spec types are STRICT (required members,
// `T | null`, literal unions), so the S111/S112 coercion + field-name
// drift-guard scaffolding (the deleted apiNarrow module) is gone: the spec
// responses now assign DIRECTLY to the local view-interfaces below, and any
// backend field rename/removal or type change is a `tsc` error at the
// assignment site.

/** Local VIEW type — the intersection read from BOTH the spec `OrgListItem`
    (`GET /api/admin/organizations` element) and the spec `OrganizationResponse`
    (create/rename); both assign directly (`orgType` deliberately kept the wide
    `string` so callers may construct values without the spec literal union). */
export interface Organization {
  orgId: string
  orgName: string
  orgType: string
  parentOrgId: string | null
  materializedPath?: string
  agreementCode: string
  okVersion?: string
}

/** S141 / TASK-14107 (B0) — the next dated agreement-code row after today, or
    `null` when nothing is scheduled. Carried ONLY by the per-user GET (the
    spec `UserDetailResponse`) — the create POST / PUT / org-users list
    responses don't serve it, hence optional below. The GENERATED spec type
    verbatim. */
export type ScheduledAgreementCodeChange =
  components['schemas']['StatsTid.Backend.Api.Contracts.ScheduledAgreementCodeChangeDto']

/** Local VIEW type — the shared subset read from the per-user GET (the spec
    `UserDetailResponse`, which additionally carries `okVersion` /
    `employmentCategory` / `scheduledAgreementCode`), the create POST (the spec
    `UserCreatedResponse`, which additionally carries `okVersion`) and — since
    S115 — the org-users list GET (the spec `OrgUserListItem`, which
    additionally carries `employmentCategory`); all assign directly. */
export interface User {
  userId: string
  username: string
  displayName: string
  email: string | null
  primaryOrgId: string
  agreementCode: string
  // S35 TASK-3506/3507 (ADR-019 D2 admin-strict If-Match). Required by the
  // backend's row-version concurrency token. GET returns the current version
  // as both an `ETag` header and a `version` body field; POST returns
  // `version: 1`; PUT returns the new post-update version. The frontend
  // captures it via `resolveEtag` and composes `If-Match` on the next PUT.
  version: number
  // S141 / TASK-14107 (B0) — present (possibly `null`) ONLY when this `User`
  // came from the per-user GET; absent from the create/PUT/list responses,
  // which don't serve it. Optional (not `| null`) for exactly that reason —
  // "not fetched from the GET yet" is a real, distinct third state from "GET
  // said nothing is scheduled".
  scheduledAgreementCode?: ScheduledAgreementCodeChange | null
}

/**
 * S112 / TASK-11203 — the honest PUT `/api/admin/users/{userId}` response shape
 * (the spec `UserUpdatedResponse`): unlike the GET/POST shapes it carries NO
 * `username`. The previous hand-written `apiFetchWithEtag<User>` claimed it did —
 * a silent lie the typed switch surfaced (consumers merge over the previous user
 * snapshot to retain `username`; see `useEditPerson.saveEdit`).
 *
 * S113 — the GENERATED spec type verbatim (the hand-written duplicate deleted).
 */
export type UserUpdated = components['schemas']['StatsTid.Backend.Api.Contracts.UserUpdatedResponse']

// S112 / TASK-11203 — CORRECTED to the REAL wire shape (the spec
// `UserRoleAssignmentItem`). The previous hand-written interface claimed
// `userId` / `grantedAt` / `grantedBy` — fields the backend NEVER served (it
// serves `assignedAt` / `assignedBy` and no per-item `userId`), so the roles
// table rendered blank cells (the S97→S100 wrong-expectation class, caught by
// the typed switch + drift guard).
//
// S113 / TASK-11301 — local VIEW type read from BOTH the list GET (the spec
// `UserRoleAssignmentItem`, `assignedBy: string`) and the grant POST (the spec
// `RoleGrantResponse`, `assignedBy: string | null` — the backend declares the
// actor id nullable there). The strict types SURFACED that the previous
// `assignedBy: string` claim was a lie for the grant path (invisible to the
// S111 field-NAME-only guard) — widened to the honest `string | null` union.
export interface RoleAssignment {
  assignmentId: string
  roleId: string
  orgId: string | null
  scopeType: string
  expiresAt: string | null
  assignedAt: string
  assignedBy: string | null
}

/**
 * Standard wrapper for response entities that carry a row-version concurrency
 * token. Mirrors `useEmployeeProfile.ts` shape so consumers can compose the
 * `If-Match` header from `etag` and re-stamp local state with `version` after
 * each successful mutation.
 */
export type WithEtag<T> = T & { etag: string; version: number }

/**
 * Status-tagged error thrown by `createOrganization` (S99 Step-7a FIX 2) so the
 * merged "Organisation & medarbejdere" admin page's create dialog can branch on
 * `status` (409 -> friendly "name already exists" copy) without re-reading the
 * response. Mirrors the shape of `OrgStructureError`.
 */
export interface OrgMutationError extends Error {
  status: number
}

function makeOrgMutationError(status: number, message: string): OrgMutationError {
  // Object.assign (not an `as` cast) — this file is on the S112 no-`as` surface.
  return Object.assign(new Error(message), { status })
}

export function useOrganizations() {
  const [organizations, setOrganizations] = useState<Organization[]>([])
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const latestOrganizationsRequestId = useRef(0)

  const fetchOrganizations = useCallback(async () => {
    const requestId = ++latestOrganizationsRequestId.current
    setLoading(true)
    setError(null)
    // S111 / TASK-11102 — typed via the OpenAPI path key (response type DERIVED
    // from the spec; no hand-written `T`). `result.data` is the strict spec
    // `OrgListItem[]`, DIRECTLY assignable to the `Organization[]` view (S113 —
    // a dropped/renamed spec field is a `tsc` error here).
    const result = await apiClient.get('/api/admin/organizations')
    // S126 / F2 — a newer request superseded this one while it was in flight; drop it.
    if (requestId !== latestOrganizationsRequestId.current) return
    if (result.ok) {
      setOrganizations(result.data)
    } else {
      setError(result.error)
    }
    setLoading(false)
  }, [])

  useEffect(() => { fetchOrganizations() }, [fetchOrganizations])

  // S99 / TASK-9901 — name-only create. The S99 backend adaptation lets the
  // POST accept a NAME-ONLY body (`orgId` generated server-side; `agreementCode`
  // / `okVersion` defaulted server-side — they are vestigial, NOT a property of
  // the org tree per the handoff). `orgType` + `parentOrgId` come from the dialog
  // context (MAO = root, no parent; ORGANISATION needs a MAO parent). The old
  // explicit-orgId/agreement form still works (backward-compat) — both fields are
  // optional here.
  const createOrganization = async (body: {
    orgName: string
    orgType: string
    parentOrgId?: string | null
    orgId?: string
    agreementCode?: string
  }) => {
    // S112 — typed structured POST (201 → the strict spec `OrganizationResponse`,
    // directly assignable to the `Organization` view — S113).
    const result = await apiClient.post('/api/admin/organizations', { body })
    // S99 Step-7a FIX 2 — carry the HTTP status so the merged-admin page's create
    // dialog's 409 branch (`dupOrMessage`) can fire (mirrors
    // useOrganizationStructure). For ORGANISATION/MAO a 409 is effectively
    // unreachable (server-generated orgId + no name-uniqueness).
    if (!result.ok) throw makeOrgMutationError(result.status, result.error)
    await fetchOrganizations()
    return result.data
  }

  // S99 — name-only rename. The backend COALESCEs null agreement/ok to the
  // existing values (`AdminEndpoints.cs:254-256`), so a name-only PUT is SAFE
  // (it keeps the existing agreement/ok) — we deliberately do NOT surface or
  // re-send overenskomst/OK-version (the handoff forbids them on the org tree).
  const updateOrganization = async (orgId: string, body: { orgName: string }) => {
    const result = await apiClient.put('/api/admin/organizations/{orgId}', {
      params: { path: { orgId } },
      body,
    })
    if (!result.ok) throw new Error(result.error)
    await fetchOrganizations()
    return result.data
  }

  return { organizations, loading, error, fetchOrganizations, createOrganization, updateOrganization }
}

/**
 * Structured error thrown by `updateUser` so the page can branch on `status`
 * (412 -> banner-with-retry) vs generic failure. Mirrors the shape used by
 * `useEmployeeProfile.ts` so the two admin pages share the same handler
 * skeleton.
 */
export interface UserMutationError extends Error {
  status: number
  body?: {
    error?: string
    expectedVersion?: number
    actualVersion?: number
    /** The transfer refusals' shape (AdminEndpoints 400, `error` "Transfer date validation failed"). The error's own message is the raw response body, so a screen that does not map `fields` shows that body. */
    fields?: { field?: string; code?: string; nearestValid?: string[] }[]
  }
}

function makeUserMutationError(
  status: number,
  errorMsg: string,
  body: UserMutationError['body'],
): UserMutationError {
  // Object.assign (not an `as` cast) — this file is on the S112 no-`as` surface.
  return Object.assign(new Error(errorMsg), { status, body })
}

/** S113 — the 412 error payload is UNDECLARED in the spec (error bodies are not
    typed), so it arrives as `unknown`. This type guard (not an `as` cast — the
    file is on the no-`as` surface) passes the SAME runtime object through when it
    is an object; the target's members are all optional, so the claim is
    structurally sound (same trust level as the deleted S111 coercion helper). */
function isUserMutationErrorBody(body: unknown): body is NonNullable<UserMutationError['body']> {
  return typeof body === 'object' && body !== null
}

// S112 — generalized over the response entity (the PUT response is the narrower
// `UserUpdated`, the GET/POST responses are the full `User`).
function withResponseEtag<T extends { version: number }>(data: T, etag: string | null): WithEtag<T> {
  const { etag: resolvedEtag } = resolveEtag(etag, data)
  return {
    ...data,
    etag: resolvedEtag ?? formatVersionAsIfMatch(data.version),
    version: data.version,
  }
}

export function useOrgUsers(orgId: string) {
  const [users, setUsers] = useState<User[]>([])
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const latestUsersRequestId = useRef(0)

  const fetchUsers = useCallback(async () => {
    if (!orgId) return
    const requestId = ++latestUsersRequestId.current
    setLoading(true)
    setError(null)
    // S115 / TASK-11502 — SWITCHED (the S112 survivor closes): the backend
    // typed this read in TASK-11501. The strict spec `OrgUserListItem[]`
    // assigns directly to the `User[]` view (its extra `employmentCategory`
    // is additive; every `User` member is present and identically typed).
    const result = await apiClient.get('/api/admin/organizations/{orgId}/users', {
      params: { path: { orgId } },
    })
    // S126 / F2 — a newer request superseded this one while it was in flight; drop it.
    if (requestId !== latestUsersRequestId.current) return
    if (result.ok) {
      setUsers(result.data)
    } else {
      setError(result.error)
    }
    setLoading(false)
  }, [orgId])

  useEffect(() => { fetchUsers() }, [fetchUsers])

  /**
   * Per-user GET — captures the ETag header at fetch time so the next PUT
   * can compose `If-Match`. Mirrors `useEmployeeProfile.useEmployeeProfile`
   * (S31 TASK-3109) shape. Consumes the new S35 TASK-3506 GET endpoint
   * `/api/admin/users/{userId}` which returns the current row-version as
   * both an `ETag` header and a `version` body field.
   */
  const fetchUser = async (userId: string): Promise<WithEtag<User>> => {
    // S112 — typed etag GET (the strict spec `UserDetailResponse`, directly
    // assignable to the `User` view — S113).
    const result = await apiFetchWithEtag('/api/admin/users/{userId}', {
      method: 'GET',
      params: { path: { userId } },
    })
    if (!result.ok) throw new Error(result.error)
    const { data, etag } = result.data
    return withResponseEtag(data, etag)
  }

  /**
   * POST `/api/admin/users` (S35 TASK-3506). The backend returns
   * `ETag: "1"` for the newly-minted row plus `version: 1` in the body so
   * a follow-up edit can compose `If-Match` against version 1 without an
   * intermediate GET.
   *
   * S112 — the body is the spec `CreateUserRequest` verbatim (it REQUIRES
   * `userId` / `okVersion`, which the previous hand-written signature falsely
   * marked optional — every live caller already supplied both; the create
   * would 400 without them). Response = the spec `UserCreatedResponse`
   * (`_UserCreatedDrift`).
   */
  const createUser = async (
    body: components['schemas']['StatsTid.Backend.Api.Endpoints.AdminEndpoints.CreateUserRequest'],
  ): Promise<WithEtag<User>> => {
    const result = await apiFetchWithEtag('/api/admin/users', {
      method: 'POST',
      body,
    })
    if (!result.ok) {
      throw makeUserMutationError(
        result.status,
        result.error,
        isUserMutationErrorBody(result.body) ? result.body : undefined,
      )
    }
    await fetchUsers()
    const { data, etag } = result.data
    return withResponseEtag(data, etag)
  }

  /**
   * PUT `/api/admin/users/{userId}` (S35 TASK-3506). Carries
   * `If-Match: "<version>"` from the most recent GET / POST / prior PUT.
   * On 412 stale-version the backend returns a structured body with
   * `expectedVersion` / `actualVersion`; this hook bubbles the structured
   * error (status + body) so `UserManagement.tsx` can render the
   * banner-with-retry per the S25/S29/S30 precedent.
   *
   * S34 TASK-3409 (ADR-023 D8). `effectiveFrom` remains required on the wire —
   * the backend `UpdateUserRequest` DTO carries a non-nullable `DateOnly
   * EffectiveFrom`.
   *
   * ⚠ This comment was wrong TWICE over and is corrected here (S142 Step-7a).
   * It said the value is "validated against `DateTime.UtcNow`" and that the
   * frontend should "stamp today (UTC) so the validator passes". The validator
   * was REMOVED in S141 (a future-dated change is legal), and since S142 the
   * server's day is the COPENHAGEN business day, not UTC.
   *
   * If you need "today" here, call `useCalendarToday()` from
   * `src/contexts/CalendarContext.tsx` (S143 / TASK-14313 / ADR-042) — never
   * `new Date().toISOString().slice(0,10)`, never the browser's own day, and
   * — as of S143 — never `copenhagenToday()` (`src/lib/copenhagenDate.ts`)
   * either for a value that gets STORED or validated: that helper is the
   * right CALENDAR (Europe/Copenhagen) but the wrong AUTHORITY (the device's
   * clock, not the server's). A Danish user working after midnight, or one
   * whose laptop clock has simply drifted, would have their change recorded
   * as effective on the WRONG day either way. That defect is what S142 (the
   * calendar) and S143 (the authority) removed; this comment was instructing
   * the next author to put a version of it back.
   */
  const updateUser = async (
    userId: string,
    // S109 / TASK-10902 — `unitId` is the CROSS-Organisation TRANSFER's atomic
    // landing unit (the backend `UpdateUserRequest.UnitId`, applied IFF the PUT is
    // a transfer = `primaryOrgId` changed; ignored on a non-transfer PUT). The
    // placement router (usePlacement) sets it ONLY on a transfer so the move
    // re-anchors edges + applies the unit in ONE call; a same-Organisation unit
    // change goes through `PUT /users/{id}/unit` instead (never here). Omitted ⇒
    // not serialized (the same-Org path).
    body: {
      effectiveFrom?: string
      displayName?: string
      email?: string
      primaryOrgId?: string
      agreementCode?: string
      unitId?: string | null
      // S141 / OQ-6 (a) — agreement code is a SECOND dated field on this same
      // PUT (see `agreementCode` above). Set ONLY when a scheduled agreement
      // change exists and HR chose to carry the edit into it; omitted =
      // "apply until the scheduled change" (the default).
      carryForwardToScheduledChange?: boolean
    },
    ifMatch: string,
  ): Promise<WithEtag<UserUpdated>> => {
    // S112 — typed etag PUT. NOTE the honest return type: the PUT response is
    // the spec `UserUpdatedResponse` (NO `username`) — see `UserUpdated`.
    const result = await apiFetchWithEtag('/api/admin/users/{userId}', {
      method: 'PUT',
      params: { path: { userId } },
      ifMatch,
      body,
    })
    if (!result.ok) {
      throw makeUserMutationError(
        result.status,
        result.error,
        // The 412 body is an (undeclared) error payload — runtime-narrowed at
        // the same trust boundary (see `isUserMutationErrorBody`).
        isUserMutationErrorBody(result.body) ? result.body : undefined,
      )
    }
    await fetchUsers()
    const { data, etag } = result.data
    return withResponseEtag(data, etag)
  }

  return { users, loading, error, fetchUsers, fetchUser, createUser, updateUser }
}

export function useUserRoles(userId: string) {
  const [roles, setRoles] = useState<RoleAssignment[]>([])
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const latestRolesRequestId = useRef(0)

  const fetchRoles = useCallback(async () => {
    if (!userId) return
    const requestId = ++latestRolesRequestId.current
    setLoading(true)
    setError(null)
    // S112 — typed via the spec path key (the strict bare
    // `UserRoleAssignmentItem[]`, directly assignable to the view — S113).
    const result = await apiClient.get('/api/admin/users/{userId}/roles', {
      params: { path: { userId } },
    })
    // S126 / F2 — a newer request superseded this one while it was in flight; drop it.
    if (requestId !== latestRolesRequestId.current) return
    if (result.ok) {
      setRoles(result.data)
    } else {
      setError(result.error)
    }
    setLoading(false)
  }, [userId])

  useEffect(() => { fetchRoles() }, [fetchRoles])

  const grantRole = async (body: { userId: string; roleId: string; orgId?: string; scopeType: string; expiresAt?: string }) => {
    // S112 — typed structured POST (201 → the strict spec `RoleGrantResponse`,
    // directly assignable to the `RoleAssignment` view — S113; its nullable
    // `assignedBy` is why the view carries `string | null`).
    const result = await apiClient.post('/api/admin/roles/grant', { body })
    if (!result.ok) throw new Error(result.error)
    await fetchRoles()
    return result.data
  }

  const revokeRole = async (body: { userId: string; assignmentId: string }) => {
    // S112 — the spec `RevokeRoleRequest` carries ONLY { assignmentId, reason? }.
    // The previously-sent `userId` was never part of the backend contract
    // (ignored server-side) and is no longer serialized; the hook signature
    // keeps it so callers stay untouched.
    const result = await apiClient.post('/api/admin/roles/revoke', {
      body: { assignmentId: body.assignmentId },
    })
    if (!result.ok) throw new Error(result.error)
    await fetchRoles()
  }

  return { roles, loading, error, fetchRoles, grantRole, revokeRole }
}

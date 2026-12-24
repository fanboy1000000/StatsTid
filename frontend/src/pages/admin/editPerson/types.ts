// S76b / TASK-7602 — shared types for the unified EditPersonDrawer + its
// per-section field modules and the save-orchestration hook (useEditPerson).
//
// The drawer is built as a SHELL + per-section modules (Codex/Reviewer W: do
// NOT recreate the UserManagement god-component). These types are the contract
// between the shell, the sections, and the hook.

import type { Organization } from '../../../hooks/useAdmin'

/** Agreement codes offered in the stamdata section (mirrors UserManagement). */
export const AGREEMENT_CODES = ['AC', 'HK', 'PROSA'] as const

/**
 * The actor's coarse capability for the HR-gated sections (Profile +
 * Entitlement). OQ-5b: a non-HR LocalAdmin sees neither the HR sections nor the
 * HR create fields; an honest 403 from any HR PUT still surfaces per-section.
 */
export interface ActorCapabilities {
  /** HR-capable — may read/write the employee-profile + entitlement fields. */
  isHr: boolean
}

/**
 * Whether an actor role is HR-capable for the employee-profile + entitlement
 * endpoints = **LocalHR and above** (the `HROrAbove` policy set). The role ladder
 * ranks LocalAdmin (level 2) ABOVE LocalHR (level 3) and `IsAtLeast(actual, req)
 * = level(actual) <= level(req)`, so `IsAtLeast(LocalAdmin, LocalHR)` is TRUE —
 * a LocalAdmin's scope DOES satisfy the S76 B1 LocalHR floor and a LocalAdmin
 * CAN edit the HR fields (for persons in its scope). The only DENY is the
 * per-target OUT-OF-SCOPE / mixed-role case, which the server enforces with an
 * honest 403 (OQ-5b) — NOT a reason to hide the HR sections from every admin.
 * Mirrors `hasMinRole(role, 'LocalHR')` (HR-or-above) used by UserManagement.
 */
const HR_CAPABLE_ROLES = new Set(['GlobalAdmin', 'LocalAdmin', 'LocalHR'])

export function isHrCapable(role: string | null): boolean {
  return role !== null && HR_CAPABLE_ROLES.has(role)
}

/** The stamdata (users-row) form fields — always editable (LocalAdmin floor). */
export interface StamdataFields {
  displayName: string
  email: string
  primaryOrgId: string
  agreementCode: string
}

/** The employee-profile form fields — HR-gated. S103/TASK-10304: the enhed
    display label + structured tag set were REMOVED (Enhedsspor Phase 1a). */
export interface ProfileFields {
  // String-typed for the controlled number input; parsed at save (parseFloat
  // discipline per S31 EmployeeProfileEditor).
  partTimeFraction: string
  position: string
}

/** The per-employee entitlement form fields — HR-gated. */
export interface EntitlementFields {
  // ISO yyyy-MM-dd strings ('' = none).
  birthDate: string
  employmentStartDate: string
  childSickEligible: boolean
}

/** Create-only credentials (the backend REQUIRES username+password at create). */
export interface CreateCredentials {
  userId: string
  username: string
  password: string
}

/** A part-time fraction as typed ("0,8" and "0.800" alike), or NaN. */
export function readFraction(typed: string): number {
  const t = typed.trim().replace(',', '.')
  return t === '' ? Number.NaN : Number(t)
}

// The one meaning of "unchanged": the save, the drawer's ticks and the planned values that follow the
// date all compare with these, so a value typed another way is not a change in one of them only.
export function sameFraction(a: string | number, b: string | number): boolean {
  const read = (v: string | number) => (typeof v === 'number' ? v : readFraction(v))
  return read(a) === read(b)
}
export function sameText(a: string | null | undefined, b: string | null | undefined): boolean {
  return (a ?? '').trim() === (b ?? '').trim()
}

export type { Organization }

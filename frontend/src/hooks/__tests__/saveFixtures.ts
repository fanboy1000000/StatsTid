// What the drawer hands the save hooks, built from a person on the fake server (S156, K6).
// One place, so that a member the implementation adds to `EditLiveState` is added here once.

import type { EditLiveState, EditSaveInput } from '../useEditPerson'
import type { PersonServer } from '../../pages/admin/enhedsspor/__tests__/personServer'

export const TODAY = '2026-07-16'

/** The answer K6 adds to both save results. Read through this helper: TypeScript does not know the
    two members before the code exists. */
export interface SaveStep {
  field: string
  outcome: 'stored' | 'refused' | 'uncertain' | 'notTried'
  typed?: string
  reason?: string
}
export function answer(result: unknown): { verdict?: string; steps?: SaveStep[] } {
  return result as { verdict?: string; steps?: SaveStep[] }
}
export const outcomes = (result: unknown) => answer(result).steps?.map((s) => [s.field, s.outcome])

export function liveFor(server: PersonServer, id = 'anna'): EditLiveState {
  const p = server.person(id)
  return {
    user: server.userAs(id),
    profile: {
      employeeId: id,
      partTimeFraction: p.partTimeFraction,
      position: p.position,
      isPartTime: p.partTimeFraction < 1,
      version: p.version,
      etag: `"${p.version}"`,
      scheduled: p.scheduledProfile,
    },
    birthDateVersion: p.version,
    birthDateInitial: p.birthDate ?? '',
    employmentStartVersion: p.version,
    employmentStartInitial: p.employmentStartDate ?? '',
    childSickRowExists: p.childSick !== null,
    childSickVersion: p.childSick?.version ?? null,
  }
}

/** The form as it is filled at the opening, with what HR changed laid over it. */
export function inputFor(
  server: PersonServer,
  change: {
    stamdata?: Partial<EditSaveInput['stamdata']>
    profile?: Partial<EditSaveInput['profile']>
    entitlement?: Partial<EditSaveInput['entitlement']>
    rest?: Partial<EditSaveInput>
  } = {},
  id = 'anna',
): EditSaveInput {
  const p = server.person(id)
  return {
    stamdata: {
      displayName: p.displayName,
      email: p.email ?? '',
      primaryOrgId: p.primaryOrgId,
      agreementCode: p.agreementCode,
      ...change.stamdata,
    },
    profile: { partTimeFraction: p.partTimeFraction.toFixed(3), position: p.position ?? '', ...change.profile },
    entitlement: {
      birthDate: p.birthDate ?? '',
      employmentStartDate: p.employmentStartDate ?? '',
      childSickEligible: p.childSick?.eligible ?? false,
      ...change.entitlement,
    },
    childSickDirty: change.entitlement?.childSickEligible !== undefined,
    isHr: true,
    ...change.rest,
  }
}

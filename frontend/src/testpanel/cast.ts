// The cast file typed. Read by the panel and, behind the gate, the login page; imported by no
// product code (AC-5).
import castFile from './testpanel-cast.json'

export interface CastPerson {
  username: string
  name: string
  roleId: string
  roleLabel: string
  agreementCode: string
  okVersion: string
  use: string
  partTimeFraction?: number
  leader?: string
  guaranteedMonth?: string
}

export interface Cast {
  schema: number
  demoPassword: string
  people: CastPerson[]
}

export const cast: Cast = castFile

/** The demo load's usernames (`demo_admin`, `demo_<organisation>_<number>`): the only people the panel
    logs in as. The shared password also opens other test accounts, which are not the panel's. */
export function isDemoUsername(username: string): boolean {
  return /^demo_(admin|[a-z0-9]+_\d{4,})$/.test(username)
}

export function castPerson(username: string | null | undefined): CastPerson | undefined {
  return cast.people.find(p => p.username === username)
}

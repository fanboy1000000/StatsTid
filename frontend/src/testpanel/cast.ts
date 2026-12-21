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

export function castPerson(username: string | null | undefined): CastPerson | undefined {
  return cast.people.find(p => p.username === username)
}

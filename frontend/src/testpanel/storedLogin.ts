// The login the app keeps in localStorage. The keys are the app's own (AuthContext.tsx,
// lib/api.ts); the panel's blank page and the renewal write them without the app's providers.
//
// shortcut(QUAL-BF-021): writes the app's stored-login keys itself instead of going through
// AuthContext; upgrade when the login moves to Statens SSO (QUAL-303).
import { decodeJwt } from '../lib/jwt'

const TOKEN_KEY = 'statstid_token'
const USER_KEY = 'statstid_user'

export function storeLogin(token: string, employeeId: string, role: string): void {
  localStorage.setItem(TOKEN_KEY, token)
  localStorage.setItem(USER_KEY, JSON.stringify({ employeeId, role }))
}

export function clearStoredLogin(): void {
  localStorage.removeItem(TOKEN_KEY)
  localStorage.removeItem(USER_KEY)
}

/** The stored login's token, or null when nobody is logged in. */
export function storedLoginToken(): string | null {
  return localStorage.getItem(TOKEN_KEY)
}

/** The stored login's person (the JWT `sub`), or null when nobody is logged in. */
export function storedLoginSubject(): string | null {
  const token = storedLoginToken()
  if (!token) return null
  try {
    return decodeJwt(token).sub
  } catch {
    return null
  }
}

// The blank page (`/__test/`, served by the dev server in test mode): leaves nothing of the app
// running, logs in as the target person and lands on the page for their role. It uses no React. The entry that runs it is blankEntry.ts.
//   /__test/?user=<username>[&year=<y>&month=<m>]
import type { components } from '../lib/api-types'
import { cast, isDemoUsername } from './cast'
import { landingPath } from './landing'
import { clearStoredLogin, storeLogin } from './storedLogin'
import { acquireTabLock } from './tabLock'
import * as t from './texts'

type LoginResponse = components['schemas']['StatsTid.Backend.Api.Contracts.LoginResponse']

function show(text: string, linkTo?: string) {
  document.body.textContent = ''
  const p = document.createElement('p')
  p.textContent = text
  document.body.appendChild(p)
  if (linkTo) {
    const a = document.createElement('a')
    a.href = linkTo
    a.textContent = t.BLANK_TO_LOGIN
    document.body.appendChild(a)
  }
}

/** Runs the switch's login. `locks` and `go` are injected so a test can drive it. */
export async function runBlankPage(
  locks: Pick<LockManager, 'request'> | undefined = navigator.locks,
  go: (url: string) => void = url => window.location.replace(url),
): Promise<void> {
  document.title = t.SWITCHING
  const lock = await acquireTabLock(locks)
  if (!lock.granted) return show(t.SECOND_TAB)

  const params = new URLSearchParams(window.location.search)
  const user = params.get('user') ?? ''
  const year = Number(params.get('year'))
  const month = Number(params.get('month'))
  const known = Number.isInteger(year) && year > 0 && Number.isInteger(month) && month >= 1 && month <= 12

  // Refused before anything changes: the address can be typed by hand, past the strip's field.
  if (!isDemoUsername(user)) return show(t.NOT_A_DEMO_USER, '/')

  // Nothing of the previous person remains, even if this login fails.
  clearStoredLogin()
  show(`${t.SWITCHING}: ${user} …`)
  try {
    const res = await fetch('/api/auth/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ username: user, password: cast.demoPassword }),
    })
    if (!res.ok) return show(`${t.BLANK_FAILED}: HTTP ${res.status}`, '/')
    const data: LoginResponse = await res.json()
    storeLogin(data.token, data.employeeId, data.role)
    go(landingPath(data.role, known ? { year, month } : null))
  } catch (err) {
    show(`${t.BLANK_FAILED}: ${err instanceof Error ? err.message : String(err)}`, '/')
  }
}

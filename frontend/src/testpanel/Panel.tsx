// The strip: who you are, the cast, "Skift til min leder", "Tilbage til medarbejderen", the field
// for any other demo user, the switch's waiting state and stop notice, and the notice slot the
// login renewal uses. It lives in its own React root outside the app's providers and outside
// RequireAuth's loading gate, so it is reachable while the loading screen shows.
import { useEffect, useRef, useState, useSyncExternalStore, type FormEvent } from 'react'
import { Button } from '../components/ui/Button'
import { Input } from '../components/ui/Input'
import { cast, castPerson, isDemoUsername } from './cast'
import { getPanelNotice, subscribePanelNotice } from './notice'
import { readCameFrom, type Switcher } from './switcher'
import { storedLoginSubject } from './storedLogin'
import * as t from './texts'
import styles from './panel.module.css'

// Shared with panel.module.css (the `html[data-testpanel-reserved]` rule and the variable it reads).
const RESERVED_ATTR = 'data-testpanel-reserved'
const STRIP_HEIGHT_VAR = '--testpanel-strip-height'

// The strip is fixed to the bottom of the window. The app's shell is exactly one window tall and
// scrolls inside itself; a screen outside the shell (login, loading, error) grows with its
// content and scrolls the document. While the strip is mounted it publishes its own measured
// height; panel.module.css caps the shell's height by it (the other screens have no header and
// only a min-height, so they are not matched and keep growing with their content) and pads the
// document by it, so the page's controls can be scrolled above the strip. Layers the product pins
// to the window (dialogs, drawers, toasts, dropdowns) are not reached by that: the strip sits below
// them (z-index in panel.module.css).
// Both the attribute and the variable are removed when the panel unmounts.
function useReserveSpace(strip: { current: HTMLElement | null }) {
  useEffect(() => {
    const el = strip.current
    if (!el) return
    const root = document.documentElement
    const reserve = () => root.style.setProperty(STRIP_HEIGHT_VAR, `${el.offsetHeight}px`)
    reserve()
    root.setAttribute(RESERVED_ATTR, '')
    // jsdom (the panel's unit tests) has no ResizeObserver; every real browser has.
    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(reserve)
    observer?.observe(el)
    return () => {
      observer?.disconnect()
      root.removeAttribute(RESERVED_ATTR)
      root.style.removeProperty(STRIP_HEIGHT_VAR)
    }
  }, [strip])
}

export function Panel({ switcher }: { switcher: Switcher }) {
  const state = useSyncExternalStore(switcher.subscribe, switcher.getState)
  const notice = useSyncExternalStore(subscribePanelNotice, getPanelNotice)
  const [sub, setSub] = useState(storedLoginSubject)
  const [other, setOther] = useState('')
  const [refused, setRefused] = useState(false)
  const strip = useRef<HTMLElement>(null)
  useReserveSpace(strip)

  // The login page and the app change the stored login without telling the panel.
  useEffect(() => {
    const id = setInterval(() => setSub(storedLoginSubject()), 1000)
    return () => clearInterval(id)
  }, [])

  const me = castPerson(sub)
  const leader = castPerson(me?.leader)
  const cameFromName = readCameFrom()
  const busy = state.phase !== 'idle'

  const submitOther = (e: FormEvent) => {
    e.preventDefault()
    const name = other.trim()
    if (!name) return
    if (!isDemoUsername(name)) return setRefused(true)
    switcher.start(name, null)
  }

  return (
    <section ref={strip} aria-label={t.PANEL_TITLE} className={styles.strip}>
      <div className={styles.row}>
        <strong>{t.PANEL_TITLE}</strong>
        <span>{sub ? `${t.STRIP_SIGNED_IN_AS} ${me?.name ?? sub}${me ? ` (${me.roleLabel})` : ''}` : t.STRIP_NOBODY}</span>
        {leader && (
          <Button size="sm" disabled={busy} onClick={() => switcher.start(leader.username, sub)}>
            {t.SWITCH_TO_LEADER}
          </Button>
        )}
        {cameFromName && cameFromName !== sub && (
          <Button size="sm" disabled={busy} onClick={() => switcher.start(cameFromName, null)}>
            {t.BACK_TO_EMPLOYEE}
          </Button>
        )}
        <div role="group" aria-label={t.CAST_GROUP_LABEL} className={styles.cast}>
          {cast.people.map(p => (
            <Button
              key={p.username}
              size="sm"
              variant={p.username === sub ? 'primary' : 'secondary'}
              aria-current={p.username === sub || undefined}
              disabled={busy}
              onClick={() => switcher.start(p.username, null)}
            >
              {p.name}
            </Button>
          ))}
        </div>
        <form onSubmit={submitOther} className={styles.other}>
          <label htmlFor="testpanel-other-user">{t.OTHER_USER_LABEL}</label>
          <Input
            id="testpanel-other-user"
            value={other}
            onChange={e => { setOther(e.target.value); setRefused(false) }}
            disabled={busy}
            error={refused}
            aria-describedby={refused ? 'testpanel-other-user-error' : undefined}
          />
          <Button type="submit" size="sm" disabled={busy || other.trim() === ''}>
            {t.OTHER_USER_BUTTON}
          </Button>
        </form>
      </div>
      {refused && (
        <p id="testpanel-other-user-error" role="alert" className={styles.line}>{t.NOT_A_DEMO_USER}</p>
      )}
      {state.phase === 'waiting' && (
        <p role="status" className={styles.line}>{t.SWITCHING} …</p>
      )}
      {state.phase === 'stopped' && (
        <div role="alert" className={styles.line}>
          <strong>{t.SWITCH_STOPPED}</strong>
          <span>{state.reason === 'flush' ? t.STOP_REASON_FLUSH : t.STOP_REASON_WRITE}</span>
          <Button size="sm" variant="danger" disabled={state.flushPending} aria-busy={state.flushPending || undefined} onClick={switcher.proceed}>
            {t.SWITCH_ANYWAY}
          </Button>
          <Button size="sm" variant="secondary" onClick={switcher.stay}>{t.STAY}</Button>
        </div>
      )}
      {notice && (
        <p role="status" className={styles.line}>
          <span>{notice.text}</span>
          {notice.action && (
            <Button size="sm" variant="secondary" onClick={notice.action.onClick}>{notice.action.label}</Button>
          )}
        </p>
      )}
    </section>
  )
}

export function SecondTabNotice() {
  return (
    <section aria-label={t.PANEL_TITLE} className={styles.strip}>
      <p role="alert" className={styles.line}>{t.SECOND_TAB}</p>
    </section>
  )
}

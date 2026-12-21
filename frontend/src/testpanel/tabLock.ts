// One tab at a time in test mode (Web Locks). The login is shared by every tab in the browser, so a
// waiting save in a second tab would go out under the login the first tab just set. A closed or
// crashed tab frees the lock by itself.

export const TAB_LOCK_NAME = 'statstid-testpanel-tab'

export interface TabLock {
  granted: boolean
  /** Ends the hold (the browser does this itself when the tab closes); answers when it is free. */
  release(): Promise<void>
}

/** Without Web Locks the lock cannot be taken, and a tab that cannot prove it is alone must not
    start the app. */
export async function acquireTabLock(locks: Pick<LockManager, 'request'> | undefined = navigator.locks): Promise<TabLock> {
  if (!locks) return { granted: false, release: () => Promise.resolve() }
  let end: () => void = () => {}
  const held = new Promise<void>(resolve => { end = resolve })
  let done: Promise<unknown> = Promise.resolve()
  const granted = await new Promise<boolean>(resolve => {
    done = locks.request(TAB_LOCK_NAME, { mode: 'exclusive', ifAvailable: true }, async lock => {
      resolve(lock !== null)
      if (lock) await held
    })
  })
  return { granted, release: () => { end(); return done.then(() => undefined) } }
}

// Test mode's start: main.tsx hands the app's start to the panel. The panel takes the tab lock,
// installs the request record, draws the strip and only then starts the app. A second tab shows
// its notice and never starts the app, so it sends nothing.
import { createRoot } from 'react-dom/client'
import { createLoginKeeper, type LoginKeeper } from './loginKeeper'
import { Panel, SecondTabNotice } from './Panel'
import { installRequestRecorder } from './requestRecord'
import { createSwitcher } from './switcher'
import { acquireTabLock } from './tabLock'

export interface StartedPanel {
  stop(): void
}

export async function startPanel(
  startApp: () => void,
  locks: Pick<LockManager, 'request'> | undefined = navigator.locks,
): Promise<StartedPanel> {
  const lock = await acquireTabLock(locks)
  const host = document.createElement('div')
  document.body.appendChild(host)
  const root = createRoot(host)
  let recorder: ReturnType<typeof installRequestRecorder> | null = null
  let keeper: LoginKeeper | null = null

  if (lock.granted) {
    keeper = createLoginKeeper()
    recorder = installRequestRecorder(keeper)
    root.render(<Panel switcher={createSwitcher(recorder)} />)
    startApp()
  } else {
    root.render(<SecondTabNotice />)
  }

  return {
    stop() {
      root.unmount()
      host.remove()
      recorder?.remove()
      keeper?.stop()
      void lock.release()
    },
  }
}

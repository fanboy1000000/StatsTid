import { useEffect, useRef, useState } from 'react'
import { useAuth } from '../../contexts/AuthContext'
import { endLogin, flushAndLock, type SaveKind } from '../../lib/pageSaves'
import { Badge } from '../ui/Badge'
import { Button } from '../ui/Button'
import { Dialog } from '../ui/Dialog'
import styles from './Header.module.css'

// What did not get through, in the order shown (saves first).
const NOTICE_LINES: Record<SaveKind, string> = {
  save: 'Nogle af dine seneste registreringer blev ikke gemt. Hvis du logger ud nu, kan de gå tabt.',
  approve: 'Din måned er måske ikke sendt til godkendelse. Hvis du logger ud nu, kan afsendelsen gå tabt.',
  preferences: 'Din ændring af rækkerne blev ikke gemt. Hvis du logger ud nu, kan den gå tabt.',
  agreement: 'Dine ændringer i overenskomsten er ikke gemt. Hvis du logger ud nu, går de tabt.',
}
const NOTICE_ORDER: SaveKind[] = ['save', 'approve', 'preferences', 'agreement']

export function Header() {
  const { user, role, orgId, logout } = useAuth()
  // 'waiting': the page is locked and its saves are being sent; 'notice': a save or an action did not
  // go through and the login is kept (QUAL-302).
  const [phase, setPhase] = useState<'idle' | 'waiting' | 'notice'>('idle')
  const [kinds, setKinds] = useState<SaveKind[]>([])
  // This header's own holder of the page lock. It is released on every path: logout, "Log ud
  // alligevel", "Bliv på siden", and unmount (the registry's count outlives a logout).
  const releaseRef = useRef<(() => void) | null>(null)
  const startedRef = useRef(false)
  const unmountedRef = useRef(false)

  useEffect(() => {
    unmountedRef.current = false
    return () => {
      unmountedRef.current = true
      releaseRef.current?.()
      releaseRef.current = null
    }
  }, [])

  const release = () => {
    releaseRef.current?.()
    releaseRef.current = null
    startedRef.current = false
  }

  const handleLogout = async () => {
    if (startedRef.current) return
    startedRef.current = true
    setPhase('waiting')
    const { release: releaseHolder, answer, shown } = flushAndLock()
    releaseRef.current = releaseHolder
    const { outcome, kinds: unsettled } = await answer
    if (unmountedRef.current) return // the unmount released the holder
    if (outcome === 'saved') {
      release()
      endLogin()
      logout()
      setPhase('idle')
      return
    }
    setKinds(unsettled.length > 0 ? unsettled : ['save'])
    setPhase('notice')
    shown()
  }

  const stay = () => {
    release()
    setPhase('idle')
  }

  const logoutAnyway = () => {
    release()
    endLogin() // before the login goes: what still waits must not be sent under the next one
    logout()
    setPhase('idle')
  }

  return (
    <header className={styles.header}>
      <h1 className={styles.title}>StatsTid</h1>
      <div className={styles.userSection}>
        {orgId && <span className={styles.orgLabel}>{orgId}</span>}
        <span className={styles.userId}>{user?.employeeId}</span>
        {role && <Badge variant="info">{role}</Badge>}
        <Button
          variant="ghost"
          size="sm"
          onClick={() => void handleLogout()}
          disabled={phase !== 'idle'}
          aria-busy={phase === 'waiting'}
        >
          {phase === 'waiting' ? 'Logger ud…' : 'Log ud'}
        </Button>
      </div>
      <Dialog
        open={phase === 'notice'}
        onOpenChange={(open) => { if (!open) stay() }}
        title="Ikke alt er gemt"
        description={NOTICE_ORDER.filter((k) => kinds.includes(k)).map((k) => NOTICE_LINES[k]).join(' ')}
      >
        <div className={styles.noticeActions}>
          {/* First in the dialog, so it takes the first focus: a repeated Enter stays, never logs out. */}
          <Button variant="secondary" onClick={stay} autoFocus>Bliv på siden</Button>
          <Button variant="danger" onClick={logoutAnyway}>Log ud alligevel</Button>
        </div>
      </Dialog>
    </header>
  )
}

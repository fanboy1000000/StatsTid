import { useEffect, useRef, useState } from 'react'
import { useAuth } from '../contexts/AuthContext'
import { formatMonthLabel } from '../lib/locale'
import { useFlexCapException } from '../hooks/useFlexCapException'
import { Button } from './ui/Button'
import { Dialog } from './ui/Dialog'
import { Alert } from './ui/Alert'
import styles from './FlexCapExceptionAction.module.css'

/**
 * S150 / TASK-15062 — the manager's flex cap exception for one person and one month (ADR-043 D6,
 * HRP-029): grant it, or revoke it, behind a confirm step that says what it does. Takes the person,
 * year and month so any screen can host it: the team overview's expanded row (TASK-15062) and HR's
 * person drawer, through `FlexCapExceptionSection` (TASK-15095).
 *
 * The server decides who may act and answers 403 / 409 / 412 / 428 / 404; this component never
 * hides or greys the action on a client-side authority rule and words each refusal by status in
 * Danish (the server's own reasons are English). The one thing it does not offer is the caller's
 * own row: the server refuses a decision on one's own balance (W2e-11), so the screen does not
 * invite it.
 */
export function flexCapExceptionErrorText(status: number, action: 'grant' | 'revoke'): string {
  switch (status) {
    case 403: return 'Du har ikke adgang til at bestemme undtagelser for denne medarbejder.'
    case 404: return 'Undtagelsen findes ikke længere. Visningen er opdateret.'
    case 409:
      return action === 'grant'
        ? 'Undtagelsen kunne ikke gives: der findes allerede en undtagelse for måneden, eller medarbejderen er flyttet til en anden organisation. Visningen er opdateret – prøv igen.'
        : 'Undtagelsen kunne ikke tilbagekaldes: den er allerede tilbagekaldt, eller medarbejderen er flyttet til en anden organisation. Visningen er opdateret – prøv igen.'
    case 412:
    case 428:
      return 'Undtagelsen er ændret, siden du åbnede den. Visningen er opdateret – prøv igen.'
    case 400: return 'Måneden kan ikke bruges til en undtagelse.'
    default: return 'Kunne ikke gemme undtagelsen. Prøv igen.'
  }
}

function danishDate(iso: string): string {
  return new Date(iso).toLocaleDateString('da-DK', {
    day: 'numeric', month: 'long', year: 'numeric', timeZone: 'Europe/Copenhagen',
  })
}

interface FlexCapExceptionActionProps {
  employeeId: string
  year: number
  month: number
  /** True when the host takes no writes (the locked person drawer). */
  disabled?: boolean
}

export function FlexCapExceptionAction(props: FlexCapExceptionActionProps) {
  const { user } = useAuth()
  if (user?.employeeId === props.employeeId) return null
  return <ExceptionPanel {...props} />
}

function ExceptionPanel({ employeeId, year, month, disabled = false }: FlexCapExceptionActionProps) {
  const { active, loading, error, grant, revoke } = useFlexCapException(employeeId, year, month)
  const [confirming, setConfirming] = useState(false)
  const [saving, setSaving] = useState(false)
  const [refusal, setRefusal] = useState<string | null>(null)
  const panelRef = useRef<HTMLDivElement>(null)
  const wasConfirming = useRef(false)
  const monthLabel = formatMonthLabel(year, month).toLowerCase()

  // Focus returns to the action when the confirm step closes. The Dialog gives it back to the button
  // that opened the step; this effect's later timeout focuses the panel's button as it stands then,
  // which also covers a button that was replaced meanwhile.
  useEffect(() => {
    if (confirming) { wasConfirming.current = true; return }
    if (!wasConfirming.current) return
    wasConfirming.current = false
    const t = setTimeout(() => panelRef.current?.querySelector('button')?.focus(), 0)
    return () => clearTimeout(t)
  }, [confirming])

  const confirm = async () => {
    setSaving(true)
    const action = active ? 'revoke' : 'grant'
    const result = await (active ? revoke() : grant())
    setSaving(false)
    setConfirming(false)
    setRefusal(result.ok ? null : flexCapExceptionErrorText(result.status, action))
  }

  return (
    <div ref={panelRef} className={styles.panel} data-testid={`flex-cap-exception-${employeeId}`}>
      <div>
        <strong>Undtagelse fra flexgrænsen</strong>
      </div>
      {loading ? (
        <div className={styles.muted}>Henter undtagelse…</div>
      ) : error ? (
        <div className={styles.muted}>Kunne ikke hente undtagelsen</div>
      ) : (
        <>
          <div>
            {active
              ? `Undtagelse givet af ${active.decidedBy} den ${danishDate(active.decidedAt)}.`
              : `Ingen undtagelse for ${monthLabel}.`}
          </div>
          <Button
            variant="secondary"
            size="sm"
            disabled={disabled}
            onClick={() => { setRefusal(null); setConfirming(true) }}
          >
            {active ? 'Tilbagekald undtagelsen' : 'Giv undtagelse fra flexgrænsen'}
          </Button>
        </>
      )}
      {refusal && <Alert variant="error" onDismiss={() => setRefusal(null)}>{refusal}</Alert>}
      <Dialog
        open={confirming}
        onOpenChange={next => { if (!next && !saving) setConfirming(false) }}
        title={active ? 'Tilbagekald undtagelsen' : 'Giv undtagelse fra flexgrænsen'}
        description={
          active
            ? `Flexgrænsen kan herefter fjerne timer over grænsen ved udgangen af ${monthLabel}. Er måneden allerede sendt til løn, kommer den på HR's opfølgningsliste.`
            : `Undtagelsen gælder kun ${monthLabel}. Ved månedens udgang fjerner flexgrænsen ikke timer over grænsen, så saldoen kan blive stående over grænsen. I en institution, hvor flexgrænsen udbetaler timerne 1:1, udbetales timerne over grænsen heller ikke ved månedens udgang. Opgørelsen ved fratrædelse eller udtrædelse af flexordningen ændres ikke af undtagelsen. Er måneden allerede sendt til løn, kommer den på HR's opfølgningsliste.`
        }
      >
        <div className={styles.actions}>
          <Button variant="ghost" onClick={() => setConfirming(false)} disabled={saving}>
            Annullér
          </Button>
          <Button onClick={confirm} disabled={saving || disabled}>
            {saving ? 'Gemmer…' : active ? 'Tilbagekald' : 'Giv undtagelse'}
          </Button>
        </div>
      </Dialog>
    </div>
  )
}

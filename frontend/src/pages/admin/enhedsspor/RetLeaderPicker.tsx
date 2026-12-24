// SPRINT-109 / TASK-10903 (Enhedsspor Phase 3b-2b) — the cross-unit "Ret" leader
// picker. A cross-unit-exception member (their PRIMARY leader sits OUTSIDE their
// own unit) is corrected by reassigning the edge to a leader of THEIR OWN unit.
// When that unit has EXACTLY ONE leader, "Ret" is one-click (the host does it
// directly); when it has SEVERAL peer (sideordnede) leaders, "Ret" opens THIS
// minimal picker — pre-filtered to the unit's OWN leaders, so the actor never
// silently lands on an arbitrary "first" pick. The chosen leader becomes the
// member's PRIMARY reporting edge (POST /api/admin/reporting-lines; the host owns
// the create-vs-supersede etag on the row's nullable primaryReportingLineVersion).
//
// Presentational: the host (StrukturPanel) owns the action state, fires the
// reporting-line POST, and surfaces the real errors (412 stale / 409 / 422) inline
// via the `error` prop, and the too-early offer via `notice`. Square corners, hairline borders, IBM Plex Sans — tokens.
//
// The host keys it by person, so a choice never carries over to the next one. It is built on the
// Radix dialog that `ui/Dialog` wraps, not on `ui/Dialog` itself, whose title, close cross and
// centred panel are another look.

import { useRef, useState, type ReactNode } from 'react'
import * as DialogPrimitive from '@radix-ui/react-dialog'
import { Button } from '../../../components/ui'
import styles from './RetLeaderPicker.module.css'

export interface RetLeaderOption {
  id: string
  name: string
}

interface RetLeaderPickerProps {
  /** The cross-unit-exception member being corrected (the dialog copy). */
  personName: string
  /** The member's own unit name (null = Organisation-homed). */
  unitName: string | null
  /** The unit's OWN leaders as they are now — the ONLY valid targets (never an arbitrary pick). */
  leaders: RetLeaderOption[]
  busy: boolean
  /** The leader already sent or refused for this person; else the first. */
  initialLeaderId?: string
  onSelect: (managerId: string) => void
  error: string | null
  notice: ReactNode
  onClose: () => void
  onSubmit: (managerId: string) => void
}

export function RetLeaderPicker({
  personName,
  unitName,
  leaders,
  busy,
  initialLeaderId,
  onSelect,
  error,
  notice,
  onClose,
  onSubmit,
}: RetLeaderPickerProps) {
  const [managerId, setManagerId] = useState<string>(
    leaders.some((l) => l.id === initialLeaderId) ? initialLeaderId! : leaders[0]?.id ?? '',
  )
  // The list can change under the open picker: a leader who left it is neither shown nor sent.
  const chosen = leaders.some((l) => l.id === managerId) ? managerId : ''
  // Opened by state, so Radix has no trigger to give the focus back to: what had it at the opening.
  const [opener] = useState(() => document.activeElement)
  const dialogRef = useRef<HTMLDivElement>(null)

  return (
    <DialogPrimitive.Root open onOpenChange={(open) => !open && onClose()}>
      <DialogPrimitive.Portal>
        <DialogPrimitive.Overlay className={styles.scrim} data-testid="ret-picker-scrim">
          <DialogPrimitive.Content
            ref={dialogRef}
            className={styles.dialog}
            aria-modal="true"
            onCloseAutoFocus={(event) => {
              event.preventDefault()
              if (opener instanceof HTMLElement && opener.isConnected) opener.focus()
            }}
          >
            <DialogPrimitive.Title asChild>
              <div className={styles.dialogHead}>Ret leder</div>
            </DialogPrimitive.Title>
            <div className={styles.dialogBody}>
              <DialogPrimitive.Description className={styles.dialogText}>
                Vælg en leder i {unitName ? <strong>{unitName}</strong> : 'enheden'} som{' '}
                <strong>{personName}</strong> skal referere til.
              </DialogPrimitive.Description>
              <label className={styles.dialogLabel} htmlFor="ret-leader-select">
                Nærmeste leder
              </label>
              <select
                id="ret-leader-select"
                data-testid="ret-leader-select"
                className={styles.dialogSelect}
                value={chosen}
                disabled={busy}
                onChange={(e) => {
                  setManagerId(e.target.value)
                  onSelect(e.target.value)
                }}
              >
                {!chosen && (
                  <option value="" disabled>
                    Vælg en leder
                  </option>
                )}
                {leaders.map((l) => (
                  <option key={l.id} value={l.id} data-testid={`ret-leader-option-${l.id}`}>
                    {l.name}
                  </option>
                ))}
              </select>
              {error && (
                <div className={styles.error} role="alert" data-testid="ret-picker-error">
                  {error}
                </div>
              )}
              {notice}
              <div className={styles.dialogFooter}>
                <Button type="button" variant="ghost" size="md" onClick={onClose}>
                  Annuller
                </Button>
                <Button
                  type="button"
                  variant="primary"
                  size="md"
                  data-testid="ret-leader-submit"
                  disabled={busy || !chosen}
                  onClick={() => {
                    if (!chosen) return
                    // The send disables this button, and a browser drops the focus of a disabled one.
                    dialogRef.current?.focus()
                    onSubmit(chosen)
                  }}
                >
                  {busy ? 'Retter…' : 'Ret'}
                </Button>
              </div>
            </div>
          </DialogPrimitive.Content>
        </DialogPrimitive.Overlay>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  )
}

import { useEffect, useId, useRef, type RefObject } from 'react'
import type { BlankDayReason, BlankDaysRefusal } from '../lib/blankDays'
import { DANISH_MONTHS, formatDanishNumber } from '../lib/locale'
import { Button } from './ui/Button'
import { Dialog } from './ui/Dialog'
import styles from './BlankDaysDialog.module.css'

export interface BlankDaysDialogProps {
  refusal: BlankDaysRefusal
  audience: 'self' | 'other'
  /** With `audience="other"`: whose month it is, for the first sentence. */
  personName?: string
  /** The page's; disables both buttons. */
  busy: boolean
  /** The dates shown, yyyy-MM-dd, in order. */
  onSendAnyway: (acknowledgedDates: string[]) => void
  onClose: () => void
  /** The page's send button, which gets the focus back on closing (`ui/Dialog`). */
  returnFocusTo?: RefObject<HTMLElement | null>
}

// As the month grid writes them (`SkemaGrid`).
const WEEKDAYS = ['søn', 'man', 'tir', 'ons', 'tor', 'fre', 'lør']

/** "fre 6."; with the month, "fre 6. marts". */
function shortDay(iso: string, withMonth: boolean): string {
  const date = new Date(`${iso}T00:00:00Z`)
  const day = `${WEEKDAYS[date.getUTCDay()]} ${date.getUTCDate()}.`
  return withMonth ? `${day} ${DANISH_MONTHS[date.getUTCMonth()].toLowerCase()}` : day
}

/** "fre 6., fre 13. og fre 20." */
function listed(days: string[]): string {
  return days.length < 2 ? days.join('') : `${days.slice(0, -1).join(', ')} og ${days[days.length - 1]}`
}

/** One sentence per reason that stops the send, naming its days (REF A2). */
function reasonSentence(reason: BlankDayReason, dates: string[], self: boolean): string {
  const days = listed(dates.map((date) => shortDay(date, !self)))
  // For the employee the last day ends in its own full stop; a month's name (HR) does not.
  const end = self ? ' Kontakt HR.' : '.'
  switch (reason) {
    case 'no-employment-record':
      return `Der mangler oplysninger om ${self ? 'din' : 'medarbejderens'} ansættelse den ${days}${end}`
    case 'no-agreement-configuration':
      return `Der mangler en aftaleopsætning den ${days}${end}`
    case 'no-office-hours':
      return `Der mangler kontortid for ${days}${end}`
    case 'ahead':
      return `Du kan først sende, når ${days} er gået, eller når ${self ? 'du' : 'medarbejderen'} har registreret noget på ${dates.length === 1 ? 'dagen' : 'dagene'}.`
  }
}

/**
 * What a send with blank weekdays answers (REF A2, A4, A8). "Send alligevel" stands only when every
 * day can be accepted. `audience="other"` is HR sending for an employee, whose list shows several
 * months, so each date names its month. The page owns whether the
 * window is open, `busy` and any error; a new `refusal` replaces what is shown.
 */
export function BlankDaysDialog({ refusal, audience, personName, busy, onSendAnyway, onClose, returnFocusTo }: BlankDaysDialogProps) {
  const textId = useId()
  const textRef = useRef<HTMLDivElement>(null)
  // A disabled button cannot hold the focus, so a send in progress would drop it onto the page
  // behind. The window's text takes it instead.
  useEffect(() => {
    if (busy) textRef.current?.focus()
  }, [busy])
  const self = audience === 'self'
  const { blankDays, hoursUnderNorm } = refusal
  const dates = blankDays.map((d) => d.date)
  const canSend = blankDays.every((d) => d.canAccept)
  const reasons = [...new Set(blankDays.flatMap((d) => (d.reason ? [d.reason] : [])))]
  // No sentence about hours when there are none to show at one decimal (REF A4).
  const hours = hoursUnderNorm !== null && Math.round(hoursUnderNorm * 10) > 0 ? formatDanishNumber(hoursUnderNorm) : null
  const counted = blankDays.length === 1 ? 'Dagen' : 'Dagene'

  return (
    <Dialog
      open
      onOpenChange={(open) => { if (!open && !busy) onClose() }}
      title="Dage uden registrering"
      describedBy={textId}
      returnFocusTo={returnFocusTo}
    >
      <div id={textId} ref={textRef} tabIndex={-1} className={styles.body}>
        <p className={styles.text}>{self ? 'Du' : personName || 'Medarbejderen'} har ikke registreret noget på</p>
        <ul className={styles.days}>
          {dates.map((date) => <li key={date}>{shortDay(date, !self)}</li>)}
        </ul>
        {canSend ? (
          <>
            {hours && (
              <p className={styles.text}>
                {self
                  ? `${counted} tæller som ${hours} timer under din norm.`
                  : `${counted} tæller som ${hours} timer under normen og ændrer medarbejderens flexsaldo ved fratrædelsen.`}
              </p>
            )}
            {self && <p className={styles.text}>Var du syg eller på ferie, så registrér det først.</p>}
            <p className={styles.text}>Send alligevel?</p>
          </>
        ) : (
          reasons.map((reason) => (
            <p key={reason} className={styles.text}>
              {reasonSentence(reason, blankDays.filter((d) => d.reason === reason).map((d) => d.date), self)}
            </p>
          ))
        )}
      </div>
      {/* "Tilbage" comes first, so it takes the first focus and a repeated Enter sends nothing. */}
      <div className={styles.actions}>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Tilbage</Button>
        {canSend && (
          <Button onClick={() => onSendAnyway(dates)} disabled={busy}>Send alligevel</Button>
        )}
      </div>
    </Dialog>
  )
}

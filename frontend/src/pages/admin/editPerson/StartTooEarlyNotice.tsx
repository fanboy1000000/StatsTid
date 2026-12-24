// What the person sees when a new approver would start too early (rulings 74 and 95): whom the offer
// is for, the server's message and a button that sends the same choice from the first possible day. With `announce`, the message
// is a status region that stays mounted while there is nothing to say, so that it is announced when
// it arrives; without it, the host announces the message in its own region.
import { useId } from 'react'
import { Button } from '../../../components/ui'
import { offerText, type StartTooEarly } from '../../../lib/approverStart'
import styles from './StartTooEarlyNotice.module.css'

interface StartTooEarlyNoticeProps {
  refusal: (StartTooEarly & { approverName: string }) | null
  busy: boolean
  onChoose: (earliestDate: string) => void
  announce?: boolean
}

export function StartTooEarlyNotice({ refusal, busy, onChoose, announce = true }: StartTooEarlyNoticeProps) {
  const messageId = useId()
  const [year, month, day] = refusal?.earliestDate.split('-') ?? []
  return (
    <div className={refusal ? styles.notice : styles.empty}>
      <p id={messageId} className={styles.message} role={announce ? 'status' : undefined} data-testid="start-too-early-message">
        {refusal && offerText(refusal.approverName, refusal.message)}
      </p>
      {refusal && (
        // `aria-disabled`, not `disabled`: a disabled button drops the keyboard focus.
        <Button
          variant="secondary"
          size="sm"
          aria-describedby={messageId}
          aria-disabled={busy}
          onClick={() => {
            if (!busy) onChoose(refusal.earliestDate)
          }}
        >
          Vælg fra {day}-{month}-{year}
        </Button>
      )}
    </div>
  )
}

// What the person sees when a new approver would start too early (ruling 74): the server's message
// and a button that sends the same choice from the first possible day. The status region stays
// mounted while there is nothing to say, so that the message is announced when it arrives.
import { useId } from 'react'
import { Button } from '../../../components/ui'
import type { StartTooEarly } from '../../../lib/approverStart'
import styles from './StartTooEarlyNotice.module.css'

interface StartTooEarlyNoticeProps {
  refusal: StartTooEarly | null
  busy: boolean
  onChoose: (earliestDate: string) => void
}

export function StartTooEarlyNotice({ refusal, busy, onChoose }: StartTooEarlyNoticeProps) {
  const messageId = useId()
  const [year, month, day] = refusal?.earliestDate.split('-') ?? []
  return (
    <div className={refusal ? styles.notice : styles.empty}>
      <p id={messageId} className={styles.message} role="status" data-testid="start-too-early-message">
        {refusal?.message}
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

import { useKeepFocus } from '../../hooks/useKeepFocus'
import { Alert } from './Alert'
import { Button } from './Button'
import styles from './ReadFailed.module.css'

interface ReadFailedProps {
  /** What could not be read, as a Danish plural that opens the sentence: "Medarbejdere". */
  what: string
  onRetry: () => void
  /** True while the read is out again. */
  busy: boolean
}

/** A read that failed, said instead of an empty list, with a way to read again. */
export function ReadFailed({ what, onRetry, busy }: ReadFailedProps) {
  const keepFocus = useKeepFocus(busy)
  return (
    <Alert variant="error">
      <div className={styles.row}>
        <span>{what} kunne ikke hentes.</span>
        <Button
          variant="secondary"
          size="sm"
          disabled={busy}
          onClick={() => {
            keepFocus()
            onRetry()
          }}
        >
          Prøv igen
        </Button>
      </div>
    </Alert>
  )
}

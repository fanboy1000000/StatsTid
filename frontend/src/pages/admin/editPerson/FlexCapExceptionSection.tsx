// HR's flex cap exception for one person and one month (ADR-043 D6, HRP-029; S150 TASK-15095):
// the manager's action component hosted in the person drawer, with a month field that reaches any
// month, past or future, submitted or not. The server decides who may act and which months are
// valid; this section only asks, and shows no balance or cap state (the exception is a decision, not a
// figure). It saves on its own: no field here belongs to the drawer's form, every button is
// type="button", and the drawer's "Gem ændringer" neither sends nor waits for it.
import { useState } from 'react'
import { Button } from '../../../components/ui/Button'
import { FlexCapExceptionAction } from '../../../components/FlexCapExceptionAction'
import { formatMonthLabel } from '../../../lib/locale'
import styles from '../EditPersonDrawer.module.css'

interface FlexCapExceptionSectionProps {
  employeeId: string
  /** The server-confirmed Copenhagen day; null when unresolvable (the drawer already says so). */
  today: string | null
  /** True while the drawer is locked: nothing can be written. */
  disabled?: boolean
}

export function FlexCapExceptionSection({ employeeId, today, disabled = false }: FlexCapExceptionSectionProps) {
  if (today == null) return null
  return <MonthPicker employeeId={employeeId} today={today} disabled={disabled} />
}

function MonthPicker({ employeeId, today, disabled }: { employeeId: string; today: string; disabled: boolean }) {
  // Read once at mount: the month opens at today's and is the user's from then on.
  const [ym, setYm] = useState(() => ({ year: Number(today.slice(0, 4)), month: Number(today.slice(5, 7)) }))
  const step = (delta: number) =>
    setYm(({ year, month }) => {
      const index = year * 12 + (month - 1) + delta
      return { year: Math.floor(index / 12), month: (index % 12) + 1 }
    })
  const label = formatMonthLabel(ym.year, ym.month)

  return (
    <section className={styles.section} aria-labelledby="pd-fce-heading">
      <h3 id="pd-fce-heading" className={styles.sectionLabel}>
        Flexgrænse
      </h3>
      <div className={styles.helperText}>
        Måneden vælges her og er uafhængig af “Virkning”-datoen. En undtagelse gemmes med det samme, uafhængigt af “Gem ændringer”.
      </div>
      <div role="group" aria-label="Måned" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
        <Button variant="ghost" size="sm" onClick={() => step(-1)} aria-label="Forrige måned">
          &larr; Forrige
        </Button>
        <span data-testid="pd-fce-month" aria-live="polite">{label}</span>
        <Button variant="ghost" size="sm" onClick={() => step(1)} aria-label="Næste måned">
          Næste &rarr;
        </Button>
      </div>
      <FlexCapExceptionAction
        key={`${ym.year}-${ym.month}`}
        employeeId={employeeId}
        year={ym.year}
        month={ym.month}
        disabled={disabled}
      />
    </section>
  )
}

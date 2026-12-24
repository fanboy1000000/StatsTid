// S76b / TASK-7602 — the Entitlement section of the unified EditPersonDrawer.
// Fødselsdato (drives the age-derived SENIOR_DAY gate), Ansættelsesdato
// (pro-rates mid-year-hire accrual), and the Barns-sygedag (CHILD_SICK) opt-in
// toggle. HR-gated: rendered only for an HROrAbove actor. Maps to three
// independent HR-only PUTs (DOB / employment-start admin-strict If-Match;
// CHILD_SICK its own If-None-Match:* / If-Match contract).
import type { ChangeEvent } from 'react'
import { ReadFailed } from '../../../components/ui'
import { TYPE_LABELS } from '../../../lib/entitlementConstants'
import styles from '../EditPersonDrawer.module.css'
import type { EntitlementFields, SectionSaveState } from './types'

/** The fields read one by one, so one that failed can be read again alone. */
export type EntitlementRead = 'birthDate' | 'employmentStartDate' | 'childSick'

interface EntitlementSectionProps {
  fields: EntitlementFields
  onChange: (patch: Partial<EntitlementFields>) => void
  /** Called when the child-sick toggle changes — marks it dirty in the drawer. */
  onChildSickToggle: (next: boolean) => void
  /** The fields that were not read: locked, with "Prøv igen", and never sent. */
  unread?: Partial<Record<EntitlementRead, boolean>>
  /** The field whose second read is out. */
  retrying?: EntitlementRead | null
  onRetry?: (field: EntitlementRead) => void
  birthDateSave: SectionSaveState
  employmentStartSave: SectionSaveState
  childSickSave: SectionSaveState
  /** Id of the self-lock note: set for the logged-in user's own record; locks birth date, start date and CHILD_SICK eligibility and points them at the note. */
  selfLockNoteId?: string
  disabled?: boolean
}

export function EntitlementSection({
  fields,
  onChange,
  onChildSickToggle,
  unread = {},
  retrying = null,
  onRetry,
  birthDateSave,
  employmentStartSave,
  childSickSave,
  disabled = false,
  selfLockNoteId,
}: EntitlementSectionProps) {
  const setDate =
    <K extends 'birthDate' | 'employmentStartDate'>(key: K) =>
    (e: ChangeEvent<HTMLInputElement>) =>
      onChange({ [key]: e.target.value } as Pick<EntitlementFields, K>)

  const locked = (field: EntitlementRead) => disabled || !!unread[field] || !!selfLockNoteId
  const readFailed = (field: EntitlementRead, what: string) =>
    unread[field] && <ReadFailed what={what} busy={retrying === field} onRetry={() => onRetry?.(field)} />

  return (
    <section className={styles.section} aria-labelledby="ep-entitlement-heading">
      <h3 id="ep-entitlement-heading" className={styles.sectionLabel}>
        Berettigelse
      </h3>

      {(birthDateSave.status === 'failed' ||
        employmentStartSave.status === 'failed' ||
        childSickSave.status === 'failed') && (
        <div className={styles.sectionError} role="alert" data-testid="ep-entitlement-error">
          {birthDateSave.status === 'failed' && (
            <div>Fødselsdato kunne ikke gemmes: {birthDateSave.message}</div>
          )}
          {employmentStartSave.status === 'failed' && (
            <div>Ansættelsesdato kunne ikke gemmes: {employmentStartSave.message}</div>
          )}
          {childSickSave.status === 'failed' && (
            <div>{TYPE_LABELS.CHILD_SICK} kunne ikke gemmes: {childSickSave.message}</div>
          )}
        </div>
      )}

      <div className={styles.formField}>
        <label className={styles.formLabel} htmlFor="ep-birthDate">
          Fødselsdato
        </label>
        <input
          className={styles.input}
          id="ep-birthDate"
          type="date"
          value={fields.birthDate}
          onChange={setDate('birthDate')}
          disabled={locked('birthDate')}
          aria-describedby={selfLockNoteId}
          data-testid="ep-birth-date"
        />
        {readFailed('birthDate', 'Fødselsdatoen')}
        <div className={styles.helperText}>
          Seniordage tildeles automatisk fra det fyldte 62. år ud fra fødselsdatoen.
        </div>
      </div>

      <div className={styles.formField}>
        <label className={styles.formLabel} htmlFor="ep-employmentStart">
          Ansættelsesdato
        </label>
        <input
          className={styles.input}
          id="ep-employmentStart"
          type="date"
          value={fields.employmentStartDate}
          onChange={setDate('employmentStartDate')}
          disabled={locked('employmentStartDate')}
          aria-describedby={selfLockNoteId}
          data-testid="ep-employment-start"
        />
        {readFailed('employmentStartDate', 'Ansættelsesdatoen')}
        <div className={styles.helperText}>
          Bruges til at beregne optjent ferie for medarbejdere ansat midt i ferieåret.
        </div>
      </div>

      <div className={styles.formField}>
        <label className={styles.checkboxRow} htmlFor="ep-childSick">
          <input
            id="ep-childSick"
            type="checkbox"
            checked={fields.childSickEligible}
            disabled={locked('childSick')}
            onChange={(e) => onChildSickToggle(e.target.checked)}
            aria-describedby={selfLockNoteId}
            data-testid="ep-child-sick"
          />
          <span>{TYPE_LABELS.CHILD_SICK} – berettiget</span>
        </label>
        {readFailed('childSick', TYPE_LABELS.CHILD_SICK)}
        <div className={styles.helperText}>
          Giver medarbejderen adgang til at registrere barns 1./2./3. sygedag.
        </div>
      </div>
    </section>
  )
}

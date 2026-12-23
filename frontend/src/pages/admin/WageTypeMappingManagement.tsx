import { useEffect, useState, type ChangeEvent, type FormEvent } from 'react'
import {
  useWageTypeMappings,
  type WageTypeMappingGapFillRequest,
  type WageTypeMappingItem,
  type WageTypeMappingMutationError,
  type WithEtag,
} from '../../hooks/useWageTypeMappings'
import { Alert, Button, Dialog, FormField, Input, Spinner } from '../../components/ui'
import { useCalendarToday } from '../../contexts/CalendarContext'
import { isUnknownOutcome, unknownOutcomeText } from '../../lib/unknownOutcome'
import styles from './WageTypeMappingManagement.module.css'

interface CreateForm {
  timeType: string
  wageType: string
  okVersion: string
  agreementCode: string
  position: string
  description: string
}

const emptyForm: CreateForm = {
  timeType: '',
  wageType: '',
  okVersion: '',
  agreementCode: '',
  position: '',
  description: '',
}

/** The key and code as they are sent: without stray spaces. The fields keep what was typed. */
function trimmed(v: CreateForm): CreateForm {
  return {
    ...v,
    timeType: v.timeType.trim(),
    wageType: v.wageType.trim(),
    okVersion: v.okVersion.trim(),
    agreementCode: v.agreementCode.trim(),
    position: v.position.trim(),
  }
}

/** Moves the focus to the element once `when` turns true. Deferred: a closing dialog first puts
    the focus back where it was, on an element that may be gone. */
function useFocusWhen(when: boolean, id: string) {
  useEffect(() => {
    if (!when) return
    const t = setTimeout(() => document.getElementById(id)?.focus(), 0)
    return () => clearTimeout(t)
  }, [when, id])
}

const WAGE_TYPE_MISSING = 'Skriv en lønart.'

function isWageTypeMissing(err: unknown): boolean {
  return (err as Partial<WageTypeMappingMutationError>).body?.error === 'wage_type_missing'
}

/** yyyy-mm-dd as dd-mm-yyyy, the shape the server's messages use. */
function danishDate(iso: string): string {
  return iso.split('-').reverse().join('-')
}

function dayAfter(iso: string): string {
  const d = new Date(`${iso}T00:00:00Z`)
  d.setUTCDate(d.getUTCDate() + 1)
  return d.toISOString().slice(0, 10)
}

function gapFillErrorText(err: unknown): string {
  const e = err as WageTypeMappingMutationError
  if (e.body?.error === 'gap_fill_dates_invalid') {
    return 'Datoerne er forkerte. Første dag skal ligge før i dag. Sidste dag må ikke ligge før første dag og skal ligge før i dag.'
  }
  if (e.body?.error === 'gap_fill_day_covered' && e.body.coveredDate) {
    return `Der er allerede en lønart den ${danishDate(e.body.coveredDate)}. Kun dage uden lønart kan udfyldes. Intet er gemt.`
  }
  return 'Udfyldningen blev ikke gemt. Prøv igen.'
}

/** What a refused change or delete says in its row. Only a known refusal names a cause. */
function rowErrorText(action: 'change' | 'delete', status: number | undefined): string {
  const failed = action === 'change' ? 'Ændringen blev ikke gemt.' : 'Tilknytningen blev ikke slettet.'
  const subject = action === 'change' ? 'Tilknytningen' : 'Den'
  if (status === 404) return `${failed} ${subject} findes ikke længere.`
  if (status === 412) return `${failed} ${subject} er ændret i mellemtiden.`
  return `${failed} Prøv igen.`
}

const emptyFill = { ...emptyForm, firstDay: '', lastDay: '' }

const fillFields: {
  name: keyof typeof emptyFill
  label: string
  required?: boolean
  date?: boolean
  /** Shown inside an empty text field. */
  hint?: string
  /** Shown under the field; a date field draws no placeholder. */
  help?: string
}[] = [
  { name: 'timeType', label: 'Tidstype *', required: true },
  // Not `required`: an empty pay code gets its own sentence at the field.
  { name: 'wageType', label: 'Lønart *' },
  { name: 'okVersion', label: 'OK Version *', required: true },
  { name: 'agreementCode', label: 'Aftale *', required: true },
  { name: 'position', label: 'Stilling', hint: 'Tom = generel' },
  { name: 'description', label: 'Beskrivelse' },
  { name: 'firstDay', label: 'Første dag *', required: true, date: true },
  { name: 'lastDay', label: 'Sidste dag', date: true, help: 'Lad feltet stå tomt, hvis hullet går til og med i dag.' },
]

function mappingLabel(m: WageTypeMappingItem): string {
  return `${m.timeType} (${m.agreementCode} ${m.okVersion}${m.position ? `, ${m.position}` : ''})`
}

interface GapFillFormProps {
  /** Reads the list again after a write of unknown outcome, saying how that goes. */
  readAfterUnknown: (status: number, what: string, say: (text: string) => void) => Promise<void>
  busy: boolean
  setBusy: (busy: boolean) => void
  fillGap: (body: WageTypeMappingGapFillRequest) => Promise<void>
  onFilled: () => void
  onCancel: () => void
  onOrdinaryCreate: (values: CreateForm) => void
}

/** Gives past days without a pay code a code. A wrong fill cannot be changed for those days
    afterwards (every change starts today), so the days and the code are confirmed first. */
function GapFillForm({ readAfterUnknown, busy, setBusy, fillGap, onFilled, onCancel, onOrdinaryCreate }: GapFillFormProps) {
  const [values, setValues] = useState(emptyFill)
  const [confirming, setConfirming] = useState(false)
  const [refusal, setRefusal] = useState<string | null>(null)
  const [wageTypeMissing, setWageTypeMissing] = useState(false)

  const { firstDay, lastDay, ...typed } = values
  const mapping = trimmed(typed)
  const today = useCalendarToday()
  // A fill must start before today, so a gap starting today is the ordinary create's job.
  const startsToday = firstDay === today
  useFocusWhen(wageTypeMissing && !busy, 'gf-wageType')

  const review = (e: FormEvent) => {
    e.preventDefault()
    if (startsToday) return
    if (!mapping.timeType || !mapping.okVersion || !mapping.agreementCode || !firstDay) {
      setRefusal('Udfyld tidstype, OK-version, aftale og første dag.')
      return
    }
    setRefusal(null)
    if (!mapping.wageType) {
      setWageTypeMissing(true)
      // Also when the sentence already stands, where the effect does not run again.
      document.getElementById('gf-wageType')?.focus()
      return
    }
    setConfirming(true)
  }

  const confirm = async () => {
    setBusy(true)
    try {
      await fillGap({
        ...mapping,
        description: mapping.description || null,
        effectiveFrom: firstDay,
        // The screen asks for the last day covered; the server takes the first day not covered.
        effectiveTo: lastDay ? dayAfter(lastDay) : null,
      })
      onFilled()
    } catch (err) {
      const { status } = err as Partial<WageTypeMappingMutationError>
      if (isWageTypeMissing(err)) setWageTypeMissing(true)
      else if (isUnknownOutcome(status)) {
        setConfirming(false)
        await readAfterUnknown(status, 'udfyldningen blev gemt', (said) => setRefusal(
          `${said} En udfyldning med slutdato vises ikke i listen. Er den gemt, svarer et nyt forsøg, at dagene allerede har en lønart.`))
      } else setRefusal(gapFillErrorText(err))
      setConfirming(false)
    } finally {
      setBusy(false)
    }
  }

  const position = mapping.position ? `stilling ${mapping.position}` : 'generel'
  const period = lastDay
    ? `fra og med ${danishDate(firstDay)} til og med ${danishDate(lastDay)}`
    : `fra og med ${danishDate(firstDay)} og uden slutdato`

  return (
    <div className={styles.createForm}>
      <h2 className={styles.createFormTitle}>Udfyld manglende lønart</h2>
      <form onSubmit={review}>
        <fieldset className={styles.fieldset} disabled={busy}>
          <div className={styles.formGrid}>
            {fillFields.map(({ name, label, required, date, hint, help }) => {
              const invalid = name === 'wageType' && wageTypeMissing
              return (
                <FormField key={name} label={label} htmlFor={`gf-${name}`}>
                  <Input
                    id={`gf-${name}`}
                    type={date ? 'date' : 'text'}
                    max={date ? '9999-12-30' : undefined}
                    required={required}
                    placeholder={hint}
                    title={hint}
                    error={invalid}
                    aria-required={name === 'wageType' || undefined}
                    aria-describedby={invalid ? `gf-${name}-error` : help ? `gf-${name}-help` : undefined}
                    value={values[name]}
                    onChange={(e) => {
                      const { value } = e.target
                      setValues((v) => ({ ...v, [name]: value }))
                      if (name === 'wageType') setWageTypeMissing(false)
                    }}
                  />
                  {help && (
                    <span id={`gf-${name}-help`} className={styles.fieldHint}>
                      {help}
                    </span>
                  )}
                  {invalid && (
                    <span id={`gf-${name}-error`} className={styles.fieldError} role="alert">
                      {WAGE_TYPE_MISSING}
                    </span>
                  )}
                </FormField>
              )
            })}
          </div>

          {startsToday && (
            <Alert variant="info">
              En udfyldning skal starte før i dag. Et hul, der starter i dag, udfyldes med en almindelig
              tilknytning.{' '}
              <Button type="button" variant="secondary" size="sm" onClick={() => onOrdinaryCreate(typed)}>
                Opret almindelig tilknytning
              </Button>
            </Alert>
          )}
          {refusal && <Alert variant="error">{refusal}</Alert>}

          <div className={styles.formActions}>
            <button type="button" className={styles.cancelBtn} onClick={onCancel}>
              Annuller
            </button>
            {!startsToday && (
              <button type="submit" className={styles.createBtn}>
                Videre
              </button>
            )}
          </div>
        </fieldset>
      </form>

      <Dialog
        open={confirming}
        onOpenChange={(open) => { if (!open && !busy) setConfirming(false) }}
        title="Bekræft udfyldningen"
        description={`Lønart ${mapping.wageType} gemmes for ${mapping.timeType} (${mapping.agreementCode}, ${mapping.okVersion}, ${position}) ${period}. En udfyldning kan ikke rettes bagud.`}
      >
        <div className={styles.formActions}>
          <Button type="button" variant="ghost" onClick={() => setConfirming(false)} disabled={busy}>
            Ret
          </Button>
          <Button type="button" onClick={confirm} disabled={busy}>
            {busy ? 'Gemmer…' : 'Bekræft og gem'}
          </Button>
        </div>
      </Dialog>
    </div>
  )
}

function mappingKey(m: WageTypeMappingItem): string {
  return `${m.timeType}|${m.okVersion}|${m.agreementCode}|${m.position}`
}

export function WageTypeMappingManagement() {
  const { data, loading, error, refetch, create, updateMapping, deleteMapping, fillGap } = useWageTypeMappings()
  const [showCreate, setShowCreate] = useState(false)
  const [showFill, setShowFill] = useState(false)
  const [filled, setFilled] = useState(false)
  const [createMissing, setCreateMissing] = useState(false)
  const [editMissing, setEditMissing] = useState(false)
  const [form, setForm] = useState<CreateForm>(emptyForm)
  const [submitting, setSubmitting] = useState(false)
  const [formError, setFormError] = useState<string | null>(null)
  // The row as it was when the edit was opened: a change is sent for this version, or for the one
  // the person has seen and chosen, never for one merely read since (QUAL-309's rule).
  const [editing, setEditing] = useState<WithEtag<WageTypeMappingItem> | null>(null)
  const [editForm, setEditForm] = useState<{ wageType: string; description: string }>({ wageType: '', description: '' })
  // S25 / TASK-2506 (ADR-019 pending) banner-with-retry precedent
  // (mirrors ProfileEditor.tsx:135). 412 from update / delete sets
  // `staleConflict`; the "Genindlæs" button refetches the list and clears it.
  const [staleConflict, setStaleConflict] = useState<{ expected?: number; actual?: number } | null>(null)

  // A change or delete that was not confirmed is said in the row it was made from, and above the
  // list when the row is gone.
  const [rowError, setRowError] = useState<{ key: string; label: string; text: string } | null>(null)
  // The create form was opened from the fill, so its first field takes the focus.
  const [fromFill, setFromFill] = useState(false)

  useFocusWhen(filled, 'gf-filled')
  useFocusWhen(fromFill, 'wt-timetype')
  useFocusWhen(createMissing && !submitting, 'wt-wagetype')
  useFocusWhen(editMissing && !submitting, 'wt-edit-wagetype')

  const handleChange = (field: keyof CreateForm) => (e: ChangeEvent<HTMLInputElement>) => {
    setForm((f) => ({ ...f, [field]: e.target.value }))
    if (field === 'wageType') setCreateMissing(false)
  }

  /** Opens the create form (or closes both forms) with these values. */
  const openCreate = (open: boolean, values: CreateForm = emptyForm) => {
    setShowCreate(open)
    setShowFill(false)
    setFilled(false)
    setFormError(null)
    setCreateMissing(false)
    setForm(values)
    setFromFill(false)
  }

  /** Says at once that the list is being read, then how the read went. */
  const readAfterUnknown = async (status: number, what: string, say: (text: string) => void) => {
    const said = unknownOutcomeText(status, what)
    say(`${said} Listen hentes igen.`)
    const read = await refetch()
    say(`${said} ${read
      ? 'Listen er hentet igen.'
      : 'Listen kunne ikke hentes igen. Genindlæs siden, før du prøver igen.'}`)
  }

  const handleRowError = async (item: WageTypeMappingItem, action: 'change' | 'delete', err: unknown) => {
    const { status, body } = err as Partial<WageTypeMappingMutationError>
    const say = (text: string) => setRowError({ key: mappingKey(item), label: mappingLabel(item), text })
    if (isUnknownOutcome(status)) {
      await readAfterUnknown(status, action === 'change' ? 'ændringen blev gemt' : 'tilknytningen blev slettet', say)
      return
    }
    // A stale version also raises the banner, which holds the reload.
    if (status === 412) setStaleConflict({ expected: body?.expectedVersion, actual: body?.actualVersion })
    say(rowErrorText(action, status))
    // The row is gone: the list is read again so that the screen stops showing it.
    if (status === 404) await refetch()
  }

  const handleStaleRefresh = async () => {
    setStaleConflict(null)
    setRowError(null)
    await refetch()
  }

  const handleCreate = async (e: FormEvent) => {
    e.preventDefault()
    // An empty pay code is left to the server, which every write shares (`wage_type_missing`).
    const sent = trimmed(form)
    if (!sent.timeType || !sent.okVersion || !sent.agreementCode) {
      setFormError('Udfyld venligst alle påkrævede felter.')
      return
    }
    setSubmitting(true)
    setFormError(null)
    setCreateMissing(false)
    try {
      await create({ ...sent, description: sent.description || null })
      openCreate(false)
    } catch (err) {
      const { status, body } = err as Partial<WageTypeMappingMutationError>
      if (isWageTypeMissing(err)) setCreateMissing(true)
      else if (isUnknownOutcome(status)) {
        await readAfterUnknown(status, 'tilknytningen blev oprettet', setFormError)
      }
      // A create sends no version, so a 412 without one means the key is taken.
      else if (status === 412 && body?.expectedVersion === undefined) {
        setFormError('Der findes allerede en tilknytning for denne kombination.')
      } else setFormError('Tilknytningen blev ikke oprettet. Prøv igen.')
    } finally {
      setSubmitting(false)
    }
  }

  const startEdit = (item: WithEtag<WageTypeMappingItem>) => {
    setEditing(item)
    setEditMissing(false)
    setRowError(null)
    setEditForm({
      wageType: item.wageType,
      description: item.description ?? '',
    })
  }

  const cancelEdit = () => {
    setEditing(null)
    setEditMissing(false)
    setRowError(null)
    setEditForm({ wageType: '', description: '' })
  }

  /** `base`: the row the person opened, or the stored row shown beside the typed values when they
      chose theirs over it. */
  const saveEdit = async (base: WithEtag<WageTypeMappingItem>) => {
    setEditing(base)
    setSubmitting(true)
    setEditMissing(false)
    setRowError(null)
    try {
      await updateMapping(base.etag, {
        timeType: base.timeType,
        wageType: editForm.wageType.trim(),
        okVersion: base.okVersion,
        agreementCode: base.agreementCode,
        position: base.position,
        description: editForm.description || null,
      })
      cancelEdit()
    } catch (err) {
      if (isWageTypeMissing(err)) setEditMissing(true)
      else await handleRowError(base, 'change', err)
    } finally {
      setSubmitting(false)
    }
  }

  const handleDelete = async (item: WithEtag<WageTypeMappingItem>) => {
    if (!window.confirm(`Slet tilknytning for ${item.timeType} (${item.agreementCode} ${item.okVersion})?`)) {
      return
    }
    setRowError(null)
    try {
      await deleteMapping(item.timeType, item.okVersion, item.agreementCode, item.position, item.etag)
    } catch (err) {
      await handleRowError(item, 'delete', err)
    }
  }

  const editingKey = editing ? mappingKey(editing) : null
  // Not judged while a write or a read is under way: the list and the opened row differ then.
  const settled = !loading && !submitting
  const storedRow = data.find((m) => mappingKey(m) === editingKey)
  const changedSince = settled && editing && storedRow && storedRow.version !== editing.version ? storedRow : null
  const goneEdit = settled && !storedRow ? editing : null
  // Said above the list while it is being read (the table is not shown then) and when the row is gone.
  const orphanError = rowError && (loading || !data.some((m) => mappingKey(m) === rowError.key)) ? rowError : null

  return (
    <div className={styles.page}>
      <div className={styles.header}>
        <h1 className={styles.title}>Lønartstilknytninger</h1>
        <div className={styles.headerActions}>
          <button
            className={styles.cancelBtn}
            disabled={submitting}
            onClick={() => {
              openCreate(false)
              setShowFill(true)
            }}
          >
            Udfyld manglende lønart
          </button>
          <button className={styles.createBtn} disabled={submitting} onClick={() => openCreate(!showCreate)}>
            {showCreate ? 'Annuller' : 'Opret ny'}
          </button>
        </div>
      </div>

      {filled && (
        <div id="gf-filled" tabIndex={-1}>
          <Alert variant="success" onDismiss={() => setFilled(false)}>
            Udfyldningen er gemt. Listen viser kun tilknytninger uden slutdato.
          </Alert>
        </div>
      )}

      {showFill && (
        <GapFillForm
          busy={submitting}
          setBusy={setSubmitting}
          fillGap={fillGap}
          readAfterUnknown={readAfterUnknown}
          onFilled={() => {
            setShowFill(false)
            setFilled(true)
          }}
          onCancel={() => setShowFill(false)}
          onOrdinaryCreate={(values) => {
            openCreate(true, values)
            setFromFill(true)
          }}
        />
      )}

      {staleConflict && (
        <div className={styles.alert} role="alert" data-testid="stale-conflict-banner">
          Din handling var baseret på en forældet tilstand. Listen er blevet opdateret siden.
          {staleConflict.expected !== undefined && staleConflict.actual !== undefined && (
            <> {' '}(Forventet version {staleConflict.expected}, aktuel version {staleConflict.actual}.)</>
          )}
          {' '}
          <button type="button" className={styles.actionBtn} onClick={handleStaleRefresh}>
            Genindlæs
          </button>
        </div>
      )}
      {error && <div className={styles.alert}>{error}</div>}

      {goneEdit ? (
        <div className={styles.alert} role="alert">
          {orphanError?.key === editingKey && <>{orphanError.text} </>}
          Tilknytningen {mappingLabel(goneEdit)} findes ikke længere. Du skrev lønart “{editForm.wageType}”
          {editForm.description && <> og beskrivelse “{editForm.description}”</>}.{' '}
          <button type="button" className={styles.actionBtn} onClick={cancelEdit}>Luk</button>
        </div>
      ) : orphanError && (
        <div className={styles.alert} role="alert">
          {orphanError.label}: {orphanError.text}{' '}
          <button type="button" className={styles.actionBtn} onClick={() => setRowError(null)}>Luk</button>
        </div>
      )}

      {showCreate && (
        <div className={styles.createForm}>
          <h2 className={styles.createFormTitle}>Opret lønartstilknytning</h2>
          <form onSubmit={handleCreate}>
            <fieldset className={styles.fieldset} disabled={submitting}>
            <div className={styles.formGrid}>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="wt-timetype">
                  Tidstype <span className={styles.required}>*</span>
                </label>
                <input
                  className={styles.input}
                  id="wt-timetype"
                  type="text"
                  required
                  value={form.timeType}
                  onChange={handleChange('timeType')}
                  placeholder="f.eks. NORMAL_WORK"
                />
              </div>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="wt-wagetype">
                  Lønart <span className={styles.required}>*</span>
                </label>
                <input
                  className={styles.input}
                  id="wt-wagetype"
                  type="text"
                  aria-required="true"
                  aria-invalid={createMissing || undefined}
                  aria-describedby={createMissing ? 'wt-wagetype-error' : undefined}
                  value={form.wageType}
                  onChange={handleChange('wageType')}
                  placeholder="f.eks. SLS_0100"
                />
                {createMissing && (
                  <span id="wt-wagetype-error" className={styles.fieldError} role="alert">
                    {WAGE_TYPE_MISSING}
                  </span>
                )}
              </div>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="wt-okversion">
                  OK Version <span className={styles.required}>*</span>
                </label>
                <input
                  className={styles.input}
                  id="wt-okversion"
                  type="text"
                  required
                  value={form.okVersion}
                  onChange={handleChange('okVersion')}
                  placeholder="f.eks. OK24"
                />
              </div>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="wt-agreement">
                  Aftale <span className={styles.required}>*</span>
                </label>
                <input
                  className={styles.input}
                  id="wt-agreement"
                  type="text"
                  required
                  value={form.agreementCode}
                  onChange={handleChange('agreementCode')}
                  placeholder="f.eks. AC"
                />
              </div>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="wt-position">
                  Stilling
                </label>
                <input
                  className={styles.input}
                  id="wt-position"
                  type="text"
                  value={form.position}
                  onChange={handleChange('position')}
                  placeholder="Tom = generel"
                />
              </div>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="wt-desc">
                  Beskrivelse
                </label>
                <input
                  className={styles.input}
                  id="wt-desc"
                  type="text"
                  value={form.description}
                  onChange={handleChange('description')}
                  placeholder="Valgfri beskrivelse"
                />
              </div>
            </div>

            {formError && <div className={styles.alert}>{formError}</div>}

            <div className={styles.formActions}>
              <button
                type="button"
                className={styles.cancelBtn}
                onClick={() => openCreate(false)}
              >
                Annuller
              </button>
              <button type="submit" className={styles.createBtn} disabled={submitting}>
                {submitting ? 'Opretter...' : 'Opret'}
              </button>
            </div>
            </fieldset>
          </form>
        </div>
      )}

      {loading && <div className={styles.spinner}><Spinner size="lg" /></div>}

      {!loading && !error && data.length === 0 && (
        <div className={styles.emptyState}>Ingen lønartstilknytninger fundet</div>
      )}

      {!loading && data.length > 0 && (
        <table className={styles.table}>
          <thead>
            <tr>
              <th>Tidstype</th>
              <th>Lønart</th>
              <th>OK Version</th>
              <th>Aftale</th>
              <th>Stilling</th>
              <th>Beskrivelse</th>
              <th>Handlinger</th>
            </tr>
          </thead>
          <tbody>
            {data.map((item) => {
              const key = mappingKey(item)
              const isEditing = editingKey === key
              return (
                <tr key={key}>
                  <td>{item.timeType}</td>
                  <td>
                    {isEditing ? (
                      <>
                        <input
                          id="wt-edit-wagetype"
                          className={styles.inlineInput}
                          type="text"
                          aria-required="true"
                          aria-label={`Lønart for ${item.timeType} (${item.agreementCode} ${item.okVersion})`}
                          aria-invalid={editMissing || undefined}
                          aria-describedby={editMissing ? 'wt-edit-wagetype-error' : undefined}
                          disabled={submitting}
                          value={editForm.wageType}
                          onChange={(e) => {
                            const { value } = e.target
                            setEditForm((f) => ({ ...f, wageType: value }))
                            setEditMissing(false)
                          }}
                        />
                        {editMissing && (
                          <span id="wt-edit-wagetype-error" className={styles.fieldError} role="alert">
                            {WAGE_TYPE_MISSING}
                          </span>
                        )}
                        {changedSince && <span className={styles.storedValue}>Gemt nu: {changedSince.wageType}</span>}
                      </>
                    ) : (
                      item.wageType
                    )}
                  </td>
                  <td>{item.okVersion}</td>
                  <td>{item.agreementCode}</td>
                  <td>
                    {item.position ? (
                      item.position
                    ) : (
                      <span className={styles.generalBadge}>(generel)</span>
                    )}
                  </td>
                  <td>
                    {isEditing ? (
                      <>
                        <input
                          className={styles.inlineInput}
                          type="text"
                          disabled={submitting}
                          value={editForm.description}
                          onChange={(e) => setEditForm((f) => ({ ...f, description: e.target.value }))}
                          style={{ width: '140px' }}
                        />
                        {changedSince && (
                          <span className={styles.storedValue}>Gemt nu: {changedSince.description || '(ingen)'}</span>
                        )}
                      </>
                    ) : (
                      item.description ?? '—'
                    )}
                  </td>
                  <td>
                    {isEditing && changedSince ? (
                      <>
                        <span className={styles.fieldError} role="alert">
                          Tilknytningen er ændret, siden du åbnede den. Vælg, hvad der skal gælde.
                        </span>
                        <button key="mine" className={styles.saveBtn} onClick={() => saveEdit(changedSince)}>
                          Gem mine i stedet
                        </button>
                        <button className={styles.actionBtn} onClick={cancelEdit}>
                          Behold det gemte
                        </button>
                      </>
                    ) : isEditing && editing ? (
                      <>
                        <button
                          key="save"
                          className={styles.saveBtn}
                          onClick={() => saveEdit(editing)}
                          disabled={submitting}
                        >
                          Gem
                        </button>
                        <button className={styles.actionBtn} onClick={cancelEdit} disabled={submitting}>
                          Annuller
                        </button>
                      </>
                    ) : (
                      <>
                        <button className={styles.actionBtn} onClick={() => startEdit(item)} disabled={submitting}>
                          Rediger
                        </button>
                        <button className={styles.deleteBtn} onClick={() => handleDelete(item)}>
                          Slet
                        </button>
                      </>
                    )}
                    {rowError?.key === key && (
                      <span className={styles.fieldError} role="alert">
                        {rowError.text}
                      </span>
                    )}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      )}
    </div>
  )
}

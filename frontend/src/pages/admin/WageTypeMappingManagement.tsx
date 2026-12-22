import { useState, type ChangeEvent, type FormEvent } from 'react'
import {
  useWageTypeMappings,
  type WageTypeMappingGapFillRequest,
  type WageTypeMappingItem,
  type WageTypeMappingMutationError,
  type WithEtag,
} from '../../hooks/useWageTypeMappings'
import { Alert, Button, Dialog, FormField, Input, Spinner } from '../../components/ui'
import { copenhagenToday } from '../../lib/copenhagenDate'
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
  return `Udfyldningen kunne ikke gemmes: ${e.message}`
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

const fillFields: { name: keyof typeof emptyFill; label: string; required?: boolean; date?: boolean; hint?: string }[] = [
  { name: 'timeType', label: 'Tidstype *', required: true },
  // Not `required`: an empty pay code is answered by the server, with the sentence at the field.
  { name: 'wageType', label: 'Lønart *' },
  { name: 'okVersion', label: 'OK Version *', required: true },
  { name: 'agreementCode', label: 'Aftale *', required: true },
  { name: 'position', label: 'Stilling', hint: 'Tom = generel' },
  { name: 'description', label: 'Beskrivelse' },
  { name: 'firstDay', label: 'Første dag *', required: true, date: true },
  { name: 'lastDay', label: 'Sidste dag', date: true, hint: 'Tom = uden slutdato' },
]

interface GapFillFormProps {
  busy: boolean
  setBusy: (busy: boolean) => void
  fillGap: (body: WageTypeMappingGapFillRequest) => Promise<void>
  onFilled: () => void
  onCancel: () => void
  onOrdinaryCreate: (values: CreateForm) => void
}

/** Gives past days without a pay code a code. A wrong fill cannot be changed for those days
    afterwards (every change starts today), so the days and the code are confirmed first. */
function GapFillForm({ busy, setBusy, fillGap, onFilled, onCancel, onOrdinaryCreate }: GapFillFormProps) {
  const [values, setValues] = useState(emptyFill)
  const [confirming, setConfirming] = useState(false)
  const [refusal, setRefusal] = useState<string | null>(null)
  const [wageTypeMissing, setWageTypeMissing] = useState(false)

  const { firstDay, lastDay, ...mapping } = values
  // A fill must start before today, so a gap starting today is the ordinary create's job.
  const startsToday = firstDay === copenhagenToday()

  const review = (e: FormEvent) => {
    e.preventDefault()
    if (startsToday) return
    if (!values.timeType || !values.okVersion || !values.agreementCode || !firstDay) {
      setRefusal('Udfyld tidstype, OK-version, aftale og første dag.')
      return
    }
    setRefusal(null)
    setWageTypeMissing(false)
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
      if (isWageTypeMissing(err)) setWageTypeMissing(true)
      else setRefusal(gapFillErrorText(err))
      setConfirming(false)
    } finally {
      setBusy(false)
    }
  }

  const position = values.position ? `stilling ${values.position}` : 'generel'
  const period = lastDay
    ? `fra og med ${danishDate(firstDay)} til og med ${danishDate(lastDay)}`
    : `fra og med ${danishDate(firstDay)} og uden slutdato`

  return (
    <div className={styles.createForm}>
      <h2 className={styles.createFormTitle}>Udfyld manglende lønart</h2>
      <form onSubmit={review}>
        <fieldset className={styles.fieldset} disabled={busy}>
          <div className={styles.formGrid}>
            {fillFields.map(({ name, label, required, date, hint }) => {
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
                    aria-describedby={invalid ? `gf-${name}-error` : undefined}
                    value={values[name]}
                    onChange={(e) => {
                      const { value } = e.target
                      setValues((v) => ({ ...v, [name]: value }))
                      if (name === 'wageType') setWageTypeMissing(false)
                    }}
                  />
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
              <Button type="button" variant="secondary" size="sm" onClick={() => onOrdinaryCreate(mapping)}>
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
        description={`Lønart ${values.wageType} gemmes for ${values.timeType} (${values.agreementCode}, ${values.okVersion}, ${position}) ${period}. En udfyldning kan ikke rettes bagud.`}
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
  const [editingKey, setEditingKey] = useState<string | null>(null)
  const [editForm, setEditForm] = useState<{ wageType: string; description: string }>({ wageType: '', description: '' })
  // S25 / TASK-2506 (ADR-019 pending) banner-with-retry precedent
  // (mirrors ProfileEditor.tsx:135). 412 from update / delete sets
  // `staleConflict`; the "Genindlæs" button refetches the list and clears it.
  const [staleConflict, setStaleConflict] = useState<{ expected?: number; actual?: number } | null>(null)

  // A refused change or delete is said in the row it was made from.
  const [rowError, setRowError] = useState<{ key: string; text: string } | null>(null)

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
  }

  const handleMutationError = (err: unknown) => {
    const e = err as Error & { status?: number; body?: { expectedVersion?: number; actualVersion?: number } }
    if (e.status === 412) {
      setStaleConflict({ expected: e.body?.expectedVersion, actual: e.body?.actualVersion })
    } else {
      setFormError(err instanceof Error ? err.message : String(err))
    }
  }

  const handleRowError = (item: WageTypeMappingItem, action: 'change' | 'delete', err: unknown) => {
    const { status } = err as Partial<WageTypeMappingMutationError>
    // A stale version also raises the banner, which holds the reload.
    if (status === 412) handleMutationError(err)
    setRowError({ key: mappingKey(item), text: rowErrorText(action, status) })
  }

  const handleStaleRefresh = async () => {
    setStaleConflict(null)
    setRowError(null)
    await refetch()
  }

  const handleCreate = async (e: FormEvent) => {
    e.preventDefault()
    // An empty pay code is left to the server, which every write shares (`wage_type_missing`).
    if (!form.timeType || !form.okVersion || !form.agreementCode) {
      setFormError('Udfyld venligst alle påkrævede felter.')
      return
    }
    setSubmitting(true)
    setFormError(null)
    setCreateMissing(false)
    try {
      await create({
        timeType: form.timeType,
        wageType: form.wageType,
        okVersion: form.okVersion,
        agreementCode: form.agreementCode,
        position: form.position,
        description: form.description || null,
      })
      setForm(emptyForm)
      setShowCreate(false)
    } catch (err) {
      if (isWageTypeMissing(err)) setCreateMissing(true)
      else handleMutationError(err)
    } finally {
      setSubmitting(false)
    }
  }

  const startEdit = (item: WithEtag<WageTypeMappingItem>) => {
    setEditingKey(mappingKey(item))
    setEditMissing(false)
    setRowError(null)
    setEditForm({
      wageType: item.wageType,
      description: item.description ?? '',
    })
  }

  const cancelEdit = () => {
    setEditingKey(null)
    setEditMissing(false)
    setRowError(null)
    setEditForm({ wageType: '', description: '' })
  }

  const saveEdit = async (item: WithEtag<WageTypeMappingItem>) => {
    setSubmitting(true)
    setEditMissing(false)
    setRowError(null)
    try {
      await updateMapping(item.etag, {
        timeType: item.timeType,
        wageType: editForm.wageType,
        okVersion: item.okVersion,
        agreementCode: item.agreementCode,
        position: item.position,
        description: editForm.description || null,
      })
      cancelEdit()
    } catch (err) {
      if (isWageTypeMissing(err)) setEditMissing(true)
      else handleRowError(item, 'change', err)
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
      handleRowError(item, 'delete', err)
    }
  }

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
        <Alert variant="success" onDismiss={() => setFilled(false)}>
          Udfyldningen er gemt. Listen viser kun tilknytninger uden slutdato.
        </Alert>
      )}

      {showFill && (
        <GapFillForm
          busy={submitting}
          setBusy={setSubmitting}
          fillGap={fillGap}
          onFilled={() => {
            setShowFill(false)
            setFilled(true)
          }}
          onCancel={() => setShowFill(false)}
          onOrdinaryCreate={(values) => openCreate(true, values)}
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
                          className={styles.inlineInput}
                          type="text"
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
                      <input
                        className={styles.inlineInput}
                        type="text"
                        disabled={submitting}
                        value={editForm.description}
                        onChange={(e) => setEditForm((f) => ({ ...f, description: e.target.value }))}
                        style={{ width: '140px' }}
                      />
                    ) : (
                      item.description ?? '—'
                    )}
                  </td>
                  <td>
                    {isEditing ? (
                      <>
                        <button
                          className={styles.saveBtn}
                          onClick={() => saveEdit(item)}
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

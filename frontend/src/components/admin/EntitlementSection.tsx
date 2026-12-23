import { useEffect, useState, type ChangeEvent, type FormEvent } from 'react'
import { Link } from 'react-router'
import { apiFetchWithEtag } from '../../lib/api'
import { useKeepFocus } from '../../hooks/useKeepFocus'
import { isUnknownOutcome, unknownOutcomeText } from '../../lib/unknownOutcome'
import type { components } from '../../lib/api-types'
import { formatVersionAsIfMatch } from '../../lib/etag'
import {
  TYPE_LABELS,
  TYPE_OPTIONS,
  ACCRUAL_OPTIONS,
  ACCRUAL_LABELS,
  MONTH_LABELS,
  entitlementTypeLabel,
  accrualModelLabel,
} from '../../lib/entitlementConstants'
import styles from './EntitlementSection.module.css'

// TASK-1B-3: Inline entitlements section for the agreement config editor.
// Sub-resource endpoints:
//   POST   /api/agreement-configs/{configId}/entitlements
//   PUT    /api/agreement-configs/{configId}/entitlements/{eid}  (If-Match required)
//   DELETE /api/agreement-configs/{configId}/entitlements/{eid}  (If-Match required)
// (The sibling GET list op has no FE caller — the parent editor receives the
// rows inline from the by-id agreement-config GET and passes them as props.)
//
// S118 / TASK-11801 (Typed API Contract retrofit Pass 5, PAT-012) — the create
// POST and the delete ride the TYPED structured forms; the hand-written
// 15-field `Entitlement` interface was DELETED for the GENERATED spec row,
// which additively surfaces `fullDayOnly` on the READ side (the S73 flag).
//
// S121 / TASK-12101 — the S118 NAMED DEFERRED DEFECT is FIXED (the create+
// update dead-ends: both verbs omitted `fullDayOnly`, tripping the
// FullDayOnlyGuard 422 for CARE_DAY/SENIOR_DAY; the update also omitted the
// then-binder-required `effectiveFrom` → 400 on every child edit). Under the
// S121 owner rulings: the create body DERIVES `fullDayOnly` from the chosen
// type (forced for CARE_DAY/SENIOR_DAY — ruling #2); the update body
// PRESERVES the edited row's current value with the type-forced floor (ruling
// #2, no new UI control); BOTH bodies deliberately OMIT `effectiveFrom` — the
// server defaults it to today (ruling #1, `effectiveFrom` is now optional on
// the wire). The PUT graduated from the legacy explicit-T form to the TYPED
// structured form; the `CHILD_ENTITLEMENT_PATH` route-helper pin and its
// eslint carve-out are gone — this file is on the FULL lint tier.

/** The GENERATED spec row (S118) — replaces the hand-written interface. The
    wire `entitlementType` / `accrualModel` are OPEN strings; the UI narrows
    via the `lib/entitlementConstants.ts` guards. */
export type Entitlement =
  components['schemas']['StatsTid.Backend.Api.Contracts.EntitlementConfigResponse']

type CreateChildEntitlementRequest =
  components['schemas']['StatsTid.Backend.Api.Endpoints.AgreementEntitlementEndpoints.CreateChildEntitlementRequest']

type UpdateChildEntitlementRequest =
  components['schemas']['StatsTid.Backend.Api.Endpoints.AgreementEntitlementEndpoints.UpdateChildEntitlementRequest']

/** S121 ruling #2 — the two types whose `fullDayOnly` is FORCED true (the DB
    CHECK `entitlement_configs_full_day_only_types` + the D-A ruling). */
function isFullDayForcedType(entitlementType: string): boolean {
  return entitlementType === 'CARE_DAY' || entitlementType === 'SENIOR_DAY'
}

interface EntitlementSectionProps {
  configId: string
  entitlements: Entitlement[]
  readOnly: boolean
  /** Reads the quotas again; false when that failed. */
  onRefresh: () => void | Promise<boolean>
  /** True while an open quota dialog holds a change. */
  onDirtyChange?: (dirty: boolean) => void
}

interface EntitlementFormState {
  entitlementType: string
  annualQuota: string
  accrualModel: string
  resetMonth: string
  carryoverMax: string
  proRateByPartTime: boolean
  isPerEpisode: boolean
  minAge: string
  description: string
}

const emptyForm: EntitlementFormState = {
  entitlementType: 'VACATION',
  annualQuota: '0',
  accrualModel: 'IMMEDIATE',
  resetMonth: '9', // VACATION's statutory month, the default type
  carryoverMax: '0',
  proRateByPartTime: false,
  isPerEpisode: false,
  minAge: '',
  description: '',
}

function entitlementToForm(e: Entitlement): EntitlementFormState {
  return {
    entitlementType: e.entitlementType,
    annualQuota: String(e.annualQuota),
    accrualModel: e.accrualModel,
    resetMonth: String(e.resetMonth),
    carryoverMax: String(e.carryoverMax),
    proRateByPartTime: e.proRateByPartTime,
    isPerEpisode: e.isPerEpisode,
    minAge: e.minAge === null ? '' : String(e.minAge),
    description: e.description ?? '',
  }
}

function parseNum(value: string, fallback: number): number {
  const parsed = Number.parseFloat(value)
  return Number.isFinite(parsed) ? parsed : fallback
}

function parseOptionalInt(value: string): number | null {
  if (!value.trim()) return null
  const parsed = Number.parseInt(value, 10)
  return Number.isFinite(parsed) ? parsed : null
}

// S121: `fullDayOnly` is DERIVED from the chosen type (forced true for
// CARE_DAY/SENIOR_DAY, false otherwise — ruling #2); `effectiveFrom` is
// deliberately OMITTED (the server defaults to today — ruling #1).
function formToCreateBody(f: EntitlementFormState): CreateChildEntitlementRequest {
  return {
    entitlementType: f.entitlementType,
    annualQuota: parseNum(f.annualQuota, 0),
    accrualModel: f.accrualModel,
    resetMonth: Number.parseInt(f.resetMonth, 10) || 1,
    carryoverMax: parseNum(f.carryoverMax, 0),
    proRateByPartTime: f.proRateByPartTime,
    isPerEpisode: f.isPerEpisode,
    minAge: parseOptionalInt(f.minAge),
    description: f.description.trim() || null,
    fullDayOnly: isFullDayForcedType(f.entitlementType),
  }
}

// S121: `fullDayOnly` is PRESERVED — the edited row's current value travels
// round-trip (no UI control), with the type-forced floor: a forced type is
// always true (ruling #2). `effectiveFrom` deliberately OMITTED (ruling #1).
function formToUpdateBody(
  f: EntitlementFormState,
  currentFullDayOnly: boolean,
): UpdateChildEntitlementRequest {
  return {
    entitlementType: f.entitlementType,
    annualQuota: parseNum(f.annualQuota, 0),
    accrualModel: f.accrualModel,
    resetMonth: Number.parseInt(f.resetMonth, 10) || 1,
    carryoverMax: parseNum(f.carryoverMax, 0),
    proRateByPartTime: f.proRateByPartTime,
    isPerEpisode: f.isPerEpisode,
    minAge: parseOptionalInt(f.minAge),
    description: f.description.trim() || null,
    fullDayOnly: isFullDayForcedType(f.entitlementType) || currentFullDayOnly,
  }
}

function formatDate(iso: string): string {
  try {
    return new Date(iso).toLocaleDateString('da-DK')
  } catch {
    return iso
  }
}

// Names nobody: the change can be the person's own, sent without an answer.
const CONFLICT = 'Kvoterne er ændret i mellemtiden og er hentet igen. Åbn rækken igen.'
const READING = 'Kvoterne hentes igen.'

/** The stored quota, field by field, as it is compared with what was typed. */
function storedLines(e: Entitlement): string[] {
  const yesNo = (on: boolean) => (on ? 'ja' : 'nej')
  return [
    `Aarlig kvote: ${e.annualQuota}`,
    `Maks overfoersel: ${e.carryoverMax}`,
    `Min. alder: ${e.minAge ?? 'ingen'}`,
    `Pro-rata for deltid: ${yesNo(e.proRateByPartTime)}`,
    `Per episode: ${yesNo(e.isPerEpisode)}`,
    `Akkumuleringsmodel: ${accrualModelLabel(e.accrualModel)}`,
    `Nulstillingsmaaned: ${MONTH_LABELS[e.resetMonth] ?? e.resetMonth}`,
    `Beskrivelse: ${e.description || '(ingen)'}`,
  ]
}

// The server words its refusals in English; these are the sentences the screen shows.
const RANGE_REFUSALS: Record<string, string> = {
  AnnualQuota: 'Årlig kvote kan ikke være negativ.',
  CarryoverMax: 'Maks. overførsel kan ikke være negativ.',
  ResetMonth: 'Nulstillingsmåneden skal være mellem 1 og 12.',
  MinAge: 'Min. alder kan ikke være negativ.',
}

/** The sentence for a refused write that is not a conflict. */
function refusalText(status: number, body: unknown): string {
  if (typeof body === 'object' && body !== null) {
    if ('suppliedResetMonth' in body) {
      return 'Ferie skal nulstilles i september (ferieåret går fra 1. september til 31. august).'
    }
    if ('suppliedFullDayOnly' in body) return 'Omsorgsdage og seniordage holdes som hele dage.'
    if ('immutable' in body) return 'Nulstillingsmåned og akkumuleringsmodel kan ikke ændres.'
    if ('suppliedEffectiveFrom' in body) return 'Kvoten kan kun ændres med virkning fra i dag.'
    if (status === 400 && 'error' in body) {
      const range = RANGE_REFUSALS[String(body.error).split(' ')[0]]
      if (range) return range
    }
  }
  if (status === 428) return 'Manglende versionstjek (If-Match). Genindlæs siden.'
  return `Kvoten blev afvist (HTTP ${status}).`
}

export function EntitlementSection({ configId, entitlements, readOnly, onRefresh, onDirtyChange }: EntitlementSectionProps) {
  const [showCreate, setShowCreate] = useState(false)
  // The row as it was when the edit dialog opened: the save sends this version, so a change made
  // meanwhile answers as a conflict instead of being overwritten.
  const [editing, setEditing] = useState<Entitlement | null>(null)
  const [form, setForm] = useState<EntitlementFormState>(emptyForm)
  const [submitting, setSubmitting] = useState(false)
  // A refusal can leave the dialog open; its fields were locked meanwhile.
  const keepFocus = useKeepFocus(submitting)
  const [error, setError] = useState<string | null>(null)
  const [success, setSuccess] = useState<string | null>(null)
  // Set by a read-only refusal: the version that may edit the quotas.
  const [activeConfigId, setActiveConfigId] = useState<string | null>(null)

  const clearMessages = () => {
    setError(null)
    setSuccess(null)
    setActiveConfigId(null)
    setRetry(null)
  }

  // Set when the quotas could not be read again: what to say until, and after, a new try succeeds.
  const [retry, setRetry] = useState<{ failed: string; done: string | null } | null>(null)

  const reload = async (failed: string, done: string | null) => {
    if ((await onRefresh()) === false) {
      setError(failed)
      setRetry({ failed, done })
    } else {
      setError(done)
      setRetry(null)
    }
  }

  // No answer or a server fault: the write may be stored. The dialog and what was typed stay, and
  // the quotas are read again. `what` completes "det er uvist, om …".
  // 404, 409 and 412 mean the row on screen is out of date: read the quotas again. Only the quotas,
  // so the agreement's unsaved edits stay. An open dialog stays with what was typed, and shows what
  // is stored now beside it.
  const showRefusal = async (status: number, body: unknown, what: string) => {
    if (isUnknownOutcome(status)) {
      const said = unknownOutcomeText(status, what)
      setError(`${said} ${READING}`)
      await reload(`${said} Kvoterne kunne ikke hentes igen.`, `${said} Kvoterne er hentet igen.`)
      return
    }
    if (typeof body === 'object' && body !== null) {
      // Neither is cured by reading the quotas again or by another try.
      const final = status === 404 && 'error' in body && body.error === 'Agreement config not found'
        ? 'Overenskomsten findes ikke længere.'
        : 'code' in body && body.code === 'quota_type_closed_today'
          ? 'Typen er slettet i dag og kan først oprettes igen i morgen.'
          : null
      if (final !== null) {
        closeDialog()
        setError(final)
        return
      }
    }
    if (status !== 404 && status !== 409 && status !== 412) {
      setError(refusalText(status, body))
      return
    }
    if (typeof body === 'object' && body !== null
      && 'error' in body && body.error === 'entitlements_read_only' && 'message' in body) {
      closeDialog()
      const message = String(body.message)
      if ('activeConfigId' in body && typeof body.activeConfigId === 'string') {
        setActiveConfigId(body.activeConfigId)
      }
      setError(message)
      await reload(message, message)
    } else if (showCreate || editing) {
      setError(`Kvoten blev ikke gemt. ${READING}`)
      await reload('Kvoten blev ikke gemt. Kvoterne kunne ikke hentes igen.', 'Kvoten blev ikke gemt. Kvoterne er hentet igen.')
    } else {
      setError(READING)
      await reload('Kvoterne er ændret i mellemtiden, men kunne ikke hentes igen.', CONFLICT)
    }
  }

  const emptiedProps = (value: string, id: string) =>
    value === '' ? { 'aria-invalid': true, 'aria-describedby': `${id}-error` } : {}
  const emptiedNote = (value: string, id: string) =>
    value === '' && (
      <span className={styles.fieldError} id={`${id}-error`}>Udfyld et tal (0 er tilladt).</span>
    )
  const hasEmptied = form.annualQuota === '' || form.carryoverMax === ''

  const setField = (key: keyof EntitlementFormState) =>
    (e: ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) => {
      const target = e.target
      const value =
        target instanceof HTMLInputElement && target.type === 'checkbox'
          ? target.checked
          : target.value
      setForm((f) => ({
        ...f,
        [key]: value,
        // The start month follows the type: September for vacation, else January.
        ...(key === 'entitlementType' ? { resetMonth: value === 'VACATION' ? '9' : '1' } : {}),
      }))
    }

  // The server holds one open row per type, and these are the open rows: only the other types can be
  // added. The add dialog starts on the first of them, with its month.
  const freeTypes = TYPE_OPTIONS.filter((t) => !entitlements.some((e) => e.entitlementType === t))
  const newForm: EntitlementFormState = {
    ...emptyForm,
    entitlementType: freeTypes[0] ?? emptyForm.entitlementType,
    resetMonth: (freeTypes[0] ?? 'VACATION') === 'VACATION' ? '9' : '1',
  }

  // What is stored for the open dialog's type, when it is not what the dialog was opened on: the
  // person chooses between that and what they typed. Not judged while a write is out.
  const dialogType = showCreate ? form.entitlementType : editing?.entitlementType
  const storedNow = entitlements.find((e) => e.entitlementType === dialogType)
  const changedSince = !submitting && storedNow
    && (showCreate || (editing && (storedNow.version !== editing.version || storedNow.configId !== editing.configId)))
    ? storedNow : null
  const gone = !submitting && editing !== null && !storedNow

  const openCreate = () => {
    setForm(newForm)
    clearMessages()
    setShowCreate(true)
    setEditing(null)
  }

  const openEdit = (ent: Entitlement) => {
    setForm(entitlementToForm(ent))
    clearMessages()
    setEditing(ent)
    setShowCreate(false)
  }

  const closeDialog = () => {
    setShowCreate(false)
    setEditing(null)
    setForm(emptyForm)
    setError(null)
  }

  // UNCONDITIONED create (no precondition — S118 demand map); typed 201.
  // S121: the body carries the DERIVED `fullDayOnly` and omits `effectiveFrom`
  // (server-defaulted today) — see the header note.
  const handleCreate = async (e: FormEvent) => {
    e.preventDefault()
    if (hasEmptied || changedSince) return
    keepFocus()
    setSubmitting(true)
    clearMessages()
    try {
      const result = await apiFetchWithEtag('/api/agreement-configs/{configId}/entitlements', {
        method: 'POST',
        params: { path: { configId } },
        body: formToCreateBody(form),
      })
      if (!result.ok) {
        await showRefusal(result.status, result.body, 'kvoten blev oprettet')
      } else {
        setSuccess('Berettigelse oprettet')
        closeDialog()
        await reload('Kvoterne kunne ikke hentes igen.', null)
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setSubmitting(false)
    }
  }

  // S121 — the GRADUATED typed If-Match PUT (the S118 deferred defect fixed):
  // `fullDayOnly` preserved from the edited row (type-forced floor),
  // `effectiveFrom` omitted (server-defaulted today).
  const handleUpdate = async (e: FormEvent) => {
    e.preventDefault()
    if (!editing || hasEmptied || changedSince || gone) return
    await update(editing)
  }

  /** `base`: the row the dialog was opened on, or the stored row shown beside the typed values when
      the person chose theirs over it. */
  const update = async (base: Entitlement) => {
    // What cannot be changed is the stored quota's, also when the dialog began as a create.
    const sent = { ...form, accrualModel: base.accrualModel, resetMonth: String(base.resetMonth) }
    setForm(sent)
    setEditing(base)
    setShowCreate(false)
    keepFocus()
    setSubmitting(true)
    clearMessages()
    try {
      const ifMatch = formatVersionAsIfMatch(base.version)
      const result = await apiFetchWithEtag(
        '/api/agreement-configs/{configId}/entitlements/{entitlementConfigId}',
        {
          method: 'PUT',
          params: { path: { configId, entitlementConfigId: base.configId } },
          ifMatch,
          body: formToUpdateBody(sent, base.fullDayOnly),
        },
      )
      if (!result.ok) {
        await showRefusal(result.status, result.body, 'kvoten blev gemt')
      } else {
        setSuccess('Berettigelse opdateret')
        closeDialog()
        await reload('Kvoterne kunne ikke hentes igen.', null)
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setSubmitting(false)
    }
  }

  // If-Match DELETE → declared 204 (typed data = undefined; no ETag stamped).
  const handleDelete = async (ent: Entitlement) => {
    const label = entitlementTypeLabel(ent.entitlementType)
    const ok = window.confirm(`Slet berettigelsen "${label}"?`)
    if (!ok) return
    setSubmitting(true)
    clearMessages()
    try {
      const ifMatch = formatVersionAsIfMatch(ent.version)
      const result = await apiFetchWithEtag(
        '/api/agreement-configs/{configId}/entitlements/{entitlementConfigId}',
        {
          method: 'DELETE',
          params: { path: { configId, entitlementConfigId: ent.configId } },
          ifMatch,
        },
      )
      if (!result.ok) {
        await showRefusal(result.status, result.body, 'kvoten blev slettet')
      } else {
        setSuccess('Berettigelse slettet')
        await reload('Kvoterne kunne ikke hentes igen.', null)
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setSubmitting(false)
    }
  }


  // What the open dialog started from; null when no dialog shows.
  const opened = showCreate ? newForm
    : editing ? entitlementToForm(editing) : null
  const changed = opened !== null && JSON.stringify(form) !== JSON.stringify(opened)

  useEffect(() => {
    onDirtyChange?.(changed)
    return () => onDirtyChange?.(false)
  }, [changed, onDirtyChange])

  const retryButton = retry && (
    <button type="button" className={styles.actionBtn} onClick={() => reload(retry.failed, retry.done)}>Prøv igen</button>
  )

  const comparison = changedSince && (
    <div className={styles.alert} role="group" aria-label="Gemt nu">
      <p>
        {editing ? 'Kvoten er ændret, siden du åbnede den.' : 'Der er nu en kvote af denne type.'} Vælg, hvad der skal gælde.
      </p>
      <p>Gemt nu:</p>
      <ul>
        {storedLines(changedSince).map((line) => <li key={line}>{line}</li>)}
      </ul>
    </div>
  )

  // The dialog's last row: the choice when the stored quota has changed, else the ordinary buttons.
  const dialogActions = (saveLabel: string) => (
    <>
      {comparison}
      {gone && (
        <div className={styles.alert} role="alert">
          Kvoten findes ikke længere. Det, du har skrevet, står stadig i felterne.
        </div>
      )}
      <div className={styles.dialogActions}>
        {changedSince ? (
          <>
            <button type="button" className={styles.cancelBtn} onClick={closeDialog}>
              Behold det gemte
            </button>
            <button key="mine" type="button" className={styles.saveBtn} disabled={hasEmptied} onClick={() => update(changedSince)}>
              Gem mine i stedet
            </button>
          </>
        ) : (
          <>
            <button type="button" className={styles.cancelBtn} onClick={closeDialog}>
              Annuller
            </button>
            {!gone && (
              <button key="save" type="submit" className={styles.saveBtn} disabled={submitting || hasEmptied}>
                {saveLabel}
              </button>
            )}
          </>
        )}
      </div>
    </>
  )

  return (
    <div className={styles.section}>
      <div className={styles.sectionHeader}>
        <h3 className={styles.sectionTitle}>Berettigelser</h3>
        {readOnly ? (
          <span className={styles.readOnlyNote}>
            Skrivebeskyttet: kvoter redigeres på overenskomstens aktive version, eller på en kladde, når ingen er aktiv. En arkiveret version kan ikke redigeres.
          </span>
        ) : freeTypes.length > 0 && (
          <button className={styles.addBtn} onClick={openCreate} disabled={submitting}>
            Tilfoej berettigelse
          </button>
        )}
      </div>

      {error && (
        <div className={styles.alert} role="alert">
          {error}
          {activeConfigId && (
            <> <Link to={`/global/overenskomster/${activeConfigId}`}>Gå til den aktive version</Link></>
          )}
          {retryButton && <> {retryButton}</>}
        </div>
      )}
      {success && <div className={styles.success}>{success}</div>}

      {entitlements.length === 0 ? (
        <div className={styles.emptyState}>Ingen berettigelser konfigureret for denne overenskomst</div>
      ) : (
        <table className={styles.table}>
          <thead>
            <tr>
              <th>Type</th>
              <th>Akkumulering</th>
              <th className={styles.numeric}>Aarlig kvote</th>
              <th className={styles.numeric}>Overfoersel</th>
              <th>Nulstilling</th>
              <th>Fra</th>
              {!readOnly && <th>Handlinger</th>}
            </tr>
          </thead>
          <tbody>
            {entitlements.map((ent) => (
              <tr key={ent.configId}>
                <td>{entitlementTypeLabel(ent.entitlementType)}</td>
                <td>{accrualModelLabel(ent.accrualModel)}</td>
                <td className={styles.numeric}>{ent.annualQuota}</td>
                <td className={styles.numeric}>{ent.carryoverMax}</td>
                <td>{MONTH_LABELS[ent.resetMonth] ?? ent.resetMonth}</td>
                <td>{formatDate(ent.effectiveFrom)}</td>
                {!readOnly && (
                  <td>
                    <button className={styles.actionBtn} onClick={() => openEdit(ent)} disabled={submitting}>
                      Rediger
                    </button>
                    <button className={styles.deleteBtn} onClick={() => handleDelete(ent)} disabled={submitting}>
                      Slet
                    </button>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {/* Create dialog */}
      {showCreate && (
        <div className={styles.overlay} onClick={changed ? undefined : closeDialog}>
          <div className={styles.dialog} onClick={(e) => e.stopPropagation()}>
            <h2 className={styles.dialogTitle}>Tilfoej berettigelse</h2>
            <div className={styles.dialogInfo}>
              Gaeldende fra-dato saettes af serveren. Type, akkumuleringsmodel og nulstillingsmaaned er fastlaaste efter oprettelse.
            </div>
            <form onSubmit={handleCreate}>
              <fieldset className={styles.formGrid} disabled={submitting}>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-type">
                    Type <span className={styles.required}>*</span>
                  </label>
                  <select
                    className={styles.input}
                    id="es-type"
                    value={form.entitlementType}
                    onChange={setField('entitlementType')}
                  >
                    {TYPE_OPTIONS.filter((t) => t === form.entitlementType || freeTypes.includes(t)).map((t) => (
                      <option key={t} value={t}>{TYPE_LABELS[t]}</option>
                    ))}
                  </select>
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-accrual">
                    Akkumuleringsmodel <span className={styles.required}>*</span>
                  </label>
                  <select
                    className={styles.input}
                    id="es-accrual"
                    value={form.accrualModel}
                    onChange={setField('accrualModel')}
                  >
                    {ACCRUAL_OPTIONS.map((m) => (
                      <option key={m} value={m}>{ACCRUAL_LABELS[m]}</option>
                    ))}
                  </select>
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-resetmonth">
                    Nulstillingsmaaned <span className={styles.required}>*</span>
                  </label>
                  <select
                    className={styles.input}
                    id="es-resetmonth"
                    value={form.resetMonth}
                    onChange={setField('resetMonth')}
                  >
                    {Object.entries(MONTH_LABELS).map(([num, label]) => (
                      <option key={num} value={num}>{label}</option>
                    ))}
                  </select>
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-quota">
                    Aarlig kvote <span className={styles.required}>*</span>
                  </label>
                  <input
                    className={styles.input}
                    id="es-quota"
                    type="number"
                    required
                    step={0.01}
                    value={form.annualQuota}
                    onChange={setField('annualQuota')}
                    {...emptiedProps(form.annualQuota, 'es-quota')}
                  />
                  {emptiedNote(form.annualQuota, 'es-quota')}
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-carryover">
                    Maks overfoersel
                  </label>
                  <input
                    className={styles.input}
                    id="es-carryover"
                    type="number"
                    step={0.01}
                    value={form.carryoverMax}
                    onChange={setField('carryoverMax')}
                    {...emptiedProps(form.carryoverMax, 'es-carryover')}
                  />
                  {emptiedNote(form.carryoverMax, 'es-carryover')}
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-minage">
                    Min. alder (valgfri)
                  </label>
                  <input
                    className={styles.input}
                    id="es-minage"
                    type="number"
                    step={1}
                    value={form.minAge}
                    onChange={setField('minAge')}
                    placeholder="Tom = ingen kraevet alder"
                  />
                </div>
                <div className={styles.checkboxField}>
                  <input
                    className={styles.checkbox}
                    id="es-prorate"
                    type="checkbox"
                    checked={form.proRateByPartTime}
                    onChange={setField('proRateByPartTime')}
                  />
                  <label className={styles.checkboxLabel} htmlFor="es-prorate">
                    Pro-rata for deltid
                  </label>
                </div>
                <div className={styles.checkboxField}>
                  <input
                    className={styles.checkbox}
                    id="es-perepisode"
                    type="checkbox"
                    checked={form.isPerEpisode}
                    onChange={setField('isPerEpisode')}
                  />
                  <label className={styles.checkboxLabel} htmlFor="es-perepisode">
                    Per episode (ikke kvote)
                  </label>
                </div>
                <div className={styles.formFieldFull}>
                  <label className={styles.formLabel} htmlFor="es-desc">
                    Beskrivelse
                  </label>
                  <textarea
                    className={styles.textarea}
                    id="es-desc"
                    value={form.description}
                    onChange={setField('description')}
                    placeholder="Valgfri beskrivelse"
                  />
                </div>
              </fieldset>

              {error && <div className={styles.alert}>{error}{retryButton && <> {retryButton}</>}</div>}

              {dialogActions(submitting ? 'Opretter...' : 'Opret')}
            </form>
          </div>
        </div>
      )}

      {/* Edit dialog */}
      {editing && (
        <div className={styles.overlay} onClick={changed ? undefined : closeDialog}>
          <div className={styles.dialog} onClick={(e) => e.stopPropagation()}>
            <h2 className={styles.dialogTitle}>Rediger berettigelse</h2>
            <div className={styles.dialogInfo}>
              {entitlementTypeLabel(editing.entitlementType)} — gaeldende fra {formatDate(editing.effectiveFrom)} (version {editing.version}).
              Type, akkumuleringsmodel og nulstillingsmaaned er fastlaaste.
            </div>
            <form onSubmit={handleUpdate}>
              <fieldset className={styles.formGrid} disabled={submitting}>
                <div className={styles.formField}>
                  <label className={styles.formLabel}>
                    Type
                    <span className={styles.frozenHint}>(fastlaast)</span>
                  </label>
                  <input
                    className={`${styles.input} ${styles.readOnly}`}
                    type="text"
                    value={entitlementTypeLabel(editing.entitlementType)}
                    readOnly
                    aria-readonly="true"
                  />
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-edit-accrual">
                    Akkumuleringsmodel
                    <span className={styles.frozenHint}>(fastlaast)</span>
                  </label>
                  <input
                    id="es-edit-accrual"
                    className={`${styles.input} ${styles.readOnly}`}
                    type="text"
                    value={accrualModelLabel(editing.accrualModel)}
                    readOnly
                    aria-readonly="true"
                  />
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-edit-resetmonth">
                    Nulstillingsmaaned
                    <span className={styles.frozenHint}>(fastlaast)</span>
                  </label>
                  <input
                    id="es-edit-resetmonth"
                    className={`${styles.input} ${styles.readOnly}`}
                    type="text"
                    value={MONTH_LABELS[editing.resetMonth] ?? String(editing.resetMonth)}
                    readOnly
                    aria-readonly="true"
                  />
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-edit-quota">
                    Aarlig kvote <span className={styles.required}>*</span>
                  </label>
                  <input
                    className={styles.input}
                    id="es-edit-quota"
                    type="number"
                    required
                    step={0.01}
                    value={form.annualQuota}
                    onChange={setField('annualQuota')}
                    {...emptiedProps(form.annualQuota, 'es-edit-quota')}
                  />
                  {emptiedNote(form.annualQuota, 'es-edit-quota')}
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-edit-carryover">
                    Maks overfoersel
                  </label>
                  <input
                    className={styles.input}
                    id="es-edit-carryover"
                    type="number"
                    step={0.01}
                    value={form.carryoverMax}
                    onChange={setField('carryoverMax')}
                    {...emptiedProps(form.carryoverMax, 'es-edit-carryover')}
                  />
                  {emptiedNote(form.carryoverMax, 'es-edit-carryover')}
                </div>
                <div className={styles.formField}>
                  <label className={styles.formLabel} htmlFor="es-edit-minage">
                    Min. alder (valgfri)
                  </label>
                  <input
                    className={styles.input}
                    id="es-edit-minage"
                    type="number"
                    step={1}
                    value={form.minAge}
                    onChange={setField('minAge')}
                    placeholder="Tom = ingen kraevet alder"
                  />
                </div>
                <div className={styles.checkboxField}>
                  <input
                    className={styles.checkbox}
                    id="es-edit-prorate"
                    type="checkbox"
                    checked={form.proRateByPartTime}
                    onChange={setField('proRateByPartTime')}
                  />
                  <label className={styles.checkboxLabel} htmlFor="es-edit-prorate">
                    Pro-rata for deltid
                  </label>
                </div>
                <div className={styles.checkboxField}>
                  <input
                    className={styles.checkbox}
                    id="es-edit-perepisode"
                    type="checkbox"
                    checked={form.isPerEpisode}
                    onChange={setField('isPerEpisode')}
                  />
                  <label className={styles.checkboxLabel} htmlFor="es-edit-perepisode">
                    Per episode (ikke kvote)
                  </label>
                </div>
                <div className={styles.formFieldFull}>
                  <label className={styles.formLabel} htmlFor="es-edit-desc">
                    Beskrivelse
                  </label>
                  <textarea
                    className={styles.textarea}
                    id="es-edit-desc"
                    value={form.description}
                    onChange={setField('description')}
                    placeholder="Valgfri beskrivelse"
                  />
                </div>
              </fieldset>

              {error && <div className={styles.alert}>{error}{retryButton && <> {retryButton}</>}</div>}

              {dialogActions(submitting ? 'Gemmer...' : 'Gem')}
            </form>
          </div>
        </div>
      )}
    </div>
  )
}

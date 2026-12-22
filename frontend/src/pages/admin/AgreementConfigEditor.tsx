import { useState, useEffect, useCallback, type ChangeEvent, useRef } from 'react'
import { useParams, useNavigate } from 'react-router'
import { apiFetchWithEtag } from '../../lib/api'
import { formatVersionAsIfMatch, resolveEtag } from '../../lib/etag'
import { useAgreementConfigActions, useNewestVersionDate, isConfigMutationError } from '../../hooks/useAgreementConfigs'
import type { AgreementConfig } from '../../hooks/useAgreementConfigs'
import { EntitlementSection, type Entitlement } from '../../components/admin/EntitlementSection'
import { Button, Dialog, Spinner } from '../../components/ui'
import { registerPageSaves } from '../../lib/pageSaves'
import { useCalendarToday } from '../../contexts/CalendarContext'
import { formatEffectiveDateLong } from './editPerson/EffectiveDatePicker'
import { dateBoundRefusal, dateRefusalFrom, isCalendarDate, laterDate, predecessorFloor, type DateRefusal } from './nearestMondayOffer'
import styles from './AgreementConfigEditor.module.css'

// S118 / TASK-11801 (PAT-012) — the by-id GET rides the TYPED spec-keyed form;
// the local hand-written `AgreementConfigWithEntitlements` interface (which
// falsely marked `entitlements`/`entitlementsReadOnly` optional) was DELETED —
// the spec `AgreementConfigWithEntitlementsResponse` declares both required.
//
// The form deliberately OMITS the 5 compliance fields
// (`maxDailyHours` / `minimumRestHours` / `restPeriodDerogationAllowed` /
// `weeklyMaxHoursReferencePeriod` / `voluntaryUnsocialHoursAllowed`): they are
// not shown or edited here, and a save that leaves them out keeps their stored
// values, because the server keeps every member a save does not carry (QUAL-294).
// Sending them with defaults would reset them.
type ConfigForm = Omit<
  AgreementConfig,
  | 'configId' | 'version' | 'createdBy' | 'createdAt' | 'updatedAt'
  | 'publishedAt' | 'archivedAt' | 'clonedFromId' | 'appliesFrom'
  | 'maxDailyHours' | 'minimumRestHours' | 'restPeriodDerogationAllowed'
  | 'weeklyMaxHoursReferencePeriod' | 'voluntaryUnsocialHoursAllowed'
>

const NORM_MODELS = [
  { value: 'WEEKLY_HOURS', label: 'Ugentlige timer' },
  { value: 'ANNUAL_ACTIVITY', label: 'Arlig aktivitet' },
]

const STATUS_LABELS: Record<string, string> = {
  DRAFT: 'Kladde',
  ACTIVE: 'Aktiv',
  ARCHIVED: 'Arkiveret',
}

function emptyForm(): ConfigForm {
  return {
    agreementCode: '',
    okVersion: '',
    status: 'DRAFT',
    description: '',
    normModel: 'WEEKLY_HOURS',
    weeklyNormHours: 37,
    annualNormHours: 1924,
    hasOvertime: false,
    hasMerarbejde: false,
    eveningSupplementEnabled: false,
    nightSupplementEnabled: false,
    weekendSupplementEnabled: false,
    holidaySupplementEnabled: false,
    eveningStart: 17,
    eveningEnd: 23,
    nightStart: 23,
    nightEnd: 6,
    eveningRate: 0,
    nightRate: 0,
    weekendSaturdayRate: 0,
    weekendSundayRate: 0,
    holidayRate: 0,
    onCallDutyEnabled: false,
    onCallDutyRate: 0,
    callInWorkEnabled: false,
    callInMinimumHours: 3,
    callInRate: 1,
    travelTimeEnabled: false,
    workingTravelRate: 1,
    nonWorkingTravelRate: 0.5,
  }
}

function configToForm(config: AgreementConfig): ConfigForm {
  return {
    agreementCode: config.agreementCode,
    okVersion: config.okVersion,
    status: config.status,
    description: config.description,
    normModel: config.normModel,
    weeklyNormHours: config.weeklyNormHours,
    annualNormHours: config.annualNormHours,
    hasOvertime: config.hasOvertime,
    hasMerarbejde: config.hasMerarbejde,
    eveningSupplementEnabled: config.eveningSupplementEnabled,
    nightSupplementEnabled: config.nightSupplementEnabled,
    weekendSupplementEnabled: config.weekendSupplementEnabled,
    holidaySupplementEnabled: config.holidaySupplementEnabled,
    eveningStart: config.eveningStart,
    eveningEnd: config.eveningEnd,
    nightStart: config.nightStart,
    nightEnd: config.nightEnd,
    eveningRate: config.eveningRate,
    nightRate: config.nightRate,
    weekendSaturdayRate: config.weekendSaturdayRate,
    weekendSundayRate: config.weekendSundayRate,
    holidayRate: config.holidayRate,
    onCallDutyEnabled: config.onCallDutyEnabled,
    onCallDutyRate: config.onCallDutyRate,
    callInWorkEnabled: config.callInWorkEnabled,
    callInMinimumHours: config.callInMinimumHours,
    callInRate: config.callInRate,
    travelTimeEnabled: config.travelTimeEnabled,
    workingTravelRate: config.workingTravelRate,
    nonWorkingTravelRate: config.nonWorkingTravelRate,
  }
}

const UNSAVED_PUBLISH =
  'Du har ændringer, der ikke er gemt. Tryk Gem først: det er den gemte version, der publiceres.'
const UNSAVED_QUOTA_PUBLISH = 'En kvote er ikke gemt. Gem eller annuller den først.'

/** The fields the server refuses 0 for. */
const ABOVE_ZERO: ReadonlySet<string> = new Set(['weeklyNormHours', 'annualNormHours'])

// The server words its refusals in English; these are the sentences the screen shows.
const REFUSALS: Record<string, string> = {
  'WeeklyNormHours must be > 0 and <= 50': 'Ugentlige normtimer skal være over 0 og højst 50.',
  'AnnualNormHours must be > 0': 'Årlige normtimer skal være over 0.',
  'Supplement rates must be >= 0': 'Tillægssatser kan ikke være negative.',
  'Rates must be >= 0': 'Satser kan ikke være negative.',
  'CallInMinimumHours must be >= 0': 'Minimumstimer ved tilkald kan ikke være negative.',
  'EveningStart must be 0-23': 'Aftentillæggets start skal være en time fra 0 til 23.',
  'EveningEnd must be 0-23': 'Aftentillæggets slut skal være en time fra 0 til 23.',
  'NightStart must be 0-23': 'Nattillæggets start skal være en time fra 0 til 23.',
  'NightEnd must be 0-23': 'Nattillæggets slut skal være en time fra 0 til 23.',
  'AgreementCode is required': 'Udfyld overenskomstkoden.',
  'OkVersion is required': 'Udfyld OK-versionen.',
  'Invalid normModel. Must be WEEKLY_HOURS or ANNUAL_ACTIVITY': 'Vælg en normmodel.',
  'Agreement config not found': 'Overenskomsten findes ikke.',
  'Source agreement config not found': 'Overenskomsten, der skulle klones, findes ikke.',
  'Only DRAFT configs can be updated': 'Kun en kladde kan ændres. Genindlæs siden.',
  "An agreement configuration's AgreementCode and OkVersion cannot change; clone it to the other key instead.":
    'Overenskomstkode og OK-version kan ikke ændres. Klon overenskomsten til den anden kode i stedet.',
  'Only a draft can be archived. Publish a successor to replace the active configuration.':
    'Kun en kladde kan arkiveres. Publicer en efterfølger for at erstatte den aktive version.',
}

/** The Danish sentence for a refusal body, else the text as it came. */
function refusalText(body: unknown, otherwise: string): string {
  if (typeof body === 'object' && body !== null && 'error' in body) {
    return REFUSALS[String(body.error)] ?? otherwise
  }
  return otherwise
}

/** True when the form shows something else than the baseline. An absent and an empty text are the
    same; an emptied number (NaN) differs from every stored one. */
function formDiffers(form: ConfigForm, baseline: ConfigForm): boolean {
  return Object.entries(baseline).some(
    ([key, value]) => !Object.is(Reflect.get(form, key) ?? '', value ?? ''),
  )
}

function formatDateTime(dateStr: string | null): string {
  if (!dateStr) return '\u2014'
  try {
    return new Date(dateStr).toLocaleString('da-DK')
  } catch {
    return dateStr
  }
}

function statusBadgeClass(status: string): string {
  switch (status) {
    case 'ACTIVE':
      return `${styles.badge} ${styles.badgeActive}`
    case 'ARCHIVED':
      return `${styles.badge} ${styles.badgeArchived}`
    default:
      return styles.badge
  }
}

export function AgreementConfigEditor() {
  const { configId } = useParams<{ configId: string }>()
  const navigate = useNavigate()
  const isNew = !configId

  const { createConfig, updateConfig, cloneConfig, publishConfig, archiveConfig } = useAgreementConfigActions()

  const [config, setConfig] = useState<AgreementConfig | null>(null)
  // TASK-1B-3: inline entitlements from the by-id GET response.
  const [entitlements, setEntitlements] = useState<Entitlement[]>([])
  const [entitlementsReadOnly, setEntitlementsReadOnly] = useState(false)
  // S25 / TASK-2506 (ADR-019 pending): track the wire-format ETag for the
  // currently-loaded config so the next PUT/Publish/Archive can If-Match on
  // it. Sourced from the GET response header (with body.version fallback).
  const [etag, setEtag] = useState<string | null>(null)
  const [form, setForm] = useState<ConfigForm>(emptyForm())
  const [loading, setLoading] = useState(!isNew)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [success, setSuccess] = useState<string | null>(null)
  const [confirmDialog, setConfirmDialog] = useState<'publish' | 'archive' | null>(null)
  // S25 / TASK-2506 banner-with-retry precedent (mirrors ProfileEditor.tsx:135).
  const [staleConflict, setStaleConflict] = useState<{ expected?: number; actual?: number } | null>(null)

  const isReadOnly = config !== null && config.status !== 'DRAFT'

  const dirty =
    (isNew || config !== null) && formDiffers(form, config ? configToForm(config) : emptyForm())
  const hasEmptied = Object.values(form).some((v) => Number.isNaN(v))
  // Set by the quota section while its dialog holds a change.
  const [quotaDirty, setQuotaDirty] = useState(false)
  const unsaved = dirty || quotaDirty
  const publishRefusal = dirty ? UNSAVED_PUBLISH : UNSAVED_QUOTA_PUBLISH
  // What the user was about to do when the page stopped to ask.
  const [pending, setPending] = useState<(() => void) | null>(null)
  const ask = (action: () => void) => (unsaved ? setPending(() => action) : action())

  // While edits are unsaved, every way out asks first: in-app links, closing or reloading the tab,
  // and "Log ud" (which asks the page's registered saves).
  // shortcut(QUAL-332): browser Back/Forward leaves without asking (BrowserRouter cannot block it);
  // upgrade when the app moves to a data router with useBlocker.
  useEffect(() => {
    if (!unsaved) return
    const onUnload = (e: BeforeUnloadEvent) => e.preventDefault()
    // Capture phase on document: runs before the router's own click handler, which then stands down.
    const onClick = (e: MouseEvent) => {
      if (e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return
      const a = e.target instanceof Element ? e.target.closest('a[href]') : null
      if (!(a instanceof HTMLAnchorElement) || a.target === '_blank') return
      if (a.origin !== window.location.origin) return
      e.preventDefault()
      const to = a.pathname + a.search + a.hash
      setPending(() => () => navigate(to))
    }
    const unregister = registerPageSaves(async () => 'failed')
    window.addEventListener('beforeunload', onUnload)
    document.addEventListener('click', onClick, true)
    return () => {
      unregister()
      window.removeEventListener('beforeunload', onUnload)
      document.removeEventListener('click', onClick, true)
    }
  }, [unsaved, navigate])

  // The publish date: today by default, never later (the server refuses a future date), never before
  // the newest published version of the key. The server stays the authority on all three date rules;
  // a refusal is shown with the dates it would accept (nearestMondayOffer.ts).
  const today = useCalendarToday()
  // The version list is read when the publish dialog opens (an empty code skips the read).
  const newestVersion = useNewestVersionDate(
    confirmDialog === 'publish' ? (config?.agreementCode ?? '') : '',
    config?.okVersion ?? '',
  )
  // The date the server last named as the earliest it accepts (a BEFORE_PREDECESSOR answer): it
  // raises the version read's bound, never lowers it; the next opening of the publish dialog clears it.
  const [floor, setFloor] = useState<string | null>(null)
  const publishBound = laterDate(newestVersion.date, floor)
  // The current dialog interaction, bumped (changed()) when a dialog opens, when the publish date is
  // changed, when a "Brug ..." offer is taken, and when closeDialog() closes it. The not-DRAFT effect
  // below closes without bumping; harmless, as no publish is pending then. The answer to an earlier
  // publish compares its value with the current one to tell whether it still belongs to what is on screen.
  const interaction = useRef(0)
  const changed = () => { interaction.current += 1 }
  const closeDialog = () => { changed(); setConfirmDialog(null) }
  // null = untouched (today); a cleared field is '' and disables the confirm.
  const [publishDate, setPublishDate] = useState<string | null>(null)
  const [dateRefusal, setDateRefusal] = useState<DateRefusal | null>(null)
  const publishDateInput = useRef<HTMLInputElement>(null)
  const effectivePublishDate = publishDate ?? today
  // The refusal the screen already knows (a date out of bounds), shown before anything is sent.
  const boundRefusal =
    newestVersion.status === 'loaded'
      ? dateBoundRefusal(effectivePublishDate, today, publishBound)
      : null
  const publishBlocked =
    newestVersion.status !== 'loaded' || !isCalendarDate(effectivePublishDate) || boundRefusal !== null
  const shownRefusal = boundRefusal ?? dateRefusal

  // The dialog opens with focus on its date input (publish only; archive has no field).
  useEffect(() => {
    if (confirmDialog === 'publish') publishDateInput.current?.focus()
  }, [confirmDialog])

  // S126 / F2 — stale-response guard. Keyed on [configId, isNew]: navigating between config rows
  // while a load is in flight would otherwise let the abandoned config's response win, and this
  // handler also sets the ETag — so a stale landing would arm the NEXT If-Match with the wrong
  // version, turning a display race into a failed or misdirected write.
  const latestConfigRequestId = useRef(0)
  // The quotas have their own counter: a quota reload must not cancel a load of the whole page.
  const latestEntitlementRequestId = useRef(0)

  // `quiet`: read again without replacing the page with the spinner, so an open dialog is not remounted.
  const fetchConfig = useCallback(async (quiet = false) => {
    if (isNew || !configId) return
    const requestId = ++latestConfigRequestId.current
    const entitlementRequestId = ++latestEntitlementRequestId.current
    if (!quiet) setLoading(true)
    setError(null)
    // S25 / TASK-2506: capture the by-id ETag header for the next If-Match
    // (header-preferred, body.version fallback for cross-origin deployments).
    // TASK-1B-3: the by-id response includes entitlements + entitlementsReadOnly
    // (S118: spec-required — the typed form derives both, no `??` fallback).
    const result = await apiFetchWithEtag('/api/agreement-configs/{configId}', {
      method: 'GET',
      params: { path: { configId } },
    })
    // A newer request superseded this one while it was in flight — drop it.
    if (requestId !== latestConfigRequestId.current) return
    if (result.ok) {
      const { data, etag: rawEtag } = result.data
      const { etag: resolvedEtag } = resolveEtag(rawEtag, data)
      setConfig(data)
      setEtag(resolvedEtag ?? formatVersionAsIfMatch(data.version))
      setForm(configToForm(data))
      if (entitlementRequestId === latestEntitlementRequestId.current) {
        setEntitlements(data.entitlements)
        setEntitlementsReadOnly(data.entitlementsReadOnly)
      }
    } else {
      setError(refusalText(result.body, result.error))
    }
    setLoading(false)
  }, [configId, isNew])

  useEffect(() => { fetchConfig() }, [fetchConfig])

  // After a quota write only the quotas are read again: the form, and the version the next save
  // checks against, stay as the user has them.
  const refreshEntitlements = async () => {
    if (!configId) return true
    const requestId = ++latestEntitlementRequestId.current
    const result = await apiFetchWithEtag('/api/agreement-configs/{configId}', {
      method: 'GET',
      params: { path: { configId } },
    })
    // A newer read answers for this one.
    if (requestId !== latestEntitlementRequestId.current) return true
    if (result.ok) {
      setEntitlements(result.data.data.entitlements)
      setEntitlementsReadOnly(result.data.data.entitlementsReadOnly)
    }
    return result.ok
  }

  // Defence in depth: a dialog never stays open on a config that is no longer a draft. Not reachable
  // from the screen today (Publicer and Arkiver only show for a draft, and a late publish success
  // arrives after its dialog is closed).
  useEffect(() => {
    if (config && config.status !== 'DRAFT') setConfirmDialog(null)
  }, [config])

  const setField = <K extends keyof ConfigForm>(key: K, value: ConfigForm[K]) => {
    setForm((f) => ({ ...f, [key]: value }))
  }

  const handleTextChange = (key: keyof ConfigForm) => (e: ChangeEvent<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>) => {
    setField(key, e.target.value)
  }

  const handleNumberChange = (key: keyof ConfigForm) => (e: ChangeEvent<HTMLInputElement>) => {
    // An emptied field stays empty (NaN) until a number is typed; Gem is blocked meanwhile.
    setField(key, parseFloat(e.target.value))
  }

  const numberInput = (key: keyof ConfigForm, step: string) => {
    const value = form[key]
    const emptied = Number.isNaN(value)
    return (
      <>
        <input
          id={`ac-${key}`}
          className={styles.input}
          type="number"
          step={step}
          value={typeof value === 'number' && !emptied ? value : ''}
          onChange={handleNumberChange(key)}
          readOnly={isReadOnly}
          aria-invalid={emptied || undefined}
          aria-describedby={emptied ? `ac-${key}-error` : undefined}
        />
        {emptied && (
          <span className={styles.fieldError} id={`ac-${key}-error`}>
            {ABOVE_ZERO.has(key) ? 'Udfyld et tal over 0.' : 'Udfyld et tal (0 er tilladt).'}
          </span>
        )}
      </>
    )
  }

  const handleCheckboxChange = (key: keyof ConfigForm) => (e: ChangeEvent<HTMLInputElement>) => {
    setField(key, e.target.checked)
  }

  // S25 / TASK-2506 helper: classify thrown mutation errors and either set the
  // stale-conflict banner (412) or surface a generic error (anything else).
  // S118: runtime type guard instead of an `as` cast (PAT-012 no-`as` surface).
  const handleMutationError = (err: unknown) => {
    if (isConfigMutationError(err) && err.status === 412) {
      setStaleConflict({ expected: err.body?.expectedVersion, actual: err.body?.actualVersion })
    } else {
      const message = err instanceof Error ? err.message : String(err)
      setError(isConfigMutationError(err) ? refusalText(err.body, message) : message)
    }
  }

  // The fields are locked while a request is out; the focus it took away is given back after.
  const focusBefore = useRef<Element | null>(null)
  const startRequest = () => {
    focusBefore.current = document.activeElement
    setSaving(true)
  }
  useEffect(() => {
    if (saving) return
    const el = focusBefore.current
    focusBefore.current = null
    if (el instanceof HTMLElement && el.isConnected && document.activeElement === document.body) el.focus()
  }, [saving])

  const handleStaleRefresh = async () => {
    setStaleConflict(null)
    await fetchConfig()
  }

  const handleSave = async () => {
    if (hasEmptied) return
    startRequest()
    setError(null)
    setSuccess(null)
    setStaleConflict(null)
    try {
      if (isNew) {
        const result = await createConfig(form)
        navigate(`/global/overenskomster/${result.configId}`, { replace: true })
      } else if (configId) {
        if (!etag) {
          setError('ETag mangler — genindlaes konfigurationen.')
          return
        }
        await updateConfig(configId, etag, form)
        setSuccess('Konfiguration gemt')
        // Quiet, so the page stays mounted: the focus and an open quota row survive.
        await fetchConfig(true)
      }
    } catch (err) {
      handleMutationError(err)
    } finally {
      setSaving(false)
    }
  }

  const handlePublish = async () => {
    if (!configId) return
    if (!etag) {
      setError('ETag mangler — genindlaes konfigurationen.')
      return
    }
    if (publishBlocked) return
    // The form can be edited behind the open dialog (keyboard).
    if (unsaved) {
      closeDialog()
      setError(publishRefusal)
      return
    }
    const mine = interaction.current
    startRequest()
    setError(null)
    setStaleConflict(null)
    setDateRefusal(null)
    try {
      await publishConfig(configId, etag, effectivePublishDate)
      // An answer for a dialog that was closed since changes nothing on screen except the config, which
      // is read again without the page spinner (it is now published; the effect above closes any dialog).
      if (mine === interaction.current) navigate('/global/overenskomster')
      else await fetchConfig(true)
    } catch (err) {
      if (mine !== interaction.current) return
      // A refused date keeps the dialog open with the dates the server would accept; every other
      // error closes it and shows as before. The server's own floor is kept and the version read
      // is taken again, so the screen's bound catches up with the key.
      const named = isConfigMutationError(err) ? predecessorFloor(err) : null
      if (named) {
        setFloor(named)
        newestVersion.retry()
      }
      const refusal = isConfigMutationError(err)
        ? dateRefusalFrom(err, today, laterDate(publishBound, named))
        : null
      if (refusal) {
        setDateRefusal(refusal)
      } else {
        closeDialog()
        handleMutationError(err)
      }
    } finally {
      setSaving(false)
    }
  }

  const handleArchive = async () => {
    if (!configId) return
    if (!etag) {
      setError('ETag mangler — genindlaes konfigurationen.')
      return
    }
    closeDialog()
    startRequest()
    setError(null)
    setStaleConflict(null)
    try {
      await archiveConfig(configId, etag)
      navigate('/global/overenskomster')
    } catch (err) {
      handleMutationError(err)
    } finally {
      setSaving(false)
    }
  }

  const handleClone = async () => {
    if (!configId) return
    startRequest()
    setError(null)
    try {
      const result = await cloneConfig(configId)
      navigate(`/global/overenskomster/${result.configId}`)
    } catch (err) {
      handleMutationError(err)
    } finally {
      setSaving(false)
    }
  }

  if (loading) {
    return <div className={styles.page}><div className={styles.spinner}><Spinner size="lg" /></div></div>
  }

  if (!isNew && !config && error) {
    return (
      <div className={styles.page}>
        <div className={styles.alert}>{error}</div>
        <button className={styles.secondaryBtn} onClick={() => navigate('/global/overenskomster')}>Tilbage</button>
      </div>
    )
  }

  const status = config?.status ?? 'DRAFT'

  return (
    <div className={styles.page}>
      <div className={styles.header}>
        <div className={styles.headerLeft}>
          <h1 className={styles.title}>
            {isNew ? 'Ny overenskomst' : `${config?.agreementCode} / ${config?.okVersion}`}
          </h1>
          {!isNew && (
            <span className={statusBadgeClass(status)}>
              {STATUS_LABELS[status] ?? status}
            </span>
          )}
        </div>
        <div className={styles.headerActions}>
          {(isNew || status === 'DRAFT') && (
            <button className={styles.primaryBtn} onClick={handleSave} disabled={saving || hasEmptied}>
              {saving ? 'Gemmer...' : 'Gem'}
            </button>
          )}
          {!isNew && status === 'DRAFT' && (
            <>
              <button
                className={styles.secondaryBtn}
                onClick={() => {
                  if (unsaved) { setSuccess(null); setError(publishRefusal); return }
                  changed(); setPublishDate(null); setDateRefusal(null); setFloor(null); setConfirmDialog('publish')
                }}
                disabled={saving}
              >
                Publicer
              </button>
              <button className={styles.dangerBtn} onClick={() => { changed(); setConfirmDialog('archive') }} disabled={saving}>
                Arkiver
              </button>
            </>
          )}
          {!isNew && (status === 'ACTIVE' || status === 'ARCHIVED') && (
            <button className={styles.secondaryBtn} onClick={() => ask(handleClone)} disabled={saving}>
              Klon som kladde
            </button>
          )}
          <button className={styles.secondaryBtn} onClick={() => ask(() => navigate('/global/overenskomster'))}>
            Tilbage
          </button>
        </div>
      </div>

      {staleConflict && (
        <div className={styles.alert} role="alert" data-testid="stale-conflict-banner">
          Din redigering var baseret paa en foraeldet tilstand. Konfigurationen er blevet opdateret siden.
          {staleConflict.expected !== undefined && staleConflict.actual !== undefined && (
            <> {' '}(Forventet version {staleConflict.expected}, aktuel version {staleConflict.actual}.)</>
          )}
          {' '}
          <button type="button" className={styles.secondaryBtn} onClick={handleStaleRefresh}>
            Genindlaes og kassér aendringer
          </button>
        </div>
      )}
      {error && <div className={styles.alert} role="alert">{error}</div>}
      <div role="status" className={hasEmptied ? styles.alert : undefined}>
        {hasEmptied && 'Gem er spærret: udfyld de tomme talfelter.'}
      </div>
      {success && <div className={styles.success}>{success}</div>}

      {/* Grundlaeggende */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Grundlaeggende</legend>
        <div className={styles.fieldGrid}>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-agreementCode">Overenskomstkode</label>
            <input id="ac-agreementCode" className={styles.input} type="text" value={form.agreementCode} onChange={handleTextChange('agreementCode')} readOnly={!isNew} placeholder="f.eks. AC" />
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-okVersion">OK-version</label>
            <input id="ac-okVersion" className={styles.input} type="text" value={form.okVersion} onChange={handleTextChange('okVersion')} readOnly={!isNew} placeholder="f.eks. OK24" />
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-normModel">Normmodel</label>
            <select id="ac-normModel" className={styles.select} value={form.normModel} onChange={handleTextChange('normModel')} disabled={isReadOnly}>
              {NORM_MODELS.map((m) => (
                <option key={m.value} value={m.value}>{m.label}</option>
              ))}
            </select>
          </div>
          <div className={`${styles.formField} ${styles.fieldGridFull}`}>
            <label className={styles.formLabel} htmlFor="ac-description">Beskrivelse</label>
            <textarea id="ac-description" className={styles.textarea} value={form.description ?? ''} onChange={handleTextChange('description')} readOnly={isReadOnly} placeholder="Valgfri beskrivelse" />
          </div>
        </div>
      </fieldset>

      {/* Normtid */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Normtid</legend>
        <div className={styles.fieldGrid}>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-weeklyNormHours">Ugentlige normtimer</label>
            {numberInput('weeklyNormHours', '0.01')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-annualNormHours">Arlige normtimer</label>
            {numberInput('annualNormHours', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Overarbejde */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Overarbejde</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="hasOvertime" checked={form.hasOvertime} onChange={handleCheckboxChange('hasOvertime')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="hasOvertime">Overarbejde aktiveret</label>
          </div>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="hasMerarbejde" checked={form.hasMerarbejde} onChange={handleCheckboxChange('hasMerarbejde')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="hasMerarbejde">Merarbejde aktiveret</label>
          </div>
        </div>
      </fieldset>

      {/* Aftentillaeg */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Aftentillaeg</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="eveningSupplementEnabled" checked={form.eveningSupplementEnabled} onChange={handleCheckboxChange('eveningSupplementEnabled')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="eveningSupplementEnabled">Aftentillaeg aktiveret</label>
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-eveningStart">Start (time)</label>
            {numberInput('eveningStart', '1')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-eveningEnd">Slut (time)</label>
            {numberInput('eveningEnd', '1')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-eveningRate">Sats</label>
            {numberInput('eveningRate', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Nattillaeg */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Nattillaeg</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="nightSupplementEnabled" checked={form.nightSupplementEnabled} onChange={handleCheckboxChange('nightSupplementEnabled')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="nightSupplementEnabled">Nattillaeg aktiveret</label>
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-nightStart">Start (time)</label>
            {numberInput('nightStart', '1')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-nightEnd">Slut (time)</label>
            {numberInput('nightEnd', '1')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-nightRate">Sats</label>
            {numberInput('nightRate', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Weekendtillaeg */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Weekendtillaeg</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="weekendSupplementEnabled" checked={form.weekendSupplementEnabled} onChange={handleCheckboxChange('weekendSupplementEnabled')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="weekendSupplementEnabled">Weekendtillaeg aktiveret</label>
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-weekendSaturdayRate">Lordagssats</label>
            {numberInput('weekendSaturdayRate', '0.01')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-weekendSundayRate">Sondagssats</label>
            {numberInput('weekendSundayRate', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Helligdagstillaeg */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Helligdagstillaeg</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="holidaySupplementEnabled" checked={form.holidaySupplementEnabled} onChange={handleCheckboxChange('holidaySupplementEnabled')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="holidaySupplementEnabled">Helligdagstillaeg aktiveret</label>
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-holidayRate">Sats</label>
            {numberInput('holidayRate', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Radighedsvagt */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Radighedsvagt</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="onCallDutyEnabled" checked={form.onCallDutyEnabled} onChange={handleCheckboxChange('onCallDutyEnabled')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="onCallDutyEnabled">Radighedsvagt aktiveret</label>
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-onCallDutyRate">Sats</label>
            {numberInput('onCallDutyRate', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Tilkald */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Tilkald</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="callInWorkEnabled" checked={form.callInWorkEnabled} onChange={handleCheckboxChange('callInWorkEnabled')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="callInWorkEnabled">Tilkald aktiveret</label>
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-callInMinimumHours">Minimumstimer</label>
            {numberInput('callInMinimumHours', '0.01')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-callInRate">Sats</label>
            {numberInput('callInRate', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Rejsetid */}
      <fieldset className={styles.fieldset} disabled={saving}>
        <legend>Rejsetid</legend>
        <div className={styles.fieldGrid}>
          <div className={`${styles.checkboxField} ${styles.fieldGridFull}`}>
            <input className={styles.checkbox} type="checkbox" id="travelTimeEnabled" checked={form.travelTimeEnabled} onChange={handleCheckboxChange('travelTimeEnabled')} disabled={isReadOnly} />
            <label className={styles.checkboxLabel} htmlFor="travelTimeEnabled">Rejsetid aktiveret</label>
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-workingTravelRate">Arbejdsrejse-sats</label>
            {numberInput('workingTravelRate', '0.01')}
          </div>
          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="ac-nonWorkingTravelRate">Ikke-arbejdsrejse-sats</label>
            {numberInput('nonWorkingTravelRate', '0.01')}
          </div>
        </div>
      </fieldset>

      {/* Metadata */}
      {!isNew && config && (
        <div className={styles.metadataSection}>
          <h3 className={styles.metadataTitle}>Metadata</h3>
          <div className={styles.metadataGrid}>
            <span className={styles.metadataLabel}>Oprettet af</span>
            <span className={styles.metadataValue}>{config.createdBy}</span>
            <span className={styles.metadataLabel}>Oprettet</span>
            <span className={styles.metadataValue}>{formatDateTime(config.createdAt)}</span>
            <span className={styles.metadataLabel}>Opdateret</span>
            <span className={styles.metadataValue}>{formatDateTime(config.updatedAt)}</span>
            <span className={styles.metadataLabel}>Publiceret</span>
            <span className={styles.metadataValue}>{formatDateTime(config.publishedAt)}</span>
            {config.appliesFrom && (
              <>
                <span className={styles.metadataLabel}>Gælder fra</span>
                <span className={styles.metadataValue}>{formatEffectiveDateLong(config.appliesFrom)}</span>
              </>
            )}
            <span className={styles.metadataLabel}>Klonet fra</span>
            <span className={styles.metadataValue}>{config.clonedFromId ?? '\u2014'}</span>
          </div>
        </div>
      )}

      {/* Berettigelser (TASK-1B-3) */}
      {!isNew && configId && (
        <EntitlementSection
          configId={configId}
          entitlements={entitlements}
          readOnly={entitlementsReadOnly}
          onRefresh={refreshEntitlements}
          onDirtyChange={setQuotaDirty}
        />
      )}

      <Dialog
        open={pending !== null}
        onOpenChange={(open) => { if (!open) setPending(null) }}
        title="Ændringer er ikke gemt"
        description="Hvis du forlader siden nu, går dine ændringer tabt."
      >
        <div className={styles.dialogActions}>
          <Button variant="secondary" onClick={() => setPending(null)} autoFocus>Bliv på siden</Button>
          <Button variant="danger" onClick={() => { setPending(null); pending?.() }}>
            Forlad uden at gemme
          </Button>
        </div>
      </Dialog>

      {/* Confirm dialogs */}
      {confirmDialog && (
        <div className={styles.overlay} onClick={closeDialog}>
          <div
            className={styles.dialog}
            role="dialog"
            aria-labelledby="ac-dialog-title"
            onClick={(e) => e.stopPropagation()}
          >
            <h2 className={styles.dialogTitle} id="ac-dialog-title">
              {confirmDialog === 'publish' ? 'Publicer overenskomst' : 'Arkiver overenskomst'}
            </h2>
            <p className={styles.dialogText}>
              {confirmDialog === 'publish'
                ? 'Er du sikker pa, at du vil publicere denne konfiguration? Den kan ikke redigeres efter publicering.'
                : 'Er du sikker pa, at du vil arkivere denne konfiguration?'}
              {confirmDialog === 'archive' && unsaved && ' Dine ændringer, der ikke er gemt, går tabt.'}
            </p>
            {confirmDialog === 'publish' && (
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="ac-publish-date">Gælder fra</label>
                <input
                  className={styles.input}
                  id="ac-publish-date"
                  type="date"
                  ref={publishDateInput}
                  value={effectivePublishDate}
                  max={today}
                  min={publishBound ?? undefined}
                  disabled={saving}
                  onChange={(e) => { changed(); setPublishDate(e.target.value); setDateRefusal(null) }}
                  aria-describedby={newestVersion.status === 'loaded' ? 'ac-publish-date-help' : undefined}
                />
                {newestVersion.status === 'failed' && (
                  <div className={styles.alert} role="alert">
                    Datoen for den seneste publicerede version kunne ikke hentes.
                    <button type="button" className={styles.secondaryBtn} onClick={() => { newestVersion.retry(); publishDateInput.current?.focus() }}>
                      Prøv igen
                    </button>
                  </div>
                )}
                {newestVersion.status === 'loaded' && (
                  <p className={styles.dialogText} id="ac-publish-date-help">
                    {newestVersion.date
                      ? `Dagens dato er forvalgt. Datoen kan ikke ligge efter i dag eller før ${formatEffectiveDateLong(newestVersion.date)}, hvor den seneste publicerede version gælder fra.`
                      : 'Dagens dato er forvalgt. Datoen kan ikke ligge efter i dag.'}
                  </p>
                )}
                {shownRefusal && (
                  <div className={styles.alert} role="alert">
                    {shownRefusal.text}
                    {shownRefusal.buttons.map((b) => (
                      <button
                        key={b.date}
                        type="button"
                        className={styles.secondaryBtn}
                        disabled={saving}
                        onClick={() => {
                          changed()
                          setPublishDate(b.date)
                          setDateRefusal(null)
                          publishDateInput.current?.focus()
                        }}
                      >
                        {b.label}
                      </button>
                    ))}
                  </div>
                )}
              </div>
            )}
            <div className={styles.dialogActions}>
              <button className={styles.secondaryBtn} onClick={closeDialog}>
                Annuller
              </button>
              <button
                className={confirmDialog === 'publish' ? styles.primaryBtn : styles.dangerBtn}
                onClick={confirmDialog === 'publish' ? handlePublish : handleArchive}
                disabled={confirmDialog === 'publish' && (saving || publishBlocked)}
              >
                {confirmDialog === 'publish' ? 'Publicer' : 'Arkiver'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

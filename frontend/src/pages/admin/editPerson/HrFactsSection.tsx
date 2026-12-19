// The HR section of the edit-person drawer: the two HR-recorded facts, the overtime regime and
// membership of the flex scheme (TASK-14836's routes). It loads and saves on its own, with its own
// date and button; the drawer's "Gem ændringer" neither sends nor waits for it, and its failures
// never reach the drawer's error area. The server is the authority on the values (the allowed set
// per agreement, read for the form's date) and on the dates; this screen only offers what the server
// serves and shows each refusal in Danish. Payroll reads flex membership (it cuts the month and is frozen
// into each month's record; leaving the scheme settles the flex balance, and the section warns before that
// is saved: OffSchemeWarning); no calculation reads the overtime regime; the
// section's own note says so (HR_FACTS_NOTE). The seeded "since always" row (0001-01-01) is never shown
// and sets no earliest date.
// A change may be dated in the future; the open row may then be scheduled (starts after today) and is
// voided or replaced here (only it, only before it starts). The section checks its own date (a real day,
// not before the open row's start) and sends nothing for a date it knows the server would refuse. A
// replace always sends its date (the server's default, today, would start the row and end its voidability)
// and starts from the scheduled row's own values, read as of its start. Every read and save answer
// belongs to the form generation (employee, date, reload) it was issued for; a late answer for an older one is dropped.
import { useCallback, useEffect, useRef, useState } from 'react'
import { apiFetchWithEtag, type ApiResult, type ApiResponseWithEtag } from '../../../lib/api'
import type { components } from '../../../lib/api-types'
import { formatVersionAsIfMatch, parseVersionFromETag } from '../../../lib/etag'
import { CODE_MESSAGES, UNPLACEABLE_REFUSAL } from '../../../components/config/profileSettingsCopy'
import { Badge } from '../../../components/ui'
import { useBalanceSummary } from '../../../hooks/useBalanceSummary'
import { formatDanishNumber, formatYearMonthWord } from '../../../lib/locale'
import styles from '../EditPersonDrawer.module.css'

type HrFacts = components['schemas']['StatsTid.Backend.Api.Contracts.EmployeeHrFactsResponse']

interface HrFactsSectionProps {
  employeeId: string
  /** The server-confirmed Copenhagen day; null when unresolvable (the drawer already says so). */
  today: string | null
  disabled?: boolean
  /** Id of the drawer's self-lock note: set on the logged-in user's own record, which locks the form. */
  selfLockNoteId?: string
}

const SEEDED_ANCHOR = '0001-01-01'
const OFF_SCHEME_SETTLES =
  'Når en medarbejder tages ud af flexordningen, gøres flexsaldoen op på den sidste dag i ordningen: en positiv saldo bortfalder, og en negativ saldo noteres til HR og trækkes ikke.'
const OFF_SCHEME_PAYROLL =
  'Ligger den sidste dag i ordningen i en måned, der allerede er sendt til løn, kommer den måned og de sendte måneder efter den på HR’s opfølgningsliste, og medarbejderens senere måneder kan først betales, når den tidligst oplistede måned er genberegnet (det gør en GlobalAdmin). Er medarbejderen ude af ordningen fra den 1. i en måned, ligger den sidste dag i ordningen i måneden før: er den måned allerede sendt til løn, gælder det altså også her.'
const OFF_SCHEME_NOT_BLOCKED = 'Du kan stadig gemme ændringen.'
const BALANCE_LOADING = 'Henter seneste flexsaldo …'
const BALANCE_FAILED = 'Flexsaldoen kunne ikke hentes.'
const BALANCE_NONE = 'Der er endnu ingen afregnet måned.'
const BALANCE_NOT_THE_DAY = 'Det er månedens afregnede slutsaldo, ikke saldoen på den dag, ændringen træder i kraft.'
const HR_FACTS_NOTE =
  'Gemmes nu. Ordningen for over- og merarbejde bruges endnu ikke i nogen beregning. Om medarbejderen er omfattet af flexordningen, gemmes i hver måneds lønopgørelse, og et skift midt i en måned deler måneden i to perioder. Når en medarbejder tages ud af flexordningen, gøres flexsaldoen op på den sidste dag i ordningen.'
const DRIFT_ERROR = "The user's organisation changed while this request was being processed; refresh and retry."
const ONLY_OPEN_ERROR = 'Only the open HR facts row can be voided or replaced'
const STARTED_ERROR = 'HR facts row has already started'
const ROW_NOT_FOUND_ERROR = 'HR facts row not found'
const ONLY_OPEN_TEXT = 'Kun den åbne registrering kan annulleres eller erstattes. Oplysningerne er indlæst igen.'
const STARTED_TEXT = 'Registreringen er allerede trådt i kraft og kan ikke annulleres eller erstattes. Oplysningerne er indlæst igen.'
const ROW_GONE_TEXT = 'Registreringen findes ikke længere. Oplysningerne er indlæst igen.'
const VOIDED_TEXT = 'Den planlagte ændring er annulleret.'
const REPLACED_TEXT = 'Den planlagte ændring er erstattet.'
const STARTED_NOTE =
  'Den nuværende registrering er trådt i kraft og kan ikke annulleres eller erstattes. Ændringer gemmes som en ny registrering fra den dato, du vælger.'
const MISSING = 'Mangler – ikke registreret'
const READ_FAILED = 'Oplysningerne kunne ikke hentes. Prøv igen.'
const PICK = 'Vælg en ordning'
const VALUES_UPDATED = 'Værdierne er opdateret til den valgte dato.'
const NOTHING_CHOOSABLE = 'Ingen ordning kan vælges'
const CHOSEN_NOT_CHOOSABLE_HERE =
  'Den valgte ordning kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato. Vælg en anden ordning.'
const REPLACE_UNCHANGED = 'Ret datoen eller en værdi for at gemme erstatningen.'
const RETRY = 'Prøv igen'
// After a full re-read of today's facts replaced entries HR had made (a retry pressed while today's read had failed).
const FORM_RESET = 'Formularen er nulstillet til dagens oplysninger.'
// The status line while a regime must be chosen; the full explanation is the helper text under the select.
const MUST_CHOOSE_LINE = 'Vælg en ordning for den valgte dato.'
const NO_AGREEMENT_TEXT = 'Medarbejderen har ingen overenskomst på den valgte dato, så en ordning kan ikke vælges.'
const NOT_CHOOSABLE_HERE =
  'Den registrerede ordning kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato. Vælg en anden ordning.'
const NO_REGIMES =
  'Der findes ingen ordninger for den overenskomst, medarbejderen har på den valgte dato, så en ordning kan ikke vælges.'

/** Exactly `yyyy-MM-dd`, a real calendar day, year 1 or later. */
function isUsableDate(date: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(date) || date < '0001-01-01') return false
  const d = new Date(`${date}T00:00:00Z`)
  return !Number.isNaN(d.getTime()) && d.toISOString().slice(0, 10) === date
}

type AsOf = { status: 'pending' | 'ready' | 'failed'; agreementCode: string | null; allowed: string[]; regime: string | null; onFlex: boolean | null }

const REGIME_LABELS: Record<string, string> = {
  OVERTIME: 'Overarbejde: ret til overarbejdsbetaling',
  EXEMPT: 'Undtaget fra reglerne om overarbejde',
  CONTRACTUAL: 'Merarbejde: krav på godtgørelse',
  DISCRETIONARY: 'Merarbejde: godtgørelse efter skøn',
  NONE: 'Ingen godtgørelse for merarbejde',
}

function longDate(iso: string): string {
  return new Date(`${iso}T00:00:00Z`).toLocaleDateString('da-DK', {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  })
}

type FlexChoice = '' | 'true' | 'false'
const flexChoiceOf = (v: boolean | null | undefined): FlexChoice => (v == null ? '' : v ? 'true' : 'false')

/**
 * The one rule for what the form holds when its date moves (R-5a-103). `facts` is the read for the new date.
 * - A value HR has not edited since the last load follows the date: it becomes the value in force then
 *   (for a date in a scheduled period, the scheduled row's). In replace mode no value follows: the replacement
 *   keeps its own values (the planned row's, or HR's edits), the date only moves the change.
 * - An edited value stays put.
 * - Never a silent substitution: a regime the new date's agreement does not allow is cleared and HR must
 *   choose one (`regimeNeedsChoice`); the form never picks a regime for HR. The requirement is carried
 *   (`a.regimeNeedsChoice`) through every further date change; only an explicit pick in the select or a reset
 *   (load, reload, leaving replace) ends it, so a cleared regime is never read back as "allowed".
 */
export function formValuesForDate(a: {
  replacing: boolean
  regime: string
  flex: FlexChoice
  regimeEdited: boolean
  flexEdited: boolean
  regimeNeedsChoice: boolean
  facts: Pick<HrFacts, 'overtimeRegime' | 'onFlexScheme' | 'allowedOvertimeRegimes'>
}): { regime: string; flex: FlexChoice; regimeNeedsChoice: boolean } {
  const keepRegime = a.replacing || a.regimeEdited
  const keepFlex = a.replacing || a.flexEdited
  const regime = keepRegime ? a.regime : (a.facts.overtimeRegime ?? '')
  const allowed = regime === '' || a.facts.allowedOvertimeRegimes.includes(regime)
  return {
    regime: allowed ? regime : '',
    flex: keepFlex ? a.flex : flexChoiceOf(a.facts.onFlexScheme),
    regimeNeedsChoice: keepRegime && (!allowed || (a.regimeNeedsChoice && regime === '')),
  }
}

/** A server refusal code as Danish text; never the raw code or a body's English. */
export function hrFactsCodeText(code: string, nearestValid?: string[] | null): string {
  switch (code) {
    case 'UNKNOWN_VALUE':
      return CODE_MESSAGES.UNKNOWN_VALUE
    case 'NOT_ALLOWED_FOR_AGREEMENT':
      return 'Værdien kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato.'
    case 'BEFORE_CURRENT_ROW':
      return nearestValid?.[0] ? `Datoen kan tidligst være ${longDate(nearestValid[0])}.` : UNPLACEABLE_REFUSAL
    case 'BEFORE_SCHEDULED_ROW':
      return nearestValid?.[0]
        ? `Der er en planlagt ændring fra ${longDate(nearestValid[0])}. Annullér eller erstat den først, eller vælg ${longDate(nearestValid[0])} eller en senere dato.`
        : UNPLACEABLE_REFUSAL
    case 'NOT_AFTER_PREVIOUS_ROW':
      return nearestValid?.[0]
        ? `Datoen skal ligge efter den foregående registrering og kan tidligst være ${longDate(nearestValid[0])}.`
        : UNPLACEABLE_REFUSAL
    case 'DATE_OUT_OF_RANGE':
      return 'Datoen ligger uden for det tilladte interval. Vælg en tidligere dato.'
    default:
      return UNPLACEABLE_REFUSAL
  }
}

const CHANGED = 'Oplysningerne er ændret i mellemtiden. De er indlæst igen; kontrollér dem, og gem igen.'
const NO_ACCESS_SAVE = 'Du har ikke adgang til at ændre disse oplysninger.'
const NO_ACCESS_READ = 'Du har ikke adgang til at se disse oplysninger.'

type FieldKey = 'regime' | 'flex' | 'date'
type FieldErrors = Partial<Record<FieldKey, string>>

function fieldKeyOf(field: string): FieldKey | null {
  const f = field.toLowerCase()
  if (f.includes('regime')) return 'regime'
  if (f.includes('flex')) return 'flex'
  if (f.includes('effective')) return 'date'
  return null
}

const OFF_WARNING_ID = 'pd-hrf-offwarning'
// One decimal as the screen shows it, signed for a positive value; a value that rounds to 0 shows as "0",
// never "-0".
const shownBalance = (v: number) => {
  const r = Math.round(v * 10) / 10
  return `${r > 0 ? '+' : ''}${formatDanishNumber(r === 0 ? 0 : r, 1)}`
}

/** Shown while the form would take a person off the flex scheme: the membership that would hold on the
    form's date without this save is "on" and the form says "Nej" (in replace mode, today's facts; S150
    R-5a-156). It informs and blocks nothing. It reads the latest settled closing from the balance summary
    for the current Copenhagen month (W2d-11); mounted only while the warning shows, so no balance is
    fetched otherwise. A failed read is said so and the warning still shows. */
function OffSchemeWarning({ employeeId, today, id }: { employeeId: string; today: string | null; id: string }) {
  // Defensive: with no resolved today the section is disabled and the warning cannot mount as built
  // (L-23 pins that). Were it ever mounted, no read happens (the hook skips an empty id) and the failure
  // line stands.
  const { data, error } = useBalanceSummary(today == null ? '' : employeeId, Number(today?.slice(0, 4) ?? 0), Number(today?.slice(5, 7) ?? 0))
  const month = data ? formatYearMonthWord(data.flexBalanceMonth) : null
  let balance: string
  if (today == null || error) balance = BALANCE_FAILED
  else if (!data) balance = BALANCE_LOADING
  else if (data.flexBalance === null || month === null) balance = BALANCE_NONE
  else
    balance = `Seneste afregnede flexsaldo: ${shownBalance(data.flexBalance)} t pr. ${month}. ${BALANCE_NOT_THE_DAY}`
  return (
    <div className={styles.helperText} role="status" id={id} data-testid="pd-hrf-offwarning">
      <p>{OFF_SCHEME_SETTLES}</p>
      <p data-testid="pd-hrf-offwarning-balance">{balance}</p>
      <p>{OFF_SCHEME_PAYROLL}</p>
      <p>{OFF_SCHEME_NOT_BLOCKED}</p>
    </div>
  )
}

const describedBy = (...ids: (string | undefined | false)[]) => ids.filter(Boolean).join(' ') || undefined

export function HrFactsSection({ employeeId, today, disabled = false, selfLockNoteId }: HrFactsSectionProps) {
  const [current, setCurrent] = useState<HrFacts | null>(null)
  const [etag, setEtag] = useState<string | null>(null)
  const [loadState, setLoadState] = useState<'loading' | 'ready' | 'failed' | 'noAccess'>('loading')
  // What the server serves for the form's date: the agreement, the allowed set and the regime recorded then.
  const [asOf, setAsOf] = useState<AsOf>({ status: 'pending', agreementCode: null, allowed: [], regime: null, onFlex: null })
  const [regime, setRegime] = useState('')
  const [flex, setFlex] = useState<FlexChoice>('')
  const [date, setDate] = useState(today ?? '')
  const [saving, setSaving] = useState(false)
  // Replacing the scheduled row: the form's save then posts to the replace route.
  const [replacing, setReplacing] = useState(false)
  // The scheduled row's own facts (the GET as of its start); null when there is none or the read failed.
  const [planned, setPlanned] = useState<HrFacts | null>(null)
  // The scheduled row exists but its facts could not be read: the panel says so and offers neither action.
  const [plannedFailed, setPlannedFailed] = useState(false)
  // HR's regime was dropped because the chosen date's agreement does not allow it: a choice is required.
  const [regimeNeedsChoice, setRegimeNeedsChoice] = useState(false)
  // Whether the date was edited since the last read: a scheduled row's refusal is shown only after an edit.
  const [dateTouched, setDateTouched] = useState(false)
  const [message, setMessage] = useState<{ text: string; error: boolean } | null>(null)
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({})
  // The form generation: bumped by every date change, reload and employee change. An answer is applied
  // only while the generation it was issued under is still the current one.
  const generation = useRef(0)
  const focusAfterRefusal = useRef(false)
  // Which values HR has edited since the last load, and what the form holds now (read when a date answer lands).
  const edited = useRef({ regime: false, flex: false })
  const held = useRef<{ regime: string; flex: FlexChoice; regimeNeedsChoice: boolean; date: string }>({
    regime: '',
    flex: '',
    regimeNeedsChoice: false,
    date: '',
  })
  held.current = { regime, flex, regimeNeedsChoice, date }
  // The load state and the date read's status as of the latest render: hideReadFailed runs after awaits, when the
  // closure it was created in may be older than a failure that landed meanwhile.
  const live = useRef({ loadState, dateStatus: asOf.status })
  live.current = { loadState, dateStatus: asOf.status }
  // One number per save/replace/void; a change of person bumps it. A stale run clears `saving` only while it is still
  // the latest, so a late answer for one person never unlocks another person's save.
  const saveRun = useRef(0)
  // The saved text of a write that answered OK whose re-read has not yet succeeded: those entries are stored, so the
  // next successful reload shows this text and does not call them a reset.
  const storedText = useRef<string | null>(null)
  // The section is no-access (a 403 from any read): set in the same step as the state, cleared by a successful full
  // reload or a change of person. Read by the date read, whose answer may land after the 403 but before a render.
  const noAccessRef = useRef(false)
  // The person the section last loaded: a change of today for the same person keeps the form mounted.
  const loadedFor = useRef<string | null>(null)
  // One number per retry generation; a change of person bumps it. A retry started for the previous person releases
  // nothing when it answers, so it cannot clobber a retry of the next person.
  const retryRun = useRef(0)
  // Bumped only by a reload and an employee change: the planned-only retry's answer is dropped when either happened
  // (a date change does not drop it: that read concerns the scheduled row, not the form's date).
  const loadGeneration = useRef(0)
  // Whether the last reload left the scheduled row's facts unread (read after a retry to decide on focus).
  const plannedFailedRef = useRef(false)

  const readFacts = useCallback(
    (asOf: string): Promise<ApiResult<ApiResponseWithEtag<HrFacts>>> =>
      apiFetchWithEtag('/api/admin/employees/{employeeId}/hr-facts', {
        method: 'GET',
        params: { path: { employeeId } },
        query: { asOf },
      }),
    [employeeId],
  )

  // Reads today's facts, which also carry the version the next save must name, and resets the form to them.
  // When the open row is scheduled it also reads the facts as of its start (the planned values); that read is
  // accepted only if it names the same open row and version as the first, else both are read again once.
  // announce: 'reset' says so when the success replaced entries HR holds at that moment (judged here, after the read, on
  // the live edit state); 'changed' says the facts changed in the meantime (the planned read named another row or version).
  const reload = useCallback(
    async (announce?: 'reset' | 'changed'): Promise<'ok' | 'failed' | 'forbidden' | 'stale'> => {
      if (today == null) return 'failed'
      const issuedFor = ++generation.current
      ++loadGeneration.current
      // A reload ends replace mode: after a refusal the screen may no longer have a row to replace.
      setReplacing(false)
      let facts: HrFacts | null = null
      let etagValue: string | null = null
      let plannedFacts: HrFacts | null = null
      let failedPlanned = false
      for (let attempt = 0; ; attempt++) {
        const result = await readFacts(today)
        if (issuedFor !== generation.current) return 'stale'
        if (!result.ok) {
          setAsOf((x) => ({ ...x, status: 'failed', onFlex: null }))
          noAccessRef.current = result.status === 403
          setLoadState(result.status === 403 ? 'noAccess' : 'failed')
          return result.status === 403 ? 'forbidden' : 'failed'
        }
        facts = result.data.data
        etagValue = result.data.etag
        const liveFrom = facts.liveEffectiveFrom
        if (!(facts.liveFactsId && liveFrom && liveFrom !== SEEDED_ANCHOR && liveFrom > today)) break
        const p = await readFacts(liveFrom)
        if (issuedFor !== generation.current) return 'stale'
        if (!p.ok && p.status === 403) {
          // The access check does not depend on the date: the planned row's 403 is the section-wide no-access state.
          setMessage(null)
          noAccessRef.current = true
          setLoadState('noAccess')
          return 'forbidden'
        }
        const same =
          p.ok && p.data.data.liveFactsId === facts.liveFactsId && p.data.data.liveVersion === facts.liveVersion
        if (same && p.ok) {
          plannedFacts = p.data.data
          break
        }
        if (!p.ok || attempt >= 1) {
          failedPlanned = true
          break
        }
      }
      if (facts == null) return 'failed'
      setPlanned(plannedFacts)
      setPlannedFailed(failedPlanned)
      plannedFailedRef.current = failedPlanned
      setDateTouched(false)
      const stored = storedText.current
      storedText.current = null
      const hadEntries = stored == null && (edited.current.regime || edited.current.flex || held.current.date !== today)
      edited.current = { regime: false, flex: false }
      setRegimeNeedsChoice(false)
      setCurrent(facts)
      setEtag(etagValue)
      setAsOf({
        status: 'ready',
        agreementCode: facts.agreementCode ?? null,
        allowed: facts.allowedOvertimeRegimes,
        regime: facts.overtimeRegime ?? null,
        onFlex: facts.onFlexScheme ?? null,
      })
      setRegime(facts.overtimeRegime ?? '')
      setFlex(flexChoiceOf(facts.onFlexScheme))
      setDate(today)
      noAccessRef.current = false
      setLoadState('ready')
      if (announce === 'changed') setMessage({ text: CHANGED, error: true })
      else if (announce === 'reset' && stored != null) setMessage({ text: stored, error: false })
      else if (announce === 'reset' && hadEntries) setMessage({ text: FORM_RESET, error: false })
      return 'ok'
    },
    [readFacts, today],
  )

  useEffect(() => {
    setLoadState('loading')
    setAsOf({ status: 'pending', agreementCode: null, allowed: [], regime: null, onFlex: null })
    setSaving(false)
    setReplacing(false)
    setMessage(null)
    setFieldErrors({})
    storedText.current = null
    noAccessRef.current = false
    if (loadedFor.current !== employeeId) {
      loadedFor.current = employeeId
      // Nothing of the previous person's facts stays on screen while this person's read loads, fails or is refused,
      // and the previous person's pending retry no longer holds the retry guard.
      setCurrent(null)
      setEtag(null)
      setPlanned(null)
      setPlannedFailed(false)
      plannedFailedRef.current = false
      setRegime('')
      setFlex('')
      setDate(today ?? '')
      setRegimeNeedsChoice(false)
      setDateTouched(false)
      edited.current = { regime: false, flex: false }
      retryRun.current++
      retryRef.current = false
      setRetrying(null)
      setTextHidden(false)
    }
    // shortcut(QUAL-BF-015): a change of `today` alone (midnight, same person) re-reads today's facts and keeps the form
    // mounted, but a successful re-read then replaces HR's unsaved entries without a line, and a failed one hides the
    // chosen regime's option until a retry. Nothing stored is affected. See the quality-finding register.
    void reload()
    return () => {
      generation.current++
      loadGeneration.current++
      saveRun.current++
    }
  }, [reload, employeeId, today])

  // A refused save moves focus to the first invalid field, so a screen reader announces it.
  useEffect(() => {
    if (!focusAfterRefusal.current) return
    focusAfterRefusal.current = false
    const id = fieldErrors.regime ? 'pd-hrf-regime' : fieldErrors.flex ? 'pd-hrf-flex-true' : fieldErrors.date ? 'pd-hrf-date' : null
    if (id) document.getElementById(id)?.focus()
  }, [fieldErrors])

  // Reads what the server serves for the form's date and applies it to the form; HR's edits, the date and
  // replace mode are kept (formValuesForDate). Shared by a date change and the retry of a failed date read.
  const readForDate = async (next: string): Promise<'ok' | 'failed' | 'forbidden' | 'stale'> => {
    const issuedFor = ++generation.current
    // Until the answer for this date arrives, the old options are not this date's.
    setAsOf((a) => ({ ...a, status: 'pending' }))
    if (!isUsableDate(next)) return 'ok'
    const result = await readFacts(next)
    if (issuedFor !== generation.current) return 'stale'
    if (!result.ok) {
      setAsOf((a) => ({ ...a, status: 'failed', onFlex: null }))
      // The server's access check does not depend on the date: a 403 here is the section-wide no-access state.
      if (result.status === 403) {
        setMessage(null)
        noAccessRef.current = true
        setLoadState('noAccess')
      }
      return result.status === 403 ? 'forbidden' : 'failed'
    }
    const facts = result.data.data
    const allowed = facts.allowedOvertimeRegimes
    const recordedThen = facts.overtimeRegime ?? null
    setAsOf({ status: 'ready', agreementCode: facts.agreementCode ?? null, allowed, regime: recordedThen, onFlex: facts.onFlexScheme ?? null })
    const values = formValuesForDate({
      replacing,
      ...held.current,
      regimeEdited: edited.current.regime,
      flexEdited: edited.current.flex,
      facts,
    })
    setRegime(values.regime)
    setFlex(values.flex)
    setRegimeNeedsChoice(values.regimeNeedsChoice)
    // Announce what the date change did to the values (the status region is a live region). Where nothing is
    // choosable the select is disabled with its own text, so that case's text is the line.
    // Once the section is no-access (a 403 from another read landed first) no read result sets a status line;
    // only a successful full reload leaves that state.
    if (noAccessRef.current) {
      // nothing to announce
    } else if (values.regimeNeedsChoice) {
      const text =
        facts.agreementCode == null ? NO_AGREEMENT_TEXT : allowed.length === 0 ? NO_REGIMES : MUST_CHOOSE_LINE
      setMessage({ text, error: true })
    }
    else if (values.regime !== held.current.regime || values.flex !== held.current.flex) {
      setMessage({ text: VALUES_UPDATED, error: false })
    }
    return 'ok'
  }

  const onDateChange = async (next: string) => {
    setDate(next)
    setDateTouched(true)
    setFieldErrors((e) => ({ ...e, date: undefined }))
    setMessage(null)
    await readForDate(next)
  }

  type Failure = { status: number; body?: unknown }

  // A refusal as Danish text on the field or in the message area; never a body's English.
  const showFailure = async (result: Failure) => {
    if (result.status === 400) {
      const fields = (result.body as { fields?: { field: string; code: string; nearestValid?: string[] | null }[] } | undefined)
        ?.fields
      const errors: FieldErrors = {}
      let unplaced = fields == null || fields.length === 0
      for (const f of fields ?? []) {
        const key = fieldKeyOf(f.field)
        if (key == null) unplaced = true
        else errors[key] ??= hrFactsCodeText(f.code, f.nearestValid)
      }
      // A refusal naming a scheduled row means this screen did not know of it: read it so its controls show.
      if (fields?.some((f) => f.code === 'BEFORE_SCHEDULED_ROW')) {
        if ((await reload()) === 'stale') return
      }
      focusAfterRefusal.current = Object.keys(errors).length > 0
      setFieldErrors(errors)
      if (unplaced) setMessage({ text: UNPLACEABLE_REFUSAL, error: true })
      return
    }
    const error = (result.body as { error?: string } | undefined)?.error
    const reloadWith = async (text: string) => {
      const reloaded = await reload()
      if (reloaded === 'stale') return
      setMessage(reloaded === 'ok' ? { text, error: true } : null)
    }
    if (result.status === 412 || (result.status === 409 && (result.body as { currentVersion?: number } | undefined)?.currentVersion != null)) {
      await reloadWith(CHANGED)
    } else if (result.status === 409 && error === DRIFT_ERROR) {
      setMessage({
        text: 'Medarbejderen er flyttet til en anden institution i mellemtiden. Genindlæs siden.',
        error: true,
      })
    } else if (result.status === 409 && error === ONLY_OPEN_ERROR) {
      await reloadWith(ONLY_OPEN_TEXT)
    } else if (result.status === 409 && error === STARTED_ERROR) {
      await reloadWith(STARTED_TEXT)
    } else if (result.status === 403) {
      setMessage({ text: NO_ACCESS_SAVE, error: true })
    } else if (result.status === 404 && error === ROW_NOT_FOUND_ERROR) {
      await reloadWith(ROW_GONE_TEXT)
    } else if (result.status === 404) {
      setMessage({ text: 'Medarbejderen findes ikke længere.', error: true })
    } else {
      setMessage({ text: UNPLACEABLE_REFUSAL, error: true })
    }
  }

  // The save, the replace and the void share one flow: send, then re-read on success (never parse a body).
  const run = async (kind: 'save' | 'replace' | 'void') => {
    const myRun = ++saveRun.current
    const stillLatest = () => myRun === saveRun.current
    setSaving(true)
    setMessage(null)
    setFieldErrors({})
    const issuedFor = generation.current
    const version = current?.liveVersion ?? parseVersionFromETag(etag)
    const factsId = current?.liveFactsId
    const body = { effectiveFrom: date, overtimeRegime: regime || null, onFlexScheme: flex === 'true' }
    let result: ApiResult<unknown>
    if (kind === 'save') {
      result =
        version == null
          ? await apiFetchWithEtag('/api/admin/employees/{employeeId}/hr-facts', {
              method: 'PUT',
              params: { path: { employeeId } },
              ifNoneMatch: '*',
              body,
            })
          : await apiFetchWithEtag('/api/admin/employees/{employeeId}/hr-facts', {
              method: 'PUT',
              params: { path: { employeeId } },
              ifMatch: formatVersionAsIfMatch(version),
              body,
            })
    } else if (version == null || factsId == null) {
      // No open row to act on: the screen is out of date.
      result = { ok: false, error: '', status: 412 }
    } else if (kind === 'replace') {
      result = await apiFetchWithEtag('/api/admin/employees/{employeeId}/hr-facts/{factsId}/replace', {
        method: 'POST',
        params: { path: { employeeId, factsId } },
        ifMatch: formatVersionAsIfMatch(version),
        body,
      })
    } else {
      result = await apiFetchWithEtag('/api/admin/employees/{employeeId}/hr-facts/{factsId}/void', {
        method: 'POST',
        params: { path: { employeeId, factsId } },
        ifMatch: formatVersionAsIfMatch(version),
      })
    }
    if (issuedFor !== generation.current) {
      if (stillLatest()) setSaving(false)
      return
    }
    if (result.ok) {
      // A stale re-read belongs to an older form generation and touches nothing; a failed one leaves the
      // read-failed text (readFailed) and no message, and the entries stay stored (storedText).
      const text = kind === 'void' ? VOIDED_TEXT : kind === 'replace' ? REPLACED_TEXT : 'Oplysningerne om overarbejde og flex er gemt.'
      storedText.current = text
      const reloaded = await reload()
      if (reloaded === 'stale') {
        if (stillLatest()) setSaving(false)
        return
      }
      setMessage(reloaded === 'ok' ? { text, error: false } : null)
      // The void removes the panel that held focus: move it to the section heading.
      if (kind === 'void' && reloaded === 'ok') document.getElementById('pd-hrf-heading')?.focus()
    } else {
      await showFailure(result)
    }
    if (stillLatest()) setSaving(false)
  }

  // Replace starts from the scheduled row's own values, so a date-only replace keeps what was planned.
  const startReplace = () => {
    if (current?.liveEffectiveFrom == null || planned == null) return
    generation.current++
    setReplacing(true)
    setMessage(null)
    setFieldErrors({})
    setDate(current.liveEffectiveFrom)
    setAsOf({
      status: 'ready',
      agreementCode: planned.agreementCode ?? null,
      allowed: planned.allowedOvertimeRegimes,
      regime: planned.overtimeRegime ?? null,
      onFlex: planned.onFlexScheme ?? null,
    })
    setRegime(planned.overtimeRegime ?? '')
    setFlex(flexChoiceOf(planned.onFlexScheme))
    setRegimeNeedsChoice(false)
  }
  // One retry read at a time across both retry buttons (a second reload would invalidate the first); retryRef
  // ignores a press while one runs. The running button is aria-disabled, not disabled: a disabled control loses
  // focus in browsers, and a repeated failure must leave focus on the button.
  const [retrying, setRetrying] = useState<'status' | 'planned' | null>(null)
  const retryRef = useRef(false)
  // A retry has taken the failure text out of the live region: the status retry stays mounted until the read ends.
  const [textHidden, setTextHidden] = useState(false)
  const guarded = async (kind: 'status' | 'planned', run: () => Promise<void>) => {
    if (retryRef.current) return
    retryRef.current = true
    const myRetry = retryRun.current
    setRetrying(kind)
    try {
      // Only the reset line is stale at the start; a line that still holds is cleared where the form is replaced.
      setMessage((m) => (m?.text === FORM_RESET ? null : m))
      await run()
    } finally {
      if (myRetry === retryRun.current) {
        retryRef.current = false
        setTextHidden(false)
        setRetrying(null)
      }
    }
  }
  // Takes a shown read-failed text (today's read, or only the form date's) out of the live region while a retry's
  // read runs, so a repeated failure is announced; a failure still true when the read returns is shown again by it.
  const hideReadFailed = () => {
    if (live.current.loadState === 'failed') {
      setLoadState('loading')
    } else if (live.current.dateStatus !== 'failed') {
      return
    }
    setTextHidden(true)
    setAsOf((a) => ({ ...a, status: 'pending' }))
  }
  // After a successful retry focus moves to the section heading, where the button no longer is - but only if focus
  // is still on that button or on no control (the body, or the drawer's dialog frame): never from a field HR has
  // moved to meanwhile.
  const focusHeadingFrom = (buttonId: string) => {
    const a = document.activeElement
    if (a == null || a === document.body || a.id === buttonId || a.getAttribute('role') === 'dialog')
      document.getElementById('pd-hrf-heading')?.focus()
  }
  // Re-reads only the scheduled row's facts (as of its start) against the open row today's read named, so HR's entries,
  // the date, replace mode and the must-choose state are untouched.
  const readPlannedOnly = async (row: HrFacts, from: string): Promise<'ok' | 'failed' | 'forbidden' | 'stale' | 'changed'> => {
    const issuedFor = loadGeneration.current
    const p = await readFacts(from)
    if (issuedFor !== loadGeneration.current) return 'stale'
    if (!p.ok) {
      // The server's access check does not depend on the date: a 403 is the section-wide no-access state.
      if (p.status === 403) {
        setMessage(null)
        noAccessRef.current = true
        setLoadState('noAccess')
      }
      return p.status === 403 ? 'forbidden' : 'failed'
    }
    // Another row or version than today's read named: today's facts on screen are out of date.
    if (p.data.data.liveFactsId !== row.liveFactsId || p.data.data.liveVersion !== row.liveVersion) return 'changed'
    setPlanned(p.data.data)
    setPlannedFailed(false)
    plannedFailedRef.current = false
    return 'ok'
  }
  // Available while the planned read has failed, except beside a no-access line (the server would refuse again).
  // When today's read succeeded it re-reads only the planned row (readPlannedOnly). A full reload, which resets the
  // form and says so when HR holds entries, runs only when today's read failed (the form is disabled) or the
  // planned read shows today's facts are out of date. Starting a retry clears the previous retry's message (guarded).
  const retryPlanned = () =>
    guarded('planned', async () => {
      const from = current?.liveEffectiveFrom
      let reloaded: 'ok' | 'failed' | 'forbidden' | 'stale' | 'changed' | null = null
      if (loadState === 'ready' && current != null && current.liveFactsId && from) {
        reloaded = await readPlannedOnly(current, from)
      }
      const changedRow = reloaded === 'changed'
      if (reloaded == null || reloaded === 'changed') {
        // The form is replaced: no earlier line describes it any more.
        setMessage(null)
        hideReadFailed()
        reloaded = await reload(changedRow ? 'changed' : 'reset')
      }
      if (reloaded === 'ok' && !plannedFailedRef.current) focusHeadingFrom('pd-hrf-scheduled-retry-btn')
      // A 403 removes the button (no retry for it): focus goes to the heading, as for the status retry.
      if (reloaded === 'forbidden') focusHeadingFrom('pd-hrf-scheduled-retry-btn')
    })
  const cancelReplace = () => {
    setReplacing(false)
    setFieldErrors({})
    // The reload restores today's values: a must-choose or no-agreement line for the replacement's date ends here.
    setMessage(null)
    void reload()
  }
  // The status retry repeats the read that failed: today's read (reload) or, when today's read succeeded, only the
  // form date's read, which keeps HR's entries, the date and replace mode (and never touches the planned read).
  const retryRead = () =>
    guarded('status', async () => {
      let result: 'ok' | 'failed' | 'forbidden' | 'stale'
      if (loadState === 'failed') {
        setMessage(null)
        hideReadFailed()
        result = await reload('reset')
      } else {
        result = await readForDate(date)
      }
      // A 403 also removes the button (no retry for it): focus goes to the heading like after a success.
      if (result === 'ok' || result === 'forbidden') focusHeadingFrom('pd-hrf-retry')
    })

  const locked = !!selfLockNoteId
  const inputsOff = disabled || locked || saving || loadState !== 'ready'
  const recorded = current?.overtimeRegime ?? null
  const seeded = current?.liveEffectiveFrom == null || current.liveEffectiveFrom === SEEDED_ANCHOR
  const min = seeded ? undefined : (current?.liveEffectiveFrom ?? undefined)
  // The open row is scheduled when it starts after today; only then can it be voided or replaced.
  const scheduledId = !seeded && today != null && current?.liveFactsId && min != null && min > today ? current.liveFactsId : null
  const startedRow = !seeded && min != null && today != null && scheduledId == null
  const optionsReady = asOf.status === 'ready'
  // The form takes the person off the scheme: the membership that would hold on the form's date without this save
  // (a replace compares with today's facts; otherwise with the read for the date, which sees a scheduled change) is
  // "on" and the form says "Nej".
  const offSchemeChange = flex === 'false' && (replacing ? current?.onFlexScheme === true : asOf.onFlex === true)
  const noAgreement = optionsReady && asOf.agreementCode == null
  const noRegimes = optionsReady && asOf.agreementCode != null && asOf.allowed.length === 0
  // "Mangler" is offered only where nothing is recorded at the form's date AND none today: the server
  // reads a value its agreement does not allow on a date as null, and clearing today's valid record from
  // such a date must stay refused.
  const offerEmpty = asOf.regime == null && recorded == null && !regimeNeedsChoice
  const needsPlaceholder = !offerEmpty && regime === ''
  const canPick = optionsReady && !noAgreement && !noRegimes
  const rawDateError: string | null =
    date === '' || !isUsableDate(date) || today == null || replacing
      ? null
      : min != null && date < min
        ? hrFactsCodeText(scheduledId ? 'BEFORE_SCHEDULED_ROW' : 'BEFORE_CURRENT_ROW', [min])
        : null
  const dateOk = isUsableDate(date) && rawDateError == null
  // A scheduled row's refusal is not shown (red on load) until the date is edited; Save stays disabled.
  const dateErrorText = fieldErrors.date ?? (scheduledId && !dateTouched ? null : rawDateError)
  // An untouched replace is a server no-op that would report success: it needs a changed date or value.
  const replaceChanged =
    !replacing ||
    planned == null ||
    date !== current?.liveEffectiveFrom ||
    regime !== (planned.overtimeRegime ?? '') ||
    flex !== flexChoiceOf(planned.onFlexScheme)
  const canSave = !inputsOff && optionsReady && flex !== '' && dateOk && (regime !== '' || offerEmpty) && replaceChanged && retrying == null
  // A no-access (403) read is not offered a retry (the server would refuse again) and says so instead.
  const readFailed = loadState !== 'noAccess' && (loadState === 'failed' || asOf.status === 'failed')

  return (
    <section className={styles.section} aria-labelledby="pd-hrf-heading">
      <h3 id="pd-hrf-heading" className={styles.sectionLabel} tabIndex={-1}>
        Overarbejde, merarbejde og flex
      </h3>
      <div className={styles.helperText} id="pd-hrf-note">
        {HR_FACTS_NOTE}
      </div>

      <div role="status" data-testid="pd-hrf-status">
        {readFailed && READ_FAILED}
        {loadState === 'noAccess' && NO_ACCESS_READ}
        {message && (
          <div className={message.error ? styles.sectionError : undefined} data-testid="pd-hrf-message">
            {message.text}
          </div>
        )}
      </div>
      {/* Outside the live region, so a screen reader does not announce the button's name as a status. */}
      {(readFailed || retrying === 'status' || textHidden) && today != null && (
        <button type="button" id="pd-hrf-retry" className={styles.cancelBtn} onClick={() => void retryRead()} disabled={disabled || locked || saving} aria-disabled={retrying ? true : undefined} data-testid="pd-hrf-retry">
          {RETRY}
        </button>
      )}

      {(current || today == null) && (
        <>
          {current && (
          <div className={styles.formField} data-testid="pd-hrf-current">
            <div className={styles.staticValue}>
              {recorded ? (
                <>
                  <span data-testid="pd-hrf-current-regime">{REGIME_LABELS[recorded] ?? recorded}</span>
                  {current.effectiveFrom && current.effectiveFrom !== SEEDED_ANCHOR && (
                    <> · fra {longDate(current.effectiveFrom)}</>
                  )}
                </>
              ) : (
                <span data-testid="pd-hrf-current-regime">
                  <Badge variant="warning">{MISSING}</Badge>
                </span>
              )}
            </div>
            <div className={styles.staticValue} data-testid="pd-hrf-current-flex">
              Omfattet af flexordningen:{' '}
              {current.onFlexScheme == null ? 'Ikke registreret' : current.onFlexScheme ? 'Ja' : 'Nej'}
            </div>
          </div>
          )}

          {scheduledId && min && (
            <div className={styles.formField} data-testid="pd-hrf-scheduled">
              <div className={styles.staticValue} data-testid="pd-hrf-scheduled-values">
                <div>Planlagt ændring fra {longDate(min)}</div>
                {planned && (
                  <div>
                    Omfattet af flexordningen: {planned.onFlexScheme == null ? 'Ikke registreret' : planned.onFlexScheme ? 'Ja' : 'Nej'}
                    {' · '}
                    {planned.overtimeRegime ? (REGIME_LABELS[planned.overtimeRegime] ?? planned.overtimeRegime) : MISSING}
                  </div>
                )}
                {plannedFailed && loadState !== 'noAccess' && (
                  <div data-testid="pd-hrf-scheduled-failed">
                    {/* The text leaves the live region while the planned retry runs and returns with a failure, so a
                        repeated failure is announced once. With today's read failed the status line says it. */}
                    <span role="status">{loadState === 'ready' && retrying !== 'planned' && READ_FAILED}</span>{' '}
                    <button type="button" id="pd-hrf-scheduled-retry-btn" className={styles.cancelBtn} onClick={() => void retryPlanned()} disabled={disabled || locked || saving} aria-disabled={retrying ? true : undefined} data-testid="pd-hrf-scheduled-retry">
                      {RETRY}
                    </button>
                  </div>
                )}
              </div>
              {replacing ? (
                <button type="button" className={styles.cancelBtn} onClick={cancelReplace} disabled={inputsOff} data-testid="pd-hrf-replace-cancel">
                  Fortryd erstatning
                </button>
              ) : (
                <>
                  <button type="button" className={styles.cancelBtn} onClick={startReplace} disabled={inputsOff || planned == null} data-testid="pd-hrf-replace">
                    Erstat planlagt ændring
                  </button>{' '}
                  <button type="button" className={styles.cancelBtn} onClick={() => void run('void')} disabled={inputsOff || planned == null} data-testid="pd-hrf-void">
                    Annullér planlagt ændring
                  </button>
                </>
              )}
            </div>
          )}
          {startedRow && (
            <div className={styles.helperText} data-testid="pd-hrf-started-note">
              {STARTED_NOTE}
            </div>
          )}

          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="pd-hrf-regime">
              Ordning for over- og merarbejde
            </label>
            <select
              className={styles.select}
              id="pd-hrf-regime"
              value={regime}
              onChange={(e) => {
                edited.current.regime = true
                setRegimeNeedsChoice(false)
                // A valid pick ends the must-choose line (it would stay red next to an enabled Save).
                setMessage((m) => (m?.text === MUST_CHOOSE_LINE || m?.text === FORM_RESET ? null : m))
                setRegime(e.target.value)
                setFieldErrors((f) => ({ ...f, regime: undefined }))
              }}
              disabled={inputsOff || !optionsReady || noAgreement || noRegimes}
              aria-invalid={fieldErrors.regime ? true : undefined}
              aria-describedby={describedBy(
                fieldErrors.regime && 'pd-hrf-regime-error',
                needsPlaceholder && canPick && 'pd-hrf-regime-help',
                noAgreement && 'pd-hrf-no-agreement',
                noRegimes && 'pd-hrf-no-regimes',
                selfLockNoteId,
              )}
              data-testid="pd-hrf-regime"
            >
              {offerEmpty && <option value="">{MISSING}</option>}
              {needsPlaceholder && (
                <option value="" disabled>
                  {canPick ? PICK : NOTHING_CHOOSABLE}
                </option>
              )}
              {!noAgreement &&
                asOf.allowed.map((code) => (
                  <option key={code} value={code}>
                    {REGIME_LABELS[code] ?? code}
                  </option>
                ))}
            </select>
            {fieldErrors.regime && (
              <div id="pd-hrf-regime-error" className={styles.sectionError}>
                {fieldErrors.regime}
              </div>
            )}
            {needsPlaceholder && canPick && (
              <div className={styles.helperText} id="pd-hrf-regime-help" data-testid="pd-hrf-regime-help">
                {regimeNeedsChoice ? CHOSEN_NOT_CHOOSABLE_HERE : NOT_CHOOSABLE_HERE}
              </div>
            )}
            {noAgreement && (
              <div className={styles.helperText} id="pd-hrf-no-agreement" data-testid="pd-hrf-no-agreement">
                {NO_AGREEMENT_TEXT}
              </div>
            )}
            {noRegimes && (
              <div className={styles.helperText} id="pd-hrf-no-regimes" data-testid="pd-hrf-no-regimes">
                {NO_REGIMES}
              </div>
            )}
          </div>

          <fieldset className={styles.formField} style={{ border: 0, padding: 0, margin: 0 }}>
            <legend className={styles.formLabel}>Omfattet af flexordningen</legend>
            {(['true', 'false'] as const).map((v) => (
              <label key={v} className={styles.checkboxRow} htmlFor={`pd-hrf-flex-${v}`}>
                <input
                  type="radio"
                  id={`pd-hrf-flex-${v}`}
                  name="pd-hrf-flex"
                  checked={flex === v}
                  onChange={() => {
                    edited.current.flex = true
                    setMessage((m) => (m?.text === FORM_RESET ? null : m))
                    setFlex(v)
                    setFieldErrors((f) => ({ ...f, flex: undefined }))
                  }}
                  disabled={inputsOff}
                  aria-invalid={fieldErrors.flex ? true : undefined}
                  aria-describedby={describedBy(fieldErrors.flex && 'pd-hrf-flex-error', v === 'false' && offSchemeChange && OFF_WARNING_ID, selfLockNoteId)}
                  data-testid={`pd-hrf-flex-${v === 'true' ? 'yes' : 'no'}`}
                />
                <span>{v === 'true' ? 'Ja' : 'Nej'}</span>
              </label>
            ))}
            {fieldErrors.flex && (
              <div id="pd-hrf-flex-error" className={styles.sectionError}>
                {fieldErrors.flex}
              </div>
            )}
          </fieldset>
          {offSchemeChange && <OffSchemeWarning employeeId={employeeId} today={today} id={OFF_WARNING_ID} />}

          <div className={styles.formField}>
            <label className={styles.formLabel} htmlFor="pd-hrf-date">
              Gælder fra
            </label>
            <input
              className={styles.input}
              id="pd-hrf-date"
              type="date"
              value={date}
              // Detached from the drawer's <form> (no form owner): a half-typed date is natively invalid
              // and would block "Gem ændringer". The limits are checked in code instead of min/max.
              form="pd-hrf-detached"
              onChange={(e) => void onDateChange(e.target.value)}
              disabled={inputsOff}
              aria-invalid={dateErrorText ? true : undefined}
              aria-describedby={describedBy('pd-hrf-date-help', !!dateErrorText && 'pd-hrf-date-error', selfLockNoteId)}
              data-testid="pd-hrf-date"
            />
            <div className={styles.helperText} id="pd-hrf-date-help">
              {replacing
                ? 'Angiv den dato, den nye registrering gælder fra.'
                : min
                  ? `Dagens dato er forvalgt. Datoen kan ligge frem i tiden, men ikke før ${longDate(min)}, hvor ${scheduledId ? 'den planlagte' : 'den nuværende'} registrering begynder.`
                  : 'Dagens dato er forvalgt. Datoen kan ligge frem i tiden.'}
            </div>
            {dateErrorText && (
              <div id="pd-hrf-date-error" className={styles.sectionError}>
                {dateErrorText}
              </div>
            )}
          </div>

          {replacing && !replaceChanged && (
            <div className={styles.helperText} id="pd-hrf-replace-unchanged" data-testid="pd-hrf-replace-unchanged">
              {REPLACE_UNCHANGED}
            </div>
          )}
          <button
            type="button"
            className={styles.submitBtn}
            onClick={() => void run(replacing ? 'replace' : 'save')}
            disabled={!canSave}
            aria-describedby={describedBy(selfLockNoteId, replacing && !replaceChanged && 'pd-hrf-replace-unchanged')}
            data-testid="pd-hrf-save"
          >
            {saving ? 'Gemmer...' : replacing ? 'Gem erstatning' : 'Gem overarbejde og flex'}
          </button>
        </>
      )}
    </section>
  )
}

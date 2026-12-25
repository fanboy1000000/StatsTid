// TASK-15706 — "Skyldige feriedage": vacation days owed from a finished vacation year, and HR's
// decision on each case. StatsTid moves no days and deducts no pay (ADR-033 D6). The texts are
// REFINEMENT-15706-r3 "Texts on screen".
import { Fragment, useEffect, useRef, useState, type FormEvent } from 'react'
import { Alert, Button, Label, Radio, Table, Textarea } from '../../../components/ui'
import { useAuth } from '../../../contexts/AuthContext'
import { useDecideVacationDebt, type VacationDebtItem, type VacationDebtListResponse } from '../../../hooks/useHrFollowUp'
import { formatDaNumericDate, formatOwedFigure, formatVacationYear } from '../../../lib/locale'
import { isUnknownOutcome, unknownOutcomeText } from '../../../lib/unknownOutcome'
import { ListShell } from './FollowUpLists'
import { daysLabel } from './followUpFormat'
import styles from './FollowUpLists.module.css'

/** The cases that wait for HR: what the tile counts. */
export const isOpenDebtCase = (item: VacationDebtItem) => item.state === 'WAITING' || item.state === 'CHANGED'

/** "1 dag", "3,01 dage". */
function owedDays(days: number): string {
  const figure = formatOwedFigure(days)
  return `${figure} ${figure === '1' ? 'dag' : 'dage'}`
}

/** The status column; empty for a state this page does not know. */
function statusText({ state, daysOwed, decision }: VacationDebtItem): string {
  switch (state) {
    case 'WAITING':
      return 'Venter på afgørelse'
    case 'CHANGED':
      if (!decision) return ''
      // A withdrawn claim was made on no number of days worth comparing with.
      if (decision.outcome === 'WITHDRAWN') {
        return `Kravet blev trukket tilbage. Medarbejderen skylder nu ${owedDays(daysOwed)}.`
      }
      return decision.daysOwed === daysOwed
        ? `Skylder stadig ${owedDays(daysOwed)}, men tallene bag er ændret`
        : `Afgørelsen passer ikke længere: ${owedDays(decision.daysOwed)} dengang, ${formatOwedFigure(daysOwed)} nu.`
    case 'CLAIMED':
      return 'Løn kræves tilbage'
    case 'GIVEN_UP':
      return 'Eftergivet'
    case 'WITHDRAWN':
      return 'Kravet er trukket tilbage'
    default:
      return ''
  }
}

/** What was corrected; an unknown kind shows its date only. */
const CORRECTION_TEXT: Record<string, string> = {
  HIRE_DATE: 'Ansættelsesdatoen blev rettet.',
  DAYS_RECALCULATED: 'De holdte dage blev genberegnet.',
}

const MISSING_TEXT: Record<VacationDebtListResponse['cannotCompute'][number]['missing'], string> = {
  AGREEMENT: 'Der mangler en overenskomst for perioden. HR skal rette oplysningen, før dagene kan beregnes.',
  PROFILE: 'Der mangler stillingsoplysninger for perioden. HR skal rette oplysningen, før dagene kan beregnes.',
  VACATION_RULES: 'Der mangler ferieregler for overenskomsten, som en administrator skal rette.',
  OTHER: 'Dagene kunne ikke beregnes. Kontakt en administrator.',
}

type Cause = 'AGREED_ADVANCE' | 'ERROR_OR_CORRECTION'
type Outcome = 'CLAIMED' | 'GIVEN_UP' | 'WITHDRAWN'

/** What HR has written for the one open case. It lives in the list, so a refused save and the
    reading that follows keep it. */
// shortcut(QUAL-BF-035): leaving the list or opening another case drops the draft, and "Log ud" does not wait for
// this save (lib/pageSaves.ts); upgrade when HR reports a lost reason text or an unseen refusal.
interface Draft {
  key: string
  cause: Cause | ''
  outcome: Outcome | ''
  reason: string
  error: string | null
}

const keyOf = (i: { employeeId: string; entitlementYear: number }) => `${i.employeeId}-${i.entitlementYear}`

/** The sentence for a refused or unanswered save. The 409 bodies are not in the generated types. */
function refusalText(status: number, body: unknown): string {
  const b = (body && typeof body === 'object' ? body : {}) as { code?: unknown; daysOwed?: unknown }
  if (isUnknownOutcome(status)) return unknownOutcomeText(status, 'afgørelsen blev gemt')
  if (status === 412) return 'En anden har ændret sagen. Den er hentet igen. Intet er gemt.'
  if (status === 409 && b.code === 'NUMBERS_CHANGED') {
    const now = typeof b.daysOwed === 'number' ? ` Medarbejderen skylder nu ${owedDays(b.daysOwed)}.` : ''
    return `Tallene er ændret.${now} Se sagen igen. Intet er gemt.`
  }
  if (status === 409 && b.code === 'SETTLEMENT_WAIVED') {
    return 'Kravet er allerede eftergivet i afregningen af fratrædelsen. Intet er gemt.'
  }
  // A 409 without a code: the person has changed organisation.
  if (status === 409 && b.code === undefined) {
    return 'Medarbejderen er flyttet til en anden organisation, mens du gemte. Intet er gemt.'
  }
  return 'Handlingen mislykkedes. Prøv igen.'
}

const REASON_LABEL = 'Begrundelse. Skriv ikke om helbred eller andre private forhold.'

function DecisionForm({
  item, draft, busy, onDraft, onSave, onCancel,
}: {
  item: VacationDebtItem
  draft: Draft
  busy: boolean
  onDraft: (draft: Draft) => void
  onSave: (cause: Cause, outcome: Outcome) => void
  onCancel: () => void
}) {
  const id = `vacation-debt-${draft.key}`
  // With nothing owed any more, a claim can only be withdrawn, and the stored cause is sent again.
  const nothingOwed = item.daysOwed === 0
  const outcomes: [Outcome, string][] = nothingOwed
    ? [['WITHDRAWN', 'Træk kravet tilbage']]
    : [
        ['CLAIMED', 'Kræv løn tilbage for dagene. HR klarer kravet uden for StatsTid'],
        ['GIVEN_UP', 'Eftergiv kravet'],
      ]
  const cause = nothingOwed ? item.decision?.cause ?? '' : draft.cause
  // A choice made before the case was read again may no longer be possible.
  const outcome = outcomes.some(([value]) => value === draft.outcome) ? draft.outcome : ''
  const complete = cause !== '' && outcome !== '' && draft.reason.trim() !== ''

  const submit = (e: FormEvent) => {
    e.preventDefault()
    if (cause !== '' && outcome !== '' && complete) onSave(cause, outcome)
  }

  return (
    <form
      className={styles.rejectBox}
      aria-label={`${item.employeeName}, ${formatVacationYear(item.entitlementYear)}`}
      onSubmit={submit}
    >
      {!nothingOwed && (
        <fieldset className={styles.rejectBox}>
          <legend>Hvorfor skylder medarbejderen dage?</legend>
          {([['AGREED_ADVANCE', 'Ferie på forskud, som var aftalt'], ['ERROR_OR_CORRECTION', 'En fejl eller en senere rettelse']] as const).map(
            ([value, label]) => (
              <Radio
                key={value}
                id={`${id}-${value}`}
                name={`${id}-cause`}
                value={value}
                label={label}
                checked={draft.cause === value}
                describedBy={value === 'ERROR_OR_CORRECTION' && draft.cause === value ? `${id}-help` : undefined}
                onChange={() => onDraft({ ...draft, cause: value })}
              />
            ),
          )}
          {draft.cause === 'ERROR_OR_CORRECTION' && (
            <span id={`${id}-help`} className={styles.reasonHint}>
              Som hovedregel skal medarbejderen kun betale tilbage, hvis vedkommende burde have indset fejlen.
            </span>
          )}
        </fieldset>
      )}
      <fieldset className={styles.rejectBox}>
        <legend>Hvad er besluttet?</legend>
        {outcomes.map(([value, label]) => (
          <Radio
            key={value}
            id={`${id}-${value}`}
            name={`${id}-outcome`}
            value={value}
            label={label}
            checked={outcome === value}
            onChange={() => onDraft({ ...draft, outcome: value })}
          />
        ))}
      </fieldset>
      {/* Always mounted, so the warning is announced when it appears. It warns; it does not stop. */}
      <div role="status">
        {cause === 'AGREED_ADVANCE' && outcome === 'CLAIMED' && (
          <Alert variant="warning" announce={false}>
            Det er tvivlsomt, om I kan kræve betaling for ferie, der var aftalt på forskud. Få det vurderet, før I
            rejser kravet.
          </Alert>
        )}
      </div>
      <Label htmlFor={`${id}-reason`}>{REASON_LABEL}</Label>
      <Textarea
        id={`${id}-reason`}
        rows={3}
        maxLength={1000}
        required
        value={draft.reason}
        disabled={busy}
        onChange={(e) => onDraft({ ...draft, reason: e.target.value })}
      />
      <div className={styles.rowActions}>
        <Button size="sm" type="submit" disabled={busy || !complete}>Gem</Button>
        <Button size="sm" variant="secondary" disabled={busy} onClick={onCancel}>Annuller</Button>
      </div>
    </form>
  )
}

/** `onChanged` reads the cases again: after a save, and after every refused one. */
export function VacationDebtList({
  data, loading, error, onChanged,
}: { data: VacationDebtListResponse | null; loading: boolean; error: string | null; onChanged: () => void }) {
  const { user } = useAuth()
  const decide = useDecideVacationDebt()
  const [draft, setDraft] = useState<Draft | null>(null)
  const [busy, setBusy] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  const errorRef = useRef<HTMLDivElement>(null)
  // The saved case, and the data on screen when it was saved: the focus moves once newer data is in.
  const focusAfterSave = useRef<{ key: string; before: VacationDebtListResponse | null } | null>(null)

  const items = data?.items ?? []
  const cannotCompute = data?.cannotCompute ?? []
  // The open case is no longer on the list (refused save, then read again).
  const lost = draft?.error && data && !items.some((i) => keyOf(i) === draft.key) ? draft : null

  // A refusal takes the focus, and takes it back when reading again moved the row and dropped it.
  const message = draft?.error ?? null
  useEffect(() => {
    if (message) errorRef.current?.focus()
  }, [message])
  useEffect(() => {
    if (message && document.activeElement === document.body) errorRef.current?.focus()
  }, [data, message])

  useEffect(() => {
    const wanted = focusAfterSave.current
    if (!wanted || loading || data === wanted.before) return
    focusAfterSave.current = null
    const target =
      root.current?.querySelector<HTMLElement>(`[data-testid="list-vacation-debts-status-${wanted.key}"]`) ??
      root.current?.querySelector<HTMLElement>('h2')
    if (!target) return
    target.tabIndex = -1
    target.focus()
  }, [data, loading])

  const save = async (item: VacationDebtItem, cause: Cause, outcome: Outcome) => {
    if (!draft) return
    setBusy(true)
    setDraft({ ...draft, error: null })
    // The three numbers are sent back exactly as they were read.
    const result = await decide(item.employeeId, item.entitlementYear, item.decision?.version ?? null, {
      cause,
      outcome,
      reason: draft.reason.trim(),
      earned: item.earned,
      broughtIn: item.broughtIn,
      taken: item.taken,
    })
    setBusy(false)
    if (result.ok) {
      focusAfterSave.current = { key: draft.key, before: data }
      setDraft(null)
    } else {
      const error = refusalText(result.status, result.body)
      // What was chosen or typed while the save was out is kept too.
      setDraft((current) => current && { ...current, error })
    }
    onChanged()
  }

  const errorBox = (text: string) => (
    <div ref={errorRef} tabIndex={-1}>
      <Alert variant="error">{text}</Alert>
    </div>
  )

  return (
    <div ref={root}>
      <ListShell
        testId="list-vacation-debts"
        heading="Skyldige feriedage"
        subheading="Medarbejdere, der har holdt flere feriedage, end de optjente og fik overført i et afsluttet ferieår. StatsTid flytter ikke dagene og trækker ikke i løn."
        actionNote="Afgør sagen hurtigt: Venter I, kan kravet gå tabt. Betales lønnen først tilbage i et senere kalenderår, end den blev udbetalt, skal kravet opgøres før skat."
        // Reading again keeps the rows, and with them an open form.
        loading={loading && data === null}
        error={error}
        isEmpty={items.length === 0 && cannotCompute.length === 0 && !lost}
        emptyText="Ingen skylder feriedage fra et tidligere ferieår."
      >
        {lost && (
          <div className={styles.rejectBox}>
            {errorBox(lost.error!)}
            <Label htmlFor="vacation-debt-lost-reason">{REASON_LABEL}</Label>
            <Textarea id="vacation-debt-lost-reason" rows={3} readOnly value={lost.reason} />
            <Button size="sm" variant="secondary" onClick={() => setDraft(null)}>Annuller</Button>
          </div>
        )}
        {items.length > 0 && (
          <Table headers={['Medarbejder', 'Ferieår', 'Skylder', 'Optjent, overført og holdt', 'Seneste rettelse', 'Ferieåret sluttede', 'Status']}>
            {items.map((item) => {
              const key = keyOf(item)
              const own = item.employeeId === user?.employeeId
              const year = formatVacationYear(item.entitlementYear)
              const status = statusText(item)
              // At 0 the only possible decision is to withdraw a claim.
              const canDecide = !own && status !== '' && (item.daysOwed > 0 || item.decision?.outcome === 'CLAIMED')
              const open = canDecide && draft?.key === key
              const notes = [
                own && 'Din egen sag skal afgøres af en anden i HR.',
                item.hasLeft && 'Medarbejderen er fratrådt og kan ikke se sagen i StatsTid.',
                item.daysMovedOn > 0 &&
                  `Ved opgørelsen blev ${owedDays(item.daysMovedOn)} overført til næste ferieår. Det er ikke med i tallet. Se listen over rettelser.`,
                item.daysPaidOut > 0 &&
                  `Ved opgørelsen blev ${owedDays(item.daysPaidOut)} udbetalt. Det er ikke med i tallet. Se listen over rettelser.`,
              ].filter((note): note is string => typeof note === 'string')
              return (
                <Fragment key={key}>
                  <tr data-testid={`list-vacation-debts-row-${key}`}>
                    <td>{item.employeeName}</td>
                    <td>{year}</td>
                    <td>{owedDays(item.daysOwed)}</td>
                    <td>{[item.earned, item.broughtIn, item.taken].map(formatOwedFigure).join(' / ')}</td>
                    <td>
                      {item.corrections.length === 0
                        ? 'StatsTid kan ikke se, hvad der har ændret tallet.'
                        : item.corrections.map((c, i) => (
                          <div key={i}>
                            {formatDaNumericDate(c.on)}
                            {CORRECTION_TEXT[c.kind] && `: ${CORRECTION_TEXT[c.kind]}`}
                          </div>
                        ))}
                    </td>
                    {/* The vacation year ends on 31 August. */}
                    <td>{`31-08-${item.entitlementYear + 1} (${daysLabel(item.ageDays)} siden)`}</td>
                    <td>
                      <div data-testid={`list-vacation-debts-status-${key}`}>{status}</div>
                      {!own && item.decision?.reason && (
                        <div className={styles.reasonHint}>Begrundelse: {item.decision.reason}</div>
                      )}
                      {canDecide && (
                        <Button
                          size="sm"
                          variant="secondary"
                          aria-expanded={open}
                          aria-label={`${isOpenDebtCase(item) ? 'Afgør' : 'Ret'}, ${item.employeeName}, ${year}`}
                          disabled={busy}
                          onClick={() => setDraft(open ? null : { key, cause: '', outcome: '', reason: '', error: null })}
                        >
                          {isOpenDebtCase(item) ? 'Afgør' : 'Ret'}
                        </Button>
                      )}
                    </td>
                  </tr>
                  {(notes.length > 0 || (draft?.key === key && draft.error !== null) || open) && (
                    <tr>
                      <td colSpan={7}>
                        {notes.map((note) => <div key={note}>{note}</div>)}
                        {draft?.key === key && draft.error && errorBox(draft.error)}
                        {open && (
                          <DecisionForm
                            item={item}
                            draft={draft}
                            busy={busy || loading}
                            onDraft={setDraft}
                            onSave={(cause, outcome) => void save(item, cause, outcome)}
                            onCancel={() => setDraft(null)}
                          />
                        )}
                      </td>
                    </tr>
                  )}
                </Fragment>
              )
            })}
          </Table>
        )}
        {cannotCompute.length > 0 && (
          <Alert variant="warning" announce={false}>
            <ul>
              {cannotCompute.map((c) => (
                <li key={keyOf(c)}>
                  {c.employeeName}, {formatVacationYear(c.entitlementYear)}: {MISSING_TEXT[c.missing] ?? MISSING_TEXT.OTHER}
                </li>
              ))}
            </ul>
          </Alert>
        )}
      </ListShell>
    </div>
  )
}

// What the person drawer says after a save (contract K6): every text in Danish, word for word.
// Built from the `steps` the hooks return, so a field is never called stored or not stored unless
// the server said so.
import type { SaveField, SaveStep, Verdict } from '../../../hooks/useEditPerson'

export interface SaveNames {
  unit: (unitId: string) => string
  organisation: (orgId: string) => string
}

const WORDS: Record<Exclude<SaveField, 'leaderAdded' | 'leaderRemoved'>, string> = {
  created: 'medarbejderen',
  displayName: 'navn',
  email: 'e-mail',
  organisation: 'organisation',
  agreement: 'overenskomst',
  partTime: 'deltid',
  position: 'stilling',
  birthDate: 'fødselsdato',
  hireDate: 'ansættelsesdato',
  childSick: 'barns sygedag',
  unit: 'enhed',
}

function word(step: SaveStep, names: SaveNames): string {
  if (step.field === 'leaderAdded') return `leder af ${names.unit(step.typed ?? '')}`
  if (step.field === 'leaderRemoved') return `fjernelse som leder af ${names.unit(step.typed ?? '')}`
  return WORDS[step.field]
}

/** dd-mm-yyyy: no full stop, which would end the sentence early. */
const danishDate = (iso: string) => iso.split('-').reverse().join('-')

/** The fields HR types as text, which can be cleared. */
const CLEARABLE: SaveField[] = ['email', 'position', 'birthDate', 'hireDate']

/** The word with what was typed, for a field that is not stored, so it can be typed again. When the
    drawer locks, name, e-mail and a cleared field are shown too; otherwise they are still in the
    form and are named by their word alone. */
function wordWithValue(step: SaveStep, names: SaveNames, locks: boolean): string {
  const typed = step.typed ?? ''
  if (locks && typed === '' && CLEARABLE.includes(step.field)) return `${word(step, names)} (tom)`
  const value = (() => {
    switch (step.field) {
      case 'displayName':
      case 'email':
        return locks ? typed : ''
      case 'partTime':
      case 'position':
      case 'agreement':
      case 'childSick':
        return typed
      case 'organisation':
        return names.organisation(typed)
      case 'unit':
        return typed === '' ? '' : names.unit(typed)
      case 'birthDate':
      case 'hireDate':
        return danishDate(typed)
      default:
        return ''
    }
  })()
  return value === '' ? word(step, names) : `${word(step, names)} ${value}`
}

function list(items: string[]): string {
  return items.length < 2 ? items.join('') : `${items.slice(0, -1).join(', ')} og ${items[items.length - 1]}`
}

/** The word and value of a field that did not get stored, with the date it was to apply from when the
    date was moved. Name and e-mail are never dated, and a unit only as part of a transfer. */
function notStored(step: SaveStep, steps: SaveStep[], names: SaveNames, locks: boolean, movedDate: string | null): string {
  const named = wordWithValue(step, names, locks)
  const dated =
    ['organisation', 'agreement', 'partTime', 'position'].includes(step.field) ||
    (step.field === 'unit' && steps.some((s) => s.field === 'organisation'))
  return locks && dated && movedDate !== null ? `${named} fra ${danishDate(movedDate)}` : named
}

/** "Gemt: …" and "Ikke gemt: …"; fields that share an outcome and a reason are named together. */
function storedAndNot(steps: SaveStep[], verdict: Verdict, names: SaveNames, movedDate: string | null): string[] {
  const out: string[] = []
  const stored = steps.filter((s) => s.outcome === 'stored')
  if (stored.length > 0) out.push(`Gemt: ${list(stored.map((s) => word(s, names)))}.`)

  const locks = verdict !== 'nothing'
  const groups: { key: string; words: string[]; why: string }[] = []
  for (const step of steps) {
    if (step.outcome !== 'refused' && step.outcome !== 'notTried') continue
    // Under a conflict the heading has said why the refused request was refused.
    const why = step.outcome === 'notTried' ? 'ikke forsøgt' : verdict === 'conflict' ? '' : (step.reason ?? '')
    const key = `${step.outcome}|${why}`
    const last = groups[groups.length - 1]
    const named = notStored(step, steps, names, locks, movedDate)
    if (last?.key === key) last.words.push(named)
    else groups.push({ key, words: [named], why })
  }
  if (groups.length > 0) {
    const parts = groups.map((g) => `${list(g.words)}${g.why === '' ? '' : ` – ${g.why.replace(/\.$/, '')}`}`)
    out.push(`Ikke gemt: ${parts.join('; ')}.`)
  }
  return out
}

/** The text after an edit that was not stored in full. */
export function editMessage(
  steps: SaveStep[],
  verdict: Verdict,
  error: string | null,
  /** The chosen date, when it is not the one the drawer opened with. */
  movedDate: string | null,
  names: SaveNames,
): string {
  if (verdict === 'nothing') {
    // One refused field: the reason. Several: each is named (ruling 43).
    if (steps.length > 1) return storedAndNot(steps, verdict, names, movedDate).join(' ')
    if (error !== null) return error
    return movedDate !== null ? 'Vælg også, hvad der skal gælde fra datoen.' : 'Der er ingen ændringer at gemme.'
  }
  const lists = storedAndNot(steps, verdict, names, movedDate)
  if (verdict === 'conflict') return ['Medarbejderen er ændret af en anden.', ...lists].join(' ')
  if (verdict === 'uncertain') {
    const unsure = list(steps.filter((s) => s.outcome === 'uncertain').map((s) => notStored(s, steps, names, true, movedDate)))
    return [`Det er uvist, om ${unsure} blev gemt.`, ...lists].join(' ')
  }
  return lists.join(' ')
}

/** The text after "Opret" that did not store everything. `unitName` is the chosen Placering. */
export function createMessage(steps: SaveStep[], verdict: Verdict, error: string | null, unitName: string): string {
  const step = (field: SaveField) => steps.find((s) => s.field === field)
  if (step('created')?.outcome === 'uncertain') {
    return 'Det er uvist, om medarbejderen blev oprettet. Prøv igen: findes medarbejderen allerede, får du det at vide.'
  }
  if (step('created')?.outcome !== 'stored') return error ?? ''
  const unit = step('unit')
  const leader = step('leaderAdded')
  let text: string
  if (unit?.outcome === 'refused') {
    const why = verdict === 'conflict' ? 'medarbejderen er ændret af en anden.' : (unit.reason ?? '')
    text = `Medarbejderen er oprettet, men ikke placeret i ${unitName}: ${why}`
  } else if (unit?.outcome === 'uncertain') {
    text = `Medarbejderen er oprettet. Det er uvist, om medarbejderen blev placeret i ${unitName}.`
  } else if (leader?.outcome === 'refused') {
    text = `Medarbejderen er oprettet og placeret i ${unitName}, men ikke gjort til leder: ${leader.reason ?? ''}`
  } else {
    text = `Medarbejderen er oprettet og placeret i ${unitName}. Det er uvist, om medarbejderen blev gjort til leder.`
  }
  return leader?.outcome === 'notTried' ? `${text} Leder af ${unitName} – ikke forsøgt.` : text
}

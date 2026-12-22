// The record against a small model server (QUAL-312): random orders of typing, leaving, sending,
// success, refusal, lost and late answers, reads and month reloads, from a fixed seed.
//
// THE PROPERTY: whenever the record says a cell is settled, the value shown is the value the server
// holds. A value shown marked as not confirmed is always the last one the person typed; and an
// unknown cell whose newest write is the person's own and unanswered always shows it, marked.
// Once every write has answered and reads succeed, the cell becomes settled.
//
// Assumed, and not covered: the server never stores a save after its answer was lost (QUAL-338: no
// page can see that); the month stays the same one (no other month on screen when an answer comes);
// only the record is checked, not what is drawn or approved; one cell, grid only; and settling needs
// a read that succeeds (the last phase lets every read succeed).
//
// The driver restates the page's own rules for what it shows (SkemaPage: `writeCell`, `fireCellGroup`,
// `readBack`, hydration); the page's tests cover the page itself. The server stores a write at any
// time between its leaving and its answer, or never; never after the answer.
import { describe, it, expect } from 'vitest'
import { CellRecords, type CellValue, type WriteAnswer } from '../cellRecords'

const K = 'DRIFT:2026-03-10'

interface Request {
  seq: number
  restore: boolean
  value: CellValue
  epoch: number
  after: unknown[]
  promise: object
  out: boolean
  stored: boolean
  answered: boolean
}
interface Read { mark: number | null; epoch: number; notStored: boolean; snapshot?: { value: CellValue } }

/** mulberry32: a small seeded generator. */
function generator(seed: number) {
  return () => {
    seed = (seed + 0x6d2b79f5) | 0
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed)
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}

function run(seed: number, steps: number): string | null {
  const random = generator(seed)
  const chance = (p: number) => random() < p
  const pick = <T,>(list: T[]): T | undefined => list[Math.floor(random() * list.length)]
  const values: CellValue[] = [undefined, 1, 2, 3]

  const records = new CellRecords()
  let server: CellValue = 1
  let shown: CellValue = 1
  let truth: CellValue = 1
  let own: CellValue = 1
  // The newest write of the loaded month, while it is unanswered and the person typed it.
  let waiting: number | null = null
  let advanced = 0
  let epoch = 0
  let pending: { seq: number; restore: boolean; value: CellValue } | null = null
  let load: { snapshot?: { value: CellValue } } | null = null
  const requests: Request[] = []
  let reads: Read[] = []
  const log: string[] = []

  const write = (value: CellValue, restore: boolean) => {
    pending = { seq: records.queue(K, restore), restore, value }
    waiting = restore ? null : pending.seq
    shown = value
  }
  const type = (value: CellValue) => {
    if (load) return // the page takes no edits while a month loads
    records.input(K, shown, false, { value })
    own = value
    write(value, false)
  }
  const typeUnreadable = () => {
    if (load) return
    records.input(K, shown, true)
    records.setText(K, 'grid', 'x', shown)
  }
  const leave = () => {
    const back = records.leave(K, 'grid', { value: shown })
    if (back) write(back.value, true)
  }
  const fire = () => {
    if (!pending) return
    const after = records.earlier([K]) ?? []
    const request: Request = { ...pending, epoch, after, promise: {}, out: false, stored: false, answered: false }
    pending = null
    records.send(K, request.seq, request.promise as Promise<unknown>)
    requests.push(request)
  }
  const startRead = (notStored: boolean) => { reads.push({ mark: records.beginRead(K), epoch, notStored }) }
  /** A request may leave once what it waits for has answered. */
  const departable = () => requests.filter((r) => !r.out && !r.answered &&
    r.after.every((p) => requests.find((q) => q.promise === p)!.answered))
  const depart = (r: Request) => { r.out = true; records.departed(K, r.seq) }
  const store = (r: Request) => { r.stored = true; server = r.value }
  const answer = (r: Request, how: WriteAnswer) => {
    r.answered = true
    const here = r.epoch === epoch
    if (here && how === 'stored' && advanced <= r.seq) { advanced = r.seq; truth = r.value }
    if (here && how === 'refused' && records.newest(K) === r.seq && shown === r.value) shown = truth
    if (here && (how === 'failed' || how === 'lost') && !r.restore && records.newest(K) === r.seq) {
      pending = { seq: records.queue(K, false), restore: false, value: shown }
      waiting = pending.seq
    } else if (waiting === r.seq) {
      waiting = null
    }
    if (records.answer(K, r.seq, how)) startRead(r.restore && how !== 'stored')
  }
  const answerSome = (r: Request) =>
    answer(r, r.stored ? (chance(0.7) ? 'stored' : 'lost') : pick<WriteAnswer>(['refused', 'failed', 'lost'])!)
  const resolveRead = (read: Read, fails: boolean) => {
    reads = reads.filter((x) => x !== read)
    if (read.epoch !== epoch || !records.readable(K, read.mark)) return
    if (fails) { records.lose(K); return }
    const value = read.snapshot!.value
    truth = value
    records.read(K, value !== shown ? 'replaced' : null)
    shown = value
  }
  const beginLoad = () => {
    if (load) return
    leave() // the page leaves its fields and sends what waits before the month changes
    fire()
    records.loadBegins()
    load = {}
  }
  const finishLoad = () => {
    if (!load?.snapshot) return
    shown = truth = load.snapshot.value
    load = null
    pending = null
    waiting = null
    advanced = 0
    epoch += 1
    records.hydrate()
    if (records.unknownKeys().includes(K) && !records.writing(K)) startRead(false)
  }
  const readAgain = () => {
    if (!records.unknownKeys().includes(K) || records.sending(K)) return
    if (records.writing(K)) fire()
    else startRead(false)
  }

  const settled = () => !records.unsettledKeys().includes(K)
  const differs = () => settled() && shown !== server
  const fail = (why: string) => `seed ${seed}: ${why}; shown ${shown}, server ${server}\n  ${log.join(' | ')}`

  const operations: [string, number, () => void][] = [
    ['type', 5, () => type(pick(values))],
    ['unreadable', 2, typeUnreadable],
    ['leave', 3, leave],
    ['fire', 6, fire],
    ['depart', 6, () => { const r = pick(departable()); if (r) depart(r) }],
    ['store', 5, () => { const r = pick(requests.filter((q) => q.out && !q.answered && !q.stored)); if (r) store(r) }],
    ['answer', 5, () => { const r = pick(requests.filter((q) => q.out && !q.answered)); if (r) answerSome(r) }],
    ['serve', 4, () => { const x = pick(reads.filter((q) => !q.snapshot)); if (x) x.snapshot = { value: server } }],
    ['read', 4, () => { const x = pick(reads.filter((q) => q.snapshot)); if (x) resolveRead(x, chance(0.15)) }],
    ['overdue', 1, () => { const r = pick(requests.filter((q) => q.restore && !q.answered)); if (r) records.overdue(K, r.seq) }],
    ['loadBegin', 1, beginLoad],
    ['loadServe', 2, () => { if (load && !load.snapshot) load.snapshot = { value: server } }],
    ['loadDone', 2, finishLoad],
    ['readAgain', 1, readAgain],
  ]
  const deck = operations.flatMap(([name, weight, op]) => Array.from({ length: weight }, () => ({ name, op })))

  for (let i = 0; i < steps; i++) {
    const { name, op } = pick(deck)!
    op()
    log.push(name)
    if (differs()) return fail('settled with another value than stored')
    if (records.unconfirmedKeys().includes(K) && shown !== own) return fail(`marked as typed, but ${own} was typed`)
    if (waiting !== null && records.unknownKeys().includes(K) && !records.unconfirmedKeys().includes(K)) return fail('the typed value waits, without its mark')
  }

  // Everything is answered, and every read succeeds.
  for (let i = 0; i < 100; i++) {
    leave()
    fire()
    for (const r of departable()) depart(r)
    for (const r of requests.filter((q) => q.out && !q.answered)) {
      if (chance(0.5)) store(r)
      answer(r, r.stored ? 'stored' : 'refused')
    }
    const loading = load as { snapshot?: { value: CellValue } } | null // assigned inside the operations
    if (loading) { loading.snapshot ??= { value: server }; finishLoad() }
    for (const x of [...reads]) { x.snapshot ??= { value: server }; resolveRead(x, false) }
    readAgain()
    if (differs()) return fail('settled with another value than stored, while draining')
    if (settled() && !pending && !load && reads.length === 0 && requests.every((r) => r.answered)) return null
  }
  return fail('never settles')
}

describe('the record against a model server', () => {
  it('settled means what is shown is what is stored, and everything settles in the end', () => {
    const failures: string[] = []
    for (let seed = 1; seed <= 4000 && failures.length < 3; seed++) {
      const failure = run(seed, 60)
      if (failure) failures.push(failure)
    }
    expect(failures).toEqual([])
  })
})

// One record per hours cell (`${rowKey}:${date}`), shared by the month grid and the day panel
// (QUAL-312). It holds everything that says whether the cell is settled, and nothing else does:
// the value from before the field was entered, every write not yet answered, whether the stored
// value is known, and the text that could not be read.
//
// A CELL IS SETTLED ONLY WHEN NO WRITE IS UNANSWERED AND THE STORED VALUE IS KNOWN. A write stops
// counting only when it is answered, also when a flush has stopped waiting for it.
//
// THE VALUE IS UNKNOWN FROM THE MOMENT IT HAS TO BE READ, and only a read makes it known again. It
// has to be read after a lost answer, after a restore that was not stored, and whenever the order in
// which the server stored the writes is not proved: the cell had more than one write out at once, or
// its month was loaded while a write was out.

export type CellValue = number | undefined

/** The row key under which a day's clock times are recorded while an earlier page's save of them is
    unanswered: they are settled by the same rules as an hours cell. */
export const CLOCK_TIMES = '@arbejdstid'

/** How a write ended: stored (200), refused (422), failed with an answer that stored nothing, or
    lost (no answer or a server fault: it may or may not be stored, or may still land). */
export type WriteAnswer = 'stored' | 'refused' | 'failed' | 'lost'

/** The two places a cell is typed in. Each keeps its own text while both are shown. */
export type CellSurface = 'grid' | 'panel'

/** What a read left to say about a cell: the value from before could not be saved again, or what is
    stored is another value than the field showed. */
export type CellNotice = 'restore' | 'replaced'

/** The mark on a field that shows a typed value not confirmed as stored, on grid and panel. */
export const UNCONFIRMED_TITLE = 'Ikke bekræftet: dine timer er måske ikke gemt'

/** Text that cannot be read as hours, kept in its field while the value is still `over`. */
export interface CellText {
  raw: string
  over: CellValue
  marked: boolean
}

interface Write {
  restore: boolean
  /** The request's promise; null while the write still waits to be sent. */
  sent: Promise<unknown> | null
}

interface CellRecord {
  /** The field being entered: its value before, the last value passed on, and whether the text now
      cannot be saved. */
  entry: { before: CellValue; last: CellValue; rejected: boolean; blind: boolean } | null
  text: Partial<Record<CellSurface, CellText>>
  writes: Map<number, Write>
  /** The number of the newest write ever asked for. */
  newest: number
  /** Goes up at every write asked for or answered: a read begun before is out of date. */
  changes: number
  /** The order of the writes out is not proved: the last answer is followed by a read. */
  unordered: boolean
  unknown: boolean
  /** The field shows the person's own typed value, not one loaded or read (display only). */
  own: boolean
  notice: CellNotice | null
}

export class CellRecords {
  private cells = new Map<string, CellRecord>()
  private listeners = new Set<() => void>()
  private version = 0
  private seq = 0
  /** The cells with a write out at any time since the last month load was asked for. */
  private duringLoad = new Set<string>()

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener)
    return () => { this.listeners.delete(listener) }
  }

  getVersion = (): number => this.version

  private changed() {
    this.version += 1
    for (const l of [...this.listeners]) l()
  }

  private at(key: string): CellRecord {
    let r = this.cells.get(key)
    if (!r) {
      r = { entry: null, text: {}, writes: new Map(), newest: 0, changes: 0, unordered: false, unknown: false, own: false, notice: null }
      this.cells.set(key, r)
    }
    return r
  }

  private keys(test: (r: CellRecord, key: string) => boolean): string[] {
    return [...this.cells].filter(([key, r]) => test(r, key)).map(([key]) => key)
  }

  // ── The field and its text ──

  /** The field is entered: `value` is what it holds now. An unknown value is no value to save back. */
  enter(key: string, value: CellValue) {
    const r = this.at(key)
    r.entry = { before: value, last: value, rejected: false, blind: r.unknown }
  }

  /** What the field now holds: whether it can be saved, and the value passed on, if one was. A value
      entered in the day panel ends the text the grid kept for the cell, also the same number. */
  input(key: string, value: CellValue, rejected: boolean, passed?: { value: CellValue }) {
    // A field left for the person (a page lock) and typed in again is entered anew.
    if (!this.at(key).entry) this.enter(key, value)
    const entry = this.at(key).entry!
    entry.rejected = rejected
    if (passed) entry.last = passed.value
  }

  /** Keeps `raw`, typed over the value `over`, or forgets the text (`raw` null). */
  setText(key: string, surface: CellSurface, raw: string | null, over?: CellValue) {
    const r = this.at(key)
    const was = r.text[surface]
    if (raw === null) {
      const grid = surface === 'panel' && r.text.grid // the panel's readable value ends the grid's text
      if (!was && !grid) return
      delete r.text[surface]
      if (grid) delete r.text.grid
    } else r.text[surface] = { raw, over, marked: !!was?.marked && was.over === over }
    this.changed()
  }

  text(key: string, surface: CellSurface, value: CellValue): CellText | undefined {
    const text = this.cells.get(key)?.text[surface]
    return text && text.over === value ? text : undefined
  }

  /** Leaves the field, by a blur or for it (unmount, page lock). `back` is set when the text cannot
      be saved and another value than the earlier one (`current`, else the last passed on) is held:
      half of what was typed may be stored, so the earlier value is to be saved again. */
  leave(key: string, surface: CellSurface, current?: { value: CellValue }): { value: CellValue } | null {
    const r = this.cells.get(key)
    if (!r) return null
    const entry = r.entry
    r.entry = null
    const back = entry && entry.rejected && !entry.blind && (current ? current.value : entry.last) !== entry.before
      ? { value: entry.before }
      : null
    const text = r.text[surface]
    if (text) r.text[surface] = { raw: text.raw, over: back ? back.value : text.over, marked: true }
    this.changed()
    return back
  }

  /** The day panel closes: what it could not read is now the grid's to show. */
  handOver(date: string) {
    let moved = false
    for (const [key, r] of this.cells) {
      if (!key.endsWith(`:${date}`) || !r.text.panel) continue
      r.text = { grid: { ...r.text.panel, marked: true } }
      moved = true
    }
    if (moved) this.changed()
  }

  /** The entered fields whose text cannot be saved. */
  rejectedEntries(): string[] {
    return this.keys((r) => !!r.entry?.rejected)
  }

  /** A text whose value has since changed is forgotten, so that it does not come back with it. */
  forgetReplaced(covers: (key: string) => boolean, value: (key: string) => CellValue) {
    let forgot = false
    for (const [key, r] of this.cells) {
      if (!covers(key)) continue
      for (const surface of ['grid', 'panel'] as const) {
        const text = r.text[surface]
        if (!text || text.over === value(key)) continue
        delete r.text[surface]
        forgot = true
      }
    }
    if (forgot) this.changed()
  }

  /** The cells with a text, on either surface, that still stands over their value. */
  unreadableKeys(value: (key: string) => CellValue): string[] {
    return this.keys((r, key) => Object.values(r.text).some((text) => text.over === value(key)))
  }

  // ── Writes ──

  /** A new write waits to be sent; it replaces one of the cell that was never sent. Returns its
      number. */
  queue(key: string, restore: boolean): number {
    const r = this.at(key)
    for (const [seq, w] of r.writes) if (!w.sent) r.writes.delete(seq)
    const seq = ++this.seq
    r.writes.set(seq, { restore, sent: null })
    r.newest = seq
    r.changes += 1
    r.own = !restore
    r.notice = null
    this.changed()
    return seq
  }

  send(key: string, seq: number, request: Promise<unknown>) {
    const w = this.cells.get(key)?.writes.get(seq)
    if (!w) return
    w.sent = request
    this.duringLoad.add(key)
  }

  /** A write an earlier page sent and has no answer to: nothing of the cell is known until a read
      made after that answer. Returns its number. */
  adopt(key: string, request: Promise<unknown>): number {
    const r = this.at(key)
    const seq = ++this.seq
    r.writes.set(seq, { restore: false, sent: request })
    r.newest = seq
    r.changes += 1
    this.duringLoad.add(key)
    this.lose(key)
    return seq
  }

  /** The write leaves for the server now (until then it waits in the page's queue). With an older
      one unanswered, out or still to leave (a restore waits while what is queued behind it goes on),
      the order they are stored in is not proved. */
  departed(key: string, seq: number) {
    const r = this.cells.get(key)
    const w = r?.writes.get(seq)
    if (!r || !w) return
    if ([...r.writes.keys()].some((other) => other < seq)) r.unordered = true
  }

  /** The requests a send of these cells must wait for, however long they take: when one of the
      cells is being restored, every earlier write of them, so that none overtakes the restore. */
  earlier(keys: string[]): Promise<unknown>[] | undefined {
    const writes = keys.flatMap((key) => [...(this.cells.get(key)?.writes.values() ?? [])])
    if (!writes.some((w) => w.restore)) return undefined
    return writes.flatMap((w) => (w.sent ? [w.sent] : []))
  }

  /** Records a write's answer. True when the month must now be read: no write is out and the cell's
      value is unknown. */
  answer(key: string, seq: number, answer: WriteAnswer): boolean {
    const r = this.cells.get(key)
    const w = r?.writes.get(seq)
    if (!r || !w) return false
    r.writes.delete(seq)
    r.changes += 1
    const last = r.writes.size === 0
    // Refused, or an order that is not proved at the last answer: nothing of the person's waits.
    if ((answer === 'refused' && seq === r.newest) || (last && r.unordered)) r.own = false
    if (answer === 'lost' || (w.restore && answer !== 'stored') || (last && r.unordered)) r.unknown = true
    if (last) r.unordered = false
    this.changed()
    return last && r.unknown
  }

  /** The restore `seq` has had its time without an answer. It says nothing about a later write. */
  overdue(key: string, seq: number) {
    const r = this.cells.get(key)
    if (r && r.newest === seq && r.writes.has(seq)) this.lose(key)
  }

  // ── What is stored ──

  newest(key: string): number {
    return this.cells.get(key)?.newest ?? 0
  }

  /** True while a write of the cell is sent and unanswered. */
  sending(key: string): boolean {
    return [...(this.cells.get(key)?.writes.values() ?? [])].some((w) => w.sent)
  }

  /** True while any write of the cell is unanswered. */
  writing(key: string): boolean {
    return (this.cells.get(key)?.writes.size ?? 0) > 0
  }

  /** The mark to give `readable` when the read answers; null while a write is out, when no read can
      say what is stored. */
  beginRead(key: string): number | null {
    return this.writing(key) ? null : (this.cells.get(key)?.changes ?? 0)
  }

  /** True when a read begun at `mark` can still say what is stored. */
  readable(key: string, mark: number | null): boolean {
    return (this.cells.get(key)?.changes ?? 0) === mark
  }

  /** The stored value was read and is shown. */
  read(key: string, notice: CellNotice | null) {
    const r = this.at(key)
    r.unknown = false
    r.own = false
    r.notice = notice
    this.changed()
  }

  /** The stored value is not known: nothing of the cell is shown as if it were. */
  lose(key: string) {
    const r = this.at(key)
    r.unknown = true
    r.own = false
    r.text = {}
    this.changed()
  }

  dismissNotice(key: string) {
    this.at(key).notice = null
    this.changed()
  }

  /** A month load is about to be asked for: what was answered before now is in its answer. */
  loadBegins() {
    this.duringLoad = new Set(this.keys((r) => [...r.writes.values()].some((w) => w.sent)))
  }

  /** A month was loaded: what waits to be sent is dropped with the data it was typed over. A write
      already sent stays until answered. A cell that had a write out while the month was loaded must be
      read again; so must one already unknown, which only a read of its own settles. */
  hydrate() {
    for (const [key, r] of this.cells) {
      for (const [seq, w] of r.writes) if (!w.sent) r.writes.delete(seq)
      r.notice = null
      r.own = false
      if (r.writes.size > 0) r.unordered = true
      else if (r.unordered || this.duringLoad.has(key)) {
        r.unordered = false
        r.unknown = true
      }
    }
    this.duringLoad = new Set()
    this.changed()
  }

  unknownKeys(): string[] {
    return this.keys((r) => r.unknown)
  }

  /** The unknown cells whose field still shows what the person typed: their own work, waiting to be
      sent again or read back. Shown, marked as not confirmed; nothing is computed from it. */
  unconfirmedKeys(): string[] {
    return this.keys((r) => r.unknown && r.own)
  }

  notices(): [string, CellNotice][] {
    return [...this.cells].flatMap(([key, r]): [string, CellNotice][] => (r.notice ? [[key, r.notice]] : []))
  }

  /** The cells that are not settled. */
  unsettledKeys(): string[] {
    return this.keys((r) => r.writes.size > 0 || r.unknown)
  }
}

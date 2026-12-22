// One record per hours cell (`${rowKey}:${date}`), shared by the month grid and the day panel
// (QUAL-312). It holds everything that says whether the cell is settled, and nothing else does:
// the value from before the field was entered, every write not yet answered, whether the stored
// value is known, and the text that could not be read.
//
// A CELL IS SETTLED ONLY WHEN NO WRITE IS UNANSWERED AND THE STORED VALUE IS KNOWN. A read never
// settles it while a write is out. A write stops counting only when it is answered, also when a
// flush has stopped waiting for it.

export type CellValue = number | undefined

/** How a write ended: stored (200), refused (422), failed with an answer that stored nothing, or
    lost (no answer or a server fault: it may or may not be stored, or may still land). */
export type WriteAnswer = 'stored' | 'refused' | 'failed' | 'lost'

/** The two places a cell is typed in. Each keeps its own text while both are shown. */
export type CellSurface = 'grid' | 'panel'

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
  entry: { before: CellValue; last: CellValue; rejected: boolean } | null
  text: Partial<Record<CellSurface, CellText>>
  writes: Map<number, Write>
  /** The number of the newest write ever asked for, and of the newest one answered as stored. */
  newest: number
  stored: number
  /** A write may have landed that the answers do not show: the newest answer must be read back. */
  doubt: boolean
  unknown: boolean
  /** The restored value was not stored; the field shows what is. */
  refused: boolean
}

export class CellRecords {
  private cells = new Map<string, CellRecord>()
  private listeners = new Set<() => void>()
  private version = 0
  private seq = 0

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
      r = { entry: null, text: {}, writes: new Map(), newest: 0, stored: 0, doubt: false, unknown: false, refused: false }
      this.cells.set(key, r)
    }
    return r
  }

  private keys(test: (r: CellRecord, key: string) => boolean): string[] {
    return [...this.cells].filter(([key, r]) => test(r, key)).map(([key]) => key)
  }

  // ── The field and its text ──

  /** The field is entered: `value` is what it holds now. */
  enter(key: string, value: CellValue) {
    this.at(key).entry = { before: value, last: value, rejected: false }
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
    const back = entry && entry.rejected && (current ? current.value : entry.last) !== entry.before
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

  /** A new write waits to be sent; it replaces one of the cell that was never sent. A value of the
      person's own (not a restore) ends what was said about the old one. Returns its number. */
  queue(key: string, restore: boolean): number {
    const r = this.at(key)
    for (const [seq, w] of r.writes) if (!w.sent) r.writes.delete(seq)
    const seq = ++this.seq
    r.writes.set(seq, { restore, sent: null })
    r.newest = seq
    r.refused = false
    if (!restore) r.unknown = false
    this.changed()
    return seq
  }

  send(key: string, seq: number, request: Promise<unknown>) {
    const w = this.cells.get(key)?.writes.get(seq)
    if (w) w.sent = request
  }

  /** The requests a send of these cells must wait for, however long they take: when one of the
      cells is being restored, every earlier write of them, so that none overtakes the restore. */
  earlier(keys: string[]): Promise<unknown>[] | undefined {
    const writes = keys.flatMap((key) => [...(this.cells.get(key)?.writes.values() ?? [])])
    if (!writes.some((w) => w.restore)) return undefined
    return writes.flatMap((w) => (w.sent ? [w.sent] : []))
  }

  /** Records a write's answer. True when the month must now be read to know what is stored: no
      write is out, and a lost answer, an answer out of order or a restore not stored is behind. */
  answer(key: string, seq: number, answer: WriteAnswer): boolean {
    const r = this.cells.get(key)
    const w = r?.writes.get(seq)
    if (!r || !w) return false
    r.writes.delete(seq)
    const overtaken = seq < r.stored && answer !== 'refused'
    if (answer === 'lost' || overtaken || (w.restore && answer !== 'stored')) r.doubt = true
    if (answer === 'stored') {
      r.stored = Math.max(r.stored, seq)
      if (!w.restore && !overtaken && seq === r.newest) r.doubt = false
    }
    this.changed()
    return r.writes.size === 0 && (r.doubt || r.unknown)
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

  /** True while any write of the cell is unanswered. */
  writing(key: string): boolean {
    return (this.cells.get(key)?.writes.size ?? 0) > 0
  }

  /** True when a read begun when the newest write was `stamp` can still say what is stored. */
  readable(key: string, stamp: number): boolean {
    return !this.writing(key) && this.newest(key) === stamp
  }

  /** The stored value was read and is shown. */
  read(key: string, refused: boolean) {
    const r = this.at(key)
    r.unknown = false
    r.doubt = false
    r.refused = refused
    this.changed()
  }

  /** The stored value is not known: nothing of the cell is shown as if it were. */
  lose(key: string) {
    const r = this.at(key)
    r.unknown = true
    r.text = {}
    this.changed()
  }

  dismissRefused(key: string) {
    this.at(key).refused = false
    this.changed()
  }

  /** A month was loaded: what waits to be sent is dropped with the data it was typed over, and a
      cell with no write out shows what is stored. A write already sent stays until answered. */
  hydrate() {
    for (const r of this.cells.values()) {
      for (const [seq, w] of r.writes) if (!w.sent) r.writes.delete(seq)
      if (r.writes.size === 0) r.unknown = r.doubt = r.refused = false
    }
    this.changed()
  }

  unknownKeys(): string[] {
    return this.keys((r) => r.unknown)
  }

  refusedKeys(): string[] {
    return this.keys((r) => r.refused)
  }

  /** The cells that are not settled. */
  unsettledKeys(): string[] {
    return this.keys((r) => r.writes.size > 0 || r.unknown)
  }
}

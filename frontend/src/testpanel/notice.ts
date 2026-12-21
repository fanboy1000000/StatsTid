// The strip's place for a notice from the panel's other parts (the login renewal shows
// "Fornyer login …" and "Login kunne ikke fornyes" here). One notice at a time; plain module state
// so the panel's React root and non-React code reach the same one.

export interface PanelNotice {
  text: string
  /** An optional button, for example the renewal's retry. */
  action?: { label: string; onClick: () => void }
}

let current: PanelNotice | null = null
const listeners = new Set<() => void>()

function emit() {
  for (const l of [...listeners]) l()
}

export function showPanelNotice(notice: PanelNotice): void {
  current = notice
  emit()
}

export function clearPanelNotice(): void {
  current = null
  emit()
}

export function getPanelNotice(): PanelNotice | null {
  return current
}

export function subscribePanelNotice(listener: () => void): () => void {
  listeners.add(listener)
  return () => { listeners.delete(listener) }
}

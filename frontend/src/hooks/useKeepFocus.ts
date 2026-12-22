import { useEffect, useRef } from 'react'

/** Gives the focus back after a request that locked its controls: a browser drops the focus of a
    control that becomes disabled. Call the returned function before locking; when `busy` is false
    again, the control gets the focus back if it is still on the page and nothing else took it. */
export function useKeepFocus(busy: boolean): () => void {
  const before = useRef<Element | null>(null)
  useEffect(() => {
    if (busy) return
    const el = before.current
    before.current = null
    if (el instanceof HTMLElement && el.isConnected && document.activeElement === document.body) el.focus()
  }, [busy])
  return () => {
    before.current = document.activeElement
  }
}

import { useState, type ReactNode, type RefObject } from 'react'
import * as DialogPrimitive from '@radix-ui/react-dialog'
import styles from './Dialog.module.css'

const WAIT_MS = 5000
const INTERRUPTIONS = ['focusin', 'keydown', 'pointerdown'] as const

/** Ends the one wait that may be running. */
let endWait = () => {}

/** Whether nobody has chosen where the focus is: it is on the page's body, or on a window around
    `el`, which catches it when a window inside it closes. */
function isUnclaimed(el: HTMLElement) {
  const active = document.activeElement
  return !active || active === document.body || (active.matches('[role="dialog"]') && active.contains(el))
}

/**
 * A disabled control takes no focus, so it gets it when it is enabled. The wait ends at the first
 * of: the control is enabled or gets the focus; focus, a key or a pointer press anywhere else; the
 * control leaves the page; 5 seconds; a newer wait. The focus is never moved later than that.
 * Watches the control's own `disabled`, not that of a fieldset around it.
 */
function focusOnceEnabled(el: HTMLElement) {
  endWait()
  if (!el.matches(':disabled')) {
    el.focus()
    return
  }
  const end = () => {
    observer.disconnect()
    clearTimeout(timer)
    INTERRUPTIONS.forEach((type) => document.removeEventListener(type, interrupted, true))
  }
  // Any focus ends the wait, also the control's own; a key or a press only away from it.
  const interrupted = (event: Event) => {
    if (event.type === 'focusin' || !el.contains(event.target as Node)) end()
  }
  const observer = new MutationObserver(() => {
    if (el.isConnected && el.matches(':disabled')) return
    end()
    if (el.isConnected && isUnclaimed(el)) el.focus()
  })
  const timer = setTimeout(end, WAIT_MS)
  INTERRUPTIONS.forEach((type) => document.addEventListener(type, interrupted, true))
  observer.observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ['disabled'] })
  endWait = end
}

interface DialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  title: string
  description?: string
  /** Id of the element that describes the window, for one whose text is in `children`. */
  describedBy?: string
  /** Where the focus goes when the window closes, instead of what had it when the window opened.
      For a window that opens after a request: the button that asked was disabled meanwhile, and a
      browser drops the focus of a disabled control. Read at closing. */
  returnFocusTo?: RefObject<HTMLElement | null>
  /** S72 / TASK-7204 — optional class merged onto the content panel (additive,
      mirrors the Button/Input `className` passthrough convention) so callers can
      widen the default 500px panel (the manager modal's 720px per the handoff). */
  contentClassName?: string
  children: ReactNode
}

export function Dialog({
  open,
  onOpenChange,
  title,
  description,
  describedBy,
  returnFocusTo,
  contentClassName,
  children,
}: DialogProps) {
  const contentClass = contentClassName
    ? `${styles.content} ${contentClassName}`
    : styles.content

  // Radix gives focus back to its own trigger, and this window is opened by state, so it has
  // none. What had focus is read during render, before an `autoFocus` inside the window moves it.
  const [opener, setOpener] = useState(() => (open ? document.activeElement : null))
  const [wasOpen, setWasOpen] = useState(open)
  if (open !== wasOpen) {
    setWasOpen(open)
    if (open) setOpener(document.activeElement)
  }

  const returnFocus = (event: Event) => {
    const named = returnFocusTo?.current
    const target = named?.isConnected ? named : opener
    if (!(target instanceof HTMLElement) || !target.isConnected) return
    event.preventDefault()
    // The page may have moved the focus while closing, e.g. to a field with an error: it stays.
    if (!isUnclaimed(target)) return
    if (target === named) focusOnceEnabled(target)
    else target.focus()
  }

  return (
    <DialogPrimitive.Root open={open} onOpenChange={onOpenChange}>
      <DialogPrimitive.Portal>
        <DialogPrimitive.Overlay className={styles.overlay} />
        <DialogPrimitive.Content
          className={contentClass}
          onCloseAutoFocus={returnFocus}
          {...(describedBy ? { 'aria-describedby': describedBy } : {})}
        >
          <DialogPrimitive.Title className={styles.title}>
            {title}
          </DialogPrimitive.Title>
          {description && (
            <DialogPrimitive.Description className={styles.description}>
              {description}
            </DialogPrimitive.Description>
          )}
          <div className={styles.body}>{children}</div>
          <DialogPrimitive.Close asChild>
            <button className={styles.close} aria-label="Luk">
              &#x2715;
            </button>
          </DialogPrimitive.Close>
        </DialogPrimitive.Content>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  )
}

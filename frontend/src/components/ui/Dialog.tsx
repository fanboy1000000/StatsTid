import { useState, type ReactNode, type RefObject } from 'react'
import * as DialogPrimitive from '@radix-ui/react-dialog'
import styles from './Dialog.module.css'

/** A disabled control takes no focus, so it gets it when it is enabled, unless something else took
    it meanwhile. Watches the control's own `disabled`, not that of a fieldset around it. */
function focusOnceEnabled(el: HTMLElement) {
  if (!el.matches(':disabled')) {
    el.focus()
    return
  }
  const observer = new MutationObserver(() => {
    if (el.matches(':disabled')) return
    observer.disconnect()
    if (el.isConnected && document.activeElement === document.body) el.focus()
  })
  observer.observe(el, { attributes: true, attributeFilter: ['disabled'] })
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
    if (named?.isConnected) {
      event.preventDefault()
      focusOnceEnabled(named)
    } else if (opener instanceof HTMLElement && opener.isConnected) {
      event.preventDefault()
      opener.focus()
    }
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

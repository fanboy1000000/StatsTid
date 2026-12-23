import { useState, type ReactNode } from 'react'
import * as DialogPrimitive from '@radix-ui/react-dialog'
import styles from './Dialog.module.css'

interface DialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  title: string
  description?: string
  /** Id of the element that describes the window, for one whose text is in `children`. */
  describedBy?: string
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
    if (!(opener instanceof HTMLElement) || !opener.isConnected) return
    event.preventDefault()
    opener.focus()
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

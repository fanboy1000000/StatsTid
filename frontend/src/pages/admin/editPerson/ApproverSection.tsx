// S76b / TASK-7603 — the "Godkendes af" (ledelseslinje approver) section of the
// unified EditPersonDrawer.
//
// EDIT mode: shows the current PRIMARY manager (resolved name) or a "+ Tildel
// godkender" affordance; the PersonPickerDialog assigns/reassigns via
// `POST /api/admin/reporting-lines` (If-None-Match:* on a FIRST assign, If-Match
// on a reassign) and "Fjern" removes via `DELETE .../{employeeId}` (If-Match).
// A start before the earlier approver's last day offers the first possible day (ruling 74).
//
// CREATE mode: the picker sets the draft `approverId` (no reporting-line call) —
// it is threaded into the SAME create POST (S74 R9 atomic create+assign). A root
// person shows "Øverste godkendelseslinje" (read-only, no approver required).
import { useCallback, useEffect, useRef, useState } from 'react'
import { useOpeningToast } from './useOpeningToast'
import { useReportingLines } from '../../../hooks/useReportingLines'
import { useCalendarToday } from '../../../contexts/CalendarContext'
import { PersonPickerDialog } from './PersonPickerDialog'
import { StartTooEarlyNotice } from './StartTooEarlyNotice'
import { offerText, readStartTooEarly, type StartTooEarly } from '../../../lib/approverStart'
import styles from './LifecycleSections.module.css'

interface ApproverSectionProps {
  mode: 'create' | 'edit'
  /** The person being edited/created (for the picker title). */
  personName: string
  /** Edit mode — the person whose approver is being managed. */
  employeeId?: string
  /** True when the person sits at the top of a line (no approver required). */
  isRoot?: boolean
  /** Edit mode — the current PRIMARY manager id + display name (from the tree). */
  currentApproverId?: string | null
  currentApproverName?: string | null
  /** The current PRIMARY reporting line's ETag (If-Match for a reassign/remove).
      Absent ⇒ a FIRST assign (If-None-Match:*). */
  currentReportingLineEtag?: string | null
  /** S86 — the display name of the vikar currently covering the ASSIGNED approver
      (when that approver is away). Renders the info-blue "· pt. <vikar> (vikar)"
      annotation on the "Godkendes af" block (hifi README:191/235). Derived by the
      caller from the approver's own `outgoingVikar` (the away-set lookup). */
  approverAwayVikarName?: string | null
  /** Self + descendants — the cycle-prevention forbidden set (also enforced
      server-side via `excludeEmployeeId`). */
  forbidden?: Set<string>
  /** S124 / TASK-12401 — the SUBJECT's Organisation; the picker searches only inside it,
      because a cross-Organisation approver edge is rejected server-side (ADR-027 D2). In CREATE
      mode this is the DRAFT organisation currently selected in the form, so it changes as the
      admin changes that field. `null` = not yet chosen ⇒ unscoped. */
  organisationId: string | null
  /** S124 / TASK-12401 — one line explaining WHY the approver field looks the way it does when it
      is coupled to an Organisation change. Rendered under the field; null renders nothing. */
  notice?: string | null
  /** Create mode — the draft approver state, threaded into the create POST. */
  draftApproverId?: string | null
  draftApproverName?: string | null
  onDraftApproverChange?: (id: string | null, name: string | null) => void
  /** Fired after a successful assign/reassign/remove so the caller refetches. */
  onChanged?: () => void
  /** S86 — open the PersonPickerDialog immediately on mount (the inline row
      affordance is a single click: "Skift"/"+ Tildel" → picker opens directly).
      The drawer does NOT pass this (its affordance is a click inside the section). */
  autoOpenPicker?: boolean
  /** S86 — fired when the picker is dismissed WITHOUT picking (inline wrapper
      collapses back to its trigger so the bulky section doesn't linger inline). */
  onPickerDismiss?: () => void
  /** A host with a live region of its own: it gets the too-early message (null when it is gone),
      and the section announces nothing itself. */
  onTooEarly?: (message: string | null) => void
  disabled?: boolean
}

export function ApproverSection({
  mode,
  personName,
  employeeId,
  isRoot = false,
  currentApproverId,
  currentApproverName,
  currentReportingLineEtag,
  approverAwayVikarName,
  forbidden,
  organisationId,
  notice,
  draftApproverId,
  draftApproverName,
  onDraftApproverChange,
  onChanged,
  autoOpenPicker = false,
  onPickerDismiss,
  onTooEarly,
  disabled = false,
}: ApproverSectionProps) {
  const { toast, alive } = useOpeningToast(personName)
  const { assignManager, removeManager } = useReportingLines()
  // S143 / TASK-14313 (Step-7a review) — was `copenhagenToday()`, called INSIDE `handlePick` below
  // (right zone, wrong authority per ADR-042: the device's clock, not the server's). A hook must be
  // called during render, never inside an event-handler callback that runs later on a user's click,
  // so `today`/`zoneError` move up here (mirroring `PersonDrawer.tsx`'s own OQ-12 resolution point)
  // and `handlePick` closes over the already-resolved value instead of asking again at click time.
  //
  // The OQ-12 "disable the action, don't blank the page" INTENT survives (the toast below fires
  // exactly when `zoneError !== null`, same message, same UX) — but the MECHANISM changes from
  // "attempt the read and catch its throw" to "check the already-resolved flag," because
  // `useCalendarToday()` cannot be attempted lazily inside the callback the way `copenhagenToday()`
  // could. In practice this catch is believed unreachable: `ApproverSection` renders only inside
  // `PersonDrawer`, itself only inside `RequireAuth`'s post-`ready` subtree (`CalendarContext.tsx`'s
  // own doc comment), so `useCalendarToday()` never throws here. Kept rather than deleted, per the
  // same reasoning as the `PersonDrawer.tsx` and `MondayDatePicker.tsx` guards this task touches.
  let today: string | null
  let zoneError: string | null
  try {
    today = useCalendarToday()
    zoneError = null
  } catch {
    today = null
    zoneError =
      'Dags dato kan ikke bestemmes: denne browser kan ikke bestemme den danske kalenderdag ' +
      '(tidszonedata for Europe/Copenhagen mangler). Prøv en anden browser eller opdater den.'
  }
  const [pickerOpen, setPickerOpen] = useState(autoOpenPicker)
  const [busy, setBusy] = useState(false)
  // Edit-mode local mirror so the row updates immediately after an assign/remove
  // without waiting for a parent refetch (the parent ALSO refetches via onChanged).
  const [localApproverId, setLocalApproverId] = useState<string | null | undefined>(undefined)
  const [localApproverName, setLocalApproverName] = useState<string | null>(null)
  const [localEtag, setLocalEtag] = useState<string | null | undefined>(undefined)
  // The pick the server refused as too early, with its own message and first possible day, and the
  // line it was answered for.
  const [refused, setRefused] = useState<
    | (StartTooEarly & { userId: string; displayName: string; lineApproverId: string | null; lineEtag: string | null })
    | null
  >(null)
  const tooEarlyMessage = refused && offerText(refused.displayName, refused.message)
  useEffect(() => {
    if (tooEarlyMessage === null) return
    onTooEarly?.(tooEarlyMessage)
    return () => onTooEarly?.(null)
    // Told once per message; the host's callback is new on every render.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tooEarlyMessage])
  // After a success from the offer's button, which then disappears, "Skift" gets the focus.
  const changeRef = useRef<HTMLButtonElement>(null)
  const focusChange = useRef(false)
  useEffect(() => {
    if (busy || refused || !focusChange.current) return
    focusChange.current = false
    changeRef.current?.focus()
  }, [busy, refused])

  const effectiveApproverId =
    localApproverId !== undefined ? localApproverId : currentApproverId ?? null
  const effectiveApproverName =
    localApproverId !== undefined ? localApproverName : currentApproverName ?? null
  const effectiveEtag = localEtag !== undefined ? localEtag : currentReportingLineEtag ?? null

  // An offer is gone when the line is no longer the one it answered (ruling 95).
  useEffect(() => {
    if (refused && (refused.lineEtag !== effectiveEtag || refused.lineApproverId !== effectiveApproverId)) {
      setRefused(null)
    }
  }, [refused, effectiveEtag, effectiveApproverId])

  const handlePick = useCallback(
    async (userId: string, displayName: string, from: string | null = today) => {
      setPickerOpen(false)

      // CREATE mode — just set the draft; the create POST plants the line.
      if (mode === 'create') {
        onDraftApproverChange?.(userId, displayName)
        return
      }

      if (!employeeId) return
      // Another choice ends the offer for the earlier one.
      setRefused((offer) => (offer?.userId === userId ? offer : null))
      setBusy(true)
      // S142 / TASK-14209 (census rows 60-64) — the effective date stamped on a NEW approver
      // assignment (`reporting_lines.effective_from`). S143 / TASK-14313: `today` is now the
      // render-time `useCalendarToday()` read captured above this component's `return`, not a fresh
      // clock read at pick time — see that declaration's own comment for why the mechanism had to
      // move (a hook cannot be called from inside this callback). The OQ-12 UX is unchanged: an
      // unresolved day still surfaces through this SAME "Tildeling mislykkedes" toast rather than
      // attempting the assign with a value that does not exist.
      if (from === null) {
        setBusy(false)
        toast({
          title: 'Tildeling mislykkedes',
          description:
            zoneError ??
            'Dags dato kan ikke bestemmes: denne browser kan ikke bestemme den danske kalenderdag ' +
              '(tidszonedata for Europe/Copenhagen mangler). Prøv en anden browser eller opdater den.',
          variant: 'error',
        })
        return
      }
      // First assign → If-None-Match:*; reassign → If-Match the current line ETag.
      const ifMatch = effectiveApproverId && effectiveEtag ? effectiveEtag : undefined
      const result = await assignManager(
        { employeeId, managerId: userId, effectiveFrom: from },
        ifMatch,
      )
      setBusy(false)
      const tooEarly = result.ok ? null : readStartTooEarly(result.status, result.body)
      setRefused(
        tooEarly && {
          ...tooEarly,
          userId,
          displayName,
          lineApproverId: effectiveApproverId,
          lineEtag: effectiveEtag,
        },
      )
      if (result.ok) {
        // Only the offer's button sends a day other than today.
        focusChange.current = from !== today
        setLocalApproverId(userId)
        setLocalApproverName(displayName)
        // The assign response carries the new line's version; compose its ETag.
        setLocalEtag(`"${result.data.version}"`)
        toast({ title: 'Godkender tildelt', variant: 'success' })
        onChanged?.()
      } else if (tooEarly) {
        // For a closed drawer there is no button to show, so the message is told in a toast.
        if (!alive.current) {
          toast({ title: 'Tildeling mislykkedes', description: offerText(displayName, tooEarly.message), variant: 'error' })
          onChanged?.()
        }
      } else {
        const msg =
          result.status === 412
            ? 'Ledelseslinjen er ændret af en anden. Genindlæs og prøv igen.'
            : result.status === 400
              ? 'Godkenderen skal være i samme styrelse og må ikke skabe en cyklus.'
              : result.status === 409
                ? 'Der findes allerede en godkender. Genindlæs og prøv igen.'
                : `Kunne ikke tildele godkender (HTTP ${result.status}).`
        toast({ title: 'Tildeling mislykkedes', description: msg, variant: 'error' })
        // A late answer for a closed drawer: the lists are still read again.
        if (!alive.current) onChanged?.()
      }
    },
    [
      mode,
      employeeId,
      effectiveApproverId,
      effectiveEtag,
      assignManager,
      onDraftApproverChange,
      onChanged,
      toast,
      alive,
      today,
    ],
  )

  const handleRemove = useCallback(async () => {
    if (mode === 'create') {
      onDraftApproverChange?.(null, null)
      return
    }
    if (!employeeId || !effectiveEtag) return
    setBusy(true)
    const result = await removeManager(employeeId, effectiveEtag)
    setBusy(false)
    if (result.ok) {
      setRefused(null)
      setLocalApproverId(null)
      setLocalApproverName(null)
      setLocalEtag(null)
      toast({ title: 'Godkender fjernet', variant: 'success' })
      onChanged?.()
    } else {
      const msg =
        result.status === 412
          ? 'Ledelseslinjen er ændret af en anden. Genindlæs og prøv igen.'
          : result.status === 409
            ? 'Personens oplysninger er ændret imens. Genindlæs og prøv igen.'
            : `Kunne ikke fjerne godkender (HTTP ${result.status}).`
      toast({ title: 'Handling mislykkedes', description: msg, variant: 'error' })
      if (!alive.current) onChanged?.()
    }
  }, [mode, employeeId, effectiveEtag, removeManager, onDraftApproverChange, onChanged, toast, alive])

  // Which approver to display: create → the draft; edit → the effective.
  const shownId = mode === 'create' ? draftApproverId ?? null : effectiveApproverId
  const shownName = mode === 'create' ? draftApproverName ?? null : effectiveApproverName

  return (
    <section className={styles.section} aria-labelledby="ep-approver-heading">
      <h3 id="ep-approver-heading" className={styles.sectionLabel}>
        Ledelseslinje
      </h3>

      <div className={styles.recRow}>
        <span className={styles.recKey}>
          Godkendes af
          {!isRoot && <span className={styles.required}> *</span>}
        </span>
        <span className={styles.recValue}>
          {isRoot ? (
            <span className={styles.muted} data-testid="approver-root">
              Øverste godkendelseslinje
            </span>
          ) : shownId ? (
            <span className={styles.assigned} data-testid="approver-assigned">
              <span className={styles.assignedName}>{shownName ?? shownId}</span>
              {/* S86 — info-blue away annotation: shown only while the displayed
                  approver is still the context-supplied one (no in-session
                  reassign), since the away name is keyed to THAT approver. */}
              {approverAwayVikarName && localApproverId === undefined && mode === 'edit' && (
                <em className={styles.apprVikar} data-testid="approver-away">
                  {' '}· pt. {approverAwayVikarName} (vikar)
                </em>
              )}
              <button
                type="button"
                ref={changeRef}
                className={styles.link}
                onClick={() => setPickerOpen(true)}
                disabled={disabled || busy}
                data-testid="approver-change"
              >
                Skift
              </button>
              <button
                type="button"
                className={styles.linkDanger}
                onClick={handleRemove}
                disabled={disabled || busy}
                data-testid="approver-remove"
              >
                Fjern
              </button>
            </span>
          ) : (
            <button
              type="button"
              className={styles.assignEmpty}
              onClick={() => setPickerOpen(true)}
              disabled={disabled || busy}
              data-testid="approver-assign"
            >
              + Tildel godkender
            </button>
          )}
        </span>
      </div>

      {/* S124 / TASK-12401 — why the field looks like this. Rendered OUTSIDE the row so it
          never competes with the "Skift"/"Fjern" controls for horizontal space. */}
      {notice && (
        <span className={styles.apprNotice} data-testid="approver-notice">
          {notice}
        </span>
      )}

      {mode === 'edit' && (
        <StartTooEarlyNotice
          refusal={refused && { ...refused, approverName: refused.displayName }}
          announce={!onTooEarly}
          busy={disabled || busy}
          onChoose={(from) => refused && void handlePick(refused.userId, refused.displayName, from)}
        />
      )}

      <PersonPickerDialog
        open={pickerOpen}
        title={`Vælg godkender for ${personName || 'medarbejder'}`}
        currentId={shownId}
        forbidden={forbidden}
        excludeEmployeeId={mode === 'edit' ? employeeId : undefined}
        organisationId={organisationId}
        onPick={handlePick}
        onClose={() => {
          setPickerOpen(false)
          onPickerDismiss?.()
        }}
      />
    </section>
  )
}

// SPRINT-109 / TASK-10901 (Enhedsspor Phase 3b-2b) — the Person create/edit drawer
// on the merged "Organisation & medarbejdere" admin page.
//
// REUSE, do not re-derive: this wraps the PROVEN editPerson cores —
// StamdataSection (Navn/E-mail/Organisation/Overenskomst), ProfileSection +
// EntitlementSection (HR-gated), and LifecycleSections (the ApproverSection =
// "Nærmeste leder" + VikarSection = "Vikar ved fravær" + DangerSection = Slet).
// The approver/vikar PersonPicker searches SERVER-side (scope-filtered) and
// LifecycleSections self-resolves the current approver/lineETag/vikar in edit
// mode, so the drawer needs NEITHER the merged roster shape for candidates NOR
// cycle-prevention — the host just hands it the fetched `user` (for the edit etag)
// + a tree-derived lifecycle context.
//
// What S109 ADDS on top of the reuse: the design §3 unit fields — **Placering**
// (the unit Select, derived from the S106 forest for the chosen Organisation,
// incl. null = directly under the Organisation; RELOADED when the Organisation
// changes), the **apex** ("Øverste leder — ingen overordnet") toggle, and the
// **promote** ("Er leder af <unit>") checkbox — plus the load-bearing 4-case
// PLACEMENT routing on save (usePlacement, TASK-10902). The reused useEditPerson
// only sends primaryOrgId; usePlacement layers the unit-assign / transfer / the
// version-threading / the move-then-promote ordering on top.

import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { Alert, Checkbox, Drawer, ReadFailed } from '../../../components/ui'
import { useOpeningToast } from '../editPerson/useOpeningToast'
import { useAuth } from '../../../contexts/AuthContext'
import { useEntitlementEligibility } from '../../../hooks/useEntitlementEligibility'
import { usePlacement } from '../../../hooks/usePlacement'
import type { EditLiveState } from '../../../hooks/useEditPerson'
import { useCalendarToday } from '../../../contexts/CalendarContext'
import type { Organization, WithEtag, User } from '../../../hooks/useAdmin'
import type { ForestMaoNode } from '../../../hooks/useForest'
import { fetchEmployeeProfileState, type EmployeeProfileSnapshot, type ProfileRead } from '../editPerson/employeeProfileApi'
import { StamdataSection } from '../editPerson/StamdataSection'
import { ProfileSection } from '../editPerson/ProfileSection'
import { EntitlementSection, type EntitlementRead } from '../editPerson/EntitlementSection'
import { FlexCapExceptionSection } from '../editPerson/FlexCapExceptionSection'
import { HrFactsSection } from '../editPerson/HrFactsSection'
import { LifecycleSections, type LifecycleContext } from '../editPerson/LifecycleSections'
import { createMessage, editMessage, type SaveNames } from '../editPerson/saveMessages'
import { ScheduledChangeNotice } from '../editPerson/ScheduledChangeNotice'
import { EffectiveDatePicker, relateToScheduled, type ScheduleRelation } from '../editPerson/EffectiveDatePicker'
import {
  isHrCapable,
  INITIAL_SECTION_SAVE,
  type StamdataFields,
  type ProfileFields,
  type EntitlementFields,
  type CreateCredentials,
} from '../editPerson/types'
import { unitOptionsForOrg } from './personDrawerData'
import styles from '../EditPersonDrawer.module.css'

interface PersonDrawerProps {
  open: boolean
  /** Edit mode — the fetched user (carries the users-row version for If-Match).
      null/undefined = CREATE. */
  user?: WithEtag<User> | null
  /** The Organisation option source (derived from the forest by the host). */
  organizations: Organization[]
  /** The S106 forest — the Placering (unit) option source. */
  forest: ForestMaoNode[]
  /** Create — the Organisation to pre-select. */
  defaultOrgId?: string
  /** Create — the unit to pre-select as Placering (the "+ Medarbejder" was
      clicked on a unit). Edit ignores this (it uses `currentUnitId`). */
  defaultUnitId?: string | null
  /** Edit — the person's current unit (null = Organisation-homed). */
  currentUnitId?: string | null
  /** Edit — does the person currently lead `currentUnitId`? (drives the promote
      checkbox's initial state + the demote decision). */
  isLeaderOfCurrentUnit?: boolean
  /** Edit — tree-derived lifecycle context (approver/vikar names + descendants). */
  lifecycleContext?: LifecycleContext
  /** True while the host is fetching the user for edit. */
  loading?: boolean
  onClose: () => void
  /** Fired after a successful save (or an in-place lifecycle mutation) so the host
      refetches the roster (+ forest). The arg is the affected Organisation id. */
  onSaved: (organisationId: string | null) => void
  /** The message of the half-stored save this opening follows; shown until the next save or close. */
  notice?: string
  /** Create — reads the organisations again, when the chosen one is not in the list. */
  onReloadOrganisations?: () => void | Promise<void>
  /** "Hent medarbejderen igen". Answers false when the lists could not be read. */
  onReopen?: (request: ReopenRequest) => Promise<boolean>
}

export interface ReopenRequest {
  userId: string
  name: string
  /** The person's Organisation at the opening first, then the one the save moved them to. */
  organisationIds: string[]
  notice: string
}

const EMPTY_STAMDATA: StamdataFields = {
  displayName: '',
  email: '',
  primaryOrgId: '',
  agreementCode: 'AC',
}
const EMPTY_PROFILE: ProfileFields = { partTimeFraction: '1.000', position: '' }
const EMPTY_ENTITLEMENT: EntitlementFields = {
  birthDate: '',
  employmentStartDate: '',
  childSickEligible: false,
}
const EMPTY_CREDS: CreateCredentials = { userId: '', username: '', password: '' }

export function PersonDrawer({
  open,
  user,
  organizations,
  forest,
  defaultOrgId,
  defaultUnitId,
  currentUnitId,
  isLeaderOfCurrentUnit = false,
  lifecycleContext,
  loading: hostLoading = false,
  onClose,
  onSaved,
  notice: openingNotice,
  onReopen,
  onReloadOrganisations,
}: PersonDrawerProps) {
  const isNew = !user
  const { toast, alive } = useOpeningToast(user?.displayName ?? '')
  const { role, user: authUser } = useAuth()
  const isHr = isHrCapable(role)

  const { savePlacement } = usePlacement()
  const { fetchBirthDate, fetchEmploymentStartDate, fetchChildSickEligibility } =
    useEntitlementEligibility()

  // ── form state ────────────────────────────────────────────────────────────────
  const [stamdata, setStamdata] = useState<StamdataFields>(EMPTY_STAMDATA)
  const [profile, setProfile] = useState<ProfileFields>(EMPTY_PROFILE)
  const [entitlement, setEntitlement] = useState<EntitlementFields>(EMPTY_ENTITLEMENT)
  const [creds, setCreds] = useState<CreateCredentials>(EMPTY_CREDS)
  // S109 — the unit fields.
  const [placementUnitId, setPlacementUnitId] = useState<string | null>(null)
  const [apex, setApex] = useState(false)
  const [promote, setPromote] = useState(false)
  // Create-mode draft approver (threaded into the atomic create POST).
  const [draftApproverId, setDraftApproverId] = useState<string | null>(null)
  const [draftApproverName, setDraftApproverName] = useState<string | null>(null)
  // S124 / TASK-12401 — set when an Organisation change DISCARDED a picked draft approver, so the
  // ApproverSection can explain the empty field. Cleared as soon as a new approver is picked.
  const [approverClearedByOrgChange, setApproverClearedByOrgChange] = useState(false)

  const [live, setLive] = useState<EditLiveState | null>(null)
  // What the profile read said when NO profile covers today ('none' with the server's options, or
  // 'unknown'); null when one does or nothing is loaded yet.
  const [noProfile, setNoProfile] = useState<ProfileRead | null>(null)
  // The profile form's create request is in flight: "Gem ændringer" waits (it names the version the create moves).
  const [createPending, setCreatePending] = useState(false)
  const [hydrating, setHydrating] = useState(false)
  const [formError, setFormError] = useState<string | null>(null)
  // A save that stored a part, or may have, is not retried in place: everything is locked until the
  // person is opened again (ruling 23).
  const [locked, setLocked] = useState(false)
  const [notice, setNotice] = useState(openingNotice ?? null)
  const [reopening, setReopening] = useState(false)
  const [listUnread, setListUnread] = useState(false)
  // "Lad også … gælde fra datoen": an unchanged value counts as changed (ruling 39).
  const [applyAgreement, setApplyAgreement] = useState(false)
  const [applyProfile, setApplyProfile] = useState(false)
  // The date the drawer opened with: a date left alone is no change, also past midnight.
  const openedDateRef = useRef('')
  const [saving, setSaving] = useState(false)
  // S141 / TASK-14107 — OQ-6 (a): "apply until the scheduled change" (default,
  // unchecked) vs "also carry this edit into it" — one choice per DATED field
  // that can carry a scheduled change (profile / agreement code). Reset on
  // every open so a stale choice from a previous edit never survives a reopen.
  const [profileCarryForward, setProfileCarryForward] = useState(false)
  const [agreementCarryForward, setAgreementCarryForward] = useState(false)
  // S142 / TASK-14209 (census rows 60-64) — owner ruling OQ-12 (2026-09-17): `todayIso()` (the
  // Europe/Copenhagen calendar day) threw if the runtime could not resolve that zone, deliberately
  // — a fallback to the browser's own zone would silently reinstate the exact UTC/browser-local
  // defect S142 removes. This drawer reads "today" in FOUR places within one render — the
  // effective-date default just below, the open-time reset, the create-mode hire-date pre-fill, and
  // the future/past classification further down — and previously called the (wrong) raw formula
  // directly in each. An uncaught throw in ANY of them blanks the WHOLE drawer (Name, e-mail,
  // Organisation, Placering, the approver section — everything), for a fault that has nothing to do
  // with most of those fields. Resolved ONCE per render, mirroring `MondayDatePicker.tsx` (the first
  // OQ-12 site), and reused everywhere below so all four agree with each other within the same
  // render pass, instead of independently risking disagreement.
  //
  // S143 / TASK-14313 (Step-7a review) — `todayIso()` read the DEVICE's clock (right zone, wrong
  // authority per ADR-042) and is deleted; `today` now comes from `useCalendarToday()`, the
  // server-confirmed day. The try/catch SURVIVES this migration rather than being deleted, but its
  // failure mode changed: `copenhagenToday()` threw for a runtime fact (no Europe/Copenhagen tz
  // data), which every browser this product supports actually ships, making that branch already
  // unreachable in practice. `useCalendarToday()` throws for a DIFFERENT reason — a missing
  // `CalendarContext` provider, a WIRING BUG, not a runtime fact — and is, if anything, LESS
  // reachable here: this drawer renders only inside `RequireAuth`'s subtree, which does not mount
  // its children until the calendar gate reaches `ready` (`CalendarContext.tsx`'s own doc comment).
  // So this catch is believed unreachable in the running app both before and after this change, for
  // two different reasons — kept, not deleted, exactly as the OQ-12 "disable the control, don't
  // blank the page" design intends, on the chance a future wiring change ever violates that
  // guarantee. The Danish message text below (about tz data) no longer precisely describes the one
  // failure that could still reach it, but rewriting it is a separate, non-clock-read decision this
  // task does not make on this drawer's behalf.
  //
  // S143 Step-7a CORRECTION — the sentence above claimed more than this code delivers, which is the
  // defect this whole sprint kept finding. **This catch cannot contain a missing-provider throw at
  // all.** `usePlacement()` at :114 runs first and reaches `useEditPerson`, which calls
  // `useCalendarToday()` outside any guard — so a missing provider throws there, before this line is
  // ever evaluated. The protection is not merely unreachable in practice; it is unreachable by
  // construction, and the "on the chance a future wiring change violates that guarantee" clause is
  // therefore false as written. It is kept anyway (it costs nothing and the OQ-12 shape is right),
  // but it is documented as ineffective rather than defensive. Making it real would mean hoisting
  // the guard above the hook calls that can throw first — a restructure, not a comment fix.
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

  // S141 / TASK-14111 — the effective-date picker. ONE date governs the whole
  // save (both the users PUT and the employee-profiles PUT below read it).
  // Requirement 1: the default is ALWAYS today, reset on every open exactly
  // like every other field — dating a change ahead is something HR must
  // deliberately choose on THIS open, never something that survives from a
  // previous edit or a stale render. `today ?? ''` (S142/OQ-12): an unresolvable
  // zone leaves this EMPTY rather than guessing — HR must then pick a date
  // explicitly, and the save stays blocked (see `dateBlockedReason` below)
  // until the zone resolves or the tab is reloaded on a capable runtime.
  const [effectiveFrom, setEffectiveFrom] = useState<string>(today ?? '')
  // SPRINT-END BLOCKER FIX (2026-09-14) — the baseline each of the two dated
  // field-groups was last RE-PRE-FILLED from (today's values, or an existing
  // scheduled change's values, per `relateToScheduled`), so the re-baseline
  // effects below can tell "HR never touched this since the last baseline
  // change" (→ follow the new baseline) apart from "HR deliberately edited
  // it" (→ leave their edit alone). `null` = no baseline applied yet (right
  // after open); the effects treat that as "apply unconditionally" instead
  // of comparing against a nonexistent previous value. Refs, not state: this
  // is bookkeeping for a comparison, not a value the render or the save reads.
  const profileBaselineRef = useRef<{ partTimeFraction: string; position: string } | null>(null)
  const agreementBaselineRef = useRef<string | null>(null)

  // The Placering options reload whenever the chosen Organisation changes (a unit
  // belongs to exactly one Organisation, so an org change invalidates the unit set).
  const placementOptions = useMemo(
    () => unitOptionsForOrg(forest, stamdata.primaryOrgId),
    [forest, stamdata.primaryOrgId],
  )

  // The field whose second read is out ("Prøv igen" on a field that was not read).
  const [retrying, setRetrying] = useState<EntitlementRead | null>(null)

  // Create: without the organisation's row there is no OK version to send, so "Opret" is not offered.
  const orgRow = organizations.find((o) => o.orgId === stamdata.primaryOrgId)
  const okVersion = orgRow?.okVersion
  const orgUnread = isNew && !okVersion
  const [reloadingOrgs, setReloadingOrgs] = useState(false)
  // The row was missing when the drawer opened, so its default agreement is still to be taken.
  const agreementUndefaultedRef = useRef(false)
  useEffect(() => {
    if (!agreementUndefaultedRef.current || !orgRow) return
    agreementUndefaultedRef.current = false
    setStamdata((s) => ({ ...s, agreementCode: orgRow.agreementCode }))
  }, [orgRow])
  const reloadOrganisations = async () => {
    setReloadingOrgs(true)
    await onReloadOrganisations?.()
    setReloadingOrgs(false)
  }

  // ── hydrate on open ─────────────────────────────────────────────────────────────
  useEffect(() => {
    if (!open) return
    let cancelled = false
    setFormError(null)
    setLocked(false)
    setApplyAgreement(false)
    setApplyProfile(false)
    openedDateRef.current = today ?? ''
    setDraftApproverId(null)
    setDraftApproverName(null)
    setProfileCarryForward(false)
    setAgreementCarryForward(false)
    // S142/OQ-12: `today` is the SAME zone-resolved (or null) value computed once at the top of
    // this render — reused rather than re-derived so an unresolvable zone can never disagree with
    // itself within the same open.
    setEffectiveFrom(today ?? '')
    // A stale baseline from a PREVIOUS edit session must never suppress the
    // first re-baseline of this one — null means "apply unconditionally".
    profileBaselineRef.current = null
    agreementBaselineRef.current = null

    if (isNew) {
      const orgId = defaultOrgId ?? organizations[0]?.orgId ?? ''
      agreementUndefaultedRef.current = !organizations.some((o) => o.orgId === orgId)
      setStamdata({
        ...EMPTY_STAMDATA,
        primaryOrgId: orgId,
        agreementCode: organizations.find((o) => o.orgId === orgId)?.agreementCode ?? 'AC',
      })
      setProfile(EMPTY_PROFILE)
      // SPRINT-140 / TASK-14007 (HRP-016) — pre-fill today, editable. An undated
      // create silently means "hired today" server-side (S137 ruling) and blocks
      // back-filling any registration from before the record existed; pre-filling
      // (rather than leaving it blank) makes that default visible and correctable
      // in the one place a backdated hire can be recorded at create time.
      // S142 / TASK-14209 (census rows 60-64) — was the raw UTC formula; now the Copenhagen day
      // (`today`, computed once at the top of this render). S142/OQ-12: when the zone cannot be
      // resolved (`today === null`), this pre-fill is left BLANK rather than guessed — the field
      // stays optional and editable either way, and an omitted value still means "hired today"
      // per the S137 ruling, resolved correctly SERVER-side regardless of what the browser could
      // determine (the backend's own S142 waves 1-2 already moved to the Copenhagen day).
      setEntitlement({ ...EMPTY_ENTITLEMENT, employmentStartDate: today ?? '' })
      setCreds(EMPTY_CREDS)
      setPlacementUnitId(defaultUnitId ?? null)
      setApex(false)
      setPromote(false)
      setLive(null)
      return
    }

    const target = user as WithEtag<User>
    setStamdata({
      displayName: target.displayName,
      email: target.email ?? '',
      primaryOrgId: target.primaryOrgId,
      agreementCode: target.agreementCode,
    })
    // QUAL-207 — the agreement code's form value is published HERE, so its baseline is seeded
    // here too (not in `hydrate()`), keeping value and baseline in step for every person opened.
    agreementBaselineRef.current = target.agreementCode
    setProfile(EMPTY_PROFILE)
    setNoProfile(null)
    setCreatePending(false)
    setEntitlement(EMPTY_ENTITLEMENT)
    setPlacementUnitId(currentUnitId ?? null)
    setApex(lifecycleContext?.isRoot ?? false)
    setPromote(isLeaderOfCurrentUnit)
    setHydrating(true)

    async function hydrate() {
      try {
        const [profileRead, dob, employmentStart, elig] = await Promise.all([
          isHr
            ? fetchEmployeeProfileState(target.userId).catch((): ProfileRead => ({ kind: 'unknown' }))
            : Promise.resolve(null),
          isHr ? fetchBirthDate(target.userId).catch(() => null) : Promise.resolve(null),
          isHr ? fetchEmploymentStartDate(target.userId).catch(() => null) : Promise.resolve(null),
          isHr ? fetchChildSickEligibility(target.userId).catch(() => null) : Promise.resolve(null),
        ])
        if (cancelled) return
        const profileSnap = profileRead?.kind === 'profile' ? profileRead.snapshot : null
        setNoProfile(profileRead !== null && profileRead.kind !== 'profile' ? profileRead : null)
        if (profileSnap) {
          setProfile({
            partTimeFraction: profileSnap.partTimeFraction.toFixed(3),
            position: profileSnap.position ?? '',
          })
        }
        // QUAL-207 — seed the re-baseline bookkeeping IN THE SAME RENDER that publishes the loaded
        // values. The re-baseline effects below run later (passive), and an edit delivered in the
        // gap used to meet `baselineRef === null` ("apply unconditionally") and be overwritten.
        // Seeding the TODAY baseline here means the effects' first run compares against the real
        // loaded value instead: an untouched field still follows a 'covers' target, an edited one
        // is left alone. (`null` now only ever means "nothing loaded yet".)
        if (profileSnap) {
          profileBaselineRef.current = {
            partTimeFraction: profileSnap.partTimeFraction.toFixed(3),
            position: profileSnap.position ?? '',
          }
        }
        setEntitlement({
          birthDate: dob?.birthDate ?? '',
          employmentStartDate: employmentStart?.employmentStartDate ?? '',
          childSickEligible: elig?.eligible ?? false,
        })
        setLive({
          user: { ...target, etag: `"${target.version}"`, version: target.version },
          profile: profileSnap,
          birthDateVersion: dob?.version ?? null,
          birthDateInitial: dob?.birthDate ?? '',
          employmentStartVersion: employmentStart?.version ?? null,
          employmentStartInitial: employmentStart?.employmentStartDate ?? '',
          childSickRowExists: elig?.rowExists ?? false,
          childSickVersion: elig?.version ?? null,
          childSickInitial: elig?.eligible ?? null,
        })
      } catch (err) {
        if (!cancelled) setFormError(err instanceof Error ? err.message : String(err))
      } finally {
        if (!cancelled) setHydrating(false)
      }
    }
    void hydrate()
    return () => {
      cancelled = true
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, user])

  // The profile was re-created by the section's own form: it is now the live profile, and its 200 carries the
  // employee's new one version token, which the next "Gem ændringer" must name (else it answers 412).
  const onProfileCreated = useCallback((snapshot: EmployeeProfileSnapshot) => {
    const fields = { partTimeFraction: snapshot.partTimeFraction.toFixed(3), position: snapshot.position ?? '' }
    setProfile(fields)
    profileBaselineRef.current = fields
    setNoProfile(null)
    setLive((l) =>
      l ? { ...l, profile: snapshot, user: { ...l.user, etag: snapshot.etag, version: snapshot.version } } : l,
    )
    toast({ title: 'Profilen er oprettet.', variant: 'success' })
  }, [toast])

  // A profile answer that came after this opening was gone: the person's lists are read again.
  const onLateCreate = (message: string, ok: boolean) => {
    if (alive.current) return
    toast({ title: message, variant: ok ? 'success' : 'error' })
    onSaved(user?.primaryOrgId ?? null)
  }

  // An earlier opening's answer closes nothing.
  const closeThisOpening = () => {
    if (alive.current) onClose()
  }

  // Reads one field again. Only that field and its own start value and version move: the person's
  // version never moves by a read, so a change made by somebody else is still refused at the save.
  const retryRead = async (field: EntitlementRead) => {
    if (!user) return
    setRetrying(field)
    try {
      if (field === 'birthDate') {
        const read = await fetchBirthDate(user.userId)
        const value = read.birthDate ?? ''
        setEntitlement((e) => ({ ...e, birthDate: value }))
        setLive((l) => l && { ...l, birthDateVersion: read.version, birthDateInitial: value })
      } else if (field === 'employmentStartDate') {
        const read = await fetchEmploymentStartDate(user.userId)
        const value = read.employmentStartDate ?? ''
        setEntitlement((e) => ({ ...e, employmentStartDate: value }))
        setLive((l) => l && { ...l, employmentStartVersion: read.version, employmentStartInitial: value })
      } else {
        const read = await fetchChildSickEligibility(user.userId)
        setEntitlement((e) => ({ ...e, childSickEligible: read.eligible }))
        setLive(
          (l) =>
            l && { ...l, childSickRowExists: read.rowExists, childSickVersion: read.version, childSickInitial: read.eligible },
        )
      }
    } catch {
      // The field stays unread and says so.
    } finally {
      setRetrying(null)
    }
  }

  const patchStamdata = useCallback((patch: Partial<StamdataFields>) => {
    // A choice made here is not overwritten by a late default.
    if (patch.agreementCode !== undefined || patch.primaryOrgId !== undefined) agreementUndefaultedRef.current = false
    setStamdata((s) => {
      const next = { ...s, ...patch }
      // When the Organisation changes the Placering set is invalid → reset to
      // org-home + clear the promote (a unit in the old org is gone).
      if (patch.primaryOrgId && patch.primaryOrgId !== s.primaryOrgId) {
        setPlacementUnitId(null)
        setPromote(false)
        // S124 / TASK-12401 — a DRAFT approver picked under the OLD Organisation is now invalid:
        // the create POST same-Organisation-validates the edge (AdminEndpoints.cs:1180) and would
        // 400. Clear it for the same reason Placering resets, and flag it so the section can say
        // WHY it emptied — a silently-cleared field reads as a bug.
        // Read the current value OUTSIDE the updater: React may invoke an updater twice, and a
        // conditional side effect in there would be impure (the discipline StrukturPanel.revealSubtree
        // already documents). `draftApproverId` is therefore a DEPENDENCY of this callback — without
        // it the closure goes stale and the notice never fires.
        if (draftApproverId !== null) setApproverClearedByOrgChange(true)
        setDraftApproverId(null)
        setDraftApproverName(null)
        // Adopt the new org's default agreement (mirrors the create defaulting). Back to the
        // person's own organisation is no change: their own code, unit and leadership return.
        if (user && patch.primaryOrgId === user.primaryOrgId) {
          next.agreementCode = agreementBaselineRef.current ?? user.agreementCode
          setPlacementUnitId(currentUnitId ?? null)
          setPromote(isLeaderOfCurrentUnit)
        } else {
          const ag = organizations.find((o) => o.orgId === patch.primaryOrgId)?.agreementCode
          if (ag) next.agreementCode = ag
        }
      }
      return next
    })
  }, [organizations, draftApproverId, user, currentUnitId, isLeaderOfCurrentUnit])
  // Reads the profile alone. As with the other fields, the person's version does not move.
  const [retryingProfile, setRetryingProfile] = useState(false)
  const retryProfile = async () => {
    if (!user) return
    setRetryingProfile(true)
    const read = await fetchEmployeeProfileState(user.userId).catch((): ProfileRead => ({ kind: 'unknown' }))
    if (read.kind === 'profile') {
      const fields = {
        partTimeFraction: read.snapshot.partTimeFraction.toFixed(3),
        position: read.snapshot.position ?? '',
      }
      setProfile(fields)
      profileBaselineRef.current = fields
      setNoProfile(null)
      setLive((l) => l && { ...l, profile: read.snapshot })
    } else {
      setNoProfile(read)
    }
    setRetryingProfile(false)
  }

  const patchProfile = useCallback((patch: Partial<ProfileFields>) => {
    setProfile((p) => ({ ...p, ...patch }))
  }, [])
  const patchEntitlement = useCallback((patch: Partial<EntitlementFields>) => {
    setEntitlement((e) => ({ ...e, ...patch }))
  }, [])
  const onChildSickToggle = useCallback((next: boolean) => {
    setEntitlement((e) => ({ ...e, childSickEligible: next }))
  }, [])

  const orgChanged = !isNew && !!user && stamdata.primaryOrgId !== user.primaryOrgId

  // S124 / TASK-12401 — one line explaining the approver field's Organisation coupling, so
  // neither behaviour reads as a bug. CREATE: the pick was DISCARDED by an org change. EDIT: the
  // picker still searches the PERSISTED org while an unsaved transfer is pending, so the person
  // list will not match the Organisation shown above it.
  const approverNotice = isNew
    ? approverClearedByOrgChange
      ? 'Godkenderen blev ryddet, fordi organisationen blev ændret.'
      : null
    : orgChanged
      ? 'Godkendere søges stadig i den nuværende organisation, indtil overflytningen er gemt.'
      : null
  const unitChanged = !isNew && placementUnitId !== (currentUnitId ?? null)
  const placementOrgId = stamdata.primaryOrgId || null

  // S141 / TASK-14107 — B0 (visibility) + OQ-6 (a) (the edit prompt). Both
  // read straight off the SAME payload the drawer already hydrated (`live`) —
  // no second call (B0 forbids that bolt-on shape). `scheduled`/
  // `scheduledAgreementCode` are `null` when nothing is scheduled, so these
  // are `null` too in that case and nothing renders.
  const scheduledProfile = live?.profile?.scheduled ?? null
  const scheduledAgreement = live?.user.scheduledAgreementCode ?? null
  // Dirty = the value HR is about to SEND differs from what a fresh open
  // hydrated (mirrors exactly what `useEditPerson.saveEdit` sends, so the
  // OQ-6 choice appears precisely when it would matter).
  const profileScheduledSummary = scheduledProfile
    ? `Deltidsfraktion ${scheduledProfile.partTimeFraction.toFixed(3).replace('.', ',')}${
        scheduledProfile.position ? ` · ${scheduledProfile.position}` : ''
      }`
    : ''
  const agreementScheduledSummary = scheduledAgreement ? `Overenskomst ${scheduledAgreement.agreementCode}` : ''

  // S141 / TASK-14111 — `today` (computed once at the top of this render, S142/OQ-12) is reused
  // here rather than re-derived, so the picker's "is this future?" check and the
  // ScheduledChangeNotice wording below can never disagree with each other even if the drawer sits
  // open across a Copenhagen midnight. `undefined` here (the write IS dated today) is exactly the
  // value ScheduledChangeNotice's `writeEffectiveFrom` prop treats as "keep the previous 'gemmer du
  // nu' wording". `today === null` (zone unresolvable) is NEVER treated as "dated today" — that
  // would be guessing an agreement with a day we do not actually know — so it falls through to the
  // dated ("gemmer du med virkning fra …") wording instead, which is the honest default.
  const writeEffectiveFrom = today !== null && effectiveFrom === today ? undefined : effectiveFrom

  // SPRINT-END BLOCKER FIX (2026-09-14, coordinator-verified) — relate the
  // PICKED date to each of the two scheduled changes' own intervals. This is
  // the classification the picker was missing entirely: it let HR date a
  // write to fall INSIDE an existing scheduled change's interval while the
  // form still showed TODAY's values, so an untouched field sent today's
  // stale values dated into the scheduled interval — which the backend
  // (correctly comparing against the row that actually covers that date)
  // read as a genuine change and wrote forward, silently reverting the
  // colleague's scheduled decision. See `EffectiveDatePicker.tsx`'s
  // `relateToScheduled` doc for exactly what each relation means.
  const profileRelation: ScheduleRelation = relateToScheduled(scheduledProfile, effectiveFrom)
  const agreementRelation: ScheduleRelation = relateToScheduled(scheduledAgreement, effectiveFrom)

  // What the two dated field groups were filled with: the opening's values, or the planned ones when
  // the date falls inside the planned change. "Changed" is judged against these.
  const filledAgreement =
    agreementRelation === 'covers' && scheduledAgreement
      ? scheduledAgreement.agreementCode
      : (live?.user.agreementCode ?? '')
  const filledProfile =
    profileRelation === 'covers' && scheduledProfile
      ? { partTimeFraction: scheduledProfile.partTimeFraction.toFixed(3), position: scheduledProfile.position ?? '' }
      : {
          partTimeFraction: live?.profile?.partTimeFraction.toFixed(3) ?? '',
          position: live?.profile?.position ?? '',
        }
  const agreementUnchanged = stamdata.agreementCode === filledAgreement
  const profileUnchanged =
    Number(profile.partTimeFraction) === Number(filledProfile.partTimeFraction) &&
    profile.position.trim() === filledProfile.position.trim()

  // The two ticks, only for a date earlier than today and only while the value is unchanged.
  const isSelf = !isNew && authUser != null && authUser.employeeId === user?.userId
  const earlier = !isNew && !!live && !isSelf && today !== null && effectiveFrom !== '' && effectiveFrom < today
  const agreementTickOffered = earlier && agreementUnchanged
  const profileTickOffered = earlier && isHr && !!live?.profile && profileUnchanged
  const agreementDirty = !isNew && !!live && (!agreementUnchanged || (agreementTickOffered && applyAgreement))
  const profileDirty = !!live?.profile && (!profileUnchanged || (profileTickOffered && applyProfile))
  // The planned-change tick is offered when the value is changed and the date lies before it.
  const agreementCarryOffered = !!scheduledAgreement && agreementRelation === 'before' && agreementDirty
  const profileCarryOffered = !!scheduledProfile && profileRelation === 'before' && profileDirty

  // A tick that is no longer offered is cleared (ruling 45).
  useEffect(() => {
    if (!agreementTickOffered) setApplyAgreement(false)
    if (!profileTickOffered) setApplyProfile(false)
    if (!agreementCarryOffered) setAgreementCarryForward(false)
    if (!profileCarryOffered) setProfileCarryForward(false)
  }, [agreementTickOffered, profileTickOffered, agreementCarryOffered, profileCarryOffered])

  // 'covers' — re-baseline the profile fields FROM the scheduled row, so a
  // field HR never touches sends the SCHEDULED value back (a genuine no-op)
  // instead of today's stale one. Per-field tracking via `profileBaselineRef`:
  // a field is only re-baselined while it still equals the PREVIOUS
  // baseline — the moment HR deliberately edits it away from that, this
  // effect leaves the edit alone rather than clobbering it on a later date
  // change. Does NOT fire on every keystroke: its deps are the RELATION
  // (a string, unchanged by typing) and `live.profile` (unchanged by
  // typing), not the `profile` form state itself.
  useEffect(() => {
    if (isNew || !isHr || !live?.profile) return
    const target =
      profileRelation === 'covers' && scheduledProfile
        ? { partTimeFraction: scheduledProfile.partTimeFraction.toFixed(3), position: scheduledProfile.position ?? '' }
        : { partTimeFraction: live.profile.partTimeFraction.toFixed(3), position: live.profile.position ?? '' }
    const prev = profileBaselineRef.current
    setProfile((p) => ({
      partTimeFraction:
        prev === null || p.partTimeFraction === prev.partTimeFraction ? target.partTimeFraction : p.partTimeFraction,
      position: prev === null || (p.position.trim() || null) === (prev.position || null) ? target.position : p.position,
    }))
    profileBaselineRef.current = target
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [isNew, isHr, live?.profile, profileRelation, scheduledProfile])

  // Same re-baseline, for the AGREEMENT CODE (bundled into `stamdata`, not
  // HR-gated). `live?.user.agreementCode` (today's value), not the whole
  // `live` object, so this does not refire on unrelated `live` updates.
  useEffect(() => {
    if (isNew || !live) return
    const target =
      agreementRelation === 'covers' && scheduledAgreement ? scheduledAgreement.agreementCode : live.user.agreementCode
    const prev = agreementBaselineRef.current
    setStamdata((s) => ({
      ...s,
      agreementCode: prev === null || s.agreementCode === prev ? target : s.agreementCode,
    }))
    agreementBaselineRef.current = target
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [isNew, live?.user.agreementCode, agreementRelation, scheduledAgreement])

  // 'beyond' — refuse rather than guess: a further row must exist past the
  // scheduled change's own end and this payload (one hop ahead only) does
  // not carry it. Blocks the WHOLE save (one submit covers both writes)
  // rather than letting one dimension proceed while the other is unsafe.
  //
  // S142 / TASK-14209 — OQ-12: an unresolvable Copenhagen zone (`zoneError`) blocks the save the
  // SAME way, but ONLY in edit mode, where this drawer actually depends on "today" for a required
  // value (the effective-date default). Create mode's own use of `today` (the hire-date pre-fill)
  // is optional and already left blank rather than guessed — see the "open" effect above — so it
  // has nothing that needs blocking, and gating it here too would needlessly refuse a create the
  // zone problem never actually touches.
  const dateBlockedReason: string | null =
    !isNew && zoneError !== null
      ? zoneError
      : orgChanged && today !== null && effectiveFrom > today
        ? 'En flytning til en anden organisation kan kun gælde fra i dag eller en tidligere dato. Vælg dags dato eller en tidligere dato.'
      : profileRelation === 'beyond' && agreementRelation === 'beyond'
        ? 'Denne dato ligger efter både den planlagte ændring af deltid/stilling og den planlagte overenskomstændring. Hvad der gælder derefter, er ikke vist her — vælg en tidligere dato.'
        : profileRelation === 'beyond'
          ? 'Denne dato ligger efter den planlagte ændring af deltid/stilling. Hvad der gælder derefter, er ikke vist her — vælg en tidligere dato.'
          : agreementRelation === 'beyond'
            ? 'Denne dato ligger efter den planlagte overenskomstændring. Hvad der gælder derefter, er ikke vist her — vælg en tidligere dato.'
            : null

  // 'covers' — an advisory note the picker itself cannot phrase (it doesn't
  // know about either scheduled change): names which field(s) were just
  // re-baselined and what leaving vs. editing them now does.
  const coversFields = [
    profileRelation === 'covers' ? 'deltid/stilling' : null,
    agreementRelation === 'covers' ? 'overenskomstkoden' : null,
  ].filter((f): f is string => f !== null)
  const coversScheduledNote =
    coversFields.length > 0
      ? `Denne dato ligger inden for en allerede planlagt ændring af ${coversFields.join(' og ')}. Felterne herunder er derfor forudfyldt med de planlagte værdier — retter du et felt, erstatter din nye værdi den planlagte ændring fra denne dato; lader du det stå, bevares den planlagte værdi.`
      : null

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (createPending || locked || orgUnread) return
    setFormError(null)
    setNotice(null)
    setSaving(true)
    try {
      if (isNew) {
        const result = await savePlacement({
          mode: 'create',
          createBody: {
            userId: creds.userId,
            username: creds.username,
            password: creds.password,
            displayName: stamdata.displayName,
            email: stamdata.email || undefined,
            primaryOrgId: stamdata.primaryOrgId,
            agreementCode: stamdata.agreementCode,
            okVersion: okVersion!,
            // apex → no approver; else the draft approver plants the PRIMARY edge
            // in the same create tx (S74 R9 atomic create+assign).
            approverId: apex ? undefined : draftApproverId ?? undefined,
            // SPRINT-140 / TASK-14007 (HRP-016) — sent as EmploymentStartDate;
            // omitted (blank) falls through to the backend's own today-default.
            employmentStartDate: entitlement.employmentStartDate || undefined,
          },
          targetUnitId: placementUnitId,
          designateUnitId: promote && placementUnitId ? placementUnitId : null,
        })
        if (result.verdict === 'stored') {
          toast({ title: 'Oprettet', description: 'Medarbejder oprettet', variant: 'success' })
          onSaved(placementOrgId)
          closeThisOpening()
          return
        }
        const text = createMessage(result.steps, result.verdict, result.error, placementLabel)
        // The person exists: the list is read, and "Opret" cannot be pressed again.
        const exists = result.steps.some((s) => s.field === 'created' && s.outcome === 'stored')
        if (alive.current) {
          setFormError(text)
          setLocked(exists)
        } else {
          toast({ title: text, variant: 'error' })
        }
        if (exists || !alive.current) onSaved(placementOrgId)
        return
      }

      if (!live || !user) return
      // SPRINT-END BLOCKER FIX — defensive, in-depth: the submit button is
      // already disabled while `dateBlockedReason` holds, but this guard
      // means a re-render race can never smuggle the save through anyway.
      if (dateBlockedReason) {
        setFormError(dateBlockedReason)
        return
      }
      // Promote/demote decisions. After an Org change or a unit change the person is
      // NOT a leader of the resulting unit (the transfer/move strips leadership), so
      // a checked promote always designates; an unchanged unit keys off the current
      // leadership flag.
      const alreadyLeaderOfResultUnit =
        !orgChanged && !unitChanged && isLeaderOfCurrentUnit
      const designateUnitId =
        promote && placementUnitId && !alreadyLeaderOfResultUnit ? placementUnitId : null
      const removeLeaderUnitId =
        !promote && isLeaderOfCurrentUnit && !unitChanged && !orgChanged
          ? currentUnitId ?? null
          : null

      const result = await savePlacement({
        mode: 'edit',
        userId: user.userId,
        editInput: {
          stamdata,
          profile,
          entitlement,
          isHr,
          filled: {
            agreementCode: filledAgreement,
            ...(live.profile ? filledProfile : {}),
          },
          applyAgreement: agreementTickOffered && applyAgreement,
          applyProfile: profileTickOffered && applyProfile,
          // S141 / OQ-6 (a) — only meaningful (and only sent) when a
          // scheduled change actually exists for that field; the backend
          // otherwise ignores the flag anyway, but omitting it keeps a plain
          // save free of a field with no effect.
          ...(scheduledAgreement !== null
            ? { stamdataCarryForward: agreementCarryOffered && agreementCarryForward }
            : {}),
          ...(scheduledProfile !== null
            ? { profileCarryForward: profileCarryOffered && profileCarryForward }
            : {}),
          // S141 / TASK-14111 — the effective-date picker's value; governs
          // BOTH of this save's dated writes (see useEditPerson.saveEdit).
          effectiveFrom,
        },
        live,
        orgChanged,
        targetUnitId: placementUnitId,
        unitChanged,
        designateUnitId,
        removeLeaderUnitId,
      })
      // A transfer also leaves the SOURCE Organisation's cached roster stale.
      const readLists = () => {
        onSaved(placementOrgId)
        if (orgChanged && user.primaryOrgId && user.primaryOrgId !== placementOrgId) {
          onSaved(user.primaryOrgId)
        }
      }
      if (result.verdict === 'stored') {
        toast({ title: 'Gemt', description: 'Medarbejder opdateret', variant: 'success' })
        readLists()
        closeThisOpening()
        return
      }
      const names: SaveNames = {
        unit: (unitId) =>
          unitOptionsForOrg(forest, stamdata.primaryOrgId).find((o) => o.unitId === unitId)?.name ?? 'enheden',
        organisation: (orgId) => organizations.find((o) => o.orgId === orgId)?.orgName ?? orgId,
      }
      const text = editMessage(
        result.steps,
        result.verdict,
        result.error,
        effectiveFrom !== openedDateRef.current,
        names,
      )
      if (alive.current) {
        setFormError(text)
        setLocked(result.verdict !== 'nothing')
      } else {
        toast({ title: text, variant: 'error' })
      }
      // Something was, or may have been, stored: the lists are read again.
      if (result.verdict !== 'nothing' || !alive.current) readLists()
    } finally {
      setSaving(false)
    }
  }

  const reopen = async () => {
    if (!onReopen || formError === null) return
    setReopening(true)
    setListUnread(false)
    const organisationIds = [...new Set([user?.primaryOrgId ?? stamdata.primaryOrgId, stamdata.primaryOrgId])]
    const read = await onReopen({
      userId: user?.userId ?? creds.userId,
      name: user?.displayName ?? stamdata.displayName,
      organisationIds,
      notice: formError,
    })
    if (!alive.current) return
    setReopening(false)
    setListUnread(!read)
  }

  // S109 Step-7a (both lenses): the apex toggle is a CREATE-time concept (apex ⇒ no
  // approverId in the POST). In EDIT mode it must NOT drive the ApproverSection's read-only
  // "Øverste godkendelseslinje" view — that hid the "Fjern" control AND `Gem` never removed
  // the edge (a silent no-op + a dead-end). In edit, isRoot=false so the ApproverSection
  // self-resolves and always exposes the real assign / Skift / Fjern controls (Fjern is how
  // you demote-to-apex; the assign control is how you give an apex person an approver).
  const effectiveContext: LifecycleContext = { ...lifecycleContext, isRoot: isNew ? apex : false }

  const placementLabel =
    placementOptions.find((o) => o.unitId === placementUnitId)?.name ?? 'enheden'
  const title = isNew ? 'Opret medarbejder' : `Redigér ${user?.displayName ?? ''}`.trim()
  const submitLabel = isNew ? 'Opret medarbejder' : 'Gem ændringer'
  const waiting = saving || hostLoading || hydrating
  const busy = waiting || locked
  // The drawer's person is the logged-in user: the server refuses a self actor these changes,
  // so the inputs it refuses are locked and one note says why. Presentation only; the server
  // stays the authority. Edit mode only (a create has no person yet).
  const selfLockNoteId = isSelf ? 'pd-self-lock-note' : undefined

  return (
    <Drawer open={open} onClose={onClose} ariaLabel={title}>
      <form className={styles.drawerForm} onSubmit={handleSubmit}>
        <div className={styles.header}>
          <div>
            <h2 className={styles.title} data-testid="person-drawer-title">
              {title}
            </h2>
            <div className={styles.subtitle}>{isNew ? 'Opret medarbejder' : 'Redigér medarbejder'}</div>
          </div>
          <button type="button" className={styles.closeBtn} onClick={onClose} aria-label="Luk">
            ✕
          </button>
        </div>

        <div className={styles.body}>
          {notice !== null && <Alert variant="warning">{notice}</Alert>}
          {isSelf && (
            <div id="pd-self-lock-note" data-testid="pd-self-lock-note">
              <Alert variant="info">
                Du kan ikke selv ændre de låste felter, fordi de har betydning for din egen løn eller dine rettigheder. Bed en anden HR-administrator om at gøre dette.
              </Alert>
            </div>
          )}

          {(hostLoading || hydrating) && (
            <div className={styles.loading} data-testid="person-drawer-loading">
              Indlæser...
            </div>
          )}

          {/* Create-only credentials — the backend REQUIRES username+password. */}
          {isNew && (
            <section className={styles.section} aria-labelledby="pd-creds-heading">
              <h3 id="pd-creds-heading" className={styles.sectionLabel}>
                Bruger
              </h3>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="pd-userId">
                  Bruger-ID <span className={styles.required}>*</span>
                </label>
                <input
                  className={styles.input}
                  id="pd-userId"
                  type="text"
                  required
                  value={creds.userId}
                  onChange={(e) => setCreds((c) => ({ ...c, userId: e.target.value }))}
                  placeholder="f.eks. EMP010"
                  disabled={locked}
                  data-testid="pd-create-user-id"
                />
              </div>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="pd-username">
                  Brugernavn <span className={styles.required}>*</span>
                </label>
                <input
                  className={styles.input}
                  id="pd-username"
                  type="text"
                  required
                  value={creds.username}
                  onChange={(e) => setCreds((c) => ({ ...c, username: e.target.value }))}
                  placeholder="Brugernavn"
                  disabled={locked}
                  data-testid="pd-create-username"
                />
              </div>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="pd-password">
                  Adgangskode <span className={styles.required}>*</span>
                </label>
                <input
                  className={styles.input}
                  id="pd-password"
                  type="password"
                  required
                  value={creds.password}
                  onChange={(e) => setCreds((c) => ({ ...c, password: e.target.value }))}
                  placeholder="Adgangskode"
                  disabled={locked}
                  data-testid="pd-create-password"
                />
              </div>
            </section>
          )}

          {orgUnread && (
            <ReadFailed what="Organisationer" busy={reloadingOrgs} onRetry={() => void reloadOrganisations()} />
          )}

          <StamdataSection
            fields={stamdata}
            onChange={patchStamdata}
            organizations={organizations}
            ownAgreementCode={user?.agreementCode}
            userId={isNew ? undefined : user?.userId}
            disabled={busy}
            selfLockNoteId={selfLockNoteId}
          />

          {/* S141 / TASK-14107 — B0: the agreement code is a SECOND dated field
              written on every save (bundled into the same users PUT as
              Navn/E-mail/Organisation above), so a scheduled change to it must be
              just as visible as one on the profile fields — otherwise the
              owner's own defect reappears one field over. */}
          {scheduledAgreement && (
            <ScheduledChangeNotice
              effectiveFrom={scheduledAgreement.effectiveFrom}
              summary={agreementScheduledSummary}
              // SPRINT-END BLOCKER FIX — OQ-6's apply-until / carry-forward
              // choice only makes sense in the 'before' relation (the write
              // TRUNCATES this scheduled row). In 'covers'/'beyond' the
              // checkbox is backend-inert (there is no bounded carry
              // target), so showing it would be misleading; `supersedes`
              // below explains the 'covers' case with an accurate sentence
              // instead.
              carryForward={
                agreementCarryOffered
                  ? { checked: agreementCarryForward, onChange: setAgreementCarryForward, disabled: busy || isSelf }
                  : undefined
              }
              supersedes={agreementRelation === 'covers' ? { writeEffectiveFrom: effectiveFrom } : undefined}
              writeEffectiveFrom={writeEffectiveFrom}
              selfLockNoteId={selfLockNoteId}
              testId="pd-agreement-scheduled"
            />
          )}

          {/* S141 / TASK-14111 — the effective-date picker. Governs the
              dated writes this drawer performs (the agreement-code field
              just above, the profile fields further down, and a move to
              another organisation, TASK-14820) — one HR decision for the
              whole save. Edit mode only: a brand-new
              person has no "existing value" for a scheduled change to
              apply against. */}
          {!isNew && (
            <EffectiveDatePicker
              value={effectiveFrom}
              onChange={setEffectiveFrom}
              today={today}
              max={orgChanged && today !== null ? today : undefined}
              disabled={busy || isSelf}
              blockedReason={dateBlockedReason}
              coversScheduledNote={coversScheduledNote}
              selfLockNoteId={selfLockNoteId}
            >
              {agreementTickOffered && (
                <div className={styles.checkboxRow}>
                  <Checkbox
                    id="pd-apply-agreement"
                    label="Lad også overenskomsten gælde fra datoen"
                    checked={applyAgreement}
                    onChange={(e) => setApplyAgreement(e.target.checked)}
                    disabled={busy}
                  />
                </div>
              )}
              {profileTickOffered && (
                <div className={styles.checkboxRow}>
                  <Checkbox
                    id="pd-apply-profile"
                    label="Lad også deltid og stilling gælde fra datoen"
                    checked={applyProfile}
                    onChange={(e) => setApplyProfile(e.target.checked)}
                    disabled={busy}
                  />
                </div>
              )}
              {earlier && isHr && profileDirty && (
                <p className={styles.helperText}>
                  Deltid og stilling gemmes sammen og gælder begge fra den valgte dato.
                </p>
              )}
            </EffectiveDatePicker>
          )}

          {/* S109 — Placering (the unit Select, reloaded on Organisation change). */}
          <section className={styles.section} aria-labelledby="pd-placement-heading">
            <h3 id="pd-placement-heading" className={styles.sectionLabel}>
              Placering
            </h3>
            <div className={styles.formField}>
              <label className={styles.formLabel} htmlFor="pd-placement">
                Enhed
              </label>
              <select
                className={styles.select}
                id="pd-placement"
                value={placementUnitId ?? ''}
                onChange={(e) => setPlacementUnitId(e.target.value || null)}
                disabled={busy}
                data-testid="pd-placement"
              >
                {placementOptions.map((o) => (
                  <option key={o.unitId ?? '__org__'} value={o.unitId ?? ''}>
                    {`${'  '.repeat(Math.max(0, o.depth - 1))}${o.name}`}
                  </option>
                ))}
              </select>
              <div className={styles.helperText}>
                Vælg enheden medarbejderen hører til, eller “Direkte under organisationen”.
              </div>
            </div>
          </section>

          {/* SPRINT-140 / TASK-14007 (HRP-016) — the create-only hire date. HR-gated
              like the edit-mode Entitlement section it mirrors (isHrCapable — in
              practice every actor who can reach this drawer already satisfies it,
              the page itself is LocalHR-floored, but the same gate is kept for
              consistency and defense-in-depth). Pre-filled with today (set at
              open, above) and editable — never leave it blank by construction, so
              a backdated hire is a deliberate choice rather than a silent default
              the admin never saw. */}
          {isNew && isHr && (
            <section className={styles.section} aria-labelledby="pd-employment-heading">
              <h3 id="pd-employment-heading" className={styles.sectionLabel}>
                Ansættelse
              </h3>
              <div className={styles.formField}>
                <label className={styles.formLabel} htmlFor="pd-employment-start">
                  Ansættelsesdato
                </label>
                <input
                  className={styles.input}
                  id="pd-employment-start"
                  type="date"
                  value={entitlement.employmentStartDate}
                  onChange={(e) => patchEntitlement({ employmentStartDate: e.target.value })}
                  disabled={busy}
                  data-testid="pd-employment-start"
                />
                <div className={styles.helperText}>
                  Forudfyldt med dagens dato. En udatert oprettelse betyder “ansat i dag” og forhindrer registrering af
                  noget, der ligger før — ret datoen her, hvis medarbejderen reelt er ansat tidligere.
                </div>
              </div>
            </section>
          )}

          {/* HR-gated sections — hidden for a non-HR actor + at create. */}
          {isHr && !isNew && (
            <>
              <ProfileSection
                fields={profile}
                onChange={patchProfile}
                hasProfile={live?.profile != null}
                saveState={INITIAL_SECTION_SAVE}
                disabled={busy}
                selfLockNoteId={selfLockNoteId}
                noProfile={noProfile}
                onRetry={() => void retryProfile()}
                retrying={retryingProfile}
                employeeId={user.userId}
                today={today}
                employmentStart={live?.employmentStartInitial ?? ''}
                onCreated={onProfileCreated}
                onLateCreate={onLateCreate}
                onPendingChange={setCreatePending}
              />

              {/* S141 / TASK-14107 — B0 + OQ-6 (a) for the profile fields
                  (partTimeFraction / position). Read straight off the profile
                  GET's `scheduled` member — no second call. */}
              {scheduledProfile && (
                <ScheduledChangeNotice
                  effectiveFrom={scheduledProfile.effectiveFrom}
                  summary={profileScheduledSummary}
                  // SPRINT-END BLOCKER FIX — see the agreement-code notice
                  // above for why this is gated on 'before' and paired with
                  // `supersedes`.
                  carryForward={
                    profileCarryOffered
                      ? { checked: profileCarryForward, onChange: setProfileCarryForward, disabled: busy || isSelf }
                      : undefined
                  }
                  supersedes={profileRelation === 'covers' ? { writeEffectiveFrom: effectiveFrom } : undefined}
                  writeEffectiveFrom={writeEffectiveFrom}
                  selfLockNoteId={selfLockNoteId}
                  testId="pd-profile-scheduled"
                />
              )}

              <EntitlementSection
                fields={entitlement}
                onChange={patchEntitlement}
                onChildSickToggle={onChildSickToggle}
                unread={{
                  birthDate: live !== null && live.birthDateVersion === null,
                  employmentStartDate: live !== null && live.employmentStartVersion === null,
                  childSick: live !== null && live.childSickInitial === null,
                }}
                retrying={retrying}
                onRetry={(field) => void retryRead(field)}
                birthDateSave={INITIAL_SECTION_SAVE}
                employmentStartSave={INITIAL_SECTION_SAVE}
                childSickSave={INITIAL_SECTION_SAVE}
                disabled={busy}
                selfLockNoteId={selfLockNoteId}
              />

              <HrFactsSection employeeId={user.userId} today={today} disabled={busy} selfLockNoteId={selfLockNoteId} />

              {/* S150 / TASK-15095 — HR's flex cap exception; not on the actor's own record. */}
              {!isSelf && <FlexCapExceptionSection key={user.userId} employeeId={user.userId} today={today} disabled={locked} />}
            </>
          )}

          {/* S109 — Ledelse: the apex + promote toggles. */}
          <section className={styles.section} aria-labelledby="pd-ledelse-heading">
            <h3 id="pd-ledelse-heading" className={styles.sectionLabel}>
              Ledelse
            </h3>
            {/* S109 Step-7a: apex is a CREATE-only toggle (no approverId in the POST). In
                EDIT mode it is omitted — approver-removal (→ apex) flows through the
                ApproverSection's "Fjern" so it is never a no-op or a hidden control. */}
            {isNew && (
              <label className={styles.checkboxRow}>
                <input
                  type="checkbox"
                  checked={apex}
                  onChange={(e) => setApex(e.target.checked)}
                  disabled={busy}
                  data-testid="pd-apex"
                />
                Øverste leder — ingen overordnet
              </label>
            )}
            <label className={styles.checkboxRow}>
              <input
                type="checkbox"
                checked={promote}
                onChange={(e) => setPromote(e.target.checked)}
                disabled={busy || placementUnitId === null}
                data-testid="pd-promote"
              />
              Er leder af {placementLabel}
            </label>
            {placementUnitId === null && (
              <div className={styles.helperText}>
                Vælg en enhed under Placering for at gøre medarbejderen til leder.
              </div>
            )}
          </section>

          {/* SPRINT-141 / TASK-14108 (termination screen) + TASK-14107 follow-up
              (owner-flagged gap: the screen existed but had no caller). A
              per-employee ACTION page, not a destination — it deliberately has
              no sidebar entry, so this link is the only way in. EDIT mode only
              (there is nobody to terminate at create). Deliberately does NOT
              reference the scheduled-change notices above: termination does
              NOT cancel a scheduled profile/agreement change (only deleting
              the profile does, a different action entirely) — the two are
              independent and this link says nothing that would imply otherwise. */}
          {!isNew && user && (
            <section className={styles.section} aria-labelledby="pd-termination-heading">
              <h3 id="pd-termination-heading" className={styles.sectionLabel}>
                Fratrædelse
              </h3>
              <p className={styles.helperText}>
                Registrér medarbejderens fratrædelsesdato på{' '}
                <Link to={`/admin/medarbejdere/${user.userId}/fratraedelse`} data-testid="pd-termination-link">
                  fratrædelsessiden
                </Link>
                .
              </p>
            </section>
          )}

          {/* Reused lifecycle cores: Nærmeste leder (ApproverSection) + Vikar ved
              fravær (VikarSection) + Slet (DangerSection). */}
          <LifecycleSections
            mode={isNew ? 'create' : 'edit'}
            employeeId={isNew ? undefined : user?.userId}
            personName={isNew ? stamdata.displayName : user?.displayName ?? ''}
            context={effectiveContext}
            // S124 / TASK-12401 — scope the pickers to the Organisation the SERVER will validate
            // the resulting edge against, which is NOT the same field in the two modes:
            //   • CREATE — the approver rides along in the create POST, which carries the DRAFT
            //     primaryOrgId and validates against it (AdminEndpoints.cs:1180) ⇒ the draft org.
            //   • EDIT — the assign is an IMMEDIATE POST /api/admin/reporting-lines that validates
            //     against the PERSISTED primary_org_id. A cross-Organisation transfer is a
            //     first-class flow here, so the select can be dirty; scoping to the draft would
            //     list the new org's people and then 400 on pick — reintroducing exactly the
            //     dishonest picker this task removes ⇒ the persisted org, until the save lands.
            organisationId={isNew ? stamdata.primaryOrgId || null : user?.primaryOrgId ?? null}
            approverNotice={approverNotice}
            draftApproverId={draftApproverId}
            draftApproverName={draftApproverName}
            onDraftApproverChange={(id, name) => {
              setDraftApproverId(id)
              setDraftApproverName(name)
              // The notice explained an EMPTY field; a fresh pick makes it stale.
              setApproverClearedByOrgChange(false)
            }}
            onMutated={() => onSaved(placementOrgId)}
            onPersonRemoved={() => {
              onSaved(placementOrgId)
              closeThisOpening()
            }}
            // S141 / TASK-14107 — B0: the danger section (DangerSection, "Fjern
            // medarbejder fra afgrænsning") shows this person's scheduled
            // change too, for awareness (see DangerSection's own doc comment).
            scheduledProfile={scheduledProfile ? { effectiveFrom: scheduledProfile.effectiveFrom, summary: profileScheduledSummary } : null}
            scheduledAgreement={scheduledAgreement ? { effectiveFrom: scheduledAgreement.effectiveFrom, summary: agreementScheduledSummary } : null}
            disabled={busy}
          />

          {formError && (
            <div className={styles.alert} role="alert" data-testid="person-drawer-error">
              {formError}
            </div>
          )}
          {listUnread && (
            <div className={styles.alert} role="alert">
              Medarbejderlisten kunne ikke hentes. Prøv igen.
            </div>
          )}
          {locked && (
            <button type="button" className={styles.submitBtn} onClick={() => void reopen()} disabled={reopening}>
              Hent medarbejderen igen
            </button>
          )}
        </div>

        <div className={styles.footer}>
          <button type="button" className={styles.cancelBtn} onClick={onClose} disabled={waiting}>
            Annullér
          </button>
          {!orgUnread && (
            <button type="submit" className={styles.submitBtn} disabled={busy || createPending || dateBlockedReason !== null}>
              {saving ? 'Gemmer...' : submitLabel}
            </button>
          )}
        </div>
      </form>
    </Drawer>
  )
}

// Configuration management page (S21 / ADR-017 / TASK-2109).
//
// Replaces the legacy three-tab UI (Effective / Local / Constraints). The
// Effective + Local tabs are consolidated into a single profile-centric
// editor; History is added; Central constraints is preserved as-is.
//
// Agreements, OK versions and the central values shown beside the profile all come from the
// constraints read, which every local administrator may call; the page opens on the first row
// it marks as in force today (S156 K7, ruling 74 c).
//
// The user picks (Organization, Agreement, OkVersion) and the profile editor
// loads the currently active profile (or signals "no profile — central applies"
// for first creation). Profile work happens inside the (org, agreement, OkVersion)
// scope — you can switch tuples freely without losing tab state. Customary days are the
// exception: they are scoped to the organisation alone, and their editor is remounted per
// organisation so no pending write or draft crosses a switch.
//
// SCOPE: basic functional only — no Phase-5 polish (per the user's S21 cycle-1
// resolution).
import { useState } from 'react'
import { useOrganizations } from '../../hooks/useAdmin'
import { useReadOutcome } from '../../hooks/useReadOutcome'
import { useCalendarToday } from '../../contexts/CalendarContext'
import {
  useCurrentProfile,
  useProfileHistory,
  useConfigConstraints,
  type ConfigConstraint,
  type LocalAgreementProfile,
} from '../../hooks/useConfig'
import {
  Badge,
  Card,
  Alert,
  Spinner,
  FormField,
  Select,
  Tabs,
  Button,
  Table,
  ReadFailed,
} from '../../components/ui'
import { ProfileEditor } from '../../components/config/ProfileEditor'
import { CustomaryDaysEditor } from '../../components/config/CustomaryDaysEditor'
import { historySettingLines, OVERRIDE_LABELS } from '../../components/config/profileSettingsCopy'
import { formatDaLongDate } from '../../lib/locale'
import styles from './ConfigManagement.module.css'

interface OrgLike {
  orgId: string
  orgName: string
}

function distinct(values: string[]) {
  return [...new Set(values)].map(value => ({ value, label: value }))
}

/** A yyyy-MM-dd date, the same day in every time zone. */
function formatDate(dateStr: string | null | undefined): string {
  return dateStr ? formatDaLongDate(dateStr) : '—'
}

function formatDateTime(s: string | null | undefined): string {
  if (!s) return '—'
  const d = new Date(s)
  if (Number.isNaN(d.getTime())) return s
  return d.toLocaleString('da-DK')
}

function boolBadge(value: boolean) {
  return (
    <Badge variant={value ? 'success' : 'default'}>
      {value ? 'Ja' : 'Nej'}
    </Badge>
  )
}

// ── Tab 1: Profile editor. ──

interface ProfileTabProps {
  orgId: string
  agreementCode: string
  okVersion: string
  orgLabel: string
  centralConfig: ConfigConstraint | null
  onSavingChange: (saving: boolean) => void
}

function ProfileTab({
  orgId, agreementCode, okVersion, orgLabel, centralConfig, onSavingChange,
}: ProfileTabProps) {
  const { profile, etag, loading, error, refresh } = useCurrentProfile(orgId, agreementCode, okVersion)
  const today = useCalendarToday()

  return (
    <ProfileEditor
      orgId={orgId}
      agreementCode={agreementCode}
      okVersion={okVersion}
      orgLabel={orgLabel}
      profile={profile}
      etag={etag}
      centralConfig={centralConfig}
      today={today}
      versionInForce={centralConfig?.inForceToday ?? false}
      loading={loading}
      loadError={error}
      onSaved={refresh}
      onSavingChange={onSavingChange}
    />
  )
}

// ── Tab 2: History. ──

interface HistoryTabProps {
  orgId: string
  agreementCode: string
  okVersion: string
}

function HistoryTab({ orgId, agreementCode, okVersion }: HistoryTabProps) {
  const { history, loading, error } = useProfileHistory(orgId, agreementCode, okVersion)
  const [expanded, setExpanded] = useState<string | null>(null)

  if (loading) {
    return (
      <div className={styles.loadingWrapper}>
        <Spinner />
      </div>
    )
  }
  if (error) {
    return <Alert variant="error">{error}</Alert>
  }
  if (history.length === 0) {
    return (
      <div className={styles.emptyState}>
        Ingen tidligere profiler — denne (organisation, overenskomst, OK-version) har ingen lukkede forgængere.
      </div>
    )
  }

  return (
    <Card>
      <Table headers={['Gælder fra', 'Gælder til', 'Ændret af', 'Oprettet', 'Detaljer']}>
        {history.map((row: LocalAgreementProfile) => (
          <RowWithDelta
            key={row.profileId}
            row={row}
            expanded={expanded === row.profileId}
            onToggle={() => setExpanded(expanded === row.profileId ? null : row.profileId)}
          />
        ))}
      </Table>
    </Card>
  )
}

interface RowWithDeltaProps {
  row: LocalAgreementProfile
  expanded: boolean
  onToggle: () => void
}

export function RowWithDelta({ row, expanded, onToggle }: RowWithDeltaProps) {
  return (
    <>
      <tr>
        <td>{formatDate(row.effectiveFrom)}</td>
        <td>{formatDate(row.effectiveTo)}</td>
        <td>{row.createdBy}</td>
        <td>{formatDateTime(row.createdAt)}</td>
        <td>
          <Button variant="secondary" size="sm" onClick={onToggle}>
            {expanded ? 'Skjul' : 'Vis ændringer'}
          </Button>
        </td>
      </tr>
      {expanded && (
        <tr>
          <td colSpan={5} style={{ background: 'var(--color-bg-muted)' }}>
            <div style={{ padding: '0.5rem', fontSize: '0.875rem' }}>
              <div><strong>Profil-ID:</strong> {row.profileId}</div>
              <div style={{ marginTop: '0.5rem' }}><strong>Værdier på denne profil:</strong></div>
              <ul style={{ margin: '0.25rem 0 0 1rem' }}>
                <li>{OVERRIDE_LABELS.weeklyNormHours}: {valueOrInherit(row.weeklyNormHours)}</li>
                <li>{OVERRIDE_LABELS.maxOvertimeHoursPerPeriod}: {valueOrInherit(row.maxOvertimeHoursPerPeriod)}</li>
                <li>{OVERRIDE_LABELS.overtimeRequiresPreApproval}: {row.overtimeRequiresPreApproval === null ? '(arvet fra central)' : row.overtimeRequiresPreApproval ? 'Ja' : 'Nej'}</li>
                {historySettingLines(row).map(l => (
                  <li key={l.label}>{l.label}: {l.value}</li>
                ))}
              </ul>
            </div>
          </td>
        </tr>
      )}
    </>
  )
}

function valueOrInherit(value: number | null): string {
  if (value === null) return '(arvet fra central)'
  return String(value)
}

// ── Tab 3: Central constraints (unchanged). ──

interface CentralConstraintsTabProps {
  constraints: ConfigConstraint[]
  loading: boolean
  /** The read failed; the page says so above the tabs. */
  failed: boolean
}

function CentralConstraintsTab({ constraints, loading, failed }: CentralConstraintsTabProps) {
  if (failed) return null
  if (loading) {
    return (
      <div className={styles.loadingWrapper}>
        <Spinner />
      </div>
    )
  }
  if (constraints.length === 0) {
    return (
      <div className={styles.emptyState}>
        Ingen centrale begrænsninger fundet.
      </div>
    )
  }

  return (
    <Card>
      <table className={styles.constraintsTable}>
        <thead>
          <tr>
            <th>Overenskomst</th>
            <th>OK-version</th>
            <th>Ugenorm</th>
            <th>Overarbejde</th>
            <th>Merarbejde</th>
            <th>Aften</th>
            <th>Nat</th>
            <th>Weekend</th>
            <th>Helligdag</th>
            <th>Rådighed</th>
            <th>Vagtrate</th>
          </tr>
        </thead>
        <tbody>
          {constraints.map((c: ConfigConstraint) => (
            <tr key={`${c.agreementCode}-${c.okVersion}`}>
              <td>{c.agreementCode}</td>
              <td>{c.okVersion}</td>
              <td>{c.weeklyNormHours}</td>
              <td>{boolBadge(c.hasOvertime)}</td>
              <td>{boolBadge(c.hasMerarbejde)}</td>
              <td>{boolBadge(c.eveningSupplementEnabled)}</td>
              <td>{boolBadge(c.nightSupplementEnabled)}</td>
              <td>{boolBadge(c.weekendSupplementEnabled)}</td>
              <td>{boolBadge(c.holidaySupplementEnabled)}</td>
              <td>{boolBadge(c.onCallDutyEnabled)}</td>
              <td>{c.onCallDutyRate}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Card>
  )
}

// ── Main page. ──

export function ConfigManagement() {
  const {
    organizations,
    loading: orgsLoading,
    error: orgsError,
    fetchOrganizations,
  } = useOrganizations()
  const orgsRead = useReadOutcome(orgsLoading, orgsError)
  const orgsPending = !orgsRead.succeeded && !orgsRead.failed
  const [selectedOrgId, setSelectedOrgId] = useState('')
  const { constraints, loading, error, fetchConstraints } = useConfigConstraints()
  // Null until the person picks: the page then shows the first row in force (ruling 74 c).
  const [picked, setPicked] = useState<{ agreement: string; okVersion: string } | null>(null)

  const opening = constraints.find(c => c.inForceToday) ?? constraints[0]
  const selectedAgreement = picked?.agreement ?? opening?.agreementCode ?? ''
  const selectedOkVersion = picked?.okVersion ?? opening?.okVersion ?? ''
  const centralConfig = constraints.find(
    c => c.agreementCode === selectedAgreement && c.okVersion === selectedOkVersion,
  ) ?? null
  const agreementOptions = distinct(constraints.map(c => c.agreementCode))
  const okVersionOptions = distinct(
    constraints.filter(c => c.agreementCode === selectedAgreement).map(c => c.okVersion),
  )

  // What is on the page belongs to the choice on the page (ruling 74 a): the tabs that read for a
  // choice are keyed by it, so a new choice starts empty and a late answer for the old one has
  // nowhere to land. The pickers are off while a save is out, so its answer meets its choice.
  const choiceKey = `${selectedOrgId}/${selectedAgreement}/${selectedOkVersion}`
  const [saving, setSaving] = useState(false)

  function chooseAgreement(agreement: string) {
    const rows = constraints.filter(c => c.agreementCode === agreement)
    const row = rows.find(c => c.inForceToday) ?? rows[0]
    setPicked({ agreement, okVersion: row?.okVersion ?? '' })
  }

  const orgOptions = (organizations as OrgLike[]).map(org => ({
    value: org.orgId,
    label: `${org.orgName} (${org.orgId})`,
  }))

  const orgLabel = (organizations as OrgLike[]).find(o => o.orgId === selectedOrgId)?.orgName ?? selectedOrgId

  const tupleSelected = Boolean(selectedOrgId && selectedAgreement && selectedOkVersion)

  // What a tab says while no organisation is chosen. Unread and failed are not "choose one":
  // ReadFailed above says the failure.
  const noOrganisation = (prompt: string) => {
    if (orgsRead.failed) return null
    return <div className={styles.emptyState}>{orgsPending ? 'Henter…' : prompt}</div>
  }

  // Without the constraints there is nothing to choose: waiting, or said by ReadFailed above.
  const chooseFirst = (what: string) => {
    if (selectedOrgId && loading) {
      return <div className={styles.loadingWrapper}><Spinner /></div>
    }
    if (selectedOrgId && error) return null
    return noOrganisation(`Vælg organisation, overenskomst og OK-version for at se ${what}.`)
  }

  const tabs = [
    {
      value: 'profile',
      label: 'Lokal profil',
      content: tupleSelected ? (
        <ProfileTab
          key={choiceKey}
          orgId={selectedOrgId}
          agreementCode={selectedAgreement}
          okVersion={selectedOkVersion}
          orgLabel={orgLabel}
          centralConfig={centralConfig}
          onSavingChange={setSaving}
        />
      ) : chooseFirst('profilen'),
    },
    {
      value: 'history',
      label: 'Historik',
      content: tupleSelected ? (
        <HistoryTab
          key={choiceKey}
          orgId={selectedOrgId}
          agreementCode={selectedAgreement}
          okVersion={selectedOkVersion}
        />
      ) : chooseFirst('historik'),
    },
    {
      value: 'customs',
      label: 'Kutymefridage',
      content: selectedOrgId ? (
        <CustomaryDaysEditor
          key={selectedOrgId}
          orgId={selectedOrgId}
          agreementOptions={agreementOptions}
          agreements={error !== null ? 'failed' : loading ? 'loading' : 'ok'}
        />
      ) : noOrganisation('Vælg en organisation for at se kutymefridage.'),
    },
    {
      value: 'constraints',
      label: 'Centrale begrænsninger',
      content: (
        <CentralConstraintsTab constraints={constraints} loading={loading} failed={error !== null} />
      ),
    },
  ]

  return (
    <div className={styles.page}>
      <h1 className={styles.title}>Konfiguration</h1>

      {orgsRead.failed && (
        <ReadFailed what="Organisationer" onRetry={fetchOrganizations} busy={orgsLoading} />
      )}

      <div className={styles.tupleSelector}>
        <FormField label="Organisation" htmlFor="config-org-select" required>
          <Select
            id="config-org-select"
            options={orgOptions}
            value={selectedOrgId}
            onValueChange={setSelectedOrgId}
            placeholder={orgsPending ? 'Henter…' : 'Vælg organisation...'}
            disabled={saving}
          />
        </FormField>
        <FormField label="Overenskomst" htmlFor="config-agreement-select" required>
          <Select
            id="config-agreement-select"
            options={agreementOptions}
            value={selectedAgreement}
            onValueChange={chooseAgreement}
            disabled={saving}
          />
        </FormField>
        <FormField label="OK-version" htmlFor="config-okversion-select" required>
          <Select
            id="config-okversion-select"
            options={okVersionOptions}
            value={selectedOkVersion}
            onValueChange={(okVersion) => setPicked({ agreement: selectedAgreement, okVersion })}
            disabled={saving}
          />
        </FormField>
      </div>

      {error !== null && (
        <ReadFailed what="Centrale overenskomster" onRetry={fetchConstraints} busy={loading} />
      )}

      {/* Always mounted, so a screen reader announces the line when the choice changes. */}
      <p aria-live="polite" className={styles.versionNote}>
        {centralConfig && !centralConfig.inForceToday
          ? `${selectedOkVersion} gælder ikke i dag. Ændringer virker kun for dage, hvor ${selectedOkVersion} gjaldt.`
          : ''}
      </p>

      {/* Off while a save is out: leaving the tab would remove the editor its answer is for. */}
      <Tabs tabs={tabs} defaultValue="profile" disabled={saving} />
    </div>
  )
}

import { useState, useCallback, useEffect, useRef } from 'react'
import { useKeepFocus } from '../../hooks/useKeepFocus'
import { useAuth } from '../../contexts/AuthContext'
import { useOrganizations } from '../../hooks/useAdmin'
import { useProjects, type ProjectItem } from '../../hooks/useProjects'
import { useToast } from '../../components/ui/Toast'
import { Card } from '../../components/ui/Card'
import { Button } from '../../components/ui/Button'
import { Input } from '../../components/ui/Input'
import { Label } from '../../components/ui/Label'
import { Select } from '../../components/ui/Select'
import { Alert } from '../../components/ui/Alert'
import { Spinner } from '../../components/ui/Spinner'
import styles from './ProjectManagement.module.css'

interface ProjectFormData {
  projectCode: string
  projectName: string
}

const emptyForm: ProjectFormData = { projectCode: '', projectName: '' }

/** The write that is waiting for its answer; the page is locked while there is one. */
type Busy = 'save' | 'deactivate' | null

export function ProjectManagement() {
  const { orgId: ownOrgId } = useAuth()
  const { organizations, loading, error, fetchOrganizations } = useOrganizations()
  const [chosenOrgId, setChosenOrgId] = useState<string | null>(null)
  const [busy, setBusy] = useState<Busy>(null)

  if (loading && organizations.length === 0) {
    return (
      <div className={styles.loadingContainer}>
        <Spinner size="lg" />
      </div>
    )
  }

  if (error) {
    return (
      <div className={styles.page}>
        <Alert variant="error">
          Organisationerne kunne ikke hentes.
          <div className={styles.retry}>
            <Button variant="secondary" size="sm" onClick={fetchOrganizations}>
              Prøv igen
            </Button>
          </div>
        </Alert>
      </div>
    )
  }

  // A ministry (MAO) holds no projects, so it is not offered.
  const offered = organizations.filter((o) => o.orgType === 'ORGANISATION')
  const selected =
    offered.find((o) => o.orgId === (chosenOrgId ?? ownOrgId)) ??
    (offered.length === 1 ? offered[0] : undefined)

  return (
    <div className={styles.page}>
      <div className={styles.picker}>
        <Label htmlFor="project-organisation">Organisation</Label>
        <Select
          id="project-organisation"
          placeholder="Vælg organisation"
          disabled={busy !== null}
          value={selected?.orgId ?? ''}
          onValueChange={setChosenOrgId}
          options={offered.map((o) => ({ value: o.orgId, label: `${o.orgName} (${o.orgId})` }))}
        />
      </div>
      {selected ? (
        // Keyed: another organisation starts with no rows, form or message from the last one.
        <ProjectList
          key={selected.orgId}
          orgId={selected.orgId}
          orgName={selected.orgName}
          busy={busy}
          setBusy={setBusy}
        />
      ) : (
        <Card header={<h2 className={styles.title}>Projektstyring</h2>}>
          <p>Vælg en organisation for at se dens projekter.</p>
        </Card>
      )}
    </div>
  )
}

type SortKey = 'projectCode' | 'projectName'
type Sort = { key: SortKey; ascending: boolean }

/** Codes compare character by character (S154 K2); names in Danish alphabetical order. */
function compare(a: ProjectItem, b: ProjectItem, key: SortKey): number {
  if (key === 'projectName') return a.projectName.localeCompare(b.projectName, 'da')
  return a.projectCode < b.projectCode ? -1 : a.projectCode > b.projectCode ? 1 : 0
}

const columns: { key: SortKey; title: string }[] = [
  { key: 'projectCode', title: 'Projektkode' },
  { key: 'projectName', title: 'Projektnavn' },
]

interface ProjectListProps {
  orgId: string
  orgName: string
  busy: Busy
  setBusy: (busy: Busy) => void
}

function ProjectList({ orgId, orgName, busy, setBusy }: ProjectListProps) {
  const {
    projects,
    loading,
    error,
    writeError,
    clearWriteError,
    refetch,
    createProject,
    updateProject,
    deleteProject,
  } = useProjects(orgId)
  const { toast } = useToast()

  const [showForm, setShowForm] = useState(false)
  const [editingId, setEditingId] = useState<string | null>(null)
  const [formData, setFormData] = useState<ProjectFormData>(emptyForm)
  const [formError, setFormError] = useState<string | null>(null)
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null)
  const [search, setSearch] = useState('')
  const [sort, setSort] = useState<Sort>({ key: 'projectCode', ascending: true })

  const locked = busy !== null
  // A row of the list being read again may be out of date, so it cannot be changed meanwhile.
  const rowsLocked = locked || loading
  const editLocked = locked || (editingId !== null && loading)
  const headingRef = useRef<HTMLHeadingElement>(null)
  const openerRef = useRef<HTMLElement | null>(null)

  // Where the focus goes once the page shows the next state; the heading if that element is gone.
  const [focusRequest, setFocusRequest] = useState<{ target: () => HTMLElement | null } | null>(null)
  const answered = useRef<object | null>(null)
  const waited = useRef<object | null>(null)
  const placed = useRef<HTMLElement | null>(null)
  useEffect(() => {
    if (!focusRequest || answered.current === focusRequest) return
    const target = focusRequest.target()
    const element = target?.isConnected ? target : headingRef.current
    // A row's button is disabled while the list is read; wait for the read.
    if (element?.matches(':disabled')) {
      waited.current = focusRequest
      return
    }
    answered.current = focusRequest
    // After a wait, whatever the person has focused meanwhile is left alone.
    if (waited.current === focusRequest && document.activeElement !== document.body) return
    element?.focus()
    placed.current = element
  }, [focusRequest, loading, projects])
  const keepFocus = useKeepFocus(editLocked)

  const openForm = useCallback(
    (project: ProjectItem | null, opener: HTMLElement) => {
      openerRef.current = opener
      setEditingId(project?.projectId ?? null)
      setFormData(
        project
          ? { projectCode: project.projectCode, projectName: project.projectName }
          : emptyForm
      )
      setFormError(null)
      clearWriteError()
      setShowForm(true)
      const firstField = project ? 'project-name' : 'project-code'
      setFocusRequest({ target: () => document.getElementById(firstField) })
    },
    [clearWriteError]
  )

  const closeForm = useCallback(() => {
    setShowForm(false)
    setEditingId(null)
    setFormData(emptyForm)
    setFormError(null)
    clearWriteError()
  }, [clearWriteError])

  const handleCancel = () => {
    closeForm()
    setFocusRequest({ target: () => openerRef.current })
  }

  const focusDeactivate = (projectId: string) =>
    setFocusRequest({ target: () => document.getElementById(`deactivate-${projectId}`) })

  const handleSubmit = async () => {
    if (editLocked) return
    const projectCode = formData.projectCode.trim()
    const projectName = formData.projectName.trim()
    if (!projectCode || !projectName) {
      setFormError('Projektkode og projektnavn er påkrævet')
      return
    }
    setFormError(null)

    keepFocus()
    setBusy('save')
    const success = editingId
      ? await updateProject(editingId, { projectName })
      : await createProject({ projectCode, projectName })
    setBusy(null)

    if (success) {
      // The organisation is named: the message may still be up after a switch.
      toast({
        title: editingId ? 'Gemt' : 'Oprettet',
        description: `Projekt ${editingId ? 'opdateret' : 'oprettet'} i ${orgName}`,
        variant: 'success',
      })
      handleCancel()
    }
  }

  const handleDelete = async (projectId: string) => {
    if (rowsLocked) return
    setBusy('deactivate')
    const success = await deleteProject(projectId)
    setBusy(null)
    setConfirmDeleteId(null)
    if (!success) {
      focusDeactivate(projectId)
      return
    }
    toast({
      title: 'Deaktiveret',
      description: `Projekt deaktiveret i ${orgName}`,
      variant: 'success',
    })
    if (editingId === projectId) closeForm()
    setFocusRequest({ target: () => headingRef.current })
  }

  // After a read: a form or confirmation whose project is gone closes.
  useEffect(() => {
    if (loading) return
    const gone = (id: string | null) => id !== null && !projects.some((p) => p.projectId === id)
    const formGone = gone(editingId)
    const confirmGone = gone(confirmDeleteId)
    if (formGone) {
      setShowForm(false)
      setEditingId(null)
      setFormData(emptyForm)
      setFormError(null)
    }
    if (confirmGone) setConfirmDeleteId(null)
    if (formGone || confirmGone) {
      // Judged after the next render, when the closed form or confirmation has left the page.
      setFocusRequest({
        // No element means the heading.
        target: () => {
          const current = document.activeElement
          return current instanceof HTMLElement && current !== document.body ? current : null
        },
      })
    } else if (document.activeElement === document.body && placed.current?.isConnected === false) {
      headingRef.current?.focus()
    }
    // Only a new read is judged: a form or confirmation is opened from a row that is there.
  }, [projects, loading])

  const term = search.trim().toLocaleLowerCase('da')
  const rows = projects
    .filter((p) =>
      [p.projectCode, p.projectName].some((v) => v.toLocaleLowerCase('da').includes(term))
    )
    .sort((a, b) => (sort.ascending ? 1 : -1) * compare(a, b, sort.key))

  return (
    <Card
      header={
        <div className={styles.cardHeader}>
          <h2 className={styles.title} ref={headingRef} tabIndex={-1}>
            Projektstyring – {orgName}
          </h2>
          <Button
            variant="primary"
            size="sm"
            disabled={locked}
            onClick={(e) => openForm(null, e.currentTarget)}
          >
            Tilføj projekt
          </Button>
        </div>
      }
    >
      {writeError && <Alert variant="error">{writeError}</Alert>}

      {/* Form (inline) */}
      {showForm && (
        <form
          className={styles.form}
          noValidate
          onSubmit={(e) => {
            e.preventDefault()
            handleSubmit()
          }}
        >
          <h3 className={styles.formTitle}>
            {editingId ? 'Rediger projekt' : 'Nyt projekt'}
          </h3>
          {formError && <Alert variant="error">{formError}</Alert>}
          <div className={styles.formFields}>
            <div className={styles.formField}>
              <Label htmlFor="project-code">Projektkode</Label>
              {/* Read-only in edit mode: an update cannot change the code. */}
              <Input
                id="project-code"
                value={formData.projectCode}
                disabled={editingId !== null}
                readOnly={locked}
                onChange={(e) =>
                  setFormData((prev) => ({ ...prev, projectCode: e.target.value }))
                }
                placeholder="F.eks. PROJ-001"
              />
            </div>
            <div className={styles.formField}>
              <Label htmlFor="project-name">Projektnavn</Label>
              <Input
                id="project-name"
                value={formData.projectName}
                readOnly={locked}
                onChange={(e) =>
                  setFormData((prev) => ({ ...prev, projectName: e.target.value }))
                }
                placeholder="F.eks. Systemudvikling"
              />
            </div>
          </div>
          <div className={styles.formActions}>
            <Button
              type="submit"
              variant="primary"
              size="sm"
              disabled={editLocked}
              aria-busy={busy === 'save' || undefined}
            >
              {busy === 'save' ? 'Gemmer…' : editingId ? 'Gem ændringer' : 'Opret'}
            </Button>
            <Button variant="ghost" size="sm" disabled={locked} onClick={handleCancel}>
              Annuller
            </Button>
          </div>
        </form>
      )}

      {error && (
        <Alert variant="error">
          Projekterne kunne ikke hentes.
          <div className={styles.retry}>
            <Button variant="secondary" size="sm" disabled={locked} onClick={refetch}>
              Prøv igen
            </Button>
          </div>
        </Alert>
      )}

      {projects.length > 0 && loading && (
        // Takes no room, so the table stays where it is.
        <div className={styles.reading}>
          <div className={styles.readingSpinner}>
            <Spinner />
          </div>
        </div>
      )}

      {projects.length === 0 && (loading || error) ? (
        loading && (
          <div className={styles.loadingContainer}>
            <Spinner size="lg" />
          </div>
        )
      ) : (
        <>
          <div className={styles.search}>
            <Label htmlFor="project-search">Søg på kode eller navn</Label>
            <Input
              id="project-search"
              type="search"
              disabled={locked}
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </div>
          <div className={styles.tableScroll}>
            <table className={styles.table}>
              <thead>
                <tr>
                  {columns.map(({ key, title }) => {
                    const direction = sort.ascending ? 'ascending' : 'descending'
                    const sorted = sort.key === key
                    return (
                      <th key={key} aria-sort={sorted ? direction : undefined}>
                        <button
                          type="button"
                          className={styles.sortButton}
                          disabled={locked}
                          onClick={() =>
                            setSort({ key, ascending: sorted ? !sort.ascending : true })
                          }
                        >
                          {title}
                          {sorted && <span aria-hidden="true">{sort.ascending ? '▲' : '▼'}</span>}
                        </button>
                      </th>
                    )
                  })}
                  <th>Handlinger</th>
                </tr>
              </thead>
              <tbody>
                {rows.length === 0 ? (
                  <tr>
                    <td colSpan={3} className={styles.emptyRow}>
                      {projects.length === 0
                        ? 'Ingen projekter oprettet endnu'
                        : 'Ingen projekter matcher søgningen'}
                    </td>
                  </tr>
                ) : (
                  rows.map((project) => (
                    <tr key={project.projectId}>
                      <td>{project.projectCode}</td>
                      <td>{project.projectName}</td>
                      <td>
                        <div className={styles.actions}>
                          <Button
                            variant="ghost"
                            size="sm"
                            disabled={rowsLocked}
                            onClick={(e) => openForm(project, e.currentTarget)}
                          >
                            Rediger
                          </Button>
                          {confirmDeleteId === project.projectId ? (
                            <>
                              <Button
                                variant="danger"
                                size="sm"
                                disabled={rowsLocked}
                                aria-busy={busy === 'deactivate' || undefined}
                                onClick={() => handleDelete(project.projectId)}
                              >
                                {busy === 'deactivate' ? 'Gemmer…' : 'Bekræft'}
                              </Button>
                              <Button
                                variant="ghost"
                                size="sm"
                                autoFocus
                                disabled={locked}
                                onClick={() => {
                                  setConfirmDeleteId(null)
                                  focusDeactivate(project.projectId)
                                }}
                              >
                                Annuller
                              </Button>
                            </>
                          ) : (
                            <Button
                              id={`deactivate-${project.projectId}`}
                              variant="danger"
                              size="sm"
                              disabled={rowsLocked}
                              onClick={() => setConfirmDeleteId(project.projectId)}
                            >
                              Deaktiver
                            </Button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </>
      )}
    </Card>
  )
}

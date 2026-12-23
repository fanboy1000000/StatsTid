import { useState, useCallback, useEffect, useRef } from 'react'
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

export function ProjectManagement() {
  const { orgId: ownOrgId } = useAuth()
  const { organizations, loading, error, fetchOrganizations } = useOrganizations()
  const [chosenOrgId, setChosenOrgId] = useState<string | null>(null)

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
          value={selected?.orgId ?? ''}
          onValueChange={setChosenOrgId}
          options={offered.map((o) => ({ value: o.orgId, label: `${o.orgName} (${o.orgId})` }))}
        />
      </div>
      {selected ? (
        // Keyed: another organisation starts with no rows, form or message from the last one.
        <ProjectList key={selected.orgId} orgId={selected.orgId} orgName={selected.orgName} />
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

function ProjectList({ orgId, orgName }: { orgId: string; orgName: string }) {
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

  // The toast outlives this list, so an answer that arrives after it is gone says nothing.
  const mounted = useRef(true)
  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  const openForm = useCallback(
    (project: ProjectItem | null) => {
      setEditingId(project?.projectId ?? null)
      setFormData(
        project
          ? { projectCode: project.projectCode, projectName: project.projectName }
          : emptyForm
      )
      setFormError(null)
      clearWriteError()
      setShowForm(true)
    },
    [clearWriteError]
  )

  const handleCancel = useCallback(() => {
    setShowForm(false)
    setEditingId(null)
    setFormData(emptyForm)
    setFormError(null)
    clearWriteError()
  }, [clearWriteError])

  const handleSubmit = useCallback(async () => {
    if (!formData.projectCode.trim() || !formData.projectName.trim()) {
      setFormError('Projektkode og projektnavn er påkrævet')
      return
    }
    setFormError(null)

    const success = editingId
      ? await updateProject(editingId, { projectName: formData.projectName })
      : await createProject(formData)

    if (success && mounted.current) {
      toast({
        title: editingId ? 'Gemt' : 'Oprettet',
        description: editingId ? 'Projekt opdateret' : 'Projekt oprettet',
        variant: 'success',
      })
      handleCancel()
    }
  }, [editingId, formData, createProject, updateProject, handleCancel, toast])

  const handleDelete = useCallback(
    async (projectId: string) => {
      const success = await deleteProject(projectId)
      if (success && mounted.current) {
        toast({ title: 'Deaktiveret', description: 'Projekt deaktiveret', variant: 'success' })
      }
      setConfirmDeleteId(null)
    },
    [deleteProject, toast]
  )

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
          <h2 className={styles.title}>Projektstyring – {orgName}</h2>
          <Button variant="primary" size="sm" onClick={() => openForm(null)}>
            Tilføj projekt
          </Button>
        </div>
      }
    >
      {writeError && <Alert variant="error">{writeError}</Alert>}

      {/* Form (inline) */}
      {showForm && (
        <div className={styles.form}>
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
                onChange={(e) =>
                  setFormData((prev) => ({ ...prev, projectName: e.target.value }))
                }
                placeholder="F.eks. Systemudvikling"
              />
            </div>
          </div>
          <div className={styles.formActions}>
            <Button variant="primary" size="sm" onClick={handleSubmit}>
              {editingId ? 'Gem ændringer' : 'Opret'}
            </Button>
            <Button variant="ghost" size="sm" onClick={handleCancel}>
              Annuller
            </Button>
          </div>
        </div>
      )}

      {error && (
        <Alert variant="error">
          Projekterne kunne ikke hentes.
          <div className={styles.retry}>
            <Button variant="secondary" size="sm" onClick={refetch}>
              Prøv igen
            </Button>
          </div>
        </Alert>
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
                          <Button variant="ghost" size="sm" onClick={() => openForm(project)}>
                            Rediger
                          </Button>
                          {confirmDeleteId === project.projectId ? (
                            <>
                              <Button
                                variant="danger"
                                size="sm"
                                onClick={() => handleDelete(project.projectId)}
                              >
                                Bekræft
                              </Button>
                              <Button
                                variant="ghost"
                                size="sm"
                                autoFocus
                                onClick={() => setConfirmDeleteId(null)}
                              >
                                Annuller
                              </Button>
                            </>
                          ) : (
                            <Button
                              variant="danger"
                              size="sm"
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

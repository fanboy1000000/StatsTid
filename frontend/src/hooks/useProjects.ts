import { useState, useEffect, useCallback, useRef } from 'react'
import { apiClient, type ApiResult } from '../lib/api'
import { isUnknownOutcome, unknownOutcomeText } from '../lib/unknownOutcome'
import type { components } from '../lib/api-types'

// S119 / TASK-11901 (Typed API Contract retrofit Pass 6, PAT-012) — the admin
// project CRUD rides the TYPED spec-keyed forms. The hook no longer consumes
// the hand-written `types.ts Project` interface (which carried the PHANTOM
// `isActive` field — prod bug #7: no endpoint emits it, so the admin table
// rendered "Inaktiv" for every row; `types.ts Project` is skema-owned by usage
// until the Pass-7 skema drain). The rows are the GENERATED spec type.
//
// The mutations send exactly the members the contract names (S154 K2).
// The project family is UNCONDITIONED — no If-Match/If-None-Match anywhere.

/** The GENERATED spec row (list element + 201 create — ONE shared record). */
export type ProjectItem =
  components['schemas']['StatsTid.Backend.Api.Contracts.ProjectResponse']

export type ProjectCreateRequest =
  components['schemas']['StatsTid.Backend.Api.Endpoints.ProjectEndpoints.CreateProjectRequest']

export type ProjectUpdateRequest =
  components['schemas']['StatsTid.Backend.Api.Endpoints.ProjectEndpoints.UpdateProjectRequest']

const FORBIDDEN = 'Du har ikke adgang til at ændre projekter i denne organisation.'

/** The server's Danish sentence: `{ error }` on a 400 or 409 (S154 K2); null for anything else. */
function serverSentence(body: string): string | null {
  try {
    const parsed: unknown = JSON.parse(body)
    if (typeof parsed !== 'object' || parsed === null || !('error' in parsed)) return null
    return typeof parsed.error === 'string' && parsed.error.trim() ? parsed.error : null
  } catch {
    return null
  }
}

function writeFailureText(
  failure: { status: number; error: string },
  refused: string,
  what: string,
): string {
  const { status, error } = failure
  if (isUnknownOutcome(status)) return unknownOutcomeText(status, what)
  if (status === 403) return FORBIDDEN
  return (status === 400 || status === 409 ? serverSentence(error) : null) ?? refused
}

/** How long a write, or a read of the list, is waited for before it is given up on. */
const DEADLINE_MS = 15_000

/** `work`'s answer, or `late` when none has come within the deadline; a later one is ignored. */
function withinDeadline<T>(work: Promise<T>, late: T): Promise<T> {
  let timer: ReturnType<typeof setTimeout> | undefined
  const deadline = new Promise<T>((resolve) => {
    timer = setTimeout(() => resolve(late), DEADLINE_MS)
  })
  return Promise.race([work, deadline]).finally(() => clearTimeout(timer))
}

interface UseProjectsResult {
  projects: ProjectItem[]
  loading: boolean
  /** Why the list could not be read; raw, not for display. */
  error: string | null
  /** Why the last write failed, as a sentence to show. */
  writeError: string | null
  clearWriteError: () => void
  refetch: () => void
  createProject: (data: ProjectCreateRequest) => Promise<boolean>
  updateProject: (projectId: string, data: ProjectUpdateRequest) => Promise<boolean>
  deleteProject: (projectId: string) => Promise<boolean>
}

export function useProjects(orgId: string): UseProjectsResult {
  const [projects, setProjects] = useState<ProjectItem[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [writeError, setWriteError] = useState<string | null>(null)

  const latestProjectsRequestId = useRef(0)

  // True while a read that shows its progress and its failure is unanswered.
  const loudRead = useRef(false)

  // A silent read only brings the list up to date: no loading state, and no error of its own.
  const fetchProjects = useCallback(async (silent = false) => {
    if (!orgId) return
    const requestId = ++latestProjectsRequestId.current
    if (!silent) {
      loudRead.current = true
      setLoading(true)
      setError(null)
    }
    const result = await withinDeadline<ApiResult<ProjectItem[]>>(
      apiClient.get('/api/projects/{orgId}', { params: { path: { orgId } } }),
      { ok: false, status: 0, error: 'No answer' }
    )
    // S126 / F2 — a newer request superseded this one while it was in flight; drop it.
    if (requestId !== latestProjectsRequestId.current) return
    if (result.ok) {
      setProjects(result.data)
      setError(null)
    } else if (loudRead.current) {
      // Also a silent read's failure, when it took the place of a read the page is waiting for.
      setError(result.error)
    } else {
      return
    }
    loudRead.current = false
    setLoading(false)
  }, [orgId])

  useEffect(() => {
    fetchProjects()
  }, [fetchProjects])

  const refetch = useCallback(() => void fetchProjects(), [fetchProjects])

  const clearWriteError = useCallback(() => setWriteError(null), [])

  // Answers as soon as the write is answered or given up on; the list is then read on its own.
  const write = useCallback(
    async (
      send: () => Promise<ApiResult<unknown>>,
      refused: string,
      what: string,
      // Applies a confirmed change to the list, so that it holds also if the read fails.
      stored?: () => void
    ) => {
      setWriteError(null)
      const sent = send()
      const unanswered: ApiResult<unknown> = { ok: false, status: 0, error: '' }
      const result = await withinDeadline(sent, unanswered)
      // A later answer only makes the list true.
      if (result === unanswered) {
        void sent.then((late) => {
          if (late.ok) stored?.()
          void fetchProjects(true)
        })
      }
      if (result.ok) {
        stored?.()
        void fetchProjects()
        return true
      }
      setWriteError(writeFailureText(result, refused, what))
      // The change may be stored: read the list again so it shows what is there.
      if (isUnknownOutcome(result.status)) void fetchProjects()
      return false
    },
    [fetchProjects]
  )

  const createProject = useCallback(
    (data: ProjectCreateRequest) =>
      write(
        () =>
          apiClient.post('/api/projects/{orgId}', {
            params: { path: { orgId } },
            body: { projectCode: data.projectCode, projectName: data.projectName },
          }),
        'Projektet kunne ikke oprettes.',
        'projektet blev oprettet'
      ),
    [orgId, write]
  )

  const updateProject = useCallback(
    (projectId: string, data: ProjectUpdateRequest) =>
      write(
        // Built explicitly: a caller's object may hold more than the name.
        () =>
          apiClient.put('/api/projects/{orgId}/{projectId}', {
            params: { path: { orgId, projectId } },
            body: { projectName: data.projectName },
          }),
        'Ændringen kunne ikke gemmes.',
        'ændringen blev gemt',
        () =>
          setProjects((list) =>
            list.map((p) => (p.projectId === projectId ? { ...p, projectName: data.projectName } : p))
          )
      ),
    [orgId, write]
  )

  const deleteProject = useCallback(
    (projectId: string) =>
      write(
        () =>
          apiClient.delete('/api/projects/{orgId}/{projectId}', {
            params: { path: { orgId, projectId } },
          }),
        'Projektet kunne ikke deaktiveres.',
        'projektet blev deaktiveret',
        () => setProjects((list) => list.filter((p) => p.projectId !== projectId))
      ),
    [orgId, write]
  )

  return {
    projects,
    loading,
    error,
    writeError,
    clearWriteError,
    refetch,
    createProject,
    updateProject,
    deleteProject,
  }
}

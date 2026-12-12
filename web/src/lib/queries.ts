import { keepPreviousData, QueryClient, useMutation, useQuery, useQueryClient, type QueryKey } from '@tanstack/react-query'
import { api, ApiError } from '@/api'
import type { ApplicationListItem, Assessment } from '@/types'

/** One key per resource. Invalidating a prefix (for example ['programs']) covers every variation of it. */
const keys = {
  applications: ['applications'] as const,
  application: (id: string) => ['application', id] as const,
  assessment: (id: string) => ['assessment', id] as const,
  submissions: (id: string) => ['submissions', id] as const,
  programs: (search: string, page: number, pageSize: number) => ['programs', { search, page, pageSize }] as const,
  program: (id: string) => ['program', id] as const,
  report: ['report'] as const,
  latestImport: ['import', 'latest'] as const,
}

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 10_000,
      // A 4xx will not get better by asking again; a dropped connection might.
      retry: (count, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && count < 1,
    },
  },
})

/** Text for an error from a query or mutation, or null when there is none. */
export const errorText = (e: unknown): string | null =>
  e == null ? null : e instanceof Error ? e.message : 'Something went wrong.'

// ---------- Reads
/** Pass `select` to subscribe to a derived value only (a count, say): the component re-renders when that value changes, not on every refetch. */
export const useApplications = <T = ApplicationListItem[]>(select?: (all: ApplicationListItem[]) => T) =>
  useQuery({ queryKey: keys.applications, queryFn: api.applications, select })
export const useApplication = (id: string) => useQuery({ queryKey: keys.application(id), queryFn: () => api.application(id) })
export const useAssessment = (id: string) => useQuery({ queryKey: keys.assessment(id), queryFn: () => api.assessment(id) })
export const useSubmissions = (id: string) => useQuery({ queryKey: keys.submissions(id), queryFn: () => api.submissions(id) })
export const usePrograms = (search: string, page: number, pageSize: number) =>
  useQuery({ queryKey: keys.programs(search, page, pageSize), queryFn: () => api.programs(search, page, pageSize), placeholderData: keepPreviousData })
export const useProgram = (id: string) => useQuery({ queryKey: keys.program(id), queryFn: () => api.program(id) })
export const useReport = () => useQuery({ queryKey: keys.report, queryFn: api.report })
export const useLatestImport = () => useQuery({ queryKey: keys.latestImport, queryFn: api.latestImport })

// ---------- Writes
// What a change makes stale, as key prefixes. A prefix covers every id and every filter under it, and only queries that are
// mounted right now refetch; the rest are marked stale and refetch when next shown. A new read goes into the group it depends on.
const READINESS: QueryKey[] = [['applications'], ['application'], ['assessment'], ['programs'], ['program'], ['report']]   // holds, sends, program syncs, imports
const SUBMISSIONS: QueryKey[] = [['submissions']]
const IMPORTS: QueryKey[] = [keys.latestImport]

function useInvalidating(...groups: QueryKey[][]) {
  const qc = useQueryClient()
  return () => Promise.all(groups.flat().map(queryKey => qc.invalidateQueries({ queryKey })))
}

export function useSetHold(id: string) {
  const invalidate = useInvalidating(READINESS)   // readiness changes, and a stored assessment goes out of date (isCurrent)
  return useMutation({ mutationFn: (v: { reason: string; setBy: string }) => api.setHold(id, v.reason, v.setBy), onSuccess: invalidate })
}
export function useClearHold(id: string) {
  const invalidate = useInvalidating(READINESS)
  return useMutation({ mutationFn: () => api.clearHold(id), onSuccess: invalidate })
}

/** Slow (a partner that never answers takes seconds): callers show the pending state. Settles either way, since an attempt is recorded even when it fails. */
export function useSubmit(id: string) {
  const invalidate = useInvalidating(READINESS, SUBMISSIONS)
  return useMutation({ mutationFn: (partnerMode: string | null) => api.submit(id, partnerMode), onSettled: invalidate })
}

export function useRunImport() {
  const invalidate = useInvalidating(READINESS, IMPORTS)
  return useMutation({ mutationFn: (file: File | null) => (file ? api.importFile(file) : api.importBundled()), onSuccess: invalidate })
}

export function useSyncPrograms() {
  const invalidate = useInvalidating(READINESS)
  return useMutation({ mutationFn: api.syncPrograms, onSuccess: invalidate })
}

export function useMakeAssessment(id: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (refresh: boolean) => api.makeAssessment(id, refresh),
    onSuccess: (r: Assessment) => qc.setQueryData(keys.assessment(id), r),
  })
}

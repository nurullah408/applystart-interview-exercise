import { get, request } from './client'
import type { ApplicationDetail, ApplicationListItem, Assessment, SubmissionRow, SubmitResponse } from '@/types'

export const PARTNER_MODES = ['accept', 'reject', 'slow', 'timeout', 'duplicate'] as const

export const applicationsApi = {
  applications: () => get<ApplicationListItem[]>('/api/applications').then(r => r ?? []),
  application: (id: string) => get<ApplicationDetail>(`/api/applications/${id}`) as Promise<ApplicationDetail>,
  setHold: (id: string, reason: string, setBy: string) => request('PUT', `/api/applications/${id}/hold`, { reason, setBy }),
  clearHold: (id: string) => request('DELETE', `/api/applications/${id}/hold`),
  submit: (id: string, partnerMode: string | null) =>
    request<SubmitResponse>('POST', `/api/applications/${id}/submit`, { partnerMode }) as Promise<SubmitResponse>,
  submissions: (id: string) => get<SubmissionRow[]>(`/api/applications/${id}/submissions`).then(r => r ?? []),
  assessment: (id: string) => get<Assessment>(`/api/applications/${id}/assessment`),               // null when none yet
  makeAssessment: (id: string, refresh = false) =>
    request<Assessment>('POST', `/api/applications/${id}/assessment${refresh ? '?refresh=true' : ''}`) as Promise<Assessment>,
}

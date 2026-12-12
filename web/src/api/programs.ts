import { get, request } from './client'
import type { Paged, ProgramDetail, ProgramRow, SyncReport } from '@/types'

export const programsApi = {
  programs: (search: string, page: number, pageSize: number) =>
    get<Paged<ProgramRow>>(`/api/programs?search=${encodeURIComponent(search)}&page=${page}&pageSize=${pageSize}`) as Promise<Paged<ProgramRow>>,
  program: (id: string) => get<ProgramDetail>(`/api/programs/${id}`) as Promise<ProgramDetail>,
  syncPrograms: () => request<SyncReport>('POST', '/api/programs/sync') as Promise<SyncReport>,
}

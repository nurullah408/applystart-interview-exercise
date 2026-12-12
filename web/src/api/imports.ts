import { get, request } from './client'
import type { ImportReport, LatestImport } from '@/types'

export const importsApi = {
  latestImport: () => get<LatestImport>('/api/import/latest'),
  importBundled: () => request<ImportReport>('POST', '/api/import/bundled') as Promise<ImportReport>,
  importFile: (file: File) => { const f = new FormData(); f.append('file', file); return request<ImportReport>('POST', '/api/import/', f) as Promise<ImportReport> },
}

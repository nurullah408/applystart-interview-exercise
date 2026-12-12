import { get } from './client'
import type { Report } from '@/types'

export const reportApi = {
  report: () => get<Report>('/api/report') as Promise<Report>,
}

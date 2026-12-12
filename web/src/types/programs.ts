import type { SubmissionStatus } from './applications'

export interface Paged<T> { items: T[]; total: number; pageNumber: number; pageSize: number }
export interface ProgramRow {
  id: string; name: string; country: string | null; deadline: string; deadlineSource: 'Api' | 'ApiEstimated' | 'Sample'
  sourceUrl: string | null; syncedAt: string | null; applications: number; ready: number
}
export interface ProgramDetail {
  id: string; name: string; country: string | null; deadline: string; deadlineSource: 'Api' | 'ApiEstimated' | 'Sample'
  studyQaId: number | null; sourceUrl: string | null; syncedAt: string | null
  aliases: { alias: string; alsoMatches: string[] }[]
  applications: { id: string; caseRef: string; applicantName: string | null; applicantEmail: string | null; isReady: boolean | null
    submissionStatus: SubmissionStatus; onHold: boolean; legacyTargetDeadline: string | null }[]
}
export interface SyncReport {
  updated: number; unchanged: number; problems: number; rateLimited: boolean
  items: { program: string; status: string; deadline: string | null; deadlineSource: string | null; message: string | null }[]
}

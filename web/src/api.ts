// ---- types mirroring the API (Applystart.Web) ----
export type Severity = 'Blocking' | 'Warning'
export interface RuleResult { id: string; title: string; severity: Severity; passed: boolean; message: string | null }

export interface ApplicationListItem {
  id: string; caseRef: string; applicantName: string | null; applicantEmail: string | null; studentRef: string; program: string | null
  isReady: boolean | null; checkedAt: string | null; blockers: RuleResult[]; warnings: RuleResult[]
  onHold: boolean; holdReason: string | null; submissionStatus: SubmissionStatus
  fileCount: number; filesPresent: number; noteCount: number; latestOutcome: string | null
}
export type SubmissionStatus = 'NotSubmitted' | 'Submitting' | 'Accepted' | 'RejectedByPartner' | 'Unconfirmed' | 'Failed'

export interface ApplicationDetail {
  id: string; caseRef: string
  applicant: { studentRef: string; fullName: string | null; email: string | null; homeMarket: string | null }
  program: { id: string; name: string; country: string | null; deadline: string; deadlineSource: 'Api' | 'ApiEstimated' | 'Sample' } | null
  trackedSince: string | null; legacyProgress: string | null; legacyTargetDeadline: string | null; leadSource: string | null
  submissionStatus: SubmissionStatus
  hold: { onHold: boolean; reason: string | null; setBy: string | null; setAt: string | null }
  readiness: { isReady: boolean | null; checkedAt: string | null; blockers: RuleResult[]; warnings: RuleResult[] }
  files: { filename: string; isPresent: boolean; sizeBytes: number; sha256: string | null }[]
  notes: { ref: string; loggedAt: string | null; initials: string | null; text: string }[]
  importIssues: string[]
}

/** The spreadsheet row as written. Present for issues recorded since this was added; null on older runs. */
export interface IssueSource {
  caseRef?: string; studentRef?: string; name?: string; email?: string; programText?: string; documents?: string
  noteText?: string; initials?: string; loggedAt?: string; claimedCaseRef?: string
}
export interface ImportIssue {
  sheet: string; row: number; subjectRef: string | null; kind: string; reason: string; nextStep: string
  applicationId: string | null; caseRef: string | null; applicantName: string | null; applicantEmail: string | null
  studentRef: string | null; program: string | null; source: IssueSource | null
}
export interface ImportCounts { imported: number; updated: number; unchanged: number; merged: number; rejected: number; unresolved: number }
export interface LatestImport extends ImportCounts {
  runId: string; sourceFilename: string; sourceSha256: string; startedAt: string; finishedAt: string | null; issues: ImportIssue[]
}

export interface SubmissionRow {
  id: string; attempt: number; idempotencyKey: string; outcome: 'Accepted' | 'Rejected' | 'TimedOut' | 'Error' | null
  httpStatus: number | null; partnerReference: string | null; detail: string | null; sentAt: string
}
export interface SubmitResponse { status: SubmissionStatus; submission: SubmissionRow }

export interface Finding { summary: string; evidence: { type: 'note' | 'field'; ref: string }[] }
export interface Assessment {
  id: string; source: 'Claude' | 'Rules'; model: string | null; fallbackReason: string | null; generatedAt: string
  fromCache: boolean; isCurrent: boolean; notesConsidered: number; droppedFindings: number; inputTokens: number | null; outputTokens: number | null
  result: { overview: string; followUps: Finding[]; conflicts: Finding[]; unclear: Finding[] }
}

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

export interface Report {
  generatedAt: string
  programs: { program: string; applications: number; ready: number; notReady: number; withMultipleFiles: number
    applicantsAlsoElsewhere: number; multiFileApplicantsAlsoElsewhere: number }[]
  applicants: { studentRef: string; fullName: string | null; email: string | null; applications: number
    readyApplications: number; status: string; detail: string | null }[]
}

export interface ImportReport extends ImportCounts {
  runId: string; sourceFilename: string; sourceSha256: string; issues: ImportIssue[]
  applications: { id: string; caseRef: string; applicantName: string | null; applicantEmail: string | null; program: string | null; change: string
    isReady: boolean; blockers: { id: string; message: string }[]; warnings: { id: string; message: string }[] }[]
}

// ---- one wrapper that understands every non-200 shape the API returns ----
export class ApiError extends Error {
  status: number
  blockers: { id: string; message: string | null }[]
  constructor(status: number, message: string, blockers: { id: string; message: string | null }[] = []) {
    super(message)
    this.status = status
    this.blockers = blockers
  }
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T | null> {
  const isForm = body instanceof FormData
  let res: Response
  try {
    res = await fetch(path, {
      method,
      headers: body !== undefined && !isForm ? { 'Content-Type': 'application/json' } : undefined,
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    })
  } catch {
    throw new ApiError(0, 'Cannot reach the staff API. Is it running on port 5181?')
  }
  if (res.status === 204) return null                       // e.g. "no assessment yet": there is no body to parse
  const text = await res.text()
  let data: unknown = null
  try { data = text ? JSON.parse(text) : null } catch { /* not JSON */ }
  if (res.ok) return data as T

  const d = (data ?? {}) as { error?: string; detail?: string; title?: string; blockers?: { id: string; message: string | null }[] }
  const msg = d.error ?? d.detail ?? d.title ??
    (res.status === 404 ? 'Not found.' : `The server answered ${res.status}${res.statusText ? ' ' + res.statusText : ''}.`)
  throw new ApiError(res.status, msg, d.blockers ?? [])
}

const get = <T>(p: string) => request<T>('GET', p)

export const api = {
  applications: () => get<ApplicationListItem[]>('/api/applications').then(r => r ?? []),
  application: (id: string) => get<ApplicationDetail>(`/api/applications/${id}`) as Promise<ApplicationDetail>,
  latestImport: () => get<LatestImport>('/api/import/latest'),
  importBundled: () => request<ImportReport>('POST', '/api/import/bundled') as Promise<ImportReport>,
  importFile: (file: File) => { const f = new FormData(); f.append('file', file); return request<ImportReport>('POST', '/api/import/', f) as Promise<ImportReport> },
  setHold: (id: string, reason: string, setBy: string) => request('PUT', `/api/applications/${id}/hold`, { reason, setBy }),
  clearHold: (id: string) => request('DELETE', `/api/applications/${id}/hold`),
  submit: (id: string, partnerMode: string | null) =>
    request<SubmitResponse>('POST', `/api/applications/${id}/submit`, { partnerMode }) as Promise<SubmitResponse>,
  submissions: (id: string) => get<SubmissionRow[]>(`/api/applications/${id}/submissions`).then(r => r ?? []),
  assessment: (id: string) => get<Assessment>(`/api/applications/${id}/assessment`),               // null when none yet
  makeAssessment: (id: string, refresh = false) =>
    request<Assessment>('POST', `/api/applications/${id}/assessment${refresh ? '?refresh=true' : ''}`) as Promise<Assessment>,
  programs: (search: string, page: number, pageSize: number) =>
    get<Paged<ProgramRow>>(`/api/programs?search=${encodeURIComponent(search)}&page=${page}&pageSize=${pageSize}`) as Promise<Paged<ProgramRow>>,
  program: (id: string) => get<ProgramDetail>(`/api/programs/${id}`) as Promise<ProgramDetail>,
  syncPrograms: () => request<SyncReport>('POST', '/api/programs/sync') as Promise<SyncReport>,
  report: () => get<Report>('/api/report') as Promise<Report>,
}

export const PARTNER_MODES = ['accept', 'reject', 'slow', 'timeout', 'duplicate'] as const

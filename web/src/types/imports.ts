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

export interface ImportReport extends ImportCounts {
  runId: string; sourceFilename: string; sourceSha256: string; issues: ImportIssue[]
  applications: { id: string; caseRef: string; applicantName: string | null; applicantEmail: string | null; program: string | null; change: string
    isReady: boolean; blockers: { id: string; message: string }[]; warnings: { id: string; message: string }[] }[]
}

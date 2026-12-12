export type Severity = "Blocking" | "Warning";

export interface RuleResult {
  id: string;
  title: string;
  severity: Severity;
  passed: boolean;
  message: string | null;
}

export interface ApplicationListItem {
  id: string;
  caseRef: string;
  applicantName: string | null;
  applicantEmail: string | null;
  studentRef: string;
  program: string | null;
  isReady: boolean | null;
  checkedAt: string | null;
  blockers: RuleResult[];
  warnings: RuleResult[];
  onHold: boolean;
  holdReason: string | null;
  submissionStatus: SubmissionStatus;
  fileCount: number;
  filesPresent: number;
  noteCount: number;
  latestOutcome: string | null;
}
export type SubmissionStatus =
  | "NotSubmitted"
  | "Submitting"
  | "Accepted"
  | "RejectedByPartner"
  | "Unconfirmed"
  | "Failed";

export interface ApplicationDetail {
  id: string;
  caseRef: string;
  applicant: {
    studentRef: string;
    fullName: string | null;
    email: string | null;
    homeMarket: string | null;
  };
  program: {
    id: string;
    name: string;
    country: string | null;
    deadline: string;
    deadlineSource: "Api" | "ApiEstimated" | "Sample";
  } | null;
  trackedSince: string | null;
  legacyProgress: string | null;
  legacyTargetDeadline: string | null;
  leadSource: string | null;
  submissionStatus: SubmissionStatus;
  hold: {
    onHold: boolean;
    reason: string | null;
    setBy: string | null;
    setAt: string | null;
  };
  readiness: {
    isReady: boolean | null;
    checkedAt: string | null;
    blockers: RuleResult[];
    warnings: RuleResult[];
  };
  files: {
    filename: string;
    isPresent: boolean;
    sizeBytes: number;
    sha256: string | null;
  }[];
  notes: {
    ref: string;
    loggedAt: string | null;
    initials: string | null;
    text: string;
  }[];
  importIssues: string[];
}

export interface SubmissionRow {
  id: string;
  attempt: number;
  idempotencyKey: string;
  outcome: "Accepted" | "Rejected" | "TimedOut" | "Error" | null;
  httpStatus: number | null;
  partnerReference: string | null;
  detail: string | null;
  sentAt: string;
}
export interface SubmitResponse {
  status: SubmissionStatus;
  submission: SubmissionRow;
}

export interface Finding {
  summary: string;
  evidence: { type: "note" | "field"; ref: string }[];
}
export interface Assessment {
  id: string;
  source: "Claude" | "Rules";
  model: string | null;
  fallbackReason: string | null;
  generatedAt: string;
  fromCache: boolean;
  isCurrent: boolean;
  notesConsidered: number;
  droppedFindings: number;
  inputTokens: number | null;
  outputTokens: number | null;
  result: {
    overview: string;
    followUps: Finding[];
    conflicts: Finding[];
    unclear: Finding[];
  };
}

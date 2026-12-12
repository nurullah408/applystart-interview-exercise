export interface Report {
  generatedAt: string
  programs: { program: string; applications: number; ready: number; notReady: number; withMultipleFiles: number
    applicantsAlsoElsewhere: number; multiFileApplicantsAlsoElsewhere: number }[]
  applicants: { studentRef: string; fullName: string | null; email: string | null; applications: number
    readyApplications: number; status: string; detail: string | null }[]
}

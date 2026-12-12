namespace Applystart.Web.Domain;

public enum SubmissionStatus { NotSubmitted, Submitting, Accepted, RejectedByPartner, Unconfirmed, Failed }
public enum SubmissionOutcome { Accepted, Rejected, TimedOut, Error }
public enum ImportIssueKind { Merged, Rejected, Unresolved, OrphanNote, OrphanFile }
public enum DeadlineSource { Api, ApiEstimated, Sample }
public enum AssessmentSource { Claude, Rules }

public class Applicant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string StudentRef { get; set; }      // canonical, e.g. S-001
    public string? FullName { get; set; }
    public string? Email { get; set; }                   // lower-case
    public string? HomeMarket { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<StudentApplication> Applications { get; set; } = [];
}

public class Program
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string ExternalId { get; set; }
    public required string Name { get; set; }
    public string? Country { get; set; }
    public DateOnly Deadline { get; set; }
    public DeadlineSource DeadlineSource { get; set; }
    /// StudyQA university id this program was matched to (null if not linked).
    public int? StudyQaId { get; set; }
    /// Link back to the StudyQA page (their terms ask for attribution).
    public string? SourceUrl { get; set; }
    public DateTimeOffset? SyncedAt { get; set; }
    public List<ProgramAlias> Aliases { get; set; } = [];
}

public class ProgramAlias
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProgramId { get; set; }
    public required string Alias { get; set; }           // normalised
}

public class StudentApplication
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ApplicantId { get; set; }
    public Applicant Applicant { get; set; } = null!;
    public Guid? ProgramId { get; set; }                 // null until resolved
    public Program? Program { get; set; }
    public required string LegacyCaseRef { get; set; }
    public DateOnly? TrackedSince { get; set; }
    public DateOnly? LegacyTargetDeadline { get; set; }
    public string? LegacyProgress { get; set; }
    public string? LeadSource { get; set; }
    public SubmissionStatus SubmissionStatus { get; set; } = SubmissionStatus.NotSubmitted;
    /// Structured staff decision to stop an application going out (e.g. student deciding whether to defer).
    /// Set and cleared by staff only; the import never touches it. Blocks readiness (R7).
    public bool OnHold { get; set; }
    public string? HoldReason { get; set; }
    public string? HoldSetBy { get; set; }
    public DateTimeOffset? HoldSetAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ReadinessResult? Readiness { get; set; }
    public List<ApplicationFile> Files { get; set; } = [];
    public List<ApplicationNote> Notes { get; set; } = [];
    public List<Submission> Submissions { get; set; } = [];
}

public class ApplicationFile
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ApplicationId { get; set; }
    public required string OriginalFilename { get; set; }
    public string? StoredPath { get; set; }              // null if file missing
    public long SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    public bool IsPresent { get; set; }
}

public class ApplicationNote
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ApplicationId { get; set; }
    public required string LegacyNoteRef { get; set; }
    public DateTimeOffset? LoggedAt { get; set; }
    public string? StaffInitials { get; set; }
    public required string Body { get; set; }
}

/// Latest readiness check. Only this table decides "Ready"; notes and assessments never do.
public class ReadinessResult
{
    public Guid ApplicationId { get; set; }
    public bool IsReady { get; set; }
    public string Results { get; set; } = "[]";          // jsonb: per rule pass/fail + message
    public DateTimeOffset CheckedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Submission
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ApplicationId { get; set; }
    public Guid IdempotencyKey { get; set; }
    public int Attempt { get; set; }
    public SubmissionOutcome? Outcome { get; set; }      // null while in flight
    public int? HttpStatus { get; set; }
    public string? PartnerReference { get; set; }
    public string? Detail { get; set; }
    public DateTimeOffset SentAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Assessment
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ApplicationId { get; set; }
    public AssessmentSource Source { get; set; }
    public string? Model { get; set; }                   // Claude model id; null for the rule-based summary
    public string? FallbackReason { get; set; }          // why the rule-based summary was used instead of Claude
    public string InputHash { get; set; } = "";          // same input + model + prompt version => same cached result
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public string Findings { get; set; } = "{}";         // jsonb: the validated result plus validation counters
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class ImportRun
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string SourceFilename { get; set; }
    public required string SourceSha256 { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }
    public int Imported { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Merged { get; set; }
    public int Rejected { get; set; }
    public int Unresolved { get; set; }
    public List<ImportIssue> Issues { get; set; } = [];
}

public class ImportIssue
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ImportRunId { get; set; }
    public required string Sheet { get; set; }
    public int SourceRow { get; set; }
    public string? SubjectRef { get; set; }
    public ImportIssueKind Kind { get; set; }
    public required string Reason { get; set; }
    public string? Source { get; set; }                  // jsonb: the spreadsheet row as written (null on runs from before this was recorded)
}

using Applystart.Web.Domain;

namespace Applystart.Web.Features.Import;

public sealed record ProgramRef(Guid Id, string Name);

public sealed record PlannedApplicant(string Key, string? StudentRef, string? FullName, string? Email, string? HomeMarket);

public sealed record PlannedApplication(
    string CaseRef, string ApplicantKey, Guid? ProgramId, DateOnly? TrackedSince, DateOnly? TargetDeadline,
    string? Progress, string? LeadSource, IReadOnlyList<string> Files);

public sealed record PlannedNote(string NoteRef, string CaseRef, DateTimeOffset? LoggedAt, string? Initials, string Text);

public sealed record PlannedIssue(string Sheet, int Row, string? SubjectRef, ImportIssueKind Kind, string Reason);

public sealed class ImportPlan
{
    public List<PlannedApplicant> Applicants { get; } = [];
    public List<PlannedApplication> Applications { get; } = [];
    public List<PlannedNote> Notes { get; } = [];
    public List<PlannedIssue> Issues { get; } = [];

    public int Merged => Issues.Count(i => i.Kind == ImportIssueKind.Merged);
    public int Rejected => Issues.Count(i => i.Kind == ImportIssueKind.Rejected);
    /// Distinct records (applications or notes) left needing a staff decision.
    public int Unresolved => Issues
        .Where(i => i.Kind is ImportIssueKind.Unresolved or ImportIssueKind.OrphanNote)
        .Select(i => i.SubjectRef).Distinct().Count();
}

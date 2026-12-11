namespace Applystart.Web.Features.Assessment;

/// One thing a finding rests on: a note (by its ref, e.g. N-04) or a record field (by a fixed name).
public sealed record EvidenceRef(string Type, string Ref);

public sealed record Finding(string Summary, List<EvidenceRef> Evidence);

/// The assessment output. Deliberately has NO readiness, "ready to send" or status field: it is advice for staff and
/// can never be mistaken for, or feed into, the readiness result.
public sealed record AssessmentResult(string Overview, List<Finding> FollowUps, List<Finding> Conflicts, List<Finding> Unclear);

public sealed record NoteInput(string Ref, string? LoggedAt, string? Initials, string Text);

/// Everything the assessment may see, for ONE application only. Other applications of the same student are never
/// included: notes can explicitly say not to carry updates across (N-12 on A-1006).
public sealed record AssessmentInput(string CaseRef, IReadOnlyDictionary<string, string> Fields, IReadOnlyList<NoteInput> Notes)
{
    public const string NoteType = "note";
    public const string FieldType = "field";

    /// Field names a finding is allowed to cite.
    public static readonly string[] FieldNames =
        ["applicant.name", "applicant.email", "program", "files", "tracked_since", "legacy_progress",
         "legacy_target_deadline", "hold", "import_issues"];
}

public sealed record ProviderResult(AssessmentResult Result, string Source, string? Model, long? InputTokens, long? OutputTokens);

public class AssessmentUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface IAssessmentProvider
{
    Task<ProviderResult> AssessAsync(AssessmentInput input, CancellationToken ct);
}

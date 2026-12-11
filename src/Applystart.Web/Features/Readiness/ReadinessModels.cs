namespace Applystart.Web.Features.Readiness;

public enum RuleSeverity { Blocking, Warning }

/// <summary>Everything the rules may look at. Deliberately excludes notes, assessments and legacy Progress.</summary>
public sealed record ReadinessInput(
    string? ApplicantName,
    string? ApplicantEmail,
    bool ProgramResolved,
    DateOnly? ProgramDeadline,
    Domain.DeadlineSource? DeadlineSource,
    DateOnly? LegacyTargetDeadline,
    IReadOnlyList<FileState> Files,
    IReadOnlyList<string> UnresolvedIssues,
    DateOnly Today,
    bool OnHold = false,
    string? HoldReason = null);

public sealed record FileState(string OriginalFilename, bool IsPresent);

public sealed record RuleResult(string Id, string Title, RuleSeverity Severity, bool Passed, string? Message);

public sealed record ReadinessOutcome(bool IsReady, IReadOnlyList<RuleResult> Results)
{
    public IEnumerable<RuleResult> Failures => Results.Where(r => !r.Passed);
}

public interface IReadinessRule
{
    string Id { get; }
    string Title { get; }
    RuleSeverity Severity { get; }
    RuleResult Evaluate(ReadinessInput input);
}

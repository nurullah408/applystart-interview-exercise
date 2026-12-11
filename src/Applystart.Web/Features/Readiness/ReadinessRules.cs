namespace Applystart.Web.Features.Readiness;

public abstract class ReadinessRule(string id, string title, RuleSeverity severity = RuleSeverity.Blocking) : IReadinessRule
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public RuleSeverity Severity { get; } = severity;
    public abstract RuleResult Evaluate(ReadinessInput input);
    protected RuleResult Pass() => new(Id, Title, Severity, true, null);
    protected RuleResult Fail(string message) => new(Id, Title, Severity, false, message);
}

/// R1: the partner must be able to identify and contact the student.
public sealed class ApplicantIdentifiedRule() : ReadinessRule("R1", "Applicant has name and email")
{
    public override RuleResult Evaluate(ReadinessInput i) =>
        string.IsNullOrWhiteSpace(i.ApplicantName) || string.IsNullOrWhiteSpace(i.ApplicantEmail)
            ? Fail("Add the student's name and email.") : Pass();
}

/// R2: exactly one known program; ambiguous names (e.g. "UW") are never guessed.
public sealed class ProgramResolvedRule() : ReadinessRule("R2", "Program is resolved")
{
    public override RuleResult Evaluate(ReadinessInput i) =>
        i.ProgramResolved ? Pass() : Fail("Program is unclear. Choose the correct program.");
}

/// R3: deadline has not passed (the deadline day itself is still open).
/// Passes when there is no program: R2 already reports that, so we avoid a duplicate message.
public sealed class DeadlineNotPassedRule() : ReadinessRule("R3", "Program deadline has not passed")
{
    public override RuleResult Evaluate(ReadinessInput i) =>
        i.ProgramDeadline is { } d && d < i.Today ? Fail("The program deadline has passed.") : Pass();
}

/// R4: at least one attached file exists on disk. A filename in the tracker is not a file.
public sealed class HasFileRule() : ReadinessRule("R4", "At least one file on record")
{
    public override RuleResult Evaluate(ReadinessInput i) =>
        i.Files.Any(f => f.IsPresent) ? Pass() : Fail("No documents on file. Obtain the missing file.");
}

/// R5: a partial package must not go out silently.
public sealed class NoMissingFilesRule() : ReadinessRule("R5", "No listed file is missing")
{
    public override RuleResult Evaluate(ReadinessInput i)
    {
        var missing = i.Files.Where(f => !f.IsPresent).Select(f => f.OriginalFilename).ToList();
        return missing.Count == 0 ? Pass()
            : Fail($"Listed but missing: {string.Join(", ", missing)}.");
    }
}

/// R6: data we could not verify during import must be resolved first.
public sealed class NoImportIssuesRule() : ReadinessRule("R6", "No unresolved import issue")
{
    public override RuleResult Evaluate(ReadinessInput i) =>
        i.UnresolvedIssues.Count == 0 ? Pass()
            : Fail($"The import flagged this record. Resolve: {string.Join("; ", i.UnresolvedIssues)}");
}

/// R7: staff placed the application on hold. A structured, deliberate decision, unlike free-text notes.
public sealed class NotOnHoldRule() : ReadinessRule("R7", "Application is not on hold")
{
    public override RuleResult Evaluate(ReadinessInput i) =>
        i.OnHold ? Fail($"On hold: {i.HoldReason}. Clear the hold before sending.") : Pass();
}

/// W1 (non-blocking): the spreadsheet's target date disagrees with the program deadline.
public sealed class TargetDeadlineMismatchWarning() : ReadinessRule("W1", "Legacy target matches program deadline", RuleSeverity.Warning)
{
    public override RuleResult Evaluate(ReadinessInput i) =>
        i.LegacyTargetDeadline is { } t && i.ProgramDeadline is { } p && t != p
            ? Fail($"Tracker target deadline ({t:yyyy-MM-dd}) differs from the program deadline ({p:yyyy-MM-dd}).")
            : Pass();
}

/// W2 (non-blocking): the program deadline is not confirmed by the program itself.
public sealed class UnconfirmedDeadlineWarning() : ReadinessRule("W2", "Program deadline is confirmed", RuleSeverity.Warning)
{
    public override RuleResult Evaluate(ReadinessInput i) => i.DeadlineSource switch
    {
        Domain.DeadlineSource.Sample => Fail("The program deadline is a sample date, not confirmed by the program source."),
        Domain.DeadlineSource.ApiEstimated => Fail("The program deadline is estimated from last year's published intake. Confirm it with the program."),
        _ => Pass(),
    };
}

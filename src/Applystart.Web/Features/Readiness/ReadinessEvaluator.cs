namespace Applystart.Web.Features.Readiness;

/// Pure: runs every rule (never stops at the first failure) so staff see all reasons at once.
public sealed class ReadinessEvaluator(IEnumerable<IReadinessRule> rules)
{
    public static IReadOnlyList<IReadinessRule> DefaultRules { get; } =
    [
        new ApplicantIdentifiedRule(), new ProgramResolvedRule(), new DeadlineNotPassedRule(),
        new HasFileRule(), new NoMissingFilesRule(), new NoImportIssuesRule(), new NotOnHoldRule(),
        new TargetDeadlineMismatchWarning(), new UnconfirmedDeadlineWarning(),
    ];

    private readonly IReadOnlyList<IReadinessRule> _rules = rules.ToList();

    public ReadinessEvaluator() : this(DefaultRules) { }

    public ReadinessOutcome Evaluate(ReadinessInput input)
    {
        var results = _rules.Select(r => r.Evaluate(input)).ToList();
        var ready = results.All(r => r.Passed || r.Severity == RuleSeverity.Warning);
        return new ReadinessOutcome(ready, results);
    }
}

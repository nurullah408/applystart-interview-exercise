using Applystart.Web.Domain;
using Applystart.Web.Features.Readiness;

namespace Applystart.Web.Tests.Readiness;

public class ReadinessEvaluatorTests
{
    private static readonly DateOnly Today = new(2027, 1, 20);
    private readonly ReadinessEvaluator _sut = new();

    private static ReadinessInput Good() => new(
        "Maya Sen", "maya.sen@example.test", true,
        new DateOnly(2027, 3, 15), DeadlineSource.Api, new DateOnly(2027, 3, 15),
        [new FileState("A-1001.pdf", true)], [], Today);

    private static IEnumerable<string> FailedIds(ReadinessOutcome o) => o.Failures.Select(f => f.Id);

    [Fact]
    public void Good_application_is_ready_with_no_failures()
    {
        var o = _sut.Evaluate(Good());
        Assert.True(o.IsReady);
        Assert.Empty(o.Failures);
    }

    [Theory]
    [InlineData(null, "a@b.test")]
    [InlineData("  ", "a@b.test")]
    [InlineData("Name", null)]
    [InlineData("Name", "")]
    public void R1_requires_name_and_email(string? name, string? email)
    {
        var o = _sut.Evaluate(Good() with { ApplicantName = name, ApplicantEmail = email });
        Assert.False(o.IsReady);
        Assert.Contains("R1", FailedIds(o));
    }

    [Fact]
    public void R2_fails_for_unresolved_program_without_duplicate_R3_noise()
    {
        var o = _sut.Evaluate(Good() with { ProgramResolved = false, ProgramDeadline = null, DeadlineSource = null });
        Assert.False(o.IsReady);
        Assert.Equal(["R2"], FailedIds(o));
    }

    [Fact]
    public void R3_deadline_day_itself_is_still_open_but_yesterday_is_not()
    {
        Assert.True(_sut.Evaluate(Good() with { ProgramDeadline = Today, LegacyTargetDeadline = Today }).IsReady);
        var late = _sut.Evaluate(Good() with { ProgramDeadline = Today.AddDays(-1), LegacyTargetDeadline = Today.AddDays(-1) });
        Assert.False(late.IsReady);
        Assert.Contains("R3", FailedIds(late));
    }

    [Fact]
    public void R4_and_R5_fail_when_the_only_listed_file_is_missing()
    {
        var o = _sut.Evaluate(Good() with { Files = [new FileState("A-1008.pdf", false)] });
        Assert.False(o.IsReady);
        Assert.Equal(["R4", "R5"], FailedIds(o));
        Assert.Contains("A-1008.pdf", o.Failures.First(f => f.Id == "R5").Message);
    }

    [Fact]
    public void R5_blocks_a_partial_package_even_when_one_file_exists()
    {
        var o = _sut.Evaluate(Good() with { Files = [new FileState("a.pdf", true), new FileState("b.pdf", false)] });
        Assert.False(o.IsReady);
        Assert.Equal(["R5"], FailedIds(o));
    }

    [Fact]
    public void R4_fails_when_there_are_no_files_at_all()
    {
        var o = _sut.Evaluate(Good() with { Files = [] });
        Assert.Equal(["R4"], FailedIds(o));
    }

    [Fact]
    public void R6_blocks_and_includes_the_import_reason()
    {
        var o = _sut.Evaluate(Good() with { UnresolvedIssues = ["Tracked Since '2027-02-30' is not a valid date"] });
        Assert.False(o.IsReady);
        Assert.Contains("2027-02-30", o.Failures.Single().Message);
    }

    [Fact]
    public void R7_blocks_on_hold_and_shows_the_reason()
    {
        var o = _sut.Evaluate(Good() with { OnHold = true, HoldReason = "Student deciding whether to defer" });
        Assert.False(o.IsReady);
        var f = o.Failures.Single();
        Assert.Equal("R7", f.Id);
        Assert.Contains("defer", f.Message);
    }

    [Fact]
    public void Warnings_are_reported_but_never_block()
    {
        var o = _sut.Evaluate(Good() with
        {
            DeadlineSource = DeadlineSource.Sample,
            LegacyTargetDeadline = new DateOnly(2027, 4, 1),
        });
        Assert.True(o.IsReady);
        Assert.Equal(["W1", "W2"], FailedIds(o));
        Assert.All(o.Failures, f => Assert.Equal(RuleSeverity.Warning, f.Severity));
    }

    [Fact]
    public void All_failures_are_collected_not_just_the_first()
    {
        var o = _sut.Evaluate(Good() with
        {
            ApplicantEmail = null, ProgramResolved = false, ProgramDeadline = null, Files = [], UnresolvedIssues = ["x"],
        });
        Assert.Equal(["R1", "R2", "R4", "R6"], FailedIds(o));
    }

    [Fact]
    public void Default_rule_set_contains_every_documented_rule()
    {
        Assert.Equal(["R1", "R2", "R3", "R4", "R5", "R6", "R7", "W1", "W2"],
            ReadinessEvaluator.DefaultRules.Select(r => r.Id));
    }
}

using Applystart.Web.Domain;
using Applystart.Web.Features.Assessment;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Tests.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Applystart.Web.Tests.Assessment;

public sealed class AssessmentServiceTests : IAsyncLifetime, IDisposable
{
    private readonly PostgresFixture pg = new();
    private readonly string _storage = Path.Combine(Path.GetTempPath(), $"applystart-test-{Guid.NewGuid():N}");

    public async Task InitializeAsync()
    {
        await pg.InitializeAsync();
        if (!PostgresFixture.Available) return;
        await using var db = pg.NewContext();
        var svc = new ImportService(db, new ImportPlanner(), new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);
        await using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        await svc.RunAsync(fs, "x.xlsx", TestPaths.FilesDir, _storage);
    }
    public Task DisposeAsync() => pg.DisposeAsync();
    public void Dispose() { if (Directory.Exists(_storage)) Directory.Delete(_storage, true); }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 25, 9, 0, 0, TimeSpan.Zero);
    }
    private static readonly TimeProvider Clock = new FixedClock();

    /// Stands in for Claude: records what it was sent and returns a canned (possibly bad) answer.
    private sealed class FakeClaude(Func<AssessmentInput, AssessmentResult>? answer = null, Exception? throws = null) : IAssessmentProvider
    {
        public List<AssessmentInput> Calls { get; } = [];
        public Task<ProviderResult> AssessAsync(AssessmentInput input, CancellationToken ct)
        {
            Calls.Add(input);
            if (throws is not null) throw throws;
            var r = answer?.Invoke(input) ?? new AssessmentResult("Fine.", [], [], []);
            return Task.FromResult(new ProviderResult(r, "Claude", "fake-model", 1200, 340));
        }
    }

    private AssessmentService Svc(Infrastructure.AppDbContext db, FakeClaude claude) =>
        new(db, claude, new RuleBasedAssessmentProvider(), Options.Create(new AssessmentOptions { Model = "fake-model" }), Clock);

    private async Task<Guid> IdOf(string caseRef)
    {
        await using var db = pg.NewContext();
        return (await db.StudentApplications.SingleAsync(a => a.LegacyCaseRef == caseRef)).Id;
    }

    [PostgresFact]
    public async Task Invented_citations_are_removed_before_anything_is_stored()
    {
        var claude = new FakeClaude(_ => new AssessmentResult("Overview",
            [new("Real", [new("note", "N-20")]), new("Fake note", [new("note", "N-01")]), new("Fake field", [new("field", "salary")])],
            [], []));                                                   // N-01 belongs to A-1001, not A-1013
        await using var db = pg.NewContext();
        var dto = (await Svc(db, claude).GenerateAsync(await IdOf("A-1013"), false))!;

        Assert.Equal(["Real"], dto.Result.FollowUps.Select(f => f.Summary));
        Assert.Equal(2, dto.DroppedFindings);
        Assert.Equal("Claude", dto.Source);
        Assert.Equal("fake-model", dto.Model);
        Assert.Equal((1200L, 340L), (dto.InputTokens, dto.OutputTokens));

        await using var check = pg.NewContext();
        Assert.DoesNotContain("N-01", (await check.Assessments.SingleAsync()).Findings);   // the stored copy is the cleaned one
    }

    [PostgresFact]
    public async Task Only_this_applications_notes_are_sent_never_the_same_students_other_application()
    {
        var claude = new FakeClaude();
        await using var db = pg.NewContext();
        await Svc(db, claude).GenerateAsync(await IdOf("A-1006"), false);   // Maya's UW application; N-11, N-12 only

        var sent = Assert.Single(claude.Calls);
        Assert.Equal("A-1006", sent.CaseRef);
        Assert.Equal(["N-11", "N-12"], sent.Notes.Select(n => n.Ref));      // not N-01..N-03 from her Arizona application
        Assert.Equal("University of Washington - Seattle", sent.Fields["program"]);
    }

    [PostgresFact]
    public async Task An_assessment_never_changes_readiness_holds_or_submission_status()
    {
        var id = await IdOf("A-1013");
        async Task<(bool, string, DateTimeOffset, bool, SubmissionStatus)> Snapshot()
        {
            await using var c = pg.NewContext();
            var r = await c.ReadinessResults.AsNoTracking().SingleAsync(x => x.ApplicationId == id);
            var a = await c.StudentApplications.AsNoTracking().SingleAsync(x => x.Id == id);
            return (r.IsReady, r.Results, r.CheckedAt, a.OnHold, a.SubmissionStatus);
        }
        var before = await Snapshot();
        Assert.True(before.Item1);                                          // A-1013 is Ready although its note says "Hold"

        // Even an answer that screams "do not send" cannot move readiness.
        var claude = new FakeClaude(_ => new AssessmentResult("Hold before sending!", [new("Hold for a decision", [new("note", "N-20")])], [], []));
        await using (var db = pg.NewContext()) await Svc(db, claude).GenerateAsync(id, false);
        await using (var db = pg.NewContext()) await new RuleBasedAssessmentProvider().AssessAsync(
            AssessmentInputBuilder.Build(await db.StudentApplications.Include(a => a.Applicant).Include(a => a.Files).Include(a => a.Notes).SingleAsync(a => a.Id == id), []), default);

        Assert.Equal(before, await Snapshot());
        Assert.True((await Snapshot()).Item1);
    }

    [PostgresFact]
    public async Task The_same_input_is_served_from_cache_without_calling_claude_again()
    {
        var claude = new FakeClaude();
        var id = await IdOf("A-1002");
        await using var db = pg.NewContext();
        var first = (await Svc(db, claude).GenerateAsync(id, false))!;
        await using var db2 = pg.NewContext();
        var second = (await Svc(db2, claude).GenerateAsync(id, false))!;

        Assert.Single(claude.Calls);
        Assert.False(first.FromCache);
        Assert.True(second.FromCache);
        Assert.Equal(first.Id, second.Id);

        await using var db3 = pg.NewContext();
        await Svc(db3, claude).GenerateAsync(id, refresh: true);
        Assert.Equal(2, claude.Calls.Count);                                // explicit refresh does call again
    }

    [PostgresFact]
    public async Task A_changed_note_or_a_hold_invalidates_the_cache()
    {
        var claude = new FakeClaude();
        var id = await IdOf("A-1002");
        await using (var db = pg.NewContext()) await Svc(db, claude).GenerateAsync(id, false);
        await using (var db = pg.NewContext())
        {
            (await db.ApplicationNotes.SingleAsync(n => n.LegacyNoteRef == "N-06")).Body += " Update: still unresolved.";
            await db.SaveChangesAsync();
        }
        await using (var db = pg.NewContext()) await Svc(db, claude).GenerateAsync(id, false);
        Assert.Equal(2, claude.Calls.Count);
    }

    [PostgresFact]
    public async Task Any_claude_failure_falls_back_to_the_rule_based_summary_and_says_why()
    {
        foreach (var failure in new Exception[]
        {
            new AssessmentUnavailableException("No Anthropic credentials are configured."),
            new HttpRequestException("network down"),
            new InvalidOperationException("boom"),
        })
        {
            await using var db = pg.NewContext();
            var dto = (await Svc(db, new FakeClaude(throws: failure)).GenerateAsync(await IdOf("A-1010"), true))!;
            Assert.Equal("Rules", dto.Source);
            Assert.Null(dto.Model);
            Assert.False(string.IsNullOrWhiteSpace(dto.FallbackReason));
            Assert.Contains(dto.Result.FollowUps, f => f.Evidence.Any(e => e.Ref == "applicant.email"));   // A-1010 has no email
        }
    }

    [PostgresFact]
    public async Task A_fallback_result_is_not_cached_so_the_next_click_retries_claude()
    {
        var id = await IdOf("A-1010");
        await using (var db = pg.NewContext()) await Svc(db, new FakeClaude(throws: new HttpRequestException("down"))).GenerateAsync(id, false);
        var working = new FakeClaude();
        await using var db2 = pg.NewContext();
        var dto = (await Svc(db2, working).GenerateAsync(id, false))!;
        Assert.Single(working.Calls);
        Assert.Equal("Claude", dto.Source);
    }

    [PostgresFact]
    public async Task A_stored_assessment_is_current_until_the_record_changes_then_it_says_so()
    {
        var id = await IdOf("A-1013");
        await using (var db = pg.NewContext()) await Svc(db, new FakeClaude()).GenerateAsync(id, false);

        await using (var db = pg.NewContext())
            Assert.True((await Svc(db, new FakeClaude()).LatestAsync(id))!.IsCurrent);      // nothing changed

        await using (var db = pg.NewContext())
        {
            var hold = new Features.Applications.HoldService(db, new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);
            await hold.SetAsync(id, new Features.Applications.HoldRequest("Student deferring", "JT"));
        }

        await using (var db = pg.NewContext())
        {
            var latest = (await Svc(db, new FakeClaude()).LatestAsync(id))!;
            Assert.False(latest.IsCurrent);                                                 // the hold is new information
            Assert.Equal("Claude", latest.Source);                                          // the old result is still returned, but labelled stale
        }
    }

    [PostgresFact]
    public async Task Unknown_application_is_null()
    {
        await using var db = pg.NewContext();
        Assert.Null(await Svc(db, new FakeClaude()).GenerateAsync(Guid.NewGuid(), false));
    }

    // ---- the rule-based summary on the real notes ----

    private async Task<AssessmentResult> RulesFor(string caseRef)
    {
        await using var db = pg.NewContext();
        var app = await db.StudentApplications.AsNoTracking().Include(a => a.Applicant).Include(a => a.Program).Include(a => a.Files).Include(a => a.Notes)
            .SingleAsync(a => a.LegacyCaseRef == caseRef);
        var issues = await db.ImportIssues.Where(i => i.SubjectRef == caseRef && i.Kind == ImportIssueKind.Unresolved).Select(i => i.Reason).ToListAsync();
        var input = AssessmentInputBuilder.Build(app, issues);
        var r = (await new RuleBasedAssessmentProvider().AssessAsync(input, default)).Result;
        return AssessmentValidator.Validate(r, input).Result;               // exactly what the service would store
    }

    [PostgresFact]
    public async Task Rules_flag_the_hold_note_on_A1013_with_its_evidence()
    {
        var r = await RulesFor("A-1013");
        Assert.Contains(r.FollowUps, f => f.Evidence.Contains(new EvidenceRef("note", "N-20")));
    }

    [PostgresFact]
    public async Task Rules_flag_the_contradicting_sponsor_notes_on_A1002_as_a_conflict()
    {
        var r = await RulesFor("A-1002");
        var c = Assert.Single(r.Conflicts);
        Assert.Contains(c.Evidence, e => e.Ref == "N-04");
        Assert.Contains(c.Evidence, e => e.Ref == "N-05");                  // same timestamp, different people, signed vs unsigned
    }

    [PostgresFact]
    public async Task Rules_flag_the_missing_file_and_the_missing_email_and_the_ambiguous_program()
    {
        var a1008 = await RulesFor("A-1008");
        Assert.Contains(a1008.FollowUps, f => f.Evidence.Contains(new EvidenceRef("field", "files")));
        var a1009 = await RulesFor("A-1009");
        Assert.Contains(a1009.Unclear, f => f.Evidence.Contains(new EvidenceRef("field", "program")));
    }

    [PostgresFact]
    public async Task Rules_admit_they_cannot_tell_when_a_later_note_closed_an_item()
    {
        var r = await RulesFor("A-1001");                                   // N-01 missing page -> N-03 all pages present
        Assert.Contains(r.Unclear, f => f.Summary.Contains("cannot tell which item"));
    }

    [PostgresFact]
    public async Task Rules_stay_quiet_for_an_application_with_nothing_open()
    {
        var r = await RulesFor("A-1005");                                   // "no open items in this handover"
        Assert.Empty(r.Conflicts);
        Assert.DoesNotContain(r.FollowUps, f => f.Evidence.Any(e => e.Ref == "N-10"));
    }
}

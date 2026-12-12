using Applystart.Web.Features.Applications;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Tests.Import;

namespace Applystart.Web.Tests.Applications;

public sealed class ImportIssueViewTests : IAsyncLifetime, IDisposable
{
    private readonly PostgresFixture pg = new();
    private readonly string _storage = Path.Combine(Path.GetTempPath(), $"applystart-test-{Guid.NewGuid():N}");
    private ImportReport _report = null!;

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 25, 9, 0, 0, TimeSpan.Zero);
    }
    private static readonly TimeProvider Clock = new FixedClock();

    public async Task InitializeAsync()
    {
        await pg.InitializeAsync();
        if (!PostgresFixture.Available) return;
        await using var db = pg.NewContext();
        var svc = new ImportService(db, new ImportPlanner(), new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);
        await using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        _report = await svc.RunAsync(fs, "x.xlsx", TestPaths.FilesDir, _storage);
    }
    public Task DisposeAsync() => pg.DisposeAsync();
    public void Dispose() { if (Directory.Exists(_storage)) Directory.Delete(_storage, true); }

    private async Task<LatestImportDto> LatestAsync()
    {
        await using var db = pg.NewContext();
        return (await new ApplicationQueries(db).LatestImportAsync())!;
    }

    [PostgresFact]
    public async Task An_imported_record_shows_who_it_is_with_name_email_program_and_a_link()
    {
        var a1011 = (await LatestAsync()).Issues.Single(i => i.SubjectRef == "A-1011" && i.Kind == "Unresolved");
        Assert.Equal("Omar Khalil", a1011.ApplicantName);
        Assert.Equal("omar.khalil@example.test", a1011.ApplicantEmail);
        Assert.Equal("University of Michigan - Ann Arbor", a1011.Program);
        Assert.NotNull(a1011.ApplicationId);                           // the page links to the application
        Assert.Contains("blocked from sending", a1011.NextStep);
    }

    [PostgresFact]
    public async Task An_ambiguous_program_has_the_person_but_no_program()
    {
        var a1009 = (await LatestAsync()).Issues.Single(i => i.SubjectRef == "A-1009" && i.Kind == "Unresolved");
        Assert.Equal("Nia Baptiste", a1009.ApplicantName);
        Assert.Equal("nia.baptiste@example.test", a1009.ApplicantEmail);
        Assert.Null(a1009.Program);
        Assert.Equal("UW", a1009.Source!.ProgramText);                 // what the sheet said, so staff see the ambiguity
    }

    [PostgresFact]
    public async Task A_note_issue_resolves_to_the_student_through_the_note()
    {
        // N-01..N-03 belong to A-1001; a merged duplicate note, if any, must lead to a person too.
        var merged = (await LatestAsync()).Issues.Where(i => i.Sheet == "Staff Notes" && i.Kind == "Merged").ToList();
        Assert.All(merged, i => Assert.NotNull(i.ApplicantName));
    }

    [PostgresFact]
    public async Task Unimported_records_have_no_application_but_carry_their_source()
    {
        var issues = (await LatestAsync()).Issues;
        var rejected = issues.Single(i => i.SubjectRef == "A-1012" && i.Kind == "Rejected");
        Assert.Null(rejected.ApplicationId);
        Assert.Null(rejected.ApplicantName);
        Assert.Equal("Arizona State University", rejected.Source!.ProgramText);

        var n22 = issues.Single(i => i.SubjectRef == "N-22");
        Assert.Null(n22.ApplicationId);
        Assert.Equal("A-1099", n22.Source!.ClaimedCaseRef);
        Assert.Contains("can't find the application", n22.Source.NoteText);
        Assert.Contains("Not attached", n22.NextStep);

        Assert.Equal("A-1012", issues.Single(i => i.Kind == "OrphanFile").Source!.ClaimedCaseRef);
    }

    [PostgresFact]
    public async Task The_import_response_and_the_reloaded_latest_run_show_the_same_issues()
    {
        var latest = await LatestAsync();
        Assert.Equal(_report.Issues.Count, latest.Issues.Count);
        Assert.Equal(_report.Issues, latest.Issues);                  // same builder, same order, same content
        Assert.Contains(_report.Applications, a => a.CaseRef == "A-1009" && a.ApplicantEmail == "nia.baptiste@example.test");
    }
}

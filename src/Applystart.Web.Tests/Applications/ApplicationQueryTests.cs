using Applystart.Web.Features.Applications;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Tests.Import;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Tests.Applications;

public sealed class ApplicationQueryTests : IAsyncLifetime, IDisposable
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

    private async Task<Guid> IdOf(string caseRef)
    {
        await using var db = pg.NewContext();
        return (await db.StudentApplications.SingleAsync(a => a.LegacyCaseRef == caseRef)).Id;
    }

    [PostgresFact]
    public async Task List_has_all_13_applications_and_matches_the_stored_readiness()
    {
        await using var db = pg.NewContext();
        var list = await new ApplicationQueries(db).ListAsync();
        Assert.Equal(13, list.Count);
        Assert.Equal(9, list.Count(a => a.IsReady == true));
        Assert.Equal(["A-1008", "A-1009", "A-1010", "A-1011"], list.Where(a => a.IsReady == false).Select(a => a.CaseRef).Order());
        var a1008 = list.Single(a => a.CaseRef == "A-1008");
        Assert.Equal((1, 0), (a1008.FileCount, a1008.FilesPresent));   // its one listed file is not in the export folder
        Assert.Contains(a1008.Blockers, b => b.Id == "R5");
        Assert.Equal(["N-20"], await NoteRefs("A-1013"));
        Assert.Equal(1, list.Single(a => a.CaseRef == "A-1013").NoteCount);
        Assert.Equal("maya.sen@example.test", list.Single(a => a.CaseRef == "A-1001").ApplicantEmail);
        Assert.Null(list.Single(a => a.CaseRef == "A-1010").ApplicantEmail);          // the one applicant with no email
    }

    private async Task<string[]> NoteRefs(string caseRef)
    {
        await using var db = pg.NewContext();
        return (await new ApplicationQueries(db).GetAsync(await IdOf(caseRef)))!.Notes.Select(n => n.Ref).ToArray();
    }

    [PostgresFact]
    public async Task Detail_has_only_this_applications_notes_in_order_and_the_program_deadline()
    {
        Assert.Equal(["N-11", "N-12"], await NoteRefs("A-1006"));
        Assert.Equal(["N-01", "N-02", "N-03"], await NoteRefs("A-1001"));

        await using var db = pg.NewContext();
        var d = (await new ApplicationQueries(db).GetAsync(await IdOf("A-1001")))!;
        Assert.Equal("Arizona State University", d.Program!.Name);
        Assert.Equal("S-001", d.Applicant.StudentRef);
        Assert.NotNull(d.LegacyTargetDeadline);                 // shown next to the program deadline so the W1 warning makes sense
        Assert.Equal(2, d.Files.Count);
        Assert.True(d.Readiness.IsReady);
    }

    [PostgresFact]
    public async Task Detail_explains_why_an_application_is_not_ready_with_typed_rules_and_import_issues()
    {
        await using var db = pg.NewContext();
        var d = (await new ApplicationQueries(db).GetAsync(await IdOf("A-1009")))!;
        Assert.False(d.Readiness.IsReady);
        Assert.Contains(d.Readiness.Blockers, b => b.Id == "R2");
        Assert.Contains(d.Readiness.Blockers, b => b.Id == "R6");
        Assert.All(d.Readiness.Blockers, b => Assert.Equal(RuleSeverity.Blocking, b.Severity));
        Assert.NotEmpty(d.ImportIssues);
        Assert.Null(d.Program);
    }

    [PostgresFact]
    public async Task Unknown_application_is_null()
    {
        await using var db = pg.NewContext();
        Assert.Null(await new ApplicationQueries(db).GetAsync(Guid.NewGuid()));
    }

    [PostgresFact]
    public async Task Reading_never_changes_stored_readiness()
    {
        async Task<List<(Guid, bool, DateTimeOffset, string)>> Snapshot()
        {
            await using var c = pg.NewContext();
            return (await c.ReadinessResults.AsNoTracking().OrderBy(r => r.ApplicationId).ToListAsync())
                .Select(r => (r.ApplicationId, r.IsReady, r.CheckedAt, r.Results)).ToList();
        }
        var before = await Snapshot();
        await using (var db = pg.NewContext())
        {
            var q = new ApplicationQueries(db);
            await q.ListAsync();
            foreach (var a in await q.ListAsync()) await q.GetAsync(a.Id);
            await q.LatestImportAsync();
        }
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task Latest_import_keeps_rejected_and_orphan_issues_visible_after_the_response_is_gone()
    {
        await using var db = pg.NewContext();
        var r = (await new ApplicationQueries(db).LatestImportAsync())!;
        Assert.Equal((13, 0, 0), (r.Imported, r.Updated, r.Unchanged));
        Assert.Equal(1, r.Rejected);
        Assert.Contains(r.Issues, i => i.Kind == "OrphanFile" && i.SubjectRef == "A-1012.pdf");
        Assert.Contains(r.Issues, i => i.Kind == "Rejected" && i.SubjectRef == "A-1012");
        Assert.Contains(r.Issues, i => i.Kind == "OrphanNote" && i.SubjectRef == "N-19");
        Assert.Contains(r.Issues, i => i.Kind == "OrphanNote" && i.SubjectRef == "N-22");
    }

    [PostgresFact]
    public async Task Latest_import_is_null_before_any_import()
    {
        await using var fresh = new PostgresFixture();
        await fresh.InitializeAsync();
        await using var db = fresh.NewContext();
        Assert.Null(await new ApplicationQueries(db).LatestImportAsync());
    }
}

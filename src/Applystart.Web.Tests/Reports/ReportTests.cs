using Applystart.Web.Features.Applications;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Features.Reports;
using Applystart.Web.Tests.Import;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Tests.Reports;

public sealed class ReportTests : IAsyncLifetime, IDisposable
{
    private readonly PostgresFixture pg = new();
    private readonly string _storage = Path.Combine(Path.GetTempPath(), $"applystart-test-{Guid.NewGuid():N}");
    public Task InitializeAsync() => pg.InitializeAsync();
    public Task DisposeAsync() => pg.DisposeAsync();
    public void Dispose() { if (Directory.Exists(_storage)) Directory.Delete(_storage, true); }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 25, 9, 0, 0, TimeSpan.Zero);
    }
    private static readonly TimeProvider Clock = new FixedClock();

    private async Task ImportAsync()
    {
        await using var db = pg.NewContext();
        var svc = new ImportService(db, new ImportPlanner(), new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);
        await using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        await svc.RunAsync(fs, "x.xlsx", TestPaths.FilesDir, _storage);
    }

    private async Task<Report> ReportAsync()
    {
        await using var db = pg.NewContext();
        return await new ReportService(db, Clock).BuildAsync();
    }

    [PostgresFact]
    public async Task Program_report_matches_the_imported_data()
    {
        await ImportAsync();
        var r = await ReportAsync();
        var rows = r.Programs.ToDictionary(p => p.Program);

        // (applications, ready, not ready, >1 file, applicants also applying elsewhere, of those with >1 file)
        static (int, int, int, int, int, int) T(ProgramReportRow p) =>
            (p.Applications, p.Ready, p.NotReady, p.WithMultipleFiles, p.ApplicantsAlsoElsewhere, p.MultiFileApplicantsAlsoElsewhere);
        Assert.Equal((2, 1, 1, 1, 1, 1), T(rows["Arizona State University"]));           // Maya also at UW; A-1001 has 2 files
        Assert.Equal((2, 2, 0, 0, 1, 0), T(rows["University of Washington - Seattle"]));  // Maya again, but A-1006 has one file
        Assert.Equal((2, 1, 1, 0, 0, 0), T(rows["University of Michigan - Ann Arbor"]));
        Assert.Equal((2, 1, 1, 0, 0, 0), T(rows["Boston University"]));
        Assert.Equal((2, 2, 0, 1, 0, 0), T(rows["University of Illinois Urbana-Champaign"])); // A-1005 has 2 files but Mei applies once
        Assert.Equal((2, 2, 0, 0, 0, 0), T(rows["University of Wisconsin - Madison"]));
        Assert.Equal((1, 0, 1, 0, 0, 0), T(rows["(program not resolved)"]));                 // A-1009 is not lost

        Assert.Equal(13, r.Programs.Sum(p => p.Applications));                            // every application appears exactly once
        Assert.Equal(9, r.Programs.Sum(p => p.Ready));
        Assert.All(r.Programs, p => Assert.Equal(p.Applications, p.Ready + p.NotReady));
    }

    [PostgresFact]
    public async Task Applicant_report_shows_each_applicants_status()
    {
        await ImportAsync();
        var r = await ReportAsync();
        Assert.Equal(12, r.Applicants.Count);
        var by = r.Applicants.ToDictionary(a => a.StudentRef);

        Assert.Equal("all_ready", by["S-001"].Status);
        Assert.Equal(2, by["S-001"].Applications);
        Assert.Contains("A-1001 (Arizona State University): ready", by["S-001"].Detail);
        Assert.Contains("A-1006", by["S-001"].Detail);
        Assert.Equal("none_ready", by["S-008"].Status);
        Assert.Contains("program not resolved", by["S-008"].Detail);
        Assert.Null(by["S-009"].Email);                                                    // Isabel has no email
        Assert.Equal(9, r.Applicants.Sum(a => a.ReadyApplications));
    }

    [PostgresFact]
    public async Task The_report_follows_readiness_changes_such_as_a_hold()
    {
        await ImportAsync();
        await using (var db = pg.NewContext())
        {
            var id = (await db.StudentApplications.SingleAsync(a => a.LegacyCaseRef == "A-1006")).Id;
            await new HoldService(db, new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock)
                .SetAsync(id, new HoldRequest("Waiting on campus visit", "JT"));
        }
        var r = await ReportAsync();
        Assert.Equal("some_ready", r.Applicants.Single(a => a.StudentRef == "S-001").Status);   // Maya: one ready, one on hold
        var seattle = r.Programs.Single(p => p.Program == "University of Washington - Seattle");
        Assert.Equal((2, 1, 1), (seattle.Applications, seattle.Ready, seattle.NotReady));
    }

    [PostgresFact]
    public async Task An_empty_database_gives_zero_rows_not_an_error()
    {
        var r = await ReportAsync();
        Assert.Empty(r.Applicants);
        Assert.DoesNotContain(r.Programs, p => p.Program == "(program not resolved)");
    }

    [Fact]
    public void The_README_quotes_exactly_the_SQL_the_app_runs()
    {
        var readme = File.ReadAllText(Path.Combine(TestPaths.LegacyDir, "..", "..", "README.md"));
        foreach (var name in new[] { "report_programs.sql", "report_applicants.sql" })
            Assert.Contains(Normalize(ReportService.Sql(name)), Normalize(readme));
    }

    private static string Normalize(string s) => string.Join("\n", s.Replace("\r", "").Split('\n').Select(l => l.TrimEnd())).Trim();
}

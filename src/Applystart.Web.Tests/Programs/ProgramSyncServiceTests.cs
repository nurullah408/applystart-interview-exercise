using Applystart.Web.Domain;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Programs;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Tests.Import;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Tests.Programs;

public sealed class ProgramSyncServiceTests : IAsyncLifetime, IDisposable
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

    private ProgramSyncService Svc(Infrastructure.AppDbContext db, FakeStudyQa fake) =>
        new(db, new StudyQaClient(fake.Client()), new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);

    private async Task SeedAsync()
    {
        await using var db = pg.NewContext();
        await ProgramSeed.EnsureAsync(db);
    }

    private async Task ImportAsync()
    {
        await using var db = pg.NewContext();
        var svc = new ImportService(db, new ImportPlanner(), new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);
        await using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        await svc.RunAsync(fs, "x.xlsx", TestPaths.FilesDir, _storage);
    }

    [PostgresFact]
    public async Task Sync_takes_the_deadline_and_source_link_from_the_api_and_marks_estimates()
    {
        await SeedAsync();
        var fake = new FakeStudyQa { Deadlines = { [72841] = ("2027-03-15", true), [92281] = ("2027-03-01", false) } };
        await using var db = pg.NewContext();
        var report = await Svc(db, fake).SyncAsync();

        Assert.Equal(6, report!.Items.Count);
        await using var check = pg.NewContext();
        var asu = await check.Programs.SingleAsync(p => p.ExternalId == "seed:asu");
        Assert.Equal(new DateOnly(2027, 3, 15), asu.Deadline);
        Assert.Equal(DeadlineSource.ApiEstimated, asu.DeadlineSource);
        Assert.Equal("https://studyqa.com/uni/u72841", asu.SourceUrl);
        Assert.NotNull(asu.SyncedAt);
        var seattle = await check.Programs.SingleAsync(p => p.ExternalId == "seed:uw-seattle");
        Assert.Equal(DeadlineSource.Api, seattle.DeadlineSource);
    }

    [PostgresFact]
    public async Task A_university_without_a_published_deadline_keeps_its_existing_one()
    {
        await SeedAsync();
        await using var db = pg.NewContext();
        var report = await Svc(db, new FakeStudyQa()).SyncAsync();     // no deadlines anywhere

        await using var check = pg.NewContext();
        var bu = await check.Programs.SingleAsync(p => p.ExternalId == "seed:bu");
        Assert.Equal(new DateOnly(2027, 4, 10), bu.Deadline);          // seed sample, not wiped
        Assert.Equal(DeadlineSource.Sample, bu.DeadlineSource);
        Assert.Contains(report!.Items, i => i.Message!.Contains("no upcoming deadline"));
    }

    [PostgresFact]
    public async Task Syncing_twice_reports_no_changes_the_second_time()
    {
        await SeedAsync();
        var fake = new FakeStudyQa { Deadlines = { [72841] = ("2027-03-15", true) } };
        await using (var db = pg.NewContext()) await Svc(db, fake).SyncAsync();
        await using var db2 = pg.NewContext();
        var second = await Svc(db2, fake).SyncAsync();
        Assert.Equal(0, second!.Updated);
        Assert.Equal(6, second.Unchanged);
    }

    [PostgresFact]
    public async Task Rate_limit_stops_the_run_but_keeps_progress_and_never_throws()
    {
        await SeedAsync();
        var calls = 0;
        var fake = new FakeStudyQa { Deadlines = { [72841] = ("2027-03-15", true) } };
        fake.Override = path =>
            ++calls > 4 ? FakeStudyQa.Json(System.Net.HttpStatusCode.TooManyRequests, "{}") : null;   // 2 universities fine, then 429
        await using var db = pg.NewContext();
        var report = await Svc(db, fake).SyncAsync();

        Assert.True(report!.RateLimited);
        Assert.Equal(2, report.Items.Count(i => i.Status is "Updated" or "Unchanged"));
        Assert.Single(report.Items, i => i.Status == "RateLimited");
        Assert.Equal(3, report.Items.Count(i => i.Status == "Skipped"));
        Assert.Equal(5, fake.Requests.Count);                           // stopped hammering after the 429
    }

    [PostgresFact]
    public async Task A_missing_university_or_api_error_is_reported_per_program_and_the_rest_continue()
    {
        await SeedAsync();
        var fake = new FakeStudyQa { Deadlines = { [72841] = ("2027-03-15", true) } };
        fake.UnknownUniversities.Add(92281);
        await using var db = pg.NewContext();
        var report = await Svc(db, fake).SyncAsync();
        Assert.Single(report!.Items, i => i.Status == "NotFound");
        Assert.Equal(5, report.Items.Count(i => i.Status is "Updated" or "Unchanged"));
    }

    [PostgresFact]
    public async Task Changing_a_deadline_rechecks_readiness_of_existing_applications()
    {
        await ImportAsync();                                            // A-1001 (ASU, deadline 2027-03-15) is Ready
        await using (var db = pg.NewContext())
            Assert.True((await db.ReadinessResults.SingleAsync(r => r.ApplicationId ==
                db.StudentApplications.Single(a => a.LegacyCaseRef == "A-1001").Id)).IsReady);

        var fake = new FakeStudyQa { Deadlines = { [72841] = ("2027-03-26", true) } };   // later than the seed date: stays ready, now estimated
        await using (var db = pg.NewContext()) await Svc(db, fake).SyncAsync();
        await using var check = pg.NewContext();
        var id = (await check.StudentApplications.SingleAsync(a => a.LegacyCaseRef == "A-1001")).Id;
        var row = await check.ReadinessResults.SingleAsync(r => r.ApplicationId == id);
        Assert.True(row.IsReady);
        Assert.Contains("estimated", row.Results);                      // W2 now says the deadline is an estimate
    }

    [PostgresFact]
    public async Task Importing_after_a_sync_does_not_create_duplicate_programs()
    {
        await SeedAsync();
        var fake = new FakeStudyQa { Deadlines = { [72841] = ("2027-03-15", true) } };
        await using (var db = pg.NewContext()) await Svc(db, fake).SyncAsync();
        await ImportAsync();                                            // runs ProgramSeed.EnsureAsync again

        await using var check = pg.NewContext();
        Assert.Equal(6, await check.Programs.CountAsync());
        Assert.Equal(new DateOnly(2027, 3, 15), (await check.Programs.SingleAsync(p => p.ExternalId == "seed:asu")).Deadline);
    }

    [PostgresFact]
    public async Task A_second_concurrent_sync_is_refused()
    {
        await SeedAsync();
        var release = new TaskCompletionSource();
        var fake = new FakeStudyQa { Override = _ => { release.Task.Wait(); return null; } };
        await using var dbA = pg.NewContext();
        await using var dbB = pg.NewContext();
        var first = Task.Run(() => Svc(dbA, fake).SyncAsync());
        await Task.Delay(300);
        Assert.Null(await Svc(dbB, new FakeStudyQa()).SyncAsync());
        release.SetResult();
        Assert.NotNull(await first);
    }
}

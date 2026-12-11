using Applystart.Web.Features.Applications;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Tests.Import;

public sealed class HoldServiceTests : IAsyncLifetime, IDisposable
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

    private async Task<Guid> IdOf(string caseRef)
    {
        await using var db = pg.NewContext();
        return (await db.StudentApplications.SingleAsync(a => a.LegacyCaseRef == caseRef)).Id;
    }

    private HoldService Hold(Applystart.Web.Infrastructure.AppDbContext db) =>
        new(db, new ReadinessService(db, new ReadinessEvaluator(), Clock), Clock);

    [PostgresFact]
    public async Task Setting_a_hold_makes_a_ready_application_not_ready_and_clearing_restores_it()
    {
        await ImportAsync();
        var id = await IdOf("A-1013");                     // Ready after import, but its note says "Hold"

        await using (var db = pg.NewContext())
        {
            var (outcome, r) = await Hold(db).SetAsync(id, new HoldRequest("  Student deciding whether to defer ", "JT"));
            Assert.Equal(HoldOutcome.Ok, outcome);
            Assert.False(r!.IsReady);
            Assert.Equal("R7", Assert.Single(r.Blockers).Id);
            Assert.Equal("Student deciding whether to defer", r.HoldReason);   // trimmed
            Assert.Equal("JT", r.HoldSetBy);
        }
        await using (var db = pg.NewContext())
            Assert.False((await db.ReadinessResults.SingleAsync(x => x.ApplicationId == id)).IsReady);   // persisted, not just returned

        await using (var db = pg.NewContext())
        {
            var (outcome, r) = await Hold(db).ClearAsync(id);
            Assert.Equal(HoldOutcome.Ok, outcome);
            Assert.True(r!.IsReady);
            Assert.False(r.OnHold);
            Assert.Null(r.HoldReason);
        }
    }

    [PostgresFact]
    public async Task A_hold_needs_a_reason_and_a_real_application()
    {
        await ImportAsync();
        var id = await IdOf("A-1013");
        await using var db = pg.NewContext();
        Assert.Equal(HoldOutcome.InvalidReason, (await Hold(db).SetAsync(id, new HoldRequest("   ", "JT"))).Item1);
        Assert.Equal(HoldOutcome.InvalidReason, (await Hold(db).SetAsync(id, new HoldRequest(new string('x', 501), null))).Item1);
        Assert.Equal(HoldOutcome.NotFound, (await Hold(db).SetAsync(Guid.NewGuid(), new HoldRequest("r", null))).Item1);
        Assert.False((await db.StudentApplications.SingleAsync(a => a.Id == id)).OnHold);
    }

    [PostgresFact]
    public async Task Re_importing_does_not_clear_a_hold_and_still_counts_the_record_unchanged()
    {
        await ImportAsync();
        var id = await IdOf("A-1013");
        await using (var db = pg.NewContext()) await Hold(db).SetAsync(id, new HoldRequest("Waiting on decision", "SK"));

        await using var db2 = pg.NewContext();
        var svc = new ImportService(db2, new ImportPlanner(), new ReadinessService(db2, new ReadinessEvaluator(), Clock), Clock);
        await using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        var report = await svc.RunAsync(fs, "x.xlsx", TestPaths.FilesDir, _storage);

        var a = report.Applications.Single(x => x.CaseRef == "A-1013");
        Assert.False(a.IsReady);
        Assert.Contains(a.Blockers, b => b.Id == "R7");
        Assert.Equal("Unchanged", a.Change);
        Assert.True((await db2.StudentApplications.AsNoTracking().SingleAsync(x => x.Id == id)).OnHold);
    }
}

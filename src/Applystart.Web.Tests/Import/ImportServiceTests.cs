using System.Security.Cryptography;
using Applystart.Web.Domain;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Tests.Import;

/// xunit creates one instance per test, so every test gets its own fresh database.
public sealed class ImportServiceTests : IAsyncLifetime, IDisposable
{
    private readonly PostgresFixture pg = new();
    public Task InitializeAsync() => pg.InitializeAsync();
    public Task DisposeAsync() => pg.DisposeAsync();

    private readonly string _storage = Path.Combine(Path.GetTempPath(), $"applystart-test-{Guid.NewGuid():N}");
    public void Dispose() { if (Directory.Exists(_storage)) Directory.Delete(_storage, true); }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private async Task<ImportReport> RunAsync()
    {
        await using var db = pg.NewContext();
        var clock = new FixedClock(new DateTimeOffset(2027, 1, 25, 9, 0, 0, TimeSpan.Zero));
        var svc = new ImportService(db, new ImportPlanner(), new ReadinessService(db, new ReadinessEvaluator(), clock), clock);
        await using var fs = new FileStream(TestPaths.Workbook, FileMode.Open, FileAccess.Read, FileShare.Read);
        return await svc.RunAsync(fs, Path.GetFileName(TestPaths.Workbook), TestPaths.FilesDir, _storage);
    }

    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [PostgresFact]
    public async Task First_import_then_repeat_is_idempotent_and_leaves_the_source_untouched()
    {
        var before = Sha(TestPaths.Workbook);
        var filesBefore = Directory.GetFiles(TestPaths.FilesDir).Select(Sha).Order().ToList();

        var first = await RunAsync();
        Assert.Equal((13, 0, 0), (first.Imported, first.Updated, first.Unchanged));
        Assert.Equal((2, 1, 4), (first.Merged, first.Rejected, first.Unresolved));

        var second = await RunAsync();
        Assert.Equal((0, 0, 13), (second.Imported, second.Updated, second.Unchanged));
        Assert.Equal((2, 1, 4), (second.Merged, second.Rejected, second.Unresolved));   // properties of the source, so they recur

        await using var db = pg.NewContext();
        Assert.Equal(12, await db.Applicants.CountAsync());
        Assert.Equal(13, await db.StudentApplications.CountAsync());
        Assert.Equal(15, await db.ApplicationFiles.CountAsync());
        Assert.Equal(14, await db.ApplicationFiles.CountAsync(f => f.IsPresent));
        Assert.Equal(20, await db.ApplicationNotes.CountAsync());
        Assert.Equal(2, await db.ImportRuns.CountAsync());

        // Source and attachments are unchanged, and stored copies are deterministic (no duplicates).
        Assert.Equal(before, Sha(TestPaths.Workbook));
        Assert.Equal(filesBefore, Directory.GetFiles(TestPaths.FilesDir).Select(Sha).Order().ToList());
        Assert.Equal(14, Directory.GetFiles(_storage, "*", SearchOption.AllDirectories).Length);
    }

    [PostgresFact]
    public async Task Readiness_is_checked_automatically_with_the_expected_blockers()
    {
        var r = await RunAsync();
        var byCase = r.Applications.ToDictionary(a => a.CaseRef);

        Assert.Equal(9, r.Applications.Count(a => a.IsReady));
        Assert.Equal(["R4", "R5"], byCase["A-1008"].Blockers.Select(b => b.Id));
        Assert.Equal(["R2", "R6"], byCase["A-1009"].Blockers.Select(b => b.Id));
        Assert.Equal(["R1"], byCase["A-1010"].Blockers.Select(b => b.Id));
        Assert.Equal(["R6"], byCase["A-1011"].Blockers.Select(b => b.Id));
        Assert.True(byCase["A-1001"].IsReady);
        Assert.All(r.Applications.Where(a => a.Program is not null), a => Assert.Contains(a.Warnings, w => w.Id == "W2"));   // seed deadlines are sample dates

        await using var db = pg.NewContext();
        Assert.Equal(13, await db.ReadinessResults.CountAsync());
    }

    [PostgresFact]
    public async Task A_changed_record_is_updated_and_the_rest_stay_unchanged()
    {
        await RunAsync();
        await using (var db = pg.NewContext())
        {
            (await db.StudentApplications.SingleAsync(a => a.LegacyCaseRef == "A-1002")).LeadSource = "Edited by staff";
            await db.SaveChangesAsync();
        }
        var again = await RunAsync();
        Assert.Equal((0, 1, 12), (again.Imported, again.Updated, again.Unchanged));
        Assert.Equal("Updated", again.Applications.Single(a => a.CaseRef == "A-1002").Change);
    }
}

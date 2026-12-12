using Applystart.Web.Features.Import;
using Applystart.Web.Features.Programs;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Tests.Import;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Tests.Programs;

public sealed class ProgramQueryTests : IAsyncLifetime, IDisposable
{
    private readonly PostgresFixture pg = new();
    private readonly string _storage = Path.Combine(Path.GetTempPath(), $"applystart-test-{Guid.NewGuid():N}");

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
        await svc.RunAsync(fs, "x.xlsx", TestPaths.FilesDir, _storage);      // seeds the six programs and imports the applications
    }
    public Task DisposeAsync() => pg.DisposeAsync();
    public void Dispose() { if (Directory.Exists(_storage)) Directory.Delete(_storage, true); }

    private async Task<Page<ProgramListItem>> List(string? search = null, int page = 1, int size = 10)
    {
        await using var db = pg.NewContext();
        return await new ProgramQueries(db).ListAsync(search, page, size);
    }

    [PostgresFact]
    public async Task Lists_every_program_by_name_with_application_counts()
    {
        var p = await List();
        Assert.Equal(6, p.Total);
        Assert.Equal(p.Items.Select(i => i.Name).Order(StringComparer.Ordinal), p.Items.Select(i => i.Name));
        var asu = p.Items.Single(i => i.Name == "Arizona State University");
        Assert.Equal((2, 1), (asu.Applications, asu.Ready));                 // A-1001 ready, A-1008 not
    }

    [PostgresFact]
    public async Task Search_finds_by_name_country_and_by_any_spelling_staff_use()
    {
        Assert.Equal(["Boston University"], (await List("boston")).Items.Select(i => i.Name));
        Assert.Equal(6, (await List("united states")).Total);                            // country match (all six seeded programs are in the US)
        var asu = await List("asu");                                                     // an alias, not part of the name
        Assert.Equal(["Arizona State University"], asu.Items.Select(i => i.Name));
        var uw = await List("UW");                                                        // the deliberately ambiguous alias
        Assert.Equal(2, uw.Total);
        Assert.Empty((await List("zzz-no-such")).Items);
    }

    [PostgresFact]
    public async Task Search_treats_wildcards_as_plain_text()
    {
        Assert.Equal(0, (await List("%")).Total);                                         // must not match everything
        Assert.Equal(0, (await List("_")).Total);
    }

    [PostgresFact]
    public async Task Paging_splits_the_list_and_a_page_past_the_end_falls_back_to_the_last()
    {
        var first = await List(page: 1, size: 4);
        Assert.Equal((6, 1, 4), (first.Total, first.PageNumber, first.Items.Count));
        var second = await List(page: 2, size: 4);
        Assert.Equal(2, second.Items.Count);
        Assert.Empty(first.Items.Select(i => i.Id).Intersect(second.Items.Select(i => i.Id)));
        var beyond = await List(page: 99, size: 4);
        Assert.Equal(2, beyond.PageNumber);
        Assert.Equal(2, beyond.Items.Count);
        Assert.Equal(1, (await List(page: -5)).PageNumber);                               // nonsense input is corrected, not an error
        Assert.Equal(ProgramQueries.MaxPageSize, (await List(size: 100000)).PageSize);
    }

    [PostgresFact]
    public async Task Detail_lists_the_applications_that_depend_on_the_program()
    {
        await using var db = pg.NewContext();
        var q = new ProgramQueries(db);
        var id = (await q.ListAsync("Arizona", 1, 10)).Items.Single().Id;
        var d = (await q.GetAsync(id))!;
        Assert.Equal(["A-1001", "A-1008"], d.Applications.Select(a => a.CaseRef));
        Assert.Equal("maya.sen@example.test", d.Applications[0].ApplicantEmail);
        Assert.True(d.Applications[0].IsReady);
        Assert.False(d.Applications[1].IsReady);
        Assert.NotNull(d.Applications[0].LegacyTargetDeadline);
    }

    [PostgresFact]
    public async Task An_alias_shared_with_another_program_is_marked_ambiguous_and_names_the_other()
    {
        await using var db = pg.NewContext();
        var q = new ProgramQueries(db);
        var seattle = (await q.GetAsync((await q.ListAsync("Seattle", 1, 10)).Items.Single().Id))!;
        var uw = seattle.Aliases.Single(a => a.Alias == "uw");
        Assert.Equal(["University of Wisconsin - Madison"], uw.AlsoMatches);
        Assert.All(seattle.Aliases.Where(a => a.Alias != "uw"), a => Assert.Empty(a.AlsoMatches));   // every other spelling is unique to Seattle
        Assert.Contains(seattle.Aliases, a => a.Alias == "uw seattle");
    }

    [PostgresFact]
    public async Task Unknown_program_is_null_and_reading_changes_nothing()
    {
        await using var db = pg.NewContext();
        Assert.Null(await new ProgramQueries(db).GetAsync(Guid.NewGuid()));
        var before = await db.Programs.AsNoTracking().OrderBy(p => p.Name).Select(p => new { p.Name, p.Deadline, p.SyncedAt }).ToListAsync();
        await new ProgramQueries(db).ListAsync("a", 1, 10);
        await using var db2 = pg.NewContext();
        Assert.Equal(before, await db2.Programs.AsNoTracking().OrderBy(p => p.Name).Select(p => new { p.Name, p.Deadline, p.SyncedAt }).ToListAsync());
    }
}

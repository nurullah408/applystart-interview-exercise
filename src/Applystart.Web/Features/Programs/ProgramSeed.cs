using Applystart.Web.Domain;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using DomainProgram = Applystart.Web.Domain.Program;

namespace Applystart.Web.Features.Programs;

public sealed record SeedProgram(string ExternalId, string Name, string Country, DateOnly Deadline, string[] Aliases, int? StudyQaId = null);

/// Baseline programs so the app and the import work offline. ExternalId is OUR stable key and never changes;
/// StudyQaId links the row to the StudyQA university so the sync can refresh its deadline. Aliases stay. Deadlines here are sample dates (DeadlineSource.Sample).
public static class ProgramSeed
{
    public static readonly IReadOnlyList<SeedProgram> All =
    [
        new("seed:asu", "Arizona State University", "United States", new(2027, 3, 15),
            ["arizona state university", "asu"], StudyQaId: 72841),
        new("seed:uw-seattle", "University of Washington - Seattle", "United States", new(2027, 3, 20),
            ["university of washington seattle", "university of washington", "uw seattle", "uw"], StudyQaId: 92281),
        new("seed:umich", "University of Michigan - Ann Arbor", "United States", new(2027, 4, 1),
            ["university of michigan ann arbor", "university of michigan", "umich"], StudyQaId: 81371),
        new("seed:bu", "Boston University", "United States", new(2027, 4, 10),
            ["boston university", "boston univ", "bu"], StudyQaId: 80611),
        new("seed:uiuc", "University of Illinois Urbana-Champaign", "United States", new(2027, 3, 30),
            ["university of illinois urbana champaign", "university of illinois", "uiuc"], StudyQaId: 77281),
        // "uw" deliberately maps to BOTH Washington and Wisconsin, so a bare "UW" is reported as ambiguous.
        new("seed:uw-madison", "University of Wisconsin - Madison", "United States", new(2027, 4, 5),
            ["university of wisconsin madison", "university of wisconsin", "uw madison", "uw"], StudyQaId: 92741),
    ];

    public static async Task EnsureAsync(AppDbContext db, CancellationToken ct = default)
    {
        var existing = await db.Programs.Include(p => p.Aliases).ToListAsync(ct);
        foreach (var s in All)
        {
            var p = existing.FirstOrDefault(x => x.ExternalId == s.ExternalId);
            if (p is null)
            {
                p = new DomainProgram { ExternalId = s.ExternalId, Name = s.Name, Country = s.Country,
                    Deadline = s.Deadline, DeadlineSource = DeadlineSource.Sample };
                db.Programs.Add(p);
            }
            p.StudyQaId ??= s.StudyQaId;
            foreach (var alias in s.Aliases.Where(a => p.Aliases.All(x => x.Alias != a)))
                p.Aliases.Add(new ProgramAlias { Alias = alias, ProgramId = p.Id });
        }
        await db.SaveChangesAsync(ct);
    }

    /// alias -> programs it points to (more than one means ambiguous).
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<Import.ProgramRef>>> AliasMapAsync(
        AppDbContext db, CancellationToken ct = default)
    {
        var rows = await db.ProgramAliases
            .Join(db.Programs, a => a.ProgramId, p => p.Id, (a, p) => new { a.Alias, p.Id, p.Name })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.Alias)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Import.ProgramRef>)g.Select(r => new Import.ProgramRef(r.Id, r.Name)).ToList());
    }

    /// Same shape without a database, for pure tests.
    public static IReadOnlyDictionary<string, IReadOnlyList<Import.ProgramRef>> InMemoryAliasMap() =>
        All.SelectMany(s => s.Aliases.Select(a => (Alias: a, Ref: new Import.ProgramRef(IdFor(s), s.Name))))
           .GroupBy(x => x.Alias)
           .ToDictionary(g => g.Key, g => (IReadOnlyList<Import.ProgramRef>)g.Select(x => x.Ref).ToList());

    private static Guid IdFor(SeedProgram s) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(s.ExternalId)));
}

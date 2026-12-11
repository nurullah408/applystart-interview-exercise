using Applystart.Web.Domain;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Import;

/// The one place that answers "which unresolved import issues apply to these applications right now?".
/// Only the most recent import run counts: data fixed in the source stops being flagged after a re-import.
public static class LatestImportIssues
{
    public static async Task<Guid?> LatestRunIdAsync(AppDbContext db, CancellationToken ct) =>
        await db.ImportRuns.OrderByDescending(r => r.StartedAt).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);

    /// case ref -> reasons.
    public static async Task<Dictionary<string, List<string>>> UnresolvedAsync(
        AppDbContext db, IReadOnlyCollection<string> caseRefs, CancellationToken ct)
    {
        var run = await LatestRunIdAsync(db, ct);
        if (run is null || caseRefs.Count == 0) return [];
        var rows = await db.ImportIssues.AsNoTracking()
            .Where(i => i.ImportRunId == run && i.Kind == ImportIssueKind.Unresolved && i.SubjectRef != null && caseRefs.Contains(i.SubjectRef))
            .Select(i => new { i.SubjectRef, i.Reason }).ToListAsync(ct);
        return rows.GroupBy(r => r.SubjectRef!).ToDictionary(g => g.Key, g => g.Select(r => r.Reason).ToList());
    }
}

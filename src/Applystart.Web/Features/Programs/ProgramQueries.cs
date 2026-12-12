using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Programs;

public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int PageNumber, int PageSize);

public sealed record ProgramListItem(
    Guid Id, string Name, string? Country, string Deadline, string DeadlineSource, string? SourceUrl, DateTimeOffset? SyncedAt,
    int Applications, int Ready);

public sealed record AliasDto(string Alias, IReadOnlyList<string> AlsoMatches);

public sealed record ProgramApplicationDto(
    Guid Id, string CaseRef, string? ApplicantName, string? ApplicantEmail, bool? IsReady, string SubmissionStatus,
    bool OnHold, string? LegacyTargetDeadline);

public sealed record ProgramDetail(
    Guid Id, string Name, string? Country, string Deadline, string DeadlineSource, int? StudyQaId, string? SourceUrl,
    DateTimeOffset? SyncedAt, IReadOnlyList<AliasDto> Aliases, IReadOnlyList<ProgramApplicationDto> Applications);

/// READ-ONLY. Search and paging happen in the database, so the page stays fast however many programs there are.
public sealed class ProgramQueries(AppDbContext db)
{
    public const int MaxPageSize = 100;

    public async Task<Page<ProgramListItem>> ListAsync(string? search, int page, int pageSize, CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        page = Math.Max(page, 1);

        var q = db.Programs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            // Matches the name, the country, or any spelling staff might have typed in the old sheet (ASU, UW, ...).
            var pattern = "%" + Escape(search.Trim()) + "%";
            q = q.Where(p => EF.Functions.ILike(p.Name, pattern, "\\")
                || (p.Country != null && EF.Functions.ILike(p.Country, pattern, "\\"))
                || p.Aliases.Any(a => EF.Functions.ILike(a.Alias, pattern, "\\")));
        }

        var total = await q.CountAsync(ct);
        // A page past the end falls back to the last real page instead of showing an empty table.
        var lastPage = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Min(page, lastPage);

        var rows = await q.OrderBy(p => p.Name).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new
            {
                p.Id, p.Name, p.Country, p.Deadline, p.DeadlineSource, p.SourceUrl, p.SyncedAt,
                Applications = db.StudentApplications.Count(a => a.ProgramId == p.Id),
                Ready = db.StudentApplications.Count(a => a.ProgramId == p.Id && a.Readiness != null && a.Readiness.IsReady),
            }).ToListAsync(ct);

        return new Page<ProgramListItem>(
            rows.Select(r => new ProgramListItem(r.Id, r.Name, r.Country, r.Deadline.ToString("yyyy-MM-dd"), r.DeadlineSource.ToString(),
                r.SourceUrl, r.SyncedAt, r.Applications, r.Ready)).ToList(),
            total, page, pageSize);
    }

    public async Task<ProgramDetail?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var p = await db.Programs.AsNoTracking().Include(x => x.Aliases).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;

        // An alias that also belongs to another program is ambiguous: the import will not guess between them.
        var mine = p.Aliases.Select(a => a.Alias).ToList();
        var shared = await db.ProgramAliases.AsNoTracking()
            .Where(a => mine.Contains(a.Alias) && a.ProgramId != id)
            .Join(db.Programs, a => a.ProgramId, o => o.Id, (a, o) => new { a.Alias, o.Name }).ToListAsync(ct);

        var apps = await db.StudentApplications.AsNoTracking().Include(a => a.Applicant).Include(a => a.Readiness)
            .Where(a => a.ProgramId == id).OrderBy(a => a.LegacyCaseRef).ToListAsync(ct);

        return new ProgramDetail(p.Id, p.Name, p.Country, p.Deadline.ToString("yyyy-MM-dd"), p.DeadlineSource.ToString(),
            p.StudyQaId, p.SourceUrl, p.SyncedAt,
            p.Aliases.OrderBy(a => a.Alias, StringComparer.Ordinal)
                .Select(a => new AliasDto(a.Alias, shared.Where(s => s.Alias == a.Alias).Select(s => s.Name).Order().ToList())).ToList(),
            apps.Select(a => new ProgramApplicationDto(a.Id, a.LegacyCaseRef, a.Applicant.FullName, a.Applicant.Email,
                a.Readiness?.IsReady, a.SubmissionStatus.ToString(), a.OnHold, a.LegacyTargetDeadline?.ToString("yyyy-MM-dd"))).ToList());
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}

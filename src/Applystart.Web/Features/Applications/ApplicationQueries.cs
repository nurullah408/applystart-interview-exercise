using Applystart.Web.Domain;
using Applystart.Web.Features.Import;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Applications;

public sealed record ReadinessDto(bool? IsReady, DateTimeOffset? CheckedAt, IReadOnlyList<RuleResult> Blockers, IReadOnlyList<RuleResult> Warnings);

public sealed record ApplicationListItem(
    Guid Id, string CaseRef, string? ApplicantName, string StudentRef, string? Program,
    bool? IsReady, DateTimeOffset? CheckedAt, IReadOnlyList<RuleResult> Blockers, IReadOnlyList<RuleResult> Warnings,
    bool OnHold, string? HoldReason, string SubmissionStatus,
    int FileCount, int FilesPresent, int NoteCount, string? LatestOutcome);

public sealed record ApplicantDto(string StudentRef, string? FullName, string? Email, string? HomeMarket);
public sealed record ProgramDto(Guid Id, string Name, string? Country, string Deadline, string DeadlineSource);
public sealed record FileDto(string Filename, bool IsPresent, long SizeBytes, string? Sha256);
public sealed record NoteDto(string Ref, DateTimeOffset? LoggedAt, string? Initials, string Text);
public sealed record HoldDto(bool OnHold, string? Reason, string? SetBy, DateTimeOffset? SetAt);

public sealed record ApplicationDetail(
    Guid Id, string CaseRef, ApplicantDto Applicant, ProgramDto? Program,
    string? TrackedSince, string? LegacyProgress, string? LegacyTargetDeadline, string? LeadSource,
    string SubmissionStatus, HoldDto Hold, ReadinessDto Readiness,
    IReadOnlyList<FileDto> Files, IReadOnlyList<NoteDto> Notes, IReadOnlyList<string> ImportIssues);

/// READ-ONLY. Nothing here may call ReadinessService.RecomputeAsync: a GET must never change what staff see as "Ready".
/// It reports the stored readiness result, the only source of truth for it.
public sealed class ApplicationQueries(AppDbContext db)
{
    public async Task<IReadOnlyList<ApplicationListItem>> ListAsync(CancellationToken ct = default)
    {
        var apps = await db.StudentApplications.AsNoTracking()
            .Include(a => a.Applicant).Include(a => a.Program).Include(a => a.Readiness)
            .Include(a => a.Files).Include(a => a.Submissions)
            .OrderBy(a => a.LegacyCaseRef).ToListAsync(ct);
        var noteCounts = await db.ApplicationNotes.GroupBy(n => n.ApplicationId)
            .Select(g => new { Id = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.N, ct);

        return apps.Select(a =>
        {
            var r = ReadinessOf(a.Readiness);
            var latest = a.Submissions.OrderByDescending(s => s.Attempt).FirstOrDefault();
            return new ApplicationListItem(a.Id, a.LegacyCaseRef, a.Applicant.FullName, a.Applicant.StudentRef, a.Program?.Name,
                r.IsReady, r.CheckedAt, r.Blockers, r.Warnings, a.OnHold, a.HoldReason, a.SubmissionStatus.ToString(),
                a.Files.Count, a.Files.Count(f => f.IsPresent), noteCounts.GetValueOrDefault(a.Id), latest?.Outcome?.ToString());
        }).ToList();
    }

    public async Task<ApplicationDetail?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.StudentApplications.AsNoTracking().AsSplitQuery()
            .Include(x => x.Applicant).Include(x => x.Program).Include(x => x.Readiness)
            .Include(x => x.Files).Include(x => x.Notes)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return null;

        var issues = (await LatestImportIssues.UnresolvedAsync(db, [a.LegacyCaseRef], ct)).GetValueOrDefault(a.LegacyCaseRef) ?? [];
        var r = ReadinessOf(a.Readiness);
        return new ApplicationDetail(a.Id, a.LegacyCaseRef,
            new ApplicantDto(a.Applicant.StudentRef, a.Applicant.FullName, a.Applicant.Email, a.Applicant.HomeMarket),
            a.Program is null ? null : new ProgramDto(a.Program.Id, a.Program.Name, a.Program.Country,
                a.Program.Deadline.ToString("yyyy-MM-dd"), a.Program.DeadlineSource.ToString()),
            a.TrackedSince?.ToString("yyyy-MM-dd"), a.LegacyProgress, a.LegacyTargetDeadline?.ToString("yyyy-MM-dd"), a.LeadSource,
            a.SubmissionStatus.ToString(), new HoldDto(a.OnHold, a.HoldReason, a.HoldSetBy, a.HoldSetAt), r,
            a.Files.OrderBy(f => f.OriginalFilename, StringComparer.Ordinal).Select(f => new FileDto(f.OriginalFilename, f.IsPresent, f.SizeBytes, f.Sha256)).ToList(),
            a.Notes.OrderBy(n => n.LoggedAt ?? DateTimeOffset.MaxValue).ThenBy(n => n.LegacyNoteRef, StringComparer.Ordinal)
                .Select(n => new NoteDto(n.LegacyNoteRef, n.LoggedAt, n.StaffInitials, n.Body)).ToList(),
            issues);
    }

    public async Task<LatestImportDto?> LatestImportAsync(CancellationToken ct = default)
    {
        var run = await db.ImportRuns.AsNoTracking().Include(r => r.Issues)
            .OrderByDescending(r => r.StartedAt).FirstOrDefaultAsync(ct);
        return run is null ? null : new LatestImportDto(run.Id, run.SourceFilename, run.SourceSha256, run.StartedAt, run.FinishedAt,
            run.Imported, run.Updated, run.Unchanged, run.Merged, run.Rejected, run.Unresolved,
            run.Issues.OrderBy(i => i.Sheet, StringComparer.Ordinal).ThenBy(i => i.SourceRow)
                .Select(i => new ImportIssueDto(i.Sheet, i.SourceRow, i.SubjectRef, i.Kind.ToString(), i.Reason)).ToList());
    }

    private static ReadinessDto ReadinessOf(ReadinessResult? stored)
    {
        if (stored is null) return new ReadinessDto(null, null, [], []);          // never checked
        var rules = ReadinessService.ParseResults(stored.Results);
        return new ReadinessDto(stored.IsReady, stored.CheckedAt,
            rules.Where(x => !x.Passed && x.Severity == RuleSeverity.Blocking).ToList(),
            rules.Where(x => !x.Passed && x.Severity == RuleSeverity.Warning).ToList());
    }
}

public sealed record LatestImportDto(
    Guid RunId, string SourceFilename, string SourceSha256, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    int Imported, int Updated, int Unchanged, int Merged, int Rejected, int Unresolved, IReadOnlyList<ImportIssueDto> Issues);

public static class ApplicationQueryEndpoints
{
    public static void MapApplicationQueries(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/applications", async (ApplicationQueries q, CancellationToken ct) => Results.Ok(await q.ListAsync(ct)));
        app.MapGet("/api/applications/{id:guid}", async (Guid id, ApplicationQueries q, CancellationToken ct) =>
            await q.GetAsync(id, ct) is { } d ? Results.Ok(d) : Results.NotFound());
        app.MapGet("/api/import/latest", async (ApplicationQueries q, CancellationToken ct) =>
            await q.LatestImportAsync(ct) is { } r ? Results.Ok(r) : Results.NoContent());
    }
}

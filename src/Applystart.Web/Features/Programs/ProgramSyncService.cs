using Applystart.Web.Domain;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using DomainProgram = Applystart.Web.Domain.Program;

namespace Applystart.Web.Features.Programs;

public sealed record ProgramSyncItem(string Program, int? StudyQaId, string Status, string? Deadline, string? DeadlineSource, string? Message);
public sealed record ProgramSyncReport(int Updated, int Unchanged, int Problems, bool RateLimited, IReadOnlyList<ProgramSyncItem> Items);

/// Refreshes each linked program from StudyQA: source link, and the nearest upcoming deadline.
/// A program is a StudyQA *university* (that is what the legacy "School / Program" column names).
/// Safe to re-run: it only reports "Updated" when something actually changed. Never replaces a deadline with nothing.
public sealed class ProgramSyncService(AppDbContext db, StudyQaClient api, ReadinessService readiness, TimeProvider clock)
{
    // One sync at a time: the free tier is only 60 requests/hour.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<ProgramSyncReport?> SyncAsync(CancellationToken ct = default)
    {
        if (!await Gate.WaitAsync(0, ct)) return null;     // caller maps null to 409
        try { return await RunAsync(ct); }
        finally { Gate.Release(); }
    }

    private async Task<ProgramSyncReport> RunAsync(CancellationToken ct)
    {
        var programs = await db.Programs.Where(p => p.StudyQaId != null).OrderBy(p => p.Name).ToListAsync(ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var items = new List<ProgramSyncItem>();
        var changedIds = new List<Guid>();
        var rateLimited = false;

        foreach (var p in programs)
        {
            if (rateLimited)
            {
                items.Add(Item(p, "Skipped", "Not attempted: rate limit reached earlier in this run."));
                continue;
            }
            try
            {
                var uni = await api.GetUniversityAsync(p.StudyQaId!.Value, ct);
                if (uni is null) { items.Add(Item(p, "NotFound", "StudyQA no longer has this university.")); continue; }
                var next = await api.GetNextDeadlineAsync(uni.Id, today, ct);

                var changed = false;
                changed |= Set(p.SourceUrl, uni.Url, v => p.SourceUrl = v);
                changed |= Set(p.Country, p.Country ?? CountryName(uni.CountryCode), v => p.Country = v);
                if (next is not null)
                {
                    var source = next.Estimated ? DeadlineSource.ApiEstimated : DeadlineSource.Api;
                    var deadlineChanged = Set(p.Deadline, next.Date, v => p.Deadline = v);
                    changed |= deadlineChanged | Set(p.DeadlineSource, source, v => p.DeadlineSource = v);
                    if (deadlineChanged) changedIds.Add(p.Id);
                }
                p.SyncedAt = clock.GetUtcNow();
                await db.SaveChangesAsync(ct);

                items.Add(Item(p, changed ? "Updated" : "Unchanged",
                    next is null ? "StudyQA publishes no upcoming deadline for this university; kept the existing one." : null));
            }
            catch (StudyQaRateLimitedException e)
            {
                rateLimited = true;
                items.Add(Item(p, "RateLimited", e.Message));
            }
            catch (StudyQaApiException e)
            {
                items.Add(Item(p, "Error", e.Message));
            }
        }

        // Deadlines changed under existing applications: their readiness (R3) may change, so recheck now.
        if (changedIds.Count > 0)
        {
            var appIds = await db.StudentApplications.Where(a => a.ProgramId != null && changedIds.Contains(a.ProgramId.Value))
                .Select(a => a.Id).ToListAsync(ct);
            if (appIds.Count > 0) await readiness.RecomputeAsync(appIds, ct);
        }

        return new ProgramSyncReport(
            items.Count(i => i.Status == "Updated"), items.Count(i => i.Status == "Unchanged"),
            items.Count(i => i.Status is "NotFound" or "Error" or "RateLimited" or "Skipped"), rateLimited, items);
    }

    private static ProgramSyncItem Item(DomainProgram p, string status, string? message) =>
        new(p.Name, p.StudyQaId, status, p.Deadline.ToString("yyyy-MM-dd"), p.DeadlineSource.ToString(), message);

    private static string? CountryName(string? code) => code switch { "US" => "United States", null => null, _ => code };

    private static bool Set<T>(T current, T value, Action<T> assign)
    {
        if (EqualityComparer<T>.Default.Equals(current, value)) return false;
        assign(value);
        return true;
    }
}

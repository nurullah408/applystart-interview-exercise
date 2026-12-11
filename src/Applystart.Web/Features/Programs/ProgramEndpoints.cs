using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Programs;

public static class ProgramEndpoints
{
    public static void MapPrograms(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/programs");

        g.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok((await db.Programs.AsNoTracking().OrderBy(p => p.Name).ToListAsync(ct)).Select(p => new
            {
                p.Id, p.Name, p.Country, deadline = p.Deadline.ToString("yyyy-MM-dd"),
                deadlineSource = p.DeadlineSource.ToString(), p.StudyQaId, p.SourceUrl, p.SyncedAt,
            })));

        // Pulls fresh data from the third-party API. Rate limited upstream, so one run at a time.
        g.MapPost("/sync", async (ProgramSyncService svc, CancellationToken ct) =>
            await svc.SyncAsync(ct) is { } report
                ? Results.Ok(report)
                : Results.Conflict(new { error = "A program sync is already running." }));
    }
}

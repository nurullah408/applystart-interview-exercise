using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Programs;

public static class ProgramEndpoints
{
    public static void MapPrograms(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/programs");

        // ?search=&page=&pageSize= : search by name, country or any spelling staff use for it.
        g.MapGet("/", async (string? search, int? page, int? pageSize, ProgramQueries q, CancellationToken ct) =>
            Results.Ok(await q.ListAsync(search, page ?? 1, pageSize ?? 10, ct)));

        g.MapGet("/{id:guid}", async (Guid id, ProgramQueries q, CancellationToken ct) =>
            await q.GetAsync(id, ct) is { } d ? Results.Ok(d) : Results.NotFound());

        // Pulls fresh data from the third-party API. Rate limited upstream, so one run at a time.
        g.MapPost("/sync", async (ProgramSyncService svc, CancellationToken ct) =>
            await svc.SyncAsync(ct) is { } report
                ? Results.Ok(report)
                : Results.Conflict(new { error = "A program sync is already running." }));
    }
}

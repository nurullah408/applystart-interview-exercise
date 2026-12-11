namespace Applystart.Web.Features.Submissions;

public sealed record SubmitRequest(string? PartnerMode);

public static class SubmissionEndpoints
{
    public static void MapSubmissions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/applications/{id:guid}");

        // 200 means "we handled it": the body says whether the partner accepted, rejected or did not answer.
        g.MapPost("/submit", async (Guid id, SubmitRequest? req, SubmissionService svc, CancellationToken ct) =>
        {
            var r = await svc.SubmitAsync(id, req?.PartnerMode, ct);
            return r.Kind switch
            {
                SubmitKind.Done => Results.Ok(new { status = r.Status, submission = r.Submission }),
                SubmitKind.NotFound => Results.NotFound(),
                SubmitKind.NotReady => Results.Conflict(new { error = "This application is not ready to send.", blockers = r.Blockers }),
                SubmitKind.Busy => Results.Conflict(new { error = "A submission is already in progress for this application." }),
                SubmitKind.AlreadyAccepted => Results.Conflict(new { error = "The partner has already accepted this application." }),
                SubmitKind.InvalidMode => Results.BadRequest(new { error = $"Unknown partner mode. Use: {string.Join(", ", SubmissionService.Modes)}." }),
                _ => Results.StatusCode(500),
            };
        });

        g.MapGet("/submissions", async (Guid id, SubmissionService svc, CancellationToken ct) =>
            await svc.HistoryAsync(id, ct) is { } h ? Results.Ok(h) : Results.NotFound());
    }
}

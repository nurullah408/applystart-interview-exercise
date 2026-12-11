namespace Applystart.Web.Features.Applications;

public static class HoldEndpoints
{
    public static void MapHolds(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/applications/{id:guid}/hold");

        g.MapPut("/", async (Guid id, HoldRequest req, HoldService svc, CancellationToken ct) =>
            Respond(await svc.SetAsync(id, req, ct)));

        g.MapDelete("/", async (Guid id, HoldService svc, CancellationToken ct) =>
            Respond(await svc.ClearAsync(id, ct)));
    }

    private static IResult Respond((HoldOutcome Outcome, HoldResult? Result) r) => r.Outcome switch
    {
        HoldOutcome.Ok => Results.Ok(r.Result),
        HoldOutcome.NotFound => Results.NotFound(),
        HoldOutcome.InvalidReason => Results.BadRequest(new { error = $"A hold needs a reason (1-{HoldService.MaxReasonLength} characters)." }),
        HoldOutcome.AlreadySent => Results.Conflict(new { error = "This application is already being sent or accepted, so it cannot be put on hold." }),
        _ => Results.StatusCode(500),
    };
}

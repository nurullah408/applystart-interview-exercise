using Applystart.Partner;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<PartnerOptions>(builder.Configuration.GetSection("Partner"));
builder.Services.AddSingleton<ReceiptStore>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);
var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "partner" }));

// The simulated institution. Behaviour comes from the X-Partner-Mode header, else a per-case default
// set via PUT /config/modes/{caseRef}, else "accept".
app.MapPost("/submissions", async (
    SubmissionRequest req, HttpContext http, ReceiptStore store,
    Microsoft.Extensions.Options.IOptions<PartnerOptions> opts, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.CaseRef) || req.Applicant is null)
        return Results.BadRequest(new { status = "invalid", reason = "caseRef and applicant are required." });

    var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
    var requested = http.Request.Headers["X-Partner-Mode"].FirstOrDefault()?.Trim().ToLowerInvariant();
    var mode = requested ?? store.DefaultModeFor(req.CaseRef) ?? Modes.Accept;
    if (!Modes.All.Contains(mode))
        return Results.BadRequest(new { status = "invalid", reason = $"Unknown mode '{mode}'. Use: {string.Join(", ", Modes.All)}." });

    switch (mode)
    {
        case Modes.Reject:
            var rejected = store.Record(req, key, mode, "rejected");
            return Results.Json(new { status = "rejected", reference = rejected.Reference,
                reason = "Application does not meet the institution's requirements (simulated rejection)." }, statusCode: 422);

        case Modes.Slow:
            await Task.Delay(TimeSpan.FromSeconds(opts.Value.SlowSeconds), ct);
            break;

        case Modes.Timeout:
            // Record first, answer far too late: the realistic "did it arrive?" case.
            var late = store.Record(req, key, mode, "accepted-late");
            try { await Task.Delay(TimeSpan.FromSeconds(opts.Value.LateResponseSeconds), ct); }
            catch (OperationCanceledException) { return Results.StatusCode(499); }
            return Results.Ok(new { status = "accepted", reference = late.Reference });

        case Modes.Duplicate:
            var dupKey = key ?? $"dup:{req.CaseRef}:{Guid.NewGuid():N}";   // one key for both arrivals: same reference
            store.Record(req, dupKey, mode, "accepted");
            var second = store.Record(req, dupKey, mode, "accepted");
            return Results.Ok(new { status = "accepted", reference = second.Reference, duplicate = true });
    }

    var receipt = store.Record(req, key, mode, "accepted");
    return Results.Ok(new { status = "accepted", reference = receipt.Reference, duplicate = receipt.Duplicate });
});

app.MapGet("/submissions", (ReceiptStore store) => Results.Ok(store.All()));

app.MapPut("/config/modes/{caseRef}", (string caseRef, ModeBody body, ReceiptStore store) =>
{
    var mode = body.Mode?.Trim().ToLowerInvariant();
    if (mode is not null && !Modes.All.Contains(mode))
        return Results.BadRequest(new { reason = $"Unknown mode. Use: {string.Join(", ", Modes.All)}." });
    store.SetDefaultMode(caseRef, mode);
    return Results.Ok(new { caseRef, mode });
});

app.MapDelete("/submissions", (ReceiptStore store) => { store.Clear(); return Results.NoContent(); });

app.Run();

public sealed record ModeBody(string? Mode);
public partial class Program;

using Applystart.Web.Domain;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Applications;

public sealed record HoldRequest(string? Reason, string? SetBy);

public sealed record HoldResult(
    Guid Id, string CaseRef, bool OnHold, string? HoldReason, string? HoldSetBy, DateTimeOffset? HoldSetAt,
    bool IsReady, IReadOnlyList<RuleResult> Blockers);

public enum HoldOutcome { Ok, NotFound, InvalidReason, AlreadySent }

/// Staff set or clear a hold. Readiness is recomputed immediately so the UI never shows a stale "Ready".
public sealed class HoldService(AppDbContext db, ReadinessService readiness, TimeProvider clock)
{
    public const int MaxReasonLength = 500;

    public async Task<(HoldOutcome, HoldResult?)> SetAsync(Guid id, HoldRequest req, CancellationToken ct = default)
    {
        var reason = req.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > MaxReasonLength) return (HoldOutcome.InvalidReason, null);
        var app = await db.StudentApplications.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (app is null) return (HoldOutcome.NotFound, null);
        if (IsSent(app)) return (HoldOutcome.AlreadySent, null);

        app.OnHold = true;
        app.HoldReason = reason;
        app.HoldSetBy = string.IsNullOrWhiteSpace(req.SetBy) ? null : req.SetBy.Trim();
        app.HoldSetAt = clock.GetUtcNow();
        app.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return (HoldOutcome.Ok, await ResultAsync(app, ct));
    }

    public async Task<(HoldOutcome, HoldResult?)> ClearAsync(Guid id, CancellationToken ct = default)
    {
        var app = await db.StudentApplications.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (app is null) return (HoldOutcome.NotFound, null);
        app.OnHold = false;
        app.HoldReason = null;
        app.HoldSetBy = null;
        app.HoldSetAt = null;
        app.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return (HoldOutcome.Ok, await ResultAsync(app, ct));
    }

    // A hold on something already delivered would be misleading.
    private static bool IsSent(StudentApplication a) =>
        a.SubmissionStatus is SubmissionStatus.Submitting or SubmissionStatus.Accepted;

    private async Task<HoldResult> ResultAsync(StudentApplication app, CancellationToken ct)
    {
        var o = (await readiness.RecomputeAsync([app.Id], ct))[app.Id];
        return new HoldResult(app.Id, app.LegacyCaseRef, app.OnHold, app.HoldReason, app.HoldSetBy, app.HoldSetAt,
            o.IsReady, o.Failures.Where(f => f.Severity == RuleSeverity.Blocking).ToList());
    }
}

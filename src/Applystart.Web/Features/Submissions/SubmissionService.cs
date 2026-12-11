using Applystart.Web.Domain;
using Applystart.Web.Features.Readiness;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Applystart.Web.Features.Submissions;

public enum SubmitKind { Done, NotFound, NotReady, Busy, AlreadyAccepted, InvalidMode }

public sealed record SubmissionDto(
    Guid Id, int Attempt, Guid IdempotencyKey, string? Outcome, int? HttpStatus, string? PartnerReference,
    string? Detail, DateTimeOffset SentAt);

public sealed record SubmitResult(
    SubmitKind Kind, SubmissionDto? Submission = null, string? Status = null, IReadOnlyList<RuleResult>? Blockers = null);

public sealed class SubmissionService(
    AppDbContext db, ReadinessService readiness, PartnerClient partner, TimeProvider clock, IOptions<PartnerOptions> options)
{
    public static readonly string[] Modes = ["accept", "reject", "slow", "timeout", "duplicate"];

    public async Task<SubmitResult> SubmitAsync(Guid id, string? mode, CancellationToken ct = default)
    {
        mode = string.IsNullOrWhiteSpace(mode) ? null : mode.Trim().ToLowerInvariant();
        if (mode is not null && !Modes.Contains(mode)) return new(SubmitKind.InvalidMode);

        if (!await db.StudentApplications.AnyAsync(a => a.Id == id, ct)) return new(SubmitKind.NotFound);

        // Server-side gate. The UI hides the button, but this is the real rule: re-check right now, never trust a stale result.
        var ready = (await readiness.RecomputeAsync([id], ct))[id];
        if (!ready.IsReady)
            return new(SubmitKind.NotReady, Blockers: ready.Failures.Where(f => f.Severity == RuleSeverity.Blocking).ToList());

        var app = await db.StudentApplications
            .Include(a => a.Applicant).Include(a => a.Program).Include(a => a.Files)
            .SingleAsync(a => a.Id == id, ct);
        var latest = await db.Submissions.Where(s => s.ApplicationId == id).OrderByDescending(s => s.Attempt).FirstOrDefaultAsync(ct);

        var observed = app.SubmissionStatus;
        if (observed == SubmissionStatus.Accepted) return new(SubmitKind.AlreadyAccepted, Status: observed.ToString());
        if (observed == SubmissionStatus.Submitting)
        {
            // A crash mid-send must not wedge the application forever.
            var staleAfter = TimeSpan.FromSeconds(options.Value.TimeoutSeconds * 2 + 5);
            if (latest is null || clock.GetUtcNow() - latest.SentAt < staleAfter) return new(SubmitKind.Busy, Status: observed.ToString());
            latest.Outcome = SubmissionOutcome.TimedOut;
            latest.Detail = "No result was recorded (the service was interrupted). The partner may have received it.";
        }

        // Atomic claim: only one concurrent request can move the application into Submitting.
        var claimed = await db.StudentApplications
            .Where(a => a.Id == id && a.SubmissionStatus == observed)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.SubmissionStatus, SubmissionStatus.Submitting), ct);
        if (claimed == 0) return new(SubmitKind.Busy, Status: SubmissionStatus.Submitting.ToString());

        // Retrying something unconfirmed reuses the key so a duplicate on the partner side is recognisable.
        var unconfirmed = latest is { Outcome: null or SubmissionOutcome.TimedOut or SubmissionOutcome.Error };
        var submission = new Submission
        {
            ApplicationId = id,
            IdempotencyKey = unconfirmed ? latest!.IdempotencyKey : Guid.NewGuid(),
            Attempt = (latest?.Attempt ?? 0) + 1,
            SentAt = clock.GetUtcNow(),
        };
        db.Submissions.Add(submission);
        await db.SaveChangesAsync(ct);

        var result = await partner.SendAsync(BuildPayload(app), submission.IdempotencyKey, mode, ct);

        // Persist the outcome even if the caller has gone away, otherwise the record would stay "Submitting".
        (submission.Outcome, var status) = result.Kind switch
        {
            PartnerResultKind.Accepted => (SubmissionOutcome.Accepted, SubmissionStatus.Accepted),
            PartnerResultKind.Rejected => (SubmissionOutcome.Rejected, SubmissionStatus.RejectedByPartner),
            PartnerResultKind.TimedOut => (SubmissionOutcome.TimedOut, SubmissionStatus.Unconfirmed),
            PartnerResultKind.Unreachable => (SubmissionOutcome.Error, SubmissionStatus.Unconfirmed),
            _ => (SubmissionOutcome.Error, SubmissionStatus.Failed),
        };
        submission.HttpStatus = result.HttpStatus;
        submission.PartnerReference = result.Reference;
        submission.Detail = result.Detail;
        app.SubmissionStatus = status;
        app.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(CancellationToken.None);

        return new(SubmitKind.Done, ToDto(submission), status.ToString());
    }

    public async Task<IReadOnlyList<SubmissionDto>?> HistoryAsync(Guid id, CancellationToken ct = default)
    {
        if (!await db.StudentApplications.AnyAsync(a => a.Id == id, ct)) return null;
        var rows = await db.Submissions.AsNoTracking().Where(s => s.ApplicationId == id)
            .OrderByDescending(s => s.Attempt).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    private static PartnerPayload BuildPayload(StudentApplication a) => new(
        a.LegacyCaseRef,
        new PartnerApplicantDto(a.Applicant.FullName, a.Applicant.Email, a.Applicant.StudentRef),
        new PartnerProgramDto(a.Program!.ExternalId, a.Program.Name),
        a.Files.Where(f => f.IsPresent).Select(f => new PartnerFileDto(f.OriginalFilename, f.Sha256, f.SizeBytes)).ToList());

    private static SubmissionDto ToDto(Submission s) =>
        new(s.Id, s.Attempt, s.IdempotencyKey, s.Outcome?.ToString(), s.HttpStatus, s.PartnerReference, s.Detail, s.SentAt);
}

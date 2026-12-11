using System.Text.Json;
using Applystart.Web.Domain;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Readiness;

/// Loads applications, runs the evaluator and stores the latest result. The stored result is the only source of "Ready".
public sealed class ReadinessService(AppDbContext db, ReadinessEvaluator evaluator, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public async Task<IReadOnlyDictionary<Guid, ReadinessOutcome>> RecomputeAsync(
        IReadOnlyCollection<Guid> applicationIds, CancellationToken ct = default)
    {
        var apps = await db.StudentApplications
            .Include(a => a.Applicant).Include(a => a.Program).Include(a => a.Files).Include(a => a.Readiness)
            .Where(a => applicationIds.Contains(a.Id))
            .ToListAsync(ct);

        // Issues from the most recent import run only: fixed data stops being flagged after a re-import.
        var latestRunId = await db.ImportRuns.OrderByDescending(r => r.StartedAt)
            .Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
        var caseRefs = apps.Select(a => a.LegacyCaseRef).ToList();
        var issues = latestRunId is null ? [] : await db.ImportIssues
            .Where(i => i.ImportRunId == latestRunId && i.Kind == ImportIssueKind.Unresolved
                        && i.SubjectRef != null && caseRefs.Contains(i.SubjectRef))
            .ToListAsync(ct);

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var now = clock.GetUtcNow();
        var outcomes = new Dictionary<Guid, ReadinessOutcome>();

        foreach (var a in apps)
        {
            var input = new ReadinessInput(
                a.Applicant.FullName, a.Applicant.Email,
                a.Program is not null, a.Program?.Deadline, a.Program?.DeadlineSource, a.LegacyTargetDeadline,
                a.Files.Select(f => new FileState(f.OriginalFilename, f.IsPresent)).ToList(),
                issues.Where(i => i.SubjectRef == a.LegacyCaseRef).Select(i => i.Reason).ToList(),
                today, a.OnHold, a.HoldReason);

            var outcome = evaluator.Evaluate(input);
            outcomes[a.Id] = outcome;

            var row = a.Readiness;
            if (row is null)
            {
                row = new ReadinessResult { ApplicationId = a.Id };
                db.ReadinessResults.Add(row);
            }
            row.IsReady = outcome.IsReady;
            row.Results = JsonSerializer.Serialize(outcome.Results, Json);
            row.CheckedAt = now;
        }

        await db.SaveChangesAsync(ct);
        return outcomes;
    }
}

using System.Text.Json;
using Applystart.Web.Domain;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Readiness;

/// Loads applications, runs the evaluator and stores the latest result. The stored result is the only source of "Ready".
public sealed class ReadinessService(AppDbContext db, ReadinessEvaluator evaluator, TimeProvider clock)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public static IReadOnlyList<RuleResult> ParseResults(string json) =>
        JsonSerializer.Deserialize<List<RuleResult>>(json, Json) ?? [];

    public async Task<IReadOnlyDictionary<Guid, ReadinessOutcome>> RecomputeAsync(
        IReadOnlyCollection<Guid> applicationIds, CancellationToken ct = default)
    {
        var apps = await db.StudentApplications
            .Include(a => a.Applicant).Include(a => a.Program).Include(a => a.Files).Include(a => a.Readiness)
            .Where(a => applicationIds.Contains(a.Id))
            .ToListAsync(ct);

        var issuesByCase = await Import.LatestImportIssues.UnresolvedAsync(db, apps.Select(a => a.LegacyCaseRef).ToList(), ct);

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var now = clock.GetUtcNow();
        var outcomes = new Dictionary<Guid, ReadinessOutcome>();

        foreach (var a in apps)
        {
            var input = new ReadinessInput(
                a.Applicant.FullName, a.Applicant.Email,
                a.Program is not null, a.Program?.Deadline, a.Program?.DeadlineSource, a.LegacyTargetDeadline,
                a.Files.Select(f => new FileState(f.OriginalFilename, f.IsPresent)).ToList(),
                issuesByCase.GetValueOrDefault(a.LegacyCaseRef) ?? [],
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

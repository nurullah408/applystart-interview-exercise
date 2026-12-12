using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Applystart.Web.Domain;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Applystart.Web.Features.Assessment;

public sealed record AssessmentDto(
    Guid Id, string Source, string? Model, string? FallbackReason, DateTimeOffset GeneratedAt, bool FromCache, bool IsCurrent,
    int NotesConsidered, int DroppedFindings, long? InputTokens, long? OutputTokens, AssessmentResult Result);

internal sealed record StoredAssessment(AssessmentResult Result, int NotesConsidered, int DroppedFindings, int DroppedEvidence);

/// Builds, validates and stores an assessment for one application.
/// Advisory only, and enforced structurally: this class has no dependency on ReadinessService and never writes
/// readiness, holds or submission status. It only ever inserts rows into `assessments`.
public sealed class AssessmentService(
    AppDbContext db, IAssessmentProvider primary, IAssessmentProvider fallback,
    IOptions<AssessmentOptions> options, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<AssessmentDto?> GenerateAsync(Guid id, bool refresh, CancellationToken ct = default)
    {
        if (await BuildInputAsync(id, ct) is not var (input, hash)) return null;

        // Same input, same model, same prompt version: reuse the stored Claude answer instead of paying again.
        if (!refresh)
        {
            var cached = await db.Assessments.AsNoTracking()
                .Where(a => a.ApplicationId == id && a.InputHash == hash && a.Source == AssessmentSource.Claude)
                .OrderByDescending(a => a.GeneratedAt).FirstOrDefaultAsync(ct);
            if (cached is not null) return ToDto(cached, fromCache: true, isCurrent: true);
        }

        ProviderResult produced;
        string? fallbackReason = null;
        try
        {
            produced = await primary.AssessAsync(input, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // ANY failure (no credentials, network, refusal, truncation, bad schema) degrades to the rule-based summary.
            fallbackReason = e is AssessmentUnavailableException ? e.Message : $"Claude failed: {e.GetType().Name}.";
            produced = await fallback.AssessAsync(input, ct);
        }

        var validated = AssessmentValidator.Validate(produced.Result, input);
        var row = new Domain.Assessment
        {
            ApplicationId = id,
            Source = produced.Source == ClaudeAssessmentProvider.Source ? AssessmentSource.Claude : AssessmentSource.Rules,
            Model = produced.Model,
            FallbackReason = fallbackReason,
            InputHash = hash,
            InputTokens = produced.InputTokens,
            OutputTokens = produced.OutputTokens,
            Findings = JsonSerializer.Serialize(
                new StoredAssessment(validated.Result, input.Notes.Count, validated.DroppedFindings, validated.DroppedEvidence), Json),
            GeneratedAt = clock.GetUtcNow(),
        };
        db.Assessments.Add(row);
        await db.SaveChangesAsync(ct);
        return ToDto(row, fromCache: false, isCurrent: true);
    }

    public async Task<AssessmentDto?> LatestAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.Assessments.AsNoTracking().Where(a => a.ApplicationId == id)
            .OrderByDescending(a => a.GeneratedAt).FirstOrDefaultAsync(ct);
        if (row is null) return null;
        // Is the stored answer still about the record as it is now? Same hash as generation, so a hold, a changed note
        // or a new deadline makes it stale. Staff are told, rather than shown an out-of-date summary as current.
        var current = await BuildInputAsync(id, ct) is var (_, hash) && hash == row.InputHash;
        return ToDto(row, fromCache: true, isCurrent: current);
    }

    private async Task<(AssessmentInput Input, string Hash)?> BuildInputAsync(Guid id, CancellationToken ct)
    {
        var app = await db.StudentApplications.AsNoTracking()
            .Include(a => a.Applicant).Include(a => a.Program).Include(a => a.Files).Include(a => a.Notes)
            .SingleOrDefaultAsync(a => a.Id == id, ct);
        if (app is null) return null;
        var input = AssessmentInputBuilder.Build(app, await ImportIssuesAsync(app.LegacyCaseRef, ct));
        return (input, Hash(input, options.Value.Model));
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken ct = default) =>
        db.StudentApplications.AnyAsync(a => a.Id == id, ct);

    private async Task<IReadOnlyCollection<string>> ImportIssuesAsync(string caseRef, CancellationToken ct) =>
        (await Import.LatestImportIssues.UnresolvedAsync(db, [caseRef], ct)).GetValueOrDefault(caseRef) ?? [];

    internal static string Hash(AssessmentInput input, string model)
    {
        var canonical = JsonSerializer.Serialize(new { input.CaseRef, Fields = input.Fields.OrderBy(f => f.Key, StringComparer.Ordinal).ToList(), input.Notes }, Json);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{AssessmentOptions.PromptVersion}|{model}|{canonical}"))).ToLowerInvariant();
    }

    private static AssessmentDto ToDto(Domain.Assessment a, bool fromCache, bool isCurrent)
    {
        var stored = JsonSerializer.Deserialize<StoredAssessment>(a.Findings, Json)!;
        return new AssessmentDto(a.Id, a.Source.ToString(), a.Model, a.FallbackReason, a.GeneratedAt, fromCache, isCurrent,
            stored.NotesConsidered, stored.DroppedFindings, a.InputTokens, a.OutputTokens, stored.Result);
    }
}

public static class AssessmentEndpoints
{
    public static void MapAssessments(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/applications/{id:guid}/assessment");

        // Generate (or reuse a cached one). `?refresh=true` forces a new call.
        g.MapPost("/", async (Guid id, bool? refresh, AssessmentService svc, CancellationToken ct) =>
            await svc.GenerateAsync(id, refresh ?? false, ct) is { } dto ? Results.Ok(dto) : Results.NotFound());

        g.MapGet("/", async (Guid id, AssessmentService svc, CancellationToken ct) =>
            await svc.LatestAsync(id, ct) is { } dto ? Results.Ok(dto)
            : await svc.ExistsAsync(id, ct) ? Results.NoContent() : Results.NotFound());
    }
}

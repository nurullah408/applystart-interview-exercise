using System.Text.Json;
using Applystart.Web.Domain;
using Applystart.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Applystart.Web.Features.Import;

/// One import issue, with everything a person needs to act on it: who it is about, and what to do next.
/// Imported records are looked up live (so a name fixed later shows up); records that were never imported
/// carry the spreadsheet row as written (Source), because it exists nowhere else.
public sealed record ImportIssueDto(
    string Sheet, int Row, string? SubjectRef, string Kind, string Reason, string NextStep,
    Guid? ApplicationId, string? CaseRef, string? ApplicantName, string? ApplicantEmail, string? StudentRef, string? Program,
    IssueSource? Source);

public static class ImportIssueView
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public static string? Serialize(IssueSource? s) => s is null ? null : JsonSerializer.Serialize(s, Json);
    private static IssueSource? Deserialize(string? j) => string.IsNullOrWhiteSpace(j) ? null : JsonSerializer.Deserialize<IssueSource>(j, Json);

    /// The single place both the import response and the "latest run" endpoint build issues, so they cannot drift apart.
    public static async Task<List<ImportIssueDto>> BuildAsync(AppDbContext db, IReadOnlyCollection<ImportIssue> issues, CancellationToken ct)
    {
        var caseRefs = issues.Where(i => i.Sheet == XlsxLegacyReader.TrackerSheet && i.SubjectRef != null).Select(i => i.SubjectRef!).Distinct().ToList();
        var noteRefs = issues.Where(i => i.Sheet == XlsxLegacyReader.NotesSheet && i.SubjectRef != null).Select(i => i.SubjectRef!).Distinct().ToList();

        var noteToApp = noteRefs.Count == 0 ? [] : await db.ApplicationNotes.AsNoTracking()
            .Where(n => noteRefs.Contains(n.LegacyNoteRef)).ToDictionaryAsync(n => n.LegacyNoteRef, n => n.ApplicationId, ct);
        var appIds = noteToApp.Values.ToHashSet();
        var apps = await db.StudentApplications.AsNoTracking().Include(a => a.Applicant).Include(a => a.Program)
            .Where(a => caseRefs.Contains(a.LegacyCaseRef) || appIds.Contains(a.Id)).ToListAsync(ct);
        var byCase = apps.ToDictionary(a => a.LegacyCaseRef);
        var byId = apps.ToDictionary(a => a.Id);

        return issues.OrderBy(i => i.Sheet, StringComparer.Ordinal).ThenBy(i => i.SourceRow).Select(i =>
        {
            StudentApplication? app = null;
            if (i.Sheet == XlsxLegacyReader.TrackerSheet && i.SubjectRef is { } c) byCase.TryGetValue(c, out app);
            else if (i.Sheet == XlsxLegacyReader.NotesSheet && i.SubjectRef is { } n && noteToApp.TryGetValue(n, out var id)) byId.TryGetValue(id, out app);
            return new ImportIssueDto(i.Sheet, i.SourceRow, i.SubjectRef, i.Kind.ToString(), i.Reason, NextStep(i.Kind, i.Sheet),
                app?.Id, app?.LegacyCaseRef, app?.Applicant.FullName, app?.Applicant.Email, app?.Applicant.StudentRef, app?.Program?.Name,
                Deserialize(i.Source));
        }).ToList();
    }

    /// Plain-language guidance, chosen from the kind and the sheet (never by parsing the reason text).
    public static string NextStep(ImportIssueKind kind, string sheet) => kind switch
    {
        ImportIssueKind.Merged => "Done automatically: the duplicates were combined. Look only if the combined record seems wrong.",
        ImportIssueKind.Rejected => "Not imported. Find out who this belongs to, fix the spreadsheet and import again.",
        ImportIssueKind.Unresolved when sheet == XlsxLegacyReader.NotesSheet =>
            "The note was imported without a time. Fix the time in the spreadsheet and import again.",
        ImportIssueKind.Unresolved => "Imported, but blocked from sending until this is fixed in the spreadsheet and imported again.",
        ImportIssueKind.OrphanNote => "Not attached to any application. Decide which case it belongs to and fix the spreadsheet.",
        ImportIssueKind.OrphanFile => "Not attached to any application. Link it to the right case in the spreadsheet, or leave it out.",
        _ => "Review this record.",
    };
}

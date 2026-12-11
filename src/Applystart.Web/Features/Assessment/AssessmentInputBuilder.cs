using System.Globalization;
using Applystart.Web.Domain;

namespace Applystart.Web.Features.Assessment;

/// Pure: turns one application's record, import issues and notes into the assessment input.
public static class AssessmentInputBuilder
{
    public const string Missing = "(missing)";

    public static AssessmentInput Build(StudentApplication app, IReadOnlyCollection<string> importIssues)
    {
        var fields = new Dictionary<string, string>
        {
            ["applicant.name"] = Or(app.Applicant.FullName),
            ["applicant.email"] = Or(app.Applicant.Email),
            ["program"] = app.Program?.Name ?? "(not resolved)",
            ["files"] = app.Files.Count == 0
                ? "(no files listed)"
                : string.Join("; ", app.Files.OrderBy(f => f.OriginalFilename, StringComparer.Ordinal)
                    .Select(f => $"{f.OriginalFilename} ({(f.IsPresent ? "present" : "listed but NOT in the export folder")})")),
            ["tracked_since"] = app.TrackedSince?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? Missing,
            ["legacy_progress"] = Or(app.LegacyProgress),
            ["legacy_target_deadline"] = app.LegacyTargetDeadline?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? Missing,
            ["hold"] = app.OnHold ? $"on hold: {app.HoldReason}" : "none",
            ["import_issues"] = importIssues.Count == 0 ? "none" : string.Join(" | ", importIssues.Order(StringComparer.Ordinal)),
        };

        // Chronological, ties broken by ref so the order is stable. Equal timestamps do NOT say which note came later.
        var notes = app.Notes
            .OrderBy(n => n.LoggedAt ?? DateTimeOffset.MaxValue).ThenBy(n => n.LegacyNoteRef, StringComparer.Ordinal)
            .Select(n => new NoteInput(n.LegacyNoteRef,
                n.LoggedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), n.StaffInitials, n.Body))
            .ToList();

        return new AssessmentInput(app.LegacyCaseRef, fields, notes);
    }

    private static string Or(string? s) => string.IsNullOrWhiteSpace(s) ? Missing : s;
}

namespace Applystart.Web.Features.Import;

/// Raw cell values from the "Application Tracker" sheet. Row is the 1-based Excel row (header = 1).
public sealed record LegacyApplicationRow(
    int Row, string? CaseRef, string? StudentRef, string? StudentName, string? Email, string? HomeMarket,
    string? ProgramText, object? TrackedSince, object? TargetDeadline, string? Progress, string? Documents, string? LeadSource);

/// Raw cell values from the "Staff Notes" sheet.
public sealed record LegacyNoteRow(int Row, string? NoteRef, string? CaseRef, object? LoggedAt, string? Initials, string? Text);

public sealed record LegacyWorkbook(IReadOnlyList<LegacyApplicationRow> Applications, IReadOnlyList<LegacyNoteRow> Notes);

using ClosedXML.Excel;

namespace Applystart.Web.Features.Import;

public static class XlsxLegacyReader
{
    public const string TrackerSheet = "Application Tracker";
    public const string NotesSheet = "Staff Notes";

    /// Reads from a stream; callers open the source read-only, so the legacy file is never modified.
    public static LegacyWorkbook Read(Stream xlsx)
    {
        using var wb = new XLWorkbook(xlsx);
        var tracker = wb.Worksheet(TrackerSheet);
        var notes = wb.Worksheet(NotesSheet);

        var apps = new List<LegacyApplicationRow>();
        foreach (var r in tracker.RowsUsed().Skip(1))
        {
            var c = (int i) => r.Cell(i);
            apps.Add(new LegacyApplicationRow(r.RowNumber(),
                Text(c(1)), Text(c(2)), Text(c(3)), Text(c(4)), Text(c(5)), Text(c(6)),
                Raw(c(7)), Raw(c(8)), Text(c(9)), Text(c(10)), Text(c(11))));
        }

        var noteRows = new List<LegacyNoteRow>();
        foreach (var r in notes.RowsUsed().Skip(1))
            noteRows.Add(new LegacyNoteRow(r.RowNumber(), Text(r.Cell(1)), Text(r.Cell(2)), Raw(r.Cell(3)), Text(r.Cell(4)), Text(r.Cell(5))));

        return new LegacyWorkbook(apps, noteRows);
    }

    private static string? Text(IXLCell cell) => cell.IsEmpty() ? null : cell.GetString();

    private static object? Raw(IXLCell cell) =>
        cell.IsEmpty() ? null : cell.DataType == XLDataType.DateTime ? cell.GetDateTime() : cell.GetString();
}
